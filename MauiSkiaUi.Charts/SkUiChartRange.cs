namespace MauiSkiaUi.Charts;

/// <summary>The smallest and largest finite value of some data. The default is empty.</summary>
internal readonly record struct SkUiChartRange
{
    private readonly bool _hasValues;

    private SkUiChartRange(double minimum, double maximum)
    {
        Minimum = minimum;
        Maximum = maximum;
        _hasValues = true;
    }

    public double Minimum { get; }
    public double Maximum { get; }
    public bool IsEmpty => !_hasValues;

    /// <summary>The range with <paramref name="value"/> in it; NaN and infinities are gaps in the data and change nothing.</summary>
    public SkUiChartRange Include(double value) =>
        !double.IsFinite(value) ? this : IsEmpty ? new SkUiChartRange(value, value) : new SkUiChartRange(Math.Min(Minimum, value), Math.Max(Maximum, value));

    public SkUiChartRange Include(ReadOnlySpan<double> values)
    {
        var range = this;
        foreach (var value in values)
            range = range.Include(value);
        return range;
    }
}
