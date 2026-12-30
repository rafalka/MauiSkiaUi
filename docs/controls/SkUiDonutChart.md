# SkUiDonutChart

A ring with a slice per item, for the parts of a whole, or a pie, on both layers (`SkUiDonutChart`, `SkUiCoreDonutChart`, 1.23). It is part of the package **`SkiaUi.Maui.Charts`** (namespace `MauiSkiaUi.Charts`), like [`SkUiChart`](SkUiChart.md).

**Preview API:** names and types of the package can still change in 1.24.

**MAUI counterpart:** none.

```xml
<charts:SkUiDonutChart ItemsSource="{Binding States}" ValueBinding="{Binding Count}" NameBinding="{Binding Name}"
                       ColorBinding="{Binding Color}" WidthRequest="80" HeightRequest="80" />
```

```csharp
var donut = new SkUiCoreDonutChart().SetItemsSource(states)
    .SetSliceValue(item => ((State)item).Count).SetSliceName(item => ((State)item).Name);
```

## How it works

- **Items:** any collection, one slice each, clockwise from `StartAngle`. Values, names and colors come from functions (`SliceValue`, `SliceName`, `SliceColor`; the fastest, and safe to trim) or bindings (`ValueBinding`, `NameBinding`, `ColorBinding`). A list of numbers needs none. A collection that tells of its changes is followed; after changing items themselves call `RefreshData()`.
- **Values** are compared with each other, so they need not add up to anything. What is not above zero has no slice; when none is, a faint ring stays. New values are drawn at once.
- **Colors:** without a color a slice has the next of `ChartStyle`'s `SeriesColors`: eight that were checked for color blindness, then they start over. Put many small parts together as "Other".
- **Names are not drawn.** Show beside it which color means what. The hole is free: put a text over it in a `SkUiGrid`.
- **Size:** as large as fits in the middle of its space, 100 DIPs by itself.
- **Taps:** `Tapped` and MAUI's gesture recognizers work on the whole control; a slice cannot be chosen.
- **Right to left:** it is not mirrored; a clock is not either.
- **Screen readers** read the names with their values: "Done 3, Open 5". Without names they pass over it. `SemanticProperties.Description` replaces the text.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## Key properties

`ItemsSource` (`null`), `InnerRadius` (0.6 of the radius; 0: a pie, less than 1), `StartAngle` (-90, the top; clockwise from 3 o'clock), `ChartStyle` (its `SeriesColors`, and `GridLineColor` for the ring without values), and the functions and bindings above.

## Related

[`SkUiChart`](SkUiChart.md) · [`SkUiProgressRing`](SkUiProgressRing.md) for one value of a maximum · [`SkUiStackedBar`](SkUiStackedBar.md) · Gallery: `DonutChartDemoPage`
