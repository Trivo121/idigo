using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Idigo.Contract;
using Idigo.Library.Scanning;

namespace Idigo.Files;

/// <summary>Moves one file within its drive: completely, or not at all. Never copies and never overwrites.</summary>
static partial class Mover
{
    /// <summary>False when the two places are on different drives. Nothing has changed then.</summary>
    public static bool Move(string from, string to)
    {
        if (OperatingSystem.IsWindows()) return MoveOnWindows(from, to);
        // Only tests run here.
        if (File.Exists(to)) throw Error(AlreadyExists);
        if (!File.Exists(from)) throw Error(FileNotFound);
        File.Move(from, to, overwrite: false);
        return true;
    }

    const uint WriteThrough = 8;
    const int FileNotFound = 2, NotSameDevice = 17, AlreadyExists = 183;

    [LibraryImport("kernel32", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string from, string to, uint flags);

    [SupportedOSPlatform("windows")]
    static bool MoveOnWindows(string from, string to)
    {
        // Without COPY_ALLOWED and without REPLACE_EXISTING, on purpose.
        if (MoveFileEx(LongPaths.Of(from), LongPaths.Of(to), WriteThrough)) return true;
        var error = Marshal.GetLastPInvokeError();
        return error == NotSameDevice ? false : throw Error(error);
    }

    public static IdigoException Error(int code) => code switch
    {
        2 or 3 => new(ErrorCode.FileMissing, "This file can’t be found. It was moved or deleted."),
        5 => new(ErrorCode.NoPermission, "Windows doesn’t allow changing this file."),
        32 or 33 => new(ErrorCode.FileInUse, "Another app is using this file. Close it and try again."),
        80 or 183 => new(ErrorCode.PathTaken, "Another file is in its place."),
        112 or 39 => new(ErrorCode.DiskFull, "There is no room left on this drive."),
        15 or 21 or 1167 => new(ErrorCode.DriveUnavailable, "The drive isn’t connected."),
        _ => new(ErrorCode.Internal, $"Windows couldn’t move this file (error {code})."),
    };
}
