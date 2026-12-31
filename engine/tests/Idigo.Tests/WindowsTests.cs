using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Idigo.Contract;
using Idigo.Engine;
using Idigo.Engine.Desktop;
using Idigo.Files;
using Idigo.Library.Scanning;
using Idigo.Vision;

namespace Idigo.Tests;

/// <summary>The parts that talk to Windows. They change the clipboard and add one made-up file to the Recycle Bin.</summary>
[TestClass, OSCondition(OperatingSystems.Windows), SupportedOSPlatform("windows"), DoNotParallelize]
public sealed unsafe partial class WindowsTests
{
    readonly Workspace w = new();

    [TestCleanup]
    public void CleanUp() => w.Dispose();

    /// <summary>Wine runs Windows programs on Linux. It is handy for a first check, but some of its parts are empty.</summary>
    public static void NeedsRealWindows()
    {
        if (NativeLibrary.TryGetExport(NativeLibrary.Load("ntdll.dll"), "wine_get_version", out _)) Assert.Inconclusive("Wine does not have this part of Windows.");
    }

    string Drawn(string name)
    {
        var path = Path.Combine(w.Root, name);
        IndexerTests.Draw(path, "Pizza receipt\nTotal 480");
        return path;
    }

    [TestMethod]
    public void AnOldPictureThatWasCopiedTodayArrivedToday()
    {
        NeedsRealWindows();
        w.File("pics/old.jpg", modified: new DateTime(2019, 5, 1, 12, 0, 0));
        w.Folders.Add([Path.Combine(w.Root, "pics")]);
        w.ScanAll();
        var day = w.Items.Timeline(new ItemFilter(new View(ViewType.Recent)), GroupBy.Day).Groups.Single();
        Assert.IsGreaterThanOrEqualTo(DateTime.Now.AddMinutes(-5).ToString("yyyy-MM-dd"), day.Key);
        Assert.StartsWith("2019-05", w.List().Single().Date);
    }

    [TestMethod]
    public void SeveralItemsAreCopiedAsFiles()
    {
        string[] paths = [Drawn("one.png"), Drawn("two ü.png"), Drawn("three.png")];
        Desktop.Copy(paths);
        var (files, picture) = Com.OnShellThread(() =>
        {
            Assert.IsTrue(OpenClipboard(0));
            try
            {
                var list = GetClipboardData(15);
                var names = Enumerable.Range(0, (int)DragQueryFileW(list, uint.MaxValue, [], 0)).Select(n =>
                {
                    var name = new char[300];
                    return new string(name, 0, (int)DragQueryFileW(list, (uint)n, name, name.Length));
                }).ToArray();
                return (names, GetClipboardData(8));
            }
            finally
            {
                CloseClipboard();
            }
        });
        CollectionAssert.AreEqual(paths, files);
        Assert.AreEqual(0, picture);
    }

    [TestMethod]
    public void ACopyIsAPictureAndAFile()
    {
        var path = Drawn("Überraschung 🎂.png");
        Desktop.Copy([path]);
        var (width, height, bits, first, file, png) = Com.OnShellThread(() =>
        {
            Assert.IsTrue(OpenClipboard(0));
            try
            {
                var header = (BitmapHeader*)GlobalLock(GetClipboardData(8));
                var topLeft = (byte*)header + header->Size + (header->Height - 1) * ((header->Width * 3 + 3) & ~3);
                var name = new char[300];
                var length = DragQueryFileW(GetClipboardData(15), 0, name, name.Length);
                return (header->Width, header->Height, header->Bits, (topLeft[2], topLeft[1], topLeft[0]), new string(name, 0, (int)length), GetClipboardData(RegisterClipboardFormatW("PNG")) != 0);
            }
            finally
            {
                CloseClipboard();
            }
        });
        using var stream = File.OpenRead(path);
        var pixels = PictureFile.Read(stream).Pixels;
        Assert.AreEqual((pixels.Width, pixels.Height, (ushort)24, path, true), (width, height, bits, file, png));
        Assert.AreEqual((pixels.Data[0], pixels.Data[1], pixels.Data[2]), first);
    }

