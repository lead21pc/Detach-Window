using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace FolderWorkspace.Spike;

internal static class Program
{
    /// <summary>
    /// FolderWorkspaceSpike [folder...]              opens the folders as separate windows
    /// FolderWorkspaceSpike --selftest &lt;output dir&gt;   runs the checks and writes report.txt
    /// Add --wayland to use the native Wayland backend instead of X11.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        var builder = AppBuilder.Configure<SpikeApp>().UsePlatformDetect().WithInterFont()
            // Off by default: without it X11 keeps the window manager's own title bar above ours.
            .With(new X11PlatformOptions { EnableDrawnDecorations = true });
        if (args.Contains("--wayland"))
            builder = builder.UseWayland();
        return builder.StartWithClassicDesktopLifetime(args, ShutdownMode.OnLastWindowClose);
    }
}

internal sealed class SpikeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            var test = Array.IndexOf(args, "--selftest");
            var workspace = new Workspace();
            if (test >= 0)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _ = SelfTest.RunAsync(desktop, workspace, args[test + 1]);
            }
            else
            {
                var folders = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
                if (folders.Count == 0)
                {
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    folders = Directory.GetDirectories(home).Where(d => !Path.GetFileName(d).StartsWith('.')).Take(3).Prepend(home).ToList();
                }

                for (var i = 0; i < folders.Count; i++)
                    workspace.Open(folders[i], new Core.WindowBounds(80 + i * 260, 80 + i * 90, 560, 420));
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
