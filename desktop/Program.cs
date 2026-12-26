using Avalonia;

namespace FolderWorkspace;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);

    public static AppBuilder BuildAvaloniaApp()
    {
        Platform.HotkeyHosts.DetectSession();
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Off by default: without it X11 keeps the window manager's own title bar above ours.
            .With(new X11PlatformOptions { EnableDrawnDecorations = true });
    }
}
