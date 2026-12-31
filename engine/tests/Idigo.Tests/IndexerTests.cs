using System.Diagnostics;
using Idigo.Contract;
using Idigo.Index;
using Idigo.Library;
using Idigo.Vision;
using SkiaSharp;

namespace Idigo.Tests;

[TestClass]
public sealed class IndexerTests
{
    /// <summary>A small picture with words on it. The number makes each file different.</summary>
    public static void Draw(string path, string text, int number = 0)
    {
        using var bitmap = new SKBitmap(640, 420);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor((byte)(200 + number % 50), (byte)(200 + number / 50 % 50), 235));
        using var font = new SKFont(Letters(), 34);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        var y = 60;
        foreach (var line in text.Split('\n')) canvas.DrawText(line, 30, y += 55, SKTextAlign.Left, font, ink);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        bitmap.Encode(file, Path.GetExtension(path) == ".png" ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90);
    }

    /// <summary>By its file, because Wine cannot find fonts by name.</summary>
    public static SKTypeface Letters() => OperatingSystem.IsWindows()
        ? SKTypeface.FromFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf"))
        : SKTypeface.FromFamilyName("DejaVu Sans");

    sealed class Running : IDisposable
    {
        readonly Thread thread;
        public readonly Indexer Indexer;
        public readonly List<Report> Reports = [];

        public Running(Workspace w, Orders orders, string? textModels = null)
        {
            Indexer = new Indexer(w.App, textModels ?? Path.Combine(ModelFiles.Folder, "text"), r => { lock (Reports) Reports.Add(r); });
            Indexer.Obey(orders);
            thread = new Thread(Indexer.Run);
            thread.Start();
        }

        public void WaitUntilDone(long library)
        {
            for (var n = 0; n < 600; n++)
            {
                lock (Reports) if (Reports.Count > 0 && !Reports[^1].Working && Reports[^1].Library == library) return;
                Thread.Sleep(50);
            }
            Assert.Fail("The indexer did not finish within 30 seconds.");
        }

        public void Dispose()
        {
            Indexer.Stop();
            thread.Join();
            Indexer.Dispose();
        }
    }

    static readonly Orders Work = new() { Paused = false, Library = 1 };

    static long Number(Workspace w, string sql)
    {
        using var index = Database.OpenToRead(w.App.IndexDb, attach: w.App.LibraryDb);
        return index.Read(db => db.Number(sql));
    }

    [TestMethod]
    public void MakesThumbnailsNumbersAndText()
    {
        var textModels = ModelFiles.Need("text");
        using var w = new Workspace();
        ModelFiles.PlaceSearchModel(w.App.Models);
        Draw(Path.Combine(w.Root, "pics/Screenshots/exam.png"), "Exam timetable\nMathematics 9 March");
        Draw(Path.Combine(w.Root, "pics/Goa trip/beach.jpg"), "");
        w.File("pics/broken.jpg", "this is not a picture");
        w.File("pics/iphone.heic", "Windows cannot open this without an add-on");
        w.File("pics/clip.mp4", "nor is this a video");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        var id = w.List().ToDictionary(i => i.Name, i => i.Id);

        using (var running = new Running(w, Work with { Pictures = true }, textModels))
        {
            running.WaitUntilDone(1);
            foreach (var name in new[] { "exam.png", "beach.jpg" }) Assert.IsTrue(File.Exists(w.App.ThumbnailOf(id[name])));
            Assert.AreEqual(2, Number(w, "SELECT count(*) FROM vectors"));
            Assert.AreEqual(1, Number(w, "SELECT count(*) FROM facts WHERE status = 'needsExtension'"));
            Assert.AreEqual(1, Number(w, "SELECT attempts FROM jobs WHERE stage = 'read' AND state = 'failed'"), "the damaged file gets another chance later");

            using var search = new SearchEngineFor(w);
            Assert.AreEqual("exam.png", search.Names("mathematics"));
            Assert.AreEqual("beach.jpg", search.Names("goa"), "folder names count");
            Assert.AreEqual("iphone.heic", search.Names("iphone"), "names can be found without opening the file");
            Assert.AreEqual(MatchReason.Text, search.Run("timetable").Hits.Single().Reason);

            // Renamed, changed and removed files.
            w.Trash.Delete([id["beach.jpg"]]);
            w.Trash.Recycle([id["beach.jpg"]]);
            File.Move(Path.Combine(w.Root, "pics/iphone.heic"), Path.Combine(w.Root, "pics/android.heic"));
            Draw(Path.Combine(w.Root, "pics/Screenshots/exam.png"), "Chemistry instead");
            w.ScanAll();
            running.Indexer.Obey(Work with { Library = 2 });
            running.WaitUntilDone(2);
            Assert.AreEqual("", search.Names("goa"));
            Assert.IsFalse(File.Exists(w.App.ThumbnailOf(id["beach.jpg"])));
            Assert.AreEqual("android.heic", search.Names("android"));
            Assert.AreEqual("", search.Names("mathematics"));
            Assert.AreEqual("exam.png", search.Names("chemistry"));
        }
    }

    sealed class SearchEngineFor(Workspace w) : IDisposable
    {
        readonly Search.SearchEngine search = new(w.App, w.Library, w.Items, TimeProvider.System);
        public SearchResponse Run(string text) => search.Run(new SearchRequest(text, Workspace.All, [], SearchMode.Full, 300), PictureSearch.NoModel);
        public string Names(string text) => string.Join(' ', Run(text).Hits.Select(h => h.Item.Name));
        public void Dispose() => search.Dispose();
    }

    [TestMethod]
    public void AFileThatStopsTheIndexerIsSkippedAfterThreeTimes()
    {
        ModelFiles.Need("text");
        using var w = new Workspace();
        Draw(Path.Combine(w.Root, "pics/bad.jpg"), "");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        var id = w.List()[0].Id;
        for (var n = 1; n <= 3; n++)
        {
            // As if the program had died while this file was open.
            using (var index = IndexDb.OpenToWrite(w.App)) index.Write(db => Jobs.Start(db, new Job(id, "", ItemKind.Photo, 1), Stage.Read));
            using var running = new Running(w, new Orders());
            Thread.Sleep(300);
        }
        Assert.AreEqual(1, Number(w, "SELECT count(*) FROM jobs WHERE stage = 'read' AND state = 'skipped'"));
        Assert.AreEqual(1, Number(w, "SELECT count(*) FROM facts WHERE status = 'unreadable'"));
        using (var running = new Running(w, Work)) running.WaitUntilDone(1);
        Assert.IsFalse(File.Exists(w.App.ThumbnailOf(id)));

        using (var running = new Running(w, Work with { Retry = 1 })) running.WaitUntilDone(1);
        Assert.IsTrue(File.Exists(w.App.ThumbnailOf(id)), "the user asked to try again");
        Assert.AreEqual(1, Number(w, "SELECT count(*) FROM facts WHERE status = 'ok'"));
    }

    [TestMethod]
    public void ADamagedModelDoesNotSpoilPictures()
    {
        using var w = new Workspace();
        Draw(Path.Combine(w.Root, "pics/a.jpg"), "");
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        foreach (var name in new[] { "models/picture.onnx", "models/picture-older.onnx", "text/find.onnx" }) w.File($"data/{name}", "damaged");
        using (var running = new Running(w, Work with { Pictures = true }, Path.Combine(w.App.Root, "text"))) running.WaitUntilDone(1);
        Assert.IsTrue(File.Exists(w.App.ThumbnailOf(w.List()[0].Id)));
        Assert.AreEqual(0, Number(w, "SELECT count(*) FROM jobs WHERE state <> 'done'"));
        Assert.AreEqual(1, Number(w, "SELECT count(*) FROM jobs"));
    }

    [TestMethod]
    public void ADamagedIndexIsMadeAgain()
    {
        using var w = new Workspace();
        w.File("data/index.db", new string('x', 5000));
        using (var index = IndexDb.OpenToWrite(w.App)) Assert.AreEqual(2, index.Read(db => db.Number("PRAGMA user_version")));
    }
}
