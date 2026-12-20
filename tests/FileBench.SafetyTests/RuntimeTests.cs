using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

public class RuntimeTests
{
    [Fact]
    public async Task Reading_and_editing_while_the_monitor_runs_is_safe()
    {
        using var box = new Sandbox();
        var catalog = new InMemoryFileCatalog();
        var project = new Collection(Guid.NewGuid(), "Liman Atlas");
        catalog.AddCollection(project);
        await using var monitor = new FolderMonitor(box.Root, catalog, quietPeriod: TimeSpan.FromMilliseconds(50));
        var failures = new List<Exception>();
        monitor.ScanFailed += (_, e) => failures.Add(e);
        monitor.Start();

        var until = DateTime.UtcNow.AddSeconds(8);
        var writer = Task.Run(async () =>
        {
            for (var i = 0; DateTime.UtcNow < until; i++)
            {
                box.Write($"f{i % 20}.txt", new string('x', i % 50));
                if (i % 7 == 0) File.Delete(box.At($"f{(i + 3) % 20}.txt"));
                await Task.Delay(30);
            }
        });
        while (DateTime.UtcNow < until)
        {
            foreach (var file in catalog.Files)
            {
                catalog.Link(file.Id, project.Id);
                catalog.SetDisposition(file.Id, FileDisposition.Held);
                _ = catalog.CollectionsOf(file.Id);
            }

            await Task.Delay(5);
        }

        await writer;
        Assert.Empty(failures);
        var live = catalog.Files.Where(f => !f.IsMissing).Select(f => f.Path.ToUpperInvariant()).ToList();
        Assert.Equal(live.Count, live.Distinct().Count());
    }

    [Fact]
    public async Task Dispose_during_a_scan_returns()
    {
        using var box = new Sandbox();
        using (var big = File.Create(box.At("buyuk.bin"))) big.SetLength(200_000_000);
        var monitor = new FolderMonitor(box.Root, new InMemoryFileCatalog(), quietPeriod: TimeSpan.Zero);
        monitor.Start();
        await Task.Delay(1100);
        await monitor.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Users_save_is_not_refused_while_a_large_file_is_being_read()
    {
        using var box = new Sandbox();
        var path = box.At("buyuk.bin");
        using (var big = File.Create(path)) big.SetLength(400_000_000);
        using var cancel = new CancellationTokenSource();
        var reading = Task.Run(() => new WindowsFileProbe().Probe(path, true, cancel.Token));
        await Task.Delay(100);
        var running = !reading.IsCompleted;
        var refused = Record.Exception(() => File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite).Dispose());
        cancel.Cancel();
        await Record.ExceptionAsync(() => reading);

        Assert.True(running, "probe finished too early to judge");
        Assert.Null(refused);
    }

    [Fact]
    public void File_name_with_an_unpaired_surrogate_does_not_crash_suggestions()
    {
        using var box = new Sandbox();
        var path = box.Write("bozuk\uD800.txt", "x");
        var snapshot = new WindowsFileProbe().Probe(path, true).Snapshot!;
        var record = new FileRecord(Guid.NewGuid(), snapshot, FileDisposition.Inbox, false, DateTime.UtcNow);

        Assert.Null(Xunit.Record.Exception(() => new NameRuleSuggestionEngine().Suggest(record, [])));
    }

    [Fact]
    public void Project_file_with_a_missing_list_does_not_crash_suggestions()
    {
        using var box = new Sandbox();
        var json = box.Write("projects.json",
            $$"""[{"id":"{{Guid.NewGuid()}}","name":"Liman Atlas","targetFolder":"liman"}]""");
        var record = new FileRecord(Guid.NewGuid(),
            new FileSnapshot(box.At("a.txt"), null, 1, DateTime.UtcNow, null), FileDisposition.Inbox, false, DateTime.UtcNow);

        Assert.Null(Xunit.Record.Exception(
            () => new NameRuleSuggestionEngine().Suggest(record, ProjectProfileFile.Load(json))));
    }
}
