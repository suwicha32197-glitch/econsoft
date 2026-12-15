using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Library;
using EconSoft.Library.Samples;
using EconSoft.Sheets;
using EconSoft.Sheets.Generators;

namespace EconSoft.Tests;

public class EditorTests
{
    static (Project P, Sheet S, string Ps, string Cr) Small()
    {
        var p = new Project { Name = "Edit" };
        var s = p.AddSheet(SheetType.WiringDiagram, "Hand");
        s.Manual = true;
        CatalogEntry E(string no) => PartCatalog.All().First(e => e.Part.PartNo == no);
        var ps = p.PlaceDevice(s, E("S8VK-G12024").Part, "PS", new Pt(50, 200));
        var cr = p.PlaceDevice(s, E("RELAY-24VDC-1C").Part, "CR", new Pt(150, 200));
        return (p, s, ps.Tag, cr.Tag);
    }

    [Fact]
    public void Placing_devices_gives_unique_tags_and_material_lines()
    {
        var (p, s, ps, cr) = Small();
        Assert.Equal("PS1", ps);
        Assert.Equal("CR1", cr);
        var again = p.PlaceDevice(s, p.Part("S8VK-G12024"), "PS", new Pt(50, 120));
        Assert.Equal("PS2", again.Tag);
        Assert.Equal(2, ProjectLists.Material(p).Single(m => m.PartNo == "S8VK-G12024").Quantity);
    }

    [Fact]
    public void Drawn_wire_goes_to_wire_list_with_sheet_reference_and_follows_moves()
    {
        var (p, s, ps, cr) = Small();
        var w = p.DrawWire(s, new Endpoint(ps, "+V"), new Endpoint(cr, "A1"));
        Assert.Equal("1", w.Number);
        Assert.Equal("/1", ProjectLists.WireList(p).Single().UsedOn);

        var d1 = SheetBuilder.Build(p, s);
        Assert.Contains(d1.Items.OfType<LineP>(), l => l.Layer == Layers.Wires);

        s.Symbols[cr] = s.Symbols[cr].Offset(0, -40);
        var layout = ManualSheet.Layout(p, s);
        var end = layout.Pins[$"{cr}:A1"].At;
        var d2 = SheetBuilder.Build(p, s);
        Assert.Contains(d2.Items.OfType<LineP>(), l => l.Layer == Layers.Wires && (l.A == end || l.B == end));
    }

    [Fact]
    public void Route_is_orthogonal()
    {
        var path = ManualSheet.Route(new Pt(0, 0), +1, new Pt(50, 30), -1);
        for (int i = 1; i < path.Count; i++)
            Assert.True(path[i - 1].X == path[i].X || path[i - 1].Y == path[i].Y);
        var back = ManualSheet.Route(new Pt(50, 0), +1, new Pt(0, 30), -1);
        for (int i = 1; i < back.Count; i++)
            Assert.True(back[i - 1].X == back[i].X || back[i - 1].Y == back[i].Y);
    }

    [Fact]
    public void Deleting_a_symbol_removes_its_wires_and_device()
    {
        var (p, s, ps, cr) = Small();
        p.DrawWire(s, new Endpoint(ps, "+V"), new Endpoint(cr, "A1"));
        p.RemoveSymbol(s, cr);
        Assert.Empty(p.Wires);
        Assert.Empty(s.WireNumbers);
        Assert.DoesNotContain(p.Devices, d => d.Tag == cr);
    }

    [Fact]
    public void Hand_drawn_labels_do_not_sit_on_wires()
    {
        var (p, s, ps, cr) = Small();
        p.DrawWire(s, new Endpoint(ps, "+V"), new Endpoint(cr, "A1"));
        p.DrawWire(s, new Endpoint(ps, "-V"), new Endpoint(cr, "A2"));
        var d = SheetBuilder.Build(p, s);
        var wires = d.Items.OfType<LineP>().Where(l => l.Layer == Layers.Wires && l.A.Y == l.B.Y).ToList();
        foreach (var t in d.Items.OfType<TextP>().Where(t => t.Key?.StartsWith("wire:") == true))
        {
            var (x1, y1, x2, y2) = t.Bounds();
            Assert.DoesNotContain(wires, l => l.A.Y > y1 + 0.05 && l.A.Y < y2 - 0.05
                && Math.Max(l.A.X, l.B.X) > x1 && Math.Min(l.A.X, l.B.X) < x2);
        }
    }

    [Fact]
    public void Sample_sheets_are_not_hand_drawn()
    {
        var p = SampleProjects.Parameter2024();
        Assert.All(p.Sheets, s => Assert.False(s.IsHandDrawn));
    }
}

