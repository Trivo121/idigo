using System.Text.Json;
using System.Text.Json.Nodes;
using Idigo.Contract;

namespace Idigo.Engine;

/// <summary>settings.json. Written to a new file first, so a crash never leaves half of it.</summary>
sealed class SettingsFile
{
    public sealed record Content
    {
        public bool SetupDone { get; init; }
        /// <summary>The user has read once what deleting means for files in OneDrive.</summary>
        public bool OneDriveNoticeShown { get; init; }
        /// <summary>Newest first.</summary>
        public string[] RecentSearches { get; init; } = [];
        public Settings Settings { get; init; } = new();
    }

    readonly AppFolder app;
    readonly Lock writing = new();

    public SettingsFile(AppFolder app)
    {
        this.app = app;
        try
        {
            Now = File.Exists(app.Settings) ? JsonSerializer.Deserialize<Content>(File.ReadAllText(app.Settings), Json.Options) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            Log.Error("reading settings.json", e);
            app.Replace(app.Settings, app.Settings + ".bad");
            // Someone who has settings has been through Setup.
            Now = new Content { SetupDone = true };
        }
    }

    public Content Now { get; private set; }

    public Content Change(Func<Content, Content> change)
    {
        lock (writing)
        {
            var next = change(Now);
            var file = app.Settings + ".new";
            using (var stream = File.Create(file))
            {
                JsonSerializer.Serialize(stream, next, Json.Options);
                stream.Flush(flushToDisk: true);
            }
            app.Replace(file, app.Settings);
            return Now = next;
        }
    }

    /// <summary>Changes only the settings that are in <paramref name="patch"/>.</summary>
    public Settings Change(JsonElement patch) => Change(content =>
    {
        var all = JsonSerializer.SerializeToNode(content.Settings, Json.Options)!.AsObject();
        foreach (var p in patch.EnumerateObject()) if (all.ContainsKey(p.Name)) all[p.Name] = JsonNode.Parse(p.Value.GetRawText());
        return content with { Settings = all.Deserialize<Settings>(Json.Options)! };
    }).Settings;
}
