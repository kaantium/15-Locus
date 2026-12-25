using FileBench.Core.Collections;

namespace FileBench.Core.Files;

public sealed record CatalogChanges(
    IReadOnlyList<FileRecord> Added,
    IReadOnlyList<FileRecord> Updated,
    IReadOnlyList<FileRecord> Missing)
{
    /// <summary>Possible new versions found by this scan, including ones transferred automatically.</summary>
    public IReadOnlyList<ModifiedCandidate> Modified { get; init; } = [];

    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Missing.Count == 0 && Modified.Count == 0;
}

public interface IFileCatalog
{
    /// <summary>Raised on the thread that made the change; the UI has to marshal.</summary>
    event EventHandler<CatalogChanges>? Changed;

    IReadOnlyList<FileRecord> Files { get; }

    IReadOnlyList<Collection> Collections { get; }

    FileRecord? Find(Guid fileId);

    CatalogChanges Reconcile(ScanResult scan);

    void AddCollection(Collection collection);

    /// <summary>Returns false if the link already exists. Throws for an unknown file or collection.</summary>
    bool Link(Guid fileId, Guid collectionId);

    bool Unlink(Guid fileId, Guid collectionId);

    IReadOnlyList<Collection> CollectionsOf(Guid fileId);

    /// <summary>Hold, ignore or return to the inbox. The file on disk is not touched.</summary>
    void SetDisposition(Guid fileId, FileDisposition disposition);

    /// <summary>Open questions, and answered ones that can be undone.</summary>
    IReadOnlyList<ModifiedCandidate> Candidates { get; }

    /// <summary>Moves the links (and a hold) to the new record. False if there is nothing to answer.</summary>
    bool AcceptCandidate(Guid candidateId);

    /// <summary>"Ask later": stays open, marked deferred until the next start.</summary>
    bool DeferCandidate(Guid candidateId);

    /// <summary>Keeps everything on the old record and does not ask again.</summary>
    bool RejectCandidate(Guid candidateId);

    /// <summary>Takes an accept, reject or automatic transfer back; the question is open again.</summary>
    bool UndoCandidate(Guid candidateId);

    /// <summary>
    /// Off by default. Links are transferred without asking only to a file with the same name in the
    /// same folder, and only when nothing is doubtful.
    /// </summary>
    void SetFolderAutoTransfer(string folder, bool enabled);

    /// <summary>Applies when every collection of the old record has it on.</summary>
    void SetCollectionAutoTransfer(Guid collectionId, bool enabled);

    bool IsFolderAutoTransfer(string folder);

    bool IsCollectionAutoTransfer(Guid collectionId);

    /// <summary>Kept only by the application. False, and nothing saved, when over 500 characters.</summary>
    bool SetNote(Guid fileId, string note);

    /// <summary>
    /// Name and note. Every word of the query must occur, also as part of a word. İ, I, ı and i are
    /// equal; ş, ç, ğ, ö and ü are letters of their own.
    /// </summary>
    IReadOnlyList<SearchHit> Search(string query);
}
