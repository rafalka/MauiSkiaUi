# SkiaUi.Maui.Charts

Drawn charts for [SkiaUi.Maui](https://www.nuget.org/packages/SkiaUi.Maui/): line, area, bar and stacked bar series with axes, a legend and a tooltip, donuts and sparklines.

**Preview API:** the names and types of this package can still change in 1.24. SkiaUi.Maui itself keeps its 1.x compatibility.

## Use

`SkUiChart` is a view like any other `SkUi*` control: put it in a SkiaUi layout, in XAML or in code. Its series are its children.

```xml
<charts:SkUiChart xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts" ShowsLegend="True" HeightRequest="240">
    <charts:SkUiChart.XAxis>
        <charts:SkUiChartAxis Kind="Category" />
    </charts:SkUiChart.XAxis>
    <charts:SkUiChart.YAxis>
        <charts:SkUiChartAxis Title="Orders" LabelFormat="N0">
            <charts:SkUiChartReferenceLine Position="{Binding Goal}" Text="Goal" StrokeDashArray="4,3" />
        </charts:SkUiChartAxis>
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

`SkUiSparkline` (`SkUiCoreSparkline`) is a small line, area or bars without axes, for the rows of a list: `<charts:SkUiSparkline Values="{Binding Prices}" ShowsLastPoint="True" WidthRequest="80" />`.

`SkUiDonutChart` (`SkUiCoreDonutChart`) shows the parts of a whole as a ring, or a pie with `InnerRadius="0"`: `<charts:SkUiDonutChart ItemsSource="{Binding States}" ValueBinding="{Binding Count}" NameBinding="{Binding Name}" WidthRequest="80" HeightRequest="80" />`.

- **Data:** `ItemsSource` takes any collection. Say where x and y are with functions (`XValue`, `YValue`, and `XText` for names; the fastest, and safe to trim) or bindings (`XBinding`, `YBinding`). A list of numbers needs neither. The values are copied when the collection changes; after changing items themselves, call `RefreshData()`. `NaN` leaves a gap.
- **Axes:** `Numeric`, `DateTime` or `Category` for x. The ends and the ticks fit the data and the space, or set `Minimum`, `Maximum`, `Step` and `LabelFormat` (`LabelText` for texts of your own). With a `LabelAngle` the x labels are turned when they do not all fit.
- **Reference lines:** a `SkUiChartReferenceLine` in an axis's `Lines` marks a goal, a limit or today, with a text.
- **Choosing a point:** a tap, a touch and hold that can go on as a drag, or the arrow keys, Home and End set `SelectedPoint` (bindable both ways) and raise `PointSelected`; `GetItem()` gives the point's item. The values there show in a tooltip, on `SkUiChart` also under a mouse; `IsTooltipEnabled` turns it off. A chart in a scroller or a carousel still scrolls.
- **Screen readers:** the chart is one element that names its series and steps through its points, reading "Mar: North 12, South 7". Set `SemanticProperties.Description` to say what it shows.
- **New values:** the series move to them in 250 ms (`SkUiChartStyle.TransitionDuration`; zero: at once). They jump when the system reduces motion, and with more points than the plot is wide.
- **Many points:** a line keeps the lowest and highest value of each unit of its width, so 10,000 points look the same and draw fast.
- **Colors:** the default colors, for light and dark, were checked for color blindness. Some have less than 3:1 contrast with the background, so show the legend when there are several series. `ChartStyle` changes them, the font, bar widths and more; `SkUiChartSeries.Color` sets one, `PointColor` one per item.

More: [SkUiChart](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/controls/SkUiChart.md), [SkUiDonutChart](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/controls/SkUiDonutChart.md), [SkUiSparkline](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/controls/SkUiSparkline.md).
