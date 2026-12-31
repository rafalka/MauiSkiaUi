# SkUiCollectionView

A drawn, virtualized list or grid with selection (single or multiple), item taps, groups (collapsible, with sticky group headers), a header and footer (scrolled or sticky), an empty view, loading more, pull-to-refresh and reordering, vertical or horizontal. Rows are created near the viewport and recycled per template by the FR-21 engine ([SkUiVirtualVerticalStackLayout.md](SkUiVirtualVerticalStackLayout.md)); every row may have its own size.

**MAUI counterpart:** `CollectionView` (and a `RefreshView` around it), with **SkiaUi's own API**: familiar names where they fit (`ItemsSource`, `ItemTemplate`, `SelectedItem`, `SelectedItems`, `SelectionChangedCommand`, `IsGrouped`, `GroupHeaderTemplate`, `RemainingItemsThreshold`, `EmptyView`), MAUI's `ItemsLayout`, `ItemSizingStrategy`, `ScrollTo`, reordering and text headers too, and different ones where MAUI's do not fit the drawn, recycled model (`Orientation`, `Span` and spacings beside the `ItemsLayout` object; `ItemTapped` exists; `ScrollToIndex` returns a `Task`). Mapping from MAUI: [Migration.md](../Migration.md#lists-collectionview) and [collection-view.md](../../plugins/skiaui-migration/skills/skiaui-migrate/references/collection-view.md). Design: [ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md#collection-view-implemented).

