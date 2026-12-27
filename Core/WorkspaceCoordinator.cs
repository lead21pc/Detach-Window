namespace FoldCall.Core;

/// <summary>Where folders join: beside one pane, beside the whole window if no pane is given, or wherever it fits best.</summary>
public readonly record struct DropPlace(Side Side, Guid? Beside = null);

/// <summary>Knows which folders are open, which of them are bound together, and where each one belongs.</summary>
public sealed class WorkspaceCoordinator
{
    private readonly List<FolderWindowState> _windows = new();
    private readonly List<FolderGroupState> _groups = new();
    private readonly List<CalledPreset> _called = new();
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
        coordinator._called.AddRange(state.Called);
        coordinator._presets.AddRange(state.Presets ?? []);
        coordinator.HiddenTools.UnionWith(state.HiddenTools);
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
        Called = [.. _called, .. _asleep?.Called ?? []],
        Presets = _presets.ToList(),
        HiddenTools = HiddenTools.ToList()
    };

    public void ClearActiveSession()
    {
        _windows.Clear();
        _groups.Clear();
        _called.Clear();
    }

    /// <summary>Started into the tray, the app keeps the windows of last time to itself until somebody asks for a window.</summary>
    public void PutToSleep()
    {
        _asleep = new() { Windows = _windows.ToList(), ActiveGroups = _groups.ToList(), Called = _called.ToList() };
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
        _called.AddRange(asleep.Called.Where(c => !_called.Exists(open => open.PresetId == c.PresetId)));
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
        return window;
    }

    public void CloseWindow(Guid windowId)
    {
        DetachMember(windowId);
        _windows.RemoveAll(w => w.Id == windowId);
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

    public FolderGroupState Attach(IReadOnlyList<Guid> windowIds, PaneLayout? shape = null, WindowBounds? groupBounds = null, string? name = null)
    {
        var members = windowIds.Distinct().Where(id => FindWindow(id) is not null).ToList();
        if (members.Count < 2)
            throw new ArgumentException("At least 2 distinct windows are required to attach a group.", nameof(windowIds));

        foreach (var member in members)
            DetachMember(member);
        var group = new FolderGroupState
        {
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
        var (members, shape) = Combine(source, target, place);
        var group = FindGroup(target) ?? FindGroup(source);
        if (group is null)
            return Attach(members, shape, newGroupBounds());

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

    /// <summary>Frees one folder. A group that is left with a single folder frees that one too.</summary>
    public void DetachMember(Guid windowId)
    {
        if (FindWindow(windowId) is not { GroupId: { } groupId } window || FindGroup(groupId) is not { } group)
            return;

        group.Shape = group.Shape.Remove(group.MemberIds.IndexOf(windowId));
        group.MemberIds.Remove(windowId);
        window.GroupId = null;
        if (group.MemberIds.Count < 2)
            DetachGroup(groupId);
    }

    public void DetachGroup(Guid groupId)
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
        return Attach(members, item.Shape, groupBounds(), name);
    }

    // Presets

    /// <summary>What a preset called, as long as some of it is still there.</summary>
    public CalledPreset? FindCalled(Guid presetId) =>
        _called.Find(c => c.PresetId == presetId && c.Windows.Exists(id => FindWindow(id) is not null || FindGroup(id) is not null));

    public void NoteCalled(CalledPreset called)
    {
        _called.RemoveAll(c => c.PresetId == called.PresetId);
        _called.Add(called);
    }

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

    /// <summary>Opens, gathers and places the folders of a preset, and notes how to send them home.</summary>
    public CalledPreset Call(Preset preset, Func<WindowBounds> folderBounds, Func<WindowBounds> groupBounds)
    {
        var before = new WorkspaceSnapshot(this);
        var shown = new List<Guid>();
        foreach (var item in preset.Items)
        {
            if (item.Directories.Count > 1)
            {
                var group = Gather(item, preset.Name, folderBounds, groupBounds);
                UpdateGroupBounds(group.Id, item.Bounds);
                shown.Add(group.Id);
            }
            else
            {
                var window = SummonDirectory(item.Directories[0], folderBounds);
                if (item.Bounds.IsValidSize)
                    DetachMember(window.Id);
                UpdateDetachedBounds(window.Id, item.Bounds);
                shown.Add(window.GroupId ?? window.Id);
            }
        }

        var called = before.WayBack(preset.Id, shown);
        // Called again while part of it was still there: the way back is still the one from the first time.
        if (FindCalled(preset.Id) is { } earlier)
        {
            called.Opened = called.Opened.Union(earlier.Opened).ToList();
            called.Groups = [.. earlier.Groups, .. called.Groups.Where(g => earlier.Groups.TrueForAll(e => e.Id != g.Id))];
            called.Minimised = earlier.Minimised;
            foreach (var (id, home) in earlier.Homes)
                called.Homes[id] = home;
            foreach (var id in called.Opened)
                called.Homes.Remove(id);
        }

        NoteCalled(called);
        return called;
    }

    /// <summary>
    /// Sends everything home: what was opened closes, the rest returns to its place and its group. Folders that the user has
    /// bound to others in the meantime stay there.
    /// </summary>
    public void TakeBack(CalledPreset called)
    {
        _called.RemoveAll(c => c.PresetId == called.PresetId);
        foreach (var id in called.Windows)
            DetachGroup(id);
        foreach (var (id, home) in called.Homes)
            UpdateDetachedBounds(id, home);
        foreach (var id in called.Opened.Where(id => FindWindow(id) is { GroupId: null }))
            CloseWindow(id);
        foreach (var group in called.Groups)
            BindAgain(group);
    }

    private void BindAgain(FolderGroupState was)
    {
        var current = FindGroup(was.Id);
        // Somebody else has joined since, so this is another group now.
        if (current?.MemberIds.Except(was.MemberIds).Any() == true)
            return;

        var shape = was.Shape;
        var members = was.MemberIds.ToList();
        foreach (var gone in was.MemberIds.Where(id => FindWindow(id) is not { } w || (w.GroupId is not null && w.GroupId != was.Id)))
        {
            shape = shape.Remove(members.IndexOf(gone));
            members.Remove(gone);
        }

        if (members.Count < 2)
            return;
        if (current is null)
            _groups.Add(current = was.Clone());
        SetMembers(current, members, shape);
    }

    /// <summary>Saves a preset. One with the same name is replaced and keeps its key.</summary>
    public Preset SavePreset(string name, List<PresetItem> items)
    {
        name = name.Trim();
        items = WorkspaceStorage.CleanItems(items);
        if (_presets.Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            existing.Items = items;
            _called.RemoveAll(c => c.PresetId == existing.Id);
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
        _called.RemoveAll(c => c.PresetId == id);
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
