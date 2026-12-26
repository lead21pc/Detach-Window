using System.Collections.ObjectModel;
using System.ComponentModel;
using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace FolderWorkspace.UI;

public sealed class FileEntryViewModel : INotifyPropertyChanged
{
    private ImageSource? _icon;

    public FileEntryViewModel(FileEntry entry)
    {
        Entry = entry;
    }

    public FileEntry Entry { get; private set; }
    public string FullPath => Entry.FullPath;
    public string Name => Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public string TypeLabel => Entry.TypeLabel;
    public string FormattedDate => Entry.ModifiedUtc == DateTime.MinValue
        ? string.Empty
        : Entry.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    public string FormattedSize => FileOperationService.FormatSize(Entry);

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value))
                return;
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The name that UI Automation, and so screen readers, give to the row.</summary>
    public override string ToString() => Name;

    /// <summary>Takes over newer metadata for the same path, so the row (and its selection) survives a refresh.</summary>
    public void Update(FileEntry entry)
    {
        if (Entry == entry)
            return;

        Entry = entry;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FormattedDate)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FormattedSize)));
    }
}

public sealed partial class FolderPaneControl : UserControl, IDisposable
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHostManager _hostManager;
    private readonly FolderWatcher _watcher = new();
    private readonly Stack<string> _backStack = new();
    private readonly Stack<string> _forwardStack = new();
    private readonly ObservableCollection<FileEntryViewModel> _visibleItems = new();

    private List<FileEntry> _allEntries = new();
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _iconCts;
    private Func<IntPtr>? _hwndProvider;
    private Action<string>? _statusCallback;
    private Guid? _hostedGroupId;
    private bool _statusShowsOperation;
    private bool _isUpdatingItems;
    private bool _isLoading;
    private bool _reloadRequested;
    private int _navigationId;
    private bool _disposed;

    public FolderPaneControl(Guid windowId, WorkspaceCoordinator coordinator, WindowHostManager hostManager)
    {
        InitializeComponent();
        WindowId = windowId;
        _coordinator = coordinator;
        _hostManager = hostManager;

        DetailsListView.ItemsSource = _visibleItems;
        IconsGridView.ItemsSource = _visibleItems;

        _watcher.DirectoryChanged += (_, changedDir) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_disposed)
                    return;

                var state = _coordinator.FindWindow(WindowId);
                if (state is null || !WorkspaceCoordinator.PathsEqual(state.Directory, changedDir))
                    return;

                // Restarting a load on every change would keep a slow folder from ever finishing.
                if (_isLoading)
                    _reloadRequested = true;
                else
                    _ = LoadCurrentDirectoryAsync(preserveFilter: true, keepOperationStatus: true);
            });
        };

        var state = _coordinator.FindWindow(WindowId);
        if (state is not null)
        {
            ApplyViewModeUi(state.ViewMode);
            _ = LoadCurrentDirectoryAsync(preserveFilter: false);
        }
    }

    public Guid WindowId { get; }

    public void AttachHostContext(Func<IntPtr> hwndProvider, Action<string> statusCallback)
    {
        _hwndProvider = hwndProvider;
        _statusCallback = statusCallback;
    }

    public void ConfigureGroupSlot(Guid? groupId, int slotNumber)
    {
        _hostedGroupId = groupId;
        var inGroup = groupId is not null;
        GroupHeaderPanel.Visibility = inGroup ? Visibility.Visible : Visibility.Collapsed;
        ClosePaneButton.Visibility = inGroup ? Visibility.Visible : Visibility.Collapsed;
        if (inGroup)
            SlotBadgeText.Text = $"#{slotNumber}";
    }

    private enum HistoryStep
    {
        New,
        Back,
        Forward
    }

    private void NavigateTo(string directory, HistoryStep step = HistoryStep.New) =>
        _ = RunSafeUiAsync(() => NavigateAsync(directory, step));

    private async Task NavigateAsync(string directory, HistoryStep step)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || string.IsNullOrWhiteSpace(directory))
            return;

        var normalized = WorkspaceCoordinator.NormalizeDirectory(directory);
        var navigation = ++_navigationId;

        // An unreachable network path can take many seconds to answer, so never ask on the UI thread.
        var check = Task.Run(() => Directory.Exists(normalized));
        if (await Task.WhenAny(check, Task.Delay(300)) != check && navigation == _navigationId && !_disposed)
            ReportStatus($"Opening {normalized}...");
        var exists = await check;

        // The user went somewhere else, or closed the pane, while this was pending.
        if (navigation != _navigationId || _disposed)
            return;

        if (!exists)
        {
            // Drop the dead entry, otherwise Back and Forward would stay stuck on it.
            if (step == HistoryStep.Back)
                _backStack.TryPop(out _);
            else if (step == HistoryStep.Forward)
                _forwardStack.TryPop(out _);

            UpdateNavButtons(state.Directory);
            AddressBox.Text = state.Directory;
            ReportError($"Directory not found: {normalized}");
            return;
        }

        RecordHistory(state.Directory, normalized, step);
        ErrorBar.IsOpen = false;
        _coordinator.NavigateWindow(WindowId, normalized);
        _hostManager.OnWindowNavigated(WindowId);
        await LoadCurrentDirectoryAsync(preserveFilter: false);
    }

    private void RecordHistory(string current, string next, HistoryStep step)
    {
        switch (step)
        {
            case HistoryStep.Back:
                _backStack.Pop();
                _forwardStack.Push(current);
                break;

            case HistoryStep.Forward:
                _forwardStack.Pop();
                _backStack.Push(current);
                break;

            default:
                if (WorkspaceCoordinator.PathsEqual(current, next))
                    return;
                if (!string.IsNullOrWhiteSpace(current))
                    _backStack.Push(current);
                _forwardStack.Clear();
                break;
        }
    }

    public async Task RefreshAsync() => await LoadCurrentDirectoryAsync(preserveFilter: true);

    private async Task LoadCurrentDirectoryAsync(bool preserveFilter, bool keepOperationStatus = false)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || _disposed)
            return;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var loadCts = new CancellationTokenSource();
        _loadCts = loadCts;
        var ct = loadCts.Token;
        var directory = state.Directory;
        _isLoading = true;
        _reloadRequested = false;

        AddressBox.Text = directory;
        if (!preserveFilter)
            FilterBox.Text = string.Empty;

        UpdateNavButtons(directory);

        try
        {
            var result = await Task.Run(() =>
            {
                // Watch first, so a change made during enumeration is not missed.
                _watcher.Watch(directory, ct);
                return FileOperationService.EnumerateDirectoryAsync(directory, ct);
            }, ct);
            if (ct.IsCancellationRequested || _disposed)
                return;

            _allEntries = result.Entries.ToList();
            if (!string.IsNullOrEmpty(result.ErrorMessage))
            {
                _visibleItems.Clear();
                EmptyStateText.Text = result.ErrorMessage;
                EmptyStateText.Visibility = Visibility.Visible;
                SetStatus(result.ErrorMessage, isOperation: false);
                return;
            }

            ApplyFilterAndSort(keepOperationStatus);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            // A newer load has taken over if the token source was replaced.
            if (ReferenceEquals(_loadCts, loadCts))
            {
                _isLoading = false;
                if (_reloadRequested && !_disposed)
                    _ = LoadCurrentDirectoryAsync(preserveFilter: true, keepOperationStatus: true);
            }
        }
    }

    private void ApplyFilterAndSort(bool keepOperationStatus = false)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        var sorted = FileOperationService.FilterAndSort(_allEntries, FilterBox.Text, state.SortField, state.SortAscending);
        UpdateVisibleItems(sorted);

        if (_visibleItems.Count == 0)
        {
            EmptyStateText.Text = string.IsNullOrWhiteSpace(FilterBox.Text) ? "This folder is empty." : "No matching items.";
            EmptyStateText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyStateText.Visibility = Visibility.Collapsed;
        }

        if (!(keepOperationStatus && _statusShowsOperation))
            ReportSelectionStatus();
        _ = LoadIconsAsync(state.ViewMode);
    }

    private void UpdateVisibleItems(IReadOnlyList<FileEntry> entries)
    {
        var reusable = new Dictionary<string, FileEntryViewModel>(StringComparer.Ordinal);
        foreach (var vm in _visibleItems)
            reusable[vm.FullPath] = vm;

        var desired = new List<FileEntryViewModel>(entries.Count);
        foreach (var entry in entries)
        {
            if (reusable.Remove(entry.FullPath, out var vm) && vm.IsDirectory == entry.IsDirectory)
                vm.Update(entry);
            else
                vm = new FileEntryViewModel(entry);
            desired.Add(vm);
        }

        var view = ActiveView;
        var selected = view.SelectedItems.OfType<FileEntryViewModel>().ToList();

        _isUpdatingItems = true;
        try
        {
            ListReconciler.Reconcile(_visibleItems, desired);

            // Rows that had to move were removed and re-inserted, which drops their selection.
            if (selected.Count > 0)
            {
                var present = desired.ToHashSet();
                var stillSelected = view.SelectedItems.OfType<FileEntryViewModel>().ToHashSet();
                foreach (var vm in selected.Where(vm => present.Contains(vm) && !stillSelected.Contains(vm)))
                    view.SelectedItems.Add(vm);
            }
        }
        finally
        {
            _isUpdatingItems = false;
        }
    }

    private async Task LoadIconsAsync(PaneViewMode viewMode)
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _iconCts = new CancellationTokenSource();
        var ct = _iconCts.Token;

        var snapshot = _visibleItems.ToList();
        var size = viewMode == PaneViewMode.Icons ? 96 : 20;
        var iconOnly = viewMode == PaneViewMode.Details;

        try
        {
            foreach (var vm in snapshot)
            {
                if (ct.IsCancellationRequested || _disposed)
                    return;

                var bmp = await ShellIconCache.GetImageAsync(
                    vm.FullPath,
                    vm.IsDirectory,
                    vm.Entry.Extension,
                    vm.Entry.ModifiedUtc,
                    size,
                    iconOnly,
                    DispatcherQueue,
                    ct);

                if (ct.IsCancellationRequested || _disposed)
                    return;

                if (bmp is not null)
                    vm.Icon = bmp;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void UpdateNavButtons(string currentDir)
    {
        BackButton.IsEnabled = _backStack.Count > 0;
        ForwardButton.IsEnabled = _forwardStack.Count > 0;
        var parent = Directory.GetParent(currentDir);
        UpButton.IsEnabled = parent is not null;
    }

    private void ApplyViewModeUi(PaneViewMode mode)
    {
        var isDetails = mode == PaneViewMode.Details;
        DetailsHeaderRow.Visibility = isDetails ? Visibility.Visible : Visibility.Collapsed;
        DetailsListView.Visibility = isDetails ? Visibility.Visible : Visibility.Collapsed;
        IconsGridView.Visibility = isDetails ? Visibility.Collapsed : Visibility.Visible;
        ViewToggleIcon.Glyph = isDetails ? "\uE8FD" : "\uF0E2";
    }

    private ListViewBase ActiveView =>
        _coordinator.FindWindow(WindowId)?.ViewMode == PaneViewMode.Icons ? IconsGridView : DetailsListView;

    private List<FileEntryViewModel> GetSelectedModels() =>
        ActiveView.SelectedItems.OfType<FileEntryViewModel>().ToList();

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_backStack.TryPeek(out var previous))
            NavigateTo(previous, HistoryStep.Back);
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (_forwardStack.TryPeek(out var next))
            NavigateTo(next, HistoryStep.Forward);
    }

    private void Up_Click(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        var parent = Directory.GetParent(state.Directory);
        if (parent is not null)
            NavigateTo(parent.FullName);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = RefreshAsync();

    private void AddressBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            var current = _coordinator.FindWindow(WindowId)?.Directory;
            if (current is not null)
                NavigateTo(PathResolver.ToAbsolute(AddressBox.Text, current));
            e.Handled = true;
        }
    }

    private void AddressBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is not null)
            AddressBox.Text = state.Directory;
    }

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = _hwndProvider?.Invoke() ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero)
                return;

            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, hwnd);

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null && !string.IsNullOrWhiteSpace(folder.Path))
                NavigateTo(folder.Path);
        }
        catch (Exception ex)
        {
            ReportError($"Folder picker failed: {ex.Message}");
        }
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilterAndSort();

    private void ViewToggle_Click(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        state.ViewMode = state.ViewMode == PaneViewMode.Details ? PaneViewMode.Icons : PaneViewMode.Details;
        ApplyViewModeUi(state.ViewMode);
        _ = LoadIconsAsync(state.ViewMode);
        _hostManager.SaveState();
    }

    private void OpenInExplorer_Click(object sender, RoutedEventArgs e) => _ = RunSafeUiAsync(OpenInExplorerAsync);

    private async Task OpenInExplorerAsync()
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        var selected = GetSelectedModels();
        var selectItem = selected.Count == 1;
        var path = selectItem ? selected[0].FullPath : state.Directory;
        var error = await Task.Run(() => FileOperationService.OpenInExplorer(path, selectItem, out var err) ? null : err);
        if (error is not null)
            ReportError(error);
    }

    private void DetachPane_Click(object sender, RoutedEventArgs e)
    {
        if (_hostedGroupId is Guid gid)
            _hostManager.DetachMember(gid, WindowId);
    }

    private void ClosePane_Click(object sender, RoutedEventArgs e)
    {
        _hostManager.ClosePaneFromGroup(WindowId);
    }

    private void SortHeader_Click(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || sender is not Button btn || btn.Tag is not string tag)
            return;

        var clickedField = tag switch
        {
            "ModifiedUtc" => SortField.ModifiedUtc,
            "Type" => SortField.Type,
            "Size" => SortField.Size,
            _ => SortField.Name
        };

        if (state.SortField == clickedField)
            state.SortAscending = !state.SortAscending;
        else
        {
            state.SortField = clickedField;
            state.SortAscending = true;
        }

        ApplyFilterAndSort();
        _hostManager.SaveState();
    }

    private void ItemsView_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var current = e.OriginalSource as DependencyObject;
        while (current is not null && !ReferenceEquals(current, ActiveView))
        {
            if (current is FrameworkElement fe && fe.DataContext is FileEntryViewModel vm)
            {
                OpenEntry(vm);
                return;
            }
            current = VisualTreeHelper.GetParent(current);
        }
    }

    private void ItemsView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingItems)
            ReportSelectionStatus();
    }

    private void OpenEntry(FileEntryViewModel vm)
    {
        if (vm.IsDirectory)
            NavigateTo(vm.FullPath);
        else
            _ = RunSafeUiAsync(() => OpenFileAsync(vm.FullPath));
    }

    private async Task OpenFileAsync(string path)
    {
        var error = await Task.Run(() => FileOperationService.OpenDefault(path, out var err) ? null : err);
        if (error is not null)
            ReportError(error);
    }

    private void ItemsView_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The list marks Enter as handled before KeyDown reaches the pane. A repeat is skipped, because it can come from
        // the Enter that just closed a dialog.
        if (e.Key != VirtualKey.Enter || e.KeyStatus.WasKeyDown || ActiveView.SelectedItem is not FileEntryViewModel vm)
            return;

        e.Handled = true;
        OpenEntry(vm);
    }

    private async void Pane_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox)
            return;

        try
        {
            var ctrlDown = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(CoreVirtualKeyStates.Down);
            var shiftDown = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(CoreVirtualKeyStates.Down);

            switch (e.Key)
            {
                case VirtualKey.Back:
                    Up_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;

                case VirtualKey.F5:
                    await RefreshAsync();
                    e.Handled = true;
                    break;

                case VirtualKey.F2:
                    await PromptRenameSelectedAsync();
                    e.Handled = true;
                    break;

                case VirtualKey.Delete:
                    await DeleteSelectedToRecycleBinAsync();
                    e.Handled = true;
                    break;

                case VirtualKey.C when ctrlDown:
                    await CopyOrCutSelectedToClipboardAsync(isCut: false);
                    e.Handled = true;
                    break;

                case VirtualKey.X when ctrlDown:
                    await CopyOrCutSelectedToClipboardAsync(isCut: true);
                    e.Handled = true;
                    break;

                case VirtualKey.V when ctrlDown:
                    await PasteFromClipboardAsync();
                    e.Handled = true;
                    break;

                case VirtualKey.N when ctrlDown && shiftDown:
                    await CreateNewFolderAsync();
                    e.Handled = true;
                    break;
            }
        }
        catch (Exception ex)
        {
            ReportError(ex.Message);
        }
    }

    private void ItemsView_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var target = sender as FrameworkElement ?? ActiveView;
        var flyout = BuildContextMenu(args.OriginalSource as FrameworkElement);
        if (args.TryGetPosition(target, out var pt))
            flyout.ShowAt(target, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = pt });
        else
            flyout.ShowAt(target);
        args.Handled = true;
    }

    private MenuFlyout BuildContextMenu(FrameworkElement? source)
    {
        if (source?.DataContext is FileEntryViewModel rightClicked && !ActiveView.SelectedItems.Contains(rightClicked))
        {
            ActiveView.SelectedItem = rightClicked;
        }

        var selected = GetSelectedModels();
        var flyout = new MenuFlyout();

        if (selected.Count == 1)
        {
            var openItem = new MenuFlyoutItem { Text = "Open" };
            openItem.Click += (_, _) => OpenEntry(selected[0]);
            flyout.Items.Add(openItem);
        }

        var explorerItem = new MenuFlyoutItem { Text = "Open in Explorer" };
        explorerItem.Click += (_, _) => OpenInExplorer_Click(this, new RoutedEventArgs());
        flyout.Items.Add(explorerItem);

        flyout.Items.Add(new MenuFlyoutSeparator());

        if (selected.Count > 0)
        {
            var copyItem = new MenuFlyoutItem { Text = "Copy (Ctrl+C)" };
            copyItem.Click += (_, _) => _ = RunSafeUiAsync(() => CopyOrCutSelectedToClipboardAsync(isCut: false));
            flyout.Items.Add(copyItem);

            var cutItem = new MenuFlyoutItem { Text = "Cut (Ctrl+X)" };
            cutItem.Click += (_, _) => _ = RunSafeUiAsync(() => CopyOrCutSelectedToClipboardAsync(isCut: true));
            flyout.Items.Add(cutItem);
        }

        var pasteItem = new MenuFlyoutItem { Text = "Paste (Ctrl+V)" };
        pasteItem.Click += (_, _) => _ = RunSafeUiAsync(PasteFromClipboardAsync);
        flyout.Items.Add(pasteItem);

        if (selected.Count == 1)
        {
            var renameItem = new MenuFlyoutItem { Text = "Rename (F2)" };
            renameItem.Click += (_, _) => _ = RunSafeUiAsync(PromptRenameSelectedAsync);
            flyout.Items.Add(renameItem);
        }

        if (selected.Count > 0)
        {
            var deleteItem = new MenuFlyoutItem { Text = "Delete to Recycle Bin (Del)" };
            deleteItem.Click += (_, _) => _ = RunSafeUiAsync(DeleteSelectedToRecycleBinAsync);
            flyout.Items.Add(deleteItem);

            var copyPathItem = new MenuFlyoutItem { Text = "Copy Path" };
            copyPathItem.Click += (_, _) =>
            {
                try
                {
                    var pkg = new DataPackage();
                    pkg.SetText(string.Join(Environment.NewLine, selected.Select(s => s.FullPath)));
                    Clipboard.SetContent(pkg);
                    ReportStatus($"Copied {selected.Count} path(s).");
                }
                catch (Exception ex)
                {
                    ReportError($"Clipboard error: {ex.Message}");
                }
            };
            flyout.Items.Add(copyPathItem);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        var newFolderItem = new MenuFlyoutItem { Text = "New Folder (Ctrl+Shift+N)" };
        newFolderItem.Click += (_, _) => _ = RunSafeUiAsync(CreateNewFolderAsync);
        flyout.Items.Add(newFolderItem);

        return flyout;
    }

    private async Task RunSafeUiAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            ReportError(ex.Message);
        }
    }

    private async Task CopyOrCutSelectedToClipboardAsync(bool isCut)
    {
        var selected = GetSelectedModels();
        if (selected.Count == 0)
            return;

        var storageItems = await ResolveStorageItemsAsync(selected);
        if (storageItems.Count == 0)
            return;

        try
        {
            var pkg = new DataPackage
            {
                RequestedOperation = isCut ? DataPackageOperation.Move : DataPackageOperation.Copy
            };
            pkg.SetStorageItems(storageItems);
            Clipboard.SetContent(pkg);
            ReportStatus($"{(isCut ? "Cut" : "Copied")} {storageItems.Count} item(s) to clipboard.");
        }
        catch (Exception ex)
        {
            ReportError($"Clipboard error: {ex.Message}");
        }
    }

    private async Task PasteFromClipboardAsync()
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        DataPackageView view;
        try
        {
            view = Clipboard.GetContent();
        }
        catch (Exception ex)
        {
            ReportError($"Clipboard unavailable: {ex.Message}");
            return;
        }

        if (!view.Contains(StandardDataFormats.StorageItems))
            return;

        var items = await view.GetStorageItemsAsync();
        var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (paths.Count == 0)
            return;

        var isMove = view.RequestedOperation.HasFlag(DataPackageOperation.Move) &&
                     !view.RequestedOperation.HasFlag(DataPackageOperation.Copy);

        ErrorBar.IsOpen = false;
        var result = isMove
            ? await FileOperationService.MoveItemsAsync(paths, state.Directory, CancellationToken.None)
            : await FileOperationService.CopyItemsAsync(paths, state.Directory, CancellationToken.None);

        await RefreshAsync();
        ReportFileOperation(result, $"{(isMove ? "Moved" : "Copied")} {result.SucceededCount} item(s)");
    }

    private async Task PromptRenameSelectedAsync()
    {
        var selected = GetSelectedModels();
        if (selected.Count != 1 || XamlRoot is null)
            return;

        var target = selected[0];
        var box = new TextBox { Text = target.Name, SelectionStart = 0 };
        var dot = target.IsDirectory ? -1 : target.Name.LastIndexOf('.');
        box.SelectionLength = dot > 0 ? dot : target.Name.Length;

        var dialog = new ContentDialog
        {
            Title = "Rename",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };

        var res = await DialogGuard.TryShowAsync(XamlRoot, dialog);
        if (res != ContentDialogResult.Primary)
            return;

        var newName = box.Text;
        var (renamed, error) = await Task.Run(() =>
            (FileOperationService.RenameItem(target.FullPath, newName, out _, out var err), err));
        if (!renamed)
        {
            ReportError(error ?? "Rename failed.");
            return;
        }

        await RefreshAsync();
        ReportStatus($"Renamed '{target.Name}' to '{newName.Trim()}'.");
    }

    private async Task CreateNewFolderAsync()
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        var parent = state.Directory;
        var (createdPath, error) = await Task.Run(() =>
        {
            FileOperationService.CreateNewFolder(parent, "New folder", out var path, out var err);
            return (path, err);
        });
        if (createdPath is null)
        {
            ReportError(error ?? "Could not create folder.");
            return;
        }

        await RefreshAsync();
        ReportStatus($"Created '{Path.GetFileName(createdPath)}'.");
    }

    private async Task DeleteSelectedToRecycleBinAsync()
    {
        var selected = GetSelectedModels();
        if (selected.Count == 0)
            return;

        var paths = selected.Select(s => s.FullPath).ToList();
        if (await Task.Run(() => paths.Any(p => !ShellInterop.SupportsLocalRecycleBin(p))))
        {
            var confirmDialog = new ContentDialog
            {
                Title = "Confirm Delete",
                Content = "One or more selected items are on a removable or network drive and may be permanently deleted instead of moved to the Recycle Bin. Continue?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };

            if (await DialogGuard.TryShowAsync(XamlRoot, confirmDialog) != ContentDialogResult.Primary)
                return;
        }

        ErrorBar.IsOpen = false;
        var ownerHwnd = _hwndProvider?.Invoke() ?? IntPtr.Zero;
        var ok = await Task.Run(() =>
        {
            var result = ShellInterop.DeleteToRecycleBin(paths, ownerHwnd, out var err);
            return (result, err);
        });

        await RefreshAsync();
        if (ok.result)
            ReportStatus($"Deleted {paths.Count} item(s).");
        else
            ReportError(ok.err ?? "Failed to delete items.");
    }

    private void ItemsView_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        var models = e.Items.OfType<FileEntryViewModel>().ToList();
        if (models.Count == 0)
        {
            e.Cancel = true;
            return;
        }

        DragSources.BeginOwnDrag(models.Select(m => m.FullPath).ToList());
        e.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move;
        e.Data.SetDataProvider(StandardDataFormats.StorageItems, async request =>
        {
            var deferral = request.GetDeferral();
            try
            {
                var items = await ResolveStorageItemsAsync(models);
                request.SetData(items);
            }
            finally
            {
                deferral.Complete();
            }
        });
    }

    private void ItemsView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) => DragSources.EndOwnDrag();

    private void Pane_DragOver(object sender, DragEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || !e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.Handled = true;
        ShowDropOperation(e, state.Directory);
    }

    private static async void ShowDropOperation(DragEventArgs e, string targetDirectory)
    {
        var copyRequested = IsCopyRequested(e);
        var sourceAllowsMove = e.AllowedOperations.HasFlag(DataPackageOperation.Move);
        DataPackageOperation OperationFor(IReadOnlyList<string> paths) =>
            FileOperationService.ShouldMoveOnDrop(paths, targetDirectory, copyRequested, sourceAllowsMove)
                ? DataPackageOperation.Move
                : DataPackageOperation.Copy;

        e.AcceptedOperation = DataPackageOperation.Copy;
        var paths = DragSources.GetPathsAsync(e.DataView);
        if (paths.IsCompletedSuccessfully)
        {
            e.AcceptedOperation = OperationFor(paths.Result);
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            e.AcceptedOperation = OperationFor(await paths);
        }
        catch
        {
            // The drop itself reports unreadable data; until then Copy is the harmless hint.
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static bool IsCopyRequested(DragEventArgs e) =>
        e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control);

    private void Pane_Drop(object sender, DragEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || !e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.Handled = true;
        DropInto(e, state.Directory, string.Empty);
    }

    private async void DropInto(DragEventArgs e, string targetDirectory, string summarySuffix)
    {
        var copyRequested = IsCopyRequested(e);
        var sourceAllowsMove = e.AllowedOperations.HasFlag(DataPackageOperation.Move);

        // This app moves the files itself. Answering "Move" would tell the source to delete the originals,
        // including any that could not be moved.
        e.AcceptedOperation = DataPackageOperation.Copy;

        var deferral = e.GetDeferral();
        try
        {
            var paths = await DragSources.ReadPathsAsync(e.DataView);
            if (paths.Count == 0)
                return;

            ErrorBar.IsOpen = false;
            var move = FileOperationService.ShouldMoveOnDrop(paths, targetDirectory, copyRequested, sourceAllowsMove);
            var result = move
                ? await FileOperationService.MoveItemsAsync(paths, targetDirectory, CancellationToken.None)
                : await FileOperationService.CopyItemsAsync(paths, targetDirectory, CancellationToken.None);

            await RefreshAsync();
            ReportFileOperation(result, $"{(move ? "Moved" : "Copied")} {result.SucceededCount} item(s){summarySuffix}");
        }
        catch (Exception ex)
        {
            ReportError($"Drop failed: {ex.Message}");
        }
        finally
        {
            DragSources.EndExternalDrag();
            deferral.Complete();
        }
    }

    private void ItemRow_DragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FileEntryViewModel vm && vm.IsDirectory &&
            e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.Handled = true;
            ShowDropOperation(e, vm.FullPath);
        }
    }

    private void ItemRow_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FileEntryViewModel vm || !vm.IsDirectory)
            return;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.Handled = true;
        DropInto(e, vm.FullPath, $" into '{vm.Name}'");
    }

    private static async Task<List<IStorageItem>> ResolveStorageItemsAsync(IEnumerable<FileEntryViewModel> models)
    {
        var list = new List<IStorageItem>();
        foreach (var vm in models)
        {
            try
            {
                if (vm.IsDirectory)
                    list.Add(await StorageFolder.GetFolderFromPathAsync(vm.FullPath));
                else
                    list.Add(await StorageFile.GetFileFromPathAsync(vm.FullPath));
            }
            catch
            {
                // Skip items that cannot be wrapped as StorageItems.
            }
        }
        return list;
    }

    private void ReportSelectionStatus()
    {
        var selectedCount = ActiveView.SelectedItems.Count;
        var msg = selectedCount > 0
            ? $"{_visibleItems.Count} item(s) | {selectedCount} selected"
            : $"{_visibleItems.Count} item(s)";
        SetStatus(msg, isOperation: false);
    }

    private void ReportStatus(string message) => SetStatus(message, isOperation: true);

    private void SetStatus(string message, bool isOperation)
    {
        _statusShowsOperation = isOperation;
        _statusCallback?.Invoke(message);
    }

    private void ReportFileOperation(FileOperationResult result, string summary)
    {
        if (result.Errors.Count == 0)
            ReportStatus($"{summary}.");
        else
            ReportError(FileOperationService.SummarizeErrors(result.Errors), $"{summary}, with {result.Errors.Count} problem(s)");
    }

    /// <summary>
    /// Shows a failure in the pane itself: the status bar is shared by all panes of a group and is rewritten by refreshes.
    /// </summary>
    public void ReportError(string message, string title = "")
    {
        if (_disposed)
            return;

        ErrorBar.Title = title;
        ErrorBar.Message = message;
        ErrorBar.IsOpen = true;
        ReportStatus(title.Length > 0 ? $"{title}." : message);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _watcher.Dispose();
    }
}
