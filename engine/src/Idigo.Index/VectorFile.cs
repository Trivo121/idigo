using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Idigo.Contract;
using Idigo.Library;
using Idigo.Vision;

namespace Idigo.Index;

/// <summary>
/// The numbers of all pictures, one record after the other. A record is only ever added at the end. It
/// counts once its place is in the table "vectors", so a half-written record is never read.
/// </summary>
public static class VectorFile
{
    public const int Header = 64, Record = 4 + SearchModels.Numbers;

    static readonly byte[] Start = MakeStart();

    static byte[] MakeStart()
    {
        var header = new byte[Header];
        "IDIGOVEC"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), 1);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), SearchModels.Numbers);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), SearchModels.Version);
        return header;
    }

    /// <summary>One byte per number, and a scale. It takes a quarter of the space and finds the same pictures.</summary>
    public static byte[] Pack(float[] numbers)
    {
        var record = new byte[Record];
        var scale = Math.Max(numbers.Max(Math.Abs) / 127, float.Epsilon);
        BinaryPrimitives.WriteSingleLittleEndian(record, scale);
        for (var i = 0; i < numbers.Length; i++) record[4 + i] = (byte)(sbyte)MathF.Round(numbers[i] / scale);
        return record;
    }

    public static bool HasRightStart(FileStream file)
    {
        Span<byte> start = stackalloc byte[Header];
        file.Position = 0;
        return file.ReadAtLeast(start, Header, throwOnEndOfStream: false) == Header && start.SequenceEqual(Start);
    }

    /// <summary>Which file is in use. Its name changes when it is written again without gaps.</summary>
    public static string? CurrentName(Microsoft.Data.Sqlite.SqliteConnection index) =>
        index.First("SELECT value FROM meta WHERE key = 'vectors'", r => r.GetString(0));

    /// <summary>The indexer's side.</summary>
    public sealed class Writer : IDisposable
    {
        readonly AppFolder app;
        readonly Database index;
        FileStream file;

        public Writer(AppFolder app, Database index)
        {
            (this.app, this.index) = (app, index);
            var name = index.Read(CurrentName);
            // Files of an earlier run that stopped while writing a new one.
            foreach (var other in Directory.EnumerateFiles(app.Root, "vectors-*.bin")) if (Path.GetFileName(other) != name) app.Delete(other);

            file = Open(name ?? "vectors-1.bin");
            var records = (file.Length - Header) / Record;
            if (name is not null && HasRightStart(file) && index.Read(db => db.Number("SELECT coalesce(max(slot), -1) FROM vectors")) < records)
            {
                // The end may hold half a record after a crash.
                file.SetLength(Header + records * Record);
                ForgetEmptyRecords(records);
                return;
            }
            // New, made by another model, or cut off by a power cut: look at every picture again.
            file.SetLength(0);
            file.Write(Start);
            file.Flush(flushToDisk: true);
            index.Write(db =>
            {
                db.Run("DELETE FROM vectors");
                db.Run("DELETE FROM jobs WHERE stage = 'picture'");
                db.Run("INSERT OR REPLACE INTO meta VALUES ('vectors', $1)", Path.GetFileName(file.Name));
            });
        }

        /// <summary>
        /// After a power cut the newest records can be all zeros, although their places were saved. Those
        /// pictures are looked at again.
        /// </summary>
        void ForgetEmptyRecords(long records)
        {
            const int newest = 5000;
            var first = Math.Max(0, records - newest);
            var (scales, numbers) = (new float[records - first], new sbyte[(records - first) * SearchModels.Numbers]);
            Read(file, first, scales, numbers);
            var empty = Enumerable.Range(0, scales.Length).Where(i => !(scales[i] > 0)).Select(i => first + i).ToList();
            if (empty.Count == 0) return;
            index.Write(db =>
            {
                db.Run("DELETE FROM jobs WHERE stage = 'picture' AND item_id IN (SELECT item_id FROM vectors WHERE slot IN (SELECT value FROM json_each($1)))", Sql.Ids(empty));
                db.Run("DELETE FROM vectors WHERE slot IN (SELECT value FROM json_each($1))", Sql.Ids(empty));
            });
        }

        FileStream Open(string name) => new(Path.Combine(app.Root, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        /// <summary>Adds a record and returns its place. The caller writes the place into "vectors" next.</summary>
        public long Add(float[] numbers)
        {
            file.Position = Header + (file.Length - Header) / Record * Record;
            var slot = (file.Position - Header) / Record;
            file.Write(Pack(numbers));
            file.Flush();
            return slot;
        }

        /// <summary>Writes the file again without the records nobody uses, when they are more than a quarter.</summary>
        public void CloseGaps()
        {
            var used = index.Read(db => db.Number("SELECT count(*) FROM vectors"));
            var all = (file.Length - Header) / Record;
            if (all < 1000 || used > all * 3 / 4) return;

            var old = file;
            var next = Open($"vectors-{long.Parse(Path.GetFileNameWithoutExtension(old.Name)["vectors-".Length..]) + 1}.bin");
            next.SetLength(0);
            next.Write(Start);
            var record = new byte[Record];
            var places = index.Read(db => db.All("SELECT item_id, slot FROM vectors ORDER BY slot", r => (Item: r.GetInt64(0), Slot: r.GetInt64(1))));
            foreach (var (_, slot) in places)
            {
                old.Position = Header + slot * Record;
                old.ReadExactly(record);
                next.Write(record);
            }
            next.Flush(flushToDisk: true);
            index.Write(db =>
            {
                db.Run("DELETE FROM vectors");
                using var add = db.CreateCommand();
                add.CommandText = "INSERT INTO vectors VALUES ($item, $slot)";
                var (item, place) = (add.Parameters.Add("$item", Microsoft.Data.Sqlite.SqliteType.Integer), add.Parameters.Add("$slot", Microsoft.Data.Sqlite.SqliteType.Integer));
                for (var i = 0; i < places.Count; i++)
                {
                    (item.Value, place.Value) = (places[i].Item, (long)i);
                    add.ExecuteNonQuery();
                }
                db.Run("UPDATE meta SET value = $1 WHERE key = 'vectors'", Path.GetFileName(next.Name));
            });
            (file, var oldName) = (next, old.Name);
            old.Dispose();
            // The engine may still be reading the old file. Then it goes at the next start.
            try { app.Delete(oldName); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public void Dispose() => file.Dispose();
    }

    /// <summary>Reads records from <paramref name="slot"/> on into the two lists.</summary>
    public static void Read(FileStream file, long slot, Span<float> scales, Span<sbyte> numbers)
    {
        file.Position = Header + slot * Record;
        var record = new byte[Record];
        for (var i = 0; i < scales.Length; i++)
        {
            file.ReadExactly(record);
            scales[i] = BinaryPrimitives.ReadSingleLittleEndian(record);
            MemoryMarshal.Cast<byte, sbyte>(record.AsSpan(4)).CopyTo(numbers[(i * SearchModels.Numbers)..]);
        }
    }
}
