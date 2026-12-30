namespace MauiSkiaUi.Charts;

/// <summary>Where a bar starts and ends, in values: a stacked bar starts where the one under it ends.</summary>
/// <param name="From">The end at zero, or at the bar under it.</param>
/// <param name="To">The other end.</param>
/// <param name="IsEnd">Whether no other bar is on this end.</param>
internal readonly record struct SkUiChartSpan(double From, double To, bool IsEnd = false)
{
    /// <summary>No bar: a gap in the data.</summary>
    public static readonly SkUiChartSpan None = new(double.NaN, double.NaN);

    public bool IsEmpty => double.IsNaN(To);
}

/// <summary>
/// Stacks bar series: values at the same x lie on each other in the order they are added, those above zero upwards and those
/// below it downwards, so a negative value never hides a positive one.
/// </summary>
internal sealed class SkUiChartStack
{
    private readonly Dictionary<double, (double Up, double Down)> _totals = [];

    /// <summary>The values the stack covers so far, with the zero it starts from.</summary>
    public SkUiChartRange Range { get; private set; } = default(SkUiChartRange).Include(0);

    /// <summary>Puts a series on the stack and gives each of its bars. The shorter of the two lists decides how many there are.</summary>
    public SkUiChartSpan[] Add(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var spans = new SkUiChartSpan[Math.Min(xs.Length, ys.Length)];
        for (var index = 0; index < spans.Length; index++)
        {
            var (x, y) = (xs[index], ys[index]);
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                spans[index] = SkUiChartSpan.None;
                continue;
            }
            var (up, down) = _totals.GetValueOrDefault(x);
            var from = y < 0 ? down : up;
            var to = Math.Clamp(from + y, double.MinValue, double.MaxValue);
            _totals[x] = y < 0 ? (up, to) : (to, down);
            spans[index] = new SkUiChartSpan(from, to);
            Range = Range.Include(to);
        }
        return spans;
    }

    /// <summary>Once every series is on the stack: marks the bars that are its ends.</summary>
    public void MarkEnds(ReadOnlySpan<double> xs, Span<SkUiChartSpan> spans)
    {
        for (var index = 0; index < spans.Length; index++)
        {
            var span = spans[index];
            if (span.IsEmpty)
                continue;
            var (up, down) = _totals[xs[index]];
            // Exact: the total is the last bar's own end.
            spans[index] = span with { IsEnd = span.To == (span.To < span.From ? down : up) };
        }
    }
}
