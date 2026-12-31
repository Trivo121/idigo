using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Idigo.Contract;
using SkiaSharp;

namespace Idigo.Vision;

/// <summary>What only Windows can open: HEIC photos and previews of videos.</summary>
public static class SystemPictures
{
    /// <summary>The two add-ons from the Microsoft Store that a HEIC photo needs.</summary>
    public static bool HasHeif => OperatingSystem.IsWindows() && WindowsPictures.HasHeif();
    public static bool HasHevc => OperatingSystem.IsWindows() && WindowsPictures.HasHevc();

    public static bool CanReadHeic => HasHeif && HasHevc;

    /// <returns>The same as <see cref="PictureFile.Read"/>.</returns>
    public static (Pixels Pixels, int Width, int Height) ReadHeic(Stream file, int shortest) =>
        OperatingSystem.IsWindows() ? WindowsPictures.Read(file, shortest) : throw new NeedsExtensionException();

    /// <summary>The picture that File Explorer shows for a video. Null when Windows cannot make one.</summary>
    public static Pixels? VideoPreview(string path) => OperatingSystem.IsWindows() ? WindowsPictures.VideoPreview(path) : null;
}

[SupportedOSPlatform("windows")]
static unsafe partial class WindowsPictures
{
    static readonly Guid Factory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    static readonly Guid Heif = new("e1e62521-6787-405b-a339-500715b5763f");
    static readonly Guid Rgba = new("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");

    public static bool HasHeif()
    {
        var factory = Com.Create<IWICImagingFactory>(Factory);
        var result = factory.CreateDecoder(Heif, 0, out var decoder);
        if (decoder != 0) Marshal.Release(decoder);
        Com.Release(factory);
        return result >= 0;
    }

    public static bool HasHevc()
    {
        // Windows N, which is sold in Europe, may have no media parts at all.
        if (!NativeLibrary.TryLoad("mfplat.dll", out _)) return false;
        // The last 12 bytes are the same for every video format. The first four are its short name.
        const string end = "-0000-0010-8000-00aa00389b71";
        MediaType hevc = new() { Major = new Guid("73646976" + end), Minor = new Guid("43564548" + end) };
        const uint everyKind = 0x3F;
        if (MFTEnumEx(new Guid("d6c02d4b-6833-45b4-971a-05a4b04bab91"), everyKind, &hevc, null, out var found, out var count) < 0) return false;
        for (var n = 0; n < count; n++) Marshal.Release(found[n]);
        Marshal.FreeCoTaskMem((nint)found);
        return count > 0;
    }

