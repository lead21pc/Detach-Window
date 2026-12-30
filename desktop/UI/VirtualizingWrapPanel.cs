using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace FoldCall.UI;

/// <summary>
/// Lays tiles of one fixed size out in rows, or with <see cref="FillsColumns"/> down a column and on to the next, and only
/// creates the ones on screen.
/// </summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel
{
    private readonly SortedDictionary<int, Control> _realized = new();
    private readonly Stack<Control> _pool = new();
    private Rect _viewport;

    /// <summary>How many tiles fit in one row, or with <see cref="FillsColumns"/> in one column.</summary>
    private int _perLine = 1;

    public VirtualizingWrapPanel() => EffectiveViewportChanged += (_, e) =>
    {
        _viewport = e.EffectiveViewport;
        InvalidateMeasure();
    };

    private Size _tileSize = new(112, 124);

    public Size TileSize
    {
        get => _tileSize;
        set
        {
            if (_tileSize == value)
                return;
            _tileSize = value;
            InvalidateMeasure();
        }
    }

    /// <summary>Tiles go down a column and then on to the next one, scrolling sideways, as the List view of Explorer.</summary>
    public bool FillsColumns { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        if (FillsColumns)
        {
            var height = double.IsFinite(available.Height) ? available.Height : TileSize.Height;
            _perLine = Math.Max(1, (int)(height / TileSize.Height));
            var columns = (Items.Count + _perLine - 1) / _perLine;
            // One extra column on each side, so scrolling does not show gaps.
            Realize(Math.Max(0, (int)(_viewport.Left / TileSize.Width) - 1) * _perLine,
                Math.Min(Items.Count, ((int)(_viewport.Right / TileSize.Width) + 2) * _perLine));
            return new Size(columns * TileSize.Width, height);
        }

        var width = double.IsFinite(available.Width) ? available.Width : TileSize.Width;
        _perLine = Math.Max(1, (int)(width / TileSize.Width));
        var rows = (Items.Count + _perLine - 1) / _perLine;

        // One extra row above and below, so scrolling does not show gaps.
        Realize(Math.Max(0, (int)(_viewport.Top / TileSize.Height) - 1) * _perLine,
            Math.Min(Items.Count, ((int)(_viewport.Bottom / TileSize.Height) + 2) * _perLine));
        return new Size(width, rows * TileSize.Height);
    }

    /// <summary>Makes the tiles from <paramref name="first"/> up to <paramref name="last"/>, and lets go of the others.</summary>
    private void Realize(int first, int last)
    {
        foreach (var index in _realized.Keys.Where(i => (i < first || i >= last) && !_realized[i].IsKeyboardFocusWithin).ToList())
            Recycle(index);
        for (var i = first; i < last; i++)
            Realize(i);
        foreach (var tile in _realized.Values)
            tile.Measure(TileSize);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var (index, tile) in _realized)
            tile.Arrange(RectOf(index));
        return final;
    }

    private Rect RectOf(int index) => FillsColumns
        ? new(new Point(index / _perLine * TileSize.Width, index % _perLine * TileSize.Height), TileSize)
        : new(new Point(index % _perLine * TileSize.Width, index / _perLine * TileSize.Height), TileSize);

    private Control Realize(int index)
    {
        if (_realized.TryGetValue(index, out var tile))
            return tile;

        var generator = ItemContainerGenerator!;
        var item = Items[index];
        generator.NeedsContainer(item, index, out var recycleKey);
        var isNew = !_pool.TryPop(out tile);
        tile ??= generator.CreateContainer(item, index, recycleKey);
        tile.IsVisible = true;
        generator.PrepareItemContainer(tile, item, index);
        if (isNew)
            AddInternalChild(tile);
        generator.ItemContainerPrepared(tile, item, index);
        _realized[index] = tile;
        return tile;
    }

    private void Recycle(int index)
    {
        if (!_realized.Remove(index, out var tile))
            return;
        ItemContainerGenerator!.ClearItemContainer(tile);
        tile.IsVisible = false;
        _pool.Push(tile);
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        InvalidateMeasure();
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                Shift(e.NewStartingIndex, e.NewItems!.Count);
                break;
            case NotifyCollectionChangedAction.Remove:
                for (var i = 0; i < e.OldItems!.Count; i++)
                    Recycle(e.OldStartingIndex + i);
                Shift(e.OldStartingIndex, -e.OldItems.Count);
                break;
            default:
                foreach (var index in _realized.Keys.ToList())
                    Recycle(index);
                break;
        }
    }

    private void Shift(int from, int by)
    {
        var moved = _realized.Where(p => p.Key >= from).ToList();
        foreach (var (index, _) in moved)
            _realized.Remove(index);
        foreach (var (index, tile) in moved)
        {
            _realized[index + by] = tile;
            ItemContainerGenerator!.ItemContainerIndexChanged(tile, index, index + by);
        }
    }

    protected override Control? ContainerFromIndex(int index) => _realized.GetValueOrDefault(index);

    protected override int IndexFromContainer(Control container)
    {
        foreach (var (index, tile) in _realized)
        {
            if (ReferenceEquals(tile, container))
                return index;
        }

        return -1;
    }

    protected override IEnumerable<Control> GetRealizedContainers() => _realized.Values;

    protected override Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count)
            return null;

        var tile = Realize(index);
        tile.Measure(TileSize);
        tile.Arrange(RectOf(index));
        tile.BringIntoView();
        return tile;
    }

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        if (Items.Count == 0)
            return null;

        var index = from is Control control ? IndexFromContainer(control) : -1;
        // Down a column, Up and Down go to the next tile and Left and Right to the next column.
        var (across, along) = FillsColumns ? (_perLine, 1) : (1, _perLine);
        var perPage = FillsColumns
            ? Math.Max(1, (int)(_viewport.Width / TileSize.Width)) * _perLine
            : Math.Max(1, (int)(_viewport.Height / TileSize.Height)) * _perLine;
        var next = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => Items.Count - 1,
            _ when index < 0 => 0,
            NavigationDirection.Previous => index - 1,
            NavigationDirection.Next => index + 1,
            NavigationDirection.Left => index - across,
            NavigationDirection.Right => index + across,
            NavigationDirection.Up => index - along,
            NavigationDirection.Down => index + along,
            NavigationDirection.PageUp => Math.Max(index % _perLine, index - perPage),
            NavigationDirection.PageDown => Math.Min(Items.Count - 1, index + perPage),
            _ => index
        };
        return next < 0 || next >= Items.Count ? from : ScrollIntoView(next);
    }
}
