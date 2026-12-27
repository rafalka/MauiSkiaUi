# SkUiMauiContentView

Hosts a real MAUI `VisualElement` (Entry, Editor, WebView, …) as a **native overlay** on the standalone root (FR-16).

**MAUI counterpart:** none (SkiaUi hosting pattern). Do **not** use Skia reimplementations of Entry/Editor/WebView.

## How it works

The placeholder participates in SkiaUi measure/arrange. The wrapped control's platform view is added as a sibling of the Skia surface inside `SkUiOverlayContainer`. The node never takes drawn pointers, so taps and text input go to the native control (drags are the exception, below). Position uses `ComputeRootRelativeFrame()` (Frame offsets + `TranslationX`/`TranslationY` up the hosted ancestor chain, minus scroll offsets, also of a `SkUiScrollView` that is the surface's root); a translation change of the host or any drawn ancestor places it again (a pan that moves a sheet, the end of an animation).

**While an ancestor animates:** a live native view cannot follow an animation that runs on the render thread (`AnimateAsync` of the host or a drawn ancestor, a collection view's item moves). Meanwhile it is hidden and a snapshot of it drawn, which moves, scales and fades with the drawn content, in every `ScrollMode`; when the animation ends the live view comes back, placed at the end value. A focused control stays live, and shows in place when the animation ends. This applies to the native views in the animated subtree when the animation starts: one added later (a row a list realizes meanwhile) stays live where the view's own values place it, and one whose container moves out of the animated subtree meanwhile keeps its snapshot until the animation ends.

**Under drawn overlays (1.20):** a native view shows above the drawn surface, so a drawn overlay (an open [`SkUiSheet`](SkUiSheet.md), a dialog, the popups of `SkUiSheetPopupPresenter`, an autocomplete's list) could not cover it. While one covers part of what shows of it, the native view is frozen instead: captured, hidden and drawn as its snapshot under the overlay, so it takes no input, and a focused control is unfocused first (on Android its soft keyboard is hidden with it). One that cannot be captured is hidden. It is live again as soon as nothing covers it. On Windows captures are asynchronous: until the capture arrives, the live view still shows over the overlay as it opens (a bottom sheet starts off its edge and a dialog transparent, so little of them is under it by then). What covers it: a modal sheet's scrim (its whole bounds); a sheet that is not modal, only its panel (the band from its edge as far as it shows or is going to, and as far as it can open while the user drags or flings it); a list on the overlay, its own bounds. A native view inside a sheet is frozen only by an overlay opened over that sheet. A control focused while covered (by the app) stays live, as focused controls always do. A native view that scrolls under a panel that is not modal freezes, and comes back live when it scrolls out from under it. This is the first form of overlay masks: true masks (native views clipped to what shows around the overlay) are on the backlog.

**Clipping:** the overlay is clipped to the viewports of ancestor scrollers and to ancestors with `ClipToBounds`, so a scrolled control never covers drawn content around the scroller and cannot be touched outside it. That excludes what views drawn over the scroller cover (its [`ViewportInsets`](SkUiScrollView.md#how-it-works), a list's sticky header and footer): native views show above the drawn surface, so one scrolled under a translucent bar is cut off at the bar instead of showing through it. The soft keyboard does not clip it (it shows over the native view by itself). While an [`SkUiExpander`](SkUiExpander.md) animates, it clips its native content too.

**Visibility:** the native view is hidden while the host or any drawn ancestor is invisible (`IsVisible="False"`, the collapsed content of an expander), and shown again when they are.

**Costs:** each host in a drawn tree watches `IsShown` while parented, so on a page with hosted native views the shown tracker walks the hosts' branches when views are reparented or change visibility, instead of returning at once. Views that move (an animating expander's siblings) walk their subtree to reposition native views only on surfaces that show any. Live placement while scrolling allocates nothing per frame on Android, and an overlay whose placement did not change (one scrolled out) is not measured or laid out again (1.14).

**Drags that start on the native control** also reach the drawn scroll view around it. Once the drag is clearly a scroll (past the touch slop along the scroller's axis), the native touch is cancelled and the drawn list scrolls. Taps, text selection and cursor placement stay native. Controls that scroll their own content (WebView, Android Editor) keep their native scrolling. Implemented on Android and iOS / Mac Catalyst. On Windows it applies to touch and pen only; mouse drags keep text selection.

**Mouse wheel and trackpad** over a native control scroll the drawn list around it on Windows and, since 1.22, on Mac Catalyst and iPad; there a trackpad pinch also reaches the drawn views around it. A control that scrolls its own content (a web view, a long `Editor`) keeps the wheel, on Mac Catalyst and iPad also at its end.

**While scrolling** (`ScrollMode`):
- **Auto** (default): snapshot on Android / Windows, live on iOS / Mac Catalyst.
- **Snapshot:** while an ancestor scroller moves, the native view is hidden and a bitmap of it is drawn, so it moves exactly with the drawn content (even during render-thread flings while the UI thread is busy). It is restored `SnapshotRestoreDelay` after scrolling stops. A focused control stays live.
- **Live:** the native view is repositioned on every offset change.
- **With a screen reader (1.22):** live in every mode while one runs (not on Windows): a hidden view loses the reader's focus. `UsesSnapshotWhileScrolling` still gives what the mode says.

Replacing `Content` while a snapshot shows drops it and captures the new control (or shows it live when it cannot be captured yet). On Windows captures are asynchronous: a capture of an earlier control that completes after a replacement, a restore or a mode change is discarded, never drawn.


## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).


## How to use

```xml
<sk:SkUiMauiContentView HeightRequest="160">
  <Editor Placeholder="Native Editor" />
</sk:SkUiMauiContentView>
```

## Key properties

`Content` (`VisualElement`), `SetContent`. Content must be unparented and handlerless when assigned.
`ScrollMode` (`SkUiOverlayScrollMode`), `IsShowingSnapshot`, `UsesSnapshotWhileScrolling`; static `SnapshotRestoreDelay` and `HighlightSnapshots` (diagnostics).

## Differences / v1 limits

| Topic | Behavior |
| --- | --- |
| Paint | Does not draw the live control into Skia |
| Transforms | Follows ancestor translations; no rotation/scale/opacity composition through ancestors (a snapshot follows them while they animate on the render thread) |
| Scroll | Clipped to scroll viewports; snapshot while scrolling on Android / Windows (configurable) |
| Drawn content over overlays | Drawn overlays on the surface's overlay layer (sheets, dialogs, an autocomplete's list) freeze the native views they cover as snapshots (1.20); other drawn content in the page cannot cover a native overlay (no true masks) |
| Platforms | Overlay hooks are no-ops on headless `net10.0` tests |
| Native size | What the control asks for, without a size request too (on Windows the overlay's placed size is taken off while it is measured) |
| Native size changes | Measured again when the control gets its platform view; later changes of its native size (an Editor that grows with its text) are not followed: give it a size request |

## Related

[ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md) · Regression suite and device checklist: [Testing.md](../design/Testing.md#hosted-controls-a6) · Gallery: `MauiContentViewDemoPage`, "Native overlays in ScrollView" (`OverlayScrollingDemoPage`)
