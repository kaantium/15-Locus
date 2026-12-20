namespace FileBench.Core.Files;

public enum MonitorState
{
    Stopped,
    Watching,

    /// <summary>The folder cannot be listed; records are left as they are.</summary>
    FolderUnavailable,
}

public sealed record MonitorStatus(MonitorState State, int PendingCount);

/// <summary>Watches one folder and feeds the catalog. Events are raised on a background thread.</summary>
public interface IFolderMonitor : IAsyncDisposable
{
    string Folder { get; }

    MonitorStatus Status { get; }

    event EventHandler<MonitorStatus>? StatusChanged;

    void Start();

    /// <summary>Asks for a pass soon; does not wait for it.</summary>
    void RequestRescan();
}
