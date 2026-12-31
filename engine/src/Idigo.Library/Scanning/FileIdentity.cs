using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Idigo.Library.Scanning;

/// <summary>A drive. The id stays the same when Windows gives the drive another letter.</summary>
public sealed record Volume(string Id, bool HasFileIds)
{
    public static Volume Of(string path)
    {
        if (!OperatingSystem.IsWindows()) return new Volume("test", false);
        var root = Path.GetPathRoot(Path.GetFullPath(path))!;
        return Win32.VolumeOf(FolderPath.Prefix(root)) ?? new Volume("unknown", false);
    }
}

public static class FileIdentity
{
    /// <summary>
    /// The number Windows gives a file. It survives renames and moves on the same drive. Reading it
    /// does not open the contents, so it never downloads an online-only file.
    /// </summary>
    public static string? Of(string path) => OperatingSystem.IsWindows() ? Win32.FileIdOf(path) : null;
}

[SupportedOSPlatform("windows")]
static partial class Win32
{
    const uint ReadAttributes = 0x80, ShareAll = 7, OpenExisting = 3;
    const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000, OpenNoRecall = 0x00100000;
    const int FileIdInfo = 18;

    [StructLayout(LayoutKind.Sequential)]
    struct FileId
    {
        public ulong Volume, Low, High;
    }

    [LibraryImport("kernel32", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint create, uint flags, nint template);

    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out FileId info, int size);

    [LibraryImport("kernel32", EntryPoint = "GetVolumeInformationW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeInformation(string root, nint name, int nameSize, out uint serial, out uint maxComponent, out uint flags, [Out] char[] system, int systemSize);

    public static string? FileIdOf(string path)
    {
        using var file = CreateFile(LongPaths.Of(path), ReadAttributes, ShareAll, 0, OpenExisting, BackupSemantics | OpenReparsePoint | OpenNoRecall, 0);
        return !file.IsInvalid && GetFileInformationByHandleEx(file, FileIdInfo, out var id, Marshal.SizeOf<FileId>()) ? $"{id.High:x16}{id.Low:x16}" : null;
    }

    public static Volume? VolumeOf(string root)
    {
        var system = new char[64];
        if (!GetVolumeInformation(root, 0, 0, out var serial, out _, out _, system, system.Length)) return null;
        // On FAT and exFAT the number describes a place on the disk, and another file can get it later.
        var name = system.AsSpan(0, Array.IndexOf(system, '\0'));
        return new Volume($"{serial:X8}", name is "NTFS" or "ReFS");
    }
}

public static class LongPaths
{
    /// <summary>Lets Windows open paths of more than 260 letters. Only for calling Windows directly: .NET does this itself.</summary>
    public static string Of(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
}
