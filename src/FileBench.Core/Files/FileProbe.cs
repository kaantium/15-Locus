namespace FileBench.Core.Files;

public enum ProbeStatus
{
    Ok,
    Missing,

    /// <summary>Another process is still writing to the file, or denies reading it.</summary>
    InUse,

    /// <summary>Content is not on this disk (cloud placeholder); it is not downloaded by probing.</summary>
    NotAvailableOffline,
    Inaccessible,
}

public sealed record FileProbeResult(ProbeStatus Status, FileSnapshot? Snapshot = null);

public enum PathState
{
    Absent,
    File,
    Directory,

    /// <summary>Existence could not be determined. Never treat this as absent.</summary>
    Unknown,
}

public sealed record DirectoryProbeResult(PathState State, FileIdentity? Identity = null, bool IsLocal = false);

/// <summary>Read-only access to the file system. Implemented in the Windows project.</summary>
public interface IFileProbe
{
    /// <summary>
    /// Without a hash only metadata is read: nobody is ever blocked and writers are not detected.
    /// With a hash, a file that has a writer or changes while being read is <see cref="ProbeStatus.InUse"/>;
    /// saving stays possible during the read.
    /// </summary>
    FileProbeResult Probe(string path, bool computeHash, CancellationToken cancellationToken = default);

    PathState GetPathState(string path);

    DirectoryProbeResult ProbeDirectory(string path);
}
