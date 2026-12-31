namespace Idigo.Vision;

/// <summary>
/// Turns the first model's answer into rectangles. The answer says for each pixel how sure it is that
/// there is text. Pixels that touch each other form an area, and each area gets the smallest rectangle around it.
/// </summary>
static class TextAreas
{
    const float Sure = 0.2f;
    const double Grow = 1.4;
    const int Most = 1000;

    public static List<Box> Of(ReadOnlySpan<float> map, int width, int height, double lowestScore)
    {
        var boxes = new List<Box>();
        var seen = new bool[map.Length];
        var open = new Stack<int>();
        var rows = new SortedDictionary<int, (int Left, int Right)>();
        for (var start = 0; start < map.Length && boxes.Count < Most; start++)
        {
            if (seen[start] || map[start] <= Sure) continue;
            rows.Clear();
            seen[start] = true;
            open.Push(start);
            while (open.TryPop(out var at))
            {
                var (y, x) = Math.DivRem(at, width);
                rows[y] = rows.TryGetValue(y, out var r) ? (Math.Min(r.Left, x), Math.Max(r.Right, x)) : (x, x);
                for (var ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                {
                    var next = ny * width + nx;
                    if (seen[next] || map[next] <= Sure) continue;
                    seen[next] = true;
                    open.Push(next);
                }
            }
            if (rows.Count < 3) continue;
            var box = Smallest(Hull([.. rows.SelectMany(r => new (double, double)[] { (r.Value.Left, r.Key), (r.Value.Right, r.Key) })]));
            if (Math.Min(box.Width, box.Height) < 3 || Score(map, width, height, box) < lowestScore) continue;
            // The model marks only the middle of each line, so the rectangle must grow to hold the letters.
            var more = box.Width * box.Height * Grow / (box.Width + box.Height);
            // Half a pixel, because a pixel's middle is not its corner.
            boxes.Add(box with { X = box.X + 0.5, Y = box.Y + 0.5, Width = box.Width + more, Height = box.Height + more });
        }
        return boxes;
    }

    /// <summary>The outline without dents, from left to right along the bottom and back along the top.</summary>
    static List<(double X, double Y)> Hull((double X, double Y)[] points)
    {
        Array.Sort(points);
        var hull = new List<(double X, double Y)>();
        foreach (var direction in (IEnumerable<(double X, double Y)>[])[points, points.Reverse()])
        {
            var start = hull.Count;
            foreach (var p in direction)
            {
                while (hull.Count >= start + 2 && Turn(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;

        static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    }

    /// <summary>The smallest rectangle always lies along one side of the outline, so each side is tried.</summary>
    static Box Smallest(List<(double X, double Y)> hull)
    {
        Box? best = null;
        for (var i = 0; i < hull.Count; i++)
        {
            var (a, b) = (hull[i], hull[(i + 1) % hull.Count]);
            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (length == 0) continue;
            double cos = (b.X - a.X) / length, sin = (b.Y - a.Y) / length;
            // Text runs more across than down, and to the right.
            if (Math.Abs(sin) > Math.Abs(cos)) (cos, sin) = (sin, -cos);
            if (cos < 0) (cos, sin) = (-cos, -sin);
            double left = double.MaxValue, right = double.MinValue, top = double.MaxValue, bottom = double.MinValue;
            foreach (var (x, y) in hull)
            {
                double u = x * cos + y * sin, v = y * cos - x * sin;
                (left, right, top, bottom) = (Math.Min(left, u), Math.Max(right, u), Math.Min(top, v), Math.Max(bottom, v));
            }
            if (best is not null && (right - left) * (bottom - top) >= best.Width * best.Height) continue;
            double middleU = (left + right) / 2, middleV = (top + bottom) / 2;
            best = new Box(middleU * cos - middleV * sin, middleU * sin + middleV * cos, right - left, bottom - top, cos, sin);
        }
        return best!;
    }

    /// <summary>How sure the model is on average, inside the rectangle.</summary>
    static double Score(ReadOnlySpan<float> map, int width, int height, Box box)
    {
        var (left, top, right, bottom) = box.Around();
        double sum = 0;
        var count = 0;
        for (var y = Math.Max(0, (int)top); y <= Math.Min(height - 1, bottom + 1); y++)
        for (var x = Math.Max(0, (int)left); x <= Math.Min(width - 1, right + 1); x++)
        {
            double dx = x - box.X, dy = y - box.Y;
            if (Math.Abs(dx * box.Cos + dy * box.Sin) > box.Width / 2 + 0.01 || Math.Abs(dy * box.Cos - dx * box.Sin) > box.Height / 2 + 0.01) continue;
            sum += map[y * width + x];
            count++;
        }
        return count == 0 ? 0 : sum / count;
    }
}
