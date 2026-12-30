using FoldCall.Core;
using FoldCall.Interop;

var tests = new (string Name, Func<Task> Run)[]
{
    ("Attach preserves every member's DetachedBounds and DetachGroup restores them", Sync(TestAttachAndDetachGroupPreservesBounds)),
    ("UpdateDetachedBounds is ignored while attached and resumes after Detach", Sync(TestDetachedBoundsImmutableWhileAttached)),
    ("DetachMember restores detached member and auto-dissolves when fewer than 2 remain", Sync(TestDetachMemberAndAutoDissolve)),
    ("Closing window in a group dissolves or shrinks group cleanly", Sync(TestCloseWindowInGroup)),
    ("SummonDirectory reuses existing window and reports owning group", Sync(TestSummonDirectoryReuse)),
    ("A preset gathers folders and sends every one back to its place and its group", Sync(TestCallGathersAndSendsHome)),
    ("PaneLayout divides, grows and shrinks without holes", Sync(TestPaneLayout)),
    ("Folders join on the side they are put to", Sync(TestJoin)),
    ("Settings from before the app was called FoldCall are copied once", Sync(TestTakeOver)),
    ("A shortcut that programs or Windows need is pointed out", Sync(TestShortcuts)),
    ("WorkspaceStorage round-trip JSON and recovers from corrupted or invalid state", Sync(TestStorageRoundTripAndSanitize)),
    ("WorkspaceSnapshot notes only what changed and knows the way back", Sync(TestSnapshot)),
    ("FileOperationService async enumerate, filter, sort, new folder, rename, copy, move, cycle guard", TestFileOperationsAsync),
    ("FolderWatcher debounces burst filesystem changes into single notification", TestFolderWatcherDebounceAsync),
    ("ClearActiveSession resets windows/groups while preserving Theme and Presets", Sync(TestClearActiveSessionPreservesConfig)),
    ("InterceptWinE defaults to false, persists across Storage round-trip, and survives ClearActiveSession", Sync(TestInterceptWinEPersistence)),
    ("StartupArgs parses --tray flag and optional target directory cleanly", Sync(TestStartupArgsParsing)),
    ("StartupShortcutService creates and removes .lnk shortcut in Startup folder without Registry", Sync(TestStartupShortcutService)),
    ("SingleInstanceGuard detects primary/secondary and delivers IPC StartupCommand", TestSingleInstanceGuardIpcAsync),
    ("BoundsClamper clamps off-screen and oversized windows into target monitor work area", Sync(TestBoundsClamper)),
    ("FileOperationService skips directory junctions during recursive copy instead of looping", TestJunctionSkipDuringCopyAsync),
    ("Groups, macros and hotkeys of older versions become presets", Sync(TestOldSettings)),
    ("FolderWatcher concurrent Watch/Stop/file-write stress does not throw", TestFolderWatcherConcurrentStressAsync),
    ("SingleInstanceGuard scopes its pipe name by SessionId", Sync(TestSessionPipe)),
    ("WorkspaceStorage sets an unreadable state file aside instead of overwriting it", Sync(TestUnreadableStateIsBackedUp)),
    ("WorkspaceStorage waits for a briefly locked state file", TestBrieflyLockedStateIsLoadedAsync),
    ("Folder copy continues past a locked file and reports it", TestFolderCopyContinuesPastLockedFileAsync),
    ("Cross-volume folder move removes read-only sources and keeps incomplete ones", Sync(TestMoveDirectoryByCopy)),
    ("A preset uses the group that is already open", Sync(TestCallReusesOpenGroup)),
    ("ListReconciler reaches the desired order without touching unaffected items", Sync(TestListReconciler)),
    ("SummarizeErrors caps the number of lines", Sync(TestSummarizeErrors)),
    ("Undo knows what a copy or move made, and leaves out what it replaced", Sync(TestUndoHistory)),
    ("Ctrl+Z takes back only what the copy or move did, not what another program put there meanwhile", TestUndoTakesOnlyWhatItDid),
    ("A copy or move tells what arrived whole or in part, what was skipped, stopped or failed, and the name it got", TestTransferReportAsync),
    ("Chosen items go into a new folder in one step, which Ctrl+Z takes back without losing what came into the folder", TestMoveIntoNewFolderAsync),
    ("Ctrl+Z of a copy, a new folder or a new file takes only what is still as it was made, and keeps what came, changed or was replaced later", TestUndoKeepsWhatChangedLaterAsync),
    ("A file given at the start opens the folder it is in, to be chosen there; a folder opens as it is", Sync(TestStartupPlace)),
    ("WinMerge is found only where it really is, and gets the two paths, with all below them for folders", Sync(TestWinMerge)),
    ("Text or a picture saved as a file gets a free name, never replaces an item, and Ctrl+Z takes it back", TestCreateFileAsync),
    ("A save that fails is told once, and again when saving works", Sync(TestStateSaver)),
    ("The address is steps from the top, and This PC is above a drive on Windows", Sync(TestAddressSteps)),
    ("A file named portable next to the app keeps the data beside it", Sync(TestPortable)),
    ("A style file is written once, may leave things out, and a broken one gives the defaults", Sync(TestLookStyles)),
    ("Keys are read as they are written", Sync(TestShortcutText)),
    ("The key table lets no key do two things, and keeps only what the user changed", Sync(TestKeyTable)),
    ("A language file is written once, gets the new texts, and what it lacks stays English", Sync(TestTexts)),
    ("The Vietnamese file has every text of the app, and none it does not use", Sync(TestVietnameseIsComplete)),
    ("Items come back from the Recycle Bin, the newest copy, and only once", Sync(TestRecycleBin)),
    ("FolderWatcher keeps notifying while a file is written continuously", TestFolderWatcherMaxWaitAsync),
    ("FolderWatcher starts working once a missing folder appears", TestFolderWatcherMissingFolderAsync),
    ("FolderWatcher recovers after the watched folder is deleted and recreated", TestFolderWatcherRecoversAsync),
    ("FolderWatcher ignores a cancelled Watch call", TestFolderWatcherCancelledWatchAsync),
    ("PathResolver completes bare drives and resolves relative paths", Sync(TestPathResolver)),
    ("Copying a folder into a link that leads back into it is refused", TestCopyIntoLinkBackIntoSourceAsync),
    ("ShouldMoveOnDrop moves only within one drive and when the source allows it", Sync(TestShouldMoveOnDrop)),
    ("KeepReachable restores visible windows exactly and rescues unreachable ones", Sync(TestKeepReachable)),
    ("SingleInstanceGuard backs off while its pipe name is taken, then recovers", TestPipeBackoffAsync),
    ("A preset sends home a group that was there in its order, shape and place", Sync(TestReturnRestoresAGroupThatWasThere)),
    ("Presets sharing folders send them home in any order, each folder where the latest of them put it", Sync(TestSharedFoldersInEveryOrder)),
    ("Binding a called group with another folder, either way round, keeps what the user made", Sync(TestBindingInEitherDirectionKeepsTheUsersGroup)),
    ("A folder the user bound goes back to that group after later presets, in either order", Sync(TestUsersBindOutlivesThePresets)),
    ("Detaching frees the detached folder and the rest of the group", Sync(TestDetachingFreesBothSides)),
    ("Moving and reshaping a called window still sends it home", Sync(TestMovingAndReshapingStillGoHome)),
    ("An old group is bound again only once all its folders are free", Sync(TestOldGroupWaitsForAllItsFolders)),
    ("Folder and group windows that were minimised are minimised again", Sync(TestMinimisedWindowsAreMinimisedAgain)),
    ("Calls and their homes survive a restart", Sync(TestCallsSurviveARestart)),
    ("Calls of older versions are let go, and the user is told", Sync(TestOldCallsAreLetGo)),
    ("Sending home what was arranged by hand changes nothing", Sync(TestSendingHomeWithoutACall)),
    ("Search reads words, *.pdf and ? as Everything does, also in the filter of the open folder", Sync(TestSearchQuery)),
    ("Search finds names in subfolders, leaves out hidden ones, does not go round links and tells what it could not read", Sync(TestFolderSearch)),
    ("Search stops soon after a cancel and hands nothing over after it", Sync(TestFolderSearchCancels)),
    ("A rename refused because the item is in use names the programs that hold it, also on Ctrl+Z", TestRenameNamesUsersAsync),
    ("ItemUsers finds who holds a file and who stands in a folder, and nothing once they let go", Sync(TestItemUsers)),
    ("WorkspaceStorage saves although another program briefly holds the file", TestSaveWhileFileIsHeldAsync),
    ("The status adds up the size of the chosen files and names the folders it leaves out", Sync(TestSelectionSize)),
    ("Comparing two folders finds what one side lacks and what differs in size or date, and never calls two files the same", Sync(TestFolderComparison)),
    ("A preset's Open and Save dialogs go to the chosen folder, which is saved, and else to its first", Sync(TestDialogFolder)),
    ("Linked panes find the same way below their own anchors, and nothing outside them", Sync(TestPaneLink)),
    ("Batch rename numbers in the order shown, replaces exactly, and keeps the extension", Sync(TestBatchRenameNames)),
    ("Batch rename refuses bad names, and two files that would end with one name in one folder", Sync(TestBatchRenamePreview)),
    ("Batch rename orders a chain from its free end and takes a cycle through a temporary name", Sync(TestBatchRenamePlan)),
    ("A rename of capitals alone that fails half way puts the item back under its own name", Sync(TestCaseOnlyRenameFailsBack)),
    ("A batch rename never replaces a file, also one that appears after the preview", TestBatchRenameNeverReplacesAsync),
    ("A swap that fails half way is put back whole, the rest is renamed, and one Ctrl+Z takes the batch back", TestBatchRenameSwapFailsWholeAsync),
    ("Ctrl+Z of a batch leaves a file that took an old name alone and tells it", TestBatchRenameUndoLeavesNewFilesAsync),
    ("A batch rename refused because a file is in use names the program and renames the rest", TestBatchRenameNamesUsersAsync),
    ("WorkspaceStorage never saves over a state file it could not read, and loads it once it can", Sync(TestUnreadStateIsNeverSavedOver)),
    ("A rename that keeps the name adds no Ctrl+Z step; one of capitals alone does", TestRenameKeepingTheNameAddsNoStepAsync),
    ("A rename refuses a name that Windows would change or keeps for itself, and changes nothing", TestRenameRefusesNamesWindowsWouldChangeAsync),
    ("Type and drive names speak the language in use", Sync(TestTypeAndDriveNamesAreTranslated)),
    ("Two quick presses of Back go back two folders, and a folder chosen in the list of Back is reached at once", Sync(TestHistoryStepsAtOnce)),
    ("A folder of the history that is gone is left out, and the pane keeps its place", Sync(TestHistoryDropsGoneFolders)),
    ("Copied names are one line each, in the order given, with the way below the open folder for found items", Sync(TestCopiedNames)),
    ("The collection copies its files in one step, keeps what did not arrive with why, and copies only that again", TestFileCollectionAsync),
    ("Names with numbers are in the order of the numbers, the same at every reading", Sync(TestNameOrder)),
    ("The panel to go elsewhere lists visited folders once, and the folders of a branch only when asked", Sync(TestFolderTree))
};

var passed = 0;
var failed = 0;

