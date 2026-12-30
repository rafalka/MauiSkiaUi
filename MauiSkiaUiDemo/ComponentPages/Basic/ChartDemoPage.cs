using MauiSkiaUi;
using MauiSkiaUi.Charts;

namespace MauiSkiaUiDemo;

/// <summary>The kinds of series of <see cref="SkUiChart"/>, its axes, legend, tooltip and goal line, a color per point, the point the user chose, and a line of 10,000 points.</summary>
public sealed class ChartDemoPage : ComponentDemoPage
{
    private const int LongCount = 10_000;
    private const double Goal = 500;
    private static readonly string[] Regions = ["North", "South", "East"];

    private readonly SkUiChart _chart;
    private readonly Random _random = new(23);
    private bool _isLong;

    private sealed record Month(DateTime Day, double[] Orders);

    public ChartDemoPage() : base(nameof(SkUiChart), new SkUiChart(), widthRange: (160, 720, 360), heightRange: (120, 600, 280))
    {
        _chart = (SkUiChart)SkiaControl;
        _chart.SetShowsLegend(true);
        _chart.XAxis.SetKind(SkUiChartAxisKind.DateTime);
        _chart.YAxis.SetTitle("Orders per day");
        for (var region = 0; region < Regions.Length; region++)
        {
            var index = region;
            _chart.AddSeries(new SkUiChartSeries().SetName(Regions[region])
                .SetXValue(item => ((Month)item).Day.Ticks).SetXText(item => ((Month)item).Day.ToString("MMM"))
                .SetYValue(item => ((Month)item).Orders[index]));
        }
        ShowNewValues();

        Choice(nameof(SkUiChartSeries.Kind), Enum.GetNames<SkUiChartSeriesKind>(), nameof(SkUiChartSeriesKind.Line),
            value => ForEachSeries(series => series.Kind = Enum.Parse<SkUiChartSeriesKind>(value)), () => _chart.Series[0].Kind.ToString());
        Toggle(nameof(SkUiChartSeries.ShowsMarkers), false, value => ForEachSeries(series => series.ShowsMarkers = value), () => _chart.Series[0].ShowsMarkers);
        Toggle(nameof(SkUiChartSeries.IsSmooth), false, value => ForEachSeries(series => series.IsSmooth = value), () => _chart.Series[0].IsSmooth);
        Choice("XAxis.Kind", [nameof(SkUiChartAxisKind.DateTime), nameof(SkUiChartAxisKind.Category)], nameof(SkUiChartAxisKind.DateTime),
            value => _chart.XAxis.Kind = Enum.Parse<SkUiChartAxisKind>(value), () => _chart.XAxis.Kind.ToString());
        Number("XAxis.LabelAngle", -90, 90, 0, value => _chart.XAxis.LabelAngle = value, () => _chart.XAxis.LabelAngle);
        Choice("YAxis.Step", ["Fitting", "100", "250"], "Fitting", value => _chart.YAxis.Step = value == "Fitting" ? null : double.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            () => _chart.YAxis.Step?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Fitting");
        var goal = new SkUiChartReferenceLine().SetPosition(Goal).SetText("Goal").SetStrokeDashArray([4, 3]);
        Toggle("Goal line", false, value =>
        {
            _chart.YAxis.Lines.Clear();
            if (value)
                _chart.YAxis.AddLine(goal);
        }, () => _chart.YAxis.Lines.Count > 0);
        Toggle(nameof(SkUiChartSeries.PointColor), false,
            value => _chart.Series[0].PointColor = value ? static item => ((Month)item).Orders[0] < Goal ? Colors.IndianRed : Colors.SeaGreen : null, () => _chart.Series[0].PointColor is not null);
        Toggle(nameof(SkUiChart.ShowsLegend), true, value => _chart.ShowsLegend = value, () => _chart.ShowsLegend);
        Choice(nameof(SkUiChart.LegendPlacement), Enum.GetNames<SkUiChartLegendPlacement>(), nameof(SkUiChartLegendPlacement.Bottom),
            value => _chart.LegendPlacement = Enum.Parse<SkUiChartLegendPlacement>(value), () => _chart.LegendPlacement.ToString());
        Toggle("10,000 days", false, value =>
        {
            _isLong = value;
            ShowNewValues();
        }, () => _isLong);
        Toggle(nameof(SkUiChart.IsTooltipEnabled), true, value => _chart.IsTooltipEnabled = value, () => _chart.IsTooltipEnabled);
        _chart.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SkUiChart.SelectedPoint))
                ShowSelection();
        };
        ShowSelection();
        ActionButton("New values", ShowNewValues);
    }

    private void ForEachSeries(Action<SkUiChartSeries> change)
    {
        foreach (var series in _chart.Series)
            change(series);
    }

    private void ShowSelection() => Feedback(_chart.SelectedPoint is { } point && point.GetItem() is Month month
        ? $"{point.Series.Name}, {month.Day:d}: {month.Orders[_chart.Series.IndexOf(point.Series)]:N0}"
        : "Tap a point, or touch and hold, then drag");

    private void ShowNewValues()
    {
        var items = new Month[_isLong ? LongCount : 8];
        var orders = new double[] { 620, 410, 240 };
        var start = _isLong ? new DateTime(1999, 1, 1) : new DateTime(2026, 1, 1);
        for (var index = 0; index < items.Length; index++)
        {
            for (var region = 0; region < orders.Length; region++)
                orders[region] = Math.Max(0, orders[region] + (_random.NextDouble() - 0.5) * (_isLong ? 20 : 260));
            items[index] = new Month(_isLong ? start.AddDays(index) : start.AddMonths(index), [.. orders]);
        }
        ForEachSeries(series => series.ItemsSource = items);
        ShowSelection();
    }
}
