namespace FoldCall.Core;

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

    /// <summary>
    /// What a path given at the start opens: a folder (or This PC) as it is, a file as the folder it is in with the file
    /// to be chosen, so that a program such as Everything can show a file in FoldCall. Nothing for a path that is not there.
    /// </summary>
    public static (string? Directory, string? File) Place(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return (null, null);
        if (PathResolver.IsThisPc(path) || Directory.Exists(path))
            return (path, null);
        if (File.Exists(path) && Path.GetDirectoryName(path) is { Length: > 0 } folder)
            return (folder, path);
        return (null, null);
    }
}
