# SkiaUi 1.21 implementation plan: backdrop blur and the 1.20 follow-ups

**Goal:** a small, additive release:

- **Backdrop blur** (review [F10](../design/ImplementationPlan-PerformanceAndControls.md#f10-backdrop-blur)): a frosted panel over drawn content, behind a spike that must hold 50 fps on the Galaxy S9 ([D8 of the review plan](../design/ImplementationPlan-PerformanceAndControls.md#decisions)).
- **The 1.20 follow-ups:**
  - the autocomplete's sheet with a field of its own for phones (moved out of 1.20's phase U);
  - a looping virtual list keeping its realized views across item changes;
  - scroll bars for feeds and loops (FR-21's last open part);
  - a converter for MAUI's `SelectionMode` (gallery G5);
  - an empty optional date or time (gallery G8);
  - a tint for a button's image;
  - press feedback on tappable spans;
  - one fitted text size for a group of labels.

**Status:** released in 1.21.0 (14 December 2026): phases B, L, U, P and T, the cut-line steps L2 and T2 included. The open device checks are on the [verification backlog](../design/Roadmap.md#verification-backlog). Before release: proposed 11 December 2026, after 1.20.0. Each decision is agreed before its phase starts. Touch points were surveyed in the code on 11 December 2026 (under each phase); the survey is redone when a phase starts.

## Decisions

- **D1 1.21 scope and cut lines.**
  - **Scope:** the phases below. No new twin pairs, and no new packages.
  - **Gate:** phase B ships only if its spike (B1) meets D2's bar. If it doesn't, the spike's numbers go into [Performance.md](../Performance.md#drawing-effects), F10 stays on the backlog, and the rest ships.
  - **Cut lines:** two steps carry one, and move to 1.22 if the earlier phases run long:
    - L2, scroll bars for feeds and loops (D5, agreed 14 December 2026 as proposed);
    - T2, the fitted size shared by a group of labels.
  - **Release:** `1.21.0`.
- **D2 Backdrop blur.**
  - **API:** `BackdropBlurRadius` (`double`, DIPs, default `0`: off) and `BackdropTint` (`Color?`, default `null`: none) on `SkUiView` and `SkUiCoreNode`, with fluent setters. Validation: radius at least 0 and finite (`SkUiValidate`). The radius is a blur radius, converted to a sigma the way `SkUiRenderShadow` converts `Shadow.Radius`.
  - **Composite time:** both live in `SkUiRenderProps` as plain values (`BackdropSigma`, `BackdropTint`), not as native objects. The compositor makes and caches the `SKImageFilter` per render node, keyed by sigma, and disposes it when the node goes or the sigma changes. The UI side then owns nothing native for it, and needs nothing on reset (`ReleaseDrawingResources`). A change marks props dirty only, so a blurred bar never re-records because of what is behind it.
  - **Drawing:** before the node's body, the compositor:
    1. clips to the node's shape (its `ClipPath`, else its rounded clip, else its bounds);
    2. opens a save-layer whose `SKCanvasSaveLayerRec.Backdrop` is the blur (available in SkiaSharp 4.157.0);
    3. fills the tint;
    4. draws the body, then restores.

    It sits inside the node's opacity layer and transform, and outside its adornment (badges are not blurred).
  - **What is blurred:** the drawn content under the node in the same surface, up to the nearest enclosing layer (an ancestor's opacity layer or `ChildrenLayer`, as Skia's backdrop reads only the current layer). Hosted native views and other surfaces are not part of it. The control page says so, with "one or two per screen".
  - **Fallback:** the tint alone, raised to at least 90 % alpha (the scheme's `DefaultBackground` when no tint is set):
    - on software surfaces, where a CPU blur every frame is too slow;
    - when transparency is reduced: a new `SkUiTransparency` (app-wide, shaped like `SkUiMotion`) with `ReduceTransparency` (`bool?`, `null` follows the OS: iOS and Mac Catalyst "Reduce Transparency", Windows "Transparency effects" off, never on Android) and `IsTransparencyReduced`.
  - **Immediate painter:** `SkUiRenderRecorder.Paint` (snapshots, overlay-mask snapshots, tests) draws the fallback. A snapshot then matches what a reduced-transparency user sees, not the live blur.
  - **Bar (from the review's D8):** one blurred bar (radius 20) over the effects stress list holds 50 fps on the Galaxy S9 and 60 on the iPhone 8 while scrolling, measured as the 1.14 effect benches were ([Performance.md](../Performance.md#drawing-effects)). Windows GPU surfaces (UI-thread compositing) are measured too, but don't gate.
- **D3 The autocomplete's sheet for phones.**
  - **API:** `SuggestionsPresentation` (`SkUiAutoCompletePresentation`: `Dropdown`, the default and 1.20's behavior; `Sheet`; `Auto`, a sheet on phones and the dropdown elsewhere) on `SkUiAutoComplete` and `SkUiCoreAutoComplete`.
  - **The sheet:** a tap on the field (or typing its first character, by `MinimumPrefixLength`) opens a sheet at its large detent. At its top is a field of its own, with the control's text, placeholder, keyboard and fonts, focused. Under it is the same suggestion list, fed by the same `SkUiAutoCompleteModel`. Choosing closes the sheet and writes the item's text back (`WriteBack`). Closing with free text writes it back when `AllowsFreeText`, and otherwise restores the text from before. The SkUi\* control opens an `SkUiSheet`, the Core control an `SkUiCoreSheet` (both on the shared controller since 1.20).
  - **Not changed:** a `PopupPresenter` set on the control still wins over the presentation.
- **D4 A loop's item changes keep its realized views.** `ChangeLoopItems` (`SkUiVirtualStackEngine`) maps each realized slot through the change, as `Normal` mode does: an insertion or removal shifts the slots after it in every copy, a replacement rebinds only that item's views, and a move moves them. Only removed items' views are released. `Reset` keeps releasing everything. The first item that shows stays where it shows, as today.
- **D5 Scroll bars for feeds and loops (L2, cut line).** Agreed 14 December 2026 as proposed:
  - **`Loop`:** the bar maps one round, not the strip. The thumb shows the first visible item's place among the items and jumps to the start as the list wraps. Dragging the thumb scrolls within the current round, the shorter way, as `ScrollToIndex` does. This replaces today's advice to hide the bar.
  - **`InfiniteFeed`:** the bar maps the loaded items with the engine's estimate, as in `Normal`, but holds its size while more items load, so the thumb moves back instead of jumping.
  - **The alternative the roadmap named:** a thumb that shows direction and speed (centered at rest, pushed toward the scroll's direction by its velocity). Simpler to draw, but it can't be dragged to a place. Picked here only if the first form turns out wrong on a device.
  - **Where:** the scroll view asks its content for a bar mapping through an internal interface the virtual stacks implement. `SkUiCoreScrollBar` and the SkUi\* scroller's bar read it. No public interface changes in 1.x.
- **D6 MAUI's `SelectionMode` in bindings.** A public `SkUiSelectionModeConverter` (`IValueConverter`, with a static `Instance`) maps MAUI's `None` / `Single` / `Multiple` to `SkUiSelectionMode` and back. `SingleDeselect` maps back to `Single`. A cast would be wrong: `Multiple` is 2 in MAUI and 3 in SkiaUi. The migration checker (`skiaui-migrate`) inserts it into bindings whose source is MAUI-typed. [Migration.md](../Migration.md) gains the row. The event argument types stay [held for 2.0](../design/Roadmap.md#held-for-20).
- **D7 An empty optional date or time.** First check what MAUI 11's `DatePicker` and `TimePicker` show for `null` on iOS, Mac Catalyst, Android and Windows (the gallery saw today's date on Apple).
  - **If they agree:** match them with an opt-in `NullValueDisplay` (`Placeholder`, the default and today's behavior; `DefaultValue`, which shows `DefaultHighlightedDate` / the time default, greyed as a placeholder) on the date, time and date-time pickers of both layers.
  - **If they differ:** document SkiaUi's choice and the setting in [Migration.md](../Migration.md) and the migration skill.
- **D8 A tint for a button's image.** `ImageColor` (`Color?`, default `null`: drawn as it is) on `SkUiButton`, `SkUiImageButton` and their Core twins. It is applied at draw time as an `SrcIn` color filter on the image paint, not as a decode-time `SkUiTintTransformation`, so changing it (or the disabled state's color) never decodes again. A vector source's own `Color` stays the way to tint a file that uses `currentColor`. Disabled buttons draw the tint at the look's disabled opacity, as their text. [Migration.md](../Migration.md) points the toolkit's `IconTintColorBehavior` on a button to it.
- **D9 Press feedback on tappable spans.**
  - **Drawing:** a span with a tap recognizer (SkUi\*) or `Tapped` handler (Core) shows a highlight while pressed, a rounded fill over its runs' boxes. The look draws it (`DrawSpanPressHighlight`, the press overlay's color by default), and it is on by default. Spans get `ShowsPressEffect` (`bool`, default `true`) to turn it off.
  - **Mechanism:** the label keeps the pressed span's index from `SkUiSpanTapGestureRecognizer` and re-records only its content on press and release. The run boxes come from the layout's hit boxes, which span taps already use.
- **D10 One fitted size for a group of labels (T2, cut line).**
  - **API:** `SkUiTextFitGroup` (a plain object the app creates and shares), set as `FitGroup` on `SkUiLabel` and `SkUiCoreLabel` (and so on buttons).
  - **Behavior:** each label in a group fits as today, and the group draws all of them at the smallest scale among them. Fitted text is laid out at its base size and drawn with a canvas scale ([SkUiLabel.md](../controls/SkUiLabel.md)), so a change in the group's scale re-records the members and lays out nothing.
  - **Lifetime:** the group holds its labels weakly (`SkUiWeakEvent`) and recomputes after measure, once per frame.
  - **Limit:** only shrink-to-fit takes part; grow and tighten stay per label.

## Phase B: backdrop blur (F10, D2, M)

Touch points: `SkUiRenderProps.cs` (470 lines: the plain props, `LayerBounds`), `SkUiCompositor.cs` (1,249: the node draw around its opacity layer and shadow, about line 880), `SkUiRenderRecorder.cs` (`Paint`, the immediate painter), `SkUiGpuWarmUp.cs`, `SkUiMotion.cs` (the pattern for `SkUiTransparency`), the demo's `EffectsStressPage` (the device measurement). `SkUiCompositor.cs` is large and coordinating: no other package touches it during this phase.

- **B1** Spike on a branch: a hard-coded backdrop save-layer for one bar over `EffectsStressPage`, measured on the Galaxy S9, the iPhone 8 and Windows; numbers into [Performance.md](../Performance.md#drawing-effects). *Stop unless D2's bar holds.* *Done 11 December 2026, the bar holds* (branch `spike/1.21-backdrop-blur`): on the Galaxy S9 the bar scrolls at 58–60 fps over the 400-card list, 2–4 ms more render time per frame than the baseline (about an opacity layer on every card), on both layers; Mac Catalyst 60 fps, 1.3 ms more; nothing re-records; the blur checked on screen on both. Numbers: [Performance.md](../Performance.md#backdrop-blur-121-spike). Found: `DrawColor` blends with `Src` by default, so the tint must be drawn with `SrcOver`. The iPhone 8 was skipped (11 December 2026); Windows not measured yet (it doesn't gate).
- **B2** The two members on both layers, validation, fluent setters, `TwinParityTests`; the props fields; a change marks props dirty only.
- **B3** The compositor: the cached filter per node, the clip, the backdrop save-layer and the tint; disposal on replace and node removal. *Check:* a `SkUiFrameRenderer` test with a scrolling list under a blurred bar re-records the bar zero times over 60 frames; output pixels under the bar differ from the unblurred content and match a reference blur within a tolerance.
- **B4** The fallback: software surfaces and `SkUiTransparency` (OS readers per platform, override). *Check:* tests of the fallback's pixels on a raster surface and with the override.
- **B5** The immediate painter draws the fallback; the GPU warm-up draws one backdrop save-layer, so the first blurred frame compiles nothing.
- **B6** Bench `backdrop-blur-scroll` (headless: re-records and UI-side cost; added through `TrySet` so older baselines build), gallery page next to the shadows page, control docs in [ControlLook.md](../design/ControlLook.md) and a page section for `SkUiView`, [RenderingPipeline.md](../design/RenderingPipeline.md) (a composite-time effect), changelog.
- *B2–B6 built 11 December 2026* (branch `feature/1.21-backdrop-blur`): the members on both layers, `SkUiBackdrop` (props from the view, the shape, the fills), the compositor's blur before the opacity layer (so a translucent view still blurs) and the tint with the body, the raster and reduced-transparency fallback (`SkUiTransparency`, `BackdropBlursOnRaster` for tests), the immediate painter's fallback, the GPU warm-up, `BackdropBlurTests` (14), the gallery's `BackdropBlurDemoPage`, bench `backdrop-blur-scroll` (device), docs. **Changed from D2:** the props hold one immutable `SkUiBackdropStyle` reference (null without a blur) instead of four fields, after the headless bench showed every scenario allocating 1–7 % more with 44 bytes more per node; the tint is filled after the node's clips with the body, not inside the backdrop layer; below full opacity the opacity layer itself takes the blur as its backdrop, so the blur, tint and body fade as one group (PR #205 review); Windows' setting is `UISettings.AdvancedEffectsEnabled`.

## Phase L: lists (D4, D5)

Touch points: `SkUiVirtualStackEngine.cs` (2,372 lines; `ChangeLoopItems` at about line 781 releases every view, the item-change paths at lines 850–940 call it), `SkUiCoreScrollBar.cs`, the SkUi\* scroller's bar, `VirtualScrollModeTests`. L1 and L2 both edit the engine: one after the other.

- **L1** Loop item changes keep the realized views (D4, S–M). *Check:* `VirtualScrollModeTests` gain insert / remove / move / replace cases that count views created and released, in both directions and on the Core stack; bench `collection-changes` within noise. *Built 14 December 2026* (branch `1.21-implementation`): `ChangeLoopItems` keeps the views of untouched items (`KeepLoopViews`, `PlaceLoopViews`): each goes to its item's slot, the copy the kept item showed in becoming the middle one, and the slots between the views are realized; a gap of more new slots than were realized cuts the views past it (a large insertion realizes what shows, not all of it). A move releases the moved items' views, as `Normal` mode does (D4 said "moves them"). Eight new `VirtualScrollModeTests` (insertions before, among and after what shows, removal, replacement, move, a 500-item insertion, the Core stack), all failing before. The bench catalog has no `collection-changes` scenario; the change runs only for a loop's item changes, so no bench was run.
- **L2** Scroll bars for feeds and loops (D5, M, cut line). *Check:* tests of the thumb's place and size across a wrap, a drag on the thumb in a loop, and a feed loading more; the control page's advice to hide the bar replaced.
  - *Built 14 December 2026* (`LoopAndFeedScrollBarTests`: a loop's thumb place and length across a wrap both ways, a thumb drag within the round and past its ends, a feed loading more directly in its scroller and under a header, the Core stack; all failing before). `SkUiVirtualStackEngine.ScrollBarMapping` gives the round (start and length) or the feed's hold through `ISkUiScrollBarSource` on both stacks; `SkUiScrollController.ScrollBarMapping` asks the scroller's content (a feed also one level down, under a header); the thumb's scroll link wraps its input every round (`SkUiRenderLink.Period`), so the compositor moves it during flings as before. Deviations: "the shorter way" applies to `ScrollToIndex`, not to a thumb drag, which stays within the round it started in (the thumb cannot leave it).

## Phase U: the autocomplete's sheet (D3, M)

Touch points: `SkUiAutoComplete`, `SkUiCoreAutoComplete`, `SkUiAutoCompleteController`, `SkUiAutoCompleteModel` (unchanged unless U1 finds otherwise), `SkUiSheet` / `SkUiCoreSheet` and their shared controller.

- **U1** `SuggestionsPresentation` and the idiom check for `Auto`, on both layers.
- **U2** The sheet's content: its field, the list, writing back and restoring the text, Back and Escape. *Check:* `AutoCompleteTests` cases for choosing, free text kept and refused, closing by the scrim; the leak scenario `AutoCompleteSuggested` run with the sheet presentation.
- **U3** Gallery: a presentation picker on `AutoCompleteDemoPage`; docs; changelog.
- *U1 to U3 built 14 December 2026* (`AutoCompleteSheetTests`, the leak scenario `AutoCompleteSuggested` with a sheet on both layers): `SkUiAutoCompleteSheet` beside the dropdown, driven by the shared controller. Deviations: both layers open an `SkUiSheet`, not the Core control an `SkUiCoreSheet`, because the list is the dropdown's drawn SkUi list (the Core control's dropdown is that list too), so one sheet serves both; the sheet opens when the field takes focus (a tap, Tab, a screen reader), and the field gives its focus up first, so the sheet does not hand it back on closing (which would open it again); at full height with the default look's `SheetTopMargin` of 0 there is no scrim to tap, so it closes by Back, Escape, a drag or the return key. Device feel (the keyboard over the sheet's list) joins the verification backlog.

## Phase P: parity (D6, D7, D8, S each)

- **P1** `SkUiSelectionModeConverter` with tests (each value both ways, a binding from a MAUI-typed source), the migration checker's rule, [Migration.md](../Migration.md), the skill's reference. *Built 14 December 2026* (branch `feature/1.21-selection-mode-converter`): the converter (each direction converts to the enum the binding's target type asks for, so it also works one-way-to-source and from a drawn source into a MAUI target; anything else gives `UnsetValue`) with `ToSkUi` / `ToMaui` for code, `SelectionModeConverterTests` (a binding without it fails and leaves the list at `None`), and the checker's rule: a `SelectionMode` binding on `SkUiCollectionView` / `SkUiPicker` (or a class derived from them) whose source property is MAUI's `SelectionMode` in the project's C# (the `x:DataType` class, else the only type the property name has; toolkit `[ObservableProperty]` fields included) gains the converter under `--fix`.
- **P2** The MAUI 11 check of D7 on the four platforms, recorded in [Review-Gallery-2026-11.md](../design/Review-Gallery-2026-11.md#g8-empty-optional-date-or-time); then the setting or the docs D7 picks. *Done 14 December 2026 from MAUI's source, not on devices:* MAUI 10 and 11 show an empty field for `null` on all four platforms, with defaults of today and 00:00, as SkiaUi; neither of D7's branches fits exactly (they agree, and SkiaUi already matches), so no setting was added and the migration guide and skill say it. Seeing it on the four platforms joins the verification backlog.
- **P3** `ImageColor` on the buttons of both layers. *Check:* pixel tests (tinted, untinted, disabled), a tint change records again and doesn't load the image again; `TwinParityTests`; gallery: the button page's image options. *Built 14 December 2026* (branch `1.21-implementation`): the image drawn into a layer whose paint has the `SrcIn` color filter (`SkUiImageButtonDrawing.BeginImageColor`: the look's `DrawImage` takes no paint), on the four buttons; an image button fading in makes its fade's drawable again on a change; the GPU warm-up draws one such layer; `ButtonImageColorTests` (5); the gallery's Button and ImageButton pages. Extended 14 December 2026 at the review of the branch: `ImageColor` moved down to `SkUiImage` / `SkUiCoreImage` (the image buttons inherit it), drawn in `PaintImage` with a layer (bounded to the image's area for `AspectFit` and `Fill`, which stay inside it); placeholders take it while `TransformPlaceholders` is on (`ImageColorTests`, a fade case in `ImageFadeTests`); the Image page gains the choice. D8 had scoped it to buttons because images could already tint through `SkUiTintTransformation`, which decodes once per color.

## Phase T: text (D9, D10)

Touch points: `SkUiLabel.cs` (`SpanTakesPress`, the span tap wiring), `SkUiCoreSpan.cs`, `SkUiSpanTapGestureRecognizer.cs`, `SkUiRichTextLayout` (run boxes), `SkUiTextFit.cs` (`Helpers`). T1 and T2 both edit the labels: one after the other.

- **T1** Span press feedback (D9, S–M). *Built 14 December 2026* (`SpanPressTests`): `SkUiLook.DrawSpanPressHighlight` with `SkUiSpanPressPaint` (the boxes, one per line, and the span's text color), `SkUiSpan.ShowsPressEffect` (attached) and `SkUiCoreSpan.ShowsPressEffect`; HTML links too. Deviation: the default highlight is the span's text color at a fifth of its opacity, not the press overlay's dark tint, which barely shows on dark backgrounds; a span's boxes on a line run from its first piece to its last. *Check:* a press on a span re-records that label only and shows the highlight over each of its runs (a span wrapped over two lines, right to left); a press beside it shows nothing; `ShowsPressEffect = false`; both layers.
- **T2** `SkUiTextFitGroup` (D10, M, cut line). *Check:* three labels of different lengths in a group draw at the smallest one's scale; a text change in one rescales the others without a layout pass; a collected label leaves the group (`MemoryLeakTests` scenario `TextFitGroupShared`).
  - *Built 14 December 2026* (`TextFitGroupTests`, measuring each member's drawn ink; the leak scenario `TextFitGroupShared`, which fails with a strong reference). Deviations: members are held by `WeakReference`, not `SkUiWeakEvent` (the group calls them, they do not subscribe); the group is settled by the frame renderer after layout and before recording (`SkUiTextFitGroup.SettleStale`, for groups a member's text, arranged size, detaching or any `IsVisible` change marked), and each member checks its own fit when it records; a member counts while it is shown (`IsShown`, Core `IsShownNow`), so one removed or under a hidden parent drops out; a member's lines stay broken at its own scale and are drawn at the group's. The gallery's Label page shows three buttons with a `FitGroup` toggle.

## Docs, demo and release

Each phase updates:

- **Control pages:** [SkUiAutoComplete.md](../controls/SkUiAutoComplete.md), [SkUiVirtualVerticalStackLayout.md](../controls/SkUiVirtualVerticalStackLayout.md) (scroll modes), [SkUiLabel.md](../controls/SkUiLabel.md) (span feedback, fit groups), the button and date / time picker pages.
- **Design docs:** [RenderingPipeline.md](../design/RenderingPipeline.md) and [ControlLook.md](../design/ControlLook.md) (backdrop blur), [ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md) (loop changes, bars), [Accessibility.md](../design/Accessibility.md) (reduce transparency).
- **Status pages:** [Requirements.md](../design/Requirements.md) (FR-21 done, L2 shipped), [Roadmap.md](../design/Roadmap.md).
- **Release notes:** the changelog under `## Unreleased`.
- **Migration:** [Migration.md](../Migration.md) and `plugins/skiaui-migration` (P1, P2, P3).
- **Demo:** gallery pages marked `ChangedIn` / `Changes` in `ComponentDemos.cs`.

## Order and sizes

| Order | Work | Size | Parallel |
| --- | --- | --- | --- |
| 1 | B1 (spike), P1, P2 (the MAUI check) | S, S, S | Yes. B1 needs the phones; P2 needs the four platforms |
| 2 | B2–B6 (if B1 passes), L1, U, P3, T1 | M, S–M, M, S, S–M | Yes: B alone in the compositor, L1 alone in the engine, T1 alone in the labels |
| 3 | L2, T2 | M, M | Yes. Cut line: what is not done by the release goes to 1.22 |

`SkUiCompositor.cs`, `SkUiVirtualStackEngine.cs` and `SkUiViewHandler.cs` are large coordinating classes: never two running packages on the same one.

## Not in 1.21

- The charts package (F4), Lottie (F8), the data grid (F9), full SVG.
- A blurred backdrop that includes hosted native views, or reaches past its surface; animating the blur radius on the render thread.
- MAUI's own selection types on the collection view, and the Core API changes held for 2.0.
- A device pass of the [verification backlog](../design/Roadmap.md#verification-backlog). Only phase B's spike needs the phones before it ships. The rest of the new items join the backlog until run.

## Verification

- **Tests and build:** headless suite green on net10.0 and net11.0. The library at 0 warnings (trim and AOT analyzers included).
- **Benches:** `scripts/bench.sh --baseline HEAD` within noise for phases that touch hot paths: B (every node's draw gains a check), L1 (item changes), T1 (label recording).
- **Device checks:** B1 on the Galaxy S9, the iPhone 8 and Windows, before phase B goes on. The rest (the blur's look per platform and with reduce transparency, the autocomplete sheet with the soft keyboard and screen readers, the loop's bar under a finger, span feedback under a finger) goes on the verification backlog until run.
