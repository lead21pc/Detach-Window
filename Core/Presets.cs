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

    public IEnumerable<string> Directories => Items.SelectMany(i => i.Directories);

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

/// <summary>What calling a preset changed, which is what sending it home takes back.</summary>
public sealed class CalledPreset
{
    public Guid PresetId { get; set; }

    /// <summary>The folder windows and groups that it called.</summary>
    public List<Guid> Windows { get; set; } = new();

    /// <summary>Folders that were not open before.</summary>
    public List<Guid> Opened { get; set; } = new();

    /// <summary>Where the folders were that were open before.</summary>
    public Dictionary<Guid, WindowBounds> Homes { get; set; } = new();

    /// <summary>Groups that had to give folders away.</summary>
    public List<FolderGroupState> Groups { get; set; } = new();

    /// <summary>Folder windows that were minimised.</summary>
    public List<Guid> Minimised { get; set; } = new();
}

/// <summary>Notes how the workspace looks, and later tells what has changed since.</summary>
public sealed class WorkspaceSnapshot(WorkspaceCoordinator coordinator)
{
    private readonly Dictionary<Guid, WindowBounds> _places = coordinator.Windows.ToDictionary(w => w.Id, w => w.DetachedBounds);
    private readonly List<FolderGroupState> _groups = coordinator.ActiveGroups.Select(g => g.Clone()).ToList();
    private readonly Dictionary<Guid, string> _looks = Describe(coordinator).ToDictionary(w => w.Id, w => w.Look);

    /// <summary>Every window that is new or looks different, as it is now.</summary>
    public List<(Guid Id, PresetItem Item)> ChangedWindows() => Describe(coordinator)
        .Where(w => _looks.GetValueOrDefault(w.Id) != w.Look)
        .Select(w => (w.Id, w.Item))
        .ToList();

    /// <summary>What has to be undone to send these windows back to how they were.</summary>
    public CalledPreset WayBack(Guid presetId, IEnumerable<Guid> shown)
    {
        var windows = shown.Where(id => coordinator.FindGroup(id) is not null || coordinator.FindWindow(id) is not null).Distinct().ToList();
        var folders = windows.SelectMany(coordinator.FoldersIn).ToList();
        return new CalledPreset
        {
            PresetId = presetId,
            Windows = windows,
            Opened = folders.Where(id => !_places.ContainsKey(id)).ToList(),
            Homes = folders.Where(_places.ContainsKey).ToDictionary(id => id, id => _places[id]),
            // Folders that were already bound to each other and nothing else are at home when they are apart.
            Groups = _groups
                .Where(g => g.MemberIds.Exists(folders.Contains) && !windows.Exists(id => coordinator.FoldersIn(id).ToHashSet().SetEquals(g.MemberIds)))
                .ToList()
        };
    }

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
