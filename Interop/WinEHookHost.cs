using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FolderWorkspace.Interop;

public sealed class WinEHookHost : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const uint LLKHF_INJECTED = 0x00000010;

    private const uint VK_E = 0x45;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private const ushort VK_UNASSIGNED_MASK = 0xE8;

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const uint PM_NOREMOVE = 0x0000;
    private const uint WM_QUIT = 0x0012;

    private readonly LowLevelKeyboardProc _procDelegate;
    private IntPtr _hookHandle;
    private Thread? _hookThread;
    private uint _hookThreadId;
    private bool _winEHeld;
    private long _lastTriggerTickMs;
    private bool _disposed;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, LowLevelKeyboardProc lpfn, IntPtr hmod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessageW(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    public WinEHookHost()
    {
        _procDelegate = HookCallback;
    }

    public bool IsEnabled => _hookThread is not null;

    /// <summary>Raised on the hook thread; handlers must return quickly.</summary>
    public event EventHandler? WinEPressed;

    public bool TrySetEnabled(bool enabled, out string? error)
    {
        error = null;
        if (_disposed)
        {
            error = "Win+E hook host is disposed.";
            return false;
        }

        if (!enabled)
        {
            Unhook();
            return true;
        }

        if (_hookThread is not null)
            return true;

        // Windows sends every keystroke through the thread that installed the hook. On a thread of its own, a busy
        // UI thread can neither delay typing in other applications nor make Windows drop the hook.
        var started = new TaskCompletionSource<int>();
        var thread = new Thread(() => RunHookThread(started)) { IsBackground = true, Name = "FolderWorkspace Win+E hook" };
        thread.Start();

        var errorCode = started.Task.GetAwaiter().GetResult();
        if (errorCode != 0)
        {
            thread.Join();
            error = new Win32Exception(errorCode).Message;
            return false;
        }

        _hookThread = thread;
        return true;
    }

    private void RunHookThread(TaskCompletionSource<int> started)
    {
        _winEHeld = false;
        _hookThreadId = GetCurrentThreadId();
        PeekMessageW(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE); // Creates the queue that Unhook posts WM_QUIT to.

        _hookHandle = SetWindowsHookExW(WH_KEYBOARD_LL, _procDelegate, GetModuleHandleW(null), 0);
        if (_hookHandle == IntPtr.Zero)
        {
            var errorCode = Marshal.GetLastWin32Error();
            started.SetResult(errorCode != 0 ? errorCode : -1);
            return;
        }

        started.SetResult(0);
        while (GetMessageW(out _, IntPtr.Zero, 0, 0) > 0)
        {
            // Hook callbacks run inside GetMessageW; no other messages are expected.
        }

        UnhookWindowsHookEx(_hookHandle);
        _hookHandle = IntPtr.Zero;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = wParam.ToInt32();
            var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            if (msg is WM_KEYUP or WM_SYSKEYUP)
            {
                if (kb.vkCode is VK_E or VK_LWIN or VK_RWIN)
                    _winEHeld = false;
            }
            else if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                if (kb.vkCode == VK_E && (kb.flags & LLKHF_INJECTED) == 0)
                {
                    var winDown = GetAsyncKeyState(VK_LWIN) < 0 || GetAsyncKeyState(VK_RWIN) < 0;
                    var noExtraModifiers = GetAsyncKeyState(VK_CONTROL) >= 0 &&
                                           GetAsyncKeyState(VK_MENU) >= 0 &&
                                           GetAsyncKeyState(VK_SHIFT) >= 0;

                    if (winDown && noExtraModifiers)
                    {
                        var now = Environment.TickCount64;
                        if (!_winEHeld && (now - _lastTriggerTickMs) >= 250)
                        {
                            _winEHeld = true;
                            _lastTriggerTickMs = now;
                            SuppressStartMenuOnWinRelease();
                            WinEPressed?.Invoke(this, EventArgs.Empty);
                        }
                        return new IntPtr(1);
                    }
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private static void SuppressStartMenuOnWinRelease()
    {
        var inputs = new INPUT[]
        {
            new()
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion { ki = new KEYBDINPUT { wVk = VK_UNASSIGNED_MASK } }
            },
            new()
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion { ki = new KEYBDINPUT { wVk = VK_UNASSIGNED_MASK, dwFlags = KEYEVENTF_KEYUP } }
            }
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private void Unhook()
    {
        if (_hookThread is null)
            return;

        PostThreadMessageW(_hookThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _hookThread.Join(TimeSpan.FromSeconds(2));
        _hookThread = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Unhook();
    }
}
