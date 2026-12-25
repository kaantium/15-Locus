using FileBench.Core.Collections;

namespace FileBench.Core.Files;

/// <summary>Why stored data cannot be used. The interface turns these into sentences.</summary>
public enum StoreError
{
    /// <summary>Another instance of the application holds it.</summary>
    InUse,

    /// <summary>Damaged, or not a database of this application. It is left as it is.</summary>
    Corrupt,

    /// <summary>Written by a newer version of the application. It is left as it is.</summary>
    NewerVersion,

    /// <summary>Cannot be opened or written: permissions, disk full and the like.</summary>
    Unavailable,
}

public sealed class StoreException(StoreError error, Exception? inner = null) : Exception(error.ToString(), inner)
{
    public StoreError Error { get; } = error;
}

/// <summary>Which record held a file identity last.</summary>
public sealed record IdentityHolder(FileIdentity Identity, Guid FileId);

/// <summary>Everything the catalog keeps between starts. Never holds file content.</summary>
public sealed record CatalogState(
    IReadOnlyList<FileRecord> Files,
    IReadOnlyList<Collection> Collections,
    IReadOnlyList<CollectionLink> Links,
    IReadOnlyList<IdentityHolder> Holders)
{
    public IReadOnlyList<VersionRecord> Versions { get; init; } = [];

    public IReadOnlyList<string> AutoFolders { get; init; } = [];

    public IReadOnlyList<Guid> AutoCollections { get; init; } = [];
}

public interface ICatalogStore
{
    /// <summary>Throws <see cref="StoreException"/>.</summary>
    CatalogState Load();

    /// <summary>Stores the whole state at once or not at all. Throws <see cref="StoreException"/>.</summary>
    void Save(CatalogState state);
}
