using Avalonia;
using Avalonia.Controls;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>The icon in the system tray or menu bar, from which folders can be called while no window is open.</summary>
internal sealed class AppTray : IDisposable
{
    private readonly WindowHost _host;
    private readonly TrayIcon _icon;
    private readonly NativeMenu _presets = new();

    public AppTray(WindowHost host)
    {
        _host = host;
        _icon = new TrayIcon
        {
            Icon = GlassWindow.AppIcon,
            ToolTipText = "FoldCall",
            Menu = new NativeMenu
            {
                Item(Tr("New Folder Window"), () => _ = host.OpenNewWindowAsync(null)),
                new NativeMenuItem(Tr("Presets")) { Menu = _presets },
                new NativeMenuItemSeparator(),
                Item(Tr("Settings..."), host.ShowSettings),
                new NativeMenuItemSeparator(),
                Item(Tr("Exit"), host.Exit)
            }
        };
        _icon.Clicked += (_, _) => host.FocusOrOpenNewWindow();
        TrayIcon.SetIcons(Application.Current!, [_icon]);

        host.ButtonsChanged += FillPresets;
        FillPresets();
    }

    private void FillPresets()
    {
        _presets.Items.Clear();
        foreach (var preset in _host.Presets)
            _presets.Items.Add(Item(preset.Name.Replace("_", "__"), () => _host.Press(preset.Id)));
        if (_presets.Items.Count == 0)
            _presets.Items.Add(new NativeMenuItem(Tr("(None yet)")) { IsEnabled = false });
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
