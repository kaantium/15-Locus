using System.Security.Cryptography;
using System.Text;
using FileBench.App.Services;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace FileBench.SafetyTests;

/// <summary>One "run" of the application over a throwaway folder: database, catalog, executor.</summary>
internal sealed class Run : IDisposable
{
    public Run(Sandbox box, IFileMover? mover = null)
    {
        Box = box;
        Store = new SqliteStore(box.At("app", "filebench.db"));
        Catalog = new InMemoryFileCatalog(Store);
        Executor = new MoveExecutor(new MovePlanner(Probe), mover ?? new WindowsFileMover(), Probe, Store, Catalog);
    }

    public static readonly Guid Project = Guid.Parse("7b1f6c2e-0d3a-4b8e-9a51-2c6f1e4d8a10");

    public Sandbox Box { get; }
    public WindowsFileProbe Probe { get; } = new();
    public SqliteStore Store { get; }
    public InMemoryFileCatalog Catalog { get; }
    public MoveExecutor Executor { get; }

    public void Scan()
    {
        var inbox = Box.At("inbox");
        var files = Directory.GetFiles(inbox);
        Catalog.Reconcile(new ScanResult(inbox, true, files.Select(f => Probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
    }

    public FileRecord At(string name) => Catalog.Files.Single(f => !f.IsMissing && f.Name == name);

    public FileRecord Linked(string name)
    {
        Scan();
        Catalog.AddCollection(new Collection(Project, "Kuzey"));
        var record = At(name);
        Catalog.Link(record.Id, Project);
        return record;
    }

    public MovePlan Plan(FileRecord record) =>
        new MovePlanner(Probe).CreatePlan(record, Box.At("proje"));

    public void Dispose() => Store.Dispose();
}

public sealed class StoreSafetyTests(ITestOutputHelper output)
{
    private static Sandbox Fresh()
    {
        var box = new Sandbox();
        box.Folder("inbox");
        box.Folder("proje");
        return box;
    }

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void Another_file_at_the_old_path_after_restart_does_not_take_the_link()
    {
        using var box = Fresh();
        var path = box.Write(Path.Combine("inbox", "plan.txt"), "surum 1");
        Guid id;
        using (var first = new Run(box)) id = first.Linked("plan.txt").Id;

        File.Move(path, box.At("uzak.txt"));
        box.Write(Path.Combine("inbox", "plan.txt"), "bambaska icerik");
        using var second = new Run(box);
        second.Scan();

        Assert.Empty(second.Catalog.CollectionsOf(second.At("plan.txt").Id));
        Assert.Single(second.Catalog.CollectionsOf(id));
        Assert.True(second.Catalog.Find(id)!.IsMissing);
    }

    [Fact]
    public void Save_with_backup_while_closed_does_not_move_the_link_to_the_backup()
    {
        using var box = Fresh();
        var path = box.Write(Path.Combine("inbox", "plan.txt"), "surum 1");
        using (var first = new Run(box)) first.Linked("plan.txt");

        File.Move(path, box.At("inbox", "plan.bak"));
        box.Write(Path.Combine("inbox", "plan.txt"), "surum 2 ek");
        using var second = new Run(box);
        second.Scan();

        Assert.Empty(second.Catalog.CollectionsOf(second.At("plan.bak").Id));
    }

    [Fact]
    public void A_deleted_linked_file_stays_missing_and_a_newcomer_is_unlinked_after_restart()
    {
        using var box = Fresh();
        var path = box.Write(Path.Combine("inbox", "a.txt"), "eski");
        using (var first = new Run(box)) first.Linked("a.txt");
        File.Delete(path);
        using (var second = new Run(box)) second.Scan();
        box.Write(Path.Combine("inbox", "a.txt"), "yeni");
        using var third = new Run(box);
        third.Scan();

        Assert.Empty(third.Catalog.CollectionsOf(third.At("a.txt").Id));
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("foreign")]
    [InlineData("newer")]
    [InlineData("truncated")]
    [InlineData("bad-value")]
    public void A_database_that_cannot_be_used_is_left_byte_for_byte_and_nothing_moves(string kind)
    {
        using var box = Fresh();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "x");
        var db = box.At("app", "filebench.db");
        Directory.CreateDirectory(box.At("app"));
        if (kind is "garbage") File.WriteAllText(db, new string('z', 5000));
        else if (kind is "foreign") Sql(db, "CREATE TABLE mine (x); INSERT INTO mine VALUES (1)");
        else
        {
            using (var first = new Run(box)) first.Linked("a.txt");
            if (kind is "newer") Sql(db, "PRAGMA user_version = 99");
            if (kind is "bad-value") Sql(db, "UPDATE files SET disposition = 'Uydurma'");
            if (kind is "truncated")
            {
                using var stream = File.Open(db, FileMode.Open);
                stream.SetLength(stream.Length / 2 + 100);
            }
        }

        var before = Sha(db);
        using (var run = new Run(box))
        {
            Assert.NotNull(run.Catalog.StoreError);
            run.Scan();
            var result = run.Executor.Execute(run.Plan(run.At("a.txt")).Approve());
            output.WriteLine($"{kind}: {run.Catalog.StoreError} {result.Code}");
            Assert.Equal(OperationCode.JournalUnavailable, result.Code);
            Assert.Throws<JournalException>(() => run.Executor.RecoverInterrupted());
        }

        Assert.True(File.Exists(source));
        Assert.Equal(before, Sha(db));
    }

    private static void Sql(string db, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={db};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Theory]
    [InlineData("read-only")]
    [InlineData("held")]
    public void A_locked_or_read_only_database_moves_nothing_and_is_unchanged(string kind)
    {
        using var box = Fresh();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "x");
        using (var first = new Run(box)) first.Linked("a.txt");
        var db = box.At("app", "filebench.db");
        var before = Sha(db);
        var holder = kind == "held" ? File.Open(db, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        if (holder is null) File.SetAttributes(db, FileAttributes.ReadOnly);

        using (var run = new Run(box))
        {
            run.Scan();
            var result = run.Executor.Execute(run.Plan(run.At("a.txt")).Approve());
            output.WriteLine($"{kind}: {run.Catalog.StoreError} {result.Code}");
            Assert.Equal(OperationCode.JournalUnavailable, result.Code);
        }

        holder?.Dispose();
        File.SetAttributes(db, FileAttributes.Normal);
        Assert.True(File.Exists(source));
        Assert.Equal(before, Sha(db));
    }

    [Fact]
    public void A_second_instance_writes_nothing_and_cannot_move()
    {
        using var box = Fresh();
        box.Write(Path.Combine("inbox", "a.txt"), "x");
        using var first = new Run(box);
        var record = first.Linked("a.txt");
        var second = new Run(box);
        Assert.Equal(StoreError.InUse, second.Catalog.StoreError);
        second.Scan();
        Assert.Equal(OperationCode.JournalUnavailable,
            second.Executor.Execute(second.Plan(second.At("a.txt")).Approve()).Code);

        first.Dispose();
        // Even after the first one has gone, the stale second instance must not write over its work.
        second.Catalog.SetDisposition(second.At("a.txt").Id, FileDisposition.Ignored);
        second.Dispose();

        using var third = new Run(box);
        Assert.Equal(record.Id, Assert.Single(third.Catalog.Files).Id);
        Assert.Single(third.Catalog.CollectionsOf(record.Id));
    }

    [Fact]
    public void A_write_failure_stops_the_move_and_keeps_the_database()
    {
        using var box = Fresh();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "x");
        using (var run = new Run(box))
        {
            var record = run.Linked("a.txt");
            var plan = run.Plan(record);
            using (var blocker = Open(box))
            {
                blocker.Lock(0, 0x3FFFFFFF);
                var result = run.Executor.Execute(plan.Approve());
                output.WriteLine(result.Code.ToString());
                Assert.Equal(OperationCode.JournalUnavailable, result.Code);
                blocker.Unlock(0, 0x3FFFFFFF);
            }

            Assert.True(File.Exists(source));
        }

        using var again = new Run(box);
        Assert.Null(again.Catalog.StoreError);
        Assert.Single(again.Catalog.CollectionsOf(Assert.Single(again.Catalog.Files).Id));
    }

    [Fact]
    public void A_write_failure_after_the_rename_is_settled_at_the_next_start()
    {
        using var box = Fresh();
        box.Write(Path.Combine("inbox", "a.txt"), "x");
        FileStream? blocker = null;
        Guid id;
        using (var run = new Run(box, new After(() =>
               {
                   blocker = Open(box);
                   blocker.Lock(0, 0x3FFFFFFF);
               })))
        {
            var record = run.Linked("a.txt");
            id = record.Id;
            var result = run.Executor.Execute(run.Plan(record).Approve());
            output.WriteLine($"{result.Code} incomplete={result.JournalIncomplete} store={run.Catalog.StoreError}");
            Assert.True(result.JournalIncomplete);
            blocker!.Unlock(0, 0x3FFFFFFF);
            blocker.Dispose();
        }

        using var next = new Run(box);
        Assert.Empty(next.Executor.RecoverInterrupted());
        next.Scan();
        var moved = Assert.Single(next.Catalog.Files);
        Assert.Equal((id, box.At("proje", "a.txt"), true, false), (moved.Id, moved.Path, moved.IsFiled, moved.IsMissing));
        Assert.True(next.Executor.History().Single().CanUndo);
    }

    private static FileStream Open(Sandbox box) => new(
        box.At("app", "filebench.db"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private sealed class After(Action then) : IFileMover
    {
        public FileMoveOutcome Move(MoveTicket ticket)
        {
            var outcome = new WindowsFileMover().Move(ticket);
            then();
            return outcome;
        }
    }

    [Fact]
    public void Database_holds_no_file_content()
    {
        using var box = Fresh();
        box.Write(Path.Combine("inbox", "a.txt"), "COK-GIZLI-ICERIK-9731");
        using (var run = new Run(box))
        {
            var record = run.Linked("a.txt");
            run.Executor.Execute(run.Plan(record).Approve());
        }

        foreach (var file in Directory.GetFiles(box.At("app")))
        {
            var bytes = File.ReadAllBytes(file);
            foreach (var encoding in new[] { Encoding.UTF8, Encoding.Unicode })
            {
                Assert.Equal(-1, bytes.AsSpan().IndexOf(encoding.GetBytes("COK-GIZLI")));
            }
        }
    }

    [Fact]
    public void Old_journal_is_imported_once_and_left_in_place()
    {
        using var box = Fresh();
        var jsonl = box.At("app", "journal.jsonl");
        var probe = new WindowsFileProbe();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "x");
        var record = new FileRecord(Guid.NewGuid(), probe.Probe(source, true).Snapshot!, FileDisposition.Inbox, false, default);
        using (var journal = new FileOperationJournal(jsonl))
        {
            var old = new MoveExecutor(new MovePlanner(probe), new WindowsFileMover(), probe, journal);
            old.Execute(new MovePlanner(probe).CreatePlan(record, box.At("proje")).Approve());
        }

        var before = Sha(jsonl);
        using var run = new Run(box);
        using (var earlier = new FileOperationJournal(jsonl)) Assert.True(run.Store.Import(earlier));
        using (var earlier = new FileOperationJournal(jsonl)) Assert.False(run.Store.Import(earlier));
        Assert.True(run.Executor.History().Single().CanUndo);
        Assert.Equal(before, Sha(jsonl));
    }

    [Fact]
    public void A_damaged_old_journal_does_not_block_a_database_that_already_has_entries()
    {
        using var box = Fresh();
        box.Write(Path.Combine("inbox", "a.txt"), "x");
        using var run = new Run(box);
        run.Executor.Execute(run.Plan(run.Linked("a.txt")).Approve());
        var jsonl = box.Write(Path.Combine("app", "journal.jsonl"), "bozuk\n");

        using var earlier = new FileOperationJournal(jsonl);
        Assert.Null(Record.Exception(() => run.Store.Import(earlier)));
    }
}

public sealed class ScopeSafetyTests
{
    private static bool Contains(string root, string source, string target)
    {
        var probe = new WindowsFileProbe();
        var record = new FileRecord(Guid.NewGuid(), probe.Probe(source, true).Snapshot!, FileDisposition.Inbox, false, default);
        return new MoveScope(root, probe).Contains(new MovePlanner(probe).CreatePlan(record, target));
    }

    [Fact]
    public void Targets_outside_the_sample_folder_are_refused_however_they_are_written()
    {
        using var box = new Sandbox();
        var root = box.Folder("demo");
        var source = box.Write(Path.Combine("demo", "inbox", "a.txt"), "x");
        var outside = box.Folder("dis");
        var sibling = box.Folder("demo2");
        var inside = box.Folder(Path.Combine("demo", "proje"));
        var link = box.At("demo", "baglanti");
        Sandbox.Junction(link, outside);
        try
        {
            Assert.True(Contains(root, source, inside));
            Assert.True(Contains(root, source, inside.ToUpperInvariant()));
            Assert.True(Contains(root.ToUpperInvariant(), source, inside));
            Assert.False(Contains(root, source, outside));
            Assert.False(Contains(root, source, sibling));
            Assert.False(Contains(root, source, Path.Combine(inside, "..", "..", "dis")));
            Assert.False(Contains(root, source, link));
            Assert.False(Contains(root, source, @"\\?\" + outside));
            Assert.False(Contains(root, source, @"\\localhost\" + outside[0] + "$" + outside[2..]));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void Short_names_never_widen_the_sample_folder()
    {
        using var box = new Sandbox();
        var root = box.Folder("ornek calisma klasoru");
        var source = box.Write(Path.Combine("ornek calisma klasoru", "inbox", "a.txt"), "x");
        var outside = box.Folder("disaridaki uzun klasor");
        var link = box.At("ornek calisma klasoru", "cok uzun baglanti adi");
        Sandbox.Junction(link, outside);
        try
        {
            Assert.False(Contains(root, source, Short(outside)));
            Assert.False(Contains(root, source, Short(link)));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string path, StringBuilder buffer, uint length);

    private static string Short(string path)
    {
        var buffer = new StringBuilder(1000);
        GetShortPathNameW(path, buffer, 1000);
        return buffer.ToString();
    }

    [Fact]
    public void A_source_reached_through_a_junction_out_of_the_sample_folder_is_refused()
    {
        using var box = new Sandbox();
        var root = box.Folder("demo");
        var inside = box.Folder(Path.Combine("demo", "proje"));
        box.Write(Path.Combine("dis", "a.txt"), "x");
        var inbox = box.At("demo", "inbox");
        Sandbox.Junction(inbox, box.At("dis"));
        try
        {
            Assert.False(Contains(root, Path.Combine(inbox, "a.txt"), inside));
        }
        finally
        {
            Directory.Delete(inbox);
        }
    }
}
