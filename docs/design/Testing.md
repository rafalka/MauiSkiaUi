# SkiaUi testing

How SkiaUi is tested: the headless suite, memory-leak scenarios (headless and on devices), device profiling, the device checklists that are still open, and how to verify drawn UI on a device. Running the tests: [Development.md](../../Development.md#build-and-run); benchmarks: [Benchmarks.md](Benchmarks.md). The original test strategy is archived in [docs/archive/Testing-strategy-and-DevFlow-notes.md](../archive/Testing-strategy-and-DevFlow-notes.md).

## Automated tests (by area)

Run `dotnet test tests/MauiSkiaUi.Tests/MauiSkiaUi.Tests.csproj`. The library's plain `net10.0` target shares the actual node/layout/paint/input/clock sources with the device targets; only the native handler and builder registration are platform-conditional. Tests use real MAUI views without handlers and CPU Skia bitmaps, not replacement view mocks.

| Test class | Coverage |
| --- | --- |
| `TwinParityTests` | Every `SkUiX` / `SkUiCoreX` pair, the twins named otherwise (`SkUiView` / `SkUiCoreNode`, `SkUiLayout` / `SkUiCorePanel`, avatar, Markdown) and a reasoned list of SkUi types without a twin: properties with a twin of the same name and type, fluent setters on both layers, the same defaults, the same invalid values rejected, matching methods and events; the layers' conventions are rules, other differences a reasoned list (D3) |
| `CoreLayerContractTests` | FR-C1 over the public and protected types of `MauiSkiaUi.Core` and the namespaces below it: none but `SkUiCoreHost` derives from `BindableObject` / `Element`, and every `Microsoft.Maui.Controls` type (or type derived from one) in a public or protected signature is on an allow-list with the reason; an entry the API no longer uses fails too. One level deep: SkiaUi types in those signatures (the look, popup requests) are not followed (D7 of the 1.19 plan) |
| `PipelineTests` | Frame renderer, paint layers, measure/arrange, hit-testing, animation clock, ownership, Box/Ellipse/Line |
| `BasicControlsTests` | Label, Button, Image, Border, ActivityIndicator, toggles/chrome |
| `LayoutTests` | Grid, AbsoluteLayout batching, layout culling/Z-order, BackgroundColor semantics |
| `ScrollViewTests` | Offsets, pan, render-thread fling / animated scroll, wheel, no re-record on offset, scroll goldens |
| `RenderingTests` | Retained compositor: render-thread animation with a stalled UI, selective re-record, one root signal per frame, clip defaults, reparenting, immediate vs composited parity |
| `TextAndImageTests` | Linear wrap, grapheme-safe breaks, truncation, paint-only label changes, downsampled decode |
| `MauiContentViewTests` | Native overlay measure/arrange/touch contract, root-relative frames |
| `PerformanceTests` | 1,000-label warm recording measurement (no timing assertion) |
| `CoreLayerTests` | `MauiSkiaUi.Core` smoke/regression |
| `LookAndColorSchemeTests` | FR-18 / FR-19 look and color scheme |
| `ToggleStateTests`, `SliderTests`, `ProgressBarTests` | Three-state toggles and binding write-back, slider range / input / scroll competition, progress fill / indeterminate slide / `ProgressTo` |
| `OneWayBindingInputTests`, `OneWayBindingPickerTests`, `OneWayBindingItemsTests` | User and derived changes written as handler values: a one-way binding keeps applying after a drag, tap, typing, popup choice, scroll, pull or range clamp, in every control with a two-way property; two-way bindings still get the change |
| `SimulatedTapTests` | `SkUiDiagnostics.SimulateTapAt` / `SimulateTap(element, releaseOnlyIfTap)`: the winner and `IsTap` (a tap around a pan or a scroller is taken), `PassedToNative` under both native rules, a press that is not a tap (an observing pointer recognizer) is cancelled, a press another element's recognizer would take is cancelled (also when released on request) while passive content over the element lets it through, native overlays are not pressed, a tap whose handler ends its own press (cancels the pointers, disables its control, removes it; SkUi and Core, winning before or on the release) still reports its winner while a control disabled before the release takes nothing (#95) |
| `TransitionTests` | FR-26 state-change transitions on a deterministic clock: switch slide and mid-way reversal (one re-record per frame), no animation before the first frame or with reduced motion, stopped clock jumps to the end, quick-tap press and ripple origin, ripple pixels, slider glide, progress smoothing, Core parity |
| `AnimationClockTests` | Callbacks that dispose animations or stop the clock mid-tick; the internal stopped callback |
| `ContentAndTemplateTests` | P9: button image measure and placement per `ContentLayout` (RTL, scaled-down images, Core pixels, MAUI markup); radio button text / view content, chrome; MAUI's RadioButton `ControlTemplate` sample with drawn views and `SkUiContentPresenter` |
| `AccessibilityTests`, `KeyboardFocusTests`, `FontScalingTests`, `AccessibilitySwitchTests` | P10: semantics trees of both layers (MAUI semantic properties, merged tappable groups, visible bounds through scrolling and clips, actions per control, ids and change reports, hit-testing); MAUI `Focus()` / `Unfocus()` and visual states on drawn views, Core focus, tab order, keys, focus ring pixels, native focus hooks; `FontAutoScalingEnabled` on labels, buttons, radio text, spans, HTML, font images (global: `SkUiFontScaling.Factor`, focus-visible state) |
| `TextEditingTests`, `EntryTests`, `EditorTests`, `SearchBarTests`, `StepperTests`, `TextFieldAutofillTests` | Phase D: the editing engine (graphemes, words, bidi carets, composition, undo coalescing, incremental layout), fields of both layers (keys, mouse and touch selection, handles and the edit menu, clipboard, password, `MaxLength`, return behavior, focus without accessibility, keyboard avoidance, the proxy following the field, screen-reader text fields), the editor's wrapping and scrolling, the search bar, the stepper's coercion, buttons, repeats and value field, what autofill gets (the form, value changes, fills, fields leaving); a recording proxy stands in for the platform |
| `ComponentDemoTests` | One demo page per concrete control (editors/reset contract) |
| `MemoryLeakTests` | Leak scenarios (below): nothing a scenario built survives its surfaces; the detector self-test; long-lived commands drop listeners |

Clock tests never sleep. Interior pixels are exact; antialiased edge baselines and font goldens remain later work where not already covered by scroll solid-color goldens.

Reproduce the non-gating measurement:

```bash
dotnet test tests/MauiSkiaUi.Tests/MauiSkiaUi.Tests.csproj --filter FullyQualifiedName~ThousandLabel --logger 'console;verbosity=detailed'
```

It constructs 1,000 labels, measures/arranges a 400x600-DIP viewport, warms one picture recording, then records 30 frames. Before clip rejection/cached Z-order: 8.106 ms and 568,384 managed bytes/frame. After: 0.635 ms and 9,488 bytes/frame on the same Mac, Debug, .NET 10. These are indicative CPU measurements, not GPU FPS; no timing assertion is used. Remaining allocations include visible labels' font/paint resources, and native allocations are excluded. Use the device stress page's **Record** action for CPU recording of 1,000 buttons, and a native profiler for actual presentation timing.

## Writing tests for CI

Tests pass on a Mac and fail on CI when they depend on something the CI machines don't have. Design for these from the
start:

- **The Linux runner (`Build & test (Ubuntu)`) has no system fonts.** A typeface asked for by family name, or the
  default one, has no glyphs there: text measures 0 wide, shaping finds nothing, and a font image (`FontImageSource`,
  `SkUiFontImageSource`) fails to load with "The glyph has no size". macOS and Windows have system fonts, so a local
  run does not catch it.
  - Tests about text register the bundled Roboto Mono: `using var _ = SkUiTestHelpers.UseBundledFont();` and
    `FontFamily = SkUiTestHelpers.BundledFontFamily`. Assert on what that font gives, not on a system font's metrics.
  - Tests that only need *an* image or *some* content do not use glyphs: images come from PNG bytes made with
    SkiaSharp (`ImageLoadingTests.Png`, `LeakImages`), not from `FontImageSource`.
  - Leak scenarios (`tests/Shared/MemoryLeaks`) also run on devices, where `SkUiTestHelpers` does not exist: use
    `LeakImages` for images, and keep text in them to what still works when it measures empty.
  - A test that needs a platform font (an Apple system font, say) returns early when the host has none, as
    `TextKerningAndOpticalSizeTests` does.
- **Headless loads have no dispatcher.** A load that is not a memory-cache hit completes on the thread pool, where
  views skip what must not run off the UI thread (an image fade, for one). Use `SkUiTestHelpers.UseTestDispatcher()`
  in xUnit tests, or put the image in the memory cache first (shared scenarios: `ImageFadingIn`).
  `UseTestDispatcher()` runs dispatched work inline on whatever thread dispatches it, so background work that finishes
  while a synchronous test still works on the tree (a Markdown build handing its result back) changes the tree from a
  pool thread. Such tests use `SkUiTestHelpers.UseUiThreadDispatcher()`: work dispatched from other threads is queued
  until `TestDispatcherProvider.RunDispatched()` runs it on the test thread (`SamplesTests`).
- **CI devices may have Reduce Motion on.** Transitions and fades then jump to their end. A device scenario that is
  about an animation sets `SkUiMotion.ReduceMotion = false` while it starts it (devices only: headless test classes
  set the override themselves) and restores it.
- **CI machines are slower.** Wait for a state (a view committed, a load finished: `LeakScenarioContext.WaitForAsync`,
  a bounded loop of `SettleAsync`) instead of a fixed number of frames or milliseconds, and make a failed check say
  what each part's state was, so one CI log is enough to tell why.
- **Timing is not a budget.** Forced GCs in the parallel tests and other processes can stretch a run many times over,
  so a test about complexity compares how time grows between sizes, each keeping its fastest of many short runs
  (`LongParagraphWrapsInLinearTime`), not a number of milliseconds. Each run does the same amount of work at every
  size (the small input repeated), so all sizes are as exposed to collections and preemption: a run that alone
  allocates megabytes sees a gen0 collection every time once other tests allocate too, which a small run often escapes.
  Absolute speed is what `scripts/bench.sh` is for.

## Memory leak tests

One scenario catalog, [`tests/Shared/MemoryLeaks`](../../tests/Shared/MemoryLeaks/LeakScenarios.cs), runs in two places:

- **Headless** (`MemoryLeakTests`, part of `dotnet test` and CI). Each scenario is hosted on test surfaces, exercised, and its surfaces are disposed like a handler disconnect.
- **On a device** ([`tests/MauiSkiaUi.DeviceTests`](../../tests/MauiSkiaUi.DeviceTests), an app for Android, iOS and Mac Catalyst). Each scenario's page is pushed on a Shell stack, exercised with real handlers and platform views, then popped; Shell disconnects its handlers, as in apps.

**What a scenario does.** Leaks usually come from state that only exists after interaction, so every scenario exercises its UI first:

| Scenario | Exercise |
| --- | --- |
| `ButtonsClicked` | Buttons bound to a long-lived command, clicked twice each, disabled and re-enabled, a cancelled press; an image button |
| `TogglesTapped` | Switch, check boxes (one three-state), radio group, tapped several times |
| `SlidersAndProgress` | Horizontal, vertical and Core sliders dragged and tapped; progress bars animating and indeterminate at close |
| `LabelsReshaped` | Wrapped, truncated, RTL, Arabic, emoji, Simple / Shaped labels; text and width changed repeatedly |
| `MarkdownRebuilt` | Markdown views on both layers with every kind of block, a long-lived command and formulas (the inline one is checked, so a formula engine trimmed away fails on a device): a link tapped, the text streamed in, the style changed |
| `ChartsUpdated` | Charts, donuts and sparklines on both layers, on a long-lived collection, style and reference line: points tapped and dragged over, values and an axis changed, series removed (collected while the page is open), new values on their way at close |
| `DataGridScrolled` | A data grid over a long-lived collection, command, selection list and color scheme, with templates, styles, header groups and a sort and filter: flung both ways so rows and cells recycle, items and columns changed, rows selected by tap and keys, highlighted under the mouse, more loaded with the button and a template, filtered empty and back; closed mid-fling |
| `ContentTemplated` | Buttons with images (a long-lived shared icon edited while shown); radio buttons with text and view content and a long-lived shared `ControlTemplate`: tapped, content swapped, template removed and applied again; Core radio buttons grouped by `SkUiCoreRadioButtons.Group` with a long-lived callback |
| `ImagesReloaded` | Stream images: sources swapped, reloaded, aspect changed |
| `VectorIconsSwitched` | SVG icons on both layers: a shared `SkUiVectorImageSource` in images, an image button, a button and a slider thumb, recolored and resized while shown; a view growing and shrinking so its icon is drawn again; Core icons from text; a file the reader rejects |
| `AvatarsShown` | Avatar rows in a collection view (initials from bound names, badges) flung so rows recycle; avatars with a cached photo and a shared icon enlarged and their photos swapped and cleared; a Core avatar |
| `LayoutsRelayout` | Grid, stacks, absolute layout, border: resized; children added, removed, reordered, hidden; definitions changed |
| `TilesOverflowed` | Tile layouts on both layers with a row limit and an overflow tile (long-lived command): the overflow tapped, children added and removed across the limit, the limit lifted and set again, the template replaced and removed |
| `BindableLayoutItems` | MAUI `BindableLayout` on a wrap layout bound to a long-lived collection and on a stack with a template selector and an empty view: items added, inserted, replaced, moved, removed; cleared to the empty view and refilled; items source swapped |
| `ShimmersShown` | A shimmer of Core bones (repeated, surface-wide wave) switched to its content and back with a shared long-lived fade, its effect changed while shown; a shimmer of SkUi and Core bones in a card switched between bones and silhouette and to its content; a Core shimmer switched with a fade; a shimmer and a Core shimmer whose content is the skeleton (labels with and without text, a button with a long-lived command, a kept title, a card, an empty collection view showing placeholder rows) switched between bones and silhouette, a view's skeleton value changed, loaded and loading again; shimmer rows bound to a long-lived source in a collection view, flung so rows recycle; closed while shimmering |
| `StatesSwitched` | `SkUiStateContainer` on a grid and a stack: loading (spinner running), error (retry button, long-lived command) and empty states, switched directly and with the fade; a change rejected while one runs; hidden state views removed; automatic state change animations (a shared long-lived animation) retargeted while running; closed while one runs |
| `ContentDeferred` | Three tabs of `SkUiContentView` sections that load when shown (explicit content and templates with a long-lived command; delay, fade-in): tabs switched so some load, a waiting section removed, closed with sections waiting and delay timers pending |
| `CoreStatesSwitched` | `SkUiCoreStateContainer` over a Core list: loading (spinner running), error (retry button with a long-lived command, built by a factory) and skeleton states, switched directly and with the fade, a change rejected while one runs; automatic state change animations retargeted while running; closed while one runs |
| `ExpanderToggled` | `SkUiExpander` sections (explicit, template and lazy content, a hosted Entry, a long-lived command, both directions): expanded and collapsed by header taps, animated and not, reversed mid-animation, content replaced while collapsed; closed mid-collapse |
| `TreesFollowingTheTheme` | Cards on both layers with an `SkUiThemeColorScheme` (a long-lived pair, the look's): the theme switched and back (on a device), a token changed in place, a card removed, one moved, one given a fixed scheme |
| `CoreExpanderToggled` | `SkUiCoreExpander` sections (explicit and lazy content, long-lived commands, both directions): expanded and collapsed by header taps, animated and not, reversed mid-animation, content replaced while collapsed; closed mid-collapse |
| `SwipeViewsSwiped` | `SkUiSwipeView` rows in a `SkUiCollectionView` over a long-lived collection, sharing long-lived swipe items (declared with `LeakScenarioContext.LongLived`, so the tree walk does not track them) and a long-lived command: rows swiped open and closed, items tapped (a drawn item view, a swipe item that removes its row), opened by code, closed by flinging the list, an execute-mode swipe, a row recycled while open; closed mid-swipe |
| `AlternateSwitched` | `SkUiAlternateContentView` cards (explicit content and templates with a long-lived command, shared long-lived animations): switched directly and animated, retargeted while switching, an alternate replaced while hidden; closed mid-switch |
| `ScrollFling` | Vertical list with a nested carousel: drags, flings, animated scroll; closed mid-fling |
| `VirtualListScrolled` | `SkUiVirtualScrollView` bound to a long-lived collection (items of different heights, recycled template views): dragged, flung, scrolled to an index, items inserted and removed while shown; closed mid-fling |
| `CollectionViewUsed` | `SkUiCollectionView` bound to a long-lived collection, with long-lived selection, item-tap and refresh commands, a sticky header and an empty view: items tapped to select and deselect, flung, scrolled to an item, pulled to refresh, the selected item removed, the collection emptied and refilled; closed mid-fling |
| `RefreshPulled` | `SkUiRefreshView` (inline style, automatic completion) with a long-lived command around a header and a drawn scroller: pulled through the scroller and by the header (content held down while refreshing), each refresh ended by a deferral taken in `Refreshing`, a short pull released before the trigger (the indicator going back), the scroller replaced while the view still links to it (the old one must go); closed mid-pull |
| `RefreshPulledFromOtherEdges` | `SkUiRefreshView` pulled at the bottom around a drawn scroller, and horizontal `SkUiCollectionView`s over a long-lived collection that pull their own left and right edges (inline style), with a long-lived command: each pulled and held, items added at the held end, refreshes ended; an edge changed while refreshing; closed mid-pull |
| `CollectionViewSelectedTemplate` | `SkUiCollectionView` over a long-lived collection with a `SelectedItemTemplate` (taller rows with a button running a long-lived command), as a list (multiple, extended selection) and as a grid of two columns (single selection): items tapped and added so rows swap to the selected template and back, everything selected and cleared, flung so both kinds recycle, the selected template replaced; closed with rows selected |
| `CollectionViewItemsAnimated` | `SkUiCollectionView` over a long-lived collection with `AnimatesItemChanges`, as a list and as a grid of two columns with sticky collapsible group headers over long-lived groups: items inserted, removed (fading out over the items), moved and replaced, several changes while rows still glide, a group collapsed and expanded, the template replaced while removed rows fade; closed while rows glide and fade |
| `CollectionViewGrouped` | `SkUiCollectionView` over long-lived groups (a grid of two columns, sticky collapsible group headers), with a long-lived selected-items list and load-more command: headers tapped to collapse and expand, items selected, flung, scrolled to a group, groups and items added and removed, the template replaced; closed mid-fling |
| `GesturesMixed` | Tap, double tap, long press, swipe, pan, pinch (drawn and Core); closed with a finger down |
| `TextFieldsEdited` | Drawn entries (a password, a search bar with a long-lived command), an editor and a stepper showing its value, with their Core twins: focused (text input attached), typed in, a word long-pressed (handles and the edit menu), tabbed through, the editor scrolled, the stepper stepped and its value typed, text set by code; closed with a field focused |
| `CustomActionsPerformed` | Drawn and Core cards that share one long-lived list of screen reader actions with a long-lived command, and one with a list of its own: read through a semantics tree, performed, the shared list and an action's text changed, a card of each layer removed |
| `AccessibleFocused` | Drawn and Core controls with semantic properties, read through a semantics tree that reports changes; focused by `Focus()` and Tab, activated by keys and screen-reader actions; a focused row removed; buttons tagged with a long-lived object |
| `AnimationsRunning` | Render-thread animations and a spinner running at close; nodes detached mid-animation |
| `ShapedBordersReshaped` | Equal ticket-shaped borders on both layers sharing one outline and content clip (shadowed); some resized, re-stroked and reshaped, some removed while the others keep the shared clip |
| `SurfaceReplaced` | A page replaces its GPU surface with a software one and back (device only) |
| `SurfaceRemovedFromLayout` | GPU and software surfaces (a button, a drawn entry, a native overlay, a spinner) removed from a live MAUI `Grid` without disconnecting their handlers, as `Grid.Clear` or a native list's cell does; the second time with a drawn entry focused (device only) |
| `MovedBetweenSurfaces` | A subtree with gestures, a scroller and a native Entry moves between two surfaces |
| `CoreControls` | Core buttons, toggles, table and scroll view: clicked, scrolled, rows removed |
| `NativeOverlays` | Entry / Editor overlays in a drawn scroller (snapshot mode): scrolled, focused, content replaced |
| `NativeNesting` | GPU and software surfaces inside a native `ScrollView`, each dragged |

**What is checked.**

- **Interaction took effect.** Each run checks its own results (clicks counted, every gesture raised, offsets moved). A leak check over an interaction that silently did nothing would prove nothing.
- **Removed while open.** Objects a scenario removes (children, replaced overlay content and its native view, discarded surfaces) must be collectable while the rest of the page is still alive. This catches leaks that grow for as long as a long-lived page lives.
- **After close.** Everything else must be collectable: the page, every MAUI view, drawn view and Core node, each handler and platform view, and what surface handlers own (renderer, compositor, GPU / software surface, overlay container). Survivors are listed by type and text, e.g. `SkUiViewHandler of SkUiCoreHost`.
- **The detector itself.** A scenario that deliberately retains its root must be reported (`DetectorReportsADeliberateLeak`; the device app runs it first).

**Text focus.** Android's `InputMethodManager` and MAUI's Apple keyboard helper keep the last focused text field until another one gains focus; a plain MAUI page does the same. After a scenario focused a field, the device runner therefore focuses the test page's own field, as the next screen of an app would. On Mac Catalyst, `LeakScenarioContext.FocusAsync` also turns the control's focus ring off: UIKit keeps a field alive once it drew a `UIFocusHaloEffect`, which MAUI sets on an Entry from macOS 26 on (a plain MAUI page leaks it too). The ring shows only while the app is the active one, so without this the result depended on which window was in front.

**Pool threads (.NET 10 on devices).** Mono scans thread stacks conservatively, so a pool thread that waits for work keeps what a stale slot of its stack still points to: the last document built or image decoded there, and through its parents the whole page. It lasts until the thread gets other work or ends (after 20 s idle), so it is not a leak and does not grow; plain .NET objects made in a `Task.Run` are kept the same way. `MarkdownRebuilt` failed in most net10 runs on Mac Catalyst because of it, `AvatarsShown` in a few. On Mono, `LeakTracker.WaitForCollectionAsync` therefore gives every idle pool thread work that overwrites its old stack between collections (`LeakTrackerTests`). What a thread really keeps (a thread static, running work) is still reported. CoreCLR and Native AOT know which stack slots are live, so net11, `--aot` and headless runs do not need it and skip it (`LeakTracker.IsMono`, asked at run time). To see what a stack pins on Mono, start the app with `MONO_GC_DEBUG=print-pinning`.

**Images.** Decodes run off the UI thread through a shared gate (`SkUiImageLoader.DecodeGate`, as many slots as processors, at least 2), so on a two-core CI runner a scenario's image can wait behind other tests' decodes, and a shared icon decodes the first time a process uses it (or after the memory cache was cleared). A load still queued when the page closes holds its view (the gate's waiter list roots its continuation) until it runs, which the check reports as a leak. A scenario that shows images therefore waits for them before it closes (`await context.WaitForAsync(image.LoadingTask)`, `ImageLoadingTask` on buttons and chips) and checks in `CheckInteraction` that they loaded. `MemoryLeakQueuedDecodeTests` runs the scenarios exposed to this (`TextFieldsEdited` failed on CI) with the gate held and the cache cleared.

A scenario whose loads must complete on the UI thread headless (a fade starts only there: a load from a file completes on the thread pool, with no dispatcher to marshal back to) warms the memory cache first and waits for that with a long timeout (`WaitForAsync(task, timeoutMs)`): with the default 3 s, a warm-up queued behind other tests' decodes left the views joining the warming loads, so none faded (`ImageFadingIn` on CI). `MemoryLeakQueuedDecodeTests` holds the gate past the default timeout for it.

**Run on a device:**

```bash
scripts/device_tests.sh -t maccatalyst
scripts/device_tests.sh -t ios                          # booted simulator; -s UDID for a device
scripts/device_tests.sh -t ios -s <udid> --xcode /Applications/Xcode-26.6.0.app   # below iOS 17 (mlaunch), when the default Xcode cannot mount the device's developer image (HE0032)
scripts/device_tests.sh -t android -s 2299011508047ece
scripts/device_tests.sh -t android -S ButtonsClicked,NativeOverlays
```

The script builds the app in Release (no debugger or Hot Reload keeping instances alive), launches it with `--autorun --exit` and collects its console lines:

- `SKUILEAK_START`;
- `SKUILEAK_RENDER {json}` for the render check;
- `SKUILEAK_HOSTED {json}` for the hosted-control check;
- `SKUILEAK_SURFACE {json}` for the surface-state check;
- `SKUILEAK_REVEAL {json}` for the password reveal check;
- `SKUILEAK_INPUT {json}` for the input connection check;
- `SKUILEAK_KEYBOARD {json}` for the keyboard place check;
- `SKUILEAK_READER {json}` for the screen reader state check;
- `SKUILEAK_DETECTOR {json}` for the self-test;
- one `SKUILEAK {json}` per scenario;
- `SKUILEAK_WARMUP`, anywhere in between, for each GPU warm-up step that held the render thread for 16 ms or more: a check that failed because no frame came may have waited for one (on Android `logcat.log` has the time of each line; elsewhere only its place in the log tells when);
- `SKUILEAK_DONE`.

It prints a table and exits non-zero on any failure. Logs go to `artifacts/device-tests/<timestamp>/`.

- **`--aot`:** builds the app with Native AOT (which implies full trimming).
- **`--trim`:** builds it fully trimmed, without AOT.
- Either way, the script fails when the app build reports a trim or AOT warning for SkiaUi code.
- **Render check:** before the scenarios, the app draws a label, a button and an app-defined view with an overlay layer offscreen, and checks their pixels (`SKUILEAK_RENDER`). Leak scenarios alone would not notice a build where drawing silently breaks. It also loads a `MauiImage` (an SVG item, by its generated PNG name) and checks it lays out at its 48 × 48 base size from the display-density file, and that a `FontImageSource` glyph renders synchronously in a `ConfigureFonts` font: the platform-specific image lookups of P4. Last, it checks that `SkUiWeakEvent` still tells closures from objects in that build (a lambda capturing a local keeps firing after a collection, an object's handler does not keep it alive): it relies on compiler-generated type names, which trimming or Native AOT could change.
- **Hosted-control check (A6):** `HostedControlsCheck` opens a page with an Entry, an Editor, a WebView, an Entry in a nested horizontal scroller, one in a collapsed expander, one under an ancestor with `ClipToBounds`, one that gets replaced, a `Border` with a `Button` and a layout of labels, all hosted in a drawn scroller. After each step it reads every native view back from the platform (`SkUiMauiContentView.GetNativePlacement`: the clip wrapper's and the view's laid-out geometry, whether it shows) and compares it with the drawn tree's frame, visible part and hidden state, within 1 DIP (`SkUiMauiContentView.FindNativePlacementMismatch`, also behind the demo's **Check native placement**). On Android it also checks that a screen reader can reach what each shown native view holds (a `Border` with a `Button` among them), and that it stops at the labels with something to read only. On Apple platforms it also checks that UIKit offers a wheel, a trackpad scroll and a pinch over each native view to the drawn tree's recognizers, that a held touch does not make them wait, and that the container tells a point over a native view from a drawn one (whether its pinch recognizer or the surface's begins), on a GPU and on a software surface. The steps are: first layout, instant scrolls of both scrollers, an animated scroll (snapshots on Android / Windows, live placement on Apple; the motion must be observed, else the step fails) and the restore after it, a focused Entry that keeps focus and stays live while scrolling, the same tree on a new page, expand and collapse, a replaced control, and resizing the clipping ancestor and the scroller without an offset change (`SKUILEAK_HOSTED`). `--placement-tolerance -1` must make it fail (`scripts/device_tests.sh -t maccatalyst -S NativeOverlays --placement-tolerance -1`): proof that it compares real native geometry.
- **Surface-state check:** `SurfaceStateCheck` opens a page with a software-drawn label in a hidden `ContentView` and a button in a disabled one, then shows and enables them and hides and disables them again. After each step the internal SkiaSharp view must show and take input (MAUI state and native view), and the root's native view must show or hide with its container (`SKUILEAK_SURFACE`). The SkiaSharp view has no MAUI parent: MAUI propagates inherited state (effective visibility since MAUI 10.0.120, `IsEnabled`) through visual children, which it is not, so a parent's state taken at creation would stay (#69). The root's native view shows and hides it; the drawn tree handles `IsEnabled`.
- **Password reveal check (1.9 E1):** `PasswordRevealCheck` first moves the focus between a user name and the password field (iOS: with the keyboard's Next key and with taps on the surface; another first-responder view with its own content type each time, the keyboard staying; Mac: a right click over a field's text goes to its text input view and keeps the selection, one on the reveal button or beside the fields does not), then focuses a drawn password field (`ShowsPasswordRevealButton`) with the platform's real text input, reveals it with a tap on its drawn button through the surface, hides it with a second tap, then reveals it and moves the focus away. It requires: the same platform input session before and after revealing (Android: the input connection the input method holds, so the keyboard was not restarted; iOS: the same first-responder input view) and a password field for the platform throughout (Android: a password input type, the input method active and accepting text; iOS: `secureTextEntry`, the same keyboard type), the focus kept, no copy or cut, the semantics' password flag and value following the state, on Apple VoiceOver's element (value, and text navigation while revealed), and the text masked again once the focus leaves (`SKUILEAK_REVEAL`).
- **Input connection check:** `InputConnectionCheck` (Android; passes elsewhere) focuses a drawn entry, composes a word through the input method's connection, asks the container for a second connection as Android does when the input method changes, and moves the caret as a tap does. Edits through either connection must go on from the field's own text and caret, a connection closed in the middle of a batch must keep what it wrote, and so must a batch still open when the next connection comes, and neither may edit once the field let go (`SKUILEAK_INPUT`).
- **Keyboard place check:** `KeyboardPlaceCheck` (Android; passes elsewhere, and where no soft keyboard comes) focuses an entry at the bottom of a page, so the window pans above the keyboard (adjust-pan), then an autocomplete with a sheet, for which the pan goes back. A keyboard that comes for the entry and goes again fails the check. The reported top of the keyboard must be the real one both times, the sheet's list must end there, and the sheet must stand where it does when no field was focused before (`SKUILEAK_KEYBOARD`). Each step waits, up to a limit, until what it needs is there and nothing moves any more, then compares: on a loaded emulator a sheet's 0.4 s closing motion has taken from 2 to 11 seconds, so fixed waits do not hold.
- **Screen reader state check (1.23):** `ScreenReaderStateCheck` (Android, iOS and Mac Catalyst; passes on Windows) asks the surface's own accessibility objects, with no screen reader running, for the place of radio buttons in their group and the expanded state of expanders, on both layers, before and after the platform's expand or activate (`SKUILEAK_READER`). The headless tests stop at the drawn tree. On Android the elements exist only while something uses accessibility: without TalkBack, run `adb shell uiautomator events` during the test (it stops TalkBack while it runs), else the result says "NOT CHECKED". The event for a new expanded state (Android 16) is checked only with TalkBack on.
- **Shared services check (#140):** `SharedServicesCheck` (Android; passes elsewhere) focuses a drawn field, then a native `Entry` and back, disposes separately fetched peers of the input method, accessibility and autofill managers (as MAUI 10.0.130 to 11.0.10 do with the input method manager on a native field's focus change, and as any code that `using`s a system service does: the peer is shared by the whole app), and focuses the drawn field again. It requires that the peers kept by the text input (input method and, on API 26+, autofill) and the screen reader query (accessibility) were the ones disposed, then that each is looked up again: no exception, live kept peers, and the input method active and accepting text for the drawn field (`SKUILEAK_SERVICES`). The accessibility helper's own manager is reached only with a service on (TalkBack), so it is not covered. Before the fix the keyboard's posted `showSoftInput` threw `ObjectDisposedException` and the app crashed.
- **CI** runs the device tests on Mac Catalyst with `--aot` (net11 on pull requests, net10 too on pushes and manual runs) and on an Android emulator (API 35, x86_64, KVM on Ubuntu) with `--trim`. On Android the script builds only the device's ABI (`ro.product.cpu.abi`). On an emulator it also closes system dialogs ("… isn't responding", "… keeps stopping") and keeps new ones from showing while it runs (Android then ends an app that hangs, the test app too): a dialog holds the window focus, and Android connects the keyboard only to the focused window, so the reveal, services and `TextFieldsEdited` checks fail under one (the likely cause of CI's occasional red Android runs until 1.22: reproduced on an emulator, not seen on CI). When the app's window has no focus all the same, the script says which window has it, and `logcat.log` in the results has the device's whole log. iOS devices below iOS 17 (not supported by `devicectl`) are installed and launched through `mlaunch` directly; Xcode 27's developer image no longer mounts on iOS 16, so pass `--xcode` with an older Xcode (`mlaunch --sdkroot`).

Launched normally, the app shows the test page: **Run all**, **Rerun failed**, **Self-checks** (detector and render check), and **Run** per scenario, with results and survivors inline.

## Page tour (smoke run of the apps)

`scripts/page_tour.sh` (Windows, Git Bash) builds the demo and the samples app and launches each with `SKUI_TOUR=1`. The tour ([tests/Shared/PageTour/PageTour.cs](../../tests/Shared/PageTour/PageTour.cs), linked into both apps) opens every page in turn: the demo's flyout pages and component demos, and the samples app's section pages and examples. It scrolls each page's scrollers to the end and back (scroll views on both axes, collection views, carousels, and Core scroll views under an `SkUiCoreHost`), then quits the app.

- **What it logs:** every exception with the page it happened on, also first-chance ones the code catches, because a caught exception can still hide a bug (the accessibility page's overlay sized to -1 threw inside `ConnectHandler`).
- **When it fails:** the script exits non-zero when an app crashed (also while closing, after the tour) or did not finish, or threw an exception that is not on the script's known list. The known list covers DevFlow's agent retrying its broker, cancellations, MAUI's packaged-app probe and `SkUiColumnsModel`'s caught format.
- **Options:** `--all` lists the known exceptions too, `-d MS` sets how long each page stays open, and `-a demo|samples` runs one app. Logs go to `artifacts/page-tour/<timestamp>/`.
- **Published apps:** `-a demo --exe PATH` tours an executable that is already there. [demo-publish.yml](../../.github/workflows/demo-publish.yml) runs it on the Windows apps it attaches to a release: those are trimmed ([WindowsAppPublish.targets](../../WindowsAppPublish.targets)), and what trimming breaks shows only at run time. Before WinUI's reflection on MAUI's view models was accounted for, the trimmed demo stopped at page 44 of 148.
- **Limits:** pages are opened and scrolled only. Nothing is tapped, so popups, pickers and dialogs are not covered.
- **Other platforms:** the tour runs on any platform (`SKUI_TOUR=1` in the app's environment) and writes to the console (logcat on Android), but only the Windows run is scripted.

## Device profiling (dotnet-trace)

Always profile **Release** builds. The demo enables emulator/simulator diagnostic defaults from the [MAUI profiling guide](https://learn.microsoft.com/dotnet/maui/fundamentals/profiling) unless you pass `-p:EnableProfiling=false`: Android emulator `10.0.2.2` + `connect`, iOS simulator `127.0.0.1` + `listen`, port `9000`, `DiagnosticSuspend=false`.

```bash
# Android emulator (runtime profiling)
dotnet build MauiSkiaUiDemo/MauiSkiaUiDemo.csproj -t:Run -c Release -f net11.0-android

# iOS simulator
dotnet build MauiSkiaUiDemo/MauiSkiaUiDemo.csproj -t:Run -c Release -f net11.0-ios

# The .NET 10 line (net10.0-*): the same from net10/ (SDK 10, net10/README.md), e.g. cd net10 && dotnet build ../MauiSkiaUiDemo/... -f net10.0-ios

# Startup profiling: -p:DiagnosticSuspend=true
# Physical Android device: -p:DiagnosticAddress=127.0.0.1
# Store/CI packages without diagnostic endpoints: -p:EnableProfiling=false
```

Collect with `dotnet-trace collect --dsrouter android-emu --format speedscope` (or `ios-sim` / `android` / `ios`). Do not ship packages built with profiling enabled.

A diagnostic endpoint sets `EnableDiagnostics`, which by default also turns on MAUI's visual tree diagnostics (`Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics`). Those look up the new child's index among its parent's children on every logical child add, so building a layout with N children costs O(N²): with them on, a 1,000-button grid took 4× longer to build on .NET 11 iOS (CoreCLR); on .NET 10 (Mono) it barely changed. The demo turns them off in non-Debug builds that have profiling on, and keeps the endpoint. Do the same in your own app before you measure.

## Device acceptance checklists (still open)

Automated device inspection is blocked by `MSB4099` in the installed MAUI extension's DevFlow injection targets on some machines; use [`scripts/device_verify.sh`](../../scripts/device_verify.sh) for plain CLI launches. No screenshot, contrast, or GPU frame-rate result is claimed until checked on-device.

### Primitives

- Launch on Android or Apple; confirm the box, ellipse, line, and software strip appear.
- Inspect `Scene` and hosted descendants: non-zero bounds; only `Scene` and `SoftwareSample` own handlers.
- Tap the box/ellipse through native input; verify `TapStatus` increments and the fill changes.
- Replay animation; verify intermediate transforms change, then `AnimationStatus` returns to `Idle` and the root clock/render loop stops.
- Inspect rendered native label/button colors and a screenshot, including a compact viewport.

### Composition + Stress

- Launch Controls at compact phone and tablet/desktop sizes; inspect `ControlsHost`, `ControlsScroller`, `EarthImage`, and `AddObservation` bounds. Verify one native surface and handlerless descendants.
- Confirm offline Earth image, text wrapping, Grid columns, style colors, pressed/disabled feedback, observation count binding and reset command.
- Pan from a button: no click after threshold; fling settles; new press interrupts. Tap after scrolling must hit the translated control. Exercise Back to top and desktop wheel input.
- Navigate to Stress, confirm config-only UI, Run test (default 1,000 children / HW on), note timings, scroll to the last button, tap it, run Record/Scroll/Top, and navigate back. No stale animations or extra surfaces should survive navigation.
- Query actual runtime foreground/background colors and inspect screenshots. Accessibility and keyboard: see [below](#accessibility-and-keyboard-p10).

### Native overlay (`SkUiMauiContentView`)

- Confirm the native `Editor`/`WebView` overlay actually renders and receives input on `MauiContentViewDemoPage`, positioned correctly over its Skia host, including after scrolling/resizing the page (v1 does not snapshot during scroll, so any positioning drift while scrolling would be visible here first). The page uses a responsive 2-column `SkUiGrid` (tablet: labels above Editor|WebView; phone: label|control per row) with a full-width Refresh button, and the Editor's HTML text live-updates the WebView — verify both the live-typing update and the button, and that labels/button stay aligned with the two native overlays when rotating or resizing across the 720 DIP breakpoint.
- Confirm the overlay repositions correctly when nested inside other layouts (Grid/StackLayout/AbsoluteLayout), not just a single ContentView, and when an ancestor's `TranslationX`/`TranslationY` changes (e.g. during a transform animation), since `ComputeRootRelativeFrame()`'s accumulation is unverified on a real native container.
- Inspect Basic controls' rendered colors/contrast (Switch/CheckBox/RadioButton especially) and the Border's rounded-clip content.
- Verify Stack/Absolute layouts' native-vs-drawn spacing and positions visually match at a few sizes/orientations.

### Hosted controls (A6)

Automated: headless `HostedControlsTests`, `OverlayScrollTests`, `OverlayTranslationTests`, `OverlayMaskTests` (drawn overlays covering native views, 1.20 S2), `MauiContentViewTests` (also the hosted cases in `ExpanderTests`, `RtlLayoutTests`, `AccessibilityTests`) and the `NativeOverlays` leak scenario; on devices, the hosted-control check of `scripts/device_tests.sh` (above). The checks below need a person (soft keyboard, IME, native touch handling).

Page: **Native overlays in ScrollView** in the demo (Entry ×3, Editor, Entry in a nested carousel, Entry in an expander, a WebView that scrolls inside, a last Entry at the end of the list). **Check native placement** compares every native view with the drawn tree and reports in the status line; use it after each step, also with the keyboard up.

Windows, page **Looks side by side** (the device tests have no Windows head): both sections of native MAUI controls, hosted without a size request, show in full, scroll with the page and are clipped under its title. The activity indicator below them, hosted by itself, is 32 x 32: a size from the platform's style counts.

1. **Focus and soft keyboard:** tap Entry 1, type; tap the last Entry (end of the list) with the list scrolled so it sits in the lower half: the keyboard must not cover it (the page or the list moves it into view) and the caret shows. Check native placement with the keyboard up, then after it closes. Rotate with the keyboard up.
2. **IME composition:** type with a composing keyboard (Japanese / Chinese pinyin / Korean; Gboard or the iOS keyboard): the marked text and candidates show at the field; autocorrect and dictation insert into it. Select text: handles and the edit menu (copy, paste) work, and the loupe on iOS.
3. **Scroll while focused:** with Entry 1 focused (keyboard up), drag and fling the list: the field stays live (no red snapshot outline) and moves with the list; typing goes on after the fling.
4. **Snapshots (Android, Windows):** fling the list: every overlay shows a red outline (HighlightSnapshots) and moves exactly with the drawn rows, also with **Stall 2s** (in the page's "three dots" menu) chosen during the fling; when the list stops, the native views come back in place without a jump or flash. Repeat on the carousel (horizontal).
5. **Live mode (iOS, Mac Catalyst; ScrollMode Live elsewhere):** drag slowly and fling: the native views follow the rows with at most a frame of lag and never cover the drawn header / footer.
6. **Drags that start on a native control:** start a vertical drag on an Entry: the list scrolls (the Entry does not select text); a tap places the caret; a horizontal drag on an Entry selects text. Windows: the same with touch and pen; a mouse drag selects text.
7. **WebView scroll nesting:** drag inside the WebView: its page scrolls first; at its end the gesture does not leak into odd states (the drawn list scrolls on the next drag). Pinch-zoom inside the WebView stays native.
8. **Expander:** expand: the Entry appears with the content (clipped while the content grows), stays aligned when the list scrolls; collapse: it hides with the content.
9. **Navigation:** focus an Entry, navigate back with the keyboard up, open the page again: no stale native view on the other page, the keyboard closed.
10. **Ancestor animations (#100):** **Slide list in** moves the list down by its height and animates it back with `AnimateAsync`: the native views (red-outlined snapshots during the animation, on every platform) move with the drawn rows, and are live and in place when it ends (the page checks native placement by itself). A focused Entry stays live and shows in place at the end.
11. **Drawn overlays (1.20 S2):** on the **SkUiMauiContentView** gallery page, focus the editor and tap **Open sheet**: the editor lets go of focus and the keyboard, and both native views show as snapshots under the scrim from the first frame the sheet draws (never over it; on Windows, whose captures are asynchronous, note how many frames the live view shows over the opening sheet); taps on them do nothing; on closing they are live in place without a flash. **Open panel**: only the native views the panel covers freeze, also while you drag it up toward the top, and the ones it leaves come back live when it rests. With `HighlightSnapshots` on, the frozen ones show the red outline.

Record what was observed per platform here (date, device, result). **Run 2026-10-06:** hosted-control check passed on Mac Catalyst (macOS 27), an iPad simulator (iOS 26.5) and a Galaxy S9 (Android 10), after it found that a focused Entry scrolled out of view lost focus on Android (fixed); the manual steps above are not run yet. Windows not run.

### Drawn text input (Phase D)

Pages: **Entry**, **Editor**, **SearchBar** and **Stepper** in the demo's component gallery (each next to MAUI's control), and the fields in a drawn scroller. Proxies: [TextInput.md](TextInput.md#platform-proxies-d2). Checked so far: an Android emulator with Gboard (typing, suggestions, backspace, long-press selection, handles, the floating toolbar, copy / paste, horizontal scrolling) and the iOS simulator (typing, autocapitalization). Windows 11 (2026-10-15, hardware keyboard and mouse, Polish layout): typing, Enter / Completed, arrows, Ctrl + arrows, Home / End, Shift selection both ways, Backspace / Delete, Ctrl + A / C / V / Z / Y with word-level undo, non-Latin letters and an emoji, password masking, the editor's lines and Up / Down, the search bar's search, the stepper's typed value, clicks, double click, the right-click menu (and closing it every way), focus moving to and from native fields by click and Tab. Reported 2026-10-16: physical iOS and Android devices, Mac Catalyst, the Windows touch keyboard and IMEs. Android autofill (D14) on a Galaxy S9 (Android 10, Samsung Pass, 2026-10-16): the service parsed the drawn user name and password by their hints and the code field by its placeholder, offered its credentials on the drawn user name field, and offered to save the typed pair on **Sign in** (`SkUiAutofill.Commit`). Run 2 (2026-10-16, samples app): with the code field in the sign-in form, Samsung Pass saved the code as the user name, for the native form as much as the drawn one (the code moved to its own step); the save prompt after **Sign in** on the drawn form showed, then closed by itself about 2.5 s later as the code page appeared, after Android focus had moved to a hosted `EditText` on another page (open: why focus lands there when a focused drawn field's page is replaced); the native form showed no prompt in that run. Keys injected with `adb shell input text` right after a field takes focus are partly lost while the service's popup opens, on the native `Entry` as much as on the drawn field: type by hand. Still open: the steps below for composition, dictation and the other password managers.

1. **Multiline keys:** in the editor, Enter after a word that is still composing keeps the word and starts a line; Backspace at a line's start joins it to the previous line (Samsung Keyboard sends both as key events, Gboard as text). Checked on a Galaxy S9 with Samsung Keyboard (2026-10-15).
2. **Keyboard and focus:** tap a field: the keyboard shows and the caret blinks; tap another field: the keyboard stays; tap outside or press Done: it hides (Android hides on Return, iOS gives focus up). `Keyboard="Numeric"`, `Email`, `Telephone`, `Url` and `ReturnType` change the keyboard and its return key; a password field gets the password keyboard and no suggestions.
3. **Composition:** Japanese (romaji → kana → kanji), Chinese pinyin and Korean (Hangul syllables built and broken by Backspace) on Gboard, Samsung Keyboard and the iOS / macOS / Windows IMEs: marked text underlined, the candidate window at the field, committing and cancelling. Reconversion of committed text where the IME offers it.
4. **Autocorrect, suggestions, dictation:** accept a suggestion (it replaces the word), undo an autocorrection, dictate a sentence (the dictation placeholder at the caret on iOS), swipe typing.
5. **Autofill and password managers:** a username and password pair (`AutofillHint`) offers saved passwords and one-time codes and saves new ones: iOS through the Passwords app, Android through the autofill service (D14); Windows: nothing expected. Steps [below](#password-managers-and-autofill).
6. **Selection:** long press, double tap (at a normal finger's pace, the field focused or not: the word stays selected with the menu over it), handles dragged across lines and out of a scrolled field, the edit menu's cut, copy, paste and select all; mouse and trackpad selection, right click, Shift + arrows, ⌘ / Ctrl shortcuts and undo on Mac Catalyst and Windows.
7. **Moving the caret (D15):** Android: a tap shows the drop under the caret (hidden after 4 s, when typing); dragging it moves the caret with the system magnifier above the finger, also when the handle hangs below the field. iOS: dragging the caret moves it with the loupe (iOS 17+); a double tap on the word under the caret still selects it. Checked on a Galaxy S9 (Android 10) and the iOS 26.5 simulator (2026-10-15).
8. **Keyboard avoidance:** fields at the bottom of a drawn scroller come above the keyboard when focused and when the keyboard changes height (suggestions bar, emoji keyboard, rotation); scrolling the page with the keyboard up keeps the candidate window at the field.
9. **Screen readers:** TalkBack, VoiceOver and Narrator read the placeholder and the text (bullets for a password), set the text, move the cursor. VoiceOver (iOS device, Mac Catalyst): the field is read as a text field ("is editing" once focused); in SkUiEntry and SkUiEditor, the rotor's Characters, Words and Lines (the editor's wrapped lines) read with swipe up / down and the caret follows (type after moving: the text goes there); a selection made with the rotor's text selection or the edit menu is read; a password reads bullets only. Checked in-process on the iOS 26.5 simulator (2026-10-16: the element's `UITextInput`, word and line ranges, the caret moving); VoiceOver itself not yet.
10. **Lists and popups:** fields in collection view rows keep their text when rows recycle; a drawn picker popup opened over a focused field draws on top.

Every step below compares the drawn field with MAUI's native one on the same page (the demo's gallery pages show both; the samples app's **Sign-in form** has a drawn form and a native one). What the native field does is the expected result; a difference is a bug unless the step says otherwise. The **Entry** page's feedback line shows `Text`, `CursorPosition` and `SelectionLength` after each change: check it after each commit.

#### Input method composition (CJK, Korean)

Set up the input methods once:

| Platform | Where | Add |
| --- | --- | --- |
| Android (Gboard) | Settings › System › Languages & input › On-screen keyboard › Gboard › Languages › Add keyboard | Japanese (Kana *and* QWERTY), Chinese (Simplified) › Pinyin – QWERTY, Korean › 2-Bulsik. Switch with the globe key or a long press on Space. Gboard on an emulator commits without composing: use a device |
| Android (Samsung) | Settings › General management › Samsung Keyboard settings › Languages and types › Manage input languages | 日本語, 中文(简体), 한국어 (keyboard type Qwerty) |
| iOS / iPadOS | Settings › General › Keyboard › Keyboards › Add New Keyboard | Japanese › Romaji *and* Kana, Chinese, Simplified › Pinyin – QWERTY, Korean › Standard. Switch with the globe key |
| Mac Catalyst | System Settings › Keyboard › Text Input › Input Sources › Edit… › + | Japanese – Romaji, Chinese, Simplified › Pinyin – Simplified, Korean › 2-Set Korean. Switch with Ctrl + Space or the Globe key |
| Windows 11 | Settings › Time & language › Language & region › Add a language | Japanese (Microsoft IME), Chinese (Simplified, China; Microsoft Pinyin), Korean (Microsoft IME). Switch with Win + Space; Japanese and Korean toggle native input with Alt + \` / Right Alt (한/영) |

Run each case in the **Entry** page's field, then the **Editor**'s (cases 1, 4, 6 and 9 also matter there), on each platform:

1. **Japanese, romaji to kanji.** Empty field, type `nihongo`. Expected: `にほんご` underlined (the composition), the candidate bar or window at the caret, not at a screen corner or the previous field; `Text` does not change while composing on iOS / Mac (it changes on Android, as a native `EditText`: compare). Press Space (or tap 変換): `日本語` offered; pick it, press Return / tap 確定: `日本語` committed, no underline, caret after it, `Text` = `日本語`. Return committing a composition must not complete an entry (`Completed` not raised) or start a line in the editor.
2. **Segments.** Type `watashihagakuseidesu`, press Space: the text splits into segments, the active one marked thicker. Shift + ← / → (iOS: tap a segment; Android: the candidate strip's arrows) resizes / moves between segments; ← / → move *inside the composition*, not the field's caret. Commit: the whole sentence lands once, nothing doubled.
3. **Kana keyboard (flick).** Japanese Kana on iOS / Gboard 12-key: flick-type か → き, then the ゛ key: き becomes ぎ in place (the composition is replaced, not appended).
4. **Chinese pinyin.** Type `zhongwen`: the pinyin shows in the field underlined (iOS: in the field; Windows Pinyin: in its own window at the caret), the candidates `中文` …; pick by tap or the digit key: `中文` committed. Type `nihao` and Space: the first candidate commits. Type `xian`, then pick 西安 (two characters) and 先 (one): each replaces the whole pinyin.
5. **Korean syllables.** 2-set: type ㅎ ㅏ ㄴ: one syllable `한` composed (underlined or highlighted). Type ㄱ ㅡ ㄹ: `한글`. Then the reflow case: empty field, type ㅎ ㅏ ㄴ ㅏ: `하나` (the ㄴ moves to the second syllable; the field must show `하` then `하나`, never `한ㅏ`). Backspace breaks the last syllable jamo by jamo (`한` → `하` → `ㅎ` → empty), one Backspace per jamo, not one per syllable. Space commits.
6. **Leaving a composition.** Start a composition in each language (`にほ`, `zhong`, `한`), then each of: tap elsewhere in the same field; tap another drawn field; tap the native field; Tab (hardware keyboard); scroll the page; rotate the device; press the clear button. Expected: the composition commits (or, where the native field drops it, is dropped the same way), never doubled, never left underlined in an unfocused field. **Korean last syllable:** type `안녕` and immediately tap the next field: `Text` must be `안녕`, not `안녀` (the classic lost-syllable bug).
7. **In existing text.** With `abc def` in the field, put the caret between `abc` and ` def` and compose `にほん`, commit: `abcにほん def`. Select `abc` and compose: the composition replaces the selection.
8. **Limits and rules.** Set `MaxLength` to 5 and compose `nihongonobenkyou`: while composing it may show more (as native), after commit at most 5 characters stay, no crash, caret at the end. With `InputFormatters` = **No spaces, lower case**: compose Korean or Japanese with spaces between words: formatted when committed, not while composing. `IsPassword` on: the IMEs fall back to Latin input (no composition), as native.
9. **Undo.** Hardware keyboard (Mac, Windows, iPad, Android with a keyboard): commit `日本語`, Cmd / Ctrl + Z removes the whole committed text in one step; Cmd / Ctrl + Shift + Z (Ctrl + Y) brings it back.
10. **Reconversion.** Windows: select committed `日本語` and press the 変換 key (or the IME's Reconvert); macOS: select it and press Ctrl + Shift + R or the Kana key twice. iOS / Android: tap a committed word with Japanese active. Expected: candidates for it, and picking one replaces only that word.
11. **Geometry.** In the **Editor** with three wrapped lines, compose on the last line: the candidate window follows the caret to that line; scroll the editor or page while composing: the window stays at the caret (Android after the next frame).

Record failures with the platform, keyboard, field, case number and what the field showed (a screen recording helps for case 5 and 6).

#### Dictation

Turn it on once: iOS Settings › General › Keyboard › Enable Dictation; Android: Gboard's microphone key (Settings › Voice typing on); macOS System Settings › Keyboard › Dictation (shortcut: press 🎤 / Fn twice); Windows Settings › Time & language › Speech › Voice typing (Win + H).

1. **A sentence.** Empty **Editor**, start dictation, say *"Hello world comma this is a test period new line second line"*, stop. Expected: `Hello world, this is a test.` then a line break and `Second line` (punctuation and *new line* as native), caret at the end, `Text` updated. iOS shows a placeholder (a waveform or dots) at the caret while it recognizes: it must sit at the caret, not at the start of the field, and go away when the text arrives.
2. **Into an entry.** The same in the **Entry**: *new line* inserts nothing (or a space, as native), Return-free.
3. **Replace a selection.** Select a word and dictate a word: it replaces the selection.
4. **In the middle.** Put the caret between two words and dictate: the text lands at the caret with spaces as native.
5. **Typing while dictating** (iOS 16+, Gboard): start dictation, type a letter on the keyboard: dictation goes on or stops as with the native field; nothing doubled.
6. **Edit afterwards.** Undo (shake on iOS, Cmd / Ctrl + Z with a keyboard) removes the dictated phrase in one step; tap a dictated word: iOS offers alternatives (blue underline on the native field; the drawn field may not show the underline: note it).
7. **Leaving.** Dictate and tap another field before the text arrives: the text lands in the field it was dictated into, or is dropped, as native, never in the other field.

#### Password managers and autofill

Page: **Sign-in form** in the samples app (`samples/MauiSkiaUiSamples`, Controls section; a pushed page, as it must be: on Android, Shell's flyout and tab root pages sit in a `ViewPager2` that hides them from autofill, native fields included): a drawn form (user name with `AutofillHint` `Username`, password, a new-password pair with `NewPassword` on the **Create account** side) and the same form with MAUI's native `Entry` below it. **Sign in** commits the autofill context (`SkUiAutofill.Commit`) and opens a **Verify** page with a one-time code field (`OneTimeCode`, drawn and native); **Verify** cancels the autofill context (`SkUiAutofill.Cancel`: the code is never offered for saving) and opens a "Signed in" page; its **Sign out** goes back to the form. The code has a step of its own because a code field in the sign-in form is saved with it as the user name (Samsung Pass, native fields too). Use a throwaway account (`skiaui-test@example.com` with a made-up password), never a real one.

Setup:

- **iOS:** Settings › General › AutoFill & Passwords › AutoFill Passwords and Passkeys on, Passwords on. In the Passwords app, add an entry: website `example.com`, the test user name and password. The demo has no associated domain, so iOS offers saved passwords through the key button in the QuickType bar (pick from all passwords) rather than as a direct suggestion, and does not offer to save or suggest strong passwords: that needs `webcredentials:` associated domains (an app setting, not SkiaUi). To test saving and strong passwords, build with an associated domain you control, or skip those steps.
- **Android:** Settings › Passwords & accounts (or System › Languages & input › Advanced) › Autofill service: Google. Repeat the run with a second service (Bitwarden or 1Password: install it, sign in, set it as the autofill service), since services read the form differently.

Steps (drawn form first, then the native form for comparison):

1. **Offer.** Tap the drawn user name field. iOS: the QuickType bar shows a key (or the saved account); Android: an autofill dropdown under the field or inline suggestions in Gboard's strip (Android 11+), with the saved account once one is saved (before that, the service may offer nothing: do step 3 first).
2. **Fill.** Pick the account. Expected: the user name *and* the password filled (password as bullets), `Text` of both updated, the caret at the end of the focused field, the keyboard still up. iOS fills through the focused field's hidden text view: if only the focused field fills, note it (that is a gap to fix, not expected behavior). On iOS, fill also right after moving between the two fields with the keyboard up (its Next key, a tap, both ways): each gets its own value.
3. **Save.** Clear both fields, type the test user name and a new password, tap **Sign in**. Android: the service asks to save (*Save password to Google?*), with the typed user name; accept, sign out, tap the user name field: the account is offered (step 1). iOS (with an associated domain): *Save Password?* after the page changes.
4. **Update.** Sign in again with the same user name and a changed password: Android offers to update the saved password.
5. **Leaving without commit.** Turn **Commit autofill on sign in** off, type a new pair and tap **Sign in**, or go back (the back arrow) instead: Android may offer to save (the fields left the screen) depending on the service; record what the native form does in the same case.
6. **New password.** **Create account** side, tap the new-password field: Android (Google) offers a generated strong password; iOS with an associated domain offers *Use Strong Password*. Picking it fills the field (and on iOS the confirm field if one is marked `NewPassword` too).
7. **One-time code.** On the **Verify** page, focus the code field and have another phone send an SMS to the device: *Your code is 123456*. iOS: *From Messages 123456* in the QuickType bar; Android: Gboard's strip offers the code (Google autofill with SMS permission). Picking it fills the field.
8. **Sensitive data.** With TalkBack or VoiceOver on, the filled password is read as bullets; Android's autofill service never shows the password in its dropdown.
9. **Reveal (1.9).** The password fields have a reveal button. Tap it on a focused, typed password: the text shows, the keyboard stays up and stays a password keyboard (no suggestions, Android `inputType` unchanged: `adb shell dumpsys input_method`), typing continues; the service still offers and fills on the fields; with TalkBack / VoiceOver the text is read only while revealed and the button as "Show password" / "Hide password"; moving the focus away masks it again.
10. **Leak check.** Sign in and out ten times, then run the `TextFieldsEdited` scenario (`scripts/device_tests.sh -S TextFieldsEdited`): no growth.

### Accessibility and keyboard (P10)

Page: **Accessibility** in the demo flyout (`SKUI_DEMO_ROUTE=accessibility` opens it at launch). Its right column (below on phones) shows the semantics tree the platform gets, refreshed every second.

- **Screen readers:** with TalkBack (Android), VoiceOver (iOS / Mac Catalyst) and Narrator (Windows): swipe / move through the form; every control is read with its role, name, state and hint (the check box and switch by their descriptions, the decorative labels beside them skipped), headings are headings, the card is one button "Order 42, Shipped yesterday · tap for details", the Entry is read natively in its place, the Core section too. Double tap (Narrator: Enter / Space on the item) activates: the status line shows the button's `Tag`. Swipe up / down on the slider steps it by 5 %. Move past the third time slot: TalkBack scrolls the drawn list; VoiceOver: three-finger swipe up scrolls it by a page. "Read Continue" moves the screen reader to the Continue button.
- **Picker wheels:** in the component gallery's MultiColumnPicker (headers off), DatePicker and TimePicker pages, open the popup: each wheel is one element read with its name ("Hour", "Month"), its item and place ("10, 2 of 12"), as adjustable / a slider; swipe up / down (VoiceOver, TalkBack) or Narrator's range commands step it, the field follows, a date's day follows its month; the wheel's rows are not elements. TalkBack on Android 10 or older reads the item with the name (no state description there). The tree part is automated: `maestro test tests/Maestro/picker-wheels-semantics.yaml` (passes on the iOS 26.5 simulator, 2026-10-21).
- **Keyboard:** "Focus Continue" focuses it (no ring after a click); Tab / Shift+Tab walk all interactive drawn controls of both layers with the ring; Space / Enter activate; arrows step the slider; Tab past "Share order" moves to the next native control (Android, Windows); Page Down over the time slots scrolls them. Text scale: the picker grows all drawn text at once, also on other pages.
- **Keyboard into the surface:** Mac Catalyst needs System Settings › Keyboard › Keyboard navigation on (else Tab only moves between text fields, as on macOS; restart the app after switching it, UIKit reads it at launch); iPad: a hardware keyboard (Full Keyboard Access for everything). Tab from the page's buttons reaches the first drawn control; Tab past "Share order" goes on to the text-scale picker (last on the page: MAUI's Catalyst picker opens its sheet on focus and keeps Tab there). Windows: a click on a drawn button focuses it (no ring); Tab continues from it.
- **Automation ids (M3):** with "Expose automation ids (UI tests)" off, a UI-test driver (Appium, `uiautomator dump`, XCUITest, the Mac accessibility API) finds `OrderCard` (its name "Order 42, Shipped yesterday · tap for details") and, on Android, the surface as `package:id/AccessibilitySurface` with no content description (TalkBack does not read the id); with it on, also `OrderTitle` / `OrderStatus` inside the card and the decorative `GiftWrapLabel` / `ExpressLabel`, without names and not focusable. TalkBack and VoiceOver read the page the same with the switch on or off. Checked 2026-10-20 with `uiautomator dump` (Android emulator) and the Mac accessibility API (Mac Catalyst). Scripted: `maestro --device <emulator serial or simulator UDID> test tests/Maestro/accessibility-automation-ids.yaml` (the demo installed, `scripts/device_verify.sh`) checks the ids with the switch off, on and off again and taps the card by its id; passed 2026-10-20 on an Android emulator (API 36) and the iPhone 17 simulator (iOS 26.5).
- **Checked on Mac Catalyst (2026-10-03)** through the macOS accessibility API, which is what VoiceOver reads (`AXUIElementCreateApplication(pid)`: roles, descriptions, values, hints; `AXPress`, `AXIncrement`, `AXScrollDownByPage`), and with key events posted to the app (Tab, Shift+Tab, Space, Enter; the ring in a window screenshot). Not yet run: TalkBack, VoiceOver on iOS, Narrator, Android and Windows keyboards.

Android, iOS simulator, and Mac Catalyst diagnostic builds pass for the completed surface. The Windows library also compiles on macOS against the WinAppSDK references (no PRI / MRT tooling): `dotnet build MauiSkiaUi/MauiSkiaUi.csproj -f net10.0-windows10.0.19041.0 -p:TargetFrameworks=net10.0-windows10.0.19041.0 -p:EnableWindowsTargeting=true -p:AppxGeneratePriEnabled=false -p:EnableCoreMrtTooling=false -p:EnableMsixTooling=false`; running it needs a Windows host.

## How to verify device rendering / live-update behavior

This walks through actually proving the things the checklists above only *ask* for — using `MauiContentViewDemoPage`'s Editor→WebView live-update as the running example, since it is the hardest case (two native overlays plus SkUi controls in one grid). The same steps apply to any other checklist item; swap the `AutomationId`s.

### CLI path (no VS Code / DevFlow MCP)

Use [`scripts/device_verify.sh`](../../scripts/device_verify.sh) to select a simulator, emulator, physical device, or Mac Catalyst target, build/launch `MauiSkiaUiDemo` with plain `dotnet build -t:Run` (no VS Code DevFlow injection), optionally capture a screenshot, print the acceptance checklists, and stream logs:

```bash
./scripts/device_verify.sh -l                          # list targets
./scripts/device_verify.sh -p android                   # prompt / pick Android
./scripts/device_verify.sh -p ios "iPhone 16"           # iOS Simulator by name
./scripts/device_verify.sh -p maccatalyst --checklist overlay
./scripts/device_verify.sh --checklist-only --checklist composition
./scripts/device_verify.sh -p android --screenshot      # launch + save PNG under tmp/screenshots
```

Device selection mirrors `runsim.sh`-style UX (numbered list, substring match on name/serial/UDID/AVD). After launch, work through the printed checklist by hand — this path does **not** connect a DevFlow agent. Prefer it whenever VS Code DevFlow is blocked (`MSB4099`, empty agents, missing `adb reverse`, etc.); see step 6 below.

### 1. Get a connected DevFlow agent (VS Code)

1. Select a startup project/device (**.NET MAUI: Select Startup Project**, or the `{ }` status bar item) if none is selected.
2. Launch via the MAUI debug tools, not a plain terminal `dotnet run`: `dotnet_maui_debugProject`. If a session is already active, save your files and use `dotnet_maui_runHotReload` instead — do not rebuild from the terminal while debugging.
3. Confirm an agent is actually reachable — a successful launch/Hot Reload does **not** by itself prove this: call `mcp_maui_maui_list_agents`. If it returns an empty list, do **not** assume the app is broken; see "Known DevFlow agent issues" below before retrying.
4. Once at least one agent is listed, `mcp_maui_maui_wait` (blocks until the agent is ready) then `mcp_maui_maui_capabilities` to see what the connected agent supports.

### 2. Navigate to the page under test

```
mcp_maui_maui_navigate  route: "demo-SkUiMauiContentView"
```

If that fails ("route may not exist"), the app is probably still on its start page: the "New in <release>" page while the release has new or changed demos (rows `Release<Name>`, here `ReleaseSkUiMauiContentView`, listed only if the page is marked for the release), else the first gallery (rows `Open<Name>`). Navigate to the gallery first (`route: "//layouts"`), then use `mcp_maui_maui_query` with `automationId: "OpenSkUiMauiContentView"` to get a fresh element id, then `mcp_maui_maui_tap` with that id. Element ids from a previous `maui_tree`/`maui_query` call are not stable across navigations — always re-query right before tapping.

### 3. Prove the Editor and WebView actually rendered as native overlays

```
mcp_maui_maui_tree  depth: 15
```

Look for `Editor` and `WebView` (or their platform types, e.g. `UIKit.UITextView`, `Android.Webkit.WebView`) with **non-zero bounds** positioned inside the `SkUiGrid` preview area, not stacked at `(0,0)` — that would indicate `ComputeRootRelativeFrame()` positioned them incorrectly. Then:

```
mcp_maui_maui_screenshot
```

Visually confirm both overlays are visible, correctly sized, and not overlapping the surrounding `SkUiLabel`/`SkUiButton` text.

### 4. Prove the live HTML update actually works

```
mcp_maui_maui_fill   automationId or elementId of the Editor, text: "<h1 style='color:red'>Changed</h1>"
```

(If `maui_fill` isn't supported for a native `Editor` on the connected agent's platform, use `maui_focus` + `maui_key` to type instead — check `maui_capabilities` first.) Then re-run `mcp_maui_maui_screenshot` and confirm the WebView now shows the red "Changed" heading **without** tapping "Refresh preview" — this proves the `TextChanged` live-update path, not just the manual button. Then tap the "Refresh preview" `SkUiButton` (`mcp_maui_maui_query` for `automationId: "RefreshPreview"`, then `mcp_maui_maui_tap`) and confirm the WebView is unchanged (it was already up to date) — this proves the manual path doesn't regress the automatic one.

### 5. Check contrast/colors for real, not from source

Use `mcp_maui_maui_get_property` on the `SkUiLabel`s and native controls (`TextColor`, `BackgroundColor`) — never infer contrast from XAML/C# color literals, since platform-native controls can override them. Follow up with the screenshot from step 3 if a value looks off.

### 6. If no agent ever connects

Fall back to manual verification via [`scripts/device_verify.sh`](../../scripts/device_verify.sh) (preferred) or an equivalent plain `dotnet build -t:Run` / IDE Play button, then visually check the same things by hand (type in the Editor, watch the WebView, eyeball contrast). Record what you actually observed — do not report a checklist item as verified without either an agent-based check or an explicit manual one.

### Drawn elements (`dev.skiaui` extension)

DevFlow's own tree lists `SkUi*` views with parent-relative frames and Core nodes without bounds, and `ui tap` can't tap either (neither has a platform view). The demo registers the Debug-only `dev.skiaui` agent extension of the package SkiaUi.Maui.DevFlow ([MauiSkiaUi.DevFlow](../../MauiSkiaUi.DevFlow/README.md), referenced as a project). Its tools, results and errors are covered in [DevFlow.md](../DevFlow.md):

```bash
maui devflow extensions call dev.skiaui tree                                    # drawn elements: type, automationId, text, window bounds
maui devflow extensions call dev.skiaui tap '{"automationId":"AddObservation"}' # released only when a drawn tap recognizer takes it
maui devflow extensions call dev.skiaui hit '{"x":201,"y":709}'                 # deepest drawn element at a window point
```

- **Tests:** in headless tests, use `SkUiDiagnostics.GetRootBounds` / `HitTest` / `SimulateTap` directly (`SimulateTap(element, releaseOnlyIfTap: true)` / `SimulateTapAt` to assert that a tap recognizer, not a scroller, took the tap).
