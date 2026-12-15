using EconSoft.Core.Model;
using EconSoft.Library.Brands;

namespace EconSoft.Library;

/// <summary>A library entry: a part and the tag prefix new devices of it get (PS -> PS1, PS2 ...).</summary>
public sealed record CatalogEntry(string Brand, string Group, Part Part, string TagPrefix);

/// <summary>
/// The parts the editor offers, grouped by brand. Omron first; Mitsubishi, Keyence, Siemens and AB
/// are added the same way. Parts imported from DXF live in the project and are listed separately.
/// </summary>
public static class PartCatalog
{
    public static IReadOnlyList<CatalogEntry> All() =>
    [
        new("Omron", "PLC", OmronParts.Cj1PowerSupply(), "PLC-PS"),
        new("Omron", "PLC", OmronParts.Cj2Cpu(), "PLC"),
        new("Omron", "PLC", OmronParts.OutputCard16(), "OUT"),
        new("Omron", "PLC", OmronParts.AnalogIn8(), "AI"),
        new("Omron", "PLC", OmronParts.AnalogIn4(), "AI"),
        new("Omron", "PLC", OmronParts.DeviceNetMaster(), "DN"),
        new("Omron", "PLC", OmronParts.EndCover(), "END"),
        new("Omron", "Power supply", OmronParts.PowerSupply24V120W(), "PS"),
        new("IDEC", "Terminals", IdecParts.Bnh15Lw(), "X"),
        new("IDEC", "Terminals", IdecParts.Bhdh15Mw(), "X"),
        new("Generic", "Protection", GenericParts.CircuitProtector(), "CP"),
        new("Generic", "Protection", GenericParts.NoiseFilter(), "NF"),
        new("Generic", "Network", GenericParts.SwitchHub(), "HUB"),
        new("Generic", "Control", Relay(), "CR"),
        new("Generic", "Control", PushButton(), "PB"),
        new("Generic", "Control", PilotLamp(), "PL"),
    ];

    /// <summary>Tag prefix for a part that is not in the catalog (imported or custom).</summary>
    public static string PrefixFor(Part part) =>
        part.TagPrefix is { Length: > 0 } t ? t : All().FirstOrDefault(e => e.Part.PartNo == part.PartNo)?.TagPrefix ?? "U";

    static Part Relay() => new()
    {
        Brand = "(confirm)", PartNo = "RELAY-24VDC-1C", Description = "Control relay 24V DC 1 c/o",
        Width = 16, Height = 30, Depth = 30,
        Pins = [new("A1", PinKind.Power, PinSide.Left), new("A2", PinKind.Power, PinSide.Left),
                new("11", PinKind.DigitalOut, PinSide.Right), new("12", PinKind.DigitalOut, PinSide.Right), new("14", PinKind.DigitalOut, PinSide.Right)],
    };

    static Part PushButton() => new()
    {
        Brand = "(confirm)", PartNo = "PB-22-1NO", Description = "Push button 22 mm 1NO",
        Width = 30, Height = 30, Round = true,
        Pins = [new("13", PinKind.DigitalIn, PinSide.Left), new("14", PinKind.DigitalIn, PinSide.Right)],
    };

    static Part PilotLamp() => new()
    {
        Brand = "(confirm)", PartNo = "PL-22-24V", Description = "Pilot lamp 22 mm 24V",
        Width = 30, Height = 30, Round = true,
        Pins = [new("X1", PinKind.Power, PinSide.Left), new("X2", PinKind.Power, PinSide.Right)],
    };
}
