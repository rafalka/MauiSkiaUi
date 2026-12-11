using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A short text beside a day's number (<see cref="SkUiCalendarDayStyle.Badge"/>, #204): drawn at the number's top end (top left
/// right-to-left) on both layers, in the number's color on a selection fill, read by screen readers after the day's description.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class CalendarDayBadgeTests : IDisposable
{
    private const int Width = 280;
    private const int Height = 48 + 28 + 6 * (44 + 20);
    private static readonly DateTime November = new(2026, 11, 1);
    private static readonly DateTime Tenth = new(2026, 11, 10);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();

    public CalendarDayBadgeTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _dispatcher.Dispose();
    }

    private static readonly SkUiCalendarDayStyle Badged = new()
    {
        Markers = [SkUiCalendarMarker.Bar(Colors.Blue)],
        Badge = new SkUiCalendarDayBadge { Text = "+2", Color = Colors.Red, FontAttributes = FontAttributes.Bold },
    };

    private static readonly Color SelectedText = Color.FromRgb(0, 255, 0);

    private static SkUiCalendarDayStyle? Style(DateTime day) => day == Tenth ? Badged : null;

    /// <summary>A calendar of either layer whose tenth of November has a red "+2" badge; <paramref name="days"/> gets each day's rects.</summary>
    private static SkUiTestSurface Surface(bool core, bool rightToLeft, DateTime? selected, Dictionary<DateTime, (SKRect Cell, SKRect Number)> days)
    {
        bool Painter(SKCanvas _, in SkUiCalendarDayContext day)
        {
            days[day.Date] = (day.Bounds, day.NumberBounds);
            return false;
        }

        SkUiView root;
        if (core)
        {
            var calendar = new SkUiCoreCalendar().SetDisplayDate(November).SetFirstDayOfWeek(DayOfWeek.Monday).SetDayMarkerAreaHeight(20)
                .SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetSelectedDate(selected).SetSelectedTextColor(SelectedText).SetDayStyle(Style).SetDayPainter(Painter);
            var host = new SkUiCoreHost().SetContent(calendar);
            if (rightToLeft)
                host.FlowDirection = FlowDirection.RightToLeft;
            root = host;
        }
        else
        {
            root = new SkUiCalendar
            {
                DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, DayMarkerAreaHeight = 20, FontFamily = SkUiTestHelpers.BundledFontFamily,
                SelectedDate = selected, SelectedTextColor = SelectedText, DayStyle = Style, DayPainter = Painter,
                FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            };
        }
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame(0);
        return surface;
    }

    private static bool IsRed(SKColor color) => color is { Red: > 150, Green: < 100, Blue: < 100 };

    private static bool IsGreen(SKColor color) => color is { Green: > 150, Red: < 100, Blue: < 100 };

    /// <summary>The red pixels in <paramref name="rect"/>.</summary>
    private static int RedPixels(SKBitmap bitmap, SKRect rect) => Pixels(bitmap, rect, IsRed);

    private static int Pixels(SKBitmap bitmap, SKRect rect, Func<SKColor, bool> match)
    {
        var count = 0;
        for (var y = (int)Math.Max(0, rect.Top); y < (int)Math.Min(bitmap.Height, rect.Bottom); y++)
        for (var x = (int)Math.Max(0, rect.Left); x < (int)Math.Min(bitmap.Width, rect.Right); x++)
            if (match(bitmap.GetPixel(x, y)))
                count++;
        return count;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TheBadgeIsDrawnAtTheNumbersTopEnd(bool core, bool rightToLeft)
    {
        var days = new Dictionary<DateTime, (SKRect Cell, SKRect Number)>();
        using var surface = Surface(core, rightToLeft, selected: null, days);
        var (cell, number) = days[Tenth];
        var bitmap = surface.Bitmap;
        var endHalf = rightToLeft ? new SKRect(cell.Left, cell.Top, number.MidX, cell.Bottom) : new SKRect(number.MidX, cell.Top, cell.Right, cell.Bottom);
        var startHalf = rightToLeft ? new SKRect(number.MidX, cell.Top, cell.Right, cell.Bottom) : new SKRect(cell.Left, cell.Top, number.MidX, cell.Bottom);
        // Beside the number at its top: red at the end side of the number's upper half, none at its start side or under the number.
        Assert.True(RedPixels(bitmap, new SKRect(endHalf.Left, number.Top, endHalf.Right, number.MidY)) > 5);
        Assert.Equal(0, RedPixels(bitmap, startHalf));
        Assert.Equal(0, RedPixels(bitmap, new SKRect(cell.Left, number.Bottom, cell.Right, cell.Bottom)));
        // Inside its own cell: the neighbors stay clear, and a day without a badge draws none.
        foreach (var neighbor in new[] { Tenth.AddDays(-1), Tenth.AddDays(1) })
            Assert.Equal(0, RedPixels(bitmap, days[neighbor].Cell));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnASelectedDayTheBadgeTakesTheNumbersColor(bool core)
    {
        var days = new Dictionary<DateTime, (SKRect Cell, SKRect Number)>();
        using var surface = Surface(core, rightToLeft: false, selected: Tenth, days);
        var (cell, number) = days[Tenth];
        // The badge's own red would be hard to read on the selection's fill: it is drawn in the selected number's color (green here),
        // above the digits of the narrow cell (their top is about 0.36 em of the 16 DIP font over the number's middle).
        Assert.Equal(0, RedPixels(surface.Bitmap, cell));
        Assert.True(Pixels(surface.Bitmap, new SKRect(number.MidX, cell.Top, cell.Right, number.MidY - 7), IsGreen) > 3);
    }

    [Fact]
    public void ACellWithoutRoomShortensOrLeavesOutTheBadge()
    {
        var calendar = new SkUiCalendar
        {
            DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, FontFamily = SkUiTestHelpers.BundledFontFamily,
            DayStyle = _ => new SkUiCalendarDayStyle { Badge = new SkUiCalendarDayBadge { Text = "+12345678", Color = Colors.Red } },
        };
        var cells = new List<SKRect>();
        calendar.DayPainter = (SKCanvas _, in SkUiCalendarDayContext day) =>
        {
            cells.Add(day.Bounds);
            return false;
        };
        using var surface = new SkUiTestSurface(calendar, 7 * 32, Height);
        surface.Frame(0);
        // Shortened, it is still drawn; every red pixel stays inside the cell it belongs to: none spills into the next column's first DIP.
        Assert.True(cells.Sum(cell => RedPixels(surface.Bitmap, cell)) > 0);
        foreach (var cell in cells.Where(cell => cell.Right < 7 * 32 - 1))
            Assert.Equal(0, RedPixels(surface.Bitmap, new SKRect(cell.Right, cell.Top, cell.Right + 1, cell.Top + cell.Height / 2)));
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(40, true)] // its line (about 47 DIPs) still fits the 64-DIP cell
    [InlineData(60, false)] // taller than the cell: left out
    [InlineData(200, false)]
    public void ALargeFontSizeNeverPaintsOutsideTheCell(double fontSize, bool drawn)
    {
        // One narrow character: wide enough room beside the number at every size, so only its height decides.
        var big = new SkUiCalendarDayStyle { Badge = new SkUiCalendarDayBadge { Text = "+", Color = Colors.Red, FontSize = fontSize } };
        var calendar = new SkUiCalendar
        {
            DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, DayMarkerAreaHeight = 20, FontFamily = SkUiTestHelpers.BundledFontFamily,
            DayStyle = day => day == Tenth ? big : null,
        };
        var cells = new Dictionary<DateTime, SKRect>();
        calendar.DayPainter = (SKCanvas _, in SkUiCalendarDayContext day) =>
        {
            cells[day.Date] = day.Bounds;
            return false;
        };
        // 100-DIP columns.
        using var surface = new SkUiTestSurface(calendar, 700, Height);
        surface.Frame(0);
        var cell = cells[Tenth];
        var all = SKRect.Create(0, 0, 700, Height);
        // Every red pixel is the tenth's: none in the rows above or below it, nor in the columns beside it.
        Assert.Equal(RedPixels(surface.Bitmap, all), RedPixels(surface.Bitmap, cell));
        if (drawn)
            Assert.True(RedPixels(surface.Bitmap, cell) > 0);
        else
            Assert.Equal(0, RedPixels(surface.Bitmap, all));
    }

    [Fact]
    public void ABadgeAsTallAsACellWithAFractionalTopIsPlacedWithoutThrowing()
    {
        // fl(Bottom - Top) is 39 exactly, while fl(Bottom - 39) rounds below Top: a clamp between them would have min > max.
        var cell = new SKRect(0, 3.6433349f, 40, 42.643333f);
        Assert.Equal(39f, cell.Height);
        Assert.True(cell.Bottom - 39f < cell.Top);
        Assert.Equal(cell.Top, SkUiCalendarModel.BadgeTop(cell.Top - 10, cell, 39f));
        Assert.Equal(cell.Top, SkUiCalendarModel.BadgeTop(cell.Top + 10, cell, 39f));
        // An ordinary cell: kept between its top and its bottom less the badge.
        var tall = new SKRect(0, 100, 40, 164);
        Assert.Equal(100f, SkUiCalendarModel.BadgeTop(90, tall, 20));
        Assert.Equal(120f, SkUiCalendarModel.BadgeTop(120, tall, 20));
        Assert.Equal(144f, SkUiCalendarModel.BadgeTop(150, tall, 20));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenReadersReadTheBadgeAfterTheDaysDescription(bool core)
    {
        static SkUiCalendarDayStyle? Described(DateTime day) => day.Day switch
        {
            3 => new SkUiCalendarDayStyle
            {
                Description = "Time off", Badge = new SkUiCalendarDayBadge { Text = "+2", Description = "2 more requests" },
                Markers = [SkUiCalendarMarker.Bar(Colors.Green).WithDescription("Approved")],
            },
            4 => new SkUiCalendarDayStyle { Badge = new SkUiCalendarDayBadge { Text = "+1" } }, // no description: its text
            5 => new SkUiCalendarDayStyle { Badge = new SkUiCalendarDayBadge { Text = "+1", Description = "" } }, // silenced
            _ => null
        };

        SkUiView root;
        object source;
        if (core)
        {
            var calendar = new SkUiCoreCalendar().SetDisplayDate(November).SetFirstDayOfWeek(DayOfWeek.Monday).SetDayStyle(Described);
            root = new SkUiCoreHost().SetContent(calendar);
            source = calendar;
        }
        else
        {
            var calendar = new SkUiCalendar { DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, DayStyle = Described };
            var stack = new SkUiVerticalStackLayout();
            stack.Children.Add(calendar);
            root = stack;
            source = calendar;
        }
        SkUiTestHelpers.Arrange(root, Width, 600);
        var parts = SkUiSemanticsTree.Build(root).Flatten().Where(node => ReferenceEquals(node.Source, source) && node.PartIndex >= 0).ToList();
        string? Value(string label) => parts.Single(part => part.Label == label).Value;
        Assert.Equal("Time off, 2 more requests, Approved", Value("Tuesday, November 3, 2026"));
        Assert.Equal("+1", Value("Wednesday, November 4, 2026"));
        Assert.Null(Value("Thursday, November 5, 2026"));
    }

    [Fact]
    public void InvalidSizesAndAttributesAreRefused()
    {
        Assert.True(double.IsNaN(new SkUiCalendarDayBadge().FontSize));
        Assert.Equal(9, new SkUiCalendarDayBadge { FontSize = 9 }.FontSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiCalendarDayBadge { FontSize = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiCalendarDayBadge { FontSize = double.PositiveInfinity });
        Assert.ThrowsAny<ArgumentException>(() => new SkUiCalendarDayBadge { FontAttributes = (FontAttributes)64 });
    }
}
