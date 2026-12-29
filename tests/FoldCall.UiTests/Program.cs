using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using FoldCall.UiTests;

// Drives the real app with real mouse and keyboard input. Usage:
//   dotnet run --project tests\FoldCall.UiTests -- [--exe <FoldCall.exe>] [--only <text>] [--no-countdown]

const uint TestModifiers = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;

var tests = new (string Name, Action<AppSession> Run)[]
{
    ("Opens the folder given on the command line", OpensFolder),
    ("A locked file is asked about by Windows, and the other files are copied", LockedFileIsAskedAbout),
    ("Selection survives while a file keeps growing", SelectionSurvivesGrowingFile),
    ("List recovers after the folder is deleted and recreated", ListRecoversAfterRecreate),
    ("Back to a deleted folder reports it and keeps the current one", BackToDeletedFolder),
    ("'C:' in the address bar opens the root of the drive", BareDriveOpensRoot),
    ("A second start with '.' opens the caller's folder", SecondInstanceResolvesDot),
    ("A file given at the start, first or second, opens its folder with the file chosen", FileOnCommandLineIsChosen),
    ("The key of a preset calls its folders, and sends them home when they are in use", PresetKeyCallsAndSendsHome),
    ("Detach All restores exact bounds, also at the screen edge", DetachRestoresExactBounds),
    ("Scripts run in their own folder", ScriptRunsInItsFolder),
    ("The windows come back after a restart", WindowsComeBackAfterRestart),
    ("A key taken by another program is reported and can be replaced", TakenKeyIsReported),
    ("Unreadable state.json is kept as a backup", UnreadableStateIsKept),
    ("Drag between two app windows moves the file", DragBetweenAppWindows),
    ("Drag from Explorer on the same drive moves a folder, with all that is in it", DragFromExplorerMovesFolder),
    ("Drag from Explorer on the same drive never deletes a file that failed to move", DragFromExplorerKeepsFailedFile),
    ("Drag from Explorer on another drive copies", DragFromExplorerOtherDriveCopies),
    ("Shift and a right click open Windows' own menu, for a file and for the empty space", WindowsMenuOpens),
    ("Alt+Enter shows the properties of Windows", PropertiesOpen),
    ("Windows is asked about the folder a found item is in, and only of one folder", PropertiesOfFoundItems),
    ("A folder that cannot be renamed because a program stands in it names that program", RenameNamesProgramInFolder),
    ("A batch rename names the program that holds a file and renames the rest", BatchRenameNamesProgramAndRenamesTheRest),
    ("Rename in Windows' menu opens the batch rename for several files, and refuses folders", WindowsMenuRenamesSeveral),
    ("A preset's key on a Save As dialog goes to the folder chosen for dialogs", PresetKeyOnSaveDialogGoesToChosenFolder),
    ("A Save As dialog sent to a folder that is gone stays open with its name, by key and by the strip", SaveDialogStaysForGoneFolder),
    ("A copy onto a taken name asks with Windows' own question", CopyAsksAboutTakenName),
    ("The Open dialog of another program gets the folders of FoldCall, and keeps its name", OpenDialogGoesToFolder),
    ("A folder called from another virtual desktop comes to that desktop", FolderComesToThisDesktop),
    ("Files gathered in three folders are copied into a fourth in one step, and Ctrl+Z takes them back", CollectionIsCopiedInOneStep),
    ("Who is using a file names the program that holds it, and nobody once it lets go", WhoUsesNamesTheProgram)
};

Native.EnableDpiAwareness();

var exe = Option("--exe") ?? FindBuiltApp();
if (exe is null || !File.Exists(exe))
{
    Console.WriteLine("FoldCall.exe not found. Build it first: dotnet build desktop");
    return 2;
}

var only = Option("--only");
var selected = tests.Where(t => only is null || t.Name.Contains(only, StringComparison.OrdinalIgnoreCase)).ToList();

Console.WriteLine($"App: {exe}");
Console.WriteLine("These tests move the mouse, type, and replace the clipboard. Do not touch the computer until they finish.");
Console.WriteLine("Your own presets and windows are not used or changed.");
if (!args.Contains("--no-countdown"))
{
    for (var i = 5; i > 0; i--)
    {
        Console.WriteLine($"Starting in {i}...");
        Thread.Sleep(1000);
    }
}

var failed = 0;
var skipped = 0;
foreach (var (name, run) in selected)
{
    using var app = new AppSession(Path.GetFullPath(exe));
    var watch = Stopwatch.StartNew();
    try
    {
        run(app);
        Console.WriteLine($"[PASS] {name} ({watch.Elapsed.TotalSeconds:F1}s)");
    }
    catch (TestSkipped ex)
    {
        skipped++;
        Console.WriteLine($"[SKIP] {name}");
        Console.WriteLine($"       {ex.Message}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}");
        Console.WriteLine($"       {(ex is TestFailure ? ex.Message : ex)}");
        try
        {
            Console.WriteLine(app.Describe());
        }
        catch (Exception describeError)
        {
            Console.WriteLine($"(could not describe the app: {describeError.Message})");
        }
    }
}

