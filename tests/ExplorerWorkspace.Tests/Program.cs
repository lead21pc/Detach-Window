using ExplorerWorkspace;

var tests = new (string Name, Action Run)[]
{
    ("Attach AutoGrid on 32\" screen divides work area evenly (2 and 4 windows)", TestAttachAutoGrid32Inch),
    ("Attach Horizontal and Vertical divide work area evenly", TestAttachHorizontalAndVertical),
    ("Move anchor moves all satellites with exact relative positions", TestMoveAnchor),
    ("Resize anchor width-only resizes all satellites (no 520 lock)", TestResizeWidthOnly),
    ("Resize anchor height-only works above old 560 cap", TestResizeHeightOnly),
    ("Resize anchor combined works across AutoGrid, Horizontal, Vertical", TestResizeCombinedAllLayouts),
    ("DetachAll restores exact original snapshots and ignores closed/unknown HWNDs", TestDetachAllInvariants),
    ("Closing anchor promotes next member without destroying OriginalSnapshots", TestCloseAnchorPreservesOriginals),
    ("Closing satellites stays healthy and dissolves cleanly when 1 remains", TestCloseSatelliteAndDissolve),
    ("Modular workflow: detach #4 preserves #1-#3 size/position, attach #5 fills slot #4", TestModularSwapLoreWorkflow),
    ("Adding member that would overflow screen recomputes zone size to fit", TestAddMemberOverflowRefits),
    ("Detaching anchor individually restores it and promotes #2 safely", TestDetachSelectedAnchor),
    ("Changing layout recomputes zones while keeping OriginalSnapshots immutable", TestChangeLayoutPreservesOriginals),
    ("MatchSavedWindows matches folder first, falls back to title, aligns rects", TestMatchSavedWindows),
    ("CreateFromRestoredRects preserves pre-restore snapshots for DetachAll", TestRestoredSessionPreservesOriginals),
    ("Foreground leaving to detached window and returning to same member raises group", TestForegroundLeavingAndReturningToSameMemberRaisesGroup),
    ("Interleaved Z-order triggers single recovery and resets when contiguous", TestInterleavedZOrderTriggersSingleRecoveryAndResetsWhenContiguous),
    ("Win32 Z-order sentinels and rectangle intersection behave accurately", TestWin32SentinelsAndIntersection)
};

var passed = 0;
var failed = 0;

foreach (var (name, run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}");
        Console.WriteLine($"       {ex.Message}");
        failed++;
    }
}

Console.WriteLine();
Console.WriteLine($"Summary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

static ExplorerWindow Win(int id, string title, string folder) => new(new IntPtr(id), title, folder);

static WindowSnapshot Snap(int left, int top, int width, int height, bool maximized = false) =>
    new(Win32.RECT.From(left, top, width, height), WasMaximized: maximized, WasMinimized: false);

static void AssertEqual<T>(T expected, T actual, string context)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{context}: expected <{expected}>, got <{actual}>.");
}

