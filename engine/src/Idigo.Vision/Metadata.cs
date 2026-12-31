using System.Globalization;
using System.Text.RegularExpressions;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;

namespace Idigo.Vision;

/// <summary>What a camera wrote into the file. Everything can be missing.</summary>
public sealed partial record Metadata(string? DateTaken, string? Camera, long? DurationMs, int Width, int Height)
{
    /// <summary>Degrees north and east.</summary>
    public (double Latitude, double Longitude)? Place { get; init; }

    public static readonly Metadata None = new(null, null, null, 0, 0);

    public static Metadata Read(Stream file, bool video)
    {
        IReadOnlyList<MetadataExtractor.Directory> parts;
        try
        {
            parts = ImageMetadataReader.ReadMetadata(file);
        }
        catch (Exception e) when (e is ImageProcessingException or IOException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            // Unusual notes from a camera must not keep the picture out of the library.
            return None;
        }
        return video ? OfVideo(parts) : OfPicture(parts);
    }

    static Metadata OfPicture(IReadOnlyList<MetadataExtractor.Directory> parts)
    {
        var date = parts.OfType<ExifSubIfdDirectory>().Select(d => d.GetString(ExifDirectoryBase.TagDateTimeOriginal) ?? d.GetString(ExifDirectoryBase.TagDateTimeDigitized))
            .Append(parts.OfType<ExifIfd0Directory>().FirstOrDefault()?.GetString(ExifDirectoryBase.TagDateTime))
            .Select(ParseDate).FirstOrDefault(d => d is not null);
        var main = parts.OfType<ExifIfd0Directory>().FirstOrDefault();
        return None with { DateTaken = date, Camera = CameraName(main?.GetString(ExifDirectoryBase.TagMake), main?.GetString(ExifDirectoryBase.TagModel)),
            Place = parts.OfType<GpsDirectory>().FirstOrDefault() is { } gps && gps.TryGetGeoLocation(out var place) ? Plausible(place.Latitude, place.Longitude) : null };
    }

    /// <summary>Phones without a signal write 0, 0, which is in the sea.</summary>
    static (double, double)? Plausible(double latitude, double longitude) =>
        Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180 && (latitude, longitude) != (0, 0) ? (latitude, longitude) : null;

    /// <summary>iPhones write "+17.3850+078.4867+505.0/".</summary>
    static (double, double)? ParsePlace(string? text) =>
        Coordinates().Match(text ?? "") is { Success: true } m ? Plausible(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;

    [GeneratedRegex(@"^([+-]\d{2}(?:\.\d+)?)([+-]\d{3}(?:\.\d+)?)")]
    private static partial Regex Coordinates();

    static Metadata OfVideo(IReadOnlyList<MetadataExtractor.Directory> parts)
    {
        var movie = parts.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();
        var duration = movie?.GetObject(QuickTimeMovieHeaderDirectory.TagDuration) is TimeSpan t ? (long?)t.TotalMilliseconds : null;
        // Videos note the moment in world time, pictures in local time.
        string? taken = movie is not null && movie.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var made)
            ? Plausible(DateTime.SpecifyKind(made, DateTimeKind.Utc).ToLocalTime()) : null;
        var place = ParsePlace(parts.OfType<QuickTimeMetadataHeaderDirectory>().FirstOrDefault()?.GetString(QuickTimeMetadataHeaderDirectory.TagGpsLocation));
        foreach (var track in parts.OfType<QuickTimeTrackHeaderDirectory>())
        {
            if (!track.TryGetInt32(QuickTimeTrackHeaderDirectory.TagWidth, out var w) || !track.TryGetInt32(QuickTimeTrackHeaderDirectory.TagHeight, out var h) || w == 0 || h == 0) continue;
            var turned = track.TryGetDouble(QuickTimeTrackHeaderDirectory.TagRotation, out var turn) && Math.Abs(Math.Abs(turn) % 180 - 90) < 1;
            return new Metadata(taken, null, duration, turned ? h : w, turned ? w : h) { Place = place };
        }
        return None with { DateTaken = taken, DurationMs = duration, Place = place };
    }

    static string? ParseDate(string? text) =>
        DateTime.TryParseExact(text?.Trim(), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? Plausible(date) : null;

    /// <summary>Cameras with an empty battery write dates such as 1970. The file's own date is better then.</summary>
    static string? Plausible(DateTime date) => date.Year >= 1980 && date < DateTime.Now.AddDays(1) ? date.ToString("s") : null;

    static string? CameraName(string? make, string? model)
    {
        (make, model) = (make?.Trim(), model?.Trim());
        if (string.IsNullOrEmpty(model)) return string.IsNullOrEmpty(make) ? null : make;
        return string.IsNullOrEmpty(make) || model.StartsWith(make.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }
}
