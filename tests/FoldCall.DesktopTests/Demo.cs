using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using FoldCall.Core;
using FoldCall.UI;
using static FoldCall.DesktopTests.Session;

namespace FoldCall.DesktopTests;

/// <summary>
/// Plays the scenes shown in the README with the real app and mouse, and films them. Windows only, needs ffmpeg.
/// Run it through docs/make-demo.ps1. It makes the folders of the films in <c>folder</c> and draws a wallpaper of its
/// own over the top left of the screen, so that the films show nothing of the computer they are made on.
/// </summary>
internal sealed class Demo(Session app, string folder, string films)
{
    private const int ScreenWidth = 1280, ScreenHeight = 800;
    private PixelPoint _mouse = new(640, 770);
    private IntPtr _backdrop;

    public async Task RunAsync()
    {
        app.Host.SetTheme("Light");
        app.Host.SetGlass(GlassKind.Clear, 0.72);
        var backdrop = ShowBackdrop(Prepare());
        _backdrop = backdrop.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        try
        {
            await SettleAsync();
            await StoryAsync();
            await app.ResetAsync();
            await RaiseAsync(backdrop);
            await BindAsync();
            await app.ResetAsync();
            await RaiseAsync(backdrop);
            await ButtonAsync();
        }
        finally
        {
            backdrop.Close();
        }
    }

    /// <summary>The folders of a road trip: six landscapes, four songs, a script and two exports. Returns the wallpaper.</summary>
    private RenderTargetBitmap Prepare()
    {
        var trip = Path.Combine(folder, "Road trip");
        foreach (var name in new[] { "Footage", "Music", "Script", "Export" })
            Directory.CreateDirectory(Path.Combine(trip, name));

        string[] looks =
        [
            "Sunrise #ffd9a0 #ff9a76 #fff3d6 #b5651d #7a3e1d", "Coast #bfe9ff #6fc3e8 #ffffff #2f8f83 #1c5d63",
            "Mountains #dfe9f5 #8fb0d8 #ffffff #6b7f9e #3b4d6b", "Forest #e6f5c9 #9fd08a #fffbe0 #3f7d4a #22502f",
            "Desert #ffe7b8 #f7b267 #ffffff #d9793d #8f4a26", "Night #1d2a55 #4b3f8f #f5f3ff #1b1f3d #0d1024",
        ];
        for (var i = 1; i <= looks.Length; i++)
        {
            var (look, n) = (looks[i - 1].Split(' '), i);
            Draw(480, 320, context =>
            {
                context.DrawRectangle(Downwards(look[1], look[2]), null, new Rect(0, 0, 480, 320));
                context.DrawEllipse(Paint(look[3]), null, new Point(90 + n * 50, 130 - n * 12), 30, 30);
                context.DrawGeometry(Paint(look[4]), null, Shape($"M 0,230 L {60 + n * 20},{120 + n * 8} 240,240 {300 + n * 15},150 480,250 480,320 0,320 Z"));
                context.DrawGeometry(Paint(look[5]), null, Shape($"M 0,290 L {140 + n * 25},215 480,300 480,320 0,320 Z"));
            }).Save(Path.Combine(trip, "Footage", $"{i} {look[0]}.jpg"), new JpegBitmapEncoderOptions { Quality = 90 });
        }

        var sizes = new Dictionary<string, long>
        {
            ["Music/01 Leaving town.mp3"] = 3_250_000, ["Music/02 Open road.mp3"] = 4_090_000,
            ["Music/03 By the sea.mp3"] = 4_930_000, ["Music/04 Night drive.mp3"] = 3_660_000,
            ["Export/Road trip, first cut.mp4"] = 48_000_000, ["Export/Teaser.mp4"] = 9_000_000,
        };
        foreach (var (name, size) in sizes)
        {
            using var file = File.Create(Path.Combine(trip, name));
            file.SetLength(size);
        }

        File.WriteAllText(Path.Combine(trip, "Script", "Voice-over.md"), "Day one\n");
        File.WriteAllText(Path.Combine(trip, "Script", "Shot list.csv"), "Shot,Place\n");
        File.WriteAllText(Path.Combine(trip, "Script", "Credits.txt"), "Sam, Kim\n");

        // A calm wallpaper.
        return Draw(ScreenWidth, ScreenHeight, context =>
        {
            context.DrawRectangle(Downwards("#5b7db1", "#e9b9a0"), null, new Rect(0, 0, ScreenWidth, ScreenHeight));
            context.DrawEllipse(Paint("#2effffff"), null, new Point(1040, 170), 160, 160);
            context.DrawGeometry(Paint("#553f5f8a"), null, Shape("M 0,560 C 300,430 520,650 800,540 S 1180,470 1280,540 L 1280,800 L 0,800 Z"));
            context.DrawGeometry(Paint("#552c4266"), null, Shape("M 0,680 C 260,600 560,760 860,660 S 1200,640 1280,670 L 1280,800 L 0,800 Z"));
        });
    }

