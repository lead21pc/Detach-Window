using FolderWorkspace.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace FolderWorkspace.UI;

public sealed partial class FolderGroupWindow : Window
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHostManager _hostManager;
    private readonly Dictionary<Guid, FolderPaneControl> _paneControls = new();

    private bool _suppressLayoutSelection;
    private bool _suppressBoundsTracking;
    private bool _suppressCloseRemoval;

    public FolderGroupWindow(Guid groupId, WorkspaceCoordinator coordinator, WindowHostManager hostManager)
    {
        InitializeComponent();
        GroupId = groupId;
        _coordinator = coordinator;
        _hostManager = hostManager;

        ApplyTheme(coordinator.Theme);
        WindowGeometryHelper.TryApplyAppIcon(AppWindow);
        ApplyInitialBounds();
        RebuildGrid();

        AppWindow.Changed += OnAppWindowChanged;
        Closed += OnWindowClosed;
    }

    public Guid GroupId { get; }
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

    public void CloseWithoutRemovingState()
    {
        _suppressCloseRemoval = true;
        Close();
    }

    public void RebuildGrid()
    {
        var group = _coordinator.FindGroup(GroupId);
        if (group is null)
            return;

        SyncLayoutSelector(group.Layout);
        Title = $"{group.Name} ({group.MemberIds.Count} panes) — FolderWorkspace";
        GroupSummaryText.Text = $"{group.Name} • {group.MemberIds.Count} attached";

        // Detach existing controls from visual tree before clearing definitions,
        // preserving alive FolderPaneControls across Add/Detach transitions.
        PaneGrid.Children.Clear();
        PaneGrid.ColumnDefinitions.Clear();
        PaneGrid.RowDefinitions.Clear();

        var activeIds = group.MemberIds.ToHashSet();
        var obsoleteIds = _paneControls.Keys.Where(id => !activeIds.Contains(id)).ToList();
        foreach (var id in obsoleteIds)
        {
            _paneControls[id].Dispose();
            _paneControls.Remove(id);
        }

        var dims = WorkspaceCoordinator.ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        for (var c = 0; c < dims.Columns; c++)
        {
            var star = c < group.ColumnRatios.Count ? group.ColumnRatios[c] : 1.0;
            PaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(WorkspaceCoordinator.MinRatio, star), GridUnitType.Star) });
            if (c < dims.Columns - 1)
                PaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        for (var r = 0; r < dims.Rows; r++)
        {
            var star = r < group.RowRatios.Count ? group.RowRatios[r] : 1.0;
            PaneGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(WorkspaceCoordinator.MinRatio, star), GridUnitType.Star) });
            if (r < dims.Rows - 1)
                PaneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < group.MemberIds.Count; i++)
        {
            var memberId = group.MemberIds[i];
            if (!_paneControls.TryGetValue(memberId, out var pane))
            {
                pane = new FolderPaneControl(memberId, _coordinator, _hostManager);
                pane.AttachHostContext(() => Hwnd, msg => StatusText.Text = msg);
                _paneControls[memberId] = pane;
            }

            pane.ConfigureGroupSlot(GroupId, i + 1);
            var col = (i % dims.Columns) * 2;
            var row = (i / dims.Columns) * 2;
            Grid.SetColumn(pane, col);
            Grid.SetRow(pane, row);
            PaneGrid.Children.Add(pane);
        }

        var totalGridRows = Math.Max(1, dims.Rows * 2 - 1);
        var totalGridCols = Math.Max(1, dims.Columns * 2 - 1);

        for (var c = 0; c < dims.Columns - 1; c++)
        {
            var splitCol = c * 2 + 1;
            var splitter = new PaneSplitter(Orientation.Vertical, splitCol - 1, splitCol + 1);
            splitter.DragCompleted += (_, _) => PersistSplitterRatios();
            Grid.SetColumn(splitter, splitCol);
            Grid.SetRow(splitter, 0);
            Grid.SetRowSpan(splitter, totalGridRows);
            PaneGrid.Children.Add(splitter);
        }

        for (var r = 0; r < dims.Rows - 1; r++)
        {
            var splitRow = r * 2 + 1;
            var splitter = new PaneSplitter(Orientation.Horizontal, splitRow - 1, splitRow + 1);
            splitter.DragCompleted += (_, _) => PersistSplitterRatios();
            Grid.SetRow(splitter, splitRow);
            Grid.SetColumn(splitter, 0);
            Grid.SetColumnSpan(splitter, totalGridCols);
            PaneGrid.Children.Add(splitter);
        }
    }

    public void RefreshPaneNavigationMetadata()
    {
        var group = _coordinator.FindGroup(GroupId);
        if (group is not null)
            Title = $"{group.Name} ({group.MemberIds.Count} panes) — FolderWorkspace";
    }

    private void PersistSplitterRatios()
    {
        var colRatios = new List<double>();
        for (var i = 0; i < PaneGrid.ColumnDefinitions.Count; i += 2)
        {
            var w = PaneGrid.ColumnDefinitions[i].Width;
            colRatios.Add(w.IsStar ? w.Value : 1.0);
        }

        var rowRatios = new List<double>();
        for (var i = 0; i < PaneGrid.RowDefinitions.Count; i += 2)
        {
            var h = PaneGrid.RowDefinitions[i].Height;
            rowRatios.Add(h.IsStar ? h.Value : 1.0);
        }

        _coordinator.UpdateColumnRatios(GroupId, colRatios);
        _coordinator.UpdateRowRatios(GroupId, rowRatios);
        _hostManager.SaveState();
    }

    private void SyncLayoutSelector(WorkspaceLayoutKind layout)
    {
        _suppressLayoutSelection = true;
        try
        {
            LayoutBox.SelectedIndex = layout switch
            {
                WorkspaceLayoutKind.Horizontal => 1,
                WorkspaceLayoutKind.Vertical => 2,
                _ => 0
            };
        }
        finally
        {
            _suppressLayoutSelection = false;
        }
    }

    private void ApplyInitialBounds()
    {
        var group = _coordinator.FindGroup(GroupId);
        if (group is null || !group.GroupBounds.IsValidSize)
            return;

        _suppressBoundsTracking = true;
        try
        {
            var b = WindowGeometryHelper.ClampToDisplayArea(group.GroupBounds);
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            AppWindow.MoveAndResize(new RectInt32(b.X, b.Y, b.Width, b.Height));
            if (b.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
                presenter.Maximize();
        }
        finally
        {
            _suppressBoundsTracking = false;
        }
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_suppressBoundsTracking || (!args.DidPositionChange && !args.DidSizeChange))
            return;

        if (sender.Presenter is OverlappedPresenter presenter)
        {
            if (presenter.State == OverlappedPresenterState.Minimized)
                return;

            var group = _coordinator.FindGroup(GroupId);
            if (group is null)
                return;

            if (presenter.State == OverlappedPresenterState.Maximized)
            {
                _coordinator.UpdateGroupBounds(GroupId, group.GroupBounds with { IsMaximized = true });
                return;
            }
        }

        var bounds = new WindowBounds(sender.Position.X, sender.Position.Y, sender.Size.Width, sender.Size.Height, IsMaximized: false);
        _coordinator.UpdateGroupBounds(GroupId, bounds);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        AppWindow.Changed -= OnAppWindowChanged;
        foreach (var pane in _paneControls.Values)
            pane.Dispose();
        _paneControls.Clear();

        if (!_suppressCloseRemoval)
            _hostManager.OnGroupWindowClosedByUser(GroupId);
    }

    private void AddPaneFlyout_Opening(object sender, object e)
    {
        var independent = _coordinator.Windows
            .Where(w => w.GroupId is null)
            .Select(w =>
            {
                var title = Path.GetFileName(w.Directory.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(title))
                    title = w.Directory;
                return new AttachCandidateItem(w.Id, title, w.Directory, IsCurrent: false);
            })
            .ToList();

        IndependentWindowsList.ItemsSource = independent;
        NoIndependentText.Visibility = independent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AttachExistingToGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Guid windowId)
        {
            AddPaneFlyout.Hide();
            _hostManager.AddWindowToGroup(GroupId, windowId);
        }
    }

    private async void AddNewFolderToGroup_Click(object sender, RoutedEventArgs e)
    {
        AddPaneFlyout.Hide();
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, Hwnd);

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null && !string.IsNullOrWhiteSpace(folder.Path))
                _hostManager.CreateAndAddFolderToGroup(GroupId, folder.Path);
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    private void DetachAll_Click(object sender, RoutedEventArgs e)
    {
        _hostManager.DetachGroup(GroupId);
    }

    private void LayoutBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLayoutSelection)
            return;

        var tag = (LayoutBox.SelectedItem as ComboBoxItem)?.Tag as string;
        var layout = tag switch
        {
            "Horizontal" => WorkspaceLayoutKind.Horizontal,
            "Vertical" => WorkspaceLayoutKind.Vertical,
            _ => WorkspaceLayoutKind.AutoGrid
        };

        _coordinator.SetGroupLayout(GroupId, layout);
        RebuildGrid();
        _hostManager.SaveState();
        StatusText.Text = $"Layout set to {layout}.";
    }

    private void ResetRatios_Click(object sender, RoutedEventArgs e)
    {
        _coordinator.ResetGroupRatios(GroupId);
        RebuildGrid();
        _hostManager.SaveState();
        StatusText.Text = "Reset pane ratios to equal.";
    }

    private async void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var group = _coordinator.FindGroup(GroupId);
            if (group is null || RootGrid.XamlRoot is null)
                return;

            var box = new TextBox { Text = group.Name, PlaceholderText = "Preset name..." };
            var dialog = new ContentDialog
            {
                Title = "Save Group Preset",
                Content = box,
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary
            };

            if (await DialogGuard.TryShowAsync(RootGrid.XamlRoot, dialog) != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(box.Text))
                return;

            var dirs = group.MemberIds
                .Select(id => _coordinator.FindWindow(id)?.Directory)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (dirs.Count < 2)
            {
                StatusText.Text = "A preset requires at least 2 distinct folders.";
                return;
            }

            var preset = _coordinator.SavePreset(box.Text, group.Layout, dirs, group.ColumnRatios, group.RowRatios);
            group.Name = preset.Name;
            Title = $"{group.Name} ({group.MemberIds.Count} panes) — FolderWorkspace";
            GroupSummaryText.Text = $"{group.Name} • {group.MemberIds.Count} attached";
            _hostManager.SaveState();
            StatusText.Text = $"Saved preset '{preset.Name}'.";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    private async void ManageHotkeys_Click(object sender, RoutedEventArgs e)
    {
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
            return;

        var dialog = new HotkeyManagerDialog(_coordinator, _hostManager, Hwnd);
        await DialogGuard.TryShowAsync(RootGrid.XamlRoot, dialog);
    }

    private void CycleTheme_Click(object sender, RoutedEventArgs e) => _hostManager.CycleTheme();
}
