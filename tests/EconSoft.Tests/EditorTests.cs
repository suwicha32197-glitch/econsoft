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
