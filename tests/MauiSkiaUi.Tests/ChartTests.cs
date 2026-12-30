using System.Collections.ObjectModel;
using System.Globalization;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The chart on both layers: what it reads, lays out, draws and draws again.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class ChartTests : IDisposable
{
    private const int Width = 360;
    private const int Height = 220;

    private static readonly Sale[] Sales =
    [
        new("Jan", 12, new DateTime(2026, 1, 1)), new("Feb", 18, new DateTime(2026, 2, 1)), new("Mar", 7, new DateTime(2026, 3, 1)),
        new("Apr", -4, new DateTime(2026, 4, 1))
    ];

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();

    public ChartTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
    }

    public sealed record Sale(string Month, double Amount, DateTime Day);

    private sealed class SalesModel
    {
        public ObservableCollection<Sale> Items { get; } = new(Sales);
        public string Title { get; } = "Months";
    }

    private static SkUiChartStyle Style { get; } = SkUiChartStyle.Default with { FontFamily = SkUiTestHelpers.BundledFontFamily };

    private static SkUiCoreChart Chart(params SkUiChartSeries[] series) => Chart(new SkUiChartAxis(), series);

    private static SkUiCoreChart Chart(SkUiChartAxis xAxis, params SkUiChartSeries[] series)
    {
        var chart = new SkUiCoreChart().SetChartStyle(Style).SetXAxis(xAxis);
        chart.SetColorScheme(new LightSkUiColorScheme());
        foreach (var item in series)
            chart.AddSeries(item);
        return chart;
    }

    private static SkUiChartSeries Series(params double[] values) => new SkUiChartSeries().SetItemsSource(values);

    private static SkUiChartSeries SalesSeries(SkUiChartSeriesKind kind) =>
        new SkUiChartSeries().SetKind(kind).SetItemsSource(Sales).SetXText(item => ((Sale)item).Month).SetXValue(item => ((Sale)item).Day.Ticks).SetYValue(item => ((Sale)item).Amount);

    private static SkUiChartAxis Axis(SkUiChartAxisKind kind) => new SkUiChartAxis().SetKind(kind);

    private static void Arrange(SkUiCoreNode chart, double width = Width, double height = Height)
    {
        chart.Measure(width, height);
        chart.Arrange(new Rect(0, 0, width, height));
    }

    private static SKBitmap Draw(SkUiCoreNode chart)
    {
        Arrange(chart);
        return Draw(chart.Paint);
    }

    private static SKBitmap Draw(Action<SKCanvas> paint)
    {
        var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        paint(canvas);
        return bitmap;
    }

    /// <summary>The plot as drawn: the chart keeps some space around its content.</summary>
    internal static Rect PlotOnChart(SkUiCoreChart chart) => chart.Area.Plot.Offset(chart.Area.Frame.X, chart.Area.Frame.Y);

    private static SkUiCoreLabel[] VisibleLabels(SkUiCoreChart chart) => [.. chart.Area.Children.OfType<SkUiCoreLabel>().Where(label => label.IsVisible && !string.IsNullOrEmpty(label.Text))];

    private static string[] XLabels(SkUiCoreChart chart) =>
        [.. VisibleLabels(chart).Where(label => label.Frame.Top > chart.Area.Plot.Bottom).OrderBy(label => label.Frame.X).Select(label => label.Text!)];

    private static int Count(SKBitmap bitmap, Color color)
    {
        var wanted = new SKColor((byte)Math.Round(color.Red * 255), (byte)Math.Round(color.Green * 255), (byte)Math.Round(color.Blue * 255));
        return bitmap.Pixels.Count(pixel => pixel == wanted);
    }

    // ---- What it reads

    [Fact]
    public void ValuesComeFromFunctionsBindingsOrTheItemsThemselves()
    {
        var byFunction = SalesSeries(SkUiChartSeriesKind.Line).Read(readsNames: true);
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var (x, y) = (new Binding(nameof(Sale.Day)), new Binding(nameof(Sale.Amount)));
        var byBinding = new SkUiChartSeries().SetItemsSource(Sales).SetXBinding(x).SetYBinding(y).Read(readsNames: false);
        var again = new SkUiChartSeries().SetItemsSource(Sales).SetXBinding(x).SetYBinding(y).Read(readsNames: false); // the same bindings
        var names = new SkUiChartSeries().SetItemsSource(Sales).SetXBinding(new Binding(nameof(Sale.Month))).SetYBinding(y).Read(readsNames: true);

        Assert.Equal(Sales.Select(sale => (double)sale.Day.Ticks), byFunction.Xs);
        Assert.Equal([12, 18, 7, -4], byFunction.Ys);
        Assert.Equal(["Jan", "Feb", "Mar", "Apr"], byFunction.Names!);
        Assert.Equal(byFunction.Xs, byBinding.Xs);
        Assert.Equal(byFunction.Ys, byBinding.Ys);
        Assert.Equal(byFunction.Xs, again.Xs);
        Assert.Equal(byFunction.Names, names.Names);

        var plain = new SkUiChartSeries().SetItemsSource(new object?[] { 1, 2.5m, null, "4", "x", true }).Read(readsNames: true);
        Assert.Equal([0, 1, 2, 3, 4, 5], plain.Xs);
        Assert.Equal([1, 2.5, double.NaN, 4, double.NaN, double.NaN], plain.Ys);
        Assert.Equal(["1", "2", "3", "4", "5", "6"], plain.Names!);
    }

    [Fact]
    public void ABindingThatFailsIsReleased()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var fails = true;
        var binding = new Binding(nameof(Sale.Amount), converter: new Converter(value => fails ? throw new InvalidOperationException("no") : value));
        var series = new SkUiChartSeries().SetItemsSource(Sales).SetYBinding(binding);

        Assert.ThrowsAny<Exception>(() => series.Read(readsNames: false));
        fails = false;
        Assert.Equal([12, 18, 7, -4], series.Read(readsNames: false).Ys);
    }

    private sealed class Converter(Func<object?, object?> convert) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => convert(value);
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    [Fact]
    public void AChartFollowsItsCollectionsAndRefreshData()
    {
        var items = new ObservableCollection<double> { 1, 2, 3 };
        var values = new double[] { 1, 2 };
        var chart = Chart(new SkUiChartSeries().SetItemsSource(items), new SkUiChartSeries().SetItemsSource(values));
        Arrange(chart);
        Assert.Equal(["0.0", "0.5", "1.0", "1.5", "2.0"], XLabels(chart));

        items.Add(4);
        Arrange(chart);
        Assert.Equal("3.0", XLabels(chart)[^1]);

        values[1] = 900;
        chart.Series[1].RefreshData();
        Arrange(chart);
        Assert.Contains(VisibleLabels(chart), label => label.Text == "1,000");
    }

    [Fact]
    public void CategoriesOfAllSeriesAreInTheOrderTheyAppear()
    {
        SkUiChartSeries Named(params string[] names) => new SkUiChartSeries().SetKind(SkUiChartSeriesKind.Bar).SetItemsSource(names).SetXText(item => (string)item).SetYValue(_ => 1);
        var chart = Chart(Axis(SkUiChartAxisKind.Category), Named("b", "a"), Named("a", "c", "a"));
        Arrange(chart);

        Assert.Equal(["b", "a", "c"], XLabels(chart));
        Assert.Equal([1d, 2, 1], SkUiChartModel.Create([.. chart.Series], chart.XAxis, chart.YAxis, null).Items[1].Xs);
    }

    // ---- How it is laid out

    [Fact]
    public void AnXAxisOfNumbersEndsAtTheData()
    {
        var chart = Chart(Series([.. Enumerable.Range(0, 12).Select(value => (double)value)]));
        var scale = SkUiChartModel.Create([.. chart.Series], chart.XAxis, chart.YAxis, null).CreateXScale(6, CultureInfo.InvariantCulture);
        Assert.Equal((0, 11), (scale.Minimum, scale.Maximum));

        var single = SkUiChartModel.Create([Series(5)], chart.XAxis, chart.YAxis, null).CreateXScale(6, CultureInfo.InvariantCulture);
        Assert.True(single.Minimum < 0 && single.Maximum > 0);
    }

    [Theory]
    [InlineData(SkUiChartAxisKind.DateTime)]
    [InlineData(SkUiChartAxisKind.Numeric)]
    public void TheFirstAndLastBarAreWhole(SkUiChartAxisKind kind)
    {
        var chart = Chart(Axis(kind), SalesSeries(SkUiChartSeriesKind.Bar));
        using var bitmap = Draw(chart);
        var plot = PlotOnChart(chart);
        var color = new SKColor(0x25, 0x7D, 0xE0);
        var y = (int)(plot.Top + plot.Height * 0.62); // in the first bar, over zero
        var columns = Enumerable.Range(0, Width).Where(x => bitmap.GetPixel(x, y) == color).ToArray();

        Assert.NotEmpty(columns);
        Assert.True(columns[0] > plot.Left + 1, $"{columns[0]} at {plot.Left}");
        Assert.InRange(columns.Count(x => x < columns[0] + 40), 21, 24); // MaximumBarWidth
    }

    public static TheoryData<SkUiChartAxisKind, double, double> Sizes()
    {
        var data = new TheoryData<SkUiChartAxisKind, double, double>();
        foreach (var kind in Enum.GetValues<SkUiChartAxisKind>())
            foreach (var width in new[] { 120d, 200, 361.5, 900 })
                foreach (var fontSize in new[] { 9d, 12, 30 })
                    data.Add(kind, width, fontSize);
        return data;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void LabelsNeverOverlapAndStayInTheChart(SkUiChartAxisKind kind, double width, double fontSize)
    {
        var items = Enumerable.Range(0, 40).Select(index => new Sale("Region number " + index, index * 1234.5 - 9000, new DateTime(2025, 11, 20).AddDays(index * 9))).ToArray();
        var chart = Chart(Axis(kind).SetTitle("When"), SalesSeries(SkUiChartSeriesKind.Line).SetItemsSource(items).SetName("North"), SalesSeries(SkUiChartSeriesKind.Bar).SetItemsSource(items).SetName("South"))
            .SetShowsLegend(true).SetChartStyle(Style with { LabelFontSize = fontSize });
        chart.YAxis.SetTitle("Orders");
        const double height = 420;
        Arrange(chart, width, height);

        var frames = VisibleLabels(chart).Select(label => (label.Text, label.Frame)).ToArray();
        Assert.True(frames.Count(frame => frame.Frame.Width > 0) >= (width > 120 ? 3 : 2), string.Join(" | ", frames));
        for (var index = 0; index < frames.Length; index++)
        {
            var frame = frames[index].Frame;
            Assert.True(frame.Left >= -0.01 && frame.Right <= chart.Area.Frame.Width + 0.01 && frame.Top >= -0.01 && frame.Bottom <= chart.Area.Frame.Height + 0.01, frames[index].ToString());
            for (var other = index + 1; other < frames.Length; other++)
                Assert.False(frame.Inflate(-0.01, -0.01).IntersectsWith(frames[other].Frame), $"{frames[index]} and {frames[other]}");
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(30, 12)]
    [InlineData(5, 400)]
    [InlineData(400, 5)]
    public void AChartWithoutRoomDrawsWithoutHarm(double width, double height)
    {
        foreach (var placement in Enum.GetValues<SkUiChartLegendPlacement>())
        {
            var chart = Chart(Axis(SkUiChartAxisKind.Category).SetTitle("x"), SalesSeries(SkUiChartSeriesKind.Bar).SetName("a"), SalesSeries(SkUiChartSeriesKind.Area).SetName("b"))
                .SetShowsLegend(true).SetLegendPlacement(placement);
            chart.YAxis.SetTitle("y");
            Arrange(chart, width, height);
            using var _ = Draw(chart.Paint);
            Assert.True(chart.Area.Plot is { Width: >= 0, Height: >= 0 }, chart.Area.Plot.ToString());
        }
    }

    [Fact]
    public void AChartWithoutAHeightHasOneOfItsOwn()
    {
        Assert.Equal(new Size(Width, 200), Chart().Measure(Width, double.PositiveInfinity));
        Assert.Equal(new Size(300, 100), Chart().Measure(double.PositiveInfinity, 100));
        var chart = Chart();
        chart.SetPadding(new Thickness(20)); // is part of it
        Assert.Equal(new Size(300, 200), chart.Measure(double.PositiveInfinity, double.PositiveInfinity));
    }

    public static TheoryData<SkUiChartLegendPlacement, bool, bool> Rings()
    {
        var data = new TheoryData<SkUiChartLegendPlacement, bool, bool>();
        foreach (var placement in Enum.GetValues<SkUiChartLegendPlacement>())
            foreach (var isMirrored in new[] { false, true })
                foreach (var isCore in new[] { false, true })
                    data.Add(placement, isMirrored, isCore);
        return data;
    }

    [Theory]
    [MemberData(nameof(Rings))]
    public void TheFocusRingCoversNothingOfTheChart(SkUiChartLegendPlacement placement, bool isMirrored, bool isCore)
    {
        // The default look's ring is two lines, the Mac's one.
        var ring = (int)Math.Ceiling(Math.Max(new DefaultSkUiLook().FocusRingThickness + 1, new MacSkUiLook().FocusRingThickness));
        var line = new SkUiChartReferenceLine().SetPosition(6).SetText("A goal");
        var chart = Chart(Axis(SkUiChartAxisKind.Category).SetTitle("Month"), SalesSeries(SkUiChartSeriesKind.Bar).SetName("North"), SalesSeries(SkUiChartSeriesKind.Line).SetName("South"))
            .SetShowsLegend(true).SetLegendPlacement(placement);
        chart.YAxis.SetTitle("Orders");
        chart.YAxis.Lines.Add(line);
        SkUiView view = new SkUiCoreHost().SetContent(chart);
        if (!isCore)
        {
            var wrapper = new SkUiChart { ShowsLegend = true, LegendPlacement = placement, ChartStyle = Style, ColorScheme = new LightSkUiColorScheme(), XAxis = chart.XAxis };
            foreach (var series in chart.Series.ToArray())
            {
                chart.Series.Remove(series);
                wrapper.AddSeries(series);
            }
            chart.YAxis.Lines.Remove(line);
            wrapper.YAxis.SetTitle("Orders").Lines.Add(line);
            view = wrapper;
        }
        view.FlowDirection = isMirrored ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = view }, Width, Height);
        var bitmap = surface.Frame();

        var inside = new SKRectI(ring, ring, Width - ring, Height - ring);
        var background = bitmap.GetPixel(0, 0);
        var covered = Enumerable.Range(0, Width * Height).Select(index => new SKPointI(index % Width, index / Width))
            .Where(at => !inside.Contains(at.X, at.Y) && bitmap.GetPixel(at.X, at.Y) != background).ToArray();
        Assert.True(covered.Length == 0, $"{covered.Length} pixels, the first at {covered.FirstOrDefault()}");
        Assert.Contains(bitmap.Pixels, pixel => pixel != background);
    }

    [Theory]
    [InlineData(SkUiChartLegendPlacement.Top)]
    [InlineData(SkUiChartLegendPlacement.Bottom)]
    [InlineData(SkUiChartLegendPlacement.Start)]
    [InlineData(SkUiChartLegendPlacement.End)]
    public void TheLegendIsBesideThePlot(SkUiChartLegendPlacement placement)
    {
        var chart = Chart(Series(1, 2).SetName("North"), Series(2, 1).SetName("South"), Series(2, 3)).SetShowsLegend(true).SetLegendPlacement(placement);
        Arrange(chart);
        var legend = chart.Area.Children.OfType<SkUiChartLegendNode>().Single();
        var plot = chart.Area.Plot;

        Assert.Equal(["North", "South"], legend.Children.OfType<SkUiCoreLabel>().Select(label => label.Text));
        Assert.True(placement switch
        {
            SkUiChartLegendPlacement.Top => legend.Frame.Bottom < plot.Top,
            SkUiChartLegendPlacement.Bottom => legend.Frame.Top > plot.Bottom,
            SkUiChartLegendPlacement.Start => legend.Frame.Right < plot.Left,
            _ => legend.Frame.Left > plot.Right
        }, $"{legend.Frame} beside {plot}");

        chart.SetShowsLegend(false);
        Arrange(chart);
        Assert.False(legend.IsVisible);
        Assert.True(chart.Area.Plot.Width * chart.Area.Plot.Height > plot.Width * plot.Height);
    }

    [Fact]
    public void AFormatThatDoesNotFitTheAxisIsIgnored()
    {
        var chart = Chart(Axis(SkUiChartAxisKind.DateTime).SetLabelFormat("%"), SalesSeries(SkUiChartSeriesKind.Line));
        chart.YAxis.SetLabelFormat("Q9");
        Arrange(chart);
        Assert.Contains("Jan", XLabels(chart)[0]);

        chart.XAxis.SetLabelFormat("yyyy-MM");
        chart.YAxis.SetLabelFormat("0 kg");
        Arrange(chart);
        Assert.Equal("2026-01", XLabels(chart)[0]);
        Assert.Contains(VisibleLabels(chart), label => label.Text == "20 kg");
    }

    // ---- What it draws

    [Theory]
    [InlineData(SkUiChartSeriesKind.Line)]
    [InlineData(SkUiChartSeriesKind.Area)]
    [InlineData(SkUiChartSeriesKind.Bar)]
    [InlineData(SkUiChartSeriesKind.StackedBar)]
    public void BothLayersDrawTheSame(SkUiChartSeriesKind kind)
    {
        SkUiChartSeries[] Two() => [SalesSeries(kind).SetName("a").SetShowsMarkers(true), SalesSeries(kind).SetName("b").SetIsSmooth(true).SetYValue(item => 5 - ((Sale)item).Amount)];
        var core = Chart(Axis(SkUiChartAxisKind.Category).SetTitle("Month"), Two()).SetShowsLegend(true).SetLegendPlacement(SkUiChartLegendPlacement.End);
        core.YAxis.SetMinimum(-8);
        var view = new SkUiChart { ChartStyle = Style, ShowsLegend = true, LegendPlacement = SkUiChartLegendPlacement.End, XAxis = Axis(SkUiChartAxisKind.Category).SetTitle("Month") };
        view.YAxis.Minimum = -8;
        view.CoreChart.SetColorScheme(new LightSkUiColorScheme());
        foreach (var series in Two())
            view.Series.Add(series);

        using var expected = Draw(core);
        SkUiTestHelpers.Arrange(view, Width, Height);
        using var actual = Draw(view.CoreChart.Paint);

        Assert.Equal(expected.Pixels, actual.Pixels);
        Assert.True(Count(expected, Color.FromArgb("#257DE0")) > 100);
        Assert.True(Count(expected, Color.FromArgb("#F47230")) > 100);
    }

    [Fact]
    public void ARightToLeftChartIsMirroredButItsTextIsNot()
    {
        SkUiCoreChart Make(FlowDirection direction)
        {
            var chart = Chart(SalesSeries(SkUiChartSeriesKind.Bar).SetXValue(null).SetXText(null));
            chart.SetFlowDirection(direction);
            return chart;
        }
        var (left, right) = (Make(FlowDirection.LeftToRight), Make(FlowDirection.RightToLeft));
        using var leftBitmap = Draw(left);
        using var rightBitmap = Draw(right);
        var color = new SKColor(0x25, 0x7D, 0xE0);

        var plot = PlotOnChart(left);
        var y = (int)(plot.Top + plot.Height * 0.5);
        Assert.Equal(Enumerable.Range(0, Width).Where(x => leftBitmap.GetPixel(x, y) == color),
            Enumerable.Range(0, Width).Where(x => rightBitmap.GetPixel(Width - 1 - x, y) == color));
        Assert.True(VisibleLabels(left).Single(label => label.Text == "-10").Frame.Right < left.Area.Plot.Left);
        var minus = VisibleLabels(right).Single(label => label.Text == "-10");
        Assert.True(minus.Frame.Left > right.Area.Frame.Width - left.Area.Plot.Left);
        Assert.Equal(SkUiTextDirection.LeftToRight, minus.TextDirection); // or the minus sign would be behind the number
    }

    [Fact]
    public void ASeriesKeepsItsColorWhenAnotherOneGoes()
    {
        var chart = Chart(Series(1, 2), Series(2, 3), Series(3, 4));
        var third = chart.Series[2];
        var color = chart.GetColor(chart.Entries[2]);

        chart.Series.RemoveAt(0);
        Assert.Same(third, chart.Entries[1].Series);
        Assert.Equal(color, chart.GetColor(chart.Entries[1]));

        chart.AddSeries(Series(0, 1)); // takes the free one
        Assert.Equal(Color.FromArgb("#257DE0"), chart.GetColor(chart.Entries[2]));
        chart.Series[2].SetColor(Colors.Red);
        Assert.Equal(Colors.Red, chart.GetColor(chart.Entries[2]));
    }

    [Fact]
    public void AChartFollowsItsColorScheme()
    {
        var scheme = new LightSkUiColorScheme();
        var chart = Chart(Series(1, 2, 1).SetKind(SkUiChartSeriesKind.Bar).SetName("a")).SetShowsLegend(true);
        chart.SetColorScheme(scheme);
        using (var light = Draw(chart))
            Assert.True(Count(light, Color.FromArgb("#257DE0")) > 100);

        chart.SetColorScheme(new DarkSkUiColorScheme());
        using (var dark = Draw(chart))
        {
            Assert.Equal(0, Count(dark, Color.FromArgb("#257DE0")));
            Assert.True(Count(dark, Color.FromArgb("#338CED")) > 100);
        }

        chart.SetColorScheme(scheme);
        Arrange(chart);
        scheme.DefaultForeground = Colors.Red;
        Arrange(chart);
        Assert.Equal(Colors.Red.MultiplyAlpha(0.7f), VisibleLabels(chart)[0].TextColor);
    }

    [Fact]
    public void OnlyTheEndOfAStackIsRounded()
    {
        var stack = new SkUiChartStack();
        double[] xs = [0, 1, 2];
        var first = stack.Add(xs, [1, 2, -1]);
        var second = stack.Add(xs, [3, double.NaN, -2]);
        stack.MarkEnds(xs, first);
        stack.MarkEnds(xs, second);

        Assert.Equal([false, true, false], first.Select(span => span.IsEnd));
        Assert.Equal([true, false, true], second.Select(span => span.IsEnd));
    }

    [Theory]
    [InlineData(SkUiChartSeriesKind.Line)]
    [InlineData(SkUiChartSeriesKind.Area)]
    [InlineData(SkUiChartSeriesKind.Bar)]
    public void NothingIsDrawnBeyondAnAxisTheAppEnds(SkUiChartSeriesKind kind)
    {
        var chart = Chart(Series(1, 50, 3, -40, 2).SetKind(kind).SetShowsMarkers(true));
        chart.XAxis.SetMinimum(0.5).SetMaximum(3.5);
        chart.YAxis.SetMinimum(0d).SetMaximum(10d);
        using var bitmap = Draw(chart);
        var plot = PlotOnChart(chart).Inflate(2, 2);
        var color = new SKColor(0x25, 0x7D, 0xE0);

        for (var x = 0; x < Width; x++)
            for (var y = 0; y < Height; y++)
                Assert.False(bitmap.GetPixel(x, y) == color && !plot.Contains(new Point(x, y)), $"{x}, {y} outside of {plot}");
    }

    // ---- What it draws again

    private static (SkUiFrameRenderer Renderer, Queue<Action> Frames) Show(SkUiView view)
    {
        SkUiTestHelpers.Arrange(view, Width, Height);
        var frames = new Queue<Action>();
        var renderer = new SkUiFrameRenderer(view, frames.Enqueue, () => { }, () => { });
        renderer.RequestFrame();
        Run(frames);
        return (renderer, frames);
    }

    /// <summary>Draws until nothing asks for a frame; a chart whose layout never settles would ask for ever.</summary>
    private static int Run(Queue<Action> frames)
    {
        var count = 0;
        while (frames.TryDequeue(out var frame))
        {
            Assert.True(++count < 20, "The chart keeps asking for frames.");
            frame();
        }
        return count;
    }

    [Fact]
    public void AChangeOfOneSeriesRecordsThatSeriesAlone()
    {
        double[] changing = [1, 5, 9];
        var view = new SkUiChart { ChartStyle = Style }.AddSeries(Series(0, 10, 4)).AddSeries(Series().SetItemsSource(changing)).AddSeries(Series(3, 2, 1).SetKind(SkUiChartSeriesKind.StackedBar));
        view.XAxis.Kind = SkUiChartAxisKind.Category;
        var (_, frames) = Show(view);
        int[] Counts() => [.. view.CoreChart.Entries.Select(entry => entry.Node.PaintCount)];
        Assert.Equal([1, 1, 1], Counts());

        changing[1] = 6; // inside the axis as it is
        view.Series[1].RefreshData();
        Run(frames);
        Assert.Equal([1, 2, 1], Counts());

        view.Series[0].Color = Colors.Green;
        Run(frames);
        Assert.Equal([2, 2, 1], Counts());

        changing[1] = 60; // the axis changes, and everything with it
        view.Series[1].RefreshData();
        Run(frames);
        Assert.Equal([3, 3, 2], Counts());
    }

    [Theory]
    [InlineData(SkUiChartAxisKind.Numeric)]
    [InlineData(SkUiChartAxisKind.DateTime)]
    [InlineData(SkUiChartAxisKind.Category)]
    public void TheLayoutSettles(SkUiChartAxisKind kind)
    {
        var view = new SkUiChart { ChartStyle = Style, XAxis = Axis(kind), ShowsLegend = true }.AddSeries(SalesSeries(SkUiChartSeriesKind.Bar).SetName("a"));
        var (renderer, frames) = Show(view);
        var layouts = view.CoreChart.Area.LayoutCount;
        Assert.Equal(1, layouts);

        renderer.RequestFrame();
        Run(frames);
        Assert.Equal(layouts, view.CoreChart.Area.LayoutCount);

        view.XAxis.Title = "Month";
        Run(frames);
        Assert.Equal(layouts + 1, view.CoreChart.Area.LayoutCount);
    }

    // ---- XAML and validation

    [Fact]
    public void SeriesAndAxesInXamlBindToTheChartsContext()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var view = new SkUiChart();
        view.LoadFromXaml("""
            <charts:SkUiChart xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts" ShowsLegend="True">
                <charts:SkUiChart.XAxis>
                    <charts:SkUiChartAxis Kind="Category" Title="{Binding Title}" ShowsGridLines="True" />
                </charts:SkUiChart.XAxis>
                <charts:SkUiChart.YAxis>
                    <charts:SkUiChartAxis Minimum="-10" LabelFormat="N1" />
                </charts:SkUiChart.YAxis>
                <charts:SkUiChartSeries Name="Sales" Kind="Bar" ItemsSource="{Binding Items}" XBinding="{Binding Month}" YBinding="{Binding Amount}" />
                <charts:SkUiChartSeries Name="Trend" Color="Red" IsSmooth="True" ItemsSource="{Binding Items}" XBinding="{Binding Month}" YBinding="{Binding Amount}" />
            </charts:SkUiChart>
            """);
        view.ChartStyle = Style;
        var model = new SalesModel();
        view.BindingContext = model;
        SkUiTestHelpers.Arrange(view, Width, Height);

        Assert.Equal(["Jan", "Feb", "Mar", "Apr"], XLabels(view.CoreChart).Where(text => text != "Months"));
        Assert.Contains(VisibleLabels(view.CoreChart), label => label.Text == "Months");
        Assert.Contains(VisibleLabels(view.CoreChart), label => label.Text == "-10.0");
        Assert.Equal(Colors.Red, view.Series[1].Color);

        model.Items.Add(new Sale("May", 3, new DateTime(2026, 5, 1)));
        SkUiTestHelpers.Arrange(view, Width, Height);
        Assert.Contains("May", XLabels(view.CoreChart));

        var added = new SkUiChartSeries();
        view.Series.Add(added);
        Assert.Same(model, added.BindingContext);
    }

    [Fact]
    public void WhatLeavesAChartIsNoLongerItsChild()
    {
        var context = new object();
        var series = new SkUiChartSeries();
        var view = new SkUiChart { BindingContext = context }.AddSeries(series);
        var axis = view.XAxis;
        Assert.Equal([view, view, view], new[] { series.Parent, axis.Parent, view.YAxis.Parent });
        Assert.Same(context, axis.BindingContext);

        view.XAxis = new SkUiChartAxis();
        view.Series.Clear();
        Assert.Equal((null, null), (series.Parent, series.BindingContext));
        Assert.Equal((null, null), (axis.Parent, axis.BindingContext));
        Assert.Same(view, view.XAxis.Parent);

        // Moved to another chart before it leaves this one: it stays the other's.
        view.Series.Add(series);
        var other = new SkUiChart().AddSeries(series);
        other.BindingContext = context;
        view.BindingContext = new object();
        Assert.Same(context, series.BindingContext);
        view.Series.Clear();
        Assert.Same(other, series.Parent);

        // Taken by this chart and let go while it is still in the other: the other's next change takes it back.
        view.Series.Add(series);
        view.Series.Clear();
        Assert.Null(series.Parent);
        other.Series.Add(new SkUiChartSeries());
        Assert.Same(other, series.Parent);
        Assert.Same(context, series.BindingContext);
    }

    [Fact]
    public void AChartGoesWhileItsSeriesAxisAndDataStay()
    {
        var items = new ObservableCollection<double> { 1, 2 };
        var series = new SkUiChartSeries().SetItemsSource(items);
        var axis = new SkUiChartAxis();
        var chart = Create();
        for (var pass = 0; pass < 5 && chart.IsAlive; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(chart.IsAlive);
        items.Add(3);
        GC.KeepAlive(series);
        GC.KeepAlive(axis);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference Create()
        {
            var view = new SkUiChart().SetXAxis(axis).AddSeries(series);
            SkUiTestHelpers.Arrange(view, Width, Height);
            return new WeakReference(view);
        }
    }

    [Fact]
    public void WrongValuesAreRefused()
    {
        var chart = Chart(Series(1));
        Assert.Throws<ArgumentException>(() => chart.AddSeries(chart.Series[0]));
        Assert.Throws<ArgumentNullException>(() => chart.AddSeries(null!));
        Assert.Throws<ArgumentNullException>(() => chart.SetXAxis(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.XAxis.SetMinimum(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.Series[0].SetStrokeWidth(0));
        foreach (var style in new[]
                 {
                     Style with { SeriesColors = [] }, Style with { LabelFontSize = 0 }, Style with { AreaOpacity = 2 }, Style with { BarSpacing = 1 },
                     Style with { MarkerSize = double.NaN }, Style with { MaximumBarWidth = 0 }, Style with { BarCornerRadius = -1 }
                 })
        {
            Assert.Throws<ArgumentException>(() => chart.SetChartStyle(style));
            var view = new SkUiChart { ChartStyle = style };
            Assert.Same(SkUiChartStyle.Default, view.ChartStyle);
        }
        Assert.Single(chart.Entries);
    }

    [Fact]
    public void AStyleKeepsItsColorsWhenTheAppsListChanges()
    {
        var colors = new List<Color> { Colors.Red, Colors.Lime };
        var style = Style with { SeriesColors = colors };
        var chart = Chart(Series(1, 2), Series(3, 4)).SetChartStyle(style);
        colors[0] = null!;
        Draw(chart).Dispose();
        colors.Clear();
        Draw(chart).Dispose();
        Assert.Equal([Colors.Red, Colors.Lime], chart.Entries.Select(chart.GetColor));
        Assert.Equal([Colors.Red, Colors.Lime], (style with { MarkerSize = 9 }).SeriesColors);
        Assert.Null((style with { SeriesColors = null }).SeriesColors);
    }

    [Fact]
    public void SeriesMoveAndGoWithTheirNodes()
    {
        var chart = Chart(Series(1), Series(2), Series(3));
        ((ObservableCollection<SkUiChartSeries>)chart.Series).Move(0, 2);
        Assert.Equal(chart.Series, chart.Entries.Select(entry => entry.Series));
        Assert.Equal(chart.Entries.Select(entry => entry.Node), chart.Area.Children.OfType<SkUiChartSeriesNode>());

        var removed = chart.Series[1];
        chart.Series.Remove(removed);
        Arrange(chart);
        removed.SetItemsSource(new[] { 1000d }); // no longer its chart's
        Arrange(chart);
        Assert.DoesNotContain(VisibleLabels(chart), label => label.Text!.Contains("1,"));
        chart.Series.Clear();
        Assert.Empty(chart.Area.Children.OfType<SkUiChartSeriesNode>());
    }
}

/// <summary>The app theme and resources on series and axes; alone, because it replaces the current application.</summary>
[Collection(GlobalStateCollection.Name)]
public class ChartThemeTests
{
    [Fact]
    public void ThemeAndResourceValuesReachSeriesAndAxes()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = Application.Current;
        var app = new Application { UserAppTheme = AppTheme.Light }; // becomes the current one
        try
        {
            var view = new SkUiChart();
            view.LoadFromXaml("""
                <charts:SkUiChart xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts">
                    <charts:SkUiChart.XAxis>
                        <charts:SkUiChartAxis Title="{AppThemeBinding Light=Day, Dark=Night}" />
                    </charts:SkUiChart.XAxis>
                    <charts:SkUiChartSeries Color="{AppThemeBinding Light=Red, Dark=Blue}" />
                    <charts:SkUiChartSeries Color="{DynamicResource Accent}" />
                </charts:SkUiChart>
                """);
            view.YAxis.SetDynamicResource(SkUiChartAxis.TitleProperty, "Unit"); // the default axis
            var page = new ContentPage { Content = view, Resources = { ["Accent"] = Colors.Green, ["Unit"] = "kg" } };
            page.Parent = app; // the theme comes down the element tree

            Assert.Equal(Colors.Red, view.Series[0].Color);
            Assert.Equal(Colors.Green, view.Series[1].Color);
            Assert.Equal(("Day", "kg"), (view.XAxis.Title, view.YAxis.Title));

            app.UserAppTheme = AppTheme.Dark;
            page.Resources["Accent"] = Colors.Lime;
            page.Resources["Unit"] = "g";
            Assert.Equal(Colors.Blue, view.Series[0].Color);
            Assert.Equal(Colors.Lime, view.Series[1].Color);
            Assert.Equal(("Night", "g"), (view.XAxis.Title, view.YAxis.Title));
        }
        finally
        {
            Application.Current = previous;
        }
    }
}
