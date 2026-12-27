namespace FoldCall.Core;

/// <summary>Where folders join: beside one pane, beside the whole window if no pane is given, or wherever it fits best.</summary>
public readonly record struct DropPlace(Side Side, Guid? Beside = null);

/// <summary>Knows which folders are open, which of them are bound together, and where each one belongs.</summary>
public sealed class WorkspaceCoordinator
{
    private readonly List<FolderWindowState> _windows = new();
    private readonly List<FolderGroupState> _groups = new();
    // The presets that are called, the latest last, with where each put its folders, and where those were before.
    private readonly List<CalledPreset> _called = new();
    private readonly List<FolderHome> _homes = new();
    private readonly List<HomeGroup> _homeGroups = new();
    private readonly List<Preset> _presets = new();
    private WorkspacePersistedState? _asleep;

    public string Theme { get; set; } = "System";
    public bool InterceptWinE { get; set; }
    public GlassKind Glass { get; set; } = GlassKind.Blur;
    public double GlassOpacity { get; set; } = WorkspacePersistedState.DefaultGlassOpacity;
    public bool ShowHiddenFiles { get; set; } = OperatingSystem.IsWindows();
    public bool RememberWindows { get; set; } = true;
    public bool HelpFileDialogs { get; set; } = true;
    public string Style { get; set; } = LookStyle.Glass;
    public KeyTable Keys { get; private set; } = new();

    /// <summary>Takes effect at the next start: see <see cref="Texts"/>.</summary>
    public string Language { get; set; } = "";
    public IReadOnlyList<FolderWindowState> Windows => _windows;
    public IReadOnlyList<FolderGroupState> ActiveGroups => _groups;
    public IReadOnlyList<Preset> Presets => _presets;
    public HashSet<string> HiddenTools { get; } = new();

    /// <summary>Presets that an older version called: they cannot be sent home exactly, so they are let go.</summary>
    public IReadOnlyList<string> LetGo { get; private set; } = [];

    /// <summary>A folder window was opened or closed: what the user sees come and go.</summary>
    public event Action<Guid>? WindowOpened, WindowClosed;

    public static WorkspaceCoordinator FromState(WorkspacePersistedState state)
    {
        var coordinator = new WorkspaceCoordinator
        {
            Theme = state.Theme is "Light" or "Dark" ? state.Theme : "System",
            InterceptWinE = state.InterceptWinE,
            Glass = state.Glass,
            GlassOpacity = state.GlassOpacity,
            ShowHiddenFiles = state.ShowHiddenFiles,
            RememberWindows = state.RememberWindows,
            HelpFileDialogs = state.HelpFileDialogs,
            Style = LookStyle.IsName(state.Style) ? state.Style : LookStyle.Glass,
            Keys = new KeyTable(state.Keys),
            Language = state.Language ?? ""
        };
        coordinator._windows.AddRange(state.Windows);
        coordinator._groups.AddRange(state.ActiveGroups);
        coordinator._presets.AddRange(state.Presets ?? []);
        coordinator._called.AddRange(state.Calls);
        coordinator._homes.AddRange(state.Homes);
        coordinator._homeGroups.AddRange(state.HomeGroups);
        coordinator.LetGo = (state.Called ?? []).Select(c => coordinator.FindPreset(c.PresetId)?.Name).OfType<string>().Distinct().ToList();
        coordinator.HiddenTools.UnionWith(state.HiddenTools);
        coordinator.Tidy();
        return coordinator;
    }

    public WorkspacePersistedState ToPersistedState() => new()
    {
        Theme = Theme,
        InterceptWinE = InterceptWinE,
        Glass = Glass,
        GlassOpacity = GlassOpacity,
        ShowHiddenFiles = ShowHiddenFiles,
        RememberWindows = RememberWindows,
        HelpFileDialogs = HelpFileDialogs,
        Style = Style,
        Keys = Keys.ToSaved(),
        Language = Language,
        Windows = [.. _windows, .. _asleep?.Windows ?? []],
        ActiveGroups = [.. _groups, .. _asleep?.ActiveGroups ?? []],
        Calls = [.. _asleep?.Calls ?? [], .. _called],
        Homes = [.. _homes, .. _asleep?.Homes ?? []],
        HomeGroups = [.. _homeGroups, .. _asleep?.HomeGroups ?? []],
        Presets = _presets.ToList(),
        HiddenTools = HiddenTools.ToList()
    };

