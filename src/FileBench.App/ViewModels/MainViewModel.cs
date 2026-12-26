using System.Collections.ObjectModel;
using System.IO;
using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.App.Services;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;

namespace FileBench.App.ViewModels;

public enum ScreenState
{
    Work,
    Loading,
    Empty,
    Zero,
    DecidedEmpty,
    Error,
}

public enum StartupError
{
    None,
    Demo,
    Profile,
    Scan,
}

/// <summary>
/// The inbox. Rules live in Core and Operations; this only turns their answers into screen state.
/// Every member is used on the UI thread; background results come back through <c>post</c>.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>Right after a decision, keys are ignored, and so are buttons on any other file: no unseen file is decided.</summary>
    public static readonly TimeSpan KeyGuard = TimeSpan.FromMilliseconds(350);

    private readonly Loc _loc;
    private readonly IFileCatalog _catalog;
    private readonly ISuggestionEngine _engine;
    private readonly IMovePlanner _planner;
    private readonly IReadOnlyList<ProjectProfile> _projects;
    private readonly IFileProbe _probe;
    private readonly IPreviewProvider _previews;
    private readonly Action<Action> _post;
    private readonly TimeProvider _time;

    private readonly Dictionary<Guid, FileItemViewModel> _items = [];
    private readonly Dictionary<Guid, (FileSnapshot? Snapshot, MovePlan? Plan)> _plans = [];
    private readonly Dictionary<Guid, FileSnapshot> _previewed = [];
    private readonly List<Task> _work = [];

    private IFolderMonitor? _monitor;
    private MonitorStatus _monitorStatus = new(MonitorState.Stopped, 0);
    private StartupError _error;
    private string _errorDetail = "";
    private FileItemViewModel? _selected;
    private StageViewModel? _stage;
    private ConfirmViewModel? _confirm;
    private CancellationTokenSource? _confirmCancel;
    private MovePlan? _confirmPlan;
    private int _latestCheck;
    private bool _changedWhilePlanning;
    private bool _showingDecided;
    private bool _syncing;
    private long? _decidedAt;
    private Guid? _decidedFile;
    private bool _flowing;
    private FileItemViewModel? _dragged;
    private string _dragSentence = "";
    private DropKind _dragKind;
    private readonly List<Decision> _decisions = [];
    private PickerViewModel? _picker;
    private bool _showFullPath;
    private bool _settingsOpen;
    private bool _searchOpen;

    public MainViewModel(
        Loc loc, IFileCatalog catalog, ISuggestionEngine engine, IMovePlanner planner,
        IReadOnlyList<ProjectProfile> projects, IFileProbe probe, IPreviewProvider previews,
        Action<Action> post, TimeProvider? time = null)
    {
        (_loc, _catalog, _engine, _planner, _projects, _probe, _previews, _post) =
            (loc, catalog, engine, planner, projects, probe, previews, post);
        _time = time ?? TimeProvider.System;

        foreach (var project in projects)
        {
            catalog.AddCollection(project.Collection);
        }

        foreach (var collection in catalog.Collections)
        {
            Stations.Add(new StationViewModel(collection.Id, collection.Name));
        }

        MoveCommand = new RelayCommand(OpenConfirm, () => CanMove);
        // The second click of a double click must not decide the file that has just taken the first one's place.
        LinkCommand = new RelayCommand(() => WhenSettled(LinkSuggested), () => CanLink);
        HoldCommand = new RelayCommand(() => WhenSettled(() => Decide(FileDisposition.Held)), () => CanHold);
        IgnoreCommand = new RelayCommand(() => WhenSettled(() => Decide(FileDisposition.Ignored)), () => CanIgnore);
        LinkHereCommand = new RelayCommand(
            p => WhenSettled(() => LinkTo((StationViewModel)p!)), p => p is StationViewModel { CanLink: true });
        ShowPendingCommand = new RelayCommand(() => (IsSearchOpen, IsSettingsOpen, ShowingDecided) = (false, false, false));
        ShowDecidedCommand = new RelayCommand(() => (IsSearchOpen, IsSettingsOpen, ShowingDecided) = (false, false, true));
        CancelConfirmCommand = new RelayCommand(CloseConfirm, () => !IsMoving);
        CreateMoveCommands();
        UndoCommand = new RelayCommand(Undo, () => CanUndo);
        MoveHereCommand = new RelayCommand(
            p => MoveTo((StationViewModel)p!), p => p is StationViewModel { CanMoveHere: true });
        PickCommand = new RelayCommand(OpenPicker, () => CanPick);
        ClosePickerCommand = new RelayCommand(ClosePicker);
        ToggleFullPathCommand = new RelayCommand(() => ShowFullPath = !ShowFullPath);
        ToggleLanguageCommand = new RelayCommand(() => _loc.Toggle());
        OpenSettingsCommand = new RelayCommand(OpenSettings);
        CloseSettingsCommand = new RelayCommand(() => IsSettingsOpen = false);
        Search = new SearchViewModel(loc, catalog, post => _post(post), ShowInInbox, () => IsSearchOpen = false);
        OpenSearchCommand = new RelayCommand(OpenSearch, () => CanOpenSearch);

        catalog.Changed += (_, _) => _post(() =>
        {
            ForgetScanError();
            Refresh();
            RevalidateConfirm();
        });
        loc.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Loc.Culture))
            {
                Refresh();
                _confirm?.Refresh();
                RaiseNotices();
                HoverDrop(null, DropKind.None);
                RaiseHistory();
                ClosePicker();
                Raise(nameof(WatchedCrumbs));
            }
        };
        Refresh();
    }

    public ObservableCollection<FileItemViewModel> Queue { get; } = [];

    public ObservableCollection<StationViewModel> Stations { get; } = [];

    public RelayCommand MoveCommand { get; }

    public RelayCommand LinkCommand { get; }

    public RelayCommand HoldCommand { get; }

    public RelayCommand IgnoreCommand { get; }

    public RelayCommand LinkHereCommand { get; }

    public RelayCommand ShowPendingCommand { get; }

    public RelayCommand ShowDecidedCommand { get; }

    public RelayCommand CancelConfirmCommand { get; }

    public RelayCommand ToggleLanguageCommand { get; }

    public RelayCommand OpenSettingsCommand { get; }

    public RelayCommand CloseSettingsCommand { get; }

    /// <summary>The settings page; set by the application.</summary>
    public SettingsViewModel? Settings { get; set; }

    /// <summary>While the settings page is open no decision can be made behind it.</summary>
    public bool IsSettingsOpen
    {
        get => _settingsOpen;
        private set
        {
            if (Set(ref _settingsOpen, value))
            {
                if (value)
                {
                    IsSearchOpen = false;
                }

                Raise(nameof(PendingOn));
                Raise(nameof(DecidedOn));
            }
        }
    }

    public bool PendingOn => !_settingsOpen && !_searchOpen && !_showingDecided;

    public bool DecidedOn => !_settingsOpen && !_searchOpen && _showingDecided;

    /// <summary>The search screen replaces the inbox while it is open; the inbox keeps its selection.</summary>
    public bool IsSearchOpen
    {
        get => _searchOpen;
        private set
        {
            if (Set(ref _searchOpen, value))
            {
                if (value)
                {
                    IsSettingsOpen = false;
                    Search.Refresh();
                }

                Raise(nameof(PendingOn));
                Raise(nameof(DecidedOn));
                Raise(nameof(SearchOn));
                OpenSearchCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool SearchOn => _searchOpen;

    /// <summary>The search screen; its results come from the catalog.</summary>
    public SearchViewModel Search { get; }

    public RelayCommand OpenSearchCommand { get; }

    public bool CanOpenSearch => !_searchOpen && !IsConfirmOpen && !IsPickerOpen && !IsDragging && !IsMoving;

    private void OpenSearch()
    {
        if (CanOpenSearch)
        {
            IsSearchOpen = true;
        }
    }

    /// <summary>Closes the search and selects the file in the inbox, or in the decided list when it has left the pending one.</summary>
    private void ShowInInbox(Guid fileId)
    {
        if (_catalog.Find(fileId) is not { } record)
        {
            return;
        }

        IsSearchOpen = false;
        var decided = IsDecided(record);
        if (_showingDecided != decided)
        {
            ShowingDecided = decided;
        }

        if (Queue.FirstOrDefault(i => i.Id == fileId) is { } item)
        {
            Selected = item;
        }
    }

    /// <summary>Files still waiting, for the rail; empty when none.</summary>
    public string Badge { get; private set; } = "";

    /// <summary>One mark per file, filled for each one decided.</summary>
    public IReadOnlyList<bool> Progress { get; private set; } = [];

    /// <summary>Said when one key adds the file to several projects at once.</summary>
    public string ManyHint { get; private set; } = "";

    private void OpenSettings()
    {
        if (!IsConfirmOpen && !IsPickerOpen && !IsDragging && !IsMoving)
        {
            IsSettingsOpen = true;
        }
    }

    public RelayCommand UndoCommand { get; }

    public RelayCommand MoveHereCommand { get; }

    public RelayCommand PickCommand { get; }

    public RelayCommand ClosePickerCommand { get; }

    public RelayCommand ToggleFullPathCommand { get; }

    /// <summary>"Other target…", while it is open.</summary>
    public PickerViewModel? Picker
    {
        get => _picker;
        private set
        {
            if (Set(ref _picker, value))
            {
                Raise(nameof(IsPickerOpen));
            }
        }
    }

    public bool IsPickerOpen => _picker is not null;

    public bool CanPick => Actionable is not null;

    /// <summary>Set by the view: the Windows folder dialog. Null when the user cancels.</summary>
    public Func<string?>? BrowseFolder { get; set; }

    public bool ShowFullPath { get => _showFullPath; private set => Set(ref _showFullPath, value); }

    /// <summary>The watched folder, shortened; the full path is in <see cref="WatchedPath"/>.</summary>
    public IReadOnlyList<Segment> WatchedCrumbs => ShortText.CrumbSegments(WatchedPath, Root);

    // Folders are told apart from here down: the parent of the watched folder.
    private string? Root => WatchedPath.Length == 0 ? null : Path.GetDirectoryName(WatchedPath);

    public bool CanUndo => _decisions.Count > 0;

    public bool HasNoHistory => !CanUndo;

    /// <summary>The last three decisions, newest last.</summary>
    public IReadOnlyList<HistoryLine> History => _decisions.TakeLast(3)
        .Select(d => new HistoryLine(
            d.Utc.ToLocalTime().Date == _time.GetLocalNow().Date ? Formats.Time(d.Utc, _loc.Culture) : DayText(d.Utc),
            _loc[d.OperationId is not null ? "Moved"
                : d.After switch { FileDisposition.Held => "Held", FileDisposition.Ignored => "Ignored", _ => "Linked" }],
            d.Name,
            d == _decisions[^1]))
        .ToList();

    /// <summary>Set by the view: completes when the file has visibly arrived. Without it a decision is immediate.</summary>
    public Func<FlowRequest, Task>? Flow { get; set; }

    public FileItemViewModel? Dragged => _dragged;

    public bool IsDragging => _dragged is not null;

    /// <summary>What letting go would do, said before letting go.</summary>
    public string DragSentence { get => _dragSentence; private set => Set(ref _dragSentence, value); }

    public DropKind DragKind { get => _dragKind; private set => Set(ref _dragKind, value); }

    public FileItemViewModel? Selected
    {
        get => _selected;
        set
        {
            // The list reports null while its items are rearranged; that is not a choice.
            if (_syncing || value is null || value == _selected)
            {
                return;
            }

            _selected = value;
            Outdate(value.Id);
            Refresh();
        }
    }

    public StageViewModel? Stage { get => _stage; private set => Set(ref _stage, value); }

    public ConfirmViewModel? Confirm
    {
        get => _confirm;
        private set
        {
            var old = _confirm;
            if (Set(ref _confirm, value))
            {
                if (old is not null)
                {
                    old.PropertyChanged -= OnConfirmChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnConfirmChanged;
                }

                ConfirmMoveCommand.RaiseCanExecuteChanged();
                Raise(nameof(IsConfirmOpen));
            }
        }
    }

    public bool IsConfirmOpen => _confirm is not null;

    private void OnConfirmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        ConfirmMoveCommand.RaiseCanExecuteChanged();

    public bool ShowingDecided
    {
        get => _showingDecided;
        set
        {
            if (Set(ref _showingDecided, value))
            {
                Raise(nameof(ShowingPending));
                _selected = null;
                Refresh();
            }
        }
    }

    public bool ShowingPending => !_showingDecided;

    public ScreenState State { get; private set; } = ScreenState.Loading;

    public string WatchedPath => _monitor?.Folder ?? "";

    public string Title { get; private set; } = "";

    public string ClashTitle { get; private set; } = "";

    public bool HasClashes => ClashTitle.Length > 0;

    public int StrongCount { get; private set; }

    public int UnsureCount { get; private set; }

    public string DoneText { get; private set; } = "";

    public string PreparingText { get; private set; } = "";

    public string ScreenTitle { get; private set; } = "";

    public string ScreenBody { get; private set; } = "";

    public string ScreenDetail { get; private set; } = "";

    public int MovedCount { get; private set; }

    public int LinkedCount { get; private set; }

    public int HeldCount { get; private set; }

    public int IgnoredCount { get; private set; }

    public bool HasNoTarget { get; private set; }

    public bool CanMove => Actionable is { Suggestion.TargetFolder: not null };

    public bool CanLink => Actionable is { } item && SuggestedLinks(item).Count > 0;

    public bool CanHold => Actionable is { Record.Disposition: not FileDisposition.Held };

    public bool CanIgnore => Actionable is { Record.Disposition: not FileDisposition.Ignored };

    public bool RecommendMove => CanMove && Actionable!.Suggestion.Action == SuggestedAction.Move;

    public bool RecommendLink => CanLink && Actionable!.Suggestion.Action == SuggestedAction.Link;

    public bool RecommendHold => CanHold && Actionable!.Suggestion.Action == SuggestedAction.Hold;

    private FileItemViewModel? Actionable =>
        _selected is { Record: { IsMissing: false, IsFiled: false } } item ? item : null;

    public void Watch(IFolderMonitor monitor)
    {
        _monitor = monitor;
        monitor.StatusChanged += (_, status) => _post(() =>
        {
            // A status is only reported after a pass that worked.
            ForgetScanError();
            _monitorStatus = status;
            Refresh();
        });
        _monitorStatus = monitor.Status;
        Raise(nameof(WatchedPath));
        Raise(nameof(WatchedCrumbs));
        Refresh();
    }

    public void Fail(StartupError error, string detail)
    {
        (_error, _errorDetail) = (error, detail);
        Refresh();
    }

    /// <summary>A failed pass is not the end: the monitor keeps trying, so the error must not stay forever.</summary>
    public void ClearScanError()
    {
        if (_error == StartupError.Scan)
        {
            ForgetScanError();
            Refresh();
        }
    }

    private void ForgetScanError()
    {
        if (_error == StartupError.Scan)
        {
            (_error, _errorDetail) = (StartupError.None, "");
        }
    }

    public void MoveSelection(int delta)
    {
        if (Queue.Count == 0 || IsConfirmOpen || IsPickerOpen || IsSettingsOpen || IsDragging)
        {
            return;
        }

        var at = _selected is null ? 0 : Queue.IndexOf(_selected) + delta;
        Selected = Queue[Math.Clamp(at, 0, Queue.Count - 1)];
    }

    /// <summary>A decision key. Returns true when the letter is one, even if it cannot be used now.</summary>
    public bool HandleLetter(char letter)
    {
        if (IsSettingsOpen)
        {
            return false;
        }

        if (letter is 'z' or 'Z')
        {
            Undo();
            return true;
        }

        var key = letter is 'ı' or 'İ' ? "I" : char.ToUpperInvariant(letter).ToString();
        var command = key == _loc["KeyPick"] ? PickCommand
            : key == _loc["KeyMove"] ? MoveCommand
            : key == _loc["KeyLink"] ? LinkCommand
            : key == _loc["KeyHold"] ? HoldCommand
            : key == _loc["KeyIgnore"] ? IgnoreCommand
            : null;
        if (command is null)
        {
            return false;
        }

        if (!IsConfirmOpen && !IsPickerOpen && !IsDragging && (_decidedAt is not { } at || _time.GetElapsedTime(at) >= KeyGuard))
        {
            command.Execute(null);
        }

        return true;
    }

    /// <summary>
    /// Takes back the latest link, hold or ignore. Records are found by id, so the decision can only come
    /// back to the file it was made for, also when that file has since changed or gone missing. A move is
    /// not taken back here: that is a move itself and is asked first.
    /// </summary>
    public void Undo()
    {
        if (IsConfirmOpen || IsPickerOpen || IsSettingsOpen || IsDragging || _flowing || _decisions.Count == 0)
        {
            return;
        }

        var decision = _decisions[^1];
        if (decision.OperationId is not null)
        {
            OpenUndo(decision);
            return;
        }

        _decisions.RemoveAt(_decisions.Count - 1);
        if (_catalog.Find(decision.FileId) is { } record)
        {
            foreach (var id in decision.Links)
            {
                _catalog.Unlink(decision.FileId, id);
            }

            if (decision.Before is { } before && record.Disposition == decision.After)
            {
                _catalog.SetDisposition(decision.FileId, before);
            }

            // Show the file the undo was about, wherever it is listed now.
            _showingDecided = IsDecided(_catalog.Find(decision.FileId)!);
            _selected = _items.GetValueOrDefault(decision.FileId);
            Raise(nameof(ShowingDecided));
            Raise(nameof(ShowingPending));
            Outdate(decision.FileId);
        }

        // The view has just jumped to another file: a key already on its way must not decide it.
        MarkDecision();

        Refresh();
        RaiseHistory();
    }

    private void RaiseHistory()
    {
        Raise(nameof(History));
        Raise(nameof(CanUndo));
        Raise(nameof(HasNoHistory));
        UndoCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Picks a file up. False when it cannot go anywhere.</summary>
    public bool BeginDrag(FileItemViewModel item)
    {
        if (IsConfirmOpen || IsPickerOpen || IsSettingsOpen || IsDragging || _flowing || !Queue.Contains(item) || item.Record.IsMissing || item.Record.IsFiled)
        {
            return false;
        }

        Selected = item;
        _dragged = item;
        foreach (var station in Stations)
        {
            station.OffersMove = item.Suggestion.TargetFolder is not null && station.Role == StationRole.Move;
        }

        HoverDrop(null, DropKind.None);
        Raise(nameof(Dragged));
        Raise(nameof(IsDragging));
        return true;
    }

    public void HoverDrop(StationViewModel? station, DropKind kind)
    {
        if (_dragged is null)
        {
            return;
        }

        if (station is null || !Accepts(station, kind))
        {
            (station, kind) = (null, DropKind.None);
        }

        foreach (var other in Stations)
        {
            other.Hover = other == station ? kind : DropKind.None;
        }

        DragKind = kind;
        DragSentence = kind switch
        {
            DropKind.Link => _loc.Format("ResLink", station!.Name),
            DropKind.Move => _loc["ResMove"],
            _ => _loc["ResNone"],
        };
    }

    /// <summary>Lets go. Nothing happens unless the file was over a zone; a move only opens the question.</summary>
    public void Drop()
    {
        var target = Stations.FirstOrDefault(s => s.Hover != DropKind.None);
        var kind = target?.Hover ?? DropKind.None;
        var item = _dragged;
        CancelDrag();
        if (item is null || target is null || item != _selected)
        {
            return;
        }

        if (kind == DropKind.Move)
        {
            // The name may have changed while the file was held: ask only if this collection still offers the move.
            if (item.Suggestion.TargetFolder is null || target.Role != StationRole.Move)
            {
                return;
            }

            OpenConfirm();
        }
        else
        {
            LinkTo(target);
        }
    }

    public void CancelDrag()
    {
        if (_dragged is null)
        {
            return;
        }

        _dragged = null;
        foreach (var station in Stations)
        {
            station.Hover = DropKind.None;
        }

        DragKind = DropKind.None;
        Raise(nameof(Dragged));
        Raise(nameof(IsDragging));
    }

    private bool Accepts(StationViewModel station, DropKind kind) => kind switch
    {
        DropKind.Link => station.CanLink,
        DropKind.Move => station.OffersMove,
        _ => false,
    };

    public void CloseConfirm()
    {
        // A running move cannot be called off.
        if (IsMoving)
        {
            return;
        }

        if (_confirm is { } closing)
        {
            ForgetIfHopeless(closing);
        }

        _confirmCancel?.Cancel();
        _confirmCancel = null;
        var fileId = _confirm?.FileId;
        Confirm = null;
        if (fileId is { } id)
        {
            Outdate(id);
            Refresh();
        }
    }

    /// <summary>The window came back: the disk may have changed behind our back.</summary>
    public void Recheck()
    {
        // Reading a file while it is being moved could make the move fail.
        if (IsMoving)
        {
            return;
        }

        foreach (var id in _plans.Keys.ToList())
        {
            Outdate(id);
        }

        Refresh();
        RevalidateConfirm();
    }

    /// <summary>Completes when no background work is left. For tests.</summary>
    public async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] running;
            lock (_work)
            {
                _work.RemoveAll(t => t.IsCompleted);
                running = [.. _work];
            }

            if (running.Length == 0)
            {
                return;
            }

            await Task.WhenAll(running);
        }
    }

    /// <summary>Plan again, keeping the old answer on screen so a clash mark does not flicker.</summary>
    private void Outdate(Guid fileId)
    {
        if (_plans.TryGetValue(fileId, out var cached))
        {
            _plans[fileId] = (null, cached.Plan);
        }
    }

    private void Track(Task task)
    {
        lock (_work)
        {
            _work.Add(task);
        }
    }

    private void OpenConfirm()
    {
        if (Actionable?.Suggestion.TargetFolder is { } folder)
        {
            OpenConfirm(folder);
        }
    }

    private void MoveTo(StationViewModel station)
    {
        if (Actionable is { } item && station.CanMoveHere && FolderOf(item, station.Id) is { } folder)
        {
            OpenConfirm(folder);
        }
    }

    // The suggested folder when this is the suggested collection, otherwise the collection's own.
    private string? FolderOf(FileItemViewModel item, Guid collection) =>
        item.Suggestion is { TargetFolder: { } suggested } && item.Suggestion.CollectionIds.Contains(collection)
            ? suggested
            : _projects.FirstOrDefault(p => p.Collection.Id == collection)?.TargetFolder;

    private void OpenPicker()
    {
        if (Actionable is not { } item || IsConfirmOpen || IsPickerOpen || IsSettingsOpen || IsDragging || _flowing)
        {
            return;
        }

        var linked = _catalog.CollectionsOf(item.Id).Select(c => c.Id).ToHashSet();
        var rows = Stations.Select(s => new PickRow
        {
            Kind = PickKind.Link,
            Title = s.Name,
            CollectionId = s.Id,
            IsEnabled = !linked.Contains(s.Id),
            Note = linked.Contains(s.Id) ? _loc["Already"] : $"{s.Count} {s.CountLabel}",
        }).ToList();
        rows.AddRange(_projects.Select(p => new PickRow
        {
            Kind = PickKind.Move,
            Title = string.Join(" › ", ShortText.Crumbs(p.TargetFolder, Root)),
            Sub = p.TargetFolder,
            Note = _loc["ProjectFolder"],
            Folder = p.TargetFolder,
        }));
        rows.Add(new PickRow { Kind = PickKind.Browse, Title = _loc["PickBrowse"], Sub = _loc["PickBrowseSub"], Note = "Ctrl+O" });
        Picker = new PickerViewModel(_loc, item.Id, item.Name, rows);
    }

    public void ClosePicker() => Picker = null;

    /// <summary>
    /// Takes a row: a collection is linked together with the ticked ones, a folder only opens the question.
    /// </summary>
    public void Choose(PickRow row)
    {
        if (_picker is not { } picker || !row.IsEnabled)
        {
            return;
        }

        if (row.Kind == PickKind.Link)
        {
            // The chosen collection is always among those linked, whatever else was ticked.
            row.IsChecked = true;
            LinkPicked();
            return;
        }

        var folder = row.Kind == PickKind.Browse ? BrowseFolder?.Invoke() : row.Folder;

        // Cancelling the folder dialog goes back to the list. The disk may have changed while it was open.
        if (string.IsNullOrEmpty(folder) || _picker != picker)
        {
            return;
        }

        Picker = null;
        if (Actionable?.Id == picker.FileId)
        {
            OpenConfirm(folder);
        }
    }

    public void LinkPicked()
    {
        if (_picker is not { CanApply: true } picker)
        {
            return;
        }

        Picker = null;
        if (Actionable is { } item && item.Id == picker.FileId)
        {
            Link(item, picker.Ticked);
        }
    }

    private void OpenConfirm(string folder)
    {
        if (Actionable is not { } item || IsConfirmOpen || IsPickerOpen || _flowing)
        {
            return;
        }

        var record = _catalog.Find(item.Id) ?? item.Record;
        var (confirm, token) = NewConfirm(record, folder, isUndo: false);
        CheckInBackground(confirm, token, () => Planned(confirm, _planner.CreatePlan(record, folder, token)));
    }

    private (ConfirmViewModel, CancellationToken) NewConfirm(FileRecord record, string folder, bool isUndo)
    {
        var confirm = new ConfirmViewModel(_loc, record, folder, isUndo);
        var cancel = _confirmCancel = new CancellationTokenSource();
        _confirmPlan = null;
        _changedWhilePlanning = false;
        Confirm = confirm;
        return (confirm, cancel.Token);
    }

    // Runs on the background thread; what it returns runs on the UI thread.
    private Action Planned(ConfirmViewModel confirm, MovePlan plan)
    {
        var existing = Existing(plan.Issues, plan.TargetPath);
        var off = OffFor(plan);
        return () =>
        {
            _confirmPlan = plan;
            if (_changedWhilePlanning)
            {
                // The answer may describe what is no longer there: check again before showing anything.
                RevalidateConfirm();
            }
            else
            {
                confirm.Show(plan, existing, WithJournal(off), _scope?.Root ?? "", _time.GetTimestamp());
            }
        };
    }

    private void RevalidateConfirm()
    {
        if (_confirm is not { } confirm || _confirmCancel is not { } cancel || IsMoving || confirm.IsOver)
        {
            return;
        }

        if (_confirmPlan is not { } plan)
        {
            _changedWhilePlanning = true;
            return;
        }

        var token = cancel.Token;
        confirm.Recheck();
        CheckInBackground(confirm, token, () =>
        {
            var validation = _planner.Revalidate(plan, token);
            var existing = Existing(validation.Issues, plan.TargetPath);
            var off = OffFor(plan);
            return () => confirm.Show(validation, existing, WithJournal(off), _scope?.Root ?? "", _time.GetTimestamp());
        });
    }

    /// <summary>
    /// Planning hashes the file, so it never runs on the UI thread. Checks can finish out of order;
    /// only the answer of the newest one is shown.
    /// </summary>
    private void CheckInBackground(ConfirmViewModel confirm, CancellationToken token, Func<Action> check)
    {
        var number = ++_latestCheck;
        Track(Task.Run(() =>
        {
            Action apply;
            try
            {
                apply = check();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Whatever went wrong, the question must not stay on "checking".
                apply = confirm.Fail;
            }

            _post(() =>
            {
                if (_confirm == confirm && number == _latestCheck)
                {
                    apply();
                }
            });
        }));
    }

    private FileSnapshot? Existing(IReadOnlyList<PlanIssue> issues, string target) =>
        issues.Any(i => i.Code == PlanIssueCode.TargetExists)
            ? _probe.Probe(target, computeHash: false).Snapshot
            : null;

    private IReadOnlyList<Guid> SuggestedLinks(FileItemViewModel item)
    {
        // Only what was suggested: linking by hand is not approved for slice 1.
        if (item.Suggestion is not { Action: SuggestedAction.Link or SuggestedAction.Move } suggestion)
        {
            return [];
        }

        var linked = _catalog.CollectionsOf(item.Id).Select(c => c.Id).ToHashSet();
        return suggestion.CollectionIds.Where(id => !linked.Contains(id)).ToList();
    }

    private void LinkSuggested()
    {
        if (Actionable is { } item)
        {
            Link(item, SuggestedLinks(item));
        }
    }

    // By hand, to any collection the file is not in yet: a drop or the collection's own button.
    private void LinkTo(StationViewModel station)
    {
        if (Actionable is { } item && station.CanLink)
        {
            Link(item, [station.Id]);
        }
    }

    private void Link(FileItemViewModel item, IReadOnlyList<Guid> ids) => Commit(item, ids, () =>
    {
        var added = ids.Where(id => _catalog.Link(item.Id, id)).ToList();
        return added.Count == 0 ? null : new Decision(item.Id, item.Name, Now, added);
    });

    private void Decide(FileDisposition disposition)
    {
        if (Actionable is not { } item)
        {
            return;
        }

        Commit(item, [], () =>
        {
            if (_catalog.Find(item.Id) is not { } record || record.Disposition == disposition)
            {
                return null;
            }

            _catalog.SetDisposition(item.Id, disposition);
            return new Decision(item.Id, item.Name, Now, [], record.Disposition, disposition);
        });
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    /// <summary>Lets the file flow to its place, then applies. No other decision is taken meanwhile.</summary>
    private async void Commit(FileItemViewModel item, IReadOnlyList<Guid> destinations, Func<Decision?> apply)
    {
        if (_flowing)
        {
            return;
        }

        _flowing = true;
        try
        {
            if (Flow is { } flow)
            {
                await flow(new FlowRequest(item.Extension, destinations));
            }

            MarkDecision(item.Id);
            if (apply() is { } decision)
            {
                _decisions.Add(decision);
                RaiseHistory();
            }
        }
        finally
        {
            _flowing = false;
        }
    }

    private void MarkDecision(Guid? file = null) => (_decidedAt, _decidedFile) = (_time.GetTimestamp(), file);

    // A button still works on the file that was just decided: that one is in sight, a successor may not be.
    private void WhenSettled(Action decide)
    {
        if (_decidedAt is not { } at || _time.GetElapsedTime(at) >= KeyGuard
            || (Actionable is { } item && item.Id == _decidedFile))
        {
            decide();
        }
    }

    private bool IsDecided(FileRecord file) =>
        file.IsFiled || file.Disposition != FileDisposition.Inbox || _catalog.CollectionsOf(file.Id).Count > 0;

    private void Refresh()
    {
        var files = _catalog.Files
            .OrderByDescending(f => f.FirstSeenUtc)
            .ThenBy(f => f.Name, StringComparer.Create(_loc.Culture, ignoreCase: true))
            .ToList();
        var items = files.Select(Item).ToList();
        var visible = items.Where(i => i.IsDone == _showingDecided).ToList();

        Sync(visible);
        if (_picker is { } picker && Actionable?.Id != picker.FileId)
        {
            Picker = null;
        }

        UpdateHeader(items);
        UpdateState(files.Count, visible.Count);
        UpdateStage();
        UpdateStations(files);
        RaiseActions();

        // A save may have failed, or worked again, with the change that led here.
        if (_shownStoreError != StoreProblem)
        {
            _shownStoreError = StoreProblem;
            RaiseNotices();
        }
    }

    private FileItemViewModel Item(FileRecord record)
    {
        var suggestion = _engine.Suggest(record, _projects);
        if (!_items.TryGetValue(record.Id, out var item))
        {
            _items[record.Id] = item = new FileItemViewModel(record, suggestion);
        }
        else
        {
            item.Update(record, suggestion);
        }

        item.IsMissing = record.IsMissing;
        item.IsDone = IsDecided(record);
        item.Tone = suggestion switch
        {
            { Level: SuggestionLevel.Strong } => Tone.Strong,
            { Action: SuggestedAction.Link } => Tone.Link,
            { Level: SuggestionLevel.Uncertain } => Tone.Unsure,
            _ => Tone.None,
        };
        item.Status = record.IsMissing ? _loc["NotFound"]
            : StateText(record) is { Length: > 0 } state ? state
            : suggestion.Action switch
            {
                SuggestedAction.Move => _loc["SuggestMove"],
                SuggestedAction.Link => _loc["SuggestAdd"],
                _ => LevelText(item.Tone),
            };
        item.Time = Formats.Time(record.FirstSeenUtc, _loc.Culture);
        var day = DayText(record.FirstSeenUtc);
        item.Day = day == _loc["Today"] ? "" : day;
        item.ClashText = _loc["SameName"];
        EnsurePreview(record);
        EnsurePlan(record, suggestion);
        item.HasClash = !record.IsMissing && !record.IsFiled
            && _plans.TryGetValue(record.Id, out var cached)
            && cached.Plan?.Issues.Any(i => i.Code == PlanIssueCode.TargetExists) == true;
        return item;
    }

    private void Sync(List<FileItemViewModel> visible)
    {
        var index = _selected is null ? 0 : Math.Max(Queue.IndexOf(_selected), 0);
        _syncing = true;
        try
        {
            for (var i = Queue.Count - 1; i >= 0; i--)
            {
                if (!visible.Contains(Queue[i]))
                {
                    Queue.RemoveAt(i);
                }
            }

            for (var i = 0; i < visible.Count; i++)
            {
                var at = Queue.IndexOf(visible[i]);
                if (at < 0)
                {
                    Queue.Insert(i, visible[i]);
                }
                else if (at != i)
                {
                    Queue.Move(at, i);
                }
            }
        }
        finally
        {
            _syncing = false;
        }

        if (_selected is null || !visible.Contains(_selected))
        {
            _selected = visible.Count == 0 ? null : visible[Math.Clamp(index, 0, visible.Count - 1)];
        }

        Raise(nameof(Selected));
    }

    /// <summary>A conflict has to show before the confirmation, so strong suggestions are planned ahead.</summary>
    private void EnsurePlan(FileRecord record, Suggestion suggestion)
    {
        if (record.IsMissing || record.IsFiled || suggestion.TargetFolder is not { } folder)
        {
            return;
        }

        var known = _plans.TryGetValue(record.Id, out var cached);
        if (known && cached.Snapshot == record.Snapshot)
        {
            return;
        }

        // The old answer stays on screen until the new one arrives.
        _plans[record.Id] = (record.Snapshot, cached.Plan);
        Track(Task.Run(() =>
        {
            MovePlan plan;
            try
            {
                plan = _planner.CreatePlan(record, folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return;
            }

            _post(() =>
            {
                if (_plans.TryGetValue(record.Id, out var now) && now.Snapshot == record.Snapshot)
                {
                    _plans[record.Id] = (record.Snapshot, plan);
                    Refresh();
                }
            });
        }));
    }

    private void EnsurePreview(FileRecord record)
    {
        if (record.IsMissing || (_previewed.TryGetValue(record.Id, out var seen) && seen == record.Snapshot))
        {
            return;
        }

        _previewed[record.Id] = record.Snapshot;
        Track(Task.Run(async () =>
        {
            var preview = await _previews.LoadAsync(record);
            _post(() =>
            {
                if (_items.TryGetValue(record.Id, out var item)
                    && _previewed.TryGetValue(record.Id, out var now) && now == record.Snapshot)
                {
                    item.Preview = preview;
                    if (item == _selected)
                    {
                        UpdateStage();
                    }

                    UpdateStations(_catalog.Files);
                }
            });
        }));
    }

    private void UpdateHeader(List<FileItemViewModel> items)
    {
        var pending = items.Where(i => !i.IsDone && !i.IsMissing).ToList();
        var done = items.Count(i => i.IsDone);
        var clashes = pending.Count(i => i.HasClash);
        Title = _showingDecided ? _loc["DecidedTitle"] : pending.Count switch
        {
            0 => _loc["WaitNone"],
            1 => _loc["WaitOne"],
            var n => _loc.Format("WaitMany", n),
        };
        ClashTitle = clashes == 0 ? "" : _loc.Format("ClashAttn", clashes);
        StrongCount = pending.Count(i => i.Suggestion.Level == SuggestionLevel.Strong);
        UnsureCount = pending.Count - StrongCount;
        DoneText = $"{done}/{pending.Count + done}";
        Badge = pending.Count == 0 ? "" : pending.Count.ToString(_loc.Culture);
        Progress = Enumerable.Range(0, Math.Min(pending.Count + done, 24)).Select(i => i < done).ToList();
        Raise(nameof(Badge));
        Raise(nameof(Progress));
        Raise(nameof(PendingOn));
        Raise(nameof(DecidedOn));
        MovedCount = items.Count(i => i.Record.IsFiled);
        Raise(nameof(MovedCount));
        LinkedCount = items.Count(i => _catalog.CollectionsOf(i.Id).Count > 0);
        HeldCount = items.Count(i => i.Record.Disposition == FileDisposition.Held);
        IgnoredCount = items.Count(i => i.Record.Disposition == FileDisposition.Ignored);
        PreparingText = _monitorStatus.PendingCount > 0 ? _loc.Format("Preparing", _monitorStatus.PendingCount) : "";
        foreach (var name in new[]
        {
            nameof(Title), nameof(ClashTitle), nameof(HasClashes), nameof(StrongCount), nameof(UnsureCount),
            nameof(DoneText), nameof(LinkedCount), nameof(HeldCount), nameof(IgnoredCount), nameof(PreparingText),
        })
        {
            Raise(name);
        }
    }

    private void UpdateState(int total, int visible)
    {
        State = _error != StartupError.None || _monitorStatus.State == MonitorState.FolderUnavailable ? ScreenState.Error
            : total == 0 ? (_monitorStatus.State == MonitorState.Stopped || _monitorStatus.PendingCount > 0
                ? ScreenState.Loading : ScreenState.Empty)
            : visible > 0 ? ScreenState.Work
            : _showingDecided ? ScreenState.DecidedEmpty
            : ScreenState.Zero;

        var prefix = State switch
        {
            ScreenState.Loading => "Loading",
            ScreenState.Empty => "Empty",
            ScreenState.Zero => "Zero",
            ScreenState.DecidedEmpty => "DecidedEmpty",
            ScreenState.Error => _error == StartupError.None ? "Folder" : _error.ToString(),
            _ => null,
        };
        ScreenTitle = prefix is null ? "" : _loc[prefix + "Title"];
        ScreenBody = prefix is null or "Scan" ? "" : _loc[prefix + "Body"];
        ScreenDetail = State != ScreenState.Error ? "" : _error == StartupError.None ? WatchedPath : _errorDetail;
        if (State is ScreenState.Loading or ScreenState.Error)
        {
            // Nothing can be said about waiting files yet.
            Title = _loc["Inbox"];
            Raise(nameof(Title));
        }
        Raise(nameof(State));
        Raise(nameof(ScreenTitle));
        Raise(nameof(ScreenBody));
        Raise(nameof(ScreenDetail));
    }

    private void UpdateStage()
    {
        if (_selected is not { } item)
        {
            Stage = null;
            return;
        }

        var record = item.Record;

        // Each term is marked once in the name, even when two reasons rest on it.
        var terms = item.Suggestion.Reasons
            .Where(r => r.Code is ReasonCode.ProjectMarkerInName or ReasonCode.ToolNameInName)
            .Select(r => r.Arguments[0]).Distinct().ToList();

        var preview = item.IsMissing ? PreviewContent.None : item.Preview;

        Stage = new StageViewModel
        {
            ShowPicture = preview.HasPicture,
            ShowText = preview.Text is not null,
            PreviewNote = item.IsMissing ? _loc["NotFound"]
                : preview.IsTinyImage ? _loc.Format("TinyImage", preview.PixelWidth, preview.PixelHeight)
                : _loc["NoPreview"],
            File = item,
            Tone = item.Tone,
            Level = record.IsFiled ? _loc["Moved"] : LevelText(item.Tone),
            Bars = record.IsFiled ? 0 : item.Suggestion.Level switch
            {
                SuggestionLevel.Strong => 3,
                SuggestionLevel.Uncertain => 2,
                _ => 0,
            },
            Meta = $"{item.Extension} · {Formats.Size(record.Snapshot.Size, _loc.Culture)} · {DayText(record.FirstSeenUtc)} {item.Time}",
            State = record.IsMissing ? _loc["NotFound"] : record.IsFiled ? "" : StateText(record),
            Headline = Headline(item),
            Name = NameHighlighter.Mark(record.Name, terms.Select((term, i) => (term, i + 1)).ToList()),
            Reasons = record.IsFiled ? [] : Reasons(item, terms),
            CurrentPath = record.Path,
            Crumbs = ShortText.CrumbSegments(Path.GetDirectoryName(record.Path) ?? record.Path, Root),
            LitMark = _stage?.File == item ? _stage.LitMark : 0,
        };
    }

    private List<ReasonViewModel> Reasons(FileItemViewModel item, List<string> terms)
    {
        var reasons = new List<ReasonViewModel>();
        void Add(string label, string text, int mark = 0) => reasons.Add(
            new ReasonViewModel { Number = reasons.Count + 1, Mark = mark, Label = _loc[label], Text = text });

        foreach (var reason in item.Suggestion.Reasons)
        {
            switch (reason.Code)
            {
                case ReasonCode.ProjectMarkerInName:
                    Add("LabelFileName", _loc.Format("ReasonMarker", [.. reason.Arguments]),
                        terms.IndexOf(reason.Arguments[0]) + 1);
                    break;
                case ReasonCode.ToolNameInName:
                    Add("LabelFileName", _loc.Format("ReasonTool", [.. reason.Arguments]),
                        terms.IndexOf(reason.Arguments[0]) + 1);
                    break;
                case ReasonCode.MatchesSeveralProjects:
                    Add("LabelAliases", _loc.Format("ReasonSeveral", string.Join(", ", reason.Arguments)));
                    break;
                case ReasonCode.ToolNameOnly:
                    Add("LabelFileName", _loc["ReasonToolOnly"]);
                    break;
                default:
                    Add("LabelFileName", _loc["ReasonNothing"]);
                    break;
            }
        }

        if (_plans.TryGetValue(item.Id, out var cached)
            && cached.Plan?.Issues.FirstOrDefault(i => i.Code == PlanIssueCode.SourceInGitRepository) is { } git)
        {
            Add("LabelRepo", _loc.Format("Issue_SourceInGitRepository_Note", git.Arguments[0]));
        }

        return reasons;
    }

    private IReadOnlyList<Segment> Headline(FileItemViewModel item)
    {
        if (item.IsMissing)
        {
            return [new Segment(_loc["HeadMissing"])];
        }

        if (item.Record.IsFiled)
        {
            var home = Path.GetDirectoryName(item.Record.Path) ?? item.Record.Path;
            return Sentences.Fill(_loc["HeadMoved"], new Segment(Path.GetFileName(home), SegmentKind.Emphasis));
        }

        var suggestion = item.Suggestion;
        var names = suggestion.CollectionIds
            .Select(id => _projects.FirstOrDefault(p => p.Collection.Id == id)?.Collection.Name ?? "")
            .ToList();
        static Segment Strong(string text) => new(text, SegmentKind.Emphasis);

        if (suggestion.TargetFolder is { } folder)
        {
            return Sentences.Fill(_loc["HeadMove"], Strong(Path.GetFileName(folder)));
        }

        if (suggestion.Action == SuggestedAction.Link)
        {
            return names.Count switch
            {
                1 => Sentences.Fill(_loc["HeadLink1"], Strong(names[0])),
                2 => Sentences.Fill(_loc["HeadLink2"], Strong(names[0]), Strong(names[1])),
                _ => Sentences.Fill(_loc["HeadLinkMany"], Strong(string.Join(", ", names))),
            };
        }

        return names.Count switch
        {
            0 => [new Segment(_loc["HeadNone"])],
            1 => Sentences.Fill(_loc["HeadUnsureOne"], Strong(names[0])),
            2 => Sentences.Fill(_loc["HeadUnsure"], Strong(names[0]), Strong(names[1]),
                new Segment(Sentences.TurkishQuestionParticle(names[0])),
                new Segment(Sentences.TurkishQuestionParticle(names[1]))),
            _ => Sentences.Fill(_loc["HeadUnsureMany"], Strong(string.Join(", ", names))),
        };
    }

    private string Short(string folder) => string.Join(" › ", ShortText.Crumbs(folder, Root));

    private void UpdateStations(IReadOnlyList<FileRecord> files)
    {
        var item = _selected;
        var linkedToSelected = item is null
            ? []
            : _catalog.CollectionsOf(item.Id).Select(c => c.Id).ToHashSet();

        foreach (var station in Stations)
        {
            var members = files.Where(f => _catalog.CollectionsOf(f.Id).Any(c => c.Id == station.Id)).ToList();
            station.Count = members.Count;
            station.CountLabel = _loc[members.Count == 1 ? "CountOne" : "CountMany"];
            station.Recent = members
                .OrderByDescending(f => f.FirstSeenUtc)
                .Take(3)
                .Select(f => new RecentFile(f.Name, _items.GetValueOrDefault(f.Id)?.Preview ?? PreviewContent.None))
                .Reverse()
                .ToList();

            var suggested = item is { IsMissing: false, Record.IsFiled: false }
                && item.Suggestion.CollectionIds.Contains(station.Id);
            station.Role = linkedToSelected.Contains(station.Id) ? StationRole.Linked
                : !suggested ? StationRole.Idle
                : item!.Suggestion.Action switch
                {
                    SuggestedAction.Move => StationRole.Move,
                    SuggestedAction.Link => StationRole.Link,
                    _ => StationRole.Maybe,
                };
            station.What = station.Role switch
            {
                StationRole.Move => _loc["WillMoveTo"],
                StationRole.Link => _loc["WillLink"],
                StationRole.Maybe => _loc["MaybeHere"],
                StationRole.Linked => _loc["Linked"],
                _ => "",
            };
            station.NewPath = station.Role == StationRole.Move && item!.Suggestion.TargetFolder is { } folder
                ? PathDiff.Split(Path.Combine(folder, item.Name), item.Record.Path)
                : [];
            station.Clash = station.Role == StationRole.Move && item!.HasClash ? _loc["Issue_TargetExists_Title"] : "";
            station.NewCrumbs = station.Role == StationRole.Move && item!.Suggestion.TargetFolder is { } target
                ? ShortText.CrumbSegments(target, Root, mark: true)
                : [];
            station.CanLink = Actionable is not null && !linkedToSelected.Contains(station.Id);
            station.CanMoveHere = Actionable is { } actionable && FolderOf(actionable, station.Id) is { } to
                && !string.Equals(to, Path.GetDirectoryName(actionable.Record.Path), StringComparison.OrdinalIgnoreCase);
            station.RecommendMove = station.Role == StationRole.Move && station.CanMoveHere;
            station.RecommendLink = station.Role == StationRole.Link && station.CanLink;
            station.MoveName = $"{_loc["MoveHere"]}: {station.Name}";
            station.MoveNote = Actionable is { } moving && FolderOf(moving, station.Id) is { } destination
                ? _loc.Format("NewPlace", Short(destination)) : "";
            station.AddNote = Actionable is { } staying
                ? _loc.Format("StaysIn", Short(Path.GetDirectoryName(staying.Record.Path) ?? staying.Record.Path))
                : "";
            station.LinkName = $"{_loc["LinkHere"]}: {station.Name}";
        }

        ManyHint = Actionable is not null && Stations.Count(s => s.Role == StationRole.Link && s.CanLink) > 1
            ? _loc.Format("ManyKey", _loc["KeyLink"]) : "";
        Raise(nameof(ManyHint));
        HasNoTarget = item is { Record.IsFiled: false } && Stations.All(s => s.Role == StationRole.Idle);
        Raise(nameof(HasNoTarget));
        LinkHereCommand.RaiseCanExecuteChanged();
        MoveHereCommand.RaiseCanExecuteChanged();
    }

    private void RaiseActions()
    {
        foreach (var name in new[]
        {
            nameof(CanMove), nameof(CanLink), nameof(CanHold), nameof(CanIgnore),
            nameof(RecommendMove), nameof(RecommendLink), nameof(RecommendHold),
        })
        {
            Raise(name);
        }

        MoveCommand.RaiseCanExecuteChanged();
        LinkCommand.RaiseCanExecuteChanged();
        HoldCommand.RaiseCanExecuteChanged();
        IgnoreCommand.RaiseCanExecuteChanged();
        Raise(nameof(CanPick));
        PickCommand.RaiseCanExecuteChanged();
        Raise(nameof(IsSelectedFiled));
        Raise(nameof(CanUndoSelected));
        Raise(nameof(MovedTo));
        UndoSelectedCommand.RaiseCanExecuteChanged();
    }

    private string StateText(FileRecord record) => record.IsFiled ? _loc["Moved"] : record.Disposition switch
    {
        FileDisposition.Held => _loc["Held"],
        FileDisposition.Ignored => _loc["Ignored"],
        _ => _catalog.CollectionsOf(record.Id).Count > 0 ? _loc["Linked"] : "",
    };

    private string LevelText(Tone tone) => tone switch
    {
        Tone.Strong => _loc["Strong"],
        Tone.Link => _loc["LevelAdd"],
        Tone.Unsure => _loc["Unsure"],
        _ => _loc["NoneLevel"],
    };

    private string DayText(DateTime utc)
    {
        var day = utc.ToLocalTime().Date;
        var today = _time.GetLocalNow().Date;
        return day == today ? _loc["Today"]
            : day == today.AddDays(-1) ? _loc["Yesterday"]
            : day.ToString("d", _loc.Culture);
    }
}
