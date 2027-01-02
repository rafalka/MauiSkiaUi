# SkUiDataGrid

A drawn data grid (1.24): a row per item and a column per value, scrolled both ways, with a header that stays and leading columns that can stay too. It sorts, filters, resizes columns, selects rows by touch, mouse and keys, loads more items at its end, and is read cell by cell by screen readers. It lives in its own package, **`SkiaUi.Maui.DataGrid`** (namespace `MauiSkiaUi.DataGrid`), and needs no registration.

**Preview API:** names and types of the package can still change in 1.25.

**MAUI counterpart:** none. For a list whose rows are one template, use [`SkUiCollectionView`](SkUiCollectionView.md).

```xml
<grid:SkUiDataGrid xmlns:grid="clr-namespace:MauiSkiaUi.DataGrid;assembly=MauiSkiaUi.DataGrid"
                   ItemsSource="{Binding Orders}" FrozenColumnCount="1"
                   SelectionMode="Single" SelectedItem="{Binding Current}">
    <grid:SkUiDataGridColumn Header="Customer" Binding="{Binding Customer}" Width="*" MinimumWidth="120" />
    <grid:SkUiDataGridColumn Header="Date" Binding="{Binding Date}" Format="d" />
    <grid:SkUiDataGridColumn Header="Total" Binding="{Binding Total}" Format="N2" HorizontalTextAlignment="End" />
</grid:SkUiDataGrid>
```

```csharp
var grid = new SkUiDataGrid().SetFrozenColumnCount(1).SetItemsSource(orders)
    .AddColumn(new SkUiDataGridColumn().SetHeader("Customer").SetWidth(160).SetValue(item => ((Order)item).Customer))
    .AddColumn(new SkUiDataGridColumn().SetHeader("Total").SetFormat("N2").SetValue(item => ((Order)item).Total));
```

## Size and scrolling

With a height (a star row, a `HeightRequest`) the grid scrolls by itself, both ways. Where it may be as tall as it likes, on a page in an `SkUiScrollView` or with `VerticalOptions="Start"`, it is as tall as its rows, and the page scrolls them with the header.

Only the rows and columns near the viewport have cells, in both cases, so 10,000 rows of 60 columns scroll as 100 rows of 20 do. All rows have the same `RowHeight`.

