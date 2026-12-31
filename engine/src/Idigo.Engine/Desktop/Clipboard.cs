using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Idigo.Contract;
using Idigo.Vision;

namespace Idigo.Engine.Desktop;

[SupportedOSPlatform("windows")]
static unsafe partial class Clipboard
{
    const uint Picture = 8, Files = 15; // CF_DIB, CF_HDROP

    public static void Set(string[] paths, Pixels? picture, byte[]? png) => Com.OnShellThread(() =>
    {
        // The clipboard needs a window as its owner. This one is never shown.
        const nint onlyForMessages = -3;
        var window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, onlyForMessages, 0, 0, 0);
        try
        {
            for (var attempt = 1; !OpenClipboard(window); attempt++)
            {
                if (attempt == 20) throw new IdigoException(ErrorCode.FileInUse, "Another app is using the clipboard. Try again.");
                Thread.Sleep(50);
            }
            try
            {
                EmptyClipboard();
                Put(Files, ListOf(paths));
                // Word and chat apps that understand PNG keep the transparent parts.
                if (png is not null) Put(RegisterClipboardFormatW("PNG"), png);
                if (picture is not null) Put(Picture, BitmapOf(picture));
            }
            finally
            {
                CloseClipboard();
            }
            return true;
        }
        finally
        {
            DestroyWindow(window);
        }
    });

    static void Put(uint format, byte[] data)
    {
        const uint movable = 2;
        var memory = GlobalAlloc(movable, (nuint)data.Length);
        if (memory == 0) return;
        data.CopyTo(new Span<byte>(GlobalLock(memory), data.Length));
        GlobalUnlock(memory);
        // From here on it belongs to Windows.
        if (SetClipboardData(format, memory) == 0) GlobalFree(memory);
    }

    /// <summary>A list of files, as Explorer makes it. The first number says where the names begin, the last that they are UTF-16.</summary>
    static byte[] ListOf(string[] paths) => [.. MemoryMarshal.AsBytes<int>([20, 0, 0, 0, 1]), .. Encoding.Unicode.GetBytes(string.Concat(paths.Select(p => p + "\0")) + "\0")];

    /// <summary>Blue, green, red, from the bottom row up, each row filled up to four bytes. The oldest picture format of Windows, which every program knows.</summary>
    static byte[] BitmapOf(Pixels picture)
    {
        var row = (picture.Width * 3 + 3) & ~3;
        var result = new byte[sizeof(BitmapHeader) + row * picture.Height];
        MemoryMarshal.Write(result, new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = picture.Width, Height = picture.Height, Planes = 1, Bits = 24, DataSize = (uint)(row * picture.Height) });
        Parallel.For(0, picture.Height, y =>
        {
            var from = picture.Data.AsSpan(y * picture.Width * 4, picture.Width * 4);
            var to = result.AsSpan(sizeof(BitmapHeader) + (picture.Height - 1 - y) * row, row);
            for (var x = 0; x < picture.Width; x++) (to[x * 3], to[x * 3 + 1], to[x * 3 + 2]) = (from[x * 4 + 2], from[x * 4 + 1], from[x * 4]);
        });
        return result;
    }

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint extra, string kind, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint program, nint value);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint window);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32")]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("kernel32")]
    private static partial nint GlobalAlloc(uint flags, nuint size);

    [LibraryImport("kernel32")]
    private static partial void* GlobalLock(nint memory);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32")]
    private static partial nint GlobalFree(nint memory);
}
