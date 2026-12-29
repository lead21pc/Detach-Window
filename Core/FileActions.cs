using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// What the system does for <see cref="FileActions"/>: Windows' own file operation and Recycle Bin there, plain .NET
/// elsewhere and in tests. <c>owner</c> is the window that Windows' progress and questions belong to.
/// </summary>
public interface IFileShell
{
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
            step = await Task.Run(() => UndoHistory.ForTransfer(before, transferred, move));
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
            CreatedStep created => created.Paths.Count,
            MovedStep moved => moved.Items.Count,
            IntoNewFolderStep into => into.Items.Count,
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
            var step = await Task.Run(() => UndoHistory.ForTransfer(before, transferred, move: false));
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
        var step = await Task.Run(() => UndoHistory.ForTransfer(new HashSet<string>(PathResolver.Comparer), transferred, move: true));
        UndoStep? into = null;
        if (step is MovedStep moved)
            History.Push(into = new IntoNewFolderStep(folder, moved.Items, Tr("New folder '{0}' with {1}", name, UndoHistory.Items(moved.Items.Count))));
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

        return !Directory.Exists(folder);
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

        History.Push(new CreatedStep([path], await Task.Run(() => UndoHistory.Marks([path])), Tr("New file '{0}'", name)));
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
        History.Push(new CreatedStep([created], await Task.Run(() => UndoHistory.Marks([created])), Tr("New folder '{0}'", name)));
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
                // Only what is still as the step made it goes to the bin; what was added, changed or replaced since stays.
                var (whole, files, folders, kept) = await Task.Run(() => UndoHistory.Unchanged(created));
                var unmade = new List<string>();
                var bin = whole.Concat(files).ToList();
                if (bin.Count > 0 && await shell.TrashAsync(bin, owner) is { } trashError)
                    unmade.Add(trashError);
                else
                    await Task.Run(() => folders.ForEach(f => RemoveIfEmpty(f)));
                if (kept > 0)
                    unmade.Add(Tr("Kept: {0}, as added, changed or replaced after this step, or not readable.", UndoHistory.Items(kept)));
                return unmade.Count == 0 ? null : FileOperationService.SummarizeErrors(unmade);

            case MovedStep moved:
                var back = await Task.Run(() => moved.Items.Where(i => Path.Exists(i.To) && !Path.Exists(i.From)).ToList());
                var blocked = moved.Items.Count - back.Count;
                var moveError = back.Count == 0 ? null : await shell.MoveBackAsync(back, owner);
                return moveError ?? (blocked > 0 ? Tr("{0} could not go back: the item is gone, or something else is in its place.", UndoHistory.Items(blocked)) : null);

            case IntoNewFolderStep into:
                var home = await Task.Run(() => into.Items.Where(i => Path.Exists(i.To) && !Path.Exists(i.From)).ToList());
                var stuck = into.Items.Count - home.Count;
                var homeError = home.Count == 0 ? null : await shell.MoveBackAsync(home, owner);
                var left = new List<string>();
                if (homeError is not null)
                    left.Add(homeError);
                if (stuck > 0)
                    left.Add(Tr("{0} could not go back: the item is gone, or something else is in its place.", UndoHistory.Items(stuck)));
                if (!await Task.Run(() => RemoveIfEmpty(into.Folder)))
                    left.Add(Tr("'{0}' stays, as something is still in it.", PathResolver.NameOf(into.Folder)));
                return left.Count == 0 ? null : FileOperationService.SummarizeErrors(left);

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

            case RenamedManyStep many:
                var outcome = await RenameGroupsAsync(BatchRename.Plan(many.Items.Select(i => new MovedItem(i.To, i.From)).ToList()),
                    (names, reason) => Tr("{0} could not go back: {1}", names, reason));
                return outcome.Errors.Count == 0 ? null : FileOperationService.SummarizeErrors(outcome.Errors);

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
public sealed class PlainFileShell(Func<IReadOnlyList<string>, string?> trash, Func<string, bool>? mayDeleteForGood = null) : IFileShell
{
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
