using System.Globalization;
using MauiSkiaUi.Charts;
using MauiSkiaUiSamples;
using MauiSkiaUiSamples.Samples.Controls.Dashboard;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The samples app's sales dashboard works as it describes: the headline follows the chosen point, and a period changes every chart.</summary>
[Collection(GlobalStateCollection.Name)]
public sealed class SalesDashboardSampleTests : IDisposable
{
    private const int Width = 380;
    private const int Height = 1500;

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    // Under the names the sample uses: a Linux runner has no font of its own to fall back to, and text would be 0 wide.
    private readonly IDisposable _regular = SkUiTestHelpers.UseBundledFont(SampleFonts.Regular);
    private readonly IDisposable _semibold = SkUiTestHelpers.UseBundledFont(SampleFonts.Semibold);

    public SalesDashboardSampleTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _semibold.Dispose();
        _regular.Dispose();
        _dispatcher.Dispose();
        _ui.Dispose();
    }

    private static IEnumerable<ISkUiView> Descendants(ISkUiView view)
    {
        yield return view;
        if (view is SkUiView node)
            foreach (var child in node.SkiaChildren)
                foreach (var descendant in Descendants(child))
                    yield return descendant;
    }

    [Fact]
    public void TheHeadlineFollowsThePointAndAPeriodChangesEveryChart()
    {
        var root = Assert.IsAssignableFrom<SkUiView>(new SalesDashboardSample().Content);
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        var charts = Descendants(root).OfType<SkUiChart>().ToArray();
        var (revenue, hours) = (charts[0], charts[1]);
        var donut = Descendants(root).OfType<SkUiDonutChart>().Single();
        string[] Texts() => [.. Descendants(root).OfType<SkUiLabel>().Select(label => label.Text ?? "")];
        SalesPoint[] Points() => [.. revenue.Series[1].ItemsSource!.Cast<SalesPoint>()];

        var week = Points();
        Assert.Equal(7, week.Length);
        Assert.Contains("Revenue, last 7 days", Texts());
        Assert.Contains($"${week.Sum(point => point.Revenue):N0}", Texts());

        revenue.SelectedPoint = new SkUiChartPoint(revenue.Series[1], 2);
        Assert.Contains(week[2].Date.ToString("dddd, d MMMM"), Texts());
        Assert.Contains($"${week[2].Revenue:N0}", Texts());

        var before = (hours.Series[0].ItemsSource, donut.ItemsSource);
        Descendants(root).OfType<SkUiSegmentedControl>().Single().SelectedIndex = 2;
        surface.Frame(16);
        Assert.Null(revenue.SelectedPoint); // it was a day of the week
        Assert.Equal(12, Points().Length);
        Assert.Contains("Revenue, last 12 months", Texts());
        Assert.NotSame(before.Item1, hours.Series[0].ItemsSource);
        Assert.NotSame(before.Item2, donut.ItemsSource);
        Assert.Equal(donut.ItemsSource!.Cast<ProductRevenue>().Select(product => product.Name), Texts().Where(text => text is "Coffee" or "Pastries" or "Lunch" or "Tea"));
    }

    /// <summary>On a narrow phone and with large system text (here: larger font sizes), in every period.</summary>
    [Theory]
    [InlineData(280, 1, 2)]
    [InlineData(320, 1, 2)]
    [InlineData(280, 1.3, 1)]
    [InlineData(320, 1.6, 0)]
    [InlineData(390, 2, 2)]
    public void TheTilesStayLevelAndTheirTextsWhole(int width, double textScale, int period)
    {
        var root = Assert.IsAssignableFrom<SkUiView>(new SalesDashboardSample().Content);
        using var surface = new SkUiTestSurface(root, width, Height);
        Descendants(root).OfType<SkUiSegmentedControl>().Single().SelectedIndex = period;
        foreach (var label in Descendants(root).OfType<SkUiLabel>())
            label.FontSize *= textScale;
        surface.Frame();

        var tiles = Descendants(root).OfType<SkUiGrid>().Single(grid => grid.Children.Any(static child => child is SkUiSparkline));
        var rows = tiles.Children.Cast<View>().Where(static part => part is not SkUiBorder).GroupBy(Grid.GetRow).OrderBy(static row => row.Key).ToArray();
        Assert.Equal(4, rows.Length); // the name, the number, the change and the sparkline
        Assert.All(rows, row => Assert.Equal(3, row.Count()));
        Assert.All(rows, row => Assert.Single(row.Select(static part => part.Frame.Top).Distinct()));
        var cards = tiles.Children.OfType<SkUiBorder>().ToArray(); // each behind its column, around all of its parts
        Assert.Equal(3, cards.Length);
        Assert.All(rows, row => Assert.All(row.OrderBy(Grid.GetColumn).Zip(cards), static pair => Assert.True(pair.Second.Frame.Contains(pair.First.Frame))));
        foreach (var row in rows.SkipLast(1))
        {
            var labels = row.Cast<SkUiLabel>().ToArray();
            Assert.Single(labels.Select(static label => label.FitGroup).Distinct());
            Assert.All(labels, label => Assert.InRange(label.DesiredSize.Height - label.Margin.VerticalThickness, 1, label.FontSize * 1.6)); // one line
        }
        Assert.Contains(rows[1], static number => ((SkUiLabel)number).FitGroup!.Scale < 1);
    }

    /// <summary>Also on the first and the last day of a month, and after a leap day.</summary>
    [Theory]
    [InlineData(2026, 12, 30)]
    [InlineData(2027, 1, 1)]
    [InlineData(2028, 2, 29)]
    [InlineData(2028, 3, 31)]
    public void ThePeriodsAreWholeAndComparedWithTheOneBefore(int year, int month, int day)
    {
        var today = new DateTime(year, month, day);
        var sales = new ShopSales(today);

        foreach (var weeks in new[] { 1, 4 })
        {
            var period = sales.GetWeeks(weeks);
            Assert.Equal(Enumerable.Range(0, weeks * 7).Select(index => today.AddDays(index + 1 - weeks * 7)), period.Points.Select(point => point.Date));
            Assert.Equal(period.Points.Sum(point => point.Revenue), period.Revenue.Value);
            Assert.Equal(period.Revenue.Value / period.Points.Sum(point => point.RevenueBefore) - 1, period.Revenue.Change, 1e-9);
        }
        var lastMonth = new DateTime(year, month, 1).AddMonths(-1);
        Assert.Equal(Enumerable.Range(0, 12).Select(index => lastMonth.AddMonths(index - 11)), sales.GetYear().Points.Select(point => point.Date));
        // An average day of a year is like one of the last weeks: the days of each period are counted right.
        Assert.InRange(sales.GetYear().Hours.Sum(hour => hour.Orders) / sales.GetWeeks(4).Hours.Sum(hour => hour.Orders), 0.75, 1.15);
        Assert.Equal(sales.GetWeeks(4).Revenue.Value, sales.GetWeeks(4).Products.Sum(product => product.Revenue), 3d);
    }
}
