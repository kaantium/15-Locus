using System.Security.AccessControl;
using System.Security.Principal;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;

namespace FileBench.Tests;

public sealed class MoveExecutorTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly WindowsFileProbe _probe = new();
    private readonly InMemoryFileCatalog _catalog = new();
    private readonly string _source;
    private readonly string _target;
    private readonly string _moved;
    private readonly FileRecord _record;
    private readonly FileOperationJournal _file;
    private readonly FaultyJournal _journal;
    private readonly HookedMover _mover = new(new WindowsFileMover());

    public MoveExecutorTests()
    {
        _source = _temp.Write(Path.Combine("inbox", "a.txt"), "content");
        _target = _temp.Folder("project");
        _moved = Path.Combine(_target, "a.txt");
        _record = _catalog.Reconcile(Scan()).Added.Single();
        _file = new FileOperationJournal(_temp.At("app", "journal.jsonl"));
        _journal = new FaultyJournal(_file);
    }

    public void Dispose()
    {
        _file.Dispose();
        _temp.Dispose();
    }

    private MovePlanner Planner => new(_probe);

    private MoveExecutor Executor => new(Planner, _mover, _probe, _journal, _catalog);

    private ScanResult Scan()
    {
        var folder = Path.GetDirectoryName(_source)!;
        var files = Directory.GetFiles(folder);
        return new ScanResult(folder, true,
            files.Select(f => _probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), 0);
    }

    private MovePlan Plan() => Planner.CreatePlan(_record, _target);

    private MoveResult Move() => Executor.Execute(Plan().Approve());

    private MoveResult Undo(Guid id) => Executor.Execute(Executor.PlanUndo(id).Plan!.Approve());

    private void AssertNotMoved()
    {
        Assert.Equal("content", File.ReadAllText(_source));
        Assert.False(File.Exists(_moved));
    }

    [Fact]
    public void Approved_plan_moves_the_same_file_and_logs_no_content()
    {
        var identity = _record.Snapshot.Identity;

        var result = Move();

        Assert.Equal((RowOutcome.Completed, OperationCode.Done), (result.Outcome, result.Code));
        Assert.False(File.Exists(_source));
        Assert.Equal("content", File.ReadAllText(_moved));
        Assert.Equal(identity, _probe.Probe(_moved, true).Snapshot!.Identity);
        Assert.Equal(JournalState.Completed, _file.Entries.Single().State);
        _file.Dispose();
        Assert.DoesNotContain("content\"", File.ReadAllText(_temp.At("app", "journal.jsonl")));
    }

    [Fact]
    public void A_plan_runs_once_and_a_blocked_plan_cannot_be_approved()
    {
        var plan = Plan();
        var first = plan.Approve();
        var second = plan.Approve();
        Executor.Execute(first);

        Assert.Equal(OperationCode.AlreadyExecuted, Executor.Execute(second).Code);
        Assert.Throws<InvalidOperationException>(() => Plan().Approve());
    }

    [Fact]
    public void Approval_and_ticket_cannot_be_built_outside()
    {
        Assert.Empty(typeof(MoveApproval).GetConstructors());
        Assert.Empty(typeof(MoveTicket).GetConstructors());
        Assert.Empty(typeof(MovePlan).GetConstructors());
    }

    [Fact]
    public void A_target_created_after_the_plan_is_kept()
    {
        var plan = Plan();
        File.WriteAllText(_moved, "other");

        var result = Executor.Execute(plan.Approve());

        Assert.Equal((RowOutcome.Skipped, OperationCode.PlanChanged), (result.Outcome, result.Code));
        Assert.Equal(PlanIssueCode.TargetExists, result.Issues.Single().Code);
        Assert.Equal("other", File.ReadAllText(_moved));
        Assert.True(File.Exists(_source));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_target_appearing_after_the_last_check_is_kept(bool isFolder)
    {
        _mover.Before = () =>
        {
            if (isFolder)
            {
                Directory.CreateDirectory(_moved);
            }
            else
            {
                File.WriteAllText(_moved, "other");
            }
        };

        var result = Move();

        Assert.Equal((RowOutcome.Skipped, OperationCode.TargetExists), (result.Outcome, result.Code));
        Assert.Equal("content", File.ReadAllText(_source));
        Assert.True(isFolder ? Directory.Exists(_moved) : File.ReadAllText(_moved) == "other");
        Assert.Equal(JournalState.NotMoved, _file.Entries.Single().State);
    }

    [Theory]
    [InlineData("content")]
    [InlineData("edited!")]
    public void Another_file_swapped_in_after_the_last_check_is_not_moved(string content)
    {
        var written = File.GetLastWriteTimeUtc(_source);
        _mover.Before = () =>
        {
            File.Move(_source, _temp.At("kept.txt"));
            File.WriteAllText(_source, content);
            File.SetLastWriteTimeUtc(_source, written);
        };

        var result = Move();

        Assert.Equal(OperationCode.SourceChanged, result.Code);
        Assert.True(File.Exists(_source));
        Assert.False(File.Exists(_moved));
    }

    [Fact]
    public void A_target_folder_swapped_after_the_last_check_gets_nothing()
    {
        _mover.Before = () =>
        {
            Directory.Move(_target, _temp.At("elsewhere"));
            Directory.CreateDirectory(_target);
        };

        Assert.Equal(OperationCode.TargetFolderChanged, Move().Code);
        AssertNotMoved();
    }

    [Theory]
    [InlineData(FileShare.None)]
    [InlineData(FileShare.ReadWrite)]
    public void A_file_opened_after_the_last_check_is_not_moved(FileShare share)
    {
        FileStream? holder = null;
        _mover.Before = () => holder = new FileStream(_source, FileMode.Open, FileAccess.ReadWrite, share);

        var result = Move();
        holder!.Dispose();

        Assert.Equal(OperationCode.SourceInUse, result.Code);
        AssertNotMoved();
    }

    [Fact]
    public void A_locked_source_is_skipped()
    {
        var plan = Plan();
        using (new FileStream(_source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = Executor.Execute(plan.Approve());
            Assert.Equal(PlanIssueCode.SourceInUse, result.Issues.Single().Code);
        }

        AssertNotMoved();
    }

    [Fact]
    public void A_target_without_permission_gets_nothing()
    {
        var folder = new DirectoryInfo(_target);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        _mover.Before = () =>
        {
            security.AddAccessRule(rule);
            folder.SetAccessControl(security);
        };
        try
        {
            var result = Move();
            Assert.Equal((RowOutcome.Failed, OperationCode.NotAllowed), (result.Outcome, result.Code));
            AssertNotMoved();
        }
        finally
        {
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    [Fact]
    public void Nothing_moves_when_the_intent_cannot_be_written()
    {
        _journal.FailFrom = 1;

        var result = Move();

        Assert.Equal((RowOutcome.Failed, OperationCode.JournalUnavailable), (result.Outcome, result.Code));
        Assert.Equal(0, _mover.Calls);
        AssertNotMoved();
    }

    [Fact]
    public void A_damaged_or_already_open_journal_stops_moves()
    {
        var path = _temp.Write(Path.Combine("app", "bad.jsonl"), "not json\n");
        using var damaged = new FileOperationJournal(path);
        var executor = new MoveExecutor(Planner, _mover, _probe, damaged);
        Assert.Equal(OperationCode.JournalUnavailable, executor.Execute(Plan().Approve()).Code);

        _ = _file.Entries;
        using var second = new FileOperationJournal(_temp.At("app", "journal.jsonl"));
        Assert.Throws<JournalException>(() => second.Entries);
        AssertNotMoved();
    }

    [Fact]
    public void An_unfinished_last_line_is_cut_off()
    {
        Move();
        _file.Dispose();
        var path = _temp.At("app", "journal.jsonl");
        File.AppendAllText(path, "{\"Id\":\"half");

        Assert.Single(_file.Entries);
        _file.Write(_file.Entries[0]);
        _file.Dispose();
        Assert.Single(_file.Entries);
    }

    [Theory]
    [InlineData(true, JournalState.Completed, OperationCode.Done)]
    [InlineData(false, JournalState.NotMoved, OperationCode.Interrupted)]
    public void An_interrupted_entry_is_settled_from_the_disk_without_moving(
        bool moved, JournalState state, OperationCode code)
    {
        _journal.FailFrom = 2;
        _mover.Skip = !moved;
        var result = Move();
        Assert.True(result.JournalIncomplete);
        _file.Dispose();
        _journal.FailFrom = int.MaxValue;
        var calls = _mover.Calls;

        Assert.Empty(Executor.RecoverInterrupted());

        var entry = _file.Entries.Single();
        Assert.Equal((state, code), (entry.State, entry.Code));
        Assert.Equal(calls, _mover.Calls);
        Assert.Equal(moved, File.Exists(_moved));
    }

    [Fact]
    public void An_unclear_interrupted_entry_is_left_for_review()
    {
        _journal.FailFrom = 2;
        var id = Move().OperationId!.Value;
        File.WriteAllText(_moved, "edited after the crash");
        _journal.FailFrom = int.MaxValue;

        var review = Executor.RecoverInterrupted();

        Assert.Equal(id, review.Single().Id);
        Assert.Equal(UndoRefusal.NeedsReview, Executor.PlanUndo(id).Refusal);
        Assert.True(Executor.Dismiss(id));
        Assert.False(Executor.Dismiss(id));
        Assert.Empty(Executor.RecoverInterrupted());
        Assert.Equal(1, _mover.Calls);
    }

    [Fact]
    public void A_mover_that_throws_leaves_the_entry_for_review()
    {
        _mover.Before = () => throw new InvalidOperationException();

        var result = Move();

        Assert.Equal(OperationCode.OutcomeUnknown, result.Code);
        Assert.Equal(JournalState.NeedsReview, _file.Entries.Single().State);
        AssertNotMoved();
    }

    [Fact]
    public void Undo_moves_the_file_back_once()
    {
        var id = Move().OperationId!.Value;
        Assert.True(Executor.History().Single().CanUndo);

        var result = Undo(id);

        Assert.Equal(RowOutcome.Completed, result.Outcome);
        Assert.Equal("content", File.ReadAllText(_source));
        Assert.False(File.Exists(_moved));
        Assert.Equal(UndoRefusal.AlreadyUndone, Executor.PlanUndo(id).Refusal);
        Assert.Equal(UndoRefusal.NotUndoable, Executor.PlanUndo(result.OperationId!.Value).Refusal);
        Assert.Equal(UndoRefusal.UnknownOperation, Executor.PlanUndo(Guid.NewGuid()).Refusal);
    }

    [Fact]
    public void Undo_keeps_a_file_that_took_the_old_path()
    {
        var id = Move().OperationId!.Value;
        File.WriteAllText(_source, "new one");

        var plan = Executor.PlanUndo(id).Plan!;

        Assert.Contains(plan.Issues, i => i.Code == PlanIssueCode.TargetExists);
        Assert.True(plan.IsBlocked);
        Assert.Equal("new one", File.ReadAllText(_source));
        Assert.Equal("content", File.ReadAllText(_moved));
    }

    [Fact]
    public void Undo_refuses_a_file_changed_since()
    {
        var id = Move().OperationId!.Value;
        var shown = Executor.PlanUndo(id).Plan!;
        File.WriteAllText(_moved, "changed");

        Assert.Equal(PlanIssueCode.SourceChanged, Executor.Execute(shown.Approve()).Issues.Single().Code);
        Assert.Contains(Executor.PlanUndo(id).Plan!.Issues, i => i.Code == PlanIssueCode.SourceChanged);
        Assert.False(File.Exists(_source));
    }

    [Fact]
    public void Two_approved_undos_run_only_once()
    {
        var id = Move().OperationId!.Value;
        var first = Executor.PlanUndo(id).Plan!;
        var second = Executor.PlanUndo(id).Plan!;
        Executor.Execute(first.Approve());

        Assert.Equal(OperationCode.UndoNotAvailable, Executor.Execute(second.Approve()).Code);
    }

    [Fact]
    public void A_moved_file_keeps_its_record_and_links_and_is_not_new_again()
    {
        var collection = new Collection(Guid.NewGuid(), "North");
        _catalog.AddCollection(collection);
        _catalog.Link(_record.Id, collection.Id);
        var stale = Scan();

        var id = Move().OperationId!.Value;
        Assert.True(_catalog.Reconcile(stale).IsEmpty);
        Assert.True(_catalog.Reconcile(Scan()).IsEmpty);

        var record = _catalog.Files.Single();
        Assert.Equal((_record.Id, _moved, true, false), (record.Id, record.Path, record.IsFiled, record.IsMissing));
        Assert.Single(_catalog.CollectionsOf(record.Id));

        var beforeUndo = new ScanResult(_target, true, [_probe.Probe(_moved, true).Snapshot!],
            new HashSet<string> { _moved }, 0);
        Undo(id);
        _catalog.Reconcile(beforeUndo);
        Assert.Empty(_catalog.Reconcile(Scan()).Added);
        record = _catalog.Files.Single();
        Assert.Equal((_record.Id, _source, false), (record.Id, record.Path, record.IsFiled));
    }

    [Fact]
    public void A_new_file_with_the_old_name_is_new()
    {
        Move();
        File.WriteAllText(_source, "another");

        var added = _catalog.Reconcile(Scan()).Added.Single();

        Assert.NotEqual(_record.Id, added.Id);
        Assert.Equal(_moved, _catalog.Find(_record.Id)!.Path);
    }

    private sealed class HookedMover(IFileMover inner) : IFileMover
    {
        public Action? Before { get; set; }

        public bool Skip { get; set; }

        public int Calls { get; private set; }

        public FileMoveOutcome Move(MoveTicket ticket)
        {
            Calls++;
            Before?.Invoke();
            return Skip ? new FileMoveOutcome(OperationCode.MoveFailed) : inner.Move(ticket);
        }
    }

    private sealed class FaultyJournal(IOperationJournal inner) : IOperationJournal
    {
        private int _writes;
        private int _failFrom = int.MaxValue;

        /// <summary>The n-th write from now on, and all after it, fail.</summary>
        public int FailFrom
        {
            get => _failFrom;
            set => (_failFrom, _writes) = (value, 0);
        }

        public IReadOnlyList<JournalEntry> Entries => inner.Entries;

        public void Write(JournalEntry entry)
        {
            if (++_writes >= _failFrom)
            {
                throw new JournalException("test");
            }

            inner.Write(entry);
        }
    }
}
