using System.Diagnostics;
using Idigo.Contract;
using Idigo.Library;
using Idigo.Library.Scanning;
using Idigo.Vision;

namespace Idigo.Index;

/// <summary>
/// Reads all pictures, one after the other, in a process of its own: a damaged file or a lack of memory
/// can end this process, but not the app. Only this class writes index.db, the thumbnails and the vectors.
/// </summary>
public sealed class Indexer : IDisposable
{
    /// <summary>Pictures in a row before some text is read, so that both kinds of search work within minutes.</summary>
    const int PicturesInARow = 200;
    static readonly TimeSpan TextInARow = TimeSpan.FromSeconds(20);
    /// <summary>Text needs detail, but a 48-megapixel photo has far more than enough of it.</summary>
    const int TextNeeds = 1600;

    readonly AppFolder app;
    readonly Database index, reading;
    readonly VectorFile.Writer vectors;
    readonly string textModels;
    readonly Action<Report> report;
    readonly AutoResetEvent news = new(false);
    volatile Orders orders = new();
    volatile bool stopping;

    PictureModel? pictureModel;
    OcrReader? reader;
    (int Threads, bool Careful) opened;
    long seenLibrary = -1;
    int seenRetry;
    double pictureMs, textMs;
    Report? sent;
    long sentAt;

    public Indexer(AppFolder app, string textModels, Action<Report> report)
    {
        (this.app, this.textModels, this.report) = (app, textModels, report);
        index = IndexDb.OpenToWrite(app);
        reading = Database.OpenToRead(app.IndexDb, attach: app.LibraryDb);
        vectors = new VectorFile.Writer(app, index);
    }

    public void Obey(Orders next)
    {
        orders = next;
        news.Set();
    }

    public void Stop()
    {
        stopping = true;
        news.Set();
    }

    public void Run()
    {
        CleanUp();
        while (!stopping)
        {
            var now = orders;
            if (now.Library != seenLibrary) CompareWithLibrary(now.Library);
            if (now.Retry != seenRetry) TryAgain(now.Retry);
            if (now.Paused)
            {
                CloseModels();
                news.WaitOne();
                continue;
            }
            var worked = Pictures();
            worked |= Text(worked ? TextInARow : TimeSpan.MaxValue);
            if (worked || stopping || orders != now) continue;

            Tell(working: false);
            if (now.SecondLook && Text2()) continue;
            CloseModels();
            news.WaitOne(reading.Read(Jobs.UntilNextTry));
        }
    }

    /// <summary>True when there is something more important than the present group of pictures.</summary>
    bool Interrupted(Orders since) => stopping || (orders != since && (orders.Paused || orders.Urgent.Length > 0 || orders.Library != seenLibrary || orders.Retry != seenRetry));

    // ------------------------------------------------------------ housekeeping

    void CleanUp()
    {
        index.Write(db =>
        {
            foreach (var (id, stage) in Jobs.Interrupted(db))
            {
                Log.Write($"Item {id} was open in stage {Json.NameOf(stage)} when the indexer ended.");
                if (!Jobs.Failed(db, id, stage, "The app stopped while reading this file.") && stage == Stage.Read) GiveUp(db, id);
            }
            // Pictures that needed an add-on, if Windows has it now.
            if (SystemPictures.CanReadHeic)
                db.Run("DELETE FROM jobs WHERE item_id IN (SELECT item_id FROM facts WHERE status = 'needsExtension')");
        });
        vectors.CloseGaps();
    }

    /// <summary>Names and folders can be found at once, before any picture is read. Items that no longer exist are forgotten.</summary>
    void CompareWithLibrary(long version)
    {
        const string folder = "s.name || substr(i.path, length(s.path) + 1, length(i.path) - length(i.name) - length(s.path))";
        var changed = reading.Read(db => db.All($"""
            SELECT i.id, i.name, {folder} FROM lib.items i JOIN lib.sources s ON s.id = i.source_id LEFT JOIN documents d ON d.item_id = i.id
            WHERE i.hidden = 0 AND (d.item_id IS NULL OR d.name <> i.name OR d.folder <> {folder})
            """, r => (Id: r.GetInt64(0), Name: r.GetString(1), Folder: r.GetString(2))));
        foreach (var part in changed.Chunk(1000))
        {
            if (stopping) return;
            index.Write(db =>
            {
                foreach (var (id, name, place) in part)
                    db.Run("INSERT INTO documents (item_id, text, name, folder) VALUES ($1, '', $2, $3) ON CONFLICT DO UPDATE SET name = $2, folder = $3", id, name, place);
            });
        }

        var gone = reading.Read(db => db.All("SELECT item_id FROM documents WHERE item_id NOT IN (SELECT id FROM lib.items)", r => r.GetInt64(0)));
        foreach (var part in gone.Chunk(1000))
        {
            index.Write(db =>
            {
                foreach (var table in (string[])["documents", "text_lines", "jobs", "facts", "vectors"])
                    db.Run($"DELETE FROM {table} WHERE item_id IN (SELECT value FROM json_each($1))", Sql.Ids(part));
            });
            foreach (var id in part) app.Delete(app.ThumbnailOf(id));
        }
        seenLibrary = version;
    }

