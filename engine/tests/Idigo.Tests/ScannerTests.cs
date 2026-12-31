using System.Runtime.InteropServices;
using Idigo.Contract;
using Idigo.Library;
using Idigo.Library.Scanning;

namespace Idigo.Tests;

// Alone, because it checks that nothing was logged, and all tests of one program share a log.
[TestClass, DoNotParallelize]
public sealed class ScannerTests
{
    static Workspace With(params string[] files)
    {
        var w = new Workspace();
        w.Folder("pics");
        foreach (var f in files) w.File(f, content: f);
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        return w;
    }

    static string[] Names(Workspace w) => [.. w.List().Select(i => i.Name).Order()];

    [TestMethod]
    public void FindsOnlyPicturesAndSkipsWhatItShould()
    {
        using var w = With();
        // On Linux the dot is enough.
        if (OperatingSystem.IsWindows()) new DirectoryInfo(w.Folder("pics/.hidden")).Attributes |= FileAttributes.Hidden;
        foreach (var f in new[] { "pics/a.JPG", "pics/deep/er/b.heic", "pics/c.txt", "pics/.hidden/d.jpg", "pics/.idigo-deleted/7/e.jpg", "pics/out/f.png", "pics/out2/g.png" }) w.File(f);
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { "a.JPG", "b.heic", "f.png", "g.png" }, Names(w));
        w.Folders.Update(1, null, [Path.Combine(w.Root, "pics", "out")]);
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { "a.JPG", "b.heic", "g.png" }, Names(w));
    }

    [TestMethod]
    public void DoesNotFollowLinksInCircles()
    {
        using var w = With("pics/a.jpg");
        var (link, target) = (Path.Combine(w.Root, "pics", "loop"), Path.Combine(w.Root, "pics"));
        // The other kind of link needs an administrator on Windows.
        if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start("cmd", ["/c", "mklink", "/J", link, target]).WaitForExit();
        else Directory.CreateSymbolicLink(link, target);
        if (!File.Exists(Path.Combine(link, "a.jpg")) && OperatingSystem.IsWindows()) WindowsTests.NeedsRealWindows();
        Assert.IsTrue(File.Exists(Path.Combine(link, "a.jpg")));
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { "a.jpg" }, Names(w));
    }

    [TestMethod]
    public void AChangedFileIsIndexedAgain()
    {
        using var w = With("pics/a.jpg");
        long Version() => w.Library.Read(db => db.Number("SELECT content_version FROM items"));
        w.ScanAll();
        Assert.AreEqual(1, Version());
        w.File("pics/a.jpg", "other content", new DateTime(2026, 5, 1));
        w.ScanAll();
        Assert.AreEqual(2, Version());
        Assert.AreEqual("2026-05-01T00:00:00", w.List()[0].Date);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "by the number Windows gives it")]
    [DataRow(false, DisplayName = "by its contents")]
    public void AMovedFileKeepsItsAlbumsAndFavourite(bool fileIds)
    {
        using var w = new Workspace();
        if (fileIds)
        {
            w.Scanner.VolumeOf = _ => new Volume("test", true);
            w.Scanner.FileIdOf = TestFiles.NumberOf;
        }
        w.File("pics/a.jpg", "one");
        w.File("pics/b.jpg", "two");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        var item = w.List().First(i => i.Name == "a.jpg").Id;
        w.Items.SetFavourite([item], true);
        w.Albums.Create("Trip", [item]);
        if (!fileIds) // The indexer fills this in when it opens the file.
            w.Library.Write(db => db.Run("UPDATE items SET partial_hash = $1 WHERE id = $2", PartialHash.TryOf(Path.Combine(w.Root, "pics/a.jpg")), item));

        w.Folder("pics/sub");
        File.Move(Path.Combine(w.Root, "pics/a.jpg"), Path.Combine(w.Root, "pics/sub/renamed.jpg"));
        w.ScanAll();

        var now = w.List().First(i => i.Id == item);
        Assert.AreEqual("renamed.jpg", now.Name);
        Assert.IsTrue(now.Favourite);
        Assert.AreEqual(1, w.Albums.List()[0].ItemCount);
        Assert.HasCount(2, w.List());
    }

    [TestMethod]
    public void ACopyIsANewItem()
    {
        using var w = With("pics/a.jpg");
        w.Library.Write(db => db.Run("UPDATE items SET partial_hash = $1", PartialHash.TryOf(Path.Combine(w.Root, "pics/a.jpg"))));
        File.Copy(Path.Combine(w.Root, "pics/a.jpg"), Path.Combine(w.Root, "pics/copy.jpg"));
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { "a.jpg", "copy.jpg" }, Names(w));
    }

    [TestMethod]
    public void ADeletedFileDisappearsAndComesBackWithItsFavourite()
    {
        using var w = With("pics/a.jpg", "pics/b.jpg");
        var item = w.List().First(i => i.Name == "a.jpg").Id;
        w.Items.SetFavourite([item], true);
        File.Delete(Path.Combine(w.Root, "pics/a.jpg"));
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { "b.jpg" }, Names(w));
        w.File("pics/a.jpg", "pics/a.jpg");
        w.ScanAll();
        Assert.IsTrue(w.List().First(i => i.Id == item).Favourite);
    }

    [TestMethod]
    public void AnUnpluggedDriveKeepsItsItems()
    {
        using var w = With("pics/a.jpg", "pics/b.jpg");
        Directory.Move(Path.Combine(w.Root, "pics"), Path.Combine(w.Root, "away"));
        Assert.IsFalse(w.Scanner.Scan(w.Folders.Sources()[0], default));
        Assert.IsTrue(w.List().Count == 2 && w.List().All(i => i.Status == ItemStatus.Missing));
        Directory.Move(Path.Combine(w.Root, "away"), Path.Combine(w.Root, "pics"));
        w.ScanAll();
        Assert.IsTrue(w.List().Count == 2 && w.List().All(i => i.Status == ItemStatus.Ok));
    }

    [TestMethod]
    public void AnotherDriveWithTheSameLetterIsNotMistakenForTheOldOne()
    {
        using var w = With("pics/a.jpg");
        w.Scanner.VolumeOf = _ => new Volume("another drive", false);
        File.Move(Path.Combine(w.Root, "pics/a.jpg"), Path.Combine(w.Root, "a.jpg"));
        w.File("pics/other.jpg");
        Assert.IsFalse(w.Scanner.Scan(w.Folders.Sources()[0], default));
        CollectionAssert.AreEqual(new[] { "a.jpg" }, Names(w));
    }

    [TestMethod]
    [Timeout(30_000)]
    public void NoticesChangesWhileRunning()
    {
        using var w = With("pics/a.jpg");
        Log.Open(w.App, "test");
        using var watch = new FolderWatch(w.Library, w.Folders, w.Scanner);
        watch.Start();
        Wait(() => !watch.Scanning);

        w.File("pics/new.jpg", "new");
        Wait(() => Names(w).Contains("new.jpg"));
        File.Move(Path.Combine(w.Root, "pics/new.jpg"), Path.Combine(w.Root, "pics/other name.jpg"));
        Wait(() => Names(w).SequenceEqual(["a.jpg", "other name.jpg"]));
        w.File("pics/album/one.jpg", "1");
        w.File("pics/album/two.jpg", "2");
        Wait(() => Names(w).Length == 4);
        Directory.Move(Path.Combine(w.Root, "pics/album"), Path.Combine(w.Root, "pics/renamed"));
        Wait(() => w.Items.Get(w.List().First(i => i.Name == "one.jpg").Id).Path.Contains("renamed"));
        Directory.Delete(Path.Combine(w.Root, "pics/renamed"), recursive: true);
        Wait(() => Names(w).SequenceEqual(["a.jpg", "other name.jpg"]));

        Assert.IsEmpty(Directory.EnumerateFiles(w.App.Logs), string.Join("\n", Directory.EnumerateFiles(w.App.Logs).Select(File.ReadAllText)));

        void Wait(Func<bool> condition)
        {
            // The promise in the brief is ten seconds.
            for (var n = 0; n < 100; n++)
            {
                if (condition()) return;
                Thread.Sleep(100);
            }
            Assert.Fail($"Not noticed within 10 seconds. Shown: {string.Join(", ", Names(w))}. On disk: {string.Join(", ", Directory.EnumerateFiles(w.Root, "*.jpg", SearchOption.AllDirectories).Select(Path.GetFileName))}. Log: {string.Join("\n", Directory.EnumerateFiles(w.App.Logs).Select(File.ReadAllText))}");
        }
    }
}

static partial class TestFiles
{
    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(int folder, string path, int flags, uint mask, [Out] byte[] result);

    /// <summary>The number that Windows gives a file. On Linux its inode stands in for it.</summary>
    public static string? NumberOf(string path)
    {
        if (OperatingSystem.IsWindows()) return FileIdentity.Of(path);
        var result = new byte[256];
        return Statx(-100, path, 0, 0x100, result) == 0 ? $"{BitConverter.ToUInt64(result, 32)}" : null;
    }
}
