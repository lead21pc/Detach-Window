namespace FolderWorkspace.Core;

public static class BoundsClamper
{
    public const int MinWidth = 200;
    public const int MinHeight = 160;

    public static WindowBounds ClampToWorkArea(
        WindowBounds bounds,
        int workX,
        int workY,
        int workWidth,
        int workHeight)
    {
        if (workWidth <= 0 || workHeight <= 0)
            return bounds;

        var maxWidth = Math.Max(MinWidth, workWidth);
        var maxHeight = Math.Max(MinHeight, workHeight);

        var clampedWidth = Math.Clamp(bounds.Width, Math.Min(MinWidth, workWidth), maxWidth);
        var clampedHeight = Math.Clamp(bounds.Height, Math.Min(MinHeight, workHeight), maxHeight);

        var maxX = workX + Math.Max(0, workWidth - clampedWidth);
        var maxY = workY + Math.Max(0, workHeight - clampedHeight);

        var clampedX = Math.Clamp(bounds.X, workX, maxX);
        var clampedY = Math.Clamp(bounds.Y, workY, maxY);

        return new WindowBounds(clampedX, clampedY, clampedWidth, clampedHeight, bounds.IsMaximized);
    }
}
