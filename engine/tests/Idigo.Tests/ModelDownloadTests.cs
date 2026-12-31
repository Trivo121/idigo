using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Idigo.Contract;
using Idigo.Engine.Indexing;
using Idigo.Vision;

namespace Idigo.Tests;

[TestClass]
public sealed class ModelDownloadTests
{
    /// <summary>A small web server that can behave badly.</summary>
    sealed class Server : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly Dictionary<string, byte[]> files;
        public readonly List<string> Ranges = [];
        public bool KnowsRanges = true;
        /// <summary>Ends each answer after this many bytes.</summary>
        public int CutAfter = int.MaxValue;
        /// <summary>Sends nothing more after this many bytes, until the other side hangs up.</summary>
        public int HoldAfter = int.MaxValue;
        public int Status = 200;

        public Server(Dictionary<string, byte[]> files)
        {
            this.files = files;
            listener.Start();
            _ = Listen();
        }

        public string Address => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";

        async Task Listen()
        {
            while (true)
            {
                TcpClient call;
                try { call = await listener.AcceptTcpClientAsync(); } catch (Exception e) when (e is SocketException or ObjectDisposedException) { return; }
                _ = Task.Run(() => Serve(call));
            }
        }

        void Serve(TcpClient call)
        {
            using var _ = call;
            try
            {
                var stream = call.GetStream();
                var asked = new StreamReader(stream);
                var file = files[asked.ReadLine()!.Split(' ')[1].TrimStart('/')];
                string? range = null;
                while (asked.ReadLine() is { Length: > 0 } line) if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)) range = line["Range:".Length..].Trim();
                lock (Ranges) Ranges.Add(range ?? "");
                var from = KnowsRanges && range is not null ? int.Parse(range["bytes=".Length..^1]) : 0;
                stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {(Status != 200 ? Status : from > 0 ? 206 : 200)} -\r\nContent-Length: {file.Length - from}\r\nConnection: close\r\n\r\n"));
                var end = (int)Math.Min(file.Length, (long)from + CutAfter);
                for (var at = from; at < end; at += 1 << 16)
                {
                    stream.Write(file, at, Math.Min(1 << 16, end - at));
                    if (at >= HoldAfter) stream.ReadByte();
                }
            }
            catch (IOException) { }
        }

        public void Dispose() => listener.Stop();
    }

    readonly Workspace w = new();
    readonly Dictionary<string, byte[]> files = new();
    ModelDownload.Source source = null!;
    readonly List<ModelStatus> seen = [];

    [TestInitialize]
    public void MakeFiles()
    {
        var random = new Random(3);
        foreach (var (name, size) in new[] { (SearchModels.PictureFileName, 700_000), (SearchModels.WordsFileName, 900_001), (SearchModels.WordListFileName, 1000) })
            random.NextBytes(files[name] = new byte[size]);
        source = new("", [.. files.Select(f => new ModelDownload.ModelFile(f.Key, f.Value.Length, Convert.ToHexStringLower(SHA256.HashData(f.Value)))), new("not-for-this-pc.onnx", 5, "")]);
    }

    [TestCleanup]
    public void CleanUp() => w.Dispose();

    ModelDownload Open(Server server)
    {
        ModelDownload? made = null;
        return made = new ModelDownload(w.App, source with { Address = server.Address }, () => { lock (seen) if (made is not null) seen.Add(made.Now); });
    }

    static void Until(ModelDownload model, params ModelState[] states)
    {
        for (var clock = Stopwatch.StartNew(); !states.Contains(model.Now.State); Thread.Sleep(20)) if (clock.Elapsed.TotalSeconds > 20) Assert.Fail($"Still {model.Now}");
    }

    void MustBeComplete()
    {
        foreach (var (name, bytes) in files) CollectionAssert.AreEqual(bytes, File.ReadAllBytes(Path.Combine(w.App.Models, name)));
        Assert.HasCount(files.Count, Directory.GetFiles(w.App.Models));
    }

    [TestMethod]
    public void DownloadsOnlyWhatThisPcNeeds()
    {
        using var server = new Server(files);
        using var model = Open(server);
        Assert.AreEqual(new ModelStatus(ModelState.NotInstalled, 1_601_001, 0), model.Now);
        model.Start();
        Until(model, ModelState.Ready);
        MustBeComplete();
        Assert.AreEqual(model.Now.SizeBytes, model.Now.DownloadedBytes);
        lock (seen) Assert.IsTrue(seen.Any(s => s.State == ModelState.Checking));
        using var again = Open(server);
        Assert.AreEqual(ModelState.Ready, again.Now.State);
        again.Remove();
        Assert.AreEqual(ModelState.NotInstalled, again.Now.State);
        Assert.IsFalse(Directory.Exists(w.App.Models));
    }

    [TestMethod]
    public void ContinuesAfterAPauseAndARestart()
    {
        using var server = new Server(files) { HoldAfter = 200_000 };
        // The first file is always unfinished then, however busy this PC is.
        var part = Path.Combine(w.App.Models, SearchModels.PictureFileName + ".part");
        void UntilHalf()
        {
            for (var clock = Stopwatch.StartNew(); new FileInfo(part) is not { Exists: true, Length: > 200_000 }; Thread.Sleep(20)) if (clock.Elapsed.TotalSeconds > 20) Assert.Fail("Nothing arrived.");
        }
        long before;
        using (var model = Open(server))
        {
            model.Start();
            UntilHalf();
            model.Pause();
            before = model.Now.DownloadedBytes;
            Assert.AreEqual(ModelState.Paused, model.Now.State);
            Assert.IsGreaterThan(100_000, before);
        }
        // Removing it in the middle of a download leaves nothing behind.
        using (var model = Open(server))
        {
            var kept = Path.Combine(w.App.Root, "kept");
            Directory.Move(w.App.Models, kept);
            model.Start();
            UntilHalf();
            model.Remove();
            Assert.AreEqual((ModelState.NotInstalled, 0L), (model.Now.State, model.Now.DownloadedBytes));
            Assert.IsFalse(Directory.Exists(w.App.Models));
            Directory.Move(kept, w.App.Models);
        }
        server.HoldAfter = int.MaxValue;
        var half = new FileInfo(part).Length;
        using var next = Open(server);
        Assert.AreEqual(ModelState.Paused, next.Now.State);
        Assert.IsGreaterThanOrEqualTo(before, next.Now.DownloadedBytes);
        next.Start();
        Until(next, ModelState.Ready);
        MustBeComplete();
        CollectionAssert.Contains(server.Ranges, $"bytes={half}-");
    }

    [TestMethod]
    public void SurvivesABadConnectionAndASimpleServer()
    {
        using (var server = new Server(files) { CutAfter = 300_000 })
        using (var model = Open(server))
        {
            model.Start();
            Until(model, ModelState.Ready, ModelState.Failed);
            MustBeComplete();
            model.Remove();
        }
        using (var server = new Server(files) { KnowsRanges = false })
        using (var model = Open(server))
        {
            Directory.CreateDirectory(w.App.Models);
            File.WriteAllBytes(Path.Combine(w.App.Models, SearchModels.WordsFileName + ".part"), new byte[500]);
            model.Start();
            Until(model, ModelState.Ready, ModelState.Failed);
            MustBeComplete();
        }
    }

    [TestMethod]
    public void NeverAcceptsADamagedFile()
    {
        var good = files[SearchModels.WordsFileName];
        files[SearchModels.WordsFileName] = [.. good.Select((b, i) => i == 5000 ? (byte)~b : b)];
        using var server = new Server(files);
        using var model = Open(server);
        model.Start();
        Until(model, ModelState.Failed);
        StringAssert.Contains(model.Now.Message, "damaged");
        Assert.IsFalse(File.Exists(Path.Combine(w.App.Models, SearchModels.WordsFileName)));
        // The next try starts this file from the beginning, and keeps the good ones.
        files[SearchModels.WordsFileName] = good;
        model.Start();
        Until(model, ModelState.Ready);
        MustBeComplete();
    }

    [TestMethod]
    public void SaysWhatWentWrong()
    {
        using var server = new Server(files) { Status = 404 };
        using var model = Open(server);
        model.Start();
        Until(model, ModelState.Failed);
        StringAssert.Contains(model.Now.Message, "Try again later");
        using var none = new ModelDownload(w.App, source, () => { });
        none.Start();
        StringAssert.Contains(none.Now.Message, "isn’t available");
        Assert.HasCount(4, ModelDownload.BuiltIn().Files);
    }
}
