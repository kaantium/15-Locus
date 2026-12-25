using FileBench.Core.Collections;

namespace FileBench.Core.Files;

public sealed partial class InMemoryFileCatalog
{
    private readonly List<VersionRecord> _versions = [];
    private readonly HashSet<string> _autoFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _autoCollections = [];

    // Only what was seen during this run can be taken over automatically.
    private readonly HashSet<Guid> _seen = [];

    // "Ask later" holds until the next start, so it is not stored.
    private readonly HashSet<Guid> _deferred = [];

    public const int MaxNoteLength = 500;

    public IReadOnlyList<ModifiedCandidate> Candidates
    {
        get
        {
            lock (_gate)
            {
                return _versions.Where(v => v.State != CandidateState.Pending || StillAsks(v))
                    .Select(Describe).ToArray();
            }
        }
    }

    public bool AcceptCandidate(Guid candidateId)
    {
        CatalogChanges changes;
        lock (_gate)
        {
            var index = _versions.FindIndex(v => v.Id == candidateId);
            if (index < 0 || _versions[index].State != CandidateState.Pending || !StillAsks(_versions[index]))
            {
                return false;
            }

            _versions[index] = Transfer(_versions[index], carryHold: true);
            changes = Touched(_versions[index]);
            Save();
        }

        Changed?.Invoke(this, changes);
        return true;
    }

    public bool DeferCandidate(Guid candidateId)
    {
        CatalogChanges changes;
        lock (_gate)
        {
            if (_versions.Find(v => v.Id == candidateId) is not { State: CandidateState.Pending } version
                || !_deferred.Add(candidateId))
            {
                return false;
            }

            changes = Touched(version);
        }

        Changed?.Invoke(this, changes);
        return true;
    }

    public bool RejectCandidate(Guid candidateId)
    {
        CatalogChanges changes;
        lock (_gate)
        {
            var index = _versions.FindIndex(v => v.Id == candidateId);
            if (index < 0 || _versions[index].State != CandidateState.Pending)
            {
                return false;
            }

            _versions[index] = _versions[index] with { State = CandidateState.Rejected };
            changes = Touched(_versions[index]);
            Save();
        }

        Changed?.Invoke(this, changes);
        return true;
    }

    public bool UndoCandidate(Guid candidateId)
    {
        CatalogChanges changes;
        lock (_gate)
        {
            var index = _versions.FindIndex(v => v.Id == candidateId);
            if (index < 0 || _versions[index].State == CandidateState.Pending)
            {
                return false;
            }

            var version = _versions[index];

            // A later transfer took these links further; that one has to be undone first.
            if (version.State == CandidateState.Transferred
                && _versions.Any(v => v.State == CandidateState.Transferred && v.OldFileId == version.NewFileId))
            {
                return false;
            }

            foreach (var collection in version.Added)
            {
                // Another accepted answer may stand for the same link; then it stays and is that one's.
                var other = _versions.FindIndex(v => v.Id != version.Id && v.State == CandidateState.Transferred
                    && v.NewFileId == version.NewFileId && v.Removed.Contains(collection));
                if (other < 0)
                {
                    _links.Remove(new CollectionLink(version.NewFileId, collection));
                }
                else
                {
                    _versions[other] = _versions[other] with { Added = [.. _versions[other].Added, collection] };
                }
            }

            foreach (var collection in version.Removed)
            {
                _links.Add(new CollectionLink(version.OldFileId, collection));
            }

            if (version.HeldCarried && Require(version.NewFileId) is { Disposition: FileDisposition.Held } held)
            {
                Replace(held with { Disposition = FileDisposition.Inbox });
            }

            _versions[index] = version with
            {
                State = CandidateState.Pending, Automatic = false, Removed = [], Added = [], HeldCarried = false,
                ScopeFolder = null,
            };
            changes = Touched(version);
            Save();
        }

        Changed?.Invoke(this, changes);
        return true;
    }

    public void SetFolderAutoTransfer(string folder, bool enabled)
    {
        lock (_gate)
        {
            _ = enabled ? _autoFolders.Add(Folder(folder)) : _autoFolders.Remove(Folder(folder));
            Save();
        }
    }

    public void SetCollectionAutoTransfer(Guid collectionId, bool enabled)
    {
        lock (_gate)
        {
            _ = enabled ? _autoCollections.Add(collectionId) : _autoCollections.Remove(collectionId);
            Save();
        }
    }

    public bool IsFolderAutoTransfer(string folder)
    {
        lock (_gate) { return _autoFolders.Contains(Folder(folder)); }
    }

    public bool IsCollectionAutoTransfer(Guid collectionId)
    {
        lock (_gate) { return _autoCollections.Contains(collectionId); }
    }

    public bool SetNote(Guid fileId, string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (note.Trim().Length > MaxNoteLength)
        {
            return false;
        }

        FileRecord record;
        lock (_gate)
        {
            record = Require(fileId) with { Note = note.Trim() };
            Replace(record);
            Save();
        }

        Changed?.Invoke(this, new CatalogChanges([], [record], []));
        return true;
    }

    public IReadOnlyList<SearchHit> Search(string query)
    {
        var words = SearchText.Words(query ?? "");
        if (words.Length == 0)
        {
            return [];
        }

        var hits = new List<SearchHit>();
        lock (_gate)
        {
            foreach (var file in _files)
            {
                var name = new SearchText(file.Name);
                var note = new SearchText(file.Note);
                if (words.All(w => name.Contains(w) || note.Contains(w)))
                {
                    hits.Add(new SearchHit(file, State(file), name.Spans(words), note.Spans(words)));
                }
            }
        }

        return hits.OrderByDescending(h => h.NameSpans.Count > 0).ThenByDescending(h => h.File.FirstSeenUtc)
            .ToArray();
    }

