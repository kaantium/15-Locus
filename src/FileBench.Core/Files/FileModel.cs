namespace FileBench.Core.Files;

/// <summary>Volume serial plus 128-bit file id. Stays the same across rename and move on one volume.</summary>
public readonly record struct FileIdentity(ulong VolumeSerial, ulong IdHigh, ulong IdLow);

/// <summary>One stable, fully read observation of a file on disk.</summary>
public sealed record FileSnapshot(
    string Path,
    FileIdentity? Identity,
    long Size,
    DateTime LastWriteUtc,
    string? Sha256);

public enum FileDisposition
{
    Inbox,
    Held,
    Ignored,
}

public sealed record FileRecord(
    Guid Id,
    FileSnapshot Snapshot,
    FileDisposition Disposition,
    bool IsMissing,
    DateTime FirstSeenUtc)
{
    /// <summary>The application moved the file to its place; it is no longer waiting in the inbox.</summary>
    public bool IsFiled { get; init; }

    /// <summary>The user's own note; never taken from the file.</summary>
    public string Note { get; init; } = "";

    public string Path => Snapshot.Path;

    public string Name => System.IO.Path.GetFileName(Snapshot.Path);
}
