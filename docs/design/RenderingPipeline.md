# SkiaUi rendering pipeline and threading model

How a frame is produced and which thread does what (NFR-6). Overview, paint phases and clipping rules: [Architecture.md](Architecture.md#drawing-and-the-render-pipeline). The earlier full-tree redraw design is archived in [DrawingMechanism.md](../archive/DrawingMechanism.md).

## Goal

The MAUI UI thread is often overloaded (bindings, layout, app code). SkiaUi keeps as much work as possible off it:

- **UI thread:** only what must read MAUI objects — layout, recording the nodes whose content changed, and committing the result.
- **Render thread:** compositing, rasterization, and every composite-time animation. Scrolling, fling, spinners and `AnimateAsync` keep their frame rate while the UI thread is blocked.

## Frame flow

```
UI thread                                             Render thread (Metal / GL)
─────────                                             ─────────────────────────
property change ─► SkUiRenderInvalidation.Mark
                   (marks node, stops at first
                    already-marked ancestor)
                        │ first mark per frame
                        ▼
              SkUiFrameRenderer.RequestFrame (coalesced)
                        │ Dispatcher
                        ▼
              PresentFrame: SkUiRenderRecorder.Sync
                - walks dirty paths only
                - re-records pictures of nodes with
                  Content dirty (or size change)
                - snapshots composite props
                - collects queued render animations
                        │ SkUiRenderBatch
                        ▼
              SkUiCompositor.Commit ─── lock-free handoff ──► Render(canvas, time)
              surface.RequestRender ──────────────────────►   apply batches
                                                               tick render animations
                                                               draw retained tree
                                                               ◄── feedback posted to UI
                                                                   (scroll offsets, completion)
```

## Retained render tree

Every drawn node (`SkUiView`, `SkUiCoreNode`) implements `ISkUiRenderable`. It owns an `SkUiRenderState` on the UI side, which feeds an `SkUiRenderNode` on the render side. Nothing on the render thread touches MAUI objects.

| Render node field | Source | Changing it costs |
| --- | --- | --- |
| `Before` picture | Background + Content phases (`PaintBackground` / `OnPaintBackground`, `OnPaintContent`) | Re-record this node only |
| `After` picture | Overlay phase | Re-record this node only |
| `Adornment` picture | Adornment phase (`ISkUiRenderable.RecordAdornment`: a badge), drawn outside the node's own clips | Re-record the adornment only (`SkUiRenderDirty.Adornment`) |
| Children | `GetRenderChildren` (paint order, ZIndex) | Children list resend, no re-record |
| `SkUiRenderProps` | Frame offset/size, translation, rotation, perspective tilt, scale, anchor, opacity, `ClipToBounds`, clip path (`Clip`), shadow, children offset, scale and clip, pinned flag, scroll links, item effect and depth order, content spin, children layer, drawable and drawable space, ink overflow | Nothing is recorded; composite-time only |

**A child's measure change does not re-record its ancestors** (both layers: `InvalidateMeasureFromChild`). The changed node re-records itself; its ancestors are only measured and arranged again. A container's picture depends on its frame, so it re-records when it is arranged at another size, and moved children are composite-time. A Core container that draws from its children's layout (`SkUiCoreTable`: its track fills and separators follow the cells) opts back in with `PaintsFromChildLayout`. `SkUiCoreHost` lays out again without re-recording itself when its content's measure changes. A Core container whose size does not depend on its children can lay a changed child out itself, right away: while `OnChildMeasureInvalidated` returns `true`, no ancestor is laid out at all (the data grid's cells).

Children are composited by the engine between the Content and Overlay pictures. Containers express how their children are drawn through properties instead of drawing them in `OnPaintContent`:

- **Scroll offset:** `SkUiScrollView` sets `ChildrenOffset` and a viewport `ChildrenClipRect`. Overscroll uses the same children transform: a bounce is an offset past its range, a stretch is a `ChildrenScaleX` / `ChildrenScaleY` about `ChildrenScaleOrigin` (both animatable on the render thread).
- **Pinned children:** a child with `Pinned` is placed in its parent's local coordinates, so the children offset, scale and clip do not apply to it (only the parent's own clips); pinned children draw above, and are hit before, their siblings. Scroll bars are pinned Core nodes, also in a scroller's reserved gutter outside its children clip.
- **Scroll-linked nodes:** `Links` (an immutable array of `SkUiRenderLink` channels) map a scroller's children offset on one axis from an input range onto an output range (held outside it, optionally through a sampled easing) and combine into the node's translation (added), scale and opacity (multiplied) and a clip across or down (the smaller wins; it keeps the start, end or center, with square, rounded or capsule corners from a reused `SKRoundRect`; an outline shadow is cast by the clip, a content shadow is drawn live from the clipped content), on top of its own values and any render-thread animation of them. The compositor evaluates them every frame against the source's current offset; the source need not be an ancestor (render-thread animations are ticked before any node is drawn). The UI side evaluates the same channels at its own offset into `LinkValues`, which `Matrix` includes for hit-testing, the immediate painter and semantics, and which the compositor uses only when a source is gone. A channel can also be piecewise linear (1.17: break points of input offsets and outputs, held outside them): a tab view's indicator hits each tab's position and width exactly while the panes move, which no sampled easing can. A scroll bar thumb follows a render-thread fling this way with no UI-thread work; the public scroll-linked effects of 1.16 build on it ([plan](../archive/ImplementationPlan-1.16.md)).
- **Item effects:** an `ItemEffect` (`SkUiItemEffectLink`, a carousel's) makes a node's whole placement a function of an ancestor scroller's children offset: the item's position `factor · offset + base` goes through the carousel's effect (`SkUiCarouselEffect.GetItemTransform`, pure and allocation-free) into translation, scale, rotation, a perspective tilt (`RotationX` / `RotationY` with `CameraDistance`, part of the props' matrix: a projective 2D matrix, also inverted for hit-testing) and an opacity the compositor multiplies in. A parent with `SortsChildrenByDepth` draws such children back to front by the effect's depth (sorted per frame on the stack). The UI side writes the same placement, but not the opacity, so an item faded out is still recorded and shows as soon as the render thread fades it in; its render children list is sorted by the same depth, so nearer items are hit first.
- **Scroll corrections:** when content before the viewport changes size (a virtual list measuring items it estimated), the scroller's offset moves by the same amount. While a fling, animated scroll or snap runs on the render thread, the correction travels with the committed frame (`SkUiRenderUpdate.ScrollShift`) and the compositor shifts the running motion and the shown offset when it applies that frame, so the new layout and the corrected offset show together and the motion continues ([ScrollingAndCollectionViews.md](ScrollingAndCollectionViews.md#virtual-stack-implemented)).
- **Rounded clip:** `SkUiBorder` / `SkUiCoreBorder` set `ChildrenClipPath`.
- **Spinning content:** activity indicators set `ContentSpinPeriod`, and the compositor rotates the recorded arc.
- **Clock-driven drawing:** a node's `Drawable`, drawn by the compositor itself each frame from the shared clock, over its children grouped in a `ChildrenLayer`, positioned in an ancestor's `DrawableSpace` ([below](#composite-time-effects)): a shimmer's effect and its bones.

### Invalidation rules

| Change | Flag | Re-record? |
| --- | --- | --- |
| `InvalidatePaint()` (colors, text, chrome) | `Content` | This node |
| Arrange moves the node | `Props` | No |
| Arrange resizes the node | `Props` | This node (content depends on size) |
| Transform / opacity / `ClipToBounds` / scroll offset | `Props` | No |
| Child added, removed or reordered | `Children` | No (new children record once) |
| A badge changes (`SkUiBadge`, `SkUiCoreBadge`) | `Adornment` | The adornment picture only; a content change records it too when it moved it |
| Detach from the tree | subtree reset | Re-recorded on reattach; the compositor disposes the old pictures and effects; nodes release what they keep only for drawing (text blobs, recording-only paths) |

The first mark in a frame walks up to the root. Later marks stop at the first ancestor that is already marked. N changes therefore cost O(N + depth), not O(N × depth).

The immediate `ISkUiView.Paint(SKCanvas)` / `ISkUiCoreNode.Paint` path (`SkUiImmediatePainter`) composes the same phases from live objects in the same order. It is used for snapshots and tests, and a test checks that its output matches the compositor's pixel for pixel.

## Threads per surface

| Surface | Created when | UI thread | Render thread |
| --- | --- | --- | --- |
| **iOS / Mac Catalyst GPU** (`SkUiMetalView`) | `HwAccelerated = true` | record + commit, touch | Shared `SkUiMetalRenderLoop` thread: one `MTLDevice` / queue / `GRContext`; `CADisplayLink` on its own run loop, paused when idle. A commit that arrives while idle (nothing presented for half a refresh period) is rendered at once instead of on the next tick; surfaces render nothing before their first commit |
| **Android GPU** (`SkUiGlTextureView`) | `HwAccelerated = true` | record + commit, touch | The view's GL thread (`GLTextureView`, render-when-dirty; while animating, one frame per vsync from a `Choreographer` on a dedicated looper thread (`SkUiVsync`), since a `TextureView` swap does not block; a commit that comes meanwhile goes into the next of these frames, see `SkUiFramePacer` below) |
| **Software** (`SKCanvasView`) | `HwAccelerated = false` | record + commit + composite | — |
| **Windows** (`SKGLView` / `SKCanvasView`) | either | record + commit + composite; continuous frames paced to `CompositionTarget.Rendering`, stopped while unloaded; `SKGLView`'s swap chain panel is longer than its slot and clipped to it (`SkUiSurfaceSlack`), since WinUI does not synchronize swap chain presents with its layout | — |

On Android, `SkUiFramePacer` keeps a surface at one frame per display refresh while a render-thread motion runs. Such a motion reports to the UI thread, which commits in answer (a list realizes rows) a few milliseconds after the vsync's frame. Until 1.24 every commit asked for a frame of its own, so a list fling composited twice per refresh and the display dropped one of the two. Now a commit that finds the next vsync frame scheduled, or a frame being drawn, asks for nothing: the scheduled frame applies it, or the end of the frame being drawn does what is needed (the next vsync while the motion goes on, a frame at once when it ended). With nothing moving a commit is drawn at once, as before. The price: while anything on the surface moves (a spinner too), a commit waits for the next vsync, one refresh at most, as on Apple's display link.

On Android, SkiaSharp's `SKGLTextureViewRenderer` builds its render target on the framebuffer bound when the surface is created or resized. Skia leaves its own offscreen framebuffers bound after drawing into them (the GPU warm-up, layers, filters), so `SkUiGlTextureView` binds the window's framebuffer (0) and resets Skia's cached GL state before each resize; otherwise every frame after a rotation draws offscreen.

A surface's size and its root's layout often disagree for a frame or two: the platform view is resized in its own layout pass and the UI thread records the new layout on its next one, and either can come first (on iOS a popup's new layout can reach the compositor before its Metal layer is resized). Until they agree, `SkUiCompositor` draws the root at the scale it was last drawn at, against the surface's top or, when the root sets `SkUiView.SurfaceKeepsBottom` (a popup that resizes against its bottom edge), its bottom, instead of stretching it over the surface; for `MaxHeldFrames` at most, and not when only the pixel density changed. A surface that shows its buffer scaled to the view's current size sets `SkUiCompositor.ScalesFrameToView` (Android's texture view, whose buffer can lag behind the view): there a root laid out ahead of its pixels fills them, since the view already has the root's size. Touches follow what is shown: `SkUiFrameRenderer` keeps the matrix the last frame was drawn with (`SkUiCompositor.PresentedSurfaceMatrix`) and maps surface pixels back through its inverse, and surface DIPs by its offset from the surface's top (a root kept against the bottom).

A GPU surface's pixels stay within the largest texture the GPU allocates (`SkUiDrawableLimit`, #155): on Apple platforms `SkUiMetalView` limits its `CAMetalLayer.drawableSize` to `SkUiMetalRenderLoop.MaxDrawableSize` (16384 px per side; 8192 in the iOS Simulator and on A7 / A8). A view past it (a drawn root as tall as its content inside a native `ScrollView`) gets a drawable at the one lower scale that fits both sides; the root fills it as it fills any surface, the view switches to `ScaleToFill` so the layer stretches it, and a trace warning names the size. The render thread skips a frame while Core Animation has already resized the drawable with the layer's bounds and the view's layout has not limited it yet, since `nextDrawable` past the limit aborts (iOS 26) or returns nil (iOS 27). Android's surfaces are not limited (not checked).

Metal replaces SkiaSharp's MAUI `SKGLView` on Apple platforms. That view is backed by the deprecated GLKView/OpenGL ES, and it needed a full-frame offscreen blit to avoid ghost strokes. Rendering pauses in the background and resumes in the foreground, because iOS forbids GPU work in the background.

On Apple platforms a surface removed from a live layout must be collectable without `DisconnectHandler`: MAUI disconnects handlers when a page goes, not when a view leaves a layout (`Grid.Clear`, `Children.Remove`, a native list's cell). Objects UIKit retains natively (the `SkUiMetalView` inside its container, gesture recognizers and their targets, the drawn text input's view, a hosted native view's drag recognizer, the UI ticker's `CADisplayLink`, notification observers) are kept alive by the runtime for as long as the native side retains them, so a strong reference from one of them back to the handler, the renderer or the drawn tree closes a cycle the GC does not see. They hold those weakly (the handler's `WeakSelf` callbacks; `SkUiMetalSurface` holds its renderer weakly, the handler owns it), and `SkUiMetalRenderLoop` lists a surface only while it is in a window and has a renderer. The leak scenario `SurfaceRemovedFromLayout` checks this on devices.

## Animation tiers

| Tier | API | Thread | Examples |
| --- | --- | --- | --- |
| **Render-thread** (preferred) | `SkUiView.AnimateAsync`, `SkUiCoreNode.AnimateAsync`; internal `SkUiRenderTween` / `SkUiRenderFling`; `ContentSpinPeriod` | Render | Opacity, translation, rotation, scale; fling; `ScrollToAsync`; spinners |
| **UI clock** | `SkUiAnimationClock.Start(Action<double>, …)` | UI (vsync ticker: Choreographer / CADisplayLink in common modes / dispatcher) | Anything that must change arbitrary properties (colors, sizes); every tick re-records the affected nodes |

Render-thread animation rules:

- Values are reported back to the UI thread: every frame for scroll offsets, at completion for `AnimateAsync`. A frame's reports and completions go in one pooled batch (`SkUiRenderReports`) posted as a delegate created once, so a frame of a running motion allocates nothing. They are posted once the animations have moved and before the frame is drawn (a reveal's end, known only after drawing, goes in a batch of its own): what the UI thread does in answer runs beside the drawing. On Android this decides whether the frame is seen: a texture view's frame is put on screen by the UI thread, and a report posted after the drawing ran its work (a grid's new cells, 8 ms and more) ahead of that, past the refresh, where the next frame replaced it. The reported value is *acknowledged* (`SkUiRenderState.Acknowledge`), so writing it back to the bindable property does not count as a UI change.
- A scroll motion the UI stops is read synchronously: `SkUiRenderAnimation.CancelAtShown` cancels it and returns the report of its last frame, under a lock the render thread holds only while it advances that animation (never while it draws). No later frame moves it, so the UI knows what shows without waiting for reports still on their way, which it then ignores.
- If the UI explicitly sets an animated property, the animation is cancelled (superseded) and the UI's value wins.
- A new animation of the same property cancels the previous one.
- Detaching a node cancels its animations. Content spin, content slide and timelines need no bookkeeping: they run only while the node is actually drawn, so culled or hidden spinners and shimmers stop requesting frames.
- **One clock** (`SkUiRenderClock`): every surface's render thread composites with the same monotonic time (the Metal loop, GL views, Windows and software surfaces, and headless renderers by default). Animations that follow the clock instead of their own start (spinners, sliding content, shimmers) are in phase on every surface.

## Hit-testing and input

Input arrives on the UI thread and is hit-tested against UI-side state (frames, transforms, `ScrollX` / `ScrollY`). During a render-thread animation that state is at most one reported frame behind.

The GPU surfaces deliver native multi-pointer touches (pointer ids, DIP coordinates) plus wheel / trackpad scroll. The software path uses SkiaSharp touch events.

## Shadows and clips (FR-20, FR-11)

Both are render-node properties (`SkUiRenderProps.Shadow`, `ClipPath`), resolved on the UI thread by `SkUiVisualEffects` (one per node that has either) and reused while nothing they depend on changes, so committing the same frame twice commits the same objects.

Per node the compositor draws: transform → cull by `InkBounds` (visual bounds plus the shadow) → opacity layer (`LayerBounds`, which includes the shadow and the adornment) → **shadow** → body (`ClipToBounds`, `ClipPath`, content, children, overlay) → **adornment**. The shadow and the adornment are outside the node's own clips; a parent's clips apply.

A surface root's `Clip` is drawn the same way. On Android and Apple MAUI also clips the root's native container to it (through its wrapper view), which clips hosted native views to the shape too. On Windows only the drawn clip applies: MAUI's wrapper clip, a Composition clip on the overlay container's visual, made WinUI fail the app (0xC000027B), so `SkUiViewHandler` keeps `Clip` out of `NeedsContainer` and replaces MAUI's `Frame` command, which re-applies the clip after every arrange, with one that sizes the native shadow only; and a hosted native view there is clipped to its visible rectangle only.

### Adornments

A node can draw an adornment (1.19: badges, [SkUiBadge.md](../controls/SkUiBadge.md), [Badges.md](Badges.md)): a third picture after the body, once the body's clips are restored. It is inside the node's transform, opacity layer, press scale and scroll-linked clip, and outside `ClipToBounds` and `ClipPath`, so a badge can stick out of a clipped button or an avatar clipped to a circle.

- **Its own bounds:** where it draws is `SkUiRenderProps.AdornmentBounds`, apart from `Overflow` (what the content draws outside the layout rectangle). `VisualBounds` and `InkBounds` include it for culling and the recording cull rect, and an adorned node's opacity layer takes `InkBounds`. Since `Overflow` doesn't change, a badge that grows from "9" to "10" records only itself.
- **Its own dirty flag:** `SkUiRenderDirty.Adornment` records the adornment picture alone. A content record keeps the committed adornment unless the node's size or its `AdornmentBounds` changed (an image or text anchor moved), so a press or a transition frame records no badge. Look and scheme changes (`MarkLookChanged`) and `IsEnabled` changes mark the adornment too.
- **Its own motion (1.22):** `SkUiRenderProps.AdornmentMotion` scales the adornment picture about the middle of `AdornmentBounds` when composited: a badge growing in, shrinking away or bumping. It is an immutable `SkUiRenderAdornmentMotion` with its start on the render clock, committed once; the compositor asks for frames while it runs and records nothing. `VisualBounds` takes the largest scale it reaches.
- **Left out of the shadow and the press veil:** the shadow is drawn from the body, and the veil is part of the overlay. A change of the adornment alone bumps the ancestors' subtree versions, not the node's, so the node's cached shadow raster stays.
- **Not in skeletons, not hit:** a node drawn as skeleton bones draws no adornment; hit-testing keeps the layout rectangle.
- **Owned like the other pictures:** the compositor disposes a replaced or removed adornment picture; the immediate painter draws the adornment in the same place.

| Shadow kind | When | How it is drawn |
| --- | --- | --- |
| Outline | The node's own fill is opaque (`ISkUiShadowCaster.CreateShadowOutline`: background rectangle, label / button chrome, border outline with its opaque stroke, box, a shape's opaque fill and undashed opaque stroke), intersected with `ClipPath` | The path blurred by a mask filter (Skia caches blur masks; analytic on the GPU for rounded rectangles) |
| Content | Anything else (text, images, translucent or dashed shapes, layouts without an opaque background) | The alpha of the node's body (with its children) blurred and filled with the shadow's color or gradient (`SkUiShadowPainter`). The compositor rasterizes it into a per-node raster once the subtree has not changed since the last frame, and reuses it until the subtree's version, the shadow or the density changes; while the subtree changes from frame to frame (or has spinning content) it is drawn live through layers. A shadow drawn live because it just changed requests one more frame, so it is rasterized while idle instead of in the first frame of the next scroll; at most `MaxShadowRasterizationsPerFrame` (3) are rasterized per frame, the rest follow in the next frames |
| Glyphs (GPU surfaces) | A node that draws nothing but plain text (`ISkUiShadowCaster.CreateTextShadow`: an `SkUiLabel` or `SkUiCoreLabel` itself, not a subclass, with plain text and no background, chrome, corner radii, background painter, decorations or clip shape, drawn inside its frame at scale 1, so neither fitted nor overflowing (`SkUiTextLayout.DrawsInside`), and not shown as skeleton bones) | `SkUiRenderShadow.Glyphs`: a picture of the glyphs drawn in the shadow's color or gradient with its blur as a mask filter (`SkUiShadowPainter.RecordGlyphs`), recorded on the UI thread with the shadow and drawn at the offset; Skia caches the blurred glyph masks, so nothing is blurred again as items scroll in (1.14 B2: the text-shadow list went from 43 to 60 fps on the Galaxy S9). Raster canvases (software surfaces, Windows) and the immediate painter draw such shadows as Content shadows instead: blurring glyphs on the CPU every frame would cost more than one cached raster. The two match within 4 of 255 levels at phones' densities; a small blur on a 1× surface differs by up to 10 (macOS) or 25 (FreeType, which hints the glyphs the raster blurs) (`TextShadowTests`) |

**Subtree versions.** On the render thread every applied update and animation tick bumps `SkUiRenderNode.Version` on the affected node and its ancestors (once per pass). A node's own offset, transform and opacity only bump its ancestors, since the cached raster is in the node's own coordinates: moving, fading or scaling a shadowed node, and scrolling the list around it, reuse its raster. `SkUiCompositor.ShadowRasterizations` / `LiveShadows` count both paths for tests.

Shadow, clip and drawable changes are `Props` changes: no re-record. The compositor disposes the clip paths (`ClipPath`, `ChildrenClipPath`, `ContentClipPath`), shadow objects (outline, shader, blur filters) and drawables (with their shaders and shapes) a commit replaces, on the render thread between frames: the UI side keeps only its newest ones, so nothing else uses them. It also disposes a node's committed ones when the node is removed, when the compositor is disposed and when a batch is never applied: a render node leaves the tree only when its UI node is reset (detached, surface torn down), and a reset node forgets them (`ISkUiRenderable.ReleaseDrawingResources`) and makes new ones, so none is committed or read again. Nothing is left to the finalizer, whose disposals would contend with drawing. Batches themselves are reused (1.14): the compositor clears an applied batch and its updates (every reference dropped, nothing disposed: what they carried is the tree's now) and keeps a few for the recorder to fill again, and a frame that recorded nothing returns its batch unused, so a frame that moves nodes or changes nothing allocates nothing (`RenderAllocationTests`); a batch that is never applied is discarded, not reused. A committed path may be a copy of a shared one: borders with the same outline share its path operations (the content clip, the shadow silhouette; `SkUiStrokedOutlines`, a small cache keyed by the outline's points that owns its paths and disposes them when they are evicted), and each border commits its own copy (a Skia path copy shares the points), which the compositor disposes as any other.

## Composite-time effects

**Backdrop blur (1.21).** `BackdropBlurRadius` and `BackdropTint` on views and Core nodes become one prop, `Backdrop`: an immutable `SkUiBackdropStyle` (sigma, tint, fallback, corner radii; null on nodes without a blur, so other nodes' props grow by one reference), made by `SkUiBackdrop.Apply` and reused by the view while its values stay the same, with no native object: the compositor makes the blur filter itself, caches it on the render node by sigma (`SkUiRenderNode.BackdropFilter`) and disposes it when the sigma changes, the blur goes or the node is disposed. At full opacity, clipped to the node's scroll-linked clip, `ClipPath` and its rounded shape (its press-effect corners), it opens an empty save-layer whose `SKCanvasSaveLayerRec.Backdrop` is the blur and restores it at once: Skia composites the blurred copy of the current layer. Below full opacity the node fades as one group (CSS `backdrop-filter`): its opacity layer itself has the blur as its backdrop, so it starts as the blurred backdrop on `LayerBounds`; the compositor clears it outside the shape, `ClipPath` and scroll-linked clip (outside each one in turn), then draws the shadow, tint and body into it and fades it onto the parent. (A backdrop save-layer inside an opacity layer would read that still-empty layer, and fading the blur and the body as two layers mixes the tint with an already faded blur.) The tint is filled with the body, after the clips, before the content picture, with `SrcOver` (`DrawColor`'s default, `Src`, would replace the blur). Only GPU canvases blur (`canvas.Context` is not null, as for glyph shadows; `BackdropBlursOnRaster` for tests); raster canvases and the immediate painter fill the style's `Fallback` instead, and with reduced transparency (`SkUiTransparency`) the UI side commits no sigma and the fallback as the tint. `SkUiGpuWarmUp` draws backdrop layers, so the first blurred frame compiles no shaders.

**A view's 3D turn (1.19).** MAUI's `RotationX` / `RotationY` on an SkUi\* view or a Core node go into the same props as the carousel's tilt, with `TiltsLast` set: MAUI applies the turn after the scale and `Rotation` (`SkUiViewTransform`). A positive `RotationY` turns the right edge away and a positive `RotationX` the top edge, as on MAUI's native views (the renderer's own `RotationX` is the carousel's, the other way: a view's goes in negated). With both set, the view turns about Y first and then about X, as MAUI's Android and iOS views do, so its horizontal edges slant too. The eye is 400 DIPs in front (at least the view's size), the value MAUI's iOS code sets. Natives differ here: on iOS and Mac Catalyst MAUI's views turn without visible perspective (the turns are applied after the layer's `M34`), on Android the eye is a fixed 576 px (about 220 DIPs on a 420 dpi screen, stronger on denser ones). The view's hit-test matrix is the drawn one, so taps land on the turned view where it is drawn. Native views hosted below a turned drawn view are not turned.


Three generic render props let controls draw what changes every frame on the render thread, with nothing recorded or committed per frame. The engine knows no control that uses them.

| Prop | What the compositor does |
| --- | --- |
| `Drawable` (`SkUiRenderDrawable`) | Calls the drawable each time it draws the node, after the children and before the overlay, inside the node's clips. An animated drawable (`IsAnimated`) requests the next frame whenever it is drawn, and none while the node or its parent is culled or hidden |
| `ChildrenLayer` | Draws the node's children, and its drawable over them, into one layer on its bounds: what the drawable blends (source-in, source-atop, destination-in) acts on the children only |
| `DrawableSpace` | Makes the node's coordinates, as drawn this frame (moved, scrolled, animated), the `Space` of its descendants' drawables: one effect across many nodes follows the node |

A drawable gets an `SkUiRenderDrawContext`: the node's bounds, the render clock (`SkUiRenderClock`, one time base for every surface's render thread), the surface's matrix (surface DIPs to pixels), the nearest drawable space's matrix (the surface without one) and a scratch paint reset for each call. Its position follows the clock, not the moment it was committed, so drawables with the same timing are in phase on every surface, whenever they were shown or recycled. It is made on the UI thread, immutable once committed, and owned by the compositor like clip paths: disposed when a commit replaces it or the node goes, forgotten by the UI side on reset. A node keeps its drawable while what it depends on is unchanged, so committing the same frame twice commits the same object. Hit-testing and semantics are not affected.

**A shimmer (FR-31)** uses them ([SkUiShimmer.md](../controls/SkUiShimmer.md)); the effect's code is the shimmer's (`SkUiShimmerRendering.cs`), not the compositor's:

- *Silhouette* (default): the shimmer node has `ChildrenLayer` and a drawable that draws, over the recorded bones, the bone color source-in (the color shift: a color between bone and highlight), the wave band filled with the look's shader source-atop (moved from the clock, in the shimmer's or the surface's coordinates) and the pulse destination-in. One layer per frame, whatever the effect.
- *Bones*: the shimmer node is a `DrawableSpace` and draws nothing; each `SkUiShimmerBone` / `SkUiCoreShimmerBone` has a drawable that fills its rounded rectangle (shifted or pulsed) and, while the band crosses it, the band clipped to its shape, positioned in the shimmer's space so one band crosses every bone. No layer; everything else in the skeleton draws as it is.
- *A skeleton from the content* (C9b): while a shimmer shows its content as the skeleton, every control under it records nothing and gets the same bone drawable with its bones (several rounded rectangles: a bar per text line, its shape, its outline), made on the UI thread when its size, text or skeleton changes; containers record their chrome only in `Bones` mode. Each node keeps its place in such a skeleton (the shimmer and what its ancestors pass on: `Keep`, `Hidden`) in its skeleton state, set from the top: by the shimmer when it starts or stops showing its content, when the node gets a parent (before it measures: empty labels measure placeholder lines) and, as a safety net, in the recorder's children pass. Only nodes whose place changes are visited. `RecordContent`, `HasOverlay` and `GetRenderProps` read it (`SkUiSkeletonScope.Resolve`, O(1)); nodes in no skeleton have no state, so other trees pay a null check while skeletons show. Entering and leaving re-records each node once; this is UI-thread work, the compositor sees ordinary drawables.

**An image fading in** (`FadeAnimationEnabled`, [SkUiImage.md](../controls/SkUiImage.md#fade-in)) uses a drawable for as long as the fade lasts: the image view records its content without the image (the placeholder it fades in over), and its drawable draws a picture of the image at the opacity the render clock gives. A UI-clock animation of the same length ends the fade: the view records the image in its content again and commits no drawable, so frames stop. The drawable owns its picture; the picture holds the image's pixels, as recorded content does.

The immediate painter draws drawables at time zero (a still frame), with the painted node standing for the surface. Content shadows of a node with an animated drawable are drawn live.

## GPU pipeline warm-up

The first frame that uses a new GPU pipeline (a combination of shape, paint, clip and layer) stalls while the GPU compiles it: 25–65 ms on Metal, measured with the frame trace below, until the OS shader cache holds it. `SkUiGpuWarmUp` draws the operations SkiaUi uses (rectangles and rounded rectangles, gradients, paths, gradient and dashed strokes, arcs, text, images, clips, opacity and blur layers, blurred outlines; plain, rotated and scaled) into a small offscreen GPU surface and flushes it, in one short turn per frame once the surface has drawn nothing for a second (Metal: the shared context, on idle display-link ticks; Android: each GL view's context, on renders it schedules). An app's first screens, which draw several frames in a row, never wait for it. A step cannot be interrupted, so it is short: one kind of operation under one matrix. A turn runs steps until 8 ms are used up, so that short ones share a frame. An interaction waits for the turn that is running when it comes: up to 8 ms and the step that passes them. The steps left wait for another idle second after any frame that is not the warm-up's own (a surface that changes more often than once a second holds them back for as long as it does: a blinking caret until the field loses the focus, also a clock, a ticker or a progress value; on Metal one such surface does so for every surface of the app, because they share the context, and the first use of a pipeline then compiles it). On Android, where a step runs before its frame is shown, a frame that draws a commit or a motion never runs one, also when it was requested for the warm-up (`IsDueAfterFrame`), nor does the first frame of a surface that was created or resized. On Metal the display link pauses meanwhile and a delayed call on the render thread resumes it. `StepRan` tells diagnostics about each step; the device tests log the ones of 16 ms and more (`SKUILEAK_WARMUP`). On a cold shader cache it removes the stalls of the common pipelines (rectangles, rounded rectangles, gradients, clips, card shadows); combinations it does not draw still compile on first use.

## Frame trace (diagnostics builds)

`SkUiView.StartFrameTrace()` / `StopFrameTrace()` (internal, `SKUI_DIAGNOSTICS`) record per frame: apply, animations, draw, Skia flush and present (Metal), batches and updates, garbage collections, content shadows rasterized, and the interval since the previous frame. The demo's **Effects stress** page reports each scroll's slowest frames with them. Radius converts to sigma as Android and Skia do (`SKMaskFilter.ConvertRadiusToSigma`). The immediate painter draws content shadows live, giving the same pixels (tested).

## Not done yet / next steps

- Raster caching of stable subtrees (Flutter-style: rasterize after N stable frames, with a per-frame budget) on top of the per-node pictures.
- Recording off the UI thread for Core-only subtrees (Core nodes are not `BindableObject`s).
- Hit-testing against render-thread transforms during running animations.

## References

- Flutter `PipelineOwner` / repaint boundaries / `markNeedsCompositedLayerUpdate` (composite-time property updates).
- Avalonia compositor: batched UI → render-thread commits, render-thread composition animations.
- Uno Skia: per-visual `SKPicture`, UI-thread recording plus render-thread replay, `UnoSKMetalView` (paused `MTKView` + display link).
- DrawnUi `SKMetalViewRetained` (shared Metal context across views).
