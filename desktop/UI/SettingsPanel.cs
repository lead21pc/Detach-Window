using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FolderWorkspace.Core;

namespace FolderWorkspace.UI;

/// <summary>What the settings button on the title bar opens. Built anew each time, so it always shows the current state.</summary>
internal sealed class SettingsPanel : UserControl
{
    private readonly GlassWindow _window;
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHost _host;
    private readonly TextBlock _feedback = new() { Foreground = Brushes.IndianRed, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    public SettingsPanel(GlassWindow window, WorkspaceCoordinator coordinator, WindowHost host)
    {
        _window = window;
        _coordinator = coordinator;
        _host = host;

        var content = new StackPanel { Spacing = 14, Width = 340 };
        if (coordinator.FindGroup(window.Id) is { } group)
            content.Children.Add(GroupSection(group));
        content.Children.Add(ButtonSection());
        content.Children.Add(TitleBarSection());
        content.Children.Add(LookSection());
        content.Children.Add(Button("ManageHotkeysButton", host.SupportsWinE ? "Hotkeys, Win+E and start-up..." : "Hotkeys and start-up...", () =>
        {
            window.HideSettings();
            host.ShowHotkeys(window);
        }));
        Content = content;
    }

    private Control GroupSection(FolderGroupState group)
    {
        var name = new TextBox { Name = "PresetNameBox", Text = group.Name, PlaceholderText = "Preset name", Classes = { "field" } };
        var save = Button("SavePresetButton", "Save as preset", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
                return;
            if (_host.SavePreset(group.Id, name.Text) is not { } preset)
            {
                ShowFeedback("A preset needs at least two different folders.");
                return;
            }

            _window.HideSettings();
            _window.SetStatus($"'{preset.Name}' is now a button on the title bar.");
        });
        DockPanel.SetDock(save, Avalonia.Controls.Dock.Right);

        return Section("This group",
            Choice(
                "Layout",
                group.Layout,
                [("Auto", WorkspaceLayoutKind.AutoGrid), ("Side by side", WorkspaceLayoutKind.Horizontal), ("Stacked", WorkspaceLayoutKind.Vertical)],
                layout => _host.SetGroupLayout(group.Id, layout)),
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    Button("ResetRatiosButton", "Equal sizes", () => _host.ResetGroupRatios(group.Id)),
                    Button("AddFolderButton", "Add folder...", () => _ = AddFolderAsync(group.Id))
                }
            },
            new DockPanel { HorizontalSpacing = 8, Children = { save, name } });
    }

    private async Task AddFolderAsync(Guid groupId)
    {
        _window.HideSettings();
        try
        {
            if (await FolderPane.PickFolderAsync(_window) is { } folder)
                _host.AddFolderToGroup(groupId, folder);
        }
        catch (Exception ex)
        {
            _window.SetStatus(ex.Message);
        }
    }

    private Control ButtonSection()
    {
        var rows = new StackPanel { Name = "ButtonRows", Spacing = 4 };
        foreach (var macro in _host.Buttons)
        {
            var row = new DockPanel { HorizontalSpacing = 2 };
            var delete = Icons.Button("DeleteMacroButton", $"Delete '{macro.Name}'", Icons.Delete);
            delete.Click += (_, _) =>
            {
                _host.DeleteButton(macro.Id);
                rows.Children.Remove(row);
            };
            var play = Icons.Button("PlayMacroButton", string.Join("\n", macro.Items.SelectMany(i => i.Directories)), Icons.Play);
            play.Click += (_, _) =>
            {
                _window.HideSettings();
                _host.Play(macro.Id, _window.Id);
            };
            DockPanel.SetDock(delete, Avalonia.Controls.Dock.Right);
            DockPanel.SetDock(play, Avalonia.Controls.Dock.Right);

            var name = new TextBox { Name = "MacroNameBox", Text = macro.Name, Classes = { "field" } };
            void Rename()
            {
                if (name.Text != macro.Name && _host.RenameButton(macro.Id, name.Text ?? string.Empty))
                    macro.Name = name.Text!.Trim();
                name.Text = macro.Name;
            }

            name.LostFocus += (_, _) => Rename();
            name.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter)
                    Rename();
            };
            row.Children.AddRange([delete, play, name]);
            rows.Children.Add(row);
        }

        if (rows.Children.Count == 0)
        {
            rows.Children.Add(new TextBlock
            {
                Text = "None yet. Press record on the title bar, arrange some folders and press it again, or save a group as a preset.",
                Classes = { "subtle" },
                TextWrapping = TextWrapping.Wrap
            });
        }

        return Section("My buttons", new ScrollViewer { MaxHeight = 170, Content = rows });
    }

    private Control TitleBarSection()
    {
        var checks = new WrapPanel();
        foreach (var (name, text) in new[] { ("MyButtons", "My buttons"), ("NewWindowButton", "New window"), ("RecordButton", "Record"), ("BindButton", "Bind"), ("DetachAllButton", "Detach all") })
        {
            var check = new CheckBox { Name = $"Show{name}", Content = text, IsChecked = _host.IsToolShown(name), FontSize = 13, Width = 112 };
            check.IsCheckedChanged += (_, _) => _host.ShowTool(name, check.IsChecked == true);
            checks.Children.Add(check);
        }

        return Section("On the title bar", checks);
    }

    private Control LookSection()
    {
        var percent = new TextBlock { Classes = { "subtle" }, Width = 38, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Name = "OpacitySlider", Minimum = 0.05, Maximum = 1, Value = _coordinator.GlassOpacity, SmallChange = 0.05, LargeChange = 0.1 };
        var saveLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        saveLater.Tick += (_, _) =>
        {
            saveLater.Stop();
            _host.SaveState();
        };

        void Update()
        {
            percent.Text = $"{slider.Value:P0}";
            slider.IsEnabled = _coordinator.Glass != GlassKind.Solid;
        }

        slider.ValueChanged += (_, _) =>
        {
            _host.SetGlass(_coordinator.Glass, Math.Round(slider.Value, 2));
            Update();
            saveLater.Stop();
            saveLater.Start();
        };
        Update();

        var label = Label("Solidity");
        DockPanel.SetDock(label, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(percent, Avalonia.Controls.Dock.Right);

        var hidden = new CheckBox { Name = "ShowHiddenCheck", Content = "Show hidden files", IsChecked = _coordinator.ShowHiddenFiles };
        hidden.IsCheckedChanged += (_, _) => _host.SetShowHidden(hidden.IsChecked == true);

        return Section("Look",
            Choice("Background", _coordinator.Glass, [("Blur", GlassKind.Blur), ("Clear", GlassKind.Clear), ("Solid", GlassKind.Solid)], kind =>
            {
                _host.SetGlass(kind, _coordinator.GlassOpacity);
                Update();
                _host.SaveState();
            }),
            new DockPanel { Children = { label, percent, slider } },
            Choice("Theme", _coordinator.Theme, [("System", "System"), ("Light", "Light"), ("Dark", "Dark")], _host.SetTheme),
            hidden);
    }

    private void ShowFeedback(string text)
    {
        _feedback.Text = text;
        _feedback.IsVisible = true;
    }

    private StackPanel Section(string title, params Control[] content)
    {
        var section = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = title, Classes = { "heading" } } } };
        section.Children.AddRange(content);
        if (title == "This group")
            section.Children.Add(_feedback);
        return section;
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 13, Width = 90, VerticalAlignment = VerticalAlignment.Center };

    private static DockPanel Choice<T>(string label, T current, (string Text, T Value)[] options, Action<T> choose)
    {
        var group = new UniformGrid { Rows = 1 };
        foreach (var (text, value) in options)
        {
            var option = new RadioButton
            {
                Name = $"{label}{text.Replace(" ", "")}",
                GroupName = label,
                Content = text,
                IsChecked = EqualityComparer<T>.Default.Equals(value, current),
                Classes = { "segment" }
            };
            option.IsCheckedChanged += (_, _) =>
            {
                if (option.IsChecked == true)
                    choose(value);
            };
            group.Children.Add(option);
        }

        var caption = Label(label);
        DockPanel.SetDock(caption, Avalonia.Controls.Dock.Left);
        return new DockPanel { Children = { caption, group } };
    }

    private static Button Button(string name, string text, Action action)
    {
        var button = new Button { Name = name, Content = text, FontSize = 13 };
        button.Click += (_, _) => action();
        return button;
    }
}
