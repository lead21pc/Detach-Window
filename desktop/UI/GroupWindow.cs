using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>Several folders bound into one window.</summary>
public sealed class GroupWindow : GlassWindow
{
    /// <summary>This close to the edge of the window, folders join beside all panes instead of one.</summary>
    private const double EdgeWidth = 26;

    private readonly Panel _panes = new() { Name = "Panes" };
    private string _shownShape = "";
    private List<Guid> _shownMembers = new();

    /// <summary>
    /// The pane that fills the window for a while. Only the view changes: the shape of the group, its sizes and every
    /// other pane stay as they are, and a change of the group shows all panes again.
    /// </summary>
    private Guid? _zoomed;

    public GroupWindow(Guid groupId, WorkspaceCoordinator coordinator, WindowHost host) : base(groupId, coordinator, host)
    {
        Body = _panes;
    }

    protected override IEnumerable<Button> ExtraTools
    {
        get
        {
            var detach = Icons.Button("DetachAllButton", Tr("Detach all: every folder returns to its place"), Icons.Detach);
            detach.Click += (_, _) => Host.DetachGroup(Id);
            yield return detach;
        }
    }

    private IEnumerable<FolderPane> Panes => PanesIn(_panes);

    private static IEnumerable<FolderPane> PanesIn(Panel panel) =>
        panel.Children.SelectMany(child => child is FolderPane pane ? [pane] : child is Panel inner ? PanesIn(inner) : []);

    public bool Shows(FolderGroupState group) => _shownShape == group.Shape.ToString() && _shownMembers.SequenceEqual(group.MemberIds);

    public Guid? Zoomed => _zoomed;

    /// <summary>Gives every pane up, so the windows that take over can show them.</summary>
    public void ReleasePanes()
    {
        foreach (var pane in Panes.ToList())
            ((Panel)pane.Parent!).Children.Remove(pane);
        _panes.Children.Clear();
    }

    /// <summary>Shows the group as it is now, with all its panes.</summary>
    public void Rebuild()
    {
        _zoomed = null;
        ShowPanes();
    }

    /// <summary>Lets this pane fill the window, or, when it does already, shows all panes again.</summary>
    public void Zoom(Guid windowId)
    {
        if (Coordinator.FindGroup(Id) is not { } group || !group.MemberIds.Contains(windowId))
            return;
        _zoomed = _zoomed == windowId ? null : windowId;
        ShowPanes();
    }

    private void ShowPanes()
    {
        if (Coordinator.FindGroup(Id) is not { } group)
            return;

        UpdateTitle();
        ReleasePanes();
        var next = 0;
        _shownShape = group.Shape.ToString();
        _shownMembers = group.MemberIds.ToList();
        if (_zoomed is { } zoomed)
        {
            // The others keep their number and go on watching their folders; they are only not on screen.
            for (var i = 0; i < group.MemberIds.Count; i++)
                Host.PaneFor(group.MemberIds[i]).SetHost(this, slot: i + 1, zoomed: group.MemberIds[i] == zoomed ? group.MemberIds.Count : null);
            _panes.Children.Add(Host.PaneFor(zoomed));
            return;
        }

        _panes.Children.Add(Build(group.Shape));

        Control Build(PaneLayout part)
        {
            if (part.Parts.Count == 0)
            {
                var pane = Host.PaneFor(group.MemberIds[next]);
                pane.SetHost(this, slot: ++next);
                return pane;
            }

            var grid = new Grid();
            for (var i = 0; i < part.Parts.Count; i++)
            {
                if (i > 0)
                {
                    var bar = new PaneSplitter(part.Split == SplitKind.Columns ? Orientation.Vertical : Orientation.Horizontal, i * 2 - 1);
                    bar.DragCompleted += (_, _) => SaveSizes(part, grid);
                    Add(bar, GridLength.Auto, i * 2 - 1);
                }

                Add(Build(part.Parts[i]), new GridLength(part.Parts[i].Size, GridUnitType.Star), i * 2);
            }

            return grid;

            void Add(Control child, GridLength size, int index)
            {
                if (part.Split == SplitKind.Columns)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition(size));
                    Grid.SetColumn(child, index);
                }
                else
                {
                    grid.RowDefinitions.Add(new RowDefinition(size));
                    Grid.SetRow(child, index);
                }

                grid.Children.Add(child);
            }
        }
    }

    private void SaveSizes(PaneLayout part, Grid grid)
    {
        part.SetSizes(part.Split == SplitKind.Columns
            ? grid.ColumnDefinitions.Where(c => c.Width.IsStar).Select(c => c.Width.Value).ToList()
            : grid.RowDefinitions.Where(r => r.Height.IsStar).Select(r => r.Height.Value).ToList());
        _shownShape = Coordinator.FindGroup(Id)?.Shape.ToString() ?? "";
        Host.SaveState();
    }

    protected override DropPlace PlaceAt(Point point, Rect body)
    {
        var (left, top) = (point.X - body.X, point.Y - body.Y);
        var edges = new[] { (Side.Left, left), (Side.Right, body.Width - left), (Side.Top, top), (Side.Bottom, body.Height - top) };
        var (side, distance) = edges.MinBy(e => e.Item2);
        if (distance < EdgeWidth)
            return new DropPlace(side);

        foreach (var pane in Panes)
        {
            if (pane.TranslatePoint(default, this) is { } corner && new Rect(corner, pane.Bounds.Size) is var area && area.Contains(point))
                return new DropPlace(SideAt(point, area), pane.WindowId);
        }

        return default;
    }

    public void UpdateTitle()
    {
        if (Coordinator.FindGroup(Id) is not { } group)
            return;
        var folders = group.MemberIds.Select(id => PathResolver.NameOf(Coordinator.FindWindow(id)?.Directory ?? "")).ToList();
        SetTitle(string.Join("  +  ", folders), Tr("{0} ({1} panes) — FoldCall", group.Name, folders.Count), group.Name);
    }

    protected override void RecordBounds(WindowBounds bounds, bool maximized)
    {
        if (Coordinator.FindGroup(Id) is { } group)
            Coordinator.UpdateGroupBounds(Id, maximized ? group.GroupBounds with { IsMaximized = true } : bounds);
    }

    protected override void OnClosedByUser() => Host.OnGroupWindowClosedByUser(this);
}
