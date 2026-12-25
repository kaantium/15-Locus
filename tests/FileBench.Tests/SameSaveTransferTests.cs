using FileBench.Core.Collections;
using FileBench.Core.Files;

namespace FileBench.Tests;

/// <summary>
/// Positive case for automatic transfer: a same-path replacement inside the watched folder, observed in one scan.
/// Fictional snapshots and an in-memory catalog only; no real folder or file is touched.
/// </summary>
public sealed class SameSaveTransferTests
{
    private const string Folder = @"C:\FB-Fixture\Inbox";
    private static readonly FileIdentity IdA = new(9, 0, 1);
    private static readonly FileIdentity IdB = new(9, 0, 2);

    private static FileSnapshot Snap(string name, FileIdentity? id, string sha) =>
        new(Path.Combine(Folder, name), id, 10, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), sha);

    private static ScanResult Scan(params FileSnapshot[] files) => new(
        Folder, true, files, files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0);

    /// <summary>Stands for the disk: the old identity is confirmed gone, so automatic transfer may happen.</summary>
    internal sealed class FakeProbe(bool? answer) : IFileIdentityProbe
    {
        public bool? IsPresent(FileIdentity identity) => answer;
    }

    private sealed class Clock : TimeProvider
    {
        private readonly DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;
    }

    [Fact]
    public void Same_path_replacement_in_the_watched_folder_transfers_links_automatically()
    {
        var catalog = new InMemoryFileCatalog(new Clock(), new FakeProbe(false));
        var north = new Collection(Guid.NewGuid(), "North");
        catalog.AddCollection(north);
        catalog.SetFolderAutoTransfer(Folder, true);

        var old = catalog.Reconcile(Scan(Snap("plan.txt", IdA, "aaa"))).Added.Single();
        catalog.Link(old.Id, north.Id);

        // The new file takes the old name in the same scan in which the old one vanishes.
        var changes = catalog.Reconcile(Scan(Snap("plan.txt", IdB, "bbb")));

        var candidate = Assert.Single(changes.Modified);
        Assert.Equal((CandidateState.Transferred, true), (candidate.State, candidate.Automatic));
        Assert.Empty(catalog.CollectionsOf(old.Id));
        Assert.Single(catalog.CollectionsOf(candidate.New.Id));
    }

    /// <summary>
    /// Same setup as above, but the old record carries a hold ("Beklet"). A held record must always ask:
    /// no automatic transfer, the links stay on the old record and the newcomer gets no hold.
    /// </summary>
    [Fact]
    public void Held_record_with_links_is_not_transferred_automatically()
    {
        var catalog = new InMemoryFileCatalog(new Clock(), new FakeProbe(false));
        var north = new Collection(Guid.NewGuid(), "North");
        catalog.AddCollection(north);
        catalog.SetFolderAutoTransfer(Folder, true);

        var old = catalog.Reconcile(Scan(Snap("plan.txt", IdA, "aaa"))).Added.Single();
        catalog.Link(old.Id, north.Id);
        catalog.SetDisposition(old.Id, FileDisposition.Held);

        var changes = catalog.Reconcile(Scan(Snap("plan.txt", IdB, "bbb")));

        var candidate = Assert.Single(changes.Modified);
        Assert.NotEqual(CandidateState.Transferred, candidate.State);
        Assert.False(candidate.Automatic);
        Assert.Single(catalog.CollectionsOf(old.Id));
        Assert.Empty(catalog.CollectionsOf(candidate.New.Id));
        Assert.Equal(FileDisposition.Held, catalog.Find(old.Id)!.Disposition);
    }
}
