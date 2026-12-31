using Idigo.Contract;
using Idigo.Library;

namespace Idigo.Index;

/// <summary>Opens index.db. Everything in it can be made again, so an older layout is thrown away, not upgraded.</summary>
public static class IndexDb
{
    const int Version = 2;

    /// <summary>For the indexer process, the only one that writes to it.</summary>
    public static Database OpenToWrite(AppFolder app)
    {
        var schema = Database.Schema(typeof(IndexDb).Assembly, "index.sql");
        try
        {
            var db = Database.Open(app.IndexDb, schema);
            if (db.Read(c => c.Number("PRAGMA user_version")) == Version) return db;
            db.Dispose();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode is 11 or 26)
        {
            // Damaged, or not a database. Start again below.
        }
        Delete(app);
        return Database.Open(app.IndexDb, schema);
    }

    /// <summary>For the engine. The library can be read in the same query as "lib". Null while there is no index yet.</summary>
    public static Database? OpenToRead(AppFolder app)
    {
        if (!File.Exists(app.IndexDb)) return null;
        var db = Database.OpenToRead(app.IndexDb, attach: app.LibraryDb);
        try
        {
            // The file is there a moment before its tables are.
            if (db.Read(c => c.Number("PRAGMA user_version")) == Version) return db;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode is 5 or 14)
        {
            // Busy, or just deleted by "Reset index". The next search tries again.
        }
        db.Dispose();
        return null;
    }

    /// <summary>Removes everything that can be made again. Nobody may have the files open.</summary>
    public static void Delete(AppFolder app)
    {
        foreach (var end in (string[])["", "-wal", "-shm"]) app.Delete(app.IndexDb + end);
        foreach (var file in Directory.EnumerateFiles(app.Root, "vectors-*.bin")) app.Delete(file);
        app.DeleteFolder(app.Thumbs);
    }
}
