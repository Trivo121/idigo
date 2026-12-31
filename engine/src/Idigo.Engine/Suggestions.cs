using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Idigo.Contract;
using Idigo.Library;
using Idigo.Library.Scanning;

namespace Idigo.Engine;

/// <summary>The folders that Setup offers. Windows may have moved them, for example into OneDrive.</summary>
static partial class Suggestions
{
    /// <summary>Counting a large folder can take long. Setup must not wait for it.</summary>
    static readonly TimeSpan MostCounting = TimeSpan.FromSeconds(2);

    public static List<FolderSuggestion> List()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        (string Path, bool Recommended)[] places =
        [
            (pictures, true),
            (Known(new Guid("b7bede81-df94-4682-a7d8-57a52620b86f")) ?? Path.Combine(pictures, "Screenshots"), true),
            (Known(new Guid("374de290-123f-4565-9164-39c4925e467b")) ?? Path.Combine(home, "Downloads"), true),
            (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false),
        ];
        var there = places.Where(p => p.Path.Length > 0 && Directory.Exists(p.Path)).DistinctBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        // All at the same time, on their own threads: these mostly wait for the drive.
        var counts = there.Select(p => Task.Run(() => Count(p.Path, [.. there.Select(o => o.Path).Where(o => FolderPath.Contains(p.Path, o))]))).ToArray();
        return [.. there.Select((p, i) => new FolderSuggestion(p.Path, FolderPath.NameOf(p.Path), counts[i].Result, p.Recommended))];
    }

    /// <summary>Null when it takes too long.</summary>
    static int? Count(string folder, string[] without)
    {
        var end = DateTime.UtcNow + MostCounting;
        var files = new FileSystemEnumerable<bool>(folder, (ref FileSystemEntry _) => true, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && MediaFiles.Supports(e.FileName),
            ShouldRecursePredicate = (ref FileSystemEntry e) =>
            {
                var path = e.ToFullPath();
                return DateTime.UtcNow < end && !without.Contains(path, StringComparer.OrdinalIgnoreCase);
            },
        };
        try
        {
            var count = files.Count();
            return DateTime.UtcNow < end ? count : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static string? Known(Guid folder)
    {
        if (!OperatingSystem.IsWindows() || SHGetKnownFolderPath(folder, 0, 0, out var text) != 0) return null;
        try
        {
            return Marshal.PtrToStringUni(text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    [LibraryImport("shell32")]
    private static partial int SHGetKnownFolderPath(in Guid folder, uint flags, nint user, out nint path);
}
