using System.Globalization;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;

namespace FileBench.Tests;

public sealed class SuggestionTests
{
    private static readonly ProjectProfile North = new(
        new Collection(Guid.NewGuid(), "North"), ["kuzey feneri", "IŞIK"], ["calibrix"], @"C:\north");

    private static readonly ProjectProfile Harbor = new(
        new Collection(Guid.NewGuid(), "Harbor"), ["liman atlas"], ["calibrix"], @"C:\harbor");

    private static Suggestion Suggest(string name) => new NameRuleSuggestionEngine().Suggest(
        new FileRecord(Guid.NewGuid(), new FileSnapshot(@"C:\inbox\" + name, null, 1, default, null),
            FileDisposition.Inbox, false, default),
        [North, Harbor]);

    [Fact]
    public void Tool_and_marker_of_one_project_is_strong()
    {
        var result = Suggest("Calibrix_Kuzey-Feneri.png");

        Assert.Equal(SuggestionLevel.Strong, result.Level);
        Assert.Equal(SuggestedAction.Move, result.Action);
        Assert.Equal(North.TargetFolder, result.TargetFolder);
        Assert.Equal([North.Collection.Id], result.CollectionIds);
        Assert.Contains(result.Reasons, r => r.Code == ReasonCode.ProjectMarkerInName);
        Assert.Contains(result.Reasons, r => r.Code == ReasonCode.ToolNameInName);
    }

    [Theory]
    [InlineData("calibrix_screen.png", 2, ReasonCode.ToolNameOnly)]
    [InlineData("liman_atlas_notes.txt", 1, ReasonCode.ProjectMarkerInName)]
    public void A_single_clue_is_uncertain_and_held(string name, int candidates, ReasonCode reason)
    {
        var result = Suggest(name);

        Assert.Equal(SuggestionLevel.Uncertain, result.Level);
        Assert.Equal(SuggestedAction.Hold, result.Action);
        Assert.Equal(candidates, result.CollectionIds.Count);
        Assert.Null(result.TargetFolder);
        Assert.Contains(result.Reasons, r => r.Code == reason);
    }

    [Fact]
    public void Markers_of_two_projects_suggest_linking_both()
    {
        var result = Suggest("calibrix kuzey feneri liman atlas.pdf");

        Assert.Equal(SuggestionLevel.Uncertain, result.Level);
        Assert.Equal(SuggestedAction.Link, result.Action);
        Assert.Equal(2, result.CollectionIds.Count);
        Assert.Null(result.TargetFolder);
    }

    [Theory]
    [InlineData("holiday.png")]
    [InlineData("photo.calibrix")]
    [InlineData("calibrixx kuzeyli limanatlasi.txt")]
    [InlineData("kuzey yeni feneri.txt")]
    public void Extensions_partial_words_and_split_terms_do_not_match(string name)
    {
        var result = Suggest(name);

        Assert.Equal(SuggestionLevel.NoMatch, result.Level);
        Assert.Empty(result.CollectionIds);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void Turkish_i_and_accents_match_in_any_culture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            foreach (var name in new[] { "ışık CALIBRIX", "isik calibrix", "İŞİK Calibrıx", "Isik_calibrix" })
            {
                Assert.Equal(SuggestionLevel.Strong, Suggest(name + ".png").Level);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void An_unpaired_surrogate_in_a_name_is_tolerated()
    {
        Assert.Equal(SuggestionLevel.Strong, Suggest("calibrix\uD800kuzey feneri.txt").Level);
    }

    [Fact]
    public void Missing_lists_are_empty_but_a_missing_name_is_an_error()
    {
        using var temp = new TempFolder();
        var sparse = temp.Write("p.json", """[{"name":"N","targetFolder":"x","tools":[null]}]""");

        var project = Assert.Single(ProjectProfileFile.Load(sparse));

        Assert.Empty(project.Markers);
        Assert.Empty(project.Tools);
        Assert.Throws<System.Text.Json.JsonException>(
            () => ProjectProfileFile.Load(temp.Write("bad.json", """[{"targetFolder":"x"}]""")));
    }

    [Fact]
    public void The_fixture_project_file_loads_and_a_broken_one_throws()
    {
        using var temp = new TempFolder();
        var good = temp.Write("p.json",
            """[{"id":"7b1f6c2e-0d3a-4b8e-9a51-2c6f1e4d8a10","name":"N","markers":["m"],"tools":["t"],"targetFolder":"x/y"}]""");

        Assert.Equal(temp.At("x", "y"), Assert.Single(ProjectProfileFile.Load(good)).TargetFolder);
        Assert.Throws<System.Text.Json.JsonException>(() => ProjectProfileFile.Load(temp.Write("bad.json", "{")));
    }
}
