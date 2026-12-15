using EconSoft.Core.Model;

namespace EconSoft.Library.Brands;

/// <summary>
/// Starter Omron parts taken from the 2024-Parameter sample drawing.
/// Footprint sizes are approximate and must be checked against the maker's datasheets
/// before the library is used for real panel builds.
/// </summary>
public static class OmronParts
{
    public static Part Cj1PowerSupply() => new()
    {
        Brand = "Omron", PartNo = "CJ1W-PA205R", Description = "PLC power supply AC100-240V",
        Width = 80, Height = 90, Depth = 65,
        Pins = [new("L", PinKind.Power, PinSide.Left), new("N", PinKind.Power, PinSide.Left)],
    };

    public static Part Cj2Cpu() => new()
    {
        Brand = "Omron", PartNo = "CJ2M-CPU31", Description = "PLC CPU with built-in EtherNet/IP",
        Width = 62, Height = 90, Depth = 75,
        Pins = [new("LAN", PinKind.Network)],
    };

    public static Part OutputCard16() => new()
    {
        Brand = "Omron", PartNo = "CJ1W-OC211", Description = "PLC OUTPUT 16pt relay",
        Width = 31, Height = 90, Depth = 65,
        Pins = Enumerable.Range(0, 16).Select(i => new PinDef(i.ToString("00"), PinKind.DigitalOut))
            .Append(new PinDef("COM", PinKind.Common)).ToList(),
    };

    public static Part AnalogIn8() => AnalogIn("CJ1W-AD081-V1", 8);

    public static Part AnalogIn4() => AnalogIn("CJ1W-AD041-V1", 4);

    static Part AnalogIn(string partNo, int channels) => new()
    {
        Brand = "Omron", PartNo = partNo, Description = $"PLC ANALOG IN {channels}ch",
        Width = 31, Height = 90, Depth = 65,
        Pins = Enumerable.Range(1, channels)
            .SelectMany(c => new[] { new PinDef($"{c}+", PinKind.AnalogIn), new PinDef($"{c}-", PinKind.AnalogIn) })
            .ToList(),
    };

    public static Part DeviceNetMaster() => new()
    {
        Brand = "Omron", PartNo = "CJ1W-DRM21", Description = "DeviceNet unit",
        Width = 31, Height = 90, Depth = 65,
        Pins = [new("V+", PinKind.Network), new("CAN L", PinKind.Network), new("Shield", PinKind.Ground),
                new("CAN H", PinKind.Network), new("V-", PinKind.Network)],
    };

    public static Part PowerSupply24V120W() => new()
    {
        Brand = "Omron", PartNo = "S8VK-G12024", Description = "Power supply 24V DC 120W",
        Width = 40, Height = 125, Depth = 113,
        Pins = [new("L", PinKind.Power, PinSide.Left), new("N", PinKind.Power, PinSide.Left), new("+V", PinKind.Power, PinSide.Right), new("-V", PinKind.Power, PinSide.Right)],
    };

    public static Part EndCover() => new()
    {
        Brand = "Omron", PartNo = "CJ1W-TER01", Description = "CJ-series end cover",
        Width = 14.7, Height = 90, Depth = 65,
    };

    public static IEnumerable<Part> All() =>
        [Cj1PowerSupply(), Cj2Cpu(), OutputCard16(), AnalogIn8(), AnalogIn4(), DeviceNetMaster(), EndCover(), PowerSupply24V120W()];
}

/// <summary>Generic parts not tied to a PLC brand. Part numbers marked (confirm) are placeholders.</summary>
public static class GenericParts
{
    public static Part CircuitProtector() => new()
    {
        Brand = "(confirm)", PartNo = "CP-2P", Description = "Circuit protector 2P",
        Width = 38, Height = 75, Depth = 60,
        Pins = [new("1", PinKind.Power), new("3", PinKind.Power), new("2", PinKind.Power), new("4", PinKind.Power)],
    };

    public static Part NoiseFilter() => new()
    {
        Brand = "(confirm)", PartNo = "RHSN-2006", Description = "Noise filter",
        Width = 53, Height = 100, Depth = 45,
        Pins = [new("1", PinKind.Power), new("2", PinKind.Power), new("3", PinKind.Power), new("4", PinKind.Power)],
    };

    public static Part SwitchHub() => new()
    {
        Brand = "(confirm)", PartNo = "HUB-5P", Description = "Switch hub 24V DC",
        Width = 30, Height = 120, Depth = 70,
        Pins = [new("+", PinKind.Power, PinSide.Left), new("-", PinKind.Power, PinSide.Left), new("Port 1", PinKind.Network, PinSide.Right)],
    };



    public static Part FieldDevice(string partNo, string description, params string[] pins) =>
        FieldDevice(partNo, description, 0, 0, pins);

    public static Part RoundDevice(string partNo, string description, double diameter, params string[] pins) => new()
    {
        Brand = "(confirm)", PartNo = partNo, Description = description, Width = diameter, Height = diameter, Round = true,
        Pins = pins.Select(p => new PinDef(p, PinKind.Power)).ToList(),
    };

    public static Part FieldDevice(string partNo, string description, double width, double height, params string[] pins) => new()
    {
        Brand = "(confirm)", PartNo = partNo, Description = description, Width = width, Height = height,
        Pins = pins.Select(p => new PinDef(p, PinKind.Power)).ToList(),
    };
}

/// <summary>
/// IDEC BN-series DIN-rail terminal blocks. Width is the pitch along the rail, Height the
/// length across the rail (mm), from the IDEC BNH/BN catalog drawings.
/// </summary>
public static class IdecParts
{
    /// <summary>Main power terminal: 600 V 15 A, M3.5, 22-14 AWG.</summary>
    public static Part Bnh15Lw() => new()
    {
        Brand = "IDEC", PartNo = "BNH15LW", Description = "Terminal block 15A M3.5 (main power)",
        Width = 10.5, Height = 38, Depth = 33.5,
    };

    /// <summary>
    /// Two-level signal terminal. Dimensions from the IDEC two-level BN terminal (BNDH15W drawing:
    /// 8 mm pitch, 62 mm across the rail); check against the BHDH15MW catalog page.
    /// </summary>
    public static Part Bhdh15Mw() => new()
    {
        Brand = "IDEC", PartNo = "BHDH15MW", Description = "Two-level terminal block (signal)",
        Width = 8, Height = 62, Depth = 55.5,
    };
}
