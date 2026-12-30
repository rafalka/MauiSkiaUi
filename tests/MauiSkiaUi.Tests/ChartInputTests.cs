using System.ComponentModel;
using System.Globalization;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Point selection, the tooltip, keyboard, screen readers and animated changes of <see cref="SkUiChart"/> and <see cref="SkUiCoreChart"/>.</summary>
[Collection(GlobalStateCollection.Name)] // reduced motion is app-wide
public sealed class ChartInputTests : IDisposable
{
    private const int Width = 360;
    private const int Height = 220;
    private const double HeightTolerance = 0.02; // of the plot: a few pixels, for corners and edges
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr"];
    private static readonly SkUiChartStyle Style = SkUiChartStyle.Default with { FontFamily = SkUiTestHelpers.BundledFontFamily };

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly bool? _reduceMotion = SkUiMotion.ReduceMotion;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private readonly ManualGestureClock _clock = new();
    private long _pointer;

    public ChartInputTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        SkUiMotion.ReduceMotion = false;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        SkUiMotion.ReduceMotion = _reduceMotion;
        _clock.Dispose();
        _dispatcher.Dispose();
        _font.Dispose();
    }

    private static SkUiChartSeries Series(string? name, params double[] values) => new SkUiChartSeries().SetName(name).SetItemsSource(values);

    private static SkUiChart Chart(params SkUiChartSeries[] series)
    {
        var chart = new SkUiChart { ChartStyle = Style };
        foreach (var item in series)
            chart.AddSeries(item);
        return chart;
    }

    private static SkUiChart MonthChart(SkUiChartSeriesKind kind = SkUiChartSeriesKind.Line)
    {
        var chart = Chart(Series("North", 12, 18, 7, -4), Series("South", 3, 5, 9, 2));
        chart.XAxis.Kind = SkUiChartAxisKind.Category;
        foreach (var series in chart.Series)
            series.SetKind(kind).SetXText(item => Months[Array.IndexOf((double[])series.ItemsSource!, (double)item)]);
        return chart;
    }

    /// <summary>The chart as a view, or as a Core chart in a host.</summary>
    private static (SkUiView View, SkUiCoreChart Chart) MonthChart(bool isCore)
    {
        var view = MonthChart();
        if (!isCore)
            return (view, view.CoreChart);
        var chart = new SkUiCoreChart().SetChartStyle(Style).SetXAxis(new SkUiChartAxis().SetKind(SkUiChartAxisKind.Category));
        foreach (var series in view.Series.ToArray())
        {
            view.Series.Remove(series);
            chart.AddSeries(series);
        }
        var host = new SkUiCoreHost();
        host.SetContent(chart);
        return (host, chart);
    }

    /// <summary>Where a point is on the chart, as drawn.</summary>
    private static Point At(SkUiCoreChart chart, int series, int index, bool isMirrored = false)
    {
        var box = chart.Area.Places!.Box(new SkUiChartPlace(series, index));
        var x = chart.Area.Plot.X + box.MidX;
        var frame = chart.Area.Frame;
        return new Point(frame.X + (isMirrored ? frame.Width - x : x), frame.Y + chart.Area.Plot.Y + box.MidY);
    }

    private void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(id)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(id + 0.02)));
    }

    private void Drag(SkUiView root, Point from, Size by)
    {
        const int steps = 10;
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromSeconds(id)));
        for (var step = 1; step <= steps; step++)
            root.Touch(new(id, SkUiTouchAction.Moved, from + by * ((double)step / steps), TimeSpan.FromSeconds(id + step * 0.02)));
        root.Touch(new(id, SkUiTouchAction.Released, from + by, TimeSpan.FromSeconds(id + 0.5)));
    }

    /// <summary>A touch that rests, then moves.</summary>
    private void HoldAndDrag(SkUiView root, Point from, Size by)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromSeconds(id)));
        _clock.Advance(SkUiGestureSettings.LongPressDuration);
        root.Touch(new(id, SkUiTouchAction.Moved, from + by, TimeSpan.FromSeconds(id + 0.6)));
        root.Touch(new(id, SkUiTouchAction.Released, from + by, TimeSpan.FromSeconds(id + 0.7)));
    }

    private static SkUiSemanticsNode Semantics(SkUiView root) => Assert.Single(SkUiSemanticsTree.Build(root).Flatten());

    private static bool Perform(SkUiView root, SkUiSemanticsActions action) => new SkUiSemanticsOwner(root).Perform(Semantics(root).Id, action);

    // ---- Selection

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATapSelectsThePointItMeans(bool isMirrored)
    {
        var chart = MonthChart();
        chart.FlowDirection = isMirrored ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var chosen = new List<SkUiChartPoint>();
        chart.PointSelected += (_, args) => chosen.Add(args.Point);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();

        Tap(surface.Root, At(chart.CoreChart, 0, 1, isMirrored));
        Assert.Equal(new SkUiChartPoint(chart.Series[0], 1), chart.SelectedPoint);
        Assert.Equal(18.0, chart.SelectedPoint!.GetItem());
        Tap(surface.Root, At(chart.CoreChart, 1, 3, isMirrored));
        Assert.Equal(new SkUiChartPoint(chart.Series[1], 3), chart.SelectedPoint);
        Assert.Equal([new(chart.Series[0], 1), new(chart.Series[1], 3)], chosen);

        Tap(surface.Root, At(chart.CoreChart, 1, 3, isMirrored)); // again: cleared, and no point was chosen
        Assert.Null(chart.SelectedPoint);
        Assert.Equal(2, chosen.Count);
    }

    [Fact]
    public void BarsAreMeantByTheirWholeArea()
    {
        var chart = MonthChart(SkUiChartSeriesKind.StackedBar);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        var lower = chart.CoreChart.Area.Places!.Box(new SkUiChartPlace(0, 1));
        var upper = chart.CoreChart.Area.Places!.Box(new SkUiChartPlace(1, 1));
        Assert.True(lower.Height > upper.Height && Math.Abs(lower.Top - upper.Bottom) < 0.01);

        var plot = ChartTests.PlotOnChart(chart.CoreChart);
        Tap(surface.Root, new Point(plot.X + lower.MidX, plot.Y + lower.Top + 2)); // nearer to the middle of the bar on it
        Assert.Equal(new SkUiChartPoint(chart.Series[0], 1), chart.SelectedPoint);
        Tap(surface.Root, new Point(plot.X + upper.MidX, plot.Y + upper.Bottom - 2));
        Assert.Equal(new SkUiChartPoint(chart.Series[1], 1), chart.SelectedPoint);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        public SkUiChartPoint? Point { get; set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Point))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [Theory]
    [InlineData(BindingMode.TwoWay)]
    [InlineData(BindingMode.OneWay)]
    public void ASelectionKeepsTheBinding(BindingMode mode)
    {
        var chart = MonthChart();
        var model = new Model();
        chart.SetBinding(SkUiChart.SelectedPointProperty, new Binding(nameof(Model.Point), mode, source: model));
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();

        Tap(surface.Root, At(chart.CoreChart, 0, 1));
        Assert.Equal(1, chart.SelectedPoint!.Index);
        Assert.Equal(mode == BindingMode.TwoWay ? chart.SelectedPoint : null, model.Point);

        model.Point = new SkUiChartPoint(chart.Series[1], 2);
        Assert.Equal(model.Point, chart.SelectedPoint);
        Assert.Equal(model.Point, chart.CoreChart.SelectedPoint);
        model.Point = null;
        Assert.Null(chart.CoreChart.SelectedPoint);
    }

    [Fact]
    public void AHoldSelectsAndMovesTheChoiceAndADragScrolls()
    {
        var chart = MonthChart();
        chart.HeightRequest = Height;
        var scroll = new SkUiScrollView { Content = new SkUiVerticalStackLayout { chart, new SkUiBox { HeightRequest = 1000 } } };
        using var surface = new SkUiTestSurface(scroll, Width, Height);
        surface.Frame();
        var first = At(chart.CoreChart, 0, 0);

        Drag(scroll, first, new Size(0, -100));
        surface.Frame();
        Assert.True(scroll.ScrollY > 50, $"{scroll.ScrollY}");
        Assert.Null(chart.SelectedPoint);

        _ = scroll.ScrollToAsync(0, 0, false);
        surface.Frame();
        var third = new Size(At(chart.CoreChart, 0, 2).X - first.X, 0);
        Drag(scroll, first, third); // along the axis too, a drag is for what is around the chart
        surface.Frame();
        Assert.Null(chart.SelectedPoint);

        HoldAndDrag(scroll, first, third + new Size(0, -60));
        surface.Frame();
        Assert.Equal(0, scroll.ScrollY); // held, it is the chart's
        Assert.Equal(2, chart.SelectedPoint!.Index);
        Drag(scroll, first, new Size(0, -100)); // the next one is not
        surface.Frame();
        Assert.True(scroll.ScrollY > 50, $"{scroll.ScrollY}");
        Assert.Equal(2, chart.SelectedPoint!.Index);
    }

    [Fact]
    public void AHoldAloneSelectsAndTheReleaseKeepsTheChoice()
    {
        var chart = MonthChart();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        for (var pass = 0; pass < 2; pass++) // on the chosen point as well: only a tap clears it
        {
            HoldAndDrag(surface.Root, At(chart.CoreChart, 0, 1), Size.Zero);
            Assert.Equal(1, chart.SelectedPoint!.Index);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASwipeOverAChartTurnsTheCarouselsPage(bool isTooltipEnabled)
    {
        var charts = new List<SkUiChart>();
        var carousel = new SkUiCarouselView
        {
            Loop = false, ItemsSource = new[] { 1, 2, 3 },
            ItemTemplate = new DataTemplate(() =>
            {
                var chart = MonthChart();
                chart.IsTooltipEnabled = isTooltipEnabled;
                charts.Add(chart);
                return chart;
            })
        };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, Width, Height);
        surface.Frame();
        surface.Frame();
        Drag(surface.Root, new Point(300, 100), new Size(-250, 0));
        for (var time = 600; time < 2600; time += 16)
            surface.Frame(time);
        Assert.Equal(1, carousel.Position);
        Assert.All(charts, chart => Assert.Null(chart.SelectedPoint));
    }

    [Fact]
    public void TheSelectionLeavesWithItsSeries()
    {
        var chart = MonthChart();
        chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], 1);
        chart.Series.RemoveAt(1);
        Assert.NotNull(chart.SelectedPoint);
        chart.Series.RemoveAt(0);
        Assert.Null(chart.SelectedPoint);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiChartPoint(new SkUiChartSeries(), -1));
        Assert.Throws<ArgumentNullException>(() => new SkUiChartPoint(null!, 0));
    }

    // ---- The tooltip

    [Theory]
    [InlineData(SkUiChartSeriesKind.Line)]
    [InlineData(SkUiChartSeriesKind.Bar)]
    public void TheTooltipTellsAllValuesAtThePoint(SkUiChartSeriesKind kind)
    {
        var chart = MonthChart(kind);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        var tooltip = chart.CoreChart.Area.Tooltip;
        Assert.False(tooltip.IsVisible);

        for (var index = 0; index < Months.Length; index++)
        {
            chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], index);
            surface.Frame();
            Assert.True(tooltip.IsVisible);
            Assert.Equal([Months[index], $"North {((double[])chart.Series[0].ItemsSource!)[index]}", $"South {((double[])chart.Series[1].ItemsSource!)[index]}"], tooltip.Texts);
            Assert.True(new Rect(0, 0, Width, Height).Contains(tooltip.Frame), $"{tooltip.Frame}");
            Assert.False(tooltip.Frame.Contains(At(chart.CoreChart, 0, index)));
        }

        chart.IsTooltipEnabled = false;
        surface.Frame();
        Assert.False(tooltip.IsVisible);
        Assert.True(chart.CoreChart.Area.Selection.IsVisible); // the choice still shows

        chart.IsTooltipEnabled = true;
        chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], 40); // not there (yet)
        surface.Frame();
        Assert.False(tooltip.IsVisible);
        Assert.Equal(40, chart.SelectedPoint!.Index);
    }

    [Fact]
    public void NumbersInTheTooltipKeepTheirSignInFront()
    {
        var chart = Chart(Series("North", 12, -4));
        chart.FlowDirection = FlowDirection.RightToLeft;
        chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], 1);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        var labels = chart.CoreChart.Area.Tooltip.Children.OfType<SkUiCoreLabel>().ToDictionary(label => label.Text!, label => label.TextDirection);
        Assert.Equal((SkUiTextDirection.LeftToRight, SkUiTextDirection.LeftToRight, SkUiTextDirection.Auto), (labels["-4"], labels["1"], labels["North"]));
    }

    [Fact]
    public void AMouseOverTheChartShowsTheTooltipWithoutSelecting()
    {
        var chart = MonthChart();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        var tooltip = chart.CoreChart.Area.Tooltip;
        var layouts = chart.CoreChart.Area.LayoutCount;

        surface.Root.Touch(new(0, SkUiTouchAction.HoverMoved, At(chart.CoreChart, 0, 2)));
        surface.Frame();
        Assert.True(tooltip.IsVisible);
        Assert.Equal("Mar", tooltip.Texts[0]);
        Assert.Null(chart.SelectedPoint);

        surface.Root.Touch(new(0, SkUiTouchAction.HoverExited, Point.Zero));
        surface.Frame();
        Assert.False(tooltip.IsVisible);
        Assert.Equal(layouts, chart.CoreChart.Area.LayoutCount); // the axes stay as they are
    }

    [Fact]
    public void ANewChoiceShowsWhileAMouseRestsOnTheChart()
    {
        var chart = MonthChart();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        var tooltip = chart.CoreChart.Area.Tooltip;
        void Hover(int index)
        {
            surface.Root.Touch(new(0, SkUiTouchAction.HoverMoved, At(chart.CoreChart, 0, index)));
            surface.Frame();
            Assert.Equal(Months[index], tooltip.Texts[0]);
        }

        Hover(0);
        HoldAndDrag(surface.Root, At(chart.CoreChart, 0, 0), new Size(At(chart.CoreChart, 0, 2).X - At(chart.CoreChart, 0, 0).X, 0)); // no hover moves while a button is down
        surface.Frame();
        Assert.Equal("Mar", tooltip.Texts[0]);

        Hover(0);
        Assert.True(Perform(surface.Root, SkUiSemanticsActions.Increment));
        surface.Frame();
        Assert.Equal("Apr", tooltip.Texts[0]);

        Hover(0);
        Assert.True(Perform(surface.Root, SkUiSemanticsActions.Increment)); // the end: chosen already, but not what the tooltip was about
        surface.Frame();
        Assert.Equal("Apr", tooltip.Texts[0]);

        chart.SelectedPoint = new SkUiChartPoint(chart.Series[1], 3);
        Hover(0);
        chart.Series.RemoveAt(1); // and the choice with it: the mouse is still where it was
        surface.Frame();
        Assert.Null(chart.SelectedPoint);
        Assert.True(tooltip.IsVisible);

        Tap(surface.Root, At(chart.CoreChart, 0, 1));
        Hover(1);
        Tap(surface.Root, At(chart.CoreChart, 0, 1)); // the user clears it: nothing shows
        surface.Frame();
        Assert.Null(chart.SelectedPoint);
        Assert.False(tooltip.IsVisible);

        chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], 3);
        Hover(0);
        chart.IsTooltipEnabled = false;
        surface.Frame();
        Assert.True(chart.CoreChart.Area.Selection.IsVisible);
    }

    [Fact]
    public void ATooltipSettles()
    {
        var chart = MonthChart();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        chart.SelectedPoint = new SkUiChartPoint(chart.Series[0], 1);
        surface.Frame();
        surface.Frame();
        var recorded = surface.RecordedPictures;
        surface.Renderer.RequestFrame();
        surface.Frame();
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.False(surface.NeedsFrame);
    }

    // ---- Keyboard and screen readers

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeysStepThroughThePoints(bool isCore)
    {
        var (child, chart) = MonthChart(isCore);
        var root = new SkUiVerticalStackLayout { child };
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        var chosen = new List<int>();
        chart.PointSelected += (_, args) => chosen.Add(args.Point.Index);
        var focus = root.FocusManager;

        Assert.True(focus.KeyDown(SkUiKey.Tab));
        foreach (var key in new[] { SkUiKey.Right, SkUiKey.Right, SkUiKey.End, SkUiKey.Right, SkUiKey.Left, SkUiKey.Home, SkUiKey.Left })
            Assert.True(focus.KeyDown(key), $"{key}");
        Assert.Equal([0, 1, 3, 2, 0], chosen); // at the ends nothing changes, and the key goes no further
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Null(chart.SelectedPoint);
        Assert.True(focus.KeyDown(SkUiKey.Enter));
        Assert.Equal(new SkUiChartPoint(chart.Series[0], 0), chart.SelectedPoint);
        Assert.True(focus.KeyDown(SkUiKey.Tab) is false || !ReferenceEquals(focus.Focused, child)); // one stop
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheChartIsOneElementThatStepsThroughItsPoints(bool isCore)
    {
        var (view, chart) = MonthChart(isCore);
        chart.ShowsLegend = true;
        chart.YAxis.Title = "Sales";
        var root = new SkUiContentView { Content = view };
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();

        var node = Semantics(root);
        Assert.Equal((SkUiSemanticsRole.Slider, "Sales: North, South", "Jan – Apr"), (node.Role, node.Label, node.Value));
        Assert.Equal(new SkUiSemanticsRange(0, 3, 0), node.Range);

        Assert.True(Perform(root, SkUiSemanticsActions.Increment));
        Assert.Equal("Jan: North 12, South 3", Semantics(root).Value);
        Assert.True(Perform(root, SkUiSemanticsActions.Increment));
        node = Semantics(root);
        Assert.Equal("Feb: North 18, South 5", node.Value);
        Assert.Equal(new SkUiSemanticsRange(0, 3, 1), node.Range);

        if (isCore)
            chart.SetSemanticDescription("Sales of the year");
        else
            SemanticProperties.SetDescription(view, "Sales of the year");
        Assert.Equal("Sales of the year", Semantics(root).Label);

        chart.Series.Clear();
        surface.Frame();
        node = Semantics(root);
        Assert.Equal((SkUiSemanticsRole.Image, null), (node.Role, node.Range));
    }

    [Fact]
    public void ATapHandlerOfTheAppStillRuns()
    {
        var chart = MonthChart();
        var taps = 0;
        chart.Tapped += (_, _) => taps++;
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        Tap(surface.Root, At(chart.CoreChart, 0, 1));
        Assert.True(Perform(surface.Root, SkUiSemanticsActions.Activate));
        Assert.Equal(2, taps);
    }

    // ---- Animated changes

    private static (SkUiTestSurface Surface, SkUiChart Chart, double[] Values) Animated(int milliseconds = 200, params double[] values)
    {
        var chart = Chart(new SkUiChartSeries { ItemsSource = values, Kind = SkUiChartSeriesKind.Bar, Color = Colors.Red });
        chart.ChartStyle = Style with { TransitionDuration = TimeSpan.FromMilliseconds(milliseconds) };
        (chart.YAxis.Minimum, chart.YAxis.Maximum) = (0, 10);
        var surface = new SkUiTestSurface(new SkUiContentView { Content = chart }, Width, Height);
        surface.Frame();
        return (surface, chart, values);
    }

    /// <summary>The height of the first bar as a part of the plot's.</summary>
    private static double BarHeight(SkUiTestSurface surface, SkUiChart chart, double milliseconds, int index = 0)
    {
        surface.Root.AnimationClock.Tick(TimeSpan.FromMilliseconds(milliseconds));
        surface.Frame(milliseconds);
        var plot = ChartTests.PlotOnChart(chart.CoreChart);
        var x = (int)(plot.X + chart.CoreChart.Area.Places!.Box(new SkUiChartPlace(0, index)).MidX);
        return Enumerable.Range(0, Height).Count(y => surface.Bitmap.GetPixel(x, y) == SKColors.Red) / plot.Height;
    }

    [Fact]
    public void NewValuesAreReachedStepByStep()
    {
        var (surface, chart, values) = Animated(200, 2, 5);
        using var owned = surface;
        Assert.Equal(0.2, BarHeight(surface, chart, 0), HeightTolerance); // the first values are there at once

        values[0] = 10;
        chart.Series[0].RefreshData();
        Assert.Equal(0.2, BarHeight(surface, chart, 0), HeightTolerance);
        Assert.InRange(BarHeight(surface, chart, 60), 0.4, 0.9);

        values[0] = 0.5; // on the way: from where it is
        chart.Series[0].RefreshData();
        Assert.InRange(BarHeight(surface, chart, 60), 0.4, 0.9);
        Assert.Equal(0.05, BarHeight(surface, chart, 300), HeightTolerance);
        Assert.False(surface.Root.AnimationClock.IsRunning);
    }

    [Fact]
    public void AStoppedClockLeavesNoChartHalfway()
    {
        var (surface, chart, values) = Animated(200, 2, 5);
        using var owned = surface;
        values[0] = 10;
        chart.Series[0].RefreshData();
        BarHeight(surface, chart, 60);
        surface.Root.AnimationClock.StopAll(); // as when the surface goes away
        using var other = surface.Root.AnimationClock.Start(_ => { }, TimeSpan.FromSeconds(1), repeat: true); // and is back with something else moving
        Assert.Equal(1, BarHeight(surface, chart, 70), HeightTolerance);
    }

    [Fact]
    public void ANewSizeMovesNothing()
    {
        var chart = Chart(Series(null, 12, 18, 7, 4));
        var root = new SkUiContentView { Content = chart };
        using var surface = new SkUiTestSurface(root, Width, 400);
        surface.Frame();
        var axis = chart.CoreChart.Area.Places!.Box(new SkUiChartPlace(0, 3)).Top / chart.CoreChart.Area.Plot.Height;
        SkUiTestHelpers.Arrange(root, Width, 100);
        surface.Frame();
        Assert.NotEqual(axis, chart.CoreChart.Area.Places!.Box(new SkUiChartPlace(0, 3)).Top / chart.CoreChart.Area.Plot.Height, 2); // fewer ticks: another axis
        Assert.False(root.AnimationClock.IsRunning);
    }

    [Theory]
    [InlineData(true, 200)]
    [InlineData(false, 0)]
    public void WithoutMotionNewValuesAreThereAtOnce(bool isReduced, int milliseconds)
    {
        SkUiMotion.ReduceMotion = isReduced;
        var (surface, chart, values) = Animated(milliseconds, 2, 5);
        using var owned = surface;
        values[0] = 10;
        chart.Series[0].RefreshData();
        Assert.Equal(1, BarHeight(surface, chart, 0), HeightTolerance);
        Assert.False(surface.Root.AnimationClock.IsRunning);
    }

    [Fact]
    public void ACoreChartDrawnByItselfDoesNotWaitForAClock()
    {
        double[] values = [2, 5];
        var chart = new SkUiCoreChart().SetChartStyle(Style).AddSeries(Series(null, values));
        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        for (var pass = 0; pass < 2; pass++)
        {
            chart.Measure(Width, Height);
            chart.Arrange(new Rect(0, 0, Width, Height));
            chart.Paint(canvas);
            values[0] = 9;
            chart.Series[0].RefreshData();
        }
        Assert.Equal(2, chart.Entries[0].Node.PaintCount);
        Assert.False(chart.Entries[0].Node.AnimationClock.IsRunning);
    }

    [Fact]
    public void PointsMoveFromWhereTheyWereOnThePlot()
    {
        static SkUiChartScale Scale(double from, double to) => SkUiChartScale.Numeric(default(SkUiChartRange).Include(from).Include(to), from, to, 5, null, CultureInfo.InvariantCulture);
        var transition = SkUiChartTransition.Create(new([0, 1], [0, 10], null), Scale(0, 1), Scale(0, 10), new([1, 2, 3], [20, double.NaN, 40], [new(0, 20), SkUiChartSpan.None, new(0, 40)]), Scale(1, 3), Scale(0, 40));

        var start = transition.At(0);
        Assert.Equal([3, 5, 7], start.Xs); // x = 1 was at the end of the axis; the others beyond it
        Assert.Equal(40, start.Ys[0]); // 10 was at the top
        Assert.True(double.IsNaN(start.Ys[1]) && start.Spans![1].IsEmpty);
        Assert.Equal((0, 0), (start.Spans![2].From, start.Spans[2].To)); // a new bar grows from the baseline
        Assert.Equal(30, transition.At(0.5).Ys[0]);
        Assert.Equal([20, double.NaN, 40], transition.At(1).Ys);
    }
}
