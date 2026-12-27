using FoldCall.Core;
using FoldCall.Interop;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

/// <summary>
/// Copies, moves and takes back file work. On Windows it goes through Windows' own file operation, so copies have
/// Explorer's progress window and its question when a name is taken.
/// </summary>
public static class FileWork
{
    public sealed record Outcome(int Done, IReadOnlyList<string> Errors, UndoStep? Undo);

    public static async Task<Outcome> TransferAsync(IReadOnlyList<string> sources, string target, bool move, IntPtr owner)
    {
        if (!OperatingSystem.IsWindows())
        {
            var before = await Task.Run(() => UndoHistory.NamesIn(target));
            var result = move
                ? await FileOperationService.MoveItemsAsync(sources, target, CancellationToken.None)
                : await FileOperationService.CopyItemsAsync(sources, target, CancellationToken.None);
            var step = await Task.Run(() => UndoHistory.ForTransfer(before, sources, target, move));
            return new Outcome(result.SucceededCount, result.Errors, step);
        }

        return await OnStaThread(() =>
        {
            var errors = new List<string>();
            var wanted = new List<string>();
            foreach (var source in sources.Distinct(PathResolver.Comparer))
            {
                if (Directory.Exists(source) && FileOperationService.IsSameOrDescendantDirectory(source, target))
                    errors.Add(Tr("{0}: a folder cannot go into itself.", PathResolver.NameOf(source)));
                else if (move && PathResolver.Comparer.Equals(Path.GetDirectoryName(source), target.TrimEnd('\\')))
                    continue; // Already there.
                else
                    wanted.Add(source);
            }

            if (wanted.Count == 0)
                return new Outcome(0, errors, null);

            var before = UndoHistory.NamesIn(target);
            string? error = null;
            if (OperatingSystem.IsWindows() && !ShellInterop.Transfer(wanted, [target], move, owner, out error))
                errors.Add(error!);
            var step = UndoHistory.ForTransfer(before, wanted, target, move);
            var done = step switch
            {
                MovedStep moved => moved.Items.Count,
                CreatedStep created => created.Paths.Count,
                _ => error is null ? wanted.Count : 0
            };
            return new Outcome(done, errors, step);
        });
    }

    /// <summary>Takes back one step. Returns what went wrong, or null.</summary>
    public static Task<string?> UndoAsync(UndoStep step, IntPtr owner) => OnStaThread(() =>
    {
        switch (step)
        {
            case CreatedStep created:
                var existing = created.Paths.Where(Path.Exists).ToList();
                return existing.Count == 0 || Trash.TryMove(existing, owner, out var trashError) ? null : trashError;

            case MovedStep moved:
                var back = moved.Items.Where(i => Path.Exists(i.To) && !Path.Exists(i.From)).ToList();
                var blocked = moved.Items.Count - back.Count;
                string? moveError = null;
                if (back.Count > 0)
                {
                    if (OperatingSystem.IsWindows())
                        ShellInterop.Transfer(back.Select(i => i.To).ToList(), back.Select(i => i.From).ToList(), move: true, owner, out moveError);
                    else
                        moveError = MoveBack(back);
                }

                return moveError ?? (blocked > 0 ? Tr("{0} could not go back: the item is gone, or something else is in its place.", UndoHistory.Items(blocked)) : null);

            case RenamedStep renamed:
                if (!Path.Exists(renamed.To))
                    return $"'{PathResolver.NameOf(renamed.To)}' is gone.";
                return FileOperationService.RenameItem(renamed.To, PathResolver.NameOf(renamed.From), out _, out var renameError) ? null : renameError;

            case DeletedStep deleted when OperatingSystem.IsWindows():
                var problems = RecycleBin.Restore(deleted.Paths, deleted.AtUtc, RecycleBin.FolderFor);
                return problems.Count == 0 ? null : FileOperationService.SummarizeErrors(problems);

            default:
                return Tr("This cannot be taken back here.");
        }
    });

    private static string? MoveBack(IEnumerable<MovedItem> items)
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
    }

    /// <summary>Windows' file operations and their dialogs want a thread of their own that is ready for COM.</summary>
    private static Task<T> OnStaThread<T>(Func<T> work)
    {
        if (!OperatingSystem.IsWindows())
            return Task.Run(work);

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }) { IsBackground = true, Name = "File work" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
