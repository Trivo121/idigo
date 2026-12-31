using System.Numerics;
using Microsoft.ML.OnnxRuntime;

namespace Idigo.Vision;

/// <summary>One line of text. The place goes from 0 to 1 across the picture.</summary>
public sealed record OcrLine(string Text, double Confidence, double X, double Y, double Width, double Height, double Tilt);

/// <summary>
/// Reads the text in a picture (PP-OCRv6). A first model marks where text is. Each marked line is cut
/// out, turned straight, and read by a second model. The careful pair is slower and used for difficult pages.
/// </summary>
public sealed class OcrReader : IDisposable
{
    /// <summary>Stored with every result. Change it with the models, so that pictures are read again.</summary>
    public const int Version = 1;

    const int LineHeight = 48, Together = 6;
    const double LowestConfidence = 0.5;

    readonly InferenceSession find, read;
    readonly string[] letters;
    readonly double lowestScore;
    readonly int longest;

    public OcrReader(string folder, bool careful, int threads)
    {
        var kind = careful ? "-careful" : "";
        find = Models.Open(Path.Combine(folder, $"find{kind}.onnx"), threads);
        read = Models.Open(Path.Combine(folder, $"read{kind}.onnx"), threads);
        letters = File.ReadAllText(Path.Combine(folder, $"read{kind}.txt")).Split('\n');
        (lowestScore, longest) = careful ? (0.45, 1280) : (0.4, 736);
    }

    /// <summary>Whether a second look with the careful models is worth its time.</summary>
    public static bool IsDifficult(IReadOnlyCollection<OcrLine> lines) =>
        lines.Count > 60 || (lines.Count > 0 && lines.Average(l => l.Confidence) < 0.8);

    public List<OcrLine> Read(Pixels picture)
    {
        var boxes = new List<Box>();
        // A long screenshot is looked at in parts. Made small in one piece, its text could not be read.
        var part = picture.Height > 3 * picture.Width ? 2 * picture.Width : picture.Height;
        var overlap = part < picture.Height ? picture.Width / 2 : 0;
        for (var top = 0; ; top += part - overlap)
        {
            var height = Math.Min(part, picture.Height - top);
            var last = top + height >= picture.Height;
            // Each line belongs to the part in which it is further from the edge.
            var from = top == 0 ? 0 : top + overlap / 2;
            var to = last ? picture.Height : top + height - overlap / 2;
            boxes.AddRange(Find(picture.Rows(top, height)).Select(b => b with { Y = b.Y + top }).Where(b => b.Y >= from && b.Y < to));
            if (last) break;
        }
        return InReadingOrder(ReadLines(picture, boxes), picture);
    }

    // ------------------------------------------------------------ where the text is

    List<Box> Find(Pixels picture)
    {
        // Very wide pictures may be larger, or nothing would be left of their height.
        var scale = Math.Min(1, Math.Max((double)longest / picture.Longest, Math.Min(longest / 2.0 / picture.Shortest, 3.0 * longest / picture.Longest)));
        int Size(int side) => Math.Max(32, (int)Math.Round(side * scale / 32) * 32);
        var small = picture.Resize(Size(picture.Width), Size(picture.Height));

        // These models learned from pictures with blue first.
        var count = small.Width * small.Height;
        var input = new float[3 * count];
        for (var i = 0; i < count; i++)
        {
            input[i] = (small.Data[i * 4 + 2] / 255f - 0.485f) / 0.229f;
            input[i + count] = (small.Data[i * 4 + 1] / 255f - 0.456f) / 0.224f;
            input[i + 2 * count] = (small.Data[i * 4] / 255f - 0.406f) / 0.225f;
        }
        using var value = OrtValue.CreateTensorValueFromMemory(input, [1, 3, small.Height, small.Width]);
        using var options = new RunOptions();
        using var output = find.Run(options, ["x"], [value], find.OutputNames);
        double x = (double)picture.Width / small.Width, y = (double)picture.Height / small.Height;
        return [.. TextAreas.Of(output[0].GetTensorDataAsSpan<float>(), small.Width, small.Height, lowestScore).Select(b => b.Scale(x, y)).Where(b => b.Width > 3 && b.Height > 3)];
    }

