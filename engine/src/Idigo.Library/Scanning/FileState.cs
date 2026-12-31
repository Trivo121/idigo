namespace Idigo.Library.Scanning;

/// <summary>
/// What Windows knows about a file without opening it. Everything here is safe for files that exist
/// only online: asking for attributes never downloads them.
/// </summary>
public readonly record struct FileState(long Size, long ModifiedUtc, long CreatedUtc, bool OnlineOnly)
{
    // Any of these means that reading the contents would start a download.
    const FileAttributes Offline = (FileAttributes)0x1000, RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;

    public static bool IsOnlineOnly(FileAttributes attributes) => (attributes & (Offline | RecallOnOpen | RecallOnDataAccess)) != 0;

    /// <summary>Null when there is no such file. FileInfo asks Windows once, so the answer belongs together.</summary>
    public static FileState? Of(string path, bool skipHidden = false)
    {
        var file = new FileInfo(path);
        return file.Exists && !(skipHidden && (file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) ? new FileState(file.Length, Milliseconds(file.LastWriteTimeUtc), Milliseconds(file.CreationTimeUtc), IsOnlineOnly(file.Attributes)) : null;
    }

    public static long Milliseconds(DateTimeOffset time) => time.ToUnixTimeMilliseconds();
}
