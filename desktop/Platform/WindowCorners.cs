using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace FoldCall.Platform;

/// <summary>Windows 11 rounds the corners of every window; a style may want them square or small.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowCorners
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    public static void Set(IntPtr window, double corner)
    {
        if (window == IntPtr.Zero)
            return;
        var preference = corner <= 0 ? DWMWCP_DONOTROUND : corner <= 4 ? DWMWCP_ROUNDSMALL : DWMWCP_ROUND;
        // Windows 10 knows no such setting and says so; its corners are square anyway.
        _ = DwmSetWindowAttribute(window, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
