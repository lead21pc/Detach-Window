using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using FoldCall.Core;
using FoldCall.UI;
using static FoldCall.DesktopTests.Session;

namespace FoldCall.DesktopTests;

/// <summary>
/// Plays the scenes shown in the README with the real app and mouse, and films them. Linux only, needs ffmpeg.
/// Run it through docs/make-demo.sh, which also prepares the folders and the desktop.
/// </summary>
internal sealed class Demo(Session app, string folder)
{
    private const int ScreenWidth = 1280, ScreenHeight = 800;
    private PixelPoint _mouse = new(640, 770);

    public async Task RunAsync()
    {
        app.Host.SetTheme("Light");
        app.Host.SetGlass(GlassKind.Clear, 0.72);
        await StoryAsync();
        await app.ResetAsync();
        await BindAsync();
        await app.ResetAsync();
        await ButtonAsync();
    }

    private string Project(string name) => Path.Combine(folder, "Road trip", name);

    private FolderWindow WindowOf(string name) => app.Folders.Single(f => DirectoryOf(f.Pane) == Project(name));

    /// <summary>The whole idea in one film: a key calls the folders, pointing adds one, the same key sends all home.</summary>
    private async Task StoryAsync()
    {
        const KeyModifiers keys = KeyModifiers.Control | KeyModifiers.Alt;
        var road = await app.OpenAsync(Path.Combine(folder, "Road trip"), 40, 400, 470, 220);
        var export = await app.OpenAsync(Project("Export"), 790, 390, 450, 230);
        var preset = app.Host.Workspace.SavePreset("Cut the film",
            [new PresetItem { Directories = [Project("Footage"), Project("Music")], Shape = PaneLayout.Columns(2), Bounds = new WindowBounds(40, 30, 900, 340) }]);
        var (verdict, reason) = app.Host.SetKey(preset, new Shortcut(3, 0x46), insist: true); // Ctrl+Alt+F
        if (preset.Key is null)
            throw new InvalidOperationException($"No key for the demo: {verdict} {reason}");
        app.Host.ShowTool("RecordButton", false);

        // Once off camera, so that the film shows no first-time delays.
        await Input.PressAsync(Key.F, keys);
        await WaitAsync(() => app.Group is { IsActive: true }, "the folders to come");
        await ClickAsync(app.Group!, "ViewToggleButton");
        await SettleAsync();
        await Input.PressAsync(Key.F, keys);
        await WaitAsync(() => app.Group is null && app.Folders.Count() == 2, "the folders to leave");
        export = WindowOf("Export");
        road.Activate();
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

            film.Say("Need one more? Point at the window", 4200);
            await PressAsync(export, "BindButton");
            await Task.Delay(400);
            await GlideAsync(app.Group!.PointToScreen(new Point(app.Group!.ClientSize.Width - 160, 180)));
            await Task.Delay(600);
            await Input.ClickAsync(_mouse);
            await WaitAsync(() => app.Folders.Count() == 1, "the export to join");
            await Input.PressAsync(Key.Escape);
            await Task.Delay(1600);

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
        var export = await app.OpenAsync(Project("Export"), 690, 510, 470, 220);
        var script = await app.OpenAsync(Project("Script"), 760, 50, 470, 230);
        var music = await app.OpenAsync(Project("Music"), 650, 290, 500, 240);
        var footage = await app.OpenAsync(Project("Footage"), 60, 110, 540, 420);
        app.Host.ShowTool("RecordButton", false);
        await ClickAsync(footage.Pane, "ViewToggleButton");

        // Once off camera: .NET compiles this code when it first runs.
        app.Host.ToggleBind(footage.Id);
        app.Host.Pick(music);
        app.Host.CancelBind();
        await SettleAsync();
        app.Host.DetachGroup(app.Group!.Id);
        await SettleAsync();
        (export, script, music, footage) = (WindowOf("Export"), WindowOf("Script"), WindowOf("Music"), WindowOf("Footage"));
        await PlaceMouseAsync(new PixelPoint(420, 690));

        using (Film("bind"))
        {
            await Task.Delay(700);
            await PressAsync(footage, "BindButton");
            await Task.Delay(500);
            // Left of the music, above the script, left of the export.
            foreach (var (other, side, left) in new[] { (music, new Point(100, 135), 2), (script, new Point(235, 75), 1), (export, new Point(95, 125), 0) })
            {
                await GlideAsync(other.PointToScreen(side));
                await Task.Delay(450);
                await Input.ClickAsync(_mouse);
                await WaitAsync(() => app.Group is not null && app.Folders.Count() == left, "the folder to join");
                await Task.Delay(500);
            }

            await Input.PressAsync(Key.Escape);
            await Task.Delay(1200);
            await PressAsync(app.Group!, "DetachAllButton");
            await WaitAsync(() => app.Folders.Count() == 4, "all folders to go back");
            await Task.Delay(400);
            await GlideAsync(new PixelPoint(420, 690));
            await Task.Delay(1200);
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

    private Recording Film(string name) => new(Path.Combine(folder, name + ".mkv"));

    /// <summary>Films the screen. Captions said during the film go to a file beside it, for make-demo.sh to draw.</summary>
    private sealed class Recording : IDisposable
    {
        private readonly Process _ffmpeg;
        private readonly string _file;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<string> _captions = [];

        /// <summary>Shows a line from now on, for a while. A key is drawn as a key cap above the line.</summary>
        public void Say(string text, int milliseconds, bool key = false) =>
            _captions.Add(FormattableString.Invariant($"{_clock.Elapsed.TotalSeconds:0.00} {_clock.Elapsed.TotalSeconds + milliseconds / 1000.0:0.00} {(key ? "key" : "line")} {text}"));

        public Recording(string file) => (_file, _ffmpeg) = (file, Process.Start(new ProcessStartInfo(
            "ffmpeg", ["-y", "-loglevel", "error", "-f", "x11grab", "-framerate", "30", "-video_size", $"{ScreenWidth}x{ScreenHeight}",
                "-i", Environment.GetEnvironmentVariable("DISPLAY")!, "-c:v", "libx264", "-qp", "0", "-preset", "ultrafast", file]) { RedirectStandardInput = true })!);

        public void Dispose()
        {
            _ffmpeg.StandardInput.Write('q');
            _ffmpeg.StandardInput.Close();
            _ffmpeg.WaitForExit();
            if (_captions.Count > 0)
                File.WriteAllLines(Path.ChangeExtension(_file, ".captions"), _captions);
        }
    }
}
