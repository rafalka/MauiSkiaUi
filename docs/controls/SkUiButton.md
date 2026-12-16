# SkUiButton

Drawn text button with intrinsic tap, command, rounded chrome, and visual states.

**MAUI counterpart:** [`Button`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/button)

## How it works

Extends [`SkUiLabel`](SkUiLabel.md). Background (fill, border and press feedback) is drawn by `SkUiLook.Current.DrawButton` with a `SkUiButtonPaint`; content is clipped to the same rounded path. Press feedback animates with the look's [transitions](../design/ControlLook.md#state-change-transitions-fr-26): the default look dims the fill (`PressEffect = Dim`) or spreads a ripple from the press point (`Ripple`), and `PressEffectColor` (1.22; MAUI's Android `Button.RippleColor`) colors them: the ripple, or a tint over the fill, which then keeps its color, both behind the text; a quick tap still shows its full press. `HandlesTap` is true. `Command.CanExecute` gates eligibility and Disabled visual state.


## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<sk:SkUiButton Text="Add observation" Command="{Binding AddCommand}"
               FillColor="#087F83" TextColor="White" CornerRadius="6" />
```

## Image and content layout

As MAUI's Button, a button can show an image beside its text: `ImageSource` (MAUI's `ImageSource`: files, `MauiImage` resources, `FontImageSource` glyphs, [`SkUiVectorImageSource` icons](SkUiImage.md#vector-icons), URIs, streams, through the [shared image loader and cache](SkUiImage.md)) placed by `ContentLayout`, MAUI's own `Button.ButtonContentLayout` (`Position`: `Left`, `Top`, `Right`, `Bottom`; `Spacing`, default 10 DIPs). XAML takes MAUI's markup: `ContentLayout="Top"`, `"Right, 20"`, `"20"` (left, 20 DIPs).

```xml
<sk:SkUiButton Text="Settings" ImageSource="settings.png" ContentLayout="Top, 8" />
<sk:SkUiButton Text="Add" ContentLayout="Left, 6">
  <sk:SkUiButton.ImageSource>
    <FontImageSource Glyph="+" FontFamily="OpenSansRegular" Size="20" Color="White" />
  </sk:SkUiButton.ImageSource>
</sk:SkUiButton>
```

What MAUI's buttons do on every platform:
- **Size:** the image keeps its intrinsic size (DIPs) and is scaled down uniformly (never up) to fit inside the `Padding`; the button measures image + spacing + text along the layout axis, the larger of the two across it. Beside the text (`Left`, `Right`) the image is fitted first and the text gets the width left; above or below it (`Top`, `Bottom`) the text's lines come first and the image gets the height left, so a button of fixed height shows both.
- **Placement:** image and text are one group, centered in the button (SkiaUi places the group by `HorizontalTextAlignment` / `VerticalTextAlignment`, centered by default); across the axis each is centered against the other. Without text the image is centered and there is no spacing.
- **Direction:** `Left` is the start side, so in right-to-left layouts the image sits on the right (as on Android and iOS). `Padding` does not swap sides: `Padding.Left` is on the left in both directions, with or without an image, as on MAUI's Android and iOS buttons.
- **Not tinted** by `TextColor` (a `FontImageSource` has its own `Color`); drawn under the press feedback and clipped to the corner radii with the text.
- **`ImageColor`** (SkiaUi 1.21, `Color?`, default `null`: drawn as it is) draws the image in one color: every pixel takes the color and keeps its alpha, so a monochrome icon (a PNG, a glyph, an SVG) follows the button's colors, as the toolkit's `IconTintColorBehavior` does. It is applied when the button is drawn, not when the image is decoded: changing it records the button again and never loads the image again (a decode-time `SkUiTintTransformation` would). A disabled button without a fill dims it with the text, at the look's `DisabledButtonContentOpacity`. An `SkUiVectorImageSource`'s own `Color` stays the way to color an SVG that uses `currentColor` and keeps its other colors. `SetImageColor` on both layers.

`SkUiCoreButton` has `ImageSource` (an `SkUiImageSource`), `ImageColor` and `ContentLayout` (`SetImageSource`, `SetImageColor`, `SetContentLayout`), drawn by the same layout engine.

The image's reference on the shared decoded-image cache is released when `ImageSource` changes or is cleared, and when the button is collected: nothing needs disposing.

## Key properties

Inherits Label text APIs (MAUI Button's `CharacterSpacing`, `TextTransform`, `LineBreakMode`, which defaults to `NoWrap` as in MAUI: text that does not fit is cut at the padding, from its start, plus the label's `MaxLines`, `LineHeight`, `TextDecorations`, a custom `LineBreaker`, and `ShrinkToFit` / `MinimumFontScale`, `AllowsTightening`, `GrowToFill` / `MaximumFontScale`: a title that does not fit gets tighter or smaller) and its rounded chrome: per-corner `CornerRadii`, and `CornerRadius` as in MAUI (an `int` that sets all four corners; use `CornerRadii` for fractional radii), both defaulting to the look's `DefaultButtonCornerRadius` (`SkUiCoreButton` has only `CornerRadii`, plus `SetCornerRadius(double)` for all four); `BorderColor`, `BorderWidth`. Adds `Command`, `CommandParameter`, `Clicked`, `Pressed`, `Released`, `IsPressed` (also MAUI's read-only `IsPressedProperty`, for triggers such as `<Trigger Property="IsPressed" Value="True">`), `FillColor`, `DisabledFillColor`, `ImageSource`, `ImageColor`, `ContentLayout`. As in MAUI, a tap raises `Pressed`, `Released`, then `Clicked`; a cancelled press (a scroll took over, the pointer left) raises `Released` without `Clicked`. A press also ends that way when the command's `CanExecute` turns `false` during it, on both layers.

## Disabled buttons

A button is disabled while `IsEnabled` is `false` (on it or an ancestor) or its `Command` cannot execute. It then draws, as MAUI draws a disabled button's background:

- **What the app set, as set:** a `Background` or a `FillColor` (also from a style or a `Disabled` visual state's setter), so a design's disabled colors come from the app, as in MAUI.
- **The scheme's default fill** (`ButtonBackground`, when neither is set) turns into the color scheme's `Disabled` color.
- **No fill** (a transparent fill or background: a text button, an iOS system button) stays without one; the text and image are drawn at the look's `DisabledButtonContentOpacity` (0.38 by default) instead of getting a grey box.
- **`DisabledFillColor`** (`Color?`, `null` by default) replaces all of these while disabled; the content is then drawn as set (`Transparent` for a text button whose disabled text color comes from a `Disabled` visual state).

```xml
<!-- MAUI's way works unchanged -->
<sk:SkUiButton Text="Save" FillColor="{StaticResource Primary}">
  <VisualStateManager.VisualStateGroups>
    <VisualStateGroup x:Name="CommonStates">
      <VisualState x:Name="Normal" />
      <VisualState x:Name="Disabled">
        <VisualState.Setters>
          <Setter Property="FillColor" Value="{StaticResource Gray200}" />
          <Setter Property="TextColor" Value="{StaticResource Gray500}" />
        </VisualState.Setters>
      </VisualState>
    </VisualStateGroup>
  </VisualStateManager.VisualStateGroups>
