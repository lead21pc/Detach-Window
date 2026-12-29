using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// The panel for going to another folder, opened by one pane over its own list and tied to it. It offers the panes that
/// are open elsewhere (going there brings that pane forward and moves nothing), the folders this pane went through, and
/// on request a tree that starts above the current folder and reads a branch only when it is opened. Only choosing a
/// folder's name takes this pane there; the panel then closes. Nothing of it is kept.
/// </summary>
public sealed class JumpPanel : Popup
{
    /// <summary>An open pane elsewhere: its window id and folder.</summary>
    public sealed record OpenPane(Guid Id, string Folder);

    private sealed record Entry(string Kind, string Text, string? Detail = null, string? Folder = null, Guid Pane = default);

    /// <summary>A folder of the tree as shown: its place, whether it is open, and what reading it found.</summary>
    private sealed class Node(string path, int depth)
    {
        public string Path { get; } = path;
        public int Depth { get; } = depth;
        public bool Expanded { get; set; }
        public bool Loading { get; set; }
        public string? Error { get; set; }
        public List<Node>? Children { get; set; }
    }

    private readonly string _current;
    private readonly bool _showHidden;
    private readonly Action<Guid> _goToPane;
    private readonly Func<string, Task<bool>> _navigate;
    private readonly ListBox _entries = new() { Name = "JumpEntries", Background = Brushes.Transparent, MaxHeight = 300 };
    private readonly ListBox _tree = new() { Name = "JumpTree", Background = Brushes.Transparent, MaxHeight = 320, IsVisible = false };
    private readonly ObservableCollection<Node> _rows = new();
    private string _root;
    private List<Node> _top = [];

