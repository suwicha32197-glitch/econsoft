using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets.Generators;

/// <summary>High-level wiring: devices as blocks, one line per connected pair, labelled with the wire count.</summary>
public static class HighLevelSheet
{
    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var tags = sheet.DeviceTags.Count > 0
            ? sheet.DeviceTags
            : project.Devices.Select(x => x.Tag).Concat(project.TerminalStrips.Select(t => t.Tag)).ToList();

        int perRow = 5;
        double colW = (x2 - x1) / perRow, rowH = 45, bw = 40, bh = 16;
        var centre = new Dictionary<string, Pt>();
        for (int i = 0; i < tags.Count; i++)
        {
            double cx = x1 + colW * (i % perRow) + colW / 2;
            double cy = y2 - 25 - rowH * (i / perRow);
            centre[tags[i]] = new Pt(cx, cy);
            d.Rect(cx - bw / 2, cy - bh / 2, cx + bw / 2, cy + bh / 2, Layers.Symbols, 0.5);
            d.Text(cx, cy + 1, tags[i], 3, HAlign.Center);
            var desc = project.Devices.FirstOrDefault(x => x.Tag == tags[i])?.Part.PartNo
                       ?? project.TerminalStrips.FirstOrDefault(t => t.Tag == tags[i])?.Part.PartNo ?? "";
            d.Text(cx, cy - 4, desc, 2, HAlign.Center);
        }

        var pairs = project.Wires
            .Where(w => w.From.Owner != w.To.Owner && centre.ContainsKey(w.From.Owner) && centre.ContainsKey(w.To.Owner))
            .GroupBy(w => string.CompareOrdinal(w.From.Owner, w.To.Owner) < 0 ? (w.From.Owner, w.To.Owner) : (w.To.Owner, w.From.Owner));
        foreach (var g in pairs)
        {
            var a = centre[g.Key.Item1];
            var b = centre[g.Key.Item2];
            var (pa, pb) = (EdgePoint(a, b, bw, bh), EdgePoint(b, a, bw, bh));
            d.Line(pa, pb, Layers.Wires, 0.35);
            d.Text((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2 + 1, $"{g.Count()}w", 2, HAlign.Center);
        }
    }

    static Pt EdgePoint(Pt from, Pt to, double bw, double bh)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return from;
        double sx = Math.Abs(dx) < 1e-9 ? double.MaxValue : (bw / 2) / Math.Abs(dx);
        double sy = Math.Abs(dy) < 1e-9 ? double.MaxValue : (bh / 2) / Math.Abs(dy);
        double s = Math.Min(sx, sy);
        return new Pt(from.X + dx * s, from.Y + dy * s);
    }
}

/// <summary>Cabling diagram: cables between devices with tag, type, cores and shield mark.</summary>
public static class CablingSheet
{
    public static void Draw(SheetDrawing d, Project project, Sheet sheet)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        var cables = project.Cables
            .Where(c => sheet.DeviceTags.Count == 0 || sheet.DeviceTags.Contains(c.FromDevice) || sheet.DeviceTags.Contains(c.ToDevice))
            .ToList();
        double y = y2 - 20, bw = 50, bh = 14;
        double lx = x1 + 20, rx = x2 - 20 - bw;
        foreach (var c in cables)
        {
            Box(d, project, c.FromDevice, lx, y, bw, bh);
            Box(d, project, c.ToDevice, rx, y, bw, bh);
            double cy = y - bh / 2;
            d.Line(lx + bw, cy, rx, cy, Layers.Wires, 0.5);
            double mx = (lx + bw + rx) / 2;
            if (c.Shielded) d.Circle(mx, cy, 4, Layers.Symbols, 0.25);
            d.Text(mx, cy + 6, $"{c.Tag}  {c.Type}", 2.5, HAlign.Center);
            d.Text(mx, cy - 8, $"{c.Cores} cores{(c.Shielded ? ", shielded" : "")}", 2.2, HAlign.Center);
            y -= 32;
            if (y < y1 + 20) break;
        }
    }

    static void Box(SheetDrawing d, Project p, string tag, double x, double yTop, double w, double h)
    {
        d.Rect(x, yTop - h, x + w, yTop, Layers.Symbols, 0.5);
        d.Text(x + w / 2, yTop - h / 2 + 1, tag, 3, HAlign.Center);
        var dev = p.Devices.FirstOrDefault(v => v.Tag == tag);
        if (dev is not null) d.Text(x + w / 2, yTop - h / 2 - 3.5, dev.Label ?? dev.Part.PartNo, 2, HAlign.Center);
    }
}

