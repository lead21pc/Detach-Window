using System.Runtime.InteropServices;
using System.Text;

namespace ExplorerWorkspace;

public delegate void WinEventDelegate(
    IntPtr hWinEventHook,
    uint eventType,
    IntPtr hwnd,
    int idObject,
    int idChild,
    uint dwEventThread,
    uint dwmsEventTime);

public static class Win32
{
    public const int OBJID_WINDOW = 0;

    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_SHOW = 5;
    public const int SW_MINIMIZE = 6;
    public const int SW_SHOWMINNOACTIVE = 7;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_RESTORE = 9;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;

    public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_NOOWNERZORDER = 0x0200;

    public const uint GW_HWNDNEXT = 2;

    public static readonly IntPtr HWND_TOP = IntPtr.Zero;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x00000008L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const int DWMWA_CLOAKED = 14;

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPlacement(IntPtr hWnd, [In] ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    public static bool TryElevateNonTopmost(IntPtr hwnd, out int errorCode)
    {
        errorCode = 0;
        const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;

        var promoted = false;
        var demoted = false;
        try
        {
            promoted = SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
            if (!promoted)
                errorCode = Marshal.GetLastWin32Error();
        }
        finally
        {
            demoted = SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
            if (!demoted && errorCode == 0)
                errorCode = Marshal.GetLastWin32Error();
        }

        return promoted && demoted;
    }

    public static bool IsGroupZOrderContiguous(
        IntPtr activeHwnd,
        IReadOnlyDictionary<IntPtr, RECT> visibleGroupRects,
        uint ownProcessId)
    {
        if (visibleGroupRects.Count <= 1 || !visibleGroupRects.ContainsKey(activeHwnd))
            return true;

        var remaining = new Dictionary<IntPtr, RECT>(visibleGroupRects);
        remaining.Remove(activeHwnd);

        var current = GetWindow(activeHwnd, GW_HWNDNEXT);
        var safetySteps = 0;

        while (current != IntPtr.Zero && remaining.Count > 0 && safetySteps++ < 512)
        {
            if (remaining.Remove(current))
            {
                current = GetWindow(current, GW_HWNDNEXT);
                continue;
            }

            if (TryGetInterveningNormalWindowRect(current, ownProcessId, out var extRect))
            {
                foreach (var memberRect in remaining.Values)
                {
                    if (extRect.IntersectsWith(memberRect))
                        return false;
                }
            }

            current = GetWindow(current, GW_HWNDNEXT);
        }

        return remaining.Count == 0;
    }

    private static bool TryGetInterveningNormalWindowRect(IntPtr hwnd, uint ownProcessId, out RECT rect)
    {
        rect = default;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == ownProcessId)
            return false;

        var exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((exStyle & (WS_EX_TOPMOST | WS_EX_TOOLWINDOW)) != 0)
            return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        return GetWindowRect(hwnd, out rect) && rect.IsValidSize;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref RECT lprc, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    public static bool TryGetWindowSnapshot(IntPtr hwnd, out WindowSnapshot snapshot)
    {
        snapshot = default;
        if (!IsWindow(hwnd))
            return false;

        var isMinimized = IsIconic(hwnd);
        var isMaximized = IsZoomed(hwnd);

        var placement = WINDOWPLACEMENT.Create();
        var hasPlacement = GetWindowPlacement(hwnd, ref placement);

        if (!isMinimized && !isMaximized && GetWindowRect(hwnd, out var screenRect) && screenRect.IsValidSize)
        {
            snapshot = new WindowSnapshot(
                screenRect,
                WasMaximized: false,
                WasMinimized: false,
                HasPlacement: hasPlacement,
                Placement: placement);
            return true;
        }

        if (hasPlacement && placement.rcNormalPosition.IsValidSize)
        {
            var (offsetX, offsetY) = GetWorkAreaOffsetForWindow(hwnd);
            // WINDOWPLACEMENT.rcNormalPosition is offset only by taskbar left/top relative to its monitor.
            var screenNormal = new RECT(
                placement.rcNormalPosition.Left + offsetX,
                placement.rcNormalPosition.Top + offsetY,
                placement.rcNormalPosition.Right + offsetX,
                placement.rcNormalPosition.Bottom + offsetY);

            snapshot = new WindowSnapshot(
                screenNormal,
                WasMaximized: isMaximized,
                WasMinimized: isMinimized,
                HasPlacement: true,
                Placement: placement);
            return true;
        }

        if (!isMinimized && GetWindowRect(hwnd, out var fallbackRect) && fallbackRect.IsValidSize)
        {
            snapshot = new WindowSnapshot(
                fallbackRect,
                WasMaximized: isMaximized,
                WasMinimized: false,
                HasPlacement: false,
                Placement: default);
            return true;
        }

        return false;
    }

    public static bool TryRestoreSnapshot(IntPtr hwnd, WindowSnapshot snapshot, out int errorCode)
    {
        errorCode = 0;
        if (!IsWindow(hwnd))
            return true;

        // Always exit minimized/maximized state before applying the normal rectangle.
        if (IsIconic(hwnd) || IsZoomed(hwnd))
            ShowWindow(hwnd, SW_RESTORE);

        if (snapshot.HasPlacement && (snapshot.WasMaximized || snapshot.WasMinimized))
        {
            var placement = snapshot.Placement;
            placement.length = Marshal.SizeOf<WINDOWPLACEMENT>();
            placement.showCmd = snapshot.WasMaximized ? SW_SHOWMAXIMIZED : SW_SHOWNORMAL;

            if (SetWindowPlacement(hwnd, ref placement))
                return true;

            errorCode = Marshal.GetLastWin32Error();
        }

        var rect = snapshot.NormalRect;
        if (!SetWindowPos(
                hwnd,
                IntPtr.Zero,
                rect.Left,
                rect.Top,
                rect.Width,
                rect.Height,
                SWP_NOZORDER | SWP_NOACTIVATE))
        {
            errorCode = Marshal.GetLastWin32Error();
            return false;
        }

        if (snapshot.WasMaximized)
            ShowWindow(hwnd, SW_SHOWMAXIMIZED);

        return true;
    }

    private static (int OffsetX, int OffsetY) GetWorkAreaOffsetForWindow(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return (0, 0);

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info))
            return (0, 0);

