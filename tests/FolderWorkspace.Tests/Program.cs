using FolderWorkspace.Core;
using FolderWorkspace.Interop;

var tests = new (string Name, Func<Task> Run)[]
{
    ("Attach preserves every member's DetachedBounds and DetachGroup restores them", Sync(TestAttachAndDetachGroupPreservesBounds)),
    ("UpdateDetachedBounds is ignored while attached and resumes after Detach", Sync(TestDetachedBoundsImmutableWhileAttached)),
    ("DetachMember restores detached member and auto-dissolves when fewer than 2 remain", Sync(TestDetachMemberAndAutoDissolve)),
    ("Closing window in a group dissolves or shrinks group cleanly", Sync(TestCloseWindowInGroup)),
    ("SummonDirectory reuses existing window and reports owning group", Sync(TestSummonDirectoryReuse)),
    ("SummonGroup uses Reuse & Gather and preserves DetachedBounds across group transfer", Sync(TestSummonGroupReuseAndGather)),
    ("ComputeGridDimensions and splitter ratio clamping/reset behave accurately", Sync(TestGridDimensionsAndRatios)),
    ("WorkspaceStorage round-trip JSON and recovers from corrupted or invalid state", Sync(TestStorageRoundTripAndSanitize)),
    ("MacroRecorder notes only what changed, and macros survive saving and damaged entries", Sync(TestMacros)),
    ("FileOperationService async enumerate, filter, sort, new folder, rename, copy, move, cycle guard", TestFileOperationsAsync),
    ("FolderWatcher debounces burst filesystem changes into single notification", TestFolderWatcherDebounceAsync),
    ("ClearActiveSession resets windows/groups while preserving Theme, Presets, and Hotkeys", Sync(TestClearActiveSessionPreservesConfig)),
    ("InterceptWinE defaults to false, persists across Storage round-trip, and survives ClearActiveSession", Sync(TestInterceptWinEPersistence)),
    ("StartupArgs parses --tray flag and optional target directory cleanly", Sync(TestStartupArgsParsing)),
    ("StartupShortcutService creates and removes .lnk shortcut in Startup folder without Registry", Sync(TestStartupShortcutService)),
    ("SingleInstanceGuard detects primary/secondary and delivers IPC StartupCommand", TestSingleInstanceGuardIpcAsync),
    ("BoundsClamper clamps off-screen and oversized windows into target monitor work area", Sync(TestBoundsClamper)),
    ("FileOperationService skips directory junctions during recursive copy instead of looping", TestJunctionSkipDuringCopyAsync),
    ("WorkspaceStorage drops invalid 1-folder or duplicate-folder SavedPresets", Sync(TestPresetSanitization)),
    ("FolderWatcher concurrent Watch/Stop/file-write stress does not throw", TestFolderWatcherConcurrentStressAsync),
    ("TrayIconHost escapes '&' and SingleInstanceGuard scopes pipe name by SessionId", Sync(TestTrayMenuEscapeAndSessionPipe)),
    ("WorkspaceStorage sets an unreadable state file aside instead of overwriting it", Sync(TestUnreadableStateIsBackedUp)),
    ("WorkspaceStorage waits for a briefly locked state file", TestBrieflyLockedStateIsLoadedAsync),
    ("Folder copy continues past a locked file and reports it", TestFolderCopyContinuesPastLockedFileAsync),
    ("Cross-volume folder move removes read-only sources and keeps incomplete ones", Sync(TestMoveDirectoryByCopy)),
    ("SummonGroup keeps an already open group and restores presets in place", Sync(TestSummonGroupKeepsOpenGroup)),
    ("ListReconciler reaches the desired order without touching unaffected items", Sync(TestListReconciler)),
    ("SummarizeErrors caps the number of lines", Sync(TestSummarizeErrors)),
    ("FolderWatcher keeps notifying while a file is written continuously", TestFolderWatcherMaxWaitAsync),
    ("FolderWatcher starts working once a missing folder appears", TestFolderWatcherMissingFolderAsync),
    ("FolderWatcher recovers after the watched folder is deleted and recreated", TestFolderWatcherRecoversAsync),
    ("FolderWatcher ignores a cancelled Watch call", TestFolderWatcherCancelledWatchAsync),
    ("PathResolver completes bare drives and resolves relative paths", Sync(TestPathResolver)),
    ("Copying a folder into a link that leads back into it is refused", TestCopyIntoLinkBackIntoSourceAsync),
    ("ShouldMoveOnDrop moves only within one drive and when the source allows it", Sync(TestShouldMoveOnDrop)),
    ("KeepReachable restores visible windows exactly and rescues unreachable ones", Sync(TestKeepReachable)),
    ("SingleInstanceGuard backs off while its pipe name is taken, then recovers", TestPipeBackoffAsync),
    ("WorkspaceStorage saves although another program briefly holds the file", TestSaveWhileFileIsHeldAsync)
};

