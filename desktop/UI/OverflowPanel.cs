using Avalonia;
using Avalonia.Controls;

namespace FolderWorkspace.UI;

/// <summary>A row that leaves out the last buttons when there is no room, instead of cutting one in half.</summary>
public sealed class OverflowPanel : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            if (width + child.DesiredSize.Width > available.Width)
                break;
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        var full = false;
        foreach (var child in Children)
        {
            full |= x + child.DesiredSize.Width > final.Width + 0.5;
            // Children that were not measured any more have no size and stay invisible too.
            child.Arrange(full ? default : new Rect(x, 0, child.DesiredSize.Width, final.Height));
            child.Opacity = full ? 0 : 1;
            x += child.DesiredSize.Width;
        }

        return final;
    }
}
