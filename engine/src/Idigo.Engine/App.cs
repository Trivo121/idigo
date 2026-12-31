using System.Text.Json;
using System.Text.RegularExpressions;
using Idigo.Contract;
using Idigo.Engine.Desktop;
using Idigo.Engine.Indexing;
using Idigo.Files;
using Idigo.Index;
using Idigo.Library;
using Idigo.Library.Scanning;
using Idigo.Search;

namespace Idigo.Engine;

/// <summary>Puts the parts together and answers every request in docs/CONTRACT.md.</summary>
sealed partial class App : IDisposable
{
    readonly AppFolder folder;
    readonly Dictionary<string, Func<JsonElement, object?>> answers = [];
    readonly SettingsFile settings;
    readonly PcLevel level = Pc.Level();
    readonly List<Throttle> throttles = [];
    readonly Action<string, object> send;

    readonly Database library;
    readonly Folders folders;
    readonly Items items;
    readonly Albums albums;
    readonly Trash trash;
    readonly FolderWatch watch;
    readonly SearchEngine search;
    readonly IndexerControl indexing;
    readonly ModelDownload model;
    readonly Timer daily;

    readonly Throttle libraryChanged, foldersChanged, albumsChanged, trashChanged, indexChanged, modelChanged;
    /// <summary>The most important reason since the last message.</summary>
    LibraryChange? reason;

    /// <summary>Set when the library cannot be opened. Then every request is answered with it.</summary>
    readonly IdigoException? broken;

