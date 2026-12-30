using System.Globalization;

namespace MauiSkiaUi.Charts;

/// <summary>A labelled position on an axis.</summary>
/// <param name="Value">Where on the axis it is.</param>
/// <param name="Label">Its text.</param>
/// <param name="IsEnd">Whether it is an end of an axis that shows its ends: others make room for it.</param>
internal readonly record struct SkUiChartTick(double Value, string Label, bool IsEnd = false);

/// <summary>
/// An axis's range and ticks. Every kind of axis maps values to the axis the same way, linearly: a date is its
/// <see cref="DateTime.Ticks"/>, a category its index, with half a band free on both sides.
/// </summary>
internal sealed class SkUiChartScale
{
    // Ticks closer than this part of a step to an end of the axis are on it.
    private const double Tolerance = 1e-9;
    private const double Growth = 1.2;
    private const double ShortestAxis = 1e-6; // in steps of the app: well above Tolerance
    // A tick this near to an end, as a part of the axis, is that end's.
    private const double EndTolerance = 1e-6;
    // The smallest step that still changes a value of this size, with room for rounding.
    private const double RelativePrecision = 1e-14;
    // Beyond these, zeros say less than an exponent.
    private const int MaximumDecimals = 8;
    private const int MoreDigits = 3;
    private const double MaximumPlainValue = 1e15;
    // Between them a number is written out with up to three decimals, else with four digits and its power of ten.
    private const double SmallestPlainValue = 0.001;
    private const double LargestPlainValue = 1e12;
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

    /// <summary>The same axis with the texts <paramref name="text"/> gives; a tick it gives none for keeps its own.</summary>
    public SkUiChartScale WithTexts(Func<double, string?>? text) =>
        text is null ? this : new SkUiChartScale(Minimum, Maximum, [.. Ticks.Select(tick => tick with { Label = text(tick.Value) ?? tick.Label })]);

    /// <summary>The format of a number by itself: up to three decimals, or four digits and its power of ten.</summary>
    public static string FormatOf(double value) => Math.Abs(value) is 0 or >= SmallestPlainValue and < LargestPlainValue ? "#,0.###" : "G4";

    /// <summary>An axis from one value to another without ticks; with room around it when they are the same.</summary>
    public static SkUiChartScale Between(double from, double to)
    {
        var (low, high) = Ends(default(SkUiChartRange).Include(from).Include(to), null, null);
        return new SkUiChartScale(low, high, []);
    }

    /// <summary>
    /// A numeric axis over <paramref name="data"/> with at most <paramref name="maximumTicks"/> ticks (three or more) at 1, 2 or
    /// 5 times a power of ten. A <paramref name="minimum"/> or <paramref name="maximum"/> set by the app stays exact; an end taken from the data
    /// moves out to the next tick. With a <paramref name="fixedStep"/> the ticks are that far apart, or a multiple of it, counted from
    /// <paramref name="minimum"/>, else from zero; from zero too when <paramref name="startsAtData"/> says that the minimum is not the app's.
    /// </summary>
    public static SkUiChartScale Numeric(SkUiChartRange data, double? minimum, double? maximum, int maximumTicks, string? format, CultureInfo culture,
        double? fixedStep = null, bool showsEnds = false, bool startsAtData = false)
    {
        (minimum, maximum) = (Set(minimum), Set(maximum));
        var (low, high) = Ends(data, minimum, maximum);
        maximumTicks = Math.Max(MinimumTicks, maximumTicks);
        var step = NiceStep(low, high, maximumTicks);
        // Too fine a step to change the values, or so long that they are all at one of its ends: as none.
        if (fixedStep is { } wanted && (wanted < Math.Max(Math.Abs(low), Math.Abs(high)) * RelativePrecision || high / wanted - low / wanted < ShortestAxis))
            fixedStep = null;
        var origin = fixedStep is null || minimum is null || startsAtData ? 0 : low;
        if (fixedStep is { } distance)
            step = distance * Math.Max(1, Math.Ceiling((high / distance - low / distance) / (maximumTicks - 1) - Tolerance));
        // Moving the ends out can add a tick at each of them: then the next step is taken.
        while (true)
        {
            var first = minimum is null ? Math.Floor((low - origin) / step + Tolerance) : Math.Ceiling((low - origin) / step - Tolerance);
            var last = maximum is null ? Math.Ceiling((high - origin) / step - Tolerance) : Math.Floor((high - origin) / step + Tolerance);
            if (last - first + 1 > maximumTicks)
            {
                // A larger multiple; by a part of it, as a fine step of the app can be in it a billion times.
                step = fixedStep is { } single ? single * Math.Ceiling(step / single * Growth) : NextStep(step);
                continue;
            }
            var start = minimum is null ? origin + first * step : low;
            var end = maximum is null ? origin + last * step : high;
            var ticks = new SkUiChartTick[Math.Max(0, (int)(last - first) + 1)];
            var largest = Math.Max(Math.Abs(start), Math.Abs(end));
            var tickFormat = format ?? (fixedStep is { } given ? FreeFormat(given, largest) : NumberFormat(step, largest));
            for (var index = 0; index < ticks.Length; index++)
            {
                // A product, not a sum: steps such as 0.1 would drift. Adding 0 turns -0 into 0.
                var value = origin + (first + index) * step + 0d;
                if (Math.Abs(value) < step * Tolerance)
                    value = 0; // what rounding left of it would read "-0"
                ticks[index] = new SkUiChartTick(value, value.ToString(tickFormat, culture));
            }
            // An end too close to zero for the digits of a step would read "0" or "-0".
            var smallest = Math.Min(step, 1) * SmallestPlainValue;
            return new SkUiChartScale(start, end, showsEnds
                ? WithEnds(ticks, start, end, value => value.ToString(format ?? (Math.Abs(value) < smallest ? FormatOf(value) : FreeFormat(step, largest)), culture))
                : ticks);
        }
    }

