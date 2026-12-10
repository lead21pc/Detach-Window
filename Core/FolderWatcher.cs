namespace FolderWorkspace.Core;

public sealed class FolderWatcher : IDisposable
{
    private readonly int _debounceMs;
    private readonly object _sync = new();
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private string? _watchedDirectory;
    private bool _disposed;

    public FolderWatcher(int debounceMs = 200)
    {
        _debounceMs = Math.Max(50, debounceMs);
    }

    public event EventHandler<string>? DirectoryChanged;

    public void Watch(string? directory)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            if (string.Equals(_watchedDirectory, directory, StringComparison.OrdinalIgnoreCase) && _watcher is not null)
                return;

            StopLocked();
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return;

            try
            {
                var watcher = new FileSystemWatcher(directory)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    EnableRaisingEvents = true
                };

                watcher.Created += OnRawChanged;
                watcher.Deleted += OnRawChanged;
                watcher.Changed += OnRawChanged;
                watcher.Renamed += OnRawRenamed;
                watcher.Error += (_, _) => ScheduleNotify();

                _watcher = watcher;
                _watchedDirectory = directory;
            }
            catch
            {
                StopLocked();
            }
        }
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
        _debounceTimer?.Dispose();
        _debounceTimer = null;

        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }

        _watchedDirectory = null;
    }

    private void OnRawChanged(object sender, FileSystemEventArgs e) => ScheduleNotify();
    private void OnRawRenamed(object sender, RenamedEventArgs e) => ScheduleNotify();

    private void ScheduleNotify()
    {
        lock (_sync)
        {
            if (_disposed || _watchedDirectory is null)
                return;

            if (_debounceTimer is null)
            {
                _debounceTimer = new Timer(_ =>
                {
                    string? dir;
                    lock (_sync)
                    {
                        if (_disposed || _watchedDirectory is null)
                            return;
                        dir = _watchedDirectory;
                    }

                    DirectoryChanged?.Invoke(this, dir);
                }, null, _debounceMs, Timeout.Infinite);
            }
            else
            {
                _debounceTimer.Change(_debounceMs, Timeout.Infinite);
            }
        }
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
