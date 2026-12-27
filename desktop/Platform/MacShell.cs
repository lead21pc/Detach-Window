using System.Runtime.InteropServices;
using Avalonia.Controls;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

/// <summary>The few macOS calls that Avalonia does not offer.</summary>
internal static partial class MacShell
{
    private const string ObjC = "/usr/lib/libobjc.dylib";

    public static string? MoveToTrash(string path)
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            var text = SendText(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), path);
            var url = SendOne(objc_getClass("NSURL"), sel_registerName("fileURLWithPath:"), text);
            var manager = Send(objc_getClass("NSFileManager"), sel_registerName("defaultManager"));
            if (SendTrash(manager, sel_registerName("trashItemAtURL:resultingItemURL:error:"), url, IntPtr.Zero, out var error))
                return null;

            var description = error == IntPtr.Zero ? IntPtr.Zero : Send(error, sel_registerName("localizedDescription"));
            return description == IntPtr.Zero
                ? Tr("macOS could not move it to the Trash.")
                : Marshal.PtrToStringUTF8(Send(description, sel_registerName("UTF8String")));
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// Avalonia puts a frosted, nearly opaque strip behind the title bar. Hidden, the bar is as clear as the rest.
    /// Blur uses the same kind of view for the whole window, so it needs them shown.
    /// </summary>
    public static void ShowEffectViews(Window window, bool show)
    {
        if (window.TryGetPlatformHandle() is { HandleDescriptor: "NSWindow" } handle)
            ShowEffectViews(Send(handle.Handle, sel_registerName("contentView")), objc_getClass("NSVisualEffectView"), show);
    }

    private static void ShowEffectViews(IntPtr view, IntPtr effectClass, bool show)
    {
        var children = Send(view, sel_registerName("subviews"));
        var count = Send(children, sel_registerName("count"));
        for (nint i = 0; i < count; i++)
        {
            var child = SendOne(children, sel_registerName("objectAtIndex:"), i);
            if (SendBool(child, sel_registerName("isKindOfClass:"), effectClass))
                SendOne(child, sel_registerName("setHidden:"), show ? 0 : 1);
            else
                ShowEffectViews(child, effectClass, show);
        }
    }

    [LibraryImport(ObjC)]
    private static partial IntPtr objc_autoreleasePoolPush();

    [LibraryImport(ObjC)]
    private static partial void objc_autoreleasePoolPop(IntPtr pool);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr target, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendOne(IntPtr target, IntPtr selector, IntPtr argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr SendText(IntPtr target, IntPtr selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool SendBool(IntPtr target, IntPtr selector, IntPtr argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool SendTrash(IntPtr target, IntPtr selector, IntPtr url, IntPtr resultingUrl, out IntPtr error);
}
