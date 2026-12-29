using System.Text.Json;
using System.Text.Json.Serialization;
using static FoldCall.Core.Texts;

namespace FoldCall.Core;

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

    // Files that are there but could not be read at all, as when another program holds them or a right is missing.
    // They may hold every preset and key, so nothing is saved over them until they have been read.
    private static readonly HashSet<string> UnreadPaths = new(PathResolver.Comparer);

    /// <summary>
    /// Optional data folder that replaces the user's own. An instance started with it is fully separate, which lets the
    /// UI tests run next to the real app without touching its presets or hotkeys.
    /// </summary>
    public const string DataDirectoryVariable = "FOLDCALL_DATA_DIR";

    public static string? DataDirectoryOverride =>
        Environment.GetEnvironmentVariable(DataDirectoryVariable) is { } dir && !string.IsNullOrWhiteSpace(dir) ? dir : PortableDirectory();

    /// <summary>Where the files of the styles are, beside state.json.</summary>
    public static string StylesDirectory => Path.Combine(Path.GetDirectoryName(DefaultStatePath)!, "styles");

    /// <summary>Where the files of the languages are, beside state.json.</summary>
    public static string LanguagesDirectory => Path.Combine(Path.GetDirectoryName(DefaultStatePath)!, "languages");

    /// <summary>The name of the file that, next to the app, makes it keep everything beside itself, as on a USB stick.</summary>
    public const string PortableMarker = "portable";

    /// <summary>
    /// The "data" folder next to the app when a file named <see cref="PortableMarker"/> (with or without an extension
    /// such as .txt) is there too, as Notepad++ does with its own file. Then nothing is written to the user's profile.
    /// </summary>
    public static string? PortableDirectory(string? appDirectory = null)
    {
        appDirectory ??= AppContext.BaseDirectory;
        try
        {
            return Directory.EnumerateFiles(appDirectory, PortableMarker + "*")
                .Any(f => Path.GetFileNameWithoutExtension(f).Equals(PortableMarker, StringComparison.OrdinalIgnoreCase))
                ? Path.Combine(appDirectory, "data")
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public static string DefaultStatePath => Path.Combine(
        DataDirectoryOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FoldCall"),
        "state.json");

    /// <summary>
    /// Until version 0.3 the app was called FolderWorkspace. Copies the settings it left, once, and leaves the originals alone.
    /// </summary>
    /// <returns>True if the user comes from that version.</returns>
    public static bool TakeOverOldSettings(string? newPath = null, string? oldPath = null)
    {
        // A separate data folder has nothing to do with the user's own settings.
        if (newPath is null && DataDirectoryOverride is not null)
            return false;

        newPath ??= DefaultStatePath;
        oldPath ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FolderWorkspace", "state.json");
        if (File.Exists(newPath) || !File.Exists(oldPath))
            return false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            File.Copy(oldPath, newPath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static WorkspacePersistedState Load(string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        var fullPath = Path.GetFullPath(path);
        string json;
        try
        {
            json = ReadAllTextWithRetry(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Never saved: the first start.
            return new WorkspacePersistedState { Presets = new() };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // There, but not readable now. Not broken as far as anybody knows, so it is neither set aside nor saved over.
            lock (UnpreservedSync)
                UnreadPaths.Add(fullPath);
            return new WorkspacePersistedState { Presets = new() };
        }

        lock (UnpreservedSync)
            UnreadPaths.Remove(fullPath);

        try
        {
            var loaded = JsonSerializer.Deserialize<WorkspacePersistedState>(json, JsonOptions) ?? new();
            loaded.Presets ??= OldSettings.ReadPresets(json, JsonOptions);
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
            return new WorkspacePersistedState { Presets = new() };
        }
    }

    public static void Save(WorkspacePersistedState state, string? filePath = null)
    {
        var path = string.IsNullOrWhiteSpace(filePath) ? DefaultStatePath : filePath;
        var dir = Path.GetDirectoryName(path);
        EnsureReadBeforeSavedOver(path);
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

    internal static List<string> CleanDirectories(IEnumerable<string>? directories) => (directories ?? [])
        .Where(d => !string.IsNullOrWhiteSpace(d))
        .Select(WorkspaceCoordinator.NormalizeDirectory)
        .Distinct(PathResolver.Comparer)
        .ToList();

    internal static List<PresetItem> CleanItems(IEnumerable<PresetItem?>? items)
    {
        var clean = (items ?? []).OfType<PresetItem>().ToList();
        foreach (var item in clean)
        {
            item.Directories = CleanDirectories(item.Directories);
            item.Shape = PaneLayout.For(item.Directories.Count, item.Shape);
        }

        clean.RemoveAll(i => i.Directories.Count == 0);
        return clean;
    }

    private static List<Preset> SanitizePresets(List<Preset> presets)
    {
        foreach (var preset in presets.Where(p => p is not null))
        {
            preset.Name = string.IsNullOrWhiteSpace(preset.Name) ? "Preset" : preset.Name.Trim();
            preset.Items = CleanItems(preset.Items);
            if (preset.Key is { VirtualKey: 0 })
                preset.Key = null;
        }

        return presets.Where(p => p is { Items.Count: > 0 }).DistinctBy(p => p.Id).ToList();
    }

    private static string ReadAllTextWithRetry(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not (FileNotFoundException or DirectoryNotFoundException) && attempt < FileAttempts)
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

    /// <summary>
    /// Refuses to save over a state file that was there at the start but could not be read: what this app holds then is
    /// not what the file holds. Holds for every save, the one at exit too, until a load reads the file.
    /// </summary>
    private static void EnsureReadBeforeSavedOver(string path)
    {
        var fullPath = Path.GetFullPath(path);
        lock (UnpreservedSync)
        {
            if (UnreadPaths.Contains(fullPath))
                throw new IOException(Tr("'{0}' could not be read when FoldCall started, so its windows, presets and keys were not loaded. It is kept as it is and nothing is saved over it. Start FoldCall again to load it.", fullPath));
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
                throw new IOException(Tr("'{0}' could not be read or backed up, so it was not overwritten.", fullPath));

            UnpreservedPaths.Remove(fullPath);
        }
    }

    private static WorkspacePersistedState Sanitize(WorkspacePersistedState state)
    {
        state.Theme = state.Theme is "Light" or "Dark" ? state.Theme : "System";
        if (!Enum.IsDefined(state.Glass))
            state.Glass = GlassKind.Blur;
        if (state.GlassOpacity is not (>= 0 and <= 1))
            state.GlassOpacity = WorkspacePersistedState.DefaultGlassOpacity;
        state.Windows ??= new();
        state.ActiveGroups ??= new();
        state.Presets = SanitizePresets(state.Presets ?? new());
        state.HiddenTools ??= new();
        state.Called = state.Called?.Where(c => c is not null).ToList();
        state.Calls = (state.Calls ?? new()).Where(c => c?.Windows is not null).ToList();
        foreach (var call in state.Calls)
            call.Windows.RemoveAll(w => w?.Folders is null);
        foreach (var window in state.Calls.SelectMany(c => c.Windows))
        {
            window.Shape = PaneLayout.For(window.Folders.Count, window.Shape);
            window.Name ??= "";
        }

        state.Homes = (state.Homes ?? new()).Where(h => h is not null).ToList();
        state.HomeGroups = (state.HomeGroups ?? new()).Where(h => h?.Group?.MemberIds is not null).ToList();
        foreach (var home in state.HomeGroups)
            home.Group.Shape = PaneLayout.For(home.Group.MemberIds.Count, home.Group.Shape);

        var validWindows = state.Windows
            .Where(w => w is not null && w.Id != Guid.Empty && !string.IsNullOrWhiteSpace(w.Directory))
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
            group.Shape = PaneLayout.For(distinctMembers.Count, group.Shape);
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
        return state;
    }
}
