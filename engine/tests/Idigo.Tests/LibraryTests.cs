using System.Diagnostics;
using Idigo.Contract;
using Idigo.Library;

[assembly: Parallelize(Scope = ExecutionScope.ClassLevel, Workers = 3)]

namespace Idigo.Tests;

[TestClass]
public sealed class LibraryTests
{
    static Workspace WithPictures()
    {
        var w = new Workspace();
        w.File("pics/dec.jpg", modified: new DateTime(2026, 12, 30, 10, 0, 0));
        w.File("pics/march.jpg", modified: new DateTime(2026, 3, 31, 23, 59, 59));
        w.File("pics/Screenshots/Screenshot 1.png", modified: new DateTime(2026, 3, 1, 0, 0, 0));
        w.File("pics/clip.mp4", modified: new DateTime(2025, 3, 5, 12, 0, 0));
        w.File("pics/notes.txt");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        return w;
    }

    [TestMethod]
    public void TimelineMatchesTheItems()
    {
        using var w = WithPictures();
        var timeline = w.Items.Timeline(Workspace.All);
        Assert.AreEqual(4, timeline.Total);
        CollectionAssert.AreEqual(new[] { "2026-12:1", "2026-03:2", "2025-03:1" }, timeline.Groups.Select(g => $"{g.Key}:{g.Count}").ToArray());
        CollectionAssert.AreEqual(new[] { "dec.jpg", "march.jpg", "Screenshot 1.png", "clip.mp4" }, w.List().Select(i => i.Name).ToArray());
        CollectionAssert.AreEqual(w.List().Skip(1).Take(2).Select(i => i.Id).ToArray(), w.Items.Ids(Workspace.All, 1, 3));
    }

    [TestMethod]
    public void TheTimelineGroupsByDayOrYear()
    {
        using var w = WithPictures();
        string[] Groups(GroupBy by) => [.. w.Items.Timeline(Workspace.All, by).Groups.Select(g => $"{g.Key}:{g.Count}")];
        CollectionAssert.AreEqual(new[] { "2026-12-30:1", "2026-03-31:1", "2026-03-01:1", "2025-03-05:1" }, Groups(GroupBy.Day));
        CollectionAssert.AreEqual(new[] { "2026:3", "2025:1" }, Groups(GroupBy.Year));
    }

    [TestMethod]
    public void RecentlyAddedFollowsTheArrivalAndNotTheDateOfThePicture()
    {
        using var w = WithPictures();
        var recent = new ItemFilter(new View(ViewType.Recent));
        void Arrived(string name, int daysAgo) => w.Library.Write(db => db.Run("UPDATE items SET added = $1 WHERE name = $2", DateTime.Now.AddDays(-daysAgo).ToString("s"), name));
        Arrived("dec.jpg", 31);
        Arrived("march.jpg", 5);
        Arrived("clip.mp4", 2);
        Arrived("Screenshot 1.png", 0);
        CollectionAssert.AreEqual(new[] { "Screenshot 1.png", "clip.mp4", "march.jpg" }, w.List(recent).Select(i => i.Name).ToArray());
        CollectionAssert.AreEqual(w.List(recent).Select(i => i.Id).ToArray(), w.Items.Ids(recent, 0, 10));
        var days = w.Items.Timeline(recent, GroupBy.Day);
        Assert.AreEqual((3, $"{DateTime.Now.AddDays(-5):yyyy-MM-dd}"), (days.Total, days.Groups[^1].Key));
    }

