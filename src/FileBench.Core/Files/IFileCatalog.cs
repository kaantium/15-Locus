using FileBench.Core.Collections;

namespace FileBench.Core.Files;

public sealed record CatalogChanges(
    IReadOnlyList<FileRecord> Added,
    IReadOnlyList<FileRecord> Updated,
    IReadOnlyList<FileRecord> Missing)
{
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Missing.Count == 0;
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
}