    void TryAgain(int count)
    {
        index.Write(db => db.Run("DELETE FROM jobs WHERE item_id IN (SELECT item_id FROM jobs WHERE state IN ('skipped', 'failed'))"));
        seenRetry = count;
    }

    // ------------------------------------------------------------ thumbnails and pictures

    bool Pictures()
    {
        var now = orders;
        var todo = now.Urgent.Length == 0 ? [] : reading.Read(db => Jobs.Next(db, Stage.Read, 100, now.Urgent));
        if (todo.Count == 0) todo = reading.Read(db => Jobs.Next(db, Stage.Read, PicturesInARow));
        var unread = todo.Select(j => j.Id).ToHashSet();
        var withModel = now.Pictures && todo.Count + reading.Read(db => Jobs.Next(db, Stage.Picture, 1)).Count > 0 && CanOpen(Model);
        if (withModel && todo.Count < PicturesInARow) todo.AddRange(reading.Read(db => Jobs.Next(db, Stage.Picture, PicturesInARow - todo.Count)));
        if (todo.Count == 0) return false;

        Tell(working: true);
        foreach (var job in todo)
        {
            // Urgent thumbnails are only urgent once.
            if (Interrupted(now)) break;
            Timed(ref pictureMs, () => Look(job, unread.Contains(job.Id), withModel));
            Tell(working: true);
        }
        return true;
    }

    void Look(Job job, bool first, bool withModel)
    {
        withModel &= job.Kind != ItemKind.Video;
        Stage[] stages = (first, withModel) switch { (true, true) => [Stage.Read, Stage.Picture], (true, false) => [Stage.Read], _ => [Stage.Picture] };
        Attempt(job, stages, () =>
        {
            using var file = OpenFile(job);
            var hash = first ? PartialHash.Of(file) : null;
            file.Position = 0;
            var facts = first ? Metadata.Read(file, job.Kind == ItemKind.Video) : Metadata.None;
            file.Position = 0;

            Pixels? pixels;
            var (width, height, status) = (facts.Width, facts.Height, ItemStatus.Ok);
            try
            {
                (pixels, width, height) = Decode(job, file, PictureModel.Needs, facts);
            }
            catch (NeedsExtensionException)
            {
                (pixels, status) = (null, ItemStatus.NeedsExtension);
            }

            string? colour = null;
            if (first && pixels is not null)
            {
                var small = PictureFile.Thumbnail(pixels);
                colour = PictureFile.MainColour(small);
                SaveThumbnail(job.Id, small);
            }
            var slot = withModel && pixels is not null ? vectors.Add(Model().Look(pixels)) : (long?)null;

            index.Write(db =>
            {
                if (first)
                {
                    db.Run("""
                        INSERT OR REPLACE INTO facts (item_id, content_version, status, date_taken, width, height, duration_ms, camera, colour, partial_hash, has_thumbnail, latitude, longitude)
                        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13)
                        """, job.Id, job.Content, Json.NameOf(status), facts.DateTaken, width, height, facts.DurationMs, facts.Camera, colour, hash, pixels is null ? 0 : 1, facts.Place?.Latitude, facts.Place?.Longitude);
                    Jobs.Done(db, job, Stage.Read);
                }
                if (slot is not null)
                {
                    db.Run("INSERT OR REPLACE INTO vectors VALUES ($1, $2)", job.Id, slot);
                    Jobs.Done(db, job, Stage.Picture);
                }
                // Nothing to look at or to read: videos, and files that Windows cannot open yet.
                if (pixels is null || job.Kind == ItemKind.Video) NothingMore(db, job);
            });
        });
    }

