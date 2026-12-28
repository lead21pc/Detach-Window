using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// A translucent window. The app draws the title bar itself, so it can hold the tools of the workspace and the window
/// body is left to the files.
/// </summary>
public abstract class GlassWindow : Window
{
    public static readonly WindowIcon AppIcon = new(AssetLoader.Open(new Uri("avares://FoldCall/Assets/FoldCall.ico")));

    private readonly Border _surface = new() { ClipToBounds = true };
    private readonly TextBlock _title = new()
    {
        FontWeight = FontWeight.SemiBold,
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(0, 0, 12, 0)
    };
    private readonly TextBlock _status = new() { Name = "StatusText", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(10, 3, 10, 6) };
    private readonly ContentControl _body = new()
    {
        Margin = new Thickness(8, 0),
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private readonly Button _bindButton;
    private readonly Button _recordButton;
    private readonly OverflowPanel _buttons = new();
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(6, 0) };
    private readonly Flyout _settingsFlyout;
    private readonly Flyout _keysFlyout = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
    private readonly DropHint _hint = new();
    private DropPlace? _place;
    private bool _recordingBounds;
    private bool _closeQuietly;
    private string _shownTitle = "";

    protected GlassWindow(Guid id, WorkspaceCoordinator coordinator, WindowHost host)
    {
        Id = id;
        Coordinator = coordinator;
        Host = host;
        Icon = AppIcon;
        MinWidth = 320;
        MinHeight = 200;
        WindowStartupLocation = WindowStartupLocation.Manual;

        ExtendClientAreaToDecorationsHint = true;
        WindowDrawnDecorations.SetTitleBarDecorations(this, TitleBarDecorations.None);
        Background = Brushes.Transparent;
        // Subpixel text needs an opaque background, otherwise letters get coloured edges.
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);

        _bindButton = Icons.Button("BindButton", Tr("Bind: press, then click another folder window where this one shall go (Esc to stop)") + (OperatingSystem.IsWindows() ? Tr("\nOr hold Ctrl and drag this window onto another") : ""), Icons.Bind);
        _bindButton.Click += (_, _) => Host.ToggleBind(Id);
        _recordButton = Icons.Button("RecordButton", Tr("Record: arrange folders, press again, and it becomes a preset"), Icons.Record);
        _recordButton.Click += (_, _) => Host.ToggleRecording(this);
        _settingsFlyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        _settingsFlyout.FlyoutPresenterClasses.Add("panel");
        _settingsFlyout.Opening += (_, _) => _settingsFlyout.Content = new SettingsPanel(this, Coordinator, Host);

        _status.Classes.Add("subtle");
        var band = Dock(new Border { Name = "TitleBand", Child = BuildTitleBar() }, Avalonia.Controls.Dock.Top);
        band.Classes.Add("title");
        _surface.Child = new Panel { Children = { new DockPanel { Children = { band, Dock(_status, Avalonia.Controls.Dock.Bottom), _body } }, _hint } };
        Content = _surface;

        AddHandler(PointerPressedEvent, OnPreviewPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, (_, e) => ShowPlace(Host.CanBePicked(this) ? PlaceAt(e.GetPosition(this), BodyArea) : null), RoutingStrategies.Tunnel);
        PointerExited += (_, _) => ShowPlace(null);
        Opened += (_, _) =>
        {
            ApplyLook();
            UpdateMargin();
        };
        Host.BindingChanged += UpdateBinding;
        Host.ButtonsChanged += UpdateButtons;
        Looks.Changed += ApplyLook;
        PositionChanged += (_, _) => QueueRecordBounds();
        if (OperatingSystem.IsWindows())
        {
            ResizeGuard.Attach(this);
            WindowDrag.Attach(this, Host);
            Win32Properties.AddWndProcHookCallback(this, (IntPtr _, uint message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                OperatingSystem.IsWindows() ? ShellMenu.OnMessage(message, wParam, lParam, ref handled) : IntPtr.Zero);
        }

        Resized += (_, _) => QueueRecordBounds();
    }

    /// <summary>The folder window or group that this window shows.</summary>
    public Guid Id { get; }

    protected WorkspaceCoordinator Coordinator { get; }
    protected WindowHost Host { get; }

    public IntPtr Handle => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    protected Control? Body
    {
        get => _body.Content as Control;
        set => _body.Content = value;
    }

    public void SetStatus(string message)
    {
        _status.Text = message;
        // A long line is cut at the edge; all of it shows under the mouse.
        ToolTip.SetTip(_status, message.Length > 0 ? message : null);
    }

    public void ShowSettings() => _settingsFlyout.ShowAt(_tools.Children.First(t => t.Name == "SettingsButton"));