var passed = 0;
var failed = 0;

foreach (var (name, run) in tests)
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

    var attach = c.AttachWindows(new[] { w1.Id, w2.Id, w3.Id }, WorkspaceLayoutKind.AutoGrid, new WindowBounds(0, 0, 1920, 1040));
    AssertEqual(3, attach.Group.MemberIds.Count, "Attached count");
    AssertEqual(attach.Group.Id, w1.GroupId, "w1 GroupId");
    AssertEqual(b1, w1.DetachedBounds, "w1 DetachedBounds preserved on attach");
    AssertEqual(b2, w2.DetachedBounds, "w2 DetachedBounds preserved on attach");
    AssertEqual(b3, w3.DetachedBounds, "w3 DetachedBounds preserved on attach");

    var detach = c.DetachGroup(attach.Group.Id);
    AssertTrue(detach.GroupDissolved, "Group dissolved on DetachGroup");
    AssertEqual(3, detach.RestoredWindows.Count, "All 3 windows restored");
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

    var attach = c.AttachWindows(new[] { w1.Id, w2.Id }, WorkspaceLayoutKind.Horizontal);
    AssertTrue(!c.UpdateDetachedBounds(w1.Id, new WindowBounds(10, 10, 400, 400)), "Must reject detached bounds update while attached");
    AssertEqual(orig, w1.DetachedBounds, "Original DetachedBounds unchanged");

    c.UpdateGroupBounds(attach.Group.Id, new WindowBounds(200, 200, 1400, 900));
    AssertEqual(orig, w1.DetachedBounds, "Group move/resize does not alter member DetachedBounds");

    c.DetachGroup(attach.Group.Id);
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

    var attach = c.AttachWindows(new[] { w1.Id, w2.Id, w3.Id }, WorkspaceLayoutKind.AutoGrid);

    var step1 = c.DetachMember(attach.Group.Id, w2.Id);
    AssertTrue(!step1.GroupDissolved, "Group stays alive with 2 members");
    AssertEqual(1, step1.RestoredWindows.Count, "Only w2 restored");
    AssertEqual(b2, step1.RestoredWindows[0].DetachedBounds, "w2 detached bounds intact");
    AssertEqual(2, attach.Group.MemberIds.Count, "Group has 2 members left");

    var step2 = c.DetachMember(attach.Group.Id, w1.Id);
    AssertTrue(step2.GroupDissolved, "Group dissolves when < 2 remain");
    AssertEqual(2, step2.RestoredWindows.Count, "Both w1 and last member w3 restored");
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

    c.AttachWindows(new[] { w1.Id, w2.Id }, WorkspaceLayoutKind.Horizontal);
    var res = c.CloseWindow(w2.Id);

    AssertTrue(res is not null && res.GroupDissolved, "Closing 2nd window dissolves group");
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
    AssertTrue(!hit.CreatedNew, "Existing directory window must be reused");
    AssertEqual(w1.Id, hit.Window.Id, "Reused same WindowId");
    AssertEqual(b1, hit.Window.DetachedBounds, "DetachedBounds preserved");

    var miss = c.SummonDirectory(@"C:\Projects\Other");
    AssertTrue(miss.CreatedNew, "New directory creates new window");
    AssertEqual(2, c.Windows.Count, "Window count increased to 2");
}

