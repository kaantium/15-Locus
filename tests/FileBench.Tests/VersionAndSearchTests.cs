using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Windows.Identity;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;
using Microsoft.Data.Sqlite;

namespace FileBench.Tests;

public sealed class VersionAndSearchTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly WindowsFileProbe _probe = new();
    private readonly ManualClock _clock = new();
    private readonly Collection _north = new(Guid.NewGuid(), "North");
    private readonly Collection _south = new(Guid.NewGuid(), "South");
    private readonly InMemoryFileCatalog _catalog;
    private readonly string _inbox;
    private int _pending;

    public VersionAndSearchTests()
    {
        _inbox = _temp.Folder("inbox");
        _catalog = new InMemoryFileCatalog(_clock, new WindowsFileIdentityProbe());
        _catalog.AddCollection(_north);
        _catalog.AddCollection(_south);
    }

    public void Dispose() => _temp.Dispose();

    private string Database => _temp.At("app", "filebench.db");

    private string At(string name) => Path.Combine(_inbox, name);

    private void Write(string name, string content) => _temp.Write(Path.Combine("inbox", name), content);

    private CatalogChanges Scan(InMemoryFileCatalog? catalog = null)
    {
        var files = Directory.GetFiles(_inbox);
        return (catalog ?? _catalog).Reconcile(new ScanResult(
            _inbox, true, files.Select(f => _probe.Probe(f, true).Snapshot!).ToList(),
            files.ToHashSet(StringComparer.OrdinalIgnoreCase), _pending));
    }

    private FileRecord Linked(string name, InMemoryFileCatalog? catalog = null)
    {
        catalog ??= _catalog;
        Write(name, "version 1");
        var record = Scan(catalog).Added.Single();
        catalog.Link(record.Id, _north.Id);
        return record;
    }

    /// <summary>Saves the way many editors do: a new file takes the old one's place.</summary>
    private void Replace(string name)
    {
        Write("spare.tmp2", "version 2 " + Guid.NewGuid());
        File.Delete(At(name));
        File.Move(At("spare.tmp2"), At(name));
    }

    private int Links(Guid id, InMemoryFileCatalog? catalog = null) => (catalog ?? _catalog).CollectionsOf(id).Count;

    [Fact]
    public void A_replaced_linked_file_asks_and_accept_and_undo_move_only_links()
    {
        var old = Linked("plan.txt");
        Replace("plan.txt");

        var candidate = Scan().Modified.Single();

        Assert.Equal((old.Id, CandidateState.Pending, false), (candidate.Old.Id, candidate.State, candidate.Automatic));
        Assert.Equal(1, Links(old.Id));
        Assert.Equal(0, Links(candidate.New.Id));

        Assert.True(_catalog.AcceptCandidate(candidate.Id));
        Assert.False(_catalog.AcceptCandidate(candidate.Id));
        Assert.False(_catalog.RejectCandidate(candidate.Id));
        Assert.Equal((0, 1), (Links(old.Id), Links(candidate.New.Id)));

        Assert.True(_catalog.UndoCandidate(candidate.Id));
        Assert.False(_catalog.UndoCandidate(candidate.Id));
        Assert.Equal((1, 0), (Links(old.Id), Links(candidate.New.Id)));
        Assert.Equal(CandidateState.Pending, _catalog.Candidates.Single().State);

        Assert.True(_catalog.RejectCandidate(candidate.Id));
        Assert.True(Scan().Modified.Count == 0);
        Assert.Equal((1, 0), (Links(old.Id), Links(candidate.New.Id)));
    }

    [Fact]
    public void A_held_file_asks_and_accept_carries_the_hold()
    {
        Write("a.txt", "1");
        var old = Scan().Added.Single();
        _catalog.SetDisposition(old.Id, FileDisposition.Held);
        Replace("a.txt");
        var candidate = Scan().Modified.Single();

        _catalog.AcceptCandidate(candidate.Id);
        Assert.Equal(FileDisposition.Held, _catalog.Find(candidate.New.Id)!.Disposition);
        _catalog.UndoCandidate(candidate.Id);
        Assert.Equal(FileDisposition.Inbox, _catalog.Find(candidate.New.Id)!.Disposition);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_the_setting_on_a_clear_save_transfers_without_asking(bool byFolder)
    {
        if (byFolder)
        {
            _catalog.SetFolderAutoTransfer(_inbox + Path.DirectorySeparatorChar, true);
        }
        else
        {
            _catalog.SetCollectionAutoTransfer(_north.Id, true);
        }

        var old = Linked("plan.txt");
        Replace("plan.txt");

        var candidate = Scan().Modified.Single();

        Assert.Equal((CandidateState.Transferred, true), (candidate.State, candidate.Automatic));
        Assert.Equal((0, 1), (Links(old.Id), Links(candidate.New.Id)));
        Assert.Equal(byFolder ? _inbox : null, candidate.Scope!.Folder);
        Assert.Equal(byFolder ? [] : [_north], candidate.Scope.Collections);
        Assert.True(_catalog.UndoCandidate(candidate.Id));
        Assert.Equal(1, Links(old.Id));
        Assert.Null(_catalog.Candidates.Single().Scope);
    }

    [Theory]
    [InlineData("other collection without the setting")]
    [InlineData("old file kept under another name")]
    [InlineData("something still being written")]
    [InlineData("long gap")]
    public void With_the_setting_on_any_doubt_still_asks(string doubt)
    {
        _catalog.SetCollectionAutoTransfer(_north.Id, true);
        var old = Linked("plan.txt");
        switch (doubt)
        {
            case "other collection without the setting":
                _catalog.Link(old.Id, _south.Id);
                Replace("plan.txt");
                break;
            case "old file kept under another name":
                File.Move(At("plan.txt"), At("plan_eski.txt"));
                Write("plan.txt", "new");
                break;
            case "something still being written":
                _pending = 1;
                Replace("plan.txt");
                break;
            default:
                File.Delete(At("plan.txt"));
                Scan();
                _clock.Advance(TimeSpan.FromHours(1));
                Write("plan.txt", "much later");
                break;
        }

        var candidate = Scan().Modified.Single();

        Assert.Equal(CandidateState.Pending, candidate.State);
        Assert.Equal(0, Links(candidate.New.Id));
    }

    [Fact]
    public void A_different_name_is_no_candidate()
    {
        _catalog.SetFolderAutoTransfer(_inbox, true);
        Linked("plan.txt");
        File.Delete(At("plan.txt"));
        Write("plan (1).txt", "other");

        Assert.Empty(Scan().Modified);
    }

    [Fact]
    public void Questions_settings_and_notes_survive_a_restart_but_nothing_applies_itself()
    {
        Guid old;
        using (var store = new SqliteStore(Database))
        {
            var first = new InMemoryFileCatalog(store);
            first.AddCollection(_north);
            first.SetFolderAutoTransfer(_inbox, true);
            old = Linked("plan.txt", first).Id;
            first.SetNote(old, "teklif notu");
        }

        // Replaced while closed: asked, although the setting is on.
        Replace("plan.txt");
        Guid candidate;
        using (var store = new SqliteStore(Database))
        {
            var second = new InMemoryFileCatalog(store);
            var found = Scan(second).Modified.Single();
            Assert.Equal(CandidateState.Pending, found.State);
            candidate = found.Id;
        }

        using var again = new SqliteStore(Database);
        var third = new InMemoryFileCatalog(again);
        Assert.True(third.IsFolderAutoTransfer(_inbox));
        Assert.Equal("teklif notu", third.Find(old)!.Note);
        Assert.True(third.AcceptCandidate(candidate));
        Assert.Null(third.StoreError);
    }

    [Theory]
    [InlineData("İSTANBUL", "istanbul")]
    [InlineData("istanbul", "IŞIK")]
    [InlineData("tanb", "ışik")]
    [InlineData("IŞI rapor", "ışık")]
    public void Search_treats_the_four_i_letters_as_one_and_matches_parts(string first, string second)
    {
        Write("İstanbul_Işık raporu.txt", "x");
        Scan();

        Assert.Single(_catalog.Search(first));
        Assert.Single(_catalog.Search(second));
    }

    [Theory]
    [InlineData("isik")]
    [InlineData("cizim")]
    [InlineData("dag")]
    [InlineData("gol")]
    [InlineData("sut")]
    public void Search_keeps_other_Turkish_letters_apart(string query)
    {
        Write("Işık çizim dağ göl süt.txt", "x");
        Scan();

        Assert.Empty(_catalog.Search(query));
    }

    [Fact]
    public void Search_returns_the_matched_parts_of_the_text_as_shown()
    {
        // A decomposed capital I with dot, as some programs write names.
        var name = "I\u0307zmir planı.txt";
        Write(name, "x");
        Scan();

        var hit = _catalog.Search("izmir plani").Single();

        Assert.Equal([new TextSpan(0, 6), new TextSpan(7, 5)], hit.NameSpans);
        Assert.Empty(hit.NoteSpans);
    }

    [Fact]
    public void Search_reads_names_and_notes_but_never_content_and_tells_the_state()
    {
        Write("a.txt", "gizli-kelime");
        var id = Scan().Added.Single().Id;
        Assert.True(_catalog.SetNote(id, "  Kıyı teklifi "));

        var hit = _catalog.Search("kiyi").Single();
        Assert.Equal((FileState.Waiting, 0, new TextSpan(0, 4)), (hit.State, hit.NameSpans.Count, hit.NoteSpans.Single()));
        Assert.Empty(_catalog.Search("gizli"));
        Assert.Empty(_catalog.Search("kiyi yok"));
        Assert.Empty(_catalog.Search("  "));

        _catalog.Link(id, _north.Id);
        Assert.Equal(FileState.InProject, _catalog.Search("kiyi").Single().State);
        _catalog.SetDisposition(id, FileDisposition.Held);
        Assert.Equal(FileState.Held, _catalog.Search("kiyi").Single().State);
        _catalog.SetDisposition(id, FileDisposition.Ignored);
        Assert.Equal(FileState.Ignored, _catalog.Search("kiyi").Single().State);
        File.Delete(At("a.txt"));
        Scan();
        Assert.Equal(FileState.Missing, _catalog.Search("kiyi").Single().State);
    }

    [Fact]
    public void A_note_over_the_limit_is_refused_and_the_old_one_stays()
    {
        Write("a.txt", "x");
        var id = Scan().Added.Single().Id;
        Assert.True(_catalog.SetNote(id, new string('a', 500)));

        Assert.False(_catalog.SetNote(id, new string('b', 501)));

        Assert.Equal(new string('a', 500), _catalog.Find(id)!.Note);
        Assert.Throws<KeyNotFoundException>(() => _catalog.SetNote(Guid.NewGuid(), "x"));
    }

    [Fact]
    public void Ask_later_keeps_the_question_open()
    {
        Linked("plan.txt");
        Replace("plan.txt");
        var candidate = Scan().Modified.Single();

        Assert.True(_catalog.DeferCandidate(candidate.Id));
        Assert.False(_catalog.DeferCandidate(candidate.Id));

        var open = _catalog.Candidates.Single();
        Assert.Equal((CandidateState.Pending, true), (open.State, open.Deferred));
        Assert.True(_catalog.AcceptCandidate(candidate.Id));
    }

    [Fact]
    public void Two_predecessors_are_two_questions_and_undo_of_one_keeps_the_others_answer()
    {
        _catalog.SetFolderAutoTransfer(_inbox, true);
        var first = Linked("plan.txt");
        File.Delete(At("plan.txt"));
        Scan();
        Write("plan.txt", "second");
        _clock.Advance(TimeSpan.FromHours(1));
        var middle = Scan().Added.Single();
        _catalog.Link(middle.Id, _north.Id);
        Replace("plan.txt");

        var found = Scan().Modified;

        Assert.Equal(2, found.Count);
        Assert.All(found, c => Assert.Equal(CandidateState.Pending, c.State));
        var next = found[0].New.Id;
        Assert.All(found, c => Assert.True(_catalog.AcceptCandidate(c.Id)));
        Assert.True(_catalog.UndoCandidate(found.Single(c => c.Old.Id == first.Id).Id));
        Assert.Equal((1, 0, 1), (Links(first.Id), Links(middle.Id), Links(next)));
        Assert.True(_catalog.UndoCandidate(found.Single(c => c.Old.Id == middle.Id).Id));
        Assert.Equal((1, 1, 0), (Links(first.Id), Links(middle.Id), Links(next)));
    }

    [Fact]
    public void A_version_1_database_is_upgraded_and_keeps_its_data()
    {
        Guid id;
        using (var store = new SqliteStore(Database))
        {
            var first = new InMemoryFileCatalog(store);
            first.AddCollection(_north);
            id = Linked("plan.txt", first).Id;
        }

        // Back to the first schema.
        using (var connection = new SqliteConnection($"Data Source={Database};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "ALTER TABLE files DROP COLUMN note; DROP TABLE versions; "
                + "DROP TABLE auto_folders; DROP TABLE auto_collections; PRAGMA user_version = 1";
            command.ExecuteNonQuery();
        }

        using var again = new SqliteStore(Database);
        var upgraded = new InMemoryFileCatalog(again);
        Assert.Null(upgraded.StoreError);
        Assert.Equal((id, "", 1), (upgraded.Files.Single().Id, upgraded.Files.Single().Note, Links(id, upgraded)));
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
