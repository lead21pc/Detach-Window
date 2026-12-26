using System.Runtime.InteropServices;
using FolderWorkspace.Interop;

namespace FolderWorkspace.Platform;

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

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
}