static void AssertTrue(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

static void TestAttachAutoGrid32Inch()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "World", @"C:\Lore\World");
    var w2 = Win(2, "Faction", @"C:\Lore\Faction");
    var w3 = Win(3, "House X", @"C:\Lore\HouseX");
    var w4 = Win(4, "Land of X", @"C:\Lore\LandX");

    var snaps2 = new Dictionary<IntPtr, WindowSnapshot>
    {
        [w1.Hwnd] = Snap(100, 100, 900, 600),
        [w2.Hwnd] = Snap(400, 200, 800, 500)
    };
    var s2 = GroupSession.Create(new[] { w1, w2 }, snaps2, LayoutKind.AutoGrid, workArea);
    var r2 = s2.ComputeTargetRects();
    AssertEqual(new WindowSize(1280, 1400), s2.CurrentWindowSize, "2-window AutoGrid cell size");
    AssertEqual(Win32.RECT.From(0, 0, 1280, 1400), r2[w1.Hwnd], "2-window slot 1");
    AssertEqual(Win32.RECT.From(1280, 0, 1280, 1400), r2[w2.Hwnd], "2-window slot 2");

    var snaps4 = new Dictionary<IntPtr, WindowSnapshot>(snaps2)
    {
        [w3.Hwnd] = Snap(50, 50, 700, 500),
        [w4.Hwnd] = Snap(600, 300, 750, 550)
    };
    var s4 = GroupSession.Create(new[] { w1, w2, w3, w4 }, snaps4, LayoutKind.AutoGrid, workArea);
    var r4 = s4.ComputeTargetRects();
    AssertEqual(new WindowSize(1280, 700), s4.CurrentWindowSize, "4-window AutoGrid cell size");
    AssertEqual(Win32.RECT.From(0, 0, 1280, 700), r4[w1.Hwnd], "4-window slot 1");
    AssertEqual(Win32.RECT.From(1280, 0, 1280, 700), r4[w2.Hwnd], "4-window slot 2");
    AssertEqual(Win32.RECT.From(0, 700, 1280, 700), r4[w3.Hwnd], "4-window slot 3");
    AssertEqual(Win32.RECT.From(1280, 700, 1280, 700), r4[w4.Hwnd], "4-window slot 4");
}

static void TestAttachHorizontalAndVertical()
{
    var workArea = new Win32.RECT(0, 0, 3000, 1500);
    var windows = new[] { Win(1, "A", @"C:\A"), Win(2, "B", @"C:\B"), Win(3, "C", @"C:\C") };
    var snaps = windows.ToDictionary(w => w.Hwnd, w => Snap(10, 10, 800, 600));

    var horiz = GroupSession.Create(windows, snaps, LayoutKind.Horizontal, workArea);
    var hr = horiz.ComputeTargetRects();
    AssertEqual(Win32.RECT.From(0, 0, 1000, 1500), hr[windows[0].Hwnd], "Horizontal slot 1");
    AssertEqual(Win32.RECT.From(1000, 0, 1000, 1500), hr[windows[1].Hwnd], "Horizontal slot 2");
    AssertEqual(Win32.RECT.From(2000, 0, 1000, 1500), hr[windows[2].Hwnd], "Horizontal slot 3");

    var vert = GroupSession.Create(windows, snaps, LayoutKind.Vertical, workArea);
    var vr = vert.ComputeTargetRects();
    AssertEqual(Win32.RECT.From(0, 0, 3000, 500), vr[windows[0].Hwnd], "Vertical slot 1");
    AssertEqual(Win32.RECT.From(0, 500, 3000, 500), vr[windows[1].Hwnd], "Vertical slot 2");
    AssertEqual(Win32.RECT.From(0, 1000, 3000, 500), vr[windows[2].Hwnd], "Vertical slot 3");
}

static void TestMoveAnchor()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var windows = new[] { Win(1, "A", @"C:\A"), Win(2, "B", @"C:\B"), Win(3, "C", @"C:\C"), Win(4, "D", @"C:\D") };
    var snaps = windows.ToDictionary(w => w.Hwnd, w => Snap(100, 100, 800, 600));
    var session = GroupSession.Create(windows, snaps, LayoutKind.AutoGrid, workArea);

    var moved = session.SyncFromAnchorRect(Win32.RECT.From(200, 150, 1280, 700));
    AssertEqual(Win32.RECT.From(200, 150, 1280, 700), moved[windows[0].Hwnd], "Moved slot 1");
    AssertEqual(Win32.RECT.From(1480, 150, 1280, 700), moved[windows[1].Hwnd], "Moved slot 2");
    AssertEqual(Win32.RECT.From(200, 850, 1280, 700), moved[windows[2].Hwnd], "Moved slot 3");
    AssertEqual(Win32.RECT.From(1480, 850, 1280, 700), moved[windows[3].Hwnd], "Moved slot 4");
}

