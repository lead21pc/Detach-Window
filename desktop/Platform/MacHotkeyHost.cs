using System.Runtime.InteropServices;
using FoldCall.Interop;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

/// <summary>Carbon hotkeys: old, but still the only way on macOS that needs no accessibility permission.</summary>
internal sealed partial class MacHotkeyHost : IHotkeyHost
{
    private const uint Signature = 0x46575053; // 'FWPS'
    private const uint KeyboardClass = 0x6B657962; // 'keyb'
    private const uint HotKeyPressed = 5;
    private const uint DirectObject = 0x2D2D2D2D; // '----'
    private const uint TypeHotKeyId = 0x686B6964; // 'hkid'
    private const int AlreadyExists = -9878;

    // Key positions of A-Z, 0-9 and F1-F12 on a Mac keyboard.
    private static readonly byte[] Letters = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6];
    private static readonly byte[] Digits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25];
    private static readonly byte[] FunctionKeys = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111];

    private static MacHotkeyHost? _current;

    private readonly Dictionary<uint, (Guid BindingId, IntPtr Reference)> _registered = new();
    private readonly IntPtr _handler;
    private uint _nextId = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct EventType
    {
        public uint Class;
        public uint Kind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HotKeyId
    {
        public uint Signature;
        public uint Id;
    }

    public unsafe MacHotkeyHost()
    {
        _current = this;
        var type = new EventType { Class = KeyboardClass, Kind = HotKeyPressed };
        var status = InstallEventHandler(GetEventDispatcherTarget(), &OnEvent, 1, type, IntPtr.Zero, out _handler);
        if (status != 0)
            throw new InvalidOperationException(Tr("macOS error {0}", status));
    }

    public event EventHandler<Guid>? HotkeyPressed;

    public bool TryRegister(Guid bindingId, uint modifiers, uint virtualKey, out string? error)
    {
        error = null;
        var id = _nextId++;
        if (ToKeyCode(virtualKey) is not { } keyCode)
        {
            error = Tr("This key is not supported on macOS.");
            return false;
        }

        var status = RegisterEventHotKey(keyCode, ToCarbon(modifiers), new HotKeyId { Signature = Signature, Id = id }, GetEventDispatcherTarget(), 0, out var reference);
        if (status != 0)
        {
            error = status == AlreadyExists
                ? Tr("That shortcut is already registered by macOS or another application.")
                : Tr("macOS refused the shortcut (error {0}).", status);
            return false;
        }

        _registered[id] = (bindingId, reference);
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var (_, reference) in _registered.Values)
            UnregisterEventHotKey(reference);
        _registered.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        RemoveEventHandler(_handler);
        _current = null;
    }

    [UnmanagedCallersOnly]
    private static int OnEvent(IntPtr caller, IntPtr carbonEvent, IntPtr userData)
    {
        if (GetEventParameter(carbonEvent, DirectObject, TypeHotKeyId, IntPtr.Zero, 8, IntPtr.Zero, out var id) == 0 &&
            _current is { } host && host._registered.TryGetValue(id.Id, out var hit))
        {
            // Not from inside the native callback: an exception there would end the process.
            Avalonia.Threading.Dispatcher.UIThread.Post(() => host.HotkeyPressed?.Invoke(host, hit.BindingId));
        }

        return 0;
    }

    private static uint? ToKeyCode(uint virtualKey) => virtualKey switch
    {
        >= 0x41 and <= 0x5A => Letters[virtualKey - 0x41],
        >= 0x30 and <= 0x39 => Digits[virtualKey - 0x30],
        >= 0x70 and <= 0x7B => FunctionKeys[virtualKey - 0x70],
        _ => null
    };

    private static uint ToCarbon(uint modifiers) =>
        ((modifiers & GlobalHotkeyHost.MOD_CONTROL) != 0 ? 0x1000u : 0) |
        ((modifiers & GlobalHotkeyHost.MOD_ALT) != 0 ? 0x800u : 0) |
        ((modifiers & GlobalHotkeyHost.MOD_SHIFT) != 0 ? 0x200u : 0);

    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    [LibraryImport(Carbon)]
    private static partial IntPtr GetEventDispatcherTarget();

    [LibraryImport(Carbon)]
    private static unsafe partial int InstallEventHandler(
        IntPtr target, delegate* unmanaged<IntPtr, IntPtr, IntPtr, int> handler, nuint count, in EventType types, IntPtr userData, out IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int RemoveEventHandler(IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int RegisterEventHotKey(uint keyCode, uint modifiers, HotKeyId id, IntPtr target, uint options, out IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int UnregisterEventHotKey(IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int GetEventParameter(
        IntPtr carbonEvent, uint name, uint type, IntPtr actualType, nuint size, IntPtr actualSize, out HotKeyId data);
}
