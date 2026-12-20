using FileBench.Core.Collections;

namespace FileBench.Core.Files;

/// <summary>Slice 1 storage; SQLite replaces it in the next slice. Thread safe.</summary>
public sealed class InMemoryFileCatalog(TimeProvider? timeProvider = null) : IFileCatalog
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly List<FileRecord> _files = [];
    private readonly List<Collection> _collections = [];
    private readonly HashSet<CollectionLink> _links = [];

    // Which record held an identity last. A backup save leaves two records with one identity.
    private readonly Dictionary<FileIdentity, Guid> _lastHolder = [];

    public event EventHandler<CatalogChanges>? Changed;

    public IReadOnlyList<FileRecord> Files
    {
        get { lock (_gate) { return _files.ToArray(); } }
    }

    public IReadOnlyList<Collection> Collections
    {
        get { lock (_gate) { return _collections.ToArray(); } }
    }

    public FileRecord? Find(Guid fileId)
    {
        lock (_gate) { return _files.Find(f => f.Id == fileId); }
    }

    public CatalogChanges Reconcile(ScanResult scan)
    {
        var added = new List<FileRecord>();
        var updated = new List<FileRecord>();
        var missing = new List<FileRecord>();

        if (!scan.Succeeded)
        {
            return new CatalogChanges(added, updated, missing);
        }

        lock (_gate)
        {
            var claimed = new HashSet<Guid>();
            var unmatched = new List<FileSnapshot>();

            // Several paths with one identity are hard links of one file: list it once,
            // preferring the path that is already known.
            var ready = scan.Ready
                .GroupBy(s => s.Identity is { } id ? (object)id : s.Path.ToUpperInvariant())
                .Select(g => g.FirstOrDefault(s => FindByIdentityAt(s) is not null) ?? g.First())
                .ToList();

            // 1. Identity match: the record follows its file, even if a new file now has the old name.
            // Exact identity and path first, so it cannot be taken by another record.
            foreach (var snapshot in ready.OrderBy(r => FindByIdentityAt(r) is null))
            {
                var match = snapshot.Identity is null
                    ? null
                    : FindByIdentityAt(snapshot)
                        ?? _files
                            .Where(f => !claimed.Contains(f.Id) && f.Snapshot.Identity == snapshot.Identity
                                && !IsSaveBackup(f, snapshot, scan))
                            // The record may already be missing while its new name waits to be stable.
                            .OrderBy(f => f.IsMissing)
                            .ThenByDescending(f => _lastHolder.GetValueOrDefault(snapshot.Identity.Value) == f.Id)
                            .FirstOrDefault();
                if (match is null || !claimed.Add(match.Id))
                {
                    unmatched.Add(snapshot);
                    continue;
                }

                Apply(match, snapshot, updated);
            }

            // 2. Same path (identity unavailable, or a different file now sits there), or same content
            // elsewhere when there is no identity.
            foreach (var snapshot in unmatched)
            {
                var match = _files
                    .Where(f => !claimed.Contains(f.Id)
                        && SamePath(f.Path, snapshot.Path)
                        && (f.Snapshot.Identity is null
                            || !ready.Any(r => r.Identity == f.Snapshot.Identity && !IsSaveBackup(f, r, scan)))
                        && CanContinueAtSamePath(f, snapshot))
                    .OrderBy(f => f.IsMissing)
                    .FirstOrDefault();

                if (match is null && snapshot.Sha256 is not null)
                {
                    var candidates = _files.Where(f => !claimed.Contains(f.Id)
                        && (f.Snapshot.Identity is null || snapshot.Identity is null)
                        && !scan.PresentPaths.Contains(f.Path)
                        && f.Snapshot.Size == snapshot.Size
                        && f.Snapshot.Sha256 == snapshot.Sha256).Take(2).ToList();
                    match = candidates.Count == 1 ? candidates[0] : null;
                }

                if (match is null)
                {
                    var record = new FileRecord(
                        Guid.NewGuid(), snapshot, FileDisposition.Inbox, false, _time.GetUtcNow().UtcDateTime);
                    _files.Add(record);
                    Remember(record);
                    claimed.Add(record.Id);
                    added.Add(record);
                }
                else
                {
                    claimed.Add(match.Id);
                    Apply(match, snapshot, updated);
                }
            }

            // 3. Records of this folder that are gone, or whose path now holds a different file.
            var takenPaths = ready.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var record in _files.ToList())
            {
                if (record.IsMissing
                    || claimed.Contains(record.Id)
                    || !SamePath(Path.GetDirectoryName(record.Path) ?? "", scan.Folder)
                    || (scan.PresentPaths.Contains(record.Path) && !takenPaths.Contains(record.Path)))
                {
                    continue;
                }

                var gone = record with { IsMissing = true };
                Replace(gone);
                missing.Add(gone);
            }
        }

        var changes = new CatalogChanges(added, updated, missing);
        if (!changes.IsEmpty)
        {
            Changed?.Invoke(this, changes);
        }

        return changes;
    }

    public void AddCollection(Collection collection)
    {
        lock (_gate)
        {
            if (_collections.All(c => c.Id != collection.Id))
            {
                _collections.Add(collection);
            }
        }
    }

    public bool Link(Guid fileId, Guid collectionId)
    {
        FileRecord record;
        lock (_gate)
        {
            record = Require(fileId);
            if (_collections.All(c => c.Id != collectionId))
            {
                throw new KeyNotFoundException(collectionId.ToString());
            }

            if (!_links.Add(new CollectionLink(fileId, collectionId)))
            {
                return false;
            }
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
        return true;
    }

    public bool Unlink(Guid fileId, Guid collectionId)
    {
        FileRecord record;
        lock (_gate)
        {
            if (!_links.Remove(new CollectionLink(fileId, collectionId)))
            {
                return false;
            }

            record = Require(fileId);
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
        return true;
    }

    public IReadOnlyList<Collection> CollectionsOf(Guid fileId)
    {
        lock (_gate)
        {
            return _collections.Where(c => _links.Contains(new CollectionLink(fileId, c.Id))).ToArray();
        }
    }

    public void SetDisposition(Guid fileId, FileDisposition disposition)
    {
        FileRecord record;
        lock (_gate)
        {
            record = Require(fileId) with { Disposition = disposition };
            Replace(record);
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
    }

    /// <summary>
    /// A different file now sits at a known path (editors often save this way). The record is reused only
    /// if no user choice could end up on unrelated content.
    /// </summary>
    private bool CanContinueAtSamePath(FileRecord record, FileSnapshot snapshot) =>
        (snapshot.Sha256 is not null && record.Snapshot.Sha256 == snapshot.Sha256)
        || (record.Disposition == FileDisposition.Inbox && !_links.Any(l => l.FileId == record.Id));

    private FileRecord? FindByIdentityAt(FileSnapshot snapshot) => snapshot.Identity is null
        ? null
        : _files
            .Where(f => f.Snapshot.Identity == snapshot.Identity && SamePath(f.Path, snapshot.Path))
            .OrderBy(f => f.IsMissing)
            .FirstOrDefault();

    private static readonly string[] BackupSuffixes = [".bak", ".old", ".orig", "~"];

    /// <summary>
    /// "Save and keep a backup": the old file got a backup name and another file took its name.
    /// The record must not follow the backup.
    /// </summary>
    private static bool IsSaveBackup(FileRecord record, FileSnapshot snapshot, ScanResult scan) =>
        scan.PresentPaths.Contains(record.Path)
        && BackupSuffixes.Any(suffix => SamePath(snapshot.Path, record.Path + suffix)
            || (suffix != "~" && SamePath(snapshot.Path, Path.ChangeExtension(record.Path, suffix))));

    private void Apply(FileRecord record, FileSnapshot snapshot, List<FileRecord> updated)
    {
        if (record.Snapshot == snapshot && !record.IsMissing)
        {
            return;
        }

        var next = record with { Snapshot = snapshot, IsMissing = false };
        Replace(next);
        Remember(next);
        updated.Add(next);
    }

    private void Remember(FileRecord record)
    {
        if (record.Snapshot.Identity is { } identity)
        {
            _lastHolder[identity] = record.Id;
        }
    }

    private FileRecord Require(Guid fileId) =>
        _files.Find(f => f.Id == fileId) ?? throw new KeyNotFoundException(fileId.ToString());

    private void Replace(FileRecord record) => _files[_files.FindIndex(f => f.Id == record.Id)] = record;

    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
