using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace FoldCall.Interop;

/// <summary>
/// The Open and Save dialogs of other programs: knowing one when it comes to the front, and sending it to a folder the
/// way a user would, by typing the folder into its file name box and pressing Open. The name typed before comes back.
/// </summary>
[SupportedOSPlatform("windows")]
public static class FileDialogs
{
    /// <summary>The file name box of the dialogs of Windows Vista and later (1148), and of the older ones (1152).</summary>
    private static readonly int[] FileNameIds = [1148, 1152, 1001];

    private const int IDOK = 1;
    private const uint WM_SETTEXT = 0x000C;
    private const uint WM_GETTEXT = 0x000D;
    private const uint WM_GETTEXTLENGTH = 0x000E;
    private const uint WM_COMMAND = 0x0111;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    /// <summary>A dialog box: maybe an Open or Save dialog whose controls are not made yet.</summary>
    public static bool IsDialogBox(IntPtr window) => window != IntPtr.Zero && ClassOf(window) == "#32770";

    /// <summary>True for an Open or Save dialog: a dialog box with a file name box and a list of files.</summary>
    public static bool IsFileDialog(IntPtr window) =>
        window != IntPtr.Zero && ClassOf(window) == "#32770" && FileNameBox(window) != IntPtr.Zero;

    /// <summary>The windows inside with a file name number, for a trace.</summary>
    public static string Describe(IntPtr dialog)
    {
        var parts = new List<string>();
        EnumChildWindows(dialog, (child, _) =>
        {
            if (FileNameIds.Contains(GetDlgCtrlID(child)))
                parts.Add($"{ClassOf(child)}#{GetDlgCtrlID(child)}{(IsWindowVisible(child) ? "" : "(hidden)")}");
            return true;
        }, IntPtr.Zero);
        return string.Join(", ", parts);
    }

    /// <summary>The edit box to type the file name in, inside its combo box where there is one.</summary>
    private static IntPtr FileNameBox(IntPtr dialog)
    {
        var found = IntPtr.Zero;
        EnumChildWindows(dialog, (child, _) =>
        {
            // Not asked whether it is visible: the dialog shows its name box only a moment after it is in front.
            if (!FileNameIds.Contains(GetDlgCtrlID(child)))
                return true;
            var cls = ClassOf(child);
            if (cls == "Edit")
            {
                found = child;
                return false;
            }

            if (cls is "ComboBox" or "ComboBoxEx32" && FindEdit(child) is var edit && edit != IntPtr.Zero)
            {
                found = edit;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static IntPtr FindEdit(IntPtr parent)
    {
        var edit = FindWindowExW(parent, IntPtr.Zero, "Edit", null);
        if (edit != IntPtr.Zero)
            return edit;
        // A ComboBoxEx32 holds a ComboBox that holds the edit box.
        var inner = FindWindowExW(parent, IntPtr.Zero, "ComboBox", null);
        return inner == IntPtr.Zero ? IntPtr.Zero : FindWindowExW(inner, IntPtr.Zero, "Edit", null);
    }

    /// <summary>
    /// Sends the dialog to the folder and puts back the name that was in the file name box, so that a Save keeps the
    /// name the program proposed. Returns false when the dialog has no file name box.
    /// </summary>
    public static async Task<bool> NavigateAsync(IntPtr dialog, string folder)
    {
        var box = FileNameBox(dialog);
        if (box == IntPtr.Zero)
            return false;

        var before = TextOf(box);
        SendMessageW(box, WM_SETTEXT, IntPtr.Zero, folder);
        // The Open or Save button, as the user would press it: with a folder in the box the dialog goes there.
        PostMessageW(dialog, WM_COMMAND, (IntPtr)IDOK, GetDlgItem(dialog, IDOK));

        // The dialog takes a moment to go there, then the name comes back.
        for (var i = 0; i < 20 && IsWindow(dialog); i++)
        {
            await Task.Delay(50);
            var now = TextOf(box);
            if (now.Length == 0 || !string.Equals(now, folder, StringComparison.OrdinalIgnoreCase))
                break;
        }

        if (IsWindow(dialog) && FileNameBox(dialog) is var again && again != IntPtr.Zero)
            SendMessageW(again, WM_SETTEXT, IntPtr.Zero, before);
        return true;
    }

    /// <summary>Calls back on the UI thread whenever a window of another program comes to the front.</summary>
    public sealed class ForegroundWatch : IDisposable
    {
        private readonly WinEventProc _proc;
        private readonly IntPtr _hook;

        public ForegroundWatch(Action<IntPtr> changed)
        {
            // Kept in a field: the delegate must live as long as the hook.
            _proc = (_, _, window, idObject, _, _, _) =>
            {
                if (idObject == 0)
                    changed(window);
            };
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }

        public bool IsWatching => _hook != IntPtr.Zero;

        public void Dispose()
        {
            if (_hook != IntPtr.Zero)
                UnhookWinEvent(_hook);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public override readonly string ToString() => $"{Left},{Top} to {Right},{Bottom}";
    }

    /// <summary>The class and title of a window, for a trace.</summary>
    public static string TitleOf(IntPtr window)
    {
        var length = GetWindowTextLengthW(window);
        var text = new StringBuilder(length + 1);
        GetWindowTextW(window, text, text.Capacity);
        return $"{ClassOf(window)} '{text}'";
    }

    public static Rect? BoundsOf(IntPtr window) => GetWindowRect(window, out var r) ? r : null;

    public static bool IsAlive(IntPtr window) => IsWindow(window) && IsWindowVisible(window);

    public static bool Exists(IntPtr window) => IsWindow(window);

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(64);
        return GetClassNameW(window, name, name.Capacity) > 0 ? name.ToString() : string.Empty;
    }

    private static string TextOf(IntPtr box)
    {
        var length = (int)SendMessageW(box, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        var text = new StringBuilder(length + 1);
        SendMessageW(box, WM_GETTEXT, (IntPtr)text.Capacity, text);
        return text.ToString();
    }

    private delegate bool EnumProc(IntPtr window, IntPtr data);

    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr window, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr dialog, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, string text);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, StringBuilder text);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
}
