using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>A series's line on the plot: its points in order, in runs that a gap in the data (NaN, an infinity) separates.</summary>
/// <param name="Points">The points of all runs.</param>
/// <param name="RunEnds">For each run, the index after its last point.</param>
/// <param name="Sources">For each point, the place of its value in the data, -1 for one that only keeps the line's course; <c>null</c> when nobody asked.</param>
internal readonly record struct SkUiChartLine(SKPoint[] Points, int[] RunEnds, int[]? Sources = null);

/// <summary>
/// Turns values into what is drawn on a plot of a given size: x grows to the right, y down, the plot's top left corner is 0, 0.
/// </summary>
internal static class SkUiChartGeometry
{
    // How far beyond the plot, in plots, anything is drawn. The plot clips it anyway, and Skia loses precision with huge coordinates.
    private const double Nearest = -100;
    private const double Farthest = 101;
    // The part of an axis a value can be at: the largest doubles divided by a short axis are infinite.
    private const double LargestFraction = 1e300;

    /// <summary>
    /// The line through the points. With more than two points per pixel column (<paramref name="columns"/> of them over the width)
    /// and ascending <paramref name="xs"/>, each column keeps its lowest and highest point: the line looks the same, and its cost
    /// follows the width, not the data. Points beyond the axis are left out, but for the nearest on each side.
    /// </summary>
    public static SkUiChartLine Line(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, SkUiChartScale xAxis, SkUiChartScale yAxis, SKSize plot, int columns, bool keepsSources = false)
    {
        var count = Math.Min(xs.Length, ys.Length);
        xs = xs[..count];
        ys = ys[..count];
        var ascending = Visible(xs, xAxis, out var from, out var to);
        var points = new LinePoints(plot, Math.Min(to - from, Math.Max(1, columns) * 2 + 4), keepsSources);
        var runEnds = new List<int>();
        var thin = ascending && columns > 0 && to - from > columns * 2;
        var index = from;
        while (index < to)
        {
            if (!IsPoint(xs[index], ys[index]))
            {
                index++;
                continue;
            }
            var end = index + 1;
            while (end < to && IsPoint(xs[end], ys[end]))
                end++;
            points.StartRun();
            if (thin)
                AddColumns(points, xs, ys, index, end, xAxis, yAxis, columns);
            else
                for (var i = index; i < end; i++)
                    points.Add(xAxis.Fraction(xs[i]), yAxis.Fraction(ys[i]), i);
            runEnds.Add(points.Count);
            index = end;
        }
        return new SkUiChartLine(points.ToArray(), runEnds.ToArray(), points.Sources?.ToArray());
    }

    /// <summary>
    /// The width of one x position on the axis, as a part of it (0 to 1): the smallest distance between two different x values of
    /// the bars. The whole axis with one of them.
    /// </summary>
    public static double Band(IEnumerable<double> xs, SkUiChartScale xAxis) => Band(Spacing(xs), xAxis);

    /// <summary><see cref="Band(IEnumerable{double}, SkUiChartScale)"/> with the <see cref="Spacing"/> known.</summary>
    public static double Band(double spacing, SkUiChartScale xAxis) => Math.Min(1, spacing / (xAxis.Maximum - xAxis.Minimum));

    /// <summary>The smallest distance between two different x values; infinite with fewer than two.</summary>
    public static double Spacing(IEnumerable<double> xs)
    {
        var sorted = xs.Where(double.IsFinite).Order().ToArray();
        var spacing = double.PositiveInfinity;
        for (var index = 1; index < sorted.Length; index++)
            if (sorted[index] > sorted[index - 1])
                spacing = Math.Min(spacing, sorted[index] - sorted[index - 1]);
        return spacing;
    }

