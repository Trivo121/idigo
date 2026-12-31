using System.Collections.Concurrent;
using Idigo.Contract;

namespace Idigo.Library.Scanning;

/// <summary>
/// Keeps the library up to date in the background: scans each chosen folder at start and when asked,
/// listens to Windows for changes, and notices drives that come and go.
/// </summary>
public sealed class FolderWatch(Database library, Folders folders, Scanner scanner) : IDisposable
{
    /// <summary>Changes come in bursts, and before a file is fully written. Wait for this much quiet.</summary>
    static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1), LongestWait = TimeSpan.FromSeconds(4), DriveCheck = TimeSpan.FromSeconds(5);
    const int TooMany = 2000;

    sealed class Watched(Source source) : IDisposable
    {
        public Source Source = source;
        public FileSystemWatcher? Watcher;
        public bool Available = true;
        public volatile bool NeedsScan = true;
        public readonly ConcurrentDictionary<string, bool> Paths = new(StringComparer.OrdinalIgnoreCase);
        public long FirstChange, LastChange;

        public void Dispose() => Watcher?.Dispose();
    }

    readonly ConcurrentDictionary<long, Watched> watched = new();
    readonly AutoResetEvent wake = new(false);
    readonly CancellationTokenSource stop = new();
    Thread? thread;
    volatile bool reload = true;
    long scanning;

    /// <summary>The list of folders, or something shown in it, changed.</summary>
    public Action FoldersChanged = () => { };

    public bool Scanning => Interlocked.Read(ref scanning) != 0 || reload || watched.Values.Any(w => w is { NeedsScan: true, Source.Enabled: true, Available: true });

    public FolderStatus StatusOf(Source source) =>
        Interlocked.Read(ref scanning) == source.Id ? FolderStatus.Scanning
        : !watched.TryGetValue(source.Id, out var w) || w.NeedsScan && w.Available ? FolderStatus.Scanning
        : w.Available ? FolderStatus.Ok : FolderStatus.Unavailable;

    public void Start()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "folders", Priority = ThreadPriority.BelowNormal };
        thread.Start();
    }

    /// <summary>The user added, removed or changed a folder.</summary>
    public void Reload()
    {
        reload = true;
        wake.Set();
    }

    void Run()
    {
        var nextDriveCheck = DateTime.UtcNow + DriveCheck;
        try
        {
            scanner.ForgetGone();
        }
        catch (Exception e)
        {
            Log.Error("forgetting old items", e);
        }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (reload) LoadFolders();
                if (DateTime.UtcNow >= nextDriveCheck)
                {
                    CheckDrives();
                    nextDriveCheck = DateTime.UtcNow + DriveCheck;
                }
                foreach (var w in watched.Values.Where(w => w.Source.Enabled && !reload).OrderBy(w => w.Source.Id))
                {
                    if (w.NeedsScan) ScanAll(w);
                    else if (!w.Paths.IsEmpty && IsQuiet(w)) LookAtChanges(w);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A drive pulled out at the wrong moment, for example. The next round tries again.
                Log.Error("scanning", e);
                stop.Token.WaitHandle.WaitOne(1000);
            }
            WaitHandle.WaitAny([wake, stop.Token.WaitHandle], 250);
        }
    }

    void LoadFolders()
    {
        reload = false;
        var sources = folders.Sources().Where(s => !s.Removed).ToDictionary(s => s.Id);
        foreach (var gone in watched.Keys.Where(id => !sources.ContainsKey(id)).ToList())
            if (watched.TryRemove(gone, out var w)) w.Dispose();
        foreach (var source in sources.Values)
        {
            var w = watched.GetOrAdd(source.Id, _ => new Watched(source));
            w.Source = source;
            // A new folder inside or around this one, or a new exclusion, changes what belongs to it.
            w.NeedsScan = true;
        }
    }

    void ScanAll(Watched w)
    {
        Interlocked.Exchange(ref scanning, w.Source.Id);
        FoldersChanged();
        try
        {
            w.NeedsScan = false;
            w.Paths.Clear();
            // Listening starts first, so that nothing that changes during the scan is missed.
            Listen(w);
            var here = scanner.Scan(w.Source, stop.Token);
            if (!here && FindMovedDrive(w.Source) is { } moved)
            {
                w.Source = moved;
                w.NeedsScan = true;
                return;
            }
            w.Available = here;
        }
        catch
        {
            w.NeedsScan = true;
            throw;
        }
        finally
        {
            Interlocked.Exchange(ref scanning, 0);
            FoldersChanged();
        }
    }

    void Listen(Watched w)
    {
        w.Watcher?.Dispose();
        w.Watcher = null;
        if (!Directory.Exists(w.Source.Path)) return;
        var watcher = new FileSystemWatcher(w.Source.Path)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
        };
        void Note(string path)
        {
            // Every change in a file also "changes" its folder. Only new, renamed and deleted folders matter.
            w.LastChange = Environment.TickCount64;
            if (w.Paths.IsEmpty) w.FirstChange = w.LastChange;
            if (w.Paths.Count >= TooMany) w.NeedsScan = true;
            else w.Paths[path] = true;
            wake.Set();
        }
        watcher.Created += (_, e) => Note(e.FullPath);
        watcher.Deleted += (_, e) => Note(e.FullPath);
        watcher.Changed += (_, e) => { if (MediaFiles.Supports(e.FullPath)) Note(e.FullPath); };
        watcher.Renamed += (_, e) => { Note(e.OldFullPath); Note(e.FullPath); };
        // Too many changes at once, or the drive is gone. Compare everything.
        watcher.Error += (_, _) => { w.NeedsScan = true; wake.Set(); };
        watcher.EnableRaisingEvents = true;
        w.Watcher = watcher;
    }

    static bool IsQuiet(Watched w) =>
        Environment.TickCount64 - w.LastChange >= Quiet.TotalMilliseconds || Environment.TickCount64 - w.FirstChange >= LongestWait.TotalMilliseconds;

    void LookAtChanges(Watched w)
    {
        var paths = w.Paths.Keys.ToList();
        foreach (var p in paths) w.Paths.TryRemove(p, out _);
        var before = library.Read(db => db.Number("SELECT count(*) FROM items WHERE hidden = 0"));
        try
        {
            scanner.Look(w.Source, paths, stop.Token);
        }
        catch
        {
            // These changes are off the list already. Compare everything, so that none is lost.
            w.NeedsScan = true;
            throw;
        }
        if (library.Read(db => db.Number("SELECT count(*) FROM items WHERE hidden = 0")) != before) FoldersChanged();
    }

    // ------------------------------------------------------------ drives

    void CheckDrives()
    {
        foreach (var w in watched.Values.Where(w => w.Source.Enabled))
            if (scanner.IsHere(w.Source) != w.Available || !w.Available && FindMovedDrive(w.Source, onlyCheck: true) is not null) w.NeedsScan = true;
    }

    /// <summary>Windows may give a drive another letter each time. Follow it, and keep everything.</summary>
    Source? FindMovedDrive(Source source, bool onlyCheck = false)
    {
        if (!OperatingSystem.IsWindows() || Path.GetPathRoot(source.Path) is not { Length: 3 } root) return null;
        foreach (var letter in Directory.GetLogicalDrives().Where(d => !FolderPath.Same(d, root)))
        {
            var place = letter + source.Path[root.Length..];
            if (Volume.Of(letter).Id != source.VolumeId || !Directory.Exists(place)) continue;
            if (onlyCheck) return source;
            library.Write(db =>
            {
                db.Run("UPDATE sources SET path = $1 WHERE id = $2", place, source.Id);
                db.Run("UPDATE excluded_folders SET path = $1 || substr(path, 4) WHERE source_id = $2", letter, source.Id);
                db.Run("UPDATE items SET path = $1 || substr(path, 4) WHERE source_id = $2", letter, source.Id);
                db.Run("UPDATE trash SET original_path = $1 || substr(original_path, 4), held_path = $1 || substr(held_path, 4) WHERE state = 'held' AND item_id IN (SELECT id FROM items WHERE source_id = $2)", letter, source.Id);
            });
            return folders.Sources().Find(s => s.Id == source.Id);
        }
        return null;
    }

    public void Dispose()
    {
        stop.Cancel();
        thread?.Join(3000);
        foreach (var w in watched.Values) w.Dispose();
    }
}
