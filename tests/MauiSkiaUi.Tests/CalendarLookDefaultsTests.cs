using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Platform looks' calendars (1.15 B3): what marks today, the selection's shape, fill and number come from the look while the app
/// sets none (<see cref="SkUiLook.CalendarTodayStyle"/>, <see cref="SkUiLook.CalendarSelectionShape"/>,
/// <see cref="SkUiLook.CalendarSelectionColor"/>, <see cref="SkUiLook.CalendarSelectedTextColor"/>), the app's values win, and the
/// platform looks' sizes and drawing. November 2026 in en-US; the selected day is the 10th.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class CalendarLookDefaultsTests : IDisposable
{
    private const int Width = 280;
    private static readonly DateTime November = new(2026, 11, 1);
    private static readonly DateTime Tenth = new(2026, 11, 10);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly SkUiLook _look = SkUiLook.Current;
    private readonly SkUiColorScheme _scheme = SkUiColorScheme.Current;
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public CalendarLookDefaultsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        SkUiLook.Current = _look;
        SkUiColorScheme.Current = _scheme;
        CultureInfo.CurrentCulture = _culture;
        _dispatcher.Dispose();
    }

    private static void Use(DefaultSkUiLook look)
    {
        SkUiLook.Current = look;
        SkUiColorScheme.Current = look.GetColorScheme(false);
    }

    private static SKColor Accent => SkUiShapePainter.ToSkColor(SkUiColorScheme.Current.Accent);

    /// <summary>Draws <paramref name="root"/> once and returns the look's cell paint and the day painter's context of the 10th.</summary>
    private static (SkUiCalendarCellPaint Cell, SkUiCalendarDayContext Day, SKBitmap Bitmap) DrawTenth(SkUiView root, Action<SkUiCalendarDayPainter> setPainter,
        out SkUiTestSurface surface, int height = 420)
    {
        SkUiCalendarDayContext day = default;
        setPainter((SKCanvas _, in SkUiCalendarDayContext context) =>
        {
            if (context.Date == Tenth)
                day = context;
            return false;
        });
        var cells = new List<SkUiCalendarCellPaint>();
        var look = SkUiLook.Current;
        look.CalendarCellPainter = (canvas, cell) => cells.Add(cell);
        try
        {
            surface = new SkUiTestSurface(root, Width, height);
            surface.Frame(0);
        }
        finally
        {
            look.CalendarCellPainter = null;
        }
        var tenth = day;
        return (cells.Single(cell => cell.Bounds == tenth.NumberBounds), tenth, surface.Bitmap);
    }

    private static SkUiCalendar Calendar() => new() { DisplayDate = November, SelectedDate = Tenth };

    [Fact]
    public void TheDefaultLookKeepsTheMarksOf113()
    {
        Use(new DefaultSkUiLook());
        var calendar = Calendar();
        var (cell, day, _) = DrawTenth(calendar, painter => calendar.DayPainter = painter, out var surface);
        using var surfaceScope = surface;
        Assert.Equal(SkUiCalendarTodayStyle.Ring, cell.TodayStyle);
        Assert.Equal(SkUiCalendarSelectionShape.Circle, cell.Shape);
        Assert.Equal(Accent, cell.SelectionColor);
        Assert.Equal(SKColors.White, day.TextColor); // on the solid accent
        Assert.Equal(SkUiCalendarTodayStyle.Ring, calendar.TodayStyle);
    }

    [Fact]
    public void OnIosTodayIsTheAccentNumberAndTheSelectionALightTint()
    {
        Use(new IosSkUiLook());
        var calendar = Calendar();
        var (cell, day, bitmap) = DrawTenth(calendar, painter => calendar.DayPainter = painter, out var surface);
        using var surfaceScope = surface;
        Assert.Equal(SkUiCalendarTodayStyle.Text, cell.TodayStyle);
        Assert.Equal(Accent.WithAlpha((byte)Math.Round(Accent.Alpha * 0.14)), cell.SelectionColor);
        Assert.Equal(Accent, day.TextColor);
        Assert.Equal(SkUiCalendarTodayStyle.Ring, calendar.TodayStyle); // the getter reads the property's default while it is not set
        Assert.NotEqual(Accent, bitmap.GetPixel((int)cell.Bounds.MidX - 12, (int)cell.Bounds.MidY)); // a tint, not the solid accent

        // The app's values win; cleared, the look's again (ClearValue of an unchanged value raises no change).
        calendar.TodayStyle = SkUiCalendarTodayStyle.Ring;
        calendar.SelectionColor = Colors.DarkRed;
        (cell, day, _) = DrawTenth(calendar, painter => calendar.DayPainter = painter, out var again);
        using var againScope = again;
        Assert.Equal(SkUiCalendarTodayStyle.Ring, cell.TodayStyle);
        Assert.Equal(SkUiShapePainter.ToSkColor(Colors.DarkRed), cell.SelectionColor);
        Assert.Equal(SKColors.White, day.TextColor); // a solid selection of the app's: white or near black
        calendar.ClearValue(SkUiCalendar.TodayStyleProperty);
        calendar.ClearValue(SkUiCalendar.SelectionColorProperty);
        (cell, _, _) = DrawTenth(calendar, painter => calendar.DayPainter = painter, out var cleared);
        using var clearedScope = cleared;
        Assert.Equal(SkUiCalendarTodayStyle.Text, cell.TodayStyle);
    }

    [Fact]
    public void OnTheMacTheSelectionIsASolidRoundedSquareOnCompactRows()
    {
        Use(new MacSkUiLook());
        var calendar = new SkUiCoreCalendar().SetDisplayDate(November).SetSelectedDate(Tenth);
        var host = new SkUiCoreHost().SetContent(calendar);
        var (cell, day, _) = DrawTenth(host, painter => calendar.SetDayPainter(painter), out var surface);
        using var surfaceScope = surface;
        Assert.Equal(SkUiCalendarSelectionShape.RoundedSquare, cell.Shape);
        Assert.Equal(SkUiCalendarTodayStyle.Text, cell.TodayStyle); // as iOS
        Assert.Equal(Accent, cell.SelectionColor);
        Assert.Equal(SKColors.White, day.TextColor);
        // With a day painter, rows grow by the look's marker area (14).
        Assert.Equal(36 + 24 + 6 * (32 + 14), calendar.Measure(Width, double.PositiveInfinity).Height, 3);

        // The Core twin's set values win.
        calendar.SetSelectionShape(SkUiCalendarSelectionShape.Circle).SetTodayStyle(SkUiCalendarTodayStyle.Filled);
        (cell, _, _) = DrawTenth(host, painter => calendar.SetDayPainter(painter), out var again);
        using var againScope = again;
        Assert.Equal(SkUiCalendarSelectionShape.Circle, cell.Shape);
        Assert.Equal(SkUiCalendarTodayStyle.Filled, cell.TodayStyle);
    }

    [Fact]
    public void OnWindowsTodayIsFilledAndTheSelectionARing()
    {
        Use(new WindowsSkUiLook());
        var calendar = Calendar();
        SkUiCalendarDayContext tenth = default;
        calendar.DayPainter = (SKCanvas _, in SkUiCalendarDayContext context) =>
        {
            if (context.Date == Tenth)
                tenth = context;
            return true; // no numbers: only the look's chrome
        };
        using var surface = new SkUiTestSurface(calendar, Width, 420);
        surface.Frame(0);
        Assert.Equal(SkUiShapePainter.ToSkColor(SkUiColorScheme.Current.DefaultForeground), tenth.TextColor); // the days' own color
        var bounds = tenth.NumberBounds;
        var bitmap = surface.Bitmap;
        // A ring: the accent at the shape's edge (2 in from the cell, 1 into the 2-wide stroke), the background inside.
        Assert.Equal(Accent, bitmap.GetPixel((int)bounds.MidX, (int)(bounds.MidY - Math.Min(bounds.Width, bounds.Height) / 2 + 3)));
        Assert.NotEqual(Accent, bitmap.GetPixel((int)bounds.MidX, (int)bounds.MidY));
        Assert.Equal(44 + 32 + 6 * (40 + 14), ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3); // with the painter's marker area
    }

    /// <summary>The Windows look's selected day is outlined over today's fill, so today's number keeps the color that reads on that fill.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void OnWindowsTodaysNumberReadsOnItsFillWhileSelected(bool core, bool isDark)
    {
        var look = new WindowsSkUiLook();
        SkUiLook.Current = look;
        SkUiColorScheme.Current = look.GetColorScheme(isDark);
        SKColor? today = null;
        SkUiCalendarDayPainter painter = (SKCanvas _, in SkUiCalendarDayContext context) =>
        {
            if (context is { IsToday: true })
                today = context.TextColor;
            return false;
        };
        var drawn = new SkUiCalendar { DayPainter = painter };
        var twin = new SkUiCoreCalendar().SetDayPainter(painter);
        SkUiView root = core ? new SkUiCoreHost().SetContent(twin) : drawn;

        SKColor Today(Action<SkUiCalendar> set, Action<SkUiCoreCalendar> setTwin)
        {
            if (core)
                setTwin(twin);
            else
                set(drawn);
            today = null;
            using var surface = new SkUiTestSurface(root, Width, 420);
            surface.Frame(0);
            return Assert.NotNull(today);
        }

        var unselected = Today(_ => { }, _ => { });
        Assert.Equal(isDark ? new SKColor(0x1C, 0x1C, 0x1E) : SKColors.White, unselected);
        Assert.Equal(unselected, Today(calendar => calendar.SelectedDate = DateTime.Today, calendar => calendar.SetSelectedDate(DateTime.Today)));
        // The app's color for selected days wins, and without the fill the number has the days' color.
        Assert.Equal(SKColors.Red, Today(calendar => calendar.SelectedTextColor = Colors.Red, calendar => calendar.SetSelectedTextColor(Colors.Red)));
        Assert.Equal(SkUiShapePainter.ToSkColor(SkUiColorScheme.Current.DefaultForeground), Today(
            calendar => calendar.SetSelectedTextColor(null).SetTodayStyle(SkUiCalendarTodayStyle.Ring),
            calendar => calendar.SetSelectedTextColor(null).SetTodayStyle(SkUiCalendarTodayStyle.Ring)));
    }

    /// <summary>A selected month is filled on the Windows look too (only days are outlined): its name reads on the fill.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void OnWindowsASelectedMonthsNameReadsOnItsFill(bool isDark, bool isPaleTint)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = new WindowsSkUiLook();
        SkUiLook.Current = look;
        SkUiColorScheme.Current = look.GetColorScheme(isDark);
        var calendar = Calendar();
        calendar.FontFamily = SkUiTestHelpers.BundledFontFamily;
        calendar.MinimumDisplayMode = SkUiCalendarDisplayMode.Year;
        calendar.DisplayMode = SkUiCalendarDisplayMode.Year;
        if (isPaleTint)
            calendar.SelectionColor = SkUiColorScheme.Current.Accent.WithAlpha(0.2f);
        var selected = SKRect.Empty;
        look.CalendarCellPainter = (canvas, cell) =>
        {
            if (!cell.IsSelected)
                return;
            selected = cell.Bounds;
            using var fill = new SKPaint { Color = SKColors.Magenta }; // neither text color nor a mix of them
            canvas.DrawRect(cell.Bounds, fill);
        };
        using var surface = new SkUiTestSurface(calendar, Width, 420);
        surface.Frame(0);
        Assert.False(selected.IsEmpty);
        var colors = new HashSet<SKColor>();
        for (var x = (int)selected.Left + 1; x < selected.Right - 1; x++)
            for (var y = (int)selected.Top + 1; y < selected.Bottom - 1; y++)
                colors.Add(surface.Bitmap.GetPixel(x, y));
        var onFill = isDark ? new SKColor(0x1C, 0x1C, 0x1E) : SKColors.White;
        if (isPaleTint)
            Assert.DoesNotContain(onFill, colors); // the text color reads on the page behind the tint
        else
            Assert.Contains(onFill, colors);
    }

    [Fact]
    public void Material3SizesTheGridAsItsDatePicker()
    {
        Use(new AndroidMaterial3SkUiLook());
        var calendar = Calendar();
        Assert.Equal(56 + 40 + 6 * 48, ((IView)calendar).Measure(Width, double.PositiveInfinity).Height, 3);
        var (cell, _, _) = DrawTenth(calendar, painter => calendar.DayPainter = painter, out var surface, height: 56 + 40 + 6 * 48);
        using var surfaceScope = surface;
        Assert.Equal(SkUiCalendarTodayStyle.Ring, cell.TodayStyle);
        Assert.Equal(Accent, cell.SelectionColor);
    }

    [Fact]
    public void ASwipeFrameOnAPlatformLookAllocatesNothing()
    {
        Use(new IosSkUiLook());
        var calendar = Calendar();
        using var surface = new SkUiTestSurface(calendar, Width, 420);
        surface.Frame(0);
        var engine = calendar.Engine;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, Width, 420));
        engine.BeginDrag();
        for (var i = 0; i < 30; i++)
        {
            engine.Drag(-60 + i % 12 * 10, Width, 420);
            engine.Draw(canvas, Width, 420);
        }
        var fewest = long.MaxValue;
        for (var batch = 0; batch < 3 && fewest > 0; batch++)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++)
            {
                engine.Drag(-60 + i % 12 * 10, Width, 420);
                engine.Draw(canvas, Width, 420);
            }
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - allocated);
        }
        engine.CancelDrag();
        recorder.EndRecording().Dispose();
        Assert.Equal(0, fewest);
    }
}