Console.WriteLine();
Console.WriteLine($"Summary: {selected.Count - failed - skipped} passed, {failed} failed, {skipped} skipped.");
return failed == 0 && selected.Count > 0 ? 0 : 1;

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string? FindBuiltApp()
{
    for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
    {
        var output = Path.Combine(dir.FullName, "desktop", "bin");
        if (Directory.Exists(output))
            return Directory.EnumerateFiles(output, "FoldCall.exe", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
    }

    return null;
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new TestFailure(message);
}

static void OpensFolder(AppSession app)
{
    var window = app.OpenFolder(app.Folder("open me", "one.txt", "two.txt"));
    Wait.Until(() => window.ItemNames.SequenceEqual(new[] { "one.txt", "two.txt" }), "both files to be listed");
    Check(window.ErrorBarText.Length == 0, $"Unexpected error: {window.ErrorBarText}");
}

static void LockedFileIsAskedAbout(AppSession app)
{
    var parent = app.Folder("copy source");
    var source = app.Folder(@"copy source\stuff", "a.txt", "locked.txt", "z.txt");
    var target = app.Folder("copy target", "existing.txt");

    var window = app.OpenFolder(parent);
    window.Select("stuff");
    window.Press(Native.VK_CONTROL, 'C');
    Wait.Until(() => window.Status.Contains("clipboard", StringComparison.Ordinal), "the copy to reach the clipboard");

    window.NavigateAndWait(target);
    window.Select("existing.txt");
    using (new FileStream(Path.Combine(source, "locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var before = Native.TopLevelWindows(_ => true, app.ProcessId);
        window.Press(Native.VK_CONTROL, 'V');
        // Windows says the file is in use and offers to try again, skip it or stop.
        var question = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).Except(before).FirstOrDefault(), h => h != IntPtr.Zero, "Windows' question about the locked file", timeoutMs: 15000);
        var skip = Wait.For(
            () => AutomationElement.FromHandle(question).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Skip")),
            e => e is not null, "the Skip button", timeoutMs: 10000,
            describe: () =>
            {
                var text = new System.Text.StringBuilder();
                AppWindow.Describe(AutomationElement.FromHandle(question), text, 1);
                return text.ToString();
            });
        ((InvokePattern)skip!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Wait.Until(() => window.ItemNames.Contains("stuff"), "the copied folder to be listed");
    }

    Thread.Sleep(1000);
    var copied = Directory.GetFiles(Path.Combine(target, "stuff")).Select(Path.GetFileName).Order().ToList();
    Check(copied.SequenceEqual(new[] { "a.txt", "z.txt" }), $"Copied files: {string.Join(", ", copied)}");
    // The folder is there, but without the file that was skipped: it is not told as copied.
    Wait.Until(() => window.ErrorBarText.Contains($"Only part of 'stuff' is at {Path.Combine(target, "stuff")}.", StringComparison.Ordinal), "the folder to be told as there in part");
}

static void SelectionSurvivesGrowingFile(AppSession app)
{
    var dir = app.Folder("downloads", "a.txt", "b.txt", "c.txt", "growing.log");
    var window = app.OpenFolder(dir);
    window.Select("a.txt", "c.txt");
    var before = window.RowTexts("growing.log");

    var end = Environment.TickCount64 + 3500;
    while (Environment.TickCount64 < end)
    {
        File.AppendAllText(Path.Combine(dir, "growing.log"), new string('x', 500));
        Thread.Sleep(50);
    }

    Wait.Until(() => !window.RowTexts("growing.log").SequenceEqual(before), "the size of the growing file to be updated");
    var selected = window.SelectedNames;
    Check(selected.ToHashSet().SetEquals(new[] { "a.txt", "c.txt" }), $"Selection is now: {string.Join(", ", selected)}");
}

static void ListRecoversAfterRecreate(AppSession app)
{
    var dir = app.Folder("comes and goes", "old.txt");
    var window = app.OpenFolder(dir);
    window.Item("old.txt");

    Directory.Delete(dir, recursive: true);
    Wait.Until(() => window.ItemNames.Count == 0, "the list to become empty");
    Thread.Sleep(1000);

    app.Folder("comes and goes", "new.txt");
    Wait.Until(() => window.ItemNames.SequenceEqual(new[] { "new.txt" }), "the recreated folder to be listed", timeoutMs: 20000);
    File.WriteAllText(Path.Combine(dir, "newer.txt"), "x");
    Wait.Until(() => window.ItemNames.Contains("newer.txt"), "later changes to be listed");
}

static void BackToDeletedFolder(AppSession app)
{
    var first = app.Folder("first");
    var second = app.Folder("second");
    var window = app.OpenFolder(first);
    window.NavigateAndWait(second);
    Directory.Delete(first);

    window.Click("BackButton");
    Wait.Until(() => window.ErrorBarText.Contains("not found", StringComparison.Ordinal), "the missing folder to be reported");
    Check(window.Address == second, $"Address is now {window.Address}");
    Check(!window.IsEnabled("BackButton"), "The missing folder is still in the Back history.");
    Check(!window.IsEnabled("ForwardButton"), "The current folder was added to the Forward history.");
}

static void BareDriveOpensRoot(AppSession app)
{
    var window = app.OpenFolder(app.Folder("somewhere"));
    window.Navigate("C:");
    Wait.Until(() => window.Address == @"C:\", "the address to become C:\\");
    // The list only exposes the rows on screen, so compare with the first one.
    Wait.Until(() => window.ItemNames is [var first, ..] && Path.Exists(@"C:\" + first), "the root of drive C to be listed");
}

static void FileOnCommandLineIsChosen(AppSession app)
{
    // As Everything's Open Path would start it: the file itself, with its folder to be shown.
    var first = app.Folder("shown first", "a.txt", "m.txt", "z.txt");
    app.Start(Path.Combine(first, "m.txt"));
    var window = app.WaitForWindow("shown first");
    Wait.Until(() => window.SelectedNames.SequenceEqual(["m.txt"]), "the file to be chosen at the first start");

    var second = app.Folder("shown second", "b.txt", "y.txt");
    app.StartSecond(null, Path.Combine(second, "y.txt"));
    window = app.WaitForWindow("shown second");
    Wait.Until(() => window.SelectedNames.SequenceEqual(["y.txt"]), "the file to be chosen when the app was running");
}

static void SecondInstanceResolvesDot(AppSession app)
{
    app.OpenFolder(app.Folder("primary"));
    app.StartSecond(app.Folder("the caller", "inside.txt"), ".");
    var window = app.WaitForWindow("the caller");
    window.Item("inside.txt");
}

static void PresetKeyCallsAndSendsHome(AppSession app)
{
    app.SeedGroupHotkey(TestModifiers, Native.VK_F9, app.Folder("left"), app.Folder("right"));
    var other = app.OpenFolder(app.Folder("other"));

    PressGroupHotkey();
    var group = app.WaitForWindow("Test group");
    var moved = new Bounds(140, 90, 860, 560);
    group.Bounds = moved;

    // Behind another window it only comes to the front.
    Native.Activate(other.Hwnd);
    PressGroupHotkey();
    Wait.Until(() => Native.IsInFront(group.Hwnd), "the group to come to the front");
    Thread.Sleep(1000);
    var groups = app.Windows().Where(h => Native.Title(h).StartsWith("Test group", StringComparison.Ordinal)).ToList();
    Check(groups.Count == 1 && groups[0] == group.Hwnd, $"There are {groups.Count} group windows.");
    Check(group.Bounds == moved, $"The group window moved to {group.Bounds}.");

    // In use, it goes home, and the user is back where they came from.
    PressGroupHotkey();
    Wait.Until(() => app.Windows().All(h => h != group.Hwnd), "the group to go home");
    Wait.Until(() => Native.IsInFront(other.Hwnd), "the window used before to be in front again");
    var left = app.Windows().Count(h => Native.Title(h).EndsWith("FoldCall", StringComparison.Ordinal));
    Check(left == 1, $"{left} windows are left instead of 1.");
}

static void WindowsComeBackAfterRestart(AppSession app)
{
    var folder = app.Folder("still here");
    var bounds = new Bounds(170, 110, 720, 540);
    app.OpenFolder(folder).Bounds = bounds;
    app.OpenFolder(app.Folder("second")).Bounds = new Bounds(300, 200, 700, 500);
    Thread.Sleep(1500);

    app.Restart(folder);
    var again = app.WaitForWindow("still here");
    app.WaitForWindow("second");
    Thread.Sleep(1000);
    Check(again.Bounds == bounds, $"It was at {bounds} and came back at {again.Bounds}.");
    var count = app.Windows().Count(h => Native.Title(h).EndsWith("FoldCall", StringComparison.Ordinal));
    Check(count == 2, $"There are {count} windows instead of 2.");
}

static void DetachRestoresExactBounds(AppSession app)
{
    var left = app.Folder("left");
    var right = app.Folder("right");
    app.SeedGroupHotkey(TestModifiers, Native.VK_F9, left, right);

    // A window snapped to the left has its invisible border off screen.
    var leftBounds = new Bounds(-7, 0, 700, 600);
    var rightBounds = new Bounds(210, 120, 720, 540);
    app.OpenFolder(left).Bounds = leftBounds;
    app.OpenFolder(right).Bounds = rightBounds;

    PressGroupHotkey();
    app.WaitForWindow("Test group").Click("DetachAllButton");

    var restoredLeft = app.WaitForWindow("left");
    var restoredRight = app.WaitForWindow("right");
    Thread.Sleep(1000);
    Check(restoredLeft.Bounds == leftBounds, $"Left window: expected {leftBounds}, got {restoredLeft.Bounds}");
    Check(restoredRight.Bounds == rightBounds, $"Right window: expected {rightBounds}, got {restoredRight.Bounds}");
}

static void PressGroupHotkey() => Native.Press(Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_F9);

static void ScriptRunsInItsFolder(AppSession app)
{
    var dir = app.Folder("scripts");
    File.WriteAllText(Path.Combine(dir, "where.cmd"), "@cd > \"%~dp0result.txt\"\r\n");
    var window = app.OpenFolder(dir);
    window.Select("where.cmd");
    window.Press(Native.VK_RETURN);

    var result = Path.Combine(dir, "result.txt");
    var cwd = Wait.For(
        () =>
        {
            try
            {
                return File.Exists(result) ? File.ReadAllText(result).Trim() : string.Empty;
            }
            catch (IOException)
            {
                return string.Empty;
            }
        },
        text => text.Length > 0,
        "the script to write its result");
    Check(string.Equals(cwd, dir, StringComparison.OrdinalIgnoreCase), $"The script ran in {cwd}");
}

static void TakenKeyIsReported(AppSession app)
{
    app.SeedGroupHotkey(TestModifiers, Native.VK_F7, app.Folder("left"), app.Folder("right"));
    using var taken = Native.OccupyHotkey(TestModifiers, Native.VK_F7);

    var window = app.OpenFolder(app.Folder("target"));
    Wait.Until(() => window.ErrorBarText.Contains("already using it", StringComparison.Ordinal), "the inactive key to be reported");

    window.Click("SettingsButton");
    Check(window.TextOf("KeyFeedback").Contains("does not work now", StringComparison.Ordinal), "The preset does not say that its key is inactive.");

    // Keys that somebody else has registered never reach the app, which has to say so.
    window.Click("KeyBox");
    Native.Press(Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_F7);
    Wait.Until(() => window.TextOf("KeyFeedback").Contains("already uses these keys", StringComparison.Ordinal), "the taken keys to be explained");

    Native.Press(Native.VK_CONTROL, 'C');
    Wait.Until(() => window.TextOf("KeyFeedback").Contains("copies", StringComparison.Ordinal), "the warning about Ctrl+C");
    Check(PresetKey(app.StatePath) == Native.VK_F7, "Ctrl+C was taken without asking.");

    window.Click("KeyBox");
    Native.Press(Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_F8);
    Wait.Until(() => PresetKey(app.StatePath) == Native.VK_F8, "the new key to be saved");
}

static uint PresetKey(string statePath)
{
    try
    {
        using var json = JsonDocument.Parse(File.ReadAllText(statePath));
        return json.RootElement.GetProperty("Presets")[0].GetProperty("Key").GetProperty("VirtualKey").GetUInt32();
    }
    catch (IOException)
    {
        return 0;
    }
}

static void UnreadableStateIsKept(AppSession app)
{
    const string content = "{ \"SavedPresets\": [ this is not json";
    File.WriteAllText(app.StatePath, content);
    app.OpenFolder(app.Folder("any"));

    var backups = Directory.GetFiles(app.ProfileDirectory, "*.bak");
    Check(backups.Length == 1, $"Found {backups.Length} backups.");
    Check(File.ReadAllText(backups[0]) == content, "The backup differs from the original.");
}

static void DragBetweenAppWindows(AppSession app)
{
    var from = app.Folder("drag from", "moved", "stays");
    var to = app.Folder("drag to");
    var source = app.OpenFolder(from);
    source.Bounds = Native.LeftHalf;
    var target = app.OpenFolder(to);
    target.Bounds = Native.RightHalf;

    Native.Activate(source.Hwnd);
    var start = AppWindow.CenterOf(source.Item("moved"));
    var end = target.Center("DetailsListView");
    Native.Drag(start.X, start.Y, end.X, end.Y);

    Wait.Until(() => File.Exists(Path.Combine(to, "moved")), "the file to arrive");
    Check(!File.Exists(Path.Combine(from, "moved")), "The file was copied instead of moved.");
    Wait.Until(() => source.ItemNames.SequenceEqual(new[] { "stays" }), "the source list to update");
}

static void DragFromExplorerMovesFolder(AppSession app)
{
    var from = app.Folder("explorer same drive");
    app.Folder(@"explorer same drive\free folder", "one", "two");
    var to = app.Folder("drop target");

    var target = DragFromExplorer(app, from, "free folder", to);
    Wait.Until(() => File.Exists(Path.Combine(to, "free folder", "one")) && File.Exists(Path.Combine(to, "free folder", "two")), "the folder to arrive whole");
    Wait.Until(() => !Directory.Exists(Path.Combine(from, "free folder")), "the folder to leave Explorer's side");
    Wait.Until(() => target.ItemNames.Contains("free folder"), "the folder to be listed");
    Check(target.ErrorBarText.Length == 0, $"Unexpected error: {target.ErrorBarText}");
    Check(File.ReadAllText(Path.Combine(to, "free folder", "one")) == "one", "The moved file changed.");
}

static void DragFromExplorerKeepsFailedFile(AppSession app)
{
    // The folder cannot be moved while one of its files is open. If the app answered "moved", Explorer would delete it.
    // Windows asks about the folder in use; Cancel stops the move, which is told, and nothing is lost on either side.
    var from = app.Folder("explorer same drive");
    var folder = app.Folder(@"explorer same drive\busy folder", "open", "other");
    var to = app.Folder("drop target");

    using (new FileStream(Path.Combine(folder, "open"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var target = DragFromExplorer(app, from, "busy folder", to);
        var question = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Folder In Use"),
            h => h != IntPtr.Zero, "Windows' question about the folder in use", timeoutMs: 15000);
        var cancel = Wait.For(
            () => AutomationElement.FromHandle(question).FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.NameProperty, "Cancel"))),
            e => e is not null, "the Cancel button", timeoutMs: 10000);
        ((InvokePattern)cancel!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Wait.Until(() => target.ErrorBarText.Length > 0, "the stopped move to be reported");
        Check(target.Status.Contains("1 stopped", StringComparison.Ordinal), $"The move was told as '{target.Status}'.");
        Thread.Sleep(2000);
        Check(File.Exists(Path.Combine(folder, "open")), "The open file is gone.");
        Check(File.Exists(Path.Combine(folder, "other")), "The other file in the folder was deleted.");
        Check(!Directory.Exists(Path.Combine(to, "busy folder")) || !Directory.EnumerateFileSystemEntries(Path.Combine(to, "busy folder")).Any(), "Part of the folder arrived although the move was stopped.");
    }
}

static void DragFromExplorerOtherDriveCopies(AppSession app)
{
    var backing = app.Folder("explorer other drive", "document");
    var to = app.Folder("drop target");
    var letter = Enumerable.Range('G', 'Z' - 'G' + 1).Select(c => (char)c)
        .First(c => DriveInfo.GetDrives().All(d => char.ToUpperInvariant(d.Name[0]) != c));
    Run("subst.exe", $"{letter}:", backing);
    app.OnCleanup(() => Run("subst.exe", $"{letter}:", "/D"));

    DragFromExplorer(app, $@"{letter}:\", "document", to);
    Wait.Until(() => File.Exists(Path.Combine(to, "document")), "the file to arrive");
    Thread.Sleep(2000);
    Check(File.Exists(Path.Combine(backing, "document")), "The original was deleted although the file came from another drive.");
}

static AppWindow DragFromExplorer(AppSession app, string from, string item, string to)
{
    // An app that runs elevated gets no drag events from Explorer, whichever toolkit it uses.
    if (Environment.IsPrivilegedProcess && Environment.GetEnvironmentVariable("FW_TRY_ELEVATED_DRAG") is null)
        throw new TestSkipped("Windows keeps drags from Explorer away from an app that runs as administrator. Run the tests as a normal user.");

    var target = app.OpenFolder(to);
    target.Bounds = Native.RightHalf;

    var existing = Native.TopLevelWindows("CabinetWClass").ToHashSet();
    Run("explorer.exe", from);
    var explorer = Wait.For(
        () => Native.TopLevelWindows("CabinetWClass").FirstOrDefault(h => !existing.Contains(h)),
        h => h != IntPtr.Zero,
        "an Explorer window",
        timeoutMs: 20000);
    app.OnCleanup(() => Native.CloseWindow(explorer));
    Native.SetBounds(explorer, Native.LeftHalf);

    var element = Wait.For(
        () => AutomationElement.FromHandle(explorer).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.NameProperty, item))),
        e => e is not null,
        $"'{item}' in Explorer",
        timeoutMs: 20000)!;
    Thread.Sleep(1000); // Explorer still lays out its columns after the first items appear.

    Native.Activate(explorer);
    var box = element.Current.BoundingRectangle;
    var end = target.Center("DetailsListView");
    Native.Drag((int)box.X + 40, (int)(box.Y + box.Height / 2), end.X, end.Y);
    return target;
}

static void WindowsMenuOpens(AppSession app)
{
    var window = app.OpenFolder(app.Folder("menu", "a.txt", "b.txt"));
    Wait.Until(() => window.ItemNames.Count == 2, "the files");

    foreach (var (what, where) in new[] { ("a file", AppWindow.CenterOf(window.Item("a.txt"))), ("the empty space", window.Center("DetailsListView")) })
    {
        Native.Activate(window.Hwnd);
        Native.RightClick(where.X, where.Y, shift: true);
        var menu = Wait.For(() => Native.TopLevelWindows("#32768", app.ProcessId).FirstOrDefault(), h => h != IntPtr.Zero, $"Windows' menu for {what}");
        var items = Native.MenuItemCount(menu);
        Native.Press(Native.VK_ESCAPE);
        Wait.Until(() => Native.TopLevelWindows("#32768", app.ProcessId).Count == 0, "the menu to close");
        Check(items >= 3, $"Windows' menu for {what} has only {items} entries.");
        if (what == "a file")
            Check(window.SelectedNames.SequenceEqual(["a.txt"]), "The file under the mouse is not the one chosen.");
        else
            Check(window.SelectedNames.Count == 0, "The empty space did not stand for the folder.");
    }

    Check(window.ErrorBarText.Length == 0, $"Unexpected error: {window.ErrorBarText}");
}

static void PropertiesOpen(AppSession app)
{
    var window = app.OpenFolder(app.Folder("properties", "report.txt"));
    window.Select("report.txt");
    window.Press(Native.VK_MENU, Native.VK_RETURN);
    var sheet = Wait.For(
        () => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h).StartsWith("report", StringComparison.Ordinal) && Native.Title(h).EndsWith("Properties", StringComparison.Ordinal)),
        h => h != IntPtr.Zero, "the properties of report.txt", timeoutMs: 15000,
        describe: () => $"Status: '{window.Status}', error: '{window.ErrorBarText}', windows of the app: " +
            string.Join(" | ", Native.TopLevelWindows(_ => true, app.ProcessId).Select(h => $"'{Native.Title(h)}'")));
    Native.CloseWindow(sheet);
    Wait.Until(() => Native.TopLevelWindows(_ => true, app.ProcessId).All(h => h != sheet), "the properties to close");
}

