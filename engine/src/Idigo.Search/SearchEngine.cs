using Idigo.Contract;
using Idigo.Index;
using Idigo.Library;
using Idigo.Vision;
using Microsoft.Data.Sqlite;

namespace Idigo.Search;

/// <summary>Finds items by the words in them, by their name, and by what they show.</summary>
public sealed class SearchEngine : IDisposable
{
    /// <summary>
    /// The least a picture must fit the words, and how much worse than the best one it may be. Single words
    /// score lower than sentences, which is why one limit is not enough. Good and bad matches overlap, so no
    /// values are perfect. docs/RESEARCH.md shows how they were found. Tune them with real pictures.
    /// </summary>
    const float LeastSimilarity = 0.065f, BelowBest = 0.04f;
    const int MostPictures = 300;
    /// <summary>The usual constant for merging two ranked lists.</summary>
    const double Merge = 60;

    static readonly TimeSpan KeepModel = TimeSpan.FromMinutes(5);

    readonly AppFolder app;
    readonly Database library;
    readonly Items items;
    readonly TimeProvider clock;
    readonly Lock opening = new(), picturing = new();
    readonly Timer unload;
    Database? index;
    WordModel? words;
    PictureVectors? vectors;
    int preparing;

    public SearchEngine(AppFolder app, Database library, Items items, TimeProvider clock)
    {
        (this.app, this.library, this.items, this.clock) = (app, library, items, clock);
        unload = new Timer(_ => ForgetPictures());
    }

    /// <summary>index.db for reading. Null until the indexer has made it.</summary>
    public Database? Index
    {
        get
        {
            lock (opening) return index ??= IndexDb.OpenToRead(app);
        }
    }

    /// <summary>Lets go of all files, so that they can be deleted.</summary>
    public void Close()
    {
        lock (opening)
        {
            index?.Dispose();
            index = null;
        }
        ForgetPictures();
    }

    /// <summary>Frees the memory of picture search: about 250 MB.</summary>
    public void ForgetPictures()
    {
        lock (picturing)
        {
            if (words is null && vectors is null) return;
            words?.Dispose();
            (words, vectors) = (null, null);
        }
        // .NET cleans up when it needs memory. A program that has nothing to do would keep all of it.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    /// <param name="pictures">Whether picture search is possible now, and if not, why.</param>
    public SearchResponse Run(SearchRequest request, PictureSearch pictures)
    {
        var query = QueryReader.Read(request.Text, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), request.IgnoredChips);
        ItemQuery Where()
        {
            var where = ItemQuery.From(request.Filter).Kinds(query.Kinds);
            foreach (var condition in query.Conditions) condition(where);
            return where;
        }
        if (query.Words.Count == 0 && query.Phrases.Count == 0)
        {
            // Only filters, such as "last week": show everything that fits, newest first.
            var all = query.Chips.Count == 0 ? [] : items.List(Where(), 0, request.Limit);
            return new SearchResponse([.. all.Select(i => new SearchHit(i, MatchReason.Name))], query.Chips, pictures == PictureSearch.Used ? PictureSearch.NotAsked : pictures);
        }

        if (request.Mode == SearchMode.Fast)
        {
            // The full search comes a moment later. Loading now saves that time.
            // Only once at a time: every letter typed comes here, and waiting threads would hold up the answers.
            if (pictures == PictureSearch.Used && Interlocked.Exchange(ref preparing, 1) == 0) ThreadPool.QueueUserWorkItem(_ => Prepare());
            pictures = PictureSearch.NotAsked;
        }

        var index = Index;
        var (byText, exact) = index is null ? ([], []) : index.Read(db => ByText(db, query, Where(), Math.Max(request.Limit, 300)));
        List<long> byPicture = [];
        // Words in quotes are asked for exactly, which a picture cannot answer.
        if (pictures == PictureSearch.Used && index is not null && query.Phrases.Count == 0) byPicture = ByPicture(index, string.Join(' ', query.Words), Where());

        var points = new Dictionary<long, double>();
        void Count(List<long> list)
        {
            for (var place = 0; place < list.Count; place++) points[list[place]] = points.GetValueOrDefault(list[place]) + 1 / (Merge + place + 1);
        }
        Count(byText);
        Count(byPicture);
        foreach (var id in exact) points[id] += 1;

        var best = points.OrderByDescending(p => p.Value).ThenByDescending(p => p.Key).Take(request.Limit).Select(p => p.Key).ToList();
        var snippets = index is null ? [] : index.Read(db => Snippets(db, best.Intersect(byText), [.. query.Phrases, .. query.Words]));
        var (inText, inPicture) = (byText.ToHashSet(), byPicture.ToHashSet());
        return new SearchResponse([.. items.ByIds(best).Select(i =>
        {
            var snippet = snippets.GetValueOrDefault(i.Id);
            var reason = snippet is not null ? inPicture.Contains(i.Id) ? MatchReason.Both : MatchReason.Text : inText.Contains(i.Id) ? MatchReason.Name : MatchReason.Picture;
            return new SearchHit(i, reason, snippet);
        })], query.Chips, pictures);
    }

