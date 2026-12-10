# SkiaUi 1.20 implementation plan: value inputs, lists and the sheet finished

**Goal:** the parts of the [1.19 plan](ImplementationPlan-1.19.md) moved here on 1 December 2026, when 1.19 was cut down to its colors (phase C, mostly done by then) and badges on any drawn view:

- **New controls** (review [F6 and F7](../design/ImplementationPlan-PerformanceAndControls.md#track-f-features)): range slider and rating; autocomplete; the pickers' tokens drawn as chips.
- **Lists:** the virtual stack's public horizontal layout, prefetch in DIPs, item sizes from the app, load-more at the engine, `VirtualScrollMode`, and a Core twin.
- **The sheet finished:** a platform pane title, overlay masks so drawn popups can cover hosted native views, and a Core sheet.
- **Verification:** a device pass over what 1.16 to 1.19 left open, before the new features pile on.

**Status:** released in 1.20.0 (10 December 2026): phases R, U, T, L and S, the cut-line steps L4, L5 and S3 included. Phase 0, the device pass, was not run as one pass; its checks and those of the new phases are on the [verification backlog](../design/Roadmap.md#verification-backlog). Before release: moved from 1.19 on 1 December 2026. The work is as proposed on 28 November 2026; the decisions are still to be agreed before their phase starts. Started 3 December 2026 with phases R and L1–L2 (D2 and D10 agreed); phase 0 waits for the Galaxy S9 and the iPhone 8. L1–L2 done 3 December 2026; `PrefetchDistance` and `QueryItemSize` stay out of the public list interfaces (`ISkUiItemsView`, `ISkUiVirtualList`), whose new members package validation would refuse in 1.x. Decisions, phases and steps keep the numbers they had in the 1.19 plan (D2–D4, D10–D12; phases 0, R, U, T, L, S), so references from issues, PRs and other docs still hold. Current state of each area: surveyed in the code on 28 November 2026 (sizes and touch points under each phase); the survey is redone when a phase starts, since 1.19's colors and badges touch the same controls.

## Decisions

- **D1 1.20 scope and cut lines.**
  - **Scope:** the phases below.
  - **Size:** a large release, so three parts carry a cut line and move to 1.21 if earlier phases run long:
    - L4, `VirtualScrollMode` (`Loop` with items of any size is new work);
    - L5, the Core virtual stack;
    - S3, the Core sheet.
  - **Ships together:** the rest.
  - **Release:** `1.20.0`.
- **D2 Range slider and rating follow the F6 brief.**
  - **Rating shape:** `SkUiRating.Shape` is MAUI's `Geometry?` and `SkUiCoreRating.Shape` a `PathF?`: the layers' convention, as `SkUiPath.Data` / `SkUiCorePath.Data` are.
  - **Precision:** `Exact` reads a fractional value from the point, and is drawn as a clipped partial fill.
- **D3 Autocomplete derives from the entry.**
  - **Hierarchy:** `SkUiAutoComplete : SkUiEntry` and `SkUiCoreAutoComplete : SkUiCoreEntry`. Text, placeholder, fonts, field chrome, keyboard, IME and autofill come with them. `SkUiTextFieldModel` gains no members unless step U1 finds it must.
  - **Suggestions:** shown through the popup presenters (anchored by default; the sheet presenter on phones when the app sets it), as F7 says.
  - **Core twin:** in this release, not a later step. Since 1.18 the Core side reuses the same presenters through the host, so it costs little.
  - **Brief otherwise unchanged:** filter modes, provider with debounce and cancellation, `HighlightsMatch` through spans, `AllowsFreeText`.
- **D4 The pickers' tokens are drawn as input chips.**
  - **Drawing:** the shared picker model keeps its token layout ("+N", Backspace removal, hit boxes) and draws each token with `SkUiLook.DrawChip` / `MeasureChip` (`SkUiChipKind.Input`), so tokens and chips look the same in every look.
  - **Compatibility:** `PickerTokenPainter`, `DrawPickerTokenCore` and `SkUiPickerTokenPaint` keep working: a look that overrides them still draws its tokens. They are marked obsolete for 2.0.
  - **Token template (cut line inside phase T):** a `TokenTemplate` on `SkUiPicker`, hosted the way `SelectedItemTemplate` hosts views (SkUi\* only, like that template).
- **D10 The virtual stack.**
  - **Horizontal:** a public `SkUiVirtualHorizontalStackLayout` (MAUI's naming), and `Orientation` on `SkUiVirtualScrollView`. The engine already lays out horizontally for the collection view (`IsHorizontal`, internal). The vertical base class keeps its name; a rename waits for 2.0.
  - **`PrefetchDistance` (DIPs):** used instead of `PrefetchFactor` when set (`-1` default: the factor).
  - **`QueryItemSize`:** a `Func<int, object?, double>` returning a size along the stack, or `NaN` to measure. It feeds `SkUiVirtualItemSizes`, so variable-size lists scroll to an index exactly.
  - **Load-more:** the collection view's load-more (mode, position, command, placeholder template, `IsLoadMoreActive`) moves into the engine, so the virtual stack and the virtual scroll view get it. The collection view's API is unchanged.
  - **`VirtualScrollMode` (cut line):**
    - `Normal` (default).
    - `InfiniteFeed`: load-more at the end automatically, and items far behind are released and re-estimated, so memory stays flat.
    - `Loop`: the list wraps around. The carousel's copies-and-recentre approach, generalized to items of any size.
  - **Core twin (cut line):** the realization, prefetch and size logic moves into a view-agnostic `SkUiVirtualStackEngine`, as the carousel's did. `SkUiCoreVirtualStackLayout` runs on it inside `SkUiCoreScrollView`, with an item factory and recycling keys. The SkUi\* stack keeps its behaviour on the same engine, and its 1,198-line test class guards the move. `TwinParityTests`' "unpaired" list loses the stack.
- **D11 The sheet finished.**
  - **Pane title:**
    - **Semantics:** the sheet's panel becomes a container semantics node with a pane title (its `Title`) and a modal flag.
    - **Android:** `paneTitle` and a pane-changed event.
    - **Apple:** an `AccessibilityViewIsModal` container and `accessibilityPerformEscape` (VoiceOver's escape gesture closes the topmost sheet).
    - **Windows:** a dialog landmark on the peer.
  - **Overlay masks, first form:**
    - **Freezing:** while a drawn overlay (a sheet, a dialog, a popup on the surface overlay or a modal pane) covers a hosted native view, the native view is frozen. It is captured, hidden and drawn as its snapshot under the overlay, with the snapshot machinery scrolling and animating ancestors already use. It comes back live when nothing covers it.
    - **Input:** a covered native view does not take input; a focused native field that a sheet covers loses focus. True masks (non-rectangular native clips per platform) stay on the backlog.
  - **Core sheet (cut line):** `SkUiCoreSheet`, `ShowAsync`-first.
    - **Hosting:** it opens on the anchor's surface overlay inside an internal `SkUiCoreHost`, so the overlay layer needs no change. Its parts are Core nodes (a `SkUiCoreScrollView` track, panel, scrim, grabber) over the same `SkUiSheetEngine`.
    - **Back handling:** `SkUiSheetBackHandler` takes an interface instead of `SkUiSheet`.
    - **Not in 1.20:** Core sheets placed in a Core tree (hoisting).
- **D12 A device pass first.**
  - **Hardware:** the open 1.16–1.19 checks on the [verification backlog](../design/Roadmap.md#verification-backlog), run with DevFlow's dev.skiaui extension on the Galaxy S9, the iPhone 8, Mac Catalyst and Windows.
  - **What is checked:** the sheet's drag and Back; live regions, chips, tab headers and segments with TalkBack, VoiceOver and Narrator; press scale and hit slop under a finger; scroll-linked recipes; font features; the gallery checks of the 1.19 plan's D14 (G1, G9, G13); 1.19's color and badge device checks that its own release did not run.
  - **Timing:** it runs as phase 0, first. Bugs it finds are fixed first, each with a headless repro where one is possible. Checks that pass leave the backlog.

## Phase 0: device pass (D12, M)

- **01** Android (Galaxy S9): the sheet (drag, fling, list hand-off, Back, keyboard), chips and tab headers by touch, press scale and hit slop, live regions with TalkBack, scroll-linked recipes.
- **02** iPhone 8: the same with VoiceOver.
- **03** Mac Catalyst and Windows: keyboards (Ctrl+Tab, arrows in chip groups and segments), Narrator on the 1.18 controls.
- **04** Fixes, and the backlog updated: each passed item leaves it, with the date and device.
- **05** Gallery checks (1.19 D14): buttons, entries, pickers and steppers with no font size against MAUI's 14 pt on iOS and Mac Catalyst (G1 measured labels only); the Mac entry's dark-mode chrome and Android's label text color against native (G9); the Brushes page's solid box and the `SkiaSubtlePanel` borders with round corners (G13).

## Phase R: range slider and rating (F6, D2, S each)

The brief's seven steps for each control: page, math in `Helpers` with tests, look members, SkUi\* control, Core twin with pixel comparison, keys and semantics, registrations, leak scenario, gallery page, docs. *Check:* `RangeSliderTests`, `RatingTests` (thumb picking, `MinimumRange`, steps, right to left, each precision); `TwinParityTests` picks the pairs up.

- **Built 3 December 2026** (both controls, both layers): `SkUiRangeSlider` / `SkUiCoreRangeSlider` and `SkUiRating` / `SkUiCoreRating`, the look members (`DrawRangeSlider`, `DrawRatingItem`, `CreateRatingStar`), keys, screen-reader parts with a range (each thumb an adjustable element; a control with parts and no role is a group around them), the leak scenario `RangeSlidersAndRatings`, gallery pages (`RangeSliderDemoPage`, `RatingDemoPage`, `CoreRangeSliderDemoPage`) and docs. Found on the way: the end thumb leading with no whole step reaching the minimum range took the start's value instead of the maximum (fixed, with a test). Checked on the Galaxy S9 the same day (drawing, drags onto steps, a push by the minimum range, a half-star tap, a custom shape); the feel, screen readers and keys on the other platforms are on the verification backlog.

## Phase U: autocomplete (F7, D3, M)

- **U1** Control page; check that deriving from the entry needs nothing from `SkUiTextFieldModel`.
- **U2** `SkUiAutoCompleteModel` (filtering, debounce, cancellation, highlighted ranges) with a fake clock.
- **U3** The suggestion list as `SkUiPickerPopupContent`.
- **U4** `SkUiAutoComplete`.
- **U5** Keys (Down, Enter, Escape) and semantics (the list's count announced).
- **U6** `SkUiCoreAutoComplete`.
- **U7** Leak scenario, gallery page with a slow fake provider, docs and migration notes (how vendor and toolkit autocompletes map onto it).
- *Done 8 December 2026* (D3 agreed that day): `SkUiAutoComplete` / `SkUiCoreAutoComplete`, the shared `SkUiAutoCompleteModel` (filtering, debounce, cancellation, matched ranges; `AutoCompleteModelTests` with a fake clock) and `SkUiAutoCompleteController`, the leak scenario `AutoCompleteSuggested`, `AutoCompleteDemoPage`, docs. U1 found that `SkUiTextFieldModel` needs nothing; the field gained only a key preview on the Core layer. **Changed from D3 / F7:** the suggestions are not shown through the app's popup presenter by default, since presenters take keyboard focus and typing would stop: the list is a non-modal dropdown drawn on the field's surface overlay (kept above the soft keyboard, following scrollers, closed by a press outside). A presenter set on the control (`PopupPresenter`, not the app-wide one) still gets an anchored request. The suggestion list is its own drawn content, not an `SkUiPickerPopupContent` (whose lifetime is a picker's). A sheet with its own field for phones moves to 1.21. *Unverified on devices:* the list under a finger, over the soft keyboard and with screen readers is on the verification backlog.

## Phase T: picker tokens as chips (D4, M)

- **T1** The model draws and measures tokens with the chip painter (Input kind, the remove ×, pressed state, right to left, "+N" as a chip without ×). The token painter members keep working and are marked obsolete.
- **T2** `TokenTemplate` on `SkUiPicker` (cut line inside the phase).
- *Check:* the picker token tests (layout, Backspace, removal hit boxes) and pixel goldens per look.
- *T1 done 9 December 2026:* the shared picker model lays each token out as an input chip (the look's chip padding, × size and gap; a line of text tall, not `DefaultChipHeight`, so a field with one token keeps its height) and draws it with `SkUiChipChrome`, the chip controls' chrome, so the colors, corner radius and × match `SkUiChip` with `Kind="Input"` in every look. The draw still goes through the now obsolete `DrawPickerToken`, whose default draws the chip: a look with a `PickerTokenPainter` or its own `DrawPickerTokenCore` keeps drawing its tokens. `PickerTokensTests` compares a token's chip paint with an input chip's in the six looks instead of pixel goldens (the same paint draws the same pixels), and covers the look's metrics, the obsolete painters, the pressed ×, "+N" and right to left.
- *T2 done 9 December 2026:* `SkUiPicker.TokenTemplate` (SkUi\* only). The template's views replace the token's text inside its chip, so the chip, its ×, Backspace and "+N" (still text) are the model's as before: the model asks the control for each token's content size (`TokenContentSize`) and hands back the content frames to arrange in. Views are kept by place and bound again as the choice changes; the views of tokens "+N" stands for are not drawn. `PickerTokenTemplateTests`; the leak scenario `PickerWheelsOpened` gives its tokens a template; a demo toggle on the several-choices picker page. Checked on Mac Catalyst the same day (chips with an avatar and a name, the field growing by lines); other platforms are on the verification backlog.

## Phase L: the virtual stack (D10)

- **L1** `SkUiVirtualHorizontalStackLayout`, `SkUiVirtualScrollView.Orientation`, docs (S).
- **L2** `PrefetchDistance`, `QueryItemSize` (S–M).
- **L3** Load-more in the engine, shared with the collection view (M). *Done 7 December 2026:* `SkUiLoadMore` holds the logic and the row; the collection view keeps its members and places its row in its body, the virtual stack lays its row out with its padding, `SkUiVirtualScrollView` forwards. `VirtualStackLoadMoreTests`; the collection view's load-more tests unchanged.
- **L4** `VirtualScrollMode` `InfiniteFeed` and `Loop` (L, cut line). *Done 10 December 2026:* `SkUiVirtualScrollMode` on `SkUiVirtualVerticalStackLayoutBase` (both SkUi stacks), `SkUiVirtualScrollView` and `SkUiCoreVirtualStackLayout`, in the engine. `InfiniteFeed`: `LoadMoreMode` `None` reads as `Auto` on the SkUi layer, and each released item's measured size is forgotten (re-estimated, the anchor keeping what shows in place). `Loop`: the engine's indices are slots of a strip of copies over item sizes written to every copy; it starts at the middle copy's first item, grows in place, moves back by whole rounds three quarters of a round from the middle (a running fling goes on), reports items everywhere, takes the shorter way in `ScrollToIndex`, and has no load-more or threshold. `VirtualScrollModeTests` (vertical, horizontal both ways, Core, flings across a move back, snapping, item and mode changes, the feed's loading and re-estimation); benches `virtual-fling`, `collection-snap-fling` and `collection-changes` within noise. **Changed from D10:** the layout's memory was already flat in every mode (views released and pooled, one size per item): the feed's re-estimation keeps no measured size for what was scrolled past, but the items stay the app's, so a feed that must bound its memory trims its own collection (removals before what shows keep it in place). A loop's item change releases and rebinds its views instead of keeping them. *Unverified on devices:* the verification backlog lists the flings, snapping and frame times.
- **L5** `SkUiVirtualStackEngine` and `SkUiCoreVirtualStackLayout` (L, cut line). *Done 10 December 2026:* the engine holds the logic for both layers; `SkUiVirtualVerticalStackLayoutBase` forwards to it with its API unchanged, and the Core stack (one class with an `Orientation`, factory nodes recycled per key, no load-more row) runs inside `SkUiCoreScrollView` or any drawn scroller above it. The SkUi virtual stack tests unchanged and green; `CoreVirtualStackLayoutTests`; leak scenario `CoreVirtualStackScrolled` (the horizontal stack's, `VirtualHorizontalListScrolled`, came with L1). Checked 10 December 2026 on the Galaxy S9: a 10,000-item horizontal list (`virtual-horizontal-fling`) and the SkUi virtual lists within noise of the build before, the Core stack (`core-virtual-stack-fling`) at the same frame rate ([Performance.md](../Performance.md#virtual-stack-on-the-shared-engine-120-l5)); the iPhone 8 is in the device backlog.
- *Check:*
  - `VirtualVerticalStackLayoutTests` unchanged and green through L5's move, plus a horizontal class.
  - Benches `virtual-fling`, `virtual-stack-fling` and `collection-*` within noise.
  - Leak scenarios for the horizontal stack and the Core twin.
  - Frame times of a 10,000-item horizontal list on the S9.

## Phase S: the sheet finished (D11)

- **S1 Pane title (S–M):** the semantics node, the three bridges, the escape gesture. *Check:* headless semantics tests (pane node, modal flag, title); screen readers on the device pass list.
  - *Done 9 December 2026:* the open sheet's panel reports a pane (`SkUiSemanticsPane`: its `Title`, else `SkUiStrings.SheetPaneText` / `DialogPaneText`; modal while the sheet is the modal pane; its kind) and the new public `SkUiSemanticsActions.Dismiss` while open. The tree lists panes; the owner reports pane changes after each report (`PaneChanged`) and finds the pane an escape closes (`Escape`). Android: `paneTitle`, `ACTION_DISMISS` and window-state pane events; Apple: the pane is no element of the flat array, the surface container is `accessibilityViewIsModal` while a modal pane shows, `accessibilityPerformEscape` on elements and the container; Windows: a `Pane` peer named by the title, `IsDialog` while modal, a custom landmark. **Changed from D11:** on Apple the modal container is the surface's container view, not a container element for the pane: the bridge keeps its flat array (the page behind is out of the tree already), and VoiceOver still moves to the title when a sheet opens, so no screen-changed notification is posted; an untitled sheet's kind is announced instead (review of #198), and the modal flag is kept in sync while VoiceOver is off. `SheetPaneTests`; the Windows peer compiled on macOS (`-t:Compile`), not run. *Unverified on devices:* the three screen readers (verification backlog).
- **S2 Overlay masks, first form (M):** freeze covered natives while an overlay shows. *Check:*
  - Headless tests with fake natives (covered then uncovered, focus leaves a covered field).
  - Device checks: a WebView and a map under a sheet on Android, iOS and Windows.
  - *Done 9 December 2026:* the surface's overlay layer works out what its shown views cover (`SkUiView.AddOverlayCoverage`: a modal sheet its bounds, its scrim; a sheet that is not modal its panel, the band from its edge as far as it shows or is going to, as far as it can open while dragged or flung; a dialog its panel; an autocomplete's list its bounds) when a view shows or goes, the surface is laid out, and a sheet starts or stops moving. Each hosted native view under a view above its own layer (the page, or the sheet it is in) is frozen with the snapshot machinery of scrolling and animating ancestors (`SkUiMauiContentView.SetCovered`): a focused control is unfocused first, one that cannot be captured is hidden, and it is live again as soon as nothing covers it; a native view that moves (scrolled under a panel that is not modal, laid out again) checks itself, and the layer checks only the native views registered with its root (no tree walk); on a surface that shows no native views nothing is frozen. A sheet scrolled by the wheel or trackpad (which never sets the track moving) covers more as soon as it shows further than it said, and less as soon as the wheel lowers it; a native view moved under an overlay is checked at once; a dialog that is not modal covers the strip it fades in from only while it fades (reviews of #199). On Windows, whose captures are asynchronous, the live view shows over the opening overlay until its capture arrives (not fixed: needs a Windows device). `OverlayMaskTests`; the native-view gallery page opens a sheet or a panel over its editor and web view. **Changed from D11:** "covers" is per region, not "while an overlay shows", so a panel that is not modal (a map with a peek sheet) leaves the native views it does not cover live. *Unverified on devices:* the WebView and a map under a sheet (verification backlog).
- **S3 Core sheet (M+, cut line):** `SkUiCoreSheet` with `ShowAsync`, Core parts, the back handler interface; leak scenario `CoreSheetOpenedAndClosed`; gallery page.
  - *Done 10 December 2026:* `SkUiCoreSheet` (Core parts: a `SkUiCoreScrollView` track, a strip, the panel with its header, content and actions column, the grabber, the scrim) shows over its anchor's surface on the overlay layer inside an internal `SkUiCoreSheetHost` (no pointers of its own; it reports the sheet's coverage), and is taken off when it closes. The static `ShowAsync<TResult>(anchor, content, configure, token)` mirrors `SkUiSheet`'s; an instance `ShowAsync<TResult>(anchor, token)` shows a sheet the app built (again after it closed). The sheet's behaviour (states, motions to detents, the dialog's fade, results, geometry over `SkUiSheetEngine`, coverage, the modal pane, focus, Back, Escape) moved out of `SkUiSheet` into `SkUiSheetController`, which both layers run through `ISkUiSheetOwner`; `SkUiSheet`'s API and tests are unchanged. `SkUiSheetBackHandler` takes `ISkUiBackTarget`; the overlay layer and the modal panes order sheets of both layers by when they opened (`ISkUiSheetPane`). Core nodes gained `HitsSelfAt` and `AnimateFromAsync` (on `ISkUiAnimationTarget` for both layers). `CoreSheetTests`; leak scenario `CoreSheetOpenedAndClosed`; gallery page `CoreSheetDemoPage`; headless renders of the bottom, dialog and side presentations identical to `SkUiSheet`'s. **Changed from D11:** the behaviour is shared through a controller rather than duplicated, and a Core sheet the app builds can be shown (its public constructor and the instance `ShowAsync`), not only one `ShowAsync` builds. *Unverified on devices:* the verification backlog lists the gallery page on the phones, Mac Catalyst and Windows.

## Docs, demo and release

Each phase updates:

- **Its control pages:** new pages for the range slider, rating, autocomplete and horizontal stack.
- **Design docs:** [ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md) (its "Not yet" line), [Accessibility.md](../design/Accessibility.md) (pane title leaves "not done"), [Popups.md](../design/Popups.md) (masks).
- **Release notes:** the changelog under `## Unreleased`.
- **Migration:** [Migration.md](../Migration.md) and the migration skills (the toolkit and vendor range sliders, ratings and autocompletes).
- **Demo:** gallery pages next to the MAUI controls.
- **Status pages:** [Roadmap.md](../design/Roadmap.md).

## Order and sizes

| Order | Work | Size | Parallel |
| --- | --- | --- | --- |
| 1 | Phase 0 (device pass) | M | By hand; fixes first |
| 2 | R, L1–L2 | S + S, S–M | Yes: they share only the look and the gallery |
| 3 | U, T1, S1, L3 | M, M, S–M, M | Yes, except U and T1 (both in the picker popup code: one after the other) |
| 4 | S2, T2 | M, M | Yes |
| 5 | L4, L5, S3 | L, L, M+ | Cut line: what is not done by the release goes to 1.21 |

`SkUiVirtualVerticalStackLayoutBase.cs`, `SkUiTextFieldModel.cs` and `SkUiViewHandler.cs` are large coordinating classes: never two running packages on the same one (L3 / L4 / L5 one after the other; S2 alone in the handler).

## Not in 1.20

- The charts package (F4), Lottie (F8), the data grid (F9, waits for L1 and the virtual stack's Core twin), backdrop blur (F10), full SVG.
- True overlay masks (non-rectangular native clips); Core sheets placed in a Core tree.
- Renaming the vertical virtual stack's base class, and replacing `ImageSource`, `Brush`, `Style` and `ButtonContentLayout` in the Core API: 2.0.

## Verification

- **Tests and build:** headless suite green on net10.0 and net11.0. The library at 0 warnings (trim and AOT analyzers included).
- **Benches:** within noise where a phase touches a hot path (the virtual stack, chip-drawn tokens).
- **Device checks:** phase 0 first. The new items (masks over WebView and maps, screen readers on the pane title and the new controls) go on the verification backlog until run.
