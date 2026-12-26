using FileBench.App.Localization;
using FileBench.App.Presentation;
using FileBench.App.ViewModels;
using FileBench.Core.Files;

namespace FileBench.App.Tests;

/// <summary>The search screen's view model, on a catalog in memory. Names are fictional.</summary>
public class SearchTests
{
    private static FileSnapshot Snapshot(string name) =>
        new(Harness.Inbox + "\\" + name, new FileIdentity(1, 0, (ulong)name.GetHashCode() & 0xFFFF), 70,
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "H" + name);

    private static InMemoryFileCatalog CatalogWith(params string[] names)
    {
        var catalog = new InMemoryFileCatalog();
        var snapshots = names.Select(Snapshot).ToList();
        catalog.Reconcile(new ScanResult(
            Harness.Inbox, true, snapshots, snapshots.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
        return catalog;
    }

    private static SearchViewModel Screen(InMemoryFileCatalog catalog, Action? close = null, Action<Guid>? show = null) =>
        new(new Loc("tr"), catalog, action => action(), show ?? (_ => { }), close ?? (() => { }));

    [Fact]
    public void Dotted_and_dotless_i_match_each_other_but_s_cedilla_does_not()
    {
        var catalog = CatalogWith("IŞIK ölçüm özeti.txt", "isik notu.txt");
        var screen = Screen(catalog);

        screen.Query = "ışık";
        Assert.Equal(["IŞIK ölçüm özeti.txt"], screen.Results.Select(r => r.Name));

        screen.Query = "ISIK";
        Assert.Equal(["isik notu.txt"], screen.Results.Select(r => r.Name));
    }

    [Fact]
    public void Matches_are_emphasised_in_the_name_and_the_note()
    {
        var catalog = CatalogWith("Kalibre ayar tablosu.xlsx");
        var file = catalog.Files.Single();
        catalog.SetNote(file.Id, "Kalibre için not");
        var screen = Screen(catalog);

        screen.Query = "kalibre";
        var hit = screen.Results.Single();
        Assert.Equal(["Kalibre", " ayar tablosu.xlsx"], hit.NameSegments.Select(s => s.Text));
        Assert.Equal(SegmentKind.Emphasis, hit.NameSegments[0].Kind);
        Assert.Equal(["Kalibre", " için not"], hit.NoteSegments.Select(s => s.Text));
    }

    [Fact]
    public void Filters_count_each_status_and_show_only_that_status()
    {
        var catalog = CatalogWith("kalibre-a.txt", "kalibre-b.txt");
        catalog.SetDisposition(catalog.Files.First(f => f.Name == "kalibre-b.txt").Id, FileDisposition.Held);
        var screen = Screen(catalog);

        screen.Query = "kalibre";
        Assert.Equal(2, screen.Filters.Single(f => f.Filter == SearchFilter.All).Count);
        Assert.Equal(1, screen.Filters.Single(f => f.Filter == SearchFilter.Held).Count);

        screen.Filter = SearchFilter.Held;
        Assert.Equal(["kalibre-b.txt"], screen.Results.Select(r => r.Name));
        Assert.True(screen.Filters.Single(f => f.Filter == SearchFilter.Held).IsOn);
    }

    [Fact]
    public void A_query_with_no_status_match_says_how_many_other_results_there_are()
    {
        var catalog = CatalogWith("kalibre.txt");
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        screen.Filter = SearchFilter.Missing;

        Assert.True(screen.IsNone);
        Assert.Equal(1, screen.OtherStatusCount);
    }

    [Fact]
    public void A_note_longer_than_500_characters_is_refused_and_the_old_note_stays()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        catalog.SetNote(file.Id, "eski not");
        var screen = Screen(catalog);
        screen.Query = "kalibre";

        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = new string('a', 501);
        screen.SaveNoteCommand.Execute(null);

        Assert.True(screen.IsEditingNote);
        Assert.NotEqual("", screen.NoteError);
        Assert.Equal("eski not", catalog.Find(file.Id)!.Note);
    }

    [Fact]
    public void A_note_of_500_characters_is_saved_and_only_in_the_catalog()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var screen = Screen(catalog);
        screen.Query = "kalibre";

        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = new string('b', 500);
        screen.SaveNoteCommand.Execute(null);

        Assert.False(screen.IsEditingNote);
        Assert.Equal(500, catalog.Find(file.Id)!.Note.Length);
        Assert.Equal(500, screen.Results.Single().Note.Length);
    }

