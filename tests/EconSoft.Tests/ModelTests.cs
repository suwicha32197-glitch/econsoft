using EconSoft.Core.Model;
using EconSoft.Library.Samples;

namespace EconSoft.Tests;

public class ModelTests
{
    [Fact]
    public void Material_list_counts_devices_and_terminals()
    {
        var p = SampleProjects.Parameter2024();
        var lines = ProjectLists.Material(p);

        Assert.Equal(3, lines.Single(l => l.PartNo == "CJ1W-AD081-V1").Quantity);
        Assert.Equal("AI1, AI2, AI3", lines.Single(l => l.PartNo == "CJ1W-AD081-V1").Tags);
        Assert.Equal(38, lines.Single(l => l.PartNo == "TERM-2L-2.5").Quantity);
        Assert.Contains(lines, l => l.PartNo == "DIN-35" && l.Unit == "m");
    }

    [Fact]
    public void Removing_a_device_updates_material_and_wires()
    {
        var p = SampleProjects.Parameter2024();
        p.RemoveDevice("AI3");

        Assert.Equal(2, ProjectLists.Material(p).Single(l => l.PartNo == "CJ1W-AD081-V1").Quantity);
        Assert.DoesNotContain(p.Wires, w => w.From.Owner == "AI3" || w.To.Owner == "AI3");
        Assert.DoesNotContain(p.Sheets, s => s.DeviceTags.Contains("AI3"));
    }

    [Fact]
    public void Tags_must_be_unique()
    {
        var p = SampleProjects.Parameter2024();
        Assert.Throws<InvalidOperationException>(() => p.AddDevice("PS1", "S8VK-G12024"));
        Assert.Throws<InvalidOperationException>(() => p.AddDevice("TB2", "S8VK-G12024"));
    }

    [Fact]
    public void Sheet_numbers_follow_order()
    {
        var p = SampleProjects.Parameter2024();
        var wireList = p.Sheets.Single(s => s.Type == SheetType.WireList);
        Assert.Equal(11, p.SheetNumber(wireList));

        p.Sheets.Remove(wireList);
        p.Sheets.Insert(0, wireList);
        Assert.Equal(1, p.SheetNumber(wireList));
    }

    [Fact]
    public void Wire_list_cross_references_the_wiring_sheet()
    {
        var p = SampleProjects.Parameter2024();
        var row = ProjectLists.WireList(p).Single(r => r.Number == "OUT00");
        int outputSheet = p.SheetNumber(p.Sheets.Single(s => s.Title == "Wiring Output"));

        Assert.Equal("OUT00:00", row.From);
        Assert.Equal("TB2:1U", row.To);
        Assert.Equal($"/{outputSheet}", row.UsedOn);
    }

    [Fact]
    public void Where_used_lists_every_sheet_showing_a_device()
    {
        var p = SampleProjects.Parameter2024();
        var used = ProjectLists.WhereUsed(p, "PS1").Select(u => u.SheetTitle).ToList();

        Assert.Contains("Panel Layout", used);
        Assert.Contains("Wiring Power", used);
        Assert.Contains("Component List", used);
    }

    [Theory]
    [InlineData("TB2", "TB10", -1)]
    [InlineData("AI1-2+", "AI1-10+", -1)]
    [InlineData("OUT00", "OUT00", 0)]
    public void Tag_sort_is_natural(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(TagComparer.Instance.Compare(a, b)));
}

public class SummaryTests
{
    [Fact]
    public void Material_summary_has_devices_wire_and_cable_totals()
    {
        var p = SampleProjects.Parameter2024();
        var lines = ProjectSummaries.MaterialSummary(p);

        Assert.Equal(38, lines.Single(l => l.Category == "Terminals" && l.PartNo == "TERM-2L-2.5").Quantity);
        var signal = lines.Single(l => l.Category == "Wire" && l.PartNo == "WIRE 0.5 mm²");
        Assert.Equal("m", signal.Unit);
        Assert.StartsWith("56 wires", signal.Note);
        Assert.True(signal.Quantity > 56 * ProjectSummaries.WireAllowanceM);
        Assert.Equal(45, lines.Single(l => l.Category == "Cable" && l.PartNo == "Instrument cable").Quantity);
    }

    [Fact]
    public void Cable_totals_group_by_spec()
    {
        var p = SampleProjects.Parameter2024();
        var dn = ProjectSummaries.CableTotals(p).Single(t => t.Type == "DeviceNet thin cable");

        Assert.Equal("5C x 0.2 mm²", dn.Spec);
        Assert.True(dn.Shielded);
        Assert.Equal(2, dn.Count);
        Assert.Equal(25, dn.TotalLengthM);
    }

    [Fact]
    public void Entered_wire_length_overrides_estimate()
    {
        var p = SampleProjects.Parameter2024();
        var w = p.Wires[0] with { LengthM = 2.5 };
        Assert.Equal(2.5, ProjectSummaries.WireLengthM(p, w, out var estimated));
        Assert.False(estimated);
    }
}
