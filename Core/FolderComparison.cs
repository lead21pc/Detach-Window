using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>
/// What two folders have and lack, by name, with the size and the date of the files that both have. It only reads what
/// the panes list, and never says that two files are the same: that would take reading them.
/// </summary>
public sealed record FolderComparison(
    IReadOnlyList<FileEntry> OnlyHere,
    IReadOnlyList<FileEntry> OnlyThere,
    IReadOnlyList<FileEntry> Different,
    int Alike)
{
    /// <summary>FAT and many network drives keep the time of a file to two seconds.</summary>
    public static readonly TimeSpan DateTolerance = TimeSpan.FromSeconds(2);

    public static FolderComparison Of(IEnumerable<FileEntry> here, IEnumerable<FileEntry> there)
    {
        var theirs = new Dictionary<string, FileEntry>(PathResolver.Comparer);
        foreach (var entry in there)
            theirs.TryAdd(entry.Name, entry);

        var onlyHere = new List<FileEntry>();
        var different = new List<FileEntry>();
        var alike = 0;
        foreach (var entry in here)
        {
            if (!theirs.Remove(entry.Name, out var other))
                onlyHere.Add(entry);
            else if (Differs(entry, other))
                different.Add(entry);
            else
                alike++;
        }

        return new FolderComparison(onlyHere, theirs.Values.ToList(), different, alike);
    }

    /// <summary>A folder is compared by its name only: its size and date say nothing about what is in it.</summary>
    private static bool Differs(FileEntry a, FileEntry b) =>
        a.IsDirectory != b.IsDirectory ||
        (!a.IsDirectory && (a.SizeBytes != b.SizeBytes || (a.ModifiedUtc - b.ModifiedUtc).Duration() > DateTolerance));

    /// <summary>One line for the status, from the side of the pane that asked.</summary>
    public string Describe(int pane, string folder)
    {
        var text = Tr("Compared with pane {0} ({1}): {2} only here, {3} only there, {4} with another size or date, {5} with the same name, size and date.",
            pane, folder, OnlyHere.Count, OnlyThere.Count, Different.Count, Alike);
        if (Different.Count > 0)
            text += " " + Tr("Not alike: {0}.", Names(Different));
        if (OnlyHere.Count + OnlyThere.Count > 0)
            text += " " + Tr("What only one side has is selected there.");
        return text;
    }

    private static string Names(IReadOnlyList<FileEntry> entries) =>
        string.Join(", ", entries.Take(3).Select(e => e.Name)) + (entries.Count > 3 ? $", +{entries.Count - 3}" : "");
}
