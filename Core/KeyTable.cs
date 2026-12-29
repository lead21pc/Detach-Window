using static FoldCall.Core.Texts;
namespace FoldCall.Core;

/// <summary>Something that a key does inside the windows of FoldCall, with the keys it has unless the user changes them.</summary>
public sealed record KeyAction(string Id, string Name, IReadOnlyList<Shortcut> Defaults);

/// <summary>
/// The keys of FoldCall's own windows, which the user may change. Together with the keys of the presets, which work in every
/// program, and Alt with a number, which sends files to a pane, it is one table in which no key does two things.
/// Ctrl stands for Cmd on a Mac.
/// </summary>
public sealed class KeyTable
{
    public const string Address = "address";
    public const string Filter = "filter";
    public const string Subfolders = "subfolders";
    public const string Locate = "locate";
    public const string Back = "back";
    public const string Forward = "forward";
    public const string Up = "up";
    public const string Refresh = "refresh";
    public const string Rename = "rename";
    public const string Delete = "delete";
    public const string Copy = "copy";
    public const string Cut = "cut";
    public const string Paste = "paste";
    public const string SelectAll = "selectAll";
    public const string Undo = "undo";
    public const string NewFolder = "newFolder";
    public const string Reopen = "reopen";
    public const string Properties = "properties";
    public const string Compare = "compare";
    public const string Zoom = "zoom";
    public const string Link = "link";
    public const string Jump = "jump";
    public const string PasteInto = "pasteInto";

    private const uint Ctrl = Shortcut.Control;
    private const uint Alt = Shortcut.Alt;
    private const uint Shift = Shortcut.Shift;

    public static readonly IReadOnlyList<KeyAction> Actions = BuildActions();

    private readonly Dictionary<string, List<Shortcut>> _own = new(StringComparer.Ordinal);

    public KeyTable(IReadOnlyDictionary<string, List<string>>? saved = null)
    {
        foreach (var (id, keys) in saved ?? new Dictionary<string, List<string>>())
        {
            if (Find(id) is null)
                continue;
            var parsed = keys.Select(k => Shortcut.TryParse(k, out var s) ? s : (Shortcut?)null).OfType<Shortcut>().Distinct().ToList();
            // Keys that something else took in the meantime are left out, so no key ever does two things.
            _own[id] = parsed.Where(k => !_own.Any(o => o.Value.Contains(k))).ToList();
        }

        // What the user chose wins over what the app came with.
        foreach (var (id, keys) in _own.ToList())
        {
            foreach (var action in Actions.Where(a => a.Id != id && !_own.ContainsKey(a.Id) && a.Defaults.Any(keys.Contains)).ToList())
                _own[action.Id] = action.Defaults.Except(keys).ToList();
        }
    }

    private bool UsedElsewhere(string id, Shortcut key) => Actions.Any(a => a.Id != id && KeysOf(a.Id).Contains(key));

    /// <summary>Raised after a key was added, taken away or put back.</summary>
    public event Action? Changed;

    public static KeyAction? Find(string id) => Actions.FirstOrDefault(a => a.Id == id);

    public IReadOnlyList<Shortcut> KeysOf(string id) =>
        _own.TryGetValue(id, out var own) ? own : Find(id)?.Defaults ?? [];

    public bool IsChanged(string id) => _own.ContainsKey(id);

    /// <summary>What these keys do in FoldCall's windows, if anything.</summary>
    public string? ActionAt(Shortcut key) => Actions.FirstOrDefault(a => KeysOf(a.Id).Contains(key))?.Id;

    /// <summary>Only what the user changed; the rest follows the defaults of the app.</summary>
    public Dictionary<string, List<string>> ToSaved() =>
        _own.ToDictionary(p => p.Key, p => p.Value.Select(k => k.ToString()).ToList());

    /// <summary>The number of the pane that Alt with these keys sends files to, or 0.</summary>
    public static int PaneNumber(Shortcut key) =>
        key.Modifiers is Alt or (Alt | Shift) && key.VirtualKey is >= '1' and <= '9' ? (int)(key.VirtualKey - '0')
        : key.Modifiers is Alt or (Alt | Shift) && key.VirtualKey is >= 0x61 and <= 0x69 ? (int)(key.VirtualKey - 0x60)
        : 0;

