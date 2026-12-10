# SkiaUi 1.19 implementation plan: colors that follow the system, and badges

**Goal:** what 1.19 ships after it was cut down on 1 December 2026:

- **Parity and guards** (phase A, done 28–30 November 2026, in 1.19.0-Prerelease01): the MAUI 11 members still missing; validation of every enum property; a test that keeps the Core layer to [FR-C1](../design/Requirements.md#core-layer-fr-c); the gallery findings' date and time text, `RotationX` / `RotationY` and `SkUiStackLayout`.
- **Colors** (phase C; C1–C3 done 1 December 2026):
  - Scheme defaults resolved when painting, on both layers, so trees made before a dark-mode switch follow it.
  - Opt-in tracking of the OS theme; the platform accent and Android dynamic color; color schemes per tree.
- **Badges on any drawn view** (phase E, [issue #162](https://github.com/rafalka/MauiSkiaUi/issues/162)): a dot, a count or a short text at a corner or edge of any `SkUiView` or Core node, drawn outside the view's clips. Design: [Badges.md](../design/Badges.md).
- **Gallery findings** ([Review-Gallery-2026-11.md](../design/Review-Gallery-2026-11.md), added 30 November 2026): date and time text as the platform formats it, `RotationX` / `RotationY`, a stack whose orientation changes, `null` colors meaning the look's default, and the two fixes already made (MAUI's 14 pt default text on Apple, rounded surface roots).

**Moved to 1.20** on 1 December 2026 ([ImplementationPlan-1.20.md](ImplementationPlan-1.20.md)): the device pass (phase 0), range slider and rating (R), autocomplete (U), the pickers' tokens as chips (T), the virtual stack (L) and the sheet finished (S), with their decisions (D2–D4, D10–D12). They keep their numbers there.

**Status:** released in 1.19.0 (2 December 2026), with a fix in 1.19.1 (3 December 2026); what moved on is in the [1.20 plan](ImplementationPlan-1.20.md), and the device checks left open are on the [verification backlog](../design/Roadmap.md#verification-backlog). Before release: proposed 28 November 2026; the gallery findings (D14) added 30 November 2026; re-scoped to colors and badges on 1 December 2026 (D1, D15). The decisions below are to be agreed before their phase starts. Current state of each area: surveyed in the code on 28 November 2026, badges on 1 December 2026 (sizes and touch points under each phase).

## Decisions

- **D1 1.19 scope and cut lines** (re-scoped 1 December 2026).
  - **Scope:** phase A (done), phase C and phase E (badges).
  - **Cut line:** C4, per-tree schemes, moves to 1.20 if badges run long.
  - **Moved to 1.20:** phases 0, R, U, T, L and S. The release was larger than 1.17 or 1.18 with three cut lines; colors were nearly done and badges were asked for, so the rest moved as one block instead of piece by piece.
  - **Release:** `1.19.0`.
- **D2 Range slider and rating:** moved to [1.20](ImplementationPlan-1.20.md#decisions).
- **D3 Autocomplete:** moved to [1.20](ImplementationPlan-1.20.md#decisions).
- **D4 The pickers' tokens as input chips:** moved to [1.20](ImplementationPlan-1.20.md#decisions).
- **D5 MAUI 11 members.** Each item ships on both target frameworks where SkiaUi owns the API, and is net11-only where it bridges a MAUI 11 type:
  - **`SkUiBox.Fill`** (`Brush?`) and **`SkUiCoreBox.Fill`** (`Paint?`), on both frameworks. `Fill` wins over `Color` and `Background`, as in MAUI 11.
  - **`ReturnCommand` and `ReturnCommandParameter` on `SkUiEditor` and `SkUiCoreEditor`**, both frameworks, copying `SkUiEntry`'s. When it runs follows MAUI 11's `Editor`; step A1 reads MAUI's source first, since Return in an editor inserts a line.
  - **MAUI's `LongPressGestureRecognizer` on drawn views,** net11 only (`#if NET11_0_OR_GREATER` in `SkUiMauiGestures`, the library's first net11 condition):
    - Mapped onto `SkUiLongPressGestureRecognizer`: `MinimumPressDuration`, `AllowableMovement`, `NumberOfTouchesRequired` 1.
    - Raises `LongPressing` statuses and `LongPressed`. If MAUI keeps `SendLongPressed` internal, it is reached through `[UnsafeAccessor]`, as the pointer events already are.
  - **`CancellationToken` overloads** of SkiaUi's own `AnimateAsync` (both layers) and `SkUiViewAnimation.RunAsync`. MAUI's `FadeToAsync(…, token)` and the other extensions already work on drawn views (they set bindable properties), so parity here means SkiaUi's render-thread animations.
  - **`InvalidateStyle` / `InvalidateVisualStates`:** inherited already; tests that state copied into fields follows a style taken off and put back.
  - **Parity test:** the `Maui11Backlog` entries of `MauiApiParityTests` go away.
- **D6 Every enum property validates.**
  - **Helpers:** generic `SkUiValidate.Defined<TEnum>` and `SkUiValidate.Flags<TEnum>` (a mask of the defined flags).
  - **Scope:** the 46 enum bindable properties without a `validateValue` get one. Their fluent `SetX` on both layers throws on undefined values; the Core setters do the same.
  - **Not breaking:** an undefined enum value is a bug in the caller, so this is a behaviour change under `### Other`. MAUI's own controls take such values silently; ours now ignore them with a warning, as for every other invalid value.
  - **Guard:** the twin parity test already probes undefined values alike on both layers. A new reflection test fails for any enum bindable property without validation.
- **D7 The FR-C1 test.** It goes over the public and protected types of `MauiSkiaUi.Core` and the namespaces below it and checks two things:
  - Nothing but `SkUiCoreHost` (the bridge) derives from `BindableObject` or `Element`.
  - Every `Microsoft.Maui.Controls` type in a public or protected signature is on an allow-list with a reason.
    - **Values, enums and event args MAUI defines:** `FontAttributes`, `DataTemplate`, `StackOrientation`, `LayoutAlignment`, the scroll and snap enums, `PenLineCap`, `ValueChangedEventArgs`, … (allowed by FR-C1; one joins the list when the Core API first uses it).
    - **Classes that stretch FR-C1:** `ImageSource` (segment and tab icons), `Brush` (`SkUiCorePicker.SelectionBackground`), `Style` (`CalendarStyle` on the Core date pickers) and `Button.ButtonContentLayout`; the test found two more SkUi\* types that derive from Controls types: `SkUiPickerColumn` (`SkUiCoreMultiColumnPicker`'s columns, an `Element`) and `SkUiScrollView` (an `SkUiCoreScrollBar` constructor). They are allowed in 1.x; replacements go to [Held for 2.0](../design/Roadmap.md#held-for-20), as changing them breaks callers.
- **D8 Scheme defaults are resolved when painting, on both layers.**
  - **What changes:** a color whose default is a scheme token (21 copies in 13 Core files; 17 field initializers, 18 `defaultValueCreator`s and 3 `Default*Color` overrides on the SkUi\* layer) is stored as "not set" and read through `?? SkUiColors.X` where it is used. The refresh indicator and the scroll bar already do this.
  - **What callers see:**
    - **Getters:** they keep their non-null types and return the current scheme's color while the property is not set.
    - **`GetValue` on an unset SkUi\* color:** it now reports `null` instead of a snapshot. This is noted under `### Other`; the migration and color-scheme docs say so.
  - **Repaint triggers:**
    - A change to `SkUiColorScheme.Current` already invalidates every surface. The scheme's instance `Changed` event (a token changed in place) now does the same.
    - `ColorScheme.md`'s "snapshot at creation" note is replaced.
- **D9 Colors from the system** (built on D8; each part is opt-in):
  - **Following the OS theme:** `SkUiColorScheme.FollowSystemTheme = true` sets `Current` from the current look's `GetColorScheme(isDark)` whenever MAUI's `RequestedThemeChanged` fires, and once when set. Default `false`: today's apps decide themselves, and `ColorScheme.md`'s non-goal becomes this opt-in.
  - **Platform accent:** `SkUiPlatformColors.Accent` (nullable) reads Android 12+'s dynamic `system_accent1_*`, the Windows accent from `UISettings` and macOS' `controlAccentColor`; iOS has no system accent. It raises `Changed` when the system's changes. `SkUiColorScheme.UseSystemAccent = true` feeds it into `WithAccent` for the followed scheme. Platform schemes keep their own accents otherwise.
  - **Per-tree schemes (cut line inside phase C):** `SkUiView.ColorScheme` (bindable, inherited down the drawn tree) and `SkUiCoreNode.SetColorScheme`. They are scoped while painting with the machinery looks use per tree (`SkUiLookScope`, a thread-static scoped value, tree versions). `SkUiColors.X` reads the scoped scheme.
- **D10 The virtual stack:** moved to [1.20](ImplementationPlan-1.20.md#decisions).
- **D11 The sheet finished:** moved to [1.20](ImplementationPlan-1.20.md#decisions).
- **D12 A device pass first:** moved to [1.20](ImplementationPlan-1.20.md#decisions) as its phase 0, with this plan's gallery checks and the color and badge device checks this release does not run.
- **D13 Fluent setters as generic extension members: accepted for 2.0, not in 1.19.**
  - **The change:** each `SetX` becomes a generic extension member (`extension<T>(T label) where T : SkUiCoreLabel { public T SetText(…) }`) that returns the receiver's own type, also on an app's subclass. The ~840 `public new` wrappers and the virtual setters go; the behaviour of a setter lives in its property.
  - **Why 2.0:** it removes every instance setter (~2,190), a binary break, and forwarding shims cannot soften it: an instance method is bound before any extension, so a shim would bring the old return types back. Subclasses that call `SetX(…)` without `this.` also stop compiling.
  - **1.x until then:** today's pattern, new controls included, so 2.0 converts one shape.
  - **Evidence:** a pilot converted the Core label family ([#152](https://github.com/rafalka/MauiSkiaUi/pull/152), closed unmerged): chains keep their types, no perf change, 0 trim/AOT warnings, 55 removed members per framework in the API check.
  - **Plan, rules and pitfalls:** [ImplementationPlan-2.0-FluentSetters.md](../design/ImplementationPlan-2.0-FluentSetters.md).

- **D14 The gallery findings** ([Review-Gallery-2026-11.md](../design/Review-Gallery-2026-11.md); assessed against the code on 30 November 2026). Every finding holds; two details of the review are corrected below.
  - **Fixed (G1, G2, G13):** `IosSkUiLook.DefaultFontSize` is 14, as MAUI's native text (`UIFont.SystemFontSize`); a surface root is cleared with its color only when its fill is its whole rectangle and it sets no `Clip`. The check builds the root's outline, so `SkUiFrameRenderer` runs it only on frames that change the root's own content or props, not on every frame (a scroll). G13's two cases (a brush set in code on a rounded box root, borders sharing a `RoundRectangle`) have headless tests; the gallery's own check runs in 1.20's phase 0.
  - **In 1.19:**
    - **A4, date and time text from the platform (G3, M):** the culture's standard formats are formatted by the platform where .NET ignores the user's settings: Apple's region override and 24-hour setting, Android's 24-hour setting. Custom formats stay .NET's.
    - **A5, `RotationX` / `RotationY` (G6, S–M):** the renderer already draws the tilt for the carousel; views and Core nodes pass theirs on.
    - **A6, `SkUiStackLayout` (G7, S–M):** a stack with a bindable `Orientation`, and a Core twin; the migration map gives `StackLayout → SkUiStackLayout`.
    - **C1 takes `null` colors (G4):** the color properties whose default is a scheme token take `null` as "not set" instead of rejecting it with a warning (24 bindable properties, not the review's 18: `SkUiActivityIndicator.Color`, `SkUiButton.FillColor`, `SkUiCheckBox.Color`, `SkUiRadioButton.Color` and `TextColor`, and `SkUiSwitch.OnColor` also reject it; Core setters checked alike), and the paint-time default comes from the look where platforms differ (the iOS and Mac slider thumb is white).
    - **C3 reads the Android app theme's `colorPrimary` (G9)** when the OS has no dynamic color, as native controls do.
    - **The gallery's checks (G1, G9, G13)** went with phase 0 to [1.20](ImplementationPlan-1.20.md#phase-0-device-pass-d12-m).
  - **Not in 1.19:**
    - **G5, collection view selection types:** MAUI's `SelectionChangedEventArgs` constructors are internal, so the review's "derive from MAUI's args" cannot work; the 2.0 change is already [held](../design/Roadmap.md#held-for-20). A 1.x converter for bindings goes to the backlog.
    - **G8, an empty optional date:** SkiaUi shows `Placeholder` (else `Title`) by design; what MAUI 11 shows per platform is checked and the migration guide says how to get today instead (backlog).
    - **G10, shadows past the surface edge:** a design question (the native view would grow by the shadow's extent); backlog.
    - **Demo ideas D1 to D7:** backlog, except D7's culture switch, which A4's gallery check needs.
    - **G11, G12 (tooling):** fixed outside the release: the audit script reads .NET 11 XAML without `xmlns` declarations, and the DevFlow asset's reflection carries its trim suppression.

- **D15 Badges on any drawn view** ([Badges.md](../design/Badges.md), [issue #162](https://github.com/rafalka/MauiSkiaUi/issues/162); planned for 1.19 on 1 December 2026).
  - **API:** `SkUiBadge` attached properties on any `SkUiView` (decided 1 December 2026: they cost nothing on views without a badge, bind against the host's context and work in styles) and a `SkUiCoreBadge` object on any Core node, with `SetBadgeText`-style shortcuts. Badges.md's decisions B1–B7 hold for the rest: one badge per view, no effect on layout, the look draws it, the tab view, chip and avatar keep their badges.
  - **Rendering:** a third recorded picture per node, the adornment, drawn after the node's clips are lifted and inside its transform and opacity, with its own dirty flag; the badge's rectangle joins the node's overflow and its opacity layer.
  - **Colors:** `SkUiColorScheme.BadgeBackground` (default `Error`, the tab badge's color today) and `BadgeForeground`, resolved when painting as phase C's colors are.
  - **In 1.19:** text and dot badges, placement, anchors, screen readers, both layers (Badges.md's phase 1). **Not in 1.19:** icons, `Count` / `MaxCount`, motion, a per-badge painter, several badges per view, the tab view and chip moving onto the shared drawing (its phase 2), unless the open questions move `Count` up.
  - **Open before E2:** the cap on font scaling and whether `Count` comes in phase 1 ([Badges.md, open questions](../design/Badges.md#open-questions)).

## Phase A: parity and guards (done, in 1.19.0-Prerelease01)

- **A1 MAUI 11 members (D5, M). Done 28 November 2026** ([#147](https://github.com/rafalka/MauiSkiaUi/pull/147)).
  - `Fill` on both boxes.
  - Editor `ReturnCommand` on both layers.
  - The long-press bridge (net11), with tests in `MauiGestureRecognizerTests` (a press held past `MinimumPressDuration`, moved past `AllowableMovement`, `LongPressing` statuses).
  - Token overloads of `AnimateAsync` / `RunAsync`, and the `InvalidateStyle` tests.
  - *Check:* `MauiApiParityTests` without `Maui11Backlog` entries; both frameworks build; the package validation baseline holds.
- **A2 Enum validation (D6, S–M). Done 28 November 2026** ([#149](https://github.com/rafalka/MauiSkiaUi/pull/149), [#150](https://github.com/rafalka/MauiSkiaUi/pull/150), [#151](https://github.com/rafalka/MauiSkiaUi/pull/151)).
  - `Defined<TEnum>` / `Flags<TEnum>`; the 46 properties; the setters.
  - The reflection guard; `ImplicitStyleTests` still pass (styles set only defined values).
- **A4 Date and time text from the platform (D14, G3, M). Done 30 November 2026:** `SkUiDateTimeCulture` (Apple: the `yMd` template and the full style for dates as MAUI's picker, the time styles, the first weekday; Android: the 24-hour setting); checked on Mac Catalyst and the iOS 27.2 simulator with `en_US@rg=plzzzz`. Android's 24-hour setting is not checked on a device yet.
  - **Seam:** a formatter interface behind `SkUiDateTimeModel.FieldText`, the wheels' order and 12 / 24 hours (`SkUiDateTimeWheels.Create`); .NET's formatting stays the default and the headless implementation.
  - **Apple:** the standard formats (`"d"`, `"D"`, `"t"`, `"T"`, and `WheelFormat` `null`) through `NSDateFormatter` (`DateStyle` / `TimeStyle`, `NSLocale.CurrentLocale`) and `dateFormat(fromTemplate:)` for the wheels. Read MAUI's `DatePickerExtensions` / `TimePickerExtensions` first and follow how its iOS pickers treat their default formats.
  - **Android:** `DateFormat.is24HourFormat` decides 12 / 24 hours for `"t"` / `"T"` and the time wheels.
  - **Also:** the calendar's first day of week (`SkUiCalendarModel.WeekCulture`), the date range picker's text, `SkUiDateTimePicker`. Windows needs nothing (.NET applies the user's overrides).
  - **Demo:** a culture switch on the date and time comparison pages (the review's D7).
  - *Check:* headless tests of the seam (standard formats go to the platform, custom ones do not); device checks with a region override (`defaults write -g AppleLocale en_US@rg=plzzzz` on the simulator) and 24-hour time on and off, on iOS, Mac Catalyst and Android.
- **A5 `RotationX` / `RotationY` (D14, G6, S–M). Done 30 November 2026:** `SkUiViewTransform` (the turn after scale and rotation, the eye 400 DIPs away, taps mapped through the drawn matrix); directions checked against MAUI's native view on an Android 37 emulator. MAUI's iOS and Mac views turn without visible perspective, Android's perspective depends on the screen density, so no platform matches exactly.
  - `SkUiView.GetRenderProps` copies both next to `Rotation`, and a change requests a frame; `SkUiCoreNode` gains the pair (`SetRotationX` / `SetRotationY`, validated as `Rotation`).
  - **Camera distance:** matched by eye to MAUI's native tilt on each platform, then fixed in the code with a comment.
  - **Hit testing:** a point is mapped through the inverse of the tilted matrix, or the docs say taps use the untilted rectangle; decided in the step.
  - *Check:* render tests (a view tilted about Y draws its far edge shorter), a frame requested on change, `TwinParityTests`; the gallery's Transforms page next to the native card.
- **A6 `SkUiStackLayout` (D14, G7, S–M). Done 30 November 2026:** both layers; the Core stacks share one layout (`SkUiCoreStack`).
  - `SkUiStackLayout : SkUiLayout, IStackLayout` with a bindable `Orientation` (MAUI's `StackOrientation`, validated) and `Spacing`, on the existing stack measure code; a change re-measures. `SkUiCoreStackLayout` with `SetOrientation`.
  - **Migration:** [Migration.md](../Migration.md) and the migration skills map `StackLayout` to it (the fixed stacks stay the advice where the orientation never changes).
  - *Check:* layout tests in both orientations and across a change, `TwinParityTests`, `ImplicitStyleTests`, a leak scenario, a gallery page next to MAUI's `StackLayout`.
- **A3 FR-C1 test (D7, S). Done 28 November 2026** ([#148](https://github.com/rafalka/MauiSkiaUi/pull/148)). `CoreLayerTests` (or a new `CoreLayerContractTests`), with the allow-list and reasons; Requirements.md's FR-C1 status loses "a test that guards it is open".

## Phase C: colors (D8, D9)

- **C1 Paint-time defaults (M). Done 1 December 2026** (`PaintTimeColorTests`; the switch thumb and progress track against the platforms stay a device check):
  - Both layers, control by control, in one PR so the twins stay at parity.
  - `null` is "not set" on the color properties that reject it today (D14, G4): their `validateValue` takes `null` and the fluent setters keep throwing on it (as `SetX` always does); a reflection test over every `Color` bindable property, as A2's enum guard, keeps new ones in line.
  - Look defaults where platforms differ: the default is asked from the look (`IosSkUiLook` and `MacSkUiLook`: a white slider thumb; the switch thumb and progress track checked against the platforms).
  - The scheme's instance `Changed` invalidates surfaces.
  - *Check:*
    - A Core tree and an SkUi\* tree made before `SkUiColorScheme.Current` changes draw the new scheme's pixels after it, and keep set colors.
    - `TwinParityTests` (defaults read the same on both layers).
    - Benches `core-labels`, `skui-labels`, `skui-chips` within noise (a `??` per paint).
- **C2 Follow the OS theme (S). Done 1 December 2026:** `FollowSystemTheme` (and `SkUiOptions.FollowSystemTheme`), through `Application.RequestedThemeChanged`, re-applied when the look is replaced and when the first surface connects after the `Application` appears; `FollowSystemThemeTests` (a fake theme source, and MAUI's `Application` with `UserAppTheme`). An OS dark-mode switch checked on Windows 11 on 2 December 2026 (light and back to dark, the followed scheme moving both ways); not yet on the phones or Mac Catalyst.
- **C3 Platform accent (S–M). Done 1 December 2026** (Android before 12 and the Android and Mac change listeners not checked on a device yet; Windows checked on 2 December 2026): `SkUiPlatformColors.Accent` on Android, Windows and Mac Catalyst (listeners for the system's changes), `UseSystemAccent`. On Android without dynamic color, the app theme's `colorPrimary` (D14, G9). Headless tests cover the plumbing; the colors themselves are a device check.
  - *As built:* `GetAccent(bool isDark)` instead of one `Accent`, since the platforms give the light and dark themes different shades (Windows' `AccentDark1` / `AccentLight2`, Android's `system_accent1_600` / `_200`). `UseSystemAccent` puts it on a copy of the followed scheme (the shared platform schemes keep their accents) and does nothing without `FollowSystemTheme`. `FollowSystemThemeTests` cover the plumbing; Mac Catalyst (macOS 26, `#0088FF`) and an Android 37 emulator (its wallpaper palette) read it at run time. Windows 11 (2 December 2026, net11 demo): `GetAccent` returns the registry's `AccentDark1` / `AccentLight2`; an accent change in the OS raises `Changed` on the UI thread and the followed scheme and default-colored controls take it; an OS light / dark switch moves the followed scheme both ways without raising `Changed`.
- **C4 Per-tree schemes (M, cut line). Done 2 December 2026** (`TreeSchemeTests`; the gallery page checked on Mac Catalyst): `ColorScheme` on views and nodes, scoped like looks; a gallery page with a light card in a dark page.
  - *As built:* the look's scope and per-node cache carry the scheme (`SkUiLookScope`, `SkUiTreeLookCache`); `SkUiColorScheme.Current` returns the scoped scheme, so `SkUiColors` needed no change. Render properties are now built inside the scope too (a shimmer bone's drawable, shadow outlines). A token changed on a scheme a tree uses redraws surfaces. The sweeps over every drawn view and Core node (a subtree's scheme draws as the same scheme app-wide; a control made before `Current` changes draws as a fresh one) found the picker wheels' band, which kept the colors read when it was made, and the first review found Markdown building its blocks with the app's scheme (off the UI thread); the wheels' headers and items, a sheet's description and swipe menu text now resolve the subtree's scheme. `EffectiveLook` / `EffectiveColorScheme` and `OnEffectiveLookChanged` (public, both layers) let Markdown, a separate package, read and follow them. Popups keep the app's scheme, as they keep its look. Benches within noise.

## Phase E: badges (D15)

The steps of [Badges.md's phase 1](../design/Badges.md#phase-1-the-engine-and-text-badges), sized there.

**Built 1 December 2026** (branch `feature/badges`): E1–E5 with their headless checks (`BadgeTests`), and E6's docs, gallery page and leak scenario (`BadgesShown`). Checked on Mac Catalyst and an Android emulator (API 36): the gallery page's corners, clipping, text fit, right to left and editors. Bench (`skui-badged-buttons`, new; headless against the commit before): views without badges within noise; 1,000 badged buttons record in 8.4 ms instead of 4.0 ms without badges, and new counts on all of them take 7.6 ms, recording the 1,000 badges alone. Added during the build: the `Text` anchor (a badge just after a wide button's centered text). `Count` (open question 3) stays in phase 2. Windows checked on 2 December 2026 (the gallery page's corners, clipping, text fit, a new count on both layers). Still open: the phones, right to left and large text on Windows, and Narrator (verification backlog).

- **E1 Adornment pass (M):** `ISkUiRenderable.HasAdornment` / `RecordAdornment`, the `Adornment` picture in the recorder and compositor (drawn after `DrawBody` restores the clips), `SkUiRenderDirty.Adornment`, the overflow and `LayerBounds`; [RenderingPipeline.md](../design/RenderingPipeline.md) gains the pass. *Check:* a pill past a `ClipToBounds` corner, under `Opacity` < 1 and through a circular `ClipPath` is drawn; it is not in the node's shadow; a node just off screen with its badge on screen is drawn; a badge change records the adornment only; a reset releases it; `RenderAllocationTests` unchanged.
- **E2 `SkUiBadge` (M):** the attached properties with validation, `SkUiBadgeState` (measure, placement, text layout), the look's members and `DrawBadge`, the scheme's two colors. *Check:* `EnumValidationTests`, each alignment and overhang against expected rectangles, right to left, font scaling, a scheme switch repaints (as `PaintTimeColorTests`), `Style` setters and an implicit style, an `int` binding.
- **E3 Core twin (S):** `SkUiCoreBadge`, `SetBadge` and the shortcuts. *Check:* `TwinParityTests` pairs it; a Core and an SkUi\* badge draw the same pixels.
- **E4 Anchors (S):** `GetBadgeAnchor` on both layers; `Image` on buttons, image buttons and chips. *Check:* a badge on a button with an image and text sits on the image, in both directions.
- **E5 Screen readers (S):** the badge's text or description after the host's name, a silent dot without a description. *Check:* semantics tests on both layers.
- **E6 Docs and demo (S):** `docs/controls/SkUiBadge.md`, a gallery page (icon buttons, a tab-like row, an avatar, a long count, right to left, large text), a leak scenario, `scripts/bench.sh --baseline` on badged rows. *Check:* screenshots of corners, clipping and text fit on Mac Catalyst and an Android emulator; the iPhone 8, the S9 and Windows go on the verification backlog for 1.20's device pass if not run before the release.

## Docs, demo and release

Each phase updates:

- **Its control pages:** a new page for badges; the button, image button and chip pages link to it.
- **Design docs:** [ColorScheme.md](../design/ColorScheme.md) (D8, D9, the badge colors), [RenderingPipeline.md](../design/RenderingPipeline.md) (the adornment pass), [ControlLook.md](../design/ControlLook.md) (the badge painter), [Accessibility.md](../design/Accessibility.md) (badges in names), [Requirements.md](../design/Requirements.md) (FR-C1); [Badges.md](../design/Badges.md) becomes the design as built.
- **Release notes:** the changelog under `## Unreleased`.
- **Migration:** [Migration.md](../Migration.md) and the migration skills (`LongPressGestureRecognizer`, `BoxView.Fill`, `Editor.ReturnCommand`; vendor badge views and the "overlay a second view" pattern mapped onto `SkUiBadge`).
- **Demo:** gallery pages next to the MAUI controls.
- **Status pages:** [Roadmap.md](../design/Roadmap.md).

## Order and sizes

| Order | Work | Size | Parallel |
| --- | --- | --- | --- |
| 1 | A1–A6, C1–C3 | Done | |
| 2 | E1, C4 | M, M | Yes, in worktrees: E1 is in the recorder and compositor, C4 in the scheme and `SkUiColors`; both add a member to `SkUiView` and `SkUiCoreNode`, so the second to land rebases |
| 3 | E2, then E3, E4, E5 | M, S, S, S | E3–E5 in parallel once E2 lands (E3 and E4 both touch the Core node: one after the other) |
| 4 | E6 | S | Cut line: C4 goes to 1.20 if it is not done by then (C4 done 2 December 2026) |

`SkUiView.cs`, `SkUiCoreNode.cs` and `SkUiCompositor.cs` are large coordinating classes: never two running packages on the same part of one.

## Not in 1.19

- Moved to [1.20](ImplementationPlan-1.20.md): the device pass, range slider and rating, autocomplete, the pickers' tokens as chips, the virtual stack and the sheet finished.
- Badges' phase 2 (icons, `Count`, motion, several badges, the tab view and chip on the shared drawing).
- The charts package (F4), Lottie (F8), the data grid (F9), backdrop blur (F10), full SVG.
- A source generator for the twins: declined after 1.18 ([D3](../design/ImplementationPlan-PerformanceAndControls.md#decisions) of the review plan).
- Replacing `ImageSource`, `Brush`, `Style` and `ButtonContentLayout` in the Core API: 2.0.

## Verification

- **Tests and build:** headless suite green on net10.0 and net11.0. The library at 0 warnings (trim and AOT analyzers included), with the net11-only code (A1) built for both lines.
- **Benches:** within noise where a phase touches a hot path (paint-time color defaults; the adornment pass on lists of badged rows, and on rows without badges, which must not pay for it).
- **Device checks:** badges on Mac Catalyst and an Android emulator before the release (E6); the accent colors, an OS dark-mode switch and badges on the phones go on the verification backlog for 1.20's device pass until run (Windows checked on 2 December 2026: the accent and its change notification, an OS dark-mode switch both ways, badges; the demo's color schemes page has a "Follow system theme" switch for these checks).
