using Idigo.Contract;
using Idigo.Library.Scanning;
using Microsoft.Data.Sqlite;

namespace Idigo.Library;

/// <summary>A folder the user chose, as stored. Removed ones stay while Recently Deleted holds files from them.</summary>
public sealed record Source(long Id, string Path, string Name, bool Enabled, bool Removed, string VolumeId, string? LastScan, IReadOnlyList<string> Excluded);

public sealed class Folders(Database library)
{
    public List<Source> Sources() => library.Read(Sources);

    static List<Source> Sources(SqliteConnection db)
    {
        var excluded = db.All("SELECT source_id, path FROM excluded_folders ORDER BY path", r => (Id: r.GetInt64(0), Path: r.GetString(1))).ToLookup(e => e.Id, e => e.Path);
        return db.All("SELECT id, path, name, enabled, removed, volume_id, last_scan FROM sources ORDER BY id",
            r => new Source(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetBoolean(4), r.GetString(5), r.Text(6), [.. excluded[r.GetInt64(0)]]));
    }

    public List<Folder> List(Func<Source, FolderStatus> status) => library.Read(db =>
    {
        var counts = db.All("SELECT source_id, count(*) FROM items WHERE hidden = 0 GROUP BY source_id", r => (r.GetInt64(0), r.GetInt32(1))).ToDictionary();
        return Sources(db).Where(s => !s.Removed)
            .Select(s => new Folder(s.Id, s.Path, s.Name, s.Enabled, s.Excluded, counts.GetValueOrDefault(s.Id), status(s), s.LastScan)).ToList();
    });

    public void Add(IEnumerable<string> paths) => library.Write(db =>
    {
        foreach (var path in paths.Select(FolderPath.Clean))
        {
            if (!Directory.Exists(path)) throw new IdigoException(ErrorCode.NotFound, "This folder can’t be found. Choose another one.");
            var known = Sources(db);
            if (known.Find(s => FolderPath.Same(s.Path, path)) is { } same)
            {
                db.Run("UPDATE sources SET removed = 0, enabled = 1 WHERE id = $1", same.Id);
                continue;
            }
            db.Run("INSERT INTO sources (path, name, volume_id) VALUES ($1, $2, $3)", path, FolderPath.NameOf(path), Volume.Of(path).Id);
            // A file belongs to the closest folder, so the new one takes over from the folders around it.
            var id = db.Number("SELECT last_insert_rowid()");
            foreach (var outer in known.Where(s => FolderPath.Contains(s.Path, path))) MoveItems(db, outer.Id, id, path);
        }
    });

    public void Update(long id, bool? enabled, IReadOnlyList<string>? excluded) => library.Write(db =>
    {
        var source = Find(db, id);
        if (enabled is { } on) db.Run("UPDATE sources SET enabled = $1 WHERE id = $2", on ? 1 : 0, id);
        if (excluded is null) return;
        db.Run("DELETE FROM excluded_folders WHERE source_id = $1", id);
        foreach (var path in excluded.Select(FolderPath.Clean))
        {
            if (!FolderPath.Contains(source.Path, path)) throw new IdigoException(ErrorCode.NotSupported, $"Choose a folder that is inside “{source.Name}”.");
            db.Run("INSERT OR IGNORE INTO excluded_folders (source_id, path) VALUES ($1, $2)", id, path);
        }
    });

    /// <summary>Forgets the folder. No file is touched.</summary>
    public void Remove(long id) => library.Write(db =>
    {
        var source = Find(db, id);
        // If another chosen folder is around this one, the files are still in the library.
        var outer = Sources(db).Where(s => !s.Removed && FolderPath.Contains(s.Path, source.Path)).MaxBy(s => s.Path.Length);
        if (outer is not null) MoveItems(db, id, outer.Id, source.Path);
        db.Run("DELETE FROM items WHERE source_id = $1 AND id NOT IN (SELECT item_id FROM trash)", id);
        if (db.Number("SELECT count(*) FROM items WHERE source_id = $1", id) == 0) db.Run("DELETE FROM sources WHERE id = $1", id);
        else db.Run("UPDATE sources SET removed = 1 WHERE id = $1", id);
    });

    static void MoveItems(SqliteConnection db, long from, long to, string inside)
    {
        var prefix = FolderPath.Prefix(inside);
        db.Run("UPDATE items SET source_id = $1 WHERE source_id = $2 AND substr(path, 1, $3) = $4 COLLATE NOCASE", to, from, prefix.Length, prefix);
    }

    static Source Find(SqliteConnection db, long id) =>
        Sources(db).Find(s => s.Id == id && !s.Removed) ?? throw new IdigoException(ErrorCode.NotFound, "This folder is no longer in your library.");
}

public static class FolderPath
{
    /// <summary>One way to write each folder: full, and without a separator at the end, except for "C:\".</summary>
    public static string Clean(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static string Prefix(string folder) => Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static bool Contains(string folder, string path) =>
        path.StartsWith(Prefix(folder), StringComparison.OrdinalIgnoreCase) && path.Length > Prefix(folder).Length;

    public static string NameOf(string folder) => Path.GetFileName(folder) is { Length: > 0 } name ? name : folder.TrimEnd(Path.DirectorySeparatorChar);
}
