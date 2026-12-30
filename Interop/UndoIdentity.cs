using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FoldCall.Interop;

/// <summary>
/// A short-lived identity observation on local NTFS, for undo only. Do not retain handles in the history: child handles
/// prevent Windows moving a parent directory. IDs can be recycled after deletion; this is not a permanent identity.
/// Other file systems and remote paths are deliberately unverified, rather than treated as equivalent to NTFS.
/// </summary>
[SupportedOSPlatform("windows")]
public static class UndoIdentity
{
    public static string? Capture(string path)
    {
        using var handle = CreateFileW(path, 0x80, 7, 0, 3, 0x02200000, 0); // attributes; share read/write/delete; open link itself
        if (handle.IsInvalid) return null;
        var name = new StringBuilder(32768);
        var length = GetFinalPathNameByHandleW(handle, name, name.Capacity, 0);
        var final = name.ToString();
        // A local DOS drive, never UNC/SMB. Check the actual opened volume, not DriveInfo of a possible mount parent.
        if (length == 0 || length >= name.Capacity || final.Length < 7 || !final.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            final[5] != ':' || final[6] != '\\' || GetDriveTypeW(final.Substring(4, 3)) is not (2 or 3)) return null;
        var format = new StringBuilder(32);
        if (!GetVolumeInformationByHandleW(handle, null, 0, out _, out _, out _, format, format.Capacity) ||
            !string.Equals(format.ToString(), "NTFS", StringComparison.OrdinalIgnoreCase) ||
            !GetFileInformationByHandleEx(handle, 18, out var id, Marshal.SizeOf<FileId>()) ||
            id.Volume == 0 || (id.Low == 0 && id.High == 0)) return null;
        if (!GetBasicInformation(handle, 0, out var basic, Marshal.SizeOf<BasicInformation>())) return null;
        return $"{id.Volume:X16}:{id.Low:X16}{id.High:X16}:{basic.Created:X16}";
    }

    public static bool SameVolume(string first, string second) => Capture(first) is { } a && Capture(second) is { } b &&
        a.AsSpan(0, 16).SequenceEqual(b.AsSpan(0, 16));

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInformation
    {
        public long Created, Accessed, Written, Changed;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetBasicInformation(SafeFileHandle handle, int kind, out BasicInformation info, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileId
    {
        public ulong Volume;
        public ulong Low;
        public ulong High;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, out FileId info, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformationByHandleW(SafeFileHandle handle, StringBuilder? volumeName, int volumeSize,
        out uint serial, out uint maxComponent, out uint flags, StringBuilder format, int formatSize);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, int size, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetDriveTypeW(string root);
}
