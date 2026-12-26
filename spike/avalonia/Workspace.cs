using Avalonia.Controls;
using FolderWorkspace.Core;

namespace FolderWorkspace.Spike;

/// <summary>Connects the unchanged Core rules (who belongs to which group, where home is) to Avalonia windows.</summary>
internal sealed class Workspace
{
    private readonly WorkspaceCoordinator _core = new();
    private readonly Dictionary<Guid, FolderWindow> _folders = new();
    private readonly Dictionary<Guid, GroupWindow> _groups = new();

    /// <summary>The folder or group whose bind button is on; the next folder clicked joins it.</summary>
    public Guid? BindSource { get; private set; }

    public event Action? BindingChanged;

    public IReadOnlyCollection<FolderWindow> Folders => _folders.Values;
    public IReadOnlyCollection<GroupWindow> Groups => _groups.Values;

    public FolderWindow Open(string directory, WindowBounds bounds)
    {
        var state = _core.CreateWindow(directory, bounds);
        var window = new FolderWindow(this, state.Id, state.Directory);
        _folders[state.Id] = window;
        window.Closed += (_, _) =>
        {
            _folders.Remove(state.Id);
            _core.CloseWindow(state.Id);
        };
        WindowPlacement.Show(window, bounds);
        return window;
    }

    public void ToggleBind(Guid source)
    {
        BindSource = BindSource is null ? source : null;
        BindingChanged?.Invoke();
    }

    public void CancelBind()
    {
        BindSource = null;
        BindingChanged?.Invoke();
    }

    /// <summary>The user clicked this folder while binding: it joins at once.</summary>
    public void Pick(Guid folder)
    {
        if (BindSource is not { } source || source == folder)
            return;

        // Read where the windows are now: this is the place they return to.
        foreach (var window in _folders.Values.Where(w => w.IsVisible))
            _core.UpdateDetachedBounds(window.Id, WindowPlacement.Read(window));

        FolderGroupState state;
        if (_groups.TryGetValue(source, out var group))
        {
            state = _core.AddWindowToGroup(source, folder).Group;
        }
        else
        {
            state = _core.AttachWindows([source, folder], WorkspaceLayoutKind.Horizontal).Group;
            group = new GroupWindow(this, state.Id);
            _groups[state.Id] = group;
        }

        group.SetPanes(state.MemberIds.Select(id => _folders[id].TakePane()).ToList());
        if (!group.IsVisible)
        {
            var area = (group.Screens.Primary ?? group.Screens.All[0]).WorkingArea;
            WindowPlacement.Show(group, BoundsClamper.ClampToWorkArea(state.GroupBounds, area.X, area.Y, area.Width, area.Height));
        }

        foreach (var id in state.MemberIds)
            _folders[id].Hide();

        BindSource = state.Id;
        BindingChanged?.Invoke();
    }

    public void DetachAll(Guid groupId)
    {
        if (!_groups.Remove(groupId, out var group))
            return;

        var members = _core.FindGroup(groupId)!.MemberIds.ToList();
        group.SetPanes([]);
        _core.DetachGroup(groupId);
        foreach (var id in members)
        {
            _folders[id].ReturnPane();
            WindowPlacement.Show(_folders[id], _core.FindWindow(id)!.DetachedBounds);
        }

        group.Close();
        CancelBind();
    }
}

/// <summary>Converts between Core's bounds (position and size in pixels) and an Avalonia window.</summary>
internal static class WindowPlacement
{
    public static void Show(Window window, WindowBounds bounds)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        Apply(window, bounds);
        window.Show();
        // Some window managers choose their own place for a window that is shown again.
        Apply(window, bounds);
    }

    public static WindowBounds Read(Window window)
    {
        var scale = window.DesktopScaling;
        return new WindowBounds(
            window.Position.X,
            window.Position.Y,
            (int)Math.Round(window.ClientSize.Width * scale),
            (int)Math.Round(window.ClientSize.Height * scale));
    }

    private static void Apply(Window window, WindowBounds bounds)
    {
        window.Position = new Avalonia.PixelPoint(bounds.X, bounds.Y);
        window.Width = bounds.Width / window.DesktopScaling;
        window.Height = bounds.Height / window.DesktopScaling;
    }
}
