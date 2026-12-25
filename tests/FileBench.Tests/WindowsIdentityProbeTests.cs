using FileBench.Core.Files;
using FileBench.Windows.Identity;
using FileBench.Windows.Index;

namespace FileBench.Tests;

/// <summary>Real NTFS check in throwaway temp folders only. Nothing outside the temp root is touched.</summary>
public sealed class WindowsIdentityProbeTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly WindowsFileIdentityProbe _probe = new();

    public void Dispose() => _temp.Dispose();

    private FileIdentity IdentityOf(string path) =>
        new WindowsFileProbe().Probe(path, false).Snapshot!.Identity!.Value;

    [Fact]
    public void Identity_of_a_file_moved_to_another_temp_folder_is_still_present_and_after_delete_gone()
    {
        var first = _temp.Write(Path.Combine("one", "note.txt"), "fictional text");
        var identity = IdentityOf(first);
        var second = _temp.Folder("two");

        File.Move(first, Path.Combine(second, "note.txt"));

        Assert.True(_probe.IsPresent(identity));

        File.Delete(Path.Combine(second, "note.txt"));

        // NTFS keeps a deleted file's record until the last other handle closes (indexer or antivirus scans
        // hold it for up to a few seconds). Until then the probe answers true, which is the safe answer, so
        // poll in a bounded loop until it reports gone. A probe that never reports gone still fails here.
        Assert.False(WaitUntilGone(identity, TimeSpan.FromSeconds(20)));
    }

    /// <summary>Polls the probe until it answers false or the limit passes; returns the last answer.</summary>
    private bool? WaitUntilGone(FileIdentity identity, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;
        bool? answer = _probe.IsPresent(identity);
        while (answer != false && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(50);
            answer = _probe.IsPresent(identity);
        }

        return answer;
    }

    [Fact]
    public void Identity_whose_volume_is_not_mounted_gives_unknown_not_gone()
    {
        // No local volume has this serial: the check cannot be made, so the answer is null, never false.
        Assert.Null(_probe.IsPresent(new FileIdentity(ulong.MaxValue - 1, 0, 1)));
    }

    [Fact]
    public void Identity_not_on_a_real_volume_is_gone_and_never_reported_present()
    {
        // An id that names no file on this NTFS volume: 87 or 2 with the root control passing, so false.
        var real = IdentityOf(_temp.Write("probe.txt", "fictional text"));

        Assert.False(_probe.IsPresent(new FileIdentity(real.VolumeSerial, 0, 987654321)));
    }
}
