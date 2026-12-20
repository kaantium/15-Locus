using System.Collections.ObjectModel;
using FileBench.App.Localization;
using FileBench.App.Mvvm;
using FileBench.App.Presentation;

namespace FileBench.App.ViewModels;

public enum PickKind
{
    /// <summary>Link to a collection; the file stays.</summary>
    Link,

    /// <summary>Ask to move into a collection's folder.</summary>
    Move,

    /// <summary>Choose any folder in the Windows dialog, then ask.</summary>
    Browse,
}

public sealed class PickRow : ObservableObject
{
    private bool _isChecked;

    public required PickKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>Full folder path, or what the dialog does.</summary>
    public string Sub { get; init; } = "";

    public string Note { get; init; } = "";

    public bool IsEnabled { get; init; } = true;

    public Guid CollectionId { get; init; }

    public string Folder { get; init; } = "";

    /// <summary>Heading above the row; empty when it belongs to the group above.</summary>
    public string Group { get; set; } = "";

    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    public override string ToString() => Kind == PickKind.Link ? $"{Title}, {Note}" : $"{Title}, {Sub}";
}

/// <summary>"Other target…": every collection to link to and every folder to move to, searchable.</summary>
public sealed class PickerViewModel : ObservableObject
{
    private readonly Loc _loc;
    private readonly IReadOnlyList<PickRow> _all;
    private string _query = "";
    private PickRow? _current;

    public PickerViewModel(Loc loc, Guid fileId, string fileName, IReadOnlyList<PickRow> rows)
    {
        _loc = loc;
        _all = rows;
        FileId = fileId;
        FileName = ShortText.Soft(fileName);
        foreach (var row in rows)
        {
            row.PropertyChanged += (_, _) =>
            {
                Raise(nameof(ApplyText));
                Raise(nameof(CanApply));
                Raise(nameof(Summary));
            };
        }

        Filter();
    }

    public Guid FileId { get; }

    public string FileName { get; }

    public ObservableCollection<PickRow> Rows { get; } = [];

    public bool HasNoMatch => Rows.All(r => r.Kind == PickKind.Browse);

    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value))
            {
                Filter();
            }
        }
    }

    public PickRow? Current { get => _current; set => Set(ref _current, value); }

    /// <summary>Collections ticked, also those the search hides.</summary>
    public IReadOnlyList<Guid> Ticked => _all.Where(r => r.Kind == PickKind.Link && r.IsChecked).Select(r => r.CollectionId).ToList();

    public bool CanApply => Ticked.Count > 0;

    public string ApplyText => _loc.Format("PickApply", Ticked.Count);

    /// <summary>Names of the ticked collections, so none is linked unseen behind a search.</summary>
    public string Summary => CanApply
        ? _loc.Format("PickWill", string.Join(", ", _all.Where(r => r.Kind == PickKind.Link && r.IsChecked).Select(r => r.Title)))
        : "";

    /// <summary>Moves the highlight over the rows that can be chosen.</summary>
    public void Step(int delta)
    {
        var at = _current is null ? -1 : Rows.IndexOf(_current);
        for (var i = at + delta; i >= 0 && i < Rows.Count; i += delta)
        {
            if (Rows[i].IsEnabled)
            {
                Current = Rows[i];
                return;
            }
        }
    }

    public void Toggle(PickRow row)
    {
        if (row is { Kind: PickKind.Link, IsEnabled: true })
        {
            Current = row;
            row.IsChecked = !row.IsChecked;
        }
    }

    private void Filter()
    {
        var compare = _loc.Culture.CompareInfo;
        Rows.Clear();
        PickKind? group = null;
        foreach (var row in _all)
        {
            if (row.Kind != PickKind.Browse && _query.Trim().Length > 0
                && compare.IndexOf(row.Title + " " + row.Sub, _query.Trim(), System.Globalization.CompareOptions.IgnoreCase) < 0)
            {
                continue;
            }

            // Folders and "choose a folder" share the move heading.
            var kind = row.Kind == PickKind.Link ? PickKind.Link : PickKind.Move;
            row.Group = kind == group ? "" : _loc[kind == PickKind.Link ? "PickLink" : "PickMove"];
            group = kind;
            Rows.Add(row);
        }

        Current = Rows.FirstOrDefault(r => r.IsEnabled);
        Raise(nameof(HasNoMatch));
    }
}
