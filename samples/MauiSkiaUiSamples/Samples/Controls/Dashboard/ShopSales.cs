namespace MauiSkiaUiSamples.Samples.Controls.Dashboard;

/// <summary>A day or a month of the shop: what it sold, and what it took in the period before, for the comparison line.</summary>
public sealed record SalesPoint(DateTime Date, double Revenue, double Orders, double Guests, double RevenueBefore)
{
    public double AverageOrder => Revenue / Orders;
}

/// <summary>The orders in one hour of an average day.</summary>
public sealed record HourOrders(int Hour, double Orders);

/// <summary>What a kind of product brought in.</summary>
public sealed record ProductRevenue(string Name, double Revenue, Color Color);

/// <summary>A total and how much it changed since the period before (0.08: 8 % more).</summary>
public readonly record struct Trend(double Value, double Change);

/// <summary>Everything the dashboard shows of a period.</summary>
public sealed record SalesPeriod(string Name, string NameBefore, string LabelFormat, string DateFormat, IReadOnlyList<SalesPoint> Points,
    Trend Revenue, Trend Orders, Trend AverageOrder, Trend Guests, IReadOnlyList<HourOrders> Hours, IReadOnlyList<ProductRevenue> Products);

/// <summary>Two years of made-up sales of a coffee shop, the same on every run, and the periods the dashboard shows of them.</summary>
public sealed class ShopSales
{
    private const int FirstHour = 7;
    private const int Months = 12;
    private const int DaysInWeek = 7;

    // The part of a day's orders in each hour from 7:00: the way to work, and lunch.
    private static readonly double[] HourShares = [0.06, 0.14, 0.12, 0.09, 0.08, 0.12, 0.10, 0.07, 0.08, 0.07, 0.04, 0.03];
    private static readonly double[] WeekdayFactors = [1.28, 0.86, 0.9, 0.96, 1, 1.16, 1.34]; // from Sunday

    // Told apart by their neighbors in the ring also with color blindness.
    private static readonly (string Name, Color Color)[] Products =
    [
        ("Coffee", SampleColors.Accent), ("Pastries", Color.FromArgb("#F47230")), ("Lunch", Color.FromArgb("#257DE0")), ("Tea", Color.FromArgb("#F2A600"))
    ];

    private readonly List<Day> _days = [];

    private sealed record Day(DateTime Date, double Revenue, double Orders, double Guests);

    /// <param name="today">The last day with sales.</param>
    public ShopSales(DateTime today)
    {
        var random = new Random(7);
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(-2 * Months);
        for (var date = first; date <= today; date = date.AddDays(1))
        {
            var growth = 1 + 0.28 * (date - first).TotalDays / (2 * 365);
            var season = 1 + 0.07 * Math.Cos((date.DayOfYear - 20) * 2 * Math.PI / 365); // hot drinks sell in winter
            var orders = Math.Round(238 * growth * season * WeekdayFactors[(int)date.DayOfWeek] * (0.92 + 0.16 * random.NextDouble()));
            var averageOrder = 5.1 + 0.4 * growth + 0.5 * random.NextDouble();
            _days.Add(new Day(date, Math.Round(orders * averageOrder), orders, Math.Round(orders * (0.1 + 0.05 * random.NextDouble()))));
        }
    }

    /// <summary>The last weeks, up to today: whole ones, so the days compared are the same days of the week.</summary>
    public SalesPeriod GetWeeks(int weeks)
    {
        var count = weeks * DaysInWeek;
        var isWeek = weeks == 1;
        var (now, before) = (_days[^count..], _days[^(2 * count)..^count]);
        return Create(isWeek ? "Last 7 days" : $"Last {weeks} weeks", isWeek ? "The 7 days before" : $"The {weeks} weeks before",
            isWeek ? "ddd" : "d MMM", "dddd, d MMMM", now, before, coffee: isWeek ? 0.5 : 0.53);
    }

    /// <summary>The last twelve whole months.</summary>
    public SalesPeriod GetYear()
    {
        var months = _days.GroupBy(day => new DateTime(day.Date.Year, day.Date.Month, 1))
            .Select(month => new Day(month.Key, month.Sum(day => day.Revenue), month.Sum(day => day.Orders), month.Sum(day => day.Guests))).ToList();
        months.RemoveAt(months.Count - 1); // this month is not over
        return Create("Last 12 months", "The 12 months before", "MMM", "MMMM yyyy", months[^Months..], months[^(2 * Months)..^Months], coffee: 0.56);
    }

    private SalesPeriod Create(string name, string nameBefore, string labelFormat, string dateFormat, List<Day> now, List<Day> before, double coffee)
    {
        var points = now.Zip(before, static (day, earlier) => new SalesPoint(day.Date, day.Revenue, day.Orders, day.Guests, earlier.Revenue)).ToArray();
        var (revenue, orders) = (now.Sum(day => day.Revenue), now.Sum(day => day.Orders));
        var (revenueBefore, ordersBefore) = (before.Sum(day => day.Revenue), before.Sum(day => day.Orders));
        var end = now[^1].Date >= _days[^1].Date ? _days[^1].Date.AddDays(1) : now[^1].Date.AddMonths(1);
        var ordersPerDay = orders / (end - now[0].Date).TotalDays;
        var shares = new[] { coffee, 0.24, 0.9 - coffee - 0.24, 0.1 };
        return new SalesPeriod(name, nameBefore, labelFormat, dateFormat, points,
            Compare(revenue, revenueBefore), Compare(orders, ordersBefore), Compare(revenue / orders, revenueBefore / ordersBefore),
            Compare(now.Sum(day => day.Guests), before.Sum(day => day.Guests)),
            [.. HourShares.Select((share, index) => new HourOrders(FirstHour + index, Math.Round(share * ordersPerDay)))],
            [.. Products.Select((product, index) => new ProductRevenue(product.Name, Math.Round(revenue * shares[index]), product.Color))]);

        static Trend Compare(double value, double earlier) => new(value, value / earlier - 1);
    }
}
