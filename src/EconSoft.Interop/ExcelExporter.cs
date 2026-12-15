using ClosedXML.Excel;
using EconSoft.Core.Model;

namespace EconSoft.Interop;

/// <summary>Exports the Material list and wire list to one Excel workbook.</summary>
public static class ExcelExporter
{
    public static void Export(Project project, string path)
    {
        using var wb = new XLWorkbook();

        var m = wb.AddWorksheet("Material list");
        string[] mh = ["Item", "Tag", "Maker", "Part No.", "Description", "Qty", "Unit"];
        for (int i = 0; i < mh.Length; i++) m.Cell(1, i + 1).Value = mh[i];
        int r = 2;
        foreach (var line in ProjectLists.Material(project))
        {
            m.Cell(r, 1).Value = line.Item;
            m.Cell(r, 2).Value = line.Tags;
            m.Cell(r, 3).Value = line.Brand;
            m.Cell(r, 4).Value = line.PartNo;
            m.Cell(r, 5).Value = line.Description;
            m.Cell(r, 6).Value = line.Quantity;
            m.Cell(r, 7).Value = line.Unit;
            r++;
        }

        var w = wb.AddWorksheet("Wire list");
        string[] wh = ["Wire No.", "From", "To", "Size", "Colour", "Drawn on sheet"];
        for (int i = 0; i < wh.Length; i++) w.Cell(1, i + 1).Value = wh[i];
        r = 2;
        foreach (var row in ProjectLists.WireList(project))
        {
            w.Cell(r, 1).Value = row.Number;
            w.Cell(r, 2).Value = row.From;
            w.Cell(r, 3).Value = row.To;
            w.Cell(r, 4).Value = row.Size;
            w.Cell(r, 5).Value = row.Colour;
            w.Cell(r, 6).Value = row.UsedOn;
            r++;
        }

        var s = wb.AddWorksheet("Material summary");
        string[] sh = ["Category", "Maker", "Part No. / Spec", "Description", "Qty", "Unit", "Tags / note"];
        for (int i = 0; i < sh.Length; i++) s.Cell(1, i + 1).Value = sh[i];
        r = 2;
        foreach (var line in ProjectSummaries.MaterialSummary(project))
        {
            s.Cell(r, 1).Value = line.Category;
            s.Cell(r, 2).Value = line.Brand;
            s.Cell(r, 3).Value = line.PartNo;
            s.Cell(r, 4).Value = line.Description;
            s.Cell(r, 5).Value = line.Quantity;
            s.Cell(r, 6).Value = line.Unit;
            s.Cell(r, 7).Value = line.Note;
            r++;
        }

        var c = wb.AddWorksheet("Cable summary");
        string[] ch = ["Cable", "Type", "Cores x size", "Shield", "From", "To", "Length m"];
        for (int i = 0; i < ch.Length; i++) c.Cell(1, i + 1).Value = ch[i];
        r = 2;
        foreach (var row in ProjectSummaries.CableList(project))
        {
            c.Cell(r, 1).Value = row.Tag;
            c.Cell(r, 2).Value = row.Type;
            c.Cell(r, 3).Value = row.Spec;
            c.Cell(r, 4).Value = row.Shielded ? "Yes" : "No";
            c.Cell(r, 5).Value = row.From;
            c.Cell(r, 6).Value = row.To;
            c.Cell(r, 7).Value = row.LengthM;
            r++;
        }
        r += 1;
        c.Cell(r, 1).Value = "Total by cable spec";
        c.Cell(r, 1).Style.Font.Bold = true;
        r++;
        string[] th = ["Type", "Cores x size", "Shield", "Count", "Total m"];
        for (int i = 0; i < th.Length; i++) { c.Cell(r, i + 1).Value = th[i]; c.Cell(r, i + 1).Style.Font.Bold = true; }
        r++;
        foreach (var t in ProjectSummaries.CableTotals(project))
        {
            c.Cell(r, 1).Value = t.Type;
            c.Cell(r, 2).Value = t.Spec;
            c.Cell(r, 3).Value = t.Shielded ? "Yes" : "No";
            c.Cell(r, 4).Value = t.Count;
            c.Cell(r, 5).Value = t.TotalLengthM;
            r++;
        }

        foreach (var ws in wb.Worksheets)
        {
            ws.Row(1).Style.Font.Bold = true;
            ws.Columns().AdjustToContents();
        }
        wb.SaveAs(path);
    }
}
