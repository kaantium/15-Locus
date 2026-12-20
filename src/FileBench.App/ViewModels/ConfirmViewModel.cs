using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.Core.Files;
using FileBench.Core.Planning;

namespace FileBench.App.ViewModels;

public sealed record IssueText(string Title, string Note, bool IsBlocking);

/// <summary>
/// The move preview the user is asked about. Slice 1 has no way to move: the screen only shows the plan.
/// </summary>
public sealed class ConfirmViewModel(Loc loc, FileRecord file, string targetFolder) : ObservableObject
{
    // The order in which a problem takes the headline.
    private static readonly PlanIssueCode[] Priority =
        [PlanIssueCode.TargetFolderChanged, PlanIssueCode.TargetExists];

    private MovePlan? _plan;
    private IReadOnlyList<PlanIssue> _issues = [];
    private FileSnapshot? _existing;
    private bool _failed;
    private bool _blocked;

    public MovePlan? Plan => _plan;

    public Guid FileId => file.Id;

    public bool IsChecking => _plan is null && !_failed;

    public bool IsBlocked => _failed || _blocked;

    public bool IsStale => _issues.Any(i => i.Code == PlanIssueCode.TargetFolderChanged);

    public bool IsClear => !IsChecking && !IsBlocked;

    public string FileName => file.Name;

    public string SizeText => Formats.Size((_plan?.Source ?? file.Snapshot).Size, loc.Culture);

    public string OldPath => _plan?.SourcePath ?? file.Path;

    public string NewPath => _plan?.TargetPath ?? System.IO.Path.Combine(targetFolder, file.Name);

    public IReadOnlyList<Segment> OldSegments => PathDiff.Split(OldPath, NewPath);

    public IReadOnlyList<Segment> NewSegments => PathDiff.Split(NewPath, OldPath);

    public string NewPathLabel => loc.Upper[IsStale ? "PreviewedPath" : "NewPath"];

    public string VerdictTitle => IsChecking ? loc["Checking"]
        : _failed ? loc["PlanFailed"]
        : Lead is { } lead ? Describe(lead).Title
        : IsBlocked ? loc["PlanFailed"]
        : loc["NoClash"];

    public string VerdictNote
    {
        get
        {
            if (IsChecking || _failed)
            {
                return "";
            }

            if (Lead is not { } lead)
            {
                return IsBlocked ? "" : loc["Recheck"];
            }

            var note = Describe(lead).Note;
            if (lead.Code == PlanIssueCode.TargetExists && _existing is not null && _plan?.Source is { } source)
            {
                note += $"\n{loc["Existing"]}: {Stamp(_existing)}\n{loc["Incoming"]}: {Stamp(source)}";
            }

            return note;
        }
    }

    /// <summary>Everything but the headline problem, warnings included.</summary>
    public IReadOnlyList<IssueText> OtherIssues => _issues.Where(i => i != Lead).Select(Describe).ToList();

    private PlanIssue? Lead => _issues
        .Where(i => i.IsBlocking)
        .OrderBy(i => Array.IndexOf(Priority, i.Code) is var at && at >= 0 ? at : Priority.Length)
        .FirstOrDefault();

    public void Show(MovePlan plan, FileSnapshot? existing)
    {
        _plan = plan;
        _failed = false;
        _issues = plan.Issues;
        _existing = existing;
        _blocked = plan.IsBlocked;
        Refresh();
    }

    public void Show(PlanValidation validation, FileSnapshot? existing)
    {
        _plan = validation.Plan;
        _failed = false;

        // A plan that was blocked stays blocked until it is built again, so keep saying why.
        _issues = !validation.CanProceed && !validation.Issues.Any(i => i.IsBlocking)
            ? validation.Plan.Issues
            : validation.Issues;
        _existing = existing;
        _blocked = !validation.CanProceed;
        Refresh();
    }

    public void Fail()
    {
        _failed = true;
        Refresh();
    }

    /// <summary>Re-reads every text; used after a new result or a language change.</summary>
    public void Refresh() => Raise(string.Empty);

    public IssueText Describe(PlanIssue issue)
    {
        var argument = issue.Arguments.Count > 0 ? issue.Arguments[0] : "";
        return new IssueText(
            loc[$"Issue_{issue.Code}_Title"], loc.Format($"Issue_{issue.Code}_Note", argument), issue.IsBlocking);
    }

    private string Stamp(FileSnapshot snapshot) =>
        $"{Formats.Size(snapshot.Size, loc.Culture)} · {Formats.DateAndTime(snapshot.LastWriteUtc, loc.Culture)}";
}
