using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.Tests;

public sealed class MovePlannerTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly WindowsFileProbe _probe = new();
    private readonly string _source;
    private readonly string _target;
    private readonly FileRecord _record;

    public MovePlannerTests()
    {
        _source = _temp.Write(Path.Combine("inbox", "a.txt"), "content");
        _target = _temp.Folder("project");
        _record = new FileRecord(Guid.NewGuid(), _probe.Probe(_source, computeHash: true).Snapshot!,
            FileDisposition.Inbox, false, default);
    }

    public void Dispose() => _temp.Dispose();

    private MovePlanner Planner => new(_probe);

    private static IEnumerable<PlanIssueCode> Codes(IEnumerable<PlanIssue> issues) => issues.Select(i => i.Code);

    [Fact]
    public void A_clean_plan_changes_nothing_on_disk()
    {
        var before = _temp.Fingerprint();

        var plan = Planner.CreatePlan(_record, _target);
        var check = Planner.Revalidate(plan);

        Assert.False(plan.IsBlocked);
        Assert.Empty(plan.Issues);
        Assert.True(check.CanProceed);
        Assert.Equal(_source, plan.SourcePath);
        Assert.Equal(Path.Combine(_target, "a.txt"), plan.TargetPath);
        Assert.Equal(before, _temp.Fingerprint());
    }

    [Theory]
    [InlineData("a.txt", false)]
    [InlineData("A.TXT", false)]
    [InlineData("a.txt", true)]
    public void The_same_name_at_the_target_blocks(string name, bool isFolder)
    {
        if (isFolder)
        {
            _temp.Folder(Path.Combine("project", name));
        }
        else
        {
            _temp.Write(Path.Combine("project", name), "other");
        }

        var before = _temp.Fingerprint();
        var plan = Planner.CreatePlan(_record, _target);

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.TargetExists, Codes(plan.Issues));
        Assert.False(Planner.Revalidate(plan).CanProceed);
        Assert.Equal(before, _temp.Fingerprint());
    }

    [Fact]
    public void Revalidation_catches_a_collision_created_after_the_preview()
    {
        var plan = Planner.CreatePlan(_record, _target);
        _temp.Write(Path.Combine("project", "a.txt"), "other");

        var check = Planner.Revalidate(plan);

        Assert.False(check.CanProceed);
        Assert.Contains(PlanIssueCode.TargetExists, Codes(check.Issues));
    }

    [Fact]
    public void A_target_folder_replaced_after_the_preview_is_caught()
    {
        var plan = Planner.CreatePlan(_record, _target);
        Directory.Move(_target, _temp.At("old"));
        _temp.Folder("project");

        var check = Planner.Revalidate(plan);

        Assert.False(check.CanProceed);
        Assert.Contains(PlanIssueCode.TargetFolderChanged, Codes(check.Issues));
    }

    [Fact]
    public void A_source_removed_after_the_preview_is_caught()
    {
        var plan = Planner.CreatePlan(_record, _target);
        File.Delete(_source);

        Assert.Contains(PlanIssueCode.SourceMissing, Codes(Planner.Revalidate(plan).Issues));
        Assert.True(Planner.CreatePlan(_record, _target).IsBlocked);
    }

    [Fact]
    public void A_source_being_written_is_caught()
    {
        var plan = Planner.CreatePlan(_record, _target);
        using var writer = new FileStream(_source, FileMode.Open, FileAccess.Write, FileShare.Read);

        Assert.Contains(PlanIssueCode.SourceInUse, Codes(Planner.Revalidate(plan).Issues));
    }

    [Fact]
    public void A_change_with_the_same_size_and_time_is_caught_by_the_hash()
    {
        var plan = Planner.CreatePlan(_record, _target);
        var time = File.GetLastWriteTimeUtc(_source);
        File.WriteAllText(_source, "CONTENT");
        File.SetLastWriteTimeUtc(_source, time);

        Assert.Contains(PlanIssueCode.SourceChanged, Codes(Planner.Revalidate(plan).Issues));
    }

    [Fact]
    public void Another_file_put_at_the_source_path_is_caught()
    {
        var other = _temp.Write("other.txt", "content");
        File.SetLastWriteTimeUtc(other, File.GetLastWriteTimeUtc(_source));
        File.Move(other, _source, overwrite: true);

        var plan = Planner.CreatePlan(_record, _target);

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.SourceChanged, Codes(plan.Issues));
    }

    [Fact]
    public void A_missing_target_folder_blocks_and_is_not_created()
    {
        var plan = Planner.CreatePlan(_record, _temp.At("nope"));

        Assert.Contains(PlanIssueCode.TargetFolderMissing, Codes(plan.Issues));
        Assert.True(plan.IsBlocked);
        Assert.False(Directory.Exists(_temp.At("nope")));
    }

    [Fact]
    public void Moving_into_its_own_folder_blocks()
    {
        var plan = Planner.CreatePlan(_record, _temp.At("INBOX") + @"\");

        Assert.Equal([PlanIssueCode.SameLocation], Codes(plan.Issues));
        Assert.True(plan.IsBlocked);
    }

    [Theory]
    [InlineData("project")]
    [InlineData(@"\project")]
    [InlineData("")]
    public void A_relative_target_is_invalid(string folder)
    {
        var plan = Planner.CreatePlan(_record, folder);

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.InvalidPath, Codes(plan.Issues));
        Assert.False(Planner.Revalidate(plan).CanProceed);
    }

    [Theory]
    [InlineData(PlanIssueCode.DifferentVolume)]
    [InlineData(PlanIssueCode.NotLocalDisk)]
    [InlineData(PlanIssueCode.TargetUnverifiable)]
    public void Another_volume_a_network_folder_or_an_unreadable_folder_blocks(PlanIssueCode expected)
    {
        var probe = new OverridingProbe(_probe)
        {
            Directory = (path, real) => path != _target ? real : expected switch
            {
                PlanIssueCode.DifferentVolume => real with { Identity = real.Identity!.Value with { VolumeSerial = 1 } },
                PlanIssueCode.NotLocalDisk => real with { IsLocal = false },
                _ => new DirectoryProbeResult(PathState.Unknown),
            },
        };

        var plan = new MovePlanner(probe).CreatePlan(_record, _target);

        Assert.True(plan.IsBlocked);
        Assert.Contains(expected, Codes(plan.Issues));
    }

    [Fact]
    public void A_target_whose_existence_is_unknown_blocks()
    {
        var probe = new OverridingProbe(_probe)
        {
            State = (path, real) => path == Path.Combine(_target, "a.txt") ? PathState.Unknown : real,
        };

        var plan = new MovePlanner(probe).CreatePlan(_record, _target);

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.TargetUnverifiable, Codes(plan.Issues));
    }

    [Theory]
    [InlineData(@"repo\.git")]
    [InlineData(@"repo\.GIT\hooks")]
    public void A_folder_inside_a_git_directory_blocks(string folder)
    {
        var plan = Planner.CreatePlan(_record, _temp.Folder(folder));

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.TargetProtected, Codes(plan.Issues));
        Assert.False(Planner.Revalidate(plan).CanProceed);
    }

    [Theory]
    [InlineData(Environment.SpecialFolder.Windows, "")]
    [InlineData(Environment.SpecialFolder.Windows, "System32")]
    [InlineData(Environment.SpecialFolder.ProgramFiles, "")]
    [InlineData(Environment.SpecialFolder.ProgramFilesX86, "")]
    [InlineData(Environment.SpecialFolder.CommonApplicationData, "")]
    public void A_system_folder_blocks(Environment.SpecialFolder root, string child)
    {
        var plan = Planner.CreatePlan(_record, Path.Combine(Environment.GetFolderPath(root), child));

        Assert.True(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.TargetProtected, Codes(plan.Issues));
    }

    [Fact]
    public void A_junction_or_short_name_does_not_hide_a_protected_folder()
    {
        var hooks = _temp.Folder(@"repo\.git\hooks");
        var targets = new List<string> { _temp.At("to-git"), _temp.At("to-windows") };
        Junction(targets[0], hooks);
        Junction(targets[1], Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var shortGit = _temp.At("repo", "GIT~1");
        if (Directory.Exists(shortGit))
        {
            targets.Add(shortGit);
        }

        try
        {
            Assert.All(targets, target => Assert.Contains(
                PlanIssueCode.TargetProtected, Codes(Planner.CreatePlan(_record, target).Issues)));
        }
        finally
        {
            Directory.Delete(targets[0]);
            Directory.Delete(targets[1]);
        }
    }

    [Fact]
    public void A_folder_that_only_resembles_a_protected_one_is_allowed()
    {
        Assert.False(Planner.CreatePlan(_record, _temp.Folder(@"Windows\.github")).IsBlocked);
    }

    [Fact]
    public void Denied_permission_to_add_files_blocks_at_preview_and_later_without_writing()
    {
        var folder = new DirectoryInfo(_target);
        var earlier = Planner.CreatePlan(_record, _target);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
        try
        {
            var plan = Planner.CreatePlan(_record, _target);

            Assert.True(plan.IsBlocked);
            Assert.Contains(PlanIssueCode.TargetNotWritable, Codes(plan.Issues));
            Assert.Contains(PlanIssueCode.TargetNotWritable, Codes(Planner.Revalidate(earlier).Issues));
            Assert.Empty(folder.EnumerateFileSystemInfos());
        }
        finally
        {
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    private static void Junction(string link, string target)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_source_inside_a_git_repository_warns_without_blocking(bool gitIsFolder)
    {
        if (gitIsFolder)
        {
            _temp.Folder(Path.Combine("inbox", ".git"));
        }
        else
        {
            _temp.Write(".git", "gitdir: elsewhere");
        }

        var plan = Planner.CreatePlan(_record, _target);

        Assert.False(plan.IsBlocked);
        Assert.Contains(PlanIssueCode.SourceInGitRepository, Codes(plan.Issues));
    }
}