static void PropertiesOfFoundItems(AppSession app)
{
    var root = app.Folder("found");
    foreach (var (folder, name) in new[] { ("Khach A", "deep-report.txt"), ("Khach B", "other-report.txt") })
    {
        Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(root, folder, name), name);
    }

    var window = app.OpenFolder(root);
    var filter = window.Find("FilterBox");
    filter.SetFocus();
    ((ValuePattern)filter.GetCurrentPattern(ValuePattern.Pattern)).SetValue("report");
    window.Click("SubfoldersButton");
    Wait.For(() => window.ItemNames.Count, n => n == 2, "the two found files", describe: () => $"Status: '{window.Status}', items: {string.Join(", ", window.ItemNames)}");

    // One of them: Windows gets its own folder, not the one open.
    window.Select("deep-report.txt");
    window.Press(Native.VK_MENU, Native.VK_RETURN);
    var sheet = Wait.For(
        () => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h).StartsWith("deep-report", StringComparison.Ordinal) && Native.Title(h).EndsWith("Properties", StringComparison.Ordinal)),
        h => h != IntPtr.Zero, "the properties of the found file", timeoutMs: 15000,
        describe: () => $"Status: '{window.Status}', error: '{window.ErrorBarText}', windows of the app: " +
            string.Join(" | ", Native.TopLevelWindows(_ => true, app.ProcessId).Select(h => $"'{Native.Title(h)}'")));
    Native.CloseWindow(sheet);
    Wait.Until(() => Native.TopLevelWindows(_ => true, app.ProcessId).All(h => h != sheet), "the properties to close");
    Check(window.ErrorBarText.Length == 0, $"Unexpected error: {window.ErrorBarText}");

    // Two folders: told, rather than asked about the wrong one.
    window.Select("deep-report.txt", "other-report.txt");
    window.Press(Native.VK_MENU, Native.VK_RETURN);
    Wait.For(() => window.ErrorBarText, t => t.Contains("one folder", StringComparison.Ordinal), "the answer that Windows takes one folder",
        describe: () => $"error: '{window.ErrorBarText}'");
    Check(!Native.TopLevelWindows(_ => true, app.ProcessId).Any(h => Native.Title(h).EndsWith("Properties", StringComparison.Ordinal)), "Properties opened for items of two folders.");
}

