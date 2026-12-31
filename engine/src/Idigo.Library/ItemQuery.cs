using System.Globalization;
using Idigo.Contract;

namespace Idigo.Library;

/// <summary>Turns a filter from the page into a condition on "items i", for the timeline, the lists and search.</summary>
public sealed class ItemQuery
{
    /// <summary>What the user can see at all: not deleted, not gone, and in a folder that is switched on.</summary>
    public const string Shown = "i.hidden = 0 AND i.source_id IN (SELECT id FROM sources WHERE enabled = 1 AND removed = 0)";

    readonly List<string> conditions = [Shown];
    readonly List<object?> values = [];

    public string Sql => string.Join(" AND ", conditions);
    public object?[] Values => [.. values];

    /// <summary>The date that puts items in order and in groups.</summary>
    public string Date { get; private set; } = "i.date";

    /// <summary>Adds a condition. "?" stands for the value.</summary>
    public ItemQuery And(string condition, object? value = null)
    {
        if (condition.Contains('?')) values.Add(value);
        conditions.Add(condition.Replace("?", $"${values.Count}"));
        return this;
    }

    public ItemQuery Kinds(IReadOnlyCollection<ItemKind>? kinds) =>
        kinds is { Count: > 0 } ? And($"i.kind IN ({string.Join(',', kinds.Select(k => $"'{Json.NameOf(k)}'"))})") : this;

    /// <summary>Both days are included.</summary>
    public ItemQuery Days(DateOnly? from, DateOnly? to)
    {
        if (from is { } first) And("i.date >= ?", Day(first));
        if (to is { } last) And("i.date < ?", Day(last.AddDays(1)));
        return this;
    }

    ItemQuery Recent()
    {
        Date = "i.added";
        return And("i.added >= ?", Day(DateOnly.FromDateTime(DateTime.Now).AddDays(-30)));
    }

    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static ItemQuery From(ItemFilter filter)
    {
        var query = new ItemQuery();
        _ = filter.View.Type switch
        {
            ViewType.Recent => query.Recent(),
            ViewType.Favourites => query.And("i.favourite = 1"),
            ViewType.Screenshots => query.And("i.kind = 'screenshot'"),
            ViewType.Videos => query.And("i.kind = 'video'"),
            ViewType.Folder => query.And("i.source_id = ?", filter.View.Id),
            ViewType.Album => query.And("i.id IN (SELECT item_id FROM album_items WHERE album_id = ?)", filter.View.Id),
            _ => query,
        };
        query.Kinds(filter.Kinds).Days(Parse(filter.From), Parse(filter.To));
        if (filter.FolderIds is { Length: > 0 } folders) query.And("i.source_id IN (SELECT value FROM json_each(?))", Library.Sql.Ids(folders));
        if (filter.Favourite is { } favourite) query.And("i.favourite = ?", favourite ? 1 : 0);
        return query;
    }

    static DateOnly? Parse(string? day) => string.IsNullOrEmpty(day) ? null : DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
