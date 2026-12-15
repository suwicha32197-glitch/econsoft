namespace EconSoft.Core.Model;

public sealed record MaterialLine(int Item, string Tags, string Brand, string PartNo, string Description, double Quantity, string Unit);

public sealed record WireListRow(string Number, string From, string To, string Size, string Colour, string UsedOn);

public sealed record Usage(int SheetNumber, string SheetTitle, SheetType Type);

/// <summary>Computed lists: Material list, wire list and where-used cross-references.</summary>
public static class ProjectLists
{
    /// <summary>
    /// Material list: one line per part. Quantities are counted from placed devices
    /// and terminal strips, so deleting a device lowers its quantity automatically.
    /// </summary>
    public static IReadOnlyList<MaterialLine> Material(Project project)
    {
        var counted = project.Devices
            .Select(d => (Part: d.Part, Tag: d.Tag, Qty: 1.0))
            // A terminal strip counts one part per terminal.
            .Concat(project.TerminalStrips.Select(s => (Part: s.Part, Tag: s.Tag, Qty: (double)s.Count)))
            .GroupBy(x => x.Part.PartNo)
            .Select(g => (Part: g.First().Part,
                          Tags: string.Join(", ", g.Select(x => x.Tag).OrderBy(t => t, TagComparer.Instance)),
                          Qty: g.Sum(x => x.Qty)));

        var lines = counted
            .OrderBy(x => x.Tags, TagComparer.Instance)
            .Select(x => (x.Tags, x.Part.Brand, x.Part.PartNo, x.Part.Description, x.Qty, x.Part.Unit))
            .Concat(project.ManualMaterial.Select(m => ("", m.Brand, m.PartNo, m.Description, m.Quantity, m.Unit)))
            .ToList();

        // Wiring duct length is measured from the ducts drawn on the panel layout.
        var e = project.Enclosure;
        if (e.Ducts.Count > 0)
            lines.Add(("", "(confirm)", e.DuctPartNo, e.DuctDescription, Math.Ceiling(e.Ducts.Sum(d => d.LengthM) * 10) / 10, "m"));

        return lines.Select((l, i) => new MaterialLine(i + 1, l.Item1, l.Brand, l.PartNo, l.Description, l.Item5, l.Unit)).ToList();
    }

    /// <summary>Where a device or terminal strip appears in the drawing set.</summary>
    public static IReadOnlyList<Usage> WhereUsed(Project project, string tag) =>
        project.Sheets
            .Where(s => s.DeviceTags.Contains(tag)
                        || s.Type is SheetType.PanelLayout or SheetType.ComponentList
                        || (s.Type == SheetType.TerminalDiagram && project.TerminalStrips.Any(t => t.Tag == tag)))
            .Select(s => new Usage(project.SheetNumber(s), s.Title, s.Type))
            .ToList();

    /// <summary>Wire list sorted by wire number, with the sheets each wire is drawn on.</summary>
    public static IReadOnlyList<WireListRow> WireList(Project project) =>
        project.Wires
            .OrderBy(w => w.Number, TagComparer.Instance)
            .ThenBy(w => w.From.ToString(), TagComparer.Instance)
            .Select(w => new WireListRow(
                w.Number, w.From.ToString(), w.To.ToString(), w.Size, w.Colour,
                string.Join(", ", project.Sheets
                    .Where(s => s.IsHandDrawn
                        ? s.WireNumbers.Contains(w.Number)
                        : s.Type == SheetType.WiringDiagram
                          && (s.DeviceTags.Contains(w.From.Owner) || s.DeviceTags.Contains(w.To.Owner)))
                    .Select(s => $"/{project.SheetNumber(s)}"))))
            .ToList();
}

/// <summary>Natural sort so TB2 comes before TB10 and 2 before 10.</summary>
public sealed class TagComparer : IComparer<string>
{
    public static readonly TagComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var a = long.Parse(x.AsSpan(si, Math.Min(i - si, 18)));
                var b = long.Parse(y.AsSpan(sj, Math.Min(j - sj, 18)));
                if (a != b) return a.CompareTo(b);
            }
            else
            {
                var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