static void RenameNamesProgramInFolder(AppSession app)
{
    var root = app.Folder("in use");
    var inside = Directory.CreateDirectory(Path.Combine(root, "Ho so thang 12", "thang")).FullName;

    // A program standing in a folder below, as a terminal after cd: Windows refuses the rename with "access denied".
    using var standing = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 120 127.0.0.1 >nul")
    {
        WorkingDirectory = inside,
        UseShellExecute = false,
        CreateNoWindow = true
    })!;
    try
    {
        var window = app.OpenFolder(root);
        window.Select("Ho so thang 12");
        window.Press(Native.VK_F2);
        var box = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Rename"),
            h => h != IntPtr.Zero, "the rename box");
        var name = Wait.For(() => AutomationElement.FromHandle(box).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)), e => e is not null, "the name box");
        name.SetFocus();
        ((ValuePattern)name.GetCurrentPattern(ValuePattern.Pattern)).SetValue("Ho so moi");
        Native.Press(Native.VK_RETURN);

        var error = Wait.For(() => window.ErrorBarText, t => t.Contains("Used by", StringComparison.Ordinal), "the refused rename to name the program",
            timeoutMs: 20000, describe: () => $"error: '{window.ErrorBarText}', status: '{window.Status}'");
        Check(error.Contains($"cmd.exe ({standing.Id}): thang", StringComparison.OrdinalIgnoreCase), $"The program standing in the folder is not named: {error}");
        Check(Directory.Exists(Path.Combine(root, "Ho so thang 12")), "The folder was renamed after all.");
    }
    finally
    {
        standing.Kill(entireProcessTree: true);
        standing.WaitForExit();
    }
}