foreach (var (name, run) in tests.Concat(UndoSafety.Cases))
{
    try
    {
        await run();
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

static Func<Task> Sync(Action action) => () =>
{
    action();
    return Task.CompletedTask;
};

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

static void TestAttachAndDetachGroupPreservesBounds()
{
    var c = new WorkspaceCoordinator();
    var b1 = new WindowBounds(10, 20, 700, 500);
    var b2 = new WindowBounds(800, 120, 650, 480);
    var b3 = new WindowBounds(300, 500, 720, 420);

    var w1 = c.CreateWindow(@"C:\Alpha", b1);
    var w2 = c.CreateWindow(@"C:\Beta", b2);
    var w3 = c.CreateWindow(@"C:\Gamma", b3);

    var group = c.Attach([w1.Id, w2.Id, w3.Id], groupBounds: new WindowBounds(0, 0, 1920, 1040));
    AssertEqual(3, group.MemberIds.Count, "Attached count");
    AssertEqual(group.Id, w1.GroupId, "w1 GroupId");
    AssertEqual(b1, w1.DetachedBounds, "w1 DetachedBounds preserved on attach");
    AssertEqual(b2, w2.DetachedBounds, "w2 DetachedBounds preserved on attach");
    AssertEqual(b3, w3.DetachedBounds, "w3 DetachedBounds preserved on attach");

    c.DetachGroup(group.Id);
    AssertEqual(0, c.ActiveGroups.Count, "No active groups remain");
    AssertTrue(w1.GroupId is null && w2.GroupId is null && w3.GroupId is null, "All windows independent");
    AssertEqual(b1, w1.DetachedBounds, "w1 exact bounds after detach");
    AssertEqual(b2, w2.DetachedBounds, "w2 exact bounds after detach");
    AssertEqual(b3, w3.DetachedBounds, "w3 exact bounds after detach");
}

static void TestDetachedBoundsImmutableWhileAttached()
{
    var c = new WorkspaceCoordinator();
    var orig = new WindowBounds(50, 60, 800, 600);
    var w1 = c.CreateWindow(@"C:\One", orig);
    var w2 = c.CreateWindow(@"C:\Two", new WindowBounds(900, 60, 800, 600));

    var group = c.Attach([w1.Id, w2.Id]);
    AssertTrue(!c.UpdateDetachedBounds(w1.Id, new WindowBounds(10, 10, 400, 400)), "Must reject detached bounds update while attached");
    AssertEqual(orig, w1.DetachedBounds, "Original DetachedBounds unchanged");

    c.UpdateGroupBounds(group.Id, new WindowBounds(200, 200, 1400, 900));
    AssertEqual(orig, w1.DetachedBounds, "Group move/resize does not alter member DetachedBounds");

    c.DetachGroup(group.Id);
    var updated = new WindowBounds(111, 222, 850, 610);
    AssertTrue(c.UpdateDetachedBounds(w1.Id, updated), "Detached bounds update allowed once independent");
    AssertEqual(updated, w1.DetachedBounds, "Updated detached bounds");
}

static void TestDetachMemberAndAutoDissolve()
{
    var c = new WorkspaceCoordinator();
    var b1 = new WindowBounds(10, 10, 600, 500);
    var b2 = new WindowBounds(20, 20, 610, 510);
    var b3 = new WindowBounds(30, 30, 620, 520);
    var w1 = c.CreateWindow(@"C:\A", b1);
    var w2 = c.CreateWindow(@"C:\B", b2);
    var w3 = c.CreateWindow(@"C:\C", b3);

    var group = c.Attach([w1.Id, w2.Id, w3.Id]);

    c.DetachMember(w2.Id);
    AssertTrue(w2.GroupId is null && w1.GroupId == group.Id && w3.GroupId == group.Id, "Only w2 is free");
    AssertEqual(b2, w2.DetachedBounds, "w2 detached bounds intact");
    AssertEqual(2, group.MemberIds.Count, "Group has 2 members left");
    AssertEqual(2, group.Shape.Count(), "And 2 panes");

    c.DetachMember(w1.Id);
    AssertTrue(w1.GroupId is null && w3.GroupId is null, "Both w1 and last member w3 restored");
    AssertEqual(b1, w1.DetachedBounds, "w1 bounds intact");
    AssertEqual(b3, w3.DetachedBounds, "w3 bounds intact");
    AssertEqual(0, c.ActiveGroups.Count, "No active groups remain");
}

static void TestCloseWindowInGroup()
{
    var c = new WorkspaceCoordinator();
    var b1 = new WindowBounds(40, 40, 700, 500);
    var w1 = c.CreateWindow(@"C:\A", b1);
    var w2 = c.CreateWindow(@"C:\B", new WindowBounds(80, 80, 700, 500));

    c.Attach([w1.Id, w2.Id]);
    c.CloseWindow(w2.Id);

    AssertEqual(0, c.ActiveGroups.Count, "Closing 2nd window dissolves group");
    AssertEqual(1, c.Windows.Count, "Only w1 remains");
    AssertTrue(w1.GroupId is null, "w1 returned to independent state");
    AssertEqual(b1, w1.DetachedBounds, "w1 keeps original detached bounds");
}

static void TestSummonDirectoryReuse()
{
    var c = new WorkspaceCoordinator();
    var b1 = new WindowBounds(123, 234, 777, 555);
    var w1 = c.CreateWindow(@"C:\Projects\App\", b1);

    var hit = c.SummonDirectory(OperatingSystem.IsWindows() ? @"c:\projects\app" : @"C:\Projects\App\");
    AssertEqual(w1.Id, hit.Id, "Reused same WindowId");
    AssertEqual(b1, hit.DetachedBounds, "DetachedBounds preserved");

    c.SummonDirectory(@"C:\Projects\Other");
    AssertEqual(2, c.Windows.Count, "Window count increased to 2");
}

static WindowBounds Somewhere() => new(100, 80, 900, 620);

static PresetItem Group(PaneLayout shape, params string[] directories) => new() { Directories = directories.ToList(), Shape = shape };

static PresetItem At(PresetItem item, WindowBounds bounds)
{
    item.Bounds = bounds;
    return item;
}

static void TestCallGathersAndSendsHome()
{
    var c = new WorkspaceCoordinator();
    var bA = new WindowBounds(15, 25, 640, 480);
    var bB = new WindowBounds(700, 25, 640, 480);
    var bG = new WindowBounds(40, 50, 1200, 700);
    var wA = c.CreateWindow(@"C:\Work\A", bA);
    var wB = c.CreateWindow(@"C:\Work\B", bB);
    var wAlone = c.CreateWindow(@"C:\Work\Alone", bA);
    var oldGroup = c.Attach([wA.Id, wB.Id], PaneLayout.Rows(2), bG);

    var place = new WindowBounds(5, 6, 700, 500);
    var preset = c.SavePreset("Job", [Group(PaneLayout.Columns(2), @"C:\Work\A", @"C:\Work\C"), new PresetItem { Directories = [@"C:\Work\Alone"], Bounds = place }]);
    var called = c.Call(preset, Somewhere, Somewhere);
    AssertEqual(2, called.Count, "A group and a folder were called");
    AssertEqual(called[0], wA.GroupId, "wA was taken from the old group");
    AssertTrue(wB.GroupId is null, "wB is left alone and therefore free");
    AssertEqual(bA, wA.DetachedBounds, "wA keeps its DetachedBounds");
    AssertEqual(place, wAlone.DetachedBounds, "The single folder came to its place");
    AssertEqual(4, c.Windows.Count, "Only C was opened");
    AssertTrue(c.FindShown(preset) is not null, "The preset is recognised on screen");

    // Called again after a part was closed: the way home stays the first one.
    c.CloseWindow(c.Windows.Single(w => w.Directory.EndsWith('C')).Id);
    c.Call(preset, Somewhere, Somewhere);

    c.TakeBack(preset.Id);
    AssertEqual(3, c.Windows.Count, "C is closed again");
    AssertEqual(bA, wAlone.DetachedBounds, "The single folder is back in its place");
    AssertTrue(c.ActiveGroups is [var again] && again.Id == oldGroup.Id && again.MemberIds.SequenceEqual([wA.Id, wB.Id]), "The old group is whole again");
    AssertEqual(bG, c.ActiveGroups[0].GroupBounds, "In its old place");
    AssertEqual(PaneLayout.Rows(2).ToString(), c.ActiveGroups[0].Shape.ToString(), "And its old shape");
    AssertTrue(!c.IsCalled(preset.Id), "Nothing is called any more");
}

static void TestPaneLayout()
{
    static string Look(PaneLayout layout) => string.Join(" ", layout.Places().Select(p => FormattableString.Invariant($"{p.X:0.##},{p.Y:0.##},{p.Width:0.##},{p.Height:0.##}")));

    AssertEqual("0,0,1,1", Look(PaneLayout.Auto(1)), "1 folder");
    AssertEqual("0,0,0.5,1 0.5,0,0.5,1", Look(PaneLayout.Auto(2)), "2 folders");
    AssertEqual("0,0,0.5,1 0.5,0,0.5,0.5 0.5,0.5,0.5,0.5", Look(PaneLayout.Auto(3)), "3 folders, no hole");
    for (var count = 1; count <= 12; count++)
    {
        foreach (var choice in PaneLayout.Choices(count).Select(c => c.Layout).Append(PaneLayout.Auto(count)))
        {
            AssertEqual(count, choice.Count(), $"Panes of {choice}");
            AssertTrue(Math.Abs(choice.Places().Sum(p => p.Width * p.Height) - 1) < 0.001, $"{choice} fills the window");
        }
    }

    // One pane gives up half; the others do not move.
    var (layout, first) = PaneLayout.Columns(2).Insert(new PaneLayout(), Side.Top, 1);
    AssertEqual(1, first, "The new pane comes before the one it is on top of");
    AssertEqual("0,0,0.5,1 0.5,0,0.5,0.5 0.5,0.5,0.5,0.5", Look(layout), "Divided pane");
    (layout, first) = layout.Insert(new PaneLayout(), Side.Left, 0);
    AssertEqual("0,0,0.25,1 0.25,0,0.25,1 0.5,0,0.5,0.5 0.5,0.5,0.5,0.5", Look(layout), "Beside a pane in the same direction");
    AssertEqual(3, layout.Parts.Count, "No needless levels");
    (layout, first) = layout.Insert(PaneLayout.Columns(2), Side.Bottom, null);
    AssertEqual(4, first, "Below everything");
    AssertEqual("0,0.5,0.5,0.5 0.5,0.5,0.5,0.5", string.Join(" ", Look(layout).Split(' ')[4..]), "Another group gets the lower half");
    AssertEqual("0,0,0.33,1 0.33,0,0.33,1 0.67,0,0.33,1", Look(PaneLayout.Columns(2).Insert(new PaneLayout(), Side.Right, null).Layout), "One more in a row of equals");

    // Taking panes out leaves neither holes nor levels behind.
    AssertEqual("0,0,0.5,1 0.5,0,0.5,1", Look(PaneLayout.Auto(3).Remove(2)), "Two left");
    AssertEqual("0,0,0.5,0.5 0.5,0,0.5,0.5 0,0.5,1,0.5", Look(PaneLayout.Auto(4).Remove(3)), "The last row fills up");

    var sized = PaneLayout.Columns(2);
    sized.SetSizes([0.01, 3]);
    AssertEqual(PaneLayout.MinSize, sized.Parts[0].Size, "A pane never disappears");
    AssertTrue(sized.HasShapeOf(PaneLayout.Columns(2)) && sized.ToString() != PaneLayout.Columns(2).ToString(), "Same shape, other sizes");
    AssertEqual(PaneLayout.Columns(2).ToString(), sized.Even().ToString(), "Equal again");
    AssertEqual(PaneLayout.Auto(3).ToString(), PaneLayout.For(3, sized).ToString(), "A layout for another number is replaced");

    // Damaged settings must not hang or crash the app.
    var damaged = new PaneLayout { Size = double.NaN, Parts = [new PaneLayout { Size = -4 }, null!, new PaneLayout { Parts = null! }] };
    AssertEqual("0,0,0.5,1 0.5,0,0.5,1", Look(PaneLayout.For(2, damaged)), "Repaired");
}

static void TestTakeOver() => WithTempDirectory(root =>
{
    var (oldPath, newPath) = (Path.Combine(root, "FolderWorkspace", "state.json"), Path.Combine(root, "FoldCall", "state.json"));
    AssertTrue(!WorkspaceStorage.TakeOverOldSettings(newPath, oldPath), "A new user has nothing to take over");
    Directory.CreateDirectory(Path.GetDirectoryName(oldPath)!);
    File.WriteAllText(oldPath, """{ "Theme": "Dark" }""");
    AssertTrue(WorkspaceStorage.TakeOverOldSettings(newPath, oldPath), "Taken over");
    AssertEqual("Dark", WorkspaceStorage.Load(newPath).Theme, "The settings are there");
    AssertTrue(File.Exists(oldPath), "The old ones are left alone");
    File.WriteAllText(newPath, """{ "Theme": "Light" }""");
    AssertTrue(!WorkspaceStorage.TakeOverOldSettings(newPath, oldPath), "Only once");
    AssertEqual("Light", WorkspaceStorage.Load(newPath).Theme, "New settings are never replaced");
});

static void TestShortcuts()
{
    const uint both = Shortcut.Control | Shortcut.Alt;
    AssertEqual("Ctrl+Alt+A", $"{new Shortcut(both, 'A')}", "Name");
    AssertEqual("Win+Shift+Num 5", $"{new Shortcut(Shortcut.Windows | Shortcut.Shift, 0x65)}", "Name of a key on the number pad");
    foreach (var (shortcut, verdict) in new (Shortcut, ShortcutVerdict)[]
    {
        (new(both, 'A'), ShortcutVerdict.Fine),
        (new(both, 0x70), ShortcutVerdict.Fine),
        (new(0, 'A'), ShortcutVerdict.Impossible),
        (new(Shortcut.Shift, 'A'), ShortcutVerdict.Doubtful),
        (new(Shortcut.Control, 'C'), ShortcutVerdict.Doubtful),
        (new(Shortcut.Control, 'J'), ShortcutVerdict.Doubtful),
        (new(Shortcut.Alt, 0x73), ShortcutVerdict.Doubtful),
        (new(Shortcut.Windows, 'E'), ShortcutVerdict.Doubtful),
        (new(0, 0x74), ShortcutVerdict.Doubtful)
    })
    {
        var (actual, reason) = shortcut.Judge();
        AssertEqual(verdict, actual, $"{shortcut}");
        AssertEqual(verdict != ShortcutVerdict.Fine, reason is not null, $"{shortcut} is explained");
    }

    AssertTrue(new Shortcut(Shortcut.Control, 'C').Judge().Reason!.Contains("copies"), "The reason names what is lost");
    AssertTrue(new Shortcut(both, 'E').Judge('€') is (ShortcutVerdict.Doubtful, { } euro) && euro.Contains('€'), "A character typed with AltGr");
}

static void TestJoin()
{
    var c = new WorkspaceCoordinator();
    var windows = Enumerable.Range(1, 5).Select(i => c.CreateWindow($@"C:\{i}")).ToList();
    var homes = windows.Select(w => w.DetachedBounds).ToList();
    string Members(FolderGroupState g) => string.Join("", g.MemberIds.Select(id => windows.FindIndex(w => w.Id == id) + 1));

    // 1 goes below 2: they share a new window, 2 on top.
    AssertEqual(new PaneRect(0, 0.5, 1, 0.5), c.PreviewJoin(windows[0].Id, windows[1].Id, new(Side.Bottom)), "Preview of the lower half");
    var group = c.Join(windows[0].Id, windows[1].Id, new(Side.Bottom), Somewhere);
    AssertEqual("21", Members(group), "2 on top of 1");
    AssertEqual(SplitKind.Rows, group.Shape.Split, "In rows");

    // 3 goes right of 1 only; the group keeps its window.
    var preview = c.PreviewJoin(windows[2].Id, group.Id, new(Side.Right, windows[0].Id));
    AssertEqual(new PaneRect(0.5, 0.5, 0.5, 0.5), preview, "Preview of a quarter");
    AssertEqual(group, c.Join(windows[2].Id, group.Id, new(Side.Right, windows[0].Id), Somewhere), "Same group");
    AssertEqual("213", Members(group), "3 beside 1");

    // Sizes made by the user stay when another folder simply joins.
    group.Shape.SetSizes([3, 1]);
    c.Join(group.Id, windows[3].Id, new(Side.Auto), Somewhere);
    AssertEqual("2413", Members(group), "4 shares the largest pane");
    AssertEqual(1.5, group.Shape.Parts[0].Size, "Sizes kept");

    c.DetachGroup(group.Id);
    AssertTrue(windows.Select(w => w.DetachedBounds).SequenceEqual(homes), "Everybody has the old place");
    group = c.Join(windows[0].Id, windows[1].Id, new(Side.Auto), Somewhere);
    c.Join(group.Id, windows[2].Id, new(Side.Auto), Somewhere);
    AssertEqual("123", Members(group), "Without a side they join in the order of the clicks");
    AssertEqual(PaneLayout.Auto(3).ToString(), group.Shape.ToString(), "And the app arranges them");
}

static void TestStorageRoundTripAndSanitize()
{
    var tempDir = Path.Combine(Path.GetTempPath(), $"fw_storage_{Guid.NewGuid():N}");
    Directory.CreateDirectory(tempDir);
    try
    {
        var path = Path.Combine(tempDir, "state.json");
        var c = new WorkspaceCoordinator { Theme = "Dark", Glass = GlassKind.Clear, GlassOpacity = 0.4 };
        var b1 = new WindowBounds(100, 120, 700, 500);
        var w1 = c.CreateWindow(@"C:\One", b1);
        var w2 = c.CreateWindow(@"C:\Two", new WindowBounds(850, 120, 700, 500));
        var group = c.Attach([w1.Id, w2.Id], PaneLayout.Rows(2), name: "MainPair");
        group.Shape.SetSizes([3, 1]);
        var preset = c.SavePreset("DevPair", [Group(PaneLayout.Columns(2), @"C:\One", @"C:\Two")]);
        preset.Key = new Shortcut(3, 0x44);
        c.NoteRecorded(preset.Id, new WorkspaceSnapshot(c), [group.Id]);

        WorkspaceStorage.Save(c.ToPersistedState(), path);
        var loaded = WorkspaceStorage.Load(path);

        AssertEqual("Dark", loaded.Theme, "Theme persisted");
        AssertEqual(GlassKind.Clear, loaded.Glass, "Glass persisted");
        AssertEqual(0.4, loaded.GlassOpacity, "Opacity persisted");
        AssertEqual(2, loaded.Windows.Count, "Windows persisted");
        AssertEqual(1, loaded.ActiveGroups.Count, "Active group persisted");
        AssertEqual(b1, loaded.Windows[0].DetachedBounds, "DetachedBounds persisted");
        AssertEqual(group.Shape.ToString(), loaded.ActiveGroups[0].Shape.ToString(), "Shape persisted");
        AssertEqual(preset.Key, loaded.Presets!.Single().Key, "Preset and key persisted");
        AssertEqual(group.Id, loaded.Calls.Single().Windows.Single().Id, "The way home persisted");

        // Corrupt JSON must fall back cleanly instead of throwing.
        File.WriteAllText(path, "{ not valid json !!!");
        var recovered = WorkspaceStorage.Load(path);
        AssertEqual(0, recovered.Windows.Count, "Corrupt JSON recovers cleanly");
    }
    finally
    {
        Directory.Delete(tempDir, recursive: true);
    }
}

static void TestSnapshot()
{
    var c = new WorkspaceCoordinator();
    var home = new WindowBounds(0, 0, 700, 500);
    var first = c.CreateWindow(@"C:\One", home);
    var second = c.CreateWindow(@"C:\Two", new WindowBounds(50, 50, 700, 500));
    c.CreateWindow(@"C:\Untouched", new WindowBounds(90, 90, 700, 500));

    var before = new WorkspaceSnapshot(c);
    AssertEqual(0, before.ChangedWindows().Count, "Nothing was done yet");
    c.Attach([first.Id, second.Id], PaneLayout.Rows(2));
    var place = new WindowBounds(10, 700, 600, 400);
    c.CreateWindow(@"C:\Three", place);
    var changed = before.ChangedWindows();
    AssertEqual(2, changed.Count, "One group and one window changed");
    AssertEqual(2, changed[0].Item.Directories.Count, "The group holds both folders");
    AssertEqual(SplitKind.Rows, changed[0].Item.Shape.Split, "Shape recorded");
    AssertEqual(place, changed[1].Item.Bounds, "Place recorded");

    // The first press already sends home what was just recorded.
    var preset = c.SavePreset("Work", changed.Select(w => w.Item).ToList());
    c.NoteRecorded(preset.Id, before, changed.Select(w => w.Id));
    c.TakeBack(preset.Id);
    AssertTrue(c.ActiveGroups.Count == 0 && c.Windows.Count == 3, "Bound folders are apart and the new one is closed");
    AssertEqual(home, first.DetachedBounds, "In the old place");

    c.HiddenTools.Add("RecordButton");
    AssertTrue(c.RenamePreset(preset.Id, " Render ") && !c.RenamePreset(preset.Id, "  "), "Renames, but not to nothing");
    AssertEqual("Render (2)", c.UnusedName("Render"), "A name that is still free");
    c.SavePreset("Empty", [new PresetItem { Directories = null! }, null!]);

    var path = Path.Combine(Path.GetTempPath(), $"fw_presets_{Guid.NewGuid():N}.json");
    try
    {
        WorkspaceStorage.Save(c.ToPersistedState(), path);
        var loaded = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(path));
        AssertEqual(1, loaded.Presets.Count, "The preset without folders is dropped");
        AssertEqual("Render", loaded.Presets[0].Name, "Name persisted");
        AssertEqual(place, loaded.Presets[0].Items[1].Bounds, "Place persisted");
        AssertTrue(loaded.HiddenTools.Contains("RecordButton"), "Hidden buttons persisted");
    }
    finally
    {
        File.Delete(path);
    }
}

static async Task TestFileOperationsAsync()
{
    var root = Path.Combine(Path.GetTempPath(), $"fw_fileops_{Guid.NewGuid():N}");
    var srcDir = Path.Combine(root, "src");
    var dstDir = Path.Combine(root, "dst");
    Directory.CreateDirectory(srcDir);
    Directory.CreateDirectory(dstDir);

    try
    {
        var f1 = Path.Combine(srcDir, "alpha.txt");
        var f2 = Path.Combine(srcDir, "beta.log");
        await File.WriteAllTextAsync(f1, "hello");
        await File.WriteAllTextAsync(f2, "world!");

        AssertTrue(FileOperationService.CreateNewFolder(srcDir, "Sub", out var subDir, out _), "CreateNewFolder");
        AssertTrue(FileOperationService.CreateNewFolder(srcDir, "Sub", out var subDir2, out _), "CreateNewFolder auto-suffix");
        AssertTrue(subDir2!.EndsWith("Sub (2)", StringComparison.Ordinal), "Auto suffix (2)");

        var load = await FileOperationService.EnumerateDirectoryAsync(srcDir, CancellationToken.None);
        AssertTrue(load.ErrorMessage is null, "Enumerate without error");
        AssertEqual(4, load.Entries.Count, "4 entries enumerated");

        var sorted = FileOperationService.FilterAndSort(load.Entries, null, SortField.Name, ascending: true);
        AssertTrue(sorted[0].IsDirectory && sorted[1].IsDirectory, "Directories sorted before files");

        var filtered = FileOperationService.FilterAndSort(load.Entries, "beta", SortField.Name, ascending: true);
        AssertEqual(1, filtered.Count, "Filter count");
        AssertEqual("beta.log", filtered[0].Name, "Filter matched beta.log");
        var hidden = new FileEntry("/x/.cache", ".cache", IsDirectory: true, 0, DateTime.MinValue, "File folder", string.Empty, IsHidden: true);
        AssertEqual(0, FileOperationService.FilterAndSort(new[] { hidden }, null, SortField.Name, true, showHidden: false).Count, "Hidden entries can be left out");

        AssertTrue(FileOperationService.RenameItem(f2, "gamma.log", out var renamedPath, out _), "RenameItem");
        AssertTrue(File.Exists(renamedPath!), "Renamed file exists");

        // Copy into same folder -> auto "- Copy"
        var selfCopy = await FileOperationService.CopyItemsAsync(new[] { f1 }, srcDir, CancellationToken.None);
        AssertEqual(1, selfCopy.SucceededCount, "Same-folder copy succeeded");
        AssertTrue(Path.GetFileName(selfCopy.CreatedPaths[0]).Contains("- Copy", StringComparison.Ordinal), "Copy suffix generated");

        // Cycle guard: cannot move parent into its child
        var cycle = await FileOperationService.MoveItemsAsync(new[] { srcDir }, subDir!, CancellationToken.None);
        AssertEqual(0, cycle.SucceededCount, "Cycle move blocked");
        AssertTrue(cycle.Errors.Count > 0, "Cycle move error reported");

        // Valid move to dstDir
        var moveRes = await FileOperationService.MoveItemsAsync(new[] { renamedPath! }, dstDir, CancellationToken.None);
        AssertEqual(1, moveRes.SucceededCount, "Move to dstDir succeeded");
        AssertTrue(!File.Exists(renamedPath!) && File.Exists(Path.Combine(dstDir, "gamma.log")), "Moved cleanly");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static async Task TestFolderWatcherDebounceAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), $"fw_watch_{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    try
    {
        var count = 0;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FolderWatcher(debounceMs: 120);
        watcher.DirectoryChanged += (_, _) =>
        {
            Interlocked.Increment(ref count);
            tcs.TrySetResult();
        };
        watcher.Watch(dir);

        for (var i = 0; i < 5; i++)
            await File.WriteAllTextAsync(Path.Combine(dir, $"f{i}.txt"), "x");

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(3000));
        AssertTrue(completed == tcs.Task, "Watcher fired within timeout");
        await Task.Delay(250);
        AssertEqual(1, Volatile.Read(ref count), "5 rapid writes debounced into 1 notification");
    }
    finally
    {
        Directory.Delete(dir, recursive: true);
    }
}

static void TestClearActiveSessionPreservesConfig()
{
    var c = new WorkspaceCoordinator { Theme = "Dark", Glass = GlassKind.Clear, GlassOpacity = 0.4 };
    var w1 = c.CreateWindow(@"C:\One");
    var w2 = c.CreateWindow(@"C:\Two");
    c.Attach([w1.Id, w2.Id]);
    c.SavePreset("Work", [Group(PaneLayout.Auto(2), @"C:\One", @"C:\Two")]);

    c.ClearActiveSession();

    AssertEqual(0, c.Windows.Count, "Active windows cleared");
    AssertEqual(0, c.ActiveGroups.Count, "Active groups cleared");
    AssertEqual("Dark", c.Theme, "Theme preserved");
    AssertEqual(1, c.Presets.Count, "Presets preserved");
}

static void TestInterceptWinEPersistence()
{
    var tempDir = Path.Combine(Path.GetTempPath(), $"fw_wine_{Guid.NewGuid():N}");
    Directory.CreateDirectory(tempDir);
    try
    {
        var path = Path.Combine(tempDir, "state.json");
        var fresh = new WorkspaceCoordinator();
        AssertTrue(!fresh.InterceptWinE, "InterceptWinE must default to false");

        fresh.InterceptWinE = true;
        fresh.CreateWindow(@"C:\One");
        fresh.ClearActiveSession();
        AssertTrue(fresh.InterceptWinE, "ClearActiveSession must preserve InterceptWinE");

        WorkspaceStorage.Save(fresh.ToPersistedState(), path);
        var loaded = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(path));
        AssertTrue(loaded.InterceptWinE, "InterceptWinE persisted across round-trip");
    }
    finally
    {
        Directory.Delete(tempDir, recursive: true);
    }
}

static void TestStartupArgsParsing()
{
    var docs = OperatingSystem.IsWindows() ? @"C:\Work\Docs" : "/work/docs";
    var empty = StartupArgs.Parse(Array.Empty<string>());
    AssertTrue(!empty.StartInTray && empty.TargetDirectory is null, "Empty args");

    var trayOnly = StartupArgs.Parse(new[] { "--tray" });
    AssertTrue(trayOnly.StartInTray && trayOnly.TargetDirectory is null, "--tray only");

    var pathOnly = StartupArgs.Parse(new[] { $"\"{docs}\"" });
    AssertTrue(!pathOnly.StartInTray && pathOnly.TargetDirectory == docs, "Quoted path");

    var combined = StartupArgs.Parse(new[] { "-TRAY", docs });
    AssertTrue(combined.StartInTray && combined.TargetDirectory == docs, "Combined flag + path");
}

static void TestStartupShortcutService()
{
    if (!OperatingSystem.IsWindows())
        return;

    var tempDir = Path.Combine(Path.GetTempPath(), $"fw_startup_{Guid.NewGuid():N}");
    Directory.CreateDirectory(tempDir);
    try
    {
        var fakeExe = Path.Combine(tempDir, "FoldCall.exe");
        File.WriteAllText(fakeExe, "stub");

        AssertTrue(!StartupShortcutService.IsEnabled(tempDir), "Disabled initially");
        AssertTrue(StartupShortcutService.TrySetEnabled(true, out var err, fakeExe, tempDir), $"Create shortcut failed: {err}");
        AssertTrue(StartupShortcutService.IsEnabled(tempDir), "Shortcut exists after enable");
        AssertTrue(File.Exists(StartupShortcutService.GetShortcutPath(tempDir)), "Shortcut file present");

        AssertTrue(StartupShortcutService.TrySetEnabled(false, out err, fakeExe, tempDir), $"Remove shortcut failed: {err}");
        AssertTrue(!StartupShortcutService.IsEnabled(tempDir), "Shortcut removed after disable");

        StartupShortcutService.TakeOverOldShortcut(fakeExe, tempDir);
        AssertTrue(!StartupShortcutService.IsEnabled(tempDir), "Nothing to take over");
        var old = Path.Combine(tempDir, "FolderWorkspace.lnk");
        File.WriteAllText(old, "old");
        StartupShortcutService.TakeOverOldShortcut(fakeExe, tempDir);
        AssertTrue(StartupShortcutService.IsEnabled(tempDir) && !File.Exists(old), "The shortcut has the new name now");
    }
    finally
    {
        Directory.Delete(tempDir, recursive: true);
    }
}

static async Task TestSingleInstanceGuardIpcAsync()
{
    var id = Guid.NewGuid().ToString("N")[..8];
    var mutexName = $@"Local\FW_TestMutex_{id}";
    var pipeName = $"FW_TestPipe_{id}";

    using var primary = new SingleInstanceGuard(mutexName, pipeName);
    using var secondary = new SingleInstanceGuard(mutexName, pipeName);

    AssertTrue(primary.TryAcquirePrimary(), "Primary acquires mutex");
    AssertTrue(!secondary.TryAcquirePrimary(), "Secondary sees existing primary");

    var tcs = new TaskCompletionSource<StartupCommand>(TaskCreationOptions.RunContinuationsAsynchronously);
    primary.StartListening(cmd => tcs.TrySetResult(cmd));

    var sent = SingleInstanceGuard.SendActivationToPrimary(new StartupCommand(false, @"C:\TargetDir"), pipeName);
    AssertTrue(sent, "Secondary sent IPC activation");

    var completed = await Task.WhenAny(tcs.Task, Task.Delay(3000));
    AssertTrue(completed == tcs.Task, "Primary received IPC within timeout");
    var received = await tcs.Task;
    AssertTrue(!received.StartInTray && received.TargetDirectory == @"C:\TargetDir", "IPC payload matches");
}

static void TestBoundsClamper()
{
    // Disconnected monitor off to the right (X=3000) -> clamped inside primary 1920x1040 work area.
    var offscreen = new WindowBounds(3000, 1400, 900, 620, IsMaximized: true);
    var clamped = BoundsClamper.ClampToWorkArea(offscreen, 0, 0, 1920, 1040);
    AssertEqual(new WindowBounds(1020, 420, 900, 620, IsMaximized: true), clamped, "Off-screen clamped");

    // Oversized window -> shrunk to fit work area.
    var huge = new WindowBounds(-100, -50, 4000, 3000);
    var shrunk = BoundsClamper.ClampToWorkArea(huge, 0, 0, 1920, 1040);
    AssertEqual(new WindowBounds(0, 0, 1920, 1040), shrunk, "Oversized shrunk");

    // Already inside -> unchanged.
    var valid = new WindowBounds(120, 90, 900, 620);
    AssertEqual(valid, BoundsClamper.ClampToWorkArea(valid, 0, 0, 1920, 1040), "Valid bounds preserved");
}

static async Task TestJunctionSkipDuringCopyAsync()
{
    var root = Path.Combine(Path.GetTempPath(), $"fw_junc_{Guid.NewGuid():N}");
    var src = Path.Combine(root, "src");
    var dst = Path.Combine(root, "dst");
    var loopJunction = Path.Combine(src, "loop_link");
    Directory.CreateDirectory(src);
    Directory.CreateDirectory(dst);

    try
    {
        await File.WriteAllTextAsync(Path.Combine(src, "keep.txt"), "ok");

        CreateDirectoryLink(loopJunction, src);
        AssertTrue(Directory.Exists(loopJunction), "Test junction created");

        var res = await FileOperationService.CopyItemsAsync(new[] { src }, dst, CancellationToken.None);
        AssertEqual(1, res.SucceededCount, "Parent copy completed");
        AssertTrue(File.Exists(Path.Combine(dst, "src", "keep.txt")), "Regular file copied");
        AssertTrue(!Directory.Exists(Path.Combine(dst, "src", "loop_link")), "Cyclic junction was not copied");
        AssertTrue(res.Errors.Any(e => e.Contains("Skipped symlink/junction", StringComparison.Ordinal)), "Warning emitted for skipped junction");
    }
    finally
    {
        if (Directory.Exists(loopJunction))
            Directory.Delete(loopJunction);
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void TestOldSettings() => WithTempDirectory(root =>
{
    var path = Path.Combine(root, "state.json");
    File.WriteAllText(path, """
        {
          "Theme": "Dark",
          "SavedPresets": [
            { "Id": "11111111-0000-0000-0000-000000000000", "Name": "OneDir", "Layout": "AutoGrid", "Directories": ["C:\\OnlyOne"] },
            { "Id": "22222222-0000-0000-0000-000000000000", "Name": "DupDir", "Layout": "AutoGrid", "Directories": ["/Same", "/Same/"] },
            { "Id": "33333333-0000-0000-0000-000000000000", "Name": "Pair", "Layout": "Vertical", "Directories": ["/A", "/B"], "ColumnRatios": [1.0], "RowRatios": [3.0, 1.0] }
          ],
          "Macros": [
            { "Id": "44444444-0000-0000-0000-000000000000", "Name": "Cut", "Items": [
              { "Directories": ["/A", "/B", "/C"], "Layout": "AutoGrid", "ColumnRatios": [1.0, 3.0], "RowRatios": [1.0, 1.0], "Bounds": { "X": 1, "Y": 2, "Width": 800, "Height": 600, "IsMaximized": false } },
              { "Directories": ["/D"] } ] }
          ],
          "Hotkeys": [
            { "Name": "Both", "Modifiers": 3, "VirtualKey": 65, "Kind": "SummonGroup", "TargetDirectories": ["/B", "/A"], "GroupLayout": "Horizontal" },
            { "Name": "Docs", "Modifiers": 3, "VirtualKey": 66, "Kind": "SummonDirectory", "TargetDirectory": "/Docs", "TargetDirectories": [], "GroupLayout": "AutoGrid" }
          ]
        }
        """);
    var presets = WorkspaceStorage.Load(path).Presets!;
    AssertEqual("Pair, Cut, Docs", string.Join(", ", presets.Select(p => p.Name)), "What became of the old settings");
    AssertEqual("0.75", FormattableString.Invariant($"{presets[0].Items[0].Shape.Places()[0].Height:0.##}"), "The sizes of the old layout");
    AssertEqual(new Shortcut(3, 65), presets[0].Key, "The hotkey of the same folders moved to the preset");
    AssertTrue(presets[1].Items[0].Shape.Places() is [var a, var b, var last] && a.Width < b.Width && last.Width == 1, "A grid without the old hole");
    AssertEqual(800, presets[1].Items[0].Bounds.Width, "Place kept");
    AssertTrue(!presets[2].OnTitleBar && presets[2].Items[0].Directories.Count == 1, "A hotkey does not appear on the title bar by itself");

    // Once saved in the new form, the old one is not read again.
    var c = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(path));
    foreach (var preset in c.Presets.ToList())
        c.DeletePreset(preset.Id);
    WorkspaceStorage.Save(c.ToPersistedState(), path);
    AssertEqual(0, WorkspaceStorage.Load(path).Presets!.Count, "Deleted presets do not come back");
    AssertEqual(!OperatingSystem.IsLinux(), WorkspaceCoordinator.PathsEqual("/Photos", "/photos"), "Only Linux tells names apart by case");
});

static async Task TestFolderWatcherConcurrentStressAsync()
{
    var d1 = Path.Combine(Path.GetTempPath(), $"fw_stress1_{Guid.NewGuid():N}");
    var d2 = Path.Combine(Path.GetTempPath(), $"fw_stress2_{Guid.NewGuid():N}");
    Directory.CreateDirectory(d1);
    Directory.CreateDirectory(d2);
    try
    {
        using var watcher = new FolderWatcher(debounceMs: 50);
        watcher.DirectoryChanged += (_, _) => { };

        var writerTask = Task.Run(async () =>
        {
            for (var i = 0; i < 20; i++)
            {
                await File.WriteAllTextAsync(Path.Combine(d1, $"a{i}.txt"), "x");
                await Task.Delay(5);
            }
        });

        for (var i = 0; i < 20; i++)
        {
            watcher.Watch(i % 2 == 0 ? d1 : d2);
            if (i % 5 == 0)
                watcher.Stop();
            await Task.Delay(4);
        }

        await writerTask;
        await Task.Delay(100);
    }
    finally
    {
        Directory.Delete(d1, recursive: true);
        Directory.Delete(d2, recursive: true);
    }
}

static void TestSessionPipe()
{
    if (OperatingSystem.IsWindows())
    {
        var expectedSuffix = $"_S{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        AssertTrue(SingleInstanceGuard.DefaultPipeName.EndsWith(expectedSuffix, StringComparison.Ordinal), "Pipe name scoped by SessionId");
    }
}

static void CreateDirectoryLink(string link, string target)
{
    if (!OperatingSystem.IsWindows())
    {
        Directory.CreateSymbolicLink(link, target);
        return;
    }

    // A junction, because symbolic links need extra rights on Windows.
    using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
    {
        CreateNoWindow = true,
        UseShellExecute = false
    });
    mklink!.WaitForExit(3000);
}

static void WithTempDirectory(Action<string> body)
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        body(root);
    }
    finally
    {
        // Links are not entered: on Windows a link back up would make it go round until the path is too long.
        var everyFile = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var file in Directory.EnumerateFiles(root, "*", everyFile))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(root, recursive: true);
    }
}

