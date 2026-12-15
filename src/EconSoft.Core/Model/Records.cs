namespace EconSoft.Core.Model;

public enum PinKind { Power, DigitalOut, DigitalIn, AnalogIn, Common, Network, Ground }

/// <summary>Which side of a device box a pin is drawn on in wiring diagrams.</summary>
public enum PinSide { Auto, Left, Right }

/// <summary>A connection point defined on a catalog part. Auto side: first half left, rest right.</summary>
public sealed record PinDef(string Name, PinKind Kind, PinSide Side = PinSide.Auto);

/// <summary>A catalog part from the device library (Omron, Mitsubishi, Keyence, Siemens, AB, custom).</summary>
public sealed class Part
{
    public required string Brand { get; init; }
    public required string PartNo { get; init; }
    public required string Description { get; init; }
    /// <summary>Footprint on the backplate in mm.</summary>
    public double Width { get; init; }
    public double Height { get; init; }
    public double Depth { get; init; }
    public string Unit { get; init; } = "pcs";
    /// <summary>Round parts (pilot lamps, selector bezels, field lamps) are drawn as circles of diameter Width.</summary>
    public bool Round { get; init; }
    public List<PinDef> Pins { get; init; } = [];
}

/// <summary>A placed device instance with a unique tag, e.g. PS1.</summary>
public sealed class Device(string tag, Part part, DeviceLocation location)
{
    public string Tag { get; set; } = tag;
    public Part Part { get; } = part;
    public DeviceLocation Location { get; set; } = location;
    /// <summary>Position on the backplate (mm, origin bottom-left of backplate).</summary>
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Optional label overriding the part description on drawings.</summary>
    public string? Label { get; set; }
}

public sealed class TerminalStrip(string tag, Part part, int count, bool twoLevel)
{
    public string Tag { get; } = tag;
    public Part Part { get; } = part;
    public int Count { get; } = count;
    public bool TwoLevel { get; } = twoLevel;
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Marking per terminal: key = (level, number). Level 0 = upper/only, 1 = lower.</summary>
    public Dictionary<(int Level, int Number), string> Markings { get; } = [];

    public void Mark(int number, string marking, int level = 0) => Markings[(level, number)] = marking;

    public string MarkingOf(int number, int level = 0) =>
        Markings.TryGetValue((level, number), out var m) ? m : "";
}

/// <summary>One end of a wire: a device pin or a terminal.</summary>
public sealed record Endpoint(string Owner, string Point)
{
    public override string ToString() => $"{Owner}:{Point}";
}

/// <summary>A wire. LengthM = 0 means "estimate from the panel layout". Cable = tag of the cable it runs in, if any.</summary>
public sealed record Wire(string Number, Endpoint From, Endpoint To, string Size, string Colour, double LengthM = 0, string Cable = "");

/// <summary>A cable with its spec. Length in metres (0 = not entered yet).</summary>
public sealed record Cable(string Tag, string Type, int Cores, bool Shielded, string FromDevice, string ToDevice,
    string CoreSize = "", double LengthM = 0, string PartNo = "");

/// <summary>A sheet in the drawing set. Its number is computed from its position.</summary>
public sealed class Sheet(SheetType type, string title)
{
    public SheetType Type { get; } = type;
    public string Title { get; set; } = title;
    public SheetSize Size { get; set; } = SheetSize.A3;
    /// <summary>Devices this sheet shows (used by wiring and cabling sheets and for cross-references).</summary>
    public List<string> DeviceTags { get; } = [];
    public string Revision { get; set; } = "";
    /// <summary>Title block position for this sheet only; null = use the project setting.</summary>
    public EconSoft.Core.Drawing.TitleBlockSide? TitleBlockSide { get; set; }
    /// <summary>Title block text direction for this sheet only; null = use the project setting.</summary>
    public EconSoft.Core.Drawing.TitleTextDirection? TitleTextDirection { get; set; }
    /// <summary>Label positions moved by the engineer: label key -> offset in mm. Kept when the sheet is regenerated.</summary>
    public Dictionary<string, (double Dx, double Dy)> LabelOffsets { get; } = [];

    public void MoveLabel(string key, double dx, double dy)
    {
        var (x, y) = LabelOffsets.GetValueOrDefault(key);
        LabelOffsets[key] = (x + dx, y + dy);
    }
}

/// <summary>A Material line with no drawing symbol (ducts, DIN rail, wire by length).</summary>
public sealed record ManualMaterialLine(string Brand, string PartNo, string Description, double Quantity, string Unit);
