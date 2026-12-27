using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;

namespace FoldCall.UI;

/// <summary>
/// The address as steps that can be clicked, as in Explorer: This PC › C: › Users › Sam. A click beside the steps
/// lets the user type a path. When the steps do not fit, the first ones give way and the last one always stays.
/// </summary>
public sealed class CrumbBar : Panel
{
    private string _directory = string.Empty;

    /// <summary>Left empty after the last step, where a click lets the user type.</summary>
    public const double FreeRoom = 40;

    public CrumbBar()
    {
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        PointerPressed += (_, e) =>
        {
            if (e.Source == this && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                EditRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    /// <summary>A step was clicked: go there.</summary>
    public event EventHandler<string>? StepClicked;

    /// <summary>The space beside the steps was clicked: let the user type.</summary>
    public event EventHandler? EditRequested;

    public void Show(string directory)
    {
        if (directory == _directory)
            return;
        _directory = directory;
        Children.Clear();
        var steps = PathResolver.StepsTo(directory);
        for (var i = 0; i < steps.Count; i++)
        {
            var (path, name) = steps[i];
            if (i > 0)
                Children.Add(new TextBlock { Text = "›", Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0), IsHitTestVisible = false });
            var step = new Button
            {
                // A TextBlock, because in plain text an underscore would mark an access key and vanish.
                Content = new TextBlock { Text = name },
                Tag = path,
                Classes = { "crumb" },
                Padding = new Thickness(5, 1),
                MinHeight = 0,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Focusable = false,
                Cursor = new Cursor(StandardCursorType.Hand),
                FontWeight = i == steps.Count - 1 ? FontWeight.SemiBold : FontWeight.Normal
            };
            Avalonia.Automation.AutomationProperties.SetName(step, name);
            step.Click += (_, _) => StepClicked?.Invoke(this, path);
            Children.Add(step);
        }

        InvalidateMeasure();
    }

    private double _widths;

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0.0;
        var widths = 0.0;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
            widths += child.DesiredSize.Width;
        }

        // The bar keeps its size when only its steps change, as with another font; they must still be placed again.
        if (widths != _widths)
        {
            _widths = widths;
            InvalidateArrange();
        }

        return new Size(double.IsInfinity(availableSize.Width) ? Children.Sum(c => c.DesiredSize.Width) : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Keep as many of the last steps as fit, with room left at the end to click and type; a step and the
        // separator before it go together.
        var widths = Children.Select(c => c.DesiredSize.Width).ToList();
        var first = 0;
        while (first < Children.Count - 1 && widths.Skip(first).Sum() > finalSize.Width - FreeRoom)
            first += 2;
        first = Math.Min(first, Math.Max(0, Children.Count - 1));
        // Never start on a separator.
        if (first < Children.Count && Children[first] is TextBlock)
            first++;

        var x = 2.0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (i < first)
            {
                child.Arrange(new Rect(-10000, 0, 0, 0));
                continue;
            }

            var width = Math.Min(child.DesiredSize.Width, Math.Max(0, finalSize.Width - x));
            child.Arrange(new Rect(x, (finalSize.Height - child.DesiredSize.Height) / 2, width, child.DesiredSize.Height));
            x += child.DesiredSize.Width;
        }

        return finalSize;
    }
}
