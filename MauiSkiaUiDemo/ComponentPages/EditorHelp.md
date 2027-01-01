# Component page editor help

The (?) next to a component page's editor shows a description. An editor named after a property shows the property's XML
documentation (SkiaUi's, else MAUI's), embedded at build time. This file describes the editors that set up a scenario
rather than one property, and replaces a property's text where the demo needs its own.

Each `## Page.Editor` section is the description of one editor: the page's class name and the editor's title as shown.
`ComponentDemoPage.` sections are for the editors every page has. Formatting: paragraphs, `-` and `1.` lists, `**bold**`,
`*italic*`, `` `code` `` and `[links](https://example.com)`.

## ComponentDemoPage.Background brush

The `Background` of both previews: a solid color (the page's fill), or a linear or radial gradient brush. Drawn controls
paint a gradient like MAUI's native ones, clipped to their shape.

## ComponentDemoPage.WidthRequest

The width both previews request. The switch sets it: on, the slider's value; off, `-1` (unset), the control's own
width (**Own**). Pages that test a control at a given width start with it on; Reset returns to how the page started.

## ComponentDemoPage.HeightRequest

The height both previews request. Off (`-1`, unset) the control has its own height (**Own**), as it sizes itself: the
preview area grows with it (a picker whose tokens wrap, a label with more lines, an expander opening). A scroller or
anything holding a whole page fills the preview area instead (**Fill**); drag the splitter under the area to resize it.
The switch sets a fixed height, the slider's value within the page's range. A control without a height of its own (an
empty view) starts with it on, as do pages that show how a control fits a given height (an image's aspect, a splitter).

## ViewDemoPage.ToolTip

MAUI's attached tooltip (`ToolTipProperties.Text`) on the drawn view. With a mouse or trackpad (Mac Catalyst, Windows, an
iPad's pointer), resting the pointer on the preview shows it as a system tooltip; phones show none.

## GestureRecognizersDemoPage.Recognizer

The MAUI gesture recognizer both previews get, in their `GestureRecognizers`. The drawn view runs it in SkiaUi's gesture
arena; the native `BoxView` runs it through MAUI's platform code. Each side shows the last event it raised:

- `Tap`, `DoubleTap`, `TripleTap`: `TapGestureRecognizer` with 1, 2 or 3 `NumberOfTapsRequired`.
- `SecondaryTap`: `Buttons="Secondary"`, a right click (mouse, trackpad or pen).
- `Swipe`, `Pan`, `Pinch`: the status, totals, direction or scale MAUI reports.
- `Pointer`: entered, moved and exited while a mouse or trackpad hovers; pressed and released for both buttons.

## ButtonDemoPage.ToolTip

MAUI's attached tooltip (`ToolTipProperties.Text`) on both buttons. With a mouse or trackpad (Mac Catalyst, Windows, an
iPad's pointer), resting the pointer on a button shows it as a system tooltip; phones show none.

## ButtonDemoPage.ContentLayout spacing

The space between a button's image and its text (`ContentLayout.Spacing`, MAUI's `ButtonContentLayout`). Pick an image
first: without one there is nothing to space.

## ButtonDemoPage.CanExecute

Whether the buttons' `Command` can execute. When it cannot, the button is disabled as MAUI's is: dimmed, and taps are
ignored (`IsEnabled` stays as set).

## LabelDemoPage.FontFeatures

The OpenType features the label's font has (`SkUiFontFeatures.SupportedBy`), each with its name and description
(`SkUiFontFeature.Info`); pick any number. Features the font applies by default (kerning, ligatures) are offered turned off;
those the shaper needs for a script are not listed. The list follows the `FontFamily` editor: try Open Sans (figures,
fractions), Lobster (ligatures, kerning) or Roboto Mono (small caps) with the "Figures and ligatures" script sample. In code:
`label.FontFeatures = [SkUiFontFeature.TabularFigures, SkUiFontFeature.Kerning.Disabled]`.

## LabelDemoPage.SkUiSpan.ShowsPressEffect (Links, Mixed RTL)

SkiaUi only: whether a tappable span (one with a tap gesture, as a link) shows the look's highlight while it is pressed: a
rounded box in the span's text color behind its glyphs, one per line it wraps over. It does nothing for spans without a tap
gesture, so the editor is enabled only for the `FormattedText` samples with links: **Links** and **Mixed RTL**. Press and
hold a link in the drawn label to see it; HTML links (`TextType = Html`) show it too. In code:
`SkUiSpan.SetShowsPressEffect(span, false)` (XAML: `skui:SkUiSpan.ShowsPressEffect="False"`); Core: `SetShowsPressEffect(false)`.

## LabelDemoPage.FitGroup buttons

SkiaUi only: three buttons 84 DIPs wide whose captions shrink to fit (`ShrinkToFit`). Alone, the long caption shrinks and the
short ones keep their size; sharing an `SkUiTextFitGroup` (the `FitGroup` editor above), all three are drawn at the
smallest scale among them, so the row reads as one size. In code: `var group = new SkUiTextFitGroup();` then
`button.FitGroup = group` on each (XAML: a group in resources, `FitGroup="{StaticResource Captions}"`).

## EntryDemoPage.FontFeatures

The OpenType features of the field's font (`SkUiFontFeatures.SupportedBy`), with their names and descriptions; pick any
number. Tabular figures (`tnum`) keep a typed amount from shifting as digits change.

## LabelDemoPage.Script

Sample texts in other scripts, written into the `Text` editor: Arabic and Hebrew (right to left, and mixed with Latin),
Devanagari, CJK and emoji. They exercise text shaping, bidirectional layout and font fallback against the native label.
**HTML** is markup for `TextType = Html`.

## ImageDemoPage.Placeholders (SkiaUi)

SkiaUi only: images shown in place of the source (`SetPlaceholders`): a spinner while it loads, and a warning glyph when it
fails. Pick a slow or broken sample to see them.

## ImageDemoPage.Core image, same MAUI source (SkUiCoreImage.SetSource)

A Core-layer image node given the same MAUI `ImageSource` as the previews: both layers share one image loader and cache.

## ImageDemoPage.Clear memory cache

Empties SkiaUi's in-memory image cache (`SkUiImageCache.ClearMemoryCache`); images on screen keep their pixels until they
load again.

## ImageDemoPage.Clear all image caches

Empties the in-memory and the on-disk image caches (`SkUiImageCache.ClearAsync`): the next load downloads again.

## IndicatorViewDemoPage.IndicatorStyle (look)

The look's style for every indicator view of the app (`DefaultSkUiLook.IndicatorStyle`): `Dots`, `Pill` (Material's) or
`Pips` (Fluent's pips pager: small dots, the selected one and one under the mouse larger). `Default` is the look's own.
Pair `Pips` with `NavigationButtonVisibility` for its previous / next buttons.

## NumericEntryDemoPage.Button texts

Texts on the stepper buttons instead of the minus and plus glyphs (`DecrementText` / `IncrementText`).

## PickerDemoPage.Field shows a short text (SelectedItemDisplayBinding)

The field shows a short form of the chosen item (a currency's code) while the list shows whole names
(`SelectedItemDisplayBinding`, a binding on the item, as MAUI's `ItemDisplayBinding`).

## PickerDemoPage.Items 2 and 4 cannot be chosen (ItemEnabledBinding)

`ItemEnabledBinding`: a binding on each item that tells whether it can be chosen. Disabled items are dimmed in the list
and skipped by the keyboard and the wheels.

## PickerDemoPage.PopupHeaderTemplate / PopupFooterTemplate

Views above and below the list in the popup (`PopupHeaderTemplate`, `PopupFooterTemplate`): a hint, a search field,
a total.

## PickerDemoPage.Search matches the start (SearchFilter)

`SearchFilter`: the app's own match for the list's search (`IsSearchEnabled`), a function of the item and the phrase.
Here an item matches when its name starts with the phrase; without it, when its text contains the phrase, ignoring case
and accents.

## PickerMultipleDemoPage.Spider Monkey cannot be chosen (ItemEnabledBinding)

`ItemEnabledBinding`: a binding on each item that tells whether it can be chosen. A disabled item is dimmed, cannot be
checked, and is left out by *Select all*.

## MultiColumnPickerDemoPage.Columns loop

Each column's wheel wraps around from its last item to its first (the columns' `Loop`).

## MultiColumnPickerDemoPage.Column 1 Width

A fixed width for the first column (its `Width`); -1 sizes it as the other columns.

## MultiColumnPickerDemoPage.Column headers

A header text above each column's wheel (the columns' `Header`).

## PickerWheelsDemoPage.Columns

Two sets of columns from a recurring-schedule editor: "every [n] [unit]" (two wheels) and "distribute [n] [unit] before [start / due
date]" (three). The readout below the preview follows the columns' choice.

