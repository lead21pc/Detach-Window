using System.Text.Json;
using System.Text.Json.Serialization;

namespace FolderWorkspace.Core;

public static class WorkspaceStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultStatePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FolderWorkspace",
        "state.json");

    public static WorkspacePersistedState Load(string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        if (!File.Exists(path))
            return new WorkspacePersistedState();

        try
        {
            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<WorkspacePersistedState>(json, JsonOptions);
            return Sanitize(loaded);
        }
        catch
        {
            return new WorkspacePersistedState();
        }
    }

    public static void Save(WorkspacePersistedState state, string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(state, JsonOptions);
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
            }
            throw;
        }
    }

    private static WorkspacePersistedState Sanitize(WorkspacePersistedState? state)
    {
        if (state is null)
            return new WorkspacePersistedState();

        state.Theme = state.Theme is "Light" or "Dark" ? state.Theme : "System";
        state.Windows ??= new();
        state.ActiveGroups ??= new();
        state.SavedPresets ??= new();
        state.Hotkeys ??= new();

        var validWindows = state.Windows
            .Where(w => w is not null && w.Id != Guid.Empty)
            .GroupBy(w => w.Id)
            .Select(g => g.First())
            .ToList();

        var windowById = validWindows.ToDictionary(w => w.Id);
        var validGroups = new List<FolderGroupState>();
        var claimedMembers = new HashSet<Guid>();

        foreach (var group in state.ActiveGroups)
        {
            if (group is null || group.Id == Guid.Empty)
                continue;

            var distinctMembers = group.MemberIds?
                .Where(id => windowById.ContainsKey(id) && claimedMembers.Add(id))
                .Distinct()
                .ToList() ?? new();

            if (distinctMembers.Count < 2)
            {
                foreach (var id in distinctMembers)
                    claimedMembers.Remove(id);
                continue;
            }

            group.MemberIds = distinctMembers;
            group.ColumnRatios ??= new();
            group.RowRatios ??= new();
            if (!group.GroupBounds.IsValidSize)
                group.GroupBounds = new WindowBounds(80, 60, 1280, 820);

            validGroups.Add(group);
        }

        foreach (var w in validWindows)
        {
            if (!w.DetachedBounds.IsValidSize)
                w.DetachedBounds = new WindowBounds(120, 100, 900, 620);

            var owningGroup = validGroups.FirstOrDefault(g => g.MemberIds.Contains(w.Id));
            w.GroupId = owningGroup?.Id;
        }

        state.Windows = validWindows;
        state.ActiveGroups = validGroups;
        state.SavedPresets = state.SavedPresets
            .Where(p => p is not null && p.Directories is not null)
            .Select(p =>
            {
                p.Directories = p.Directories
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Select(WorkspaceCoordinator.NormalizeDirectory)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                p.ColumnRatios ??= new();
                p.RowRatios ??= new();
                return p;
            })
            .Where(p => p.Directories.Count >= 2)
            .ToList();
        state.Hotkeys = state.Hotkeys.Where(h => h is not null && h.VirtualKey != 0).ToList();
        return state;
    }
}
