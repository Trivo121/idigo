using System.Runtime.InteropServices;
using SkiaSharp;

namespace Idigo.Vision;

/// <summary>The file is there, but its contents cannot be read as a picture.</summary>
public sealed class DamagedPictureException(string message) : Exception(message);

/// <summary>The file is fine, but Windows needs an add-on to open this kind.</summary>
public sealed class NeedsExtensionException() : Exception("Windows needs an add-on to open this kind of file.");

/// <summary>Opens pictures: upright, in normal colours, on white, and no larger than needed.</summary>
public static class PictureFile
{
    /// <summary>A picture of this many pixels takes 400 MB of memory.</summary>
    internal const long MostPixels = 100_000_000;

    /// <param name="shortest">
    /// The shortest side may be made smaller than in the file, down to this. JPEG can be read at a half, a
    /// quarter or an eighth of its size, which is several times faster. 0 means full size.
    /// </param>
    /// <returns>The pixels, and the size of the upright picture in the file.</returns>
    public static (Pixels Pixels, int Width, int Height) Read(Stream file, int shortest = 0)
    {
        using var data = SKData.Create(file) ?? throw new DamagedPictureException("The file is empty or cannot be read.");
        using var codec = SKCodec.Create(data) ?? throw new DamagedPictureException("The file is damaged or is not a real picture.");
        var full = codec.Info;
        var size = full.Size;
        if (shortest > 0)
        {
            foreach (var scale in (float[])[0.125f, 0.25f, 0.5f])
            {
                var smaller = codec.GetScaledDimensions(scale);
                if (Math.Min(smaller.Width, smaller.Height) < shortest) continue;
                size = smaller;
                break;
            }
        }
        if ((long)size.Width * size.Height > MostPixels) throw new DamagedPictureException("This picture is too large to read.");

        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb);
        using var bitmap = new SKBitmap();
        if (!bitmap.TryAllocPixels(info)) throw new DamagedPictureException("This picture is too large to read.");
        var result = codec.GetPixels(info, bitmap.GetPixels());
        // A file that ends too early still has a usable upper part, and browsers show it too.
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput or SKCodecResult.ErrorInInput))
            throw new DamagedPictureException("The file is damaged or is not a real picture.");

        var pixels = codec.EncodedOrigin == SKEncodedOrigin.TopLeft && full.IsOpaque ? Copy(bitmap) : Upright(bitmap, codec.EncodedOrigin);
        return IsTurned(codec.EncodedOrigin) ? (pixels, full.Height, full.Width) : (pixels, full.Width, full.Height);
    }

    /// <summary>Whether width and height change places.</summary>
    internal static bool IsTurned(SKEncodedOrigin origin) => origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    /// <summary>Applies the turn that the camera noted down, puts transparent areas on white, and makes the colours normal.</summary>
    internal static Pixels Upright(SKBitmap from, SKEncodedOrigin origin)
    {
        var turned = IsTurned(origin);
        using var srgb = SKColorSpace.CreateSrgb();
        float w = from.Width, h = from.Height;
        using var to = new SKBitmap(new SKImageInfo(turned ? from.Height : from.Width, turned ? from.Width : from.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
        using var canvas = new SKCanvas(to);
        canvas.Clear(SKColors.White);
        // Columns: how x and y of the source become x and y of the result.
        canvas.SetMatrix(origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        });
        canvas.DrawBitmap(from, 0, 0, SKSamplingOptions.Default);
        canvas.Flush();
        return Copy(to);
    }

    static Pixels Copy(SKBitmap bitmap) => new(bitmap.GetPixelSpan().ToArray(), bitmap.Width, bitmap.Height);

    // ------------------------------------------------------------ thumbnails

    /// <summary>
    /// 224 pixels on the short side: enough for a medium tile on a laptop screen, which cuts off the rest. Very long pictures
    /// are cut to four times that, so one tall screenshot cannot take as much space as twenty others.
    /// </summary>
    public static Pixels Thumbnail(Pixels picture)
    {
        const int side = 224;
        var scale = Math.Min(1, (double)side / picture.Shortest);
        scale = Math.Min(scale, 4.0 * side / picture.Longest);
        return picture.Resize(Math.Max(1, (int)Math.Round(picture.Width * scale)), Math.Max(1, (int)Math.Round(picture.Height * scale)));
    }

    public static unsafe void SaveWebp(Pixels picture, Stream file, int quality = 60)
    {
        fixed (byte* data = picture.Data)
        {
            using var pixmap = new SKPixmap(new SKImageInfo(picture.Width, picture.Height, SKColorType.Rgba8888, SKAlphaType.Opaque), (nint)data);
            using var webp = pixmap.Encode(SKEncodedImageFormat.Webp, quality) ?? throw new InvalidOperationException("The preview could not be made.");
            webp.SaveTo(file);
        }
    }

    /// <summary>The average colour, shown until the thumbnail arrives.</summary>
    public static string MainColour(Pixels picture)
    {
        var one = picture.Resize(1, 1).Data;
        return $"#{one[0]:x2}{one[1]:x2}{one[2]:x2}";
    }
}
