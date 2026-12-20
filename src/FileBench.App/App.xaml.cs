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
using FileBench.Windows.Index;

namespace FileBench.App;

/// <summary>Wires the services together. Slice 1 only ever watches a fresh copy of the fictional fixtures.</summary>
public partial class App : Application
{
    private FolderMonitor? _monitor;
    private ThemeService? _theme;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var path = SettingsStore.DefaultPath;
#if DEBUG
        // For checking screens without touching the real settings. Not in a release build.
        path = Option(e.Args, "--settings") ?? path;
#endif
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

        var (projects, workspace, error, detail) = Prepare();
        var probe = new WindowsFileProbe();
        var catalog = new InMemoryFileCatalog();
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
        }

        new MainWindow(viewModel, _theme).Show();
        _monitor?.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _theme?.Dispose();
        _monitor?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        base.OnExit(e);
    }

    private static (IReadOnlyList<ProjectProfile> Projects, DemoWorkspace? Workspace, StartupError Error, string Detail) Prepare()
    {
        DemoWorkspace workspace;
        try
        {
            workspace = DemoWorkspace.Create(Path.Combine(AppContext.BaseDirectory, "fixtures"), DemoWorkspace.DefaultParent);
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
