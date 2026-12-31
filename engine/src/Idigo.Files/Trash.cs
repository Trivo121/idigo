using System.Text.Json;
using Idigo.Contract;
using Idigo.Library;
using Idigo.Library.Scanning;
using Microsoft.Data.Sqlite;

namespace Idigo.Files;

/// <summary>
/// Recently Deleted: the only code that moves or deletes a user's file. The steps, and what happens
/// after a crash between any two of them, are in docs/BACKEND.md, section 9.
/// </summary>
/// <param name="files">Held while files move, so that scanning never sees a file halfway.</param>
public sealed class Trash(Database library, HeldFolders places, IRecycleBin bin, Lock files, TimeProvider clock)
{
    public const int DaysHeld = 30;

    /// <summary>Called between the steps. Tests stop the program here.</summary>
    internal Action Step = () => { };

    sealed record Row(long Id, string State, string Original, string Held, string? Target);

    public int Count => (int)library.Read(db => db.Number("SELECT count(*) FROM trash"));

    public long Bytes => library.Read(db => db.Number("SELECT coalesce(sum(size_bytes), 0) FROM items WHERE id IN (SELECT item_id FROM trash)"));

    public List<long> Ids => library.Read(db => db.All("SELECT item_id FROM trash", r => r.GetInt64(0)));