static void TestUnreadStateIsNeverSavedOver() => WithTempDirectory(root =>
{
    var path = Path.Combine(root, "state.json");
    var (one, two) = (Path.Combine(root, "Keep one"), Path.Combine(root, "Keep two"));
    var c = new WorkspaceCoordinator();
    var preset = c.SavePreset("Keep me", [Group(PaneLayout.Auto(2), one, two)]);
    var key = new Shortcut(Shortcut.Control | Shortcut.Alt, 0x4B);
    preset.Key = key;
    WorkspaceStorage.Save(c.ToPersistedState(), path);
    var original = File.ReadAllText(path);

    // Held by another program for longer than every attempt to read it.
    WorkspacePersistedState loaded;
    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        loaded = WorkspaceStorage.Load(path);
    AssertEqual(0, loaded.Presets!.Count, "Nothing could be loaded");

    // Let go now. The app saves after each change and at exit, as it always does.
    var saver = new StateSaver(() => loaded, path);
    AssertTrue(!saver.Save(), "The empty state is not saved over the file");
    AssertTrue(saver.Problem?.Contains("could not be read when FoldCall started", StringComparison.Ordinal) == true, "and the user is told why: " + saver.Problem);
    AssertTrue(!saver.Save(), "Nor at the next save");
    AssertTrue(!saver.Save(), "Nor at the save on exit");
    AssertEqual(original, File.ReadAllText(path), "The file is as it was");
    AssertEqual(1, Directory.GetFiles(root).Length, "It was not set aside, and no temporary file is left");

    // The next start reads it.
    var again = WorkspaceStorage.Load(path);
    AssertEqual(1, again.Presets!.Count, "The preset is back");
    AssertEqual("Keep me", again.Presets[0].Name, "with its name");
    AssertEqual(key, again.Presets[0].Key, "with its key");
    AssertTrue(again.Presets[0].Items.Single().Directories.SequenceEqual([one, two]), "with its folders");
    AssertTrue(new StateSaver(() => again, path).Save(), "Once read, it is saved as usual");
    AssertEqual(1, WorkspaceStorage.Load(path).Presets!.Count, "and still holds the preset");
});

