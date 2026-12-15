using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>
/// Wiring diagram generated from devices, pins and wires.
/// PLC I/O cards are drawn as tall cards with one row per point wired to terminals
/// (like the sample's output and analog sheets). Other devices are drawn as boxes in
/// one row with input pins on the left and output pins on the right; wires that run
/// forward go straight across, others drop into a routing channel under the row.
/// A wire whose other end is not on this sheet ends in a cross-reference "TB2:37U /2".
/// </summary>
public static class WiringSheet
{
    const double BoxW = 46, PinPitch = 7, Stub = 5, LanePitch = 3.5;

    public static bool IsIoCard(Part p) =>
        p.Pins.Count(x => x.Kind is PinKind.DigitalOut or PinKind.DigitalIn or PinKind.AnalogIn) >= 4;

    sealed record PinAt(Pt At, int Dir, bool OnCard);

    /// <summary>Box outlines on the sheet being drawn, so straight wires never cross a device.</summary>
    [ThreadStatic] static List<(double X1, double Y1, double X2, double Y2)>? _boxes;

    static bool Crosses(double y, double xa, double xb) =>
        _boxes!.Any(r => y > r.Y1 && y < r.Y2 && Math.Max(xa, xb) > r.X1 && Math.Min(xa, xb) < r.X2);

    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var devices = sheet.DeviceTags.Select(t => project.Devices.FirstOrDefault(x => x.Tag == t)).OfType<Device>().ToList();
        var pins = new Dictionary<string, PinAt>();
        _boxes = [];
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);

        var cards = devices.Where(x => IsIoCard(x.Part)).ToList();
        var boxes = devices.Except(cards).ToList();

        double cardSlot = (x2 - x1) / Math.Max(1, Math.Min(2, cards.Count));
        for (int i = 0; i < cards.Count; i++)
            DrawCard(d, cards[i], x1 + cardSlot * i + 20, y2 - 18, Math.Min(y2 - y1 - 30, 200), pins);

        double channelTop = y1 + 20;
        if (boxes.Count > 0)
        {
            double rowTop = cards.Count > 0 ? y1 + 70 : y2 - 25;
            double colW = (x2 - x1 - 30) / boxes.Count;
            double lowest = rowTop;
            for (int i = 0; i < boxes.Count; i++)
                lowest = Math.Min(lowest, DrawBox(d, boxes[i], x1 + 30 + colW * i + (colW - BoxW) / 2, rowTop, pins));
            channelTop = lowest - 10;
        }

        DrawWires(d, project, sheet, pins, channelTop);
    }

    static void DrawCard(SheetDrawing d, Device dev, double x, double yTop, double maxH, Dictionary<string, PinAt> pins)
    {
        var list = dev.Part.Pins;
        double rowH = Math.Min(10, (maxH - 14) / list.Count);
        double w = 34, h = 14 + rowH * list.Count;
        d.Rect(x, yTop - h, x + w, yTop, Layers.Symbols, 0.5);
        d.Line(x, yTop - 8, x + w, yTop - 8, Layers.Symbols, 0.25);
        d.Text(x + w / 2, yTop + 5, dev.Label ?? dev.Part.Description, 3, HAlign.Center);
        d.Text(x + w / 2, yTop - 5.5, dev.Part.PartNo, 2.5, HAlign.Center);
        d.Text(x, yTop + 1.5, dev.Tag, 2.5, key: $"tag:{dev.Tag}");
        for (int i = 0; i < list.Count; i++)
        {
            double py = yTop - 14 - rowH * i;
            d.Rect(x + w - 8, py - 2.2, x + w, py + 2.2, Layers.Symbols, 0.18);
            d.Text(x + w - 4, py - 1, list[i].Name, 2.0, HAlign.Center);
            pins[$"{dev.Tag}:{list[i].Name}"] = new(new Pt(x + w, py), +1, true);
        }
    }

    /// <summary>Draws a device box and returns the y of its bottom edge.</summary>
    static double DrawBox(SheetDrawing d, Device dev, double x, double yTop, Dictionary<string, PinAt> pins)
    {
        var list = dev.Part.Pins;
        int half = (list.Count + 1) / 2;
        var left = list.Where((p, i) => p.Side == PinSide.Left || (p.Side == PinSide.Auto && i < half)).ToList();
        var right = list.Except(left).ToList();
        int rows = Math.Max(left.Count, right.Count);
        double h = Math.Max(22, 12 + rows * PinPitch);
        d.Rect(x, yTop - h, x + BoxW, yTop, Layers.Symbols, 0.5);
        _boxes!.Add((x, yTop - h, x + BoxW, yTop));
        d.Text(x, yTop + 1.5, dev.Tag, 2.8, key: $"tag:{dev.Tag}");
        d.Text(x + BoxW / 2, yTop - h + 6, dev.Part.PartNo, 2.3, HAlign.Center);
        d.Text(x + BoxW / 2, yTop - h + 2.5, Trim(dev.Label ?? dev.Part.Description, 26), 1.8, HAlign.Center);

        void Side(List<PinDef> side, int dir)
        {
            for (int i = 0; i < side.Count; i++)
            {
                double py = yTop - 6 - i * PinPitch;
                double px = dir < 0 ? x : x + BoxW;
                d.Circle(px, py, 0.8, Layers.Symbols);
                d.Text(dir < 0 ? px + 1.8 : px - 1.8, py - 1, side[i].Name, 2.0, dir < 0 ? HAlign.Left : HAlign.Right);
                pins[$"{dev.Tag}:{side[i].Name}"] = new(new Pt(px, py), dir, false);
            }
        }
        Side(left, -1);
        Side(right, +1);
        return yTop - h;
    }

    static void DrawWires(SheetDrawing d, Project project, Sheet sheet, Dictionary<string, PinAt> pins, double channelTop)
    {
        int lane = 0, offLane = 0;
        var labelled = new HashSet<(string Pin, string Wire)>();

        void Label(Pt at, int dir, string pinKey, string number)
        {
            if (!labelled.Add((pinKey, number))) return;
            d.Text(at.X + dir * (Stub / 2 + 3), at.Y + 0.8, number, 1.8, dir < 0 ? HAlign.Right : HAlign.Left, key: $"wire:{pinKey}:{number}");
        }

        foreach (var w in project.Wires)
        {
            string fk = w.From.ToString(), tk = w.To.ToString();
            bool hasFrom = pins.TryGetValue(fk, out var a);
            bool hasTo = pins.TryGetValue(tk, out var b);
            if (!hasFrom && !hasTo) continue;

            if (hasFrom && hasTo)
            {
                var a1 = a!.At.Offset(a.Dir * (Stub + lane % 4 * 1.5), 0);
                var b1 = b!.At.Offset(b.Dir * (Stub + lane % 4 * 1.5), 0);
                double mxTry = (a1.X + b1.X) / 2 + (lane % 4 - 1.5) * 2;
                bool straight = a.Dir > 0 && b.Dir < 0 && b1.X > a1.X
                                && !Crosses(a1.Y, a1.X, mxTry) && !Crosses(b1.Y, mxTry, b1.X);
                d.Line(a.At, a1, Layers.Wires);
                d.Line(b.At, b1, Layers.Wires);
                if (straight)
                {
                    double mx = mxTry;
                    d.Line(a1, new Pt(mx, a1.Y), Layers.Wires);
                    d.Line(new Pt(mx, a1.Y), new Pt(mx, b1.Y), Layers.Wires);
                    d.Line(new Pt(mx, b1.Y), b1, Layers.Wires);
                }
                else
                {
                    double cy = channelTop - lane * LanePitch;
                    d.Line(a1, new Pt(a1.X, cy), Layers.Wires);
                    d.Line(new Pt(a1.X, cy), new Pt(b1.X, cy), Layers.Wires);
                    d.Line(new Pt(b1.X, cy), b1, Layers.Wires);
                    lane++;
                }
                Label(a.At, a.Dir, fk, w.Number);
                Label(b.At, b.Dir, tk, w.Number);
            }
            else
            {
                var (here, key, other) = hasFrom ? (a!, fk, w.To) : (b!, tk, w.From);
                var refSheet = FindSheetFor(project, sheet, other.Owner);
                string text = other + (refSheet is null ? "" : $"  /{project.SheetNumber(refSheet)}");
                if (here.OnCard)
                {
                    // Cards: straight run to the right, terminal marker, cross-reference.
                    var end = here.At.Offset(40, 0);
                    d.Line(here.At, end, Layers.Wires);
                    d.Text(here.At.X + 20, here.At.Y + 0.8, w.Number, 1.8, HAlign.Center, key: $"wire:{key}:{w.Number}");
                    d.Circle(end.X + 1, end.Y, 1, Layers.Symbols);
                    d.Text(end.X + 3, end.Y - 0.9, text, 2.0, layer: Layers.CrossRef, key: $"xref:{key}");
                }
                else
                {
                    // Boxes: stub out, then drop below the routing channel and end in an arrow with the reference.
                    var s1 = here.At.Offset(here.Dir * (Stub + offLane % 3 * 1.5), 0);
                    double ey = channelTop - 6 * LanePitch - 6 - (offLane % 6) * 5;
                    d.Line(here.At, s1, Layers.Wires);
                    d.Line(s1, new Pt(s1.X, ey), Layers.Wires);
                    d.Line(new Pt(s1.X - 1, ey + 2), new Pt(s1.X, ey), Layers.Wires);
                    d.Line(new Pt(s1.X + 1, ey + 2), new Pt(s1.X, ey), Layers.Wires);
                    d.Text(s1.X, ey - 3, text, 1.8, HAlign.Center, layer: Layers.CrossRef, key: $"xref:{key}");
                    Label(here.At, here.Dir, key, w.Number);
                    offLane++;
                }
            }
        }
    }

    /// <summary>The first other sheet that shows the given device or terminal strip.</summary>
    static Sheet? FindSheetFor(Project project, Sheet current, string owner)
    {
        if (project.TerminalStrips.Any(t => t.Tag == owner))
            return project.Sheets.FirstOrDefault(s => s.Type == SheetType.TerminalDiagram);
        return project.Sheets.FirstOrDefault(s => s != current && s.Type == SheetType.WiringDiagram && s.DeviceTags.Contains(owner));
    }

    static string Trim(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
