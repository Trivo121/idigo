using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Idigo.Contract;
using Idigo.Engine;
using Idigo.Engine.Indexing;

namespace Idigo.Tests;

/// <summary>The real program with its real indexer process, spoken to as the shell does.</summary>
sealed class RunningEngine : IDisposable
{
    readonly Process process;
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> waiting = new();
    public readonly ConcurrentQueue<(string Method, JsonElement Params)> Messages = new();
    long next;

    public RunningEngine(string data, string home)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "idigo-engine.exe" : "idigo-engine"))
        {
            ArgumentList = { "--data", data }, RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
        };
        start.Environment["HOME"] = home;
        process = Process.Start(start)!;
        new Thread(() =>
        {
            while (process.StandardOutput.ReadLine() is { } line)
            {
                var message = JsonDocument.Parse(line).RootElement;
                if (message.TryGetProperty("id", out var id)) waiting[id.GetInt64()].SetResult(message);
                else Messages.Enqueue((message.GetProperty("method").GetString()!, message.GetProperty("params")));
            }
        }) { IsBackground = true }.Start();
    }

    public JsonElement Call(string method, object? values = null)
    {
        var id = Interlocked.Increment(ref next);
        var answer = waiting[id] = new();
        lock (process) process.StandardInput.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = values ?? new { } }, Json.Options));
        if (!answer.Task.Wait(TimeSpan.FromSeconds(20))) Assert.Fail($"No answer to {method}.");
        var message = answer.Task.Result;
        return message.TryGetProperty("error", out var error) ? throw new InvalidOperationException($"{method}: {error}") : message.GetProperty("result");
    }

    public void WaitFor(string what, Func<bool> condition, int seconds = 40)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(100)) if (condition()) return;
        Assert.Fail($"Waited too long for: {what}. Status: {Call("index.getStatus")}");
    }

    public void WaitUntilIndexed(int total) => WaitFor("the index", () => Call("index.getStatus") is var s && s.GetProperty("total").GetInt32() == total && s.GetProperty("state").GetString() == "done");

    public string Names(string text, string mode = "full", object? filter = null) =>
        string.Join(' ', Call("search.run", new { text, mode, filter = filter ?? All, ignoredChips = Array.Empty<string>(), limit = 100 }).GetProperty("hits").EnumerateArray().Select(h => h.GetProperty("item").GetProperty("name").GetString()));

    public static readonly object All = new { view = new { type = "all" } };

    public JsonElement[] List() => [.. Call("items.list", new { filter = All, offset = 0, limit = 1000 }).EnumerateArray()];

    public int Close()
    {
        process.StandardInput.Close();
        if (!process.WaitForExit(4000)) Assert.Fail("The engine did not quit within 4 seconds.");
        return process.ExitCode;
    }

    public void Dispose()
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        process.Dispose();
    }
}

[TestClass]
public sealed class EngineTests
{
    static string Temporary() => Directory.CreateTempSubdirectory("idigo-test-").FullName;

