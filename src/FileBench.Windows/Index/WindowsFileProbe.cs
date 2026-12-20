using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using FileBench.Core.Files;
using Microsoft.Win32.SafeHandles;

namespace FileBench.Windows.Index;

public sealed class WindowsFileProbe : IFileProbe
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    public FileProbeResult Probe(string path, bool computeHash, CancellationToken cancellationToken = default)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                return new FileProbeResult(ProbeStatus.Missing);
            }

            if ((attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0)
            {
                return new FileProbeResult(ProbeStatus.NotAvailableOffline);
            }

            if (!computeHash)
            {
                return new FileProbeResult(ProbeStatus.Ok, ReadMetadata(path));
            }

            // Refusing write sharing is the only way to see an existing writer. It would also refuse
            // a save, so such handles are closed at once and the content is read through another one.
            var before = ReadWhileNoWriter(path);
            string hash;
            using (var handle = File.OpenHandle(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                hash = Hash(handle, cancellationToken);
            }

            // Changed, replaced or being written while it was read: the hash cannot be trusted.
            return ReadWhileNoWriter(path) == before
                ? new FileProbeResult(ProbeStatus.Ok, before with { Sha256 = hash })
                : new FileProbeResult(ProbeStatus.InUse);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new FileProbeResult(ProbeStatus.Missing);
        }
        catch (IOException e) when ((e.HResult & 0xFFFF) is 32 or 33)
        {
            return new FileProbeResult(ProbeStatus.InUse);
        }
        catch (Exception e) when (IsAccessError(e))
        {
            return new FileProbeResult(ProbeStatus.Inaccessible);
        }
    }

    public PathState GetPathState(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.Directory) ? PathState.Directory : PathState.File;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return PathState.Absent;
        }
        catch (Exception e) when (IsAccessError(e))
        {
            return PathState.Unknown;
        }
    }

    public DirectoryProbeResult ProbeDirectory(string path)
    {
        var state = GetPathState(path);
        if (state != PathState.Directory)
        {
            return new DirectoryProbeResult(state);
        }

        // Share all, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS (required for folders), metadata access only.
        using var handle = CreateFileW(Extended(path), 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return new DirectoryProbeResult(PathState.Unknown);
        }

        try
        {
            // Without the final path a protected folder could hide behind a link, so it stays unknown.
            return ReadFinalPath(handle) is { } finalPath
                ? new DirectoryProbeResult(
                    PathState.Directory, ReadIdentity(handle), IsLocal(path), CanCreateFiles(path), finalPath)
                : new DirectoryProbeResult(PathState.Unknown);
        }
        catch (Exception e) when (IsAccessError(e))
        {
            return new DirectoryProbeResult(PathState.Unknown);
        }
    }

    /// <summary>
    /// Asks for the right to add a file and closes the handle: Windows checks the permissions,
    /// nothing is written.
    /// </summary>
    private static bool CanCreateFiles(string path)
    {
        const uint fileAddFile = 0x2;
        using var handle = CreateFileW(Extended(path), fileAddFile, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        return !handle.IsInvalid;
    }

    private static string? ReadFinalPath(SafeFileHandle handle)
    {
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        return length > 0 && length < buffer.Length ? new string(buffer, 0, (int)length) : null;
    }

    private static FileSnapshot ReadWhileNoWriter(string path)
    {
        // Nothing but open and close: this is the only moment a save can be refused.
        File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete).Dispose();
        return ReadMetadata(path);
    }

    /// <summary>An attributes-only handle takes no part in sharing checks.</summary>
    private static FileSnapshot ReadMetadata(string path)
    {
        const uint fileReadAttributes = 0x80;
        using var handle = CreateFileW(Extended(path), fileReadAttributes, 7, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            throw error is 2 or 3
                ? new FileNotFoundException(null, path)
                : new IOException(null, unchecked((int)0x80070000) | error);
        }

        return Describe(path, handle);
    }

    private static FileSnapshot Describe(string path, SafeFileHandle handle) => new(
        path, ReadIdentity(handle), RandomAccess.GetLength(handle), File.GetLastWriteTimeUtc(handle), null);

    /// <summary>
    /// Raw Win32 calls stop at 260 characters unless the process is longPathAware; the \\?\ form does not.
    /// The .NET file APIs do this themselves.
    /// </summary>
    private static string Extended(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return full;
        }

        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    private static bool IsAccessError(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException
            or NotSupportedException or Win32Exception;

    private static bool IsLocal(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (root is null || root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        return new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;
    }

    private static string Hash(SafeFileHandle handle, CancellationToken cancellationToken)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long offset = 0;
        int read;
        while ((read = RandomAccess.Read(handle, buffer, offset)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, read);
            offset += read;
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }

    /// <summary>Null on file systems without a usable id.</summary>
    private static FileIdentity? ReadIdentity(SafeFileHandle handle)
    {
        const int fileIdInfo = 18;
        if (!GetFileInformationByHandleEx(handle, fileIdInfo, out var info, Marshal.SizeOf<FileIdInfo>()))
        {
            return null;
        }

        var empty = (info.Low == 0 && info.High == 0) || (info.Low == ulong.MaxValue && info.High == ulong.MaxValue);
        return empty ? null : new FileIdentity(info.VolumeSerialNumber, info.High, info.Low);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo
    {
        public ulong VolumeSerialNumber;
        public ulong Low;
        public ulong High;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file, int infoClass, out FileIdInfo info, int size);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
