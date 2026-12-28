using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>Everything about one preset: name, key, calling and deleting it. In the settings, and on a right click on its button.</summary>
internal sealed class PresetRow : StackPanel
{
    private readonly Preset _preset;
    private readonly WindowHost _host;
    private readonly KeyBox _key;
    private readonly TextBlock _feedback = new() { Name = "KeyFeedback", FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _insist = new() { Name = "UseAnywayButton", Content = Tr("Use anyway"), FontSize = 12, IsVisible = false };
    private Shortcut? _doubtful;

    public PresetRow(Preset preset, GlassWindow window, WindowHost host)
    {
        _preset = preset;
        _host = host;
        Spacing = 4;

        var delete = Icons.Button("DeletePresetButton", $"Delete '{preset.Name}'", Icons.Delete);
        delete.Click += (_, _) =>
        {
            (Parent as Panel)?.Children.Remove(this);
            host.DeletePreset(preset.Id);
        };
        var call = Icons.Button("CallPresetButton", Tr("Call or send home\n{0}", Describe(preset)), Icons.Play);
        call.Click += (_, _) =>
        {
            window.HideSettings();
            host.Press(preset.Id, window.Id);
        };
        _key = new KeyBox(preset.Key, host);
        _key.Said += text => Say(text);
        _key.Chosen += key => SetKey(key, insist: false);
        _insist.Click += (_, _) => SetKey(_doubtful, insist: true);
        foreach (var control in new Control[] { delete, call, _key })
            DockPanel.SetDock(control, Dock.Right);

        var name = new TextBox { Name = "PresetNameBox", Text = preset.Name, Classes = { "field" } };
        name.LostFocus += (_, _) => Rename();
        name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Rename();
        };

        void Rename()
        {
            if (name.Text != preset.Name)
                host.RenamePreset(preset.Id, name.Text ?? string.Empty);
            name.Text = preset.Name;
        }

        var shown = new CheckBox { Name = "OnTitleBarCheck", Content = Tr("On the title bar"), IsChecked = preset.OnTitleBar, FontSize = 12, MinHeight = 24 };
        shown.IsCheckedChanged += (_, _) => host.ShowOnTitleBar(preset, shown.IsChecked == true);
        DockPanel.SetDock(shown, Dock.Right);
        var folders = new TextBlock
        {
            Text = string.Join(", ", preset.Directories.Select(PathResolver.NameOf)),
            Classes = { "subtle" },
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(8, 0)
        };
        ToolTip.SetTip(folders, Describe(preset));

        Children.Add(new DockPanel { HorizontalSpacing = 3, Children = { delete, call, _key, name } });
        Children.Add(new DockPanel { Children = { shown, folders } });
        if (DialogFolderChoice(preset, host) is { } choice)
            Children.Add(choice);
        Children.Add(_feedback);
        Children.Add(_insist);
        Say(host.KeyProblem(preset.Id) is { } problem ? Tr("{0} does not work now. {1}", preset.Key, problem) : "", isProblem: true);
    }

    /// <summary>Which folder an Open or Save dialog goes to on the key of a preset of several folders.</summary>
    private static Control? DialogFolderChoice(Preset preset, WindowHost host)
    {
        var folders = preset.Directories.Distinct(PathResolver.Comparer).ToList();
        if (!host.SupportsFileDialogs || folders.Count < 2)
            return null;

        var box = new ComboBox
        {
            Name = "DialogFolderBox",
            FontSize = 12,
            MinHeight = 24,
            ItemsSource = folders,
            SelectedItem = folders.FirstOrDefault(f => PathResolver.Comparer.Equals(f, preset.DialogTarget())),
            // Two folders of a preset may have the same name; the whole path tells them apart.
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((path, _) =>
            {
                var name = new TextBlock { Text = PathResolver.NameOf(path ?? "") };
                ToolTip.SetTip(name, path);
                return name;
            })
        };
        Avalonia.Automation.AutomationProperties.SetName(box, Tr("Open and Save dialogs go to"));
        ToolTip.SetTip(box, Tr("On this preset's key, an Open or Save dialog in front goes to this folder."));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string folder)
                host.SetDialogFolder(preset, folder);
        };
        var label = new TextBlock
        {
            Text = Tr("Open and Save dialogs go to"),
            Classes = { "subtle" },
            FontSize = 12,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(8, 0)
        };
        return new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { label, box } };
    }

    public static string Describe(Preset preset) => string.Join("\n", preset.Directories) + (preset.Key is { } key ? $"\nKey: {key}" : "");

    private void SetKey(Shortcut? key, bool insist)
    {
        var (verdict, reason) = _host.SetKey(_preset, key, insist);
        _key.Show(_preset.Key);
        _doubtful = verdict == ShortcutVerdict.Doubtful ? key : null;
        Say(reason ?? (key is null ? "" : Tr("{0} now calls these folders from any program, and sends them home.", key)), isProblem: verdict != ShortcutVerdict.Fine);
    }

    private void Say(string text, bool isProblem = false)
    {
        _feedback.Text = text;
        _feedback.IsVisible = text.Length > 0;
        _feedback.Classes.Set("subtle", !isProblem);
        if (isProblem)
            _feedback.Foreground = Brushes.IndianRed;
        else
            _feedback.ClearValue(TextBlock.ForegroundProperty);
        _insist.IsVisible = isProblem && _doubtful is not null;
        if (!isProblem)
            _doubtful = null;
    }
}
