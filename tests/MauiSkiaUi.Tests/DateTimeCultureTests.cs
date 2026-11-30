using System.Globalization;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The culture the date and time pickers and the calendar use (<see cref="SkUiDateTimeCulture"/>): the platform's patterns (an Apple
/// region override, a 24-hour setting, the first day of the week) over .NET's culture, only while that culture is the platform's,
/// and the Unicode patterns Apple and Android give as .NET formats.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class DateTimeCultureTests : IDisposable
{
    private static readonly DateTime Morning = new(2026, 11, 29, 9, 30, 5);

    /// <summary>What a Mac set to English with the region Poland and 24-hour time gives (<c>en_US@rg=plzzzz</c>).</summary>
    private static readonly SkUiPlatformDateTimePatterns PolishRegion = new(
        SkUiDateTimeCulture.FromUnicodePattern("dd/MM/y"),
        SkUiDateTimeCulture.FromUnicodePattern("d MMMM y"),
        SkUiDateTimeCulture.FromUnicodePattern("HH:mm"),
        SkUiDateTimeCulture.FromUnicodePattern("HH:mm:ss"),
        DayOfWeek.Monday);

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly RecordingPopupPresenter _presenter = new();
    private readonly ISkUiPopupPresenter? _previousPresenter = SkUiPopups.Presenter;
    private readonly IDisposable _culture = DateTimeWheelsTests.UseCulture("en-US");
    private readonly Func<CultureInfo, SkUiPlatformDateTimePatterns?> _previousPatterns = SkUiDateTimeCulture.PlatformPatterns;

    public DateTimeCultureTests() => SkUiPopups.Presenter = _presenter;

    public void Dispose()
    {
        SkUiDateTimeCulture.PlatformPatterns = _previousPatterns;
        SkUiDateTimeCulture.Invalidate();
        SkUiPopups.Presenter = _previousPresenter;
        _culture.Dispose();
        _ui.Dispose();
    }

    private static void UsePlatform(SkUiPlatformDateTimePatterns? patterns)
    {
        SkUiDateTimeCulture.PlatformPatterns = _ => patterns;
        SkUiDateTimeCulture.Invalidate();
    }

    [Theory]
    [InlineData("dd/MM/y", "29/11/2026")]
    [InlineData("M/d/yy", "11/29/26")]
    [InlineData("d.MM.y", "29.11.2026")]
    [InlineData("y-MM-dd", "2026-11-29")]
    [InlineData("d MMMM y", "29 November 2026")]
    [InlineData("EEEE, d 'de' MMMM 'de' y", "Sunday, 29 de November de 2026")]
    [InlineData("EEE d MMM", "Sun 29 Nov")]
    [InlineData("y年M月d日", "2026年11月29日")]
    [InlineData("HH:mm", "09:30")]
    [InlineData("H:mm:ss", "9:30:05")]
    [InlineData("h:mm a", "9:30 AM")]
    [InlineData("hh 'o''clock' a", "09 o'clock AM")]
    [InlineData("HH.mm.ss", "09.30.05")]
    public void UnicodePatternsBecomeDotNetFormats(string unicode, string expected) =>
        Assert.Equal(expected, Morning.ToString(SkUiDateTimeCulture.FromUnicodePattern(unicode)!, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("aK:mm")] // Japanese 12-hour time: 午前0:30, hours 0 to 11
    [InlineData("kk:mm")] // hours 1 to 24
    public void HoursDotNetCannotWriteKeepTheCulturesPattern(string unicode) => Assert.Null(SkUiDateTimeCulture.FromUnicodePattern(unicode));

    [Fact]
    public void QuotedLettersAreNotFields() =>
        Assert.Equal("09 k", Morning.ToString(SkUiDateTimeCulture.FromUnicodePattern("HH 'k'")!, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("gregorian", true)]
    [InlineData(null, true)]
    [InlineData("buddhist", false)] // 2569 BE: .NET's Gregorian culture would write 2026 A.D. with Apple's pattern
    [InlineData("japanese", false)]
    [InlineData("islamic-umalqura", false)]
    public void ThePlatformsDatePatternsNeedTheGregorianCalendar(string? calendar, bool expected) =>
        Assert.Equal(expected, SkUiDateTimeCulture.UsesPlatformDates(calendar));

    [Fact]
    public void TheGregorianVariantKeepsThePlatformsPatterns()
    {
        // A culture whose own calendar is another: switching to the Gregorian calendar resets .NET's date patterns.
        using var _ = DateTimeWheelsTests.UseCulture("th-TH");
        UsePlatform(PolishRegion);
        var gregorian = SkUiDateTimeCulture.Gregorian;
        Assert.IsType<GregorianCalendar>(gregorian.DateTimeFormat.Calendar);
        Assert.Equal(@"dd\/MM\/yyyy", gregorian.DateTimeFormat.ShortDatePattern); // th-TH's own: d/M/yyyy
        Assert.Equal("05/01/2026", new DateTime(2026, 1, 5).ToString("d", gregorian));
        Assert.Equal("d MMMM yyyy", gregorian.DateTimeFormat.LongDatePattern); // the month names stay the language's
        Assert.Equal(DayOfWeek.Monday, gregorian.DateTimeFormat.FirstDayOfWeek);
        Assert.Same(gregorian, SkUiDateTimeCulture.Gregorian);

        UsePlatform(null);
        Assert.Same(SkUiCalendarGrid.Gregorian(CultureInfo.CurrentCulture), SkUiDateTimeCulture.Gregorian);
    }

    [Fact]
    public void AGregorianCultureIsItsOwnGregorianVariant()
    {
        UsePlatform(PolishRegion);
        Assert.Same(SkUiDateTimeCulture.Current, SkUiDateTimeCulture.Gregorian);
    }

    [Fact]
    public void SeparatorsStayAsThePlatformWritesThem()
    {
        // .NET reads an unescaped "/" or ":" as the culture's separator; the platform's pattern already has the right one.
        var format = SkUiDateTimeCulture.FromUnicodePattern("dd/MM/y HH:mm");
        Assert.Equal("29/11/2026 09:30", Morning.ToString(format, new CultureInfo("de-DE")));
    }

    [Fact]
    public void ThePatternsGoOverACopyOfTheCulture()
    {
        var english = new CultureInfo("en-US");
        var culture = SkUiDateTimeCulture.Apply(english, PolishRegion);
        Assert.True(culture.IsReadOnly);
        Assert.Equal("29/11/2026", Morning.ToString("d", culture));
        Assert.Equal("29 November 2026", Morning.ToString("D", culture));
        Assert.Equal("09:30", Morning.ToString("t", culture));
        Assert.Equal("09:30:05", Morning.ToString("T", culture));
        Assert.Equal("29/11/2026 09:30", Morning.ToString("g", culture));
        Assert.Equal("29 November 2026 09:30:05", Morning.ToString("F", culture));
        Assert.Equal(DayOfWeek.Monday, culture.DateTimeFormat.FirstDayOfWeek);
        Assert.Equal("Sunday", culture.DateTimeFormat.GetDayName(DayOfWeek.Sunday)); // the language's names stay
        Assert.Equal("11/29/2026", Morning.ToString("d", english));
        Assert.Same(english, SkUiDateTimeCulture.Apply(english, default));
    }

    [Theory]
    [InlineData("en_US@rg=plzzzz", "en-US", true)]
    [InlineData("en_US", "en-US", true)]
    [InlineData("en-US", "en-US", true)]
    [InlineData("zh-Hans_CN", "zh-Hans-CN", true)]
    [InlineData("en-US-u-fw-mon", "en-US", true)]
    [InlineData("pl_PL", "en-US", false)] // the app set its own culture
    [InlineData("en_GB", "en-US", false)]
    [InlineData("", "en-US", false)]
    public void OnlyThePlatformsOwnCultureTakesItsPatterns(string locale, string culture, bool expected) =>
        Assert.Equal(expected, SkUiDateTimeCulture.IsPlatformCulture(new CultureInfo(culture), locale));

    [Fact]
    public void TheCultureIsKeptUntilSomethingChanges()
    {
        UsePlatform(PolishRegion);
        var first = SkUiDateTimeCulture.Current;
        Assert.Same(first, SkUiDateTimeCulture.Current);
        Assert.Equal("09:30", Morning.ToString("t", first));

        using (DateTimeWheelsTests.UseCulture("de-DE"))
            Assert.NotSame(first, SkUiDateTimeCulture.Current);

        UsePlatform(null);
        Assert.Same(CultureInfo.CurrentCulture, SkUiDateTimeCulture.Current);
    }

    [Fact]
    public void ThePickersWriteAndChooseInThePlatformsFormats()
    {
        UsePlatform(PolishRegion);
        var time = new SkUiTimePicker { Time = new TimeSpan(9, 30, 0) };
        var date = new SkUiDatePicker { Date = Morning.Date };
        var custom = new SkUiDatePicker { Date = Morning.Date, Format = "MMM d, yyyy" };
        var stack = new SkUiVerticalStackLayout { Children = { time, date, custom } };
        SkUiTestHelpers.Arrange(stack, 360, 700);

        Assert.Equal("09:30", TimePickerTests.Field(time));
        Assert.Equal("29/11/2026", DatePickerTests.FieldText(date));
        Assert.Equal("Nov 29, 2026", DatePickerTests.FieldText(custom)); // a custom format is the app's

        time.IsOpen = true;
        var request = Assert.IsType<SkUiTimePopupRequest>(_presenter.Current);
        Assert.True(request.Is24Hour); // no AM / PM wheel
        Assert.Equal([9, 30], request.SelectedIndices);
    }

    [Fact]
    public void CorePickersWriteInThePlatformsFormats()
    {
        UsePlatform(PolishRegion);
        var time = new SkUiCoreTimePicker().SetTime(new TimeSpan(21, 5, 0));
        var date = new SkUiCoreDatePicker().SetDate(Morning.Date);
        var stack = new SkUiVerticalStackLayout { Children = { new SkUiCoreHost().SetContent(time), new SkUiCoreHost().SetContent(date) } };
        SkUiTestHelpers.Arrange(stack, 360, 700);
        var elements = SkUiSemanticsTree.Build(stack).Flatten().ToList();
        Assert.Equal("21:05", elements.Single(element => ReferenceEquals(element.Source, time)).Value);
        Assert.Equal("29/11/2026", elements.Single(element => ReferenceEquals(element.Source, date)).Value);
    }

    [Fact]
    public void TheCalendarStartsTheWeekOnThePlatformsDay()
    {
        UsePlatform(null);
        Assert.Equal(DayOfWeek.Sunday, new SkUiCoreCalendar().Model.EffectiveFirstDayOfWeek);
        UsePlatform(PolishRegion);
        Assert.Equal(DayOfWeek.Monday, new SkUiCoreCalendar().Model.EffectiveFirstDayOfWeek);
        Assert.Equal(DayOfWeek.Saturday, new SkUiCoreCalendar().SetFirstDayOfWeek(DayOfWeek.Saturday).Model.EffectiveFirstDayOfWeek);
    }
}
