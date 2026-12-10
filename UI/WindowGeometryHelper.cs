using FolderWorkspace.Core;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace FolderWorkspace.UI;

public static class WindowGeometryHelper
{
    public static WindowBounds ClampToDisplayArea(WindowBounds bounds)
    {
        try
        {
            var rect = new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            var display = DisplayArea.GetFromRect(rect, DisplayAreaFallback.Nearest);
            if (display is null)
                return bounds;

            var wa = display.WorkArea;
            return BoundsClamper.ClampToWorkArea(bounds, wa.X, wa.Y, wa.Width, wa.Height);
        }
        catch
        {
            return bounds;
        }
    }

    public static void TryApplyAppIcon(AppWindow appWindow)
    {
        try
        {
            var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "FolderWorkspace.ico");
            if (File.Exists(icoPath))
                appWindow.SetIcon(icoPath);
        }
        catch
        {
        }
    }
}
