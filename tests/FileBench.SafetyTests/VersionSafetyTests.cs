using FileBench.Core.Collections;
using FileBench.Core.Files;

namespace FileBench.SafetyTests;

/// <summary>
/// Negative tests for the uncommitted version, note and search rules. Fictional snapshots only: the catalog
/// is in memory, the folder is never touched and no real file is read.
/// </summary>
public sealed class VersionSafetyTests
{
    private const string Folder = @"C:\FB-Fixture\Inbox";
    private static readonly FileIdentity IdA = new(7, 0, 1);
    private static readonly FileIdentity IdB = new(7, 0, 2);

    private static FileSnapshot Snap(string name, FileIdentity? id, string sha) =>
        new(Path.Combine(Folder, name), id, 10, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), sha);

    private static ScanResult Scan(params FileSnapshot[] files) => new(
        Folder, true, files, files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0);

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    /// <summary>A note alone must not let a different file inherit the record (issue 1).</summary>
    [Fact]
    public void A_note_only_record_does_not_pass_its_note_to_a_different_file_at_the_same_path()
    {
        var catalog = new InMemoryFileCatalog(new Clock());
        var first = catalog.Reconcile(Scan(Snap("plan.txt", IdA, "aaa"))).Added.Single();
        Assert.True(catalog.SetNote(first.Id, "Kurgusal not: birinci sürüm"));

        catalog.Reconcile(Scan());
        catalog.Reconcile(Scan(Snap("plan.txt", IdB, "bbb")));

        var current = catalog.Files.Single(f => !f.IsMissing);
        Assert.Equal("", current.Note);
    }

    /// <summary>
    /// Old file moved away to a folder the app does not watch; a same-named newcomer appears in the watched
    /// folder within the window. With folder auto-transfer on, the links must not move without asking (issue 2).
    /// </summary>
    [Fact]
    public void Automatic_transfer_does_not_hand_links_of_a_file_that_moved_elsewhere_to_a_newcomer()
    {
        var clock = new Clock();
        var catalog = new InMemoryFileCatalog(clock);
        var north = new Collection(Guid.NewGuid(), "North");
        catalog.AddCollection(north);
        catalog.SetFolderAutoTransfer(Folder, true);

        var old = catalog.Reconcile(Scan(Snap("plan.txt", IdA, "aaa"))).Added.Single();
        catalog.Link(old.Id, north.Id);

        catalog.Reconcile(Scan());
        clock.Advance(TimeSpan.FromSeconds(30));
        var changes = catalog.Reconcile(Scan(Snap("plan.txt", IdB, "bbb")));

        var candidate = Assert.Single(changes.Modified);
        Assert.False(candidate.Automatic);
        Assert.Single(catalog.CollectionsOf(old.Id));
        Assert.Empty(catalog.CollectionsOf(candidate.New.Id));
    }

    /// <summary>Search must not throw on characters NTFS allows (issue 3). Expected: no exception.</summary>
    [Theory]
    [InlineData("a\uFFFFb.txt", "", "a")]
    [InlineData("plan.txt", "a\uFFFF", "a")]
    [InlineData("plan.txt", "\uD800 nota", "nota")]
    [InlineData("plan.txt", "", "\uFFFF")]
    [InlineData("x\uD800.txt", "", "x")]
    [InlineData("a\uFFFEb.txt", "", "a")]
    [InlineData("plan.txt", "a\uFFFE", "a")]
    [InlineData("plan.txt", "", "\uFFFE")]
    public void Search_does_not_throw_on_unusual_characters(string name, string note, string query)
    {
        var catalog = new InMemoryFileCatalog(new Clock());
        var record = catalog.Reconcile(Scan(Snap(name, IdA, "aaa"))).Added.Single();
        if (note.Length > 0)
        {
            Assert.True(catalog.SetNote(record.Id, note));
        }

        var exception = Record.Exception(() => catalog.Search(query));

        Assert.Null(exception);
    }
}
