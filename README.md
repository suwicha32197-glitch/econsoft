# EconSoft

Electrical drawing software for industrial control panels. Electrical engineers
enter devices, terminals and wires once; every sheet, the Material list and the
wire list are generated from that one project model, so they always agree.

Runs on Windows and macOS (C# / .NET 10 / Avalonia).

## Status: prototype (step 3)

The prototype rebuilds the 2024-Parameter sample (Omron CJ panel, DDK Thailand) as
project data and generates the drawing set from it:

| # | Sheet | Type |
|---|-------|------|
| 1 | Panel Layout | Panel layout, enclosure 500 x 600, backplate 440 x 540, real-mm dimensions |
| 2 | Terminal Layout | Terminal diagram, TB1 and two-level TB2 (1-38) |
| 3 | Wiring Power | Wiring diagram |
| 4 | Wiring Output | Wiring diagram (CJ1W-OC211) |
| 5-6 | Wiring Analog 01/02 | Wiring diagram (CJ1W-AD081-V1, AD041-V1) |
| 7 | DeviceNet Connection | Cabling diagram |
| 8 | External Connection | Field wiring: panel terminals to field devices through LiY-CY cables |
| 9 | System Overview | High-level wiring diagram |
| 10 | Component List | Material list sheet |
| 11 | Wire List | Wire list with "drawn on sheet" cross-references |
| 12 | Cable Spec Summary | Every cable (type, cores x size, shield, from/to, length) plus totals by spec |
| 13 | Material Summary | All material for purchasing: devices, terminals, panel material, wire by size/colour (m), cable by spec (m) |

Outputs: multi-page PDF, DXF (one file per sheet and one file with all sheets),
Excel workbook with the Material list, wire list, Material summary and cable summary.

## Engineer controls in the prototype

- **Title block position:** bottom (default), top, left or right, set for the project and
  overridable per sheet. Drawing area, grid bands and cross-reference grid adapt.
- **Title block text direction:** normal (left-to-right; bottom-to-top on the sides) or flipped
  (upside down; top-to-bottom on the sides), project setting with per-sheet override.
- **Movable labels:** device tags, wire numbers, wire colours, cable labels and cross-references can
  be dragged in the app; the offset is kept when the sheet is regenerated. "Reset label positions"
  puts them back.

## Layout

```
src/
  EconSoft.Core      project model, Material list, wire list, where-used, drawing primitives
  EconSoft.Library   device library (Omron starter parts) and the sample project
  EconSoft.Sheets    sheet frame + title block, one generator per sheet type
  EconSoft.Interop   DXF (ACadSharp), PDF/PNG (SkiaSharp), Excel (ClosedXML)
  EconSoft.Cli       command-line export
  EconSoft.App       Avalonia desktop app: CAD-style workspace (ribbon, project tree, zoom/pan canvas, properties, lists, export)
tests/
  EconSoft.Tests     xUnit tests
```

## Build and run

Requires the .NET 10 SDK.

```sh
dotnet build EconSoft.slnx
dotnet test

# Desktop app (Windows / macOS / Linux)
dotnet run --project src/EconSoft.App

# Export the sample drawing set to ./out (add --png for previews, --title-side left|right|top|bottom, --title-text normal|flipped)
dotnet run --project src/EconSoft.Cli -- export-sample out --png
```

Set `AVALONIA_TELEMETRY_OPTOUT=1` to stop Avalonia's build telemetry.

## Known prototype limits

- Omron CJ unit widths and IDEC terminal sizes (BNH15LW, BHDH15MW) come from catalogs; other part sizes and panel positions were measured from
  the original Panel Layout sheet. Part numbers marked `(confirm)` are placeholders.
- Cable lengths in the sample are placeholders; wire lengths are estimated from the panel layout
  (horizontal + vertical distance + 0.3 m allowance) until real lengths are entered.
- Terminal assignments follow the sample's pattern but are not a copy of every marking.
- Editor (step 4, first slice): hand-drawn sheets (Insert > New drawing, or any new Free drawing / Wiring /
  High-level / Cabling sheet) take devices from the Library and wires drawn pin to pin; symbols move with wires
  following and delete with Del. On the Panel Layout, devices and terminal strips move at real size (5 mm steps)
  and Library or DXF parts can be placed on the door or backplate. Generated sample sheets stay generated.
- Cables: Cable tool (C) picks drawn wires, Make cable (Enter) bundles them; the outline and spec label are drawn
  beside the cores and the cable joins the cable list. Click a wire or cable to edit size, colour, type and length.
- Undo / Redo (Ctrl+Z, Ctrl+Y) for every editor change, up to 100 steps.
- Custom components: Library > + New component, or Edit component on a device (pins with L/R side, size, maker,
  tag prefix, round). Also used to add pins to parts imported from DXF. "My parts" are kept in
  `%APPDATA%/EconSoft/custom-parts.json` (macOS: `~/.config/EconSoft/`) for every project.
- Not yet: editing terminal markings by hand, cable routing on generated sheets.
- Long lists do not yet continue onto a second sheet.
- Cross-references give the sheet number; grid cell (e.g. /5.C3) comes with the editor.
- Only the IEC look is drawn; ANSI/JIC and JIS symbol sets come with the symbol library.
- Projects save and open as `.econ` files (format 1: JSON). The SQLite container can replace it behind `ProjectFile`.
- DXF import (Insert > DXF part) reads lines, polylines, arcs, circles, ellipses and blocks, and makes a part at true
  size from the drawing extents ($INSUNITS respected; unitless = mm). Text and dimensions are skipped.