static void BatchRenameNamesProgramAndRenamesTheRest(AppSession app)
{
    var root = app.Folder("batch in use", "a.txt", "b.txt", "c.txt");
    var held = Path.Combine(root, "b.txt");

    // Another program holds b.txt open without letting it be renamed.
    using var holder = Process.Start(new ProcessStartInfo("powershell.exe",
        $"-NoProfile -Command \"$f = [IO.File]::Open('{held}', 'Open', 'ReadWrite', 'None'); 'held'; Start-Sleep 120\"")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true
    })!;
    try
    {
        Check(holder.StandardOutput.ReadLine() == "held", "The other program did not open the file.");
        var window = app.OpenFolder(root);
        window.Select("a.txt", "b.txt", "c.txt");
        window.Press(Native.VK_F2);
        var dialog = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Rename 3 files"),
            h => h != IntPtr.Zero, "the batch rename");
        var pattern = Wait.For(() => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "PatternBox")), e => e is not null, "the pattern box");
        pattern.SetFocus();
        ((ValuePattern)pattern.GetCurrentPattern(ValuePattern.Pattern)).SetValue("HD##");
        Thread.Sleep(300);
        Native.Press(Native.VK_RETURN);

        var error = Wait.For(() => window.ErrorBarText, t => t.Contains("Used by", StringComparison.Ordinal), "the refused rename to name the program",
            timeoutMs: 20000, describe: () => $"error: '{window.ErrorBarText}', status: '{window.Status}'");
        Check(error.Contains($"b.txt: ", StringComparison.Ordinal) && error.Contains($"powershell.exe ({holder.Id})", StringComparison.OrdinalIgnoreCase),
            $"The file and the program holding it are not named: {error}");
        Check(File.Exists(Path.Combine(root, "HD01.txt")) && File.Exists(Path.Combine(root, "HD03.txt")), "The other files were not renamed.");
        Check(File.Exists(held) && !File.Exists(Path.Combine(root, "HD02.txt")), "The file in use was renamed after all.");
        Check(!Directory.EnumerateFiles(root, ".rename_*").Any(), "A temporary name was left.");
    }
    finally
    {
        holder.Kill(entireProcessTree: true);
        holder.WaitForExit();
    }
}

static void WindowsMenuRenamesSeveral(AppSession app)
{
    var root = app.Folder("menu rename", "scan1.txt", "scan2.txt");
    Directory.CreateDirectory(Path.Combine(root, "kept"));
    var window = app.OpenFolder(root);
    Wait.Until(() => window.ItemNames.Count == 3, "the folder and the files");

    void ChooseRename(string under)
    {
        Native.Activate(window.Hwnd);
        var (x, y) = AppWindow.CenterOf(window.Item(under));
        Native.RightClick(x, y, shift: true);
        var menu = Wait.For(() => Native.TopLevelWindows("#32768", app.ProcessId).FirstOrDefault(), h => h != IntPtr.Zero, "Windows' menu");
        var rename = Wait.For(() => AutomationElement.FromHandle(menu).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, "Rename")), e => e is not null, "Rename in Windows' menu",
            describe: () =>
            {
                var text = new System.Text.StringBuilder();
                AppWindow.Describe(AutomationElement.FromHandle(menu), text, 1);
                return text.ToString();
            });
        ((InvokePattern)rename!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    // Two files: the batch rename of FoldCall, not one name box.
    window.Select("scan1.txt", "scan2.txt");
    ChooseRename("scan1.txt");
    var dialog = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Rename 2 files"),
        h => h != IntPtr.Zero, "the batch rename");
    var pattern = Wait.For(() => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.AutomationIdProperty, "PatternBox")), e => e is not null, "the pattern box");
    pattern.SetFocus();
    ((ValuePattern)pattern.GetCurrentPattern(ValuePattern.Pattern)).SetValue("HD##");
    Thread.Sleep(300);
    Native.Press(Native.VK_RETURN);
    Wait.Until(() => File.Exists(Path.Combine(root, "HD01.txt")) && File.Exists(Path.Combine(root, "HD02.txt")), "the numbered files");
    Check(File.ReadAllText(Path.Combine(root, "HD01.txt")) == "scan1.txt", "The numbers do not follow the order shown.");
    Wait.Until(() => window.ItemNames.Contains("HD02.txt"), "the new names in the list");

    // A folder in the selection: told, and nothing opens.
    window.Select("kept", "HD01.txt");
    ChooseRename("HD01.txt");
    Wait.For(() => window.ErrorBarText, t => t.Contains("only when all of them are files", StringComparison.Ordinal), "the message about folders",
        describe: () => $"error: '{window.ErrorBarText}'");
    Check(!Native.TopLevelWindows(_ => true, app.ProcessId).Any(h => Native.Title(h).StartsWith("Rename", StringComparison.Ordinal)), "A rename opened with a folder selected.");
    Check(Directory.Exists(Path.Combine(root, "kept")) && File.Exists(Path.Combine(root, "HD01.txt")), "Something was renamed.");
}

