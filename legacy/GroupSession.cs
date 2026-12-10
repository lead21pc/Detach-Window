using System.Collections.ObjectModel;

namespace ExplorerWorkspace;

public enum LayoutKind
{
    AutoGrid,
    Horizontal,
    Vertical
}

public sealed record ExplorerWindow(IntPtr Hwnd, string Title, string Folder)
{
    public string HwndHex => $"0x{Hwnd.ToInt64():X}";
}

public readonly record struct WindowSize(int Width, int Height);

public readonly record struct RestoreInstruction(IntPtr Hwnd, WindowSnapshot Snapshot);

public readonly record struct LayoutChangeResult(
    IReadOnlyDictionary<IntPtr, Win32.RECT> TargetRects,
    bool GroupDissolved,
    IReadOnlyList<RestoreInstruction> ToRestore,
    ExplorerWindow? PromotedAnchor,
    bool MembersChanged = false);

public sealed record SavedLayout(LayoutKind Layout, List<SavedWindow> Windows);

public sealed record SavedWindow(string Title, string Folder, Win32.RECT Rect);

public sealed class GroupSession
{
    public const int MinWindowWidth = 240;
    public const int MinWindowHeight = 180;
    public const int LayoutSpacing = 0;
    public const int WorkAreaPadding = 0;

    private readonly List<ExplorerWindow> _members;
    private readonly Dictionary<IntPtr, WindowSnapshot> _originalSnapshots;
    private readonly Dictionary<IntPtr, Win32.RECT> _lastKnownRects;

    private GroupSession(
        List<ExplorerWindow> members,
        Dictionary<IntPtr, WindowSnapshot> originalSnapshots,
        LayoutKind layout,
        Win32.RECT anchorRect,
        WindowSize currentWindowSize,
        int lockedGridColumns)
    {
        _members = members;
        _originalSnapshots = originalSnapshots;
        Layout = layout;
        AnchorOrigin = (anchorRect.Left, anchorRect.Top);
        CurrentWindowSize = currentWindowSize;
        LockedGridColumns = lockedGridColumns;
        _lastKnownRects = new Dictionary<IntPtr, Win32.RECT>();

        foreach (var member in _members)
            _lastKnownRects[member.Hwnd] = originalSnapshots[member.Hwnd].NormalRect;
    }

    public ExplorerWindow Anchor => _members[0];
    public IReadOnlyList<ExplorerWindow> Members => _members;
    public IReadOnlyDictionary<IntPtr, WindowSnapshot> OriginalSnapshots =>
        new ReadOnlyDictionary<IntPtr, WindowSnapshot>(_originalSnapshots);
    public LayoutKind Layout { get; private set; }
    public (int Left, int Top) AnchorOrigin { get; private set; }
    public WindowSize CurrentWindowSize { get; private set; }
    public int LockedGridColumns { get; private set; }
    public bool IsMinimized { get; set; }
    public IntPtr LastForegroundHwnd { get; set; }
    public bool ZOrderSyncAttemptedForCurrentForeground { get; set; }

    public bool ObserveForegroundChange(IntPtr foregroundHwnd, bool isGroupZOrderContiguous)
    {
        if (foregroundHwnd == IntPtr.Zero)
            return false;

        if (!Contains(foregroundHwnd))
        {
            LastForegroundHwnd = foregroundHwnd;
            ZOrderSyncAttemptedForCurrentForeground = false;
            return false;
        }

        if (foregroundHwnd != LastForegroundHwnd)
        {
            LastForegroundHwnd = foregroundHwnd;
            ZOrderSyncAttemptedForCurrentForeground = true;
            return true;
        }

        if (isGroupZOrderContiguous)
        {
            ZOrderSyncAttemptedForCurrentForeground = false;
            return false;
        }

        if (!ZOrderSyncAttemptedForCurrentForeground)
        {
            ZOrderSyncAttemptedForCurrentForeground = true;
            return true;
        }

        return false;
    }

    public bool Contains(IntPtr hwnd) => _members.Any(w => w.Hwnd == hwnd);

