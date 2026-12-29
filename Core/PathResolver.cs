namespace FoldCall.Core;

public static class PathResolver
{
    /// <summary>Linux tells "Photos" and "photos" apart; Windows and macOS do not.</summary>
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static StringComparer Comparer { get; } = StringComparer.FromComparison(Comparison);

    /// <summary>The place that lists the drives, written as Windows names it, so Windows' own menus understand it too.</summary>
    public const string ThisPc = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

    public const string ThisPcName = "This PC";

    public static bool IsThisPc(string? path) =>
        path?.Trim() is { } p && (string.Equals(p, ThisPc, StringComparison.OrdinalIgnoreCase) || string.Equals(p, ThisPcName, StringComparison.OrdinalIgnoreCase));

    /// <summary>One level up. From the root of a drive that is This PC on Windows, and from This PC nowhere.</summary>
    public static string? ParentOf(string directory)
    {
        if (IsThisPc(directory))
            return null;
        if (Directory.GetParent(directory) is { } parent)
            return parent.FullName;
        return OperatingSystem.IsWindows() && Path.IsPathFullyQualified(directory) && !directory.StartsWith(@"\\", StringComparison.Ordinal) ? ThisPc : null;
    }

    /// <summary>
    /// The way from <paramref name="root"/> down to <paramref name="path"/>: empty for the root itself, null when the path
    /// is not inside it. "Reports2" is not inside "Reports".
    /// </summary>
    public static string? RelativeWithin(string root, string path)
    {
        if (IsThisPc(root) || IsThisPc(path))
            return null;
        root = Path.TrimEndingDirectorySeparator(root);
        path = Path.TrimEndingDirectorySeparator(path);
        if (string.Equals(root, path, Comparison))
            return string.Empty;
        var start = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(start, Comparison) ? path[start.Length..] : null;
    }

    /// <summary>Whether the path is the root of a drive, such as "D:\" or "/", and not a folder on it.</summary>
    public static bool IsDriveRoot(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !IsThisPc(path) && Path.IsPathFullyQualified(path) &&
        Path.GetPathRoot(path) is { Length: > 0 } root &&
        string.Equals(Path.TrimEndingDirectorySeparator(root), Path.TrimEndingDirectorySeparator(path), Comparison);

    /// <summary>The last part of the path, or the whole path for a root such as "C:\" or "/".</summary>
    public static string NameOf(string path) =>
        IsThisPc(path) ? ThisPcName : Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    /// <summary>
    /// The steps from the top to a folder, each with its path and its name, as the address bar shows them.
    /// On Windows a drive starts with This PC.
    /// </summary>
    public static List<(string Path, string Name)> StepsTo(string directory)
    {
        var steps = new List<(string, string)>();
        for (var current = directory; current is not null; current = ParentOf(current))
        {
            var name = IsThisPc(current) ? ThisPcName
                : Path.GetFileName(Path.TrimEndingDirectorySeparator(current)) is { Length: > 0 } n ? n
                // A root: "C:" as Explorer writes it, but "/" stays.
                : current.Length > 1 ? current.TrimEnd('\\', '/') : current;
            steps.Insert(0, (current, name));
        }

        return steps;
    }

    /// <summary>The drive or, where there are no drive letters, the mount point that holds the path.</summary>
    public static string? VolumeOf(string path) => VolumesOf([path])[0];

    public static IReadOnlyList<string?> VolumesOf(IEnumerable<string> paths)
    {
        if (OperatingSystem.IsWindows())
            return paths.Select(Path.GetPathRoot).ToList();

        var mounts = DriveInfo.GetDrives().Select(d => d.Name).OrderByDescending(name => name.Length).ToList();
        return paths.Select(p => mounts.Find(mount => FileOperationService.IsSameOrDescendantDirectory(mount, p))).ToList();
    }

    /// <summary>
    /// Turns a path typed by the user or passed on the command line into an absolute one. Handles surrounding quotes
    /// and a bare drive such as "C:", which Windows would otherwise read as "the current folder on drive C".
    /// </summary>
    public static string ToAbsolute(string input, string baseDirectory)
    {
        var path = CompleteBareDrive(input.Trim().Trim('"').Trim());
        if (IsThisPc(path))
            return ThisPc;
        if (path.Length == 0 || Path.IsPathFullyQualified(path))
            return path;

        try
        {
            return Path.GetFullPath(path, baseDirectory);
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    public static string CompleteBareDrive(string path) =>
        OperatingSystem.IsWindows() && path.Length == 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' ? path + '\\' : path;

    /// <summary>
    /// Follows every symlink and junction along the path. Parts that do not exist or cannot be read are kept as they are.
    /// </summary>
    public static string ResolveLinks(string path)
    {
        var current = WorkspaceCoordinator.NormalizeDirectory(path);
        try
        {
            // Each pass replaces the first link found; the limit stops links that point at each other.
            for (var pass = 0; pass < 40; pass++)
            {
                if (!TryReplaceFirstLink(current, out var replaced))
                    return current;
                current = WorkspaceCoordinator.NormalizeDirectory(replaced);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        return current;
    }

    private static bool TryReplaceFirstLink(string path, out string replaced)
    {
        replaced = path;
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
            return false;

        var parts = path[root.Length..].Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        var prefix = root;
        for (var i = 0; i < parts.Length; i++)
        {
            prefix = Path.Combine(prefix, parts[i]);
            if (Directory.ResolveLinkTarget(prefix, returnFinalTarget: false) is not { } target)
                continue;

            replaced = Path.Combine(parts.Skip(i + 1).Prepend(target.FullName).ToArray());
            return true;
        }

        return false;
    }
}
