using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace FoldCall.UiTests;

public readonly record struct Bounds(int X, int Y, int Width, int Height);

/// <summary>Real keyboard, mouse and window calls, so the app sees the same input as from a user.</summary>
public static class Native
{
    public const ushort VK_RETURN = 0x0D;
    public const ushort VK_ESCAPE = 0x1B;
    public const ushort VK_SHIFT = 0x10;
    public const ushort VK_CONTROL = 0x11;
    public const ushort VK_MENU = 0x12;
    public const ushort VK_LWIN = 0x5B;

    public static IntPtr Foreground => GetForegroundWindow();

    /// <summary>Class, control number and visibility of every window inside, for a failure message.</summary>
    public static string DescribeChildren(IntPtr window)
    {
        var parts = new List<string>();
        EnumChildWindows(window, (child, _) =>
        {
            parts.Add($"{ClassName(child)}#{GetDlgCtrlID(child)}{(IsWindowVisible(child) ? "" : "(hidden)")}");
            return true;
        }, IntPtr.Zero);
        return string.Join(", ", parts);
    }

    private delegate bool ChildProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, ChildProc proc, IntPtr data);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr window);
    public const ushort VK_F2 = 0x71;
    public const ushort VK_F4 = 0x73;

    /// <summary>Null when Windows cannot say, such as on a server without virtual desktops.</summary>
    public static bool? IsOnCurrentDesktop(IntPtr window)
    {
        try
        {
            var manager = (IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"))!)!;
            return manager.IsWindowOnCurrentVirtualDesktop(window, out var here) >= 0 ? here : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null;
        }
    }

    [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);
    }
    public const ushort VK_F7 = 0x76;
    public const ushort VK_F8 = 0x77;
    public const ushort VK_F9 = 0x78;

    public const uint MOD_ALT = 1;
    public const uint MOD_CONTROL = 2;
    public const uint MOD_SHIFT = 4;

    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MN_GETHMENU = 0x01E1;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint WM_CLOSE = 0x0010;
    private static readonly IntPtr PerMonitorAwareV2 = new(-4);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    /// <summary>Two areas side by side on the main monitor, so windows fit whatever its size and scaling.</summary>
    public static Bounds LeftHalf => new(0, 0, GetSystemMetrics(SM_CXSCREEN) / 2, GetSystemMetrics(SM_CYSCREEN) * 3 / 4);
    public static Bounds RightHalf => LeftHalf with { X = LeftHalf.Width };

    public static void EnableDpiAwareness() => SetProcessDpiAwarenessContext(PerMonitorAwareV2);

    public static List<IntPtr> TopLevelWindows(string className, int? processId = null) =>
        TopLevelWindows(name => name == className, processId);

    public static List<IntPtr> TopLevelWindows(Func<string, bool> isClass, int? processId = null)
    {
        var found = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (IsWindowVisible(hwnd) && (processId is null || pid == processId) && isClass(ClassName(hwnd)))
                found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static string Title(IntPtr hwnd)
    {
        var text = new StringBuilder(512);
        GetWindowTextW(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string ClassName(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        GetClassNameW(hwnd, text, text.Capacity);
        return text.ToString();
    }

    public static Bounds GetBounds(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var r);
        return new Bounds(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static void SetBounds(IntPtr hwnd, Bounds b)
    {
        if (!SetWindowPos(hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, SWP_NOZORDER | SWP_NOACTIVATE))
            throw new Win32Exception();
    }

    public static void CloseWindow(IntPtr hwnd) => PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

    public static bool IsInFront(IntPtr hwnd) => GetForegroundWindow() == hwnd;

    public static void Activate(IntPtr hwnd)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (GetForegroundWindow() == hwnd)
                return;

            // Windows lets a process change the foreground window while Alt is down.
            Key(VK_MENU, down: true);
            SetForegroundWindow(hwnd);
            Key(VK_MENU, down: false);
            Thread.Sleep(100);
        }

        throw new TestFailure($"Could not bring '{Title(hwnd)}' to the front.");
    }

    public static void Press(params ushort[] chord)
    {
        foreach (var key in chord)
            Key(key, down: true);
        foreach (var key in chord.Reverse())
            Key(key, down: false);
    }

    public static void Drag(int fromX, int fromY, int toX, int toY)
    {
        MoveMouse(fromX, fromY);
        Thread.Sleep(150);
        Mouse(MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(150);

        const int steps = 40;
        for (var i = 1; i <= steps; i++)
        {
            MoveMouse(fromX + (toX - fromX) * i / steps, fromY + (toY - fromY) * i / steps);
            Thread.Sleep(20);
        }

        Thread.Sleep(700);
        Mouse(MOUSEEVENTF_LEFTUP);
    }

    /// <summary>A right click, with Shift held if asked.</summary>
    public static void LeftClick(int x, int y)
    {
        MoveMouse(x, y);
        Thread.Sleep(100);
        Mouse(MOUSEEVENTF_LEFTDOWN);
        Mouse(MOUSEEVENTF_LEFTUP);
    }

    public static void RightClick(int x, int y, bool shift = false)
    {
        MoveMouse(x, y);
        Thread.Sleep(100);
        if (shift)
            Key(VK_SHIFT, down: true);
        Mouse(MOUSEEVENTF_RIGHTDOWN);
        Mouse(MOUSEEVENTF_RIGHTUP);
        if (shift)
            Key(VK_SHIFT, down: false);
    }

    /// <summary>How many entries an open Win32 menu window has.</summary>
    public static int MenuItemCount(IntPtr menuWindow) => GetMenuItemCount(SendMessageW(menuWindow, MN_GETHMENU, IntPtr.Zero, IntPtr.Zero));

    public static IDisposable OccupyHotkey(uint modifiers, uint vk)
    {
        const int id = 1;
        if (!RegisterHotKey(IntPtr.Zero, id, modifiers, vk))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The test could not reserve its own hotkey.");
        return new Cleanup(() => UnregisterHotKey(IntPtr.Zero, id));
    }

    private static void Key(ushort vk, bool down) => Send(new INPUT
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = down ? 0 : KEYEVENTF_KEYUP } }
    });

    /// <summary>Moves by real input: SetCursorPos alone does not reach every drag loop.</summary>
    private static void MoveMouse(int x, int y)
    {
        int Scale(int value, int origin, int size) =>
            (int)Math.Ceiling((value - GetSystemMetrics(origin)) * 65536.0 / GetSystemMetrics(size));

        Mouse(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
            Scale(x, SM_XVIRTUALSCREEN, SM_CXVIRTUALSCREEN),
            Scale(y, SM_YVIRTUALSCREEN, SM_CYVIRTUALSCREEN));
    }

    private static void Mouse(uint flags, int dx = 0, int dy = 0) => Send(new INPUT
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags } }
    });

    private static void Send(INPUT input)
    {
        if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SendInput was blocked.");
        Thread.Sleep(15);
    }
}

public sealed class Cleanup(Action action) : IDisposable
{
    public void Dispose() => action();
}

public sealed class TestFailure(string message) : Exception(message);

public sealed class TestSkipped(string reason) : Exception(reason);
