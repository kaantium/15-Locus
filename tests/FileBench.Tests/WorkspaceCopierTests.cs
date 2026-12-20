using System.Diagnostics;
using FileBench.Operations;

namespace FileBench.Tests;

public sealed class WorkspaceCopierTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _source;

    public WorkspaceCopierTests()
    {
        _source = _temp.Folder("source");
        _temp.Write(Path.Combine("source", "a.txt"), "a");
        _temp.Write(Path.Combine("source", "sub", "b.txt"), "b");
        _temp.Folder(Path.Combine("source", "empty"));
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Copies_files_and_folders_into_a_new_folder_and_keeps_the_source()
    {
        var target = _temp.At("demo", "run");

        WorkspaceCopier.CopyDirectory(_source, target);

        Assert.Equal("a", File.ReadAllText(Path.Combine(target, "a.txt")));
        Assert.Equal("b", File.ReadAllText(Path.Combine(target, "sub", "b.txt")));
        Assert.True(Directory.Exists(Path.Combine(target, "empty")));
        Assert.Equal("a", File.ReadAllText(Path.Combine(_source, "a.txt")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_existing_target_is_refused_and_left_alone(bool isFolder)
    {
        if (isFolder)
        {
            _temp.Write(Path.Combine("target", "a.txt"), "mine");
        }
        else
        {
            _temp.Write("target", "mine");
        }

        var before = _temp.Fingerprint();

        Assert.Throws<IOException>(() => WorkspaceCopier.CopyDirectory(_source, _temp.At("target")));
        Assert.Equal(before, _temp.Fingerprint());
    }

    [Theory]
    [InlineData("source")]
    [InlineData(@"SOURCE\inside")]
    [InlineData(@"source\sub\deeper")]
    public void A_target_inside_the_source_is_refused(string target)
    {
        var before = _temp.Fingerprint();

        Assert.Throws<IOException>(() => WorkspaceCopier.CopyDirectory(_source, _temp.At(target)));
        Assert.Equal(before, _temp.Fingerprint());
    }

    [Fact]
    public void A_target_reaching_into_the_source_through_a_junction_is_refused()
    {
        var link = _temp.At("link");
        Junction(link, _source);
        try
        {
            Assert.Throws<IOException>(() => WorkspaceCopier.CopyDirectory(_source, Path.Combine(link, "copy")));
            Assert.False(Directory.Exists(Path.Combine(_source, "copy")));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void Junctions_are_not_followed_and_a_linked_source_is_refused()
    {
        using var outside = new TempFolder();
        outside.Write("secret.txt");
        var link = Path.Combine(_source, "link");
        Junction(link, outside.Root);
        try
        {
            WorkspaceCopier.CopyDirectory(_source, _temp.At("target"));

            Assert.False(Path.Exists(_temp.At("target", "link")));
            Assert.Throws<IOException>(() => WorkspaceCopier.CopyDirectory(link, _temp.At("other")));
            Assert.False(Path.Exists(_temp.At("other")));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void A_missing_source_creates_nothing()
    {
        Assert.Throws<DirectoryNotFoundException>(
            () => WorkspaceCopier.CopyDirectory(_temp.At("nope"), _temp.At("target")));
        Assert.False(Path.Exists(_temp.At("target")));
    }

    private static void Junction(string link, string target)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