</sk:SkUiButton>

<!-- Or one property -->
<sk:SkUiButton Text="Save" FillColor="{StaticResource Primary}" DisabledFillColor="{StaticResource Gray200}" />
```

`SkUiCoreButton` follows the same rule (`SetDisabledFillColor`); a fill color it gets from `SetFillColor` counts as set, also the scheme's own.

## Differences from MAUI Button

| Topic | SkiaUi |
| --- | --- |
| Image + text content | `ImageSource` + `ContentLayout` as MAUI (above); the group follows the text alignments, which MAUI's Button does not have |
| Hit region | Rectangular arranged bounds (corners outside the round fill still hit) |
| `TappedCommand` vs `Command` | On tap, only `Command` runs (plus `Clicked` / `Tapped` event). Do not rely on both commands. |
| Chrome | `FillColor`; a `Background` (solid or gradient) overrides it. Defaults, read when the button draws, so they follow a later change of `SkUiColorScheme.Current` (Core twin too): the color scheme's `ButtonBackground`, `ButtonForeground` (`TextColor`) and `ButtonBorder` (`BorderColor`), drawn `SkUiLook.DefaultButtonBorderWidth` wide (`BorderWidth`; the border does not change the size): white on the accent by default, a system button's tinted text without a fill in the iOS and Mac schemes, Fluent's light standard button with a 1 epx border in the Windows scheme and look. Gradients reach the look as `SkUiButtonPaint.FillPaint` (`Fill` then holds the stops averaged, for looks that draw colors only); the default look dims them when pressed. An opaque fill casts the `Shadow` from the rounded chrome |
| Minimum height | While `MinimumHeightRequest` is unset, the look's `DefaultButtonMinimumHeight` (44; 36 on iOS and Android, 35 on the Mac, 32 on Windows). A subclass sets its own with `protected override double DefaultMinimumHeight`, as it sets `DefaultCornerRadius` and `DefaultPadding`; a `MinimumHeightRequest` from a style or set locally still wins. `SkUiCoreButton` the same, until `SetMinimumHeight` |
| Visual states | MAUI's: `Normal`, `PointerOver` (hover), `Pressed`, `Disabled` (also when the command cannot execute), `Focused` / `Unfocused` |
| Disabled | The fill the app set, as MAUI; the scheme's default fill turns into its `Disabled` color, a button without a fill dims its content; `DisabledFillColor` beyond MAUI ([above](#disabled-buttons)) |
| Keyboard and screen readers | A button element named by its text (or `SemanticProperties.Description`; an image-only button needs one); Space / Enter and a screen reader's double tap raise `Clicked` and run the command, without `Pressed` / `Released` (as native buttons activated by assistive technology) |

## Related

Gallery: `ButtonDemoPage`

Badges: a count or a dot on the button, on its image with `Anchor="Image"`: [SkUiBadge.md](SkUiBadge.md).