static void TestResizeWidthOnly()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var windows = new[] { Win(1, "A", @"C:\A"), Win(2, "B", @"C:\B") };
    var snaps = windows.ToDictionary(w => w.Hwnd, w => Snap(50, 50, 800, 600));
    var session = GroupSession.Create(windows, snaps, LayoutKind.Horizontal, workArea);

    var resized = session.SyncFromAnchorRect(Win32.RECT.From(0, 0, 900, 1400));
    AssertEqual(new WindowSize(900, 1400), session.CurrentWindowSize, "Width-only resize size");
    AssertEqual(Win32.RECT.From(900, 0, 900, 1400), resized[windows[1].Hwnd], "Satellite width-only resize");
}

static void TestResizeHeightOnly()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var windows = new[] { Win(1, "A", @"C:\A"), Win(2, "B", @"C:\B"), Win(3, "C", @"C:\C") };
    var snaps = windows.ToDictionary(w => w.Hwnd, w => Snap(50, 50, 800, 600));
    var session = GroupSession.Create(windows, snaps, LayoutKind.AutoGrid, workArea);

    // Height 920 intentionally exceeds the old broken 560px cap.
    var resized = session.SyncFromAnchorRect(Win32.RECT.From(0, 0, 1280, 920));
    AssertEqual(new WindowSize(1280, 920), session.CurrentWindowSize, "Height-only resize size");
    AssertEqual(Win32.RECT.From(1280, 0, 1280, 920), resized[windows[1].Hwnd], "Satellite 2 height-only");
    AssertEqual(Win32.RECT.From(0, 920, 1280, 920), resized[windows[2].Hwnd], "Satellite 3 height-only");
}

static void TestResizeCombinedAllLayouts()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var windows = new[] { Win(1, "A", @"C:\A"), Win(2, "B", @"C:\B"), Win(3, "C", @"C:\C") };
    var snaps = windows.ToDictionary(w => w.Hwnd, w => Snap(50, 50, 800, 600));

    foreach (var layout in new[] { LayoutKind.AutoGrid, LayoutKind.Horizontal, LayoutKind.Vertical })
    {
        var session = GroupSession.Create(windows, snaps, layout, workArea);
        var resized = session.SyncFromAnchorRect(Win32.RECT.From(100, 80, 777, 611));
        foreach (var w in windows)
        {
            AssertEqual(777, resized[w.Hwnd].Width, $"{layout} combined width for {w.Title}");
            AssertEqual(611, resized[w.Hwnd].Height, $"{layout} combined height for {w.Title}");
        }
    }
}

static void TestDetachAllInvariants()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(10, "A", @"C:\A");
    var w2 = Win(20, "B", @"C:\B");
    var w3 = Win(30, "C", @"C:\C");
    var orig1 = Snap(111, 222, 910, 610, maximized: true);
    var orig2 = Snap(333, 444, 820, 520);
    var orig3 = Snap(555, 111, 730, 530);

    var session = GroupSession.Create(
        new[] { w1, w2, w3 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = orig1, [w2.Hwnd] = orig2, [w3.Hwnd] = orig3 },
        LayoutKind.AutoGrid,
        workArea);

    session.SyncFromAnchorRect(Win32.RECT.From(300, 200, 640, 480));
    session.ChangeLayout(LayoutKind.Horizontal, workArea);

    // Simulate w2 closed and an unrelated new HWND 999 existing.
    var alive = new HashSet<IntPtr> { w1.Hwnd, w3.Hwnd, new IntPtr(999) };
    var restore = session.BuildDetachAllRestoreList(alive.Contains);

    AssertEqual(2, restore.Count, "Restore list only includes surviving original members");
    AssertEqual(orig1, restore.Single(r => r.Hwnd == w1.Hwnd).Snapshot, "Original snapshot for w1");
    AssertEqual(orig3, restore.Single(r => r.Hwnd == w3.Hwnd).Snapshot, "Original snapshot for w3");
    AssertTrue(restore.All(r => r.Hwnd != new IntPtr(999)), "Must not apply old RECT to newly opened HWND");
}

