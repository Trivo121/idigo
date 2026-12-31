using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Idigo.Contract;
using Idigo.Vision;

namespace Idigo.Engine.Indexing;

/// <summary>
/// Fetches the search model when the user asks for it. A file gets its final name only after its
/// checksum was right, so a file that is there is complete.
/// </summary>
sealed class ModelDownload : IDisposable
{
    public sealed record ModelFile(string Name, long Bytes, string Sha256);
    public sealed record Source(string Address, ModelFile[] Files);

    readonly AppFolder app;
    readonly string address;
    readonly ModelFile[] files;
    readonly Action changed;
    readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(30) };
    readonly Lock state = new();
    CancellationTokenSource? running;
    Task work = Task.CompletedTask;

    /// <summary>The address, sizes and checksums are part of the program, so no server is asked for them.</summary>
    public static Source BuiltIn()
    {
        using var file = typeof(ModelDownload).Assembly.GetManifestResourceStream("models.json")!;
        return JsonSerializer.Deserialize<Source>(file, Json.Options)!;
    }

    public ModelDownload(AppFolder app, Source source, Action changed)
    {
        (this.app, address, this.changed) = (app, source.Address, changed);
        // Only one of the two picture models, depending on the processor.
        string[] needed = [SearchModels.PictureFileName, SearchModels.WordsFileName, SearchModels.WordListFileName];
        files = [.. source.Files.Where(f => needed.Contains(f.Name))];
        var here = Here();
        Now = new ModelStatus(files.All(f => File.Exists(PathOf(f))) ? ModelState.Ready : here > 0 ? ModelState.Paused : ModelState.NotInstalled, files.Sum(f => f.Bytes), here);
    }

    public ModelStatus Now { get; private set; }

    string PathOf(ModelFile file) => Path.Combine(app.Models, file.Name);

    /// <summary>What was downloaded so far, also in earlier runs.</summary>
    long Here() => files.Sum(f => File.Exists(PathOf(f)) ? f.Bytes : new FileInfo(PathOf(f) + ".part") is { Exists: true } part ? Math.Min(part.Length, f.Bytes) : 0);

    void Set(ModelState next, string? message = null)
    {
        Now = Now with { State = next, DownloadedBytes = next == ModelState.Ready ? Now.SizeBytes : Here(), Message = message };
        changed();
    }

    public void Start()
    {
        lock (state)
        {
            if (Now.State == ModelState.Ready || running is not null) return;
            if (address.Length == 0)
            {
                Set(ModelState.Failed, "The search model isn’t available for download in this version yet.");
                return;
            }
            var missing = Now.SizeBytes - Here();
            if (new DriveInfo(app.Root).AvailableFreeSpace < missing * 2)
            {
                Set(ModelState.Failed, $"There is not enough space for the search model. Free up {missing * 2 / 1_000_000} MB and try again.");
                return;
            }
            running = new CancellationTokenSource();
            Set(ModelState.Downloading);
            work = Run(running);
        }
    }

    public void Pause()
    {
        lock (state)
        {
            if (running is null) return;
            running.Cancel();
            running = null;
            Set(ModelState.Paused);
        }
    }

    public void Remove()
    {
        lock (state)
        {
            running?.Cancel();
            running = null;
        }
        // It may still have a file open. Not while holding the lock, because it may be waiting for that.
        work.Wait(TimeSpan.FromSeconds(5));
        lock (state)
        {
            app.DeleteFolder(app.Models);
            Set(ModelState.NotInstalled);
        }
    }

    async Task Run(CancellationTokenSource own)
    {
        ModelState result;
        string? message = null;
        try
        {
            Directory.CreateDirectory(app.Models);
            foreach (var file in files) if (!File.Exists(PathOf(file))) await Fetch(file, own.Token);
            result = ModelState.Ready;
        }
        catch (OperationCanceledException) when (own.IsCancellationRequested)
        {
            return;
        }
        catch (Exception e)
        {
            Log.Error("downloading the model", e);
            (result, message) = (ModelState.Failed, e switch
            {
                InvalidDataException => "The downloaded file was damaged. Try again.",
                HttpRequestException { InnerException: SocketException } => "No internet connection. Connect and try again. The download continues where it stopped.",
                HttpRequestException { StatusCode: { } } => "The server didn’t send the search model. Try again later.",
                IOException when (e.HResult & 0xFFFF) is 112 or 39 => "There is not enough space for the search model. Free up some space and try again.",
                _ => "The download stopped. Try again. It continues where it stopped.",
            });
        }
        lock (state)
        {
            if (running != own) return;
            running = null;
            Set(result, message);
        }
    }

    async Task Fetch(ModelFile file, CancellationToken stop)
    {
        var path = PathOf(file) + ".part";
        using (var to = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite))
        {
            if (to.Length > file.Bytes) to.SetLength(0);
            for (var attempt = 1; to.Length < file.Bytes; attempt++)
            {
                var before = to.Length;
                try
                {
                    await FetchRest(file, to, stop);
                }
                catch (Exception e) when (e is HttpRequestException { StatusCode: null } or IOException { HResult: not (unchecked((int)0x80070070) or unchecked((int)0x80070027)) } or TaskCanceledException && !stop.IsCancellationRequested)
                {
                    // A short loss of the connection. Any progress counts as a new beginning.
                    if (to.Length > before) attempt = 0;
                    if (attempt >= 4) throw;
                    await Task.Delay(TimeSpan.FromSeconds(1 << attempt), stop);
                }
            }
            Set(ModelState.Checking);
            to.Position = 0;
            var sum = Convert.ToHexStringLower(await SHA256.HashDataAsync(to, stop));
            if (sum != file.Sha256) to.SetLength(0);
            if (sum != file.Sha256) throw new InvalidDataException();
            to.Flush(flushToDisk: true);
        }
        app.Replace(path, PathOf(file));
        Set(ModelState.Downloading);
    }

    async Task FetchRest(ModelFile file, FileStream to, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address + file.Name);
        if (to.Length > 0) request.Headers.Range = new RangeHeaderValue(to.Length, null);
        using var answer = await web.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
        answer.EnsureSuccessStatusCode();
        // A server that does not know ranges sends everything again.
        if (answer.StatusCode != HttpStatusCode.PartialContent) to.SetLength(0);
        to.Position = to.Length;
        using var from = await answer.Content.ReadAsStreamAsync(stop);
        var buffer = new byte[1 << 16];
        var told = Environment.TickCount64;
        while (true)
        {
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop);
            silence.CancelAfter(web.Timeout);
            var count = await from.ReadAsync(buffer, silence.Token);
            if (count == 0) break;
            if (to.Length + count > file.Bytes) throw new InvalidDataException();
            await to.WriteAsync(buffer.AsMemory(0, count), stop);
            if (Environment.TickCount64 - told < 250) continue;
            told = Environment.TickCount64;
            await to.FlushAsync(stop);
            lock (state) if (running?.Token == stop) Set(ModelState.Downloading);
        }
        if (to.Length < file.Bytes) throw new IOException("The connection ended early.");
    }

    public void Dispose()
    {
        lock (state) running?.Cancel();
        work.Wait(TimeSpan.FromSeconds(1));
        web.Dispose();
    }
}