static Task TestRenameKeepingTheNameAddsNoStepAsync() => WithBatch(async (root, _, files) =>
{
    var (a, b) = (Path.Combine(root, "a.txt"), Path.Combine(root, "b.txt"));
    File.WriteAllText(a, "a");
    File.WriteAllText(b, "b");
    string[] Names() => Directory.GetFiles(root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    var report = await files.RenameAsync(a, "a2.txt");
    AssertTrue(report.Error is null, "A real rename: " + report.Error);
    // F2 on b, then Enter without a change.
    report = await files.RenameAsync(b, "b.txt");
    AssertTrue(report.Error is null, "Keeping the name is no error: " + report.Error);
    AssertEqual(b, report.Select, "The item stays selected");
    AssertEqual(1, files.History.Count, "Keeping the name adds no step");
    report = await files.UndoAsync(0);
    AssertTrue(report.Error is null, "Undone: " + report.Error);
    AssertTrue(Names().SequenceEqual(["a.txt", "b.txt"]), "One Ctrl+Z takes the real rename back: " + string.Join(", ", Names()));
    AssertEqual(0, files.History.Count, "Nothing more to undo");

    // Capitals alone are a change, and Ctrl+Z takes them back.
    var abc = Path.Combine(root, "abc.txt");
    File.WriteAllText(abc, "abc");
    report = await files.RenameAsync(abc, "ABC.txt");
    AssertTrue(report.Error is null, "Capitals: " + report.Error);
    AssertTrue(Names().Contains("ABC.txt") && !Names().Contains("abc.txt"), "The capitals changed");
    AssertEqual(1, files.History.Count, "A change of capitals is a step");
    await files.UndoAsync(0);
    AssertTrue(Names().Contains("abc.txt") && !Names().Contains("ABC.txt"), "and is taken back: " + string.Join(", ", Names()));
});

static Task TestRenameRefusesNamesWindowsWouldChangeAsync() => WithBatch(async (root, _, files) =>
{
    var file = Path.Combine(root, "report.txt");
    File.WriteAllText(file, "report");
    var folder = Directory.CreateDirectory(Path.Combine(root, "Ho so")).FullName;
    string[] Names() => Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
    var before = Names();

    foreach (var (path, name) in new[] { (file, "report."), (file, "report.txt "), (file, "CON.txt"), (file, "  nul"), (file, "lpt1.log"), (folder, "Ho so moi."), (folder, "Ho so moi "), (folder, "AUX") })
    {
        var report = await files.RenameAsync(path, name);
        AssertTrue(report.Error is not null, $"'{name}' is refused");
        AssertTrue(Names().SequenceEqual(before), $"and nothing changes for '{name}': " + string.Join(", ", Names()));
        AssertEqual(0, files.History.Count, $"and no step is added for '{name}'");
    }

    var refused = await files.RenameAsync(file, "report.");
    AssertTrue(refused.Error!.Contains("dot or a space", StringComparison.Ordinal), "It says why: " + refused.Error);

    // Good names still work, for a file and with F2 on a folder; spaces at the start are still dropped.
    var report2 = await files.RenameAsync(file, "  report 2024.txt");
    AssertTrue(report2.Error is null && File.Exists(Path.Combine(root, "report 2024.txt")), "A good name: " + report2.Error);
    report2 = await files.RenameAsync(folder, "Ho so moi");
    AssertTrue(report2.Error is null && Directory.Exists(Path.Combine(root, "Ho so moi")), "A folder: " + report2.Error);
    report2 = await files.RenameAsync(Path.Combine(root, "report 2024.txt"), "Report 2024.txt");
    AssertTrue(report2.Error is null && Names().Contains("Report 2024.txt"), "Capitals alone: " + report2.Error);
    AssertEqual(3, files.History.Count, "Each of them is a step");
});

static void TestTypeAndDriveNamesAreTranslated()
{
    var repo = AppContext.BaseDirectory;
    while (!File.Exists(Path.Combine(repo, "AGENTS.md")))
        repo = Path.GetDirectoryName(repo) ?? throw new InvalidOperationException("The repository was not found.");
    var vi = Texts.Read(File.ReadAllText(Path.Combine(repo, "languages", "vi.json")))!;
    WithTempDirectory(root =>
    {
        var pdf = Path.Combine(root, "Bao cao.pdf");
        File.WriteAllText(pdf, "pdf");
        Texts.Use("vi", vi);
        try
        {
            var entry = FileOperationService.ToEntry(new FileInfo(pdf));
            AssertEqual("Tệp PDF", entry.TypeLabel, "The type of a file");
            AssertEqual(".pdf", entry.Extension, "The extension stays as it is");
            AssertEqual("Bao cao.pdf", entry.Name, "and so does the name");
            var kinds = new[] { "Ổ USB", "Ổ mạng", "Ổ CD", "Đĩa cục bộ" };
            foreach (var drive in FileOperationService.Drives())
                AssertTrue(kinds.Contains(drive.TypeLabel), $"The kind of drive {drive.FullPath}: {drive.TypeLabel}");
        }
        finally
        {
            Texts.Use(Texts.English, null);
        }

        AssertEqual("PDF File", FileOperationService.ToEntry(new FileInfo(pdf)).TypeLabel, "English again");
    });
}

static void TestHistoryStepsAtOnce()
{
    var (a, b, c, d) = (Rooted("A"), Rooted("A", "B"), Rooted("A", "B", "C"), Rooted("A", "B", "C", "D"));
    var history = new PaneHistory(a);
    AssertTrue(!history.CanGoBack && !history.CanGoForward, "A new pane has nowhere to go back or forward");
    history.Reached(b, stepped: false);
    history.Reached(c, stepped: false);
    history.Reached(c, stepped: false);
    AssertTrue(history.Behind.SequenceEqual([b, a]), "Back lists the nearest first, and the same folder again adds nothing: " + string.Join(", ", history.Behind));

    // Back twice, the second press while the first folder is still being read: only the last one arrives.
    AssertEqual(b, history.Step(-1), "The first press goes to B");
    AssertEqual(a, history.Step(-1), "The second goes one further, to A");
    AssertEqual(null, history.Step(-1), "There is nothing before A");
    history.Reached(a, stepped: true);
    AssertTrue(!history.CanGoBack, "At A there is no Back");
    AssertTrue(history.Ahead.SequenceEqual([b, c]), "Forward has B, then C: " + string.Join(", ", history.Ahead));

    // Straight to C from the list of Forward, and on to D: a new folder ends what Forward had.
    AssertEqual(c, history.Step(2), "The second folder of Forward is C");
    history.Reached(c, stepped: true);
    AssertTrue(history.Behind.SequenceEqual([b, a]) && !history.CanGoForward, "From C, Back has B and A, and Forward is empty");
    history.Reached(d, stepped: false);
    AssertEqual(a, history.Step(-3), "The third folder of Back is A");
    history.Reached(a, stepped: true);
    AssertTrue(history.Ahead.SequenceEqual([b, c, d]), "The folders between are in Forward, as Explorer has them: " + string.Join(", ", history.Ahead));

    // Forward pressed twice, then another folder opened before C was read: C was never reached, so E comes after A.
    history.Step(1);
    history.Step(1);
    history.Reached(Rooted("E"), stepped: false);
    AssertTrue(history.Behind.SequenceEqual([a]) && !history.CanGoForward, "E comes after A, where the pane was: " + string.Join(", ", history.Behind));
}

static void TestHistoryDropsGoneFolders()
{
    var (a, b, c) = (Rooted("A"), Rooted("B"), Rooted("C"));
    var history = new PaneHistory(a);
    history.Reached(b, stepped: false);
    history.Reached(c, stepped: false);

    AssertEqual(b, history.Step(-1), "Back goes to B");
    history.NotThere(stepped: true);
    AssertTrue(history.Behind.SequenceEqual([a]), "B is left out, and the pane is still at C: " + string.Join(", ", history.Behind));
    AssertTrue(!history.CanGoForward, "and C is not in Forward, as the pane never left it");

    // Two presses, and the folder of the second is gone: the pane stays at C, with B kept.
    history = new PaneHistory(a);
    history.Reached(b, stepped: false);
    history.Reached(c, stepped: false);
    history.Step(-1);
    history.Step(-1);
    history.NotThere(stepped: true);
    AssertTrue(history.Behind.SequenceEqual([b]) && !history.CanGoForward, "Only A is left out: " + string.Join(", ", history.Behind));

    // A new folder that is not there leaves the place where it was, even after a press of Back that it overtook.
    history.Step(-1);
    history.NotThere(stepped: false);
    AssertTrue(history.Behind.SequenceEqual([b]) && !history.CanGoForward, "The pane is still at C with B behind it: " + string.Join(", ", history.Behind));
}

static void TestCopiedNames()
{
    FileEntry Entry(string name, string? within, bool folder = false) =>
        new(Rooted("Work", within ?? "", name), name, folder, 0, DateTime.MinValue, "", "", Within: within);

    var plain = new[] { Entry("Phụ lục 02.pdf", null), Entry("Biên bản bàn giao.docx", null), Entry("Hồ sơ", null, folder: true) };
    AssertTrue(!FileOperationService.NamesNeedFolders(plain), "Items of the open folder need only their names");
    AssertEqual(string.Join(Environment.NewLine, "Phụ lục 02.pdf", "Biên bản bàn giao.docx", "Hồ sơ"), FileOperationService.NamesText(plain), "One name a line, folders too, in the order given");

    var found = new[] { Entry("Hóa đơn.pdf", "Khách B"), Entry("Hóa đơn.pdf", "Khách A"), Entry("Ghi chú.txt", "") };
    AssertTrue(FileOperationService.NamesNeedFolders(found), "Found items below need their way");
    AssertEqual(string.Join(Environment.NewLine, Path.Combine("Khách B", "Hóa đơn.pdf"), Path.Combine("Khách A", "Hóa đơn.pdf"), "Ghi chú.txt"),
        FileOperationService.NamesText(found), "Two files of one name are told apart, and one found in the open folder is only its name");
    AssertTrue(!FileOperationService.NamesNeedFolders([found[2]]), "One found right in the open folder needs only its name");
    AssertTrue(!FileOperationService.NamesText(found).Contains(Rooted("Work"), StringComparison.Ordinal), "Nothing of the path above the open folder is copied");
}

static string Rooted(params string[] parts) => Path.Combine([Path.GetPathRoot(Path.GetTempPath())!, .. parts]);

static WorkspacePersistedState StateWithOnePreset()
{
    var c = new WorkspaceCoordinator();
    c.SavePreset("Work", [Group(PaneLayout.Auto(2), @"C:\One", @"C:\Two")]);
    return c.ToPersistedState();
}

static void TestUnreadableStateIsBackedUp() => WithTempDirectory(root =>
{
    var path = Path.Combine(root, "state.json");
    WorkspaceStorage.Save(StateWithOnePreset(), path);
    var original = File.ReadAllText(path).Replace("\"Columns\"", "\"SomeFutureLayout\"");
    File.WriteAllText(path, original);

    var loaded = WorkspaceStorage.Load(path);
    AssertEqual(0, loaded.Presets!.Count, "Unreadable state falls back to empty");
    WorkspaceStorage.Save(loaded, path);

    var backups = Directory.GetFiles(root, "state.json.*.bak");
    AssertEqual(1, backups.Length, "One backup created");
    AssertEqual(original, File.ReadAllText(backups[0]), "Backup holds the original content");
    AssertEqual(0, WorkspaceStorage.Load(path).Presets!.Count, "New state saved normally");
    AssertEqual(1, Directory.GetFiles(root, "state.json.*.bak").Length, "Readable state creates no further backup");
});

static async Task TestBrieflyLockedStateIsLoadedAsync()
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var path = Path.Combine(root, "state.json");
        WorkspaceStorage.Save(StateWithOnePreset(), path);

        var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var release = Task.Run(async () =>
        {
            await Task.Delay(150);
            locked.Dispose();
        });
        var loaded = WorkspaceStorage.Load(path);
        await release;

        AssertEqual(1, loaded.Presets!.Count, "Preset survives a brief lock");
        AssertEqual(1, Directory.GetFiles(root).Length, "No backup needed");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task TestFolderCopyContinuesPastLockedFileAsync()
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var src = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        var dst = Directory.CreateDirectory(Path.Combine(root, "dst")).FullName;
        Directory.CreateDirectory(Path.Combine(src, "sub"));
        foreach (var name in new[] { "a.txt", "locked.txt", "z.txt", Path.Combine("sub", "inner.txt") })
            await File.WriteAllTextAsync(Path.Combine(src, name), name);

        FileOperationResult result;
        using (new FileStream(Path.Combine(src, "locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            result = await FileOperationService.CopyItemsAsync(new[] { src }, dst, CancellationToken.None);

        AssertEqual(3, Directory.GetFiles(dst, "*", SearchOption.AllDirectories).Length, "Every unlocked file copied");
        AssertEqual(1, result.Errors.Count, "Exactly one error");
        AssertTrue(result.Errors[0].StartsWith("locked.txt", StringComparison.Ordinal), "Error names the locked file");
        AssertEqual(0, result.SucceededCount, "Incomplete folder is not counted as copied");
        AssertEqual(1, result.CreatedPaths.Count, "Partially created folder is reported");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static void TestMoveDirectoryByCopy() => WithTempDirectory(root =>
{
    string MakeSource(string name)
    {
        var dir = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(dir, "objects"));
        File.WriteAllText(Path.Combine(dir, "readme.txt"), "x");
        File.WriteAllText(Path.Combine(dir, "objects", "blob"), "x");
        File.SetAttributes(Path.Combine(dir, "objects", "blob"), FileAttributes.ReadOnly);
        return dir;
    }

    var errors = new List<string>();
    var repo = MakeSource("repo");
    var repoDest = Path.Combine(root, "repo_moved");
    AssertTrue(FileOperationService.MoveDirectoryByCopy(repo, repoDest, errors, CancellationToken.None), "Move succeeds");
    AssertEqual(0, errors.Count, "No errors");
    AssertTrue(!Directory.Exists(repo), "Source with read-only file fully removed");
    AssertTrue(File.Exists(Path.Combine(repoDest, "objects", "blob")), "Read-only file copied");
    AssertTrue((File.GetAttributes(Path.Combine(repoDest, "objects", "blob")) & FileAttributes.ReadOnly) != 0, "Read-only attribute kept");

    var busy = MakeSource("busy");
    using (new FileStream(Path.Combine(busy, "readme.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        AssertTrue(!FileOperationService.MoveDirectoryByCopy(busy, Path.Combine(root, "busy_moved"), errors, CancellationToken.None), "Incomplete move reports failure");
    }
    AssertEqual(2, Directory.GetFiles(busy, "*", SearchOption.AllDirectories).Length, "Incomplete move keeps the whole source");
    AssertTrue(errors.Any(e => e.Contains("was not deleted", StringComparison.Ordinal)), "User is told the source was kept");
});

static void TestCallReusesOpenGroup()
{
    var c = new WorkspaceCoordinator();
    var (a, b) = (c.CreateWindow(@"C:\Work\A"), c.CreateWindow(@"C:\Work\B"));
    var bounds = new WindowBounds(500, 300, 1000, 700);
    var group = c.Attach([a.Id, b.Id], PaneLayout.Rows(2), bounds);

    // An independent duplicate of a member folder must not pull the open group apart.
    c.CreateWindow(@"C:\Work\A");
    var before = Look(c);

    var shape = PaneLayout.Columns(2);
    shape.SetSizes([1, 3]);
    var called = c.Call(c.SavePreset("Pair", [Group(shape, @"C:\Work\B", @"C:\Work\A")]), Somewhere, Somewhere);
    AssertTrue(c.ActiveGroups is [var only] && only == group && called is [var id] && id == group.Id, "Same group reused");
    AssertEqual(3, c.Windows.Count, "No window created");
    AssertEqual(bounds, group.GroupBounds, "A preset without a place leaves the group where it is");
    AssertTrue(group.MemberIds.SequenceEqual([b.Id, a.Id]), "The folders are in the order of the preset");
    AssertEqual(shape.ToString(), group.Shape.ToString(), "In its shape");

    // They were together before, so they stay together, as they were.
    c.TakeBack(c.Presets.Single().Id);
    AssertEqual(before, Look(c), "Back in the old order, shape and place");
}

static void TestListReconciler()
{
    // One file at the front of a date-sorted list grows and moves to the end: only that row may be touched.
    var items = Enumerable.Range(0, 50).Select(i => $"item{i}").ToList();
    var bound = new System.Collections.ObjectModel.ObservableCollection<string>(items);
    var changes = 0;
    bound.CollectionChanged += (_, _) => changes++;
    var desired = items.Skip(1).Append(items[0]).ToList();
    ListReconciler.Reconcile(bound, desired);
    AssertTrue(bound.SequenceEqual(desired), "Moved item ends up last");
    AssertEqual(2, changes, "One removal and one insertion");

    changes = 0;
    ListReconciler.Reconcile(bound, desired);
    AssertEqual(0, changes, "Unchanged list is left alone");

    var random = new Random(1234);
    var pool = Enumerable.Range(0, 40).Select(i => $"p{i}").ToArray();
    for (var round = 0; round < 2000; round++)
    {
        random.Shuffle(pool);
        var current = pool.Take(random.Next(41)).ToList();
        random.Shuffle(pool);
        var target = pool.Take(random.Next(41)).ToList();
        ListReconciler.Reconcile(current, target);
        AssertTrue(current.SequenceEqual(target), $"Random round {round}");
    }
}

static void TestShortcutText()
{
    foreach (var text in new[] { "Ctrl+Shift+T", "Alt+Left", "F4", "Delete", "Backspace", "Num 1", "Ctrl+Num +", "Win+Alt+Shift+F12", "Ctrl+;" })
    {
        AssertEqual(true, Shortcut.TryParse(text, out var key), $"{text} is read");
        AssertEqual(text, key.ToString(), $"{text} is written back the same");
    }

    AssertEqual(true, Shortcut.TryParse("shift+ctrl+t", out var any), "In another order and case");
    AssertEqual("Ctrl+Shift+T", any.ToString(), "It is the same key");
    foreach (var bad in new[] { "", "Ctrl+", "Ctrl+Q+W", "Hyper+A", "F25" })
        AssertEqual(false, Shortcut.TryParse(bad, out _), $"'{bad}' is not a key");
}

static void TestKeyTable()
{
    Shortcut Key(string text) => Shortcut.TryParse(text, out var k) ? k : throw new InvalidOperationException(text);
    var table = new KeyTable();
    AssertEqual(KeyTable.Address, table.ActionAt(Key("Ctrl+L")), "Ctrl+L types an address");
    AssertEqual(KeyTable.Up, table.ActionAt(Key("Backspace")), "Backspace goes up");
    AssertEqual(0, table.ToSaved().Count, "Nothing changed, nothing to save");

    Preset[] presets = [new Preset { Name = "Work", Key = Key("Ctrl+Alt+W") }];
    AssertEqual(true, table.Add(KeyTable.Filter, Key("Ctrl+L"), presets)?.Contains("Type an address") == true, "A key of another action is refused");
    AssertEqual(true, table.Add(KeyTable.Filter, Key("Alt+2"), presets)?.Contains("pane 2") == true, "Alt with a number sends to a pane");
    AssertEqual(true, table.Add(KeyTable.Filter, Key("Ctrl+Alt+W"), presets)?.Contains("Work") == true, "A preset's key never arrives");
    AssertEqual(true, table.Add(KeyTable.Filter, Key("Q"), presets) is not null, "A letter alone is for typing");
    AssertEqual(true, table.Add(KeyTable.Filter, Key("Alt+F4"), presets) is not null, "Windows keeps Alt+F4");
    AssertEqual(null, table.Add(KeyTable.Filter, Key("F6"), presets), "A free function key is fine");
    AssertEqual(KeyTable.Filter, table.ActionAt(Key("F6")), "and now filters");

    table.Remove(KeyTable.Address, Key("Ctrl+L"));
    AssertEqual(null, table.ActionAt(Key("Ctrl+L")), "Ctrl+L is free again");
    AssertEqual(null, table.Add(KeyTable.Reopen, Key("Ctrl+L"), presets), "and may go elsewhere");

    var saved = table.ToSaved();
    AssertEqual(3, saved.Count, "Only the changed actions are saved");
    var again = new KeyTable(saved);
    AssertEqual(KeyTable.Reopen, again.ActionAt(Key("Ctrl+L")), "The saved table reads back");
    AssertEqual(KeyTable.Reopen, again.ActionAt(Key("Ctrl+Shift+T")), "with the keys it had");
    AssertEqual(KeyTable.Filter, again.ActionAt(Key("F6")), "and the added one");

    // Put back, address cannot have Ctrl+L while Reopen uses it.
    again.Reset(KeyTable.Address);
    AssertEqual(KeyTable.Reopen, again.ActionAt(Key("Ctrl+L")), "Reset does not take a key from another action");
    AssertEqual(KeyTable.Address, again.ActionAt(Key("Alt+D")), "but puts back the rest");

    // A file edited by hand with the same key twice keeps it in one place only.
    var doubled = new KeyTable(new Dictionary<string, List<string>> { [KeyTable.Copy] = ["Ctrl+Q"], [KeyTable.Paste] = ["Ctrl+Q", "nonsense"] });
    AssertEqual(KeyTable.Copy, doubled.ActionAt(Key("Ctrl+Q")), "The first one keeps it");
    AssertEqual(0, doubled.KeysOf(KeyTable.Paste).Count, "and nonsense is left out");
    var moved = new KeyTable(new Dictionary<string, List<string>> { [KeyTable.Address] = ["Ctrl+F"] });
    AssertEqual(KeyTable.Address, moved.ActionAt(Key("Ctrl+F")), "A key the user chose wins over a default");
    AssertEqual(false, moved.KeysOf(KeyTable.Filter).Contains(Key("Ctrl+F")), "which then does not do two things");
    AssertEqual(true, moved.KeysOf(KeyTable.Filter).Contains(Key("F3")), "and keeps its other key");
}

static void TestLookStyles() => WithTempDirectory(root =>
{
    LookStyle.WriteMissing(root);
    AssertEqual(3, Directory.GetFiles(root, "*.json").Length, "One file for each style");
    var ink = LookStyle.Load(root, LookStyle.Ink, out var error);
    AssertEqual(null, error, "The written file reads back");
    AssertEqual(0.0, ink.Corner, "Ink is square");
    AssertEqual(false, ink.SeeThrough, "Ink is not see-through");

    // Only what the user changed: the rest stays as it was.
    File.WriteAllText(LookStyle.FileFor(root, LookStyle.Paper), "{ // warmer\n \"fontSize\": 15, \"light\": { \"accent\": \"#123456\" }, }");
    var paper = LookStyle.Load(root, LookStyle.Paper, out error);
    AssertEqual(null, error, "Comments and a trailing comma are fine");
    AssertEqual(15.0, paper.FontSize, "The size the user wrote");
    AssertEqual("#123456", paper.Light.Accent, "The colour the user wrote");
    AssertEqual("#F7F2E8", paper.Light.Surface, "What was left out comes from the defaults");
    AssertEqual("Georgia, DejaVu Serif, serif", paper.NameFont, "Also outside the colours");

    File.WriteAllText(LookStyle.FileFor(root, LookStyle.Glass), "{ \"light\": { \"text\": \"blue\" } }");
    var glass = LookStyle.Load(root, LookStyle.Glass, out error);
    AssertEqual(true, error?.Contains("blue", StringComparison.Ordinal) == true, "A wrong colour is named");
    AssertEqual("#000000", glass.Light.Text, "and the defaults are used");
    File.WriteAllText(LookStyle.FileFor(root, LookStyle.Glass), "{ nope");
    LookStyle.Load(root, LookStyle.Glass, out error);
    AssertEqual(true, error is not null, "A file that is not JSON is reported");
    LookStyle.WriteMissing(root);
    AssertEqual("{ nope", File.ReadAllText(LookStyle.FileFor(root, LookStyle.Glass)), "and left for the user to repair");
});

static void TestTexts() => WithTempDirectory(root =>
{
    var shipped = new Dictionary<string, string>
    {
        ["vi"] = Texts.Write(new Language { Name = "Tiếng Việt", Texts = new() { ["Open"] = "Mở", ["{0} items"] = "{0} mục", ["Bad {0}"] = "Hỏng {1}", ["Up"] = "Lên" } })
    };
    try
    {
        var found = Texts.Load(root, shipped, out var errors);
        AssertEqual(0, errors.Count, "Nothing is wrong at first");
        AssertTrue(File.Exists(Texts.FileFor(root, "vi")), "The file the app came with is written for the user");
        Texts.Use("vi", found["vi"]);
        AssertEqual("Mở", Texts.Tr("Open"), "A translated text");
        AssertEqual("3 mục", Texts.Tr("{0} items", 3), "with its value");
        AssertEqual("Close", Texts.Tr("Close"), "What has no translation stays English");
        AssertTrue(Texts.Missed.Contains("Close"), "and is noted");
        AssertEqual("Bad x", Texts.Tr("Bad {0}", "x"), "A broken translation gives the English one");

        // The user changed one and took one away; the app's new texts come in again, the change stays.
        var file = Texts.FileFor(root, "vi");
        var edited = Texts.Read(File.ReadAllText(file))!;
        edited.Texts["Open"] = "Mở ra";
        edited.Texts.Remove("Up");
        File.WriteAllText(file, Texts.Write(edited));
        File.WriteAllText(Texts.FileFor(root, "de"), "{ nope");
        File.WriteAllText(Texts.FileFor(root, "fr"), "{ \"texts\": { \"Open\": \"Ouvrir\" } }");
        found = Texts.Load(root, shipped, out errors);
        AssertEqual("Mở ra", found["vi"].Texts["Open"], "The user's own translation wins");
        AssertEqual("Lên", found["vi"].Texts["Up"], "A text that is missing comes from the app");
        AssertTrue(File.ReadAllText(file).Contains("Lên", StringComparison.Ordinal), "and is written into the file");
        AssertEqual(2, errors.Count, "A broken file and one without a name are reported");
        AssertTrue(!found.ContainsKey("de") && !found.ContainsKey("fr"), "and not offered");

        File.WriteAllText(Texts.FileFor(root, "de"), "{ \"name\": \"Deutsch\", \"texts\": { \"Open\": \"Öffnen\" } }");
        found = Texts.Load(root, shipped, out _);
        AssertEqual("Deutsch", found["de"].Name, "A file the user adds is another language");
        var vietnamese = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        var french = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        AssertEqual("vi", Texts.Pick("", found, vietnamese), "With nothing chosen, that of Windows");
        AssertEqual(Texts.English, Texts.Pick("", found, french), "or English when there is no file for it");
        AssertEqual(Texts.English, Texts.Pick("en", found, vietnamese), "English when it is chosen");
        AssertEqual("de", Texts.Pick("DE", found, vietnamese), "The chosen one");
        AssertEqual(Texts.English, Texts.Pick("xx", found, vietnamese), "English for one that is gone");
    }
    finally
    {
        Texts.Use(Texts.English, null);
    }
    AssertEqual("Open", Texts.Tr("Open"), "English again");
});

static void TestVietnameseIsComplete()
{
    var repo = AppContext.BaseDirectory;
    while (!File.Exists(Path.Combine(repo, "AGENTS.md")))
        repo = Path.GetDirectoryName(repo) ?? throw new InvalidOperationException("The repository was not found.");
    var vi = Texts.Read(File.ReadAllText(Path.Combine(repo, "languages", "vi.json")))!;

    var sources = new[] { "Core", "Interop", "desktop" }
        .SelectMany(d => Directory.EnumerateFiles(Path.Combine(repo, d), "*.*", SearchOption.AllDirectories))
        .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
            && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        .ToDictionary(f => f, File.ReadAllText);

    const string literal = "\"((?:[^\"\\\\]|\\\\.)*)\"";
    static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
    var needed = new HashSet<string>(StringComparer.Ordinal);
    void All(string text, string pattern)
    {
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, pattern))
        {
            foreach (var g in m.Groups.Cast<System.Text.RegularExpressions.Group>().Skip(1).Where(g => g.Success))
                needed.Add(Unescape(g.Value));
        }
    }

    foreach (var (file, text) in sources)
    {
        All(text, @"\bTr\(" + literal);
        All(text, @"\bTr\([\w.]+(?:\(\))?\s*\?\s*" + literal + @"\s*:\s*" + literal);
        All(text, @"\{ui:Tr '([^']*)'\}");
        if (file.EndsWith("SettingsPanel.cs", StringComparison.Ordinal))
        {
            // Its helpers translate what they are given.
            All(text, @"\b(?:Section|Choice)\(" + literal);
            All(text, @"\b(?:Button|Switch)\(""(?:[^""\\]|\\.)*"",\s*" + literal);
            foreach (var line in text.Split('\n').Where(l => l.Contains("Choice(", StringComparison.Ordinal)))
                All(line, @"\(" + literal + @",\s*[\w""]");
        }
    }

    needed.UnionWith(KeyTable.Actions.Select(a => a.Name));
    needed.UnionWith(Enumerable.Range(1, 9).SelectMany(n => PaneLayout.Choices(n)).Select(c => c.Name));
    needed.UnionWith(Shortcut.KnownUses);
    needed.ExceptWith(KeyTable.Actions.Select(a => a.Id));

    var missing = needed.Where(n => !vi.Texts.ContainsKey(n)).Order(StringComparer.Ordinal).ToList();
    AssertTrue(missing.Count == 0, "Not in languages/vi.json: " + string.Join(" | ", missing));

    var everything = string.Concat(sources.Values);
    static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
    var unused = vi.Texts.Keys.Where(k => !everything.Contains('"' + Escape(k) + '"', StringComparison.Ordinal)
        && !everything.Contains("{ui:Tr '" + k + "'}", StringComparison.Ordinal)).ToList();
    AssertTrue(unused.Count == 0, "Not in the app any more: " + string.Join(" | ", unused));

    static string Holes(string s) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(s, @"\{\d[^}]*\}").Select(m => m.Value).Order(StringComparer.Ordinal));
    var wrong = vi.Texts.Where(t => Holes(t.Key) != Holes(t.Value) || t.Value.Trim().Length == 0).Select(t => t.Key).ToList();
    AssertTrue(wrong.Count == 0, "These translations lose or add a {0}: " + string.Join(" | ", wrong));
}

static void TestPortable() => WithTempDirectory(root =>
{
    AssertEqual(null, WorkspaceStorage.PortableDirectory(root), "Without the file the data stays in the profile");
    File.WriteAllText(Path.Combine(root, "portable.txt"), "");
    AssertEqual(Path.Combine(root, "data"), WorkspaceStorage.PortableDirectory(root), "With it, beside the app");
    File.Delete(Path.Combine(root, "portable.txt"));
    File.WriteAllText(Path.Combine(root, "portables.txt"), "");
    AssertEqual(null, WorkspaceStorage.PortableDirectory(root), "Only that very name counts");
});

static void TestAddressSteps() => WithTempDirectory(root =>
{
    var deep = Directory.CreateDirectory(Path.Combine(root, "a", "b")).FullName;
    var steps = PathResolver.StepsTo(deep);
    AssertEqual(deep, steps[^1].Path, "The last step is the folder itself");
    AssertEqual("b", steps[^1].Name, "It is named by its last part");
    AssertEqual("a", steps[^2].Name, "Above it, its parent");
    var top = steps[0];
    if (OperatingSystem.IsWindows())
    {
        AssertEqual(PathResolver.ThisPc, top.Path, "On Windows the steps start with This PC");
        AssertEqual(Path.GetPathRoot(deep)!.TrimEnd('\\'), steps[1].Name, "Then the drive, as C:");
        AssertEqual(PathResolver.ThisPc, PathResolver.ParentOf(Path.GetPathRoot(deep)!), "Up from a drive is This PC");
    }
    else
    {
        AssertEqual("/", top.Path, "Elsewhere they start at the root");
        AssertEqual(null, PathResolver.ParentOf("/"), "Nothing is above the root");
    }

    AssertEqual(null, PathResolver.ParentOf(PathResolver.ThisPc), "Nothing is above This PC");
    AssertEqual(PathResolver.ThisPc, PathResolver.ToAbsolute(" this pc ", root), "Typed as words it is understood");
    AssertEqual(PathResolver.ThisPc, WorkspaceCoordinator.NormalizeDirectory("This PC"), "And kept in one spelling");
    AssertEqual("This PC", PathResolver.NameOf(PathResolver.ThisPc), "It has a name for the title");
    var drives = FileOperationService.Drives();
    AssertEqual(true, drives.Count > 0 && drives.All(d => d.IsDirectory && d.Note!.Contains(" free of ", StringComparison.Ordinal)), "The drives are listed with their space");
});

static void TestUndoHistory() => WithTempDirectory(root =>
{
    var (from, to) = (Path.Combine(root, "from"), Path.Combine(root, "to"));
    Directory.CreateDirectory(from);
    Directory.CreateDirectory(to);
    foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        File.WriteAllText(Path.Combine(from, name), name);
    File.WriteAllText(Path.Combine(to, "c.txt"), "old");
    var sources = new[] { "a.txt", "b.txt", "c.txt" }.Select(n => Path.Combine(from, n)).ToList();

    // A copy: a and b are new, c replaced what was there.
    var before = UndoHistory.NamesIn(to);
    foreach (var source in sources)
        File.Copy(source, Path.Combine(to, Path.GetFileName(source)), overwrite: true);
    var copy = UndoHistory.ForTransfer(before, Arrived(sources, to), move: false) as CreatedStep;
    AssertEqual("a.txt,b.txt", string.Join(",", copy!.Paths.Select(Path.GetFileName).Order()), "Only new items are taken back");

    // A move: a moved, b stayed (it failed), c replaced the old one.
    foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        File.Delete(Path.Combine(to, name));
    File.WriteAllText(Path.Combine(to, "c.txt"), "old");
    before = UndoHistory.NamesIn(to);
    File.Move(sources[0], Path.Combine(to, "a.txt"));
    File.Move(sources[2], Path.Combine(to, "c.txt"), overwrite: true);
    var move = UndoHistory.ForTransfer(before, [new(sources[0], Path.Combine(to, "a.txt")), new(sources[2], Path.Combine(to, "c.txt"))], move: true) as MovedStep;
    AssertEqual(1, move!.Items.Count, "One item moved without replacing");
    AssertEqual(sources[0], move.Items[0].From, "It knows where it came from");

    AssertTrue(UndoHistory.ForTransfer(UndoHistory.NamesIn(to), Arrived(sources, to), move: false) is null, "Nothing changed, nothing to undo");

    // A folder that went into one of its name that was there is never taken back, whatever the names before say.
    var merged = new TransferredItem(sources[1], Path.Combine(to, "a.txt"), Merged: true);
    AssertTrue(UndoHistory.ForTransfer(new HashSet<string>(PathResolver.Comparer), [merged], move: false) is null, "A merged folder is not new");
    // A target that could not be read before tells nothing about what was there: nothing is taken back.
    AssertTrue(UndoHistory.ForTransfer(null, [new TransferredItem(sources[1], Path.Combine(to, "a.txt"))], move: false) is null, "Unknown names before, no step");
    AssertTrue(UndoHistory.TryNamesIn(Path.Combine(root, "not there")) is null, "A folder that cannot be read gives no names, not an empty list");

    var history = new UndoHistory();
    for (var i = 0; i < UndoHistory.Limit + 5; i++)
        history.Push(new RenamedStep($"{i}", $"{i}!", $"Rename {i}"));
    history.Push(null);
    AssertEqual(UndoHistory.Limit, history.Count, "The history keeps the latest steps");
    AssertTrue(history.TryPop(out var latest) && latest.Description == $"Rename {UndoHistory.Limit + 4}", "Newest first");
});

static List<TransferredItem> Arrived(IEnumerable<string> sources, string to) =>
    sources.Select(s => new TransferredItem(s, Path.Combine(to, Path.GetFileName(s)))).ToList();

static async Task TestUndoTakesOnlyWhatItDid()
{
    var root = Path.Combine(Path.GetTempPath(), "foldcall-undo-" + Guid.NewGuid().ToString("N"));
    try
    {
        var (from, to, bin) = (Path.Combine(root, "from"), Path.Combine(root, "to"), Path.Combine(root, "bin"));
        foreach (var dir in new[] { from, to, bin })
            Directory.CreateDirectory(dir);
        var a = Path.Combine(from, "A.txt");
        File.WriteAllText(a, "a");
        var shell = new TestShell(bin);
        var files = new FileActions(new UndoHistory(), shell);

        // Another program writes B.txt into the folder while A.txt is copied there: Ctrl+Z leaves it alone.
        shell.Meanwhile = target => File.WriteAllText(Path.Combine(target, "B.txt"), "not ours");
        var report = await files.TransferAsync([a], to, move: false, "", 0);
        AssertEqual(null, report.Error, "The copy worked");
        AssertEqual(Path.Combine(to, "A.txt"), string.Join("|", report.Arrived ?? []), "What arrived is what the copy reported, not what another program made");
        shell.Meanwhile = null;
        AssertEqual("Copy of 1 item", files.History.Latest?.Description, "Only the copy is in the history");
        report = await files.UndoAsync(0);
        AssertEqual(null, report.Error, "The undo worked");
        AssertTrue(!File.Exists(Path.Combine(to, "A.txt")), "The copy is taken back");
        AssertTrue(File.Exists(Path.Combine(to, "B.txt")), "What another program made stays");
        AssertTrue(!File.Exists(Path.Combine(bin, "B.txt")), "and is not in the bin");

        // Windows gave the copy another name, as with "Keep both": that one goes, the one that was there stays.
        File.WriteAllText(Path.Combine(to, "A.txt"), "old");
        shell.RenameTo = "A (2).txt";
        report = await files.TransferAsync([a], to, move: false, "", 0);
        AssertEqual(Path.Combine(to, "A (2).txt"), string.Join("|", report.Arrived ?? []), "What arrived is under the name it was given, not the one it had");
        shell.RenameTo = null;
        await files.UndoAsync(0);
        AssertTrue(!File.Exists(Path.Combine(to, "A (2).txt")), "The renamed copy is taken back");
        AssertEqual("old", File.ReadAllText(Path.Combine(to, "A.txt")), "The one that was there stays");

        // Skipped: nothing arrived, so nothing is to be chosen in the target, and the file there is left alone.
        shell.Miss[a] = MissedReason.Skipped;
        var steps = files.History.Latest;
        report = await files.TransferAsync([a], to, move: false, "", 0);
        AssertEqual(0, report.Arrived?.Count ?? -1, "Nothing arrived");
        AssertEqual("Copied 0 of 1 item(s): 1 skipped.", report.Message, "and none is counted, with why");
        AssertEqual(null, report.Error, "A skip is the user's own choice, not a problem");
        AssertTrue(ReferenceEquals(steps, files.History.Latest), "and Ctrl+Z gets no step");
        shell.Miss.Clear();

        // A move goes back home, also when something else arrived meanwhile.
        shell.Meanwhile = target => File.WriteAllText(Path.Combine(target, "C.txt"), "not ours");
        File.Delete(Path.Combine(to, "A.txt"));
        await files.TransferAsync([a], to, move: true, "", 0);
        shell.Meanwhile = null;
        AssertTrue(File.Exists(Path.Combine(to, "A.txt")) && !File.Exists(a), "Moved");
        await files.UndoAsync(0);
        AssertTrue(File.Exists(a) && !File.Exists(Path.Combine(to, "A.txt")), "Moved home again");
        AssertTrue(File.Exists(Path.Combine(to, "C.txt")), "What another program made stays here too");

        // Moving into the folder it is in does nothing, and a folder does not go into itself.
        report = await files.TransferAsync([a], from, move: true, "", 0);
        AssertEqual("Moved 0 item(s).", report.Message, "Already there");
        report = await files.TransferAsync([from], Path.Combine(from), move: false, "", 0);
        AssertTrue(report.Error?.Contains("cannot go into itself", StringComparison.Ordinal) == true, "Into itself is refused");

        // Rename, a new folder and a delete, each taken back in turn.
        report = await files.RenameAsync(a, "Z.txt");
        AssertEqual(Path.Combine(from, "Z.txt"), report.Select, "The renamed one is selected");
        report = await files.CreateFolderAsync(from);
        var made = report!.Select!;
        AssertTrue(Directory.Exists(made), "A new folder");
        report = await files.DeleteAsync([Path.Combine(from, "Z.txt")], mayBeForGood: false, 0);
        AssertEqual("Deleted 1 item(s).", report.Message, "Deleted");
        AssertEqual("New folder 'New folder'", files.History.Latest?.Description, "A bin that cannot give back adds no step");
        await files.UndoAsync(0);
        AssertTrue(!Directory.Exists(made), "The new folder is taken back");
        report = await files.UndoAsync(0);
        AssertTrue(report.Error?.Contains("is gone", StringComparison.Ordinal) == true, "A rename of a deleted item cannot be taken back: " + report.Error);
        AssertTrue((await files.UndoAsync(0)).Error is not null, "The failed rename remains pending for retry");
        report = await files.TransferAsync([a], PathResolver.ThisPcName, move: false, "", 0);
        AssertTrue(report.Error is not null, "Nothing is pasted into This PC");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void TestStateSaver() => WithTempDirectory(root =>
{
    var blocker = Path.Combine(root, "data");
    File.WriteAllText(blocker, "a file where the folder should be");
    var state = new WorkspacePersistedState { Theme = "Dark" };
    var saver = new StateSaver(() => state, Path.Combine(blocker, "state.json"));
    var told = new List<string?>();
    saver.ProblemChanged += told.Add;

    AssertTrue(!saver.Save(), "Saving into a file instead of a folder fails");
    AssertTrue(saver.Problem?.Contains("could not be saved", StringComparison.Ordinal) == true, "and says why: " + saver.Problem);
    saver.Save();
    AssertEqual(1, told.Count, "Told once, not at every change");

    File.Delete(blocker);
    AssertTrue(saver.Save(), "Saving works again");
    AssertEqual(null, saver.Problem, "No problem any more");
    AssertEqual(2, told.Count, "Told that it works again");
    AssertEqual(null, told[1], "with no problem");
    AssertEqual("Dark", WorkspaceStorage.Load(Path.Combine(blocker, "state.json")).Theme, "What was saved reads back");
    saver.Save();
    AssertEqual(2, told.Count, "Nothing more to tell");
});

static void TestRecycleBin() => WithTempDirectory(root =>
{
    var bin = Directory.CreateDirectory(Path.Combine(root, "bin")).FullName;
    var home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
    var (file, folder) = (Path.Combine(home, "notes.txt"), Path.Combine(home, "Photos"));
    var deleted = DateTime.UtcNow;

    void Put(string id, string original, DateTime when, bool isFolder)
    {
        File.WriteAllBytes(Path.Combine(bin, "$I" + id), RecycleBin.WriteInfo(original, 5, when));
        if (isFolder)
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(bin, "$R" + id)).FullName, "1.jpg"), "photo");
        else
            File.WriteAllText(Path.Combine(bin, "$R" + id), id);
    }

    Put("OLD.txt", file, deleted.AddDays(-2), isFolder: false);
    Put("NEW.txt", file, deleted.AddSeconds(1), isFolder: false);
    Put("ABC", folder, deleted, isFolder: true);
    AssertEqual(3, RecycleBin.Read(bin).Count, "The bin is read");
    AssertEqual(file, RecycleBin.ReadInfo(RecycleBin.WriteInfo(file, 5, deleted))!.Value.OriginalPath, "The path is read back");

    var version1 = new byte[24 + 520];
    BitConverter.GetBytes(1L).CopyTo(version1, 0);
    BitConverter.GetBytes(deleted.ToFileTimeUtc()).CopyTo(version1, 16);
    System.Text.Encoding.Unicode.GetBytes(@"C:\old.txt").CopyTo(version1, 24);
    AssertEqual(@"C:\old.txt", RecycleBin.ReadInfo(version1)?.OriginalPath, "Files of Windows 8 are read too");
    AssertTrue(RecycleBin.ReadInfo(new byte[10]) is null, "Rubbish is not read");

    var problems = RecycleBin.Restore([file, folder], deleted, _ => bin);
    AssertEqual(0, problems.Count, $"Everything came back: {string.Join("; ", problems)}");
    AssertEqual("NEW.txt", File.ReadAllText(file), "The newest copy came back");
    AssertTrue(File.Exists(Path.Combine(folder, "1.jpg")), "The folder came back with its content");
    AssertTrue(File.Exists(Path.Combine(bin, "$ROLD.txt")), "The older copy stays in the bin");
    AssertEqual(1, RecycleBin.Restore([file], deleted, _ => bin).Count, "Something is in the way the second time");
    File.Delete(file);
    AssertEqual(1, RecycleBin.Restore([file], deleted, _ => bin).Count, "An old copy is not taken for the one just deleted");
});

static void TestSummarizeErrors()
{
    var errors = Enumerable.Range(1, 8).Select(i => $"e{i}").ToList();
    var lines = FileOperationService.SummarizeErrors(errors, maxLines: 5).Split(Environment.NewLine);
    AssertEqual(6, lines.Length, "Five errors and a remainder line");
    AssertEqual("...and 3 more.", lines[5], "Remainder count");
    AssertEqual("e1", FileOperationService.SummarizeErrors(errors.Take(1).ToList()), "Single error unchanged");
}

static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs)
{
    var deadline = Environment.TickCount64 + timeoutMs;
    while (!condition())
    {
        if (Environment.TickCount64 > deadline)
            return false;
        await Task.Delay(20);
    }
    return true;
}

static async Task TestFolderWatcherMaxWaitAsync()
{
    var dir = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var count = 0;
        using var watcher = new FolderWatcher(debounceMs: 200, maxWaitMs: 500);
        watcher.DirectoryChanged += (_, _) => Interlocked.Increment(ref count);
        watcher.Watch(dir);

        var duringWrites = 0;
        var end = Environment.TickCount64 + 2000;
        while (Environment.TickCount64 < end)
        {
            await File.AppendAllTextAsync(Path.Combine(dir, "growing.log"), "x");
            await Task.Delay(30);
            duringWrites = Volatile.Read(ref count);
        }

        AssertTrue(duringWrites is >= 2 and <= 6, $"Regular notifications during continuous writes, got {duringWrites}");
    }
    finally
    {
        Directory.Delete(dir, recursive: true);
    }
}

