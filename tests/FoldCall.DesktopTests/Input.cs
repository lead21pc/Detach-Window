using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;

namespace FoldCall.DesktopTests;

/// <summary>Real mouse and keyboard input, so it travels through the desktop like a user's.</summary>
internal static partial class Input
{
    public static Task ClickAsync(PixelPoint at, int count = 1) => Task.Run(() =>
    {
        Move(at, false);
        Thread.Sleep(120);
        for (var i = 1; i <= count; i++)
        {
            Button(at, true, i);
            Thread.Sleep(40);
            Button(at, false, i);
            Thread.Sleep(60);
        }

        Thread.Sleep(150);
    });

    public static Task RightClickAsync(PixelPoint at) => Task.Run(() =>
    {
        Move(at, false);
        Thread.Sleep(120);
        RightButton(at, true);
        Thread.Sleep(40);
        RightButton(at, false);
        Thread.Sleep(150);
    });

    /// <summary>Turns the mouse wheel there, towards the user (down) for a positive number of notches.</summary>
    public static Task WheelAsync(PixelPoint at, int notches) => Task.Run(() =>
    {
        Move(at, false);
        Thread.Sleep(120);
        for (var i = 0; i < Math.Abs(notches); i++)
        {
            mouse_event(0x0800, 0, 0, notches > 0 ? -120 : 120, 0);
            Thread.Sleep(60);
        }

        Thread.Sleep(150);
    });

    public static Task HoverAsync(PixelPoint at) => Task.Run(() =>
    {
        Move(at, false);
        Thread.Sleep(200);
    });

