using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FolderWorkspace.Core;

namespace FolderWorkspace.UI;

/// <summary>Shows where dragged folders would go. A window of its own, because the dragged window covers the one below.</summary>
internal sealed class DragHintWindow : Window
{
    private readonly DropHint _hint = new();
    private GlassWindow? _over;

    public DragHintWindow()
    {
        Title = "FolderWorkspace drop hint";
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        CanResize = false;
        IsHitTestVisible = false;
        Content = _hint;
    }

    public void ShowOver(GlassWindow window, PaneRect preview, bool auto)
    {
        if (_over != window || !IsVisible)
        {
            var (corner, size) = window.BodyOnScreen;
            Position = corner;
            (Width, Height) = (size.Width, size.Height);
            if (!IsVisible)
                Show();
            // Its scaling is that of the monitor it is on, known only now.
            Position = corner;
            (Width, Height) = (size.Width, size.Height);
            _over = window;
        }

        _hint.ShowAt(new Rect(preview.X * Width, preview.Y * Height, preview.Width * Width, preview.Height * Height), auto);
    }

    public override void Hide()
    {
        _over = null;
        if (IsVisible)
            base.Hide();
    }
}