    public void HideSettings()
    {
        _settingsFlyout.Hide();
        _keysFlyout.Hide();
    }

    /// <summary>The table of all keys, in place of the settings.</summary>
    public void ShowKeys()
    {
        _settingsFlyout.Hide();
        _keysFlyout.FlyoutPresenterClasses.Add("panel");
        _keysFlyout.Content = new StackPanel
        {
            Width = 380,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Tr("Keys"), Classes = { "heading" } },
                new TextBlock { Text = Tr("A click on a key takes the next keys you press instead, a right click takes it away."), Classes = { "subtle" }, TextWrapping = TextWrapping.Wrap },
                new KeyTableView(Host)
            }
        };
        _keysFlyout.ShowAt(_tools.Children.First(t => t.Name == "SettingsButton"));
    }

    public Flyout KeysPanel => _keysFlyout;

    protected void SetTitle(string shown, string windowTitle, string tip)
    {
        _shownTitle = shown;
        _title.Text = Looks.Current.CapitalTitle ? shown.ToUpper(CultureInfo.CurrentCulture) : shown;
        ToolTip.SetTip(_title, tip);
        Title = windowTitle;
    }

    /// <summary>Buttons that only this kind of window has, placed before the bind button.</summary>
    protected virtual IEnumerable<Button> ExtraTools => [];

    protected abstract void OnClosedByUser();

    protected abstract void RecordBounds(WindowBounds bounds, bool maximized);

    public void CloseQuietly()
    {
        _closeQuietly = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        Host.BindingChanged -= UpdateBinding;
        Host.ButtonsChanged -= UpdateButtons;
        Looks.Changed -= ApplyLook;
        base.OnClosed(e);
        if (!_closeQuietly)
            OnClosedByUser();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (Host is null) // Still inside the base constructor
            return;
        if (change.Property == ActualTransparencyLevelProperty || change.Property == ActualThemeVariantProperty)
            UpdateSurface();
        else if (change.Property == WindowDecorationMarginProperty)
            UpdateMargin();
        else if (change.Property == WindowStateProperty)
            QueueRecordBounds();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Host.IsBinding)
        {
            Host.CancelBind();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    /// <summary>Applies the style, and in a see-through one the user's choice of blur, clear or solid background.</summary>
    public void ApplyLook()
    {
        var style = Looks.Current;
        foreach (var name in LookStyle.Names)
            Classes.Set(name.ToLowerInvariant(), name == style.Name);
        FontSize = style.FontSize;
        _title.FontSize = style.FontSize;
        _title.FontWeight = style.CapitalTitle ? FontWeight.ExtraBold : FontWeight.SemiBold;
        _title.LetterSpacing = style.CapitalTitle ? style.FontSize * 0.06 : 0;
        _title.Text = style.CapitalTitle ? _shownTitle.ToUpper(CultureInfo.CurrentCulture) : _shownTitle;
        if (OperatingSystem.IsWindows())
            WindowCorners.Set(Handle, style.WindowCorner);

        var blur = Coordinator.Glass == GlassKind.Blur && style.SeeThrough;
        if (OperatingSystem.IsMacOS() && blur)
            MacShell.ShowEffectViews(this, show: true);

        TransparencyLevelHint = (style.SeeThrough ? Coordinator.Glass : GlassKind.Solid) switch
        {
            GlassKind.Solid => [WindowTransparencyLevel.None],
            GlassKind.Clear => [WindowTransparencyLevel.Transparent],
            _ => [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent]
        };

        if (OperatingSystem.IsMacOS() && !blur)
            MacShell.ShowEffectViews(this, show: false);
        UpdateSurface();
        UpdateMargin();
    }

    private void UpdateSurface()
    {
        // A see-through colour would be black where the desktop cannot draw what is behind the window.
        var solid = Coordinator.Glass == GlassKind.Solid || !Looks.Current.SeeThrough || ActualTransparencyLevel == WindowTransparencyLevel.None;
        // Text behind the window shows sharply where the desktop cannot blur, so let less of it through.
        var noBlur = Coordinator.Glass == GlassKind.Blur && ActualTransparencyLevel == WindowTransparencyLevel.Transparent;
        var opacity = noBlur ? Math.Max(Coordinator.GlassOpacity, 0.88) : Coordinator.GlassOpacity;
        var color = this.TryFindResource("GlassColor", ActualThemeVariant, out var found) && found is Color c ? c : Colors.White;
        _surface.Background = new SolidColorBrush(color, solid ? 1 : opacity);

        var highlight = Host.CanBePicked(this);
        _surface.BorderThickness = new Thickness(highlight ? 3 : Looks.Current.EdgeWidth);
        if (this.TryFindResource(highlight ? "BindBrush" : "GlassEdgeBrush", ActualThemeVariant, out var edge))
            _surface.BorderBrush = edge as IBrush;
    }

    private void UpdateMargin()
    {
        // On Linux the window includes the shadow that Avalonia draws around it.
        if (!OperatingSystem.IsLinux())
            return;
        _surface.Margin = new Thickness(WindowDecorationMargin.Left);
        _surface.CornerRadius = new CornerRadius(WindowDecorationMargin.Left > 0 ? Looks.Current.WindowCorner : 0);
    }

    private void UpdateBinding()
    {
        var canBePicked = Host.CanBePicked(this);
        _bindButton.Classes.Set("on", Host.IsBindSource(Id));
        Cursor = canBePicked ? new Cursor(StandardCursorType.Cross) : null;
        // The group window may cover folders the user still wants to pick.
        Topmost = canBePicked;
        if (!canBePicked)
            ShowPlace(null);
        UpdateSurface();
    }

    private void OnPreviewPressed(object? sender, PointerPressedEventArgs e)
    {
        // While binding, a click anywhere in the window picks it instead of a file or a button.
        if (!Host.CanBePicked(this) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        e.Handled = true;
        Host.Pick(this, PlaceAt(e.GetPosition(this), BodyArea));
    }

    // Where the folders of the other window would go.

    private Rect BodyArea => new(_body.TranslatePoint(default, this) ?? default, _body.Bounds.Size);

    internal (PixelPoint Corner, Size Size) BodyOnScreen => (this.PointToScreen(BodyArea.Position), BodyArea.Size);

    /// <summary>The side that is meant by a point on the screen.</summary>
    public DropPlace PlaceAt(PixelPoint point) => PlaceAt(this.PointToClient(point), BodyArea);

    /// <summary>The side that is meant by a point in this window.</summary>
    protected virtual DropPlace PlaceAt(Point point, Rect body) => new(SideAt(point, body));

    /// <summary>The nearest side, or the app's choice in the middle.</summary>
    protected static Side SideAt(Point point, Rect area)
    {
        var x = Math.Clamp((point.X - area.X) / area.Width, 0, 1);
        var y = Math.Clamp((point.Y - area.Y) / area.Height, 0, 1);
        if (x is > 0.33 and < 0.67 && y is > 0.33 and < 0.67)
            return Side.Auto;
        return new[] { (Side.Left, x), (Side.Right, 1 - x), (Side.Top, y), (Side.Bottom, 1 - y) }.MinBy(s => s.Item2).Item1;
    }

    private void ShowPlace(DropPlace? place)
    {
        if (_place == place)
            return;
        _place = place;
        if (place is { } to && Host.PreviewPick(this, to) is { } preview && _body.TranslatePoint(default, _hint) is { } corner)
        {
            var (width, height) = (_body.Bounds.Width, _body.Bounds.Height);
            _hint.ShowAt(new Rect(corner.X + preview.X * width, corner.Y + preview.Y * height, preview.Width * width, preview.Height * height), to.Side == Side.Auto);
        }
        else
        {
            _hint.Hide();
        }
    }

    private DockPanel BuildTitleBar()
    {
        var bar = Dock(new DockPanel { Name = "TitleBar", Height = 38, Background = Brushes.Transparent }, Avalonia.Controls.Dock.Top);
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);

        // macOS keeps its own close, minimise and zoom buttons on the left.
        bar.Children.Add(Dock(new Border { Width = OperatingSystem.IsMacOS() ? 78 : 12 }, Avalonia.Controls.Dock.Left));

        var tools = Dock(_tools, Avalonia.Controls.Dock.Right);
        var settings = Icons.Button("SettingsButton", Tr("Settings"), Icons.Settings);
        settings.Flyout = _settingsFlyout;
        tools.Children.AddRange([.. ExtraTools, _recordButton, _bindButton, settings]);
        if (!OperatingSystem.IsMacOS())
        {
            var minimise = Icons.Button("MinimiseButton", Tr("Minimise"), Icons.Minimise);
            minimise.Click += (_, _) => WindowState = WindowState.Minimized;
            var maximise = Icons.Button("MaximiseButton", Tr("Maximise or restore"), Icons.Maximise);
            maximise.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            var close = Icons.Button("CloseButton", Tr("Close"), Icons.Close);
            close.Click += (_, _) => Close();
            tools.Children.AddRange([minimise, maximise, close]);
        }

        foreach (var button in tools.Children)
            WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
        bar.Children.Add(tools);
        bar.Children.Add(_buttons);
        UpdateButtons();
        return bar;
    }

    /// <summary>Shows a button for every preset, and leaves out what the user has hidden.</summary>
    private void UpdateButtons()
    {
        _recordButton.Classes.Set("recording", Host.IsRecording);
        foreach (var tool in _tools.Children)
            tool.IsVisible = Host.IsToolShown(tool.Name!) || (tool == _recordButton && Host.IsRecording);

        _buttons.Children.Clear();
        _buttons.Children.Add(_title);
        _buttons.MoreButton = null;
        if (!Host.IsToolShown("MyButtons"))
            return;

        var presets = Coordinator.Presets.Where(p => p.OnTitleBar).ToList();
        if (presets.Count == 0)
            return;

        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight, FlyoutPresenterClasses = { "panel" } };
        flyout.Opening += (_, _) =>
        {
            var list = new StackPanel { Spacing = 4 };
            foreach (var preset in presets.TakeLast(_buttons.HiddenCount))
                list.Children.Add(PresetButton(preset, flyout));
            flyout.Content = new ScrollViewer { Content = list, MaxHeight = 400 };
        };

        foreach (var preset in presets)
            _buttons.Children.Add(PresetButton(preset));

        var more = new Button { Name = "MoreButton", Content = "»", Classes = { "preset" }, Flyout = flyout };
        ToolTip.SetTip(more, Tr("More presets"));
        Avalonia.Automation.AutomationProperties.SetName(more, Tr("More presets"));
        WindowDecorationProperties.SetElementRole(more, WindowDecorationsElementRole.User);
        _buttons.MoreButton = more;
        _buttons.Children.Add(more);

        Button PresetButton(Preset preset, Flyout? owner = null)
        {
            var button = new Button { Name = "PresetButton", Tag = preset.Id, Content = new TextBlock { Text = preset.Name, TextTrimming = TextTrimming.CharacterEllipsis } };
            button.Classes.Add("preset");
            button.Classes.Set("on", Host.IsCalled(preset.Id));
            ToolTip.SetTip(button, PresetRow.Describe(preset) + Tr("\nRight click: name, key, delete"));
            button.Click += (_, _) =>
            {
                Host.Press(preset.Id, Id);
                owner?.Hide();
            };
            var options = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft, FlyoutPresenterClasses = { "panel" } };
            options.Opening += (_, _) => options.Content = new PresetRow(preset, this, Host) { Width = 340 };
            button.ContextFlyout = options;
            WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
            return button;
        }
    }

    protected static T Dock<T>(T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    /// <summary>Shows the window at the given place, in pixels, moved only if that place is no longer on any screen.</summary>
    public void ShowAt(WindowBounds bounds)
    {
        var target = KeepOnScreen(bounds);
        if (IsVisible && target.IsMaximized && WindowState == WindowState.Maximized)
            return;

        Place(target);
        if (!IsVisible)
            Show();
        // Some window managers choose their own place for a new window, and only now is the scaling of its screen known.
        // Otherwise leave it alone: somebody may already be moving it.
        if (ReadBounds() != target with { IsMaximized = false })
            Place(target);
        if (target.IsMaximized)
            WindowState = WindowState.Maximized;
    }

    private void Place(WindowBounds bounds)
    {
        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        Position = new PixelPoint(bounds.X, bounds.Y);
        Width = bounds.Width / DesktopScaling;
        Height = bounds.Height / DesktopScaling;
    }

    private WindowBounds KeepOnScreen(WindowBounds bounds)
    {
        var areas = Screens.All.Select(s => new WorkArea(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height)).ToList();
        if (areas.Count == 0)
            return bounds;

        var center = (X: bounds.X + bounds.Width / 2, Y: bounds.Y + bounds.Height / 2);
        var nearest = areas.MinBy(a =>
        {
            long dx = center.X - Math.Clamp(center.X, a.X, a.X + a.Width);
            long dy = center.Y - Math.Clamp(center.Y, a.Y, a.Y + a.Height);
            return dx * dx + dy * dy;
        });
        return BoundsClamper.KeepReachable(bounds, areas, nearest);
    }

    private void QueueRecordBounds()
    {
        if (_recordingBounds)
            return;
        _recordingBounds = true;
        // Maximising reports the new position before the new state, so look once both have arrived.
        Dispatcher.UIThread.Post(RecordBoundsNow, DispatcherPriority.Background);
    }

    /// <summary>Remembers where the window is now: this is the place it returns to.</summary>
    public void RecordBoundsNow()
    {
        _recordingBounds = false;
        if (!IsVisible || WindowState is WindowState.Minimized or WindowState.FullScreen)
            return;

        RecordBounds(ReadBounds(), WindowState == WindowState.Maximized);
    }

    public WindowBounds ReadBounds() => new(
        Position.X,
        Position.Y,
        (int)Math.Round(ClientSize.Width * DesktopScaling),
        (int)Math.Round(ClientSize.Height * DesktopScaling));
}