## PickerWheelsDemoPage.Number column loops

The first column's wheel wraps around from its last number to its first (the column's `Loop`).

## DatePickerDemoPage.Range (MinimumDate / MaximumDate)

The dates that can be chosen, from `MinimumDate` to `MaximumDate`: MAUI's default range (1900 to 2100), this year, or today
and the next 90 days. The wheels and the field stay inside the range.


## CalendarDemoPage.Range: from today

Sets `MinimumDate` to today: earlier days are dimmed and cannot be chosen, and the page cannot move before this month.

## CalendarDemoPage.RangeSelectionTarget

In range selection, which end a tap sets: `Auto` (the first tap starts a range, the second ends it), `Start` (the tap sets the first
day, then the target moves to `End`) or `End` (the tap sets the last day). An app shows "Start" and "End" fields above the calendar
and binds the target to the one that is selected.

## CalendarDemoPage.Weekdays only (DateEnabled)

A rule of the app's (`DateEnabled`) that allows Monday to Friday: Saturdays and Sundays are dimmed and a tap on one only raises
`DateTapped`.
## DateRangePickerDemoPage.Days that can be chosen

Days left out: every day can be chosen, today and later only (`MinimumDate`), or every day but the 10th and 20th of each month
(`BlackoutDates`, booked nights). Turn off `AllowsDisabledDaysInRange` to keep a range from running over a booked night.

## DatePickerDemoPage.Days that can be chosen

Days left out inside the range: every day can be chosen, weekdays only (`DateEnabled`, a function of the date), or every
day but the 1st and 15th of each month (`BlackoutDates`, a list). Days left out are dimmed on the wheels.

## DatePickerDemoPage.Formatting culture

The culture both pickers write and order dates and times with. "Device" keeps the culture .NET made from the device's
locale: the drawn picker then also takes the platform's date and time settings .NET leaves out (an Apple region
override, the 24-hour setting), as the native picker does. A culture from the list is set as an app with its own
language sets one (`CultureInfo.CurrentCulture`): both pickers use that culture's own patterns. Leaving the page puts
the device's culture back.

## TimePickerDemoPage.Formatting culture

The culture both pickers write and order dates and times with. "Device" keeps the culture .NET made from the device's
locale: the drawn picker then also takes the platform's date and time settings .NET leaves out (an Apple region
override, the 24-hour setting), as the native picker does. A culture from the list is set as an app with its own
language sets one (`CultureInfo.CurrentCulture`): both pickers use that culture's own patterns. Leaving the page puts
the device's culture back.

## TimePickerDemoPage.Range (MinimumTime / MaximumTime)

The times that can be chosen, from `MinimumTime` to `MaximumTime`: the whole day, or opening hours (9:00 to 17:30).

## DateTimePickerDemoPage.Range (MinimumDate / MaximumDate)

The dates and times that can be chosen: the default range, or from the next quarter hour to two weeks later.

## DateTimePickerDemoPage.Weekdays only (DateEnabled)

`DateEnabled`: a function of the date that tells whether it can be chosen; here Saturdays and Sundays cannot.

## RadioButtonDemoPage.Content

