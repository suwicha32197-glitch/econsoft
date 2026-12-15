using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using CSMath;
using EconSoft.Core.Model;

namespace EconSoft.Interop;

/// <summary>
/// Makes a project part from a maker's DXF drawing (for example a front view of a device).
/// Lines, polylines, circles, arcs, ellipses and block references are read; text and
/// dimensions are skipped. The outline is moved so its bottom-left corner is at 0,0, and its
/// extents become the part's width and height in mm.
/// </summary>
public static class DxfPartImporter
{
    public static Part Import(string path, string? partNo = null, string brand = "Custom", string? description = null, double scale = 0)
    {
        var doc = DxfReader.Read(path);
        if (scale <= 0) scale = UnitScale(doc.Header.InsUnits);
        var segs = new List<(XY A, XY B)>();
        foreach (var e in doc.Entities) Collect(e, segs, 0);
        if (segs.Count == 0) throw new InvalidDataException("No lines, polylines, circles or arcs found in the DXF model space.");

        double minX = segs.Min(s => Math.Min(s.A.X, s.B.X)), minY = segs.Min(s => Math.Min(s.A.Y, s.B.Y));
        double maxX = segs.Max(s => Math.Max(s.A.X, s.B.X)), maxY = segs.Max(s => Math.Max(s.A.Y, s.B.Y));
        var outline = segs.Select(s => new OutlineSeg(
            (s.A.X - minX) * scale, (s.A.Y - minY) * scale, (s.B.X - minX) * scale, (s.B.Y - minY) * scale)).ToList();
        string name = partNo ?? Path.GetFileNameWithoutExtension(path);
        return new Part
        {
            Brand = brand, PartNo = name, Description = description ?? $"Imported from {Path.GetFileName(path)}",
            Width = Math.Round((maxX - minX) * scale, 2), Height = Math.Round((maxY - minY) * scale, 2),
            Outline = outline,
        };
    }

    /// <summary>Drawing units to mm. Unitless drawings are taken as mm.</summary>
    static double UnitScale(UnitsType units) => units switch
    {
        UnitsType.Inches => 25.4,
        UnitsType.Feet => 304.8,
        UnitsType.Centimeters => 10,
        UnitsType.Meters => 1000,
        _ => 1,
    };

    static void Collect(Entity e, List<(XY, XY)> segs, int depth)
    {
        switch (e)
        {
            case Line l:
                segs.Add((new XY(l.StartPoint.X, l.StartPoint.Y), new XY(l.EndPoint.X, l.EndPoint.Y)));
                break;
            case LwPolyline pl:
                Chain(pl.Vertices.Select(v => v.Location).ToList(), pl.IsClosed, segs);
                break;
            case Arc a:
                Chain(a.PolygonalVertexes(24).Select(v => new XY(v.X, v.Y)).ToList(), false, segs);
                break;
            case Circle c:
                Chain(c.PolygonalVertexes(36).Select(v => new XY(v.X, v.Y)).ToList(), true, segs);
                break;
            case Ellipse el:
                Chain(el.PolygonalVertexes(36).Select(v => new XY(v.X, v.Y)).ToList(), false, segs);
                break;
            case IPolyline p:
                Chain(p.Vertices.Select(v => new XY(v.Location[0], v.Location[1])).ToList(), p.IsClosed, segs);
                break;
            case Insert ins when depth < 8:
                foreach (var sub in ins.Explode()) Collect(sub, segs, depth + 1);
                break;
        }
    }

    static void Chain(List<XY> pts, bool closed, List<(XY, XY)> segs)
    {
        for (int i = 1; i < pts.Count; i++) segs.Add((pts[i - 1], pts[i]));
        if (closed && pts.Count > 2) segs.Add((pts[^1], pts[0]));
    }
}
