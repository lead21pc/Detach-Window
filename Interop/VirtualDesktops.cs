using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace FoldCall.Interop;

/// <summary>
/// The virtual desktops of Windows (Win+Tab), through the one interface Windows documents for them. It can tell which
/// desktop a window is on and move the windows of this app, but it cannot make or switch desktops, and FoldCall does not.
/// </summary>
[SupportedOSPlatform("windows")]
public static class VirtualDesktops
{
    private static readonly Lazy<IVirtualDesktopManager?> Manager = new(() =>
    {
        try
        {
            return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"))!) as IVirtualDesktopManager;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or TypeLoadException)
        {
            return null; // Windows before 10, or a server without the shell.
        }
    });

    public static bool IsAvailable => Manager.Value is not null;

    /// <summary>False only when Windows says for sure that the window is on another desktop.</summary>
    public static bool IsOnCurrent(IntPtr window)
    {
        try
        {
            return Manager.Value is not { } manager || manager.IsWindowOnCurrentVirtualDesktop(window, out var here) < 0 || here;
        }
        catch (COMException)
        {
            return true;
        }
    }

    /// <summary>
    /// Moves a window of this app to the desktop the user is on, so that calling it does not throw the user onto
    /// another desktop. The desktop the user is on is that of <paramref name="here"/>, a window on it, such as the one
    /// in front.
    /// </summary>
    public static bool BringHere(IntPtr window, IntPtr here)
    {
        if (Manager.Value is not { } manager || window == IntPtr.Zero || IsOnCurrent(window))
            return false;
        try
        {
            var target = DesktopOf(here);
            FoldCall.Core.TraceLog.Line($"desktops: {window:X} is elsewhere; the user's window {here:X} is on {target}");
            if (target is not { } desktop)
            {
                // No window is in front on a desktop that was just made. Windows puts a window that is shown again
                // on the desktop the user is on.
                ShowWindow(window, SW_HIDE);
                ShowWindow(window, SW_SHOWNA);
                FoldCall.Core.TraceLog.Line($"desktops: shown {window:X} again, here now: {IsOnCurrent(window)}");
                return IsOnCurrent(window);
            }
            var result = manager.MoveWindowToDesktop(window, ref desktop);
            FoldCall.Core.TraceLog.Line($"desktops: moved {window:X} to {desktop}: {result:X8}");
            return result >= 0;
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>The desktop of a window, when it is on one; the taskbar and windows shown on all desktops have none.</summary>
    public static Guid? DesktopOf(IntPtr window)
    {
        if (Manager.Value is not { } manager || window == IntPtr.Zero)
            return null;
        try
        {
            return manager.IsWindowOnCurrentVirtualDesktop(window, out var here) >= 0 && here &&
                   manager.GetWindowDesktopId(window, out var id) >= 0 && id != Guid.Empty
                ? id
                : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private const int SW_HIDE = 0;
    private const int SW_SHOWNA = 8;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);
        [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
        [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }
}
