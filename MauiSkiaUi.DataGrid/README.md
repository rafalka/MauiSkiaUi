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

## Cells

`CellTapped`, `CellDoubleTapped`, `CellLongPressed` and `CellSecondaryTapped` (the right mouse button) give the cell (`RowIndex`, `Item`, `Column`) and the position in the grid; `CellTappedCommand` gets the cell. A button in a template keeps its own taps. `GetCellAt(point)` and `GetCellBounds(rowIndex, column)` help to place a menu or an editor.

```csharp
grid.CellTapped += (_, args) => Open((Order)args.Cell.Item!);
await grid.ScrollToAsync(grid.GetRowIndex(order), totalColumn, ScrollToPosition.Center);
```

## Size

Only the rows and columns near the viewport have cells, so the size of the table does not matter. Lists that are `INotifyCollectionChanged` and items that are `INotifyPropertyChanged` are followed.
