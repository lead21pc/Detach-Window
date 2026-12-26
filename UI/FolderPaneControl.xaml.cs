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

    public void NavigateTo(string directory, bool recordHistory = true)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || string.IsNullOrWhiteSpace(directory))
            return;

        var normalized = WorkspaceCoordinator.NormalizeDirectory(directory);
        if (!Directory.Exists(normalized))
        {
            ReportStatus($"Directory not found: {normalized}");
            AddressBox.Text = state.Directory;
            return;
        }

        if (recordHistory && !WorkspaceCoordinator.PathsEqual(state.Directory, normalized))
        {
            if (!string.IsNullOrWhiteSpace(state.Directory))
                _backStack.Push(state.Directory);
            _forwardStack.Clear();
        }

        ErrorBar.IsOpen = false;
        _coordinator.NavigateWindow(WindowId, normalized);
        _hostManager.OnWindowNavigated(WindowId);
        _ = LoadCurrentDirectoryAsync(preserveFilter: false);
    }

    public async Task RefreshAsync() => await LoadCurrentDirectoryAsync(preserveFilter: true);

    private async Task LoadCurrentDirectoryAsync(bool preserveFilter, bool keepOperationStatus = false)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || _disposed)
            return;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        AddressBox.Text = state.Directory;
        if (!preserveFilter)
            FilterBox.Text = string.Empty;

        UpdateNavButtons(state.Directory);
        _watcher.Watch(state.Directory);

        try
        {
            var result = await FileOperationService.EnumerateDirectoryAsync(state.Directory, ct);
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
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || _backStack.Count == 0)
            return;

        var prev = _backStack.Pop();
        _forwardStack.Push(state.Directory);
        NavigateTo(prev, recordHistory: false);
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || _forwardStack.Count == 0)
            return;

        var next = _forwardStack.Pop();
        _backStack.Push(state.Directory);
        NavigateTo(next, recordHistory: false);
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
            NavigateTo(AddressBox.Text);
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

    private void OpenInExplorer_Click(object sender, RoutedEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        var selected = GetSelectedModels();
        if (selected.Count == 1)
        {
            if (!FileOperationService.OpenInExplorer(selected[0].FullPath, selectItem: true, out var err) && err is not null)
                ReportError(err);
        }
        else if (!FileOperationService.OpenInExplorer(state.Directory, selectItem: false, out var err) && err is not null)
        {
            ReportError(err);
        }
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
        {
            NavigateTo(vm.FullPath);
        }
        else if (!FileOperationService.OpenDefault(vm.FullPath, out var err) && err is not null)
        {
            ReportError(err);
        }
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
                case VirtualKey.Enter:
                    if (ActiveView.SelectedItem is FileEntryViewModel vm)
                    {
                        OpenEntry(vm);
                        e.Handled = true;
                    }
                    break;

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

        if (!FileOperationService.RenameItem(target.FullPath, box.Text, out _, out var error))
        {
            ReportError(error ?? "Rename failed.");
            return;
        }

        await RefreshAsync();
        ReportStatus($"Renamed '{target.Name}' to '{box.Text.Trim()}'.");
    }

    private async Task CreateNewFolderAsync()
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null)
            return;

        if (!FileOperationService.CreateNewFolder(state.Directory, "New folder", out var createdPath, out var error))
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
        if (paths.Any(p => !ShellInterop.SupportsLocalRecycleBin(p)))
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

    private void Pane_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.AcceptedOperation = e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control)
            ? DataPackageOperation.Copy
            : DataPackageOperation.Move;
        e.Handled = true;
    }

    private async void Pane_Drop(object sender, DragEventArgs e)
    {
        var state = _coordinator.FindWindow(WindowId);
        if (state is null || !e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.Handled = true;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            if (paths.Count == 0)
                return;

            var forceCopy = e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control) ||
                            !SameDriveAsTarget(paths, state.Directory);

            ErrorBar.IsOpen = false;
            var result = forceCopy
                ? await FileOperationService.CopyItemsAsync(paths, state.Directory, CancellationToken.None)
                : await FileOperationService.MoveItemsAsync(paths, state.Directory, CancellationToken.None);

            await RefreshAsync();
            ReportFileOperation(result, $"{(forceCopy ? "Copied" : "Moved")} {result.SucceededCount} item(s)");
        }
        catch (Exception ex)
        {
            ReportError($"Drop failed: {ex.Message}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void ItemRow_DragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FileEntryViewModel vm && vm.IsDirectory &&
            e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control)
                ? DataPackageOperation.Copy
                : DataPackageOperation.Move;
            e.Handled = true;
        }
    }

    private async void ItemRow_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FileEntryViewModel vm || !vm.IsDirectory)
            return;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        e.Handled = true;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            if (paths.Count == 0)
                return;

            var forceCopy = e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control) ||
                            !SameDriveAsTarget(paths, vm.FullPath);

            ErrorBar.IsOpen = false;
            var result = forceCopy
                ? await FileOperationService.CopyItemsAsync(paths, vm.FullPath, CancellationToken.None)
                : await FileOperationService.MoveItemsAsync(paths, vm.FullPath, CancellationToken.None);

            await RefreshAsync();
            ReportFileOperation(result, $"{(forceCopy ? "Copied" : "Moved")} {result.SucceededCount} item(s) into '{vm.Name}'");
        }
        catch (Exception ex)
        {
            ReportError($"Drop failed: {ex.Message}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static bool SameDriveAsTarget(IEnumerable<string> sources, string targetDir)
    {
        var targetRoot = Path.GetPathRoot(targetDir);
        return sources.All(s => string.Equals(Path.GetPathRoot(s), targetRoot, StringComparison.OrdinalIgnoreCase));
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