static void TestCloseAnchorPreservesOriginals()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var w3 = Win(3, "C", @"C:\C");
    var orig1 = Snap(10, 20, 800, 600);
    var orig2 = Snap(150, 250, 900, 700);
    var orig3 = Snap(350, 450, 850, 650);

    var session = GroupSession.Create(
        new[] { w1, w2, w3 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = orig1, [w2.Hwnd] = orig2, [w3.Hwnd] = orig3 },
        LayoutKind.AutoGrid,
        workArea);

    // Move & resize first so LastRects differs completely from OriginalSnapshots.
    session.SyncFromAnchorRect(Win32.RECT.From(50, 50, 700, 500));

    // Anchor w1 closes.
    var alive = new HashSet<IntPtr> { w2.Hwnd, w3.Hwnd };
    var prune = session.PruneClosedWindows(alive.Contains);

    AssertTrue(!prune.GroupDissolved, "Group must stay active with 2 surviving windows");
    AssertEqual(w2.Hwnd, prune.PromotedAnchor?.Hwnd, "w2 promoted to anchor");
    AssertEqual(w2.Hwnd, session.Anchor.Hwnd, "Session anchor updated to w2");

    // OriginalSnapshots must remain untouched!
    var restore = session.BuildDetachAllRestoreList(alive.Contains);
    AssertEqual(orig2, restore.Single(r => r.Hwnd == w2.Hwnd).Snapshot, "w2 original snapshot preserved after promotion");
    AssertEqual(orig3, restore.Single(r => r.Hwnd == w3.Hwnd).Snapshot, "w3 original snapshot preserved after promotion");
}

static void TestCloseSatelliteAndDissolve()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var w3 = Win(3, "C", @"C:\C");
    var orig1 = Snap(100, 100, 900, 600);
    var orig2 = Snap(200, 200, 900, 600);
    var orig3 = Snap(300, 300, 900, 600);

    var session = GroupSession.Create(
        new[] { w1, w2, w3 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = orig1, [w2.Hwnd] = orig2, [w3.Hwnd] = orig3 },
        LayoutKind.AutoGrid,
        workArea);

    // Close satellite w3 -> 2 remain.
    var step1 = session.PruneClosedWindows(h => h == w1.Hwnd || h == w2.Hwnd);
    AssertTrue(!step1.GroupDissolved, "Group remains active with 2 windows");
    AssertTrue(step1.MembersChanged, "MembersChanged is true when satellite closed");

    // Close satellite w2 -> only w1 remains -> group must dissolve and restore w1!
    var step2 = session.PruneClosedWindows(h => h == w1.Hwnd);
    AssertTrue(step2.GroupDissolved, "Group must dissolve when fewer than 2 windows remain");
    AssertEqual(1, step2.ToRestore.Count, "Last surviving window must be restored");
    AssertEqual(orig1, step2.ToRestore[0].Snapshot, "Last surviving window restored to exact original snapshot");
}

