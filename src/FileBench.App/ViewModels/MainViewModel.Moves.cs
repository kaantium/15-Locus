using System.IO;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.App.Services;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;

namespace FileBench.App.ViewModels;

/// <summary>A move whose outcome nobody knows; it stays on screen until the user says they have seen it.</summary>
public sealed record ReviewRow(Guid Id, string Name, string When, string From, string To);

// Moving and moving back. Everything that touches files goes through the executor, off the UI thread.
public sealed partial class MainViewModel
{
    private IMoveExecutor? _executor;
    private MoveScope? _scope;
    private bool _journalReady;
    private bool _journalBroken;
    private StoreError? _journalError;
    private StoreError? _shownStoreError;
    private bool _moveResultUnsaved;
    private bool _isMoving;
    private IReadOnlyList<JournalEntry> _review = [];

    public RelayCommand ConfirmMoveCommand { get; private set; } = null!;

    public RelayCommand UndoSelectedCommand { get; private set; } = null!;

    public RelayCommand DismissReviewCommand { get; private set; } = null!;

    public RelayCommand DismissNoticeCommand { get; private set; } = null!;

    /// <summary>A move is running; the window must not be closed or worked behind.</summary>
    public bool IsMoving
    {
        get => _isMoving;
        private set
        {
            if (Set(ref _isMoving, value))
            {
                CancelConfirmCommand.RaiseCanExecuteChanged();
            }
        }
    }

    // What is wrong with the database, as the catalog or the journal last found it.
    private StoreError? StoreProblem => (_catalog as InMemoryFileCatalog)?.StoreError ?? _journalError;

    /// <summary>Why moving is off and, with a database at fault, that nothing is being saved.</summary>
    public string JournalProblem => StoreProblem is { } error ? _loc[$"Store_{error}"]
        : _journalBroken ? _loc["JournalProblem"]
        : "";

    public bool HasJournalProblem => _journalBroken || StoreProblem is not null;

    public string Notice => _moveResultUnsaved ? _loc["JournalIncomplete"] : "";

    public bool HasNotice => _moveResultUnsaved;

    public IReadOnlyList<ReviewRow> Review => _review.Select(e => new ReviewRow(
        e.Id, Path.GetFileName(e.Source.Path), Formats.DateAndTime(e.StartedUtc, _loc.Culture),
        e.Source.Path, e.TargetPath)).ToList();

    public bool HasReview => _review.Count > 0;

    public string ReviewTitle => _review.Count == 1 ? _loc["ReviewOne"] : _loc.Format("ReviewMany", _review.Count);

    public bool HasNotices => HasJournalProblem || HasNotice || HasReview;

    /// <summary>The selected file was moved by the application in this session and can be moved back.</summary>
    public bool CanUndoSelected => _selected is { Record.IsFiled: true } item && MoveOf(item.Id) is not null;

    public bool IsSelectedFiled => _selected is { Record.IsFiled: true };

    public string MovedTo => _selected is { Record.IsFiled: true } item ? item.Record.Path : "";

    private void CreateMoveCommands()
    {
        ConfirmMoveCommand = new RelayCommand(ConfirmMove, () => _confirm is { CanApprove: true });
        UndoSelectedCommand = new RelayCommand(
            () => WhenSettled(() =>
            {
                if (_selected is { } item && MoveOf(item.Id) is { } move)
                {
                    OpenUndo(move);
                }
            }),
            () => CanUndoSelected);
        DismissReviewCommand = new RelayCommand(p => Dismiss((Guid)p!), p => p is Guid);
        DismissNoticeCommand = new RelayCommand(() =>
        {
            _moveResultUnsaved = false;
            RaiseNotices();
        });
    }

    private Decision? MoveOf(Guid file) => _decisions.LastOrDefault(d => d.OperationId is not null && d.FileId == file);

