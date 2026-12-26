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

            // Index the result: enumerating it with foreach or LINQ throws an InvalidCastException in some SDK versions.
            var displays = DisplayArea.FindAll();
            var workAreas = new List<WorkArea>();
            for (var i = 0; i < displays.Count; i++)
                workAreas.Add(ToWorkArea(displays[i].WorkArea));

            return BoundsClamper.KeepReachable(bounds, workAreas, ToWorkArea(display.WorkArea));
        }
        catch
        {
            return bounds;
        }
    }

    private static WorkArea ToWorkArea(RectInt32 rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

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