Swipe actions on rows: put an [`SkUiSwipeView`](SkUiSwipeView.md) in the item template. Keyboards move a current item ([Keyboard](#keyboard)). Plain lists without any of the features below can also use the lighter `SkUiVirtualScrollView`.

## How it works

- **Rows.** The engine lays out *rows*: an item, a grid row of up to `Span` items (as tall as its tallest item), a group's header or a group's footer. A flat single-column list has one row per item (no table); other lists keep a table of rows, and every change of the source (or of a group) becomes the smallest change of the rows, so unaffected rows keep their views and sizes. Indices in the API (`ItemCount`, `FirstVisibleIndex`, `ScrollToIndex`, `ItemTapped`'s `Index`) count items only, across the groups, collapsed groups included; `RemainingItemsThreshold` counts rows.
- **Parts.** A scroller (vertical, or horizontal with `Orientation`) whose content is the header, the load-more row at the start, the items (or the empty view), the load-more row at the end, and the footer. A sticky header or footer is drawn over the list instead (the scroller still fills the whole view): the items scroll behind it, so a translucent background, margins or rounded corners let them show through, and scrolling never re-records it. Its size along the axis (margins included) becomes the scroller's inset at that edge: at the start of the list the first item is after the header, at the end the last one before the footer, scrolling to an item places it in the uncovered band, the scroll bar runs beside that band, and the pull-to-refresh indicator comes out from below the header. A drag (or the wheel) on a sticky part scrolls the list; a tap on it never reaches the items behind (views inside it keep their taps). The list needs a bounded size along its axis (a grid row, a page); measured unbounded (inside a stack or a scroll view of the same axis) it is as long as all its rows and creates every one.
- **Items.** Each item's view (from `ItemTemplate`, or a selector) is hosted in a drawn item container: the container takes the item's taps, draws `SelectionBackground` behind a selected item, and is what the engine recycles (with its view, per template). Item views get their item as binding context. The container clips what it shows to the item's bounds (as Android's list cells do), so content larger than its slot does not cover its neighbors; group headers clip the same way. `ClipItemsToBounds="False"` lets items draw past their edges (a shadow into the spacing).
- **Grids.** `Span` items share a row (columns; rows of a horizontal list), each as wide as the row divided by the span less `SpanSpacing`; `ItemSpacing` is the gap between rows. Grid rows are recycled as a whole; their cells are kept while their template fits the item they show next, else swapped with a pool of cells per template. In a grouped grid each group starts a new row. Moving items in a grid (`ObservableCollection.Move`) rebuilds the grid rows from the first one it touches: those rows are measured again when they show (a single-column list keeps its sizes on a move).
- **Horizontal.** With `Orientation="Horizontal"` rows follow each other from left to right (from right to left in right-to-left layouts, starting at the right edge), measured at the list's height; the header and footer (also sticky) are at the start and the end, and `ItemExtent` / `EstimatedItemSize` are widths. Horizontal lists are not pulled to refresh.
- **Groups.** With `IsGrouped`, `ItemsSource` is a list of groups, each the list of its items (MAUI's shape: a `List<T>` subclass with its own properties); changes of the groups and of each group's items are followed. `GroupHeaderTemplate` and `GroupFooterTemplate` create a row before and after each group's items (the group is their binding context; a selector chooses per group). Without a header template, groups have no header.
- **Expandable groups.** With `AllowGroupExpandCollapse` a tap on a group's header collapses or expands the group; `ExpandGroup`, `CollapseGroup`, `ExpandAll`, `CollapseAll` do it from code. A collapsed group's items (and footer) are removed from the rows — not realized, not measured — and what shows stays in place (scroll anchoring). `GroupExpanding` / `GroupCollapsing` can cancel; `GroupExpanded` / `GroupCollapsed` follow. The header's root goes to the `Expanded` or `Collapsed` visual state, and screen readers read it as a button with that state. New groups start expanded unless `AutoExpandGroups` is `false`; a group that implements `ISkUiExpandableGroup` keeps its own state: the list reads its `IsExpanded`, writes it, and follows its `PropertyChanged`. Scrolling to an item of a collapsed group expands it.
- **Sticky group headers.** With `IsStickyGroupHeader` the header of the group at the start of the uncovered band is drawn over the list (below a sticky list header) while its items scroll behind it, and pushed away by the next group's header. It is moved by a translation only (no re-record while scrolling) and rebound when the group changes; a tap on it collapses its group and brings the group's header to the start. Scrolling to an item places it after the sticky group header.
- **Selection.** `SelectionMode` `Single` or `SingleDeselect`: a tap selects its item (a cancelable `SelectionChanging` first), `SelectedItem` changes (two-way). `Multiple`: taps add or remove items in `SelectedItems` (an `ObservableCollection<object>` of the list's own, or a list of yours); changes made to that list show at once. `SelectAll` and `ClearSelection` change it in one step. Each change runs `SelectionChangedCommand` and raises `SelectionChanged` once, with the previous and current selection (`PreviousSelection`, `CurrentSelection`, plus `PreviousItem` / `CurrentItem` for a single selection). The roots of selected items' views go to the `Selected` visual state (MAUI's `CommonStates` group; `Disabled` wins, `Selected` comes before `PointerOver`); a selection change re-records only the items whose state changed; recycled views show the selection of the item they are bound to. Items removed from the source leave the selection. Items are compared with `Equals`.
- **Keeping the selection in view.** With `KeepSelectionVisible`, the list scrolls as little as needed to show the selection when it changes, when the list's size changes (a rotation, a resized window) and when it is first laid out. A single selection shows fully. A multiple selection shows the part of the list with the most selected items that fits, around a focus item: the item last selected by a tap (while it stays selected), else the first selected item in the list, so a selection set by the app or a binding shows from its start; nothing moves while what shows already holds as many. A tap only makes its item show fully (the list does not move away from the finger); after a size change the tapped item stays in view. An item shown in several groups is followed where it was tapped (its first appearance once items moved, or for a selection set by the app); the band it shows in excludes the sticky header, footer and group header. Selection changes scroll animated, size changes at once; items removed from the source do not scroll, and collapsed groups stay collapsed.
- **Taps.** `ItemTapped` and `ItemTappedCommand` run for every tap on an item, whatever the selection mode, after the selection changed (`Item`, its `Index` across the groups, its `Group`). Views inside the item that take taps themselves (buttons, views with `Tapped`) keep them: the item is not tapped then.
- **Empty view.** While there are no rows (`ItemsSource` is `null` or empty), `EmptyView` shows instead of the items, between the header and the footer, filling what the list has left. `EmptyViewTemplate` creates it the first time the list is empty. Without an empty view nothing shows for the empty state: the footer follows the header, as it follows the last item. In a loading shimmer whose content is the skeleton, an empty list shows placeholder items of its template instead (`ShowsPlaceholders`, `SkUiShimmer.SkeletonItemCount`: [SkUiShimmer.md](SkUiShimmer.md#a-skeleton-from-the-content)).
- **Loading more.** `LoadMoreMode` `Manual` shows a load-more row (a "Load more" button by default, or `LoadMoreTemplate`) after the items (`LoadMorePosition` `End`) or before them (`Start`) while `LoadMoreCommand` can execute; `Auto` asks when that end of the rows shows (also when the items do not fill the list), `AutoOnUserScroll` only once the user has scrolled. Asking sets `IsLoadMoreActive` (the row shows a spinner), raises `LoadingMore` and runs the command; the app sets `IsLoadMoreActive` back to `false` when the items are added, and an automatic mode asks again if the end still shows once they are laid out. At the start, inserted items keep what shows in place (a chat loading older messages), and so does the row: while the list is scrolled away from its start (under a sticky header or a bar of `ViewportInsets` counts as away), the row showing, hiding or changing length (button, spinner, gone) moves nothing that shows; at the start it pushes the items, so a spinner appearing there shows. `RemainingItemsThreshold` works independently (to prefetch a page before the end shows).
- **Pull to refresh.** With `IsPullToRefreshEnabled`, dragging the list past its `RefreshEdge` (the top of a vertical list, down) shows the refresh indicator (`RefreshIndicator`, the [`SkUiCoreRefreshIndicator`](SkUiCore.md#refresh-indicator) drawn by the look, shared with [`SkUiRefreshView`](SkUiRefreshView.md)), also when the items do not fill the list and when overscroll is off; nothing re-records while dragging. Releasing past `RefreshTriggerDistance` (0: the look's, 64 DIPs) sets `IsRefreshing` while `RefreshCommand` (if any) can execute; as MAUI's `RefreshView`, `IsRefreshing` becoming `true` (by a pull or by the app) raises `Refreshing` and runs `RefreshCommand`, and the indicator spins on the render thread until it goes back to `false`: set by the app (`RefreshCompletion="Manual"`, default) or by the list when an async command and the deferrals taken in `Refreshing` are done (`Automatic`; details in [SkUiRefreshView.md](SkUiRefreshView.md#how-it-works)). `RefreshStyle`: an `Overlay` badge over the items (rests below the sticky header), or `Inline` (iOS): the items move down (with bounce overscroll) and stay down while refreshing; `Default` follows the look (the platform). Touch and pen pull; mouse drags only with `IsMousePullEnabled`. For other content, wrap it in `SkUiRefreshView` (a list inside it is pulled for the refresh view; leave `IsPullToRefreshEnabled` off then).
  - **Other edges.** `RefreshEdge="Bottom"` pulls the end of a vertical list up, `Left` or `Right` (physical sides, also right to left) a horizontal list. The default is `Top` for every list, so a horizontal list has no pull until it sets a side: an edge across the list pulls nothing and is reported once in the debug output (a `SkUiRefreshView` around the list pulls any edge).
  - **Items added where the list is held.** With `Inline`, items that arrive at the pulled end fill the room the indicator took: the items on screen stay where they are, and the new ones show by scrolling on. With `ItemsUpdatingScrollMode="KeepLastItemInView"` the list scrolls to its last item, as always.
  - **With loading more.** `RemainingItemsThreshold` (or the load-more row) at the end and a pull there work independently: reaching the end asks for the next page, a pull past it refreshes. Use one of them for the same data.
- **Reordering.** With `CanReorderItems` (MAUI's), the user moves items to other places. A touch or pen lifts an item with a long press, the mouse with a press and drag, or any pointer at once from the item's drag handle (below): a copy of the item follows the pointer, scaled and shadowed by the look (`SkUiLook.ReorderLiftScale`, `GetReorderLiftShadow`) and, since 1.23, not clipped by the list (clips further out still apply), along the list's axis (anywhere in a grid), while the item's own place shows empty and the items it passes move aside on the render thread (no re-recording). Near either end of the list it scrolls (`SkUiLook.ReorderAutoScrollZone`, `ReorderAutoScrollSpeed`). On release the copy moves to the new place and the item moves in its list as MAUI's handlers move it, `RemoveAt` and then `Insert` (a list that does not notify is moved too, and the list shows the new order), it stays selected, the list keeps its scroll offset, and `ReorderCompleted` is raised. An item put back where it was moves nothing. In a grouped list, items stay in their group unless `CanMixGroups` is set; collapsed groups take no items, and group headers and footers do not move. Only items whose list can change move: `ItemsSource` (or the group) must be an `IList` that is neither read-only nor fixed-size (arrays and copied sequences stay put). A change of the source, the template or the layout while an item is held ends the drag without moving anything; once it is released, a change of the source (an append from a load-more) does not undo the drop, and the item moves as long as it and its new place are still there. A long press handled inside the item template fires first and keeps the touch; a swipe view in the template keeps its horizontal swipes. **Drag handles:** mark a view in the item template with `sk:SkUiCollectionView.IsReorderHandle="True"` (a ⋮⋮ or ≡ glyph) and a press on it lifts the item at once, with no long press, and drags it, while the rest of the item no longer lifts it: its taps and long presses (`LongPressedCommand`, `SkUiLongPressGestureRecognizer`: entering a select mode) behave as without reordering, and a drag there scrolls the list. Items with no marked view lift as above. A hidden handle still marks its item, so hiding it stops reordering that item with any pointer, touch, pen or mouse (bind `IsVisible` to an edit mode). The handle is no focus stop of its own; the screen-reader moves stay on the item.

  ```xml
  <sk:SkUiCollectionView ItemsSource="{Binding Subtasks}" CanReorderItems="True">
      <sk:SkUiCollectionView.ItemTemplate>
          <DataTemplate>
              <sk:SkUiGrid ColumnDefinitions="*,44" LongPressedCommand="{Binding SelectCommand}">
                  <sk:SkUiLabel Text="{Binding Title}" />
                  <sk:SkUiLabel Grid.Column="1" Text="≡" sk:SkUiCollectionView.IsReorderHandle="True" />
              </sk:SkUiGrid>
          </DataTemplate>
      </sk:SkUiCollectionView.ItemTemplate>
  </sk:SkUiCollectionView>
  ```

  Screen readers offer "Move up" and "Move down" on each item that can move ("Move left" / "Move right" where one place is sideways: a horizontal list, a vertical grid; `SkUiStrings.MoveUpText`…), on TalkBack and VoiceOver; Narrator has no custom actions.
- **Accessibility.** Tappable items are actionable elements (double tap, Enter / Space); a selected item reads `SkUiStrings.SelectedStateText` ("Selected") as its value; collapsible group headers are buttons that are expanded or collapsed in the platform's own terms, as an [expander's header](../design/Accessibility.md#expanded-and-collapsed-123).

## How to use

```xml
<sk:SkUiCollectionView ItemsSource="{Binding Orders}"
                       SelectionMode="Single" SelectedItem="{Binding Current}"
                       ItemTappedCommand="{Binding OpenOrder}"
                       IsStickyHeader="True"
                       LoadMoreMode="AutoOnUserScroll" LoadMoreCommand="{Binding LoadMore}"
                       IsLoadMoreActive="{Binding IsLoadingMore}"
                       IsPullToRefreshEnabled="True" IsRefreshing="{Binding IsBusy}"
                       RefreshCommand="{Binding Reload}">
  <sk:SkUiCollectionView.Header>
    <sk:SkUiLabel Text="Orders" FontSize="20" Padding="12" />
  </sk:SkUiCollectionView.Header>
  <sk:SkUiCollectionView.EmptyView>
    <sk:SkUiLabel Text="No orders yet" HorizontalTextAlignment="Center" VerticalTextAlignment="Center" />
  </sk:SkUiCollectionView.EmptyView>
  <DataTemplate x:DataType="local:Order">
    <sk:SkUiGrid Padding="12" ColumnDefinitions="*,Auto">
      <VisualStateManager.VisualStateGroups>
        <VisualStateGroup Name="CommonStates">
          <VisualState Name="Normal" />
          <VisualState Name="Selected">
            <VisualState.Setters>
              <Setter Property="BackgroundColor" Value="#1F087F83" />
            </VisualState.Setters>
          </VisualState>
        </VisualStateGroup>
      </VisualStateManager.VisualStateGroups>
      <sk:SkUiLabel Text="{Binding Title}" />
      <sk:SkUiButton Grid.Column="1" Text="Pay" Command="{Binding PayCommand}" /> <!-- keeps its own taps -->
    </sk:SkUiGrid>
  </DataTemplate>
</sk:SkUiCollectionView>
```

A grouped grid with sticky, collapsible group headers and multiple selection:

```xml
<sk:SkUiCollectionView ItemsSource="{Binding PhotosByDay}" IsGrouped="True"
                       Span="3" SpanSpacing="2" ItemSpacing="2"
                       IsStickyGroupHeader="True" AllowGroupExpandCollapse="True"
                       SelectionMode="Multiple" SelectedItems="{Binding Chosen}">
  <sk:SkUiCollectionView.GroupHeaderTemplate>
    <DataTemplate x:DataType="local:Day">
      <sk:SkUiLabel Text="{Binding Title}" Padding="12,8" BackgroundColor="#F2FFFFFF" />
    </DataTemplate>
  </sk:SkUiCollectionView.GroupHeaderTemplate>
  <DataTemplate x:DataType="local:Photo">
    <sk:SkUiImage Source="{Binding Thumbnail}" Aspect="AspectFill" HeightRequest="110" />
  </DataTemplate>
</sk:SkUiCollectionView>
```

From code:

```csharp
var list = new SkUiCollectionView { ItemsSource = orders, ItemTemplate = new DataTemplate(() => new OrderRow()) }
    .SetSelectionMode(SkUiSelectionMode.SingleDeselect)
    .SetHeader(new OrdersHeader(), sticky: true);
list.ItemTapped += (_, args) => Open((Order)args.Item!);
await list.ScrollToItem(orders[^1], ScrollToPosition.End);

var carousel = new SkUiCollectionView { Orientation = ItemsLayoutOrientation.Horizontal, ItemsSource = cards, HeightRequest = 180 }
    .SetSpan(2, spacing: 8);
```

## Keyboard

An interactive list (a selection mode, an `ItemTapped` handler or command, or `AllowGroupExpandCollapse`) is one tab stop, as native lists are: Tab moves into it and on out of it, not through its items. It keeps a *current item*, which the keys move:

| Keys | What they do |
| --- | --- |
| Up / Down (a horizontal list: Left / Right) | The previous / next item; in a grid, the item in the same column of the row before / after (the column is kept through shorter rows) |
| Left / Right (a horizontal list: Up / Down) | In a grid, the previous / next item, on into the next row at a row's end. On a group header: collapse / expand its group (an expanded group's header: on into its first item); from an item of a one-column grouped list: back to its group's header |
| Home / End | The first / last item |
| Page Up / Page Down | The item about a viewport away, so the item past what showed comes into view at the other edge (sticky parts and insets taken off the viewport) |
| Space / Enter | As a tap: the selection (`SelectionChanging` first, cancelable), then `ItemTapped` and `ItemTappedCommand`; a group header expands or collapses. A held key does not repeat it. In an extended selection Space selects and Enter taps (below) |

- Left and Right swap right to left. Group headers are stops while `AllowGroupExpandCollapse` is on; group footers never are.
- Each move scrolls the item into view at once, in the part sticky parts and `ViewportInsets` leave uncovered.
- The current item is kept by item, not by index or row view: it stays across inserts, moves, recycling and scrolling it out of view. Removed, it passes to the item that takes its place; a reset forgets it. A collapsed group's current item passes to its header.
- When the list gets focus with no current item, it starts at the selected item (single selection), the item a tap last selected (multiple), else the first item in view. A tap or click makes its item current, also while the list has no focus.
- The look's focus ring is drawn on the current item while focus came from the keyboard (a pointer press hides it, as for other controls); an empty list draws it on itself. On Windows a press on an item focuses the list with that item current, without the ring.
- Views that take taps inside an item (buttons) stay tab stops after the list. Arrow keys, Home / End and the page keys pressed on one of them move on from its item and give the list focus; Space and Enter stay the view's own.
- **Extended selection** (`IsExtendedSelectionEnabled` with `SelectionMode="Multiple"`, as desktop lists): a click selects only its item, Ctrl+click (Command+click on Apple) adds or removes one, Shift+click selects the items from the anchor (the item last clicked, toggled or moved to without Shift), Ctrl+Shift+click adds them. With the keyboard, moving never drops the selection: the arrow, Home / End and page keys move only the current item (the focus ring), Space adds or removes the current item, Insert does and moves on to the next item (held down, item after item; Mac keyboards have no Insert key), Shift with the moving keys toggles the items it moves onto, past where the current item was when Shift was first pressed: unselected ones are selected, selected ones deselected, and the item it started on keeps its state, so a click (or Space) then Shift+Down selects both items (moving back shrinks the range and gives the items it leaves their state again; a Shift+click's range goes on with Shift+arrows; Shift+Space toggles the items past the anchor up to the current one, or the current item alone right after a move), Enter taps the item (`ItemTapped`: open it) without changing the selection, and Ctrl / Command+A selects all. Space and Insert select without raising `ItemTapped`, as Ctrl / Command and Shift clicks do: only a plain click and Enter tap. A touch keeps `Multiple`'s toggling tap. Ranges run in source order across groups, each item once, without the items of collapsed groups. Each gesture is one change: one cancelable `SelectionChanging`, one `SelectionChanged`, one `SelectionChangedCommand` run. Modifier keys come from the platform's pointer events (not on Android's software surfaces).
- Screen readers keep their own navigation of the items; the current item is not a second accessibility focus. A UI Automation client that focuses an item (Narrator does before acting on it) focuses the list with that item current.

## Animated changes

`AnimatesItemChanges="True"` animates inserts, removes and moves as native lists do (UIKit and RecyclerView animate by default; in 1.x SkiaUi's lists do not unless asked, or a look's `CollectionViewAnimatesItemChanges` turns it on everywhere): items that move glide from their old places to their new ones, inserted items fade in, removed items fade out where they were while the others move over them. Grid cells glide to their new cells. Expanding and collapsing a group animates its rows the same way.

- The changes of one frame (a burst of inserts and removes) animate together, from where things showed before the first one, after the layout that follows them. A change while items still glide starts from where they are drawn.
- Everything runs on the render thread: the views keep their final layout, so nothing re-records (a removed item is recorded once more where it fades out) and taps hit where items end up.
- Only items in view animate: changes outside it, resets, changes during a fling or an animated scroll, a reorder's drop (animated already) and Reduce Motion skip the animation. A reset also ends the fades of removed items at once.
- Each list row animates from its own old place, so equal items (the same string twice) keep apart. Grid cells are rebound when the rows reflow, so a cell finds its item's old place by the item: of equal items in a grid, the first one's place is used.
- Durations and curves come from the look: `ItemInsert`, `ItemRemove`, `ItemMove` ([ControlLook.md](../design/ControlLook.md)).

## Key properties

| Member | Default | Notes |
| --- | --- | --- |
| `ItemsSource`, `ItemTemplate` | `null` | `IList` + `INotifyCollectionChanged` changes are incremental (also of each group); other sequences are copied once. Templates create drawn views, recycled per template (a `DataTemplateSelector` chooses per item). The XAML content is the `ItemTemplate` |
| `Orientation` | `Vertical` | `Horizontal`: rows along X (right to left in RTL), the header and footer at the start and the end |
| `ViewportInsets` | none | What views drawn over the list cover (translucent bars; physical edges). Items scroll under them and are not covered at the ends of the list. Scroll bars, `ScrollTo`, `ScrollToIndex`, `KeepSelectionVisible`, snap points, load-more triggers, `RemainingItemsThreshold` and reordering's auto-scroll use the band left uncovered; the sticky header, footer and group headers are drawn inside it, and the refresh indicator comes down from its start. `FirstVisibleIndex` / `LastVisibleIndex` still count rows showing under a bar. See [viewport insets](SkUiScrollView.md#how-it-works) |
| `Span`, `SpanSpacing` | 1, 0 | Items per row (a grid; rows of a horizontal list) and the gap between them. `SetSpan(span, spacing)` |
| `ItemSpacing` | 0 | Gap between rows (not around the header and footer) |
| `ItemsLayout` | not set: reads as a vertical list | MAUI's `LinearItemsLayout` / `GridItemsLayout` (XAML: `"VerticalGrid, 2"` or an element). Once set, it decides the orientation, span and spacings (also as it changes), whatever the attribute order; `Orientation`, `Span`, `ItemSpacing` and `SpanSpacing` keep their values and apply again when it is cleared (setting both is reported once). Its snap points apply (next row) |
| `ItemsLayout` snap points | `None` | The layout's `SnapPointsType` (`Mandatory`, `MandatorySingle`) and `SnapPointsAlignment` (`Start`, `Center`, `End`): drags, flings and the wheel end on a row lined up with the viewport (after a sticky header), or at either end of the list (so the header and footer stay reachable); lists and grids in both orientations; snapping runs on the render thread, as the scroll view's. The list's own properties have no snap points |
| `ItemsUpdatingScrollMode` | `KeepItemsInView` | MAUI's: `KeepItemsInView` keeps what shows in place when items are inserted, removed or moved before it (at the very start, inserted items push the others along); `KeepScrollOffset` keeps the offset (what shows moves with the change); `KeepLastItemInView` scrolls to the end after every change, animated while shown |
| `ItemSizingStrategy` | `MeasureAllItems` | `MeasureFirstItem`: the first row measured sizes every row (measured again on a new width); `ItemExtent` wins when set; a grouped list measures every row |
| `ItemExtent`, `EstimatedItemSize` | 0 | One size for every row along the axis (fast path); the size assumed for rows not measured yet |
| `PrefetchFactor`, `PrefetchBehindFactor`, `ReleaseFactor`, `PrefetchBudget` | 1, 0.5, 2, automatic | As the virtual layout ([SkUiVirtualVerticalStackLayout.md](SkUiVirtualVerticalStackLayout.md#key-properties-skuivirtualverticalstacklayout)): how far ahead and behind rows are created, when they are released, the UI-time budget per frame |
| `PrefetchDistance` | -1 | As the virtual layout ([SkUiVirtualVerticalStackLayout.md](SkUiVirtualVerticalStackLayout.md#key-properties-skuivirtualverticalstacklayout)): how far ahead rows are created, in DIPs, in place of `PrefetchFactor`; -1 uses the factor (since 1.20) |
| `Header`, `HeaderTemplate`, `IsStickyHeader` | `null`, `null`, `false` | A drawn view before the items (a template creates it, with the list's binding context). In XAML, text makes a label of it (`Header="Contacts"`, as MAUI's string header); sticky: it stays at the start, drawn over the list, and the items scroll behind it (never covered at the start). `SetHeader(view, sticky)` |
| `Footer`, `FooterTemplate`, `IsStickyFooter` | `null`, `null`, `false` | After the items (right after the last one), or sticky at the end, drawn over the list (never covering the last item at the end). `SetFooter(view, sticky)` |
| `EmptyView`, `EmptyViewTemplate` | `null` | Shown instead of the items while there are no rows; fills the space left. In XAML, text makes a centered label of it (`EmptyView="No results"`), and `Footer` takes text as `Header` does. Text set in a style would share one label between lists: set it on the list |
| `IsGrouped` | `false` | `ItemsSource` is a list of groups, each the list of its items |
| `GroupHeaderTemplate`, `GroupFooterTemplate` | `null` | A row before / after each group's items; the group is the binding context |
| `IsStickyGroupHeader` | `false` | The current group's header stays at the start, pushed away by the next one |
| `AllowGroupExpandCollapse` | `false` | A tap on a group header collapses / expands the group |
| `AutoExpandGroups` | `true` | Whether new groups start expanded (an `ISkUiExpandableGroup` starts as it says) |
| `SelectionMode` | `None` | `None`, `Single`, `SingleDeselect` (tapping the selected item clears it), `Multiple`. A view model's MAUI `SelectionMode` binds through `SkUiSelectionModeConverter` (`Converter={x:Static sk:SkUiSelectionModeConverter.Instance}`): the enums' values differ, and without it the binding fails |
| `SelectedItem` | `null` | Two-way; the selection of `Single` / `SingleDeselect` |
| `SelectedItems` | a new `ObservableCollection<object>` | The selection of `Multiple`; set a list of yours to share it |
| `SelectedItemTemplate` | `null` | A selected item's row uses it instead of `ItemTemplate` (a `DataTemplate` or selector; a selector choosing none falls back): selected rows that show more or differ in size. A selection change swaps the row's view (recycled per template) and measures it again, what shows staying in place; grid cells too. For a look only, the `Selected` visual state is cheaper. Rows of another size need `ItemSizingStrategy="MeasureAllItems"` (the default). `SetSelectedItemTemplate(value)` |
| `IsExtendedSelectionEnabled` | `false` | With `Multiple`: clicks and keys select as desktop lists (click, Ctrl / Command+click, Shift+click; [Keyboard](#keyboard)); touch keeps toggling. `SetIsExtendedSelectionEnabled(value)` |
| `KeepSelectionVisible` | `false` | Scrolls the selection into view on selection and size changes (see above) |
| `SelectionChangedCommand` (+ `…Parameter`) | `null` | Runs when the selection changes, before `SelectionChanged` |
| `SelectionBackground` | `null` | A brush (in XAML a color) behind selected items; `null`: the accent at 12 %; `Transparent`: none (style the item with the `Selected` state) |
| `ItemTappedCommand` (+ `…Parameter`) | `null` | Runs on an item tap, with the parameter when set, else the item |
| `ShowsItemPressEffect` | `false` | Item containers show the press effect while pressed |
| `ItemPressEffectColor` | `null` | The press effect's color on the items ([`PressEffectColor`](SkUiView.md) of their containers); `null`: the look's. Drawn over the item. SkiaUi extension (1.22) |
| `ClipItemsToBounds` | `true` | Item and group header containers clip their content to their slot (native views in items too); `false` lets a shadow or an overlapping part draw past the edge, under the items after it. `SetClipItemsToBounds(value)` |
| `AnimatesItemChanges` | `null` (the look's: off in 1.x) | Animates inserts, removes and moves ([Animated changes](#animated-changes)). `SetAnimatesItemChanges(value)` |
| `CanReorderItems` | `false` | MAUI's: a long press (touch) or a press and drag (mouse) lifts an item to move it (see above). `SetCanReorderItems(value)` |
| `SkUiCollectionView.IsReorderHandle` (attached) | `false` | On a view in the item template: the item's drag handle. A press on it lifts the item at once; the rest of the item keeps its taps and long presses (see above). `SetIsReorderHandle(view, value)` |
| `CanMixGroups` | `false` | MAUI's: in a grouped list, items move to other (expanded) groups too. `SetCanMixGroups(value)` |
| `RemainingItemsThreshold`, `RemainingItemsThresholdReachedCommand` (+ `…Parameter`) | -1 | As the virtual layout, counted in rows: once per row count, when the end comes near |
| `LoadMoreMode`, `LoadMorePosition` | `None`, `End` | `Manual` (a load-more row), `Auto`, `AutoOnUserScroll`; at the `End` or the `Start` of the items |
| `LoadMoreCommand` (+ `…Parameter`), `LoadMoreTemplate`, `IsLoadMoreActive` | `null`, `null`, `false` | The command loads more (while it can execute, more can load); the row's template; two-way, set by the list when it asks, back to `false` by the app when done |
| `IsPullToRefreshEnabled` | `false` | Pulling the `RefreshEdge` and releasing past `RefreshTriggerDistance` starts a refresh |
| `RefreshEdge` | `Top` | The edge that is pulled: `Top` or `Bottom` of a vertical list, `Left` or `Right` (physical sides) of a horizontal one; an edge across the list pulls nothing |
| `IsRefreshing` | `false` | Two-way; `true` raises `Refreshing` and runs `RefreshCommand` (+ `…Parameter`) |
| `RefreshColor` | `null` | The indicator's arc; `null`: the accent |
| `RefreshStyle` | `Default` | `Overlay`, `Inline` (items move down), or the look's |
| `RefreshTriggerDistance` | `0` | DIPs a release must pass; 0: the look's (64) |
| `IsMousePullEnabled` | `false` | Mouse drags pull too |
| `RefreshCompletion` | `Manual` | `Automatic`: the list ends the refresh when an async command and the deferrals are done |
| `RefreshIndicator` | — | The `SkUiCoreRefreshIndicator` shown (read-only) |
| `VerticalScrollBarVisibility`, `HorizontalScrollBarVisibility`, `Overscroll` | `Default` | Of the list's scroller |
| `ItemCount`, `FirstVisibleIndex`, `LastVisibleIndex`, `ScrollX`, `ScrollY`, `IsScrolling` | | Read-only; items only (headers and footers are not items); the visible indices and `IsScrolling` raise `PropertyChanged` |
| `ContentSize`, `ViewportSize` | | Read-only scroll range in the coordinates of `ScrollX` / `ScrollY` (a scrolled header and footer and the room kept for a sticky header and footer and `ViewportInsets` included): the list scrolls up to `ContentSize - ViewportSize` along its axis. Items not measured yet count at an estimate (`EstimatedItemSize` or the average), so with items of different sizes the range changes as they are measured, also while scrolling; with `ItemExtent` it is exact, and with `MeasureFirstItem` on an ungrouped list it is exact once the first item is measured (before that, rows count at the estimate; a grouped list measures every row). While the soft keyboard covers a vertical list with a focused field, the covered room counts too. As on `SkUiScrollView`, no `PropertyChanged`: read them in `Scrolled` or after a layout (an app bar that folds only when the list can scroll past it). SkiaUi extension (1.20) |
| `ScrollTo(index, groupIndex, position, animate)`, `ScrollTo(item, group, position, animate)`, `ScrollToRequested` | | MAUI's: the event, then the scroll (not awaited); an index or item not in the list is ignored |
| `CloseSwipeViews(animated)` | | Closes the open `SkUiSwipeView`s among the realized rows, headers and footers (before the list changes or the page navigates away). SkiaUi extension (1.18) |
| `ScrollToIndex(index, position, animated)`, `ScrollToItem(item, …)`, `ScrollToGroup(group, …)`, `ScrollToAsync(offset, animated)` | | Return `Task`s; an item lands exactly where asked (rows between are measured on the way), after the sticky parts. Before the first layout, and after an orientation change until the next one, the scroll waits for that layout (changed while the list is not shown, the task completes at once and the item shows once the list does). `ScrollToItem` ignores an item not in the list. An item in several groups: `ScrollToItem(item)` goes to its first appearance, `ScrollToItem(item, group, …)` to the one in that group |
| `SelectAll()`, `ClearSelection()`, `UpdateSelectedItems(items)` | | One selection change each (`SelectAll`: `Multiple` only). `UpdateSelectedItems` is MAUI's: it replaces `SelectedItems`, `null` clears it |
| `IsGroupExpanded(group)`, `ExpandGroup(group)`, `CollapseGroup(group)`, `ExpandAll()`, `CollapseAll()` | | `ExpandGroup` / `CollapseGroup` return `false` when canceled |
| `GetRealizedView(index)`, `RemeasureItem(index)` | | The template's view of a realized item; measure an item (its row) again |
| `ISkUiItemsView` | | The members every list has, with the same names as on `SkUiVirtualScrollView` and `SkUiVirtualVerticalStackLayout` (a test checks they reach the layout inside); code that only configures or follows a list can take any of them |
| `SkUiStrings.SelectedStateText`, `SkUiStrings.LoadMoreText`, `SkUiStrings.MoveUpText` / `MoveDownText` / `MoveLeftText` / `MoveRightText` | "Selected", "Load more", "Move up"… | What screen readers read for a selected item; the default load-more button's text (it follows a change); the screen-reader moves of reorderable items. Translated with SkiaUi's other texts: [Localization.md](../design/Localization.md) |

## Scroll-linked effects

Views over the list and its own header and footer can follow its scroller with [scroll effects](SkUiScrollView.md#scroll-linked-effects): the collection view is a source (`Source="{x:Reference List}"`), and the nearest scrolling ancestor of its sticky header and footer, so a sticky header that shrinks by scroll direction or a sticky footer that slides out needs no `Source`. Rows scroll behind the sticky parts, so a clipped or hidden part uncovers rows, not a gap; its band stays covered for the scroll bar, `ScrollTo` and snap points.

## Events

| Event | Arguments | When |
| --- | --- | --- |
| `SelectionChanging` | `SkUiSelectionChangingEventArgs` (`PreviousItem`, `CurrentItem`, `PreviousSelection`, `CurrentSelection`, `Cancel`) | A tap, click or key is about to change the selection (user gestures only; once per gesture) |
| `SelectionChanged` | `SkUiSelectionChangedEventArgs` (`PreviousItem`, `CurrentItem`, `PreviousSelection`, `CurrentSelection`) | The selection changed (tap, app, `SelectAll` / `ClearSelection`, items removed) |
| `ItemTapped` | `SkUiItemTappedEventArgs` (`Item`, `Index`, `Group`) | An item was tapped outside views that take taps themselves |
| `GroupExpanding`, `GroupCollapsing` | `SkUiGroupChangingEventArgs` (`Group`, `GroupIndex`, `Cancel`) | A tap or the API is about to expand / collapse a group |
| `GroupExpanded`, `GroupCollapsed` | `SkUiGroupEventArgs` (`Group`, `GroupIndex`) | A group expanded / collapsed (also when its `ISkUiExpandableGroup.IsExpanded` changed) |
| `LoadingMore` | | The list asks for more items (before `LoadMoreCommand`) |
| `Refreshing` | | `IsRefreshing` became `true` (`SkUiRefreshingEventArgs`: `GetDeferral()`) |
| `ReorderCompleted` | | MAUI's: the user moved an item (the source has changed; not when it was put back) |
| `RemainingItemsThresholdReached`, `VisibleRangeChanged`, `Scrolled` | | As on the virtual layout and the scroll view |

## Demo and tests

Demo: **Components → Scrolling → SkUiCollectionView** (next to MAUI's `CollectionView` in a `RefreshView`) , **CollectionView (groups, grid, horizontal)**, **CollectionView (reordering)** (next to MAUI's reorderable `CollectionView`, on the same tasks), **CollectionView (keyboard and extended selection)** and **CollectionView (animated changes)** (both next to MAUI's `CollectionView` on the same items), and **CollectionView (selected item template)**. Samples: **Order list (collection view)**, **Contacts** (live grouped list, tiles, selection mode, adaptive preview). Tests: `CollectionViewTests`, `CollectionViewGroupsAndLayoutsTests`, `CollectionViewReorderTests`; `CollectionViewKeyboardTests`, `CollectionViewExtendedSelectionTests`, `CollectionViewSelectedTemplateTests`; `CollectionViewItemAnimationTests`; `PullToRefreshTests`, `RefreshEdgeListTests`; leak scenarios `CollectionViewUsed`, `CollectionViewGrouped`, `CollectionViewReordered`, `CollectionViewSelectedTemplate`, `CollectionViewItemsAnimated`; bench scenarios `collection-changes`, `collection-changes-animated`.
