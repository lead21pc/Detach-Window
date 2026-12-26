using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace FolderWorkspace.UI;

/// <summary>The bar between two panes. Neither side can be dragged below 15 % of what the two share.</summary>
public sealed class PaneSplitter : Border
{
    private readonly Orientation _orientation;
    private readonly int _index;
    private (double Axis, double Before, double After, double Stars)? _drag;

    public PaneSplitter(Orientation orientation, int index)
    {
        _orientation = orientation;
        _index = index;
        Background = Brushes.Transparent;
        Cursor = new Cursor(orientation == Orientation.Vertical ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        if (orientation == Orientation.Vertical)
            Width = 8;
        else
            Height = 8;
    }

    public event EventHandler? DragCompleted;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Parent is not Grid grid)
            return;

        var (before, after) = _orientation == Orientation.Vertical
            ? (grid.ColumnDefinitions[_index - 1].ActualWidth, grid.ColumnDefinitions[_index + 1].ActualWidth)
            : (grid.RowDefinitions[_index - 1].ActualHeight, grid.RowDefinitions[_index + 1].ActualHeight);
        var stars = _orientation == Orientation.Vertical
            ? grid.ColumnDefinitions[_index - 1].Width.Value + grid.ColumnDefinitions[_index + 1].Width.Value
            : grid.RowDefinitions[_index - 1].Height.Value + grid.RowDefinitions[_index + 1].Height.Value;

        _drag = (Axis(e.GetPosition(grid)), before, after, stars);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is not { } drag || Parent is not Grid grid || drag.Before + drag.After <= 1)
            return;

        var total = drag.Before + drag.After;
        var least = Math.Min(total * 0.15, 140);
        var size = Math.Clamp(drag.Before + Axis(e.GetPosition(grid)) - drag.Axis, least, total - least);
        var stars = Math.Max(0.15, drag.Stars * size / total);
        var rest = Math.Max(0.15, drag.Stars - stars);

        if (_orientation == Orientation.Vertical)
        {
            grid.ColumnDefinitions[_index - 1].Width = new GridLength(stars, GridUnitType.Star);
            grid.ColumnDefinitions[_index + 1].Width = new GridLength(rest, GridUnitType.Star);
        }
        else
        {
            grid.RowDefinitions[_index - 1].Height = new GridLength(stars, GridUnitType.Star);
            grid.RowDefinitions[_index + 1].Height = new GridLength(rest, GridUnitType.Star);
        }

        e.Handled = true;
    }

    // Raised both when the button is released and when something else takes the pointer away.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag is null)
            return;
        _drag = null;
        DragCompleted?.Invoke(this, EventArgs.Empty);
    }

    private double Axis(Point p) => _orientation == Orientation.Vertical ? p.X : p.Y;
}
