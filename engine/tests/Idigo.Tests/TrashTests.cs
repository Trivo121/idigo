using Idigo.Contract;
using Idigo.Library;

namespace Idigo.Tests;

[TestClass]
public sealed class TrashTests
{
    static (Workspace, long[]) With(params string[] files)
    {
        var w = new Workspace();
        foreach (var f in files) w.File(f, content: f);
        w.Folders.Add([Path.Combine(w.Root, files[0].Split('/')[0])]);
        w.ScanAll();
        return (w, [.. w.List().OrderBy(i => i.Name).Select(i => i.Id)]);
    }

    static string[] EveryFile(Workspace w, string folder) =>
        Directory.Exists(Path.Combine(w.Root, folder)) ? [.. Directory.EnumerateFiles(Path.Combine(w.Root, folder), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order()!] : [];

    [TestMethod]
    public void DeletesAndRestoresToTheSamePlaceWithTheSameName()
    {
        var (w, ids) = With("home/pics/deep/a.jpg", "home/pics/b.jpg");
        using var _ = w;
        w.Albums.Create("Trip", ids);
        var result = w.Trash.Delete(ids);
        CollectionAssert.AreEqual(ids, result.Done.ToArray());
        Assert.IsEmpty(w.List());
        Assert.IsEmpty(EveryFile(w, "home/pics"));
        CollectionAssert.AreEqual(new[] { "a.jpg", "b.jpg", "record.json", "record.json" }, EveryFile(w, "home/.idigo-deleted"));
        Assert.IsTrue(w.Trash.List().All(d => d is { DaysLeft: 30, RecycleBin: true }));
        w.ScanAll();
        Assert.AreEqual(2, w.Trash.Count, "scanning must not touch held files");

        Directory.Delete(Path.Combine(w.Root, "home/pics/deep"));
        w.Trash.Restore(ids, keepBoth: false);
        Assert.AreEqual("home/pics/deep/a.jpg", File.ReadAllText(Path.Combine(w.Root, "home/pics/deep/a.jpg")));
        Assert.HasCount(2, w.List());
        Assert.AreEqual(2, w.Albums.List()[0].ItemCount);
        Assert.IsEmpty(EveryFile(w, "home/.idigo-deleted"));
        w.ScanAll();
        CollectionAssert.AreEqual(ids, w.List().OrderBy(i => i.Name).Select(i => i.Id).ToArray());
    }

    [TestMethod]
    public void NeverOverwritesWhenRestoring()
    {
        var (w, ids) = With("pics/a.jpg");
        using var _ = w;
        w.Trash.Delete(ids);
        w.File("pics/a.jpg", "someone else's file");
        var refused = w.Trash.Restore(ids, keepBoth: false);
        Assert.AreEqual(ErrorCode.PathTaken, refused.Failed[0].Reason);
        Assert.AreEqual(1, w.Trash.Count);
        Assert.HasCount(1, w.Trash.Restore(ids, keepBoth: true).Done);
        Assert.AreEqual("someone else's file", File.ReadAllText(Path.Combine(w.Root, "pics/a.jpg")));
        Assert.AreEqual("pics/a.jpg", File.ReadAllText(Path.Combine(w.Root, "pics/a (2).jpg")));
    }

    [TestMethod]
    public void OneBadFileDoesNotStopTheOthers()
    {
        var (w, ids) = With("pics/a.jpg", "pics/b.jpg");
        using var _ = w;
        File.Delete(Path.Combine(w.Root, "pics/a.jpg"));
        var result = w.Trash.Delete(ids);
        CollectionAssert.AreEqual(new[] { ids[1] }, result.Done.ToArray());
        Assert.AreEqual((ids[0], ErrorCode.FileMissing), (result.Failed[0].Id, result.Failed[0].Reason));
    }

    [TestMethod]
    public void AfterThirtyDaysOnlyFilesWithARecycleBinGo()
    {
        var (w, ids) = With("pics/a.jpg", "pics/b.jpg", "pics/c.jpg");
        using var _ = w;
        w.Bin.Exists = path => !path.EndsWith("b.jpg", StringComparison.Ordinal);
        w.Trash.Delete([ids[0], ids[1]]);
        w.Clock.Ahead = TimeSpan.FromDays(29.5);
        w.Trash.RecycleOld();
        Assert.AreEqual(2, w.Trash.Count);
        Assert.AreEqual(1, w.Trash.List()[0].DaysLeft);
        w.Clock.Ahead = TimeSpan.FromDays(30.1);
        w.Trash.RecycleOld();
        var left = w.Trash.List().Single();
        Assert.AreEqual((ids[1], 0, false), (left.Item.Id, left.DaysLeft, left.RecycleBin));
        Assert.HasCount(1, EveryFile(w, "bin"));
        w.Trash.Recycle([ids[1]]);
        Assert.AreEqual(0, w.Trash.Count);
        CollectionAssert.AreEqual(new[] { "c.jpg" }, EveryFile(w, "pics"));
    }

    [TestMethod]
    public void ARemovedFolderWaitsForItsHeldFiles()
    {
        var (w, ids) = With("pics/a.jpg", "pics/b.jpg");
        using var _ = w;
        w.Trash.Delete([ids[0]]);
        w.Folders.Remove(1);
        Assert.IsEmpty(w.Folders.List(_ => FolderStatus.Ok));
        Assert.AreEqual(1, w.Trash.Count);
        w.Trash.Restore([ids[0]], false);
        Assert.IsTrue(File.Exists(Path.Combine(w.Root, "pics/a.jpg")));
        Assert.IsEmpty(w.Folders.Sources());
    }

    [TestMethod]
    public void AFileUndoneByAPowerCutIsShownAgain()
    {
        var (w, ids) = With("home/pics/a.jpg");
        using var _ = w;
        w.Trash.Delete(ids);
        // The database remembers the move, but the disk does not.
        File.Move(Directory.EnumerateFiles(Path.Combine(w.Root, "home/.idigo-deleted"), "a.jpg", SearchOption.AllDirectories).Single(), Path.Combine(w.Root, "home/pics/a.jpg"));
        w.Trash.Recover();
        Assert.AreEqual(ids[0], w.List().Single().Id);
        Assert.AreEqual(0, w.Trash.Count);
    }

    [TestMethod]
    public void ANewLibraryDoesNotDisturbFilesHeldByTheOldOne()
    {
        var (w, ids) = With("pics/a.jpg");
        using var _ = w;
        w.Trash.Delete([ids[0]]);
        // The library is lost, and numbers start again at 1.
        w.Library.Write(db => db.Run("DELETE FROM trash; DELETE FROM items; DELETE FROM sources; DELETE FROM sqlite_sequence;"));
        w.File("pics/b.jpg");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        Assert.AreEqual(ids[0], w.List().Single().Id);
        w.Trash.Delete([ids[0]]);
        var held = Directory.EnumerateFiles(Path.Combine(w.Root, ".idigo-deleted"), "*", SearchOption.AllDirectories).ToList();
        CollectionAssert.AreEquivalent(new[] { "a.jpg", "b.jpg", "record.json", "record.json" }, held.ConvertAll(Path.GetFileName));
        foreach (var name in new[] { "a.jpg", "b.jpg" }) Assert.IsTrue(held.Any(f => f.EndsWith(".json") && File.ReadAllText(f).Contains(name)), name);
    }

    [TestMethod]
    [DataRow("home/pics/a.jpg", "home/.idigo-deleted")]
    [DataRow("disk/pics/a.jpg", ".idigo-deleted")]
    [DataRow("usb/a.jpg", "usb/.idigo-deleted")]
    public void HeldFilesStayOnTheirDriveOutOfSight(string file, string place)
    {
        var folder = Path.GetDirectoryName(file)!;
        using var w = new Workspace();
        w.File(file);
        w.Folders.Add([Path.Combine(w.Root, folder)]);
        w.ScanAll();
        w.Trash.Delete([1]);
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(w.Root, place), "a.jpg", SearchOption.AllDirectories));
        Assert.IsTrue(File.GetAttributes(Path.Combine(w.Root, place)).HasFlag(FileAttributes.Hidden));
        w.ScanAll();
        Assert.IsEmpty(w.List());
        w.Trash.Restore([1], false);
        Assert.IsTrue(File.Exists(Path.Combine(w.Root, file)));
    }

    [TestMethod]
    public void NoFileIsLostInRandomUseWithForcedStops()
    {
        using var w = new Workspace();
        SafetyRun.MakeFiles(w, 200);
        var run = new SafetyRun(w, seed: 7);
        run.Go(2000);
        Console.WriteLine(run.Report);
    }
}