    public static (Pixels Pixels, int Width, int Height) Read(Stream file, int shortest)
    {
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        IWICImagingFactory? factory = null;
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICBitmapScaler? scaler = null;
        IWICFormatConverter? converter = null;
        nint stream = 0;
        try
        {
            factory = Com.Create<IWICImagingFactory>(Factory);
            stream = SHCreateMemStream(bytes, (uint)bytes.Length);
            decoder = factory.CreateDecoderFromStream(stream, 0, 0);
            frame = decoder.GetFrame(0);
            frame.GetSize(out var fullWidth, out var fullHeight);
            if ((long)fullWidth * fullHeight > PictureFile.MostPixels) throw new DamagedPictureException("This picture is too large to read.");

            IWICBitmapSource source = frame;
            var (width, height) = (fullWidth, fullHeight);
            var scale = (double)shortest / Math.Min(fullWidth, fullHeight);
            if (shortest > 0 && scale < 0.5)
            {
                // Somewhat larger than needed. The last step is always done by Pixels.Resize, as for every other kind of picture.
                (width, height) = ((uint)(fullWidth * scale * 2), (uint)(fullHeight * scale * 2));
                const int averageOfAll = 3;
                scaler = factory.CreateBitmapScaler();
                scaler.Initialize(frame, width, height, averageOfAll);
                source = scaler;
            }
            converter = factory.CreateFormatConverter();
            converter.Initialize(source, Rgba, 0, 0, 0, 0);

            using var space = ColoursOf(factory, frame) ?? SKColorSpace.CreateSrgb();
            using var bitmap = new SKBitmap(new SKImageInfo((int)width, (int)height, SKColorType.Rgba8888, SKAlphaType.Unpremul, space));
            converter.CopyPixels(0, (uint)bitmap.RowBytes, (uint)bitmap.ByteCount, bitmap.GetPixels());
            var origin = OriginOf(frame);
            var pixels = PictureFile.Upright(bitmap, origin);
            return PictureFile.IsTurned(origin) ? (pixels, (int)fullHeight, (int)fullWidth) : (pixels, (int)fullWidth, (int)fullHeight);
        }
        catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            if (!SystemPictures.CanReadHeic) throw new NeedsExtensionException();
            throw new DamagedPictureException("The file is damaged or is not a real picture.");
        }
        finally
        {
            Com.Release(converter, scaler, frame, decoder, factory);
            if (stream != 0) Marshal.Release(stream);
        }
    }

    /// <summary>Phones save photos in a wider range of colours than sRGB. Without this they would look pale.</summary>
    static SKColorSpace? ColoursOf(IWICImagingFactory factory, IWICBitmapFrameDecode frame)
    {
        var context = factory.CreateColorContext();
        var one = ComInterfaceMarshaller<IWICColorContext>.ConvertToUnmanaged(context);
        try
        {
            if (frame.GetColorContexts(1, &one, out var count) < 0 || count == 0) return null;
            if (context.GetProfileBytes(0, null, out var size) < 0 || size == 0) return null;
            var profile = new byte[size];
            fixed (byte* data = profile) if (context.GetProfileBytes(size, data, out _) < 0) return null;
            return SKColorSpace.CreateIcc(profile);
        }
        finally
        {
            ComInterfaceMarshaller<IWICColorContext>.Free(one);
            Com.Release(context);
        }
    }

    static SKEncodedOrigin OriginOf(IWICBitmapFrameDecode frame)
    {
        if (frame.GetMetadataQueryReader(out var reader) < 0 || reader is null) return SKEncodedOrigin.TopLeft;
        const ushort smallNumber = 18;
        var value = new Variant();
        var found = reader.GetMetadataByName("System.Photo.Orientation", &value) >= 0 && value is { Kind: smallNumber, Number: >= 1 and <= 8 };
        var origin = found ? (SKEncodedOrigin)value.Number : SKEncodedOrigin.TopLeft;
        PropVariantClear(&value);
        Com.Release(reader);
        return origin;
    }

    public static Pixels? VideoPreview(string path) => Com.OnShellThread<Pixels?>(() =>
    {
        const int largerIsFine = 1, noIcon = 8, side = 512;
        IShellItemImageFactory? item = null;
        nint picture = 0;
        try
        {
            item = Com.ShellItem<IShellItemImageFactory>(path);
            return item.GetImage(new Size { Width = side, Height = side }, largerIsFine | noIcon, out picture) < 0 ? null : PixelsOf(picture);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            Com.Release(item);
            if (picture != 0) DeleteObject(picture);
        }
    });

    static Pixels? PixelsOf(nint picture)
    {
        if (GetObject(picture, sizeof(Bitmap), out var info) == 0) return null;
        var data = new byte[info.Width * info.Height * 4];
        // A negative height asks for the top row first.
        var header = new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = info.Width, Height = -info.Height, Planes = 1, Bits = 32 };
        var screen = GetDC(0);
        var rows = GetDIBits(screen, picture, 0, (uint)info.Height, data, ref header, 0);
        ReleaseDC(0, screen);
        if (rows == 0) return null;
        for (var at = 0; at < data.Length; at += 4) (data[at], data[at + 2], data[at + 3]) = (data[at + 2], data[at], 255);
        return new Pixels(data, info.Width, info.Height);
    }

    // ------------------------------------------------------------ Windows

    [StructLayout(LayoutKind.Sequential)]
    struct MediaType
    {
        public Guid Major, Minor;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Bitmap
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, Bits;
        public nint Data;
    }

    [LibraryImport("mfplat")]
    private static partial int MFTEnumEx(Guid category, uint flags, MediaType* input, MediaType* output, out nint* found, out uint count);

    [LibraryImport("shlwapi")]
    private static partial nint SHCreateMemStream(byte[] data, uint size);

    [LibraryImport("ole32")]
    private static partial int PropVariantClear(Variant* value);

    [LibraryImport("gdi32", EntryPoint = "GetObjectW")]
    private static partial int GetObject(nint picture, int size, out Bitmap info);

    [LibraryImport("gdi32")]
    private static partial int GetDIBits(nint screen, nint picture, uint first, uint count, byte[] data, ref BitmapHeader header, uint usage);

    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint picture);

    [LibraryImport("user32")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32")]
    private static partial int ReleaseDC(nint window, nint screen);
}

