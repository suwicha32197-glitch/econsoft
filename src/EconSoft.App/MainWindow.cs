using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using EconSoft.Core.Drawing;
using EconSoft.Core.Model;
using EconSoft.Interop;
using EconSoft.Library;
using EconSoft.Sheets;
using EconSoft.Sheets.Generators;
using SkiaSharp;

namespace EconSoft.App;

/// <summary>
/// CAD-style workspace: ribbon across the top, project tree on the left, drawing canvas with
/// zoom and pan in the middle, properties on the right, lists panel below and a status bar.
/// UI text is English for now; it moves to resource files when Thai is added.
/// </summary>
public sealed class MainWindow : Window
{
    static readonly IBrush Chrome = new SolidColorBrush(Color.Parse("#EEF1F5"));
    static readonly IBrush RibbonBar = new SolidColorBrush(Color.Parse("#1E3A5F"));
    static readonly IBrush PanelHeader = new SolidColorBrush(Color.Parse("#DDE3EA"));
    static readonly IBrush CanvasBack = new SolidColorBrush(Color.Parse("#5B6470"));
    static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#2F6FB3"));
    static readonly FontFamily Mono = new("Consolas, Menlo, DejaVu Sans Mono, monospace");

    Project _project;
    string? _filePath;
    readonly TextBlock _titleText = new() { Foreground = Brushes.White, Margin = new Thickness(12, 6), FontWeight = FontWeight.SemiBold };
    PanelLayoutSheet.Placement? _panel;
    readonly TreeView _tree = new() { Background = Brushes.White };
    readonly Image _canvasImage = new() { Stretch = Stretch.None };
    readonly ScrollViewer _canvas = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Background = CanvasBack,
    };
    readonly StackPanel _props = new() { Spacing = 6, Margin = new Thickness(10) };
    readonly TextBlock _statusSheet = new(), _statusCursor = new(), _statusZoom = new(), _statusMsg = new();
    readonly TabControl _lists = new() { Height = 210 };
    readonly TextBox _whereUsedInput = new() { PlaceholderText = "Tag, e.g. PS1", Width = 140 };
    readonly TextBlock _whereUsedResult = new() { TextWrapping = TextWrapping.Wrap };
    readonly ComboBox _sideBox = new() { ItemsSource = Enum.GetValues<TitleBlockSide>(), MinWidth = 100 };
    readonly ComboBox _directionBox = new() { ItemsSource = new[] { "Normal", "Flipped" }, MinWidth = 100 };
    readonly TabControl _ribbonTabs = new() { Background = Brushes.White, Padding = new Thickness(0) };
    readonly TreeView _library = new() { Background = Brushes.White };
    readonly TabControl _leftTabs = new() { Padding = new Thickness(0) };
    readonly Dictionary<Tool, Button> _toolButtons = [];
    readonly ComboBox _newSheetType = new() { ItemsSource = Enum.GetValues<SheetType>(), SelectedIndex = 0, MinWidth = 150 };

    Sheet? _sheet;
    SheetDrawing? _drawing;
    double _zoom = 2.5;          // screen pixels per mm
    TextP? _dragging;
    Point _dragStart, _panStart;
    Vector _panOffset;
    bool _panning;

    // Editor state (hand-drawn sheets)
    enum Tool { Select, Place, Wire }
    Tool _tool = Tool.Select;
    CatalogEntry? _placing;
    string? _placingExisting;
    string? _wireStart;
    string? _selected;
    bool _movingSymbol;
    ManualLayout? _layout;
    Pt _hover;

    public MainWindow(Project project)
    {
        _project = project;
        Title = $"EconSoft - {project.Name}";
        Width = 1500;
        Height = 950;
        Background = Chrome;
        FontSize = 13;

        _sideBox.SelectedItem = project.TitleBlockSide;
        _directionBox.SelectedIndex = (int)project.TitleTextDirection;
        _sideBox.SelectionChanged += (_, _) => { if (_sideBox.SelectedItem is TitleBlockSide s) { _project.TitleBlockSide = s; Redraw(); } };
        _directionBox.SelectionChanged += (_, _) => { _project.TitleTextDirection = (TitleTextDirection)Math.Max(0, _directionBox.SelectedIndex); Redraw(); };

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("260,4,*,4,290") };
        _leftTabs.ItemsSource = new[]
        {
            new TabItem { Header = "Project", FontSize = 13, Content = _tree },
            new TabItem { Header = "Library", FontSize = 13, Content = _library },
        };
        var left = Panel("BROWSER", _leftTabs);
        var right = Panel("PROPERTIES", new ScrollViewer { Content = _props });
        _canvas.Content = _canvasImage;
        var centre = new DockPanel();
        DockPanel.SetDock(_lists, Dock.Bottom);
        centre.Children.Add(_lists);
        centre.Children.Add(_canvas);
        Grid.SetColumn(left, 0);
        Grid.SetColumn(new GridSplitter(), 1);
        Grid.SetColumn(centre, 2);
        Grid.SetColumn(right, 4);
        var split1 = new GridSplitter { Background = Chrome };
        var split2 = new GridSplitter { Background = Chrome };
        Grid.SetColumn(split1, 1);
        Grid.SetColumn(split2, 3);
        body.Children.Add(left);
        body.Children.Add(split1);
        body.Children.Add(centre);
        body.Children.Add(split2);
        body.Children.Add(right);

        var root = new DockPanel();
        var ribbon = BuildRibbon();
        DockPanel.SetDock(ribbon, Dock.Top);
        root.Children.Add(ribbon);
        var status = BuildStatusBar();
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);
        root.Children.Add(body);
        Content = root;

        BuildLists();
        BuildTree();
        _tree.SelectionChanged += (_, _) => OnTreeSelection();
        BuildLibrary();
        _library.SelectionChanged += (_, _) =>
        {
            if ((_library.SelectedItem as TreeViewItem)?.Tag is CatalogEntry e) StartPlacing(e);
        };
        KeyDown += (_, e) =>
        {
            if (e.Source is TextBox) return;
            if (e.Key == Key.Escape) SetTool(Tool.Select);
            else if (e.Key == Key.Delete) DeleteSelected();
            else if (e.Key == Key.W) SetTool(Tool.Wire);
        };
        HookCanvas();
        Opened += (_, _) => { ShowSheet(_project.Sheets[0]); FitToWindow(); };
    }

    // ---------------------------------------------------------------- ribbon

    Control BuildRibbon()
    {
        var tabs = _ribbonTabs;
        tabs.ItemsSource = new[]
        {
            RibbonTab("Home",
                Group("Project", Cmd("New", Icons.Add, NewProject, "Start an empty project"), Cmd("Open", Icons.Folder, OpenProject, "Open a .econ project"),
                    Cmd("Save", Icons.Save, () => SaveProject(false), "Save the project (.econ)"), Cmd("Save as", Icons.Save, () => SaveProject(true))),
                Group("Export", Cmd("PDF", Icons.Pdf, ExportPdf), Cmd("DXF", Icons.Cad, ExportDxf), Cmd("Excel", Icons.Table, ExportExcel)),
                Group("View", Cmd("Fit", Icons.Fit, FitToWindow), Cmd("Zoom in", Icons.ZoomIn, () => SetZoom(_zoom * 1.25)),
                    Cmd("Zoom out", Icons.ZoomOut, () => SetZoom(_zoom / 1.25)))),
            RibbonTab("Insert",
                Group("Edit", ToolCmd(Tool.Select, "Select", Icons.Pointer, "Select, move (drag) and delete (Del) symbols. Esc returns here."),
                    Cmd("Delete", Icons.Delete, DeleteSelected, "Delete the selected symbol and its wires on this sheet (Del)")),
                Group("Components", Cmd("Device", Icons.Device, () => _leftTabs.SelectedIndex = 1, "Pick a part in the Library, then click on the sheet"),
                    ToolCmd(Tool.Wire, "Wire", Icons.Wire, "Click a pin, then another pin (W)"),
                    Cmd("Cable", Icons.Cable, () => { }, "Cable drawing comes next", false)),
                Group("Sheet", Cmd("New drawing", Icons.Add, AddHandDrawnSheet, "Add an empty hand-drawn wiring sheet")),
                Group("Import", Cmd("DXF part", Icons.Cad, ImportDxfPart, "Make a part from a maker's DXF outline; it appears in the Library"))),
            RibbonTab("Sheet",
                Group("Sheets", Labeled("New sheet type", _newSheetType), Cmd("Add", Icons.Add, AddSheet), Cmd("Delete", Icons.Delete, DeleteSheet),
                    Cmd("Up", Icons.Up, () => MoveSheet(-1)), Cmd("Down", Icons.Down, () => MoveSheet(+1))),
                Group("Title block", Labeled("Position", _sideBox), Labeled("Text direction", _directionBox)),
                Group("Labels", Cmd("Reset", Icons.Reset, ResetLabels, "Put dragged labels back where the generator placed them"))),
            RibbonTab("Lists",
                Group("Show", Cmd("Material", Icons.Table, () => _lists.SelectedIndex = 0), Cmd("Wires", Icons.Wire, () => _lists.SelectedIndex = 1),
                    Cmd("Summary", Icons.Table, () => _lists.SelectedIndex = 2), Cmd("Cables", Icons.Cable, () => _lists.SelectedIndex = 3),
                    Cmd("Where used", Icons.Search, () => _lists.SelectedIndex = 4))),
        };
        var title = _titleText;
        UpdateTitle();
        var stack = new StackPanel();
        stack.Children.Add(new Border { Background = RibbonBar, Child = title });
        stack.Children.Add(new Border { Child = tabs, BorderBrush = PanelHeader, BorderThickness = new Thickness(0, 0, 0, 1) });
        return stack;
    }

    static TabItem RibbonTab(string header, params Control[] groups)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(6, 2), Height = 86 };
        foreach (var g in groups) row.Children.Add(g);
        return new TabItem { Header = header, FontSize = 14, Content = row };
    }

    static Control Group(string caption, params Control[] items)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var i in items) buttons.Children.Add(i);
        var dock = new DockPanel { Margin = new Thickness(4, 0) };
        var cap = new TextBlock { Text = caption, FontSize = 11, Foreground = Brushes.DimGray, HorizontalAlignment = HorizontalAlignment.Center };
        DockPanel.SetDock(cap, Dock.Bottom);
        dock.Children.Add(cap);
        dock.Children.Add(buttons);
        return new Border { Child = dock, BorderBrush = PanelHeader, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(0, 0, 6, 0) };
    }

    static Control Cmd(string text, string icon, Action action, string? tip = null, bool enabled = true)
    {
        var content = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(icon), Width = 24, Height = 24, Stretch = Stretch.None,
            Stroke = enabled ? Accent : Brushes.Gray, StrokeThickness = 1.7, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        content.Children.Add(new TextBlock { Text = text, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center });
        var b = new Button
        {
            Content = content, Background = Brushes.Transparent, MinWidth = 58, Padding = new Thickness(4),
            IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Top,
        };
        if (tip is not null) ToolTip.SetTip(b, tip);
        ToolTip.SetShowOnDisabled(b, true);
        b.Click += (_, _) => action();
        return b;
    }

    Control ToolCmd(Tool tool, string text, string icon, string tip)
    {
        var b = (Button)Cmd(text, icon, () => SetTool(tool), tip);
        _toolButtons[tool] = b;
        return b;
    }

    static Control Labeled(string label, Control c)
    {
        var s = new StackPanel { Spacing = 2, Margin = new Thickness(4, 4), VerticalAlignment = VerticalAlignment.Top };
        s.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.DimGray });
        s.Children.Add(c);
        return s;
    }

    static Control Panel(string header, Control content)
    {
        var dock = new DockPanel { Background = Brushes.White };
        var h = new Border
        {
            Background = PanelHeader, Padding = new Thickness(10, 5),
            Child = new TextBlock { Text = header, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Brushes.DimGray },
        };
        DockPanel.SetDock(h, Dock.Top);
        dock.Children.Add(h);
        dock.Children.Add(content);
        return dock;
    }

    Control BuildStatusBar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(10, 3) };
        foreach (var t in new[] { _statusSheet, _statusCursor, _statusZoom, _statusMsg })
        {
            t.Foreground = Brushes.White;
            t.FontSize = 12;
            row.Children.Add(t);
        }
        return new Border { Background = RibbonBar, Child = row };
    }

    // ---------------------------------------------------------------- tree and properties

    void BuildTree()
    {
        var sheets = Node($"Sheets ({_project.Sheets.Count})", null, true);
        foreach (var s in _project.Sheets)
            sheets.Items.Add(Node($"{_project.SheetNumber(s),2}  {s.Title}", s));

        var devices = Node($"Devices ({_project.Devices.Count})", null, false);
        foreach (var loc in Enum.GetValues<DeviceLocation>())
        {
            var group = Node(loc.ToString(), null, false);
            foreach (var d in _project.Devices.Where(d => d.Location == loc).OrderBy(d => d.Tag, TagComparer.Instance))
                group.Items.Add(Node($"{d.Tag}   {d.Part.PartNo}", d));
            devices.Items.Add(group);
        }
        var strips = Node($"Terminal strips ({_project.TerminalStrips.Count})", null, false);
        foreach (var t in _project.TerminalStrips) strips.Items.Add(Node($"{t.Tag}   {t.Part.PartNo} x {t.Count}", t));
        var cables = Node($"Cables ({_project.Cables.Count})", null, false);
        foreach (var c in _project.Cables) cables.Items.Add(Node($"{c.Tag}   {c.Type}", c));

        var root = Node(_project.Name, null, true);
        root.FontWeight = FontWeight.SemiBold;
        foreach (var n in new[] { sheets, devices, strips, cables }) root.Items.Add(n);
        _tree.ItemsSource = null;
        _tree.Items.Clear();
        _tree.Items.Add(root);
    }

    static TreeViewItem Node(string text, object? tag, bool expanded = false) =>
        new() { Header = text, Tag = tag, IsExpanded = expanded, FontWeight = FontWeight.Normal };

    void OnTreeSelection()
    {
        switch ((_tree.SelectedItem as TreeViewItem)?.Tag)
        {
            case Sheet s: ShowSheet(s); break;
            case Device d: ShowDeviceProps(d.Tag, d.Part, d.Location.ToString(), d.Label); break;
            case TerminalStrip t: ShowDeviceProps(t.Tag, t.Part, $"Backplate, {t.Count} terminals{(t.TwoLevel ? ", two-level" : "")}", null); break;
            case Cable c: ShowCableProps(c); break;
        }
    }

    void ShowSheetProps(Sheet s)
    {
        _props.Children.Clear();
        Heading("Sheet");
        var title = new TextBox { Text = s.Title };
        title.LostFocus += (_, _) => { if (title.Text is { Length: > 0 } t && t != s.Title) { s.Title = t; BuildTree(); Redraw(); } };
        Field("Title", title);
        Field("Number", Value($"{_project.SheetNumber(s)} of {_project.Sheets.Count}"));
        Field("Type", Value(s.Type.ToString()));
        var size = new ComboBox { ItemsSource = Enum.GetValues<SheetSize>(), SelectedItem = s.Size, HorizontalAlignment = HorizontalAlignment.Stretch };
        size.SelectionChanged += (_, _) => { if (size.SelectedItem is SheetSize z && z != s.Size) { s.Size = z; Redraw(); FitToWindow(); } };
        Field("Paper", size);
        var side = new ComboBox
        {
            ItemsSource = new[] { "Project default" }.Concat(Enum.GetNames<TitleBlockSide>()).ToList(),
            SelectedIndex = s.TitleBlockSide is { } v ? (int)v + 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        side.SelectionChanged += (_, _) => { s.TitleBlockSide = side.SelectedIndex <= 0 ? null : (TitleBlockSide)(side.SelectedIndex - 1); Redraw(); };
        Field("Title block", side);
        var dir = new ComboBox
        {
            ItemsSource = new[] { "Project default", "Normal", "Flipped" },
            SelectedIndex = s.TitleTextDirection is { } t ? (int)t + 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        dir.SelectionChanged += (_, _) => { s.TitleTextDirection = dir.SelectedIndex <= 0 ? null : (TitleTextDirection)(dir.SelectedIndex - 1); Redraw(); };
        Field("Title text", dir);
        var rev = new TextBox { Text = s.Revision };
        rev.LostFocus += (_, _) => { s.Revision = rev.Text ?? ""; Redraw(); };
        Field("Revision", rev);
        if (s.DeviceTags.Count > 0) Field("Devices", Value(string.Join(", ", s.DeviceTags)));
        Field("Moved labels", Value(s.LabelOffsets.Count.ToString()));
        Hint("Drag any label on the canvas to move it. Mouse wheel zooms, middle or right button pans.");
    }

    void ShowDeviceProps(string tag, Part part, string location, string? label)
    {
        _props.Children.Clear();
        Heading(tag);
        Field("Maker", Value(part.Brand));
        Field("Part no.", Value(part.PartNo));
        Field("Description", Value(label ?? part.Description));
        Field("Size W x H x D", Value($"{part.Width:0.#} x {part.Height:0.#} x {part.Depth:0.#} mm"));
        Field("Location", Value(location));
        if (part.Pins.Count > 0) Field("Pins", Value(string.Join("  ", part.Pins.Select(p => p.Name))));
        if (_project.Devices.FirstOrDefault(d => d.Tag == tag) is { OnLayout: false, Location: not DeviceLocation.Field } unplaced)
        {
            var place = new Button { Content = "Place on panel layout", HorizontalAlignment = HorizontalAlignment.Stretch };
            place.Click += (_, _) =>
            {
                if (_project.Sheets.FirstOrDefault(x => x.Type == SheetType.PanelLayout) is not { } pl) return;
                ShowSheet(pl);
                _placingExisting = unplaced.Tag;
                _statusMsg.Text = $"Click on the door or backplate to place {unplaced.Tag} ({part.Width:0.#} x {part.Height:0.#} mm)";
            };
            Hint("Not on the panel layout yet.");
            _props.Children.Add(place);
        }
        Heading("Used on");
        foreach (var u in ProjectLists.WhereUsed(_project, tag))
        {
            var sheet = _project.Sheets[u.SheetNumber - 1];
            var b = new Button { Content = $"{u.SheetNumber}  {u.SheetTitle}", HorizontalAlignment = HorizontalAlignment.Stretch };
            b.Click += (_, _) => ShowSheet(sheet);
            _props.Children.Add(b);
        }
    }

    void ShowCableProps(Cable c)
    {
        _props.Children.Clear();
        Heading(c.Tag);
        Field("Type", Value(c.Type));
        Field("Cores x size", Value(string.IsNullOrEmpty(c.CoreSize) ? $"{c.Cores}C" : $"{c.Cores}C x {c.CoreSize}"));
        Field("Shield", Value(c.Shielded ? "Yes" : "No"));
        Field("From / to", Value($"{c.FromDevice}  ->  {c.ToDevice}"));
        Field("Length", Value(c.LengthM > 0 ? $"{c.LengthM:0.#} m" : "not entered"));
        var cores = _project.Wires.Where(w => w.Cable == c.Tag).Select(w => $"{w.Number} ({w.Colour})").ToList();
        if (cores.Count > 0) Field("Conductors", Value(string.Join(", ", cores)));
    }

    void Heading(string text) => _props.Children.Add(new TextBlock
    {
        Text = text, FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = Accent, Margin = new Thickness(0, 6, 0, 2),
    });

    void Field(string label, Control c)
    {
        _props.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.DimGray });
        _props.Children.Add(c);
    }

    void Hint(string text) => _props.Children.Add(new TextBlock
    {
        Text = text, FontSize = 11, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
    });

    static TextBlock Value(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    // ---------------------------------------------------------------- lists

    void BuildLists(TabItem? whereUsed = null)
    {
        _lists.ItemsSource = new[]
        {
            new TabItem { Header = "Material list", FontSize = 13, Content = ListView(ProjectLists.Material(_project)
                .Select(m => $"{m.Item,3}  {m.Tags,-16} {m.Brand,-10} {m.PartNo,-16} {m.Description,-44} {m.Quantity,6:0.##} {m.Unit}")) },
            new TabItem { Header = "Wire list", FontSize = 13, Content = ListView(ProjectLists.WireList(_project)
                .Select(w => $"{w.Number,-10} {w.From,-14} -> {w.To,-14} {w.Size,-10} {w.Colour,-7} sheet {w.UsedOn}")) },
            new TabItem { Header = "Material summary", FontSize = 13, Content = ListView(ProjectSummaries.MaterialSummary(_project)
                .Select(m => $"{m.Category,-15} {m.PartNo,-22} {m.Description,-46} {m.Quantity,7:0.##} {m.Unit,-4} {m.Note}")) },
            new TabItem { Header = "Cable summary", FontSize = 13, Content = ListView(ProjectSummaries.CableList(_project)
                .Select(c => $"{c.Tag,-8} {c.Type,-24} {c.Spec,-14} {(c.Shielded ? "shielded" : ""),-9} {c.From,-6} -> {c.To,-6} {c.LengthM,5:0.#} m")) },
            whereUsed ?? new TabItem { Header = "Where used", FontSize = 13, Content = WhereUsedPanel() },
        };
    }

    static ListBox ListView(IEnumerable<string> rows) => new() { ItemsSource = rows.ToList(), FontFamily = Mono, FontSize = 12 };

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

    void FindWhereUsed()
    {
        var tag = _whereUsedInput.Text?.Trim() ?? "";
        var hits = ProjectLists.WhereUsed(_project, tag);
        _whereUsedResult.Text = hits.Count == 0
            ? $"'{tag}' is not used on any sheet."
            : string.Join("\n", hits.Select(h => $"Sheet {h.SheetNumber}: {h.SheetTitle} ({h.Type})"));
    }

    // ---------------------------------------------------------------- canvas

    void ShowSheet(Sheet s)
    {
        _sheet = s;
        ShowSheetProps(s);
        Redraw();
    }

    void Redraw()
    {
        if (_sheet is null) return;
        _drawing = SheetBuilder.Build(_project, _sheet);
        _layout = _sheet.IsHandDrawn ? ManualSheet.Layout(_project, _sheet) : null;
        if (_layout is not null) AddEditorOverlay(_drawing, _layout);
        _panel = _sheet.Type == SheetType.PanelLayout ? PanelLayoutSheet.Locate(_drawing, _project) : null;
        if (_panel is not null && _selected is not null)
            foreach (var f in PanelLayoutSheet.Footprints(_project, _panel).Where(f => f.Tag == _selected))
                _drawing.Rect(f.X1 - 1, f.Y1 - 1, f.X2 + 1, f.Y2 + 1, Layers.CrossRef, 0.35);
        float px = (float)_zoom;
        var info = new SKImageInfo(Math.Max(1, (int)(_drawing.Width * px)), Math.Max(1, (int)(_drawing.Height * px)));
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        SkiaRenderer.Render(surface.Canvas, _drawing, px, colour: true);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();
        _canvasImage.Source = new Bitmap(stream);
        _canvasImage.Width = info.Width;
        _canvasImage.Height = info.Height;
        _canvasImage.Margin = new Thickness(24);
        _statusSheet.Text = $"Sheet {_project.SheetNumber(_sheet)}/{_project.Sheets.Count}: {_sheet.Title}  ({_sheet.Type}, {_sheet.Size})";
        _statusZoom.Text = $"Zoom {_zoom / 2.5 * 100:0}%";
    }

    void SetZoom(double z)
    {
        _zoom = Math.Clamp(z, 0.5, 12);
        Redraw();
    }

    void FitToWindow()
    {
        if (_drawing is null) return;
        var vp = _canvas.Bounds.Size;
        if (vp.Width < 50 || vp.Height < 50) return;
        SetZoom(Math.Min((vp.Width - 60) / _drawing.Width, (vp.Height - 60) / _drawing.Height));
    }

    Pt ToSheet(Point p) => new(p.X / _zoom, (_drawing?.Height ?? 0) - p.Y / _zoom);

    void HookCanvas()
    {
        _canvas.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            SetZoom(_zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15));
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        _canvas.PointerPressed += (_, e) =>
        {
            var props = e.GetCurrentPoint(_canvas).Properties;
            if (props.IsMiddleButtonPressed || props.IsRightButtonPressed)
            {
                _panning = true;
                _panStart = e.GetPosition(_canvas);
                _panOffset = _canvas.Offset;
                return;
            }
            if (_drawing is null) return;
            _dragStart = e.GetPosition(_canvasImage);
            var at = ToSheet(_dragStart);
            if (_panel is not null && (_tool == Tool.Place || _placingExisting is not null)) { PlaceOnPanel(at); return; }
            if (_layout is not null && _sheet is not null && _tool != Tool.Select)
            {
                if (_tool == Tool.Place) PlaceAt(at);
                else WireClick(at);
                return;
            }
            _dragging = _drawing.FindLabel(at);
            if (_dragging is not null) { _statusMsg.Text = $"Moving label '{_dragging.Value}'"; return; }
            if (_layout is not null)
            {
                _selected = _layout.SymbolAt(at);
                _movingSymbol = _selected is not null;
                if (_selected is not null)
                {
                    var dev = _project.Device(_selected);
                    ShowDeviceProps(dev.Tag, dev.Part, dev.Location.ToString(), dev.Label);
                    _statusMsg.Text = $"Selected {_selected}: drag to move, Del to delete";
                }
                else if (_sheet is not null) ShowSheetProps(_sheet);
                Redraw();
            }
            else if (_panel is not null)
            {
                _selected = PanelLayoutSheet.ItemAt(_project, _panel, at);
                _movingSymbol = _selected is not null;
                if (_selected is not null)
                {
                    ShowTagProps(_selected);
                    _statusMsg.Text = $"Selected {_selected}: drag to move at real size (5 mm steps)";
                }
                else if (_sheet is not null) ShowSheetProps(_sheet);
                Redraw();
            }
        };
        _canvas.PointerMoved += (_, e) =>
        {
            if (_panning)
            {
                var d = e.GetPosition(_canvas) - _panStart;
                _canvas.Offset = new Vector(_panOffset.X - d.X, _panOffset.Y - d.Y);
                return;
            }
            if (_drawing is null) return;
            var p = ToSheet(e.GetPosition(_canvasImage));
            if (p.X >= 0 && p.Y >= 0 && p.X <= _drawing.Width && p.Y <= _drawing.Height)
                _statusCursor.Text = $"X {p.X,6:0.0}  Y {p.Y,6:0.0} mm   grid {SheetFrame.GridRef(_drawing, p)}";
            _hover = p;
            if (_tool != Tool.Select || _layout is not null && _layout.PinAt(p) is not null)
            {
                _canvasImage.Cursor = new Cursor(_tool == Tool.Wire && _layout?.PinAt(p) is not null ? StandardCursorType.Hand : StandardCursorType.Cross);
                return;
            }
            if (_dragging is null && !_movingSymbol)
                _canvasImage.Cursor = new Cursor(_drawing.FindLabel(p) is null ? StandardCursorType.Cross : StandardCursorType.SizeAll);
        };
        _canvas.PointerReleased += (_, e) =>
        {
            if (_panning) { _panning = false; return; }
            if (_movingSymbol && _selected is not null && _sheet is not null)
            {
                _movingSymbol = false;
                var to = e.GetPosition(_canvasImage);
                double dx = Snap((to.X - _dragStart.X) / _zoom), dy = Snap(-(to.Y - _dragStart.Y) / _zoom);
                if (_panel is not null)
                {
                    // Real millimetres on the panel, snapped to 5 mm.
                    double rx = Snap((to.X - _dragStart.X) / _zoom / _panel.K, 5), ry = Snap(-(to.Y - _dragStart.Y) / _zoom / _panel.K, 5);
                    if (rx == 0 && ry == 0) return;
                    if (_project.Devices.FirstOrDefault(d => d.Tag == _selected) is { } dev) { dev.X += rx; dev.Y += ry; }
                    else if (_project.TerminalStrips.FirstOrDefault(t => t.Tag == _selected) is { } tb) { tb.X += rx; tb.Y += ry; }
                    _statusMsg.Text = $"Moved {_selected} by {rx:0}, {ry:0} mm on the panel";
                    AfterEdit();
                    return;
                }
                if (dx != 0 || dy != 0)
                {
                    _sheet.Symbols[_selected] = _sheet.Symbols[_selected].Offset(dx, dy);
                    _statusMsg.Text = $"Moved {_selected} by {dx:0.#}, {dy:0.#} mm; wires follow";
                    Redraw();
                }
                return;
            }
            if (_dragging?.Key is not { } key || _sheet is null) { _dragging = null; return; }
            var end = e.GetPosition(_canvasImage);
            _sheet.MoveLabel(key, (end.X - _dragStart.X) / _zoom, -(end.Y - _dragStart.Y) / _zoom);
            _statusMsg.Text = $"Moved label '{_dragging.Value}'";
            _dragging = null;
            ShowSheet(_sheet);
        };
    }

    // ---------------------------------------------------------------- editor

    static double Snap(double mm, double grid = 2.5) => Math.Round(mm / grid) * grid;

    void BuildLibrary()
    {
        _library.Items.Clear();
        foreach (var brand in PartCatalog.All().GroupBy(e => e.Brand))
        {
            var b = Node(brand.Key, null, true);
            b.FontWeight = FontWeight.SemiBold;
            foreach (var group in brand.GroupBy(e => e.Group))
            {
                var g = Node(group.Key, null, true);
                foreach (var e in group) g.Items.Add(Node($"{e.Part.PartNo}   {e.Part.Description}", e));
                b.Items.Add(g);
            }
            _library.Items.Add(b);
        }
        var imported = _project.Parts.Where(p => p.Outline.Count > 0).ToList();
        var proj = Node($"Imported from DXF ({imported.Count})", null, true);
        proj.FontWeight = FontWeight.SemiBold;
        foreach (var p in imported) proj.Items.Add(Node($"{p.PartNo}   {p.Width:0.#} x {p.Height:0.#} mm", new CatalogEntry("Imported", "DXF", p, "U")));
        _library.Items.Add(proj);
    }

    void SetTool(Tool tool)
    {
        _tool = tool;
        _placingExisting = null;
        _wireStart = null;
        if (tool != Tool.Place) _placing = null;
        foreach (var (t, b) in _toolButtons) b.Background = t == tool ? PanelHeader : Brushes.Transparent;
        _statusMsg.Text = tool switch
        {
            Tool.Wire => "Wire: click the first pin",
            Tool.Place => $"Place {_placing?.Part.PartNo}: click on the sheet; on the panel layout it goes on the door or backplate at real size (Esc to stop)",
            _ => "Select",
        };
        if (_sheet is not null && !_sheet.IsHandDrawn && tool != Tool.Select && !(_sheet.Type == SheetType.PanelLayout && tool == Tool.Place))
            _statusMsg.Text += "   (this sheet is generated; use Insert > New drawing or a Free drawing sheet)";
        Redraw();
    }

    void StartPlacing(CatalogEntry entry)
    {
        _placing = entry;
        SetTool(Tool.Place);
    }

    void PlaceAt(Pt at)
    {
        if (_placing is null || _sheet is null) return;
        var part = _project.Parts.FirstOrDefault(p => p.PartNo == _placing.Part.PartNo) ?? _placing.Part;
        var dev = _project.PlaceDevice(_sheet, part, _placing.TagPrefix, new Pt(Snap(at.X), Snap(at.Y)));
        _selected = dev.Tag;
        _statusMsg.Text = $"Placed {dev.Tag} ({part.PartNo}). Click again to place another, Esc to stop.";
        AfterEdit();
    }

    void WireClick(Pt at)
    {
        if (_layout is null || _sheet is null) return;
        var pin = _layout.PinAt(at);
        if (pin is null) { _statusMsg.Text = "Wire: click on a pin (the small circle at the end of a pin line)"; return; }
        if (_wireStart is null)
        {
            _wireStart = pin;
            _statusMsg.Text = $"Wire from {pin}: click the second pin";
            Redraw();
            return;
        }
        if (pin == _wireStart) return;
        static Endpoint Ep(string k) => new(k[..k.IndexOf(':')], k[(k.IndexOf(':') + 1)..]);
        var w = _project.DrawWire(_sheet, Ep(_wireStart), Ep(pin));
        _statusMsg.Text = $"Wire {w.Number}: {w.From} -> {w.To} added to the wire list. Click the next pin.";
        _wireStart = null;
        AfterEdit();
    }

    void DeleteSelected()
    {
        if (_panel is not null && _selected is not null && _project.Devices.Any(d => d.Tag == _selected))
        {
            string t = _selected;
            _project.RemoveDevice(t);
            _selected = null;
            _statusMsg.Text = $"Deleted {t} from the project (all sheets and lists)";
            AfterEdit();
            return;
        }
        if (_selected is null || _sheet is null || !_sheet.Symbols.ContainsKey(_selected)) return;
        string tag = _selected;
        _project.RemoveSymbol(_sheet, tag);
        _selected = null;
        _statusMsg.Text = $"Deleted {tag} and its wires on this sheet";
        ShowSheetProps(_sheet);
        AfterEdit();
    }

    void ShowTagProps(string tag)
    {
        if (_project.Devices.FirstOrDefault(d => d.Tag == tag) is { } dev)
            ShowDeviceProps(dev.Tag, dev.Part, $"{dev.Location}, X {dev.X:0} Y {dev.Y:0} mm", dev.Label);
        else if (_project.TerminalStrips.FirstOrDefault(t => t.Tag == tag) is { } t)
            ShowDeviceProps(t.Tag, t.Part, $"Backplate, {t.Count} terminals, X {t.X:0} Y {t.Y:0} mm", null);
    }

    void PlaceOnPanel(Pt at)
    {
        if (_panel is null) return;
        if (_placingExisting is { } existing && _project.Devices.FirstOrDefault(d => d.Tag == existing) is { } ex)
        {
            var (l, ex1, ey1) = PanelLayoutSheet.ToPanel(_project, _panel, at);
            double eh = ex.Part.Round ? ex.Part.Width : ex.Part.Height;
            ex.Location = l;
            ex.X = Snap(ex1 - ex.Part.Width / 2, 5);
            ex.Y = Snap(ey1 - eh / 2, 5);
            ex.OnLayout = true;
            _placingExisting = null;
            _selected = ex.Tag;
            SetTool(Tool.Select);
            ShowTagProps(ex.Tag);
            _statusMsg.Text = $"Placed {ex.Tag} on the {l.ToString().ToLower()} at X {ex.X:0} Y {ex.Y:0} mm";
            AfterEdit();
            return;
        }
        if (_placing is null) return;
        var part = _project.Parts.FirstOrDefault(p => p.PartNo == _placing.Part.PartNo) ?? _project.AddPart(_placing.Part);
        var (loc, x, y) = PanelLayoutSheet.ToPanel(_project, _panel, at);
        double h = part.Round ? part.Width : part.Height;
        var dev = _project.AddDevice(_project.NextTag(_placing.TagPrefix), part.PartNo, loc);
        dev.X = Snap(x - part.Width / 2, 5);
        dev.Y = Snap(y - h / 2, 5);
        _selected = dev.Tag;
        ShowTagProps(dev.Tag);
        _statusMsg.Text = $"Placed {dev.Tag} ({part.PartNo}, {part.Width:0.#} x {h:0.#} mm) on the {loc.ToString().ToLower()} at X {dev.X:0} Y {dev.Y:0} mm";
        AfterEdit();
    }

    void UpdateTitle()
    {
        _titleText.Text = $"EconSoft   |   {_project.Name}   |   {_project.TitleBlock.Customer}" + (_filePath is null ? "" : $"   |   {Path.GetFileName(_filePath)}");
        Title = $"EconSoft - {_project.Name}";
    }

    void LoadProject(Project p, string? path)
    {
        _project = p;
        _filePath = path;
        _selected = null;
        _sheet = null;
        SetTool(Tool.Select);
        UpdateTitle();
        BuildTree();
        BuildLibrary();
        RefreshLists();
        ShowSheet(_project.Sheets.Count > 0 ? _project.Sheets[0] : _project.AddSheet(SheetType.FreeDrawing, "Sheet 1"));
        FitToWindow();
    }

    void NewProject()
    {
        var p = new Project { Name = "New project" };
        p.AddSheet(SheetType.PanelLayout, "Panel Layout");
        p.AddSheet(SheetType.WiringDiagram, "Wiring").Manual = true;
        p.AddSheet(SheetType.ComponentList, "Component List");
        p.AddSheet(SheetType.WireList, "Wire List");
        LoadProject(p, null);
        _statusMsg.Text = "New project: add parts from the Library to the panel layout or the wiring sheet";
    }

    static readonly FilePickerFileType EconType = new("EconSoft project") { Patterns = ["*.econ"] };

    async void OpenProject()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open project", FileTypeFilter = [EconType] });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        try { LoadProject(ProjectFile.Open(path), path); _statusMsg.Text = $"Opened {path}"; }
        catch (Exception ex) { _statusMsg.Text = $"Could not open: {ex.Message}"; }
    }

    async void SaveProject(bool saveAs)
    {
        if (_filePath is null || saveAs)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save project", SuggestedFileName = _project.Name + ProjectFile.Extension, DefaultExtension = "econ", FileTypeChoices = [EconType],
            });
            if (file?.TryGetLocalPath() is not { } path) return;
            _filePath = path;
        }
        ProjectFile.Save(_project, _filePath);
        UpdateTitle();
        _statusMsg.Text = $"Saved {_filePath}";
    }

    async void ImportDxfPart()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import part outline from DXF", AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("DXF drawing") { Patterns = ["*.dxf"] }],
        });
        foreach (var f in files)
            if (f.TryGetLocalPath() is { } path) ImportDxfPart(path);
    }

    public Part? ImportDxfPart(string path)
    {
        try
        {
            var part = DxfPartImporter.Import(path);
            if (_project.Parts.Any(p => p.PartNo == part.PartNo)) { _statusMsg.Text = $"Part {part.PartNo} is already in the project"; return null; }
            _project.AddPart(part);
            BuildLibrary();
            _leftTabs.SelectedIndex = 1;
            _statusMsg.Text = $"Imported {part.PartNo}: {part.Width:0.#} x {part.Height:0.#} mm, {part.Outline.Count} segments. Pick it in the Library to place it.";
            return part;
        }
        catch (Exception ex) { _statusMsg.Text = $"Could not import {Path.GetFileName(path)}: {ex.Message}"; return null; }
    }

    void AfterEdit()
    {
        BuildTree();
        RefreshLists();
        Redraw();
    }

    void RefreshLists()
    {
        int i = _lists.SelectedIndex;
        var keep = _lists.Items.Cast<TabItem>().Last();
        BuildLists(keep);
        _lists.SelectedIndex = i;
    }

    /// <summary>Selection box, wire start marker and pin markers drawn on top of the sheet while editing.</summary>
    void AddEditorOverlay(SheetDrawing d, ManualLayout layout)
    {
        if (_selected is not null && layout.Boxes.TryGetValue(_selected, out var b))
            d.Rect(b.X1 - 1.5, b.Y1 - 1.5, b.X2 + 1.5, b.Y2 + 5.5, Layers.CrossRef, 0.35);
        if (_tool == Tool.Wire)
            foreach (var (_, (at, _)) in layout.Pins) d.Circle(at.X, at.Y, 1.3, Layers.CrossRef, 0.25);
        if (_wireStart is not null && layout.Pins.TryGetValue(_wireStart, out var s))
        {
            d.Circle(s.At.X, s.At.Y, 2.2, Layers.CrossRef, 0.5);
            d.Line(s.At, _hover, Layers.CrossRef, 0.25);
        }
    }

    void AddHandDrawnSheet()
    {
        var s = _project.AddSheet(SheetType.WiringDiagram, "Wiring (hand drawn)");
        s.Manual = true;
        BuildTree();
        ShowSheet(s);
        FitToWindow();
        _leftTabs.SelectedIndex = 1;
        _ribbonTabs.SelectedIndex = 1;
        _statusMsg.Text = $"Added sheet {_project.SheetNumber(s)}. Pick a part in the Library and click on the sheet.";
    }

    // ---------------------------------------------------------------- commands

    void AddSheet()
    {
        if (_newSheetType.SelectedItem is not SheetType type) return;
        var s = _project.AddSheet(type, $"New {type}");
        s.Manual = type is SheetType.FreeDrawing or SheetType.WiringDiagram or SheetType.HighLevelWiring or SheetType.CablingDiagram;
        BuildTree();
        ShowSheet(s);
        _statusMsg.Text = $"Added sheet {_project.SheetNumber(s)}";
    }

    void DeleteSheet()
    {
        if (_sheet is null || _project.Sheets.Count <= 1) return;
        int i = _project.Sheets.IndexOf(_sheet);
        _project.Sheets.Remove(_sheet);
        BuildTree();
        ShowSheet(_project.Sheets[Math.Min(i, _project.Sheets.Count - 1)]);
        _statusMsg.Text = "Sheet deleted; numbers updated";
    }

    void MoveSheet(int by)
    {
        if (_sheet is null) return;
        int i = _project.Sheets.IndexOf(_sheet), j = i + by;
        if (j < 0 || j >= _project.Sheets.Count) return;
        _project.Sheets.RemoveAt(i);
        _project.Sheets.Insert(j, _sheet);
        BuildTree();
        ShowSheet(_sheet);
    }

    void ResetLabels()
    {
        if (_sheet is null) return;
        _sheet.LabelOffsets.Clear();
        ShowSheet(_sheet);
    }

    async Task<string?> PickFolder()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose export folder" });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    async void ExportPdf()
    {
        if (await PickFolder() is not { } dir) return;
        var path = Path.Combine(dir, $"{_project.Name}.pdf");
        PdfExporter.Export(SheetBuilder.BuildAll(_project), path, _project.Name);
        _statusMsg.Text = $"Saved {path}";
    }

    async void ExportDxf()
    {
        if (await PickFolder() is not { } dir) return;
        var sheets = SheetBuilder.BuildAll(_project);
        for (int i = 0; i < sheets.Count; i++)
            DxfExporter.Export(sheets[i], Path.Combine(dir, $"{i + 1:00}-{sheets[i].Title}.dxf"));
        _statusMsg.Text = $"Saved {sheets.Count} DXF files to {dir}";
    }

    async void ExportExcel()
    {
        if (await PickFolder() is not { } dir) return;
        var path = Path.Combine(dir, $"{_project.Name}-lists.xlsx");
        ExcelExporter.Export(_project, path);
        _statusMsg.Text = $"Saved {path}";
    }

    // ---------------------------------------------------------------- screenshots

    /// <summary>Saves a PNG of the whole window for each sheet, the list tabs and the title block options.</summary>
    public async Task CaptureAll(string dir)
    {
        Directory.CreateDirectory(dir);
        async Task Shot(string name)
        {
            await Task.Delay(500);
            var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using var rtb = new RenderTargetBitmap(size);
            rtb.Render(this);
            rtb.Save(Path.Combine(dir, name + ".png"));
        }

        await Task.Delay(300);
        _lists.SelectedIndex = 0;
        for (int i = 0; i < _project.Sheets.Count; i++)
        {
            ShowSheet(_project.Sheets[i]);
            FitToWindow();
            await Shot($"{i + 1:00}-{string.Concat(_project.Sheets[i].Title.Select(c => char.IsLetterOrDigit(c) ? c : '-'))}");
        }
        ShowSheet(_project.Sheets[2]);
        FitToWindow();
        string[] tabs = ["list-material", "list-wire", "list-material-summary", "list-cable-summary", "list-where-used"];
        for (int t = 0; t < tabs.Length; t++)
        {
            _lists.SelectedIndex = t;
            if (t == 4) { _whereUsedInput.Text = "PS1"; FindWhereUsed(); }
            await Shot(tabs[t]);
        }
        _lists.SelectedIndex = 0;
        ShowDeviceProps("PS1", _project.Device("PS1").Part, "Backplate", null);
        await Shot("properties-device-PS1");
        ShowCableProps(_project.Cables.Single(c => c.Tag == "W1"));
        await Shot("properties-cable-W1");
        ShowSheet(_project.Sheets[0]);
        _sideBox.SelectedItem = TitleBlockSide.Left;
        FitToWindow();
        await Shot("title-block-left");
        _directionBox.SelectedIndex = 1;
        await Shot("title-block-left-flipped");
        _sideBox.SelectedItem = TitleBlockSide.Bottom;
        _directionBox.SelectedIndex = 0;
        SetZoom(6);
        _canvas.Offset = new Vector(900, 650);
        await Shot("zoomed-in");
        await CaptureEditor(dir, Shot);
    }

    /// <summary>Builds a small hand-drawn sheet through the same commands the mouse uses, capturing each step.</summary>
    public async Task CaptureEditor(string dir, Func<string, Task>? shot = null)
    {
        Directory.CreateDirectory(dir);
        shot ??= async name =>
        {
            await Task.Delay(500);
            using var rtb = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            rtb.Render(this);
            rtb.Save(Path.Combine(dir, name + ".png"));
        };
        await Task.Delay(300);
        AddHandDrawnSheet();
        await shot("editor-1-new-sheet-library");
        CatalogEntry Entry(string partNo) => PartCatalog.All().First(e => e.Part.PartNo == partNo);
        string Place(string partNo, double x, double y) { StartPlacing(Entry(partNo)); PlaceAt(new Pt(x, y)); return _selected!; }
        string cp = Place("CP-2P", 50, 250), ps = Place("S8VK-G12024", 130, 250), cr = Place("RELAY-24VDC-1C", 230, 250);
        string pb = Place("PB-22-1NO", 130, 170), pl = Place("PL-22-24V", 230, 170);
        await shot("editor-2-placed-devices");
        SetTool(Tool.Wire);
        void Wire(string a, string b) { WireClick(_layout!.Pins[a].At); WireClick(_layout!.Pins[b].At); }
        Wire($"{cp}:2", $"{ps}:L");
        Wire($"{cp}:4", $"{ps}:N");
        Wire($"{ps}:+V", $"{cr}:A1");
        Wire($"{ps}:-V", $"{cr}:A2");
        Wire($"{pb}:14", $"{pl}:X1");
        WireClick(_layout!.Pins[$"{cr}:14"].At);
        _hover = new Pt(262, 200);
        Redraw();
        await shot("editor-3-drawing-wire");
        WireClick(_layout!.Pins[$"{pb}:13"].At);
        SetTool(Tool.Select);
        _selected = cr;
        _sheet!.Symbols[cr] = _sheet.Symbols[cr].Offset(20, 10);
        var dev = _project.Device(cr);
        ShowDeviceProps(dev.Tag, dev.Part, dev.Location.ToString(), dev.Label);
        _statusMsg.Text = $"Moved {cr} by 20, 10 mm; wires follow";
        _lists.SelectedIndex = 1;
        AfterEdit();
        await shot("editor-4-moved-wires-follow-wire-list");
        SetZoom(3.3);
        _canvas.Offset = new Vector(150, 60);
        await shot("editor-5-zoomed");

        // DXF import: a demo 7-inch operator panel outline (not a real catalog drawing), placed on the door at real size.
        var dxf = Path.Combine(dir, "DEMO-HMI-7IN.dxf");
        var doc = new ACadSharp.CadDocument();
        void L(double x1, double y1, double x2, double y2) =>
            doc.Entities.Add(new ACadSharp.Entities.Line { StartPoint = new(x1 + 1000, y1 + 500, 0), EndPoint = new(x2 + 1000, y2 + 500, 0) });
        void R(double x1, double y1, double x2, double y2) { L(x1, y1, x2, y1); L(x2, y1, x2, y2); L(x2, y2, x1, y2); L(x1, y2, x1, y1); }
        R(0, 0, 200, 146); R(14, 14, 168, 120); R(176, 20, 192, 36); R(176, 44, 192, 60);
        doc.Entities.Add(new ACadSharp.Entities.Circle { Center = new(1184, 620, 0), Radius = 5 });
        ACadSharp.IO.DxfWriter.Write(dxf, doc, false, null, null);
        var hmi = ImportDxfPart(dxf)!;
        await shot("editor-6-dxf-imported-to-library");
        ShowSheet(_project.Sheets.First(x => x.Type == SheetType.PanelLayout));
        FitToWindow();
        StartPlacing(new CatalogEntry("Imported", "DXF", hmi, "HMI"));
        var g = _panel!;
        PlaceOnPanel(new Pt(g.DoorX + 290 * g.K, g.BaseY + 290 * g.K));
        SetTool(Tool.Select);
        ShowTagProps(_selected!);
        _statusMsg.Text = $"Placed {_selected} ({hmi.PartNo}, {hmi.Width:0} x {hmi.Height:0} mm) on the door at real size";
        _lists.SelectedIndex = 0;
        Redraw();
        await shot("editor-7-dxf-part-on-panel-door");
        if (_project.Devices.FirstOrDefault(x => x.Tag == "CP1") is { } cp1)
        {
            _selected = "CP1";
            cp1.X -= 20;
            ShowTagProps("CP1");
            _statusMsg.Text = "Moved CP1 by -20, 0 mm on the panel";
            AfterEdit();
            SetZoom(4.5);
            _canvas.Offset = new Vector(900, 100);
            await shot("editor-8-move-device-on-panel");
        }
        var econ = Path.Combine(dir, "2024-Parameter-edited.econ");
        ProjectFile.Save(_project, econ);
        LoadProject(ProjectFile.Open(econ), econ);
        _statusMsg.Text = $"Saved and reopened {Path.GetFileName(econ)}";
        await shot("editor-9-saved-and-reopened");
    }
}

