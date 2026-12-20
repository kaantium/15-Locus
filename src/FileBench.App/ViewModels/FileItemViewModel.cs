using FileBench.App.Mvvm;
using FileBench.App.Presentation;
using FileBench.App.Services;
using FileBench.Core.Files;
using FileBench.Core.Suggestions;

namespace FileBench.App.ViewModels;

public enum Tone
{
    Strong,
    Link,
    Unsure,
    None,
}

/// <summary>One row of the queue.</summary>
public sealed class FileItemViewModel(FileRecord record, Suggestion suggestion) : ObservableObject
{
    private string _status = "";
    private string _time = "";
    private string _day = "";
    private Tone _tone;
    private bool _hasClash;
    private bool _isDone;
    private bool _isMissing;
    private string _clashText = "";
    private PreviewContent _preview = PreviewContent.None;

    public Guid Id { get; } = record.Id;

    public FileRecord Record { get; internal set; } = record;

    public Suggestion Suggestion { get; internal set; } = suggestion;

    public string Name => Record.Name;

    /// <summary>For the list: cut in the middle so the end of the name stays visible.</summary>
    public string ShortName => ShortText.Middle(Name, 23);

    public string ShorterName => ShortText.Middle(Name, 15);

    public string SoftName => ShortText.Soft(Name);

    public string Extension => System.IO.Path.GetExtension(Record.Path).TrimStart('.').ToUpperInvariant();

    public string Status { get => _status; internal set { if (Set(ref _status, value)) { Raise(nameof(AutomationName)); } } }

    public string Time { get => _time; internal set => Set(ref _time, value); }

    public string Day { get => _day; internal set => Set(ref _day, value); }

    public Tone Tone { get => _tone; internal set => Set(ref _tone, value); }

    public bool HasClash { get => _hasClash; internal set { if (Set(ref _hasClash, value)) { Raise(nameof(AutomationName)); } } }

    public string ClashText { get => _clashText; internal set => Set(ref _clashText, value); }

    public bool IsDone { get => _isDone; internal set => Set(ref _isDone, value); }

    public bool IsMissing { get => _isMissing; internal set => Set(ref _isMissing, value); }

    public PreviewContent Preview { get => _preview; internal set => Set(ref _preview, value); }

    public string AutomationName => $"{Name}, {Status}{(HasClash ? ", " + ClashText : "")}";

    internal void Update(FileRecord record, Suggestion suggestion)
    {
        Record = record;
        Suggestion = suggestion;
        Raise(nameof(Name));
        Raise(nameof(ShortName));
        Raise(nameof(ShorterName));
        Raise(nameof(SoftName));
        Raise(nameof(Extension));
        Raise(nameof(AutomationName));
    }

    public override string ToString() => AutomationName;
}
