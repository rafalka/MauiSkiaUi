using MauiSkiaUi.Charts;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>SkiaUi.Maui.Charts: lines, areas, bars and stacks on a plot of 100 by 50.</summary>
public class ChartGeometryTests
{
    private static readonly SKSize Plot = new(100, 50);

    private static SkUiChartScale Axis(double minimum, double maximum) =>
        SkUiChartScale.Numeric(default, minimum, maximum, 5, null, System.Globalization.CultureInfo.InvariantCulture);

    private static SkUiChartLine Line(double[] xs, double[] ys, SkUiChartScale? x = null, SkUiChartScale? y = null, int columns = 100) =>
        SkUiChartGeometry.Line(xs, ys, x ?? Axis(0, 10), y ?? Axis(0, 10), Plot, columns);

    private static double[] Ramp(int count, double last) => Enumerable.Range(0, count).Select(i => last * i / (count - 1)).ToArray();

    [Fact]
    public void PointsLieOnThePlot()
    {
        var line = Line([0, 5, 10], [0, 10, 5]);

        Assert.Equal([new SKPoint(0, 50), new SKPoint(50, 0), new SKPoint(100, 25)], line.Points);
        Assert.Equal([3], line.RunEnds);
    }

    [Fact]
    public void GapsSplitTheLine()
    {
        var line = Line([0, 1, 2, 3, 4, 5], [1, double.NaN, 2, 3, double.PositiveInfinity, 4]);

        Assert.Equal([1, 3, 4], line.RunEnds);
        Assert.Equal(4, line.Points.Length);
        Assert.Empty(Line([], []).RunEnds);
        Assert.Empty(Line([1, 2], [double.NaN, double.NaN]).Points);
        Assert.Equal(2, Line([1, 2, 3], [1, 2]).Points.Length); // the shorter list decides
    }

    [Fact]
    public void ManyPointsKeepEachColumnsExtremes()
    {
        const int Count = 100_000;
        var xs = Ramp(Count, 10);
        var ys = xs.Select(x => 5 + Math.Sin(x * 3)).ToArray();
        ys[31_234] = 10; // a peak of one point
        ys[71_234] = 0;

        var line = Line(xs, ys);

        Assert.InRange(line.Points.Length, 100, 2 * 100 + 4);
        Assert.Equal(0, line.Points.Min(point => point.Y), 3f);
        Assert.Equal(50, line.Points.Max(point => point.Y), 3f);
        Assert.Equal(0, line.Points[0].X);
        Assert.Equal(100, line.Points[^1].X, 3f);
        Assert.Equal(line.Points.OrderBy(point => point.X).Select(point => point.X), line.Points.Select(point => point.X));
    }

    [Fact]
    public void PointsThatGoBackAreAllKept()
    {
        var xs = Ramp(1000, 10);
        Array.Reverse(xs);

        Assert.Equal(1000, Line(xs, xs, columns: 10).Points.Length);
    }

    [Fact]
    public void PointsBeyondTheAxisLeaveTheirNearestNeighbours()
    {
        var line = Line(Ramp(101, 100), Ramp(101, 100), Axis(40, 50), Axis(0, 100));

        Assert.Equal(13, line.Points.Length); // 39 to 51
        Assert.Equal(-10, line.Points[0].X, 3f);
        Assert.Equal(110, line.Points[^1].X, 3f);

        // Skia gets no coordinate it cannot hold.
        Assert.All(Line([0, 10], [-1e300, 1e300]).Points, point => Assert.InRange(point.Y, -1e5f, 1e5f));
    }

    [Theory]
    [InlineData(0, 0, 1000, 10)] // both neighbours of the visible part are far beyond the plot
    [InlineData(-1e9, -1e7 + 1, 100.5, 1.005)]
    [InlineData(100, 1, 1e12, 1e10)]
    [InlineData(100, 1, 1e30, 1e28)]
    [InlineData(-1e30, -1e28, 101, 1)]
    public void ALineToAFarPointKeepsItsCourse(double x1, double y1, double x2, double y2)
    {
        var (x, y) = (Axis(100, 101), Axis(0, 10));
        var line = Line([x1, x2], [y1, y2], x, y);

        foreach (var at in new[] { 100.1, 100.25, 100.4 })
        {
            // From the nearer point: from the other one, the difference would be lost in rounding.
            var (nearX, nearY) = Math.Abs(x1) < Math.Abs(x2) ? (x1, y1) : (x2, y2);
            var expected = (1 - y.Fraction(nearY + (y2 - y1) / (x2 - x1) * (at - nearX))) * Plot.Height;
            Assert.Equal(expected, YAt(line.Points, (float)(x.Fraction(at) * Plot.Width)), 0.1);
        }
        Assert.All(line.Points, point => Assert.True(Math.Abs(point.X) <= 10_100 && Math.Abs(point.Y) <= 5_050, point.ToString()));
    }

