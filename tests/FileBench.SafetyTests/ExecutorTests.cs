using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using Xunit.Abstractions;

namespace FileBench.SafetyTests;

/// <summary>Real planner, probe, mover, journal and catalog in one throwaway folder.</summary>
internal sealed class Rig : IDisposable
{
    public Rig()
    {
        Inbox = Box.Folder("inbox");
        Target = Box.Folder("proje");
        Journal = new FileOperationJournal(JournalPath);
        Mover = new Hooked(new WindowsFileMover());
        Executor = new MoveExecutor(Planner, Mover, Probe, Journal, Catalog);
    }

    public Sandbox Box { get; } = new();

    public string Inbox { get; }

    public string Target { get; }

    public string JournalPath => Box.At("app", "journal.jsonl");

    public WindowsFileProbe Probe { get; } = new();

    public InMemoryFileCatalog Catalog { get; } = new();

    public MovePlanner Planner => new(Probe);

    public FileOperationJournal Journal { get; }

    public Hooked Mover { get; }

    public MoveExecutor Executor { get; }

    public FileRecord Record(string path) => new(
        Guid.NewGuid(), Probe.Probe(path, true).Snapshot!, FileDisposition.Inbox, false, DateTime.UtcNow);

    public string Write(string name, string content) => Box.Write(Path.Combine("inbox", name), content);

    public MovePlan Plan(string source, string? target = null) =>
        Planner.CreatePlan(Record(source), target ?? Target);

    public MoveResult Move(string source, string? target = null) => Executor.Execute(Plan(source, target).Approve());

    public ScanResult Scan()
    {
        var files = Directory.GetFiles(Inbox);
        return new ScanResult(Inbox, true, files.Select(f => Probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), 0);
    }

    public void Dispose()
    {
        Journal.Dispose();
        Box.Dispose();
    }

    internal sealed class Hooked(IFileMover inner) : IFileMover
    {
        public Action? Before { get; set; }

        public FileMoveOutcome Move(MoveTicket ticket)
        {
            Before?.Invoke();
            return inner.Move(ticket);
        }
    }
}