    private FileState State(FileRecord file) =>
        file.IsMissing ? FileState.Missing
        : file.IsFiled ? FileState.Moved
        : file.Disposition == FileDisposition.Ignored ? FileState.Ignored
        : file.Disposition == FileDisposition.Held ? FileState.Held
        : _links.Any(l => l.FileId == file.Id) ? FileState.InProject
        : FileState.Waiting;

    /// <summary>
    /// Called under the lock after a scan. A file arriving at the name of a record with links or a hold,
    /// which is gone from there, may be its new version.
    /// </summary>
    private List<ModifiedCandidate> FindVersions(
        ScanResult scan, Dictionary<Guid, FileRecord> before, List<FileRecord> added,
        List<FileRecord> updated, List<FileRecord> missing)
    {
        var found = new List<ModifiedCandidate>();
        var arrivals = added
            .Concat(updated.Where(u => before.TryGetValue(u.Id, out var was) && !SamePath(was.Path, u.Path)))
            .ToList();

        foreach (var arrival in arrivals)
        {
            var olds = _files
                .Where(o => o.Id != arrival.Id && HasChoices(o)
                    && ((o.IsMissing && SamePath(o.Path, arrival.Path))
                        || (before.TryGetValue(o.Id, out var was) && !was.IsMissing
                            && SamePath(was.Path, arrival.Path) && !SamePath(o.Path, arrival.Path))))
                .ToList();

            foreach (var old in olds)
            {
                if (_versions.Any(v => v.OldFileId == old.Id && v.NewFileId == arrival.Id))
                {
                    continue;
                }

                var version = new VersionRecord(
                    Guid.NewGuid(), old.Id, arrival.Id, CandidateState.Pending, false, _time.GetUtcNow().UtcDateTime);
                var links = _links.Where(l => l.FileId == old.Id).Select(l => l.CollectionId).ToList();

                // Automatic transfer only for a same-path replacement inside the watched folder: the old record
                // and the newcomer are in the same folder and name, and the old one vanished in this very scan.
                // An earlier vanish means the old file may have moved to an unwatched place meanwhile, so it asks.
                // Any other doubt also asks: two possible predecessors, a file still being written, or choices
                // already made on the newcomer, or a hold on the old record (a held record always asks).
                if (olds.Count == 1
                    && added.Contains(arrival)
                    && old.Disposition != FileDisposition.Held
                    && old.IsMissing
                    && missing.Any(m => m.Id == old.Id)
                    && _seen.Contains(old.Id)
                    && SamePath(old.Path, arrival.Path)
                    && SamePath(Path.GetDirectoryName(old.Path) ?? "", scan.Folder)
                    && scan.PendingCount == 0
                    && !HasChoices(arrival)
                    && links.Count > 0
                    && OldIdentityIsGone(old))
                {
                    var folder = Folder(scan.Folder);
                    var byFolder = _autoFolders.Contains(folder);
                    if (byFolder || links.All(_autoCollections.Contains))
                    {
                        version = Transfer(version, carryHold: false) with
                        {
                            Automatic = true, ScopeFolder = byFolder ? folder : null,
                        };
                    }
                }

                _versions.Add(version);
                found.Add(Describe(version));
            }
        }

        return found;
    }

    /// <summary>
    /// True only when the disk confirms the old file's identity is gone. No probe, no identity, a null answer
    /// or an exception all mean false: the candidate then asks.
    /// </summary>
    private bool OldIdentityIsGone(FileRecord old)
    {
        if (_identityProbe is null || old.Snapshot.Identity is not { } identity)
        {
            return false;
        }

        try
        {
            return _identityProbe.IsPresent(identity) == false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private VersionRecord Transfer(VersionRecord version, bool carryHold)
    {
        var removed = _links.Where(l => l.FileId == version.OldFileId).Select(l => l.CollectionId).ToArray();
        var added = removed.Where(c => _links.Add(new CollectionLink(version.NewFileId, c))).ToArray();
        foreach (var collection in removed)
        {
            _links.Remove(new CollectionLink(version.OldFileId, collection));
        }

        var held = carryHold
            && Require(version.OldFileId).Disposition == FileDisposition.Held
            && Require(version.NewFileId).Disposition == FileDisposition.Inbox;
        if (held)
        {
            Replace(Require(version.NewFileId) with { Disposition = FileDisposition.Held });
        }

        return version with
        {
            State = CandidateState.Transferred, Removed = removed, Added = added, HeldCarried = held,
        };
    }

    private bool StillAsks(VersionRecord version)
    {
        var old = Require(version.OldFileId);
        var next = Require(version.NewFileId);
        return !next.IsMissing && HasChoices(old) && (old.IsMissing || !SamePath(old.Path, next.Path));
    }

    // A note counts as a choice: a record holding one is offered as a question, never silently continued.
    private bool HasChoices(FileRecord record) =>
        record.Disposition == FileDisposition.Held
        || record.Note.Length > 0
        || _links.Any(l => l.FileId == record.Id);

    private ModifiedCandidate Describe(VersionRecord version) => new(
        version.Id, Require(version.OldFileId), Require(version.NewFileId), version.State, version.Automatic)
    {
        Deferred = version.State == CandidateState.Pending && _deferred.Contains(version.Id),
        Scope = !version.Automatic ? null : new TransferScope(
            version.ScopeFolder,
            version.ScopeFolder is null
                ? _collections.Where(c => version.Removed.Contains(c.Id)).ToArray()
                : []),
    };

    private CatalogChanges Touched(VersionRecord version) =>
        new([], [Require(version.OldFileId), Require(version.NewFileId)], []);

    private static string Folder(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