What each radio button shows: a string (drawn as the button's text) or a view (drawn as its content).

## RadioButtonTemplateDemoPage.Content

What each radio button shows inside its `ControlTemplate`: a string, or a view placed by the template's
`ContentPresenter`.

## ContentViewDemoPage.HasContent

Sets the content view's `Content`, or clears it (an empty content view draws only its background and padding).

## ContentViewDemoPage.Title

The page model's title, bound to the heading inside the content view (`BindingContext` flows to the content).

## ContentViewDemoPage.WhenShown

The tab sections' `ContentLoading`: `WhenShown` creates a section's content from its `ContentTemplate` only when the
section is first shown (switch tabs to see the counts); off, every section is created at once (`Immediate`).

## ContentViewDemoPage.DelayMs

The sections' `ContentLoadingDelay`: how long a shown section waits before it creates its content, so switching tabs
quickly does not build every tab on the way.

## ContentViewDemoPage.FadeIn

The sections' `ContentLoadedAnimation`: content created when shown fades in instead of popping in.

## AlternateContentViewDemoPage.Animation

How the view switches between its content and the alternate one: at once, fading, or sliding
(`BeforeStateChangeAnimation` on the outgoing view, `AfterStateChangeAnimation` on the incoming one).

## AlternateContentViewDemoPage.Name

The bound model's name, shown by both the content and the alternate content (they share the `BindingContext`).

## ShimmerDemoPage.Switch animation

How the skeleton turns into the content when `IsLoading` goes off: at once, fading the skeleton out, or a cross-fade
(`BeforeStateChangeAnimation`, `AfterStateChangeAnimation`).

## CoreShimmerDemoPage.Switch animation

How the skeleton turns into the content when `IsLoading` goes off: at once, or fading the skeleton out
(`BeforeStateChangeAnimation`).

## ShimmerContentDemoPage.Empty texts while loading

Clears the names and messages, as a feed whose data has not arrived yet: empty labels still draw placeholder lines (one
per name, two per message), so the skeleton keeps the layout of the loaded feed.

## ExpanderNestingDemoPage.All expanders

Expands or collapses every expander on the page at once, outer and nested.

## SwipeViewDemoPage.Card corner radius

The corner radius of the swiped card, the content of both views. With `SwipeTransitionMode` set to `Reveal` the items lie
under the card, so they show in its rounded corners while they are open or moving, and not at all while it is closed.

## SwipeItemViewDemoPage.Reply can execute

Whether the Reply item's `Command` can execute; when it cannot, the item is dimmed and ignores taps.

## SwipeViewListDemoPage.Delete Mode

The `Mode` of the rows' delete items: **Reveal** shows the item to tap; **Execute** deletes the row once swiped past the
threshold.

## SwipeViewListDemoPage.Close before archiving

The drawn rows' Archive item awaits `CloseAsync()` before it removes the message: the row slides back, then goes. Off, the
row is removed at once. MAUI's `SwipeView` has no `CloseAsync`, so the native rows always go at once.

## BorderDemoPage.Stroke gradient

A linear gradient brush as the border's `Stroke` instead of a solid color.

## LayoutDemoPage.BoxOnTop

Raises the box's `ZIndex` above the ellipse: it is drawn over the ellipse and takes taps where they overlap.

## LayoutDemoPage.EllipseOpacity

The ellipse's `Opacity`: it fades, and taps still reach it while it is not transparent to input.

## LayoutDemoPage.EllipseInputTransparent

The ellipse's `InputTransparent`: taps on it go through to the box below.

## GridDemoPage.FirstColumn

The first column's `Width` (`ColumnDefinitions[0]`): `Auto` (as wide as its content), `*` (a share of the room) or a fixed
64.

## GridDemoPage.SpanLastCell

The last cell's `Grid.ColumnSpan`: across both columns, or one.

## GridDemoPage.FirstCellVisible

The first cell's `IsVisible`: a hidden child takes no room, and `Auto` rows and columns shrink to the others.

## CoreGridDemoPage.FirstColumn

The first column's `Width`: `Auto` (as wide as its content), `*` (a share of the room) or a fixed 64.

## CoreGridDemoPage.SpanLastCell

The last cell's column span: across both columns, or one.

## CoreGridDemoPage.FirstCellVisible

The first cell's `IsVisible`: a hidden child takes no room, and `Auto` rows and columns shrink to the others.

## GridSplitterDemoPage.Splitter background

Both splitters' `Background`: the page's fill, or none (the panes show through around the grip).

## GridSplitterDemoPage.Thin splitters (1 DIP)

Both splitters 1 DIP thick (`WidthRequest` / `HeightRequest`): the panes meet with no gap. The touch area keeps the
look's `DraggerTouchThickness` (or `TouchThickness`), centered on the splitter and over the panes, and the grip draws
over them; the splitters are added after the panes so they are on top.

## GridSplitterDemoPage.Left column

The left column's `Width`. Between two star columns a drag changes their star weights, so they keep sharing a resized
page; next to an `Auto` or fixed column it sets that column's width in DIPs and the star column takes the rest.

## GridSplitterDemoPage.Left column MinimumLength

`SkUiGridSplitter.MinimumLength` on the left column's definition: the narrowest a drag leaves it. MAUI's definitions
have no minimum of their own, so it limits the splitter only, not the grid's layout.

## GridSplitterDemoPage.Top row MaximumLength

`SkUiGridSplitter.MaximumLength` on the top row's definition: the tallest a drag makes it (at the slider's end, no limit).

## CoreGridSplitterDemoPage.Thin splitters (1 DIP)

The splitters 1 DIP wide, on the column separators, or the look's 16 DIPs inside the end of each header cell. A thin
splitter's touch area and grip reach over the cells on both sides.

## CoreGridSplitterDemoPage.Splitters down the whole table

Each column splitter spans every row (`RowSpan`), shows its line (`ShowsLine`) and keeps its grip in the header
(`GripAlignment` `Start`); the table's column separators are hidden, as the splitters' lines take their place. A splitter
merges no cells: the table still draws its row separators across it.

## CoreStateContainerDemoPage.Animation

How the container switches between its content and a state: at once, fading, or growing (the new state scaled
vertically from 0.6, a Core ScaleY animation).

## StateContainerDemoPage.Animation

How the container switches between its content and a state view: at once, fading, or sliding (the state change
animations).

## StateContainerDemoPage.CurrentState

