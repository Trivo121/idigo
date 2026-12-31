using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Idigo.Vision;
using SkiaSharp;

namespace Idigo.Tests;

/// <summary>Model files are too large for git. Tests that need them say so when they are missing.</summary>
static class ModelFiles
{
    public static readonly string Folder = Path.GetFullPath(Path.Combine(Here(), "../../../research/models"));

    static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public static string Need(string name)
    {
        var path = Path.Combine(Folder, name);
        if (!File.Exists(path) && !Directory.Exists(path)) Assert.Inconclusive($"{name} is not in research/models. See docs/WINDOWS_SETUP.md for how to get it.");
        return path;
    }

    /// <summary>Puts the search model into an app folder. Windows allows links only to administrators, so there it is copied.</summary>
    public static void PlaceSearchModel(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { SearchModels.PictureFileName, SearchModels.WordsFileName, SearchModels.WordListFileName })
        {
            if (OperatingSystem.IsWindows()) File.Copy(Need(name), Path.Combine(folder, name));
            else File.CreateSymbolicLink(Path.Combine(folder, name), Need(name));
        }
    }

    public static JsonElement Golden() => JsonDocument.Parse(File.ReadAllText(Need("golden.json"))).RootElement;
}

[TestClass]
public sealed class VisionTests
{
    /// <summary>The same picture as test_picture() in research/make_models.py.</summary>
    static Pixels ComputedPicture()
    {
        var data = new byte[256 * 256 * 4];
        for (var y = 0; y < 256; y++)
        for (var x = 0; x < 256; x++)
        {
            var p = (y * 256 + x) * 4;
            (data[p], data[p + 1], data[p + 2], data[p + 3]) = ((byte)(x * x / 64 + y), (byte)(x + y * y / 64), (byte)(x * y / 128), 255);
        }
        return new Pixels(data, 256, 256);
    }

    static double Similarity(IReadOnlyList<float> a, IReadOnlyList<float> b) => a.Zip(b, (x, y) => (double)x * y).Sum();

    [TestMethod]
    public void WordPiecesMatchPython()
    {
        var pieces = WordPieces.Load(ModelFiles.Need("tokenizer.json"));
        foreach (var word in ModelFiles.Golden().GetProperty("words").EnumerateArray())
        {
            var phrase = word.GetProperty("phrase").GetString()!;
            Assert.AreEqual(word.GetProperty("cleaned").GetString(), WordPieces.Clean(phrase));
            CollectionAssert.AreEqual(word.GetProperty("ids").EnumerateArray().Select(i => i.GetInt64()).ToArray(), pieces.Cut(phrase), phrase);
        }
        foreach (var odd in new[] { "", "   ", "!!!", "परीक्षा 🎂 été", new string('x', 5000) }) Assert.HasCount(WordPieces.Length, pieces.Cut(odd));
    }

    [TestMethod]
    public void WordNumbersMatchPython()
    {
        using var model = new WordModel(ModelFiles.Need("words.onnx"), ModelFiles.Need("tokenizer.json"), 2);
        foreach (var word in ModelFiles.Golden().GetProperty("words").EnumerateArray())
        {
            var numbers = model.Read(word.GetProperty("phrase").GetString()!);
            Assert.HasCount(SearchModels.Numbers, numbers);
            Assert.AreEqual(1, Similarity(numbers, numbers), 0.001);
            foreach (var (expected, found) in word.GetProperty("numbers").EnumerateArray().Zip(numbers)) Assert.AreEqual(expected.GetDouble(), found, 0.003);
        }
    }

    [TestMethod]
    public void PictureNumbersMatchPython()
    {
        // On a PC that can run only one of the two files properly, only that one is tested.
        using var model = new PictureModel(ModelFiles.Need(SearchModels.PictureFileName), 2);
        var expected = ModelFiles.Golden().GetProperty("pictures").GetProperty(SearchModels.PictureFileName).EnumerateArray().Select(n => n.GetSingle()).ToArray();
        Assert.IsGreaterThan(0.999, Similarity(expected, model.Look(ComputedPicture())));
    }

    // ------------------------------------------------------------ decoding

    /// <summary>A picture with a red, a green, a blue and a white corner.</summary>
    static SKBitmap Corners(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        void Fill(SKColor colour, int x, int y) => canvas.DrawRect(x * width / 2, y * height / 2, width / 2, height / 2, new SKPaint { Color = colour });
        Fill(SKColors.Red, 0, 0);
        Fill(SKColors.Lime, 1, 0);
        Fill(SKColors.Blue, 0, 1);
        return bitmap;
    }

    static string CornerNames(Pixels p)
    {
        string Name(int x, int y)
        {
            var at = (y * p.Height / 4 * p.Width + x * p.Width / 4) * 4;
            return (p.Data[at] > 128, p.Data[at + 1] > 128, p.Data[at + 2] > 128) switch
            {
                (true, false, false) => "red", (false, true, false) => "green", (false, false, true) => "blue", (true, true, true) => "white", _ => "?",
            };
        }
        return $"{Name(1, 1)} {Name(3, 1)} {Name(1, 3)} {Name(3, 3)}";
    }