    // ------------------------------------------------------------ what the text says

    List<(Box Box, string Text, double Confidence)> ReadLines(Pixels picture, List<Box> boxes)
    {
        var lines = new List<(Box, string, double)>();
        foreach (var group in boxes.OrderBy(b => Lying(b).Width / Lying(b).Height).Chunk(Together))
        {
            var widths = group.Select(Lying).Select(b => Math.Max(1, (int)Math.Ceiling(LineHeight * b.Width / b.Height))).ToArray();
            var width = Math.Max(320, widths.Max());
            var input = new float[group.Length * 3 * LineHeight * width];
            for (var n = 0; n < group.Length; n++) Cut(picture, Lying(group[n]), widths[n], input.AsSpan(n * 3 * LineHeight * width), width);

            using var value = OrtValue.CreateTensorValueFromMemory(input, [group.Length, 3, LineHeight, width]);
            using var options = new RunOptions();
            using var output = read.Run(options, ["x"], [value], read.OutputNames);
            var scores = output[0].GetTensorDataAsSpan<float>();
            var each = scores.Length / group.Length;
            for (var n = 0; n < group.Length; n++)
            {
                var (text, confidence) = Letters(scores.Slice(n * each, each));
                if (text.Length > 0 && confidence >= LowestConfidence) lines.Add((group[n], text, confidence));
            }
        }
        return lines;
    }

    /// <summary>Text from top to bottom is laid on its side before it is read.</summary>
    static Box Lying(Box b) => b.Height >= 1.5 * b.Width ? new Box(b.X, b.Y, b.Height, b.Width, -b.Sin, b.Cos) : b;

    /// <summary>Cuts one line out of the picture, straight and 48 pixels high.</summary>
    static void Cut(Pixels picture, Box box, int width, Span<float> to, int stride)
    {
        // Large letters are measured at several points per pixel, so thin strokes do not disappear.
        var fine = Math.Max(1, (int)Math.Round(box.Height / LineHeight));
        double stepX = box.Width / (width * fine), stepY = box.Height / (LineHeight * fine);
        var data = picture.Data;
        for (var row = 0; row < LineHeight; row++)
        for (var column = 0; column < width; column++)
        {
            double r = 0, g = 0, b = 0;
            for (var n = 0; n < fine * fine; n++)
            {
                var across = (column * fine + n % fine + 0.5) * stepX - box.Width / 2;
                var down = (row * fine + n / fine + 0.5) * stepY - box.Height / 2;
                var x = Math.Clamp(box.X + across * box.Cos - down * box.Sin - 0.5, 0, picture.Width - 1);
                var y = Math.Clamp(box.Y + across * box.Sin + down * box.Cos - 0.5, 0, picture.Height - 1);
                int x0 = (int)x, y0 = (int)y;
                double fx = x - x0, fy = y - y0;
                var p = (y0 * picture.Width + x0) * 4;
                var right = x0 + 1 < picture.Width ? 4 : 0;
                var below = y0 + 1 < picture.Height ? picture.Width * 4 : 0;
                double a = (1 - fx) * (1 - fy), c = fx * (1 - fy), d = (1 - fx) * fy, e = fx * fy;
                r += a * data[p] + c * data[p + right] + d * data[p + below] + e * data[p + right + below];
                g += a * data[p + 1] + c * data[p + right + 1] + d * data[p + below + 1] + e * data[p + right + below + 1];
                b += a * data[p + 2] + c * data[p + right + 2] + d * data[p + below + 2] + e * data[p + right + below + 2];
            }
            var at = row * stride + column;
            var share = 1 / (127.5 * fine * fine);
            to[at] = (float)(b * share - 1);
            to[at + LineHeight * stride] = (float)(g * share - 1);
            to[at + 2 * LineHeight * stride] = (float)(r * share - 1);
        }
    }

