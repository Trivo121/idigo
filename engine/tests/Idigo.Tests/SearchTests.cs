using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Idigo.Contract;
using Idigo.Index;
using Idigo.Library;
using Idigo.Search;
using Idigo.Vision;

namespace Idigo.Tests;

[TestClass]
public sealed class SearchTests
{
    static readonly JsonElement Cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "query-cases.json"))).RootElement;

    static string[] Strings(JsonElement parent, string name) => parent.TryGetProperty(name, out var list) ? [.. list.EnumerateArray().Select(e => e.GetString()!)] : [];

    [TestMethod]
    public void ReadsEveryQueryCaseLikeTheMock()
    {
        var today = DateOnly.Parse(Cases.GetProperty("today").GetString()!, CultureInfo.InvariantCulture);
        foreach (var c in Cases.GetProperty("cases").EnumerateArray())
        {
            var text = c.GetProperty("text").GetString()!;
            var query = QueryReader.Read(text, today, Strings(c, "ignored"));
            CollectionAssert.AreEqual(Strings(c, "words"), query.Words.ToArray(), text);
            CollectionAssert.AreEqual(Strings(c, "phrases"), query.Phrases.ToArray(), text);
            var chips = c.GetProperty("chips").EnumerateArray().Select(x => (x.GetProperty("id").GetString(), x.GetProperty("kind").GetString(), x.GetProperty("label").GetString()));
            CollectionAssert.AreEqual(chips.ToArray(), query.Chips.Select(x => ((string?)x.Id, (string?)Json.NameOf(x.Kind), (string?)x.Label)).ToArray(), text);
        }
    }

    /// <summary>Items with the given name, text and date, as if they had been indexed.</summary>
    static (Workspace, SearchEngine) With(params (string Name, string Text, string Date)[] files)
    {
        var w = new Workspace();
        foreach (var f in files) w.File($"pics/{f.Name}", f.Name, DateTime.Parse(f.Date, CultureInfo.InvariantCulture));
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        using var index = IndexDb.OpenToWrite(w.App);
        foreach (var item in w.List())
            index.Write(db => db.Run("INSERT INTO documents (item_id, text, name, folder) VALUES ($1, $2, $3, 'pics')", item.Id, files.First(f => f.Name == item.Name).Text, Path.GetFileNameWithoutExtension(item.Name)));
        return (w, new SearchEngine(w.App, w.Library, w.Items, new Today()));
    }

    sealed class Today : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    static SearchResponse Run(SearchEngine search, string text, ItemFilter? filter = null, params string[] ignored) =>
        search.Run(new SearchRequest(text, filter ?? Workspace.All, ignored, SearchMode.Full, 300), PictureSearch.NoModel);

    static string Names(SearchResponse r) => string.Join(' ', r.Hits.Select(h => h.Item.Name));

    [TestMethod]
    public void FindsWordsBeginningsAndMiddles()
    {
        var (w, search) = With(
            ("exam.png", "Exam timetable\nMathematics 9 March", "2026-03-01"),
            ("wifi.png", "The wifipassword is blue42", "2026-03-02"),
            ("far.png", "The timetable of trains\nbefore the exam", "2026-03-03"),
            ("Holiday plan.jpg", "", "2026-12-24"),
            ("odd.png", "100% AND \"quoted\" NOT * near(this)", "2026-03-04"));
        using var _ = w;
        using var __ = search;
        Assert.AreEqual("exam.png far.png", Names(Run(search, "exam timetable")), "words next to each other go first");
        Assert.AreEqual("exam.png", Names(Run(search, "\"exam timetable\"")));
        Assert.AreEqual("exam.png", Names(Run(search, "mathem")));
        Assert.AreEqual("wifi.png", Names(Run(search, "password")));
        Assert.AreEqual("wifi.png", Names(Run(search, "password is")));
        Assert.AreEqual("wifi.png", Names(Run(search, "wifi PASSWORD")));
        Assert.AreEqual("", Names(Run(search, "exam password")));
        Assert.AreEqual(MatchReason.Name, Run(search, "holiday").Hits.Single().Reason);
        Assert.AreEqual("Holiday plan.jpg", Names(Run(search, "holiday december")));
        Assert.AreEqual("", Names(Run(search, "holiday november")));
        Assert.AreEqual("Holiday plan.jpg", Names(Run(search, "last week")));
        Assert.AreEqual("exam.png", Names(Run(search, "mathematics march", null, "date:month-3")));
        foreach (var odd in new[] { "AND", "\"", "\"\"", "\"%\"", "*", "NOT near(", "a\"b", "'; DROP TABLE items", "100%", "-", ":", "text:exam", "^exam", "ß", "परीक्षा", "🎂", "x\0y", new string('a', 5000) })
            Run(search, odd);
        Assert.AreEqual("odd.png", Names(Run(search, "AND quoted")));
    }

    [TestMethod]
    public void MarksShowWhereTheWordsAreInThePicture()
    {
        var (w, search) = With(("exam.png", "", "2026-03-01"));
        using var _ = w;
        using var __ = search;
        var id = w.List()[0].Id;
        using (var index = IndexDb.OpenToWrite(w.App))
            foreach (var (text, line) in new[] { "Exam timetable, reexamined", "Room 12", "EXAM on 9 March" }.Select((text, line) => (text, line)))
                index.Write(db => db.Run("INSERT INTO text_lines VALUES ($1, $2, $3, 0, 0, 1, 0.1, 0, 0.9)", id, line, text));
        string Marked(string text, params string[] ignored) =>
            string.Join(' ', search.Marks(id, text, ignored).Select(m => $"{m.Line}:{string.Join(',', m.Ranges.Select(r => $"{r[0]}-{r[1]}"))}"));
        Assert.AreEqual("0:0-4 2:0-4", Marked("exam"), "the middle of a word counts only when nothing begins with it");
        Assert.AreEqual("0:0-4,16-21 2:0-4", Marked("exam reexa"));
        Assert.AreEqual("0:5-14", Marked("timetable"));
        Assert.AreEqual("0:0-14", Marked("\"exam timetable\""));
        Assert.AreEqual("0:8-14", Marked("etable"));
        Assert.AreEqual("", Marked("exam giraffe"), "all words must be there");
        Assert.AreEqual("0:0-4 2:0-4", Marked("exam march"), "March was read as a date");
        Assert.AreEqual("0:0-4 2:0-4,10-15", Marked("exam march", "date:month-3"));
        Assert.AreEqual("", Marked("  "));
    }

    [TestMethod]
    public void FiltersApplyToSearch()
    {
        var (w, search) = With(("a.jpg", "invoice one", "2026-01-01"), ("b.png", "invoice two", "2025-06-01"), ("Screenshot c.png", "invoice three", "2026-02-01"));
        using var _ = w;
        using var __ = search;
        var b = w.List().First(i => i.Name == "b.png").Id;
        var album = w.Albums.Create("Bills", [b]);
        Assert.HasCount(3, Run(search, "invoice").Hits);
        Assert.AreEqual("b.png", Names(Run(search, "invoice", new ItemFilter(new View(ViewType.Album, album.Id)))));
        Assert.AreEqual("Screenshot c.png", Names(Run(search, "invoice screenshots")));
        Assert.AreEqual("b.png", Names(Run(search, "invoice", Workspace.All with { To = "2025-12-31" })));
        w.Trash.Delete([b]);
        Assert.HasCount(2, Run(search, "invoice").Hits);
        w.Folders.Update(1, enabled: false, null);
        Assert.IsEmpty(Run(search, "invoice").Hits);
    }

    [TestMethod]
    public void SnippetsMarkTheRightLetters()
    {
        static string Marked(string text, params string[] words)
        {
            var s = SearchEngine.SnippetOf(text, words)!;
            return string.Concat(s.Text.Select((c, i) => (s.Ranges.Any(r => r[0] == i) ? "[" : "") + c + (s.Ranges.Any(r => r[1] == i + 1) ? "]" : "")));
        }
        Assert.AreEqual("[Total] to [pay]", Marked("Thanks\nTotal to pay\nBye", "total", "pay"));
        Assert.AreEqual("repay the [pay]ment", Marked("repay the payment", "pay"));
        Assert.AreEqual("wifi[password]", Marked("wifipassword", "password"));
        Assert.AreEqual("[examen]", Marked("examen", "exam", "examen"));
        Assert.AreEqual("…timetable [meeting] at nine", Marked("exam schedule and timetable meeting at nine", "meeting"));
        Assert.AreEqual("…[meeting] at nine", Marked("averyveryverylongword meeting at nine", "meeting"));
        Assert.AreEqual("…aaaaaaaaaaaa[meeting]", Marked(new string('a', 200) + "meeting", "meeting"));
        var cut = Marked($"{string.Join(' ', Enumerable.Repeat("before", 60))} the target word {string.Join(' ', Enumerable.Repeat("after", 60))}", "target");
        StringAssert.Contains(cut, "the [target] word");
        Assert.IsTrue(cut.StartsWith('…') && cut.EndsWith('…') && cut.Length < 170);
        Assert.IsNull(SearchEngine.SnippetOf("nothing here", ["exam"]));
    }

    // ------------------------------------------------------------ pictures

    static float[] RandomNumbers(Random random)
    {
        var numbers = new float[SearchModels.Numbers];
        for (var i = 0; i < numbers.Length; i++) numbers[i] = (float)(random.NextDouble() - 0.5);
        var length = MathF.Sqrt(numbers.Sum(n => n * n));
        return [.. numbers.Select(n => n / length)];
    }

    static void Save(Database index, long item, long slot) => index.Write(db => db.Run("INSERT OR REPLACE INTO vectors VALUES ($1, $2)", item, slot));

    [TestMethod]
    public void VectorFileKeepsNumbersAndSurvivesCrashes()
    {
        using var w = new Workspace();
        using var index = IndexDb.OpenToWrite(w.App);
        using var reading = Database.OpenToRead(w.App.IndexDb);
        var random = new Random(3);
        var numbers = Enumerable.Range(0, 1200).Select(_ => RandomNumbers(random)).ToArray();
        var vectors = new PictureVectors();
        var ids = Enumerable.Range(0, 1200).Select(i => (long)i).ToList();
        void Check(int count)
        {
            vectors.Update(w.App, reading);
            for (var i = 0; i < count; i += 50)
            {
                var best = vectors.Compare(numbers[i], ids).MaxBy(p => p.Similarity);
                Assert.AreEqual(i, best.Item);
                Assert.AreEqual(1, best.Similarity, 0.01);
            }
        }

        using (var file = new VectorFile.Writer(w.App, index))
        {
            for (var i = 0; i < 1000; i++) Save(index, i, file.Add(numbers[i]));
            Check(1000);
            // A changed picture gets a new record.
            for (var i = 0; i < 600; i++) Save(index, i, file.Add(numbers[i]));
            for (var i = 1000; i < 1200; i++) Save(index, i, file.Add(numbers[i]));
            Check(1200);
        }

        // Half a record at the end, as after a crash, and a record that a power cut left empty.
        var path = Path.Combine(w.App.Root, "vectors-1.bin");
        using (var broken = File.OpenWrite(path))
        {
            broken.Position = VectorFile.Header + 1799L * VectorFile.Record;
            broken.Write(new byte[VectorFile.Record + 100]);
        }
        index.Write(db => db.Run("INSERT INTO jobs (item_id, stage, content_version, stage_version, state) VALUES (1199, 'picture', 1, 1, 'done')"));
        using (var file = new VectorFile.Writer(w.App, index))
        {
            Assert.AreEqual(0, index.Read(db => db.Number("SELECT count(*) FROM jobs")), "the picture must be looked at again");
            Save(index, 1199, file.Add(numbers[1199]));
            file.CloseGaps();
            Check(1200);
            Assert.AreEqual(VectorFile.Header + 1200L * VectorFile.Record, new FileInfo(Directory.GetFiles(w.App.Root, "vectors-*.bin").Single()).Length);
        }

        // A lost end means that every picture is looked at again.
        using (var broken = File.OpenWrite(Path.Combine(w.App.Root, "vectors-2.bin"))) broken.SetLength(5000);
        using (var file = new VectorFile.Writer(w.App, index)) Assert.AreEqual(0, index.Read(db => db.Number("SELECT count(*) FROM vectors")));
    }

    [TestMethod]
    public void AHundredThousandItemsAreSearchedFast()
    {
        using var w = new Workspace();
        w.Folders.Add([w.Folder("pics")]);
        w.Library.Write(db => db.Run("""
            WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000)
            INSERT INTO items (source_id, path, name, volume_id, size_bytes, modified_utc, kind, date, date_source)
            SELECT 1, 'C:\pics\' || i || '.jpg', 'IMG_' || i || '.jpg', 'X', i, i, CASE i % 4 WHEN 0 THEN 'screenshot' ELSE 'photo' END,
              strftime('%Y-%m-%dT%H:%M:%S', 1500000000 + i * 2500, 'unixepoch'), 'taken' FROM n
            """));
        // Every third item has text: 24 words out of 3,000, some of them much more common than others.
        var random = new Random(5);
        string Word() => $"w{(int)(3000 * Math.Pow(random.NextDouble(), 3)):0000}";
        var file = Path.Combine(w.App.Root, "vectors-1.bin");
        using (var index = IndexDb.OpenToWrite(w.App))
        {
            index.Write(db =>
            {
                using var add = db.Command("INSERT INTO documents (item_id, text, name, folder) VALUES ($1, $2, $3, 'Camera roll')", 0L, "", "");
                for (long i = 1; i <= 100_000; i++)
                {
                    (add.Parameters[0].Value, add.Parameters[2].Value) = (i, $"IMG_{i}");
                    add.Parameters[1].Value = i % 3 > 0 ? "" : string.Join('\n', Enumerable.Range(0, 4).Select(_ => string.Join(' ', Enumerable.Range(0, 6).Select(_ => Word()))));
                    add.ExecuteNonQuery();
                }
                db.Run("WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000) INSERT INTO vectors SELECT i, i - 1 FROM n");
            });
            using var vectors = new VectorFile.Writer(w.App, index);
        }
        using (var index = IndexDb.OpenToWrite(w.App))
        {
            // The check at the start found no file and forgot the places. Write both again, in one go.
            index.Write(db => db.Run("WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000) INSERT INTO vectors SELECT i, i - 1 FROM n"));
            using var to = new FileStream(file, FileMode.Append);
            var some = Enumerable.Range(0, 64).Select(_ => VectorFile.Pack(RandomNumbers(random))).ToArray();
            for (var i = 0; i < 100_000; i++) to.Write(some[i % 64]);
        }

        using var search = new SearchEngine(w.App, w.Library, w.Items, new Today());
        var report = new List<string>();
        double Best(string name, Action work)
        {
            var ms = Enumerable.Range(0, 4).Select(_ => { var t = Stopwatch.StartNew(); work(); return t.Elapsed.TotalMilliseconds; }).Min();
            report.Add($"{name} {ms:F0} ms");
            return ms;
        }
        var worst = 0.0;
        foreach (var text in new[] { "w", "w0", "w0000", "w0000 w0001", "w2990", "img", "2999", "camera", "w0002 last year", "screenshots" })
            worst = Math.Max(worst, Best($"'{text}'", () => Run(search, text)));
        var pictures = new PictureVectors();
        var loading = Stopwatch.StartNew();
        pictures.Update(w.App, search.Index!);
        report.Add($"loading 100,000 vectors {loading.ElapsedMilliseconds} ms");
        var ids = w.Items.Ids(Workspace.All, 0, 100_000);
        var asked = RandomNumbers(random);
        worst = Math.Max(worst, Best("every picture", () => pictures.Compare(asked, ids)));
        worst = Math.Max(worst, Best("every id", () => w.Items.Ids(Workspace.All, 0, 100_000)));
        Console.WriteLine(string.Join(", ", report));
        // The budget for the first answer is 100 ms on a slower PC than this. Tests also run next to others.
        Assert.IsLessThan(200, worst);
    }
}