    [TestMethod]
    [DataRow(SKEncodedImageFormat.Jpeg)]
    [DataRow(SKEncodedImageFormat.Png)]
    [DataRow(SKEncodedImageFormat.Webp)]
    public void ReadsAndMakesThumbnails(SKEncodedImageFormat format)
    {
        using var file = new MemoryStream(Corners(1600, 1200).Encode(format, 95).ToArray());
        var (pixels, width, height) = PictureFile.Read(file, 256);
        Assert.AreEqual((1600, 1200), (width, height));
        Assert.IsGreaterThanOrEqualTo(256, pixels.Shortest);
        Assert.AreEqual("red green blue white", CornerNames(pixels));

        using var saved = new MemoryStream();
        PictureFile.SaveWebp(PictureFile.Thumbnail(pixels), saved);
        saved.Position = 0;
        var (small, w, h) = PictureFile.Read(saved);
        Assert.AreEqual((299, 224), (w, h));
        Assert.AreEqual("red green blue white", CornerNames(small));
        Assert.AreEqual("#808080", PictureFile.MainColour(new Pixels([0, 0, 0, 255, 255, 255, 255, 255], 2, 1)));
    }

    [TestMethod]
    [DataRow(1, "red green blue white")]
    [DataRow(2, "green red white blue")]
    [DataRow(3, "white blue green red")]
    [DataRow(4, "blue white red green")]
    [DataRow(5, "red blue green white")]
    [DataRow(6, "blue red white green")]
    [DataRow(7, "white green blue red")]
    [DataRow(8, "green white red blue")]
    public void TurnsPicturesUpright(int orientation, string corners)
    {
        var jpeg = Corners(800, 400).Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();
        // A minimal EXIF part with only the orientation, placed right after the start of the file.
        byte[] exif = [0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];
        using var file = new MemoryStream([.. jpeg[..2], .. exif, .. jpeg[2..]]);
        var (pixels, width, height) = PictureFile.Read(file);
        Assert.AreEqual(orientation < 5 ? (800, 400) : (400, 800), (width, height));
        Assert.AreEqual((width, height), (pixels.Width, pixels.Height));
        Assert.AreEqual(corners, CornerNames(pixels));
    }

    [TestMethod]
    public void ReadsWhereAPhotoWasTaken()
    {
        var jpeg = Corners(80, 40).Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();
        (double, double)? Place(char northSouth, byte[] latitude, char eastWest, byte[] longitude)
        {
            // An EXIF part with four notes: north or south, degrees, minutes and seconds, and the same for east or west.
            static byte[] Three(byte[] numbers) => [.. numbers.SelectMany(n => (byte[])[0, 0, 0, n, 0, 0, 0, 1])];
            byte[] tiff = [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x88, 0x25, 0, 4, 0, 0, 0, 1, 0, 0, 0, 26, 0, 0, 0, 0,
                0, 4, 0, 1, 0, 2, 0, 0, 0, 2, (byte)northSouth, 0, 0, 0, 0, 2, 0, 5, 0, 0, 0, 3, 0, 0, 0, 80,
                0, 3, 0, 2, 0, 0, 0, 2, (byte)eastWest, 0, 0, 0, 0, 4, 0, 5, 0, 0, 0, 3, 0, 0, 0, 104, 0, 0, 0, 0,
                .. Three(latitude), .. Three(longitude)];
            using var file = new MemoryStream([.. jpeg[..2], 0xFF, 0xE1, 0, (byte)(tiff.Length + 8), .. "Exif\0\0"u8, .. tiff, .. jpeg[2..]]);
            return Metadata.Read(file, video: false).Place is var (a, b) ? (Math.Round(a, 4), Math.Round(b, 4)) : null;
        }
        Assert.AreEqual((17.385, 78.4867), Place('N', [17, 23, 6], 'E', [78, 29, 12]));
        Assert.AreEqual((-33.8567, -70.5), Place('S', [33, 51, 24], 'W', [70, 30, 0]));
        Assert.IsNull(Place('N', [0, 0, 0], 'E', [0, 0, 0]), "a phone without a signal");
        Assert.IsNull(Metadata.Read(new MemoryStream(jpeg), video: false).Place);
    }

    [TestMethod]
    public void PutsTransparentAreasOnWhite()
    {
        using var bitmap = new SKBitmap(100, 100);
        bitmap.Erase(SKColors.Transparent);
        using var file = new MemoryStream(bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray());
        Assert.AreEqual("white white white white", CornerNames(PictureFile.Read(file).Pixels));
    }

