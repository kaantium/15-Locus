using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using Microsoft.Win32.SafeHandles;

namespace FileBench.Windows.Files;

/// <summary>
/// Renames through an open handle. The file that was checked is the file that moves (nobody can write,
/// rename or delete it meanwhile), the target folder cannot be swapped, an existing name stops the
/// move, and a rename never crosses disks, so there is no copy and no delete.
/// </summary>
public sealed class WindowsFileMover : IFileMover
{
    private const uint GenericRead = 0x80000000;
    private const uint Delete = 0x00010000;
    private const uint ListDirectory = 0x1;
    private const uint ShareRead = 0x1;
    private const uint ShareWrite = 0x2;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint NameSurrogate = 0x20000000;
    private const FileAttributes NotLocal =
        FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

    public FileMoveOutcome Move(MoveTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var plan = ticket.Plan;
        var expected = plan.Source;
        if (expected?.Sha256 is null)
        {
            return new FileMoveOutcome(OperationCode.SourceChanged);
        }

        // Holding it without delete sharing keeps it, and every folder above it, in place.
        using var folder = CreateFileW(
            Extended(Path.GetDirectoryName(plan.TargetPath)!), ListDirectory, ShareRead | ShareWrite,
            IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (folder.IsInvalid)
        {
            return new FileMoveOutcome(Marshal.GetLastPInvokeError() switch
            {
                2 or 3 => OperationCode.TargetFolderMissing,
                5 => OperationCode.NotAllowed,
                _ => OperationCode.MoveFailed,
            });
        }

        var folderIdentity = ReadIdentity(folder);
        if (folderIdentity is null || folderIdentity != plan.TargetFolderIdentity
            || FinalPath(folder) is not { } realFolder)
        {
            return new FileMoveOutcome(OperationCode.TargetFolderChanged);
        }

        using var file = CreateFileW(
            Extended(plan.SourcePath), GenericRead | Delete, ShareRead,
            IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (file.IsInvalid)
        {
            return new FileMoveOutcome(Marshal.GetLastPInvokeError() switch
            {
                2 or 3 => OperationCode.SourceMissing,
                32 or 33 => OperationCode.SourceInUse,
                5 => OperationCode.NotAllowed,
                _ => OperationCode.MoveFailed,
            });
        }

        try
        {
            var attributes = File.GetAttributes(file);
            if ((attributes & (FileAttributes.Directory | NotLocal)) != 0 || IsLink(file, attributes))
            {
                return new FileMoveOutcome(OperationCode.SourceChanged);
            }

            var identity = ReadIdentity(file);
            var size = RandomAccess.GetLength(file);
            var written = File.GetLastWriteTimeUtc(file);
            if ((expected.Identity is not null && identity != expected.Identity)
                || size != expected.Size
                || written != expected.LastWriteUtc
                || Hash(file) != expected.Sha256)
            {
                return new FileMoveOutcome(OperationCode.SourceChanged);
            }

            if (identity is not null && identity.Value.VolumeSerial != folderIdentity.Value.VolumeSerial)
            {
                return new FileMoveOutcome(OperationCode.DifferentVolume);
            }

            var target = Path.Join(realFolder, Path.GetFileName(plan.TargetPath));
            var names = LinkCount(file);
            var error = Rename(file, target);

            // Onto another name of the same file, Windows "succeeds" by dropping the source name.
            // Nobody else can remove a name while we hold the file, so give ours back.
            if (error == 0 && LinkCount(file) < names
                && CreateHardLinkW(Extended(plan.SourcePath), target, IntPtr.Zero))
            {
                return new FileMoveOutcome(OperationCode.TargetExists);
            }

            return error switch
            {
                0 => new FileMoveOutcome(
                    OperationCode.Done, new FileSnapshot(plan.TargetPath, identity, size, written, expected.Sha256)),
                80 or 183 => new FileMoveOutcome(OperationCode.TargetExists),
                17 => new FileMoveOutcome(OperationCode.DifferentVolume),
                32 or 33 => new FileMoveOutcome(OperationCode.SourceInUse),
                // A folder with that name is reported as access denied.
                5 => new FileMoveOutcome(
                    Path.Exists(plan.TargetPath) ? OperationCode.TargetExists : OperationCode.NotAllowed),
                _ => new FileMoveOutcome(OperationCode.MoveFailed),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Only reading happens before the rename, and the rename does not throw.
            return new FileMoveOutcome(OperationCode.MoveFailed);
        }
    }

    private static uint? LinkCount(SafeFileHandle file)
    {
        // FILE_STANDARD_INFO: two sizes, then the number of names.
        const int fileStandardInfo = 1;
        var info = new byte[24];
        return GetFileInformationByHandleEx(file, fileStandardInfo, info, info.Length)
            ? BitConverter.ToUInt32(info, 16)
            : null;
    }

    /// <summary>FILE_RENAME_INFO with ReplaceIfExists = false. Returns the Win32 error, 0 on success.</summary>
    private static int Rename(SafeFileHandle file, string target)
    {
        var lengthOffset = 2 * IntPtr.Size;
        var nameOffset = lengthOffset + sizeof(uint);
        var info = new byte[nameOffset + ((target.Length + 1) * sizeof(char))];
        BitConverter.TryWriteBytes(info.AsSpan(lengthOffset), target.Length * sizeof(char));
        MemoryMarshal.AsBytes(target.AsSpan()).CopyTo(info.AsSpan(nameOffset));

        const int fileRenameInfo = 3;
        return SetFileInformationByHandle(file, fileRenameInfo, info, info.Length)
            ? 0
            : Marshal.GetLastPInvokeError();
    }

    /// <summary>A symbolic link or junction. Cloud providers' tags are not links.</summary>
    private static bool IsLink(SafeFileHandle file, FileAttributes attributes)
    {
        if (!attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return false;
        }

        const int fileAttributeTagInfo = 9;
        var info = new byte[8];
        return !GetFileInformationByHandleEx(file, fileAttributeTagInfo, info, info.Length)
            || (BitConverter.ToUInt32(info, 4) & NameSurrogate) != 0;
    }

    private static FileIdentity? ReadIdentity(SafeFileHandle handle)
    {
        // FILE_ID_INFO: volume serial, then the 128-bit id.
        const int fileIdInfo = 18;
        var info = new byte[24];
        if (!GetFileInformationByHandleEx(handle, fileIdInfo, info, info.Length))
        {
            return null;
        }

        var low = BitConverter.ToUInt64(info, 8);
        var high = BitConverter.ToUInt64(info, 16);
        return (low == 0 && high == 0) || (low == ulong.MaxValue && high == ulong.MaxValue)
            ? null
            : new FileIdentity(BitConverter.ToUInt64(info, 0), high, low);
    }

    private static string? FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        return length > 0 && length < buffer.Length ? new string(buffer, 0, (int)length) : null;
    }

    private static string Hash(SafeFileHandle handle)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long offset = 0;
        int read;
        while ((read = RandomAccess.Read(handle, buffer, offset)) > 0)
        {
            sha.AppendData(buffer, 0, read);
            offset += read;
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }

    /// <summary>Raw Win32 calls stop at 260 characters; the \\?\ form does not.</summary>
    private static string Extended(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return full;
        }

        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateHardLinkW(string name, string existing, IntPtr security);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle file, int infoClass, byte[] info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file, int infoClass, [Out] byte[] info, int size);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle file, [Out] char[] path, uint length, uint flags);
}