    public List<DeletedItem> List() => library.Read(db => db.All(
        $"SELECT {Items.SummaryColumns}, t.original_path, t.held_path, t.deleted_utc FROM trash t JOIN items i ON i.id = t.item_id WHERE t.state = 'held' ORDER BY t.deleted_utc DESC, i.id DESC",
        r =>
        {
            var deleted = DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(13));
            return new DeletedItem(Items.ReadSummary(r), r.GetString(11), deleted.LocalDateTime.ToString("s"), DaysLeft(deleted), bin.ExistsFor(r.GetString(12)));
        }));

    int DaysLeft(DateTimeOffset deleted) => Math.Clamp(DaysHeld - (int)(clock.GetUtcNow() - deleted).TotalDays, 0, DaysHeld);

    // ------------------------------------------------------------ the three actions

    public ActionResult Delete(IReadOnlyList<long> ids) => ForEach(ids, id =>
    {
        var item = library.Read(db => db.First(
            "SELECT i.path, i.size_bytes, s.path FROM items i JOIN sources s ON s.id = i.source_id WHERE i.id = $1 AND i.hidden = 0",
            r => new { Path = r.GetString(0), Size = r.GetInt64(1), Source = r.GetString(2) }, id));
        if (item is null) return; // Already deleted. The user has what they asked for.
        var now = FileState.Of(item.Path) ?? throw Missing(item.Path);
        if (now.OnlineOnly) throw new IdigoException(ErrorCode.CloudOnly, "This file is only online. Deleting it here would download it first.");

        var deleted = clock.GetUtcNow().ToUnixTimeMilliseconds();
        // The number of the item is not enough: a new library starts again at 1, and files from before may still be waiting here.
        var one = $"{deleted}-{id}";
        foreach (var place in places.PlacesFor(item.Path, item.Source))
        {
            if (!HeldFolders.Prepare(place, one)) continue;
            var held = Path.Combine(place, one, Path.GetFileName(item.Path));
            library.WriteSafely(db => db.Run("""
                INSERT OR REPLACE INTO trash (item_id, state, original_path, held_path, volume_id, deleted_utc)
                VALUES ($1, 'deleting', $2, $3, (SELECT volume_id FROM items WHERE id = $1), $4)
                """, id, item.Path, held, deleted));
            Step();
            WriteRecord(held, item.Path, item.Size);
            Step();
            try
            {
                if (Mover.Move(item.Path, held))
                {
                    Step();
                    SetHeld(id);
                    return;
                }
            }
            catch (IdigoException)
            {
                Undo(id, held);
                throw;
            }
            // Another drive is mounted inside this one. Try the next place.
            Undo(id, held);
        }
        throw new IdigoException(ErrorCode.NoPermission, "There is no place on this drive to keep deleted files. Nothing was deleted.");
    });

    public ActionResult Restore(IReadOnlyList<long> ids, bool keepBoth) => ForEach(ids, id =>
    {
        if (Find(id) is not { } row) return;
        if (!File.Exists(row.Held)) throw Missing(row.Held);
        var target = row.Original;
        if (Path.Exists(target))
        {
            if (!keepBoth) throw Mover.Error(183);
            target = FreeName(target);
        }
        library.WriteSafely(db => db.Run("UPDATE trash SET state = 'restoring', target_path = $1 WHERE item_id = $2", target, id));
        Step();
        try
        {
            MakeFolder(Path.GetDirectoryName(target)!);
            if (!Mover.Move(row.Held, target)) throw new IdigoException(ErrorCode.DriveUnavailable, "The original folder is now on another drive.");
        }
        catch (IdigoException)
        {
            SetHeld(id);
            throw;
        }
        Step();
        SetRestored(id, row.Held, target);
    });

    /// <summary>
    /// Sends held files to the Windows Recycle Bin. On a drive without one they are deleted for good:
    /// the page has asked the user first.
    /// </summary>
    public ActionResult Recycle(IReadOnlyList<long> ids) => ForEach(ids, id =>
    {
        if (Find(id) is not { } row) return;
        if (File.Exists(row.Held))
        {
            library.WriteSafely(db => db.Run("UPDATE trash SET state = 'recycling' WHERE item_id = $1", id));
            Step();
            try
            {
                if (bin.ExistsFor(row.Held)) bin.Send(row.Held);
                else File.Delete(row.Held);
            }
            catch (Exception e) when (e is IdigoException or IOException or UnauthorizedAccessException)
            {
                SetHeld(id);
                throw;
            }
            Step();
        }
        else if (!Directory.Exists(Path.GetPathRoot(row.Held)))
        {
            throw Mover.Error(21);
        }
        Forget(id, row.Held);
    });

    /// <summary>The automatic step after 30 days. Files on drives without a Recycle Bin stay until the user decides.</summary>
    public void RecycleOld()
    {
        var limit = clock.GetUtcNow().AddDays(-DaysHeld).ToUnixTimeMilliseconds();
        var old = library.Read(db => db.All("SELECT item_id, held_path FROM trash WHERE state = 'held' AND deleted_utc <= $1", r => (Id: r.GetInt64(0), Held: r.GetString(1)), limit));
        Recycle([.. old.Where(o => File.Exists(o.Held) && bin.ExistsFor(o.Held)).Select(o => o.Id)]);
    }

    // ------------------------------------------------------------ after a crash

    /// <summary>
    /// Runs at every start, before anything else. Where the held file is decides what happened.
    /// </summary>
    public void Recover()
    {
        lock (files)
        {
            foreach (var row in library.Read(db => db.All("SELECT item_id, state, original_path, held_path, target_path FROM trash", ReadRow)))
            {
                var there = File.Exists(row.Held);
                switch (row.State)
                {
                    // A drive that is not connected says nothing about where its files are. Look again next time.
                    case not "held" when !there && !Directory.Exists(Path.GetPathRoot(row.Held)): break;
                    case "deleting" when !there: Undo(row.Id, row.Held); break;
                    case "restoring" when !there: SetRestored(row.Id, row.Held, row.Target!); break;
                    case "recycling" when !there: Forget(row.Id, row.Held); break;
                    case not "held": SetHeld(row.Id); break;
                    // A power cut can undo a move that was already noted down. The file is then back in its place.
                    case "held" when !there && File.Exists(row.Original): Undo(row.Id, row.Held); break;
                }
                if (row.State != "held") Step();
            }
        }
    }

    // ------------------------------------------------------------ steps

    ActionResult ForEach(IReadOnlyList<long> ids, Action<long> action)
    {
        List<long> done = [];
        List<ActionFailure> failed = [];
        foreach (var id in ids)
        {
            try
            {
                lock (files) action(id);
                done.Add(id);
            }
            catch (IdigoException e)
            {
                failed.Add(new ActionFailure(id, e.Code, e.Message));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error($"file action on item {id}", e);
                var reason = Mover.Error(e.HResult & 0xFFFF);
                failed.Add(new ActionFailure(id, reason.Code, reason.Message));
            }
        }
        return new ActionResult(done, failed);
    }

    void SetHeld(long id) => library.WriteSafely(db =>
    {
        db.Run("UPDATE trash SET state = 'held', target_path = NULL WHERE item_id = $1", id);
        db.Run("UPDATE items SET hidden = 1 WHERE id = $1", id);
    });

    void Undo(long id, string held)
    {
        library.WriteSafely(db =>
        {
            db.Run("DELETE FROM trash WHERE item_id = $1", id);
            db.Run("UPDATE items SET hidden = 0 WHERE id = $1 AND hidden = 1", id);
        });
        RemoveRecord(held);
    }

    void SetRestored(long id, string held, string target)
    {
        library.WriteSafely(db =>
        {
            // Another item may still claim this place, if its file has only just disappeared.
            db.Run("UPDATE items SET hidden = 2, gone_utc = $1 WHERE path = $2 AND hidden = 0 AND id <> $3", clock.GetUtcNow().ToUnixTimeMilliseconds(), target, id);
            db.Run("UPDATE items SET hidden = 0, status = CASE status WHEN 'missing' THEN 'ok' ELSE status END, path = $1, name = $2 WHERE id = $3", target, Path.GetFileName(target), id);
            db.Run("DELETE FROM trash WHERE item_id = $1", id);
            DropRemovedSource(db, id);
        });
        RemoveRecord(held);
    }

    void Forget(long id, string held)
    {
        library.WriteSafely(db =>
        {
            db.Run("DELETE FROM trash WHERE item_id = $1", id);
            DropRemovedSource(db, id);
            db.Run("DELETE FROM items WHERE id = $1", id);
        });
        RemoveRecord(held);
    }

    /// <summary>The user removed this folder earlier, and it only stayed for its held files.</summary>
    static void DropRemovedSource(SqliteConnection db, long item)
    {
        var source = db.Number("SELECT s.id FROM sources s JOIN items i ON i.source_id = s.id WHERE i.id = $1 AND s.removed = 1", item);
        if (source == 0) return;
        db.Run("DELETE FROM items WHERE source_id = $1 AND id NOT IN (SELECT item_id FROM trash)", source);
        db.Run("DELETE FROM sources WHERE id = $1 AND NOT EXISTS (SELECT 1 FROM items WHERE source_id = $1)", source);
    }

    Row? Find(long id) => library.Read(db => db.First("SELECT item_id, state, original_path, held_path, target_path FROM trash WHERE item_id = $1", ReadRow, id));

    static Row ReadRow(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.Text(4));

    /// <summary>A note beside the held file, so it can be put back by hand if the database is ever lost.</summary>
    void WriteRecord(string held, string original, long size)
    {
        using var file = File.Create(RecordOf(held));
        JsonSerializer.Serialize(file, new { originalPath = original, deletedAt = clock.GetLocalNow().ToString("s"), sizeBytes = size }, Json.Options);
        file.Flush(flushToDisk: true);
    }

    static string RecordOf(string held) => Path.Combine(Path.GetDirectoryName(held)!, "record.json");

    static void RemoveRecord(string held)
    {
        try
        {
            File.Delete(RecordOf(held));
            // Not recursive: if anything else is in there, it stays.
            Directory.Delete(Path.GetDirectoryName(held)!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An empty folder may stay behind. It does no harm.
        }
    }

    static void MakeFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IdigoException(ErrorCode.DriveUnavailable, "The original folder can’t be opened or made again. Connect its drive and try again.");
        }
    }

    static string FreeName(string path)
    {
        var start = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var n = 2; ; n++)
            if ($"{start} ({n}){Path.GetExtension(path)}" is var name && !Path.Exists(name)) return name;
    }

    public static IdigoException Missing(string path) => Directory.Exists(Path.GetPathRoot(path)) ? Mover.Error(2) : Mover.Error(21);
}
