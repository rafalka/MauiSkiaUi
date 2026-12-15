# Performance

What SkiaUi costs on real devices, measured with the demo app's stress pages: how fast large trees build and scroll compared with native MAUI, and what drawing effects (gradients, borders, shadows, clips, translucency, animated content) cost while scrolling. Use it to decide which effects are safe in long scrolling lists.

## How it was measured

- **Devices:** Samsung Galaxy S9 (Android 10, Exynos 9810, OpenGL ES; 60 Hz) and iPhone 8 (iOS 16.7, A11, Metal; 60 Hz). Both were chosen to represent old, slow devices: what holds up on them holds up on the phones most apps support. Devices had not been under load before each batch. Back-to-back sessions on a warm device ran up to 30 % slower, so compare numbers from one session.
- **Code and toolchain:** measured on 9 November 2026 at commit `525ba6e` (1.9 in progress), on .NET 10 (SDK 10.0.402, MAUI 10.0.120, SkiaSharp 4.154.0), both devices in one session each. The previous run (21 October, commit `f9ca53c`, SDK 10.0.400, MAUI 10.0.110, SkiaSharp 4.153.1) is quoted where a number changed.
- **Builds:** Release builds of `MauiSkiaUiDemo` (iOS: full AOT), GPU surfaces (`HwAccelerated = true`).
- **Runs:** scripted, with no one touching the device (see [Reproducing](#reproducing)).
  - Stress page: 2 launches of 4 rounds per layer; the first round of each launch warms up and is not counted, so each number is the average of 6 rounds.
  - Effects stress page: 3 launches per layer, each running the full matrix (an unreported warm-up pass, then every configuration); each number is the average of the 3 launches.
- **Times** are milliseconds:
  - *Generate*: building the tree.
  - *Add*: attaching it to the page.
  - *First frame*: layout and the first frame.
  - *Overall*: from the start until the UI thread is idle.
  - *Render*: what the GPU surface's render thread spends per composited frame, from the start of compositing until the frame is flushed and submitted. GPU execution time is not included, so a frame can fit this budget and still miss the display when the GPU is the bottleneck.
  - *fps*: frames composited per second during an animated scroll across the whole list.

## Large trees

The Stress page: **1,000 buttons** in a two-column grid under one scroll view, animation off. The SkUi* and Core layers use one drawn surface; native MAUI uses a MAUI `Grid` of `Button`s in a `ScrollView`.

**Galaxy S9**

| Layer | Generate | Add | First frame | Overall | Scroll |
| --- | ---: | ---: | ---: | ---: | --- |
| Native MAUI | 431 | 4,497 | 705 | 5,633 | — |
| SkUi* | 233 | 50 | 147 | 433 | 58.8 fps, 6.4 ms per frame |
| Core | 72 | 9 | 186 | 271 | 59.0 fps, 6.4 ms per frame |

**iPhone 8**

| Layer | Generate | Add | First frame | Overall | Scroll |
| --- | ---: | ---: | ---: | ---: | --- |
| Native MAUI | 235 | 1,615 | 910 | 2,760 | — |
| SkUi* | 118 | 14 | 42 | 174 | 60.1 fps, 6.6 ms per frame |
| Core | 49 | 4 | 42 | 95 | 60.1 fps, 6.6 ms per frame |

The drawn layers are ready **13× (SkUi*) and 21× (Core) faster** than native MAUI on the S9, and **16× and 29× faster** on the iPhone 8. Most of the native time is attaching the tree: every MAUI control creates a handler and a platform view, while a drawn tree creates none. Scrolling the drawn list holds the display's 60 fps on both devices; native MAUI scrolls through the platform's own scroll view, which these runs time only as a whole (no frame statistics).

The first round after launch also pays for creating the GPU surface and for code that runs for the first time: S9 Core 372 ms overall (SkUi\* 413 ms, no slower than its later rounds in this run; 570 ms on 21 October), iPhone 8 199 ms (SkUi\*) and 105 ms (Core).

*First frame* here is a wall-clock window: from attaching the tree until one dispatcher turn after the scroll view first gets its size. It is not the same point of the pipeline on both layers, so it says little about which layer draws its first frame sooner (on the S9 it puts Core 40 ms behind SkUi\*). The benchmark app waits for the first composited frame, layout and recording included: on the S9 the same 1,000 buttons take **155 ms (Core) and 200 ms (SkUi\*)**, and 158 ms and 194 ms with the stress page's colors, border and command (`core-buttons`, `skui-buttons`, `core-stress-buttons`, `skui-stress-buttons`; medians of 8). Core is ahead in every column there, as it is headless.

On the iPhone 8 the garbage collector takes a large share of SkUi*'s *Generate*: the 1,000 buttons are about 8 MB of objects that all stay alive, and the collections that run while they are built (minor and major ones) took about 33 ms per round in a profile of the demo. Whether a costly one lands inside a round moves *Generate* between about 60 and 110 ms, so compare averages of several rounds from one session. The earlier 73 ms (2 October, commit `5b5b28b`) is not a different cost of the code: that commit's own demo, run on the same device on 22 October, built in 110 ms (one round in eight in about 60 ms), as the current one does. The benchmark app builds the same buttons in about 50 ms, where collections cost about half as much.

## Drawing effects

The Effects stress page: **400 cards** (avatar, title, subtitle) in a scroll view, with one effect switched on at a time, then all together:

| Effect | What each card gets |
| --- | --- |
| baseline | A white rectangle with a 1 DIP border |
| gradient | A linear-gradient `Background` |
| rounded | `RoundRectangle 12` corners |
| shaped border | A ticket-shaped `StrokeShape` (a path with notches) with a dashed gradient stroke |
| card shadow | A soft `Shadow` on the card (opaque card: cast from its outline) |
| text shadow | A `Shadow` on the title (cast from the glyphs: rasterized once per card until 1.14; on GPU surfaces since 1.14 drawn from the glyphs, see below the table) |
| clip | The avatar clipped to a circle (`Clip`) |
| translucent | The card at 90 % opacity (an opacity layer) |
| spinner | A running `ActivityIndicator` on the card |

Render time per frame while scrolling, and frames per second. The change from the baseline is in brackets.

| Effect | iPhone 8 SkUi* | iPhone 8 Core | Galaxy S9 SkUi* | Galaxy S9 Core |
| --- | --- | --- | --- | --- |
| baseline | 5.0 ms · 60 fps | 5.0 ms · 60 fps | 4.9 ms · 60 fps | 4.8 ms · 59 fps |
| gradient | 5.2 ms (+5 %) · 60 fps | 5.2 ms (+5 %) · 60 fps | 4.8 ms (−2 %) · 60 fps | 5.4 ms (+13 %) · 58 fps |
| spinner | 5.7 ms (+13 %) · 59 fps | 5.6 ms (+12 %) · 60 fps | 4.8 ms (−1 %) · 60 fps | 5.2 ms (+8 %) · 59 fps |
| rounded | 5.4 ms (+7 %) · 60 fps | 5.4 ms (+7 %) · 60 fps | 5.3 ms (+8 %) · 59 fps | 5.7 ms (+18 %) · 57 fps |
| clip | 5.7 ms (+15 %) · 60 fps | 5.8 ms (+15 %) · 60 fps | 6.4 ms (+31 %) · 56 fps | 6.0 ms (+23 %) · 58 fps |
| card shadow | 6.5 ms (+30 %) · 60 fps | 6.2 ms (+24 %) · 60 fps | 6.5 ms (+34 %) · 58 fps | 6.7 ms (+39 %) · 58 fps |
| translucent | 6.5 ms (+30 %) · 60 fps | 6.3 ms (+26 %) · 60 fps | 6.9 ms (+41 %) · 59 fps | 6.8 ms (+40 %) · 59 fps |
| text shadow (until 1.14) | 7.1 ms (+42 %) · 60 fps | 7.3 ms (+45 %) · 60 fps | 14.3 ms (+192 %) · **44 fps** | 14.0 ms (+190 %) · **44 fps** |
| shaped border | 7.5 ms (+51 %) · 60 fps | 7.6 ms (+51 %) · 60 fps | 20.7 ms (+324 %) · **31 fps** | 20.3 ms (+320 %) · **33 fps** |
| **all** | 7.7 ms (+54 %) · 60 fps | 7.6 ms (+52 %) · 60 fps | 34.0 ms (+595 %) · **27 fps** | 30.8 ms (+539 %) · **31 fps** |

First frame of the 400-card list (ms):

| Effect | iPhone 8 SkUi* | iPhone 8 Core | Galaxy S9 SkUi* | Galaxy S9 Core |
| --- | ---: | ---: | ---: | ---: |
| baseline | 135 | 44 | 558 | 140 |
| shaped border | 167 (999) | 79 (907) | 635 (1,886) | 232 (1,454) |
| all | 299 (1,765) | 115 (1,582) | 598 (2,795) | 314 (2,482) |
| any other single effect | 105–124 | 46–51 | 309–364 | 132–172 |

In brackets: 21 October, before borders with the same outline shared their content clip (1.9). Measured as the stress page's: until the UI thread is idle after the scroll view first gets its size.

### What the numbers mean

- **Nothing re-records while scrolling.** No configuration recorded a picture during the scroll: gradients, shadows, clips and opacity are applied when compositing, and moving content only changes offsets. The cost of an effect is compositing (and GPU) work per frame.
- **Free in practice:** gradient backgrounds, rounded corners, clips and running activity indicators cost 0–31 % render time and keep 56–60 fps on both devices. (The iOS look's spinner drew its 8 spokes one by one until 22 October, which cost 30–45 % on the iPhone 8 and took the SkUi* list to 57 fps; drawn as one image, it costs 12–13 % at 60 fps.)
- **Moderate:**
  - Translucent cards (an opacity layer each) and card shadows from opaque fills cost 24–41 %. The iPhone 8 keeps 60 fps; the S9 keeps 58–59 fps. The blur work is on the GPU, and these numbers don't include GPU time.
- **Expensive on the S9:**
  - **Shaped borders** (a path with a dashed gradient stroke, about 20 ms per frame) and, until 1.14, **text shadows** (14 ms per frame) take the S9 to 31–44 fps. The iPhone 8 holds 60 fps with both.
  - The dashed outline of a complex path is costly on the S9's GL backend.
  - A text shadow is cast from the glyphs, so until 1.14 each card's shadow was rasterized on the CPU once, when the card first scrolled into view. That is about 50 per second in this scroll, capped at 3 per frame. The iPhone's faster CPU absorbed it; the S9's didn't. Since 1.14 GPU surfaces draw a plain-text label's shadow from its glyphs, whose blurred masks Skia caches: the same list (the bench scenario `text-shadow-scroll`, SkUi\*, 18 November 2026) scrolls at 60 fps on the S9 (43 before, 4.6 ms per frame instead of 15.5) and takes 4.4 ms per frame on the iPhone 8 instead of 7.2, close to the list without shadows ([Benchmarks.md](design/Benchmarks.md#114-text-shadow-spike-18-november-2026)). Rich text, label subclasses (buttons) and software surfaces keep the raster.
- **All effects together** keep 60 fps on the iPhone 8 (7.7 ms per frame; 52–53 fps and 10 ms on 21 October) but not on the S9 (27–31 fps; 20 fps on 21 October). What made them cheaper since was not investigated: each effect alone costs what it did.
- **Animated content keeps the surface drawing.** With spinners, the surface composites about 60 frames per second even while nothing scrolls, where a static list composites none. That is little work per frame, but it never stops, which costs battery. With every effect on, even the idle S9 only manages about 40 fps.
- **First frames:**
  - Shaped borders cost 1–2 s for the first frame of 400 cards until 1.9, because each card computed its content clip (a path operation) when it was first laid out. Borders with the same outline now share it: the first frame takes 167 ms instead of 999 ms (iPhone 8, SkUi\*) and 232 ms instead of 1,454 ms (S9, Core), about 30–35 ms (iPhone 8) and 75–95 ms (S9) more than plain cards; with every effect, 0.1–0.6 s instead of 1.6–2.8 s.
  - With the other effects, the S9's SkUi* first frame takes 310–360 ms, Core's 130–170 ms.
  - The first configuration of each run (the baseline) also pays one-time costs.
- **Native MAUI** builds the same card lists in 2.8–6.3 s to first frame on the iPhone 8 and 3.1–11.8 s on the S9, depending on the effects. Later configurations in a run are slower, as earlier native trees are still being released; only the first configuration compares cleanly.

### Recommendations for long lists

- Prefer **opaque fills** for shadowed cards: an opaque card, border, button, box or shape casts its shadow from its outline, which is cheap. Shadows on text, images or translucent shapes are rasterized from content.
- **Text shadows** on many list items: put them on plain-text labels (an `SkUiLabel` or `SkUiCoreLabel` without background, chrome or decorations, sized to its text and not drawn at a shrink / grow-to-fit scale), which GPU surfaces draw from the glyphs. Shadows on rich text or on buttons' text are still rasterized once per item, which mid-range Android devices notice in long lists.
- Avoid **dashed strokes on complex paths** on many list items; a rounded rectangle, solid stroke or simpler path is much cheaper.
- Use **running spinners** only while something loads: they keep the surface drawing every frame.
- **Defer expensive panes** (other tabs, hidden or collapsed sections): `SkUiContentView ContentLoading="WhenShown"` with a `ContentTemplate` creates a pane only when it is first shown (optionally after a delay, so tabs passed through are not created) ([SkUiContentView.md](controls/SkUiContentView.md#loading-content-when-shown)).
- Check on the slowest device you support. The iPhone 8 absorbs every single effect; the S9 shows where the limits are.

### Backdrop blur (1.21 spike)

Step B1 of the [1.21 plan](archive/ImplementationPlan-1.21.md#phase-b-backdrop-blur-f10-d2-m), 11 December 2026: a hard-coded backdrop blur in the compositor (an empty save-layer whose `SKCanvasSaveLayerRec.Backdrop` is a blur, then a tint drawn over it), on branch `spike/1.21-backdrop-blur`. The Effects stress page's **backdrop bar** puts one 88 DIP bar over the top of the 400-card list, on the surface overlay: blur radius 20 (sigma 12 DIPs, about 46 px on the S9), 55 % white tint, a bold title. The cards are the baseline ones. Matrix runs, Release builds, net11 (MAUI 11.0.10, SkiaSharp 4.157.0), render-thread scroll; each launch warms up first.

| Run | Baseline | Backdrop bar | Translucent cards (for comparison) |
| --- | --- | --- | --- |
| Galaxy S9, SkUi\*, first build (the tint replaced the blur) | 3.0 ms · 60 fps | 6.3 ms · 60 fps | 5.5 ms · 59 fps |
| Galaxy S9, SkUi\*, launch 1 | 2.0 ms · 60 fps | 6.2 ms · 58 fps | 6.2 ms · 58 fps |
| Galaxy S9, SkUi\*, launch 2 | 3.0 ms · 61 fps | 6.2 ms · 59 fps | 6.0 ms · 59 fps |
| Galaxy S9, Core | 4.4 ms · 59 fps | 6.8 ms · 58 fps | 4.8 ms · 61 fps |
| Mac Catalyst (Apple silicon), SkUi\* | 1.9 ms · 58 fps | 3.2 ms · 60 fps | 2.9 ms · 60 fps |

- **One blurred bar costs about as much as an opacity layer on every card:** 2–4 ms more render time per frame on the S9, and the frame rate stays at 58–60 fps, well above the 50 fps the [review plan's D8](design/ImplementationPlan-PerformanceAndControls.md#decisions) asks for. Render time is the render thread's CPU time and doesn't include the GPU's work, so the frame rate is the number that decides.
- **Nothing re-records while scrolling** (`recorded=0` in every run): the blur reads what is already drawn, each frame.
- **Checked on screen** on the S9 and on Mac Catalyst (Metal): the avatars and text show through the bar, blurred, and move with the scroll.
- **Found:** `SKCanvas.DrawColor` blends with `Src` by default, so the first build's tint replaced the blur instead of drawing over it (the first row measured that build: the same cost, without the visible blur). Fixed with `SrcOver`; a headless test covers it.
- **Not measured:** the iPhone 8 (skipped on 11 December 2026) and Windows GPU surfaces (UI-thread compositing). Several bars, a full-screen blur and the software fallback were not tried.

## Vector icons

**Eight 24 dp gear icons** (45 to 73 path verbs each), as `.svg` files drawn by the [reader](controls/SkUiImage.md), as PNGs of the screen's pixels (what a `MauiImage` is) recolored with a tint, and as font glyphs. Measured on 5 November 2026 with `scripts/bench.sh` on the same two phones, Release builds, SDK 10.0.402, MAUI 10.0.120, SkiaSharp 4.154.0.

**Loading**, off the UI thread and not cached:

| | S9 SVG | S9 PNG | S9 font | iPhone 8 SVG | iPhone 8 PNG | iPhone 8 font |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First icon in the process (ms, median of 3 launches) | 259 | 160 | 263 | 26 | 19 | 46 |
| Each further icon (ms, 200 loads, each kind in its own process) | 0.93 | 0.52 | 0.21 | 0.19 | 0.16 | 0.05 |

The bench writes its files before it starts timing, so the first row is the load alone. On the S9, a decode was about 20 µs for the codec to refuse the bytes, 120 µs to parse and 240 µs to draw at 72 px; the rest is the file read and the load's own work. In a process that had just built the 1,000-icon trees below, the S9 took 3.4 ms per SVG and 0.9 ms per PNG. The cause was not investigated: it runs off the UI thread, and memory pressure is the likely reason.

**1,000 icons once loaded**, about 50 per screen, in ms. *Update* is a new color on all of them (a theme change's work on the UI thread; the eight loads a color needs the first time run off it); *Scroll* is an animated scroll.

**Galaxy S9**

| Layer, icon | Generate | Add | First frame | Update | Scroll |
| --- | ---: | ---: | ---: | ---: | --- |
| SkUi*, SVG | 241 | 25 | 127 | 126 | 58.4 fps, 5.7 ms per frame |
| SkUi*, PNG | 213 | 24 | 112 | 181 | 60.5 fps, 5.4 ms per frame |
| SkUi*, font | 158 | 18 | 121 | 176 | 56.6 fps, 7.2 ms per frame |
| Core, SVG | 36 | 16 | 50 | 141 | 57.6 fps, 6.6 ms per frame |
| Core, PNG | 52 | 4 | 51 | 139 | 57.8 fps, 6.5 ms per frame |
| Core, font | 39 | 16 | 50 | 147 | 56.2 fps, 6.8 ms per frame |

**iPhone 8**

| Layer, icon | Generate | Add | First frame | Update | Scroll |
| --- | ---: | ---: | ---: | ---: | --- |
| SkUi*, SVG | 120 | 15 | 35 | 47 | 59.9 fps, 6.3 ms per frame |
| SkUi*, PNG | 80 | 11 | 27 | 42 | 59.9 fps, 6.2 ms per frame |
| SkUi*, font | 158 | 17 | 42 | 54 | 59.9 fps, 6.2 ms per frame |
| Core, SVG | 38 | 2 | 14 | 45 | 59.2 fps, 6.3 ms per frame |
| Core, PNG | 41 | 2 | 13 | 42 | 59.7 fps, 6.2 ms per frame |
| Core, font | 40 | 2 | 14 | 42 | 59.2 fps, 6.2 ms per frame |

The scenarios create the SkUi\* layer's SVG sources by name, so a baseline without them still builds: that part of its *Generate* is the bench's.

- **Once loaded, an SVG icon costs what a PNG does:** it is a bitmap of the same size, and scrolling is within noise on both phones.
- **An uncached SVG** costs about what a PNG does on the iPhone 8 and up to twice as much on the S9, off the UI thread. A font glyph is faster to load, but it renders on the UI thread.
- **The first icon needs no warm-up.** The S9 shows it about 100 ms later than a PNG, once per process and without blocking the UI thread, about what a font glyph takes; the iPhone 8 shows it a few ms later.
- **A theme change** on a screen of 50 icons from 20 files should take under 10 ms on the S9's UI thread and 20 loads off it (about 19 ms of work). This is worked out from the numbers above, not measured on such a screen.

## Markdown

**A 100 KB document** (`markdown-document`, `markdown-append` in `scripts/bench.sh`): about 200 sections of a heading, a paragraph with links and code, a quote, a nested list with a task, a code block and a table. Galaxy S9, Release, medians of 6 runs after a warm-up, measured on 6 November 2026. The iPhone 8 was not measured. For scale, `core-labels` (1,000 labels) on the same run: generate 14 ms, add 3.6 ms, first frame 145 ms.

| | S9 (ms) | Thread |
| --- | ---: | --- |
| Parse and create the nodes | 170 | Background |
| Add to the page | 26 | UI |
| First frame: measure, record every block, composite | 760 | UI |
| An append to the last paragraph (the whole document parsed again, its last block built) | 113 | Mostly background |

The bench builds in place (`MaximumInPlaceParseLength = int.MaxValue`), so a frame has content to wait for; an app's default runs the first row on a background thread.

Scrolling across it, a scroll that lasts the whole sampling window: 60 fps, 6.8 ms per composited frame on average, 16.4 ms at most. Nothing is recorded while it scrolls, but the first frame records every block whether it shows or not, as in any long tree. Virtualizing top-level blocks is not planned for now ([backlog](design/Roadmap.md#lists-and-scrolling)): only documents much longer than a typical page would gain from it.

## List controls on devices

Bench scenarios (`scripts/bench.sh -t android|ios --net 11 -S …`, [Benchmarks.md](design/Benchmarks.md#scenarios)), 18 November 2026 at 1.14 in progress (after B2), .NET 11 Release (SDK 11.0.100, MAUI 11.0.10), `-n 6`; the iPhone 8 launched through Xcode 26.6's `mlaunch`. Each motion lasts 3 s (`expanders-scroll`, `shimmer-rows`: 1.5 s). *Frames/s* counts composited frames: motions that pause between steps (the carousel, the swipe rows) draw nothing while paused, so judge them by the slowest frame. *Alloc KB* is what every thread allocated during the motion.

| Scenario | What moves | Galaxy S9: frames/s · avg / max ms · alloc KB | iPhone 8: frames/s · avg / max ms · alloc KB |
| --- | --- | --- | --- |
| `collection-fling` | A collection view over 10,000 cards (box, two labels), flung at the fastest velocity | 76 · 2.3 / 9.6 · 3,364 | 60 · 3.8 / 4.9 · 1,927 |
| `collection-snap-fling` | The same over 10,000 buttons, snapping to rows | 79 · 1.5 / 6.4 · 1,231 | 61 · 2.4 / 3.4 · 941 |
| `virtual-fling` | A virtual scroll view over 10,000 buttons, scrolled towards the end | 117 · 0.7 / 3.5 · 10,169 | 61 · 1.0 / 2.1 · 5,185 |
| `virtual-stack-fling` | A virtual stack layout over 10,000 cards in a scroll view, scrolled towards the end | 95 · 2.0 / **41.8** · 35,621 | 60 · 0.9 / 2.2 · 25,993 |
| `carousel-swipe` | A carousel of 30 cards, the next card every 400 ms, animated | 54 · 3.0 / 9.9 · 226 | 49 · 1.7 / 3.1 · 611 |
| `swipe-rows` | 20 swipe view rows, one opened and the one before closed every 200 ms | 65 · 3.0 / 8.2 · 421 | 60 · 2.9 / 4.0 · 943 |
| `refresh-spinning` | A refresh view refreshing over 40 cards (the indicator spinning) | 59 · 4.1 / **39.5** · 19 | 60 · 4.1 / 5.1 · 491 |
| `shimmer-list-scroll` | 120 rows, each a shimmering skeleton, scrolled | 61 · 5.8 / 11.5 · 109 | 59 · 5.6 / 8.0 · 563 |
| `shimmer-rows` | 60 shimmering rows, still (the waves only) | 60 · 5.7 / 9.7 · 8 | 61 · 6.0 / 8.2 · 244 |
| `expanders-scroll` | 36 nested expanders, all expanded, scrolled | 60 · 4.5 / 11.2 · 57 | 59 · 4.1 / 5.2 · 287 |

- **Every control keeps up on both phones:** average frame times of 0.7–6 ms, and the slowest frame under a 60 Hz frame (16.7 ms) everywhere except two on the S9.
- **Two slow frames on the S9:** the virtual stack layout's scroll has one frame of 42 ms (its UI thread also took 10.5 ms once, recycling cards into view), and the refresh view's start has one of 40 ms (the indicator's first frame). Neither shows on the iPhone 8.
- **Recycled lists allocate while they move:** 1–3.5 MB per second for the collection view and the virtual scroll view, 12 MB per second for the virtual stack layout (its cards are bordered stacks of labels, re-laid out as they are rebound). That is GC pressure on the S9, not frame time.
- **Memory of the collection view at 10,000 items:** the S9's managed heap after the fling and a full collection was 7 MB for the whole bench app (`heapKB`), against 3–4 MB with the 40-card refresh page or the snapping list: items are recycled, so 10,000 of them keep little. On the iPhone 8 the heap first rose across the run, from 23 MB at the first scenario to 304 MB at the last, while the S9 stayed at 2–9 MB: a leak on iOS and Mac Catalyst. The bench removes each scenario's surface from a live grid, which does not disconnect its handler (MAUI disconnects handlers when a page goes), and natively retained objects (the Metal view, its gesture recognizers, the render loop's list of surfaces) held the removed tree strongly; the leak scenarios passed because they close by popping their page. Fixed in 1.14 (the leak scenario `SurfaceRemovedFromLayout` covers it): the same run now keeps 3–11 MB per scenario, 6–7 MB for this one. On iOS a scenario's `firstFrame` now includes UIKit releasing the previous iteration's root on the main thread, which the leak skipped: `collection-fling` measures 14.5 ms instead of 10.6 (10.6 again when the bench keeps the old roots).
- **The S9 counts more than 60 frames per second** in the recycled lists and the swipe rows (65–117 on a 60 Hz screen): frames rendered while the UI thread commits during a render-thread scroll, which the display cannot show. Not investigated yet.

## Virtual stack on the shared engine (1.20 L5)

`scripts/bench.sh -t android --net 11 --baseline origin/devel -r 2 -w 3 -n 6`, 10 December 2026 on the Galaxy S9 (flight mode), .NET 11 Release bench app: the virtual stacks before L5 (`devel`) and on the shared engine, with the two new scenarios `virtual-horizontal-fling` (the plan's check: a 10,000-item horizontal list) and `core-virtual-stack-fling`. Frames per second over the motion · render-thread avg / max ms · allocated KB.

| Scenario | Before L5 | On the engine |
| --- | --- | --- |
| `virtual-horizontal-fling`: 10,000 cards in a horizontal virtual stack, scrolled towards the end | 115 · 0.9 / 5.5 · 12,322 | 115 · 1.0 / 5.3 · 12,139 |
| `virtual-stack-fling` (`-r 3`) | 109 · 1.1 / 6.1 · 42,581 | 109 · 1.2 / 7.7 · 42,962 |
| `virtual-fling` | 107 · 1.3 / 5.7 · 9,209 | 107 · 1.4 / 5.2 · 8,920 |
| `collection-fling` | 68 · 3.2 / 14.7 · 2,452 | 68 · 3.3 / 14.4 · 2,714 |
| `core-virtual-stack-fling`: 10,000 Core cards (factory, recycled) in an `SkUiCoreScrollView` | — | 110 · 1.7 / 10.4 · 19,302 |

- **No change from the move:** every scenario is within noise of `devel` (the tool's 5% threshold and its run-to-run spread). One run of `virtual-stack-fling` had an 11.4 ms slowest frame; three alternating rounds put it at 7.7 against 6.1 ms, with the same frame rate and average.
- **The Core stack keeps up** at the SkUi stack's frame rate, allocating less than half as much over the same scroll (its cards are Core nodes, rebound without bindings).
- **Not run on the iPhone 8:** its provisioning profiles no longer list the Mac's signing certificate.

## Calendar on devices

`calendar-slide` (`scripts/bench.sh -t android|ios -S calendar-slide,carousel-swipe --baseline v1.14.0 -n 6`), 19 November 2026 on the 1.15 branch: a 420-tall `SkUiCalendar` with markers on every day (a dot, a bar and the caption "Off") and week numbers, moved to the next month every 400 ms with its slide. A slide re-records the calendar's one node on the UI thread every frame ([SkUiCalendar](controls/SkUiCalendar.md)). The S9 ran net10 (Mono), the iPhone 8 net11 (launched through Xcode 26.6's `mlaunch`).

| | Galaxy S9 1.14.0 | Galaxy S9 1.15 | iPhone 8 1.14.0 | iPhone 8 1.15 |
| --- | ---: | ---: | ---: | ---: |
| UI thread per frame, avg / max ms | 21.9 / **51.1** | 5.0 / 10.2 | 4.1 / 14.2 | 2.3 / 7.4 |
| Render thread per frame, avg / max ms | 3.0 / 6.8 | 4.2 / 7.4 | 1.4 / 3.3 | 2.2 / 6.1 |
| Frames per second over the motion | 21 | 44 | 43 | 45 |
| Allocated over the motion | 25.9 MB | 0.64 MB | 17.5 MB | 0.53 MB |

- **Every frame of a slide fits a 60 Hz frame on both phones in 1.15.** 44 frames per second is what the scenario can show: a slide fills 280 ms of each 400 ms (60 × 0.7 = 42; the carousel's longer animation shows 49–52 in the same scenario). So slides stay on the UI thread ([1.15 plan, B1](archive/ImplementationPlan-1.15.md#b1-render-thread-page-slides-conditional)).
- **What 1.14 paid for:** marker captions laid out again in every frame, and a caption that shrinks to fit (the S9's font made "Off" overflow) fitted again in every cell, since cells of a grid differ in width by float rounding. At 1.15 the calendar's drawing allocates nothing per frame; what is left is the new picture each frame and the work of a page change (a new title, a new month's day styles).
- **The render thread takes 1 ms more per frame at 1.15 on both phones** (playing the recorded calendar back). Within the budget; not investigated yet.

## Reproducing

Both stress pages are in the demo app (`MauiSkiaUiDemo`): **Stress** (the 1,000-button grid) and **Effects stress** (the card list, with **Matrix** in the toolbar for every effect). Run a Release build. Scripted runs start a page and print one `data` line per round (key=value, ms) to the console:

```bash
# Android (adb): intent extras become environment variables
adb shell am start -n com.rkdevel.mauiskiauidemo/crc64ae2d351589396129.MainActivity \
    -e SKUI_DEMO_ROUTE effects-stress -e SKUI_EFFECTS_STRESS matrix -e SKUI_EFFECTS_STRESS_LAYER skui
adb logcat -s DOTNET | grep '\[EffectsStress\] data'

# iOS 16 and older (mlaunch); iOS 17+: xcrun devicectl device process launch --environment-variables
mlaunch --launchdev MauiSkiaUiDemo.app --devname <udid> --wait-for-exit:true --setenv=SKUI_EXIT_WHEN_DONE=1 \
    --setenv=SKUI_DEMO_ROUTE=stress --setenv=SKUI_STRESS=run --setenv=SKUI_STRESS_LAYER=core \
    --setenv=SKUI_STRESS_ROUNDS=4 --setenv=SKUI_STRESS_SCROLL=1
```

The vector icon numbers come from the bench app: `scripts/bench.sh -t android -S skui-icons-svg,skui-icons-png,skui-icons-font`, and `core-icons-*`, `icon-load-*`; `icon-first-*` with `-n 1 -w 0`, alone, once per launch. An iPhone on iOS 16 may need `SKUI_MLAUNCH_SDKROOT` ([Benchmarks.md](design/Benchmarks.md#running)).

| Variable | Values |
| --- | --- |
| `SKUI_DEMO_ROUTE` | `stress`, `effects-stress` |
| `SKUI_STRESS=run` | Stress page: `SKUI_STRESS_LAYER` (`skui`, `core`, `native`), `SKUI_STRESS_ROUNDS` (3), `SKUI_STRESS_COUNT` (1000), `SKUI_STRESS_ANIMATE=1`, `SKUI_STRESS_HW=0`, `SKUI_STRESS_SCROLL=1` |
| `SKUI_EFFECTS_STRESS=matrix` / `repeat` | Effects stress page: `SKUI_EFFECTS_STRESS_LAYER`, `SKUI_EFFECTS_STRESS_COUNT` (400), `SKUI_EFFECTS_STRESS_HW=0`, `SKUI_EFFECTS_STRESS_SCROLL=ui`; `repeat` scrolls `SKUI_EFFECTS_STRESS_EFFECTS` (e.g. `Spinner,Clip`) `SKUI_EFFECTS_STRESS_REPEAT` times |
| `SKUI_EXIT_WHEN_DONE=1` | Quit after the results (for launchers that wait for the app to exit) |

Debug builds also report per-frame phases (apply, draw, flush, present), garbage collections and shadow rasterizations for the slowest frames ([RenderingPipeline.md](design/RenderingPipeline.md#frame-trace-diagnostics-builds)). For before / after comparisons of a change, use the benchmark runner ([Benchmarks.md](design/Benchmarks.md)).
