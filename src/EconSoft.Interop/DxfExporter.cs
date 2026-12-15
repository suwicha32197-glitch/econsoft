using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CSMath;
using EconSoft.Core.Drawing;

namespace EconSoft.Interop;

/// <summary>
/// Writes sheets to DXF at 1:1 in mm, using the fixed layer scheme.
/// DWG support can be added later through ACadSharp's DwgWriter with the same document.
/// </summary>
public static class DxfExporter
{
    static readonly Dictionary<string, short> LayerColours = new()
    {
        [Layers.Frame] = 7, [Layers.TitleBlock] = 7, [Layers.Symbols] = 4, [Layers.Wires] = 1,
        [Layers.Text] = 7, [Layers.Dimensions] = 3, [Layers.Outline] = 5, [Layers.CrossRef] = 6,
    };

    /// <summary>One DXF file holding one sheet.</summary>
    public static void Export(SheetDrawing sheet, string path) => Export([sheet], path);

    /// <summary>One DXF file; several sheets are laid side by side in model space, 20 mm apart.</summary>
    public static void Export(IReadOnlyList<SheetDrawing> sheets, string path)
    {
        var doc = BuildDocument(sheets);
        DxfWriter.Write(path, doc, false, null, null);
    }

    public static CadDocument BuildDocument(IReadOnlyList<SheetDrawing> sheets)
    {
        var doc = new CadDocument();
        var layers = new Dictionary<string, Layer>();
        foreach (var name in Layers.All)
        {
            var layer = new Layer(name) { Color = new Color(LayerColours.GetValueOrDefault(name, (short)7)) };
            doc.Layers.Add(layer);
            layers[name] = layer;
        }

        double offsetX = 0;
        foreach (var sheet in sheets)
        {
            foreach (var item in sheet.Items)
                foreach (var e in ToEntities(item, offsetX, layers))
                    doc.Entities.Add(e);
            offsetX += sheet.Width + 20;
        }
        return doc;
    }

    static IEnumerable<Entity> ToEntities(Primitive p, double dx, Dictionary<string, Layer> layers)
    {
        Layer L(string n) => layers.TryGetValue(n, out var l) ? l : layers[Layers.Symbols];
        XYZ P(Pt pt) => new(pt.X + dx, pt.Y, 0);
        switch (p)
        {
            case LineP l:
                yield return new Line(P(l.A), P(l.B)) { Layer = L(l.Layer) };
                break;
            case RectP r:
                var c = new[] { r.Min, new Pt(r.Max.X, r.Min.Y), r.Max, new Pt(r.Min.X, r.Max.Y) };
                for (int i = 0; i < 4; i++)
                    yield return new Line(P(c[i]), P(c[(i + 1) % 4])) { Layer = L(r.Layer) };
                break;
            case CircleP ci:
                yield return new Circle(P(ci.Center), ci.Radius) { Layer = L(ci.Layer) };
                break;
            case TextP t:
                var text = new TextEntity(t.Value)
                {
                    Layer = L(t.Layer),
                    Height = t.Height,
                    InsertPoint = P(t.At),
                    AlignmentPoint = P(t.At),
                    Rotation = t.Rotation * Math.PI / 180,
                    HorizontalAlignment = t.Align switch
                    {
                        HAlign.Center => TextHorizontalAlignment.Center,
                        HAlign.Right => TextHorizontalAlignment.Right,
                        _ => TextHorizontalAlignment.Left,
                    },
                };
                yield return text;
                break;
            case DimP d:
                foreach (var part in d.Explode())
                    foreach (var e in ToEntities(part, dx, layers))
                        yield return e;
                break;
        }
    }
}