    public void ClearActiveSession()
    {
        _windows.Clear();
        _groups.Clear();
        _called.Clear();
        _homes.Clear();
        _homeGroups.Clear();
    }

    /// <summary>Started into the tray, the app keeps the windows of last time to itself until somebody asks for a window.</summary>
    public void PutToSleep()
    {
        _asleep = new() { Windows = _windows.ToList(), ActiveGroups = _groups.ToList(), Calls = _called.ToList(), Homes = _homes.ToList(), HomeGroups = _homeGroups.ToList() };
        ClearActiveSession();
    }

    /// <summary>Brings them back. False if there are none.</summary>
    public bool Wake()
    {
        if (_asleep is not { } asleep)
            return false;

        _asleep = null;
        // A preset may have opened some of these folders in the meantime.
        _windows.AddRange(asleep.Windows.Where(w => w.GroupId is not null || !_windows.Exists(open => PathsEqual(open.Directory, w.Directory))));
        _groups.AddRange(asleep.ActiveGroups);
        // Called before the sleep, so below what was called since.
        _called.InsertRange(0, asleep.Calls.Where(c => !IsCalled(c.PresetId)));
        _homes.AddRange(asleep.Homes.Where(h => !_homes.Exists(open => open.Folder == h.Folder)));
        _homeGroups.AddRange(asleep.HomeGroups);
        Tidy();
        return asleep.Windows.Count > 0;
    }

    // Windows

    public FolderWindowState? FindWindow(Guid windowId) => _windows.Find(w => w.Id == windowId);
    public FolderGroupState? FindGroup(Guid groupId) => _groups.Find(g => g.Id == groupId);

    /// <summary>The members of a group, or the folder window itself.</summary>
    public IReadOnlyList<Guid> FoldersIn(Guid windowOrGroup) => FindGroup(windowOrGroup)?.MemberIds ?? [windowOrGroup];

    public FolderWindowState CreateWindow(string directory, WindowBounds? detachedBounds = null)
    {
        var window = new FolderWindowState
        {
            Directory = NormalizeDirectory(directory),
            DetachedBounds = detachedBounds is { IsValidSize: true } bounds ? bounds : ComputeDefaultWindowBounds(_windows.Count)
        };
        _windows.Add(window);
        WindowOpened?.Invoke(window.Id);
        return window;
    }

    /// <summary>Closed by the user: no preset puts it anywhere any more, and the group it came from cannot be whole again.</summary>
    public void CloseWindow(Guid windowId)
    {
        Forget([windowId]);
        Close(windowId);
    }

    private void Close(Guid windowId)
    {
        Detach(windowId);
        if (_windows.RemoveAll(w => w.Id == windowId) > 0)
            WindowClosed?.Invoke(windowId);
    }

    public bool NavigateWindow(Guid windowId, string newDirectory)
    {
        if (FindWindow(windowId) is not { } window || string.IsNullOrWhiteSpace(newDirectory))
            return false;

        window.Directory = NormalizeDirectory(newDirectory);
        return true;
    }

    public bool UpdateDetachedBounds(Guid windowId, WindowBounds bounds)
    {
        // INVARIANT: Attached geometry must never overwrite a window's detached snapshot.
        if (FindWindow(windowId) is not { GroupId: null } window || !bounds.IsValidSize)
            return false;

        window.DetachedBounds = bounds;
        return true;
    }

    public bool UpdateGroupBounds(Guid groupId, WindowBounds bounds)
    {
        if (FindGroup(groupId) is not { } group || !bounds.IsValidSize)
            return false;

        group.GroupBounds = bounds;
        return true;
    }

    /// <summary>The open window of this folder, or a new one.</summary>
    public FolderWindowState SummonDirectory(string directory, Func<WindowBounds>? defaultBounds = null) =>
        _windows.Find(w => PathsEqual(w.Directory, directory)) ?? CreateWindow(directory, defaultBounds?.Invoke());

    // Groups

