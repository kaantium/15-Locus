using System.Diagnostics;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;
using Xunit.Abstractions;

namespace FileBench.SafetyTests;

/// <summary>
/// A second test process moves fictional files and is killed for real; this process then recovers.
/// The child test does nothing unless FB_CRASH_ROOT is set.
/// </summary>
public sealed class CrashTests(ITestOutputHelper output)
{
    private const string RootVariable = "FB_CRASH_ROOT";
    private const string ModeVariable = "FB_CRASH_MODE";
    private const int LoopFiles = 40;

    [Fact]
    public void Child_process_body()
    {
        var root = Environment.GetEnvironmentVariable(RootVariable);
        if (root is null)
        {
            return;
        }

        var mode = Environment.GetEnvironmentVariable(ModeVariable)!;
        var probe = new WindowsFileProbe();
        if (mode.StartsWith("sql-", StringComparison.Ordinal))
        {
            SqlChild(root, mode[4..]);
            return;
        }

        using var journal = new FileOperationJournal(Path.Combine(root, "app", "journal.jsonl"));
        var planner = new MovePlanner(probe);
        var executor = new MoveExecutor(planner, new Stopping(root, mode), probe, journal);
        var sources = Directory.GetFiles(Path.Combine(root, "inbox")).Order(StringComparer.Ordinal).ToList();
        if (mode == "loop")
        {
            File.WriteAllText(Path.Combine(root, "ready"), "");
        }

        while (true)
        {
            foreach (var source in sources)
            {
                var record = new FileRecord(
                    Guid.NewGuid(), probe.Probe(source, true).Snapshot!, FileDisposition.Inbox, false, DateTime.UtcNow);
                var moved = executor.Execute(planner.CreatePlan(record, Path.Combine(root, "proje")).Approve());
                if (mode == "loop")
                {
                    executor.Execute(executor.PlanUndo(moved.OperationId!.Value).Plan!.Approve());
                }
            }
        }
    }

    [Theory]
    [InlineData("before-move", JournalState.NotMoved)]
    [InlineData("after-move", JournalState.Completed)]
    public void Killed_around_the_rename_is_settled_truthfully(string mode, JournalState expected)
    {
        using var box = new Sandbox();
        box.Write(Path.Combine("inbox", "a.txt"), "icerik");
        box.Folder("proje");

        KillChild(box, mode, delayMs: 0, whileAlive: () =>
        {
            using var second = new FileOperationJournal(box.At("app", "journal.jsonl"));
            Assert.Throws<JournalException>(() => second.Entries);
        });

        var entry = Recover(box);
        Assert.Equal(expected, entry.Single().State);
        AssertExactlyOnce(box, "a.txt", "icerik");
    }

