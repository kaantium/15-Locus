using FileBench.Core.Collections;
using FileBench.Core.Files;

namespace FileBench.Tests;

public sealed class CatalogTests
{
    private const string Folder = @"C:\inbox";
    private readonly InMemoryFileCatalog _catalog = new();
    private readonly Collection _collection = new(Guid.NewGuid(), "A");

    public CatalogTests() => _catalog.AddCollection(_collection);

    private static FileSnapshot Snap(string name, ulong? id, string hash = "h", long size = 1) => new(
        Path.Combine(Folder, name), id is { } value ? new FileIdentity(1, 0, value) : null, size, default, hash);

    private CatalogChanges Scan(params FileSnapshot[] files) => Scan(files, []);

    private CatalogChanges Scan(FileSnapshot[] ready, string[] unready) => _catalog.Reconcile(new ScanResult(
        Folder, true, ready,
        ready.Select(f => f.Path).Concat(unready.Select(n => Path.Combine(Folder, n)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase),
        unready.Length));

    [Fact]
    public void The_same_file_is_listed_once()
    {
        Assert.Single(Scan(Snap("a", 1)).Added);

        Assert.True(Scan(Snap("a", 1)).IsEmpty);
        Assert.Single(_catalog.Files);
    }

    [Fact]
    public void Rename_keeps_the_record_and_its_links_but_a_copy_is_new()
    {
        Scan(Snap("a", 1));
        var id = _catalog.Files[0].Id;
        _catalog.Link(id, _collection.Id);

        Scan(Snap("b", 1));
        var added = Scan(Snap("b", 1), Snap("copy", 2)).Added;

        Assert.Equal("b", _catalog.Find(id)!.Name);
        Assert.NotEqual(id, Assert.Single(added).Id);
        Assert.Single(_catalog.CollectionsOf(id));
        Assert.Empty(_catalog.CollectionsOf(added[0].Id));
    }

    [Fact]
    public void Hard_links_make_one_row_and_stay_on_the_known_path()
    {
        Scan(Snap("a", 1));
        var id = _catalog.Files[0].Id;

        var changes = Scan(Snap("b", 1), Snap("a", 1));

        Assert.True(changes.IsEmpty);
        Assert.Equal("a", Assert.Single(_catalog.Files).Name);
        Assert.Equal(id, _catalog.Files[0].Id);
    }

    [Fact]
    public void A_different_file_at_the_same_path_reuses_a_record_without_user_choices()
    {
        Scan(Snap("a", 1, "old"));
        var id = _catalog.Files[0].Id;

        Scan(Snap("a", 2, "new"));

        var record = Assert.Single(_catalog.Files);
        Assert.Equal(id, record.Id);
        Assert.Equal("new", record.Snapshot.Sha256);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_different_file_does_not_inherit_links_or_a_hold(bool linked)
    {
        Scan(Snap("a", 1, "old"));
        var id = _catalog.Files[0].Id;
        if (linked)
        {
            _catalog.Link(id, _collection.Id);
        }
        else
        {
            _catalog.SetDisposition(id, FileDisposition.Held);
        }

        var changes = Scan(Snap("a", 2, "new"));

        Assert.True(_catalog.Find(id)!.IsMissing);
        var added = Assert.Single(changes.Added);
        Assert.Equal(FileDisposition.Inbox, added.Disposition);
        Assert.Empty(_catalog.CollectionsOf(added.Id));
        Assert.Equal(linked ? 1 : 0, _catalog.CollectionsOf(id).Count);
    }

    [Fact]
    public void A_renamed_file_keeps_its_link_when_a_new_file_takes_the_old_name()
    {
        Scan(Snap("a", 1, "old"));
        var id = _catalog.Files[0].Id;
        _catalog.Link(id, _collection.Id);

        var added = Assert.Single(Scan(Snap("a", 2, "new"), Snap("a_v1", 1, "old")).Added);

        Assert.Equal("a_v1", _catalog.Find(id)!.Name);
        Assert.Equal("a", added.Name);
        Assert.Empty(_catalog.CollectionsOf(added.Id));
    }

    [Theory]
    [InlineData("a.txt.bak", true)]
    [InlineData("a.bak", true)]
    [InlineData("a.txt~", false)]
    public void A_link_does_not_follow_a_backup_made_while_saving(string backup, bool linked)
    {
        Scan(Snap("a.txt", 1, "old"));
        var id = _catalog.Files[0].Id;
        if (linked)
        {
            _catalog.Link(id, _collection.Id);
        }

        Scan(Snap("a.txt", 2, "new"), Snap(backup, 1, "old"));
        Scan(Snap("a.txt", 2, "new"), Snap(backup, 1, "old"));

        var saved = _catalog.Files.Single(f => !f.IsMissing && f.Name == "a.txt");
        var kept = _catalog.Files.Single(f => !f.IsMissing && f.Name == backup);
        Assert.Empty(_catalog.CollectionsOf(kept.Id));
        Assert.Empty(_catalog.CollectionsOf(saved.Id));
        Assert.Equal(linked ? 3 : 2, _catalog.Files.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_renamed_backup_keeps_its_own_record(bool goneFirst)
    {
        Scan(Snap("a.txt", 1, "old"));
        var original = _catalog.Files[0].Id;
        _catalog.Link(original, _collection.Id);
        Scan(Snap("a.txt", 2, "new"), Snap("a.bak", 1, "old"));
        var backup = _catalog.Files.Single(f => f.Name == "a.bak").Id;
        _catalog.SetDisposition(backup, FileDisposition.Ignored);
        if (goneFirst)
        {
            Scan(Snap("a.txt", 2, "new"));
        }

        Scan(Snap("a.txt", 2, "new"), Snap("archive.txt", 1, "old"));

        var renamed = _catalog.Find(backup)!;
        Assert.Equal("archive.txt", renamed.Name);
        Assert.Equal(FileDisposition.Ignored, renamed.Disposition);
        Assert.True(_catalog.Find(original)!.IsMissing);
    }

    [Fact]
    public void A_failed_scan_marks_nothing_missing()
    {
        Scan(Snap("a", 1));

        var changes = _catalog.Reconcile(new ScanResult(Folder, false, [], new HashSet<string>(), 0));

        Assert.True(changes.IsEmpty);
        Assert.False(_catalog.Files[0].IsMissing);
    }

    [Fact]
    public void A_file_that_is_not_ready_is_left_alone()
    {
        Scan(Snap("a", 1));

        Assert.True(Scan([], ["a"]).IsEmpty);
        Assert.False(_catalog.Files[0].IsMissing);
    }

    [Fact]
    public void A_removed_file_is_missing_and_returns_to_the_same_record()
    {
        Scan(Snap("a", 1));
        var id = _catalog.Files[0].Id;
        _catalog.SetDisposition(id, FileDisposition.Held);

        Assert.Single(Scan().Missing);
        Scan(Snap("a", 1));

        var record = Assert.Single(_catalog.Files);
        Assert.False(record.IsMissing);
        Assert.Equal(FileDisposition.Held, record.Disposition);
    }

    [Fact]
    public void Without_identity_a_rename_is_followed_by_content_only_when_unambiguous()
    {
        Scan(Snap("a", null, "one"), Snap("x", null, "two"), Snap("y", null, "two"));
        var a = _catalog.Files.Single(f => f.Name == "a").Id;

        var changes = Scan(Snap("b", null, "one"), Snap("z", null, "two"));

        Assert.Equal("b", _catalog.Find(a)!.Name);
        Assert.Equal("z", Assert.Single(changes.Added).Name);
        Assert.Equal(2, changes.Missing.Count);
    }

    [Fact]
    public void Linking_twice_or_to_something_unknown()
    {
        Scan(Snap("a", 1));
        var id = _catalog.Files[0].Id;

        Assert.True(_catalog.Link(id, _collection.Id));
        Assert.False(_catalog.Link(id, _collection.Id));
        Assert.Throws<KeyNotFoundException>(() => _catalog.Link(Guid.NewGuid(), _collection.Id));
        Assert.Throws<KeyNotFoundException>(() => _catalog.Link(id, Guid.NewGuid()));
        Assert.True(_catalog.Unlink(id, _collection.Id));
        Assert.False(_catalog.Unlink(id, _collection.Id));
        Assert.Throws<KeyNotFoundException>(() => _catalog.SetDisposition(Guid.NewGuid(), FileDisposition.Held));
    }
}
