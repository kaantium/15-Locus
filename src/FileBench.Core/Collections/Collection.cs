namespace FileBench.Core.Collections;

/// <summary>A collection is not a folder; linking never moves the file.</summary>
public sealed record Collection(Guid Id, string Name);

public sealed record CollectionLink(Guid FileId, Guid CollectionId);
