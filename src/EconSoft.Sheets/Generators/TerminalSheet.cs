using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>
/// Terminal diagram: one marking table per terminal strip. Two-level strips get an
/// upper and a lower row. Markings are written vertically, as in the sample.
/// </summary>
public static class TerminalSheet
{
    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var strips = sheet.DeviceTags.Count > 0
            ? project.TerminalStrips.Where(s => sheet.DeviceTags.Contains(s.Tag)).ToList()
            : project.TerminalStrips;

        d.Text((x1 + x2) / 2, y2 - 10, "TERMINAL LAYOUT", 4, HAlign.Center);
        double y = y2 - 18;
        const double numH = 6, markH = 26, labelW = 22;

        foreach (var tb in strips)
        {
            double cw = Math.Min(9, (x2 - x1 - 10 - labelW) / tb.Count);
            double left = x1 + 5;
            int levels = tb.TwoLevel ? 2 : 1;
            for (int level = 0; level < levels; level++)
            {
                string name = tb.TwoLevel ? $"{tb.Tag}({(level == 0 ? "UP" : "LOW")})" : tb.Tag;
                double top = y, mid = y - markH, bottom = mid - numH;
                d.Rect(left, bottom, left + labelW + cw * tb.Count, top, Layers.Symbols, 0.35);
                d.Line(left + labelW, mid, left + labelW + cw * tb.Count, mid, Layers.Symbols, 0.18);
                d.Line(left + labelW, bottom, left + labelW, top, Layers.Symbols, 0.35);
                d.Text(left + 1.5, mid + 2, "MARKING", 2.2);
                d.Text(left + 1.5, bottom + 1.8, name, 2.2);
                for (int n = 1; n <= tb.Count; n++)
                {
                    double cx = left + labelW + cw * (n - 1);
                    if (n > 1) d.Line(cx, bottom, cx, top, Layers.Symbols, 0.18);
                    d.Text(cx + cw / 2, bottom + 1.8, n.ToString(), 2.2, HAlign.Center);
                    var mark = tb.MarkingOf(n, level);
                    if (mark.Length > 0) d.Text(cx + cw / 2 + 0.9, mid + 1.5, mark, 2.0, HAlign.Left, 90);
                }
                y = bottom - 4;
            }
            y -= 6;
            if (y < y1 + 20) break; // prototype: no overflow to a second sheet yet
        }
    }
}
