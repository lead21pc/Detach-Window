using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// The preview of renaming several files at once: a pattern with a number, or a text to find and replace, and each file
/// with the name it gets. It only asks; the names it gives back are renamed by <see cref="FileActions.RenameManyAsync"/>.
/// </summary>
public static class BatchRenameDialog
{
    /// <summary>
    /// The new names, one for each of <paramref name="paths"/> in that order, or null when cancelled. <paramref name="where"/>
    /// names the folder of each file, for found items, so that two files of one name can be told apart.
    /// </summary>
    public static async Task<IReadOnlyList<string>?> AskAsync(Window owner, IReadOnlyList<string> paths, IReadOnlyList<string>? where)
    {
        // What the folders hold now, so the preview can tell a name that another item has. Read once: an item that comes
        // later is refused when the renaming starts, never replaced.
        var folders = paths.Select(p => Path.GetDirectoryName(p) ?? string.Empty).Distinct(PathResolver.Comparer).ToList();
        var held = await Task.Run(() => folders.ToDictionary(f => f, UndoHistory.NamesIn, PathResolver.Comparer));
        bool Taken(string target) =>
            held.TryGetValue(Path.GetDirectoryName(target) ?? string.Empty, out var names) && names.Contains(PathResolver.NameOf(target));
        var oldNames = paths.Select(PathResolver.NameOf).ToList();
        var folderOf = where is null ? null : paths.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => where[x.i], StringComparer.Ordinal);

