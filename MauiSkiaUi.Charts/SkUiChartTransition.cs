namespace MauiSkiaUi.Charts;

/// <summary>The values a series is drawn with: those of its data, or on the way to them.</summary>
internal readonly record struct SkUiChartValues(double[] Xs, double[] Ys, SkUiChartSpan[]? Spans);

/// <summary>
/// The way of a series from the values it is drawn with to new ones. Where they were is kept in the values of the new axes, so the axes
/// can change with the data: they are the new ones at once, and the series moves from where it was on the plot.
/// </summary>
internal sealed class SkUiChartTransition
{
    private readonly SkUiChartValues _from;
    private readonly SkUiChartValues _to;
    private readonly double[] _xs;
    private readonly double[] _ys;
    private readonly SkUiChartSpan[]? _spans;

    private SkUiChartTransition(SkUiChartValues from, SkUiChartValues to)
    {
        (_from, _to) = (from, to);
        _xs = new double[to.Xs.Length];
        _ys = new double[to.Ys.Length];
        _spans = to.Spans is { } spans ? new SkUiChartSpan[spans.Length] : null;
    }

    /// <summary>A point moves from where the one with the same x was; a new one from where the old axes had it, a new bar from the baseline.</summary>
    /// <param name="shown">The values drawn now.</param>
    /// <param name="shownX">The x axis they are drawn on.</param>
    /// <param name="shownY">The y axis they are drawn on.</param>
    /// <param name="to">The new values.</param>
    /// <param name="toX">Their x axis.</param>
    /// <param name="toY">Their y axis.</param>
    public static SkUiChartTransition Create(SkUiChartValues shown, SkUiChartScale shownX, SkUiChartScale shownY, SkUiChartValues to, SkUiChartScale toX, SkUiChartScale toY)
    {
        double X(double value) => toX.Value(shownX.Fraction(value));
        double Y(double value) => toY.Value(shownY.Fraction(value));
        static double Or(double value, double other) => double.IsFinite(value) ? value : other;

        var places = new Dictionary<double, int>(shown.Xs.Length);
        for (var index = 0; index < shown.Xs.Length; index++)
            places.TryAdd(shown.Xs[index], index);
        var count = to.Xs.Length;
        var (xs, ys) = (new double[count], new double[count]);
        var spans = to.Spans is null ? null : new SkUiChartSpan[count];
        for (var index = 0; index < count; index++)
        {
            var (x, y) = (to.Xs[index], to.Ys[index]);
            var old = places.TryGetValue(x, out var place) ? place : -1;
            xs[index] = Or(X(x), x);
            ys[index] = Or(old >= 0 ? Y(shown.Ys[old]) : double.NaN, Or(Y(y), y));
            if (spans is null || to.Spans![index] is not { IsEmpty: false } span)
                continue;
            var from = old >= 0 && shown.Spans?[old] is { IsEmpty: false } bar ? new SkUiChartSpan(Y(bar.From), Y(bar.To)) : new SkUiChartSpan(span.From, span.From);
            spans[index] = new SkUiChartSpan(Or(from.From, span.From), Or(from.To, span.From));
        }
        return new SkUiChartTransition(new SkUiChartValues(xs, ys, spans), to);
    }

    /// <summary>The values at a part of the way, 0 to 1; in arrays that the next call fills again.</summary>
    public SkUiChartValues At(double progress)
    {
        if (progress >= 1)
            return _to;
        double Between(double from, double to) => from + (to - from) * progress; // a gap (NaN) in the new values is one at once
        for (var index = 0; index < _xs.Length; index++)
        {
            _xs[index] = Between(_from.Xs[index], _to.Xs[index]);
            _ys[index] = Between(_from.Ys[index], _to.Ys[index]);
            if (_spans is not null)
                _spans[index] = _to.Spans![index] is { IsEmpty: false } span
                    ? new SkUiChartSpan(Between(_from.Spans![index].From, span.From), Between(_from.Spans[index].To, span.To), span.IsEnd)
                    : SkUiChartSpan.None;
        }
        return new SkUiChartValues(_xs, _ys, _spans);
    }
}
