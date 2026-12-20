using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>Attempts to break the fixes: backup exception, folder identity, shared read while hashing.</summary>
public class RecheckTests
{
    private static int LinkCount(Bench bench, string name) => bench.Catalog.CollectionsOf(bench.At(name).Id).Count;

    [Theory]
    [InlineData("plan.txt.bak")]
    [InlineData("plan.bak")]
    [InlineData("plan.old")]
    [InlineData("plan.orig")]
    [InlineData("plan.txt~")]
    public void Backup_save_never_puts_the_link_on_the_backup(string backup)
    {
        using var bench = new Bench();
        bench.Linked("plan.txt", "surum 1");

        File.Move(bench.In("plan.txt"), bench.In(backup));
        bench.Write("plan.txt", "surum 1 ve ek");
        bench.Settle();
        bench.Settle();

        Assert.True(LinkCount(bench, backup) == 0, bench.Dump());
    }

    [Fact]
    public void Slow_save_with_a_backup_does_not_move_the_link_to_the_backup()
    {
        using var bench = new Bench();
        bench.Linked("plan.txt", "surum 1");

        // The old file is renamed first; the new one is written a few seconds later.
        File.Move(bench.In("plan.txt"), bench.In("plan.bak"));
        bench.Settle();
        bench.Write("plan.txt", "surum 2, yavas yazildi");
        bench.Settle();

        Assert.True(LinkCount(bench, "plan.bak") == 0, bench.Dump());
    }

    [Fact]
    public void Choices_made_on_a_backup_stay_with_it_when_it_is_renamed()
    {
        using var bench = new Bench();
        bench.Linked("plan.txt", "surum 1");
        File.Move(bench.In("plan.txt"), bench.In("plan.bak"));
        bench.Write("plan.txt", "surum 2 ek");
        bench.Settle();
        var backup = bench.At("plan.bak");
        bench.Catalog.SetDisposition(backup.Id, FileDisposition.Ignored);

        File.Move(bench.In("plan.bak"), bench.In("arsiv.txt"));
        bench.Settle();

        Assert.True(bench.At("arsiv.txt").Disposition == FileDisposition.Ignored, bench.Dump());
    }

    [Fact]
    public void Restoring_the_backup_gives_the_link_back()
    {
        using var bench = new Bench();
        var original = bench.Linked("plan.txt", "surum 1");
        File.Move(bench.In("plan.txt"), bench.In("plan.bak"));
        bench.Write("plan.txt", "bozuk surum");
        bench.Settle();

        File.Delete(bench.In("plan.txt"));
        File.Move(bench.In("plan.bak"), bench.In("plan.txt"));
        bench.Settle();

        Assert.True(bench.At("plan.txt").Id == original.Id && LinkCount(bench, "plan.txt") == 1, bench.Dump());
    }

    [Fact]
    public void Manual_archive_name_keeps_the_link_on_the_original_file()
    {
        using var bench = new Bench();
        var original = bench.Linked("plan.txt", "surum 1");

        File.Move(bench.In("plan.txt"), bench.In("plan_eski.txt"));
        bench.Write("plan.txt", "yeni ve ilgisiz");
        bench.Settle();

        Assert.Equal("plan_eski.txt", bench.Catalog.Find(original.Id)!.Name);
        Assert.Equal(0, LinkCount(bench, "plan.txt"));
    }

    [Theory]
    [InlineData("plan.txt.backup")]
    [InlineData("Backup of plan.wbk")]
    public void Other_editor_backup_names_do_not_take_the_link(string backup)
    {
        using var bench = new Bench();
        bench.Linked("plan.txt", "surum 1");

        File.Move(bench.In("plan.txt"), bench.In(backup));
        bench.Write("plan.txt", "surum 2 ek");
        bench.Settle();

        Assert.True(LinkCount(bench, backup) == 0, bench.Dump());
    }

    [Fact]
    public async Task Content_rewritten_during_hashing_with_restored_time_is_not_accepted()
    {
        using var box = new Sandbox();
        var path = box.At("buyuk.bin");
        using (var big = File.Create(path)) big.SetLength(400_000_000);
        var time = File.GetLastWriteTimeUtc(path);
        var reading = Task.Run(() => new WindowsFileProbe().Probe(path, true));
        await Task.Delay(150);
        Assert.False(reading.IsCompleted, "probe finished too early to judge");
        using (var writer = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            writer.WriteByte(1);
            writer.Position = writer.Length - 1;
            writer.WriteByte(1);
        }

        File.SetLastWriteTimeUtc(path, time);

        Assert.NotEqual(ProbeStatus.Ok, (await reading).Status);
    }

    [Fact]
    public async Task Saving_in_a_loop_while_the_file_is_probed_is_never_refused()
    {
        using var box = new Sandbox();
        var path = box.Write("a.txt", "x");
        var probe = new WindowsFileProbe();
        var until = DateTime.UtcNow.AddSeconds(3);
        int saves = 0, refused = 0, probes = 0;
        var saving = Task.Run(() =>
        {
            while (DateTime.UtcNow < until)
            {
                try { File.WriteAllText(path, "y"); saves++; }
                catch (IOException) { refused++; }
                Thread.Sleep(1);
            }
        });
        while (DateTime.UtcNow < until) { probe.Probe(path, true); probes++; }
        await saving;

        Assert.True(refused == 0, $"refused {refused} of {saves + refused} saves during {probes} back-to-back probes");
    }

    [Fact]
    public void Retargeted_junction_as_target_folder_is_blocked()
    {
        using var box = new Sandbox();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "x");
        var link = box.At("hedef");
        Sandbox.Junction(link, box.Folder("bir"));
        var planner = new MovePlanner(new WindowsFileProbe());
        var record = new FileRecord(Guid.NewGuid(), new WindowsFileProbe().Probe(source, true).Snapshot!,
            FileDisposition.Inbox, false, DateTime.UtcNow);
        var plan = planner.CreatePlan(record, link);
        Assert.False(plan.IsBlocked);

        Directory.Delete(link);
        Sandbox.Junction(link, box.Folder("iki"));

        Assert.False(planner.Revalidate(plan).CanProceed);
    }
}
