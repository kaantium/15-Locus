using FileBench.Core.Files;
using FileBench.Core.Planning;

namespace FileBench.Operations;

/// <summary>Builds and re-checks move previews. Read-only: it never changes the file system.</summary>
public sealed class MovePlanner(IFileProbe probe) : IMovePlanner
{
    public MovePlan CreatePlan(FileRecord file, string targetFolder, CancellationToken cancellationToken = default)
    {
        if (!TryNormalize(file.Path, out var source) || !TryNormalize(targetFolder, out var folder))
        {
            return new MovePlan(file.Id, file.Path, targetFolder, null, null,
                [Issue(PlanIssueCode.InvalidPath, targetFolder)]);
        }

        var target = Path.Combine(folder, Path.GetFileName(source));
        var (snapshot, folderIdentity, issues) = Check(source, target, file.Snapshot, cancellationToken);
        return new MovePlan(file.Id, source, target, snapshot, folderIdentity, issues);
    }

    public PlanValidation Revalidate(MovePlan plan, CancellationToken cancellationToken = default)
    {
        if (plan.Source is null)
        {
            return new PlanValidation(plan, plan.Issues);
        }

        var (_, folderIdentity, issues) = Check(plan.SourcePath, plan.TargetPath, plan.Source, cancellationToken);
        if (folderIdentity != plan.TargetFolderIdentity)
        {
            issues.Add(Issue(PlanIssueCode.TargetFolderChanged));
        }

        if (!plan.Issues.Any(i => i.Code == PlanIssueCode.SourceInGitRepository))
        {
            issues = issues
                .Select(i => i.Code == PlanIssueCode.SourceInGitRepository ? i with { Unseen = true } : i)
                .ToList();
        }

        return new PlanValidation(plan, issues);
    }

    private (FileSnapshot?, FileIdentity?, List<PlanIssue>) Check(
        string source, string target, FileSnapshot expected, CancellationToken cancellationToken)
    {
        var issues = new List<PlanIssue>();
        var result = probe.Probe(source, computeHash: true, cancellationToken);
        var snapshot = result.Status == ProbeStatus.Ok ? result.Snapshot : null;

        if (snapshot is null)
        {
            issues.Add(Issue(result.Status switch
            {
                ProbeStatus.Missing => PlanIssueCode.SourceMissing,
                ProbeStatus.InUse => PlanIssueCode.SourceInUse,
                _ => PlanIssueCode.SourceUnreadable,
            }));
        }
        else if (Differs(expected, snapshot))
        {
            issues.Add(Issue(PlanIssueCode.SourceChanged));
        }

        var sourceDirectory = Path.GetDirectoryName(source)!;
        var targetDirectory = Path.GetDirectoryName(target)!;
        var from = probe.ProbeDirectory(sourceDirectory);
        var to = probe.ProbeDirectory(targetDirectory);
        var sameFolder = string.Equals(sourceDirectory, targetDirectory, StringComparison.OrdinalIgnoreCase)
            || (from.Identity is not null && from.Identity == to.Identity);

        if (sameFolder)
        {
            issues.Add(Issue(PlanIssueCode.SameLocation));
        }

        // Both the path as chosen and where it really leads.
        if (IsProtected(targetDirectory) || (to.FinalPath is not null && IsProtected(to.FinalPath)))
        {
            issues.Add(Issue(PlanIssueCode.TargetProtected, targetDirectory));
        }

        switch (to.State)
        {
            case PathState.Directory:
                if (!to.IsLocal || (from.State == PathState.Directory && !from.IsLocal))
                {
                    issues.Add(Issue(PlanIssueCode.NotLocalDisk));
                }

                // An unknown volume is not assumed to be the same one.
                if (to.Identity is null || from.Identity is null)
                {
                    issues.Add(Issue(PlanIssueCode.TargetUnverifiable));
                }
                else if (to.Identity.Value.VolumeSerial != from.Identity.Value.VolumeSerial)
                {
                    issues.Add(Issue(PlanIssueCode.DifferentVolume));
                }

                if (!to.CanCreateFiles)
                {
                    issues.Add(Issue(PlanIssueCode.TargetNotWritable, targetDirectory));
                }

                if (!sameFolder)
                {
                    var state = probe.GetPathState(target);
                    if (state is PathState.File or PathState.Directory)
                    {
                        issues.Add(Issue(PlanIssueCode.TargetExists, target));
                    }
                    else if (state == PathState.Unknown)
                    {
                        issues.Add(Issue(PlanIssueCode.TargetUnverifiable));
                    }
                }

                break;
            case PathState.Unknown:
                issues.Add(Issue(PlanIssueCode.TargetUnverifiable));
                break;
            default:
                issues.Add(Issue(PlanIssueCode.TargetFolderMissing));
                break;
        }

        for (var folder = sourceDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            // A worktree or submodule has a .git file instead of a folder.
            if (probe.GetPathState(Path.Combine(folder, ".git")) is PathState.File or PathState.Directory)
            {
                issues.Add(Issue(PlanIssueCode.SourceInGitRepository, folder));
                break;
            }
        }

        return (snapshot, to.Identity, issues);
    }

    private static readonly string[] ProtectedRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetEnvironmentVariable("ProgramW6432") ?? "",
        }
        .Where(root => root.Length > 0)
        .ToArray();

    private static bool IsProtected(string folder)
    {
        var path = folder.StartsWith(@"\\?\", StringComparison.Ordinal) ? folder[4..] : folder;
        return path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Contains(".git", StringComparer.OrdinalIgnoreCase)
            || ProtectedRoots.Any(root => PathRules.IsSameOrInside(path, root));
    }

    private static bool Differs(FileSnapshot expected, FileSnapshot actual) =>
        (expected.Identity is not null && expected.Identity != actual.Identity)
        || expected.Size != actual.Size
        || expected.LastWriteUtc != actual.LastWriteUtc
        || (expected.Sha256 is not null && expected.Sha256 != actual.Sha256);

    private static bool TryNormalize(string path, out string full)
    {
        full = "";
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0') || !Path.IsPathFullyQualified(path))
        {
            return false;
        }

        full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return true;
    }

    private static PlanIssue Issue(PlanIssueCode code, params string[] arguments) => new(code, arguments);
}
