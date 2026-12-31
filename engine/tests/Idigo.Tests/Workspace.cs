using Idigo.Contract;
using Idigo.Files;
using Idigo.Library;
using Idigo.Library.Scanning;

namespace Idigo.Tests;

/// <summary>A library in a temporary folder, with made-up files. Never points at real pictures.</summary>
public sealed class Workspace : IDisposable
{
    public readonly string Root;
    public readonly AppFolder App;
    public readonly Database Library;
    public readonly Folders Folders;
    public readonly Items Items;
    public readonly Albums Albums;
    public readonly Scanner Scanner;
    public readonly Trash Trash;
    public readonly TestBin Bin;
    public readonly TestClock Clock = new();
    public readonly Lock Files = new();
    public static readonly ItemFilter All = new(new View(ViewType.All));

    public Workspace(string? root = null)
    {
        Root = root ?? Directory.CreateTempSubdirectory("idigo-test-").FullName;
        App = new AppFolder(Path.Combine(Root, "data"));
        Library = Database.OpenLibrary(App);
        Folders = new Folders(Library);
        Items = new Items(Library);
        Albums = new Albums(Library);
        Scanner = new Scanner(Library, Files, []);
        Bin = new TestBin(Path.Combine(Root, "bin"));
        Trash = new Trash(Library, new HeldFolders(Path.Combine(Root, "home")) { TopOf = file => file.Contains("usb") ? null : Root }, Bin, Files, Clock);
    }

    public string Folder(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public string File(string path, string content = "picture", DateTime? modified = null)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        System.IO.File.SetLastWriteTime(full, modified ?? new DateTime(2026, 3, 14, 18, 5, 0));
        return full;
    }

    public void ScanAll()
    {
        foreach (var source in Folders.Sources().Where(s => !s.Removed)) Scanner.Scan(source, default);
    }

    public List<ItemSummary> List(ItemFilter? filter = null) => Items.List(filter ?? All, 0, 10_000);

    public void Dispose()
    {
        Library.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}

public sealed class TestClock : TimeProvider
{
    public TimeSpan Ahead;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Ahead;
}

/// <summary>Stands in for the Windows Recycle Bin: a folder.</summary>
public sealed class TestBin(string folder) : IRecycleBin
{
    public Func<string, bool> Exists = _ => true;
    int sent;

    public bool ExistsFor(string path) => Exists(path);

    public void Send(string path)
    {
        Directory.CreateDirectory(folder);
        File.Move(path, Path.Combine(folder, $"{Interlocked.Increment(ref sent)}-{Guid.NewGuid():N}-{Path.GetFileName(path)}"));
    }
}
