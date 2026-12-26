using System.Collections.ObjectModel;
using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.Core.Files;

namespace FileBench.App.ViewModels;

/// <summary>The status chips of the search screen. "All" shows every state.</summary>
public enum SearchFilter
{
    All,
    Waiting,
    Held,
    Moved,
    Missing,
}

/// <summary>A chip above the results with its count for the current query.</summary>
public sealed class SearchFilterItem(SearchFilter filter, string key, Loc loc) : ObservableObject
{
    private int _count;
    private bool _isOn;

    public SearchFilter Filter { get; } = filter;

    public string Label => loc[key];

    public int Count { get => _count; internal set => Set(ref _count, value); }

    public bool IsOn { get => _isOn; internal set => Set(ref _isOn, value); }

    internal void RaiseLabel() => Raise(nameof(Label));
}

/// <summary>One result: the name and the note with the matched parts emphasised, and where the file is.</summary>
public sealed class SearchResultViewModel
{
    public SearchResultViewModel(SearchHit hit, IReadOnlyList<string> projects, string stateText)
    {
        Id = hit.File.Id;
        File = hit.File;
        State = hit.State;
        StateText = stateText;
        NameSegments = Emphasise(hit.File.Name, hit.NameSpans);
        NoteSegments = hit.File.Note.Length == 0 ? [] : Emphasise(hit.File.Note, hit.NoteSpans);
        Folder = System.IO.Path.GetDirectoryName(hit.File.Path) ?? "";
        Projects = projects;
    }

    public Guid Id { get; }

    public FileRecord File { get; }

    public FileState State { get; }

    public string StateText { get; }

    public bool IsMissing => State == FileState.Missing;

    public string ProjectsText { get; init; } = "";

    public string Name => File.Name;

    public string Extension => System.IO.Path.GetExtension(File.Name).TrimStart('.').ToUpperInvariant();

    public string Folder { get; }

    public string Note => File.Note;

    public bool HasNote => File.Note.Length > 0;

    public IReadOnlyList<string> Projects { get; }

    public IReadOnlyList<Segment> NameSegments { get; }

    public IReadOnlyList<Segment> NoteSegments { get; }

    /// <summary>Plain runs and emphasised matches, in order. Spans come from the catalog and are inside the text.</summary>
    public static IReadOnlyList<Segment> Emphasise(string text, IReadOnlyList<TextSpan> spans)
    {
        var parts = new List<Segment>();
        var at = 0;
        foreach (var span in spans.OrderBy(s => s.Start))
        {
            var start = Math.Clamp(span.Start, at, text.Length);
            var end = Math.Clamp(span.Start + span.Length, start, text.Length);
            if (start > at)
            {
                parts.Add(new Segment(text[at..start]));
            }

            if (end > start)
            {
                parts.Add(new Segment(text[start..end], SegmentKind.Emphasis));
            }

            at = end;
        }

        if (at < text.Length)
        {
            parts.Add(new Segment(text[at..]));
        }

        return parts;
    }
}

/// <summary>
/// The search screen. It only asks the catalog: matching (İ, I, ı, i alike), the notes and the status of
/// each file come from Core. Searching changes nothing on disk.
/// </summary>
public sealed class SearchViewModel : ObservableObject
{
    private readonly Loc _loc;
    private readonly IFileCatalog _catalog;
    private readonly Action<Action> _post;
    private readonly Action<Guid> _showInInbox;
    private readonly Action _close;
    private readonly List<SearchHit> _hits = [];
    private readonly Dictionary<SearchFilter, SearchFilterItem> _filters;
    private string _query = "";
    private SearchFilter _filter = SearchFilter.All;
    private SearchResultViewModel? _selected;
    private bool _editing;
    private Guid? _editId;
    private string _savedNote = "";
    private string _draft = "";
    private string _noteError = "";
    private bool _confirmingDraft;
    private Guid? _pendingInbox;
    private bool _hasNextSelection;
    private SearchResultViewModel? _nextSelection;
    private SearchResultViewModel? _held;

