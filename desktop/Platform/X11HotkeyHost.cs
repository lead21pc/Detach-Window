using System.Runtime.InteropServices;
using FoldCall.Interop;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

/// <summary>Grabs keys on the X11 root window, over a connection of its own so Avalonia's event queue is left alone.</summary>
internal sealed partial class X11HotkeyHost : IHotkeyHost
{
    private const int KeyPress = 2;
    private const int KeyRelease = 3;
    private const uint ShiftMask = 1;
    private const uint CapsLockMask = 2;
    private const uint ControlMask = 4;
    private const uint AltMask = 8;
    private const uint NumLockMask = 16;

    private static readonly uint[] LockCombinations = [0, CapsLockMask, NumLockMask, CapsLockMask | NumLockMask];

    private readonly object _sync = new();
    private readonly List<Grab> _grabs = new();
    private readonly HashSet<uint> _heldKeys = new();
    private readonly IntPtr _display;
    private readonly nuint _root;
    private volatile bool _disposed;

    private readonly record struct Grab(Guid BindingId, int KeyCode, uint Modifiers);

    public X11HotkeyHost()
    {
        XInitThreads();
        _display = XOpenDisplay(IntPtr.Zero);
        if (_display == IntPtr.Zero)
            throw new InvalidOperationException("no X11 display");

        _root = XDefaultRootWindow(_display);
        // Holding a key down then sends repeated presses without releases in between, so repeats can be told apart.
        XkbSetDetectableAutoRepeat(_display, 1, IntPtr.Zero);
        new Thread(ReadEvents) { IsBackground = true, Name = "FoldCall X11 hotkeys" }.Start();
    }

    public event EventHandler<Guid>? HotkeyPressed;

    public bool TryRegister(Guid bindingId, uint modifiers, uint virtualKey, out string? error)
    {
        error = null;
        lock (_sync)
        {
            var keyCode = _disposed ? 0 : XKeysymToKeycode(_display, ToKeysym(virtualKey));
            if (keyCode == 0)
            {
                error = Tr("This keyboard has no such key.");
                return false;
            }

            var grab = new Grab(bindingId, keyCode, ToX11(modifiers));
            if (TryGrab(grab))
            {
                _grabs.Add(grab);
                return true;
            }

            Release(grab);
            error = Tr("That shortcut is already registered by another application.");
            return false;
        }
    }

    public void UnregisterAll()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            foreach (var grab in _grabs)
                Release(grab);
            _grabs.Clear();
            XSync(_display, 0);
        }
    }

    private unsafe bool TryGrab(Grab grab)
    {
        // The error handler is shared by the whole process, so it is replaced only for the length of this call.
        _grabFailed = false;
        var previous = XSetErrorHandler(&OnGrabError);
        try
        {
            foreach (var locks in LockCombinations)
                XGrabKey(_display, grab.KeyCode, grab.Modifiers | locks, _root, 0, 1, 1);
            XSync(_display, 0);
            return !_grabFailed;
        }
        finally
        {
            XSetErrorHandler(previous);
        }
    }

    [ThreadStatic]
    private static bool _grabFailed;

    [UnmanagedCallersOnly]
    private static int OnGrabError(IntPtr display, IntPtr error)
    {
        _grabFailed = true;
        return 0;
    }

    private void Release(Grab grab)
    {
        foreach (var locks in LockCombinations)
            XUngrabKey(_display, grab.KeyCode, grab.Modifiers | locks, _root);
    }

    private void ReadEvents()
    {
        var pollFd = new PollFd { Fd = XConnectionNumber(_display), Events = 1 };
        var buffer = new long[24]; // sizeof(XEvent)
        while (!_disposed)
        {
            Poll(ref pollFd, 1, 100);
            while (!_disposed && TryReadPress(buffer) is { } bindingId)
            {
                if (bindingId != Guid.Empty)
                    HotkeyPressed?.Invoke(this, bindingId);
            }
        }

        XCloseDisplay(_display);
    }

    /// <summary>Null when there is nothing left to read, an empty id for an event that is not a shortcut.</summary>
    private Guid? TryReadPress(long[] buffer)
    {
        lock (_sync)
        {
            if (XPending(_display) == 0)
                return null;

            XNextEvent(_display, buffer);
            var type = (int)buffer[0];
            // XKeyEvent: state and keycode are the two 32-bit values after ten pointer-sized slots.
            var state = (uint)buffer[10];
            var keyCode = (uint)(buffer[10] >> 32);
            if (type == KeyRelease)
                _heldKeys.Remove(keyCode);
            if (type != KeyPress || !_heldKeys.Add(keyCode))
                return Guid.Empty;

            var modifiers = state & (ShiftMask | ControlMask | AltMask);
            return _grabs.FirstOrDefault(g => g.KeyCode == keyCode && g.Modifiers == modifiers).BindingId;
        }
    }

    public void Dispose()
    {
        UnregisterAll();
        _disposed = true; // The reading thread closes the connection.
    }

    private static uint ToX11(uint modifiers) =>
        ((modifiers & GlobalHotkeyHost.MOD_CONTROL) != 0 ? ControlMask : 0) |
        ((modifiers & GlobalHotkeyHost.MOD_ALT) != 0 ? AltMask : 0) |
        ((modifiers & GlobalHotkeyHost.MOD_SHIFT) != 0 ? ShiftMask : 0);

    private static nuint ToKeysym(uint virtualKey) => virtualKey switch
    {
        >= 0x41 and <= 0x5A => virtualKey + 0x20, // Lowercase letters
        >= 0x70 and <= 0x87 => 0xFFBE + (virtualKey - 0x70), // F1 and up
        _ => virtualKey
    };

    private const string X11 = "libX11.so.6";

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events;
        public short Returned;
    }

    [LibraryImport("libc", EntryPoint = "poll")]
    private static partial int Poll(ref PollFd fds, nuint count, int timeoutMs);

    [LibraryImport(X11)]
    private static partial int XInitThreads();

    [LibraryImport(X11)]
    private static partial IntPtr XOpenDisplay(IntPtr name);

    [LibraryImport(X11)]
    private static partial int XCloseDisplay(IntPtr display);

    [LibraryImport(X11)]
    private static partial int XConnectionNumber(IntPtr display);

    [LibraryImport(X11)]
    private static partial nuint XDefaultRootWindow(IntPtr display);

    [LibraryImport(X11)]
    private static partial int XKeysymToKeycode(IntPtr display, nuint keysym);

    [LibraryImport(X11)]
    private static partial int XGrabKey(IntPtr display, int keyCode, uint modifiers, nuint window, int ownerEvents, int pointerMode, int keyboardMode);

    [LibraryImport(X11)]
    private static partial int XUngrabKey(IntPtr display, int keyCode, uint modifiers, nuint window);

    [LibraryImport(X11)]
    private static unsafe partial delegate* unmanaged<IntPtr, IntPtr, int> XSetErrorHandler(delegate* unmanaged<IntPtr, IntPtr, int> handler);

    [LibraryImport(X11)]
    private static partial int XSync(IntPtr display, int discard);

    [LibraryImport(X11)]
    private static partial int XPending(IntPtr display);

    [LibraryImport(X11)]
    private static partial int XNextEvent(IntPtr display, [Out] long[] xevent);

    [LibraryImport(X11)]
    private static partial int XkbSetDetectableAutoRepeat(IntPtr display, int detectable, IntPtr supported);
}