The attached `CurrentState` (as the Community Toolkit's StateContainer): the name of the state view to show instead of the
content (*Loading*, *Error*, *Empty*), or none for the content.

## WrapLayoutDemoPage.TallFirstChip

Makes the first chip taller (`HeightRequest = 44`): its row grows, and the other chips are placed in it by their
`VerticalOptions`.

## WrapLayoutDemoPage.ChipsVerticalOptions

The other chips' `VerticalOptions`: where they sit in a row taller than they are (turn on *TallFirstChip*).

## WrapLayoutDemoPage.Chip3.Text

The third chip's text: as it grows or shrinks, its row re-wraps and later chips move between rows.

## WrapLayoutDemoPage.Chip3.Width

The third chip's `WidthRequest`; 0 for its natural width.

## TileLayoutDemoPage.OverflowTile

Sets an `OverflowTemplate`: a dimmed "+N" over the last photo when the photos need more than `MaximumRows`; off, the rows
are only cut. Tap it to see `OverflowTapped`.

## TileLayoutDemoPage.SecondPhotoVisible

The second photo's `IsVisible`: a hidden photo takes no tile, and the others move up one.

## CoreTileLayoutDemoPage.OverflowTile

Sets an `OverflowTemplate` (a function that makes the node): a dimmed "+N" over the last photo when the photos need more
than `MaximumRows`; off, the rows are only cut. Tap it to see `OverflowTapped`.

## CoreWrapLayoutDemoPage.FirstChipVisible

The first chip's `IsVisible`: a hidden chip takes no room, and the others move up.

## CoreWrapLayoutDemoPage.Chip3.Text

The third chip's text: as it grows or shrinks, its row re-wraps and later chips move between rows.

## CoreWrapLayoutDemoPage.Chip3.Width

The third chip's `Width`; 0 for its natural width.

## CoreWrapLayoutDemoPage.Chip3.Height

The third chip's `Height`; 0 for its natural height.

## HorizontalShrinkLayoutDemoPage.Layout

Read only: how much of the gray preview area the layout (white) takes, and whether it lays out as a plain stack (its
children fit) or shrinks its shrinkable children.

## VerticalShrinkLayoutDemoPage.Layout

Read only: how much of the gray preview area the layout (white) takes, and whether it lays out as a plain stack (its
children fit) or shrinks its shrinkable children.

## CoreHorizontalShrinkLayoutDemoPage.Layout

Read only: how much of the gray preview area the layout (white) takes, and whether it lays out as a plain stack (its
children fit) or shrinks its shrinkable children.

## CoreVerticalShrinkLayoutDemoPage.Layout

Read only: how much of the gray preview area the layout (white) takes, and whether it lays out as a plain stack (its
children fit) or shrinks its shrinkable children.

## HorizontalShrinkLayoutDemoPage.Label2.Text

The second label's text: edit it to watch the row switch between a plain stack (it fits) and shrinking (too long).

## CoreHorizontalShrinkLayoutDemoPage.Label2.Text

The second label's text: edit it to watch the row switch between a plain stack (it fits) and shrinking (too long).

## PathDemoPage.RenderTransform rotation

Rotates both paths with a `RotateTransform` as their `RenderTransform`: the geometry turns around (60, 50) before it is
stretched and stroked.

## ScrollViewDemoPage.ContentHeight

The `HeightRequest` of the scrolled content (not of the scroll view): taller content scrolls further.

## ScrollViewDemoPage.ContentWidth

The `WidthRequest` of the scrolled content (not of the scroll view): wider content scrolls sideways with a horizontal
`Orientation`.

## ScrollViewDemoPage.Thumb color

The scroll bars' thumb color (`VerticalScrollBar.ThumbColor`, `HorizontalScrollBar.ThumbColor`): the look's, or the accent.

## ScrollViewDemoPage.ScrollToPosition

Where *Scroll to row 8* puts the row (`ScrollToAsync(element, position, …)`): `MakeVisible` scrolls only as far as
needed; `Start`, `Center` and `End` align it in the viewport.

## VirtualScrollViewDemoPage.ScrollToPosition

Where *Scroll to the middle item* puts the item: `MakeVisible` scrolls only as far as needed; `Start`, `Center` and `End`
align it in the viewport.

## VirtualScrollViewDemoPage.Variable heights

Rows of four different heights instead of one: positions past the realized rows are estimated until they are measured.

## VirtualScrollViewDemoPage.Heights from QueryItemSize

SkiaUi only: `QueryItemSize` gives every row its height from its item before it is created, so the extent, the scroll bar
and scrolling to the middle item are exact from the first frame, without measuring the rows on the way.

## VirtualScrollViewDemoPage.ItemExtent = 56

SkiaUi only: `ItemExtent` declares every row 56 tall, so positions are known without measuring rows (the fastest scrolling
and scrolling to an index).

## CollectionViewDemoPage.No items (empty view)

Clears the items: both lists show their `EmptyView`.

## CollectionViewDemoPage.Load more near the end

Appends a page of orders when the list nears its end (`RemainingItemsThresholdReached`); off, the list ends.

## CollectionViewLayoutsDemoPage.Layout

The `ItemsLayout`: a vertical list, a vertical grid of two or three columns (`GridItemsLayout.Span`), or a horizontal list.

## ItemsLayoutDemoPage.ItemsLayout

The one `ItemsLayout` object both lists get, as MAUI's XAML strings name them: a vertical or horizontal
`LinearItemsLayout`, or a `GridItemsLayout` of two columns (rows, horizontally). The snap point editors below set its
`SnapPointsType` and `SnapPointsAlignment`.

## ItemsLayoutDemoPage.Insert 3 at the start

Inserts three cards before the first: with `KeepItemsInView` what shows stays in place, with `KeepScrollOffset` it moves
down by three cards, with `KeepLastItemInView` both lists scroll to their end.

## ItemsLayoutDemoPage.Add one at the end

Appends a card: with `KeepLastItemInView` both lists scroll to it.

## ReorderDemoPage.CanReorderItems

Lets the user move tasks: on a phone a long press lifts one, with a mouse a press and drag. The other tasks move aside as it
passes them, and the list scrolls when it is held near an end. Both lists show the same tasks, so a move in one shows in
the other. Screen readers offer "Move up" and "Move down" on each task.

## ReorderDemoPage.ItemsLayout

A list, a grid of two columns, or a horizontal list: in a grid a lifted task moves freely and the others take their
neighbours' cells.

## ReorderDemoPage.IsGrouped

The same tasks in two groups, "Today" and "Later". Group headers do not move.

## ReorderDemoPage.CanMixGroups

In grouped lists, whether a task can move to the other group (off: it stays in its own).

## ReorderDemoPage.Drag handles (SkiaUi)

Gives the SkiaUi tasks a drag handle (≡, `SkUiCollectionView.IsReorderHandle`) at their end: a press on it lifts the task
at once, with no long press. The rest of the row no longer lifts it: a long press there is the row's own (it shows the
task under the lists), and a drag there scrolls.

