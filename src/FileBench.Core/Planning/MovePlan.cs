using FileBench.Core.Files;

namespace FileBench.Core.Planning;

public enum PlanIssueCode
{
    /// <summary>Arguments: requested target folder.</summary>
    InvalidPath,
    SourceMissing,
    SourceInUse,
    SourceUnreadable,

    /// <summary>Identity, size, time or content differs from what was shown.</summary>
    SourceChanged,

    /// <summary>Arguments: target path. v1 never overwrites.</summary>
    TargetExists,
    TargetFolderMissing,
    TargetUnverifiable,
    SameLocation,
    DifferentVolume,
    NotLocalDisk,

    /// <summary>Warning only. Arguments: repository folder.</summary>
    SourceInGitRepository,

    /// <summary>The target path now leads to another folder than the one that was shown.</summary>
    TargetFolderChanged,

    /// <summary>Arguments: target folder. Git internals, Windows, Program Files or ProgramData.</summary>
    TargetProtected,

    /// <summary>Arguments: target folder. The user may not add files there.</summary>
    TargetNotWritable,
}

public sealed record PlanIssue(PlanIssueCode Code, IReadOnlyList<string> Arguments)
{
    public bool IsBlocking => Code != PlanIssueCode.SourceInGitRepository;
}

/// <summary>Preview of moving one file. Immutable; only Operations creates it. Nothing is moved.</summary>
public sealed class MovePlan
{
    internal MovePlan(
        Guid fileId, string sourcePath, string targetPath, FileSnapshot? source,
        FileIdentity? targetFolder, IReadOnlyList<PlanIssue> issues)
    {
        TargetFolderIdentity = targetFolder;
        FileId = fileId;
        SourcePath = sourcePath;
        TargetPath = targetPath;
        Source = source;
        Issues = issues;
    }

    public Guid PlanId { get; } = Guid.NewGuid();

    public Guid FileId { get; }

    public string SourcePath { get; }

    public string TargetPath { get; }

    /// <summary>Null when the source could not be read.</summary>
    public FileSnapshot? Source { get; }

    /// <summary>Identity of the folder behind the target path, junctions resolved.</summary>
    public FileIdentity? TargetFolderIdentity { get; }

    public IReadOnlyList<PlanIssue> Issues { get; }

    public bool IsBlocked => Source is null || Issues.Any(i => i.IsBlocking);
}

public sealed class PlanValidation
{
    internal PlanValidation(MovePlan plan, IReadOnlyList<PlanIssue> issues)
    {
        Plan = plan;
        Issues = issues;
    }

    public MovePlan Plan { get; }

    public IReadOnlyList<PlanIssue> Issues { get; }

    public bool CanProceed => !Plan.IsBlocked && !Issues.Any(i => i.IsBlocking);
}

public interface IMovePlanner
{
    MovePlan CreatePlan(FileRecord file, string targetFolder, CancellationToken cancellationToken = default);

    /// <summary>Checks the disk again against the plan the user saw.</summary>
    PlanValidation Revalidate(MovePlan plan, CancellationToken cancellationToken = default);
}
