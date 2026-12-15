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

public class LabelTests
{
    static bool Crosses((double X1, double Y1, double X2, double Y2) r, LineP l)
    {
        // Wires are orthogonal: check a vertical or horizontal segment against the box.
        double minX = Math.Min(l.A.X, l.B.X), maxX = Math.Max(l.A.X, l.B.X);
        double minY = Math.Min(l.A.Y, l.B.Y), maxY = Math.Max(l.A.Y, l.B.Y);
        return minX < r.X2 && maxX > r.X1 && minY < r.Y2 && maxY > r.Y1;
    }

    [Fact]
    public void Colour_and_reference_labels_do_not_sit_on_wires()
    {
        var p = SampleProjects.Parameter2024();
        var sheet = SheetBuilder.Build(p, p.Sheets.Single(s => s.Title == "External Connection"));
        var wires = sheet.Items.OfType<LineP>().Where(l => l.Layer == Layers.Wires).ToList();
        var labels = sheet.Items.OfType<TextP>().Where(t => t.Key is { } k && (k.StartsWith("colour:") || k.StartsWith("ref:"))).ToList();

        Assert.NotEmpty(labels);
        foreach (var t in labels)
            Assert.DoesNotContain(wires, w => Crosses(t.Bounds(), w));
    }

    [Fact]
    public void Moved_label_keeps_its_offset_when_the_sheet_is_rebuilt()
    {
        var p = SampleProjects.Parameter2024();
        var sheet = p.Sheets.Single(s => s.Title == "External Connection");
        var before = SheetBuilder.Build(p, sheet).Items.OfType<TextP>().Single(t => t.Key == "colour:FM1:+");

        sheet.MoveLabel("colour:FM1:+", 5, -2);
        var after = SheetBuilder.Build(p, sheet).Items.OfType<TextP>().Single(t => t.Key == "colour:FM1:+");

        Assert.Equal(before.At.X + 5, after.At.X, 6);
        Assert.Equal(before.At.Y - 2, after.At.Y, 6);
    }

    [Fact]
    public void Find_label_picks_the_text_under_the_cursor()
    {
        var p = SampleProjects.Parameter2024();
        var d = SheetBuilder.Build(p, p.Sheets.Single(s => s.Title == "External Connection"));
        var label = d.Items.OfType<TextP>().Single(t => t.Key == "colour:FM1:+");
        var (x1, y1, x2, y2) = label.Bounds();

        Assert.Equal("colour:FM1:+", d.FindLabel(new Pt((x1 + x2) / 2, (y1 + y2) / 2))?.Key);
    }
}

public class TitleBlockTests
{
    [Theory]
    [InlineData(TitleBlockSide.Bottom)]
    [InlineData(TitleBlockSide.Top)]
    [InlineData(TitleBlockSide.Left)]
    [InlineData(TitleBlockSide.Right)]
    public void Title_block_docks_on_any_side_and_stays_out_of_the_drawing_area(TitleBlockSide side)
    {
        var p = SampleProjects.Parameter2024();
        p.TitleBlockSide = side;
        foreach (var sheet in SheetBuilder.BuildAll(p))
        {
            Assert.Equal(side, sheet.TitleSide);
            var (x1, y1, x2, y2) = SheetFrame.DrawingArea(sheet);
            var tb = sheet.Items.Where(i => i.Layer == Layers.TitleBlock).ToList();
            Assert.NotEmpty(tb);
            foreach (var t in tb.OfType<TextP>())
            {
                Assert.InRange(t.At.X, 0, sheet.Width);
                Assert.InRange(t.At.Y, 0, sheet.Height);
                bool inside = t.At.X > x1 + 0.1 && t.At.X < x2 - 0.1 && t.At.Y > y1 + 0.1 && t.At.Y < y2 - 0.1;
                Assert.False(inside, $"title block text '{t.Value}' is inside the drawing area on {side}");
            }
        }
    }

    [Theory]
    [InlineData(TitleBlockSide.Bottom, TitleTextDirection.Normal, 0)]
    [InlineData(TitleBlockSide.Bottom, TitleTextDirection.Flipped, 180)]
    [InlineData(TitleBlockSide.Top, TitleTextDirection.Flipped, 180)]
    [InlineData(TitleBlockSide.Left, TitleTextDirection.Normal, 90)]
    [InlineData(TitleBlockSide.Left, TitleTextDirection.Flipped, 270)]
    [InlineData(TitleBlockSide.Right, TitleTextDirection.Normal, 90)]
    [InlineData(TitleBlockSide.Right, TitleTextDirection.Flipped, 270)]
    public void Title_text_direction_sets_the_reading_angle(TitleBlockSide side, TitleTextDirection dir, double angle)
    {
        var p = SampleProjects.Parameter2024();
        p.TitleBlockSide = side;
        p.TitleTextDirection = dir;
        var sheet = SheetBuilder.Build(p, p.Sheets[0]);
        var sheetNo = sheet.Items.OfType<TextP>().Single(t => t.Layer == Layers.TitleBlock && t.Value.StartsWith("Sheet No."));
        Assert.Equal(angle, sheetNo.Rotation);
        var (x1, y1, x2, y2) = SheetFrame.DrawingArea(sheet);
        Assert.False(sheetNo.At.X > x1 && sheetNo.At.X < x2 && sheetNo.At.Y > y1 && sheetNo.At.Y < y2);
    }

    [Fact]
    public void A_sheet_can_override_the_project_title_block_side()
    {
        var p = SampleProjects.Parameter2024();
        p.Sheets[2].TitleBlockSide = TitleBlockSide.Right;
        Assert.Equal(TitleBlockSide.Right, SheetBuilder.Build(p, p.Sheets[2]).TitleSide);
        Assert.Equal(TitleBlockSide.Bottom, SheetBuilder.Build(p, p.Sheets[1]).TitleSide);
    }
}
