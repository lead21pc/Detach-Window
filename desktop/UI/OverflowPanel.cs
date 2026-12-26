using Avalonia;
using Avalonia.Controls;

namespace FolderWorkspace.UI;

/// <summary>
/// A title followed by a row of buttons. When room gets short, the title gives way first, and after that the last buttons
/// are left out, never cut in half.
/// </summary>
public sealed class OverflowPanel : Panel
{
    private const double ShortestTitle = 48;

    protected override Size MeasureOverride(Size available)
    {
        var unlimited = new Size(double.PositiveInfinity, available.Height);
        double buttons = 0, height = 0;
        foreach (var button in Children.Skip(1))
        {
            button.Measure(unlimited);
            buttons += button.DesiredSize.Width;
            height = Math.Max(height, button.DesiredSize.Height);
        }

        if (Children.Count == 0)
            return default;
        var title = Children[0];
        title.Measure(new Size(Math.Max(ShortestTitle, available.Width - buttons), available.Height));
        return new Size(Math.Min(available.Width, title.DesiredSize.Width + buttons), Math.Max(height, title.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        var full = false;
        foreach (var child in Children)
        {
            full |= child != Children[0] && x + child.DesiredSize.Width > final.Width + 0.5;
            child.Arrange(full ? default : new Rect(x, 0, child.DesiredSize.Width, final.Height));
            child.Opacity = full ? 0 : 1;
            x += child.DesiredSize.Width;
        }

        return final;
    }
}