    public SearchViewModel(
        Loc loc, IFileCatalog catalog, Action<Action> post, Action<Guid> showInInbox, Action close)
    {
        (_loc, _catalog, _post, _showInInbox, _close) = (loc, catalog, post, showInInbox, close);
        _filters = new Dictionary<SearchFilter, SearchFilterItem>
        {
            [SearchFilter.All] = new(SearchFilter.All, "FilterAll", loc),
            [SearchFilter.Waiting] = new(SearchFilter.Waiting, "FilterWaiting", loc),
            [SearchFilter.Held] = new(SearchFilter.Held, "FilterHeld", loc),
            [SearchFilter.Moved] = new(SearchFilter.Moved, "FilterMoved", loc),
            [SearchFilter.Missing] = new(SearchFilter.Missing, "FilterMissing", loc),
        };
        Filters =
        [
            _filters[SearchFilter.All], _filters[SearchFilter.Waiting], _filters[SearchFilter.Held],
            _filters[SearchFilter.Moved], _filters[SearchFilter.Missing],
        ];
        Results = [];

        SelectFilterCommand = new RelayCommand(p => Filter = p as SearchFilter? ?? Enum.Parse<SearchFilter>(p!.ToString()!));
        ShowInInboxCommand = new RelayCommand(ShowSelectedInInbox, () => Selected is { State: not FileState.Missing });
        BeginNoteCommand = new RelayCommand(BeginNote, () => Selected is not null && !_editing);
        SaveNoteCommand = new RelayCommand(SaveNote, () => _editing && Selected is { IsMissing: false });
        CancelNoteCommand = new RelayCommand(CancelNote, () => _editing);
        KeepDraftCommand = new RelayCommand(KeepEditing, () => _confirmingDraft);
        DiscardDraftCommand = new RelayCommand(DiscardDraft, () => _editing);
        NextCommand = new RelayCommand(() => MoveBy(1));
        PreviousCommand = new RelayCommand(() => MoveBy(-1));
        EscapeCommand = new RelayCommand(Escape);

        catalog.Changed += (_, _) => _post(Refresh);
        loc.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Loc.Culture))
            {
                foreach (var item in Filters)
                {
                    item.RaiseLabel();
                }

                Raise(nameof(StatusText));
                Raise(nameof(NoneTitle));
                Raise(nameof(NoneBody));
                Raise(nameof(NoteCounterText));
                Refresh();
            }
        };
    }

    public const int NoteLimit = InMemoryFileCatalog.MaxNoteLength;

    public RelayCommand SelectFilterCommand { get; }

    public RelayCommand ShowInInboxCommand { get; }

    public RelayCommand BeginNoteCommand { get; }

    public RelayCommand SaveNoteCommand { get; }

    public RelayCommand CancelNoteCommand { get; }

    /// <summary>Answers the inline question: the draft stays and editing goes on.</summary>
    public RelayCommand KeepDraftCommand { get; }

    /// <summary>Answers the inline question: the unsaved draft is dropped, on this explicit choice only.</summary>
    public RelayCommand DiscardDraftCommand { get; }

    public RelayCommand NextCommand { get; }

    public RelayCommand PreviousCommand { get; }

    public RelayCommand EscapeCommand { get; }

    public IReadOnlyList<SearchFilterItem> Filters { get; }

    public ObservableCollection<SearchResultViewModel> Results { get; }

    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value))
            {
                Refresh();
            }
        }
    }

    public SearchFilter Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value))
            {
                Refresh();
            }
        }
    }

    public SearchResultViewModel? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(value, _selected))
            {
                return;
            }

            // A changed draft is never dropped by a change of file: the inline question is asked first,
            // and the selection waits for the answer. The list is pushed back to the file being edited.
            if (_editing && value?.Id != _selected?.Id)
            {
                if (IsDraftChanged)
                {
                    _pendingInbox = null;
                    _hasNextSelection = true;
                    _nextSelection = value;
                    AskAboutDraft();
                    Raise(nameof(Selected));
                    return;
                }

                // Another file's note is never carried over: a change of file ends the edit.
                EndEdit();
            }

            if (Set(ref _selected, value))
            {
                Raise(nameof(HasSelection));
                Raise(nameof(SelectedPosition));
                ShowInInboxCommand.RaiseCanExecuteChanged();
                BeginNoteCommand.RaiseCanExecuteChanged();
                RaiseEditState();
            }
        }
    }

    public bool HasSelection => _selected is not null;

    public string SelectedPosition => _selected is null || Results.IndexOf(_selected) < 0
        ? ""
        : $"{Results.IndexOf(_selected) + 1} / {Results.Count}";

    /// <summary>True while the query is empty: the screen explains what can be searched.</summary>
    public bool IsBlank => string.IsNullOrWhiteSpace(Query);

    /// <summary>A query that matches nothing at all, or nothing in the chosen status.</summary>
    public bool IsNone => !IsBlank && Results.Count == 0;

    /// <summary>Hits in other statuses, shown as a hint when the chosen status is empty.</summary>
    public int OtherStatusCount => IsNone ? _hits.Count : 0;

    public string NoneTitle => _loc.Format("SearchNoneTitle", Query.Trim());

    public string NoneBody => OtherStatusCount > 0
        ? _loc.Format("SearchNoneOther", OtherStatusCount)
        : _loc["SearchNoneBody"];

    public string StatusText => IsBlank ? _loc["SearchScope"]
        : Results.Count == 1 ? _loc["SearchOneResult"]
        : _loc.Format("SearchResults", Results.Count);

    public bool IsEditingNote => _editing;

    /// <summary>The inline question asked before a changed draft is dropped or the Inbox is opened.</summary>
    public bool IsConfirmingDraft => _confirmingDraft;

    /// <summary>The file is no longer on disk: the draft stays visible, but cannot be saved.</summary>
    public bool IsDraftOnMissingFile => _editing && Selected is { IsMissing: true };

    /// <summary>True when the draft differs from the saved note.</summary>
    public bool IsDraftChanged => _editing && _draft.Trim() != _savedNote;

    /// <summary>The note being written. The view limits typing to <see cref="NoteLimit"/>.</summary>
    public string NoteDraft
    {
        get => _draft;
        set
        {
            if (Set(ref _draft, value))
            {
                Raise(nameof(NoteLength));
                Raise(nameof(NoteCounterText));
                Raise(nameof(NoteFits));
                SaveNoteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int NoteLength => _draft.Trim().Length;

    public string NoteCounterText => _loc.Format("NoteCounter", NoteLength, NoteLimit);

    private string StateText(FileState state) => _loc[state switch
    {
        FileState.Waiting => "FilterWaiting",
        FileState.Held => "FilterHeld",
        FileState.Moved => "FilterMoved",
        FileState.Missing => "FilterMissing",
        FileState.InProject => "StateProject",
        _ => "StateIgnored",
    }];

    public bool NoteFits => NoteLength <= NoteLimit;

    /// <summary>Set when a save was refused; cleared by the next edit.</summary>
    public string NoteError { get => _noteError; private set => Set(ref _noteError, value); }

    /// <summary>Opens the file in the Inbox and closes the search. Files that are not on disk cannot be opened.</summary>
    private void ShowSelectedInInbox()
    {
        if (Selected is not { } selected)
        {
            return;
        }

        // An unsaved draft is asked about first; the Inbox never opens with the editor still running.
        if (_editing && IsDraftChanged)
        {
            _pendingInbox = selected.Id;
            TakeNextSelection();
            AskAboutDraft();
            return;
        }

        CloseEditor();
        _showInInbox(selected.Id);
    }

    private void MoveBy(int delta)
    {
        if (Results.Count == 0)
        {
            return;
        }

        var index = _selected is null ? -1 : Results.IndexOf(_selected);
        Selected = Results[Math.Clamp(index + delta, 0, Results.Count - 1)];
    }

    private void Escape()
    {
        if (_editing)
        {
            if (_confirmingDraft)
            {
                KeepEditing();
            }
            else
            {
                CancelNote();
            }
        }
        else if (!IsBlank)
        {
            Query = "";
        }
        else
        {
            _close();
        }
    }

    private void BeginNote()
    {
        if (Selected is null)
        {
            return;
        }

        NoteError = "";
        _savedNote = Selected.Note;
        NoteDraft = Selected.Note;
        _editId = Selected.Id;
        _editing = true;
        RaiseEditState();
        BeginNoteCommand.RaiseCanExecuteChanged();
    }

    private void SaveNote()
    {
        if (!_editing || Selected is not { IsMissing: false } selected)
        {
            return;
        }

        // Saving answers any open question; a failed save keeps the editor open with the reason shown.
        var pending = _pendingInbox;
        _pendingInbox = null;
        var next = TakeNextSelection();
        _confirmingDraft = false;
        if (!NoteFits || !_catalog.SetNote(selected.Id, _draft.Trim()))
        {
            NoteError = _loc.Format("NoteTooLong", NoteLimit);
            RaiseEditState();
            return;
        }

        EndEdit();
        Refresh();
        if (pending is { } id)
        {
            _showInInbox(id);
            return;
        }

        SelectTaken(next);
    }

    /// <summary>Esc and Cancel: a changed draft is asked about; an unchanged one just closes.</summary>
    private void CancelNote()
    {
        if (!_editing)
        {
            return;
        }

        if (IsDraftChanged)
        {
            AskAboutDraft();
            return;
        }

        CloseEditor();
    }

    private void AskAboutDraft()
    {
        _confirmingDraft = true;
        RaiseEditState();
    }

    /// <summary>Keep editing: the draft and the current file stay; the list goes back to the file being edited.</summary>
    private void KeepEditing()
    {
        _confirmingDraft = false;
        _pendingInbox = null;
        TakeNextSelection();
        RaiseEditState();
        Raise(nameof(Selected));
    }

    /// <summary>Discard: the unsaved draft is dropped, on this explicit choice only, then the waiting selection or Inbox opens.</summary>
    private void DiscardDraft()
    {
        var pending = _pendingInbox;
        var next = TakeNextSelection();
        CloseEditor();
        if (pending is { } id)
        {
            _showInInbox(id);
            return;
        }

        SelectTaken(next);
    }

    private (bool Has, SearchResultViewModel? Row) TakeNextSelection()
    {
        var taken = (_hasNextSelection, _nextSelection);
        _hasNextSelection = false;
        _nextSelection = null;
        return taken;
    }

    private void SelectTaken((bool Has, SearchResultViewModel? Row) taken)
    {
        if (!taken.Has)
        {
            return;
        }

        if (taken.Row is null)
        {
            Selected = null;
        }
        else if (Results.FirstOrDefault(r => r.Id == taken.Row.Id) is { } row)
        {
            Selected = row;
        }
    }

    /// <summary>Ends the edit and, when a held row was showing the draft, rebuilds the results without it.</summary>
    private void CloseEditor()
    {
        EndEdit();
        if (_held is not null)
        {
            Refresh();
        }
    }

    private void EndEdit()
    {
        _editing = false;
        _editId = null;
        _confirmingDraft = false;
        _pendingInbox = null;
        TakeNextSelection();
        NoteError = "";
        RaiseEditState();
    }

    private void RaiseEditState()
    {
        Raise(nameof(IsEditingNote));
        Raise(nameof(IsConfirmingDraft));
        Raise(nameof(IsDraftOnMissingFile));
        Raise(nameof(IsDraftChanged));
        BeginNoteCommand.RaiseCanExecuteChanged();
        SaveNoteCommand.RaiseCanExecuteChanged();
        CancelNoteCommand.RaiseCanExecuteChanged();
        KeepDraftCommand.RaiseCanExecuteChanged();
        DiscardDraftCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Rebuilds the results. The selection stays on the same file when it still matches.</summary>
    public void Refresh()
    {
        var previous = _selected?.Id;
        _hits.Clear();
        if (!IsBlank)
        {
            _hits.AddRange(_catalog.Search(Query));
        }

        foreach (var item in _filters.Values)
        {
            item.Count = IsBlank ? 0 : _hits.Count(h => Matches(item.Filter, h.State));
            item.IsOn = item.Filter == _filter;
        }

        var shown = _hits.Where(h => Matches(_filter, h.State)).ToList();
        Results.Clear();
        foreach (var hit in shown)
        {
            Results.Add(Row(hit));
        }

        // A draft whose file left the shown results (it went missing under another status) stays open, never dropped.
        if (_editing && _editId is { } edit && Results.All(r => r.Id != edit) && _catalog.Find(edit) is { } record)
        {
            _held = HeldRow(record);
            Selected = _held;
        }
        else
        {
            _held = null;
            Selected = Results.FirstOrDefault(r => r.Id == previous) ?? Results.FirstOrDefault();
        }

        if (Selected is null && _editing)
        {
            EndEdit();
        }

        Raise(nameof(IsBlank));
        Raise(nameof(IsNone));
        Raise(nameof(OtherStatusCount));
        Raise(nameof(NoneTitle));
        Raise(nameof(NoneBody));
        Raise(nameof(StatusText));
        Raise(nameof(SelectedPosition));
        RaiseEditState();
    }

    private SearchResultViewModel Row(SearchHit hit)
    {
        var projects = _catalog.CollectionsOf(hit.File.Id).Select(c => c.Name).ToList();
        return new SearchResultViewModel(hit, projects, StateText(hit.State))
        {
            ProjectsText = projects.Count == 0 ? _loc["NoProject"] : string.Join(", ", projects),
        };
    }

    /// <summary>The draft's file, outside the results: its state is read again, so a missing file shows as missing.</summary>
    private SearchResultViewModel HeldRow(FileRecord record)
    {
        var state = record.IsMissing ? FileState.Missing : (_selected?.State ?? FileState.Waiting);
        return Row(new SearchHit(record, state, [], []));
    }

    private static bool Matches(SearchFilter filter, FileState state) => filter switch
    {
        SearchFilter.All => true,
        SearchFilter.Waiting => state == FileState.Waiting,
        SearchFilter.Held => state == FileState.Held,
        SearchFilter.Moved => state == FileState.Moved,
        SearchFilter.Missing => state == FileState.Missing,
        _ => false,
    };
}
