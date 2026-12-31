using Idigo.Contract;
using Microsoft.Data.Sqlite;

namespace Idigo.Library;

public sealed class Albums(Database library)
{
    // The cover is the picture the user chose, or else the first one, as long as it is still there.
    const string Select = """
        SELECT a.id, a.name,
          (SELECT count(*) FROM album_items ai JOIN items i ON i.id = ai.item_id WHERE ai.album_id = a.id AND {shown}),
          (SELECT i.id FROM album_items ai JOIN items i ON i.id = ai.item_id WHERE ai.album_id = a.id AND {shown}
             ORDER BY i.id IS NOT a.cover_id, ai.position LIMIT 1)
        FROM albums a
        """;
    static readonly string AlbumRows = Select.Replace("{shown}", ItemQuery.Shown);

    public List<Album> List() => library.Read(db =>
        db.All($"{AlbumRows} ORDER BY a.position, a.name COLLATE NOCASE", Row).ConvertAll(a => WithCover(db, a)));

    public Album Get(long id) => library.Read(db => Get(db, id));

    static Album Get(SqliteConnection db, long id) =>
        db.First($"{AlbumRows} WHERE a.id = $1", Row, id) is { } row
            ? WithCover(db, row)
            : throw new IdigoException(ErrorCode.NotFound, "This album no longer exists.");

    public Album Create(string name, IReadOnlyList<long> items) => library.Write(db =>
    {
        db.Run("INSERT INTO albums (name, created, position) VALUES ($1, $2, (SELECT coalesce(min(position), 0) - 1 FROM albums))", CheckName(db, name, null), DateTime.Now.ToString("s"));
        var id = db.Number("SELECT last_insert_rowid()");
        Add(db, id, items);
        return Get(db, id);
    });

    public Album Rename(long id, string name) => library.Write(db =>
    {
        db.Run("UPDATE albums SET name = $1 WHERE id = $2", CheckName(db, name, id), id);
        return Get(db, id);
    });

    public void Delete(long id) => library.Write(db => db.Run("DELETE FROM albums WHERE id = $1", id));

    public Album AddItems(long id, IReadOnlyList<long> items) => library.Write(db =>
    {
        Get(db, id);
        Add(db, id, items);
        return Get(db, id);
    });

    public Album RemoveItems(long id, IReadOnlyList<long> items) => library.Write(db =>
    {
        db.Run("DELETE FROM album_items WHERE album_id = $1 AND item_id IN (SELECT value FROM json_each($2))", id, Sql.Ids(items));
        return Get(db, id);
    });

    public Album SetCover(long id, long item) => library.Write(db =>
    {
        Get(db, id);
        if (db.Run("UPDATE albums SET cover_id = $1 WHERE id = $2 AND $1 IN (SELECT item_id FROM album_items WHERE album_id = $2)", item, id) == 0)
            throw new IdigoException(ErrorCode.NotFound, "This picture is no longer in the album.");
        return Get(db, id);
    });

    /// <summary>Albums that are not in the list, because they are new, stay in front.</summary>
    public void Reorder(IReadOnlyList<long> ids) => library.Write(db =>
        db.Run("UPDATE albums SET position = 1 + (SELECT key FROM json_each($1) WHERE value = albums.id) WHERE id IN (SELECT value FROM json_each($1))", Sql.Ids(ids)));

    static void Add(SqliteConnection db, long album, IReadOnlyList<long> items) => db.Run("""
        INSERT INTO album_items (album_id, item_id, position)
        SELECT $1, i.id, (SELECT coalesce(max(position), 0) FROM album_items WHERE album_id = $1) + 1 + j.key
        FROM json_each($2) j JOIN items i ON i.id = j.value WHERE true
        ON CONFLICT DO NOTHING
        """, album, Sql.Ids(items));

    static string CheckName(SqliteConnection db, string name, long? self)
    {
        var clean = name.Trim();
        if (clean.Length == 0) throw new IdigoException(ErrorCode.NameTaken, "Give the album a name.");
        // Compared here and not in SQL, because SQLite only knows upper and lower case of English letters.
        var taken = db.All("SELECT id, name FROM albums", r => (Id: r.GetInt64(0), Name: r.GetString(1)))
            .Where(a => a.Id != self && string.Equals(a.Name, clean, StringComparison.OrdinalIgnoreCase)).Select(a => a.Name).FirstOrDefault();
        return taken is null ? clean : throw new IdigoException(ErrorCode.NameTaken, $"You already have an album called “{taken}”.");
    }

    sealed record AlbumRow(long Id, string Name, int Count, long? Cover);

    static AlbumRow Row(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt32(2), r.Long(3));

    static Album WithCover(SqliteConnection db, AlbumRow a) =>
        new(a.Id, a.Name, a.Count, a.Cover is { } cover
            ? db.First("SELECT id, thumb_version, colour FROM items WHERE id = $1", r => new AlbumCover(r.GetInt64(0), r.GetInt32(1), r.GetString(2)), cover)
            : null);
}
