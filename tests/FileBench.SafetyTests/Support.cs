using System.Diagnostics;
using System.Security.Cryptography;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Windows.Index;

namespace FileBench.SafetyTests;

/// <summary>Throwaway folder under the system temp folder; all files in it are fictional.</summary>
internal sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("fb-safety-").FullName;

    public string At(params string[] parts) => Path.Combine([Root, .. parts]);

    public string Write(string name, string content)
    {
        var path = At(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public string Folder(string name) => Directory.CreateDirectory(At(name)).FullName;

    /// <summary>Creates a junction (needs no elevation).</summary>
    public static void Junction(string link, string target)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    public IReadOnlyList<string> Fingerprint() => Directory
        .EnumerateFileSystemEntries(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
        .Order(StringComparer.Ordinal)
        .Select(p => File.Exists(p)
            ? $"{p}|{File.GetLastWriteTimeUtc(p).Ticks}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}"
            : p)
        .ToList();

    public void Dispose()
    {
        // Remove junctions first so recursive delete never follows one.
        foreach (var directory in Directory.GetDirectories(Root))
        {
            if (new DirectoryInfo(directory).LinkTarget is not null)
            {
                Directory.Delete(directory);
            }
        }

        foreach (var file in Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}

internal sealed class Clock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;
}

/// <summary>Real scanner, probe and catalog over one inbox folder, with a manual clock.</summary>
internal sealed class Bench : IDisposable
{
    private readonly Clock _clock = new();

    public Bench()
    {
        Inbox = Box.Folder("inbox");
        Scanner = new FolderScanner(Inbox, new WindowsFileProbe(), new CopyStabilityTracker(TimeSpan.FromSeconds(2), _clock));
        Catalog.AddCollection(Project);
    }

    public Sandbox Box { get; } = new();

    public string Inbox { get; }

    public FolderScanner Scanner { get; }

    public InMemoryFileCatalog Catalog { get; } = new();

    public Collection Project { get; } = new(Guid.NewGuid(), "Liman Atlas");

    public string Write(string name, string content) => Box.Write(Path.Combine("inbox", name), content);

    public string In(string name) => Path.Combine(Inbox, name);

    /// <summary>Two passes a quiet period apart.</summary>
    public void Settle()
    {
        Catalog.Reconcile(Scanner.Scan());
        _clock.Advance(TimeSpan.FromSeconds(3));
        Catalog.Reconcile(Scanner.Scan());
    }

    public FileRecord At(string name) =>
        Assert.Single(Catalog.Files, f => !f.IsMissing && f.Name == name);

    public FileRecord Linked(string name, string content)
    {
        Write(name, content);
        Settle();
        var record = At(name);
        Catalog.Link(record.Id, Project.Id);
        return record;
    }

    public string Dump() => string.Join("; ", Catalog.Files.Select(f =>
        $"{f.Name} missing={f.IsMissing} links={Catalog.CollectionsOf(f.Id).Count}"));

    public void Dispose() => Box.Dispose();
}
