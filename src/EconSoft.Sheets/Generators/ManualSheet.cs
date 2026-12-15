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

        foreach (var number in sheet.WireNumbers)
        foreach (var w in project.Wires.Where(w => w.Number == number))
        {
            if (!layout.Pins.TryGetValue(w.From.ToString(), out var a) || !layout.Pins.TryGetValue(w.To.ToString(), out var b)) continue;
            var path = Route(a.At, a.Dir, b.At, b.Dir);
            for (int i = 1; i < path.Count; i++) d.Line(path[i - 1], path[i], Layers.Wires, 0.35);
            // Wire number sits above the longest horizontal run, clear of the line.
            var (p, q) = Enumerable.Range(1, path.Count - 1).Select(i => (path[i - 1], path[i]))
                .Where(s => Math.Abs(s.Item1.Y - s.Item2.Y) < 0.01)
                .OrderByDescending(s => Math.Abs(s.Item1.X - s.Item2.X)).FirstOrDefault();
            string label = string.IsNullOrEmpty(w.Colour) ? w.Number : $"{w.Number} {w.Colour}";
            d.Text((p.X + q.X) / 2, p.Y + 1.0, label, 2.2, HAlign.Center, key: $"wire:{w.Number}:{w.From}");
        }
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
