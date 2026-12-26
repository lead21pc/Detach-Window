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

    private const int FileAttempts = 6;
    private const int FileRetryDelayMs = 100;

    private static readonly object UnpreservedSync = new();
    private static readonly HashSet<string> UnpreservedPaths = new(PathResolver.Comparer);

    /// <summary>
    /// Optional data folder that replaces the user's own. An instance started with it is fully separate, which lets the
    /// UI tests run next to the real app without touching its presets or hotkeys.
    /// </summary>
    public const string DataDirectoryVariable = "FOLDERWORKSPACE_DATA_DIR";

    public static string? DataDirectoryOverride =>
        Environment.GetEnvironmentVariable(DataDirectoryVariable) is { } dir && !string.IsNullOrWhiteSpace(dir) ? dir : null;

    public static string DefaultStatePath => Path.Combine(
        DataDirectoryOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FolderWorkspace"),
        "state.json");

    public static WorkspacePersistedState Load(string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        if (!File.Exists(path))
            return new WorkspacePersistedState();

        try
        {
            var json = ReadAllTextWithRetry(path);
            var loaded = JsonSerializer.Deserialize<WorkspacePersistedState>(json, JsonOptions);
            return Sanitize(loaded);
        }
        catch
        {
            // The caller continues with an empty state and saves it right away, so the unreadable file
            // (which may still hold every preset and hotkey) must be set aside first.
            if (!TryPreserveUnreadableFile(path))
            {
                lock (UnpreservedSync)
                    UnpreservedPaths.Add(Path.GetFullPath(path));
            }
            return new WorkspacePersistedState();
        }
    }

    public static void Save(WorkspacePersistedState state, string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        EnsureUnreadableFilePreserved(path);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(state, JsonOptions);
        try
        {
            File.WriteAllText(tempPath, json);
            ReplaceWithRetry(tempPath, path);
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

    private static List<SavedMacro> SanitizeMacros(List<SavedMacro> macros)
    {
        foreach (var macro in macros.Where(m => m is not null))
        {
            macro.Name = string.IsNullOrWhiteSpace(macro.Name) ? "Macro" : macro.Name.Trim();
            macro.Items = (macro.Items ?? new()).Where(i => i?.Directories is not null).ToList();
            foreach (var item in macro.Items)
            {
                item.Directories = item.Directories
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Select(WorkspaceCoordinator.NormalizeDirectory)
                    .Distinct(PathResolver.Comparer)
                    .ToList();
                item.ColumnRatios ??= new();
                item.RowRatios ??= new();
            }

            macro.Items.RemoveAll(i => i.Directories.Count == 0);
        }

        return macros.Where(m => m is { Items.Count: > 0 }).DistinctBy(m => m.Id).ToList();
    }

    private static string ReadAllTextWithRetry(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < FileAttempts)
            {
                // Antivirus, backup or sync tools can hold the file for a moment.
                Thread.Sleep(FileRetryDelayMs);
            }
        }
    }

    private static void ReplaceWithRetry(string source, string target)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(source, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < FileAttempts)
            {
                // Windows reports "access denied" while another program has the target open.
                Thread.Sleep(FileRetryDelayMs);
            }
        }
    }

    private static bool TryPreserveUnreadableFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Move(path, $"{path}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureUnreadableFilePreserved(string path)
    {
        var fullPath = Path.GetFullPath(path);
        lock (UnpreservedSync)
        {
            if (!UnpreservedPaths.Contains(fullPath))
                return;

            if (!TryPreserveUnreadableFile(fullPath))
                throw new IOException($"'{fullPath}' could not be read or backed up, so it was not overwritten.");

            UnpreservedPaths.Remove(fullPath);
        }
    }

    private static WorkspacePersistedState Sanitize(WorkspacePersistedState? state)
    {
        if (state is null)
            return new WorkspacePersistedState();

        state.Theme = state.Theme is "Light" or "Dark" ? state.Theme : "System";
        if (!Enum.IsDefined(state.Glass))
            state.Glass = GlassKind.Blur;
        if (state.GlassOpacity is not (>= 0 and <= 1))
            state.GlassOpacity = WorkspacePersistedState.DefaultGlassOpacity;
        state.Windows ??= new();
        state.ActiveGroups ??= new();
        state.SavedPresets ??= new();
        state.Macros = SanitizeMacros(state.Macros ?? new());
        state.HiddenTools ??= new();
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
                    .Distinct(PathResolver.Comparer)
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
