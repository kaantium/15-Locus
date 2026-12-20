using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>The settings file, the settings page and the card buttons. Never touches the real %APPDATA%.</summary>
public class SettingsSafetyTests
{
    [Fact]
    public void Saving_settings_never_overwrites_a_file_that_is_not_a_settings_file()
    {
        // What "--settings <this file>" followed by one change on the settings page does.
        using var box = new Sandbox();
        var path = box.Write("rapor.txt", "kullanicinin kurgusal raporu");
        var store = new SettingsStore(path);

        store.Load();
        store.Save(new UserSettings { Theme = "dark" });

        Assert.Equal("kullanicinin kurgusal raporu", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[1]")]
    [InlineData("{\"theme\":\"\\uD800\",\"language\":5}")]
    [InlineData("huge")]
    [InlineData("deep")]
    public void Damaged_settings_give_defaults(string content)
    {
        using var box = new Sandbox();
        content = content switch
        {
            "huge" => new string(' ', 200_000) + "{\"theme\":\"dark\"}",
            "deep" => new string('[', 5000),
            _ => content,
        };

        Assert.Equal(new UserSettings(), new SettingsStore(box.Write("settings.json", content)).Load());
    }

    [Fact]
    public void Locked_settings_file_is_reported_and_kept()
    {
        using var box = new Sandbox();
        var path = box.Write("settings.json", "{\"theme\":\"dark\"}");
        var store = new SettingsStore(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(new UserSettings(), store.Load());
            Assert.False(store.Save(new UserSettings()));
        }

        Assert.Equal("{\"theme\":\"dark\"}", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(box.Root));
    }

    [Fact]
    public async Task Nothing_is_decided_while_the_settings_page_is_open()
    {
        using var t = new Room("Liman Atlas Calibrix.txt");
        t.Model.OpenSettingsCommand.Execute(null);
        foreach (var letter in "MAHICZTEKYS") Assert.False(t.Model.HandleLetter(letter));
        t.Model.Undo();
        t.Model.MoveSelection(1);
        Assert.False(t.Model.BeginDrag(t.Model.Queue[0]));
        t.Model.PickCommand.Execute(null);
        await t.Model.WhenIdleAsync();

        Assert.False(t.Model.IsPickerOpen);
        Assert.False(t.Model.IsConfirmOpen);
        Assert.Empty(t.Catalog.Files.SelectMany(f => t.Catalog.CollectionsOf(f.Id)));
    }

    [Fact]
    public void Second_click_of_a_double_click_does_not_decide_the_next_file()
    {
        // With "less motion" nothing flows, so the next file takes the place of the decided one at once.
        using var t = new Room("Liman Atlas not.txt", "Liman Atlas plan.txt");
        var station = t.Model.Stations.First(s => s.Name == "Liman Atlas");

        t.Model.LinkHereCommand.Execute(station);
        if (t.Model.LinkHereCommand.CanExecute(station)) t.Model.LinkHereCommand.Execute(station);

        Assert.Single(t.Catalog.Files, f => t.Catalog.CollectionsOf(f.Id).Count > 0);
    }

    private sealed class Room : IDisposable
    {
        private readonly Sandbox _box = new();

        public InMemoryFileCatalog Catalog { get; } = new();

        public MainViewModel Model { get; }

        public Room(params string[] names)
        {
            foreach (var name in names) _box.Write(Path.Combine("inbox", name), name);
            var probe = new WindowsFileProbe();
            ProjectProfile Project(string name, string key) =>
                new(new(Guid.NewGuid(), name), [name], ["calibrix"], _box.Folder("hedef-" + key));
            Model = new MainViewModel(new Loc("en"), Catalog, new NameRuleSuggestionEngine(), new MovePlanner(probe),
                [Project("Liman Atlas", "liman"), Project("Kuzey Feneri", "kuzey")], probe, new PreviewService(probe),
                action => { lock (_box) { action(); } });
            var scanner = new FolderScanner(_box.At("inbox"), probe, new CopyStabilityTracker(TimeSpan.Zero));
            Catalog.Reconcile(scanner.Scan());
            Catalog.Reconcile(scanner.Scan());
            Model.WhenIdleAsync().Wait(TimeSpan.FromSeconds(5));
        }

        public void Dispose() => _box.Dispose();
    }
}