    private static RenderTargetBitmap Draw(int width, int height, Action<DrawingContext> draw)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
            draw(context);
        return bitmap;
    }

    private static SolidColorBrush Paint(string color) => new(Color.Parse(color));

    private static LinearGradientBrush Downwards(string top, string bottom) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(top), 0), new GradientStop(Color.Parse(bottom), 1) },
    };

    private static Geometry Shape(FormattableString path) => Geometry.Parse(path.ToString(CultureInfo.InvariantCulture));

    private static Geometry Shape(string path) => Geometry.Parse(path);

    /// <summary>
    /// The wallpaper over the part of the screen that is filmed, under the windows of the films, which open after it.
    /// It may take the focus: when the windows of a scene close, Windows gives the focus to the next window, and that
    /// must be this one, not a window of another program, which would come in front of it.
    /// </summary>
    private static Window ShowBackdrop(IImageBrushSource wallpaper)
    {
        var backdrop = new Window
        {
            Title = "FoldCall demo backdrop",
            WindowDecorations = WindowDecorations.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(0, 0),
            Width = ScreenWidth,
            Height = ScreenHeight,
            CanResize = false,
            ShowInTaskbar = false,
            ShowActivated = false,
            Background = new ImageBrush(wallpaper) { Stretch = Stretch.Fill },
        };
        backdrop.Show();
        (backdrop.Width, backdrop.Height) = (ScreenWidth / backdrop.DesktopScaling, ScreenHeight / backdrop.DesktopScaling);
        if (backdrop.TryGetPlatformHandle()?.Handle is { } handle && handle != IntPtr.Zero)
            SetWindowLongPtrW(handle, GWL_EXSTYLE, GetWindowLongPtrW(handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
        return backdrop;
    }

    private static async Task RaiseAsync(Window backdrop)
    {
        backdrop.Activate();
        await SettleAsync();
    }

    /// <summary>
    /// A visible window of another program that lies over the filmed part of the screen above the wallpaper, if any.
    /// Windows lists the windows from the front: whatever comes after the wallpaper is hidden by it.
    /// </summary>
    private static string? Intruder(IntPtr backdrop)
    {
        string? found = null;
        var me = (uint)Environment.ProcessId;
        EnumWindows((window, _) =>
        {
            if (window == backdrop)
                return false;
            if (!IsWindowVisible(window) || DwmGetWindowAttribute(window, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;
            if (GetWindowThreadProcessId(window, out var process) == 0 || process == me)
                return true;
            if (!GetWindowRect(window, out var r) || r.Right <= r.Left || r.Bottom <= r.Top
                || r.Right <= 0 || r.Bottom <= 0 || r.Left >= ScreenWidth || r.Top >= ScreenHeight)
                return true;
            var name = new StringBuilder(256);
            GetClassNameW(window, name, name.Capacity);
            found = $"a window of class {name} of process {process}, at {r.Left},{r.Top} to {r.Right},{r.Bottom}";
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const int DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int capacity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    [DllImport("user32.dll")]
    private static extern long GetWindowLongPtrW(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern long SetWindowLongPtrW(IntPtr window, int index, long value);

    private string Project(string name) => Path.Combine(folder, "Road trip", name);

    private FolderWindow WindowOf(string name) => app.Folders.Single(f => DirectoryOf(f.Pane) == Project(name));

    /// <summary>
    /// The whole idea in one film: a key calls the folders, you work in them, the same key sends them home and the
    /// other windows stay as they were. Binding is filmed apart: a folder bound by hand is no longer the preset's.
    /// </summary>
    private async Task StoryAsync()
    {
        const KeyModifiers keys = KeyModifiers.Control | KeyModifiers.Alt;
        var road = await app.OpenAsync(Path.Combine(folder, "Road trip"), 40, 400, 470, 220);
        await app.OpenAsync(Project("Export"), 790, 390, 450, 230);
        var preset = app.Host.Workspace.SavePreset("Cut the film",
            [new PresetItem { Directories = [Project("Footage"), Project("Music")], Shape = PaneLayout.Columns(2), Bounds = new WindowBounds(40, 30, 900, 340) }]);
        var (verdict, reason) = app.Host.SetKey(preset, new Shortcut(3, 0x46), insist: true); // Ctrl+Alt+F
        if (preset.Key is null)
            throw new InvalidOperationException($"No key for the demo: {verdict} {reason}");
        app.Host.ShowTool("RecordButton", false);
        await SettleAsync();

        // Once off camera, so that the film shows no first-time delays. A click first, since Windows lets only the
        // program the user works in bring its windows forward.
        await Input.ClickAsync(road.PointToScreen(new Point(road.ClientSize.Width / 2, road.ClientSize.Height - 8)));
        await SettleAsync();
        await Input.PressAsync(Key.F, keys);
        await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come");
        await ClickAsync(app.Group!, "ViewToggleButton");
        await SettleAsync();
        await Input.PressAsync(Key.F, keys);
        await WaitAsync(() => app.Group is null && app.Folders.Count() == 2, "the folders to leave");
        road = app.Folders.Single(f => DirectoryOf(f.Pane) == Path.Combine(folder, "Road trip"));
        await Input.ClickAsync(road.PointToScreen(new Point(road.ClientSize.Width / 2, road.ClientSize.Height - 8)));
        await PlaceMouseAsync(new PixelPoint(640, 330));

        using (var film = Film("story"))
        {
            await Task.Delay(600);
            film.Say("Ctrl + Alt + F", 2600, key: true);
            film.Say("One key calls the folders of a job", 2600);
            await Task.Delay(500);
            await Input.PressAsync(Key.F, keys);
            await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come");
            await Task.Delay(1700);

            film.Say("Work in them as long as you need", 3000);
            await GlideAsync(app.Group!.PointToScreen(new Point(190, 150)));
            await Task.Delay(400);
            await Input.ClickAsync(_mouse);
            await Task.Delay(400);
            await GlideAsync(app.Group!.PointToScreen(new Point(560, 210)));
            await Task.Delay(1400);

            film.Say("Ctrl + Alt + F", 3400, key: true);
            film.Say("Press it again: everything goes home", 3400);
            await Task.Delay(500);
            await Input.PressAsync(Key.F, keys);
            await WaitAsync(() => app.Group is null && app.Folders.Count() == 2, "everything to go home");
            await GlideAsync(new PixelPoint(640, 330));
            await Task.Delay(2200);
        }

        app.Host.ShowTool("RecordButton", true);
    }

    private async Task BindAsync()
    {
        var music = await app.OpenAsync(Project("Music"), 650, 160, 550, 400);
        var footage = await app.OpenAsync(Project("Footage"), 60, 120, 540, 420);
        app.Host.ShowTool("RecordButton", false);
        await ClickAsync(footage.Pane, "ViewToggleButton");

        // Warm up off camera, then restore the exact independent window positions.
        app.Host.ToggleBind(footage.Id);
        app.Host.Pick(music);
        app.Host.CancelBind();
        await SettleAsync();
        app.Host.DetachGroup(app.Group!.Id);
        await SettleAsync();
        (music, footage) = (WindowOf("Music"), WindowOf("Footage"));
        var homes = new[] { footage.ReadBounds(), music.ReadBounds() };
        await PlaceMouseAsync(new PixelPoint(620, 680));

        using (var film = Film("bind"))
        {
            film.Say("Two folders, each in its own window", 2200);
            await Task.Delay(2200);
            film.Say("Click Bind, then choose a side", 3600);
            await PressAsync(footage, "BindButton");
            await GlideAsync(music.PointToScreen(new Point(90, 180)));
            await Task.Delay(1200);
            await Input.ClickAsync(_mouse);
            await WaitAsync(() => app.Group is not null && !app.Folders.Any(), "both folders in one window");
            await Input.PressAsync(Key.Escape);
            await GlideAsync(new PixelPoint(620, 740));
            film.Say("One window. The folders stay together.", 3000);
            await Task.Delay(3000);
            film.Say("Detach: both return to their original places", 4000);
            await PressAsync(app.Group!, "DetachAllButton");
            await WaitAsync(() => app.Folders.Count() == 2, "both folders to go back");
            if (WindowOf("Footage").ReadBounds() != homes[0] || WindowOf("Music").ReadBounds() != homes[1])
                throw new InvalidOperationException("The binding demo did not restore the independent window bounds.");
            await GlideAsync(new PixelPoint(620, 680));
            await Task.Delay(3000);
        }

        app.Host.ShowTool("RecordButton", true);
    }

    private async Task ButtonAsync()
    {
        var home = await app.OpenAsync(Path.Combine(folder, "Road trip"), 50, 500, 500, 250);
        app.Host.ToggleRecording(home);
        var footage = await app.OpenAsync(Project("Footage"), 60, 60, 560, 420);
        await ClickAsync(footage.Pane, "ViewToggleButton");
        var music = await app.OpenAsync(Project("Music"), 660, 60, 520, 420);
        app.Host.ToggleBind(footage.Id);
        app.Host.Pick(music);
        app.Host.CancelBind();
        await SettleAsync();
        app.Group!.ShowAt(new WindowBounds(50, 50, 1180, 420));
        await app.OpenAsync(Project("Script"), 580, 500, 650, 250);
        app.Host.ToggleRecording(home);
        app.Host.RenamePreset(app.Host.Presets.Single().Id, "Cut the film");
        app.Host.DetachGroup(app.Group!.Id);
        await SettleAsync();
        foreach (var other in app.Folders.Where(f => f.Id != home.Id).ToList())
            other.Close();
        await Input.ClickAsync(home.PointToScreen(new Point(200, 170)));
        await Input.PressAsync(Key.F5); // Clears the message about the new button
        await PlaceMouseAsync(new PixelPoint(760, 380));

        using (Film("button"))
        {
            await Task.Delay(900);
            await PressAsync(home, "PresetButton");
            await WaitAsync(() => app.Group is not null && app.Folders.Count() == 2, "the folders of the button");
            await GlideAsync(new PixelPoint(565, 480));
            await Task.Delay(1500);
            await PressAsync(app.Group!, "PresetButton");
            await WaitAsync(() => app.Folders.Count() == 1, "the folders to leave");
            await Task.Delay(300);
            await GlideAsync(new PixelPoint(760, 380));
            await Task.Delay(1300);
        }
    }

    private async Task PressAsync(Visual where, string button)
    {
        await GlideAsync(CenterOf(Find<Button>(where, button)));
        await Task.Delay(250);
        await Input.ClickAsync(_mouse);
    }

    private async Task PlaceMouseAsync(PixelPoint at)
    {
        await SettleAsync();
        Input.MoveTo(_mouse = at);
        await Task.Delay(1500); // Until tooltips and highlights are gone
    }

    /// <summary>Moves the mouse like a hand does: slow at both ends.</summary>
    private Task GlideAsync(PixelPoint to) => Task.Run(() =>
    {
        var from = _mouse;
        var distance = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
        var duration = 350 + distance * 0.8;
        for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < duration; Thread.Sleep(8))
        {
            var t = watch.ElapsedMilliseconds / duration;
            t = t * t * (3 - 2 * t);
            Input.MoveTo(new PixelPoint((int)(from.X + (to.X - from.X) * t), (int)(from.Y + (to.Y - from.Y) * t)));
        }

        Input.MoveTo(to);
        _mouse = to;
    });

    private Recording Film(string name)
    {
        if (Intruder(_backdrop) is { } intruder)
            throw new InvalidOperationException($"Not filming {name}: {intruder} covers the part of the screen that is filmed.");
        return new Recording(Path.Combine(films, name + ".mkv"), _backdrop);
    }

    /// <summary>
    /// Films the top left of the screen. Captions said during the film go to a file beside it, for make-demo.ps1 to draw.
    /// It looks four times a second whether a window of another program came in front: then the film is deleted.
    /// </summary>
    private sealed class Recording : IDisposable
    {
        private readonly Process _ffmpeg;
        private readonly string _file;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<string> _captions = [];
        private readonly CancellationTokenSource _stop = new();
        private readonly Task<string?> _watch;

        /// <summary>Shows a line from now on, for a while. A key is drawn as a key cap above the line.</summary>
        public void Say(string text, int milliseconds, bool key = false) =>
            _captions.Add(FormattableString.Invariant($"{_clock.Elapsed.TotalSeconds:0.00} {_clock.Elapsed.TotalSeconds + milliseconds / 1000.0:0.00} {(key ? "key" : "line")} {text}"));

        public Recording(string file, IntPtr backdrop)
        {
            _file = file;
            _ffmpeg = Process.Start(new ProcessStartInfo(
                "ffmpeg", ["-y", "-loglevel", "error", "-f", "gdigrab", "-framerate", "30", "-offset_x", "0", "-offset_y", "0",
                    "-video_size", $"{ScreenWidth}x{ScreenHeight}", "-i", "desktop", "-c:v", "libx264", "-qp", "0", "-preset", "ultrafast", file])
                { RedirectStandardInput = true })!;
            _watch = Task.Run(async () =>
            {
                for (; !_stop.IsCancellationRequested; await Task.Delay(250))
                    if (Intruder(backdrop) is { } intruder)
                        return intruder;
                return null;
            });
        }

        public void Dispose()
        {
            _ffmpeg.StandardInput.Write('q');
            _ffmpeg.StandardInput.Close();
            _ffmpeg.WaitForExit();
            _stop.Cancel();
            if (_watch.GetAwaiter().GetResult() is { } intruder)
            {
                File.Delete(_file);
                throw new InvalidOperationException($"The film {Path.GetFileName(_file)} was deleted: {intruder} came over the part of the screen that is filmed.");
            }

            if (_captions.Count > 0)
                File.WriteAllLines(Path.ChangeExtension(_file, ".captions"), _captions);
        }
    }
}