static void PresetKeyOnSaveDialogGoesToChosenFolder(AppSession app)
{
    var notepadPath = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    if (!File.Exists(notepadPath))
        throw new TestSkipped("There is no Notepad here to open a dialog with.");
    var (first, second) = (app.Folder("report source"), app.Folder("report export", "picked.txt"));
    File.WriteAllText(app.StatePath, JsonSerializer.Serialize(new
    {
        Presets = new[]
        {
            new
            {
                Id = Guid.NewGuid(),
                Name = "Report",
                Items = new[] { new { Directories = new[] { first, second } } },
                Key = new { Modifiers = TestModifiers, VirtualKey = (uint)Native.VK_F8 },
                OnTitleBar = true,
                DialogFolder = second
            }
        }
    }));
    app.OpenFolder(app.Folder("elsewhere"));

    using var notepad = Process.Start(notepadPath)!;
    try
    {
        var main = Wait.For(() => { notepad.Refresh(); return notepad.MainWindowHandle; }, h => h != IntPtr.Zero, "Notepad", timeoutMs: 15000);
        Native.Activate(main);
        Thread.Sleep(500);
        // A new file is saved as a new one: Ctrl+S asks where.
        Native.Press(Native.VK_CONTROL, 'S');
        var dialog = Wait.For(() => Native.TopLevelWindows("#32770").FirstOrDefault(h => Native.Title(h) == "Save As"), h => h != IntPtr.Zero, "the Save As dialog", timeoutMs: 15000);
        Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "FoldCall dialog strip"), h => h != IntPtr.Zero, "the strip under the dialog");
        var nameBox = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.NameProperty, "File name:")));
        if (nameBox?.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern value)
            value.SetValue("keep this name");
        Native.Activate(dialog);
        Thread.Sleep(300);

        Native.Press(Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_F8);
        Wait.For(() => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, $"Address: {second}")),
            e => e is not null, "the dialog to show the second folder", timeoutMs: 10000,
            describe: () =>
            {
                var text = new System.Text.StringBuilder();
                AppWindow.Describe(AutomationElement.FromHandle(dialog), text, 1);
                return text.ToString();
            });
        Check(AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, $"Address: {first}")) is null, "The dialog went to the first folder.");
        Check(!app.Windows().Any(h => Native.Title(h).StartsWith("report source", StringComparison.Ordinal)), "The key called the preset's windows instead.");
        if (nameBox is not null)
            Wait.Until(() => ((ValuePattern)nameBox.GetCurrentPattern(ValuePattern.Pattern)).Current.Value == "keep this name", "the name typed before to come back", timeoutMs: 5000);
        Native.CloseWindow(dialog);
        Wait.Until(() => Native.TopLevelWindows("#32770").All(h => h != dialog), "the dialog to close");
    }
    finally
    {
        foreach (var process in Process.GetProcessesByName("notepad"))
        {
            try
            {
                if (process.StartTime >= notepad.StartTime.AddSeconds(-1))
                    process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Gone already, or not ours to stop.
            }
        }
    }
}

static void SaveDialogStaysForGoneFolder(AppSession app)
{
    var notepadPath = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    if (!File.Exists(notepadPath))
        throw new TestSkipped("There is no Notepad here to open a dialog with.");
    var parent = app.Folder("dialog parent");
    var gone = app.Folder(@"dialog parent\gone target");
    File.WriteAllText(app.StatePath, JsonSerializer.Serialize(new
    {
        Presets = new[]
        {
            new
            {
                Id = Guid.NewGuid(),
                Name = "Gone",
                Items = new[] { new { Directories = new[] { gone } } },
                Key = new { Modifiers = TestModifiers, VirtualKey = (uint)Native.VK_F8 },
                OnTitleBar = true,
                DialogFolder = gone
            }
        }
    }));
    app.OpenFolder(app.Folder("elsewhere"));
    // The preset was saved; its folder was deleted since, the one above it is still there.
    Directory.Delete(gone);

    var problems = new List<string>();
    foreach (var byKey in new[] { true, false })
    {
        var how = byKey ? "By the key" : "By the button on the strip";
        using var notepad = Process.Start(notepadPath)!;
        try
        {
            var main = Wait.For(() => { notepad.Refresh(); return notepad.MainWindowHandle; }, h => h != IntPtr.Zero, "Notepad", timeoutMs: 15000);
            Native.Activate(main);
            Thread.Sleep(500);
            Native.Press(Native.VK_CONTROL, 'S');
            var dialog = Wait.For(() => Native.TopLevelWindows("#32770").FirstOrDefault(h => Native.Title(h) == "Save As"), h => h != IntPtr.Zero, "the Save As dialog", timeoutMs: 15000);
            var strip = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "FoldCall dialog strip"), h => h != IntPtr.Zero, "the strip under the dialog");
            var nameBox = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
                new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.NameProperty, "File name:")));
            if (nameBox?.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern value)
                value.SetValue("keep this name");
            Native.Activate(dialog);
            Thread.Sleep(300);
            var dialogsBefore = Native.TopLevelWindows("#32770");

            if (byKey)
            {
                Native.Press(Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_F8);
            }
            else
            {
                var button = Wait.For(() => AutomationElement.FromHandle(strip).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "gone target")),
                    e => e is not null, "the button of the preset on the strip");
                var (x, y) = AppWindow.CenterOf(button!);
                // The pointer comes from elsewhere, as a user's does: one left resting on the strip would have a tooltip
                // in its way by now.
                Native.MoveMouse(x, y - 400);
                Thread.Sleep(300);
                Native.LeftClick(x, y);
            }

            // Long enough for the dialog to save, to complain, or to go somewhere.
            Thread.Sleep(3000);
            var open = Native.TopLevelWindows("#32770").Contains(dialog);
            // A message box of Windows, as for a path that cannot be used.
            var newDialogs = Native.TopLevelWindows("#32770").Except(dialogsBefore).ToList();
            var others = newDialogs.Select(Native.Title).ToList();
            string name;
            try
            {
                name = open && nameBox is not null ? ((ValuePattern)nameBox.GetCurrentPattern(ValuePattern.Pattern)).Current.Value : "(no dialog)";
            }
            catch (ElementNotAvailableException)
            {
                name = "(no name box)";
            }

            var made = Directory.EnumerateFileSystemEntries(parent, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(app.Root, p)).ToList();
            var told = Native.TopLevelWindows(_ => true, app.ProcessId).Contains(strip) && AutomationElement.FromHandle(strip).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, "Not there any more: gone target")) is not null;
            var seen = $"{how}: dialog {(open ? "still open" : "closed")}; other dialogs [{string.Join(", ", others)}]; name '{name}'; made under the parent [{string.Join(", ", made)}]; told on the strip: {told}";
            if (!told && Native.TopLevelWindows(_ => true, app.ProcessId).Contains(strip))
            {
                var text = new System.Text.StringBuilder();
                AppWindow.Describe(AutomationElement.FromHandle(strip), text, 1);
                seen += "; the strip shows: " + text.ToString().Replace(Environment.NewLine, " | ");
            }
            Console.WriteLine("       " + seen);
            if (!open || name != "keep this name" || made.Count > 0 || others.Count > 0 || !told)
                problems.Add(seen);

            foreach (var path in made)
            {
                var full = Path.Combine(app.Root, path);
                if (File.Exists(full))
                    File.Delete(full);
            }

            foreach (var window in newDialogs)
                Native.CloseWindow(window);
            if (open)
            {
                Native.CloseWindow(dialog);
                Wait.Until(() => Native.TopLevelWindows("#32770").All(h => h != dialog), "the dialog to close");
            }
        }
        finally
        {
            foreach (var process in Process.GetProcessesByName("notepad"))
            {
                try
                {
                    if (process.StartTime >= notepad.StartTime.AddSeconds(-1))
                        process.Kill();
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Gone already, or not ours to stop.
                }
            }
        }
    }

    Check(problems.Count == 0, string.Join(" / ", problems));
}