    /// <summary>
    /// Called once at start. Settles what an earlier run left open and brings back its moves. The folder
    /// is to be watched only after the returned task.
    /// </summary>
    /// <param name="prepare">Runs first, on the same background thread.</param>
    public Task AttachMoves(IMoveExecutor executor, MoveScope scope, Action? prepare = null)
    {
        (_executor, _scope) = (executor, scope);
        var work = Task.Run(() =>
        {
            IReadOnlyList<JournalEntry> review = [];
            IReadOnlyList<HistoryItem> history = [];
            var broken = false;
            StoreError? error = null;
            try
            {
                prepare?.Invoke();
                review = executor.RecoverInterrupted();
                history = executor.History();
            }
            catch (JournalException e)
            {
                (broken, error) = (true, e.Error);
            }
            catch (Exception)
            {
                // Without a journal nothing may move, whatever the reason.
                broken = true;
            }

            _post(() =>
            {
                _journalReady = true;
                _journalBroken |= broken;
                _journalError ??= error;
                _review = review;
                Restore(history);
                Refresh();
                RaiseNotices();
                RevalidateConfirm();
            });
        });
        Track(work);
        return work;
    }

    // Moves of earlier runs that can still be taken back; they are older than anything decided now.
    private void Restore(IReadOnlyList<HistoryItem> history)
    {
        var earlier = history
            .Where(h => h.CanUndo && _decisions.All(d => d.OperationId != h.Entry.Id)
                && _catalog.Find(h.Entry.FileId) is { IsFiled: true })
            .Reverse()
            .Select(h => new Decision(
                h.Entry.FileId, Path.GetFileName(h.Entry.TargetPath), h.Entry.FinishedUtc ?? h.Entry.StartedUtc, [],
                OperationId: h.Entry.Id, FromFolder: Path.GetDirectoryName(h.Entry.Source.Path)))
            .ToList();
        _decisions.InsertRange(0, earlier);
        RaiseHistory();
    }

    private void RaiseNotices()
    {
        foreach (var name in new[]
        {
            nameof(JournalProblem), nameof(HasJournalProblem), nameof(Notice), nameof(HasNotice),
            nameof(Review), nameof(HasReview), nameof(ReviewTitle), nameof(HasNotices),
        })
        {
            Raise(name);
        }
    }

    private void Dismiss(Guid operation)
    {
        if (_executor is not { } executor)
        {
            return;
        }

        Track(Task.Run(() =>
        {
            var seen = false;
            var broken = false;
            try
            {
                seen = executor.Dismiss(operation);
            }
            catch (Exception)
            {
                broken = true;
            }

            _post(() =>
            {
                _journalBroken |= broken;
                if (seen)
                {
                    _review = _review.Where(e => e.Id != operation).ToList();
                }

                RaiseNotices();
            });
        }));
    }

    // What the screen may offer for this plan. Reads the disk: background only.
    private MoveOff OffFor(MovePlan plan) =>
        _scope is null || _executor is null ? MoveOff.Unavailable
        : _scope.Contains(plan) ? MoveOff.None
        : MoveOff.OutsideScope;

    // The state of the journal is only known on the UI thread.
    private MoveOff WithJournal(MoveOff off) =>
        _executor is null ? MoveOff.Unavailable
        : StoreProblem is not null ? MoveOff.Store
        : _journalBroken ? MoveOff.Journal
        : !_journalReady ? MoveOff.Starting
        : off;

