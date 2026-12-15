using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Interop;
using EconSoft.Sheets.Generators;
using SkiaSharp;

namespace EconSoft.App;

/// <summary>
/// Create or edit a custom component: maker, part number, size for the panel layout, pins for the
/// wiring symbol and the tag prefix. A live preview shows the symbol and the footprint.
/// </summary>
public sealed class PartEditorWindow : Window
{
    readonly TextBox _brand = new(), _partNo = new(), _description = new(), _prefix = new(), _unit = new();
    readonly NumericUpDown _w = Num(), _h = Num(), _d = Num();
    readonly CheckBox _round = new() { Content = "Round (pilot lamp, push button, selector)" };
    readonly CheckBox _toLibrary = new() { Content = "Also save to my library (use in every project)", IsChecked = true };
    readonly TextBox _pins = new() { AcceptsReturn = true, Height = 170, FontFamily = new FontFamily("Consolas, Menlo, DejaVu Sans Mono, monospace") };
    readonly Image _preview = new() { Stretch = Stretch.None };
    readonly TextBlock _error = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
    readonly Part? _original;
    readonly Func<string, bool> _partNoTaken;

    public bool SaveToLibrary => _toLibrary.IsChecked == true;

    static NumericUpDown Num() => new() { Minimum = 0, Maximum = 5000, Increment = 0.5m, FormatString = "0.##", Width = 80, ShowButtonSpinner = false };

