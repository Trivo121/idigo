using System.Diagnostics;
using System.Text.Json;
using Idigo.Contract;
using Idigo.Index;
using Idigo.Library;
using Idigo.Search;

namespace Idigo.Engine.Indexing;

/// <summary>
/// Starts and watches the indexer process, tells it what to do, copies what it learned into
/// library.db, and works out the progress for the page.
/// </summary>
sealed class IndexerControl : IDisposable
{
    /// <summary>One bad file can end the indexer three times before it is skipped. This leaves room for a few.</summary>
    const int MostCrashes = 12;
    static readonly TimeSpan CrashWindow = TimeSpan.FromMinutes(10);

    readonly AppFolder app;
    readonly Database library;
    readonly SearchEngine search;
    readonly Func<Settings> settings;
    readonly Func<bool> hasModel, scanning;
    readonly Action factsCopied, statusChanged;
    readonly Lock control = new();
    readonly AutoResetEvent wake = new(false);
    readonly List<DateTime> crashes = [];
    readonly Thread thread;

    Process? process;
    bool enabled, pausedByUser;
    volatile bool closing;
    volatile bool givenUp;
    volatile Report? report;
    long libraryVersion = 1;
    long[] urgent = [];
    int retry;
    string? sentOrders;
    long factsSeen;
    volatile bool factsAgain;
    Jobs.Counts counts = new(0, 0, 0, 0, 0);
    bool countAgain = true;
    long nextCount, nextFacts;

    public IndexerControl(AppFolder app, Database library, SearchEngine search, Func<Settings> settings, Func<bool> hasModel, Func<bool> scanning, Action factsCopied, Action statusChanged)
    {
        (this.app, this.library, this.search, this.settings, this.hasModel, this.scanning) = (app, library, search, settings, hasModel, scanning);
        (this.factsCopied, this.statusChanged) = (factsCopied, statusChanged);
        thread = new Thread(Run) { IsBackground = true, Name = "indexing" };
    }

    public IndexStatus Status { get; private set; } = new(IndexState.Scanning, null, 0, 0, 0, 0, null);

    public void Start(bool enabled)
    {
        this.enabled = enabled;
        thread.Start();
    }

    /// <summary>Setup is done, so the work can begin.</summary>
    public void Enable()
    {
        enabled = true;
        wake.Set();
    }

    /// <summary>Back to Setup. The next <see cref="Reset"/> does not start the indexer again.</summary>
    public void Disable()
    {
        lock (control) enabled = false;
    }

    public void LibraryChanged()
    {
        Interlocked.Increment(ref libraryVersion);
        (countAgain, factsAgain) = (true, true);
    }

    /// <summary>The settings or the model changed.</summary>
    public void Reconsider() => wake.Set();

    public IndexStatus SetPaused(bool paused)
    {
        lock (control)
        {
            // After too many crashes, any press of the button means "try again".
            pausedByUser = paused && !givenUp;
            givenUp = false;
            crashes.Clear();
            Round();
            return Status;
        }
    }

    public void NeedThumbnails(long[] ids)
    {
        if (ids.Length == 0 || urgent.AsSpan().SequenceEqual(ids)) return;
        urgent = ids;
        wake.Set();
    }

    public void RetrySkipped()
    {
        retry++;
        wake.Set();
    }

    /// <summary>Deletes everything that can be made again, and starts from the beginning.</summary>
    public void Reset()
    {
        lock (control)
        {
            StopProcess();
            search.Close();
            IndexDb.Delete(app);
            library.Write(db => db.Run("UPDATE items SET thumb_version = 0, status = CASE status WHEN 'missing' THEN status WHEN 'cloud' THEN status ELSE 'ok' END"));
            (factsSeen, report, counts, countAgain) = (0, null, counts with { TextWaiting = counts.Total, PictureWaiting = counts.Total, PictureReady = 0, Skipped = 0 }, true);
            Round();
        }
        factsCopied();
    }

    // ------------------------------------------------------------ the background thread

    void Run()
    {
        while (!closing)
        {
            try
            {
                lock (control) if (!closing) Round();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Log.Error("watching the indexer", e);
            }
            wake.WaitOne(urgent.Length > 0 ? 300 : 1000);
        }
    }

    void Round()
    {
        var pc = Pc.Now(app);
        var (reason, orders) = IndexingRules.Decide(pc, settings(), pausedByUser, hasModel() && settings().PictureSearch, Environment.ProcessorCount);
        orders = orders with { Library = Interlocked.Read(ref libraryVersion), Urgent = urgent, Retry = retry };
        if (enabled) KeepRunning();
        Send(orders);

        var now = Environment.TickCount64;
        if (now >= nextFacts)
        {
            var copied = CopyFacts();
            // Each time the page loads what is on screen again, so not too often. Unless the user is waiting for thumbnails.
            nextFacts = Environment.TickCount64 + (urgent.Length > 0 ? 300 : 2000);
            if (copied > 0) factsCopied();
            urgent = [];
        }
        // The last count must be right before the page says that everything is done.
        if (now >= nextCount && (countAgain || report is { Working: true }) || countAgain && report is { Working: false })
        {
            var clock = Stopwatch.StartNew();
            Count();
            // With 100,000 items, counting takes a while on a slow PC. It must not use more than a twentieth of the time.
            nextCount = Environment.TickCount64 + Math.Max(1000, clock.ElapsedMilliseconds * 20);
        }
        var next = StatusNow(reason, orders);
        if (next == Status) return;
        Status = next;
        statusChanged();
    }

