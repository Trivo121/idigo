using Microsoft.Data.Sqlite;

namespace Idigo.Library;

/// <summary>Short ways to run SQL. Values are $1, $2 and so on, in the order they are given.</summary>
public static class Sql
{
    public static SqliteCommand Command(this SqliteConnection db, string sql, params object?[] values)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue($"${i + 1}", values[i] ?? DBNull.Value);
        return command;
    }

    public static int Run(this SqliteConnection db, string sql, params object?[] values)
    {
        using var command = db.Command(sql, values);
        return command.ExecuteNonQuery();
    }

    public static List<T> All<T>(this SqliteConnection db, string sql, Func<SqliteDataReader, T> read, params object?[] values)
    {
        using var command = db.Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    public static T? First<T>(this SqliteConnection db, string sql, Func<SqliteDataReader, T> read, params object?[] values)
    {
        using var command = db.Command(sql, values);
        using var reader = command.ExecuteReader();
        return reader.Read() ? read(reader) : default;
    }

    public static long Number(this SqliteConnection db, string sql, params object?[] values)
    {
        using var command = db.Command(sql, values);
        return command.ExecuteScalar() is long n ? n : 0;
    }

    public static string? Text(this SqliteDataReader r, int column) => r.IsDBNull(column) ? null : r.GetString(column);

    public static long? Long(this SqliteDataReader r, int column) => r.IsDBNull(column) ? null : r.GetInt64(column);

    /// <summary>A list of ids as one value, for "IN (SELECT value FROM json_each($1))".</summary>
    public static string Ids(IEnumerable<long> ids) => $"[{string.Join(',', ids)}]";
}
