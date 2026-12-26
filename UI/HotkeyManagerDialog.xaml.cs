using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace FolderWorkspace.UI;

public sealed record HotkeyRowItem(Guid Id, string Shortcut, string Name, string Summary);
public sealed record KeyOption(string Label, uint VirtualKey);

public sealed partial class HotkeyManagerDialog : ContentDialog
{
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHostManager _hostManager;
    private readonly IntPtr _ownerHwnd;
    private bool _isInitializing;
    private bool _isAdding;

    public HotkeyManagerDialog(WorkspaceCoordinator coordinator, WindowHostManager hostManager, IntPtr ownerHwnd)
    {
        InitializeComponent();
        _coordinator = coordinator;
        _hostManager = hostManager;
        _ownerHwnd = ownerHwnd;

        _isInitializing = true;
        WinEToggle.IsOn = _coordinator.InterceptWinE && _hostManager.IsWinEHookActive;
        StartupToggle.IsOn = StartupShortcutService.IsEnabled();
        _isInitializing = false;

        PopulateKeyOptions();
        RefreshList();
    }

    private void PopulateKeyOptions()
    {
        var keys = new List<KeyOption>();
        for (uint vk = 0x41; vk <= 0x5A; vk++)
            keys.Add(new KeyOption(((char)vk).ToString(), vk));
        for (uint vk = 0x30; vk <= 0x39; vk++)
            keys.Add(new KeyOption(((char)vk).ToString(), vk));
        for (uint i = 1; i <= 12; i++)
            keys.Add(new KeyOption($"F{i}", 0x6F + i));

        KeyBox.ItemsSource = keys;
        KeyBox.DisplayMemberPath = nameof(KeyOption.Label);
        KeyBox.SelectedIndex = 0;
    }

    private void RefreshList()
    {
        var rows = _coordinator.Hotkeys
            .Select(h =>
            {
                var shortcut = GlobalHotkeyHost.FormatShortcut(h.Modifiers, h.VirtualKey);
                var summary = h.Kind == HotkeyKind.SummonDirectory
                    ? h.TargetDirectory ?? string.Empty
                    : $"{h.TargetDirectories.Count} folders ({h.GroupLayout}): {string.Join(", ", h.TargetDirectories.Select(Path.GetFileName))}";
                var title = string.IsNullOrWhiteSpace(h.Name) ? shortcut : h.Name;
                if (_hostManager.HotkeyErrors.TryGetValue(h.Id, out var error))
                    summary = $"Inactive - {error} | {summary}";
                return new HotkeyRowItem(h.Id, shortcut, title, summary);
            })
            .ToList();

        HotkeysList.ItemsSource = rows;
    }

    private void WinEToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
            return;

