namespace FolderWorkspace.Core;

public enum ShortcutVerdict
{
    Fine,

    /// <summary>It works, but takes something away from the user that they may miss.</summary>
    Doubtful,
    Impossible
}

/// <summary>A key together with the modifiers held down, as Windows numbers them. It works in every program.</summary>
public readonly record struct Shortcut(uint Modifiers, uint VirtualKey)
{
    public const uint Alt = 1;
    public const uint Control = 2;
    public const uint Shift = 4;
    public const uint Windows = 8;

    private static readonly Dictionary<uint, string> KeyNames = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2D] = "Insert", [0x2E] = "Delete",
        [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num .", [0x6F] = "Num /",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'"
    };

    /// <summary>What Windows and nearly every program do with these. Windows refuses only a few of them by itself.</summary>
    private static readonly Dictionary<string, string> Known = new()
    {
        ["Ctrl+A"] = "selects everything", ["Ctrl+C"] = "copies", ["Ctrl+X"] = "cuts", ["Ctrl+V"] = "pastes", ["Ctrl+Z"] = "undoes", ["Ctrl+Y"] = "repeats",
        ["Ctrl+S"] = "saves", ["Ctrl+O"] = "opens a file", ["Ctrl+N"] = "opens a new window", ["Ctrl+P"] = "prints", ["Ctrl+F"] = "searches", ["Ctrl+W"] = "closes a tab",
        ["Ctrl+T"] = "opens a tab", ["Ctrl+Tab"] = "switches tabs", ["Ctrl+Esc"] = "opens the Start menu", ["Ctrl+Shift+Esc"] = "opens the Task Manager",
        ["Ctrl+Shift+N"] = "makes a new folder or a private window", ["Ctrl+Shift+T"] = "opens a closed tab again", ["Ctrl+Shift+V"] = "pastes plain text",
        ["Alt+F4"] = "closes a window", ["Alt+Tab"] = "switches windows", ["Alt+Shift+Tab"] = "switches windows", ["Alt+Esc"] = "switches windows",
        ["Alt+Space"] = "opens the window menu", ["Alt+Enter"] = "shows properties", ["Alt+Left"] = "goes back", ["Alt+Right"] = "goes forward", ["Alt+Up"] = "goes to the parent folder",
        ["F1"] = "opens help", ["F2"] = "renames", ["F5"] = "refreshes", ["F11"] = "fills the screen",
        ["Win+A"] = "opens quick settings", ["Win+C"] = "opens Copilot", ["Win+D"] = "shows the desktop", ["Win+E"] = "opens Explorer", ["Win+G"] = "opens the Game Bar",
        ["Win+H"] = "starts dictation", ["Win+I"] = "opens the Windows settings", ["Win+K"] = "connects a screen", ["Win+L"] = "locks the computer", ["Win+M"] = "minimises all windows",
        ["Win+N"] = "opens notifications", ["Win+P"] = "switches screens", ["Win+R"] = "opens Run", ["Win+S"] = "opens search", ["Win+Shift+S"] = "takes a screenshot",
        ["Win+T"] = "goes through the taskbar", ["Win+V"] = "opens the clipboard history", ["Win+W"] = "opens widgets", ["Win+X"] = "opens the power menu", ["Win+Z"] = "opens snap layouts",
        ["Win+Tab"] = "shows all windows", ["Win+Left"] = "snaps a window", ["Win+Right"] = "snaps a window", ["Win+Up"] = "snaps a window", ["Win+Down"] = "snaps a window"
    };

    public override string ToString()
    {
        var parts = new List<string>();
        if ((Modifiers & Windows) != 0)
            parts.Add("Win");
        if ((Modifiers & Control) != 0)
            parts.Add("Ctrl");
        if ((Modifiers & Alt) != 0)
            parts.Add("Alt");
        if ((Modifiers & Shift) != 0)
            parts.Add("Shift");
        parts.Add(VirtualKey switch
        {
            >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => $"{(char)VirtualKey}",
            >= 0x60 and <= 0x69 => $"Num {VirtualKey - 0x60}",
            >= 0x70 and <= 0x87 => $"F{VirtualKey - 0x6F}",
            _ => KeyNames.GetValueOrDefault(VirtualKey, $"key {VirtualKey}")
        });
        return string.Join("+", parts);
    }

    /// <summary>
    /// Tells what the user would lose. Windows itself only refuses keys that another program has claimed in the same way; it
    /// would happily take Ctrl+C away from every program.
    /// </summary>
    /// <param name="types">The character that these keys type on the user's keyboard, if any.</param>
    public (ShortcutVerdict Verdict, string? Reason) Judge(char? types = null)
    {
        var isFunctionKey = VirtualKey is >= 0x70 and <= 0x87;
        if ((Modifiers & ~Shift) == 0 && !isFunctionKey)
        {
            return Modifiers == 0
                ? (ShortcutVerdict.Impossible, "Hold Ctrl, Alt or the Windows key as well, otherwise you could not type with this key any more.")
                : (ShortcutVerdict.Doubtful, $"{this} is needed for typing, and would not type in any program any more.");
        }

        if (Known.TryGetValue(ToString(), out var use))
            return (ShortcutVerdict.Doubtful, $"{this} {use} in most programs, and would not do that any more.");
        if (types is { } typed)
            return (ShortcutVerdict.Doubtful, $"{this} types {typed} on your keyboard, and would not do that any more.");
        if ((Modifiers & Windows) != 0)
            return (ShortcutVerdict.Doubtful, "Windows keeps shortcuts with the Windows key for itself, so a later update may take this one.");
        return Modifiers switch
        {
            0 or Shift => (ShortcutVerdict.Doubtful, $"Other programs may need {this}, and would not get it any more."),
            Control => (ShortcutVerdict.Doubtful, $"Many programs use {this} for something of their own, and would not get it any more."),
            Alt => (ShortcutVerdict.Doubtful, $"Many programs open menus with {this}, and would not get it any more."),
            _ => (ShortcutVerdict.Fine, null)
        };
    }
}