    /// <summary>
    /// The model answers with one letter for each small step to the right. The same letter twice in a row
    /// is one letter, unless a "nothing" (0) lies between them.
    /// </summary>
    (string, double) Letters(ReadOnlySpan<float> scores)
    {
        var known = letters.Length + 2; // nothing, the letters, a space
        var text = new System.Text.StringBuilder();
        var (previous, sum, count) = (0, 0.0, 0);
        for (; !scores.IsEmpty; scores = scores[known..])
        {
            var best = IndexOfLargest(scores[..known]);
            if (best != 0 && best != previous)
            {
                text.Append(best <= letters.Length ? letters[best - 1] : " ");
                sum += scores[best];
                count++;
            }
            previous = best;
        }
        return (text.ToString().Trim(), count == 0 ? 0 : sum / count);
    }

    static int IndexOfLargest(ReadOnlySpan<float> values)
    {
        var largest = new Vector<float>(float.MinValue);
        var i = 0;
        for (; i + Vector<float>.Count <= values.Length; i += Vector<float>.Count) largest = Vector.Max(largest, new Vector<float>(values[i..]));
        var max = float.MinValue;
        for (var n = 0; n < Vector<float>.Count; n++) max = Math.Max(max, largest[n]);
        for (; i < values.Length; i++) max = Math.Max(max, values[i]);
        return values.IndexOf(max);
    }

    /// <summary>Top to bottom. Lines next to each other go from left to right.</summary>
    static List<OcrLine> InReadingOrder(List<(Box Box, string Text, double Confidence)> lines, Pixels picture)
    {
        var rows = new List<List<(Box Box, string Text, double Confidence)>>();
        foreach (var line in lines.OrderBy(l => l.Box.Y))
        {
            var first = rows.Count > 0 ? rows[^1][0].Box : null;
            if (first is not null && line.Box.Y - first.Y < Math.Min(first.Height, line.Box.Height) / 2) rows[^1].Add(line);
            else rows.Add([line]);
        }
        return [.. rows.SelectMany(r => r.OrderBy(l => l.Box.X - l.Box.Width / 2)).Select(l =>
        {
            var box = Lying(l.Box);
            var tilt = Math.Round(Math.Atan2(box.Sin, box.Cos) * 180 / Math.PI, 1);
            // Its own sizes, as if the line were straight. The page turns it around its middle.
            if (Math.Abs(tilt) >= 0.5)
                return new OcrLine(l.Text, l.Confidence, (box.X - box.Width / 2) / picture.Width, (box.Y - box.Height / 2) / picture.Height, box.Width / picture.Width, box.Height / picture.Height, tilt);
            var (left, top, right, bottom) = box.Around();
            left = Math.Max(0, left / picture.Width);
            top = Math.Max(0, top / picture.Height);
            return new OcrLine(l.Text, l.Confidence, left, top, Math.Min(1, right / picture.Width) - left, Math.Min(1, bottom / picture.Height) - top, 0);
        })];
    }

    public void Dispose()
    {
        find.Dispose();
        read.Dispose();
    }
}

/// <summary>A rectangle that can be tilted: its middle, its sizes, and the direction of its text.</summary>
sealed record Box(double X, double Y, double Width, double Height, double Cos, double Sin)
{
    /// <summary>From the small picture to the large one. Both directions differ a little, because of rounding.</summary>
    public Box Scale(double x, double y)
    {
        double cos = Cos * x, sin = Sin * y, along = Math.Sqrt(cos * cos + sin * sin), across = Math.Sqrt(Sin * x * (Sin * x) + Cos * y * (Cos * y));
        return new Box(X * x, Y * y, Width * along, Height * across, cos / along, sin / along);
    }

    public (double Left, double Top, double Right, double Bottom) Around()
    {
        double x = (Math.Abs(Cos) * Width + Math.Abs(Sin) * Height) / 2, y = (Math.Abs(Sin) * Width + Math.Abs(Cos) * Height) / 2;
        return (X - x, Y - y, X + x, Y + y);
    }
}