        ErrorText.Visibility = Visibility.Collapsed;
        var target = WinEToggle.IsOn;
        if (!_hostManager.TrySetWinEInterception(target, out var err))
        {
            _isInitializing = true;
            WinEToggle.IsOn = !target;
            _isInitializing = false;
            ShowError(err ?? "Could not toggle Win+E hook.");
        }
    }

    private void StartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
            return;

        ErrorText.Visibility = Visibility.Collapsed;
        var target = StartupToggle.IsOn;
        if (!StartupShortcutService.TrySetEnabled(target, out var err))
        {
            _isInitializing = true;
            StartupToggle.IsOn = !target;
            _isInitializing = false;
            ShowError(err ?? "Could not update Windows Startup shortcut.");
        }
    }

    private void KindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SingleDirPanel is null || GroupDirPanel is null)
            return;

        var isGroup = (KindBox.SelectedItem as ComboBoxItem)?.Tag as string == "SummonGroup";
        SingleDirPanel.Visibility = isGroup ? Visibility.Collapsed : Visibility.Visible;
        GroupDirPanel.Visibility = isGroup ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void BrowseSingleDir_Click(object sender, RoutedEventArgs e)
    {
        var path = await TryPickFolderAsync();
        if (!string.IsNullOrWhiteSpace(path))
            SingleDirBox.Text = path;
    }

    private async void BrowseAppendGroupDir_Click(object sender, RoutedEventArgs e)
    {
        var path = await TryPickFolderAsync();
        if (string.IsNullOrWhiteSpace(path))
            return;

        GroupDirsBox.Text = string.IsNullOrWhiteSpace(GroupDirsBox.Text)
            ? path
            : $"{GroupDirsBox.Text.TrimEnd()}{Environment.NewLine}{path}";
    }

    private async Task<string?> TryPickFolderAsync()
    {
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, _ownerHwnd);
            var folder = await picker.PickSingleFolderAsync();
            return folder?.Path;
        }
        catch (Exception ex)
        {
            // The picker fails when the app runs as administrator, for example.
            ShowError($"Folder picker failed: {ex.Message} You can type the path instead.");
            return null;
        }
    }

    private async void AddHotkey_Click(object sender, RoutedEventArgs e)
    {
        // Checking the folders can take a while on a network path; do not start a second add meanwhile.
        if (_isAdding)
            return;

        _isAdding = true;
        try
        {
            await AddHotkeyAsync();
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

    private async Task AddHotkeyAsync()
    {
        ErrorText.Visibility = Visibility.Collapsed;

        uint modifiers = 0;
        if (CtrlCheck.IsChecked == true) modifiers |= GlobalHotkeyHost.MOD_CONTROL;
        if (AltCheck.IsChecked == true) modifiers |= GlobalHotkeyHost.MOD_ALT;
        if (ShiftCheck.IsChecked == true) modifiers |= GlobalHotkeyHost.MOD_SHIFT;

        if (modifiers == 0)
        {
            ShowError("Select at least one modifier key (Ctrl, Alt, or Shift).");
            return;
        }

        if (KeyBox.SelectedItem is not KeyOption keyOption)
        {
            ShowError("Select a shortcut key.");
            return;
        }

        var isGroup = (KindBox.SelectedItem as ComboBoxItem)?.Tag as string == "SummonGroup";
        HotkeyBinding binding;

        if (!isGroup)
        {
            var dir = WorkspaceCoordinator.NormalizeDirectory(SingleDirBox.Text);
            if (string.IsNullOrWhiteSpace(dir) || !await Task.Run(() => Directory.Exists(dir)))
            {
                ShowError("Enter an existing folder path.");
                return;
            }

            binding = new HotkeyBinding
            {
                Id = Guid.NewGuid(),
                Name = string.IsNullOrWhiteSpace(NameBox.Text) ? Path.GetFileName(dir) : NameBox.Text.Trim(),
                Modifiers = modifiers,
                VirtualKey = keyOption.VirtualKey,
                Kind = HotkeyKind.SummonDirectory,
                TargetDirectory = dir
            };
        }
        else
        {
            var groupText = GroupDirsBox.Text;
            var dirs = await Task.Run(() => groupText
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(WorkspaceCoordinator.NormalizeDirectory)
                .Where(Directory.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList());

            if (dirs.Count < 2)
            {
                ShowError("Provide at least 2 existing folders (one per line) for a group hotkey.");
                return;
            }

            var layoutTag = (GroupLayoutBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var layout = layoutTag switch
            {
                "Horizontal" => WorkspaceLayoutKind.Horizontal,
                "Vertical" => WorkspaceLayoutKind.Vertical,
                _ => WorkspaceLayoutKind.AutoGrid
            };

            binding = new HotkeyBinding
            {
                Id = Guid.NewGuid(),
                Name = string.IsNullOrWhiteSpace(NameBox.Text) ? $"Group ({dirs.Count})" : NameBox.Text.Trim(),
                Modifiers = modifiers,
                VirtualKey = keyOption.VirtualKey,
                Kind = HotkeyKind.SummonGroup,
                TargetDirectories = dirs,
                GroupLayout = layout
            };
        }

        _coordinator.AddOrUpdateHotkey(binding);
        _hostManager.RebindHotkeys();
        if (_hostManager.HotkeyErrors.TryGetValue(binding.Id, out var error))
        {
            _coordinator.RemoveHotkey(binding.Id);
            _hostManager.RebindHotkeys();
            ShowError(error);
            return;
        }

        _hostManager.SaveState();
        RefreshList();
        NameBox.Text = string.Empty;
    }

    private void DeleteHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Guid id)
        {
            _coordinator.RemoveHotkey(id);
            _hostManager.RebindHotkeys();
            _hostManager.SaveState();
            RefreshList();
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