    /// <summary>A date axis: values are <see cref="DateTime.Ticks"/>. Its ends stay at the data's, ticks (three or more allowed) are at whole units of time.</summary>
    public static SkUiChartScale Date(SkUiChartRange data, double? minimum, double? maximum, int maximumTicks, string? format, CultureInfo culture,
        double? fixedStep = null, bool showsEnds = false)
    {
        (minimum, maximum) = (Set(minimum), Set(maximum));
        var (low, high) = data.IsEmpty && minimum is null && maximum is null
            ? (0, TimeSpan.TicksPerDay)
            : Ends(data, minimum, maximum, TimeSpan.TicksPerDay / 2d);
        low = Math.Clamp(low, 0, SkUiChartDateTicks.LastTicks - ShortestDateAxis);
        high = Math.Clamp(high, low + ShortestDateAxis, SkUiChartDateTicks.LastTicks);
        // With no data there are no dates to name.
        var ticks = data.IsEmpty && (minimum is null || maximum is null) ? [] : fixedStep is { } step
            ? SkUiChartDateTicks.Create(low, high, Math.Max(MinimumTicks, maximumTicks), format, culture, step, minimum, showsEnds)
            : SkUiChartDateTicks.Create(low, high, Math.Max(MinimumTicks, maximumTicks), format, culture, showsEnds);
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

    /// <summary>Marks the ticks at the ends of an axis, and adds one where there is none.</summary>
    public static SkUiChartTick[] WithEnds(SkUiChartTick[] ticks, double start, double end, Func<double, string> text)
    {
        var near = (end - start) * EndTolerance;
        var all = new List<SkUiChartTick>(ticks);
        if (all.Count > 0 && all[0].Value - start <= near)
            all[0] = all[0] with { IsEnd = true };
        else
            all.Insert(0, new SkUiChartTick(start, text(start), IsEnd: true));
        if (end - all[^1].Value <= near)
            all[^1] = all[^1] with { IsEnd = true };
        else
            all.Add(new SkUiChartTick(end, text(end), IsEnd: true));
        return [.. all];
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
    private static string NumberFormat(double step, double largest) =>
        IsPlain(step, largest, out var decimals, out var digits) ? "N" + decimals.ToString(CultureInfo.InvariantCulture) : "0." + new string('#', digits) + "E+0";

    /// <summary>The same for a step of the app and for the ends of an axis, which need not be round: a label has up to three digits more, where it needs them.</summary>
    private static string FreeFormat(double step, double largest) =>
        IsPlain(step, largest, out var decimals, out var digits) ? "#,0." + new string('#', decimals + MoreDigits) : "0." + new string('#', digits + MoreDigits) + "E+0";

    /// <summary>Whether numbers are written out, and the digits after the point that tell a step apart: written out, and with an exponent.</summary>
    private static bool IsPlain(double step, double largest, out int decimals, out int digits)
    {
        var stepPower = (int)Math.Floor(Math.Log10(step) + Tolerance);
        decimals = Math.Max(0, -stepPower);
        digits = Math.Max(0, (int)Math.Floor(Math.Log10(largest) + Tolerance) - stepPower);
        return largest < MaximumPlainValue && (decimals <= MaximumDecimals || largest >= 1);
    }
}
