namespace FolderWorkspace.Core;

/// <summary>
/// Watches one folder at a time and reports bursts of changes as a single notification. If the folder is missing or the
/// watch breaks (network drop, folder deleted), it keeps retrying and notifies once the folder is available again.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private readonly int _debounceMs;
    private readonly int _maxWaitMs;
    private readonly int _retryMs;
    private readonly object _sync = new();

    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private Timer? _retryTimer;
    private string? _watchedDirectory;
    private long _session; // Changes whenever the watched folder does, so late callbacks can be ignored.
    private bool _isArming;
    private bool _notifyPending;
    private long _firstPendingTickMs;
    private bool _disposed;

    public FolderWatcher(int debounceMs = 200, int maxWaitMs = 1000, int retryMs = 5000)
    {
        _debounceMs = Math.Max(50, debounceMs);
        _maxWaitMs = Math.Max(_debounceMs, maxWaitMs);
        _retryMs = Math.Max(50, retryMs);
    }

    public event EventHandler<string>? DirectoryChanged;

    /// <summary>
    /// Starts watching <paramref name="directory"/>. May block for a long time on an unreachable network path, so call it
    /// from a background thread. A call whose token is already cancelled does not replace a newer one.
    /// </summary>
    public void Watch(string? directory, CancellationToken ct = default)
    {
        long session;
        lock (_sync)
        {
            if (_disposed || ct.IsCancellationRequested)
                return;

            if (string.Equals(_watchedDirectory, directory, StringComparison.OrdinalIgnoreCase) &&
                (_watcher is not null || _isArming))
            {
                return;
            }

            StopLocked();
            if (string.IsNullOrWhiteSpace(directory))
                return;

            _watchedDirectory = directory;
            _isArming = true;
            session = _session;
        }

        Arm(directory, session, notifyWhenArmed: false);
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopLocked();
        }
    }

    private void StopLocked()
    {
        _session++;
        _isArming = false;
        _notifyPending = false;

        _debounceTimer?.Dispose();
        _debounceTimer = null;
        _retryTimer?.Dispose();
        _retryTimer = null;
        _watcher?.Dispose();
        _watcher = null;
        _watchedDirectory = null;
    }

    /// <summary>Does the potentially slow file system work without holding the lock.</summary>
    private void Arm(string directory, long session, bool notifyWhenArmed)
    {
        var watcher = TryCreateWatcher(directory, session);
        lock (_sync)
        {
            if (_disposed || session != _session)
            {
                watcher?.Dispose();
                return;
            }

            _isArming = false;

            // The watcher turns itself off when it breaks, which can happen before it gets here.
            if (watcher is { EnableRaisingEvents: true })
            {
                _watcher = watcher;
                if (notifyWhenArmed)
                    ScheduleNotifyLocked();
            }
            else
            {
                watcher?.Dispose();
                ScheduleRetryLocked(directory, session);
            }
        }
    }

    private FileSystemWatcher? TryCreateWatcher(string directory, long session)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            if (!Directory.Exists(directory))
                return null;

            watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            watcher.Created += (_, _) => OnRawChange(session);
            watcher.Deleted += (_, _) => OnRawChange(session);
            watcher.Changed += (_, _) => OnRawChange(session);
            watcher.Renamed += (_, _) => OnRawChange(session);
            watcher.Error += (sender, e) => OnError(sender, e, session);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch
        {
            watcher?.Dispose();
            return null;
        }
    }

    private void OnRawChange(long session)
    {
        lock (_sync)
        {
            if (!_disposed && session == _session)
                ScheduleNotifyLocked();
        }
    }

    private void OnError(object sender, ErrorEventArgs e, long session)
    {
        lock (_sync)
        {
            if (_disposed || session != _session)
                return;

            ScheduleNotifyLocked();

            // After a buffer overflow the watcher carries on; after any other error it never raises events again.
            if (e.GetException() is InternalBufferOverflowException || !ReferenceEquals(sender, _watcher))
                return;

            _watcher.Dispose();
            _watcher = null;
            ScheduleRetryLocked(_watchedDirectory!, session);
        }
    }

    private void ScheduleRetryLocked(string directory, long session)
    {
        _retryTimer?.Dispose();
        _retryTimer = new Timer(_ =>
        {
            lock (_sync)
            {
                if (_disposed || session != _session || _watcher is not null || _isArming)
                    return;
                _isArming = true;
            }

            Arm(directory, session, notifyWhenArmed: true);
        }, null, _retryMs, Timeout.Infinite);
    }

    private void ScheduleNotifyLocked()
    {
        var now = Environment.TickCount64;
        if (!_notifyPending)
        {
            _notifyPending = true;
            _firstPendingTickMs = now;
        }

        // Wait for a quiet moment, but not forever: a file being written continuously never goes quiet.
        var remaining = Math.Max(0, _firstPendingTickMs + _maxWaitMs - now);
        var due = Math.Min(_debounceMs, remaining);
        if (_debounceTimer is null)
            _debounceTimer = new Timer(_ => Notify(), null, due, Timeout.Infinite);
        else
            _debounceTimer.Change(due, Timeout.Infinite);
    }

    private void Notify()
    {
        string directory;
        lock (_sync)
        {
            if (_disposed || !_notifyPending || _watchedDirectory is null)
                return;
            _notifyPending = false;
            directory = _watchedDirectory;
        }

        DirectoryChanged?.Invoke(this, directory);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            StopLocked();
        }
    }
}
