using Idigo.Library;

namespace Idigo.Tests;

/// <summary>
/// Random deletes, restores and recycles, stopped at random steps as by a crash. After each stop the
/// recovery runs, and is stopped too. In the end every file must exist exactly once, where the database says.
/// </summary>
public sealed class SafetyRun
{
    sealed class Stopped : Exception;

    /// <summary>One character for each file that was put in the way, so that a later process knows how many there must be.</summary>
    readonly string notes;
    readonly Workspace w;
    readonly Random random;
    readonly int total;
    int operations, stops;

    public static void MakeFiles(Workspace w, int files)
    {
        for (var n = 0; n < files; n++) w.File($"{(n % 2 == 0 ? "home/pics" : "disk")}/{n % 7}/{n}.jpg", $"file {n}");
        w.Folders.Add([Path.Combine(w.Root, "home/pics"), Path.Combine(w.Root, "disk")]);
        w.ScanAll();
        File.WriteAllText(Path.Combine(w.Root, "notes.txt"), "");
        File.WriteAllText(Path.Combine(w.Root, "total.txt"), $"{files}");
    }

    /// <summary>Works on files that <see cref="MakeFiles"/> made, also in an earlier process.</summary>
    public SafetyRun(Workspace workspace, int seed)
    {
        (w, random) = (workspace, new Random(seed));
        total = int.Parse(File.ReadAllText(Path.Combine(w.Root, "total.txt")));
        notes = Path.Combine(w.Root, "notes.txt");
        // The process before this one may have been killed between the note and the file. Only the last one can be missing for that reason.
        var noted = (int)new FileInfo(notes).Length;
        if (noted > 0 && !Contents().Contains(Foreign(noted))) File.WriteAllText(notes, new string('.', noted - 1));
    }

    static string Foreign(int number) => $"someone else's file {number}";

    List<string> Contents() => [.. Directory.EnumerateFiles(w.Root, "*.jpg", SearchOption.AllDirectories).Select(File.ReadAllText)];

    public string Report => $"{operations} operations, {stops} forced stops, {new FileInfo(notes).Length} files put in the way. Nothing lost.";

    public void Go(int count)
    {
        for (var n = 0; n < count; n++, operations++)
        {
            w.Trash.Step = () => { if (random.NextDouble() < 0.12) throw new Stopped(); };
            try
            {
                One();
            }
            catch (Stopped)
            {
                stops++;
                Recover();
            }
            if (n % 100 == 0 || n == count - 1) Check();
            if (n % 250 == 0) w.ScanAll();
        }
    }

    /// <summary>One random operation.</summary>
    public void One()
    {
        var held = w.Trash.Ids;
        var live = w.List();
        var dice = random.NextDouble();
        if (dice < 0.5 && live.Count > 0)
        {
            w.Trash.Delete([.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => live[random.Next(live.Count)].Id)]);
        }
        else if (dice < 0.97 && held.Count > 0)
        {
            var id = held[random.Next(held.Count)];
            var original = w.Library.Read(db => db.First("SELECT original_path FROM trash WHERE item_id = $1", r => r.GetString(0), id))!;
            if (random.NextDouble() < 0.1 && !File.Exists(original))
            {
                File.AppendAllText(notes, ".");
                // In one step, so that a kill never leaves half a file.
                File.WriteAllText(original + ".new", Foreign((int)new FileInfo(notes).Length));
                File.Move(original + ".new", original);
            }
            w.Trash.Restore([id], keepBoth: random.NextDouble() < 0.7);
        }
        else if (held.Count > 0)
        {
            w.Trash.Recycle([held[random.Next(held.Count)]]);
        }
    }

    void Recover()
    {
        w.Trash.Step = () => { if (random.NextDouble() < 0.05) throw new Stopped(); };
        while (true)
        {
            try
            {
                w.Trash.Recover();
                return;
            }
            catch (Stopped)
            {
                stops++;
            }
        }
    }

    public void Check()
    {
        var content = Contents();
        var ours = content.Where(c => c.StartsWith("file ", StringComparison.Ordinal)).ToList();
        if (ours.Count != total || ours.Distinct().Count() != total) throw new InvalidOperationException($"{total - ours.Distinct().Count()} files lost, {ours.Count - ours.Distinct().Count()} copied.");
        var others = Enumerable.Range(1, (int)new FileInfo(notes).Length).Select(Foreign);
        if (!content.Except(ours).Order().SequenceEqual(others.Order())) throw new InvalidOperationException("A file that was in the way was overwritten.");
        foreach (var (path, held) in w.Library.Read(db => db.All(
            "SELECT coalesce(t.held_path, i.path), t.state FROM items i LEFT JOIN trash t ON t.item_id = i.id WHERE i.hidden < 2", r => (r.GetString(0), r.Text(1)))))
        {
            if (!File.Exists(path)) throw new InvalidOperationException($"The database says '{held ?? "shown"}', but the file is not there.");
        }
    }
}
