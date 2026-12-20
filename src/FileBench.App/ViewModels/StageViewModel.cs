using FileBench.App.Mvvm;
using FileBench.App.Presentation;

namespace FileBench.App.ViewModels;

public sealed class ReasonViewModel
{
    public required int Number { get; init; }

    /// <summary>Number of the mark in the file name this reason points at; 0 when there is none.</summary>
    public int Mark { get; init; }

    public required string Label { get; init; }

    public required string Text { get; init; }

    public override string ToString() => $"{Number}. {Label}: {Text}";
}

/// <summary>The card of the selected file.</summary>
public sealed class StageViewModel : ObservableObject
{
    private int _litMark;

    public required FileItemViewModel File { get; init; }

    public required Tone Tone { get; init; }

    public required string Level { get; init; }

    /// <summary>Confidence bars, 0 to 3. Never a percentage.</summary>
    public required int Bars { get; init; }

    public required string Meta { get; init; }

    public required string State { get; init; }

    public required IReadOnlyList<Segment> Headline { get; init; }

    public required IReadOnlyList<Segment> Name { get; init; }

    public required IReadOnlyList<ReasonViewModel> Reasons { get; init; }

    public int ReasonColumns => Math.Clamp(Reasons.Count, 1, 3);

    public required string CurrentPath { get; init; }

    /// <summary>The current folder, shortened.</summary>
    public required IReadOnlyList<Segment> Crumbs { get; init; }

    public required bool ShowPicture { get; init; }

    public required bool ShowText { get; init; }

    public bool ShowPlaceholder => !ShowPicture && !ShowText;

    public required string PreviewNote { get; init; }

    public bool HasState => State.Length > 0;

    public int LitMark { get => _litMark; set => Set(ref _litMark, value); }
}
