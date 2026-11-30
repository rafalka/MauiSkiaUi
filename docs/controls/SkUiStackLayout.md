# SkUiStackLayout

A stack whose direction follows `Orientation`, as MAUI's `StackLayout`: vertical by default, laid out by MAUI's `VerticalStackLayoutManager` or `HorizontalStackLayoutManager`, and laid out again when the orientation changes at run time (1.19). `SkUiCoreStackLayout` is its Core twin.

**MAUI counterpart:** [`StackLayout`](https://learn.microsoft.com/dotnet/maui/user-interface/layouts/stacklayout)

## How it works

- `Orientation` (MAUI's `StackOrientation`, default `Vertical`) picks the layout manager; a change re-measures. An undefined value is ignored with a warning (`SetOrientation` throws).
- `Spacing` (default 0) is the gap between visible children, as MAUI's.
- Children, `Padding`, alignment and right-to-left flow work as on [`SkUiVerticalStackLayout`](SkUiVerticalStackLayout.md) and [`SkUiHorizontalStackLayout`](SkUiHorizontalStackLayout.md). Where the direction never changes, those two say so in the markup; this one is for pages that switch it (or keep MAUI's `StackLayout` as written).
- **Core:** `SkUiCoreStackLayout` (`Orientation` / `SetOrientation`, `Spacing` / `SetSpacing`) lays out as `SkUiCoreVerticalStackLayout` / `SkUiCoreHorizontalStackLayout` (the same code).

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<!-- Orientation can be bound: a view model's StackOrientation, or a value from a trigger or a visual state -->
<sk:SkUiStackLayout Orientation="Horizontal" Spacing="8">
  <sk:SkUiButton Text="A" />
  <sk:SkUiButton Text="B" />
</sk:SkUiStackLayout>
```

```csharp
var stack = new SkUiCoreStackLayout().SetOrientation(StackOrientation.Horizontal).SetSpacing(8);
stack.Add(new SkUiCoreLabel().SetText("A")).Add(new SkUiCoreLabel().SetText("B"));
```

## Key properties

`Orientation`, `Spacing`, `Children`, `Padding`.

## Related

Gallery: `StackLayoutDemoPage`
