using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using FolderWorkspace.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace FolderWorkspace.Spike;

/// <summary>A translucent window whose title bar is drawn by the app and carries the app's own buttons.</summary>
internal abstract class GlassWindow : Window
{
    private readonly Border _surface = new() { BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly ContentControl _body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };

    protected GlassWindow(Workspace workspace, Guid id)
    {
        Workspace = workspace;
        Id = id;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        MinWidth = 260;
        MinHeight = 160;

        ExtendClientAreaToDecorationsHint = true;
        WindowDrawnDecorations.SetTitleBarDecorations(this, TitleBarDecorations.None);
        TransparencyLevelHint = Blur
            ? [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent]
            : [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        // Subpixel text needs an opaque background, otherwise letters get coloured edges.
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);

        var bar = new DockPanel { Height = 38, Background = Brushes.Transparent };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        // macOS keeps its own close, minimise and zoom buttons on the left.
        bar.Children.Add(new Border { Width = OperatingSystem.IsMacOS() ? 78 : 12, [DockPanel.DockProperty] = Dock.Left });
        _tools[DockPanel.DockProperty] = Dock.Right;
        bar.Children.Add(_tools);
        bar.Children.Add(_title);
        bar[DockPanel.DockProperty] = Dock.Top;

        _surface.Child = new DockPanel { Children = { bar, _body } };
        Content = _surface;

        // An active level of None means the desktop has no compositor; a see-through colour would then be black.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ActualTransparencyLevelProperty)
                UpdateSurface(false);
            else if (e.Property == WindowDecorationMarginProperty)
                UpdateMargin();
        };
        Opened += (_, _) =>
        {
            UpdateMargin();
            if (OperatingSystem.IsMacOS() && !Blur)
                MacGlass.ClearTitleBar(this);
        };
        UpdateSurface(false);
    }

    /// <summary>Blur what is behind the window instead of showing it sharply.</summary>
    public static bool Blur { get; set; }

    public Guid Id { get; }
    protected Workspace Workspace { get; }

    protected Control? Body
    {
        get => _body.Content as Control;
        set => _body.Content = value;
    }

    protected void SetTitle(string title) => Title = _title.Text = title;

    protected void SetTools(params (string Icon, string Tip, bool On, Action Run)[] tools)
    {
        _tools.Children.Clear();
        foreach (var (icon, tip, on, run) in tools)
        {
            var button = MakeButton(icon, tip, on);
            button.Click += (_, _) => run();
            _tools.Children.Add(button);
        }

        if (OperatingSystem.IsMacOS())
            return;

        var minimise = MakeButton(Icons.Minimise, "Minimise", false);
        minimise.Click += (_, _) => WindowState = WindowState.Minimized;
        var close = MakeButton(Icons.Close, "Close", false);
        close.Click += (_, _) => Close();
        _tools.Children.Add(minimise);
        _tools.Children.Add(close);
    }

    protected void UpdateSurface(bool highlight)
    {
        // The system already tints a blurred background, so it needs less white from us.
        var alpha = ActualTransparencyLevel == WindowTransparencyLevel.None ? 1
            : ActualTransparencyLevel == WindowTransparencyLevel.Transparent ? 0.6
            : 0.3;
        _surface.Background = new SolidColorBrush(Colors.White, alpha);
        _surface.BorderBrush = highlight ? Brushes.Orange : new SolidColorBrush(Colors.White, 0.7);
        _surface.BorderThickness = new Thickness(highlight ? 3 : 1);
    }

    private void UpdateMargin()
    {
        // On Linux the window includes the shadow that Avalonia draws around it.
        if (!OperatingSystem.IsLinux())
            return;
        _surface.Margin = new Thickness(WindowDecorationMargin.Left);
        _surface.CornerRadius = new CornerRadius(WindowDecorationMargin.Left > 0 ? 8 : 0);
    }

    private static Button MakeButton(string icon, string tip, bool on)
    {
        var button = new Button
        {
            Width = 34,
            Height = 30,
            Padding = default,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = on ? Brushes.OrangeRed : Brushes.Transparent,
            Name = tip.Replace(" ", "", StringComparison.Ordinal),
            Content = new Path
            {
                Data = Geometry.Parse(icon),
                Stroke = on ? Brushes.White : Brushes.Black,
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round,
                Width = 24,
                Height = 24
            }
        };
        ToolTip.SetTip(button, tip);
        WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
        return button;
    }
}

