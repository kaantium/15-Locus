using FileBench.Core.Files;

namespace FileBench.SafetyTests;

/// <summary>Can a user's link or choice end up on a different file?</summary>
public class IdentityTests
{
    [Fact]
    public void Renamed_linked_file_with_a_new_file_at_the_old_name_keeps_its_link()
    {
        using var bench = new Bench();
        var old = bench.Linked("rapor.txt", "eski surum");

        File.Move(bench.In("rapor.txt"), bench.In("rapor_v1.txt"));
        bench.Write("rapor.txt", "bambaska bir icerik");
        bench.Settle();
        bench.Settle();
        bench.Settle();

        Assert.True(bench.Catalog.Files.Count(f => !f.IsMissing) == 2
            && bench.Catalog.Find(old.Id)!.Name == "rapor_v1.txt", bench.Dump());
    }

    [Fact]
    public void Swapped_names_do_not_swap_links()
    {
        using var bench = new Bench();
        var linked = bench.Linked("a.txt", "bagli dosya");
        bench.Write("b.txt", "diger dosya, farkli boy");
        bench.Settle();

        File.Move(bench.In("a.txt"), bench.In("x.txt"));
        File.Move(bench.In("b.txt"), bench.In("a.txt"));
        File.Move(bench.In("x.txt"), bench.In("b.txt"));
        bench.Settle();
        bench.Settle();

        Assert.True(bench.Catalog.Find(linked.Id)!.Name == "b.txt", bench.Dump());
    }

    [Fact]
    public void Save_that_keeps_a_visible_backup_leaves_the_link_on_the_document()
    {
        using var bench = new Bench();
        bench.Linked("plan.txt", "surum 1");

        File.Move(bench.In("plan.txt"), bench.In("plan.txt.bak"));
        bench.Write("plan.txt", "surum 1 ve ek satir");
        bench.Settle();
        bench.Settle();

        var onBackup = bench.Catalog.Files.Any(f => f.Name == "plan.txt.bak" && bench.Catalog.CollectionsOf(f.Id).Count > 0);
        Assert.False(onBackup, bench.Dump());
    }

    [Fact]
    public void Delete_and_recreate_at_the_same_name_does_not_inherit_the_link()
    {
        using var bench = new Bench();
        var old = bench.Linked("a.txt", "eski");

        File.Delete(bench.In("a.txt"));
        bench.Write("a.txt", "yeni ve ilgisiz");
        bench.Settle();

        Assert.Empty(bench.Catalog.CollectionsOf(bench.At("a.txt").Id));
        Assert.True(bench.Catalog.Find(old.Id)!.IsMissing);
    }

    [Fact]
    public void Without_file_identity_a_different_file_does_not_inherit_the_link()
    {
        var catalog = new InMemoryFileCatalog();
        var project = new FileBench.Core.Collections.Collection(Guid.NewGuid(), "Liman Atlas");
        catalog.AddCollection(project);
        const string folder = @"C:\kurgusal";
        ScanResult Scan(long size, string hash) => new(folder, true,
            [new FileSnapshot(folder + @"\a.txt", null, size, DateTime.UnixEpoch, hash)],
            new HashSet<string>([folder + @"\a.txt"], StringComparer.OrdinalIgnoreCase), 0);

        var old = Assert.Single(catalog.Reconcile(Scan(3, "AAA")).Added);
        catalog.Link(old.Id, project.Id);
        catalog.Reconcile(Scan(900, "BBB"));

        var current = Assert.Single(catalog.Files, f => !f.IsMissing);
        Assert.Empty(catalog.CollectionsOf(current.Id));
    }

    [Fact]
    public void Unreadable_folder_marks_nothing_missing()
    {
        using var bench = new Bench();
        bench.Linked("a.txt", "x");

        Directory.Move(bench.Inbox, bench.Inbox + "-tasindi");
        bench.Settle();

        Assert.False(Assert.Single(bench.Catalog.Files).IsMissing);
    }

    [Fact]
    public void Locked_file_stays_listed()
    {
        using var bench = new Bench();
        bench.Linked("a.txt", "x");

        using (File.Open(bench.In("a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bench.Settle();
            Assert.False(Assert.Single(bench.Catalog.Files).IsMissing);
        }
    }

    [Fact]
    public void Hiding_a_listed_file_does_not_report_it_as_missing()
    {
        using var bench = new Bench();
        bench.Linked("a.txt", "x");

        File.SetAttributes(bench.In("a.txt"), FileAttributes.Hidden);
        bench.Settle();

        Assert.False(Assert.Single(bench.Catalog.Files).IsMissing, "file is on disk but shown as missing");
    }

    [Fact]
    public void Offline_placeholder_is_visible_to_the_user()
    {
        using var bench = new Bench();
        bench.Write("bulut.txt", "x");
        File.SetAttributes(bench.In("bulut.txt"), FileAttributes.Offline);
        bench.Settle();

        Assert.Single(bench.Catalog.Files);
    }

    [Fact]
    public void Excluded_files_are_never_probed()
    {
        using var box = new Sandbox();
        foreach (var name in new[] { "gizli.txt", "sistem.txt", "~$belge.docx", "indirme.part" })
        {
            box.Write(name, "SIR");
        }

        box.Write(Path.Combine(".git", "config"), "SIR");
        box.Write(Path.Combine("alt", "ic.txt"), "SIR");
        File.SetAttributes(box.At("gizli.txt"), FileAttributes.Hidden);
        File.SetAttributes(box.At("sistem.txt"), FileAttributes.System);

        var spy = new SpyProbe();
        var scanner = new FileBench.Windows.Index.FolderScanner(box.Root, spy, new CopyStabilityTracker(TimeSpan.Zero));
        scanner.Scan();
        scanner.Scan();

        Assert.Empty(spy.Probed);
    }

    private sealed class SpyProbe : IFileProbe
    {
        public List<string> Probed { get; } = [];

        public FileProbeResult Probe(string path, bool computeHash, CancellationToken cancellationToken = default)
        {
            Probed.Add(path);
            return new FileProbeResult(ProbeStatus.InUse);
        }

        public PathState GetPathState(string path) => PathState.Unknown;

        public DirectoryProbeResult ProbeDirectory(string path) => new(PathState.Unknown);
    }
}
