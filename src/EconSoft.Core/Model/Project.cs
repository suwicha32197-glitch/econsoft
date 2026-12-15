namespace EconSoft.Core.Model;

/// <summary>Symbol standard selectable per project.</summary>
public enum SymbolStandard { Iec60617, AnsiJic, JisC0617 }

/// <summary>Where a device physically sits.</summary>
public enum DeviceLocation { Backplate, Door, Field }

/// <summary>The eight sheet types from the spec.</summary>
public enum SheetType
{
    FreeDrawing,
    ComponentList,
    TerminalDiagram,
    PanelLayout,
    WiringDiagram,
    HighLevelWiring,
    CablingDiagram,
    WireList,
    MaterialSummary,
    CableList,
}

public enum SheetSize { A4, A3, A2 }

/// <summary>Title block values shared by every sheet of a project.</summary>
public sealed class TitleBlockInfo
{
    public string Customer { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string DrawingNumber { get; set; } = "";
    public string DesignBy { get; set; } = "";
    public string CheckBy { get; set; } = "";
    public string ApproveBy { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string LeftLogoText { get; set; } = "";
    public string RightLogoText { get; set; } = "";
}

/// <summary>
/// A project: the single source of truth. Every sheet, the wire list and the
/// Material list are computed from these records, so they always agree.
/// </summary>
public sealed class Project
{
    public string Name { get; set; } = "";
    public SymbolStandard Standard { get; set; } = SymbolStandard.Iec60617;
    public TitleBlockInfo TitleBlock { get; } = new();
    /// <summary>Default title block position for every sheet; a sheet can override it.</summary>
    public EconSoft.Core.Drawing.TitleBlockSide TitleBlockSide { get; set; } = EconSoft.Core.Drawing.TitleBlockSide.Bottom;
    /// <summary>Default reading direction of the title block text; a sheet can override it.</summary>
    public EconSoft.Core.Drawing.TitleTextDirection TitleTextDirection { get; set; } = EconSoft.Core.Drawing.TitleTextDirection.Normal;

    public Enclosure Enclosure { get; set; } = new();
    public List<Part> Parts { get; } = [];
    public List<Device> Devices { get; } = [];
    public List<TerminalStrip> TerminalStrips { get; } = [];
    public List<Wire> Wires { get; } = [];
    public List<Cable> Cables { get; } = [];
    public List<Sheet> Sheets { get; } = [];
    public List<ManualMaterialLine> ManualMaterial { get; } = [];

    public Part Part(string partNo) =>
        Parts.FirstOrDefault(p => p.PartNo == partNo)
        ?? throw new KeyNotFoundException($"Part '{partNo}' is not in the project library.");

    public Device Device(string tag) =>
        Devices.FirstOrDefault(d => d.Tag == tag)
        ?? throw new KeyNotFoundException($"Device '{tag}' does not exist.");

    public TerminalStrip Strip(string tag) =>
        TerminalStrips.FirstOrDefault(s => s.Tag == tag)
        ?? throw new KeyNotFoundException($"Terminal strip '{tag}' does not exist.");

    public Part AddPart(Part part)
    {
        if (Parts.Any(p => p.PartNo == part.PartNo))
            throw new InvalidOperationException($"Part '{part.PartNo}' already exists.");
        Parts.Add(part);
        return part;
    }

    public Device AddDevice(string tag, string partNo, DeviceLocation location = DeviceLocation.Backplate)
    {
        if (Devices.Any(d => d.Tag == tag) || TerminalStrips.Any(s => s.Tag == tag))
            throw new InvalidOperationException($"Tag '{tag}' is already used. Tags must be unique per project.");
        var device = new Device(tag, Part(partNo), location);
        Devices.Add(device);
        return device;
    }

    public TerminalStrip AddTerminalStrip(string tag, string partNo, int count, bool twoLevel)
    {
        if (Devices.Any(d => d.Tag == tag) || TerminalStrips.Any(s => s.Tag == tag))
            throw new InvalidOperationException($"Tag '{tag}' is already used. Tags must be unique per project.");
        var strip = new TerminalStrip(tag, Part(partNo), count, twoLevel);
        TerminalStrips.Add(strip);
        return strip;
    }

    /// <summary>Removes a device and every wire attached to it.</summary>
    public void RemoveDevice(string tag)
    {
        var device = Device(tag);
        Devices.Remove(device);
        Wires.RemoveAll(w => w.From.Owner == tag || w.To.Owner == tag);
        foreach (var sheet in Sheets)
        {
            sheet.DeviceTags.Remove(tag);
            sheet.Symbols.Remove(tag);
            sheet.WireNumbers.RemoveAll(n => !Wires.Any(w => w.Number == n));
        }
    }

    /// <summary>Next free tag for a prefix: PS -> PS1, PS2 ...</summary>
    public string NextTag(string prefix)
    {
        int n = 1;
        while (Devices.Any(d => d.Tag == $"{prefix}{n}") || TerminalStrips.Any(s => s.Tag == $"{prefix}{n}")) n++;
        return $"{prefix}{n}";
    }

    /// <summary>
    /// Replaces a part definition (custom part edited by the engineer). Every device using the
    /// old part number is moved to the new definition; pins that no longer exist drop their wires.
    /// </summary>
    public void ReplacePart(string oldPartNo, Part part)
    {
        int i = Parts.FindIndex(p => p.PartNo == oldPartNo);
        if (i < 0) throw new InvalidOperationException($"Part '{oldPartNo}' is not in the project.");
        if (part.PartNo != oldPartNo && Parts.Any(p => p.PartNo == part.PartNo))
            throw new InvalidOperationException($"Part '{part.PartNo}' already exists.");
        Parts[i] = part;
        foreach (var d in Devices.Where(d => d.Part.PartNo == oldPartNo))
        {
            d.Part = part;
            var pins = part.Pins.Select(p => p.Name).ToHashSet();
            Wires.RemoveAll(w => (w.From.Owner == d.Tag && !pins.Contains(w.From.Point)) || (w.To.Owner == d.Tag && !pins.Contains(w.To.Point)));
        }
        foreach (var s in Sheets) s.WireNumbers.RemoveAll(n => !Wires.Any(w => w.Number == n));
    }

    /// <summary>Next free cable tag W1, W2 ...</summary>
    public string NextCableTag(string prefix = "W")
    {
        int n = 1;
        while (Cables.Any(c => c.Tag == $"{prefix}{n}")) n++;
        return $"{prefix}{n}";
    }

    /// <summary>Bundles drawn wires into a new cable; each wire records the cable it runs in.</summary>
    public Cable MakeCable(IReadOnlyList<Wire> wires, string type = "LiY-CY", bool shielded = true, string coreSize = "0.75 mm²", double lengthM = 0)
    {
        if (wires.Count == 0) throw new InvalidOperationException("Pick at least one wire for the cable.");
        var first = wires[0];
        var cable = new Cable(NextCableTag(), type, wires.Count, shielded, first.From.Owner, first.To.Owner, coreSize, lengthM);
        Cables.Add(cable);
        foreach (var w in wires)
        {
            int i = Wires.IndexOf(w);
            if (i >= 0) Wires[i] = w with { Cable = cable.Tag };
        }
        return cable;
    }

    /// <summary>Removes a cable; its wires stay as single wires.</summary>
    public void RemoveCable(string tag)
    {
        Cables.RemoveAll(c => c.Tag == tag);
        for (int i = 0; i < Wires.Count; i++)
            if (Wires[i].Cable == tag) Wires[i] = Wires[i] with { Cable = "" };
    }

    /// <summary>Next free numeric wire number (1, 2, 3 ...), ignoring non-numeric numbers.</summary>
    public string NextWireNumber()
    {
        int max = Wires.Select(w => int.TryParse(w.Number, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return (max + 1).ToString();
    }

    /// <summary>Places a device symbol on a hand-drawn sheet, adding the part to the project if needed.</summary>
    public Device PlaceDevice(Sheet sheet, Part part, string tagPrefix, EconSoft.Core.Drawing.Pt at, DeviceLocation location = DeviceLocation.Backplate)
    {
        if (!Parts.Any(p => p.PartNo == part.PartNo)) AddPart(part);
        var device = AddDevice(NextTag(tagPrefix), part.PartNo, location);
        device.OnLayout = false;
        sheet.Symbols[device.Tag] = at;
        if (!sheet.DeviceTags.Contains(device.Tag)) sheet.DeviceTags.Add(device.Tag);
        return device;
    }

    /// <summary>Takes a symbol off a sheet. The device is removed from the project when no other sheet shows it.</summary>
    public void RemoveSymbol(Sheet sheet, string tag)
    {
        sheet.Symbols.Remove(tag);
        sheet.DeviceTags.Remove(tag);
        var drawnHere = Wires.Where(w => (w.From.Owner == tag || w.To.Owner == tag) && sheet.WireNumbers.Contains(w.Number)).ToList();
        foreach (var w in drawnHere) { Wires.Remove(w); sheet.WireNumbers.Remove(w.Number); }
        if (!Sheets.Any(s => s.DeviceTags.Contains(tag)) && Devices.Any(d => d.Tag == tag)) RemoveDevice(tag);
    }

    /// <summary>Draws a wire between two pins on a hand-drawn sheet and adds it to the wire list.</summary>
    public Wire DrawWire(Sheet sheet, Endpoint from, Endpoint to, string size = "0.75 mm²", string colour = "")
    {
        var wire = AddWire(NextWireNumber(), from, to, size, colour);
        sheet.WireNumbers.Add(wire.Number);
        return wire;
    }

    public Wire AddWire(string number, Endpoint from, Endpoint to, string size = "0.75 mm²", string colour = "", string cable = "")
    {
        var wire = new Wire(number, from, to, size, colour, 0, cable);
        Wires.Add(wire);
        return wire;
    }

    public Sheet AddSheet(SheetType type, string title, SheetSize size = SheetSize.A3)
    {
        var sheet = new Sheet(type, title) { Size = size };
        Sheets.Add(sheet);
        return sheet;
    }

    /// <summary>1-based sheet number, computed from order (never stored).</summary>
    public int SheetNumber(Sheet sheet) => Sheets.IndexOf(sheet) + 1;
}

/// <summary>Enclosure and backplate sizes in mm.</summary>
public sealed class Enclosure
{
    public double Width { get; set; } = 500;
    public double Height { get; set; } = 600;
    public double BackplateWidth { get; set; } = 440;
    public double BackplateHeight { get; set; } = 540;
    public string PartNo { get; set; } = "";
    /// <summary>Wiring ducts on the backplate, mm from the backplate bottom-left.</summary>
    public List<Duct> Ducts { get; } = [];
    /// <summary>Door handle outline on the front view (mm from enclosure bottom-left), drawn but not listed as material.</summary>
    public (double X, double Y, double W, double H)? Handle { get; set; }
    public string DuctPartNo { get; set; } = "DUCT-40x60";
    public string DuctDescription { get; set; } = "Wiring duct 40 x 60";
}

public sealed record Duct(double X, double Y, double W, double H)
{
    /// <summary>Duct length is its long side, in metres.</summary>
    public double LengthM => Math.Max(W, H) / 1000;
}
