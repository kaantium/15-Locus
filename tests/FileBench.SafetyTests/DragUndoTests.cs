using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>Drag, manual link, flow and undo with the real catalog and scanner on temporary folders.</summary>
public class DragUndoTests
{
    [Fact]
    public async Task List_changing_during_the_flow_links_only_the_decided_file()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        var arrive = t.HoldFlow();
        t.Model.LinkHereCommand.Execute(t.Station("Kuzey"));
        t.Write("yeni gelen Liman Atlas.txt", "x");
        t.Scan();
        t.Model.MoveSelection(1);
        arrive.SetResult();
        await t.Model.WhenIdleAsync();

        Assert.Equal([item.Id], t.Linked());
    }

    [Fact]
    public async Task Fast_keys_during_the_flow_decide_nothing_else()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        var arrive = t.HoldFlow();
        t.Model.HandleLetter('H');
        t.Model.MoveSelection(1);
        foreach (var letter in "HILMZ") t.Model.HandleLetter(letter);
        Assert.False(t.Model.IsConfirmOpen);
        Assert.False(t.Model.BeginDrag(t.Model.Queue[0]));
        arrive.SetResult();
        await t.Model.WhenIdleAsync();

        var changed = Assert.Single(t.Catalog.Files, f => f.Disposition != FileDisposition.Inbox);
        Assert.Equal(item.Id, changed.Id);
        Assert.Empty(t.Linked());
    }

    [Fact]
    public void Undo_keeps_a_link_that_existed_before_the_decision()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        t.Model.LinkHereCommand.Execute(t.Station("Kuzey"));
        t.Model.ShowingDecided = true;
        t.Model.LinkHereCommand.Execute(t.Station("Liman"));
        t.Model.Undo();

        Assert.Equal(["Kuzey Feneri"], t.Catalog.CollectionsOf(item.Id).Select(c => c.Name));
    }

    [Fact]
    public void Undo_after_the_file_was_replaced_leaves_the_new_file_alone()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        t.Model.HandleLetter('H');
        var path = item.Record.Path;
        File.Delete(path);
        t.Write(Path.GetFileName(path), "bambaska icerik");
        t.Scan();
        var replacement = t.Catalog.Files.Single(f => !f.IsMissing && f.Path == path);
        t.Catalog.SetDisposition(replacement.Id, FileDisposition.Ignored);

        t.Model.Undo();

        Assert.Equal(FileDisposition.Ignored, t.Catalog.Find(replacement.Id)!.Disposition);
    }

    [Fact]
    public void A_key_right_after_undo_does_not_decide_the_file_the_view_just_jumped_to()
    {
        using var t = new Table();
        var first = t.Select("Liman Atlas");
        t.Model.HandleLetter('H');
        t.Clock.Advance(TimeSpan.FromSeconds(5));
        t.Select("Kuzey Feneri");

        t.Model.HandleLetter('Z');
        t.Model.HandleLetter('I');

        Assert.Equal(FileDisposition.Inbox, t.Catalog.Find(first.Id)!.Disposition);
    }

    [Theory]
    [InlineData(DropKind.Link)]
    [InlineData(DropKind.Move)]
    public void Dragged_file_deleted_before_the_drop_changes_nothing(DropKind kind)
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        Assert.True(t.Model.BeginDrag(item));
        t.Model.HoverDrop(t.Station("Liman"), kind);
        Assert.Equal(kind, t.Model.DragKind);
        File.Delete(item.Record.Path);
        t.Scan();
        t.Model.Drop();

        Assert.False(t.Model.IsConfirmOpen);
        Assert.Empty(t.Linked());
    }

    [Fact]
    public void Move_drop_never_asks_about_another_collection_than_the_one_dropped_on()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        t.Model.BeginDrag(item);
        t.Model.HoverDrop(t.Station("Liman"), DropKind.Move);
        File.Move(item.Record.Path, Path.Combine(Path.GetDirectoryName(item.Record.Path)!, "Kuzey Feneri Calibrix 2.txt"));
        t.Scan();
        t.Model.Drop();

        Assert.True(!t.Model.IsConfirmOpen || t.Model.Confirm!.NewPath.Contains("hedef-liman"),
            $"dropped on Liman, asked about {t.Model.Confirm?.NewPath}");
    }

    [Fact]
    public void Move_drop_only_asks_and_changes_nothing_on_disk()
    {
        using var t = new Table();
        var item = t.Select("Liman Atlas");
        var before = t.Box.Fingerprint();
        t.Model.BeginDrag(item);
        t.Model.HoverDrop(t.Station("Liman"), DropKind.Move);
        t.Model.Drop();

        Assert.True(t.Model.IsConfirmOpen);
        foreach (var letter in "HILZ") t.Model.HandleLetter(letter);
        t.Model.Undo();
        Assert.False(t.Model.BeginDrag(item));
        Assert.Equal(before, t.Box.Fingerprint());
        Assert.Empty(t.Linked());
        Assert.All(t.Catalog.Files, f => Assert.Equal(FileDisposition.Inbox, f.Disposition));
    }

    private sealed class Table : IDisposable
    {
        public Sandbox Box { get; } = new();

        public Clock Clock { get; } = new();

        public InMemoryFileCatalog Catalog { get; } = new();

        public MainViewModel Model { get; }

        private readonly FolderScanner _scanner;

        public Table()
        {
            Write("Liman Atlas Calibrix.txt", "liman");
            Write("Kuzey Feneri Calibrix.txt", "kuzey feneri notu");
            var probe = new WindowsFileProbe();
            ProjectProfile Project(string name, string key) =>
                new(new(Guid.NewGuid(), name), [name], ["calibrix"], Box.Folder("hedef-" + key));
            Model = new MainViewModel(new Loc("en"), Catalog, new NameRuleSuggestionEngine(), new MovePlanner(probe),
                [Project("Liman Atlas", "liman"), Project("Kuzey Feneri", "kuzey")], probe, new PreviewService(probe),
                action => { lock (Box) { action(); } }, Clock);
            _scanner = new FolderScanner(Box.At("inbox"), probe, new CopyStabilityTracker(TimeSpan.Zero));
            Scan();
        }

        public void Write(string name, string content) => Box.Write(Path.Combine("inbox", name), content);

        public void Scan()
        {
            Catalog.Reconcile(_scanner.Scan());
            Catalog.Reconcile(_scanner.Scan());
            Model.WhenIdleAsync().Wait(TimeSpan.FromSeconds(5));
        }

        public FileItemViewModel Select(string start)
        {
            var item = Model.Queue.First(i => i.Name.StartsWith(start));
            Model.Selected = item;
            return item;
        }

        public StationViewModel Station(string start) => Model.Stations.First(s => s.Name.StartsWith(start));

        public TaskCompletionSource HoldFlow()
        {
            var arrive = new TaskCompletionSource();
            Model.Flow = _ => arrive.Task;
            return arrive;
        }

        public IEnumerable<Guid> Linked() =>
            Catalog.Files.Where(f => Catalog.CollectionsOf(f.Id).Count > 0).Select(f => f.Id);

        public void Dispose() => Box.Dispose();
    }
}
