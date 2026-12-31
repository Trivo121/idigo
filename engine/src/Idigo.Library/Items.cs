using Idigo.Contract;
using Microsoft.Data.Sqlite;

namespace Idigo.Library;

/// <summary>The pictures and videos the user sees: the timeline, pages of items, favourites.</summary>
public sealed class Items(Database library)
{
    public const string SummaryColumns = "i.id, i.name, i.kind, i.date, i.width, i.height, i.colour, i.favourite, i.status, i.duration_ms, i.thumb_version";
    static string Order(ItemQuery where) => $"ORDER BY {where.Date} DESC, i.id DESC";

    public static ItemSummary ReadSummary(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0), Name = r.GetString(1), Kind = Json.Parse<ItemKind>(r.GetString(2)), Date = r.GetString(3),
        Width = r.GetInt32(4), Height = r.GetInt32(5), Colour = r.GetString(6), Favourite = r.GetBoolean(7),
        Status = Json.Parse<ItemStatus>(r.GetString(8)), DurationMs = r.Long(9), ThumbVersion = r.GetInt32(10),
    };

    public Timeline Timeline(ItemFilter filter, GroupBy by = GroupBy.Month)
    {
        var where = ItemQuery.From(filter);
        // A date begins with its year, then its month, then its day.
        var letters = by switch { GroupBy.Day => 10, GroupBy.Year => 4, _ => 7 };
        var groups = library.Read(db => db.All(
            $"SELECT substr({where.Date}, 1, {letters}) AS part, count(*) FROM items i WHERE {where.Sql} GROUP BY part ORDER BY part DESC",
            r => new TimelineGroup(r.GetString(0), r.GetInt32(1)), where.Values));
        return new Timeline(groups.Sum(g => g.Count), groups);
    }

    public List<ItemSummary> List(ItemFilter filter, int offset, int limit) => List(ItemQuery.From(filter), offset, limit);

    public List<ItemSummary> List(ItemQuery where, int offset, int limit)
    {
        return library.Read(db => db.All(
            $"SELECT {SummaryColumns} FROM items i WHERE {where.Sql} {Order(where)} LIMIT {limit} OFFSET {offset}", ReadSummary, where.Values));
    }

    public List<long> Ids(ItemFilter filter, int from, int to)
    {
        var where = ItemQuery.From(filter);
        return library.Read(db => db.All(
            $"SELECT i.id FROM items i WHERE {where.Sql} {Order(where)} LIMIT {Math.Max(0, to - from)} OFFSET {from}", r => r.GetInt64(0), where.Values));
    }

    /// <summary>The recognised text is not included. It is in index.db.</summary>
    public ItemDetails Get(long id) => library.Read(db =>
    {
        var albums = db.All("SELECT album_id FROM album_items WHERE item_id = $1 ORDER BY album_id", r => r.GetInt64(0), id);
        return db.First(
            $"SELECT {SummaryColumns}, i.path, s.name, i.date_source, i.size_bytes, i.camera, i.latitude, i.longitude FROM items i JOIN sources s ON s.id = i.source_id WHERE i.id = $1 AND i.hidden <> 2",
            r => new ItemDetails
            {
                Id = r.GetInt64(0), Name = r.GetString(1), Kind = Json.Parse<ItemKind>(r.GetString(2)), Date = r.GetString(3),
                Width = r.GetInt32(4), Height = r.GetInt32(5), Colour = r.GetString(6), Favourite = r.GetBoolean(7),
                Status = Json.Parse<ItemStatus>(r.GetString(8)), DurationMs = r.Long(9), ThumbVersion = r.GetInt32(10),
                Path = r.GetString(11), FolderName = r.GetString(12), DateSource = Json.Parse<DateSource>(r.GetString(13)),
                SizeBytes = r.GetInt64(14), Camera = r.Text(15), AlbumIds = [.. albums],
                Location = r.IsDBNull(16) || r.IsDBNull(17) ? null : new Location(r.GetDouble(16), r.GetDouble(17)),
            }, id);
    }) ?? throw NotFound();

    /// <summary>Items in the order of <paramref name="ids"/>. Ids that no longer exist are left out.</summary>
    public List<ItemSummary> ByIds(IReadOnlyList<long> ids)
    {
        var found = library.Read(db => db.All(
            $"SELECT {SummaryColumns} FROM items i WHERE i.id IN (SELECT value FROM json_each($1))", ReadSummary, Sql.Ids(ids))).ToDictionary(i => i.Id);
        return [.. ids.Where(found.ContainsKey).Select(id => found[id])];
    }

    public List<string> PathsOf(IEnumerable<long> ids) =>
        library.Read(db => db.All("SELECT path FROM items WHERE hidden = 0 AND id IN (SELECT value FROM json_each($1))", r => r.GetString(0), Sql.Ids(ids)));

    public void SetFavourite(IEnumerable<long> ids, bool value) =>
        library.Write(db => db.Run("UPDATE items SET favourite = $1 WHERE id IN (SELECT value FROM json_each($2))", value ? 1 : 0, Sql.Ids(ids)));

    public static IdigoException NotFound() => new(ErrorCode.NotFound, "This item is no longer in your library.");
}