static void TestModularSwapLoreWorkflow()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var world = Win(1, "World", @"C:\Lore\World");
    var faction = Win(2, "Faction", @"C:\Lore\Faction");
    var houseX = Win(3, "House X", @"C:\Lore\HouseX");
    var landX = Win(4, "Land of X", @"C:\Lore\LandX");
    var charsX = Win(5, "Characters of X", @"C:\Lore\CharsX");

    var origWorld = Snap(50, 50, 800, 600);
    var origFaction = Snap(200, 100, 820, 610);
    var origHouse = Snap(350, 150, 840, 620);
    var origLand = Snap(500, 200, 860, 630);
    var origChars = Snap(900, 400, 780, 580);

    var session = GroupSession.Create(
        new[] { world, faction, houseX, landX },
        new Dictionary<IntPtr, WindowSnapshot>
        {
            [world.Hwnd] = origWorld,
            [faction.Hwnd] = origFaction,
            [houseX.Hwnd] = origHouse,
            [landX.Hwnd] = origLand
        },
        LayoutKind.AutoGrid,
        workArea);

    var initialRects = session.ComputeTargetRects();

    // Slightly shift the whole group (like dragging on a 32" screen) before doing a modular swap.
    var shiftedRects = session.SyncFromAnchorRect(Win32.RECT.From(60, 40, 1280, 700));

    // Detach only folder #4 (Land of X).
    var detach4 = session.DetachMembers(new[] { landX.Hwnd });
    AssertTrue(!detach4.GroupDissolved, "Group must stay active with 3 folders");
    AssertEqual(1, detach4.ToRestore.Count, "Only detached folder #4 is restored");
    AssertEqual(origLand, detach4.ToRestore[0].Snapshot, "Folder #4 restored to its exact original position");

    // Surviving folders #1-#3 must keep exact same size & position (no screen jump!).
    AssertEqual(shiftedRects[world.Hwnd], detach4.TargetRects[world.Hwnd], "World slot stays stationary");
    AssertEqual(shiftedRects[faction.Hwnd], detach4.TargetRects[faction.Hwnd], "Faction slot stays stationary");
    AssertEqual(shiftedRects[houseX.Hwnd], detach4.TargetRects[houseX.Hwnd], "House X slot stays stationary");

    // Attach folder #5 (Characters of X) into the active group.
    var afterAdd = session.AddMembers(
        new[] { charsX },
        new Dictionary<IntPtr, WindowSnapshot> { [charsX.Hwnd] = origChars },
        workArea);

    // #1-#3 still stationary, #5 snaps cleanly into the vacated #4 slot!
    AssertEqual(shiftedRects[world.Hwnd], afterAdd[world.Hwnd], "World stays stationary on add");
    AssertEqual(shiftedRects[faction.Hwnd], afterAdd[faction.Hwnd], "Faction stays stationary on add");
    AssertEqual(shiftedRects[houseX.Hwnd], afterAdd[houseX.Hwnd], "House X stays stationary on add");
    AssertEqual(shiftedRects[landX.Hwnd], afterAdd[charsX.Hwnd], "Characters of X fills vacated slot #4");
    AssertTrue(!initialRects[world.Hwnd].Equals(shiftedRects[world.Hwnd]), "Group remained at shifted position");

    // Final Detach All restores all 4 active members to their own original snapshots.
    var finalRestore = session.BuildDetachAllRestoreList(_ => true);
    AssertEqual(origWorld, finalRestore.Single(r => r.Hwnd == world.Hwnd).Snapshot, "World original snapshot");
    AssertEqual(origFaction, finalRestore.Single(r => r.Hwnd == faction.Hwnd).Snapshot, "Faction original snapshot");
    AssertEqual(origHouse, finalRestore.Single(r => r.Hwnd == houseX.Hwnd).Snapshot, "House X original snapshot");
    AssertEqual(origChars, finalRestore.Single(r => r.Hwnd == charsX.Hwnd).Snapshot, "Chars X original snapshot");
}

static void TestAddMemberOverflowRefits()
{
    var workArea = new Win32.RECT(0, 0, 2400, 1400);
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var w3 = Win(3, "C", @"C:\C");

    // Start with 2 horizontal slots (1200px each -> 100% screen width).
    var session = GroupSession.Create(
        new[] { w1, w2 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = Snap(0, 0, 800, 600), [w2.Hwnd] = Snap(100, 0, 800, 600) },
        LayoutKind.Horizontal,
        workArea);

    // Adding a 3rd window would overflow 3600 > 2400, so it must refit cleanly to 800px each.
    var targets = session.AddMembers(
        new[] { w3 },
        new Dictionary<IntPtr, WindowSnapshot> { [w3.Hwnd] = Snap(200, 0, 800, 600) },
        workArea);

    AssertEqual(new WindowSize(800, 1400), session.CurrentWindowSize, "Refitted horizontal width for 3 windows");
    AssertTrue(targets.Values.All(r => r.Right <= workArea.Right), "All windows fit inside work area");
}

