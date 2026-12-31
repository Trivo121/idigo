using System.Collections.Concurrent;
using Idigo.Contract;
using Microsoft.Data.Sqlite;

namespace Idigo.Library;

/// <summary>
/// One SQLite file. One process writes to it, through one connection. Everyone else opens it with
/// <paramref name="readOnly"/>. Readers never wait for the writer (SQLite's WAL mode).
/// </summary>
public sealed class Database : IDisposable
{
    readonly string path;
    readonly string? attach;
    readonly SqliteConnection? writer;
    readonly Lock writing = new();
    readonly ConcurrentBag<SqliteConnection> readers = [];
    bool closed;

    Database(string path, SqliteConnection? writer, string? attach) => (this.path, this.writer, this.attach) = (path, writer, attach);

    /// <summary>Opens the file to write. Makes it with <paramref name="schema"/> when it is new.</summary>
    public static Database Open(string path, string schema)
    {
        var writer = Connect(path, SqliteOpenMode.ReadWriteCreate);
        try
        {
            // NORMAL may lose the last moment after a power cut, but never damages the file.
            // Idigo.Files switches to FULL while it moves files.
            writer.Run("PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON;");
            if (writer.Number("PRAGMA user_version") == 0)
            {
                // In one step. Nobody may see a file that has its version but not yet all its tables,
                // not another process and not the next start after a power cut.
                using var step = writer.BeginTransaction();
                writer.Run(schema);
                step.Commit();
            }
            return new Database(path, writer, null);
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    /// <summary>Opens a file that another process writes. <paramref name="attach"/> can be read as "lib" in the same query.</summary>
    public static Database OpenToRead(string path, string? attach = null) => new(path, null, attach);

    static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        // Pooling is off because closing must really close: "Reset index" deletes the file.
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 10 }.ToString());
        db.Open();
        return db;
    }

    public T Read<T>(Func<SqliteConnection, T> work)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        if (!readers.TryTake(out var db))
        {
            db = Connect(path, SqliteOpenMode.ReadOnly);
            db.Run("PRAGMA mmap_size = 268435456;");
            // Also read-only, because it is opened the same way as the first file.
            if (attach is not null) db.Run("ATTACH DATABASE $1 AS lib", attach);
        }
        try
        {
            return work(db);
        }
        finally
        {
            if (closed) db.Dispose();
            else readers.Add(db);
        }
    }

    /// <summary>Runs <paramref name="work"/> as one step: all of it is saved, or nothing.</summary>
    public T Write<T>(Func<SqliteConnection, T> work)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        lock (writing)
        {
            using var step = writer!.BeginTransaction();
            var result = work(writer);
            step.Commit();
            return result;
        }
    }

    public void Write(Action<SqliteConnection> work) => Write(db => { work(db); return 0; });

    /// <summary>The same, and only returns when it would survive a power cut.</summary>
    public void WriteSafely(Action<SqliteConnection> work)
    {
        lock (writing)
        {
            writer!.Run("PRAGMA synchronous = FULL");
            try
            {
                Write(work);
            }
            finally
            {
                writer!.Run("PRAGMA synchronous = NORMAL");
            }
        }
    }

    public void Dispose()
    {
        lock (writing)
        {
            closed = true;
            writer?.Dispose();
        }
        while (readers.TryTake(out var db)) db.Dispose();
    }

    public static string Schema(System.Reflection.Assembly assembly, string name)
    {
        using var file = new StreamReader(assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not in the program."));
        return file.ReadToEnd();
    }

    /// <summary>
    /// Opens library.db. When a newer app brings new tables, add a step to <c>upgrades</c> below and
    /// raise user_version in contracts/library.sql.
    /// </summary>
    public static Database OpenLibrary(AppFolder app)
    {
        const int version = 2;
        string[] upgrades =
        [
            // The index is made again as well, and with it every preview.
            """
            ALTER TABLE items ADD COLUMN added TEXT NOT NULL DEFAULT '';
            ALTER TABLE items ADD COLUMN latitude REAL;
            ALTER TABLE items ADD COLUMN longitude REAL;
            CREATE INDEX items_added ON items (hidden, added DESC, id DESC);
            UPDATE items SET added = date, thumb_version = 0;
            ALTER TABLE albums ADD COLUMN position INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE albums ADD COLUMN cover_id INTEGER REFERENCES items (id) ON DELETE SET NULL;
            UPDATE albums SET position = (SELECT count(*) FROM albums b WHERE b.name < albums.name);
            """,
        ];
        var db = Open(app.LibraryDb, Schema(typeof(Database).Assembly, "library.sql"));
        var at = (int)db.Read(c => c.Number("PRAGMA user_version"));
        if (at > version)
        {
            db.Dispose();
            throw new IdigoException(ErrorCode.NotSupported, "Your library was made by a newer version of this app. Install the newest version to open it.");
        }
        if (at < version)
        {
            var copy = app.LibraryDb + ".bak";
            app.Delete(copy);
            db.writer!.Run("VACUUM INTO $1", copy);
            db.Write(c =>
            {
                for (; at < version; at++) c.Run(upgrades[at - 1]);
                c.Run($"PRAGMA user_version = {version}");
            });
        }
        return db;
    }
}
