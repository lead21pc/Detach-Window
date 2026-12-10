using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FolderWorkspace.UI;

public sealed class PaneSplitter : Grid
{
    private bool _isDragging;
    private double _dragStartAxis;
    private double _startPixelA;
    private double _startPixelB;
    private double _startStarA;
    private double _startStarB;

    public PaneSplitter(Orientation orientation, int firstIndex, int secondIndex)
    {
        Orientation = orientation;
        FirstIndex = firstIndex;
        SecondIndex = secondIndex;

        Background = new SolidColorBrush(Colors.Transparent);
        if (orientation == Orientation.Vertical)
        {
            Width = 6;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        }
        else
        {
            Height = 6;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeNorthSouth);
        }

        Children.Add(new Border
        {
            Background = new SolidColorBrush(ColorHelper.FromArgb(45, 128, 128, 128)),
            Width = orientation == Orientation.Vertical ? 2 : double.NaN,
            Height = orientation == Orientation.Horizontal ? 2 : double.NaN,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerReleased;
    }

    public Orientation Orientation { get; }
    public int FirstIndex { get; }
    public int SecondIndex { get; }

    public event EventHandler? DragCompleted;

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (Parent is not Grid grid)
            return;

        var pt = e.GetCurrentPoint(grid).Position;
        if (Orientation == Orientation.Vertical)
        {
            if (FirstIndex >= grid.ColumnDefinitions.Count || SecondIndex >= grid.ColumnDefinitions.Count)
                return;

            var colA = grid.ColumnDefinitions[FirstIndex];
            var colB = grid.ColumnDefinitions[SecondIndex];
            _startPixelA = colA.ActualWidth;
            _startPixelB = colB.ActualWidth;
            _startStarA = colA.Width.IsStar ? colA.Width.Value : Math.Max(1.0, _startPixelA);
            _startStarB = colB.Width.IsStar ? colB.Width.Value : Math.Max(1.0, _startPixelB);
            _dragStartAxis = pt.X;
        }
        else
        {
            if (FirstIndex >= grid.RowDefinitions.Count || SecondIndex >= grid.RowDefinitions.Count)
                return;

            var rowA = grid.RowDefinitions[FirstIndex];
            var rowB = grid.RowDefinitions[SecondIndex];
            _startPixelA = rowA.ActualHeight;
            _startPixelB = rowB.ActualHeight;
            _startStarA = rowA.Height.IsStar ? rowA.Height.Value : Math.Max(1.0, _startPixelA);
            _startStarB = rowB.Height.IsStar ? rowB.Height.Value : Math.Max(1.0, _startPixelB);
            _dragStartAxis = pt.Y;
        }

        _isDragging = CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging || Parent is not Grid grid)
            return;

        var totalPixels = _startPixelA + _startPixelB;
        if (totalPixels <= 1)
            return;

        var pt = e.GetCurrentPoint(grid).Position;
        var axis = Orientation == Orientation.Vertical ? pt.X : pt.Y;
        var delta = axis - _dragStartAxis;

        var minPixels = Math.Min(totalPixels * 0.15, 140.0);
        var newPixelA = Math.Clamp(_startPixelA + delta, minPixels, totalPixels - minPixels);
        var totalStars = _startStarA + _startStarB;
        var newStarA = Math.Max(0.15, totalStars * (newPixelA / totalPixels));
        var newStarB = Math.Max(0.15, totalStars - newStarA);

        if (Orientation == Orientation.Vertical)
        {
            grid.ColumnDefinitions[FirstIndex].Width = new GridLength(newStarA, GridUnitType.Star);
            grid.ColumnDefinitions[SecondIndex].Width = new GridLength(newStarB, GridUnitType.Star);
        }
        else
        {
            grid.RowDefinitions[FirstIndex].Height = new GridLength(newStarA, GridUnitType.Star);
            grid.RowDefinitions[SecondIndex].Height = new GridLength(newStarB, GridUnitType.Star);
        }

        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        ReleasePointerCapture(e.Pointer);
        DragCompleted?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }
}