## ReorderDemoPage.Reset the order

Puts the tasks back in their first order.

## CarouselViewDemoPage.Cover flow RotationAngle

How far the side items turn with the *Cover flow* `ItemEffect` (`SkUiCoverFlowEffect.RotationAngle`, degrees).

## CarouselViewDemoPage.Load more at the end (RemainingItemsThreshold = 2)

Appends items when the carousel is two items from its end (`RemainingItemsThreshold`, `RemainingItemsThresholdReached`):
an endless feed.

## RefreshViewDemoPage.Refresh takes (s)

How long the demo's refresh (the `Command`) runs before it sets `IsRefreshing` back off.

## ShimmerRowsDemoPage.Loading

`IsLoading` of every row's shimmer: the rows show their skeletons while it is on.

## VirtualHorizontalStackLayoutDemoPage.Widths from QueryItemSize

`QueryItemSize` gives every card its width from its photo before it is created: the extent and scrolling to the middle
card are exact at once. Off, cards are measured as they come into view and the rest are estimated from their average.

## VirtualHorizontalStackLayoutDemoPage.Insert a card after the first shown

Inserts a grey card after the first card that shows. In `Loop` mode (since 1.21) the cards the insertion does not touch keep their views: the status's "cards created" grows by about one, not by every card that shows.

## VirtualHorizontalStackLayoutDemoPage.Right to left

The scroller's `FlowDirection`: right to left, the first card is at the right edge and the strip scrolls towards the left.

## CoreVirtualStackLayoutDemoPage.Horizontal

`SetOrientation(StackOrientation.Horizontal)` on the stack and a horizontal scroller around it: one Core class runs both
directions (the SkUi layer has a class for each). Sizes are forgotten and measured again along the new axis; the rows are
rebound with a width instead of a height.

## CoreVirtualStackLayoutDemoPage.Right to left

The scroller's `FlowDirection`: in a horizontal stack, right to left puts the first item at the right edge and the strip
scrolls towards the left.

## VirtualVerticalStackLayoutDemoPage.Source

Where the items come from: a collection that grows a page at a time (`ItemsSource`, `RemainingItemsThreshold`), or an
endless factory that makes the item for an index (`SetItemFactory`).

## CoreTableDemoPage.HeaderRowBackground

The first row's background (`SetRowBackground(0, …)`), drawn behind its cells across the whole row.

## CoreTableDemoPage.ShowColumnTint

The first column's background (`SetColumnBackground(0, …)`); where a row background crosses it, `TrackBackgroundOrder`
decides which is on top.

## TouchTargetsDemoPage.Gap between icons

The space between neighbouring icons. With a touch area larger than half the gap, the areas overlap: a press in the
overlap taps the nearer icon, and a press on an icon always taps that icon.

## TouchTargetsDemoPage.Show touch areas

Tints each icon's touch area: its rectangle grown by `HitSlop`, or by `MinimumTouchTargetSize` where that adds more. The
tinted squares take no input; screen readers frame the icons the same way.

## CorePressEffectDemoPage.Details can execute

Whether the Details button's command can execute. When it cannot, the button is disabled, and the card around it is not
pressed by taps on it either.

## CorePressEffectDemoPage.Fade on press

Sets `PressFeedback` of every card, chip and tile to `Fade`: instead of the look's dim or ripple, a pressed control and its
children fade to the look's `PressedContentOpacity` (0.4), composited without re-recording. The dark remove disc always
fades: a dark tint would hardly show on it.

## EdgeToEdgeScrollingDemoPage.Content

What scrolls under the bars: a collection view with a sticky header and pull to refresh, a grouped list with sticky group
headers, or a scroll view with a text field at its end.

## EdgeToEdgeScrollingDemoPage.ViewportInsets

Passes the bars' sizes to `ViewportInsets`. Turned off, the first and last rows stay under the bars, and the scroll bar,
snap points, the sticky parts and the refresh indicator work against the covered edges.

## EdgeToEdgeScrollingDemoPage.Top bar height

The height of the translucent top bar. Its size goes to `ViewportInsets`; while scrolled, what shows stays in place.

## EdgeToEdgeScrollingDemoPage.Bottom bar height

The height of the translucent bottom bar. Its size goes to `ViewportInsets`; a soft keyboard counts instead of it when it
reaches higher.

## EdgeToEdgeScrollingDemoPage.IsStickyHeader

The collection view's header stays pinned under the top bar, drawn inside the insets, instead of scrolling with the rows.

## EdgeToEdgeScrollingDemoPage.Scroll to row (Start)

Scrolls to the row with `ScrollToPosition.Start`: it lands right below the top bar, not under it.

## ScrollEffectsDemoPage.Recipe

Which scroll-linked recipe the preview shows:

- **Collapsing header:** a picture over the list clipped from 200 to 56 DIPs as it scrolls, moving up at half speed, and
  growing when the list is pulled past its top.
- **Header and footer by direction:** the collection view's sticky header shrinks while the list scrolls down and opens on
  any scroll up; the sticky footer slides out. One shared reveal drives both.
- **Floating button:** slides out and fades while the list scrolls, either way, in step with it (88 DIPs of scrolling hide
  it), and comes back, animated, when the list comes to rest: a `WhileScrolling` reveal.
- **Extended button:** a capsule that shrinks to its icon at its trailing end; the label fades, the shadow follows.
- **Fading toolbar:** the toolbar's title fades in once the list's big title has scrolled under it.
- **Core nodes:** Core nodes following the same list, by offset and by direction.

All of it runs on the render thread: nothing is recorded again while the list scrolls.

