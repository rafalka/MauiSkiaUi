# SkUiRangeSlider

A slider with two thumbs that pick a range: a price filter, an age band, a time window. Core twin: `SkUiCoreRangeSlider` (1.20).

**MAUI counterpart:** none. Component libraries ship one (Syncfusion `SfRangeSlider`, Telerik `RadRangeSlider`, the Community Toolkit's `RangeSlider` in Xamarin days); SkiaUi's draws on the surface like [`SkUiSlider`](SkUiSlider.md).

## How it works

- **Values:** `RangeStart` and `RangeEnd` stay between `Minimum` and `Maximum`, at least `MinimumRange` apart, on steps of `Step` from `Minimum` (0: continuous). The maximum stays reachable when the last step stops short of it: it is a stop of its own (a value past the last step goes to the nearer of the two). A thumb set past the other one pushes it; when the pushed thumb reaches a limit, the moving one stops. A pushed thumb stays where it was pushed (it does not spring back when the other one returns). Each thumb keeps the value last asked for, so a thumb clamped by narrower limits comes back when they widen and XAML property order doesn't matter.
- **Input:** a drag moves the thumb nearest the touch, once it passes the touch slop (a drag across a horizontal range slider still scrolls the page around it). Thumbs on top of each other give the one that can move: the end at the minimum, the start at the maximum, otherwise by the side the drag goes. With `IsRangeDraggable`, a drag inside the range away from both thumbs moves the whole range, the start thumb on steps (at the top limit, as far as the width allows), keeping its width against the limits (also a width off the steps, as when the minimum range put the end on an off-step maximum). A tap moves the nearest thumb there, gliding (the value changes at once).
- **Vertical and right to left:** `Orientation="Vertical"` puts the minimum at the bottom; right-to-left layouts put a horizontal range slider's minimum at the right.
- **Keys:** with keyboard focus, the arrows move the active thumb by `Step` (else a twentieth of the range; up and the reading direction's forward arrow raise it), Page Up / Page Down by a tenth of the range (at least a step), Home / End to the limits. Tab into the control makes the start thumb active (Shift+Tab: the end thumb); Tab then moves to the end thumb and Shift+Tab back, before the focus leaves the control. With steps, a key moves to the farthest stop within its amount (at least the next one), so an off-step maximum is a stop both ways. The active thumb is drawn above the other one, and the look's focus ring surrounds it rather than the whole slider.
- **Screen readers:** the control is a group read with both values ("20 to 80", `SkUiStrings.RangeValueFormat`), and each thumb an adjustable element of its own (`SkUiStrings.RangeStartText` / `RangeEndText`, "Minimum" / "Maximum") with its range: swipe up and down (VoiceOver, TalkBack) or set its value (TalkBack, Narrator).
- **Drawing:** `SkUiLook.Current.DrawRangeSlider` with a `SkUiRangeSliderPaint` (both fractions, colors, each thumb's press amount, the focused thumb, enabled), in horizontal left-to-right coordinates like the slider's. The default look draws the slider's track and thumbs (or the Material 3 look's bar handles, `SliderStyle`), the range in `MinimumTrackColor`. Override with `RangeSliderPainter` or `DrawRangeSliderCore`, and the size with `MeasureRangeSlider` (default the slider's). Thumbs glide with the `SliderThumb` transition and the press halo fades with dragging.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change.

## How to use

```xml
<sk:SkUiRangeSlider Minimum="0" Maximum="500" Step="10" MinimumRange="50"
                    RangeStart="{Binding MinPrice}" RangeEnd="{Binding MaxPrice}" />
<sk:SkUiRangeSlider Orientation="Vertical" HeightRequest="200" IsRangeDraggable="True" />
```

```csharp
var slider = new SkUiCoreRangeSlider().SetMaximum(100).SetRangeStart(20).SetRangeEnd(70).SetMinimumRange(10);
slider.RangeChanged += (_, e) => Filter(e.NewStart, e.NewEnd);
```

## Key properties

`Minimum` (default 0), `Maximum` (1), `RangeStart` (0) and `RangeEnd` (1) (two-way), `MinimumRange` (0), `Step` (0), `Orientation`, `IsRangeDraggable` (`false`), `MinimumTrackColor` (between the thumbs; the accent), `MaximumTrackColor` (outside them), `ThumbColor` (the look's `DefaultSliderThumbColor`), `IsDragging`. Events: `RangeChanged` (`SkUiRangeChangedEventArgs`: old and new start and end, raised once when a push moves both), `DragStarted`, `DragCompleted`. Fluent: `SetMinimum`, `SetMaximum`, `SetRangeStart`, `SetRangeEnd`, `SetMinimumRange`, `SetStep`, `SetOrientation`, `SetIsRangeDraggable`, color setters. The Core twin has the same members.

## Related

[`SkUiSlider`](SkUiSlider.md) · [`SkUiRating`](SkUiRating.md) · Gallery: `RangeSliderDemoPage`, `CoreRangeSliderDemoPage`
