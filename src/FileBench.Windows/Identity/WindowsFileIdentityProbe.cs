using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using FileBench.Core.Files;
using Microsoft.Win32.SafeHandles;

namespace FileBench.Windows.Identity;

/// <summary>
/// Checks whether a file identity still exists on a local volume. Windows API used:
/// CreateFileW on each local root (backup semantics, no access rights); GetFileInformationByHandleEx(FileIdInfo)
/// to read that volume's serial in the same 64-bit form the identity carries; OpenFileById (0 access, shared,
/// open-reparse-point: no content read, nothing written). Every handle is closed at once.
/// On NTFS an identity that is not on the volume (deleted) fails with ERROR_INVALID_PARAMETER (87), not
/// ERROR_FILE_NOT_FOUND (2); both are read as "not present" only when a control passes on the same volume: the
/// volume root's own identity must open by id. Without that control, 87 and 2 are unknown.
/// Fail closed: a local drive that cannot be queried, no matching volume, any other error or a failed control
/// gives null. False only when every matching volume answers that the identity is not there.
/// </summary>
public sealed class WindowsFileIdentityProbe : IFileIdentityProbe
{
    private const uint FileReadAttributes = 0x80;
    private const uint ShareAll = 0x7;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint OpenExisting = 3;
    private const int FileIdInfo = 18;
    private const int ErrorFileNotFound = 2;
    private const int ErrorInvalidParameter = 87;

    public bool? IsPresent(FileIdentity identity)
    {
        try
        {
            var roots = LocalRootsWithSerial(identity.VolumeSerial);
            if (roots is null || roots.Count == 0)
            {
                return null;
            }

            // A serial can be shared by two volumes (cloned disks): present on any of them is present,
            // and gone only when every matching volume answers that it is gone.
            var gone = true;
            foreach (var root in roots)
            {
                var answer = IsPresentOn(root, identity);
                if (answer == true)
                {
                    return true;
                }

                gone &= answer == false;
            }

            return gone ? false : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception
            or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool? IsPresentOn(string root, FileIdentity identity)
    {
        using var volume = CreateFileW(root, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (volume.IsInvalid)
        {
            return null;
        }

        var opened = OpenById(volume, identity.IdHigh, identity.IdLow);
        if (opened.Handle is not null)
        {
            opened.Handle.Dispose();
            return true;
        }

        if (opened.Error is not (ErrorFileNotFound or ErrorInvalidParameter))
        {
            return null;
        }

        // Control: the volume root's own identity must open by id. Only then does 2 or 87 mean "not on this volume".
        return RootIdentityOpens(volume) ? false : null;
    }

    private static bool RootIdentityOpens(SafeFileHandle volume)
    {
        if (!GetFileInformationByHandleEx(volume, FileIdInfo, out var info, Marshal.SizeOf<FileIdInfoStruct>()))
        {
            return false;
        }

        var control = OpenById(volume, info.High, info.Low);
        control.Handle?.Dispose();
        return control.Handle is not null;
    }

    private static (SafeFileHandle? Handle, int Error) OpenById(SafeFileHandle volume, ulong high, ulong low)
    {
        // FILE_ID_DESCRIPTOR: dwSize (24), Type, then the 128-bit id, low half first. Type 1 = extended id.
        var descriptor = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(0), (uint)descriptor.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(descriptor.AsSpan(8), low);
        BinaryPrimitives.WriteUInt64LittleEndian(descriptor.AsSpan(16), high);

        var handle = OpenFileById(volume, descriptor, FileReadAttributes, ShareAll, IntPtr.Zero,
            BackupSemantics | OpenReparsePoint);
        var error = Marshal.GetLastPInvokeError();
        return handle.IsInvalid ? (null, error) : (handle, 0);
    }

    /// <summary>Roots of local, mounted volumes whose serial equals the given one.</summary>
    /// <returns>Null when a local drive cannot be queried: the matching volume could be among them.</returns>
    private static List<string>? LocalRootsWithSerial(ulong serial)
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue;
            }

            var root = drive.RootDirectory.FullName;
            using var handle = CreateFileW(root, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
            if (handle.IsInvalid || !GetFileInformationByHandleEx(handle, FileIdInfo, out var info, Marshal.SizeOf<FileIdInfoStruct>()))
            {
                return null;
            }

            if (info.VolumeSerialNumber == serial)
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfoStruct
    {
        public ulong VolumeSerialNumber;
        public ulong Low;
        public ulong High;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file, int infoClass, out FileIdInfoStruct info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle OpenFileById(
        SafeFileHandle volume, byte[] fileId, uint access, uint share, IntPtr security, uint flags);
}