static void TestSummonGroupReuseAndGather()
{
    var c = new WorkspaceCoordinator();
    var bA = new WindowBounds(15, 25, 640, 480);
    var bB = new WindowBounds(700, 25, 640, 480);
    var wA = c.CreateWindow(@"C:\Work\A", bA);
    var wB = c.CreateWindow(@"C:\Work\B", bB);
    var oldGroup = c.AttachWindows(new[] { wA.Id, wB.Id }, WorkspaceLayoutKind.Horizontal);

    // Summon group [A, C]: A is gathered from oldGroup (causing oldGroup to dissolve, leaving B independent),
    // and C is newly created.
    var summoned = c.SummonGroup(new[] { @"C:\Work\A", @"C:\Work\C" }, WorkspaceLayoutKind.Vertical);
    AssertEqual(2, summoned.Group.MemberIds.Count, "New group has 2 members");
    AssertTrue(summoned.DissolvedOtherGroupIds.Contains(oldGroup.Group.Id), "Old group dissolved when reduced to 1");
    AssertTrue(wB.GroupId is null, "wB returned to independent state");
    AssertEqual(bB, wB.DetachedBounds, "wB keeps its DetachedBounds");
    AssertEqual(bA, wA.DetachedBounds, "wA keeps its DetachedBounds after transfer");
    AssertEqual(summoned.Group.Id, wA.GroupId, "wA now belongs to new group");
}

static void TestGridDimensionsAndRatios()
{
    AssertEqual(new GridDimensions(2, 1), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.AutoGrid, 2), "2 AutoGrid");
    AssertEqual(new GridDimensions(2, 2), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.AutoGrid, 3), "3 AutoGrid");
    AssertEqual(new GridDimensions(2, 2), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.AutoGrid, 4), "4 AutoGrid");
    AssertEqual(new GridDimensions(3, 2), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.AutoGrid, 5), "5 AutoGrid");
    AssertEqual(new GridDimensions(4, 1), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.Horizontal, 4), "4 Horizontal");
    AssertEqual(new GridDimensions(1, 4), WorkspaceCoordinator.ComputeGridDimensions(WorkspaceLayoutKind.Vertical, 4), "4 Vertical");

    var c = new WorkspaceCoordinator();
    var w1 = c.CreateWindow(@"C:\1");
    var w2 = c.CreateWindow(@"C:\2");
    var g = c.AttachWindows(new[] { w1.Id, w2.Id }, WorkspaceLayoutKind.Horizontal).Group;

    c.UpdateColumnRatios(g.Id, new[] { 0.02, 2.5 });
    AssertEqual(WorkspaceCoordinator.MinRatio, g.ColumnRatios[0], "Min ratio clamped");
    AssertEqual(2.5, g.ColumnRatios[1], "Valid ratio kept");

    c.ResetGroupRatios(g.Id);
    AssertEqual(1.0, g.ColumnRatios[0], "Reset ratio 0");
    AssertEqual(1.0, g.ColumnRatios[1], "Reset ratio 1");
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
        c.AttachWindows(new[] { w1.Id, w2.Id }, WorkspaceLayoutKind.AutoGrid, name: "MainPair");
        c.SavePreset("DevPair", WorkspaceLayoutKind.Horizontal, new[] { @"C:\One", @"C:\Two" });

        WorkspaceStorage.Save(c.ToPersistedState(), path);
        var loaded = WorkspaceStorage.Load(path);

        AssertEqual("Dark", loaded.Theme, "Theme persisted");
        AssertEqual(GlassKind.Clear, loaded.Glass, "Glass persisted");
        AssertEqual(0.4, loaded.GlassOpacity, "Opacity persisted");
        AssertEqual(2, loaded.Windows.Count, "Windows persisted");
        AssertEqual(1, loaded.ActiveGroups.Count, "Active group persisted");
        AssertEqual(b1, loaded.Windows[0].DetachedBounds, "DetachedBounds persisted");
        AssertEqual(1, loaded.SavedPresets.Count, "Preset persisted");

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

