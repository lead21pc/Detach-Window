using static FoldCall.Core.Texts;
namespace FoldCall.Core;

/// <summary>Something the user did to files that Ctrl+Z can take back.</summary>
public abstract record UndoStep(string Description);

/// <summary>New items: a copy or a new folder. Taking it back puts them in the Recycle Bin.</summary>
public sealed record CreatedStep(IReadOnlyList<string> Paths, string Description) : UndoStep(Description);

/// <summary>Items moved from one place to another. Taking it back moves them home.</summary>
public sealed record MovedStep(IReadOnlyList<MovedItem> Items, string Description) : UndoStep(Description);

public sealed record MovedItem(string From, string To);

public sealed record RenamedStep(string From, string To, string Description) : UndoStep(Description);

/// <summary>Items sent to the Recycle Bin at a time. Taking it back restores them from there.</summary>
public sealed record DeletedStep(IReadOnlyList<string> Paths, DateTime AtUtc, string Description) : UndoStep(Description);

/// <summary>What the app did to files, newest last. One history for all windows, as in Explorer.</summary>
public sealed class UndoHistory
{
    public const int Limit = 50;

    private readonly List<UndoStep> _steps = [];

    public int Count => _steps.Count;

    public UndoStep? Latest => _steps.Count == 0 ? null : _steps[^1];

    public void Push(UndoStep? step)
    {
        if (step is null)
            return;
        _steps.Add(step);
        if (_steps.Count > Limit)
            _steps.RemoveAt(0);
    }

    public bool TryPop(out UndoStep step)
    {
        if (_steps.Count == 0)
        {
            step = null!;
            return false;
        }

        step = _steps[^1];
        _steps.RemoveAt(_steps.Count - 1);
        return true;
    }

    /// <summary>The names in a folder, taken before a copy or move so the change can be found afterwards.</summary>
    public static HashSet<string> NamesIn(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).Select(PathResolver.NameOf).ToHashSet(PathResolver.Comparer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>(PathResolver.Comparer);
        }
    }

    /// <summary>
    /// What a copy or move into <paramref name="target"/> changed, found by comparing the folder with how it was.
    /// Items that replaced others are left out: what they replaced cannot be brought back.
    /// </summary>
    public static UndoStep? ForTransfer(IReadOnlySet<string> namesBefore, IReadOnlyList<string> sources, string target, bool move)
    {
        var namesAfter = NamesIn(target);
        if (move)
        {
            var moved = sources
                .Where(source => !Path.Exists(source))
                .Select(source => new MovedItem(source, Path.Combine(target, PathResolver.NameOf(source))))
                .Where(item => Path.Exists(item.To) && !namesBefore.Contains(PathResolver.NameOf(item.To)))
                .ToList();
            return moved.Count == 0 ? null : new MovedStep(moved, Tr("Move of {0}", Items(moved.Count)));
        }

        var created = namesAfter.Where(name => !namesBefore.Contains(name)).Select(name => Path.Combine(target, name)).ToList();
        return created.Count == 0 ? null : new CreatedStep(created, Tr("Copy of {0}", Items(created.Count)));
    }

    public static string Items(int count) => count == 1 ? Tr("1 item") : Tr("{0} items", count);
}
