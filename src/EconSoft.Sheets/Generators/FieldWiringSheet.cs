using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>
/// External (field) wiring diagram, like sheet 8 of the 2024-Parameter sample:
/// the control panel as a block at the top with its terminal points, field devices
/// below, each conductor drawn from the panel terminal down to the device pin, cables
/// marked with a shield ellipse and a spec label (e.g. LiY-CY 2x0.75), and local field
/// wiring (supply, transmitter) routed below the devices.
/// </summary>
public static class FieldWiringSheet
{
    const double PinPitch = 12, BoxH = 16, CableGap = 30;

    /// <summary>A wiring sheet whose devices are all in the field uses this layout.</summary>
    public static bool Applies(Project project, Sheet sheet) =>
        sheet.DeviceTags.Count > 0 &&
        sheet.DeviceTags.All(t => project.Devices.FirstOrDefault(d => d.Tag == t)?.Location == DeviceLocation.Field);

    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var field = sheet.DeviceTags.Select(project.Device).ToList();
        var onSheet = field.Select(f => f.Tag).ToHashSet();
        bool InField(Endpoint e) => onSheet.Contains(e.Owner);

        d.Text((x1 + x2) / 2, y2 - 12, sheet.Title.ToUpperInvariant(), 4, HAlign.Center);

        // Field devices in one row; panel-connected devices first, local-only devices after.
        var panelWires = project.Wires.Where(w => InField(w.From) ^ InField(w.To)).ToList();
        var localWires = project.Wires.Where(w => InField(w.From) && InField(w.To)).ToList();
        var ordered = field.OrderBy(f => panelWires.Any(w => w.From.Owner == f.Tag || w.To.Owner == f.Tag) ? 0 : 1).ToList();

        double deviceTop = y1 + 70;
        double x = x1 + 40;
        var pinAt = new Dictionary<string, Pt>();
        var boxOf = new Dictionary<string, (double X1, double Y1, double X2, double Y2)>();
        foreach (var dev in ordered)
        {
            var pins = dev.Part.Pins;
            double w = Math.Max(34, pins.Count * PinPitch + 8);
            if (dev.Part.Round)
            {
                double r = 7;
                d.Circle(x + r, deviceTop - r, r, Layers.Symbols, 0.4);
                d.Line(x + r - r * 0.7, deviceTop - r - r * 0.7, x + r + r * 0.7, deviceTop - r + r * 0.7, Layers.Symbols, 0.3);
                d.Line(x + r - r * 0.7, deviceTop - r + r * 0.7, x + r + r * 0.7, deviceTop - r - r * 0.7, Layers.Symbols, 0.3);
                d.Text(x + r, deviceTop - 2 * r - 4, dev.Label ?? dev.Part.Description, 2.2, HAlign.Center);
                d.Text(x + r, deviceTop + 2, dev.Tag, 2.5, HAlign.Center, key: $"tag:{dev.Tag}");
                for (int i = 0; i < pins.Count; i++)
                    pinAt[$"{dev.Tag}:{pins[i].Name}"] = new Pt(x + (i == 0 ? 0 : 2 * r), deviceTop - r);
                boxOf[dev.Tag] = (x, deviceTop - 2 * r, x + 2 * r, deviceTop);
                x += 2 * r + CableGap;
                continue;
            }
            d.Rect(x, deviceTop - BoxH, x + w, deviceTop, Layers.Symbols, 0.5);
            d.Text(x + w / 2, deviceTop - BoxH + 3, dev.Label ?? dev.Part.Description, 2.2, HAlign.Center);
            d.Text(x, deviceTop + 8, dev.Tag, 2.5, key: $"tag:{dev.Tag}");
            for (int i = 0; i < pins.Count; i++)
            {
                double px = x + 4 + PinPitch / 2 + i * PinPitch;
                d.Circle(px, deviceTop, 0.9, Layers.Symbols);
                d.Text(px, deviceTop - 5, pins[i].Name, 2.2, HAlign.Center);
                pinAt[$"{dev.Tag}:{pins[i].Name}"] = new Pt(px, deviceTop);
            }
            boxOf[dev.Tag] = (x, deviceTop - BoxH, x + w, deviceTop);
            x += w + CableGap;
        }

        // Panel block across the top with one terminal point above each connected pin.
        double blockBottom = y2 - 70, blockTop = y2 - 30;
        double bx1 = x1 + 25, bx2 = Math.Max(x - CableGap + 15, x1 + 200);
        d.Rect(bx1, blockBottom, bx2, blockTop, Layers.Symbols, 0.5);
        var panelOwners = panelWires.Select(w => InField(w.From) ? w.To.Owner : w.From.Owner).Distinct().ToList();
        d.Text((bx1 + bx2) / 2, (blockBottom + blockTop) / 2 - 2, "CONTROL PANEL  (" + string.Join(", ", panelOwners) + ")", 4, HAlign.Center);