    /// <summary>Binds folders, as the user does: see <see cref="Forget"/>.</summary>
    public FolderGroupState Attach(IReadOnlyList<Guid> windowIds, PaneLayout? shape = null, WindowBounds? groupBounds = null, string? name = null)
    {
        Forget(Touched(windowIds));
        return Bind(windowIds, shape, groupBounds, name);
    }

    private FolderGroupState Bind(IReadOnlyList<Guid> windowIds, PaneLayout? shape, WindowBounds? groupBounds, string? name, Guid? id = null)
    {
        var members = windowIds.Distinct().Where(id => FindWindow(id) is not null).ToList();
        if (members.Count < 2)
            throw new ArgumentException("At least 2 distinct windows are required to attach a group.", nameof(windowIds));

        foreach (var member in members)
            Detach(member);
        var group = new FolderGroupState
        {
            Id = id ?? Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(name) ? $"Group ({members.Count})" : name.Trim(),
            GroupBounds = groupBounds is { IsValidSize: true } bounds ? bounds : new WindowBounds(80, 60, 1280, 820)
        };
        _groups.Add(group);
        SetMembers(group, members, shape);
        return group;
    }

    /// <summary>
    /// Brings a folder or group to another one. A group that is already on screen keeps its window; two free folders make a
    /// new group.
    /// </summary>
    public FolderGroupState Join(Guid source, Guid target, DropPlace place, Func<WindowBounds> newGroupBounds)
    {
        Forget(Touched([source, target]));
        var (members, shape) = Combine(source, target, place);
        var group = FindGroup(target) ?? FindGroup(source);
        if (group is null)
            return Bind(members, shape, newGroupBounds(), null);

        _groups.RemoveAll(g => g != group && (g.Id == source || g.Id == target));
        SetMembers(group, members, shape);
        return group;
    }

    /// <summary>Where the folders of the source would be in the target's window.</summary>
    public PaneRect PreviewJoin(Guid source, Guid target, DropPlace place)
    {
        if (place.Side == Side.Auto)
            return PaneRect.Whole;

        var (members, shape) = Combine(source, target, place);
        var moving = FoldersIn(source);
        return shape.Places().Where((_, i) => moving.Contains(members[i])).Aggregate((all, next) => all.Union(next));
    }

    private (List<Guid> Members, PaneLayout Shape) Combine(Guid source, Guid target, DropPlace place)
    {
        PaneLayout ShapeOf(Guid id) => FindGroup(id)?.Shape ?? new PaneLayout();
        if (place.Side == Side.Auto)
        {
            var (first, second) = FindGroup(target) is not null ? (target, source) : (source, target);
            var shape = ShapeOf(first);
            var members = FoldersIn(first).ToList();
            // Untouched so far: arrange everything anew. Otherwise keep what the user made and use the largest pane.
            var untouched = shape.ToString() == PaneLayout.Auto(members.Count).ToString();
            foreach (var folder in FoldersIn(second))
            {
                var places = shape.Places();
                var largest = Enumerable.Range(0, places.Count).MaxBy(i => Math.Round(places[i].Width * places[i].Height, 3));
                // Windows are wider than high.
                var side = places[largest].Width * 1.5 >= places[largest].Height ? Side.Right : Side.Bottom;
                (shape, var at) = shape.Insert(new PaneLayout(), side, largest);
                members.Insert(at, folder);
            }

            return untouched
                ? ([.. FoldersIn(first), .. FoldersIn(second)], PaneLayout.Auto(members.Count))
                : (members, shape);
        }

        var resting = FoldersIn(target).ToList();
        var beside = place.Beside is { } pane && resting.IndexOf(pane) is >= 0 and var index ? index : (int?)null;
        var (combined, start) = ShapeOf(target).Insert(ShapeOf(source), place.Side, beside);
        resting.InsertRange(start, FoldersIn(source));
        return (resting, combined);
    }

    private void SetMembers(FolderGroupState group, List<Guid> members, PaneLayout? shape)
    {
        group.MemberIds = members;
        group.Shape = PaneLayout.For(members.Count, shape);
        foreach (var member in members)
            FindWindow(member)!.GroupId = group.Id;
    }

