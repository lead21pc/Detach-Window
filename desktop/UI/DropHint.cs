using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace FolderWorkspace.UI;

/// <summary>Shows on top of a window which part of it the joining folders would get.</summary>
internal sealed class DropHint : Canvas
{
    private readonly TextBlock _text = new()
    {
        Text = "Auto",
        FontWeight = FontWeight.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Border _area;

    public DropHint()
    {
        IsHitTestVisible = false;
        IsVisible = false;
        _area = new Border { Name = "DropHintArea", Classes = { "drop-hint" }, Child = _text };
        Children.Add(_area);
    }

    public void ShowAt(Rect area, bool auto)
    {
        IsVisible = true;
        _text.IsVisible = auto;
        SetLeft(_area, area.X);
        SetTop(_area, area.Y);
        _area.Width = area.Width;
        _area.Height = area.Height;
    }

    public void Hide() => IsVisible = false;
}