## ScrollEffectsDemoPage.Reveal: show

Calls `Show()` on the reveal the recipe uses: the views it drives animate back in (over its `Duration`), and the next scroll
takes over again. Recipes with a reveal: header and footer by direction, floating button, extended button and Core nodes;
the others say they have none.

## ScrollEffectsDemoPage.Reveal: hide

Calls `Hide()` on the reveal the recipe uses: the views it drives animate out (near the top of the list, a direction reveal
with `ShowsNearStart` stays shown). `Response`, `Distance` and `ShowsNearStart` above set the direction reveal; the floating
button's reveal is `WhileScrolling`.

## ScrollEffectsDemoPage.Reduce motion

Sets `SkUiMotion.ReduceMotion` for the app while the page is open. Fades and clips still run; parallax and scaling hold
their start, and a triggered reveal's show and hide jump halfway while fades still run.

## ScrollEffectsDemoPage.SnapsToEnds

The collapsing header and the Core bar never stop half collapsed: a drag, fling or wheel scroll that would come to rest
inside their range settles fully open or fully collapsed (`SkUiScrollEffect.SnapsToEnds`).

## OverlayScrollingDemoPage.Check native placement

Compares every native view with where the drawn tree places it, also with the soft keyboard up, and reports the views
that are off.

## VectorIconsDemoPage.File

The `.svg` in `Source` of every icon on the page, a `MauiAsset` under Resources/Raw. The gear and the check are all `currentColor`, so `Color` recolors them; the flag's pole follows `Color` and its flag keeps the color written in the file. The gradient cannot be drawn: no icon shows, and the status shows the `LoadError` naming it. A debugger reports the exception behind it as first-chance; the loader catches it.

## VectorIconsDemoPage.Size

`SkUiVectorImageSource.Size`: the icon's longest edge in DIPs; 0 is the file's size. With `Aspect.Center` the preview draws the icon at this size. The other aspects scale it to the view, so `Size` only changes what the view measures: choose one and resize the preview to see the icon drawn again in exact pixels.

## VectorIconsDemoPage.Sizes

One file in views of 16 to 96 DIPs, each drawn in exact pixels at its view's size: no scaled bitmaps and no density files.

## VectorIconsDemoPage.Button and slider thumb

The same source in other image properties: `SkUiButton.ImageSource` and `SkUiSlider.ThumbImageSource`. These draw at its `Size`.

## VectorIconsDemoPage.Both layers

`SkUiImage` with `SkUiVectorImageSource`, then `SkUiCoreImage` with `SkUiImageSource.FromVector`. Both share one cached image.

## VectorIconsDemoPage.Dark mode

Sets the app's theme. The icons below use `AppThemeBinding` on `Color`, so they draw again in the new color, keeping the old one shown until then.

## VectorIconsDemoPage.Follows the theme

`Color="{AppThemeBinding Light=Black, Dark=White}"` on a tile whose background follows the theme too.

## DataGridDemoPage.Columns

How many columns the grid has. Only those near the viewport have cells, so 60 columns scroll as 20 do.

## DataGridDemoPage.Column widths

`SkUiDataGridColumn.Width`: in DIPs, `Auto` or a share (`*`). An auto column is as wide as its header and the first rows, and grows when a wider text was scrolled into view. Shares divide the grid's width, here down to a `MinimumWidth` of 90 (try 4 columns); below that the grid scrolls sideways.

## DataGridDemoPage.GridLines

`SkUiDataGridStyle.GridLines`: which lines are drawn between the cells. The stronger line after the frozen columns is always there; it shows where the others are cut off.

## DataGridDemoPage.ShowsAlternateRows

`SkUiDataGridStyle.ShowsAlternateRows`: every second row has a faint color behind it, from the color scheme unless `AlternateRowColor` is set.

## DataGridDemoPage.Styles from the data

`SkUiDataGrid.RowStyle` and `SkUiDataGridColumn.CellStyle`: functions that give a row or a cell its colors and font from the item. Here the rows of Fabrikam are blue and totals of 900 and more are red. "Change the totals" moves some over the limit.

## DataGridDemoPage.Templates

`SkUiDataGridColumn.CellTemplate` and `HeaderTemplate`: drawn views in place of the texts. Here the customers have their initials beside them and the header has two lines.

## DataGridDemoPage.HeaderGroup

`SkUiDataGridColumn.HeaderGroup`: visible columns next to each other with the same text share a header above theirs. Its text stays in view while its columns scroll by. The order number has none, so its header is as tall as both.

## DataGridDemoPage.SortMode

`SkUiDataGrid.SortMode`: what a tap on a header does. Single sorts by that column alone: up, down, then in the order of the items. Multiple also keeps the columns sorted before. `SortDescriptions` does the same from code. "Add an order" puts one in its place; "Change the totals" moves no row until "Sort and filter again".

## DataGridDemoPage.Filter

`SkUiDataGrid.Filter`: a function that says which items have a row. The list itself stays as it is. With "No order" the grid shows its `EmptyView`.

## DataGridDemoPage.SelectionMode

`SkUiDataGrid.SelectionMode`: whether taps select rows, one or several. An item stays selected when the rows are sorted and while the filter hides it. With a keyboard, Tab goes to the grid, the arrows move the ring from cell to cell, and Space selects the row.

## DataGridDemoPage.IsExtendedSelectionEnabled

`SkUiDataGrid.IsExtendedSelectionEnabled`, with `SelectionMode` Multiple: a click selects only its row, Ctrl+click (Command on a Mac) adds one and Shift+click the rows up to it. Shift with the arrows takes rows along, Ctrl+A selects all. A finger still adds and removes.

## DataGridDemoPage.LoadMoreMode

`SkUiDataGrid.LoadMoreMode`: whether the grid loads more orders after the last row ("Scroll to the last row"): with a button (Manual), by itself (Auto), or by itself once you have scrolled (AutoOnUserScroll). Here each time brings 500 after a second, four times.

## DataGridDemoPage.CanResizeColumns

`SkUiDataGrid.CanResizeColumns`: the edges of the headers show a grip and can be dragged, between the column's `MinimumWidth` and `MaximumWidth`.

## DataGridDemoPage.HeaderGroupHeight

