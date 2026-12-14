using System.Globalization;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <c>FitsMonthWeeks</c> (issue #209): a month page as tall as the weeks its month spans, so content under the calendar (a legend)
/// does not sit under an empty sixth row. Sunday weeks in en-US: December 2026 spans five weeks, January 2027 six, February 2026 four.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class CalendarFitsMonthWeeksTests : IDisposable
{
    // 280 wide: seven 40-wide columns. Header 48, day names 28, rows of 44 (the look's sizes).
    private const int Width = 280;
    private const int Chrome = 48 + 28;
    private const int Row = 44;
    private static readonly DateTime December = new(2026, 12, 1);
    private static readonly DateTime February = new(2026, 2, 1);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public CalendarFitsMonthWeeksTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _dispatcher.Dispose();
    }

    private static double HeightOf(int rows) => Chrome + rows * Row;

    private static double MeasuredHeight(IView view) => view.Measure(Width, double.PositiveInfinity).Height;

    [Fact]
    public void OffByDefaultAPageHasSixWeeks()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday };
        Assert.False(calendar.FitsMonthWeeks);
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));
        var core = new SkUiCoreCalendar().SetDisplayDate(December).SetFirstDayOfWeek(DayOfWeek.Sunday);
        Assert.False(core.FitsMonthWeeks);
        Assert.Equal(HeightOf(6), core.Measure(Width, double.PositiveInfinity).Height);
    }

    [Theory]
    [InlineData(2026, 12, DayOfWeek.Sunday, 5)]
    [InlineData(2027, 1, DayOfWeek.Sunday, 6)]
    [InlineData(2026, 2, DayOfWeek.Sunday, 4)]
    [InlineData(2026, 2, DayOfWeek.Monday, 5)]
    [InlineData(2026, 11, DayOfWeek.Monday, 6)]
    public void APageIsAsTallAsItsMonthsWeeks(int year, int month, DayOfWeek first, int weeks)
    {
        var date = new DateTime(year, month, 15);
        var calendar = new SkUiCalendar { DisplayDate = date, FirstDayOfWeek = first, FitsMonthWeeks = true };
        Assert.Equal(HeightOf(weeks), MeasuredHeight(calendar));
        var core = new SkUiCoreCalendar().SetDisplayDate(date).SetFirstDayOfWeek(first).SetFitsMonthWeeks(true);
        Assert.Equal(HeightOf(weeks), core.Measure(Width, double.PositiveInfinity).Height);
    }

    [Fact]
    public void ThePageMeasuresAgainWhenTheMonthsWeeksChange()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday };
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));
        calendar.FitsMonthWeeks = true;
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        Assert.True(calendar.GoToNext(animated: false)); // January 2027: six weeks
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));
        calendar.DisplayDate = February;
        Assert.Equal(HeightOf(4), MeasuredHeight(calendar));
        calendar.FirstDayOfWeek = DayOfWeek.Monday;
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        calendar.FitsMonthWeeks = false;
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));

        var core = new SkUiCoreCalendar().SetDisplayDate(December).SetFirstDayOfWeek(DayOfWeek.Sunday);
        Assert.Equal(HeightOf(6), core.Measure(Width, double.PositiveInfinity).Height);
        core.SetFitsMonthWeeks(true);
        Assert.Equal(HeightOf(5), core.Measure(Width, double.PositiveInfinity).Height);
        Assert.True(core.GoToNext(animated: false));
        Assert.Equal(HeightOf(6), core.Measure(Width, double.PositiveInfinity).Height);
        core.SetDisplayDate(February);
        Assert.Equal(HeightOf(4), core.Measure(Width, double.PositiveInfinity).Height);
        core.SetFirstDayOfWeek(DayOfWeek.Monday);
        Assert.Equal(HeightOf(5), core.Measure(Width, double.PositiveInfinity).Height);
    }

    [Fact]
    public void ContentUnderTheCalendarMovesUpToTheLastWeek()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, AreAdjacentDaysVisible = false, FitsMonthWeeks = true };
        var legend = new SkUiLabel { Text = "Legend", HeightRequest = 20 };
        var stack = new SkUiVerticalStackLayout { Children = { calendar, legend } };
        SkUiTestHelpers.Arrange(stack, Width, 1000);
        Assert.Equal(HeightOf(5), calendar.Height);
        Assert.Equal(HeightOf(5), legend.Y);

        // Paging to a month of six weeks lays the stack out again.
        Assert.True(calendar.GoToNext(animated: false));
        SkUiTestHelpers.Arrange(stack, Width, 1000);
        Assert.Equal(HeightOf(6), legend.Y);
    }

    [Fact]
    public void TheRowsTheMonthHasFillTheHeight()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true };
        var engine = calendar.Engine;
        var height = (float)HeightOf(5);
        // The last week's row: 27 to 31 December, 44 tall like the others.
        var hit = engine.HitTest(new Point(20, Chrome + 4 * Row + Row / 2.0), Width, height);
        Assert.Equal(SkUiCalendarPart.Cell, hit.Part);
        Assert.Equal(new DateTime(2026, 12, 27), hit.Date);
        hit = engine.HitTest(new Point(20 + 40 * 4, Chrome + 4 * Row + 2), Width, height);
        Assert.Equal(new DateTime(2026, 12, 31), hit.Date);
        Assert.Equal(new DateTime(2026, 12, 6), engine.HitTest(new Point(20, Chrome + Row + Row / 2.0), Width, height).Date);
        // Taller than its weeks (a height set by the app): the five weeks share it, and the bottom is the last week, not a trimmed
        // sixth row of 3 to 9 January.
        Assert.Equal(new DateTime(2026, 12, 27), engine.HitTest(new Point(20, Chrome + 5 * Row + Row / 2.0), Width, (float)HeightOf(6)).Date);

        // Week numbers: one per week the month has.
        calendar.AreWeekNumbersVisible = true;
        var week = engine.HitTest(new Point(10, Chrome + 4 * Row + Row / 2.0), Width, height);
        Assert.Equal(SkUiCalendarPart.WeekNumber, week.Part);
        Assert.Equal(new DateTime(2026, 12, 27), week.Date);
    }

    [Fact]
    public void ScreenReadersGetTheDaysOfTheWeeksShown()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true, AutomationId = "Cal" };
        var stack = new SkUiVerticalStackLayout { Children = { calendar } };
        SkUiTestHelpers.Arrange(stack, Width, 1000);
        var parts = SkUiSemanticsTree.Build(stack, exposeAutomationIds: true).Flatten()
            .Where(node => ReferenceEquals(node.Source, calendar) && node.PartIndex >= 0).ToList();
        Assert.Equal(3 + 35, parts.Count); // title, previous, next and five weeks of days (with the neighbor months' days)
        Assert.DoesNotContain(parts, part => part.AutomationId == "Cal_2027-01-03");
        var last = parts.Single(part => part.AutomationId == "Cal_2027-01-02");
        Assert.Equal(new Rect(240, Chrome + 4 * Row, 40, Row), last.Bounds);
    }

    [Fact]
    public void AWeekStripIsNotTrimmed()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true, VisibleWeeks = 2 };
        Assert.Equal(HeightOf(2), MeasuredHeight(calendar));
        var core = new SkUiCoreCalendar().SetDisplayDate(December).SetFirstDayOfWeek(DayOfWeek.Sunday).SetFitsMonthWeeks(true).SetVisibleWeeks(2);
        Assert.Equal(HeightOf(2), core.Measure(Width, double.PositiveInfinity).Height);
    }

    [Fact]
    public void TheYearPageKeepsTheHeightOfTheDisplayedMonth()
    {
        var calendar = new SkUiCalendar { DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true };
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        calendar.DisplayMode = SkUiCalendarDisplayMode.Year; // zooming out does not resize the calendar
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        // Paging years moves the display date to 1 January (2027: six weeks, 2026: five): the height stays December's.
        Assert.True(calendar.GoToNext(animated: false));
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        Assert.True(calendar.GoToPrevious(animated: false));
        Assert.True(calendar.GoToPrevious(animated: false));
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        calendar.DisplayMode = SkUiCalendarDisplayMode.Decade;
        Assert.True(calendar.GoToNext(animated: false));
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        // Back in the month view: the month shown decides again (January 2030, Sunday weeks: five).
        calendar.DisplayMode = SkUiCalendarDisplayMode.Month;
        Assert.Equal(new DateTime(2030, 1, 1), calendar.DisplayDate);
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
        calendar.DisplayDate = new DateTime(2027, 1, 1);
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));
    }

    [Fact]
    public void AVerticalSlideStartsWhereTheNewPageWasDrawn()
    {
        // Pages of other weeks are of other heights: the page coming in starts next to the old one, in its own pages.
        var calendar = new SkUiCalendar
        {
            DisplayDate = December, FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true, NavigationOrientation = StackOrientation.Vertical
        };
        using var surface = new SkUiTestSurface(calendar, Width, (int)HeightOf(5));
        surface.Frame(0);
        var engine = calendar.Engine;
        // December (five weeks) to January (six) below it: January starts at December's bottom, 5/6 of its own height down.
        engine.Step(1, animated: true);
        Assert.True(Math.Abs(engine.SlideOffset - 5f / 6) < 0.001f, $"{engine.SlideOffset}");
        engine.StopAnimations();
        // Back up: December ends at January's top, a whole page of its own up.
        engine.Step(-1, animated: true);
        Assert.True(Math.Abs(engine.SlideOffset + 1) < 0.001f, $"{engine.SlideOffset}");
        engine.StopAnimations();

        // A swipe from January (six weeks) let go half a page down: December above it ended at 0.5 × 6 rows, so its top is
        // 0.5 × 6/5 - 1 of its own pages up.
        calendar.DisplayDate = new DateTime(2027, 1, 1);
        surface.Frame(16);
        engine.BeginDrag();
        engine.Drag(0.5 * 6 * Row, Width, (float)HeightOf(6));
        engine.EndDrag(0, Width, (float)HeightOf(6));
        Assert.Equal(12, calendar.DisplayDate.Month);
        Assert.True(Math.Abs(engine.SlideOffset - (0.5f * 6 / 5 - 1)) < 0.001f, $"{engine.SlideOffset}");
    }

    [Fact]
    public void ACalendarSystemsMonthsAreFittedToo()
    {
        // Hebrew months: Tishrei 5787 starts on Saturday 12 September 2026 and has 30 days, so with Sunday weeks it spans six weeks;
        // Heshvan 5787 starts on Monday 12 October 2026 (29 or 30 days): five weeks.
        var hebrew = new HebrewCalendar();
        var calendar = new SkUiCalendar
        {
            CalendarSystem = hebrew, DisplayDate = new DateTime(2026, 9, 20), FirstDayOfWeek = DayOfWeek.Sunday, FitsMonthWeeks = true
        };
        Assert.Equal(HeightOf(6), MeasuredHeight(calendar));
        Assert.True(calendar.GoToNext(animated: false));
        Assert.Equal(hebrew.GetMonth(new DateTime(2026, 10, 12)), hebrew.GetMonth(calendar.DisplayDate));
        Assert.Equal(HeightOf(5), MeasuredHeight(calendar));
    }
}
