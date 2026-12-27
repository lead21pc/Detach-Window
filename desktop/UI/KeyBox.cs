using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// Shows the key of a preset, or one key of the table of FoldCall's own windows. Clicked, it takes the next keys that are
/// pressed as the new one.
/// </summary>
internal sealed class KeyBox : Button
{
    private readonly WindowHost _host;
    private readonly bool _inside;
    private Shortcut? _key;
    private bool _listening;
    private bool _modifierSeen;

    /// <param name="inside">For FoldCall's own windows: then Delete and Backspace are keys like others, and the key is
    /// read as these windows read it, with Cmd for Ctrl on a Mac.</param>
    public KeyBox(Shortcut? key, WindowHost host, bool inside = false)
    {
        _host = host;
        _inside = inside;
        _key = key;
        Name = "KeyBox";
        FontSize = 12;
        MinWidth = 86;
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        ShowKey();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>The user pressed these keys, or asked for none (null).</summary>
    public event Action<Shortcut?>? Chosen;

    /// <summary>Something to tell the user while waiting for keys.</summary>
    public event Action<string>? Said;

    public void Show(Shortcut? key)
    {
        _key = key;
        ShowKey();
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (_listening)
            return;

        _listening = true;
        _modifierSeen = false;
        Content = Tr("Press keys...");
        Focus();
        // Otherwise the keys of other presets would call their folders instead of arriving here.
        _host.PauseHotkeys();
        Said?.Invoke(_inside || _key is null ? Tr("Press the keys to use, or Esc to stop.") : Tr("Press the keys to use, Delete for none, or Esc to stop."));
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Stop();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Stop();
    }

    private void Stop()
    {
        if (!_listening)
            return;
        _listening = false;
        _host.RebindHotkeys();
        ShowKey();
    }

    private void ShowKey() => Content = _key?.ToString() ?? (_inside ? "+" : Tr("Set key"));

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_listening)
            return;

        e.Handled = true;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            _modifierSeen = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.None && (e.Key == Key.Escape || (!_inside && e.Key is Key.Delete or Key.Back)))
        {
            Stop();
            Said?.Invoke("");
            if (e.Key != Key.Escape)
                Chosen?.Invoke(null);
            return;
        }

        Shortcut? key = _inside ? ShortcutOf(e) : ToVirtualKey(e.Key) is { } virtualKey ? new Shortcut(Modifiers(e.KeyModifiers, command: KeyModifiers.Control), virtualKey) : null;
        if (key is null)
        {
            Said?.Invoke(Tr("This key cannot be used. Try a letter, a digit or F1 to F12."));
            return;
        }

        Stop();
        Said?.Invoke("");
        Chosen?.Invoke(key);
    }

    /// <summary>The keys of a key press, as the table of FoldCall's windows names them: Ctrl stands for Cmd on a Mac.</summary>
    public static Shortcut? ShortcutOf(KeyEventArgs e)
    {
        var command = Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        return ToVirtualKey(e.Key, anywhere: true) is { } virtualKey ? new Shortcut(Modifiers(e.KeyModifiers, command), virtualKey) : null;
    }

    private static uint Modifiers(KeyModifiers held, KeyModifiers command) =>
        (held.HasFlag(command) ? Shortcut.Control : 0) |
        (held.HasFlag(KeyModifiers.Alt) ? Shortcut.Alt : 0) |
        (held.HasFlag(KeyModifiers.Shift) ? Shortcut.Shift : 0) |
        (command != KeyModifiers.Meta && OperatingSystem.IsWindows() && held.HasFlag(KeyModifiers.Meta) ? Shortcut.Windows : 0);

    private void OnPreviewKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_listening)
            return;

        e.Handled = true;
        if (_modifierSeen && e.KeyModifiers == KeyModifiers.None)
        {
            // Keys that another program has claimed never arrive here, so say what that silence means.
            _modifierSeen = false;
            Said?.Invoke(Tr("No other key arrived. If you did press one, Windows or another program already uses these keys."));
        }
    }

    /// <param name="anywhere">For keys inside FoldCall's windows, which every system can read. Keys for every program are
    /// limited elsewhere to what the system can take.</param>
    internal static uint? ToVirtualKey(Key key, bool anywhere = false) => key switch
    {
        >= Key.A and <= Key.Z => (uint)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (uint)('0' + (key - Key.D0)),
        >= Key.F1 and <= Key.F24 => (uint)(0x70 + (key - Key.F1)),
        // Only Windows knows the rest by these numbers.
        _ when !OperatingSystem.IsWindows() && !anywhere => null,
        >= Key.NumPad0 and <= Key.NumPad9 => (uint)(0x60 + (key - Key.NumPad0)),
        Key.Back => 0x08,
        Key.Tab => 0x09,
        Key.Enter => 0x0D,
        Key.Escape => 0x1B,
        Key.Space => 0x20,
        Key.PageUp => 0x21,
        Key.PageDown => 0x22,
        Key.End => 0x23,
        Key.Home => 0x24,
        Key.Left => 0x25,
        Key.Up => 0x26,
        Key.Right => 0x27,
        Key.Down => 0x28,
        Key.Insert => 0x2D,
        Key.Delete => 0x2E,
        Key.Multiply => 0x6A,
        Key.Add => 0x6B,
        Key.Subtract => 0x6D,
        Key.Decimal => 0x6E,
        Key.Divide => 0x6F,
        Key.OemSemicolon => 0xBA,
        Key.OemPlus => 0xBB,
        Key.OemComma => 0xBC,
        Key.OemMinus => 0xBD,
        Key.OemPeriod => 0xBE,
        Key.OemQuestion => 0xBF,
        Key.OemTilde => 0xC0,
        Key.OemOpenBrackets => 0xDB,
        Key.OemPipe => 0xDC,
        Key.OemCloseBrackets => 0xDD,
        Key.OemQuotes => 0xDE,
        _ => null
    };
}
