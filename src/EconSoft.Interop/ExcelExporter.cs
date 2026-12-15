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

        foreach (var ws in wb.Worksheets)
        {
            ws.Row(1).Style.Font.Bold = true;
            ws.Columns().AdjustToContents();
        }
        wb.SaveAs(path);
    }
}