    /// <summary>
    /// The rectangle of a bar. Bars at the same x share <paramref name="band"/> of the axis: this one is <paramref name="slot"/> of
    /// <paramref name="slots"/> side by side, with <paramref name="gap"/> (0 to 1) of the band free between two positions. A bar is
    /// at least <paramref name="minimumWidth"/> wide, so many of them stay visible, and at most <paramref name="maximumWidth"/>: the bars of
    /// a position stay together then. <c>null</c> for a gap in the data.
    /// </summary>
    public static SKRect? Bar(double x, SkUiChartSpan span, double band, int slot, int slots, double gap, float minimumWidth, SkUiChartScale xAxis, SkUiChartScale yAxis, SKSize plot,
        double maximumWidth = double.PositiveInfinity)
    {
        if (span.IsEmpty || !double.IsFinite(x))
            return null;
        var group = Math.Min(band * (1 - gap) * plot.Width, maximumWidth * slots);
        var width = group / slots;
        var center = Near(xAxis.Fraction(x)) * plot.Width - group / 2 + (slot + 0.5) * width;
        width = Math.Max(width, minimumWidth);
        var from = Y(span.From, yAxis, plot);
        var to = Y(span.To, yAxis, plot);
        return new SKRect((float)(center - width / 2), Math.Min(from, to), (float)(center + width / 2), Math.Max(from, to));
    }

    /// <summary>Adds the line's runs to a path. A run of one point has no line: the chart marks it.</summary>
    public static void AddLine(SKPathBuilder path, SkUiChartLine line, bool isSmooth)
    {
        var from = 0;
        foreach (var end in line.RunEnds)
        {
            var run = line.Points.AsSpan(from, end - from);
            from = end;
            if (run.Length < 2)
                continue;
            path.MoveTo(run[0]);
            AddSegments(path, run, isSmooth);
        }
    }

    /// <summary>Adds the areas between the line's runs and <paramref name="baseline"/> (a y on the plot).</summary>
    public static void AddArea(SKPathBuilder path, SkUiChartLine line, float baseline, bool isSmooth)
    {
        var from = 0;
        foreach (var end in line.RunEnds)
        {
            var run = line.Points.AsSpan(from, end - from);
            from = end;
            if (run.Length < 2)
                continue;
            path.MoveTo(run[0].X, baseline);
            path.LineTo(run[0]);
            AddSegments(path, run, isSmooth);
            path.LineTo(run[^1].X, baseline);
            path.Close();
        }
    }

    /// <summary>The y on the plot that bars and areas start from: zero, or the axis's end nearest to it.</summary>
    public static float Baseline(SkUiChartScale yAxis, SKSize plot) => Y(Math.Clamp(0, yAxis.Minimum, yAxis.Maximum), yAxis, plot);

    private static bool IsPoint(double x, double y) => double.IsFinite(x) && double.IsFinite(y);

    /// <summary>
    /// Whether the x values never go back (gaps aside), and then which points the axis needs: those on it and the nearest on each side.
    /// </summary>
    private static bool Visible(ReadOnlySpan<double> xs, SkUiChartScale xAxis, out int from, out int to)
    {
        (from, to) = (0, xs.Length);
        var last = double.NegativeInfinity;
        for (var index = 0; index < xs.Length; index++)
        {
            var x = xs[index];
            if (!double.IsFinite(x))
                continue;
            if (x < last)
            {
                (from, to) = (0, xs.Length);
                return false;
            }
            last = x;
            if (x < xAxis.Minimum)
                from = index;
            else if (x > xAxis.Maximum && to == xs.Length)
                to = index + 1;
        }
        return true;
    }

    private static void AddColumns(LinePoints points, ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, int from, int to,
        SkUiChartScale xAxis, SkUiChartScale yAxis, int columns)
    {
        // The run's own ends stay, so the line starts and stops where the data does.
        Add(from, xs, ys);
        var index = from + 1;
        while (index < to - 1)
        {
            var column = Column(xs[index]);
            var (lowest, highest) = (index, index);
            for (index++; index < to - 1 && Column(xs[index]) == column; index++)
            {
                if (ys[index] < ys[lowest])
                    lowest = index;
                if (ys[index] > ys[highest])
                    highest = index;
            }
            var (first, second) = (Math.Min(lowest, highest), Math.Max(lowest, highest));
            Add(first, xs, ys);
            if (second != first)
                Add(second, xs, ys);
        }
        if (to - from > 1)
            Add(to - 1, xs, ys);
        return;

        double Column(double x) => Math.Floor(xAxis.Fraction(x) * columns);

        void Add(int point, ReadOnlySpan<double> allXs, ReadOnlySpan<double> allYs) => points.Add(xAxis.Fraction(allXs[point]), yAxis.Fraction(allYs[point]), point);
    }

    private static float Y(double value, SkUiChartScale yAxis, SKSize plot) => (float)((1 - Near(yAxis.Fraction(value))) * plot.Height);

    private static double Near(double fraction) => Math.Clamp(fraction, Nearest, Farthest);