`SkUiDataGrid.HeaderGroupHeight`: the height of the headers over groups of columns. Turn on HeaderGroup to see it.

## ChartDemoPage.Kind

How the three series are drawn: `SkUiChartSeries.Kind`. Bars stand side by side, stacked bars on each other; an area is filled down to zero. A chart can mix the kinds.

## ChartDemoPage.ShowsMarkers

`SkUiChartSeries.ShowsMarkers`: a dot at each point of a line. Left out while there are more points than the plot has room for (see "10,000 days").

## ChartDemoPage.IsSmooth

`SkUiChartSeries.IsSmooth`: a curved line. It never goes above or below two neighboring points, so it shows no value that is not there.

## ChartDemoPage.XAxis.Kind

`SkUiChartAxis.Kind` of the x axis. `DateTime` puts each month at its place in time; `Category` shows a name per month, all equally wide.

## ChartDemoPage.XAxis.LabelAngle

`SkUiChartAxis.LabelAngle`: how far the labels of the x axis are turned when they do not all fit beside each other. At 0 they stay level and some are left out. Make the chart narrow, or set XAxis.Kind to `Category`, to see it.

## ChartDemoPage.YAxis.Step

`SkUiChartAxis.Step`: the distance between two labels. "Fitting" (`null`) takes a round one that suits the height. Where there is no room for every step, every second or third one is shown.

## ChartDemoPage.Goal line

A `SkUiChartReferenceLine` in the y axis's `Lines`, at 500, dashed and with a text. The axis makes room for it. A line in the x axis's `Lines` is upright.

## ChartDemoPage.PointColor

`SkUiChartSeries.PointColor`: a color per item, here for the series North, green from 500 on and red below. Set Kind to `Bar`, or turn on ShowsMarkers: a line itself keeps the color of its series.

## ChartDemoPage.ShowsLegend

`SkUiChart.ShowsLegend`: the names of the series beside their colors. Off by default; show it with two or more series.

## ChartDemoPage.LegendPlacement

`SkUiChart.LegendPlacement`: above, below, before or after the plot. `Start` and `End` change sides in right-to-left layouts.

## ChartDemoPage.10,000 days

Each series gets 10,000 points. A line keeps the lowest and highest one per DIP of its width, so it looks the same and costs little to draw.

## ChartDemoPage.IsTooltipEnabled

`SkUiChart.IsTooltipEnabled`: the values at a point in a box beside it. Move a mouse over the chart, or choose a point: tap it, touch and hold and then drag, or press Tab and the arrow keys. `SelectedPoint` has it (shown under the chart), bindable both ways; another tap on the point clears it.

## DonutChartDemoPage.InnerRadius

`SkUiDonutChart.InnerRadius`: the hole as a part of the radius; 0 is a pie.

## DonutChartDemoPage.StartAngle

`SkUiDonutChart.StartAngle`: where the first slice starts, clockwise from 3 o'clock. -90 is the top.

## DonutChartDemoPage.SliceColor

`SkUiDonutChart.SliceColor`: a color per item. Without one the slices have the series colors of the chart style.

## DonutChartDemoPage.No values

All values are 0: a faint ring stays, so the place does not look broken.

## SparklineDemoPage.Kind

`SkUiSparkline.Kind`. A line uses the whole height from its lowest to its highest value; an area and bars start from zero.

## SparklineDemoPage.ShowsLastPoint

`SkUiSparkline.ShowsLastPoint`: a dot at the last value of a line or an area.

## SparklineDemoPage.StrokeWidth

`SkUiSparkline.StrokeWidth`: the width of the line. The dot of the last value grows with it.

## SparklineDemoPage.Color

`SkUiSparkline.Color`. Without one it is the first series color of a chart, for the light or dark color scheme.

## MarkdownDemoPage.Text

The Markdown the view shows. Edit it to try any part: only the blocks that changed are built again, and anything the view cannot build shows as plain text with a `Warning`.

## MarkdownDemoPage.AllowRemoteImages

Whether `http` and `https` images load. Off by default: an image URL reaches its server as soon as it draws, which can track a reader or carry data out of a conversation. The alt text shows until it is on.

## MarkdownDemoPage.AllowImageZoom

Whether tapping a picture opens it, zoomable, through the app's popup presenter. `ImageTapped` is raised either way.

## MarkdownDemoPage.CodeFontSize

`SkUiMarkdownStyle.CodeFontSize`, set by copying the style with `with`: the document is built again.

## StackedBarDemoPage.Taken

The first part's `SkUiBarSegment.Value` (hours taken). The bar tweens every part to its new share with the look's `StackedBar`
transition; negative values count as 0.

## StackedBarDemoPage.Scheduled

The second part's `SkUiBarSegment.Value` (hours scheduled).

## StackedBarDemoPage.Available

The third part's `SkUiBarSegment.Value` (hours available). With `Maximum` at -1 the parts always fill the bar; set a maximum to
see the track after them.

## CoreProgressRingDemoPage.Bar: worked

The stacked bar's first `SkUiBarValue` (hours worked), replaced with `SetSegments`: the parts move to their new values.

## CoreProgressRingDemoPage.Bar: overtime

The stacked bar's second `SkUiBarValue` (overtime hours), out of a maximum of 40.

## CoreRangeSliderDemoPage.Rating: precision

The Core rating's `Precision`: whole items, halves, or any value (a touch fills the item up to the touch). Changing it
re-coerces the value from the one last asked for, so going back to `Exact` brings the earlier value back.

## CoreRangeSliderDemoPage.Rating: read-only

The Core rating's `IsReadOnly`: it shows its value and takes no taps, drags or keys; screen readers read it without the
increment and decrement actions.

## ChipsDemoPage.Image

Shows a leading image (`ImageSource`, a font glyph) on the chip. A selected filter chip with an image shows no check.

## CoreChipsDemoPage.Filters wrap

The Core filter group's `SkUiCoreChipGroup.Wraps`: rows (on) or one scrolling row (off).

## CoreChipsDemoPage.Filter kind

The Core filter group's `SkUiCoreChipGroup.ChipKind`: input chips show their ×.

## SegmentedControlDemoPage.Year segment enabled

