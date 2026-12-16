# SkUiImageButton

Tappable image with command support, pressed/disabled tint, rounded corners, border and padding.

**MAUI counterpart:** [`ImageButton`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/imagebutton)

## How it works

Extends [`SkUiImage`](SkUiImage.md). Intrinsic tap; `Command.CanExecute` controls eligibility. `Pressed` / `Released` come before `Clicked`, as in MAUI; a cancelled press (e.g. a scroll took over) also raises `Released`. A press also ends that way when the command's `CanExecute` turns `false` during it, on both layers. The image is drawn inside `Padding` (which adds to the intrinsic size) and clipped to the per-corner `CornerRadii`; `CornerRadius` (an `int`, as in MAUI) sets all four and reads the top-left one, whichever of the two is set last wins. `SkUiCoreImageButton` has only `CornerRadii` (plus `SetCornerRadius(double)`). `BorderColor` / `BorderWidth` draw a rounded border inside the bounds, over the image and the tint. The `Background` (solid or gradient; `SkUiCoreNode.Background` on Core) fills the rounded bounds behind the image. Press / disabled feedback is drawn over the image by `SkUiLook.Current.DrawPressOverlay` with a `SkUiPressOverlayPaint` and animates with the look's [transitions](../design/ControlLook.md#state-change-transitions-fr-26): a dark tint fades in (`PressEffect = Dim`) or a ripple spreads from the press point (`Ripple`). `PressEffectColor` (1.22) sets the color of either. It goes over the image with its own opacity, so an opaque color hides the image while pressed; MAUI's Android `ImageButton.RippleColor` is drawn under it.


## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<sk:SkUiImageButton Source="earth.jpg" Command="{Binding OpenCommand}" CornerRadius="8"
                    Padding="4" BorderColor="#087F83" BorderWidth="2" />
```

## Key properties

All [Image APIs](SkUiImage.md#key-properties) (every source kind, the shared cache, `Transformations`, downsampling, animation) plus `Command`, `CommandParameter`, `Clicked`, `Pressed`, `Released`, `IsPressed` (also MAUI's read-only `IsPressedProperty`, for triggers), `CornerRadii`, `CornerRadius`, `BorderColor`, `BorderWidth`, `Padding`.

## Differences from MAUI ImageButton

| Topic | SkiaUi |
| --- | --- |
| Sources, caching, aspect | Same as [`SkUiImage`](SkUiImage.md): `MauiImage`, `FontImageSource`, HTTP(S), streams; shared memory / disk cache |
| `ImageColor` (SkiaUi 1.21) | `Color?`, default `null` (drawn as it is): the image in one color, each pixel keeping its alpha (a monochrome icon following the theme; the toolkit's `IconTintColorBehavior`). Applied when drawn: a change records the button again and never loads the image again. Both layers (`SetImageColor`); inherited from `SkUiImage` ([A color for the image](SkUiImage.md#a-color-for-the-image)) |
| Gestures | SkiaUi tap model only |
| Visual states | MAUI's: `Normal`, `PointerOver` (hover), `Pressed`, `Disabled` (also when the command cannot execute) |
| Disabled | The `Background` stays as set (also a `Disabled` visual state's), under the look's disabled tint; `DisabledFillColor` (`Color?`, Core `SetDisabledFillColor`) replaces it while disabled, as on [`SkUiButton`](SkUiButton.md#disabled-buttons) |

## Related

Gallery: `ImageButtonDemoPage`

Badges: a count or a dot on the button, on its image with `Anchor="Image"`: [SkUiBadge.md](SkUiBadge.md).
