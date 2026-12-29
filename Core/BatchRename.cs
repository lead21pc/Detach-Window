using System.Globalization;
using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// One file of a batch rename as the preview shows it: where it is, the name it gets, and what stands in the way.
/// <paramref name="Problem"/> is null when it can be renamed; <paramref name="Taken"/> tells that the problem is a name
/// that another item has, which may also come up only when the renaming starts.
/// </summary>
public sealed record RenameRow(string Path, string NewName, string? Problem = null, bool Taken = false)
{
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
    public string OldName => PathResolver.NameOf(Path);
    public string Target => System.IO.Path.Combine(Folder, NewName);

    /// <summary>The new name is exactly the old one, capitals included: the file is left as it is.</summary>
    public bool Unchanged => string.Equals(OldName, NewName, StringComparison.Ordinal);
}

/// <summary>One step of the renaming: the file that was at <paramref name="Original"/> goes from one name to another.</summary>
public sealed record RenameMove(string Original, string From, string To);

/// <summary>
/// Renames that depend on each other, as a chain (a to b, b to c) or a cycle (a to b, b to a), with the steps that do
/// them in a working order. They are done, or taken back, together.
/// </summary>
public sealed record RenameGroup(IReadOnlyList<MovedItem> Renames, IReadOnlyList<RenameMove> Moves);

/// <summary>
/// Renaming several files at once: the new names by a pattern with a number or by finding and replacing text, what
/// stands in the way of each, and the order that renames them without ever putting one file over another. The extension
/// of a file always stays; only the name before it changes.
/// </summary>
public static class BatchRename
{
    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    /// <summary>The name before the extension and the extension with its dot. A name that starts with its only dot has none.</summary>
    public static (string Stem, string Extension) Split(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 ? (name[..dot], name[dot..]) : (name, string.Empty);
    }

    /// <summary>Why a pattern cannot number the files, or null: it needs one row of # where the number goes.</summary>
    public static string? PatternProblem(string pattern)
    {
        var start = pattern.IndexOf('#');
        if (start < 0)
            return Tr("Put # where the number goes, such as HD##.");
        var end = start;
        while (end < pattern.Length && pattern[end] == '#')
            end++;
        return pattern.IndexOf('#', end) >= 0 ? Tr("Use one row of # for the number.") : null;
    }

