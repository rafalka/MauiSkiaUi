using System.Globalization;

namespace MauiSkiaUi.Charts;

/// <summary>A labelled position on an axis.</summary>
internal readonly record struct SkUiChartTick(double Value, string Label);

/// <summary>
/// An axis's range and ticks. Every kind of axis maps values to the axis the same way, linearly: a date is its
/// <see cref="DateTime.Ticks"/>, a category its index, with half a band free on both sides.
/// </summary>
internal sealed class SkUiChartScale
{
    // Ticks closer than this part of a step to an end of the axis are on it.
    private const double Tolerance = 1e-9;
    // The smallest step that still changes a value of this size, with room for rounding.
    private const double RelativePrecision = 1e-14;
    // Beyond these, zeros say less than an exponent.
    private const int MaximumDecimals = 8;
    private const double MaximumPlainValue = 1e15;
    // An axis ends here, and a value closer to zero than the smallest is zero: so spans, steps and their products stay finite.
    private const double LargestEnd = 1e300;
    private const double SmallestValue = 1e-300;
    // With data on both sides of zero, no step has fewer ticks (one below zero, zero, one above); a date axis could have none.
    private const int MinimumTicks = 3;
    // A double holds today's ticks in steps of 128 and the last ones in steps of 512: a shorter axis could have no length.
    private const double ShortestDateAxis = TimeSpan.TicksPerMillisecond;

    private SkUiChartScale(double minimum, double maximum, SkUiChartTick[] ticks)
    {
        Minimum = minimum;
        Maximum = maximum;
        Ticks = ticks;
    }

    public double Minimum { get; }

    public double Maximum { get; }

    /// <summary>The ticks inside the axis, in ascending order.</summary>
    public IReadOnlyList<SkUiChartTick> Ticks { get; }

    /// <summary>Where <paramref name="value"/> is on the axis: 0 at its start, 1 at its end, outside of that beyond them.</summary>
    public double Fraction(double value) => (value - Minimum) / (Maximum - Minimum);

    /// <summary>The value at <paramref name="fraction"/> of the axis.</summary>
    public double Value(double fraction) => Minimum * (1 - fraction) + Maximum * fraction;

    /// <summary>An axis from one value to another without ticks; with room around it when they are the same.</summary>
    public static SkUiChartScale Between(double from, double to)
    {
        var (low, high) = Ends(default(SkUiChartRange).Include(from).Include(to), null, null);
        return new SkUiChartScale(low, high, []);
    }

    /// <summary>
    /// A numeric axis over <paramref name="data"/> with at most <paramref name="maximumTicks"/> ticks (three or more) at 1, 2 or
    /// 5 times a power of ten. A <paramref name="minimum"/> or <paramref name="maximum"/> set by the app stays exact; an end taken from the data
    /// moves out to the next tick.
    /// </summary>
    public static SkUiChartScale Numeric(SkUiChartRange data, double? minimum, double? maximum, int maximumTicks, string? format, CultureInfo culture)
    {
        (minimum, maximum) = (Set(minimum), Set(maximum));
        var (low, high) = Ends(data, minimum, maximum);
        maximumTicks = Math.Max(MinimumTicks, maximumTicks);
        var step = NiceStep(low, high, maximumTicks);
        // Moving the ends out can add a tick at each of them: then the next step is taken.
        while (true)
        {
            var first = minimum is null ? Math.Floor(low / step + Tolerance) : Math.Ceiling(low / step - Tolerance);
            var last = maximum is null ? Math.Ceiling(high / step - Tolerance) : Math.Floor(high / step + Tolerance);
            if (last - first + 1 > maximumTicks)
            {
                step = NextStep(step);
                continue;
            }
            var start = minimum is null ? first * step : low;
            var end = maximum is null ? last * step : high;
            var ticks = new SkUiChartTick[Math.Max(0, (int)(last - first) + 1)];
            format ??= NumberFormat(step, Math.Max(Math.Abs(start), Math.Abs(end)));
            for (var index = 0; index < ticks.Length; index++)
            {
                // A product, not a sum: steps such as 0.1 would drift. Adding 0 turns -0 into 0.
                var value = (first + index) * step + 0d;
                ticks[index] = new SkUiChartTick(value, value.ToString(format, culture));
            }
            return new SkUiChartScale(start, end, ticks);
        }
    }

