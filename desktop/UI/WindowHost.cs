using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Threading;
using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using FolderWorkspace.Platform;

namespace FolderWorkspace.UI;

/// <summary>Keeps the windows on screen in step with the workspace: one per free folder and one per group.</summary>
public sealed class WindowHost
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly Action _onExit;
    private readonly IHotkeyHost _hotkeyHost;
    private readonly WinEHookHost? _winEHook;
    private readonly AppTray _tray;
    private readonly Dictionary<Guid, GlassWindow> _windows = new();
    private readonly Dictionary<Guid, FolderPane> _panes = new();
    private IReadOnlyDictionary<Guid, string> _hotkeyErrors = new Dictionary<Guid, string>();
    private HotkeyWindow? _hotkeyWindow;
    private readonly Dictionary<Guid, PlayedMacro> _played = new();
    private MacroRecorder? _recorder;
    private Guid? _bindSource;
    private bool _exiting;

    public WindowHost(WorkspaceCoordinator coordinator, Action onExit)
    {
        _coordinator = coordinator;
        _onExit = onExit;
        _hotkeyHost = HotkeyHosts.Create();
        _hotkeyHost.HotkeyPressed += (_, id) => Dispatcher.UIThread.Post(() => OnHotkeyPressed(id));

        if (OperatingSystem.IsWindows())
        {
            _winEHook = new WinEHookHost();
            _winEHook.WinEPressed += (_, _) => Dispatcher.UIThread.Post(OnWinEPressed);
        }

        _tray = new AppTray(this);
        ApplyTheme();
    }

    /// <summary>Raised when binding starts, stops, or moves on to a new group.</summary>
    public event Action? BindingChanged;

    /// <summary>Raised when presets, macros or recording change, so title bars and the tray menu can follow.</summary>
    public event Action? ButtonsChanged;

    public IReadOnlyCollection<GlassWindow> Windows => _windows.Values;

    public void InitializeOnStartup(StartupCommand startup)
    {
        // Every session starts clean; settings, presets and hotkeys are kept.
        _coordinator.ClearActiveSession();
        if (!startup.StartInTray)
            OpenFolder(ResolveInitialDirectory(startup.TargetDirectory), new WindowBounds(120, 90, 900, 620));

        SaveState();
        RebindHotkeys();
        if (_hotkeyErrors.Count > 0)
        {
            var inactive = _coordinator.Hotkeys.Where(h => _hotkeyErrors.ContainsKey(h.Id)).Select(h => _hotkeyErrors[h.Id]).ToList();
            foreach (var pane in _panes.Values)
                pane.ReportError(FileOperationService.SummarizeErrors(inactive), "Some global hotkeys are inactive");
        }

        if (_coordinator.InterceptWinE)
            _winEHook?.TrySetEnabled(true, out _);
    }

    /// <summary>Another start of the app handed its folder over. Called on the pipe's thread.</summary>
    public void DispatchExternalActivation(StartupCommand command)
    {
        if (_exiting || command.StartInTray)
            return;

        // Checked away from the UI and pipe threads: an unreachable network path can take many seconds.
        _ = Task.Run(() =>
        {
            var target = !string.IsNullOrWhiteSpace(command.TargetDirectory) && Directory.Exists(command.TargetDirectory)
                ? command.TargetDirectory
                : null;

            Dispatcher.UIThread.Post(() =>
            {
                if (_exiting)
                    return;
                if (target is not null)
                    SummonDirectory(target);
                else
                    FocusOrOpenNewWindow();
            });
        });
    }

    public void FocusOrOpenNewWindow()
    {
        if (_exiting)
            return;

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

    private void OpenFolder(string directory, WindowBounds? bounds = null)
    {
        var state = _coordinator.CreateWindow(directory, bounds ?? DefaultFolderBounds());
        Sync();
        Summon(state.Id);
        SaveState();
    }

    public void SummonDirectory(string directory)
    {
        var result = _coordinator.SummonDirectory(directory, DefaultFolderBounds);
        Sync();
        Summon(result.OwningGroup?.Id ?? result.Window.Id);
        SaveState();
    }

    public void SummonGroup(
        IReadOnlyList<string> directories,
        WorkspaceLayoutKind layout,
        string? name = null,
        IReadOnlyList<double>? columnRatios = null,
        IReadOnlyList<double>? rowRatios = null)
    {
        RecordFreePlaces();
        var result = _coordinator.SummonGroup(
            directories,
            layout,
            _ => DefaultFolderBounds(),
            () => DefaultGroupBounds(null),
            name,
            columnRatios,
            rowRatios);

        Sync(result.LayoutReapplied ? result.Group.Id : null);
        Summon(result.Group.Id);
        SaveState();
    }

    // Binding: press the button in one window, then click the others.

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

    /// <summary>The user clicked this window while binding: its folders join at once, and binding goes on.</summary>
    public void Pick(GlassWindow picked)
    {
        if (_bindSource is not { } source || !CanBePicked(picked))
            return;

        RecordFreePlaces();
        // An existing group takes the others in; two free folders make a new one.
        var group = _coordinator.FindGroup(source) ?? _coordinator.FindGroup(picked.Id);
        if (group is null)
        {
            group = _coordinator.AttachWindows([source, picked.Id], WorkspaceLayoutKind.AutoGrid, DefaultGroupBounds(picked)).Group;
        }
        else
        {
            foreach (var folder in FoldersIn(source).Concat(FoldersIn(picked.Id)).Except(group.MemberIds).ToList())
                _coordinator.AddWindowToGroup(group.Id, folder);
        }

        Sync();
        Summon(group.Id);
        SaveState();
        SetBindSource(group.Id);
    }

    private List<Guid> FoldersIn(Guid windowOrGroup) => _coordinator.FindGroup(windowOrGroup)?.MemberIds.ToList() ?? [windowOrGroup];

    public void AddFolderToGroup(Guid groupId, string directory)
    {
        var window = _coordinator.CreateWindow(directory, DefaultFolderBounds());
        _coordinator.AddWindowToGroup(groupId, window.Id);
        Sync();
        SaveState();
    }

    public void DetachMember(Guid windowId)
    {
        if (_coordinator.FindWindow(windowId)?.GroupId is not { } groupId)
            return;
        _coordinator.DetachMember(groupId, windowId);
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
        _coordinator.CloseWindow(windowId);
        Sync();
        SaveState();
    }

    public void SetGroupLayout(Guid groupId, WorkspaceLayoutKind layout)
    {
        _coordinator.SetGroupLayout(groupId, layout);
        Sync(rebuildGroup: groupId);
        SaveState();
    }

    public void ResetGroupRatios(Guid groupId)
    {
        _coordinator.ResetGroupRatios(groupId);
        Sync(rebuildGroup: groupId);
        SaveState();
    }

    /// <summary>Null when the group has fewer than two different folders.</summary>
    public SavedGroupPreset? SavePreset(Guid groupId, string name)
    {
        if (_coordinator.FindGroup(groupId) is not { } group)
            return null;

        var directories = group.MemberIds
            .Select(id => _coordinator.FindWindow(id)?.Directory)
            .OfType<string>()
            .Distinct(PathResolver.Comparer)
            .ToList();
        if (directories.Count < 2)
            return null;

        var preset = _coordinator.SavePreset(name, group.Layout, directories, group.ColumnRatios, group.RowRatios);
        group.Name = preset.Name;
        (_windows[groupId] as GroupWindow)?.UpdateTitle();
        SaveState();
        ButtonsChanged?.Invoke();
        return preset;
    }

    // Buttons made by the user: presets and macros.

    /// <summary>What a macro changed when it was played, which is what playing it again takes back.</summary>
    private sealed record PlayedMacro(List<Guid> Windows, List<Guid> Opened, Dictionary<Guid, WindowBounds> Homes);

    /// <summary>A preset is a macro with one window whose place is not fixed.</summary>
    public IReadOnlyList<SavedMacro> Buttons =>
    [
        .. _coordinator.SavedPresets.Select(p => new SavedMacro
        {
            Id = p.Id,
            Name = p.Name,
            Items = [new MacroItem { Directories = p.Directories, Layout = p.Layout, ColumnRatios = p.ColumnRatios, RowRatios = p.RowRatios }]
        }),
        .. _coordinator.Macros
    ];

    public bool IsRecording => _recorder is not null;

    /// <summary>Starts recording, or stops it and turns what was done into a button.</summary>
    public void ToggleRecording(GlassWindow window)
    {
        foreach (var open in _windows.Values)
            open.RecordBoundsNow();

        if (_recorder is null)
        {
            _recorder = new MacroRecorder(_coordinator);
            window.SetStatus("Recording: open, bind and arrange folders, then press the button again.");
        }
        else
        {
            var items = _recorder.ChangedWindows();
            _recorder = null;
            if (items.Count == 0)
            {
                window.SetStatus("Nothing was opened, bound or moved, so there is nothing to save.");
            }
            else
            {
                var macro = new SavedMacro { Name = MacroRecorder.SuggestName(items), Items = items };
                _coordinator.AddMacro(macro);
                SaveState();
                window.SetStatus($"'{macro.Name}' is now a button on the title bar. Rename it in the settings.");
            }
        }

        ButtonsChanged?.Invoke();
    }

    /// <summary>Whether what this button calls is on screen now.</summary>
    public bool IsPlayed(Guid macroId) => _played.TryGetValue(macroId, out var played) && played.Windows.Exists(_windows.ContainsKey);

    /// <summary>
    /// Calls the folders of a button. Pressed inside a window that the button called, it sends them back instead.
    /// </summary>
    public void Play(Guid macroId, Guid? from = null)
    {
        if (Buttons.FirstOrDefault(b => b.Id == macroId) is not { } macro)
            return;

        if (IsPlayed(macroId) && from is { } window && _played[macroId].Windows.Contains(window))
        {
            TakeBack(_played[macroId]);
            _played.Remove(macroId);
        }
        else
        {
            _played[macroId] = Call(macro, IsPlayed(macroId) ? _played[macroId] : null);
        }

        SaveState();
        ButtonsChanged?.Invoke();
    }

    private PlayedMacro Call(SavedMacro macro, PlayedMacro? earlier)
    {
        RecordFreePlaces();
        var before = _coordinator.Windows.ToDictionary(w => w.Id, w => w.DetachedBounds);
        var shown = new List<Guid>();
        Guid? rebuild = null;
        foreach (var item in macro.Items)
        {
            if (item.Directories.Count > 1)
            {
                var fixedPlace = item.Bounds.IsValidSize ? item.Bounds : (WindowBounds?)null;
                var result = _coordinator.SummonGroup(
                    item.Directories, item.Layout, _ => DefaultFolderBounds(), () => fixedPlace ?? DefaultGroupBounds(null), macro.Name, item.ColumnRatios, item.RowRatios);
                if (fixedPlace is { } place)
                    _coordinator.UpdateGroupBounds(result.Group.Id, place);
                rebuild = result.Group.Id;
                shown.Add(result.Group.Id);
            }
            else
            {
                var result = _coordinator.SummonDirectory(item.Directories[0], DefaultFolderBounds);
                if (result.OwningGroup is { } owner)
                    _coordinator.DetachMember(owner.Id, result.Window.Id);
                _coordinator.UpdateDetachedBounds(result.Window.Id, item.Bounds);
                shown.Add(result.Window.Id);
            }

            Sync(rebuild);
        }

        foreach (var id in shown)
            Summon(id);

        // Called again while still open: what has to be taken back is what the first call changed.
        var opened = _coordinator.Windows.Select(w => w.Id).Where(id => !before.ContainsKey(id));
        var homes = earlier?.Homes ?? new Dictionary<Guid, WindowBounds>();
        foreach (var id in shown.Where(before.ContainsKey))
            homes.TryAdd(id, before[id]);
        return new PlayedMacro(shown, [.. earlier?.Opened ?? [], .. opened], homes);
    }

    private void TakeBack(PlayedMacro played)
    {
        foreach (var id in played.Windows.Where(id => _coordinator.FindGroup(id) is not null))
            _coordinator.DetachGroup(id);
        foreach (var (id, home) in played.Homes)
        {
            if (_coordinator.FindWindow(id) is { GroupId: null })
                _coordinator.UpdateDetachedBounds(id, home);
        }

        // Folders that were not open before go away again, unless the user has since bound them elsewhere.
        foreach (var id in played.Opened.Where(id => _coordinator.FindWindow(id) is { GroupId: null }))
            _coordinator.CloseWindow(id);

        Sync();
        foreach (var id in played.Homes.Keys)
            Summon(id);
    }

    public void DeleteButton(Guid id)
    {
        _coordinator.DeletePreset(id);
        _coordinator.DeleteMacro(id);
        _played.Remove(id);
        SaveState();
        ButtonsChanged?.Invoke();
    }

    public bool RenameButton(Guid id, string name)
    {
        if (!_coordinator.Rename(id, name))
            return false;
        SaveState();
        ButtonsChanged?.Invoke();
        return true;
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
        _coordinator.CloseWindow(window.Id);
        AfterClosedByUser();
    }

    public void OnGroupWindowClosedByUser(GroupWindow window)
    {
        _windows.Remove(window.Id);
        window.ReleasePanes();
        foreach (var member in FoldersIn(window.Id))
            _coordinator.CloseWindow(member);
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

    public FolderPane PaneFor(Guid windowId)
    {
        if (!_panes.TryGetValue(windowId, out var pane))
            _panes[windowId] = pane = new FolderPane(windowId, _coordinator, this);
        return pane;
    }

    /// <summary>
    /// Opens, rebuilds and closes windows until they match the workspace. Panes move from window to window, so a
    /// folder keeps its history, selection and scroll position.
    /// </summary>
    private void Sync(Guid? rebuildGroup = null)
    {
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
                case GroupWindow group when group.Id == rebuildGroup || !group.Shows(_coordinator.FindGroup(group.Id)!.MemberIds):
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
            window.Rebuild();
            window.ShowAt(group.GroupBounds);
        }

        foreach (var folder in _coordinator.Windows.Where(w => w.GroupId is null && !_windows.ContainsKey(w.Id)).ToList())
        {
            var window = new FolderWindow(PaneFor(folder.Id), _coordinator, this);
            _windows[folder.Id] = window;
            window.ShowAt(folder.DetachedBounds);
        }

        // Last, so there is no moment without any window.
        foreach (var window in retired)
            window.CloseQuietly();

        if (_bindSource is { } source && !_windows.ContainsKey(source))
            CancelBind();
        // A button stays lit only while something it called is still there.
        if (_played.Count > 0)
            ButtonsChanged?.Invoke();
    }

    private void Summon(Guid id)
    {
        if (!_windows.TryGetValue(id, out var window))
            return;

        window.ShowAt(_coordinator.FindGroup(id)?.GroupBounds ?? _coordinator.FindWindow(id)!.DetachedBounds);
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

    private WindowBounds DefaultFolderBounds()
    {
        var bounds = WorkspaceCoordinator.ComputeDefaultWindowBounds(_coordinator.Windows.Count);
        var scale = _windows.Values.FirstOrDefault()?.DesktopScaling ?? 1;
        return bounds with { Width = (int)(bounds.Width * scale), Height = (int)(bounds.Height * scale) };
    }

    /// <summary>In the middle of the screen that the given window is on.</summary>
    private WindowBounds DefaultGroupBounds(GlassWindow? near)
    {
        var fallback = new WindowBounds(80, 60, 1280, 820);
        near ??= _windows.Values.FirstOrDefault();
        if (near is null || (near.Screens.ScreenFromWindow(near) ?? near.Screens.Primary) is not { } screen)
            return fallback;

        var area = screen.WorkingArea;
        var width = Math.Min((int)(fallback.Width * near.DesktopScaling), area.Width * 9 / 10);
        var height = Math.Min((int)(fallback.Height * near.DesktopScaling), area.Height * 9 / 10);
        return new WindowBounds(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    /// <summary>Why a saved hotkey is currently inactive, keyed by <see cref="HotkeyBinding.Id"/>.</summary>
    public IReadOnlyDictionary<Guid, string> HotkeyErrors => _hotkeyErrors;

    /// <summary>
    /// Registers every saved hotkey again. A shortcut taken by another application leaves only that one inactive.
    /// </summary>
    public void RebindHotkeys()
    {
        var errors = new Dictionary<Guid, string>();
        _hotkeyHost.UnregisterAll();
        foreach (var binding in _coordinator.Hotkeys)
        {
            if (!_hotkeyHost.TryRegister(binding.Id, binding.Modifiers, binding.VirtualKey, out var error))
                errors[binding.Id] = $"{GlobalHotkeyHost.FormatShortcut(binding.Modifiers, binding.VirtualKey)}: {error}";
        }

        _hotkeyErrors = errors;
    }

    private void OnHotkeyPressed(Guid bindingId)
    {
        if (_exiting || _coordinator.Hotkeys.FirstOrDefault(h => h.Id == bindingId) is not { } binding)
            return;

        if (binding.Kind == HotkeyKind.SummonDirectory && !string.IsNullOrWhiteSpace(binding.TargetDirectory))
            SummonDirectory(binding.TargetDirectory);
        else if (binding.Kind == HotkeyKind.SummonGroup && binding.TargetDirectories.Count >= 2)
            SummonGroup(binding.TargetDirectories, binding.GroupLayout, binding.Name);
    }

    internal IHotkeyHost HotkeyHost => _hotkeyHost;

    public bool SupportsWinE => _winEHook is not null;

    public bool IsWinEActive => _coordinator.InterceptWinE && _winEHook is { IsEnabled: true };

    public bool TrySetWinE(bool enabled, out string? error)
    {
        error = "Only available on Windows.";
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

    public void ShowHotkeys(Window? owner = null)
    {
        if (_hotkeyWindow is not null)
        {
            _hotkeyWindow.Activate();
            return;
        }

        if (owner is null)
        {
            FocusOrOpenNewWindow();
            owner = MainWindow!;
        }

        _hotkeyWindow = new HotkeyWindow(_coordinator, this);
        _hotkeyWindow.Closed += (_, _) => _hotkeyWindow = null;
        _ = _hotkeyWindow.ShowDialog(owner);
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
            pane.ApplyFilterAndSort();
        SaveState();
    }

    public void SaveState()
    {
        try
        {
            WorkspaceStorage.Save(_coordinator.ToPersistedState());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A full or locked disk must not take the windows down; the next change saves again.
        }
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

        SaveState();
        _tray.Dispose();
        _winEHook?.Dispose();
        _hotkeyHost.Dispose();
        foreach (var pane in _panes.Values)
            pane.Dispose();
        _onExit();
    }

    private static string ResolveInitialDirectory(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
            return candidate;

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Directory.Exists(desktop) ? desktop : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }
}
