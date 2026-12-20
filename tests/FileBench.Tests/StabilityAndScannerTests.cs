using FileBench.Core.Files;
using FileBench.Windows.Index;

namespace FileBench.Tests;

public sealed class CopyStabilityTrackerTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    private static readonly DateTime Written = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Ready_only_after_the_quiet_period()
    {
        var time = new ManualTime();
        var tracker = new CopyStabilityTracker(Quiet, time);

        Assert.False(tracker.Observe("a", 1, Written));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(tracker.Observe("a", 1, Written));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(tracker.Observe("A", 1, Written));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(1, 1)]
    public void A_size_or_time_change_restarts_the_wait(long size, int secondsLater)
    {
        var time = new ManualTime();
        var tracker = new CopyStabilityTracker(Quiet, time);
        tracker.Observe("a", 1, Written);
        time.Advance(Quiet);

        Assert.False(tracker.Observe("a", size, Written.AddSeconds(secondsLater)));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(tracker.Observe("a", size, Written.AddSeconds(secondsLater)));
    }

    [Fact]
    public void A_file_that_disappeared_is_forgotten()
    {
        var time = new ManualTime();
        var tracker = new CopyStabilityTracker(Quiet, time);
        tracker.Observe("a", 1, Written);
        tracker.Retain(new HashSet<string>());
        time.Advance(Quiet);

        Assert.False(tracker.Observe("a", 1, Written));
    }
}

public sealed class FolderScannerTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly ManualTime _time = new();

    public void Dispose() => _temp.Dispose();

    private FolderScanner Scanner(string? folder = null) =>
        new(folder ?? _temp.Root, new WindowsFileProbe(), new CopyStabilityTracker(TimeSpan.FromSeconds(2), _time));

    private ScanResult Settle(FolderScanner scanner)
    {
        scanner.Scan();
        _time.Advance(TimeSpan.FromSeconds(2));
        return scanner.Scan();
    }

    [Fact]
    public void A_stable_file_is_read_with_identity_and_hash()
    {
        var path = _temp.Write("a.txt");
        var scanner = Scanner();

        var first = scanner.Scan();
        Assert.Empty(first.Ready);
        Assert.Equal(1, first.PendingCount);
        _time.Advance(TimeSpan.FromSeconds(2));
        var file = Assert.Single(scanner.Scan().Ready);

        Assert.Equal(path, file.Path);
        Assert.NotNull(file.Identity);
        Assert.Equal(64, file.Sha256!.Length);
    }

    [Fact]
    public void A_file_open_for_writing_is_listed_only_after_it_is_closed()
    {
        var scanner = Scanner();
        using (var writer = new FileStream(_temp.At("copy.bin"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            writer.WriteByte(1);
            writer.Flush();
            var during = Settle(scanner);
            Assert.Empty(during.Ready);
            Assert.Equal(1, during.PendingCount);
            Assert.Contains(_temp.At("copy.bin"), during.PresentPaths);
        }

        Assert.Single(Settle(scanner).Ready);
    }

    [Fact]
    public void Reading_metadata_never_blocks_a_save_and_ignores_writers()
    {
        var path = _temp.Write("a.txt");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        var probe = new WindowsFileProbe();

        Assert.Equal(ProbeStatus.Ok, probe.Probe(path, computeHash: false).Status);
        Assert.Equal(ProbeStatus.InUse, probe.Probe(path, computeHash: true).Status);
    }

    [Fact]
    public async Task A_save_during_hashing_is_allowed_and_voids_the_result()
    {
        var path = _temp.At("big.bin");
        using (var big = File.Create(path))
        {
            big.SetLength(300_000_000);
        }

        var reading = Task.Run(() => new WindowsFileProbe().Probe(path, computeHash: true));
        await Task.Delay(50);
        Assert.False(reading.IsCompleted, "Too fast to judge.");
        using (var save = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read))
        {
            save.WriteByte(1);
        }

        var result = await reading;
        Assert.Equal(ProbeStatus.InUse, result.Status);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void Temporary_and_hidden_files_are_not_listed()
    {
        foreach (var name in new[] { "a.tmp", "b.crdownload", "c.PART", "~$d.docx" })
        {
            _temp.Write(name);
        }

        File.SetAttributes(_temp.Write("hidden.txt"), FileAttributes.Hidden);
        _temp.Write(Path.Combine("sub", "nested.txt"));
        _temp.Write("kept.txt");

        var result = Settle(Scanner());

        Assert.Equal("kept.txt", Path.GetFileName(Assert.Single(result.Ready).Path));
        Assert.Single(result.PresentPaths);
    }

    [SymlinkFact]
    public void A_symbolic_link_is_not_listed()
    {
        using var outside = new TempFolder();
        File.CreateSymbolicLink(_temp.At("link.txt"), outside.Write("target.txt"));

        Assert.Empty(Settle(Scanner()).PresentPaths);
    }

    [Fact]
    public void A_missing_folder_is_reported_as_a_failed_scan()
    {
        var result = Scanner(_temp.At("nope")).Scan();

        Assert.False(result.Succeeded);
        Assert.Empty(result.Ready);
    }

    [Fact]
    public void An_offline_file_is_not_read()
    {
        var path = _temp.Write("cloud.txt");
        File.SetAttributes(path, FileAttributes.Offline);

        var probed = new WindowsFileProbe().Probe(path, computeHash: true);
        var result = Settle(Scanner());

        Assert.Equal(ProbeStatus.NotAvailableOffline, probed.Status);
        Assert.Null(probed.Snapshot);
        Assert.Empty(result.Ready);
        Assert.Equal(1, result.PendingCount);
    }

    [Fact]
    public async Task The_monitor_feeds_the_catalog_and_keeps_records_when_the_folder_vanishes()
    {
        var inbox = _temp.Folder("inbox");
        _temp.Write(Path.Combine("inbox", "a.txt"));
        var catalog = new InMemoryFileCatalog();
        await using var monitor = new FolderMonitor(inbox, catalog, quietPeriod: TimeSpan.FromMilliseconds(50));

        monitor.Start();
        await Until(() => catalog.Files.Count == 1);
        Directory.Move(inbox, _temp.At("moved"));
        monitor.RequestRescan();
        await Until(() => monitor.Status.State == MonitorState.FolderUnavailable);

        Assert.False(Assert.Single(catalog.Files).IsMissing);
    }

    private static async Task Until(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "Timed out.");
            await Task.Delay(50);
        }
    }
}