internal static class Icons
{
    public const string Bind = "M10,14 A4,4 0 0 0 16,14.4 L19,11.4 A4,4 0 0 0 13.3,5.7 L11.8,7.2 M14,10 A4,4 0 0 0 8,9.6 L5,12.6 A4,4 0 0 0 10.7,18.3 L12.2,16.8";
    public const string Detach = "M13,5 H19 V11 M19,5 L11,13 M11,6 H5 V19 H18 V13";
    public const string Minimise = "M7,12 H17";
    public const string Close = "M7,7 L17,17 M17,7 L7,17";
}

internal sealed class FolderWindow : GlassWindow
{
    private readonly FolderPane _pane;

    public FolderWindow(Workspace workspace, Guid id, string directory) : base(workspace, id)
    {
        _pane = new FolderPane(directory);
        Body = _pane;
        SetTitle(_pane.Title);
        workspace.BindingChanged += UpdateBinding;
        Closed += (_, _) => workspace.BindingChanged -= UpdateBinding;
        UpdateBinding();

        // Tunnel, so while binding a click anywhere in the window picks it instead of a file or a button.
        AddHandler(PointerPressedEvent, OnPreviewPressed, RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                workspace.CancelBind();
        };
    }

    private bool CanBePicked => Workspace.BindSource is { } source && source != Id;

    /// <summary>Lends the pane to a group window. A control can only live in one window at a time.</summary>
    public FolderPane TakePane()
    {
        Body = null;
        return _pane;
    }

    public void ReturnPane() => Body = _pane;

    private void OnPreviewPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!CanBePicked)
            return;

        e.Handled = true;
        Workspace.Pick(Id);
    }

    private void UpdateBinding()
    {
        UpdateSurface(CanBePicked);
        // The new group window may cover folders the user still wants to pick.
        Topmost = CanBePicked;
        Cursor = CanBePicked ? new Cursor(StandardCursorType.Cross) : null;
        SetTools((Icons.Bind, "Bind", Workspace.BindSource == Id, () => Workspace.ToggleBind(Id)));
    }
}

internal sealed class GroupWindow : GlassWindow
{
    private readonly Grid _grid = new() { Margin = new Thickness(6, 0, 6, 6), ColumnSpacing = 6 };

    public GroupWindow(Workspace workspace, Guid id) : base(workspace, id)
    {
        Body = _grid;
        workspace.BindingChanged += UpdateBinding;
        Closed += (_, _) => workspace.BindingChanged -= UpdateBinding;
        UpdateBinding();
    }

    public void SetPanes(IReadOnlyList<FolderPane> panes)
    {
        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();
        for (var i = 0; i < panes.Count; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Grid.SetColumn(panes[i], i);
            _grid.Children.Add(panes[i]);
        }

        SetTitle(string.Join(" + ", panes.Select(p => p.Title)));
    }

    private void UpdateBinding() => SetTools(
        (Icons.Bind, "Bind", Workspace.BindSource == Id, () => Workspace.ToggleBind(Id)),
        (Icons.Detach, "Detach all", false, () => Workspace.DetachAll(Id)));
}

internal sealed class FolderPane : UserControl
{
    public FolderPane(string directory)
    {
        Title = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(directory)) is { Length: > 0 } name ? name : directory;
        var list = new ListBox { Background = new SolidColorBrush(Colors.White, 0.35), CornerRadius = new CornerRadius(5) };
        Content = list;
        Loaded += async (_, _) =>
        {
            if (list.ItemsSource is not null)
                return;
            var result = await FileOperationService.EnumerateDirectoryAsync(directory, CancellationToken.None);
            list.ItemsSource = result.Entries.Select(i => i.Name).ToList();
        };
    }

    public string Title { get; }
}
