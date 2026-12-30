# SkUiSparkline

A small line, area or row of bars without axes, to show how the number beside it came about, on both layers (`SkUiSparkline`, `SkUiCoreSparkline`, 1.23). It is part of the package **`SkiaUi.Maui.Charts`** (namespace `MauiSkiaUi.Charts`), like [`SkUiChart`](SkUiChart.md).

**Preview API:** names and types of the package can still change in 1.24.

**MAUI counterpart:** none.

```xml
<sk:SkUiHorizontalStackLayout Spacing="8">
    <sk:SkUiLabel Text="{Binding Price}" />
    <charts:SkUiSparkline Values="{Binding Prices}" ShowsLastPoint="True" WidthRequest="80" />
</sk:SkUiHorizontalStackLayout>
```

```csharp
var sparkline = new SkUiCoreSparkline().SetValues(prices).SetKind(SkUiSparklineKind.Bar);
```

## How it works

- **Values:** `Values` is any `IReadOnlyList<double>`, drawn evenly spaced; `NaN` is a gap, and a value between two gaps a dot as wide as the line (with `ShowsLastPoint`, as large as the last one's). An `ObservableCollection` is followed; after changing another list call `RefreshData()`. Values are read when they are drawn, so many changes before a frame cost one pass, and none of them costs a layout.
- **Scale:** a line uses the whole height, from its lowest to its highest value. Areas and bars start from zero, so their heights can be compared.
- **Size:** it fills the width it gets (100 DIPs where there is no limit) and is 32 DIPs high, or as high as `HeightRequest` says.
- **In lists:** it is light enough for one in every row. New values are drawn at once, without a transition.
- **Right to left:** mirrored, so the last value is at the left.
- **Screen readers** pass over it, as the number beside it says more. Set `SemanticProperties.Description` to have it read.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## Key properties

`Values` (`null`), `Kind` (`Line`; `Area`, `Bar`), `Color` (`null`: the first series color of a chart, for the color scheme), `StrokeWidth` (1.5), `ShowsLastPoint` (`false`: a dot at the last value of a line or area, four times as wide as the line where there is room).

## Related

[`SkUiChart`](SkUiChart.md) · [`SkUiDonutChart`](SkUiDonutChart.md) · [`SkUiStackedBar`](SkUiStackedBar.md) · Gallery: `SparklineDemoPage`
