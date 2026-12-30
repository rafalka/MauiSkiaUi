# SkUiChart

A drawn chart on both layers (`SkUiChart`, `SkUiCoreChart`, 1.23): line, area, bar and stacked bar series with axes, a legend and a tooltip. It lives in its own package, **`SkiaUi.Maui.Charts`** (namespace `MauiSkiaUi.Charts`), and needs no registration. For a small line beside a number, see [`SkUiSparkline`](SkUiSparkline.md).

**Preview API:** names and types of the package can still change in 1.24.

**MAUI counterpart:** none.

```xml
<charts:SkUiChart xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts"
                  ShowsLegend="True" HeightRequest="240" SelectedPoint="{Binding Selected}">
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
var chart = new SkUiCoreChart().SetShowsLegend(true)
    .SetXAxis(new SkUiChartAxis().SetKind(SkUiChartAxisKind.DateTime))
    .AddSeries(new SkUiChartSeries().SetName("North").SetItemsSource(days)
        .SetXValue(item => ((Day)item).Date.Ticks).SetYValue(item => ((Day)item).Orders));
```

`SkUiChart` is a `SkUiCoreHost` around a `SkUiCoreChart`, with the same members as bindable properties. It fills the width it gets and is 200 DIPs high unless you set `HeightRequest`. Its series and axes are its children: they have its binding context, resources and theme.

## Data

| `SkUiChartSeries` | Meaning |
| --- | --- |
| `ItemsSource` | Any collection. Its values are copied when it is set and when it tells of a change (`INotifyCollectionChanged`); after changing items themselves call `RefreshData()` |
| `XValue`, `YValue`, `XText` | Functions that read an item's x, y and category name. The fastest way, and safe to trim |
| `XBinding`, `YBinding` | The same as bindings, for XAML. A date, a number or a text that is one works; x is the name on a category axis |
| `Kind` | `Line` (default), `Area`, `Bar`, `StackedBar`. A chart can mix them |
| `Name`, `Color`, `StrokeWidth` (2), `ShowsMarkers`, `IsSmooth` | How it looks. Without a color it takes the next one of the style's |

- A list of numbers needs neither functions nor bindings: x is the place in the list.
- `NaN` (or `null`) leaves a gap in a line. A point between two gaps shows as a dot.
- Bars and areas start from zero, so the y axis includes it. Stacked bars add up at the same x, below zero downwards.
- **Many points:** a line keeps the lowest and highest value of each DIP of its width, so 10,000 points look the same and draw fast. This needs ascending x values.

## Axes

`XAxis` and `YAxis` are `SkUiChartAxis`: `Kind` (`Numeric`, and for x also `DateTime` and `Category`), `Minimum`, `Maximum`, `Title`, `LabelFormat` and `ShowsGridLines` (`null`: along the y axis only). Ends and ticks fit the data and the space; labels that have no room are left out. On a date axis the values are `DateTime.Ticks`. In right-to-left layouts the chart is mirrored.

## Choosing a point

`SelectedPoint` (two-way) is a `SkUiChartPoint`: the series and the item's `Index`; `GetItem()` returns the item. `PointSelected` is raised when the user chose one.

- **Touch and mouse:** a tap chooses the point nearest along the x axis; another tap on it clears the choice. A drag along the plot moves the choice; a drag up or down scrolls the page around.
- **Keyboard:** Tab reaches the chart, the arrows step from one x to the next, Home and End go to the ends, Enter starts or clears.
- **Tooltip:** `IsTooltipEnabled` (default `true`) shows the values of all series at the chosen point in a box beside it, on `SkUiChart` also under a resting mouse. A `SkUiCoreChart` in a host of its own has no hover tooltip.
- A point that is not in the data yet is kept and shown once it is. The choice goes with its series.

## Screen readers

The chart is one adjustable element. Its name is the y axis's title and the names of the series, its value the range of x; swiping up or down steps through the points and reads each one: "Mar: North 12, South 7". Set `SemanticProperties.Description` to say what the chart shows. A chart without any name reads as "Chart", which is not translated: give it a description.

## Style

`ChartStyle` is a `SkUiChartStyle`: an immutable record whose `null` colors come from the [color scheme](../design/ColorScheme.md). Copy `SkUiChartStyle.Default` with `with`: series colors, font, texts, grid and axis lines, tooltip, area opacity, marker size, bar widths, spacing and corners.

- The eight default colors, for light and dark, were checked for color blindness. Some have less than 3:1 contrast with the background, so show the legend (`ShowsLegend`, `LegendPlacement`) with two or more series.
- **New values** are animated for `TransitionDuration` (250 ms; zero: at once): each point moves from where it was. Not when the system reduces motion, and not with more points than the plot is wide.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## Not in it yet

Horizontal bars, pie, donut and gauge charts, a second y axis, pan and zoom, and labels on points.

## Related

[`SkUiSparkline`](SkUiSparkline.md) · [`SkUiStackedBar`](SkUiStackedBar.md) · Gallery: `ChartDemoPage`
