using System.Globalization;

namespace MauiSkiaUi.Charts;

/// <summary>Ticks of a date axis: at whole milliseconds up to years, in the culture's calendar.</summary>
internal static class SkUiChartDateTicks
{
    /// <summary>The last value of a date axis. As a <see cref="double"/>, the ticks of <see cref="DateTime.MaxValue"/> round up past it.</summary>
    public const double LastTicks = 3155378975999999488;

    private const int MonthsPerYear = 12; // for the choice of a step only: some calendars have 13 in some years
    private const int LastYear = 9999;
    private const double DaysPerMonth = 30.436875;

    // Each step is at most 2.5 times the one before: with three ticks or more allowed, one that is too long to give a tick is never taken.
    private static readonly long[] FixedSteps =
    [
        .. new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500 }.Select(count => count * TimeSpan.TicksPerMillisecond),
        .. new[] { 1, 2, 5, 10, 15, 30 }.Select(count => count * TimeSpan.TicksPerSecond),
        .. new[] { 1, 2, 5, 10, 15, 30 }.Select(count => count * TimeSpan.TicksPerMinute),
        .. new[] { 1, 2, 3, 6, 12 }.Select(count => count * TimeSpan.TicksPerHour),
        .. new[] { 1, 2, 4, 7, 14 }.Select(count => count * TimeSpan.TicksPerDay)
    ];

    private static readonly int[] MonthSteps = [1, 2, 3, 6];

    /// <summary>Ticks <paramref name="step"/> apart, or a multiple of it, counted from <paramref name="origin"/>, else as days and weeks are.</summary>
    public static SkUiChartTick[] Create(double low, double high, int maximumTicks, string? format, CultureInfo culture, double step, double? origin, bool showsEnds)
    {
        var (from, to) = Range(low, high);
        culture = CultureFor(from, to, culture);
        step = Math.Clamp(step, TimeSpan.TicksPerMillisecond, LastTicks);
        step *= Math.Floor((high - low) / step / maximumTicks) + 1;
        return Fixed(from, to, (long)Math.Min(step, LastTicks), format, culture, showsEnds, origin is null ? null : from.Ticks);
    }

    public static SkUiChartTick[] Create(double low, double high, int maximumTicks, string? format, CultureInfo culture, bool showsEnds = false)
    {
        var (from, to) = Range(low, high);
        culture = CultureFor(from, to, culture);
        // The first step whose ticks fit. The spans only skip steps that cannot: months and years differ in length.
        var span = high - low;
        foreach (var step in FixedSteps)
            if (span / step < maximumTicks)
                return Fixed(from, to, step, format, culture, showsEnds, null);
        foreach (var months in MonthSteps)
            if (span / (months * DaysPerMonth * TimeSpan.TicksPerDay) <= maximumTicks
                && Months(from, to, months, format, culture) is var ticks && ticks.Length <= maximumTicks)
                return showsEnds ? WithEnds(ticks, from, to, format ?? Short(culture.DateTimeFormat.MonthDayPattern), culture) : ticks;
        for (var years = 1; years <= LastYear; years = NextYears(years))
            if (span / (years * MonthsPerYear * DaysPerMonth * TimeSpan.TicksPerDay) <= maximumTicks
                && Years(from, to, years, format, culture) is var ticks && ticks.Length <= maximumTicks)
                return showsEnds ? WithEnds(ticks, from, to, format ?? "MMM yyyy", culture) : ticks;
        return [];
    }

    private static (DateTime From, DateTime To) Range(double low, double high)
    {
        var from = new DateTime((long)Math.Ceiling(low));
        return (from, new DateTime(Math.Max(from.Ticks, (long)high)));
    }

    private static SkUiChartTick[] WithEnds(SkUiChartTick[] ticks, DateTime from, DateTime to, string format, CultureInfo culture) =>
        SkUiChartScale.WithEnds(ticks, from.Ticks, to.Ticks, value => new DateTime((long)value).ToString(format, culture));

    /// <summary>1, 2, 5, 10, 20, 50, …</summary>
    private static int NextYears(int years)
    {
        var power = 1;
        while (years / power >= 10)
            power *= 10;
        return power * ((years / power) switch { 1 => 2, 2 => 5, _ => 10 });
    }

    /// <summary>The culture, with a calendar that has these dates: Um Al Qura, for one, covers 1900 to 2077 and throws outside of it. A calendar that
    /// counts years again in every era (the Japanese one) has no year numbers to put ticks at.</summary>
    private static CultureInfo CultureFor(DateTime from, DateTime to, CultureInfo culture)
    {
        if (Covers(culture.DateTimeFormat.Calendar, from, to))
            return culture;
        if (culture.OptionalCalendars.FirstOrDefault(calendar => Covers(calendar, from, to)) is not { } other)
            return CultureInfo.InvariantCulture;
        var clone = (CultureInfo)culture.Clone();
        clone.DateTimeFormat.Calendar = other;
        return clone;
    }

    private static bool Covers(Calendar calendar, DateTime from, DateTime to) =>
        calendar.Eras.Length == 1 && from >= calendar.MinSupportedDateTime && to <= calendar.MaxSupportedDateTime;

    private static SkUiChartTick[] Fixed(DateTime from, DateTime to, long step, string? format, CultureInfo culture, bool showsEnds, long? origin)
    {
        // Weeks start on the culture's first day; 1 January 0001 was a Monday.
        var offset = origin % step ?? (step % (7 * TimeSpan.TicksPerDay) == 0
            ? ((int)culture.DateTimeFormat.FirstDayOfWeek + 6) % 7 * TimeSpan.TicksPerDay
            : 0);
        var ticks = new List<SkUiChartTick>();
        var first = (from.Ticks - offset + step - 1) / step * step + offset;
        for (var value = first; value <= to.Ticks; value += step)
        {
            if (value < from.Ticks)
                continue;
            var date = new DateTime(value);
            ticks.Add(new SkUiChartTick(value, date.ToString(format ?? TimeFormat(date, step, culture), culture)));
        }
        return showsEnds
            ? SkUiChartScale.WithEnds([.. ticks], from.Ticks, to.Ticks, value => new DateTime((long)value) is var date ? date.ToString(format ?? TimeFormat(date, step, culture), culture) : "")
            : ticks.ToArray();
    }

    private static string TimeFormat(DateTime date, long step, CultureInfo culture)
    {
        // Among times, midnight is where a day starts: it shows the day.
        if (step >= TimeSpan.TicksPerDay || step >= TimeSpan.TicksPerHour && date.TimeOfDay == TimeSpan.Zero)
            return Short(culture.DateTimeFormat.MonthDayPattern);
        if (step >= TimeSpan.TicksPerMinute)
            return culture.DateTimeFormat.ShortTimePattern;
        return step >= TimeSpan.TicksPerSecond ? culture.DateTimeFormat.LongTimePattern : "ss.fff";
    }

    private static string Short(string pattern) => pattern.Replace("MMMM", "MMM", StringComparison.Ordinal);

    private static SkUiChartTick[] Months(DateTime from, DateTime to, int step, string? format, CultureInfo culture)
    {
        var calendar = culture.DateTimeFormat.Calendar;
        var ticks = MonthsAs(format ?? "MMM");
        // The years of the labels count, not those of the range: the room beside a bar in January starts in December.
        return format is null && ticks.Count > 0 && YearOf(ticks[0]) != YearOf(ticks[^1]) ? MonthsAs("MMM yyyy").ToArray() : ticks.ToArray();

        int YearOf(SkUiChartTick tick) => calendar.GetYear(new DateTime((long)tick.Value));

        List<SkUiChartTick> MonthsAs(string pattern)
        {
            var ticks = new List<SkUiChartTick>();
            for (var year = calendar.GetYear(from); year <= calendar.GetYear(to); year++)
                for (var month = 1; month <= MonthsIn(calendar, year); month += step)
                    Add(ticks, calendar, year, month, from, to, pattern, culture);
            return ticks;
        }
    }

    private static SkUiChartTick[] Years(DateTime from, DateTime to, int step, string? format, CultureInfo culture)
    {
        var calendar = culture.DateTimeFormat.Calendar;
        var ticks = new List<SkUiChartTick>();
        for (var year = Math.Max(1, calendar.GetYear(from) / step * step); year <= calendar.GetYear(to); year = step > 1 && year == 1 ? step : year + step)
            Add(ticks, calendar, year, 1, from, to, format ?? "yyyy", culture);
        return ticks.ToArray();
    }

    private static int MonthsIn(Calendar calendar, int year)
    {
        try
        {
            return calendar.GetMonthsInYear(year);
        }
        catch (ArgumentOutOfRangeException)
        {
            return MonthsPerYear; // a calendar's first or last year, which it has only in part
        }
    }

    private static void Add(List<SkUiChartTick> ticks, Calendar calendar, int year, int month, DateTime from, DateTime to, string pattern, CultureInfo culture)
    {
        DateTime date;
        try
        {
            date = calendar.ToDateTime(year, month, 1, 0, 0, 0, 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return; // before the calendar's first day
        }
        if (date >= from && date <= to)
            ticks.Add(new SkUiChartTick(date.Ticks, date.ToString(pattern, culture)));
    }
}
