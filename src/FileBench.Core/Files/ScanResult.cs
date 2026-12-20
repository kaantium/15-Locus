namespace FileBench.Core.Files;

/// <summary>Result of one pass over one folder (top level only).</summary>
/// <param name="Folder">The scanned folder, full path.</param>
/// <param name="Succeeded">False when the folder could not be listed; nothing may be marked missing then.</param>
/// <param name="Ready">Files that are stable and were read.</param>
/// <param name="PresentPaths">Every listed file, including ones still being copied. Case-insensitive set.</param>
/// <param name="PendingCount">Files that are not ready yet.</param>
public sealed record ScanResult(
    string Folder,
    bool Succeeded,
    IReadOnlyList<FileSnapshot> Ready,
    IReadOnlySet<string> PresentPaths,
    int PendingCount);