    public static Task DragAsync(PixelPoint from, PixelPoint to, bool withControl = false, Action? beforeDrop = null) => Task.Run(() =>
    {
        Move(from, false);
        Thread.Sleep(150);
        Button(from, true, 1);
        Thread.Sleep(120);
        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            Move(new PixelPoint(from.X + (to.X - from.X) * i / steps, from.Y + (to.Y - from.Y) * i / steps), true);
            Thread.Sleep(25);
            // Only on the way, as a click with Ctrl means something else.
            if (i == 5 && withControl)
                HoldControl(true);
        }

        // The target answers once more after the pointer has come to rest.
        Thread.Sleep(300);
        beforeDrop?.Invoke();
        Button(to, false, 1);
        Thread.Sleep(50);
        if (withControl)
            HoldControl(false);
        Thread.Sleep(300);
    });

    /// <summary>Presses a letter, digit, function or editing key, with modifiers held if given.</summary>
    public static Task PressAsync(Key key, KeyModifiers modifiers = KeyModifiers.None) => Task.Run(() =>
    {
        if (OperatingSystem.IsLinux())
        {
            Xdotool("key", string.Join('+', [.. Modifiers(modifiers).Select(m => m.X11), KeyOf(key).X11]));
        }
        else if (OperatingSystem.IsWindows())
        {
            var codes = Modifiers(modifiers).Select(m => m.Windows).Append(KeyOf(key).Windows).ToList();
            foreach (var code in codes)
                keybd_event(code, 0, Extended(code), 0);
            Thread.Sleep(30);
            foreach (var code in Enumerable.Reverse(codes))
                keybd_event(code, 0, Extended(code) | 2, 0);
        }
        else
        {
            var held = Modifiers(modifiers).ToList();
            var flags = held.Aggregate(0UL, (all, m) => all | m.MacFlag);
            // Function keys of a real Mac keyboard always carry this flag.
            if (key is >= Key.F1 and <= Key.F12)
                flags |= 0x800000;
            foreach (var modifier in held)
                PostKey(modifier.Mac, true, flags);
            PostKey(KeyOf(key).Mac, true, flags);
            Thread.Sleep(30);
            PostKey(KeyOf(key).Mac, false, flags);
            foreach (var modifier in Enumerable.Reverse(held))
                PostKey(modifier.Mac, false, 0);
        }

        Thread.Sleep(150);
    });

    private readonly record struct KeyCode(string X11, byte Windows, ushort Mac, ulong MacFlag = 0);

    private static IEnumerable<KeyCode> Modifiers(KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Control))
            yield return new("ctrl", 0x11, 59, 0x40000);
        if (modifiers.HasFlag(KeyModifiers.Alt))
            yield return new("alt", 0x12, 58, 0x80000);
        if (modifiers.HasFlag(KeyModifiers.Shift))
            yield return new("shift", 0x10, 56, 0x20000);
        if (modifiers.HasFlag(KeyModifiers.Meta))
            yield return new("super", 0x5B, 55, 0x100000);
    }

    private static KeyCode KeyOf(Key key) => key switch
    {
        Key.A => new("a", 0x41, 0),
        Key.B => new("b", 0x42, 11),
        Key.L => new("l", 0x4C, 37),
        Key.Tab => new("Tab", 0x09, 48),
        Key.D2 => new("2", 0x32, 19),
        Key.D3 => new("3", 0x33, 20),
        Key.Up => new("Up", 0x26, 126),
        Key.Left => new("Left", 0x25, 123),
        Key.Z => new("z", 0x5A, 6),
        Key.T => new("t", 0x54, 17),
        Key.C => new("c", 0x43, 8),
        Key.F => new("f", 0x46, 3),
        Key.G => new("g", 0x47, 5),
        Key.D => new("d", 0x44, 2),
        Key.N => new("n", 0x4E, 45),
        Key.V => new("v", 0x56, 9),
        Key.X => new("x", 0x58, 7),
        Key.F2 => new("68", 0x71, 120),
        Key.F5 => new("71", 0x74, 96),
        Key.F9 => new("F9", 0x78, 101),
        Key.F11 => new("F11", 0x7A, 103),
        Key.Enter => new("Return", 0x0D, 36),
        Key.Escape => new("Escape", 0x1B, 53),
        Key.Back => new("BackSpace", 0x08, 51),
        Key.Delete => new("Delete", 0x2E, 117),
        Key.Down => new("Down", 0x28, 125),
        Key.Right => new("Right", 0x27, 124),
        Key.End => new("End", 0x23, 119),
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    /// <summary>Types text as a user would. Letters, digits and the usual signs of a path.</summary>
    public static Task TypeAsync(string text) => Task.Run(() =>
    {
        if (OperatingSystem.IsLinux())
        {
            Xdotool("type", "--delay", "20", text);
            return;
        }

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Typing is done on Linux and Windows only.");
        foreach (var c in text)
        {
            var scan = VkKeyScanW(c);
            var (code, shift) = ((byte)(scan & 0xFF), (scan & 0x100) != 0);
            if (shift)
                keybd_event(0x10, 0, 0, 0);
            keybd_event(code, 0, 0, 0);
            keybd_event(code, 0, 2, 0);
            if (shift)
                keybd_event(0x10, 0, 2, 0);
            Thread.Sleep(20);
        }
    });

    /// <summary>Windows only.</summary>
    internal static void HoldControl(bool down) => keybd_event(0x11, 0, down ? 0 : 2, 0);

    internal static void MoveTo(PixelPoint p) => Move(p, held: true);

    internal static void Press(PixelPoint p, bool down)
    {
        Move(p, held: !down);
        Button(p, down, 1);
    }

    private static void Move(PixelPoint p, bool held)
    {
        if (OperatingSystem.IsWindows())
        {
            // Absolute coordinates run from 0 to 65535 across all screens together.
            int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
            mouse_event(0xC001, (int)Math.Ceiling((p.X - left) * 65536.0 / width), (int)Math.Ceiling((p.Y - top) * 65536.0 / height), 0, 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            PostMouse(held ? 6 : 5, p, 1);
        }
        else
        {
            Xdotool("mousemove", $"{p.X}", $"{p.Y}");
        }
    }

    private static void Button(PixelPoint p, bool down, int clickCount)
    {
        if (OperatingSystem.IsWindows())
            mouse_event(down ? 0x2 : 0x4, 0, 0, 0, 0);
        else if (OperatingSystem.IsMacOS())
            PostMouse(down ? 1 : 2, p, clickCount);
        else
            Xdotool(down ? "mousedown" : "mouseup", "1");
    }

    private static void RightButton(PixelPoint p, bool down)
    {
        if (OperatingSystem.IsWindows())
            mouse_event(down ? 0x8 : 0x10, 0, 0, 0, 0);
        else if (OperatingSystem.IsMacOS())
            PostMouse(down ? 3 : 4, p, 1, button: 1);
        else
            Xdotool(down ? "mousedown" : "mouseup", "3");
    }

    private static void PostMouse(int type, PixelPoint p, int clickCount, int button = 0)
    {
        var e = CGEventCreateMouseEvent(0, type, new CGPoint(p.X, p.Y), button);
        CGEventSetIntegerValueField(e, 1, clickCount);
        CGEventPost(0, e);
        CFRelease(e);
    }

    private static void PostKey(ushort code, bool down, ulong flags)
    {
        var e = CGEventCreateKeyboardEvent(0, code, down);
        CGEventSetFlags(e, flags);
        CGEventPost(0, e);
        CFRelease(e);
        Thread.Sleep(20);
    }

    private static void Xdotool(params string[] arguments)
    {
        using var process = Process.Start("xdotool", arguments);
        process.WaitForExit();
    }

    // Arrow, End and Delete keys share codes with the number pad unless marked.
    private static int Extended(byte code) => code is >= 0x21 and <= 0x2E ? 1 : 0;

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(int flags, int x, int y, int data, nint extra);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte code, byte scan, int flags, nint extra);

    [LibraryImport("user32.dll")]
    private static partial short VkKeyScanW(ushort c);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    /// <summary>Closes the first window of the class, as its close button does; false while there is none.</summary>
    public static bool CloseWindowOfClass(string className)
    {
        var window = FindWindowW(className, null);
        return window != IntPtr.Zero && PostMessageW(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowW(string? className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private const string Graphics = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    private readonly record struct CGPoint(double X, double Y);

    [LibraryImport(Graphics)]
    private static partial IntPtr CGEventCreateMouseEvent(IntPtr source, int type, CGPoint position, int button);

    [LibraryImport(Graphics)]
    private static partial IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort code, [MarshalAs(UnmanagedType.I1)] bool down);

    [LibraryImport(Graphics)]
    private static partial void CGEventSetFlags(IntPtr e, ulong flags);

    [LibraryImport(Graphics)]
    private static partial void CGEventSetIntegerValueField(IntPtr e, int field, long value);

    [LibraryImport(Graphics)]
    private static partial void CGEventPost(int tap, IntPtr e);

    [LibraryImport(Graphics)]
    private static partial void CFRelease(IntPtr reference);

    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
}
