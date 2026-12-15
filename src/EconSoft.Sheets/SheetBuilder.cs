using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Sheets.Generators;

namespace EconSoft.Sheets;

/// <summary>Builds the vector drawing of any sheet from project data.</summary>
public static class SheetBuilder
{
    public static SheetDrawing Build(Project project, Sheet sheet)
    {
        var d = SheetFrame.Create(project, sheet);
        if (sheet.IsHandDrawn && sheet.Type is SheetType.FreeDrawing or SheetType.WiringDiagram or SheetType.HighLevelWiring or SheetType.CablingDiagram)
        {
            ManualSheet.Draw(d, project, sheet);
            ApplyLabelOffsets(d, sheet);
            return d;
        }
        switch (sheet.Type)
        {
            case SheetType.PanelLayout: PanelLayoutSheet.Draw(d, project); break;
            case SheetType.TerminalDiagram: TerminalSheet.Draw(d, project, sheet); break;
            case SheetType.WiringDiagram when FieldWiringSheet.Applies(project, sheet): FieldWiringSheet.Draw(d, project, sheet); break;
            case SheetType.WiringDiagram: WiringSheet.Draw(d, project, sheet); break;
            case SheetType.HighLevelWiring: HighLevelSheet.Draw(d, project, sheet); break;
            case SheetType.CablingDiagram: CablingSheet.Draw(d, project, sheet); break;
            case SheetType.ComponentList: ListSheets.DrawComponentList(d, project); break;
            case SheetType.WireList: ListSheets.DrawWireList(d, project); break;
            case SheetType.MaterialSummary: ListSheets.DrawMaterialSummary(d, project); break;
            case SheetType.CableList: ListSheets.DrawCableList(d, project); break;
            case SheetType.FreeDrawing: break;
        }
        ApplyLabelOffsets(d, sheet);
        return d;
    }

    /// <summary>Moves labels the engineer dragged; everything else stays where the generator put it.</summary>
    static void ApplyLabelOffsets(SheetDrawing d, Sheet sheet)
    {
        if (sheet.LabelOffsets.Count == 0) return;
        for (int i = 0; i < d.Items.Count; i++)
            if (d.Items[i] is TextP { Key: { } key } t && sheet.LabelOffsets.TryGetValue(key, out var off))
                d.Items[i] = t with { At = t.At.Offset(off.Dx, off.Dy) };
    }

    public static IReadOnlyList<SheetDrawing> BuildAll(Project project) =>
        project.Sheets.Select(s => Build(project, s)).ToList();
}

/// <summary>Helpers shared by the generators.</summary>
internal static class Draw
{
    /// <summary>Simple ruled table. Returns the y of the bottom edge.</summary>
    public static double Table(SheetDrawing d, double x, double yTop, double[] widths, string[] header, IEnumerable<string[]> rows,
        double rowH = 6, double textH = 2.5, int maxRows = int.MaxValue)
    {
        // Shrink columns proportionally when the table is wider than the drawing area.
        var (_, _, areaX2, _) = SheetFrame.DrawingArea(d);
        double maxW = areaX2 - x - 2;
        if (widths.Sum() > maxW) widths = widths.Select(w => w * maxW / widths.Sum()).ToArray();
        double total = widths.Sum();
        var all = rows.ToList();
        int shown = Math.Min(all.Count, maxRows);
        double y = yTop;
        void Row(string[] cells, bool bold)
        {
            double cx = x;
            d.Line(x, y - rowH, x + total, y - rowH, Layers.Symbols, bold ? 0.5 : 0.18);
            for (int i = 0; i < widths.Length; i++)
            {
                d.Text(cx + 1.2, y - rowH + (rowH - textH) / 2, i < cells.Length ? cells[i] : "", textH);
                cx += widths[i];
            }
            y -= rowH;
        }
        d.Line(x, yTop, x + total, yTop, Layers.Symbols, 0.5);
        Row(header, true);
        foreach (var r in all.Take(shown)) Row(r, false);
        double cxl = x;
        d.Line(x, yTop, x, y, Layers.Symbols, 0.35);
        foreach (var w in widths) { cxl += w; d.Line(cxl, yTop, cxl, y, Layers.Symbols, 0.35); }
        if (shown < all.Count)
            d.Text(x, y - 5, $"{all.Count - shown} more rows continue on the next sheet (pagination not yet implemented).", 2.5);
        return y;
    }

    /// <summary>Text for an off-sheet cross reference, e.g. "/5.C3".</summary>
    public static string XRef(int sheetNo, string grid) => $"/{sheetNo}.{grid}";
}