| `SkUiDataGrid` | Meaning |
| --- | --- |
| `ItemsSource` | The items. A list that is `INotifyCollectionChanged` is followed, and so are items that are `INotifyPropertyChanged`; change a followed list on the UI thread. Otherwise call `Refresh()` |
| `Columns` | The columns, in order; the content in XAML |
| `FrozenColumnCount` (0) | How many visible leading columns stay while the others scroll. A header group is frozen as a whole |
| `RowHeight`, `HeaderHeight` (44), `HeaderGroupHeight` (32) | Heights in DIPs. The texts follow the system text size, the heights do not: make them larger where users need it |
| `GridStyle`, `RowStyle` | The look, see [Style](#style) |
| `Refresh()` | Filters and sorts again and reads all values and styles |

## Columns

| `SkUiDataGridColumn` | Meaning |
| --- | --- |
| `Header` | The text of the header cell |
| `Value` or `Binding` | How a cell's value is read from the item: a function (the fastest way, and safe to trim) or a binding |
| `Format` | The .NET format of the value, in the current culture: `N2`, `d` |
| `HorizontalTextAlignment` | Of the cells and the header |
| `Width` (120) | DIPs, `Auto` or a share of the room that is left (`*`, `2*`) |
| `MinimumWidth` (20), `MaximumWidth` | Limits for all three, and for dragging |
| `ActualWidth` | The width it got (read-only) |
| `IsVisible` | Hides the column without removing it |
| `HeaderGroup` | Visible columns next to each other with the same text share a header above theirs, which stays in view while they scroll by |
| `CellTemplate`, `HeaderTemplate` | Drawn views (`SkUi*`) in place of the texts, bound to the item and to the column |
| `CellStyle` | The look of a cell by its item, see [Style](#style) |
| `CanSort`, `SortKey`, `SortComparer`, `SortDirection` | See [Sorting and filtering](#sorting-and-filtering) |
| `CanResize` | `False` leaves the column out of `CanResizeColumns` |

- **`Auto`** is as wide as the header and the cells of the first rows. A wider text that scrolls into view makes the column wider once the scrolling has stopped; it does not get narrower by itself.
- **Shares** divide what the other columns leave. When that is less than their minimum widths, the grid scrolls sideways.
- **Templates** are reused for other items while scrolling. Texts scroll faster, so use a template for what a text cannot show: a check box, an avatar, a button. A button in a cell keeps its own taps.

## Sorting and filtering

A tap on a header sorts by its column: ascending, descending, then in the order of the items.

| `SkUiDataGrid` | Meaning |
| --- | --- |
| `SortMode` | `Single` (default), `Multiple` (keeps the columns sorted before, which count first) or `None` (only code sorts) |
| `SortDescriptions` | The columns sorted by, from the user or from code (`SetSortDescriptions`) |
| `Filter` | A function that says which items have a row. Set it again or call `Refresh()` when something it reads changes |
| `SortsItems` (`True`) | `False` when a server sorts: the headers show and change the sort, and `SortChanged` tells when to load the items in that order |
| `Sorting`, `SortChanged` | Before a tap sorts (can be canceled), and after any change |
| `RowCount`, `GetRowItem(index)`, `GetRowIndex(item)` | The rows as shown: sorted and filtered |

Your list keeps its order; only the rows are sorted and filtered. New items go to their place. An item whose values change stays where it is until `Refresh()` or the next sort, so rows do not move under a finger.

Numbers and dates are sorted as such, whatever the `Format`, and texts in the current culture. A column's `SortKey` sorts by another value of the item, its `SortComparer` in another order.

## Resizing

With `CanResizeColumns` (`False` by default) the edges of the headers show a grip and can be dragged, between the column's `MinimumWidth` and `MaximumWidth`. The new size is the column's `Width`, so a two-way binding can keep it.

## Selection

| `SkUiDataGrid` | Meaning |
| --- | --- |
| `SelectionMode` (`None`) | `Single`, `SingleDeselect` (another tap deselects) or `Multiple` (taps add and remove rows), as in `SkUiCollectionView` |
| `IsExtendedSelectionEnabled` | With `Multiple`, as in desktop apps: a click selects only its row, Ctrl+click (Command on Apple's) adds or removes one, Shift+click selects the rows up to it. A finger still adds and removes |
| `SelectedItem` | Two-way |
| `SelectedItems` | A list: the grid's own, or one of yours, followed when it is `INotifyCollectionChanged` (an `ObservableCollection<object>`). Not a read-only one, such as an array: the grid writes to it |
| `SelectAll()`, `ClearSelection()`, `UpdateSelectedItems(items)` | Many rows as one change |
| `SelectionChanging`, `SelectionChanged`, `SelectionChangedCommand` | Before a change by the user (can be canceled), and after every change |

The item is selected, not the row: sorting keeps it, and so does a filter that hides it. An item that leaves `ItemsSource` is no longer selected.

## Highlights under the mouse

`HoverHighlight` (`None` by default) highlights what a mouse, a trackpad's pointer or a hovering pen is over: the `Row`, the `Column`, the `Cell`, or several of them. Rows that the grid scrolls under a still mouse are highlighted too; when the page around it scrolls, the highlights follow with the next move of the mouse. A finger highlights nothing.

```csharp
grid.HoverHighlight = SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column; // in XAML "Row, Column"
```

The highlights are drawn over the rows, the cell's on top, then the column's. So a move of the mouse draws no row again, whatever the cells show, and the colors (`HoveredRowColor`, `HoveredColumnColor`, `HoveredCellColor`, see [Style](#style)) have to be translucent.

## Cells and headers

| `SkUiDataGrid` | Meaning |
| --- | --- |
| `CellTapped`, `CellTappedCommand` | A tap. The command gets the `SkUiDataGridCell` (`RowIndex`, `Item`, `Column`) |
| `CellDoubleTapped`, `CellLongPressed`, `CellSecondaryTapped` | Two taps, a press and hold, and the right mouse button. The events also have the `Position` in the grid |
| `HeaderTapped`, `HeaderTappedCommand` | A tap on a column's header, also of a column that does not sort. It comes after the sort, so set `SortMode="None"` or the column's `CanSort="False"` when a tap should do something else. The command gets the column, the event also the `Position`. Not for the header over a group |
| `GetCellAt(point)`, `GetCellBounds(rowIndex, column)` | For a menu or an editor at a cell |
| `ScrollToAsync(rowIndex, column, rowPosition, …)`, `ScrollToColumnAsync(column)` | Scrolls to a row, a cell or a column. In a grid as tall as its rows, the page scrolls |
| `CurrentCell`, `CurrentCellChanged` | The cell the keyboard is on |

## Loading more and the empty view

`LoadMoreMode`, `LoadMoreCommand`, `LoadingMore`, `LoadMoreTemplate` and `IsLoadMoreActive` work as in [`SkUiCollectionView`](SkUiCollectionView.md), at the end of the rows: `Manual` shows a "Load more" button, `Auto` asks when the last row shows, `AutoOnUserScroll` only once the user has scrolled. Add the items to the list and set `IsLoadMoreActive` back to `false`. Nothing more is asked for while the command cannot execute.

The grid sorts and filters only what is loaded. Where that is not enough, let the server do it (`SortsItems="False"`). With a `Filter`, `Auto` loads on until enough rows pass it or nothing more can load.

`EmptyView` (in XAML a text is enough) or `EmptyViewTemplate` shows in place of the rows while there are none: no items, or the filter hides them all. It waits while more items are loading.

## Keyboard

The grid is one tab stop; the focus ring is on its `CurrentCell`. At an end a key goes on to what is around the grid.

| Key | Does |
| --- | --- |
| Up, Down; Page Up, Page Down; Home, End | A row, as many rows as show, the first or last row |
| Left, Right | The column beside; with Ctrl or Command the first or last one |
| Space | Selects the row; without a `SelectionMode` as Enter |
| Enter | What a tap on the cell does; in an extended selection without changing it |
| Shift with a key that moves between rows, Insert, Ctrl+A or Command+A | Extended selection: takes rows along, adds or removes one and moves on, all rows |

Headers are not reached by keys yet: offer another way to sort where that matters. On Apple's systems a held arrow key moves once.

## Screen readers

A cell is read with the name of its column ("Total, 120.00") and as selected in a selected row. Each row is read from its first column to its last, frozen or not. A double tap does what a tap does. A header that sorts, or whose taps you take, is a button; it says how it sorts ([`SkUiStrings`](../design/Localization.md)). Name the grid with `SemanticProperties.Description`. Moving the current cell with the keys reads it too. A column with a `CellTemplate` and no `Value` or `Binding` is then read by its name only, so give it one.

## Style

`GridStyle` is a `SkUiDataGridStyle`, an immutable record whose `null` colors come from the [color scheme](../design/ColorScheme.md). Copy `SkUiDataGridStyle.Default` with `with`.

| `SkUiDataGridStyle` | Meaning |
| --- | --- |
| `FontFamily`, `FontSize` (14), `TextColor`, `CellPadding` (12 at the sides) | The texts |
| `HeaderTextColor`, `HeaderFontAttributes` (`Bold`), `HeaderBackgroundColor` | The header |
| `GridLines` (`Horizontal`), `GridLineColor`, `GridLineThickness` (1) | `None`, `Horizontal`, `Vertical` or `Both` |
| `FrozenLineColor` | The line after the frozen columns, always drawn; a transparent color hides it |
| `ShowsAlternateRows`, `AlternateRowColor` | A color behind every second row |
| `SelectedRowColor`, `SelectedTextColor` | A selected row |
| `HoveredRowColor`, `HoveredColumnColor`, `HoveredCellColor` | Drawn over what is [under the mouse](#highlights-under-the-mouse): use translucent colors |

`RowStyle` and a column's `CellStyle` are functions from the item to a `SkUiDataGridCellStyle` (`BackgroundColor`, `TextColor`, `FontAttributes`) or `null`. A cell's style goes over its row's. Keep the styles in fields, as the functions run while the grid scrolls. They run again when the item raises `PropertyChanged`; call `Refresh()` when something else they read changes.

```csharp
static readonly SkUiDataGridCellStyle Late = new() { BackgroundColor = Colors.MistyRose, FontAttributes = FontAttributes.Bold };

grid.GridStyle = SkUiDataGridStyle.Default with { GridLines = SkUiDataGridLines.Both, ShowsAlternateRows = true };
grid.RowStyle = item => ((Order)item).IsLate ? Late : null;
```

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior: DIP coordinates, bindable properties with fluent `Set*` setters (invalid values: `Set*` throws; XAML, bindings and styles ignore them with a warning), the gesture arena, and user input written back as a handler value, so two-way bindings see it and one-way bindings keep applying after the user's change. In right-to-left layouts the columns run from the right.

## Not in it yet

Editing in cells (open an editor from `CellTapped`, or put a drawn field in a `CellTemplate`), groups of rows, summary and pinned rows, rows of different heights, frozen trailing columns, moving columns by dragging, a filter menu in the headers, selecting cells or ranges, copying and export, and a Core twin.

## Related

[`SkUiCollectionView`](SkUiCollectionView.md) · [`SkUiGridSplitter`](SkUiGridSplitter.md) · [Package README](../../MauiSkiaUi.DataGrid/README.md) · Gallery: `DataGridDemoPage` · Samples app: *Inventory (data grid)* (`samples/MauiSkiaUiSamples/Samples/Controls/Inventory/`: XAML over a view model, cell templates, columns in groups, filters)
