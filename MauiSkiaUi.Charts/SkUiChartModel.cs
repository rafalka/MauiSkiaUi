using System.Globalization;

namespace MauiSkiaUi.Charts;

/// <summary>One series of a <see cref="SkUiChartModel"/>: its points, and for bars their spans and place in the group.</summary>
/// <param name="Series">The series.</param>
/// <param name="Xs">The x of each point; on a category axis, the category's index.</param>
/// <param name="Ys">The y of each point.</param>
/// <param name="Spans">The bars, else <c>null</c>.</param>
/// <param name="BarSlot">Which of the <see cref="SkUiChartModel.BarSlots"/> its bars are in.</param>
/// <param name="Colors">The colors of the points that have their own, else <c>null</c>.</param>
internal sealed record SkUiChartModelItem(SkUiChartSeries Series, double[] Xs, double[] Ys, SkUiChartSpan[]? Spans, int BarSlot, Color?[]? Colors)
{
    public bool HasBars => Spans is not null;
}

/// <summary>
/// The values of all series put together: what the axes have to cover, the categories, and who stands beside or on whom. It does not
/// depend on the chart's size. Arrays that hold the same values as those of the model before are taken over from it, so
/// what draws them can tell by reference that nothing changed.
/// </summary>
internal sealed class SkUiChartModel
{
    private SkUiChartModel(SkUiChartModelItem[] items, SkUiChartAxis xAxis, SkUiChartAxis yAxis)
    {
        Items = items;
        XAxis = xAxis;
        YAxis = yAxis;
        XAxisKind = xAxis.Kind;
    }

    public SkUiChartModelItem[] Items { get; }

    public SkUiChartAxis XAxis { get; }

    public SkUiChartAxis YAxis { get; }

    /// <summary>The kind the x axis had when the values were put together.</summary>
    public SkUiChartAxisKind XAxisKind { get; }

    /// <summary>The names on a category axis, else empty.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>How many bars stand side by side at each x.</summary>
    public int BarSlots { get; private init; }

    /// <summary>The smallest distance between two bars' x; infinite with fewer than two.</summary>
    public double BarSpacing { get; private init; } = double.PositiveInfinity;

    private SkUiChartRange XRange { get; init; }

    private SkUiChartRange YRange { get; init; }

    public static SkUiChartModel Create(IReadOnlyList<SkUiChartSeries> series, SkUiChartAxis xAxis, SkUiChartAxis yAxis, SkUiChartModel? previous)
    {
        var isCategory = xAxis.Kind == SkUiChartAxisKind.Category;
        var data = series.Select(item => item.Read(isCategory)).ToArray();
        List<string> categories = [];
        var xs = new double[series.Count][];
        if (isCategory)
        {
            var places = new Dictionary<string, double>();
            for (var index = 0; index < xs.Length; index++)
                xs[index] = Kept(Array.ConvertAll(data[index].Names!, name =>
                {
                    if (places.TryGetValue(name, out var place))
                        return place;
                    places[name] = categories.Count;
                    categories.Add(name);
                    return categories.Count - 1;
                }), previous?.Items.ElementAtOrDefault(index)?.Xs);
        }
        else
        {
            for (var index = 0; index < xs.Length; index++)
                xs[index] = data[index].Xs;
        }

        var xRange = default(SkUiChartRange);
        var yRange = default(SkUiChartRange);
        var stack = new SkUiChartStack();
        var barSlots = 0;
        var stackSlot = -1;
        var spans = new SkUiChartSpan[]?[xs.Length];
        var slots = new int[xs.Length];
        for (var index = 0; index < xs.Length; index++)
        {
            var values = data[index];
            xRange = Include(xRange, values.XRange);
            switch (series[index].Kind)
            {
                case SkUiChartSeriesKind.Bar:
                    slots[index] = barSlots++;
                    spans[index] = Array.ConvertAll(values.Ys, static y => double.IsFinite(y) ? new SkUiChartSpan(0, y, IsEnd: true) : SkUiChartSpan.None);
                    break;
                case SkUiChartSeriesKind.StackedBar:
                    if (stackSlot < 0)
                        stackSlot = barSlots++;
                    slots[index] = stackSlot;
                    spans[index] = stack.Add(xs[index], values.Ys);
                    yRange = Include(yRange, stack.Range);
                    continue;
                case SkUiChartSeriesKind.Area:
                    break;
                default:
                    yRange = Include(yRange, values.YRange);
                    continue;
            }
            yRange = Include(yRange, values.YRange).Include(0);
        }

        var items = new SkUiChartModelItem[xs.Length];
        for (var index = 0; index < items.Length; index++)
        {
            if (series[index].Kind == SkUiChartSeriesKind.StackedBar)
                stack.MarkEnds(xs[index], spans[index]);
            var kept = spans[index] is { } bars ? Kept(bars, previous?.Items.ElementAtOrDefault(index)?.Spans) : null;
            items[index] = new SkUiChartModelItem(series[index], xs[index], data[index].Ys, kept, slots[index], data[index].Colors);
        }
        return new SkUiChartModel(items, xAxis, yAxis)
        {
            Categories = categories,
            BarSlots = barSlots,
            BarSpacing = SkUiChartGeometry.Spacing(items.Where(item => item.HasBars).SelectMany(item => item.Xs)),
            XRange = xRange,
            YRange = yRange
        };
    }

