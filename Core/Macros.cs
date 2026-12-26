namespace FolderWorkspace.Core;

/// <summary>
/// What the user arranged while recording. It holds the result, not the clicks, so playing it always ends the same way
/// whatever is open at that moment.
/// </summary>
public sealed class SavedMacro
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Macro";
    public List<MacroItem> Items { get; set; } = new();
}

/// <summary>One window of a macro: a single folder, or several bound together.</summary>
public sealed class MacroItem
{
    public List<string> Directories { get; set; } = new();
    public WorkspaceLayoutKind Layout { get; set; } = WorkspaceLayoutKind.AutoGrid;
    public List<double> ColumnRatios { get; set; } = new();
    public List<double> RowRatios { get; set; } = new();
    public WindowBounds Bounds { get; set; }
}

/// <summary>Notes how the workspace looks when recording starts, and later tells what the user changed.</summary>
public sealed class MacroRecorder(WorkspaceCoordinator coordinator)
{
    private readonly Dictionary<Guid, string> _before = Describe(coordinator).ToDictionary(w => w.Id, w => w.Signature);

    /// <summary>Every window that is new or different from when recording started, as it is now.</summary>
    public List<MacroItem> ChangedWindows() => Describe(coordinator)
        .Where(w => _before.GetValueOrDefault(w.Id) != w.Signature)
        .Select(w => w.Item)
        .ToList();

    public static string SuggestName(IReadOnlyList<MacroItem> items)
    {
        var names = items.SelectMany(i => i.Directories).Select(PathResolver.NameOf).ToList();
        return string.Join(" + ", names.Take(2)) + (names.Count > 2 ? $" +{names.Count - 2}" : string.Empty);
    }

    private static List<(Guid Id, MacroItem Item, string Signature)> Describe(WorkspaceCoordinator coordinator)
    {
        var windows = coordinator.ActiveGroups.Select(g => (g.Id, Item: new MacroItem
        {
            Directories = g.MemberIds.Select(id => coordinator.FindWindow(id)!.Directory).ToList(),
            Layout = g.Layout,
            ColumnRatios = g.ColumnRatios.ToList(),
            RowRatios = g.RowRatios.ToList(),
            Bounds = g.GroupBounds
        }));
        var folders = coordinator.Windows.Where(w => w.GroupId is null)
            .Select(w => (w.Id, Item: new MacroItem { Directories = [w.Directory], Bounds = w.DetachedBounds }));
        return windows.Concat(folders).Select(w => (w.Id, w.Item, Sign(w.Item))).ToList();
    }

    private static string Sign(MacroItem item) =>
        $"{string.Join('\n', item.Directories)}|{item.Layout}|{string.Join(' ', item.ColumnRatios)}|{string.Join(' ', item.RowRatios)}|{item.Bounds}";
}
