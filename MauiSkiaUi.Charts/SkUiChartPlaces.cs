using SkiaSharp;

namespace MauiSkiaUi.Charts;

/// <summary>One point of a chart by numbers: the item of the model and the place in it.</summary>
internal readonly record struct SkUiChartPlace(int Item, int Index);

/// <summary>Where the points of a chart are on its plot, in left to right coordinates: finds the one a pointer means, and those at the same x.</summary>
internal sealed class SkUiChartPlaces(SkUiChartModel model, SkUiChartScale xAxis, SkUiChartScale yAxis, SKSize plot, double barSpacing, double maximumBarWidth)
{
    private const double Tolerance = 0.01; // DIPs
    private const double AxisTolerance = 1e-9; // of the axis

    /// <summary>The different x of all points on the axis, ascending.</summary>
    public double[] Stops => field ??= [.. AllPlaces().Select(place => model.Items[place.Item].Xs[place.Index]).Distinct().Order()];

    /// <summary>The width of all bars of a position together; 0 without bars.</summary>
    public double BarGroupWidth => model.BarSlots == 0 ? 0 : Math.Min(Band * (1 - barSpacing) * plot.Width, maximumBarWidth * model.BarSlots);

    private double Band => SkUiChartGeometry.Band(model.BarSpacing, xAxis);

    public float X(double x) => (float)(xAxis.Fraction(x) * plot.Width);

    /// <summary>The place of a point the app or the user chose, or <c>null</c> when nothing is drawn for it (now).</summary>
    public SkUiChartPlace? Find(SkUiChartPoint? point)
    {
        if (point is null)
            return null;
        var item = Array.FindIndex(model.Items, candidate => ReferenceEquals(candidate.Series, point.Series));
        return item >= 0 && IsPoint(item, point.Index) ? new SkUiChartPlace(item, point.Index) : null;
    }

    /// <summary>The first point of each series at exactly this x.</summary>
    public List<SkUiChartPlace> At(double x)
    {
        var places = new List<SkUiChartPlace>();
        for (var item = 0; item < model.Items.Length; item++)
        {
            var xs = model.Items[item].Xs;
            for (var index = Array.IndexOf(xs, x); index >= 0; index = Array.IndexOf(xs, x, index + 1))
                if (IsPoint(item, index))
                {
                    places.Add(new SkUiChartPlace(item, index));
                    break;
                }
        }
        return places;
    }

    /// <summary>The point nearest along the x axis; of several there, the one nearest to the pointer.</summary>
    public SkUiChartPlace? Nearest(SKPoint pointer)
    {
        var distance = double.PositiveInfinity;
        foreach (var place in AllPlaces())
            distance = Math.Min(distance, DistanceAlongX(place));
        SkUiChartPlace? nearest = null;
        var best = double.PositiveInfinity;
        foreach (var place in AllPlaces())
        {
            if (DistanceAlongX(place) > distance + Tolerance)
                continue;
            var box = Box(place);
            var (dx, dy) = (Outside(pointer.X, box.Left, box.Right), Outside(pointer.Y, box.Top, box.Bottom));
            if (dx * dx + dy * dy >= best)
                continue;
            best = dx * dx + dy * dy;
            nearest = place;
        }
        return nearest;

        double DistanceAlongX(SkUiChartPlace place) => Math.Abs(X(model.Items[place.Item].Xs[place.Index]) - pointer.X);
    }

    /// <summary>A bar's rectangle, or a line's point as an empty one; inside the plot.</summary>
    public SKRect Box(SkUiChartPlace place)
    {
        var item = model.Items[place.Item];
        if (item.Spans is { } spans
            && SkUiChartGeometry.Bar(item.Xs[place.Index], spans[place.Index], Band, item.BarSlot, model.BarSlots, barSpacing, 0, xAxis, yAxis, plot, maximumBarWidth) is { } bar)
            return new SKRect(Math.Clamp(bar.Left, 0, plot.Width), Math.Clamp(bar.Top, 0, plot.Height), Math.Clamp(bar.Right, 0, plot.Width), Math.Clamp(bar.Bottom, 0, plot.Height));
        var x = Math.Clamp(X(item.Xs[place.Index]), 0, plot.Width);
        var y = (float)((1 - Math.Clamp(yAxis.Fraction(item.Ys[place.Index]), 0, 1)) * plot.Height);
        return new SKRect(x, y, x, y);
    }

    /// <summary>Whether a line's point is on the plot, not above or below it.</summary>
    public bool IsOnPlot(SkUiChartPlace place) => IsOnAxis(yAxis, model.Items[place.Item].Ys[place.Index]);

    private IEnumerable<SkUiChartPlace> AllPlaces()
    {
        for (var item = 0; item < model.Items.Length; item++)
            for (var index = 0; index < model.Items[item].Xs.Length; index++)
                if (IsPoint(item, index))
                    yield return new SkUiChartPlace(item, index);
    }

    private bool IsPoint(int item, int index)
    {
        var (xs, ys) = (model.Items[item].Xs, model.Items[item].Ys);
        return index < xs.Length && index < ys.Length && double.IsFinite(ys[index]) && IsOnAxis(xAxis, xs[index]);
    }

    private static bool IsOnAxis(SkUiChartScale axis, double value) => axis.Fraction(value) is >= -AxisTolerance and <= 1 + AxisTolerance; // false for NaN

    private static double Outside(double value, double from, double to) => value < from ? from - value : value > to ? value - to : 0;
}