    /// <summary>An x as text, for the tooltip and screen readers.</summary>
    public string FormatX(double x, CultureInfo culture)
    {
        if (XAxis.LabelText?.Invoke(x) is { } text)
            return text;
        switch (XAxis.Kind)
        {
            case SkUiChartAxisKind.Category:
                return (int)x is var index && index >= 0 && index < Categories.Count ? Categories[index] : "";
            case SkUiChartAxisKind.DateTime:
                var date = new DateTime((long)Math.Clamp(x, DateTime.MinValue.Ticks, SkUiChartDateTicks.LastTicks));
                return date.ToString(Usable(XAxis.LabelFormat, DateTime.UnixEpoch, culture) ?? (date.TimeOfDay == TimeSpan.Zero ? "d" : "g"), culture);
            default:
                return FormatNumber(x, XAxis, culture);
        }
    }

    /// <summary>A y as text.</summary>
    public string FormatY(double y, CultureInfo culture) => FormatNumber(y, YAxis, culture);

    private static string FormatNumber(double value, SkUiChartAxis axis, CultureInfo culture) =>
        axis.LabelText?.Invoke(value) ?? value.ToString(Usable(axis.LabelFormat, 1d, culture) ?? SkUiChartScale.FormatOf(value), culture);

    public SkUiChartScale CreateXScale(int maximumTicks, CultureInfo culture)
    {
        if (XAxis.Kind == SkUiChartAxisKind.Category)
            return SkUiChartScale.Category(Categories, maximumTicks).WithTexts(XAxis.LabelText);
        // Room for the outer halves of the first and last bar.
        var range = XRange;
        if (double.IsFinite(BarSpacing))
            range = range.Include(range.Minimum - BarSpacing / 2).Include(range.Maximum + BarSpacing / 2);
        return CreateScale(XAxis, WithLines(range, XAxis), endsAtData: true, maximumTicks, culture);
    }

    public SkUiChartScale CreateYScale(int maximumTicks, CultureInfo culture) => CreateScale(YAxis, WithLines(YRange, YAxis), endsAtData: false, maximumTicks, culture);

    /// <summary>The reference lines are on the axis too, where the app did not end it before them.</summary>
    private static SkUiChartRange WithLines(SkUiChartRange range, SkUiChartAxis axis)
    {
        foreach (var line in axis.Lines)
            if (line.Position is { } position)
                range = range.Include(position);
        return range;
    }

    /// <param name="axis">The axis.</param>
    /// <param name="range">What it has to cover.</param>
    /// <param name="endsAtData">Whether a numeric axis ends where the data does: a line then has the whole width. Dates always do.</param>
    /// <param name="maximumTicks">The most ticks there is room for.</param>
    /// <param name="culture">The culture of the labels.</param>
    private static SkUiChartScale CreateScale(SkUiChartAxis axis, SkUiChartRange range, bool endsAtData, int maximumTicks, CultureInfo culture)
    {
        var (minimum, maximum) = (axis.Minimum, axis.Maximum);
        if (axis.Kind == SkUiChartAxisKind.DateTime)
            return SkUiChartScale.Date(range, minimum, maximum, maximumTicks, Usable(axis.LabelFormat, DateTime.UnixEpoch, culture), culture,
                axis.Step, axis.ShowsEndLabels).WithTexts(axis.LabelText);
        // Not with one value: the axis then makes room around it.
        if (endsAtData && range.Maximum > range.Minimum)
            (minimum, maximum) = (minimum ?? range.Minimum, maximum ?? range.Maximum);
        return SkUiChartScale.Numeric(range, minimum, maximum, maximumTicks, Usable(axis.LabelFormat, 1d, culture), culture, axis.Step, axis.ShowsEndLabels,
            startsAtData: axis.Minimum is null).WithTexts(axis.LabelText);
    }

    /// <summary>The format, or <c>null</c> when such a value has no such format: a typing error must not end the app while it lays out.</summary>
    private static string? Usable(string? format, IFormattable sample, CultureInfo culture)
    {
        if (string.IsNullOrEmpty(format))
            return null;
        try
        {
            _ = sample.ToString(format, culture);
            return format;
        }
        catch (FormatException)
        {
            System.Diagnostics.Debug.WriteLine($"SkiaUi Charts: \"{format}\" is no format for the values of this axis.");
            return null;
        }
    }

    private static SkUiChartRange Include(SkUiChartRange range, SkUiChartRange other) => other.IsEmpty ? range : range.Include(other.Minimum).Include(other.Maximum);

    private static T[] Kept<T>(T[] values, T[]? previous) where T : IEquatable<T> => previous is not null && values.AsSpan().SequenceEqual(previous) ? previous : values;
}
