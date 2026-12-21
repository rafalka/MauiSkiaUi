# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

SkiaUi (NuGet `SkiaUi.Maui`, namespace `MauiSkiaUi`) is a .NET MAUI library that draws UI with SkiaSharp on one surface per host instead of one platform view per control. User-facing overview: [README.md](README.md); contributor guide (solution layout, CI, adding a control): [Development.md](Development.md); architecture: [docs/design/Architecture.md](docs/design/Architecture.md); every doc: [docs/README.md](docs/README.md).

## Definition of Done

Never report a step, phase, or fix as done or working until you have verified it at runtime: on a device or simulator, with a headless repro, or with a test that fails without the change. If verification is blocked (for example, no simulator access or a locked phone), say the step is UNVERIFIED and explain why. Do not call it done.

## Commands

```bash
dotnet build SkiaUi.slnx                                   # everything (needs the MAUI workload + platform SDKs)
dotnet build MauiSkiaUi/MauiSkiaUi.csproj -f net10.0       # fast library-only build (the tests run net10.0 and net11.0)
dotnet build MauiSkiaUiDemo -f net11.0-maccatalyst         # demo app; also samples/MauiSkiaUiSamples (net10 Apple heads: from net10/)

dotnet test tests/MauiSkiaUi.Tests/MauiSkiaUi.Tests.csproj                                     # headless suite (~10 s)
dotnet test tests/MauiSkiaUi.Tests/MauiSkiaUi.Tests.csproj --filter "FullyQualifiedName~LabelShrinkToFitTests"
dotnet test tests/MauiSkiaUi.Tests/MauiSkiaUi.Tests.csproj --filter "FullyQualifiedName~ClassName.MethodName"

scripts/bench.sh --baseline HEAD             # headless perf: working tree vs last commit (prints a verdict table)
scripts/bench.sh --baseline HEAD -n 10 -r 3 -S core-labels,skui-labels   # more samples, chosen scenarios
scripts/bench.sh --baseline HEAD --quiet-gc  # no GC inside iterations: separates code-path changes from GC timing
scripts/bench.sh --list                      # scenario catalog (benchmarks/Scenarios/Scenarios.cs)

./run_demo.sh                                # build and run the demo on this Mac; ./run_demo.sh "iPhone 18 Pro", -p android, -l (scripts/run_demo.sh)
scripts/device_verify.sh -l                  # pick a device/simulator, launch the demo, print a checklist
scripts/device_tests.sh                      # memory-leak scenarios on a device (tests/MauiSkiaUi.DeviceTests)
scripts/page_tour.sh                         # Windows: open every demo/samples page (SKUI_TOUR=1), report exceptions
```

Toolchain is pinned: .NET SDK 11.0.100 ([global.json](global.json)) builds both lines, net10 (MAUI 10.0.130) and net11 (MAUI 11.0.20), with Xcode 27.2; `-p:SkUiNet=10` or `11` builds one line; SDK 10 builds net10 only, by itself. [net10/](net10/README.md) holds a `global.json` for SDK 10 and `SkiaUi.Net10.slnx` (generated from `SkiaUi.slnx` by `scripts/net10_solution.py`) to work on the .NET 10 line. MAUI, Community Toolkit and SkiaSharp (4.159.0) versions are per-TFM pins in [Directory.Build.props](Directory.Build.props) (also the product `Version`); plan: [ImplementationPlan-1.11.md](docs/archive/ImplementationPlan-1.11.md). The library is `IsAotCompatible`: trim/AOT analyzer warnings fail its build, and the build is expected to have 0 warnings.

## Token hygiene

- `artifacts/` (gitignored, GBs) holds bench worktrees with full source copies; never search or read it (`.claude/settings.json` denies Read there). Exclude it from `grep`/`find` (`--exclude-dir=artifacts`, `rg` respects `.gitignore`).
- Never read the big docs whole: [CHANGELOG.md](CHANGELOG.md) (~145 KB; the release tooling parses it, so it stays one file), [Testing.md](docs/design/Testing.md), [ScrollingAndCollectionViews.md](docs/design/ScrollingAndCollectionViews.md), [TextInput.md](docs/design/TextInput.md), and the archived plan and checklists in `docs/archive/`. `grep -n` for the section, then `sed -n 'a,bp'`; the changelog's `## Unreleased` is at the top (first ~20 lines).
- Keep build/test output short: `dotnet build -v q -clp:ErrorsOnly`, `dotnet test --logger "console;verbosity=minimal"`; on failure, re-run only the failing test.
- Broad "where is X" sweeps go to the Explore subagent, not the main context.

## Architecture

