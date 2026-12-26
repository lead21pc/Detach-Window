namespace FolderWorkspace.Core;

public readonly record struct GridDimensions(int Columns, int Rows);

public sealed record DetachResult(
    IReadOnlyList<FolderWindowState> RestoredWindows,
    FolderGroupState? UpdatedGroup,
    bool GroupDissolved,
    Guid DissolvedGroupId);

public sealed record AttachResult(
    FolderGroupState Group,
    IReadOnlyList<Guid> DissolvedOtherGroupIds,
    IReadOnlyList<FolderGroupState> UpdatedOtherGroups);

public sealed record SummonDirectoryResult(
    FolderWindowState Window,
    bool CreatedNew,
    FolderGroupState? OwningGroup);

public sealed record SummonGroupResult(
    FolderGroupState Group,
    IReadOnlyList<FolderWindowState> GatheredWindows,
    IReadOnlyList<Guid> NewlyCreatedWindowIds,
    IReadOnlyList<Guid> DissolvedOtherGroupIds,
    IReadOnlyList<FolderGroupState> UpdatedOtherGroups,
    bool LayoutReapplied = false);

public sealed class WorkspaceCoordinator
{
    public const double MinRatio = 0.15;

    private readonly List<FolderWindowState> _windows = new();
    private readonly List<FolderGroupState> _groups = new();
    private readonly List<SavedGroupPreset> _presets = new();
    private readonly List<SavedMacro> _macros = new();
    private readonly List<HotkeyBinding> _hotkeys = new();

    public string Theme { get; set; } = "System";
    public bool InterceptWinE { get; set; }
    public GlassKind Glass { get; set; } = GlassKind.Blur;
    public double GlassOpacity { get; set; } = WorkspacePersistedState.DefaultGlassOpacity;
    public bool ShowHiddenFiles { get; set; } = OperatingSystem.IsWindows();
    public IReadOnlyList<FolderWindowState> Windows => _windows;
    public IReadOnlyList<FolderGroupState> ActiveGroups => _groups;
    public IReadOnlyList<SavedGroupPreset> SavedPresets => _presets;
    public IReadOnlyList<SavedMacro> Macros => _macros;
    public HashSet<string> HiddenTools { get; } = new();
    public IReadOnlyList<HotkeyBinding> Hotkeys => _hotkeys;

    public static WorkspaceCoordinator FromState(WorkspacePersistedState state)
    {
        var coordinator = new WorkspaceCoordinator
        {
            Theme = state.Theme is "Light" or "Dark" ? state.Theme : "System",
            InterceptWinE = state.InterceptWinE,
            Glass = state.Glass,
            GlassOpacity = state.GlassOpacity,
            ShowHiddenFiles = state.ShowHiddenFiles
        };
        coordinator._windows.AddRange(state.Windows);
        coordinator._groups.AddRange(state.ActiveGroups);
        coordinator._presets.AddRange(state.SavedPresets);
        coordinator._macros.AddRange(state.Macros);
        coordinator.HiddenTools.UnionWith(state.HiddenTools);
        coordinator._hotkeys.AddRange(state.Hotkeys);
        return coordinator;
    }

    public WorkspacePersistedState ToPersistedState() => new()
    {
        Theme = Theme,
        InterceptWinE = InterceptWinE,
        Glass = Glass,
        GlassOpacity = GlassOpacity,
        ShowHiddenFiles = ShowHiddenFiles,
        Windows = _windows.ToList(),
        ActiveGroups = _groups.ToList(),
        SavedPresets = _presets.ToList(),
        Macros = _macros.ToList(),
        HiddenTools = HiddenTools.ToList(),
        Hotkeys = _hotkeys.ToList()
    };

    public void ClearActiveSession()
    {
        _windows.Clear();
        _groups.Clear();
    }

    public FolderWindowState? FindWindow(Guid windowId) => _windows.FirstOrDefault(w => w.Id == windowId);
    public FolderGroupState? FindGroup(Guid groupId) => _groups.FirstOrDefault(g => g.Id == groupId);

    public FolderWindowState CreateWindow(string directory, WindowBounds? detachedBounds = null)
    {
        var bounds = detachedBounds is { IsValidSize: true } b
            ? b
            : ComputeDefaultWindowBounds(_windows.Count);

        var win = new FolderWindowState
        {
            Id = Guid.NewGuid(),
            Directory = NormalizeDirectory(directory),
            DetachedBounds = bounds
        };
        _windows.Add(win);
        return win;
    }

