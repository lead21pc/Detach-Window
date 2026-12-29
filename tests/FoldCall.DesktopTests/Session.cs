using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using FoldCall.Core;
using FoldCall.UI;

namespace FoldCall.DesktopTests;

public sealed class TestFailure(string message) : Exception(message);

/// <summary>The running app as the tests see it, with temporary folders to work in.</summary>
internal sealed class Session(WindowHost host, string root, string? screenshots)
{
    public WindowHost Host { get; } = host;

    public IEnumerable<FolderWindow> Folders => Host.Windows.OfType<FolderWindow>();
    public GroupWindow? Group => Host.Windows.OfType<GroupWindow>().SingleOrDefault();

    public string Folder(string name, params string[] files)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        foreach (var file in files)
            File.WriteAllText(Path.Combine(dir, file), file);
        return dir;
    }

    public async Task<FolderWindow> OpenAsync(string directory, int x, int y, int width = 520, int height = 380)
    {
        Host.SummonDirectory(directory);
        var window = Folders.Single(f => WorkspaceCoordinator.PathsEqual(DirectoryOf(f.Pane), directory));
        await SettleAsync();
        window.ShowAt(new WindowBounds(x, y, width, height));
        await SettleAsync();
        await WaitAsync(() => window.IsActive, "the new window to become active");
        return window;
    }

    /// <summary>Gathers folders into one window without leaving a preset behind.</summary>
    public async Task<GroupWindow> GatherAsync(PaneLayout shape, params string[] directories)
    {
        var preset = Host.Workspace.SavePreset("Gathered", [new PresetItem { Directories = directories.ToList(), Shape = shape }]);
        Host.Press(preset.Id);
        var id = Host.Workspace.ShownBy(preset.Id)[0];
        Host.DeletePreset(preset.Id);
        await SettleAsync();
        return Host.Windows.OfType<GroupWindow>().Single(w => w.Id == id);
    }

    public static string DirectoryOf(FolderPane pane) => pane.Find<TextBox>("AddressBox")!.Text!;

    public static List<string> Names(FolderPane pane) => pane.VisibleItems.Select(i => i.Name).ToList();

    public static ListBox List(FolderPane pane) =>
        new[] { "DetailsListView", "IconsListView", "ListListView" }.Select(pane.Find<ListBox>).FirstOrDefault(l => l is { IsVisible: true }) ?? pane.Find<ListBox>("DetailsListView")!;

    public static List<string> Selected(FolderPane pane) => List(pane).SelectedItems!.OfType<FileEntryViewModel>().Select(i => i.Name).ToList();

    public static PixelPoint CenterOf(Control control) => control.PointToScreen(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2));

    public static async Task<PixelPoint> RowAsync(FolderPane pane, string name)
    {
        Control? row = null;
        await WaitAsync(
            () => pane.VisibleItems.FirstOrDefault(i => i.Name == name) is { } item && (row = List(pane).ContainerFromItem(item)) is not null,
            $"row '{name}'");
        // On the name rather than in the middle, which may be covered by another window.
        return row!.PointToScreen(new Point(Math.Min(60, row!.Bounds.Width / 2), row!.Bounds.Height / 2));
    }

    public static async Task ClickRowAsync(FolderPane pane, string name, int count = 1) => await Input.ClickAsync(await RowAsync(pane, name), count);

    /// <summary>Clicks a button for real: it must be on screen and not covered.</summary>
    public static async Task ClickAsync(Visual where, string name)
    {
        Button? button = null;
        await WaitAsync(() => (button = where.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name && b.IsEffectivelyVisible)) is { IsEffectivelyEnabled: true }, $"button '{name}'");
        await Input.ClickAsync(CenterOf(button!));
    }

    public static T Find<T>(Visual where, string name) where T : Control =>
        where.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new TestFailure($"There is no '{name}'.");

    public static KeyModifiers Command => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>Long enough for the window manager to have the last word on position and focus.</summary>
    public static Task SettleAsync() => Task.Delay(OperatingSystem.IsMacOS() ? 900 : 450);

    public static async Task WaitAsync(Func<bool> condition, string what, int timeoutMs = 6000)
    {
        for (var watch = Stopwatch.StartNew(); !condition(); await Task.Delay(50))
        {
            if (watch.ElapsedMilliseconds > timeoutMs)
                throw new TestFailure($"Timed out waiting for {what}.");
        }
    }

    public async Task ScreenshotAsync(string name, WindowBounds? area = null)
    {
        if (screenshots is null)
            return;

        await Task.Delay(500);
        var file = Path.Combine(screenshots, name + ".png");
        try
        {
            using var process = OperatingSystem.IsWindows()
                ? Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command",
                    "Add-Type -AssemblyName System.Windows.Forms,System.Drawing;" +
                    (area is { } a ? $"$s=New-Object Drawing.Rectangle {a.X},{a.Y},{a.Width},{a.Height};" : "$s=[Windows.Forms.SystemInformation]::VirtualScreen;") +
                    "$b=New-Object Drawing.Bitmap $s.Width,$s.Height;" +
                    "[Drawing.Graphics]::FromImage($b).CopyFromScreen($s.Location,[Drawing.Point]::Empty,$s.Size);" +
                    $"$b.Save('{file}')"]) { CreateNoWindow = true })
                : OperatingSystem.IsMacOS()
                    ? Process.Start("screencapture", ["-x", file])
                    : Process.Start("import", ["-window", "root", file]);
            await process!.WaitForExitAsync();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception)
        {
            Console.WriteLine($"       (no screenshot: {ex.Message})");
        }
    }

    /// <summary>Closes everything, as a user would, so the next test starts from nothing.</summary>
    public async Task ResetAsync()
    {
        Host.CancelBind();
        if (Host.IsRecording && Host.Windows.FirstOrDefault() is { } recording)
            Host.ToggleRecording(recording);
        foreach (var preset in Host.Presets.ToList())
            Host.DeletePreset(preset.Id);
        foreach (var window in Host.Windows.ToList())
            window.Close();
        await WaitAsync(() => Host.Windows.Count == 0, "all windows to close");
        await Task.Delay(200);
    }
}