    [TestMethod]
    public void FromSetupToSearchToDeleteAll()
    {
        ModelFiles.Need("text");
        var root = Temporary();
        var (data, pics) = (Path.Combine(root, "data"), Path.Combine(root, "pics"));
        IndexerTests.Draw(Path.Combine(pics, "Screenshots", "Zebrafile 1.png"), "Exam timetable\nMathematics 9 March");
        IndexerTests.Draw(Path.Combine(pics, "Zebrafolder", "bill.jpg"), "Pizza receipt\nTotal 480");
        File.WriteAllText(Path.Combine(pics, "Zebrabroken.jpg"), "not a picture");
        ModelFiles.PlaceSearchModel(Path.Combine(data, "models"));

        using (var engine = new RunningEngine(data, root))
        {
            Assert.IsFalse(engine.Call("app.getState").GetProperty("setupDone").GetBoolean());
            Assert.AreEqual("ready", engine.Call("model.get").GetProperty("state").GetString());
            engine.Call("folders.add", new { paths = new[] { pics } });
            engine.WaitFor("the scan", () => engine.List().Length == 3);
            engine.Call("app.completeSetup");
            engine.WaitUntilIndexed(3);

            Assert.AreEqual("Zebrafile 1.png", engine.Names("mathematics"));
            Assert.AreEqual("bill.jpg", engine.Names("pizza", "fast"));
            Assert.AreEqual("bill.jpg", engine.Names("zebrafolder", "fast"));
            engine.WaitFor("the copied facts", () => engine.List().All(i => i.GetProperty("name").GetString() == "Zebrabroken.jpg" || i.GetProperty("thumbVersion").GetInt32() == 1));
            var bill = engine.List().Single(i => i.GetProperty("name").GetString() == "bill.jpg");
            Assert.AreEqual((640, 420), (bill.GetProperty("width").GetInt32(), bill.GetProperty("height").GetInt32()));
            var id = bill.GetProperty("id").GetInt64();
            var details = engine.Call("items.get", new { id });
            Assert.AreEqual("done", details.GetProperty("text").GetProperty("status").GetString());
            StringAssert.Contains(details.GetProperty("text").GetProperty("lines")[0].GetProperty("text").GetString(), "Pizza");
            Assert.AreEqual("image/jpeg", engine.Call("shell.getMedia", new { id }).GetProperty("mime").GetString());

            // Recent searches: newest first, each once, kept over a new index.
            foreach (var text in new[] { "pizza", " Mathematics ", "x", "PIZZA" }) engine.Call("search.remember", new { text });
            string Recent() => string.Join(',', engine.Call("search.recent").EnumerateArray().Select(r => r.GetString()));
            Assert.AreEqual("PIZZA,Mathematics", Recent());
            var mark = engine.Call("search.marks", new { id, text = "pizza", ignoredChips = Array.Empty<string>() })[0];
            Assert.AreEqual((0, 5), (mark.GetProperty("ranges")[0][0].GetInt32(), mark.GetProperty("ranges")[0][1].GetInt32()));

            // Delete, undo, reset. Everything is searchable again.
            Assert.AreEqual(1, engine.Call("items.delete", new { ids = new[] { id } }).GetProperty("done").GetArrayLength());
            Assert.AreEqual("", engine.Names("pizza"));
            Assert.AreEqual(1, engine.Call("trash.list").GetArrayLength());
            engine.Call("trash.restore", new { ids = new[] { id } });
            Assert.IsTrue(File.Exists(Path.Combine(pics, "Zebrafolder", "bill.jpg")));
            engine.Call("items.setFavourite", new { ids = new[] { id }, value = true });
            engine.Call("index.reset");
            engine.WaitFor("a new index", () => engine.Names("pizza") == "bill.jpg");
            engine.WaitUntilIndexed(3);
            Assert.IsTrue(engine.Call("items.get", new { id }).GetProperty("favourite").GetBoolean());
            Assert.AreEqual("PIZZA,Mathematics", Recent());

            // The damaged file is tried three times, then listed.
            engine.WaitFor("the skipped file", () => engine.Call("index.listSkipped").GetArrayLength() == 1, 100);
            Assert.IsTrue(engine.Messages.Any(m => m.Method == "library.changed") && engine.Messages.Any(m => m.Method == "index.changed"));

            engine.Call("items.delete", new { ids = new[] { id } });
            engine.Call("app.deleteAllData", new { heldFiles = "restore" });
            Assert.IsFalse(engine.Call("app.getState").GetProperty("setupDone").GetBoolean());
            Assert.IsEmpty(engine.List());
            Assert.AreEqual("", Recent());
            Assert.IsFalse(Directory.Exists(Path.Combine(data, "thumbs")) || Directory.Exists(Path.Combine(data, "models")));
            Assert.AreEqual(3, Directory.EnumerateFiles(pics, "*", SearchOption.AllDirectories).Count(), "the user's files must all still be there");
            Assert.AreEqual(0, engine.Close());
        }

        // The rule: no names, paths, recognised text or searches in the logs.
        var logs = string.Concat(Directory.EnumerateFiles(Path.Combine(data, "logs")).Select(File.ReadAllText));
        StringAssert.Contains(logs, "DamagedPictureException", "there must be something in the logs, or this test proves nothing");
        foreach (var secret in new[] { "zebra", "pizza", "mathematics", "timetable", "bill", pics }) Assert.IsFalse(logs.Contains(secret, StringComparison.OrdinalIgnoreCase), secret);
        Directory.Delete(root, recursive: true);
    }

