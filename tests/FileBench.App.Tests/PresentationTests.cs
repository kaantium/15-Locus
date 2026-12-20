using System.IO;
using System.Globalization;
using System.Xml.Linq;
using FileBench.App.Localization;
using FileBench.App.Presentation;
using FileBench.App.Services;

namespace FileBench.App.Tests;

public class PresentationTests
{
    private static string Repository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.slnx").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    private static List<string> Keys(string file, string attribute) => XDocument
        .Load(Path.Combine(Repository(), "src", "FileBench.App", file))
        .Root!.Elements()
        .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == attribute)?.Value)
        .OfType<string>()
        .Order(StringComparer.Ordinal)
        .ToList();

    [Fact]
    public void Both_languages_have_the_same_keys() =>
        Assert.Equal(Keys(@"Localization\Strings.resx", "name"), Keys(@"Localization\Strings.tr.resx", "name"));

    [Fact]
    public void All_themes_define_the_same_keys()
    {
        var light = Keys(@"Themes\Light.xaml", "Key");
        Assert.Equal(light, Keys(@"Themes\Dark.xaml", "Key"));
        Assert.Equal(light, Keys(@"Themes\HighContrast.xaml", "Key"));
    }

    [Fact]
    public void Capital_labels_keep_the_Turkish_dotted_i() => Assert.Equal("GEZİN", new Loc("tr").Upper["KeysHelp"]);

    [Theory]
    [InlineData("Kuzey Feneri", "mi")]
    [InlineData("Liman Atlas", "mı")]
    [InlineData("Okul", "mu")]
    [InlineData("Göl", "mü")]
    [InlineData("IŞIK", "mı")]
    public void Turkish_question_particle_follows_the_name(string name, string particle) =>
        Assert.Equal(particle, Sentences.TurkishQuestionParticle(name));

    [Theory]
    [InlineData("LİMANATLAS_not.txt", "limanatlas", "LİMANATLAS")]
    [InlineData("Kuzey_Feneri.png", "kuzey feneri", "Kuzey_Feneri")]
    public void Marks_find_the_term_in_the_name(string name, string term, string expected)
    {
        var segments = NameHighlighter.Mark(name, [(term, 1)]);

        Assert.Equal(expected, segments.Single(s => s.Kind == SegmentKind.Mark).Text);
        Assert.Equal(name, string.Concat(segments.Select(s => s.Text)));
    }

    [Fact]
    public void Path_difference_marks_the_new_folders()
    {
        var segments = PathDiff.Split(@"C:\a\projects\north\x.png", @"C:\a\inbox\x.png");

        Assert.Equal([SegmentKind.Plain, SegmentKind.Diff, SegmentKind.Leaf], segments.Select(s => s.Kind));
        Assert.Equal(@"projects\north\", segments[1].Text);
    }

    [Fact]
    public void Sizes_use_the_selected_culture()
    {
        Assert.Equal("1,5 KB", Formats.Size(1536, CultureInfo.GetCultureInfo("tr-TR")));
        Assert.Equal("1.5 KB", Formats.Size(1536, CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void Demo_copies_go_to_a_new_folder_each_time()
    {
        var parent = Directory.CreateTempSubdirectory("FileBench-test-").FullName;
        try
        {
            var fixtures = Path.Combine(Repository(), "fixtures");
            var first = DemoWorkspace.Create(fixtures, parent);
            var second = DemoWorkspace.Create(fixtures, parent);

            Assert.NotEqual(first.Root, second.Root);
            Assert.Equal(3, Directory.GetFiles(first.Inbox).Length);
            Assert.True(File.Exists(second.ProjectsFile));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }
}