    public int IndexOf(IntPtr hwnd)
    {
        for (var i = 0; i < _members.Count; i++)
        {
            if (_members[i].Hwnd == hwnd)
                return i;
        }
        return -1;
    }

    public bool TryGetLastKnownRect(IntPtr hwnd, out Win32.RECT rect) =>
        _lastKnownRects.TryGetValue(hwnd, out rect);

    public void RecordActualRect(IntPtr hwnd, Win32.RECT rect)
    {
        if (!Contains(hwnd))
            return;

        _lastKnownRects[hwnd] = rect;
        if (hwnd == Anchor.Hwnd)
            AnchorOrigin = (rect.Left, rect.Top);
    }

    public static GroupSession Create(
        IReadOnlyList<ExplorerWindow> selectedWindows,
        IReadOnlyDictionary<IntPtr, WindowSnapshot> capturedSnapshots,
        LayoutKind layout,
        Win32.RECT workArea)
    {
        if (selectedWindows.Count < 2)
            throw new ArgumentException("A group requires at least 2 windows.", nameof(selectedWindows));

        var distinctMembers = new List<ExplorerWindow>();
        var snapshots = new Dictionary<IntPtr, WindowSnapshot>();
        var seen = new HashSet<IntPtr>();

        foreach (var window in selectedWindows)
        {
            if (!seen.Add(window.Hwnd))
                continue;
            if (!capturedSnapshots.TryGetValue(window.Hwnd, out var snapshot))
                throw new ArgumentException($"Missing original snapshot for HWND 0x{window.Hwnd.ToInt64():X}.", nameof(capturedSnapshots));

            distinctMembers.Add(window);
            snapshots[window.Hwnd] = snapshot;
        }

        if (distinctMembers.Count < 2)
            throw new ArgumentException("A group requires at least 2 distinct windows.", nameof(selectedWindows));

        var (cols, cellSize) = ComputeZoneGeometry(layout, distinctMembers.Count, workArea);
        var anchorRect = Win32.RECT.From(
            workArea.Left + WorkAreaPadding,
            workArea.Top + WorkAreaPadding,
            cellSize.Width,
            cellSize.Height);

        return new GroupSession(distinctMembers, snapshots, layout, anchorRect, cellSize, cols);
    }

    public static GroupSession CreateFromRestoredRects(
        IReadOnlyList<ExplorerWindow> matchedWindows,
        IReadOnlyDictionary<IntPtr, WindowSnapshot> preRestoreSnapshots,
        IReadOnlyDictionary<IntPtr, Win32.RECT> restoredRects,
        LayoutKind layout)
    {
        if (matchedWindows.Count < 2)
            throw new ArgumentException("A group requires at least 2 windows.", nameof(matchedWindows));

        var distinctMembers = new List<ExplorerWindow>();
        var snapshots = new Dictionary<IntPtr, WindowSnapshot>();
        var seen = new HashSet<IntPtr>();

        foreach (var window in matchedWindows)
        {
            if (!seen.Add(window.Hwnd))
                continue;
            if (!preRestoreSnapshots.TryGetValue(window.Hwnd, out var snapshot))
                throw new ArgumentException($"Missing pre-restore snapshot for HWND 0x{window.Hwnd.ToInt64():X}.", nameof(preRestoreSnapshots));

            distinctMembers.Add(window);
            snapshots[window.Hwnd] = snapshot;
        }

        var mainRect = restoredRects[distinctMembers[0].Hwnd];
        var size = new WindowSize(
            Math.Max(MinWindowWidth, mainRect.Width),
            Math.Max(MinWindowHeight, mainRect.Height));
        var cols = ComputeGridColumns(layout, distinctMembers.Count);

        var session = new GroupSession(distinctMembers, snapshots, layout, mainRect, size, cols);
        foreach (var kvp in restoredRects)
            session._lastKnownRects[kvp.Key] = kvp.Value;

        return session;
    }

