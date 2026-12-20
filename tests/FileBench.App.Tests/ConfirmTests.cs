using FileBench.App.Localization;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Core.Suggestions;

namespace FileBench.App.Tests;

public class ConfirmTests
{
    private const string Source = Harness.Inbox + "\\" + Harness.Strong;
    private const string Target = Harness.North + "\\" + Harness.Strong;

    private static async Task<Harness> Ready()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong);
        return h;
    }

    private static FileSnapshot Occupant() =>
        new(Target, new FileIdentity(1, 0, 999), 12, new DateTime(2025, 5, 5, 0, 0, 0, DateTimeKind.Utc), "other");

    private static async Task<ConfirmViewModel> Open(Harness h)
    {
        h.Model.MoveCommand.Execute(null);
        await h.Settle();
        return h.Model.Confirm!;
    }

    [Fact]
    public async Task Preview_shows_both_full_paths_and_moves_nothing()
    {
        var h = await Ready();

        var confirm = await Open(h);

        Assert.Equal(Source, confirm.OldPath);
        Assert.Equal(Target, confirm.NewPath);
        Assert.Equal(Source, string.Concat(confirm.OldSegments.Select(s => s.Text)));
        Assert.Equal(Target, string.Concat(confirm.NewSegments.Select(s => s.Text)));
        Assert.True(confirm.IsClear);
        h.Model.CancelConfirmCommand.Execute(null);
        Assert.False(h.Model.IsConfirmOpen);
        Assert.True(h.Probe.Files.ContainsKey(Source));
        Assert.False(h.Probe.Files.ContainsKey(Target));
    }

    [Fact]
    public async Task A_name_clash_shows_before_the_confirmation_and_blocks_it()
    {
        var h = new Harness();
        h.Probe.Files[Target] = Occupant();
        await h.Arrive(Harness.Strong);

        Assert.True(h.Model.Selected!.HasClash);
        Assert.True(h.Model.HasClashes);
        Assert.NotEmpty(h.Model.Stations.Single(s => s.Id == h.NorthId).Clash);

        var confirm = await Open(h);
        Assert.True(confirm.IsBlocked);
        Assert.Equal("Aynı adlı dosya zaten var", confirm.VerdictTitle);
        Assert.Contains("Hedefteki dosya", confirm.VerdictNote);
        Assert.Contains("Taşınacak dosya", confirm.VerdictNote);
    }

    [Fact]
    public async Task A_target_folder_swapped_after_the_preview_is_reported()
    {
        var h = await Ready();
        var confirm = await Open(h);

        h.Probe.Folders[Harness.North] = new FileIdentity(1, 0, 5000);
        h.Model.Recheck();
        await h.Settle();

        Assert.True(confirm.IsStale);
        Assert.True(confirm.IsBlocked);
        Assert.Equal("Hedef klasör değişti", confirm.VerdictTitle);
        Assert.Equal("ÖNİZLENEN YENİ YOL (ARTIK GEÇERLİ DEĞİL)", confirm.NewPathLabel);
    }

    [Fact]
    public async Task Keys_do_nothing_while_the_question_is_open()
    {
        var h = await Ready();
        await Open(h);
        h.Time.Advance(TimeSpan.FromSeconds(1));

        h.Model.HandleLetter('y');
        h.Model.MoveSelection(1);
        await h.Settle();

        Assert.Equal(0, h.Model.IgnoredCount);
    }

    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    public void Every_plan_issue_code_has_a_text(string language)
    {
        var confirm = new ConfirmViewModel(
            new Loc(language), new FileRecord(Guid.NewGuid(), Occupant(), FileDisposition.Inbox, false, DateTime.UtcNow), Harness.North);

        foreach (var code in Enum.GetValues<PlanIssueCode>())
        {
            var text = confirm.Describe(new PlanIssue(code, ["x"]));
            Assert.False(text.Title.StartsWith('!'), code.ToString());
            Assert.False(text.Note.StartsWith('!'), code.ToString());
        }
    }
}