static void TestDetachSelectedAnchor()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var w3 = Win(3, "C", @"C:\C");
    var orig1 = Snap(11, 22, 800, 600);
    var orig2 = Snap(33, 44, 810, 610);
    var orig3 = Snap(55, 66, 820, 620);

    var session = GroupSession.Create(
        new[] { w1, w2, w3 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = orig1, [w2.Hwnd] = orig2, [w3.Hwnd] = orig3 },
        LayoutKind.AutoGrid,
        workArea);

    var res = session.DetachMembers(new[] { w1.Hwnd });
    AssertTrue(!res.GroupDissolved, "Group stays active with w2 and w3");
    AssertEqual(w2.Hwnd, res.PromotedAnchor?.Hwnd, "w2 promoted to anchor");
    AssertEqual(orig1, res.ToRestore.Single().Snapshot, "Detached anchor restored to original");

    var remainingRestore = session.BuildDetachAllRestoreList(_ => true);
    AssertEqual(orig2, remainingRestore.Single(r => r.Hwnd == w2.Hwnd).Snapshot, "w2 original snapshot intact");
    AssertEqual(orig3, remainingRestore.Single(r => r.Hwnd == w3.Hwnd).Snapshot, "w3 original snapshot intact");
}

static void TestChangeLayoutPreservesOriginals()
{
    var workArea = new Win32.RECT(0, 0, 2400, 1200);
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var orig1 = Snap(12, 34, 700, 500);
    var orig2 = Snap(56, 78, 750, 550);

    var session = GroupSession.Create(
        new[] { w1, w2 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = orig1, [w2.Hwnd] = orig2 },
        LayoutKind.Horizontal,
        workArea);

    var vert = session.ChangeLayout(LayoutKind.Vertical, workArea);
    AssertEqual(Win32.RECT.From(0, 0, 2400, 600), vert[w1.Hwnd], "Switched to vertical slot 1");
    AssertEqual(Win32.RECT.From(0, 600, 2400, 600), vert[w2.Hwnd], "Switched to vertical slot 2");

    var restore = session.BuildDetachAllRestoreList(_ => true);
    AssertEqual(orig1, restore.Single(r => r.Hwnd == w1.Hwnd).Snapshot, "w1 original preserved");
    AssertEqual(orig2, restore.Single(r => r.Hwnd == w2.Hwnd).Snapshot, "w2 original preserved");
}

static void TestMatchSavedWindows()
{
    var saved = new List<SavedWindow>
    {
        new("World", @"C:\Lore\World", Win32.RECT.From(0, 0, 1000, 700)),
        new("Missing", @"C:\Lore\Missing", Win32.RECT.From(1000, 0, 1000, 700)),
        new("House X", @"C:\OldPath\HouseX", Win32.RECT.From(0, 700, 1000, 700))
    };

    var open = new List<ExplorerWindow>
    {
        Win(101, "House X", @"C:\NewPath\HouseX"), // title fallback match
        Win(102, "Renamed World", @"C:\Lore\World") // folder match
    };

    var matches = GroupSession.MatchSavedWindows(saved, open);
    AssertEqual(2, matches.Count, "Matched 2 windows");
    AssertEqual(new IntPtr(102), matches[0].Window.Hwnd, "First match is folder match");
    AssertEqual(saved[0].Rect, matches[0].Saved.Rect, "First match preserves saved[0] rect");
    AssertEqual(new IntPtr(101), matches[1].Window.Hwnd, "Second match is title fallback");
    AssertEqual(saved[2].Rect, matches[1].Saved.Rect, "Second match preserves saved[2] rect (not saved[1])");
}