    IndexStatus StatusNow(PausedBy? reason, Orders orders)
    {
        var c = counts;
        // Done means: the indexer has seen the present library and found nothing to do.
        var working = report is not { } r || r.Working || r.Library < orders.Library;
        var state =
            givenUp ? IndexState.Stopped
            : reason is not null && c.Total > 0 && (working || c.TextWaiting > 0) ? IndexState.Paused
            : scanning() ? IndexState.Scanning
            : c.Total > 0 && working && enabled ? IndexState.Working
            : IndexState.Done;
        var pictures = orders.Pictures;
        int? minutes = null;
        if (state == IndexState.Working && report is { TextMs: > 0 } t && (!pictures || t.PictureMs > 0))
            minutes = Math.Max(1, (int)Math.Ceiling((c.TextWaiting * t.TextMs + (pictures ? c.PictureWaiting * t.PictureMs : 0)) / 60_000));
        return new IndexStatus(state, state == IndexState.Paused ? reason : null, c.Total, c.Total - c.TextWaiting, pictures ? c.PictureReady : 0, c.Skipped, minutes);
    }

    void Count()
    {
        countAgain = false;
        if (search.Index is { } index)
        {
            counts = index.Read(Jobs.Count);
            return;
        }
        var total = (int)library.Read(db => db.Number($"SELECT count(*) FROM items i WHERE {ItemQuery.Shown}"));
        counts = new Jobs.Counts(total, total, total, 0, 0);
        countAgain = enabled;
    }

    /// <summary>Dates, sizes and thumbnails that the indexer found. Only the engine writes to library.db.</summary>
    int CopyFacts()
    {
        if (search.Index is not { } index) return 0;
        // After a start or a scan everything is looked at, but only what differs is copied: an item may have been
        // on an unplugged drive when its facts arrived.
        if (factsAgain) (factsAgain, factsSeen) = (false, 0);
        var facts = index.Read(db => db.All("""
            SELECT f.seq, f.item_id, f.content_version, f.status, f.date_taken, f.width, f.height, f.duration_ms, f.camera, f.colour, f.partial_hash, f.has_thumbnail, f.latitude, f.longitude
            FROM facts f JOIN lib.items i ON i.id = f.item_id
            WHERE f.seq > $1 AND i.content_version = f.content_version AND i.status NOT IN ('missing', 'cloud')
              AND (i.status <> f.status OR i.thumb_version <> f.content_version * f.has_thumbnail OR i.partial_hash IS NOT f.partial_hash
                OR i.latitude IS NOT f.latitude OR i.longitude IS NOT f.longitude)
            ORDER BY f.seq LIMIT 5000
            """, r =>
        {
            var row = new object?[14];
            for (var n = 0; n < row.Length; n++) row[n] = r.IsDBNull(n) ? null : r.GetValue(n);
            return row;
        }, factsSeen));
        if (facts.Count == 0) return 0;
        library.Write(db =>
        {
            foreach (var f in facts)
            {
                db.Run("""
                    UPDATE items SET status = $4, width = $6, height = $7, duration_ms = $8, camera = $9, colour = coalesce($10, colour), partial_hash = $11, thumb_version = $3 * $12, latitude = $13, longitude = $14,
                      date = CASE WHEN $5 IS NOT NULL THEN $5 WHEN date_source = 'taken' THEN strftime('%Y-%m-%dT%H:%M:%S', modified_utc / 1000, 'unixepoch', 'localtime') ELSE date END,
                      date_source = CASE WHEN $5 IS NOT NULL THEN 'taken' ELSE 'modified' END
                    WHERE id = $2 AND content_version = $3 AND status NOT IN ('missing', 'cloud')
                    """, f);
            }
        });
        factsSeen = (long)facts[^1][0]!;
        return facts.Count;
    }

    // ------------------------------------------------------------ the process

    void KeepRunning()
    {
        if (process is { HasExited: false } || givenUp) return;
        if (process is not null)
        {
            Log.Write($"The indexer ended with code {process.ExitCode}.");
            process.Dispose();
            process = null;
            if (Crashed()) return;
        }
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "idigo-engine.exe" : "idigo-engine"))
        {
            ArgumentList = { "--data", app.Root, "--indexer" },
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false), StandardOutputEncoding = new System.Text.UTF8Encoding(false),
        };
        try
        {
            process = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Error("starting the indexer", e);
            Crashed();
            return;
        }
        (sentOrders, report) = (null, null);
        var reading = process;
        new Thread(() => Listen(reading)) { IsBackground = true }.Start();
    }

    /// <summary>Notes a crash. True when there were too many, so that it stays off until the user tries again.</summary>
    bool Crashed()
    {
        crashes.RemoveAll(t => t < DateTime.UtcNow - CrashWindow);
        crashes.Add(DateTime.UtcNow);
        return givenUp = crashes.Count >= MostCrashes;
    }

    void Listen(Process from)
    {
        try
        {
            while (from.StandardOutput.ReadLine() is { } line)
            {
                var next = JsonSerializer.Deserialize<Report>(line, Json.Options)!;
                if (from != process) return;
                countAgain = true;
                report = next;
                if (!next.Working) wake.Set();
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException or JsonException)
        {
            // It ended. The next round starts it again.
        }
    }

    void Send(Orders orders)
    {
        if (process is null or { HasExited: true }) return;
        var line = JsonSerializer.Serialize(orders, Json.Options);
        if (line == sentOrders) return;
        try
        {
            process.StandardInput.WriteLine(line);
            process.StandardInput.Flush();
            sentOrders = line;
        }
        catch (IOException)
        {
            // It ended a moment ago.
        }
    }

    void StopProcess()
    {
        if (process is null) return;
        try
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(2500)) process.Kill();
            process.WaitForExit(500);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // It ended by itself.
        }
        process.Dispose();
        process = null;
    }

    public void Dispose()
    {
        closing = true;
        wake.Set();
        lock (control) StopProcess();
        thread.Join(500);
    }
}