    public IReadOnlyDictionary<IntPtr, Win32.RECT> ComputeTargetRects()
    {
        return ComputeTargetRectsFrom(AnchorOrigin.Left, AnchorOrigin.Top, CurrentWindowSize);
    }

    public IReadOnlyDictionary<IntPtr, Win32.RECT> SyncFromAnchorRect(Win32.RECT currentAnchorRect)
    {
        AnchorOrigin = (currentAnchorRect.Left, currentAnchorRect.Top);

        var newWidth = Math.Max(MinWindowWidth, currentAnchorRect.Width);
        var newHeight = Math.Max(MinWindowHeight, currentAnchorRect.Height);
        CurrentWindowSize = new WindowSize(newWidth, newHeight);
        _lastKnownRects[Anchor.Hwnd] = currentAnchorRect;

        return ComputeTargetRectsFrom(currentAnchorRect.Left, currentAnchorRect.Top, CurrentWindowSize);
    }

    public IReadOnlyDictionary<IntPtr, Win32.RECT> ChangeLayout(LayoutKind newLayout, Win32.RECT workArea)
    {
        Layout = newLayout;
        var (cols, cellSize) = ComputeZoneGeometry(newLayout, _members.Count, workArea);
        LockedGridColumns = cols;
        CurrentWindowSize = cellSize;
        AnchorOrigin = (workArea.Left + WorkAreaPadding, workArea.Top + WorkAreaPadding);

        return ComputeTargetRects();
    }

    public IReadOnlyDictionary<IntPtr, Win32.RECT> AddMembers(
        IReadOnlyList<ExplorerWindow> newWindows,
        IReadOnlyDictionary<IntPtr, WindowSnapshot> capturedSnapshots,
        Win32.RECT workArea)
    {
        var addedAny = false;
        foreach (var window in newWindows)
        {
            if (Contains(window.Hwnd))
                continue;
            if (!capturedSnapshots.TryGetValue(window.Hwnd, out var snapshot))
                continue;

            _members.Add(window);
            // Preserve any existing original snapshot if a window was ever tracked in this session.
            _originalSnapshots.TryAdd(window.Hwnd, snapshot);
            _lastKnownRects[window.Hwnd] = snapshot.NormalRect;
            addedAny = true;
        }

        if (!addedAny)
            return ComputeTargetRects();

        var requiredCols = ComputeGridColumns(Layout, _members.Count);
        if (Layout == LayoutKind.AutoGrid)
            LockedGridColumns = Math.Max(LockedGridColumns, requiredCols);
        else
            LockedGridColumns = requiredCols;

        // Keep current cell size if the expanded grid still fits the monitor dimensions
        // (e.g., removing #4 from a 2x2 grid and plugging #5 back into slot #4 without jitter).
        // Only recompute zone sizes if the new member count cannot fit on screen at current cell size.
        var candidate = ComputeTargetRects();
        if (!GridDimensionsFitWorkArea(workArea))
        {
            var (cols, cellSize) = ComputeZoneGeometry(Layout, _members.Count, workArea);
            LockedGridColumns = cols;
            CurrentWindowSize = cellSize;
            AnchorOrigin = (workArea.Left + WorkAreaPadding, workArea.Top + WorkAreaPadding);
            candidate = ComputeTargetRects();
        }

        return candidate;
    }

