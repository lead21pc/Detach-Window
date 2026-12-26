using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FolderWorkspace.Core;

namespace FolderWorkspace.Interop;

/// <summary>On many European keyboards Ctrl+Alt is the same as AltGr, so Ctrl+Alt+E may be how the user types a euro sign.</summary>
[SupportedOSPlatform("windows")]
public static class KeyboardLayout
{
    private const uint MAPVK_VK_TO_VSC = 0;
    private const uint LeaveStateAlone = 4;

    public static char? TypedBy(Shortcut shortcut)
    {
        if ((shortcut.Modifiers & (Shortcut.Control | Shortcut.Alt | Shortcut.Windows)) != (Shortcut.Control | Shortcut.Alt))
            return null;

        var keys = new byte[256];
        keys[0x11] = keys[0x12] = 0x80;
        if ((shortcut.Modifiers & Shortcut.Shift) != 0)
            keys[0x10] = 0x80;
        var layout = GetKeyboardLayout(0);
        var typed = new char[8];
        var count = ToUnicodeEx(shortcut.VirtualKey, MapVirtualKeyExW(shortcut.VirtualKey, MAPVK_VK_TO_VSC, layout), keys, typed, typed.Length, LeaveStateAlone, layout);
        return count > 0 && !char.IsControl(typed[0]) ? typed[0] : null;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint thread);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyExW(uint code, uint mapType, IntPtr layout);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, [Out] char[] buffer, int bufferSize, uint flags, IntPtr layout);
}
