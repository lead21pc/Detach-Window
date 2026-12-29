namespace FoldCall.Core;

public enum PaneViewMode
{
    Details,
    Icons,
    /// <summary>Small icons and names only, down one column and on to the next, as the List view of Explorer.</summary>
    List
}

public enum SortField
{
    Name,
    ModifiedUtc,
    Type,
    Size,

    /// <summary>The folder a search found it in.</summary>
    Folder
}

/// <summary>What shows through the window background.</summary>
public enum GlassKind
{
    Blur,
    Clear,
    Solid
}

public readonly record struct WindowBounds(int X, int Y, int Width, int Height, bool IsMaximized = false)
{
    public bool IsValidSize => Width >= 200 && Height >= 160;
}

public sealed class FolderWindowState
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Directory { get; set; } = string.Empty;
    public WindowBounds DetachedBounds { get; set; } = new(120, 100, 900, 620);
    public Guid? GroupId { get; set; }
    public PaneViewMode ViewMode { get; set; } = PaneViewMode.Details;
    public SortField SortField { get; set; } = SortField.Name;
    public bool SortAscending { get; set; } = true;
}

public sealed class FolderGroupState
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Texts.Tr("Group");
    public List<Guid> MemberIds { get; set; } = new();

    /// <summary>One pane for every member, in the same order.</summary>
    public PaneLayout Shape { get; set; } = new();
    public WindowBounds GroupBounds { get; set; } = new(80, 60, 1280, 820);

    public FolderGroupState Clone() => new() { Id = Id, Name = Name, MemberIds = MemberIds.ToList(), Shape = Shape.Clone(), GroupBounds = GroupBounds };
}

public sealed class WorkspacePersistedState
{
    public string Theme { get; set; } = "System";

    /// <summary>Glass, Paper or Ink: see <see cref="LookStyle"/>.</summary>
    public string Style { get; set; } = LookStyle.Glass;

    /// <summary>The keys of FoldCall's windows that the user changed, written as Ctrl+L: see <see cref="KeyTable"/>.</summary>
    public Dictionary<string, List<string>> Keys { get; set; } = new();

    /// <summary>The code of the language file, such as "vi", or "en"; empty for that of Windows: see <see cref="Texts"/>.</summary>
    public string Language { get; set; } = "";

    public const double DefaultGlassOpacity = 0.6;

    public bool InterceptWinE { get; set; }
    public GlassKind Glass { get; set; } = GlassKind.Blur;
    public double GlassOpacity { get; set; } = DefaultGlassOpacity;
    public bool ShowHiddenFiles { get; set; } = OperatingSystem.IsWindows();

    /// <summary>Whether the next start opens the windows of this one again.</summary>
    public bool RememberWindows { get; set; } = true;

    /// <summary>Whether Open and Save dialogs of other programs get a strip with the folders of FoldCall.</summary>
    public bool HelpFileDialogs { get; set; } = true;
    public List<FolderWindowState> Windows { get; set; } = new();
    public List<FolderGroupState> ActiveGroups { get; set; } = new();

    /// <summary>The presets that are called, the latest last: see <see cref="WorkspaceCoordinator.TakeBack"/>.</summary>
    public List<CalledPreset> Calls { get; set; } = new();

    /// <summary>Where the folders that called presets use were before.</summary>
    public List<FolderHome> Homes { get; set; } = new();

    /// <summary>Groups that calls took folders from, to be bound again when those are free.</summary>
    public List<HomeGroup> HomeGroups { get; set; } = new();

    /// <summary>Calls saved before 0.4.2, which are only read: see <see cref="WorkspaceCoordinator.LetGo"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<OldCall>? Called { get; set; }

    /// <summary>Missing in the settings of versions before 0.3.</summary>
    public List<Preset>? Presets { get; set; }

    /// <summary>Names of title bar buttons that the user does not want to see.</summary>
    public List<string> HiddenTools { get; set; } = new();
}

public sealed record FileEntry(
    string FullPath,
    string Name,
    bool IsDirectory,
    long SizeBytes,
    DateTime ModifiedUtc,
    string TypeLabel,
    string Extension,
    bool IsHidden = false,
    string? Note = null,
    // Found by a search: the folder it is in, from the one searched; empty right in that one.
    string? Within = null);
