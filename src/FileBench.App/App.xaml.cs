using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using FileBench.App.Controls;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Files;
using FileBench.Windows.Index;
using FileBench.Windows.Storage;

namespace FileBench.App;

/// <summary>Wires the services together. Only a copy of the fictional fixtures is watched and moved in.</summary>
public partial class App : Application
{
    private FolderMonitor? _monitor;
    private SqliteStore? _database;
    private Task _recovery = Task.CompletedTask;
    private bool _exiting;
    private ThemeService? _theme;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var path = SettingsStore.DefaultPath;
#if DEBUG
        // For checking screens without touching the real settings. Not in a release build.
        path = Option(e.Args, "--settings") ?? path;
#endif
        // The database lives beside the settings. A run with its own settings has its own sample folder
        // too, so the records and the files they are about never come from different runs.
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var demoParent = path == SettingsStore.DefaultPath ? DemoWorkspace.DefaultParent : folder;
        var store = new SettingsStore(path);
        var stored = store.Load();

        // --lang and --theme hold for this run only and are never written.
        var settings = stored with
        {
            Language = Option(e.Args, "--lang") ?? stored.Language,
            Theme = Option(e.Args, "--theme") ?? stored.Theme,
        };
        if (settings.Language is { } language)
        {
            Loc.Instance.SetLanguage(language);
        }

        Motion.Reduced = settings.ReduceMotion;
        _theme = new ThemeService(this, settings.DarkChoice);

        var (projects, workspace, error, detail) = Prepare(demoParent);
        var probe = new WindowsFileProbe();
        if (error == StartupError.None)
        {
            _database = new SqliteStore(Path.Combine(folder, "filebench.db"));
        }

        var identity = new FileBench.Windows.Identity.WindowsFileIdentityProbe();
        var catalog = _database is null
            ? new InMemoryFileCatalog(identityProbe: identity)
            : new InMemoryFileCatalog(_database, identityProbe: identity);
        var recovery = Task.CompletedTask;
        var viewModel = new MainViewModel(
            Loc.Instance, catalog, new NameRuleSuggestionEngine(), new MovePlanner(probe), projects, probe,
            new PreviewService(probe), action => Dispatcher.BeginInvoke(action));
        viewModel.Settings = new SettingsViewModel(
            Loc.Instance, settings, store.Save, _theme.Choose, reduced => Motion.Reduced = reduced,
            ThemeService.SystemUsesDark, typeof(App).Assembly.GetName().Version?.ToString(3) ?? "", stored);
        _theme.Changed += (_, _) => viewModel.Settings.Refresh();

        if (error != StartupError.None)
        {
            viewModel.Fail(error, detail);
        }
        else
        {
            _monitor = new FolderMonitor(workspace!.Inbox, catalog);
            // The monitor reports no status when nothing changed, so a scan error also expires on its own,
            // later than the monitor's next try.
            var recovered = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            recovered.Tick += (_, _) =>
            {
                recovered.Stop();
                viewModel.ClearScanError();
            };
            _monitor.ScanFailed += (_, failure) => Dispatcher.BeginInvoke(() =>
            {
                viewModel.Fail(StartupError.Scan, failure.Message);
                recovered.Stop();
                recovered.Start();
            });
            viewModel.Watch(_monitor);

            var database = _database!;
            var executor = new MoveExecutor(new MovePlanner(probe), new WindowsFileMover(), probe, database, catalog);
            var earlier = Path.Combine(folder, "journal.jsonl");
            recovery = viewModel.AttachMoves(executor, new MoveScope(workspace.Root, probe), () =>
            {
                // The journal of the previous version, taken over once; the file itself stays.
                if (File.Exists(earlier))
                {
                    using var journal = new FileOperationJournal(earlier);
                    database.Import(journal);
                }
            });
        }

        new MainWindow(viewModel, _theme).Show();

        // The folder is not watched until what an earlier run left open is settled.
        _recovery = recovery;
        await recovery;
        if (!_exiting)
        {
            _monitor?.Start();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _theme?.Dispose();

        // The database is closed only after everything that writes to it has stopped.
        _recovery.Wait(TimeSpan.FromSeconds(10));
        _monitor?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        _database?.Dispose();
        base.OnExit(e);
    }

    private static (IReadOnlyList<ProjectProfile> Projects, DemoWorkspace? Workspace, StartupError Error, string Detail) Prepare(string demoParent)
    {
        DemoWorkspace workspace;
        try
        {
            workspace = DemoWorkspace.OpenSession(Path.Combine(AppContext.BaseDirectory, "fixtures"), demoParent);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ([], null, StartupError.Demo, e.Message);
        }

        try
        {
            return (ProjectProfileFile.Load(workspace.ProjectsFile), workspace, StartupError.None, "");
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ([], null, StartupError.Profile, workspace.ProjectsFile + Environment.NewLine + e.Message);
        }
    }

    private static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}