    public JumpPanel(string current, bool showHidden, IReadOnlyList<OpenPane> open, IReadOnlyList<string> visited, Action<Guid> goToPane, Func<string, Task<bool>> navigate)
    {
        _current = current;
        _showHidden = showHidden;
        _goToPane = goToPane;
        _navigate = navigate;
        _root = FolderTree.RootFor(current);
        Name = "JumpPanel";
        IsLightDismissEnabled = true;

        var entries = new List<Entry>();
        if (open.Count > 0)
            entries.Add(new Entry("header", Tr("Go to an open pane")));
        entries.AddRange(open.Select(p => new Entry("pane", PathResolver.NameOf(p.Folder), p.Folder, p.Folder, p.Id)));
        if (visited.Count > 0)
            entries.Add(new Entry("header", Tr("Visited in this pane")));
        entries.AddRange(visited.Select(f => new Entry("visited", PathResolver.NameOf(f), f, f)));
        entries.Add(new Entry("browse", Tr("Browse other folders...")));
        _entries.ItemsSource = entries;
        _entries.ItemTemplate = new FuncDataTemplate<Entry?>((entry, _) => entry is null ? new Panel() : EntryView(entry));
        _entries.ContainerPrepared += (_, e) =>
        {
            if (e.Container.DataContext is Entry { Kind: "header" })
            {
                e.Container.IsEnabled = false;
                e.Container.Focusable = false;
            }
        };
        _entries.AddHandler(TappedEvent, (_, e) => Choose(EntryAt(e.Source)));
        _entries.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _entries.SelectedItem is Entry entry)
            {
                e.Handled = true;
                Choose(entry);
            }
        };

        _tree.ItemsSource = _rows;
        _tree.ItemTemplate = new FuncDataTemplate<Node?>((node, _) => node is null ? new Panel() : NodeView(node));
        _tree.AddHandler(TappedEvent, (_, e) =>
        {
            // The arrow only opens or closes a branch; the name goes there.
            if (e.Source is StyledElement { DataContext: Node node } source && !IsInExpander(source))
                Go(node.Path);
        });
        _tree.KeyDown += OnTreeKey;

        Child = new Border
        {
            Name = "JumpFrame",
            Width = 340,
            Padding = new Thickness(6),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Spacing = 4, Children = { _entries, _tree } }
        };
        ((Border)Child).Bind(Border.BackgroundProperty, ((Border)Child).GetResourceObservable("PopupBrush"));
        ((Border)Child).Bind(Border.BorderBrushProperty, ((Border)Child).GetResourceObservable("LineBrush"));
        ((Border)Child).Bind(Border.CornerRadiusProperty, ((Border)Child).GetResourceObservable("StyleCorner"));
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                IsOpen = false;
            }
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _entries.SelectedItem = entries.FirstOrDefault(x => x.Kind != "header");
            (_entries.ContainerFromItem(_entries.SelectedItem!) ?? (Control)_entries).Focus();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private static Entry? EntryAt(object? source) => (source as StyledElement)?.DataContext as Entry;

    private static Control EntryView(Entry entry)
    {
        if (entry.Kind == "header")
            return new TextBlock { Text = entry.Text, Classes = { "subtle" }, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) };
        if (entry.Kind == "browse")
            return new TextBlock { Name = "BrowseEntry", Text = entry.Text };
        var lines = new StackPanel { Spacing = 0, Children = { new TextBlock { Text = entry.Text, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis } } };
        lines.Children.Add(new TextBlock { Text = entry.Detail, Classes = { "subtle" }, TextTrimming = TextTrimming.PrefixCharacterEllipsis });
        ToolTip.SetTip(lines, entry.Detail);
        return lines;
    }

    private void Choose(Entry? entry)
    {
        switch (entry)
        {
            case { Kind: "pane" }:
                // Brings that pane forward as it is: this pane, a linked one and every place stay put.
                IsOpen = false;
                _goToPane(entry.Pane);
                break;
            case { Kind: "visited", Folder: { } folder }:
                Go(folder);
                break;
            case { Kind: "browse" }:
                ShowTree();
                break;
        }
    }

    private void ShowTree()
    {
        if (_tree.IsVisible)
            return;
        _tree.IsVisible = true;
        Reroot(_root);
    }

    /// <summary>The tree from <paramref name="root"/> on: a line to go one folder up, then its folders.</summary>
    private void Reroot(string root)
    {
        _root = root;
        _top = [];
        _rootError = null;
        _rows.Clear();
        _ = LoadAsync(null);
    }

    /// <summary>Reads the folders of a branch, or of the root for null, off the UI thread, and shows them or why not.</summary>
    private async Task LoadAsync(Node? node)
    {
        var folder = node?.Path ?? _root;
        if (node is not null)
        {
            node.Loading = true;
            node.Error = null;
            Refresh();
        }

        var (folders, error) = await Task.Run(() => FolderTree.Subfolders(folder, _showHidden));
        // The root moved on meanwhile.
        if (node is null && !WorkspaceCoordinator.PathsEqual(folder, _root) && !(PathResolver.IsThisPc(folder) && PathResolver.IsThisPc(_root)))
            return;
        var depth = node is null ? 0 : node.Depth + 1;
        var children = folders.Select(f => new Node(f, depth)).ToList();
        if (node is null)
        {
            _top = children;
            _rootError = error;
        }
        else
        {
            node.Loading = false;
            node.Error = error;
            node.Children = error is null ? children : null;
            node.Expanded = error is null;
        }

        Refresh();
    }

    private string? _rootError;

    /// <summary>Lays the open branches out as lines, the folders inside each under it.</summary>
    private void Refresh()
    {
        var selected = (_tree.SelectedItem as Node)?.Path;
        _rows.Clear();
        if (PathResolver.ParentOf(_root) is { } up)
            _rows.Add(new Node(up, -1));

        if (_rootError is not null)
            _rows.Add(new Node(_root, 0) { Error = _rootError });
        void Add(IEnumerable<Node> nodes)
        {
            foreach (var node in nodes)
            {
                _rows.Add(node);
                if (node.Expanded && node.Children is { } children)
                    Add(children);
            }
        }

        Add(_top);
        if (selected is not null && _rows.FirstOrDefault(r => r.Path == selected && r.Depth >= 0) is { } again)
            _tree.SelectedItem = again;
    }

    private Control NodeView(Node node)
    {
        // The line that goes one folder up from where the tree starts.
        if (node.Depth < 0)
        {
            var up = new TextBlock { Name = "TreeUp", Text = Tr("Up to {0}", PathResolver.NameOf(node.Path)), Classes = { "subtle" } };
            up.Tapped += (_, e) =>
            {
                e.Handled = true;
                Reroot(node.Path);
            };
            return up;
        }

        var expander = new Button
        {
            Name = "ExpandButton",
            Content = node.Loading ? "…" : node.Expanded ? "▾" : "▸",
            Classes = { "tool" },
            Width = 22,
            Height = 22,
            Tag = "expander",
        };
        ToolTip.SetTip(expander, node.Expanded ? Tr("Close this branch") : Tr("Open this branch"));
        expander.Click += (_, e) =>
        {
            e.Handled = true;
            Toggle(node);
        };
        var name = new TextBlock
        {
            Text = PathResolver.NameOf(node.Path),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = WorkspaceCoordinator.PathsEqual(node.Path, _current) ? FontWeight.SemiBold : FontWeight.Normal,
        };
        var line = new DockPanel { Margin = new Thickness(node.Depth * 16, 0, 0, 0), Background = Brushes.Transparent };
        DockPanel.SetDock(expander, Dock.Left);
        line.Children.Add(expander);
        line.Children.Add(name);
        ToolTip.SetTip(line, node.Path);
        if (node.Error is null)
            return line;

        var retry = new Button { Name = "RetryButton", Content = Tr("Try again"), Padding = new Thickness(8, 2), Margin = new Thickness(6, 0, 0, 0), Tag = "expander" };
        retry.Click += (_, e) =>
        {
            e.Handled = true;
            if (node.Depth == 0 && WorkspaceCoordinator.PathsEqual(node.Path, _root))
                Reroot(_root);
            else
                _ = LoadAsync(node);
        };
        var problem = new TextBlock { Text = node.Error, TextWrapping = TextWrapping.Wrap, Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center };
        problem.Bind(TextBlock.ForegroundProperty, problem.GetResourceObservable("ErrorBrush"));
        return new StackPanel
        {
            Children =
            {
                line,
                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(node.Depth * 16 + 22, 0, 0, 2), Children = { problem, retry } }
            }
        };
    }

    private static bool IsInExpander(StyledElement element)
    {
        for (var e = element; e is not null; e = e.Parent as StyledElement)
        {
            if (e is Button { Tag: "expander" })
                return true;
            if (e is ListBoxItem)
                return false;
        }

        return false;
    }

    /// <summary>Opens a branch, reading it the first time, or closes it.</summary>
    private void Toggle(Node node)
    {
        if (node.Depth < 0 || node.Loading)
            return;
        if (node.Expanded)
        {
            node.Expanded = false;
            Refresh();
        }
        else if (node.Children is null)
            _ = LoadAsync(node);
        else
        {
            node.Expanded = true;
            Refresh();
        }
    }

    private void OnTreeKey(object? sender, KeyEventArgs e)
    {
        if (_tree.SelectedItem is not Node node)
            return;
        switch (e.Key)
        {
            case Key.Right when !node.Expanded:
                e.Handled = true;
                Toggle(node);
                break;
            case Key.Left when node.Expanded:
                e.Handled = true;
                Toggle(node);
                break;
            case Key.Enter:
                e.Handled = true;
                if (node.Depth < 0)
                    Reroot(node.Path);
                else
                    Go(node.Path);
                break;
        }
    }

    /// <summary>Takes the pane that opened the panel to the folder; the panel closes once it is there.</summary>
    private async void Go(string folder)
    {
        try
        {
            if (await _navigate(folder))
                IsOpen = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The pane tells what went wrong; the panel stays for another choice.
        }
    }
}
