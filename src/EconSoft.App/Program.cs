using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Input;
using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Interop;
using EconSoft.Library.Samples;
using EconSoft.Sheets;
using SkiaSharp;

namespace EconSoft.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(SampleProjects.Parameter2024());
            desktop.MainWindow = window;
            // econsoft --screenshots <dir>: capture every sheet and tab, then exit (used for docs and review).
            var args = desktop.Args ?? [];
            int i = Array.IndexOf(args, "--screenshots");
            if (i >= 0 && i + 1 < args.Length)
                window.Opened += async (_, _) => { await window.CaptureAll(args[i + 1]); desktop.Shutdown(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>
/// Prototype main window: sheet list on the left, sheet preview in the middle,
/// Material list / wire list / where-used below. All UI text is English for now;
/// it moves to resource files when Thai is added.
/// </summary>
public sealed class MainWindow : Window
{
    readonly Project _project;
    readonly ListBox _sheets = new();
    TabControl _lists = null!;
    ComboBox _sideBox = null!, _directionBox = null!;
    readonly Image _preview = new() { Stretch = Stretch.Uniform };
    readonly Slider _zoom = new() { Minimum = 1, Maximum = 8, Value = 2.5, Width = 160 };
    readonly TextBlock _status = new() { Margin = new Thickness(8, 4) };
    readonly TextBox _whereUsedInput = new() { PlaceholderText = "Tag, e.g. PS1", Width = 140 };
    readonly TextBlock _whereUsedResult = new() { TextWrapping = TextWrapping.Wrap };
    SheetDrawing? _drawing;
    TextP? _dragging;
    Point _dragStart;

    public MainWindow(Project project)
    {
        _project = project;
        Title = $"EconSoft - {project.Name}";
        Width = 1400;
        Height = 900;

        _sheets.ItemsSource = project.Sheets
            .Select(s => $"{project.SheetNumber(s)}/{project.Sheets.Count}  {s.Title}  ({s.Type})").ToList();
        _sheets.SelectionChanged += (_, _) => ShowSheet();
        _zoom.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) ShowSheet(); };

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8) };
        toolbar.Children.Add(Button("Export PDF", ExportPdf));
        toolbar.Children.Add(Button("Export DXF", ExportDxf));
        toolbar.Children.Add(Button("Export Excel lists", ExportExcel));
        toolbar.Children.Add(new TextBlock { Text = "Zoom", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) });
        toolbar.Children.Add(_zoom);
        var side = _sideBox = new ComboBox
        {
            ItemsSource = Enum.GetValues<TitleBlockSide>(),
            SelectedItem = project.TitleBlockSide,
        };
        side.SelectionChanged += (_, _) =>
        {
            if (side.SelectedItem is TitleBlockSide s) { _project.TitleBlockSide = s; ShowSheet(); }
        };
        var direction = _directionBox = new ComboBox
        {
            ItemsSource = new[] { "Text: normal", "Text: flipped" },
            SelectedIndex = (int)project.TitleTextDirection,
        };
        direction.SelectionChanged += (_, _) =>
        {
            _project.TitleTextDirection = (TitleTextDirection)Math.Max(0, direction.SelectedIndex);
            ShowSheet();
        };
        ToolTip.SetTip(direction, "Normal: left-to-right at top/bottom, bottom-to-top on the sides. Flipped: the opposite way.");
        toolbar.Children.Add(new TextBlock { Text = "Title block", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) });
        toolbar.Children.Add(side);
        toolbar.Children.Add(direction);
        toolbar.Children.Add(Button("Reset label positions", () =>
        {
            if (_sheets.SelectedIndex >= 0) _project.Sheets[_sheets.SelectedIndex].LabelOffsets.Clear();
            ShowSheet();
            return Task.CompletedTask;
        }));

        // Drag any label (tags, wire numbers, colours, cross-references) to a clearer spot.
        _preview.Cursor = new Cursor(StandardCursorType.Arrow);
        _preview.PointerPressed += (_, e) =>
        {
            if (_drawing is null) return;
            _dragStart = e.GetPosition(_preview);
            _dragging = _drawing.FindLabel(ToSheet(_dragStart));
            if (_dragging is not null) _status.Text = $"Moving label '{_dragging.Value}'. Release to place it.";
        };
        _preview.PointerMoved += (_, e) =>
        {
            if (_dragging is null && _drawing is not null)
                _preview.Cursor = new Cursor(_drawing.FindLabel(ToSheet(e.GetPosition(_preview))) is null
                    ? StandardCursorType.Arrow : StandardCursorType.SizeAll);
        };
        _preview.PointerReleased += (_, e) =>
        {
            if (_dragging?.Key is not { } key || _sheets.SelectedIndex < 0) { _dragging = null; return; }
            var end = e.GetPosition(_preview);
            double scale = _zoom.Value;
            _project.Sheets[_sheets.SelectedIndex].MoveLabel(key, (end.X - _dragStart.X) / scale, -(end.Y - _dragStart.Y) / scale);
            _dragging = null;
            ShowSheet();
        };

        var lists = _lists = new TabControl
        {
            Height = 220,
            ItemsSource = new[]
            {
                new TabItem { Header = "Material list", Content = ListView(ProjectLists.Material(project)
                    .Select(m => $"{m.Item,3}  {m.Tags,-16} {m.Brand,-10} {m.PartNo,-16} {m.Description,-44} {m.Quantity,6:0.##} {m.Unit}")) },
                new TabItem { Header = "Wire list", Content = ListView(ProjectLists.WireList(project)
                    .Select(w => $"{w.Number,-10} {w.From,-14} -> {w.To,-14} {w.Size,-10} sheet {w.UsedOn}")) },
                new TabItem { Header = "Material summary", Content = ListView(ProjectSummaries.MaterialSummary(project)
                    .Select(m => $"{m.Category,-15} {m.PartNo,-22} {m.Description,-46} {m.Quantity,7:0.##} {m.Unit,-4} {m.Note}")) },
                new TabItem { Header = "Cable summary", Content = ListView(ProjectSummaries.CableList(project)
                    .Select(c => $"{c.Tag,-8} {c.Type,-24} {c.Spec,-14} {(c.Shielded ? "shielded" : ""),-9} {c.From,-6} -> {c.To,-6} {c.LengthM,5:0.#} m")) },
                new TabItem { Header = "Where used", Content = WhereUsedPanel() },
            },
        };

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        DockPanel.SetDock(lists, Dock.Bottom);
        root.Children.Add(lists);
        var sheetPanel = new Border { Width = 300, Child = _sheets, BorderThickness = new Thickness(0, 0, 1, 0), BorderBrush = Brushes.LightGray };
        DockPanel.SetDock(sheetPanel, Dock.Left);
        root.Children.Add(sheetPanel);
        root.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Background = Brushes.Gray,
            Content = _preview,
        });
        Content = root;
        _sheets.SelectedIndex = 0;
    }

    static Button Button(string text, Func<Task> action)
    {
        var b = new Button { Content = text };
        b.Click += async (_, _) => await action();
        return b;
    }

    static ListBox ListView(IEnumerable<string> rows) =>
        new() { ItemsSource = rows.ToList(), FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = 12 };

    void FindWhereUsed()
    {
        var tag = _whereUsedInput.Text?.Trim() ?? "";
        var hits = ProjectLists.WhereUsed(_project, tag);
        _whereUsedResult.Text = hits.Count == 0
            ? $"'{tag}' is not used on any sheet."
            : string.Join("\n", hits.Select(h => $"Sheet {h.SheetNumber}: {h.SheetTitle} ({h.Type})"));
    }

    Control WhereUsedPanel()
    {
        var go = new Button { Content = "Find" };
        go.Click += (_, _) => FindWhereUsed();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(_whereUsedInput);
        row.Children.Add(go);
        var panel = new StackPanel { Margin = new Thickness(8), Spacing = 8 };
        panel.Children.Add(row);
        panel.Children.Add(_whereUsedResult);
        return panel;
    }

    void ShowSheet()
    {
        if (_sheets.SelectedIndex < 0) return;
        var sheet = _project.Sheets[_sheets.SelectedIndex];
        var drawing = SheetBuilder.Build(_project, sheet);
        _drawing = drawing;
        float pxPerMm = (float)_zoom.Value;

        var info = new SKImageInfo((int)(drawing.Width * pxPerMm), (int)(drawing.Height * pxPerMm));
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        SkiaRenderer.Render(surface.Canvas, drawing, pxPerMm, colour: true);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();
        _preview.Source = new Bitmap(stream);
        _preview.Width = info.Width;
        _preview.Height = info.Height;
        _status.Text = $"Sheet {_project.SheetNumber(sheet)} of {_project.Sheets.Count}: {sheet.Title}  |  {sheet.Size}  |  {drawing.Items.Count} objects";
    }

    /// <summary>Saves a PNG of the whole window for each sheet, each list tab and the title block options.</summary>
    public async Task CaptureAll(string dir)
    {
        Directory.CreateDirectory(dir);
        async Task Shot(string name)
        {
            await Task.Delay(400);
            var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using var rtb = new RenderTargetBitmap(size);
            rtb.Render(this);
            rtb.Save(Path.Combine(dir, name + ".png"));
        }

        _lists.SelectedIndex = 0;
        for (int i = 0; i < _project.Sheets.Count; i++)
        {
            _sheets.SelectedIndex = i;
            await Shot($"{i + 1:00}-{string.Concat(_project.Sheets[i].Title.Select(c => char.IsLetterOrDigit(c) ? c : '-'))}");
        }
        _sheets.SelectedIndex = 2;
        string[] tabs = ["list-material", "list-wire", "list-material-summary", "list-cable-summary", "list-where-used"];
        for (int t = 0; t < tabs.Length; t++)
        {
            _lists.SelectedIndex = t;
            if (t == 4) { _whereUsedInput.Text = "PS1"; FindWhereUsed(); }
            await Shot(tabs[t]);
        }
        _lists.SelectedIndex = 0;
        _sideBox.SelectedItem = TitleBlockSide.Left;
        await Shot("title-block-left");
        _directionBox.SelectedIndex = 1;
        await Shot("title-block-left-flipped");
        _sideBox.SelectedItem = TitleBlockSide.Bottom;
        _directionBox.SelectedIndex = 0;
    }

    /// <summary>Preview pixels (Y down) to sheet mm (Y up).</summary>
    Pt ToSheet(Point p) => new(p.X / _zoom.Value, (_drawing?.Height ?? 0) - p.Y / _zoom.Value);

    async Task<string?> PickFolder()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose export folder" });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    async Task ExportPdf()
    {
        if (await PickFolder() is not { } dir) return;
        var path = Path.Combine(dir, $"{_project.Name}.pdf");
        PdfExporter.Export(SheetBuilder.BuildAll(_project), path, _project.Name);
        _status.Text = $"Saved {path}";
    }

    async Task ExportDxf()
    {
        if (await PickFolder() is not { } dir) return;
        var sheets = SheetBuilder.BuildAll(_project);
        for (int i = 0; i < sheets.Count; i++)
            DxfExporter.Export(sheets[i], Path.Combine(dir, $"{i + 1:00}-{sheets[i].Title}.dxf"));
        _status.Text = $"Saved {sheets.Count} DXF files to {dir}";
    }

    async Task ExportExcel()
    {
        if (await PickFolder() is not { } dir) return;
        var path = Path.Combine(dir, $"{_project.Name}-lists.xlsx");
        ExcelExporter.Export(_project, path);
        _status.Text = $"Saved {path}";
    }
}
