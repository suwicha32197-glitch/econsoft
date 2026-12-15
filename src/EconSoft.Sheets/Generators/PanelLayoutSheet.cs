using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>
/// Panel layout: enclosure door view on the left, backplate with device footprints on
/// the right. Drawn to a standard scale; dimension text always shows real mm.
/// </summary>
public static class PanelLayoutSheet
{
    static readonly int[] StandardScales = [1, 2, 3, 4, 5, 8, 10, 15, 20, 25, 50];

    public static int ChooseScale(Project project, double areaW, double areaH)
    {
        var e = project.Enclosure;
        // Two views side by side plus room for dimensions.
        double needW = (e.Width + e.Width) * 1.0, needH = e.Height;
        foreach (var s in StandardScales)
            if (needW / s + 60 <= areaW && needH / s + 30 <= areaH) return s;
        return StandardScales[^1];
    }

    /// <summary>Where the two views sit on the sheet: door origin, backplate origin and drawing factor (sheet mm per real mm).</summary>
    public sealed record Placement(double DoorX, double BaseY, double PlateX, double PlateY, double K, int Scale);

    public static Placement Locate(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var e = project.Enclosure;
        int scale = ChooseScale(project, x2 - x1, y2 - y1);
        double k = 1.0 / scale;
        double gap = ((x2 - x1) - 2 * e.Width * k) / 3;
        double baseY = y1 + ((y2 - y1) - e.Height * k) / 2;
        double dx = x1 + gap;
        double bx = dx + e.Width * k + (dx - x1);
        return new(dx, baseY, bx + (e.Width - e.BackplateWidth) / 2 * k, baseY + (e.Height - e.BackplateHeight) / 2 * k, k, scale);
    }

    /// <summary>Real-size footprint of a device or terminal strip, as sheet rectangle.</summary>
    public static IEnumerable<(string Tag, double X1, double Y1, double X2, double Y2)> Footprints(Project project, Placement g)
    {
        foreach (var dev in project.Devices.Where(v => v.Location != DeviceLocation.Field && v.OnLayout))
        {
            double ox = dev.Location == DeviceLocation.Door ? g.DoorX : g.PlateX, oy = dev.Location == DeviceLocation.Door ? g.BaseY : g.PlateY;
            double w = dev.Part.Width * g.K, h = (dev.Part.Round ? dev.Part.Width : dev.Part.Height) * g.K;
            yield return (dev.Tag, ox + dev.X * g.K, oy + dev.Y * g.K, ox + dev.X * g.K + w, oy + dev.Y * g.K + h);
        }
        foreach (var tb in project.TerminalStrips)
            yield return (tb.Tag, g.PlateX + tb.X * g.K, g.PlateY + tb.Y * g.K,
                g.PlateX + (tb.X + tb.Count * tb.Part.Width) * g.K, g.PlateY + (tb.Y + tb.Part.Height) * g.K);
    }

    public static string? ItemAt(Project project, Placement g, Pt p) =>
        Footprints(project, g).LastOrDefault(f => p.X >= f.X1 && p.X <= f.X2 && p.Y >= f.Y1 && p.Y <= f.Y2).Tag;

    /// <summary>Sheet point to real panel position: on the door if it falls inside the front view, else on the backplate.</summary>
    public static (DeviceLocation Location, double X, double Y) ToPanel(Project project, Placement g, Pt p)
    {
        var e = project.Enclosure;
        bool onDoor = p.X >= g.DoorX && p.X <= g.DoorX + e.Width * g.K && p.Y >= g.BaseY && p.Y <= g.BaseY + e.Height * g.K;
        return onDoor
            ? (DeviceLocation.Door, (p.X - g.DoorX) / g.K, (p.Y - g.BaseY) / g.K)
            : (DeviceLocation.Backplate, (p.X - g.PlateX) / g.K, (p.Y - g.PlateY) / g.K);
    }

