using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FolderWorkspace.Core;

namespace FolderWorkspace.UI;

/// <summary>A small drawing of how a window is divided.</summary>
internal sealed class ShapePicture : Control
{
    private readonly IReadOnlyList<PaneRect> _places;

    public ShapePicture(PaneLayout shape)
    {
        _places = shape.Places();
        Width = 38;
        Height = 26;
    }

    public override void Render(DrawingContext context)
    {
        var brush = GetValue(TextBlock.ForegroundProperty);
        foreach (var place in _places)
        {
            var area = new Rect(place.X * Bounds.Width, place.Y * Bounds.Height, place.Width * Bounds.Width, place.Height * Bounds.Height).Deflate(1);
            using (context.PushOpacity(0.75))
                context.DrawRectangle(brush, null, area, 1.5, 1.5);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextBlock.ForegroundProperty)
            InvalidateVisual();
    }
}
