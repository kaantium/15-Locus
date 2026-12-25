using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;

namespace FileBench.App.Tests;

/// <summary>Real files, mover and journal, all inside one new temporary folder. %APPDATA% is never touched.</summary>
internal sealed class Bench : IDisposable
{
    public const string Name = "Calibrix_KuzeyFeneri_ekran.png";

    private readonly ConcurrentQueue<Action> _ui = new();
    private readonly string _base = Path.Combine(Path.GetTempPath(), "FileBench-tests", Guid.NewGuid().ToString("N"));

    public Bench(IMoveExecutor? executor = null, string? targetFolder = null)
    {
        Root = Path.Combine(_base, "demo");
        Inbox = Path.Combine(Root, "inbox");
        North = targetFolder ?? Path.Combine(Root, "projects", "kuzey-feneri");
        JournalPath = Path.Combine(_base, "journal.jsonl");
        Directory.CreateDirectory(Inbox);
        Directory.CreateDirectory(Path.Combine(Root, "projects"));
        if (targetFolder is null)
        {
            Directory.CreateDirectory(North);
        }

        Journal = new FileOperationJournal(JournalPath);
        var projects = new[] { new ProjectProfile(new Collection(Guid.NewGuid(), "Kuzey Feneri"), ["kuzeyfeneri"], ["calibrix"], North) };
        Model = new MainViewModel(
            Loc, Catalog, new NameRuleSuggestionEngine(), new MovePlanner(Probe), projects, Probe, new NoPreviews(),
            _ui.Enqueue, Time);
        Executor = executor ?? new MoveExecutor(new MovePlanner(Probe), new WindowsFileMover(), Probe, Journal, Catalog);
    }

    public string Root { get; }

    public string Inbox { get; }

    public string North { get; }

    public string Outside => Path.Combine(_base, "outside");

    public string JournalPath { get; }

    public string Source => Path.Combine(Inbox, Name);

    public string Target => Path.Combine(North, Name);

    public Loc Loc { get; } = new("tr");

    public ManualTime Time { get; } = new();

    public WindowsFileProbe Probe { get; } = new();

    public InMemoryFileCatalog Catalog { get; } = new();

    public FileOperationJournal Journal { get; }

    public IMoveExecutor Executor { get; }

    public MainViewModel Model { get; }

    public async Task Start(params string[] names)
    {
        _ = Model.AttachMoves(Executor, new MoveScope(Root, Probe));
        foreach (var name in names.Length == 0 ? [Name] : names)
        {
            File.WriteAllText(Path.Combine(Inbox, name), "sample " + name);
        }

        await Scan();
    }

    public async Task Scan()
    {
        var ready = Directory.GetFiles(Inbox).Select(p => Probe.Probe(p, computeHash: true).Snapshot!).ToList();
        Catalog.Reconcile(new ScanResult(
            Inbox, true, ready, ready.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
        await Settle();
    }

    public async Task Settle()
    {
        do
        {
            await Model.WhenIdleAsync();
            while (_ui.TryDequeue(out var action))
            {
                action();
            }

            await Model.WhenIdleAsync();
        }
        while (!_ui.IsEmpty);
    }

    /// <summary>Opens the question and waits long enough for a click to count.</summary>
    public async Task<ConfirmViewModel> Ask()
    {
        Time.Advance(TimeSpan.FromSeconds(1));
        Model.MoveCommand.Execute(null);
        await Settle();
        Time.Advance(TimeSpan.FromSeconds(1));
        return Model.Confirm!;
    }

    public async Task Press(char letter)
    {
        Time.Advance(TimeSpan.FromSeconds(1));
        Model.HandleLetter(letter);
        await Settle();
        Time.Advance(TimeSpan.FromSeconds(1));
    }

    public async Task Confirm()
    {
        Model.ConfirmMoveCommand.Execute(null);
        await Settle();
    }

    public async Task Move()
    {
        await Ask();
        await Confirm();
    }

    public void Dispose()
    {
        Journal.Dispose();

        // Links first, so deleting never follows one.
        foreach (var link in Directory.Exists(Root) ? Directory.GetDirectories(Path.Combine(Root, "projects")) : [])
        {
            if (File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint))
            {
                Directory.Delete(link);
            }
        }

        Directory.Delete(_base, recursive: true);
    }
}

internal sealed class StubExecutor(Func<MoveResult> execute) : IMoveExecutor
{
    public int Calls { get; private set; }

    public MoveResult Execute(MoveApproval approval, CancellationToken cancellationToken = default)
    {
        Calls++;
        return execute();
    }

    public UndoPlanResult PlanUndo(Guid operationId, CancellationToken cancellationToken = default) =>
        new(null, UndoRefusal.UnknownOperation);

    public IReadOnlyList<JournalEntry> RecoverInterrupted(CancellationToken cancellationToken = default) => [];

    public IReadOnlyList<HistoryItem> History() => [];

