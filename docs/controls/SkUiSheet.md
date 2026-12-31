# SkUiSheet

A drawn sheet inside the surface: a panel that slides in from the bottom (or a side) over the page and rests on detents, or a centered dialog card, with an optional title, description and action row around its content. The user drags it between detents and away, flings it, taps the scrim, presses Back or Escape. 1.18; its Core twin, `SkUiCoreSheet` (1.20), shows Core content over its anchor's surface ([Core twin](#core-twin-skuicoresheet)).

**MAUI counterpart:** none inside a page. MAUI's modal pages, `DisplayAlert` / `DisplayActionSheet` and the Community Toolkit's `Popup` are windows of the platform; vendor bottom sheets (The49 `BottomSheet`, `Plugin.Maui.BottomSheet`) are native views. Conversions: [Migration.md](../Migration.md#bottom-sheets-and-dialogs).

## How it works

- **Placement.** Put the sheet in XAML in a layout that fills the page (a grid, spanning its rows and columns). It fills that space, draws nothing while closed, and lets pointers through; open, it is drawn above everything in the surface opened before it (see [stacking](#modal-behaviour-and-stacking)), so its place among the layout's children does not matter. A sheet placed in a smaller layout (another sheet's content, a pane) covers only that layout's area. Open, it moves with its layout when a drawn scroller or pager around it scrolls, with the native views in it (1.22; before, it stayed until the next layout), and so can leave the screen. It does not follow transforms and animations around it until the surface is laid out again. So place it outside all of these (a sheet for a tab page goes in the page around the tab view). While it or a layout around it is hidden (or its surface is released), an open sheet stays open but is not drawn and is not the modal pane; shown again, it goes back under the sheets opened after it. `SkUiSheet.ShowAsync<TResult>(anchor, content, configure)` opens one over the whole surface of `anchor` without placing it: on the surface root's overlay layer, above everything in the surface.
- **Detents.** `Detents` lists the heights it rests at: `SkUiSheetDetent.Fraction(0.5)` of the tallest it can be (the surface less the window's top inset and the look's `SheetTopMargin`), `SkUiSheetDetent.Height(320)` DIPs above the window's bottom inset, or `SkUiSheetDetent.FitContent` (the grabber, header, content and actions as tall as they ask for). In XAML: `Detents="Fit, 50%, 100%"`. The default is half and full. `SelectedDetentIndex` (two-way) is an index into the list: it opens there, setting it moves the open sheet, and a drag or fling writes the detent it comes to rest on. A sheet keeps its full length at every detent: lower detents show its top part, the rest is below the surface.
- **Motion.** Opening, closing and moving to a detent by code run on the render thread with the look's `Sheet` transition (300 ms; none under reduced motion, so the sheet jumps). The sheet's position is a scroll offset of an internal scroller, so drags, flings and the springs to detents are the scroll views' render-thread motions; a release slower than the fling speed goes to the nearest detent (or closes, when nearer closed than the lowest detent), a fling goes the way it moves and can pass detents, and a fling down past the lowest detent closes it.
- **Scrolling content.** A scroller inside the sheet scrolls first; at its top edge, a drag down hands over to the sheet (the nested-scroll hand-off), which follows the finger and then rests or closes. A drag up on the content scrolls the content; drag the header or grabber to raise the sheet (the content's own scrolling wins, unlike iOS, which raises the sheet first).
- **Scrim.** A modal sheet dims the page with `ScrimColor` (the look's `SheetScrimColor`, black at 32 % by default). Its opacity follows how much of the sheet shows, up to the lowest detent, through a render-thread link to the sheet's offset: no UI work per frame. The scrim takes every pointer over the page; a tap closes the sheet when `DismissOnScrimTap`.
- **Presentation.** `Sheet` (default) comes from its `Edge`. `Dialog` is a card centered in the surface, at most the look's `SheetDialogMaximumWidth` (560) wide inside the `SheetDialogMargin`, as tall as its content asks for: no detents, no grabber, no drag; it fades in from slightly below (the look's `SheetDialog` transition). `Auto` is a sheet on compact widths and a dialog when the surface is at least the look's `SheetDialogBreakpoint` (600) wide: the tablet form sheet.
- **Edges.** `Bottom` (default), `Start`, `End` (the left and right edges, swapped right to left). A bottom sheet is at most the look's `SheetMaximumWidth` (640) wide, centered on wider surfaces. Side sheets measure their detents along their width: at most `SideSheetMaximumWidth` (400) plus the window's inset on that edge, leaving 56 DIPs of the page; a side sheet that sets no `Detents` has one full detent.
- **Header and actions.** `Title` is drawn as a picker popup's title (bold, a level 1 heading for screen readers), `Description` below it in the muted color, then the `Content` (taking the room left), then `Actions` padded as a picker popup's button row. Each is left out when not set. The sheet's own `BackgroundColor` / `Background` colors its panel (the color scheme's background by default); `CornerRadius` (`-1`: the look's `DefaultSheetCornerRadius`) rounds the corners on the edge it opens from, every corner of a dialog. The header, content and actions are clipped to those corners, so an opaque background of the content (a picker popup's, a colored header) follows them.
- **Insets.** The panel keeps its content clear of the window's insets it covers (the home indicator below a bottom sheet, the notch beside a side sheet). In a page that scrolls, the insets are those the sheet covers in the middle of the scroller's viewport, or as near to it as the page scrolls, so its height does not depend on where the page is scrolled: a card on a long page has none, a page of a carousel or tab view has the window's. Transforms (`TranslationX`, `Scale`, a carousel's `ItemEffect`) do not count. The soft keyboard: a focused field in a scrolling content is shown above the keyboard through the scroller's viewport insets (it can move the sheet past its detent while the keyboard shows; the sheet goes back to its detent when it hides).

## Modal behaviour and stacking

- A modal sheet (`IsModal`, the default) is its surface's **modal pane** while open: keyboard focus moves in (to its first focusable node when focus was on the page or a screen reader runs) and Tab goes round inside it, the page leaves the semantics tree (screen readers read nothing behind it, live regions included), and the screen reader's focus moves to the title (without one, to the node with keyboard focus). When it closes, keyboard focus goes back where it was (when a sheet closes under another one, the upper one gives it back as it closes), and so does the screen reader on Android, iOS and Mac Catalyst: to the element it was on before the sheet opened, usually the button that opened it. If that is gone or hidden by then, the reader follows keyboard focus, or finds a place itself. It is not moved when it has left the sheet already (a native toolbar), and focus you set in `Closed` or after `ShowAsync` wins. So does focus you set on the page right after closing it (`IsOpen = false`), while it is still on its way out, also when the user drags or flings it away (until it is gone, `IsOpen` is still `true` then, and `Close`, Escape and Back still close it). If the sheet stays after all (caught by a drag, or opened again), focus moves back in, and to that place on the page when it closes.
- **Closing by the user:** Escape (with keyboard focus in the sheet; on the Mac also right after it was opened with the mouse, since 1.23: the surface takes the keys for a modal sheet, with nothing focused), Android's Back (the button and the gesture, through the activity's back dispatcher, ahead of MAUI's navigation; since 1.23 an autocomplete's open list in the sheet closes first, unless another sheet is over it), a scrim tap (`DismissOnScrimTap`), dragging or flinging it away (`IsDragEnabled`; also with the wheel or trackpad). These close it **dismissed**.
- **Stacking:** several sheets can be open, and the last opened is always on top, wherever each is placed: a sheet placed before another on the page, one placed inside another sheet's content, a `ShowAsync` dialog opened from a sheet's button and a picker's popup on `SkUiSheetPopupPresenter` all open over the sheet they came from, so nothing waits on a covered sheet. An open placed sheet is drawn, hit and read on the surface root's overlay layer, in the order sheets opened, while its layout keeps it as a child (bindings, styles, look, and where it is arranged: it covers the layout it is placed in). The topmost modal sheet is the only modal pane; Back, Escape and a scrim tap close it, which hands the modal pane back to the one below. A non-modal sheet opened over it is closed first by Back and Escape (they reach the modal pane, which passes them up). A sheet opened again while it was closing comes back on top. An autocomplete's list takes part in the order (since 1.23): it is over the sheets open when it opens and over the sheet its field is in, under a sheet opened later, and never over a modal sheet its field is behind.
- A non-modal sheet (`IsModal="False"`) has no scrim: the page stays interactive and readable around it. Use one for a sheet that stands open in a part of a page (a preview in a card or a list): a modal sheet takes the whole surface from screen readers and Tab, not only the layout it covers, also while it is scrolled out of sight, so nothing on the page can be reached.

## Results

`Close(result)` closes the sheet with a result; `CloseAsync()` closes it dismissed and completes when it is closed; `OpenAsync()` completes when it is open. `Closed` reports `SkUiSheetClosedEventArgs` (`Result`, `IsDismissed`). `ShowAsync<TResult>` completes with the result when it is a `TResult`, else `default` (dismissed, another type, or the cancellation token closed it). It waits until the sheet closes; a sheet on the overlay layer closes dismissed when its surface is released (its page went away), so the `await` returns then too:

```csharp
var delete = new SkUiButton { Text = "Delete", TextColor = Colors.Red };
var confirmed = await SkUiSheet.ShowAsync<bool>(this, new SkUiLabel { Text = "The shift goes for everyone.", Margin = new(24, 0) }, sheet =>
{
    sheet.Presentation = SkUiSheetPresentation.Dialog;
    sheet.Title = "Delete the shift?";
    sheet.Actions = delete;
    delete.Clicked += (_, _) => sheet.Close(true);
});
```

## How to use

```xml
<sk:SkUiGrid>
    <sk:SkUiVerticalStackLayout> <!-- the page --> </sk:SkUiVerticalStackLayout>

    <sk:SkUiSheet IsOpen="{Binding IsEditing}" Title="Edit the shift" Detents="50%, 100%" AutomationId="ShiftForm">
        <sk:SkUiScrollView>
            <sk:SkUiVerticalStackLayout Padding="16,0" Spacing="8">
                <sk:SkUiTimePicker Time="{Binding Start}" />
                <sk:SkUiTimePicker Time="{Binding End}" />
            </sk:SkUiVerticalStackLayout>
        </sk:SkUiScrollView>
        <sk:SkUiSheet.Actions>
            <sk:SkUiButton Text="Save" Command="{Binding SaveCommand}" HorizontalOptions="End" />
        </sk:SkUiSheet.Actions>
    </sk:SkUiSheet>
</sk:SkUiGrid>
```

Pickers' popups in a sheet, without a popup library: `SkUiSheetPopupPresenter` (app-wide `SkUiPopups.Presenter`, `UseSkiaUi(options => options.PopupPresenter = new SkUiSheetPopupPresenter())`, or per picker `PopupPresenter`) shows each popup in a sheet fitted to it, on the anchor's surface ([Popups.md](../design/Popups.md#popups-in-a-sheet)).

## Key properties

| Member | Type | Default | Notes |
| --- | --- | --- | --- |
| `Content` | `View?` | `null` | Content property; a drawn view (Core content through an `SkUiCoreHost`) |
| `Edge` | `SkUiSheetEdge` | `Bottom` | `Bottom`, `Start`, `End` |
| `Detents` | `IList<SkUiSheetDetent>` | half, full | `Fraction(d)`, `Height(dips)`, `FitContent`; XAML text `"Fit, 50%, 320"` |
| `SelectedDetentIndex` | `int` | `0` | Two-way |
| `IsOpen` | `bool` | `false` | Two-way |
| `IsModal` | `bool` | `true` | Scrim, focus trap, the page out of the semantics tree |
| `ScrimColor` | `Color?` | `null` | The look's `SheetScrimColor` |
| `DismissOnScrimTap`, `IsDragEnabled`, `HasGrabber` | `bool` | `true` | |
| `CornerRadius` | `double` | `-1` | The look's |
| `Presentation` | `SkUiSheetPresentation` | `Sheet` | `Sheet`, `Dialog`, `Auto` |
| `Title`, `Description` | `string?` | `null` | |
| `Actions` | `View?` | `null` | A drawn row below the content |
| `OpenAsync()`, `CloseAsync()`, `Close(result)` | | | Complete when the motion ends |
| `ShowAsync<TResult>(anchor, content, configure, token)` | static | | On the surface root's overlay layer |
| `Opened`, `Closed`, `DetentChanged` | events | | `SkUiSheetClosedEventArgs`, `SkUiSelectedIndexChangedEventArgs` |

## Look

`DrawSheet` (`SkUiSheetPaint`: bounds, background, resolved corners, dialog or not) and `DrawSheetGrabber` (`SkUiSheetGrabberPaint`), with `SheetPainter` / `SheetGrabberPainter` to replace them; sizes `DefaultSheetCornerRadius` (16; Material 3 28, iOS 10, Fluent 8), `SheetTopMargin` (iOS 10), `SheetMaximumWidth`, `SideSheetMaximumWidth`, `SheetDialogMaximumWidth`, `SheetDialogBreakpoint`, `SheetDialogMargin`, `SheetGrabberSize` (36 × 4; Material 3 32 × 4, iOS 36 × 5), `SheetGrabberBandHeight`; `SheetScrimColor`; `GetSheetShadow(isDialog)` (a dialog's: the window popups'); transitions `Sheet` and `SheetDialog`.

## Accessibility

The grabber is a button ("Drag handle", `SkUiStrings.SheetGrabberText`) that moves the sheet to its next detent (round from the tallest to the lowest), with increment and decrement for the next detent up or down (VoiceOver; not offered to TalkBack); it is not a Tab stop. Screen readers read the grabber, then the title, the description, the content and the actions, and Tab goes from the content to the actions, whatever order the properties are set in and when (also while the sheet is open); each part is painted over the ones before it. The scrim is out of the semantics tree. With an `AutomationId` on the sheet, the scrim's is the sheet's plus `SkUiSheet.ScrimAutomationIdSuffix` (`_Scrim`) and the grabber's plus `GrabberAutomationIdSuffix` (`_Grabber`), so UI tests can tap them (the scrim as an id-only element while `SkUiAccessibility.ExposeAutomationIds`). The open sheet's panel is a pane for screen readers (1.20): TalkBack reads its title when it appears (Android's pane title; "Sheet", or "Dialog" for the dialog presentation, without a `Title`: `SkUiStrings.SheetPaneText`, `DialogPaneText`) and offers its dismiss action, VoiceOver reads the title part (an untitled sheet announces "Sheet" or "Dialog" when it opens) and its escape gesture (two-finger scrub) closes it, and Narrator reads a modal sheet as a dialog, a landmark of its own. Each closes the topmost sheet, as Back and Escape do.

## Limits

- Drawn inside its surface. Hosted native views it covers (`SkUiMauiContentView`) are frozen while it does: drawn as snapshots under it, they take no input, and a focused one is unfocused (all of them under a modal sheet's scrim; under one that is not modal, those its panel covers). See [SkUiMauiContentView](SkUiMauiContentView.md#how-it-works). It cannot cover native chrome outside the surface (a Shell tab bar, a navigation bar). It covers a drawn bottom bar in the same surface. A surface that is not the whole page (a drawn card among native views) shows its sheets inside that card.
- A Core sheet is not placed in a Core tree (1.20): it shows over its anchor's surface with `ShowAsync` ([Core twin](#core-twin-skuicoresheet)).
- Lower detents translate the sheet; they do not lay its content out at the detent's height.

## Core twin (`SkUiCoreSheet`)

`SkUiCoreSheet` (1.20) is the sheet on Core nodes: the same properties (`Detents` is an `IReadOnlyList<SkUiSheetDetent>`, set with `SetDetents`; `Content` and `Actions` are Core nodes), fluent `Set*` methods, events, results and behaviour. Both layers run one shared controller over the same engine, so motion, detents, the scrim, the dialog and side presentations, the modal pane, Back, Escape, the screen readers' pane and the native views it freezes work alike, and its parts (the track, the panel, the grabber, the scrim) are Core nodes drawn by the same look methods.

It is not placed in a Core tree: it shows over the whole surface of a Core anchor, on the surface root's overlay layer inside an internal host, and is taken off when it closes.

```csharp
// Built and configured for one showing.
var choice = await SkUiCoreSheet.ShowAsync<string>(anchor, breakList, sheet => sheet
    .SetTitle("Take a break")
    .SetDetents(SkUiSheetDetent.FitContent));

// A sheet the app keeps (a form whose fields keep what was typed), shown again each time.
var form = new SkUiCoreSheet().SetTitle("Edit the shift").SetContent(fields).SetActions(save);
save.Clicked += (_, _) => form.Close(fields.Summary);
var saved = await form.ShowAsync<string>(anchor);
```

Sheets of both layers stack in the order they opened: an `SkUiSheet` opened from a Core sheet goes over it and the other way round, and Back and Escape close the topmost. `ShowAsync` throws when the anchor is in no surface or the sheet already shows; `IsOpen = false`, `Close` and `CloseAsync` close it, and `IsOpen` or `OpenAsync` opens one that is closing again.

## Related

[Popups.md](../design/Popups.md) · [`SkUiPicker`](SkUiPicker.md) · [`SkUiSwipeView`](SkUiSwipeView.md) · Gallery: `SheetDemoPage`, `CoreSheetDemoPage` · Leak scenarios: `SheetOpenedAndClosed`, `CoreSheetOpenedAndClosed`
