using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// What the system does for <see cref="FileActions"/>: Windows' own file operation and Recycle Bin there, plain .NET
/// elsewhere and in tests. <c>owner</c> is the window that Windows' progress and questions belong to.
/// </summary>
public interface IFileShell
{
    /// <summary>Platform item identity for undo. A failed capture returns null; no metadata fallback is allowed.</summary>
    Func<string, string?>? CaptureIdentity => null;

    /// <summary>Whether this shell can verify a return between these locations, without guessing across volumes.</summary>
    bool CanVerifyMoveBack(MovedItem item) => true;
    /// <summary>
    /// Copies or moves into a folder; tells each item that arrived and where, as the operation saw it, and the sources it
    /// knows did not arrive, with why. A folder that arrived only in part is in both lists. A source in neither list is
    /// judged by <see cref="FileActions"/>. With
    /// <paramref name="keepBoth"/> a taken name never brings a question: the copy gets a new name, and nothing is replaced.
    /// </summary>
    Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner, bool keepBoth = false);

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

    /// <summary>Gives a file another name or place. Throws, and replaces nothing, when an item has that name already.</summary>
    void MoveFile(string from, string to) => File.Move(from, to, overwrite: false);
}

/// <summary>A program that holds an item open, with what it holds: the item itself, or for a folder what is inside.</summary>
public sealed record ItemUser(int ProcessId, string Program, IReadOnlyList<string> Paths);

