namespace MauiSkiaUi.Charts;

/// <summary>A point of a chart: which series, and which of its items. Two points are equal when both are the same.</summary>
public sealed record SkUiChartPoint
{
    /// <summary>Creates a point.</summary>
    /// <param name="series">The series.</param>
    /// <param name="index">The place of the point's item in the series's items, from 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public SkUiChartPoint(SkUiChartSeries series, int index)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Series = series;
        Index = index;
    }

    /// <summary>The series.</summary>
    public SkUiChartSeries Series { get; }

    /// <summary>The place of the point's item in the series's items, from 0.</summary>
    public int Index { get; }

    /// <summary>The item at that place of <see cref="SkUiChartSeries.ItemsSource"/> now; <c>null</c> when there is none.</summary>
    public object? GetItem() => Series.ItemsSource switch
    {
        null => null,
        System.Collections.IList list => Index < list.Count ? list[Index] : null,
        { } items => items.Cast<object?>().ElementAtOrDefault(Index)
    };
}

/// <summary>A point the user chose.</summary>
/// <param name="point">The point.</param>
public sealed class SkUiChartPointEventArgs(SkUiChartPoint point) : EventArgs
{
    /// <summary>The point.</summary>
    public SkUiChartPoint Point { get; } = point;
}
