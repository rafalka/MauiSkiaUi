using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Benchmarks;

/// <summary>A chart of 10,000 points per series, created by name, so a baseline commit older than the package still builds.</summary>
public sealed class CoreChart10K : BenchScenario
{
    private const string ChartType = "MauiSkiaUi.Charts.SkUiCoreChart, MauiSkiaUi.Charts";
    private const string SeriesType = "MauiSkiaUi.Charts.SkUiChartSeries, MauiSkiaUi.Charts";
    private const int Points = 10_000;
    private const int SeriesCount = 3;
    private const double Height = 400;
    private const double ScrollRange = 60; // the whole chart stays in view, so every frame of the motion draws it

    private readonly double[][] _values = [CreateValues(1), CreateValues(2)];
    private int _round;

    public override string Name => "core-chart-10k";
    public override string Description => "SkUiCoreChart with 3 lines of 10,000 points; update = new values for one line; motion = scrolled a little, whole chart in view";

    public override View Build()
    {
        var host = new SkUiCoreHost { HeightRequest = Height };
        var root = Scenarios.Scroll(new SkUiVerticalStackLayout { Children = { host, new SkUiBox { HeightRequest = 1200 } } });
        if (Type.GetType(ChartType) is not { } chartType || Type.GetType(SeriesType) is not { } seriesType)
            return root;
        var chart = Activator.CreateInstance(chartType)!;
        var add = chartType.GetMethod("AddSeries", [seriesType])!;
        for (var index = 0; index < SeriesCount; index++)
        {
            var series = Activator.CreateInstance(seriesType)!;
            TrySetOption(series, "ItemsSource", CreateValues(index + 3));
            add.Invoke(chart, [series]);
        }
        host.SetContent((SkUiCoreNode)chart);
        return root;
    }

    public override Func<View, IDisposable?>? Motion => root => typeof(SkUiScrollView)
        .GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)])?
        .Invoke(root, [0d, ScrollRange, MotionDuration + TimeSpan.FromSeconds(0.5)]) as IDisposable;

    public override Action<View>? Update => root =>
    {
        var host = (SkUiCoreHost)((SkUiVerticalStackLayout)((SkUiScrollView)root).Content!).Children[0];
        object? content = host.Content;
        if (content?.GetType().GetProperty("Series")?.GetValue(content) is System.Collections.IEnumerable all)
            foreach (var series in all)
            {
                TrySetOption(series, "ItemsSource", _values[++_round % _values.Length]);
                return;
            }
        // Without the package something still changes, so a frame follows and the wait for it does not time out.
        host.Opacity = ++_round % 2 == 0 ? 1 : 0.99;
    };

    private static double[] CreateValues(int seed)
    {
        var random = new Random(seed);
        var values = new double[Points];
        var value = 0d;
        for (var index = 0; index < values.Length; index++)
            values[index] = value += random.NextDouble() - 0.5;
        return values;
    }
}

/// <summary>A sparkline beside a text in every row, created by name, so a baseline commit older than the package still builds.</summary>
public sealed class SkUiSparklines : BenchScenario
{
    private const string SparklineType = "MauiSkiaUi.Charts.SkUiSparkline, MauiSkiaUi.Charts";
    private const int Rows = 200;
    private const int Points = 30;

    private readonly double[][] _values = [.. Enumerable.Range(0, Rows + 1).Select(CreateValues)];
    private readonly List<SkUiView> _sparklines = [];
    private int _round;

    public override string Name => "skui-sparklines";
    public override string Description => $"{Rows} rows of a SkUiLabel and a SkUiSparkline with {Points} points; update = new values in every row; motion = scrolled to the end";
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build()
    {
        _sparklines.Clear();
        var type = Type.GetType(SparklineType);
        var stack = new SkUiVerticalStackLayout();
        for (var row = 0; row < Rows; row++)
        {
            stack.Children.Add(new SkUiLabel { Text = "Stock " + row });
            var sparkline = type is null ? new SkUiBox() : (SkUiView)Activator.CreateInstance(type)!;
            sparkline.HeightRequest = 32;
            TrySetOption(sparkline, "Values", _values[row]);
            _sparklines.Add(sparkline);
            stack.Children.Add(sparkline);
        }
        return Scenarios.Scroll(stack);
    }

    public override Func<View, IDisposable?>? Motion => root => typeof(SkUiScrollView)
        .GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)])?
        .Invoke(root, [0d, ((SkUiScrollView)root).ContentSize.Height, MotionDuration + TimeSpan.FromSeconds(0.5)]) as IDisposable;

    public override Action<View>? Update => _ =>
    {
        _round++;
        for (var row = 0; row < _sparklines.Count; row++)
            if (_sparklines[row] is SkUiBox box) // without the package something still changes
                box.Opacity = _round % 2 == 0 ? 1 : 0.99;
            else
                TrySetOption(_sparklines[row], "Values", _values[(row + _round) % _values.Length]);
    };

    private static double[] CreateValues(int seed)
    {
        var random = new Random(seed);
        var values = new double[Points];
        for (var index = 1; index < values.Length; index++)
            values[index] = values[index - 1] + random.NextDouble() - 0.5;
        return values;
    }
}
