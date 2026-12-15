using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>Where things are on a hand-drawn sheet, for drawing and for hit testing in the editor.</summary>
public sealed class ManualLayout
{
    /// <summary>Symbol box per device tag (sheet mm).</summary>
    public Dictionary<string, (double X1, double Y1, double X2, double Y2)> Boxes { get; } = [];
    /// <summary>Connection point per "TAG:PIN", with the direction the wire leaves (-1 left, +1 right).</summary>
    public Dictionary<string, (Pt At, int Dir)> Pins { get; } = [];

    /// <summary>Routed path per drawn wire.</summary>
    public List<(Wire Wire, List<Pt> Path)> Wires { get; } = [];

    /// <summary>The drawn wire nearest to a point, within a tolerance (mm).</summary>
    public Wire? WireAt(Pt p, double tol = 1.5)
    {
        Wire? best = null;
        double bestD = tol;
        foreach (var (w, path) in Wires)
            for (int i = 1; i < path.Count; i++)
            {
                double d = DistToSegment(p, path[i - 1], path[i]);
                if (d <= bestD) { bestD = d; best = w; }
            }
        return best;
    }

    static double DistToSegment(Pt p, Pt a, Pt b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double cx = a.X + t * dx - p.X, cy = a.Y + t * dy - p.Y;
        return Math.Sqrt(cx * cx + cy * cy);
    }

    /// <summary>Middle of the longest run of a wire path; cable marks sit here.</summary>
    public static (Pt Mid, bool Horizontal) LongestRunMid(List<Pt> path)
    {
        var (a, b) = Enumerable.Range(1, path.Count - 1).Select(i => (path[i - 1], path[i]))
            .OrderByDescending(s => Math.Abs(s.Item1.X - s.Item2.X) + Math.Abs(s.Item1.Y - s.Item2.Y)).First();
        return (new Pt((a.X + b.X) / 2, (a.Y + b.Y) / 2), Math.Abs(a.Y - b.Y) < 0.01);
    }

    public string? SymbolAt(Pt p) =>
        Boxes.LastOrDefault(b => p.X >= b.Value.X1 && p.X <= b.Value.X2 && p.Y >= b.Value.Y1 && p.Y <= b.Value.Y2).Key;

    public string? PinAt(Pt p, double tol = 2.5) =>
        Pins.Where(kv => Math.Abs(kv.Value.At.X - p.X) <= tol && Math.Abs(kv.Value.At.Y - p.Y) <= tol)
            .OrderBy(kv => Math.Abs(kv.Value.At.X - p.X) + Math.Abs(kv.Value.At.Y - p.Y))
            .Select(kv => kv.Key).FirstOrDefault();
}

/// <summary>
/// Hand-drawn sheets: the engineer places device symbols from the library and draws wires pin to pin.
/// Wires are routed orthogonally from the current pin positions, so they follow when a symbol is moved.
/// </summary>
public static class ManualSheet
{
    public const double PinPitch = 5;
    public const double Stub = 4;

    public static double BoxWidth(Part part) => Math.Max(30, part.PartNo.Length * 2.1 + 6);

    public static double BoxHeight(Part part) =>
        Math.Max(20, 14 + Math.Max(Split(part).Left.Count, Split(part).Right.Count) * PinPitch);

    static (List<PinDef> Left, List<PinDef> Right) Split(Part part)
    {
        var list = part.Pins;
        int half = (list.Count + 1) / 2;
        var left = list.Where((p, i) => p.Side == PinSide.Left || (p.Side == PinSide.Auto && i < half)).ToList();
        return (left, list.Except(left).ToList());
    }