    [TestMethod]
    public void TheIndexIsCompleteAfterForcedStops()
    {
        ModelFiles.Need("text");
        const int pictures = 250;
        var root = Temporary();
        for (var n = 0; n < pictures; n++) IndexerTests.Draw(Path.Combine(root, "pics", $"{n}.jpg"), n % 5 == 0 ? $"ticket {(char)('a' + n / 5 % 25)}{(char)('a' + n / 125)}xyz" : "", n);
        using var engine = new RunningEngine(Path.Combine(root, "data"), root);
        engine.Call("folders.add", new { paths = new[] { Path.Combine(root, "pics") } });
        engine.Call("app.completeSetup");
        var random = new Random(11);
        var stops = 0;
        for (var clock = Stopwatch.StartNew(); stops < 10 && clock.Elapsed.TotalSeconds < 30;)
        {
            Thread.Sleep(random.Next(400, 1400));
            foreach (var indexer in Process.GetProcessesByName("idigo-engine").Where(IsOurs))
            {
                indexer.Kill();
                stops++;
            }
        }
        engine.WaitUntilIndexed(pictures);
        engine.WaitFor("the retries", () => engine.List().All(i => i.GetProperty("thumbVersion").GetInt32() == 1), 90);
        engine.WaitUntilIndexed(pictures);
        Assert.AreEqual(pictures, Directory.EnumerateFiles(Path.Combine(root, "data", "thumbs"), "*.webp", SearchOption.AllDirectories).Count());
        Assert.AreEqual(pictures / 5, engine.Names("ticket").Split(' ').Length);
        Assert.AreEqual(0, engine.Call("index.listSkipped").GetArrayLength());
        Console.WriteLine($"{stops} forced stops while {pictures} pictures were read. Nothing is missing.");
        engine.Close();
        Directory.Delete(root, recursive: true);

        // Other tests may be running engines too. The indexer's log says which process it is.
        bool IsOurs(Process p) => Directory.EnumerateFiles(Path.Combine(root, "data", "logs"), "*-indexer.log").Any(f => ReadShared(f).Contains($"started as process {p.Id}."));
    }

    static string ReadShared(string path)
    {
        using var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return file.ReadToEnd();
    }