public sealed class ExecutorTests(ITestOutputHelper output)
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr security);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathNameW(string path, StringBuilder buffer, uint length);

    [Fact]
    public void Long_unicode_paths_move_and_undo()
    {
        using var rig = new Rig();
        var deep = Path.Combine([.. Enumerable.Repeat(new string('ş', 60), 5)]);
        var source = rig.Box.Write(Path.Combine("inbox", deep, "İstanbul raporu ığüşöç 🚢.txt"), "icerik");
        var target = rig.Box.Folder(Path.Combine("proje", deep));
        Assert.True(source.Length > 300);

        var moved = rig.Move(source, target);
        Assert.Equal(OperationCode.Done, moved.Code);
        Assert.Equal("icerik", File.ReadAllText(Path.Combine(target, Path.GetFileName(source))));

        var back = rig.Executor.Execute(rig.Executor.PlanUndo(moved.OperationId!.Value).Plan!.Approve());
        Assert.Equal(OperationCode.Done, back.Code);
        Assert.Equal("icerik", File.ReadAllText(source));
    }

    [Fact]
    public void Read_only_file_keeps_its_attribute_and_alternate_streams()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        File.WriteAllText(source + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3");
        File.SetAttributes(source, FileAttributes.ReadOnly);

        Assert.Equal(OperationCode.Done, rig.Move(source).Code);

        var moved = Path.Combine(rig.Target, "a.txt");
        Assert.True(File.GetAttributes(moved).HasFlag(FileAttributes.ReadOnly));
        Assert.Contains("ZoneId=3", File.ReadAllText(moved + ":Zone.Identifier"));
    }

    [Fact]
    public void Target_that_is_a_hard_link_of_the_source_appearing_late_keeps_both_names()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var target = Path.Combine(rig.Target, "a.txt");
        rig.Mover.Before = () => Assert.True(CreateHardLinkW(target, source, IntPtr.Zero));

        var result = rig.Move(source);

        output.WriteLine($"{result.Outcome} {result.Code} source={File.Exists(source)} target={File.Exists(target)}");
        Assert.True(File.Exists(source) && File.Exists(target));
    }

    [Fact]
    public void Moving_one_hard_link_leaves_the_other()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var other = rig.Box.At("diger.txt");
        Assert.True(CreateHardLinkW(other, source, IntPtr.Zero));

        Assert.Equal(OperationCode.Done, rig.Move(source).Code);
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Junction_or_short_name_alias_of_the_source_folder_is_the_same_location()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var alias = rig.Box.At("takma");
        Sandbox.Junction(alias, rig.Inbox);
        Assert.Contains(rig.Plan(source, alias).Issues, i => i.Code == PlanIssueCode.SameLocation);
        Assert.Contains(rig.Plan(source, rig.Inbox.ToUpperInvariant()).Issues, i => i.Code == PlanIssueCode.SameLocation);
    }

    [Fact]
    public void A_name_that_is_another_files_short_name_is_not_overwritten()
    {
        using var rig = new Rig();
        var existing = rig.Box.Write(Path.Combine("proje", "uzun dosya adi.txt"), "eski");
        var buffer = new StringBuilder(1000);
        GetShortPathNameW(existing, buffer, 1000);
        var shortName = Path.GetFileName(buffer.ToString());
        if (shortName.Equals("uzun dosya adi.txt", StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine("8.3 names are off on this volume");
            return;
        }

        var source = rig.Write(shortName, "yeni");
        var plan = rig.Plan(source);
        Assert.True(plan.IsBlocked);
        Assert.Equal("eski", File.ReadAllText(existing));
    }

    [Fact]
    public async Task Nothing_can_change_the_source_or_the_target_folder_while_the_mover_reads()
    {
        using var rig = new Rig();
        var source = rig.Box.At("inbox", "buyuk.bin");
        using (var big = File.Create(source)) big.SetLength(600_000_000);
        var target = rig.Box.Folder(Path.Combine("ust", "hedef"));
        var plan = rig.Plan(source, target);
        using var entered = new ManualResetEventSlim();
        rig.Mover.Before = entered.Set;

        var moving = Task.Run(() => rig.Executor.Execute(plan.Approve()));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(60)));
        await Task.Delay(250);
        Assert.False(moving.IsCompleted, "too fast to judge");

        var allowed = new List<string>();
        void Try(string name, Action action)
        {
            try
            {
                action();
                allowed.Add(name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        Try("write source", () => File.Open(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite).Dispose());
        Try("rename source", () => File.Move(source, source + ".x"));
        Try("delete source", () => File.Delete(source));
        Try("rename target folder", () => Directory.Move(target, target + "2"));
        Try("rename target parent", () => Directory.Move(rig.Box.At("ust"), rig.Box.At("ust2")));
        Assert.False(moving.IsCompleted, "move ended during the attempts");

        Assert.Empty(allowed);
        Assert.Equal(OperationCode.Done, (await moving).Code);
    }

    [Fact]
    public void Source_without_delete_permission_is_not_moved()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var plan = rig.Plan(source);
        var user = WindowsIdentity.GetCurrent().User!;
        var folder = new DirectoryInfo(rig.Inbox);
        var file = new FileInfo(source);
        var folderRule = new FileSystemAccessRule(user, FileSystemRights.DeleteSubdirectoriesAndFiles, AccessControlType.Deny);
        var fileRule = new FileSystemAccessRule(user, FileSystemRights.Delete, AccessControlType.Deny);
        var folderSecurity = folder.GetAccessControl();
        folderSecurity.AddAccessRule(folderRule);
        folder.SetAccessControl(folderSecurity);
        var fileSecurity = file.GetAccessControl();
        fileSecurity.AddAccessRule(fileRule);
        file.SetAccessControl(fileSecurity);
        try
        {
            var result = rig.Executor.Execute(plan.Approve());
            Assert.Equal((RowOutcome.Failed, OperationCode.NotAllowed), (result.Outcome, result.Code));
            Assert.True(File.Exists(source));
        }
        finally
        {
            fileSecurity.RemoveAccessRule(fileRule);
            file.SetAccessControl(fileSecurity);
            folderSecurity.RemoveAccessRule(folderRule);
            folder.SetAccessControl(folderSecurity);
        }
    }

    [Fact]
    public void A_real_write_failure_in_the_journal_stops_the_move_and_leaves_the_journal_readable()
    {
        using var rig = new Rig();
        Assert.Equal(OperationCode.Done, rig.Move(rig.Write("ilk.txt", "1")).Code);
        var source = rig.Write("a.txt", "x");
        var plan = rig.Plan(source);
        var length = new FileInfo(rig.JournalPath).Length;

        using (var blocker = new FileStream(rig.JournalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            // A locked range past the end makes the append fail, as a full disk would.
            blocker.Lock(length, 1_000_000);
            var result = rig.Executor.Execute(plan.Approve());
            Assert.Equal((RowOutcome.Failed, OperationCode.JournalUnavailable), (result.Outcome, result.Code));
            blocker.Unlock(length, 1_000_000);
        }

        Assert.True(File.Exists(source));
        Assert.Single(rig.Executor.History());
    }

    [Theory]
    [InlineData("\0\0\0\0\0\0")]
    [InlineData("{\"Id\":\"yarim")]
    public void Torn_tail_after_a_crash_is_cut(string tail)
    {
        using var rig = new Rig();
        rig.Move(rig.Write("a.txt", "x"));
        rig.Journal.Dispose();
        File.AppendAllText(rig.JournalPath, tail);

        Assert.Single(rig.Executor.History());
    }

    [Fact]
    public void Journal_holds_no_file_content()
    {
        using var rig = new Rig();
        rig.Move(rig.Write("a.txt", "COK-GIZLI-ICERIK"));
        rig.Journal.Dispose();
        Assert.DoesNotContain("COK-GIZLI", File.ReadAllText(rig.JournalPath));
    }

    [Fact]
    public void A_file_name_with_an_unpaired_surrogate_keeps_its_exact_name_in_the_journal()
    {
        using var rig = new Rig();
        var source = rig.Write("a\uD800.txt", "x");

        var moved = rig.Move(source);
        output.WriteLine($"{moved.Outcome} {moved.Code}");
        Assert.Equal(OperationCode.Done, moved.Code);
        rig.Journal.Dispose();

        var undo = rig.Executor.PlanUndo(moved.OperationId!.Value);
        Assert.False(undo.Plan!.IsBlocked,
            "undo after restart is blocked: " + string.Join(",", undo.Plan.Issues.Select(i => i.Code)));
    }

    [Fact]
    public void Undo_does_not_go_through_a_junction_that_replaced_the_old_folder()
    {
        using var rig = new Rig();
        var source = rig.Write(Path.Combine("eski", "a.txt"), "x");
        var moved = rig.Move(source);
        var other = rig.Box.Folder("baska-yer");
        Directory.Delete(Path.GetDirectoryName(source)!);
        var link = Path.GetDirectoryName(source)!;
        Sandbox.Junction(link, other);
        try
        {
            var plan = rig.Executor.PlanUndo(moved.OperationId!.Value).Plan!;
            Assert.True(plan.IsBlocked, $"plan shows {plan.TargetPath} but the file would land in {other}");
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void A_failing_catalog_does_not_hide_that_the_file_moved()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var record = rig.Catalog.Reconcile(rig.Scan()).Added.Single();
        rig.Catalog.Changed += (_, _) => throw new InvalidOperationException("subscriber failed");

        MoveResult? result = null;
        var error = Record.Exception(() =>
            result = rig.Executor.Execute(rig.Planner.CreatePlan(record, rig.Target).Approve()));

        Assert.False(File.Exists(source));
        Assert.True(error is null, $"file moved, but Execute threw {error?.GetType().Name}");
    }

    [Fact]
    public void A_file_the_user_moves_back_by_hand_is_seen_on_the_next_scan()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var record = rig.Catalog.Reconcile(rig.Scan()).Added.Single();
        rig.Executor.Execute(rig.Planner.CreatePlan(record, rig.Target).Approve());
        rig.Catalog.Reconcile(rig.Scan());

        File.Move(Path.Combine(rig.Target, "a.txt"), source);
        rig.Catalog.Reconcile(rig.Scan());

        Assert.Equal(source, rig.Catalog.Find(record.Id)!.Path);
    }

    [Fact]
    public void Interrupted_entry_with_a_briefly_locked_file_is_settled_at_a_later_start()
    {
        using var rig = new Rig();
        var source = rig.Write("a.txt", "x");
        var snapshot = rig.Record(source).Snapshot;
        var id = Guid.NewGuid();
        rig.Journal.Write(new JournalEntry(id, Guid.NewGuid(), null, snapshot, Path.Combine(rig.Target, "a.txt"),
            JournalState.Pending, OperationCode.Done, DateTime.UtcNow, null));

        using (File.Open(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            rig.Executor.RecoverInterrupted();
        }

        var review = rig.Executor.RecoverInterrupted();
        Assert.True(review.Count == 0, "nothing moved, yet the entry stays 'needs review' after the lock is gone");
    }

    [Fact]
    public void A_git_repository_appearing_after_the_preview_stops_the_move()
    {
        using var rig = new Rig();
        var source = rig.Write("is.ps1", "x");
        var plan = rig.Plan(source);
        rig.Box.Folder(Path.Combine("inbox", ".git"));

        var result = rig.Executor.Execute(plan.Approve());
        Assert.True(result.Code != OperationCode.Done, "moved out of a repository without the user seeing the warning");
    }
}