    public static ManualLayout Layout(Project project, Sheet sheet)
    {
        var layout = new ManualLayout();
        foreach (var (tag, at) in sheet.Symbols)
        {
            var dev = project.Devices.FirstOrDefault(d => d.Tag == tag);
            if (dev is null) continue;
            double w = BoxWidth(dev.Part), h = BoxHeight(dev.Part);
            layout.Boxes[tag] = (at.X, at.Y - h, at.X + w, at.Y);
            var (left, right) = Split(dev.Part);
            for (int i = 0; i < left.Count; i++)
                layout.Pins[$"{tag}:{left[i].Name}"] = (new Pt(at.X - Stub, at.Y - 6 - i * PinPitch), -1);
            for (int i = 0; i < right.Count; i++)
                layout.Pins[$"{tag}:{right[i].Name}"] = (new Pt(at.X + w + Stub, at.Y - 6 - i * PinPitch), +1);
        }
        foreach (var number in sheet.WireNumbers)
        foreach (var w in project.Wires.Where(w => w.Number == number))
        {
            if (!layout.Pins.TryGetValue(w.From.ToString(), out var a) || !layout.Pins.TryGetValue(w.To.ToString(), out var b)) continue;
            layout.Wires.Add((w, Route(a.At, a.Dir, b.At, b.Dir)));
        }
        return layout;
    }

    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var layout = Layout(project, sheet);
        foreach (var (tag, (x1, y1, x2, y2)) in layout.Boxes)
        {
            var dev = project.Device(tag);
            d.Rect(x1, y1, x2, y2, Layers.Symbols, 0.5);
            d.Text(x1, y2 + 1.5, tag, 2.8, key: $"tag:{tag}");
            d.Text((x1 + x2) / 2, y1 + 6, dev.Part.PartNo, 2.3, HAlign.Center, key: $"part:{tag}");
            d.Text((x1 + x2) / 2, y1 + 2.5, Trim(dev.Label ?? dev.Part.Description, (int)((x2 - x1 - 2) / 2.0)), 1.8, HAlign.Center);
        }
        foreach (var (key, (at, dir)) in layout.Pins)
        {
            double edge = at.X - dir * Stub;
            d.Line(edge, at.Y, at.X, at.Y, Layers.Symbols);
            d.Circle(at.X, at.Y, 0.7, Layers.Symbols);
            string name = key[(key.IndexOf(':') + 1)..];
            d.Text(dir < 0 ? edge + 1.5 : edge - 1.5, at.Y - 1, name, 2.0, dir < 0 ? HAlign.Left : HAlign.Right);
        }

        foreach (var (w, path) in layout.Wires)
        {
            for (int i = 1; i < path.Count; i++) d.Line(path[i - 1], path[i], Layers.Wires, 0.35);
            // Wire number sits above the longest horizontal run, clear of the line.
            var (p, q) = Enumerable.Range(1, path.Count - 1).Select(i => (path[i - 1], path[i]))
                .Where(s => Math.Abs(s.Item1.Y - s.Item2.Y) < 0.01)
                .OrderByDescending(s => Math.Abs(s.Item1.X - s.Item2.X)).FirstOrDefault();
            string label = string.IsNullOrEmpty(w.Colour) ? w.Number : $"{w.Number} {w.Colour}";
            d.Text((p.X + q.X) / 2, p.Y + 1.0, label, 2.2, HAlign.Center, key: $"wire:{w.Number}:{w.From}");
        }

