using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FolderWorkspace.Core;
using FolderWorkspace.UI;
using static FolderWorkspace.DesktopTests.Session;

namespace FolderWorkspace.DesktopTests;

/// <summary>
/// Drags a window by its title bar in circles, once for each background, and reports how closely it follows the mouse.
/// Blurred windows are known to lag behind on some versions of Windows 10. Run with --measure-drag, on Windows only.
/// </summary>
internal static class DragMeasurement
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(4);

    public static async Task RunAsync(Session app)
    {
        // Hides whatever is on the screen, and shows how see-through the window is.
        var backdrop = new Window
        {
            Title = "Backdrop",
            WindowDecorations = WindowDecorations.None,
            WindowState = WindowState.Maximized,
            ShowInTaskbar = false,
            Background = new LinearGradientBrush
            {
                SpreadMethod = GradientSpreadMethod.Repeat,
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(120, 60, RelativeUnit.Absolute),
                GradientStops = { new(Colors.SteelBlue, 0), new(Colors.SteelBlue, 0.5), new(Colors.Orange, 0.5), new(Colors.Orange, 1) }
            }
        };
        backdrop.Show();
        try
        {
            var files = Enumerable.Range(0, 200).Select(i => $"file{i:D3}.txt").ToArray();
            await app.OpenAsync(app.Folder("below", files), 300, 230, 1300, 800);
            var window = await app.OpenAsync(app.Folder("dragged", files), 500, 300, 900, 620);
            // With Ctrl the window below shows all the time where the folder would go.
            foreach (var (kind, control) in new[] { GlassKind.Blur, GlassKind.Clear, GlassKind.Solid, GlassKind.Blur }.SelectMany(k => new[] { (k, false), (k, true) }))
            {
                app.Host.SetGlass(kind, WorkspacePersistedState.DefaultGlassOpacity);
                window.ShowAt(new WindowBounds(500, 300, 900, 620));
                await Task.Delay(600);
                await app.ScreenshotAsync($"look-{kind}", window.ReadBounds());
                var grip = window.PointToScreen(new Point(300, 18));
                var hwnd = window.TryGetPlatformHandle()!.Handle;
                window.Activate();
                await Task.Delay(200);
                if (RootAt(grip) is var top && top != hwnd)
                    Console.WriteLine($"  Covered by {Describe(app, top)}, visible: {window.IsVisible}, state: {window.WindowState}, at {window.ReadBounds()}.");
                var result = await Task.Run(() => Drag(hwnd, grip, control));
                Console.WriteLine($"{kind,-6}{(control ? "+Ctrl" : ""),-6}(shown as {window.ActualTransparencyLevel}): {result}");
                await SettleAsync();
                Console.WriteLine($"  After it: {window.WindowState}, at {window.ReadBounds()}, active: {window.IsActive}.");
            }
        }
        finally
        {
            backdrop.Close();
            Input.HoldControl(false);
        }
    }

    private static string Drag(IntPtr hwnd, PixelPoint grip, bool control)
    {
        Input.GetWindowRect(hwnd, out var start);
        var path = new List<(double Ms, int X)>();
        var seen = new List<(double Ms, int X)>();
        var frames = new List<double>();
        var clock = Stopwatch.StartNew();
        var done = false;

        // One sample per frame that Windows puts on the screen.
        var sampler = new Thread(() =>
        {
            var last = clock.Elapsed.TotalMilliseconds;
            while (!Volatile.Read(ref done))
            {
                DwmFlush();
                var now = clock.Elapsed.TotalMilliseconds;
                Input.GetWindowRect(hwnd, out var r);
                frames.Add(now - last);
                seen.Add((now, r.Left - start.Left));
                last = now;
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };

        Input.Press(grip, down: true);
        try
        {
            Thread.Sleep(50);
            sampler.Start();
            if (control)
                Input.HoldControl(true);
            // Like a mouse that reports 250 times a second.
            for (var next = clock.Elapsed; clock.Elapsed < Duration; next += TimeSpan.FromMilliseconds(4))
            {
                while (clock.Elapsed < next)
                    Thread.SpinWait(50);
                var angle = clock.Elapsed.TotalSeconds * 2 * Math.PI / 1.2;
                var (dx, dy) = ((int)(300 * Math.Sin(angle)), (int)(150 * (1 - Math.Cos(angle))));
                Input.MoveTo(new PixelPoint(grip.X + dx, grip.Y + dy));
                path.Add((clock.Elapsed.TotalMilliseconds, dx));
            }
        }
        finally
        {
            // Released first, otherwise the window would join.
            if (control)
            {
                Input.HoldControl(false);
                Thread.Sleep(150);
            }

            Input.Press(grip, down: false);
            Volatile.Write(ref done, true);
            sampler.Join();
        }

        // The first moments are the start of the drag, not its flow.
        var samples = seen.Where(s => s.Ms > 500).ToList();
        var steady = frames.Skip(seen.Count - samples.Count).Order().ToList();
        var updates = samples.Zip(samples.Skip(1)).Count(p => p.First.X != p.Second.X);
        var seconds = (samples[^1].Ms - samples[0].Ms) / 1000;
        // The delay for which the mouse path fits the window path best.
        var delay = Enumerable.Range(0, 100).Select(i => i * 2.0).MinBy(d => samples.Average(s => Math.Abs(At(path, s.Ms - d) - s.X)));
        return $"{updates / seconds:F0} positions/s of {samples.Count / seconds:F0} frames/s, {delay:F0} ms behind the mouse, " +
               $"frame time median {steady[steady.Count / 2]:F1} ms, 99 % under {steady[steady.Count * 99 / 100]:F1} ms, worst {steady[^1]:F1} ms";
    }

    private static int At(List<(double Ms, int X)> path, double ms)
    {
        var i = path.BinarySearch((ms, int.MinValue));
        return path[Math.Clamp(i < 0 ? ~i : i, 0, path.Count - 1)].X;
    }

    private static IntPtr RootAt(PixelPoint at) => GetAncestor(WindowFromPoint(new Point32(at.X, at.Y)), 2);

    /// <summary>Names a window of this test, and of any other program only the program.</summary>
    private static string Describe(Session app, IntPtr hwnd)
    {
        if (app.Host.Windows.FirstOrDefault(w => w.Handle == hwnd) is { } own)
            return $"'{own.Title}'";
        GetWindowThreadProcessId(hwnd, out var id);
        return id == Environment.ProcessId ? "another window of this test" : Process.GetProcessById(id).ProcessName;
    }

    private readonly record struct Point32(int X, int Y);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point32 point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}
