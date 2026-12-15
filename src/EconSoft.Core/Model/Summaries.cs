namespace EconSoft.Core.Model;

public sealed record SummaryLine(string Category, string Brand, string PartNo, string Description, double Quantity, string Unit, string Note);

public sealed record CableSpecRow(string Tag, string Type, string Spec, bool Shielded, string From, string To, double LengthM);

public sealed record CableSpecTotal(string Type, string Spec, bool Shielded, int Count, double TotalLengthM);

/// <summary>
/// Project-wide summaries for purchasing: every material in one list (devices, terminals,
/// panel material, wire by size/colour, cable by spec), and the cable spec summary.
/// </summary>
public static class ProjectSummaries
{
    /// <summary>Allowance added to every estimated wire run for bends and termination (m).</summary>
    public const double WireAllowanceM = 0.3;

    public static IReadOnlyList<SummaryLine> MaterialSummary(Project project)
    {
        var lines = new List<SummaryLine>();
        foreach (var m in ProjectLists.Material(project))
        {
            string cat = project.TerminalStrips.Any(t => t.Part.PartNo == m.PartNo) ? "Terminals"
                       : string.IsNullOrEmpty(m.Tags) ? "Panel material" : "Devices";
            lines.Add(new(cat, m.Brand, m.PartNo, m.Description, m.Quantity, m.Unit, m.Tags));
        }

        foreach (var g in project.Wires.GroupBy(w => (w.Size, w.Colour)).OrderBy(g => g.Key.Size).ThenBy(g => g.Key.Colour))
        {
            double len = g.Sum(w => WireLengthM(project, w, out _));
            bool anyEstimated = g.Any(w => { WireLengthM(project, w, out var est); return est; });
            string colour = string.IsNullOrEmpty(g.Key.Colour) ? "" : $", {g.Key.Colour}";
            lines.Add(new("Wire", "", $"WIRE {g.Key.Size}", $"Control wire {g.Key.Size}{colour}",
                Math.Round(len, 1), "m", $"{g.Count()} wire{(g.Count() == 1 ? "" : "s")}{(anyEstimated ? ", length estimated" : "")}"));
        }

        foreach (var t in CableTotals(project))
            lines.Add(new("Cable", "", t.Type, $"{t.Type} {t.Spec}{(t.Shielded ? ", shielded" : "")}",
                Math.Round(t.TotalLengthM, 1), "m", t.Count == 1 ? "1 cable" : $"{t.Count} cables"));
        return lines;
    }

    public static IReadOnlyList<CableSpecRow> CableList(Project project) =>
        project.Cables
            .OrderBy(c => c.Tag, TagComparer.Instance)
            .Select(c => new CableSpecRow(c.Tag, c.Type, Spec(c), c.Shielded, c.FromDevice, c.ToDevice, c.LengthM))
            .ToList();

    public static IReadOnlyList<CableSpecTotal> CableTotals(Project project) =>
        project.Cables
            .GroupBy(c => (c.Type, Spec: Spec(c), c.Shielded))
            .OrderBy(g => g.Key.Type)
            .Select(g => new CableSpecTotal(g.Key.Type, g.Key.Spec, g.Key.Shielded, g.Count(), g.Sum(c => c.LengthM)))
            .ToList();

    static string Spec(Cable c) => string.IsNullOrEmpty(c.CoreSize) ? $"{c.Cores}C" : $"{c.Cores}C x {c.CoreSize}";

    /// <summary>
    /// Wire length in metres: the entered length, or an estimate from the panel layout
    /// (horizontal + vertical distance between the two parts, plus an allowance).
    /// </summary>
    public static double WireLengthM(Project project, Wire w, out bool estimated)
    {
        estimated = w.LengthM <= 0;
        if (!estimated) return w.LengthM;
        var a = Centre(project, w.From.Owner);
        var b = Centre(project, w.To.Owner);
        if (a is null || b is null) return WireAllowanceM;
        return (Math.Abs(a.Value.X - b.Value.X) + Math.Abs(a.Value.Y - b.Value.Y)) / 1000 + WireAllowanceM;
    }

    static (double X, double Y)? Centre(Project project, string owner)
    {
        var d = project.Devices.FirstOrDefault(x => x.Tag == owner);
        if (d is not null)
            return d.Location == DeviceLocation.Field ? null : (d.X + d.Part.Width / 2, d.Y + d.Part.Height / 2);
        var t = project.TerminalStrips.FirstOrDefault(x => x.Tag == owner);
        return t is null ? null : (t.X + t.Count * t.Part.Width / 2, t.Y + t.Part.Height / 2);
    }
}
