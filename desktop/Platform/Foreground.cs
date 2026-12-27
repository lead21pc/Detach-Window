using System.Runtime.InteropServices;
using FoldCall.Interop;

namespace FoldCall.Platform;

/// <summary>Remembers the program that the user came from, to give the keyboard back to it. Only Windows allows that.</summary>
internal static class Foreground
{
    public static IntPtr Current => OperatingSystem.IsWindows() ? ShellInterop.GetForegroundWindow() : IntPtr.Zero;

    public static bool TryReturnTo(IntPtr window)
    {
        if (window == IntPtr.Zero || !OperatingSystem.IsWindows() || !IsWindow(window) || !IsWindowVisible(window) || ShellInterop.IsIconic(window))
            return false;
        return ShellInterop.SetForegroundWindow(window);
    }

    /// <summary>Where the mouse pointer is on the whole desktop, in pixels. Only Windows tells.</summary>
    public static (int X, int Y)? Pointer => OperatingSystem.IsWindows() && GetCursorPos(out var p) ? (p.X, p.Y) : null;

    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
}
