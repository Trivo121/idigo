namespace Idigo.Vision;

/// <summary>An upright picture without transparency: 4 bytes per pixel (red, green, blue, unused), row by row.</summary>
public sealed record Pixels(byte[] Data, int Width, int Height)
{
    public int Longest => Math.Max(Width, Height);
    public int Shortest => Math.Min(Width, Height);

    public Pixels Rows(int top, int height) => height == Height ? this : new(Data.AsSpan(top * Width * 4, height * Width * 4).ToArray(), Width, height);

    /// <summary>
    /// Shrinks or enlarges with a smooth (bicubic) filter that looks at every source pixel. It follows
    /// Python's Pillow, because the picture model was tested with that.
    /// </summary>
    public Pixels Resize(int width, int height)
    {
        if (width == Width && height == Height) return this;
        var across = new Weights(Width, width);
        var down = new Weights(Height, height);

        var half = new byte[width * Height * 4];
        Parallel.For(0, Height, Threads, y =>
        {
            var from = Data.AsSpan(y * Width * 4, Width * 4);
            var to = half.AsSpan(y * width * 4, width * 4);
            for (var x = 0; x < width; x++)
            {
                var (start, weights) = across.At(x);
                float r = 0, g = 0, b = 0;
                for (int n = 0, p = start * 4; n < weights.Length; n++, p += 4)
                {
                    r += weights[n] * from[p];
                    g += weights[n] * from[p + 1];
                    b += weights[n] * from[p + 2];
                }
                (to[x * 4], to[x * 4 + 1], to[x * 4 + 2], to[x * 4 + 3]) = (Round(r), Round(g), Round(b), 255);
            }
        });

        var result = new byte[width * height * 4];
        Parallel.For(0, height, Threads, () => new float[width * 4], (y, _, sums) =>
        {
            var (start, weights) = down.At(y);
            Array.Clear(sums);
            for (var n = 0; n < weights.Length; n++)
            {
                var row = half.AsSpan((start + n) * width * 4, width * 4);
                var weight = weights[n];
                for (var i = 0; i < row.Length; i++) sums[i] += weight * row[i];
            }
            var to = result.AsSpan(y * width * 4, width * 4);
            for (var i = 0; i < to.Length; i++) to[i] = Round(sums[i]);
            return sums;
        }, _ => { });
        return new Pixels(result, width, height);
    }

    /// <summary>How many threads one picture may use. The indexer sets it from the speed setting.</summary>
    public static ParallelOptions Threads { get; } = new() { MaxDegreeOfParallelism = 2 };

    static byte Round(float value) => (byte)Math.Clamp((int)(value + 0.5f), 0, 255);

    sealed class Weights
    {
        readonly int[] starts;
        readonly float[][] weights;

        public Weights(int from, int to)
        {
            (starts, weights) = (new int[to], new float[to][]);
            var scale = (double)from / to;
            var spread = Math.Max(scale, 1);
            var reach = 2 * spread;
            for (var i = 0; i < to; i++)
            {
                var centre = (i + 0.5) * scale;
                var start = Math.Max(0, (int)(centre - reach + 0.5));
                var end = Math.Min(from, (int)(centre + reach + 0.5));
                var own = new double[end - start];
                for (var n = 0; n < own.Length; n++) own[n] = Cubic((start + n + 0.5 - centre) / spread);
                var sum = own.Sum();
                (starts[i], weights[i]) = (start, [.. own.Select(w => (float)(w / sum))]);
            }
        }

        public (int Start, float[] Weights) At(int i) => (starts[i], weights[i]);

        static double Cubic(double x)
        {
            const double a = -0.5;
            x = Math.Abs(x);
            return x < 1 ? ((a + 2) * x - (a + 3)) * x * x + 1 : x < 2 ? (((x - 5) * x + 8) * x - 4) * a : 0;
        }
    }
}