    /// <summary>The user frees one folder: see <see cref="Forget"/>.</summary>
    public void DetachMember(Guid windowId)
    {
        Forget(Touched([windowId]));
        Detach(windowId);
    }

    /// <summary>The user takes a group apart: see <see cref="Forget"/>.</summary>
    public void DetachGroup(Guid groupId)
    {
        Forget(Touched([groupId]));
        Dissolve(groupId);
    }

    /// <summary>Frees one folder. A group that is left with a single folder frees that one too.</summary>
    private void Detach(Guid windowId)
    {
        if (FindWindow(windowId) is not { GroupId: { } groupId } window || FindGroup(groupId) is not { } group)
            return;

        group.Shape = group.Shape.Remove(group.MemberIds.IndexOf(windowId));
        group.MemberIds.Remove(windowId);
        window.GroupId = null;
        if (group.MemberIds.Count < 2)
            Dissolve(groupId);
    }

    private void Dissolve(Guid groupId)
    {
        if (FindGroup(groupId) is not { } group)
            return;

        foreach (var member in group.MemberIds)
            FindWindow(member)!.GroupId = null;
        _groups.Remove(group);
    }

    public void SetShape(Guid groupId, PaneLayout shape)
    {
        if (FindGroup(groupId) is { } group)
            group.Shape = PaneLayout.For(group.MemberIds.Count, shape);
    }

    /// <summary>The open group of exactly these folders.</summary>
    private FolderGroupState? FindGroupOf(IReadOnlyCollection<string> directories) => _groups.Find(g =>
        g.MemberIds.Count == directories.Count &&
        g.MemberIds.Select(id => FindWindow(id)!.Directory).ToHashSet(PathResolver.Comparer).SetEquals(directories));

    /// <summary>Gathers these folders into one window: open ones are reused, the others are opened.</summary>
    private FolderGroupState Gather(PresetItem item, string name, Func<WindowBounds> folderBounds, Func<WindowBounds> groupBounds)
    {
        if (FindGroupOf(item.Directories) is { } open)
        {
            SetMembers(open, open.MemberIds.OrderBy(id => item.Directories.FindIndex(d => PathsEqual(d, FindWindow(id)!.Directory))).ToList(), item.Shape);
            open.Name = name;
            return open;
        }

        var members = new List<Guid>();
        foreach (var directory in item.Directories)
            members.Add((_windows.Find(w => PathsEqual(w.Directory, directory) && !members.Contains(w.Id)) ?? CreateWindow(directory, folderBounds())).Id);
        return Bind(members, item.Shape, groupBounds(), name);
    }

    // Presets

    public bool IsCalled(Guid presetId) => _called.Exists(c => c.PresetId == presetId);

    /// <summary>The presets that use this folder, the one it follows last.</summary>
    public IReadOnlyList<Guid> UsesOf(Guid folder) =>
        _called.Where(c => c.Windows.Exists(w => w.Folders.Contains(folder))).Select(c => c.PresetId).ToList();

    /// <summary>The latest called preset that uses this folder: the folder sits where it put it.</summary>
    public FolderUse? TopUseOf(Guid folder)
    {
        for (var i = _called.Count - 1; i >= 0; i--)
        {
            if (_called[i].Windows.Find(w => w.Folders.Contains(folder)) is { } item)
                return new FolderUse(_called[i].PresetId, item);
        }

        return null;
    }

    /// <summary>The windows that show the folders this preset placed last.</summary>
    public IReadOnlyList<Guid> ShownBy(Guid presetId) => _windows
        .Where(w => TopUseOf(w.Id)?.PresetId == presetId)
        .Select(w => w.GroupId ?? w.Id)
        .Distinct().ToList();

    /// <summary>The windows that show this preset now, or null if not all of it is there.</summary>
    public IReadOnlyList<Guid>? FindShown(Preset preset)
    {
        var shown = preset.Items
            .Select(i => i.Directories.Count > 1
                ? FindGroupOf(i.Directories)?.Id
                : _windows.Find(w => w.GroupId is null && PathsEqual(w.Directory, i.Directories[0]))?.Id)
            .OfType<Guid>().ToList();
        return shown.Count == preset.Items.Count ? shown : null;
    }

