using FileBench.App.ViewModels;
using FileBench.Core.Files;

namespace FileBench.App.Tests;

public class UndoTests
{
    private static async Task<Harness> Three()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Both, Harness.Tool);
        return h;
    }

    private static async Task<Guid> Decide(Harness h, string name, char letter)
    {
        h.Select(name);
        var id = h.Model.Selected!.Id;
        h.Time.Advance(TimeSpan.FromSeconds(1));
        h.Model.HandleLetter(letter);
        await h.Settle();
        return id;
    }

    private static async Task Press(Harness h)
    {
        h.Model.HandleLetter('z');
        await h.Settle();
    }

    [Fact]
    public async Task Decisions_come_back_one_by_one_latest_first()
    {
        var h = await Three();
        var linked = await Decide(h, Harness.Both, 'e');
        var held = await Decide(h, Harness.Strong, 'k');
        var ignored = await Decide(h, Harness.Tool, 'y');
        Assert.Equal(["Projeye eklendi", "Bekletildi", "Yok sayıldı"], h.Model.History.Select(l => l.Verb));

        await Press(h);
        Assert.Equal(FileDisposition.Inbox, h.Catalog.Find(ignored)!.Disposition);
        Assert.Equal(FileDisposition.Held, h.Catalog.Find(held)!.Disposition);
        Assert.Equal(ignored, h.Model.Selected!.Id);

        await Press(h);
        Assert.Equal(FileDisposition.Inbox, h.Catalog.Find(held)!.Disposition);
        Assert.Equal(2, h.Catalog.CollectionsOf(linked).Count);

        await Press(h);
        Assert.Empty(h.Catalog.CollectionsOf(linked));
        Assert.Equal(3, h.Model.Queue.Count);
        Assert.False(h.Model.CanUndo);
        await Press(h);
        Assert.Equal(3, h.Model.Queue.Count);
    }

    [Fact]
    public async Task Undo_keeps_links_that_were_there_before_the_decision()
    {
        var h = await Three();
        h.Select(Harness.Both);
        var id = h.Model.Selected!.Id;
        h.Model.LinkHereCommand.Execute(h.Model.Stations.Single(s => s.Id == h.AtlasId));
        await h.Settle();
        h.Model.ShowingDecided = true;
        h.Model.LinkCommand.Execute(null);
        await h.Settle();
        Assert.Equal(2, h.Catalog.CollectionsOf(id).Count);

        await Press(h);

        Assert.Equal("Liman Atlas", Assert.Single(h.Catalog.CollectionsOf(id)).Name);
        Assert.True(h.Model.ShowingDecided);
        Assert.Equal(id, h.Model.Selected!.Id);
    }

    [Fact]
    public async Task Undo_restores_the_earlier_disposition()
    {
        var h = await Three();
        var id = await Decide(h, Harness.Tool, 'k');
        h.Model.ShowingDecided = true;
        await Decide(h, Harness.Tool, 'y');

        await Press(h);

        Assert.Equal(FileDisposition.Held, h.Catalog.Find(id)!.Disposition);
    }

    [Fact]
    public async Task A_file_that_vanished_is_undone_on_its_own_record_only()
    {
        var h = await Three();
        var other = await Decide(h, Harness.Strong, 'k');
        var id = await Decide(h, Harness.Tool, 'y');
        var path = Harness.Inbox + "\\" + Harness.Tool;
        h.Probe.Files.Remove(path);
        await h.Scan();
        await h.Arrive("yeni.png");

        await Press(h);

        Assert.Equal(FileDisposition.Inbox, h.Catalog.Find(id)!.Disposition);
        Assert.True(h.Catalog.Find(id)!.IsMissing);
        Assert.Equal(FileDisposition.Held, h.Catalog.Find(other)!.Disposition);
        Assert.Equal(FileDisposition.Inbox, h.Catalog.Files.Single(f => f.Name == "yeni.png").Disposition);
    }

    [Fact]
    public async Task Nothing_is_undone_while_the_question_is_open_or_a_file_is_carried()
    {
        var h = await Three();
        var id = await Decide(h, Harness.Tool, 'k');
        h.Select(Harness.Strong);

        h.Model.MoveCommand.Execute(null);
        await h.Settle();
        await Press(h);
        h.Model.CloseConfirm();
        h.Model.BeginDrag(h.Model.Selected!);
        await Press(h);

        Assert.Equal(FileDisposition.Held, h.Catalog.Find(id)!.Disposition);
    }
}
