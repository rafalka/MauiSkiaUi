# SkUiVirtualVerticalStackLayout / SkUiVirtualHorizontalStackLayout / SkUiVirtualScrollView / SkUiVirtualVerticalStackLayoutBase / SkUiCoreVirtualStackLayout

A vertical or horizontal stack whose item views are created on demand: only the items near what its scrollers show exist. Long lists, feeds, logs and strips stay on one drawn surface without a view per item (FR-21, indexed mode). `SkUiVirtualHorizontalStackLayout` is the same stack laid out from left to right ([Horizontal](#horizontal)); everything below holds for it along X.

**`SkUiVirtualVerticalStackLayout` needs a drawn scroller above it.** It does not scroll itself; it follows the `SkUiScrollView`s around it. Use `SkUiVirtualScrollView` (a scroll view with one inside) for a plain list, or put the layout inside your own `SkUiScrollView` (see [Which one](#which-one)).

**MAUI counterpart:** none directly. `SkUiVirtualScrollView` covers plain `CollectionView` lists (`ItemsSource`, `ItemTemplate`, `RemainingItemsThreshold`, `ScrollTo` by index); for selection, item taps, a header / footer, an empty view or pull-to-refresh use [`SkUiCollectionView`](SkUiCollectionView.md) (built on this layout; also grouped). Design: [ScrollingAndCollectionViews.md](../design/ScrollingAndCollectionViews.md#virtual-stack-implemented).

## How it works

- **Visible window.** The layout's window is what its ancestor scrollers can show: the intersection of every ancestor `SkUiScrollView`'s viewport (and the surface), in the layout's own coordinates. So the layout works as a scroller's content, below a header or other content in a scrolled page, or inside another scrolled list, and only realizes what could be visible.
- **Indexed extent.** Every item keeps its index and its place in the content: the layout is as tall as all items together, so the scroll offset, the scroll bar and `ScrollToIndex` keep their meaning.
- **Sizes.** Each item may have a different height. Realized items are measured (against the layout's width, with an unconstrained height); their heights are kept after they are released. Items never measured are estimated: `EstimatedItemSize`, or else the average height measured so far. `ItemExtent` gives every item one height: the fast path, where positions need no measuring and nothing is estimated. `QueryItemSize` lets the app give each item its height up front ([Sizes from the app](#sizes-from-the-app)).
- **Scroll anchoring.** When items before the first visible one change height (measured for the first time while scrolling up, an image loaded, inserted or removed), the scroll offset moves by the same amount, so what shows stays in place. This also works during a fling or an animated scroll on the render thread: the correction reaches the running motion with the frame that brings the new layout, and the motion continues from it. While the start of the list shows, nothing is anchored (inserted items at the top push the others down).
- **Prefetch and budget.** Visible items are created at once. Items up to `PrefetchFactor` viewport lengths (or `PrefetchDistance` DIPs) ahead (in the scroll direction; while a fling runs, further by the distance it is about to travel) and `PrefetchBehindFactor` behind are created before they show, within a UI-thread time budget per frame (at least one item per frame) that is chosen automatically from the measured frame rate, item cost and scroll speed; the rest continues on the next frames.
- **Release and recycling.** Items further than `ReleaseFactor` viewport lengths from the window are released. Template views go back to a pool per template (per `DataTemplateSelector` result) and are rebound to another item (`BindingContext`) instead of being created again. Views waiting for reuse keep their last item as binding context until rebound (as MAUI's `CollectionView`); replacing `ItemsSource` clears them. `ItemFactory` views are not recycled: `ScrollToIndex` to an item not measured yet creates one only to measure it. Scrolling never re-records or remeasures items that stay; an item that changes size by itself (its content changed) is measured again in the next layout.
- **Collection changes.** With an `INotifyCollectionChanged` source, inserts, removes, moves and replacements realize or release only the items they touch; the rest keep their views and sizes (sizes from `QueryItemSize` are asked for again where an index changed), and moved items keep their measured sizes. A change raised without its index (an `Add` at -1) starts over. The source is listened to weakly: a long-lived collection does not keep the layout alive.
- **Items are ordinary drawn children:** taps, buttons, nested carousels and screen readers work as anywhere else; scrolling is the ancestor scroller's.

## How to use

```xml
<sk:SkUiVirtualScrollView ItemsSource="{Binding Orders}" ItemSpacing="4"
                          RemainingItemsThreshold="5"
                          RemainingItemsThresholdReachedCommand="{Binding LoadMoreCommand}">
  <DataTemplate x:DataType="local:Order">
    <sk:SkUiBorder Padding="12" StrokeShape="RoundRectangle 8">
      <sk:SkUiLabel Text="{Binding Title}" />
    </sk:SkUiBorder>
  </DataTemplate>
</sk:SkUiVirtualScrollView>
```

A list section in a scrolled page, below other content:

```xml
<sk:SkUiScrollView>
  <sk:SkUiVerticalStackLayout>
    <sk:SkUiLabel Text="Recent" FontSize="22" />
    <sk:SkUiScrollView Orientation="Horizontal"><!-- carousel --></sk:SkUiScrollView>
    <sk:SkUiVirtualVerticalStackLayout ItemsSource="{Binding Feed}" ItemTemplate="{StaticResource FeedCard}" />
  </sk:SkUiVerticalStackLayout>
</sk:SkUiScrollView>
```

Items from code, endless (the factory is asked until it returns `null`) or with a known count:

```csharp
var log = new SkUiVirtualScrollView()
    .SetItemFactory(index => index < entries.Count ? new SkUiLabel { Text = entries[index] } : null);
await log.ScrollToIndex(entries.Count - 1, ScrollToPosition.End, animated: false);
```

Item views that take their data from the binding context in `OnBindingContextChanged` (instead of bindings) rebind fastest when recycled.

## Key properties (`SkUiVirtualVerticalStackLayout`)

| Member | Default | Notes |
| --- | --- | --- |
| `ItemsSource` | `null` | Items; one view each from `ItemTemplate`, with the item as its binding context. `IList` sources are read by index; other sequences are copied once. Takes precedence over `ItemFactory` |
| `ItemTemplate` | `null` | Drawn views only; a `DataTemplateSelector` chooses per item (views are recycled per selected template). Without a template, items show their text in an `SkUiLabel` |
| `ItemFactory`, `ItemFactoryCount` | `null` | Items by index from code (no recycling: pool views in `ItemReleased`). Without a count, the list is endless until the factory returns `null`. `SetItemFactory(factory, count)` |
| `ItemSpacing`, `Padding` | 0 | Gap between items; space around them |
| `ItemExtent` | 0 | When positive, the height of every item (fast path) |
| `EstimatedItemSize` | 0 | Height assumed for items not measured yet; 0: the average measured height |
| `PrefetchFactor` | 1 | Viewport lengths created ahead of the window, in the scroll direction (plus a running fling's travel) |
| `PrefetchDistance` | -1 | When 0 or more, DIPs created ahead of the window instead of `PrefetchFactor`'s viewport lengths (the same distance in every viewport); -1: the factor. `SetPrefetchDistance` |
| `PrefetchBehindFactor` | 0.5 | Viewport lengths kept created behind the window |
| `ReleaseFactor` | 2 | Items further than this many viewport lengths are released (never closer than the prefetch distance plus half a viewport); `∞` keeps every created item |
| `QueryItemSize` | `null` | `Func<int, object?, double>`: an item's height (width when horizontal) from its index and item, or `NaN` to measure it; see [Sizes from the app](#sizes-from-the-app). `SetQueryItemSize` |
| `PrefetchBudget` | `null` (automatic) | UI-thread time per frame for prefetch (at least one item per frame); leave it automatic |
| `RemainingItemsThreshold` | -1 | When what shows changes and the last item in the uncovered band (see below) is this close to the end, `RemainingItemsThresholdReached` is raised and `RemainingItemsThresholdReachedCommand` (+ `…Parameter`) runs, once per item count |
| `LoadMoreMode`, `LoadMorePosition` | `None`, `End` | When the layout asks for more items, and at which end: a load-more row (`Manual`) or when that end shows (`Auto`, `AutoOnUserScroll`); see [Load more](#load-more). `SetLoadMoreMode`, `SetLoadMorePosition` |
| `LoadMoreCommand` (+ `…Parameter`), `LoadingMore` | `null` | Run (and raised) when the layout asks; while the command cannot execute there is nothing more to load. `SetLoadMoreCommand`, `SetLoadMoreCommandParameter` |
| `LoadMoreTemplate` | `null` | The load-more row (drawn views; the list's binding context); default a "Load more" button and a spinner while loading. `SetLoadMoreTemplate` |
| `IsLoadMoreActive` | `false` | Two-way: set by the layout when it asks; set it back to `false` when the items are added |
| `VirtualScrollMode` | `Normal` | `InfiniteFeed` (loads at the end without a `LoadMoreMode`, estimates released items again) or `Loop` (the items wrap around); see [Scroll modes](#scroll-modes). `SetVirtualScrollMode` |
| `ItemCount`, `FirstVisibleIndex`, `LastVisibleIndex` | | Read-only; the visible indices raise `PropertyChanged`. They count items showing under views drawn over the scroller |
| `ScrollToIndex(index, position, animated)`, `ScrollToItem(item, …)` | | Scrolls the innermost vertical scroller around the layout (`MakeVisible`, `Start`, `Center`, `End`). The item is measured first; it keeps its place on screen while items before it are measured on the way, so it lands where asked. Before the first layout, and after an orientation change until the next one, the request waits for that layout (changed while the stack is not shown, the task completes at once and the item shows once the stack does) |
| `GetRealizedView(index)`, `RemeasureItem(index)` | | The item's view while realized; measure an item again (a released item's height is forgotten and estimated) |
| `ItemRealized`, `ItemReleased` | | `SkUiVirtualItemEventArgs`: `Index`, `View`, `Item` |
| `VisibleRangeChanged` | | `SkUiVisibleRangeChangedEventArgs`: `FirstVisibleIndex`, `LastVisibleIndex` |

`SkUiVirtualScrollView` is an `SkUiScrollView` (vertical unless its `Orientation` says otherwise, see [Horizontal](#horizontal)) whose content is the layout (`Items`; setting another `Content` throws, and one set through a binding or `SetValue` is put back with a trace line), and keeps everything a scroll view has (scroll bars, overscroll, snap points, `Scrolled`). In XAML its content is the `ItemTemplate`.

Both implement **`ISkUiVirtualList`**: the list members above except `Padding` (the scroll view has its own) and the fluent setters. The scroll view forwards each of them to `Items`, and declares its bindable properties from the layout's (same names, types, defaults and validation), so the two cannot drift apart; a test checks every member of the interface. `ISkUiVirtualList` extends **`ISkUiItemsView`**, the members every list has (all but the item factories and the realized / released events), which [`SkUiCollectionView`](SkUiCollectionView.md) implements too, under the same names. Code that only configures or follows a list can take an `ISkUiItemsView` (any of the three) or an `ISkUiVirtualList`.

### Which one

- The list is the whole scrolling area (the usual `CollectionView` replacement): `SkUiVirtualScrollView`.
- The list is one section of a longer scrolled page (below a header, a carousel, a form): `SkUiVirtualVerticalStackLayout` inside your own `SkUiScrollView`.
- Never `SkUiVirtualVerticalStackLayout` without a drawn scroller above it:
  - **directly in a page:** it is as tall as all its items, clipped by the surface; it creates only the first screenful and nothing scrolls;
  - **in a native MAUI `ScrollView` around the surface:** the surface becomes as tall as the list, so every item is created (no virtualization). Make the list drawn scrolling instead: an `SkUiScrollView` (or `SkUiVirtualScrollView`) inside the surface, with the surface given a height.

  Shown that way, the layout writes one `SkiaUi:` trace line (debug output) per instance: `… has no drawn scroller (SkUiScrollView) above it …`.

### `PrefetchBudget`

Creating an item view (inflating its template, binding, measuring) runs on the UI thread. Items that show are always created at once, whatever it costs: a visible gap would be worse than a slow frame. The prefetch budget limits only the items created ahead of time: per UI frame, prefetch stops once the budget is spent (always after at least one item), and continues on the next frame. Flings run on the render thread and do not stutter when the UI thread is busy; too small a budget lets prefetch fall behind a fast fling (rows show blank at the edge for a frame or two), too large a budget makes UI frames long while the list fills.

**Automatic (default, `null`).** Nothing to tune; the budget is chosen every frame from measurements:

- **Frame length:** measured from the UI frames (the surface's animation clock), so 60, 90 and 120 Hz screens, and a UI running slower than its display, are all accounted for.
- **Item cost:** each list measures what realizing its items takes (template or recycling, binding, measuring). An expensive template or a slow device raises it.
- **Idle:** a quarter of a frame (about 4 ms at 60 Hz, 2 ms at 120 Hz).
- **Scrolling:** what the items scrolling into the prefetch area per frame cost (speed × frame length ÷ item height × item cost, with a 1.5× margin), at least a quarter and at most three quarters of a frame.
- **Falling behind:** when items had to be created as they came into view during a scroll, the next budgets are doubled (up to 4×), then relax again.

**Fixed.** Setting a `TimeSpan` replaces the automatic budget: `TimeSpan.Zero` creates one prefetched item per frame (deterministic steps, tests); a large value creates everything ahead in one frame. The **SkUiVirtualVerticalStackLayout** demo page shows the item cost, the budget in use and the frame length in its status line.

### Sizes from the app

`QueryItemSize` gives items their length along the stack before they are created: return the height (the width in a horizontal stack) for an index and its item (the `ItemsSource` item; `null` for factory items), or `double.NaN` to measure that item. Every item's size is then known up front, so the extent, the scroll bar and `ScrollToIndex` are exact in a list of items of different sizes from the first frame: no estimate, no correction on the way, no item measured only to scroll past it. Items are measured and arranged at that size, as with `ItemExtent`, whatever their views would measure.

```csharp
var chat = new SkUiVirtualScrollView { ItemsSource = messages, ItemTemplate = bubble }
    .SetQueryItemSize((_, item) => item is Message { Kind: MessageKind.Photo } ? 220 : double.NaN); // photos: known; text: measured
```

It is asked for every item when the items are replaced or the sizes forgotten (the property set, a new width, `ItemExtent` or the orientation changed), for the items whose indices a change moved (an insert or a removal from its index on, a move between its two places) and for replaced items, as an item is realized, and by `RemeasureItem` for an item that is not realized. Each of these can ask once per item, so keep it a lookup or a calculation (no view), all the more in long lists whose width animates or whose start changes often; call `RemeasureItem(index)` when the size it gives for an item changes. Negative and infinite results count as `NaN`; `ItemExtent` takes precedence. `SkUiVirtualScrollView` forwards it (a CLR property, not bindable, as `ItemFactory`).

### Horizontal

`SkUiVirtualHorizontalStackLayout` lays the items out from left to right (from right to left in right-to-left layouts) inside a horizontal `SkUiScrollView`; `SkUiVirtualScrollView` does the same when its `Orientation` is `Horizontal` (`Vertical`, `Both` and `Neither` stack vertically; changing it forgets the measured sizes):

```xml
<sk:SkUiScrollView Orientation="Horizontal" HeightRequest="160">
  <sk:SkUiVirtualHorizontalStackLayout ItemsSource="{Binding Photos}" ItemSpacing="8"
                                       ItemTemplate="{StaticResource PhotoCard}" />
</sk:SkUiScrollView>

<sk:SkUiVirtualScrollView Orientation="Horizontal" ItemsSource="{Binding Photos}" HeightRequest="160">
  <DataTemplate><local:PhotoCard /></DataTemplate>
</sk:SkUiVirtualScrollView>
```

Along X: `ItemExtent`, `EstimatedItemSize` and `QueryItemSize` are widths, the prefetch and release distances are horizontal, and `ScrollToIndex` scrolls the innermost horizontal scroller. Items are measured at the layout's height; given no height (in a vertical stack), the layout is as tall as its tallest realized item. It derives from `SkUiVirtualVerticalStackLayout` (its items, template, factory and events), so its fluent setters return that type. MAUI's `HorizontalStackLayout` is not virtualized; a horizontal `CollectionView` maps to this stack or to [`SkUiCollectionView`](SkUiCollectionView.md) with `Orientation="Horizontal"`.

### Load more

The collection view's load-more, in the engine (since 1.20), so the stacks, `SkUiVirtualScrollView` and lists built on `SkUiVirtualVerticalStackLayoutBase` have it under the same names:

```xml
<sk:SkUiVirtualScrollView ItemsSource="{Binding Posts}"
                          LoadMoreMode="AutoOnUserScroll" LoadMoreCommand="{Binding LoadMore}"
                          IsLoadMoreActive="{Binding IsLoadingMore}">
  <DataTemplate><local:PostView /></DataTemplate>
</sk:SkUiVirtualScrollView>
```

- **Modes:** `Manual` shows the load-more row (a "Load more" button by default, or `LoadMoreTemplate`) while `LoadMoreCommand` can execute, and a tap on it asks; `Auto` asks when that end of the items shows in the band the scroller's insets leave (also when the items do not fill the scroller); `AutoOnUserScroll` as `Auto`, once the user has dragged the list since its `ItemsSource` was set.
- **Asking:** sets `IsLoadMoreActive` (the row shows a spinner, in every mode), raises `LoadingMore` and runs the command. The app adds the items and sets `IsLoadMoreActive` back to `false`; an automatic mode asks again if the end still shows once the new items are laid out. An answer that brought no items is asked again only by a scroll, a new command or parameter, or `CanExecuteChanged`.
- **Where:** after the last item (`End`) or before the first (`Start`, older messages of a chat: inserted items keep what shows in place). The row is laid out inside `Padding`, across the items' width, and counts in the extent and in `ScrollToIndex`; in a horizontal stack it is as tall as the items and follows the flow direction. The row showing, hiding or changing (button, spinner) keeps what shows in place, except a start row while the start shows: it pushes the items, so a spinner there shows.
- `RemainingItemsThreshold` works independently (to fetch the next page before the end shows), and an endless `ItemFactory` needs neither.

`SkUiVirtualScrollView` forwards all of it to `Items`; its `LoadingMore` is the layout's event (the layout is the sender). The [collection view](SkUiCollectionView.md) keeps its own members, with its load-more row between the items and the footer.

### Scroll modes

`VirtualScrollMode` (since 1.20) says how the ends of the items are treated, on both layers and in both directions:

- **`Normal`** (default): a list with a start and an end; released items keep their measured sizes, so the extent and the scroll bar stay put.
- **`InfiniteFeed`:** an endless feed.
  - **Loading:** more items load at the end automatically: `LoadMoreMode` `None` reads as `Auto` (give the list a `LoadMoreCommand` or a `LoadingMore` handler; a mode set explicitly wins). On Core, which has no load-more row, page with `RemainingItemsThreshold` or an endless `ItemFactory`.
  - **Released items are estimated again:** an item released far from what shows forgets its measured size (a size from `QueryItemSize` is asked for again), and the scroll offset follows so nothing on screen moves. Scrolled back, items are measured again as they come. What was scrolled past leaves no views, no recycled views beyond the pool and no measured sizes behind; the items themselves are the app's.
  - **Scroll bar (1.21):** maps the loaded items, as in `Normal`, but its thumb keeps its length while more items load, so the thumb moves back as the feed grows instead of also shrinking each time. It gets longer again when the items get fewer or the viewport changes. This holds for a feed directly in its scroller and for one under a header in a stack there.
- **`Loop`:** the items wrap around in both directions (a carousel-like strip of cards, a wheel of days), with items of any size.
  - **Strip:** the layout lays out copies of the items, enough on either side for the longest fling, and starts at the first item of the middle copy. Once the scroll drifts three quarters of a round from it, the strip moves back by whole rounds and the offset with it: nothing on screen moves and a running fling goes on. Measured sizes hold for every copy of an item.
  - **Indices are items':** `ItemRealized`, `ItemReleased`, `VisibleRangeChanged` and `GetRealizedView` report items, so `FirstVisibleIndex` can be greater than `LastVisibleIndex` (the end of a round shows between them); an item shows in several views at once when a round is shorter than the viewport. `ScrollToIndex` takes the shorter way round.
  - **No end:** no load-more (the row is hidden, the commands never run) and no `RemainingItemsThreshold`.
  - **Changes:** a change of the items keeps the first item that shows where it shows, and keeps the views of the items it does not touch, as in `Normal` mode (1.21): an insertion or removal shifts the views after it in every copy, a replacement rebinds only the replaced items' views, a move releases the moved items' views (and realizes them where they land, if that shows). An insertion of more items than were realized realizes what shows, not all of them. A reset (`Clear`, a new `ItemsSource`), or switching to or from `Loop`, releases every view.
  - **Scroll bar (1.21):** the bar maps one round of the items, not the strip of copies: the thumb is as long as the share of a round that shows, and its place is where the first visible item is among the items. As the list wraps the thumb jumps back to the start (or, scrolling back, to the end). Dragging the thumb scrolls within the round it started in, from its first item to its last; pressing the track pages one viewport, as on any bar. Right to left, the thumb follows the offset, as in every horizontal list.
  - **Alone in its scroller:** content before or after a looping list is many rounds away, so the bar maps the round only when the list is the scroller's content. Snap points work (one per item, in every copy).

```xml
<sk:SkUiVirtualScrollView ItemsSource="{Binding Days}" VirtualScrollMode="Loop" Orientation="Horizontal"
                          HorizontalScrollBarVisibility="Never" SnapPointsType="Mandatory">
  <DataTemplate><local:DayCard /></DataTemplate>
</sk:SkUiVirtualScrollView>
```

A [carousel](SkUiCarouselView.md) loops too (`Loop`): use it for pages of one size with a position, swipes and an indicator; use a looping virtual list for items of different sizes or many on screen.

## Under drawn bars

The layout has no `ViewportInsets` of its own: it has no viewport to cover. It follows the insets of the [`SkUiScrollView`](SkUiScrollView.md#how-it-works) around it (`SkUiVirtualScrollView` inherits them): `ScrollToIndex`, `ScrollToItem` and snap points place items in the band the insets leave, and `RemainingItemsThreshold` waits for an item to reach that band, so an item still behind a bottom bar has not been reached.

## Custom lists (`SkUiVirtualVerticalStackLayoutBase`)

`SkUiVirtualVerticalStackLayout` is one subclass of an abstract engine, `SkUiVirtualVerticalStackLayoutBase`. Derive from the engine for a list control of your own that exposes only the API it needs (no `ItemsSource`, `ItemTemplate` or `ItemFactory` that would mean nothing for it): a contact list, a calendar, a log viewer, a chat. The base class keeps everything about the window, sizes, anchoring, prefetch, release, recycling, events and `ScrollToIndex`, and the public settings above (`Spacing`, `ItemExtent`, `PrefetchFactor`, …).

The subclass answers per item index, and reports the items:

| Member | Kind | What it does |
| --- | --- | --- |
| `CreateItemView(index, recycleKey)` | abstract | Creates a new view for an item (a drawn, unparented `ISkUiView`). Returns `null` only to end an endless list |
| `GetRecycleKey(index)` | virtual (`null`) | Views with the same key are interchangeable (a template, a kind of row): released views are kept per key and rebound to the next item with that key. `null`: not recycled |
| `BindItemView(index, view, recycleKey)` | virtual | Shows an item in a new or recycled view, before it is attached and measured |
| `UnbindItemView(index, view)` | virtual | A view left the layout: stop work started for it (image loads, subscriptions) |
| `GetItem(index)` | virtual (`null`) | The item reported in `ItemRealized` / `ItemReleased` |
| `ResetItems(count, hasMoreItems)` | protected | The items were replaced (also the first time): every view released, sizes forgotten |
| `InsertItems`, `RemoveItems`, `ReplaceItems`, `MoveItems` | protected | Incremental changes: only the items they touch are realized or released; what shows stays in place |
| `HasMoreItems` | protected | An endless list: while `true`, the layout asks `CreateItemView` for item `ItemCount` near the end (`null` ends it); set it again when more may follow |
| `CreateLoadMoreView()` | virtual (`null`) | The view of the load-more row, for a list that lays it out itself (since 1.24); it takes its own taps. `null`: `LoadMoreTemplate`, or the button and spinner |
| `RequestLoadMore()` | protected | Asks for more items now, as a tap on the load-more row (since 1.24) |
| `TakeRecycledView(key)`, `ClearRecycledViews()` | protected | A recycled view for a new item of an endless list; drop the pool when keys stop creating the same views |
| `RecycledViews` | protected | The views waiting for reuse, which keep what they showed last: have them let go of items that are gone |

```csharp
public sealed class ContactList : SkUiVirtualVerticalStackLayoutBase
{
    private IReadOnlyList<Contact> _contacts = [];

    public void Show(IReadOnlyList<Contact> contacts)
    {
        _contacts = contacts;
        ResetItems(contacts.Count);
    }

    protected override object? GetRecycleKey(int index) => _contacts[index].IsGroup ? "header" : "row";

    protected override ISkUiView CreateItemView(int index, object? recycleKey) =>
        recycleKey is "header" ? new SkUiLabel { FontSize = 13 } : new ContactRow();

    protected override void BindItemView(int index, ISkUiView view, object? recycleKey)
    {
        if (view is SkUiLabel header)
            header.Text = _contacts[index].Name;
        else
            ((ContactRow)view).Show(_contacts[index]);
    }
}
```

Use it like the built-in layout, inside a drawn scroller (`<sk:SkUiScrollView><local:ContactList x:Name="Contacts" /></sk:SkUiScrollView>`). The calls come on the UI thread while scrolling and laying out: keep them cheap, and change the items (`ResetItems`, `InsertItems`, …) outside them.

## Core twin (`SkUiCoreVirtualStackLayout`)

`SkUiCoreVirtualStackLayout` (1.20) is the same stack on Core nodes, for Core trees (a table, a data grid, a document of
blocks). It runs on the same engine as the SkUi stacks: the window, sizes and estimates, anchoring (also during flings),
prefetch and its budget, release, recycling, collection changes, the threshold and `ScrollToIndex` behave as described above.

- **Inside an `SkUiCoreScrollView`** (or any drawn scroller above it: a Core stack in an `SkUiCoreHost` under an
  `SkUiScrollView` follows that one). Without one it realizes only what the surface shows, and says so once in the trace.
- **One class for both directions:** `Orientation` (`Vertical` by default) picks the axis; put it in a scroller with the same
  `Orientation`.
- **Items:** `ItemsSource` with nodes from a factory, a binder and a recycle key, as the Core carousel:
  `SetItemFactory(item => new SkUiCoreBox(), (node, item) => ((SkUiCoreBox)node).SetColor(...), item => key)`. Nodes with the
  same key are interchangeable: released ones are rebound to the next item with that key. Without a factory each item shows
  its text in an `SkUiCoreLabel`. An endless or counted list makes a node per index instead: `SetItemFactory(index => node)`
  (`null` ends it) or `SetItemFactory(index => node, count)`; those nodes are not recycled.
- **The same settings and events:** `ItemSpacing`, `Padding`, `ItemExtent`, `EstimatedItemSize`, `QueryItemSize`,
  `PrefetchFactor`, `PrefetchDistance`, `PrefetchBehindFactor`, `ReleaseFactor`, `PrefetchBudget`,
  `RemainingItemsThreshold`, `VirtualScrollMode` (a feed estimates released items again; no automatic loading without a
  load-more row); `ItemRealized` / `ItemReleased` (with the node), `VisibleRangeChanged`,
  `RemainingItemsThresholdReached`; `GetRealizedNode`, `RemeasureItem`, `ScrollToIndex`, `ScrollToItem`.
- **Not on Core:** the load-more row (`LoadMoreMode`, its template and commands): page with `RemainingItemsThreshold`.

```csharp
var rows = new SkUiCoreVirtualStackLayout()
    .SetItemsSource(orders)
    .SetItemSpacing(4)
    .SetItemFactory(_ => new OrderRow(), (node, item) => ((OrderRow)node).Show((Order)item!));
var scroller = new SkUiCoreScrollView();
scroller.SetContent(rows);
host.SetContent(scroller);
```

## Limits

- A looping list belongs alone in its scroller; its bar maps one round only there. The roadmap's alternative, a bar that shows direction and speed instead of a position, was not built (1.21 D5: a round's thumb can be dragged to a place).
- The Core stack has no load-more row.
- Across its axis the window is not checked: a horizontal strip scrolled out of view in a vertical page keeps the items of its own window realized (and the same for a vertical list in a horizontal pager).
- `PrefetchDistance`, `QueryItemSize` and `VirtualScrollMode` are not in `ISkUiItemsView` / `ISkUiVirtualList` (adding interface members would break the 1.x API); the collection view has `PrefetchDistance` but no `QueryItemSize` (its rows are not its items).
- The first layout does not know where the layout will be placed: it realizes as if at the top of its scroller's viewport (a little more than needed below a header).
- `ScrollToIndex` with an animation through many estimated items keeps the target exact by moving the offset as items are measured; the content passing by can jump slightly during such a jump.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form: getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **Gestures** use SkiaUi's gesture arena. See [EventMechanism.md](../design/EventMechanism.md).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).

## Related

Gallery: `VirtualScrollViewDemoPage` (next to MAUI's `CollectionView`), `VirtualVerticalStackLayoutDemoPage` (a feed below a header and a carousel; paged or endless), `VirtualHorizontalStackLayoutDemoPage` (a strip of cards of different widths, queried or measured; right to left), `CoreVirtualStackLayoutDemoPage` (10,000 Core rows recycled per key; horizontal, right to left). Tests: `VirtualVerticalStackLayoutTests`, `VirtualHorizontalStackLayoutTests`, `VirtualStackSizingTests`, `VirtualStackLoadMoreTests`, `CoreVirtualStackLayoutTests`; leak scenarios `VirtualListScrolled`, `VirtualHorizontalListScrolled`, `CoreVirtualStackScrolled`; benchmark `virtual-fling`.
