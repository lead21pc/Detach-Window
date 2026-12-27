using Avalonia;
using Avalonia.Controls;

namespace FoldCall.UI;

/// <summary>
/// A title followed by a row of buttons. When room gets short, the title gives way first, and after that the last buttons
/// are left out, never cut in half.
/// </summary>
public sealed class OverflowPanel : Panel
{
    private const double ShortestTitle = 48;

    public Button? MoreButton { get; set; }
    public int HiddenCount { get; private set; }

    protected override Size MeasureOverride(Size available)
    {
        var unlimited = new Size(double.PositiveInfinity, available.Height);
        double buttons = 0, height = 0;
        foreach (var button in Children.Skip(1))
        {
            button.Measure(unlimited);
            if (button != MoreButton)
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
        if (Children.Count == 0)
            return final;

        var title = Children[0];
        var buttons = Children.Skip(1).Where(child => child != MoreButton);
        var width = final.Width;
        var overflow = title.DesiredSize.Width + buttons.Sum(b => b.DesiredSize.Width) > width;
        if (overflow && MoreButton != null)
            width -= MoreButton.DesiredSize.Width;

        var x = Math.Clamp(width, 0, title.DesiredSize.Width);
        title.Arrange(new Rect(0, 0, x, final.Height));
        HiddenCount = 0;
        foreach (var button in buttons)
        {
            var fits = HiddenCount == 0 && x + button.DesiredSize.Width <= width;
            Place(button, fits);
            if (!fits)
                HiddenCount++;
        }

        if (MoreButton != null)
            Place(MoreButton, HiddenCount > 0);
        return final;

        void Place(Control button, bool show)
        {
            button.Arrange(show ? new Rect(x, 0, button.DesiredSize.Width, final.Height) : default);
            button.Opacity = show ? 1 : 0;
            button.IsHitTestVisible = show;
            if (show)
                x += button.DesiredSize.Width;
        }
    }
}
