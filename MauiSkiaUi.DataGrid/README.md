# SkiaUi.Maui.DataGrid

A drawn data grid for [SkiaUi.Maui](https://www.nuget.org/packages/SkiaUi.Maui/): a row per item, a column per value, a header that stays and leading columns that can stay too.

**Preview API:** the names and types of this package can still change in 1.25. SkiaUi.Maui itself keeps its 1.x compatibility.

## Use

`SkUiDataGrid` is a view like any other `SkUi*` control. With a height (a star row, a `HeightRequest`) it scrolls by itself, both ways. On a page in an `SkUiScrollView`, or with `VerticalOptions="Start"`, it is as tall as its rows.

```xml
<grid:SkUiDataGrid xmlns:grid="clr-namespace:MauiSkiaUi.DataGrid;assembly=MauiSkiaUi.DataGrid"
                   ItemsSource="{Binding Orders}" FrozenColumnCount="1">
    <grid:SkUiDataGridColumn Header="Customer" Binding="{Binding Customer}" Width="*" MinimumWidth="120" />
    <grid:SkUiDataGridColumn Header="Total" Binding="{Binding Total}" Format="N2" HorizontalTextAlignment="End" />
</grid:SkUiDataGrid>
```

```csharp
var grid = new SkUiDataGrid().SetFrozenColumnCount(1).SetItemsSource(orders)
    .AddColumn(new SkUiDataGridColumn().SetHeader("Customer").SetWidth(160).SetValue(item => ((Order)item).Customer))
    .AddColumn(new SkUiDataGridColumn().SetHeader("Total").SetFormat("N2").SetValue(item => ((Order)item).Total));
```

A column's `Width` is in DIPs, `Auto` (its header and the cells seen so far) or a share of the room that is left (`*`, `2*`), between its `MinimumWidth` and `MaximumWidth`. `ActualWidth` is the result.

## Look

`GridStyle` holds fonts, colors, lines and alternate rows. What is not set comes from the grid's `SkUiColorScheme`.

```csharp
grid.GridStyle = SkUiDataGridStyle.Default with { GridLines = SkUiDataGridLines.Both, ShowsAlternateRows = true };
```

`RowStyle` and a column's `CellStyle` are functions from the item to a style. Keep the styles in fields: the functions run while the grid scrolls. They run again when an item raises `PropertyChanged`; call `Refresh()` when something else they read changes.

```csharp
static readonly SkUiDataGridCellStyle Late = new() { BackgroundColor = Colors.MistyRose, FontAttributes = FontAttributes.Bold };

grid.RowStyle = item => ((Order)item).IsLate ? Late : null;
```

`HoverHighlight` (`None` by default) highlights the `Row`, the `Column` or the `Cell` under the mouse, or several of them; `HoveredRowColor`, `HoveredColumnColor` and `HoveredCellColor` of the `GridStyle` are drawn over them, so use translucent colors.

```csharp
grid.HoverHighlight = SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column;
```

A column with a `CellTemplate` shows a drawn view (`SkUi*`) bound to the item, one with a `HeaderTemplate` a view bound to the column. Texts scroll faster, so use templates for what a text cannot show.

```xml
<grid:SkUiDataGridColumn Header="Paid">
    <grid:SkUiDataGridColumn.CellTemplate>
        <DataTemplate x:DataType="local:Order">
            <skui:SkUiCheckBox IsChecked="{Binding IsPaid}" HorizontalOptions="Center" />
        </DataTemplate>
    </grid:SkUiDataGridColumn.CellTemplate>
</grid:SkUiDataGridColumn>
```

Columns next to each other with the same `HeaderGroup` share a header above theirs (`HeaderGroupHeight`).

```xml
<grid:SkUiDataGridColumn Header="Street" HeaderGroup="Address" Binding="{Binding Street}" />
<grid:SkUiDataGridColumn Header="City" HeaderGroup="Address" Binding="{Binding City}" />
```

## Sorting and filtering

A tap on a header sorts by its column: ascending, descending, then in the order of the items. `SortMode="Multiple"` keeps the columns sorted before, `None` turns it off, and `CanSort="False"` does for one column. `SortDescriptions` is the same from code.

```csharp
grid.SetSortDescriptions(new(customer), new(total, IsDescending: true));
grid.Filter = item => ((Order)item).Customer.Contains(search);
grid.Refresh(); // after `search` or the items changed
```

Your list keeps its order; only the rows are sorted and filtered, so a row's index (`GetRowItem`, `GetRowIndex`) is not the item's index in the list. New items go to their place. An item whose values change stays where it is until `Refresh()` or the next sort.

Numbers and dates are sorted as such, whatever the `Format`. A column's `SortKey` sorts by another value, its `SortComparer` in another order. A `HeaderTemplate` can show the column's `SortDirection`.

If a server sorts, set `SortsItems="False"`: the headers show and change the sort, and `SortChanged` tells when to load the items in that order. `Sorting` comes before a tap sorts and can cancel it.

## Resizing

With `CanResizeColumns="True"` the edges of the headers can be dragged, between the column's `MinimumWidth` and `MaximumWidth`. The new size is the column's `Width`, so a two-way binding can keep it. `CanResize="False"` leaves a column out.

## Selection

`SelectionMode` lets taps select rows: one (`Single`, `SingleDeselect`) or several (`Multiple`), as in `SkUiCollectionView`. `SelectedItem` binds two-way; `SelectedItems` is a list, the grid's own or one of yours. It is the item that is selected, so sorting and filtering keep it.

```xml
<grid:SkUiDataGrid ItemsSource="{Binding Orders}" SelectionMode="Single" SelectedItem="{Binding Current}" />
```

With `IsExtendedSelectionEnabled="True"`, `Multiple` works as in desktop apps: a click selects only its row, Ctrl+click (Command on Apple's) adds or removes one, Shift+click selects the rows up to it. `SelectAll()`, `ClearSelection()` and `UpdateSelectedItems(items)` change many rows as one change.

`SelectionChanging` comes before a change by the user and can cancel it; `SelectionChanged` and `SelectionChangedCommand` tell of every change. `SelectedRowColor` and `SelectedTextColor` of the `GridStyle` are the look.

## Loading more

With a `LoadMoreMode` the grid asks for more items at its end: `Manual` shows a "Load more" button after the last row, `Auto` asks when the last row shows (and while there are too few to fill the grid), `AutoOnUserScroll` once the user has scrolled. It sets `IsLoadMoreActive`, which shows a spinner, raises `LoadingMore` and runs the `LoadMoreCommand`. Add the items to the list of `ItemsSource` and set `IsLoadMoreActive` back to `false`.

```xml
<grid:SkUiDataGrid ItemsSource="{Binding Orders}" LoadMoreMode="Auto"
                   LoadMoreCommand="{Binding LoadMore}" IsLoadMoreActive="{Binding IsLoading}" />
```

There is nothing more to load while the command cannot execute. `LoadMoreTemplate` replaces the button and the spinner. Sorting and filtering know only the items that are loaded: where that is not enough, let the server do both (`SortsItems="False"`). With a `Filter`, `Auto` loads on until rows that pass it fill the grid or nothing more can load.

## Empty view

`EmptyView` or `EmptyViewTemplate` shows in place of the rows while there are none, because there are no items or the filter hides them all. It waits while more items are loading. In XAML a text is enough: `EmptyView="No orders"`.

## Keyboard

The grid is one tab stop, with the focus ring on its `CurrentCell`.

| Key | Does |
| --- | --- |
| Up, Down | The row above or below |
| Page Up, Page Down | As many rows as show |
| Home, End | The first or last row |
| Left, Right | The column beside; with Ctrl or Command the first or last one |
| Space | Selects the row; without a `SelectionMode` the same as Enter |
| Enter | What a tap on the cell does: `CellTapped`, and with it the selection |
| Shift with a key that moves between rows | Extended selection: takes the rows along |
| Insert | Extended selection: adds or removes the row and moves on |
| Ctrl+A, Command+A | Extended selection: all rows |

In an extended selection Enter leaves the selection alone. At an end a key goes on to what is around the grid. From a focused button in a cell the keys that move go on from that cell. Headers are not reached by keys yet, so sort from code there. On Apple's systems a held arrow key moves once.

## Screen readers

A cell is read with the name of its column ("Total, 120.00") and, in a selected row, as selected; each row is read from its first column to its last. A double tap does what a tap does. A header that sorts is a button and says how it sorts. In a cell with a template the texts are read together when the cell can be tapped, and buttons by themselves. The words for the states are in `SkUiStrings`.

Give the grid itself a name with `SemanticProperties.Description`.

## Cells

`CellTapped`, `CellDoubleTapped`, `CellLongPressed` and `CellSecondaryTapped` (the right mouse button) give the cell (`RowIndex`, `Item`, `Column`) and the position in the grid; `CellTappedCommand` gets the cell. `HeaderTapped` and `HeaderTappedCommand` tell of a tap on a column's header, after it has sorted. A button in a template keeps its own taps. `GetCellAt(point)` and `GetCellBounds(rowIndex, column)` help to place a menu or an editor.

```csharp
grid.CellTapped += (_, args) => Open((Order)args.Cell.Item!);
await grid.ScrollToAsync(grid.GetRowIndex(order), totalColumn, ScrollToPosition.Center);
```

## Size

Only the rows and columns near the viewport have cells, so the size of the table does not matter. Lists that are `INotifyCollectionChanged` and items that are `INotifyPropertyChanged` are followed.

More: [SkUiDataGrid](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/controls/SkUiDataGrid.md).
