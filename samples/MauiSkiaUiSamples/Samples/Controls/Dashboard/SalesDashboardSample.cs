using System.Globalization;
using MauiSkiaUi;
using MauiSkiaUi.Charts;

namespace MauiSkiaUiSamples.Samples.Controls.Dashboard;

/// <summary>
/// HOWTO: a dashboard with the charts of the <c>SkiaUi.Maui.Charts</c> package, for a coffee shop's sales:
/// <list type="bullet">
/// <item><b>A headline that follows the finger:</b> the revenue chart has no tooltip; the large number above it shows the chosen day
/// (<see cref="SkUiChart.SelectedPoint"/>), and the period's total without one.</item>
/// <item><b>This period and the one before</b> as an area and a gray line. Both series read the same items, so a day has the same place in both, and whole weeks
/// put weekends over weekends.</item>
/// <item><b>Tiles</b> with a number, its change and a <see cref="SkUiSparkline"/>. The numbers shrink together where one does not fit
/// (<see cref="SkUiTextFitGroup"/>). The change has an arrow and a sign, not only a color.</item>
/// <item><b>A limit in a bar chart:</b> a <see cref="SkUiChartReferenceLine"/> for what two baristas manage, and
/// <see cref="SkUiChartSeries.PointColor"/> for the hours above it. This chart has the tooltip.</item>
/// <item><b>A donut with its total in the middle</b> (a label over it in one grid cell) and the names and shares beside it.</item>
/// </list>
/// The segmented control changes the period: each chart gets new items and moves to them.
/// </summary>
public sealed class SalesDashboardSample : SamplePage, ISample
{
    public static SampleInfo Info { get; } = new(
        SampleSection.Controls,
        Title: "Sales dashboard (charts)",
        Summary: "A coffee shop's sales in charts: revenue against the period before, tiles with sparklines, the busy hours with a limit, " +
                 "and a donut of what sold. Touch and hold the revenue chart, then drag: the large number follows.",
        HowTo:
        [
            "Reference the package `SkiaUi.Maui.Charts` and add series to an `SkUiChart`: each has an `ItemsSource`, and `XValue` and `YValue` " +
                "(or `XBinding` and `YBinding`) read its items.",
            "For a headline that follows the finger, set `IsTooltipEnabled = false` and show `SelectedPoint` in a label of your own when it changes; " +
                "`point.Index` is the item's place.",
            "Mark a limit with an `SkUiChartReferenceLine` in `YAxis.Lines`, and color the bars above it with the series' `PointColor`.",
            "Put a label over an `SkUiDonutChart` in the same grid cell for a total in the middle; `InnerRadius` makes room for it.",
            "Change the data by setting `ItemsSource`: the charts move to the new values."
        ],
        ThingsToKnow:
        [
            "A quick drag over a chart scrolls the page: choosing points by dragging starts with touch and hold.",
            "Compare whole weeks with whole weeks: 30 days against the 30 before put weekends beside working days.",
            "The arrow keys and screen readers step through the points of the same `SelectedPoint`, so the headline follows them too.",
            "Never say it with color alone: the changes have arrows, the busy hours are above a line, and the donut's names are beside it.",
            "The donut is left out for screen readers here, as the rows beside it say the same: `AutomationProperties.SetIsInAccessibleTree(donut, false)`."
        ])
    {
        MoreSources = ["ShopSales.cs"]
    };

    private const double TwoBaristas = 38; // orders in an hour
    private const double MaximumWidth = 640;
    private const int DaysInWeek = 7;

    private static readonly Color EarlierColor = Color.FromArgb("#94A3B8");
    private static readonly Color BusyColor = Color.FromArgb("#F47230");
    private static readonly Color UpColor = Color.FromArgb("#1B7F3B");
    private static readonly Color DownColor = Color.FromArgb("#B42318");
    private static readonly SkUiFontFeatures Tabular = [SkUiFontFeature.TabularFigures];
    private static readonly SkUiChartStyle ChartLook = SkUiChartStyle.Default with
    {
        FontFamily = SampleFonts.Regular, LabelFontSize = 11, TextColor = SampleColors.Caption, SurfaceColor = SampleColors.Surface
    };

