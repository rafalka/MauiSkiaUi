# SkiaUi benchmarks

Measure performance **before and after a change**, for any component, in a way that an AI agent and a human run the same way. The demo app's Stress page stays a human-facing MAUI / SkUi* / Core showcase. Benchmarks live in a separate app and runner that share one scenario catalog.

## Two tiers

| Tier | Where | What it measures | Use it for |
| --- | --- | --- | --- |
| **Headless** (`benchmarks/MauiSkiaUi.Benchmarks`) | `net10.0` console app, any dev machine or CI | `generate` (build tree), `measure`, `arrange`, `record` (UI-thread picture recording of the first frame), `composite` (render-thread compositing into an offscreen raster), `update`, `updatePictures` (pictures the update's frame re-records), `allocKB` (managed bytes) | Fast inner loop (≈ 10 s), layout / text / recording regressions, allocations |
| **Device** (`benchmarks/MauiSkiaUiBench`) | Release MAUI app on Android / iOS / Mac Catalyst | `generate`, `add` (attach to the page: handler creation), `firstFrame` (attach → first composited frame: layout, recording and compositing on the real surface), `update` (change → next composited frame), `motionFps` / `motionAvgRenderMs` / `motionMaxRenderMs` (render-thread frames while animating), `motionUiFps` / `motionAvgUiMs` / `motionMaxUiMs` (UI-thread animation frames: clock tick, recording and commit), `allocKB` (what every thread allocated during the motion), `heapKB` (the managed heap after the motion and a full collection, with the scenario still shown) | Authoritative numbers: JIT/AOT, GPU surfaces, vsync pacing, real text stacks |

All values are **milliseconds** (except `motionFps`, `motionUiFps`, `updatePictures`, `allocKB` and `heapKB`). Reports show the **median** of the measured iterations; each scenario first runs `--warmup` iterations that are discarded.

On iOS and Mac Catalyst the app forces UIKit layout (`LayoutIfNeeded`) right after attaching or updating. Since iOS 18, UIKit lays out in an update cycle aligned to the display refresh. Without forcing it, `firstFrame` would include a 0–16 ms wait that depends only on where the benchmark's continuation falls in that cycle. Native views pay that wait too. The update and motion phases start after a 100 ms idle gap: a change right after a frame waits for the next vsync, which is correct pacing but not what `update` should measure.

The device app is always built **Release**: no DevFlow and no profiler. Debug numbers exaggerate managed-code cost several times and must not be compared with Release numbers. Headless numbers miss GPU, AOT and platform text costs. Treat them as a signal, and confirm important changes on a device.

## Running

```bash
# Headless, all scenarios, working tree only
scripts/bench.sh

# Uncommitted changes vs the last commit (the everyday "did I make it slower?" check)
scripts/bench.sh --baseline HEAD

# The same, with no garbage collection inside an iteration (a phase that jumped: code or collection timing?)
scripts/bench.sh --baseline HEAD --quiet-gc

# Device: a branch vs master on a connected Android phone, selected scenarios, 8 runs
scripts/bench.sh -t android -s 2299011508047ece --baseline master -S core-labels,skui-labels -n 8

# iOS simulator (UDID from `xcrun simctl list devices`); a physical iPhone UDID uses devicectl (iOS 17+), or mlaunch
# from the iOS workload for a 40-hex-digit UDID (iPhone X and older, iOS 16 at most)
scripts/bench.sh -t ios -s A7AC4C38-0DC8-471D-831B-7B3C9452BB76

# An iPhone on iOS 16 when the selected Xcode no longer has its developer image: launch through an Xcode that does
SKUI_MLAUNCH_SDKROOT=/Applications/Xcode-26.6.0.app/Contents/Developer scripts/bench.sh -t ios -s <40-hex-digit-udid>

# With the platform's look current, as an app built with DefaultSkUiLook.ForCurrentPlatform() (any SkUiLook type name)
scripts/bench.sh -t ios -s bd3d146c5a1990681dc15b4df632a85236005695 --look IosSkUiLook -S skui-stress-buttons,spinners

# Mac Catalyst
scripts/bench.sh -t maccatalyst

# Scenario list
scripts/bench.sh --list
```

`--baseline REF` checks REF out into a git worktree (`artifacts/bench/worktrees/<sha>`) and copies the working tree's `benchmarks/` folder over it. Both sides then run **identical scenarios** against their own library. The script builds both sides and runs baseline, then current. `-r N` alternates them N times and pools the samples, which reduces order and thermal bias on phones. It then prints a comparison:

```
baseline → current (android, threshold 5%)
scenario               metric              baseline   current     Δ %  verdict
core-labels            firstFrame              73.1      78.6    +7.5  ~
core-labels-update     update                  67.4      50.8   -24.6  faster
```

- A verdict is **faster** or **slower** only when all three conditions hold:
  - the medians differ by at least `--threshold` percent (default 5);
  - for timings, they also differ by at least 0.25 ms;
  - the interquartile ranges do not overlap.
- Anything else is `~` (within noise).
- **Garbage collections move between phases.** Each headless iteration starts after a full collection, but a scenario of
  1,000 controls allocates megabytes, so gen0 collections happen inside it, and each one promotes the live tree (a few ms).
  A change that allocates a little more or less moves a collection into another phase: one phase looks much slower
  (`record` +70 %) and another faster, with no code path changed. When a single phase jumps like that, compare again
  with `--quiet-gc` (a gen0 budget large enough that no collection lands inside an iteration): it compares code paths
  only. Allocations are still reported (`allocKB`); judge them on their own.
- The script exits 0 either way. Read the table, or run `scripts/bench_compare.py A.json B.json --json` for machine output, or `--markdown` for PR descriptions.

Output goes to `artifacts/bench/<timestamp>/` (git-ignored):

| File | Contents |
| --- | --- |
| `current.json`, `baseline.json` | All samples plus metadata; re-compare any two files later with `scripts/bench_compare.py` |
| `compare.txt` or `summary.txt` | The comparison table, or the medians when there is no baseline |
| `*.log` | Raw device output and build logs |

### Without the script

- **Headless:**
  ```
  dotnet run -c Release --project benchmarks/MauiSkiaUi.Benchmarks -- --runs 6 --scenarios core-labels --json out.json
  ```
  The script also sets `DOTNET_TieredCompilation=0`, so early iterations are not penalized by tiered JIT. With `SKUIBENCH_RETAINED=1` the runner also prints the managed heap each tree keeps after its first frame and after its update (`SKUIRETAINED` lines). It collects fully between phases, so its timings are not comparable, and it is exact only for scenarios that keep nothing of the previous iteration's tree (the `skel-*` ones).
- **Human on a device:** deploy `benchmarks/MauiSkiaUiBench` in Release from the IDE. Type scenario names, or leave the box empty for all, then press **Run**. The median table appears on screen.
- **Android launch extras:**
  ```
  adb shell am start -n com.rkdevel.skiauibench/skiauibench.MainActivity --ez autorun true --es scenarios core-labels,spinners --ei runs 6 --ei warmup 1 --es label mine
  ```
  Results are written to logcat.
- **Apple launch arguments:** `--autorun --exit --runs 6 --scenarios core-labels`, for example via `xcrun simctl launch --console`.

Both runners print one `SKUIBENCH {json}` line per sample, `SKUIBENCH_TABLE` lines, and `SKUIBENCH_DONE`. Problems are printed as `SKUIBENCH_WARN` or `SKUIBENCH_ERROR`; the device app warns when the previous iteration's root is still alive after it was removed and the heap collected (a leak that would make `heapKB` climb from iteration to iteration). `bench_compare.py collect` turns any such log into a results file.

## Scenarios

The catalog lives in [benchmarks/Scenarios/Scenarios.cs](../../benchmarks/Scenarios/Scenarios.cs), and both tiers link it. Scenarios marked `[device]` only run in the app: they need a real surface, motion or a native control.

| Scenario | Covers |
| --- | --- |
| `core-labels`, `skui-labels` | 1,000 plain labels in a 2-column grid (Core vs SkUi* layer) |
| `core-buttons`, `skui-buttons` | 1,000 buttons (the Stress page workload) |
| `skui-stress-buttons`, `core-stress-buttons` | The same buttons as the Stress page builds them: text color, fill, border and a command (click handler) each |
| `mixed-script-labels` | Arabic / Hebrew / Devanagari / emoji / CJK: HarfBuzz shaping, bidi, font fallback |
| `core-labels-simple` | Numeric labels with `TextRendering = Simple` (no shaping; `Auto` shapes plain Latin as one run since 1.4) |
| `core-labels-update`, `skui-labels-update` | Steady state: change every label's text (re-layout + re-record) |
| `core-labels-fit`, `skui-labels-fit` | Labels with `ShrinkToFit` and `AllowsTightening` whose texts fit, shrink a little, shrink a lot and do not fit at the minimum; update = new texts, fitted again. Libraries without the options draw them truncated, so a comparison with one is the cost of fitting (the options are set by reflection, which adds to `generate`) |
| `core-labels-fit-idle` | The same options on texts that fit: the cost of having them on |
| `core-labels-grow` | Numbers with `GrowToFill` (up to 3×) filling their cells; update = new numbers |
| `skui-icons-svg`, `-png`, `-font`, `core-icons-svg`, `-png`, `-font` | 1,000 of eight 24 dp icons, about 50 per screen, as an SVG, a PNG of the screen's pixels, or a font glyph; update = a new color on all (a theme change's work on the UI thread); motion = animated scroll |
| `icon-load-svg`, `-png`, `-font` | 200 icons loaded uncached off the UI thread. Run each alone: after a large tree, memory pressure changes the numbers |
| `icon-first-svg`, `-png`, `-font` | The first icon of the process: run alone, in a new process, with `-n 1 -w 0` |
| `skui-images`, `core-images` | 1,000 images (eight 512 px photos written as PNG files to the temp folder, `AspectFill`) in a two-column grid of each layer; update = the next photo in each. The first iteration decodes into the memory cache, later ones are cache hits. `-viewsized`: with `DownsampleToViewSize` (set by name; a no-op on older libraries), whose cache hits happen at the arrange |
| `markdown-document` | A 100 KB document in a scroll view (`SkUiMarkdownView`, building in place so a frame has its content): parse, build, measure, record; motion = an animated scroll across it. On a baseline without the package: an empty scroll view |
| `markdown-append` | The same document; update = a few words appended to the last paragraph, as a stream does. On a baseline without the package, an update replaces the empty content, so its number means nothing |
| `core-chart-10k` | A `SkUiCoreChart` with three lines of 10,000 points; update = new values for one line; motion = scrolled a little with the whole chart in view, so every frame draws it. On a baseline without the package: an empty host |
| `skui-sparklines` | 200 rows of a `SkUiLabel` and a `SkUiSparkline` with 30 points; update = new values in every row (re-record, no layout); motion = scrolled to the end. On a baseline without the package: empty boxes |
| `skui-datagrid-20`, `skui-datagrid-40` | A `SkUiDataGrid` over 10,000 rows and 20 or 40 columns, two of them frozen, a formatted text in every cell; update = scrolled a screen down, so every row on it shows another item. Both cost the same, as only the columns near the viewport have cells. On a baseline without the package: an empty view |
| `skui-datagrid-fling`, `skui-datagrid-fling-sideways` `[device]` | The same grid with 20 columns flicked down, or with 40 flicked two times to the far columns and two times back, at the fastest speed a finger gives, every 0.5 s for 3 s |
| `skui-avatars` | 1,000 `SkUiAvatarView` with initials colored by name; update = new names (re-record, no layout). Libraries without the control build a round `SkUiBorder` around an `SkUiLabel`, so a baseline from before C8 compares one drawn node against the composition |
| `skui-steppers` | 1,000 `SkUiStepper` in a two-column grid; update = toggle `IsEnabled` (every stepper re-records its look-drawn chrome) |
| `shimmer-page` | 60 placeholder rows of Core bones (180 bones) in one `SkUiCoreShimmer`, wave effect; update = the bones resized (re-layout and re-record of the bones, the effect kept); device motion = the wave (frame stats). Without the shimmer (a baseline from before C9) the same bones stand still, so the comparison is the shimmer's own cost: about +0.4 ms to composite a frame on headless raster (the group layer, the tint and the band), nothing recorded per frame |
| `shimmer-rows` | The same rows, a `SkUiShimmer` per row (a layer and a bindable view per row); compare with `shimmer-page` for one host against a shimmer per row. Galaxy S9 (2026-10-14, Release): both at 60 fps while the wave runs; render thread per frame 2.4 ms average / 7.2 ms worst for one host, 5.7 / 9.6 ms for a shimmer per row (the bones standing still: 1.9 / 2.1 ms); building 1.6 ms against 12.4 ms. Unchanged after the shimmer moved to drawables (2.5 / 7.4 ms, 5.5 / 9.8 ms) |
| `shimmer-bones` | 60 white bordered cards (chrome that must not shimmer) with five Core bones each in one `SkUiCoreShimmer` with `Mode = Bones`: the bones draw themselves with no layer; update = the bones resized; device motion = the wave (frame stats). Without bones (a baseline from before them) the same cards are boxes under a silhouette shimmer (one layer, the cards tinted too), so the comparison is bones against one layer. Headless raster: compositing 0.3 against 0.6 ms. Galaxy S9 (2026-10-14, Release, two rounds): both at 60 fps, render thread 2.6 ms average for both, 8.8 / 7.4 ms worst (within noise). A first version that clipped the band to each bone cost 2.9 ms; drawing each crossed bone as one rounded rectangle with the bone color and the band in one shader brought it to the layer's cost. Building: 3.8 against 2.6 ms, mostly the scenario creating the bones by reflection (it compiles against libraries without them) |
| `shimmer-content` | 60 white bordered cards (an avatar circle, a bold name, a two-line message, a value) as their own skeleton in one `SkUiCoreShimmer` without a skeleton of its own, `Mode = Bones` (C9b): the labels draw a bar per line and the circle its shape, the cards as they are; update = new message texts (new bars; nothing recorded for the labels); device motion = the wave (frame stats). Before C9b the same cards draw themselves, so a baseline compares entering the skeleton with drawing the content: headless raster, recording 0.9 against 0.7 ms (each control's bones made once), allocations +250 KB (the bones and their drawables), compositing the same |
| `skel-content-*`, `skel-static-*` (`skel-skui-*` on the SkUi\* layer) | The same 60 feed cards loading, with the skeleton made from the content (C9b) or by hand from bones laid out the same way (the real content is built too, as a page does). `-loaded`: the data arriving times the switch (texts set, `IsLoading = false`, the effect standing still so the update's own frame is timed); `-wave`: the wave while loading (device frame stats; `-silhouette` in a silhouette). Galaxy S9 (2026-10-14, Release): building 3.0 against 6.0 ms (Core), 44 against 111 ms (SkUi\*, a second tree of bindable views); the switch 64 against 74 ms (Core, within noise), 77 against 135 ms (SkUi\*: the content is laid out already); first frame within noise; 60 fps and 1.4–2.9 ms per frame for both. Managed heap (headless, `SKUIBENCH_RETAINED=1`): 2.2 against 3.8 MB while loading, 1.6 against 3.3 MB after (Core); 8.7 against 17.4, 7.5 against 16.6 MB (SkUi\*): a hand-made skeleton stays with the shimmer after loading |
| `skel-tax-on`, `skel-tax-off` (`skel-tax-skui-*`) | What a content skeleton costs views outside it: 1,000 labels eight layouts deep change their texts beside a one-card content skeleton loading (`on`) or loaded (`off`). The first C9b version had every node walk up to its root per recording while any shimmer showed its content: headless recording +26–28 % (`on` 2.0 against `off` 1.6 ms Core, 3.2 against 2.4 ms SkUi\*); on a Galaxy S9 within run-to-run noise (+2 to +16 ms of a 90 ms first frame over three runs). With each node's place in a skeleton set from the top, `on` and `off` are the same (headless recording 1.6 / 1.6 ms Core, 2.5 / 2.5 ms SkUi\*); Galaxy S9 (2026-10-14, Release, three rounds against the walk): every phase within noise, building included |
| `scroll-fling` `[device]` | Render-thread `AnimateScrollTo` through 400 buttons |
| `hosted-scroll-drawn` / `-auto` / `-live` | Device only: 80 buttons in a scroll view with 20 slots, filled with drawn boxes (the reference) or `SkUiMauiContentView`s hosting a native `Entry` in `ScrollMode` Auto (snapshots while scrolling on Android and Windows) or Live (placed every frame); motion = `AnimateScrollTo` to the end. Compare `allocKB` and the motion stats with the drawn reference for what the overlays cost |
| `text-shadow-scroll` / `-none` | Device only: the Effects stress page's text-shadow row, 400 cards (avatar, title, subtitle) with a shadow on each title (black, offset 1, 2, radius 3, 35 %) or none (the reference), scrolled at the page's speed (the list in 6 s), sampled for 4 s. GPU surfaces draw text shadows from the glyphs (1.14 B2); compare the motion stats with the reference |
| `carousels`, `core-carousels` | 1.17: 12 carousels of 30 cards in a scroll view (filling with peek insets and spacing, several in view, looping with cover flow), the drawn and the Core one; update = each to its next card, not animated. `core-carousels` builds through reflection, so a baseline without the Core carousel compiles (it builds an empty host there) |
| `skui-segmented`, `core-segmented` | 1.17: 200 segmented controls of four segments in a scroll view, on either layer; update = each control's next segment selected (one picture per control). A library before 1.17 draws an empty page. 25 November 2026, headless: build 2.8 / measure 1.8 / record 0.9 / update 1.9 ms, 4.4 MB (Core: 1.0 / 1.6 / 0.6 / 1.4 ms, 1.9 MB) |
| `core-carousel-swipe`, `skui-tabview-swipe`, `core-tabview-swipe` `[device]` | 1.17: the `carousel-swipe` motion on the Core carousel, and a tab view over five panes of lists scrolled to the next tab every 400 ms (device frame stats). Headless, `CoreCarouselViewTests`, `TabViewTests` and `CoreTabViewTests` check that a swipe frame records nothing and allocates nothing (the Core carousel) or nothing beyond a plain snapping scroll view (the tab views). On the phones: [below](#117-on-the-galaxy-s9-and-the-iphone-8-25-november-2026) |
| `collection-fling`, `virtual-stack-fling`, `carousel-swipe`, `swipe-rows`, `refresh-spinning`, `shimmer-list-scroll` | Device only, 3 s motions (1.14 B4): a collection view over 10,000 cards flung at the fastest velocity; a virtual stack layout over 10,000 cards scrolled; a carousel of 30 cards moved one card every 400 ms; 20 swipe rows opened and closed in turn every 200 ms; a refresh view refreshing over 40 cards; 120 shimmering rows scrolled. Results: [Performance.md](../Performance.md#list-controls-on-devices) |
| `virtual-horizontal-fling`, `core-virtual-stack-fling` | Device only, 3 s motions (1.20 L5): a horizontal virtual stack over 10,000 cards (measured widths) scrolled towards its end; an `SkUiCoreVirtualStackLayout` over 10,000 Core cards (factory, recycled) in an `SkUiCoreScrollView` scrolled towards its end. The Core one is built by name, so a baseline without the type draws an empty page. Results: [Performance.md](../Performance.md#virtual-stack-on-the-shared-engine-120-l5) |
| `virtual-fling` | `SkUiVirtualScrollView` over 10,000 buttons of three heights (recycled template views): the first frame realizes only the rows near the viewport; on a device, render-thread `AnimateScrollTo` towards the end while rows are realized, measured and anchored |
| `skui-scroll-effects`, `core-scroll-effects`, their `-none` references, `skui-scroll-reveal` | (1.16) A 1,000-row list (collection view; Core: a Core scroll view of labels) under a 200 DIP header collapsing to 56 by scroll effects, or the same page without them; sticky header, footer and floating button hidden by one reveal. Update = a scroll step of 150 DIPs; motion (devices) = an animated scroll. Effects are made by reflection, so older baselines run the page without them |
| `spinners` `[device]` | 120 activity indicators (render-thread content spin) |
| `toggle-transitions` `[device]` | 48 switches + 48 check boxes re-toggled every 120 ms: state-change transitions always running (UI clock, one re-record per control per frame) |
| `toggle-transitions-busy` `[device]` | The same while the UI thread is blocked 25 ms every 100 ms (where UI-thread transitions lose frames) |
| `native-labels` `[device]` | Reference: 1,000 native MAUI labels. `add` includes native handler creation; `firstFrame` is approximated (layout + dispatcher turns) |

### Adding a scenario

1. Subclass `BenchScenario` in `benchmarks/Scenarios/`:
   - `Build()` returns a **new** tree on every call.
   - Optional `Update` is timed until the next frame.
   - Optional `Motion` starts an animation and returns an `IDisposable` to stop it. Its duration should exceed `MotionDuration`, so the whole sampling window is in motion.
   - Set `DeviceOnly` when a headless run makes no sense.
2. Add it to `Scenarios.All` with a stable kebab-case `Name`. Renaming a scenario breaks comparisons with older result files.
3. **Baseline compatibility:** baselines compile the current `benchmarks/` folder against an older library, so scenarios must use long-stable public API.
   - Reach newer members through reflection: `TrySet(target, "Property", value)` for properties, or `GetMethod(...)` with a fallback (see `ScrollFling`).
   - A baseline that predates a member then measures the fallback.

The headless runner reaches the internal frame pipeline (`SkUiFrameRenderer`) by reflection. The device app reads `SkUiView.GetRenderStatistics()` / `ResetRenderStatistics()` the same way. Against libraries without these members, `record` / `composite` are reported empty, `firstFrame` / `update` are approximated, and motion is not measured; the app prints a `SKUIBENCH_WARN`. Comparisons against commits before the benchmarks were added (`71662f4` and earlier) are therefore only valid for `generate`, `add`, `measure` and `arrange`.

## Render statistics API

`SkUiView.GetRenderStatistics()` returns `SkUiRenderStatistics(Frames, AverageMilliseconds, MaxMilliseconds)` for a standalone surface's render thread: frames since the last `ResetRenderStatistics()`, and their cost. `UiFrames`, `UiAverageMilliseconds` and `UiMaxMilliseconds` add the UI-thread animation frames (UI-clock animations such as state-change transitions): each tick of the clock plus the recording and commit it causes.
- A frame is counted after it was flushed and submitted or presented. Its cost therefore includes GPU command submission and first-use shader compilation.
- The cost excludes GPU execution time and display latency.
- Only frames with committed content count. It is public so apps can use it for diagnostics too; it returns `default` while the view has no platform surface.

## Recorded comparisons

### 1.14 wave 1 (17 November 2026)

[ImplementationPlan-1.14.md](../archive/ImplementationPlan-1.14.md) A1, A2, A5, A6 against `v1.13.0`: headless, all scenarios, `-r 2`, macOS (Apple silicon), net10. 9 faster, 3 slower, 442 within noise.

| Scenario | Metric | 1.13.0 | Wave 1 | Δ % | Note |
| --- | --- | ---: | ---: | ---: | --- |
| core-images | allocKB | 5463.7 | 5041.9 | -7.7 | A6: a cached load allocates no task and no load context |
| core-images-viewsized | allocKB | 5808.9 | 5387.1 | -7.3 | A6 |
| core-icons-svg / -png / -font | allocKB | 5587.6 / 6456.5 / 5502.1 | 5165.8 / 6034.7 / 5080.3 | -7.5 / -6.5 / -7.7 | A6 |
| skui-images, skui-icons-* | allocKB | | | -1.7 to -2.0 | A6: the same 420 KB per 1,000 images |
| skui-images-viewsized | update | 15.1 | 11.4 | -24.2 | |
| core-icons-png | update | 4.5 | 2.5 | -45.0 | |
| skui-icons-png | arrange / record | 6.5 / 1.4 | 1.9 / 5.8 | -70.4 / +327.5 | a collection moved between phases: within noise with `--quiet-gc` |
| skui-avatars | record / update | 7.7 / 13.0 | 8.7 / 14.7 | +11.9 / +13.0 | allocations unchanged; within noise with `--quiet-gc` (`-n 10 -r 3`) |

The label and button scenarios allocate the same: their allocations are the tree and the text, not the paths wave 1 changed. Per step: A1 + A2 left the button and label scenarios within noise or faster (`-n 10 -r 3`); A2's gain is per pointer event (a drag allocated 80 bytes per move, now none: `GestureAllocationTests`), which no headless scenario drives. A5's vectorized pre-check made no difference against the single coverage lookup and was dropped. A6 with `--quiet-gc` on skui-images: `update` -11.5 %, `arrange` -9.7 %.

### 1.14 waves 1 and 2 (17 November 2026)

[ImplementationPlan-1.14.md](../archive/ImplementationPlan-1.14.md) A1 to A7 against `v1.13.0`: headless, all scenarios, `-r 2`, macOS (Apple silicon), net10. 15 faster, 6 slower, 441 within noise.

| Scenario | Metric | 1.13.0 | 1.14 | Δ % | Note |
| --- | --- | ---: | ---: | ---: | --- |
| core-images / -viewsized | allocKB | 5463.7 / 5808.9 | 4955.8 / 5301.0 | -9.3 / -8.7 | A6 cached loads, A3 batches, A4 paints |
| core-icons-svg / -png / -font | allocKB | 5587.6 / 6456.5 / 5502.1 | 5079.7 / 5886.1 / 4994.2 | -9.1 / -8.8 / -9.2 | as above |
| skui-images, skui-icons-* | allocKB | | | -2.1 to -2.5 | |
| shimmer-*, skel-* | allocKB | | | -0.6 to -4.6 | A3 (idle and props-only frames) |
| core-labels-update, core-entries-update, core-labels-fit, core-labels-grow | allocKB | | | -0.7 to -1.8 | about 86 KB each: A3 |
| skui-steppers | allocKB | 12213.3 | 11955.4 | -2.1 | A4 |
| icon-load-*, icon-first-* | allocKB | 29.2 | 29.5 | +0.9 | once per process: the per-thread paint stack and a pooled batch are created on first use |
| core-entries / core-entries-update | measure | 4.3 / 4.2 | 3.5 / 3.6 | -18.3 / -15.8 | |
| skui-stress-buttons | generate / measure / record | 12.1 / 3.3 / 3.8 | 11.4 / 3.0 / 3.5 | -5.7 / -9.9 / -7.0 | |
| core-icons-png | update | 4.9 | 2.7 | -45.9 | |
| skui-images-viewsized | update | 15.9 | 13.8 | -12.8 | |
| skui-avatars | generate / arrange / record / update | 11.4 / 2.2 / 8.2 / 14.3 | 12.6 / 2.5 / 8.8 / 16.1 | +10.4 / +16.7 / +7.2 / +13.1 | within noise with `--quiet-gc` (`-n 10 -r 3`); `generate` and `arrange` are not touched by either wave |
| skui-icons-png | arrange / record | 7.7 / 1.6 | 2.2 / 6.5 | -71.6 / +316.3 | a collection moved between phases: within noise with `--quiet-gc` |
| skel-skui-static-loaded | update | 8.3 | 8.8 | +5.4 | within noise with `--quiet-gc` (-4.6) |

What headless scenarios do not show: per-event and per-frame gains measured by the allocation tests, a drag (80 bytes per move → 0, `GestureAllocationTests`), idle and props-only frames (408 and 14,720 bytes → 0, `RenderAllocationTests`) and chrome draws (88 bytes per call → 0, `PaintAllocationTests`). Device numbers are on the verification backlog (A7 step 4, B4).

### 1.14 overlay bookkeeping on Android (17 November 2026)

[ImplementationPlan-1.14.md](../archive/ImplementationPlan-1.14.md) B3, on the Galaxy S9 (Android 10, net10 Release, `-n 6`). On devices `allocKB` is what every thread allocated during the 1.5 s motion window (about 91 frames).

| Scenario | fps | avg / max render ms | allocKB before | allocKB after |
| --- | ---: | ---: | ---: | ---: |
| hosted-scroll-drawn (reference) | 60.9 | 3.0 / 7.2 | 247.7 | 249.1 |
| hosted-scroll-auto (default: snapshots) | 58.8 | 3.4 / 9.4 | 266.2 | 267.1 |
| hosted-scroll-live | 61.4 | 2.8 / 7.6 | 874.3 | 249.8 |

The cost was in Live placement only: 6.9 KB per frame more than the drawn reference, about 340 bytes per overlay per frame, from the Android `Rect` objects each placement created (four, each with a managed peer); the default mode costs 0.2 KB per frame and no frame time. Fixed: placement keeps whole-pixel rectangles as plain integers, skips the measure and layout of an overlay whose placement did not change, and the container's layout pass no longer searches its overlays for each clip view. Frame rate and render time were not affected either way. Seen on the way: the drawn reference itself allocates about 2.7 KB per frame on the device (a render-thread scroll motion with its reports to the UI thread), which no headless scenario shows; left for a later look.

### 1.14 text-shadow spike (18 November 2026)

[ImplementationPlan-1.14.md](../archive/ImplementationPlan-1.14.md) B2 step 1. `text-shadow-scroll-*`: the Effects stress page's text-shadow row (400 cards, a shadow on each bold title: black, offset 1, 2, radius 3, 35 %), scrolled at the page's speed (the list in 6 s, about 67 cards per second), sampled for 4 s. A temporary switch in the library picked the path: `cpu` today's CPU raster per card (3 per frame at most), `gpu` the same raster on a GPU surface of the frame's context, `gpu16` that with 16 per frame, `glyph` the title's glyphs drawn again in its recording, blurred by a mask filter, in the shadow's color and at its offset (the label unclipped, so the halo is not cut at its frame). `-n 6`; the S9 on net10 Release (Android 10), the iPhone 8 on net11 Release (iOS 16, launched through Xcode 26.6's `mlaunch`; SDK 10 has no workloads on this machine).

| Variant | S9 fps | S9 avg / max render ms | S9 allocKB | iPhone 8 fps | iPhone 8 avg / max render ms | iPhone 8 allocKB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| none (no shadow) | 59.9 | 4.1 / 13.5 | 637 | 59.5 | 4.1 / 29.5 | 774 |
| cpu (today) | 39.1 | 16.6 / 31.2 | 956 | 60.0 | 7.2 / 13.3 | 1,378 |
| gpu | 56.7 | 7.7 / 29.6 | 1,203 | 60.0 | 6.0 / 9.5 | 1,378 |
| gpu16 | 57.1 | 7.8 / 29.7 | 1,234 | 60.0 | 6.1 / 10.5 (3 samples, then the app stopped) | 1,378 |
| glyph | 59.6 | 5.1 / 18.0 | 635 | 60.2 | 4.3 / 5.8 | 779 |

Both paths pass the plan's 55 fps bar on the S9. The glyph path costs about 1 ms per frame over no shadow on the S9 and nothing measurable on the iPhone, and allocates nothing more (Skia caches the blurred glyph masks); a GPU raster still pays a blur and an offscreen surface per card as it scrolls in, with 30 ms spikes, and allocates more. Headless, the glyph shadow matches the content raster within 4 of 255 levels at radius 3 (3×) and radius 8 (1× and 3×), and within 10 at radius 3 on a 1× surface (macOS; 25 on Linux, where FreeType hints the glyphs the raster blurs); drawing the halos with `Plus` in a layer (summing overlaps, as one blur of all glyphs does) changed nothing measurable, so plain drawing is enough. Chosen: the glyph path, for labels whose content is plain text; the rest keeps the content raster.

### 1.14 runtime-async trial (17 November 2026)

[ImplementationPlan-1.14.md](../archive/ImplementationPlan-1.14.md) A7 step 3: `<Features>runtime-async=on</Features>` on the headless `net11.0` target against the same commit without it (`--net 11`, `-n 10 -r 3`; the flag took effect: async methods carry `MethodImplAttributes.Async` and no state machine). The net11 suite passed with it.

| Measure | Without | With | Δ |
| --- | ---: | ---: | ---: |
| `MauiSkiaUi.dll`, net11.0 Release | 2,493,952 B | 2,462,208 B | -1.3 % |
| allocKB: core-images, skui-images, core-icons-png, skui-icons-png, icon-load-png, icon-first-png | | | ±0.0 % each |
| timings, the same scenarios | | | all 44 rows within noise |

Not kept ([D9](ImplementationPlan-PerformanceAndControls.md#decisions): allocations must drop). After A6 a cached image load runs no async method, and the scenarios' loads are cache hits after their first iteration, so runtime async has nothing to save here. Worth a second look when the phones run .NET 11 (CoreCLR on Android and iOS), with a scenario whose loads actually wait (downloads, first decodes).

### 1.15 calendar scenarios (19 November 2026)

[ImplementationPlan-1.15.md](../archive/ImplementationPlan-1.15.md) A2: `scripts/bench.sh --baseline v1.14.0 -n 10 -S skui-calendars,core-calendars` (headless, a year of month calendars with a day style marking every day; update = each to its next month). Every phase within noise of 1.14.0; first-frame allocations 3 to 4 % lower (443 KB SkUi, 341 KB Core). Twelve calendars record in about 0.5 ms and re-record in 0.7 ms, so a calendar's first frame is cheap; what mattered was the swipe frame, which allocated 0.8 to 127 KB per frame and now allocates nothing in the calendar's drawing (`CalendarAllocationTests`; 104 bytes per frame through the pipeline, the re-recorded picture). The device scenario `calendar-slide` (a page slide every 400 ms with markers on every day) is for step A1.

### 1.15 calendar slide on devices (19 November 2026)

[ImplementationPlan-1.15.md](../archive/ImplementationPlan-1.15.md) A1: `calendar-slide` and `carousel-swipe` against v1.14.0, `-n 6`, the S9 on net10, the iPhone 8 on net11 (`mlaunch`). The first S9 run, before the slot fix, showed the slide at 36 fps (UI thread 11.2 / 31.1 ms) and a probe in the bench's copy of the library put 88 KB of each draw's 89 KB in the markers; the fixed runs and their table are in [Performance.md](../Performance.md#calendar-on-devices). A run with the S9's lock screen up measures nothing (every frame wait times out): unlock it, and keep it awake through the builds.

### 1.16 scroll-linked effects (23 November 2026)

[ImplementationPlan-1.16.md](../archive/ImplementationPlan-1.16.md): `skui-scroll-effects` and `core-scroll-effects` (a 1,000-row list under a 200 DIP header collapsing to 56: clip, parallax, title, fading caption) against their `-none` references (the same page without effects), and `skui-scroll-reveal` (sticky header, sticky footer and floating button hidden by one triggered reveal). Update = a scroll step of 150 DIPs; motion (devices) = an animated scroll. `scripts/bench.sh -n 10 --quiet-gc`, headless, macOS (Apple silicon), net10:

| Scenario | update (ms) | updatePictures | composite (ms) | generate (ms) | allocKB |
| --- | --- | --- | --- | --- | --- |
| `skui-scroll-effects` | 0.3 | 8 | 0.1 | 0.6 | 1,164 |
| `skui-scroll-effects-none` | 0.4 | 8 | 0.1 | 0.1 | 1,124 |
| `core-scroll-effects` | 0.4 | 0 | 0.3 | 1.7 | 3,180 |
| `core-scroll-effects-none` | 0.5 | 0 | 0.3 | 1.2 | 3,142 |
| `skui-scroll-reveal` | 0.5 | 8 | 0.1 | 0.8 | 1,272 |

A scroll step costs the same with effects as without, and records nothing for them (the 8 pictures are the rows it realizes). `generate` includes making the effects by reflection (so a baseline without them builds); the effects, links and reflection add about 40 KB per page. Against `v1.15.1` (`--baseline v1.15.1 -n 6 --quiet-gc`, the five scenarios plus `virtual-fling` and `collection-snap-fling`) only `generate` of the pages with effects is slower (the baseline has none to make); every other phase is within noise. The render time per frame during a fling (the plan's 5 % target) is a device measurement, on the verification backlog until the S9 and iPhone 8 run.

### 1.16 on the Galaxy S9 and the iPhone 8 (23 November 2026)

[ImplementationPlan-1.16.md](../archive/ImplementationPlan-1.16.md): the cost of the branch when no scroll effect is used, and the lag of the event-based alternative. Galaxy S9 (Android 10), net10, Release; iPhone 8 (iOS 16.7), net11, Release, launched through `mlaunch` with Xcode 26.6's device support (`SKUI_MLAUNCH_SDKROOT=/Applications/Xcode-26.6.0.app/Contents/Developer`: Xcode 27 no longer launches on iOS 16).

**No effects, against `v1.15.1`** (`scripts/bench.sh -t android --baseline v1.15.1 -n 6`): `scroll-fling`, `collection-fling`, `virtual-stack-fling`, `virtual-fling`, `carousel-swipe`, `swipe-rows`, `shimmer-list-scroll`, `skui-labels`, `core-labels`, `skui-buttons` and the `-none` scroll effect page: motion frame rates, render times and first frames within noise. The first run showed `heapKB` 5 MB higher in every motion scenario: a single step of exactly 5,000 KB at one iteration, then flat. A second run (`-r 2`, alternating, `scroll-fling`, `collection-fling`, `carousel-swipe`, `skui-scroll-effects-none`) showed the same step in the baseline too: the Android runtime growing its heap by a block, not memory the branch keeps. With it on both sides, the heap is within noise (+0.2 to +1.2 %); 0 of 39 metrics slower. In `skui-scroll-effects`, the page with effects, against the same page on 1.15.1 (which has none): frame rate and render time within noise, 10 % more allocation (the effects and their links).

**iPhone 8, the same scenarios against `v1.15.1`:** 105 of 110 metrics within noise. The five others: `generate` of the three pages with effects (1.15.1 has none to make) and `virtual-stack-fling`'s UI-thread time, one UI frame in one of six iterations on each side (4.3 against 5.8 ms). Motion frame rates, render times, first frames and heaps within noise (heap +0.1 to +4 %, no step this time).

**Event-based lag** (the demo's Scroll lag page, `-e SKUI_DEMO_ROUTE scroll-lag -e SKUI_SCROLL_LAG run`, two runs): a header over a 10,000-row list moving up at half the scroll speed, from the list's `Scrolled` event (setting `TranslationY`) or from a scroll effect. A probe drawn with the header records on the render thread, in each frame, where the header is drawn against where the offset drawn in that frame puts it. "Busy" adds 8 ms of UI-thread work per 16 ms.

| Motion | Event: mean lag | Event: 95th percentile | Event: largest | Effect |
| --- | --- | --- | --- | --- |
| Fling | 2.1–2.3 frames (13–15 DIPs) | 4.2–5.0 frames (40–55 DIPs) | 8–15 frames (77–112 DIPs) | 0 |
| Fling, busy | 2.3–2.6 frames (12–14 DIPs) | 4.4–5.2 frames (27–45 DIPs) | 6–8 frames (48–68 DIPs) | 0 |
| Animated scroll | 3.1–3.4 frames (68–71 DIPs) | 5.5–7.0 frames (125–136 DIPs) | 6–8 frames (143 DIPs) | 0 |
| Animated scroll, busy | 2.7–3.6 frames (57–88 DIPs) | 5.3–8.1 frames (126–164 DIPs) | 9 frames (137–201 DIPs) | 0 |
| Drag (offsets set on the UI thread) | 0 | 0 | 0 | 0 |

On the **iPhone 8** (two runs) the event path lags exactly one frame during flings (12 DIPs on average, 95th percentile 21–23, at most 26, busy or not) and one to two during animated scrolls (49–66 DIPs on average, at most 169); drags are exact; the effect is exact in all of them.

The DIPs are for a view moving at half the scroll speed; one that moves with the content (a collapsing header's edge against the first row) is off by twice as much. During drags the event path is exact: the offset and the handler's change commit together. During render-thread motions (flings, animated scrolls, snaps, springs) the offset reaches the UI thread after the frame that drew it, and the change it causes is drawn two to three frames later on the S9, up to fifteen. Mac Catalyst (Apple silicon, 120 Hz, Debug) showed one frame (up to three when busy).

### 1.17 on the Galaxy S9 and the iPhone 8 (25 November 2026)

[ImplementationPlan-1.17.md](../archive/ImplementationPlan-1.17.md): net11, Release, `-n 6`, against the 1.16.0 release commit (`e4097b6`); Galaxy S9 (Android 10), iPhone 8 (iOS 16.7, through `mlaunch`).

| Scenario | S9 frames/s · avg / max render ms · alloc KB | iPhone 8 frames/s · avg / max render ms · alloc KB |
| --- | --- | --- |
| `carousel-swipe`, 1.16.0 | 56 · 1.4 / 6.8 · 235 | 49 · 1.7 / 3.3 · 601 |
| `carousel-swipe`, 1.17 | 57 · 1.4 / 7.8 · 179 | 49 · 1.7 / 2.9 · 555 |
| `core-carousel-swipe` | 57 · 1.5 / 6.6 · 95 | 49 · 1.7 / 3.7 · 476 |
| `skui-tabview-swipe` | 42 · 5.4 / 16.5 · 4,480 | 46 · 4.0 / 6.5 · 4,882 |
| `core-tabview-swipe` | 48 · 3.5 / 9.9 · 264 | 49 · 2.5 / 4.4 · 664 |

- **Nothing got slower:** `collection-fling` (S9 76 → 77 fps, iPhone 60 → 60) and `scroll-fling` (62 → 62, 61 → 61) are level too, and a motion allocates less (the render reports that no longer allocate).
- **Frames per second of a stepped motion** count the pauses between the steps, so they compare only with the same motion: a tab's scroll is shorter than a carousel's, and Mac Catalyst's `skui-tabview-swipe` is 46 as well.
- **The tab view's allocations** are its list panes coming into view for the first time (cards realized by five collection views); the panes stay, by design, so its heap is 10.6 MB on the S9 (the page with one list: 7.2 MB).
- **A Core host alone draws in software:** the first run of the two Core scenarios used a `SkUiCoreHost` as the surface root without `HwAccelerated` and showed 30 fps and 8 ms on the S9; the scenarios now set it.

### 1.18 text and press paths, headless (27 November 2026)

[ImplementationPlan-1.18.md](../archive/ImplementationPlan-1.18.md) phase A changed text shaping (font features skip the simple Latin path only when set) and the press path (press scale, hit slop); phase K gave the labels a `ChromeInset` hook. Headless, net11, Release, against the 1.17.0 release commit (`3333769`): `core-labels`, `skui-labels`, `mixed-script-labels`, `core-labels-update`, `skui-labels-update`, `core-buttons`, `skui-buttons` (`-n 6 -r 2`).

- **44 of 46 rows within noise.** `measure` showed +8.3 % on `skui-labels` and +6.5 % on `mixed-script-labels`; with `--quiet-gc` (`-n 8 -r 3`) both are within noise (+1.0 % and −3.6 %), so it was a collection landing in that phase.
- **Allocations** grow by a constant 70 to 80 KB per scenario (under 2 %) in scenarios that set none of the new options.
- The pointer path has no headless scenario; press scale frame times are on the [verification backlog](Roadmap.md#verification-backlog).

### Data grid: what a new column costs (2 January 2027)

A column that comes in gives each of about 30 rows a new cell, in one frame. UI thread, timers in a trial build, 40 columns flung sideways, medians in ms:

| | S9 before | S9 after | T865 before | T865 after |
| --- | --- | --- | --- | --- |
| Texts: shaping and lines | 3.4 | 2.5 | 3.2 | 2.4 |
| Other layout | 3.4 | 0 | 2.7 | 0 |
| Giving the cells their column and text, placing them | 0.8 | 1.8 | 0.6 | 1.4 |
| Recording | 3.9 | 4.1 | 2.7 | 3.2 |
| **Together** | **11.7** | **8.8** | **9.4** | **7.2** |

- **Layout:** each new cell had its row, the list and the page laid out again. Now the row places it itself.
- **Texts:** `SKFont.Typeface` was read three times per text, through native code and a lock, and every cut text measured "…" again.

Frames shown per second, before, after, after, before, as in the next section (medians of six runs):

| Scenario | S9 | T865 |
| --- | --- | --- |
| `skui-datagrid-fling-sideways` | 50.8 → 58.0 | 52.5 → 52.3 |
| `skui-datagrid-fling` | 56.7 → 57.6 | 48.9 → 50.0 |
| `virtual-stack-fling` | 51.8 → 52.1 | 40.8 → 39.9 |
| `collection-fling` | 58.6 → 58.4 | 51.6 → 51.1 |

- **Only the S9's sideways fling is a clear gain.** The T865 composites 53 frames per second in every scenario and already showed nearly all of them sideways.
- **Left as it is:** recording takes 1.5 to 1.7 ms in frames that record nothing, because each scroll-linked view commits its values with every scroll report (two per row, [ScrollingAndCollectionViews.md](ScrollingAndCollectionViews.md#scroll-linked-effects)).

### Android: scroll reports before the drawing (1 January 2027)

A frame's reports are posted before it is drawn instead of after ([RenderingPipeline.md](RenderingPipeline.md#animation-tiers)). Old, new, new, old on a Galaxy S9 (Android 10, flight mode) and a T865 tablet (Android 16), both 60 Hz; net10, Release; one warm-up and three measured runs per launch, medians of six. Frames shown per second, as below.

| Scenario | S9 | T865 |
| --- | --- | --- |
| `skui-datagrid-fling-sideways` | 44.5 → 52.0 | 40.5 → 48.3 |
| `skui-datagrid-fling` | 56.1 → 57.0 | 43.5 → 45.7 |
| `virtual-stack-fling` | 51.6 → 52.3 | 39.5 → 38.5 |
| `collection-fling` | 58.4 → 58.2 | 49.3 → 49.4 |
| `virtual-fling` | 57.3 → 57.3 | 49.8 → 49.2 |
| `scroll-fling` | 59.0 → 58.6 | 50.2 → 49.5 |

- **Only the sideways grid is a clear gain;** the others are within their runs' spread (2 to 6 frames per second).
- **`motionFps` does not show any of this:** the same number of frames is composited, fewer of them are lost on the way to the screen.
- **`motionMaxRenderMs` of the grid's fling down rose** (10 → 42 ms on the S9, 19 → 61 on the T865): one slow frame per run, now that the UI thread works, and allocates, while the render thread draws. Not looked into further.
- **Compare launches of the same age:** the tablet guarantees a new app a processor speed for about 36 s. When that ends, the same sideways fling falls from 39 to 33 frames per second.

### Android: one composite per refresh (1 January 2027)

`SkUiFramePacer` ([RenderingPipeline.md](RenderingPipeline.md#threads-per-surface)) against the 1.23.0 state (`37c871ea`): net10, Release, `-n 4`, two rounds per side, alternating; Galaxy S9 (Android 10) and a T865 tablet (Android 16), both 60 Hz. The numbers are the second run, with the final code; the first, before the pacer got its lock and on the tablet's older firmware, showed the same gains. "Shown" is frames per second from SurfaceFlinger's present times inside the motion, which `motionFps` (composites) does not tell.

| Scenario | S9 composites/s · shown/s · alloc KB | T865 composites/s · shown/s · alloc KB |
| --- | --- | --- |
| `virtual-fling` | 113 → 60 · 50.9 → 57.8 · 12,341 → 5,616 | 97 → 53 · 42.9 → 49.7 · 9,925 → 4,970 |
| `virtual-stack-fling` | 94 → 60 · 26.8 → 46.0 · 45,642 → 30,682 | 74 → 51 · 13.9 → 29.6 · 34,311 → 26,156 |
| `collection-fling` | 71 → 60 · 59.8 → 58.6 · 4,309 → 2,990 | 61 → 52 · 49.8 → 49.7 · 3,835 → 2,675 |
| `scroll-fling` (few commits) | 60 → 57 · 59.9 → 59.0 · 195 → 185 | 52 → 52 · 48.8 → 50.2 · 170 → 172 |

- **`motionFps` and `motionAvgRenderMs` read "slower", and are not:** the dropped second composites were the cheap ones, so the average of the rest is higher while the render thread's time per second falls.
- **The tablet composites 51 to 54 frames per second** with the fix, also in `scroll-fling`, which has few commits and did so before.
- **`motionAvgUiMs`** is flagged slower in one scenario per device, from one to four UI frames in all samples of a side: no finding.
- **`motionMaxRenderMs` of `collection-fling` rose from about 9 to 30 ms in the first run only** (second: 10 → 11 on the S9, 7 → 7 on the tablet), and the S9 shows about one frame per second less in both. It is the motion's one minor collection, which both sides have: with less allocated it comes later in the 3 s, takes 40 to 60 ms instead of 35 to 40, and can run on the render thread, inside a frame. The baseline's falls into the first 0.3 s, probably mostly before the window "shown" is counted in. Over 20 s (first run) of repeated flings (a temporary scenario) there are half as many: on the S9 5.5 → 2.5 collections and 211 → 74 ms of pauses, on the tablet 4.2 → 2.2 and 139 → 70 ms, with the same frames shown (58.4 → 58.5, 52.5 → 52.2) and 20 % and 9 % less render time.

### Memory per view (2 January 2027)

What one drawn view keeps on the managed heap, headless on a Mac (Release, arm64), from a temporary console app: live heap after full collections, as the difference between 500 and 2,000 views of a kind, so what they share cancels out. "New" is constructed only; "drawn" is a child of one `SkUiLayout` (or Core panel), laid out, recorded and composited. Native Skia objects are not counted.

| Bytes per view | .NET 10 new | .NET 10 drawn | .NET 11 new | .NET 11 drawn |
| --- | --- | --- | --- | --- |
| `SkUiBox` | 4,368 → 4,304 | 7,481 → 7,097 | 3,856 → 3,800 | 6,185 → 5,913 |
| `SkUiLayout` | 4,344 → 4,288 | 7,457 → 7,081 | 3,832 → 3,784 | 6,161 → 5,897 |
| `SkUiCoreHost` | 4,232 → 4,168 | 7,345 → 6,961 | 3,720 → 3,664 | 6,046 → 5,773 |
| `SkUiLabel` | 6,152 → 5,856 | 8,849 → 8,233 | 5,440 → 5,248 | 7,353 → 6,945 |
| `SkUiButton` | 6,864 → 6,568 | 10,193 → 9,033 | 5,936 → 5,744 | 8,289 → 7,529 |
| `SkUiChip` | 7,688 → 7,392 | 10,865 → 9,961 | 6,704 → 6,512 | 9,001 → 8,401 |
| `SkUiImage` (no source) | 4,965 → 4,344 | 8,849 → 7,777 | 4,341 → 3,840 | 7,392 → 6,544 |
| `SkUiBorder` with a stroke | 6,659 → 6,603 | 10,135 → 9,020 | 5,731 → 5,683 | 8,337 → 7,419 |
| `SkUiLine` | 6,136 → 6,080 | 9,289 → 8,225 | 5,224 → 5,176 | 7,481 → 6,641 |
| `SkUiGrid` | 5,880 → 4,928 | 9,505 → 8,233 | 5,160 → 4,216 | 8,001 → 6,842 |
| `SkUiGrid` with two columns | 9,024 → 8,520 | 12,033 → 11,209 | 7,856 → 7,360 | 10,081 → 9,369 |
| `SkUiSwipeView` (no items) | 18,386 → 11,184 | 22,551 → 15,299 | 16,072 → 9,664 | 18,951 → 12,713 |
| `SkUiSwipeView` with one item on the right | 24,299 → 18,926 | 28,944 → 22,898 | 21,035 → 16,306 | 24,381 → 19,194 |
| `SkUiCoreBox` | 832 | 1,600 | 832 | 1,600 |
| `SkUiCoreLabel` | 2,184 | 2,537 | 2,176 | 2,529 |
| MAUI `BoxView` / `ContentView`, for scale | 3,272 / 4,336 | | 2,984 / 3,624 | |

A drawn `SkUiBox` on .NET 10 (7.0 KB by an object walk, after the change):

| Part | Bytes | Whose |
| --- | --- | --- |
| Values in the property store, 10 at about 230 bytes each, and its table | 2,910 | MAUI: `X`, `Y`, `Width`, `Height`, and what it sets on a parented view |
| Style, gesture, navigation and event objects of the base `View` | 2,040 | MAUI |
| The view object: MAUI's fields | 640 | MAUI |
| The view object: `SkUiView`'s and the box's fields | 650 | SkiaUi |
| `SkUiRenderNode` (render thread) and `SkUiRenderState` (UI thread), each with its copy of the 264-byte `SkUiRenderProps` | 770 | SkiaUi, both layers |

- **A read default is a stored default.** MAUI puts what a `defaultValueCreator` makes into the view's store on the first read, and reports the property as set from then on. Every view paid for `ClipToBounds`, every surface root also for `SafeAreaEdges`, buttons for two more, each outline for an empty dash array. Layout and drawing now read the applied state instead, or go through `StyledOr`; `StoredDefaultTests` checks every control.
- **Default collections are made on first use:** a swipe view's four `SwipeItems` (MAUI elements, about 1.8 KB each with what the view kept for them), an image's transformations, a grid's rows and columns.
- **Left alone:** `SkUiView`'s rarely used fields (press, backdrop, semantics) and the two copies of the render props. Moving the fields into an object made on demand would save an estimated 200 bytes, 2 to 3 % of a view, for more complex code. MAUI's own 5.6 KB cannot be avoided by a view; where it counts, use the Core layer.
- **`GC.GetTotalMemory` read exactly double on .NET 10.0.15** here (10,000 arrays of 1,000 bytes: 2,048 bytes each; .NET 11.0.0: 1,024), so these numbers are `GC.GetGCMemoryInfo(GCKind.Any).HeapSizeBytes`. The headless runner's `SKUIBENCH_RETAINED` still uses `GetTotalMemory`: compare its numbers only with each other, or use `--net 11`.
- **Timings:** `scripts/bench.sh --baseline HEAD`, all headless scenarios on net10: 57 rows faster, 11 slower, 538 within noise, `allocKB` down by up to 14 % (`skui-buttons`; `skui-chips` 12 %, `skui-images` 9 %, `skui-labels` 5 %) and nowhere up by 5 %. The slower rows were collections landing in another phase, or noise: with `--quiet-gc` none of them is slower (`skui-labels-update` was flagged in one such run, on a busy machine, and read +5 % and −5 % in two longer ones).

## Guidance for agents and reviewers

- Before and after any change that touches layout, text, recording, compositing, surfaces or animations:
  - run `scripts/bench.sh --baseline HEAD` (headless);
  - for rendering or surface changes, also run `-t android` or `-t ios` with `-S` limited to the affected scenarios.
- Paste the comparison (`--markdown`) into the PR or commit message and explain every `slower` row.
- On phones, keep the screen on and the device cool. Use `-n 6` or more, and `-r 2` for small effects. Report medians, not single runs.
- When a component gets a performance-sensitive feature, add a scenario for it in the same change.

Past investigations and their fixes (first-frame latency on Apple, shader compilation, Android vsync pacing, transitions, the iOS look's spinners): [docs/archive/Benchmark-findings.md](../archive/Benchmark-findings.md).
