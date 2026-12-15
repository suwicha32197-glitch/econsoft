using EconSoft.Core.Model;
using EconSoft.Library.Brands;

namespace EconSoft.Library.Samples;

/// <summary>
/// Rebuilds the 2024-Parameter sample (Omron CJ panel, 500 x 600 enclosure) as project data.
/// Terminal assignments follow the sample's pattern; exact markings should be checked
/// against the original before using this as a template.
/// </summary>
public static class SampleProjects
{
    public static Project Parameter2024()
    {
        var p = new Project { Name = "2024-Parameter" };
        p.TitleBlock.Customer = "DDK Thailand";
        p.TitleBlock.DesignBy = "Suwicha";
        p.TitleBlock.LeftLogoText = "CODEV";
        p.TitleBlock.RightLogoText = "OMRON";
        // Sizes and positions below were measured from the original Panel Layout sheet (mm).
        p.Enclosure = new Enclosure
        {
            Width = 500, Height = 600, BackplateWidth = 440, BackplateHeight = 540,
            Handle = (65, 268, 37, 97),
        };
        p.Enclosure.Ducts.AddRange([
            new Duct(0, 0, 40, 540), new Duct(400, 0, 40, 540),        // vertical ducts left and right
            new Duct(40, 500, 360, 40), new Duct(40, 305, 360, 40),     // horizontal ducts
            new Duct(40, 137, 360, 40),
        ]);

        foreach (var part in OmronParts.All()) p.AddPart(part);
        p.AddPart(GenericParts.CircuitProtector());
        p.AddPart(GenericParts.NoiseFilter());
        p.AddPart(GenericParts.SwitchHub());
        p.AddPart(GenericParts.Terminal());
        p.AddPart(GenericParts.Terminal2Level());
        p.AddPart(GenericParts.FieldDevice("RECT-DN", "Rectifier (DeviceNet slave)", "V+", "CAN L", "Shield", "CAN H", "V-"));
        p.AddPart(GenericParts.FieldDevice("FM-4-20", "FLOW Meter", "+", "-"));
        p.AddPart(GenericParts.FieldDevice("DP32", "Level Display DP32", "OUT+", "OUT-", "IN+", "IN-"));
        p.AddPart(GenericParts.FieldDevice("PS-24V-FLD", "Supply", "+", "-"));
        p.AddPart(GenericParts.RoundDevice("TX-LVL", "transmitter", 14, "1", "2"));
        p.AddPart(GenericParts.RoundDevice("SW-22", "Door switch / indicator 22 mm (bezel 34)", 34, "1", "2"));

        // Top row on the backplate (mm from backplate bottom-left).
        Place(p.AddDevice("CP1", "CP-2P"), 75, 387);
        Place(p.AddDevice("PS1", "S8VK-G12024"), 196, 360);
        Place(p.AddDevice("HUB1", "HUB-5P"), 263, 362);
        Place(p.AddDevice("NF1", "RHSN-2006"), 323, 375);
        // PLC rack: unit widths from the CJ-series datasheets.
        double rx = 48, ry = 205;
        foreach (var (tag, part) in new[]
        {
            ("PLC-PS", "CJ1W-PA205R"), ("PLC", "CJ2M-CPU31"), ("OUT00", "CJ1W-OC211"), ("AI1", "CJ1W-AD081-V1"),
            ("AI2", "CJ1W-AD081-V1"), ("AI3", "CJ1W-AD081-V1"), ("AI4", "CJ1W-AD041-V1"), ("DN1", "CJ1W-DRM21"),
            ("END1", "CJ1W-TER01"),
        })
        {
            var dev = p.AddDevice(tag, part);
            Place(dev, rx, ry);
            rx += dev.Part.Width;
        }
        p.Device("OUT00").Label = "PLC OUTPUT 00";
        for (int i = 1; i <= 4; i++) p.Device($"AI{i}").Label = $"PLC ANALOG IN 0{i}";
        // Door and field devices.
        Place(p.AddDevice("SW1", "SW-22", DeviceLocation.Door), 227, 478);
        p.AddDevice("RECT1", "RECT-DN", DeviceLocation.Field);
        p.AddDevice("RECT2", "RECT-DN", DeviceLocation.Field);
        p.AddDevice("FM1", "FM-4-20", DeviceLocation.Field);
        p.AddDevice("LD1", "DP32", DeviceLocation.Field);
        p.AddDevice("SUP1", "PS-24V-FLD", DeviceLocation.Field);
        p.AddDevice("LT1", "TX-LVL", DeviceLocation.Field);

        // Terminal strips.
        var tb1 = p.AddTerminalStrip("TB1", "TERM-4", 3, twoLevel: false);
        tb1.X = 48; tb1.Y = 57;
        tb1.Mark(1, "L"); tb1.Mark(2, "N"); tb1.Mark(3, "E");
        var tb2 = p.AddTerminalStrip("TB2", "TERM-2L-2.5", 38, twoLevel: true);
        tb2.X = 88; tb2.Y = 47;

        // Power wiring.
        p.AddWire("L", new("TB1", "1"), new("CP1", "1"), "1.25 mm²", "Black");
        p.AddWire("N", new("TB1", "2"), new("CP1", "3"), "1.25 mm²", "Black");
        p.AddWire("L1", new("CP1", "2"), new("NF1", "1"), "1.25 mm²", "Black");
        p.AddWire("N1", new("CP1", "4"), new("NF1", "2"), "1.25 mm²", "Black");
        p.AddWire("L2", new("NF1", "3"), new("PLC-PS", "L"), "1.25 mm²", "Black");
        p.AddWire("N2", new("NF1", "4"), new("PLC-PS", "N"), "1.25 mm²", "Black");
        p.AddWire("L2", new("NF1", "3"), new("PS1", "L"), "1.25 mm²", "Black");
        p.AddWire("N2", new("NF1", "4"), new("PS1", "N"), "1.25 mm²", "Black");
        p.AddWire("P24", new("PS1", "+V"), new("HUB1", "+"), "0.75 mm²", "Red");
        p.AddWire("N24", new("PS1", "-V"), new("HUB1", "-"), "0.75 mm²", "Blue");
        p.AddWire("P24", new("PS1", "+V"), new("TB2", "37U"), "0.75 mm²", "Red");
        p.AddWire("N24", new("PS1", "-V"), new("TB2", "37L"), "0.75 mm²", "Blue");
        tb2.Mark(37, "P24", 0); tb2.Mark(37, "N24", 1);
        tb2.Mark(38, "P24", 0); tb2.Mark(38, "N24", 1);

        // Outputs: OUT00..OUT15 on TB2 1..8, upper = even, lower = odd.
        for (int i = 0; i < 16; i++)
        {
            int term = i / 2 + 1;
            string level = i % 2 == 0 ? "U" : "L";
            string name = $"OUT{i:00}";
            p.AddWire(name, new("OUT00", i.ToString("00")), new("TB2", $"{term}{level}"), "0.75 mm²", "Grey");
            tb2.Mark(term, name, i % 2);
        }
        p.AddWire("P24", new("OUT00", "COM"), new("TB2", "38U"), "0.75 mm²", "Red");

        // Analog inputs: channel + on upper level, - on lower level, from terminal 9 upwards.
        int t = 9;
        foreach (var (tag, ch) in new[] { ("AI1", 8), ("AI2", 8), ("AI3", 8), ("AI4", 4) })
        {
            int n = int.Parse(tag[2..]);
            for (int c = 1; c <= ch && t <= 36; c++, t++)
            {
                p.AddWire($"AI{n}-{c}+", new(tag, $"{c}+"), new("TB2", $"{t}U"), "0.5 mm²", "White");
                p.AddWire($"AI{n}-{c}-", new(tag, $"{c}-"), new("TB2", $"{t}L"), "0.5 mm²", "White");
                tb2.Mark(t, $"AI{n}-{c}+", 0);
                tb2.Mark(t, $"AI{n}-{c}-", 1);
            }
        }

        // Cables.
        // Cable sizes follow common practice; lengths are placeholders until site measurements exist.
        p.Cables.Add(new Cable("DN-C1", "DeviceNet thin cable", 5, true, "DN1", "RECT1", "0.2 mm²", 15));
        p.Cables.Add(new Cable("DN-C2", "DeviceNet thin cable", 5, true, "RECT1", "RECT2", "0.2 mm²", 10));
        p.Cables.Add(new Cable("W1", "LiY-CY", 2, true, "TB2", "FM1", "0.75 mm²", 20));
        p.Cables.Add(new Cable("W2", "LiY-CY", 2, true, "TB2", "LD1", "0.75 mm²", 25));

        // External (field) wiring, sheet 8: conductors of W1/W2 from TB2 to the field devices,
        // plus the local loop between the level display, its supply and the transmitter.
        p.AddWire("AI4-1+", new("TB2", "33U"), new("FM1", "+"), "0.75 mm²", "Pink", "W1");
        p.AddWire("AI4-1-", new("TB2", "33L"), new("FM1", "-"), "0.75 mm²", "Blue", "W1");
        p.AddWire("AI4-2+", new("TB2", "34U"), new("LD1", "OUT+"), "0.75 mm²", "White", "W2");
        p.AddWire("AI4-2-", new("TB2", "34L"), new("LD1", "OUT-"), "0.75 mm²", "Brown", "W2");
        p.AddWire("F1", new("SUP1", "+"), new("LT1", "1"), "0.75 mm²");
        p.AddWire("F2", new("LT1", "2"), new("LD1", "IN+"), "0.75 mm²");
        p.AddWire("F3", new("LD1", "IN-"), new("SUP1", "-"), "0.75 mm²");
        p.Cables.Add(new Cable("LAN1", "LAN cable CAT5e", 8, false, "PLC", "HUB1", "24 AWG", 1));

        // Manual Material lines (no drawing symbol).
        p.ManualMaterial.Add(new ManualMaterialLine("(confirm)", "ENC-500x600", "Enclosure 500 x 600 with backplate 440 x 540", 1, "set"));
        p.ManualMaterial.Add(new ManualMaterialLine("(confirm)", "DIN-35", "DIN rail 35 mm", 2, "m"));

        // Drawing set: the eight sample sheets, plus the new list and overview sheet types.
        p.AddSheet(SheetType.PanelLayout, "Panel Layout");
        p.AddSheet(SheetType.TerminalDiagram, "Terminal Layout");
        p.AddSheet(SheetType.WiringDiagram, "Wiring Power").DeviceTags.AddRange(["CP1", "NF1", "PLC-PS", "PS1", "HUB1"]);
        p.AddSheet(SheetType.WiringDiagram, "Wiring Output").DeviceTags.Add("OUT00");
        p.AddSheet(SheetType.WiringDiagram, "Wiring Analog 01").DeviceTags.AddRange(["AI1", "AI2"]);
        p.AddSheet(SheetType.WiringDiagram, "Wiring Analog 02").DeviceTags.AddRange(["AI3", "AI4"]);
        p.AddSheet(SheetType.CablingDiagram, "DeviceNet Connection").DeviceTags.AddRange(["DN1", "RECT1", "RECT2"]);
        p.AddSheet(SheetType.WiringDiagram, "External Connection").DeviceTags.AddRange(["FM1", "LD1", "SUP1", "LT1"]);
        p.AddSheet(SheetType.HighLevelWiring, "System Overview");
        p.AddSheet(SheetType.ComponentList, "Component List");
        p.AddSheet(SheetType.WireList, "Wire List");
        p.AddSheet(SheetType.CableList, "Cable Spec Summary");
        p.AddSheet(SheetType.MaterialSummary, "Material Summary");
        return p;
    }

    static void Place(Device d, double x, double y) { d.X = x; d.Y = y; }
}
