using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.App.Services;

namespace FileBench.App.ViewModels;

public enum StationRole
{
    Idle,

    /// <summary>Suggested move target.</summary>
    Move,

    /// <summary>Suggested link.</summary>
    Link,

    /// <summary>One of several possibilities; nothing is offered.</summary>
    Maybe,

    /// <summary>The selected file is already in this collection.</summary>
    Linked,
}

public sealed record RecentFile(string Name, PreviewContent Preview);

/// <summary>A collection card.</summary>
public sealed class StationViewModel(Guid id, string name) : ObservableObject
{
    private StationRole _role;
    private int _count;
    private string _countLabel = "";
    private string _what = "";
    private IReadOnlyList<Segment> _newPath = [];
    private string _clash = "";
    private bool _canLink;
    private bool _offersMove;
    private bool _canMoveHere;
    private bool _recommendMove;
    private bool _recommendLink;
    private string _moveName = "";
    private IReadOnlyList<Segment> _newCrumbs = [];
    private DropKind _hover;
    private string _linkName = "";
    private IReadOnlyList<RecentFile> _recent = [];

    public Guid Id { get; } = id;

    public string Name { get; } = name;

    public StationRole Role { get => _role; internal set => Set(ref _role, value); }

    public int Count { get => _count; internal set => Set(ref _count, value); }

    public string CountLabel { get => _countLabel; internal set => Set(ref _countLabel, value); }

    public string What { get => _what; internal set => Set(ref _what, value); }

    public IReadOnlyList<Segment> NewPath { get => _newPath; internal set => Set(ref _newPath, value); }

    public string Clash
    {
        get => _clash;
        internal set
        {
            if (Set(ref _clash, value))
            {
                Raise(nameof(HasClash));
            }
        }
    }

    public bool HasClash => _clash.Length > 0;

    /// <summary>Spoken name of the link button.</summary>
    public string LinkName { get => _linkName; internal set => Set(ref _linkName, value); }

    public bool CanLink { get => _canLink; internal set => Set(ref _canLink, value); }

    public bool CanMoveHere { get => _canMoveHere; internal set => Set(ref _canMoveHere, value); }

    public bool RecommendMove { get => _recommendMove; internal set => Set(ref _recommendMove, value); }

    public bool RecommendLink { get => _recommendLink; internal set => Set(ref _recommendLink, value); }

    /// <summary>Spoken name of the move button.</summary>
    public string MoveName { get => _moveName; internal set => Set(ref _moveName, value); }

    private string _moveNote = "";
    private string _addNote = "";

    /// <summary>Under "move here": where the file would go.</summary>
    public string MoveNote { get => _moveNote; internal set => Set(ref _moveNote, value); }

    /// <summary>Under "add to project": where the file stays.</summary>
    public string AddNote { get => _addNote; internal set => Set(ref _addNote, value); }

    /// <summary>The destination folder, shortened.</summary>
    public IReadOnlyList<Segment> NewCrumbs { get => _newCrumbs; internal set => Set(ref _newCrumbs, value); }

    /// <summary>While dragging: dropping here can also ask to move.</summary>
    public bool OffersMove { get => _offersMove; internal set => Set(ref _offersMove, value); }

    /// <summary>The drop zone under the dragged file.</summary>
    public DropKind Hover { get => _hover; internal set => Set(ref _hover, value); }

    public IReadOnlyList<RecentFile> Recent
    {
        get => _recent;
        internal set
        {
            if (!_recent.SequenceEqual(value))
            {
                _recent = value;
                Raise();
                Raise(nameof(HasNoFiles));
                Raise(nameof(Newest));
            }
        }
    }

    public bool HasNoFiles => _recent.Count == 0;

    /// <summary>Only the newest one is drawn on the card.</summary>
    public IReadOnlyList<RecentFile> Newest => _recent.Count == 0 ? [] : [_recent[^1]];

    public override string ToString() => Name;
}
