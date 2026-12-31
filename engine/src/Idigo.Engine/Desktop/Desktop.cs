using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Idigo.Contract;
using Idigo.Library.Scanning;
using Idigo.Vision;

namespace Idigo.Engine.Desktop;

/// <summary>What the app does with other programs: copy, open, and show in the folder.</summary>
static class Desktop
{
    public sealed record Media(string Path, string Mime);

    static string Converted(AppFolder app) => Path.Combine(app.Root, "converted");

    /// <summary>Copies made for viewing are only needed while the app runs.</summary>
    public static void CleanUp(AppFolder app) => app.DeleteFolder(Converted(app));

    /// <summary>The file for the page to show. HEIC is converted, because the page cannot show it.</summary>
    public static Media MediaOf(AppFolder app, long id, string path)
    {
        if (!MediaFiles.IsHeic(path))
        {
            return new Media(path, Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", ".bmp" => "image/bmp",
                ".mp4" => "video/mp4", ".mov" => "video/quicktime", _ => "application/octet-stream",
            });
        }
        var copy = Path.Combine(Converted(app), $"{id}-{FileState.Of(path)?.ModifiedUtc}.webp");
        if (!File.Exists(copy))
        {
            // Enough for a laptop screen, also when zoomed in a little.
            var pixels = Read(path, 2160);
            Directory.CreateDirectory(Converted(app));
            var unfinished = $"{copy}.{Guid.NewGuid():n}";
            using (var to = File.Create(unfinished)) PictureFile.SaveWebp(pixels, to, 85);
            app.Replace(unfinished, copy);
        }
        return new Media(copy, "image/webp");
    }

    static Pixels Read(string path, int shortest)
    {
        using var file = PartialHash.OpenShared(path);
        try
        {
            return MediaFiles.IsHeic(path) ? SystemPictures.ReadHeic(file, shortest).Pixels : PictureFile.Read(file, shortest).Pixels;
        }
        catch (NeedsExtensionException)
        {
            throw new IdigoException(ErrorCode.NotSupported, "Windows needs an add-on to open this photo. You can get it from the Microsoft Store.");
        }
    }

    /// <summary>One item twice: as a picture for chats and documents, and as a file for folders. Several only as files.</summary>
    public static void Copy(string[] paths)
    {
        if (!OperatingSystem.IsWindows()) throw NotHere();
        if (paths is not [var path])
        {
            Clipboard.Set(paths, null, null);
            return;
        }
        Pixels? picture = null;
        try
        {
            if (MediaFiles.KindOf(path) != ItemKind.Video) picture = Read(path, 0);
        }
        catch (Exception e) when (e is IdigoException or DamagedPictureException)
        {
            // It can still be copied as a file.
        }
        var isPng = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);
        Clipboard.Set(paths, picture, isPng ? File.ReadAllBytes(path) : null);
    }

    public static void Open(string path)
    {
        if (!OperatingSystem.IsWindows()) throw NotHere();
        Start(path, "Windows has no app for this kind of file. Choose one in Windows Settings, under Default apps.");
    }

    public static void Reveal(string path)
    {
        if (!OperatingSystem.IsWindows()) throw NotHere();
        Explorer.Show(path);
    }

    /// <summary>A HEIC photo needs two add-ons. The first page is the one that is missing. The second costs about a dollar.</summary>
    public static void OpenStoreForHeic()
    {
        if (!OperatingSystem.IsWindows()) throw NotHere();
        Start($"ms-windows-store://pdp/?ProductId={(SystemPictures.HasHeif ? "9NMZLZ57R3T7" : "9PMMSR1CGPWG")}", "The Microsoft Store couldn’t be opened. Search there for “HEIF Image Extensions” and “HEVC Video Extensions”.");
    }

    /// <summary>Only addresses for a browser or a mail program. The text comes from a picture, and anyone can write a picture.</summary>
    public static void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https" or "mailto"))
            throw new IdigoException(ErrorCode.NotSupported, "This kind of link can’t be opened.");
        if (!OperatingSystem.IsWindows()) throw NotHere();
        Start(address.AbsoluteUri, "Windows has no app for this link. Choose one in Windows Settings, under Default apps.");
    }

    static void Start(string what, string otherwise)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(what) { UseShellExecute = true });
        }
        catch (Win32Exception e)
        {
            Log.Error("opening something with Windows", e);
            throw new IdigoException(ErrorCode.NotSupported, otherwise);
        }
    }

    static IdigoException NotHere() => new(ErrorCode.NotSupported, "This only works on Windows.");
}
