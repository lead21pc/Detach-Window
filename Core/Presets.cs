using static FoldCall.Core.Texts;
namespace FoldCall.Core;

/// <summary>
/// Folders that one press calls and the next press sends home. It holds how they shall end up, not the way there, so it
/// always ends the same way whatever is open at that moment.
/// </summary>
public sealed class Preset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Tr("Preset");
    public List<PresetItem> Items { get; set; } = new();
    public Shortcut? Key { get; set; }
    public bool OnTitleBar { get; set; } = true;

    /// <summary>The folder an Open or Save dialog goes to on this preset's key or button; null for the first one.</summary>
    public string? DialogFolder { get; set; }

    public IEnumerable<string> Directories => Items.SelectMany(i => i.Directories);

    /// <summary>
    /// Where an Open or Save dialog goes for this preset: the chosen folder while the preset still has it, else its first.
    /// A method, so it is not saved with the preset.
    /// </summary>
    public string? DialogTarget() =>
        DialogFolder is { } chosen && Directories.Contains(chosen, PathResolver.Comparer) ? chosen : Directories.FirstOrDefault();

    public static string SuggestName(IEnumerable<string> directories)
    {
        var names = directories.Select(PathResolver.NameOf).ToList();
        return string.Join(" + ", names.Take(2)) + (names.Count > 2 ? $" +{names.Count - 2}" : string.Empty);
    }
}

/// <summary>One window of a preset: a single folder, or several bound together.</summary>
public sealed class PresetItem
{
    public List<string> Directories { get; set; } = new();
    public PaneLayout Shape { get; set; } = new();

    /// <summary>Without a valid size the window comes wherever it is, or in the middle of the screen.</summary>
    public WindowBounds Bounds { get; set; }
}

/// <summary>
/// One call of a preset: where it put its folders. A folder used by several presets sits where the latest of them put it;
/// see <see cref="WorkspaceCoordinator.TakeBack"/>.
/// </summary>
public sealed class CalledPreset
{
    public Guid PresetId { get; set; }
    public List<CalledWindow> Windows { get; set; } = new();
}

/// <summary>A window as a call made it: a group of folders, or a single folder.</summary>
public sealed class CalledWindow
{
    /// <summary>The group, or the folder window.</summary>
    public Guid Id { get; set; }

    public List<Guid> Folders { get; set; } = new();
    public PaneLayout Shape { get; set; } = new();
    public WindowBounds Bounds { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>A preset that uses a folder, and the window it put the folder in.</summary>
public readonly record struct FolderUse(Guid PresetId, CalledWindow Item);

/// <summary>
/// Where a folder was before a preset first used it. It is kept while any preset uses the folder, and dropped when the folder
/// is home again or when the user binds or detaches it.
/// </summary>
public sealed class FolderHome
{
    public Guid Folder { get; set; }
    public WindowBounds Bounds { get; set; }

    /// <summary>Not open before: sending home closes it.</summary>
    public bool Opened { get; set; }

    public bool Minimised { get; set; }
}

/// <summary>A group that a call took folders from. It is bound again, as it was, once none of its folders is used.</summary>
public sealed class HomeGroup
{
    public FolderGroupState Group { get; set; } = new();
    public bool Minimised { get; set; }
}

/// <summary>A call saved by a version before 0.4.2: it lacks what is needed to send it home exactly.</summary>
public sealed class OldCall
{
    public Guid PresetId { get; set; }
}

/// <summary>What sending home did: which windows to minimise again, and whether anything moved, opened or closed.</summary>
public sealed record SentHome(IReadOnlyList<Guid> Minimise, bool Changed);

/// <summary>Notes how the workspace looks, and later tells what has changed since.</summary>
public sealed class WorkspaceSnapshot(WorkspaceCoordinator coordinator, Func<Guid, bool>? isMinimised = null)
{
    private readonly Dictionary<Guid, (WindowBounds Bounds, Guid? Group)> _places =
        coordinator.Windows.ToDictionary(w => w.Id, w => (w.DetachedBounds, w.GroupId));
    private readonly Dictionary<Guid, FolderGroupState> _groups = coordinator.ActiveGroups.ToDictionary(g => g.Id, g => g.Clone());
    private readonly HashSet<Guid> _minimised = coordinator.Windows.Select(w => w.GroupId ?? w.Id).Distinct().Where(id => isMinimised?.Invoke(id) == true).ToHashSet();
    private readonly Dictionary<Guid, string> _looks = Describe(coordinator).ToDictionary(w => w.Id, w => w.Look);

    public bool Had(Guid folder) => _places.ContainsKey(folder);
    public WindowBounds? BoundsOf(Guid folder) => _places.TryGetValue(folder, out var place) ? place.Bounds : null;
    public FolderGroupState? GroupOf(Guid folder) => _places.TryGetValue(folder, out var place) && place.Group is { } id ? _groups.GetValueOrDefault(id) : null;
    public bool WasMinimised(Guid windowOrGroup) => _minimised.Contains(windowOrGroup);

    /// <summary>Every window that is new or looks different, as it is now.</summary>
    public List<(Guid Id, PresetItem Item)> ChangedWindows() => Describe(coordinator)
        .Where(w => _looks.GetValueOrDefault(w.Id) != w.Look)
        .Select(w => (w.Id, w.Item))
        .ToList();

    /// <summary>All of it in one text, to tell whether anything changed.</summary>
    public static string Look(WorkspaceCoordinator coordinator) =>
        string.Join("\n", Describe(coordinator).Select(w => $"{w.Id}|{w.Look}").Order(StringComparer.Ordinal));

    private static List<(Guid Id, PresetItem Item, string Look)> Describe(WorkspaceCoordinator coordinator)
    {
        var groups = coordinator.ActiveGroups.Select(g => (g.Id, Item: new PresetItem
        {
            Directories = g.MemberIds.Select(id => coordinator.FindWindow(id)!.Directory).ToList(),
            Shape = g.Shape.Clone(),
            Bounds = g.GroupBounds
        }));
        var folders = coordinator.Windows.Where(w => w.GroupId is null)
            .Select(w => (w.Id, Item: new PresetItem { Directories = [w.Directory], Bounds = w.DetachedBounds }));
        return groups.Concat(folders)
            .Select(w => (w.Id, w.Item, $"{string.Join('\n', w.Item.Directories)}|{w.Item.Shape}|{w.Item.Bounds}"))
            .ToList();
    }
}
