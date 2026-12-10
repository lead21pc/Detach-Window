using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using FolderWorkspace.Core;

namespace FolderWorkspace.Interop;

public sealed class TrayIconHost : IDisposable
{
    private const uint WM_NULL = 0x0000;
    private const uint WM_ENDSESSION = 0x0016;
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAYICON = WM_APP + 1;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;

    private const uint WS_EX_TOOLWINDOW = 0x00000080;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const uint MF_STRING = 0x00000000;
    private const uint MF_GRAYED = 0x00000001;
    private const uint MF_POPUP = 0x00000010;
    private const uint MF_SEPARATOR = 0x00000800;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_RETURNCMD = 0x0100;

    private const uint CmdNewWindow = 1001;
    private const uint CmdHotkeys = 1002;
    private const uint CmdExit = 1003;
    private const uint CmdPresetBase = 2000;

    private static readonly IntPtr IDI_APPLICATION = new(32512);

    private readonly Func<IReadOnlyList<SavedGroupPreset>> _getPresets;
    private readonly WndProcDelegate _wndProcDelegate;
    private readonly string _className;
    private readonly uint _taskbarCreatedMsg;

    private IntPtr _hwnd;
    private IntPtr _iconHandle;
    private bool _ownsIcon;
    private bool _iconAdded;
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractAssociatedIconW(IntPtr hInst, StringBuilder pszIconPath, ref ushort piIcon);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    public TrayIconHost(Func<IReadOnlyList<SavedGroupPreset>> getPresets)
    {
        _getPresets = getPresets;
        _wndProcDelegate = WndProc;
        _className = $"FolderWorkspaceTrayHost_{Guid.NewGuid():N}";
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");

        var hInst = GetModuleHandleW(null);
        var wndClass = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInst,
            lpszClassName = _className
        };

        if (RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to register tray host window class.");

        _hwnd = CreateWindowExW(WS_EX_TOOLWINDOW, _className, "FolderWorkspaceTrayHost", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to create tray host window.");

        LoadTrayIcon(hInst);
        AddNotifyIcon();
    }

    public event EventHandler? LeftClicked;
    public event EventHandler? NewWindowRequested;
    public event EventHandler<Guid>? PresetRequested;
    public event EventHandler? HotkeysDialogRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler? SessionEnding;

    public static string EscapeMenuText(string text) =>
        string.IsNullOrEmpty(text) ? string.Empty : text.Replace("&", "&&");

    private void LoadTrayIcon(IntPtr hInst)
    {
        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            var sb = new StringBuilder(exePath, 520);
            ushort index = 0;
            var extracted = ExtractAssociatedIconW(hInst, sb, ref index);
            if (extracted != IntPtr.Zero)
            {
                _iconHandle = extracted;
                _ownsIcon = true;
                return;
            }
        }

        _iconHandle = LoadIconW(IntPtr.Zero, IDI_APPLICATION);
        _ownsIcon = false;
    }

    private void AddNotifyIcon()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        var data = CreateNotifyData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        data.uCallbackMessage = WM_TRAYICON;
        data.hIcon = _iconHandle;
        data.szTip = "FolderWorkspace";

        _iconAdded = Shell_NotifyIconW(NIM_ADD, ref data);
    }

    private void RemoveNotifyIcon()
    {
        if (!_iconAdded || _hwnd == IntPtr.Zero)
            return;

        var data = CreateNotifyData();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _iconAdded = false;
    }

    private NOTIFYICONDATAW CreateNotifyData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_ENDSESSION && wParam != IntPtr.Zero)
        {
            SessionEnding?.Invoke(this, EventArgs.Empty);
            return IntPtr.Zero;
        }

        if (msg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            AddNotifyIcon();
            return IntPtr.Zero;
        }

        if (msg == WM_TRAYICON)
        {
            var evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == WM_LBUTTONUP || evt == WM_LBUTTONDBLCLK)
            {
                LeftClicked?.Invoke(this, EventArgs.Empty);
            }
            else if (evt == WM_RBUTTONUP || evt == WM_CONTEXTMENU)
            {
                ShowContextMenu();
            }
            return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        if (_disposed || _hwnd == IntPtr.Zero)
            return;

        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
            return;

        var presets = _getPresets();
        var presetSubmenu = CreatePopupMenu();

        try
        {
            AppendMenuW(menu, MF_STRING, new UIntPtr(CmdNewWindow), "New Folder Window");

            if (presetSubmenu != IntPtr.Zero)
            {
                if (presets.Count == 0)
                {
                    AppendMenuW(presetSubmenu, MF_STRING | MF_GRAYED, UIntPtr.Zero, "(No saved presets)");
                }
                else
                {
                    for (var i = 0; i < presets.Count; i++)
                    {
                        var cmdId = CmdPresetBase + (uint)i;
                        AppendMenuW(presetSubmenu, MF_STRING, new UIntPtr(cmdId), EscapeMenuText(presets[i].Name));
                    }
                }

                AppendMenuW(menu, MF_POPUP, new UIntPtr((ulong)presetSubmenu.ToInt64()), "Saved Presets");
            }

            AppendMenuW(menu, MF_STRING, new UIntPtr(CmdHotkeys), "Hotkeys & Win+E...");
            AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, string.Empty);
            AppendMenuW(menu, MF_STRING, new UIntPtr(CmdExit), "Exit");

            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);
            var selected = TrackPopupMenuEx(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (selected == CmdNewWindow)
            {
                NewWindowRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (selected == CmdHotkeys)
            {
                HotkeysDialogRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (selected == CmdExit)
            {
                ExitRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (selected >= CmdPresetBase && selected < CmdPresetBase + presets.Count)
            {
                var preset = presets[(int)(selected - CmdPresetBase)];
                PresetRequested?.Invoke(this, preset.Id);
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        RemoveNotifyIcon();

        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (_ownsIcon && _iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
            _ownsIcon = false;
        }

        UnregisterClassW(_className, GetModuleHandleW(null));
    }
}