    [Fact]
    public void Changing_the_file_with_a_changed_draft_asks_first_and_keeps_the_selection()
    {
        var catalog = CatalogWith("kalibre-a.txt", "kalibre-b.txt");
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        var first = screen.Selected!;

        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";
        screen.Selected = screen.Results.Single(r => r != first);

        Assert.True(screen.IsEditingNote);
        Assert.True(screen.IsConfirmingDraft);
        Assert.Same(first, screen.Selected);
        Assert.Equal("yarım", screen.NoteDraft);
        Assert.Equal("", catalog.Find(first.Id)!.Note);
    }

    [Fact]
    public void Discard_on_the_question_drops_the_draft_and_then_selects_the_other_file()
    {
        var catalog = CatalogWith("kalibre-a.txt", "kalibre-b.txt");
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        var first = screen.Selected!;
        var second = screen.Results.Single(r => r != first);

        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";
        screen.Selected = second;
        screen.DiscardDraftCommand.Execute(null);

        Assert.False(screen.IsEditingNote);
        Assert.False(screen.IsConfirmingDraft);
        Assert.Equal(second.Id, screen.Selected!.Id);
        Assert.Equal("", catalog.Find(first.Id)!.Note);
    }

    [Fact]
    public void Keep_editing_on_the_question_keeps_the_draft_and_the_selection()
    {
        var catalog = CatalogWith("kalibre-a.txt", "kalibre-b.txt");
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        var first = screen.Selected!;

        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";
        screen.Selected = screen.Results.Single(r => r != first);
        screen.KeepDraftCommand.Execute(null);

        Assert.True(screen.IsEditingNote);
        Assert.False(screen.IsConfirmingDraft);
        Assert.Same(first, screen.Selected);
        Assert.Equal("yarım", screen.NoteDraft);
        Assert.Equal("", catalog.Find(first.Id)!.Note);
    }

    [Fact]
    public void Escape_steps_back_one_level_at_a_time()
    {
        var catalog = CatalogWith("kalibre.txt");
        var closed = 0;
        var screen = Screen(catalog, close: () => closed++);
        screen.Query = "kalibre";

        screen.BeginNoteCommand.Execute(null);
        screen.EscapeCommand.Execute(null);
        Assert.False(screen.IsEditingNote);
        Assert.Equal(0, closed);

        screen.EscapeCommand.Execute(null);
        Assert.Equal("", screen.Query);
        Assert.Equal(0, closed);

        screen.EscapeCommand.Execute(null);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void A_file_that_is_not_on_disk_cannot_be_shown_in_the_inbox()
    {
        var catalog = CatalogWith("kalibre.txt");
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        Assert.True(screen.ShowInInboxCommand.CanExecute(null));

        catalog.Reconcile(new ScanResult(Harness.Inbox, true, [], new HashSet<string>(), 0));
        screen.Refresh();

        Assert.Equal(SearchFilter.All, screen.Filter);
        var missing = screen.Results.Single();
        Assert.True(missing.IsMissing);
        Assert.False(screen.ShowInInboxCommand.CanExecute(null));
    }

    [Fact]
    public async Task Show_in_inbox_closes_the_search_and_selects_the_file()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Tool);
        h.Model.OpenSearchCommand.Execute(null);
        Assert.True(h.Model.IsSearchOpen);

        h.Model.Search.Query = "Calibrix_ekran";
        h.Model.Search.ShowInInboxCommand.Execute(null);

