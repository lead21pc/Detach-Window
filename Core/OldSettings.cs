using System.Text.Json;

namespace FolderWorkspace.Core;

/// <summary>
/// Turns the saved groups, macros and hotkeys of versions before 0.3 into presets. Those versions knew three layouts, all of
/// them a grid whose bars went through the whole window.
/// </summary>
internal sealed class OldSettings
{
    public List<OldPreset?>? SavedPresets { get; set; }
    public List<OldMacro?>? Macros { get; set; }
    public List<OldHotkey?>? Hotkeys { get; set; }

    internal enum OldLayout
    {
        AutoGrid,
        Horizontal,
        Vertical
    }

    internal class OldItem
    {
        public List<string>? Directories { get; set; }
        public OldLayout Layout { get; set; }
        public List<double>? ColumnRatios { get; set; }
        public List<double>? RowRatios { get; set; }
        public WindowBounds Bounds { get; set; }

        public PresetItem ToItem() => new() { Directories = Directories ?? new(), Shape = Grid(Directories?.Count ?? 0, Layout, ColumnRatios, RowRatios), Bounds = Bounds };
    }

    internal sealed class OldPreset : OldItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string? Name { get; set; }
    }

    internal sealed class OldMacro
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string? Name { get; set; }
        public List<OldItem?>? Items { get; set; }
    }

    internal sealed class OldHotkey
    {
        public string? Name { get; set; }
        public uint Modifiers { get; set; }
        public uint VirtualKey { get; set; }
        public string? TargetDirectory { get; set; }
        public List<string>? TargetDirectories { get; set; }
        public OldLayout GroupLayout { get; set; }
    }

    public static List<Preset> ReadPresets(string json, JsonSerializerOptions options)
    {
        var old = JsonSerializer.Deserialize<OldSettings>(json, options) ?? new();
        var presets = new List<Preset>();
        // A saved group needed two different folders.
        presets.AddRange((old.SavedPresets ?? []).OfType<OldPreset>()
            .Where(p => WorkspaceStorage.CleanDirectories(p.Directories).Count > 1)
            .Select(p => new Preset { Id = p.Id, Name = p.Name ?? "", Items = [p.ToItem()] }));
        presets.AddRange((old.Macros ?? []).OfType<OldMacro>()
            .Select(m => new Preset { Id = m.Id, Name = m.Name ?? "", Items = (m.Items ?? []).OfType<OldItem>().Select(i => i.ToItem()).ToList() }));

        foreach (var hotkey in (old.Hotkeys ?? []).OfType<OldHotkey>().Where(h => h.VirtualKey != 0))
        {
            var directories = hotkey.TargetDirectories is { Count: > 1 } several ? several : hotkey.TargetDirectory is { } one ? [one] : [];
            var key = new Shortcut(hotkey.Modifiers, hotkey.VirtualKey);
            var clean = WorkspaceStorage.CleanDirectories(directories).ToHashSet(PathResolver.Comparer);
            var same = presets.Find(p => p.Key is null && p.Items is [var only] && clean.SetEquals(WorkspaceStorage.CleanDirectories(only.Directories)));
            if (same is not null)
                same.Key = key;
            else
                // Hotkeys were not on the title bar until now, so do not fill it without asking.
                presets.Add(new Preset
                {
                    Name = hotkey.Name ?? "",
                    Items = [new PresetItem { Directories = directories, Shape = Grid(directories.Count, hotkey.GroupLayout, null, null) }],
                    Key = key,
                    OnTitleBar = false
                });
        }

        return presets;
    }

    private static PaneLayout Grid(int count, OldLayout layout, List<double>? columnSizes, List<double>? rowSizes)
    {
        if (count < 2)
            return new();

        var columns = layout switch
        {
            OldLayout.Horizontal => count,
            OldLayout.Vertical => 1,
            _ => Math.Max(2, (int)Math.Ceiling(Math.Sqrt(count)))
        };
        double SizeAt(List<double>? sizes, int index) => sizes is not null && index < sizes.Count ? sizes[index] : 1;
        var rows = Enumerable.Range(0, count).Chunk(columns).Select((row, r) =>
        {
            var part = new PaneLayout { Split = SplitKind.Columns, Size = SizeAt(rowSizes, r) };
            part.Parts.AddRange(row.Select((_, c) => new PaneLayout { Size = SizeAt(columnSizes, c) }));
            return part;
        });
        return PaneLayout.Divide(SplitKind.Rows, rows);
    }
}
