using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>Screen logic with the real catalog, probe and planner on temporary folders.</summary>
public class AppTests
{
    [Fact]
    public void Demo_copy_stays_under_its_parent_and_never_touches_existing_files()
    {
        using var box = new Sandbox();
        box.Write(Path.Combine("fixtures", "inbox", "a.txt"), "ornek");
        var keep = box.Write(Path.Combine("demo", "a.txt"), "onceden vardi");

        var first = DemoWorkspace.Create(box.At("fixtures"), box.At("demo"));
        File.WriteAllText(Path.Combine(first.Inbox, "a.txt"), "degisti");
        var second = DemoWorkspace.Create(box.At("fixtures"), box.At("demo"));

        Assert.NotEqual(first.Root, second.Root);
        Assert.StartsWith(box.At("demo") + "\\", second.Root);
        Assert.Equal("degisti", File.ReadAllText(Path.Combine(first.Inbox, "a.txt")));
        Assert.Equal("onceden vardi", File.ReadAllText(keep));
    }

    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".gif")]
    [InlineData(".bmp")]
    public async Task Broken_pictures_give_no_preview_instead_of_throwing(string extension)
    {
        using var box = new Sandbox();
        var probe = new WindowsFileProbe();
        var previews = new PreviewService(probe);
        var random = new Random(7);
        byte[][] headers =
        [
            [], [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], [0xFF, 0xD8, 0xFF, 0xE0],
            "GIF89a"u8.ToArray(), "BM"u8.ToArray(),
        ];
        var failures = new List<string>();
        for (var i = 0; i < 100; i++)
        {
            var noise = new byte[random.Next(0, 600)];
            random.NextBytes(noise);
            var path = box.At($"bozuk{i}{extension}");
            File.WriteAllBytes(path, [.. headers[i % headers.Length], .. noise]);
            var record = new FileRecord(Guid.NewGuid(), probe.Probe(path, false).Snapshot!,
                FileDisposition.Inbox, false, DateTime.UtcNow);
            var error = await Record.ExceptionAsync(() => previews.LoadAsync(record));
            if (error is not null) failures.Add(error.GetType().Name);
        }

        Assert.Empty(failures.Distinct());
    }

    [Fact]
    public async Task An_older_recheck_finishing_late_does_not_hide_a_new_clash()
    {
        using var screen = await Screen.Open();
        var confirm = screen.Model.Confirm!;
        Assert.False(confirm.IsBlocked);

        var hold = screen.Planner.HoldNextRevalidation();
        screen.Model.Recheck();
        hold.Reached.Wait(TimeSpan.FromSeconds(5));
        File.WriteAllText(confirm.Plan!.TargetPath, "bu arada olustu");
        screen.Model.Recheck();
        await screen.Until(() => confirm.IsBlocked);
        hold.Release.Set();
        await screen.Model.WhenIdleAsync();

        Assert.True(confirm.IsBlocked, "screen says there is no clash although the target exists");
    }

    [Fact]
    public async Task Source_changed_while_the_first_check_runs_is_not_shown_as_clear()
    {
        using var screen = await Screen.Open(openConfirm: false);
        var hold = screen.Planner.HoldNextPlan();
        screen.Model.MoveCommand.Execute(null);
        hold.Reached.Wait(TimeSpan.FromSeconds(5));
        File.AppendAllText(screen.Source, " yeni satir");
        screen.Catalog.Reconcile(screen.Scanner.Scan());
        screen.Catalog.Reconcile(screen.Scanner.Scan());
        hold.Release.Set();
        await screen.Model.WhenIdleAsync();

        Assert.True(screen.Model.Confirm!.IsBlocked, "preview of the old content is shown as clear");
    }

    [Fact]
    public async Task Decision_letters_do_nothing_while_the_question_is_open()
    {
        using var screen = await Screen.Open();
        foreach (var letter in "MLHITBKY")
        {
            screen.Model.HandleLetter(letter);
        }

        var record = Assert.Single(screen.Catalog.Files);
        Assert.Equal(FileDisposition.Inbox, record.Disposition);
        Assert.Empty(screen.Catalog.CollectionsOf(record.Id));
    }

    private sealed class Screen : IDisposable
    {
        private readonly Sandbox _box = new();
        private readonly Lock _ui = new();

        public InMemoryFileCatalog Catalog { get; } = new();

        public GatedPlanner Planner { get; } = new(new MovePlanner(new WindowsFileProbe()));

        public FolderScanner Scanner { get; private set; } = null!;

        public MainViewModel Model { get; private set; } = null!;

        public string Source { get; private set; } = "";

        public static async Task<Screen> Open(bool openConfirm = true)
        {
            var screen = new Screen();
            var box = screen._box;
            screen.Source = box.Write(Path.Combine("inbox", "Liman Atlas Calibrix notu.txt"), "kurgusal");
            var project = new ProjectProfile(new(Guid.NewGuid(), "Liman Atlas"),
                ["liman atlas"], ["calibrix"], box.Folder("hedef"));
            var probe = new WindowsFileProbe();
            screen.Model = new MainViewModel(new Loc("en"), screen.Catalog, new NameRuleSuggestionEngine(),
                screen.Planner, [project], probe, new PreviewService(probe),
                action => { lock (screen._ui) { action(); } });
            screen.Scanner = new FolderScanner(box.At("inbox"), probe, new CopyStabilityTracker(TimeSpan.Zero));
            screen.Catalog.Reconcile(screen.Scanner.Scan());
            screen.Catalog.Reconcile(screen.Scanner.Scan());
            await screen.Model.WhenIdleAsync();
            if (openConfirm)
            {
                screen.Model.MoveCommand.Execute(null);
                await screen.Model.WhenIdleAsync();
            }

            return screen;
        }

        public async Task Until(Func<bool> condition)
        {
            var end = DateTime.UtcNow.AddSeconds(5);
            while (!condition() && DateTime.UtcNow < end) await Task.Delay(10);
            Assert.True(condition());
        }

        public void Dispose() => _box.Dispose();
    }

    /// <summary>Holds one finished answer back, as a slow hash of a large file would.</summary>
    private sealed class GatedPlanner(IMovePlanner inner) : IMovePlanner
    {
        private Gate? _plan;
        private Gate? _validation;

        public Gate HoldNextPlan() => _plan = new Gate();

        public Gate HoldNextRevalidation() => _validation = new Gate();

        public MovePlan CreatePlan(FileRecord file, string targetFolder, CancellationToken cancellationToken = default)
        {
            var result = inner.CreatePlan(file, targetFolder, cancellationToken);
            Interlocked.Exchange(ref _plan, null)?.Wait();
            return result;
        }

        public PlanValidation Revalidate(MovePlan plan, CancellationToken cancellationToken = default)
        {
            var result = inner.Revalidate(plan, cancellationToken);
            Interlocked.Exchange(ref _validation, null)?.Wait();
            return result;
        }
    }

    private sealed class Gate
    {
        public ManualResetEventSlim Reached { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public void Wait()
        {
            Reached.Set();
            Release.Wait(TimeSpan.FromSeconds(10));
        }
    }
}