    public LayoutChangeResult DetachMembers(IReadOnlyCollection<IntPtr> hwndsToDetach)
    {
        if (hwndsToDetach.Count == 0)
            return new LayoutChangeResult(ComputeTargetRects(), false, Array.Empty<RestoreInstruction>(), null);

        var detachSet = hwndsToDetach.Where(Contains).ToHashSet();
        if (detachSet.Count == 0)
            return new LayoutChangeResult(ComputeTargetRects(), false, Array.Empty<RestoreInstruction>(), null);

        var previousAnchorHwnd = Anchor.Hwnd;
        var toRestore = new List<RestoreInstruction>();

        foreach (var member in _members.Where(m => detachSet.Contains(m.Hwnd)).ToList())
        {
            _members.Remove(member);
            _lastKnownRects.Remove(member.Hwnd);
            if (_originalSnapshots.TryGetValue(member.Hwnd, out var snapshot))
            {
                toRestore.Add(new RestoreInstruction(member.Hwnd, snapshot));
                // Once explicitly detached and scheduled for restoration, remove its session snapshot
                // so re-attaching it later captures its new pre-attach position.
                _originalSnapshots.Remove(member.Hwnd);
            }
        }

        // If fewer than 2 windows remain, dissolve the group and restore the last surviving window too.
        if (_members.Count < 2)
        {
            foreach (var remaining in _members)
            {
                if (_originalSnapshots.TryGetValue(remaining.Hwnd, out var snapshot))
                    toRestore.Add(new RestoreInstruction(remaining.Hwnd, snapshot));
            }
            _members.Clear();
            _lastKnownRects.Clear();
            return new LayoutChangeResult(
                new Dictionary<IntPtr, Win32.RECT>(),
                GroupDissolved: true,
                toRestore,
                PromotedAnchor: null);
        }

        ExplorerWindow? promotedAnchor = null;
        if (detachSet.Contains(previousAnchorHwnd))
        {
            promotedAnchor = _members[0];
            // Keep CurrentWindowSize and AnchorOrigin stable; shift remaining members cleanly into place.
            // OriginalSnapshots for all surviving members remain completely untouched.
        }

        // Keep CurrentWindowSize and LockedGridColumns intact so swapping a module (remove #4, add #5)
        // does not jump or resize the surviving slots.
        return new LayoutChangeResult(
            ComputeTargetRects(),
            GroupDissolved: false,
            toRestore,
            promotedAnchor,
            MembersChanged: true);
    }

    public LayoutChangeResult PruneClosedWindows(Func<IntPtr, bool> isWindowAlive)
    {
        var previousAnchorHwnd = Anchor.Hwnd;
        var deadMembers = _members.Where(m => !isWindowAlive(m.Hwnd)).ToList();
        if (deadMembers.Count == 0)
            return new LayoutChangeResult(ComputeTargetRects(), false, Array.Empty<RestoreInstruction>(), null, MembersChanged: false);

        foreach (var dead in deadMembers)
        {
            _members.Remove(dead);
            _lastKnownRects.Remove(dead.Hwnd);
            // Intentionally keep _originalSnapshots immutable (do not mutate/delete).
        }

        if (_members.Count < 2)
        {
            var toRestore = new List<RestoreInstruction>();
            foreach (var remaining in _members)
            {
                if (isWindowAlive(remaining.Hwnd) &&
                    _originalSnapshots.TryGetValue(remaining.Hwnd, out var snapshot))
                {
                    toRestore.Add(new RestoreInstruction(remaining.Hwnd, snapshot));
                }
            }

            _members.Clear();
            _lastKnownRects.Clear();
            return new LayoutChangeResult(
                new Dictionary<IntPtr, Win32.RECT>(),
                GroupDissolved: true,
                toRestore,
                PromotedAnchor: null);
        }

        ExplorerWindow? promotedAnchor = null;
        if (Anchor.Hwnd != previousAnchorHwnd)
        {
            promotedAnchor = Anchor;
            // Anchor promoted without touching OriginalSnapshots or resetting CurrentWindowSize.
            if (_lastKnownRects.TryGetValue(promotedAnchor.Hwnd, out var promotedRect))
                AnchorOrigin = (promotedRect.Left, promotedRect.Top);
        }

        return new LayoutChangeResult(
            ComputeTargetRects(),
            GroupDissolved: false,
            Array.Empty<RestoreInstruction>(),
            promotedAnchor,
            MembersChanged: true);
    }

    public IReadOnlyList<RestoreInstruction> BuildDetachAllRestoreList(Func<IntPtr, bool> isWindowAlive)
    {
        var list = new List<RestoreInstruction>();
        foreach (var member in _members)
        {
            if (isWindowAlive(member.Hwnd) &&
                _originalSnapshots.TryGetValue(member.Hwnd, out var snapshot))
            {
                list.Add(new RestoreInstruction(member.Hwnd, snapshot));
            }
        }
        return list;
    }

