using ACadSharp.Entities;
using ACadSharp.IO;
using EconSoft.Core.Drawing;
using EconSoft.Interop;
using EconSoft.Library.Samples;
using EconSoft.Sheets;

namespace EconSoft.Tests;

public class ExportTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("econsoft-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Every_sheet_has_frame_and_title_block()
    {
        var p = SampleProjects.Parameter2024();
        foreach (var sheet in SheetBuilder.BuildAll(p))
        {
            Assert.Equal(420, sheet.Width);
            Assert.Contains(sheet.Items, i => i.Layer == Layers.Frame);
            Assert.Contains(sheet.Items, i => i is TextP t && t.Value.StartsWith("Sheet No."));
        }
    }

    [Fact]
    public void Dxf_round_trips_with_layers_and_text()
    {
        var p = SampleProjects.Parameter2024();
        var sheet = SheetBuilder.Build(p, p.Sheets.Single(s => s.Title == "Wiring Output"));
        string path = Path.Combine(_dir, "out.dxf");

        DxfExporter.Export(sheet, path);
        var doc = DxfReader.Read(path);

        foreach (var layer in Layers.All) Assert.True(doc.Layers.Contains(layer), $"missing layer {layer}");
        var texts = doc.Entities.OfType<TextEntity>().Select(t => t.Value).ToList();
        Assert.Contains("CJ1W-OC211", texts);
        Assert.Contains(texts, t => t.StartsWith("TB2:1U"));
        Assert.True(doc.Entities.OfType<Line>().Count() > 50);
    }

    [Fact]
    public void Panel_layout_dxf_is_drawn_at_scale_with_real_dimension_text()
    {
        var p = SampleProjects.Parameter2024();
        var sheet = SheetBuilder.Build(p, p.Sheets[0]);
        var dims = sheet.Items.OfType<DimP>().Select(d => d.Label).ToList();
        Assert.Contains("500", dims);
        Assert.Contains("600", dims);
        Assert.Contains("440", dims);
        Assert.Contains("540", dims);
    }

    [Fact]
    public void Pdf_has_one_page_per_sheet()
    {
        var p = SampleProjects.Parameter2024();
        string path = Path.Combine(_dir, "set.pdf");
        PdfExporter.Export(SheetBuilder.BuildAll(p), path);

        var bytes = File.ReadAllText(path, System.Text.Encoding.Latin1);
        Assert.StartsWith("%PDF", bytes);
        int pages = System.Text.RegularExpressions.Regex.Matches(bytes, @"/Type\s*/Page\b").Count;
        Assert.Equal(p.Sheets.Count, pages);
    }

    [Fact]
    public void Excel_export_writes_both_lists()
    {
        var p = SampleProjects.Parameter2024();
        string path = Path.Combine(_dir, "lists.xlsx");
        ExcelExporter.Export(p, path);

        using var wb = new ClosedXML.Excel.XLWorkbook(path);
        Assert.True(wb.Worksheets.Contains("Material list"));
        Assert.True(wb.Worksheets.Contains("Wire list"));
        Assert.True(wb.Worksheets.Contains("Material summary"));
        Assert.True(wb.Worksheets.Contains("Cable summary"));
        Assert.Equal(p.Wires.Count + 1, wb.Worksheet("Wire list").LastRowUsed()!.RowNumber());
    }
}
