# SkiaUi.Maui.Charts

Drawn charts for [SkiaUi.Maui](https://www.nuget.org/packages/SkiaUi.Maui/): line, area, bar and stacked bar series with axes and a legend.

**Preview API:** the names and types of this package can still change in 1.24. SkiaUi.Maui itself keeps its 1.x compatibility.

## Use

`SkUiChart` is a view like any other `SkUi*` control: put it in a SkiaUi layout, in XAML or in code. Its series are its children.

```xml
<charts:SkUiChart xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts" ShowsLegend="True" HeightRequest="240">
    <charts:SkUiChart.XAxis>
        <charts:SkUiChartAxis Kind="Category" />
    </charts:SkUiChart.XAxis>
    <charts:SkUiChart.YAxis>
        <charts:SkUiChartAxis Title="Orders" LabelFormat="N0" />
    </charts:SkUiChart.YAxis>
    <charts:SkUiChartSeries Name="North" Kind="Bar" ItemsSource="{Binding North}" XBinding="{Binding Month}" YBinding="{Binding Orders}" />
    <charts:SkUiChartSeries Name="Average" ItemsSource="{Binding Average}" XBinding="{Binding Month}" YBinding="{Binding Orders}" />
</charts:SkUiChart>
```

```csharp
var chart = new SkUiChart().SetShowsLegend(true)
    .AddSeries(new SkUiChartSeries().SetName("North").SetItemsSource(days)
        .SetXValue(item => ((Day)item).Date.Ticks).SetYValue(item => ((Day)item).Orders));
chart.XAxis.SetKind(SkUiChartAxisKind.DateTime);
```

`SkUiCoreChart` is the same chart for a Core tree (`SkUiCoreHost`).

- **Data:** `ItemsSource` takes any collection. Say where x and y are with functions (`XValue`, `YValue`, and `XText` for names; the fastest, and safe to trim) or bindings (`XBinding`, `YBinding`). A list of numbers needs neither. The values are copied when the collection changes; after changing items themselves, call `RefreshData()`. `NaN` leaves a gap.
- **Axes:** `Numeric`, `DateTime` or `Category` for x. The ends and the ticks fit the data and the space, or set `Minimum`, `Maximum` and `LabelFormat`.
- **Many points:** a line keeps the lowest and highest value of each unit of its width, so 10,000 points look the same and draw fast.
- **Colors:** the default colors, for light and dark, were checked for color blindness. Some have less than 3:1 contrast with the background, so show the legend when there are several series. `ChartStyle` changes them, the font, bar widths and more; `SkUiChartSeries.Color` sets one.
