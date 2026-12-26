namespace FolderWorkspace.Core;

public sealed record StartupCommand(bool StartInTray, string? TargetDirectory);

public static class StartupArgs
{
    public static StartupCommand Parse(IReadOnlyList<string> args, string? currentDirectory = null)
    {
        var startInTray = false;
        string? targetDir = null;

        foreach (var raw in args)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var trimmed = raw.Trim().Trim('"');
            if (string.Equals(trimmed, "--tray", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "-tray", StringComparison.OrdinalIgnoreCase))
            {
                startInTray = true;
                continue;
            }

            if (trimmed.StartsWith('-') || (OperatingSystem.IsWindows() && trimmed.StartsWith('/')))
                continue;

            // Resolved here because a second instance forwards it to the primary, which has another current directory.
            targetDir ??= PathResolver.ToAbsolute(trimmed, currentDirectory ?? Environment.CurrentDirectory);
        }

        return new StartupCommand(startInTray, targetDir);
    }
}