[StructLayout(LayoutKind.Sequential)]
public struct BitmapHeader
{
    public uint Size;
    public int Width, Height;
    public ushort Planes, Bits;
    public uint Compression, DataSize;
    public int PerMetreX, PerMetreY;
    public uint Colours, Important;
}

[StructLayout(LayoutKind.Sequential)]
struct Size
{
    public int Width, Height;
}

[StructLayout(LayoutKind.Explicit, Size = 24)]
struct Variant
{
    [FieldOffset(0)] public ushort Kind;
    [FieldOffset(8)] public ushort Number;
}

// The order of the methods is the order in Windows. Methods that are not used are only there to keep the places.

[GeneratedComInterface, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
partial interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(Size size, int flags, out nint picture);
}

[GeneratedComInterface, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
partial interface IWICImagingFactory
{
    void CreateDecoderFromFilename();
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICBitmapDecoder>))]
    IWICBitmapDecoder CreateDecoderFromStream(nint stream, nint vendor, int options);
    void CreateDecoderFromFileHandle();
    void CreateComponentInfo();
    [PreserveSig] int CreateDecoder(in Guid container, nint vendor, out nint decoder);
    void CreateEncoder();
    void CreatePalette();
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICFormatConverter>))]
    IWICFormatConverter CreateFormatConverter();
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICBitmapScaler>))]
    IWICBitmapScaler CreateBitmapScaler();
    void CreateBitmapClipper();
    void CreateBitmapFlipRotator();
    void CreateStream();
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICColorContext>))]
    IWICColorContext CreateColorContext();
}

[GeneratedComInterface, Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf")]
partial interface IWICBitmapDecoder
{
    void QueryCapability();
    void Initialize();
    void GetContainerFormat();
    void GetDecoderInfo();
    void CopyPalette();
    void GetMetadataQueryReader();
    void GetPreview();
    void GetColorContexts();
    void GetThumbnail();
    void GetFrameCount();
    [return: MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICBitmapFrameDecode>))]
    IWICBitmapFrameDecode GetFrame(uint index);
}

[GeneratedComInterface, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94")]
partial interface IWICBitmapSource
{
    void GetSize(out uint width, out uint height);
    void GetPixelFormat();
    void GetResolution();
    void CopyPalette();
    void CopyPixels(nint area, uint rowBytes, uint size, nint pixels);
}

[GeneratedComInterface, Guid("3b16811b-6a43-4ec9-a813-3d930c13b940")]
unsafe partial interface IWICBitmapFrameDecode : IWICBitmapSource
{
    [PreserveSig] int GetMetadataQueryReader([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IWICMetadataQueryReader>))] out IWICMetadataQueryReader? reader);
    [PreserveSig] int GetColorContexts(uint count, void** contexts, out uint actual);
}

[GeneratedComInterface, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94")]
partial interface IWICFormatConverter : IWICBitmapSource
{
    void Initialize(IWICBitmapSource source, in Guid format, int dither, nint palette, double alphaLimit, int paletteKind);
}

[GeneratedComInterface, Guid("00000302-a8f2-4877-ba0a-fd2b6645fb94")]
partial interface IWICBitmapScaler : IWICBitmapSource
{
    void Initialize(IWICBitmapSource source, uint width, uint height, int method);
}

[GeneratedComInterface, Guid("3c613a02-34b2-44ea-9a7c-45aea9c6fd6d")]
unsafe partial interface IWICColorContext
{
    void InitializeFromFilename();
    void InitializeFromMemory();
    void InitializeFromExifColorSpace();
    void GetType(out int kind);
    [PreserveSig] int GetProfileBytes(uint size, byte* data, out uint actual);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("30989668-e1c9-4597-b395-458eedb808df")]
unsafe partial interface IWICMetadataQueryReader
{
    void GetContainerFormat();
    void GetLocation();
    [PreserveSig] int GetMetadataByName(string name, Variant* value);
}
