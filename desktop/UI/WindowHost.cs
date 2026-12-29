using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Threading;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>Keeps the windows on screen in step with the workspace: one per free folder and one per group.</summary>
public sealed class WindowHost
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly Action _onExit;
    private readonly StateSaver _saver;
    private bool _restart;
    private readonly IHotkeyHost _hotkeyHost;
    private readonly WinEHookHost? _winEHook;
    private readonly AppTray _tray;
    private readonly Dictionary<Guid, GlassWindow> _windows = new();
    private readonly Dictionary<Guid, FolderPane> _panes = new();
    private IReadOnlyDictionary<Guid, string> _hotkeyErrors = new Dictionary<Guid, string>();
    private readonly Dictionary<Guid, IntPtr> _calledFrom = new();
    private WorkspaceSnapshot? _recording;
    private DragHintWindow? _dragHint;
    private Guid? _bindSource;
    private bool _exiting;

    public WindowHost(WorkspaceCoordinator coordinator, Action onExit)
    {
        _coordinator = coordinator;
        _onExit = onExit;
        _saver = new StateSaver(coordinator.ToPersistedState);
        _saver.ProblemChanged += problem => Dispatcher.UIThread.Post(() => OnSaveProblem(problem));
        _hotkeyHost = HotkeyHosts.Create();
        _hotkeyHost.HotkeyPressed += (_, id) => Dispatcher.UIThread.Post(() => OnHotkeyPressed(id));

        if (OperatingSystem.IsWindows())
        {
            _winEHook = new WinEHookHost();
            _winEHook.WinEPressed += (_, _) => Dispatcher.UIThread.Post(OnWinEPressed);
            // Made now, so that the first call of a folder does not wait for Windows to make it.
            _ = VirtualDesktops.IsAvailable;
            _dialogStrip = new DialogStrip(this);
            _dialogStrip.SetEnabled(coordinator.HelpFileDialogs);
        }

        _tray = new AppTray(this);
        coordinator.Keys.Changed += SaveState;
        Looks.Apply(coordinator.Style);
        ApplyTheme();
    }

    /// <summary>Raised when binding starts, stops, or moves on to a new group.</summary>
    public event Action? BindingChanged;

    /// <summary>Raised when presets or recording change, so title bars and the tray menu can follow.</summary>
    public event Action? ButtonsChanged;

    public IReadOnlyCollection<GlassWindow> Windows => _windows.Values;

    public IReadOnlyList<Preset> Presets => _coordinator.Presets;

    public void InitializeOnStartup(StartupCommand startup)
    {
        // Before any window shows: a key pressed as soon as one is there must already work.
        RebindHotkeys();
        if (!_coordinator.RememberWindows)
            _coordinator.ClearActiveSession();
        if (startup.StartInTray)
        {
            _coordinator.PutToSleep();
        }
        else
        {
            Sync();
            var (directory, file) = StartupArgs.Place(startup.TargetDirectory);
            if (_windows.Count == 0)
                ShowFile(OpenFolder(ResolveInitialDirectory(directory), new WindowBounds(120, 90, 900, 620)), file);
            else if (startup.TargetDirectory is not null)
                ShowFile(SummonDirectory(ResolveInitialDirectory(directory)), file);
        }

        SaveState();
        if (_hotkeyErrors.Count > 0)
        {
            var inactive = _coordinator.Presets.Where(p => _hotkeyErrors.ContainsKey(p.Id)).Select(p => $"{p.Key} ({p.Name}): {_hotkeyErrors[p.Id]}").ToList();
            foreach (var pane in _panes.Values)
                pane.ReportError(FileOperationService.SummarizeErrors(inactive), Tr("Some preset keys do not work now"));
        }

        TellLetGo();
        if (_coordinator.InterceptWinE)
            _winEHook?.TrySetEnabled(true, out _);
    }

    private bool _toldLetGo;

    /// <summary>Once, as soon as a window shows: presets that an older version called are no longer called.</summary>
    private void TellLetGo()
    {
        if (_toldLetGo || _coordinator.LetGo.Count == 0 || _panes.Count == 0)
            return;
        _toldLetGo = true;
        var text = string.Join(Environment.NewLine, _coordinator.LetGo.Select(name =>
            Tr("'{0}' was called by an older version and cannot be sent home exactly; its folders stay where they are.", name)));
        foreach (var pane in _panes.Values)
            pane.ReportError(text, Tr("Presets let go"));
    }

    /// <summary>Another start of the app handed its folder over. Called on the pipe's thread.</summary>
    public void DispatchExternalActivation(StartupCommand command)
    {
        if (_exiting || command.StartInTray)
            return;

        // Checked away from the UI and pipe threads: an unreachable network path can take many seconds.
        _ = Task.Run(() =>
        {
            var (target, file) = StartupArgs.Place(command.TargetDirectory);

            Dispatcher.UIThread.Post(() =>
            {
                if (_exiting)
                    return;
                if (target is not null)
                    ShowFile(SummonDirectory(target), file);
                else
                    FocusOrOpenNewWindow();
            });
        });
    }

    public void FocusOrOpenNewWindow()
    {
        if (_exiting)
            return;

        if (_coordinator.Wake())
            Sync();
        TellLetGo();
        if (MainWindow is { } window)
            Summon(window.Id);
        else
            OpenFolder(ResolveInitialDirectory(null));
    }

    public async Task OpenNewWindowAsync(string? directory)
    {
        var existing = await Task.Run(() => ResolveInitialDirectory(directory));
        if (!_exiting)
            OpenFolder(existing);
    }

    // Folders the user closed, the latest last, for Ctrl+Shift+T. Not kept after the app ends.
    private readonly List<(string Directory, WindowBounds Bounds)> _closed = new();

    private void RememberClosed(Guid windowId)
    {
        if (_exiting || _coordinator.FindWindow(windowId) is not { } window)
            return;
        _closed.Add((window.Directory, window.DetachedBounds));
        if (_closed.Count > 20)
            _closed.RemoveAt(0);
    }

    /// <summary>Opens the folder closed last, where it was, as Ctrl+Shift+T does in a browser. False when there is none.</summary>
    public async Task<bool> ReopenClosedAsync()
    {
        while (_closed.Count > 0)
        {
            var (directory, bounds) = _closed[^1];
            _closed.RemoveAt(_closed.Count - 1);
            if (!await Task.Run(() => PathResolver.IsThisPc(directory) || Directory.Exists(directory)) || _exiting)
                continue;
            OpenFolder(directory, bounds);
            return true;
        }

        return false;
    }

    private Guid OpenFolder(string directory, WindowBounds? bounds = null)
    {
        var state = _coordinator.CreateWindow(directory, bounds ?? DefaultFolderBounds());
        Sync();
        Summon(state.Id);
        SaveState();
        return state.Id;
    }

    /// <summary>Brings the folder forward, opening it where no window has it; returns the id of its folder window.</summary>
    public Guid SummonDirectory(string directory)
    {
        if (_coordinator.Wake())
            Sync();
        var window = _coordinator.SummonDirectory(directory, DefaultFolderBounds);
        Sync();
        TellLetGo();
        Summon(window.GroupId ?? window.Id);
        SaveState();
        return window.Id;
    }

    /// <summary>Chooses a file given at the start in the pane of its folder, once the list has it.</summary>
    private void ShowFile(Guid windowId, string? file)
    {
        if (file is not null && _panes.TryGetValue(windowId, out var pane))
            pane.ShowFile(file);
    }

    // Binding: press the button in one window, then click another where the first one shall go.

    public bool IsBinding => _bindSource is not null;

    public bool IsBindSource(Guid id) => _bindSource == id;

    public bool CanBePicked(GlassWindow window) => _bindSource is { } source && source != window.Id;

    public void ToggleBind(Guid source) => SetBindSource(IsBinding ? null : source);

    public void CancelBind() => SetBindSource(null);

    private void SetBindSource(Guid? source)
    {
        if (_bindSource == source)
            return;
        _bindSource = source;
        BindingChanged?.Invoke();
    }

    /// <summary>
    /// The user clicked here while binding. The folders of the window that binding started from join at once, and binding
    /// goes on with all of them.
    /// </summary>
    public void Pick(GlassWindow picked, DropPlace place = default)
    {
        if (_bindSource is not { } source || !CanBePicked(picked))
            return;

        RecordFreePlaces();
        SetBindSource(Join(source, picked, place));
    }

    private Guid Join(Guid source, GlassWindow target, DropPlace place)
    {
        var group = _coordinator.Join(source, target.Id, place, () => DefaultGroupBounds(target));
        Sync();
        Summon(group.Id);
        SaveState();
        return group.Id;
    }

    /// <summary>The part of this window that the joining folders would get.</summary>
    public PaneRect? PreviewPick(GlassWindow window, DropPlace place) =>
        _bindSource is { } source && CanBePicked(window) ? PreviewJoin(source, window, place) : null;

    internal PaneRect PreviewJoin(Guid source, GlassWindow target, DropPlace place) => _coordinator.PreviewJoin(source, target.Id, place);

    internal DragHintWindow DragHint => _dragHint ??= new DragHintWindow();

    /// <summary>The place that this window returns to.</summary>
    internal WindowBounds PlaceOf(Guid windowId) =>
        _coordinator.FindGroup(windowId)?.GroupBounds ?? _coordinator.FindWindow(windowId)?.DetachedBounds ?? default;

    /// <summary>A window was dragged onto another one to join it.</summary>
    /// <param name="home">Where it was before. Being dragged here does not change where it returns to.</param>
    internal void Drop(GlassWindow dragged, WindowBounds home, GlassWindow target, DropPlace place)
    {
        if (_exiting || !_windows.ContainsKey(dragged.Id) || !_windows.ContainsKey(target.Id))
            return;

        RecordFreePlaces();
        _coordinator.UpdateDetachedBounds(dragged.Id, home);
        Join(dragged.Id, target, place);
        if (_windows.ContainsKey(dragged.Id))
            dragged.ShowAt(home);
    }

    public void AddFolderToGroup(Guid groupId, string directory)
    {
        var window = _coordinator.CreateWindow(directory, DefaultFolderBounds());
        _coordinator.Join(window.Id, groupId, default, () => DefaultGroupBounds(null));
        Sync();
        SaveState();
    }

    public void DetachMember(Guid windowId)
    {
        _coordinator.DetachMember(windowId);
        Sync();
        Summon(windowId);
        SaveState();
    }

    public void DetachGroup(Guid groupId)
    {
        _coordinator.DetachGroup(groupId);
        Sync();
        SaveState();
    }

    public void ClosePane(Guid windowId)
    {
        RememberClosed(windowId);
        _coordinator.CloseWindow(windowId);
        Sync();
        SaveState();
    }

    public void SetShape(Guid groupId, PaneLayout shape)
    {
        _coordinator.SetShape(groupId, shape);
        Sync();
        SaveState();
    }

    // Presets

    /// <summary>Saves what this window shows. This is where its folders live, so sending it home leaves them here.</summary>
    public Preset SavePreset(GlassWindow window, string name)
    {
        var group = _coordinator.FindGroup(window.Id);
        var directories = _coordinator.FoldersIn(window.Id).Select(id => _coordinator.FindWindow(id)!.Directory).ToList();
        var preset = _coordinator.SavePreset(name, [new PresetItem { Directories = directories, Shape = group?.Shape.Clone() ?? new() }]);
        if (group is not null)
        {
            group.Name = preset.Name;
            (window as GroupWindow)?.UpdateTitle();
        }

        SaveState();
        ButtonsChanged?.Invoke();
        return preset;
    }

    public bool IsRecording => _recording is not null;

    /// <summary>Starts recording, or stops it and turns what was done into a preset.</summary>
    public void ToggleRecording(GlassWindow window)
    {
        foreach (var open in _windows.Values)
            open.RecordBoundsNow();

        if (_recording is null)
        {
            _recording = new WorkspaceSnapshot(_coordinator, IsMinimised);
            window.SetStatus(Tr("Recording: open, bind and arrange folders, then press the button again."));
        }
        else
        {
            var changed = _recording.ChangedWindows();
            if (changed.Count == 0)
            {
                window.SetStatus(Tr("Nothing was opened, bound or moved, so there is nothing to save."));
            }
            else
            {
                var name = _coordinator.UnusedName(Preset.SuggestName(changed.SelectMany(w => w.Item.Directories)));
                var preset = _coordinator.SavePreset(name, changed.Select(w => w.Item).ToList());
                _coordinator.NoteRecorded(preset.Id, _recording, changed.Select(w => w.Id));
                SaveState();
                window.SetStatus(Tr("'{0}' is now on the title bar. Press it to send these folders home, and again to call them.", name));
            }

            _recording = null;
        }

        ButtonsChanged?.Invoke();
    }

    /// <summary>Whether what this preset called is on screen now.</summary>
    public bool IsCalled(Guid presetId) => _coordinator.IsCalled(presetId);

    private bool IsMinimised(Guid id) => _windows.TryGetValue(id, out var window) && window.WindowState == WindowState.Minimized;

    /// <summary>
    /// Calls the folders of a preset. Pressed while one of them is in use, it sends them home instead.
    /// </summary>
    /// <param name="from">The window that the user is in, if it belongs to this app.</param>
    public void Press(Guid presetId, Guid? from = null)
    {
        if (_coordinator.FindPreset(presetId) is not { } preset)
            return;

        foreach (var window in _windows.Values)
            window.RecordBoundsNow();

        var called = _coordinator.IsCalled(presetId);
        // The user may have arranged the same folders by hand, which counts as well.
        var shown = _coordinator.FindShown(preset);
        var windows = called ? _coordinator.ShownBy(presetId) : shown ?? [];
        if (from is { } id && windows.Contains(id))
        {
            SendHome(presetId, windows);
        }
        else
        {
            var foreground = Foreground.Current;
            if (called && shown is not null)
                shown.ToList().ForEach(Summon); // Only covered by something else: leave the arrangement alone.
            else
                Call(preset);
            _calledFrom[presetId] = foreground;
        }

        SaveState();
        ButtonsChanged?.Invoke();
    }

    private void Call(Preset preset)
    {
        var windows = _coordinator.Call(preset, DefaultFolderBounds, () => DefaultGroupBounds(null), IsMinimised);
        Sync();
        foreach (var id in windows)
            Summon(id);
    }

    /// <param name="windows">The windows that show the preset now.</param>
    private void SendHome(Guid presetId, IReadOnlyList<Guid> windows)
    {
        var folders = windows.SelectMany(_coordinator.FoldersIn).ToList();
        var home = _coordinator.TakeBack(presetId);
        Sync();

        // Where its folders are now, and the windows that were minimised before it was called.
        var shown = folders.Select(_coordinator.FindWindow).OfType<FolderWindowState>().Select(w => w.GroupId ?? w.Id)
            .Concat(home.Minimise).Where(_windows.ContainsKey).Distinct().ToList();
        foreach (var id in shown)
        {
            if (home.Minimise.Contains(id))
                _windows[id].WindowState = WindowState.Minimized;
            else if (home.Changed)
                Summon(id);
        }

        _calledFrom.Remove(presetId, out var from);
        if (Foreground.TryReturnTo(from) || home.Changed)
            return;
        // Nothing to close and nothing to move: these folders were already where they belong, so just step aside.
        foreach (var id in shown)
            _windows[id].WindowState = WindowState.Minimized;
    }

    public void DeletePreset(Guid id)
    {
        _coordinator.DeletePreset(id);
        RebindHotkeys();
        SaveState();
        ButtonsChanged?.Invoke();
    }

    public bool RenamePreset(Guid id, string name)
    {
        if (!_coordinator.RenamePreset(id, name))
            return false;
        SaveState();
        ButtonsChanged?.Invoke();
        return true;
    }

    public void ShowOnTitleBar(Preset preset, bool show)
    {
        preset.OnTitleBar = show;
        SaveState();
        ButtonsChanged?.Invoke();
    }

    /// <summary>Which of the preset's folders an Open or Save dialog goes to; the first one stays the default.</summary>
    public void SetDialogFolder(Preset preset, string folder)
    {
        preset.DialogFolder = PathResolver.Comparer.Equals(folder, preset.Directories.FirstOrDefault()) ? null : folder;
        SaveState();
    }

    /// <summary>Why the key of a preset does not work now, or null.</summary>
    public string? KeyProblem(Guid presetId) => _hotkeyErrors.GetValueOrDefault(presetId);

    /// <summary>The keys of FoldCall's own windows, which the user may change in the settings.</summary>
    public KeyTable Keys => _coordinator.Keys;

    /// <summary>Gives a key to something done in FoldCall's windows, unless the key does something else already.</summary>
    public string? AddKey(string action, Shortcut key) => Keys.Add(action, key, _coordinator.Presets);

    /// <summary>Gives a preset a key, or takes it away. A doubtful one is only set if the user insists.</summary>
    public (ShortcutVerdict Verdict, string? Reason) SetKey(Preset preset, Shortcut? key, bool insist = false)
    {
        if (key is { } wanted)
        {
            if (_coordinator.Presets.FirstOrDefault(p => p != preset && p.Key == wanted) is { } owner)
                return (ShortcutVerdict.Impossible, Tr("{0} already belongs to '{1}'.", wanted, owner.Name));
            var judged = wanted.Judge(OperatingSystem.IsWindows() ? KeyboardLayout.TypedBy(wanted) : null);
            if (judged.Verdict == ShortcutVerdict.Impossible)
                return judged;

            // What other programs lose comes first, then what FoldCall's own windows would.
            var doubts = new List<string>();
            if (judged.Verdict == ShortcutVerdict.Doubtful && judged.Reason is { } reason)
                doubts.Add(reason);
            if (KeyTable.PaneNumber(wanted) is > 0 and var pane)
                doubts.Add(Tr("In a group {0} sends what you chose to pane {1}, and would not do that any more.", wanted, pane));
            if (Keys.ActionAt(wanted) is { } action)
                doubts.Add(Tr("In FoldCall's windows {0} is for \"{1}\". It would call these folders there instead.", wanted, Tr(KeyTable.Find(action)!.Name)));
            if (doubts.Count > 0 && !insist)
                return (ShortcutVerdict.Doubtful, string.Join(" ", doubts));
        }

        var before = preset.Key;
        preset.Key = key;
        RebindHotkeys();
        if (key is not null && KeyProblem(preset.Id) is { } problem)
        {
            preset.Key = before;
            RebindHotkeys();
            return (ShortcutVerdict.Impossible, Tr("{0} cannot be used. {1}", key, problem));
        }

        SaveState();
        ButtonsChanged?.Invoke();
        return (ShortcutVerdict.Fine, null);
    }

    public bool IsToolShown(string name) => !_coordinator.HiddenTools.Contains(name);

    public void ShowTool(string name, bool show)
    {
        if (show)
            _coordinator.HiddenTools.Remove(name);
        else
            _coordinator.HiddenTools.Add(name);
        SaveState();
        ButtonsChanged?.Invoke();
    }

    public void OnFolderWindowClosedByUser(FolderWindow window)
    {
        _windows.Remove(window.Id);
        RememberClosed(window.Id);
        _coordinator.CloseWindow(window.Id);
        AfterClosedByUser();
    }

    public void OnGroupWindowClosedByUser(GroupWindow window)
    {
        _windows.Remove(window.Id);
        window.ReleasePanes();
        foreach (var member in _coordinator.FoldersIn(window.Id).ToList())
        {
            RememberClosed(member);
            _coordinator.CloseWindow(member);
        }
        AfterClosedByUser();
    }

    private void AfterClosedByUser()
    {
        if (_exiting)
            return;
        // With no window left the app stays in the tray, so its hotkeys keep working.
        if (_windows.Count == 0)
            _coordinator.ClearActiveSession();
        Sync();
        SaveState();
    }

    public void OnNavigated(Guid windowId)
    {
        if (_coordinator.FindWindow(windowId) is not { } state)
            return;

        if (_windows.TryGetValue(state.GroupId ?? windowId, out var window))
        {
            (window as FolderWindow)?.UpdateTitle();
            (window as GroupWindow)?.UpdateTitle();
        }

        SaveState();
    }

    // Panes that go together (see PaneLink). Only while the app runs: they are never saved.
    private readonly List<PaneLink> _links = new();

    public PaneLink? LinkOf(Guid windowId) => _links.FirstOrDefault(l => l.Has(windowId));

    /// <summary>Links two panes of one group, from the folders they show now. Any other link of either ends.</summary>
    public bool Link(Guid windowId, Guid otherId)
    {
        if (windowId == otherId || _coordinator.FindWindow(windowId) is not { GroupId: { } group } mine ||
            _coordinator.FindWindow(otherId) is not { } theirs || theirs.GroupId != group ||
            PathResolver.IsThisPc(mine.Directory) || PathResolver.IsThisPc(theirs.Directory))
            return false;
        Unlink(windowId);
        Unlink(otherId);
        var link = new PaneLink(windowId, mine.Directory, otherId, theirs.Directory);
        _links.Add(link);
        UpdateBadges(link);
        TraceLog.Line($"link: {mine.Directory} | {theirs.Directory}");
        return true;
    }

    public void Unlink(Guid windowId)
    {
        foreach (var link in _links.Where(l => l.Has(windowId)).ToList())
            Forget(link);
    }

    private void Forget(PaneLink link)
    {
        _links.Remove(link);
        UpdateBadges(link);
    }

    private bool Together(PaneLink link) =>
        _coordinator.FindWindow(link.First)?.GroupId is { } group && _coordinator.FindWindow(link.Second)?.GroupId == group;

    private void UpdateBadges(PaneLink link)
    {
        foreach (var id in new[] { link.First, link.Second })
            _panes.GetValueOrDefault(id)?.UpdateBadge();
    }

    /// <summary>The number of the pane that this one goes together with, in their group, or null.</summary>
    public int? PartnerSlot(Guid windowId)
    {
        if (LinkOf(windowId) is not { } link || _coordinator.FindWindow(link.Other(windowId))?.GroupId is not { } groupId ||
            _coordinator.FindGroup(groupId) is not { } group)
            return null;
        var index = group.MemberIds.IndexOf(link.Other(windowId));
        return index < 0 ? null : index + 1;
    }

    /// <summary>
    /// The user took a linked pane to <paramref name="reached"/>: the other goes to the same place below its own anchor.
    /// What to tell when it cannot, or null.
    /// </summary>
    public async Task<string?> FollowAsync(Guid windowId, string reached)
    {
        if (LinkOf(windowId) is not { } link || !_panes.TryGetValue(link.Other(windowId), out var other))
            return null;
        if (link.TargetFor(windowId, reached) is not { } target)
            return Tr("Pane {0} stays: {1} is outside the linked folders.", PartnerSlot(windowId), reached);
        return await other.FollowAsync(target);
    }

    /// <summary>Lets a pane of a group fill its window, or shows all panes again. False when the folder is in no group.</summary>
    public bool ToggleZoom(Guid windowId)
    {
        if (_coordinator.FindWindow(windowId)?.GroupId is not { } groupId || _windows.GetValueOrDefault(groupId) is not GroupWindow group)
            return false;
        group.Zoom(windowId);
        return true;
    }

    /// <summary>The panes in open windows other than this one, in the order of the workspace, with their folders.</summary>
    public IReadOnlyList<FolderWindowState> OpenPanes(Guid except) =>
        _coordinator.Windows.Where(w => w.Id != except && _windows.ContainsKey(w.GroupId ?? w.Id) && _panes.ContainsKey(w.Id)).ToList();

    /// <summary>
    /// Brings the window that holds this pane forward and puts the keyboard in the pane. Nothing moves and nothing navigates:
    /// a group that shows one pane filled shows all of them again, as any change of the group does.
    /// </summary>
    public void GoToPane(Guid windowId)
    {
        if (_coordinator.FindWindow(windowId) is not { } state || !_panes.TryGetValue(windowId, out var pane) ||
            !_windows.TryGetValue(state.GroupId ?? state.Id, out var window))
            return;
        if (window is GroupWindow { Zoomed: { } zoomed } group && zoomed != windowId)
            group.Zoom(zoomed);
        if (window.WindowState == Avalonia.Controls.WindowState.Minimized)
            window.WindowState = Avalonia.Controls.WindowState.Normal;
        if (OperatingSystem.IsWindows() && !VirtualDesktops.IsOnCurrent(window.Handle))
            BringToUsersDesktop(window);
        window.Activate();
        if (OperatingSystem.IsWindows())
            ShellInterop.BringWindowToFront(window.Handle);
        Avalonia.Threading.Dispatcher.UIThread.Post(pane.FocusList, Avalonia.Threading.DispatcherPriority.Background);
    }

    public FolderPane PaneFor(Guid windowId)
    {
        if (!_panes.TryGetValue(windowId, out var pane))
        {
            _panes[windowId] = pane = new FolderPane(windowId, _coordinator, this);
            // Told when saving started to fail; a window opened since, as after a start in the tray, must show it too.
            if (_saver.Problem is { } problem)
                pane.ReportError(problem, Tr("Not saved"));
        }

        return pane;
    }

    /// <summary>
    /// Opens, rebuilds and closes windows until they match the workspace. Panes move from window to window, so a
    /// folder keeps its history, selection and scroll position.
    /// </summary>
    // Windows made by the latest Sync: they are on the desktop the user is on already.
    private readonly HashSet<Guid> _fresh = new();
    private Window? _desktopProbe;

    private void Sync()
    {
        _fresh.Clear();
        // Linked panes go together only while both are in one group.
        foreach (var link in _links.Where(l => !Together(l)).ToList())
            Forget(link);
        var retired = new List<GlassWindow>();
        var outdated = new List<GroupWindow>();
        foreach (var window in _windows.Values.ToList())
        {
            switch (window)
            {
                case FolderWindow folder when _coordinator.FindWindow(folder.Id) is not { GroupId: null }:
                    folder.ReleasePane();
                    retired.Add(folder);
                    break;
                case GroupWindow group when _coordinator.FindGroup(group.Id) is not { } state:
                    group.ReleasePanes();
                    retired.Add(group);
                    break;
                case GroupWindow group when !group.Shows(_coordinator.FindGroup(group.Id)!):
                    group.ReleasePanes();
                    outdated.Add(group);
                    break;
            }
        }

        foreach (var window in retired)
            _windows.Remove(window.Id);
        foreach (var gone in _panes.Keys.Where(id => _coordinator.FindWindow(id) is null).ToList())
        {
            _panes.Remove(gone, out var pane);
            pane!.Dispose();
        }

        foreach (var group in outdated)
            group.Rebuild();
        foreach (var group in _coordinator.ActiveGroups.Where(g => !_windows.ContainsKey(g.Id)).ToList())
        {
            var window = new GroupWindow(group.Id, _coordinator, this);
            _windows[group.Id] = window;
            _fresh.Add(group.Id);
            window.Rebuild();
            window.ShowAt(group.GroupBounds);
        }

        foreach (var folder in _coordinator.Windows.Where(w => w.GroupId is null && !_windows.ContainsKey(w.Id)).ToList())
        {
            var window = new FolderWindow(PaneFor(folder.Id), _coordinator, this);
            _windows[folder.Id] = window;
            _fresh.Add(folder.Id);
            window.ShowAt(folder.DetachedBounds);
        }

        // Last, so there is no moment without any window.
        foreach (var window in retired)
            window.CloseQuietly();

        if (_bindSource is { } source && !_windows.ContainsKey(source))
            CancelBind();
        // A preset stays lit only while something it called is still there.
        if (_coordinator.Presets.Count > 0)
            ButtonsChanged?.Invoke();
    }

    private void Summon(Guid id)
    {
        if (!_windows.TryGetValue(id, out var window))
            return;

        window.ShowAt(_coordinator.FindGroup(id)?.GroupBounds ?? _coordinator.FindWindow(id)!.DetachedBounds);
        // On another virtual desktop it would take the user there: it comes to the user instead. After the place is
        // set, because Windows may take a moment to answer, and the user may already be moving the window.
        if (OperatingSystem.IsWindows() && !_fresh.Remove(id) && !VirtualDesktops.IsOnCurrent(window.Handle))
            BringToUsersDesktop(window);
        window.Activate();
        if (OperatingSystem.IsWindows())
            ShellInterop.BringWindowToFront(window.Handle);
    }

    /// <summary>A move that was just made may not have been noted yet, and this is the place a folder returns to.</summary>
    private void RecordFreePlaces()
    {
        foreach (var window in _windows.Values.OfType<FolderWindow>())
            window.RecordBoundsNow();
    }

    private GlassWindow? MainWindow => _windows.Values.OfType<GroupWindow>().FirstOrDefault() ?? _windows.Values.FirstOrDefault();

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void BringToUsersDesktop(GlassWindow window)
    {
        var here = WindowOnUsersDesktop();
        if (here != IntPtr.Zero && VirtualDesktops.BringHere(window.Handle, here) && VirtualDesktops.IsOnCurrent(window.Handle))
            return;
        // A window shown on all desktops answers with the desktop it was made on, so ask one of the app's own.
        {
            // Nothing is in front, as on a desktop that was just made. A window shown now is on the user's desktop.
            _desktopProbe ??= new Window
            {
                Title = "FoldCall desktop probe",
                WindowDecorations = WindowDecorations.None,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Position = new PixelPoint(-32000, -32000),
                Width = 1,
                Height = 1,
                ShowActivated = false,
                Opacity = 0,
                CanResize = false
            };
            _desktopProbe.Show();
            here = _desktopProbe.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        }

        VirtualDesktops.BringHere(window.Handle, here);
        TraceLog.Line($"desktops: after the probe {window.Handle:X} is here: {VirtualDesktops.IsOnCurrent(window.Handle)}");
        if (_desktopProbe?.IsVisible == true)
            _desktopProbe.Hide();
    }

    /// <summary>A window on the virtual desktop the user is on: the one in front, or else one of this app.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private IntPtr WindowOnUsersDesktop()
    {
        var front = Foreground.Current;
        if (VirtualDesktops.DesktopOf(front) is not null)
            return front;
        return _windows.Values.FirstOrDefault(w => w.IsVisible && VirtualDesktops.DesktopOf(w.Handle) is not null)?.Handle ?? IntPtr.Zero;
    }

    /// <summary>The screen the user works on: the one with the mouse pointer, where that is known.</summary>
    private Avalonia.Platform.Screen? UsersScreen(GlassWindow? near)
    {
        if ((near ?? _windows.Values.FirstOrDefault()) is not { } any)
            return null;
        if (Foreground.Pointer is var (x, y) && any.Screens.ScreenFromPoint(new PixelPoint(x, y)) is { } pointed)
            return pointed;
        return near is null ? null : near.Screens.ScreenFromWindow(near) ?? near.Screens.Primary;
    }

    /// <summary>A new folder window comes on the screen with the mouse pointer, a little below the last one.</summary>
    private WindowBounds DefaultFolderBounds()
    {
        var bounds = WorkspaceCoordinator.ComputeDefaultWindowBounds(_coordinator.Windows.Count);
        var scale = _windows.Values.FirstOrDefault()?.DesktopScaling ?? 1;
        bounds = bounds with { Width = (int)(bounds.Width * scale), Height = (int)(bounds.Height * scale) };
        if (UsersScreen(null) is { } screen && !screen.WorkingArea.Contains(new PixelPoint(bounds.X, bounds.Y)))
            bounds = bounds with { X = screen.WorkingArea.X + bounds.X, Y = screen.WorkingArea.Y + bounds.Y };
        return bounds;
    }

    /// <summary>In the middle of the screen with the mouse pointer, or that the given window is on.</summary>
    private WindowBounds DefaultGroupBounds(GlassWindow? near)
    {
        var fallback = new WindowBounds(80, 60, 1280, 820);
        near ??= _windows.Values.FirstOrDefault();
        if (near is null || (Foreground.Pointer is null ? near.Screens.ScreenFromWindow(near) ?? near.Screens.Primary : UsersScreen(near)) is not { } screen)
            return fallback;

        var area = screen.WorkingArea;
        var width = Math.Min((int)(fallback.Width * near.DesktopScaling), area.Width * 9 / 10);
        var height = Math.Min((int)(fallback.Height * near.DesktopScaling), area.Height * 9 / 10);
        return new WindowBounds(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    /// <summary>
    /// Registers the key of every preset again. A key that another application has taken leaves only that one inactive.
    /// </summary>
    public void RebindHotkeys()
    {
        var errors = new Dictionary<Guid, string>();
        _hotkeyHost.UnregisterAll();
        foreach (var preset in _coordinator.Presets)
        {
            if (preset.Key is { } key && !_hotkeyHost.TryRegister(preset.Id, key.Modifiers, key.VirtualKey, out var error))
                errors[preset.Id] = error ?? "";
        }

        _hotkeyErrors = errors;
        TraceLog.Line($"hotkey: {_coordinator.Presets.Count(p => p.Key is not null)} key(s) of presets, {errors.Count} refused");
    }

    /// <summary>Lets the keys of all presets through to the window that is asking for a new one.</summary>
    public void PauseHotkeys() => _hotkeyHost.UnregisterAll();

    private void OnHotkeyPressed(Guid presetId)
    {
        TraceLog.Line($"hotkey: {_coordinator.FindPreset(presetId)?.Name}");
        if (_exiting)
            return;
        // With an Open or Save dialog in front, the key sends the dialog to the preset's folder instead.
        if (OperatingSystem.IsWindows() && _dialogStrip?.Dialog is { } dialog && dialog != IntPtr.Zero && dialog == Foreground.Current &&
            _coordinator.FindPreset(presetId)?.DialogTarget() is { } folder && _dialogStrip.SendDialogTo(folder))
            return;
        Press(presetId, _windows.Values.FirstOrDefault(w => w.IsActive)?.Id);
    }

    internal IHotkeyHost HotkeyHost => _hotkeyHost;

    internal WorkspaceCoordinator Workspace => _coordinator;

    /// <summary>File work that Ctrl+Z can take back, for all windows together.</summary>
    public UndoHistory History => Files.History;

    /// <summary>The file work of every window, and Ctrl+Z.</summary>
    public FileActions Files { get; } = new(new UndoHistory(), DesktopFileShell.Create());

    /// <summary>Files gathered in any window, to be copied into one folder at once. It lives for this run only.</summary>
    public FileCollection Collection { get; } = new();

    public bool SupportsWinE => _winEHook is not null;

    public bool IsWinEActive => _coordinator.InterceptWinE && _winEHook is { IsEnabled: true };

    public bool TrySetWinE(bool enabled, out string? error)
    {
        error = Tr("Only available on Windows.");
        if (_winEHook is null || !_winEHook.TrySetEnabled(enabled, out error))
            return false;

        _coordinator.InterceptWinE = enabled;
        SaveState();
        return true;
    }

    private void OnWinEPressed()
    {
        if (_exiting)
            return;
        // Pressed again while the app is in front, Win+E opens one more window, as in Explorer.
        if (_windows.Values.Any(w => w.IsActive))
            OpenFolder(ResolveInitialDirectory(null));
        else
            FocusOrOpenNewWindow();
    }

    /// <summary>Called from the tray, when no window may be open.</summary>
    public void ShowSettings()
    {
        FocusOrOpenNewWindow();
        MainWindow?.ShowSettings();
    }

    private readonly DialogStrip? _dialogStrip;

    /// <summary>Open and Save dialogs of other programs get a strip with the folders of FoldCall. Windows only.</summary>
    public bool SupportsFileDialogs => _dialogStrip is not null;

    public bool HelpFileDialogs
    {
        get => _coordinator.HelpFileDialogs;
        set
        {
            _coordinator.HelpFileDialogs = value;
            if (OperatingSystem.IsWindows())
                _dialogStrip?.SetEnabled(value);
            SaveState();
        }
    }

    /// <summary>The folders on screen now, in the order of their windows, each once.</summary>
    public List<string> ShownFolders() =>
        _coordinator.Windows
            .Where(w => _panes.TryGetValue(w.Id, out var pane) && pane.IsEffectivelyVisible && !PathResolver.IsThisPc(w.Directory))
            .Select(w => w.Directory)
            .Distinct(PathResolver.Comparer)
            .ToList();

    public bool RememberWindows
    {
        get => _coordinator.RememberWindows;
        set
        {
            _coordinator.RememberWindows = value;
            SaveState();
        }
    }

    public void SetTheme(string theme)
    {
        _coordinator.Theme = theme;
        ApplyTheme();
        SaveState();
    }

    private void ApplyTheme() => Application.Current!.RequestedThemeVariant = _coordinator.Theme switch
    {
        "Light" => ThemeVariant.Light,
        "Dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    /// <summary>The language of the next start; the windows are not made again for it.</summary>
    public void SetLanguage(string code)
    {
        _coordinator.Language = code;
        SaveState();
    }

    /// <summary>Exits, and starts again once this one has let go of everything, to speak another language.</summary>
    public void Restart()
    {
        _restart = true;
        Exit();
    }

    /// <summary>Glass, Paper or Ink; every window changes at once.</summary>
    public void SetStyle(string name)
    {
        if (!LookStyle.IsName(name))
            return;
        _coordinator.Style = name;
        Looks.Apply(name);
        SaveState();
    }

    public void SetGlass(GlassKind kind, double opacity)
    {
        _coordinator.Glass = kind;
        _coordinator.GlassOpacity = opacity;
        foreach (var window in _windows.Values)
            window.ApplyLook();
    }

    public void SetShowHidden(bool show)
    {
        _coordinator.ShowHiddenFiles = show;
        foreach (var pane in _panes.Values)
            pane.OnShowHiddenChanged();
        SaveState();
    }

    public void SaveState() => _saver.Save();

    /// <summary>Every window shows that saving fails, and the status says when it works again.</summary>
    private void OnSaveProblem(string? problem)
    {
        if (_exiting)
            return;
        foreach (var pane in _panes.Values)
        {
            if (problem is not null)
                pane.ReportError(problem, Tr("Not saved"));
            else
                pane.ClearError(Tr("Not saved"));
        }

        if (problem is null)
            foreach (var window in _windows.Values)
                window.SetStatus(Tr("The windows and settings are saved again."));
    }

    public void Exit()
    {
        PrepareToExit();
        foreach (var window in _windows.Values.ToList())
            window.CloseQuietly();
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    /// <summary>Saves and lets go of everything that reaches outside the app. The windows close with the process.</summary>
    public void PrepareToExit()
    {
        if (_exiting)
            return;
        _exiting = true;

        // The last chance: what is not saved now is lost, so it is said, also when the windows are gone.
        if (!_saver.Save() && _saver.Problem is { } problem)
        {
            TraceLog.Line($"exit: {problem}");
            if (OperatingSystem.IsWindows())
                ShellInterop.ShowMessage(problem + Tr(" What was changed since the last save is lost."), "FoldCall");
        }
        _tray.Dispose();
        _winEHook?.Dispose();
        if (OperatingSystem.IsWindows() && _dialogStrip is not null)
        {
            _dialogStrip.SetEnabled(false);
            _dialogStrip.Close();
        }

        _desktopProbe?.Close();
        _hotkeyHost.Dispose();
        foreach (var pane in _panes.Values)
            pane.Dispose();
        _onExit();
        if (_restart && Environment.ProcessPath is { } path)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = false });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                TraceLog.Line($"Could not start again: {ex.Message}");
            }
        }
    }

    private static string ResolveInitialDirectory(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate) && (PathResolver.IsThisPc(candidate) || Directory.Exists(candidate)))
            return candidate;

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Directory.Exists(desktop) ? desktop : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }
}