    public bool Dismiss(Guid operationId) => false;
}

public class MoveTests
{
    [Fact]
    public async Task A_confirmed_move_files_the_file_and_shows_it_as_moved()
    {
        using var b = new Bench();
        await b.Start();

        await b.Move();

        Assert.False(File.Exists(b.Source));
        Assert.True(File.Exists(b.Target));
        Assert.False(b.Model.IsConfirmOpen);
        Assert.Empty(b.Model.Queue);
        Assert.Equal(1, b.Model.MovedCount);
        Assert.Equal("Taşındı", Assert.Single(b.Model.History).Verb);

        b.Model.ShowDecidedCommand.Execute(null);
        Assert.Equal("Taşındı", b.Model.Selected!.Status);
        Assert.False(b.Model.CanMove || b.Model.CanHold || b.Model.CanIgnore || b.Model.CanPick);
        Assert.True(b.Model.CanUndoSelected);

        // The watched folder is scanned again: the file does not come back.
        await b.Scan();
        Assert.Single(b.Catalog.Files);
        Assert.True(b.Catalog.Files[0].IsFiled);
    }

    [Fact]
    public async Task A_click_already_on_its_way_does_not_approve_and_two_clicks_move_once()
    {
        using var b = new Bench();
        await b.Start();
        b.Time.Advance(TimeSpan.FromSeconds(1));
        b.Model.MoveCommand.Execute(null);
        await b.Settle();

        await b.Confirm();
        Assert.True(File.Exists(b.Source));
        Assert.True(b.Model.IsConfirmOpen);

        b.Time.Advance(TimeSpan.FromSeconds(1));
        b.Model.ConfirmMoveCommand.Execute(null);
        b.Model.ConfirmMoveCommand.Execute(null);
        Assert.True(b.Model.IsMoving);
        Assert.False(b.Model.CancelConfirmCommand.CanExecute(null));
        b.Model.CloseConfirm();
        Assert.True(b.Model.IsConfirmOpen);
        await b.Settle();

        Assert.False(b.Model.IsMoving);
        Assert.Single(b.Executor.History());
    }

    [Fact]
    public async Task Z_asks_before_moving_back()
    {
        using var b = new Bench();
        await b.Start();
        await b.Move();

        await b.Press('z');
        var confirm = b.Model.Confirm!;
        Assert.Equal("Geri taşımayı onayla", confirm.Title);
        Assert.Equal(b.Target, confirm.OldPath);
        Assert.Equal(b.Source, confirm.NewPath);
        Assert.True(File.Exists(b.Target));
        b.Model.CloseConfirm();
        Assert.True(b.Model.CanUndo);

        await b.Press('z');
        await b.Confirm();

        Assert.True(File.Exists(b.Source));
        Assert.False(File.Exists(b.Target));
        Assert.False(b.Model.CanUndo);
        Assert.Equal(Bench.Name, Assert.Single(b.Model.Queue).Name);
        Assert.Equal(0, b.Model.MovedCount);
    }

    [Fact]
    public async Task A_target_outside_the_sample_folder_is_shown_but_cannot_be_moved_to()
    {
        var outside = Path.Combine(Path.GetTempPath(), "FileBench-tests", "out-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            using var b = new Bench(targetFolder: outside);
            await b.Start();

            var confirm = await b.Ask();

            Assert.False(confirm.IsBlocked);
            Assert.False(confirm.CanApprove);
            Assert.Contains(b.Root, confirm.OffNote);
            Assert.False(b.Model.ConfirmMoveCommand.CanExecute(null));
            await b.Confirm();
            Assert.True(File.Exists(b.Source));
            Assert.Empty(Directory.GetFiles(outside));
        }
        finally
        {
            Directory.Delete(outside);
        }
    }

    [Fact]
    public async Task A_link_inside_the_sample_folder_that_leads_out_counts_as_outside()
    {
        using var b = new Bench();
        Directory.CreateDirectory(b.Outside);
        Directory.Delete(b.North);
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{b.North}\" \"{b.Outside}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!)
        {
            process.WaitForExit();
        }

        await b.Start();
        var confirm = await b.Ask();

        Assert.False(confirm.CanApprove);
        Assert.NotEmpty(confirm.OffNote);
        await b.Confirm();
        Assert.True(File.Exists(b.Source));
    }

    [Fact]
    public async Task A_blocked_plan_cannot_be_confirmed()
    {
        using var b = new Bench();
        File.WriteAllText(b.Target, "someone else");
        await b.Start();

        var confirm = await b.Ask();

        Assert.True(confirm.IsBlocked);
        Assert.False(b.Model.ConfirmMoveCommand.CanExecute(null));
        await b.Confirm();
        Assert.Equal("someone else", File.ReadAllText(b.Target));
        Assert.True(File.Exists(b.Source));
    }

    [Fact]
    public async Task A_name_taken_after_the_preview_is_skipped_and_said_on_the_same_screen()
    {
        using var b = new Bench();
        await b.Start();
        var confirm = await b.Ask();
        File.WriteAllText(b.Target, "late");

        await b.Confirm();

        Assert.True(b.Model.IsConfirmOpen);
        Assert.Equal("Atlandı: Plan artık geçerli değil", confirm.VerdictTitle);
        Assert.Contains(confirm.OtherIssues, i => i.Title == "Aynı adlı dosya zaten var");
        Assert.Equal("Kapat", confirm.CancelLabel);
        Assert.False(confirm.CanApprove);
        Assert.Equal("late", File.ReadAllText(b.Target));
        Assert.True(File.Exists(b.Source));
    }

