using EconSoft.Core.Model;
using EconSoft.Interop;
using EconSoft.Library.Samples;
using EconSoft.Sheets;

// Usage: econsoft export-sample [outputDir] [--png] [--title-side bottom|top|left|right] [--title-text normal|flipped]
// Builds the 2024-Parameter sample project and writes PDF, DXF (all sheets + one per sheet) and Excel lists.
if (args.Length == 0 || args[0] != "export-sample")
{
    Console.WriteLine("Usage: econsoft export-sample [outputDir] [--png] [--title-side bottom|top|left|right] [--title-text normal|flipped]");
    return 1;
}

string outDir = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : "out";
bool png = args.Contains("--png");
Directory.CreateDirectory(outDir);

var project = SampleProjects.Parameter2024();
int sideArg = Array.IndexOf(args, "--title-side");
if (sideArg > 0 && sideArg + 1 < args.Length)
    project.TitleBlockSide = Enum.Parse<EconSoft.Core.Drawing.TitleBlockSide>(args[sideArg + 1], ignoreCase: true);
int dirArg = Array.IndexOf(args, "--title-text");
if (dirArg > 0 && dirArg + 1 < args.Length)
    project.TitleTextDirection = Enum.Parse<EconSoft.Core.Drawing.TitleTextDirection>(args[dirArg + 1], ignoreCase: true);
var sheets = SheetBuilder.BuildAll(project);

PdfExporter.Export(sheets, Path.Combine(outDir, $"{project.Name}.pdf"), project.Name);
DxfExporter.Export(sheets, Path.Combine(outDir, $"{project.Name}-all-sheets.dxf"));
for (int i = 0; i < sheets.Count; i++)
{
    string stem = $"{i + 1:00}-{Safe(sheets[i].Title)}";
    DxfExporter.Export(sheets[i], Path.Combine(outDir, stem + ".dxf"));
    if (png) PdfExporter.ExportPng(sheets[i], Path.Combine(outDir, stem + ".png"));
}
ExcelExporter.Export(project, Path.Combine(outDir, $"{project.Name}-lists.xlsx"));

Console.WriteLine($"Wrote {sheets.Count} sheets for {project.Name} to {Path.GetFullPath(outDir)}");
foreach (var s in project.Sheets)
    Console.WriteLine($"  {project.SheetNumber(s),2}/{project.Sheets.Count}  {s.Type,-16} {s.Title}");
return 0;

static string Safe(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
