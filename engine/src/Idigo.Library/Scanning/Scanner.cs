using System.IO.Enumeration;
using Idigo.Contract;
using Microsoft.Data.Sqlite;

namespace Idigo.Library.Scanning;

/// <summary>
/// Compares a folder with library.db and brings the database up to date. Looks only at names, sizes,
/// dates and attributes, so nothing is opened or downloaded. See docs/BACKEND.md, section 4.
/// </summary>
/// <param name="files">The same lock that Idigo.Files holds while it moves a file.</param>
/// <param name="neverIn">Folders of Windows and of installed programs. They are full of icons.</param>
public sealed class Scanner(Database library, Lock files, IReadOnlyList<string> neverIn)
{
    const int Group = 500;
    public const int DaysToRemember = 30;

    /// <summary>Replaced in tests, which run where files have no such number.</summary>
    internal Func<string, string?> FileIdOf = FileIdentity.Of;
    internal Func<string, Volume> VolumeOf = Volume.Of;

    public Action<LibraryChange> Changed = _ => { };

    sealed record Known(long Id, string Path, long Size, long Modified, ItemStatus Status);

    readonly record struct Found(string Path, FileState State);

    public static IReadOnlyList<string> SystemFolders(AppFolder app) => [.. new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
        }.Select(Environment.GetFolderPath).Append(app.Root).Where(p => p.Length > 0)];

    /// <summary>The whole folder. False when it cannot be found right now.</summary>
    public bool Scan(Source source, CancellationToken stop)
    {
        if (!IsHere(source))
        {
            MarkUnavailable(source);
            return false;
        }
        Compare(source, KnownIn(source, null), Walk(source, source.Path), stop);
        if (!Directory.Exists(source.Path))
        {
            MarkUnavailable(source);
            return false;
        }
        library.Write(db => db.Run("UPDATE sources SET last_scan = $1 WHERE id = $2", DateTime.Now.ToString("s"), source.Id));
        return true;
    }

    /// <summary>Only these files and folders, because Windows said something changed there.</summary>
    public void Look(Source source, IReadOnlyCollection<string> paths, CancellationToken stop)
    {
        // A path inside another one in the list would be looked at twice.
        var places = paths.Where(p => FolderPath.Contains(source.Path, p) && !paths.Any(o => FolderPath.Contains(o, p))).ToList();
        var known = places.SelectMany(p => KnownIn(source, p)).ToList();
        var found = places.SelectMany(p => Directory.Exists(p) ? IsWanted(source, p, isFolder: true) ? Walk(source, p) : []
            : MediaFiles.Supports(p) && IsWanted(source, Path.GetDirectoryName(p)!, isFolder: true) && FileState.Of(p, skipHidden: true) is { } state ? [new Found(p, state)] : []);
        Compare(source, known, found, stop);
    }

    /// <summary>Forgets files that disappeared more than 30 days ago.</summary>
    public void ForgetGone() => library.Write(db =>
        db.Run("DELETE FROM items WHERE hidden = 2 AND gone_utc < $1", FileState.Milliseconds(DateTimeOffset.UtcNow.AddDays(-DaysToRemember))));

    // ------------------------------------------------------------ looking at the disk

    IEnumerable<Found> Walk(Source source, string start) => new FileSystemEnumerable<Found>(
        start,
        (ref FileSystemEntry e) => new Found(e.ToFullPath(), new FileState(e.Length, FileState.Milliseconds(e.LastWriteTimeUtc), FileState.Milliseconds(e.CreationTimeUtc), FileState.IsOnlineOnly(e.Attributes))),
        new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
    {
        ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && MediaFiles.Supports(e.FileName),
        ShouldRecursePredicate = (ref FileSystemEntry e) => IsWanted(source, e.ToFullPath(), isFolder: true) && !IsLink(ref e),
    };

    // A link to another folder could lead in circles. OneDrive folders carry the same mark but are real.
    static bool IsLink(ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) != 0 && e.ToFileSystemInfo().LinkTarget is not null;

    IReadOnlyList<Source> others = [];

    /// <summary>Whether a folder inside <paramref name="source"/> is looked at for this source.</summary>
    bool IsWanted(Source source, string path, bool isFolder)
    {
        bool Inside(string folder) => FolderPath.Same(folder, path) || FolderPath.Contains(folder, path);
        return !source.Excluded.Any(Inside)
            && !neverIn.Any(n => Inside(n) && !FolderPath.Contains(n, source.Path) && !FolderPath.Same(n, source.Path))
            // A file belongs to the closest chosen folder.
            && !others.Any(o => o.Id != source.Id && FolderPath.Contains(source.Path, o.Path) && Inside(o.Path))
            && !(isFolder && Path.GetFileName(path) == ".idigo-deleted");
    }

    /// <summary>Whether the folder can be read, and is on the drive it was on before.</summary>
    public bool IsHere(Source source)
    {
        if (!Directory.Exists(source.Path)) return false;
        var volume = VolumeOf(source.Path).Id;
        if (volume == source.VolumeId) return true;
        // Another drive has this letter now, or the same files were copied to a new drive.
        var sample = library.Read(db => db.All("SELECT path, size_bytes FROM items WHERE source_id = $1 AND hidden = 0 LIMIT 20", r => (Path: r.GetString(0), Size: r.GetInt64(1)), source.Id));
        if (sample.Count > 0 && !sample.Any(s => FileState.Of(s.Path)?.Size == s.Size)) return false;
        library.Write(db =>
        {
            db.Run("UPDATE sources SET volume_id = $1 WHERE id = $2", volume, source.Id);
            db.Run("UPDATE items SET volume_id = $1, file_id = NULL WHERE source_id = $2", volume, source.Id);
        });
        return true;
    }

    // ------------------------------------------------------------ comparing

    List<Known> KnownIn(Source source, string? place)
    {
        others = library.Read(db => db.All("SELECT id, path FROM sources WHERE removed = 0", r => new Source(r.GetInt64(0), r.GetString(1), "", true, false, "", null, [])));
        const string select = "SELECT id, path, size_bytes, modified_utc, status FROM items WHERE source_id = $1 AND hidden = 0";
        static Known Read(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), Json.Parse<ItemStatus>(r.GetString(4)));
        if (place is null) return library.Read(db => db.All(select, Read, source.Id));
        var prefix = FolderPath.Prefix(place);
        return library.Read(db => db.All($"{select} AND (path = $2 OR substr(path, 1, $3) = $4 COLLATE NOCASE)", Read, source.Id, place, prefix.Length, prefix));
    }

    void Compare(Source source, List<Known> known, IEnumerable<Found> found, CancellationToken stop)
    {
        var missing = known.ToDictionary(k => k.Path, StringComparer.OrdinalIgnoreCase);
        var volume = VolumeOf(source.Path);
        List<Found> fresh = [];
        List<(Known Old, Found New)> different = [];

        foreach (var file in found)
        {
            if (stop.IsCancellationRequested) return;
            if (!missing.Remove(file.Path, out var old)) fresh.Add(file);
            else if (old.Size != file.State.Size || old.Modified != file.State.ModifiedUtc || old.Path != file.Path || StatusNow(old, file.State) != old.Status) different.Add((old, file));
            if (fresh.Count == Group) AddFresh(source, volume, fresh);
            if (different.Count == Group) Update(different);
        }
        AddFresh(source, volume, fresh);
        Update(different);
        // An unplugged drive makes every file disappear at once. That is not the same as deleting them.
        if (!Directory.Exists(source.Path)) return;
        foreach (var part in missing.Values.Chunk(Group)) MarkGone(source, part);
    }

    static ItemStatus StatusNow(Known old, FileState now) => now.OnlineOnly ? ItemStatus.Cloud : old.Status is ItemStatus.Missing or ItemStatus.Cloud ? ItemStatus.Ok : old.Status;

    void Update(List<(Known Old, Found New)> files)
    {
        if (files.Count == 0) return;
        library.Write(db =>
        {
            foreach (var (old, now) in files)
            {
                var changed = old.Size != now.State.Size || old.Modified != now.State.ModifiedUtc;
                var status = changed && !now.State.OnlineOnly ? ItemStatus.Ok : StatusNow(old, now.State);
                db.Run("UPDATE items SET path = $1, name = $2, status = $3 WHERE id = $4 AND hidden = 0", now.Path, Path.GetFileName(now.Path), Json.NameOf(status), old.Id);
                if (changed) SetContent(db, old.Id, now.State, FileIdOf(now.Path));
            }
        });
        files.Clear();
        Changed(LibraryChange.Updated);
    }

    static void SetContent(SqliteConnection db, long id, FileState state, string? fileId) => db.Run("""
        UPDATE items SET size_bytes = $1, modified_utc = $2, file_id = $3, partial_hash = NULL, content_version = content_version + 1,
          date = CASE date_source WHEN 'modified' THEN $4 ELSE date END
        WHERE id = $5
        """, state.Size, state.ModifiedUtc, fileId, LocalDate(state.ModifiedUtc), id);

    static string LocalDate(long utc) => DateTimeOffset.FromUnixTimeMilliseconds(utc).LocalDateTime.ToString("s");

    void AddFresh(Source source, Volume volume, List<Found> fresh)
    {
        if (fresh.Count == 0) return;
        var ids = volume.HasFileIds ? fresh.ConvertAll(f => FileIdOf(f.Path)) : null;
        lock (files)
        {
            library.Write(db =>
            {
                for (var n = 0; n < fresh.Count; n++)
                {
                    // The list may be a few seconds old, and the user may have deleted the file in the app since.
                    if (FileState.Of(fresh[n].Path) is not { } state) continue;
                    Add(db, source, volume, fresh[n].Path, state, ids?[n]);
                }
            });
        }
        fresh.Clear();
        Changed(LibraryChange.Added);
    }

    void Add(SqliteConnection db, Source source, Volume volume, string path, FileState state, string? fileId)
    {
        var status = Json.NameOf(state.OnlineOnly ? ItemStatus.Cloud : ItemStatus.Ok);
        if (FindEarlier(db, path, state, volume, fileId) is { } earlier)
        {
            // Known under another name or place, or it was gone for a while. Albums and favourites stay with it.
            db.Run("""
                UPDATE items SET source_id = $1, path = $2, name = $3, volume_id = $4, file_id = $5, kind = $6, hidden = 0, gone_utc = NULL,
                  status = CASE WHEN $7 = 'ok' AND status IN ('unreadable', 'needsExtension') THEN status ELSE $7 END
                WHERE id = $8
                """, source.Id, path, Path.GetFileName(path), volume.Id, fileId, Json.NameOf(MediaFiles.KindOf(path)), status, earlier.Id);
            if (earlier.Size != state.Size || earlier.Modified != state.ModifiedUtc) SetContent(db, earlier.Id, state, fileId);
            return;
        }
        db.Run("""
            INSERT INTO items (source_id, path, name, volume_id, file_id, size_bytes, modified_utc, kind, date, date_source, status, added)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, 'modified', $10, $11)
            """, source.Id, path, Path.GetFileName(path), volume.Id, fileId, state.Size, state.ModifiedUtc, Json.NameOf(MediaFiles.KindOf(path)), LocalDate(state.ModifiedUtc), status,
            // Windows sets this when a file is made or copied here. A wrong clock must not keep a file on top for years.
            LocalDate(Math.Min(state.CreatedUtc, FileState.Milliseconds(DateTimeOffset.UtcNow))));
    }

    static Known? FindEarlier(SqliteConnection db, string path, FileState state, Volume volume, string? fileId)
    {
        const string select = "SELECT id, path, size_bytes, modified_utc, status FROM items WHERE";
        static Known Read(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), Json.Parse<ItemStatus>(r.GetString(4)));

        // Listed for another folder, or gone from this very place.
        if (db.First($"{select} path = $1 AND hidden <> 1 ORDER BY hidden, gone_utc DESC", Read, path) is { } same) return same;
        // If the old path still has a file, this is a copy or a second name for it, not a move.
        if (fileId is not null
            && db.All($"{select} volume_id = $1 AND file_id = $2 AND size_bytes = $3 AND hidden <> 1", Read, volume.Id, fileId, state.Size).Find(k => !File.Exists(k.Path)) is { } moved) return moved;
        if (state.OnlineOnly) return null;
        var alike = db.All($"{select} size_bytes = $1 AND partial_hash IS NOT NULL AND hidden <> 1 LIMIT 50", Read, state.Size).FindAll(k => !File.Exists(k.Path));
        if (alike.Count == 0 || PartialHash.TryOf(path) is not { } hash) return null;
        return db.First($"{select} partial_hash = $1 AND id IN (SELECT value FROM json_each($2))", Read, hash, Sql.Ids(alike.Select(k => k.Id)));
    }

    void MarkGone(Source source, IReadOnlyList<Known> missing)
    {
        lock (files)
        {
            library.Write(db =>
            {
                foreach (var item in missing)
                {
                    // Not in the list, but there: a folder that could not be read for a moment.
                    if (FileState.Of(item.Path, skipHidden: true) is not null && IsWanted(source, Path.GetDirectoryName(item.Path)!, isFolder: true)) continue;
                    // The path is checked too: the item may have been found in another place meanwhile, or deleted in the app.
                    db.Run("UPDATE items SET hidden = 2, gone_utc = $1 WHERE id = $2 AND path = $3 AND hidden = 0 AND id NOT IN (SELECT item_id FROM trash)",
                        FileState.Milliseconds(DateTimeOffset.UtcNow), item.Id, item.Path);
                }
            });
        }
        Changed(LibraryChange.Removed);
    }

    void MarkUnavailable(Source source)
    {
        if (library.Write(db => db.Run("UPDATE items SET status = 'missing' WHERE source_id = $1 AND hidden = 0 AND status IN ('ok', 'cloud')", source.Id)) > 0) Changed(LibraryChange.Updated);
    }
}
