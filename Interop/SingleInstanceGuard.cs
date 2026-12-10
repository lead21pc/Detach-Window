using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FolderWorkspace.Core;

namespace FolderWorkspace.Interop;

public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultMutexName = @"Local\FolderWorkspace_SingleInstance_v1";
    public static readonly string DefaultPipeName =
        $"FolderWorkspace_IPC_v1_S{Process.GetCurrentProcess().SessionId}";

    private readonly string _mutexName;
    private readonly string _pipeName;
    private Mutex? _mutex;
    private CancellationTokenSource? _listenCts;
    private Task? _listenTask;
    private bool _disposed;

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

        var mutex = new Mutex(initiallyOwned: true, name: _mutexName, out var createdNew);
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
                    // Ignore transient pipe errors and keep listening for future activations.
                }
            }
        }, ct);
    }

    public static bool SendActivationToPrimary(StartupCommand command, string? pipeName = null, int timeoutMs = 1500)
    {
        var targetPipe = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
        try
        {
            using var client = new NamedPipeClientStream(".", targetPipe, PipeDirection.Out);
            client.Connect(timeoutMs);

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