static void TestMacros()
{
    var c = new WorkspaceCoordinator();
    var first = c.CreateWindow(@"C:\One", new WindowBounds(0, 0, 700, 500));
    var second = c.CreateWindow(@"C:\Two", new WindowBounds(50, 50, 700, 500));
    c.CreateWindow(@"C:\Untouched", new WindowBounds(90, 90, 700, 500));

    var recorder = new MacroRecorder(c);
    AssertEqual(0, recorder.ChangedWindows().Count, "Nothing was done yet");
    c.AttachWindows(new[] { first.Id, second.Id }, WorkspaceLayoutKind.Horizontal);
    var place = new WindowBounds(10, 700, 600, 400);
    c.CreateWindow(@"C:\Three", place);
    var items = recorder.ChangedWindows();
    AssertEqual(2, items.Count, "One group and one window changed");
    AssertEqual(2, items[0].Directories.Count, "The group holds both folders");
    AssertEqual(WorkspaceLayoutKind.Horizontal, items[0].Layout, "Layout recorded");
    AssertEqual(place, items[1].Bounds, "Place recorded");

    var macro = new SavedMacro { Name = "Work", Items = items };
    c.AddMacro(macro);
    c.AddMacro(new SavedMacro { Name = "Empty", Items = [new MacroItem { Directories = null! }, null!] });
    c.HiddenTools.Add("RecordButton");
    AssertTrue(c.Rename(macro.Id, " Render ") && !c.Rename(macro.Id, "  "), "Renames, but not to nothing");

    var path = Path.Combine(Path.GetTempPath(), $"fw_macros_{Guid.NewGuid():N}.json");
    try
    {
        WorkspaceStorage.Save(c.ToPersistedState(), path);
        var loaded = WorkspaceCoordinator.FromState(WorkspaceStorage.Load(path));
        AssertEqual(1, loaded.Macros.Count, "The macro without folders is dropped");
        AssertEqual("Render", loaded.Macros[0].Name, "Name persisted");
        AssertEqual(place, loaded.Macros[0].Items[1].Bounds, "Place persisted");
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
    c.AttachWindows(new[] { w1.Id, w2.Id }, WorkspaceLayoutKind.Horizontal);
    c.SavePreset("Work", WorkspaceLayoutKind.AutoGrid, new[] { @"C:\One", @"C:\Two" });
    c.AddOrUpdateHotkey(new HotkeyBinding
    {
        Name = "Docs",
        Modifiers = 3,
        VirtualKey = 0x44,
        Kind = HotkeyKind.SummonDirectory,
        TargetDirectory = @"C:\Docs"
    });

    c.ClearActiveSession();

    AssertEqual(0, c.Windows.Count, "Active windows cleared");
    AssertEqual(0, c.ActiveGroups.Count, "Active groups cleared");
    AssertEqual("Dark", c.Theme, "Theme preserved");
    AssertEqual(1, c.SavedPresets.Count, "SavedPresets preserved");
    AssertEqual(1, c.Hotkeys.Count, "Hotkeys preserved");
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
        var fakeExe = Path.Combine(tempDir, "FolderWorkspace.exe");
        File.WriteAllText(fakeExe, "stub");

        AssertTrue(!StartupShortcutService.IsEnabled(tempDir), "Disabled initially");
        AssertTrue(StartupShortcutService.TrySetEnabled(true, out var err, fakeExe, tempDir), $"Create shortcut failed: {err}");
        AssertTrue(StartupShortcutService.IsEnabled(tempDir), "Shortcut exists after enable");
        AssertTrue(File.Exists(StartupShortcutService.GetShortcutPath(tempDir)), "Shortcut file present");

        AssertTrue(StartupShortcutService.TrySetEnabled(false, out err, fakeExe, tempDir), $"Remove shortcut failed: {err}");
        AssertTrue(!StartupShortcutService.IsEnabled(tempDir), "Shortcut removed after disable");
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

static void TestPresetSanitization()
{
    var tempDir = Path.Combine(Path.GetTempPath(), $"fw_preset_{Guid.NewGuid():N}");
    Directory.CreateDirectory(tempDir);
    try
    {
        var path = Path.Combine(tempDir, "state.json");
        var rawJson = """
        {
          "Theme": "System",
          "SavedPresets": [
            { "Name": "OneDir", "Layout": "AutoGrid", "Directories": ["C:\\OnlyOne"] },
            { "Name": "DupDir", "Layout": "AutoGrid", "Directories": ["/Same", "/Same/"] },
            { "Name": "ValidPair", "Layout": "Horizontal", "Directories": ["/A", "/B", "/A/"] }
          ]
        }
        """;
        File.WriteAllText(path, rawJson);
        var loaded = WorkspaceStorage.Load(path);
        AssertEqual(1, loaded.SavedPresets.Count, "Only valid >=2 distinct directory preset kept");
        AssertEqual("ValidPair", loaded.SavedPresets[0].Name, "Kept preset name");
        AssertEqual(2, loaded.SavedPresets[0].Directories.Count, "Deduplicated directories");
        AssertEqual(!OperatingSystem.IsLinux(), WorkspaceCoordinator.PathsEqual("/Photos", "/photos"), "Only Linux tells names apart by case");
    }
    finally
    {
        Directory.Delete(tempDir, recursive: true);
    }
}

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

static void TestTrayMenuEscapeAndSessionPipe()
{
    AssertEqual("R&&D && Ops", TrayIconHost.EscapeMenuText("R&D & Ops"), "Ampersand escaped for Win32 menu");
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
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(root, recursive: true);
    }
}

static WorkspacePersistedState StateWithOnePreset()
{
    var c = new WorkspaceCoordinator();
    c.SavePreset("Work", WorkspaceLayoutKind.AutoGrid, new[] { @"C:\One", @"C:\Two" });
    return c.ToPersistedState();
}

static void TestUnreadableStateIsBackedUp() => WithTempDirectory(root =>
{
    var path = Path.Combine(root, "state.json");
    WorkspaceStorage.Save(StateWithOnePreset(), path);
    var original = File.ReadAllText(path).Replace("AutoGrid", "SomeFutureLayout");
    File.WriteAllText(path, original);

    var loaded = WorkspaceStorage.Load(path);
    AssertEqual(0, loaded.SavedPresets.Count, "Unreadable state falls back to empty");
    WorkspaceStorage.Save(loaded, path);

    var backups = Directory.GetFiles(root, "state.json.*.bak");
    AssertEqual(1, backups.Length, "One backup created");
    AssertEqual(original, File.ReadAllText(backups[0]), "Backup holds the original content");
    AssertEqual(0, WorkspaceStorage.Load(path).SavedPresets.Count, "New state saved normally");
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

        AssertEqual(1, loaded.SavedPresets.Count, "Preset survives a brief lock");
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

static void TestSummonGroupKeepsOpenGroup()
{
    var c = new WorkspaceCoordinator();
    var dirs = new[] { @"C:\Work\A", @"C:\Work\B" };
    var bounds = new WindowBounds(500, 300, 1000, 700);
    var first = c.SummonGroup(dirs, WorkspaceLayoutKind.Horizontal, name: "Hotkey");
    c.UpdateGroupBounds(first.Group.Id, bounds);
    c.SetGroupLayout(first.Group.Id, WorkspaceLayoutKind.Vertical);
    c.UpdateRowRatios(first.Group.Id, new[] { 1.6, 0.4 });

    // An independent duplicate of a member folder must not pull the open group apart.
    c.CreateWindow(@"C:\Work\A");

    var again = c.SummonGroup(dirs.Reverse().ToList(), WorkspaceLayoutKind.Horizontal, name: "Hotkey");
    AssertEqual(first.Group.Id, again.Group.Id, "Same group reused");
    AssertEqual(1, c.ActiveGroups.Count, "No second group");
    AssertEqual(0, again.DissolvedOtherGroupIds.Count, "Nothing dissolved");
    AssertEqual(0, again.NewlyCreatedWindowIds.Count, "No window created");
    AssertEqual(bounds, again.Group.GroupBounds, "Bounds kept");
    AssertEqual(WorkspaceLayoutKind.Vertical, again.Group.Layout, "Current layout kept");
    AssertEqual(1.6, again.Group.RowRatios[0], "Current ratios kept");
    AssertTrue(!again.LayoutReapplied, "Hotkey does not re-apply layout");

    var preset = c.SummonGroup(dirs, WorkspaceLayoutKind.Horizontal, name: "Preset", columnRatios: new[] { 0.5, 1.5 }, rowRatios: new[] { 1.0 });
    AssertEqual(first.Group.Id, preset.Group.Id, "Preset restored into the same group");
    AssertTrue(preset.LayoutReapplied, "Preset re-applies layout");
    AssertEqual(WorkspaceLayoutKind.Horizontal, preset.Group.Layout, "Preset layout applied");
    AssertEqual(1.5, preset.Group.ColumnRatios[1], "Preset ratios applied");
    AssertEqual(bounds, preset.Group.GroupBounds, "Bounds still kept");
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
