using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;

namespace FileBench.Operations;

/// <summary>Runs approved plans: re-check, write intent, move, write result. One at a time.</summary>
public sealed class MoveExecutor(
    IMovePlanner planner,
    IFileMover mover,
    IFileProbe probe,
    IOperationJournal journal,
    IMoveRecorder? recorder = null,
    TimeProvider? timeProvider = null) : IMoveExecutor
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Lock _gate = new();

    public MoveResult Execute(MoveApproval approval, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);
        var plan = approval.Plan;
        lock (_gate)
        {
            if (!plan.TryUse())
            {
                return Skipped(OperationCode.AlreadyExecuted);
            }

            if (plan.UndoesOperationId is { } undoes)
            {
                switch (Undoable(undoes, out _))
                {
                    case UndoRefusal.JournalUnavailable:
                        return Failed(OperationCode.JournalUnavailable);
                    case not null:
                        return Skipped(OperationCode.UndoNotAvailable);
                }
            }

            var check = planner.Revalidate(plan, cancellationToken);
            if (!check.CanProceed)
            {
                return new MoveResult(RowOutcome.Skipped, OperationCode.PlanChanged, check.Issues);
            }

            var entry = new JournalEntry(
                Guid.NewGuid(), plan.FileId, plan.UndoesOperationId, plan.Source!, plan.TargetPath,
                JournalState.Pending, OperationCode.Done, Now, null)
            {
                SourceFolderPath = probe.ProbeDirectory(Path.GetDirectoryName(plan.SourcePath)!).FinalPath,
            };
            if (!TryWrite(entry))
            {
                return Failed(OperationCode.JournalUnavailable);
            }

            FileMoveOutcome outcome;
            try
            {
                outcome = mover.Move(new MoveTicket(plan));
            }
            catch (Exception)
            {
                // Whatever it was, we cannot say where the file is.
                var written = TryWrite(Finished(entry, JournalState.NeedsReview, OperationCode.OutcomeUnknown));
                return new MoveResult(RowOutcome.Failed, OperationCode.OutcomeUnknown, [], entry.Id, !written);
            }

            var done = outcome.Code == OperationCode.Done;
            var saved = TryWrite(Finished(entry, done ? JournalState.Completed : JournalState.NotMoved, outcome.Code));
            if (done)
            {
                try
                {
                    recorder?.RecordMove(
                        plan.FileId, plan.SourcePath, outcome.Moved!, plan.UndoesOperationId is null);
                }
                catch (Exception)
                {
                    // A subscriber failed. The file has moved and the caller has to hear that.
                }
            }

            var row = done ? RowOutcome.Completed
                : outcome.Code is OperationCode.NotAllowed or OperationCode.MoveFailed ? RowOutcome.Failed
                : RowOutcome.Skipped;
            return new MoveResult(row, outcome.Code, [], entry.Id, !saved);
        }
    }

    public UndoPlanResult PlanUndo(Guid operationId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Undoable(operationId, out var entry) is { } refusal)
            {
                return new UndoPlanResult(null, refusal);
            }

            // The same checks as any move: old path free, file unchanged.
            var moved = new FileRecord(
                entry!.FileId, entry.Source with { Path = entry.TargetPath }, FileDisposition.Inbox, false, default);
            var plan = planner.CreatePlan(moved, Path.GetDirectoryName(entry.Source.Path)!, cancellationToken);
            plan.UndoesOperationId = operationId;

            // A link put where the old folder was would send the file somewhere else.
            if (entry.SourceFolderPath is { } was
                && probe.ProbeDirectory(Path.GetDirectoryName(entry.Source.Path)!).FinalPath is { } now
                && !string.Equals(was, now, StringComparison.OrdinalIgnoreCase))
            {
                plan.Issues = [.. plan.Issues, new PlanIssue(PlanIssueCode.TargetFolderChanged, [])];
            }

            return new UndoPlanResult(plan, null);
        }
    }

    public IReadOnlyList<JournalEntry> RecoverInterrupted(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var entries = journal.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var reviewing = entry.State == JournalState.NeedsReview;

                // After a later move of these paths the disk no longer says what an old review did.
                if (!(entry.State == JournalState.Pending || (reviewing && !entries.Skip(i + 1).Any(
                        later => later.State != JournalState.NotMoved && SharesAPath(entry, later)))))
                {
                    continue;
                }

                var atSource = Holds(entry.Source.Path, entry.Source, cancellationToken);
                var atTarget = Holds(entry.TargetPath, entry.Source, cancellationToken);

                // Settle only what the file's identity proves.
                if (atTarget == true && atSource == false)
                {
                    journal.Write(Finished(entry, JournalState.Completed, OperationCode.Done));
                }
                else if (atSource == true && atTarget == false)
                {
                    journal.Write(Finished(entry, JournalState.NotMoved, OperationCode.Interrupted));
                }
                else if (!reviewing)
                {
                    journal.Write(Finished(entry, JournalState.NeedsReview, OperationCode.OutcomeUnknown));
                }
            }

            BringCatalogUpToDate(cancellationToken);
            return journal.Entries.Where(e => e.State == JournalState.NeedsReview).ToArray();
        }
    }

    public IReadOnlyList<HistoryItem> History()
    {
        lock (_gate)
        {
            var entries = journal.Entries;
            return entries.Reverse()
                .Select(e => new HistoryItem(e, IsUndone(entries, e.Id), Refusal(entries, e) is null))
                .ToArray();
        }
    }

    public bool Dismiss(Guid operationId)
    {
        lock (_gate)
        {
            var entry = journal.Entries.FirstOrDefault(e => e.Id == operationId);
            if (entry is not { State: JournalState.NeedsReview })
            {
                return false;
            }

            journal.Write(entry with { State = JournalState.Dismissed });
            return true;
        }
    }

    /// <summary>
    /// A stored catalog can lag behind a completed move when the application closed in between. A
    /// record is brought forward only if it still shows the old path and the file is at the new one.
    /// </summary>
    private void BringCatalogUpToDate(CancellationToken cancellationToken)
    {
        if (recorder is not IFileCatalog catalog)
        {
            return;
        }

        foreach (var entry in journal.Entries.Where(e => e.State == JournalState.Completed))
        {
            if (catalog.Find(entry.FileId) is { } record
                && string.Equals(record.Path, entry.Source.Path, StringComparison.OrdinalIgnoreCase)
                && record.Snapshot.Identity == entry.Source.Identity
                && Holds(entry.TargetPath, entry.Source, cancellationToken) == true)
            {
                recorder.RecordMove(
                    entry.FileId, entry.Source.Path, entry.Source with { Path = entry.TargetPath },
                    entry.UndoesId is null);
            }
        }
    }

    private static bool SharesAPath(JournalEntry a, JournalEntry b) =>
        new[] { a.Source.Path, a.TargetPath }
            .Intersect([b.Source.Path, b.TargetPath], StringComparer.OrdinalIgnoreCase)
            .Any();

    /// <summary>True: this very file is there, unchanged. False: it is not there. Null: cannot tell.</summary>
    private bool? Holds(string path, FileSnapshot expected, CancellationToken cancellationToken)
    {
        var result = probe.Probe(path, computeHash: true, cancellationToken);
        if (result.Status == ProbeStatus.Missing)
        {
            // A folder that cannot be looked into also reads as missing on some systems.
            return probe.GetPathState(path) == PathState.Unknown ? null : false;
        }

        if (result.Snapshot is not { Identity: not null } found || expected.Identity is null)
        {
            return null;
        }

        if (found.Identity != expected.Identity)
        {
            return false;
        }

        return found.Size == expected.Size && found.Sha256 == expected.Sha256 ? true : null;
    }

    private UndoRefusal? Undoable(Guid operationId, out JournalEntry? entry)
    {
        entry = null;
        try
        {
            var entries = journal.Entries;
            entry = entries.FirstOrDefault(e => e.Id == operationId);
            return entry is null ? UndoRefusal.UnknownOperation : Refusal(entries, entry);
        }
        catch (JournalException)
        {
            return UndoRefusal.JournalUnavailable;
        }
    }

    private static UndoRefusal? Refusal(IReadOnlyList<JournalEntry> entries, JournalEntry entry)
    {
        if (entry.State is JournalState.NeedsReview or JournalState.Pending)
        {
            return UndoRefusal.NeedsReview;
        }

        if (entry.State != JournalState.Completed || entry.UndoesId is not null)
        {
            return UndoRefusal.NotUndoable;
        }

        if (IsUndone(entries, entry.Id))
        {
            return UndoRefusal.AlreadyUndone;
        }

        return entries.Any(e => e.UndoesId == entry.Id
            && e.State is JournalState.Pending or JournalState.NeedsReview)
                ? UndoRefusal.NeedsReview
                : null;
    }

    private static bool IsUndone(IReadOnlyList<JournalEntry> entries, Guid id) =>
        entries.Any(e => e.UndoesId == id && e.State == JournalState.Completed);

    private bool TryWrite(JournalEntry entry)
    {
        try
        {
            journal.Write(entry);
            return true;
        }
        catch (JournalException)
        {
            return false;
        }
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private JournalEntry Finished(JournalEntry entry, JournalState state, OperationCode code) =>
        entry with { State = state, Code = code, FinishedUtc = Now };

    private static MoveResult Skipped(OperationCode code) => new(RowOutcome.Skipped, code, []);

    private static MoveResult Failed(OperationCode code) => new(RowOutcome.Failed, code, []);
}