    private readonly SalesPeriod[] _periods;
    private readonly SkUiLabel _headlineCaption = Caption();
    private readonly SkUiLabel _headline = Number(34);
    private readonly SkUiLabel _headlineChange = new() { FontFamily = SampleFonts.Semibold, FontSize = 13 };
    private readonly SkUiChart _revenue;
    private readonly SkUiChartSeries _revenueNow;
    private readonly SkUiChartSeries _revenueBefore;
    private readonly Tile _orders = new("Orders");
    private readonly Tile _averageOrder = new("Avg. order");
    private readonly Tile _guests = new("New guests");
    private readonly SkUiChartSeries _hours;
    private readonly SkUiLabel _hoursText = Caption();
    private readonly SkUiDonutChart _products;
    private readonly SkUiLabel _productsTotal = Number(17);
    private readonly SkUiVerticalStackLayout _productRows = new() { Spacing = 10, VerticalOptions = LayoutOptions.Center };
    private SalesPeriod _period;

    public SalesDashboardSample() : base(Info)
    {
        var sales = new ShopSales(DateTime.Today);
        _periods = [sales.GetWeeks(1), sales.GetWeeks(4), sales.GetYear()];
        _period = _periods[0];

        // The large number shows the chosen day, so this chart needs no tooltip.
        _revenueNow = new SkUiChartSeries { Kind = SkUiChartSeriesKind.Area, Color = SampleColors.Accent, StrokeWidth = 2.5, YValue = static item => ((SalesPoint)item).Revenue };
        _revenueBefore = new SkUiChartSeries { Color = EarlierColor, StrokeWidth = 1.5, YValue = static item => ((SalesPoint)item).RevenueBefore };
        _revenue = new SkUiChart { HeightRequest = 220, ChartStyle = ChartLook, ShowsLegend = true, IsTooltipEnabled = false };
        foreach (var series in new[] { _revenueBefore, _revenueNow })
        {
            series.XValue = static item => ((SalesPoint)item).Date.Ticks;
            _revenue.AddSeries(series);
        }
        _revenue.XAxis.Kind = SkUiChartAxisKind.DateTime;
        _revenue.YAxis.LabelText = static value => ShortMoney(value);
        _revenue.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SkUiChart.SelectedPoint))
                ShowHeadline();
        };

        _hours = new SkUiChartSeries
        {
            Name = "Orders", Kind = SkUiChartSeriesKind.Bar, Color = SampleColors.Accent, XText = static item => $"{((HourOrders)item).Hour}:00", YValue = static item => ((HourOrders)item).Orders,
            PointColor = static item => ((HourOrders)item).Orders > TwoBaristas ? BusyColor : null
        };
        var hours = new SkUiChart { HeightRequest = 180, ChartStyle = ChartLook }.AddSeries(_hours);
        hours.XAxis.Kind = SkUiChartAxisKind.Category;
        hours.YAxis.AddLine(new SkUiChartReferenceLine { Position = TwoBaristas, Text = "Two baristas", StrokeDashArray = [4, 3] });

        _products = new SkUiDonutChart
        {
            WidthRequest = 116, HeightRequest = 116, InnerRadius = 0.68, ChartStyle = ChartLook, SliceName = static item => ((ProductRevenue)item).Name,
            SliceValue = static item => ((ProductRevenue)item).Revenue, SliceColor = static item => ((ProductRevenue)item).Color
        };
        AutomationProperties.SetIsInAccessibleTree(_products, false); // the rows beside it say the same
        _productsTotal.MaximumWidthRequest = 70; // inside the ring
        _productsTotal.HorizontalOptions = _productsTotal.VerticalOptions = LayoutOptions.Center;

        var period = new SkUiSegmentedControl { SelectedIndex = 0 }.SetSegments("7 days", "4 weeks", "1 year");
        SemanticProperties.SetDescription(period, "Period");
        period.SelectionChanged += (_, _) => Show(_periods[Math.Max(0, period.SelectedIndex)]);

        SampleContent = new SkUiVerticalStackLayout
        {
            Spacing = 12,
            MaximumWidthRequest = MaximumWidth,
            Children =
            {
                period,
                Card(null, _headlineCaption, _headline, _headlineChange, _revenue),
                Tiles(_orders, _averageOrder, _guests),
                Card("Orders by hour", _hoursText, hours),
                Card("What sold", ProductsRow())
            }
        };
        Show(_period);
    }

    private void Show(SalesPeriod period)
    {
        _period = period;
        _revenue.SelectedPoint = null; // it was a day of the other period
        _revenueNow.Name = period.Name;
        _revenueBefore.Name = period.NameBefore;
        _revenue.XAxis.LabelFormat = period.LabelFormat;
        _revenue.XAxis.SetStep(period.Points.Count <= DaysInWeek ? TimeSpan.FromDays(1) : null); // every day of a week, else what suits the space
        _revenueNow.ItemsSource = _revenueBefore.ItemsSource = period.Points;
        ShowHeadline();

        _orders.Show(period.Orders, period.Orders.Value.ToString("N0"), period.Points.Select(static point => point.Orders));
        _averageOrder.Show(period.AverageOrder, $"${period.AverageOrder.Value:N2}", period.Points.Select(static point => point.AverageOrder));
        _guests.Show(period.Guests, period.Guests.Value.ToString("N0"), period.Points.Select(static point => point.Guests));

        _hours.ItemsSource = period.Hours;
        var busy = period.Hours.Count(static hour => hour.Orders > TwoBaristas);
        _hoursText.Text = busy switch
        {
            0 => "On an average day, two baristas are enough",
            1 => "On an average day, one hour needs a third barista",
            _ => $"On an average day, {busy} hours need a third barista"
        };

        _products.ItemsSource = period.Products;
        _productsTotal.Text = ShortMoney(period.Revenue.Value);
        _productRows.Children.Clear();
        foreach (var product in period.Products)
            _productRows.Children.Add(ProductRow(product, product.Revenue / period.Revenue.Value));
    }

    /// <summary>The chosen day, or the whole period, above the revenue chart.</summary>
    private void ShowHeadline()
    {
        var point = _revenue.SelectedPoint is { } chosen ? _period.Points[chosen.Index] : null;
        var revenue = point is null ? _period.Revenue : new Trend(point.Revenue, point.Revenue / point.RevenueBefore - 1);
        _headlineCaption.Text = point is null ? $"Revenue, {_period.Name.ToLower(CultureInfo.CurrentCulture)}" : point.Date.ToString(_period.DateFormat);
        _headline.Text = $"${revenue.Value:N0}";
        ShowChange(_headlineChange, revenue.Change, " than before");
    }

    private static void ShowChange(SkUiLabel label, double change, string than = "")
    {
        if (Math.Round(change, 2) == 0) // shown as 0 %
        {
            label.Text = than.Length == 0 ? "±0%" : "As much as before";
            label.TextColor = SampleColors.Caption;
            return;
        }
        var isUp = change > 0;
        label.Text = than.Length == 0 ? $"{(isUp ? "▲ +" : "▼ −")}{Math.Abs(change):P0}" : $"{(isUp ? "▲" : "▼")} {Math.Abs(change):P0} {(isUp ? "more" : "less")}{than}";
        label.TextColor = isUp ? UpColor : DownColor;
    }

    private static string ShortMoney(double value) => value switch
    {
        >= 100_000 => $"${value / 1000:0}k",
        >= 1000 => $"${value / 1000:0.#}k",
        _ => $"${value:0}"
    };

    private SkUiGrid ProductsRow()
    {
        var row = new SkUiGrid { ColumnSpacing = 16, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        row.Add(_products);
        row.Add(_productsTotal); // the same cell: over the donut
        row.Add(_productRows, 1);
        return row;
    }

    private static SkUiGrid ProductRow(ProductRevenue product, double share)
    {
        var row = new SkUiGrid { ColumnSpacing = 8, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        row.Add(new SkUiBorder { WidthRequest = 10, HeightRequest = 10, CornerRadius = 3, StrokeThickness = 0, BackgroundColor = product.Color, VerticalOptions = LayoutOptions.Center });
        row.Add(new SkUiLabel { Text = product.Name, FontFamily = SampleFonts.Regular, FontSize = 14, TextColor = SampleColors.Ink, LineBreakMode = LineBreakMode.TailTruncation }, 1);
        row.Add(new SkUiLabel { Text = $"{share:P0}", FontFamily = SampleFonts.Regular, FontSize = 14, TextColor = SampleColors.Caption, FontFeatures = Tabular }, 2);
        return row;
    }

    /// <summary>The tiles share the rows of one grid, so their texts and sparklines are level, and each row of texts has one size.</summary>
    private static SkUiGrid Tiles(params Tile[] tiles)
    {
        var grid = new SkUiGrid { ColumnSpacing = 10 };
        var sizes = tiles[0].Parts.Select(static _ => new SkUiTextFitGroup()).ToArray(); // one for each row
        foreach (var _ in sizes)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < tiles.Length; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var card = new SkUiBorder { BackgroundColor = SampleColors.Surface, Stroke = SampleColors.Border, StrokeThickness = 1, CornerRadius = 14 };
            grid.AddWithSpan(card, column: column, rowSpan: sizes.Length);
            for (var row = 0; row < sizes.Length; row++)
            {
                var part = tiles[column].Parts[row];
                if (part is SkUiLabel label)
                    label.FitGroup = sizes[row]; // where one has to shrink, all in the row do
                grid.Add(part, column, row);
            }
        }
        return grid;
    }

    private static SkUiBorder Card(string? title, params SkUiView[] parts)
    {
        var content = new SkUiVerticalStackLayout { Spacing = 4 };
        if (title is not null)
            content.Children.Add(new SkUiLabel { Text = title, FontFamily = SampleFonts.Semibold, FontSize = 16, TextColor = SampleColors.Ink });
        foreach (var part in parts)
        {
            if (part is SkUiChart or SkUiGrid)
                part.Margin = new Thickness(0, 8, 0, 0);
            content.Children.Add(part);
        }
        return new SkUiBorder { BackgroundColor = SampleColors.Surface, Stroke = SampleColors.Border, StrokeThickness = 1, CornerRadius = 14, Padding = new Thickness(16), Content = content };
    }

    private static SkUiLabel Caption() => new() { FontFamily = SampleFonts.Regular, FontSize = 13, TextColor = SampleColors.Caption };

    /// <summary>A number is never broken in two: it shrinks on a narrow phone or with large text.</summary>
    private static SkUiLabel Number(double size) => new()
    {
        FontFamily = SampleFonts.Semibold, FontSize = size, TextColor = SampleColors.Ink, FontFeatures = Tabular, LineBreakMode = LineBreakMode.TailTruncation, ShrinkToFit = true
    };

    /// <summary>A number with its change and the way it went.</summary>
    private sealed class Tile
    {
        private const double Inset = 12; // from the card's edge

        private readonly SkUiLabel _value = Number(19);
        private readonly SkUiLabel _change = new() { FontFamily = SampleFonts.Semibold, FontSize = 12, FontFeatures = Tabular };
        private readonly SkUiSparkline _sparkline = new() { HeightRequest = 28, Color = SampleColors.Accent, ShowsLastPoint = true };

        public Tile(string name)
        {
            var caption = new SkUiLabel { Text = name, FontFamily = SampleFonts.Regular, FontSize = 12, TextColor = SampleColors.Caption };
            foreach (var label in new[] { caption, _change })
                label.SetLineBreakMode(LineBreakMode.TailTruncation).SetShrinkToFit(true);
            caption.Margin = new Thickness(Inset, Inset, Inset, 0);
            _value.Margin = _change.Margin = new Thickness(Inset, 0);
            _sparkline.Margin = new Thickness(Inset, 6, Inset, Inset);
            Parts = [caption, _value, _change, _sparkline];
        }

        /// <summary>From top to bottom, one in each row of the grid.</summary>
        public IReadOnlyList<SkUiView> Parts { get; }

        public void Show(Trend trend, string text, IEnumerable<double> values)
        {
            _value.Text = text;
            ShowChange(_change, trend.Change);
            _sparkline.Values = [.. values];
        }
    }
}
