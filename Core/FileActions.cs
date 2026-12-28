using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// What the system does for <see cref="FileActions"/>: Windows' own file operation and Recycle Bin there, plain .NET
/// elsewhere and in tests. <c>owner</c> is the window that Windows' progress and questions belong to.
/// </summary>
public interface IFileShell
{
    /// <summary>Copies or moves into a folder; tells each item that arrived and where, as the operation saw it.</summary>
    Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner);

    /// <summary>Moves each item from where it went back to where it came from. Returns what went wrong, or null.</summary>
    Task<string?> MoveBackAsync(IReadOnlyList<MovedItem> items, nint owner);

    /// <summary>Puts items in the Recycle Bin or the Trash. Returns what went wrong, or null.</summary>
    Task<string?> TrashAsync(IReadOnlyList<string> paths, nint owner);

    /// <summary>Whether deleting this one may delete it for good, such as on a network drive.</summary>
    bool MayDeleteForGood(string path);

    /// <summary>Whether items sent to the bin can be brought back from there.</summary>
    bool CanRestore { get; }

    /// <summary>Brings items back from the bin that went there at <paramref name="atUtc"/>; returns the problems.</summary>
    Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<string> paths, DateTime atUtc);

    /// <summary>The programs that hold the item, or for a folder anything inside it; none where this cannot be known.</summary>
    Task<IReadOnlyList<ItemUser>> WhoUsesAsync(string path) => Task.FromResult<IReadOnlyList<ItemUser>>([]);
}

/// <summary>A program that holds an item open, with what it holds: the item itself, or for a folder what is inside.</summary>
public sealed record ItemUser(int ProcessId, string Program, IReadOnlyList<string> Paths);

/// <summary>What a file action has to tell: a line for the status, the problems if any, and what to select after.</summary>
public sealed record FileReport(string Message, string? Error = null, string? Select = null)
{
    public static FileReport Failed(string error, string title = "") => new(title, error);
}

/// <summary>
/// The file work of the windows (copy, move, rename, new folder, delete) and Ctrl+Z, with one history for all windows,
/// as in Explorer. A window only asks and shows the report; everything that can be checked without one is here.
/// </summary>
public sealed class FileActions(UndoHistory history, IFileShell shell)
{
    public UndoHistory History { get; } = history;

