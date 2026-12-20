using FileBench.Core.Files;
using FileBench.Core.Planning;

namespace FileBench.Core.Operations;

/// <summary>Why one row ended the way it did. The interface turns these into sentences.</summary>
public enum OperationCode
{
    Done,

    /// <summary>This plan was already used; show a new plan.</summary>
    AlreadyExecuted,

    /// <summary>The check before moving failed; see the issues of the result.</summary>
    PlanChanged,

    /// <summary>The journal could not be written, so nothing was moved.</summary>
    JournalUnavailable,
    UndoNotAvailable,

    SourceMissing,
    SourceInUse,

    /// <summary>Another file, or other content, is at the source path.</summary>
    SourceChanged,

    /// <summary>The user may not read, move or add this file.</summary>
    NotAllowed,
    TargetExists,
    TargetFolderMissing,
    TargetFolderChanged,
    DifferentVolume,
    MoveFailed,

    /// <summary>It is not known whether the file moved. It is left for review.</summary>
    OutcomeUnknown,

    /// <summary>The application closed before the move happened.</summary>
    Interrupted,
}

public enum RowOutcome
{
    Completed,
    Skipped,
    Failed,
}

/// <param name="OperationId">Journal entry; null when nothing was attempted.</param>
/// <param name="JournalIncomplete">The result could not be written; the next start settles the entry.</param>
public sealed record MoveResult(
    RowOutcome Outcome,
    OperationCode Code,
    IReadOnlyList<PlanIssue> Issues,
    Guid? OperationId = null,
    bool JournalIncomplete = false);

public enum UndoRefusal
{
    UnknownOperation,

    /// <summary>Nothing was moved, or the entry is itself an undo.</summary>
    NotUndoable,
    AlreadyUndone,
    NeedsReview,
    JournalUnavailable,
}

/// <summary>
/// Either a plan to show and approve, or why there is none. A blocked plan carries the reasons, such as
/// <see cref="PlanIssueCode.TargetExists"/> (the old path is taken) or <see cref="PlanIssueCode.SourceChanged"/>.
/// </summary>
public sealed record UndoPlanResult(MovePlan? Plan, UndoRefusal? Refusal);

public enum JournalState
{
    /// <summary>Intent written, no result yet.</summary>
    Pending,
    Completed,
    NotMoved,
    NeedsReview,

    /// <summary>The user has seen a review entry.</summary>
    Dismissed,
}

/// <param name="Source">The file as it was before the move, at its old path.</param>
/// <param name="UndoesId">Set when this entry moves a file back.</param>
public sealed record JournalEntry(
    Guid Id,
    Guid FileId,
    Guid? UndoesId,
    FileSnapshot Source,
    string TargetPath,
    JournalState State,
    OperationCode Code,
    DateTime StartedUtc,
    DateTime? FinishedUtc)
{
    /// <summary>Where the old folder really led, links resolved. Undo must lead to the same place.</summary>
    public string? SourceFolderPath { get; init; }
}

public sealed record HistoryItem(JournalEntry Entry, bool IsUndone, bool CanUndo);

public sealed class JournalException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>Why, when the journal knows.</summary>
    public StoreError? Error { get; init; }
}

/// <summary>Durable log of moves. Never holds file content.</summary>
public interface IOperationJournal
{
    /// <summary>Latest state of every entry, oldest first. Throws <see cref="JournalException"/>.</summary>
    IReadOnlyList<JournalEntry> Entries { get; }

    /// <summary>Adds or replaces by id. Returns only once on disk. Throws <see cref="JournalException"/>.</summary>
    void Write(JournalEntry entry);
}

/// <summary>Only Operations can create one, after the intent is in the journal.</summary>
public sealed class MoveTicket
{
    internal MoveTicket(MovePlan plan) => Plan = plan;

    public MovePlan Plan { get; }
}

/// <param name="Moved">The file at its new path; set when <paramref name="Code"/> is Done.</param>
public sealed record FileMoveOutcome(OperationCode Code, FileSnapshot? Moved = null);

/// <summary>
/// Moves exactly the file of the plan on one disk, never replacing anything. Any code other than
/// <see cref="OperationCode.Done"/> means nothing moved. Implemented in the Windows project.
/// </summary>
public interface IFileMover
{
    FileMoveOutcome Move(MoveTicket ticket);
}

/// <summary>The only way to move user files. Calls block while files are read; use a background thread.</summary>
public interface IMoveExecutor
{
    MoveResult Execute(MoveApproval approval, CancellationToken cancellationToken = default);

    /// <summary>Plans moving a completed operation back. Nothing is moved until it is approved.</summary>
    UndoPlanResult PlanUndo(Guid operationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Call once at start. Settles entries without a certain result by looking at the disk; nothing is
    /// moved. Returns the entries that need review. Throws <see cref="JournalException"/>.
    /// </summary>
    IReadOnlyList<JournalEntry> RecoverInterrupted(CancellationToken cancellationToken = default);

    /// <summary>Newest first. Throws <see cref="JournalException"/>.</summary>
    IReadOnlyList<HistoryItem> History();

    /// <summary>Marks a review entry as seen. Throws <see cref="JournalException"/>.</summary>
    bool Dismiss(Guid operationId);
}
