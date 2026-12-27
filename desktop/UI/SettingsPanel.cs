using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FoldCall.Core;
using FoldCall.Platform;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>What the settings button on the title bar opens. Built anew each time, so it always shows the current state.</summary>
internal sealed class SettingsPanel : UserControl
{
    private readonly GlassWindow _window;
    private readonly WorkspaceCoordinator _coordinator;
    private readonly WindowHost _host;

    public SettingsPanel(GlassWindow window, WorkspaceCoordinator coordinator, WindowHost host)
    {
        _window = window;
        _coordinator = coordinator;
        _host = host;
        Content = new StackPanel
        {
            Spacing = 14,
            Width = 360,
            Children = { WindowSection(), PresetSection(), TitleBarSection(), LookSection(), KeySection(), LanguageSection(), SystemSection() }
        };
    }

    private Control WindowSection()
    {
        var group = _coordinator.FindGroup(_window.Id);
        var directories = _coordinator.FoldersIn(_window.Id).Select(id => _coordinator.FindWindow(id)!.Directory);
        // A group that a preset has called carries its name, so saving again updates that preset.
        var suggested = group is not null && _coordinator.Presets.Any(p => p.Name == group.Name) ? group.Name : _coordinator.UnusedName(Preset.SuggestName(directories));
        var name = new TextBox { Name = "NewPresetNameBox", Text = suggested, PlaceholderText = Tr("Preset name"), Classes = { "field" } };
        var save = Button("SavePresetButton", "Save as preset", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
                return;

            var preset = _host.SavePreset(_window, name.Text);
            _window.HideSettings();
            _window.SetStatus(Tr("'{0}' is now on the title bar. Right click it to give it a key.", preset.Name));
        });
        DockPanel.SetDock(save, Avalonia.Controls.Dock.Right);
        var saving = new DockPanel { HorizontalSpacing = 8, Children = { save, name } };
        if (group is null)
            return Section("This folder", saving);

