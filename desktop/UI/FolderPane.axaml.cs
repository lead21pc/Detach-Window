using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// The content of one folder. It belongs to a folder, not to a window: attaching and detaching move the same pane from
/// one window to another.
/// </summary>
public sealed partial class FolderPane : UserControl, IDisposable
{
    public const SortField ByName = SortField.Name;
    public const SortField ByDate = SortField.ModifiedUtc;
    public const SortField ByType = SortField.Type;
    public const SortField BySize = SortField.Size;
    public const SortField ByFolder = SortField.Folder;

    private const double DragThreshold = 5;

    /// <summary>The most folders the list of Back or Forward shows.</summary>
    private const int HistoryShown = 15;

    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHost _host;
    private readonly FolderWindowState _state;
    private readonly FolderWatcher _watcher = new();
    private readonly PaneHistory _history;
    private readonly ObservableCollection<FileEntryViewModel> _visibleItems = new();

    private readonly Button _backButton = Icons.Button("BackButton", Tr("Back"), Icons.Back);
    private readonly Button _forwardButton = Icons.Button("ForwardButton", Tr("Forward"), Icons.Forward);
    private readonly Button _upButton = Icons.Button("UpButton", Tr("Up"), Icons.Up);
    private readonly Button _jumpButton = Icons.Button("JumpButton", Tr("Go to another folder"), Icons.Jump);
    private JumpPanel? _jump;
    private readonly Button _viewButton = Icons.Button("ViewToggleButton", Tr("Switch between details, icons and list"), Icons.Details);
    private readonly Button _detachButton = Icons.Button("DetachPaneButton", Tr("Detach: this folder returns to its place"), Icons.Detach);
    private readonly Button _closeButton = Icons.Button("ClosePaneButton", Tr("Close this folder"), Icons.Close);
    private readonly Button _subfoldersButton = Icons.Button("SubfoldersButton", Tr("Search subfolders too"), Icons.Subfolders);
    private readonly PaneSearch _search = new(action => Dispatcher.UIThread.Post(action));

    /// <summary>The button is on: what is typed in the filter is looked for in the subfolders as well.</summary>
    private bool _subfolders;

    private GlassWindow? _window;
    private int? _slot;
    private bool _zoomed;
    private int? _paneCount;
    private int _followId;
    private List<FileEntry> _allEntries = new();
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource _iconCts = new();
    private PointerPressedEventArgs? _press;
    private FileEntryViewModel? _selectOnRelease;
    private bool _enterDown;
    private bool _statusShowsOperation;
    private bool _isUpdatingItems;
    private bool _isLoading;
    private bool _reloadRequested;
    private int _navigationId;
    private bool _disposed;
    private double _listColumnWidth = 240;

    public FolderPane(Guid windowId, WorkspaceCoordinator coordinator, WindowHost host)
    {
        InitializeComponent();
        WindowId = windowId;
        _coordinator = coordinator;
        _host = host;
        _state = coordinator.FindWindow(windowId) ?? throw new ArgumentException("Unknown folder window.", nameof(windowId));
        _history = new PaneHistory(_state.Directory);

        BuildTools();
        foreach (var list in new[] { DetailsListView, IconsListView, ListListView })
            SetUpList(list);
        // The list scrolls sideways only, so the wheel turns it that way, as in Explorer.
        ListListView.AddHandler(PointerWheelChangedEvent, OnListWheel, RoutingStrategies.Tunnel);
        ListListView.SizeChanged += (_, _) => SizeListColumns();
        Looks.Changed += MeasureListColumns;
        foreach (var header in ((DockPanel)DetailsHeader.Child!).Children.OfType<Button>())
            header.Click += (_, _) => SortBy((SortField)header.Tag!);

        AddressBox.AddHandler(KeyDownEvent, OnAddressKeyDown, RoutingStrategies.Tunnel);
        AddressBox.GotFocus += (_, _) => ShowCrumbs(false);
        AddressBox.LostFocus += (_, _) =>
        {
            // A click on a suggestion takes the focus from the box first.
            if (!SuggestionList.IsKeyboardFocusWithin)
                ShowAddress();
        };
        AddressBox.TextChanged += (_, _) => SuggestSoon();
        Crumbs.StepClicked += (_, path) => NavigateTo(path);
        Crumbs.EditRequested += (_, _) => EditAddress();
        SuggestionList.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (SuggestionList.SelectedItem is string chosen)
                AcceptSuggestion(chosen, go: true);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        SuggestionList.KeyDown += OnSuggestionKeyDown;
        SuggestionList.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((path, _) => new TextBlock { Text = PathResolver.NameOf(path ?? "") });
        AddHandler(PointerPressedEvent, OnMouseSideButton, RoutingStrategies.Tunnel);
        FilterBox.TextChanged += (_, _) =>
        {
            if (_subfolders)
                RestartSearch();
            else
                ApplyFilterAndSort();
        };
        _search.Changed += () =>
        {
            if (!_disposed)
                ApplyFilterAndSort();
        };
        CloseErrorButton.Click += (_, _) => ErrorBar.IsVisible = false;
        // Before the list, which takes Left, Right and Enter for itself even with Alt held.
        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Tunnel);

        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDropHandler(this, OnDrop);

