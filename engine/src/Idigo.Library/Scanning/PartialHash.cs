using System.Security.Cryptography;

namespace Idigo.Library.Scanning;

/// <summary>
/// A short check of a file's contents: its size, its first 64 KB and its last 64 KB. Used to recognise a
/// file that moved to another drive, or on a drive where files have no lasting number.
/// </summary>
public static class PartialHash
{
    const int Part = 64 * 1024;

    public static byte[] Of(Stream file)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(file.Length));
        var buffer = new byte[Part];
        file.Position = 0;
        hash.AppendData(buffer, 0, file.ReadAtLeast(buffer, Part, throwOnEndOfStream: false));
        file.Position = Math.Max(0, file.Length - Part);
        hash.AppendData(buffer, 0, file.ReadAtLeast(buffer, Part, throwOnEndOfStream: false));
        return hash.GetHashAndReset()[..16];
    }

    /// <summary>Opens a file so that other programs can still move, change or delete it.</summary>
    public static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public static byte[]? TryOf(string path)
    {
        try
        {
            using var file = OpenShared(path);
            return Of(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