    // ------------------------------------------------------------ words

    /// <summary>Always in quotes, so that no word is taken for a command such as AND.</summary>
    static string Quote(string text) => $"\"{text.Replace("\"", "\"\"")}\"";

    /// <summary>The best matches first, and which of them have the words next to each other.</summary>
    static (List<long> Found, List<long> Exact) ByText(SqliteConnection db, Query query, ItemQuery where, int limit)
    {
        List<long> Find(string table, string weights, string match, string? alsoInWords = null)
        {
            var number = where.Values.Length + 1;
            var also = string.IsNullOrEmpty(alsoInWords) ? "" : $"AND i.id IN (SELECT rowid FROM words WHERE words MATCH ${number + 1})";
            // CROSS JOIN makes SQLite start with the words. Otherwise it may start with every item of a year.
            return db.All($"""
                SELECT i.id FROM {table} t CROSS JOIN lib.items i ON i.id = t.rowid
                WHERE {table} MATCH ${number} AND {where.Sql.Replace("FROM sources", "FROM lib.sources").Replace("FROM album_items", "FROM lib.album_items")} {also}
                ORDER BY bm25({table}, {weights}), i.date DESC LIMIT {limit}
                """, r => r.GetInt64(0), [.. where.Values, match, alsoInWords]);
        }
        const string inWords = "1.0, 2.0, 0.5", inPieces = "1.0, 2.0";
        string[] phrases = [.. query.Phrases.Select(Quote)];
        string[] beginnings = [.. query.Words.Select(w => $"{Quote(w)} *")];

        // The words next to each other, as typed.
        var exact = query.Words.Count < 2 ? [] : Find("words", inWords, string.Join(" AND ", [.. phrases, $"{Quote(string.Join(' ', query.Words))} *"]));
        var found = exact.Union(Find("words", inWords, string.Join(" AND ", [.. phrases, .. beginnings]))).ToList();

        // In the middle of a word too. Text readers often join two words into one.
        var longer = query.Words.Where(w => w.Length >= 3).Select(Quote).ToArray();
        if (longer.Length > 0 && found.Count < limit)
        {
            var rest = string.Join(" AND ", [.. phrases, .. query.Words.Where(w => w.Length < 3).Select(w => $"{Quote(w)} *")]);
            found = [.. found.Union(Find("pieces", inPieces, string.Join(" AND ", longer), rest)).Take(limit)];
        }
        return (found, [.. exact.Where(found.Contains)]);
    }

    /// <summary>For each item the line that matches best. Items that match by name only are left out.</summary>
    static Dictionary<long, Snippet> Snippets(SqliteConnection db, IEnumerable<long> ids, string[] wanted)
    {
        var texts = db.All("SELECT item_id, text FROM documents WHERE text <> '' AND item_id IN (SELECT value FROM json_each($1))", r => (Id: r.GetInt64(0), Text: r.GetString(1)), Sql.Ids(ids));
        var result = new Dictionary<long, Snippet>();
        foreach (var (id, text) in texts) if (SnippetOf(text, wanted) is { } snippet) result[id] = snippet;
        return result;
    }

    internal static Snippet? SnippetOf(string text, string[] wanted)
    {
        // A result shows about 25 letters. The match must be among them.
        const int longest = 160, before = 12;
        var (best, most) = ("", new List<(int From, int To)>());
        foreach (var line in text.Split('\n'))
        {
            var low = line.ToLowerInvariant();
            var ranges = wanted.Select(w => (From: Place(low, w), w.Length)).Where(p => p.From >= 0).Select(p => (p.From, To: p.From + p.Length)).ToList();
            if (ranges.Count > most.Count) (best, most) = (line, ranges);
            if (most.Count == wanted.Length) break;
        }
        if (most.Count == 0) return null;

        var joined = Join(most);
        if (best.Length > longest || joined[0].From > before)
        {
            // Start a little before the first match, at the beginning of a word if there is one.
            var start = Math.Max(0, joined[0].From - before);
            if (start > 0 && best.IndexOf(' ', start, joined[0].From - start) is >= 0 and var space) start = space + 1;
            if (start > 0 && char.IsLowSurrogate(best[start])) start++;
            var end = Math.Min(best.Length, start + longest);
            if (end < best.Length && char.IsHighSurrogate(best[end - 1])) end--;
            best = (start > 0 ? "…" : "") + best[start..end] + (end < best.Length ? "…" : "");
            var moved = start > 0 ? start - 1 : 0;
            joined = [.. joined.Where(r => r.To <= end).Select(r => (r.From - moved, r.To - moved))];
        }
        return new Snippet(best, [.. joined.Select(r => new[] { r.From, r.To })]);
    }

    static List<(int From, int To)> Join(List<(int From, int To)> ranges)
    {
        ranges.Sort();
        var joined = new List<(int From, int To)>();
        foreach (var range in ranges)
        {
            if (joined.Count > 0 && range.From <= joined[^1].To) joined[^1] = (joined[^1].From, Math.Max(joined[^1].To, range.To));
            else joined.Add(range);
        }
        return joined;
    }

    /// <summary>Every place in one picture that the page should mark. Empty if the picture was found in another way.</summary>
    public List<Mark> Marks(long id, string text, string[] ignoredChips)
    {
        var query = QueryReader.Read(text, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), ignoredChips);
        string[] wanted = [.. query.Phrases, .. query.Words];
        if (wanted.Length == 0 || Index is not { } index) return [];
        var (lines, others) = index.Read(db => (
            db.All("SELECT text FROM text_lines WHERE item_id = $1 ORDER BY line", r => r.GetString(0).ToLowerInvariant(), id),
            db.First("SELECT name || char(10) || folder FROM documents WHERE item_id = $1", r => r.GetString(0).ToLowerInvariant(), id)));
        if (!wanted.All(w => lines.Any(l => l.Contains(w, StringComparison.Ordinal)) || others?.Contains(w, StringComparison.Ordinal) == true)) return [];

        var found = lines.ConvertAll(_ => new List<(int From, int To)>());
        foreach (var word in wanted)
        {
            var places = lines.SelectMany((line, n) => Places(line, word).Select(at => (Line: n, At: at, Begins: at == 0 || !char.IsLetterOrDigit(line[at - 1])))).ToList();
            // The middle of a word counts only where no word begins with it, as in the search itself.
            foreach (var p in places.Any(p => p.Begins) ? places.Where(p => p.Begins) : places) found[p.Line].Add((p.At, p.At + word.Length));
        }
        return [.. found.Select((ranges, n) => new Mark(n, [.. Join(ranges).Select(r => new[] { r.From, r.To })])).Where(m => m.Ranges.Length > 0)];
    }

    static IEnumerable<int> Places(string line, string word)
    {
        for (var at = line.IndexOf(word, StringComparison.Ordinal); at >= 0; at = line.IndexOf(word, at + word.Length, StringComparison.Ordinal)) yield return at;
    }

    /// <summary>Where a word is in the line, preferably at the beginning of a word. -1 if it is not there.</summary>
    static int Place(string line, string word)
    {
        var first = line.IndexOf(word, StringComparison.Ordinal);
        for (var at = first; at >= 0; at = line.IndexOf(word, at + 1, StringComparison.Ordinal))
            if (at == 0 || !char.IsLetterOrDigit(line[at - 1])) return at;
        return first;
    }

    // ------------------------------------------------------------ pictures

    void Prepare()
    {
        try
        {
            lock (picturing) Load();
        }
        catch (Exception e)
        {
            Log.Error("loading the word model", e);
        }
        finally
        {
            Interlocked.Exchange(ref preparing, 0);
        }
    }

    void Load()
    {
        words ??= new WordModel(Path.Combine(app.Models, SearchModels.WordsFileName), Path.Combine(app.Models, SearchModels.WordListFileName), Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
        if (Index is { } index)
        {
            try
            {
                (vectors ??= new PictureVectors()).Update(app, index);
            }
            catch (IOException)
            {
                // The indexer has just written the file again under a new name.
                (vectors = new PictureVectors()).Update(app, index);
            }
        }
        unload.Change(KeepModel, Timeout.InfiniteTimeSpan);
    }

    List<long> ByPicture(Database index, string text, ItemQuery where)
    {
        var possible = library.Read(db => db.All($"SELECT i.id FROM items i WHERE {where.Sql}", r => r.GetInt64(0), where.Values));
        lock (picturing)
        {
            Load();
            var all = vectors!.Compare(words!.Read(text), possible);
            var least = all.Length == 0 ? 0 : Math.Max(LeastSimilarity, all.Max(p => p.Similarity) - BelowBest);
            return [.. all.Where(p => p.Similarity >= least).OrderByDescending(p => p.Similarity).Take(MostPictures).Select(p => p.Item)];
        }
    }

    public void Dispose()
    {
        unload.Dispose();
        Close();
    }
}
