using FileBench.App.Presentation;
using FileBench.App.ViewModels;
using FileBench.Core.Files;

namespace FileBench.App.Tests;

public class InboxTests
{
    private static async Task<Harness> Three(string language = "tr")
    {
        var h = new Harness(language);
        await h.Arrive(Harness.Strong, Harness.Both, Harness.Tool);
        return h;
    }

    private static string Headline(Harness h) => string.Concat(h.Model.Stage!.Headline.Select(s => s.Text));

    [Fact]
    public async Task A_new_file_is_listed_once_even_after_more_scans()
    {
        var h = await Three();
        await h.Scan();
        await h.Scan();

        Assert.Equal(3, h.Model.Queue.Count);
        Assert.Single(h.Model.Queue, i => i.Name == Harness.Strong);
        Assert.Equal(ScreenState.Work, h.Model.State);
    }

    [Fact]
    public async Task Strong_suggestion_recommends_move_and_shows_reasons_and_new_path()
    {
        var h = await Three();
        h.Select(Harness.Strong);

        Assert.True(h.Model.RecommendMove);
        Assert.Equal(2, h.Model.Stage!.Reasons.Count);
        Assert.Equal("Bu dosyanın yeri kuzey-feneri klasörü gibi görünüyor.", Headline(h));
        var north = h.Model.Stations.Single(s => s.Id == h.NorthId);
        Assert.Equal(StationRole.Move, north.Role);
        Assert.Equal(Harness.North + "\\" + Harness.Strong, string.Concat(north.NewPath.Select(s => s.Text)));
        Assert.Equal(StationRole.Idle, h.Model.Stations.Single(s => s.Id == h.AtlasId).Role);
    }

    [Fact]
    public async Task Tool_name_alone_recommends_hold_and_the_bar_offers_no_link()
    {
        var h = await Three();
        h.Select(Harness.Tool);

        Assert.True(h.Model.RecommendHold);
        Assert.False(h.Model.CanMove);
        Assert.False(h.Model.CanLink);
        Assert.All(h.Model.Stations, s => Assert.True(s.CanLink));
        Assert.Equal("Kuzey Feneri mi, Liman Atlas mı? Henüz belli değil; bekletmek daha doğru.", Headline(h));
    }

    [Fact]
    public async Task Link_connects_both_collections_without_touching_the_file()
    {
        var h = await Three();
        h.Select(Harness.Both);
        var id = h.Model.Selected!.Id;
        var before = h.Probe.Files.Keys.ToList();

        h.Model.LinkCommand.Execute(null);
        await h.Settle();

        Assert.Equal(2, h.Catalog.CollectionsOf(id).Count);
        Assert.DoesNotContain(h.Model.Queue, i => i.Id == id);
        Assert.NotNull(h.Model.Selected);
        Assert.All(h.Model.Stations, s => Assert.Equal(1, s.Count));
        Assert.Equal(before, h.Probe.Files.Keys.ToList());
        Assert.Equal("1/3", h.Model.DoneText);

        h.Model.ShowDecidedCommand.Execute(null);
        Assert.Equal(Harness.Both, Assert.Single(h.Model.Queue).Name);
        Assert.False(h.Model.CanLink);
    }

    [Fact]
    public async Task Link_here_connects_only_that_collection()
    {
        var h = await Three();
        h.Select(Harness.Both);
        var id = h.Model.Selected!.Id;

        h.Model.LinkHereCommand.Execute(h.Model.Stations.Single(s => s.Id == h.AtlasId));

        Assert.Equal("Liman Atlas", Assert.Single(h.Catalog.CollectionsOf(id)).Name);
    }

    [Fact]
    public async Task Hold_and_ignore_leave_the_queue_and_the_box_can_be_cleared()
    {
        var h = await Three();
        h.Model.HoldCommand.Execute(null);
        await h.Settle();
        h.Time.Advance(MainViewModel.KeyGuard);
        h.Model.IgnoreCommand.Execute(null);
        await h.Settle();
        h.Time.Advance(MainViewModel.KeyGuard);
        h.Model.HoldCommand.Execute(null);
        await h.Settle();

        Assert.Equal(ScreenState.Zero, h.Model.State);
        Assert.Equal((2, 1, 0), (h.Model.HeldCount, h.Model.IgnoredCount, h.Model.LinkedCount));
        Assert.Null(h.Model.Stage);
    }

    [Fact]
    public async Task Up_and_down_walk_the_queue_and_stop_at_the_ends()
    {
        var h = await Three();
        var first = h.Model.Queue[0];

        h.Model.MoveSelection(-1);
        Assert.Same(first, h.Model.Selected);
        h.Model.MoveSelection(1);
        Assert.Same(h.Model.Queue[1], h.Model.Selected);
        h.Model.MoveSelection(10);
        Assert.Same(h.Model.Queue[^1], h.Model.Selected);
    }

