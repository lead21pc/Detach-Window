using FoldCall.Interop;
using static FoldCall.Core.Texts;

namespace FoldCall.Platform;

public static class HotkeyHosts
{
    private static bool _onWayland;

    /// <summary>To be called before Avalonia starts, because it replaces this variable to steer GTK.</summary>
    public static void DetectSession() =>
        _onWayland = OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    public static IHotkeyHost Create()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return new GlobalHotkeyHost();
            if (OperatingSystem.IsMacOS())
                return new MacHotkeyHost();
            if (_onWayland)
                return new NoHotkeyHost(Tr("Global hotkeys are not available on a Wayland desktop yet."));
            return new X11HotkeyHost();
        }
        catch (Exception ex)
        {
            return new NoHotkeyHost(Tr("Global hotkeys are not available: {0}", ex.Message));
        }
    }

    private sealed class NoHotkeyHost(string reason) : IHotkeyHost
    {
        public event EventHandler<Guid>? HotkeyPressed
        {
            add { }
            remove { }
        }

        public bool TryRegister(Guid bindingId, uint modifiers, uint virtualKey, out string? error)
        {
            error = reason;
            return false;
        }

        public void UnregisterAll()
        {
        }

        public void Dispose()
        {
        }
    }
}
