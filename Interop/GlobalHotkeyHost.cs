using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FolderWorkspace.Interop;

public sealed class GlobalHotkeyHost : IDisposable
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint WM_HOTKEY = 0x0312;

    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly Dictionary<int, Guid> _idToBinding = new();
    private readonly WndProcDelegate _wndProcDelegate;
    private readonly string _className;
    private IntPtr _hwnd;
    private int _nextId = 1;
    private bool _disposed;

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string lpClassName, IntPtr hInstance);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    public GlobalHotkeyHost()
    {
        _wndProcDelegate = WndProc;
        _className = $"FolderWorkspaceHotkeyHost_{Guid.NewGuid():N}";

        var hInst = GetModuleHandleW(null);
        var wndClass = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInst,
            lpszClassName = _className
        };

        if (RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to register hotkey host window class.");

        _hwnd = CreateWindowExW(0, _className, string.Empty, 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, hInst, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to create hotkey message window.");
    }

    public event EventHandler<Guid>? HotkeyPressed;

    public bool TryRegister(Guid bindingId, uint modifiers, uint virtualKey, out string? error)
    {
        error = null;
        if (_disposed || _hwnd == IntPtr.Zero)
        {
            error = "Hotkey host is not active.";
            return false;
        }

        var id = _nextId++;
        if (!RegisterHotKey(_hwnd, id, modifiers | MOD_NOREPEAT, virtualKey))
        {
            var code = Marshal.GetLastWin32Error();
            error = code == 1409
                ? "That shortcut is already registered by Windows or another application."
                : $"RegisterHotKey failed (Win32 error {code}).";
            return false;
        }

        _idToBinding[id] = bindingId;
        return true;
    }

    public void UnregisterAll()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        foreach (var id in _idToBinding.Keys)
            UnregisterHotKey(_hwnd, id);

        _idToBinding.Clear();
    }

    public static string FormatShortcut(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((modifiers & MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & MOD_SHIFT) != 0) parts.Add("Shift");

        var keyLabel = virtualKey switch
        {
            >= 0x30 and <= 0x39 => ((char)virtualKey).ToString(),
            >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
            >= 0x70 and <= 0x87 => $"F{virtualKey - 0x6F}",
            _ => $"0x{virtualKey:X2}"
        };
        parts.Add(keyLabel);
        return string.Join("+", parts);
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (_idToBinding.TryGetValue(id, out var bindingId))
                HotkeyPressed?.Invoke(this, bindingId);
            return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        UnregisterAll();
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        UnregisterClassW(_className, GetModuleHandleW(null));
    }
}
