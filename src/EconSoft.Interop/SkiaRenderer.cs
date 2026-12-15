using EconSoft.Core.Drawing;
using SkiaSharp;

namespace EconSoft.Interop;

/// <summary>
/// Draws a sheet onto any Skia canvas (PDF page, PNG image, or the app's drawing view).
/// Converts sheet mm (Y up) to canvas units (Y down).
/// </summary>
public static class SkiaRenderer
{
    static readonly SKTypeface Font = SKTypeface.FromFamilyName("monospace") ?? SKTypeface.Default;

    static readonly Dictionary<string, SKColor> Colours = new()
    {
        [Layers.Wires] = new SKColor(0, 0, 0),
        [Layers.CrossRef] = new SKColor(150, 0, 150),
        [Layers.Dimensions] = new SKColor(0, 110, 0),
    };

    /// <param name="scale">Canvas units per mm.</param>
    public static void Render(SKCanvas canvas, SheetDrawing sheet, float scale, bool colour = false)
    {
        canvas.Save();
        canvas.Scale(scale, scale);
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var font = new SKFont(Font, 1);
        float H = (float)sheet.Height;
        SKPoint P(Pt p) => new((float)p.X, H - (float)p.Y);

        void Draw(Primitive item)
        {
            var c = colour && Colours.TryGetValue(item.Layer, out var col) ? col : SKColors.Black;
            stroke.Color = c;
            fill.Color = c;
            switch (item)
            {
                case LineP l:
                    stroke.StrokeWidth = (float)l.Weight;
                    canvas.DrawLine(P(l.A), P(l.B), stroke);
                    break;
                case RectP r:
                    stroke.StrokeWidth = (float)r.Weight;
                    canvas.DrawRect(SKRect.Create((float)r.Min.X, H - (float)r.Max.Y,
                        (float)(r.Max.X - r.Min.X), (float)(r.Max.Y - r.Min.Y)), stroke);
                    break;
                case CircleP ci:
                    stroke.StrokeWidth = (float)ci.Weight;
                    canvas.DrawCircle(P(ci.Center), (float)ci.Radius, stroke);
                    break;
                case TextP t:
                    // Cap height is about 0.72 of the em size for most fonts; size so letters match CAD text height.
                    font.Size = (float)(t.Height / 0.72);
                    var align = t.Align switch { HAlign.Center => SKTextAlign.Center, HAlign.Right => SKTextAlign.Right, _ => SKTextAlign.Left };
                    var at = P(t.At);
                    canvas.Save();
                    canvas.Translate(at.X, at.Y);
                    if (t.Rotation != 0) canvas.RotateDegrees((float)-t.Rotation);
                    canvas.DrawText(t.Value, 0, 0, align, font, fill);
                    canvas.Restore();
                    break;
                case DimP d:
                    foreach (var part in d.Explode()) Draw(part);
                    break;
            }
        }

        foreach (var item in sheet.Items) Draw(item);
        canvas.Restore();
    }
}

/// <summary>PDF and PNG output built on <see cref="SkiaRenderer"/>.</summary>
public static class PdfExporter
{
    const float PtPerMm = 72f / 25.4f;

    /// <summary>Multi-page PDF, one page per sheet at true paper size.</summary>
    public static void Export(IReadOnlyList<SheetDrawing> sheets, string path, string title = "")
    {
        using var stream = File.Create(path);
        var meta = new SKDocumentPdfMetadata { Title = title, Creator = "EconSoft", Producer = "EconSoft" };
        using var doc = SKDocument.CreatePdf(stream, meta);
        foreach (var sheet in sheets)
        {
            var canvas = doc.BeginPage((float)sheet.Width * PtPerMm, (float)sheet.Height * PtPerMm);
            SkiaRenderer.Render(canvas, sheet, PtPerMm);
            doc.EndPage();
        }
        doc.Close();
    }

    /// <summary>PNG preview of one sheet at the given pixels per mm.</summary>
    public static void ExportPng(SheetDrawing sheet, string path, float pxPerMm = 4)
    {
        var info = new SKImageInfo((int)(sheet.Width * pxPerMm), (int)(sheet.Height * pxPerMm));
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        SkiaRenderer.Render(surface.Canvas, sheet, pxPerMm, colour: true);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var f = File.Create(path);
        data.SaveTo(f);
    }
}
