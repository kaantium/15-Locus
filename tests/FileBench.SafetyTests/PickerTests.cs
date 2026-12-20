using System.Security.AccessControl;
using System.Security.Principal;
using FileBench.App.Localization;
using FileBench.App.Presentation;
using FileBench.App.Services;
using FileBench.App.ViewModels;
using FileBench.Core.Files;
using FileBench.Core.Planning;
using FileBench.Core.Projects;
using FileBench.Core.Suggestions;
using FileBench.Operations;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>"Other target", the folder dialog, the card buttons and shortened texts.</summary>
public class PickerTests
{
    [Fact]
    public async Task Choosing_a_collection_row_never_links_only_a_different_hidden_one()
    {
        using var t = new Desk();
        t.Model.PickCommand.Execute(null);
        var picker = t.Model.Picker!;
        picker.Toggle(picker.Rows.First(r => r.Title == "Liman Atlas" && r.Kind == PickKind.Link));
        picker.Query = "Kuzey";
        var shown = picker.Current!;
        Assert.Equal("Kuzey Feneri", shown.Title);

        t.Model.Choose(shown);
        await t.Model.WhenIdleAsync();

        Assert.Contains("Kuzey Feneri", t.LinkedNames());
    }

    [Theory]
    [InlineData("same")]
    [InlineData("missing")]
    [InlineData("taken")]
    public async Task A_bad_folder_from_the_dialog_is_blocked_and_nothing_changes(string kind)
    {
        using var t = new Desk();
        var folder = kind switch
        {
            "same" => t.Box.At("inbox"),
            "missing" => t.Box.At("yok"),
            _ => t.Box.Folder("dolu"),
        };
        if (kind == "taken") t.Box.Write(Path.Combine("dolu", "not.txt"), "baska");
        var before = t.Box.Fingerprint();

        await t.Browse(folder);

        Assert.True(t.Model.Confirm!.IsBlocked);
        Assert.Equal(before, t.Box.Fingerprint());
    }

    [Fact]
    public async Task Folder_inside_a_git_directory_is_not_shown_as_clear()
    {
        using var t = new Desk();
        await t.Browse(t.Box.Folder(Path.Combine("depo", ".git", "hooks")));

        var confirm = t.Model.Confirm!;
        Assert.False(confirm.IsClear && confirm.OtherIssues.Count == 0, "plan into .git is shown as clean");
    }

    [Fact]
    public async Task Folder_the_user_may_not_write_to_is_not_shown_as_clear()
    {
        using var t = new Desk();
        var folder = new DirectoryInfo(t.Box.Folder("korumali"));
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
        try
        {
            await t.Browse(folder.FullName);
            Assert.False(t.Model.Confirm!.IsClear, "a move into this folder would be refused");
        }
        finally
        {
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("rename-other")]
    public async Task Selected_file_changing_while_the_dialog_is_open_never_asks_about_another_file(string change)
    {
        using var t = new Desk();
        var id = t.Model.Selected!.Id;
        var path = t.Model.Selected.Record.Path;
        var folder = t.Box.Folder("secilen");
        t.Box.Write(Path.Combine("inbox", "diger.txt"), "diger dosya");
        t.Scan();
        t.Model.Selected = t.Model.Queue.First(i => i.Id == id);

        await t.Browse(folder, () =>
        {
            if (change == "delete") File.Delete(path);
            else File.Move(path, Path.Combine(Path.GetDirectoryName(path)!, "yeni ad.txt"));
            t.Scan();
        });

        if (t.Model.Confirm is { } confirm)
        {
            Assert.Equal(id, confirm.FileId);
            Assert.Equal("yeni ad.txt", confirm.FileName);
            Assert.EndsWith("yeni ad.txt", confirm.OldPath);
        }
    }

    [Fact]
    public async Task Cancelled_dialog_keeps_the_list_and_keys_do_not_decide_behind_it()
    {
        using var t = new Desk();
        await t.Browse(null);

        Assert.True(t.Model.IsPickerOpen);
        Assert.False(t.Model.IsConfirmOpen);
        foreach (var letter in "MLHICZ") t.Model.HandleLetter(letter);
        t.Model.Undo();
        Assert.False(t.Model.BeginDrag(t.Model.Queue[0]));
        Assert.Empty(t.LinkedNames());
        Assert.Equal(FileDisposition.Inbox, Assert.Single(t.Catalog.Files).Disposition);
    }

    [Fact]
    public async Task Card_move_button_asks_about_that_cards_folder_and_shows_it_whole()
    {
        using var t = new Desk();
        t.Model.MoveHereCommand.Execute(t.Model.Stations.First(s => s.Name == "Kuzey Feneri"));
        await t.Model.WhenIdleAsync();

        var confirm = t.Model.Confirm!;
        Assert.Equal(Path.Combine(t.Box.At("hedef-kuzey"), "not.txt"), confirm.NewPath);
        Assert.Equal(confirm.NewPath, string.Concat(confirm.NewSegments.Select(s => s.Text)));
        Assert.Equal(confirm.OldPath, string.Concat(confirm.OldSegments.Select(s => s.Text)));
    }

    [Fact]
    public void Shortened_names_do_not_cut_a_character_in_half()
    {
        for (var pad = 0; pad < 4; pad++)
        {
            var name = new string('a', 8 + pad) + string.Concat(Enumerable.Repeat("📐", 10)) + new string('b', pad) + ".txt";
            foreach (var max in new[] { 15, 23 })
            {
                var cut = ShortText.Middle(name, max);
                Assert.True(cut.EnumerateRunes().All(r => r.Value != 0xFFFD), $"max {max}: broken character");
            }
        }
    }

    private sealed class Desk : IDisposable
    {
        private readonly FolderScanner _scanner;

        public Sandbox Box { get; } = new();

        public InMemoryFileCatalog Catalog { get; } = new();

        public MainViewModel Model { get; }

        public Desk()
        {
            Box.Write(Path.Combine("inbox", "not.txt"), "kurgusal not");
            var probe = new WindowsFileProbe();
            ProjectProfile Project(string name, string key) =>
                new(new(Guid.NewGuid(), name), [name], ["calibrix"], Box.Folder("hedef-" + key));
            Model = new MainViewModel(new Loc("en"), Catalog, new NameRuleSuggestionEngine(), new MovePlanner(probe),
                [Project("Liman Atlas", "liman"), Project("Kuzey Feneri", "kuzey")], probe, new PreviewService(probe),
                action => { lock (Box) { action(); } });
            _scanner = new FolderScanner(Box.At("inbox"), probe, new CopyStabilityTracker(TimeSpan.Zero));
            Scan();
        }

        public void Scan()
        {
            Catalog.Reconcile(_scanner.Scan());
            Catalog.Reconcile(_scanner.Scan());
            Model.WhenIdleAsync().Wait(TimeSpan.FromSeconds(5));
        }

        public async Task Browse(string? answer, Action? whileOpen = null)
        {
            Model.BrowseFolder = () =>
            {
                whileOpen?.Invoke();
                return answer;
            };
            Model.PickCommand.Execute(null);
            Model.Choose(Model.Picker!.Rows.Single(r => r.Kind == PickKind.Browse));
            await Model.WhenIdleAsync();
        }

        public IEnumerable<string> LinkedNames() =>
            Catalog.Files.SelectMany(f => Catalog.CollectionsOf(f.Id)).Select(c => c.Name);

        public void Dispose() => Box.Dispose();
    }
}
