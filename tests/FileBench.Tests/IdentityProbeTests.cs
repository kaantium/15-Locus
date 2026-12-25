using FileBench.Core.Collections;
using FileBench.Core.Files;

namespace FileBench.Tests;

/// <summary>
/// Automatic transfer needs the disk to confirm that the old identity is gone. Fictional snapshots and a fake
/// probe only; the catalog is in memory and no file is touched.
/// </summary>
public sealed class IdentityProbeTests
{
    private const string Folder = @"C:\FB-Fixture\Inbox";
    private static readonly FileIdentity IdA = new(11, 0, 1);
    private static readonly FileIdentity IdB = new(11, 0, 2);

    private sealed class FakeProbe(Func<FileIdentity, bool?> answer) : IFileIdentityProbe
    {
        public int Calls { get; private set; }

        public bool? IsPresent(FileIdentity identity)
        {
            Calls++;
            return answer(identity);
        }
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private static FileSnapshot Snap(string name, FileIdentity? id, string sha) =>
        new(Path.Combine(Folder, name), id, 10, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), sha);

    private static ScanResult Scan(params FileSnapshot[] files) => new(
        Folder, true, files, files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0);

    /// <summary>Runs the same-path replacement with links; returns the single candidate.</summary>
    private static ModifiedCandidate Replace(InMemoryFileCatalog catalog, bool oldHasIdentity = true)
    {
        var north = new Collection(Guid.NewGuid(), "North");
        catalog.AddCollection(north);
        catalog.SetFolderAutoTransfer(Folder, true);
        var old = catalog.Reconcile(Scan(Snap("plan.txt", oldHasIdentity ? IdA : null, "aaa"))).Added.Single();
        catalog.Link(old.Id, north.Id);
        return Assert.Single(catalog.Reconcile(Scan(Snap("plan.txt", IdB, "bbb"))).Modified);
    }

    [Fact]
    public void Confirmed_gone_identity_allows_the_automatic_transfer()
    {
        var probe = new FakeProbe(_ => false);
        var candidate = Replace(new InMemoryFileCatalog(new Clock(), probe));

        Assert.Equal((CandidateState.Transferred, true), (candidate.State, candidate.Automatic));
        Assert.True(probe.Calls > 0);
    }

    [Fact]
    public void Identity_still_on_the_volume_asks_and_does_not_transfer()
    {
        var candidate = Replace(new InMemoryFileCatalog(new Clock(), new FakeProbe(_ => true)));

        Assert.Equal((CandidateState.Pending, false), (candidate.State, candidate.Automatic));
    }

    [Fact]
    public void Unknown_answer_asks_and_does_not_transfer()
    {
        var candidate = Replace(new InMemoryFileCatalog(new Clock(), new FakeProbe(_ => null)));

        Assert.Equal((CandidateState.Pending, false), (candidate.State, candidate.Automatic));
    }

    [Fact]
    public void Without_a_probe_the_automatic_transfer_never_happens()
    {
        var candidate = Replace(new InMemoryFileCatalog(new Clock()));

        Assert.Equal((CandidateState.Pending, false), (candidate.State, candidate.Automatic));
    }

    [Fact]
    public void A_probe_that_throws_asks_and_does_not_transfer()
    {
        var candidate = Replace(new InMemoryFileCatalog(new Clock(), new FakeProbe(_ => throw new IOException("fake"))));

        Assert.Equal((CandidateState.Pending, false), (candidate.State, candidate.Automatic));
    }

    [Fact]
    public void Old_record_without_identity_asks_and_the_probe_is_not_asked()
    {
        var probe = new FakeProbe(_ => false);
        var candidate = Replace(new InMemoryFileCatalog(new Clock(), probe), oldHasIdentity: false);

        Assert.Equal((CandidateState.Pending, false), (candidate.State, candidate.Automatic));
        Assert.Equal(0, probe.Calls);
    }
}