public class ProjectFileTests
{
    [Fact]
    public void Sample_project_survives_save_and_open()
    {
        var p = SampleProjects.Parameter2024();
        var s = p.AddSheet(SheetType.WiringDiagram, "Hand");
        s.Manual = true;
        var cr = p.PlaceDevice(s, PartCatalog.All().First(e => e.Part.PartNo == "RELAY-24VDC-1C").Part, "CR", new Pt(100, 200));
        p.DrawWire(s, new Endpoint(cr.Tag, "A1"), new Endpoint(cr.Tag, "14"));
        p.Sheets[0].MoveLabel("tag:PS1", 3, -2);
        p.Sheets[1].TitleBlockSide = TitleBlockSide.Left;

        var path = Path.Combine(Path.GetTempPath(), $"econ-{Guid.NewGuid():N}.econ");
        EconSoft.Interop.ProjectFile.Save(p, path);
        var q = EconSoft.Interop.ProjectFile.Open(path);

        Assert.Equal(p.Sheets.Count, q.Sheets.Count);
        Assert.Equal(p.Devices.Count, q.Devices.Count);
        Assert.Equal(p.Wires.Count, q.Wires.Count);
        Assert.Equal(p.Cables.Count, q.Cables.Count);
        Assert.Equal(p.Enclosure.Ducts.Count, q.Enclosure.Ducts.Count);
        Assert.Equal(p.Enclosure.Handle, q.Enclosure.Handle);
        Assert.Equal(p.Strip("TB2").MarkingOf(3, 1), q.Strip("TB2").MarkingOf(3, 1));
        Assert.Equal((3.0, -2.0), q.Sheets[0].LabelOffsets["tag:PS1"]);
        Assert.Equal(TitleBlockSide.Left, q.Sheets[1].TitleBlockSide);
        Assert.True(q.Sheets[^1].Manual);
        Assert.Equal(new Pt(100, 200), q.Sheets[^1].Symbols[cr.Tag]);
        Assert.Equal(ProjectLists.Material(p).Count, ProjectLists.Material(q).Count);
        Assert.Equal(ProjectLists.WireList(p).Select(w => w.UsedOn), ProjectLists.WireList(q).Select(w => w.UsedOn));
        // Every sheet still draws the same.
        for (int i = 0; i < p.Sheets.Count; i++)
            Assert.Equal(SheetBuilder.Build(p, p.Sheets[i]).Items.Count, SheetBuilder.Build(q, q.Sheets[i]).Items.Count);
    }
}

public class DxfImportTests
{
    [Fact]
    public void Dxf_outline_becomes_a_real_size_part_on_the_panel_layout()
    {
        // A 45 x 90 mm device front with a round indicator, offset away from 0,0 like a maker drawing.
        var doc = new ACadSharp.CadDocument();
        doc.Entities.Add(new ACadSharp.Entities.LwPolyline(new CSMath.IVector[]
            { new CSMath.XY(100, 50), new CSMath.XY(145, 50), new CSMath.XY(145, 140), new CSMath.XY(100, 140) }) { IsClosed = true });
        doc.Entities.Add(new ACadSharp.Entities.Line { StartPoint = new(100, 120, 0), EndPoint = new(145, 120, 0) });
        doc.Entities.Add(new ACadSharp.Entities.Circle { Center = new(122.5, 80, 0), Radius = 8 });
        var path = Path.Combine(Path.GetTempPath(), $"DEV-{Guid.NewGuid():N}.dxf");
        ACadSharp.IO.DxfWriter.Write(path, doc, false, null, null);

        var part = EconSoft.Interop.DxfPartImporter.Import(path, "MY-DEVICE");
        Assert.Equal(45, part.Width, 1);
        Assert.Equal(90, part.Height, 1);
        Assert.True(part.Outline.Count >= 5 + 36);
        Assert.All(part.Outline, s => Assert.True(s.X1 >= -0.01 && s.Y1 >= -0.01 && s.X2 <= 45.01 && s.Y2 <= 90.01));

        var p = SampleProjects.Parameter2024();
        p.AddPart(part);
        var dev = p.AddDevice("U1", "MY-DEVICE");
        dev.X = 300; dev.Y = 380;
        var sheet = p.Sheets.First(s => s.Type == SheetType.PanelLayout);
        var d = SheetBuilder.Build(p, sheet);
        var g = PanelLayoutSheet.Locate(d, p);
        Assert.Equal("U1", PanelLayoutSheet.ItemAt(p, g, new Pt(g.PlateX + 320 * g.K, g.PlateY + 420 * g.K)));
        Assert.Contains(ProjectLists.Material(p), m => m.PartNo == "MY-DEVICE");
        var (loc, x, y) = PanelLayoutSheet.ToPanel(p, g, new Pt(g.PlateX + 100 * g.K, g.PlateY + 200 * g.K));
        Assert.Equal(DeviceLocation.Backplate, loc);
        Assert.Equal(100, x, 3);
        Assert.Equal(200, y, 3);
    }
}