        foreach (var w in panelWires)
        {
            var (fieldEnd, panelEnd) = InField(w.From) ? (w.From, w.To) : (w.To, w.From);
            if (!pinAt.TryGetValue(fieldEnd.ToString(), out var pin)) continue;
            var term = new Pt(pin.X, blockBottom - 6);
            d.Line(new Pt(pin.X, blockBottom), term, Layers.Symbols, 0.25);
            d.Circle(term.X, term.Y, 1, Layers.Symbols, 0.35);
            d.Circle(term.X, term.Y, 0.4, Layers.Symbols, 0.35);
            // Signal marking inside the panel block, terminal reference beside the wire, both vertical.
            d.TextBesideVertical(term.X, blockBottom + 2, Marking(project, panelEnd), 2.0, Layers.CrossRef, $"mark:{panelEnd}");
            d.TextBesideVertical(term.X, term.Y - 16, panelEnd.ToString(), 1.8, Layers.CrossRef, $"ref:{panelEnd}");
            d.Line(term, pin, Layers.Wires, 0.35);
            if (!string.IsNullOrEmpty(w.Colour))
                d.TextBesideVertical(pin.X, pin.Y + 4, w.Colour.ToUpperInvariant(), 2.0, Layers.Text, $"colour:{fieldEnd}");
        }

        // Cables: shield ellipse (drawn as a flat oval) around their conductors plus a spec label.
        foreach (var cable in project.Cables)
        {
            var xs = panelWires.Where(w => w.Cable == cable.Tag)
                .Select(w => pinAt.TryGetValue((InField(w.From) ? w.From : w.To).ToString(), out var p) ? p.X : double.NaN)
                .Where(v => !double.IsNaN(v)).ToList();
            if (xs.Count == 0) continue;
            double cy = (blockBottom - 6 + deviceTop) / 2, cx = (xs.Min() + xs.Max()) / 2;
            double rx = (xs.Max() - xs.Min()) / 2 + 6;
            Oval(d, cx, cy, rx, 1.6);
            double lx = cx - rx - 30, ly = cy + 8;
            d.Rect(lx, ly, lx + 24, ly + 9, Layers.Symbols, 0.25);
            d.Text(lx + 1.5, ly + 5, cable.Type, 2.0, key: $"cable:{cable.Tag}:type");
            string spec = string.IsNullOrEmpty(cable.CoreSize) ? $"{cable.Cores}C" : $"{cable.Cores}x{cable.CoreSize.Replace(" mm²", "")}";
            d.Text(lx + 1.5, ly + 1.5, spec, 2.0, key: $"cable:{cable.Tag}:spec");
            d.Text(lx, ly + 11, cable.Tag, 2.0, key: $"cable:{cable.Tag}");
            d.Line(new Pt(lx + 24, ly + 4.5), new Pt(cx - rx * 0.6, cy + 0.8), Layers.Symbols, 0.18);
        }

        // Local field wiring: route below the device row.
        double channel = deviceTop - BoxH - 12;
        int lane = 0;
        foreach (var w in localWires)
        {
            if (!pinAt.TryGetValue(w.From.ToString(), out var a) || !pinAt.TryGetValue(w.To.ToString(), out var b)) continue;
            double cy = channel - lane++ * 6;
            var pa = StartDown(a, boxOf[w.From.Owner], lane);
            var pb = StartDown(b, boxOf[w.To.Owner], lane);
            Polyline(d, pa);
            Polyline(d, pb);
            d.Line(pa[^1], new Pt(pa[^1].X, cy), Layers.Wires);
            d.Line(new Pt(pa[^1].X, cy), new Pt(pb[^1].X, cy), Layers.Wires);
            d.Line(new Pt(pb[^1].X, cy), pb[^1], Layers.Wires);
            d.Text((pa[^1].X + pb[^1].X) / 2, cy + 0.8, w.Number, 1.8, HAlign.Center, key: $"wire:{w.Number}");
        }
    }

    /// <summary>
    /// Orthogonal path from a pin to the point where the wire can drop straight down past its box:
    /// pins on the top edge go up, then sideways clear of the box; side pins go sideways.
    /// </summary>
    static List<Pt> StartDown(Pt pin, (double X1, double Y1, double X2, double Y2) box, int lane)
    {
        bool leftHalf = pin.X - box.X1 < box.X2 - pin.X;
        double sideX = leftHalf ? box.X1 - 4 - lane * 2 : box.X2 + 4 + lane * 2;
        bool onTop = Math.Abs(pin.Y - box.Y2) < 0.01;
        if (!onTop) return [pin, new Pt(sideX, pin.Y)];
        double up = pin.Y + 4 + lane * 2;
        return [pin, new Pt(pin.X, up), new Pt(sideX, up)];
    }

    static void Polyline(SheetDrawing d, List<Pt> pts)
    {
        for (int i = 1; i < pts.Count; i++) d.Line(pts[i - 1], pts[i], Layers.Wires);
    }

    static string Marking(Project project, Endpoint panelEnd)
    {
        var strip = project.TerminalStrips.FirstOrDefault(t => t.Tag == panelEnd.Owner);
        if (strip is null) return panelEnd.Point;
        string pt = panelEnd.Point;
        int level = pt.EndsWith('L') ? 1 : 0;
        return int.TryParse(pt.TrimEnd('U', 'L'), out int n) ? strip.MarkingOf(n, level) : pt;
    }

    static void Oval(SheetDrawing d, double cx, double cy, double rx, double ry)
    {
        const int n = 36;
        for (int i = 0; i < n; i++)
        {
            double a0 = 2 * Math.PI * i / n, a1 = 2 * Math.PI * (i + 1) / n;
            d.Line(cx + rx * Math.Cos(a0), cy + ry * Math.Sin(a0), cx + rx * Math.Cos(a1), cy + ry * Math.Sin(a1), Layers.Symbols, 0.25);
        }
    }
}