    [Fact]
    public void Killed_while_the_mover_reads_a_large_file_leaves_it_in_place()
    {
        using var box = new Sandbox();
        var source = box.At("inbox", "buyuk.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        using (var big = File.Create(source)) big.SetLength(600_000_000);
        box.Folder("proje");

        KillChild(box, "during-move", delayMs: 250);

        var entry = Recover(box).Single();
        output.WriteLine($"{entry.State} {entry.Code}");
        Assert.Equal(JournalState.NotMoved, entry.State);
        Assert.Equal(600_000_000, new FileInfo(source).Length);
    }

    [Fact]
    public void Killed_at_random_moments_never_loses_or_duplicates_a_file()
    {
        var random = new Random(7);
        var pendingSeen = 0;
        for (var round = 0; round < 12; round++)
        {
            using var box = new Sandbox();
            for (var i = 0; i < LoopFiles; i++)
            {
                box.Write(Path.Combine("inbox", $"d{i:00}.txt"), $"icerik {i}");
            }

            box.Folder("proje");
            KillChild(box, "loop", delayMs: random.Next(30, 700));

            using (var before = new FileOperationJournal(box.At("app", "journal.jsonl")))
            {
                pendingSeen += before.Entries.Count(e => e.State == JournalState.Pending);
            }

            var entries = Recover(box);
            for (var i = 0; i < LoopFiles; i++)
            {
                AssertExactlyOnce(box, $"d{i:00}.txt", $"icerik {i}");
            }

            Assert.DoesNotContain(entries, e => e.State is JournalState.Pending or JournalState.NeedsReview);

            // The journal and the disk agree: a move that was completed and not undone is in the project.
            foreach (var group in entries.Where(e => e.State == JournalState.Completed)
                         .GroupBy(e => Path.GetFileName(e.TargetPath)))
            {
                var moved = group.Last().UndoesId is null;
                Assert.Equal(moved, File.Exists(box.At("proje", group.Key)));
            }

            output.WriteLine($"round {round}: {entries.Count} entries");
        }

        output.WriteLine($"rounds with an unfinished entry: {pendingSeen}");
    }

    private static void SqlChild(string root, string mode)
    {
        var probe = new WindowsFileProbe();
        using var store = new SqliteStore(Path.Combine(root, "app", "filebench.db"));
        var catalog = new InMemoryFileCatalog(store);
        var planner = new MovePlanner(probe);
        var executor = new MoveExecutor(planner, new Stopping(root, mode), probe, store, catalog);
        ScanInbox(root, catalog, probe);
        var records = catalog.Files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        if (mode == "loop")
        {
            File.WriteAllText(Path.Combine(root, "ready"), "");
        }

        while (true)
        {
            foreach (var record in records)
            {
                var moved = executor.Execute(
                    planner.CreatePlan(catalog.Find(record.Id)!, Path.Combine(root, "proje")).Approve());
                if (mode == "loop")
                {
                    executor.Execute(executor.PlanUndo(moved.OperationId!.Value).Plan!.Approve());
                }
            }
        }
    }

    private static void ScanInbox(string root, InMemoryFileCatalog catalog, WindowsFileProbe probe)
    {
        var inbox = Path.Combine(root, "inbox");
        var files = Directory.GetFiles(inbox);
        catalog.Reconcile(new ScanResult(inbox, true, files.Select(f => probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
    }

    [Theory]
    [InlineData("sql-before-move")]
    [InlineData("sql-after-move")]
    [InlineData("sql-loop")]
    public void Killed_with_the_database_keeps_one_truthful_record_per_file(string mode)
    {
        var random = new Random(11);
        var unfinished = 0;
        for (var round = 0; round < (mode == "sql-loop" ? 12 : 1); round++)
        {
            using var box = new Sandbox();
            var count = mode == "sql-loop" ? LoopFiles : 1;
            for (var i = 0; i < count; i++)
            {
                box.Write(Path.Combine("inbox", $"d{i:00}.txt"), $"icerik {i}");
            }

            box.Folder("proje");
            KillChild(box, mode, mode == "sql-loop" ? random.Next(100, 900) : 0, database: "filebench.db");

            using var store = new SqliteStore(box.At("app", "filebench.db"));
            Assert.Null(store.Check());
            unfinished += store.Entries.Count(e => e.State == JournalState.Pending);
            var probe = new WindowsFileProbe();
            var catalog = new InMemoryFileCatalog(store);
            var executor = new MoveExecutor(new MovePlanner(probe), new WindowsFileMover(), probe, store, catalog);
            Assert.Empty(executor.RecoverInterrupted());
            ScanInbox(box.Root, catalog, probe);

            Assert.Equal(count, catalog.Files.Count);
            foreach (var record in catalog.Files)
            {
                AssertExactlyOnce(box, record.Name, $"icerik {int.Parse(record.Name[1..3])}");
                Assert.False(record.IsMissing, record.Path);
                Assert.True(File.Exists(record.Path), "record points at nothing: " + record.Path);
                Assert.Equal(record.Path == box.At("proje", record.Name), record.IsFiled);
            }

            output.WriteLine($"{mode} round {round}: {store.Entries.Count} entries");
        }

        output.WriteLine($"{mode}: unfinished entries seen {unfinished}");
    }

    private static IReadOnlyList<JournalEntry> Recover(Sandbox box)
    {
        var probe = new WindowsFileProbe();
        using var journal = new FileOperationJournal(box.At("app", "journal.jsonl"));
        new MoveExecutor(new MovePlanner(probe), new WindowsFileMover(), probe, journal).RecoverInterrupted();
        return journal.Entries;
    }

    private static void AssertExactlyOnce(Sandbox box, string name, string content)
    {
        var places = new[] { box.At("inbox", name), box.At("proje", name) }.Where(File.Exists).ToList();
        Assert.Equal(content, File.ReadAllText(Assert.Single(places)));
    }

    /// <summary>Starts the child, waits for its signal, kills the process tree it started.</summary>
    private static void KillChild(
        Sandbox box, string mode, int delayMs, Action? whileAlive = null, string database = "journal.jsonl")
    {
        var info = new ProcessStartInfo("dotnet")
        {
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        info.ArgumentList.Add("vstest");
        info.ArgumentList.Add(typeof(CrashTests).Assembly.Location);
        info.ArgumentList.Add($"--Tests:{typeof(CrashTests).FullName}.{nameof(Child_process_body)}");
        info.Environment[RootVariable] = box.Root;
        info.Environment[ModeVariable] = mode;

        using var process = Process.Start(info)!;
        _ = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        try
        {
            var deadline = Stopwatch.StartNew();
            while (!File.Exists(box.At("ready")))
            {
                Assert.False(process.HasExited, "child ended before it signalled");
                Assert.True(deadline.Elapsed < TimeSpan.FromSeconds(90), "child never signalled");
                Thread.Sleep(5);
            }

            Thread.Sleep(delayMs);
            whileAlive?.Invoke();
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }

        // Handles of a killed process are released shortly after it ends.
        var released = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                File.Open(box.At("app", database), FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
                return;
            }
            catch (IOException) when (released.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(50);
            }
        }
    }

    private sealed class Stopping(string root, string mode) : IFileMover
    {
        private readonly WindowsFileMover _inner = new();

        public FileMoveOutcome Move(MoveTicket ticket)
        {
            switch (mode)
            {
                case "before-move":
                    Signal();
                    Thread.Sleep(Timeout.Infinite);
                    break;
                case "during-move":
                    Signal();
                    break;
            }

            var outcome = _inner.Move(ticket);
            if (mode is "after-move" or "during-move")
            {
                if (mode == "after-move")
                {
                    Signal();
                }

                Thread.Sleep(Timeout.Infinite);
            }

            return outcome;
        }

        private void Signal() => File.WriteAllText(Path.Combine(root, "ready"), "");
    }
}
