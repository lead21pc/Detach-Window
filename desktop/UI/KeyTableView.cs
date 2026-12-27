using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// Every key of the app in one place: those of FoldCall's windows, which can be changed here, then Alt with a number and the
/// keys of the presets, which are shown so that the user sees what is taken. A click on a key takes the next keys instead,
/// a right click takes it away.
/// </summary>
internal sealed class KeyTableView : StackPanel
{
    private readonly WindowHost _host;
    private readonly TextBlock _feedback = new() { Name = "KeyTableFeedback", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, IsVisible = false };
    private readonly StackPanel _rows = new() { Spacing = 3 };

    public KeyTableView(WindowHost host)
    {
        _host = host;
        Name = "KeyTable";
        Spacing = 6;
        Children.Add(_feedback);
        Children.Add(_rows);
        Fill();
    }

    private void Fill()
    {
        _rows.Children.Clear();
        foreach (var action in KeyTable.Actions)
            _rows.Children.Add(Row(action));

        _rows.Children.Add(Fixed(Tr("Move to pane 1 to 9 of a group"), "Alt+1 … Alt+9"));
        _rows.Children.Add(Fixed(Tr("Copy to pane 1 to 9 of a group"), "Alt+Shift+1 … 9"));
        foreach (var preset in _host.Presets.Where(p => p.Key is not null))
            _rows.Children.Add(Fixed(Tr("Preset \"{0}\", in every program", preset.Name), preset.Key!.Value.ToString()));
    }

    private DockPanel Row(KeyAction action)
    {
        var keys = new WrapPanel { ItemSpacing = 3, LineSpacing = 3 };
        foreach (var key in _host.Keys.KeysOf(action.Id))
            keys.Children.Add(Box(action, key));
        keys.Children.Add(Box(action, null));

        var reset = new Button
        {
            Name = $"ResetKeys{action.Id}",
            Content = "↺",
            FontSize = 12,
            Padding = new Thickness(6, 2),
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = _host.Keys.IsChanged(action.Id)
        };
        ToolTip.SetTip(reset, Tr("Put back {0}", string.Join(", ", action.Defaults)));
        reset.Click += (_, _) =>
        {
            _host.Keys.Reset(action.Id);
            Say("");
            Fill();
        };

        var name = new TextBlock { Text = Tr(action.Name), FontSize = 12, Width = 128, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(name, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(reset, Avalonia.Controls.Dock.Right);
        return new DockPanel { Name = $"KeyRow{action.Id}", Tag = action.Id, Children = { name, reset, keys } };
    }

    private KeyBox Box(KeyAction action, Shortcut? key)
    {
        var box = new KeyBox(key, _host, inside: true) { Name = key is null ? "AddKeyBox" : "KeyBox", MinWidth = key is null ? 28 : 64, Padding = new Thickness(6, 2) };
        if (key is null)
            ToolTip.SetTip(box, Tr("Add a key"));
        Avalonia.Automation.AutomationProperties.SetName(box, key is null ? Tr("Add a key for {0}", Tr(action.Name)) : Tr("{0} for {1}", key, Tr(action.Name)));
        box.Said += text => Say(text, isProblem: false);
        box.Chosen += chosen =>
        {
            if (chosen is not { } wanted || wanted == key)
                return;
            // A click on a key puts the new one in its place.
            if (key is { } old)
                _host.Keys.Remove(action.Id, old);
            if (_host.AddKey(action.Id, wanted) is { } problem)
            {
                if (key is { } back)
                    _host.AddKey(action.Id, back);
                Fill();
                Say(problem);
                return;
            }

            Fill();
            Say(Tr("{0} is now for \"{1}\".", wanted, Tr(action.Name)), isProblem: false);
        };

        if (key is { } shown)
        {
            var remove = new MenuItem { Name = "RemoveKeyItem", Header = $"Take {shown} away" };
            remove.Click += (_, _) =>
            {
                _host.Keys.Remove(action.Id, shown);
                Fill();
                Say(Tr("{0} does nothing in FoldCall's windows now.", shown), isProblem: false);
            };
            box.ContextMenu = new ContextMenu { Items = { remove } };
        }

        return box;
    }

    private static DockPanel Fixed(string what, string keys)
    {
        var name = new TextBlock { Text = what, FontSize = 12, Width = 128, TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
        DockPanel.SetDock(name, Avalonia.Controls.Dock.Left);
        return new DockPanel { Children = { name, new TextBlock { Text = keys, FontSize = 12, Classes = { "subtle" }, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center } } };
    }

    private void Say(string text, bool isProblem = true)
    {
        _feedback.Text = text;
        _feedback.IsVisible = text.Length > 0;
        _feedback.Classes.Set("subtle", !isProblem);
        if (isProblem)
            _feedback.Foreground = Brushes.IndianRed;
        else
            _feedback.ClearValue(TextBlock.ForegroundProperty);
    }
}