    /// <summary>A sentinel value beside the plot: the line to it leaves the plot upright, whichever of the two points comes first.</summary>
    [Theory]
    [InlineData(1e31)]
    [InlineData(double.MaxValue)]
    public void ALineToASentinelIsUpright(double sentinel)
    {
        var (x, y) = (Axis(100, 101), Axis(0, 0.5));
        foreach (var line in new[] { Line([0, 101], [sentinel, 0.25], x, y), Line([101, 202], [0.25, sentinel], x, y) })
        {
            var next = Array.FindIndex(line.Points, point => point.Y is > 0 and < 50);
            foreach (var neighbour in new[] { next - 1, next + 1 }.Where(index => index >= 0 && index < line.Points.Length))
                Assert.Equal(100, line.Points[neighbour].X, 0.1);
        }
    }

    /// <summary>A line that passes the plot far outside of it must not be cut short through it.</summary>
    [Fact]
    public void ALinePastTheFarCornerStaysOutOfThePlot()
    {
        var line = Line([-1000, 1e7], [1e7, -1000]);

        for (var index = 1; index < line.Points.Length; index++)
            for (var step = 0; step <= 1000; step++)
            {
                var (from, to) = (line.Points[index - 1], line.Points[index]);
                var point = new SKPoint(from.X + (to.X - from.X) * step / 1000, from.Y + (to.Y - from.Y) * step / 1000);
                Assert.False(new SKRect(0, 0, Plot.Width, Plot.Height).Contains(point), point.ToString());
            }
    }

    [Fact]
    public void AGapInTheXValuesKeepsTheLineThin()
    {
        var xs = Ramp(100_000, 10);
        var ys = xs.ToArray();
        xs[50_000] = double.NaN;

        var line = Line(xs, ys);

        Assert.Equal(2, line.RunEnds.Length);
        Assert.InRange(line.Points.Length, 100, 2 * 100 + 8);
        Assert.InRange(Line(xs, ys, Axis(4, 6)).Points.Length, 100, 2 * 100 + 8);
    }

    private static float YAt(SKPoint[] points, float x)
    {
        var next = Array.FindIndex(points, point => point.X >= x);
        var (from, to) = (points[next - 1], points[next]);
        return from.Y + (to.Y - from.Y) * (x - from.X) / (to.X - from.X);
    }

    [Fact]
    public void StacksGrowUpAndDownOnTheirOwn()
    {
        var stack = new SkUiChartStack();
        double[] xs = [0, 1, 2];

        Assert.Equal([new(0, 3), new(0, -2), SkUiChartSpan.None], stack.Add(xs, [3, -2, double.NaN]));
        Assert.Equal([new(0, -1), new(0, 4), new SkUiChartSpan(0, 5)], stack.Add(xs, [-1, 4, 5]));
        Assert.Equal([new(3, 5), new(-2, -5), new SkUiChartSpan(5, 6)], stack.Add(xs, [2, -3, 1]));
        Assert.Equal((-5, 6), (stack.Range.Minimum, stack.Range.Maximum));
        Assert.Equal((0, 0), (new SkUiChartStack().Range.Minimum, new SkUiChartStack().Range.Maximum));
    }

    [Fact]
    public void StacksAlignByXNotByIndex()
    {
        var stack = new SkUiChartStack();
        stack.Add([0, 1, 2], [1, 2, 3]);

        Assert.Equal([new SkUiChartSpan(3, 13)], stack.Add([2], [10]));
    }

