# Findings from the MAUI Gallery side-by-side spike, November 2026

A record of what putting SkiaUi next to native MAUI controls in the .NET MAUI Gallery showed, with the fixes SkiaUi needs
and the ideas the SkiaUi demo can take from the gallery. Written on 29 November 2026 against SkiaUi.Maui 1.18.0. It is
input for the [roadmap](Roadmap.md): an agent or maintainer decides which items go into which release, and records the
decision there or in a release plan. The statuses below are those of the PR that acted on it ([#156](https://github.com/rafalka/MauiSkiaUi/pull/156), 30 November 2026, decision D14 of the [1.19 plan](../archive/ImplementationPlan-1.19.md)); later progress is tracked there and in the roadmap, not here.

## Context

The gallery fork ([rafalka/skiaui-maui-gallery](https://github.com/rafalka/skiaui-maui-gallery), branch `skiaui-spike`,
notes in its `docs/skiaui-spike.md`) shows a drawn twin next to each native sample on 34 pages (about 110 examples):
basic input, collections, layouts, pickers, status, text and graphics. Twins bind to the same option controls as the
native sample, share its view model and follow the native control two-way, so every difference between the two sides is
visible on screen. Each example was compared in screenshots on Mac Catalyst (DevFlow element screenshots); the first three
pages were also checked on the iOS 27.2 simulator and an Android 37 emulator. Windows was not run.

The Mac used for the checks has the locale `en_US@rg=plzzzz` (English, region Poland), which is what exposed G3.

## Summary

Two bugs were found and fixed on the branch `apple-text-size-and-shaped-roots` (commit `d4555f2c`, in the changelog
under Unreleased). PR [#156](https://github.com/rafalka/MauiSkiaUi/pull/156) then fixed G3, G6, G7, G11 and G12 and added
headless tests for G13 (1.19 steps A4 to A6); G4 and G9 are planned in 1.19's phase C and 1.20's phase 0 (moved from 1.19 on 1 December 2026), and G5, G8 and G10 went to
the roadmap's backlog. Most items were parity details that a MAUI app moving to SkiaUi runs into on its first screen:
dates in the wrong format, a slider thumb in the wrong color, a selection mode that does not bind.

### Priorities

| Priority | ID | Item | Kind | Size | Status |
| --- | --- | --- | --- | --- | --- |
| P0 | G1 | iOS / Mac default text size 14 pt, as MAUI | Bug | S | Fixed on branch |
| P0 | G2 | Rounded roots drew square (surface cleared with the root's color) | Bug | S | Fixed on branch |
| P1 | G3 | Date and time text ignores the Apple region override and 24-hour setting | Bug | M | Fixed on branch (1.19 A4) |
| P1 | G4 | `null` colors rejected (24 properties, not 18); defaults not taken from the look | Parity | M | Planned (1.19 C1) |
| P1 | G5 | `SkUiCollectionView.SelectionMode` / `SelectionChanged` don't take MAUI's types | Parity | S to M | Held for 2.0; 1.x converter on the backlog |
| P2 | G6 | `RotationX` / `RotationY` not drawn on views | Parity | S | Fixed on branch (1.19 A5) |
| P2 | G7 | No stack whose `Orientation` changes at run time | Parity | S to M | Fixed on branch (1.19 A6) |
| P2 | G8 | Empty optional date or time shows an empty field | Parity | S | Checked in MAUI's source (1.21 P2): MAUI shows an empty field too; documented, no change |
| P2 | G9 | Look details: Mac entry chrome, Android accent and label color | Look | S each | Planned (1.19 C3, 1.20 phase 0) |
| P2 | G10 | Descendants' shadows are cut at the surface edge | Design | M | Backlog (design question) |
| P3 | G11 | Migration audit script can't read .NET 11 XAML without `xmlns` | Tooling | S | Fixed on branch |
| P3 | G12 | DevFlow extension asset fails the trim analyzer (IL2070) | Tooling | S | Fixed on branch |
| P3 | G13 | Two square-corner cases not re-checked after G2 | Verification | S | Headless tests added; gallery re-check open (1.20 phase 0) |
| P1 | D1 to D7 | Demo ideas from the gallery | Demo | S to M | Backlog; D7 done with A4 |

Sizes follow the release plans: S is one step, M is a few steps in one release, L is a release of its own.

Already planned, so not proposed again here: color schemes per tree, scheme defaults resolved when painting, following
the OS accent ([1.19 plan, phase C](../archive/ImplementationPlan-1.19.md)). G4 and G9 build on that phase and should be scheduled
with or after it.

## Fixed on the branch (G1, G2)

### G1: iOS and Mac default text size

- **Problem:** drawn text that sets no font size was about 1.2 times as large as native text. Measured on the gallery's
  Label page (Mac Catalyst): a two-line label was 34 high native and 40 drawn; a span label 51 and 60. With a font size
  set, both sides matched (155.5 × 24 against 155.2 × 23.6). The iOS simulator gave the same native numbers (two lines
  33.7 high).
- **Cause:** `IosSkUiLook.DefaultFontSize` was 17 (UIKit's body text style, which a `UILabel` uses), and `MacSkUiLook`
  inherits it. MAUI's native controls use 14 pt (`UIFont.SystemFontSize`) when no size is set. `-apple-system-body` in a
  native HTML label does give 17 (42.3 high for two lines), which is how the 17 got in.
- **Fix:** `IosSkUiLook.DefaultFontSize` is 14 (`MauiSkiaUi/Look/IosSkUiLook.cs`), tests in
  `PlatformLookTextTests`. Verified in the gallery with a locally packed 1.18.1: the labels measure 33 / 49.5 against
  native 34 / 51.
- **Note for the roadmap:** a visible change for apps that relied on the 17 pt default. It is a fix (MAUI parity), listed
  under Fixes; no API changes.
- **Not checked:** whether buttons, entries, pickers and steppers also match MAUI's 14 pt on iOS (only labels were
  measured; MAUI's `FontManager` default suggests they do). Worth a device test per control.

### G2: rounded roots drew square

- **Problem:** a drawn view that is the root of its surface and has an opaque background drew with square corners: a
  `SkUiButton` with `BackgroundColor` and `CornerRadius="22"` (the gallery's Styled button), a round `SkUiImageButton`, a
  `SkUiBorder` with a `Shadow`. The default look's buttons were not affected: they fill through `FillColor`, which does not
  count as a background.
- **Cause:** `SkUiView.SurfaceClearColor` cleared the surface with the root's opaque background color before the root
  drew, so the root's rounded fill sat on a rectangle of the same color.
- **Fix:** the surface is cleared with the color only when the root's fill covers its whole rectangle (its
  `CreateShadowOutline` is that rectangle) and it sets no `Clip` (`MauiSkiaUi/SkUiView.cs`). Tests in
  `SurfaceResizeTests` (a rounded button root, a rounded box root, a clipped root, the Mac look); the first three fail
  without the fix.
- **Cost:** `SurfaceClearColor` now builds the root's shadow outline (a small `SKPath`) on frames where the root has an
  opaque background. Worth a look in the frame benchmarks; caching the result per size and background is easy if it shows.

## Bugs and parity

G3, G6 and G7 were fixed on the branch (1.19 steps A4 to A6), G4 and G9 are planned in 1.19, G5, G8 and G10 are on the backlog. The sections keep the findings as written; how each was done is in the [1.19 plan](../archive/ImplementationPlan-1.19.md) (D14).

### G3: date and time text ignores the Apple region override and 24-hour setting

- **Problem:** the drawn date and time pickers show `11/29/2026` and `9:30 AM` where the native pickers on the same Mac
  show `29/11/2026` and `09:30`.
- **Cause:** `SkUiDateTimeModel.FieldText` (`MauiSkiaUi/Helpers/SkUiDateTimeModel.cs`) formats with
  `CultureInfo.CurrentCulture`, which is correct in itself. But on Apple platforms .NET builds that culture from the
  locale's language and region only: `en_US@rg=plzzzz` becomes `en-US`, and the region override (`@rg=`, set in System
  Settings when the region differs from the language's) is ignored. Apple's own formatters, which the native picker uses,
  honor it. The same goes for the system's 24-hour time setting, which overrides the locale's pattern in `NSDateFormatter`
  and is invisible to .NET.
- **Proposed change:** for the culture-dependent standard formats (`"d"`, `"D"`, `"t"`, `"T"`, and `WheelFormat` left
  `null`), format through the platform on iOS and Mac Catalyst: `NSDateFormatter` with `DateStyle` / `TimeStyle` and
  `NSLocale.CurrentLocale` (the field), and its `dateFormat(fromTemplate:)` patterns for the wheels' order and 12 / 24
  hours. Custom formats (`"dd MMM yyyy"`) stay .NET's. MAUI's iOS date picker special-cases its default formats in the
  same way (to confirm in MAUI's `DatePickerExtensions` / `TimePickerExtensions` before relying on it).
- **Other platforms, to check:** Android has a separate 24-hour setting (`DateFormat.is24HourFormat`) that the native time
  picker honors and .NET does not. Windows: .NET applies the user's format overrides (`UseUserOverride`), so it should
  already match.
- **Also affected, to check:** the calendar's first day of week (`SkUiCalendarModel.WeekCulture` uses `CurrentCulture`),
  the date range picker's text, `SkUiDateTimePicker`.
- **Tests:** headless tests can only cover the selection between .NET and the platform formatter (a seam for the
  formatter); the formats themselves need device tests with the region override set (`defaults write -g AppleLocale`
  on the simulator) and with 24-hour time on and off.

### G4: `null` colors and look defaults

- **Problem:** 18 color properties reject `null` with an "invalid value" warning (`validateValue: SkUiValidate.NotNull`),
  where MAUI treats `null` as "the platform's default". A twin bound to the same color option as the native control (a
  swatch picker whose "default" entry is `null`) keeps its old color and logs a warning. The defaults themselves are
  also not taken from the look: `SkUiSlider.ThumbColor` defaults to `SkUiColors.Accent` in every look, though
  `IosSkUiLook` documents iOS 26's thumb as white (the gallery's iOS and Mac twins show an accent-colored thumb where
  UIKit's is white).
- **The 18 properties:** `SkUiAvatarView.BorderColor`, `SkUiDragger.GripColor`, `SkUiDragger.LineColor`,
  `SkUiImageButton.BorderColor`, `SkUiIndicatorView.IndicatorColor`, `SkUiIndicatorView.SelectedIndicatorColor`,
  `SkUiLabel.BorderColor`, `SkUiLabel.TextColor`, `SkUiProgressBar.ProgressColor`, `SkUiProgressBar.TrackColor`,
  `SkUiProgressRing.ProgressColor`, `SkUiProgressRing.TrackColor`, `SkUiRadioButton.BorderColor`,
  `SkUiSlider.MaximumTrackColor`, `SkUiSlider.MinimumTrackColor`, `SkUiSlider.ThumbColor`, `SkUiStackedBar.TrackColor`,
  `SkUiSwitch.ThumbColor` (found with a search for `typeof(Color)` next to `SkUiValidate.NotNull` under `Controls/`;
  Core has its own setters to check).
- **Proposed change:** `null` means "the look's default", resolved when painting, as MAUI does. That is the same
  mechanism as the 1.19 plan's "scheme defaults resolved when painting" (phase C), so do it there or right after: those
  properties stop snapshotting `SkUiColors.Accent` in a `defaultValueCreator`, accept `null`, and the painter asks the
  look and scheme. Then give the looks their own defaults where the platforms differ (iOS / Mac slider thumb white, the
  switch thumb, the progress track).
- **Compatibility:** reading the property back gives `null` instead of the accent color. That changes what the getter
  returns, so decide whether it counts as breaking (MAUI's getters return `null` too, which argues for doing it).
- **Tests:** per property, `null` is accepted without a warning and paints the look's color; a reflection test over every
  `Color` bindable property, like the enum validation test from 1.19 step A2, keeps new properties in line.

### G5: collection view selection types

- **Problem:** `SkUiCollectionView.SelectionMode` is `SkUiSelectionMode` and `SelectionChanged` passes
  `SkUiSelectionChangedEventArgs` (`MauiSkiaUi/Controls/Virtualization/SkUiCollectionViewEventArgs.cs`,
  `SkUiCollectionView.Selection.cs`). XAML with literal values works (the names match), but a binding to a MAUI
  `SelectionMode` value fails, and a handler written for MAUI's `SelectionChangedEventArgs` doesn't attach. Every gallery
  twin with a selection needed its own handler.
- **Proposed change, to evaluate:**
  - Derive `SkUiSelectionChangedEventArgs` from MAUI's `SelectionChangedEventArgs` (if its constructor is public and the
    class is not sealed in MAUI 10 and 11). A MAUI handler `(object, SelectionChangedEventArgs)` then converts to the
    event's delegate by parameter contravariance, in C# and in XAML.
  - Accept MAUI's `SelectionMode` in bindings: a value converter on the property or a coercion that maps
    `None` / `Single` / `Multiple` (`SingleDeselect` stays SkiaUi's own).
  - Same question for the other MAUI-shaped events with SkiaUi argument types (the migration guide's map should say which
    ones differ).
- **Tests:** a MAUI-typed handler attaches and receives the change; a binding from a MAUI `SelectionMode` source sets the
  mode.

### G6: 3D rotation of views

- **Problem:** `RotationX` / `RotationY` on a drawn view have no effect (the gallery's Transforms page tilts the native
  card; the drawn one stays flat). `Rotation`, scale, translation and anchors are drawn.
- **Cause:** the renderer already supports a perspective tilt (`SkUiRenderProps.RotationX` / `RotationY` /
  `CameraDistance`, used by the carousel's transforms), but `SkUiView.GetRenderProps`
  (`MauiSkiaUi/SkUiView.cs`, next to `props.Rotation = (float)Rotation`) doesn't copy the view's `RotationX` /
  `RotationY`, and the property-changed switch doesn't request a frame for them.
- **Proposed change:** copy both, request a frame when they change (as for `Rotation`), and decide the camera distance
  (compare with MAUI's native tilt on each platform and match it visually). Then hit testing under a tilt: map the point through the
  inverse matrix or document that taps use the untilted rectangle. Core: `SkUiCoreNode` has `_rotation` only; add the
  pair there too for parity.
- **Tests:** render tests of a tilted view (the edge farther from the eye is shorter), a frame requested on change.

### G7: stack orientation at run time

- **Problem:** MAUI's `StackLayout` changes direction when `Orientation` changes. SkiaUi maps `StackLayout` to the fixed
  `SkUiVerticalStackLayout` / `SkUiHorizontalStackLayout` ([Migration.md](../Migration.md)), so a page that switches
  orientation (the gallery's StackLayout orientation example) has no drawn equivalent.
- **Proposed change:** an `SkUiStackLayout` (and Core twin) with a bindable `Orientation`, built on the existing stack
  measure code; the migration map then says `StackLayout → SkUiStackLayout`. Animating the switch is out of scope.

### G8: empty optional date or time

- **Problem:** with a `null` value, the drawn picker shows an empty field; MAUI's native picker on iOS and Mac shows
  today's date (time: now) in the field.
- **Decide first:** MAUI 11's nullable `Date` / `Time` may intend an empty field, and the native behavior may differ per
  platform. Check what MAUI 11 does on each platform, then either match it or document SkiaUi's choice (a placeholder
  property is the likely answer).
- **Outcome (1.21 P2, 14 December 2026):** MAUI's own source (main and `release/10.0.1xx`) shows an empty field for a
  `null` `Date` or `Time` on iOS, Mac Catalyst, Android and Windows (`Text = string.Empty`, WinUI's `Date = null` /
  `SelectedTime = null`), with no placeholder member; only the hidden native wheel starts at today or midnight. Its
  defaults are today and 00:00, as SkiaUi's. So the drawn pickers already match, and add `Placeholder`; the gallery's
  "today" was a twin whose value was not `null`. No `NullValueDisplay` setting (D7's other branch); the migration guide
  says so. A look on the four platforms joins the verification backlog.

### G9: look details

Seen in the gallery's screenshots; each needs a device check against the native control before changing the look.

- **Mac entry:** `MacSkUiLook` draws a bordered field; the native Mac Catalyst entry (iPad idiom, scaled to 77%) has a
  dark fill and no border in dark mode.
- **Android accent:** the drawn accent is Material purple; the native controls take the app theme's `colorPrimary`.
  Covered by the 1.19 plan's "following the platform accent" if that reads the app theme, not only the OS's dynamic
  color; check and extend.
- **Android label color:** native labels are gray (the theme's `textColorPrimary` / secondary), drawn ones black.

### G10: shadows cut at the surface edge

- **Problem:** a drawn view's shadow is cut off where its surface ends. In the gallery, once twins were put under a
  transparent root (the workaround for G2), the Shadows page's card shadow was clipped to the card's size until the
  root got padding (with a negative margin to keep the layout).
- **To investigate:** whether a surface leaves room for its root's own shadow (and for descendants' shadows reaching past
  it), and if not, whether it should (grow the native view by the shadow's extent and offset the drawing, as native shadows
  draw outside the view's bounds on iOS). Touches hit testing and layout of the native container, so it is a design
  question first.

## Tooling and verification

G11 and G12 were fixed on the branch; G13 has headless tests and waits for the gallery's re-check.

### G11: migration audit script and .NET 11 XAML

- **Problem:** `plugins/skiaui-migration/skills/skiaui-audit/scripts/audit_maui_app.py` parses XAML with a
  namespace-aware SAX parser (`parse()`), which fails on .NET 11 XAML that uses implicit namespaces (no `xmlns`
  declarations; `x:` prefixes unbound). The gallery could not be audited.
- **Proposed change:** on an unbound-prefix error, parse again with the MAUI default namespace and `x:` declared on the
  root (or inject them before parsing); report that implicit namespaces were assumed. Add a .NET 11 sample to the script's
  tests.

### G12: DevFlow extension and the trim analyzer

- **Problem:** `plugins/skiaui-devflow/skills/skiaui-devflow/assets/SkiaUiDevFlowExtension.cs` reads `Text` by reflection
  (`GetProperty`), which raises IL2070 in apps that run the trim analyzer in Debug builds (warnings as errors in the
  gallery). The gallery added `#pragma warning disable IL2070` with a comment.
- **Proposed change:** ship the asset with the pragma and its comment (the file is Debug-only), or annotate the lookup
  (`DynamicallyAccessedMembers`) so no suppression is needed. Also note in [DevFlow.md](../DevFlow.md) that the DevFlow
  agent (0.1.0-preview.13) gives each CLI call a mutation lease of about 10 seconds, so scripts that drive the app need to
  retry refused calls.

### G13: square corners to re-check

The gallery's earlier notes also listed `SkUiBox.CornerRadius` with a brush set in code, and a `SkUiBorder` whose
`StrokeShape` is a shared `RoundRectangle` resource, as drawing square. Both were roots with an opaque fill, so G2 likely
explains them, but they were not captured again after the fix. Check them (in the gallery: the Brushes page's solid box, whose brush
`BrushesPage.xaml.cs` sets in code, and the `SkiaSubtlePanel` borders) once G2 is in a package.

### Device coverage

- iOS and Android were checked for the gallery's first three pages only; the other 31 pages need a pass on both.
- Windows was not run (the gallery has a hosted Windows crawl: its `.github/workflows/windows-ui.yml`).

## Gallery workarounds to remove after the release

The gallery works around G1 and G2 on 1.18.0. When the release with them ships:

- Delete `src/MauiGallery/Services/GallerySkiaUiLooks.cs` (`GalleryIosSkUiLook`, `GalleryMacSkUiLook` with
  `DefaultFontSize` 14) and `SkiaUiLooks.Gallery`.
- In `ControlExample.OnSkiaExampleChanged`, put the twin in `SkiaStageHost` directly instead of in a transparent
  `SkUiContentView` with 32 of padding and a negative margin (keep the padding idea only if G10 ends with "no").

## Ideas for the SkiaUi demo

The demo already compares a drawn control with its native counterpart (`ComponentDemoPage`) and shows every look side by
side with native controls (`LooksSideBySidePage`). These are what the gallery adds and the demo lacks. Paths are in the
gallery fork.

| ID | Idea | Why | Size |
| --- | --- | --- | --- |
| D1 | Code for each example, MAUI and SkiaUi tabs | Shows the migration as a code change; the most useful thing for someone deciding to switch | M |
| D2 | Twins that follow each other, with an event log | Shows behavior parity, not only looks | S to M |
| D3 | Default / Styled switch | Shows MAUI styles and visual states applying to drawn controls | S |
| D4 | Small examples with options, several per control | Easier to read and to link to than one large page | M |
| D5 | "Same code, every platform" live tiles | One snippet drawn in every look, next to the code | S |
| D6 | Screenshot comparison of drawn and native as a regression check | Catches G1 / G2-like changes before a release | M |
| D7 | Locale and text-size switches on the comparison pages | Brings out G3-like bugs on purpose | S |

- **D1, code tabs:** the gallery's `CodeViewer` shows a `.SkiaUi` snippet next to each MAUI snippet
  (`ButtonBasic.xaml.txt` and `ButtonBasic.SkiaUi.xaml.txt`), with placeholders that take the example's current option
  values (`$(Text)`), so the copied code matches what is on screen. Snippet lookup: `SnippetNames` in
  `MauiGallery.Core/Snippets`. In the demo, the SkiaUi snippet could be generated from the MAUI one by the migration
  plugin's own rules, which also tests those rules.
- **D2, linked twins:** `Features/Samples/TwinSync.cs` copies a change from one side to the other inside the event handler
  and marks it, so only the side the user changed logs its event (output from the drawn side starts with "SkiaUi").
  Simple values use a `Mode=TwoWay` binding to the native control instead.
- **D3, Default / Styled:** `SampleStyles.xaml` has the same implicit styles for native controls and their `SkUi*`
  counterparts (fonts, colors, corner radius, padding, visual states for Disabled); the switch swaps the resource
  dictionary on both stage hosts. G2 was found this way.
- **D4, examples with options:** `ControlExample` (title, description, sample, drawn twin, options panel, code) on short
  pages; the option controls drive both sides through bindings.
- **D5, live tiles:** `PlatformShowcase` draws the page's first example once per platform look (`SkUiView.Look` set per
  tile), under the code. Today the tiles draw every look in the current color scheme; per-tree schemes (1.19 phase C)
  would let each tile use its platform's colors.
- **D6, screenshot comparison:** the gallery captured each example's native and drawn panes with
  `maui devflow ui screenshot --id <element>` (the stage's grandparent element, found by AutomationId
  `stage-skia-sample`). Turning that into a check: per example, measure both panes' text bounds and compare sizes within
  a tolerance, and keep reference images per look to diff across releases. The measurements that found G1 were bounds
  from `maui devflow ui query --fields bounds`, which is cheaper and more stable than image diffs.
- **D7, locale and text size:** a switch for the formatting culture and for the system text size on the comparison pages
  would have shown G3 without a Mac set to a region override.