**Two layers, one tree.** `SkUiView` (a MAUI `View`, `SkUi*` controls: bindable properties, XAML, styles, MAUI layout managers) and `SkUiCoreNode` (plain CLR objects, `SkUiCore*`: fluent `Set*` + `INotifyPropertyChanged`, no `BindableObject`). `SkUiCoreHost` hosts a Core tree inside the SkUi tree. Most controls exist on both layers and share one engine (text, shapes, toggles, scrolling, images); keep them at parity when changing one. Only the surface root (`SkUiContentView` / `SkUiLayout` with `SkUiViewHandler`) has a platform view; hosted nodes have logical MAUI parents but no handlers. Native views are hosted as overlays through `SkUiMauiContentView`.

**Layout** uses MAUI's measure/arrange contract and layout managers (`GridLayoutManager`, stack managers, …), not Flutter-style constraints, so `SkUi*` can replace MAUI controls by changing the XAML prefix. Measure results are cached per constraint (`SkUiView.MeasureOverride`, `SkUiCoreNode.Measure`); controls implement `MeasureContent`.

**Rendering is retained and split across threads** ([docs/design/RenderingPipeline.md](docs/design/RenderingPipeline.md)):
- UI thread: tree changes, layout, and *recording* each dirty node's content into its own `SKPicture` (`SkUiRenderRecorder`), plus composite-time properties (`SkUiRenderProps`: offset, transforms, opacity, clip paths, shadow, scroll offset). Both layers implement `ISkUiRenderable`; invalidation is `SkUiRenderDirty` (Content / Props / Children) propagated once per frame to the root.
- A frame is committed as an `SkUiRenderBatch`; `SkUiCompositor` applies it and composites on the render thread (Metal thread on Apple, GL thread on Android; UI thread for software surfaces/Windows). `SkUiFrameRenderer` drives both halves and is what headless tests and benchmarks use directly.
- Render-thread animations (`AnimateAsync`, flings, indeterminate progress) change composite-time props without re-recording. What changes every frame with the shared clock (a shimmer's wave) is an `SkUiRenderDrawable` the compositor draws itself; the engine stays generic (no control-specific code).
- **Native object ownership:** objects committed in `SkUiRenderProps` (clip paths, shadow outline/style, drawables) are disposed by the compositor when a commit replaces them or the render node goes; the UI side never disposes them, and on reset (`SkUiRenderInvalidation.ResetSubtree` → `ISkUiRenderable.ReleaseDrawingResources`, run when a subtree leaves its drawn parent or the surface is torn down) it forgets them and disposes what only recording used (text blobs, rounded clips, border outlines). Fonts and the text paint are shared (`SkUiTextResources`); nothing should be left to the finalizer.

**Text** is one engine for both label layers ([docs/controls/SkUiLabel.md](docs/controls/SkUiLabel.md)): `SkUiTextLayout` (plain text; HarfBuzz shaping with a simple Latin fast path, bidi, font fallback, wrap/truncation, custom `SkUiTextLineBreaker`s, cached lines keyed by `SkUiTextStyle` + width), `SkUiRichTextLayout` (spans and HTML via `SkUiHtml`), `SkUiShaping`, and `SkUiTextFit` (shrink / tighten / grow to fit; fitted text is laid out at base size and drawn with a canvas scale). `SkUiLabel` and `SkUiCoreLabel` hold parallel state and build the same `SkUiTextStyle`; buttons derive from the labels.

**Other shared mechanisms:** a per-pointer gesture arena (`MauiSkiaUi/Gestures`, [EventMechanism.md](docs/design/EventMechanism.md)); the look (`SkUiLook` / `DefaultSkUiLook`: sizes, chrome, transitions) and `SkUiColorScheme` drive defaults on both layers; one image loader and LRU cache for both layers (`MauiSkiaUi/Imaging`); a lazily built semantics tree per surface for accessibility (`MauiSkiaUi/Accessibility`); weak subscriptions to long-lived sources via `SkUiWeakListener` / `SkUiWeakEvent`.

## Code style

Follow JetBrains ReSharper's default C# code style and inspections. In particular:

- **Naming:** private instance fields and private static (non-readonly) fields `_camelCase`; `static readonly` fields and constants `PascalCase` (`private static readonly SkUiWeakEvent Changed = new();`, not `_changed`); locals and parameters `camelCase`. Some older `static readonly` fields still start with `_`; don't copy them.
- **`var`** for local variable declarations.
- **`field` keyword** (C# 14) in properties whose backing field only the accessors use, instead of a separate private field.
- **Floating point:** compare computed values with a tolerance, `Math.Abs(a - b) < Tolerance` with a named `const` (as `SkUiWrapEngine.Tolerance`, `SkUiTextFit.HeightTolerance`), never `==` (ReSharper's "possible loss of precision" / float equality inspection). Exact `==` stays where it is the point: a setter's "did the value change" early-out, cache keys, and sentinel values (`scale == 1`); say so in a comment when it is not obvious.

## Conventions

- **Property pattern (SkUi layer):** each `BindableProperty` has a `validateValue` from `SkUiValidate` (invalid values are ignored with a warning, as MAUI does; enums use `Defined<TEnum>` / `Flags<TEnum>` with `ThrowIfNotDefined` / `ThrowIfNotFlags` in both layers' setters, guarded by `EnumValidationTests`), a fluent `SetX` that throws on invalid input and assigns the property, and a change callback that copies the value into a field the layout/paint code reads. A value the control writes to its own property (user input, a clamp, a derived sync) goes through `WriteBack` (handler specificity, as MAUI's `SetValueFromRenderer`), never a plain `SetValue` or the CLR setter, which would cut a one-way binding (issue #92); when a write's value is coerced, coerce it first (the skip compares before coercion). Ending a link the app set (the carousel letting go of an `IndicatorView` another carousel took) is a plain set, not `WriteBack`: a handler value would sit on top of the app's manual value, which comes back on the next write. `BindableProperty.Create*` takes the class's private static `BindableDeclaringType` (annotated with `SkUiBindable.DeclaringTypeMembers`) as `declaringType`, never `typeof(...)`: the trim analyzer expands a `typeof` into every member of the type at each call (~80 s per build before). Core: `SetX` validates, calls `SetProperty`, invalidates. CLR getters read the bindable store. Change callbacks can run before the constructor body (MAUI applies app-level implicit styles inside the base `View` constructor): state they use comes from field initializers or is created on first use, and constructor bodies never overwrite applied state (`StyledOr`, virtual defaults instead of setting properties); `ImplicitStyleTests` covers every drawn control.
- Strings that are shown and compared (action sheet choices, keys) are `const`s, also in samples; fixed `PropertyChangedEventArgs` / reset event args are `static readonly`, not allocated per raise.
- Allocation and per-frame cost matter (NFR-2: simple and correct first, then optimize hot paths to near-zero allocations). Check perf-sensitive changes with `scripts/bench.sh --baseline HEAD`; a single phase jumping while others drop is usually GC timing (re-check with `--quiet-gc`). New benchmark scenarios set newer options through `TrySet` / `TrySetOption` (reflection) so a `--baseline` build of an older commit still compiles.
- **Tests** are headless xUnit on real MAUI objects with offscreen Skia (`tests/MauiSkiaUi.Tests`, `InternalsVisibleTo`). Classes that load XAML at runtime (or construct controls that do) belong to `[Collection(RuntimeXamlCollection.Name)]`. Linux CI has no system fonts (text measures 0 wide, font images fail to load): text tests register the bundled Roboto Mono with `using var _ = SkUiTestHelpers.UseBundledFont();` and `FontFamily = SkUiTestHelpers.BundledFontFamily`, and tests that just need an image use PNG bytes (`ImageLoadingTests.Png`, `LeakImages`), never `FontImageSource`. Other CI differences (no dispatcher headless, Reduce Motion on devices, slow runners): [Testing.md](docs/design/Testing.md#writing-tests-for-ci). Leak scenarios live in `tests/Shared/MemoryLeaks` and run headless (`MemoryLeakTests`) and on devices.
- **When a feature ships:** add an entry under `## Unreleased` in [CHANGELOG.md](CHANGELOG.md) (`### New features` / `### Breaking changes` / `### Fixes` / `### Other`); update the control's page in [docs/controls/](docs/controls/README.md), the design doc it touches, and the status in [Roadmap.md](docs/design/Roadmap.md) / [Requirements.md](docs/design/Requirements.md); give controls a page in the demo's component gallery (`MauiSkiaUiDemo/ComponentPages`, next to the native MAUI control where one exists), and mark a page the release adds or changes with `ChangedIn` / `Changes` in `ComponentDemos.cs` (the demo opens on the release's pages). When MAUI parity or a gap changes, also update [docs/Migration.md](docs/Migration.md) and the migration skills in `plugins/skiaui-migration`. Parity never costs performance or architecture: where a MAUI API works against them, SkiaUi ships its own API plus a conversion path in those docs.
- Reference designs (consult, don't copy wholesale): .NET MAUI (the layout model and API parity), Open-Maui, Avalonia, Uno, DrawnUi (native overlays), SkiaSharp, and Flutter for paint / compositor ideas only; what each is consulted for is in [Requirements.md](docs/design/Requirements.md#reference-sources). Docs index: [docs/README.md](docs/README.md); [docs/archive/](docs/archive/README.md) is design history, never updated.

## PR Workflow

- Create feature and fix branches from `devel`, not from the current branch.
- Always fill in the repo's PR template ([.github/pull_request_template.md](.github/pull_request_template.md)) when opening a PR.
- Before opening a PR, run two independent review rounds. Fix every confirmed finding and add a regression test for each bug fixed.

## Device & Visual Testing

- Use the dev.skiaui DevFlow extension to drive and tap drawn controls. Do not fall back to raw adb taps. If a dev.skiaui DevFlow command you need is missing, suggest adding it.
- Before sending input or wheel events on Mac, bring the demo app window to the front and confirm it is the target window.
- For visual changes, take screenshots and check corners, clipping, selection highlight timing, and text fit before you report success.