    private void ConfirmMove()
    {
        if (_executor is not { } executor || _scope is not { } scope || _confirm is not { CanApprove: true } confirm
            || confirm.Plan is not { } plan || StoreProblem is not null || _time.GetElapsedTime(confirm.ShownAt) < KeyGuard)
        {
            return;
        }

        // The user's click on the plan that is on screen.
        var approval = plan.Approve();
        IsMoving = true;
        confirm.IsMoving = true;

        Task[] earlier;
        lock (_work)
        {
            earlier = [.. _work];
        }

        Track(Task.Run(async () =>
        {
            MoveResult result;
            var broken = false;
            IReadOnlyList<JournalEntry>? review = null;
            try
            {
                // Our own reading of the file has to be over, or it would look in use.
                await Task.WhenAll(earlier).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

                // A link may have been swapped since the plan was shown.
                result = scope.Contains(plan)
                    ? executor.Execute(approval)
                    : new MoveResult(RowOutcome.Skipped, OperationCode.PlanChanged, []);
            }
            catch (JournalException e)
            {
                broken = true;
                result = new MoveResult(RowOutcome.Failed, OperationCode.JournalUnavailable, []);
                _post(() => _journalError = e.Error);
            }
            catch (Exception)
            {
                result = new MoveResult(RowOutcome.Failed, OperationCode.OutcomeUnknown, []);
            }

            if (result.Code == OperationCode.OutcomeUnknown)
            {
                try
                {
                    review = executor.History().Select(h => h.Entry)
                        .Where(e => e.State == JournalState.NeedsReview).ToList();
                }
                catch (Exception)
                {
                    broken = true;
                }
            }

            _post(() => Finish(confirm, plan, result, broken, review));
        }));
    }

    private void Finish(
        ConfirmViewModel confirm, MovePlan plan, MoveResult result, bool broken, IReadOnlyList<JournalEntry>? review)
    {
        IsMoving = false;
        _journalBroken |= broken || result.JournalIncomplete || result.Code == OperationCode.JournalUnavailable;
        _review = review ?? _review;

        if (result.Outcome != RowOutcome.Completed)
        {
            confirm.ShowResult(result);
            RaiseNotices();
            return;
        }

        _moveResultUnsaved |= result.JournalIncomplete;
        if (plan.UndoesOperationId is { } undone)
        {
            _decisions.RemoveAll(d => d.OperationId == undone);
        }
        else
        {
            _decisions.Add(new Decision(
                plan.FileId, Path.GetFileName(plan.TargetPath), Now, [],
                OperationId: result.OperationId, FromFolder: Path.GetDirectoryName(plan.SourcePath)));
        }

        _confirmCancel = null;
        Confirm = null;
        if (plan.UndoesOperationId is not null && _catalog.Find(plan.FileId) is { } back)
        {
            // Show the file that came back, wherever it is listed now.
            _showingDecided = IsDecided(back);
            _selected = _items.GetValueOrDefault(plan.FileId);
            Raise(nameof(ShowingDecided));
            Raise(nameof(ShowingPending));
        }

        // The view has just changed under the user's hands.
        MarkDecision();
        Refresh();
        RaiseHistory();
        RaiseNotices();
    }

    // Moving back is a move: the same question, with the old path as the new one.
    private void OpenUndo(Decision move)
    {
        if (_executor is not { } executor || IsConfirmOpen || IsPickerOpen || IsSettingsOpen || IsDragging || _flowing
            || move.OperationId is not { } operation || move.FromFolder is not { } folder
            || _catalog.Find(move.FileId) is not { } record)
        {
            return;
        }

        var (confirm, token) = NewConfirm(record, folder, isUndo: true);
        CheckInBackground(confirm, token, () =>
        {
            var undo = executor.PlanUndo(operation, token);
            return undo.Plan is { } plan
                ? Planned(confirm, plan)
                : () => confirm.Refuse(undo.Refusal ?? UndoRefusal.UnknownOperation);
        });
    }

    /// <summary>A move that can never be taken back must not stand in the way of older decisions.</summary>
    private void ForgetIfHopeless(ConfirmViewModel confirm)
    {
        if (!confirm.IsUndo)
        {
            return;
        }

        var refused = confirm.Refusal is { } refusal && refusal != UndoRefusal.JournalUnavailable;
        var lost = confirm.Plan?.Issues.Any(i => i.Code is PlanIssueCode.SourceMissing or PlanIssueCode.SourceChanged) == true;
        if ((refused || lost) && MoveOf(confirm.FileId) is { } move)
        {
            _decisions.Remove(move);
            RaiseHistory();
        }
    }
}