    [TestMethod]
    public void WindowsAndSkiaSeeTheSamePicture()
    {
        // No HEIC file can be made here, but the same code opens every kind that Windows knows.
        using var file = File.OpenRead(Drawn("a.jpg"));
        var (expected, width, height) = PictureFile.Read(file);
        file.Position = 0;
        var actual = WindowsPictures.Read(file, 0);
        Assert.AreEqual((width, height, width, height), (actual.Width, actual.Height, actual.Pixels.Width, actual.Pixels.Height));
        Assert.IsLessThan(2.0, expected.Data.Zip(actual.Pixels.Data, (a, b) => Math.Abs(a - b)).Average());
        file.Position = 0;
        var small = WindowsPictures.Read(file, 100).Pixels;
        Assert.AreEqual(200, small.Shortest);
        Assert.IsLessThan(6.0, expected.Resize(small.Width, small.Height).Data.Zip(small.Data, (a, b) => Math.Abs(a - b)).Average());
    }

    [TestMethod]
    public void APhotoWithoutItsAddOnIsNotCalledDamaged()
    {
        using var file = new MemoryStream([0, 0, 0, 24, .. "ftypheic\0\0\0\0mif1heic"u8, .. new byte[500]]);
        if (SystemPictures.CanReadHeic) Assert.ThrowsExactly<DamagedPictureException>(() => SystemPictures.ReadHeic(file, 256));
        else Assert.ThrowsExactly<NeedsExtensionException>(() => SystemPictures.ReadHeic(file, 256));
    }

    [TestMethod]
    public void ADamagedVideoHasNoPreview()
    {
        var path = w.File("not a video.mp4");
        var preview = SystemPictures.VideoPreview(path);
        NeedsRealWindows();
        Assert.IsNull(preview);
    }

    [TestMethod]
    public void AFileGoesToTheRecycleBin()
    {
        var bin = RecycleBin.OfThisPc();
        var path = w.File("Idigo test file.jpg");
        Assert.IsTrue(bin.ExistsFor(path));
        var before = InBin(path);
        try
        {
            bin.Send(path);
        }
        catch (IdigoException e)
        {
            // Then it must still be there.
            Assert.IsTrue(File.Exists(path));
            NeedsRealWindows();
            Assert.Fail(e.Message);
        }
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(before + 1, InBin(path), "it must be in the bin, not deleted for good");
    }

    [TestMethod]
    public void AFileKeepsItsNumber()
    {
        var path = w.File("a.jpg");
        var number = FileIdentity.Of(path);
        Assert.IsNotNull(number);
        File.Move(path, path + ".jpg");
        Assert.AreEqual(number, FileIdentity.Of(path + ".jpg"));
        Assert.AreNotEqual(number, FileIdentity.Of(w.File("b.jpg")));
        Assert.IsTrue(Volume.Of(path).HasFileIds);
    }

    [TestMethod]
    public void ThePcCanBeAsked()
    {
        var pc = Pc.Now(w.App);
        Assert.IsTrue(pc.FreeMemory is > 0 and < long.MaxValue && pc.FreeDisk is > 0 and < long.MaxValue && pc.Idle >= TimeSpan.Zero);
    }

    static long InBin(string path)
    {
        var info = new BinInfo { Size = (uint)sizeof(BinInfo) };
        Com.Check(SHQueryRecycleBinW(Path.GetPathRoot(path)!, ref info));
        return info.Count;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BinInfo
    {
        public uint Size;
        public long Bytes, Count;
    }

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBinW(string root, ref BinInfo info);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint DragQueryFileW(nint files, uint index, [Out] char[] name, int size);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint window);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("kernel32")]
    private static partial void* GlobalLock(nint memory);
}
