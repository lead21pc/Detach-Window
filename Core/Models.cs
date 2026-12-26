namespace FolderWorkspace.Core;

public enum WorkspaceLayoutKind
{
    AutoGrid,
    Horizontal,
    Vertical
}

public enum PaneViewMode
{
    Details,
    Icons
}

public enum SortField
{
    Name,
    ModifiedUtc,
    Type,
    Size
}

/// <summary>What shows through the window background.</summary>
public enum GlassKind
{
    Blur,
    Clear,
    Solid
}

public enum HotkeyKind
{
    SummonDirectory,
    SummonGroup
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
    public string Name { get; set; } = "Group";
    public List<Guid> MemberIds { get; set; } = new();
    public WorkspaceLayoutKind Layout { get; set; } = WorkspaceLayoutKind.AutoGrid;
    public WindowBounds GroupBounds { get; set; } = new(80, 60, 1280, 820);
    public List<double> ColumnRatios { get; set; } = new();
    public List<double> RowRatios { get; set; } = new();
}

public sealed class SavedGroupPreset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Preset";
    public WorkspaceLayoutKind Layout { get; set; } = WorkspaceLayoutKind.AutoGrid;
    public List<string> Directories { get; set; } = new();
    public List<double> ColumnRatios { get; set; } = new();
    public List<double> RowRatios { get; set; } = new();
}

public sealed class HotkeyBinding
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
    public HotkeyKind Kind { get; set; } = HotkeyKind.SummonDirectory;
    public string? TargetDirectory { get; set; }
    public Guid? TargetGroupPresetId { get; set; }
    public List<string> TargetDirectories { get; set; } = new();
    public WorkspaceLayoutKind GroupLayout { get; set; } = WorkspaceLayoutKind.AutoGrid;
}

public sealed class WorkspacePersistedState
{
    public string Theme { get; set; } = "System";
    public const double DefaultGlassOpacity = 0.6;

    public bool InterceptWinE { get; set; }
    public GlassKind Glass { get; set; } = GlassKind.Blur;
    public double GlassOpacity { get; set; } = DefaultGlassOpacity;
    public bool ShowHiddenFiles { get; set; } = OperatingSystem.IsWindows();
    public List<FolderWindowState> Windows { get; set; } = new();
    public List<FolderGroupState> ActiveGroups { get; set; } = new();
    public List<SavedGroupPreset> SavedPresets { get; set; } = new();
    public List<SavedMacro> Macros { get; set; } = new();

    /// <summary>Names of title bar buttons that the user does not want to see.</summary>
    public List<string> HiddenTools { get; set; } = new();
    public List<HotkeyBinding> Hotkeys { get; set; } = new();
}

public sealed record FileEntry(
    string FullPath,
    string Name,
    bool IsDirectory,
    long SizeBytes,
    DateTime ModifiedUtc,
    string TypeLabel,
    string Extension,
    bool IsHidden = false);