static async Task TestFolderWatcherMissingFolderAsync()
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var dir = Path.Combine(root, "later");
        var count = 0;
        using var watcher = new FolderWatcher(debounceMs: 50, retryMs: 100);
        watcher.DirectoryChanged += (_, _) => Interlocked.Increment(ref count);
        watcher.Watch(dir);

        await Task.Delay(300);
        AssertEqual(0, Volatile.Read(ref count), "Silent while the folder is missing");

        Directory.CreateDirectory(dir);
        AssertTrue(await WaitUntilAsync(() => Volatile.Read(ref count) == 1, 3000), "Notified when the folder appears");

        await File.WriteAllTextAsync(Path.Combine(dir, "a.txt"), "x");
        AssertTrue(await WaitUntilAsync(() => Volatile.Read(ref count) >= 2, 3000), "Changes are reported afterwards");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task TestFolderWatcherRecoversAsync()
{
    // Only Windows reports the loss of the watched folder as an error.
    if (!OperatingSystem.IsWindows())
        return;

    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "watched")).FullName;
        var count = 0;
        using var watcher = new FolderWatcher(debounceMs: 50, retryMs: 100);
        watcher.DirectoryChanged += (_, _) => Interlocked.Increment(ref count);
        watcher.Watch(dir);

        Directory.Delete(dir);
        AssertTrue(await WaitUntilAsync(() => Volatile.Read(ref count) >= 1, 3000), "Loss of the folder is reported");
        await Task.Delay(300);

        var before = Volatile.Read(ref count);
        Directory.CreateDirectory(dir);
        AssertTrue(await WaitUntilAsync(() => Volatile.Read(ref count) > before, 3000), "Notified when the folder is back");
        await Task.Delay(300);

        before = Volatile.Read(ref count);
        await File.WriteAllTextAsync(Path.Combine(dir, "a.txt"), "x");
        AssertTrue(await WaitUntilAsync(() => Volatile.Read(ref count) > before, 3000), "Changes are reported again");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task TestFolderWatcherCancelledWatchAsync()
{
    var current = Directory.CreateTempSubdirectory("fw_test_").FullName;
    var stale = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var reported = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var watcher = new FolderWatcher(debounceMs: 50);
        watcher.DirectoryChanged += (_, dir) => reported.Enqueue(dir);
        watcher.Watch(current);
        watcher.Watch(stale, new CancellationToken(canceled: true));

        await File.WriteAllTextAsync(Path.Combine(stale, "a.txt"), "x");
        await File.WriteAllTextAsync(Path.Combine(current, "a.txt"), "x");
        AssertTrue(await WaitUntilAsync(() => !reported.IsEmpty, 3000), "Current folder is still watched");
        await Task.Delay(200);
        AssertTrue(reported.All(d => d == current), "Stale folder is not watched");
    }
    finally
    {
        Directory.Delete(current, recursive: true);
        Directory.Delete(stale, recursive: true);
    }
}

static void TestPathResolver()
{
    var here = Path.GetFullPath(Path.GetTempPath());
    if (OperatingSystem.IsWindows())
    {
        AssertEqual(@"C:\", PathResolver.ToAbsolute("C:", here), "Bare drive means its root");
        AssertEqual(@"C:\", PathResolver.ToAbsolute("C:\"", here), "What Windows passes for a quoted \"C:\\\"");
        AssertEqual(@"\\server\share", PathResolver.ToAbsolute(@" ""\\server\share"" ", here), "UNC path kept, quotes removed");
    }

    AssertEqual(string.Empty, PathResolver.ToAbsolute("  ", here), "Blank input");
    AssertEqual(Path.Combine(here, "docs"), PathResolver.ToAbsolute("docs", here), "Relative path uses the given base");

    var dot = StartupArgs.Parse(new[] { "." }, here).TargetDirectory;
    AssertTrue(WorkspaceCoordinator.PathsEqual(here, dot), "'.' resolves to the caller's folder");

    if (OperatingSystem.IsWindows())
        AssertEqual(@"C:\", WorkspaceCoordinator.NormalizeDirectory("C:"), "NormalizeDirectory treats a bare drive as its root");

    var drive = Path.GetPathRoot(here)!;
    AssertTrue(PathResolver.IsDriveRoot(drive), "The root of a drive is one");
    AssertTrue(!PathResolver.IsDriveRoot(here), "A folder on it is not");
    AssertTrue(!PathResolver.IsDriveRoot(Path.Combine(drive, "Users")), "Nor one just below the root");
    AssertTrue(!PathResolver.IsDriveRoot(PathResolver.ThisPc), "This PC is not a drive");
    AssertTrue(!PathResolver.IsDriveRoot("docs"), "Nor is a relative path");
    if (OperatingSystem.IsWindows())
    {
        AssertTrue(PathResolver.IsDriveRoot(@"D:\"), "D:\\ is a drive");
        AssertTrue(!PathResolver.IsDriveRoot(@"D:\Photos\"), "A folder written with a backslash at its end is not");
    }
}

static async Task TestCopyIntoLinkBackIntoSourceAsync()
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    var link = Path.Combine(root, "link");
    try
    {
        var src = Path.Combine(root, "src");
        var inner = Directory.CreateDirectory(Path.Combine(src, "inner")).FullName;
        await File.WriteAllTextAsync(Path.Combine(src, "a.txt"), "x");

        CreateDirectoryLink(link, inner);
        AssertTrue(Directory.Exists(link), "Test link created");

        var result = await FileOperationService.CopyItemsAsync(new[] { src }, link, CancellationToken.None);
        AssertEqual(0, result.SucceededCount, "Copy refused");
        AssertTrue(result.Errors.Single().Contains("into itself", StringComparison.Ordinal), "Reason given");
        AssertTrue(!Directory.EnumerateFileSystemEntries(inner).Any(), "Nothing was created");

        // A link that leads elsewhere is still a valid target.
        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        result = await FileOperationService.CopyItemsAsync(new[] { other }, link, CancellationToken.None);
        AssertEqual(1, result.SucceededCount, "Unrelated folder can be copied through the link");
    }
    finally
    {
        if (Directory.Exists(link))
            Directory.Delete(link);
        Directory.Delete(root, recursive: true);
    }
}

static void TestShouldMoveOnDrop()
{
    var root = Path.GetPathRoot(Path.GetTempPath())!;
    var source = new[] { Path.Combine(root, "a", "f.txt") };
    var target = Path.Combine(root, "b");
    AssertTrue(FileOperationService.ShouldMoveOnDrop(source, target, copyRequested: false, sourceAllowsMove: true), "Same drive moves");
    AssertTrue(!FileOperationService.ShouldMoveOnDrop(source, target, copyRequested: true, sourceAllowsMove: true), "Ctrl copies");
    AssertTrue(!FileOperationService.ShouldMoveOnDrop(source, target, copyRequested: false, sourceAllowsMove: false), "Copy-only source copies");

    if (OperatingSystem.IsWindows())
    {
        AssertTrue(!FileOperationService.ShouldMoveOnDrop(new[] { @"D:\f.txt" }, @"C:\b", false, true), "Other drive copies");
        AssertTrue(!FileOperationService.ShouldMoveOnDrop(new[] { @"C:\f.txt", @"D:\f.txt" }, @"C:\b", false, true), "Mixed drives copy");
    }
}

static void TestKeepReachable()
{
    var primary = new WorkArea(0, 0, 1920, 1040);
    var right = new WorkArea(1920, 0, 1920, 1040);
    var both = new[] { primary, right };

    void AssertKept(WindowBounds bounds, string context) =>
        AssertEqual(bounds, BoundsClamper.KeepReachable(bounds, both, primary), context);

    AssertKept(new WindowBounds(-7, 0, 974, 1047), "Snapped to the left edge");
    AssertKept(new WindowBounds(1500, 100, 900, 620), "Spanning two monitors");
    AssertKept(new WindowBounds(300, 900, 900, 620), "Partly below the screen");
    AssertKept(new WindowBounds(-500, 50, 900, 620, IsMaximized: true), "Partly left of the screen");

    var lost = new WindowBounds(4500, 100, 900, 620);
    AssertEqual(new WindowBounds(1020, 100, 900, 620), BoundsClamper.KeepReachable(lost, both, primary), "Disconnected monitor");
    var above = new WindowBounds(100, -400, 900, 620);
    AssertEqual(new WindowBounds(100, 0, 900, 620), BoundsClamper.KeepReachable(above, both, primary), "Title bar above the screen");
    var huge = new WindowBounds(0, 0, 3840, 1040);
    AssertEqual(new WindowBounds(0, 0, 1920, 1040), BoundsClamper.KeepReachable(huge, new[] { primary }, primary), "Too large for the remaining monitor");
}

static async Task TestPipeBackoffAsync()
{
    var id = Guid.NewGuid().ToString("N")[..8];
    var pipeName = $"FW_TestPipe_{id}";
    using var guard = new SingleInstanceGuard($@"Local\FW_TestMutex_{id}", pipeName);
    AssertTrue(guard.TryAcquirePrimary(), "Primary acquired");

    var received = new TaskCompletionSource<StartupCommand>(TaskCreationOptions.RunContinuationsAsynchronously);
    using (new System.IO.Pipes.NamedPipeServerStream(pipeName, System.IO.Pipes.PipeDirection.In, 1))
    {
        guard.StartListening(cmd => received.TrySetResult(cmd));
        await Task.Delay(1000);
        AssertTrue(guard.FailedListenAttempts is >= 1 and <= 6, $"Few retries while blocked, got {guard.FailedListenAttempts}");
    }

    AssertTrue(await Task.Run(() => SingleInstanceGuard.SendActivationToPrimary(new StartupCommand(false, "x"), pipeName, timeoutMs: 5000)), "Reachable again");
    AssertTrue(await Task.WhenAny(received.Task, Task.Delay(3000)) == received.Task, "Activation received");
}

static async Task TestSaveWhileFileIsHeldAsync()
{
    var dir = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var path = Path.Combine(dir, "state.json");
        WorkspaceStorage.Save(new WorkspacePersistedState { Theme = "Light" }, path);

        // Antivirus and backup tools read a file right after it changes, and Windows then refuses to replace it.
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(async () =>
        {
            await Task.Delay(150);
            reader.Dispose();
        });

        WorkspaceStorage.Save(new WorkspacePersistedState { Theme = "Dark" }, path);
        await release;
        AssertEqual("Dark", WorkspaceStorage.Load(path).Theme, "Newer state is on disk");
        AssertEqual(1, Directory.GetFiles(dir).Length, "No temporary files are left");
    }
    finally
    {
        Directory.Delete(dir, recursive: true);
    }
}

/// <summary>Plain file work with a bin of its own; another program may write into the target while it copies.</summary>
// "Send home": every folder goes back to where it was before a preset first used it. Moving, resizing and reshaping do
// not count; binding or detaching by the user frees the folders it touches from the presets called at that moment.

/// <summary>The workspace as the user sees it: groups with their folders, shape and place, and single folders.</summary>
static string Look(WorkspaceCoordinator c)
{
    var groups = c.ActiveGroups.Select(g =>
        $"[{string.Join(" ", g.MemberIds.Select(id => PathResolver.NameOf(c.FindWindow(id)!.Directory)))}] {g.Shape} {g.GroupBounds}");
    var single = c.Windows.Where(w => w.GroupId is null).Select(w => $"{PathResolver.NameOf(w.Directory)} {w.DetachedBounds}");
    return string.Join("\n", groups.Concat(single).Order(StringComparer.Ordinal));
}

/// <summary>Every folder a preset uses sits where the latest of them put it, with the others it put there.</summary>
static void CheckPlacements(WorkspaceCoordinator c, string when)
{
    foreach (var window in c.Windows)
    {
        if (c.TopUseOf(window.Id) is not { } top)
            continue;
        var together = c.Windows.Where(w => c.TopUseOf(w.Id) is { } other && other.PresetId == top.PresetId && other.Item == top.Item).Select(w => w.Id).ToHashSet();
        var shown = c.FoldersIn(window.GroupId ?? window.Id).ToHashSet();
        AssertTrue(together.SetEquals(shown), $"{when}: {PathResolver.NameOf(window.Directory)} is not with the folders its preset put there");
    }
}

static void TestReturnRestoresAGroupThatWasThere()
{
    var c = new WorkspaceCoordinator();
    var (a, b) = (c.CreateWindow(@"C:\Work\A"), c.CreateWindow(@"C:\Work\B"));
    var bounds = new WindowBounds(500, 300, 1000, 700);
    var group = c.Attach([a.Id, b.Id], PaneLayout.Rows(2), bounds);
    var before = Look(c);

    var shape = PaneLayout.Columns(2);
    shape.SetSizes([1, 3]);
    var pair = c.SavePreset("Pair", [At(Group(shape, @"C:\Work\B", @"C:\Work\A"), new WindowBounds(10, 10, 800, 600))]);
    c.Call(pair, Somewhere, Somewhere);
    AssertTrue(c.ActiveGroups is [var only] && only.MemberIds.SequenceEqual([b.Id, a.Id]), "The preset has them in its order");
    AssertEqual(shape.ToString(), c.ActiveGroups[0].Shape.ToString(), "In its shape");

    c.TakeBack(pair.Id);
    AssertEqual(before, Look(c), "The group is back as it was: order, shape and place");
    AssertTrue(c.FindGroup(group.Id) is not null, "It is the same group");
    AssertTrue(!c.IsCalled(pair.Id), "Nothing is called any more");
}

static void TestSharedFoldersInEveryOrder()
{
    var px = new WindowBounds(30, 30, 600, 400);
    var presets = new Func<WorkspaceCoordinator, Preset>[]
    {
        c => c.SavePreset("P", [new PresetItem { Directories = [@"C:\Work\X"], Bounds = px }]),
        c => c.SavePreset("Q", [At(Group(PaneLayout.Columns(2), @"C:\Work\X", @"C:\Work\Y"), new WindowBounds(100, 100, 1000, 600))]),
        c => c.SavePreset("R", [At(Group(PaneLayout.Rows(2), @"C:\Work\Y", @"C:\Work\Z"), new WindowBounds(200, 150, 900, 700))])
    };
    var starts = new (string Name, Action<WorkspaceCoordinator> Arrange)[]
    {
        ("nothing open", _ => { }),
        ("X and Y bound, Z alone", c =>
        {
            var (x, y) = (c.CreateWindow(@"C:\Work\X", new(1, 1, 500, 400)), c.CreateWindow(@"C:\Work\Y", new(2, 2, 500, 400)));
            c.CreateWindow(@"C:\Work\Z", new(3, 3, 500, 400));
            c.Attach([y.Id, x.Id], PaneLayout.Rows(2), new WindowBounds(50, 60, 1100, 800));
        }),
        ("X alone and minimised", c => c.CreateWindow(@"C:\Work\X", new(9, 9, 500, 400)))
    };

    int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
    foreach (var (name, arrange) in starts)
    {
        foreach (var order in orders)
        {
            var c = new WorkspaceCoordinator();
            arrange(c);
            var minimised = name.Contains("minimised", StringComparison.Ordinal) ? c.Windows.Select(w => w.Id).ToHashSet() : [];
            var before = Look(c);
            var called = presets.Select(make => make(c)).ToList();
            foreach (var preset in called)
            {
                c.Call(preset, Somewhere, Somewhere, minimised.Contains);
                CheckPlacements(c, $"{name}: after calling {preset.Name}");
            }

            var closed = new List<Guid>();
            var opened = 0;
            c.WindowClosed += closed.Add;
            c.WindowOpened += _ => opened++;
            var minimiseAtTheEnd = new HashSet<Guid>();
            foreach (var index in order)
            {
                var when = $"{name}, sent home in the order {string.Join("", order.Select(i => called[i].Name))}: after {called[index].Name}";
                var stillUsed = c.Windows.Where(w => c.UsesOf(w.Id).Any(p => p != called[index].Id)).Select(w => w.Id).ToList();
                var home = c.TakeBack(called[index].Id);
                minimiseAtTheEnd.UnionWith(home.Minimise);
                AssertTrue(!stillUsed.Exists(closed.Contains), $"{when}: a folder another preset uses was closed");
                AssertTrue(stillUsed.TrueForAll(id => c.FindWindow(id) is not null), $"{when}: a folder another preset uses is gone");
                AssertEqual(0, opened, $"{when}: nothing is opened when sending home");
                CheckPlacements(c, when);
            }

            AssertEqual(before, Look(c), $"{name}, sent home in the order {string.Join("", order.Select(i => called[i].Name))}: as before");
            AssertTrue(minimised.SetEquals(minimiseAtTheEnd), $"{name}: minimised again exactly what was minimised");
        }
    }
}

static void TestBindingInEitherDirectionKeepsTheUsersGroup()
{
    foreach (var callIntoC in new[] { false, true })
    {
        var c = new WorkspaceCoordinator();
        var preset = c.SavePreset("AB", [Group(PaneLayout.Columns(2), @"C:\Work\A", @"C:\Work\B")]);
        c.Call(preset, Somewhere, Somewhere);
        var group = c.ActiveGroups[0];
        var cWindow = c.CreateWindow(@"C:\Work\C");
        var closed = new List<Guid>();
        c.WindowClosed += closed.Add;
        // Dragging C onto the group, or the group onto C: one bind that touches A and B.
        var joined = callIntoC ? c.Join(group.Id, cWindow.Id, default, Somewhere) : c.Join(cWindow.Id, group.Id, default, Somewhere);
        var look = Look(c);
        AssertTrue(!c.IsCalled(preset.Id), $"Bound {(callIntoC ? "onto C" : "C onto it")}: the preset lets go of them");

        c.TakeBack(preset.Id);
        AssertEqual(0, closed.Count, "Nothing that the user bound is closed");
        AssertEqual(look, Look(c), "The group the user made stays");
        AssertEqual(3, joined.MemberIds.Count, "With all three");
    }
}

static void TestUsersBindOutlivesThePresets()
{
    // P opens X, the user binds X with C, Q uses X: in either order X stays open and goes back to the user's group.
    foreach (var pFirst in new[] { true, false })
    {
        var c = new WorkspaceCoordinator();
        var p = c.SavePreset("P", [new PresetItem { Directories = [@"C:\Work\X"] }]);
        var q = c.SavePreset("Q", [new PresetItem { Directories = [@"C:\Work\X"], Bounds = new WindowBounds(700, 50, 500, 400) }]);
        c.Call(p, Somewhere, Somewhere);
        var x = c.Windows.Single();
        var cWindow = c.CreateWindow(@"C:\Work\C", new WindowBounds(5, 5, 400, 300));
        c.Join(cWindow.Id, x.Id, new DropPlace(Side.Right), Somewhere);
        var users = Look(c);
        c.Call(q, Somewhere, Somewhere);
        AssertTrue(x.GroupId is null, "Q takes X out to its own place");

        var closed = new List<Guid>();
        c.WindowClosed += closed.Add;
        foreach (var preset in pFirst ? new[] { p, q } : [q, p])
            c.TakeBack(preset.Id);
        AssertEqual(0, closed.Count, $"{(pFirst ? "P first" : "Q first")}: X stays open");
        AssertEqual(users, Look(c), $"{(pFirst ? "P first" : "Q first")}: back in the group the user made with C");
    }
}

static void TestDetachingFreesBothSides()
{
    var c = new WorkspaceCoordinator();
    var preset = c.SavePreset("ABC", [Group(PaneLayout.Auto(3), @"C:\Work\A", @"C:\Work\B", @"C:\Work\C")]);
    c.Call(preset, Somewhere, Somewhere);
    var cWindow = c.Windows.Single(w => w.Directory.EndsWith('C'));
    var closed = new List<Guid>();
    c.WindowClosed += closed.Add;
    c.DetachMember(cWindow.Id);
    var look = Look(c);
    AssertTrue(!c.IsCalled(preset.Id), "Detaching C frees C and what stays of the group");
    c.TakeBack(preset.Id);
    AssertEqual(0, closed.Count, "Neither the detached folder nor the rest is closed");
    AssertEqual(look, Look(c), "Nothing moves");
}

static void TestMovingAndReshapingStillGoHome()
{
    var c = new WorkspaceCoordinator();
    var a = c.CreateWindow(@"C:\Work\A", new WindowBounds(1, 2, 300, 200));
    var before = Look(c);
    var preset = c.SavePreset("AB", [Group(PaneLayout.Columns(2), @"C:\Work\A", @"C:\Work\B")]);
    c.Call(preset, Somewhere, Somewhere);
    var group = c.ActiveGroups[0];
    c.SetShape(group.Id, PaneLayout.Rows(2));
    c.UpdateGroupBounds(group.Id, new WindowBounds(400, 400, 700, 500));
    AssertTrue(c.IsCalled(preset.Id), "Reshaping and moving is using the preset");

    c.TakeBack(preset.Id);
    AssertEqual(before, Look(c), "B closes, A is back alone where it was");
    AssertEqual(new WindowBounds(1, 2, 300, 200), a.DetachedBounds, "At its old place");
}

static void TestOldGroupWaitsForAllItsFolders()
{
    foreach (var pFirst in new[] { true, false })
    {
        var c = new WorkspaceCoordinator();
        var (a, b) = (c.CreateWindow(@"C:\Work\A", new(1, 1, 400, 300)), c.CreateWindow(@"C:\Work\B", new(2, 2, 400, 300)));
        var group = c.Attach([a.Id, b.Id], PaneLayout.Columns(2), new WindowBounds(10, 10, 900, 600));
        var before = Look(c);
        var p = c.SavePreset("P", [new PresetItem { Directories = [@"C:\Work\A"], Bounds = new(500, 500, 400, 300) }]);
        var q = c.SavePreset("Q", [new PresetItem { Directories = [@"C:\Work\B"], Bounds = new(600, 600, 400, 300) }]);
        c.Call(p, Somewhere, Somewhere);
        c.Call(q, Somewhere, Somewhere);

        var (first, second, freed) = pFirst ? (p, q, a) : (q, p, b);
        c.TakeBack(first.Id);
        AssertTrue(c.FindGroup(group.Id) is null, $"{first.Name} first: the old group waits for the other folder");
        AssertTrue(freed.GroupId is null && freed.DetachedBounds == new WindowBounds(freed == a ? 1 : 2, freed == a ? 1 : 2, 400, 300), "The freed folder is at its own place meanwhile");
        c.TakeBack(second.Id);
        AssertEqual(before, Look(c), $"{first.Name} first: then the old group is whole again");
        AssertTrue(c.FindGroup(group.Id) is not null, "The same group");
    }

    // What stayed of the old group was changed by the user: it is not put together again.
    {
        var c = new WorkspaceCoordinator();
        var ids = new[] { "A", "B", "C" }.Select(n => c.CreateWindow($@"C:\Work\{n}").Id).ToList();
        var group = c.Attach(ids, PaneLayout.Auto(3), new WindowBounds(10, 10, 900, 600));
        var p = c.SavePreset("P", [new PresetItem { Directories = [@"C:\Work\A"], Bounds = new(500, 500, 400, 300) }]);
        c.Call(p, Somewhere, Somewhere);
        var d = c.CreateWindow(@"C:\Work\D");
        c.Join(d.Id, group.Id, default, Somewhere);
        c.TakeBack(p.Id);
        AssertTrue(c.FindWindow(ids[0])!.GroupId is null, "A stays alone: its old group is another one now");
        AssertEqual(3, c.FindGroup(group.Id)!.MemberIds.Count, "B, C and D stay as the user made them");
    }
}

static void TestMinimisedWindowsAreMinimisedAgain()
{
    var c = new WorkspaceCoordinator();
    var (a, b) = (c.CreateWindow(@"C:\Work\A"), c.CreateWindow(@"C:\Work\B"));
    var group = c.Attach([a.Id, b.Id], PaneLayout.Columns(2), new WindowBounds(10, 10, 900, 600));
    var alone = c.CreateWindow(@"C:\Work\Alone");
    var minimised = new HashSet<Guid> { group.Id, alone.Id };
    var preset = c.SavePreset("Two", [new PresetItem { Directories = [@"C:\Work\A"] }, new PresetItem { Directories = [@"C:\Work\Alone"] }]);
    c.Call(preset, Somewhere, Somewhere, minimised.Contains);
    var home = c.TakeBack(preset.Id);
    AssertTrue(home.Minimise.ToHashSet().SetEquals(minimised), "The group window and the folder window are minimised again");
}

static void TestCallsSurviveARestart() => WithTempDirectory(root =>
{
    var c = new WorkspaceCoordinator();
    c.CreateWindow(@"C:\Work\X", new WindowBounds(1, 1, 400, 300));
    var before = Look(c);
    var p = c.SavePreset("P", [Group(PaneLayout.Columns(2), @"C:\Work\X", @"C:\Work\Y")]);
    var q = c.SavePreset("Q", [new PresetItem { Directories = [@"C:\Work\Y"], Bounds = new(800, 10, 400, 300) }]);
    c.Call(p, Somewhere, Somewhere);
    c.Call(q, Somewhere, Somewhere);
    var file = Path.Combine(root, "state.json");
    WorkspaceStorage.Save(c.ToPersistedState(), file);

    var again = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(file));
    AssertTrue(again.IsCalled(p.Id) && again.IsCalled(q.Id), "Both are still called after a restart");
    again.TakeBack(p.Id);
    AssertEqual(1, again.Windows.Count(w => w.Directory.EndsWith('Y')), "Y stays for Q");
    again.TakeBack(q.Id);
    AssertEqual(before, Look(again), "And all goes home as before the restart");
});

static void TestOldCallsAreLetGo() => WithTempDirectory(root =>
{
    // As 0.4.1 saved it.
    var (window, preset) = (Guid.NewGuid(), Guid.NewGuid());
    var file = Path.Combine(root, "state.json");
    File.WriteAllText(file, $$"""
        {
          "Windows": [{ "Id": "{{window}}", "Directory": "C:\\Work\\X", "DetachedBounds": { "X": 1, "Y": 1, "Width": 400, "Height": 300 } }],
          "Presets": [{ "Id": "{{preset}}", "Name": "Old", "Items": [{ "Directories": ["C:\\Work\\X"] }] }],
          "Called": [{ "PresetId": "{{preset}}", "Windows": ["{{window}}"], "Opened": ["{{window}}"], "Homes": {}, "Groups": [], "Minimised": [] }]
        }
        """);
    var c = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(file));
    AssertTrue(!c.IsCalled(preset), "A call of an older version cannot be sent home exactly, so it is not called any more");
    AssertTrue(c.LetGo is ["Old"], "and the user is told which one");
    AssertEqual(1, c.Windows.Count, "Its folders stay open");
    WorkspaceStorage.Save(c.ToPersistedState(), file);
    AssertTrue(!File.ReadAllText(file).Contains("\"Called\"", StringComparison.Ordinal), "and it is not saved again");
    AssertEqual(0, WorkspaceCoordinator.FromState(WorkspaceStorage.Load(file)).LetGo.Count, "so it is told only once");

    // Damaged calls must neither crash nor be kept.
    File.WriteAllText(file, $$"""
        { "Windows": [{ "Id": "{{window}}", "Directory": "C:\\Work\\X" }], "Presets": [{ "Id": "{{preset}}", "Name": "P", "Items": [{ "Directories": ["C:\\Work\\X"] }] }],
          "Calls": [null, { "PresetId": "{{preset}}", "Windows": [null, { "Folders": null }, { "Id": "{{window}}", "Folders": ["{{window}}", "{{Guid.NewGuid()}}"], "Shape": null, "Name": null }] }],
          "Homes": [null, { "Folder": "{{Guid.NewGuid()}}" }], "HomeGroups": [null, { "Group": null }, { "Group": { "MemberIds": null } }] }
        """);
    var damaged = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(file));
    AssertTrue(damaged.IsCalled(preset) && damaged.UsesOf(window).Count == 1, "What is whole stays");
    damaged.TakeBack(preset);
    AssertEqual(1, damaged.Windows.Count, "A folder without a home stays where it is");
});

