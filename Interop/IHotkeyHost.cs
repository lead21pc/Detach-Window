namespace FolderWorkspace.Interop;

/// <summary>Shortcuts that work while another application has the focus. Keys and modifiers use the Windows codes everywhere.</summary>
public interface IHotkeyHost : IDisposable
{
    event EventHandler<Guid>? HotkeyPressed;

    bool TryRegister(Guid bindingId, uint modifiers, uint virtualKey, out string? error);

    void UnregisterAll();
}