    public DetachResult? CloseWindow(Guid windowId)
    {
        var win = FindWindow(windowId);
        if (win is null)
            return null;

        DetachResult? detachResult = null;
        if (win.GroupId is Guid groupId)
        {
            detachResult = DetachMember(groupId, windowId);
        }

        _windows.Remove(win);
        return detachResult;
    }

    public bool NavigateWindow(Guid windowId, string newDirectory)
    {
        var win = FindWindow(windowId);
        if (win is null || string.IsNullOrWhiteSpace(newDirectory))
            return false;

        win.Directory = NormalizeDirectory(newDirectory);
        return true;
    }

    public bool UpdateDetachedBounds(Guid windowId, WindowBounds bounds)
    {
        var win = FindWindow(windowId);
        // INVARIANT: Attached geometry must never overwrite a window's detached snapshot.
        if (win is null || win.GroupId is not null || !bounds.IsValidSize)
            return false;

        win.DetachedBounds = bounds;
        return true;
    }

    public bool UpdateGroupBounds(Guid groupId, WindowBounds bounds)
    {
        var group = FindGroup(groupId);
        if (group is null || !bounds.IsValidSize)
            return false;

        group.GroupBounds = bounds;
        return true;
    }

    public AttachResult AttachWindows(
        IReadOnlyList<Guid> windowIds,
        WorkspaceLayoutKind layout,
        WindowBounds? groupBounds = null,
        string? name = null)
    {
        var members = windowIds
            .Distinct()
            .Select(FindWindow)
            .Where(w => w is not null)
            .Cast<FolderWindowState>()
            .ToList();

        if (members.Count < 2)
            throw new ArgumentException("At least 2 distinct windows are required to attach a group.", nameof(windowIds));

        var dissolvedOthers = new List<Guid>();
        var updatedOthers = new List<FolderGroupState>();
        RemoveFromExistingGroups(members, dissolvedOthers, updatedOthers);

        var dims = ComputeGridDimensions(layout, members.Count);
        var group = new FolderGroupState
        {
            Id = Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(name) ? $"Group ({members.Count})" : name.Trim(),
            MemberIds = members.Select(m => m.Id).ToList(),
            Layout = layout,
            GroupBounds = groupBounds is { IsValidSize: true } gb ? gb : new WindowBounds(80, 60, 1280, 820),
            ColumnRatios = Enumerable.Repeat(1.0, dims.Columns).ToList(),
            RowRatios = Enumerable.Repeat(1.0, dims.Rows).ToList()
        };

        foreach (var member in members)
            member.GroupId = group.Id;

        _groups.Add(group);
        return new AttachResult(group, dissolvedOthers, updatedOthers);
    }

    public AttachResult AddWindowToGroup(Guid groupId, Guid windowId)
    {
        var group = FindGroup(groupId) ?? throw new KeyNotFoundException($"Group {groupId} not found.");
        var win = FindWindow(windowId) ?? throw new KeyNotFoundException($"Window {windowId} not found.");

        var dissolvedOthers = new List<Guid>();
        var updatedOthers = new List<FolderGroupState>();

        if (win.GroupId == groupId)
            return new AttachResult(group, dissolvedOthers, updatedOthers);

        if (win.GroupId is not null)
            RemoveFromExistingGroups(new[] { win }, dissolvedOthers, updatedOthers);

        group.MemberIds.Add(win.Id);
        win.GroupId = group.Id;
        NormalizeRatiosForGroup(group);

        return new AttachResult(group, dissolvedOthers, updatedOthers);
    }