    /// <summary>Why these keys cannot do this, or null when they can.</summary>
    public string? Problem(string id, Shortcut key, IEnumerable<Preset> presets)
    {
        if (KeysOf(id).Contains(key))
            return Tr("{0} already does this.", key);
        if (ActionAt(key) is { } other)
            return Tr("{0} is already used for \"{1}\". Take it away there first.", key, Tr(Find(other)!.Name));
        if (PaneNumber(key) is var pane and > 0)
            return Tr("{0} sends what you chose to pane {1} of a group.", key, pane);
        if (presets.FirstOrDefault(p => p.Key == key) is { } preset)
            return Tr("{0} calls the preset \"{1}\" in every program, so it would never get here.", key, preset.Name);
        if ((key.Modifiers & Shortcut.Windows) != 0 || IsWindowsOwn(key))
            return Tr("Windows keeps {0} for itself.", key);
        if ((key.Modifiers & ~Shift) == 0 && !MayStandAlone(key.VirtualKey))
            return Tr("{0} is needed to type a name and to move through the list. Hold Ctrl or Alt as well.", key);
        return null;
    }

    public string? Add(string id, Shortcut key, IEnumerable<Preset> presets)
    {
        if (Find(id) is null)
            return Tr("There is no such thing to do.");
        if (Problem(id, key, presets) is { } problem)
            return problem;
        _own[id] = [.. KeysOf(id), key];
        Changed?.Invoke();
        return null;
    }

    public void Remove(string id, Shortcut key)
    {
        if (!KeysOf(id).Contains(key))
            return;
        _own[id] = KeysOf(id).Where(k => k != key).ToList();
        Changed?.Invoke();
    }

    /// <summary>Back to the keys the app came with, except those that something else uses now.</summary>
    public void Reset(string id)
    {
        if (!_own.ContainsKey(id))
            return;
        var lost = Find(id)!.Defaults.Where(k => UsedElsewhere(id, k)).ToList();
        _own.Remove(id);
        if (lost.Count > 0)
            _own[id] = Find(id)!.Defaults.Except(lost).ToList();
        Changed?.Invoke();
    }

    /// <summary>Keys that work without Ctrl or Alt, because they type nothing and do not move in the list.</summary>
    private static bool MayStandAlone(uint virtualKey) => virtualKey is >= 0x70 and <= 0x87 or 0x08 or 0x2D or 0x2E;

    private static bool IsWindowsOwn(Shortcut key) => key.ToString() is "Alt+F4" or "Alt+Tab" or "Alt+Shift+Tab" or "Alt+Esc" or "Alt+Space" or "Ctrl+Esc" or "Ctrl+Shift+Esc" or "Ctrl+Alt+Delete";

    private static List<KeyAction> BuildActions()
    {
        static Shortcut K(uint modifiers, uint key) => new(modifiers, key);
        List<KeyAction> actions =
        [
            new(Address, "Type an address", [K(Ctrl, 'L'), K(Alt, 'D'), K(0, 0x73)]),
            new(Filter, "Filter the list", [K(Ctrl, 'F'), K(0, 0x72)]),
            new(Subfolders, "Search subfolders too", [K(Ctrl | Shift, 'F')]),
            new(Locate, "Open the folder it is in", [K(Ctrl, 0x0D)]),
            new(Back, "Go back", [K(Alt, 0x25)]),
            new(Forward, "Go forward", [K(Alt, 0x27)]),
            new(Up, "Go up one folder", [K(Alt, 0x26), K(0, 0x08)]),
            new(Refresh, "Refresh", [K(0, 0x74)]),
            new(Rename, "Rename", [K(0, 0x71)]),
            new(Delete, "Delete", OperatingSystem.IsMacOS() ? [K(0, 0x2E), K(Ctrl, 0x08)] : [K(0, 0x2E)]),
            new(Copy, "Copy", [K(Ctrl, 'C')]),
            new(Cut, "Cut", [K(Ctrl, 'X')]),
            new(Paste, "Paste", [K(Ctrl, 'V')]),
            new(PasteInto, "Paste into the chosen folder", []),
            new(SelectAll, "Select all", [K(Ctrl, 'A')]),
            new(Undo, "Undo", [K(Ctrl, 'Z')]),
            new(NewFolder, "New folder", [K(Ctrl | Shift, 'N')]),
            new(Reopen, "Reopen a closed folder", [K(Ctrl | Shift, 'T')]),
            new(Compare, "Compare with another pane", [K(Ctrl | Shift, 'D')]),
            new(Zoom, "Fill the window with this pane, or show all again", [K(0, 0x7A)]),
            new(Link, "Go together with another pane, or go alone again", [K(Ctrl | Shift, 'L')]),
            new(Jump, "Go to another folder", [K(Ctrl, 'G')])
        ];
        if (OperatingSystem.IsWindows())
            actions.Add(new(Properties, "Properties", [K(Alt, 0x0D)]));
        return actions;
    }
}
