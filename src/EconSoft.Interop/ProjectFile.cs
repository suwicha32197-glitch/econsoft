using System.Text.Json;
using System.Text.Json.Serialization;
using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Interop;

/// <summary>
/// Saves and opens a project as a .econ file. Format version 1 is UTF-8 JSON holding every
/// record of the project (parts are stored in full, so a file opens without the library).
/// The planned SQLite container can replace this behind the same two methods.
/// </summary>
public static class ProjectFile
{
    public const int FormatVersion = 1;
    public const string Extension = ".econ";

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Save(Project project, string path) => File.WriteAllText(path, ToJson(project));

    public static Project Open(string path) => FromJson(File.ReadAllText(path));

    /// <summary>The whole project as text; also used for undo snapshots.</summary>
    public static string ToJson(Project project) => JsonSerializer.Serialize(ToDto(project), Options);

    public static Project FromJson(string json)
    {
        var dto = JsonSerializer.Deserialize<ProjectDto>(json, Options)
                  ?? throw new InvalidDataException("Empty project file.");
        if (dto.Format > FormatVersion)
            throw new InvalidDataException($"This file was saved by a newer EconSoft (format {dto.Format}).");
        return FromDto(dto);
    }

    // ------------------------------------------------------------ DTOs

    public sealed record ProjectDto(int Format, string Name, SymbolStandard Standard, TitleBlockInfo TitleBlock,
        TitleBlockSide TitleBlockSide, TitleTextDirection TitleTextDirection, EnclosureDto Enclosure,
        List<Part> Parts, List<DeviceDto> Devices, List<StripDto> TerminalStrips, List<Wire> Wires,
        List<Cable> Cables, List<SheetDto> Sheets, List<ManualMaterialLine> ManualMaterial);

    public sealed record EnclosureDto(double Width, double Height, double BackplateWidth, double BackplateHeight,
        string PartNo, List<Duct> Ducts, double[]? Handle, string DuctPartNo, string DuctDescription);

    public sealed record DeviceDto(string Tag, string PartNo, DeviceLocation Location, double X, double Y, string? Label, bool OnLayout = true);

    public sealed record MarkingDto(int Level, int Number, string Marking);

    public sealed record StripDto(string Tag, string PartNo, int Count, bool TwoLevel, double X, double Y, List<MarkingDto> Markings);

    public sealed record OffsetDto(string Key, double Dx, double Dy);

    public sealed record SymbolDto(string Tag, double X, double Y);

    public sealed record SheetDto(SheetType Type, string Title, SheetSize Size, List<string> DeviceTags, string Revision,
        TitleBlockSide? TitleBlockSide, TitleTextDirection? TitleTextDirection, List<OffsetDto> LabelOffsets,
        bool Manual, List<SymbolDto> Symbols, List<string> WireNumbers);

    static ProjectDto ToDto(Project p)
    {
        var e = p.Enclosure;
        return new ProjectDto(FormatVersion, p.Name, p.Standard, p.TitleBlock, p.TitleBlockSide, p.TitleTextDirection,
            new EnclosureDto(e.Width, e.Height, e.BackplateWidth, e.BackplateHeight, e.PartNo, e.Ducts.ToList(),
                e.Handle is { } h ? [h.X, h.Y, h.W, h.H] : null, e.DuctPartNo, e.DuctDescription),
            p.Parts.ToList(),
            p.Devices.Select(d => new DeviceDto(d.Tag, d.Part.PartNo, d.Location, d.X, d.Y, d.Label, d.OnLayout)).ToList(),
            p.TerminalStrips.Select(t => new StripDto(t.Tag, t.Part.PartNo, t.Count, t.TwoLevel, t.X, t.Y,
                t.Markings.Select(m => new MarkingDto(m.Key.Level, m.Key.Number, m.Value)).ToList())).ToList(),
            p.Wires.ToList(), p.Cables.ToList(),
            p.Sheets.Select(s => new SheetDto(s.Type, s.Title, s.Size, s.DeviceTags.ToList(), s.Revision, s.TitleBlockSide,
                s.TitleTextDirection, s.LabelOffsets.Select(o => new OffsetDto(o.Key, o.Value.Dx, o.Value.Dy)).ToList(),
                s.Manual, s.Symbols.Select(kv => new SymbolDto(kv.Key, kv.Value.X, kv.Value.Y)).ToList(), s.WireNumbers.ToList())).ToList(),
            p.ManualMaterial.ToList());
    }

    static Project FromDto(ProjectDto d)
    {
        var p = new Project
        {
            Name = d.Name, Standard = d.Standard, TitleBlockSide = d.TitleBlockSide, TitleTextDirection = d.TitleTextDirection,
        };
        var tb = p.TitleBlock;
        tb.Customer = d.TitleBlock.Customer; tb.ProjectName = d.TitleBlock.ProjectName; tb.DrawingNumber = d.TitleBlock.DrawingNumber;
        tb.DesignBy = d.TitleBlock.DesignBy; tb.CheckBy = d.TitleBlock.CheckBy; tb.ApproveBy = d.TitleBlock.ApproveBy;
        tb.Quantity = d.TitleBlock.Quantity; tb.LeftLogoText = d.TitleBlock.LeftLogoText; tb.RightLogoText = d.TitleBlock.RightLogoText;

        var e = d.Enclosure;
        p.Enclosure = new Enclosure
        {
            Width = e.Width, Height = e.Height, BackplateWidth = e.BackplateWidth, BackplateHeight = e.BackplateHeight,
            PartNo = e.PartNo, DuctPartNo = e.DuctPartNo, DuctDescription = e.DuctDescription,
            Handle = e.Handle is [var hx, var hy, var hw, var hh] ? (hx, hy, hw, hh) : null,
        };
        p.Enclosure.Ducts.AddRange(e.Ducts);

        foreach (var part in d.Parts) p.AddPart(part);
        foreach (var dv in d.Devices)
        {
            var dev = p.AddDevice(dv.Tag, dv.PartNo, dv.Location);
            dev.X = dv.X; dev.Y = dv.Y; dev.Label = dv.Label; dev.OnLayout = dv.OnLayout;
        }
        foreach (var st in d.TerminalStrips)
        {
            var strip = p.AddTerminalStrip(st.Tag, st.PartNo, st.Count, st.TwoLevel);
            strip.X = st.X; strip.Y = st.Y;
            foreach (var m in st.Markings) strip.Mark(m.Number, m.Marking, m.Level);
        }
        p.Wires.AddRange(d.Wires);
        p.Cables.AddRange(d.Cables);
        foreach (var sd in d.Sheets)
        {
            var s = p.AddSheet(sd.Type, sd.Title, sd.Size);
            s.DeviceTags.AddRange(sd.DeviceTags);
            s.Revision = sd.Revision;
            s.TitleBlockSide = sd.TitleBlockSide;
            s.TitleTextDirection = sd.TitleTextDirection;
            foreach (var o in sd.LabelOffsets) s.LabelOffsets[o.Key] = (o.Dx, o.Dy);
            s.Manual = sd.Manual;
            foreach (var sy in sd.Symbols) s.Symbols[sy.Tag] = new Pt(sy.X, sy.Y);
            s.WireNumbers.AddRange(sd.WireNumbers);
        }
        p.ManualMaterial.AddRange(d.ManualMaterial);
        return p;
    }
}