    [TestMethod]
    public void ANewDatabaseIsMadeCompletelyOrNotAtAll()
    {
        using var w = new Workspace();
        var path = Path.Combine(w.Root, "half.db");
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => Database.Open(path, "PRAGMA user_version = 5; CREATE TABLE a (x); STOPPED HERE;"));
        using var db = Database.Open(path, "PRAGMA user_version = 5; CREATE TABLE a (x); CREATE TABLE b (x);");
        Assert.AreEqual((5, 2), (db.Read(c => c.Number("PRAGMA user_version")), db.Read(c => c.Number("SELECT count(*) FROM sqlite_master"))));
    }

    [TestMethod]
    public void AnOlderLibraryIsUpgradedAndKeepsEverything()
    {
        using var w = new Workspace();
        var app = new AppFolder(Path.Combine(w.Root, "older"));
        using (var old = Database.Open(app.LibraryDb, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "old", "library-1.sql"))))
            old.Write(db => db.Run("""
                INSERT INTO sources (id, path, name, volume_id) VALUES (1, 'C:\pics', 'pics', 'X');
                INSERT INTO items (id, source_id, path, name, volume_id, size_bytes, modified_utc, kind, date, date_source, thumb_version, favourite)
                  VALUES (7, 1, 'C:\pics\a.jpg', 'a.jpg', 'X', 1, 1, 'photo', '2026-03-01T10:00:00', 'taken', 1, 1);
                INSERT INTO albums (id, name, created) VALUES (1, 'Zoo', '2026-01-01'), (2, 'Art', '2026-01-02');
                INSERT INTO album_items (album_id, item_id, position) VALUES (1, 7, 1);
                """));
        using var library = Database.OpenLibrary(app);
        Assert.AreEqual(2, library.Read(db => db.Number("PRAGMA user_version")));
        var item = new Items(library).Get(7);
        Assert.AreEqual((true, 0, "2026-03-01T10:00:00"), (item.Favourite, item.ThumbVersion, item.Date));
        CollectionAssert.AreEqual(new[] { "Art:0", "Zoo:1" }, new Albums(library).List().Select(a => $"{a.Name}:{a.ItemCount}").ToArray());
        CollectionAssert.AreEqual(Layout(w.Library), Layout(library), "an upgraded library must have the same columns as a new one");
        Assert.IsTrue(Directory.EnumerateFiles(app.Root, "library.db*bak*").Any(), "a copy from before the upgrade must be kept");

        static string[] Layout(Database db) => [.. db.Read(c => c.All(
            "SELECT m.name || '.' || p.name || ' ' || p.type || ' ' || p.\"notnull\" || ' ' || coalesce(p.dflt_value, '') FROM sqlite_master m JOIN pragma_table_info(m.name) p WHERE m.type IN ('table', 'index') ORDER BY 1", r => r.GetString(0)))];
    }

    [TestMethod]
    public void AlbumsHaveAnOrderAndACoverOfTheUsersChoice()
    {
        using var w = WithPictures();
        var ids = w.List().Select(i => i.Id).ToArray();
        string Order() => string.Join(' ', w.Albums.List().Select(a => a.Name));
        var (a, b, c) = (w.Albums.Create("A", [ids[0], ids[1]]).Id, w.Albums.Create("B", []).Id, w.Albums.Create("C", []).Id);
        Assert.AreEqual("C B A", Order(), "a new album comes first");
        w.Albums.Reorder([b, a, c]);
        Assert.AreEqual("B A C", Order());
        w.Albums.Create("D", []);
        Assert.AreEqual("D B A C", Order());

        Assert.AreEqual(ids[1], w.Albums.SetCover(a, ids[1]).Cover!.Id);
        Assert.AreEqual(ErrorCode.NotFound, Assert.ThrowsExactly<IdigoException>(() => w.Albums.SetCover(a, ids[2])).Code);
        w.Trash.Delete([ids[1]]);
        Assert.AreEqual(ids[0], w.Albums.Get(a).Cover!.Id, "a deleted picture cannot be the cover");
        w.Trash.Restore([ids[1]], keepBoth: false);
        Assert.AreEqual(ids[1], w.Albums.Get(a).Cover!.Id);
        w.Albums.RemoveItems(a, [ids[1]]);
        Assert.AreEqual(ids[0], w.Albums.Get(a).Cover!.Id);
    }

    [TestMethod]
    public void FiltersCombine()
    {
        using var w = WithPictures();
        string[] Names(ItemFilter f) => [.. w.List(f).Select(i => i.Name)];
        CollectionAssert.AreEqual(new[] { "march.jpg", "Screenshot 1.png" }, Names(Workspace.All with { From = "2026-03-01", To = "2026-03-31" }));
        CollectionAssert.AreEqual(new[] { "march.jpg" }, Names(Workspace.All with { From = "2026-03-01", To = "2026-03-31", Kinds = [ItemKind.Photo] }));
        CollectionAssert.AreEqual(new[] { "clip.mp4" }, Names(new ItemFilter(new View(ViewType.Videos))));
        CollectionAssert.AreEqual(new[] { "Screenshot 1.png" }, Names(new ItemFilter(new View(ViewType.Screenshots))));
        w.Items.SetFavourite([w.List()[0].Id], true);
        CollectionAssert.AreEqual(new[] { "dec.jpg" }, Names(Workspace.All with { Favourite = true }));
        CollectionAssert.AreEqual(new[] { "dec.jpg" }, Names(new ItemFilter(new View(ViewType.Favourites))));
        Assert.IsEmpty(Names(Workspace.All with { FolderIds = [99] }));
    }

    [TestMethod]
    public void AFolderThatIsSwitchedOffHidesItsItems()
    {
        using var w = WithPictures();
        var id = w.Folders.Sources()[0].Id;
        w.Folders.Update(id, enabled: false, excluded: null);
        Assert.AreEqual(0, w.Items.Timeline(Workspace.All).Total);
        w.Folders.Update(id, enabled: true, excluded: null);
        Assert.AreEqual(4, w.Items.Timeline(Workspace.All).Total);
    }

    [TestMethod]
    public void AlbumsKeepTheirOrderAndRefuseTheSameName()
    {
        using var w = WithPictures();
        var ids = w.List().Select(i => i.Id).ToArray();
        var album = w.Albums.Create(" Été ", [ids[2], ids[0]]);
        Assert.AreEqual("Été", album.Name);
        Assert.AreEqual(ids[2], album.Cover!.Id);
        Assert.AreEqual(ErrorCode.NameTaken, Assert.ThrowsExactly<IdigoException>(() => w.Albums.Create("ÉTÉ", [])).Code);
        Assert.AreEqual(ErrorCode.NameTaken, Assert.ThrowsExactly<IdigoException>(() => w.Albums.Create("  ", [])).Code);
        Assert.AreEqual("été", w.Albums.Rename(album.Id, "été").Name);
        Assert.AreEqual(3, w.Albums.AddItems(album.Id, [ids[2], ids[1]]).ItemCount);
        Assert.AreEqual(1, w.Albums.RemoveItems(album.Id, [ids[2], ids[1]]).ItemCount);
        w.Albums.Delete(album.Id);
        Assert.AreEqual(4, w.Items.Timeline(Workspace.All).Total);
        Assert.AreEqual(ErrorCode.NotFound, Assert.ThrowsExactly<IdigoException>(() => w.Albums.Get(album.Id)).Code);
    }

    [TestMethod]
    public void AFolderInsideAnotherOneCountsEachFileOnce()
    {
        using var w = WithPictures();
        w.Folders.Add([Path.Combine(w.Root, "pics", "Screenshots")]);
        w.ScanAll();
        int[] Counts() => [.. w.Folders.List(_ => FolderStatus.Ok).Select(f => f.ItemCount)];
        CollectionAssert.AreEqual(new[] { 3, 1 }, Counts());
        var shot = w.List(new ItemFilter(new View(ViewType.Screenshots)))[0].Id;
        w.Folders.Remove(w.Folders.Sources()[1].Id);
        w.ScanAll();
        CollectionAssert.AreEqual(new[] { 4 }, Counts());
        Assert.AreEqual(shot, w.List(new ItemFilter(new View(ViewType.Screenshots)))[0].Id, "the item must stay the same one");
    }

    [TestMethod]
    public void AnIdIsNeverUsedAgain()
    {
        using var w = WithPictures();
        var highest = w.List().Max(i => i.Id);
        w.Folders.Remove(w.Folders.Sources()[0].Id);
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        Assert.IsGreaterThan(highest, w.List().Min(i => i.Id));
    }

    [TestMethod]
    public void AHundredThousandItemsAreFast()
    {
        using var w = new Workspace();
        w.Folders.Add([w.Folder("pics")]);
        w.Library.Write(db => db.Run("""
            WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000)
            INSERT INTO items (source_id, path, name, volume_id, size_bytes, modified_utc, kind, date, date_source, added)
            SELECT 1, 'C:\pics\' || i || '.jpg', i || '.jpg', 'X', i, i, CASE i % 4 WHEN 0 THEN 'screenshot' ELSE 'photo' END,
              strftime('%Y-%m-%dT%H:%M:%S', 1500000000 + i * 2500, 'unixepoch'), 'taken', strftime('%Y-%m-%dT%H:%M:%S', 'now', '-' || (i % 1000) || ' days') FROM n
            """));
        double Best(Action work)
        {
            var times = Enumerable.Range(0, 4).Select(_ => { var t = Stopwatch.StartNew(); work(); return t.Elapsed.TotalMilliseconds; });
            return times.Min();
        }
        var timeline = Best(() => w.Items.Timeline(Workspace.All));
        var first = Best(() => w.Items.List(Workspace.All, 0, 200));
        var deep = Best(() => w.Items.List(Workspace.All, 95_000, 200));
        var ids = Best(() => w.Items.Ids(Workspace.All, 0, 100_000));
        var recent = new ItemFilter(new View(ViewType.Recent));
        var days = Best(() => w.Items.Timeline(Workspace.All, GroupBy.Day));
        var arrivals = Best(() => { w.Items.Timeline(recent, GroupBy.Day); w.Items.List(recent, 0, 200); });
        Console.WriteLine($"by day {days:F1} ms, recently added {arrivals:F1} ms");
        Assert.IsLessThan(100, days);
        Assert.IsLessThan(30, arrivals);
        Console.WriteLine($"timeline {timeline:F1} ms, first page {first:F1} ms, page at 95,000 {deep:F1} ms, every id {ids:F1} ms");
        Assert.IsLessThan(100, timeline);
        Assert.IsLessThan(20, first);
        Assert.IsLessThan(20, deep);
    }
}