    public static void Draw(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var e = project.Enclosure;
        var g = Locate(d, project);
        int scale = g.Scale;
        double k = g.K;
        double baseY = g.BaseY;

        // Door (front) view.
        double dx = g.DoorX;
        d.Rect(dx, baseY, dx + e.Width * k, baseY + e.Height * k, Layers.Outline, 0.5);
        d.Text(dx + e.Width * k / 2, baseY + e.Height * k + 13, "FRONT VIEW", 3, HAlign.Center);
        d.Dim(new(dx, baseY + e.Height * k), new(dx + e.Width * k, baseY + e.Height * k), 5, $"{e.Width:0}");
        d.Dim(new(dx, baseY), new(dx, baseY + e.Height * k), -5, $"{e.Height:0}");
        foreach (var dev in project.Devices.Where(v => v.Location == DeviceLocation.Door && v.OnLayout))
            DrawDevice(d, dev, dx + dev.X * k, baseY + dev.Y * k, k);
        if (e.Handle is { } hd)
        {
            d.Rect(dx + hd.X * k, baseY + hd.Y * k, dx + (hd.X + hd.W) * k, baseY + (hd.Y + hd.H) * k, Layers.Outline, 0.35);
            d.Circle(dx + (hd.X + hd.W / 2) * k, baseY + (hd.Y + hd.H * 0.55) * k, hd.W * 0.25 * k, Layers.Outline, 0.25);
        }

        // Backplate view inside the enclosure outline.
        double bx = dx + e.Width * k + (dx - x1);
        d.Rect(bx, baseY, bx + e.Width * k, baseY + e.Height * k, Layers.Outline, 0.5);
        double px = bx + (e.Width - e.BackplateWidth) / 2 * k;
        double py = baseY + (e.Height - e.BackplateHeight) / 2 * k;
        d.Rect(px, py, px + e.BackplateWidth * k, py + e.BackplateHeight * k, Layers.Outline, 0.35);
        d.Text(bx + e.Width * k / 2, baseY + e.Height * k + 13, "BACKPLATE", 3, HAlign.Center);
        d.Dim(new(px, py + e.BackplateHeight * k), new(px + e.BackplateWidth * k, py + e.BackplateHeight * k),
            (baseY + e.Height * k - (py + e.BackplateHeight * k)) + 5, $"{e.BackplateWidth:0}");
        d.Dim(new(px + e.BackplateWidth * k, py), new(px + e.BackplateWidth * k, py + e.BackplateHeight * k),
            (bx + e.Width * k - (px + e.BackplateWidth * k)) + 5, $"{e.BackplateHeight:0}");

        foreach (var duct in e.Ducts)
        {
            double ax = px + duct.X * k, ay = py + duct.Y * k, bx2 = ax + duct.W * k, by2 = ay + duct.H * k;
            d.Rect(ax, ay, bx2, by2, Layers.Outline, 0.18);
        }
        foreach (var dev in project.Devices.Where(v => v.Location == DeviceLocation.Backplate && v.OnLayout))
            DrawDevice(d, dev, px + dev.X * k, py + dev.Y * k, k);
        foreach (var tb in project.TerminalStrips)
        {
            double w = tb.Count * tb.Part.Width * k;
            DrawFootprint(d, tb.Tag, px + tb.X * k, py + tb.Y * k, w, tb.Part.Height * k);
            // Terminal pitch marks.
            for (int i = 1; i < tb.Count; i++)
            {
                double tx = px + tb.X * k + i * tb.Part.Width * k;
                d.Line(tx, py + tb.Y * k, tx, py + (tb.Y + tb.Part.Height) * k, Layers.Symbols, 0.13);
            }
        }

        d.Text(x2 - 2, y1 + 2, $"SCALE 1:{scale}  (dimensions in mm)", 2.5, HAlign.Right);
    }

    static void DrawDevice(SheetDrawing d, Device dev, double x, double y, double k)
    {
        double w = dev.Part.Width * k, h = dev.Part.Height * k;
        if (dev.Part.Outline.Count > 0)
        {
            // Outline imported from the maker's DXF, drawn at true size.
            foreach (var s in dev.Part.Outline)
                d.Line(x + s.X1 * k, y + s.Y1 * k, x + s.X2 * k, y + s.Y2 * k, Layers.Symbols, 0.25);
            d.Text(x + w / 2, y + h + 1, dev.Tag, 2.5, HAlign.Center, key: $"tag:{dev.Tag}");
            return;
        }
        if (dev.Part.Round)
        {
            d.Circle(x + w / 2, y + w / 2, w / 2, Layers.Symbols, 0.35);
            d.Circle(x + w / 2, y + w / 2, w * 0.35, Layers.Symbols, 0.25);
            d.Text(x + w / 2, y + w + 1, dev.Tag, 2.0, HAlign.Center, key: $"tag:{dev.Tag}");
            return;
        }
        DrawFootprint(d, dev.Tag, x, y, w, h);
    }

    static void DrawFootprint(SheetDrawing d, string tag, double x, double y, double w, double h)
    {
        d.Rect(x, y, x + w, y + h, Layers.Symbols, 0.35);
        const double th = 2.5;
        // Narrow parts (PLC cards) get their tag written vertically inside the outline.
        if (tag.Length * th * 0.9 > w + 2)
            d.Text(x + w / 2 + th / 2, y + 2, tag, Math.Min(th, w * 0.6), HAlign.Left, 90, key: $"tag:{tag}");
        else
            d.Text(x + w / 2, y + h + 1, tag, th, HAlign.Center, key: $"tag:{tag}");
    }
}
