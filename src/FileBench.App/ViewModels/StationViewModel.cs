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

    public string Clash { get => _clash; internal set => Set(ref _clash, value); }

    /// <summary>Spoken name of the link button.</summary>
    public string LinkName { get => _linkName; internal set => Set(ref _linkName, value); }

    public bool CanLink { get => _canLink; internal set => Set(ref _canLink, value); }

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
            }
        }
    }

    public bool HasNoFiles => _recent.Count == 0;

    public override string ToString() => Name;
}