        return (info.rcWork.Left - info.rcMonitor.Left, info.rcWork.Top - info.rcMonitor.Top);
    }

    public static RECT GetWorkAreaForWindow(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (TryGetMonitorWorkArea(monitor, out var workArea))
            return workArea;

        return GetPrimaryWorkArea();
    }

    public static RECT GetWorkArea(RECT rect)
    {
        var monitor = MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST);
        if (TryGetMonitorWorkArea(monitor, out var workArea))
            return workArea;

        return GetPrimaryWorkArea();
    }

    private static RECT GetPrimaryWorkArea()
    {
        var zero = new RECT(0, 0, 1, 1);
        var primary = MonitorFromRect(ref zero, MONITOR_DEFAULTTOPRIMARY);
        if (TryGetMonitorWorkArea(primary, out var workArea))
            return workArea;

        var width = Math.Max(800, GetSystemMetrics(SM_CXSCREEN));
        var height = Math.Max(600, GetSystemMetrics(SM_CYSCREEN));
        return new RECT(0, 0, width, height);
    }

    private static bool TryGetMonitorWorkArea(IntPtr monitor, out RECT workArea)
    {
        workArea = default;
        if (monitor == IntPtr.Zero)
            return false;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info))
            return false;

        workArea = info.rcWork;
        return workArea.IsValidSize;
    }

    public static string GetClassNameText(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        _ = GetClassName(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static string GetWindowTextText(IntPtr hwnd)
    {
        var builder = new StringBuilder(512);
        _ = GetWindowText(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;

        public static WINDOWPLACEMENT Create() => new() { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public readonly record struct RECT(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool IsValidSize => Width > 0 && Height > 0;
        public bool IntersectsWith(RECT other) =>
            Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;

        public static RECT From(int left, int top, int width, int height)
        {
            return new RECT(left, top, left + width, top + height);
        }
    }
}

public readonly record struct WindowSnapshot(
    Win32.RECT NormalRect,
    bool WasMaximized,
    bool WasMinimized,
    bool HasPlacement = false,
    Win32.WINDOWPLACEMENT Placement = default);