        // Cables: an outline around the cores where they run, with the cable tag and spec beside it.
        foreach (var cable in project.Cables)
        {
            var mids = CableMarks(layout.Wires.Where(x => x.Wire.Cable == cable.Tag).Select(x => x.Path).ToList());
            if (mids.Count == 0) continue;
            double x1 = mids.Min(m => m.Mid.X), x2 = mids.Max(m => m.Mid.X), y1 = mids.Min(m => m.Mid.Y), y2 = mids.Max(m => m.Mid.Y);
            bool horizontalRuns = mids.Count(m => m.Horizontal) * 2 >= mids.Count;
            // Across horizontal wires the outline is tall and narrow; across vertical wires it is wide and flat.
            double padAlong = 2.5, padAcross = 2;
            if (horizontalRuns) { x1 -= padAlong; x2 += padAlong; y1 -= padAcross; y2 += padAcross; }
            else { x1 -= padAcross; x2 += padAcross; y1 -= padAlong; y2 += padAlong; }
            Oval(d, x1, y1, x2, y2);
            string spec = string.IsNullOrEmpty(cable.CoreSize) ? $"{cable.Cores}C" : $"{cable.Cores}x{cable.CoreSize.Replace(" mm²", "")}";
            string text = $"{cable.Tag}  {cable.Type} {spec}{(cable.Shielded ? " shielded" : "")}";
            // Label goes below the outline (horizontal wires) or to its right (vertical wires): never on a wire run.
            if (horizontalRuns) d.Text(x1, y1 - 3.6, text, 2.2, HAlign.Left, key: $"cable:{cable.Tag}");
            else d.Text(x2 + 1.5, (y1 + y2) / 2 - 1, text, 2.2, key: $"cable:{cable.Tag}");
        }
    }

    /// <summary>
    /// Where the cable outline crosses each core: a quarter of the way along the part of the horizontal runs
    /// the cores share, so it stays clear of the wire numbers written at the middle of each run.
    /// </summary>
    static List<(Pt Mid, bool Horizontal)> CableMarks(List<List<Pt>> paths)
    {
        if (paths.Count == 0) return [];
        var runs = paths.Select(path => Enumerable.Range(1, path.Count - 1).Select(i => (A: path[i - 1], B: path[i]))
            .Where(sg => Math.Abs(sg.A.Y - sg.B.Y) < 0.01)
            .OrderByDescending(sg => Math.Abs(sg.A.X - sg.B.X)).Select(sg => ((double X1, double X2, double Y)?)(Math.Min(sg.A.X, sg.B.X), Math.Max(sg.A.X, sg.B.X), sg.A.Y))
            .FirstOrDefault()).ToList();
        if (runs.Any(r => r is null)) return paths.Select(ManualLayout.LongestRunMid).ToList();
        double lo = runs.Max(r => r!.Value.X1), hi = runs.Min(r => r!.Value.X2);
        if (hi - lo >= 6)
        {
            double x = lo + (hi - lo) * 0.25;
            return runs.Select(r => (new Pt(x, r!.Value.Y), true)).ToList();
        }
        return runs.Select(r => (new Pt(r!.Value.X1 + (r.Value.X2 - r.Value.X1) * 0.25, r.Value.Y), true)).ToList();
    }

    /// <summary>Rounded outline (stadium) drawn with lines so it exports cleanly to DXF.</summary>
    static void Oval(SheetDrawing d, double x1, double y1, double x2, double y2)
    {
        double w = x2 - x1, h = y2 - y1, r = Math.Min(w, h) / 2;
        var pts = new List<Pt>();
        void Arc(double cx, double cy, double a0)
        {
            for (int i = 0; i <= 8; i++)
            {
                double a = (a0 + i * 90.0 / 8) * Math.PI / 180;
                pts.Add(new Pt(cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
        }
        Arc(x2 - r, y2 - r, 0); Arc(x1 + r, y2 - r, 90); Arc(x1 + r, y1 + r, 180); Arc(x2 - r, y1 + r, 270);
        for (int i = 0; i < pts.Count; i++) d.Line(pts[i], pts[(i + 1) % pts.Count], Layers.Symbols, 0.25);
    }

    /// <summary>Orthogonal route between two pins, leaving each pin in its own direction.</summary>
    public static List<Pt> Route(Pt a, int dirA, Pt b, int dirB)
    {
        const double Out = 5;
        if (Math.Abs(a.Y - b.Y) < 0.01 && ((dirA > 0 && dirB < 0 && a.X < b.X) || (dirA < 0 && dirB > 0 && a.X > b.X)))
            return [a, b];
        if (dirA != dirB && (dirA > 0 ? a.X + Out <= b.X - Out : a.X - Out >= b.X + Out))
        {
            double mx = (a.X + b.X) / 2;
            return [a, new(mx, a.Y), new(mx, b.Y), b];
        }
        if (dirA == dirB)
        {
            double ex = dirA > 0 ? Math.Max(a.X, b.X) + Out : Math.Min(a.X, b.X) - Out;
            return [a, new(ex, a.Y), new(ex, b.Y), b];
        }
        // Pins face away from each other: go out, across at mid height, and back in.
        double ax = a.X + dirA * Out, bx = b.X + dirB * Out, my = (a.Y + b.Y) / 2;
        return [a, new(ax, a.Y), new(ax, my), new(bx, my), new(bx, b.Y), b];
    }

    static string Trim(string s, int max) => s.Length <= max ? s : s[..Math.Max(1, max - 1)] + "…";
}