    /// <summary>
    /// Opens, gathers and places the folders of a preset, and notes where they were before. Returns the windows that show
    /// them.
    /// </summary>
    /// <param name="isMinimised">Whether a folder window or group window is minimised now: sending home minimises it again.</param>
    public IReadOnlyList<Guid> Call(Preset preset, Func<WindowBounds> folderBounds, Func<WindowBounds> groupBounds, Func<Guid, bool>? isMinimised = null)
    {
        var before = new WorkspaceSnapshot(this, isMinimised);
        var windows = new List<CalledWindow>();
        foreach (var item in preset.Items)
        {
            if (item.Directories.Count > 1)
            {
                var group = Gather(item, preset.Name, folderBounds, groupBounds);
                UpdateGroupBounds(group.Id, item.Bounds);
                windows.Add(new CalledWindow { Id = group.Id, Folders = group.MemberIds.ToList(), Shape = group.Shape.Clone(), Bounds = group.GroupBounds, Name = group.Name });
            }
            else
            {
                var window = SummonDirectory(item.Directories[0], folderBounds);
                // Without a place of its own it stays where it is, in its group if it has one.
                if (item.Bounds.IsValidSize)
                    Detach(window.Id);
                UpdateDetachedBounds(window.Id, item.Bounds);
                windows.Add(new CalledWindow { Id = window.GroupId ?? window.Id, Folders = [window.Id], Bounds = window.DetachedBounds });
            }
        }

        Note(preset.Id, before, windows);
        return windows.Select(w => w.Id).Distinct().ToList();
    }

    /// <summary>What was recorded becomes a call of the new preset, so that the next press sends it home.</summary>
    public void NoteRecorded(Guid presetId, WorkspaceSnapshot before, IEnumerable<Guid> windows) => Note(presetId, before, windows
        .Distinct()
        .Select(id => FindGroup(id) is { } group
            ? new CalledWindow { Id = id, Folders = group.MemberIds.ToList(), Shape = group.Shape.Clone(), Bounds = group.GroupBounds, Name = group.Name }
            : FindWindow(id) is { } window ? new CalledWindow { Id = id, Folders = [id], Bounds = window.DetachedBounds } : null)
        .OfType<CalledWindow>().ToList());

    private void Note(Guid presetId, WorkspaceSnapshot before, List<CalledWindow> windows)
    {
        foreach (var folder in windows.SelectMany(w => w.Folders))
        {
            // Home is where the folder was before the first of the presets that use it now: a later call does not move it.
            if (_homes.Exists(h => h.Folder == folder))
                continue;

            var group = before.GroupOf(folder);
            _homes.Add(new FolderHome
            {
                Folder = folder,
                Bounds = before.BoundsOf(folder) ?? FindWindow(folder)!.DetachedBounds,
                Opened = !before.Had(folder),
                Minimised = before.WasMinimised(group?.Id ?? folder)
            });
            if (group is not null && !_homeGroups.Exists(h => h.Group.MemberIds.Contains(folder)))
                _homeGroups.Add(new HomeGroup { Group = group.Clone(), Minimised = before.WasMinimised(group.Id) });
        }

        // Called again: it comes on top, with what it does now.
        _called.RemoveAll(c => c.PresetId == presetId);
        _called.Add(new CalledPreset { PresetId = presetId, Windows = windows });
        DropUnusedHomes();
    }