    [TestMethod]
    public void OnlyTwoPlacesInTheCodeCanMoveOrDeleteFiles()
    {
        var source = Path.GetFullPath(Path.Combine(ModelFiles.Folder, "../../engine/src"));
        var calls = new Regex(@"\b(File|Directory|FileSystem)\.(Delete|Move|Replace|WriteAll\w+|AppendAll\w+)\b|\.(MoveTo|CopyTo\(Path|Delete\(\))|MoveFileEx|DeleteFile|SHFileOperation|IFileOperation");
        var found = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && calls.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(source, f).Replace('\\', '/')).Order().ToArray();
        // Log.cs only adds lines to the app's own log. RecycleBin.cs only sends files to the Windows Recycle Bin.
        string[] allowed = ["Idigo.Contract/AppFolder.cs", "Idigo.Contract/Log.cs", "Idigo.Files/HeldFolders.cs", "Idigo.Files/Mover.cs", "Idigo.Files/RecycleBin.cs", "Idigo.Files/Trash.cs"];
        Assert.IsEmpty(found.Except(allowed), string.Join(", ", found.Except(allowed)));
        Assert.Contains("Idigo.Files/Mover.cs", found);
    }

    // ------------------------------------------------------------ rules and settings

    [TestMethod]
    public void TheIndexerStepsAside()
    {
        var pc = new PcState { FreeDisk = 1L << 40, FreeMemory = 4L << 30 };
        PausedBy? Reason(PcState p, Settings? s = null, bool user = false) => IndexingRules.Decide(p, s ?? new(), user, true, 8).Reason;
        Assert.IsNull(Reason(pc));
        Assert.AreEqual(PausedBy.User, Reason(pc, user: true));
        Assert.AreEqual(PausedBy.Battery, Reason(pc with { OnBattery = true }));
        Assert.IsNull(Reason(pc with { OnBattery = true }, new Settings { IndexOnBattery = true }));
        Assert.AreEqual(PausedBy.Battery, Reason(pc with { OnBattery = true, BatterySaver = true }, new Settings { IndexOnBattery = true }));
        Assert.AreEqual(PausedBy.Fullscreen, Reason(pc with { FullScreen = true }));
        Assert.AreEqual(PausedBy.DiskFull, Reason(pc with { FreeDisk = 1L << 30 }));
        Assert.IsTrue(IndexingRules.Decide(pc with { FreeMemory = 500 << 20 }, new(), false, true, 8).Orders.Paused);

        var fast = new Settings { IndexSpeed = IndexSpeed.Fast };
        Assert.AreEqual(2, IndexingRules.Decide(pc, fast, false, true, 8).Orders.Threads);
        Assert.AreEqual(4, IndexingRules.Decide(pc with { Idle = TimeSpan.FromMinutes(3) }, fast, false, true, 8).Orders.Threads);
        Assert.AreEqual(1, IndexingRules.Decide(pc with { OnBattery = true, Idle = TimeSpan.FromMinutes(3) }, fast with { IndexOnBattery = true }, false, true, 8).Orders.Threads);
    }

    [TestMethod]
    public void OnlyWebAndMailLinksCanBeOpened()
    {
        foreach (var url in new[] { "file:///C:/Windows/notepad.exe", @"C:\Windows\notepad.exe", @"\\server\share\a.exe", "ms-settings:privacy", "javascript:alert(1)", "calc.exe", "", "www.example.com", "search-ms:query=a" })
            Assert.AreEqual("This kind of link can’t be opened.", Assert.ThrowsExactly<IdigoException>(() => Idigo.Engine.Desktop.Desktop.OpenLink(url)).Message, url);
    }

    [TestMethod]
    public void SettingsSurviveADamagedFile()
    {
        using var w = new Workspace();
        var file = new SettingsFile(w.App);
        Assert.IsFalse(file.Now.SetupDone);
        file.Change(s => s with { SetupDone = true });
        file.Change(JsonDocument.Parse("""{"theme":"dark","unknown":5}""").RootElement);
        Assert.AreEqual((true, Theme.Dark, TileSize.Medium), (new SettingsFile(w.App).Now is var n ? n.SetupDone : false, n.Settings.Theme, n.Settings.TileSize));
        Assert.ThrowsExactly<JsonException>(() => file.Change(JsonDocument.Parse("""{"theme":"purple"}""").RootElement));
        Assert.AreEqual(Theme.Dark, new SettingsFile(w.App).Now.Settings.Theme);
        File.WriteAllText(w.App.Settings, "{ half");
        Assert.IsTrue(new SettingsFile(w.App).Now is { SetupDone: true, Settings.Theme: Theme.System });
        Assert.IsTrue(File.Exists(w.App.Settings + ".bad"));
    }

    [TestMethod]
    public void ADamagedLibraryIsExplainedAndNotTouched()
    {
        var root = Temporary();
        File.WriteAllText(Path.Combine(root, "library.db"), new string('x', 9000));
        using (var engine = new RunningEngine(root, root))
        {
            var error = Assert.ThrowsExactly<InvalidOperationException>(() => engine.Call("app.getState"));
            StringAssert.Contains(error.Message, "Your pictures are safe");
            Assert.AreEqual(0, engine.Close());
        }
        Assert.AreEqual(9000, new FileInfo(Path.Combine(root, "library.db")).Length);
        Directory.Delete(root, recursive: true);
    }
}