static void CopyAsksAboutTakenName(AppSession app)
{
    var source = app.Folder("ask from", "same.txt");
    var target = app.Folder("ask to");
    File.WriteAllText(Path.Combine(target, "same.txt"), "keep me");

    var window = app.OpenFolder(source);
    window.Select("same.txt");
    window.Press(Native.VK_CONTROL, 'C');
    Wait.Until(() => window.Status.Contains("clipboard", StringComparison.Ordinal), "the copy to reach the clipboard");
    window.NavigateAndWait(target);
    window.Select("same.txt");
    var before = Native.TopLevelWindows(_ => true, app.ProcessId);
    window.Press(Native.VK_CONTROL, 'V');

    // Windows asks in a window of its own: replace, skip, or compare.
    var question = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).Except(before).FirstOrDefault(), h => h != IntPtr.Zero, "Windows' question", timeoutMs: 15000);
    Native.CloseWindow(question);
    Wait.Until(() => window.Status.Length > 0 || window.ErrorBarText.Length > 0, "the app to report how it went");
    Thread.Sleep(500);
    Check(File.ReadAllText(Path.Combine(target, "same.txt")) == "keep me", "The file was replaced although nobody said so.");
}

/// <summary>Opens the menu of FoldCall on an item with a right click, and chooses the entry that starts with the text.</summary>
static void ChooseInMenu(AppSession app, AppWindow window, string item, string entry)
{
    Native.Activate(window.Hwnd);
    var before = Native.TopLevelWindows(_ => true, app.ProcessId);
    var (x, y) = AppWindow.CenterOf(window.Item(item));
    Native.RightClick(x, y);
    var choice = Wait.For(
        () => Native.TopLevelWindows(_ => true, app.ProcessId).Except(before)
            .Select(h => AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)) is null ? null
                : AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem))
                    .Cast<AutomationElement>().FirstOrDefault(e => e.Current.Name.StartsWith(entry, StringComparison.Ordinal)))
            .FirstOrDefault(e => e is not null),
        e => e is not null, $"'{entry}' in the menu");
    var (cx, cy) = AppWindow.CenterOf(choice!);
    Native.LeftClick(cx, cy);
}

static void CollectionIsCopiedInOneStep(AppSession app)
{
    var (a, b, c) = (app.Folder("gather a", "Contract.pdf"), app.Folder("gather b", "Invoice.pdf"), app.Folder("gather c", "Minutes.txt"));
    Directory.CreateDirectory(Path.Combine(c, "kept"));
    var into = app.Folder("gather into", "Old.txt");

    var gathered = 0;
    foreach (var (folder, file) in new[] { (a, "Contract.pdf"), (b, "Invoice.pdf"), (c, "Minutes.txt") })
    {
        var window = app.OpenFolder(folder);
        Wait.Until(() => window.ItemNames.Contains(file), file);
        window.Select(file);
        ChooseInMenu(app, window, file, "Add to the collection");
        gathered++;
        Wait.For(() => window.Status, t => t.Contains($"({gathered} in all)", StringComparison.Ordinal), "the file to be gathered",
            describe: () => $"status: '{window.Status}', error: '{window.ErrorBarText}'");
        if (file == "Minutes.txt")
        {
            // A folder in the selection: told, and nothing is gathered.
            window.Select("kept", "Minutes.txt");
            ChooseInMenu(app, window, "Minutes.txt", "Add to the collection");
            Wait.For(() => window.ErrorBarText, t => t.Contains("files only", StringComparison.Ordinal), "the message about folders",
                describe: () => $"error: '{window.ErrorBarText}'");
        }
    }

    // Copying a line of text meanwhile leaves the collection alone.
    var copyText = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Set-Clipboard -Value 'some text'\"") { UseShellExecute = false, CreateNoWindow = true })!;
    copyText.WaitForExit();

    var target = app.OpenFolder(into);
    Wait.Until(() => target.ItemNames.Contains("Old.txt"), "Old.txt");
    target.Select("Old.txt");
    ChooseInMenu(app, target, "Old.txt", "Copy the collection here (3)");
    var dialog = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Copy the collection"),
        h => h != IntPtr.Zero, "the look at the collection");
    AutomationElement In(string id) => Wait.For(() => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.AutomationIdProperty, id)), e => e is not null, id)!;
    Check(In("CollectionTarget").Current.Name == into, $"The folder it goes into is not named in full: '{In("CollectionTarget").Current.Name}'");
    Wait.For(() => In("CollectionSummary").Current.Name, t => t == "3 file(s) will be copied.", "the number of files to copy");
    Check(In("CollectionNames").Current.Name.Contains("copied under another name", StringComparison.Ordinal), "The look does not say what happens to taken names.");
    ((InvokePattern)In("AcceptButton").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    Wait.For(() => In("CollectionSummary").Current.Name, t => t.StartsWith("Copied 3 of 3 file(s)", StringComparison.Ordinal), "the copy to be told",
        timeoutMs: 20000);
    foreach (var name in new[] { "Contract.pdf", "Invoice.pdf", "Minutes.txt" })
    {
        Check(File.Exists(Path.Combine(into, name)), $"{name} did not arrive.");
    }
    Check(File.Exists(Path.Combine(a, "Contract.pdf")) && File.Exists(Path.Combine(b, "Invoice.pdf")) && File.Exists(Path.Combine(c, "Minutes.txt")), "An original was moved.");
    ((InvokePattern)In("CancelButton").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    Wait.Until(() => !Native.TopLevelWindows(_ => true, app.ProcessId).Contains(dialog), "the dialog to close");

    Wait.Until(() => target.ItemNames.Contains("Minutes.txt"), "the copies in the list");
    target.Press(Native.VK_CONTROL, 'Z');
    Wait.Until(() => !File.Exists(Path.Combine(into, "Contract.pdf")) && !File.Exists(Path.Combine(into, "Invoice.pdf")) && !File.Exists(Path.Combine(into, "Minutes.txt")),
        "Ctrl+Z to take back the three copies", timeoutMs: 20000);
    Check(File.Exists(Path.Combine(into, "Old.txt")), "Ctrl+Z took what was there before.");
}

static void WhoUsesNamesTheProgram(AppSession app)
{
    var root = app.Folder("who uses", "held.txt");
    var held = Path.Combine(root, "held.txt");
    var holder = Process.Start(new ProcessStartInfo("powershell.exe",
        $"-NoProfile -Command \"$f = [IO.File]::Open('{held}', 'Open', 'ReadWrite', 'None'); 'held'; Start-Sleep 120\"")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true
    })!;
    try
    {
        Check(holder.StandardOutput.ReadLine() == "held", "The other program did not open the file.");
        var window = app.OpenFolder(root);
        Wait.Until(() => window.ItemNames.Contains("held.txt"), "held.txt");
        window.Select("held.txt");
        ChooseInMenu(app, window, "held.txt", "Who is using this?");
        var dialog = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "Who is using 'held.txt'"),
            h => h != IntPtr.Zero, "the list of programs");
        string Shown() => string.Join(" | ", AutomationElement.FromHandle(dialog).FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>().Select(e => e.Current.Name));
        Wait.For(Shown, t => t.Contains($"powershell.exe ({holder.Id})", StringComparison.OrdinalIgnoreCase), "the program that holds the file",
            timeoutMs: 15000, describe: Shown);

        // Once it lets go, a new check finds nobody, and says that this check found nobody.
        holder.Kill(entireProcessTree: true);
        holder.WaitForExit();
        var again = Wait.For(() => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "CheckAgainButton")), e => e is { Current.IsEnabled: true }, "Check again");
        ((InvokePattern)again!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Wait.For(Shown, t => t.Contains("No program was found in this check.", StringComparison.Ordinal), "the answer that nobody holds it",
            timeoutMs: 15000, describe: Shown);
        Check(File.Exists(held), "The file was touched.");
        Native.CloseWindow(dialog);
    }
    finally
    {
        if (!holder.HasExited)
            holder.Kill(entireProcessTree: true);
        holder.Dispose();
    }
}