    public async Task<FileReport> TransferAsync(IReadOnlyList<string> sources, string target, bool move, string where, nint owner)
    {
        if (PathResolver.IsThisPc(target))
            return FileReport.Failed(Tr("Open a drive first, then paste or drop there."));

        var errors = new List<string>();
        var wanted = new List<string>();
        foreach (var source in sources.Distinct(PathResolver.Comparer))
        {
            if (Directory.Exists(source) && FileOperationService.IsSameOrDescendantDirectory(source, target))
                errors.Add(Tr("{0}: a folder cannot go into itself.", PathResolver.NameOf(source)));
            else if (move && PathResolver.Comparer.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(source)), Path.TrimEndingDirectorySeparator(target)))
                continue; // Already there.
            else
                wanted.Add(source);
        }

        var done = 0;
        if (wanted.Count > 0)
        {
            var before = await Task.Run(() => UndoHistory.NamesIn(target));
            var (transferred, problems) = await shell.TransferAsync(wanted, target, move, owner);
            errors.AddRange(problems);
            History.Push(await Task.Run(() => UndoHistory.ForTransfer(before, transferred, move)));
            done = transferred.Count;
        }

        var summary = Tr(move ? "Moved {0} item(s){1}" : "Copied {0} item(s){1}", done, where);
        return errors.Count == 0
            ? new FileReport($"{summary}.")
            : FileReport.Failed(FileOperationService.SummarizeErrors(errors), Tr("{0}, with {1} problem(s)", summary, errors.Count));
    }

    public async Task<FileReport> RenameAsync(string path, string newName)
    {
        var (renamed, error, inUse) = await Task.Run(() =>
            (FileOperationService.RenameItem(path, newName, out var to, out var err, out var held) ? to : null, err, held));
        if (renamed is null)
            return FileReport.Failed(await WithUsersAsync(error ?? Tr("Rename failed."), path, inUse));

        var name = PathResolver.NameOf(path);
        History.Push(new RenamedStep(path, renamed, Tr("Rename of '{0}'", name)));
        return new FileReport(Tr("Renamed '{0}' to '{1}'.", name, PathResolver.NameOf(renamed)), Select: renamed);
    }

    public async Task<FileReport?> CreateFolderAsync(string parent)
    {
        if (PathResolver.IsThisPc(parent))
            return null;
        var (created, error) = await Task.Run(() =>
            (FileOperationService.CreateNewFolder(parent, Tr("New folder"), out var path, out var err) ? path : null, err));
        if (created is null)
            return FileReport.Failed(error ?? Tr("Could not create folder."));

        var name = PathResolver.NameOf(created);
        History.Push(new CreatedStep([created], Tr("New folder '{0}'", name)));
        return new FileReport(Tr("Created '{0}'.", name), Select: created);
    }

    /// <summary>Whether a delete of these needs the user's yes first, as it may not go to the bin.</summary>
    public Task<bool> MayDeleteForGoodAsync(IReadOnlyList<string> paths) => Task.Run(() => paths.Any(shell.MayDeleteForGood));

    public async Task<FileReport> DeleteAsync(IReadOnlyList<string> paths, bool mayBeForGood, nint owner)
    {
        var at = DateTime.UtcNow;
        var error = await shell.TrashAsync(paths, owner);
        if (error is not null)
            return FileReport.Failed(error);

        // Only a bin that can be read back can give them back; what was deleted for good cannot.
        if (shell.CanRestore && !mayBeForGood)
            History.Push(new DeletedStep(paths, at, Tr("Delete of {0}", UndoHistory.Items(paths.Count))));
        return new FileReport(Tr("Deleted {0} item(s).", paths.Count));
    }

    /// <summary>Takes back the latest file work of the app, wherever it was done.</summary>
    public async Task<FileReport> UndoAsync(nint owner)
    {
        if (!History.TryPop(out var step))
            return new FileReport(Tr("Nothing to undo."));

        var error = await UndoAsync(step, owner);
        return error is null
            ? new FileReport(Tr("Undone: {0}.", step.Description))
            : FileReport.Failed(error, Tr("Could not undo all of it: {0}", step.Description));
    }

    private async Task<string?> UndoAsync(UndoStep step, nint owner)
    {
        switch (step)
        {
            case CreatedStep created:
                var existing = await Task.Run(() => created.Paths.Where(Path.Exists).ToList());
                return existing.Count == 0 ? null : await shell.TrashAsync(existing, owner);

            case MovedStep moved:
                var back = await Task.Run(() => moved.Items.Where(i => Path.Exists(i.To) && !Path.Exists(i.From)).ToList());
                var blocked = moved.Items.Count - back.Count;
                var moveError = back.Count == 0 ? null : await shell.MoveBackAsync(back, owner);
                return moveError ?? (blocked > 0 ? Tr("{0} could not go back: the item is gone, or something else is in its place.", UndoHistory.Items(blocked)) : null);

            case RenamedStep renamed:
                var (renameError, renameInUse) = await Task.Run<(string? Error, bool InUse)>(() =>
                {
                    if (!Path.Exists(renamed.To))
                        return (Tr("'{0}' is gone.", PathResolver.NameOf(renamed.To)), false);
                    return FileOperationService.RenameItem(renamed.To, PathResolver.NameOf(renamed.From), out _, out var err, out var held)
                        ? (null, false)
                        : (err ?? Tr("Rename failed."), held);
                });
                return renameError is null ? null : await WithUsersAsync(renameError, renamed.To, renameInUse);

            case DeletedStep deleted when shell.CanRestore:
                var problems = await shell.RestoreAsync(deleted.Paths, deleted.AtUtc);
                return problems.Count == 0 ? null : FileOperationService.SummarizeErrors(problems);

            default:
                return Tr("This cannot be taken back here.");
        }
    }

    /// <summary>
    /// Adds to a refused rename which programs hold the item, when Windows refused it as it does for an item in use. A
    /// folder refused for a missing right finds nobody and keeps its message as it was.
    /// </summary>
    private async Task<string> WithUsersAsync(string error, string path, bool mayBeInUse)
    {
        if (!mayBeInUse)
            return error;
        var users = await shell.WhoUsesAsync(path);
        return users.Count == 0 ? error : $"{error}\n{Tr("Used by {0}.", DescribeUsers(users, path))}";
    }

    /// <summary>
    /// The programs with what each holds, from the item on: "pwsh.exe (1592): thang\bang.txt". At most three programs and
    /// two paths each; the rest is counted.
    /// </summary>
    public static string DescribeUsers(IReadOnlyList<ItemUser> users, string path)
    {
        string Held(ItemUser user)
        {
            var inside = user.Paths
                .Select(p => Path.GetRelativePath(path, p))
                .Where(p => p != ".")
                .ToList();
            var shown = string.Join(", ", inside.Take(2));
            if (inside.Count > 2)
                shown += $", +{inside.Count - 2}";
            return inside.Count == 0 ? $"{user.Program} ({user.ProcessId})" : $"{user.Program} ({user.ProcessId}): {shown}";
        }

        var text = string.Join("; ", users.Take(3).Select(Held));
        return users.Count > 3 ? $"{text}; +{users.Count - 3}" : text;
    }
}

/// <summary>File work with .NET alone: off Windows, and in tests. The bin is whatever <c>trash</c> does.</summary>
public sealed class PlainFileShell(Func<IReadOnlyList<string>, string?> trash, Func<string, bool>? mayDeleteForGood = null) : IFileShell
{
    public bool CanRestore => false;

    public async Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner)
    {
        var result = move
            ? await FileOperationService.MoveItemsAsync(sources, target, CancellationToken.None)
            : await FileOperationService.CopyItemsAsync(sources, target, CancellationToken.None);
        return (result.Transferred, result.Errors);
    }

    public Task<string?> MoveBackAsync(IReadOnlyList<MovedItem> items, nint owner) => Task.Run(() =>
    {
        var errors = new List<string>();
        foreach (var item in items)
        {
            try
            {
                if (Directory.Exists(item.To))
                    Directory.Move(item.To, item.From);
                else
                    File.Move(item.To, item.From);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{PathResolver.NameOf(item.To)}: {ex.Message}");
            }
        }

        return errors.Count == 0 ? null : FileOperationService.SummarizeErrors(errors);
    });

    public Task<string?> TrashAsync(IReadOnlyList<string> paths, nint owner) => Task.Run(() => trash(paths));

    public bool MayDeleteForGood(string path) => mayDeleteForGood?.Invoke(path) ?? false;

    public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<string> paths, DateTime atUtc) =>
        Task.FromResult<IReadOnlyList<string>>([Tr("This cannot be taken back here.")]);
}
