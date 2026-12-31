using Idigo.Contract;
using Idigo.Library;
using Idigo.Vision;
using Microsoft.Data.Sqlite;

namespace Idigo.Index;

/// <summary>
/// What must be done for an item. Read: facts and thumbnail. Picture: numbers for picture search.
/// Text: recognised text. Text2: a careful second reading of difficult pages.
/// </summary>
public enum Stage { Read, Picture, Text, Text2 }

public sealed record Job(long Id, string Path, ItemKind Kind, int Content);

/// <summary>
/// There is no list of waiting jobs. The question is always the same: which items have a stage that is
/// not finished for their present content and the present model? So a changed file, a new model, a
/// reset and a lost message need no code of their own.
/// </summary>
public static class Jobs
{
    public const int MostAttempts = 3;

    static int VersionOf(Stage stage) => stage switch { Stage.Read => 1, Stage.Picture => SearchModels.Version, _ => OcrReader.Version };

    static string Finished(Stage stage) =>
        $"EXISTS (SELECT 1 FROM jobs j WHERE j.item_id = i.id AND j.stage = '{Json.NameOf(stage)}' AND j.content_version = i.content_version AND j.stage_version = {VersionOf(stage)} AND j.state IN ('done', 'skipped'))";

    static readonly string CanBeRead = $"{ItemQuery.Shown.Replace("FROM sources", "FROM lib.sources")} AND i.status NOT IN ('missing', 'cloud')";

    static string Waiting(Stage stage) => $"{CanBeRead} AND NOT {Finished(stage)}";

    /// <summary>The next items for a stage, newest first. Screenshots come first for text, because they have most of it.</summary>
    public static List<Job> Next(SqliteConnection db, Stage stage, int count, IEnumerable<long>? only = null)
    {
        var before = stage switch { Stage.Read => "", Stage.Text2 => $" AND {Finished(Stage.Text)}", _ => $" AND {Finished(Stage.Read)}" };
        var these = only is null ? "" : " AND i.id IN (SELECT value FROM json_each($2))";
        return db.All($"""
            SELECT i.id, i.path, i.kind, i.content_version FROM lib.items i
            WHERE {Waiting(stage)}{before}{these}
              AND NOT EXISTS (SELECT 1 FROM jobs r WHERE r.item_id = i.id AND r.stage = '{Json.NameOf(stage)}' AND r.retry_after > $1)
            ORDER BY {(stage is Stage.Text or Stage.Text2 ? "i.kind <> 'screenshot', " : "")}i.date DESC, i.id DESC LIMIT {count}
            """, r => new Job(r.GetInt64(0), r.GetString(1), Json.Parse<ItemKind>(r.GetString(2)), r.GetInt32(3)), Now(), Sql.Ids(only ?? []));
    }

    public sealed record Counts(int Total, int TextWaiting, int PictureWaiting, int PictureReady, int Skipped);

    /// <summary>For the progress shown to the user.</summary>
    public static Counts Count(SqliteConnection db) => db.First($"""
        SELECT count(*),
          coalesce(sum({Waiting(Stage.Text)}), 0),
          coalesce(sum({Waiting(Stage.Picture)}), 0),
          coalesce(sum(EXISTS (SELECT 1 FROM vectors v WHERE v.item_id = i.id)), 0),
          coalesce(sum(EXISTS (SELECT 1 FROM jobs j WHERE j.item_id = i.id AND j.state = 'skipped' AND j.content_version = i.content_version)), 0)
        FROM lib.items i WHERE {ItemQuery.Shown.Replace("FROM sources", "FROM lib.sources")}
        """, r => new Counts(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4)))!;

    public static List<SkippedFile> Skipped(SqliteConnection db) => db.All($"""
        SELECT i.id, i.path, min(j.stage), j.error FROM jobs j JOIN lib.items i ON i.id = j.item_id
        WHERE j.state = 'skipped' AND j.content_version = i.content_version AND i.hidden = 0 GROUP BY i.id ORDER BY i.date DESC
        """, r => new SkippedFile(r.GetInt64(0), r.GetString(1), r.GetString(2) == "text2" ? "text" : r.GetString(2), r.Text(3) ?? ""));

    // ------------------------------------------------------------ for the indexer only

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Written before the file is opened. If the program dies now, this row says which file it was.</summary>
    public static void Start(SqliteConnection db, Job job, Stage stage) => db.Run("""
        INSERT INTO jobs (item_id, stage, content_version, stage_version, state) VALUES ($1, $2, $3, $4, 'started')
        ON CONFLICT DO UPDATE SET state = 'started',
          attempts = CASE WHEN content_version = $3 AND stage_version = $4 THEN attempts ELSE 0 END, content_version = $3, stage_version = $4
        """, job.Id, Json.NameOf(stage), job.Content, VersionOf(stage));

    public static void Done(SqliteConnection db, Job job, Stage stage) => db.Run(
        "INSERT OR REPLACE INTO jobs (item_id, stage, content_version, stage_version, state) VALUES ($1, $2, $3, $4, 'done')", job.Id, Json.NameOf(stage), job.Content, VersionOf(stage));

    /// <summary>Notes a failed attempt, and whether there will be another one.</summary>
    public static bool Failed(SqliteConnection db, long id, Stage stage, string message)
    {
        var name = Json.NameOf(stage);
        // After 5 seconds, then after a minute: another program may be using the file.
        db.Run($"""
            UPDATE jobs SET attempts = attempts + 1, error = $3, state = CASE WHEN attempts + 1 >= {MostAttempts} THEN 'skipped' ELSE 'failed' END,
              retry_after = $4 + CASE attempts WHEN 0 THEN 5 ELSE 60 END
            WHERE item_id = $1 AND stage = $2
            """, id, name, message, Now());
        return db.Number("SELECT attempts FROM jobs WHERE item_id = $1 AND stage = $2", id, name) < MostAttempts;
    }

    /// <summary>The file could not be reached. That is not the file's fault, so it does not count as an attempt.</summary>
    public static void Later(SqliteConnection db, long id, Stage stage, int seconds) =>
        db.Run("UPDATE jobs SET state = 'failed', retry_after = $1 WHERE item_id = $2 AND stage = $3", Now() + seconds, id, Json.NameOf(stage));

    /// <summary>How long the indexer can sleep before a file that failed gets its next chance.</summary>
    public static TimeSpan UntilNextTry(SqliteConnection db)
    {
        var next = db.Number("SELECT coalesce(min(retry_after), 0) FROM jobs WHERE state = 'failed' AND retry_after > $1", Now());
        return next == 0 ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(Math.Min(600, next - Now() + 1));
    }

    /// <summary>Files that were open when the indexer died. Without this, one bad file could stop it again and again.</summary>
    public static List<(long Id, Stage Stage)> Interrupted(SqliteConnection db) =>
        db.All("SELECT item_id, stage FROM jobs WHERE state = 'started'", r => (r.GetInt64(0), Json.Parse<Stage>(r.GetString(1))));
}