        var numberMode = new RadioButton { Name = "NumberMode", Content = Tr("Number"), GroupName = "RenameMode", IsChecked = true, Classes = { "segment" } };
        var replaceMode = new RadioButton { Name = "ReplaceMode", Content = Tr("Find and replace"), GroupName = "RenameMode", Classes = { "segment" } };
        var pattern = new TextBox { Name = "PatternBox", PlaceholderText = "HD##", Classes = { "field" } };
        // From where the numbers of an earlier batch ended; 0 is allowed, for names such as Photo000.
        var start = new NumericUpDown { Name = "StartBox", Value = 1, Minimum = 0, Maximum = 999_999_999, Increment = 1, FormatString = "0", MinWidth = 120, VerticalAlignment = VerticalAlignment.Center };
        var startLabel = new TextBlock { Text = Tr("Start at"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
        var numberLine = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetColumn(startLabel, 1);
        Grid.SetColumn(start, 2);
        numberLine.Children.AddRange([pattern, startLabel, start]);
        var find = new TextBox { Name = "FindBox", PlaceholderText = Tr("Find"), Classes = { "field" } };
        var with = new TextBox { Name = "ReplaceBox", PlaceholderText = Tr("Replace with"), Classes = { "field" } };
        var numberPanel = new StackPanel
        {
            Spacing = 6,
            Children = { numberLine, Hint(Tr("Each # is a digit of the number, counted in the order shown: HD## gives HD01, HD02 and on. The extension stays.")) }
        };
        var replacePanel = new StackPanel
        {
            Spacing = 6,
            IsVisible = false,
            Children = { find, with, Hint(Tr("The text is found exactly as written, capitals too. The extension stays.")) }
        };
        var summary = new TextBlock { Name = "RenameSummary", TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
        var preview = new ListBox { Name = "RenamePreview", Height = 300, Focusable = false, ItemTemplate = new FuncDataTemplate<RenameRow?>((row, _) => row is null ? new Panel() : Row(row, folderOf)) };

        var accept = new Button { Name = "AcceptButton", Content = Tr("Rename"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        var cancel = new Button { Name = "CancelButton", Content = Tr("Cancel"), MinWidth = 90, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };

        var dialog = new Window
        {
            Title = Tr("Rename {0} files", paths.Count),
            Width = 600,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = owner.Icon,
            Topmost = owner.Topmost,
            Content = new StackPanel
            {
                Margin = new Thickness(18),
                Spacing = 12,
                Children =
                {
                    new UniformGrid { Rows = 1, Children = { numberMode, replaceMode } },
                    numberPanel,
                    replacePanel,
                    summary,
                    preview,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { accept, cancel }
                    }
                }
            }
        };

        IReadOnlyList<string>? names = null;
        void Update()
        {
            var numbering = numberMode.IsChecked == true;
            numberPanel.IsVisible = numbering;
            replacePanel.IsVisible = !numbering;
            var from = start.Value is { } value && value >= 0 && value == decimal.Truncate(value) ? (int)value : -1;
            names = numbering ? BatchRename.Numbered(oldNames, pattern.Text ?? string.Empty, from) : BatchRename.Replaced(oldNames, find.Text ?? string.Empty, with.Text ?? string.Empty);
            var rows = names is null ? paths.Select(p => new RenameRow(p, PathResolver.NameOf(p))).ToList() : BatchRename.Preview(paths, names, Taken);
            preview.ItemsSource = rows;

            var problems = rows.Count(r => r.Problem is not null);
            accept.IsEnabled = names is not null && problems == 0;
            if (names is null)
                summary.Text = BatchRename.PatternProblem(pattern.Text ?? string.Empty) ?? Tr("Start at a whole number, 0 or more.");
            else if (problems > 0)
                summary.Text = Tr("{0} file(s) cannot get the new name. Change the pattern, or the selection.", problems);
            else
                summary.Text = Tr("{0} of {1} file(s) get a new name.", rows.Count(r => !r.Unchanged), rows.Count);
            Mark(summary, names is null || problems > 0);
        }

        numberMode.IsCheckedChanged += (_, _) => Update();
        start.ValueChanged += (_, _) => Update();
        foreach (var box in new[] { pattern, find, with })
            box.TextChanged += (_, _) => Update();
        Update();

        accept.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        // As in the other questions: accepted when Enter comes up again, so the rest of the key press does not reach the list.
        var enterDown = false;
        foreach (var box in new Control[] { pattern, find, with, start })
        {
            box.KeyDown += (_, e) => enterDown |= e.Key == Key.Enter;
            box.KeyUp += (_, e) =>
            {
                if (e.Key == Key.Enter && enterDown && accept.IsEnabled)
                    dialog.Close(true);
            };
        }

        dialog.Opened += (_, _) => pattern.Focus();
        replaceMode.IsCheckedChanged += (_, _) =>
        {
            if (replaceMode.IsChecked == true)
                find.Focus();
        };
        return await dialog.ShowDialog<bool?>(owner) == true ? names : null;
    }

    private static TextBlock Hint(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };

    /// <summary>Shows a text in the colour of errors, or as it was.</summary>
    private static void Mark(TextBlock text, bool problem)
    {
        if (problem)
            text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable("ErrorBrush"));
        else
            text.ClearValue(TextBlock.ForegroundProperty);
    }

    /// <summary>One file: its name now and the one it gets, its folder for found items, and what stands in the way.</summary>
    private static Control Row(RenameRow row, Dictionary<string, string>? folderOf)
    {
        var name = new TextBlock { Text = row.OldName, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var arrow = new TextBlock { Text = "→", Margin = new Thickness(8, 0), Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center };
        var newName = row.Unchanged
            ? new TextBlock { Text = Tr("unchanged"), Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center }
            : new TextBlock { Text = row.NewName, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*") };
        Grid.SetColumn(arrow, 1);
        Grid.SetColumn(newName, 2);
        line.Children.AddRange([name, arrow, newName]);

        var lines = new StackPanel { Spacing = 1, Children = { line } };
        if (folderOf is not null && folderOf.TryGetValue(row.Path, out var folder))
            lines.Children.Add(new TextBlock { Text = folder, TextTrimming = TextTrimming.PrefixCharacterEllipsis, Classes = { "subtle" } });
        if (row.Problem is not null)
        {
            var problem = new TextBlock { Text = row.Problem, TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
            Mark(problem, true);
            lines.Children.Add(problem);
        }

        return lines;
    }
}