/// <summary>
/// What a file action has to tell: a line for the status, the problems if any, what to select after, and for a copy or
/// move the items that arrived, where the system reported them, never where they were expected.
/// </summary>
public sealed record FileReport(string Message, string? Error = null, string? Select = null, IReadOnlyList<string>? Arrived = null)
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
    private readonly SemaphoreSlim _undoGate = new(1, 1);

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

        var refused = errors.Count;
        IReadOnlyList<TransferredItem> transferred = [];
        IReadOnlyList<MissedItem> missed = [];
        UndoStep? step = null;
        if (wanted.Count > 0)
        {
            var before = await Task.Run(() => UndoHistory.TryNamesIn(target));
            (transferred, var problems, missed) = await shell.TransferAsync(wanted, target, move, owner);
            errors.AddRange(problems);
            step = await Task.Run(() => UndoHistory.ForTransfer(before, transferred, move, shell.CaptureIdentity));
            History.Push(step);
        }

        return await Task.Run(() => Describe(move, wanted, refused, transferred, missed, errors, where, UndoNote(transferred, step)));
    }

    /// <summary>
    /// What a report says when the work changed files that its step for Ctrl+Z does not hold all of, as when it merged
    /// folders, replaced files, or moved a folder to another drive only in part: then Ctrl+Z would not take back what was
    /// just done, but the step before it. Empty when the step holds everything that arrived.
    /// </summary>
    private static string UndoNote(IReadOnlyList<TransferredItem> transferred, UndoStep? step)
    {
        var arrived = transferred.Select(t => t.To).Distinct(PathResolver.Comparer).Count();
        var held = step switch
        {
            CreatedStep created => created.Paths.Count(created.Made.ContainsKey),
            MovedStep moved => moved.Items.Count(i => moved.Made.ContainsKey(i.To)),
            IntoNewFolderStep into => into.Items.Count(i => into.Made.ContainsKey(i.To)),
            _ => 0,
        };
        if (arrived == 0 || held >= arrived)
            return "";
        return " " + (held == 0 ? Tr("Ctrl+Z cannot take this back.") : Tr("Ctrl+Z can take back {0} of the {1} item(s).", held, arrived));
    }

    /// <summary>
    /// What a copy or move tells: how many items arrived whole, how many only in part, and why the others did not, as the
    /// system reported each source; the name an item got where its own was taken; and the problems. Skipping and stopping
    /// are the user's own choice and are only counted; what failed and what is there only in part are named.
    /// <paramref name="refused"/> items were not given to the system at all.
    /// </summary>
    private static FileReport Describe(bool move, IReadOnlyList<string> wanted, int refused, IReadOnlyList<TransferredItem> transferred, IReadOnlyList<MissedItem> missed, IReadOnlyList<string> errors, string where, string undo = "")
    {
        var arrivedFrom = transferred.Select(t => t.From).ToHashSet(PathResolver.Comparer);
        var why = new Dictionary<string, MissedItem>(PathResolver.Comparer);
        foreach (var item in missed)
            why[item.From] = item;
        // A source the system said nothing about did not arrive; the reason is what can be seen now.
        foreach (var source in wanted.Where(s => !arrivedFrom.Contains(s) && !why.ContainsKey(s)))
            why[source] = new MissedItem(source, Path.Exists(source) ? MissedReason.Failed : MissedReason.Gone);

        var partly = transferred.Where(t => why.ContainsKey(t.From)).DistinctBy(t => t.From, PathResolver.Comparer).ToList();
        var whole = arrivedFrom.Count - partly.Count;
        var lost = why.Values.Where(m => !arrivedFrom.Contains(m.From)).ToList();
        var arrived = transferred.Select(t => t.To).Distinct(PathResolver.Comparer).ToList();

        // Where Windows gave an item another name because its own was taken.
        var renamed = transferred.Where(t => !PathResolver.Comparer.Equals(PathResolver.NameOf(t.From), PathResolver.NameOf(t.To))).ToList();
        var renaming = renamed.Count switch
        {
            0 => "",
            1 => " " + Tr("'{0}' is named '{1}' there.", PathResolver.NameOf(renamed[0].From), PathResolver.NameOf(renamed[0].To)),
            _ => " " + Tr("{0} item(s) got another name there, as theirs was taken.", renamed.Count),
        };
        // Folders that went into a folder of their name that was there.
        var merged = transferred.Where(t => t.Merged).DistinctBy(t => t.From, PathResolver.Comparer).ToList();
        renaming += merged.Count switch
        {
            0 => "",
            1 => " " + Tr("'{0}' went into the folder of that name there.", PathResolver.NameOf(merged[0].From)),
            _ => " " + Tr("{0} folder(s) went into the folders of their names there.", merged.Count),
        };
        renaming += undo;

        var lines = errors.ToList();
        lines.AddRange(partly.Select(t => Tr("Only part of '{0}' is at {1}.", PathResolver.NameOf(t.From), t.To)));
        lines.AddRange(lost.Where(m => m.Reason is MissedReason.Failed or MissedReason.Gone).Select(m => $"{PathResolver.NameOf(m.From)}: {Why(m)}"));

        string summary;
        if (partly.Count == 0 && lost.Count == 0 && refused == 0)
        {
            summary = Tr(move ? "Moved {0} item(s){1}" : "Copied {0} item(s){1}", whole, where);
            // A title has no full stop of its own, so the name an item got goes with the problems.
            if (lines.Count > 0)
                return new FileReport(Tr("{0}, with {1} problem(s)", summary, lines.Count), FileOperationService.SummarizeErrors([.. lines, .. Trimmed(renaming)]), Arrived: arrived);
            return new FileReport($"{summary}.{renaming}", Arrived: arrived);
        }

        var counts = new List<string>();
        if (partly.Count > 0)
            counts.Add(Tr("{0} only in part", partly.Count));
        int Of(MissedReason reason) => lost.Count(m => m.Reason == reason);
        if (Of(MissedReason.Skipped) is > 0 and var skipped)
            counts.Add(Tr("{0} skipped", skipped));
        if (Of(MissedReason.Stopped) is > 0 and var stopped)
            counts.Add(Tr("{0} stopped", stopped));
        if (Of(MissedReason.Failed) is > 0 and var failed)
            counts.Add(Tr("{0} failed", failed));
        if (Of(MissedReason.Gone) is > 0 and var gone)
            counts.Add(Tr("{0} no longer there", gone));
        if (refused > 0)
            counts.Add(Tr("{0} refused", refused));
        var unfinished = Tr(move ? "Moved {0} of {1} item(s){2}" : "Copied {0} of {1} item(s){2}", whole, wanted.Count + refused, where);
        summary = $"{unfinished}: {string.Join(", ", counts)}";
        return lines.Count == 0
            ? new FileReport($"{summary}.{renaming}", Arrived: arrived)
            : new FileReport(summary, FileOperationService.SummarizeErrors([.. lines, .. Trimmed(renaming)]), Arrived: arrived);

        static IEnumerable<string> Trimmed(string text) => text.Length == 0 ? [] : [text.Trim()];

        static string Why(MissedItem item) => item.Reason == MissedReason.Gone ? Tr("It is no longer there.")
            : item.Code == 0 ? Tr("It did not arrive.")
            : Tr("It did not arrive (0x{0:X8}).", item.Code);
    }

    /// <summary>
    /// Copies the files of the collection into <paramref name="target"/>, as one step for Ctrl+Z, and tells for each file
    /// where it arrived or why it did not. A taken name gives the copy a new name; nothing is asked and nothing replaced. A file that is no longer there is not given to the system at all.
    /// </summary>
    public async Task<(FileReport Report, IReadOnlyList<CollectedOutcome> Outcomes)> CopyCollectedAsync(IReadOnlyList<string> files, string target, nint owner)
    {
        if (PathResolver.IsThisPc(target))
            return (FileReport.Failed(Tr("Open a drive first, then paste or drop there.")), []);

        var outcomes = new Dictionary<string, CollectedOutcome>(PathResolver.Comparer);
        var present = await Task.Run(() => files.Distinct(PathResolver.Comparer).ToLookup(File.Exists));
        foreach (var gone in present[false])
            outcomes[gone] = new CollectedOutcome(gone, null, MissedReason.Gone);

        var wanted = present[true].ToList();
        var errors = new List<string>();
        var undo = "";
        if (wanted.Count > 0)
        {
            var before = await Task.Run(() => UndoHistory.TryNamesIn(target));
            // Gathered from many places, files of one name are common: they all arrive, and nothing in the target is replaced.
            var (transferred, problems, missed) = await shell.TransferAsync(wanted, target, move: false, owner, keepBoth: true);
            errors.AddRange(problems);
            var step = await Task.Run(() => UndoHistory.ForTransfer(before, transferred, move: false, shell.CaptureIdentity));
            History.Push(step);
            undo = UndoNote(transferred, step);
            // Arrived means the file that the system reported making is there.
            foreach (var item in transferred.Where(t => File.Exists(t.To)))
                outcomes.TryAdd(item.From, new CollectedOutcome(item.From, item.To));
            foreach (var item in missed)
                outcomes.TryAdd(item.From, new CollectedOutcome(item.From, null, item.Reason, item.Code));
            // What the system said nothing about.
            foreach (var file in wanted.Where(f => !outcomes.ContainsKey(f)))
                outcomes[file] = new CollectedOutcome(file, null, File.Exists(file) ? MissedReason.Failed : MissedReason.Gone);
        }

        var list = files.Distinct(PathResolver.Comparer).Select(f => outcomes[f]).ToList();
        var arrived = list.Count(o => o.Arrived);
        var summary = Tr("Copied {0} of {1} file(s) into '{2}'", arrived, list.Count, PathResolver.NameOf(target));
        var report = arrived == list.Count && errors.Count == 0
            ? new FileReport($"{summary}.{undo}")
            : FileReport.Failed(FileOperationService.SummarizeErrors(errors.Count > 0 ? errors : list.Where(o => !o.Arrived).Select(o => $"{PathResolver.NameOf(o.From)}: {o.Problem}").ToList()), summary);
        return (report, list);
    }

    /// <summary>
    /// Makes a folder named <paramref name="name"/> beside <paramref name="items"/>, which must all be in one folder, and
    /// moves them into it, as one step for Ctrl+Z. A name that is taken or that Windows would change is refused before
    /// anything is made. When nothing could be moved, the folder goes again.
    /// </summary>
    public async Task<FileReport> MoveIntoNewFolderAsync(IReadOnlyList<string> items, string name, nint owner)
    {
        var paths = items.Distinct(PathResolver.Comparer).ToList();
        if (paths.Count == 0)
            return new FileReport(Tr("Choose what to put into a new folder first."));
        var parents = paths.Select(p => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p))).Distinct(PathResolver.Comparer).ToList();
        if (parents is not [{ } parent] || PathResolver.IsThisPc(parent))
            return FileReport.Failed(Tr("The chosen items are in different folders. A new folder can take only items of one folder."));

        name = name.Trim();
        if (name.Length == 0)
            return FileReport.Failed(Tr("The folder needs a name."));
        if (BatchRename.NameProblem(name) is { } problem)
            return FileReport.Failed(problem);

        var folder = Path.Combine(parent, name);
        var error = await Task.Run(() =>
        {
            if (Path.Exists(folder))
                return Tr("An item named '{0}' already exists.", name);
            try
            {
                Directory.CreateDirectory(folder);
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return ex.Message;
            }
        });
        if (error is not null)
            return FileReport.Failed(error);

        var (transferred, problems, missed) = await shell.TransferAsync(paths, folder, move: true, owner);
        var step = await Task.Run(() => UndoHistory.ForTransfer(new HashSet<string>(PathResolver.Comparer), transferred, move: true, shell.CaptureIdentity));
        UndoStep? into = null;
        if (step is MovedStep moved)
            History.Push(into = new IntoNewFolderStep(folder, moved.Items, Tr("New folder '{0}' with {1}", name, UndoHistory.Items(moved.Items.Count)))
            {
                Made = moved.Made,
                Container = await Task.Run(() => UndoHistory.Marks([folder], shell.CaptureIdentity, tree: false)),
            });
        else
            await Task.Run(() => RemoveIfEmpty(folder));

        var report = await Task.Run(() => Describe(move: true, paths, 0, transferred, missed, problems, Tr(" into '{0}'", name), UndoNote(transferred, into)));
        return Directory.Exists(folder) ? report with { Select = folder } : report;
    }

    /// <summary>Removes a folder only while nothing is in it; true when it is gone.</summary>
    private static bool RemoveIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Something came into it meanwhile, or it is held: it stays.
        }

        return UndoHistory.IsVacant(folder);
    }

    public async Task<FileReport> RenameAsync(string path, string newName)
    {
        // The name as it was typed, before the spaces at its start are dropped: one that Windows would give another name
        // than shown, such as with a dot or a space at the end, is refused as a batch rename refuses it.
        if (!string.IsNullOrWhiteSpace(newName) && BatchRename.NameProblem(newName.TrimStart()) is { } problem)
            return FileReport.Failed(problem);

        var (renamed, error, inUse) = await Task.Run(() =>
            (FileOperationService.RenameItem(path, newName, out var to, out var err, out var held) ? to : null, err, held));
        if (renamed is null)
            return FileReport.Failed(await WithUsersAsync(error ?? Tr("Rename failed."), path, inUse));

        var name = PathResolver.NameOf(path);
        // F2 and Enter without a change: nothing happened, so there is nothing for Ctrl+Z to take back.
        if (string.Equals(renamed, path, StringComparison.Ordinal))
            return new FileReport(Tr("'{0}' keeps its name.", name), Select: renamed);

        History.Push(new RenamedStep(path, renamed, Tr("Rename of '{0}'", name)));
        return new FileReport(Tr("Renamed '{0}' to '{1}'.", name, PathResolver.NameOf(renamed)), Select: renamed);
    }

    /// <summary>
    /// Renames files exactly as the preview showed them: each of <paramref name="paths"/> gets its name from
    /// <paramref name="newNames"/>, whatever a list shows meanwhile. Files that depend on each other are renamed together
    /// or not at all, and the others go on when one fails. Nothing is ever put over another item.
    /// </summary>
    public async Task<FileReport> RenameManyAsync(IReadOnlyList<string> paths, IReadOnlyList<string> newNames)
    {
        var rows = BatchRename.Preview(paths, newNames, _ => false);
        if (rows.FirstOrDefault(r => r.Problem is not null) is { } wrong)
            return FileReport.Failed($"{wrong.OldName}: {wrong.Problem}", Tr("Nothing was renamed"));
        var renames = rows.Where(r => !r.Unchanged).Select(r => new MovedItem(r.Path, r.Target)).ToList();
        if (renames.Count == 0)
            return new FileReport(Tr("Every name stays as it is."));

        var outcome = await RenameGroupsAsync(BatchRename.Plan(renames), (names, reason) => $"{names}: {reason}");
        var done = renames.Count(r => string.Equals(outcome.Now[r.From], r.To, StringComparison.Ordinal));
        History.Push(outcome.Moved.Count == 0 ? null : new RenamedManyStep(outcome.Moved, Tr("Rename of {0}", UndoHistory.Items(outcome.Moved.Count))));
        return outcome.Errors.Count == 0
            ? new FileReport(Tr("Renamed {0} file(s).", done))
            : FileReport.Failed(FileOperationService.SummarizeErrors(outcome.Errors), Tr("Renamed {0} of {1} file(s)", done, renames.Count));
    }

    /// <summary>Where each file of a batch is now, by the path it had; what moved; and what went wrong, one text per group.</summary>
    private sealed record BatchOutcome(IReadOnlyDictionary<string, string> Now, IReadOnlyList<MovedItem> Moved, IReadOnlyList<string> Errors);

    private sealed record GroupFailure(string Names, string Reason, string FailedAt, bool MayBeInUse, IReadOnlyList<string> Stranded);

    /// <summary>
    /// Does the groups of a batch rename, or of its undo, off the UI thread. <paramref name="describe"/> turns the files
    /// of a group that failed and the reason into its line.
    /// </summary>
    private async Task<BatchOutcome> RenameGroupsAsync(IReadOnlyList<RenameGroup> groups, Func<string, string, string> describe)
    {
        var all = groups.SelectMany(g => g.Renames).ToList();
        var several = all.Select(r => Path.GetDirectoryName(r.From)).Distinct(PathResolver.Comparer).Count() > 1;
        var (now, failures) = await Task.Run(() =>
        {
            var now = all.ToDictionary(r => r.From, r => r.From, PathResolver.Comparer);
            var failures = new List<GroupFailure>();
            foreach (var group in groups)
            {
                if (RenameGroup(group, now, several) is { } failure)
                    failures.Add(failure);
            }

            return (now, failures);
        });

        var errors = new List<string>();
        foreach (var failure in failures)
        {
            var reason = await WithUsersAsync(failure.Reason, failure.FailedAt, failure.MayBeInUse);
            errors.Add(string.Join("\n", [describe(failure.Names, reason), .. failure.Stranded]));
        }

        var moved = all.Where(r => !string.Equals(now[r.From], r.From, StringComparison.Ordinal)).Select(r => new MovedItem(r.From, now[r.From])).ToList();
        return new BatchOutcome(now, moved, errors);
    }

    /// <summary>
    /// Renames one group in full, or puts back what it did, the latest first. A name that another item has stops the group
    /// before it starts, and the system refuses any step onto a name that came up since. <paramref name="now"/> follows
    /// where each file is.
    /// </summary>
    private GroupFailure? RenameGroup(RenameGroup group, Dictionary<string, string> now, bool several)
    {
        var names = string.Join(", ", group.Renames.Select(r => several ? $"{PathResolver.NameOf(r.From)} ({Path.GetDirectoryName(r.From)})" : PathResolver.NameOf(r.From)));
        var leaving = group.Renames.Select(r => r.From).ToHashSet(PathResolver.Comparer);
        foreach (var rename in group.Renames)
        {
            if (!File.Exists(rename.From))
                return new GroupFailure(names, Tr("'{0}' is gone.", PathResolver.NameOf(rename.From)), rename.From, false, []);
            if (!leaving.Contains(rename.To) && Path.Exists(rename.To))
                return new GroupFailure(names, Tr("An item named '{0}' already exists.", PathResolver.NameOf(rename.To)), rename.To, false, []);
        }

        var done = new List<RenameMove>();
        foreach (var move in group.Moves)
        {
            try
            {
                shell.MoveFile(move.From, move.To);
                now[move.Original] = move.To;
                done.Add(move);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                for (var i = done.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        shell.MoveFile(done[i].To, done[i].From);
                        now[done[i].Original] = done[i].From;
                    }
                    catch (Exception back) when (back is IOException or UnauthorizedAccessException)
                    {
                        // Told below by where the file is now.
                    }
                }

                var stranded = group.Renames
                    .Where(r => !string.Equals(now[r.From], r.From, StringComparison.Ordinal))
                    .Select(r => Tr("'{0}' is now at {1}.", PathResolver.NameOf(r.From), now[r.From]))
                    .ToList();
                return new GroupFailure(names, ex.Message, move.From, FileOperationService.MayBeInUse(ex, move.From), stranded);
            }
        }

        return null;
    }

    /// <summary>
    /// Writes <paramref name="content"/> to a new file <paramref name="name"/> in <paramref name="folder"/>, as one step
    /// for Ctrl+Z. A name that is taken, also one taken just now, is refused and nothing is replaced.
    /// </summary>
    public async Task<FileReport> CreateFileAsync(string folder, string name, byte[] content)
    {
        if (PathResolver.IsThisPc(folder))
            return FileReport.Failed(Tr("Open a drive first, then paste or drop there."));
        name = name.Trim();
        if (name.Length == 0)
            return FileReport.Failed(Tr("The file needs a name."));
        if (BatchRename.NameProblem(name) is { } problem)
            return FileReport.Failed(problem);

        var path = Path.Combine(folder, name);
        var error = await Task.Run(() =>
        {
            FileStream stream;
            try
            {
                // Made only if no item has the name, at the moment it is made.
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (Path.Exists(path))
            {
                return Tr("An item named '{0}' already exists.", name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return ex.Message;
            }

            try
            {
                using (stream)
                    stream.Write(content);
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // What was begun here is ours to take away again.
                try
                {
                    File.Delete(path);
                }
                catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
                {
                }

                return ex.Message;
            }
        });
        if (error is not null)
            return FileReport.Failed(error);

        History.Push(new CreatedStep([path], await Task.Run(() => UndoHistory.Marks([path], shell.CaptureIdentity)), Tr("New file '{0}'", name)));
        return new FileReport(Tr("Created '{0}'.", name), Select: path);
    }

    /// <summary>
    /// The name to save under: as typed, with <paramref name="extension"/> added when it has none, or when
    /// <paramref name="only"/> is set and it has another, as a picture is saved as PNG only.
    /// </summary>
    public static string FileName(string typed, string extension, bool only)
    {
        var name = typed.Trim();
        var has = Path.GetExtension(name);
        return has.Length == 0 || (only && !string.Equals(has, extension, StringComparison.OrdinalIgnoreCase)) ? name + extension : name;
    }

    /// <summary>A name in <paramref name="folder"/> that nothing has: the stem, then with (2), (3) and on.</summary>
    public static string FreeName(string folder, string stem, string extension)
    {
        var name = stem + extension;
        for (var i = 2; Path.Exists(Path.Combine(folder, name)); i++)
            name = $"{stem} ({i}){extension}";
        return name;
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
        History.Push(new CreatedStep([created], await Task.Run(() => UndoHistory.Marks([created], shell.CaptureIdentity)), Tr("New folder '{0}'", name)));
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
        if (!await _undoGate.WaitAsync(0))
            return FileReport.Failed(Tr("An undo is already running."));
        try
        {
            if (History.Latest is not { } step)
                return new FileReport(Tr("Nothing to undo."));
            UndoResult result;
            try { result = await UndoStepAsync(step, owner); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                result = Unknown(step, ex.Message);
            }
            History.Complete(step, result.Remaining);
            return result.Error is null
                ? new FileReport(Tr("Undone: {0}.", step.Description))
                : FileReport.Failed(result.Error, Tr("Could not undo all of it: {0}", step.Description));
        }
        finally { _undoGate.Release(); }
    }

    private sealed record UndoResult(string? Error, UndoStep? Remaining);

    private static UndoResult Unknown(UndoStep step, string problem)
    {
        var message = Tr("The result of undo is uncertain. Kept its record and stopped here. This step will not be retried automatically; check the files manually.");
        return new UndoResult(problem + "\n" + message, new UncertainStep(step, problem + "\n" + message));
    }

    private async Task<UndoResult> UndoStepAsync(UndoStep step, nint owner)
    {
        switch (step)
        {
            case UncertainStep uncertain:
                return new UndoResult(uncertain.Problem, uncertain);
            case CreatedStep created:
                return await UndoCreatedAsync(created, owner);
            case MovedStep moved:
                return await UndoMovedAsync(moved, moved.Items, moved.Made, owner);
            case IntoNewFolderStep into:
                var result = await UndoMovedAsync(into, into.Items, into.Made, owner);
                if (result.Remaining is not null) return result;
                if (await Task.Run(() => UndoHistory.Matches(into.Folder, into.Container, shell.CaptureIdentity, tree: false) && RemoveIfEmpty(into.Folder)))
                    return result;
                var folderError = Tr("Kept folder '{0}': it is not empty, or its identity could not be verified.", into.Folder);
                return new UndoResult(folderError, into with { Items = [], Made = new Dictionary<string, ItemMark>() });

            case RenamedStep renamed:
                var (renameError, renameInUse) = await Task.Run<(string? Error, bool InUse)>(() =>
                {
                    if (!Path.Exists(renamed.To))
                        return (Tr("'{0}' is gone.", PathResolver.NameOf(renamed.To)), false);
                    return FileOperationService.RenameItem(renamed.To, PathResolver.NameOf(renamed.From), out _, out var err, out var held)
                        ? (null, false)
                        : (err ?? Tr("Rename failed."), held);
                });
                return renameError is null ? new UndoResult(null, null)
                    : new UndoResult(await WithUsersAsync(renameError, renamed.To, renameInUse), renamed);

            case RenamedManyStep many:
                var outcome = await RenameGroupsAsync(BatchRename.Plan(many.Items.Select(i => new MovedItem(i.To, i.From)).ToList()),
                    (names, reason) => Tr("{0} could not go back: {1}", names, reason));
                var pending = many.Items.Where(i => !string.Equals(outcome.Now[i.To], i.From, StringComparison.Ordinal))
                    .Select(i => new MovedItem(i.From, outcome.Now[i.To])).ToList();
                return new UndoResult(outcome.Errors.Count == 0 ? null : FileOperationService.SummarizeErrors(outcome.Errors),
                    pending.Count == 0 ? null : many with { Items = pending });

            case DeletedStep deleted when shell.CanRestore:
                var problems = await shell.RestoreAsync(deleted.Paths, deleted.AtUtc);
                return problems.Count == 0 ? new UndoResult(null, null) : Unknown(deleted, FileOperationService.SummarizeErrors(problems));

            default:
                return new UndoResult(Tr("This cannot be taken back here."), step);
        }
    }

    private async Task<UndoResult> UndoCreatedAsync(CreatedStep step, nint owner)
    {
        var (whole, files, folders, kept) = await Task.Run(() => UndoHistory.Unchanged(step, shell.CaptureIdentity));
        var made = step.Made.ToDictionary(p => p.Key, p => p.Value, PathResolver.Comparer);
        CreatedStep Pending() => step with { Made = made, Paths = step.Paths.Where(p => !step.Made.ContainsKey(p) ||
            made.ContainsKey(p) || made.Keys.Any(k => FileOperationService.IsSameOrDescendantDirectory(p, k))).ToList() };
        var errors = new List<string>();
        foreach (var path in whole.Concat(files))
        {
            // Check again immediately before each path-based Shell call, including the original parent directories.
            if (!await Task.Run(() => UndoHistory.Matches(path, made, shell.CaptureIdentity) &&
                made.Where(p => p.Value.IsFolder && FileOperationService.IsSameOrDescendantDirectory(p.Key, path))
                    .All(p => UndoHistory.Matches(p.Key, made, shell.CaptureIdentity, tree: false)))) continue;
            var error = await shell.TrashAsync([path], owner);
            if (error is null && UndoHistory.IsVacant(path)) made.Remove(path);
            else if (!await Task.Run(() => UndoHistory.Matches(path, made, shell.CaptureIdentity)))
                return Unknown(Pending(), error ?? Tr("The item could not be verified after undo: {0}", path));
            else if (error is not null) errors.Add(error);
        }
        foreach (var folder in folders)
        {
            if (await Task.Run(() => UndoHistory.Matches(folder, made, shell.CaptureIdentity, tree: false) &&
                made.Where(p => p.Value.IsFolder && FileOperationService.IsSameOrDescendantDirectory(p.Key, folder))
                    .All(p => UndoHistory.Matches(p.Key, made, shell.CaptureIdentity, tree: false)) && RemoveIfEmpty(folder)))
                made.Remove(folder);
        }
        // Unverified captures and foreign children also keep this step at the top: Ctrl+Z never silently skips it.
        var remaining = Pending();
        if (remaining.Paths.Count > 0)
            errors.Add(Tr("Kept: {0}, as added, changed or replaced after this step, or not readable.", UndoHistory.Items(Math.Max(kept, remaining.Paths.Count))));
        return new UndoResult(errors.Count == 0 ? null : FileOperationService.SummarizeErrors(errors), errors.Count == 0 ? null : remaining);
    }

    private async Task<UndoResult> UndoMovedAsync(UndoStep step, IReadOnlyList<MovedItem> items,
        IReadOnlyDictionary<string, ItemMark> made, nint owner)
    {
        var pending = items.ToList();
        var errors = new List<string>();
        UndoStep Pending() => step switch
        {
            MovedStep m => m with { Items = pending.ToList(), Made = PendingMarks() },
            IntoNewFolderStep i => i with { Items = pending.ToList(), Made = PendingMarks() },
            _ => step,
        };
        Dictionary<string, ItemMark> PendingMarks() => made.Where(p => pending.Any(i => PathResolver.Comparer.Equals(i.To, p.Key) ||
            FileOperationService.IsSameOrDescendantDirectory(i.To, p.Key))).ToDictionary(p => p.Key, p => p.Value, PathResolver.Comparer);
        foreach (var item in items)
        {
            if (!await Task.Run(() => shell.CanVerifyMoveBack(item)))
            {
                errors.Add(Tr("Cannot safely undo a move between these locations: {0} -> {1}. Kept the item.", item.To, item.From));
                continue;
            }
            if (!await Task.Run(() => UndoHistory.IsVacant(item.From) && UndoHistory.Matches(item.To, made, shell.CaptureIdentity)))
            {
                errors.Add(Tr("Kept '{0}': its identity or contents could not be verified, or its original path is occupied.", item.To));
                continue;
            }
            var error = await shell.MoveBackAsync([item], owner);
            var atHome = made.Where(p => PathResolver.Comparer.Equals(item.To, p.Key) || FileOperationService.IsSameOrDescendantDirectory(item.To, p.Key))
                .ToDictionary(p => PathResolver.Comparer.Equals(item.To, p.Key) ? item.From : Path.Combine(item.From, Path.GetRelativePath(item.To, p.Key)), p => p.Value, PathResolver.Comparer);
            // SHFileOperation has no per-item receipt. A matching identity and contents at home verify a same-volume return;
            // an ambiguous/partial cross-volume return is retained as a barrier, never inferred from existence alone.
            if (await Task.Run(() => UndoHistory.Matches(item.From, atHome, shell.CaptureIdentity)))
            {
                pending.Remove(item);
                if (error is not null) errors.Add(error);
            }
            else if (await Task.Run(() => UndoHistory.Matches(item.To, made, shell.CaptureIdentity)))
                errors.Add(error ?? Tr("Kept '{0}': its identity or contents could not be verified, or its original path is occupied.", item.To));
            else return Unknown(Pending(), error ?? Tr("The item could not be verified after undo: {0}", item.To));
        }
        return new UndoResult(errors.Count == 0 ? null : FileOperationService.SummarizeErrors(errors), pending.Count == 0 ? null : Pending());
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

    /// <summary>The programs that hold the item, or for a folder anything inside it, when the user asks; none where this cannot be known.</summary>
    public Task<IReadOnlyList<ItemUser>> WhoUsesAsync(string path) => shell.WhoUsesAsync(path);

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
public sealed class PlainFileShell(Func<IReadOnlyList<string>, string?> trash, Func<string, bool>? mayDeleteForGood = null,
    Func<string, string?>? identity = null) : IFileShell
{
    public Func<string, string?>? CaptureIdentity => identity;
    public bool CanRestore => false;

    /// <summary>A taken name always gives the copy a new name here, so <paramref name="keepBoth"/> changes nothing.</summary>
    public async Task<(IReadOnlyList<TransferredItem> Done, IReadOnlyList<string> Errors, IReadOnlyList<MissedItem> Missed)> TransferAsync(IReadOnlyList<string> sources, string target, bool move, nint owner, bool keepBoth = false)
    {
        var result = move
            ? await FileOperationService.MoveItemsAsync(sources, target, CancellationToken.None)
            : await FileOperationService.CopyItemsAsync(sources, target, CancellationToken.None);
        return (result.Transferred, result.Errors, []);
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
