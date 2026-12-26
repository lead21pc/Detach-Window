using Avalonia.Controls;
using Avalonia.Interactivity;
using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using FolderWorkspace.Platform;

namespace FolderWorkspace.UI;

public sealed record HotkeyRow(Guid Id, string Shortcut, string Name, string Summary);

public sealed record KeyOption(string Label, uint VirtualKey);

public sealed partial class HotkeyWindow : Window
{
    // In the order of GroupLayoutBox.
    private static readonly WorkspaceLayoutKind[] Layouts = [WorkspaceLayoutKind.AutoGrid, WorkspaceLayoutKind.Horizontal, WorkspaceLayoutKind.Vertical];

    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHost _host;
    private bool _isAdding;

    public HotkeyWindow(WorkspaceCoordinator coordinator, WindowHost host)
    {
        InitializeComponent();
        Icon = GlassWindow.AppIcon;
        _coordinator = coordinator;
        _host = host;

        WinEPanel.IsVisible = host.SupportsWinE;
        Connect(WinEToggle, host.IsWinEActive, host.TrySetWinE);
        Connect(StartupToggle, StartupLauncher.IsEnabled(), StartupLauncher.TrySetEnabled);

        KeyBox.ItemsSource = Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(c => new KeyOption($"{(char)c}", (uint)c))
            .Concat(Enumerable.Range(1, 12).Select(i => new KeyOption($"F{i}", (uint)(0x6F + i))))
            .ToList();
        KeyBox.SelectedIndex = 0;
        KindBox.SelectionChanged += (_, _) =>
        {
            SingleDirPanel.IsVisible = KindBox.SelectedIndex == 0;
            GroupDirPanel.IsVisible = KindBox.SelectedIndex == 1;
        };
        BrowseButton.Click += async (_, _) => SingleDirBox.Text = await PickFolderAsync() ?? SingleDirBox.Text;
        AppendButton.Click += async (_, _) =>
        {
            if (await PickFolderAsync() is { } folder)
                GroupDirsBox.Text = string.IsNullOrWhiteSpace(GroupDirsBox.Text) ? folder : $"{GroupDirsBox.Text.TrimEnd()}\n{folder}";
        };
        AddHotkeyButton.Click += (_, _) => _ = AddAsync();
        RefreshList();
    }

    private delegate bool TrySet(bool enabled, out string? error);

    private void Connect(ToggleSwitch toggle, bool current, TrySet trySet)
    {
        toggle.IsChecked = current;
        var reverting = false;
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (reverting)
                return;

            ErrorText.IsVisible = false;
            var wanted = toggle.IsChecked == true;
            if (trySet(wanted, out var error))
                return;

            reverting = true;
            toggle.IsChecked = !wanted;
            reverting = false;
            ShowError(error ?? "The setting could not be changed.");
        };
    }

    private void RefreshList()
    {
        var rows = _coordinator.Hotkeys.Select(h =>
        {
            var shortcut = GlobalHotkeyHost.FormatShortcut(h.Modifiers, h.VirtualKey);
            var summary = h.Kind == HotkeyKind.SummonDirectory
                ? h.TargetDirectory ?? string.Empty
                : $"{h.TargetDirectories.Count} folders: {string.Join(", ", h.TargetDirectories.Select(PathResolver.NameOf))}";
            if (_host.HotkeyErrors.TryGetValue(h.Id, out var error))
                summary = $"Inactive - {error} | {summary}";
            return new HotkeyRow(h.Id, shortcut, string.IsNullOrWhiteSpace(h.Name) ? shortcut : h.Name, summary);
        }).ToList();

        HotkeysList.ItemsSource = rows;
        NoHotkeysText.IsVisible = rows.Count == 0;
    }

    private async Task<string?> PickFolderAsync()
    {
        ErrorText.IsVisible = false;
        try
        {
            return await FolderPane.PickFolderAsync(this);
        }
        catch (Exception ex)
        {
            ShowError($"Folder picker failed: {ex.Message} You can type the path instead.");
            return null;
        }
    }

    private async Task AddAsync()
    {
        // Checking the folders can take a while on a network path; do not start a second add meanwhile.
        if (_isAdding)
            return;

        _isAdding = true;
        try
        {
            ErrorText.IsVisible = false;
            if (await ReadBindingAsync() is not { } binding)
                return;

            _coordinator.AddOrUpdateHotkey(binding);
            _host.RebindHotkeys();
            if (_host.HotkeyErrors.TryGetValue(binding.Id, out var error))
            {
                _coordinator.RemoveHotkey(binding.Id);
                _host.RebindHotkeys();
                ShowError(error);
                return;
            }

            _host.SaveState();
            RefreshList();
            NameBox.Text = string.Empty;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            _isAdding = false;
        }
    }

    /// <summary>Null when something is missing, which has then been shown.</summary>
    private async Task<HotkeyBinding?> ReadBindingAsync()
    {
        var modifiers =
            (CtrlCheck.IsChecked == true ? GlobalHotkeyHost.MOD_CONTROL : 0) |
            (AltCheck.IsChecked == true ? GlobalHotkeyHost.MOD_ALT : 0) |
            (ShiftCheck.IsChecked == true ? GlobalHotkeyHost.MOD_SHIFT : 0);
        if (modifiers == 0)
            return Refuse("Select at least one modifier key (Ctrl, Alt, or Shift).");
        if (KeyBox.SelectedItem is not KeyOption key)
            return Refuse("Select a shortcut key.");

        var isGroup = KindBox.SelectedIndex == 1;
        var text = (isGroup ? GroupDirsBox.Text : SingleDirBox.Text) ?? string.Empty;
        var directories = await Task.Run(() => text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(WorkspaceCoordinator.NormalizeDirectory)
            .Where(Directory.Exists)
            .Distinct(PathResolver.Comparer)
            .ToList());
        if (!isGroup && directories.Count == 0)
            return Refuse("Enter an existing folder path.");
        if (isGroup && directories.Count < 2)
            return Refuse("Enter at least 2 existing folders, one per line.");

        var defaultName = isGroup ? $"Group ({directories.Count})" : PathResolver.NameOf(directories[0]);
        return new HotkeyBinding
        {
            Id = Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(NameBox.Text) ? defaultName : NameBox.Text.Trim(),
            Modifiers = modifiers,
            VirtualKey = key.VirtualKey,
            Kind = isGroup ? HotkeyKind.SummonGroup : HotkeyKind.SummonDirectory,
            TargetDirectory = isGroup ? null : directories[0],
            TargetDirectories = isGroup ? directories : [],
            GroupLayout = Layouts[Math.Max(0, GroupLayoutBox.SelectedIndex)]
        };
    }

    private HotkeyBinding? Refuse(string reason)
    {
        ShowError(reason);
        return null;
    }

    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        _coordinator.RemoveHotkey((Guid)((Button)sender!).Tag!);
        _host.RebindHotkeys();
        _host.SaveState();
        RefreshList();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
