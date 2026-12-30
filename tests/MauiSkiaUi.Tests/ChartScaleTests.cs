using System.Globalization;
using MauiSkiaUi.Charts;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>SkiaUi.Maui.Charts: ranges, scales and ticks.</summary>
public class ChartScaleTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static SkUiChartRange Data(params double[] values) => default(SkUiChartRange).Include(values);

    private static SkUiChartScale Numeric(SkUiChartRange data, double? minimum = null, double? maximum = null, int ticks = 6, string? format = null, CultureInfo? culture = null) =>
        SkUiChartScale.Numeric(data, minimum, maximum, ticks, format, culture ?? Invariant);

    private static SkUiChartScale Dates(DateTime from, DateTime to, int ticks = 6, string? format = null, CultureInfo? culture = null) =>
        SkUiChartScale.Date(Data(from.Ticks, to.Ticks), null, null, ticks, format, culture ?? Invariant);

    private static string[] Labels(SkUiChartScale scale) => scale.Ticks.Select(tick => tick.Label).ToArray();

    private static void IsSound(SkUiChartScale scale, int maximumTicks)
    {
        Assert.True(double.IsFinite(scale.Minimum) && double.IsFinite(scale.Maximum), $"{scale.Minimum} to {scale.Maximum}");
        Assert.True(scale.Minimum < scale.Maximum, $"{scale.Minimum} to {scale.Maximum}");
        Assert.InRange(scale.Ticks.Count, 0, maximumTicks);
        Assert.Equal(0, scale.Fraction(scale.Minimum), 9);
        Assert.Equal(1, scale.Fraction(scale.Maximum), 9);
        for (var index = 0; index < scale.Ticks.Count; index++)
        {
            Assert.InRange(scale.Fraction(scale.Ticks[index].Value), -1e-6, 1 + 1e-6);
            if (index > 0)
                Assert.True(scale.Ticks[index].Value > scale.Ticks[index - 1].Value, "Ticks ascend.");
        }
    }

    [Fact]
    public void RangeSkipsGaps()
    {
        Assert.True(Data().IsEmpty);
        Assert.True(Data(double.NaN, double.PositiveInfinity, double.NegativeInfinity).IsEmpty);

        var range = Data(double.NaN, 3, double.PositiveInfinity, -2);
        Assert.Equal((-2, 3), (range.Minimum, range.Maximum));
    }

    [Fact]
    public void NumericTicksAreRoundAndEndsMoveOut()
    {
        var scale = Numeric(Data(3, 97));

        Assert.Equal((0, 100), (scale.Minimum, scale.Maximum));
        Assert.Equal(["0", "20", "40", "60", "80", "100"], Labels(scale));
        Assert.Equal(0.25, scale.Fraction(25), 9);
        Assert.Equal(25, scale.Value(0.25), 9);
    }

    [Fact]
    public void EndsOfTheAppStayExact()
    {
        var scale = Numeric(Data(3, 97), 5, 95);

        Assert.Equal((5, 95), (scale.Minimum, scale.Maximum));
        Assert.Equal(["20", "40", "60", "80"], Labels(scale));

        // Set the wrong way round, and beyond the data on one side.
        Assert.Equal((5, 95), (Numeric(Data(3, 97), 95, 5).Minimum, Numeric(Data(3, 97), 95, 5).Maximum));
        IsSound(Numeric(Data(3, 97), minimum: 200), 6);
        IsSound(Numeric(Data(3, 97), maximum: -200), 6);
        IsSound(Numeric(Data(), minimum: 200), 6);
        IsSound(Numeric(Data(), maximum: -200), 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnEndThatIsNoNumberIsNotSet(double end)
    {
        Assert.Equal((0, 100), (Numeric(Data(3, 97), end, end).Minimum, Numeric(Data(3, 97), end, end).Maximum));

        var from = new DateTime(2026, 1, 1);
        var data = Data(from.Ticks, from.AddDays(30).Ticks);
        var scale = SkUiChartScale.Date(data, end, end, 6, null, Invariant);
        Assert.Equal((data.Minimum, data.Maximum), (scale.Minimum, scale.Maximum));
        Assert.NotEmpty(scale.Ticks);
    }

    [Theory]
    [InlineData(1.767e15, 1.7675e15)]
    [InlineData(1, 1 + 1e-8)]
    [InlineData(0, 2e15)]
    [InlineData(1e-12, 9e-12)]
    [InlineData(-3e20, 3e20)]
    public void EveryTickHasALabelOfItsOwnInOneFormat(double minimum, double maximum)
    {
        var labels = Labels(Numeric(Data(minimum, maximum)));

        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.Single(labels.Select(label => label.Contains('E')).Distinct());
    }

    [Fact]
    public void SmallStepsKeepTheirDigits()
    {
        Assert.Equal(["0.0", "0.1", "0.2", "0.3", "0.4", "0.5"], Labels(Numeric(Data(0, 0.5))));
        Assert.Equal(["-0.02", "-0.01", "0.00", "0.01", "0.02"], Labels(Numeric(Data(-0.02, 0.02))));
    }

    [Theory]
    [InlineData]
    [InlineData(0d)]
    [InlineData(5d)]
    [InlineData(-5d)]
    [InlineData(5d, 5d, 5d)]
    [InlineData(double.NaN)]
    [InlineData(double.NaN, 7d, double.PositiveInfinity)]
    [InlineData(double.MinValue, double.MaxValue)]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    [InlineData(0d, double.Epsilon)]
    [InlineData(1e16, 1e16 + 2)]
    [InlineData(1e-300, 2e-300)]
    [InlineData(-1e9, 1e-9)]
    public void AnyDataGivesASoundAxis(params double[] values)
    {
        foreach (var ticks in new[] { 0, 2, 3, 6, 20 })
            IsSound(Numeric(Data(values), ticks: ticks), Math.Max(3, ticks));
    }

    [Fact]
    public void NumbersFollowTheCultureAndTheFormat()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal(["0,0", "0,1", "0,2"], Labels(Numeric(Data(0, 0.2), ticks: 3, culture: german)));
        Assert.Equal(["0", "5.000", "10.000"], Labels(Numeric(Data(0, 10_000), ticks: 3, culture: german)));
        Assert.Equal(["0 %", "50 %", "100 %"], Labels(Numeric(Data(0, 1), ticks: 3, format: "0 %")));
    }

    [Fact]
    public void DatesTickAtWholeUnits()
    {
        var day = new DateTime(2026, 3, 2);
        Assert.Equal(["00:00", "00:15", "00:30", "00:45", "01:00"], Labels(Dates(day.AddHours(24), day.AddHours(25), format: "HH:mm")));
        Assert.Equal(["Jan", "Feb", "Mar", "Apr", "May"], Labels(Dates(new DateTime(2026, 1, 1), new DateTime(2026, 5, 20))));
        Assert.Equal(["Oct 2025", "Jan 2026", "Apr 2026", "Jul 2026"], Labels(Dates(new DateTime(2025, 9, 10), new DateTime(2026, 9, 1), 5)));
        // Room beside the first bar reaches into the year before, but no label does.
        Assert.Equal(["Jan", "Feb", "Mar", "Apr", "May"], Labels(Dates(new DateTime(2025, 12, 17), new DateTime(2026, 5, 20))));
        Assert.Equal(["2000", "2005", "2010", "2015", "2020", "2025"], Labels(Dates(new DateTime(1999, 6, 1), new DateTime(2026, 6, 1))));

        // The ends stay at the data.
        var scale = Dates(day.AddHours(7), day.AddHours(13));
        Assert.Equal(day.AddHours(7).Ticks, scale.Minimum);
        Assert.All(scale.Ticks, tick => Assert.Equal(0, new DateTime((long)tick.Value).Minute));
    }

    [Fact]
    public void MidnightShowsTheDay()
    {
        var labels = Labels(Dates(new DateTime(2026, 3, 1, 10, 0, 0), new DateTime(2026, 3, 2, 14, 0, 0)));

        Assert.Equal(["12:00", "18:00", "Mar 02", "06:00", "12:00"], labels);
    }

    [Theory]
    [InlineData("en-US", DayOfWeek.Sunday)]
    [InlineData("de-DE", DayOfWeek.Monday)]
    public void WeeksStartOnTheCulturesFirstDay(string culture, DayOfWeek first)
    {
        var scale = Dates(new DateTime(2026, 3, 4), new DateTime(2026, 4, 3), culture: CultureInfo.GetCultureInfo(culture));

        Assert.True(scale.Ticks.Count >= 4);
        Assert.All(scale.Ticks, tick => Assert.Equal(first, new DateTime((long)tick.Value).DayOfWeek));
    }

    [Theory]
    [InlineData("ar-SA")] // Um Al Qura, 1900 to 2077
    [InlineData("th-TH")] // Buddhist
    [InlineData("fa-IR")] // Persian
    [InlineData("he-IL")]
    [InlineData("ja-JP")]
    public void EveryCalendarGetsASoundAxis(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        foreach (var (from, to) in new[]
        {
            (new DateTime(2026, 1, 5), new DateTime(2026, 11, 5)),
            (new DateTime(1980, 1, 5), new DateTime(2026, 11, 5)),
            (new DateTime(1850, 1, 5), new DateTime(2200, 11, 5)),
            (DateTime.MinValue, DateTime.MaxValue)
        })
        {
            var scale = Dates(from, to, culture: culture);
            IsSound(scale, 6);
            Assert.NotEmpty(scale.Ticks);
        }
    }

    [Fact]
    public void ACalendarWithErasGivesWayToOneWithYearNumbers()
    {
        var japanese = new CultureInfo("ja-JP");
        japanese.DateTimeFormat.Calendar = new JapaneseCalendar();
        foreach (var (from, to) in new[] { (1980, 2026), (1980, 1987), (2018, 2020), (2021, 2026) })
        {
            var scale = Dates(new DateTime(from, 1, 1), new DateTime(to, 6, 1), culture: japanese);
            IsSound(scale, 6);
            Assert.NotEmpty(scale.Ticks);
        }
        Assert.Equal("1980", Labels(Dates(new DateTime(1980, 1, 1), new DateTime(2026, 1, 1), culture: japanese))[0]);
    }

    [Fact]
    public void TheEndOfTimeIsStillAnAxis()
    {
        IsSound(SkUiChartScale.Date(Data(1e30), null, null, 6, null, Invariant), 6);
        IsSound(SkUiChartScale.Date(Data(-1e30), null, null, 6, null, Invariant), 6);
        IsSound(SkUiChartScale.Date(Data(new DateTime(2026, 1, 1).Ticks), DateTime.MaxValue.Ticks, null, 6, null, Invariant), 6);
        IsSound(SkUiChartScale.Date(Data(), DateTime.MaxValue.Ticks, DateTime.MaxValue.Ticks, 6, null, Invariant), 6);
    }

    [Fact]
    public void DateTicksFitAtEverySpan()
    {
        var from = new DateTime(2023, 2, 1);
        for (var days = 1e-7; days < 700_000; days *= 1.13)
            foreach (var ticks in new[] { 3, 4, 7 })
            {
                var scale = Dates(from, from.AddTicks((long)(days * TimeSpan.TicksPerDay)), ticks);
                IsSound(scale, ticks);
                // From a day on there is always something to read. Below that a step of 1 ms can be longer than the axis.
                Assert.True(scale.Ticks.Count > 0 || days < 1, $"{days} days, {ticks} ticks");
            }
    }

    [Fact]
    public void ThaiYearsAreBuddhist() =>
        Assert.Equal("2560", Labels(Dates(new DateTime(2016, 6, 1), new DateTime(2036, 6, 1), culture: CultureInfo.GetCultureInfo("th-TH")))[0]);

    [Fact]
    public void ASingleDateAndNoDatesWork()
    {
        var date = new DateTime(2026, 3, 2, 12, 0, 0);
        var single = Dates(date, date);
        IsSound(single, 6);
        Assert.Equal(0.5, single.Fraction(date.Ticks), 6);
        Assert.NotEmpty(single.Ticks);

        var none = SkUiChartScale.Date(Data(), null, null, 6, null, Invariant);
        IsSound(none, 6);
        Assert.Empty(none.Ticks);

        // Values that are no dates (negative, beyond the year 9999) do not throw.
        IsSound(SkUiChartScale.Date(Data(-1e30, 1e30), null, null, 6, null, Invariant), 6);
    }

    [Fact]
    public void CategoriesHaveABandEachAndThinOut()
    {
        var scale = SkUiChartScale.Category(["a", "b", "c", "d"], 10);
        Assert.Equal(["a", "b", "c", "d"], Labels(scale));
        Assert.Equal(0.125, scale.Fraction(0), 9);
        Assert.Equal(0.875, scale.Fraction(3), 9);

        Assert.Equal(["0", "3", "6", "9"], Labels(SkUiChartScale.Category(Enumerable.Range(0, 10).Select(i => i.ToString(Invariant)).ToArray(), 4)));

        IsSound(SkUiChartScale.Category([], 5), 0);
    }
}
