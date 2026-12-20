using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Planning;

namespace FileBench.App.ViewModels;

public sealed record IssueText(string Title, string Note, bool IsBlocking);

/// <summary>Why the move button is closed although the plan itself may be fine.</summary>
public enum MoveOff
{
    None,

    /// <summary>The journal is still being read at start.</summary>
    Starting,

    /// <summary>The journal cannot be used, so nothing is moved.</summary>
    Journal,

    /// <summary>The database cannot be used or written.</summary>
    Store,

    /// <summary>Source or target is outside the sample folder.</summary>
    OutsideScope,

    /// <summary>There is nothing that can move files.</summary>
    Unavailable,
}

/// <summary>The move, or move back, the user is asked about, and how it ended if it did not happen.</summary>
public sealed class ConfirmViewModel(Loc loc, FileRecord file, string targetFolder, bool isUndo = false) : ObservableObject
{
    // The order in which a problem takes the headline.
    private static readonly PlanIssueCode[] Priority =
        [PlanIssueCode.TargetFolderChanged, PlanIssueCode.TargetExists];

    private MovePlan? _plan;
    private IReadOnlyList<PlanIssue> _issues = [];
    private FileSnapshot? _existing;
    private MoveResult? _result;
    private UndoRefusal? _refusal;
    private MoveOff _off;
    private string _scopeRoot = "";
    private bool _failed;
    private bool _blocked;
    private bool _moving;
    private bool _rechecking;

    /// <summary>The plan on screen; the only one that may be approved.</summary>
    public MovePlan? Plan => _plan;

    public Guid FileId => file.Id;

    public bool IsUndo => isUndo;

    public MoveResult? Result => _result;

    public UndoRefusal? Refusal => _refusal;

    /// <summary>When the plan appeared; a click already on its way must not approve it.</summary>
    public long ShownAt { get; private set; }

    public bool IsChecking => _plan is null && !_failed && !IsOver;

    /// <summary>Nothing more can happen on this screen but closing it.</summary>
    public bool IsOver => _result is not null || _refusal is not null;

    public bool IsBlocked => _failed || _blocked || IsOver;

    public bool IsStale => _issues.Any(i => i.Code == PlanIssueCode.TargetFolderChanged);

    public bool IsClear => !IsChecking && !IsBlocked && !_moving;

    public bool IsMoving
    {
        get => _moving;
        internal set
        {
            _moving = value;
            Refresh();
        }
    }

    /// <summary>The disk is being looked at again; nothing is approved meanwhile.</summary>
    internal void Recheck()
    {
        _rechecking = true;
        Refresh();
    }

    public bool CanApprove => _plan is { IsBlocked: false } && _off == MoveOff.None
        && !IsBlocked && !_moving && !_rechecking;

    public string Title => loc[isUndo ? "UndoMoveTitle" : "ConfirmTitle"];

    public string MoveLabel => loc[isUndo ? "UndoMoveBtn" : "ConfirmMove"];

    public string CancelLabel => loc[IsOver ? "Close" : "Cancel"];

    /// <summary>Said beside the closed button.</summary>
    public string OffNote => IsOver || _off == MoveOff.None ? ""
        : _off == MoveOff.OutsideScope ? loc.Format("Off_OutsideScope", _scopeRoot)
        : loc[$"Off_{_off}"];

    public string FileName => file.Name;

    public string SizeText => Formats.Size((_plan?.Source ?? file.Snapshot).Size, loc.Culture);

    public string OldPath => _plan?.SourcePath ?? file.Path;

    public string NewPath => _plan?.TargetPath ?? System.IO.Path.Combine(targetFolder, file.Name);

    public IReadOnlyList<Segment> OldSegments => PathDiff.Split(OldPath, NewPath);

    public IReadOnlyList<Segment> NewSegments => PathDiff.Split(NewPath, OldPath);

    public string NewPathLabel => loc.Upper[IsStale ? "PreviewedPath" : "NewPath"];

    public string VerdictTitle
    {
        get
        {
            if (_refusal is not null)
            {
                return loc["UndoRefused"];
            }

            if (_result is { } result)
            {
                var row = loc[result.Outcome == RowOutcome.Skipped ? "RowSkipped" : "RowFailed"];
                return $"{row}: {loc[$"Op_{result.Code}_Title"]}";
            }

            return _moving ? loc["Moving"]
                : IsChecking ? loc["Checking"]
                : _failed ? loc["PlanFailed"]
                : Lead is { } lead ? Describe(lead).Title
                : IsBlocked ? loc["PlanFailed"]
                : loc["NoClash"];
        }
    }

    public string VerdictNote
    {
        get
        {
            if (_refusal is { } refusal)
            {
                return loc[$"Refusal_{refusal}"];
            }

            if (_result is { } result)
            {
                var text = loc[$"Op_{result.Code}_Note"];
                return result.JournalIncomplete ? $"{text}\n{loc["JournalIncomplete"]}" : text;
            }

            if (_moving || IsChecking || _failed)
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
    public IReadOnlyList<IssueText> OtherIssues =>
        _issues.Where(i => _result is not null || i != Lead).Select(Describe).ToList();

    private PlanIssue? Lead => _issues
        .Where(i => i.IsBlocking)
        .OrderBy(i => Array.IndexOf(Priority, i.Code) is var at && at >= 0 ? at : Priority.Length)
        .FirstOrDefault();

    public void Show(MovePlan plan, FileSnapshot? existing, MoveOff off = MoveOff.None, string scopeRoot = "", long at = 0)
    {
        (_plan, _existing, _issues, _off, _scopeRoot, ShownAt) = (plan, existing, plan.Issues, off, scopeRoot, at);
        _failed = false;
        _blocked = plan.IsBlocked;
        Refresh();
    }

    public void Show(PlanValidation validation, FileSnapshot? existing, MoveOff off = MoveOff.None, string scopeRoot = "", long at = 0)
    {
        if (_plan is null)
        {
            ShownAt = at;
        }

        (_plan, _existing, _off, _scopeRoot) = (validation.Plan, existing, off, scopeRoot);
        _failed = false;
        _rechecking = false;

        // A plan that was blocked stays blocked until it is built again, so keep saying why.
        _issues = !validation.CanProceed && !validation.Issues.Any(i => i.IsBlocking)
            ? validation.Plan.Issues
            : validation.Issues;
        _blocked = !validation.CanProceed;
        Refresh();
    }

    public void Fail()
    {
        _failed = true;
        _rechecking = false;
        Refresh();
    }

    /// <summary>The move did not happen, or nobody knows: said here, where the user was looking.</summary>
    internal void ShowResult(MoveResult result)
    {
        _result = result;
        _issues = result.Issues;
        _moving = false;
        Refresh();
    }

    internal void Refuse(UndoRefusal refusal)
    {
        _refusal = refusal;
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
