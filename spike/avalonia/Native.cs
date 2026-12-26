using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace FolderWorkspace.Spike;

internal static partial class MacGlass
{
    private const string ObjC = "/usr/lib/libobjc.dylib";

    /// <summary>
    /// Avalonia puts a frosted, nearly opaque strip behind the title bar on macOS. Hide it, so the bar is as clear as the rest.
    /// Only for the plain transparent style: with blur, the whole window uses the same kind of view.
    /// </summary>
    public static void ClearTitleBar(Window window)
    {
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "NSWindow" } handle)
            return;

        HideEffectViews(Send(handle.Handle, sel_registerName("contentView")), objc_getClass("NSVisualEffectView"));
    }

    private static void HideEffectViews(IntPtr view, IntPtr effectClass)
    {
        var children = Send(view, sel_registerName("subviews"));
        var count = Send(children, sel_registerName("count"));
        for (nint i = 0; i < count; i++)
        {
            var child = SendArg(children, sel_registerName("objectAtIndex:"), i);
            if (SendArg(child, sel_registerName("isKindOfClass:"), effectClass) << 56 != 0)
                SendArg(child, sel_registerName("setHidden:"), 1);
            else
                HideEffectViews(child, effectClass);
        }
    }

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendArg(IntPtr target, IntPtr selector, IntPtr argument);
}

/// <summary>Real mouse input for the self test, so clicks travel through the desktop like a user's.</summary>
internal static partial class Mouse
{
    public static Task ClickAsync(PixelPoint at) => DragAsync(at, at);

    public static Task DragAsync(PixelPoint from, PixelPoint to) => Task.Run(() =>
    {
        Move(from, false);
        Thread.Sleep(150);
        Button(from, true);
        Thread.Sleep(80);
        for (var i = 1; i <= 12 && from != to; i++)
        {
            Move(new PixelPoint(from.X + (to.X - from.X) * i / 12, from.Y + (to.Y - from.Y) * i / 12), true);
            Thread.Sleep(25);
        }

        Button(to, false);
        Thread.Sleep(150);
    });

    private static void Move(PixelPoint p, bool held)
    {
        if (OperatingSystem.IsWindows())
            // Absolute coordinates run from 0 to 65535 across the primary screen.
            mouse_event(0x8001, (int)Math.Ceiling(p.X * 65536.0 / GetSystemMetrics(0)), (int)Math.Ceiling(p.Y * 65536.0 / GetSystemMetrics(1)), 0, 0);
        else if (OperatingSystem.IsMacOS())
            Post(held ? 6 : 5, p);
        else
            Xdotool("mousemove", $"{p.X}", $"{p.Y}");
    }

    private static void Button(PixelPoint p, bool down)
    {
        if (OperatingSystem.IsWindows())
            mouse_event(down ? 0x2 : 0x4, 0, 0, 0, 0);
        else if (OperatingSystem.IsMacOS())
            Post(down ? 1 : 2, p);
        else
            Xdotool(down ? "mousedown" : "mouseup", "1");
    }

    private static void Post(int type, PixelPoint p)
    {
        var e = CGEventCreateMouseEvent(0, type, new CGPoint(p.X, p.Y), 0);
        CGEventSetIntegerValueField(e, 1, 1);
        CGEventPost(0, e);
        CFRelease(e);
    }

    private static void Xdotool(params string[] arguments) => Process.Start("xdotool", arguments).WaitForExit();

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(int flags, int x, int y, int data, nint extra);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    private const string Graphics = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    private readonly record struct CGPoint(double X, double Y);

    [LibraryImport(Graphics)]
    private static partial IntPtr CGEventCreateMouseEvent(IntPtr source, int type, CGPoint position, int button);

    [LibraryImport(Graphics)]
    private static partial void CGEventSetIntegerValueField(IntPtr e, int field, long value);

    [LibraryImport(Graphics)]
    private static partial void CGEventPost(int tap, IntPtr e);

    [LibraryImport(Graphics)]
    private static partial void CFRelease(IntPtr reference);
}
