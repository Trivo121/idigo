namespace Idigo.Contract;

/// <summary>
/// The app's own folder. Outside Idigo.Files this is the only class that may delete or replace a file,
/// and it refuses every path that is not inside the folder. So no mistake elsewhere can reach a picture.
/// </summary>
public sealed class AppFolder
{
    public AppFolder(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public string LibraryDb => Path.Combine(Root, "library.db");
    public string IndexDb => Path.Combine(Root, "index.db");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Thumbs => Path.Combine(Root, "thumbs");
    public string Models => Path.Combine(Root, "models");
    public string Logs => Path.Combine(Root, "logs");

    /// <summary>The shell builds the same path to show a thumbnail. See docs/CONTRACT.md.</summary>
    public string ThumbnailOf(long id) => Path.Combine(Thumbs, $"{id / 1000}", $"{id}.webp");

    public void Delete(string path)
    {
        Inside(path);
        Patiently(() => File.Delete(path));
    }

    public void DeleteFolder(string path)
    {
        Inside(path);
        Patiently(() =>
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        });
    }

    /// <summary>Puts a finished file in the place of an older one, in one step.</summary>
    public void Replace(string finished, string target)
    {
        Inside(finished);
        Inside(target);
        Patiently(() => File.Move(finished, target, overwrite: true));
    }

    /// <summary>Windows refuses while another program, such as a virus scanner, has the file open. That is over in a moment.</summary>
    static void Patiently(Action work)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                work();
                return;
            }
            catch (Exception e) when (attempt < 20 && e is UnauthorizedAccessException or IOException and not FileNotFoundException and not DirectoryNotFoundException)
            {
                Thread.Sleep(50);
            }
        }
    }

    string Inside(string path)
    {
        var full = Path.GetFullPath(path);
        return full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full
            : throw new InvalidOperationException("Refused to change a file outside the app's own folder.");
    }
}
