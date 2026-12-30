namespace MauiSkiaUi.Charts;

/// <summary>What the values of a <see cref="SkUiChartAxis"/> are.</summary>
public enum SkUiChartAxisKind
{
    /// <summary>Numbers.</summary>
    Numeric,
    /// <summary>Dates and times; as a number, a date is its <see cref="System.DateTime.Ticks"/>.</summary>
    DateTime,
    /// <summary>Names, in the order they first appear in the series. For the x axis; a y axis of this kind shows numbers.</summary>
    Category
}

/// <summary>How a <see cref="SkUiChartSeries"/> is drawn.</summary>
public enum SkUiChartSeriesKind
{
    /// <summary>A line through the points.</summary>
    Line,
    /// <summary>A line with the area between it and zero filled.</summary>
    Area,
    /// <summary>A bar per point; the bars of several series stand side by side.</summary>
    Bar,
    /// <summary>A bar per point, on top of the bars of the stacked series before it; negative values go down from zero.</summary>
    StackedBar
}

/// <summary>Where a chart's legend is.</summary>
public enum SkUiChartLegendPlacement
{
    /// <summary>Above the plot.</summary>
    Top,
    /// <summary>Below the plot.</summary>
    Bottom,
    /// <summary>Before the plot: left, or right in right-to-left layouts.</summary>
    Start,
    /// <summary>After the plot: right, or left in right-to-left layouts.</summary>
    End
}