    static void NothingMore(Microsoft.Data.Sqlite.SqliteConnection db, Job job)
    {
        foreach (var stage in (Stage[])[Stage.Picture, Stage.Text, Stage.Text2]) Jobs.Done(db, job, stage);
    }

    /// <summary>A file that cannot be read at all. The user sees it as damaged, and finds it by its name.</summary>
    void GiveUp(Microsoft.Data.Sqlite.SqliteConnection db, long id)
    {
        var job = reading.Read(c => c.First("SELECT id, path, kind, content_version FROM lib.items WHERE id = $1", r => new Job(r.GetInt64(0), r.GetString(1), Json.Parse<ItemKind>(r.GetString(2)), r.GetInt32(3)), id));
        if (job is null) return;
        db.Run("INSERT OR REPLACE INTO facts (item_id, content_version, status) VALUES ($1, $2, 'unreadable')", id, job.Content);
        NothingMore(db, job);
    }

    static (Pixels? Pixels, int Width, int Height) Decode(Job job, FileStream file, int shortest, Metadata facts)
    {
        if (job.Kind == ItemKind.Video) return (SystemPictures.VideoPreview(job.Path), facts.Width, facts.Height);
        return MediaFiles.IsHeic(job.Path) ? SystemPictures.ReadHeic(file, shortest) : PictureFile.Read(file, shortest);
    }

    static FileStream OpenFile(Job job)
    {
        // Asked again right before opening, because reading a file that is only online would download it.
        if (FileState.Of(job.Path) is not { OnlineOnly: false }) throw new FileNotFoundException();
        return PartialHash.OpenShared(job.Path);
    }

    void SaveThumbnail(long id, Pixels small)
    {
        var path = app.ThumbnailOf(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var file = File.Create(path + ".new")) PictureFile.SaveWebp(small, file);
        app.Replace(path + ".new", path);
    }

    // ------------------------------------------------------------ text

    bool Text(TimeSpan most)
    {
        var now = orders;
        var clock = Stopwatch.StartNew();
        var worked = false;
        while (clock.Elapsed < most)
        {
            var todo = reading.Read(db => Jobs.Next(db, Stage.Text, 50));
            if (todo.Count == 0 || !CanOpen(() => Reader(careful: false))) break;
            foreach (var job in todo)
            {
                if (Interrupted(now) || clock.Elapsed >= most) return worked;
                Timed(ref textMs, () => Read(job, careful: false));
                worked = true;
                Tell(working: true);
            }
        }
        return worked;
    }

    bool Text2()
    {
        var todo = reading.Read(db => Jobs.Next(db, Stage.Text2, 10));
        if (todo.Count == 0 || !CanOpen(() => Reader(careful: true))) return false;
        foreach (var job in todo)
        {
            // The user is back, or there is something new.
            if (stopping || orders.Paused || !orders.SecondLook || orders.Library != seenLibrary) return true;
            var ignored = 0.0;
            Timed(ref ignored, () => Read(job, careful: true));
        }
        return true;
    }

    void Read(Job job, bool careful) => Attempt(job, [careful ? Stage.Text2 : Stage.Text], () =>
    {
        using var file = OpenFile(job);
        var lines = Reader(careful).Read(Decode(job, file, TextNeeds, Metadata.None).Pixels!);
        index.Write(db =>
        {
            Jobs.Done(db, job, careful ? Stage.Text2 : Stage.Text);
            if (!careful && !OcrReader.IsDifficult(lines)) Jobs.Done(db, job, Stage.Text2);
            // The second reading replaces the first only if it found more, and is surer of it.
            var before = careful ? db.First("SELECT sum(length(text) * confidence) FROM text_lines WHERE item_id = $1", r => r.IsDBNull(0) ? 0 : r.GetDouble(0), job.Id) : 0;
            if (careful && lines.Sum(l => l.Text.Length * l.Confidence) <= before) return;
            db.Run("DELETE FROM text_lines WHERE item_id = $1", job.Id);
            for (var n = 0; n < lines.Count; n++)
            {
                var l = lines[n];
                db.Run("INSERT INTO text_lines VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)", job.Id, n, l.Text, l.X, l.Y, l.Width, l.Height, l.Tilt, l.Confidence);
            }
            db.Run("UPDATE documents SET text = $1 WHERE item_id = $2 AND text <> $1", string.Join('\n', lines.Select(l => l.Text)), job.Id);
        });
    });