static void TestSendingHomeWithoutACall()
{
    var c = new WorkspaceCoordinator();
    var (a, b) = (c.CreateWindow(@"C:\Work\A"), c.CreateWindow(@"C:\Work\B"));
    c.Attach([a.Id, b.Id], PaneLayout.Columns(2), new WindowBounds(10, 10, 900, 600));
    var look = Look(c);
    var preset = c.SavePreset("By hand", [Group(PaneLayout.Columns(2), @"C:\Work\A", @"C:\Work\B")]);
    AssertTrue(c.FindShown(preset) is not null && !c.IsCalled(preset.Id), "Arranged by hand, saved, not called");
    var home = c.TakeBack(preset.Id);
    AssertEqual(look, Look(c), "With nothing called there is nowhere to go: nothing is taken apart");
    AssertTrue(!home.Changed, "and it says so");
}

static void TestSearchQuery()
{
    static bool M(string query, string name) => SearchQuery.Parse(query).Matches(name);
    AssertTrue(M("hoadon", "2026-HoaDon-03.pdf"), "Part of a name, in any case");
    AssertTrue(M("hoadon pdf", "hoadon-03.pdf") && !M("hoadon xlsx", "hoadon-03.pdf"), "Every word must be there");
    AssertTrue(M("*.pdf", "a.PDF") && !M("*.pdf", "a.pdf.txt") && !M("*.pdf", "pdf"), "A pattern matches the whole name");
    AssertTrue(M("hoadon *.pdf", "hoadon-03.pdf") && !M("hoadon *.pdf", "hoadon-03.xlsx"), "Words and patterns together");
    AssertTrue(M("a?.txt", "ab.txt") && !M("a?.txt", "abc.txt"), "? is one character");
    AssertTrue(M("(1)", "report (1).docx") && M("[a]*", "[a] b.txt") && !M("[a]*", "a b.txt") && M("a+b.*", "a+b.c"), "Signs of patterns are only letters");
    AssertTrue(M("hóa đơn", "Hóa Đơn tháng 3.pdf"), "Vietnamese");
    AssertTrue(M("hóa", "Ho\u0301a.pdf"), "Accents kept apart in the name still match");
    AssertTrue(M("", "anything") && M("   ", "anything") && SearchQuery.Parse(" ").IsEmpty, "Nothing typed matches everything");
    AssertTrue(!M("x", "") , "An empty name has no x");

    var listed = FileOperationService.FilterAndSort(
        [Entry("a.pdf"), Entry("b.pdf.txt"), Entry("hoadon.pdf"), Entry("hoadon.xlsx")], "*.pdf", SortField.Name, true);
    AssertEqual("a.pdf hoadon.pdf", string.Join(" ", listed.Select(e => e.Name)), "The filter of the open folder reads the same");
    static FileEntry Entry(string name) => new(name, name, false, 0, DateTime.MinValue, "", Path.GetExtension(name));
}

static void TestFolderSearch() => WithTempDirectory(root =>
{
    string Write(string relative)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, relative);
        return path;
    }

    Write("hoadon-root.pdf");
    Write(Path.Combine("Khach A", "2026", "Q1", "hoadon-03.pdf"));
    Write(Path.Combine("Khach A", "2026", "hopdong.docx"));
    Write(Path.Combine("Khach B", "hoadon-07.PDF"));
    var hiddenFile = Write(Path.Combine("Khach B", ".hoadon-an.pdf"));
    var hiddenFolder = Path.Combine(root, ".luu");
    Write(Path.Combine(".luu", "hoadon-cu.pdf"));
    if (OperatingSystem.IsWindows())
    {
        File.SetAttributes(hiddenFile, File.GetAttributes(hiddenFile) | FileAttributes.Hidden);
        File.SetAttributes(hiddenFolder, File.GetAttributes(hiddenFolder) | FileAttributes.Hidden);
        var system = Write(Path.Combine("Khach B", "hoadon-he-thong.pdf"));
        File.SetAttributes(system, FileAttributes.System);
    }

    // A link back up must not make it go round.
    var linked = false;
    try
    {
        Directory.CreateSymbolicLink(Path.Combine(root, "Khach A", "vong"), root);
        linked = true;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
    }

    List<FileEntry> Find(string query, bool hidden, out SearchSummary summary, int limit = FolderSearch.DefaultLimit)
    {
        var found = new List<FileEntry>();
        summary = FolderSearch.Run(root, SearchQuery.Parse(query), hidden, found.AddRange, CancellationToken.None, limit);
        return found;
    }

    var shown = Find("hoadon *.pdf", false, out var summary);
    var names = shown.Select(e => e.Name).Order(StringComparer.Ordinal).ToList();
    var expected = new List<string> { "hoadon-03.pdf", "hoadon-07.PDF", "hoadon-root.pdf" };
    if (OperatingSystem.IsWindows())
        expected.Add("hoadon-he-thong.pdf");
    AssertEqual(string.Join(" ", expected.Order(StringComparer.Ordinal)), string.Join(" ", names), "Found deep down, hidden ones left out, system ones kept as the list keeps them");
    AssertEqual(Path.Combine("Khach A", "2026", "Q1"), shown.Single(e => e.Name == "hoadon-03.pdf").Within, "The folder it is in, from the one searched");
    AssertEqual("", shown.Single(e => e.Name == "hoadon-root.pdf").Within, "Right in the searched folder");
    AssertTrue(!summary.Truncated && !summary.Cancelled && summary.Unreadable == 0, "Searched everything");
    AssertEqual(linked ? 1 : 0, Find("vong", false, out _).Count, "The link is found");

    var all = Find("hoadon *.pdf", true, out _).Select(e => e.Name).ToList();
    AssertTrue(all.Contains(".hoadon-an.pdf") && all.Contains("hoadon-cu.pdf"), "With hidden items shown, hidden files and what is in hidden folders are found");

    AssertEqual(2, Find("hoadon", false, out var limited, limit: 2).Count, "Stops at the limit");
    AssertTrue(limited.Truncated, "and says so");

    var threw = false;
    try
    {
        FolderSearch.Run(PathResolver.ThisPc, SearchQuery.Parse("x"), true, _ => { }, CancellationToken.None);
    }
    catch (ArgumentException)
    {
        threw = true;
    }

    AssertTrue(threw, "This PC is not searched: that would be every drive");

    // A folder that cannot be read is told, and the others are still searched.
    if (OperatingSystem.IsWindows())
        return;
    var locked = Path.Combine(root, "Khach C");
    Write(Path.Combine("Khach C", "hoadon-khoa.pdf"));
    Write(Path.Combine("Khach D", "sau", "hoadon-sau.pdf"));
    File.SetUnixFileMode(locked, UnixFileMode.None);
    try
    {
        if (Directory.EnumerateFileSystemEntries(locked).Any())
        {
            Console.WriteLine("       (a locked folder is still readable for this user, as for root: not tried)");
            return;
        }
    }
    catch (UnauthorizedAccessException)
    {
    }

    try
    {
        var found = Find("hoadon", false, out var partly).Select(e => e.Name).ToList();
        AssertTrue(partly.Unreadable == 1 && partly.FirstUnreadable == locked, $"The locked folder is told: {partly.Unreadable}, {partly.FirstUnreadable}");
        AssertTrue(found.Contains("hoadon-sau.pdf") && found.Contains("hoadon-07.PDF") && !found.Contains("hoadon-khoa.pdf"), "The others are still searched");
    }
    finally
    {
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
});

static void TestFolderSearchCancels() => WithTempDirectory(root =>
{
    for (var i = 0; i < 300; i++)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, $"k{i}", "a", "b")).FullName;
        for (var j = 0; j < 20; j++)
            File.WriteAllText(Path.Combine(folder, $"f{j}.txt"), "");
    }

    using var cancel = new CancellationTokenSource();
    var calledAfter = false;
    var summary = FolderSearch.Run(root, SearchQuery.Parse("f"), true, _ =>
    {
        if (cancel.IsCancellationRequested)
            calledAfter = true;
        cancel.Cancel();
    }, cancel.Token);
    AssertTrue(summary.Cancelled && summary.FoldersSearched < 900, $"Stops soon after a cancel: {summary.FoldersSearched} folders");
    AssertTrue(!calledAfter, "Nothing is handed over after the cancel");

    using var early = new CancellationTokenSource();
    early.CancelAfter(20);
    var nothing = FolderSearch.Run(root, SearchQuery.Parse("no such name"), true, _ => calledAfter = true, early.Token);
    AssertTrue(!calledAfter, "Looking for a name that is nowhere hands nothing over");
    AssertTrue(nothing.Cancelled || nothing.FoldersSearched == 901, "and either stops on the cancel or has searched everything");
});

static async Task TestRenameNamesUsersAsync()
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var shell = new TestShell(Path.Combine(root, "bin"));
        var files = new FileActions(new UndoHistory(), shell);
        var folder = Path.Combine(root, "Ho so");
        var inside = Directory.CreateDirectory(Path.Combine(folder, "thang")).FullName;
        var file = Path.Combine(inside, "bang.txt");
        File.WriteAllText(file, "x");
        File.WriteAllText(Path.Combine(root, "taken.txt"), "");

        // How the programs are told, from the item on.
        var users = new List<ItemUser>
        {
            new(1592, "pwsh.exe", [Path.Combine(inside, "bang.txt"), Path.Combine(inside, "a.txt"), Path.Combine(inside, "b.txt")]),
            new(8, "cmd.exe", [inside]),
            new(9, "x.exe", [folder]),
            new(10, "y.exe", [folder]),
        };
        AssertEqual($"pwsh.exe (1592): {Path.Combine("thang", "bang.txt")}, {Path.Combine("thang", "a.txt")}, +1; cmd.exe (8): thang; x.exe (9); +1",
            FileActions.DescribeUsers(users, folder), "Programs, what they hold inside, and what is left counted");

        // Refused for another reason: nobody is asked.
        shell.Users = users;
        var taken = await files.RenameAsync(Path.Combine(root, "Ho so"), "taken.txt");
        AssertTrue(taken.Error is { } t && !t.Contains("Used by", StringComparison.Ordinal), $"A taken name is not about programs: {taken.Error}");
        AssertEqual(0, shell.AskedWhoUses, "Nobody is asked about a taken name");

        // Elsewhere a file in use can still be renamed.
        if (!OperatingSystem.IsWindows())
            return;

        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            shell.Users = [new(1592, "pwsh.exe", [file])];
            var report = await files.RenameAsync(file, "bang2.txt");
            AssertTrue(report.Error is { } e && e.Contains("\nUsed by pwsh.exe (1592).", StringComparison.Ordinal), $"The file's program is named: {report.Error}");

            // A folder with something open inside gets "access denied", as for a missing right.
            shell.Users = [new(1592, "pwsh.exe", [file])];
            report = await files.RenameAsync(folder, "Ho so moi");
            AssertTrue(report.Error is { } f && f.EndsWith($"\nUsed by pwsh.exe (1592): {Path.Combine("thang", "bang.txt")}.", StringComparison.Ordinal),
                $"The folder names what is open inside: {report.Error}");

            // Nobody found: the message of Windows stays as it was.
            shell.Users = [];
            report = await files.RenameAsync(file, "bang2.txt");
            AssertTrue(report.Error is { } n && !n.Contains("Used by", StringComparison.Ordinal), $"Nothing is added when nobody is found: {report.Error}");
            AssertEqual(3, shell.AskedWhoUses, "Asked once for each refusal of that kind");
        }

        // Ctrl+Z of a rename that is refused now names the program too.
        var renamed = await files.RenameAsync(file, "bang2.txt");
        AssertEqual(null, renamed.Error, "Renamed once the file is free");
        using (new FileStream(Path.Combine(inside, "bang2.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            shell.Users = [new(7, "notepad.exe", [Path.Combine(inside, "bang2.txt")])];
            var undo = await files.UndoAsync(0);
            AssertTrue(undo.Error is { } u && u.Contains("\nUsed by notepad.exe (7).", StringComparison.Ordinal), $"Ctrl+Z names the program: {undo.Error}");
        }
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static void TestItemUsers() => WithTempDirectory(root =>
{
    if (!OperatingSystem.IsWindows())
        return;

    var folder = Path.Combine(root, "Ho so thang 12");
    var inside = Directory.CreateDirectory(Path.Combine(folder, "thang")).FullName;
    var file = Path.Combine(inside, "bang.txt");
    File.WriteAllText(file, "x");
    string Describe(IReadOnlyList<ItemUser> users) => FileActions.DescribeUsers(users, folder);

    // A file this test holds open, found from the folder and from the file.
    using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var users = ItemUsers.Find(folder, ItemUsers.DefaultBudget);
        var me = users.SingleOrDefault(u => u.ProcessId == Environment.ProcessId);
        AssertTrue(me is not null && me.Paths.Contains(file, StringComparer.OrdinalIgnoreCase), $"This test holds the file: {Describe(users)}");
        AssertTrue(ItemUsers.Find(file, ItemUsers.DefaultBudget).Any(u => u.ProcessId == Environment.ProcessId), "Asked about the file itself");
    }

    // A program that stands in a folder, as a terminal after cd, holds no file but the folder.
    var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul")
    {
        WorkingDirectory = inside,
        UseShellExecute = false,
        CreateNoWindow = true
    };
    using var standing = System.Diagnostics.Process.Start(start)!;
    try
    {
        IReadOnlyList<ItemUser> found = [];
        for (var i = 0; i < 20 && !found.Any(u => u.ProcessId == standing.Id); i++)
        {
            Thread.Sleep(100);
            found = ItemUsers.Find(folder, ItemUsers.DefaultBudget);
        }

        var cmd = found.SingleOrDefault(u => u.ProcessId == standing.Id);
        AssertTrue(cmd is not null && cmd.Program.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase) && cmd.Paths.Contains(inside, StringComparer.OrdinalIgnoreCase),
            $"The program standing in the folder is found: {Describe(found)}");
    }
    finally
    {
        standing.Kill(entireProcessTree: true);
        standing.WaitForExit();
    }

    var after = ItemUsers.Find(folder, ItemUsers.DefaultBudget);
    AssertTrue(!after.Any(u => u.ProcessId == Environment.ProcessId || u.ProcessId == standing.Id), $"Nothing once they let go: {Describe(after)}");
});

static FileEntry Listed(string name, long size = 0, bool folder = false, DateTime? modified = null) =>
    new(Path.Combine(@"C:\Here", name), name, folder, size, modified ?? new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), "", Path.GetExtension(name));

static void TestSelectionSize()
{
    const long mb = 1024 * 1024;
    // Written as the user's own numbers are, as in the Size column.
    var ten = FileOperationService.FormatSize(10 * mb);
    AssertTrue(ten is "10.0 MB" or "10,0 MB", "Ten megabytes: " + ten);
    AssertEqual("", FileOperationService.DescribeSelection([]), "Nothing chosen");
    AssertEqual($" | 2 selected, {ten}", FileOperationService.DescribeSelection([Listed("A.pdf", 4 * mb), Listed("B.pdf", 6 * mb)]), "Two files");
    AssertEqual($" | 3 selected, {ten} in 2 file(s); folders not counted",
        FileOperationService.DescribeSelection([Listed("A.pdf", 4 * mb), Listed("Scans", folder: true), Listed("B.pdf", 6 * mb)]), "Files and a folder");
    AssertEqual(" | 1 selected", FileOperationService.DescribeSelection([Listed("Scans", folder: true)]), "Only a folder");
    AssertEqual(" | 1 selected, 0 B", FileOperationService.DescribeSelection([Listed("empty.txt")]), "An empty file");
}

static void TestFolderComparison()
{
    var day = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);
    var approved = new[]
    {
        Listed("01.pdf", 100, modified: day), Listed("02.pdf", 200, modified: day), Listed("03.pdf", 300, modified: day),
        Listed("04.pdf", 400, modified: day), Listed("05.pdf", 500, modified: day), Listed("Scans", folder: true, modified: day),
        Listed("notes", 7, modified: day)
    };
    var toSend = new[]
    {
        // The same file on a FAT stick: its time is rounded to two seconds, and on Windows its name may be in capitals.
        Listed(OperatingSystem.IsWindows() ? "01.PDF" : "01.pdf", 100, modified: day.AddSeconds(1)),
        Listed("03.pdf", 300, modified: day),
        Listed("04.pdf", 401, modified: day),
        Listed("05.pdf", 500, modified: day.AddMinutes(5)),
        // A folder's size and date say nothing about what is in it.
        Listed("Scans", 99, folder: true, modified: day.AddDays(3)),
        Listed("notes", folder: true, modified: day),
        Listed("extra.pdf", 9, modified: day)
    };

    var result = FolderComparison.Of(approved, toSend);
    AssertEqual("02.pdf", string.Join(",", result.OnlyHere.Select(e => e.Name)), "Only on the left");
    AssertEqual("extra.pdf", string.Join(",", result.OnlyThere.Select(e => e.Name)), "Only on the right");
    AssertEqual("04.pdf,05.pdf,notes", string.Join(",", result.Different.Select(e => e.Name)), "Another size, another date, a file against a folder");
    AssertEqual(3, result.Alike, "Alike in name, size and date");

    var text = result.Describe(2, "To send");
    AssertTrue(text.Contains("pane 2 (To send): 1 only here, 1 only there, 3 with another size or date, 3 with the same name, size and date", StringComparison.Ordinal), text);
    AssertTrue(text.Contains("Not alike: 04.pdf, 05.pdf, notes.", StringComparison.Ordinal), text);
    AssertTrue(!text.Contains("identical", StringComparison.OrdinalIgnoreCase) && !text.Contains(" same file", StringComparison.OrdinalIgnoreCase), "Never says two files are the same: " + text);

    var many = FolderComparison.Of(Enumerable.Range(1, 5).Select(i => Listed($"{i}.txt", i)), Enumerable.Range(1, 5).Select(i => Listed($"{i}.txt", i + 1)));
    AssertTrue(many.Describe(2, "B").Contains("Not alike: 1.txt, 2.txt, 3.txt, +2.", StringComparison.Ordinal), "Only three names are given: " + many.Describe(2, "B"));

    var same = FolderComparison.Of([Listed("a.txt", 1)], [Listed("a.txt", 1)]);
    AssertTrue(!same.Describe(2, "B").Contains("selected", StringComparison.Ordinal), "Nothing to select is not said to be selected: " + same.Describe(2, "B"));
}

static void TestDialogFolder() => WithTempDirectory(root =>
{
    var (source, editing, export) = (Path.Combine(root, "Report", "Source"), Path.Combine(root, "Report", "Editing"), Path.Combine(root, "Report", "Export"));
    var preset = new Preset { Name = "Report", Items = [new PresetItem { Directories = [source, editing, export] }] };
    AssertEqual(source, preset.DialogTarget(), "Without a choice, the first folder");
    if (OperatingSystem.IsWindows())
    {
        // Windows does not tell capitals from small letters in a path.
        preset.DialogFolder = export.ToLowerInvariant();
        AssertEqual(export.ToLowerInvariant(), preset.DialogTarget(), "The chosen folder, in any case");
    }

    preset.DialogFolder = export;
    AssertEqual(export, preset.DialogTarget(), "The chosen folder");

    var path = Path.Combine(root, "state.json");
    var state = new WorkspacePersistedState { Presets = [preset] };
    WorkspaceStorage.Save(state, path);
    var json = File.ReadAllText(path);
    AssertTrue(json.Contains("\"DialogFolder\"", StringComparison.Ordinal) && !json.Contains("DialogTarget", StringComparison.Ordinal), "Only the choice is saved: " + json);
    var loaded = WorkspaceStorage.Load(path).Presets.Single();
    AssertEqual(export, loaded.DialogTarget(), "The choice survives a restart");

    loaded.Items = [new PresetItem { Directories = [source, editing] }];
    AssertEqual(source, loaded.DialogTarget(), "A folder the preset no longer has gives the first again");

    File.WriteAllText(path, json.Replace("\"DialogFolder\"", "\"Unused\"", StringComparison.Ordinal));
    AssertEqual(source, WorkspaceStorage.Load(path).Presets.Single().DialogTarget(), "A preset saved before 0.6 goes to its first folder");
});

static void TestPaneLink()
{
    var top = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "fc-link"));
    var (originals, submitted) = (Path.Combine(top, "Originals"), Path.Combine(top, "Submitted"));
    var (left, right) = (Guid.NewGuid(), Guid.NewGuid());
    var link = new PaneLink(left, originals, right, submitted);

    AssertEqual("", PathResolver.RelativeWithin(originals, originals + Path.DirectorySeparatorChar), "The anchor itself");
    AssertEqual(Path.Combine("Month 2", "Invoices"), PathResolver.RelativeWithin(originals, Path.Combine(originals, "Month 2", "Invoices")), "Two steps down");
    AssertEqual<string?>(null, PathResolver.RelativeWithin(originals, originals + "2"), "A folder whose name only starts the same");
    AssertEqual<string?>(null, PathResolver.RelativeWithin(originals, top), "Above the anchor");
    AssertEqual<string?>(null, PathResolver.RelativeWithin(originals, PathResolver.ThisPc), "This PC");
    var drive = Path.GetPathRoot(top)!;
    AssertEqual(Path.GetRelativePath(drive, top), PathResolver.RelativeWithin(drive, top), "Below the root of a drive");

    AssertEqual(Path.Combine(submitted, "Month 2", "Invoices"), link.TargetFor(left, Path.Combine(originals, "Month 2", "Invoices")), "Left leads");
    AssertEqual(Path.Combine(originals, "Month 1"), link.TargetFor(right, Path.Combine(submitted, "Month 1")), "Right leads");
    AssertEqual(submitted, link.TargetFor(left, originals), "Back at the anchor");
    AssertEqual<string?>(null, link.TargetFor(left, top), "Outside the anchor, the other pane stays");
    if (!OperatingSystem.IsLinux())
        AssertEqual(Path.Combine(submitted, "MONTH 3"), link.TargetFor(left, Path.Combine(originals.ToUpperInvariant(), "MONTH 3")), "Capitals or not, on Windows and macOS");
    AssertTrue(link.Has(left) && link.Has(right) && !link.Has(Guid.NewGuid()) && link.Other(left) == right && link.Other(right) == left, "Each knows the other");

    // Nested anchors: following one way never leads back into the other.
    var nested = new PaneLink(left, originals, right, Path.Combine(originals, "Copy"));
    AssertEqual(Path.Combine(originals, "Copy", "Month 1"), nested.TargetFor(left, Path.Combine(originals, "Month 1")), "Into the copy");
    AssertEqual(Path.Combine(originals, "Month 1"), nested.TargetFor(right, Path.Combine(originals, "Copy", "Month 1")), "Out of the copy");
}

