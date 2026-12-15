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
        foreach (var sheet in Sheets) sheet.DeviceTags.Remove(tag);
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
