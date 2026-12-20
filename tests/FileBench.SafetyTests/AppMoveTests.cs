using System.Collections.Concurrent;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;
using Microsoft.Data.Sqlite;

namespace FileBench.SafetyTests;

/// <summary>The view model wired as App does it, over a throwaway sample folder.</summary>
internal sealed class Screen : IDisposable
{
    public const string Name = "Calibrix_KuzeyFeneri_ekran.png";
    private readonly ConcurrentQueue<Action> _ui = new();
    private readonly Clock _clock = new();

    public Screen(Sandbox box, string? targetFolder = null)
    {
        Box = box;
        Root = box.Folder("demo");
        Inbox = box.Folder(Path.Combine("demo", "inbox"));
        North = targetFolder ?? box.Folder(Path.Combine("demo", "kuzey"));
        Store = new SqliteStore(box.At("app", "filebench.db"));
        Catalog = new InMemoryFileCatalog(Store);
        var projects = new[] { new ProjectProfile(new Collection(Run.Project, "Kuzey Feneri"), ["kuzeyfeneri"], ["calibrix"], North) };
        Model = new MainViewModel(new Loc("tr"), Catalog, new NameRuleSuggestionEngine(), new MovePlanner(Probe),
            projects, Probe, new PreviewService(Probe), _ui.Enqueue, _clock);
        Executor = new MoveExecutor(new MovePlanner(Probe), new WindowsFileMover(), Probe, Store, Catalog);
    }

    public Sandbox Box { get; }
    public string Root { get; }
    public string Inbox { get; }
    public string North { get; }
    public WindowsFileProbe Probe { get; } = new();
    public SqliteStore Store { get; }
    public InMemoryFileCatalog Catalog { get; }
    public MoveExecutor Executor { get; }
    public MainViewModel Model { get; }

    public async Task Start()
    {
        _ = Model.AttachMoves(Executor, new MoveScope(Root, Probe));
        await Scan();
    }

    public async Task Scan()
    {
        var ready = Directory.GetFiles(Inbox).Select(p => Probe.Probe(p, true).Snapshot!).ToList();
        Catalog.Reconcile(new ScanResult(Inbox, true, ready, ready.Select(s => s.Path).ToHashSet(), 0));
        await Settle();
    }

    public async Task Settle()
    {
        do
        {
            await Model.WhenIdleAsync();
            while (_ui.TryDequeue(out var action))
            {
                action();
            }

            await Model.WhenIdleAsync();
        }
        while (!_ui.IsEmpty);
    }

    public void Wait() => _clock.Advance(TimeSpan.FromSeconds(1));

    public async Task<ConfirmViewModel> Ask()
    {
        Wait();
        Model.MoveCommand.Execute(null);
        await Settle();
        Wait();
        return Model.Confirm!;
    }

    public async Task Confirm()
    {
        Model.ConfirmMoveCommand.Execute(null);
        await Settle();
    }

    public void Dispose() => Store.Dispose();
}

public sealed class AppMoveSafetyTests
{
    private static Screen Arrange(Sandbox box, string? target = null)
    {
        var screen = new Screen(box, target);
        File.WriteAllText(Path.Combine(screen.Inbox, Screen.Name), "x");
        return screen;
    }

    [Fact]
    public async Task What_the_screen_shows_is_what_happens()
    {
        using var box = new Sandbox();
        using var screen = Arrange(box);
        await screen.Start();
        var confirm = await screen.Ask();
        var (from, to) = (confirm.OldPath, confirm.NewPath);

        await screen.Confirm();

        Assert.False(File.Exists(from));
        Assert.True(File.Exists(to));
        var entry = Assert.Single(screen.Executor.History()).Entry;
        Assert.Equal((from, to), (entry.Source.Path, entry.TargetPath));
    }

    [Fact]
    public async Task A_target_outside_the_sample_folder_cannot_be_approved()
    {
        using var box = new Sandbox();
        var outside = box.Folder("dis");
        using var screen = Arrange(box, outside);
        await screen.Start();
        var confirm = await screen.Ask();

        Assert.False(confirm.CanApprove);
        await screen.Confirm();
        Assert.Empty(Directory.GetFiles(outside));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("source")]
    public async Task A_folder_swapped_for_a_junction_after_the_preview_moves_nothing_outside(string which)
    {
        using var box = new Sandbox();
        using var screen = Arrange(box);
        await screen.Start();
        var confirm = await screen.Ask();
        Assert.True(confirm.CanApprove);
        var swapped = which == "target" ? screen.North : screen.Inbox;
        var outside = box.At("dis");
        Directory.Move(swapped, outside);
        Sandbox.Junction(swapped, outside);
        try
        {
            await screen.Confirm();

            Assert.Empty(screen.Executor.History());
            Assert.Equal(which == "source" ? 1 : 0, Directory.GetFiles(outside).Length);
        }
        finally
        {
            Directory.Delete(swapped);
        }
    }

    [Fact]
    public async Task After_a_restart_the_move_can_be_taken_back_and_only_after_asking()
    {
        using var box = new Sandbox();
        using (var first = Arrange(box))
        {
            await first.Start();
            await first.Ask();
            await first.Confirm();
        }

        using var second = new Screen(box);
        await second.Start();
        Assert.Empty(second.Model.Queue);
        second.Wait();
        second.Model.Undo();
        await second.Settle();
        Assert.True(File.Exists(Path.Combine(second.North, Screen.Name)));
        second.Wait();
        await second.Confirm();
        Assert.True(File.Exists(Path.Combine(second.Inbox, Screen.Name)));
    }

    [Fact]
    public async Task A_catalog_that_does_not_load_keeps_moving_off()
    {
        using var box = new Sandbox();
        using (var first = Arrange(box))
        {
            await first.Start();
        }

        using (var sql = new SqliteConnection($"Data Source={box.At("app", "filebench.db")};Pooling=False"))
        {
            sql.Open();
            using var command = sql.CreateCommand();
            command.CommandText = "UPDATE files SET disposition = 'Uydurma'";
            command.ExecuteNonQuery();
        }

        using var second = new Screen(box);
        await second.Start();
        var confirm = await second.Ask();
        Assert.True(second.Model.HasJournalProblem);
        Assert.False(confirm.CanApprove);
        await second.Confirm();
        Assert.True(File.Exists(Path.Combine(second.Inbox, Screen.Name)));
    }
}
