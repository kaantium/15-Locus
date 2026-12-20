using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;
using Microsoft.Data.Sqlite;

namespace FileBench.Tests;

public sealed class SqliteStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly WindowsFileProbe _probe = new();
    private readonly Collection _project = new(Guid.NewGuid(), "North");
    private readonly List<SqliteStore> _stores = [];
    private readonly string _inbox;

    public SqliteStoreTests() => _inbox = _temp.Folder("inbox");

    private string Database => _temp.At("app", "filebench.db");

    public void Dispose()
    {
        _stores.ForEach(s => s.Dispose());
        _temp.Dispose();
    }

    /// <summary>Closes what is open, as a restart would.</summary>
    private SqliteStore Restart()
    {
        _stores.ForEach(s => s.Dispose());
        return Another();
    }

    private SqliteStore Another()
    {
        var store = new SqliteStore(Database);
        _stores.Add(store);
        return store;
    }

    private ScanResult Scan()
    {
        var files = Directory.GetFiles(_inbox);
        return new ScanResult(_inbox, true, files.Select(f => _probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), 0);
    }

    private FileRecord Linked(InMemoryFileCatalog catalog, string name, string content)
    {
        var path = _temp.Write(Path.Combine("inbox", name), content);
        catalog.AddCollection(_project);
        var record = catalog.Reconcile(Scan()).Added.Single(r => r.Path == path);
        catalog.Link(record.Id, _project.Id);
        catalog.SetDisposition(record.Id, FileDisposition.Held);
        return catalog.Find(record.Id)!;
    }

    [Fact]
    public void The_catalog_comes_back_and_the_first_scan_changes_nothing()
    {
        var catalog = new InMemoryFileCatalog(Restart());
        var record = Linked(catalog, "a\uD800.txt", "content");
        var other = Linked(catalog, "b.txt", "other");
        catalog.Unlink(other.Id, _project.Id);
        catalog.AddCollection(_project with { Name = "Renamed" });

        var restored = new InMemoryFileCatalog(Restart());

        Assert.Null(restored.StoreError);
        Assert.Equal(catalog.Files, restored.Files);
        Assert.Equal("Renamed", restored.Collections.Single().Name);
        Assert.Single(restored.CollectionsOf(record.Id));
        Assert.Empty(restored.CollectionsOf(other.Id));
        Assert.True(restored.Reconcile(Scan()).IsEmpty);
    }

    [Fact]
    public void After_a_restart_the_link_follows_its_file_and_not_the_name()
    {
        var record = Linked(new InMemoryFileCatalog(Restart()), "a.txt", "content");
        Restart().Dispose();
        File.Move(Path.Combine(_inbox, "a.txt"), Path.Combine(_inbox, "renamed.txt"));
        _temp.Write(Path.Combine("inbox", "a.txt"), "unrelated");

        var restored = new InMemoryFileCatalog(Restart());
        restored.Reconcile(Scan());

        Assert.Equal("renamed.txt", restored.Find(record.Id)!.Name);
        var newcomer = restored.Files.Single(f => f.Name == "a.txt");
        Assert.Empty(restored.CollectionsOf(newcomer.Id));
    }

    [Fact]
    public void A_replaced_file_does_not_inherit_the_link_after_a_restart()
    {
        var record = Linked(new InMemoryFileCatalog(Restart()), "a.txt", "content");
        Restart().Dispose();
        _temp.Write("spare", "unrelated");
        File.Delete(Path.Combine(_inbox, "a.txt"));
        File.Move(_temp.At("spare"), Path.Combine(_inbox, "a.txt"));

        var restored = new InMemoryFileCatalog(Restart());
        var added = restored.Reconcile(Scan()).Added.Single();

        Assert.Empty(restored.CollectionsOf(added.Id));
        Assert.True(restored.Find(record.Id)!.IsMissing);
    }

    [Fact]
    public void Moves_and_undo_work_through_the_database_across_restarts()
    {
        var target = _temp.Folder("project");
        var store = Restart();
        var catalog = new InMemoryFileCatalog(store);
        var record = Linked(catalog, "a.txt", "content");
        var planner = new MovePlanner(_probe);
        var id = new MoveExecutor(planner, new WindowsFileMover(), _probe, store, catalog)
            .Execute(planner.CreatePlan(record, target).Approve()).OperationId!.Value;

        store = Restart();
        var restored = new InMemoryFileCatalog(store);
        var executor = new MoveExecutor(planner, new WindowsFileMover(), _probe, store, restored);

        Assert.True(restored.Find(record.Id)!.IsFiled);
        Assert.NotNull(store.Entries.Single().SourceFolderPath);
        var back = executor.Execute(executor.PlanUndo(id).Plan!.Approve());
        Assert.Equal(RowOutcome.Completed, back.Outcome);
        Assert.Equal(record.Path, restored.Find(record.Id)!.Path);
        Assert.Single(restored.CollectionsOf(record.Id));
    }

    [Fact]
    public void A_catalog_that_missed_a_move_is_brought_up_to_date()
    {
        var target = _temp.Folder("project");
        var store = Restart();
        var record = Linked(new InMemoryFileCatalog(store), "a.txt", "content");
        var planner = new MovePlanner(_probe);

        // No recorder: the application closed before the catalog heard of the move.
        new MoveExecutor(planner, new WindowsFileMover(), _probe, store)
            .Execute(planner.CreatePlan(record, target).Approve());
        store = Restart();
        var restored = new InMemoryFileCatalog(store);

        new MoveExecutor(planner, new WindowsFileMover(), _probe, store, restored).RecoverInterrupted();

        var moved = restored.Find(record.Id)!;
        Assert.Equal((Path.Combine(target, "a.txt"), true), (moved.Path, moved.IsFiled));
    }

    [Fact]
    public void A_second_instance_can_neither_save_nor_move()
    {
        var first = Restart();
        Assert.Null(first.Check());
        var second = Another();

        Assert.Equal(StoreError.InUse, second.Check());
        Assert.Equal(StoreError.InUse, new InMemoryFileCatalog(second).StoreError);
        Assert.Equal(StoreError.InUse, Assert.Throws<JournalException>(() => second.Entries).Error);
    }

    [Theory]
    [InlineData("not a database, but long enough to be read as a header. 0123456789012345678901234567890123456789", null, StoreError.Corrupt)]
    [InlineData(null, "PRAGMA user_version = 2", StoreError.NewerVersion)]
    [InlineData(null, "PRAGMA application_id = 7", StoreError.Corrupt)]
    [InlineData(null, "UPDATE files SET disposition = 'Nonsense'", StoreError.Corrupt)]
    public void A_database_that_cannot_be_used_is_left_as_it_is(string? text, string? damage, StoreError expected)
    {
        if (text is not null)
        {
            _temp.Write(Path.Combine("app", "filebench.db"), text);
        }
        else
        {
            Linked(new InMemoryFileCatalog(Restart()), "a.txt", "content");
            Restart().Dispose();
            using var connection = new SqliteConnection($"Data Source={Database};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = damage;
            command.ExecuteNonQuery();
        }

        var before = File.ReadAllBytes(Database);
        var store = Restart();
        var catalog = new InMemoryFileCatalog(store);
        catalog.AddCollection(_project);

        Assert.Equal(expected, catalog.StoreError);
        if (damage?.StartsWith("UPDATE") != true)
        {
            var planner = new MovePlanner(_probe);
            var source = _temp.Write("s.txt", "x");
            var record = new FileRecord(Guid.NewGuid(), _probe.Probe(source, true).Snapshot!,
                FileDisposition.Inbox, false, default);
            var result = new MoveExecutor(planner, new WindowsFileMover(), _probe, store)
                .Execute(planner.CreatePlan(record, _temp.Folder("project")).Approve());
            Assert.Equal(OperationCode.JournalUnavailable, result.Code);
            Assert.True(File.Exists(source));
        }

        store.Dispose();
        Assert.Equal(before, File.ReadAllBytes(Database));
    }

    [Fact]
    public void A_failed_save_is_reported_and_made_good_by_the_next()
    {
        var failing = new FailingStore(Restart()) { Fail = true };
        var catalog = new InMemoryFileCatalog(failing);
        catalog.AddCollection(_project);
        Assert.Equal(StoreError.Unavailable, catalog.StoreError);

        failing.Fail = false;
        catalog.AddCollection(new Collection(Guid.NewGuid(), "South"));

        Assert.Null(catalog.StoreError);
        Assert.Equal(2, new InMemoryFileCatalog(Restart()).Collections.Count);
    }

    [Fact]
    public void An_earlier_journal_is_taken_over_once()
    {
        using var earlier = new FileOperationJournal(_temp.At("app", "journal.jsonl"));
        var entry = new JournalEntry(Guid.NewGuid(), Guid.NewGuid(), null,
            new FileSnapshot(@"C:\x\a", null, 1, DateTime.UtcNow, "AB"), @"C:\y\a",
            JournalState.Pending, OperationCode.Done, DateTime.UtcNow, null);
        earlier.Write(entry);
        var store = Restart();

        Assert.True(store.Import(earlier));
        Assert.False(store.Import(earlier));
        Assert.Equal(entry, Restart().Entries.Single());
    }

    private sealed class FailingStore(ICatalogStore inner) : ICatalogStore
    {
        public bool Fail { get; set; }

        public CatalogState Load() => inner.Load();

        public void Save(CatalogState state)
        {
            if (Fail)
            {
                throw new StoreException(StoreError.Unavailable);
            }

            inner.Save(state);
        }
    }
}
