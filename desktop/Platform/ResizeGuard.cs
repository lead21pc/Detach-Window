using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Threading;

namespace FolderWorkspace.Platform;

/// <summary>
/// Keeps a size that Windows or another program gave to a window (Win+Arrow, FancyZones).
/// Windows lets the app draw in the middle of such a change. Avalonia 12.2 does not know the new size at that moment, and
/// if a layout is due just then, it puts the window back to its old size.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ResizeGuard
{
    private const uint WM_WINDOWPOSCHANGED = 0x0047;
    private const uint WM_DPICHANGED = 0x02E0;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private readonly Window _window;
    private bool _scalingChanged;

    private ResizeGuard(Window window) => _window = window;

    public static void Attach(Window window) => Win32Properties.AddWndProcHookCallback(window, new ResizeGuard(window).OnMessage);

    private IntPtr OnMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // On a monitor with another scaling the window gets another size for a good reason.
        if (message == WM_DPICHANGED)
            _scalingChanged = true;
        if (message != WM_WINDOWPOSCHANGED)
            return IntPtr.Zero;

        var asked = Marshal.PtrToStructure<WINDOWPOS>(lParam);
        if ((asked.flags & SWP_NOSIZE) != 0 || !GetWindowRect(hwnd, out var now))
            return IntPtr.Zero;

        // This message arrives after the interruption, but still names the size that was asked for.
        if (now.Width == asked.cx && now.Height == asked.cy || _scalingChanged)
        {
            _scalingChanged = false;
            return IntPtr.Zero;
        }

        Dispatcher.UIThread.Post(() =>
        {
            // Unless something else has changed the size in the meantime.
            if (_window.WindowState == WindowState.Normal && GetWindowRect(hwnd, out var later) && later.Width == now.Width && later.Height == now.Height)
                SetWindowPos(hwnd, IntPtr.Zero, asked.x, asked.y, asked.cx, asked.cy, SWP_NOZORDER | SWP_NOACTIVATE);
        });
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
