using System.Globalization;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>What an app sets on a chart's axes (steps, texts, the angle of labels, lines across the plot) and on its points (colors).</summary>
[Collection(RuntimeXamlCollection.Name)]
public sealed class ChartAxisTests : IDisposable
{
    private const int Width = 360;
    private const int Height = 220;
    private const double Tolerance = 0.01;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] Hours = [.. Enumerable.Range(0, 13).Select(hour => $"{(hour + 8) % 12 + 1}:00 {(hour < 3 ? "AM" : "PM")}")];

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();

    public ChartAxisTests() => CultureInfo.CurrentCulture = Invariant;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _font.Dispose();
    }

    private static SkUiChartRange Data(params double[] values) => default(SkUiChartRange).Include(values);

    private static double[] Values(SkUiChartScale scale) => [.. scale.Ticks.Select(tick => tick.Value)];

    private static SkUiCoreChart Chart(params double[] values)
    {
        var chart = new SkUiCoreChart().SetChartStyle(SkUiChartStyle.Default with { FontFamily = SkUiTestHelpers.BundledFontFamily });
        return chart.AddSeries(new SkUiChartSeries().SetItemsSource(values));
    }

    private static SkUiCoreChart HourChart(double angle = 0)
    {
        var chart = Chart([.. Hours.Select((_, index) => index + 1d)]).SetXAxis(new SkUiChartAxis().SetKind(SkUiChartAxisKind.Category).SetLabelAngle(angle));
        chart.Series[0].SetKind(SkUiChartSeriesKind.Bar).SetXText(item => Hours[(int)(double)item - 1]);
        return chart;
    }

    private static SKBitmap Draw(SkUiCoreNode chart, double width = Width, double height = Height)
    {
        chart.Measure(width, height);
        chart.Arrange(new Rect(0, 0, width, height));
        var bitmap = new SKBitmap((int)width, (int)height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        chart.Paint(canvas);
        return bitmap;
    }

    private static SkUiCoreLabel[] Labels(SkUiCoreChart chart) =>
        [.. chart.Area.Children.OfType<SkUiCoreLabel>().Where(label => label.IsVisible && !string.IsNullOrEmpty(label.Text)).OrderBy(label => label.Frame.Center.X)];

    private static SkUiCoreLabel Label(SkUiCoreChart chart, string text) => Assert.Single(Labels(chart), label => label.Text == text);

    /// <summary>The box around a label, turned or not.</summary>
    private static Rect Bounds(SkUiCoreLabel label)
    {
        var (sin, cos) = Math.SinCos(Math.Abs(label.Rotation) * Math.PI / 180);
        var (width, height) = (label.Frame.Width * cos + label.Frame.Height * sin, label.Frame.Width * sin + label.Frame.Height * cos);
        return new Rect(label.Frame.Center.X - width / 2, label.Frame.Center.Y - height / 2, width, height);
    }

    private static bool IsNear(SKColor pixel, Color color) => pixel is var p && Math.Abs(p.Red - color.Red * 255) + Math.Abs(p.Green - color.Green * 255) + Math.Abs(p.Blue - color.Blue * 255) < 12;

    // ---- Steps and texts

    [Fact]
    public void AStepOfTheAppIsCountedFromTheMinimum()
    {
        Assert.Equal([2, 7, 12, 17], Values(SkUiChartScale.Numeric(Data(3, 11), 2, 20, 6, null, Invariant, fixedStep: 5)));
        var free = SkUiChartScale.Numeric(Data(3, 11), null, null, 6, null, Invariant, fixedStep: 4);
        Assert.Equal([0, 4, 8, 12], Values(free));
        Assert.Equal((0, 12), (free.Minimum, free.Maximum));
        Assert.Equal([0, 10, 20], Values(SkUiChartScale.Numeric(Data(0, 20), 0, 20, 3, null, Invariant, fixedStep: 5))); // no room for all: every second one
        Assert.Equal(["0", "2.5", "5"], SkUiChartScale.Numeric(Data(0, 5), 0, 5, 6, null, Invariant, fixedStep: 2.5).Ticks.Select(tick => tick.Label));

        var start = new DateTime(2026, 11, 20);
        var days = SkUiChartScale.Date(Data(), start.Ticks, start.AddDays(14).Ticks, 10, "MMM d", Invariant, TimeSpan.FromDays(3).Ticks, showsEnds: true);
        Assert.Equal(["Nov 20", "Nov 23", "Nov 26", "Nov 29", "Dec 2", "Dec 4"], days.Ticks.Select(tick => tick.Label));
        Assert.Equal([true, false, false, false, false, true], days.Ticks.Select(tick => tick.IsEnd));
    }

    [Fact]
    public void AStepOfTheXAxisIsCountedFromZeroNotFromTheData()
    {
        static double[] Steps(SkUiCoreChart chart, params double[] x)
        {
            var series = chart.Series[0].SetXValue(item => x[(int)(double)item]);
            series.ItemsSource = x.Select((_, index) => (double)index).ToArray();
            Draw(chart).Dispose();
            return [.. Labels(chart).Where(label => label.Frame.Y > Height - 30).Select(label => double.Parse(label.Text!, Invariant))];
        }

        var bars = Chart();
        bars.Series[0].SetKind(SkUiChartSeriesKind.Bar);
        bars.XAxis.SetStep(1d);
        Assert.Equal([0, 1, 2, 3], Steps(bars, 0, 1, 2, 3)); // under the bars, though the axis starts half a bar before them

        var line = Chart();
        line.XAxis.SetStep(20d);
        Assert.Equal([20, 40, 60, 80], Steps(line, 3, 40, 97));
        line.XAxis.AddLine(new SkUiChartReferenceLine().SetPosition(-7d));
        Assert.Equal([0, 20, 40, 60, 80], Steps(line, 3, 40, 97));
        line.XAxis.SetMinimum(5d);
        Assert.Equal([5, 25, 45, 65, 85], Steps(line, 3, 40, 97));
    }

    [Theory]
    [InlineData(0, 0.05, 0.0125, "0|0.0125|0.025|0.0375|0.05")]
    [InlineData(1, 1.002, 0.0005, "1|1.0005|1.001|1.0015|1.002")]
    [InlineData(-0.3, 0.3, 0.1, "-0.3|-0.2|-0.1|0|0.1|0.2|0.3")]
    [InlineData(0, 5e-12, 1.25e-12, "0E+0|1.25E-12|2.5E-12|3.75E-12|5E-12")]
    [InlineData(0, 5000, 1250, "0|1,250|2,500|3,750|5,000")]
    public void TheLabelsOfAStepShowAllItsDigits(double from, double to, double step, string labels)
    {
        Assert.Equal(labels.Split('|'), SkUiChartScale.Numeric(Data(from, to), from, to, 8, null, Invariant, step).Ticks.Select(tick => tick.Label));
        // Ends between two steps too: they would read as their neighbors.
        var ends = SkUiChartScale.Numeric(Data(from, to), from, to + step / 2, 9, null, Invariant, step, showsEnds: true).Ticks;
        Assert.Equal(ends.Count, ends.Select(tick => tick.Label).Distinct().Count());
    }

    [Fact]
    public void AnEndCloseToZeroDoesNotReadAsZero()
    {
        Assert.Equal("-0.0004", SkUiChartScale.Numeric(Data(-0.0004, 100), -0.0004, 100, 6, null, Invariant, showsEnds: true).Ticks[0].Label);
        Assert.Equal("0", SkUiChartScale.Numeric(Data(0, 100), 0, 100, 6, null, Invariant, showsEnds: true).Ticks[0].Label);
    }

    [Theory]
    [InlineData(1e-9, 0, 1)]
    [InlineData(1e-30, -1, 1)]
    [InlineData(1e300, -5, 5)]
    [InlineData(1e-300, 1e299, 1e300)]
    [InlineData(1, 0, 1e15)]
    public void AnyStepGivesAnAxis(double step, double from, double to)
    {
        foreach (var (minimum, maximum) in new (double?, double?)[] { (null, null), (from, null), (null, to), (from, to) })
        {
            var scale = SkUiChartScale.Numeric(Data(from, to), minimum, maximum, 6, null, Invariant, step, showsEnds: true);
            Assert.True(double.IsFinite(scale.Minimum) && scale.Minimum < scale.Maximum);
            Assert.InRange(scale.Ticks.Count, 2, 8);
        }
        var dates = SkUiChartScale.Date(Data(new DateTime(2026, 1, 1).Ticks, new DateTime(2026, 2, 1).Ticks), null, null, 6, null, Invariant, step, showsEnds: true);
        Assert.InRange(dates.Ticks.Count, 2, 8);
    }

    [Fact]
    public void TheAppsTextsAreShownAndToldAndOthersKeepTheirFormat()
    {
        var chart = Chart(0, 5, 10);
        chart.YAxis.SetMinimum(0d).SetMaximum(10d).SetStep(5d).SetLabelFormat("0.0").SetLabelText(value => value == 0 ? "None" : null);
        chart.XAxis.SetLabelText(value => $"Day {value + 1}");
        Draw(chart).Dispose();
        Assert.Subset(Labels(chart).Select(label => label.Text!).ToHashSet(), new HashSet<string> { "None", "5.0", "10.0", "Day 1", "Day 3" });
        Assert.Equal("Day 1: None", chart.Area.Describe(0));
        Assert.Equal("Day 2: 5.0", chart.Area.Describe(1));

        var dates = new SkUiChartAxis().SetKind(SkUiChartAxisKind.DateTime).SetDateLabelText(date => date.Year.ToString(Invariant));
        Assert.Equal("2026", dates.LabelText!(new DateTime(2026, 5, 1).Ticks));
        Assert.Equal("1", dates.LabelText!(-1)); // before the first date
    }

    [Theory]
    [InlineData(80)]
    [InlineData(200)]
    [InlineData(390)]
    public void TheEndsOfAnAxisKeepTheirLabels(double width)
    {
        var start = new DateTime(2026, 11, 20);
        var chart = Chart(-12, 3);
        chart.Series[0].SetXValue(item => (double)item < 0 ? start.Ticks : start.AddDays(10).Ticks);
        chart.XAxis.SetKind(SkUiChartAxisKind.DateTime).SetMinimum(start).SetMaximum(start.AddDays(14)).SetStep(TimeSpan.FromDays(3)).SetShowsEndLabels(true).SetLabelFormat("%d");
        chart.YAxis.SetMinimum(-15d).SetMaximum(4d).SetStep(5d).SetShowsEndLabels(true);
        Draw(chart, width).Dispose();
        foreach (var text in new[] { "20", "4", "-15" }) // "4" is also the top of the y axis
            Assert.Contains(Labels(chart), label => label.Text == text);
        Assert.Contains(Labels(chart), label => label.Text == "4" && label.Frame.Top < chart.Area.Plot.Top);
        var labels = Labels(chart);
        for (var index = 0; index < labels.Length; index++)
            for (var other = index + 1; other < labels.Length; other++)
                Assert.False(labels[index].Frame.Inflate(-0.1, -0.1).IntersectsWith(labels[other].Frame), $"{labels[index].Text} and {labels[other].Text}");
    }

    // ---- Turned labels

    [Theory]
    [InlineData(-60)]
    [InlineData(-90)]
    [InlineData(45)]
    [InlineData(90)]
    public void LabelsWithoutRoomAreTurnedAndAllThere(double angle)
    {
        var chart = HourChart(angle);
        Draw(chart).Dispose();
        var labels = Labels(chart).Where(label => Hours.Contains(label.Text)).ToArray();
        Assert.Equal(Hours, labels.Select(label => label.Text));
        Assert.All(labels, label =>
        {
            Assert.Equal(angle, label.Rotation);
            Assert.True(label.Frame.Width > 30, $"{label.Text} is cut");
            var bounds = Bounds(label);
            Assert.True(bounds.Left >= -Tolerance && bounds.Right <= chart.Area.Frame.Width + Tolerance && bounds.Top > chart.Area.Plot.Bottom && bounds.Bottom <= chart.Area.Frame.Height + Tolerance, $"{label.Text} {bounds}");
        });
        // The upper end of each text is under its bar.
        var radians = Math.Abs(angle) * Math.PI / 180;
        for (var index = 0; index < labels.Length; index++)
            Assert.Equal(chart.Area.Plot.Left + chart.Area.Places!.X(index), labels[index].Frame.Center.X - Math.Sign(angle) * labels[index].Frame.Width / 2 * Math.Cos(radians), 0.5);
    }

    [Fact]
    public void LabelsAreLevelWhileTheyFitAndMirroredWhenTurned()
    {
        var chart = HourChart(-60);
        Draw(chart, 1000).Dispose();
        Assert.Equal(13, Labels(chart).Count(label => Hours.Contains(label.Text) && label.Rotation == 0));
        Draw(chart).Dispose();
        Assert.Equal(13, Labels(chart).Count(label => label.Rotation == -60));
        chart.SetFlowDirection(FlowDirection.RightToLeft);
        Draw(chart).Dispose();
        Assert.Equal(13, Labels(chart).Count(label => label.Rotation == 60));
        chart.XAxis.LabelAngle = 0;
        Draw(chart).Dispose();
        Assert.All(Labels(chart), label => Assert.Equal(0, label.Rotation));
        Assert.InRange(Labels(chart).Count(label => Hours.Contains(label.Text)), 2, 12);
    }

    [Theory]
    [InlineData(20, 220)]
    [InlineData(120, 220)]
    [InlineData(360, 40)]
    [InlineData(360, 0)]
    [InlineData(0, 220)]
    public void TurnedLabelsAndLinesInLittleRoomDoNoHarm(double width, double height)
    {
        var chart = HourChart(-60);
        chart.YAxis.AddLine(new SkUiChartReferenceLine().SetPosition(5d).SetText("A long text for a level line"));
        chart.XAxis.AddLine(new SkUiChartReferenceLine().SetPosition(5d).SetText("A long text for an upright line"));
        chart.Measure(width, height);
        chart.Arrange(new Rect(0, 0, width, height));
        using var bitmap = new SKBitmap(400, 300);
        using var canvas = new SKCanvas(bitmap);
        chart.Paint(canvas);
        Assert.All(Labels(chart).Where(label => label.Rotation != 0), label => Assert.True(Bounds(label).Left >= -1, $"{label.Text} {Bounds(label)}"));
    }

    // ---- Lines

    [Fact]
    public void LinesCrossThePlotOverTheSeries()
    {
        var chart = Chart(10, 10);
        chart.Series[0].SetKind(SkUiChartSeriesKind.Area).SetColor(Colors.Blue).SetStrokeWidth(20);
        chart.YAxis.SetMinimum(0d).SetMaximum(20d).AddLine(new SkUiChartReferenceLine().SetPosition(10d).SetColor(Colors.Red).SetStrokeWidth(3).SetText("Goal").SetTextColor(Colors.Green));
        chart.XAxis.AddLine(new SkUiChartReferenceLine().SetPosition(0.5).SetColor(Colors.Black).SetStrokeWidth(2).SetText("Today"));
        using var bitmap = Draw(chart);
        var drawn = ChartTests.PlotOnChart(chart);
        Assert.True(IsNear(bitmap.GetPixel((int)(drawn.Left + 20), (int)drawn.Center.Y), Colors.Red));
        Assert.True(IsNear(bitmap.GetPixel((int)drawn.Center.X, (int)(drawn.Top + 10)), Colors.Black));
        var plot = chart.Area.Plot;
        var goal = Label(chart, "Goal");
        Assert.Equal(Colors.Green, goal.TextColor);
        Assert.True(goal.Frame.Bottom <= plot.Center.Y && goal.Frame.Right <= plot.Right && goal.Frame.Bottom > plot.Center.Y - 5, $"{goal.Frame}");
        var today = Label(chart, "Today");
        Assert.Equal(plot.Center.X, today.Frame.Center.X, Tolerance);
        Assert.True(today.Frame.Top >= 0 && today.Frame.Bottom <= plot.Top);
    }

    [Fact]
    public void ALineHasItsDashes()
    {
        var chart = Chart(0, 20);
        chart.Series[0].SetColor(Colors.Transparent);
        var line = new SkUiChartReferenceLine().SetPosition(10d).SetColor(Colors.Red).SetStrokeWidth(2).SetStrokeDashArray([5, 5]);
        chart.YAxis.SetMinimum(0d).SetMaximum(20d).SetShowsGridLines(false).AddLine(line);
        using (var bitmap = Draw(chart))
        {
            var plot = ChartTests.PlotOnChart(chart);
            var (y, left) = ((int)plot.Center.Y, (int)plot.Left);
            var isDrawn = Enumerable.Range(0, 20).Select(x => bitmap.GetPixel(left + x, y).Green < 200).ToArray();
            Assert.True(isDrawn[4] && !isDrawn[14]); // 10 DIPs each
        }
        Assert.Equal([2f, 6, 4, 2, 6, 4], line.SetStrokeDashArray([1, 3, 2]).GetDashes()!);
        foreach (var bad in new double[][] { [], [0, 0], [-1, 3], [double.NaN] })
            Assert.Null(line.SetStrokeDashArray(new DoubleCollection(bad)).GetDashes());
    }

    [Fact]
    public void AnAxisMakesRoomForItsLinesUnlessTheAppEndsIt()
    {
        var chart = Chart(3, 8);
        var line = new SkUiChartReferenceLine().SetPosition(50d).SetText("Goal");
        chart.YAxis.AddLine(line);
        Draw(chart).Dispose();
        Assert.NotNull(Label(chart, "Goal"));
        chart.YAxis.Maximum = 10;
        Draw(chart).Dispose();
        Assert.DoesNotContain(Labels(chart), label => label.Text == "Goal");
        line.Position = 5; // followed
        Draw(chart).Dispose();
        Assert.NotNull(Label(chart, "Goal"));
        line.Position = null;
        Draw(chart).Dispose();
        Assert.DoesNotContain(Labels(chart), label => label.Text == "Goal");
        chart.YAxis.Lines.Clear();
        Assert.Null(line.Parent);
    }

    [Fact]
    public void TheTextsOfNearLinesDoNotTouch()
    {
        var chart = Chart([.. Enumerable.Range(0, 21).Select(value => (double)value)]);
        foreach (var (at, text) in new[] { (0, "Start"), (10, "Today"), (11, "Due date"), (12, "Too near") })
        {
            chart.XAxis.AddLine(new SkUiChartReferenceLine().SetPosition((double)at).SetText(text));
            chart.YAxis.AddLine(new SkUiChartReferenceLine().SetPosition((double)at).SetText("Y " + text));
        }
        Draw(chart).Dispose();
        var labels = Labels(chart).Where(label => label.Text!.Contains("Start") || label.Text.Contains("Today") || label.Text.Contains("Due") || label.Text.Contains("near")).ToArray();
        foreach (var text in new[] { "Start", "Today", "Due date", "Y Start", "Y Today", "Y Due date" })
            Assert.Contains(labels, label => label.Text == text);
        for (var index = 0; index < labels.Length; index++)
            for (var other = index + 1; other < labels.Length; other++)
                Assert.False(labels[index].Frame.Inflate(-0.1, -0.1).IntersectsWith(labels[other].Frame), $"{labels[index].Text} and {labels[other].Text}");
        Assert.True(Label(chart, "Start").Frame.Left >= chart.Area.Plot.Left - Tolerance);
    }

    [Fact]
    public void AScreenReaderGetsTheLinesWithTheirValues()
    {
        var chart = Chart(3, 8).SetSelectedPoint(null);
        chart.YAxis.SetTitle("Sales").AddLine(new SkUiChartReferenceLine().SetPosition(5d).SetText("Goal"));
        var host = new SkUiCoreHost();
        host.SetContent(chart);
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal("Sales, Goal 5", Assert.Single(SkUiSemanticsTree.Build(host).Flatten()).Label);
    }

    [Fact]
    public void ALineIsInOneAxisAndHasItsContext()
    {
        var (axis, line) = (new SkUiChartAxis { BindingContext = 7d }, new SkUiChartReferenceLine());
        line.SetBinding(SkUiChartReferenceLine.PositionProperty, new Binding("."));
        var changes = 0;
        axis.PropertyChanged += (_, args) => changes += args.PropertyName == nameof(SkUiChartAxis.Lines) ? 1 : 0;
        axis.AddLine(line);
        Assert.Equal(7, line.Position);
        axis.BindingContext = 8d;
        Assert.Equal(8, line.Position);
        Assert.True(changes >= 2, $"{changes}");
        Assert.Throws<ArgumentException>(() => axis.AddLine(line));
        Assert.Throws<ArgumentException>(() => new SkUiChartAxis().AddLine(line));
        Assert.Throws<ArgumentNullException>(() => axis.Lines.Add(null!));
        axis.Lines[0] = new SkUiChartReferenceLine();
        Assert.Null(line.Parent);
        axis.Lines.RemoveAt(0);
        changes = 0;
        line.Position = 3; // no longer its line
        Assert.Equal(0, changes);
    }

    [Fact]
    public void LinesInXamlAreTheAxissContent()
    {
        var chart = new SkUiChart();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(chart, """
            <charts:SkUiChart xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                              xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts">
                <charts:SkUiChart.YAxis>
                    <charts:SkUiChartAxis Step="5" LabelAngle="-60" ShowsEndLabels="True">
                        <charts:SkUiChartReferenceLine Position="{Binding .}" Text="Goal" StrokeDashArray="4,3" />
                    </charts:SkUiChartAxis>
                </charts:SkUiChart.YAxis>
                <charts:SkUiChartSeries PointColorBinding="{Binding Color}" />
            </charts:SkUiChart>
            """);
        chart.BindingContext = 20d;
        var line = Assert.Single(chart.YAxis.Lines);
        Assert.Equal((20d, "Goal", 2), (line.Position, line.Text, line.StrokeDashArray!.Count));
        Assert.Equal((5d, -60d, true), (chart.YAxis.Step, chart.YAxis.LabelAngle, chart.YAxis.ShowsEndLabels));
        Assert.IsType<Binding>(chart.Series[0].PointColorBinding);
    }

    [Fact]
    public void WrongValuesOfAxesAndLinesAreRefused()
    {
        var axis = new SkUiChartAxis();
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, 91, -91 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => axis.SetLabelAngle(bad));
            axis.LabelAngle = bad;
        }
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => axis.SetStep(bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiChartReferenceLine().SetStrokeWidth(bad));
            axis.Step = bad;
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => axis.SetStep(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiChartReferenceLine().SetPosition(double.NaN));
        Assert.Equal((0, (double?)null), (axis.LabelAngle, axis.Step));
    }

    // ---- A color per point

    private sealed record Item(double Value, Color? Color);

    [Theory]
    [InlineData(SkUiChartSeriesKind.Bar, false)]
    [InlineData(SkUiChartSeriesKind.StackedBar, true)]
    [InlineData(SkUiChartSeriesKind.Line, false)]
    public void APointCanHaveItsOwnColor(SkUiChartSeriesKind kind, bool usesBinding)
    {
        var chart = Chart().SetXAxis(new SkUiChartAxis().SetKind(SkUiChartAxisKind.Category));
        // Points before the axis's first one are left out of a line: the colors still belong to their items.
        chart.Series[0].SetKind(kind).SetColor(Colors.Blue).SetShowsMarkers(true).SetYValue(item => ((Item)item).Value)
            .SetItemsSource(new Item[] { new(5, null), new(double.NaN, Colors.Black), new(6, Colors.Red), new(7, Colors.Green) });
        if (usesBinding)
            chart.Series[0].SetPointColorBinding(new Binding(nameof(Item.Color)));
        else
            chart.Series[0].SetPointColor(item => ((Item)item).Color);
        using var bitmap = Draw(chart);
        foreach (var (index, color) in new[] { (0, Colors.Blue), (2, Colors.Red), (3, Colors.Green) })
        {
            var box = chart.Area.Places!.Box(new SkUiChartPlace(0, index));
            var plot = ChartTests.PlotOnChart(chart);
            var pixel = bitmap.GetPixel((int)(plot.Left + box.MidX), (int)(plot.Top + box.MidY));
            Assert.True(IsNear(pixel, color), $"{index}: {pixel}");
        }
        Assert.Equal(Colors.Red, chart.GetColor(chart.Entries[0], chart.Area.Model!.Items[0], 2));
        Assert.Equal(Colors.Blue, chart.GetColor(chart.Entries[0], chart.Area.Model!.Items[0], 0));
    }

    [Fact]
    public void ALineThatCrossesItsLimitsKeepsTheColorsOfItsPoints()
    {
        var x = SkUiChartScale.Between(5, 8);
        var y = SkUiChartScale.Between(0, 1);
        double[] xs = [.. Enumerable.Range(0, 10).Select(index => (double)index)];
        double[] ys = [0, 0, 0, 0, 0, 0.5, 1e6, 0.5, 1, 0];
        var line = SkUiChartGeometry.Line(xs, ys, x, y, new SKSize(100, 100), 100, keepsSources: true);
        Assert.Equal([4, 5, -1, 6, -1, 7, 8, 9], line.Sources!);
        Assert.Equal(line.Points.Length, line.Sources!.Length);
        Assert.Null(SkUiChartGeometry.Line(xs, ys, x, y, new SKSize(100, 100), 100).Sources);
    }
}
