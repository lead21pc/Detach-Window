using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using FoldCall.UI;
using static FoldCall.Core.Texts;

namespace FoldCall;

public sealed class App : Application
{
    private SingleInstanceGuard? _singleInstance;

    /// <summary>The running workspace, for tests that drive the app from inside.</summary>
    internal WindowHost? Host { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Name = "FoldCall";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            Start(desktop, StartupArgs.Parse(desktop.Args ?? []));

        base.OnFrameworkInitializationCompleted();
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop, StartupCommand command)
    {
        var guard = new SingleInstanceGuard();
        if (!guard.TryAcquirePrimary())
        {
            if (!SingleInstanceGuard.SendActivationToPrimary(command) && !command.StartInTray)
                ReportUnreachableInstance();
            guard.Dispose();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
            return;
        }

        _singleInstance = guard;
        if (WorkspaceStorage.TakeOverOldSettings())
            StartupLauncher.TakeOverOldEntry();
        var state = WorkspaceStorage.Load();
        Languages.Start(state.Language);
        var coordinator = WorkspaceCoordinator.FromState(state);
        var host = Host = new WindowHost(coordinator, () => _singleInstance?.Dispose());
        // Raised when the system logs off or, on macOS, when the user quits from the menu bar.
        desktop.ShutdownRequested += (_, _) => host.PrepareToExit();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => host.SaveState();

        host.InitializeOnStartup(command);
        guard.StartListening(host.DispatchExternalActivation);
    }

    private static void ReportUnreachableInstance()
    {
        var message = Tr("FoldCall is already running but could not be reached.");
        if (OperatingSystem.IsWindows())
        {
            ShellInterop.ShowMessage(
                message + Tr(" If it was started as administrator, exit it from the system tray first, or start this one as administrator too."),
                "FoldCall");
        }
        else
        {
            Console.Error.WriteLine(message);
        }
    }
}
