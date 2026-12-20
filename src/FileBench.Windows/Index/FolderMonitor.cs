using FileBench.Core.Files;

namespace FileBench.Windows.Index;

/// <summary>
/// FileSystemWatcher only wakes the loop; the truth is always a full rescan, so lost events heal.
/// One loop does all scanning.
/// </summary>
public sealed class FolderMonitor : IFolderMonitor
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan PendingInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(10);

    private readonly IFileCatalog _catalog;
    private readonly FolderScanner _scanner;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private FileSystemWatcher? _watcher;
    private Task? _loop;

    public FolderMonitor(string folder, IFileCatalog catalog, IFileProbe? probe = null, TimeSpan? quietPeriod = null)
    {
        _catalog = catalog;
        _scanner = new FolderScanner(
            folder, probe ?? new WindowsFileProbe(), new CopyStabilityTracker(quietPeriod ?? TimeSpan.FromSeconds(2)));
    }

    public string Folder => _scanner.Folder;

    public MonitorStatus Status { get; private set; } = new(MonitorState.Stopped, 0);

    public event EventHandler<MonitorStatus>? StatusChanged;

    /// <summary>A pass failed unexpectedly; the loop goes on.</summary>
    public event EventHandler<Exception>? ScanFailed;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_stop.IsCancellationRequested, this);
        _loop ??= Task.Run(() => RunAsync(_stop.Token));
    }

    public void RequestRescan()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // A wake-up is already queued.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }

        Interlocked.Exchange(ref _watcher, null)?.Dispose();
        SetStatus(new MonitorStatus(MonitorState.Stopped, 0));
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                var interval = IdleInterval;
                try
                {
                    EnsureWatcher();
                    var scan = _scanner.Scan(cancellationToken);
                    _catalog.Reconcile(scan);
                    SetStatus(new MonitorStatus(
                        scan.Succeeded ? MonitorState.Watching : MonitorState.FolderUnavailable, scan.PendingCount));
                    if (scan.PendingCount > 0)
                    {
                        interval = PendingInterval;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    ScanFailed?.Invoke(this, e);
                }

                if (await _wake.WaitAsync(interval, cancellationToken).ConfigureAwait(false))
                {
                    await Task.Delay(Debounce, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void EnsureWatcher()
    {
        if (_watcher is not null || !Directory.Exists(Folder))
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(Folder)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            watcher.Created += (_, _) => RequestRescan();
            watcher.Changed += (_, _) => RequestRescan();
            watcher.Deleted += (_, _) => RequestRescan();
            watcher.Renamed += (_, _) => RequestRescan();
            watcher.Error += (_, _) =>
            {
                Interlocked.Exchange(ref _watcher, null)?.Dispose();
                RequestRescan();
            };
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Periodic rescans still work without events.
        }
    }

    private void SetStatus(MonitorStatus status)
    {
        if (status != Status)
        {
            Status = status;
            StatusChanged?.Invoke(this, status);
        }
    }
}
