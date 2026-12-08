# SkUiFlexLayout

A drawn flex layout with MAUI's `FlexLayout` API: direction, wrapping, justification and alignment, and per-child grow, shrink, basis, order and self-alignment.

**MAUI counterpart:** [`FlexLayout`](https://learn.microsoft.com/dotnet/maui/user-interface/layouts/flexlayout)

## How it works

`SkUiFlexLayout` implements MAUI's `IFlexLayout` and is laid out by MAUI's public `FlexLayoutManager`, like the other SkUi layouts reuse MAUI's managers. MAUI's flex engine behind the manager (`Microsoft.Maui.Layouts.Flex.Item`) is internal, so SkiaUi carries a port of it (from dotnet/maui 10.0.101, MIT). The port keeps the algorithm unchanged and removes its per-pass allocations.

- Each child has one engine item. Items are rebuilt in child order when children change, and refreshed from the attached properties on every pass.
- Children are measured only in the measure pass (the engine's self-sizing callback). The arrange pass reuses their desired sizes, as in MAUI. The callback includes MAUI's fix for items measured wider than they are arranged (dotnet/maui#27520).
- Under an infinite constraint (inside a scroll view), shrinking and stretching are skipped on that axis, as in MAUI.
- RTL mirrors the frames like every drawn layout.

A headless test compares the frames with MAUI's own `FlexLayout` (children without margins, and leaving out the `Wrap="Reverse"` cases MAUI gets wrong, see [Differences](#differences-from-maui-flexlayout)) for every combination of `Direction`, `Wrap`, `JustifyContent`, `AlignItems` and `AlignContent`, with and without per-child properties, finite and infinite constraints. With `Wrap` on and `AlignItems="Stretch"` it compares only the main axis of the frames, and of the measured size when the cross axis is constrained: stretched children size their lines there, which MAUI's don't (see [Differences](#differences-from-maui-flexlayout)); hand-computed tests cover that cross axis.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<sk:SkUiFlexLayout Wrap="Wrap" JustifyContent="SpaceBetween" AlignItems="Center">
  <sk:SkUiLabel Text="Grows" sk:SkUiFlexLayout.Grow="1" />
  <sk:SkUiLabel Text="Fixed" sk:SkUiFlexLayout.Shrink="0" />
  <sk:SkUiLabel Text="Quarter" sk:SkUiFlexLayout.Basis="25%" />
  <sk:SkUiLabel Text="First" sk:SkUiFlexLayout.Order="-1" />
</sk:SkUiFlexLayout>
```

MAUI's own attached syntax (`FlexLayout.Grow="1"`) works too: the properties are the same objects.

```csharp
var flex = new SkUiFlexLayout { Direction = FlexDirection.Column, AlignItems = FlexAlignItems.Start };
SkUiFlexLayout.SetGrow(child, 1);
SkUiFlexLayout.SetAlignSelf(child, FlexAlignSelf.End);
```

## Key properties

| Property | Default | Notes |
| --- | --- | --- |
| `Direction` | `Row` | `Row`, `RowReverse`, `Column`, `ColumnReverse` |
| `Wrap` | `NoWrap` | `Wrap`, `Reverse` |
| `JustifyContent` | `Start` | Main-axis free space: `Center`, `End`, `SpaceBetween`, `SpaceAround`, `SpaceEvenly` |
| `AlignItems` | `Stretch` | Cross-axis alignment in a line |
| `AlignContent` | `Stretch` | Distribution of wrapped lines |
| `Position` | `Relative` | MAUI API parity; no effect on the layout (as in MAUI) |
| Attached `Order`, `Grow`, `Shrink`, `AlignSelf`, `Basis` | 0, 0, 1, `Auto`, `Auto` | MAUI's `FlexLayout.*Property` objects, exposed on `SkUiFlexLayout` too |

Each container property has a direct setter (`SetDirection`, `SetWrap`, ...). `GetFlexFrame(child)` returns the rectangle the child is arranged in, its margins included (its margin box).

## Differences from MAUI FlexLayout

- Children must be `ISkUiView`.
- MAUI shares a nested `FlexLayout`'s engine item with its parent. A nested `SkUiFlexLayout` is an ordinary child that measures itself.
- MAUI applies a 0.1 DIP wrap tolerance only on Android and Windows. Drawn layouts apply it on every platform, so a row that fits on one platform fits on all.
- An explicit `WidthRequest` / `HeightRequest` on a child still caps its arranged frame, even when grow or basis give it more space (as in MAUI).
- Child margins count once, as in CSS flexbox (issue #184). MAUI counts a self-sized child's margins twice (its desired size includes them and the engine adds them again), takes them off twice from a child with a size request or a stretched child (so `HeightRequest="32"` with a bottom margin of 8 is arranged 24 high), leaves the last line's margins out of the measured size, and centers (`AlignItems="Center"`) with the whole margin difference instead of half of it. `GetFlexFrame` returns the margin box, the rectangle the child is arranged in.
- In a wrapping layout, a stretched child's own cross size (height in a row) counts toward its line, as CSS's hypothetical cross size, and the child is then stretched to the line minus its margins. MAUI drops it, so lines of stretched children get the free cross space in equal parts (`AlignContent="Stretch"`, a 40-high child among 24-high ones arranged 32 high) or are 0 high (other `AlignContent` values, every child 0 high and every line at the top).
- `Wrap="Reverse"` stacks the lines from the end of the cross axis, the first line last, and keeps them inside the layout when they fit. MAUI stacks them into negative positions when the cross axis is unconstrained (in a vertical stack or scroll view for a row), so the layout measures 0 and its lines are drawn above it; and with `AlignContent="Stretch"` it places a stretched child (no cross size, `AlignItems="Stretch"`) past its line, the first line below the layout. A child with a cross size keeps its offset from its line's end edge, as in MAUI, so a stretched line grows toward the start. Lines that need more cross space than the layout has (wrapped stretched children size their lines) overflow past its start, as CSS's `wrap-reverse` does; with `Wrap="Wrap"` they overflow past its end.

## Related

Gallery: `FlexLayoutDemoPage` (side by side with MAUI's `FlexLayout`). For simple chip rows with fixed gaps see [SkUiWrapLayout](SkUiWrapLayout.md).