    // ------------------------------------------------------------ one file

    void Attempt(Job job, Stage[] stages, Action work)
    {
        index.Write(db => { foreach (var stage in stages) Jobs.Start(db, job, stage); });
        try
        {
            work();
        }
        catch (Exception e)
        {
            var (message, later) = Explain(e);
            Log.Error($"stage {string.Join('+', stages)} of item {job.Id}", e);
            index.Write(db =>
            {
                foreach (var stage in stages)
                {
                    if (later) Jobs.Later(db, job.Id, stage, 30);
                    else if (!Jobs.Failed(db, job.Id, stage, message) && stage == Stage.Read) GiveUp(db, job.Id);
                }
            });
            // No room for thumbnails or the index. The engine notices too, and says so to the user.
            if (IsDiskFull(e)) news.WaitOne(TimeSpan.FromSeconds(30));
        }
    }

    static bool IsDiskFull(Exception e) => e is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 13 } || (e is IOException && (e.HResult & 0xFFFF) is 112 or 39);

    static (string Message, bool Later) Explain(Exception e) => e switch
    {
        DamagedPictureException => (e.Message, false),
        // Moved, deleted, unplugged or online only. The library will say so in a moment.
        FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => ("The file could not be found.", true),
        _ when IsDiskFull(e) => ("There is no space left on the drive with the app’s data.", true),
        UnauthorizedAccessException => ("Windows does not allow the app to open this file.", false),
        IOException => ("Another app is using this file, or the drive could not be read.", false),
        OutOfMemoryException => ("This picture is too large for the free memory.", false),
        _ => ("This file could not be read.", false),
    };

    void Timed(ref double average, Action work)
    {
        var clock = Stopwatch.StartNew();
        work();
        var ms = clock.Elapsed.TotalMilliseconds;
        var rest = orders.Rest;
        average = average == 0 ? ms * (1 + rest) : average * 0.97 + ms * (1 + rest) * 0.03;
        if (rest > 0) Thread.Sleep((int)Math.Min(ms * rest, 5000));
    }

    // ------------------------------------------------------------ models

    /// <summary>Checked before any picture is opened. A damaged model must not make good pictures look damaged.</summary>
    static bool CanOpen(Func<object> model)
    {
        try
        {
            model();
            return true;
        }
        catch (Exception e)
        {
            Log.Error("opening a model", e);
            return false;
        }
    }

    PictureModel Model()
    {
        var threads = orders.Threads;
        if (pictureModel is null || opened.Threads != threads)
        {
            CloseModels();
            Pixels.Threads.MaxDegreeOfParallelism = threads;
            pictureModel = new PictureModel(Path.Combine(app.Models, SearchModels.PictureFileName), threads);
            opened = (threads, false);
        }
        return pictureModel;
    }

    OcrReader Reader(bool careful)
    {
        var wanted = (orders.Threads, careful);
        if (reader is null || opened != wanted)
        {
            CloseModels();
            Pixels.Threads.MaxDegreeOfParallelism = wanted.Threads;
            reader = new OcrReader(textModels, careful, wanted.Threads);
            opened = wanted;
        }
        return reader;
    }

    /// <summary>Only one model is in memory at a time.</summary>
    void CloseModels()
    {
        if (pictureModel is null && reader is null) return;
        pictureModel?.Dispose();
        reader?.Dispose();
        (pictureModel, reader) = (null, null);
        // .NET cleans up when it needs memory. A program that has nothing to do would keep all of it.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    void Tell(bool working)
    {
        var next = new Report(working, seenLibrary, Math.Round(pictureMs, 1), Math.Round(textMs, 1));
        // Often enough to move a progress bar.
        if (sent is not null && next.Working == sent.Working && next.Library == sent.Library && (!working || Environment.TickCount64 - sentAt < 1000)) return;
        (sent, sentAt) = (next, Environment.TickCount64);
        report(next);
    }

    /// <summary>When the app closes or the user asks for a reset, the file being read has done nothing wrong.</summary>
    public void ForgetStarted() => index.Write(db => db.Run("DELETE FROM jobs WHERE state = 'started'"));

    public void Dispose()
    {
        CloseModels();
        vectors.Dispose();
        reading.Dispose();
        index.Dispose();
        news.Dispose();
    }
}
