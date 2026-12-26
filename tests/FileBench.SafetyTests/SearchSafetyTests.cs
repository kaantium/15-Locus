using FileBench.App.Localization;
using FileBench.App.ViewModels;
using FileBench.Core.Collections;
using FileBench.Core.Files;

namespace FileBench.SafetyTests;

/// <summary>
/// Negative tests for the uncommitted search and note screen. Fictional names, an in-memory catalog and no
/// folder on disk: nothing here reads or changes a real file.
/// </summary>
public sealed class SearchSafetyTests
{
    private const string Folder = @"C:\FB-Fixture\Inbox";

    private static FileSnapshot Snap(string name, ulong id) =>
        new(Path.Combine(Folder, name), new FileIdentity(9, 0, id), 10,
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "h" + id);

    private static ScanResult Scan(params FileSnapshot[] files) => new(
        Folder, true, files, files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0);

    private static InMemoryFileCatalog CatalogWith(params FileSnapshot[] files)
    {
        var catalog = new InMemoryFileCatalog();
        catalog.Reconcile(Scan(files));
        return catalog;
    }

    private static SearchViewModel Screen(InMemoryFileCatalog catalog, List<Guid>? shown = null) =>
        new(new Loc("tr"), catalog, action => action(), id => shown?.Add(id), () => { });

    [Fact]
    public void Lone_surrogate_in_the_query_does_not_throw()
    {
        var screen = Screen(CatalogWith(Snap("kalibre.txt", 1)));

        var ex = Record.Exception(() => screen.Query = "kal\uD800ibre");

        Assert.Null(ex);
    }

    [Fact]
    public void Noncharacter_FFFF_in_the_query_does_not_throw()
    {
        var screen = Screen(CatalogWith(Snap("kalibre.txt", 1)));

        var ex = Record.Exception(() => screen.Query = "kalibre\uFFFF");

        Assert.Null(ex);
    }

    [Fact]
    public void Noncharacter_FFFF_in_a_file_name_does_not_break_search_of_other_files()
    {
        var catalog = CatalogWith(Snap("kalibre\uFFFF.txt", 1), Snap("kalibre-b.txt", 2));

        var ex = Record.Exception(() => catalog.Search("kalibre"));

        Assert.Null(ex);
    }

    [Fact]
    public void Noncharacter_FFFF_in_a_note_does_not_break_search()
    {
        var catalog = CatalogWith(Snap("kalibre.txt", 1));
        var id = catalog.Files.Single().Id;
        Assert.True(catalog.SetNote(id, "not\uFFFF"));

        var ex = Record.Exception(() => catalog.Search("not"));

        Assert.Null(ex);
    }

    [Fact]
    public void A_note_of_exactly_500_characters_is_kept_and_501_is_refused_without_change()
    {
        var catalog = CatalogWith(Snap("kalibre.txt", 1));
        var id = catalog.Files.Single().Id;
        var ok = new string('a', 500);
        Assert.True(catalog.SetNote(id, ok));

        Assert.False(catalog.SetNote(id, new string('b', 501)));

        Assert.Equal(ok, catalog.Find(id)!.Note);
    }

    [Fact]
    public void Surrounding_spaces_do_not_count_against_the_note_limit()
    {
        var catalog = CatalogWith(Snap("kalibre.txt", 1));
        var id = catalog.Files.Single().Id;

        Assert.True(catalog.SetNote(id, "   " + new string('a', 500) + "   "));
        Assert.Equal(500, catalog.Find(id)!.Note.Length);
    }

    [Fact]
    public void A_file_missing_from_disk_cannot_be_shown_in_the_inbox()
    {
        var shown = new List<Guid>();
        var catalog = CatalogWith(Snap("kalibre.txt", 1));
        var id = catalog.Files.Single().Id;
        // The next scan no longer lists the file: it becomes missing, and its record stays.
        catalog.Reconcile(new ScanResult(Folder, true, new List<FileSnapshot>(), new HashSet<string>(), 0));
        Assert.True(catalog.Find(id)!.IsMissing);

        var screen = Screen(catalog, shown);
        screen.Query = "kalibre";
        screen.Selected = screen.Results.Single();

        Assert.False(screen.ShowInInboxCommand.CanExecute(null));
        screen.ShowInInboxCommand.Execute(null);
        Assert.Empty(shown);
    }

    [Fact]
    public void Turkish_capital_dotted_I_in_the_query_matches_a_plain_i_name()
    {
        var catalog = CatalogWith(Snap("isik.txt", 1));
        var screen = Screen(catalog);

        screen.Query = "İSİK";

        Assert.Single(screen.Results);
    }

    [Fact]
    public void Combining_mark_alone_in_the_query_does_not_throw()
    {
        var screen = Screen(CatalogWith(Snap("kalibre.txt", 1)));

        var ex = Record.Exception(() => screen.Query = "\u0301\u0307");

        Assert.Null(ex);
    }
}