Whether the fourth segment (`SkUiSegment.IsEnabled`) can be chosen. A disabled segment is dimmed and ignores taps; the
`SelectedIndex` editor can still select it, as code can.

## CoreSegmentedControlDemoPage.Flagged segment enabled

Whether the third segment (`SkUiCoreSegment.IsEnabled`) can be chosen. A disabled segment is dimmed and ignores taps; the
`SelectedIndex` editor can still select it, as code can.

## TabViewDemoPage.Info tab enabled

Whether the third tab (`SkUiTabItem.IsEnabled`) can be selected by the user. A disabled tab's header is dimmed, ignores taps,
and swipes and arrow keys pass it; the `SelectedIndex` editor can still select it, as code can.

## CoreTabViewDemoPage.Info tab enabled

Whether the third tab (`SkUiCoreTabItem.IsEnabled`) can be selected by the user. A disabled tab's header is dimmed, ignores taps,
and swipes and arrow keys pass it; the `SelectedIndex` editor can still select it, as code can.

## TabViewDemoPage.Headers

Who draws the tab headers (1.18). **Look:** the look's text, icon and badge. **Strip template:** `SkUiTabView.HeaderTemplate`
gives every tab a view of the app's, bound to its tab item: the title in `CurrentTextColor` (the look's color for the tab's
state) over its count (`BadgeText`). **One tab's own:** `SkUiTabItem.HeaderTemplate` on the first tab only, a dot before the
title that grows in the `Selected` visual state; the other tabs keep the look's headers. Taps on a header view select its tab,
and screen readers still read the tab's `Header`.

## CoreTabViewDemoPage.Header nodes

Whether `SkUiCoreTabView.HeaderFactory` makes a header node of the app's for every tab (1.18): the title over its count, colored
from the tab's `CurrentTextColor` through `PropertyChanged`. Off: the look draws the headers. Turning it on again calls the
factory again for each tab.

## KeyboardDemoPage.TakesKeyboardFocus

Both boards are controls of the demo's own, one on each layer. They override `TakesKeyboardFocus`, so Tab stops at them, and `OnKeyDown`: the arrows, Home and End move the marked cell and Space or Enter sets a dot. Off: they lose the focus and are no stops any more. At an edge they leave the key, which the layout around them gets; R there puts both back.

## KeyboardDemoPage.Handled

`SkUiKeyEventArgs.Handled`: the app's `KeyDown` handler comes before what a control does with a key. Here it takes the down arrow from the first board.

## KeyboardDemoPage.Right to left

Turns the boards: the left arrow then moves forward (`IsRightToLeft`).

## BadgesDemoPage.Count

The inbox buttons' count on both layers (`SkUiBadge.Text` and `SkUiCoreBadge.Text`), shown as text: `0` removes the badge
(`null`), and more than 99 shows `99+`. Tapping the drawn inbox button adds one.

## BadgesDemoPage.Right to left

Turns the whole preview right to left: badges at an end or start alignment move to the other side, and their `Offset` is
mirrored.

## BackdropBlurDemoPage.Panel opacity

The floating panel's `Opacity`. A view below full opacity still blurs what is behind it, and fades as one group: the blur,
the tint over it and the content are faded together onto the sharp backdrop, as CSS `backdrop-filter` does.

## BackdropBlurDemoPage.Reduce transparency

Sets `SkUiTransparency.ReduceTransparency` for the whole app (off: `null`, following the system's setting). While on, every
blurred view draws a nearly opaque fill instead of the blur: its tint at 90 % opacity or more, else the color scheme's
background. Software surfaces (`HwAccelerated` off) draw the same fill. Leaving the page follows the system again.

## ColorSchemesDemoPage.Page scheme

The `ColorScheme` of the whole preview (an `SkUiBorder`): every control in it that sets no color of its own takes its
colors from this scheme. `App's` clears it, so the page uses `SkUiColorScheme.Current`. The page's background is set
from the scheme here: containers paint no scheme background by themselves.

## ColorSchemesDemoPage.Card scheme

The `ColorScheme` of the card inside the page. The nearest scheme wins, so a light card shows in a dark page. `App's`
clears it, and the card follows the page's scheme. `Follows theme` is an `SkUiThemeColorScheme` with the light and the
dark scheme: the card switches with the app theme (`Dark app theme`, or the OS with `Follow system theme`).

## ColorSchemesDemoPage.Core card scheme

The scheme of the Core card, set with `SkUiCoreNode.SetColorScheme`: Core nodes and `SkUi*` views share one tree, so a
Core subtree can have its own scheme or follow the page's (`App's`).

## ColorSchemesDemoPage.Card accent

Changes the `Accent` of the light scheme in place (`scheme.Accent = …`). Every part using that scheme redraws with the
new accent; colors set on a control stay.

## ColorSchemesDemoPage.Dark app theme

Sets the app's `UserAppTheme` to dark while this page shows. The parts on `Follows theme` switch with it, also an open
popup of theirs; the others keep their scheme.

## ColorSchemesDemoPage.Popups

Where the pickers of all three parts open their popup: with the app's presenter (Community Toolkit's popup, in this demo) or in a drawn sheet (`SkUiSheetPopupPresenter`). Either way it opens in the color scheme of the part the picker is in. An autocomplete's list is drawn in the page, so this choice does not change it.

## ColorSchemesDemoPage.Follow system theme

Turns on `SkUiColorScheme.FollowSystemTheme` and `UseSystemAccent` while this page shows (and clears the demo's
`UserAppTheme = Light`): `SkUiColorScheme.Current` becomes the look's light or dark scheme for the OS theme, with the
system accent (Android's dynamic color, the Windows and Mac accent colors; iOS has none). Pick `App's` for a part to see
it follow; switch the OS theme or accent and the feedback line shows what the app took. Turning it off, or leaving the
page, puts the app's theme and scheme back.

## AutoCompleteDemoPage.Source

Where the suggestions come from: `ItemsSource`, a list of European cities filtered as you type (by `FilterMode`), or
`SuggestionsProvider`, a fake search that answers after 600 ms with the cities containing the text. Typing on cancels
the search in progress, and an answer for an older text is dropped. `DebounceMilliseconds` applies to the search only.
