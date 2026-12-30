using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using FoldCall.UI;
using static FoldCall.DesktopTests.Session;

namespace FoldCall.DesktopTests;

internal static class Tests
{
    public static readonly (string Name, Func<Session, Task> Run)[] All =
    [
        ("One click on a window binds it, and detaching returns every window exactly", BindAndReturn),
        ("Escape stops binding", EscapeStopsBinding),
        ("Folders join on the side that lights up, and every bar moves on its own", BindOnSides),
        ("A window dragged onto another with Ctrl joins it", DragToBind),
        ("Binding two groups makes one", BindGroups),
        ("History and selection survive binding and detaching", PaneSurvives),
        ("A maximized window returns maximized, and to its old size after that", MaximizedReturns),
        ("Dragging a file to another window moves it", DragMoves),
        ("Dragging one of several selected files takes them all", DragSelection),
        ("A plain click on one of several selected files selects only that one", ClickCollapsesSelection),
        ("A file dropped on a folder goes into it", DropOnFolder),
        ("Keys still work after the selected file changed on disk", KeysAfterRefresh),
        ("Windows return to a second monitor", SecondMonitor),
        ("A folder with 10,000 files stays quick", LargeFolder),
        ("A size given by another program is kept", ForeignResize),
        ("Nothing overlaps in the narrowest panes", NarrowPanes),
        ("An error can be read by a screen reader", ErrorIsAccessible),
        ("Double click, Enter and Backspace walk through folders", WalkFolders),
        ("Enter in the rename box renames and does not open the folder", RenameWithEnter),
        ("F2 on several files numbers them after a preview, and Ctrl+Z takes the batch back", RenameSeveral),
        ("Copy, cut and paste with the keyboard", CopyCutPaste),
        ("A new folder is selected, and Delete moves it to the bin", CreateAndDelete),
        ("Ctrl+Z takes back a paste, a move, a new folder and a delete", UndoFileWork),
        ("Ctrl+Z keeps a replaced move, reports it, and retries a blocked original", UndoKeepsReplacement),
        ("Typing the start of a name selects it", TypeToSelect),
        ("The address shows steps to click, and a click beside them lets you type", AddressSteps),
        ("Typing a path suggests folders, and Tab completes it", AddressSuggestions),
        ("This PC lists the drives, and Up from a drive goes there", ThisPc),
        ("Alt and the arrows, and Ctrl+L, move around as in Explorer", ExplorerKeys),
        ("A key changed in the settings works at once, and a taken key is refused", KeyTableChanges),
        ("In Vietnamese the windows, the settings and the key table speak it, and nothing is left in English", Vietnamese),
        ("Alt and a pane's number move the selection there, with Shift they copy it", SendToPane),
        ("Files of one name sent to a pane where the name is taken are chosen under the names Windows gave them", SendRenamedToPane),
        ("Files of one name moved to a pane where the name is taken are chosen under the names Windows gave them, and Ctrl+Z takes each home", MoveRenamedToPane),
        ("Windows' own copy and move tell a merged folder, the names Windows gave and a source that is gone, and Ctrl+Z takes back exactly that", WindowsFileWork),
        ("A folder whose copy is stopped inside it is told as there in part, not as copied", StoppedInsideFolder),
        ("The panel to go elsewhere brings an open pane forward, opens branches without moving, and takes the pane only where a name is chosen", JumpPanel),
        ("Ctrl+Shift+T opens the folder closed last, where it was", ReopenClosed),
        ("The tile view and the list view create only what is on screen", TilesAreVirtual),
        ("List columns fit full names and extensions as the pane grows", ListNamesFit),
        ("The bar between panes can be dragged and is remembered", DragSplitter),
        ("What is done while recording becomes a preset that sends it home and calls it", RecordPreset),
        ("A preset copes with deleted folders and with folders bound elsewhere", PresetAfterChanges),
        ("Shape, presets and background can be set from the title bar", Settings),
        ("Glass, Paper and Ink change every window, and their file can be edited while the app runs", Styles),
        ("The key of a preset calls its folders and sends them home", PresetKeys),
        ("The windows are remembered for the next start", Remember),
        ("A global hotkey calls its group from another window", GlobalHotkey),
        ("Starting at sign-in can be switched on and off", StartAtSignIn),
        ("More presets lists and calls the hidden title bar buttons in order", MorePresets),
        ("Only the latest search reaches the list, whatever arrives late", SearchRounds),
        ("Searching the subfolders finds names deep down, shows their folder and goes there", SearchSubfolders),
        ("Found items of the same name are renamed, deleted and copied as the ones chosen", SearchSameNames),
        ("The pane keeps working during a long search, and a new search shows only its own results", SearchStaysResponsive),
        ("The status adds up the size of the chosen files and leaves the folders out", SelectionSize),
        ("Comparing two panes selects what each lacks, and Alt with Shift copies it over", ComparePanes),
        ("F11 lets one pane fill the window and shows all again, with the shape and the others as they were", ZoomPane),
        ("Linked panes go to the same month on both sides, stay put where one lacks it, and line up again, also on Back and Forward", LinkedPanes),
        ("In a group of three, compare and link ask which pane, and work with the one chosen, also while a pane fills the window", ThreePanes),
        ("Two quick presses of Back go back two folders, and a right click on Back or Forward lists the folders to go straight to", BackAndForwardLists),
        ("Copy Name copies the names in the order shown, and the way below the open folder for found items", CopyNames),
        ("Chosen files go into a new folder named in the menu, and one Ctrl+Z brings them back", IntoNewFolder),
        ("Paste into the chosen folder puts the files there and leaves the open folder as it is; Ctrl+V still pastes here", PasteIntoFolder),
        ("Text and a picture on the clipboard are saved as new files under the name given, and Ctrl+Z takes one back", PasteAsFile)
    ];

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new TestFailure(message);
    }

    private static async Task<GroupWindow> BindAsync(Session app, GlassWindow source, GlassWindow picked)
    {
        await ClickAsync(source, "BindButton");
        await WaitAsync(() => app.Host.IsBinding, "binding to start");
        await Input.ClickAsync(picked.PointToScreen(new Point(picked.ClientSize.Width - 60, picked.ClientSize.Height - 80)));
        await WaitAsync(() => app.Group is { IsVisible: true }, "the group window");
        await SettleAsync();
        return app.Group!;
    }

    private static async Task BindAndReturn(Session app)
    {
        var windows = new[]
        {
            await app.OpenAsync(app.Folder("bind/one", "a.txt"), 60, 60),
            await app.OpenAsync(app.Folder("bind/two", "b.txt"), 420, 130),
            await app.OpenAsync(app.Folder("bind/three", "c.txt"), 480, 300)
        };
        var ids = windows.Select(w => w.Id).ToList();
        var homes = windows.Select(w => w.ReadBounds()).ToList();
        await app.ScreenshotAsync("separate");

        var first = windows[2];
        await ClickAsync(first, "BindButton");
        await WaitAsync(() => app.Host.CanBePicked(windows[0]), "binding to start");
        await app.ScreenshotAsync("binding");
        await Input.ClickAsync(windows[0].PointToScreen(new Point(150, windows[0].ClientSize.Height - 60)));
        await WaitAsync(() => app.Group is { IsVisible: true }, "the group window");
        await SettleAsync();
        Check(app.Host.IsBinding, "Binding stopped after the first window.");

        // The group window may cover the third folder, which must still be reachable.
        await Input.ClickAsync(windows[1].PointToScreen(new Point(200, 200)));
        await WaitAsync(() => !app.Folders.Any(), "the last window to join");
        await SettleAsync();
        await app.ScreenshotAsync("bound");
        await ClickAsync(app.Group!, "BindButton");
        Check(!app.Host.IsBinding, "The bind button does not stop binding.");

        await ClickAsync(app.Group!, "DetachAllButton");
        await WaitAsync(() => app.Folders.Count() == 3 && app.Group is null, "three windows");
        await SettleAsync();
        for (var i = 0; i < ids.Count; i++)
        {
            var now = app.Folders.Single(f => f.Id == ids[i]).ReadBounds();
            Check(now == homes[i], $"Window {i + 1} was at {homes[i]} and is now at {now}.");
        }
    }

    private static async Task EscapeStopsBinding(Session app)
    {
        var one = await app.OpenAsync(app.Folder("escape/one", "a.txt"), 60, 60);
        var two = await app.OpenAsync(app.Folder("escape/two", "b.txt"), 540, 60, 460);
        await ClickAsync(two, "BindButton");
        await WaitAsync(() => app.Host.IsBinding, "binding to start");
        await Input.PressAsync(Key.Escape);
        await WaitAsync(() => !app.Host.IsBinding, "binding to stop");
        await ClickRowAsync(one.Pane, "a.txt");
        Check(app.Group is null && Selected(one.Pane) is ["a.txt"], "The click after Escape did not go to the file list.");
    }

    private static async Task BindGroups(Session app)
    {
        await app.GatherAsync(PaneLayout.Columns(2), app.Folder("groups/a"), app.Folder("groups/b"));
        await app.GatherAsync(PaneLayout.Columns(2), app.Folder("groups/c"), app.Folder("groups/d"));
        var groups = app.Host.Windows.OfType<GroupWindow>().ToList();
        Check(groups.Count == 2, $"There are {groups.Count} groups.");
        app.Host.ToggleBind(groups[0].Id);
        app.Host.Pick(groups[1]);
        await SettleAsync();
        Check(app.Group?.GetVisualDescendants().OfType<FolderPane>().Count() == 4, "The four folders are not in one window.");
    }

    private static async Task PaneSurvives(Session app)
    {
        var start = app.Folder("survives/start");
        app.Folder("survives/start/inner", "x.txt", "y.txt", "z.txt");
        var one = await app.OpenAsync(start, 60, 60);
        var two = await app.OpenAsync(app.Folder("survives/other", "b.txt"), 540, 60, 460);
        var pane = one.Pane;
        await ClickRowAsync(pane, "inner", count: 2);
        await WaitAsync(() => Names(pane).Contains("y.txt"), "the inner folder");
        await ClickRowAsync(pane, "y.txt");

        var group = await BindAsync(app, two, one);
        app.Host.CancelBind();
        Check(group.GetVisualDescendants().Contains(pane), "The pane was replaced.");
        Check(Selected(pane) is ["y.txt"], $"Selected in the group: {string.Join(", ", Selected(pane))}");
        await ClickAsync(pane, "DetachPaneButton");
        await WaitAsync(() => app.Folders.Count() == 2, "both windows");
        await SettleAsync();
        Check(Selected(pane) is ["y.txt"], $"Selected after detaching: {string.Join(", ", Selected(pane))}");
        await ClickAsync(pane, "BackButton");
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(pane)) == "start", "the folder before");
    }

    private static async Task MaximizedReturns(Session app)
    {
        var one = await app.OpenAsync(app.Folder("maximized/one"), 100, 80);
        var home = one.ReadBounds();
        one.WindowState = WindowState.Maximized;
        await SettleAsync();
        await SettleAsync();
        await app.GatherAsync(PaneLayout.Columns(2), app.Folder("maximized/one"), app.Folder("maximized/two"));
        app.Host.DetachGroup(app.Group!.Id);
        await SettleAsync();
        await SettleAsync();

        var back = app.Folders.Single(f => f.Id == one.Id);
        Check(back.WindowState == WindowState.Maximized, $"The window came back {back.WindowState}.");
        back.WindowState = WindowState.Normal;
        await SettleAsync();
        await SettleAsync();
        Check(back.ReadBounds() == home, $"It was at {home} before and is now at {back.ReadBounds()}.");
    }

    private static async Task DragMoves(Session app)
    {
        var from = app.Folder("drag/from", "moved", "stays");
        var to = app.Folder("drag/to", "there");
        var target = await app.OpenAsync(to, 620, 60);
        var source = await app.OpenAsync(from, 60, 60);
        await Input.DragAsync(await RowAsync(source.Pane, "moved"), CenterOf(List(target.Pane)));
        await WaitAsync(() => File.Exists(Path.Combine(to, "moved")), "the file to arrive");
        await WaitAsync(() => Names(source.Pane) is ["stays"], "the source list to follow");
        Check(!File.Exists(Path.Combine(from, "moved")), "The file was copied instead of moved.");
    }

    private static async Task DragSelection(Session app)
    {
        var from = app.Folder("many/from", "a", "b", "c");
        var to = app.Folder("many/to");
        var target = await app.OpenAsync(to, 620, 60);
        var source = await app.OpenAsync(from, 60, 60);
        List(source.Pane).SelectedItems!.Add(source.Pane.VisibleItems[0]);
        List(source.Pane).SelectedItems!.Add(source.Pane.VisibleItems[2]);
        await Input.DragAsync(await RowAsync(source.Pane, "a"), CenterOf(List(target.Pane)));
        await WaitAsync(() => Directory.GetFiles(to).Length == 2, "both files to arrive");
        await WaitAsync(() => Names(source.Pane) is ["b"], "the source list to follow");
    }

    private static async Task ClickCollapsesSelection(Session app)
    {
        var window = await app.OpenAsync(app.Folder("collapse", "a", "b", "c"), 60, 60);
        await ClickRowAsync(window.Pane, "a");
        await Input.PressAsync(Key.A, Command);
        Check(Selected(window.Pane).Count == 3, $"Select all selected {Selected(window.Pane).Count} files.");
        await Input.PressAsync(Key.C);
        Check(Selected(window.Pane) is ["c"], $"Typing c selected: {string.Join(", ", Selected(window.Pane))}");
        await Input.PressAsync(Key.A, Command);
        await ClickRowAsync(window.Pane, "b");
        Check(Selected(window.Pane) is ["b"], $"Selected: {string.Join(", ", Selected(window.Pane))}");
    }

    private static async Task DropOnFolder(Session app)
    {
        var dir = app.Folder("into", "file");
        app.Folder("into/box");
        var window = await app.OpenAsync(dir, 60, 60);
        await Input.DragAsync(await RowAsync(window.Pane, "file"), await RowAsync(window.Pane, "box"));
        await WaitAsync(() => File.Exists(Path.Combine(dir, "box", "file")), "the file to be in the folder");

        // Let go where it started: nothing may happen, least of all an error.
        await Input.DragAsync(await RowAsync(window.Pane, "box"), await RowAsync(window.Pane, "box") + new PixelPoint(40, 0));
        Check(!window.Pane.Find<UserControl>("ErrorBar")!.IsVisible, "Dropping a folder on itself shows an error.");
    }

    private static async Task KeysAfterRefresh(Session app)
    {
        var dir = app.Folder("changing", "a", "b");
        var window = await app.OpenAsync(dir, 60, 60);
        await ClickRowAsync(window.Pane, "b");
        for (var i = 0; i < 4; i++)
        {
            File.AppendAllText(Path.Combine(dir, "b"), new string('x', 2000));
            await Task.Delay(700);
        }

        File.Move(Path.Combine(dir, "a"), Path.Combine(dir, "c"));
        await WaitAsync(() => Names(window.Pane) is ["b", "c"], "the renamed neighbour");
        await SettleAsync();
        Check(Selected(window.Pane) is ["b"], "The selection was lost.");
        await RenameBoxOpensAsync();

        // Now the selected row itself has to move: sorted by size, the smallest file becomes the largest.
        await Input.ClickAsync(CenterOf(Find<Button>(window.Pane, "SizeHeader")));
        await WaitAsync(() => Names(window.Pane) is ["c", "b"], "the order by size");
        await ClickRowAsync(window.Pane, "c");
        File.AppendAllText(Path.Combine(dir, "c"), new string('x', 20000));
        await WaitAsync(() => Names(window.Pane) is ["b", "c"], "the selected row to move");
        await SettleAsync();
        Check(Selected(window.Pane) is ["c"], "The selection was lost when the row moved.");
        await RenameBoxOpensAsync();

        async Task RenameBoxOpensAsync()
        {
            await Input.PressAsync(Key.F2);
            await WaitAsync(() => window.OwnedWindows.Count == 1, "the rename box");
            await Input.PressAsync(Key.Escape);
            await WaitAsync(() => window.OwnedWindows.Count == 0, "the rename box to close");
        }
    }

    private static async Task SecondMonitor(Session app)
    {
        var probe = await app.OpenAsync(app.Folder("monitors/left"), 60, 60);
        var screens = probe.Screens.All;
        Console.WriteLine($"       {screens.Count} monitor(s): {string.Join(", ", screens.Select(s => $"{s.WorkingArea} x{s.Scaling}"))}");
        if (screens.Count < 2)
            return;

        var second = screens.First(s => !s.WorkingArea.Contains(probe.Position));

        var corner = second.WorkingArea.TopLeft;
        var other = await app.OpenAsync(app.Folder("monitors/right"), corner.X + 80, corner.Y + 60);
        var home = other.ReadBounds();
        Check(second.Bounds.Contains(new PixelPoint(home.X, home.Y)), $"The window is not on the second monitor: {home}.");
        var group = await BindAsync(app, probe, other);
        app.Host.CancelBind();
        await ClickAsync(group, "MaximiseButton");
        await SettleAsync();
        await ClickAsync(group, "MaximiseButton");
        await SettleAsync();
        await ClickAsync(group, "DetachAllButton");
        await WaitAsync(() => app.Folders.Count() == 2, "both windows");
        await SettleAsync();
        var now = app.Folders.Single(f => f.Id == other.Id).ReadBounds();
        Check(now == home, $"It was at {home} and is now at {now}.");
    }

    private static async Task LargeFolder(Session app)
    {
        var dir = app.Folder("large", Enumerable.Range(0, 10000).Select(i => $"file{i:D5}.txt").ToArray());
        var window = await app.OpenAsync(app.Folder("large-start"), 60, 60);
        var longest = TimeSpan.Zero;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // Runs whenever the window has time to react; a long gap is a moment in which it hung.
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Input, (_, _) =>
        {
            longest = watch.Elapsed > longest ? watch.Elapsed : longest;
            watch.Restart();
        });
        timer.Start();

        async Task<string> MeasureAsync(Action action, Func<bool> done, string what)
        {
            longest = TimeSpan.Zero;
            var total = System.Diagnostics.Stopwatch.StartNew();
            action();
            await WaitAsync(done, what);
            var elapsed = total.ElapsedMilliseconds;
            await SettleAsync();
            Check(longest < TimeSpan.FromSeconds(1), $"{what}: the window hung for {longest.TotalMilliseconds:F0} ms.");
            return $"{what} {elapsed} ms (longest pause {longest.TotalMilliseconds:F0} ms)";
        }

        var filter = window.Pane.Find<TextBox>("FilterBox")!;
        var results = new[]
        {
            await MeasureAsync(() => window.Pane.NavigateTo(dir), () => window.Pane.VisibleItems.Count == 10000, "open"),
            await MeasureAsync(() => filter.Text = "99", () => window.Pane.VisibleItems.Count < 1000, "filter"),
            await MeasureAsync(() => filter.Text = "", () => window.Pane.VisibleItems.Count == 10000, "clear the filter"),
            await MeasureAsync(() => Find<Button>(window.Pane, "NameHeader").RaiseEvent(new(Button.ClickEvent)), () => window.Pane.VisibleItems[0].Name == "file09999.txt", "sort backwards"),
            await MeasureAsync(() => File.WriteAllText(Path.Combine(dir, "zzz"), ""), () => window.Pane.VisibleItems.Count == 10001, "new file")
        };
        timer.Stop();
        Console.WriteLine($"       {string.Join(", ", results)}");
    }

    private static async Task ForeignResize(Session app)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var window = await app.OpenAsync(app.Folder("resized", "a"), 60, 60);
        var hwnd = window.TryGetPlatformHandle()!.Handle;
        // Keeps a layout due at any time, as a busy list does.
        var busy = new DispatcherTimer(TimeSpan.FromMilliseconds(1), DispatcherPriority.Render, (_, _) => window.InvalidateMeasure());
        busy.Start();
        using var stop = new Defer(busy.Stop);
        for (var i = 0; i < 25; i++)
        {
            var (width, height) = (500 + i % 2 * 200, 400 + i % 2 * 100);
            await Task.Run(() => Input.SetWindowPos(hwnd, IntPtr.Zero, 60 + i, 60, width, height, 0x14));
            await Task.Delay(120);
            Input.GetWindowRect(hwnd, out var now);
            Check(now.Right - now.Left == width && now.Bottom - now.Top == height,
                $"Resize {i + 1} to {width} x {height} was undone: {now.Right - now.Left} x {now.Bottom - now.Top}.");
        }
    }

    private sealed class Defer(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static async Task NarrowPanes(Session app)
    {
        var one = await app.OpenAsync(app.Folder("narrow/one"), 40, 40, 460);
        var two = await app.OpenAsync(app.Folder("narrow/two"), 520, 40, 460);
        var group = await BindAsync(app, two, one);
        app.Host.CancelBind();
        group.ShowAt(new WindowBounds(60, 60, (int)(440 * group.DesktopScaling), 400));
        await SettleAsync();
        await app.ScreenshotAsync("narrow");
        foreach (var pane in group.GetVisualDescendants().OfType<FolderPane>())
        {
            Rect Place(string name)
            {
                var control = pane.Find<Control>(name)!;
                return new Rect(control.TranslatePoint(default, pane)!.Value, control.Bounds.Size);
            }

            var (left, address, right) = (Place("NavTools"), Place("AddressBox"), Place("PaneTools"));
            Check(left.Right <= address.X && address.Right <= right.X && right.Right <= pane.Bounds.Width && address.Width > 20,
                $"In a pane of {pane.Bounds.Width:F0}: {left} | {address} | {right}");
        }
    }

    private static async Task ErrorIsAccessible(Session app)
    {
        var window = await app.OpenAsync(app.Folder("error"), 60, 60);
        window.Pane.ReportError("something broke", "Title");
        await SettleAsync();
        var bar = ControlAutomationPeer.CreatePeerForElement(window.Pane.Find<UserControl>("ErrorBar")!);
        var texts = Descendants(bar).Where(p => p.GetAutomationControlType() == AutomationControlType.Text).Select(p => p.GetName());
        Check(bar.IsControlElement() && texts.SequenceEqual(["Title", "something broke"]), "The error is hidden from accessibility tools.");
        await ClickAsync(window.Pane, "CloseErrorButton");
        await WaitAsync(() => !window.Pane.Find<UserControl>("ErrorBar")!.IsVisible, "the error to be dismissed");
    }

    private static IEnumerable<AutomationPeer> Descendants(AutomationPeer peer) => peer.GetChildren().SelectMany(c => Descendants(c).Prepend(c));

    private static async Task WalkFolders(Session app)
    {
        var dir = app.Folder("walk");
        app.Folder("walk/a/b", "deep.txt");
        var window = await app.OpenAsync(dir, 60, 60);
        await ClickRowAsync(window.Pane, "a", count: 2);
        await WaitAsync(() => Names(window.Pane) is ["b"], "folder a");
        await Input.PressAsync(Key.Down);
        await WaitAsync(() => Selected(window.Pane) is ["b"], "the arrow key to select the first row");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => Names(window.Pane) is ["deep.txt"], "folder b");
        await Input.PressAsync(Key.Back);
        await WaitAsync(() => Names(window.Pane) is ["b"], "folder a again");
    }

    private static async Task RenameWithEnter(Session app)
    {
        var dir = app.Folder("rename");
        app.Folder("rename/old", "inside.txt");
        var window = await app.OpenAsync(dir, 60, 60);
        await ClickRowAsync(window.Pane, "old");
        await Input.PressAsync(Key.F2);
        await WaitAsync(() => window.OwnedWindows.Count == 1, "the rename box");
        await SettleAsync();
        await app.ScreenshotAsync("rename");
        await Input.PressAsync(Key.X); // Replaces the selected name
        var typed = window.OwnedWindows[0].GetVisualDescendants().OfType<TextBox>().Single().Text;
        Check(typed is "x" or "X", $"Typing x over the selected name gave '{typed}'."); // X while Caps Lock is on
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => Names(window.Pane) is [var name] && name == typed, "the new name");
        await Task.Delay(500);
        Check(PathResolver.NameOf(DirectoryOf(window.Pane)) == "rename", "Enter also opened the folder.");
        Check(Selected(window.Pane) is [var selected] && selected == typed, "The renamed folder is not selected.");
    }

    private static async Task RenameSeveral(Session app)
    {
        // scan2 before scan10: names with numbers go by the number, and the batch numbers them in that order.
        var dir = app.Folder("batch", "scan10.pdf", "scan2.pdf");
        app.Folder("batch/kept");
        var window = await app.OpenAsync(dir, 60, 60);
        await WaitAsync(() => Names(window.Pane) is ["kept", "scan2.pdf", "scan10.pdf"], "scan2 before scan10");

        // A folder in the selection: nothing opens, and the user is told to leave it out.
        await ClickRowAsync(window.Pane, "kept");
        await Input.PressAsync(Key.Down, KeyModifiers.Shift);
        await WaitAsync(() => Selected(window.Pane).Count == 2, "a folder and a file to be selected");
        await Input.PressAsync(Key.F2);
        await WaitAsync(() => Find<Control>(window.Pane, "ErrorBar").IsVisible, "the message about folders");
        Check(window.OwnedWindows.Count == 0, "The batch rename opened with a folder selected.");
        Check(Find<TextBlock>(window.Pane, "ErrorMessage").Text?.Contains("files", StringComparison.Ordinal) == true, "The message does not say why.");

        // Two files: numbered in the order shown.
        async Task<Window> OpenRename()
        {
            await ClickRowAsync(window.Pane, "scan2.pdf");
            await Input.PressAsync(Key.Down, KeyModifiers.Shift);
            await WaitAsync(() => Selected(window.Pane).Count == 2 && !Selected(window.Pane).Contains("kept"), "both files to be selected");
            await Input.PressAsync(Key.F2);
            await WaitAsync(() => window.OwnedWindows.Count == 1, "the batch rename");
            await SettleAsync();
            return window.OwnedWindows[0];
        }

        var dialog = await OpenRename();
        Check(!Find<Button>(dialog, "AcceptButton").IsEnabled, "Rename is possible without a pattern.");
        await Input.TypeAsync("HD##");
        await WaitAsync(() => Find<TextBox>(dialog, "PatternBox").Text == "HD##", "the pattern");
        await WaitAsync(() => Find<Button>(dialog, "AcceptButton").IsEnabled, "Rename to be possible");
        await app.ScreenshotAsync("rename-several");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => Names(window.Pane) is ["kept", "HD01.pdf", "HD02.pdf"], "the numbered files");
        Check(File.ReadAllText(Path.Combine(dir, "HD01.pdf")) == "scan2.pdf" && File.ReadAllText(Path.Combine(dir, "HD02.pdf")) == "scan10.pdf", "The numbers do not follow the order shown.");

        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => Names(window.Pane) is ["kept", "scan2.pdf", "scan10.pdf"], "the old names after Ctrl+Z");
        Check(File.ReadAllText(Path.Combine(dir, "scan2.pdf")) == "scan2.pdf", "Ctrl+Z mixed up the files.");

        // Going on from where an earlier batch ended, with a third digit when the numbers need it.
        dialog = await OpenRename();
        await Input.TypeAsync("HD##");
        await WaitAsync(() => Find<TextBox>(dialog, "PatternBox").Text == "HD##", "the pattern");
        Find<NumericUpDown>(dialog, "StartBox").Value = 99;
        await WaitAsync(() => Find<TextBlock>(dialog, "RenameSummary").Text?.StartsWith("2 of 2", StringComparison.Ordinal) == true, "the preview from 99");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => Names(window.Pane) is ["kept", "HD99.pdf", "HD100.pdf"], "the files numbered from 99");
        Check(File.ReadAllText(Path.Combine(dir, "HD99.pdf")) == "scan2.pdf", "The first file did not get the start number.");
    }

    private static async Task CopyCutPaste(Session app)
    {
        var from = app.Folder("clip/from", "copied", "cut");
        var to = app.Folder("clip/to");
        var target = await app.OpenAsync(to, 620, 60);
        var source = await app.OpenAsync(from, 60, 60);

        await ClickRowAsync(source.Pane, "copied");
        await Input.PressAsync(Key.C, Command);
        await Task.Delay(300);
        await Input.ClickAsync(CenterOf(List(target.Pane)));
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Names(target.Pane) is ["copied"], "the copied file");
        Check(File.Exists(Path.Combine(from, "copied")), "Copying removed the original.");

        await ClickRowAsync(source.Pane, "cut");
        await Input.PressAsync(Key.X, Command);
        await Task.Delay(300);
        await Input.ClickAsync(CenterOf(List(target.Pane)));
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Names(target.Pane) is ["copied", "cut"], "the cut file");
        await WaitAsync(() => Names(source.Pane) is ["copied"], "the original to be gone");
    }

    private static async Task CreateAndDelete(Session app)
    {
        var dir = app.Folder("create", "keep");
        var window = await app.OpenAsync(dir, 60, 60);
        await ClickRowAsync(window.Pane, "keep");
        await Input.PressAsync(Key.N, Command | KeyModifiers.Shift);
        await WaitAsync(() => Selected(window.Pane) is ["New folder"], "the new folder to be selected");
        // On Windows the real bin would be used, so only do that where nobody lives.
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("CI") is null)
            return;
        await Input.PressAsync(Key.Delete);
        await WaitAsync(() => Names(window.Pane) is ["keep"], "the folder to be gone");
        Check(!window.Pane.Find<UserControl>("ErrorBar")!.IsVisible, window.Pane.Find<TextBlock>("ErrorMessage")!.Text ?? "");
        if (OperatingSystem.IsLinux())
        {
            var trash = Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME")!, "Trash");
            Check(Directory.Exists(Path.Combine(trash, "files", "New folder")), "The folder is not in the bin.");
            var info = File.ReadAllText(Path.Combine(trash, "info", "New folder.trashinfo"));
            Check(info.Contains($"Path={dir}/New%20folder", StringComparison.Ordinal), $"The bin does not know where it came from: {info}");
        }
    }

    private static async Task UndoKeepsReplacement(Session app)
    {
        var from = app.Folder("undo-safe/from", "a", "b");
        var to = app.Folder("undo-safe/to");
        var window = await app.OpenAsync(to, 60, 60);
        var a = Path.Combine(from, "a");
        var b = Path.Combine(from, "b");
        var report = await app.Host.Files.TransferAsync([a, b], to, move: true, "", 0);
        Check(report.Error is null, "The test move failed: " + report.Error);
        File.Delete(Path.Combine(to, "a"));
        File.WriteAllText(Path.Combine(to, "a"), "FOREIGN");
        File.WriteAllText(b, "blocker");
        await WaitAsync(() => Names(window.Pane).Contains("b"), "the moved items to appear");
        await ClickRowAsync(window.Pane, "b");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => Find<UserControl>(window.Pane, "ErrorBar").IsVisible, "the refused undo to be reported");
        Check(File.ReadAllText(Path.Combine(to, "a")) == "FOREIGN" && File.ReadAllText(b) == "blocker", "Undo touched a replacement or blocker.");
        Check(app.Host.History.Latest is MovedStep { Items.Count: 2 }, "Refused items were lost from history.");
        File.Delete(b);
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => File.Exists(b) && !File.Exists(Path.Combine(to, "b")), "only the unblocked original to go home");
        Check(File.ReadAllText(b) == "b" && File.ReadAllText(Path.Combine(to, "a")) == "FOREIGN", "Retry touched the replacement.");
        await WaitAsync(() => app.Host.History.Latest is MovedStep { Items.Count: 1 }, "only the refused replacement to remain pending");
    }

    private static async Task UndoFileWork(Session app)
    {
        var from = app.Folder("undo/from", "copied", "moved");
        var to = app.Folder("undo/to", "there");
        var target = await app.OpenAsync(to, 620, 60);
        var source = await app.OpenAsync(from, 60, 60);

        async Task UndoAsync(FolderWindow where)
        {
            await Input.ClickAsync(CenterOf(List(where.Pane)));
            await Input.PressAsync(Key.Z, Command);
        }

        // A copy goes, the original stays.
        await ClickRowAsync(source.Pane, "copied");
        await Input.PressAsync(Key.C, Command);
        await Task.Delay(300);
        await Input.ClickAsync(CenterOf(List(target.Pane)));
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Names(target.Pane) is ["copied", "there"], "the copy");
        await UndoAsync(target);
        await WaitAsync(() => Names(target.Pane) is ["there"], "the copy to be taken back");
        Check(File.Exists(Path.Combine(from, "copied")), "Undoing the copy removed the original.");

        // A move goes home, even when Ctrl+Z is pressed in the other window.
        await ClickRowAsync(source.Pane, "moved");
        await Input.PressAsync(Key.X, Command);
        await Task.Delay(300);
        await Input.ClickAsync(CenterOf(List(target.Pane)));
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Names(source.Pane) is ["copied"], "the move");
        await WaitAsync(() => app.Host.History.Latest is MovedStep, $"the move to be in the history, not {app.Host.History.Latest?.Description ?? "nothing"}");
        await UndoAsync(source);
        await WaitAsync(() => Names(source.Pane) is ["copied", "moved"] && Names(target.Pane) is ["there"], "the file to move back");

        // A new folder goes to the bin.
        await ClickRowAsync(target.Pane, "there");
        await Input.PressAsync(Key.N, Command | KeyModifiers.Shift);
        await WaitAsync(() => Selected(target.Pane) is ["New folder"], "the new folder");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => Names(target.Pane) is ["there"], "the new folder to be taken back");

        // Only Windows' bin gives things back, and on a computer where somebody lives its bin is left alone.
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("CI") is null)
            return;
        await ClickRowAsync(target.Pane, "there");
        await Input.PressAsync(Key.Delete);
        await WaitAsync(() => Names(target.Pane).Count == 0, "the delete");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => Names(target.Pane) is ["there"], "the file to come back from the bin");
        Check(File.Exists(Path.Combine(to, "there")), "The file is not back.");
    }

    private static async Task TypeToSelect(Session app)
    {
        var dir = app.Folder("type", "apple.txt", "banana.txt", "blue.txt", "cherry.txt");
        var window = await app.OpenAsync(dir, 60, 60);
        await ClickRowAsync(window.Pane, "cherry.txt");
        await Input.PressAsync(Key.B);
        await WaitAsync(() => Selected(window.Pane) is ["banana.txt"], "the first name with b");
        await Input.PressAsync(Key.L);
        await WaitAsync(() => Selected(window.Pane) is ["blue.txt"], "the name that starts with bl");
        await Task.Delay(1500);
        await Input.PressAsync(Key.A);
        await WaitAsync(() => Selected(window.Pane) is ["apple.txt"], "a new search after a pause");
    }

    private static async Task AddressSteps(Session app)
    {
        var deep = app.Folder("steps/middle/deep");
        var window = await app.OpenAsync(deep, 60, 60, 720);
        var crumbs = Find<CrumbBar>(window.Pane, "Crumbs");
        string StepName(Button b) => Avalonia.Automation.AutomationProperties.GetName(b) ?? "";
        await WaitAsync(() => crumbs.IsEffectivelyVisible && crumbs.Children.OfType<Button>().Any(b => StepName(b) == "middle"), "the steps");
        await app.ScreenshotAsync("steps");
        var middle = crumbs.Children.OfType<Button>().Single(b => StepName(b) == "middle");
        await Input.ClickAsync(CenterOf(middle));
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(window.Pane)) == "middle", "the step to be opened");

        // Beside the last step the user can type.
        await WaitAsync(() => crumbs.Children.OfType<Button>().LastOrDefault() is { } last && StepName(last) == "middle", "the steps of the new folder");
        Check(crumbs.Children.OfType<Button>().Any(b => ((TextBlock)b.Content!).Text!.Contains('_')), "A name with an underscore lost it.");
        await Input.ClickAsync(crumbs.PointToScreen(new Point(crumbs.Bounds.Width - 12, crumbs.Bounds.Height / 2)));
        var box = Find<TextBox>(window.Pane, "AddressBox");
        await WaitAsync(() => box.IsKeyboardFocusWithin && !crumbs.IsVisible, "the box to be typed in");
        Check(box.SelectionEnd - box.SelectionStart == box.Text!.Length, "The whole path should be chosen, ready to be replaced.");
        await Input.PressAsync(Key.Escape);
        await WaitAsync(() => crumbs.IsVisible && !box.IsKeyboardFocusWithin, "the steps to come back");
    }

    private static async Task AddressSuggestions(Session app)
    {
        var root = app.Folder("suggest");
        foreach (var name in new[] { "alpha", "alpine", "beta" })
            app.Folder($"suggest/{name}");
        var window = await app.OpenAsync(root, 60, 60, 720);
        await ClickAsync(window.Pane, "UpButton");
        await WaitAsync(() => !PathResolver.Comparer.Equals(DirectoryOf(window.Pane), root), "the parent folder");
        await Input.ClickAsync(CenterOf(List(window.Pane)));
        await Input.PressAsync(Key.L, Command);
        var box = Find<TextBox>(window.Pane, "AddressBox");
        await WaitAsync(() => box.IsKeyboardFocusWithin, "the address box");
        await Input.TypeAsync(Path.Combine(root, "al"));
        var popup = window.Pane.GetLogicalDescendants().OfType<Popup>().Single(p => p.Name == "SuggestionPopup");
        var list = (ListBox)((Border)popup.Child!).Child!;
        await WaitAsync(() => popup.IsOpen && list.ItemsSource is List<string> { Count: 2 }, "two suggestions");
        await app.ScreenshotAsync("suggestions");
        await Input.PressAsync(Key.Tab);
        await WaitAsync(() => box.Text == Path.Combine(root, "alpha") + Path.DirectorySeparatorChar, "the path to be completed");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(window.Pane)) == "alpha", "the completed folder to open");
        Check(!popup.IsOpen, "The suggestions stayed open.");
    }

    private static async Task ThisPc(Session app)
    {
        var window = await app.OpenAsync(app.Folder("pc"), 60, 60, 720);
        await Input.ClickAsync(CenterOf(List(window.Pane)));
        await Input.PressAsync(Key.L, Command);
        await Input.TypeAsync("This PC");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => (window.Title ?? "").StartsWith("This PC", StringComparison.Ordinal) && Names(window.Pane).Count > 0, "the drives");
        Check(!Find<Button>(window.Pane, "UpButton").IsEnabled, "There is nothing above This PC.");
        await app.ScreenshotAsync("this-pc");
        if (!OperatingSystem.IsWindows())
            return;

        var system = Path.GetPathRoot(Environment.SystemDirectory)!;
        window.Pane.NavigateTo(system);
        await WaitAsync(() => PathResolver.Comparer.Equals(DirectoryOf(window.Pane), system), "the system drive");
        await ClickAsync(window.Pane, "UpButton");
        await WaitAsync(() => (window.Title ?? "").StartsWith("This PC", StringComparison.Ordinal), "This PC above the drive");
        Check(Names(window.Pane).Any(n => n.Contains($"({system.TrimEnd('\\')})", StringComparison.Ordinal)), $"The drive is not listed: {string.Join(", ", Names(window.Pane))}");
        await WaitAsync(() => Selected(window.Pane) is [var drive] && drive.Contains($"({system.TrimEnd('\\')})", StringComparison.Ordinal), "the drive just left to be chosen");
    }

    private static async Task ExplorerKeys(Session app)
    {
        var inner = app.Folder("keys2/inner", "x.txt");
        var window = await app.OpenAsync(inner, 60, 60, 720);
        await ClickRowAsync(window.Pane, "x.txt");
        await Input.PressAsync(Key.Up, KeyModifiers.Alt);
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(window.Pane)) == "keys2", "Alt+Up");
        // Up chooses the folder just left, as Explorer does; Back and Forward choose nothing.
        await WaitAsync(() => Selected(window.Pane) is ["inner"], "the folder just left to be chosen");
        await Input.PressAsync(Key.Left, KeyModifiers.Alt);
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(window.Pane)) == "inner", "Alt+Left");
        await Input.PressAsync(Key.Right, KeyModifiers.Alt);
        await WaitAsync(() => PathResolver.NameOf(DirectoryOf(window.Pane)) == "keys2", "Alt+Right");
        await SettleAsync();
        Check(Selected(window.Pane).Count == 0, $"Forward chose {string.Join(", ", Selected(window.Pane))}.");
        await Input.PressAsync(Key.L, Command);
        await WaitAsync(() => Find<TextBox>(window.Pane, "AddressBox").IsKeyboardFocusWithin, "Ctrl+L");
    }

    private static async Task KeyTableChanges(Session app)
    {
        var dir = app.Folder("keytable", "a.txt");
        var window = await app.OpenAsync(dir, 60, 60, 760);
        try
        {
            var table = await OpenKeyTableAsync(window);
            var filterRow = table.GetVisualDescendants().OfType<DockPanel>().Single(d => d.Name == "KeyRowfilter");
            await Input.ClickAsync(CenterOf(Find<KeyBox>(filterRow, "AddKeyBox")));
            await Input.PressAsync(Key.F9);
            await WaitAsync(() => app.Host.Keys.ActionAt(new Shortcut(0, 0x78)) == KeyTable.Filter, "F9 to filter");
            await SettleAsync();
            await app.ScreenshotAsync("key-table");
            Check(WorkspaceStorage.Load().Keys.GetValueOrDefault(KeyTable.Filter)?.Contains("F9") == true, "The new key is not saved.");

            // Another action's key is refused, and said why.
            await SettleAsync();
            filterRow = table.GetVisualDescendants().OfType<DockPanel>().Single(d => d.Name == "KeyRowfilter");
            filterRow.BringIntoView();
            await SettleAsync();
            await Input.ClickAsync(CenterOf(Find<KeyBox>(filterRow, "AddKeyBox")));
            await Input.PressAsync(Key.L, Command);
            await WaitAsync(() => Find<TextBlock>(table, "KeyTableFeedback").Text?.Contains("Type an address", StringComparison.Ordinal) == true, "the refusal");
            Check(app.Host.Keys.ActionAt(new Shortcut(Shortcut.Control, 'L')) == KeyTable.Address, "Ctrl+L was taken from the address.");
            window.HideSettings();

            await ClickRowAsync(window.Pane, "a.txt");
            await Input.PressAsync(Key.F9);
            await WaitAsync(() => Find<TextBox>(window.Pane, "FilterBox").IsKeyboardFocusWithin, "F9 to go to the filter");

            // A preset is warned about a key of FoldCall's windows.
            var preset = app.Host.SavePreset(window, "Keys");
            var (verdict, reason) = app.Host.SetKey(preset, new Shortcut(Shortcut.Control, 'L'));
            Check(verdict == ShortcutVerdict.Doubtful && reason?.Contains("Type an address", StringComparison.Ordinal) == true, $"The preset was told: {verdict} {reason}");
            app.Host.DeletePreset(preset.Id);

            table = await OpenKeyTableAsync(window);
            await Input.ClickAsync(CenterOf(Find<Button>(table, "ResetKeysfilter")));
            await WaitAsync(() => !app.Host.Keys.IsChanged(KeyTable.Filter), "the filter keys to be put back");
            Check(app.Host.Keys.ActionAt(new Shortcut(0, 0x78)) is null, "F9 still filters.");
        }
        finally
        {
            window.HideSettings();
            app.Host.Keys.Reset(KeyTable.Filter);
        }

        static async Task<Visual> OpenKeyTableAsync(GlassWindow window)
        {
            var panel = await OpenSettingsAsync(window);
            await Input.ClickAsync(CenterOf(Find<Button>(panel, "KeysButton")));
            await WaitAsync(() => window.KeysPanel is { IsOpen: true, Content: Visual }, "the key table to open");
            await SettleAsync();
            return (Visual)window.KeysPanel.Content!;
        }
    }

    private static async Task Vietnamese(Session app)
    {
        Texts.Use("vi", Languages.Available["vi"]);
        try
        {
            var dir = app.Folder("tiengviet", "a.txt", "b.txt");
            var window = await app.OpenAsync(dir, 60, 60, 760, 520);
            await WaitAsync(() => window.Pane.VisibleItems.Count == 2, "the files");
            Check(Find<Button>(window.Pane, "NameHeader").Content as string == "Tên", "The name column is not in Vietnamese.");
            Check(ToolTip.GetTip(Find<Button>(window.Pane, "BackButton")) as string == "Quay lại", "The back button is not in Vietnamese.");
            await ClickRowAsync(window.Pane, "a.txt");
            await WaitAsync(() => Find<TextBlock>(window, "StatusText").Text?.Contains("2 mục", StringComparison.Ordinal) == true, "the status in Vietnamese");

            var panel = await OpenSettingsAsync(window);
            var choice = Find<ComboBox>(panel, "LanguageChoice");
            Check(choice.SelectedItem as string == "Tiếng Việt", $"The language shown is {choice.SelectedItem}.");
            choice.BringIntoView();
            await SettleAsync();
            await app.ScreenshotAsync("vietnamese");
            choice.SelectedIndex = 0;
            await WaitAsync(() => Find<Button>(panel, "RestartButton").IsVisible, "the offer to restart");
            Check(WorkspaceStorage.Load().Language == Texts.English, "English is not saved for the next start.");
            window.HideSettings();

            await Input.ClickAsync(CenterOf(Find<Button>(await OpenSettingsAsync(window), "KeysButton")));
            await WaitAsync(() => window.KeysPanel is { IsOpen: true, Content: Visual }, "the key table to open");
            await SettleAsync();
            window.HideSettings();
            Check(Texts.Missed.Count == 0, "Not translated: " + string.Join(" | ", Texts.Missed));
        }
        finally
        {
            app.Host.SetLanguage("");
            Texts.Use(Texts.English, null);
        }
    }

    private static async Task SendToPane(Session app)
    {
        var (from, to) = (app.Folder("send/from", "one.txt", "two.txt"), app.Folder("send/to"));
        var group = await app.GatherAsync(PaneLayout.Columns(2), from, to);
        await SettleAsync();
        var panes = group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (left, right) = (panes.Single(p => DirectoryOf(p) == from), panes.Single(p => DirectoryOf(p) == to));

        await ClickRowAsync(left, "one.txt");
        await Input.PressAsync(Key.D2, KeyModifiers.Alt | KeyModifiers.Shift);
        await WaitAsync(() => File.Exists(Path.Combine(to, "one.txt")) && File.Exists(Path.Combine(from, "one.txt")), "the copy");
        await WaitAsync(() => Selected(right) is ["one.txt"], "the copy to be chosen where it arrived");

        // The name is taken now: Windows asks, and nothing arrives when its question is closed. The file that was
        // there is not chosen as if it had just come.
        await ClickRowAsync(right, "one.txt");
        right.Find<ListBox>("DetailsListView")!.SelectedItems!.Clear();
        await ClickRowAsync(left, "one.txt");
        await Input.PressAsync(Key.D2, KeyModifiers.Alt | KeyModifiers.Shift);
        await WaitAsync(() => Input.CloseWindowOfClass("OperationStatusWindow"), "Windows' question about the taken name", timeoutMs: 15000);
        await WaitAsync(() => group.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("Copied 0 of 1 item(s) to 2 (to): 1 stopped", StringComparison.Ordinal)),
            "the copy to be told as nothing copied");
        await SettleAsync();
        Check(Selected(right).Count == 0, $"{string.Join(", ", Selected(right))} was chosen although nothing arrived.");

        await ClickRowAsync(left, "two.txt");
        await Input.PressAsync(Key.D2, KeyModifiers.Alt);
        await WaitAsync(() => File.Exists(Path.Combine(to, "two.txt")) && !File.Exists(Path.Combine(from, "two.txt")), "the move");
        await WaitAsync(() => Selected(right) is ["two.txt"], "the moved file to be chosen where it arrived");

        await ClickRowAsync(left, "one.txt");
        await Input.PressAsync(Key.D3, KeyModifiers.Alt);
        await WaitAsync(() => group.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "StatusText" && (t.Text ?? "").Contains("no pane 3", StringComparison.Ordinal)), "the answer that there is no pane 3");
    }

    private static Task SendRenamedToPane(Session app) => SendRenamedToPane(app, move: false);

    private static Task MoveRenamedToPane(Session app) => SendRenamedToPane(app, move: true);

    private static async Task SendRenamedToPane(Session app, bool move)
    {
        // Two files of one name, found in two subfolders, into a pane that has that name already: Windows gives both copies
        // a new name without asking, and those are what the target chooses, never the file that was there.
        var from = Tree(app, move ? "renamed-move/from" : "renamed/from", "A/same.txt", "B/same.txt");
        var to = app.Folder(move ? "renamed-move/to" : "renamed/to");
        File.WriteAllText(Path.Combine(to, "same.txt"), "was there");
        var group = await app.GatherAsync(PaneLayout.Columns(2), from, to);
        await SettleAsync();
        var panes = group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (left, right) = (panes.Single(p => DirectoryOf(p) == from), panes.Single(p => DirectoryOf(p) == to));

        await SearchAsync(left, "same");
        await Input.PressAsync(Key.F, Command | KeyModifiers.Shift);
        await WaitAsync(() => Names(left) is ["same.txt", "same.txt"], "the two files found");
        await ClickRowAsync(left, "same.txt");
        await Input.PressAsync(Key.A, Command);
        await WaitAsync(() => Selected(left).Count == 2, "both found files to be chosen");
        await Input.PressAsync(Key.D2, move ? KeyModifiers.Alt : KeyModifiers.Alt | KeyModifiers.Shift);
        await WaitAsync(() => Directory.GetFiles(to).Length == 3, "two copies beside the file that was there", timeoutMs: 15000);
        var made = Directory.GetFiles(to).Select(Path.GetFileName).Where(n => n != "same.txt").Order(StringComparer.Ordinal).ToList();
        await WaitAsync(() => Selected(right).Order(StringComparer.Ordinal).SequenceEqual(made), $"the copies {string.Join(", ", made)} to be chosen");
        Check(!Selected(right).Contains("same.txt"), "The file that was there was chosen as if it had just come.");
        Check(File.ReadAllText(Path.Combine(to, "same.txt")) == "was there", "The file that was there was changed.");
        if (!move)
            return;

        // Each file goes home with Ctrl+Z, under its own name, and the one that was there stays.
        Check(!File.Exists(Path.Combine(from, "A", "same.txt")) && !File.Exists(Path.Combine(from, "B", "same.txt")), "The files were copied, not moved.");
        await ClickRowAsync(right, "same.txt");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => File.Exists(Path.Combine(from, "A", "same.txt")) && File.Exists(Path.Combine(from, "B", "same.txt")), "both files to go home", timeoutMs: 15000);
        Check(File.ReadAllText(Path.Combine(from, "A", "same.txt")) == "A/same.txt" && File.ReadAllText(Path.Combine(from, "B", "same.txt")) == "B/same.txt", "A file went home to the other folder.");
        Check(Directory.GetFiles(to).Select(Path.GetFileName).SequenceEqual(["same.txt"]) && File.ReadAllText(Path.Combine(to, "same.txt")) == "was there", "Ctrl+Z touched the file that was there, or left a moved one behind.");
    }

    private static async Task WindowsFileWork(Session app)
    {
        // The file work of the app as a pane asks for it, through Windows' own file operation; none of these brings a question.
        var root = Tree(app, "windows-file-work", "src/A/new.txt", "dst/A/old.txt", "x/same.txt", "y/same.txt", "dst/same.txt");
        string P(string way) => Path.Combine(root, way.Replace('/', Path.DirectorySeparatorChar));
        var files = app.Host.Files;
        var before = files.History.Latest;

        // A folder that goes into the folder of its name that is there.
        var report = await files.TransferAsync([P("src/A")], P("dst"), move: false, "", 0);
        Check(report.Error is null, $"A merge was told as a problem: {report.Error}");
        Check(report.Message == "Copied 1 item(s). 'A' went into the folder of that name there. Ctrl+Z cannot take this back.", $"The merge was told as '{report.Message}'.");
        Check(report.Arrived is [var folder] && folder == P("dst/A"), $"What arrived: {string.Join(", ", report.Arrived ?? [])}");
        Check(File.Exists(P("dst/A/new.txt")) && File.ReadAllText(P("dst/A/old.txt")) == "dst/A/old.txt", "The folders were not merged.");
        Check(ReferenceEquals(before, files.History.Latest), "Ctrl+Z got a step that would take the folder that was there.");

        // Two files of one name moved into a folder that has it: Windows names both anew, and those names are told and kept.
        report = await files.TransferAsync([P("x/same.txt"), P("y/same.txt")], P("dst"), move: true, "", 0);
        Check(report.Message == "Moved 2 item(s). 2 item(s) got another name there, as theirs was taken.", $"The move was told as '{report.Message}'.");
        var arrived = report.Arrived ?? [];
        Check(arrived.Count == 2 && arrived.All(File.Exists) && !arrived.Contains(P("dst/same.txt")), $"What arrived: {string.Join(", ", arrived)}");
        report = await files.UndoAsync(0);
        Check(report.Error is null, $"Ctrl+Z: {report.Error}");
        Check(File.ReadAllText(P("x/same.txt")) == "x/same.txt" && File.ReadAllText(P("y/same.txt")) == "y/same.txt", "A file did not go home, or went to the other folder.");
        Check(Directory.GetFiles(P("dst")).Select(Path.GetFileName).SequenceEqual(["same.txt"]) && File.ReadAllText(P("dst/same.txt")) == "dst/same.txt", "Ctrl+Z touched the file that was there.");
        Check(ReferenceEquals(before, files.History.Latest), "Ctrl+Z took more than the move.");

        // A source that is gone is told once.
        report = await files.TransferAsync([P("x/gone.txt"), P("x/same.txt")], P("src"), move: false, "", 0);
        Check(report.Error == "gone.txt: It is no longer there.", $"A gone source was told as '{report.Error}'.");
        await files.UndoAsync(0);
    }

    private static async Task StoppedInsideFolder(Session app)
    {
        var from = Tree(app, "stopped/from", "Big/a.txt", "Big/locked.txt", "Big/z.txt");
        var to = app.Folder("stopped/to");
        var group = await app.GatherAsync(PaneLayout.Columns(2), from, to);
        await SettleAsync();
        var left = group.GetVisualDescendants().OfType<FolderPane>().Single(p => DirectoryOf(p) == from);

        using (new FileStream(Path.Combine(from, "Big", "locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await ClickRowAsync(left, "Big");
            await Input.PressAsync(Key.D2, KeyModifiers.Alt | KeyModifiers.Shift);
            // Windows asks about the file in use; closing its window stops the copy there.
            await WaitAsync(() => File.Exists(Path.Combine(to, "Big", "a.txt")) && Input.CloseWindowOfClass("OperationStatusWindow"), "Windows' question about the file in use", timeoutMs: 15000);
            await WaitAsync(() => group.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("Copied 0 of 1 item(s) to 2 (to): 1 only in part", StringComparison.Ordinal)),
                "the folder to be counted as there in part");
        }

        var there = Directory.Exists(Path.Combine(to, "Big")) ? Directory.GetFiles(Path.Combine(to, "Big")).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList() : null;
        Check(there is not null && !there.Contains("locked.txt"), $"The folder was not left in part as expected: {(there is null ? "not there" : string.Join(", ", there))}.");
        Check(group.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("Only part of 'Big'", StringComparison.Ordinal)), "Where the folder is in part was not told.");
    }

    private static async Task JumpPanel(Session app)
    {
        // Three panes, the first two going together; the third has a file chosen.
        var root = Tree(app, "jump", "Hoa don/2026/a.txt", "Ban giao/x.txt", "Ban giao/y.txt", "Khach/2026/b.txt", "Khach/Khac/c.txt");
        var (bills, handed, clients) = (Path.Combine(root, "Hoa don"), Path.Combine(root, "Ban giao"), Path.Combine(root, "Khach"));
        var group = await app.GatherAsync(PaneLayout.Columns(3), bills, clients, handed);
        await SettleAsync();
        var panes = group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (first, second, third) = (panes.Single(p => DirectoryOf(p) == bills), panes.Single(p => DirectoryOf(p) == clients), panes.Single(p => DirectoryOf(p) == handed));
        Check(app.Host.Link(first.WindowId, second.WindowId), "The first two panes could not go together.");
        await group.ActivateAsync();
        await ClickRowAsync(third, "y.txt");
        string Where() => $"{DirectoryOf(first)} | {DirectoryOf(second)} | {DirectoryOf(third)}";
        var places = Where();

        Popup Panel() => first.GetVisualDescendants().OfType<Popup>().FirstOrDefault(p => p.Name == "JumpPanel" && p.IsOpen) ?? throw new TestFailure("The panel is not open.");
        async Task OpenPanel()
        {
            await ClickRowAsync(first, "2026");
            await Input.PressAsync(Key.G, Command);
            await WaitAsync(() => first.GetVisualDescendants().OfType<Popup>().Any(p => p.Name == "JumpPanel" && p.IsOpen), "the panel");
            await SettleAsync();
        }

        Control Line(string text) => Panel().Child!.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == text && t.IsEffectivelyVisible)
            ?? throw new TestFailure($"There is no line '{text}' in the panel: {string.Join(", ", Panel().Child!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}");
        ListBox TreeList() => Panel().Child!.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "JumpTree");
        Control TreeLine(string text) => TreeList().GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == text && t.IsEffectivelyVisible)
            ?? throw new TestFailure($"There is no folder '{text}' in the tree: {string.Join(", ", TreeList().GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}");
        bool InTree(string text) => TreeList().GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);

        // An open pane: that pane comes forward with the keyboard in it, and nothing moves.
        await OpenPanel();
        Line("Go to an open pane");
        await Input.ClickAsync(CenterOf(Line("Ban giao")));
        await WaitAsync(() => third.IsKeyboardFocusWithin, "the keyboard in the third pane");
        Check(Selected(third) is ["y.txt"], $"The chosen file in the third pane is {string.Join(", ", Selected(third))}.");
        Check(Where() == places, $"Something moved: {Where()}");
        Check(!first.GetVisualDescendants().OfType<Popup>().Any(p => p.Name == "JumpPanel" && p.IsOpen), "The panel stayed open.");

        // The tree only on request; opening a branch only looks.
        await OpenPanel();
        Check(!Panel().Child!.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "JumpTree").IsVisible, "The tree shows before it was asked for.");
        await Input.ClickAsync(CenterOf(Line("Browse other folders...")));
        await WaitAsync(() => InTree("Khach"), "the folders beside, in the tree");
        Button Expander(string name) => TreeLine(name).GetVisualAncestors().OfType<DockPanel>().First().Children.OfType<Button>().Single(b => b.Name == "ExpandButton");
        await Input.ClickAsync(CenterOf(Expander("Khach")));
        await WaitAsync(() => InTree("Khac"), "the branch to open");
        Check(Where() == places, $"Opening a branch moved a pane: {Where()}");
        await Input.ClickAsync(CenterOf(Expander("Khach")));
        await WaitAsync(() => !InTree("Khac"), "the branch to close");
        await Input.ClickAsync(CenterOf(Expander("Hoa don")));
        await WaitAsync(() => InTree("2026"), "the branch of Hoa don");
        await app.ScreenshotAsync("jump");
        Check(Where() == places, $"Opening a branch moved a pane: {Where()}");

        // A name: this pane goes there and the pane going with it follows; the panel closes.
        await Input.ClickAsync(CenterOf(TreeLine("2026")));
        await WaitAsync(() => DirectoryOf(first) == Path.Combine(bills, "2026"), $"the first pane in its 2026, not {Where()}");
        await WaitAsync(() => DirectoryOf(second) == Path.Combine(clients, "2026"), $"the linked pane in its 2026, not {Where()}");
        Check(DirectoryOf(third) == handed, $"The third pane moved: {Where()}");
        await WaitAsync(() => !first.GetVisualDescendants().OfType<Popup>().Any(p => p.Name == "JumpPanel" && p.IsOpen), "the panel to close after arriving");

        // Visited in this pane, and Escape leaves everything as it is.
        await ClickRowAsync(first, "a.txt");
        await Input.PressAsync(Key.G, Command);
        await WaitAsync(() => first.GetVisualDescendants().OfType<Popup>().Any(p => p.Name == "JumpPanel" && p.IsOpen), "the panel");
        await SettleAsync();
        Line("Visited in this pane");
        Line("Hoa don");
        places = Where();
        await Input.PressAsync(Key.Escape);
        await WaitAsync(() => !first.GetVisualDescendants().OfType<Popup>().Any(p => p.Name == "JumpPanel" && p.IsOpen), "Escape to close the panel");
        Check(Where() == places, $"Escape moved a pane: {Where()}");
    }

    private static async Task ReopenClosed(Session app)
    {
        var keep = await app.OpenAsync(app.Folder("reopen/keep"), 60, 60);
        var gone = app.Folder("reopen/gone");
        var closing = await app.OpenAsync(gone, 420, 140);
        var place = closing.ReadBounds();
        closing.Close();
        await WaitAsync(() => app.Folders.All(w => DirectoryOf(w.Pane) != gone), "the window to close");

        keep.Activate();
        await WaitAsync(() => keep.IsActive, "the other window");
        await Input.ClickAsync(CenterOf(List(keep.Pane)));
        await Input.PressAsync(Key.T, Command | KeyModifiers.Shift);
        await WaitAsync(() => app.Folders.Any(w => DirectoryOf(w.Pane) == gone), "the closed folder to come back");
        var back = app.Folders.Single(w => DirectoryOf(w.Pane) == gone);
        await SettleAsync();
        Check(back.ReadBounds() == place, $"It came back at {back.ReadBounds()}, not at {place}.");
    }

    private static async Task ListNamesFit(Session app)
    {
        const string stem = "FTH_Anti_Drift_Actor_Reception_And_Worldbuilding_Integration_v1";
        const string name = stem + ".md";
        const string extended = stem + ".a_much_longer_file_extension";
        var dir = app.Folder("list-names", name);
        var window = await app.OpenAsync(dir, 60, 60, 520, 500);
        var view = Find<Button>(window.Pane, "ViewToggleButton");
        view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await SettleAsync();
        view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await SettleAsync();
        window.Width = 360;
        await SettleAsync();
        var list = List(window.Pane);
        Check(list.Name == "ListListView", "The list view did not open.");
        var panel = (VirtualizingWrapPanel)list.ItemsPanelRoot!;
        TextBlock NameText(string file) => list.ContainerFromItem(window.Pane.VisibleItems.Single(i => i.Name == file))!
            .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("name"));
        bool Collapsed(string file) => NameText(file).TextLayout.TextLines.Any(line => line.HasCollapsed);

        var narrow = panel.TileSize.Width;
        Check(Collapsed(name), "The long name should be trimmed in the narrow pane.");
        window.Width = 1100;
        await SettleAsync();
        var wide = panel.TileSize.Width;
        Check(wide > narrow && !Collapsed(name), "Widening the pane did not reveal the complete filename.");
        Check(wide < list.Bounds.Width - 100, "A single column filled unused space instead of fitting its names.");

        File.WriteAllText(Path.Combine(dir, extended), "");
        await WaitAsync(() => window.Pane.VisibleItems.Count == 2, "the longer extension");
        await SettleAsync();
        Check(panel.TileSize.Width > wide && !Collapsed(extended), "The extension was not included in the column width.");
        File.Delete(Path.Combine(dir, extended));
        await WaitAsync(() => window.Pane.VisibleItems.Count == 1, "the long extension to disappear");
        await SettleAsync();
        Check(Math.Abs(panel.TileSize.Width - wide) < 1, "The column did not shrink after its longest name was removed.");

        window.Width = 360;
        await SettleAsync();
        Check(panel.TileSize.Width <= list.Bounds.Width && Collapsed(name), "The column did not fit the narrowed pane.");

        for (var i = 0; i < 4000; i++)
            File.WriteAllText(Path.Combine(dir, $"a{i:D4}.txt"), "");
        await WaitAsync(() => window.Pane.VisibleItems.Count == 4001, "the large list");
        window.Width = 1100;
        await SettleAsync();
        Check(Math.Abs(panel.TileSize.Width - wide) < 1, "An off-screen long name was not included in the width.");
        Check(list.GetRealizedContainers().Count() is > 5 and < 400, "The list created off-screen rows to measure their names.");

        list.SelectedIndex = 0;
        list.Focus();
        void Press(Key key) => list.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
        Press(Key.Down);
        Check(list.SelectedIndex == 1, "Down no longer moves down the column.");
        Press(Key.Right);
        Check(list.SelectedIndex > 2, "Right no longer moves to the next column.");
        Press(Key.End);
        await SettleAsync();
        Check(Selected(window.Pane) is [name] && !Collapsed(name), "End did not reveal the full name at the end of the list.");
        var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
        Check(scroller.Offset.X > 0 && list.GetRealizedContainers().Count() < 400, "Scrolling did not keep the list virtualized.");
    }

    private static async Task TilesAreVirtual(Session app)
    {
        var dir = app.Folder("tiles");
        for (var i = 0; i < 4000; i++)
            File.WriteAllText(Path.Combine(dir, $"{i:D4}.txt"), "");
        var window = await app.OpenAsync(dir, 60, 60);
        await WaitAsync(() => window.Pane.VisibleItems.Count == 4000, "all files");
        await ClickAsync(window.Pane, "ViewToggleButton");
        await SettleAsync();
        await app.ScreenshotAsync("tiles");
        var list = List(window.Pane);
        var tiles = list.GetRealizedContainers().Count();
        Check(tiles is > 5 and < 60, $"{tiles} tiles were created.");

        await ClickRowAsync(window.Pane, "0000.txt");
        await Input.PressAsync(Key.Right);
        Check(Selected(window.Pane) is ["0001.txt"], $"Right selected {string.Join(", ", Selected(window.Pane))}.");
        await Input.PressAsync(Key.Down);
        var below = Selected(window.Pane).Single();
        Check(string.CompareOrdinal(below, "0001.txt") > 0 && below != "0002.txt", $"Down selected {below}.");
        await Input.PressAsync(Key.End);
        await WaitAsync(() => Selected(window.Pane) is ["3999.txt"], "the last file");
        await SettleAsync();
        Check(list.ContainerFromItem(window.Pane.VisibleItems[^1]) is { } last && last.PointToScreen(default).Y < window.PointToScreen(new Point(0, window.ClientSize.Height)).Y, "The last file is not on screen.");
        Check(list.GetRealizedContainers().Count() < 60, "Scrolling left tiles behind.");
        File.Delete(Path.Combine(dir, "3999.txt"));
        await WaitAsync(() => window.Pane.VisibleItems.Count == 3999, "the list to follow a deletion");

        // The list: down a column and on to the next, sideways, and also only what is on screen.
        await ClickAsync(window.Pane, "ViewToggleButton");
        await SettleAsync();
        await app.ScreenshotAsync("list");
        list = List(window.Pane);
        Check(list.Name == "ListListView", $"The second click showed {list.Name}.");
        var rows = list.GetRealizedContainers().Count();
        Check(rows is > 5 and < 400, $"{rows} lines were created.");
        await ClickRowAsync(window.Pane, "0000.txt");
        await Input.PressAsync(Key.Down);
        Check(Selected(window.Pane) is ["0001.txt"], $"Down selected {string.Join(", ", Selected(window.Pane))}.");
        await Input.PressAsync(Key.Right);
        var beside = Selected(window.Pane).Single();
        Check(string.CompareOrdinal(beside, "0002.txt") > 0, $"Right selected {beside}.");
        var first = list.ContainerFromItem(window.Pane.VisibleItems[0])!;
        var second = list.ContainerFromItem(window.Pane.VisibleItems[1])!;
        Check(second.Bounds.Y > first.Bounds.Y && Math.Abs(second.Bounds.X - first.Bounds.X) < 1, "The second file is not below the first.");
        var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
        var before = scroller.Offset.X;
        await Input.WheelAsync(CenterOf(list), 3);
        await SettleAsync();
        Check(scroller.Offset.X > before, $"The wheel did not scroll the list sideways ({before} -> {scroller.Offset.X}).");
        await Input.PressAsync(Key.End);
        await WaitAsync(() => Selected(window.Pane) is ["3998.txt"], "the last file");
        await SettleAsync();
        Check(list.ContainerFromItem(window.Pane.VisibleItems[^1]) is { } end && end.PointToScreen(new Point(end.Bounds.Width, 0)).X <= window.PointToScreen(new Point(window.ClientSize.Width, 0)).X + 1, "The last file is not on screen.");
        Check(list.GetRealizedContainers().Count() < 400, "Scrolling left lines behind.");

        await ClickAsync(window.Pane, "ViewToggleButton");
        Check(List(window.Pane).Name == "DetailsListView", "The third click did not go back to the details.");
    }

    private static async Task DragSplitter(Session app)
    {
        await app.GatherAsync(PaneLayout.Columns(2), app.Folder("split/a"), app.Folder("split/b"));
        var splitter = app.Group!.GetVisualDescendants().OfType<PaneSplitter>().Single();
        var at = CenterOf(splitter);
        var pane = app.Group!.GetVisualDescendants().OfType<FolderPane>().First();
        var before = pane.Bounds.Width;
        await Input.DragAsync(at, new PixelPoint(at.X - 150, at.Y));
        var after = pane.Bounds.Width;
        Check(after < before - 60, $"The pane was {before:F0} wide and is now {after:F0}.");
        app.Group!.Rebuild();
        await SettleAsync();
        Check(Math.Abs(pane.Bounds.Width - after) < 2, $"Built again, the pane is {pane.Bounds.Width:F0} wide instead of {after:F0}.");
    }

    private static async Task RecordPreset(Session app)
    {
        var alone = app.Folder("preset/alone", "0");
        var start = await app.OpenAsync(app.Folder("preset/start", "1"), 40, 40, 460);
        // Wide enough for the new button at any scaling; it hides when the title bar is full.
        start.ShowAt(start.ReadBounds() with { Width = (int)(460 * start.DesktopScaling) });
        await SettleAsync();
        var home = start.ReadBounds();
        await ClickAsync(start, "RecordButton");
        await WaitAsync(() => app.Host.IsRecording, "recording to start");
        await app.OpenAsync(alone, 560, 420, 420, 300);
        await app.OpenAsync(app.Folder("preset/other", "2"), 480, 60, 460, 340);
        var group = await BindAsync(app, app.Folders.Single(f => f.IsActive), start);
        app.Host.CancelBind();
        group.ShowAt(new WindowBounds(60, 230, 700, 420));
        await SettleAsync();
        var place = group.ReadBounds();
        await ClickAsync(group, "RecordButton");
        Check(app.Host.Presets is [{ Items.Count: 2 }], $"Recorded {app.Host.Presets.Sum(b => b.Items.Count)} windows.");
        await app.ScreenshotAsync("preset");

        // The first press takes back what was just done.
        await ClickAsync(group, "PresetButton");
        await WaitAsync(() => app.Group is null && app.Folders.Count() == 1, "only the first window to remain");
        await SettleAsync();
        CheckHome();

        await ClickAsync(app.Folders.Single(), "PresetButton");
        await WaitAsync(() => app.Group is not null && app.Folders.Count() == 1, "the group and the folder beside it");
        await SettleAsync();
        Check(app.Group!.ReadBounds() == place, $"The group was at {place} and came to {app.Group.ReadBounds()}.");

        await app.Group!.ActivateAsync();
        await ClickAsync(app.Group!, "PresetButton");
        await WaitAsync(() => app.Group is null && app.Folders.Count() == 1, "only the first window to remain again");
        await SettleAsync();
        CheckHome();

        void CheckHome() => Check(app.Folders.Single().Id == start.Id && app.Folders.Single().ReadBounds() == home, $"It was at {home} and is now at {app.Folders.Single().ReadBounds()}.");
    }

    private static async Task PresetAfterChanges(Session app)
    {
        var (a, b, gone) = (app.Folder("odd/a"), app.Folder("odd/b"), app.Folder("odd/gone"));
        var stranger = await app.OpenAsync(app.Folder("odd/stranger"), 540, 60, 460);
        app.Host.ToggleRecording(stranger);
        var first = await app.OpenAsync(a, 40, 40, 460);
        var second = await app.OpenAsync(b, 300, 200, 460);
        await BindAsync(app, second, first);
        app.Host.CancelBind();
        await app.OpenAsync(gone, 500, 420, 420, 300);
        app.Host.ToggleRecording(stranger);
        var preset = app.Host.Presets.Single().Id;

        // Take one folder into another group, and delete one.
        app.Host.DetachGroup(app.Group!.Id);
        await WaitAsync(() => app.Folders.Count() == 4, "four windows");
        app.Folders.Single(f => DirectoryOf(f.Pane) == gone).Close();
        await SettleAsync();
        Directory.Delete(gone);
        await BindAsync(app, app.Folders.Single(f => f.Id == first.Id), app.Folders.Single(f => f.Id == stranger.Id));
        app.Host.CancelBind();

        app.Host.Press(preset);
        await WaitAsync(() => app.Group is { } g && Shows(g, a, b), "the group of the button");
        await SettleAsync();
        Check(app.Folders.Any(f => f.Id == stranger.Id), "The folder that lost its partner is gone.");
        app.Host.Press(preset, app.Group!.Id);
        // The group that had to give a folder away gets it back.
        await WaitAsync(() => app.Group is { } g && Shows(g, a, DirectoryOf(stranger.Pane)), "the other group to be whole again");
        await SettleAsync();
        var left = string.Join(", ", app.Folders.Select(f => PathResolver.NameOf(DirectoryOf(f.Pane))).Order());
        Check(left == "b", $"Left open: {left}.");

        static bool Shows(GroupWindow group, params string[] directories) =>
            group.GetVisualDescendants().OfType<FolderPane>().Select(DirectoryOf).ToHashSet().SetEquals(directories);
    }

    private static Task ActivateAsync(this Window window)
    {
        window.Activate();
        return SettleAsync();
    }

    private static async Task Settings(Session app)
    {
        var dirs = new[] { app.Folder("settings/a", "1"), app.Folder("settings/b", "2") };
        await app.GatherAsync(PaneLayout.Columns(2), dirs);
        var panel = await OpenSettingsAsync(app.Group!);
        await app.ScreenshotAsync("settings");
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "ShapeStacked")));
        await WaitAsync(() => PlaceOf(app.Group!, dirs[1]) is { X: 0, Y: > 0.4 }, "the panes to be stacked");

        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "BackgroundSolid")));
        Check(!Find<Slider>(panel, "OpacitySlider").IsEnabled, "The slider still works for a solid background.");
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "ThemeDark")));
        await app.ScreenshotAsync("dark");
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "ThemeSystem")));
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "BackgroundBlur")));

        Find<TextBox>(panel, "NewPresetNameBox").Text = "Pair";
        await Input.ClickAsync(CenterOf(Find<Button>(panel, "SavePresetButton")));
        await SettleAsync();
        Check(app.Group!.Title!.StartsWith("Pair (2 panes)", StringComparison.Ordinal), $"The title is '{app.Group.Title}'.");

        // What was saved is where these folders live: pressing it there takes nothing apart and only steps aside.
        var group = app.Group!;
        await ClickAsync(group, "PresetButton");
        await WaitAsync(() => group.WindowState == WindowState.Minimized, "the group to step aside");
        Check(app.Group == group && !app.Folders.Any(), "Sending home took the saved group apart.");
        // Pressed from elsewhere, it comes back as it is.
        app.Host.Press(app.Host.Presets[0].Id);
        await WaitAsync(() => app.Group is { IsVisible: true } g && g.WindowState != WindowState.Minimized && !app.Folders.Any(), "the preset to show its folders");
        panel = await OpenSettingsAsync(app.Group!);
        await app.ScreenshotAsync("settings-preset");
        if (app.Host.SupportsFileDialogs)
        {
            // Which folder an Open or Save dialog goes to on the preset's key; the first one until the user chooses.
            var target = Find<ComboBox>(panel, "DialogFolderBox");
            Check(target.SelectedItem as string == app.Host.Presets[0].Directories.First() && app.Host.Presets[0].DialogFolder is null, $"The dialog goes to {target.SelectedItem}.");
            target.SelectedIndex = 1;
            await WaitAsync(() => app.Host.Presets[0].DialogTarget() == app.Host.Presets[0].Directories.ElementAt(1), "the dialog to go to the second folder");
            target.SelectedIndex = 0;
            await WaitAsync(() => app.Host.Presets[0].DialogFolder is null, "the first folder to be the default again");
        }

        await Input.ClickAsync(CenterOf(Find<Button>(panel, "DeletePresetButton")));
        await WaitAsync(() => app.Host.Presets.Count == 0, "the preset to be deleted");
        await Input.ClickAsync(CenterOf(Find<CheckBox>(panel, "ShowRecordButton")));
        await WaitAsync(() => !Find<Button>(app.Group!, "RecordButton").IsVisible, "the record button to leave the title bar");
        await Input.ClickAsync(CenterOf(Find<CheckBox>(panel, "ShowRecordButton")));
    }

    private static async Task Styles(Session app)
    {
        var dirs = new[] { app.Folder("styles/Reports", "budget 2027.xlsx", "notes.txt", "plan.docx"), app.Folder("styles/Photos", "beach.jpg", "city.png") };
        Directory.CreateDirectory(Path.Combine(dirs[0], "Archive"));
        await app.GatherAsync(PaneLayout.Columns(2), dirs);
        var group = app.Group!;
        var first = group.GetVisualDescendants().OfType<FolderPane>().First(p => DirectoryOf(p) == dirs[0]);
        var list = Find<ListBox>(first, "DetailsListView");
        await WaitAsync(() => list.ItemCount == 4, "the files to show");
        list.SelectedIndex = 2;
        var panel = await OpenSettingsAsync(group);

        foreach (var name in LookStyle.Names.Reverse().Append(LookStyle.Glass))
        {
            await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, $"Style{name}")));
            await WaitAsync(() => Looks.Current.Name == name && group.Classes.Contains(name.ToLowerInvariant()), $"the group to be in {name}");
            Check(Find<RadioButton>(panel, "BackgroundBlur").IsEffectivelyEnabled == (name == LookStyle.Glass), $"The background choice is {(name == LookStyle.Glass ? "off" : "on")} in {name}.");
            foreach (var theme in new[] { "Light", "Dark" })
            {
                await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, $"Theme{theme}")));
                await SettleAsync();
                group.HideSettings();
                await Task.Delay(300);
                await app.ScreenshotAsync($"style-{name.ToLowerInvariant()}-{theme.ToLowerInvariant()}", group.ReadBounds());
                panel = await OpenSettingsAsync(group);
            }
        }

        Check(File.Exists(Looks.FileOf(LookStyle.Ink)), "Each style has a file to edit.");
        Check(WorkspaceStorage.Load().Style == LookStyle.Glass, "The choice is kept.");

        // A saved file shows at once, and a broken one is reported in the settings.
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "StyleInk")));
        var file = Looks.FileOf(LookStyle.Ink);
        var kept = await File.ReadAllTextAsync(file);
        try
        {
            await File.WriteAllTextAsync(file, "{ \"fontSize\": 16, \"dark\": { \"accent\": \"#3366FF\" } }");
            await WaitAsync(() => Looks.Current.FontSize == 16 && group.FontSize == 16, "the edited file to apply");
            await File.WriteAllTextAsync(file, "{ \"light\": { \"text\": \"red\" } }");
            await WaitAsync(() => Looks.Error?.Contains("red", StringComparison.Ordinal) == true, "the broken file to be reported");
            Check(Looks.Current.FontSize == 12.5, "A broken file gives the defaults.");
            group.HideSettings();
            panel = await OpenSettingsAsync(group);
            Check(Find<TextBlock>(panel, "StyleError").IsVisible, "The settings do not say what is wrong with the file.");
        }
        finally
        {
            await File.WriteAllTextAsync(file, kept);
        }

        await WaitAsync(() => Looks.Error is null, "the repaired file to apply");
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "StyleGlass")));
        await Input.ClickAsync(CenterOf(Find<RadioButton>(panel, "ThemeSystem")));
        group.HideSettings();
    }

    /// <summary>Where a folder is inside the group, from 0 to 1.</summary>
    private static PaneRect? PlaceOf(GroupWindow group, string directory)
    {
        var body = Find<Panel>(group, "Panes");
        var pane = body.GetVisualDescendants().OfType<FolderPane>().FirstOrDefault(p => DirectoryOf(p) == directory);
        return pane?.TranslatePoint(default, body) is { } corner
            ? new PaneRect(corner.X / body.Bounds.Width, corner.Y / body.Bounds.Height, pane.Bounds.Width / body.Bounds.Width, pane.Bounds.Height / body.Bounds.Height)
            : null;
    }

    private static bool IsNear(PaneRect? actual, double x, double y, double width, double height) =>
        actual is { } a && Math.Abs(a.X - x) < 0.03 && Math.Abs(a.Y - y) < 0.03 && Math.Abs(a.Width - width) < 0.03 && Math.Abs(a.Height - height) < 0.03;

    private static PixelPoint At(Window window, double x, double y) => window.PointToScreen(new Point(window.ClientSize.Width * x, window.ClientSize.Height * y));

    private static async Task BindOnSides(Session app)
    {
        var dirs = new[] { "wide", "narrow", "below", "over" }.Select(n => app.Folder($"sides/{n}", n)).ToArray();
        var wide = await app.OpenAsync(dirs[0], 40, 40, 560, 420);
        var narrow = await app.OpenAsync(dirs[1], 640, 40, 420, 420);
        await ClickAsync(narrow, "BindButton");
        await WaitAsync(() => app.Host.IsBinding, "binding to start");

        // The part that the folder would get lights up under the mouse, before anything is clicked.
        await Input.HoverAsync(At(wide, 0.85, 0.5));
        var hint = Find<Border>(wide, "DropHintArea");
        await WaitAsync(() => hint.IsEffectivelyVisible && hint.Width < wide.ClientSize.Width * 0.55 && Canvas.GetLeft(hint) > wide.ClientSize.Width * 0.4, "the right half to light up");
        await app.ScreenshotAsync("hint-right");
        await Input.HoverAsync(At(wide, 0.5, 0.92));
        await WaitAsync(() => Canvas.GetTop(hint) > wide.ClientSize.Height * 0.4 && hint.Width > wide.ClientSize.Width * 0.9, "the lower half to light up");
        await Input.HoverAsync(At(wide, 0.5, 0.52));
        await WaitAsync(() => hint.Height > wide.ClientSize.Height * 0.7 && hint.Width > wide.ClientSize.Width * 0.9, "the whole window to light up");
        await Input.ClickAsync(At(wide, 0.85, 0.5));
        await WaitAsync(() => app.Group is { IsVisible: true }, "the group");
        app.Host.CancelBind();
        await SettleAsync();
        Check(IsNear(PlaceOf(app.Group!, dirs[1]), 0.5, 0, 0.5, 1), $"The folder is at {PlaceOf(app.Group!, dirs[1])} instead of on the right.");

        // Beside one pane of the group, then beside all of them.
        foreach (var (dir, x, y) in new[] { (dirs[2], 0.75, 0.85), (dirs[3], 0.5, 0.1) })
        {
            var next = await app.OpenAsync(dir, 540, 380, 460, 320);
            await ClickAsync(next, "BindButton");
            await WaitAsync(() => app.Host.CanBePicked(app.Group!), "binding to start");
            var target = dir == dirs[3] ? Find<Panel>(app.Group!, "Panes").PointToScreen(new Point(200, 8)) : At(app.Group!, x, y);
            await Input.HoverAsync(target);
            await app.ScreenshotAsync($"hint-{PathResolver.NameOf(dir)}");
            await Input.ClickAsync(target);
            await WaitAsync(() => !app.Folders.Any(), "the folder to join");
            app.Host.CancelBind();
            await SettleAsync();
        }

        await app.ScreenshotAsync("shape");
        Check(IsNear(PlaceOf(app.Group!, dirs[3]), 0, 0, 1, 0.5) && IsNear(PlaceOf(app.Group!, dirs[0]), 0, 0.5, 0.5, 0.5) &&
              IsNear(PlaceOf(app.Group!, dirs[1]), 0.5, 0.5, 0.5, 0.25) && IsNear(PlaceOf(app.Group!, dirs[2]), 0.5, 0.75, 0.5, 0.25),
            $"Places: {string.Join(" ", dirs.Select(d => PlaceOf(app.Group!, d)))}");

        // Each bar moves only the parts beside it.
        var bars = app.Group!.GetVisualDescendants().OfType<PaneSplitter>().ToList();
        Check(bars.Count == 3, $"There are {bars.Count} bars.");
        var low = bars.MaxBy(b => b.PointToScreen(default).Y)!;
        await Input.DragAsync(CenterOf(low), CenterOf(low) + new PixelPoint(0, -60));
        Check(IsNear(PlaceOf(app.Group!, dirs[0]), 0, 0.5, 0.5, 0.5) && PlaceOf(app.Group!, dirs[2])!.Value.Height > 0.3, "The bar moved the wrong part.");
        await ClickAsync(Find<Panel>(app.Group!, "Panes").GetVisualDescendants().OfType<FolderPane>().Single(p => DirectoryOf(p) == dirs[3]), "DetachPaneButton");
        await WaitAsync(() => app.Folders.Count() == 1, "one folder to leave");
        await SettleAsync();
        Check(IsNear(PlaceOf(app.Group!, dirs[0]), 0, 0, 0.5, 1), "The others do not use the free room.");
    }

    private static async Task DragToBind(Session app)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("       Only on Windows.");
            return;
        }

        var (left, right) = (app.Folder("drag/left", "1"), app.Folder("drag/right", "2"));
        var target = await app.OpenAsync(left, 40, 60, 520, 460);
        var dragged = await app.OpenAsync(right, 580, 160, 420, 380);
        var home = dragged.ReadBounds();
        var grip = dragged.PointToScreen(new Point(60, 18));

        // Without Ctrl it is an ordinary move.
        await Input.DragAsync(grip, At(target, 0.8, 0.6));
        await SettleAsync();
        Check(app.Group is null && !app.Host.DragHint.IsVisible, "It joined without Ctrl.");
        Check(dragged.ReadBounds() != home, "The window did not move.");
        dragged.ShowAt(home);
        await SettleAsync();

        var lit = false;
        await Input.DragAsync(grip, At(target, 0.85, 0.55), withControl: true, beforeDrop: () => Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
        {
            lit = app.Host.DragHint.IsVisible;
            await app.ScreenshotAsync("drag-to-bind");
        }).Wait(3000));
        Check(lit, "Nothing showed where the folder would go.");
        await WaitAsync(() => app.Group is { IsVisible: true } && !app.Folders.Any(), "the folders to join");
        await SettleAsync();
        Check(IsNear(PlaceOf(app.Group!, right), 0.5, 0, 0.5, 1), $"The folder is at {PlaceOf(app.Group!, right)} instead of on the right.");
        Check(!app.Host.DragHint.IsVisible, "The hint is still there.");

        app.Host.DetachGroup(app.Group!.Id);
        await WaitAsync(() => app.Folders.Count() == 2, "both folders to be free");
        await SettleAsync();
        Check(app.Folders.Single(f => DirectoryOf(f.Pane) == right).ReadBounds() == home, "The dragged window did not return to its old place.");
    }

    private static async Task PresetKeys(Session app)
    {
        var (a, b) = (app.Folder("keys/a", "1"), app.Folder("keys/b", "2"));
        var first = await app.OpenAsync(a, 60, 60, 460);
        var home = first.ReadBounds();
        var other = await app.OpenAsync(app.Folder("keys/other"), 530, 60, 480, 600);
        var preset = app.Host.Workspace.SavePreset("Both", [new PresetItem { Directories = [a, b], Shape = PaneLayout.Rows(2) }]);
        const KeyModifiers held = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift;

        // Give it a key with the real keyboard. One that programs need is only taken on request.
        var panel = await OpenSettingsAsync(other);
        await Input.ClickAsync(CenterOf(Find<Button>(panel, "KeyBox")));
        await Input.PressAsync(Key.C, KeyModifiers.Control);
        await WaitAsync(() => Find<Button>(panel, "UseAnywayButton").IsVisible, "the warning about Ctrl+C");
        Check(preset.Key is null, "Ctrl+C was taken without asking.");
        await app.ScreenshotAsync("key-warning");
        await Input.ClickAsync(CenterOf(Find<Button>(panel, "KeyBox")));
        await Input.PressAsync(Key.F9, held);
        await WaitAsync(() => preset.Key == new Shortcut(7, 0x78), "the key to be saved");
        Check(!Find<Button>(panel, "UseAnywayButton").IsVisible, "The warning is still there.");
        var second = app.Host.Workspace.SavePreset("Second", [new PresetItem { Directories = [a] }]);
        Check(app.Host.SetKey(second, preset.Key).Reason?.Contains("'Both'") == true, "Two presets got the same key.");
        other.HideSettings();
        await SettleAsync();
        other.Activate();
        await SettleAsync();

        // Call, and send home.
        await Input.PressAsync(Key.F9, held);
        await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come");
        await SettleAsync();
        await Input.PressAsync(Key.F9, held);
        await WaitAsync(() => app.Group is null, "the folders to go home");
        await SettleAsync();
        Check(app.Folders.Count() == 2 && app.Folders.Single(f => f.Id == first.Id).ReadBounds() == home, "Not everything is as it was.");

        // While something else is in front, the key only brings the folders back and leaves them as they are.
        await Input.PressAsync(Key.F9, held);
        await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come again");
        await SettleAsync();
        app.Group!.ShowAt(app.Group.ReadBounds() with { X = 130, Y = 90 });
        await SettleAsync();
        var moved = app.Group.ReadBounds();
        await Input.ClickAsync(At(other, 0.44, 0.025));
        await WaitAsync(() => !app.Group!.IsActive, "the other window to come to the front");
        await SettleAsync();
        await Input.PressAsync(Key.F9, held);
        await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come to the front");
        Check(app.Group!.ReadBounds() == moved, "They were moved.");
    }

    private static async Task Remember(Session app)
    {
        var (a, b, c) = (app.Folder("again/a"), app.Folder("again/b"), app.Folder("again/c"));
        var home = (await app.OpenAsync(a, 70, 90, 480)).ReadBounds();
        var group = await app.GatherAsync(PaneLayout.Rows(2), a, b);
        group.ShowAt(new WindowBounds(300, 160, 640, 520));
        await app.OpenAsync(c, 60, 400, 460, 300);
        await SettleAsync();
        var place = app.Group!.ReadBounds();
        app.Host.SaveState();

        // What the next start reads. Two running apps would fight over the tray and the keys.
        var again = WorkspaceCoordinator.FromState(WorkspaceStorage.Load());
        var saved = again.ActiveGroups.Single();
        Check(saved.GroupBounds == place && saved.Shape.ToString() == PaneLayout.Rows(2).ToString(), "The group would come back differently.");
        Check(again.Windows.Count == 3 && again.Windows.Single(w => w.Directory == a).DetachedBounds == home, "The way home would be lost.");

        // Started into the tray, nothing appears until a window is asked for.
        var workspace = app.Host.Workspace;
        foreach (var window in app.Host.Windows.ToList())
            window.Close();
        await WaitAsync(() => app.Host.Windows.Count == 0, "all windows to close");
        workspace.PutToSleep();
        app.Host.SummonDirectory(c);
        await SettleAsync();
        Check(app.Folders.Count() == 1, "Closed windows came back.");
    }

    private static async Task<Visual> OpenSettingsAsync(GlassWindow window)
    {
        await SettleAsync();
        await ClickAsync(window, "SettingsButton");
        var flyout = (Flyout)Find<Button>(window, "SettingsButton").Flyout!;
        await WaitAsync(() => flyout is { IsOpen: true, Content: Visual }, "the settings to open");
        await SettleAsync();
        return (Visual)flyout.Content!;
    }

    private static async Task GlobalHotkey(Session app)
    {
        var id = Guid.NewGuid();
        var pressed = 0;
        // macOS allows one host per process, and that is the app's own.
        using var separate = OperatingSystem.IsMacOS() ? null : HotkeyHosts.Create();
        var host = separate ?? app.Host.HotkeyHost;
        host.HotkeyPressed += (_, binding) => pressed += binding == id ? 1 : 0;
        const uint modifiers = GlobalHotkeyHost.MOD_CONTROL | GlobalHotkeyHost.MOD_ALT | GlobalHotkeyHost.MOD_SHIFT;
        Check(host.TryRegister(id, modifiers, 0x78, out var error), $"Not registered: {error}");

        // A second registration of the same keys must fail, not take them over silently. macOS lets both live.
        if (!OperatingSystem.IsMacOS())
        {
            using var second = HotkeyHosts.Create();
            Check(!second.TryRegister(Guid.NewGuid(), modifiers, 0x78, out _), "The same shortcut was registered twice.");
        }

        await Input.PressAsync(Key.F9, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
        await WaitAsync(() => pressed == 1, "the hotkey");
        host.UnregisterAll();
        await Input.PressAsync(Key.F9, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
        await Task.Delay(300);
        Check(pressed == 1, $"The hotkey fired {pressed} times.");
    }

    private static Task StartAtSignIn(Session app)
    {
        // Only where a test profile is used: on Windows and macOS this would touch the user's own start-up folder.
        if (!OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("CI") is null)
            return Task.CompletedTask;

        Check(!StartupLauncher.IsEnabled(), "It is already on.");
        Check(StartupLauncher.TrySetEnabled(true, out var error), $"{error}");
        Check(StartupLauncher.IsEnabled(), "It did not switch on.");
        Check(StartupLauncher.TrySetEnabled(false, out error), $"{error}");
        Check(!StartupLauncher.IsEnabled(), "It did not switch off.");
        return Task.CompletedTask;
    }

    private static async Task MorePresets(Session app)
    {
        var presets = Enumerable.Range(1, 6).Select(i => app.Host.Workspace.SavePreset(
            $"Project folders {i}", [new PresetItem { Directories = [app.Folder($"project-{i}")] }])).ToList();
        var window = await app.OpenAsync(app.Folder("Projects"), 30, 60, 1300);
        var wide = window.ReadBounds();
        var bar = window.GetVisualDescendants().OfType<OverflowPanel>().Single();
        var buttons = bar.Children.OfType<Button>().ToList();
        // Leave room for three presets alone, so the third must give way to More.
        var narrow = 48 + buttons.Take(3).Sum(b => b.DesiredSize.Width) + buttons.Last().DesiredSize.Width / 2;
        window.ShowAt(wide with { Width = wide.Width - (int)((bar.Bounds.Width - narrow) * window.DesktopScaling) });
        await SettleAsync();

        Button[] VisibleButtons() => bar.Children.OfType<Button>().Where(b => b.Opacity > 0 && b.IsVisible).ToArray();
        var visible = VisibleButtons();
        Check(visible.Length == 3 && visible.Last().Name == "MoreButton" &&
              visible.Take(2).Select(b => (Guid)b.Tag!).SequenceEqual(presets.Take(2).Select(p => p.Id)), "Missing presets or overflow button.");
        double right = 0;
        foreach (var button in visible)
        {
            Check(button.Bounds.X >= right && button.Bounds.Right <= bar.Bounds.Width &&
                  button.Bounds.Width + button.Margin.Left + button.Margin.Right >= button.DesiredSize.Width,
                "A title bar button overlaps or is cut off.");
            right = button.Bounds.Right;
        }

        var hidden = presets.Skip(visible.Length - 1).ToList();
        var flyout = (Flyout)visible.Last().Flyout!;
        await ClickAsync(window, "MoreButton");
        await WaitAsync(() => flyout.IsOpen, "the hidden presets");
        await SettleAsync();
        var items = ((Visual)flyout.Content!).GetVisualDescendants().OfType<Button>().Where(b => b.Name == "PresetButton").ToList();
        Check(items.Select(b => (Guid)b.Tag!).SequenceEqual(hidden.Select(p => p.Id)), "Wrong presets or order.");
        await app.ScreenshotAsync("more-presets");
        await Input.ClickAsync(CenterOf(items[0]));
        await WaitAsync(() => app.Host.IsCalled(hidden[0].Id) && !flyout.IsOpen, "the preset to open and the flyout to close");

        window.ShowAt(wide);
        await SettleAsync();
        Check(VisibleButtons().Select(b => b.Tag).SequenceEqual(presets.Select(p => (object)p.Id)),
            "The wide bar should show every preset and no overflow button.");
    }

    private static async Task SearchRounds(Session app)
    {
        var posted = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        var gates = new System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim>();
        var started = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        // Like a slow disk, it hands over what it found even when the search was cancelled meanwhile.
        SearchSummary Fake(string root, SearchQuery query, bool hidden, Action<IReadOnlyList<FileEntry>> found, CancellationToken ct)
        {
            started[root] = true;
            gates.GetOrAdd(root, _ => new SemaphoreSlim(0)).Wait();
            found([new FileEntry(root, root, false, 0, DateTime.MinValue, "", "", Within: "")]);
            return new SearchSummary(1, root[0], 0, null, false, false);
        }

        var search = new PaneSearch(posted.Enqueue, Fake, TimeSpan.Zero);
        async Task StartAsync(string root)
        {
            gates.GetOrAdd(root, _ => new SemaphoreSlim(0));
            search.Restart(root, "x", false, true);
            await WaitAsync(() => started.ContainsKey(root), $"search {root} to start");
        }

        async Task FinishAsync(string root)
        {
            var before = posted.Count;
            gates[root].Release();
            await WaitAsync(() => posted.Count >= before + 2, $"search {root} to hand over");
            while (posted.TryDequeue(out var action))
                action();
        }

        string Shows() => $"{string.Join(",", search.Found.Select(f => f.Name))} {(search.IsSearching ? "searching" : search.Summary?.FoldersSearched.ToString() ?? "-")}";

        // A arrives while B still runs, then B.
        await StartAsync("A");
        await StartAsync("B");
        await FinishAsync("A");
        Check(Shows() == " searching", $"A got through while B runs: {Shows()}");
        await FinishAsync("B");
        Check(Shows() == $"B {(int)'B'}", $"B is not shown alone: {Shows()}");

        // D is done before C, which arrives last.
        await StartAsync("C");
        await StartAsync("D");
        await FinishAsync("D");
        await FinishAsync("C");
        Check(Shows() == $"D {(int)'D'}", $"C came over D: {Shows()}");

        // Switched off, or another folder, while E is handing over.
        await StartAsync("E");
        search.Stop();
        await FinishAsync("E");
        Check(!search.IsOn && search.Found.Count == 0 && search.Summary is null, $"E came after the search was switched off: {Shows()}");
        await StartAsync("F");
        search.Restart("G", "", false, true);
        await FinishAsync("F");
        Check(!search.IsOn && search.Found.Count == 0, $"F came after nothing was typed any more: {Shows()}");
    }

    /// <summary>A folder whose files hold where they are, so that the wrong one is told apart.</summary>
    private static string Tree(Session app, string name, params string[] files)
    {
        var root = app.Folder(name);
        foreach (var file in files)
        {
            var path = Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
        }

        return root;
    }

    private static string StatusOf(GlassWindow window) => Find<TextBlock>(window, "StatusText").Text ?? "";

    private static async Task SearchAsync(FolderPane pane, string text)
    {
        var box = Find<TextBox>(pane, "FilterBox");
        await Input.ClickAsync(CenterOf(box));
        box.Text = text;
        await SettleAsync();
    }

    private static async Task SearchSubfolders(Session app)
    {
        var root = Tree(app, "search/Ho so", "hoadon.pdf", "ghichu.txt", "Khach A/2026/hoadon-03.pdf", "Khach A/2026/hopdong.docx",
            "Khach B/hoadon-07.xlsx", "Khach B/hoadon-07.pdf", "Khach C/thu.txt");
        var window = await app.OpenAsync(root, 60, 60, 980, 460);
        var pane = window.Pane;

        // The filter of the open folder reads *.pdf too, and then the button looks further down.
        await SearchAsync(pane, "hoadon *.pdf");
        await WaitAsync(() => Names(pane) is ["hoadon.pdf"], "the filter to read *.pdf in the open folder");
        await Input.PressAsync(Key.F, Command | KeyModifiers.Shift);
        await WaitAsync(() => Names(pane).Count == 3 && StatusOf(window).Contains("found in", StringComparison.Ordinal), "the PDFs of the subfolders");
        var rows = pane.VisibleItems.Select(i => $"{i.Within}|{i.Name}").Order(StringComparer.Ordinal).ToList();
        var expected = new[] { "|hoadon.pdf", $"{Path.Combine("Khach A", "2026")}|hoadon-03.pdf", "Khach B|hoadon-07.pdf" };
        Check(rows.SequenceEqual(expected.Order(StringComparer.Ordinal)), $"Found {string.Join(", ", rows)}.");
        Check(Find<Button>(pane, "FolderHeader").IsVisible, "There is no Folder column.");
        Check(Find<Button>(pane, "SubfoldersButton").Classes.Contains("on"), "The button does not show that it is on.");
        var cell = pane.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("within") && t.Text == Path.Combine("Khach A", "2026"));
        Check(cell is { IsEffectivelyVisible: true }, "The folder of a found file is not shown in its row.");
        await app.ScreenshotAsync("search");

        // Ctrl+Enter goes to where it is, with it selected; Back comes out again.
        var deep = pane.VisibleItems.Single(i => i.Name == "hoadon-03.pdf");
        List(pane).SelectedItem = deep;
        await WaitAsync(() => StatusOf(window) == deep.FullPath, "the status to show the whole path of what is selected");
        List(pane).ContainerFromItem(deep)?.Focus();
        await Input.PressAsync(Key.Enter, Command);
        await WaitAsync(() => DirectoryOf(pane) == Path.Combine(root, "Khach A", "2026") && Selected(pane) is ["hoadon-03.pdf"], "the folder it is in, with it selected");
        Check(!Find<Button>(pane, "SubfoldersButton").Classes.Contains("on") && Find<TextBox>(pane, "FilterBox").Text is null or "", "The search went along into the other folder.");
        Check(!Find<Button>(pane, "FolderHeader").IsVisible, "The Folder column stayed.");
        await Input.PressAsync(Key.Left, KeyModifiers.Alt);
        await WaitAsync(() => DirectoryOf(pane) == root, "Back to the folder searched");

        // Switched off, the list is the folder again.
        await SearchAsync(pane, "hoadon");
        await ClickAsync(pane, "SubfoldersButton");
        await WaitAsync(() => Names(pane).Count == 4, "four names with hoadon below");
        await ClickAsync(pane, "SubfoldersButton");
        await WaitAsync(() => Names(pane) is ["hoadon.pdf"], "only the open folder again");
        Check(!Find<Button>(pane, "FolderHeader").IsVisible, "The Folder column stayed after switching off.");

        // An opened folder of the results is gone into, and the search ends.
        await SearchAsync(pane, "Khach");
        await ClickAsync(pane, "SubfoldersButton");
        await WaitAsync(() => Names(pane).Count == 3, "the three client folders");
        await ClickRowAsync(pane, "Khach B", 2);
        await WaitAsync(() => DirectoryOf(pane) == Path.Combine(root, "Khach B") && Names(pane) is ["hoadon-07.pdf", "hoadon-07.xlsx"], "the found folder to open");
    }

    private static async Task SearchSameNames(Session app)
    {
        var root = Tree(app, "same/Ho so", "hoadon.pdf", "Khach A/hoadon.pdf", "Khach B/hoadon.pdf");
        var to = app.Folder("same/to");
        var target = await app.OpenAsync(to, 620, 60);
        var window = await app.OpenAsync(root, 60, 60, 540);
        var pane = window.Pane;
        string Content(params string[] parts) => File.ReadAllText(Path.Combine([root, .. parts]));
        void Untouched(string when)
        {
            Check(Content("hoadon.pdf") == "hoadon.pdf" && Content("Khach A", "hoadon.pdf") == "Khach A/hoadon.pdf", $"{when}: another hoadon.pdf was touched.");
        }

        await SearchAsync(pane, "hoadon");
        await ClickAsync(pane, "SubfoldersButton");
        await WaitAsync(() => Names(pane).Count == 3, "the three of the same name");
        FileEntryViewModel Of(string within) => pane.VisibleItems.Single(i => i.Within == within);
        async Task ChooseAsync(params string[] within)
        {
            await WaitAsync(() => within.All(w => pane.VisibleItems.Any(i => i.Within == w)), "the found items");
            // The keys go to the window in front, and the paste brought the other one there.
            await window.ActivateAsync();
            await WaitAsync(() => window.IsActive, "the window of the search");
            List(pane).SelectedItems!.Clear();
            foreach (var w in within)
                List(pane).SelectedItems!.Add(Of(w));
            List(pane).ContainerFromItem(Of(within[0]))?.Focus();
            await SettleAsync();
        }

        // Renamed, and back.
        await ChooseAsync("Khach B");
        await Input.PressAsync(Key.F2);
        await WaitAsync(() => window.OwnedWindows.Count == 1, "the rename box");
        window.OwnedWindows[0].GetVisualDescendants().OfType<TextBox>().Single().Text = "hoadon-b.pdf";
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => File.Exists(Path.Combine(root, "Khach B", "hoadon-b.pdf")), "the rename");
        Check(Content("Khach B", "hoadon-b.pdf") == "Khach B/hoadon.pdf", "Another file was renamed.");
        Untouched("Renaming");
        await WaitAsync(() => pane.VisibleItems.Any(i => i.Name == "hoadon-b.pdf"), "the search to find the new name");
        await ChooseAsync("Khach B");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => File.Exists(Path.Combine(root, "Khach B", "hoadon.pdf")), "the rename to be undone");
        Untouched("Undoing the rename");

        // Two of the same name copied together both arrive.
        await ChooseAsync("Khach A", "Khach B");
        await Input.PressAsync(Key.C, Command);
        await Task.Delay(300);
        await Input.ClickAsync(CenterOf(List(target.Pane)));
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Directory.GetFiles(to).Length == 2, "both copies");
        var copied = Directory.GetFiles(to).Select(File.ReadAllText).Order(StringComparer.Ordinal).ToList();
        Check(copied.SequenceEqual(["Khach A/hoadon.pdf", "Khach B/hoadon.pdf"]), $"The copies hold {string.Join(", ", copied)}.");

        // Deleted, and on Windows back from the bin; where somebody lives, their bin is left alone.
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("CI") is null)
            return;
        await ChooseAsync("Khach B");
        await Input.PressAsync(Key.Delete);
        await WaitAsync(() => !File.Exists(Path.Combine(root, "Khach B", "hoadon.pdf")), "the delete");
        Untouched("Deleting");
        if (!OperatingSystem.IsWindows())
            return;
        await ChooseAsync("Khach A");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => File.Exists(Path.Combine(root, "Khach B", "hoadon.pdf")), "the file to come back from the bin");
        Untouched("Undoing the delete");
    }

    private static async Task SelectionSize(Session app)
    {
        var dir = app.Folder("size");
        File.WriteAllBytes(Path.Combine(dir, "A.pdf"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(dir, "B.pdf"), new byte[6144]);
        Directory.CreateDirectory(Path.Combine(dir, "Scans"));
        var window = await app.OpenAsync(dir, 60, 60);
        var ten = FileOperationService.FormatSize(10240);

        await ClickRowAsync(window.Pane, "A.pdf");
        await Input.PressAsync(Key.Down, KeyModifiers.Shift);
        await WaitAsync(() => Selected(window.Pane) is ["A.pdf", "B.pdf"], $"both files, not {string.Join(",", Selected(window.Pane))}");
        await WaitAsync(() => StatusOf(window).EndsWith($"2 selected, {ten}", StringComparison.Ordinal), $"the size of two files, not '{StatusOf(window)}'");

        await Input.PressAsync(Key.A, Command);
        await WaitAsync(() => StatusOf(window).EndsWith($"3 selected, {ten} in 2 file(s); folders not counted", StringComparison.Ordinal), $"the folder left out, not '{StatusOf(window)}'");
    }

    private static async Task ComparePanes(Session app)
    {
        var (approved, toSend) = (app.Folder("compare/approved", "01.pdf", "02.pdf", "03.pdf"), app.Folder("compare/to send", "01.pdf", "03.pdf", "extra.pdf"));
        var group = await app.GatherAsync(PaneLayout.Columns(2), approved, toSend);
        await SettleAsync();
        var panes = group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (left, right) = (panes.Single(p => DirectoryOf(p) == approved), panes.Single(p => DirectoryOf(p) == toSend));

        await ClickRowAsync(left, "01.pdf");
        await Input.PressAsync(Key.D, Command | KeyModifiers.Shift);
        await WaitAsync(() => Selected(left) is ["02.pdf"] && Selected(right) is ["extra.pdf"], $"what each side lacks to be selected, not {string.Join(",", Selected(left))} | {string.Join(",", Selected(right))}");
        Check(StatusOf(group).Contains("pane 2 (to send): 1 only here, 1 only there, 0 with another size or date, 2 with the same name, size and date", StringComparison.Ordinal), StatusOf(group));

        await Input.PressAsync(Key.D2, KeyModifiers.Alt | KeyModifiers.Shift);
        await WaitAsync(() => File.Exists(Path.Combine(toSend, "02.pdf")) && File.Exists(Path.Combine(approved, "02.pdf")), "the copy of what was missing");
        await WaitAsync(() => Names(right).Contains("02.pdf"), "the copy in the list");

        File.WriteAllText(Path.Combine(toSend, "03.pdf"), "another version");
        await WaitAsync(() => right.VisibleItems.Single(i => i.Name == "03.pdf").Entry.SizeBytes > 6, "the changed file in the list");
        await ClickRowAsync(left, "01.pdf");
        await Input.PressAsync(Key.D, Command | KeyModifiers.Shift);
        await WaitAsync(() => StatusOf(group).Contains("0 only here, 1 only there, 1 with another size or date", StringComparison.Ordinal), $"the changed file, not '{StatusOf(group)}'");
        Check(StatusOf(group).Contains("Not alike: 03.pdf.", StringComparison.Ordinal) && Selected(left).Count == 0, StatusOf(group));

        // WinMerge is offered for the contents only where it is installed; FoldCall never compares contents itself.
        await ClickRowAsync(left, "01.pdf");
        await ClickRowAsync(right, "01.pdf");
        await Input.RightClickAsync(await RowAsync(right, "01.pdf"));
        await WaitAsync(() => MenuOf(group).Any(m => m.StartsWith("Compare with pane 1", StringComparison.Ordinal)), $"the menu of a pane in a group, not {string.Join(", ", MenuOf(group))}");
        var offered = MenuOf(group).Where(m => m.Contains("WinMerge", StringComparison.Ordinal)).ToList();
        if (WinMerge.Find() is null)
            Check(offered.Count == 0, $"WinMerge is offered although it is not installed: {string.Join(", ", offered)}");
        else
            Check(offered is ["Compare '01.pdf' with '01.pdf' of pane 1 in WinMerge"], $"WinMerge is offered as {string.Join(", ", offered)}");
        await Input.PressAsync(Key.Escape);
    }

    private static async Task ZoomPane(Session app)
    {
        var (a, b) = (app.Folder("zoom/a", "one.txt", "two.txt"), app.Folder("zoom/b", "x.txt"));
        var group = await app.GatherAsync(PaneLayout.Columns(2), a, b);
        await SettleAsync();
        var state = app.Host.Workspace.FindGroup(group.Id)!;
        var shape = state.Shape.ToString();
        List<FolderPane> Shown() => group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (left, right) = (Shown().Single(p => DirectoryOf(p) == a), Shown().Single(p => DirectoryOf(p) == b));

        await ClickRowAsync(left, "one.txt");
        await Input.PressAsync(Key.F11);
        await WaitAsync(() => Shown() is [var only] && only == left, "only the first pane on screen");
        Check(Find<TextBlock>(left, "SlotText").Text == "1/2", $"The badge says {Find<TextBlock>(left, "SlotText").Text}.");
        await SettleAsync();
        Check(left.Bounds.Width > group.Bounds.Width * 0.9, $"The pane is {left.Bounds.Width} wide in a window of {group.Bounds.Width}.");

        // The keyboard stays with the pane, and the hidden one goes on watching its folder.
        await Input.PressAsync(Key.Down);
        await WaitAsync(() => Selected(left) is ["two.txt"], $"Down to move in the list, not {string.Join(",", Selected(left))}");
        File.WriteAllText(Path.Combine(b, "new.txt"), "");
        await WaitAsync(() => Names(right).Contains("new.txt"), "the hidden pane to see the new file");

        await Input.PressAsync(Key.F11);
        await WaitAsync(() => Shown().Count == 2, "both panes again");
        Check(app.Host.Workspace.FindGroup(group.Id)!.Shape.ToString() == shape, $"The shape became {app.Host.Workspace.FindGroup(group.Id)!.Shape} instead of {shape}.");
        Check(Find<TextBlock>(left, "SlotText").Text == "1" && Selected(left) is ["two.txt"], "The pane is as it was.");

        // A change of the group shows every pane, whatever was zoomed.
        await Input.PressAsync(Key.F11);
        await WaitAsync(() => Shown().Count == 1, "one pane again");
        app.Host.SummonDirectory(app.Folder("zoom/c"));
        await SettleAsync();
        await BindAsync(app, app.Folders.Single(f => DirectoryOf(f.Pane).EndsWith("c", StringComparison.Ordinal)), group);
        await WaitAsync(() => app.Group is { } bigger && bigger.GetVisualDescendants().OfType<FolderPane>().Count() == 3, "all three panes after binding");
    }

    private static async Task LinkedPanes(Session app)
    {
        var (originals, submitted) = (app.Folder("linked/Originals"), app.Folder("linked/Submitted"));
        foreach (var month in new[] { 1, 2, 3 })
            Directory.CreateDirectory(Path.Combine(originals, $"Month {month}"));
        foreach (var month in new[] { 1, 3 })
            Directory.CreateDirectory(Path.Combine(submitted, $"Month {month}"));
        static string Month(string root, int month) => Path.Combine(root, $"Month {month}");
        var group = await app.GatherAsync(PaneLayout.Columns(2), originals, submitted);
        await SettleAsync();
        var panes = group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var (left, right) = (panes.Single(p => DirectoryOf(p) == originals), panes.Single(p => DirectoryOf(p) == submitted));
        string Where() => $"left {DirectoryOf(left)}, right {DirectoryOf(right)}, status '{StatusOf(group)}'";

        await group.ActivateAsync();
        await WaitAsync(() => group.IsActive, "the group window");
        await ClickRowAsync(left, "Month 1");
        await Input.PressAsync(Key.L, Command | KeyModifiers.Shift);
        await WaitAsync(() => Find<TextBlock>(left, "SlotText").Text == "1 ↔ 2" && Find<TextBlock>(right, "SlotText").Text == "2 ↔ 1", "the badges of the linked panes");

        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 1) && DirectoryOf(right) == Month(submitted, 1), $"both in month 1, not {Where()}");

        // The right lacks month 2: it stays, and says which folder is missing, without an error.
        left.NavigateTo(Month(originals, 2));
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 2) && StatusOf(group).Contains($"Pane 2 stays: {Month(submitted, 2)} is not there.", StringComparison.Ordinal), $"the note on month 2, not {Where()}");
        Check(DirectoryOf(right) == Month(submitted, 1) && !Find<UserControl>(right, "ErrorBar").IsVisible, $"The right moved or failed: {Where()}");

        left.NavigateTo(Month(originals, 3));
        await WaitAsync(() => DirectoryOf(right) == Month(submitted, 3), $"both in month 3, not {Where()}");

        // Back and Forward go by where the left is, not by the history of the right.
        await Input.PressAsync(Key.Left, KeyModifiers.Alt);
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 2) && StatusOf(group).Contains("Pane 2 stays", StringComparison.Ordinal), $"back in month 2, not {Where()}");
        Check(DirectoryOf(right) == Month(submitted, 3), $"Back moved the right: {Where()}");
        await Input.PressAsync(Key.Right, KeyModifiers.Alt);
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 3) && DirectoryOf(right) == Month(submitted, 3), $"forward in month 3, not {Where()}");

        // Back twice before month 2 is read: the left lands in month 1, and the right goes along to its own month 1.
        PressTwiceAtOnce(Find<Button>(left, "BackButton"));
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 1) && DirectoryOf(right) == Month(submitted, 1), $"both in month 1 after two quick presses of Back, not {Where()}");
        await SettleAsync();
        Check(DirectoryOf(left) == Month(originals, 1) && DirectoryOf(right) == Month(submitted, 1), $"A late arrival moved a pane: {Where()}");
        await Input.PressAsync(Key.Right, KeyModifiers.Alt);
        await Input.PressAsync(Key.Right, KeyModifiers.Alt);
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 3) && DirectoryOf(right) == Month(submitted, 3), $"forward in month 3 again, not {Where()}");

        // Up to the anchors together; above them the right stays at its own.
        await Input.PressAsync(Key.Back);
        await WaitAsync(() => DirectoryOf(left) == originals && DirectoryOf(right) == submitted, $"both at their anchors, not {Where()}");
        await Input.PressAsync(Key.Back);
        await WaitAsync(() => DirectoryOf(left) == Path.GetDirectoryName(originals) && StatusOf(group).Contains("outside the linked folders", StringComparison.Ordinal), $"the note outside the anchors, not {Where()}");
        Check(DirectoryOf(right) == submitted, $"The right left its anchor: {Where()}");

        // Either side leads.
        right.NavigateTo(Month(submitted, 1));
        await WaitAsync(() => DirectoryOf(left) == Month(originals, 1), $"the left to follow the right, not {Where()}");

        await Input.PressAsync(Key.L, Command | KeyModifiers.Shift);
        await WaitAsync(() => Find<TextBlock>(left, "SlotText").Text == "1" && Find<TextBlock>(right, "SlotText").Text == "2", "the badges without the link");
        left.NavigateTo(originals);
        await WaitAsync(() => DirectoryOf(left) == originals, "the left alone");
        await SettleAsync();
        Check(DirectoryOf(right) == Month(submitted, 1), $"The right still followed: {Where()}");

        // A link ends with the group.
        Check(app.Host.Link(left.WindowId, right.WindowId), "Linking again was refused.");
        app.Host.DetachMember(right.WindowId);
        await WaitAsync(() => app.Group is null, "the group to dissolve");
        Check(app.Host.LinkOf(left.WindowId) is null, "The link outlived the group.");
    }

    private static async Task ThreePanes(Session app)
    {
        var a = app.Folder("three/a", "01.pdf", "02.pdf", "03.pdf");
        var b = app.Folder("three/b", "01.pdf", "b-only.pdf");
        var c = app.Folder("three/c", "01.pdf", "c-only.pdf");
        foreach (var root in new[] { a, b, c })
            Directory.CreateDirectory(Path.Combine(root, "Month 1"));
        var group = await app.GatherAsync(PaneLayout.Columns(3), a, b, c);
        await SettleAsync();
        List<FolderPane> Shown() => group.GetVisualDescendants().OfType<FolderPane>().ToList();
        var panes = Shown();
        var (first, second, third) = (panes.Single(p => DirectoryOf(p) == a), panes.Single(p => DirectoryOf(p) == b), panes.Single(p => DirectoryOf(p) == c));
        string Badges() => $"{Find<TextBlock>(first, "SlotText").Text} | {Find<TextBlock>(second, "SlotText").Text} | {Find<TextBlock>(third, "SlotText").Text}";
        string Where() => $"{DirectoryOf(first)} | {DirectoryOf(second)} | {DirectoryOf(third)}, badges {Badges()}, status '{StatusOf(group)}'";
        await group.ActivateAsync();
        await WaitAsync(() => group.IsActive, "the group window");

        // Compare asks which pane, and compares with the one chosen.
        await ClickRowAsync(first, "01.pdf");
        await Input.PressAsync(Key.D, Command | KeyModifiers.Shift);
        await ChooseAsync(group, "Compare with pane 3");
        await WaitAsync(() => Selected(first) is ["02.pdf", "03.pdf"] && Selected(third) is ["c-only.pdf"],
            $"what pane 1 and pane 3 lack to be selected, not {string.Join(",", Selected(first))} | {string.Join(",", Selected(third))}");
        Check(Selected(second).Count == 0, "Pane 2 was compared too.");
        Check(StatusOf(group).Contains("pane 3 (c)", StringComparison.Ordinal), StatusOf(group));

        // Link asks which pane too; only that one follows.
        await ClickRowAsync(first, "Month 1");
        await Input.PressAsync(Key.L, Command | KeyModifiers.Shift);
        await ChooseAsync(group, "Go together with pane 3");
        await WaitAsync(() => Badges() == "1 ↔ 3 | 2 | 3 ↔ 1", $"the link signs, not {Badges()}");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => DirectoryOf(first) == Path.Combine(a, "Month 1") && DirectoryOf(third) == Path.Combine(c, "Month 1"), $"panes 1 and 3 in month 1, not {Where()}");
        Check(DirectoryOf(second) == b, $"Pane 2 followed: {Where()}");
        await Input.PressAsync(Key.Back);
        await WaitAsync(() => DirectoryOf(first) == a && DirectoryOf(third) == c, $"both back, not {Where()}");
        await Input.PressAsync(Key.L, Command | KeyModifiers.Shift);
        await WaitAsync(() => Badges() == "1 | 2 | 3", $"no link, not {Badges()}");

        // Linked while pane 1 fills the window: the hidden pane follows, and the link is there when all are shown again.
        await ClickRowAsync(first, "Month 1");
        await Input.PressAsync(Key.F11);
        await WaitAsync(() => Shown() is [var only] && only == first, "only pane 1 on screen");
        await Input.PressAsync(Key.L, Command | KeyModifiers.Shift);
        await ChooseAsync(group, "Go together with pane 3");
        await WaitAsync(() => Find<TextBlock>(first, "SlotText").Text == "1/3 ↔ 3", $"the link sign while zoomed, not {Badges()}");
        Check(Shown() is [var still] && still == first, "Linking showed all panes again.");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => DirectoryOf(first) == Path.Combine(a, "Month 1") && DirectoryOf(third) == Path.Combine(c, "Month 1"), $"the hidden pane to follow, not {Where()}");
        await Input.PressAsync(Key.F11);
        await WaitAsync(() => Shown().Count == 3, "all three panes again");
        await WaitAsync(() => Badges() == "1 ↔ 3 | 2 | 3 ↔ 1", $"the link after zooming back, not {Badges()}");
        await Input.PressAsync(Key.Back);
        await WaitAsync(() => DirectoryOf(first) == a && DirectoryOf(third) == c, $"both back after zooming, not {Where()}");
        Check(DirectoryOf(second) == b, $"Pane 2 moved: {Where()}");
    }

    /// <summary>Two presses in one go, so the second comes before the folder of the first has been read.</summary>
    private static void PressTwiceAtOnce(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>The items of the menu that has the keyboard, as they read: "__" shows one "_".</summary>
    private static List<string> MenuOf(GlassWindow window) =>
        (window.FocusManager?.GetFocusedElement() as Control)?.GetVisualAncestors().OfType<MenuFlyoutPresenter>().FirstOrDefault()?
            .GetVisualDescendants().OfType<MenuItem>().Select(m => (m.Header as string ?? "").Replace("__", "_")).ToList() ?? [];

    private static async Task BackAndForwardLists(Session app)
    {
        var a = app.Folder("history/A");
        var b = Directory.CreateDirectory(Path.Combine(a, "B")).FullName;
        var c = Directory.CreateDirectory(Path.Combine(b, "C")).FullName;
        var otherB = app.Folder("history/other_place/B");
        var d = app.Folder("history/D_E");
        var window = await app.OpenAsync(a, 60, 60, 760);
        var pane = window.Pane;
        var (back, forward) = (Find<Button>(pane, "BackButton"), Find<Button>(pane, "ForwardButton"));
        foreach (var folder in new[] { b, c })
        {
            pane.NavigateTo(folder);
            await WaitAsync(() => DirectoryOf(pane) == folder, $"the pane in {folder}");
        }

        // The second press comes while B is still being looked for: it goes on to A, and nothing comes back to B.
        PressTwiceAtOnce(back);
        await WaitAsync(() => DirectoryOf(pane) == a, $"A after two quick presses of Back, not {DirectoryOf(pane)}");
        await SettleAsync();
        Check(DirectoryOf(pane) == a, $"A late arrival took the pane to {DirectoryOf(pane)}.");
        Check(!back.IsEnabled && forward.IsEnabled, "At A, Back should be off and Forward on.");

        // A right click on Forward lists B, then C; C is reached in one go.
        await window.ActivateAsync();
        await WaitAsync(() => window.IsActive, "the window");
        await Input.RightClickAsync(CenterOf(forward));
        await WaitAsync(() => MenuOf(window).SequenceEqual(["B", "C"]), $"B and C in the list of Forward, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, "C");
        await WaitAsync(() => DirectoryOf(pane) == c, $"C from the list, not {DirectoryOf(pane)}");
        Check(back.IsEnabled && !forward.IsEnabled, "At C, Back should be on and Forward off.");

        // Two folders of one name are told apart by their whole path, the nearest comes first, and "_" stays itself.
        foreach (var folder in new[] { otherB, d })
        {
            pane.NavigateTo(folder);
            await WaitAsync(() => DirectoryOf(pane) == folder, $"the pane in {folder}");
        }

        await Input.RightClickAsync(CenterOf(back));
        await WaitAsync(() => MenuOf(window).SequenceEqual([otherB, "C", b, "A"]), $"the other B, C, B and A in the list of Back, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, b);
        await WaitAsync(() => DirectoryOf(pane) == b, $"B from the list, not {DirectoryOf(pane)}");
        Check(back.IsEnabled && forward.IsEnabled, "At B, Back and Forward should both be on.");
        await Input.RightClickAsync(CenterOf(forward));
        await WaitAsync(() => MenuOf(window).SequenceEqual(["C", otherB, "D_E"]), $"C, the other B and D_E in the list of Forward, not {string.Join(", ", MenuOf(window))}");
        await Input.PressAsync(Key.Escape);
        await ClickAsync(pane, "ForwardButton");
        await WaitAsync(() => DirectoryOf(pane) == c, $"C again by Forward, not {DirectoryOf(pane)}");
    }

    private static async Task CopyNames(Session app)
    {
        var root = Tree(app, "names/Ho so", "b.txt", "a.txt", "c.txt", "Khach A/hoadon.pdf", "Khach B/hoadon.pdf");
        var window = await app.OpenAsync(root, 60, 60, 760);
        var pane = window.Pane;
        await WaitAsync(() => Names(pane).Count == 5, "the folder");
        await window.ActivateAsync();
        await WaitAsync(() => window.IsActive, "the window");

        // Chosen as c, then a: copied as the list shows them.
        await ClickRowAsync(pane, "c.txt");
        List(pane).SelectedItems!.Add(pane.VisibleItems.Single(i => i.Name == "a.txt"));
        await SettleAsync();
        await Input.RightClickAsync(await RowAsync(pane, "a.txt"));
        await WaitAsync(() => MenuOf(window).Contains("Copy Name") && !MenuOf(window).Contains("Copy Relative Path"), $"Copy Name in the menu, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, "Copy Name");
        await WaitAsync(() => StatusOf(window).Contains("Copied 2 name(s).", StringComparison.Ordinal), $"the status, not '{StatusOf(window)}'");
        var text = await window.Clipboard!.TryGetTextAsync();
        Check(text == string.Join(Environment.NewLine, "a.txt", "c.txt"), $"The clipboard has '{text}'.");

        // Found below: their way from the open folder, so the two of one name stay apart.
        await SearchAsync(pane, "hoadon");
        await ClickAsync(pane, "SubfoldersButton");
        await WaitAsync(() => Names(pane).Count == 2, "the two found");
        await window.ActivateAsync();
        List(pane).SelectedItems!.Clear();
        foreach (var item in pane.VisibleItems.ToList())
            List(pane).SelectedItems!.Add(item);
        await SettleAsync();
        await Input.RightClickAsync(await RowAsync(pane, "hoadon.pdf"));
        await WaitAsync(() => MenuOf(window).Contains("Copy Relative Path") && !MenuOf(window).Contains("Copy Name"), $"Copy Relative Path in the menu, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, "Copy Relative Path");
        await WaitAsync(() => StatusOf(window).Contains("Copied 2 relative path(s).", StringComparison.Ordinal), $"the status, not '{StatusOf(window)}'");
        text = await window.Clipboard!.TryGetTextAsync();
        var lines = text?.Split(Environment.NewLine).Order(StringComparer.Ordinal).ToList() ?? [];
        Check(lines.SequenceEqual([Path.Combine("Khach A", "hoadon.pdf"), Path.Combine("Khach B", "hoadon.pdf")]), $"The clipboard has '{text}'.");
    }

    private static async Task IntoNewFolder(Session app)
    {
        var root = app.Folder("into new folder", "a.txt", "b.txt", "c.txt");
        var window = await app.OpenAsync(root, 60, 60, 760);
        var pane = window.Pane;
        await WaitAsync(() => Names(pane).Count == 3, "the folder");
        await window.ActivateAsync();
        await WaitAsync(() => window.IsActive, "the window");

        await ClickRowAsync(pane, "a.txt");
        List(pane).SelectedItems!.Add(pane.VisibleItems.Single(i => i.Name == "b.txt"));
        await SettleAsync();
        await Input.RightClickAsync(await RowAsync(pane, "b.txt"));
        await WaitAsync(() => MenuOf(window).Contains("Put into a new folder..."), $"the entry in the menu, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, "Put into a new folder");
        await WaitAsync(() => window.OwnedWindows.Count == 1, "the question for the name");
        await SettleAsync();
        await Input.TypeAsync("Trip");
        await Input.PressAsync(Key.Enter);
        await WaitAsync(() => Names(pane) is ["Trip", "c.txt"], $"the new folder beside c.txt, not {string.Join(", ", Names(pane))}");
        await WaitAsync(() => Selected(pane) is ["Trip"], "the new folder to be chosen");
        Check(File.Exists(Path.Combine(root, "Trip", "a.txt")) && File.Exists(Path.Combine(root, "Trip", "b.txt")), "The files are not in the new folder.");
        Check(app.Host.History.Latest?.Description == "New folder 'Trip' with 2 items", $"The step for Ctrl+Z is '{app.Host.History.Latest?.Description}'.");

        await ClickRowAsync(pane, "c.txt");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => Names(pane) is ["a.txt", "b.txt", "c.txt"], "one Ctrl+Z to bring both home and take the folder away");
    }

    private static async Task PasteIntoFolder(Session app)
    {
        var root = app.Folder("pasteinto", "doc.txt");
        app.Folder("pasteinto/box");
        var window = await app.OpenAsync(root, 60, 60, 760);
        var pane = window.Pane;
        await WaitAsync(() => Names(pane) is ["box", "doc.txt"], "the folder");
        await window.ActivateAsync();
        await WaitAsync(() => window.IsActive, "the window");

        // Without files on the clipboard the entry is not offered.
        await window.Clipboard!.SetTextAsync("just text");
        await ClickRowAsync(pane, "box");
        await Input.RightClickAsync(await RowAsync(pane, "box"));
        await WaitAsync(() => MenuOf(window).Any(m => m.StartsWith("Paste (", StringComparison.Ordinal)), "the menu");
        Check(!MenuOf(window).Any(m => m.StartsWith("Paste into", StringComparison.Ordinal)), "Paste into is offered with no files on the clipboard.");
        await Input.PressAsync(Key.Escape);

        await ClickRowAsync(pane, "doc.txt");
        await Input.PressAsync(Key.C, Command);
        await Task.Delay(300);
        await ClickRowAsync(pane, "box");
        await Input.RightClickAsync(await RowAsync(pane, "box"));
        await WaitAsync(() => MenuOf(window).Contains("Paste into 'box'"), $"the entry naming the folder, not {string.Join(", ", MenuOf(window))}");
        await ChooseAsync(window, "Paste into 'box'");
        await WaitAsync(() => File.Exists(Path.Combine(root, "box", "doc.txt")), "the file in the chosen folder");
        await SettleAsync();
        Check(DirectoryOf(pane) == root, "The pane went into the folder.");
        Check(Names(pane) is ["box", "doc.txt"], $"The open folder changed: {string.Join(", ", Names(pane))}.");

        // Ctrl+V keeps its meaning: into the folder shown, with a new name beside the original.
        await ClickRowAsync(pane, "box");
        await Input.PressAsync(Key.V, Command);
        await WaitAsync(() => Names(pane).Count == 3, $"the copy here, not {string.Join(", ", Names(pane))}");
        Check(Directory.GetFiles(Path.Combine(root, "box")).Length == 1, "Ctrl+V pasted into the chosen folder.");
    }

    private static async Task PasteAsFile(Session app)
    {
        var root = app.Folder("pasteasfile", "Pasted text.txt");
        var window = await app.OpenAsync(root, 60, 60, 760);
        var pane = window.Pane;
        await WaitAsync(() => Names(pane) is ["Pasted text.txt"], "the folder");
        await window.ActivateAsync();
        await WaitAsync(() => window.IsActive, "the window");

        async Task SaveAsync(string expectedName)
        {
            await Input.RightClickAsync(CenterOf(List(pane)));
            await WaitAsync(() => MenuOf(window).Contains("Paste as a file..."), $"the entry in the menu, not {string.Join(", ", MenuOf(window))}");
            await ChooseAsync(window, "Paste as a file");
            await WaitAsync(() => window.OwnedWindows.Count == 1, "the question for the name");
            await SettleAsync();
            var suggested = window.OwnedWindows[0].GetVisualDescendants().OfType<TextBox>().Single().Text;
            Check(suggested == expectedName, $"The name suggested is '{suggested}', not '{expectedName}'.");
            await Input.PressAsync(Key.Enter);
            await WaitAsync(() => File.Exists(Path.Combine(root, expectedName)), $"'{expectedName}' to be saved");
        }

        // Text, as a program puts it there; the name that is taken is not suggested and the file there stays.
        await window.Clipboard!.SetTextAsync("Dòng một\r\nDòng hai");
        await SaveAsync("Pasted text (2).txt");
        Check(File.ReadAllText(Path.Combine(root, "Pasted text (2).txt")) == "Dòng một\r\nDòng hai", "The text was not saved as it was.");
        Check(File.ReadAllText(Path.Combine(root, "Pasted text.txt")) == "Pasted text.txt", "The file that was there changed.");

        // A picture, as a screenshot puts it there: a bitmap of Windows, saved as PNG.
        if (OperatingSystem.IsWindows())
        {
            using (var put = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -STA -Command \"Add-Type -AssemblyName System.Windows.Forms,System.Drawing; $b = New-Object System.Drawing.Bitmap 40,30; " +
                "$g = [System.Drawing.Graphics]::FromImage($b); $g.Clear([System.Drawing.Color]::OrangeRed); [System.Windows.Forms.Clipboard]::SetImage($b)\"")
                { UseShellExecute = false, CreateNoWindow = true })!)
                await put.WaitForExitAsync();
            await SaveAsync("Pasted picture.png");
            var png = await File.ReadAllBytesAsync(Path.Combine(root, "Pasted picture.png"));
            Check(png.Length > 8 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G', "The picture was not saved as PNG.");
            using var saved = new Avalonia.Media.Imaging.Bitmap(Path.Combine(root, "Pasted picture.png"));
            Check(saved.PixelSize.Width == 40 && saved.PixelSize.Height == 30, $"The picture is {saved.PixelSize}, not 40x30.");
        }

        await ClickRowAsync(pane, "Pasted text.txt");
        await Input.PressAsync(Key.Z, Command);
        await WaitAsync(() => !File.Exists(Path.Combine(root, OperatingSystem.IsWindows() ? "Pasted picture.png" : "Pasted text (2).txt")), "Ctrl+Z to take the latest new file away");
    }

    /// <summary>Clicks the item of an open menu of this window whose text starts so.</summary>
    private static async Task ChooseAsync(GlassWindow window, string startsWith)
    {
        // The menu takes the keyboard when it opens: its items are beside the one in focus.
        MenuItem? item = null;
        await WaitAsync(() => (item = (window.FocusManager?.GetFocusedElement() as Control)?.GetVisualAncestors().OfType<MenuFlyoutPresenter>().FirstOrDefault()?
            .GetVisualDescendants().OfType<MenuItem>()
            .FirstOrDefault(m => (m.Header as string)?.Replace("__", "_").StartsWith(startsWith, StringComparison.Ordinal) == true)) is { IsEffectivelyVisible: true },
            $"the menu item '{startsWith}'");
        await SettleAsync();
        await Input.ClickAsync(CenterOf(item!));
    }

    private static async Task SearchStaysResponsive(Session app)
    {
        var root = app.Folder("big");
        for (var i = 0; i < 2500; i++)
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, $"k{i % 50}", $"d{i}")).FullName;
            File.WriteAllText(Path.Combine(folder, $"drop-{i}.txt"), "");
            File.WriteAllText(Path.Combine(folder, $"keep-{i}.txt"), "");
        }

        var window = await app.OpenAsync(root, 60, 60, 760);
        var pane = window.Pane;
        await SearchAsync(pane, "no such name");
        await ClickAsync(pane, "SubfoldersButton");

        // The thread of the windows must stay free: a short wait is never much longer than asked.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var late = TimeSpan.Zero;
        var searching = 0;
        while (clock.ElapsedMilliseconds < 4000 && !StatusOf(window).Contains("found in", StringComparison.Ordinal))
        {
            var step = System.Diagnostics.Stopwatch.StartNew();
            await Task.Delay(20);
            late = TimeSpan.FromTicks(Math.Max(late.Ticks, (step.Elapsed - TimeSpan.FromMilliseconds(20)).Ticks));
            if (StatusOf(window).StartsWith("Searching", StringComparison.Ordinal))
                searching++;
        }

        Check(StatusOf(window).Contains("0 found in", StringComparison.Ordinal), $"The search did not end well: {StatusOf(window)}");
        Check(late < TimeSpan.FromMilliseconds(250), $"The window was held up for {late.TotalMilliseconds:F0} ms during the search.");
        Console.WriteLine($"       {searching} checks while searching, held up at most {late.TotalMilliseconds:F0} ms");

        // Changed while it runs: only the new one's results show.
        await SearchAsync(pane, "drop");
        await Task.Delay(300);
        Find<TextBox>(pane, "FilterBox").Text = "keep-7";
        await WaitAsync(() => StatusOf(window).Contains("found in", StringComparison.Ordinal) && Names(pane).Count > 0, "the second search", 15000);
        await Task.Delay(500);
        Check(Names(pane).All(n => n.StartsWith("keep-7", StringComparison.Ordinal)), $"The first search leaked in: {Names(pane).FirstOrDefault(n => !n.StartsWith("keep-7", StringComparison.Ordinal))}");
        Check(Names(pane).Count == 1 + 10 + 100, $"Found {Names(pane).Count} instead of the 111 names with keep-7.");
    }
}
