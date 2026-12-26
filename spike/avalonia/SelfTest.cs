using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.VisualTree;
using FolderWorkspace.Core;

namespace FolderWorkspace.Spike;

/// <summary>Answers the questions this spike exists for, on whatever desktop it runs, and takes screenshots.</summary>
internal static class SelfTest
{
    private static readonly List<string> Report = new();
    private static int _failed;

    public static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, Workspace workspace, string outputDirectory, bool mouse)
    {
        Directory.CreateDirectory(outputDirectory);
        var root = Directory.CreateTempSubdirectory("fw_spike_").FullName;
        try
        {
            await RunChecksAsync(workspace, outputDirectory, root, mouse);
        }
        catch (Exception ex)
        {
            Check(false, $"Unexpected error: {ex}");
        }

        Directory.Delete(root, recursive: true);
        Log($"Summary: {_failed} failed");
        await File.WriteAllLinesAsync(Path.Combine(outputDirectory, "report.txt"), Report);
        desktop.Shutdown(_failed == 0 ? 0 : 1);
    }

    private static async Task RunChecksAsync(Workspace workspace, string output, string root, bool mouse)
    {
        // Something colourful behind the windows, so the screenshots show whether they are translucent.
        var stripes = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        for (var i = 0; i < 40; i++)
            stripes.Children.Add(new Border { Width = 70, Background = i % 2 == 0 ? Brushes.DeepSkyBlue : Brushes.Crimson, Height = 2000 });
        var wallpaper = new Window { WindowDecorations = WindowDecorations.None, WindowState = WindowState.Maximized, Content = stripes, ShowInTaskbar = false };
        wallpaper.Show();
        await Task.Delay(800);

        WindowBounds[] wanted = [new(60, 90, 420, 260), new(540, 120, 400, 240), new(200, 420, 440, 250)];
        string[] names = ["footage", "audio", "export"];
        var folders = new List<FolderWindow>();
        for (var i = 0; i < names.Length; i++)
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, names[i])).FullName;
            await File.WriteAllTextAsync(Path.Combine(directory, $"{names[i]}-1.txt"), "x");
            await File.WriteAllTextAsync(Path.Combine(directory, $"{names[i]}-2.txt"), "x");
            folders.Add(workspace.Open(directory, wanted[i]));
        }

        await Task.Delay(1500);
        var first = folders[0];
        Log($"OS: {System.Runtime.InteropServices.RuntimeInformation.OSDescription}; window type: {first.TryGetPlatformHandle()?.HandleDescriptor}; scaling: {first.DesktopScaling}");
        Log($"Transparency: {first.ActualTransparencyLevel}; extended into title bar: {first.IsExtendedIntoWindowDecorations}; decoration margin: {first.WindowDecorationMargin}");

        var homes = folders.Select(WindowPlacement.Read).ToList();
        for (var i = 0; i < names.Length; i++)
            Check(homes[i] == wanted[i], $"'{names[i]}' opens where asked: {Text(wanted[i])}, got {Text(homes[i])}");
        await ScreenshotAsync(output, "1-separate");
        CheckGlass(Path.Combine(output, "1-separate.png"), homes[0]);

        await RoundTripAsync(workspace, folders, homes, output, "first time");
        if (mouse)
            await MouseAsync(workspace, folders, homes, output);

        // The user moves a window; from then on that is its home.
        folders[1].Position = new PixelPoint(620, 60);
        await Task.Delay(700);
        homes = folders.Select(WindowPlacement.Read).ToList();
        Check(homes[1].X == 620 && homes[1].Y == 60, $"A window can be moved to 620,60, got {Text(homes[1])}");
        await RoundTripAsync(workspace, folders, homes, null, "after moving one window");
        wallpaper.Close();
    }

    private static async Task RoundTripAsync(Workspace workspace, List<FolderWindow> folders, List<WindowBounds> homes, string? output, string context)
    {
        workspace.ToggleBind(folders[0].Id);
        workspace.Pick(folders[1].Id);
        await Task.Delay(700);
        workspace.Pick(folders[2].Id);
        await Task.Delay(1000);
        Check(workspace.Groups.Count == 1 && workspace.Groups.Single().IsVisible && folders.All(f => !f.IsVisible), $"Binding gathers three folders in one window ({context})");
        if (output is not null)
            await ScreenshotAsync(output, "2-bound");

        workspace.DetachAll(workspace.Groups.Single().Id);
        await Task.Delay(1200);
        for (var i = 0; i < folders.Count; i++)
        {
            var now = WindowPlacement.Read(folders[i]);
            Check(folders[i].IsVisible && now == homes[i], $"'{folders[i].Title}' returns home ({context}): {Text(homes[i])}, got {Text(now)}");
        }

        if (output is not null)
            await ScreenshotAsync(output, "3-returned");
    }

    /// <summary>
    /// Measures the picture itself: the coloured stripes must show through, and white glass must stay light.
    /// The level that Avalonia reports says nothing about what the desktop really draws.
    /// </summary>
    private static void CheckGlass(string file, WindowBounds window)
    {
        if (!File.Exists(file))
        {
            Log("Skipped: no screenshot, so the background was not measured");
            return;
        }

        using var image = new Avalonia.Media.Imaging.Bitmap(file);
        var stride = image.PixelSize.Width * 4;
        var pixels = new byte[stride * image.PixelSize.Height];
        unsafe
        {
            fixed (byte* p = pixels)
                image.CopyPixels(new PixelRect(image.PixelSize), (IntPtr)p, pixels.Length, stride);
        }

        foreach (var (name, y) in new[] { ("title bar", window.Y + 20), ("list", window.Y + window.Height - 40) })
        {
            int low = 255, high = 0, brightest = 255;
            for (var x = window.X + 150; x < window.X + 300; x++)
            {
                var i = y * stride + x * 4;
                low = Math.Min(low, Math.Min(pixels[i], pixels[i + 2]));
                high = Math.Max(high, Math.Min(pixels[i], pixels[i + 2]));
                brightest = Math.Min(brightest, Math.Max(pixels[i], pixels[i + 2]));
            }

            Check(high - low >= 12 && brightest >= 170, $"Background shows through the {name} (contrast {high - low}, brightness {brightest})");
        }
    }

    /// <summary>The same journey, but with a real mouse: press bind, click two folders, press detach, drag a title bar.</summary>
    private static async Task MouseAsync(Workspace workspace, List<FolderWindow> folders, List<WindowBounds> homes, string output)
    {
        folders[0].Activate();
        await Task.Delay(500);
        await ClickButtonAsync(folders[0], "Bind");
        await Task.Delay(500);
        Check(workspace.BindSource == folders[0].Id, "Mouse: the bind button in the title bar works");
        await ScreenshotAsync(output, "4-picking");
        await Mouse.ClickAsync(folders[1].PointToScreen(new Point(200, 170)));
        await Task.Delay(1000);
        Check(!folders[1].IsVisible, "Mouse: one click on a window in the background binds it");
        await Mouse.ClickAsync(folders[2].PointToScreen(new Point(200, 170)));
        await Task.Delay(1000);
        Check(!folders[2].IsVisible && workspace.Groups.Count == 1, "Mouse: one click on a third window adds it");
        if (workspace.Groups.Count == 1)
        {
            await ClickButtonAsync(workspace.Groups.Single(), "Detachall");
            await Task.Delay(1200);
        }

        Check(workspace.Groups.Count == 0 && folders.All(f => f.IsVisible) && folders.Select(WindowPlacement.Read).SequenceEqual(homes), "Mouse: detach sends every window home");

        var bar = folders[1].PointToScreen(new Point(200, 22));
        await Mouse.DragAsync(bar, new PixelPoint(bar.X + 60, bar.Y - 36));
        await Task.Delay(500);
        var moved = WindowPlacement.Read(folders[1]);
        Check(Math.Abs(moved.X - homes[1].X - 60) <= 10 && Math.Abs(moved.Y - homes[1].Y + 36) <= 10, $"Mouse: dragging our title bar moves the window by 60,-36, got {moved.X - homes[1].X},{moved.Y - homes[1].Y}");
    }

    private static Task ClickButtonAsync(Window window, string name)
    {
        var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
        return Mouse.ClickAsync(button.PointToScreen(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2)));
    }

    private static string Text(WindowBounds b) => $"{b.X},{b.Y} {b.Width}x{b.Height}";

    private static void Check(bool ok, string text)
    {
        if (!ok)
            _failed++;
        Log($"[{(ok ? "PASS" : "FAIL")}] {text}");
    }

    private static void Log(string text)
    {
        Report.Add(text);
        Console.WriteLine(text);
    }

    private static async Task ScreenshotAsync(string directory, string name)
    {
        var file = Path.Combine(Path.GetFullPath(directory), name + ".png");
        var (tool, arguments) = OperatingSystem.IsWindows()
            ? ("powershell", new[] { "-NoProfile", "-Command", $"Add-Type -AssemblyName System.Windows.Forms,System.Drawing; $b=[Windows.Forms.Screen]::PrimaryScreen.Bounds; $i=New-Object Drawing.Bitmap $b.Width,$b.Height; [Drawing.Graphics]::FromImage($i).CopyFromScreen(0,0,0,0,$i.Size); $i.Save('{file}')" })
            : OperatingSystem.IsMacOS()
                ? ("screencapture", new[] { "-x", file })
                : ("import", new[] { "-window", "root", file });
        try
        {
            using var process = Process.Start(tool, arguments);
            await process.WaitForExitAsync(new CancellationTokenSource(15000).Token);
        }
        catch (Exception ex)
        {
            Log($"No screenshot '{name}': {ex.Message}");
        }
    }
}
