namespace FolderWorkspace.Core;

public sealed record StartupCommand(bool StartInTray, string? TargetDirectory);

public static class StartupArgs
{
    public static StartupCommand Parse(IReadOnlyList<string> args)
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

            if (trimmed.StartsWith('-') || trimmed.StartsWith('/'))
                continue;

            targetDir ??= trimmed;
        }

        return new StartupCommand(startInTray, targetDir);
    }
}