        _watcher.DirectoryChanged += (_, changed) => Dispatcher.UIThread.Post(() => OnDirectoryChanged(changed));
        ApplyViewMode();
        _ = LoadAsync(preserveFilter: false);
    }

    public Guid WindowId { get; }

    public IReadOnlyList<FileEntryViewModel> VisibleItems => _visibleItems;

    private ListBox ActiveList => _state.ViewMode switch
    {
        PaneViewMode.Icons => IconsListView,
        PaneViewMode.List => ListListView,
        _ => DetailsListView,
    };

    private List<FileEntryViewModel> Selected => ActiveList.SelectedItems!.OfType<FileEntryViewModel>().ToList();

    private void BuildTools()
    {
        _backButton.Click += (_, _) => GoBack();
        _forwardButton.Click += (_, _) => GoForward();
        _backButton.ContextRequested += (_, e) => ShowHistory(e, back: true);
        _forwardButton.ContextRequested += (_, e) => ShowHistory(e, back: false);
        _upButton.Click += (_, _) => GoUp();
        _viewButton.Click += (_, _) => ToggleView();
        _detachButton.Click += (_, _) => _host.DetachMember(WindowId);
        _closeButton.Click += (_, _) => _host.ClosePane(WindowId);
        _jumpButton.Click += (_, _) => ToggleJump();
        NavTools.Children.AddRange([_backButton, _forwardButton, _upButton, _jumpButton]);
        PaneTools.Children.AddRange([_viewButton, _detachButton, _closeButton]);
        _subfoldersButton.Click += (_, _) => ToggleSubfolders();
        SubfoldersSlot.Children.Add(_subfoldersButton);
    }

    private void SetUpList(ListBox list)
    {
        list.ItemsSource = _visibleItems;
        list.SelectionChanged += (_, _) =>
        {
            if (!_isUpdatingItems)
                ReportSelection();
        };
        list.ContainerPrepared += (_, e) => LoadIcon(e.Container.DataContext as FileEntryViewModel ?? _visibleItems.ElementAtOrDefault(e.Index), list);
        list.DoubleTapped += (_, e) =>
        {
            if (EntryAt(e.Source) is { } entry)
                Open(entry);
        };
        list.ContextRequested += OnContextRequested;
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        list.AddHandler(KeyUpEvent, (_, e) => _enterDown &= e.Key != Key.Enter, RoutingStrategies.Tunnel);
        list.LostFocus += (_, _) => _enterDown = false;
        list.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
        list.AddHandler(PointerMovedEvent, OnListPointerMoved, RoutingStrategies.Tunnel);
        list.AddHandler(PointerReleasedEvent, OnListReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>
    /// Tells the pane which window it is in now, and its number if that is a group. <paramref name="zoomed"/> is the number
    /// of panes of the group when this one fills the window alone.
    /// </summary>
    public void SetHost(GlassWindow window, int? slot, int? zoomed = null)
    {
        _window = window;
        _slot = slot;
        _zoomed = zoomed is not null;
        _paneCount = zoomed;
        SlotBadge.IsVisible = _detachButton.IsVisible = _closeButton.IsVisible = slot is not null;
        UpdateBadge();
        ReportSelection();
    }

    /// <summary>
    /// The number of the pane, with the number of all of them while it fills the window, and an arrow to the pane it goes
    /// together with, such as "1/2" or "1 ↔ 2".
    /// </summary>
    internal void UpdateBadge()
    {
        var partner = _slot is null ? null : _host.PartnerSlot(WindowId);
        SlotText.Text = $"{_slot}" + (_paneCount is { } count ? $"/{count}" : "") + (partner is { } other ? $" ↔ {other}" : "");
        var tips = new List<string>();
        if (_paneCount is { } all)
            tips.Add(Tr("Pane {0} of {1} fills the window.", _slot, all));
        if (partner is { } with && _host.LinkOf(WindowId) is { } link)
            tips.Add(Tr("Goes together with pane {0}, from {1} here and {2} there.", with,
                link.First == WindowId ? link.FirstAnchor : link.SecondAnchor, link.First == WindowId ? link.SecondAnchor : link.FirstAnchor));
        ToolTip.SetTip(SlotBadge, tips.Count > 0 ? string.Join("\n", tips) : null);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < 560);
        Classes.Set("tiny", e.NewSize.Width < 420);
        Classes.Set("sliver", e.NewSize.Width < 320);
        Dispatcher.UIThread.Post(ShowEndOfAddress, DispatcherPriority.Background);
    }

    // Navigation

    private enum HistoryStep
    {
        New,
        Back,
        Forward
    }

    private void GoBack() => GoBy(-1);

    private void GoForward() => GoBy(1);

    /// <summary>
    /// Goes <paramref name="by"/> folders back or forward in the history. The place in it moves now, so a second press
    /// while the first folder is still being read goes one further.
    /// </summary>
    private void GoBy(int by)
    {
        if (_history.Step(by) is not { } folder)
            return;
        UpdateNavButtons();
        NavigateTo(folder, by < 0 ? HistoryStep.Back : HistoryStep.Forward);
    }

    /// <summary>A right click on Back or Forward lists the folders that way, the nearest first, to go straight to one.</summary>
    private void ShowHistory(ContextRequestedEventArgs e, bool back)
    {
        e.Handled = true;
        var folders = (back ? _history.Behind : _history.Ahead).Take(HistoryShown).ToList();
        if (folders.Count == 0)
            return;

        // Two folders of one name in the history are told apart by their whole path, in both lists alike.
        var all = _history.Behind.Concat(_history.Ahead).Append(_state.Directory).ToList();
        var menu = new MenuFlyout();
        for (var i = 0; i < folders.Count; i++)
        {
            var folder = folders[i];
            var name = PathResolver.NameOf(folder);
            var same = all.Any(f => !WorkspaceCoordinator.PathsEqual(f, folder) && string.Equals(PathResolver.NameOf(f), name, PathResolver.Comparison));
            // "_" would underline the next letter instead of showing.
            var item = new MenuItem { Name = "HistoryItem", Header = (same ? folder : name).Replace("_", "__") };
            ToolTip.SetTip(item, folder);
            var by = back ? -(i + 1) : i + 1;
            item.Click += (_, _) => GoBy(by);
            menu.Items.Add(item);
        }

        menu.ShowAt(back ? _backButton : _forwardButton);
    }

    /// <summary>
    /// Opens the panel for going to another folder over this pane's list, or closes it. It belongs to this pane: going to
    /// an open pane only brings that one forward, and only a folder chosen by name takes this pane anywhere.
    /// </summary>
    private void ToggleJump()
    {
        if (_jump is { IsOpen: true })
        {
            _jump.IsOpen = false;
            return;
        }

        var host = (Panel)DetailsListView.Parent!;
        var panel = new JumpPanel(
            _state.Directory,
            _coordinator.ShowHiddenFiles,
            _host.OpenPanes(WindowId).Select(p => new JumpPanel.OpenPane(p.Id, p.Directory)).ToList(),
            FolderTree.Visited(_history.Behind, _history.Ahead, _state.Directory),
            _host.GoToPane,
            async folder =>
            {
                await NavigateAsync(folder, HistoryStep.New);
                return WorkspaceCoordinator.PathsEqual(_state.Directory, folder);
            })
        {
            // Over the top left of this pane's own list.
            PlacementTarget = host,
            Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
            HorizontalOffset = 6,
            VerticalOffset = 6,
        };
        panel.Closed += (_, _) =>
        {
            host.Children.Remove(panel);
            if (_jump == panel)
                _jump = null;
            if (!_disposed && _window?.IsActive == true)
                FocusList();
        };
        host.Children.Add(panel);
        _jump = panel;
        panel.IsOpen = true;
    }

    /// <summary>Puts the keyboard in the list, on the chosen row if there is one.</summary>
    internal void FocusList()
    {
        var list = ActiveList;
        (Selected is [var first, ..] && list.ContainerFromItem(first) is { } row ? row : (Control)list).Focus();
    }

    /// <summary>One level up, with the folder just left chosen and in view, as in Explorer.</summary>
    private void GoUp()
    {
        if (PathResolver.ParentOf(_state.Directory) is { } parent)
        {
            var left = _state.Directory;
            Run(() => NavigateAsync(parent, HistoryStep.New, choose: left));
        }
    }

    public void NavigateTo(string directory) => NavigateTo(directory, HistoryStep.New);

    private void NavigateTo(string directory, HistoryStep step) => Run(() => NavigateAsync(directory, step));

    /// <summary>
    /// Goes to <paramref name="directory"/>. A pane linked to this one goes along when the user did this, not when this
    /// pane is only following, so the two never send each other back and forth. <paramref name="choose"/> is chosen once
    /// the folder is listed, unless the user went somewhere else meanwhile.
    /// </summary>
    private async Task NavigateAsync(string directory, HistoryStep step, bool byUser = true, string? choose = null)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var normalized = WorkspaceCoordinator.NormalizeDirectory(directory);
        var navigation = ++_navigationId;

        // An unreachable network path can take many seconds to answer, so never ask on the UI thread.
        var check = Task.Run(() => PathResolver.IsThisPc(normalized) || Directory.Exists(normalized));
        if (await Task.WhenAny(check, Task.Delay(300)) != check && navigation == _navigationId && !_disposed)
            ReportStatus(Tr("Opening {0}...", normalized));
        var exists = await check;

        // The user went somewhere else, or closed the pane, while this was pending.
        if (navigation != _navigationId || _disposed)
            return;

        if (!exists)
        {
            // Drop the dead entry, otherwise Back and Forward would stay stuck on it.
            _history.NotThere(stepped: step != HistoryStep.New);
            UpdateNavButtons();
            ShowAddress();
            ReportError(Tr("Directory not found: {0}", normalized));
            return;
        }

        _history.Reached(normalized, stepped: step != HistoryStep.New);
        ErrorBar.IsVisible = false;
        var hadFocus = ActiveList.IsKeyboardFocusWithin || AddressBox.IsKeyboardFocusWithin;
        _coordinator.NavigateWindow(WindowId, normalized);
        _host.OnNavigated(WindowId);
        // Back and Forward go along too: the other pane goes to where this one is now, not back in its own history,
        // which may hold other steps after a folder that it lacked.
        var follow = byUser ? _host.FollowAsync(WindowId, normalized) : null;
        await LoadAsync(preserveFilter: false);
        if (choose is not null && navigation == _navigationId && !_disposed &&
            _visibleItems.FirstOrDefault(vm => WorkspaceCoordinator.PathsEqual(vm.FullPath, choose)) is { } chosen)
            Select(chosen.FullPath);
        // The focused row is gone; without this the keyboard would stop working in the list.
        else if (hadFocus && !_disposed)
            ActiveList.Focus();
        // Last, so that the listing of either pane does not write over it.
        if (follow is not null && await follow is { } note && navigation == _navigationId && !_disposed)
            ReportStatus(note);
    }

    /// <summary>
    /// Goes where the linked pane leads, when that folder is there. What to tell when it is not, or null. A later lead
    /// wins over one whose folder is still being looked for.
    /// </summary>
    internal async Task<string?> FollowAsync(string target)
    {
        var id = ++_followId;
        if (WorkspaceCoordinator.PathsEqual(_state.Directory, target))
            return null;
        var exists = await Task.Run(() => Directory.Exists(target));
        if (id != _followId || _disposed)
            return null;
        if (!exists)
            return Tr("Pane {0} stays: {1} is not there.", _slot, target);
        await NavigateAsync(target, HistoryStep.New, byUser: false);
        return null;
    }

    private void UpdateNavButtons()
    {
        _backButton.IsEnabled = _history.CanGoBack;
        _forwardButton.IsEnabled = _history.CanGoForward;
        _upButton.IsEnabled = PathResolver.ParentOf(_state.Directory) is not null;
    }

    private void ShowAddress()
    {
        _suggestCts?.Cancel();
        SuggestionPopup.IsOpen = false;
        AddressBox.Text = PathResolver.IsThisPc(_state.Directory) ? PathResolver.ThisPcName : _state.Directory;
        ShowCrumbs(!AddressBox.IsKeyboardFocusWithin);
        Dispatcher.UIThread.Post(ShowEndOfAddress, DispatcherPriority.Background);
    }

    private void ShowCrumbs(bool show)
    {
        if (show)
            Crumbs.Show(_state.Directory);
        Crumbs.IsVisible = show;
        AddressBox.Classes.Set("crumbs", show);
    }

    /// <summary>Lets the user type a path, with all of the current one chosen, as Ctrl+L does in Explorer.</summary>
    private void EditAddress()
    {
        ShowCrumbs(false);
        AddressBox.Focus();
        AddressBox.SelectAll();
    }

    // Suggestions while typing a path

    private CancellationTokenSource? _suggestCts;

    private void SuggestSoon()
    {
        if (!AddressBox.IsKeyboardFocusWithin)
            return;
        _suggestCts?.Cancel();
        var cts = _suggestCts = new CancellationTokenSource();
        var text = AddressBox.Text ?? string.Empty;
        var current = _state.Directory;
        var showHidden = _coordinator.ShowHiddenFiles;
        _ = Task.Run(async () =>
        {
            await Task.Delay(120, cts.Token);
            return Suggestions(text, current, showHidden, cts.Token);
        }, cts.Token).ContinueWith(found =>
        {
            if (cts.IsCancellationRequested || found.IsFaulted || found.IsCanceled || !AddressBox.IsKeyboardFocusWithin)
                return;
            SuggestionList.ItemsSource = found.Result;
            SuggestionPopup.IsOpen = found.Result.Count > 0;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>The folders that start with what was typed after the last separator, at most a dozen.</summary>
    internal static List<string> Suggestions(string typed, string current, bool showHidden, CancellationToken ct)
    {
        if (typed.Length == 0 || PathResolver.IsThisPc(typed))
            return [];
        var full = PathResolver.ToAbsolute(typed, current);
        var endsInSeparator = typed.EndsWith(Path.DirectorySeparatorChar) || typed.EndsWith(Path.AltDirectorySeparatorChar);
        var parent = endsInSeparator ? full : Path.GetDirectoryName(full);
        var start = endsInSeparator ? string.Empty : Path.GetFileName(full);
        if (string.IsNullOrEmpty(parent))
            return [];
        try
        {
            return new DirectoryInfo(parent).EnumerateDirectories()
                .TakeWhile(_ => !ct.IsCancellationRequested)
                .Where(d => d.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase) && (showHidden || !d.Attributes.HasFlag(FileAttributes.Hidden)))
                .Select(d => d.FullName)
                .Where(path => !PathResolver.Comparer.Equals(path, full))
                .Order(NameOrder.Instance)
                .Take(12)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return [];
        }
    }

    private void AcceptSuggestion(string path, bool go)
    {
        SuggestionPopup.IsOpen = false;
        if (go)
        {
            NavigateTo(path);
            ActiveList.Focus();
            return;
        }

        // Completed, ready for the next part.
        AddressBox.Text = path + Path.DirectorySeparatorChar;
        AddressBox.Focus();
        AddressBox.CaretIndex = AddressBox.Text.Length;
    }

    private void OnSuggestionKeyDown(object? sender, KeyEventArgs e)
    {
        if (SuggestionList.SelectedItem is not string chosen)
            return;
        switch (e.Key)
        {
            case Key.Enter:
                AcceptSuggestion(chosen, go: true);
                break;
            case Key.Tab:
                AcceptSuggestion(chosen, go: false);
                break;
            case Key.Escape:
                SuggestionPopup.IsOpen = false;
                AddressBox.Focus();
                break;
            case Key.Up when SuggestionList.SelectedIndex == 0:
                AddressBox.Focus();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>The side buttons of a mouse go back and forward, as in Explorer.</summary>
    private void OnMouseSideButton(object? sender, PointerPressedEventArgs e)
    {
        var button = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (button == PointerUpdateKind.XButton1Pressed)
            GoBack();
        else if (button == PointerUpdateKind.XButton2Pressed)
            GoForward();
        else
            return;
        e.Handled = true;
    }

    /// <summary>In a narrow pane the end of the path says more than its beginning.</summary>
    private void ShowEndOfAddress()
    {
        if (!AddressBox.IsKeyboardFocusWithin && AddressBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } text)
            text.Offset = new Vector(text.Extent.Width, 0);
    }

    private void OnAddressKeyDown(object? sender, KeyEventArgs e)
    {
        var suggestions = SuggestionPopup.IsOpen ? SuggestionList.ItemsSource as List<string> : null;
        switch (e.Key)
        {
            case Key.Enter:
                NavigateTo(PathResolver.ToAbsolute(AddressBox.Text ?? string.Empty, _state.Directory));
                ActiveList.Focus();
                break;
            case Key.Tab when e.KeyModifiers == KeyModifiers.None && suggestions is [var first, ..]:
                AcceptSuggestion(first, go: false);
                break;
            case Key.Down when suggestions is { Count: > 0 }:
                SuggestionList.SelectedIndex = 0;
                (SuggestionList.ContainerFromIndex(0) as Control ?? SuggestionList).Focus();
                break;
            case Key.Escape:
                // The first Escape closes the suggestions, the next one gives up typing.
                if (SuggestionPopup.IsOpen)
                {
                    SuggestionPopup.IsOpen = false;
                }
                else
                {
                    ShowAddress();
                    ActiveList.Focus();
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // Loading

    private void OnDirectoryChanged(string changed)
    {
        if (_disposed || !WorkspaceCoordinator.PathsEqual(_state.Directory, changed))
            return;

        // Restarting a load on every change would keep a slow folder from ever finishing.
        if (_isLoading)
            _reloadRequested = true;
        else
            _ = LoadAsync(preserveFilter: true, keepOperationStatus: true);
    }

    /// <summary>
    /// F5, and after FoldCall itself changed files. A search is made again too, because only the open folder is watched:
    /// a change that another program makes in a subfolder shows after this.
    /// </summary>
    private async Task RefreshAsync()
    {
        await LoadAsync(preserveFilter: true);
        if (_search.IsOn)
            RestartSearch();
    }

    private async Task LoadAsync(bool preserveFilter, bool keepOperationStatus = false)
    {
        if (_disposed)
            return;

        _loadCts?.Cancel();
        var loadCts = _loadCts = new CancellationTokenSource();
        var ct = loadCts.Token;
        var directory = _state.Directory;
        _isLoading = true;
        _reloadRequested = false;

        // A refresh in the background must not replace what the user is typing.
        if (!preserveFilter || !AddressBox.IsKeyboardFocusWithin)
            ShowAddress();
        if (!preserveFilter)
        {
            // Another folder: the search was of the one before.
            _subfolders = false;
            _search.Stop();
            FilterBox.Text = string.Empty;
        }

        UpdateSubfoldersButton();
        UpdateNavButtons();

        try
        {
            var result = await Task.Run(() =>
            {
                // Watch first, so a change made during enumeration is not missed.
                _watcher.Watch(PathResolver.IsThisPc(directory) ? null : directory, ct);
                return FileOperationService.EnumerateDirectoryAsync(directory, ct);
            }, ct);
            if (ct.IsCancellationRequested || _disposed)
                return;

            _allEntries = result.Entries.ToList();
            if (string.IsNullOrEmpty(result.ErrorMessage))
            {
                ApplyFilterAndSort(keepOperationStatus);
                return;
            }

            _visibleItems.Clear();
            ShowEmptyText(result.ErrorMessage);
            SetStatus(result.ErrorMessage, isOperation: false);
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
                    _ = LoadAsync(preserveFilter: true, keepOperationStatus: true);
            }
        }
    }

    /// <summary>Hidden items are shown or not, now.</summary>
    public void OnShowHiddenChanged()
    {
        if (_search.IsOn)
            RestartSearch();
        else
            ApplyFilterAndSort();
    }

    private void ApplyFilterAndSort() => ApplyFilterAndSort(keepOperationStatus: false);

    private void ApplyFilterAndSort(bool keepOperationStatus)
    {
        // What a search found already matches; the filter is for the open folder.
        var found = _search.IsOn;
        var sorted = FileOperationService.FilterAndSort(
            found ? _search.Found : _allEntries, found ? null : FilterBox.Text, _state.SortField, _state.SortAscending, _coordinator.ShowHiddenFiles);
        FolderHeader.IsVisible = found;
        UpdateVisibleItems(sorted);
        MeasureListColumns();
        if (_visibleItems.Count > 0)
            EmptyText.IsVisible = false;
        else if (found)
            ShowEmptyText(_search.IsSearching ? Tr("Searching...") : Tr("No matching items."));
        else
            ShowEmptyText(string.IsNullOrWhiteSpace(FilterBox.Text) ? Tr("This folder is empty.") : Tr("No matching items."));

        if (!(keepOperationStatus && _statusShowsOperation))
            ReportSelection();
        ReloadIcons();
    }

    // Search in the subfolders

    private void ToggleSubfolders()
    {
        if (InThisPc())
            return;
        _subfolders = !_subfolders;
        UpdateSubfoldersButton();
        if (_subfolders || _search.IsOn)
            RestartSearch();
    }

    private void RestartSearch() => _search.Restart(_state.Directory, FilterBox.Text, _coordinator.ShowHiddenFiles, _subfolders);

    private void UpdateSubfoldersButton()
    {
        _subfoldersButton.Classes.Set("on", _subfolders);
        _subfoldersButton.IsEnabled = !InThisPc();
        ToolTip.SetTip(_subfoldersButton, InThisPc()
            ? Tr("Open a folder to search in it and its subfolders.")
            : _subfolders ? Tr("Searching subfolders too: click to search only this folder") : Tr("Search subfolders too"));
    }

    /// <summary>What the search has found so far, or how it went.</summary>
    private string SearchStatus()
    {
        var count = _search.Found.Count;
        if (_search.Summary is not { } summary)
            return Tr("Searching... {0} found", count);

        var text = summary.Truncated
            ? Tr("Stopped at {0} results; type more to narrow it down.", count)
            : Tr("{0} found in {1} folders", count, summary.FoldersSearched);
        if (summary.Unreadable > 0)
            text += " " + Tr("{0} folders could not be read, such as {1}.", summary.Unreadable, summary.FirstUnreadable ?? "");
        return text;
    }

    /// <summary>Goes to the folder that a found item is in, with the item selected.</summary>
    private async Task LocateAsync()
    {
        if (Selected is not [{ IsFound: true } found] || Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(found.FullPath)) is not { } folder)
            return;
        await NavigateAsync(folder, HistoryStep.New);
        Select(found.FullPath);
    }

    private void ShowEmptyText(string text)
    {
        EmptyText.Text = text;
        EmptyText.IsVisible = true;
    }

    private void UpdateVisibleItems(IReadOnlyList<FileEntry> entries)
    {
        var reusable = _visibleItems.ToDictionary(vm => vm.FullPath, StringComparer.Ordinal);
        var desired = new List<FileEntryViewModel>(entries.Count);
        foreach (var entry in entries)
        {
            if (reusable.Remove(entry.FullPath, out var vm) && vm.IsDirectory == entry.IsDirectory)
                vm.Update(entry);
            else
                vm = new FileEntryViewModel(entry);
            desired.Add(vm);
        }

        var list = ActiveList;
        var selected = Selected;
        var hadFocus = list.IsKeyboardFocusWithin;
        _isUpdatingItems = true;
        try
        {
            ListReconciler.Reconcile(_visibleItems, desired);

            // Rows that had to move were removed and inserted again, which drops their selection.
            if (selected.Count > 0)
            {
                var present = desired.ToHashSet();
                present.ExceptWith(Selected);
                foreach (var vm in selected.Where(present.Contains))
                    list.SelectedItems!.Add(vm);
            }
        }
        finally
        {
            _isUpdatingItems = false;
        }

        // The focus goes away with the row that had it, and then no key would reach the list any more.
        if (hadFocus && !list.IsKeyboardFocusWithin)
        {
            list.UpdateLayout();
            (Selected is [var first, ..] && list.ContainerFromItem(first) is { } row ? row : (Control)list).Focus();
        }
    }

    private void ReloadIcons()
    {
        _iconCts.Cancel();
        _iconCts = new CancellationTokenSource();
        var list = ActiveList;
        foreach (var container in list.GetRealizedContainers())
            LoadIcon(container.DataContext as FileEntryViewModel, list);
    }

    /// <summary>Only rows that are on screen ask for their icon.</summary>
    private async void LoadIcon(FileEntryViewModel? vm, ListBox list)
    {
        if (vm is null || _disposed || list != ActiveList)
            return;

        var thumbnail = list == IconsListView;
        var size = (int)((thumbnail ? 72 : 18) * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1));
        var ct = _iconCts.Token;
        try
        {
            if (await IconCache.GetAsync(vm.Entry, size, thumbnail, ct) is { } icon && !ct.IsCancellationRequested)
                vm.Icon = icon;
        }
        catch (OperationCanceledException)
        {
        }
    }

    // View

    /// <summary>Measure the full names, including extensions, without creating off-screen rows.</summary>
    private void MeasureListColumns()
    {
        if (!ListListView.IsVisible || _disposed)
            return;

        var text = new TextBlock
        {
            FontSize = (double)this.FindResource("BaseFontSize")!,
            FontFamily = (FontFamily)this.FindResource("NameFont")!
        };
        var width = 240d;
        foreach (var item in _visibleItems)
        {
            text.Text = item.Name;
            text.Measure(Size.Infinity);
            // The icon and its gap, row padding, margin and border also need room.
            width = Math.Max(width, Math.Ceiling(text.DesiredSize.Width) + 44);
        }

        _listColumnWidth = width;
        SizeListColumns();
    }

    private void SizeListColumns()
    {
        if (!ListListView.IsVisible || _disposed || ListListView.ItemsPanelRoot is not VirtualizingWrapPanel panel)
            return;

        var available = ListListView.Bounds.Width - ListListView.BorderThickness.Left - ListListView.BorderThickness.Right
            - ListListView.Padding.Left - ListListView.Padding.Right;
        if (available > 0)
            panel.TileSize = new Size(Math.Min(_listColumnWidth, available), panel.TileSize.Height);
    }

    private void OnListWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0 || ListListView.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is not { } scroller)
            return;
        // A column for each notch.
        var column = ListListView.ItemsPanelRoot is VirtualizingWrapPanel panel ? panel.TileSize.Width : 240;
        scroller.Offset = new Vector(Math.Clamp(scroller.Offset.X - e.Delta.Y * column, 0, Math.Max(0, scroller.Extent.Width - scroller.Viewport.Width)), scroller.Offset.Y);
        e.Handled = true;
    }

    private void ApplyViewMode()
    {
        var mode = _state.ViewMode;
        DetailsHeader.IsVisible = DetailsListView.IsVisible = mode == PaneViewMode.Details;
        IconsListView.IsVisible = mode == PaneViewMode.Icons;
        ListListView.IsVisible = mode == PaneViewMode.List;
        MeasureListColumns();
        // The button shows what a click brings.
        ((Avalonia.Controls.Shapes.Path)_viewButton.Content!).Data = NextView(mode) switch
        {
            PaneViewMode.Icons => Icons.Tiles,
            PaneViewMode.List => Icons.List,
            _ => Icons.Details,
        };
    }

    /// <summary>Details, then icons, then list, and again details.</summary>
    private static PaneViewMode NextView(PaneViewMode mode) => mode switch
    {
        PaneViewMode.Details => PaneViewMode.Icons,
        PaneViewMode.Icons => PaneViewMode.List,
        _ => PaneViewMode.Details,
    };

    private void ToggleView()
    {
        var selected = Selected;
        ActiveList.SelectedItems!.Clear();
        _state.ViewMode = NextView(_state.ViewMode);
        ApplyViewMode();
        foreach (var vm in selected)
            ActiveList.SelectedItems!.Add(vm);
        ReloadIcons();
        _host.SaveState();
    }

    private void SortBy(SortField field)
    {
        _state.SortAscending = _state.SortField != field || !_state.SortAscending;
        _state.SortField = field;
        ApplyFilterAndSort();
        _host.SaveState();
    }

    // Mouse: a press on a selected row keeps the whole selection, so it can be dragged.

    private static FileEntryViewModel? EntryAt(object? source) => (source as StyledElement)?.DataContext as FileEntryViewModel;

    private void OnListPressed(object? sender, PointerPressedEventArgs e)
    {
        _press = null;
        _selectOnRelease = null;
        if (EntryAt(e.Source) is not { } entry || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _press = e;
        var list = (ListBox)sender!;
        if (e.KeyModifiers != KeyModifiers.None || list.SelectedItems!.Count < 2 || !list.SelectedItems.Contains(entry))
            return;

        _selectOnRelease = entry;
        list.ContainerFromItem(entry)?.Focus();
        e.Handled = true;
    }

    private void OnListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press)
            return;

        var distance = e.GetPosition(this) - press.GetPosition(this);
        if (Math.Abs(distance.X) < DragThreshold && Math.Abs(distance.Y) < DragThreshold)
            return;

        _press = null;
        _selectOnRelease = null;
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (paths.Count > 0 && TopLevel.GetTopLevel(this) is { } top)
            Run(() => FileTransfer.DragAsync(top, press, paths));
    }

    private void OnListReleased(object? sender, PointerReleasedEventArgs e)
    {
        _press = null;
        if (_selectOnRelease is { } entry)
            ((ListBox)sender!).SelectedItem = entry;
        _selectOnRelease = null;
    }

    private void Open(FileEntryViewModel entry)
    {
        if (entry.IsDirectory)
            NavigateTo(entry.FullPath);
        else
            Run(() => ReportFailureAsync(() => FileOperationService.OpenDefault(entry.FullPath, out var error) ? null : error));
    }

    private async Task ReportFailureAsync(Func<string?> action)
    {
        if (await Task.Run(action) is { } error)
            ReportError(error);
    }

    // Keyboard

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
            return;

        e.Handled = true;
        // Holding the key must not open the file again and again.
        if (!_enterDown && ActiveList.SelectedItem is FileEntryViewModel entry)
            Open(entry);
        _enterDown = true;
    }

    /// <summary>The keys of the table in the settings (<see cref="KeyTable"/>), and Alt with a number.</summary>
    private void OnPaneKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || KeyBox.ShortcutOf(e) is not { } key)
            return;
        // Typing goes into the box; only searching the subfolders may be switched from the filter.
        if (e.Source is TextBox box && !(box == FilterBox && _host.Keys.ActionAt(key) == KeyTable.Subfolders))
            return;
        if (SendToPaneKey(key))
        {
            e.Handled = true;
            return;
        }

        Func<Task>? action = _host.Keys.ActionAt(key) switch
        {
            KeyTable.Refresh => RefreshAsync,
            KeyTable.Rename => RenameSelectedAsync,
            KeyTable.Delete => DeleteSelectedAsync,
            KeyTable.Copy => () => CopySelectedAsync(cut: false),
            KeyTable.Cut => () => CopySelectedAsync(cut: true),
            KeyTable.Paste => PasteAsync,
            KeyTable.PasteInto => PasteIntoAsync,
            KeyTable.SelectAll => SelectAllAsync,
            KeyTable.Undo => UndoAsync,
            KeyTable.NewFolder => CreateFolderAsync,
            KeyTable.Reopen => ReopenClosedAsync,
            KeyTable.Properties => ShowPropertiesAsync,
            KeyTable.Address => Now(EditAddress),
            KeyTable.Filter => Now(() =>
            {
                FilterBox.Focus();
                FilterBox.SelectAll();
            }),
            KeyTable.Subfolders => Now(ToggleSubfolders),
            KeyTable.Locate => LocateAsync,
            KeyTable.Back => Now(GoBack),
            KeyTable.Forward => Now(GoForward),
            KeyTable.Up => Now(GoUp),
            KeyTable.Jump => Now(ToggleJump),
            KeyTable.Compare => Now(Compare),
            KeyTable.Zoom => Now(ToggleZoom),
            KeyTable.Link => Now(ToggleLink),
            _ => null
        };
        if (action is null)
            return;
        e.Handled = true;
        Run(action);

        static Func<Task> Now(Action act) => () =>
        {
            act();
            return Task.CompletedTask;
        };
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var list = (ListBox)sender!;
        var byPointer = e.TryGetPosition(list, out var point);
        if (EntryAt(e.Source) is { } clicked)
        {
            if (!list.SelectedItems!.Contains(clicked))
                list.SelectedItem = clicked;
        }
        else if (byPointer)
        {
            // As in Explorer, the empty space stands for the folder itself.
            list.SelectedItems!.Clear();
        }

        e.Handled = true;
        _menuPoint = byPointer ? list.PointToScreen(point) : MenuPointForKeyboard(list);
        // Shift and a right click open Windows' own menu at once, as in Explorer.
        if (OperatingSystem.IsWindows() && byPointer && ShellMenu.ShiftHeld)
            ShowWindowsMenu(extended: true);
        else
            BuildMenu().ShowAt(list, showAtPointer: byPointer);
    }

    private PixelPoint _menuPoint;

    private PixelPoint MenuPointForKeyboard(ListBox list)
    {
        var row = list.SelectedItem is { } item ? list.ContainerFromItem(item) : null;
        return row is not null ? row.PointToScreen(new Point(24, row.Bounds.Height / 2)) : list.PointToScreen(new Point(24, 24));
    }

    /// <summary>The menu of Windows, with what other programs add to it: Open with, Send to, 7-Zip, Git and the rest.</summary>
    private void ShowWindowsMenu(bool extended)
    {
        if (!OperatingSystem.IsWindows() || _window is null)
            return;

        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (MenuFolder(paths) is not { } folder)
            return;
        Action? rename = paths.Count > 0 ? () => Run(RenameSelectedAsync) : null;
        if (!ShellMenu.Show(_window.Handle, paths, folder, _menuPoint.X, _menuPoint.Y, extended, rename, out var error) || error is not null)
            ReportError(error ?? Tr("Windows has no menu for this."));
    }

    private Task ShowPropertiesAsync()
    {
        if (!OperatingSystem.IsWindows() || _window is null)
            return Task.CompletedTask;
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (MenuFolder(paths) is not { } folder)
            return Task.CompletedTask;
        if (ShellMenu.Properties(_window.Handle, paths, folder, out var error))
            ReportStatus(Tr("Properties of {0}.", (paths.Count == 1 ? PathResolver.NameOf(paths[0]) : paths.Count == 0 ? PathResolver.NameOf(_state.Directory) : UndoHistory.Items(paths.Count))));
        else
            ReportError(error ?? Tr("Windows cannot show the properties."));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The folder that Windows is asked about: the one the items are in. Found items can be in several, and Windows' menu
    /// takes the items of one folder only, so it is refused rather than given the wrong one.
    /// </summary>
    private string? MenuFolder(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || InThisPc())
            return _state.Directory;
        var folders = paths.Select(p => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p)) ?? p).Distinct(PathResolver.Comparer).ToList();
        if (folders is [var folder])
            return folder;
        ReportError(Tr("Windows' menu works on items of one folder. Select items that are in the same folder."));
        return null;
    }

    private MenuFlyout BuildMenu()
    {
        var selected = Selected;
        var command = OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl";
        var manager = OperatingSystem.IsWindows() ? "Explorer" : OperatingSystem.IsMacOS() ? "Finder" : "File Manager";
        var menu = new MenuFlyout();

        void Add(string text, string? keys, Func<Task> action)
        {
            var item = new MenuItem { Header = text, InputGesture = null };
            if (keys is not null)
                item.Header = $"{text} ({keys})";
            item.Click += (_, _) => Run(action);
            menu.Items.Add(item);
        }

        if (selected.Count == 1)
        {
            Add(Tr("Open"), null, () =>
            {
                Open(selected[0]);
                return Task.CompletedTask;
            });
        }

        if (selected is [{ IsFound: true }])
            Add(Tr("Open the folder it is in"), $"{command}+Enter", LocateAsync);
        Add(Tr("Open in {0}", manager), null, ShowInFileManagerAsync);
        menu.Items.Add(new Separator());
        if (selected.Count > 0)
        {
            Add(Tr("Copy"), $"{command}+C", () => CopySelectedAsync(cut: false));
            if (!InThisPc())
            {
                Add(Tr("Cut"), $"{command}+X", () => CopySelectedAsync(cut: true));
                Add(Tr("Add to the collection"), null, Now(AddToCollection));
            }
        }

        if (!InThisPc())
        {
            Add(Tr("Paste"), $"{command}+V", PasteAsync);
            if (!OperatingSystem.IsWindows() || ShellInterop.ClipboardHasTextOrPicture())
                Add(Tr("Paste as a file..."), null, PasteAsFileAsync);
            // Into the one folder chosen, without opening it; Ctrl+V still pastes into the folder shown here.
            if (selected is [{ IsDirectory: true } folder] && (!OperatingSystem.IsWindows() || ShellInterop.ClipboardHasFiles()))
                Add(Tr("Paste into '{0}'", folder.Name), KeyText(KeyTable.PasteInto), PasteIntoAsync);
            if (_host.Collection.Count > 0)
                Add(Tr("Copy the collection here ({0})...", _host.Collection.Count), null, CopyCollectionHereAsync);
        }
        if (_host.History.Latest is { } latest)
            Add(Tr("Undo {0}", latest.Description), $"{command}+Z", UndoAsync);
        if (selected.Count > 0 && !InThisPc())
        {
            Add(Tr("Rename"), "F2", RenameSelectedAsync);
            Add(Tr("Put into a new folder..."), null, PutIntoNewFolderAsync);
        }
        if (selected.Count > 0)
        {
            if (!InThisPc())
                Add(Tr(OperatingSystem.IsWindows() ? "Delete to Recycle Bin" : "Move to Trash"), "Del", DeleteSelectedAsync);
            Add(Tr("Copy Path"), null, CopyPathsAsync);
            if (OperatingSystem.IsWindows() && selected.Count == 1 && !InThisPc())
                Add(Tr("Who is using this?"), null, ShowUsersAsync);
            // It says what it will copy: the names, or for items found below, their way from the folder searched.
            if (!InThisPc())
            {
                var relative = FileOperationService.NamesNeedFolders(selected.Select(vm => vm.Entry));
                Add(Tr(relative ? "Copy Relative Path" : "Copy Name"), null, CopyNamesAsync);
            }
        }

        if (_slot is not null)
        {
            menu.Items.Add(new Separator());
            var others = OtherPanes();
            var compareKey = others.Count == 1 ? KeyText(KeyTable.Compare) : null;
            foreach (var (number, folder) in others)
                Add(Tr("Compare with pane {0} ({1})", number, PathResolver.NameOf(folder)), compareKey, Now(() => CompareWith(number)));
            // What is inside, by a program made for it, only where the user has it.
            if (OperatingSystem.IsWindows() && !InThisPc() && others.Count > 0 && WinMerge.Find() is { } winMerge)
            {
                foreach (var (number, folder) in others.Where(o => !PathResolver.IsThisPc(o.Folder)))
                {
                    var (left, right, files) = ContentsPair(number, folder);
                    var text = files
                        ? Tr("Compare '{0}' with '{1}' of pane {2} in WinMerge", PathResolver.NameOf(left), PathResolver.NameOf(right), number)
                        : Tr("Compare the contents with pane {0} ({1}) in WinMerge", number, PathResolver.NameOf(folder));
                    Add(text, null, Now(() =>
                    {
                        if (WinMerge.Start(winMerge, left, right, folders: !files) is { } problem)
                            ReportError(problem, Tr("WinMerge did not start"));
                    }));
                }
            }
            Add(_zoomed ? Tr("Show all panes") : Tr("Fill the window with this pane"), KeyText(KeyTable.Zoom), Now(ToggleZoom));
            if (_host.PartnerSlot(WindowId) is { } partner)
            {
                Add(Tr("Stop going together with pane {0}", partner), KeyText(KeyTable.Link), Now(ToggleLink));
            }
            else
            {
                var linkKey = others.Count == 1 ? KeyText(KeyTable.Link) : null;
                foreach (var (number, folder) in others)
                    Add(Tr("Go together with pane {0} ({1})", number, PathResolver.NameOf(folder)), linkKey, Now(() => LinkWith(number)));
            }
        }

        menu.Items.Add(new Separator());
        if (!InThisPc())
            Add(Tr("New Folder"), $"{command}+Shift+N", CreateFolderAsync);
        Add(Tr("Go to Folder..."), null, ChooseFolderAsync);
        Add(Tr("Refresh"), "F5", RefreshAsync);
        if (OperatingSystem.IsWindows())
        {
            menu.Items.Add(new Separator());
            Add(Tr("Properties"), "Alt+Enter", ShowPropertiesAsync);
            // Shown after this menu has closed, so that the two never stand on each other.
            Add(Tr("Show more options"), Tr("Shift+right click"), () =>
            {
                Dispatcher.UIThread.Post(() => ShowWindowsMenu(extended: false), DispatcherPriority.Background);
                return Task.CompletedTask;
            });
        }

        return menu;

        static Func<Task> Now(Action act) => () =>
        {
            act();
            return Task.CompletedTask;
        };
    }

    /// <summary>The first key the user has for this, as the menu shows it.</summary>
    private string? KeyText(string action) => _host.Keys.KeysOf(action) is [var key, ..] ? key.ToString() : null;

    /// <summary>
    /// What WinMerge compares with pane <paramref name="number"/>: the one file chosen on each side, or else the two open
    /// folders.
    /// </summary>
    private (string Left, string Right, bool Files) ContentsPair(int number, string folder)
    {
        var group = _state.GroupId is { } id ? _coordinator.FindGroup(id) : null;
        var other = group is not null && number <= group.MemberIds.Count ? _host.PaneFor(group.MemberIds[number - 1]) : null;
        return Selected is [{ IsDirectory: false } mine] && other?.Selected is [{ IsDirectory: false } theirs]
            ? (mine.FullPath, theirs.FullPath, true)
            : (_state.Directory, folder, false);
    }

    // The panes of a group together

    /// <summary>The number and folder of every other pane of the group this pane is in.</summary>
    private List<(int Number, string Folder)> OtherPanes()
    {
        if (_state.GroupId is not { } id || _coordinator.FindGroup(id) is not { } group)
            return [];
        return group.MemberIds
            .Select((member, i) => (Number: i + 1, Id: member))
            .Where(m => m.Id != WindowId && _coordinator.FindWindow(m.Id) is not null)
            .Select(m => (m.Number, _coordinator.FindWindow(m.Id)!.Directory))
            .ToList();
    }

    private void ToggleZoom()
    {
        if (!_host.ToggleZoom(WindowId))
        {
            ReportStatus(Tr("Only a pane of a group can fill the window."));
            return;
        }

        // The pane was taken out of the window and put back, which takes the keyboard away from it.
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
                return;
            ActiveList.UpdateLayout();
            (Selected is [var first, ..] && ActiveList.ContainerFromItem(first) is { } row ? row : (Control)ActiveList).Focus();
        }, DispatcherPriority.Background);
        if (!_zoomed)
            ReportStatus(Tr("All panes are shown again."));
        else if (KeyText(KeyTable.Zoom) is { } key)
            ReportStatus(Tr("Pane {0} fills the window; {1} shows all panes again.", _slot, key));
        else
            ReportStatus(Tr("Pane {0} fills the window; its menu shows all panes again.", _slot));
    }

    /// <summary>Compares with the other pane, or lets the user choose one when the group has more.</summary>
    private void Compare() => WithOtherPane(
        Tr("Bind another folder here to compare with it."), (number, folder) => Tr("Compare with pane {0} ({1})", number, folder), CompareWith);

    /// <summary>Does this with the other pane of the group, or lets the user choose one when the group has more.</summary>
    private void WithOtherPane(string none, Func<int, string, string> label, Action<int> act)
    {
        var others = OtherPanes();
        if (others is [])
        {
            ReportStatus(none);
            return;
        }

        if (others is [var only])
        {
            act(only.Number);
            return;
        }

        var menu = new MenuFlyout();
        foreach (var (number, folder) in others)
        {
            var item = new MenuItem { Header = label(number, PathResolver.NameOf(folder)) };
            item.Click += (_, _) => act(number);
            menu.Items.Add(item);
        }

        menu.ShowAt((ActiveList.SelectedItem is { } selected ? ActiveList.ContainerFromItem(selected) : null) ?? (Control)ActiveList);
    }

    /// <summary>Links this pane with another of the group, or ends the link it has.</summary>
    private void ToggleLink()
    {
        if (_host.PartnerSlot(WindowId) is { } partner)
        {
            _host.Unlink(WindowId);
            ReportStatus(Tr("Pane {0} and pane {1} no longer go together.", _slot, partner));
            return;
        }

        WithOtherPane(Tr("Bind another folder here to go together with it."), (number, folder) => Tr("Go together with pane {0} ({1})", number, folder), LinkWith);
    }

    private void LinkWith(int number)
    {
        if (_state.GroupId is not { } id || _coordinator.FindGroup(id) is not { } group || number < 1 || number > group.MemberIds.Count)
            return;
        var otherId = group.MemberIds[number - 1];
        var other = _coordinator.FindWindow(otherId)?.Directory ?? "";
        if (!_host.Link(WindowId, otherId))
        {
            ReportStatus(Tr("Open a folder in both panes to let them go together."));
            return;
        }

        ReportStatus(Tr("Pane {0} and pane {1} go together now, from {2} and {3}.", _slot, number, PathResolver.NameOf(_state.Directory), PathResolver.NameOf(other)));
    }

    /// <summary>
    /// Compares what this pane and pane <paramref name="number"/> list, and selects in each what the other lacks, so
    /// that Alt with Shift and the number can copy it over.
    /// </summary>
    private void CompareWith(int number)
    {
        if (_state.GroupId is not { } id || _coordinator.FindGroup(id) is not { } group || number < 1 || number > group.MemberIds.Count)
            return;
        var other = _host.PaneFor(group.MemberIds[number - 1]);
        if (other == this)
            return;
        if (_search.IsOn || other._search.IsOn || InThisPc() || other.InThisPc())
        {
            ReportStatus(Tr("Compare works on the open folders, not on search results or This PC."));
            return;
        }

        if (_isLoading || other._isLoading)
        {
            ReportStatus(Tr("Wait until both folders are listed, then compare again."));
            return;
        }

        var result = FolderComparison.Of(_visibleItems.Select(vm => vm.Entry), other._visibleItems.Select(vm => vm.Entry));
        other.SelectOnly(result.OnlyThere);
        SelectOnly(result.OnlyHere);
        var text = result.Describe(number, PathResolver.NameOf(other._state.Directory));
        if (!string.IsNullOrWhiteSpace(FilterBox.Text) || !string.IsNullOrWhiteSpace(other.FilterBox.Text))
            text += " " + Tr("Only what the filters let through was compared.");
        ReportStatus(text);
    }

    private void SelectOnly(IReadOnlyList<FileEntry> entries)
    {
        var paths = entries.Select(e => e.FullPath).ToHashSet(PathResolver.Comparer);
        var list = ActiveList;
        list.SelectedItems!.Clear();
        foreach (var vm in _visibleItems.Where(vm => paths.Contains(vm.FullPath)))
            list.SelectedItems.Add(vm);
        if (list.SelectedItems.Count > 0)
            list.ScrollIntoView(list.SelectedItems[0]!);
    }

    // File operations

    /// <summary>Runs an action started by the user; whatever goes wrong is shown in the pane.</summary>
    private async void Run(Func<Task> action)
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

    private Task ShowInFileManagerAsync()
    {
        var selected = Selected;
        var selectItem = selected.Count == 1;
        var path = selectItem ? selected[0].FullPath : _state.Directory;
        return ReportFailureAsync(() => FileOperationService.OpenInExplorer(path, selectItem, out var error) ? null : error);
    }

    private async Task ChooseFolderAsync()
    {
        if (await PickFolderAsync(TopLevel.GetTopLevel(this)) is { } folder)
            NavigateTo(folder);
    }

    /// <summary>Lets the user choose a folder in the system's own dialog. Null when cancelled.</summary>
    public static async Task<string?> PickFolderAsync(TopLevel? top) =>
        top is null ? null : (await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions())).FirstOrDefault()?.TryGetLocalPath();

    private async Task CopySelectedAsync(bool cut)
    {
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (paths.Count == 0 || TopLevel.GetTopLevel(this) is not { } top || (cut && InThisPc()))
            return;

        var count = await FileTransfer.CopyAsync(top, paths, cut);
        ReportStatus(Tr(cut ? "Cut {0} item(s) to clipboard." : "Copied {0} item(s) to clipboard.", count));
    }

    private async Task CopyPathsAsync()
    {
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        await TopLevel.GetTopLevel(this)!.Clipboard!.SetTextAsync(string.Join(Environment.NewLine, paths));
        ReportStatus(Tr("Copied {0} path(s).", paths.Count));
    }

    /// <summary>Shows which programs hold the one chosen item, without trying to rename it first.</summary>
    private async Task ShowUsersAsync()
    {
        if (_window is null || Selected is not [var item] || InThisPc())
            return;
        await ItemUsersDialog.ShowAsync(_window, item.FullPath, _host.Files.WhoUsesAsync);
    }

    private async Task CopyNamesAsync()
    {
        var entries = InShownOrder(Selected).Select(vm => vm.Entry).ToList();
        if (entries.Count == 0)
            return;
        await TopLevel.GetTopLevel(this)!.Clipboard!.SetTextAsync(FileOperationService.NamesText(entries));
        var relative = FileOperationService.NamesNeedFolders(entries);
        ReportStatus(Tr(relative ? "Copied {0} relative path(s)." : "Copied {0} name(s).", entries.Count));
    }

    /// <summary>The items in the order the list shows them, not in the order they were chosen.</summary>
    private List<FileEntryViewModel> InShownOrder(IEnumerable<FileEntryViewModel> items)
    {
        var shown = new Dictionary<FileEntryViewModel, int>();
        for (var i = 0; i < _visibleItems.Count; i++)
            shown[_visibleItems[i]] = i;
        return items.OrderBy(vm => shown.TryGetValue(vm, out var i) ? i : int.MaxValue).ToList();
    }

    /// <summary>Gathers the chosen files, by their full path, so found and compared items can be gathered too. Files only.</summary>
    private void AddToCollection()
    {
        var selected = InShownOrder(Selected);
        if (selected.Count == 0 || InThisPc())
            return;
        if (selected.Any(vm => vm.IsDirectory))
        {
            ReportError(Tr("The collection takes files only. Choose files without folders."));
            return;
        }

        var added = _host.Collection.Add(selected.Select(vm => vm.FullPath));
        ReportStatus(added == 0
            ? Tr("These files are in the collection already ({0} in all).", _host.Collection.Count)
            : Tr("Added {0} file(s) to the collection ({1} in all).", added, _host.Collection.Count));
    }

    /// <summary>Shows the collection for copying into this pane's folder, and copies it there when the user says so.</summary>
    private async Task CopyCollectionHereAsync()
    {
        if (_window is null || InThisPc() || _host.Collection.Count == 0)
            return;
        var target = _state.Directory;
        var report = await CollectionDialog.ShowAsync(_window, _host.Collection, target, (files, owner) => _host.Files.CopyCollectedAsync(files, target, owner));
        if (report is null)
            return;
        ErrorBar.IsVisible = false;
        await RefreshAsync();
        Show(report);
    }

    private async Task PasteAsync()
    {
        var target = _state.Directory;
        var (paths, cut) = await FileTransfer.PasteAsync(TopLevel.GetTopLevel(this)!);
        if (paths.Count > 0)
            await TransferAsync(paths, target, cut, string.Empty);
    }

    /// <summary>
    /// Saves the text or the picture on the clipboard as a new file here, after asking its name: text as it is in UTF-8,
    /// a picture as PNG. Text wins when the clipboard has both, as a copy from a table does. Ctrl+V is not changed.
    /// </summary>
    private async Task PasteAsFileAsync()
    {
        if (_window is null || InThisPc())
            return;

        byte[] content;
        string stem, extension, title;
        using (var data = await TopLevel.GetTopLevel(this)!.Clipboard!.TryGetDataAsync())
        {
            if (data is not null && await data.TryGetTextAsync() is { Length: > 0 } text)
            {
                (content, stem, extension, title) = (new System.Text.UTF8Encoding(false).GetBytes(text), Tr("Pasted text"), ".txt", Tr("Save the text as a file"));
            }
            else if (data is not null && await data.TryGetBitmapAsync() is { } picture)
            {
                using (picture)
                {
                    using var png = new MemoryStream();
                    picture.Save(png);
                    content = png.ToArray();
                }

                (stem, extension, title) = (Tr("Pasted picture"), ".png", Tr("Save the picture as a file"));
            }
            else
            {
                ReportStatus(Tr("There is no text or picture on the clipboard."));
                return;
            }
        }

        var folder = _state.Directory;
        var suggested = await Task.Run(() => FileActions.FreeName(folder, stem, extension));
        var name = await Dialogs.AskTextAsync(_window, title, suggested, suggested.Length - extension.Length, Tr("Save"));
        if (name is null)
            return;

        ErrorBar.IsVisible = false;
        var report = await _host.Files.CreateFileAsync(folder, FileActions.FileName(name, extension, only: extension == ".png"), content);
        await RefreshAsync();
        Show(report);
    }

    /// <summary>Pastes into the one folder chosen in the list, which stays closed; the folder shown here is not the target.</summary>
    private async Task PasteIntoAsync()
    {
        if (InThisPc())
            return;
        if (Selected is not [{ IsDirectory: true } folder])
        {
            ReportStatus(Tr("Choose one folder to paste into."));
            return;
        }

        var (paths, cut) = await FileTransfer.PasteAsync(TopLevel.GetTopLevel(this)!);
        if (paths.Count == 0)
        {
            ReportStatus(Tr("There are no files on the clipboard."));
            return;
        }

        await TransferAsync(paths, folder.FullPath, cut, Tr(" into '{0}'", folder.Name));
    }

    /// <summary>Copies or moves, after asking about a whole drive; null when the user said no.</summary>
    private async Task<FileReport?> TransferAsync(IReadOnlyList<string> paths, string target, bool move, string where)
    {
        // A drive taken from This PC by mistake would be copied whole; one that is meant to be still can be.
        if (paths.Where(PathResolver.IsDriveRoot).Select(p => Path.TrimEndingDirectorySeparator(p)).ToList() is { Count: > 0 } drives &&
            (_window is null ||
             !await Dialogs.ConfirmAsync(
                 _window,
                 Tr("Whole drive"),
                 Tr(move ? "Move everything on {0} into '{1}'?" : "Copy everything on {0} into '{1}'?", string.Join(", ", drives), PathResolver.NameOf(target)),
                 Tr(move ? "Move" : "Copy"))))
        {
            return null;
        }

        ErrorBar.IsVisible = false;
        var report = await _host.Files.TransferAsync(paths, target, move, where, Owner);
        if (report.Error is null)
            await RefreshAsync();
        Show(report);
        // Into the folder shown here: what arrived is chosen, under the name it got.
        if (report.Arrived is { Count: > 0 } arrived && PathResolver.Comparer.Equals(Path.TrimEndingDirectorySeparator(target), Path.TrimEndingDirectorySeparator(_state.Directory)))
            ShowArrived(arrived);
        return report;
    }

    private nint Owner => _window?.Handle ?? IntPtr.Zero;

    /// <summary>Shows what a file action had to tell, and selects what it made.</summary>
    private void Show(FileReport? report)
    {
        if (report is null)
            return;
        if (report.Error is not null)
            ReportError(report.Error, report.Message);
        else
            ReportStatus(report.Message);
        if (report.Select is not null)
            Select(report.Select);
    }

    private async Task RenameSelectedAsync()
    {
        var selected = Selected;
        if (selected.Count == 0 || _window is null || InThisPc())
            return;
        if (selected.Count > 1)
        {
            await RenameManyAsync(selected, _window);
            return;
        }

        var target = selected[0];

        var dot = target.IsDirectory ? -1 : target.Name.LastIndexOf('.');
        var name = await Dialogs.AskTextAsync(_window, Tr("Rename"), target.Name, dot > 0 ? dot : target.Name.Length, Tr("Rename"));
        if (name is null)
            return;

        var report = await _host.Files.RenameAsync(target.FullPath, name);
        if (report.Error is null)
            await RefreshAsync();
        Show(report);
    }

    /// <summary>
    /// Several files at once, after a preview, in the order the list shows them. The table is taken when the preview
    /// opens, and the renaming follows it even if the list changes meanwhile.
    /// </summary>
    private async Task RenameManyAsync(List<FileEntryViewModel> selected, Window window)
    {
        if (selected.Any(vm => vm.IsDirectory))
        {
            ReportError(Tr("Several items are renamed at once only when all of them are files. Leave the folders out of the selection."));
            return;
        }

        var files = InShownOrder(selected);
        var paths = files.Select(vm => vm.FullPath).ToList();
        var where = files.Any(vm => vm.IsFound) ? files.Select(vm => Path.GetDirectoryName(vm.FullPath) ?? string.Empty).ToList() : null;
        var names = await BatchRenameDialog.AskAsync(window, paths, where);
        if (names is null)
            return;

        ErrorBar.IsVisible = false;
        var report = await _host.Files.RenameManyAsync(paths, names);
        await RefreshAsync();
        Show(report);
    }

    /// <summary>Asks a name, makes that folder beside the chosen items and moves them into it, as one step for Ctrl+Z.</summary>
    private async Task PutIntoNewFolderAsync()
    {
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (paths.Count == 0 || _window is null || InThisPc())
            return;
        // Found items may be in several folders: said before a name is asked.
        if (paths.Select(p => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p))).Distinct(PathResolver.Comparer).Count() > 1)
        {
            ReportError(Tr("The chosen items are in different folders. A new folder can take only items of one folder."));
            return;
        }

        var suggested = Tr("New folder");
        var name = await Dialogs.AskTextAsync(_window, Tr("Put {0} into a new folder", UndoHistory.Items(paths.Count)), suggested, suggested.Length, Tr("Create"));
        if (name is null)
            return;

        ErrorBar.IsVisible = false;
        var report = await _host.Files.MoveIntoNewFolderAsync(paths, name, Owner);
        await RefreshAsync();
        Show(report);
    }

    private async Task CreateFolderAsync()
    {
        var report = await _host.Files.CreateFolderAsync(_state.Directory);
        if (report is { Error: null })
            await RefreshAsync();
        Show(report);
    }

    /// <summary>
    /// In a group, Alt and the number of another pane move the selection there; with Shift as well, they copy it.
    /// True when the key was one of these.
    /// </summary>
    private bool SendToPaneKey(Shortcut key)
    {
        if (_slot is null || KeyTable.PaneNumber(key) is not (> 0 and var number))
            return false;

        Run(() => SendToPaneAsync(number, move: (key.Modifiers & Shortcut.Shift) == 0));
        return true;
    }

    private async Task SendToPaneAsync(int number, bool move)
    {
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (paths.Count == 0)
        {
            ReportStatus(Tr("Choose what to send first."));
            return;
        }

        var group = _state.GroupId is { } id ? _coordinator.FindGroup(id) : null;
        if (group is null || number > group.MemberIds.Count)
        {
            ReportStatus(Tr("There is no pane {0} here.", number));
            return;
        }

        var targetId = group.MemberIds[number - 1];
        if (targetId == WindowId)
            return;
        var target = _host.PaneFor(targetId);
        var directory = _coordinator.FindWindow(targetId)!.Directory;
        // What Windows reports it made, under the name it gave: nothing when it skipped or was stopped.
        if (await TransferAsync(paths, directory, move && !InThisPc(), Tr(" to {0} ({1})", number, PathResolver.NameOf(directory))) is { Arrived: { Count: > 0 } arrived })
            target.ShowArrived(arrived);
    }

    /// <summary>Chooses one file of this folder and shows it, once the list has it, as for a file given at the start.</summary>
    internal async void ShowFile(string path)
    {
        try
        {
            await RefreshAsync();
            // The path as it was typed may differ from the one on disk in capitals.
            if (_visibleItems.FirstOrDefault(vm => PathResolver.Comparer.Equals(vm.FullPath, path)) is { } item)
                Select(item.FullPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // The folder is shown all the same.
        }
    }

    /// <summary>Selects what was just sent here, once the list has it.</summary>
    internal async void ShowArrived(IReadOnlyList<string> paths)
    {
        try
        {
            await RefreshAsync();
            var names = paths.ToHashSet(PathResolver.Comparer);
            ActiveList.SelectedItems?.Clear();
            foreach (var item in VisibleItems.Where(i => names.Contains(i.FullPath)))
                ActiveList.SelectedItems?.Add(item);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // The list is shown again at the next refresh in any case.
        }
    }

    private async Task ReopenClosedAsync()
    {
        if (!await _host.ReopenClosedAsync())
            ReportStatus(Tr("No folder was closed since the start."));
    }

    /// <summary>Takes back the latest file work of the app, wherever it was done.</summary>
    private async Task UndoAsync()
    {
        ErrorBar.IsVisible = false;
        var report = await _host.Files.UndoAsync(Owner);
        await RefreshAsync();
        Show(report);
    }

    private Task SelectAllAsync()
    {
        ActiveList.SelectAll();
        return Task.CompletedTask;
    }

    private void Select(string path)
    {
        if (_visibleItems.FirstOrDefault(vm => vm.FullPath == path) is not { } entry)
            return;
        ActiveList.SelectedItem = entry;
        ActiveList.ScrollIntoView(entry);
        ActiveList.ContainerFromItem(entry)?.Focus();
    }

    /// <summary>The items here are drives: they are opened, copied from or looked at, never deleted, renamed or cut.</summary>
    private bool InThisPc() => PathResolver.IsThisPc(_state.Directory);

    private async Task DeleteSelectedAsync()
    {
        var paths = Selected.Select(vm => vm.FullPath).ToList();
        if (paths.Count == 0 || _window is null || InThisPc())
            return;

        var forGood = await _host.Files.MayDeleteForGoodAsync(paths);
        if (forGood &&
            !await Dialogs.ConfirmAsync(
                _window,
                Tr("Confirm Delete"),
                Tr("One or more selected items are on a removable or network drive and may be permanently deleted instead of moved to the Recycle Bin. Continue?"),
                Tr("Delete")))
        {
            return;
        }

        ErrorBar.IsVisible = false;
        var report = await _host.Files.DeleteAsync(paths, forGood, Owner);
        await RefreshAsync();
        Show(report.Error is "" ? report with { Error = Tr("Failed to delete items.") } : report);
    }

    // Drop

    private (string Directory, string Description) DropTarget(DragEventArgs e) =>
        EntryAt(e.Source) is { IsDirectory: true } folder ? (folder.FullPath, Tr(" into '{0}'", folder.Name)) : (_state.Directory, string.Empty);

    private static bool ShouldMove(DragEventArgs e, IReadOnlyList<string> paths, string target)
    {
        var copyKey = OperatingSystem.IsMacOS() ? KeyModifiers.Alt : KeyModifiers.Control;
        // Until a handler answers, the event holds what the source offers.
        return FileOperationService.ShouldMoveOnDrop(paths, target, e.KeyModifiers.HasFlag(copyKey), e.DragEffects.HasFlag(DragDropEffects.Move));
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var paths = FileTransfer.PathsOf(e.DataTransfer);
        var target = DropTarget(e).Directory;
        if (paths.Count == 0 || paths.Contains(target, PathResolver.Comparer) || PathResolver.IsThisPc(target))
            e.DragEffects = DragDropEffects.None;
        else
            e.DragEffects = ShouldMove(e, paths, target) ? DragDropEffects.Move : DragDropEffects.Copy;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var paths = FileTransfer.PathsOf(e.DataTransfer);
        var (target, description) = DropTarget(e);
        FileTransfer.ForgetDrag();
        if (paths.Count == 0 || paths.Contains(target, PathResolver.Comparer) || PathResolver.IsThisPc(target))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        var move = ShouldMove(e, paths, target);
        // This app moves the files itself. Answering "Move" would tell the source to delete the originals, including
        // any that could not be moved.
        e.DragEffects = DragDropEffects.Copy;
        Run(() => TransferAsync(paths, target, move, description));
    }

    // Status

    private void ReportSelection()
    {
        var selected = Selected;
        var chosen = FileOperationService.DescribeSelection(selected.Select(vm => vm.Entry).ToList());
        if (_search.IsOn)
            // One found item: where it is says the most, and its size is in its row.
            SetStatus(selected is [var one] ? one.FullPath : SearchStatus() + chosen, isOperation: false);
        else
            SetStatus(Tr("{0} item(s)", _visibleItems.Count) + chosen, isOperation: false);
    }

    private void ReportStatus(string message) => SetStatus(message, isOperation: true);

    private void SetStatus(string message, bool isOperation)
    {
        _statusShowsOperation = isOperation;
        _window?.SetStatus(message);
    }

    /// <summary>
    /// Shows a failure in the pane itself: the status line is shared by all panes of a group and rewritten by refreshes.
    /// </summary>
    public void ReportError(string message, string title = "")
    {
        if (_disposed)
            return;

        ErrorTitle.Text = title;
        ErrorTitle.IsVisible = title.Length > 0;
        ErrorMessage.Text = message;
        ErrorBar.IsVisible = true;
        ReportStatus(title.Length > 0 ? $"{title}." : message);
    }

    /// <summary>Hides the error bar if it still shows the error of this title, not another one shown since.</summary>
    public void ClearError(string title)
    {
        if (ErrorBar.IsVisible && ErrorTitle.Text == title)
            ErrorBar.IsVisible = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Looks.Changed -= MeasureListColumns;
        _loadCts?.Cancel();
        _iconCts.Cancel();
        _watcher.Dispose();
    }
}
