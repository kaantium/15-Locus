using System.Security;
using FileBench.Core.Files;

namespace FileBench.Windows.Index;

/// <summary>One pass over the top level of one folder. Keeps state between passes; not thread safe.</summary>
public sealed class FolderScanner(string folder, IFileProbe probe, CopyStabilityTracker tracker)
{
    private static readonly HashSet<string> TemporaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tmp", ".temp", ".crdownload", ".part", ".partial", ".download", ".opdownload",
    };

    private readonly Dictionary<string, FileSnapshot> _read = new(StringComparer.OrdinalIgnoreCase);

    public string Folder { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    public ScanResult Scan(CancellationToken cancellationToken = default)
    {
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ready = new List<FileSnapshot>();
        var pending = 0;
        List<FileInfo> files;
        try
        {
            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
            files = new DirectoryInfo(Folder).EnumerateFiles("*", options).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new ScanResult(Folder, false, ready, present, 0);
        }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (IsExcluded(file))
                {
                    continue;
                }

                present.Add(file.FullName);
                if (!tracker.Observe(file.FullName, file.Length, file.LastWriteTimeUtc)
                    || !TryRead(file.FullName, ready, cancellationToken))
                {
                    pending++;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Vanished or became unreadable during the pass; the next pass settles it.
                present.Add(file.FullName);
                pending++;
            }
        }

        tracker.Retain(present);
        foreach (var path in _read.Keys.Where(p => !present.Contains(p)).ToList())
        {
            _read.Remove(path);
        }

        return new ScanResult(Folder, true, ready, present, pending);
    }

    private bool TryRead(string path, List<FileSnapshot> ready, CancellationToken cancellationToken)
    {
        // Cheap check first; hash again only when something differs.
        var light = probe.Probe(path, computeHash: false, cancellationToken);
        if (light.Status != ProbeStatus.Ok || light.Snapshot is null)
        {
            return false;
        }

        if (_read.TryGetValue(path, out var known)
            && known.Identity == light.Snapshot.Identity
            && known.Size == light.Snapshot.Size
            && known.LastWriteUtc == light.Snapshot.LastWriteUtc)
        {
            ready.Add(known with { Path = path });
            return true;
        }

        var full = probe.Probe(path, computeHash: true, cancellationToken);
        if (full.Status != ProbeStatus.Ok || full.Snapshot is null)
        {
            return false;
        }

        _read[path] = full.Snapshot;
        ready.Add(full.Snapshot);
        return true;
    }

    private static bool IsExcluded(FileInfo file) =>
        (file.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Temporary)) != 0
        || file.LinkTarget is not null
        || file.Name.StartsWith("~$", StringComparison.Ordinal)
        || TemporaryExtensions.Contains(file.Extension);
}