    [Fact]
    public async Task A_second_instance_keeps_moving_closed_and_says_why()
    {
        using var b = new Bench();
        using var other = new FileOperationJournal(b.JournalPath);
        _ = other.Entries;

        await b.Start();
        var confirm = await b.Ask();

        Assert.True(b.Model.HasJournalProblem);
        Assert.True(b.Model.HasNotices);
        Assert.False(confirm.CanApprove);
        Assert.Contains("günlüğü", confirm.OffNote);
        await b.Confirm();
        Assert.True(File.Exists(b.Source));
    }

    [Theory]
    [InlineData(RowOutcome.Failed, OperationCode.JournalUnavailable, true)]
    [InlineData(RowOutcome.Failed, OperationCode.MoveFailed, false)]
    public async Task A_failed_move_stays_on_screen(RowOutcome outcome, OperationCode code, bool closesMoving)
    {
        var stub = new StubExecutor(() => new MoveResult(outcome, code, []));
        using var b = new Bench(stub);
        await b.Start();
        var confirm = await b.Ask();

        await b.Confirm();
        await b.Confirm();

        Assert.Equal(1, stub.Calls);
        Assert.StartsWith("Taşınamadı", confirm.VerdictTitle);
        Assert.Equal(closesMoving, b.Model.HasJournalProblem);
        Assert.False(b.Model.CanUndo);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_executor_that_throws_does_not_bring_the_app_down(bool journal)
    {
        using var b = new Bench(new StubExecutor(() =>
            throw (journal ? new JournalException("x") : new InvalidOperationException("x"))));
        await b.Start();
        var confirm = await b.Ask();

        await b.Confirm();

        Assert.False(b.Model.IsMoving);
        Assert.Equal(journal, b.Model.HasJournalProblem);
        Assert.Equal(journal ? OperationCode.JournalUnavailable : OperationCode.OutcomeUnknown, confirm.Result!.Code);
    }

    [Fact]
    public async Task A_result_that_could_not_be_written_is_said_and_closes_moving()
    {
        using var b = new Bench(new StubExecutor(() =>
            new MoveResult(RowOutcome.Completed, OperationCode.Done, [], Guid.NewGuid(), JournalIncomplete: true)));
        await b.Start();
        await b.Move();

        Assert.True(b.Model.HasNotice);
        Assert.True(b.Model.HasJournalProblem);
        b.Model.DismissNoticeCommand.Execute(null);
        Assert.False(b.Model.HasNotice);
    }

    [Fact]
    public async Task An_unsettled_move_is_listed_at_start_until_seen()
    {
        using var b = new Bench();
        var gone = new FileSnapshot(Path.Combine(b.Inbox, "yok.txt"), new FileIdentity(1, 2, 3), 1, DateTime.UtcNow, "x");
        b.Journal.Write(new JournalEntry(
            Guid.NewGuid(), Guid.NewGuid(), null, gone, Path.Combine(b.North, "yok.txt"),
            JournalState.Pending, OperationCode.Done, DateTime.UtcNow, null));

        await b.Start();

        var row = Assert.Single(b.Model.Review);
        Assert.Equal(gone.Path, row.From);
        b.Model.DismissReviewCommand.Execute(row.Id);
        await b.Settle();
        Assert.False(b.Model.HasReview);
        Assert.Equal(JournalState.Dismissed, Assert.Single(b.Journal.Entries).State);
    }

    [Fact]
    public async Task A_move_that_can_never_come_back_does_not_block_older_decisions()
    {
        using var b = new Bench();
        await b.Start();
        await b.Press('k');
        b.Model.ShowDecidedCommand.Execute(null);
        await b.Move();
        File.Delete(b.Target);

        await b.Press('z');
        Assert.True(b.Model.Confirm!.IsBlocked);
        b.Model.CloseConfirm();
        await b.Press('z');

        Assert.False(b.Model.IsConfirmOpen);
        Assert.Equal(FileDisposition.Inbox, b.Catalog.Files[0].Disposition);
        Assert.False(b.Model.CanUndo);
    }

    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    public void Every_result_and_reason_has_a_text(string language)
    {
        var loc = new Loc(language);
        var keys = Enum.GetNames<OperationCode>().SelectMany(c => new[] { $"Op_{c}_Title", $"Op_{c}_Note" })
            .Concat(Enum.GetNames<StoreError>().Select(e => $"Store_{e}"))
            .Concat(Enum.GetNames<UndoRefusal>().Select(r => $"Refusal_{r}"))
            .Concat(Enum.GetNames<MoveOff>().Where(o => o != nameof(MoveOff.None)).Select(o => $"Off_{o}"));

        foreach (var key in keys)
        {
            Assert.False(loc[key].StartsWith('!'), key);
        }
    }
}
