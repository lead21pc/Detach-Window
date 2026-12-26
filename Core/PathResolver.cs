namespace FolderWorkspace.Core;

public static class PathResolver
{
    /// <summary>
    /// Turns a path typed by the user or passed on the command line into an absolute one. Handles surrounding quotes
    /// and a bare drive such as "C:", which Windows would otherwise read as "the current folder on drive C".
    /// </summary>
    public static string ToAbsolute(string input, string baseDirectory)
    {
        var path = CompleteBareDrive(input.Trim().Trim('"').Trim());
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
        path.Length == 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' ? path + '\\' : path;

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
