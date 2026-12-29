using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// What the panel for going to another folder lists: the folders a pane went through, and the subfolders of a folder,
/// read only when the user opens a branch. Nothing here is kept after the panel closes.
/// </summary>
public static class FolderTree
{
    /// <summary>How many visited folders the panel lists.</summary>
    public const int VisitedShown = 15;

    /// <summary>
    /// The folders of a pane's history, the nearest behind first and then those ahead, each once, without the folder it
    /// is in now.
    /// </summary>
    public static IReadOnlyList<string> Visited(IEnumerable<string> behind, IEnumerable<string> ahead, string current) =>
        behind.Concat(ahead)
            .Where(f => !WorkspaceCoordinator.PathsEqual(f, current))
            .DistinctBy(f => WorkspaceCoordinator.NormalizeDirectory(f), PathResolver.Comparer)
            .Take(VisitedShown)
            .ToList();

    /// <summary>Where the tree starts: the folder above the current one, so the folders beside it show at once.</summary>
    public static string RootFor(string current) => PathResolver.ParentOf(current) ?? current;

    /// <summary>
    /// The folders right inside <paramref name="folder"/>, in the order of names; for This PC its drives. Hidden ones only
    /// when they are shown. Reads the disk: call it off the UI thread. A folder that cannot be read gives the reason.
    /// </summary>
    public static (IReadOnlyList<string> Folders, string? Error) Subfolders(string folder, bool showHidden)
    {
        if (PathResolver.IsThisPc(folder))
            return (FileOperationService.Drives().Select(d => d.FullPath).ToList(), null);
        try
        {
            var folders = new DirectoryInfo(folder).EnumerateDirectories()
                .Where(d => showHidden || !FileOperationService.IsHidden(d))
                .Select(d => d.FullName)
                .Order(Comparer<string>.Create((a, b) => NameOrder.Instance.Compare(PathResolver.NameOf(a), PathResolver.NameOf(b))))
                .ToList();
            return (folders, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return ([], ex is UnauthorizedAccessException ? Tr("This folder cannot be read.") : ex.Message);
        }
    }
}
