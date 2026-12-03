# SkUiRating

A row of stars (or any shape) filled up to a value: a review score to pick, or one to show. Core twin: `SkUiCoreRating` (1.20).

**MAUI counterpart:** none. Component libraries ship one (Syncfusion `SfRating`, Telerik `RadRating`, the Community Toolkit's `RatingView`); SkiaUi's draws on the surface.

## How it works

- **Value:** `Value` stays between 0 and `Maximum` (the number of items), on the steps of `Precision`: `Full` (whole items, rounding halves up), `Half` or `Exact` (any value, drawn as a partial fill). The value last asked for is kept, so a value clamped by a smaller `Maximum` or rounded by a coarser `Precision` comes back when they allow it, and XAML property order doesn't matter.
- **Input:** a tap or a drag along the items picks the value under the touch: the item under it whole (`Full`), its first or second half (`Half`), or up to the touch (`Exact`). A touch in the gap between items counts the item before it whole. Right to left counts from the right. `IsReadOnly` shows the value and takes no input (taps and drags go to the views around it) and no keyboard focus.
- **Keys and screen readers:** a slider element with a range of 0 to `Maximum`, read as "3.5 of 5" (`SkUiStrings.RatingValueFormat`). The arrows (with keyboard focus), swipes up and down (VoiceOver, TalkBack) and increment / decrement step by the precision (0.1 for `Exact`); Page Up / Page Down step a whole item; Home / End go to 0 and `Maximum`; TalkBack and Narrator can set the value. A read-only rating is read without the actions.
- **Drawing:** items of `ItemSize` DIPs (default 24), `Spacing` apart (4), centered across the control's height. Each goes through `SkUiLook.Current.DrawRatingItem` with a `SkUiRatingItemPaint` (bounds, its fill fraction, colors, direction, enabled, the shape): the default draws the empty shape in `EmptyColor`, then the filled part clipped to the fill from the reading start in `FilledColor`. The default shape is the look's star (`CreateRatingStar`); `Shape` fits any geometry into each item's square, keeping its proportions. Override with `RatingItemPainter` or `DrawRatingItemCore`. Colors default to the look's `DefaultRatingFilledColor` (the accent) and `DefaultRatingEmptyColor`.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## How to use

```xml
<sk:SkUiRating Value="{Binding Stars}" Precision="Half" FilledColor="Orange" />
<sk:SkUiRating Value="4.3" Precision="Exact" IsReadOnly="True" ItemSize="16" Spacing="2" />
```

```csharp
var rating = new SkUiCoreRating().SetMaximum(10).SetPrecision(SkUiRatingPrecision.Half).SetValue(7.5);
```

## Key properties

`Value` (default 0; two-way), `Maximum` (5; at least 1), `Precision` (`Full`), `IsReadOnly` (`false`), `ItemSize` (24), `Spacing` (4), `Shape` (MAUI `Geometry?` on the SkUi layer, `PathF?` on Core; `null` the look's star), `FilledColor`, `EmptyColor`. Event: `ValueChanged` (MAUI `ValueChangedEventArgs`). Fluent: `SetRatingValue` (not `SetValue`, which is `BindableObject`'s; Core: `SetValue`), `SetMaximum`, `SetPrecision`, `SetIsReadOnly`, `SetItemSize`, `SetSpacing`, `SetShape`, color setters.

## Related

[`SkUiRangeSlider`](SkUiRangeSlider.md) · [`SkUiSlider`](SkUiSlider.md) · Gallery: `RatingDemoPage`, `CoreRangeSliderDemoPage`