    [Theory]
    [InlineData("tr", 'e', 'a')]
    [InlineData("en", 'a', 'e')]
    public async Task Decision_letters_follow_the_language(string language, char link, char other)
    {
        var h = await Three(language);
        h.Select(Harness.Both);

        Assert.False(h.Model.HandleLetter(other));
        Assert.Equal(3, h.Model.Queue.Count);
        Assert.True(h.Model.HandleLetter(link));
        await h.Settle();
        Assert.Equal(2, h.Model.Queue.Count);
    }

    [Theory]
    [InlineData('i')]
    [InlineData('I')]
    [InlineData('ı')]
    [InlineData('İ')]
    public async Task English_ignore_accepts_every_i_of_a_Turkish_keyboard(char letter)
    {
        var h = await Three("en");

        Assert.True(h.Model.HandleLetter(letter));
        await h.Settle();

        Assert.Equal(1, h.Model.IgnoredCount);
    }

    [Fact]
    public async Task A_second_key_right_after_a_decision_is_ignored()
    {
        var h = await Three();
        h.Model.HandleLetter('k');
        h.Model.HandleLetter('k');
        await h.Settle();
        Assert.Equal(1, h.Model.HeldCount);

        h.Time.Advance(MainViewModel.KeyGuard);
        h.Model.HandleLetter('k');
        await h.Settle();
        Assert.Equal(2, h.Model.HeldCount);
    }

    [Fact]
    public async Task A_deleted_file_shows_as_not_found_and_cannot_be_decided()
    {
        var h = await Three();
        h.Select(Harness.Strong);
        h.Probe.Files.Remove(Harness.Inbox + "\\" + Harness.Strong);
        await h.Scan();

        var item = h.Model.Queue.Single(i => i.Name == Harness.Strong);
        Assert.Equal("Bulunamadı", item.Status);
        h.Model.Selected = item;
        Assert.False(h.Model.CanMove || h.Model.CanLink || h.Model.CanHold || h.Model.CanIgnore);
        Assert.Contains("2 dosya", h.Model.Title);
    }

    [Fact]
    public async Task Screens_cover_loading_empty_and_an_unreachable_folder()
    {
        var h = new Harness();
        Assert.Equal(ScreenState.Loading, h.Model.State);

        h.Monitor.Set(MonitorState.Watching, pending: 2);
        await h.Settle();
        Assert.Equal(ScreenState.Loading, h.Model.State);

        h.Monitor.Set(MonitorState.Watching);
        await h.Settle();
        Assert.Equal(ScreenState.Empty, h.Model.State);

        h.Monitor.Set(MonitorState.FolderUnavailable);
        await h.Settle();
        Assert.Equal(ScreenState.Error, h.Model.State);
        Assert.Equal(Harness.Inbox, h.Model.ScreenDetail);
    }

    [Theory]
    [InlineData(StartupError.Demo)]
    [InlineData(StartupError.Profile)]
    [InlineData(StartupError.Scan)]
    public void Startup_errors_are_shown(StartupError error)
    {
        var h = new Harness();
        h.Model.Fail(error, "detail");

        Assert.Equal(ScreenState.Error, h.Model.State);
        Assert.DoesNotContain("!", h.Model.ScreenTitle);
        Assert.DoesNotContain("!", h.Model.ScreenBody);
        Assert.Equal("detail", h.Model.ScreenDetail);
    }

    [Fact]
    public async Task A_scan_error_goes_away_when_scanning_works_again()
    {
        var h = await Three();
        h.Model.Fail(StartupError.Scan, "x");

        h.Monitor.Set(MonitorState.Watching, pending: 1);
        await h.Settle();
        Assert.Equal(ScreenState.Work, h.Model.State);

        h.Model.Fail(StartupError.Scan, "x");
        h.Model.ClearScanError();
        Assert.Equal(ScreenState.Work, h.Model.State);
    }

    [Fact]
    public async Task Changing_language_rewrites_the_screen()
    {
        var h = await Three();
        h.Select(Harness.Strong);

        h.Model.ToggleLanguageCommand.Execute(null);

        Assert.Equal("3 files are waiting for you", h.Model.Title);
        Assert.Equal("This file seems to belong in kuzey-feneri.", Headline(h));
        Assert.Equal("Move suggested", h.Model.Selected!.Status);
        Assert.Contains(h.Model.Stage!.Name, s => s.Kind == SegmentKind.Mark && s.Text == "KuzeyFeneri");
    }
}