static void OpenDialogGoesToFolder(AppSession app)
{
    var folder = app.Folder("dialog target", "picked.txt");
    app.OpenFolder(folder);
    var notepadPath = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    if (!File.Exists(notepadPath))
        throw new TestSkipped("There is no Notepad here to open a dialog with.");

    using var notepad = Process.Start(notepadPath)!;
    try
    {
        var main = Wait.For(() => { notepad.Refresh(); return notepad.MainWindowHandle; }, h => h != IntPtr.Zero, "Notepad", timeoutMs: 15000);
        // The Notepad of Windows 11 may hand over to another process: follow its window, wherever it lives.
        Native.Activate(main);
        Thread.Sleep(500);
        Native.Press(Native.VK_CONTROL, 'O');
        var dialog = Wait.For(() => Native.TopLevelWindows("#32770").FirstOrDefault(h => Native.Title(h) == "Open"), h => h != IntPtr.Zero, "the Open dialog", timeoutMs: 15000);
        var strip = Wait.For(() => Native.TopLevelWindows(_ => true, app.ProcessId).FirstOrDefault(h => Native.Title(h) == "FoldCall dialog strip"), h => h != IntPtr.Zero, "the strip of FoldCall under the dialog",
            describe: () => $"In front: '{Native.Title(Native.Foreground)}' (dialog: {Native.IsInFront(dialog)}). Controls of the dialog: " + Native.DescribeChildren(dialog));
        var nameBox = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.NameProperty, "File name:")));
        if (nameBox?.GetCurrentPattern(ValuePattern.Pattern) is ValuePattern value)
            value.SetValue("keep this name");

        var button = Wait.For(() => AutomationElement.FromHandle(strip).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "dialog target")),
            e => e is not null, "the button of the folder on the strip");
        // With the mouse, as a user does: an automation call would activate the strip itself.
        var (x, y) = AppWindow.CenterOf(button!);
        Native.LeftClick(x, y);
        Wait.For(
            // Its address bar names the folder; the file shows as "picked" where Windows hides extensions.
            () => AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, $"Address: {folder}")),
            e => e is not null, "the dialog to show the folder", timeoutMs: 10000,
            describe: () =>
            {
                var text = new System.Text.StringBuilder();
                AppWindow.Describe(AutomationElement.FromHandle(dialog), text, 1);
                return text.ToString();
            });
        Check(Native.IsInFront(dialog), $"The dialog lost the keyboard to '{Native.Title(Native.Foreground)}'.");
        if (nameBox is not null)
            Wait.Until(() => ((ValuePattern)nameBox.GetCurrentPattern(ValuePattern.Pattern)).Current.Value == "keep this name", "the name typed before to come back", timeoutMs: 5000);

        Native.CloseWindow(dialog);
        Wait.Until(() => !Native.TopLevelWindows(_ => true, app.ProcessId).Any(h => Native.Title(h) == "FoldCall dialog strip"), "the strip to go with the dialog");
    }
    finally
    {
        foreach (var process in Process.GetProcessesByName("notepad"))
        {
            try
            {
                if (process.StartTime >= notepad.StartTime.AddSeconds(-1))
                    process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Gone already, or not ours to stop.
            }
        }
    }
}

static void FolderComesToThisDesktop(AppSession app)
{
    var folder = app.Folder("desktops", "here.txt");
    var window = app.OpenFolder(folder);
    if (Native.IsOnCurrentDesktop(window.Hwnd) is not true)
        throw new TestSkipped("Windows here cannot tell which virtual desktop a window is on.");

    // A new desktop, which Windows switches to.
    Native.Press(Native.VK_LWIN, Native.VK_CONTROL, 'D');
    try
    {
        try
        {
            Wait.Until(() => Native.IsOnCurrentDesktop(window.Hwnd) == false, "a new virtual desktop", timeoutMs: 5000);
        }
        catch (TestFailure)
        {
            throw new TestSkipped("Win+Ctrl+D made no new virtual desktop here.");
        }

        app.StartSecond(folder, folder);
        Wait.Until(() => Native.IsOnCurrentDesktop(window.Hwnd) == true, "the folder window to come to the new desktop");
        Wait.Until(() => Native.IsInFront(window.Hwnd), "the folder window to be in front");
    }
    finally
    {
        // Closing the new desktop puts its windows on the one before.
        Native.Press(Native.VK_LWIN, Native.VK_CONTROL, Native.VK_F4);
        Thread.Sleep(800);
    }
}

static void Run(string file, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true })!;
    process.WaitForExit(10000);
}
