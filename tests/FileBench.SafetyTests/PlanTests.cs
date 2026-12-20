using System.Security.AccessControl;
using System.Security.Principal;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>Is what the user saw still what would be done?</summary>
public class PlanTests
{
    private static readonly MovePlanner Planner = new(new WindowsFileProbe());

    private static FileRecord Record(string path) => new(
        Guid.NewGuid(), new WindowsFileProbe().Probe(path, true).Snapshot!, FileDisposition.Inbox, false, DateTime.UtcNow);

    private static (Sandbox Box, MovePlan Plan) Fresh()
    {
        var box = new Sandbox();
        var source = box.Write(Path.Combine("inbox", "a.txt"), "kaynak");
        var plan = Planner.CreatePlan(Record(source), box.Folder("hedef"));
        Assert.False(plan.IsBlocked);
        return (box, plan);
    }

    [Fact]
    public void Planning_and_revalidation_change_nothing()
    {
        var (box, plan) = Fresh();
        using (box)
        {
            var before = box.Fingerprint();
            Planner.Revalidate(plan);
            Assert.Equal(before, box.Fingerprint());
        }
    }

    [Theory]
    [InlineData("file")]
    [InlineData("folder")]
    public void Target_name_taken_after_preview_is_blocked(string kind)
    {
        var (box, plan) = Fresh();
        using (box)
        {
            if (kind == "file") File.WriteAllText(plan.TargetPath, "baska");
            else Directory.CreateDirectory(plan.TargetPath);
            Assert.False(Planner.Revalidate(plan).CanProceed);
        }
    }

    [Fact]
    public void Same_size_and_time_but_other_content_is_blocked()
    {
        var (box, plan) = Fresh();
        using (box)
        {
            var time = File.GetLastWriteTimeUtc(plan.SourcePath);
            File.WriteAllText(plan.SourcePath, "KAYNAK");
            File.SetLastWriteTimeUtc(plan.SourcePath, time);
            Assert.False(Planner.Revalidate(plan).CanProceed);
        }
    }

    [Fact]
    public void Target_folder_swapped_for_a_junction_after_preview_is_blocked()
    {
        var (box, plan) = Fresh();
        using (box)
        {
            var folder = Path.GetDirectoryName(plan.TargetPath)!;
            var elsewhere = box.Folder("baska-proje");
            Directory.Move(folder, folder + "-eski");
            Sandbox.Junction(folder, elsewhere);
            Assert.False(Planner.Revalidate(plan).CanProceed, "would move into a folder the user never saw");
        }
    }

    [Fact]
    public void Target_folder_replaced_by_another_folder_after_preview_is_blocked()
    {
        var (box, plan) = Fresh();
        using (box)
        {
            var folder = Path.GetDirectoryName(plan.TargetPath)!;
            var other = box.Folder("baska-proje");
            Directory.Move(folder, folder + "-eski");
            Directory.Move(other, folder);
            Assert.False(Planner.Revalidate(plan).CanProceed);
        }
    }

    [Fact]
    public void Writer_holding_the_source_blocks()
    {
        var (box, plan) = Fresh();
        using (box)
        using (File.Open(plan.SourcePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            Assert.False(Planner.Revalidate(plan).CanProceed);
        }
    }

    [Fact]
    public void Reader_that_forbids_rename_is_reported_before_approval()
    {
        var (box, plan) = Fresh();
        using (box)
        using (File.Open(plan.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(Planner.Revalidate(plan).CanProceed, "a move would fail with a sharing violation");
        }
    }

    [Fact]
    public void Read_permission_denied_blocks_without_throwing()
    {
        var (box, plan) = Fresh();
        using (box)
        {
            var file = new FileInfo(plan.SourcePath);
            var rule = new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
            var security = file.GetAccessControl();
            security.AddAccessRule(rule);
            file.SetAccessControl(security);
            try
            {
                Assert.False(Planner.Revalidate(plan).CanProceed);
            }
            finally
            {
                security.RemoveAccessRule(rule);
                file.SetAccessControl(security);
            }
        }
    }

    [Theory]
    [InlineData(120)]
    [InlineData(300)]
    public void Long_and_unicode_paths_can_be_previewed(int length)
    {
        using var box = new Sandbox();
        var deep = "hedef-İıŞğ";
        while (box.At(deep).Length < length) deep = Path.Combine(deep, new string('ö', 40));
        var source = box.Write(Path.Combine("inbox", "Çalışma İzni – ölçü 📐.txt"), "x");

        var plan = Planner.CreatePlan(Record(source), box.Folder(deep));

        Assert.False(plan.IsBlocked, $"length {box.At(deep).Length}: {string.Join(",", plan.Issues.Select(i => i.Code))}");
    }
}