static void TestBatchRenameNames()
{
    // One number for each file in the order shown, across folders, with as many digits as # and more when needed.
    var names = Enumerable.Range(1, 101).Select(i => i % 2 == 0 ? $"scan{i}.pdf" : $"scan{i}.jpg").ToList();
    var numbered = BatchRename.Numbered(names, "HD##")!;
    AssertEqual("HD01.jpg", numbered[0], "From 1, the extension of each file kept");
    AssertEqual("HD02.pdf", numbered[1], "Then 2");
    AssertEqual("HD99.jpg", numbered[98], "Two digits as long as they suffice");
    AssertEqual("HD100.pdf", numbered[99], "Then the number widens");
    AssertEqual("01 - Report.txt", BatchRename.Numbered(["a.txt"], "## - Report")![0], "The number may stand anywhere");
    AssertEqual("HD1", BatchRename.Numbered(["noext"], "HD#")![0], "A file without an extension");
    AssertEqual("HD01", BatchRename.Numbered([".gitignore"], "HD##")![0], "A name that starts with its only dot has no extension");
    AssertEqual("HD98.pdf HD99.pdf HD100.pdf", string.Join(" ", BatchRename.Numbered(["a.pdf", "b.pdf", "c.pdf"], "HD##", start: 98)!), "Numbers go on from where an earlier batch ended, with more digits when they need them");
    AssertEqual("Ảnh000.jpg Ảnh001.jpg", string.Join(" ", BatchRename.Numbered(["x.jpg", "y.jpg"], "Ảnh###", start: 0)!), "0 is a start too");
    AssertTrue(BatchRename.Numbered(["a.txt"], "HD##", start: -1) is null, "A start below 0 cannot number");
    AssertTrue(BatchRename.Numbered(names, "HD") is null && BatchRename.PatternProblem("HD") is not null, "A pattern without # cannot number");
    AssertTrue(BatchRename.PatternProblem("A##B##") is not null, "Two rows of # are refused");
    AssertEqual<string?>(null, BatchRename.PatternProblem("HD###"), "One row is fine");

    // Exact text, capitals count, only before the extension.
    var replaced = BatchRename.Replaced(["hd 1.hd", "HD 2.pdf", "xhdx.txt"], "hd", "HD");
    AssertEqual("HD 1.hd,HD 2.pdf,xHDx.txt", string.Join(",", replaced), "Small hd becomes HD; the extension and capitals already there stay");
    AssertEqual("a.b.txt", BatchRename.Replaced(["a.b.txt"], "", "x")[0], "Nothing to find changes nothing");
    AssertEqual("a-b.txt", BatchRename.Replaced(["a.b.txt"], ".", "-")[0], "A dot inside the name is text like any other");
}

static void TestBatchRenamePreview()
{
    var here = Path.Combine(Path.GetTempPath(), "fc-batch", "Here");
    var there = Path.Combine(Path.GetTempPath(), "fc-batch", "There");
    string In(string folder, string name) => Path.Combine(folder, name);
    RenameRow Row(IReadOnlyList<RenameRow> rows, string name) => rows.Single(r => r.OldName == name);

    var paths = new[] { In(here, "a.pdf"), In(here, "b.pdf"), In(there, "a.pdf"), In(here, "same.pdf") };
    var rows = BatchRename.Preview(paths, ["HD01.pdf", "HD02.pdf", "HD01.pdf", "same.pdf"], _ => false);
    AssertTrue(rows.All(r => r.Problem is null), "Two folders may each have an HD01.pdf: " + string.Join(" | ", rows.Select(r => r.Problem)));
    AssertTrue(Row(rows, "same.pdf").Unchanged && !rows[0].Unchanged, "The same name is unchanged");

    rows = BatchRename.Preview([In(here, "a.pdf"), In(here, "b.pdf")], ["x.pdf", "X.pdf"], _ => false);
    if (OperatingSystem.IsWindows())
        AssertTrue(rows.All(r => r.Problem is not null && !r.Taken), "x.pdf and X.pdf are one name in one folder on Windows");
    rows = BatchRename.Preview([In(here, "a.pdf"), In(here, "b.pdf")], ["b.pdf", "b.pdf"], _ => false);
    AssertTrue(Row(rows, "a.pdf").Problem is not null && Row(rows, "b.pdf").Unchanged, "A name that a file of the batch keeps cannot be had");

    // A name that another item has, unless its file is renamed in the same batch.
    var taken = new HashSet<string>(PathResolver.Comparer) { In(here, "c.pdf"), In(here, "b.pdf") };
    rows = BatchRename.Preview([In(here, "a.pdf"), In(here, "b.pdf")], ["b.pdf", "c.pdf"], taken.Contains);
    AssertTrue(Row(rows, "a.pdf").Problem is null, "b.pdf gives its name up");
    AssertTrue(Row(rows, "b.pdf").Taken, "c.pdf is another item's");
    rows = BatchRename.Preview([In(here, "a.pdf"), In(here, "b.pdf")], ["b.pdf", "a.pdf"], taken.Contains);
    AssertTrue(rows.All(r => r.Problem is null), "A swap is fine");
    rows = BatchRename.Preview([In(here, "hd01.pdf")], ["HD01.pdf"], taken.Contains);
    AssertTrue(rows[0].Problem is null && !rows[0].Unchanged, "Capitals alone are a change");

    // Names that Windows refuses or would change.
    foreach (var bad in new[] { ".pdf", "a?.pdf", "a/b.pdf", "trail.", "CON.pdf", "con", "Lpt9.tar.gz", "NUL .txt", "end " })
    {
        rows = BatchRename.Preview([In(here, "a.pdf")], [bad], _ => false);
        AssertTrue(rows[0].Problem is not null, $"'{bad}' is refused");
    }

    foreach (var good in new[] { "CONSOLE.pdf", "COM10.pdf", "a. b.pdf", " lead.pdf" })
    {
        rows = BatchRename.Preview([In(here, "a.pdf")], [good], _ => false);
        AssertTrue(rows[0].Problem is null, $"'{good}' is fine: {rows[0].Problem}");
    }

    AssertTrue(BatchRename.Preview([In(here, "noext")], [""], _ => false)[0].Problem is not null, "An empty name");
}

static void TestBatchRenamePlan()
{
    var dir = Path.Combine(Path.GetTempPath(), "fc-plan");
    string P(string name) => Path.Combine(dir, name);
    string Steps(RenameGroup group) => string.Join(" ", group.Moves.Select(m => $"{Name(m.From)}>{Name(m.To)}"));
    static string Name(string path) => Path.GetFileName(path).StartsWith(".rename_", StringComparison.Ordinal) ? "tmp" : Path.GetFileName(path);

    // a to b, b to c with c free: b goes first.
    var groups = BatchRename.Plan([new(P("a"), P("b")), new(P("b"), P("c")), new(P("x"), P("y"))]);
    AssertEqual(2, groups.Count, "The chain and the lone rename");
    AssertEqual("b>c a>b", Steps(groups[0]), "From the free end");
    AssertEqual("x>y", Steps(groups[1]), "Alone");

    // Given the other way round, the same order.
    groups = BatchRename.Plan([new(P("b"), P("c")), new(P("a"), P("b"))]);
    AssertEqual("b>c a>b", Steps(groups.Single()), "The order given does not matter");

    // a to b, b to a: one gives its name up for a while.
    groups = BatchRename.Plan([new(P("a"), P("b")), new(P("b"), P("a"))]);
    AssertEqual("a>tmp b>a tmp>b", Steps(groups.Single()), "A swap");
    AssertEqual(dir, Path.GetDirectoryName(groups[0].Moves[0].To), "The temporary name is in the same folder");
    groups = BatchRename.Plan([new(P("x"), P("y")), new(P("y"), P("z")), new(P("z"), P("x"))]);
    AssertEqual("x>tmp z>x y>z tmp>y", Steps(groups.Single()), "A cycle of three");
    AssertTrue(groups[0].Moves.All(m => m.Original == m.From || Name(m.From) == "tmp"), "Each step knows its file");

    if (PathResolver.Comparer.Equals("a", "A"))
    {
        groups = BatchRename.Plan([new(P("hd01.pdf"), P("HD01.pdf"))]);
        AssertEqual("hd01.pdf>tmp tmp>HD01.pdf", Steps(groups.Single()), "Capitals alone go through a temporary name");
    }
}

static void TestCaseOnlyRenameFailsBack() => WithTempDirectory(root =>
{
    if (!PathResolver.Comparer.Equals("a", "A"))
        return;

    var file = Path.Combine(root, "report.txt");
    File.WriteAllText(file, "r");
    void Move(string from, string to, bool folder) => File.Move(from, to);
    bool Refused(string from, string to, bool folder, bool alsoBack)
    {
        if (Path.GetFileName(from).StartsWith(".rename_", StringComparison.Ordinal) && (alsoBack || Path.GetFileName(to) == "REPORT.txt"))
            throw new IOException("Refused for the test.");
        Move(from, to, folder);
        return true;
    }

    var ok = FileOperationService.RenameItem(file, "REPORT.txt", out _, out var error, out _, (f, t, d) => Refused(f, t, d, alsoBack: false));
    AssertTrue(!ok && error is not null, "The rename failed");
    AssertEqual("report.txt", Directory.GetFiles(root).Select(Path.GetFileName).Single(), "Back under its own name, no temporary name left");

    ok = FileOperationService.RenameItem(file, "REPORT.txt", out _, out error, out _, (f, t, d) => Refused(f, t, d, alsoBack: true));
    var now = Directory.GetFiles(root).Single();
    AssertTrue(!ok && error!.Contains($"'report.txt' is now at {now}.", StringComparison.Ordinal), "Where it is now is told: " + error);
    File.Move(now, file);

    AssertTrue(FileOperationService.RenameItem(file, "REPORT.txt", out var renamed, out _), "Without a failure it works");
    AssertEqual("REPORT.txt", Path.GetFileName(Directory.GetFiles(root).Single()), "The capitals changed");
});