    public App(AppFolder folder, Action<string, object> send, ModelDownload.Source? models = null)
    {
        (this.folder, this.send) = (folder, send);
        settings = new SettingsFile(folder);
        library = null!;
        try
        {
            library = Database.OpenLibrary(folder);
        }
        catch (Exception e) when (e is IdigoException or Microsoft.Data.Sqlite.SqliteException)
        {
            Log.Error("opening the library", e);
            broken = e as IdigoException ?? new IdigoException(ErrorCode.NotSupported,
                "The file with your library is damaged and can’t be opened. Your pictures are safe. To start again, rename library.db in the app’s data folder.");
            (folders, items, albums, trash, watch, search, indexing, model, daily) = (null!, null!, null!, null!, null!, null!, null!, null!, null!);
            (libraryChanged, foldersChanged, albumsChanged, trashChanged, indexChanged, modelChanged) = (null!, null!, null!, null!, null!, null!);
            return;
        }
        (folders, items, albums) = (new Folders(library), new Items(library), new Albums(library));
        var moving = new Lock();
        trash = new Trash(library, HeldFolders.ForThisUser(), RecycleBin.OfThisPc(), moving, TimeProvider.System);
        trash.Recover();

        var scanner = new Scanner(library, moving, Scanner.SystemFolders(folder));
        watch = new FolderWatch(library, folders, scanner);
        search = new SearchEngine(folder, library, items, TimeProvider.System);
        model = new ModelDownload(folder, models ?? ModelDownload.BuiltIn(), () => { modelChanged!.Poke(); indexing!.Reconsider(); });
        indexing = new IndexerControl(folder, library, search, () => settings.Now.Settings, () => model.Now.State == ModelState.Ready, () => watch.Scanning,
            factsCopied: () => Changed(LibraryChange.Updated), statusChanged: () => indexChanged!.Poke());

        libraryChanged = Every(500, "library.changed", () =>
        {
            var why = reason ?? LibraryChange.Updated;
            reason = null;
            return new { reason = why };
        });
        foldersChanged = Every(250, "folders.changed", ListFolders);
        albumsChanged = Every(250, "albums.changed", albums.List);
        trashChanged = Every(250, "trash.changed", () => new { count = trash.Count });
        indexChanged = Every(1000, "index.changed", () => indexing.Status);
        modelChanged = Every(250, "model.changed", () => model.Now);

        scanner.Changed = why =>
        {
            indexing.LibraryChanged();
            Changed(why);
            if (why == LibraryChange.Removed) albumsChanged.Poke();
        };
        watch.FoldersChanged = () => { foldersChanged.Poke(); indexing.Reconsider(); };

        AddAnswers();
        Desktop.Desktop.CleanUp(folder);
        watch.Start();
        indexing.Start(enabled: settings.Now.SetupDone);
        daily = new Timer(_ => RecycleOld(), null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));
    }

    Throttle Every(int milliseconds, string method, Func<object> value)
    {
        var throttle = new Throttle(TimeSpan.FromMilliseconds(milliseconds), () => send(method, value()));
        throttles.Add(throttle);
        return throttle;
    }

    void Changed(LibraryChange why)
    {
        // The page may wait a little before it shows new items, but not before it removes or changes some.
        if (reason is null or LibraryChange.Added) reason = why;
        libraryChanged.Poke();
    }

    public object? Answer(string method, JsonElement values)
    {
        if (broken is not null) throw broken;
        return answers.TryGetValue(method, out var answer) ? answer(values) : throw new IdigoException(ErrorCode.NotSupported, "This version of the app can’t do that yet.");
    }

    // ------------------------------------------------------------ requests

    sealed record Nothing;
    sealed record OneItem(long Id);
    sealed record ManyItems(long[] Ids, bool Value = false, bool KeepBoth = false);
    sealed record PageOfItems(ItemFilter Filter, int Offset = 0, int Limit = 0, int From = 0, int To = 0, GroupBy GroupBy = GroupBy.Month);
    sealed record AlbumPlaces(long[] Ids);
    sealed record AlbumCoverChoice(long Id, long ItemId);
    sealed record Link(string Url);
    sealed record SearchText(string Text, long Id = 0, string[]? IgnoredChips = null);
    sealed record AlbumChange(long Id = 0, string Name = "", long[]? ItemIds = null);
    sealed record FolderChange(long Id = 0, string[]? Paths = null, bool? Enabled = null, string[]? Excluded = null);
    enum HeldFiles { Restore, Recycle }
    sealed record DeleteAll(HeldFiles HeldFiles);
    sealed record Pause(bool Paused);

    void On<T>(string method, Func<T, object?> answer) =>
        answers[method] = values => answer((values.ValueKind == JsonValueKind.Undefined ? default : values.Deserialize<T>(Json.Options)) ?? throw new IdigoException(ErrorCode.Internal, "The request had no values."));

    void On(string method, Func<object?> answer) => answers[method] = _ => answer();

    void On<T>(string method, Action<T> work) => On<T>(method, values => { work(values); return null; });

    void AddAnswers()
    {
        On("app.getState", () => new AppState(ContractVersion.Current, typeof(App).Assembly.GetName().Version!.ToString(3), settings.Now.SetupDone, level, settings.Now.Settings));
        On("app.completeSetup", () =>
        {
            settings.Change(s => s with { SetupDone = true });
            indexing.Enable();
            return null;
        });
        On<DeleteAll>("app.deleteAllData", DeleteAllData);
        On("app.openStore", () => { Desktop.Desktop.OpenStoreForHeic(); return null; });
        On<Link>("app.openLink", l => Desktop.Desktop.OpenLink(l.Url));

        On("folders.suggest", Suggestions.List);
        On("folders.list", ListFolders);
        On<FolderChange>("folders.add", c =>
        {
            folders.Add(c.Paths ?? []);
            FoldersEdited(LibraryChange.Added);
            return ListFolders();
        });
        On<FolderChange>("folders.update", c =>
        {
            folders.Update(c.Id, c.Enabled, c.Excluded);
            FoldersEdited(LibraryChange.Updated);
            return ListFolders().First(f => f.Id == c.Id);
        });
        On<FolderChange>("folders.remove", c =>
        {
            folders.Remove(c.Id);
            FoldersEdited(LibraryChange.Removed);
        });

        On<PageOfItems>("timeline.get", p => items.Timeline(p.Filter, p.GroupBy));
        On<PageOfItems>("items.list", p =>
        {
            var page = items.List(p.Filter, p.Offset, p.Limit);
            indexing.NeedThumbnails([.. page.Where(i => i is { ThumbVersion: 0, Status: ItemStatus.Ok }).Take(100).Select(i => i.Id)]);
            return page;
        });
        On<PageOfItems>("items.ids", p => items.Ids(p.Filter, p.From, p.To));
        On<OneItem>("items.get", p => WithText(items.Get(p.Id)));
        On<ManyItems>("items.setFavourite", p =>
        {
            items.SetFavourite(p.Ids, p.Value);
            Changed(LibraryChange.Updated);
        });
        On<ManyItems>("items.delete", p => Moved(LibraryChange.Removed, DeleteItems(p.Ids)));
        On<ManyItems>("items.copy", p => Copy(p.Ids));
        On<OneItem>("items.open", p => Desktop.Desktop.Open(PathToOpen(p.Id, evenOnlineOnly: true)));
        On<OneItem>("items.reveal", p => Desktop.Desktop.Reveal(PathToOpen(p.Id, evenOnlineOnly: true)));
        On<ManyItems>("shell.getPaths", p => p.Ids.Select(id => items.Get(id).Path).Where(File.Exists).ToArray());
        On<OneItem>("shell.getMedia", p => Desktop.Desktop.MediaOf(folder, p.Id, PathToOpen(p.Id)));

        On("trash.list", trash.List);
        On<ManyItems>("trash.restore", p => Moved(LibraryChange.Added, trash.Restore(p.Ids, p.KeepBoth)));
        On<ManyItems>("trash.recycle", p => Moved(LibraryChange.Removed, trash.Recycle(p.Ids)));

        On("albums.list", albums.List);
        On<AlbumChange>("albums.create", c => AlbumEdited(albums.Create(c.Name, c.ItemIds ?? [])));
        On<AlbumChange>("albums.rename", c => AlbumEdited(albums.Rename(c.Id, c.Name)));
        On<AlbumChange>("albums.delete", c =>
        {
            albums.Delete(c.Id);
            albumsChanged.Poke();
        });
        On<AlbumChange>("albums.addItems", c => AlbumEdited(albums.AddItems(c.Id, c.ItemIds ?? []), itemsToo: true));
        On<AlbumChange>("albums.removeItems", c => AlbumEdited(albums.RemoveItems(c.Id, c.ItemIds ?? []), itemsToo: true));
        On<AlbumCoverChoice>("albums.setCover", c => AlbumEdited(albums.SetCover(c.Id, c.ItemId)));
        On<AlbumPlaces>("albums.reorder", c =>
        {
            albums.Reorder(c.Ids);
            albumsChanged.Poke();
            return albums.List();
        });

        On<SearchRequest>("search.run", r => search.Run(r, !settings.Now.Settings.PictureSearch ? PictureSearch.TurnedOff : model.Now.State == ModelState.Ready ? PictureSearch.Used : PictureSearch.NoModel));
        On("search.suggest", SuggestSearch);
        On<SearchText>("search.marks", s => search.Marks(s.Id, s.Text, s.IgnoredChips ?? []));
        On("search.recent", () => settings.Now.RecentSearches);
        On<SearchText>("search.remember", s => settings.Change(c => c with { RecentSearches = WithRecent(c.RecentSearches, s.Text.Trim()) }).RecentSearches);
        On("search.clearRecent", () => { settings.Change(c => c with { RecentSearches = [] }); return null; });

        On("index.getStatus", () => indexing.Status);
        On<Pause>("index.setPaused", p => indexing.SetPaused(p.Paused));
        On("index.listSkipped", () => search.Index?.Read(Jobs.Skipped) ?? []);
        On("index.retrySkipped", () => { indexing.RetrySkipped(); return null; });
        On("index.reset", () => { indexing.Reset(); return null; });

        On("model.get", () => model.Now);
        On("model.download", () => { model.Start(); return null; });
        On("model.pauseDownload", () => { model.Pause(); return null; });
        On("model.remove", () => { RemoveModel(); return null; });

        answers["settings.update"] = patch =>
        {
            var now = settings.Change(patch);
            send("settings.changed", now);
            if (!now.PictureSearch) search.ForgetPictures();
            indexing.Reconsider();
            return now;
        };
        On("storage.get", () => new StorageUse(SizeOf(folder.Thumbs), FilesInRoot("index.db*") + FilesInRoot("vectors-*.bin"), SizeOf(folder.Models), trash.Bytes, trash.Count));
    }

    List<Folder> ListFolders() => folders.List(watch.StatusOf);

    void FoldersEdited(LibraryChange why)
    {
        watch.Reload();
        indexing.LibraryChanged();
        foldersChanged.Poke();
        albumsChanged.Poke();
        Changed(why);
    }

    Album AlbumEdited(Album album, bool itemsToo = false)
    {
        albumsChanged.Poke();
        // The page may be showing this very album.
        if (itemsToo) Changed(LibraryChange.Updated);
        return album;
    }

    ActionResult Moved(LibraryChange why, ActionResult result)
    {
        if (result.Done.Count > 0)
        {
            indexing.LibraryChanged();
            Changed(why);
            trashChanged.Poke();
            albumsChanged.Poke();
            foldersChanged.Poke();
        }
        return result;
    }

    // ------------------------------------------------------------ items

    ActionResult DeleteItems(long[] ids)
    {
        var inOneDrive = !settings.Now.OneDriveNoticeShown && ids.Length > 0 && OneDriveFolders().ToList() is { Count: > 0 } clouds
            && items.PathsOf(ids).Any(p => clouds.Any(c => FolderPath.Contains(c, p)));
        var result = trash.Delete(ids);
        if (!inOneDrive || result.Done.Count == 0) return result;
        settings.Change(s => s with { OneDriveNoticeShown = true });
        return result with { Notice = "OneDrive removes deleted files from your other devices too. You can put them back from Recently Deleted for 30 days." };
    }

    static IEnumerable<string> OneDriveFolders() =>
        new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).OfType<string>().Where(p => p.Length > 0).Distinct();

    ActionResult Copy(long[] ids)
    {
        if (ids is [var only])
        {
            Desktop.Desktop.Copy([PathToOpen(only)]);
            return new ActionResult(ids, []);
        }
        var (files, failed) = (new Dictionary<long, string>(), new List<ActionFailure>());
        foreach (var id in ids)
        {
            try
            {
                files[id] = PathToOpen(id);
            }
            catch (IdigoException e)
            {
                failed.Add(new ActionFailure(id, e.Code, e.Message));
            }
        }
        if (files.Count > 0) Desktop.Desktop.Copy([.. files.Values]);
        return new ActionResult([.. files.Keys], failed);
    }

    string PathToOpen(long id, bool evenOnlineOnly = false)
    {
        var path = items.Get(id).Path;
        if (FileState.Of(path) is not { } state) throw Trash.Missing(path);
        if (state.OnlineOnly && !evenOnlineOnly) throw new IdigoException(ErrorCode.CloudOnly, "This file is only online. Open it first to download it.");
        return path;
    }

    ItemDetails WithText(ItemDetails item)
    {
        if (item.Kind == ItemKind.Video) return item with { Text = new RecognisedText(TextStatus.Skipped, []) };
        if (search.Index is not { } index) return item;
        return index.Read(db =>
        {
            var lines = db.All("SELECT text, x, y, width, height, tilt FROM text_lines WHERE item_id = $1 ORDER BY line",
                r => new TextLine(r.GetString(0), [r.GetDouble(1), r.GetDouble(2), r.GetDouble(3), r.GetDouble(4)], r.GetDouble(5) is not 0 and var tilt ? tilt : null), item.Id);
            var read = lines.Count > 0 || item.Status == ItemStatus.Ok && db.Number("SELECT count(*) FROM jobs WHERE item_id = $1 AND stage = 'text' AND state = 'done'", item.Id) > 0;
            return item with { Text = new RecognisedText(lines.Count > 0 ? TextStatus.Done : read ? TextStatus.None : TextStatus.Waiting, lines) };
        });
    }

    [GeneratedRegex(@"^\p{L}{4,12} \p{L}{4,12}$")]
    private static partial Regex TwoWords();

    /// <summary>Two words that stand on a line of their own in one of the newest pictures, such as a heading.</summary>
    string? SuggestSearch()
    {
        var newest = items.Ids(new ItemFilter(new View(ViewType.All)), 0, 500);
        return search.Index?.Read(db => db.All(
            "SELECT text FROM text_lines WHERE confidence > 0.97 AND item_id IN (SELECT value FROM json_each($1))", r => r.GetString(0), Sql.Ids(newest)))
            .Where(t => TwoWords().IsMatch(t)).GroupBy(t => t.ToLowerInvariant()).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
    }

    static string[] WithRecent(string[] recent, string text) =>
        text.Length < 2 ? recent : [.. recent.Where(r => !r.Equals(text, StringComparison.OrdinalIgnoreCase)).Prepend(text).Take(8)];

    // ------------------------------------------------------------ data

    void RecycleOld()
    {
        try
        {
            var before = trash.Count;
            trash.RecycleOld();
            if (trash.Count != before) trashChanged.Poke();
        }
        catch (Exception e)
        {
            Log.Error("emptying Recently Deleted", e);
        }
    }

    void RemoveModel()
    {
        search.ForgetPictures();
        model.Remove();
    }

    void DeleteAllData(DeleteAll choice)
    {
        // Held files first. If one cannot be moved, nothing is deleted, or the only trace of it would be lost.
        var held = trash.Ids;
        var result = choice.HeldFiles == HeldFiles.Restore ? trash.Restore(held, keepBoth: true) : trash.Recycle(held);
        if (result.Failed is [var first, ..])
        {
            Moved(LibraryChange.Added, result);
            throw new IdigoException(first.Reason, $"{result.Failed.Count} of the files in Recently Deleted couldn’t be moved, so no data was deleted. {first.Message}");
        }
        RemoveModel();
        indexing.Disable();
        library.Write(db => db.Run("DELETE FROM albums; DELETE FROM items; DELETE FROM sources;"));
        watch.Reload();
        indexing.Reset();
        Desktop.Desktop.CleanUp(folder);
        settings.Change(_ => new SettingsFile.Content());
        FoldersEdited(LibraryChange.Removed);
        trashChanged.Poke();
        send("settings.changed", settings.Now.Settings);
    }

    static long SizeOf(string path) => Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;

    long FilesInRoot(string pattern) => new DirectoryInfo(folder.Root).EnumerateFiles(pattern).Sum(f => f.Length);

    public void Dispose()
    {
        if (broken is not null) return;
        daily.Dispose();
        foreach (var throttle in throttles) throttle.Dispose();
        model.Dispose();
        indexing.Dispose();
        watch.Dispose();
        search.Dispose();
        library.Dispose();
    }
}