        Assert.False(h.Model.IsSearchOpen);
        Assert.Equal(Harness.Tool, h.Model.Selected?.Name);
    }

    [Fact]
    public async Task Opening_the_search_closes_settings()
    {
        var h = new Harness();
        await h.Arrive(Harness.Tool);

        h.Model.OpenSettingsCommand.Execute(null);
        h.Model.OpenSearchCommand.Execute(null);
        Assert.True(h.Model.IsSearchOpen);
        Assert.False(h.Model.IsSettingsOpen);
        Assert.False(h.Model.PendingOn);    }

    [Fact]
    public void Esc_with_a_changed_draft_asks_and_drops_nothing_until_a_choice()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";

        screen.EscapeCommand.Execute(null);
        Assert.True(screen.IsConfirmingDraft);
        Assert.True(screen.IsEditingNote);
        Assert.Equal("", catalog.Find(file.Id)!.Note);

        // Esc on the question means "keep editing".
        screen.EscapeCommand.Execute(null);
        Assert.False(screen.IsConfirmingDraft);
        Assert.True(screen.IsEditingNote);
        Assert.Equal("yarım", screen.NoteDraft);

        screen.EscapeCommand.Execute(null);
        screen.DiscardDraftCommand.Execute(null);
        Assert.False(screen.IsEditingNote);
        Assert.Equal("", catalog.Find(file.Id)!.Note);
    }

    [Fact]
    public void Saving_from_the_question_stores_the_draft()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";

        screen.EscapeCommand.Execute(null);
        screen.SaveNoteCommand.Execute(null);

        Assert.False(screen.IsConfirmingDraft);
        Assert.False(screen.IsEditingNote);
        Assert.Equal("yarım", catalog.Find(file.Id)!.Note);
    }

    [Fact]
    public void A_draft_whose_file_goes_missing_under_another_status_is_kept_and_cannot_be_saved()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var screen = Screen(catalog);
        screen.Query = "kalibre";
        screen.Filter = SearchFilter.Waiting;
        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";

        catalog.Reconcile(new ScanResult(Harness.Inbox, true, [], new HashSet<string>(), 0));
        screen.Refresh();

        Assert.True(screen.IsEditingNote);
        Assert.True(screen.IsDraftOnMissingFile);
        Assert.Equal("yarım", screen.NoteDraft);
        Assert.False(screen.SaveNoteCommand.CanExecute(null));

        screen.SaveNoteCommand.Execute(null);
        Assert.True(screen.IsEditingNote);
        Assert.Equal("", catalog.Find(file.Id)!.Note);

        // Back in the results, the same draft is still there and still cannot be saved.
        screen.Filter = SearchFilter.All;
        Assert.True(screen.IsEditingNote);
        Assert.True(screen.IsDraftOnMissingFile);
        Assert.Equal("yarım", screen.NoteDraft);

        screen.DiscardDraftCommand.Execute(null);
        Assert.False(screen.IsEditingNote);
    }

    [Fact]
    public void Show_in_inbox_with_a_changed_draft_asks_first_and_opens_only_on_a_choice()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var shown = new List<Guid>();
        var screen = Screen(catalog, show: shown.Add);
        screen.Query = "kalibre";
        screen.BeginNoteCommand.Execute(null);
        screen.NoteDraft = "yarım";

        screen.ShowInInboxCommand.Execute(null);
        Assert.Empty(shown);
        Assert.True(screen.IsConfirmingDraft);
        Assert.True(screen.IsEditingNote);

        screen.DiscardDraftCommand.Execute(null);
        Assert.Equal([file.Id], shown);
        Assert.False(screen.IsEditingNote);
        Assert.Equal("", catalog.Find(file.Id)!.Note);
    }

    [Fact]
    public void Show_in_inbox_with_an_unchanged_draft_ends_the_edit_before_opening()
    {
        var catalog = CatalogWith("kalibre.txt");
        var file = catalog.Files.Single();
        var shown = new List<Guid>();
        var screen = Screen(catalog, show: shown.Add);
        screen.Query = "kalibre";
        screen.BeginNoteCommand.Execute(null);

        screen.ShowInInboxCommand.Execute(null);

        Assert.Equal([file.Id], shown);
        Assert.False(screen.IsEditingNote);
        Assert.False(screen.IsConfirmingDraft);
    }

    [Fact]
    public async Task Show_in_inbox_from_the_main_screen_never_leaves_an_editor_open()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Tool);
        h.Model.OpenSearchCommand.Execute(null);
        h.Model.Search.Query = "Calibrix_ekran";
        h.Model.Search.BeginNoteCommand.Execute(null);
        h.Model.Search.NoteDraft = "yarım";

        h.Model.Search.ShowInInboxCommand.Execute(null);
        Assert.True(h.Model.IsSearchOpen);
        Assert.True(h.Model.Search.IsConfirmingDraft);

        h.Model.Search.DiscardDraftCommand.Execute(null);
        Assert.False(h.Model.Search.IsEditingNote);
        Assert.False(h.Model.IsSearchOpen);
        Assert.Equal(Harness.Tool, h.Model.Selected?.Name);
    }
}