static void TestRestoredSessionPreservesOriginals()
{
    var w1 = Win(1, "A", @"C:\A");
    var w2 = Win(2, "B", @"C:\B");
    var pre1 = Snap(10, 10, 600, 400);
    var pre2 = Snap(700, 10, 600, 400);

    var session = GroupSession.CreateFromRestoredRects(
        new[] { w1, w2 },
        new Dictionary<IntPtr, WindowSnapshot> { [w1.Hwnd] = pre1, [w2.Hwnd] = pre2 },
        new Dictionary<IntPtr, Win32.RECT>
        {
            [w1.Hwnd] = Win32.RECT.From(0, 0, 1280, 1400),
            [w2.Hwnd] = Win32.RECT.From(1280, 0, 1280, 1400)
        },
        LayoutKind.Horizontal);

    var restore = session.BuildDetachAllRestoreList(_ => true);
    AssertEqual(pre1, restore.Single(r => r.Hwnd == w1.Hwnd).Snapshot, "Pre-restore snapshot for w1 preserved");
    AssertEqual(pre2, restore.Single(r => r.Hwnd == w2.Hwnd).Snapshot, "Pre-restore snapshot for w2 preserved");
}

static void TestForegroundLeavingAndReturningToSameMemberRaisesGroup()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "Documents", @"C:\Documents");
    var w2 = Win(2, "Downloads", @"C:\Downloads");
    var w3 = Win(3, "Pictures", @"C:\Pictures");
    var externalDetached = new IntPtr(999);

    var session = GroupSession.Create(
        new[] { w1, w2, w3 },
        new Dictionary<IntPtr, WindowSnapshot>
        {
            [w1.Hwnd] = Snap(0, 0, 800, 600),
            [w2.Hwnd] = Snap(100, 0, 800, 600),
            [w3.Hwnd] = Snap(200, 0, 800, 600)
        },
        LayoutKind.AutoGrid,
        workArea);

    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: true), "Initial focus on #1 raises group");
    AssertTrue(!session.ObserveForegroundChange(externalDetached, isGroupZOrderContiguous: true), "External window does not raise group");
    AssertEqual(externalDetached, session.LastForegroundHwnd, "External window is tracked as last foreground");

    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: false), "Returning to #1 raises group above detached window");

    AssertTrue(!session.ObserveForegroundChange(externalDetached, isGroupZOrderContiguous: true), "Second visit to external window tracked");
    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: true), "Returning to #1 always triggers raise even if Z-order looks contiguous");
}

static void TestInterleavedZOrderTriggersSingleRecoveryAndResetsWhenContiguous()
{
    var workArea = new Win32.RECT(0, 0, 2560, 1400);
    var w1 = Win(1, "Documents", @"C:\Documents");
    var w2 = Win(2, "Downloads", @"C:\Downloads");

    var session = GroupSession.Create(
        new[] { w1, w2 },
        new Dictionary<IntPtr, WindowSnapshot>
        {
            [w1.Hwnd] = Snap(0, 0, 800, 600),
            [w2.Hwnd] = Snap(100, 0, 800, 600)
        },
        LayoutKind.AutoGrid,
        workArea);

    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: true), "Initial focus on #1 raises group");
    AssertTrue(!session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: true), "Contiguous poll resets attempted flag");
    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: false), "Interleaved Z-order triggers recovery once");
    AssertTrue(!session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: false), "Repeated poll while still interleaved does not spam");
    AssertTrue(!session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: true), "Contiguous again resets attempted flag");
    AssertTrue(session.ObserveForegroundChange(w1.Hwnd, isGroupZOrderContiguous: false), "Subsequent interleave triggers recovery again");
}

static void TestWin32SentinelsAndIntersection()
{
    AssertEqual(new IntPtr(-1), Win32.HWND_TOPMOST, "HWND_TOPMOST sentinel");
    AssertEqual(new IntPtr(-2), Win32.HWND_NOTOPMOST, "HWND_NOTOPMOST sentinel");

    var cell = Win32.RECT.From(1280, 0, 1280, 700);
    var overlapping = Win32.RECT.From(1000, 300, 900, 500);
    var adjacent = Win32.RECT.From(0, 0, 1280, 700);

    AssertTrue(cell.IntersectsWith(overlapping), "Overlapping detached window intersects cell");
    AssertTrue(!cell.IntersectsWith(adjacent), "Adjacent group cell does not falsely intersect");
}