    public PartEditorWindow(Part? part, Func<string, bool> partNoTaken)
    {
        _original = part;
        _partNoTaken = partNoTaken;
        Title = part is null ? "New custom component" : $"Edit component {part.PartNo}";
        Width = 860;
        Height = 640;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#EEF1F5"));

        _brand.Text = part?.Brand ?? "Custom";
        _partNo.Text = part?.PartNo ?? "";
        _description.Text = part?.Description ?? "";
        _prefix.Text = part?.TagPrefix is { Length: > 0 } t ? t : "U";
        _unit.Text = part?.Unit ?? "pcs";
        _w.Value = (decimal)(part?.Width ?? 40);
        _h.Value = (decimal)(part?.Height ?? 60);
        _d.Value = (decimal)(part?.Depth ?? 0);
        _round.IsChecked = part?.Round ?? false;
        _pins.Text = part is null ? "1 L\n2 L\n3 R\n4 R" : string.Join("\n", part.Pins.Select(p => p.Side switch
        {
            PinSide.Left => $"{p.Name} L",
            PinSide.Right => $"{p.Name} R",
            _ => p.Name,
        }));
        if (part?.Outline.Count > 0) { _w.IsEnabled = false; _h.IsEnabled = false; }

        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto"), RowSpacing = 6 };
        void Row(int r, string label, Control c)
        {
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.DimGray };
            Grid.SetRow(l, r); Grid.SetRow(c, r); Grid.SetColumn(c, 1);
            form.Children.Add(l); form.Children.Add(c);
        }
        var size = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var (lbl, n) in new[] { ("W", _w), ("H", _h), ("D", _d) })
        {
            size.Children.Add(new TextBlock { Text = lbl, VerticalAlignment = VerticalAlignment.Center });
            size.Children.Add(n);
        }
        size.Children.Add(new TextBlock { Text = "mm", VerticalAlignment = VerticalAlignment.Center });
        Row(0, "Maker", _brand);
        Row(1, "Part no.", _partNo);
        Row(2, "Description", _description);
        Row(3, "Tag prefix", _prefix);
        Row(4, "Unit", _unit);
        Row(5, "Size", size);
        Row(6, "", _round);
        Row(7, "", _toLibrary);

        var left = new StackPanel { Spacing = 8, Width = 430 };
        left.Children.Add(form);
        left.Children.Add(new TextBlock { Text = "Pins: one per line, name then L or R for the symbol side (blank = automatic)", Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap });
        left.Children.Add(_pins);
        if (part?.Outline.Count > 0)
            left.Children.Add(new TextBlock { Text = $"Outline imported from DXF ({part.Outline.Count} segments); size comes from the drawing.", Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap });
        left.Children.Add(_error);

        var right = new StackPanel { Spacing = 6 };
        right.Children.Add(new TextBlock { Text = "Preview: wiring symbol and panel footprint (1:2)", Foreground = Brushes.DimGray });
        right.Children.Add(new Border { Background = Brushes.White, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Child = _preview, Width = 370, Height = 470 });

        var ok = new Button { Content = part is null ? "Create" : "Save", IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => { if (Build(out var p, out var err)) Close(p); else _error.Text = err; };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var body = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        body.Children.Add(left);
        body.Children.Add(right);
        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Content = root;

        foreach (var tb in new[] { _brand, _partNo, _description, _pins, _prefix }) tb.TextChanged += (_, _) => UpdatePreview();
        foreach (var n in new[] { _w, _h, _d }) n.ValueChanged += (_, _) => UpdatePreview();
        _round.IsCheckedChanged += (_, _) => UpdatePreview();
        UpdatePreview();
    }

    /// <summary>Fills the form from a part (used for templates and screenshots).</summary>
    public void Prefill(Part part)
    {
        _brand.Text = part.Brand; _partNo.Text = part.PartNo; _description.Text = part.Description;
        _prefix.Text = part.TagPrefix; _unit.Text = part.Unit;
        _w.Value = (decimal)part.Width; _h.Value = (decimal)part.Height; _d.Value = (decimal)part.Depth;
        _round.IsChecked = part.Round;
        _pins.Text = string.Join("\n", part.Pins.Select(p => p.Side switch { PinSide.Left => $"{p.Name} L", PinSide.Right => $"{p.Name} R", _ => p.Name }));
        UpdatePreview();
    }

    public static List<PinDef> ParsePins(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line =>
            {
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                var side = parts.Length > 1 ? parts[^1].ToUpperInvariant() switch { "L" => PinSide.Left, "R" => PinSide.Right, _ => PinSide.Auto } : PinSide.Auto;
                string name = side == PinSide.Auto ? line : string.Join(' ', parts[..^1]);
                return new PinDef(name, PinKind.Power, side);
            }).ToList();

    bool Build(out Part part, out string error)
    {
        part = null!;
        error = "";
        string no = _partNo.Text?.Trim() ?? "";
        if (no.Length == 0) { error = "Enter a part number."; return false; }
        if (no != _original?.PartNo && _partNoTaken(no)) { error = $"Part number {no} is already used."; return false; }
        var pins = ParsePins(_pins.Text);
        var dup = pins.GroupBy(p => p.Name).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) { error = $"Pin {dup.Key} is listed twice."; return false; }
        double w = (double)(_w.Value ?? 0), h = (double)(_h.Value ?? 0);
        if (w <= 0 || (h <= 0 && _round.IsChecked != true)) { error = "Width and height must be more than 0 mm."; return false; }
        var template = _original ?? new Part { Brand = "", PartNo = "", Description = "" };
        part = template.With(brand: _brand.Text?.Trim() is { Length: > 0 } b ? b : "Custom", partNo: no,
            description: _description.Text?.Trim() ?? "", width: w, height: _round.IsChecked == true ? w : h,
            depth: (double)(_d.Value ?? 0), round: _round.IsChecked == true, pins: pins,
            tagPrefix: _prefix.Text?.Trim() is { Length: > 0 } t ? t : "U", unit: _unit.Text?.Trim() is { Length: > 0 } u ? u : "pcs");
        return true;
    }

    void UpdatePreview()
    {
        if (!Build(out var part, out _))
            part = new Part { Brand = "", PartNo = _partNo.Text ?? "", Description = _description.Text ?? "", Width = 10, Height = 10, Pins = ParsePins(_pins.Text) };
        const double k = 4.2; // px per mm
        var info = new SKImageInfo(370, 470);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);

        // Symbol, using the same generator as the wiring sheets.
        var p = new Project();
        var s = p.AddSheet(SheetType.FreeDrawing, "preview");
        var pv = part.With(partNo: string.IsNullOrWhiteSpace(part.PartNo) ? "PART-NO" : part.PartNo);
        p.AddPart(pv);
        double sw = ManualSheet.BoxWidth(pv), sh = ManualSheet.BoxHeight(pv);
        var symbolArea = new SheetDrawing(370 / k, 250 / k, "");
        p.AddDevice((_prefix.Text?.Trim() is { Length: > 0 } t ? t : "U") + "1", pv.PartNo);
        s.Symbols[p.Devices[0].Tag] = new Pt((370 / k - sw) / 2, 250 / k - (250 / k - sh) / 2);
        ManualSheet.Draw(symbolArea, p, s);
        SkiaRenderer.Render(surface.Canvas, symbolArea, (float)k, colour: true);

        // Footprint at 1:2 below.
        using var paint = new SKPaint { IsStroke = true, StrokeWidth = 1.5f, Color = SKColors.Black, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 12);
        using var textPaint = new SKPaint { Color = SKColors.DimGray, IsAntialias = true };
        float fx = 20, fy = 270, scale = 1.0f / 2 * 3.0f;
        float fw = (float)part.Width * scale, fh = (float)(part.Round ? part.Width : part.Height) * scale;
        float max = Math.Max(fw / 330, fh / 170);
        if (max > 1) { fw /= max; fh /= max; scale /= max; }
        if (part.Outline.Count > 0)
            foreach (var o in part.Outline)
                surface.Canvas.DrawLine(fx + (float)o.X1 * scale, fy + fh - (float)o.Y1 * scale, fx + (float)o.X2 * scale, fy + fh - (float)o.Y2 * scale, paint);
        else if (part.Round) surface.Canvas.DrawCircle(fx + fw / 2, fy + fh / 2, fw / 2, paint);
        else surface.Canvas.DrawRect(fx, fy, fw, fh, paint);
        surface.Canvas.DrawText($"{part.Width:0.#} x {(part.Round ? part.Width : part.Height):0.#} mm", fx, fy + fh + 16, font, textPaint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        _preview.Source = new Bitmap(data.AsStream());
    }
}
