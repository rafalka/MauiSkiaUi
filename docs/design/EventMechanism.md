# SkiaUi event / gesture mechanism

Design and status of **FR-15** in [Requirements.md](Requirements.md): one shared gesture mechanism for the drawn tree, used by SkUi* views and Core nodes alike.

## Goal

- Most controls stay inert to input (e.g. `SkUiLabel`) and do not block what is underneath.
- Apps opt a control into gestures via **events** and / or **commands** (`Tapped` / `TappedCommand`, `LongPressed`, `Swiped`, …).
- Interactive controls (`SkUiButton`, toggles, Core buttons) handle taps and press feedback by default.
- Competing gestures resolve predictably:
  - taps versus scrolling;
  - a horizontal carousel inside a vertical page;
  - a slider inside a scroller;
  - pinch versus pan;
  - drawn versus native ancestors.

## Decision summary

| Topic | Choice |
| --- | --- |
| Primary API | **SkiaUi-owned** recognizers and a **gesture arena**; MAUI `GestureRecognizers` are not used for drawn trees |
| Layers | One implementation for SkUi* and Core: hit-testing over the shared render tree (`ISkUiRenderable`), recognizers on any node |
| Gestures | Tap, double tap, long press, swipe, pan, pinch / rotate, raw pointer; scrolling is a built-in recognizer of scroll views |
| Hit region | **Arranged bounds** (FR-11); clip / mask is paint-only; children of a scroll viewport are hit only inside the viewport |
| `InputTransparent` / invisible | Skipped with the subtree: pointers reach what is underneath. A container with `CascadeInputTransparent` off is skipped alone (`ISkUiInputNode.HitTestsSelf`): its children are still hit, while its own recognizers, hover, tooltip and scrolling are off |
| Disabled (`IsEnabled = false` on either layer, cascading as MAUI's, or a button whose command cannot execute) | **Blocks**: hit, but neither it nor its subtree reacts; the continuous gestures of its ancestors (scrolling, pans, swipes) still compete, so a scroller around it scrolls |
| Passive nodes | Transparent to pointers: the search continues **underneath** (z-order) at that point |
| Unhandled at the target | **Ancestors** on the hit path also compete (their recognizers are in the arena), so both rules apply: passive nodes pass through, and participating ancestors compete |
| Press feedback | **Immediate** when uncontested. After **`PressDelay` (100 ms)** when an ancestor competes (e.g. a scroll view), and never shown if the ancestor wins first. Of tappable views inside each other only the innermost under the finger, which gets the tap, shows it (a button on a card: not the card) |
| Thresholds | App-wide `SkUiGestureSettings` (touch slop 10 DIPs, press delay 100 ms, long press 500 ms, double tap 300 ms / 40 DIPs, swipe 100 DIPs or 800 DIPs/s, fling 40–3000 DIPs/s); per-recognizer overrides where useful |
| Multi-touch | One arena **per pointer**; independent presses (two buttons at once); pinch spans two pointers |
| Raw touch | `ISkUiView.Touch` / `SkUiCoreNode.Touch` is the **entry point** for a surface root. Custom interaction uses `SkUiPointerGestureRecognizer`, not a `Touch` override (**breaking**: `Touch` is no longer virtual) |
| Native ancestors | Coordinated at the surface: native parents are held back while a drawn continuous gesture may claim or owns the touch; on iOS / Mac Catalyst their tap and long-press recognizers fail for touches a drawn tap takes |
| Hover | Outside the arena: `HoverMoved` / `HoverExited` samples set `SkUiView.IsPointerOver` on the hovered view and its ancestors (MAUI's `PointerOver` visual state); see **Hover** |
| MAUI `GestureRecognizers` | Tap, swipe, pan, pinch, pointer and (MAUI 11) long-press recognizers run in the arena on drawn views, so gesture XAML ports unchanged; drag and drop and platform behaviors are reported, not run. See **MAUI gesture recognizers** |

## Architecture

```
Platform pointer (GL / Metal surface, MAUI SKCanvasView)
        │  DIPs + pointer id (surface root coordinates)
        ▼
SkUiPointerRouter (one per surface root)
        │  Press: hit-test once through the drawn tree (SkUi* + Core)
        │         → topmost node that participates (has recognizers) or blocks (disabled)
        │           (a node with HitTestsChildren = false, a shimmer's content skeleton, is tried without its subtree)
        │           inside each node's arranged rectangle, or where it reaches past it (HitsOutsideBounds: a thin
        │           dragger's touch area, a text field's message below a fixed height); a node whose own rectangle
        │           is larger than what it draws hits itself only where HitsSelfAt says (a sheet's track: over the
        │           sheet), so the search goes on underneath elsewhere (the scrim, the page)
        │         → then, only while some node has a hit slop (HitSlop / MinimumTouchTargetSize, tracked weakly per UI
        │           thread by SkUiHitSlop), the node whose slop holds the point, if the search found nothing there or an
        │           ancestor of it (a row, a scroller); cut by its ancestors' clips; the nearest of several wins
        │  Arena: recognizers of that node, then of each ancestor up to the root (innermost first)
        ▼
SkUiGestureArena (one per pointer)
        │  every member sees Pressed / Moved / Released
        │  Claim() → winner; the others are rejected (press states cleared, pans cancelled)
        │  last member standing wins by default; on release an undecided arena is won by the innermost member
        ▼
Recognizers raise events / commands on their owner (UI thread)
```

- **Built-in recognizers exist only while used.** A node's tap recognizer exists while it has `Tapped` handlers, an executable `TappedCommand`, an intrinsic tap (buttons, toggles) or double-tap handlers. A view whose `RunsTappedCommand` is `false` (a host that hands its command to the node it draws) leaves `TappedCommand` to that node: it takes no tap, activation or focus for it. Long press, swipe, pan and pinch recognizers exist while their events or commands are set.
  - Recognizers live in a per-node gesture set that is allocated on first use. Passive Core nodes carry one null field.
- **Validation per event:** members whose element was detached, hidden, made input-transparent or disabled are rejected. Detaching a subtree cancels its gestures, so press states never stick.
- **Coordinates:** recognizers receive surface-root DIPs (`SkUiPointer.Position`). `GetPosition(element)` maps through the current transforms and scroll offsets.
- **Modifier keys:** every sample carries the modifier keys held then (`SkUiTouchEvent.Modifiers`, `SkUiPointer.Modifiers`: `SkUiKeyModifiers` Shift, Control, Alt, Command), and a tap those of its last release (a collection view's extended selection). From Android's `MotionEvent.MetaState` (GPU surfaces; Meta is `Command`), UIKit's `UIEvent.ModifierFlags` (iOS 13.4+, Mac Catalyst) and, on Windows, the keyboard state read while SkiaSharp's pointer event is dispatched. Android's software surfaces (SkiaSharp's touch events) report none. Headless tests set them on the synthetic samples.
- **Devices:** every sample says what produced it (`SkUiTouchEvent.Device`, `SkUiPointer.Device`: `Touch`, `Mouse`, `Pen`), from the platform's pointer kind (Android tool types, UIKit touch types: the iPad pointer and everything on Mac Catalyst are `Mouse`, the Apple Pencil `Pen`; WinUI and SkiaSharp device types). Pull-to-refresh uses it to leave mouse drags out unless allowed (`IsMousePullEnabled`).

### Recognizers

| Recognizer | Claims when | Events |
| --- | --- | --- |
| `SkUiTapGestureRecognizer` | Wins by default (innermost on release); resigns past the touch slop | `Tapped`, `DoubleTapped` (single taps wait `DoubleTapTimeout` only when double taps are handled), `PressedChanged` |
| `SkUiLongPressGestureRecognizer` | After `Duration` within the slop | `LongPressed` |
| `SkUiPanGestureRecognizer` (`Axis`, `TouchPoints`) | Past the slop along its axis (that axis dominating); with several `TouchPoints`, once their middle is, while exactly that many fingers are down | `PanUpdated` (Started / Running / Completed with velocity / Canceled) |
| `SkUiSwipeGestureRecognizer` (`Direction`, `Threshold`) | Past the slop in an allowed dominant direction (resigns otherwise) | `Swiped` on release (distance ≥ threshold, or a fast flick) |
| `SkUiPinchGestureRecognizer` | Two pointers, when the distance changes past the slop or rotation > 5° | `PinchUpdated` (Scale, TotalScale, Rotation, TotalRotation, Origin) |
| `SkUiPointerGestureRecognizer` | On press (`ClaimOnPress`, default) | `Pointer` (Pressed / Moved / Released / Cancelled) |
| Scroll (internal, scroll views) | Past the slop along an enabled axis in a direction it can move; immediately when pressed during a fling | Scrolls; chains the remainder / fling outward ([ScrollingAndCollectionViews.md](ScrollingAndCollectionViews.md#gestures-and-nesting-rules-implemented)) |

### Pans with several fingers (1.22 B10)

`SkUiPanGestureRecognizer.TouchPoints` (1 by default) is the number of fingers that pan, for recognizers in `Gestures`, on Core nodes and for MAUI's. The view's own `PanUpdated` is a one-finger pan.

- **Start and end:** it starts while exactly that many fingers are down on the view, once their middle has moved past the touch slop since the last of them came. Totals and velocity are the middle's. One more finger before the start holds it back until it lifts, so pans of two and of three fingers can share a view; once the pan runs, another finger is ignored. It completes when one of its fingers lifts (the others stay tracked: a finger put back pans again) and is cancelled when one is taken away. Fingers released without a pan leave their arenas, so taps go on. A change of `TouchPoints` applies once the tracked fingers are up.
- **Drags wait for it:** the middle moves half as far as the first of two fingers, so the first finger's own drag would always claim first. While the pan has its fingers down (or more, as it starts once the further ones lift) and has not started (`HoldsDrags`), the drags in the same arena wait (`WaitsForFingers`): those of the same view (its one-finger pan, its swipe) and those around it (a scroller, pull to refresh, a swipe view), not those of views inside it, as the innermost wins. They go on when a finger lifts, or once the fingers drag along an axis the pan does not take, from where the finger is then: what it moved while they waited counts neither for the distance nor for the velocity. A one-finger drag that started before the second finger came keeps the gesture.
- **With a pinch on the same view** the first past its own threshold wins: fingers moving together pan, apart (or turning) pinch. Platforms deliver a frame one finger at a time, and after the first finger's sample, fingers moving together look as if they moved apart. So both compare after whole rounds of samples (`SkUiFingerRounds`: each finger reported, or one reports again while the others rest). Past both thresholds in one round, two fingers pinch when the line between them changed by more than their middle moved, whatever the recognizers' order. A pinch without such a pan compares after every sample, as before.
- **One-finger pans** take the path they had, with no list of fingers. Without a multi-finger pan on the view they also run while a second finger is down (MAUI's do not).

### Public surface

- **Events on `SkUiView`:**
  - `Tapped`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`.
  - Bindable `TappedCommand`, `DoubleTappedCommand`, `LongPressedCommand` and `SwipedCommand` (+ parameters; the swipe parameter defaults to the direction).
  - `SwipeDirections`, `PanAxis`, `IsPressed`.
  - The `Gestures` collection for custom recognizers.
- **Core nodes (`SkUiCoreNode`):** the same events, `SetSwipeDirections`, `SetPanAxis`, `AddGestureRecognizer` / `RemoveGestureRecognizer`, and `AutomationId`.
- **Controls:** `SkUiButton.Clicked` / `Command`, toggles and Core buttons use the intrinsic tap.
- **`SkUiGestureSettings`:** app-wide thresholds.
- **`SkUiDiagnostics.SimulateTap` / `SimulateTapAt` / `HitTest`:** for tests and automation. `SimulateTapAt(root, point)` and `SimulateTap(element, releaseOnlyIfTap)` return an `SkUiSimulatedTap`: the element hit, the recognizer that won the press (`Winner`; also when its own handler ended the press: the arena ends once per pointer, and a winner the release's handler disabled or detached stays the release's winner), whether it is a tap (`IsTap`: a discrete recognizer), whether a real touch would be left to native views around the surface (`PassedToNative`: on iOS / Mac Catalyst what the native tap gate reads at release, on Android / Windows whether the surface left the press unhandled; a native view hosted on the surface is not pressed and reports it) and whether the press was released. With `releaseOnlyIfTap` (the default of `SimulateTapAt`), a press that a release without movement would not end in a tap is cancelled instead of released (the arena's winner, else its innermost member that stays for the sweep, takes such a release: unclaimed members that `ResignsOnStillRelease` (pans, scrollers, swipes, long presses) leave first; a scroller around a label is not a tap, a tap around a scroller is; `SimulateTap(element, …)` also cancels a press another element's recognizer would take, whatever `releaseOnlyIfTap` says), so a failed automation tap leaves no fling or pressed state; `SimulateTap(element)` keeps returning only the hit and always releases.

## MAUI gesture recognizers

MAUI connects `View.GestureRecognizers` only to views with a native view. Drawn views inside a surface have none, so SkiaUi runs the common part itself, on the arena:

- **Taps (P11a, `SkUiMauiTaps`):** a `TapGestureRecognizer` in a drawn view's `GestureRecognizers` runs on that view's drawn taps, as MAUI raises it: its `Command` (when it can execute), then `Tapped` with the view as sender, `CommandParameter` as `Parameter` and `GetPosition(view)`. Single taps run after the view's own `Tapped` and before `TappedCommand`. The drawn tap recognizer counts a sequence of taps up to the most a recognizer requires (`NumberOfTapsRequired`, also above 2): the sequence ends at that count, or when the next tap does not follow (same button, within the double-tap timeout and slop), and is raised once with its count. So a double-tap recognizer makes single taps wait, as `DoubleTapped` does. `Buttons` filters by the pressed button (a touch is the primary button). A press with a button no recognizer of the view wants leaves the tap to its ancestors. SkiaUi's own `Tapped` still takes every button. The same path serves span taps (`Span.GestureRecognizers`), screen-reader activation and Space / Enter.
- **Swipe, pan, pinch (P11b, `SkUiMauiGestures`):** each runs on the drawn recognizer of its kind as an arena member of the view, and is raised through MAUI's public API: `SwipeGestureRecognizer.SendSwiped`, `IPanGestureController` (a gesture id per pan from `PanGestureRecognizer.CurrentId`, totals in DIPs), `IPinchGestureController` (`ScaleOrigin` as a 0–1 fraction of the view). A swipe takes the recognizer's `Direction` (MAUI's default, none, never swipes) and `Threshold`; a fast flick past the touch slop also swipes. A pan takes the recognizer's `TouchPoints`, read at each press ([pans with several fingers](#pans-with-several-fingers-122-b10)). MAUI's platforms differ there: all need exactly that many fingers, but Android's totals follow the first finger and its pan completes when the last one lifts, while iOS and Windows follow the middle and complete at the first lift; drawn pans do the latter everywhere. The arena rules are the drawn events': a pan or swipe claims once it moves past the touch slop, and the innermost claimant wins, so a pan inside a drawn scroller takes the drags that start on it.
- **Long press (MAUI 11, 1.19, `#if NET11_0_OR_GREATER`):** a `LongPressGestureRecognizer` with `NumberOfTouchesRequired` 1 runs on `SkUiLongPressGestureRecognizer`, with its `MinimumPressDuration` and `AllowableMovement` (DIPs, read at each press), through MAUI's public `SendLongPressing` / `SendLongPressed`. As MAUI's platform managers raise them: `LongPressing` Started once the hold elapses (the drawn recognizer claims then), Running as the pointer moves, then on release `LongPressed` (command, then event) and Completed; Canceled when the press is lost after it started (the pointer is cancelled, the view goes). A press released or moved past `AllowableMovement` before the hold raises nothing. `GetPosition` maps as for pointer recognizers.
- **Pointer (P11b):** `PointerEntered` / `PointerMoved` / `PointerExited` come from hover routing (`ISkUiInputNode.PointerHovered` after `SetPointerOver`), `PointerPressed` / `PointerReleased` from presses of the recognizer's `Buttons`, through an arena member that observes, never claims and resigns on release, so the view's or an ancestor's tap still takes the release. Another recognizer taking the pointer (a scroller's drag) ends the press with `PointerReleased`, so presses and releases pair up. MAUI raises these events only from internal `Send*` methods, reached through `UnsafeAccessor` (trimming- and AOT-safe), probed once with the commands as a fallback. `GetPosition` maps to the view or any element drawn on the same surface. `GetPosition(null)` (the window) is `null`, because a surface does not know its window position.
- **Arena rules apply:** a view with a MAUI recognizer takes part like one with the matching drawn event, whether or not its command can execute (as on MAUI, an empty tap recognizer keeps taps from the views underneath), and the innermost one wins. Recognizers added or removed at any time apply from the next press. Drawn recognizers are created for MAUI ones on the first press that finds them, so views without recognizers allocate nothing.
- **Not run (reported):** drag and drop recognizers, pans with no touch points, long presses with several touches, taps with no count or no primary or secondary button, and platform behaviors (`PlatformBehavior<,>`, e.g. the toolkit's `TouchBehavior`), which attach to a native view. The first press on such a view writes one `Trace` line naming it (`AutomationId` when set) and what to use instead. A **surface root** has a native view: MAUI runs its recognizers natively, outside the arena; they are reported as well. On iOS and Mac Catalyst its tap recognizers, like those of any native ancestor, fire only for taps no drawn control takes (see **Native ancestor taps**).

Drawn views keep their own API alongside (`LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, `Gestures`).

## Hover

A pointer moving over the surface without contact (mouse, trackpad, pen hover, iPad pointer) arrives as `SkUiTouchAction.HoverMoved`; `HoverExited` when it leaves the surface or starts touching it.

- **Sources:** Windows reports hover through SkiaSharp's touch events (`Moved` / `Entered` without contact, `Exited`). Android surfaces (GL and software) use the platform view's `Hover` event (`HoverEnter` / `HoverMove` / `HoverExit`); Apple surfaces a `UIHoverGestureRecognizer` (Mac Catalyst, iPadOS with a pointer). Both are removed when the handler disconnects. Touch-only devices never hover.
- **Routing:** `SkUiPointerRouter` hit-tests the position like a press, but passive nodes count: the topmost hit-test-visible node there and every ancestor up to the root are pointer-over, as with native hover (a parent stays hovered while the pointer is over a child). Nodes that leave the chain are told before nodes that enter it, outermost first. A disabled node ends the search, as for a press.
- **Effect:** `SkUiView.IsPointerOver` (with a property change) and `ChangeVisualState`, so `PointerOver` visual states apply. Core nodes ignore hover. Hover does not touch gesture arenas: a press while hovered runs as usual, and on release the view is still pointer-over.
- **Limits:** content that scrolls under a still pointer updates on the next pointer move; a hovered view removed from the tree is cleared on the next move; the surface disconnecting clears all.

### Tooltips

MAUI's `ToolTipProperties.Text` needs a native view; drawn views have none, so the surface shows the tooltip of the drawn view under the pointer (U2). The text comes from `ToolTipProperties.Text` on SkUi\* views and `ToolTip` / `SetToolTip` on Core nodes (`ISkUiInputNode.ToolTipText`); a node without one shows its nearest ancestor's, so the surface root's covers what no drawn view claims. The region it stays up over is the node's bounds, mapped to the surface through transforms and scroll offsets like the semantics tree's.

- **Apple (Mac Catalyst, iPad with a pointer):** a `UIToolTipInteraction` on the surface, whose delegate asks `SkUiPointerRouter.ToolTipAt` for the point UIKit gives: the topmost hit-test-visible node there, found as hover finds it (a disabled node is hit, an input-transparent one is not). UIKit times it and asks again once the pointer leaves the region. Not added on phones.
- **Windows:** WinUI times a tooltip from the pointer entering its owner, and the surface owns every drawn view's, so the handler times them: the router follows the hover chain (`HoveredToolTip`, `HoveredToolTipChanged`, only while a handler listens), each change restarts a timer of the system's hover time (`UISettings.MouseHoverTime`), and the timer opens a WinUI `ToolTip` on the surface with `PlacementRect` at the view. A press or the pointer leaving closes it; it opens again for the next view hovered.
- **Android:** none (as phones have none with MAUI); a surface root's tooltip keeps MAUI's native mapping. On Apple and Windows the handler maps the root's `ToolTip` to nothing, since a native tooltip on the container would cover the drawn views'.
- **Limits:** a text changed while its tooltip is up shows the next time it opens.

## Native coordination

The drawn arena runs inside one platform view. Native ancestors (a MAUI `ScrollView`, Shell swipe-back, …) are coordinated at the surface boundary through `SkUiPointerRouter.NativeState`:

| State | Meaning | Android (GL / MAUI surface) | iOS / Mac Catalyst (Metal) |
| --- | --- | --- | --- |
| `Pending` | A drawn continuous gesture (pan, scroll, swipe, pinch, blocking pointer recognizer) may still claim; within the slop | `RequestDisallowInterceptTouchEvent(true)` | Gate recognizer stays *Possible*; ancestor pan / pinch / swipe recognizers wait for it |
| `Claimed` | A drawn continuous gesture owns the touch | keep disallowing | Gate *Began* → ancestors fail |
| `None` | Nothing drawn wants a continuous gesture (taps only, or past the slop without a claim, e.g. a drawn scroller at its edge) | disallow released → the native parent may intercept | Gate *Failed* → ancestors proceed immediately |

This gives native "nested scrolling" too: a drawn scroller inside a native one scrolls first, and the native one takes over at the drawn edge.

Between drawn scrollers, a scroller at its edge hands the rest of a drag to the drawn scrollers around it that the user can drag (`IsUserScrollEnabled`; since 1.18 one that cannot, a carousel without swipes or a sheet with `IsDragEnabled="False"`, is skipped). A sheet is such an outer scroller: a list inside it hands a drag down over at its top, and the sheet follows the finger ([SkUiSheet.md](../controls/SkUiSheet.md)).

The exception is a scroller with `SkUiScrollController.KeepsDrags` (internal; picker wheels since 1.12, through `SkUiCarouselView.KeepsDrags`). It claims every drag along its axis past the slop, also at its edge or when it cannot scroll, so native ancestors fail through the `Claimed` state. Neither the drag's rest nor its fling chains to outer drawn scrollers; at the edge the drag pulls (overscroll) instead. Drags across its axis and mouse wheel or trackpad scrolling are unchanged, so a wheel inside a sheet never scrolls the sheet by a vertical drag, but a horizontal swipe or the mouse wheel past its end still reaches it. Tests: `PickerWheelsTests.DragsOnAWheelAtItsEndDoNotScrollThePage`.

**Windows** (touch / pen; mouse drags never pan a WinUI `ScrollViewer`): SkiaSharp captures every pointer and sets `ManipulationMode = All`, which keeps DirectManipulation off. When the state becomes `None` past the slop, the handler hands the contact to an ancestor `ScrollViewer` that can scroll: it releases the capture, sets `ManipulationMode = System` and calls `TryStartDirectManipulation` (one attempt per contact). If that fails, SkiaSharp's capture and mode are restored. A surface contact that loses capture while still down (DirectManipulation, another capture, a system gesture) is cancelled in the drawn tree, so no drawn gesture keeps tracking a lost pointer.

### Wheel and trackpad scrolling inside native scrollers

The wheel (and a trackpad's two-finger scroll) has no arena: `SkUiPointerRouter` walks from the node under the pointer outwards, and each drawn scroller (or wheel handler: an editor's text, a focused stepper field, a zoom view) uses what it can of the delta. The step that reaches a scroller's end is used up; the next one chains outwards. A disabled node (also a button whose command cannot run) and an input-transparent one pass the wheel on. What no drawn node uses goes to a native scroller around the surface:
- **Windows:** the wheel event's `Handled` is the dispatch's result, so an event the drawn tree did not use bubbles to an ancestor `ScrollViewer`.
- **iOS / Mac Catalyst:** UIKit delivers scrolls as a gesture, which one recognizer gets. The scroll recognizers of each surface's container (`SkUiMouseInput`, scroll types only, no touches; with the Metal view and the software surface) ask `SkUiPointerRouter.TakesWheel` in `ShouldBegin`: whether a node under the pointer would use the gesture's first movement (the same walk, without scrolling). The container holds the surface and the native views of `SkUiMauiContentView`, so a drawn list also scrolls with the pointer over a native text field in it (1.22; before, the recognizers were on the surface, a sibling under the native views, and heard nothing there). A native view that scrolls its own content (a web view) has its pan further in and keeps the gesture, also at its end. The surface's gesture gate, which ancestor pans wait for while a touch is held, leaves out recognizers that take no touches, so these do not wait for it. If no drawn node would use the scroll, the recognizer fails and the native scroller's pan takes the gesture. Once begun it keeps the gesture, as macOS latches a scroll gesture to one scroller: a drawn list scrolled to its end stops, and the next gesture scrolls the page. Until this was added the recognizer took every scroll, so a native `ScrollView` never scrolled with the pointer over a drawn surface. UIKit moves the gesture's location along with what it scrolled, as if a finger dragged, so the pointer is that location less the scrolled distance (1.22; before, a fast wheel turn was looked up outside the list and did nothing).
- **Android:** the GL and software surfaces report whether the dispatch used the generic motion event; an unused one goes to the parents.
- Tests: `WheelTakingTests` (asking moves nothing and agrees with the dispatch), `GestureTests.WheelScrollsInnermostScrollerThatCanMove`.

### Trackpad glide, pinch and right click on Apple platforms (1.22)

UIKit reports these as whole gestures, so they have no arena of their own; `SkUiMouseInput` hands them to the router:
- **Glide:** a pan recognizer gets no momentum from a trackpad (UIKit's scroll views make their own). When the fingers lift, `SkUiPointerRouter.WheelFling` starts a render-thread fling, or a snap, with their velocity on the innermost scroller that can still move that way (per axis, as the wheel; a scroller that can only move across the fingers' main direction does not glide while something under the pointer can move along it, nor when it has snap points). A single-step snap (`MandatorySingle`) counts from where the scroll started, or from what shows once it passed several items or moves back on lift. A vertical trackpad scroll never drives a horizontal-only scroller (`SkUiTouchEvent.IsTrackpadScroll`), as a mouse wheel's does: it goes to the page around it. A mouse wheel (discrete scrolling, a recognizer of its own) does not glide.
- **Pinch:** a trackpad pinch has a scale and the pointer's position but no fingers. `SkUiPointerRouter.Pinch` gives it to the innermost `SkUiPinchGestureRecognizer` under the pointer (`PinchUpdated`, MAUI's `PinchGestureRecognizer`, zoom views, calendars), which keeps it until it ends. The surface has the recognizer, and the container another one that begins only over a hosted native view. One on the container alone would lose to the native recognizer MAUI puts there for a `PinchGestureRecognizer` on the root view, and a drawn zoom view in it would not zoom; over a hosted native view in such a root, that recognizer may still take the pinch. Without a pinch gesture there, the recognizer fails and a native view around the surface gets the pinch.
- **Right click (Mac Catalyst):** UIKit gives the view no press for it; only a `UIContextMenuInteraction` hears of it. `SkUiPointerRouter.SecondaryClick` makes a press and a release of it that only recognizers with a use for it join (`TakesSecondaryClick`: text fields, MAUI recognizers whose `Buttons` include the secondary one), so a right click does not press a button, also one with such a MAUI recognizer of its own: only that recognizer runs. With none there, a context menu of a native view around the surface opens. macOS also delivers the press of a Ctrl+click; it is dropped when the right click was taken. A click over a drawn text field (`HitsTextField`) is delivered earlier, while UIKit hit-tests it: when the field opens its edit menu, the click goes on to the field's text input view ([TextInput.md](TextInput.md)); when it does not (the reveal button, an app's own recognizer), the interaction does not deliver it again.
- Tests: `TrackpadTests`, `EntryTests.AControlClickOnTheMacKeepsTheSelectionItsMenuIsFor`, `EntryTests.AskingForTheFieldUnderARightClickChangesNothing`; on the Mac `PasswordRevealCheck`.

### Native ancestor taps (iOS / Mac Catalyst)

A MAUI `TapGestureRecognizer` on a native ancestor of the surface (a page's background tap that hides the keyboard, a tappable `Grid` around a drawn region) is a `UITapGestureRecognizer` with UIKit's default `CancelsTouchesInView`. MAUI also lets it receive touches that land on descendants with recognizers of their own, as the surface has.
- **The problem it solves:** on touch-up the ancestor recognized, UIKit cancelled the surface's touches, and the drawn tree got `Cancelled` instead of `Released`: no drawn button, picker field, check box or text field took a tap. Drags were unaffected (a tap recognizer fails once the finger moves). Native `UIControl`s are immune because UIKit gives them priority over ancestor taps; drawn controls have no such privilege.
- **The tap gate:** each surface has a second gate recognizer next to the continuous one. Ancestor `UITapGestureRecognizer`s and `UILongPressGestureRecognizer`s that cancel touches must wait for it (`ShouldBeRequiredToFailBy`); those with `CancelsTouchesInView = false` (MAUI's `HideSoftInputOnTapped` recognizer) cannot break a drawn tap and are left alone. It follows `SkUiPointerRouter.NativeTapState`:

| State | Meaning | Tap gate |
| --- | --- | --- |
| `None` | Nothing drawn takes a tap or long press of the touch (a label, an empty area, a drawn scroller's background, a disabled control) | *Failed* at once → ancestor taps recognize as usual |
| `Holding` | A drawn long press may still fire | stays *Possible*; *Failed* if released before it fires |
| `Tapping` | A release now completes a drawn tap: a recognizer that `IsDiscrete` (taps, text fields, steppers, sliders) still tracks the pointer | stays *Possible*; on release *recognized* → ancestors fail |
| `Claimed` | A drawn gesture claimed the touch (a long press fired, a scroller caught a fling or a drag began, a pointer recognizer claimed) | *recognized* at once → ancestors fail |

- **Order:** UIKit gives a touch to recognizers before the view, and an ancestor tap (`DelaysTouchesEnded`) holds the view's release until it decides, so the gate decides in its own touch-up from the drawn tree's state at that moment (the arena still knows whether a tap would complete). Software surfaces feed the drawn tree from a recognizer whose order relative to the gate is not fixed; their deliverer passes the state from before the release when it gets there first.
- **Delayed content touches:** inside a native `ScrollView`, the surface may see the press only on touch-up (`delaysContentTouches`). The gate then waits for that press and decides on it, and fails on the next main-loop turn if it never comes.
- **Double taps:** both taps of a drawn double tap are taken, so an ancestor single tap does not fire between them. An ancestor `NumberOfTapsRequired="2"` recognizer fails on the first tap over drawn tappable content (the drawn control gets two single taps) and works as usual over content without taps. Native iOS exempts only *single* ancestor taps over a `UIButton`; SkiaUi keeps the innermost-wins rule for every tap count instead.
- **Long presses:** an ancestor long press waits while a drawn tap or long press could take the touch and fails when one does; over a drawn button it does not fire (the button takes the release). A drawn long press that has not fired holds an ancestor long press back, and a quick release over it lets an ancestor tap recognize.
- **Custom recognizers** that act on a release override `SkUiGestureRecognizer.IsDiscrete`; continuous ones block ancestor taps once they claim, like ancestor pans.
- **Verified** on the iPad (A16) simulator, iOS 26.5 (2026-10-19), with a page whose content `Grid` has a `TapGestureRecognizer` and a `SwipeGestureRecognizer` around a GPU surface: button taps count, picker fields open their lists and choose, the check box, radio buttons and stepper toggle, a text field focuses, the drawn scroller scrolls, and a tap on a plain label still reaches the ancestor recognizer.

### Drags that start on a native overlay

A native control hosted by `SkUiMauiContentView` sits above the drawn surface, so its touches never reach the drawn tree by themselves. Each overlay's clip wrapper therefore also offers them to the drawn tree (`SkUiPointerRouter.DispatchFromOverlay`).
- **Who competes:** only the **continuous** recognizers (scroll, pan, swipe, pinch) of the overlay's drawn ancestors. Taps, text selection and cursor placement stay native.
- **Handover:** once a drawn gesture claims the pointer (e.g. a vertical drag in a drawn scroller), the native control's touch is cancelled and the rest of the drag goes to the drawn tree.
  - **Android:** `SkUiOverlayClip.OnInterceptTouchEvent`, like a native scrolling parent.
  - **iOS / Mac Catalyst:** `SkUiOverlayDragRecognizer` on the clip wrapper. It stays *Possible* while nothing drawn has claimed, so the native control works as usual; it begins when a drawn gesture claims, which cancels the native touches; it fails as soon as nothing drawn can claim.
- **Native precedence:** controls that scroll their own content keep it, as they do inside a native MAUI `ScrollView`:
  - a WebView, and MAUI's Android `Editor`, which blocks its parents from intercepting;
  - on iOS, a scrollable `UITextView` / `WKWebView`, whose own pan begins first.
- **Windows:** `OverlayDragWatcher` in `SkUiOverlayContainer`, touch and pen only (mouse drags stay native: text selection).
  - `handledEventsToo` pointer handlers on the clip canvas see the native control's events; once the contact is down, its moves, release and cancel are also followed on the overlay container and the window's root content, so a finger lifted outside the overlay still ends the drawn gesture.
  - On a claim the overlay container captures the pointer, so the native control loses it. If the native control's own manipulation (DirectManipulation) takes the contact first, the drawn side gets a cancel.
  - The overlay a drag started on stays live (not replaced by its snapshot) until the drag ends: WinUI drops a contact whose element is hidden.
  - A wheel (touchpad two-finger scroll) the native control does not use is forwarded to the drawn tree. WebView2 takes wheel input itself, so the list does not scroll under a WebView.
  - Verified on a Windows touch laptop (2026-09-28; `WindowsValidation-results.md`).
- **Verified on a Galaxy S9:** a slow vertical drag starting on an Entry scrolls the drawn list without focusing the Entry; a tap on the Entry still focuses it (keyboard shown); a drag on the Editor stays native.

**The iOS gate resolves on its own touches too.**
- **Why:** a touch the drawn view never receives (e.g. the tap that stops a decelerating native `ScrollView` is consumed by the scroll view) would otherwise leave the gate *Possible*, with every ancestor pan waiting for it. The page would freeze until the next touch that reaches the drawn tree.
- **Rules:**
  - at touch-down, the gate fails at once when an ancestor `UIScrollView` is still decelerating or dragging (that touch belongs to the native scroll view);
  - it fails at touch end if still undecided;
  - as a last resort, it fails when the pointer moved past the slop and the drawn tree still has not seen the touch 300 ms after it began. A normal touch reaches content views up to ~150 ms late (`delaysContentTouches`), so failing earlier would give quick drags on drawn scrollers to the native page.
- **Both surface types:** the gate is attached to the Metal view and to software (`SKCanvasView`) surfaces.
- **Software surfaces on iOS / Mac Catalyst:** they don't use SkiaSharp's touch recognizer.
  - A delivering recognizer (`SkUiTouchDeliverer`) never changes state and cannot be prevented. It feeds touches to the drawn tree, then updates the gate, in that order (two independent recognizers on one view give no ordering guarantee).
  - When a native ancestor scroll view starts dragging, it cancels the drawn gesture itself, which the scroll view does for content views but not for recognizers.

## Verification

- Headless tests (`GestureTests`, `PipelineTests`, `ScrollViewTests`, `CoreLayerTests`) cover:
  - tap rules and pass-through;
  - press delay;
  - orthogonal and same-axis nested scrolling, fling hand-off, wheel routing;
  - drags and swipes inside scrollers;
  - double tap / long press with a deterministic clock;
  - pinch, multi-touch, pointer recognizers;
  - native state, and the native tap state (`NativeTapStateReflectsDrawnTaps`, `NativeTapStateOfPointerRecognizersAndDoubleTaps`);
  - Core scrolling nested in SkUi* scrolling.
- Devices:
  - **Galaxy S9:** real `adb` swipes and taps. The drawn scroller scrolls with a fling, a drawn button inside it clicks, nested Core carousels and same-axis panels hand over at their edges, and row swipes work inside a vertical scroller.
  - **Physical iOS device:** long press, double tap, pinch and swipes inside drawn scroll views (checked manually, 2026-09-27).
  - **Galaxy S9, drawn surfaces inside a native MAUI `ScrollView`** (demo page "Native nesting"), GPU and software surfaces, real swipes:
    - a drawn same-axis list scrolls first, and a new drag at its end scrolls the page;
    - a drawn carousel takes horizontal drags, and vertical drags on it scroll the page;
    - a drawn row with no scroller takes swipes and taps, and vertical drags on it scroll the page;
    - a Core scroll view behaves like the drawn list.
  - **iPhone:** GPU and software surfaces both verified: nested scrolling works, and the page no longer freezes after a tap-to-stop (2026-09-27).
  - **Windows 11, mouse** (2026-09-27, GPU and software surfaces; [WindowsValidation-results.md](../archive/WindowsValidation-results.md)): press feedback and clicks, drawn scroller drag / fling / wheel, a drag that starts on a button scrolls without clicking, Core carousel, same-axis panel hand-off to the page, row swipe, long press, double tap.
  - **Windows 11, "Native nesting", mouse** (2026-09-28, GPU and software): drawn and Core lists take drags without moving the page; the wheel scrolls a list to its end and then the page; wheel over native filler scrolls the page; carousel drag, row swipe and tap work. Mouse drags never pan the native page (WinUI `ScrollViewer` pans only for touch / pen). A vertical wheel over a horizontal-only drawn scroller scrolls it horizontally (since 1.22 not a tab view's: `SkUiScrollController.TakesWheelAcross`).
  - **Windows touch laptop** (2026-09-28, touchscreen and touchpad): drawn drags and flicks; drags that start on Entry fields scroll the drawn list (snapshot mode, the live overlay stays aligned); taps still focus them; "Native nesting" hand-over to the native page; touchpad wheel over an Entry / Editor scrolls the list; lost contacts no longer leave scrolling stuck; pinch.
  - **Mac Catalyst, wheel inside a native `ScrollView`** (2026-11-26, synthesized wheel events; software surfaces on "Accessibility", GPU on "Native nesting"): the wheel over drawn content with no scroller (the form, a swipe row) scrolls the page; over a drawn list it scrolls the list, and the page does not move; a new gesture over a list at its end scrolls the page.
  - **By design:** once a drawn scroller has claimed a drag, the rest of that drag stays drawn. It chains only to drawn outer scrollers; Android cannot hand a gesture back to a native parent mid-drag. The native page takes over on the next drag.

## Still open

- A dedicated SkUi* gesture demo page. Gestures and nested scrollers are shown today on the Core "ScrollView + gestures" page, `ViewDemoPage` (`InputTransparent`) and "Native nesting".
- Hover / pointer-over events and an axis-aware wheel (desktop).
- Keyboard focus and accessibility actions shipped with P10 ([Accessibility.md](Accessibility.md)): keys go to the focused drawn node through the surface's focus manager, not through the gesture arena; screen-reader actions call the nodes' tap paths. Still open: public key events for app controls.
- Shape-aware hit-testing (opt-in), if needed.

## References

- [Requirements.md](Requirements.md): FR-11, FR-13, FR-15, FR-16, FR-17.
- [ScrollingAndCollectionViews.md](ScrollingAndCollectionViews.md): scrolling rules and nesting.
- Local **Flutter**: `gestures/arena.dart`, `recognizer.dart` (arena model: accept / reject, sweep on pointer up).
- Local **Android** / **UIKit** docs: `requestDisallowInterceptTouchEvent`, `gestureRecognizer:shouldBeRequiredToFailByGestureRecognizer:`.
