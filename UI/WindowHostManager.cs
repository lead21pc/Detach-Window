using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace FolderWorkspace.UI;

public sealed class WindowHostManager : IDisposable
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly Action? _onShutdownRequested;
    private readonly GlobalHotkeyHost _hotkeyHost;
    private readonly WinEHookHost _winEHook;
    private readonly TrayIconHost _trayIcon;
    private readonly DispatcherQueue? _uiDispatcher;
    private readonly Dictionary<Guid, FolderWindow> _independentWindows = new();
    private readonly Dictionary<Guid, FolderGroupWindow> _groupWindows = new();
    private IReadOnlyDictionary<Guid, string> _hotkeyErrors = new Dictionary<Guid, string>();
    private Window? _keepAliveWindow;
    private bool _isShuttingDown;

    public WindowHostManager(WorkspaceCoordinator coordinator, Action? onShutdownRequested = null)
    {
        _coordinator = coordinator;
        _onShutdownRequested = onShutdownRequested;
        _uiDispatcher = DispatcherQueue.GetForCurrentThread();
        _hotkeyHost = new GlobalHotkeyHost();
        _hotkeyHost.HotkeyPressed += OnHotkeyPressed;

        _winEHook = new WinEHookHost();
        _winEHook.WinEPressed += (_, _) =>
        {
            if (_isShuttingDown)
                return;
            _uiDispatcher?.TryEnqueue(HandleWinEPressed);
        };

        _trayIcon = new TrayIconHost(() => _coordinator.SavedPresets);
        _trayIcon.LeftClicked += (_, _) => _uiDispatcher?.TryEnqueue(FocusOrOpenNewWindow);
        _trayIcon.NewWindowRequested += (_, _) => _uiDispatcher?.TryEnqueue(OpenNewIndependentWindow);
        _trayIcon.PresetRequested += (_, presetId) => _uiDispatcher?.TryEnqueue(() =>
        {
            var preset = _coordinator.SavedPresets.FirstOrDefault(p => p.Id == presetId);
            if (preset is not null)
                SummonPreset(preset);
        });
        _trayIcon.HotkeysDialogRequested += (_, _) => _uiDispatcher?.TryEnqueue(() => _ = OpenHotkeysDialogFromTrayAsync());
        _trayIcon.ExitRequested += (_, _) => _uiDispatcher?.TryEnqueue(Shutdown);
        _trayIcon.SessionEnding += (_, _) => OnSessionEnding();
    }

    public bool IsWinEHookActive => _winEHook.IsEnabled;

    public void InitializeOnStartup(StartupCommand startup)
    {
        // Always start a clean new session while preserving Theme, SavedPresets, Hotkeys, and InterceptWinE.
        _coordinator.ClearActiveSession();
        EnsureKeepAliveWindow();

        if (!startup.StartInTray)
        {
            var initialDir = ResolveInitialDirectory(startup.TargetDirectory);
            var win = _coordinator.CreateWindow(initialDir, new WindowBounds(120, 90, 900, 620));
            OpenOrActivateIndependentWindow(win.Id);
        }

        SaveState();
        RebindHotkeys();
        if (_hotkeyErrors.Count > 0)
        {
            var inactive = _coordinator.Hotkeys.Where(h => _hotkeyErrors.ContainsKey(h.Id)).Select(h => _hotkeyErrors[h.Id]).ToList();
            foreach (var win in _independentWindows.Values)
                win.ShowError(FileOperationService.SummarizeErrors(inactive), "Some global hotkeys are inactive");
        }
        if (_coordinator.InterceptWinE)
            _winEHook.TrySetEnabled(true, out _);
    }

    public void DispatchExternalActivation(StartupCommand cmd)
    {
        if (_isShuttingDown || cmd.StartInTray)
            return;

        // Checked off the UI thread (and off the pipe listener): an unreachable network path can take many seconds.
        _ = Task.Run(() =>
        {
            var target = !string.IsNullOrWhiteSpace(cmd.TargetDirectory) && Directory.Exists(cmd.TargetDirectory)
                ? cmd.TargetDirectory
                : null;

            _uiDispatcher?.TryEnqueue(() =>
            {
                if (_isShuttingDown)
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
        if (_isShuttingDown)
            return;

        if (TotalLiveTopLevelWindows == 0)
        {
            OpenNewIndependentWindow();
            return;
        }

        var groupWin = _groupWindows.Values.FirstOrDefault();
        if (groupWin is not null)
        {
            groupWin.Activate();
            ShellInterop.BringWindowToFront(groupWin.Hwnd);
            return;
        }

        var indWin = _independentWindows.Values.FirstOrDefault();
        if (indWin is not null)
        {
            indWin.Activate();
            ShellInterop.BringWindowToFront(indWin.Hwnd);
        }
    }

    public void OpenNewIndependentWindow() => OpenIndependentWindowAt(ResolveInitialDirectory(null));

    public async Task OpenNewIndependentWindowAsync(string? initialDir)
    {
        var dir = await Task.Run(() => ResolveInitialDirectory(initialDir));
        if (!_isShuttingDown)
            OpenIndependentWindowAt(dir);
    }

    private void OpenIndependentWindowAt(string dir)
    {
        var state = _coordinator.CreateWindow(dir);
        SaveState();
        OpenOrActivateIndependentWindow(state.Id);
    }

    public void AttachWindows(IReadOnlyList<Guid> windowIds, WorkspaceLayoutKind layout, string? name = null)
    {
        var result = _coordinator.AttachWindows(windowIds, layout, name: name);
        // Open target group window BEFORE closing independent windows so WinUI 3 never hits 0 live windows.
        OpenOrActivateGroupWindow(result.Group.Id);
        CloseTransitionedIndependentWindows(result.Group.MemberIds);
        SyncAffectedOtherGroups(result.DissolvedOtherGroupIds, result.UpdatedOtherGroups);
        SaveState();
    }

    public void AddWindowToGroup(Guid groupId, Guid windowId)
    {
        var result = _coordinator.AddWindowToGroup(groupId, windowId);
        OpenOrActivateGroupWindow(result.Group.Id, rebuildExisting: true);
        CloseTransitionedIndependentWindows(new[] { windowId });
        SyncAffectedOtherGroups(result.DissolvedOtherGroupIds, result.UpdatedOtherGroups);
        SaveState();
    }

    public void CreateAndAddFolderToGroup(Guid groupId, string directory)
    {
        var win = _coordinator.CreateWindow(directory);
        AddWindowToGroup(groupId, win.Id);
    }

    public void DetachMember(Guid groupId, Guid windowId)
    {
        var result = _coordinator.DetachMember(groupId, windowId);
        foreach (var restored in result.RestoredWindows)
            OpenOrActivateIndependentWindow(restored.Id);

        if (result.GroupDissolved && _groupWindows.TryGetValue(result.DissolvedGroupId, out var dissolvedWin))
        {
            _groupWindows.Remove(result.DissolvedGroupId);
            dissolvedWin.CloseWithoutRemovingState();
        }
        else if (result.UpdatedGroup is not null && _groupWindows.TryGetValue(result.UpdatedGroup.Id, out var groupWin))
        {
            groupWin.RebuildGrid();
        }

        SaveState();
    }

    public void DetachGroup(Guid groupId)
    {
        var result = _coordinator.DetachGroup(groupId);
        foreach (var restored in result.RestoredWindows)
            OpenOrActivateIndependentWindow(restored.Id);

        if (_groupWindows.TryGetValue(groupId, out var groupWin))
        {
            _groupWindows.Remove(groupId);
            groupWin.CloseWithoutRemovingState();
        }

        SaveState();
    }

    public void ClosePaneFromGroup(Guid windowId)
    {
        if (TotalLiveTopLevelWindows == 1)
            SaveState();

        var result = _coordinator.CloseWindow(windowId);
        if (result is null)
            return;

        if (result.GroupDissolved)
        {
            foreach (var restored in result.RestoredWindows.Where(w => w.Id != windowId && _coordinator.FindWindow(w.Id) is not null))
                OpenOrActivateIndependentWindow(restored.Id);

            if (_groupWindows.TryGetValue(result.DissolvedGroupId, out var dissolvedWin))
            {
                _groupWindows.Remove(result.DissolvedGroupId);
                dissolvedWin.CloseWithoutRemovingState();
            }
        }
        else if (result.UpdatedGroup is not null && _groupWindows.TryGetValue(result.UpdatedGroup.Id, out var groupWin))
        {
            groupWin.RebuildGrid();
        }

        if (TotalLiveTopLevelWindows > 0)
            SaveState();
    }

    public void OnIndependentWindowClosedByUser(Guid windowId)
    {
        _independentWindows.Remove(windowId);
        if (_isShuttingDown)
            return;

        if (TotalLiveTopLevelWindows == 0)
        {
            // Stay resident in System Tray so Win+E and global hotkeys remain active.
            _coordinator.ClearActiveSession();
            SaveState();
            return;
        }

        _coordinator.CloseWindow(windowId);
        SaveState();
    }

    public void OnGroupWindowClosedByUser(Guid groupId)
    {
        _groupWindows.Remove(groupId);
        if (_isShuttingDown)
            return;

        if (TotalLiveTopLevelWindows == 0)
        {
            _coordinator.ClearActiveSession();
            SaveState();
            return;
        }

        var group = _coordinator.FindGroup(groupId);
        if (group is not null)
        {
            var memberIds = group.MemberIds.ToList();
            _coordinator.DetachGroup(groupId);
            foreach (var mid in memberIds)
                _coordinator.CloseWindow(mid);
        }

        SaveState();
    }

    public void OnWindowNavigated(Guid windowId)
    {
        var win = _coordinator.FindWindow(windowId);
        if (win is null)
            return;

        if (_independentWindows.TryGetValue(windowId, out var indWin))
            indWin.UpdateTitleBar(win.Directory);
        else if (win.GroupId is Guid gid && _groupWindows.TryGetValue(gid, out var grpWin))
            grpWin.RefreshPaneNavigationMetadata();

        SaveState();
    }

    public void SummonPreset(SavedGroupPreset preset)
    {
        var distinctDirs = preset.Directories
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(WorkspaceCoordinator.NormalizeDirectory)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (distinctDirs.Count == 0)
            return;

        if (distinctDirs.Count == 1)
        {
            SummonDirectory(distinctDirs[0]);
            return;
        }

        SummonGroup(distinctDirs, preset.Layout, preset.Name, preset.ColumnRatios, preset.RowRatios);
    }

    public void SummonDirectory(string directory)
    {
        var res = _coordinator.SummonDirectory(directory);
        SaveState();
        if (res.OwningGroup is not null)
            OpenOrActivateGroupWindow(res.OwningGroup.Id);
        else
            OpenOrActivateIndependentWindow(res.Window.Id);
    }

    public void SummonGroup(
        IReadOnlyList<string> directories,
        WorkspaceLayoutKind layout,
        string? name = null,
        IReadOnlyList<double>? colRatios = null,
        IReadOnlyList<double>? rowRatios = null)
    {
        var res = _coordinator.SummonGroup(
            directories,
            layout,
            name: name,
            columnRatios: colRatios,
            rowRatios: rowRatios);

        OpenOrActivateGroupWindow(res.Group.Id, rebuildExisting: res.LayoutReapplied);
        CloseTransitionedIndependentWindows(res.Group.MemberIds);
        SyncAffectedOtherGroups(res.DissolvedOtherGroupIds, res.UpdatedOtherGroups);
        SaveState();
    }

    /// <summary>Why a saved hotkey is currently inactive, keyed by <see cref="HotkeyBinding.Id"/>.</summary>
    public IReadOnlyDictionary<Guid, string> HotkeyErrors => _hotkeyErrors;

    /// <summary>
    /// Re-registers every saved hotkey. A shortcut taken by another application leaves only that one inactive;
    /// see <see cref="HotkeyErrors"/>.
    /// </summary>
    public void RebindHotkeys()
    {
        var errors = new Dictionary<Guid, string>();
        _hotkeyHost.UnregisterAll();

        foreach (var binding in _coordinator.Hotkeys)
        {
            if (!_hotkeyHost.TryRegister(binding.Id, binding.Modifiers, binding.VirtualKey, out var err) && err is not null)
                errors[binding.Id] = $"{GlobalHotkeyHost.FormatShortcut(binding.Modifiers, binding.VirtualKey)}: {err}";
        }

        _hotkeyErrors = errors;
    }

    public void CycleTheme()
    {
        _coordinator.Theme = _coordinator.Theme switch
        {
            "System" => "Light",
            "Light" => "Dark",
            _ => "System"
        };

        foreach (var w in _independentWindows.Values)
            w.ApplyTheme(_coordinator.Theme);
        foreach (var g in _groupWindows.Values)
            g.ApplyTheme(_coordinator.Theme);

        SaveState();
    }

    public void SaveState()
    {
        try
        {
            WorkspaceStorage.Save(_coordinator.ToPersistedState());
        }
        catch
        {
            // Avoid crashing UI on transient disk write errors.
        }
    }

    public bool TrySetWinEInterception(bool enabled, out string? error)
    {
        if (!_winEHook.TrySetEnabled(enabled, out error))
            return false;

        _coordinator.InterceptWinE = enabled;
        SaveState();
        return true;
    }

    public void Shutdown()
    {
        if (_isShuttingDown)
            return;
        _isShuttingDown = true;

        SaveState();
        _trayIcon.Dispose();
        _winEHook.Dispose();
        _hotkeyHost.Dispose();
        _onShutdownRequested?.Invoke();

        foreach (var w in _independentWindows.Values.ToList())
            w.CloseWithoutRemovingState();
        _independentWindows.Clear();

        foreach (var g in _groupWindows.Values.ToList())
            g.CloseWithoutRemovingState();
        _groupWindows.Clear();

        _keepAliveWindow?.Close();
        _keepAliveWindow = null;

        Microsoft.UI.Xaml.Application.Current?.Exit();
    }

    private void OnSessionEnding()
    {
        SaveState();
        _winEHook.Dispose();
        _trayIcon.Dispose();
        _hotkeyHost.Dispose();
        _onShutdownRequested?.Invoke();
    }

    private void EnsureKeepAliveWindow()
    {
        if (_keepAliveWindow is not null)
            return;

        _keepAliveWindow = new Window { Title = "FolderWorkspaceHost" };
        // Keep hidden without touching AppWindow.IsShownInSwitchers (unsupported / E_NOTIMPL on Windows 10).
        _keepAliveWindow.AppWindow.Hide();
    }

    private static string ResolveInitialDirectory(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
            return candidate;

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Directory.Exists(desktop)
            ? desktop
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private async Task OpenHotkeysDialogFromTrayAsync()
    {
        FocusOrOpenNewWindow();
        var groupWin = _groupWindows.Values.FirstOrDefault();
        if (groupWin is not null)
        {
            await groupWin.ShowHotkeysDialogAsync();
            return;
        }

        var indWin = _independentWindows.Values.FirstOrDefault();
        if (indWin is not null)
            await indWin.ShowHotkeysDialogAsync();
    }

    private int TotalLiveTopLevelWindows => _independentWindows.Count + _groupWindows.Count;

    private void OpenOrActivateIndependentWindow(Guid windowId)
    {
        if (!_independentWindows.TryGetValue(windowId, out var win))
        {
            win = new FolderWindow(windowId, _coordinator, this);
            _independentWindows[windowId] = win;
        }
        else if (_coordinator.FindWindow(windowId) is { } state)
        {
            win.ApplyDetachedBounds(state.DetachedBounds);
        }

        win.Activate();
        ShellInterop.BringWindowToFront(win.Hwnd);
    }

    private void OpenOrActivateGroupWindow(Guid groupId, bool rebuildExisting = false)
    {
        if (!_groupWindows.TryGetValue(groupId, out var grp))
        {
            grp = new FolderGroupWindow(groupId, _coordinator, this);
            _groupWindows[groupId] = grp;
        }
        else if (rebuildExisting)
        {
            grp.RebuildGrid();
        }

        grp.Activate();
        ShellInterop.BringWindowToFront(grp.Hwnd);
    }

    private void CloseTransitionedIndependentWindows(IEnumerable<Guid> windowIds)
    {
        foreach (var id in windowIds)
        {
            if (_independentWindows.TryGetValue(id, out var indWin))
            {
                _independentWindows.Remove(id);
                indWin.CloseWithoutRemovingState();
            }
        }
    }

    private void SyncAffectedOtherGroups(
        IReadOnlyList<Guid> dissolvedGroupIds,
        IReadOnlyList<FolderGroupState> updatedGroups)
    {
        foreach (var win in _coordinator.Windows.Where(w => w.GroupId is null && !_independentWindows.ContainsKey(w.Id)).ToList())
            OpenOrActivateIndependentWindow(win.Id);

        foreach (var gid in dissolvedGroupIds)
        {
            if (_groupWindows.TryGetValue(gid, out var oldGroupWin))
            {
                _groupWindows.Remove(gid);
                oldGroupWin.CloseWithoutRemovingState();
            }
        }

        foreach (var updated in updatedGroups)
        {
            if (_groupWindows.TryGetValue(updated.Id, out var grpWin))
                grpWin.RebuildGrid();
        }
    }

    private void OnHotkeyPressed(object? sender, Guid bindingId)
    {
        var binding = _coordinator.Hotkeys.FirstOrDefault(h => h.Id == bindingId);
        if (binding is null)
            return;

        if (binding.Kind == HotkeyKind.SummonDirectory && !string.IsNullOrWhiteSpace(binding.TargetDirectory))
        {
            SummonDirectory(binding.TargetDirectory);
        }
        else if (binding.Kind == HotkeyKind.SummonGroup && binding.TargetDirectories.Count >= 2)
        {
            SummonGroup(binding.TargetDirectories, binding.GroupLayout, binding.Name);
        }
    }

    private void HandleWinEPressed()
    {
        if (_isShuttingDown)
            return;

        if (TotalLiveTopLevelWindows == 0)
        {
            OpenNewIndependentWindow();
            return;
        }

        var fg = ShellInterop.GetForegroundWindow();
        var isAppFocused = fg != IntPtr.Zero &&
            (_groupWindows.Values.Any(g => g.Hwnd == fg) || _independentWindows.Values.Any(w => w.Hwnd == fg));

        if (isAppFocused)
        {
            OpenNewIndependentWindow();
            return;
        }

        var groupWin = _groupWindows.Values.FirstOrDefault();
        if (groupWin is not null)
        {
            groupWin.Activate();
            ShellInterop.BringWindowToFront(groupWin.Hwnd);
            return;
        }

        var indWin = _independentWindows.Values.FirstOrDefault();
        if (indWin is not null)
        {
            indWin.Activate();
            ShellInterop.BringWindowToFront(indWin.Hwnd);
        }
    }

    public void Dispose() => Shutdown();
}
