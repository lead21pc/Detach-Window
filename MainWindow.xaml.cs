using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ExplorerWorkspace;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ExplorerWindowRow> _windows = new();
    private readonly DispatcherTimer _syncTimer = new();
    private readonly string _layoutFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ExplorerWorkspace",
        "layout.json");

    private readonly Dictionary<IntPtr, Win32.RECT> _expectedRects = new();
    private readonly Dictionary<IntPtr, DateTime> _suppressMoveUntilUtc = new();
    private readonly List<IntPtr> _eventHooks = new();
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;

    private GroupSession? _session;
    private WinEventDelegate? _eventDelegate;
    private DateTime _suppressStateEventsUntilUtc;
    private DateTime _suppressZOrderCheckUntilUtc;
    private bool _isApplyingProgrammaticChange;
    private bool _isUpdatingLayoutBox;
    private bool _isClosing;

    public MainWindow()
    {
        InitializeComponent();
        ExplorerList.ItemsSource = _windows;

        _syncTimer.Interval = TimeSpan.FromMilliseconds(60);
        _syncTimer.Tick += (_, _) => PollGroupState();

        InstallWinEventHooks();
        RefreshExplorerWindows();
    }

    private void InstallWinEventHooks()
    {
        _eventDelegate = OnWinEvent;
        var flags = Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS;
        var ranges = new (uint Min, uint Max)[]
        {
            (Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND),
            (Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZEEND),
            (Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE)
        };

        var failedCount = 0;
        foreach (var (min, max) in ranges)
        {
            var hook = Win32.SetWinEventHook(min, max, IntPtr.Zero, _eventDelegate, 0, 0, flags);
            if (hook != IntPtr.Zero)
                _eventHooks.Add(hook);
            else
                failedCount++;
        }

        if (failedCount > 0)
            Status($"Warning: {failedCount} Windows event hook(s) failed to register. Timer fallback remains active.");
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_isClosing || idObject != Win32.OBJID_WINDOW)
            return;

        var session = _session;
        if (session is null)
            return;

        if (eventType != Win32.EVENT_SYSTEM_FOREGROUND && !session.Contains(hwnd))
            return;

        Dispatcher.BeginInvoke(() => HandleGroupEvent(eventType, hwnd));
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshExplorerWindows();

    private void Attach_Click(object sender, RoutedEventArgs e)
    {
        var selected = ExplorerList.SelectedItems
            .Cast<ExplorerWindowRow>()
            .Select(r => r.Window)
            .Where(w => Win32.IsWindow(w.Hwnd))
            .DistinctBy(w => w.Hwnd)
            .ToList();

        if (_session is not null)
        {
            AttachAdditionalMembers(selected);
            return;
        }

        if (selected.Count < 2)
        {
            Status("Select at least 2 Explorer windows first.");
            return;
        }

        var snapshots = CaptureSnapshots(selected, out var failedWindow);
        if (snapshots is null)
        {
            Status($"Could not capture original position for '{failedWindow}'. Attach cancelled.");
            return;
        }

        var workArea = Win32.GetWorkAreaForWindow(selected[0].Hwnd);
        _session = GroupSession.Create(selected, snapshots, SelectedLayout(), workArea);

        PrepareWindowsForGrouping(_session.Members);
        var targets = _session.ComputeTargetRects();
        var applyErrors = ApplyTargetRects(_session, targets, includeAnchor: true);

        RaiseGroupZOrder(_session, _session.Anchor.Hwnd, activateTarget: true);
        _syncTimer.Start();
        UpdateRowSlotLabels();

        var size = _session.CurrentWindowSize;
        var baseMsg = $"Attached {_session.Members.Count} windows ({size.Width}x{size.Height} per slot). Move or resize #1 to control the group.";
        Status(applyErrors.Count == 0 ? baseMsg : $"{baseMsg} Warning: {string.Join("; ", applyErrors)}");
    }

    private void AttachAdditionalMembers(List<ExplorerWindow> selected)
    {
        if (_session is null)
            return;

        var toAdd = selected.Where(w => !_session.Contains(w.Hwnd)).ToList();
        if (toAdd.Count == 0)
        {
            Status("Selected windows are already in the active group. Select an ungrouped window to add it, or click Detach All first.");
            return;
        }

        var snapshots = CaptureSnapshots(toAdd, out var failedWindow);
        if (snapshots is null)
        {
            Status($"Could not capture original position for '{failedWindow}'. Add cancelled.");
            return;
        }

        PrepareWindowsForGrouping(toAdd);
        var workArea = Win32.GetWorkAreaForWindow(_session.Anchor.Hwnd);
        var targets = _session.AddMembers(toAdd, snapshots, workArea);
        var applyErrors = ApplyTargetRects(_session, targets, includeAnchor: true);

        RaiseGroupZOrder(_session, _session.Anchor.Hwnd, activateTarget: false);
        UpdateRowSlotLabels();

        var msg = $"Added {toAdd.Count} window(s) to group (total: {_session.Members.Count}).";
        Status(applyErrors.Count == 0 ? msg : $"{msg} Warning: {string.Join("; ", applyErrors)}");
    }

    private void DetachSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_session is null)
        {
            Status("No active group to detach from.");
            return;
        }

        var selectedInGroup = ExplorerList.SelectedItems
            .Cast<ExplorerWindowRow>()
            .Select(r => r.Window.Hwnd)
            .Where(hwnd => _session.Contains(hwnd))
            .Distinct()
            .ToList();

        if (selectedInGroup.Count == 0)
        {
            Status("Select at least 1 window currently in the group (with a Slot label) to detach it.");
            return;
        }

        var result = _session.DetachMembers(selectedInGroup);

        if (result.GroupDissolved)
        {
            _syncTimer.Stop();
            _session = null;
            ClearTrackingMaps();

            var restoreErrors = RestoreWindows(result.ToRestore);
            UpdateRowSlotLabels();

            var dissolvedMsg = "Fewer than 2 windows remained. Detached group and restored all surviving windows to original positions.";
            Status(restoreErrors.Count == 0 ? dissolvedMsg : $"{dissolvedMsg} Warning: {string.Join("; ", restoreErrors)}");
            return;
        }

        var errors = RestoreWindows(result.ToRestore);
        foreach (var item in result.ToRestore)
        {
            _expectedRects.Remove(item.Hwnd);
            _suppressMoveUntilUtc.Remove(item.Hwnd);
        }

        // Reflow remaining members while preserving their current cell size (no jump/resize).
        errors.AddRange(ApplyTargetRects(_session, result.TargetRects, includeAnchor: true));
        UpdateRowSlotLabels();

        var promotedNote = result.PromotedAnchor is not null
            ? $" '{result.PromotedAnchor.Title}' is now #1 (Main)."
            : string.Empty;
        var msg = $"Detached {selectedInGroup.Count} window(s) back to original position.{promotedNote} {_session.Members.Count} window(s) remain grouped.";
        Status(errors.Count == 0 ? msg : $"{msg} Warning: {string.Join("; ", errors)}");
    }

    private void DetachAll_Click(object sender, RoutedEventArgs e)
    {
        DetachAllInternal("Detached group and restored surviving windows to their original positions.");
    }

    private void LayoutBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingLayoutBox || _session is null || _session.IsMinimized)
            return;

        if (!Win32.IsWindow(_session.Anchor.Hwnd))
            return;

        var workArea = Win32.GetWorkAreaForWindow(_session.Anchor.Hwnd);
        var targets = _session.ChangeLayout(SelectedLayout(), workArea);
        var errors = ApplyTargetRects(_session, targets, includeAnchor: true);

        var msg = $"Switched layout to {_session.Layout} ({_session.CurrentWindowSize.Width}x{_session.CurrentWindowSize.Height} per slot).";
        Status(errors.Count == 0 ? msg : $"{msg} Warning: {string.Join("; ", errors)}");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_session is null)
        {
            Status("Attach a group before saving.");
            return;
        }

        try
        {
            var dir = Path.GetDirectoryName(_layoutFile);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var windowsToSave = new List<SavedWindow>();
            foreach (var member in _session.Members)
            {
                if (!Win32.IsWindow(member.Hwnd))
                    continue;

                Win32.RECT rect;
                if (Win32.IsIconic(member.Hwnd) && _session.TryGetLastKnownRect(member.Hwnd, out var cached))
                    rect = cached;
                else if (Win32.TryGetWindowSnapshot(member.Hwnd, out var snap))
                    rect = snap.NormalRect;
                else
                    continue;

                windowsToSave.Add(new SavedWindow(member.Title, member.Folder, rect));
            }

            if (windowsToSave.Count == 0)
            {
                Status("No valid windows available to save.");
                return;
            }

            var saved = new SavedLayout(_session.Layout, windowsToSave);
            File.WriteAllText(_layoutFile, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
            Status($"Saved {windowsToSave.Count} window(s) to {_layoutFile}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status($"Failed to save layout: {ex.Message}");
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_layoutFile))
        {
            Status("No saved layout found.");
            return;
        }

        SavedLayout? saved;
        try
        {
            saved = JsonSerializer.Deserialize<SavedLayout>(File.ReadAllText(_layoutFile));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Status($"Could not read saved layout file: {ex.Message}");
            return;
        }

        if (saved is null || saved.Windows.Count == 0)
        {
            Status("Saved layout file is empty or invalid.");
            return;
        }

        if (_session is not null)
            DetachAllInternal("Detached previous group before restoring saved layout.");

        RefreshExplorerWindows();

        var openWindows = _windows.Select(r => r.Window).ToList();
        var matches = GroupSession.MatchSavedWindows(saved.Windows, openWindows);
        if (matches.Count == 0)
        {
            Status("No currently open Explorer windows matched the saved layout.");
            return;
        }

        var matchedWindows = matches.Select(m => m.Window).ToList();
        var preRestoreSnapshots = CaptureSnapshots(matchedWindows, out var failedWindow);
        if (preRestoreSnapshots is null)
        {
            Status($"Could not capture pre-restore position for '{failedWindow}'. Restore cancelled.");
            return;
        }

        PrepareWindowsForGrouping(matchedWindows);

        var restoredRects = new Dictionary<IntPtr, Win32.RECT>();
        var errors = new List<string>();
        foreach (var (window, savedWindow) in matches)
        {
            if (!savedWindow.Rect.IsValidSize)
                continue;

            restoredRects[window.Hwnd] = savedWindow.Rect;
            if (!TryMoveWindow(window.Hwnd, savedWindow.Rect, out var errorCode))
                errors.Add($"{window.Title} (Win32 error {errorCode})");
        }

        if (matchedWindows.Count >= 2 && restoredRects.ContainsKey(matchedWindows[0].Hwnd))
        {
            _session = GroupSession.CreateFromRestoredRects(
                matchedWindows,
                preRestoreSnapshots,
                restoredRects,
                saved.Layout);

            SetLayoutBoxSelection(saved.Layout);
            RaiseGroupZOrder(_session, _session.Anchor.Hwnd, activateTarget: true);
            _syncTimer.Start();
            UpdateRowSlotLabels();
        }

        var msg = $"Restored {matches.Count} matching Explorer window(s).";
        Status(errors.Count == 0 ? msg : $"{msg} Warning: {string.Join("; ", errors)}");
    }

    private void RefreshExplorerWindows()
    {
        var previousSelection = ExplorerList.SelectedItems
            .Cast<ExplorerWindowRow>()
            .Select(r => r.Window.Hwnd)
            .ToHashSet();

        _windows.Clear();
        foreach (var window in ExplorerScanner.FindExplorerWindows())
            _windows.Add(new ExplorerWindowRow(window, FormatSlotLabel(window.Hwnd)));

        foreach (var row in _windows.Where(r => previousSelection.Contains(r.Window.Hwnd)))
            ExplorerList.SelectedItems.Add(row);

        Status($"Detected {_windows.Count} Explorer window(s).");
    }

    private void PollGroupState()
    {
        if (_session is null || _isApplyingProgrammaticChange || _isClosing)
            return;

        if (!PruneDeadMembersIfNeeded())
            return;

        var session = _session!;

        // 1. Check minimize/restore state FIRST so minimized coordinates (-32000, -32000)
        //    never contaminate CurrentWindowSize or reflow the group.
        if (DateTime.UtcNow >= _suppressStateEventsUntilUtc)
        {
            if (session.IsMinimized)
            {
                var restoredMember = session.Members.FirstOrDefault(w => !Win32.IsIconic(w.Hwnd));
                if (restoredMember is not null)
                    RestoreGroup(session, restoredMember.Hwnd);
                return;
            }

            if (session.Members.Any(w => Win32.IsIconic(w.Hwnd)))
            {
                MinimizeGroup(session);
                return;
            }
        }
        else if (session.IsMinimized)
        {
            return;
        }

        // 2. Keep group Z-order consistent when focus switches or external windows interleave.
        var foreground = Win32.GetForegroundWindow();
        if (foreground != IntPtr.Zero &&
            DateTime.UtcNow >= _suppressZOrderCheckUntilUtc &&
            !Win32.IsIconic(foreground))
        {
            var contiguous = !session.Contains(foreground) || IsGroupZOrderContiguous(session, foreground);
            if (session.ObserveForegroundChange(foreground, contiguous))
                RaiseGroupZOrder(session, foreground, activateTarget: false);
        }

        // 3. Synchronize satellites if the anchor moved or resized.
        SyncSatellitesFromAnchor(session);
    }

    private void HandleGroupEvent(uint eventType, IntPtr hwnd)
    {
        if (_session is null || _isApplyingProgrammaticChange || _isClosing)
            return;

        if (!Win32.IsWindow(hwnd))
        {
            PruneDeadMembersIfNeeded();
            return;
        }

        var session = _session;
        if (eventType == Win32.EVENT_SYSTEM_FOREGROUND)
        {
            if (DateTime.UtcNow < _suppressStateEventsUntilUtc)
                return;

            if (!session.Contains(hwnd))
            {
                session.ObserveForegroundChange(hwnd, isGroupZOrderContiguous: true);
                return;
            }

            if (session.IsMinimized || session.Members.Any(w => Win32.IsIconic(w.Hwnd)))
            {
                RestoreGroup(session, hwnd);
                return;
            }

            var contiguous = IsGroupZOrderContiguous(session, hwnd);
            if (session.ObserveForegroundChange(hwnd, contiguous))
                RaiseGroupZOrder(session, hwnd, activateTarget: false);
            return;
        }

        if (!session.Contains(hwnd))
            return;

        switch (eventType)
        {
            case Win32.EVENT_SYSTEM_MINIMIZESTART:
                if (DateTime.UtcNow >= _suppressStateEventsUntilUtc && !session.IsMinimized)
                    MinimizeGroup(session);
                break;

            case Win32.EVENT_SYSTEM_MINIMIZEEND:
                if (DateTime.UtcNow >= _suppressStateEventsUntilUtc && session.IsMinimized)
                    RestoreGroup(session, hwnd);
                break;

            case Win32.EVENT_OBJECT_LOCATIONCHANGE:
                if (session.IsMinimized)
                    break;

                if (hwnd == session.Anchor.Hwnd)
                    SyncSatellitesFromAnchor(session);
                break;
        }
    }

    private bool PruneDeadMembersIfNeeded()
    {
        if (_session is null)
            return false;

        var result = _session.PruneClosedWindows(Win32.IsWindow);
        if (result.GroupDissolved)
        {
            _syncTimer.Stop();
            _session = null;
            ClearTrackingMaps();

            var errors = RestoreWindows(result.ToRestore);
            UpdateRowSlotLabels();

            var msg = "Fewer than 2 Explorer windows remained. Detached group and restored the last surviving window.";
            Status(errors.Count == 0 ? msg : $"{msg} Warning: {string.Join("; ", errors)}");
            return false;
        }

        if (result.PromotedAnchor is not null)
        {
            UpdateRowSlotLabels();
            if (!_session.IsMinimized)
                ApplyTargetRects(_session, result.TargetRects, includeAnchor: false);
            Status($"Main window closed. Promoted '{result.PromotedAnchor.Title}' as #1 (Main). Original restore state preserved.");
        }
        else if (result.MembersChanged)
        {
            UpdateRowSlotLabels();
            if (!_session.IsMinimized)
                ApplyTargetRects(_session, result.TargetRects, includeAnchor: false);
        }

        return true;
    }

    private void SyncSatellitesFromAnchor(GroupSession session)
    {
        var anchorHwnd = session.Anchor.Hwnd;
        if (Win32.IsIconic(anchorHwnd) || Win32.IsZoomed(anchorHwnd))
            return;

        if (!Win32.GetWindowRect(anchorHwnd, out var currentAnchorRect) || !currentAnchorRect.IsValidSize)
            return;

        if (IsSuppressedProgrammaticRect(anchorHwnd, currentAnchorRect))
            return;

        if (session.TryGetLastKnownRect(anchorHwnd, out var lastRect) && currentAnchorRect.Equals(lastRect))
            return;

        var targets = session.SyncFromAnchorRect(currentAnchorRect);
        // Never move/resize the anchor itself in response to user dragging/resizing it.
        ApplyTargetRects(session, targets, includeAnchor: false);
    }

    private void MinimizeGroup(GroupSession session)
    {
        _isApplyingProgrammaticChange = true;
        _suppressStateEventsUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
        try
        {
            foreach (var member in session.Members)
            {
                if (Win32.IsWindow(member.Hwnd) && !Win32.IsIconic(member.Hwnd))
                    Win32.ShowWindow(member.Hwnd, Win32.SW_SHOWMINNOACTIVE);
            }

            session.IsMinimized = true;
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }
    }

    private void RestoreGroup(GroupSession session, IntPtr triggerHwnd)
    {
        _isApplyingProgrammaticChange = true;
        _suppressStateEventsUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
        try
        {
            foreach (var member in session.Members)
            {
                if (Win32.IsWindow(member.Hwnd) && Win32.IsIconic(member.Hwnd))
                    Win32.ShowWindow(member.Hwnd, Win32.SW_SHOWNOACTIVATE);
            }

            session.IsMinimized = false;

            // Ensure trigger window is shown/foregrounded and satellites follow cleanly.
            var target = session.Contains(triggerHwnd) ? triggerHwnd : session.Anchor.Hwnd;
            if (Win32.IsWindow(target))
            {
                if (Win32.IsIconic(target))
                    Win32.ShowWindow(target, Win32.SW_RESTORE);
                Win32.SetForegroundWindow(target);
            }

            var targets = session.ComputeTargetRects();
            ApplyTargetRects(session, targets, includeAnchor: false);
            RaiseGroupZOrder(session, target, activateTarget: false);
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }
    }

    private void RaiseGroupZOrder(GroupSession session, IntPtr activeHwnd, bool activateTarget)
    {
        var target = session.Contains(activeHwnd) && Win32.IsWindow(activeHwnd)
            ? activeHwnd
            : session.Anchor.Hwnd;

        if (!Win32.IsWindow(target))
            return;

        // Do not raise in response to a stale queued event if the user already focused another window.
        if (!activateTarget && Win32.GetForegroundWindow() != target)
            return;

        var satellites = session.Members
            .Where(m => m.Hwnd != target && Win32.IsWindow(m.Hwnd) && !Win32.IsIconic(m.Hwnd))
            .ToList();

        _isApplyingProgrammaticChange = true;
        _suppressZOrderCheckUntilUtc = DateTime.UtcNow.AddMilliseconds(200);
        try
        {
            if (activateTarget)
            {
                // Raise satellites to top BEFORE calling SetForegroundWindow(target) so our app
                // still holds foreground rights when Windows processes satellite Z-order changes.
                for (var i = satellites.Count - 1; i >= 0; i--)
                {
                    Win32.SetWindowPos(
                        satellites[i].Hwnd,
                        Win32.HWND_TOP,
                        0,
                        0,
                        0,
                        0,
                        Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
                }

                Win32.ShowWindow(target, Win32.SW_SHOW);
                Win32.SetWindowPos(
                    target,
                    Win32.HWND_TOP,
                    0,
                    0,
                    0,
                    0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOOWNERZORDER);
                Win32.SetForegroundWindow(target);

                if (!IsGroupZOrderContiguous(session, target))
                    ElevateGroupWithTopmostPulse(target, satellites);
            }
            else
            {
                var currentThreadId = Win32.GetCurrentThreadId();
                var targetThreadId = Win32.GetWindowThreadProcessId(target, out _);
                var attached = currentThreadId != targetThreadId && targetThreadId != 0 &&
                               Win32.AttachThreadInput(currentThreadId, targetThreadId, true);

                try
                {
                    var insertAfter = target;
                    foreach (var member in satellites)
                    {
                        if (Win32.SetWindowPos(
                                member.Hwnd,
                                insertAfter,
                                0,
                                0,
                                0,
                                0,
                                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER))
                        {
                            insertAfter = member.Hwnd;
                        }
                    }

                    if (!IsGroupZOrderContiguous(session, target))
                        ElevateGroupWithTopmostPulse(target, satellites);
                }
                finally
                {
                    if (attached)
                        Win32.AttachThreadInput(currentThreadId, targetThreadId, false);
                }
            }

            var contiguousAfter = IsGroupZOrderContiguous(session, target);
            session.LastForegroundHwnd = target;
            session.ZOrderSyncAttemptedForCurrentForeground = !contiguousAfter;

            if (!contiguousAfter)
                Status("Warning: Windows blocked bringing some group windows above an overlapping window.");
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }
    }

    private static void ElevateGroupWithTopmostPulse(IntPtr target, List<ExplorerWindow> satellites)
    {
        for (var i = satellites.Count - 1; i >= 0; i--)
            Win32.TryElevateNonTopmost(satellites[i].Hwnd, out _);

        Win32.TryElevateNonTopmost(target, out _);

        var insertAfter = target;
        foreach (var member in satellites)
        {
            if (Win32.SetWindowPos(
                    member.Hwnd,
                    insertAfter,
                    0,
                    0,
                    0,
                    0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER))
            {
                insertAfter = member.Hwnd;
            }
        }
    }

    private bool IsGroupZOrderContiguous(GroupSession session, IntPtr activeHwnd)
    {
        var visibleRects = new Dictionary<IntPtr, Win32.RECT>();
        foreach (var member in session.Members)
        {
            if (!Win32.IsWindow(member.Hwnd) || !Win32.IsWindowVisible(member.Hwnd) || Win32.IsIconic(member.Hwnd))
                continue;

            if (Win32.GetWindowRect(member.Hwnd, out var rect) && rect.IsValidSize)
                visibleRects[member.Hwnd] = rect;
        }

        return Win32.IsGroupZOrderContiguous(activeHwnd, visibleRects, _ownProcessId);
    }

    private List<string> ApplyTargetRects(
        GroupSession session,
        IReadOnlyDictionary<IntPtr, Win32.RECT> targets,
        bool includeAnchor)
    {
        var errors = new List<string>();
        _isApplyingProgrammaticChange = true;
        try
        {
            foreach (var member in session.Members)
            {
                if (!includeAnchor && member.Hwnd == session.Anchor.Hwnd)
                    continue;

                if (!Win32.IsWindow(member.Hwnd) || Win32.IsIconic(member.Hwnd))
                    continue;

                if (!targets.TryGetValue(member.Hwnd, out var targetRect))
                    continue;

                if (Win32.GetWindowRect(member.Hwnd, out var existingRect) && existingRect.Equals(targetRect))
                {
                    session.RecordActualRect(member.Hwnd, existingRect);
                    continue;
                }

                if (TryMoveWindow(member.Hwnd, targetRect, out var errorCode))
                {
                    if (Win32.GetWindowRect(member.Hwnd, out var actualRect) && actualRect.IsValidSize)
                    {
                        _expectedRects[member.Hwnd] = actualRect;
                        session.RecordActualRect(member.Hwnd, actualRect);
                    }
                    else
                    {
                        session.RecordActualRect(member.Hwnd, targetRect);
                    }
                }
                else
                {
                    errors.Add($"'{member.Title}' (Win32 error {errorCode})");
                }
            }
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }

        return errors;
    }

    private bool TryMoveWindow(IntPtr hwnd, Win32.RECT targetRect, out int errorCode)
    {
        errorCode = 0;
        _expectedRects[hwnd] = targetRect;
        _suppressMoveUntilUtc[hwnd] = DateTime.UtcNow.AddMilliseconds(250);

        if (Win32.IsZoomed(hwnd))
            Win32.ShowWindow(hwnd, Win32.SW_RESTORE);

        if (Win32.SetWindowPos(
                hwnd,
                IntPtr.Zero,
                targetRect.Left,
                targetRect.Top,
                targetRect.Width,
                targetRect.Height,
                Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE))
        {
            return true;
        }

        errorCode = Marshal.GetLastWin32Error();
        _expectedRects.Remove(hwnd);
        _suppressMoveUntilUtc.Remove(hwnd);
        return false;
    }

    private bool IsSuppressedProgrammaticRect(IntPtr hwnd, Win32.RECT observedRect)
    {
        if (!_suppressMoveUntilUtc.TryGetValue(hwnd, out var untilUtc))
            return false;

        if (DateTime.UtcNow > untilUtc)
        {
            _suppressMoveUntilUtc.Remove(hwnd);
            _expectedRects.Remove(hwnd);
            return false;
        }

        return _expectedRects.TryGetValue(hwnd, out var expected) && expected.Equals(observedRect);
    }

    private void PrepareWindowsForGrouping(IEnumerable<ExplorerWindow> windows)
    {
        _isApplyingProgrammaticChange = true;
        _suppressStateEventsUntilUtc = DateTime.UtcNow.AddMilliseconds(250);
        try
        {
            foreach (var window in windows)
            {
                if (!Win32.IsWindow(window.Hwnd))
                    continue;

                if (Win32.IsIconic(window.Hwnd) || Win32.IsZoomed(window.Hwnd))
                    Win32.ShowWindow(window.Hwnd, Win32.SW_RESTORE);
            }
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }
    }

    private static Dictionary<IntPtr, WindowSnapshot>? CaptureSnapshots(
        IEnumerable<ExplorerWindow> windows,
        out string failedWindow)
    {
        failedWindow = string.Empty;
        var snapshots = new Dictionary<IntPtr, WindowSnapshot>();
        foreach (var window in windows)
        {
            if (!Win32.TryGetWindowSnapshot(window.Hwnd, out var snapshot))
            {
                failedWindow = window.Title;
                return null;
            }
            snapshots[window.Hwnd] = snapshot;
        }
        return snapshots;
    }

    private List<string> RestoreWindows(IReadOnlyList<RestoreInstruction> instructions)
    {
        var errors = new List<string>();
        _isApplyingProgrammaticChange = true;
        _suppressStateEventsUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
        try
        {
            foreach (var item in instructions)
            {
                if (!Win32.IsWindow(item.Hwnd))
                    continue;

                if (!Win32.TryRestoreSnapshot(item.Hwnd, item.Snapshot, out var errorCode))
                    errors.Add($"0x{item.Hwnd.ToInt64():X} (Win32 error {errorCode})");
            }
        }
        finally
        {
            _isApplyingProgrammaticChange = false;
        }
        return errors;
    }

    private void DetachAllInternal(string message)
    {
        // Stop synchronization first, restore surviving original HWNDs, then clear group state.
        _syncTimer.Stop();
        var session = _session;
        if (session is null)
        {
            Status("No active group.");
            return;
        }

        var restoreList = session.BuildDetachAllRestoreList(Win32.IsWindow);
        var errors = RestoreWindows(restoreList);

        _session = null;
        ClearTrackingMaps();
        UpdateRowSlotLabels();

        Status(errors.Count == 0 ? message : $"{message} Warning: {string.Join("; ", errors)}");
    }

    private void ClearTrackingMaps()
    {
        _expectedRects.Clear();
        _suppressMoveUntilUtc.Clear();
    }

    private void UpdateRowSlotLabels()
    {
        foreach (var row in _windows)
            row.SlotLabel = FormatSlotLabel(row.Window.Hwnd);
    }

    private string FormatSlotLabel(IntPtr hwnd)
    {
        if (_session is null)
            return "—";

        var index = _session.IndexOf(hwnd);
        if (index < 0)
            return "—";

        return index == 0 ? "#1 (Main)" : $"#{index + 1}";
    }

    private LayoutKind SelectedLayout()
    {
        return LayoutBox.SelectedIndex switch
        {
            1 => LayoutKind.Horizontal,
            2 => LayoutKind.Vertical,
            _ => LayoutKind.AutoGrid
        };
    }

    private void SetLayoutBoxSelection(LayoutKind layout)
    {
        _isUpdatingLayoutBox = true;
        try
        {
            LayoutBox.SelectedIndex = layout switch
            {
                LayoutKind.Horizontal => 1,
                LayoutKind.Vertical => 2,
                _ => 0
            };
        }
        finally
        {
            _isUpdatingLayoutBox = false;
        }
    }

    private void Status(string message) => StatusText.Text = message;

    protected override void OnClosed(EventArgs e)
    {
        _isClosing = true;
        _syncTimer.Stop();

        if (_session is not null)
            DetachAllInternal("Restored windows on exit.");

        foreach (var hook in _eventHooks)
            Win32.UnhookWinEvent(hook);
        _eventHooks.Clear();

        base.OnClosed(e);
    }
}

public sealed class ExplorerWindowRow : INotifyPropertyChanged
{
    private string _slotLabel;

    public ExplorerWindowRow(ExplorerWindow window, string slotLabel)
    {
        Window = window;
        _slotLabel = slotLabel;
    }

    public ExplorerWindow Window { get; }
    public string Title => Window.Title;
    public string Folder => Window.Folder;
    public string HwndHex => Window.HwndHex;

    public string SlotLabel
    {
        get => _slotLabel;
        set
        {
            if (_slotLabel == value)
                return;
            _slotLabel = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SlotLabel)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