    public DetachResult DetachMember(Guid groupId, Guid windowId)
    {
        var group = FindGroup(groupId);
        if (group is null || !group.MemberIds.Contains(windowId))
            return new DetachResult(Array.Empty<FolderWindowState>(), group, false, Guid.Empty);

        var restored = new List<FolderWindowState>();
        group.MemberIds.Remove(windowId);
        var detachedWin = FindWindow(windowId);
        if (detachedWin is not null)
        {
            detachedWin.GroupId = null;
            restored.Add(detachedWin);
        }

        if (group.MemberIds.Count < 2)
        {
            foreach (var remainingId in group.MemberIds.ToList())
            {
                var remainingWin = FindWindow(remainingId);
                if (remainingWin is not null)
                {
                    remainingWin.GroupId = null;
                    restored.Add(remainingWin);
                }
            }
            group.MemberIds.Clear();
            _groups.Remove(group);
            return new DetachResult(restored, null, GroupDissolved: true, group.Id);
        }

        NormalizeRatiosForGroup(group);
        return new DetachResult(restored, group, GroupDissolved: false, Guid.Empty);
    }

    public DetachResult DetachGroup(Guid groupId)
    {
        var group = FindGroup(groupId);
        if (group is null)
            return new DetachResult(Array.Empty<FolderWindowState>(), null, false, Guid.Empty);

        var restored = new List<FolderWindowState>();
        foreach (var memberId in group.MemberIds)
        {
            var win = FindWindow(memberId);
            if (win is not null)
            {
                win.GroupId = null;
                restored.Add(win);
            }
        }

        group.MemberIds.Clear();
        _groups.Remove(group);
        return new DetachResult(restored, null, GroupDissolved: true, group.Id);
    }

    public bool SetGroupLayout(Guid groupId, WorkspaceLayoutKind layout)
    {
        var group = FindGroup(groupId);
        if (group is null)
            return false;

        group.Layout = layout;
        ResetGroupRatios(groupId);
        return true;
    }

    public bool ResetGroupRatios(Guid groupId)
    {
        var group = FindGroup(groupId);
        if (group is null)
            return false;

        var dims = ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        group.ColumnRatios = Enumerable.Repeat(1.0, dims.Columns).ToList();
        group.RowRatios = Enumerable.Repeat(1.0, dims.Rows).ToList();
        return true;
    }

    public bool UpdateColumnRatios(Guid groupId, IReadOnlyList<double> ratios)
    {
        var group = FindGroup(groupId);
        if (group is null)
            return false;

        var dims = ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        group.ColumnRatios = ClampRatios(ratios, dims.Columns);
        return true;
    }

    public bool UpdateRowRatios(Guid groupId, IReadOnlyList<double> ratios)
    {
        var group = FindGroup(groupId);
        if (group is null)
            return false;

        var dims = ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        group.RowRatios = ClampRatios(ratios, dims.Rows);
        return true;
    }

    public SummonDirectoryResult SummonDirectory(string directory, Func<WindowBounds>? defaultBoundsFactory = null)
    {
        var norm = NormalizeDirectory(directory);
        var existing = _windows.FirstOrDefault(w => PathsEqual(w.Directory, norm));
        if (existing is not null)
        {
            var owningGroup = existing.GroupId is Guid gid ? FindGroup(gid) : null;
            return new SummonDirectoryResult(existing, CreatedNew: false, owningGroup);
        }

        var bounds = defaultBoundsFactory?.Invoke() ?? ComputeDefaultWindowBounds(_windows.Count);
        var created = CreateWindow(norm, bounds);
        return new SummonDirectoryResult(created, CreatedNew: true, OwningGroup: null);
    }

    public SummonGroupResult SummonGroup(
        IReadOnlyList<string> directories,
        WorkspaceLayoutKind layout,
        Func<int, WindowBounds>? defaultBoundsFactory = null,
        Func<WindowBounds>? defaultGroupBoundsFactory = null,
        string? name = null,
        IReadOnlyList<double>? columnRatios = null,
        IReadOnlyList<double>? rowRatios = null)
    {
        var distinctDirs = directories
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(NormalizeDirectory)
            .Distinct(PathResolver.Comparer)
            .ToList();

        if (distinctDirs.Count < 2)
            throw new ArgumentException("At least 2 distinct directories are required to summon a group.", nameof(directories));

        if (FindGroupWithExactDirectories(distinctDirs) is { } openGroup)
            return ReuseOpenGroup(openGroup, layout, name, columnRatios, rowRatios);

        var gathered = new List<FolderWindowState>();
        var newlyCreatedIds = new List<Guid>();

        for (var i = 0; i < distinctDirs.Count; i++)
        {
            var dir = distinctDirs[i];
            var existing = _windows.FirstOrDefault(w => PathsEqual(w.Directory, dir) && !gathered.Contains(w));
            if (existing is not null)
            {
                gathered.Add(existing);
            }
            else
            {
                var bounds = defaultBoundsFactory?.Invoke(i) ?? ComputeDefaultWindowBounds(_windows.Count);
                var created = CreateWindow(dir, bounds);
                gathered.Add(created);
                newlyCreatedIds.Add(created.Id);
            }
        }

        var attach = AttachWindows(
            gathered.Select(w => w.Id).ToList(),
            layout,
            defaultGroupBoundsFactory?.Invoke(),
            name);

        if (columnRatios is { Count: > 0 })
            UpdateColumnRatios(attach.Group.Id, columnRatios);
        if (rowRatios is { Count: > 0 })
            UpdateRowRatios(attach.Group.Id, rowRatios);

        return new SummonGroupResult(
            attach.Group,
            gathered,
            newlyCreatedIds,
            attach.DissolvedOtherGroupIds,
            attach.UpdatedOtherGroups);
    }

