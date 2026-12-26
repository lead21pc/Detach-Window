using FolderWorkspace.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace FolderWorkspace.UI;

public sealed record AttachCandidateItem(Guid WindowId, string Title, string Directory, bool IsCurrent);
public sealed record PresetListItem(Guid Id, string Name, string Summary);

public sealed partial class FolderWindow : Window
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHostManager _hostManager;
    private FolderPaneControl? _pane;
    private bool _suppressBoundsTracking;
    private bool _suppressCloseRemoval;

    public FolderWindow(Guid windowId, WorkspaceCoordinator coordinator, WindowHostManager hostManager)
    {
        InitializeComponent();
        WindowId = windowId;
        _coordinator = coordinator;
        _hostManager = hostManager;

        ApplyTheme(coordinator.Theme);
        WindowGeometryHelper.TryApplyAppIcon(AppWindow);
        ApplyInitialBounds();

        var state = _coordinator.FindWindow(windowId);
        if (state is not null)
        {
            _pane = new FolderPaneControl(windowId, _coordinator, _hostManager);
            _pane.AttachHostContext(() => WindowNative.GetWindowHandle(this), msg => StatusText.Text = msg);
            _pane.ConfigureGroupSlot(null, 0);
            PaneHost.Content = _pane;
            UpdateTitleBar(state.Directory);
        }

        AppWindow.Changed += OnAppWindowChanged;
        Closed += OnWindowClosed;
    }

    public Guid WindowId { get; }
    public IntPtr Hwnd => WindowNative.GetWindowHandle(this);

    public void ApplyTheme(string theme)
    {
        RootGrid.RequestedTheme = theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    public void UpdateTitleBar(string directory)
    {
        var folderName = Path.GetFileName(directory.TrimEnd('\\', '/'));
        if (string.IsNullOrEmpty(folderName))
            folderName = directory;
        Title = $"{folderName} — FolderWorkspace";
        WindowSubtitleText.Text = $"Independent • {directory}";
    }

    public void ShowError(string message, string title) => _pane?.ReportError(message, title);

    public void CloseWithoutRemovingState()
    {
        _suppressCloseRemoval = true;
        Close();
    }

    public void ApplyDetachedBounds(WindowBounds bounds)
    {
        _suppressBoundsTracking = true;
        try
        {
            var clamped = WindowGeometryHelper.ClampToDisplayArea(bounds);
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            AppWindow.MoveAndResize(new RectInt32(clamped.X, clamped.Y, clamped.Width, clamped.Height));
            if (clamped.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
                presenter.Maximize();
        }
        finally
        {
            _suppressBoundsTracking = false;
        }
    }

    private void ApplyInitialBounds()
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is not null && state.DetachedBounds.IsValidSize)
            ApplyDetachedBounds(state.DetachedBounds);
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_suppressBoundsTracking || (!args.DidPositionChange && !args.DidSizeChange))
            return;

        if (sender.Presenter is OverlappedPresenter presenter)
        {
            if (presenter.State == OverlappedPresenterState.Minimized)
                return;

            var state = _coordinator.FindWindow(WindowId);
            if (state is null || state.GroupId is not null)
                return;

            if (presenter.State == OverlappedPresenterState.Maximized)
            {
                var prev = state.DetachedBounds;
                _coordinator.UpdateDetachedBounds(WindowId, prev with { IsMaximized = true });
                return;
            }
        }

        var bounds = new WindowBounds(sender.Position.X, sender.Position.Y, sender.Size.Width, sender.Size.Height, IsMaximized: false);
        _coordinator.UpdateDetachedBounds(WindowId, bounds);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        AppWindow.Changed -= OnAppWindowChanged;
        _pane?.Dispose();
        if (!_suppressCloseRemoval)
            _hostManager.OnIndependentWindowClosedByUser(WindowId);
    }

    private async void NewWindow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _hostManager.OpenNewIndependentWindowAsync(_coordinator.FindWindow(WindowId)?.Directory);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message, "Could not open a new window");
        }
    }

    private void AttachFlyout_Opening(object sender, object e)
    {
        AttachFeedbackText.Visibility = Visibility.Collapsed;

        var candidates = _coordinator.Windows
            .Select(w =>
            {
                var name = Path.GetFileName(w.Directory.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(name))
                    name = w.Directory;
                var suffix = w.Id == WindowId ? " (This)" : (w.GroupId is not null ? " (In Group)" : string.Empty);
                return new AttachCandidateItem(w.Id, $"{name}{suffix}", w.Directory, w.Id == WindowId);
            })
            .ToList();

        AttachCandidatesList.ItemsSource = candidates;
        AttachCandidatesList.SelectedItems.Clear();
        foreach (var item in candidates.Where(c => c.IsCurrent || _coordinator.FindWindow(c.WindowId)?.GroupId is null))
            AttachCandidatesList.SelectedItems.Add(item);

        var presets = _coordinator.SavedPresets
            .Select(p => new PresetListItem(p.Id, p.Name, $"{p.Directories.Count} folders • {p.Layout}"))
            .ToList();
        PresetsList.ItemsSource = presets;
        NoPresetsText.Visibility = presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AttachSelected_Click(object sender, RoutedEventArgs e)
    {
        var selectedIds = AttachCandidatesList.SelectedItems
            .OfType<AttachCandidateItem>()
            .Select(c => c.WindowId)
            .ToList();

        if (selectedIds.Count < 2)
        {
            AttachFeedbackText.Text = "Select at least 2 folder windows to attach into a group.";
            AttachFeedbackText.Visibility = Visibility.Visible;
            return;
        }

        var layout = SelectedAttachLayout();
        AttachFlyout.Hide();
        _hostManager.AttachWindows(selectedIds, layout);
    }

    private void OpenPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Guid presetId)
        {
            var preset = _coordinator.SavedPresets.FirstOrDefault(p => p.Id == presetId);
            if (preset is not null)
            {
                AttachFlyout.Hide();
                _hostManager.SummonPreset(preset);
            }
        }
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Guid presetId)
        {
            _coordinator.DeletePreset(presetId);
            _hostManager.SaveState();
            AttachFlyout_Opening(this, EventArgs.Empty);
        }
    }

    private async void ManageHotkeys_Click(object sender, RoutedEventArgs e)
    {
        AttachFlyout.Hide();
        try
        {
            await ShowHotkeysDialogAsync();
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    public async Task ShowHotkeysDialogAsync()
    {
        if (RootGrid.XamlRoot is null)
        {
            var tcs = new TaskCompletionSource();
            RoutedEventHandler? onLoaded = null;
            onLoaded = (_, _) =>
            {
                RootGrid.Loaded -= onLoaded;
                tcs.TrySetResult();
            };
            RootGrid.Loaded += onLoaded;
            await tcs.Task;
        }

        if (RootGrid.XamlRoot is null)
            return;

        var dialog = new HotkeyManagerDialog(_coordinator, _hostManager, Hwnd);
        await DialogGuard.TryShowAsync(RootGrid.XamlRoot, dialog);
    }

    private void CycleTheme_Click(object sender, RoutedEventArgs e) => _hostManager.CycleTheme();

    private WorkspaceLayoutKind SelectedAttachLayout()
    {
        var tag = (AttachLayoutBox.SelectedItem as ComboBoxItem)?.Tag as string;
        return tag switch
        {
            "Horizontal" => WorkspaceLayoutKind.Horizontal,
            "Vertical" => WorkspaceLayoutKind.Vertical,
            _ => WorkspaceLayoutKind.AutoGrid
        };
    }
}