    public static (int Columns, WindowSize CellSize) ComputeZoneGeometry(
        LayoutKind layout,
        int memberCount,
        Win32.RECT workArea)
    {
        var count = Math.Max(1, memberCount);
        var cols = ComputeGridColumns(layout, count);
        var rows = (int)Math.Ceiling((double)count / cols);

        var usableWidth = Math.Max(MinWindowWidth, workArea.Width - 2 * WorkAreaPadding - LayoutSpacing * (cols - 1));
        var usableHeight = Math.Max(MinWindowHeight, workArea.Height - 2 * WorkAreaPadding - LayoutSpacing * (rows - 1));

        var cellWidth = Math.Max(MinWindowWidth, usableWidth / cols);
        var cellHeight = Math.Max(MinWindowHeight, usableHeight / rows);

        return (cols, new WindowSize(cellWidth, cellHeight));
    }

    private static int ComputeGridColumns(LayoutKind layout, int count) => layout switch
    {
        LayoutKind.Horizontal => Math.Max(1, count),
        LayoutKind.Vertical => 1,
        _ => Math.Max(2, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, count))))
    };

    private IReadOnlyDictionary<IntPtr, Win32.RECT> ComputeTargetRectsFrom(
        int originLeft,
        int originTop,
        WindowSize cellSize)
    {
        var result = new Dictionary<IntPtr, Win32.RECT>(_members.Count);
        var cols = Layout switch
        {
            LayoutKind.Horizontal => Math.Max(1, _members.Count),
            LayoutKind.Vertical => 1,
            _ => Math.Max(2, LockedGridColumns)
        };

        for (var i = 0; i < _members.Count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var left = originLeft + col * (cellSize.Width + LayoutSpacing);
            var top = originTop + row * (cellSize.Height + LayoutSpacing);
            result[_members[i].Hwnd] = Win32.RECT.From(left, top, cellSize.Width, cellSize.Height);
        }

        return result;
    }

    private bool GridDimensionsFitWorkArea(Win32.RECT workArea)
    {
        const int tolerance = 24;
        var cols = Layout switch
        {
            LayoutKind.Horizontal => Math.Max(1, _members.Count),
            LayoutKind.Vertical => 1,
            _ => Math.Max(2, LockedGridColumns)
        };
        var rows = (int)Math.Ceiling((double)_members.Count / cols);
        var totalWidth = cols * CurrentWindowSize.Width + Math.Max(0, cols - 1) * LayoutSpacing;
        var totalHeight = rows * CurrentWindowSize.Height + Math.Max(0, rows - 1) * LayoutSpacing;

        return totalWidth <= workArea.Width + tolerance && totalHeight <= workArea.Height + tolerance;
    }

    public static List<(ExplorerWindow Window, SavedWindow Saved)> MatchSavedWindows(
        IReadOnlyList<SavedWindow> savedWindows,
        IReadOnlyList<ExplorerWindow> openWindows)
    {
        var matched = new List<(ExplorerWindow Window, SavedWindow Saved)>();
        var usedHwnds = new HashSet<IntPtr>();

        foreach (var saved in savedWindows)
        {
            // Match by folder path first, then fall back to window title.
            var match = openWindows.FirstOrDefault(w =>
                !usedHwnds.Contains(w.Hwnd) &&
                !string.IsNullOrWhiteSpace(saved.Folder) &&
                string.Equals(w.Folder, saved.Folder, StringComparison.OrdinalIgnoreCase));

            match ??= openWindows.FirstOrDefault(w =>
                !usedHwnds.Contains(w.Hwnd) &&
                !string.IsNullOrWhiteSpace(saved.Title) &&
                string.Equals(w.Title, saved.Title, StringComparison.OrdinalIgnoreCase));

            if (match is null)
                continue;

            usedHwnds.Add(match.Hwnd);
            matched.Add((match, saved));
        }

        return matched;
    }
}