/// <summary>Simple original line icons (24 x 24 path data) for the ribbon.</summary>
static class Icons
{
    public const string Folder = "M2,6 L9,6 L11,8 L22,8 L22,20 L2,20 Z";
    public const string Pdf = "M5,2 L15,2 L20,7 L20,22 L5,22 Z M15,2 L15,7 L20,7 M8,12 L17,12 M8,15 L17,15 M8,18 L14,18";
    public const string Cad = "M3,21 L21,3 M3,3 L3,21 L21,21 M7,17 L7,13 M11,17 L11,9 M15,17 L15,6";
    public const string Table = "M3,4 L21,4 L21,20 L3,20 Z M3,9 L21,9 M3,14 L21,14 M9,4 L9,20 M15,4 L15,20";
    public const string Fit = "M3,9 L3,3 L9,3 M15,3 L21,3 L21,9 M21,15 L21,21 L15,21 M9,21 L3,21 L3,15 M8,8 L16,8 L16,16 L8,16 Z";
    public const string ZoomIn = "M10,3 A7,7 0 1 1 9.99,3 Z M15,15 L21,21 M7,10 L13,10 M10,7 L10,13";
    public const string ZoomOut = "M10,3 A7,7 0 1 1 9.99,3 Z M15,15 L21,21 M7,10 L13,10";
    public const string Device = "M5,4 L19,4 L19,20 L5,20 Z M2,8 L5,8 M2,16 L5,16 M19,8 L22,8 M19,16 L22,16 M9,9 L15,9 M9,13 L15,13";
    public const string Terminal = "M3,6 L7,6 L7,18 L3,18 Z M10,6 L14,6 L14,18 L10,18 Z M17,6 L21,6 L21,18 L17,18 Z M5,9 L5,10 M12,9 L12,10 M19,9 L19,10";
    public const string Wire = "M2,18 L8,18 L8,6 L16,6 L16,18 L22,18";
    public const string Cable = "M2,8 L22,8 M2,12 L22,12 M2,16 L22,16 M9,12 A3,6 0 1 1 9,11.9 Z";
    public const string Add = "M5,3 L15,3 L20,8 L20,21 L5,21 Z M12,9 L12,17 M8,13 L16,13";
    public const string Delete = "M5,3 L15,3 L20,8 L20,21 L5,21 Z M9,10 L16,17 M16,10 L9,17";
    public const string Up = "M12,4 L12,20 M6,10 L12,4 L18,10";
    public const string Down = "M12,4 L12,20 M6,14 L12,20 L18,14";
    public const string Reset = "M4,12 A8,8 0 1 0 7,6 M4,3 L4,9 L10,9";
    public const string Pointer = "M5,3 L5,19 L9,15 L12,21 L15,20 L12,14 L18,14 Z";
    public const string Save = "M4,3 L17,3 L21,7 L21,21 L4,21 Z M8,3 L8,8 L15,8 L15,3 M8,21 L8,14 L17,14 L17,21";
    public const string Search = "M10,3 A7,7 0 1 1 9.99,3 Z M15,15 L21,21";
}
