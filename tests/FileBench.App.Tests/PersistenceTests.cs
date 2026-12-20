using System.Collections.Concurrent;
using System.IO;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;

namespace FileBench.App.Tests;

/// <summary>One start of the application: real database, files and mover in a temporary folder.</summary>
internal sealed class Run : IDisposable
{
    private static readonly Guid NorthId = Guid.Parse("7b1f6c2e-0d3a-4b8e-9a51-2c6f1e4d8a10");

    private readonly ConcurrentQueue<Action> _ui = new();
    private readonly string _root;

    private Run(string root, string database)
    {
        _root = root;
        Database = new SqliteStore(database);
        Catalog = new InMemoryFileCatalog(Database);
        var projects = new[]
        {
            new ProjectProfile(new Collection(NorthId, "Kuzey Feneri"), ["kuzeyfeneri"], ["calibrix"],
                Path.Combine(root, "projects", "kuzey-feneri")),
        };
        var probe = new WindowsFileProbe();
        Model = new MainViewModel(
            new Loc("tr"), Catalog, new NameRuleSuggestionEngine(), new MovePlanner(probe), projects, probe,
            new NoPreviews(), _ui.Enqueue, Time);
        Probe = probe;
    }

    public SqliteStore Database { get; }

    public InMemoryFileCatalog Catalog { get; }

    public MainViewModel Model { get; }

    public ManualTime Time { get; } = new();

    private WindowsFileProbe Probe { get; }

    public static async Task<Run> Start(string root, string database)
    {
        var run = new Run(root, database);
        var executor = new MoveExecutor(
            new MovePlanner(run.Probe), new WindowsFileMover(), run.Probe, run.Database, run.Catalog);
        await run.Model.AttachMoves(executor, new MoveScope(root, run.Probe));
        await run.Scan();
        return run;
    }

    public async Task Scan()
    {
        var ready = Directory.GetFiles(Path.Combine(_root, "inbox"))
            .Select(p => Probe.Probe(p, computeHash: true).Snapshot!).ToList();
        Catalog.Reconcile(new ScanResult(
            Path.Combine(_root, "inbox"), true, ready,
            ready.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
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

    public async Task Press(char letter)
    {
        Time.Advance(TimeSpan.FromSeconds(1));
        Model.HandleLetter(letter);
        await Settle();
        Time.Advance(TimeSpan.FromSeconds(1));
    }

    public async Task Confirm()
    {
        Model.ConfirmMoveCommand.Execute(null);
        await Settle();
    }

    public void Select(string name) => Model.Selected = Model.Queue.Single(i => i.Name == name);

    public void Dispose() => Database.Dispose();
}

public sealed class PersistenceTests : IDisposable
{
    private const string Moved = "Calibrix_KuzeyFeneri_ekran.png";
    private const string Linked = "KuzeyFeneri_notlar.txt";
    private const string Held = "Calibrix_ekran.png";

    private readonly string _base = Path.Combine(Path.GetTempPath(), "FileBench-tests", Guid.NewGuid().ToString("N"));

    private string Fixtures => Path.Combine(_base, "fixtures");

    private string Database => Path.Combine(_base, "filebench.db");

    public PersistenceTests()
    {
        Directory.CreateDirectory(Path.Combine(Fixtures, "inbox"));
        Directory.CreateDirectory(Path.Combine(Fixtures, "projects", "kuzey-feneri"));
        foreach (var name in new[] { Moved, Linked, Held })
        {
            File.WriteAllText(Path.Combine(Fixtures, "inbox", name), "sample " + name);
        }
    }

    public void Dispose() => Directory.Delete(_base, recursive: true);

    [Fact]
    public async Task Decisions_links_and_moves_survive_a_restart_and_the_move_can_still_be_taken_back()
    {
        var root = DemoWorkspace.OpenSession(Fixtures, _base).Root;
        var source = Path.Combine(root, "inbox", Moved);
        var target = Path.Combine(root, "projects", "kuzey-feneri", Moved);
        using (var first = await Run.Start(root, Database))
        {
            first.Select(Linked);
            first.Model.LinkHereCommand.Execute(first.Model.Stations.Single());
            await first.Settle();
            first.Select(Held);
            await first.Press('k');
            first.Select(Moved);
            await first.Press('t');
            await first.Confirm();
            Assert.True(File.Exists(target));
        }

        using var second = await Run.Start(DemoWorkspace.OpenSession(Fixtures, _base).Root, Database);

        Assert.False(second.Model.HasNotices);
        Assert.False(File.Exists(source));
        Assert.Empty(second.Model.Queue);
        Assert.Equal(1, second.Model.MovedCount);
        Assert.Equal(1, second.Model.LinkedCount);
        Assert.Equal(1, second.Model.HeldCount);
        Assert.Equal(3, second.Catalog.Files.Count);
        var line = Assert.Single(second.Model.History);
        Assert.Equal("Taşındı", line.Verb);

        await second.Press('z');
        Assert.Equal(source, second.Model.Confirm!.NewPath);
        await second.Confirm();

        Assert.True(File.Exists(source));
        Assert.False(File.Exists(target));
        Assert.False(second.Model.CanUndo);
    }

    [Fact]
    public async Task A_move_taken_back_earlier_is_not_offered_again()
    {
        var root = DemoWorkspace.OpenSession(Fixtures, _base).Root;
        using (var first = await Run.Start(root, Database))
        {
            first.Select(Moved);
            await first.Press('t');
            await first.Confirm();
            await first.Press('z');
            await first.Confirm();
        }

        using var second = await Run.Start(root, Database);

        Assert.False(second.Model.CanUndo);
        Assert.Equal(3, second.Model.Queue.Count);
    }

    [Fact]
    public async Task A_second_instance_is_told_and_cannot_move()
    {
        var root = DemoWorkspace.OpenSession(Fixtures, _base).Root;
        using var first = await Run.Start(root, Database);

        using var second = await Run.Start(root, Database);
        second.Select(Moved);
        await second.Press('t');

        Assert.Equal(StoreError.InUse, second.Catalog.StoreError);
        Assert.Contains("başka bir penceresinde", second.Model.JournalProblem);
        Assert.False(second.Model.Confirm!.CanApprove);
        await second.Confirm();
        Assert.True(File.Exists(Path.Combine(root, "inbox", Moved)));
    }

    [Fact]
    public async Task A_file_that_is_no_database_is_left_alone_and_said()
    {
        var root = DemoWorkspace.OpenSession(Fixtures, _base).Root;
        var junk = new string('x', 4096);
        File.WriteAllText(Database, junk);

        using (var run = await Run.Start(root, Database))
        {
            run.Select(Held);
            await run.Press('k');
            Assert.True(run.Model.HasNotices);
            Assert.Contains("okunamıyor", run.Model.JournalProblem);
        }

        Assert.Equal(junk, File.ReadAllText(Database));
    }

    [Fact]
    public void The_session_folder_is_made_once_and_then_left_as_it_is()
    {
        var first = DemoWorkspace.OpenSession(Fixtures, _base);
        File.WriteAllText(Path.Combine(first.Inbox, Held), "changed by the user");
        File.Delete(Path.Combine(first.Inbox, Linked));

        var second = DemoWorkspace.OpenSession(Fixtures, _base);

        Assert.Equal(first.Root, second.Root);
        Assert.Equal("changed by the user", File.ReadAllText(Path.Combine(second.Inbox, Held)));
        Assert.False(File.Exists(Path.Combine(second.Inbox, Linked)));
    }
}