    [TestMethod]
    public void DamagedFilesAreRefusedAndHalfFilesAreShown()
    {
        Assert.ThrowsExactly<DamagedPictureException>(() => PictureFile.Read(new MemoryStream("not a picture"u8.ToArray())));
        Assert.ThrowsExactly<DamagedPictureException>(() => PictureFile.Read(new MemoryStream()));
        var jpeg = Corners(1600, 1200).Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();
        var (pixels, _, _) = PictureFile.Read(new MemoryStream(jpeg[..(jpeg.Length * 2 / 3)]));
        StringAssert.StartsWith(CornerNames(pixels), "red green");
        foreach (var n in new[] { 0, 10, 100, 600 })
            Assert.AreEqual(Metadata.None, Metadata.Read(new MemoryStream(jpeg[..n]), video: false));
    }

    // ------------------------------------------------------------ reading text

    static Pixels Page(string[] lines, int width, int height, float size, float tilt = 0)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.RotateDegrees(tilt, width / 2f, height / 2f);
        using var font = new SKFont(IndexerTests.Letters(), size);
        using var ink = new SKPaint { Color = new SKColor(30, 30, 30), IsAntialias = true };
        for (var i = 0; i < lines.Length; i++) canvas.DrawText(lines[i], size * 2, size * 3 + i * size * 2, SKTextAlign.Left, font, ink);
        return new Pixels(bitmap.Bytes, width, height);
    }

    static string[] Words(IEnumerable<string> lines) => [.. Regex.Matches(string.Join(' ', lines), @"\w+").Select(m => m.Value)];

    [TestMethod]
    [DataRow(false, 0f)]
    [DataRow(false, 8f)]
    [DataRow(false, -8f)]
    [DataRow(true, 0f)]
    public void ReadsText(bool careful, float tilt)
    {
        using var reader = new OcrReader(ModelFiles.Need("text"), careful, 2);
        string[] lines = ["Exam timetable for March", "Mathematics Monday 9 March 10:30", "Room 204, bring a calculator", "Physics Thursday 12 March 14:00"];
        var found = reader.Read(Page(lines, 1200, 900, 30, tilt));
        CollectionAssert.AreEqual(Words(lines), Words(found.Select(l => l.Text)));
        Assert.IsTrue(found.All(l => l is { X: >= 0, Y: >= 0, Confidence: > 0.8 } && l.X + l.Width <= 1.0001 && l.Y + l.Height <= 1.0001));
        if (tilt == 0) Assert.AreEqual(90 / 900.0, found[0].Y + found[0].Height, 0.02, "the place must be right, for the marks on the picture");
    }

    [TestMethod]
    [DataRow(8f)]
    [DataRow(-8f)]
    [DataRow(90f)]
    public void TiltedLinesKeepTheirPlaceAndTheirSlant(float tilt)
    {
        const int side = 900;
        using var reader = new OcrReader(ModelFiles.Need("text"), careful: false, 2);
        string[] lines = ["Exam timetable for March", "Room 204, bring a calculator"];
        var straight = reader.Read(Page(lines, side, side, 30));
        var tilted = reader.Read(Page(lines, side, side, 30, tilt));
        Assert.HasCount(2, tilted);
        var (sin, cos) = Math.SinCos(tilt * Math.PI / 180);
        foreach (var line in straight)
        {
            var found = tilted.Single(t => t.Text == line.Text);
            Assert.AreEqual(tilt, found.Tilt, 1.0);
            Assert.AreEqual(line.Width, found.Width, 0.02);
            Assert.AreEqual(line.Height, found.Height, 0.015);
            // Turning the middle of the straight line around the middle of the page must lead to the tilted one.
            double x = line.X + line.Width / 2 - 0.5, y = line.Y + line.Height / 2 - 0.5;
            Assert.AreEqual(0.5 + x * cos - y * sin, found.X + found.Width / 2, 0.01);
            Assert.AreEqual(0.5 + x * sin + y * cos, found.Y + found.Height / 2, 0.01);
        }
        Assert.IsTrue(straight.All(l => l.Tilt == 0));
    }

    [TestMethod]
    public void ReadsEachLineOfALongScreenshotOnce()
    {
        using var reader = new OcrReader(ModelFiles.Need("text"), careful: false, 2);
        // Every line is different, so a missing or repeated one shows. Words, because this test is not about reading digits.
        string[] days = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday", "Morning", "Evening"];
        string[] things = ["invoice", "ticket", "receipt", "exam", "meeting", "recipe", "address", "password", "holiday", "garden"];
        var lines = days.SelectMany(day => things.Select(thing => $"{day} {thing}")).ToArray();
        CollectionAssert.AreEqual(Words(lines), Words(reader.Read(Page(lines, 1080, 6400, 34)).Select(l => l.Text)));
    }

    [TestMethod]
    public void AnEmptyOrTinyPictureHasNoText()
    {
        using var reader = new OcrReader(ModelFiles.Need("text"), careful: false, 2);
        Assert.IsEmpty(reader.Read(Page([], 400, 300, 10)));
        Assert.IsEmpty(reader.Read(Page([], 1, 1, 10)));
        Assert.IsEmpty(reader.Read(Page([], 1, 900, 10)));
        Assert.IsEmpty(reader.Read(Page([], 3000, 2, 10)));
    }
}
