using System.Security;
using FolderWorkspace.Core;
using FolderWorkspace.Interop;

namespace FolderWorkspace.Platform;

/// <summary>Starts the app in the tray when the user signs in: a shortcut, a .desktop file or a launch agent.</summary>
public static class StartupLauncher
{
    private const string AgentName = "io.github.lead21pc.folderworkspace";

    public static bool IsEnabled() =>
        OperatingSystem.IsWindows() ? StartupShortcutService.IsEnabled() : File.Exists(EntryPath);

    public static bool TrySetEnabled(bool enabled, out string? error)
    {
        if (OperatingSystem.IsWindows())
            return StartupShortcutService.TrySetEnabled(enabled, out error);

        error = null;
        try
        {
            if (!enabled)
            {
                File.Delete(EntryPath);
                return true;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
            File.WriteAllText(EntryPath, OperatingSystem.IsMacOS() ? LaunchAgent(ExecutablePath) : DesktopEntry(ExecutablePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    // An AppImage runs from a temporary mount, so its own path is the one to remember.
    private static string ExecutablePath => Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath!;

    private static string EntryPath
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
                return Path.Combine(home, "Library", "LaunchAgents", AgentName + ".plist");

            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } dir ? dir : Path.Combine(home, ".config");
            return Path.Combine(config, "autostart", "folderworkspace.desktop");
        }
    }

    internal static string DesktopEntry(string executable)
    {
        // Inside quotes the specification reserves these four characters; % starts a field code.
        var escaped = executable.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%");
        return $"[Desktop Entry]\nType=Application\nName=FolderWorkspace\nExec=\"{escaped.Replace("\\", "\\\\")}\" --tray\nTerminal=false\n";
    }

    private static string LaunchAgent(string executable) =>
        $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key><string>{AgentName}</string>
          <key>ProgramArguments</key>
          <array><string>{SecurityElement.Escape(executable)}</string><string>--tray</string></array>
          <key>RunAtLoad</key><true/>
        </dict>
        </plist>
        """;
}
