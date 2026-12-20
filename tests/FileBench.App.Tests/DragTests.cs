using FileBench.App.ViewModels;
using FileBench.Core.Files;

namespace FileBench.App.Tests;

public class DragTests
{
    private static async Task<Harness> Three()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Both, Harness.Tool);
        return h;
    }

    private static FileItemViewModel Item(Harness h, string name) => h.Model.Queue.Single(i => i.Name == name);

    private static StationViewModel North(Harness h) => h.Model.Stations.Single(s => s.Id == h.NorthId);

    private static StationViewModel Atlas(Harness h) => h.Model.Stations.Single(s => s.Id == h.AtlasId);

    [Fact]
    public async Task Any_queued_file_can_be_dropped_on_any_collection_to_link_it()
    {
        var h = await Three();
        var item = Item(h, Harness.Tool);

        Assert.True(h.Model.BeginDrag(item));
        Assert.Same(item, h.Model.Selected);
        h.Model.HoverDrop(Atlas(h), DropKind.Link);
        Assert.Equal("Bırakınca Liman Atlas koleksiyonuna bağlanır; dosya yerinde kalır.", h.Model.DragSentence);
        h.Model.Drop();
        await h.Settle();

        Assert.Equal("Liman Atlas", Assert.Single(h.Catalog.CollectionsOf(item.Id)).Name);
        Assert.False(h.Model.IsDragging);
        Assert.DoesNotContain(item, h.Model.Queue);
        Assert.True(h.Model.CanUndo);
    }

    [Fact]
    public async Task Dropping_on_the_target_folder_only_asks()
    {
        var h = await Three();
        var item = Item(h, Harness.Strong);
        h.Model.BeginDrag(item);
        Assert.True(North(h).OffersMove);
        Assert.False(Atlas(h).OffersMove);

        h.Model.HoverDrop(North(h), DropKind.Move);
        h.Model.Drop();
        await h.Settle();

        Assert.True(h.Model.IsConfirmOpen);
        Assert.Equal(Harness.North + "\\" + Harness.Strong, h.Model.Confirm!.NewPath);
        Assert.True(h.Probe.Files.ContainsKey(Harness.Inbox + "\\" + Harness.Strong));
        Assert.Empty(h.Catalog.CollectionsOf(item.Id));
    }

    [Fact]
    public async Task A_move_zone_is_never_offered_without_a_suggested_target()
    {
        var h = await Three();
        h.Model.BeginDrag(Item(h, Harness.Tool));

        h.Model.HoverDrop(North(h), DropKind.Move);

        Assert.Equal(DropKind.None, h.Model.DragKind);
        h.Model.Drop();
        Assert.False(h.Model.IsConfirmOpen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_or_dropping_outside_changes_nothing(bool cancel)
    {
        var h = await Three();
        var item = Item(h, Harness.Strong);
        h.Model.BeginDrag(item);
        h.Model.HoverDrop(North(h), DropKind.Link);
        if (cancel)
        {
            h.Model.CancelDrag();
        }
        else
        {
            h.Model.HoverDrop(null, DropKind.None);
            h.Model.Drop();
        }

        await h.Settle();

        Assert.False(h.Model.IsDragging);
        Assert.Empty(h.Catalog.CollectionsOf(item.Id));
        Assert.Equal(3, h.Model.Queue.Count);
        Assert.All(h.Model.Stations, s => Assert.Equal(DropKind.None, s.Hover));
    }

    [Fact]
    public async Task Keys_are_ignored_while_dragging()
    {
        var h = await Three();
        h.Model.BeginDrag(Item(h, Harness.Strong));

        h.Model.HandleLetter('y');
        h.Model.MoveSelection(1);
        await h.Settle();

        Assert.Equal(0, h.Model.IgnoredCount);
        Assert.Equal(Harness.Strong, h.Model.Selected!.Name);
    }

    [Fact]
    public async Task The_next_file_waits_for_the_flow_and_no_second_decision_slips_in()
    {
        var h = await Three();
        var arrived = new TaskCompletionSource();
        FlowRequest? flow = null;
        h.Model.Flow = request =>
        {
            flow = request;
            return arrived.Task;
        };
        h.Model.Selected = Item(h, Harness.Both);
        var id = h.Model.Selected.Id;

        h.Model.LinkCommand.Execute(null);
        h.Model.IgnoreCommand.Execute(null);
        await h.Settle();

        Assert.Equal(2, flow!.CollectionIds.Count);
        Assert.Equal("TXT", flow.Extension);
        Assert.Equal(id, h.Model.Selected!.Id);
        Assert.Empty(h.Catalog.CollectionsOf(id));

        // Without a synchronization context the rest of the decision runs inside SetResult.
        arrived.SetResult();
        await h.Settle();
        Assert.Equal(2, h.Catalog.CollectionsOf(id).Count);
        Assert.NotEqual(id, h.Model.Selected!.Id);
        Assert.Equal(FileDisposition.Inbox, h.Catalog.Find(id)!.Disposition);
    }
}