    private FolderGroupState? FindGroupWithExactDirectories(IReadOnlyCollection<string> normalizedDirectories)
    {
        return _groups.FirstOrDefault(g =>
            g.MemberIds.Count == normalizedDirectories.Count &&
            g.MemberIds
                .Select(id => NormalizeDirectory(FindWindow(id)?.Directory ?? string.Empty))
                .ToHashSet(PathResolver.Comparer)
                .SetEquals(normalizedDirectories));
    }

    /// <summary>
    /// The requested group is already open, so keep it (and its bounds) instead of rebuilding it.
    /// Its current arrangement is only replaced when saved ratios are supplied, i.e. a preset is being restored.
    /// </summary>
    private SummonGroupResult ReuseOpenGroup(
        FolderGroupState group,
        WorkspaceLayoutKind layout,
        string? name,
        IReadOnlyList<double>? columnRatios,
        IReadOnlyList<double>? rowRatios)
    {
        var restoresSavedArrangement = columnRatios is { Count: > 0 } || rowRatios is { Count: > 0 };
        if (restoresSavedArrangement)
        {
            SetGroupLayout(group.Id, layout);
            if (columnRatios is { Count: > 0 })
                UpdateColumnRatios(group.Id, columnRatios);
            if (rowRatios is { Count: > 0 })
                UpdateRowRatios(group.Id, rowRatios);
            if (!string.IsNullOrWhiteSpace(name))
                group.Name = name.Trim();
        }

        return new SummonGroupResult(
            group,
            group.MemberIds.Select(FindWindow).OfType<FolderWindowState>().ToList(),
            Array.Empty<Guid>(),
            Array.Empty<Guid>(),
            Array.Empty<FolderGroupState>(),
            LayoutReapplied: restoresSavedArrangement);
    }

