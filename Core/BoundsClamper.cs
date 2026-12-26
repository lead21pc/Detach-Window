namespace FolderWorkspace.Core;

public readonly record struct WorkArea(int X, int Y, int Width, int Height);

public static class BoundsClamper
{
    public const int MinWidth = 200;
    public const int MinHeight = 160;

    // Windows 10/11 windows have an invisible resize border, so one snapped to the left edge sits at X = -7.
    private const int BorderTolerance = 16;
    private const int TitleBarHeight = 32;
    private const int MinVisibleTitleWidth = 100;

    /// <summary>
    /// Returns the bounds unchanged while the window can still be reached and fits on the desktop, so restoring is exact.
    /// Otherwise (for example after a monitor was disconnected) it is moved into <paramref name="nearest"/>.
    /// </summary>
    public static WindowBounds KeepReachable(WindowBounds bounds, IReadOnlyList<WorkArea> workAreas, WorkArea nearest)
    {
        if (workAreas.Count > 0 && FitsDesktop(bounds, workAreas) && workAreas.Any(area => IsTitleBarReachable(bounds, area)))
            return bounds;

        return ClampToWorkArea(bounds, nearest.X, nearest.Y, nearest.Width, nearest.Height);
    }

    private static bool FitsDesktop(WindowBounds bounds, IReadOnlyList<WorkArea> workAreas)
    {
        var desktopWidth = workAreas.Max(a => a.X + a.Width) - workAreas.Min(a => a.X);
        var desktopHeight = workAreas.Max(a => a.Y + a.Height) - workAreas.Min(a => a.Y);
        return bounds.Width <= desktopWidth + BorderTolerance && bounds.Height <= desktopHeight + BorderTolerance;
    }

    private static bool IsTitleBarReachable(WindowBounds bounds, WorkArea area)
    {
        var visibleWidth = Math.Min(bounds.X + bounds.Width, area.X + area.Width) - Math.Max(bounds.X, area.X);
        return visibleWidth >= Math.Min(MinVisibleTitleWidth, bounds.Width) &&
               bounds.Y >= area.Y - BorderTolerance &&
               bounds.Y + TitleBarHeight <= area.Y + area.Height;
    }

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
