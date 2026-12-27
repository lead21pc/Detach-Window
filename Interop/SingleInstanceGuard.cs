using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoldCall.Core;

namespace FoldCall.Interop;

public sealed class SingleInstanceGuard : IDisposable
{
    // An instance with its own data folder must not hand its activation to the user's running app, or the reverse.
    private static readonly string ProfileSuffix = WorkspaceStorage.DataDirectoryOverride is { } dir
        ? "_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dir.ToUpperInvariant())))[..16]
        : string.Empty;

    // Outside Windows every terminal is a session of its own, so names are scoped by user instead. They are short
    // because they become the path of a socket, which macOS limits to 104 characters.
    private static readonly string UserScope =
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..8];

    public static readonly string DefaultMutexName = OperatingSystem.IsWindows()
        ? $@"Local\FoldCall_SingleInstance_v1{ProfileSuffix}"
        : $@"Global\FoldCall_{UserScope}{ProfileSuffix}";

    public static readonly string DefaultPipeName = OperatingSystem.IsWindows()
        ? $"FoldCall_IPC_v1_S{Process.GetCurrentProcess().SessionId}{ProfileSuffix}"
        : $"fw_{UserScope}{ProfileSuffix}";

    private readonly string _mutexName;
    private readonly string _pipeName;
    private Mutex? _mutex;
    private CancellationTokenSource? _listenCts;
    private Task? _listenTask;
    private bool _disposed;
    private int _failedListenAttempts;

    internal int FailedListenAttempts => Volatile.Read(ref _failedListenAttempts);

    public SingleInstanceGuard(
        string? mutexName = null,
        string? pipeName = null)
    {
        _mutexName = string.IsNullOrWhiteSpace(mutexName) ? DefaultMutexName : mutexName;
        _pipeName = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
    }

    public bool TryAcquirePrimary()
    {
        if (_disposed || _mutex is not null)
            return _mutex is not null;

        Mutex mutex;
        bool createdNew;
        try
        {
            mutex = new Mutex(initiallyOwned: true, name: _mutexName, out createdNew);
        }
        catch (UnauthorizedAccessException)
        {
            // The mutex exists but belongs to an instance running as administrator.
            return false;
        }

        if (!createdNew)
        {
            mutex.Dispose();
            return false;
        }

        _mutex = mutex;
        return true;
    }

    public void StartListening(Action<StartupCommand> onActivation)
    {
        if (_disposed || _listenCts is not null)
            return;

        _listenCts = new CancellationTokenSource();
        var ct = _listenCts.Token;

        _listenTask = Task.Run(async () =>
        {
            var retryDelayMs = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    retryDelayMs = 0;
                    await server.WaitForConnectionAsync(ct);

                    using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                    var line = await reader.ReadLineAsync(ct);
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        var cmd = JsonSerializer.Deserialize<StartupCommand>(line);
                        if (cmd is not null)
                            onActivation(cmd);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Keep listening for future activations, but back off: when the pipe cannot be created at all
                    // (for example its name is taken), retrying at once would keep a CPU core busy.
                    Interlocked.Increment(ref _failedListenAttempts);
                    retryDelayMs = Math.Clamp(retryDelayMs * 2, 100, 5000);
                    try
                    {
                        await Task.Delay(retryDelayMs, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }, ct);
    }

    private const int AsfwAny = -1;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public static bool SendActivationToPrimary(StartupCommand command, string? pipeName = null, int timeoutMs = 1500)
    {
        var targetPipe = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
        try
        {
            using var client = new NamedPipeClientStream(".", targetPipe, PipeDirection.Out);
            client.Connect(timeoutMs);
            // This start was asked for by the user, so it may bring a window to the front; the running app may now too.
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(AsfwAny);

            var payload = JsonSerializer.Serialize(command) + "\n";
            var bytes = Encoding.UTF8.GetBytes(payload);
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _listenCts?.Cancel();
        _listenCts?.Dispose();
        _listenCts = null;

        _mutex?.Dispose();
        _mutex = null;
    }
}
