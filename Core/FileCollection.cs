using static FoldCall.Core.Texts;

namespace FoldCall.Core;

/// <summary>A file of the collection, and why it is still there after a copy, if it is.</summary>
public sealed record CollectedFile(string Path, string? Problem = null);

/// <summary>What became of one file of the collection in a copy: where it arrived, or why it did not.</summary>
public sealed record CollectedOutcome(string From, string? To, MissedReason? Reason = null, int Code = 0)
{
    public bool Arrived => To is not null;

    /// <summary>Why it did not arrive, as the user reads it.</summary>
    public string? Problem => Reason switch
    {
        null => null,
        MissedReason.Gone => Tr("It is no longer there."),
        MissedReason.Skipped => Tr("You skipped it."),
        MissedReason.Stopped => Tr("The copy was stopped before it."),
        _ => Code == 0 ? Tr("It could not be copied.") : Tr("It could not be copied (0x{0:X8}).", Code),
    };
}

/// <summary>
/// Files gathered from many folders, a few at a time, to be copied into one folder at once. Files only, each once, in the
/// order they were added. It lives for the run of the app, for all its windows, and is never saved. A copy takes out what
/// arrived and keeps what did not, with why, so that copying again tries only what is missing.
/// </summary>
public sealed class FileCollection
{
    private readonly List<CollectedFile> _files = [];

    public IReadOnlyList<CollectedFile> Files => _files;

    public int Count => _files.Count;

    /// <summary>Raised on the thread that changed it, whenever a file comes or goes.</summary>
    public event Action? Changed;

    /// <summary>Adds the files that are not in it yet, in the order given; returns how many were new.</summary>
    public int Add(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || Contains(path))
                continue;
            _files.Add(new CollectedFile(path));
            added++;
        }

        if (added > 0)
            Changed?.Invoke();
        return added;
    }

    public bool Contains(string path) => _files.Any(f => PathResolver.Comparer.Equals(f.Path, path));

    /// <summary>Takes a file out of the collection only; the file itself stays where it is.</summary>
    public bool Remove(string path)
    {
        if (_files.RemoveAll(f => PathResolver.Comparer.Equals(f.Path, path)) == 0)
            return false;
        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        if (_files.Count == 0)
            return;
        _files.Clear();
        Changed?.Invoke();
    }

    /// <summary>After a copy: each file that arrived leaves, each that did not stays with its reason. Others stay as they are.</summary>
    public void Settle(IReadOnlyList<CollectedOutcome> outcomes)
    {
        var changed = false;
        foreach (var outcome in outcomes)
        {
            var index = _files.FindIndex(f => PathResolver.Comparer.Equals(f.Path, outcome.From));
            if (index < 0)
                continue;
            if (outcome.Arrived)
                _files.RemoveAt(index);
            else
                _files[index] = _files[index] with { Problem = outcome.Problem };
            changed = true;
        }

        if (changed)
            Changed?.Invoke();
    }
}
