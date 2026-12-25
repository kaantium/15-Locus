using FileBench.Core.Collections;

namespace FileBench.Core.Files;

/// <summary>
/// The catalog rules, kept in memory and, when a store is given, saved after every change. Thread safe.
/// </summary>
public sealed partial class InMemoryFileCatalog(TimeProvider? timeProvider = null, IFileIdentityProbe? identityProbe = null)
    : IFileCatalog, IMoveRecorder
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    // Null: no check can be made, so automatic transfer never happens (every case asks).
    private readonly IFileIdentityProbe? _identityProbe = identityProbe;
    private readonly Lock _gate = new();
    private readonly List<FileRecord> _files = [];
    private readonly List<Collection> _collections = [];
    private readonly HashSet<CollectionLink> _links = [];

    // Which record held an identity last. A backup save leaves two records with one identity.
    private readonly Dictionary<FileIdentity, Guid> _lastHolder = [];

    // Paths we moved a file away from: a scan taken before the move must not put the record back.
    private readonly HashSet<(FileIdentity?, string)> _vacated = [];

    private readonly ICatalogStore? _store;

    /// <summary>
    /// Restores what the store holds. A store that cannot be read is never written to; the catalog then
    /// works for this run only and <see cref="StoreError"/> says why.
    /// </summary>
    public InMemoryFileCatalog(ICatalogStore store, TimeProvider? timeProvider = null, IFileIdentityProbe? identityProbe = null)
        : this(timeProvider, identityProbe)
    {
        try
        {
            var state = store.Load();
            _files.AddRange(state.Files);
            _collections.AddRange(state.Collections);
            _links.UnionWith(state.Links);
            foreach (var holder in state.Holders)
            {
                _lastHolder[holder.Identity] = holder.FileId;
            }

            _versions.AddRange(state.Versions);
            _autoFolders.UnionWith(state.AutoFolders);
            _autoCollections.UnionWith(state.AutoCollections);
            _store = store;
        }
        catch (StoreException e)
        {
            StoreError = e.Error;
        }
    }

    /// <summary>Set while changes are not being saved; null otherwise.</summary>
    public StoreError? StoreError { get; private set; }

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

        var modified = new List<ModifiedCandidate>();
        lock (_gate)
        {
            var before = _files.ToDictionary(f => f.Id);
            var claimed = new HashSet<Guid>();
            var unmatched = new List<FileSnapshot>();

            // Several paths with one identity are hard links of one file: list it once,
            // preferring the path that is already known.
            var ready = scan.Ready
                .Where(s => !_vacated.Remove(Vacated(s.Identity, s.Path)))
                .GroupBy(s => s.Identity is { } id ? (object)id : s.Path.ToUpperInvariant())
                .Select(g => g.FirstOrDefault(s => FindByIdentityAt(s) is not null) ?? g.First())
                .ToList();

            // Once a scan no longer lists a vacated path, a file appearing there again is real.
            var listed = scan.PresentPaths.Select(p => p.ToUpperInvariant()).ToHashSet();
            _vacated.RemoveWhere(v => SamePath(Path.GetDirectoryName(v.Item2) ?? "", scan.Folder)
                && !listed.Contains(v.Item2));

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

            foreach (var id in claimed)
            {
                _seen.Add(id);
            }

            modified = FindVersions(scan, before, added, updated, missing);
            if (added.Count + updated.Count + missing.Count + modified.Count > 0)
            {
                Save();
            }
        }

        var changes = new CatalogChanges(added, updated, missing) { Modified = modified };
        if (!changes.IsEmpty)
        {
            Changed?.Invoke(this, changes);
        }

        return changes;
    }

    public void RecordMove(Guid fileId, string fromPath, FileSnapshot at, bool filed)
    {
        FileRecord record;
        lock (_gate)
        {
            _vacated.Remove(Vacated(at.Identity, at.Path));
            _vacated.Add(Vacated(at.Identity, fromPath));
            if (_files.Find(f => f.Id == fileId) is not { } known)
            {
                return;
            }

            record = known with { Snapshot = at, IsMissing = false, IsFiled = filed };
            Replace(record);
            Remember(record);
            Save();
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
    }

    private static (FileIdentity?, string) Vacated(FileIdentity? identity, string path) =>
        (identity, path.ToUpperInvariant());

    public void AddCollection(Collection collection)
    {
        lock (_gate)
        {
            // The same id again is the same collection, possibly renamed.
            var index = _collections.FindIndex(c => c.Id == collection.Id);
            if (index < 0)
            {
                _collections.Add(collection);
            }
            else
            {
                _collections[index] = collection;
            }

            Save();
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

            Save();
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
            Save();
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
            Save();
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
    }

    /// <summary>
    /// A different file now sits at a known path (editors often save this way). The record is reused only
    /// if no user choice could end up on unrelated content.
    /// </summary>
    private bool CanContinueAtSamePath(FileRecord record, FileSnapshot snapshot) =>
        (snapshot.Sha256 is not null && record.Snapshot.Sha256 == snapshot.Sha256)
        || (record.Disposition == FileDisposition.Inbox && !record.IsFiled && record.Note.Length == 0
            && !_links.Any(l => l.FileId == record.Id));

    private FileRecord? FindByIdentityAt(FileSnapshot snapshot) => snapshot.Identity is null
        ? null
        : _files
            .Where(f => f.Snapshot.Identity == snapshot.Identity && SamePath(f.Path, snapshot.Path))
            .OrderBy(f => f.IsMissing)
            .FirstOrDefault();

    private static readonly string[] BackupEndings = [".bak", ".old", ".orig", ".backup", ".bkp", ".wbk", ".sav", "~"];

    private static bool LooksLikeBackup(string name) =>
        BackupEndings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
        || name.StartsWith("Backup of ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// "Save and keep a backup": the old file got a backup name and another file takes its name, at once
    /// or a moment later. The record must not follow the backup. While the old name is still free that
    /// matters only if the user chose something for the record; then it stays and is shown as missing.
    /// </summary>
    private bool IsSaveBackup(FileRecord record, FileSnapshot snapshot, ScanResult scan)
    {
        var name = Path.GetFileName(snapshot.Path);
        return LooksLikeBackup(name)
            && !LooksLikeBackup(record.Name)
            && name.Contains(Path.GetFileNameWithoutExtension(record.Name), StringComparison.OrdinalIgnoreCase)
            && SamePath(Path.GetDirectoryName(snapshot.Path) ?? "", Path.GetDirectoryName(record.Path) ?? "")
            && (scan.PresentPaths.Contains(record.Path)
                || record.Disposition != FileDisposition.Inbox
                || _links.Any(l => l.FileId == record.Id));
    }

    private void Apply(FileRecord record, FileSnapshot snapshot, List<FileRecord> updated)
    {
        if (record.Snapshot == snapshot && !record.IsMissing)
        {
            return;
        }

        // Renamed where it was filed: still filed. Found in another folder: waiting again.
        var next = record with
        {
            Snapshot = snapshot,
            IsMissing = false,
            IsFiled = record.IsFiled
                && SamePath(Path.GetDirectoryName(record.Path) ?? "", Path.GetDirectoryName(snapshot.Path) ?? ""),
        };
        Replace(next);
        Remember(next);
        updated.Add(next);
    }

    // Called under the lock, so saves happen in the order of the changes.
    private void Save()
    {
        if (_store is null)
        {
            return;
        }

        try
        {
            _store.Save(new CatalogState(
                _files.ToArray(), _collections.ToArray(), _links.ToArray(),
                _lastHolder.Select(h => new IdentityHolder(h.Key, h.Value)).ToArray())
            {
                Versions = _versions.ToArray(),
                AutoFolders = _autoFolders.ToArray(),
                AutoCollections = _autoCollections.ToArray(),
            });
            StoreError = null;
        }
        catch (StoreException e)
        {
            // The next save writes everything that differs, so nothing is lost by going on.
            StoreError = e.Error;
        }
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
