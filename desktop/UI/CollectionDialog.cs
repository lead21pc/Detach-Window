using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// The look at the collection before it is copied: the folder it goes into, each file with the folder it is in, and a way
/// to take a file out. After the copy each line tells where the file arrived or why it did not; what arrived has left the
/// collection, what did not is still in it.
/// </summary>
public static class CollectionDialog
{
    /// <summary>One line: a file of the collection, or the outcome of the last copy for it.</summary>
    private sealed record Line(string Path, string? Arrived, string? Problem, bool InCollection);

    /// <summary>
    /// Shows the collection for copying into <paramref name="target"/>; <paramref name="copy"/> does the copy. Returns the
    /// report of the last copy, or null when nothing was copied.
    /// </summary>
    public static async Task<FileReport?> ShowAsync(
        Window owner,
        FileCollection collection,
        string target,
        Func<IReadOnlyList<string>, nint, Task<(FileReport Report, IReadOnlyList<CollectedOutcome> Outcomes)>> copy)
    {
        var into = new SelectableTextBlock { Name = "CollectionTarget", Text = target, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        var summary = new TextBlock { Name = "CollectionSummary", TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
        var names = new TextBlock { Name = "CollectionNames", Text = Tr("A file whose name is taken is copied under another name. The files already there stay as they are."), TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
        var lines = new ListBox { Name = "CollectionLines", Height = 300, Focusable = false };
        var accept = new Button { Name = "AcceptButton", Content = Tr("Copy"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        var close = new Button { Name = "CancelButton", Content = Tr("Close"), MinWidth = 90, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };

        var dialog = new Window
        {
            Title = Tr("Copy the collection"),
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
                    new StackPanel { Spacing = 2, Children = { new TextBlock { Text = Tr("Into this folder:"), Classes = { "subtle" } }, into } },
                    names,
                    summary,
                    lines,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { accept, close }
                    }
                }
            }
        };

        // Files that are gone are marked when the dialog opens, and are not copied. A file that was renamed or moved
        // meanwhile cannot be followed.
        var gone = new HashSet<string>(PathResolver.Comparer);
        IReadOnlyList<CollectedOutcome>? last = null;
        FileReport? report = null;
        var busy = false;

        void Update()
        {
            var shown = new List<Line>();
            if (last is not null)
                shown.AddRange(last.Where(o => o.Arrived).Select(o => new Line(o.From, o.To, null, false)));
            shown.AddRange(collection.Files.Select(f => new Line(f.Path, null, gone.Contains(f.Path) ? Tr("It is no longer there.") : f.Problem, true)));
            lines.ItemsSource = shown;

            var waiting = collection.Files.Count(f => !gone.Contains(f.Path));
            accept.IsEnabled = !busy && waiting > 0;
            close.IsEnabled = !busy;
            if (last is not null)
                summary.Text = report?.Message.TrimEnd('.') is { Length: > 0 } message
                    ? (collection.Count == 0 ? $"{message}." : Tr("{0}. {1} file(s) are still in the collection.", message, collection.Count))
                    : null;
            else if (gone.Count > 0)
                summary.Text = Tr("{0} file(s) will be copied. {1} file(s) are no longer there and stay out.", waiting, gone.Count);
            else
                summary.Text = Tr("{0} file(s) will be copied.", waiting);
        }

        Control Row(Line line)
        {
            var name = new TextBlock { Text = PathResolver.NameOf(line.Path), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            top.Children.Add(name);
            if (line.Arrived is null && line.InCollection)
            {
                var remove = new Button { Content = "✕", Classes = { "tool" }, Height = 22, Width = 26 };
                ToolTip.SetTip(remove, Tr("Take out of the collection"));
                remove.Click += (_, _) =>
                {
                    collection.Remove(line.Path);
                    gone.Remove(line.Path);
                    Update();
                };
                Grid.SetColumn(remove, 1);
                top.Children.Add(remove);
            }

            var rows = new StackPanel { Spacing = 1, Children = { top } };
            rows.Children.Add(new TextBlock { Text = Path.GetDirectoryName(line.Path) ?? string.Empty, TextTrimming = TextTrimming.PrefixCharacterEllipsis, Classes = { "subtle" } });
            // Where it is now, as Windows reported the file it made: never a name worked out beforehand.
            if (line.Arrived is { } arrived)
                rows.Children.Add(new TextBlock { Text = $"→ {arrived}", TextTrimming = TextTrimming.PrefixCharacterEllipsis });
            if (line.Problem is not null)
            {
                var problem = new TextBlock { Text = line.Problem, TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } };
                problem.Bind(TextBlock.ForegroundProperty, problem.GetResourceObservable("ErrorBrush"));
                rows.Children.Add(problem);
            }

            ToolTip.SetTip(rows, line.Arrived is { } to ? $"{line.Path}\n→ {to}" : line.Path);
            return rows;
        }

        lines.ItemTemplate = new FuncDataTemplate<Line?>((line, _) => line is null ? new Panel() : Row(line));
        Update();

        dialog.Opened += async (_, _) =>
        {
            var paths = collection.Files.Select(f => f.Path).ToList();
            foreach (var path in await Task.Run(() => paths.Where(p => !File.Exists(p)).ToList()))
                gone.Add(path);
            Update();
        };

        accept.Click += async (_, _) =>
        {
            busy = true;
            Update();
            var files = collection.Files.Select(f => f.Path).Where(p => !gone.Contains(p)).ToList();
            var (done, outcomes) = await copy(files, dialog.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
            collection.Settle(outcomes);
            gone.RemoveWhere(p => !collection.Contains(p));
            report = done;
            last = outcomes;
            busy = false;
            Update();
        };
        close.Click += (_, _) => dialog.Close();
        dialog.Closing += (_, e) => e.Cancel = busy;

        await dialog.ShowDialog(owner);
        return report;
    }
}