    public SavedGroupPreset SavePreset(string name, WorkspaceLayoutKind layout, IReadOnlyList<string> directories, IReadOnlyList<double>? colRatios = null, IReadOnlyList<double>? rowRatios = null)
    {
        var cleanDirs = directories
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(NormalizeDirectory)
            .Distinct(PathResolver.Comparer)
            .ToList();

        if (cleanDirs.Count < 2)
            throw new ArgumentException("A saved group preset requires at least 2 distinct directories.", nameof(directories));

        var existing = _presets.FirstOrDefault(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.Layout = layout;
            existing.Directories = cleanDirs;
            existing.ColumnRatios = colRatios?.ToList() ?? new();
            existing.RowRatios = rowRatios?.ToList() ?? new();
            return existing;
        }

        var preset = new SavedGroupPreset
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Layout = layout,
            Directories = cleanDirs,
            ColumnRatios = colRatios?.ToList() ?? new(),
            RowRatios = rowRatios?.ToList() ?? new()
        };
        _presets.Add(preset);
        return preset;
    }

    public bool DeletePreset(Guid presetId)
    {
        var preset = _presets.FirstOrDefault(p => p.Id == presetId);
        return preset is not null && _presets.Remove(preset);
    }

    public void AddMacro(SavedMacro macro) => _macros.Add(macro);

    public void DeleteMacro(Guid macroId) => _macros.RemoveAll(m => m.Id == macroId);

    /// <summary>Renames a macro or a preset. Two presets cannot share a name, because saving looks them up by it.</summary>
    public bool Rename(Guid macroOrPresetId, string name)
    {
        name = name.Trim();
        if (name.Length == 0)
            return false;

        if (_macros.Find(m => m.Id == macroOrPresetId) is { } macro)
        {
            macro.Name = name;
            return true;
        }

        if (_presets.Find(p => p.Id == macroOrPresetId) is not { } preset ||
            _presets.Any(p => p != preset && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        preset.Name = name;
        return true;
    }

    public void AddOrUpdateHotkey(HotkeyBinding binding)
    {
        var idx = _hotkeys.FindIndex(h => h.Id == binding.Id);
        if (idx >= 0)
            _hotkeys[idx] = binding;
        else
            _hotkeys.Add(binding);
    }

    public bool RemoveHotkey(Guid hotkeyId)
    {
        var existing = _hotkeys.FirstOrDefault(h => h.Id == hotkeyId);
        return existing is not null && _hotkeys.Remove(existing);
    }

    public static GridDimensions ComputeGridDimensions(WorkspaceLayoutKind layout, int count)
    {
        var safeCount = Math.Max(1, count);
        var cols = layout switch
        {
            WorkspaceLayoutKind.Horizontal => safeCount,
            WorkspaceLayoutKind.Vertical => 1,
            _ => Math.Max(2, (int)Math.Ceiling(Math.Sqrt(safeCount)))
        };

        if (layout == WorkspaceLayoutKind.AutoGrid && safeCount == 1)
            cols = 1;

        var rows = (int)Math.Ceiling((double)safeCount / cols);
        return new GridDimensions(cols, rows);
    }

    public static string NormalizeDirectory(string directory)
    {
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

    private void RemoveFromExistingGroups(
        IEnumerable<FolderWindowState> members,
        List<Guid> dissolvedOthers,
        List<FolderGroupState> updatedOthers)
    {
        var affectedGroupIds = members
            .Where(m => m.GroupId is not null)
            .Select(m => m.GroupId!.Value)
            .Distinct()
            .ToList();

        var memberIdSet = members.Select(m => m.Id).ToHashSet();

        foreach (var groupId in affectedGroupIds)
        {
            var group = FindGroup(groupId);
            if (group is null)
                continue;

            foreach (var mid in memberIdSet)
            {
                if (group.MemberIds.Remove(mid))
                {
                    var m = FindWindow(mid);
                    if (m is not null)
                        m.GroupId = null;
                }
            }

            if (group.MemberIds.Count < 2)
            {
                foreach (var remainingId in group.MemberIds.ToList())
                {
                    var remainingWin = FindWindow(remainingId);
                    if (remainingWin is not null)
                        remainingWin.GroupId = null;
                }
                group.MemberIds.Clear();
                _groups.Remove(group);
                dissolvedOthers.Add(group.Id);
            }
            else
            {
                NormalizeRatiosForGroup(group);
                updatedOthers.Add(group);
            }
        }
    }

    private static void NormalizeRatiosForGroup(FolderGroupState group)
    {
        var dims = ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        group.ColumnRatios = ResizeRatios(group.ColumnRatios, dims.Columns);
        group.RowRatios = ResizeRatios(group.RowRatios, dims.Rows);
    }

    private static List<double> ResizeRatios(IReadOnlyList<double> existing, int targetCount)
    {
        if (existing.Count == targetCount)
            return ClampRatios(existing, targetCount);

        var result = new List<double>(targetCount);
        for (var i = 0; i < targetCount; i++)
            result.Add(i < existing.Count && existing[i] >= MinRatio ? existing[i] : 1.0);
        return result;
    }

    private static List<double> ClampRatios(IReadOnlyList<double> ratios, int targetCount)
    {
        var result = new List<double>(targetCount);
        for (var i = 0; i < targetCount; i++)
        {
            var value = i < ratios.Count && double.IsFinite(ratios[i]) ? ratios[i] : 1.0;
            result.Add(Math.Max(MinRatio, value));
        }
        return result;
    }

    public static WindowBounds ComputeDefaultWindowBounds(int index)
    {
        var offset = (index % 6) * 36;
        return new WindowBounds(100 + offset, 80 + offset, 900, 620);
    }
}
