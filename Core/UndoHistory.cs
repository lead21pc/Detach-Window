using static FoldCall.Core.Texts;
namespace FoldCall.Core;

/// <summary>Something the user did to files that Ctrl+Z can take back.</summary>
public abstract record UndoStep(string Description);

/// <summary>New items: a copy or a new folder. Taking it back puts them in the Recycle Bin.</summary>
public sealed record CreatedStep(IReadOnlyList<string> Paths, string Description) : UndoStep(Description);

/// <summary>Items moved from one place to another. Taking it back moves them home.</summary>
public sealed record MovedStep(IReadOnlyList<MovedItem> Items, string Description) : UndoStep(Description);

public sealed record MovedItem(string From, string To);

/// <summary>
/// One item that a copy or move took to <paramref name="To"/>, as the operation itself reported it. <paramref name="Merged"/>:
/// a folder that went into a folder of its name that was there, which is not new and is never taken back.
/// </summary>
public sealed record TransferredItem(string From, string To, bool Merged = false);

/// <summary>Why a source of a copy or move did not arrive, as far as the system tells it.</summary>
public enum MissedReason
{
    /// <summary>It is no longer where it was.</summary>
    Gone,
    /// <summary>The user chose to skip it.</summary>
    Skipped,
    /// <summary>The work was stopped before it came to this one.</summary>
    Stopped,
    /// <summary>The system refused it; <see cref="MissedItem.Code"/> says how, where it is known.</summary>
    Failed,
}

/// <summary>A source of a copy or move that did not arrive, and why.</summary>
public sealed record MissedItem(string From, MissedReason Reason, int Code = 0);

public sealed record RenamedStep(string From, string To, string Description) : UndoStep(Description);

/// <summary>
/// Items moved into a folder made for them. Taking it back moves them home and removes the folder only while it is empty,
/// so nothing that another program put there meanwhile is ever lost.
/// </summary>
public sealed record IntoNewFolderStep(string Folder, IReadOnlyList<MovedItem> Items, string Description) : UndoStep(Description);

/// <summary>
/// The files that a batch rename really moved, each from its old path to where it is now. Taking it back renames them
/// all again, in groups as the batch did.
/// </summary>
public sealed record RenamedManyStep(IReadOnlyList<MovedItem> Items, string Description) : UndoStep(Description);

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
    public static HashSet<string> NamesIn(string directory) => TryNamesIn(directory) ?? new HashSet<string>(PathResolver.Comparer);

    /// <summary>The names in a folder, or null when it cannot be read: then nothing is known about what was there.</summary>
    public static HashSet<string>? TryNamesIn(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).Select(PathResolver.NameOf).ToHashSet(PathResolver.Comparer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// What a copy or move can take back: exactly the items the operation reported, never something another program put
    /// into the folder meanwhile. Items that replaced others, or folders merged into one that was there, are left out:
    /// what was there before cannot be brought back. <paramref name="namesBefore"/> is the target folder before; null
    /// when it could not be read, and then nothing is taken back, as nothing shows what was there already.
    /// </summary>
    public static UndoStep? ForTransfer(IReadOnlySet<string>? namesBefore, IReadOnlyList<TransferredItem> done, bool move)
    {
        if (namesBefore is null)
            return null;
        var mine = done
            .Where(item => !item.Merged && Path.Exists(item.To) && !namesBefore.Contains(PathResolver.NameOf(item.To)))
            .DistinctBy(item => item.To, PathResolver.Comparer)
            .ToList();
        if (move)
        {
            var moved = mine.Where(item => !Path.Exists(item.From)).Select(item => new MovedItem(item.From, item.To)).ToList();
            return moved.Count == 0 ? null : new MovedStep(moved, Tr("Move of {0}", Items(moved.Count)));
        }

        return mine.Count == 0 ? null : new CreatedStep(mine.Select(item => item.To).ToList(), Tr("Copy of {0}", Items(mine.Count)));
    }

    public static string Items(int count) => count == 1 ? Tr("1 item") : Tr("{0} items", count);
}
