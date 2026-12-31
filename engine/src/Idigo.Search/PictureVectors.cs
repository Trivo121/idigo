using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Idigo.Contract;
using Idigo.Index;
using Idigo.Library;
using Idigo.Vision;

namespace Idigo.Search;

/// <summary>The numbers of all pictures, in memory. 100,000 pictures take 77 MB.</summary>
sealed class PictureVectors
{
    const int Part = 4096;

    string? name;
    readonly Dictionary<long, int> places = [];
    float[] scales = [];
    sbyte[] numbers = [];
    long highest = -1;

    /// <summary>Reads what the indexer added since the last time.</summary>
    public void Update(AppFolder app, Database index) => index.Read(db =>
    {
        using var step = db.BeginTransaction(deferred: true);
        var current = VectorFile.CurrentName(db);
        if (current != name)
        {
            places.Clear();
            (name, highest) = (current, -1);
        }
        if (current is null) return 0;
        var added = db.All("SELECT item_id, slot FROM vectors WHERE slot > $1 ORDER BY slot", r => (Item: r.GetInt64(0), Slot: r.GetInt64(1)), highest);
        if (added.Count == 0) return 0;

        var first = (int)highest + 1;
        var count = (int)(added[^1].Slot + 1);
        if (scales.Length < count)
        {
            // Some room to grow, so that indexing does not copy everything each time.
            var room = count + count / 8 + 256;
            (scales, numbers) = (Larger(scales, room), Larger(numbers, room * SearchModels.Numbers));
        }
        using var file = new FileStream(Path.Combine(app.Root, current), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        VectorFile.Read(file, first, scales.AsSpan(first, count - first), numbers.AsSpan(first * SearchModels.Numbers));
        foreach (var (item, slot) in added) places[item] = (int)slot;
        highest = count - 1;
        return 0;
    });

    /// <summary>
    /// "Pinned" puts it apart from other large arrays. Next to them, .NET would see one big heap and let
    /// about 100 MB of used-up lists pile up before it cleans.
    /// </summary>
    static T[] Larger<T>(T[] old, int size)
    {
        var next = GC.AllocateUninitializedArray<T>(size, pinned: true);
        old.CopyTo(next, 0);
        return next;
    }

    /// <summary>How well each item fits, from -1 to 1. Items without numbers are left out.</summary>
    public (long Item, float Similarity)[] Compare(float[] words, List<long> items)
    {
        var found = new List<(long Item, int Place)>(items.Count);
        foreach (var item in items) if (places.TryGetValue(item, out var place)) found.Add((item, place));
        var result = new (long, float)[found.Count];
        Parallel.For(0, (found.Count + Part - 1) / Part, new ParallelOptions { MaxDegreeOfParallelism = 2 }, part =>
        {
            for (var i = part * Part; i < Math.Min(found.Count, (part + 1) * Part); i++)
            {
                var (item, place) = found[i];
                result[i] = (item, scales[place] * Multiply(words, numbers.AsSpan(place * SearchModels.Numbers, SearchModels.Numbers)));
            }
        });
        return result;
    }

    static float Multiply(ReadOnlySpan<float> a, ReadOnlySpan<sbyte> b)
    {
        // 32 numbers at a time, in four sums, so the processor does not wait for one sum to be ready.
        Vector256<float> s0 = default, s1 = default, s2 = default, s3 = default;
        ref var x = ref MemoryMarshal.GetReference(a);
        ref var y = ref MemoryMarshal.GetReference(b);
        for (nuint i = 0; i < SearchModels.Numbers; i += 32)
        {
            var (low, high) = Vector256.Widen(Vector256.LoadUnsafe(ref y, i));
            var (n0, n1) = Vector256.Widen(low);
            var (n2, n3) = Vector256.Widen(high);
            s0 += Vector256.LoadUnsafe(ref x, i) * Vector256.ConvertToSingle(n0);
            s1 += Vector256.LoadUnsafe(ref x, i + 8) * Vector256.ConvertToSingle(n1);
            s2 += Vector256.LoadUnsafe(ref x, i + 16) * Vector256.ConvertToSingle(n2);
            s3 += Vector256.LoadUnsafe(ref x, i + 24) * Vector256.ConvertToSingle(n3);
        }
        return Vector256.Sum(s0 + s1 + s2 + s3);
    }
}
