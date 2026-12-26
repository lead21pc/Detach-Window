using Avalonia;
using Avalonia.Controls;
using FolderWorkspace.Core;

namespace FolderWorkspace.UI;

/// <summary>The icon in the system tray or menu bar, from which folders can be called while no window is open.</summary>
internal sealed class AppTray : IDisposable
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHost _host;
    private readonly TrayIcon _icon;
    private readonly NativeMenu _presets = new();

    public AppTray(WorkspaceCoordinator coordinator, WindowHost host)
    {
        _coordinator = coordinator;
        _host = host;
        _icon = new TrayIcon
        {
            Icon = GlassWindow.AppIcon,
            ToolTipText = "FolderWorkspace",
            Menu = new NativeMenu
            {
                Item("New Folder Window", () => _ = host.OpenNewWindowAsync(null)),
                new NativeMenuItem("Saved Presets") { Menu = _presets },
                new NativeMenuItemSeparator(),
                Item(host.SupportsWinE ? "Hotkeys && Win+E..." : "Hotkeys...", () => host.ShowHotkeys()),
                new NativeMenuItemSeparator(),
                Item("Exit", host.Exit)
            }
        };
        _icon.Clicked += (_, _) => host.FocusOrOpenNewWindow();
        TrayIcon.SetIcons(Application.Current!, [_icon]);

        host.PresetsChanged += FillPresets;
        FillPresets();
    }

    private void FillPresets()
    {
        _presets.Items.Clear();
        foreach (var preset in _coordinator.SavedPresets)
            _presets.Items.Add(Item(preset.Name.Replace("_", "__"), () => _host.SummonPreset(preset)));
        if (_presets.Items.Count == 0)
            _presets.Items.Add(new NativeMenuItem("(No saved presets)") { IsEnabled = false });
    }

    private static NativeMenuItem Item(string text, Action action)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }

    public void Dispose()
    {
        TrayIcon.SetIcons(Application.Current!, null!);
        _icon.Dispose();
    }
}