    /// <summary>
    /// Sends a preset home. Each of its folders goes where the latest other preset that still uses it put it, and with
    /// none left, back to where it was before the first of them: in its old group once all of that is free again, or alone
    /// at its old place, or closed if it was not open. Moving, resizing and reshaping in the meantime do not stay. Folders
    /// that the user has bound or detached since are no longer the preset's: see <see cref="Forget"/>.
    /// </summary>
    public SentHome TakeBack(Guid presetId)
    {
        if (_called.Find(c => c.PresetId == presetId) is not { } call)
            return new SentHome([], false);

        var look = WorkspaceSnapshot.Look(this);
        var folders = call.Windows.SelectMany(w => w.Folders).Where(id => FindWindow(id) is not null).Distinct().ToList();
        var placed = folders.Where(id => TopUseOf(id)?.PresetId == presetId).ToList();
        _called.Remove(call);

        var free = folders.Where(id => UsesOf(id).Count == 0).ToList();
        foreach (var folder in free)
            Detach(folder);
        // Placed by another preset before this one: they go back to its windows.
        foreach (var item in placed.Except(free).Select(id => TopUseOf(id)!.Value.Item).Distinct())
            Place(item);

        var minimise = new List<Guid>();
        foreach (var folder in free)
        {
            if (_homes.Find(h => h.Folder == folder) is not { } home)
                continue;
            _homes.Remove(home);
            if (home.Opened)
            {
                Close(folder);
                continue;
            }

            FindWindow(folder)!.DetachedBounds = home.Bounds;
            if (home.Minimised && !_homeGroups.Exists(h => h.Group.MemberIds.Contains(folder)))
                minimise.Add(folder);
        }

        foreach (var home in _homeGroups.ToList())
        {
            if (home.Group.MemberIds.Exists(id => FindWindow(id) is null))
            {
                _homeGroups.Remove(home); // Closed: it cannot be whole again.
            }
            else if (home.Group.MemberIds.TrueForAll(id => UsesOf(id).Count == 0))
            {
                _homeGroups.Remove(home);
                PutTogether(home.Group.Id, home.Group.MemberIds, home.Group.Shape, home.Group.GroupBounds, home.Group.Name);
                if (home.Minimised)
                    minimise.Add(home.Group.Id);
            }
        }

        return new SentHome(minimise, WorkspaceSnapshot.Look(this) != look);
    }

    /// <summary>Puts the folders that a called window holds now back the way the call made it.</summary>
    private void Place(CalledWindow item)
    {
        var mine = item.Folders.Where(id => FindWindow(id) is not null && TopUseOf(id)?.Item == item).ToList();
        if (mine.Count == 1)
        {
            if (FindWindow(mine[0])!.GroupId is { } group && group != item.Id)
                Detach(mine[0]);
        }
        else if (mine.Count > 1)
        {
            var shape = item.Shape;
            foreach (var gone in item.Folders.Except(mine).Reverse())
                shape = shape.Remove(item.Folders.IndexOf(gone));
            PutTogether(item.Id, mine, shape, item.Bounds, item.Name);
        }
    }

    /// <summary>Makes this group hold exactly these folders, in this order and shape, at this place.</summary>
    private void PutTogether(Guid groupId, List<Guid> members, PaneLayout shape, WindowBounds bounds, string name)
    {
        if (FindGroup(groupId) is not { } group)
        {
            Bind(members, shape, bounds, name, groupId);
            return;
        }

        foreach (var member in members.Where(id => FindWindow(id)!.GroupId is { } other && other != groupId))
            Detach(member);
        foreach (var leaving in group.MemberIds.Except(members))
            FindWindow(leaving)!.GroupId = null;
        SetMembers(group, members.ToList(), shape);
        UpdateGroupBounds(groupId, bounds);
        group.Name = name;
    }

    /// <summary>
    /// The folders in the windows that a bind or detach of these windows changes: the folders on both sides, and the rest
    /// of a group that one of them leaves.
    /// </summary>
    private List<Guid> Touched(IEnumerable<Guid> windows) => windows
        .SelectMany(id => FindWindow(id) is { GroupId: { } group } ? FoldersIn(group) : FoldersIn(id))
        .Distinct().ToList();

    /// <summary>
    /// The user took these folders over: no called preset places them any more, and their old places and groups are
    /// forgotten. A folder that a call opened stays open. The next call notes where they are then as their home.
    /// </summary>
    private void Forget(IReadOnlyCollection<Guid> folders)
    {
        RemoveFromCalls(folders.Contains);
        _homes.RemoveAll(h => folders.Contains(h.Folder));
        _homeGroups.RemoveAll(h => h.Group.MemberIds.Exists(folders.Contains));
        DropUnusedHomes();
    }

