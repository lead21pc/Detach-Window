using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace FoldCall.UI;

/// <summary>
/// The bar between two parts of a group. It moves these two only, and neither below 15 % of what they share. Close to being in
/// line with another bar it snaps to it.
/// </summary>
public sealed class PaneSplitter : Border
{
    private const double SnapDistance = 7;

    private readonly Orientation _orientation;
    private readonly int _index;
    private (double Axis, double Start, double Before, double After, double Stars, double[] Others)? _drag;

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

        // A line in the middle, which only some styles draw.
        var line = new Border { IsHitTestVisible = false };
        line.Classes.Add(orientation == Orientation.Vertical ? "upright" : "level");
        Child = line;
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
        var others = this.FindAncestorOfType<GroupWindow>()?.GetVisualDescendants().OfType<PaneSplitter>()
            .Where(bar => bar != this && bar._orientation == _orientation)
            .Select(bar => bar.TranslatePoint(default, grid))
            .OfType<Point>().Select(Axis).ToArray() ?? [];

        _drag = (Axis(e.GetPosition(grid)), Axis(Bounds.Position) - before, before, after, stars, others);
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
        var size = drag.Before + Axis(e.GetPosition(grid)) - drag.Axis;
        foreach (var other in drag.Others)
        {
            if (Math.Abs(drag.Start + size - other) < SnapDistance)
                size = other - drag.Start;
        }

        size = Math.Clamp(size, least, total - least);
        var stars = drag.Stars * size / total;
        var rest = drag.Stars - stars;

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