    private static void AddSegments(SKPathBuilder path, ReadOnlySpan<SKPoint> run, bool isSmooth)
    {
        if (!isSmooth || run.Length < 3)
        {
            for (var index = 1; index < run.Length; index++)
                path.LineTo(run[index]);
            return;
        }
        // A monotone cubic (Fritsch and Carlson): it passes through every point and never rises above or falls below its two
        // neighbours, so a smooth line shows no value the data does not have.
        var tangent = 0f;
        var slope = Slope(run[0], run[1]);
        for (var index = 1; index < run.Length; index++)
        {
            var (start, end) = (run[index - 1], run[index]);
            var third = (end.X - start.X) / 3;
            if (index == 1)
                tangent = slope;
            var next = index + 1 < run.Length ? Slope(end, run[index + 1]) : slope;
            var endTangent = index + 1 < run.Length ? Tangent(slope, next, end.X - start.X, run[index + 1].X - end.X) : slope;
            if (third > 0)
                path.CubicTo(start.X + third, start.Y + tangent * third, end.X - third, end.Y - endTangent * third, end.X, end.Y);
            else
                path.LineTo(end); // two values at one x, or data that goes back
            (tangent, slope) = (endTangent, next);
        }
    }

    private static float Slope(SKPoint from, SKPoint to) => to.X > from.X ? (to.Y - from.Y) / (to.X - from.X) : 0;

    /// <summary>The tangent between two segments: flat at a peak or a dip, else their weighted harmonic mean.</summary>
    private static float Tangent(float before, float after, float widthBefore, float widthAfter)
    {
        if (before * after <= 0)
            return 0;
        var (first, second) = (2 * widthAfter + widthBefore, widthAfter + 2 * widthBefore);
        return (first + second) / (first / before + second / after);
    }

    /// <summary>
    /// Collects a line's points, given as parts of the plot. Beyond the limits a line runs along them: where it crosses one it gets a
    /// point, so the part inside keeps its course. (Moving a far point to the limit instead would turn the line that leads to it.)
    /// </summary>
    private sealed class LinePoints(SKSize plot, int capacity, bool keepsSources)
    {
        private readonly List<SKPoint> _points = new(capacity);
        private (double X, double Y)? _last;

        public int Count => _points.Count;

        public List<int>? Sources { get; } = keepsSources ? new List<int>(capacity) : null;

        public void StartRun() => _last = null;

        public void Add(double x, double y, int source)
        {
            (x, y) = (Math.Clamp(x, -LargestFraction, LargestFraction), Math.Clamp(y, -LargestFraction, LargestFraction));
            if (_last is { } last && !(IsNear(last.X) && IsNear(last.Y) && IsNear(x) && IsNear(y)))
                AddCrossings(last, (x, y));
            _last = (x, y);
            Put(x, y, source);
        }

        public SKPoint[] ToArray() => _points.ToArray();

        private static bool IsNear(double fraction) => fraction is >= Nearest and <= Farthest;

        private void AddCrossings((double X, double Y) from, (double X, double Y) to)
        {
            // Measured from the end nearer to the plot: from the other one, a crossing near the plot can round to the end of the way.
            var isReversed = Distance(from) > Distance(to);
            if (isReversed)
                (from, to) = (to, from);
            Span<double> crossings = [Crossing(from.X, to.X, Nearest), Crossing(from.X, to.X, Farthest), Crossing(from.Y, to.Y, Nearest), Crossing(from.Y, to.Y, Farthest)];
            crossings.Sort();
            if (isReversed)
                crossings.Reverse();
            foreach (var at in crossings)
                if (at is > 0 and < 1)
                    Put(from.X * (1 - at) + to.X * at, from.Y * (1 - at) + to.Y * at, -1);
        }

        private static double Distance((double X, double Y) point) => Math.Max(Math.Abs(point.X), Math.Abs(point.Y));

        /// <summary>Where between two values, as a part of the way, <paramref name="limit"/> is; outside 0 to 1 when it is not between them.</summary>
        private static double Crossing(double from, double to, double limit) => from < limit == to < limit ? -1 : (limit - from) / (to - from);

        private void Put(double x, double y, int source)
        {
            _points.Add(new SKPoint((float)(Near(x) * plot.Width), (float)((1 - Near(y)) * plot.Height)));
            Sources?.Add(source);
        }
    }
}
