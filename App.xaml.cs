using FolderWorkspace.Core;
using FolderWorkspace.Interop;
using FolderWorkspace.UI;
using Microsoft.UI.Xaml;

namespace FolderWorkspace;

public partial class App : Application
{
    private SingleInstanceGuard? _singleInstance;
    private WorkspaceCoordinator? _coordinator;
    private WindowHostManager? _hostManager;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            _hostManager?.SaveState();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cmd = StartupArgs.Parse(Environment.GetCommandLineArgs().Skip(1).ToArray());

        var guard = new SingleInstanceGuard();
        if (!guard.TryAcquirePrimary())
        {
            SingleInstanceGuard.SendActivationToPrimary(cmd);
            guard.Dispose();
            Exit();
            return;
        }

        _singleInstance = guard;
        var persisted = WorkspaceStorage.Load();
        _coordinator = WorkspaceCoordinator.FromState(persisted);
        _hostManager = new WindowHostManager(_coordinator, () => _singleInstance?.Dispose());
        _hostManager.InitializeOnStartup(cmd);

        _singleInstance.StartListening(remoteCmd => _hostManager.DispatchExternalActivation(remoteCmd));
    }
}
