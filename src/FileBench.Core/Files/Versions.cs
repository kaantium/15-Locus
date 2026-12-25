using FileBench.Core.Collections;

namespace FileBench.Core.Files;

public enum CandidateState
{
    /// <summary>Waiting for the user's answer.</summary>
    Pending,
    Transferred,
    Rejected,
}

/// <summary>"Is this the new version of that file?"</summary>
/// <param name="Old">The record with the user's links or hold.</param>
/// <param name="New">The record now at the name the old one had.</param>
/// <param name="Automatic">Transferred by the setting, without asking.</param>
public sealed record ModifiedCandidate(
    Guid Id, FileRecord Old, FileRecord New, CandidateState State, bool Automatic)
{
    /// <summary>"Ask later": still open, not to be shown again until the next start.</summary>
    public bool Deferred { get; init; }

    /// <summary>Which setting allowed an automatic transfer; null otherwise.</summary>
    public TransferScope? Scope { get; init; }
}

/// <summary>Either the folder, or else the collections, whose setting is on.</summary>
public sealed record TransferScope(string? Folder, IReadOnlyList<Collection> Collections);

/// <summary>Stored form of a candidate, with what a transfer changed so it can be taken back.</summary>
public sealed record VersionRecord(
    Guid Id, Guid OldFileId, Guid NewFileId, CandidateState State, bool Automatic, DateTime FoundUtc)
{
    /// <summary>Collections taken from the old record.</summary>
    public IReadOnlyList<Guid> Removed { get; init; } = [];

    /// <summary>Collections the new record did not have before.</summary>
    public IReadOnlyList<Guid> Added { get; init; } = [];

    public bool HeldCarried { get; init; }

    /// <summary>Set when the folder setting allowed the automatic transfer.</summary>
    public string? ScopeFolder { get; init; }
}

/// <summary>Where a file stands, the first that applies from the top.</summary>
public enum FileState
{
    Missing,
    Moved,
    Ignored,
    Held,
    InProject,
    Waiting,
}

/// <summary>A part of a text, in UTF-16 positions of the text as it is shown.</summary>
public readonly record struct TextSpan(int Start, int Length);

/// <summary>Every word of the query occurs in the name or the note.</summary>
public sealed record SearchHit(
    FileRecord File, FileState State, IReadOnlyList<TextSpan> NameSpans, IReadOnlyList<TextSpan> NoteSpans);
