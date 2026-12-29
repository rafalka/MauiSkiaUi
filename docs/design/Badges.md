# Badges on any drawn view

**Goal:** a dot, a count, a short text or an icon, drawn at a corner or edge of any drawn view, on both layers, so an app doesn't have to subclass a control or stack a second view over it. Requested for buttons in [issue #162](https://github.com/rafalka/MauiSkiaUi/issues/162). This design covers any `SkUiView` and any `SkUiCoreNode`.

**Status:** phase 1 built on 1 December 2026 and shipped in 1.19.0 ([1.19 plan, D15 and phase E](../archive/ImplementationPlan-1.19.md#phase-e-badges-d15)); phase 2 built on 15 December 2026 and shipped in 1.22.0 ([below](#phase-2-more-content-and-motion)). B1, attached properties on the SkUi layer, was decided on 1 December 2026. The current state below was surveyed in the code on 1 December 2026, before the build. Where the build differs from the proposal, this page says what was built (placement, bounds, the text color). User documentation: [SkUiBadge.md](../controls/SkUiBadge.md).

## Current state

There are three badges, each drawn its own way:

| Where | What | How it is drawn |
| --- | --- | --- |
| `SkUiTabItem.BadgeText` / `SkUiCoreTabItem` | `null`: none, `""`: a dot, else text in a pill, 8 DIPs in from the header's top end. Screen readers hear "Header, 3" | `SkUiTabStripModel.DrawBadge`: an 8-DIP dot, or a pill at least 16 tall with 4 DIPs around the text. The font is a fixed 11 pt bold, white on the scheme's `Error` (red on every platform scheme). Nothing is configurable, and the text layout is kept per header |
| `SkUiChip.BadgeText` / `SkUiCoreChip` | Text in a pill, *inside* the chip: it takes room in the chip's measure | `SkUiChipChrome` measures it (0.3 × height around the text), the look draws the pill (`SkUiChipPaint.BadgeBounds`) in `BadgeColor` or the button color, and the chip draws the text. Font family, size and attributes are set per chip |
| `SkUiAvatarView.BadgeColor` / `SkUiCoreAvatar` | A dot with a ring at one of four corners | `SkUiLook.GetAvatarBadgeBounds` (about 28 % of the avatar), `DrawAvatarBadge`, an `AvatarBadgePainter` delegate and the avatar's own `BadgePainter` / `OnPaintBadge` |

The generic hook, `PaintOverlay` (both layers), can't draw a badge that sticks out. The compositor draws the overlay picture inside the node's clips (`SkUiCompositor.DrawBody`: `ClipToBounds`, then `ClipPath`, then content, children and overlay). Leaf controls default to `ClipToBounds = true`. So a pill that reaches past a button's corner is cut off, as is a badge on a view clipped to a circle.

## Decisions

- **B1 SkUi layer: attached properties** (decided 1 December 2026). The class is `SkUiBadge` with `sk:SkUiBadge.Text`, `sk:SkUiBadge.Color` and the rest, settable on any `SkUiView`. Why:
  - They cost nothing on views without a badge: the drawing state is created the first time a badge property is set.
  - They bind against the host's `BindingContext` and work as `Style` setters, with none of the logical-parent plumbing a `Badge` object would need.
  - They read like MAUI's own `SemanticProperties` / `ToolTipProperties`.

  Set on a bindable object that isn't an `SkUiView`, a badge property does nothing and logs a warning once.
- **B2 Core layer: a `SkUiCoreBadge` object.** It is a plain object with `INotifyPropertyChanged` and fluent `SetX`, set with `node.SetBadge(...)`. Generic extension shortcuts such as `SetBadgeText<T>(this T node, string?)` cover the common case and return the node. A Core badge belongs to one node at a time: setting it on a second node throws, as an element with a parent would. The drawing state (text layout, measured size) lives on the host's internal `SkUiBadgeState`, as on the SkUi layer.
- **B3 One badge per view.** A second badge (a status dot and a count on one avatar) is a phase 2 question. The state is a single object so a list can replace it later without changing the attached properties.
- **B4 A badge doesn't affect layout.** It is drawn over the view and never measured. A badge that sticks out needs room around the view (a margin) when the parent clips.
- **B5 Drawn in a new adornment pass, outside the node's clips** (see [Rendering](#rendering)), with its own dirty flag so a changing count doesn't re-record the control.
- **B6 The look draws it.** `SkUiLook.DrawBadge` with a `BadgePainter` delegate follows the pattern of the avatar and chip painters, and the colors come from the color scheme, resolved when painting.
- **B7 Existing badges keep their API.** In phase 2 the tab view and the chip draw through the shared badge drawing, and the avatar may map onto the engine. Their badges are parts of one control (tab headers aren't views; the chip's badge is in its layout), so they don't use the attached properties.

## API

### SkUi layer (`SkUiBadge`, attached)

| Property | Type, default | Meaning |
| --- | --- | --- |
| `Text` | `string?`, `null` | `null`: no badge. `""`: a dot. Anything else: the text in a pill. This is the tab view's rule. A binding to an `int` works through MAUI's string conversion |
| `IsVisible` | `bool`, `true` | Hides the badge without losing its text (toggles, phase 2 animations) |
| `Color` | `Color?`, `null` | The fill (`null`: the scheme's `BadgeBackground`) |
| `TextColor` | `Color?`, `null` | The text, and later the icon tint (`null`: the scheme's `BadgeForeground`) |
| `BorderColor` | `Color?`, `null` | The ring that sets the badge off from what is under it (`null`: no ring unless `BorderWidth` > 0, then the scheme's background) |
| `BorderWidth` | `double`, `-1` | The ring's width (`-1`: the look's; the default look draws none) |
| `FontFamily` / `FontSize` / `FontAttributes` | `null` / `-1` / `Bold` | `-1`: the look's `BadgeFontSize` (11) |
| `FontAutoScalingEnabled` | `bool`, `true` | The text and the pill follow the system text size (`SkUiFontScaling`) |
| `Padding` | `Thickness`, look's | The space around the text inside the pill |
| `DotSize` | `double`, `-1` | A dot's diameter (`-1`: the look's, 8) |
| `MinHeight` | `double`, `-1` | A pill's minimum height (`-1`: the look's, 16). A pill is at least as wide as it is tall |
| `CornerRadius` | `double`, `-1` | `-1`: half the height (a pill or circle). `0`: a square badge |
| `Alignment` | `SkUiBadgeAlignment`, `TopEnd` | One of nine anchors: `TopStart`, `Top`, `TopEnd`, `Start`, `Center`, `End`, `BottomStart`, `Bottom`, `BottomEnd`. Start and end are mirrored right to left |
| `Overhang` | `double`, `-1` | How far the badge sits outside the anchor's edges, in badge heights: `0` inside, `0.5` centered on the edge, `1` fully outside (`-1`: the look's, 0.5) |
| `Offset` | `Point`, `0,0` | A shift in DIPs, toward the end and down. x is mirrored right to left |
| `Anchor` | `SkUiBadgeAnchor`, `Bounds` | What the badge is placed against: `Bounds`, `Content` (inside the padding), `Image` (the control's image, else its content) or `Text` (the control's drawn text, else its content; added during the build, 1 December 2026, for a badge just after a wide button's centered text) |
| `SemanticDescription` | `string?`, `null` | What screen readers hear after the host's name. `null`: the text. A dot is read only when this is set |

Each property has a `validateValue` from `SkUiValidate`. Enums use `Defined<T>` and join `EnumValidationTests`; sizes take a positive finite value or the `-1` sentinel. Static `SkUiBadge.SetText(view, value)` / `GetText(view)` pairs follow MAUI's attached-property convention.

```xml
<sk:SkUiButton SemanticProperties.Description="Messages"
               sk:SkUiBadge.Text="{Binding UnreadCount}"
               sk:SkUiBadge.Anchor="Image">
    <sk:SkUiButton.ImageSource>
        <sk:SkUiVectorImageSource Source="icons/mail.svg" Color="#33383F" Size="18" />
    </sk:SkUiButton.ImageSource>
</sk:SkUiButton>

<sk:SkUiImageButton Source="bell.png" sk:SkUiBadge.Text="" />  <!-- a dot -->

<Style TargetType="sk:SkUiButton" x:Key="Toolbar">
    <Setter Property="sk:SkUiBadge.Color" Value="{StaticResource Danger}" />
    <Setter Property="sk:SkUiBadge.Overhang" Value="0" />
</Style>
```

### Core layer

```csharp
var bell = new SkUiCoreImageButton()
    .SetSource(bellIcon)
    .SetBadge(new SkUiCoreBadge().SetText("3").SetAnchor(SkUiBadgeAnchor.Image));

inbox.SetBadgeText(count > 0 ? count.ToString() : null);   // shortcut, creates the badge on first use
```

`SkUiCoreBadge` has the same properties as the table, the same validation (fluent setters throw) and `PropertyChanged`. The node listens and invalidates its adornment, or its semantics when only `SemanticDescription` changed. `TwinParityTests` pairs `SkUiBadge`'s attached properties with `SkUiCoreBadge`.

### Anchors

The `protected virtual Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)` method exists on both layers. The base returns the bounds for `Bounds`. For `Content` and `Image` it returns the bounds minus the control's padding where it has one. Controls with an image override `Image`: buttons, image buttons and chips, and the label's image once it has one. Labels, and so buttons and chips, override `Text` with the rectangle around their drawn lines (the line boxes skeletons draw), so `End` with an overhang of 1 places a badge just after a centered text. An app's own control overrides it the same way, which keeps the badge generic: the engine never asks which control it is on.

## Placement

Inputs:
- `A`, the anchor rectangle, in the host's local DIPs.
- `S = (W, H)`, the badge's size. A dot is `DotSize` square. A pill's height is `max(MinHeight, line height + vertical padding)` and its width is `max(H, text width + horizontal padding)`.
- `o`, the overhang.

Horizontally, for `End` (mirrored for `Start` right to left):
- The badge's inner edge sits at `A.Right − (1 − o)·H − (W − H)·(1 − min(1, 2o))`, and the badge grows outward from there. (The proposal had `A.Right − o·H`, which put a badge with overhang 0 outside the anchor.)
- The inner edge is measured in heights, not widths, so a dot and a "99+" pill start at the same point. A longer count grows away from the icon instead of over it, as on Material and iOS.
- The last term moves a pill's extra width inward below an overhang of 0.5: at 0 the pill's outer edge is on the anchor's edge, so it stays inside; from 0.5 up it grows outward only.

For `Start`, the inner edge mirrors that from `A.Left`. For the center, the badge is centered.

Vertically, `Top` puts the badge's top at `A.Top − o·H`, `Bottom` puts its bottom at `A.Bottom + o·H`, and the center is centered.

`Offset` is added last, with x negated right to left. The result is not snapped to device pixels. The look can replace all of this (`SkUiLook.GetBadgeBounds(SkUiBadgeLayout)`), as `GetAvatarBadgeBounds` does for avatars.

## Rendering

**Adornment pass.** Today a node has two pictures: `Before` (content) and `After` (overlay). This adds a third, `Adornment`:
- `ISkUiRenderable` gets `HasAdornment` / `RecordAdornment(SKCanvas, SKRect)`: the node draws in the `AdornmentBounds` it just returned, so a record places the badge once. The recorder records the picture, and the compositor applies and disposes it as it does `After`.
- `SkUiCompositor` draws it after `DrawBody` restores the node's clips. That puts it inside the node's transform, opacity and press scale, but outside `ClipToBounds` and `ClipPath`. A parent's clips still apply.
- The order per node becomes: transform → cull → opacity layer → shadow → body (clips, content, children, overlay) → **adornment**.

**Dirty flag.** `SkUiRenderDirty.Adornment` re-records only the adornment picture. A count that ticks re-shapes and re-records the pill, not the button's text and image. The control's own `Content` change re-records the adornment only when it moved it (a new size, or new `AdornmentBounds`: the image loaded, the text changed), so a press or a transition frame records no badge; look, scheme and `IsEnabled` changes mark `Adornment` themselves. The recorder reads the props on an adornment change, so a new size commits new `AdornmentBounds` with it. An adornment-only change bumps the ancestors' subtree versions, not the node's, so the node's cached shadow raster stays.

**Bounds.**
- The badge's rectangle is `SkUiRenderProps.AdornmentBounds`, apart from `Overflow`. (The proposal merged it into `Overflow`, but the recorder records the content again when `Overflow` changes, so a count from "9" to "10" would have recorded the button too.) `VisualBounds` and `InkBounds` include it for culling and for the recording cull rect.
- `LayerBounds` takes `InkBounds` when the node has an adornment (`Adorned`). Otherwise an opacity layer would cut the badge back to the bounds.

**What it doesn't take part in:**
- The shadow: it is drawn from the body only, so a badge casts none.
- The press veil: that is part of the overlay, inside the clips, so it doesn't tint the badge.
- Skeleton bones: no badge is drawn in skeleton mode.
- Hit-testing: the view's taps stay in its layout rectangle, and the part of a badge outside it takes no input.

**Resources.** The badge's `SkUiTextLayout` is released in `ReleaseDrawingResources`. Fonts and the text paint are the shared `SkUiTextResources`. Nothing is left to the finalizer. An adornment recorded per change must not allocate per frame (`PaintAllocationTests`, `RenderAllocationTests`).

## Look and colors

- `SkUiLook` gets:
  - `BadgeFontSize` (11), `BadgeDotSize` (8), `BadgeMinHeight` (16), `BadgePadding` (4 horizontal, 1 vertical) and `BadgeBorderWidth` (0), which are the tab view's sizes today;
  - `BadgeOverhang` (0.5);
  - `GetBadgeBounds`, and `DrawBadge(SKCanvas, SkUiBadgePaint)` with a `BadgePainter` delegate.
- `SkUiBadgePaint` carries:
  - the bounds, corner radius, fill, ring color and width;
  - whether it is a dot;
  - the host's `IsEnabled`, so a disabled host can dim its badge.

  The look draws the shape. The engine draws the text (and later the icon) through the text engine, centered in the bounds, as the chip does.
- `SkUiColorScheme` gets `BadgeBackground` (default `Error`) and `BadgeForeground`. That keeps the tab badge's look, and the platform schemes already give red there: `#FF3B30` / `#FF453A` on Apple, Material's error colors. `BadgeForeground` defaults to white, or black when the fill is pale (weighted brightness above 0.6): the dark Material and Windows schemes' error colors (`#F2B8B5`, `#FF99A4`) are too light for white text, and Material pairs them with dark text. They are read when painting (1.19 C1), so a theme change repaints badges with nothing re-bound.

## Accessibility

- When a badge is shown, the base semantics append `", " + (SemanticDescription ?? Text)` to the host's name after `SemanticProperties` apply ("Messages, 3"), as the tab view does.
- A dot is silent unless it has a `SemanticDescription` ("Messages, new").
- A badge change invalidates the host's semantics.
- Announcing a change (a live region) stays the app's choice through the existing live-region support.

## Limits

- A clipping parent still cuts what sticks out: a scroll viewport's edge, a border with `ClipToBounds`, the first row of a list. The fix is a margin on the host. A diagnostics-build warning when a badge is cut by an ancestor's clip is an open question.
- Badges are drawn on the surface, so a hosted native view (`SkUiMauiContentView`) covers them.
- A badge on the surface root can't draw outside the native view, as with shadows (gallery G10).

## Phases

### Phase 1: the engine and text badges

1.19's phase E; its steps E1–E6 are these.

- **E1 Adornment pass** (M). The picture, dirty flag, overflow and `LayerBounds` described above. Headless tests:
  - a pill past the corner of a `ClipToBounds` node is drawn;
  - it is drawn under `Opacity` < 1;
  - a circular `ClipPath` doesn't cut it;
  - it is not in the node's shadow;
  - a node scrolled just off screen with its badge still on screen is drawn;
  - a count change records the adornment only (count recordings);
  - a reset releases the picture.
- **E2 `SkUiBadge` and `SkUiBadgeState`** (M): attached properties, measuring, placement, the look painter and the scheme colors. Tests:
  - validation and `EnumValidationTests`;
  - right to left;
  - font scaling;
  - a theme switch repaints;
  - `Style` setters and an implicit style;
  - an `int` binding;
  - each alignment and the overhang against expected rectangles.
- **E3 Core twin** (S): `SkUiCoreBadge`, `SetBadge`, the shortcuts, `TwinParityTests`.
- **E4 Anchors** (S). `GetBadgeAnchor` on both layers, with `Image` on buttons, image buttons and chips.
- **E5 Accessibility** (S). The name and description, with a test per layer.
- **E6 Docs, demo, release** (S):
  - a `docs/controls/SkUiBadge.md` page;
  - a component gallery page (icon buttons, a tab-like row, an avatar, a long count, right to left, large text);
  - a leak scenario in `tests/Shared/MemoryLeaks`;
  - a changelog entry, [Roadmap](Roadmap.md) and [Requirements](Requirements.md);
  - a device pass with screenshots of corners, clipping and text fit on iOS, Android, Mac and Windows;
  - a `scripts/bench.sh --baseline` run on a list of badged rows.

### Phase 2: more content and motion

Built on 15 December 2026 (1.22 B4). Two parts of the proposal were not built: the avatar's badge on the shared drawing, and several badges per view. What was decided on the way:

- **`SkUiBadgeState` holds everything** for both layers, as in phase 1: the shown text (`DisplayText`: `Text`, else the count), the icon slot, the size, the drawing and the motion. Its host is an `ISkUiBadgeHost`, which gives it the look, the clock and a way to ask for a frame.
- **The motion is one scale of the adornment picture**, `SkUiRenderAdornmentMotion`, an immutable object in `SkUiRenderProps` with its start on the render clock. The compositor scales the picture about the middle of `AdornmentBounds` and asks for frames while it runs; nothing is recorded ([RenderingPipeline.md](RenderingPipeline.md#adornments)).
- **Going away keeps the picture:** the node keeps its adornment and its last bounds until a UI clock animation of the same length ends it. Screen readers stop reading the badge at once. Shown again meanwhile, it grows from the size it had.
- **On by default**, with the look's transitions, `AnimatesChanges` per badge to turn it off, and none before the view's first frame. A recycled row's badge does not move: its cell is off the drawn tree while it is bound to another item.
- **The icon is tinted** through the image button's color filter and always takes the text color. An icon alone makes a circle, as a single digit does.
- **Screen readers hear what is shown** ("99+"), and an icon alone only with a description.
- **The tab view's badges** are drawn by a `SkUiBadgeState` each, so they take the look's badge sizes, the scheme's `BadgeBackground` / `BadgeForeground` (they were white on `Error`: dark text on the pale error colors of the dark Material and Windows schemes now) and a `BadgePainter`. **The chip's** shape goes through `DrawBadge`; its text, size and place stay the chip's.
- **The avatar's badge stays its own:** a dot sized by the avatar, with its own painter. An avatar takes a `SkUiBadge` besides it.

The proposal:

- **Icon content:** an `ImageSource` (vector, font or bitmap) in the dot or pill, tinted with `TextColor`, through the shared image loader and cache.
- **`Count` / `MaxCount`:** an `int?` that shows "99+" past the maximum and hides at 0, with `Text` winning when both are set.
- **Motion:** appear and disappear scale, and a bump when the text changes, as look transitions on the render thread (a composite-time scale for the adornment picture).
- **A per-badge `Painter`.**
- **Shared drawing:** the tab view and the chip draw through the shared badge drawing (B7), and the avatar's badge maps onto the engine where its API allows.
- **Several badges per view** (B3), if apps ask.

## Open questions

1. **Chip default** (settled in phase 2): the chip's inline badge keeps the button color, so chips look as they did.
2. **Font scaling cap:** should a badge stop growing past a text scale (say 1.5×) so it doesn't cover the icon at accessibility sizes?
3. **`Count` in phase 1** (settled): it came with phase 2.
4. **Clip warning:** should a diagnostics-build warning flag a badge cut by an ancestor's clip?
