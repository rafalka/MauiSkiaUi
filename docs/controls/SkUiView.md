# SkUiView

Base class for every Skia-drawn SkiaUi node. Implements [`ISkUiView`](../../MauiSkiaUi/ISkUiView.cs) (`IView` + `Paint` + `Touch`).

**MAUI counterpart:** none (SkiaUi infrastructure). Closest concepts: MAUI [`View`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/view) for layout properties.

## How it works

`SkUiView` owns handler-independent measure/arrange caching, Background → Content → Overlay paint (`PaintBackground` / `PaintOverlay` delegates for chrome; virtual `OnPaintContent` for structure), render transforms (translation/rotation/scale, and MAUI's `RotationX` / `RotationY` as a turn in perspective since 1.19, with taps mapped through it), opacity, opt-in clipping (`ClipToBounds`: on for leaves, off for layouts / content hosts, as in MAUI), tap participation, render-thread `AnimateAsync`, and access to the shared UI-thread [`SkUiAnimationClock`](../design/Architecture.md#animation). Surfaces composite retained per-node pictures ([RenderingPipeline.md](../design/RenderingPipeline.md)). A custom MAUI handler creates a Skia surface only when the view is **standalone** in the MAUI tree.


## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **User input writes back:** controls write what the user changes to their bindable properties (two-way by default where MAUI's are). User and derived changes (a tap, a drag, typing, a picker choice, a value clamped to a new range) are written as handler values, as MAUI's controls write them: two-way bindings get them, and the next value from a one-way binding, a style or the app replaces them, so a one-way binding (from a computed, read-only view-model property) keeps applying after the user changes the control.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers, so gesture XAML ports unchanged; drag and drop and platform behaviors such as `TouchBehavior` are not run and are reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

Usually subclass or use a concrete control. Standalone leaf example:

```xml
<sk:SkUiBox WidthRequest="80" HeightRequest="40" Color="Teal"
            HwAccelerated="False" />
```

```csharp
var node = new SkUiLabel();
node.SetText("Hello").SetFontSize(18);
node.Tapped += (_, _) => { /* opt-in tap */ };
```

## Key APIs

| Member | Role |
| --- | --- |
| `HwAccelerated` | CLR property (not bindable). GPU vs software surface for standalone nodes. Set **before** handler creation. |
| `Tapped` / `TappedCommand` | Opt-in single tap |
| `DoubleTapped` / `LongPressed` / `Swiped` (+ commands), `PanUpdated`, `PinchUpdated` | Opt-in gestures (gesture arena) |
| `Gestures` | Custom recognizers (`SkUiPointerGestureRecognizer`, `SkUiPanGestureRecognizer` (`TouchPoints="2"`: a two-finger pan, beside the view's one-finger `PanUpdated`), …) |
| `IsPressed` | Shared press state for intrinsic controls |
| `Look` | A look for the view and its drawn descendants instead of `SkUiLook.Current` ([ControlLook.md](../design/ControlLook.md#resolution)) |
| `ColorScheme` | A color scheme for the view and its drawn descendants instead of `SkUiColorScheme.Current`: a light card in a dark page ([ColorScheme.md](../design/ColorScheme.md#per-tree-schemes)); Core nodes: `SetColorScheme`. An `SkUiThemeColorScheme` follows the app's light / dark theme ([how](../design/ColorScheme.md#a-tree-that-follows-the-app-theme)) |
| `EffectiveLook` / `EffectiveColorScheme`, `OnEffectiveLookChanged` | The look and scheme the view draws with (its own, an ancestor's or the app's), and a protected hook called when they may have changed: for controls that build child views or values from them |
| `ShowsPressEffect` | Draws the look's press feedback (dim or ripple) over the view and its children while pressed, clipped to its rounded shape; for cards and composite buttons with a `Tapped` / `TappedCommand` handler ([transitions](../design/ControlLook.md#state-change-transitions-fr-26)) |
| `BackdropBlurRadius`, `BackdropTint` | Blur what is drawn behind the view, inside its rounded shape, and fill a tint over the blur ([Backdrop blur](#backdrop-blur)); `0` / `null` by default. Composited; a nearly opaque fill on software surfaces and with reduced transparency (`SkUiTransparency`). Core: `SetBackdropBlurRadius`, `SetBackdropTint`. SkiaUi extension (1.21) |
| `PressedScale` | The scale the view and its children shrink to while pressed (0.97 for a card), about the anchor, with the look's press and release transitions; `-1` (default): the look's `PressedScale` (1, none, in the built-in looks). Shown whenever the view is pressed, with or without `ShowsPressEffect`, on top of its overlay or fade; composited (no re-record), multiplies `Scale`; none with reduced motion. Core: `SetPressedScale`. SkiaUi extension (1.18) |
| `HitSlop` / `MinimumTouchTargetSize` | Grow the area the view is pressed in (DIPs per side; the smallest size it is pressed in, 44 or 48), not its layout or drawing. A slop takes the press where nothing, or only a container of the view (its row, a scroller), is under the finger; an exact hit on another view wins, its containers' clips cut it, the nearest of two wins. Taps released inside it count; screen readers' frame grows with it. Core: `SetHitSlop`, `SetMinimumTouchTargetSize`. SkiaUi extension (1.18) |
| `PressFeedback` | How `ShowsPressEffect` shows the press: `Overlay` (default, the look's dim or ripple) or `Fade`: the view and its children fade to the look's `PressedContentOpacity` (0.4), as iOS icon buttons do, which shows on dark content (a dark glyph) where the dark tint hardly does. Composited: the fade's frames re-record nothing, and it multiplies `Opacity`. SkiaUi extension |
| `PressEffectColor` | The color of the press feedback: a button's, an image button's or a chip's own, and that of `ShowsPressEffect`; `null` (default): the look's. A rippling look draws the ripple in it, another one fades a tint of it in. Its own opacity is used: a button draws it behind its text, the others over their content, which an opaque color hides while pressed (give it some transparency, e.g. `"#40FF0000"`). `PressFeedback="Fade"` draws nothing, so it ignores it. Toggles, steppers, pickers and text fields draw their own presses. Core: `SetPressEffectColor`. SkiaUi extension (1.22) |
| `StartUpdating` / `EndUpdating` | Coalesce invalidation |
| `InvalidatePaint` | Re-record this node's content (not its children) without remeasure. Transform / opacity / offset changes need no call: they are composite-time |
| `ClipToBounds` | Clip content, children and overlay to the arranged rect. Defaults: `true` for leaves, `false` for `SkUiLayout` / `SkUiContentView` / `SkUiCoreHost`. Containers also have it under MAUI's name, `IsClippedToBounds` |
| `CascadeInputTransparent` (containers) | MAUI's: `true` (the default) makes `InputTransparent` cover the subtree; `false` only the container, whose children still take pointers and focus |
| `AnimateAsync(property, to, length, easing)` | Animates `Opacity`, translation, `Rotation` or scale **on the render thread**; the bindable is updated to the final value. Setting the property meanwhile cancels it |
| `IsShown` / `IsShownChanged` | Whether the view is shown: it and its drawn ancestors are `IsVisible` and its tree is on a live surface ([below](#isshown)) |
| `SkUiViewAnimation` | A reusable, shareable description of such an animation: `SkUiPropertyAnimation` entries (property, optional `From`, optional `To`; no `To` returns to the view's own value) run together over `Length` ms with `Easing`. `RunAsync(view)` ends at exact values (off screen it jumps there). XAML: `"FadeIn"` / `"FadeOut"` [length] [easing], or an element listing the entries. Read-only once used. Containers take it for their transitions ([SkUiStateContainer](SkUiStateContainer.md#animating-every-change)); it replaces MAUI `Animation`s ([Migration.md](../Migration.md#7-animations)) |
| `PaintBackground` / `PaintOverlay` | Chrome layer delegates (`SetPaintBackground` / `SetPaintOverlay`). Without a Background delegate the virtual `OnPaintBackground` runs; the overlay is delegate-only (no `OnPaintOverlay`). Content is virtual `OnPaintContent` only. Control chrome painters (e.g. `PaintButtonBackground`) are `protected` for subclass reuse; `PaintDefaultBackground` fills the rectangle with `ResolveBackgroundPaint()` (solid or gradient). |
| `Background` / `BackgroundColor` | MAUI's: a color, `LinearGradientBrush` or `RadialGradientBrush` (see below) |
| `Shadow` / `Clip` | MAUI's drop shadow and clip geometry, composited (see below) |
| `AnimationClock` | Shared clock of the topmost SkiaUi ancestor; local clocks are abandoned when the subtree is reparented (`OnAnimationRootChanged`) |
| `Tag` / `SetTag` | Any object the app keeps with the view (an id, a model). Plain CLR property, not bindable; SkiaUi never reads it |
| `Focus()` / `Unfocus()` / `IsFocused` / `Focused` / `Unfocused` | MAUI's keyboard focus, on drawn views too (see below) |
| `IsTabStop` / `TabIndex` | Tab order within the surface (SkiaUi's own: MAUI 10 has none) |
| `KeyDown` / `OnKeyDown` | A hardware key while the view or one inside it has keyboard focus (see [Keys](#keys-and-controls-of-your-own)) |
| `TakesKeyboardFocus` / `RevalidateFocus()` / `OnKeyboardFocusChanged` / `ShowsFocusRing` / `IsRightToLeft` | Keyboard focus of own controls (protected, see the same section) |
| `SetSemanticFocus()` | Moves the screen reader to the view (MAUI's `SetSemanticFocus` needs a native view) |
| `ToolTipProperties.Text` | MAUI's tooltip: the surface shows it while a mouse or trackpad pointer rests on the view, on Mac Catalyst, iPad with a pointer and Windows (none on phones, as MAUI); a view without one shows its nearest drawn ancestor's ([EventMechanism.md](../design/EventMechanism.md#tooltips)) |
| `IsAccessibilityEnabled` | `false`: the subtree is hidden from screen readers and keyboard focus (on a surface root: no platform bridge). App-wide: `SkUiAccessibility.IsEnabled` |
| `SkUiAccessibility.CustomActions` | Named actions a screen reader offers on the view (see below) |
| `OnPopulateSemantics` / `OnSemanticsAction` / `OnSemanticsCustomAction` | What the view reports to screen readers and what their actions do (own controls) |
| `Paint` / `Touch` | `ISkUiView` surface |

## Differences / extensions

- Not a MAUI `SKGLView` subclass; surface comes from `SkUiViewHandler` (Metal on Apple, GL thread on Android, `SKCanvasView` for software).
- Defaults: leaf controls `HwAccelerated = false`; hosts/layouts default `true`.
- Hit-testing uses **arranged bounds** (shape-aware hits deferred).
- **Visual states:** MAUI's `VisualStateManager` groups and setters work; `SkUiView` raises the states from SkiaUi's input state: `Disabled` (also while a control cannot be tapped, e.g. a command that cannot execute), else `PointerOver` while `IsPointerOver` (mouse, trackpad, pen or iPad pointer hover; see [EventMechanism.md](../design/EventMechanism.md#hover); `Normal` when the group has no `PointerOver` state, where MAUI would leave the group in its last state), else `Normal`; `Focused` / `Unfocused` in a focus group, from keyboard focus (see below). Controls add their MAUI states (buttons `Pressed`, toggles their checked states). State triggers (`StateTrigger`, `CompareStateTrigger`, `AdaptiveTrigger`) work as in MAUI.
- Image paints are not drawn (MAUI's `ImageBrush` is internal, so no MAUI page sets one; put an `SkUiImage` behind the content). Empty MAUI brushes (the default brush, a gradient without stops) do not hide `BackgroundColor`.

## Binding context

As in MAUI, everything a drawn view binds through gets its `BindingContext` (and follows later changes), so `{Binding}` resolves wherever MAUI resolves it:

- **Children** of layouts and content views (also a radio button's view content, template roots, native views in `SkUiMauiContentView`) inherit it when attached and lose it when removed. Views attached later (deferred content, state views, template content) get it when they join the tree.
- **Values that are not children:** image sources (`SkUiImage.Source`, `SkUiButton.ImageSource`, `SkUiImageButton.Source`; beyond MAUI also `LoadingPlaceholder` / `ErrorPlaceholder` and `SkUiSlider.ThumbImageSource`) become the view's element child, as MAUI's image views make them, so a nested `<FontImageSource Glyph="{Binding Icon}"/>` binds; the link is weak, so a shared source keeps no view alive. Grid row and column definitions, shape and border brushes, border stroke shapes, path data and transforms, and label spans bind against their view. Replaced values give the context back.
- **Templates:** `SkUiContentView.ContentTemplate` content inherits the view's context, and a `DataTemplateSelector` chooses again when the context changes. Content shown by an `SkUiContentPresenter` binds against the templated control's context, even when the template sets another one above the presenter. Unlike MAUI, a control template's root inherits the templated control's context (templates bind to the control by `AncestorType`, see [SkUiContentView](SkUiContentView.md#binding-to-the-templated-control)).
- Not bindable, so out of scope: Core nodes, `SkUiGestureRecognizer`s, image transformations, `SkUiViewAnimation`s.

## IsShown

`IsShown` is `true` while the view and every drawn ancestor are `IsVisible` and the top of its drawn tree is on a live surface (a handler's surface, or a test surface). `IsShownChanged` is raised when that changes: the view or an ancestor is shown or hidden, the view moves into or out of a shown tree, or the surface is attached or released. Use it to start work only while a view can be seen (animations, polling, media) or to create content late ([`SkUiContentView.ContentLoading`](SkUiContentView.md#loading-content-when-shown)).

- Position does not count: a view scrolled out of a scroll view, clipped away or fully transparent is still shown.
- Free while unused: views carry no fields for it, and while no view in the app has handlers every hook (a parent change, an `IsVisible` change, a surface attach) returns after reading one count. `IsShown` without handlers is computed on demand (a walk up the ancestors). Watched views and their ancestors keep a small entry in a side table (gone when the handlers are removed), so a change walks only the branches that have handlers below them.
- Handlers run on the UI thread, inside the change (the `IsVisible` set, the `Children.Add`, the handler connect). A handler that throws does not stop the others: every watched view of the branch is updated, then the first exception is rethrown from the change.

## Backgrounds, shadows and clips

MAUI's `Background`, `Shadow` and `Clip` work on every drawn view, so MAUI XAML that uses them ports by changing the prefix:

```xml
<sk:SkUiBorder StrokeShape="RoundRectangle 16" StrokeThickness="0" Padding="16"
               Shadow="0 6 16 Black 0.3">
  <sk:SkUiBorder.Background>
    <LinearGradientBrush EndPoint="1,1">
      <GradientStop Color="#4F46E5" Offset="0" />
      <GradientStop Color="#0D9488" Offset="1" />
    </LinearGradientBrush>
  </sk:SkUiBorder.Background>
  <sk:SkUiLabel Text="Gradient card" TextColor="White" />
</sk:SkUiBorder>

<sk:SkUiImage Source="avatar.png" WidthRequest="56" HeightRequest="56">
  <sk:SkUiImage.Clip>
    <EllipseGeometry Center="28,28" RadiusX="28" RadiusY="28" />
  </sk:SkUiImage.Clip>
</sk:SkUiImage>
```

- **Gradient backgrounds** (`LinearGradientBrush`, `RadialGradientBrush`, mapped onto the view's bounds) fill wherever a solid background is drawn: the default rectangle, a label's or button's rounded chrome (through the look: `SkUiLook.DrawRoundedBox(…, Paint fill, …)`, `SkUiButtonPaint.FillPaint`), a border's shape, a box's corners, an image button's rounded bounds. Brush and gradient-stop changes redraw; shared brushes never keep a view alive.
- **`Shadow`** (MAUI's `Shadow`: `Brush`, solid or gradient, `Offset`, `Radius`, `Opacity`; also MAUI's `"offsetX offsetY radius color opacity"` markup). As MAUI on Android: a view with an **opaque fill** (a background, a border, a button, a box, a shape's opaque fill and undashed stroke) casts its shadow from the fill's shape, which is blurred directly and is cheap; **any other view** casts it from everything it and its children draw (text, images, transparent shapes), rasterized once on the render thread and reused while that subtree does not change. The blur radius converts to a Gaussian sigma as Android and Skia do (`0.57735 × radius + 0.5`). The shadow draws before the view, outside its own `ClipToBounds`, and changes neither layout nor hit-testing; a parent with `ClipToBounds` (or a scroll viewport, a border's shape) clips its children's shadows. The view's `Opacity` fades its shadow too. With a `Clip`, the shadow follows the clip.
- **`Clip`** (any MAUI `Geometry`, in the view's coordinates; path and group geometries keep their `FillRule`) clips the view's content, children and overlay. Drawing only: taps still hit the rectangular bounds (FR-11). Geometry edits re-clip.
- **Composite-time:** shadows and clips are render-node properties, applied when compositing. Moving, scrolling, fading or transforming a shadowed or clipped view (`TranslationX`, `AnimateAsync`, a scroll fling) records nothing and blurs nothing again; editing the shadow or the clip redraws it without recording the view's content.
- Core nodes have the same three: `SetBackground(Paint)`, `SetShadow(IShadow)` (e.g. `SkUiCoreShadow`), `SetClip(IShape)` ([SkUiCore.md](SkUiCore.md#backgrounds-shadows-and-clips)).
- Not drawn: image paints (MAUI's `ImageBrush` is internal); shape-aware hit-testing stays opt-in for later.

## Backdrop blur

`BackdropBlurRadius` (DIPs, default `0`: off) blurs what is drawn behind the view, inside its shape: a frosted bar over a scrolling list, or a panel over a photo. `BackdropTint` (`null` by default) fills a usually translucent color over the blur, under the view's own background and content. Both are SkiaUi extensions (1.21) on every drawn view; Core nodes have `SetBackdropBlurRadius` and `SetBackdropTint`.

```xml
<Grid>
  <sk:SkUiScrollView> … </sk:SkUiScrollView>
  <sk:SkUiBorder VerticalOptions="Start" HeightRequest="64" StrokeThickness="0"
                 BackdropBlurRadius="20" BackdropTint="#8CFFFFFF">
    <sk:SkUiLabel Text="Orders" FontSize="20" FontAttributes="Bold" />
  </sk:SkUiBorder>
</Grid>
```

- **Shape:** the view's bounds, rounded where the view has rounded corners (a border's `CornerRadius` or rounded-rectangle `StrokeShape`, a box's, a label's or button's chrome: the corners its press effect uses), and inside its `Clip`. Other shapes (an `Ellipse`, `Path` or `Polygon` `StrokeShape`) are not followed: give the view a matching `Clip` (an `EllipseGeometry` for a round button).
- **What is blurred:** the drawn content under the view in the same surface (the `SkUiContentView` or drawn layout the view is in, its surface overlay included), up to the nearest ancestor drawn in a layer of its own (one with `Opacity` below 1). Hosted native views (`SkUiMauiContentView`) and other surfaces are not part of it. A view below full opacity still blurs, and fades as one group: the blur, its tint and the view's content are faded together onto the sharp backdrop (as CSS `backdrop-filter`).
- **Composite-time:** the blur is drawn by the compositor each frame from what is already drawn, so content scrolling or changing behind the view records nothing, and changing the radius or tint re-records nothing either.
- **Cost:** about what an opacity layer on every card of a list costs (2–4 ms per frame on a Galaxy S9; [Performance.md](../Performance.md#backdrop-blur-121-spike)). Keep to one or two on a screen.
- **Fallback:** software surfaces (`HwAccelerated` off, and snapshots) and apps whose user reduced transparency (`SkUiTransparency`: iOS and Mac Catalyst "Reduce Transparency", Windows "Transparency effects" off; `SkUiTransparency.ReduceTransparency` overrides it) draw a nearly opaque fill instead: the tint at 90 % opacity or more, else the color scheme's `DefaultBackground` at 90 %.
- Gallery: **Backdrop blur** (`BackdropBlurDemoPage`).

## Scroll-linked effects

`ScrollEffects` (created on first read) ties the view's translation, scale, opacity or a clip to a scroller on the render thread: collapsing headers, parallax, fades, and views that hide by scroll direction with a shared `SkUiScrollReveal`. `AddScrollEffect`, `AddScrollEffects` and `RemoveScrollEffect` for code. Recipes, members and the reduced-motion rules: [SkUiScrollView, scroll-linked effects](SkUiScrollView.md#scroll-linked-effects).

## Accessibility and keyboard

Drawn views are read by TalkBack, VoiceOver and Narrator, take keyboard focus, and follow the system text size ([Accessibility.md](../design/Accessibility.md)). MAUI's accessibility XAML ports by changing the prefix:

```xml
<sk:SkUiLabel Text="Settings" SemanticProperties.HeadingLevel="Level1" />
<sk:SkUiImage Source="logo.png" SemanticProperties.Description="Company logo" />
<sk:SkUiImageButton Source="share.png" SemanticProperties.Description="Share"
                    SemanticProperties.Hint="Shares the order" />
<sk:SkUiCheckBox SemanticProperties.Description="Gift wrap" />
<sk:SkUiLabel Text="Gift wrap" AutomationProperties.IsInAccessibleTree="False" />
```

- **What is read.** Controls are elements with their role, name and state (buttons, check boxes, switches, radio buttons with their text content, sliders and progress bars with their value, labels with their text). Images and containers are read only with a `SemanticProperties.Description`, a `HeadingLevel` or a tap handler. A view with a tap handler (a card with `Tapped`, `TappedCommand`) is one button whose name is the text inside it; buttons inside it stay separate. A description replaces a view's text (on a container: the text inside is not read). `SemanticProperties.Hint` is read after the name. MAUI's `AutomationProperties.IsInAccessibleTree` (`False`: skip the view, not its children) and `ExcludedWithChildren` (skip the whole subtree) apply; `AutomationProperties.Name` / `HelpText` are read when no description / hint is set. `AutomationId` is exposed to UI tests (Android as MAUI's `package:id/automationId`): a collection item container takes its item root's id; ids of views that are not read on their own (a label inside a tappable row, a plain layout, an image without a description, `IsInAccessibleTree="False"`) are found with `SkUiAccessibility.ExposeAutomationIds` (or `UseSkiaUi(o => o.ExposeAutomationIds = true)`), which apps turn on in their UI-test builds ([Accessibility.md](../design/Accessibility.md#automation-ids-ui-tests-m3)).
- **Actions.** A screen reader's double tap (Narrator: invoke) runs the view's tap: `Tapped`, `TappedCommand`, a button's `Clicked` and command, a toggle's toggle. Sliders step by 5 % (swipe up / down, Narrator's range value), scroll views scroll by page, a long press handler gets the long-press action. Elements scrolled out of view are not read until scrolled in; a screen reader's focus scrolls a partly hidden element into view.
- **Custom actions (1.22).** `SkUiAccessibility.CustomActions` offers named actions besides the tap, in TalkBack's actions menu and VoiceOver's actions rotor: for what sighted users reach by a gesture or a small button.

  ```xml
  <sk:SkUiBorder>
      <sk:SkUiAccessibility.CustomActions>
          <sk:SkUiAccessibilityAction Text="Archive" Command="{Binding ArchiveCommand}" />
          <sk:SkUiAccessibilityAction Text="Share" Invoked="OnShare" />
      </sk:SkUiAccessibility.CustomActions>
      …
  </sk:SkUiBorder>
  ```

  In code: `SkUiAccessibility.SetCustomActions(card, [new("Archive", Archive)])`. An action without a text, or whose command cannot execute, is not offered. The view becomes an element read with the texts inside it; on the root of a list item they are offered by the item itself. A control's own actions come first (a swipe row's items, a chip's "Remove"). A style can share one `<sk:SkUiAccessibilityActions>` list: a `CommandParameter` bound to the item, and `Invoked`'s `Element`, are those of the view acted on; a `Text` or `CanExecute` that differs per row needs the list in the template. Windows offers none (UI Automation has no such actions): keep another way to each action there.
- **Keyboard focus.** MAUI's `Focus()`, `Unfocus()`, `IsFocused`, `Focused` / `Unfocused` and the `Focused` / `Unfocused` visual states work on drawn views. Interactive views take focus (buttons, image buttons, toggles, sliders, views with a tap handler) while visible and enabled; `Focus()` on a label returns `false`; on a surface root that is not focusable itself (a layout) it focuses the first focusable view. Tab / Shift+Tab move by `TabIndex`, then tree order (`IsTabStop="False"` leaves a view out) and on to native controls at either end; Space / Enter activate the focused view, arrows adjust a slider, move inside a radio group (one tab stop, [SkUiRadioButton.md](SkUiRadioButton.md)) or scroll, Page Up / Down and Home / End scroll. The look draws a focus ring around the focused view while the keyboard is in use (`SkUiLook.DrawFocusRing`, [ControlLook.md](../design/ControlLook.md#focus-ring)); a pointer press hides it. Focusing a view scrolls it into view.
- **Text size.** Labels, buttons, radio button text, spans, HTML text and font images follow the system text size (Android font scale, iOS / Mac Catalyst Dynamic Type, Windows text scaling) unless `FontAutoScalingEnabled="False"`, as in MAUI. `SkUiLook.FontScale` is an app-wide prescale of all drawn text (also with auto scaling off): the drawn size is font size × `FontScale` × the system scale (for text that auto scales).
- **Switching it off:** `IsAccessibilityEnabled="False"` hides a view's subtree from screen readers and keyboard focus; on a surface root, the surface is read as one native view (its own `SemanticProperties` apply to it, as to any MAUI view). For decorative or self-described surfaces (charts, game canvases). `SkUiAccessibility.IsEnabled = false` does it app-wide (kiosks, games). Unused, accessibility costs next to nothing; text scaling stays either way.
- **Own controls** describe themselves by overriding `OnPopulateSemantics(SkUiSemanticsInfo)` (role, text, value, check state, range, actions; call the base first) and `OnSemanticsAction` / `OnSemanticsSetValue`; `info.AddCustomAction("Pin")` offers a named action and returns the index `OnSemanticsCustomAction` gets, and `info.IsCellRow = true` has what is in a row of a table read by column, whatever the order it is drawn in. Call `InvalidateSemantics()` when something they read changes without a redraw. They take keyboard focus when they have a tap handler, or as they say themselves ([below](#keys-and-controls-of-your-own)).
- **Reaching a surface with Tab** follows each platform's rule for buttons: always on Windows and Android; on Mac Catalyst only with System Settings › Keyboard › Keyboard navigation on (otherwise macOS tabs between text fields only), on iPad with a hardware keyboard. A click focuses the drawn control on Windows only (as WinUI); on Apple and Android pointer input does not move keyboard focus. Once a drawn control has focus (`Focus()`), Tab, Space / Enter and arrows work everywhere.
- Not yet: links inside HTML / span text as separate elements.

### Keys and controls of your own

`KeyDown` is raised on the focused view, then on each view around it, until a handler sets `args.Handled`. At each view the app's handlers come first, then what the control itself does with the key. What nobody used does what it always did: Tab moves the focus, Space and Enter activate, arrows and Page Up / Down scroll. So a page can have shortcuts on its root, and an app can take a key from a control:

```csharp
page.KeyDown += (_, args) =>
{
    if (args is { Key: SkUiKey.Character, Character: 's' or 'S' } && (args.Modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Command)) != 0)
    {
        Save();
        args.Handled = true;
    }
};
```

A control of your own takes focus with one override, and handles keys in `OnKeyDown`. It is the same on a Core node (`SkUiCoreNode`):

```csharp
public sealed class Board : SkUiView
{
    protected override bool TakesKeyboardFocus => true;

    protected override void OnKeyDown(SkUiKeyEventArgs args)
    {
        base.OnKeyDown(args); // raises KeyDown: an app's handler may take the key
        if (args.Handled || args.Key is not (SkUiKey.Left or SkUiKey.Right))
            return;
        args.Handled = Move(forward: args.Key == SkUiKey.Right != IsRightToLeft); // false at the end: the key goes on
        InvalidatePaint();
    }
}
```

- **Focus:** the control is a tab stop while it is visible and enabled. When `TakesKeyboardFocus` changes, call `RevalidateFocus()`. Tap to focus is yours: call `Focus()` in `OnTapped` (on Windows a press does it already).
- **Ring:** the look draws it around the control. To show the focus yourself, return `false` from `ShowsFocusRing` and draw from `OnKeyboardFocusChanged(focused, ringVisible)`.
- **Enter and Space** tap a control that has a tap handler, in its middle, unless `OnKeyDown` takes them.
- **A handler that moves the focus** has used the key, also without `Handled`.
- **Without a focused view** the surface's root gets the keys, when the platform sends them to the surface at all: usually it does not. A page behind an open modal sheet gets none.
- **Text fields:** typing raises nothing (characters, Space, Enter: use `TextChanged` and `Completed`). Arrows, Backspace, Escape, Tab and shortcuts with Control or Command do.
- **Characters:** compare letters ignoring case. Windows reports letters and digits only, in upper case; with Control or Command, letters come in lower case on every platform.
- **Not reported:** keys going up, function keys, keys while a native view has the focus, and all keys where accessibility is switched off (`SkUiAccessibility.IsEnabled`; a focused text field's still are). Apple platforms report a held key once.

The demo's page "keys for own controls" has such a control on each layer.

## Related

- [Architecture.md](../design/Architecture.md) · [RenderingPipeline.md](../design/RenderingPipeline.md) · [EventMechanism.md](../design/EventMechanism.md) · [LayoutSystem.md](../design/LayoutSystem.md) · [Accessibility.md](../design/Accessibility.md)
- Demo: the **Accessibility** flyout page (semantics tree, keyboard focus, text scale). Gallery: `ViewDemoPage`; `BoxDemoPage` and `BorderDemoPage` compare backgrounds, shadows and clips with MAUI's own controls. Samples app: **Controls › Cards with shadows**.
