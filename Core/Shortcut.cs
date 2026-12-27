using static FoldCall.Core.Texts;
namespace FoldCall.Core;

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
    /// <summary>What the keys that most programs use do there, as <see cref="Judge"/> says it.</summary>
    public static IEnumerable<string> KnownUses => Known.Values.Distinct();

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

    /// <summary>Reads keys as <see cref="ToString"/> writes them, such as Ctrl+Shift+T, Alt+Left or F4, in any order.</summary>
    public static bool TryParse(string? text, out Shortcut shortcut)
    {
        shortcut = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Trim().Split('+').Select(p => p.Trim()).ToList();
        // "Num +" is a key with a plus in its name.
        if (parts.Count > 1 && parts[^1].Length == 0 && parts[^2] == "Num")
        {
            parts.RemoveAt(parts.Count - 1);
            parts[^1] = "Num +";
        }

        uint modifiers = 0;
        string? keyName = null;
        foreach (var part in parts)
        {
            uint? flag = part.ToLowerInvariant() switch
            {
                "win" => Windows,
                "ctrl" => Control,
                "alt" => Alt,
                "shift" => Shift,
                _ => null
            };
            if (flag is { } f)
                modifiers |= f;
            else if (keyName is null && part.Length > 0)
                keyName = part;
            else
                return false;
        }

        uint? key = keyName switch
        {
            null => null,
            [var c] when char.ToUpperInvariant(c) is >= 'A' and <= 'Z' or >= '0' and <= '9' => char.ToUpperInvariant(c),
            _ when keyName.StartsWith("Num ", StringComparison.OrdinalIgnoreCase) && keyName.Length == 5 && char.IsAsciiDigit(keyName[4]) => (uint)(0x60 + keyName[4] - '0'),
            _ when keyName.Length > 1 && keyName[0] is 'F' or 'f' && int.TryParse(keyName[1..], out var n) && n is >= 1 and <= 24 => (uint)(0x6F + n),
            _ => KeyNames.Where(p => string.Equals(p.Value, keyName, StringComparison.OrdinalIgnoreCase)).Select(p => (uint?)p.Key).FirstOrDefault()
        };
        if (key is not { } found)
            return false;
        shortcut = new Shortcut(modifiers, found);
        return true;
    }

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
                ? (ShortcutVerdict.Impossible, Tr("Hold Ctrl, Alt or the Windows key as well, otherwise you could not type with this key any more."))
                : (ShortcutVerdict.Doubtful, Tr("{0} is needed for typing, and would not type in any program any more.", this));
        }

        if (Known.TryGetValue(ToString(), out var use))
            return (ShortcutVerdict.Doubtful, Tr("{0} {1} in most programs, and would not do that any more.", this, Tr(use)));
        if (types is { } typed)
            return (ShortcutVerdict.Doubtful, Tr("{0} types {1} on your keyboard, and would not do that any more.", this, typed));
        if ((Modifiers & Windows) != 0)
            return (ShortcutVerdict.Doubtful, Tr("Windows keeps shortcuts with the Windows key for itself, so a later update may take this one."));
        return Modifiers switch
        {
            0 or Shift => (ShortcutVerdict.Doubtful, Tr("Other programs may need {0}, and would not get it any more.", this)),
            Control => (ShortcutVerdict.Doubtful, Tr("Many programs use {0} for something of their own, and would not get it any more.", this)),
            Alt => (ShortcutVerdict.Doubtful, Tr("Many programs open menus with {0}, and would not get it any more.", this)),
            _ => (ShortcutVerdict.Fine, null)
        };
    }
}