    /// <summary>A date axis: values are <see cref="DateTime.Ticks"/>. Its ends stay at the data's, ticks (three or more allowed) are at whole units of time.</summary>
    public static SkUiChartScale Date(SkUiChartRange data, double? minimum, double? maximum, int maximumTicks, string? format, CultureInfo culture)
    {
        (minimum, maximum) = (Set(minimum), Set(maximum));
        var (low, high) = data.IsEmpty && minimum is null && maximum is null
            ? (0, TimeSpan.TicksPerDay)
            : Ends(data, minimum, maximum, TimeSpan.TicksPerDay / 2d);
        low = Math.Clamp(low, 0, SkUiChartDateTicks.LastTicks - ShortestDateAxis);
        high = Math.Clamp(high, low + ShortestDateAxis, SkUiChartDateTicks.LastTicks);
        // With no data there are no dates to name.
        var ticks = data.IsEmpty && (minimum is null || maximum is null) ? [] : SkUiChartDateTicks.Create(low, high, Math.Max(MinimumTicks, maximumTicks), format, culture);
        return new SkUiChartScale(low, high, ticks);
    }

    /// <summary>A category axis: values are indexes into <paramref name="labels"/>. With too many of them, every second, third, … has a tick.</summary>
    public static SkUiChartScale Category(IReadOnlyList<string> labels, int maximumTicks)
    {
        var every = Math.Max(1, (labels.Count + Math.Max(1, maximumTicks) - 1) / Math.Max(1, maximumTicks));
        var ticks = new SkUiChartTick[(labels.Count + every - 1) / every];
        for (var index = 0; index < ticks.Length; index++)
            ticks[index] = new SkUiChartTick(index * every, labels[index * every]);
        return new SkUiChartScale(-0.5, Math.Max(1, labels.Count) - 0.5, ticks);
    }

    /// <summary>The ends of an axis before its ticks: always finite, the first below the second.</summary>
    private static (double Low, double High) Ends(SkUiChartRange data, double? minimum, double? maximum, double? padding = null)
    {
        if (minimum > maximum)
            (minimum, maximum) = (maximum, minimum);
        var low = Tame(minimum ?? (data.IsEmpty ? maximum - 1 ?? 0 : data.Minimum));
        var high = Tame(maximum ?? (data.IsEmpty ? low + 1 : data.Maximum));
        var room = padding ?? 0;
        if (high - low > Math.Max(Math.Abs(low), Math.Abs(high)) * RelativePrecision)
            return (low, high);
        // One value, or an end set by the app beyond all data: room around the value, or on the side that is free.
        if (padding is null)
            room = Math.Max(Math.Abs(low), Math.Abs(high)) is var size && size > 0 ? size / 2 : 1;
        if (minimum is not null && maximum is null)
            return (low, low + room);
        if (maximum is not null && minimum is null)
            return (high - room, high);
        return (low - room, high + room);
    }

    private static double NiceStep(double low, double high, int maximumTicks)
    {
        var rough = high / (maximumTicks - 1) - low / (maximumTicks - 1);
        rough = Math.Max(rough, Math.Max(Math.Abs(low), Math.Abs(high)) * RelativePrecision);
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var digit = rough / power;
        return power * (digit <= 1 + Tolerance ? 1 : digit <= 2 + Tolerance ? 2 : digit <= 5 + Tolerance ? 5 : 10);
    }

    private static double NextStep(double step)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(step) + Tolerance));
        var digit = Math.Round(step / power);
        return power * (digit < 2 ? 2 : digit < 5 ? 5 : 10);
    }

    /// <summary>An end the app set; one that is no number is not set.</summary>
    private static double? Set(double? end) => end is { } value && double.IsFinite(value) ? value : null;

    private static double Tame(double value) => Math.Abs(value) < SmallestValue ? 0 : Math.Clamp(value, -LargestEnd, LargestEnd);

    /// <summary>The format of all labels of an axis: just enough digits to tell a step apart.</summary>
    private static string NumberFormat(double step, double largest)
    {
        var stepPower = (int)Math.Floor(Math.Log10(step) + Tolerance);
        var decimals = Math.Max(0, -stepPower);
        if (largest < MaximumPlainValue && (decimals <= MaximumDecimals || largest >= 1))
            return "N" + decimals.ToString(CultureInfo.InvariantCulture);
        var digits = Math.Max(0, (int)Math.Floor(Math.Log10(largest) + Tolerance) - stepPower);
        return "0." + new string('#', digits) + "E+0";
    }
}
