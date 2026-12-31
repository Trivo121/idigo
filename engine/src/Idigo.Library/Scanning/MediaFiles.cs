using Idigo.Contract;

namespace Idigo.Library.Scanning;

/// <summary>Which files belong in the library, and what kind they are. Judged by the name alone.</summary>
public static class MediaFiles
{
    static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Pictures =
        new HashSet<string>([".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".heic", ".heif"], StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();
    static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Videos =
        new HashSet<string>([".mp4", ".mov"], StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();

    public static bool Supports(ReadOnlySpan<char> name) => Path.GetExtension(name) is var ending && (Pictures.Contains(ending) || Videos.Contains(ending));

    public static bool IsHeic(string name) => Path.GetExtension(name).ToLowerInvariant() is ".heic" or ".heif";

    /// <summary>A guess from the names that Windows and phones give to screenshots.</summary>
    public static ItemKind KindOf(string path)
    {
        var name = Path.GetFileName(path);
        if (Videos.Contains(Path.GetExtension(name))) return ItemKind.Video;
        string[] starts = ["screenshot", "screen shot", "screen_shot", "screenshot_", "screen recording"];
        var inFolder = Path.GetDirectoryName(path)?.Split(Path.DirectorySeparatorChar).Any(f => f.Equals("Screenshots", StringComparison.OrdinalIgnoreCase)) ?? false;
        return inFolder || starts.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase)) ? ItemKind.Screenshot : ItemKind.Photo;
    }
}