    /// <summary>
    /// The names by a pattern such as HD##: one number for each file in the order given, from <paramref name="start"/>.
    /// There are as many digits as #, at least; a number that needs more gets them, as HD100. Null when the pattern cannot
    /// number or the start is below 0.
    /// </summary>
    public static IReadOnlyList<string>? Numbered(IReadOnlyList<string> names, string pattern, int start = 1)
    {
        if (PatternProblem(pattern) is not null || start < 0)
            return null;
        var first = pattern.IndexOf('#');
        var digits = pattern.LastIndexOf('#') - first + 1;
        var (before, after) = (pattern[..first], pattern[(first + digits)..]);
        return names
            .Select((name, i) => before + ((long)start + i).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0') + after + Split(name).Extension)
            .ToList();
    }

    /// <summary>The names with every <paramref name="find"/> in the name before the extension replaced, exactly as written: capitals count.</summary>
    public static IReadOnlyList<string> Replaced(IReadOnlyList<string> names, string find, string with) =>
        names.Select(name =>
        {
            if (find.Length == 0)
                return name;
            var (stem, extension) = Split(name);
            return stem.Replace(find, with, StringComparison.Ordinal) + extension;
        }).ToList();

    /// <summary>
    /// Why Windows would not give a file this name, or would give it another than shown. The name is taken as it is:
    /// Windows drops a dot or a space at the end, so such a name is refused rather than changed.
    /// </summary>
    public static string? NameProblem(string name)
    {
        if (name.Length == 0)
            return Tr("The name before the extension is empty.");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            return Tr("Invalid file or folder name.");
        if (name.EndsWith('.') || name.EndsWith(' '))
            return Tr("A name cannot end in a dot or a space.");
        var dot = name.IndexOf('.');
        var device = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        return Reserved.Contains(device, StringComparer.OrdinalIgnoreCase) ? Tr("Windows keeps the name '{0}' for itself.", device) : null;
    }

    /// <summary>
    /// The table that the preview shows and the renaming follows: each file of <paramref name="paths"/>, in that order,
    /// with its name from <paramref name="newNames"/> and what stands in the way. Two files may not end with one name in
    /// one folder, capitals or not; <paramref name="taken"/> tells which full paths are taken on the disk, and such a name
    /// can still be had when its file is renamed in the same batch. Files in different folders may get the same name.
    /// </summary>
    public static IReadOnlyList<RenameRow> Preview(IReadOnlyList<string> paths, IReadOnlyList<string> newNames, Func<string, bool> taken)
    {
        if (paths.Count != newNames.Count)
            throw new ArgumentException("Every file needs one new name.", nameof(newNames));

        var rows = paths.Select((path, i) => new RenameRow(path, newNames[i])).ToList();
        var leaving = rows.Where(r => !r.Unchanged).Select(r => r.Path).ToHashSet(PathResolver.Comparer);
        var ending = rows.GroupBy(r => r.Unchanged ? r.Path : r.Target, PathResolver.Comparer)
            .ToDictionary(g => g.Key, g => g.Count(), PathResolver.Comparer);

        return rows.Select(row =>
        {
            if (row.Unchanged)
                return row;
            var extension = Split(row.OldName).Extension;
            var stem = extension.Length > 0 && row.NewName.EndsWith(extension, StringComparison.Ordinal) ? row.NewName[..^extension.Length] : row.NewName;
            if ((stem.Length == 0 ? Tr("The name before the extension is empty.") : NameProblem(row.NewName)) is { } problem)
                return row with { Problem = problem };
            if (ending[row.Target] > 1)
                return row with { Problem = Tr("Another file here would get this name too.") };
            if (!leaving.Contains(row.Target) && taken(row.Target))
                return row with { Problem = Tr("An item named '{0}' already exists.", row.NewName), Taken = true };
            return row;
        }).ToList();
    }

    /// <summary>
    /// Puts renames (full paths, each file once, no two to one name) into groups that depend on each other, in the
    /// order given, each with steps that never need a name before it is free. A chain starts from its free end; a cycle,
    /// and a change of capitals alone, goes through a temporary name in the same folder.
    /// </summary>
    public static IReadOnlyList<RenameGroup> Plan(IReadOnlyList<MovedItem> renames)
    {
        var bySource = new Dictionary<string, int>(PathResolver.Comparer);
        for (var i = 0; i < renames.Count; i++)
            bySource.Add(renames[i].From, i);
        var next = renames.Select(r => bySource.TryGetValue(r.To, out var j) ? j : -1).ToArray();
        var previous = Enumerable.Repeat(-1, renames.Count).ToArray();
        for (var i = 0; i < renames.Count; i++)
        {
            if (next[i] >= 0)
                previous[next[i]] = i;
        }

        var groups = new List<RenameGroup>();
        var placed = new bool[renames.Count];
        for (var i = 0; i < renames.Count; i++)
        {
            if (placed[i])
                continue;

            // Back to where the group starts: the start of a chain, or this one again in a cycle.
            var first = i;
            while (previous[first] >= 0 && previous[first] != i)
                first = previous[first];
            var cycle = previous[first] == i || next[i] == i;
            if (cycle)
                first = i;

            var members = new List<int>();
            for (var m = first; m >= 0 && !placed[m]; m = next[m])
            {
                placed[m] = true;
                members.Add(m);
            }

            var moves = new List<RenameMove>();
            if (cycle)
            {
                // The first gives its name up for a while; then each takes the name before it, the last first.
                var start = renames[members[0]];
                var temporary = Path.Combine(Path.GetDirectoryName(start.From) ?? string.Empty, $".rename_{Guid.NewGuid():N}");
                moves.Add(new RenameMove(start.From, start.From, temporary));
                for (var k = members.Count - 1; k >= 1; k--)
                    moves.Add(Step(renames[members[k]]));
                moves.Add(new RenameMove(start.From, temporary, start.To));
            }
            else
            {
                for (var k = members.Count - 1; k >= 0; k--)
                    moves.Add(Step(renames[members[k]]));
            }

            groups.Add(new RenameGroup(members.Select(m => renames[m]).ToList(), moves));
        }

        return groups;

        static RenameMove Step(MovedItem rename) => new(rename.From, rename.From, rename.To);
    }
}
