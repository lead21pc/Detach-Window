using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FoldCall;
using FoldCall.DesktopTests;
using FoldCall.UI;
using FoldCall.Platform;

// Runs the real app inside this process and drives it with real mouse and keyboard input. Usage:
//   dotnet run --project tests/FoldCall.DesktopTests -- [--only <text>] [--part <n>/<of>] [--screenshots <folder>] [--measure-drag] [--demo <folder> --films <folder>]
// It uses a data folder of its own. Do not touch the computer until it finishes.

// Real IFileOperation / SHFileOperation, synthetic temporary data, fake Recycle Bin. No UI input or real bin changes.
if (args.Contains("--undo-safety"))
{
    if (!OperatingSystem.IsWindows()) return 2;
    var errors = 0;
    var cases = UndoSafety.CasesFor(DesktopFileShell.Create);
    foreach (var (name, run) in cases)
    {
        try { await run(); Console.WriteLine($"[PASS] {name}"); }
        catch (Exception ex) { errors++; Console.WriteLine($"[FAIL] {name}: {ex}"); }
    }
    var checkedCases = cases.Length;
    try
    {
        if (await UndoSafety.CrossVolumeAsync(DesktopFileShell.Create))
        {
            checkedCases++;
            Console.WriteLine("[PASS] Actual cross-volume file and directory moves are refused safely by undo");
        }
        else Console.WriteLine("[SKIP] No second verified local NTFS volume for cross-volume undo");
    }
    catch (Exception ex) { checkedCases++; errors++; Console.WriteLine($"[FAIL] Cross-volume undo: {ex}"); }
    Console.WriteLine($"Windows undo: {checkedCases - errors} passed, {errors} failed. Fake bin only.");
    return errors == 0 ? 0 : 1;
}

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

var only = Option("--only");
var part = (Option("--part") ?? "1/1").Split('/').Select(int.Parse).ToArray();
var screenshots = Option("--screenshots") is { } folder ? Directory.CreateDirectory(folder).FullName : null;

// macOS keeps its temporary folder behind a link; the app shows the folder it was given.
var root = Directory.CreateTempSubdirectory("fw_desktop_").FullName;
Environment.SetEnvironmentVariable("FOLDCALL_DATA_DIR", Path.Combine(root, "profile"));
Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(root, "share"));
Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(root, "config"));

var failed = 0;
var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown, Args = ["--tray"] };
var thread = new Thread(() =>
{
    FoldCall.Program.BuildAvaloniaApp().SetupWithLifetime(lifetime);
    Dispatcher.UIThread.Post(() => _ = RunAsync());
    lifetime.Start([]);
});

// Windows needs a single-threaded apartment for drag and drop; macOS only allows windows on the first thread.
if (OperatingSystem.IsWindows())
{
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
}
else
{
    FoldCall.Program.BuildAvaloniaApp().SetupWithLifetime(lifetime);
    Dispatcher.UIThread.Post(() => _ = RunAsync());
    lifetime.Start([]);
}

try
{
    Directory.Delete(root, recursive: true);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Console.WriteLine($"Could not delete {root}: {ex.Message}");
}

return failed == 0 ? 0 : 1;

async Task RunAsync()
{
    // For the report of a failed test: what actually reached the app.
    var keys = new List<string>();
    InputElement.KeyDownEvent.AddClassHandler<TopLevel>(
        (window, e) => keys.Add($"{e.KeyModifiers}+{e.Key} ({e.PhysicalKey}) to {(window as Window)?.Title}"), RoutingStrategies.Tunnel, handledEventsToo: true);
    var session = new Session(((App)Application.Current!).Host!, Path.Combine(root, "files"), screenshots);
    if (args.Contains("--measure-drag") || Option("--demo") is not null)
    {
        try
        {
            await (Option("--demo") is { } demo ? new Demo(session, demo, Option("--films") ?? demo).RunAsync() : DragMeasurement.RunAsync(session));
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine(ex);
        }

        await session.ResetAsync();
        session.Host.Exit();
        return;
    }

    var selected = Tests.All
        .Where((t, i) => i % part[1] == part[0] - 1 && (only is null || t.Name.Contains(only, StringComparison.OrdinalIgnoreCase)))
        .ToList();
    foreach (var (name, run) in selected)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var test = run(session);
            if (await Task.WhenAny(test, Task.Delay(60000)) != test)
                throw new TestFailure("The test did not finish within a minute.");
            await test;
            Console.WriteLine($"[PASS] {name} ({watch.Elapsed.TotalSeconds:F1}s)");
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {(ex is TestFailure ? ex.Message : ex)}");
            foreach (var window in session.Host.Windows)
                Console.WriteLine($"       {window.Title}: active={window.IsActive}, focus={window.FocusManager?.GetFocusedElement()}");
            foreach (var pane in session.Host.Windows.SelectMany(w => w.GetVisualDescendants().OfType<FolderPane>()))
            {
                var error = pane.Find<UserControl>("ErrorBar") is { IsVisible: true } bar
                    ? string.Join(" ", bar.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)) : "none";
                Console.WriteLine($"       {Session.DirectoryOf(pane)}: {string.Join(", ", Session.Names(pane).Take(8))}; error: {error}");
            }

            Console.WriteLine($"       keys: {string.Join("; ", keys.TakeLast(5))}");
            await session.ScreenshotAsync($"failed-{failed}");
        }

        try
        {
            await session.ResetAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"       (reset: {ex.Message})");
        }
    }

    Console.WriteLine($"Summary: {selected.Count - failed} passed, {failed} failed.");
    if (selected.Count == 0)
        failed = 1;
    session.Host.Exit();
}
