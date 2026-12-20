using System.IO;
using FileBench.App.Localization;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Windows.Index;

namespace FileBench.App.Tests;

/// <summary>The settings file, the settings page and what may happen behind it.</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("FileBench-settings-").FullName;

    private string File_ => Path.Combine(_folder, "own", "settings.json");

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Without_a_file_the_theme_is_light_and_the_language_follows_Windows()
    {
        var settings = new SettingsStore(File_).Load();

        Assert.Equal(new UserSettings(), settings);
        Assert.Equal("light", settings.Theme);
        Assert.False(settings.DarkChoice);
        Assert.Null(settings.Language);
        Assert.False(settings.ReduceMotion);
        Assert.False(Directory.Exists(Path.GetDirectoryName(File_)));
    }

    [Fact]
    public void Choices_survive_a_restart_and_leave_no_temporary_file()
    {
        var chosen = new UserSettings { Language = "en", Theme = "system", ReduceMotion = true };

        Assert.True(new SettingsStore(File_).Save(new UserSettings { Theme = "dark" }));
        Assert.True(new SettingsStore(File_).Save(chosen));

        var read = new SettingsStore(File_).Load();
        Assert.Equal(chosen, read);
        Assert.Null(read.DarkChoice);
        Assert.Equal([File_], Directory.GetFiles(Path.GetDirectoryName(File_)!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    [InlineData("{\"theme\":5,\"language\":true,\"reduceMotion\":\"yes\"}")]
    [InlineData("{\"theme\":\"pink\",\"language\":\"de\"}")]
    public void A_damaged_file_gives_the_defaults(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, content);

        Assert.Equal(new UserSettings(), new SettingsStore(File_).Load());
    }

    [Fact]
    public void One_bad_value_keeps_the_others_and_a_huge_file_is_ignored()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, "{\"theme\":\"dark\",\"language\":\"xx\"}");
        Assert.Equal(new UserSettings { Theme = "dark" }, new SettingsStore(File_).Load());

        File.WriteAllText(File_, "{\"theme\":\"dark\",\"x\":\"" + new string('a', 70_000) + "\"}");
        Assert.Equal(new UserSettings(), new SettingsStore(File_).Load());
    }

    [Fact]
    public void A_file_that_cannot_be_written_is_reported_not_thrown()
    {
        var store = new SettingsStore(File_);
        Assert.True(store.Save(new UserSettings { Theme = "dark" }));
        File.SetAttributes(File_, FileAttributes.ReadOnly);

        Assert.False(store.Save(new UserSettings { Theme = "system" }));
        Assert.Equal("dark", store.Load().Theme);
        Assert.Equal([File_], Directory.GetFiles(Path.GetDirectoryName(File_)!));

        // A folder that cannot be made, because a file stands in its place.
        Assert.False(new SettingsStore(Path.Combine(File_, "under", "settings.json")).Save(new UserSettings()));
    }

    [Theory]
    [InlineData("{\"name\":\"kurgusal\"}")]
    [InlineData("{}")]
    [InlineData("not json")]
    public void Another_file_is_never_overwritten_also_after_it_was_locked_or_changed(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        var store = new SettingsStore(File_);
        store.Load();
        File.WriteAllText(File_, content);

        Assert.False(store.Save(new UserSettings()));
        Assert.Equal(content, File.ReadAllText(File_));

        File.WriteAllText(File_, "{\"theme\":\"dark\"}");
        var locked = new SettingsStore(File_);
        using (File.Open(File_, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            locked.Load();
        }

        Assert.False(locked.Save(new UserSettings()));
        Assert.Equal("dark", new SettingsStore(File_).Load().Theme);
    }

    [Fact]
    public void A_choice_for_this_run_only_is_not_written()
    {
        List<UserSettings> saved = [];
        var shown = new UserSettings { Language = "en", Theme = "dark" };
        var page = new SettingsViewModel(new Loc("en"), shown, s =>
        {
            saved.Add(s);
            return true;
        }, _ => { }, _ => { }, () => false, stored: new UserSettings());

        page.MotionCommand.Execute("less");

        Assert.Equal(new UserSettings { ReduceMotion = true }, saved.Single());
        Assert.Equal("dark", page.Themes.Single(o => o.IsSelected).Key);
    }

    private static SettingsViewModel Page(
        Loc loc, List<bool?> themes, List<bool> motions, List<UserSettings> saved, bool saves = true) =>
        new(loc, new UserSettings(), s =>
        {
            saved.Add(s);
            return saves;
        }, themes.Add, motions.Add, () => true);

    [Fact]
    public void A_choice_applies_at_once_and_is_saved()
    {
        var loc = new Loc("tr");
        List<bool?> themes = [];
        List<bool> motions = [];
        List<UserSettings> saved = [];
        var page = Page(loc, themes, motions, saved);
        Assert.Equal("light", page.Themes.Single(o => o.IsSelected).Key);
        Assert.Equal("system", page.Languages.Single(o => o.IsSelected).Key);
        Assert.Equal("Şu an: Koyu", page.Themes[0].Note);

        page.ThemeCommand.Execute("dark");
        page.ThemeCommand.Execute("system");
        page.LanguageCommand.Execute("en");
        page.MotionCommand.Execute("less");

        Assert.Equal([true, null], themes);
        Assert.Equal([true], motions);
        Assert.False(loc.IsTurkish);
        Assert.Equal(new UserSettings { Language = "en", Theme = "system", ReduceMotion = true }, saved[^1]);
        Assert.Equal("Follow Windows", page.Themes[0].Title);
        Assert.Equal("less", page.Motions.Single(o => o.IsSelected).Key);
        Assert.False(page.SaveFailed);
        Assert.Contains(page.Shortcuts, r => r.Label == "Add to project" && r.Keys is ["A"]);

        page.LanguageCommand.Execute("system");
        Assert.Null(saved[^1].Language);
        Assert.True(loc.FollowsSystem);
    }

    [Fact]
    public void A_choice_that_cannot_be_saved_still_applies_and_says_so()
    {
        List<bool?> themes = [];
        var page = Page(new Loc("en"), themes, [], [], saves: false);

        page.ThemeCommand.Execute("dark");

        Assert.Equal([true], themes);
        Assert.Equal("dark", page.Themes.Single(o => o.IsSelected).Key);
        Assert.True(page.SaveFailed);
    }

    [Fact]
    public async Task Nothing_is_decided_while_the_settings_are_open()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong, Harness.Both, Harness.Tool);
        h.Select(Harness.Both);
        h.Model.HandleLetter('e');
        await h.Settle();
        h.Select(Harness.Tool);
        var selected = h.Model.Selected;

        h.Model.OpenSettingsCommand.Execute(null);

        Assert.True(h.Model.IsSettingsOpen);
        Assert.False(h.Model.PendingOn);
        Assert.False(h.Model.DecidedOn);
        foreach (var letter in "tekyszi")
        {
            Assert.False(h.Model.HandleLetter(letter));
        }

        h.Model.MoveSelection(1);
        h.Model.Undo();
        await h.Settle();
        Assert.Same(selected, h.Model.Selected);
        Assert.Equal(2, h.Model.Queue.Count);
        Assert.False(h.Model.IsConfirmOpen);
        Assert.False(h.Model.IsPickerOpen);

        h.Model.ShowPendingCommand.Execute(null);
        Assert.False(h.Model.IsSettingsOpen);
        Assert.True(h.Model.PendingOn);
        Assert.Equal("2", h.Model.Badge);
        Assert.Equal([true, false, false], h.Model.Progress);
    }

    [Fact]
    public async Task Settings_do_not_open_over_a_question()
    {
        var h = new Harness();
        await h.Arrive(Harness.Strong);
        h.Select(Harness.Strong);
        h.Model.HandleLetter('t');
        await h.Settle();
        Assert.True(h.Model.IsConfirmOpen);

        h.Model.OpenSettingsCommand.Execute(null);

        Assert.False(h.Model.IsSettingsOpen);
    }

    // The page lists what is excluded; this keeps the list true to the scanner.
    [Fact]
    public void The_listed_patterns_are_the_ones_the_scanner_skips()
    {
        var watched = Directory.CreateDirectory(Path.Combine(_folder, "watched")).FullName;
        foreach (var pattern in SettingsViewModel.ExcludedPatterns)
        {
            var name = pattern.EndsWith('*') ? pattern.TrimEnd('*') + "plan.docx" : "half" + pattern;
            File.WriteAllText(Path.Combine(watched, name), "x");
        }

        File.WriteAllText(Path.Combine(watched, "plan.docx"), "x");
        var scanner = new FolderScanner(watched, new FakeProbe(), new CopyStabilityTracker(TimeSpan.FromSeconds(2)));

        var present = scanner.Scan().PresentPaths;

        Assert.Equal(["plan.docx"], present.Select(Path.GetFileName));
    }
}
