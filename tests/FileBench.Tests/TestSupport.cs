using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FileBench.Core.Files;

namespace FileBench.Tests;

/// <summary>A throwaway folder under the system temp folder.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("fb-test-").FullName;

    public string At(params string[] parts) => Path.Combine([Root, .. parts]);

    public string Write(string relativePath, string content = "data")
    {
        var path = At(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public string Folder(string relativePath) => Directory.CreateDirectory(At(relativePath)).FullName;

    /// <summary>Every entry with its size, time and hash, to prove nothing was changed.</summary>
    public IReadOnlyList<string> Fingerprint() => Directory
        .EnumerateFileSystemEntries(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
        .Order(StringComparer.Ordinal)
        .Select(p => File.Exists(p)
            ? $"{p}|{new FileInfo(p).Length}|{File.GetLastWriteTimeUtc(p).Ticks}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}"
            : p)
        .ToList();

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}

internal sealed class ManualTime : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;
}

/// <summary>Real probe with selected answers replaced, for states a test machine cannot produce.</summary>
internal sealed class OverridingProbe(IFileProbe inner) : IFileProbe
{
    public Func<string, DirectoryProbeResult, DirectoryProbeResult> Directory { get; init; } = (_, r) => r;

    public Func<string, PathState, PathState> State { get; init; } = (_, r) => r;

    public Func<string, FileProbeResult, FileProbeResult> File { get; init; } = (_, r) => r;

    public FileProbeResult Probe(string path, bool computeHash, CancellationToken cancellationToken = default) =>
        File(path, inner.Probe(path, computeHash, cancellationToken));

    public PathState GetPathState(string path) => State(path, inner.GetPathState(path));

    public DirectoryProbeResult ProbeDirectory(string path) => Directory(path, inner.ProbeDirectory(path));
}

internal static class Native
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool CreateHardLinkW(string newName, string existing, IntPtr security);
}

/// <summary>Symbolic links need Developer Mode or elevation; skip visibly when unavailable.</summary>
internal sealed class SymlinkFactAttribute : FactAttribute
{
    public SymlinkFactAttribute()
    {
        using var temp = new TempFolder();
        try
        {
            System.IO.File.CreateSymbolicLink(temp.At("link"), temp.Write("target"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Skip = "Symbolic links cannot be created on this machine.";
        }
    }
}
