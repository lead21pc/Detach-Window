using System.Security;
using FoldCall.Core;
using FoldCall.Interop;

namespace FoldCall.Platform;

/// <summary>Starts the app in the tray when the user signs in: a shortcut, a .desktop file or a launch agent.</summary>
public static class StartupLauncher
{
    private const string AppName = "foldcall";
    private const string OldAppName = "folderworkspace";
    private const string AgentPrefix = "io.github.lead21pc.";

    public static bool IsEnabled() =>
        OperatingSystem.IsWindows() ? StartupShortcutService.IsEnabled() : File.Exists(EntryPath);

    /// <summary>Starting at sign-in stays switched on for those who had it before the app was called FoldCall.</summary>
    public static void TakeOverOldEntry()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                StartupShortcutService.TakeOverOldShortcut();
            else if (File.Exists(EntryPathOf(OldAppName)) && TrySetEnabled(true, out _))
                File.Delete(EntryPathOf(OldAppName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Both versions start at sign-in then, which the user can see and change.
        }
    }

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

    private static string EntryPath => EntryPathOf(AppName);

    private static string EntryPathOf(string app)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
            return Path.Combine(home, "Library", "LaunchAgents", $"{AgentPrefix}{app}.plist");

        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } dir ? dir : Path.Combine(home, ".config");
        return Path.Combine(config, "autostart", $"{app}.desktop");
    }

    internal static string DesktopEntry(string executable)
    {
        // Inside quotes the specification reserves these four characters; % starts a field code.
        var escaped = executable.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%");
        return $"[Desktop Entry]\nType=Application\nName=FoldCall\nExec=\"{escaped.Replace("\\", "\\\\")}\" --tray\nTerminal=false\n";
    }

    private static string LaunchAgent(string executable) =>
        $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key><string>{AgentPrefix}{AppName}</string>
          <key>ProgramArguments</key>
          <array><string>{SecurityElement.Escape(executable)}</string><string>--tray</string></array>
          <key>RunAtLoad</key><true/>
        </dict>
        </plist>
        """;
}