/// <summary>Component list (Material list) and wire list sheets.</summary>
public static class ListSheets
{
    public static void DrawComponentList(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        d.Text((x1 + x2) / 2, y2 - 10, "COMPONENT LIST", 4, HAlign.Center);
        var rows = ProjectLists.Material(project).Select(m => new[]
        {
            m.Item.ToString(), m.Tags, m.Brand, m.PartNo, m.Description, m.Quantity.ToString("0.##"), m.Unit,
        });
        Draw.Table(d, x1 + 5, y2 - 16, [12, 40, 30, 50, 150, 18, 18],
            ["Item", "Tag", "Maker", "Part No.", "Description", "Qty", "Unit"], rows,
            maxRows: (int)((y2 - 16 - y1 - 10) / 6) - 1);
    }

    public static void DrawWireList(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        d.Text((x1 + x2) / 2, y2 - 10, "WIRE LIST", 4, HAlign.Center);
        var rows = ProjectLists.WireList(project).Select(w => new[] { w.Number, w.From, w.To, w.Size, w.Colour, w.UsedOn });
        Draw.Table(d, x1 + 5, y2 - 16, [30, 60, 60, 30, 30, 60],
            ["Wire No.", "From", "To", "Size", "Colour", "Drawn on sheet"], rows,
            rowH: 5, textH: 2.2, maxRows: (int)((y2 - 16 - y1 - 10) / 5) - 1);
    }

    public static void DrawMaterialSummary(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        d.Text((x1 + x2) / 2, y2 - 10, "MATERIAL SUMMARY", 4, HAlign.Center);
        var rows = ProjectSummaries.MaterialSummary(project).Select(m => new[]
        {
            m.Category, m.Brand, m.PartNo, m.Description, m.Quantity.ToString("0.##"), m.Unit, m.Note,
        });
        Draw.Table(d, x1 + 5, y2 - 16, [32, 22, 44, 100, 16, 12, 150],
            ["Category", "Maker", "Part No. / Spec", "Description", "Qty", "Unit", "Tags / note"], rows,
            rowH: 5.5, textH: 2.2, maxRows: (int)((y2 - 16 - y1 - 14) / 5.5) - 1);
        d.Text(x1 + 5, y1 + 4, $"Wire lengths without an entered value are estimated from the panel layout + {ProjectSummaries.WireAllowanceM:0.0} m allowance per wire.", 2.2);
    }

    public static void DrawCableList(SheetDrawing d, Project project)
    {
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(d);
        d.Text((x1 + x2) / 2, y2 - 10, "CABLE SPEC SUMMARY", 4, HAlign.Center);
        var rows = ProjectSummaries.CableList(project).Select(c => new[]
        {
            c.Tag, c.Type, c.Spec, c.Shielded ? "Yes" : "No", c.From, c.To, c.LengthM > 0 ? c.LengthM.ToString("0.#") : "-",
        });
        double y = Draw.Table(d, x1 + 5, y2 - 16, [24, 70, 40, 18, 30, 30, 22],
            ["Cable", "Type", "Cores x size", "Shield", "From", "To", "Length m"], rows, rowH: 5.5, textH: 2.3);

        d.Text(x1 + 5, y - 10, "TOTAL BY CABLE SPEC", 3);
        var totals = ProjectSummaries.CableTotals(project).Select(t => new[]
        {
            t.Type, t.Spec, t.Shielded ? "Yes" : "No", t.Count.ToString(), t.TotalLengthM.ToString("0.#"),
        });
        Draw.Table(d, x1 + 5, y - 14, [70, 40, 18, 18, 30],
            ["Type", "Cores x size", "Shield", "Count", "Total m"], totals, rowH: 5.5, textH: 2.3);
    }
}