        return Section("This group",
            ShapeChoice(group),
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    Button("EvenSizesButton", "Equal sizes", () => _host.SetShape(group.Id, group.Shape.Even())),
                    Button("AddFolderButton", "Add folder...", () => _ = AddFolderAsync(group.Id))
                }
            },
            saving);
    }

    private WrapPanel ShapeChoice(FolderGroupState group)
    {
        var shapes = new WrapPanel { ItemSpacing = 2, LineSpacing = 4 };
        foreach (var (name, layout) in PaneLayout.Choices(group.MemberIds.Count))
        {
            var option = new RadioButton
            {
                Name = $"Shape{name.Replace(" ", "")}",
                GroupName = "Shape",
                Content = new ShapePicture(layout),
                IsChecked = layout.HasShapeOf(group.Shape),
                Classes = { "segment" }
            };
            ToolTip.SetTip(option, Tr(name));
            Avalonia.Automation.AutomationProperties.SetName(option, Tr(name));
            option.IsCheckedChanged += (_, _) =>
            {
                if (option.IsChecked == true)
                    _host.SetShape(group.Id, layout);
            };
            shapes.Children.Add(option);
        }

        return shapes;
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

    private Control PresetSection()
    {
        var rows = new StackPanel { Name = "PresetRows", Spacing = 10 };
        rows.Children.AddRange(_host.Presets.Select(p => new PresetRow(p, _window, _host)));
        if (rows.Children.Count == 0)
        {
            rows.Children.Add(new TextBlock
            {
                Text = Tr("None yet. Save this window above, or press record on the title bar, arrange some folders and press it again."),
                Classes = { "subtle" },
                TextWrapping = TextWrapping.Wrap
            });
        }

        return Section("Presets", new ScrollViewer { MaxHeight = 230, Content = rows });
    }

    private Control TitleBarSection()
    {
        var checks = new WrapPanel();
        foreach (var (name, text) in new[] { ("MyButtons", Tr("Presets")), ("NewWindowButton", Tr("New window")), ("RecordButton", Tr("Record")), ("BindButton", Tr("Bind")), ("DetachAllButton", Tr("Detach all")) })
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

        Control? background = null;
        var styleError = new TextBlock { Name = "StyleError", Foreground = Brushes.IndianRed, FontSize = 12, TextWrapping = TextWrapping.Wrap };

        void Update()
        {
            percent.Text = $"{slider.Value:P0}";
            // Paper and Ink are not see-through.
            var seeThrough = Looks.Current.SeeThrough;
            slider.IsEnabled = seeThrough && _coordinator.Glass != GlassKind.Solid;
            if (background is not null)
                background.IsEnabled = seeThrough;
            styleError.Text = Looks.Error;
            styleError.IsVisible = Looks.Error is not null;
        }

        slider.ValueChanged += (_, _) =>
        {
            _host.SetGlass(_coordinator.Glass, Math.Round(slider.Value, 2));
            Update();
            saveLater.Stop();
            saveLater.Start();
        };
        Update();

        var label = Label(Tr("Solidity"));
        DockPanel.SetDock(label, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(percent, Avalonia.Controls.Dock.Right);

        var hidden = new CheckBox { Name = "ShowHiddenCheck", Content = Tr("Show hidden files"), IsChecked = _coordinator.ShowHiddenFiles };
        hidden.IsCheckedChanged += (_, _) => _host.SetShowHidden(hidden.IsChecked == true);

        background = Choice("Background", _coordinator.Glass, [("Blur", GlassKind.Blur), ("Clear", GlassKind.Clear), ("Solid", GlassKind.Solid)], kind =>
        {
            _host.SetGlass(kind, _coordinator.GlassOpacity);
            Update();
            _host.SaveState();
        });
        var style = Choice("Style", _coordinator.Style, [("Glass", LookStyle.Glass), ("Paper", LookStyle.Paper), ("Ink", LookStyle.Ink)], name =>
        {
            _host.SetStyle(name);
            Update();
        });
        var edit = new Button { Name = "EditStyleButton", Content = Tr("Edit colours and sizes"), FontSize = 12, Padding = new Thickness(8, 3), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(edit, Tr("Opens the file of this style. Every window changes when you save it; a colour is written #RRGGBB."));
        edit.Click += (_, _) =>
        {
            var file = Looks.FileOf(_coordinator.Style);
            styleError.Text = FileOperationService.OpenDefault(file, out var error) ? Looks.Error : error;
            styleError.IsVisible = styleError.Text is not null;
        };
        Update();

        return Section("Look",
            style,
            background,
            new DockPanel { Children = { label, percent, slider } },
            Choice("Theme", _coordinator.Theme, [("System", "System"), ("Light", "Light"), ("Dark", "Dark")], _host.SetTheme),
            edit,
            styleError,
            hidden);
    }

    private Control KeySection()
    {
        // In a panel of its own, as it is long.
        var keys = Button("KeysButton", "Change keys...", _window.ShowKeys);
        keys.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(keys, Tr("Every key of FoldCall in one table: change those of its windows, and see which keys the presets use in every program."));
        return Section("Keys", keys);
    }

    private Control LanguageSection()
    {
        var codes = new List<string> { Texts.English };
        codes.AddRange(Languages.Available.Keys.Order(StringComparer.OrdinalIgnoreCase));
        string NameOf(string code) => code == Texts.English ? "English" : Languages.Available[code].Name;

        var choice = new ComboBox
        {
            Name = "LanguageChoice",
            ItemsSource = codes.Select(NameOf).ToList(),
            SelectedIndex = codes.FindIndex(c => string.Equals(c, Texts.Code, StringComparison.OrdinalIgnoreCase)),
            MinWidth = 160,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Avalonia.Automation.AutomationProperties.SetName(choice, Tr("Language"));
        var note = new TextBlock { Name = "LanguageNote", FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var restart = new Button { Name = "RestartButton", Content = Tr("Restart now"), FontSize = 12, Padding = new Thickness(8, 3), IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left };
        restart.Click += (_, _) => _host.Restart();
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.SelectedIndex < 0)
                return;
            var code = codes[choice.SelectedIndex];
            _host.SetLanguage(code);
            var later = !string.Equals(code, Texts.Code, StringComparison.OrdinalIgnoreCase);
            note.Text = later ? Tr("FoldCall speaks {0} from its next start.", NameOf(code)) : null;
            note.IsVisible = restart.IsVisible = later;
        };

        var edit = new Button { Name = "EditLanguageButton", Content = Tr("Edit the translation"), FontSize = 12, Padding = new Thickness(8, 3), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(edit, Tr("Opens the file of this language, or the folder of the language files. A file named after a language code, such as de.json, adds that language."));
        var error = new TextBlock { Name = "LanguageError", Foreground = Brushes.IndianRed, FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = Languages.Error, IsVisible = Languages.Error is not null };
        edit.Click += (_, _) =>
        {
            var file = Texts.FileFor(WorkspaceStorage.LanguagesDirectory, Texts.Code);
            var target = File.Exists(file) ? file : WorkspaceStorage.LanguagesDirectory;
            if (!FileOperationService.OpenDefault(target, out var reason))
            {
                error.Text = reason;
                error.IsVisible = true;
            }
        };

        return Section("Language", choice, note, restart, edit, error);
    }

    private Control SystemSection()
    {
        var error = new TextBlock { Name = "SystemError", Foreground = Brushes.IndianRed, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var remember = new CheckBox { Name = "RememberCheck", Content = Tr("Open the same windows at the next start"), IsChecked = _host.RememberWindows };
        remember.IsCheckedChanged += (_, _) => _host.RememberWindows = remember.IsChecked == true;
        var section = Section("System", remember, Switch("StartupCheck", "Start in the tray when signing in", StartupLauncher.IsEnabled(), StartupLauncher.TrySetEnabled, error));
        if (_host.SupportsWinE)
        {
            var winE = Switch("WinECheck", "Win+E opens FoldCall", _host.IsWinEActive, _host.TrySetWinE, error);
            ToolTip.SetTip(winE, Tr("Works while the app is running. Nothing is changed in the Windows Registry, and Win+E is back to normal on exit."));
            section.Children.Add(winE);
        }

        if (_host.SupportsFileDialogs)
        {
            var dialogs = new CheckBox { Name = "FileDialogsCheck", Content = Tr("Open and Save dialogs get my folders"), IsChecked = _host.HelpFileDialogs };
            ToolTip.SetTip(dialogs, Tr("A strip under the dialog of any program lists the folders open in FoldCall and your presets. A click, or the key of a preset, takes the dialog there."));
            dialogs.IsCheckedChanged += (_, _) => _host.HelpFileDialogs = dialogs.IsChecked == true;
            section.Children.Add(dialogs);
        }

        section.Children.Add(error);
        return section;
    }

    private delegate bool TrySet(bool enabled, out string? error);

    /// <summary>A check box that goes back if the system refuses.</summary>
    private static CheckBox Switch(string name, string text, bool current, TrySet trySet, TextBlock error)
    {
        var box = new CheckBox { Name = name, Content = Tr(text), IsChecked = current };
        var reverting = false;
        box.IsCheckedChanged += (_, _) =>
        {
            if (reverting)
                return;

            var wanted = box.IsChecked == true;
            error.IsVisible = !trySet(wanted, out var reason);
            if (!error.IsVisible)
                return;

            error.Text = reason ?? Tr("The setting could not be changed.");
            reverting = true;
            box.IsChecked = !wanted;
            reverting = false;
        };
        return box;
    }

    private static StackPanel Section(string title, params Control[] content)
    {
        var section = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = Tr(title), Classes = { "heading" } } } };
        section.Children.AddRange(content);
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
                Content = Tr(text),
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

        var caption = Label(Tr(label));
        DockPanel.SetDock(caption, Avalonia.Controls.Dock.Left);
        return new DockPanel { Children = { caption, group } };
    }

    private static Button Button(string name, string text, Action action)
    {
        var button = new Button { Name = name, Content = Tr(text), FontSize = 13 };
        button.Click += (_, _) => action();
        return button;
    }
}
