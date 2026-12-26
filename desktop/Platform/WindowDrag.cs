using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FolderWorkspace.Core;
using FolderWorkspace.UI;

namespace FolderWorkspace.Platform;

/// <summary>
/// Binds by dragging: with Ctrl held, a window dragged over another one shows where its folders would go, and joins when it
/// is dropped. Windows moves the window itself, in a loop of its own, and this only watches.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowDrag
{
    private const uint WM_MOVING = 0x0216;
    private const uint WM_ENTERSIZEMOVE = 0x0231;
    private const uint WM_EXITSIZEMOVE = 0x0232;
    private const int VK_CONTROL = 0x11;
    private const uint GW_HWNDNEXT = 2;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int DWMWA_CLOAKED = 14;

    private readonly GlassWindow _window;
    private readonly WindowHost _host;
    // The keyboard is not reported during the drag, so Ctrl has to be looked at.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private WindowBounds _home;
    private RECT _start;
    private (GlassWindow Window, DropPlace Place)? _target;

    private WindowDrag(GlassWindow window, WindowHost host)
    {
        _window = window;
        _host = host;
        _timer.Tick += (_, _) => Look();
        window.Closed += (_, _) => _timer.Stop();
    }

    public static void Attach(GlassWindow window, WindowHost host) =>
        Win32Properties.AddWndProcHookCallback(window, new WindowDrag(window, host).OnMessage);

    private IntPtr OnMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case WM_ENTERSIZEMOVE:
                _target = null;
                _window.RecordBoundsNow();
                _home = _host.PlaceOf(_window.Id);
                GetWindowRect(hwnd, out _start);
                break;
            // Not sent while the window is only resized.
            case WM_MOVING when !_timer.IsEnabled:
                _timer.Start();
                break;
            case WM_EXITSIZEMOVE when _timer.IsEnabled:
                _timer.Stop();
                _host.DragHint.Hide();
                // Escape puts the window back where it was.
                if (_target is { } target && GetWindowRect(hwnd, out var now) && !now.Equals(_start))
                    Dispatcher.UIThread.Post(() => _host.Drop(_window, _home, target.Window, target.Place));
                _target = null;
                break;
        }

        return IntPtr.Zero;
    }

    private void Look()
    {
        _target = null;
        if (GetAsyncKeyState(VK_CONTROL) < 0 && GetCursorPos(out var cursor) && WindowUnder(cursor) is { } window)
            _target = (window, window.PlaceAt(new PixelPoint(cursor.X, cursor.Y)));

        if (_target is { } target && _host.PreviewJoin(_window.Id, target.Window, target.Place) is { } preview)
            _host.DragHint.ShowOver(target.Window, preview, target.Place.Side == Side.Auto);
        else
            _host.DragHint.Hide();
    }

    /// <summary>The window of this app that the user sees below the dragged one, if nothing else covers it.</summary>
    private GlassWindow? WindowUnder(POINT cursor)
    {
        var hint = _host.DragHint.TryGetPlatformHandle()?.Handle;
        for (var hwnd = GetTopWindow(IntPtr.Zero); hwnd != IntPtr.Zero; hwnd = GetWindow(hwnd, GW_HWNDNEXT))
        {
            if (hwnd == _window.Handle || hwnd == hint || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var area) || !area.Contains(cursor) ||
                (GetWindowLongW(hwnd, GWL_EXSTYLE) & WS_EX_TRANSPARENT) != 0 ||
                (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0))
            {
                continue;
            }

            return _host.Windows.FirstOrDefault(w => w.Handle == hwnd);
        }

        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct RECT
    {
        public int Left, Top, Right, Bottom;

        public readonly bool Contains(POINT p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern IntPtr GetTopWindow(IntPtr parent);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr hwnd, int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
