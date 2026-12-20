using System.IO;
using FileBench.App.Localization;
using FileBench.App.Presentation;
using FileBench.App.ViewModels;

namespace FileBench.App.Tests;

/// <summary>Choosing a target by hand: the buttons on the cards, "Other target…" and the short paths.</summary>
public class TargetTests
{
    private static async Task<Harness> Three()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Both, Harness.Tool);
        return h;
    }

    private static StationViewModel North(Harness h) => h.Model.Stations.Single(s => s.Id == h.NorthId);

    private static StationViewModel Atlas(Harness h) => h.Model.Stations.Single(s => s.Id == h.AtlasId);

    private static PickRow Row(Harness h, PickKind kind, string title) =>
        h.Model.Picker!.Rows.First(r => r.Kind == kind && r.Title.Contains(title, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task Move_here_asks_about_that_collections_folder_and_moves_nothing()
    {
        var h = await Three();
        h.Select(Harness.Strong);
        Assert.True(North(h).CanMoveHere);
        Assert.True(North(h).RecommendMove);
        Assert.False(Atlas(h).RecommendMove);

        h.Model.MoveHereCommand.Execute(Atlas(h));
        await h.Settle();

        Assert.True(h.Model.IsConfirmOpen);
        Assert.EndsWith("atlas\\" + Harness.Strong, h.Model.Confirm!.NewPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(h.Probe.Files.ContainsKey(Harness.Inbox + "\\" + Harness.Strong));
    }

    [Fact]
    public async Task Several_collections_can_be_ticked_and_linked_at_once()
    {
        var h = await Three();
        h.Select(Harness.Tool);
        var id = h.Model.Selected!.Id;
        h.Model.HandleLetter('s');
        Assert.True(h.Model.IsPickerOpen);
        Assert.False(h.Model.Picker!.CanApply);

        h.Model.Picker.Toggle(Row(h, PickKind.Link, "Kuzey"));
        h.Model.Picker.Toggle(Row(h, PickKind.Link, "Atlas"));
        Assert.Equal("Projeye ekle (2)", h.Model.Picker.ApplyText);
        h.Model.LinkPicked();
        await h.Settle();

        Assert.False(h.Model.IsPickerOpen);
        Assert.Equal(2, h.Catalog.CollectionsOf(id).Count);
        h.Model.Undo();
        Assert.Empty(h.Catalog.CollectionsOf(id));
    }

    [Fact]
    public async Task A_chosen_row_is_linked_along_with_the_hidden_ticked_one_and_both_are_named()
    {
        var h = await Three();
        h.Select(Harness.Tool);
        var id = h.Model.Selected!.Id;
        h.Model.PickCommand.Execute(null);
        h.Model.Picker!.Toggle(Row(h, PickKind.Link, "Atlas"));
        h.Model.Picker.Query = "Kuzey";
        Assert.Contains("Atlas", h.Model.Picker.Summary);

        h.Model.Choose(h.Model.Picker.Current!);
        await h.Settle();

        Assert.Equal(2, h.Catalog.CollectionsOf(id).Count);
    }

    [Fact]
    public async Task Choosing_one_collection_links_only_that_one_and_it_is_then_marked_linked()
    {
        var h = await Three();
        h.Select(Harness.Both);
        var id = h.Model.Selected!.Id;
        h.Model.PickCommand.Execute(null);
        h.Model.Choose(Row(h, PickKind.Link, "Atlas"));
        await h.Settle();
        Assert.Single(h.Catalog.CollectionsOf(id));

        h.Model.ShowingDecided = true;
        h.Model.PickCommand.Execute(null);

        Assert.False(Row(h, PickKind.Link, "Atlas").IsEnabled);
        Assert.Equal("zaten bu projede", Row(h, PickKind.Link, "Atlas").Note);
    }

    [Fact]
    public async Task A_folder_from_the_dialog_only_opens_the_question_and_cancelling_the_dialog_keeps_the_list()
    {
        var h = await Three();
        h.Select(Harness.Tool);
        string? answer = null;
        h.Model.BrowseFolder = () => answer;
        h.Model.PickCommand.Execute(null);

        h.Model.Choose(Row(h, PickKind.Browse, "Klasör"));
        Assert.True(h.Model.IsPickerOpen);
        Assert.False(h.Model.IsConfirmOpen);

        answer = @"C:\sample\chosen";
        h.Model.Choose(Row(h, PickKind.Browse, "Klasör"));
        await h.Settle();

        Assert.False(h.Model.IsPickerOpen);
        Assert.True(h.Model.IsConfirmOpen);
        Assert.Equal(answer + "\\" + Harness.Tool, h.Model.Confirm!.NewPath);
        Assert.True(h.Probe.Files.ContainsKey(Harness.Inbox + "\\" + Harness.Tool));
        Assert.Empty(h.Catalog.CollectionsOf(h.Model.Selected!.Id));
    }

    [Fact]
    public async Task Search_narrows_the_list_and_the_arrows_skip_nothing_choosable()
    {
        var h = await Three();
        h.Select(Harness.Tool);
        h.Model.PickCommand.Execute(null);
        var picker = h.Model.Picker!;
        var all = picker.Rows.Count;

        picker.Query = "atlas";
        Assert.True(picker.Rows.Count < all);
        Assert.Contains(picker.Rows, r => r.Kind == PickKind.Browse);
        Assert.Equal(PickKind.Link, picker.Current!.Kind);
        picker.Step(1);
        Assert.Equal(PickKind.Move, picker.Current.Kind);

        picker.Query = "yok böyle bir yer";
        Assert.True(picker.HasNoMatch);
    }

    [Fact]
    public async Task Nothing_else_is_decided_while_the_list_is_open()
    {
        var h = await Three();
        h.Select(Harness.Strong);
        h.Model.PickCommand.Execute(null);

        foreach (var letter in "tbkyz")
        {
            h.Model.HandleLetter(letter);
        }

        h.Model.MoveSelection(1);
        Assert.False(h.Model.BeginDrag(h.Model.Selected!));
        await h.Settle();

        Assert.False(h.Model.IsConfirmOpen);
        Assert.Equal(Harness.Strong, h.Model.Selected!.Name);
        Assert.Equal(3, h.Model.Queue.Count);
    }

    [Fact]
    public async Task The_list_closes_when_its_file_disappears()
    {
        var h = await Three();
        h.Select(Harness.Tool);
        h.Model.PickCommand.Execute(null);

        h.Probe.Files.Remove(Harness.Inbox + "\\" + Harness.Tool);
        await h.Scan();

        Assert.False(h.Model.IsPickerOpen);
    }

    [Fact]
    public async Task The_full_path_is_shown_only_on_request()
    {
        var h = await Three();
        h.Select(Harness.Strong);
        Assert.False(h.Model.ShowFullPath);
        Assert.EndsWith(Path.GetFileName(Harness.Inbox), h.Model.Stage!.Crumbs[^1].Text);

        h.Model.ToggleFullPathCommand.Execute(null);

        Assert.True(h.Model.ShowFullPath);
        Assert.Equal(Harness.Inbox + "\\" + Harness.Strong, h.Model.Stage.CurrentPath);
    }

    [Fact]
    public void Paths_are_shortened_below_the_root_or_to_their_last_two_folders()
    {
        Assert.Equal(["projects", "north"], ShortText.Crumbs(@"C:\demo\projects\north", @"C:\demo"));
        Assert.Equal(["…", "projects", "north"], ShortText.Crumbs(@"D:\a\b\projects\north", @"C:\demo"));
        Assert.Equal(["D:", "north"], ShortText.Crumbs(@"D:\north", null));
    }

    [Fact]
    public void A_long_name_keeps_its_end_and_extension()
    {
        var name = "Kuzey_Feneri_LimanAtlas_toplanti_notlari_surum_03_son.txt";

        var shortened = ShortText.Middle(name, 23);

        Assert.Equal(23, shortened.Length);
        Assert.StartsWith("Kuzey", shortened);
        Assert.EndsWith("_son.txt", shortened);
        Assert.Equal("kisa.txt", ShortText.Middle("kisa.txt", 23));
    }

    [Fact]
    public void Language_follows_Windows_until_one_is_chosen()
    {
        var loc = new Loc();
        Assert.True(loc.FollowsSystem);

        loc.SetLanguage("tr");
        Assert.False(loc.FollowsSystem);

        loc.UseSystemLanguage();
        Assert.True(loc.FollowsSystem);
        Assert.Equal(Loc.SystemLanguage == "tr", loc.IsTurkish);
    }
}
