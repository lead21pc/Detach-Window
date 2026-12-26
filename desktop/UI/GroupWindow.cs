using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using FolderWorkspace.Core;

namespace FolderWorkspace.UI;

/// <summary>Several folders bound into one window.</summary>
public sealed class GroupWindow : GlassWindow
{
    private readonly Grid _grid = new() { Name = "PaneGrid" };

    public GroupWindow(Guid groupId, WorkspaceCoordinator coordinator, WindowHost host) : base(groupId, coordinator, host)
    {
        Body = _grid;
    }

    protected override IEnumerable<Button> ExtraTools
    {
        get
        {
            var detach = Icons.Button("DetachAllButton", "Detach all: every folder returns to its place", Icons.Detach);
            detach.Click += (_, _) => Host.DetachGroup(Id);
            yield return detach;
        }
    }

    public bool Shows(IReadOnlyList<Guid> members) =>
        _grid.Children.OfType<FolderPane>().Select(p => p.WindowId).SequenceEqual(members);

    /// <summary>Gives every pane up, so the windows that take over can show them.</summary>
    public void ReleasePanes()
    {
        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.RowDefinitions.Clear();
    }

    public void Rebuild()
    {
        if (Coordinator.FindGroup(Id) is not { } group)
            return;

        UpdateTitle();
        ReleasePanes();

        var dims = WorkspaceCoordinator.ComputeGridDimensions(group.Layout, group.MemberIds.Count);
        for (var c = 0; c < dims.Columns; c++)
        {
            if (c > 0)
                _grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            _grid.ColumnDefinitions.Add(new ColumnDefinition(Star(group.ColumnRatios, c)));
        }

        for (var r = 0; r < dims.Rows; r++)
        {
            if (r > 0)
                _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _grid.RowDefinitions.Add(new RowDefinition(Star(group.RowRatios, r)));
        }

        for (var i = 0; i < group.MemberIds.Count; i++)
        {
            var pane = Host.PaneFor(group.MemberIds[i]);
            pane.SetHost(this, slot: i + 1);
            Grid.SetColumn(pane, i % dims.Columns * 2);
            Grid.SetRow(pane, i / dims.Columns * 2);
            _grid.Children.Add(pane);
        }

        for (var c = 1; c < dims.Columns; c++)
            AddSplitter(Orientation.Vertical, c * 2 - 1);
        for (var r = 1; r < dims.Rows; r++)
            AddSplitter(Orientation.Horizontal, r * 2 - 1);
    }

    public void UpdateTitle()
    {
        if (Coordinator.FindGroup(Id) is not { } group)
            return;
        var folders = group.MemberIds.Select(id => PathResolver.NameOf(Coordinator.FindWindow(id)?.Directory ?? "")).ToList();
        SetTitle(string.Join("  +  ", folders), $"{group.Name} ({folders.Count} panes) — FolderWorkspace", group.Name);
    }

    protected override void RecordBounds(WindowBounds bounds, bool maximized)
    {
        if (Coordinator.FindGroup(Id) is { } group)
            Coordinator.UpdateGroupBounds(Id, maximized ? group.GroupBounds with { IsMaximized = true } : bounds);
    }

    protected override void OnClosedByUser() => Host.OnGroupWindowClosedByUser(this);

    private static GridLength Star(List<double> ratios, int index) =>
        new(Math.Max(WorkspaceCoordinator.MinRatio, index < ratios.Count ? ratios[index] : 1.0), GridUnitType.Star);

    private void AddSplitter(Orientation orientation, int index)
    {
        var splitter = new PaneSplitter(orientation, index);
        splitter.DragCompleted += (_, _) => SaveRatios();
        if (orientation == Orientation.Vertical)
        {
            Grid.SetColumn(splitter, index);
            Grid.SetRowSpan(splitter, _grid.RowDefinitions.Count);
        }
        else
        {
            Grid.SetRow(splitter, index);
            Grid.SetColumnSpan(splitter, _grid.ColumnDefinitions.Count);
        }

        _grid.Children.Add(splitter);
    }

    private void SaveRatios()
    {
        Coordinator.UpdateColumnRatios(Id, _grid.ColumnDefinitions.Where(c => c.Width.IsStar).Select(c => c.Width.Value).ToList());
        Coordinator.UpdateRowRatios(Id, _grid.RowDefinitions.Where(r => r.Height.IsStar).Select(r => r.Height.Value).ToList());
        Host.SaveState();
    }
}