    [Fact]
    public void BarsShareTheirBand()
    {
        var x = SkUiChartScale.Category(["a", "b"], 5);
        var y = Axis(-10, 10);
        var band = SkUiChartGeometry.Band([0, 1, 0, 1], x);
        Assert.Equal(0.5, band, 9);

        var first = SkUiChartGeometry.Bar(0, new(0, 10), band, 0, 2, 0.2, 1, x, y, Plot)!.Value;
        var second = SkUiChartGeometry.Bar(0, new(0, -5), band, 1, 2, 0.2, 1, x, y, Plot)!.Value;

        Assert.Equal((5f, 25f, 0f, 25f), (Round(first.Left), Round(first.Right), Round(first.Top), Round(first.Bottom)));
        Assert.Equal((25f, 45f, 25f, 37.5f), (Round(second.Left), Round(second.Right), Round(second.Top), Round(second.Bottom)));
        var far = SkUiChartGeometry.Bar(1e300, new(0, 1e300), band, 0, 1, 0.2, 1, x, y, Plot)!.Value;
        Assert.True(float.IsFinite(far.Left) && float.IsFinite(far.Width) && float.IsFinite(far.Height) && far.Left > Plot.Width);
        Assert.Null(SkUiChartGeometry.Bar(0, SkUiChartSpan.None, band, 0, 1, 0.2, 1, x, y, Plot));

        static float Round(float value) => MathF.Round(value, 3);
    }

    [Fact]
    public void ManyBarsStayVisibleAndOneBarHasTheWholeBand()
    {
        var x = Axis(0, 10_000);
        var band = SkUiChartGeometry.Band(Ramp(10_001, 10_000), x);
        var bar = SkUiChartGeometry.Bar(5000, new(0, 1), band, 0, 1, 0.2, 1, x, Axis(0, 1), Plot)!.Value;

        Assert.Equal(1, bar.Width, 3f);
        Assert.Equal(50, bar.MidX, 3f);
        Assert.Equal(1, SkUiChartGeometry.Band([7, 7, double.NaN], x));
        Assert.Equal(1, SkUiChartGeometry.Band([], x));
    }

    [Theory]
    [InlineData(-10, 10, 25)]
    [InlineData(5, 10, 50)] // zero is below the axis
    [InlineData(-10, -5, 0)]
    public void BarsStartFromZeroOrTheNearestEnd(double minimum, double maximum, float expected) =>
        Assert.Equal(expected, SkUiChartGeometry.Baseline(Axis(minimum, maximum), Plot), 3f);

    [Fact]
    public void ASmoothLinePassesItsPointsAndStaysBetweenThem()
    {
        var line = Line([0, 1, 2, 3, 6, 10], [0, 0, 9, 9, 1, 10]);
        using var builder = new SKPathBuilder();
        SkUiChartGeometry.AddLine(builder, line, isSmooth: true);
        using var path = builder.Detach();
        using var measure = new SKPathMeasure(path);

        for (var distance = 0f; distance <= measure.Length; distance += 0.25f)
        {
            Assert.True(measure.GetPosition(distance, out var position));
            var next = Array.FindIndex(line.Points, point => point.X >= position.X - 0.001f);
            var (before, after) = (line.Points[Math.Max(0, next - 1)], line.Points[next]);
            Assert.InRange(position.Y, Math.Min(before.Y, after.Y) - 0.05f, Math.Max(before.Y, after.Y) + 0.05f);
        }
        Assert.Equal(line.Points.Length - 1, Verbs(path).Count(verb => verb == SKPathVerb.Cubic));
        Assert.Equal(line.Points[^1], path.LastPoint);
    }

    [Fact]
    public void ASmoothLineSurvivesValuesAtOneX()
    {
        using var builder = new SKPathBuilder();
        SkUiChartGeometry.AddLine(builder, Line([1, 1, 1, 0, 5], [1, 5, 3, 2, 2]), isSmooth: true);
        using var path = builder.Detach();

        Assert.All(path.Points, point => Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y)));
    }

    [Fact]
    public void AreasCloseAtTheBaselineRunByRun()
    {
        var line = Line([0, 2, 4, 5, 6, 10], [5, 5, double.NaN, 3, double.NaN, 5]); // a run of two, then of one, then of one
        using var builder = new SKPathBuilder();
        SkUiChartGeometry.AddArea(builder, line, 50, isSmooth: false);
        using var path = builder.Detach();

        Assert.Equal(new SKRect(0, 25, 20, 50), path.Bounds);
        Assert.Equal(1, Verbs(path).Count(verb => verb == SKPathVerb.Close));
    }

    private static List<SKPathVerb> Verbs(SKPath path)
    {
        var verbs = new List<SKPathVerb>();
        using var iterator = path.CreateRawIterator();
        var points = new SKPoint[4];
        while (iterator.Next(points) is var verb && verb != SKPathVerb.Done)
            verbs.Add(verb);
        return verbs;
    }
}
