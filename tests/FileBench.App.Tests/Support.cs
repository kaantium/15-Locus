using System.Collections.Concurrent;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;

namespace FileBench.App.Tests;

/// <summary>A disk that exists only in memory; nothing is ever read or written.</summary>
internal sealed class FakeProbe : IFileProbe
{
    public Dictionary<string, FileSnapshot> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, FileIdentity> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FileProbeResult Probe(string path, bool computeHash, CancellationToken cancellationToken = default) =>
        Files.TryGetValue(path, out var file)
            ? new FileProbeResult(ProbeStatus.Ok, file)
            : new FileProbeResult(ProbeStatus.Missing);

    public PathState GetPathState(string path) =>
        Files.ContainsKey(path) ? PathState.File : Folders.ContainsKey(path) ? PathState.Directory : PathState.Absent;

    public DirectoryProbeResult ProbeDirectory(string path) =>
        Folders.TryGetValue(path, out var identity)
            ? new DirectoryProbeResult(PathState.Directory, identity, true)
            : new DirectoryProbeResult(PathState.Absent);
}

internal sealed class NoPreviews : IPreviewProvider
{
    public Task<PreviewContent> LoadAsync(FileRecord file) => Task.FromResult(PreviewContent.None);
}

internal sealed class FakeMonitor : IFolderMonitor
{
    public string Folder => Harness.Inbox;

    public MonitorStatus Status { get; private set; } = new(MonitorState.Stopped, 0);

    public event EventHandler<MonitorStatus>? StatusChanged;

    public void Set(MonitorState state, int pending = 0) => StatusChanged?.Invoke(this, Status = new(state, pending));

    public void Start()
    {
    }

    public void RequestRescan()
    {
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class ManualTime : TimeProvider
{
    private long _ticks = TimeSpan.TicksPerDay;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;
}

internal sealed class Harness
{
    public const string Root = @"C:\FileBenchTest";
    public const string Inbox = Root + @"\inbox";
    public const string North = Root + @"\projects\kuzey-feneri";
    public const string Atlas = Root + @"\projects\liman-atlas";

    public const string Strong = "Calibrix_KuzeyFeneri_ekran.png";
    public const string Both = "KuzeyFeneri_LimanAtlas_kurulum_kilavuzu.txt";
    public const string Tool = "Calibrix_ekran.png";

    private readonly ConcurrentQueue<Action> _ui = new();
    private readonly Dictionary<string, FileSnapshot> _listed = new(StringComparer.OrdinalIgnoreCase);
    private ulong _next = 100;

    public Harness(string language = "tr")
    {
        foreach (var folder in new[] { Root, Inbox, Root + @"\projects", North, Atlas })
        {
            Probe.Folders[folder] = new FileIdentity(1, 0, _next++);
        }

        Loc = new Loc(language);
        var projects = new[]
        {
            new ProjectProfile(new Collection(NorthId, "Kuzey Feneri"), ["kuzeyfeneri"], ["calibrix"], North),
            new ProjectProfile(new Collection(AtlasId, "Liman Atlas"), ["limanatlas"], ["calibrix"], Atlas),
        };
        Model = new MainViewModel(
            Loc, Catalog, new NameRuleSuggestionEngine(), new MovePlanner(Probe), projects, Probe, new NoPreviews(),
            _ui.Enqueue, Time);
        Model.Watch(Monitor);
    }

    public Guid NorthId { get; } = Guid.NewGuid();

    public Guid AtlasId { get; } = Guid.NewGuid();

    public FakeProbe Probe { get; } = new();

    public InMemoryFileCatalog Catalog { get; } = new();

    public FakeMonitor Monitor { get; } = new();

    public ManualTime Time { get; } = new();

    public Loc Loc { get; }

    public MainViewModel Model { get; }

    /// <summary>Puts files into the watched folder and lets the screen catch up.</summary>
    public async Task Arrive(params string[] names)
    {
        foreach (var name in names)
        {
            var path = Inbox + "\\" + name;
            var snapshot = new FileSnapshot(path, new FileIdentity(1, 0, _next++), 70, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "H" + name);
            Probe.Files[path] = _listed[path] = snapshot;
        }

        await Scan();
    }

    public async Task Scan()
    {
        foreach (var gone in _listed.Keys.Where(p => !Probe.Files.ContainsKey(p)).ToList())
        {
            _listed.Remove(gone);
        }

        Catalog.Reconcile(new ScanResult(
            Inbox, true, _listed.Values.ToList(), _listed.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), 0));
        Monitor.Set(MonitorState.Watching);
        await Settle();
    }

    /// <summary>Runs background work and the queued "UI thread" actions until nothing is left.</summary>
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

    public void Select(string name) => Model.Selected = Model.Queue.Single(i => i.Name == name);
}