    /// <summary>Takes folders out of the windows that calls made, and their panes out of the shapes.</summary>
    private void RemoveFromCalls(Predicate<Guid> gone)
    {
        foreach (var window in _called.SelectMany(c => c.Windows))
        {
            for (var i = window.Folders.Count - 1; i >= 0; i--)
            {
                if (!gone(window.Folders[i]))
                    continue;
                if (window.Folders.Count > 1)
                    window.Shape = window.Shape.Remove(i);
                window.Folders.RemoveAt(i);
            }
        }

        foreach (var call in _called)
            call.Windows.RemoveAll(w => w.Folders.Count == 0);
        _called.RemoveAll(c => c.Windows.Count == 0);
    }

    /// <summary>The preset no longer places anything; its folders stay where they are.</summary>
    private void LetGoOf(Guid presetId)
    {
        _called.RemoveAll(c => c.PresetId == presetId);
        DropUnusedHomes();
    }

    private void DropUnusedHomes()
    {
        var used = _called.SelectMany(c => c.Windows).SelectMany(w => w.Folders).ToHashSet();
        _homes.RemoveAll(h => !used.Contains(h.Folder));
        _homeGroups.RemoveAll(h => !h.Group.MemberIds.Exists(used.Contains));
    }

    /// <summary>Drops what refers to folders or presets that are gone, as after loading.</summary>
    private void Tidy()
    {
        _called.RemoveAll(c => FindPreset(c.PresetId) is null);
        foreach (var window in _called.SelectMany(c => c.Windows))
        {
            window.Folders = window.Folders.Distinct().ToList();
            window.Shape = PaneLayout.For(window.Folders.Count, window.Shape);
        }

        RemoveFromCalls(id => FindWindow(id) is null);
        // Called twice, from two sessions: the later one counts.
        for (var i = _called.Count - 1; i >= 0; i--)
        {
            if (_called.FindIndex(c => c.PresetId == _called[i].PresetId) < i)
                _called.RemoveAt(_called.FindIndex(c => c.PresetId == _called[i].PresetId));
        }

        _homes.RemoveAll(h => FindWindow(h.Folder) is null);
        _homes.RemoveAll(h => _homes.Find(other => other.Folder == h.Folder) != h);
        _homeGroups.RemoveAll(h => h.Group.MemberIds.Count < 2 || h.Group.MemberIds.Exists(id => FindWindow(id) is null));
        DropUnusedHomes();
    }

    /// <summary>Saves a preset. One with the same name is replaced and keeps its key.</summary>
    public Preset SavePreset(string name, List<PresetItem> items)
    {
        name = name.Trim();
        items = WorkspaceStorage.CleanItems(items);
        if (_presets.Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            existing.Items = items;
            LetGoOf(existing.Id);
            return existing;
        }

        var preset = new Preset { Name = name, Items = items };
        _presets.Add(preset);
        return preset;
    }

    public Preset? FindPreset(Guid id) => _presets.Find(p => p.Id == id);

    public void DeletePreset(Guid id)
    {
        _presets.RemoveAll(p => p.Id == id);
        LetGoOf(id);
    }

    /// <summary>Two presets cannot share a name, because saving looks them up by it.</summary>
    public bool RenamePreset(Guid id, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || FindPreset(id) is not { } preset || _presets.Exists(p => p != preset && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            return false;

        preset.Name = name;
        return true;
    }

    public string UnusedName(string name)
    {
        var result = name;
        for (var i = 2; _presets.Exists(p => string.Equals(p.Name, result, StringComparison.OrdinalIgnoreCase)); i++)
            result = $"{name} ({i})";
        return result;
    }

    public static string NormalizeDirectory(string directory)
    {
        if (PathResolver.IsThisPc(directory))
            return PathResolver.ThisPc;
        var trimmed = PathResolver.CompleteBareDrive(directory.Trim());
        if (string.IsNullOrEmpty(trimmed))
            return trimmed;

        try
        {
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            if (!string.Equals(full, root, PathResolver.Comparison))
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return full;
        }
        catch
        {
            return trimmed;
        }
    }

    public static bool PathsEqual(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;
        return string.Equals(NormalizeDirectory(a), NormalizeDirectory(b), PathResolver.Comparison);
    }

    public static WindowBounds ComputeDefaultWindowBounds(int index)
    {
        var offset = (index % 6) * 36;
        return new WindowBounds(100 + offset, 80 + offset, 900, 620);
    }
}