static async Task WithBatch(Func<string, TestShell, FileActions, Task> body)
{
    var root = Directory.CreateTempSubdirectory("fw_test_").FullName;
    try
    {
        var shell = new TestShell(Path.Combine(root, "bin"));
        await body(root, shell, new FileActions(new UndoHistory(), shell));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static string Contents(string folder) =>
    string.Join(",", Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(f => $"{Path.GetFileName(f)}={File.ReadAllText(f)}"));

static Task TestBatchRenameNeverReplacesAsync() => WithBatch(async (root, shell, files) =>
{
    foreach (var name in new[] { "a", "b", "m", "n" })
        File.WriteAllText(Path.Combine(root, name + ".txt"), name);
    string P(string name) => Path.Combine(root, name);

    // A chain: b goes to c first, then a takes b.
    var report = await files.RenameManyAsync([P("a.txt"), P("b.txt")], ["b.txt", "c.txt"]);
    AssertEqual(null, report.Error, "The chain is renamed");
    AssertEqual("b.txt=a,c.txt=b,m.txt=m,n.txt=n", Contents(root), "Each file under its new name with its own content");
    AssertEqual("Renamed 2 file(s).", report.Message, "Told");

    // o.txt appears after the preview: m is not put over it, n is renamed all the same.
    File.WriteAllText(P("o.txt"), "other");
    report = await files.RenameManyAsync([P("m.txt"), P("n.txt")], ["o.txt", "r.txt"]);
    AssertTrue(report.Error is { } e && e.Contains("m.txt: An item named 'o.txt' already exists.", StringComparison.Ordinal), "The taken name is told: " + report.Error);
    AssertEqual("Renamed 1 of 2 file(s)", report.Message, "One of two");
    AssertEqual("b.txt=a,c.txt=b,m.txt=m,o.txt=other,r.txt=n", Contents(root), "Nothing replaced");

    // It appears even later, between the check and the move: the system refuses, nothing is replaced.
    shell.BeforeMove = (from, to) =>
    {
        if (Path.GetFileName(to) == "s.txt")
            File.WriteAllText(to, "late");
    };
    report = await files.RenameManyAsync([P("m.txt")], ["s.txt"]);
    shell.BeforeMove = null;
    AssertTrue(report.Error is not null, "Refused at the move");
    AssertEqual("late", File.ReadAllText(P("s.txt")), "The late file stays");
    AssertEqual("m", File.ReadAllText(P("m.txt")), "And m with it");

    // A batch that changes nothing adds no step.
    var steps = files.History.Count;
    report = await files.RenameManyAsync([P("m.txt"), P("r.txt")], ["m.txt", "r.txt"]);
    AssertEqual("Every name stays as it is.", report.Message, "Nothing to do");
    AssertEqual(steps, files.History.Count, "No step for it");
    report = await files.RenameManyAsync([P("m.txt"), P("r.txt")], ["x.txt", "x.txt"]);
    AssertTrue(report.Error is not null && File.Exists(P("m.txt")) && File.Exists(P("r.txt")), "A table with two files to one name is refused whole");
    AssertEqual(steps, files.History.Count, "No step for that either");
    AssertTrue(!Directory.EnumerateFiles(root, ".rename_*").Any(), "No temporary name is left");
});

static Task TestBatchRenameSwapFailsWholeAsync() => WithBatch(async (root, shell, files) =>
{
    string P(string name) => Path.Combine(root, name);
    foreach (var name in new[] { "a", "b", "d" })
        File.WriteAllText(P(name + ".txt"), name.ToUpperInvariant());

    // b is refused right after a took its temporary name.
    shell.FailMove = (from, to) => from == P("b.txt");
    var report = await files.RenameManyAsync([P("a.txt"), P("b.txt"), P("d.txt")], ["b.txt", "a.txt", "e.txt"]);
    shell.FailMove = null;
    AssertTrue(shell.Moves.Any(m => m.From == P("a.txt") && Path.GetFileName(m.To).StartsWith(".rename_", StringComparison.Ordinal)), "a went to its temporary name first");
    AssertEqual("a.txt=A,b.txt=B,e.txt=D", Contents(root), "a and b keep their names and contents, d is now e");
    AssertTrue(!Directory.EnumerateFiles(root, ".rename_*").Any(), "No temporary name is left");
    AssertTrue(report.Error is { } e && e.Contains("a.txt, b.txt: Refused for the test: b.txt", StringComparison.Ordinal), "The pair is told: " + report.Error);
    AssertEqual("Renamed 1 of 3 file(s)", report.Message, "One of three");

    var step = files.History.Latest as RenamedManyStep;
    AssertEqual(1, step?.Items.Count, "The step holds only what was renamed");
    AssertEqual("Rename of 1 item", step!.Description, "Named");
    report = await files.UndoAsync(0);
    AssertEqual(null, report.Error, "Taken back");
    AssertEqual("a.txt=A,b.txt=B,d.txt=D", Contents(root), "e is d again");
    AssertEqual(0, files.History.Count, "In one step");

    // Without the failure the swap works, and one Ctrl+Z swaps them back.
    report = await files.RenameManyAsync([P("a.txt"), P("b.txt"), P("d.txt")], ["b.txt", "a.txt", "e.txt"]);
    AssertEqual(null, report.Error, "Swapped");
    AssertEqual("a.txt=B,b.txt=A,e.txt=D", Contents(root), "Each content under the other name");
    report = await files.UndoAsync(0);
    AssertEqual(null, report.Error, "Taken back");
    AssertEqual("a.txt=A,b.txt=B,d.txt=D", Contents(root), "As before");

    // A failure while putting back is told by where the file is now.
    shell.FailMove = (from, to) => from == P("b.txt") || Path.GetFileName(from).StartsWith(".rename_", StringComparison.Ordinal);
    report = await files.RenameManyAsync([P("a.txt"), P("b.txt")], ["b.txt", "a.txt"]);
    shell.FailMove = null;
    var stranded = Directory.EnumerateFiles(root, ".rename_*").Single();
    AssertTrue(report.Error!.Contains($"'a.txt' is now at {stranded}.", StringComparison.Ordinal), "Where a is now: " + report.Error);
    var after = files.History.Latest as RenamedManyStep;
    AssertEqual(stranded, after?.Items.Single().To, "Ctrl+Z knows where it is");
    report = await files.UndoAsync(0);
    AssertEqual(null, report.Error, "And brings it back");
    AssertEqual("a.txt=A,b.txt=B,d.txt=D", Contents(root), "Nothing lost");
});

static Task TestBatchRenameUndoLeavesNewFilesAsync() => WithBatch(async (root, shell, files) =>
{
    string P(string name) => Path.Combine(root, name);
    foreach (var name in new[] { "x", "p" })
        File.WriteAllText(P(name + ".txt"), name);
    var report = await files.RenameManyAsync([P("x.txt"), P("p.txt")], ["y.txt", "q.txt"]);
    AssertEqual(null, report.Error, "Renamed");

    // Another program makes a new x.txt meanwhile.
    File.WriteAllText(P("x.txt"), "new");
    report = await files.UndoAsync(0);
    AssertTrue(report.Error is { } e && e.Contains("y.txt could not go back: An item named 'x.txt' already exists.", StringComparison.Ordinal), "Told: " + report.Error);
    AssertEqual("p.txt=p,x.txt=new,y.txt=x", Contents(root), "The new file stays; the rest went back");
});

static Task TestBatchRenameNamesUsersAsync() => WithBatch(async (root, shell, files) =>
{
    if (!OperatingSystem.IsWindows())
        return;

    string P(string name) => Path.Combine(root, name);
    foreach (var name in new[] { "a", "b", "d" })
        File.WriteAllText(P(name + ".txt"), name);
    shell.Users = [new(4242, "notepad.exe", [P("b.txt")])];
    FileReport report;
    using (new FileStream(P("b.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        report = await files.RenameManyAsync([P("a.txt"), P("b.txt"), P("d.txt")], ["b.txt", "a.txt", "e.txt"]);
    AssertTrue(report.Error is { } e && e.Contains("\nUsed by notepad.exe (4242).", StringComparison.Ordinal), "The program is named: " + report.Error);
    AssertEqual(1, shell.AskedWhoUses, "Asked once, for the file in use");
    AssertEqual("a.txt=a,b.txt=b,e.txt=d", Contents(root), "The pair stays as it was, d is renamed");
    AssertTrue(!Directory.EnumerateFiles(root, ".rename_*").Any(), "No temporary name is left");
});

static void TestFolderTree()
{
    var root = Path.Combine(Path.GetTempPath(), "foldcall-tree-" + Guid.NewGuid().ToString("N"));
    try
    {
        string P(params string[] parts) => Path.Combine([root, .. parts]);
        foreach (var dir in new[] { P("Ho so", "Khach 10"), P("Ho so", "Khach 2"), P("Ho so", "Khach A"), P("Ho so", ".an") })
            Directory.CreateDirectory(dir);
        File.WriteAllText(P("Ho so", "not a folder.txt"), "");
        new DirectoryInfo(P("Ho so", ".an")).Attributes |= FileAttributes.Hidden;

        // Visited: the nearest behind first, then ahead, each once, without where the pane is now.
        var visited = FolderTree.Visited([P("Ho so"), P("Ho so", "Khach A"), P("Ho so")], [P("Ho so", "Khach 2"), P("Ho so", "Khach A")], P("Ho so", "Khach A"));
        AssertEqual($"{P("Ho so")}|{P("Ho so", "Khach 2")}", string.Join("|", visited), "Each folder once, nearest first, not the one it is in");
        AssertEqual(FolderTree.VisitedShown, FolderTree.Visited(Enumerable.Range(0, 40).Select(i => P($"f{i}")), [], root).Count, "Only so many are listed");

        AssertEqual(P("Ho so"), FolderTree.RootFor(P("Ho so", "Khach A")), "The tree starts above, so the folders beside show at once");
        var (folders, error) = FolderTree.Subfolders(P("Ho so"), showHidden: false);
        AssertEqual(null, error, "A folder that is there is read");
        AssertEqual("Khach 2|Khach 10|Khach A", string.Join("|", folders.Select(PathResolver.NameOf)), "Folders only, by the order of names, hidden ones left out");
        AssertTrue(FolderTree.Subfolders(P("Ho so"), showHidden: true).Folders.Any(f => PathResolver.NameOf(f) == ".an"), "Hidden ones when they are shown");
        var missing = FolderTree.Subfolders(P("gone"), showHidden: false);
        AssertTrue(missing.Folders.Count == 0 && missing.Error is { Length: > 0 }, "A folder that cannot be read says why: " + missing.Error);
        if (OperatingSystem.IsWindows())
            AssertTrue(FolderTree.Subfolders(PathResolver.ThisPc, showHidden: false).Folders.Count > 0, "This PC lists its drives");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void TestNameOrder()
{
    var before = System.Globalization.CultureInfo.CurrentCulture;
    try
    {
        foreach (var culture in new[] { "vi-VN", "en-US" })
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            FileEntry File(string name) => new(Path.Combine("C:", name), name, IsDirectory: false, 0, DateTime.MinValue, "File", string.Empty);
            string Sorted(bool ascending, params string[] names) =>
                string.Join(" ", FileOperationService.FilterAndSort(names.Select(File), null, SortField.Name, ascending).Select(e => e.Name));

            AssertEqual("scan1 scan2 Scan3 scan10", Sorted(true, "scan10", "Scan3", "scan1", "scan2"), $"By the value of the number ({culture})");
            AssertEqual("scan10 Scan3 scan2 scan1", Sorted(false, "scan10", "Scan3", "scan1", "scan2"), $"And the other way round ({culture})");
            AssertEqual("a1b2 a1b10 v1.9 v1.10", Sorted(true, "v1.10", "a1b10", "v1.9", "a1b2"), $"Every number in a name counts ({culture})");
            AssertEqual("Ảnh 2 anh 3 ảnh 10", Sorted(true, "ảnh 10", "anh 3", "Ảnh 2"), $"Accents and capitals do not move a number ({culture})");
            var once = Sorted(true, "scan1", "scan01", "scan001", "Scan1");
            AssertEqual(once, Sorted(true, "Scan1", "scan001", "scan1", "scan01"), $"Names that read the same keep one order ({culture})");
            AssertEqual("scan001 scan01 Scan1 scan1", once, $"which is by their characters ({culture})");
        }
    }
    finally
    {
        System.Globalization.CultureInfo.CurrentCulture = before;
    }
}

static async Task TestTransferReportAsync()
{
    var root = Path.Combine(Path.GetTempPath(), "foldcall-report-" + Guid.NewGuid().ToString("N"));
    try
    {
        string P(params string[] parts) => Path.Combine([root, .. parts]);
        foreach (var dir in new[] { P("from", "Big"), P("to"), P("bin") })
            Directory.CreateDirectory(dir);
        var (a, b, c, big) = (P("from", "a.txt"), P("from", "b.txt"), P("from", "c.txt"), P("from", "Big"));
        foreach (var file in new[] { a, b, c, P("from", "Big", "inside.txt") })
            File.WriteAllText(file, file);
        var shell = new TestShell(P("bin"));
        var files = new FileActions(new UndoHistory(), shell);

        var report = await files.TransferAsync([a], P("to"), move: false, " to 2 (to)", 0);
        AssertEqual("Copied 1 item(s) to 2 (to).", report.Message, "All of it arrived: the line stays as it was");

        // Windows gave the copy another name: the line says which.
        shell.RenameTo = "a (2).txt";
        report = await files.TransferAsync([a], P("to"), move: false, "", 0);
        AssertEqual("Copied 1 item(s). 'a.txt' is named 'a (2).txt' there.", report.Message, "The name it got where its own was taken");
        shell.RenameTo = null;

        // The work was stopped inside the folder: the folder is there, but only in part, and is not counted as arrived.
        shell.Partly[big] = MissedReason.Stopped;
        shell.Miss[b] = MissedReason.Skipped;
        shell.Miss[c] = MissedReason.Stopped;
        report = await files.TransferAsync([big, b, c], P("to"), move: false, "", 0);
        AssertEqual("Copied 0 of 3 item(s): 1 only in part, 1 skipped, 1 stopped", report.Message, "Each source is counted by what became of it");
        AssertTrue(report.Error?.Contains($"Only part of 'Big' is at {P("to", "Big")}.", StringComparison.Ordinal) == true, "The folder there in part is named with where it is: " + report.Error);
        AssertTrue(report.Error?.Contains("b.txt", StringComparison.Ordinal) == false, "What the user skipped is not told as a problem");
        AssertEqual(P("to", "Big"), string.Join("|", report.Arrived ?? []), "The folder is there all the same, to be chosen");
        AssertEqual("Copy of 1 item", files.History.Latest?.Description, "and Ctrl+Z takes it back, as the copy made it");
        await files.UndoAsync(0);
        AssertTrue(!Directory.Exists(P("to", "Big")), "Ctrl+Z took the folder back");
        shell.Partly.Clear();
        shell.Miss.Clear();

        // A folder that goes into one of its name that was there arrived, is chosen there, and Ctrl+Z says it cannot take it.
        Directory.CreateDirectory(P("to", "Big"));
        File.WriteAllText(P("to", "Big", "old.txt"), "was there");
        shell.Merge.Add(big);
        var latest = files.History.Latest;
        report = await files.TransferAsync([big], P("to"), move: false, "", 0);
        AssertEqual("Copied 1 item(s). 'Big' went into the folder of that name there. Ctrl+Z cannot take this back.", report.Message, "A merge is no failure, and Ctrl+Z is not taken for it");
        AssertEqual(null, report.Error, "and has no problem");
        AssertEqual(P("to", "Big"), string.Join("|", report.Arrived ?? []), "The folder is chosen");
        AssertTrue(ReferenceEquals(latest, files.History.Latest), "No step: Ctrl+Z would take the old folder too");
        // Merged and new together: Ctrl+Z holds only the new one, and says so.
        report = await files.TransferAsync([big, a], P("to"), move: false, "", 0);
        AssertTrue(report.Message.EndsWith("Ctrl+Z can take back 1 of the 2 item(s).", StringComparison.Ordinal), "Only part is taken back: " + report.Message);
        await files.UndoAsync(0);
        AssertEqual("was there", File.ReadAllText(P("to", "Big", "old.txt")), "What was in the folder is never touched");
        AssertTrue(File.Exists(P("to", "Big", "inside.txt")), "nor what went into it");
        shell.Merge.Clear();
        Directory.Delete(P("to", "Big"), recursive: true);

        // A source that failed, one that is gone, and a folder refused before the copy are told apart.
        shell.Miss[b] = MissedReason.Failed;
        File.Delete(c);
        report = await files.TransferAsync([a, b, c, P("from")], P("from", "Big"), move: true, "", 0);
        AssertEqual("Moved 1 of 4 item(s): 1 failed, 1 no longer there, 1 refused", report.Message, "A title for the problems below it");
        AssertTrue(report.Error?.Contains("b.txt: It did not arrive.", StringComparison.Ordinal) == true, "What failed is named: " + report.Error);
        AssertTrue(report.Error?.Contains("c.txt: It is no longer there.", StringComparison.Ordinal) == true, "and what is gone: " + report.Error);
        AssertTrue(report.Error?.Contains("cannot go into itself", StringComparison.Ordinal) == true, "and why the folder was refused");
        AssertTrue(File.Exists(P("from", "Big", "a.txt")), "What could go went");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static async Task TestMoveIntoNewFolderAsync()
{
    var root = Path.Combine(Path.GetTempPath(), "foldcall-into-" + Guid.NewGuid().ToString("N"));
    try
    {
        string P(params string[] parts) => Path.Combine([root, .. parts]);
        foreach (var dir in new[] { P("here", "sub"), P("other"), P("bin") })
            Directory.CreateDirectory(dir);
        var (a, b, sub) = (P("here", "a.txt"), P("here", "b.txt"), P("here", "sub"));
        foreach (var file in new[] { a, b, P("here", "sub", "in.txt"), P("other", "o.txt") })
            File.WriteAllText(file, file);
        var shell = new TestShell(P("bin"));
        var files = new FileActions(new UndoHistory(), shell);
        string Names(string dir) => string.Join("|", Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        // Refused before anything is made.
        var report = await files.MoveIntoNewFolderAsync([a, P("other", "o.txt")], "Mixed", 0);
        AssertTrue(report.Error?.Contains("different folders", StringComparison.Ordinal) == true, "Items of two folders are refused");
        report = await files.MoveIntoNewFolderAsync([a], "b.txt", 0);
        AssertEqual("An item named 'b.txt' already exists.", report.Error, "A taken name is refused");
        report = await files.MoveIntoNewFolderAsync([a], "Trip.", 0);
        AssertEqual("A name cannot end in a dot or a space.", report.Error, "A name Windows would change is refused");
        report = await files.MoveIntoNewFolderAsync([a], "  ", 0);
        AssertEqual("The folder needs a name.", report.Error, "An empty name is refused");
        AssertEqual("a.txt|b.txt|sub", Names(P("here")), "Nothing was made or moved");
        AssertEqual(0, files.History.Count, "and Ctrl+Z has nothing");

        // Files and a folder go in, and the new folder is chosen.
        report = await files.MoveIntoNewFolderAsync([a, b, sub], " Trip ", 0);
        AssertEqual(null, report.Error, "It worked: " + report.Error);
        AssertEqual("Moved 3 item(s) into 'Trip'.", report.Message, "The line");
        AssertEqual(P("here", "Trip"), report.Select, "The new folder is chosen");
        AssertEqual("Trip", Names(P("here")), "Only the new folder is left here");
        AssertEqual("a.txt|b.txt|sub", Names(P("here", "Trip")), "with all of it inside");
        AssertEqual("New folder 'Trip' with 3 items", files.History.Latest?.Description, "One step for Ctrl+Z");

        // Ctrl+Z: everything goes home and the empty folder goes.
        report = await files.UndoAsync(0);
        AssertEqual(null, report.Error, "The undo worked: " + report.Error);
        AssertEqual("a.txt|b.txt|sub", Names(P("here")), "Home again, and the folder is gone");

        // Something comes into the folder meanwhile: Ctrl+Z moves home only what it moved and leaves the folder with that.
        await files.MoveIntoNewFolderAsync([a, b], "Trip", 0);
        File.WriteAllText(P("here", "Trip", "later.txt"), "not ours");
        report = await files.UndoAsync(0);
        AssertEqual($"Kept folder '{P("here", "Trip")}': it is not empty, or its identity could not be verified.", report.Error, "The folder stays, and says why");
        AssertEqual("Trip|a.txt|b.txt|sub", Names(P("here")), "The files are home");
        AssertEqual("later.txt", Names(P("here", "Trip")), "What came later is kept");
        Directory.Delete(P("here", "Trip"), recursive: true);

        // One of them does not go: the rest does, and Ctrl+Z takes back only that.
        shell.Miss[b] = MissedReason.Failed;
        report = await files.MoveIntoNewFolderAsync([a, b], "Half", 0);
        AssertEqual("Moved 1 of 2 item(s) into 'Half': 1 failed", report.Message, "Counted with why");
        AssertEqual("a.txt", Names(P("here", "Half")), "What could go went");
        await files.UndoAsync(0);
        AssertEqual("a.txt|b.txt|sub", Names(P("here")), "and came back, and the folder went");

        // Nothing goes: the folder goes again and Ctrl+Z gets no step.
        shell.Miss[a] = MissedReason.Skipped;
        var latest = files.History.Latest;
        report = await files.MoveIntoNewFolderAsync([a, b], "None", 0);
        AssertEqual("a.txt|b.txt|sub", Names(P("here")), "No folder is left behind");
        AssertTrue(ReferenceEquals(latest, files.History.Latest), "and there is no step");
        AssertEqual(null, report.Select, "Nothing is chosen");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static async Task TestUndoKeepsWhatChangedLaterAsync()
{
    var root = Directory.CreateTempSubdirectory("foldcall-undo-later-").FullName;
    try
    {
        string P(params string[] parts) => Path.Combine([root, .. parts]);
        foreach (var dir in new[] { P("from", "A", "sub"), P("to"), P("bin") })
            Directory.CreateDirectory(dir);
        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var file in new[] { P("from", "A", "a.txt"), P("from", "A", "c.txt"), P("from", "A", "sub", "b.txt"), P("from", "f.txt") })
        {
            File.WriteAllText(file, Path.GetFileName(file));
            File.SetLastWriteTimeUtc(file, old);
        }

        var files = new FileActions(new UndoHistory(), new TestShell(P("bin")));
        string Bin() => string.Join("|", Directory.EnumerateFileSystemEntries(P("bin")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        void EmptyBin()
        {
            Directory.Delete(P("bin"), recursive: true);
            Directory.CreateDirectory(P("bin"));
        }

        // Nothing changed since the copy: recycle the verified files individually and remove empty folders.
        await files.TransferAsync([P("from", "A")], P("to"), move: false, "", 0);
        var report = await files.UndoAsync(0);
        AssertEqual(null, report.Error, "A copy as it was made is taken back: " + report.Error);
        AssertTrue(!Directory.Exists(P("to", "A")) && Bin() == "a.txt|b.txt|c.txt", "Verified files go to the bin and empty folders are removed");
        EmptyBin();

        // Another program adds a file, changes one and puts another in the place of a third: those stay, the rest goes.
        await files.TransferAsync([P("from", "A")], P("to"), move: false, "", 0);
        File.WriteAllText(P("to", "A", "later.txt"), "came later");
        File.AppendAllText(P("to", "A", "sub", "b.txt"), " and changed");
        File.Delete(P("to", "A", "c.txt"));
        File.WriteAllText(P("to", "A", "c.txt"), "another file in its place");
        File.SetLastWriteTimeUtc(P("to", "A", "c.txt"), old);
        report = await files.UndoAsync(0);
        AssertEqual("Kept: 3 items, as added, changed or replaced after this step, or not readable.", report.Error, "What stays is told");
        AssertEqual("came later", File.ReadAllText(P("to", "A", "later.txt")), "What came later stays");
        AssertEqual("b.txt and changed", File.ReadAllText(P("to", "A", "sub", "b.txt")), "What was changed stays");
        AssertEqual("another file in its place", File.ReadAllText(P("to", "A", "c.txt")), "What was put in the place of a copy stays");
        AssertTrue(!File.Exists(P("to", "A", "a.txt")) && Bin() == "a.txt", "Only the file still as it was copied went to the bin: " + Bin());
        Directory.Delete(P("to", "A"), recursive: true);
        EmptyBin();

        // A copied file written to since stays.
        await files.TransferAsync([P("from", "f.txt")], P("to"), move: false, "", 0);
        File.AppendAllText(P("to", "f.txt"), " edited");
        report = await files.UndoAsync(0);
        AssertTrue(report.Error?.StartsWith("Kept: 1 item", StringComparison.Ordinal) == true, "A changed copy is kept: " + report.Error);
        AssertEqual("f.txt edited", File.ReadAllText(P("to", "f.txt")), "with what was written");
        AssertEqual("", Bin(), "and nothing went to the bin");
        File.Delete(P("to", "f.txt"));

        // A new folder goes only while it is empty.
        var made = (await files.CreateFolderAsync(P("to")))!.Select!;
        report = await files.UndoAsync(0);
        AssertTrue(report.Error is null && !Directory.Exists(made), "An empty new folder is taken back");
        EmptyBin();
        made = (await files.CreateFolderAsync(P("to")))!.Select!;
        File.WriteAllText(Path.Combine(made, "saved.txt"), "saved by another program");
        report = await files.UndoAsync(0);
        AssertTrue(report.Error?.StartsWith("Kept: 1 item", StringComparison.Ordinal) == true, "A new folder with something in it is kept: " + report.Error);
        AssertEqual("saved by another program", File.ReadAllText(Path.Combine(made, "saved.txt")), "with what is in it");
        AssertEqual("", Bin(), "and nothing went to the bin");

        // A new file changed since stays.
        await files.CreateFileAsync(P("to"), "note.txt", "first"u8.ToArray());
        File.AppendAllText(P("to", "note.txt"), " and more");
        report = await files.UndoAsync(0);
        AssertTrue(report.Error is not null && File.ReadAllText(P("to", "note.txt")) == "first and more", "A new file written to since is kept");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static void TestStartupPlace()
{
    var root = Directory.CreateTempSubdirectory("foldcall-place-").FullName;
    try
    {
        var file = Path.Combine(root, "Report 2026.pdf");
        File.WriteAllText(file, "x");
        AssertEqual((root, (string?)null), StartupArgs.Place(root), "A folder opens as it is");
        AssertEqual((root, file), StartupArgs.Place(file), "A file opens its folder and is chosen");
        AssertEqual(((string?)null, (string?)null), StartupArgs.Place(Path.Combine(root, "gone.txt")), "A path that is not there opens nothing of its own");
        AssertEqual(((string?)null, (string?)null), StartupArgs.Place(null), "Nothing given, nothing to open");
        AssertEqual((PathResolver.ThisPc, (string?)null), StartupArgs.Place(PathResolver.ThisPc), "This PC opens as it is");
        var parsed = StartupArgs.Parse(["--tray", $"\"{file}\""]);
        AssertEqual(file, parsed.TargetDirectory, "A file given with quotes, as Everything passes it, reaches the place as it is");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static void TestWinMerge()
{
    var root = Directory.CreateTempSubdirectory("foldcall-winmerge-").FullName;
    try
    {
        var program = Path.Combine(root, "WinMerge", "WinMergeU.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        AssertEqual(null, WinMerge.Locate([null, "", "WinMergeU.exe", Path.Combine(root, "gone", "WinMergeU.exe")]), "Not there, not registered or not a full path: none");
        AssertEqual(program, WinMerge.Locate([null, $"\"{program}\"", Path.Combine(root, "other.exe")]), "A registered path in quotes is found");
        AssertEqual("/u|/r|C:\\a b|D:\\c", string.Join("|", WinMerge.Arguments("C:\\a b", "D:\\c", folders: true)), "Folders, with what is below them");
        AssertEqual("/u|C:\\a.txt|D:\\a.txt", string.Join("|", WinMerge.Arguments("C:\\a.txt", "D:\\a.txt", folders: false)), "Two files");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task TestCreateFileAsync()
{
    var root = Directory.CreateTempSubdirectory("foldcall-newfile-").FullName;
    try
    {
        var bin = Directory.CreateDirectory(Path.Combine(root, "bin")).FullName;
        var here = Directory.CreateDirectory(Path.Combine(root, "here")).FullName;
        var files = new FileActions(new UndoHistory(), new TestShell(bin));

        AssertEqual("Pasted text.txt", FileActions.FreeName(here, "Pasted text", ".txt"), "A free name as it is");
        File.WriteAllText(Path.Combine(here, "Pasted text.txt"), "was there");
        AssertEqual("Pasted text (2).txt", FileActions.FreeName(here, "Pasted text", ".txt"), "A taken one gets a number");
        AssertEqual("Notes.txt", FileActions.FileName(" Notes ", ".txt", only: false), "Text without an extension gets .txt");
        AssertEqual("Notes.md", FileActions.FileName("Notes.md", ".txt", only: false), "Text may keep another extension");
        AssertEqual("Shot.jpg.png", FileActions.FileName("Shot.jpg", ".png", only: true), "A picture is PNG, whatever was typed");
        AssertEqual("Shot.PNG", FileActions.FileName("Shot.PNG", ".png", only: true), "in any capitals");

        var report = await files.CreateFileAsync(here, "Pasted text.txt", "new"u8.ToArray());
        AssertEqual("An item named 'Pasted text.txt' already exists.", report.Error, "A taken name is refused");
        AssertEqual("was there", File.ReadAllText(Path.Combine(here, "Pasted text.txt")), "and the file there is not touched");
        report = await files.CreateFileAsync(here, "Bad.", "x"u8.ToArray());
        AssertEqual("A name cannot end in a dot or a space.", report.Error, "A name Windows would change is refused");
        AssertEqual(0, files.History.Count, "Nothing to take back yet");

        report = await files.CreateFileAsync(here, "Ghi chú.txt", "Xin chào\r\n"u8.ToArray());
        var made = Path.Combine(here, "Ghi chú.txt");
        AssertEqual(made, report.Select, "The new file is chosen");
        AssertEqual("Xin chào\r\n", File.ReadAllText(made), "The text as it was, in UTF-8");
        AssertEqual("New file 'Ghi chú.txt'", files.History.Latest?.Description, "One step for Ctrl+Z");
        await files.UndoAsync(0);
        AssertTrue(!File.Exists(made), "Ctrl+Z takes the new file away");
        AssertTrue(File.Exists(Path.Combine(here, "Pasted text.txt")), "and nothing else");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task TestFileCollectionAsync()
{
    var root = Path.Combine(Path.GetTempPath(), "foldcall-collection-" + Guid.NewGuid().ToString("N"));
    try
    {
        string P(params string[] parts) => Path.Combine([root, .. parts]);
        foreach (var dir in new[] { P("one"), P("found", "A"), P("found", "B"), P("compared"), P("to"), P("bin") })
            Directory.CreateDirectory(dir);
        var contract = P("one", "Contract.pdf");
        var (invoiceA, invoiceB) = (P("found", "A", "Invoice.pdf"), P("found", "B", "Invoice.pdf"));
        var minutes = P("compared", "Minutes.txt");
        foreach (var file in new[] { contract, invoiceA, invoiceB, minutes })
            File.WriteAllText(file, file);
        var to = P("to");
        File.WriteAllText(P("to", "Kept.txt"), "was there");

        var collection = new FileCollection();
        var changes = 0;
        collection.Changed += () => changes++;
        AssertEqual(2, collection.Add([contract, invoiceA]), "Two files from two places");
        AssertEqual(1, collection.Add([invoiceA, invoiceB]), "A file that is in it already is not added again");
        AssertEqual(1, collection.Add([minutes]), "A file found by comparing");
        AssertEqual(4, collection.Count, "Four lines are four files");
        AssertEqual(3, changes, "Told each time it changed");
        AssertTrue(collection.Remove(minutes) && File.Exists(minutes), "Taking a line out leaves the file where it is");
        collection.Add([minutes]);
        AssertEqual($"{contract}|{invoiceA}|{invoiceB}|{minutes}", string.Join("|", collection.Files.Select(f => f.Path)), "In the order they were added");

        var shell = new TestShell(P("bin"));
        var files = new FileActions(new UndoHistory(), shell);
        File.Delete(minutes);
        shell.Miss[invoiceB] = MissedReason.Skipped;
        var (report, outcomes) = await files.CopyCollectedAsync(collection.Files.Select(f => f.Path).ToList(), to, 0);
        AssertEqual("Copied 2 of 4 file(s) into 'to'", report.Message, "The status counts what arrived");
        AssertTrue(report.Error is not null, "and says that not all of it did");
        AssertEqual(4, outcomes.Count, "One outcome for each file");
        AssertEqual(true, shell.KeptBoth, "A taken name never brings a question, and nothing is replaced");
        AssertEqual(P("to", "Contract.pdf"), outcomes[0].To, "Where the contract arrived");
        AssertEqual(P("to", "Invoice.pdf"), outcomes[1].To, "Where the first invoice arrived");
        AssertEqual(MissedReason.Skipped, outcomes[2].Reason, "The skipped invoice is told as skipped");
        AssertEqual(MissedReason.Gone, outcomes[3].Reason, "The deleted file is told as no longer there");
        AssertEqual("was there", File.ReadAllText(P("to", "Kept.txt")), "Nothing in the target was touched");

        collection.Settle(outcomes);
        AssertEqual($"{invoiceB}|{minutes}", string.Join("|", collection.Files.Select(f => f.Path)), "What arrived leaves, what did not stays");
        AssertEqual("You skipped it.", collection.Files[0].Problem, "with why");
        AssertEqual("It is no longer there.", collection.Files[1].Problem, "for each");
        AssertTrue(File.Exists(contract) && File.Exists(invoiceA), "The files themselves stay where they were");

        AssertEqual("Copy of 2 items", files.History.Latest?.Description, "The copy is one step for Ctrl+Z");
        await files.UndoAsync(0);
        AssertEqual("Kept.txt", string.Join("|", Directory.GetFiles(to).Select(Path.GetFileName).Order()), "Ctrl+Z takes back exactly the two copies");

        // Copying again tries only what is left; the name of the invoice that arrived first is taken, and nothing is replaced.
        File.Copy(invoiceA, P("to", "Invoice.pdf"));
        File.WriteAllText(minutes, "back");
        shell.Miss.Clear();
        // Stopped before the deleted file came back to it: it stays to be tried again.
        shell.Miss[minutes] = MissedReason.Stopped;
        (_, outcomes) = await files.CopyCollectedAsync(collection.Files.Select(f => f.Path).ToList(), to, 0);
        collection.Settle(outcomes);
        AssertEqual(minutes, string.Join("|", collection.Files.Select(f => f.Path)), "What was stopped before stays, what arrived leaves");
        AssertEqual("The copy was stopped before it.", collection.Files[0].Problem, "with why");
        AssertEqual("Copy of 1 item", files.History.Latest?.Description, "Ctrl+Z holds only what this copy made");
        shell.Miss.Clear();
        collection.Add([invoiceB]);
        File.Delete(outcomes[0].To!);
        (report, outcomes) = await files.CopyCollectedAsync(collection.Files.Select(f => f.Path).ToList(), to, 0);
        AssertEqual(null, report.Error, "The rest arrives");
        AssertEqual(2, outcomes.Count, "Only what was left is copied");
        AssertTrue(outcomes[1].To is { } second && !PathResolver.Comparer.Equals(second, P("to", "Invoice.pdf")), "The second invoice keeps the first: " + outcomes[1].To);
        AssertEqual(invoiceA, File.ReadAllText(P("to", "Invoice.pdf")), "The first invoice is not replaced");
        collection.Settle(outcomes);
        AssertEqual(0, collection.Count, "Nothing is left in the collection");
        AssertTrue(!File.Exists(P("to", "Contract - Copy.pdf")), "The contract was not copied twice");

        // Two files of one name in one copy both arrive, under different names.
        Directory.Delete(to, recursive: true);
        Directory.CreateDirectory(to);
        (_, outcomes) = await files.CopyCollectedAsync([invoiceA, invoiceB], to, 0);
        AssertTrue(outcomes.All(o => o.Arrived) && !PathResolver.Comparer.Equals(outcomes[0].To, outcomes[1].To), "Each invoice has its own file");

        (report, _) = await files.CopyCollectedAsync([contract], PathResolver.ThisPc, 0);
        AssertTrue(report.Error is not null, "Nothing goes into This PC");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

sealed class TestShell(string bin) : IFileShell
{
    public Func<string, string?>? CaptureIdentity => OperatingSystem.IsWindows() ? UndoIdentity.Capture : null;
    /// <summary>What WhoUsesAsync answers, and how often it was asked.</summary>
    public IReadOnlyList<ItemUser> Users { get; set; } = [];
    public int AskedWhoUses { get; private set; }

    public Task<IReadOnlyList<ItemUser>> WhoUsesAsync(string path)
    {
        AskedWhoUses++;
        return Task.FromResult(Users);
    }

    private readonly PlainFileShell _plain = new(paths =>
    {
        foreach (var path in paths)
        {
            var to = Path.Combine(bin, Path.GetFileName(path));
            if (Directory.Exists(path))
                Directory.Move(path, to);
            else
                File.Move(path, to, overwrite: true);
        }
        return null;
    });

    /// <summary>Done in the middle of the copy, as another program would.</summary>
    public Action<string>? Meanwhile { get; set; }

    /// <summary>A name that Windows gives the copy instead, as with "Keep both".</summary>
    public string? RenameTo { get; set; }

    /// <summary>Sources that do not arrive, as when the user skips one or stops the copy before it: not copied, and told so.</summary>
    public Dictionary<string, MissedReason> Miss { get; } = new(PathResolver.Comparer);

    public bool CanRestore => false;

    /// <summary>Whether the last transfer was asked to keep both when a name is taken.</summary>
    public bool? KeptBoth { get; private set; }

    public async Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner, bool keepBoth = false)
    {
        Meanwhile?.Invoke(target);
        KeptBoth = keepBoth;
        if (Merge.Count > 0)
        {
            var merged = new List<TransferredItem>();
            foreach (var source in sources.Where(Merge.Contains))
            {
                var into = Path.Combine(target, Path.GetFileName(source));
                foreach (var file in Directory.EnumerateFiles(source))
                    File.Copy(file, Path.Combine(into, Path.GetFileName(file)), overwrite: true);
                merged.Add(new TransferredItem(source, into, Merged: true));
            }

            var (rest, problems, _) = await _plain.TransferAsync(sources.Where(s => !Merge.Contains(s)).ToList(), target, move, owner);
            return ([.. merged, .. rest], problems, []);
        }

        if (RenameTo is { } name)
        {
            File.Copy(sources[0], Path.Combine(target, name));
            return ([new TransferredItem(sources[0], Path.Combine(target, name))], [], []);
        }

        if (Miss.Count > 0 || Partly.Count > 0)
        {
            var (done, errors, _) = await _plain.TransferAsync(sources.Where(s => !Miss.ContainsKey(s)).ToList(), target, move, owner);
            var missed = sources.Where(Miss.ContainsKey).Select(s => new MissedItem(s, Miss[s]))
                .Concat(sources.Where(Partly.ContainsKey).Select(s => new MissedItem(s, Partly[s])))
                .ToList();
            return (done, errors, missed);
        }

        return await _plain.TransferAsync(sources, target, move, owner);
    }

    /// <summary>Folders that go into a folder of their name that is there, as Windows merges them: told as merged.</summary>
    public HashSet<string> Merge { get; } = new(PathResolver.Comparer);

    /// <summary>Folders that arrive only in part, as when the work is stopped inside them: copied, and told as missed too.</summary>
    public Dictionary<string, MissedReason> Partly { get; } = new(PathResolver.Comparer);

    /// <summary>Refuses the moves it says yes to, as Windows refuses a file in use.</summary>
    public Func<string, string, bool>? FailMove { get; set; }

    /// <summary>Done just before a move, as another program would.</summary>
    public Action<string, string>? BeforeMove { get; set; }

    public List<(string From, string To)> Moves { get; } = [];

    public void MoveFile(string from, string to)
    {
        BeforeMove?.Invoke(from, to);
        if (FailMove?.Invoke(from, to) == true)
            throw new IOException($"Refused for the test: {Path.GetFileName(from)}");
        File.Move(from, to, overwrite: false);
        Moves.Add((from, to));
    }

    public Task<string?> MoveBackAsync(IReadOnlyList<MovedItem> items, nint owner) => _plain.MoveBackAsync(items, owner);
    public Task<string?> TrashAsync(IReadOnlyList<string> paths, nint owner) => _plain.TrashAsync(paths, owner);
    public bool MayDeleteForGood(string path) => false;
    public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<string> paths, DateTime atUtc) => _plain.RestoreAsync(paths, atUtc);
}
