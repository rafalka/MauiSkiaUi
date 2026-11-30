using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A month view with events (1.15 B5, <see cref="SkUiCalendarDayMarkerLayout.Lines"/>): the number at the top of a day, its
/// markers one per line under it, a "+N" line for what does not fit; screen readers read a day's event captions.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class CalendarEventLinesTests : IDisposable
{
    private const int Width = 280;
    private static readonly DateTime November = new(2026, 11, 1);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();

    public CalendarEventLinesTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
        _dispatcher.Dispose();
        SkUiStrings.Current = new SkUiStrings();
    }

    private static readonly SkUiCalendarDayStyle Busy = new()
    {
        Markers =
        [
            SkUiCalendarMarker.Caption("Standup", Colors.Blue), SkUiCalendarMarker.Caption("Lunch", Colors.Orange),
            SkUiCalendarMarker.Bar(Colors.Green), SkUiCalendarMarker.Caption("Review", Colors.Purple), SkUiCalendarMarker.Dot(Colors.Red),
        ]
    };

    private static readonly SkUiCalendarDayStyle Light = new()
    {
        Markers = [SkUiCalendarMarker.Caption("Gym", Colors.Blue), SkUiCalendarMarker.Dot(Colors.Red)]
    };

    private static SkUiCalendarDayStyle? Style(DateTime day) => day.Day == 10 ? Busy : day.Day == 11 ? Light : null;

    [Fact]
    public void ARowHoldsTheNumberAndThreeLinesWhenTheCalendarSizesItself()
    {
        var calendar = new SkUiCalendar { DisplayDate = November, DayStyle = Style };
        var look = SkUiLook.Current;
        var row = look.CalendarRowHeight + look.CalendarMarkerAreaHeight;
        var chrome = look.CalendarHeaderHeight + look.CalendarDayNamesHeight;
        Assert.Equal(chrome + 6 * row, ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);

        calendar.DayMarkerLayout = SkUiCalendarDayMarkerLayout.Lines;
        Assert.Equal(chrome + 6 * (look.CalendarEventNumberHeight + 3 * look.CalendarMarkerLineHeight),
            ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);
        calendar.DayMarkerLineHeight = 20;
        Assert.Equal(chrome + 6 * (look.CalendarEventNumberHeight + 60), ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);
        calendar.DayMarkerAreaHeight = 30;
        Assert.Equal(chrome + 6 * (look.CalendarEventNumberHeight + 30), ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);
        calendar.DayRowHeight = 100; // the whole day
        Assert.Equal(chrome + 6 * 100, ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.SetDayMarkerLineHeight(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.SetDayMarkerLayout((SkUiCalendarDayMarkerLayout)7));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EventsAreLinesUnderTheNumberAndWhatDoesNotFitIsCounted(bool core)
    {
        // 76 + 6 × 76: each day 28 for the number and 48 for three 16-tall lines.
        const int height = 76 + 6 * 76;
        var contexts = new Dictionary<DateTime, SkUiCalendarDayContext>();
        var cells = new Dictionary<SKRect, bool>();
        bool Painter(SKCanvas _, in SkUiCalendarDayContext day)
        {
            contexts[day.Date] = day;
            return false;
        }
        var texts = new List<string>();
        SkUiTestSurface surface;
        SkUiCalendarModel engine;
        if (core)
        {
            var calendar = new SkUiCoreCalendar().SetDisplayDate(November).SetFirstDayOfWeek(DayOfWeek.Monday).SetFontFamily(SkUiTestHelpers.BundledFontFamily)
                .SetDayStyle(Style).SetDayPainter(Painter).SetDayMarkerLayout(SkUiCalendarDayMarkerLayout.Lines);
            surface = new SkUiTestSurface(new SkUiCoreHost().SetContent(calendar), Width, height);
            engine = calendar.Engine;
        }
        else
        {
            var calendar = new SkUiCalendar
            {
                DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, FontFamily = SkUiTestHelpers.BundledFontFamily, DayStyle = Style,
                DayPainter = Painter, DayMarkerLayout = SkUiCalendarDayMarkerLayout.Lines,
            };
            surface = new SkUiTestSurface(calendar, Width, height);
            engine = calendar.Engine;
        }
        using var _ = surface;
        SkUiLook.Current.CalendarCellPainter = (_, cell) => cells[cell.Bounds] = cell.IsToday;
        try
        {
            surface.Frame(0);
        }
        finally
        {
            SkUiLook.Current.CalendarCellPainter = null;
        }

        var tenth = contexts[new DateTime(2026, 11, 10)];
        Assert.Equal(28, tenth.NumberBounds.Height, 3);
        Assert.Equal(48, tenth.MarkerBounds.Height, 3);
        Assert.Contains(tenth.NumberBounds, cells.Keys); // the look's chrome takes the number's part
        var bitmap = surface.Bitmap;
        // Five markers in three lines: Standup, Lunch, then "+3" (the bar, Review and the dot).
        var area = tenth.MarkerBounds;
        Assert.Equal(SKColors.Blue, bitmap.GetPixel((int)area.Left + 3, (int)area.Top + 8));
        Assert.Equal(SKColors.Orange, bitmap.GetPixel((int)area.Left + 3, (int)area.Top + 24));
        Assert.NotEqual(SKColors.Purple, bitmap.GetPixel((int)area.Left + 3, (int)area.Top + 40));
        Assert.True(InkIn(bitmap, SKRect.Create(area.Left, area.Top + 32, area.Width, 16)), "the +3 line is drawn");
        Assert.Contains(engine.CachedTexts, text => text == "+3");
        // Two markers fit: the caption and, on the next line, the dot.
        var eleventh = contexts[new DateTime(2026, 11, 11)].MarkerBounds;
        Assert.Equal(SKColors.Blue, bitmap.GetPixel((int)eleventh.Left + 3, (int)eleventh.Top + 8));
        Assert.Equal(SKColors.Red, bitmap.GetPixel((int)eleventh.MidX, (int)(eleventh.Top + 16 + 16 * 0.4f)));
        Assert.DoesNotContain(engine.CachedTexts, text => text == "+1");
    }

    [Fact]
    public void ADayTooShortForItsEventsSaysHowManyThereAre()
    {
        SkUiStrings.Current = new SkUiStrings { MoreEventsFormat = "{0} more" };
        var calendar = new SkUiCalendar
        {
            DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, FontFamily = SkUiTestHelpers.BundledFontFamily, DayStyle = Style,
            DayMarkerLayout = SkUiCalendarDayMarkerLayout.Lines, DayMarkerAreaHeight = 16,
        };
        using var surface = new SkUiTestSurface(calendar, Width, 76 + 6 * 44);
        surface.Frame(0);
        Assert.Contains(calendar.Engine.CachedTexts, text => text == "5 more");
        Assert.Contains(calendar.Engine.CachedTexts, text => text == "2 more");
    }

    [Fact]
    public void ScreenReadersReadADaysEvents()
    {
        var calendar = new SkUiCalendar
        {
            DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, SelectedDate = new DateTime(2026, 11, 10), DayStyle = Style,
        };
        var stack = new SkUiVerticalStackLayout();
        stack.Children.Add(calendar);
        SkUiTestHelpers.Arrange(stack, Width, 600);
        var parts = SkUiSemanticsTree.Build(stack).Flatten().Where(node => ReferenceEquals(node.Source, calendar) && node.PartIndex >= 0).ToList();
        Assert.Equal("Selected, Standup, Lunch, Review", parts.Single(part => part.Label == "Tuesday, November 10, 2026").Value);
        Assert.Equal("Gym", parts.Single(part => part.Label == "Wednesday, November 11, 2026").Value);
        Assert.Null(parts.Single(part => part.Label == "Thursday, November 12, 2026").Value);
    }

    private static readonly Color ShiftColor = Colors.Green;

    /// <summary>Days marked with bars and dots that say what they are (#159), a day described as a whole, a caption read otherwise.</summary>
    private static SkUiCalendarDayStyle? Described(DateTime day) => day.Day switch
    {
        3 => new SkUiCalendarDayStyle
        {
            Markers =
            [
                new SkUiCalendarMarker { Kind = SkUiCalendarMarkerKind.Bar, Color = ShiftColor, Description = "Shift" },
                SkUiCalendarMarker.Bar(Colors.Orange).WithDescription("Time off"),
                SkUiCalendarMarker.Dot(Colors.Red), // no description: silent
            ]
        },
        4 => new SkUiCalendarDayStyle
        {
            Description = "Public holiday",
            Markers = [new SkUiCalendarMarker { Kind = SkUiCalendarMarkerKind.Caption, Text = "Xmas", Description = "Christmas" }]
        },
        5 => new SkUiCalendarDayStyle { Description = "", Markers = [new SkUiCalendarMarker { Kind = SkUiCalendarMarkerKind.Caption, Text = "Off", Description = "" }] },
        6 => new SkUiCalendarDayStyle { Description = "Fully booked" },
        _ => null
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenReadersReadMarkerAndDayDescriptionsWithoutDrawingThem(bool core)
    {
        SkUiView root;
        ISkUiAccessibleNode accessible;
        if (core)
        {
            var calendar = new SkUiCoreCalendar().SetDisplayDate(November).SetFirstDayOfWeek(DayOfWeek.Monday).SetSelectedDate(new DateTime(2026, 11, 3))
                .SetDayStyle(Described);
            root = new SkUiCoreHost().SetContent(calendar);
            accessible = calendar;
        }
        else
        {
            var calendar = new SkUiCalendar { DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, SelectedDate = new DateTime(2026, 11, 3), DayStyle = Described };
            var stack = new SkUiVerticalStackLayout();
            stack.Children.Add(calendar);
            root = stack;
            accessible = calendar;
        }
        SkUiTestHelpers.Arrange(root, Width, 600);
        var parts = SkUiSemanticsTree.Build(root).Flatten().Where(node => ReferenceEquals(node.Source, accessible) && node.PartIndex >= 0).ToList();
        string? Value(string label) => parts.Single(part => part.Label == label).Value;
        Assert.Equal("Selected, Shift, Time off", Value("Tuesday, November 3, 2026"));
        Assert.Equal("Public holiday, Christmas", Value("Wednesday, November 4, 2026")); // the description replaces the caption's text
        Assert.Null(Value("Thursday, November 5, 2026")); // empty descriptions silence the day and its caption
        Assert.Equal("Fully booked", Value("Friday, November 6, 2026"));

        // The focused day, as the calendar element reads it.
        var info = new SkUiSemanticsInfo();
        accessible.GetSemantics(info);
        Assert.Equal("Tuesday, November 3, 2026, Selected, Shift, Time off", info.Value);
    }

    [Fact]
    public void WithDescriptionCopiesTheMarker()
    {
        var source = SkUiImageSource.FromVectorText("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1 1'/>");
        var marker = new SkUiCalendarMarker
        {
            Kind = SkUiCalendarMarkerKind.Image, Color = Colors.Red, Text = "T", FontFamily = "F", Source = source, Size = 12, Description = "Old"
        };
        var described = marker.WithDescription("Avatar");
        Assert.NotSame(marker, described);
        Assert.Equal("Old", marker.Description);
        Assert.Equal((SkUiCalendarMarkerKind.Image, Colors.Red, "T", "F", source, 12d, "Avatar"),
            (described.Kind, described.Color, described.Text, described.FontFamily, described.Source, described.Size, described.Description));
        Assert.Null(described.WithDescription(null).Description);
        Assert.Equal("Shift", SkUiCalendarMarker.Bar(ShiftColor).WithDescription("Shift").Description);
        // Every property but the description is copied, including ones added later.
        var properties = typeof(SkUiCalendarMarker).GetProperties();
        Assert.Equal(7, properties.Length); // a new property: give it a non-default value above
        foreach (var property in properties.Where(property => property.Name != nameof(SkUiCalendarMarker.Description)))
        {
            Assert.NotEqual(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null, property.GetValue(marker));
            Assert.Equal(property.GetValue(marker), property.GetValue(described));
        }
    }

    [Fact]
    public void DescriptionsDrawNothing()
    {
        static SkUiCalendarDayStyle? Plain(DateTime day) => day.Day == 3
            ? new SkUiCalendarDayStyle { Markers = [SkUiCalendarMarker.Bar(ShiftColor), SkUiCalendarMarker.Caption("Off", Colors.Blue)] }
            : null;
        static SkUiCalendarDayStyle? Spoken(DateTime day) => day.Day == 3
            ? new SkUiCalendarDayStyle
            {
                Description = "Busy",
                Markers =
                [
                    new SkUiCalendarMarker { Kind = SkUiCalendarMarkerKind.Bar, Color = ShiftColor, Description = "Shift" },
                    new SkUiCalendarMarker { Kind = SkUiCalendarMarkerKind.Caption, Text = "Off", Color = Colors.Blue, Description = "Day off" },
                ]
            }
            : null;
        SKBitmap Draw(Func<DateTime, SkUiCalendarDayStyle?> style)
        {
            var calendar = new SkUiCalendar { DisplayDate = November, FirstDayOfWeek = DayOfWeek.Monday, FontFamily = SkUiTestHelpers.BundledFontFamily, DayStyle = style };
            using var surface = new SkUiTestSurface(calendar, Width, 400);
            surface.Frame(0);
            return surface.Bitmap.Copy();
        }
        using var plain = Draw(Plain);
        using var spoken = Draw(Spoken);
        Assert.Equal(plain.Bytes, spoken.Bytes);
        using var unmarked = Draw(_ => null);
        Assert.NotEqual(plain.Bytes, unmarked.Bytes); // the markers themselves are drawn
    }

    private static bool InkIn(SKBitmap bitmap, SKRect rect)
    {
        var background = bitmap.GetPixel((int)rect.Right - 1, (int)rect.Bottom - 1);
        for (var y = (int)rect.Top; y < (int)rect.Bottom; y++)
            for (var x = (int)rect.Left; x < (int)rect.MidX; x++)
                if (bitmap.GetPixel(x, y) != background)
                    return true;
        return false;
    }
}
