# SkiaUi.Maui.DataGrid

A drawn data grid for [SkiaUi.Maui](https://www.nuget.org/packages/SkiaUi.Maui/): a row per item, a column per value, a header that stays and leading columns that can stay too.

**Preview API:** the names and types of this package can still change in 1.25. SkiaUi.Maui itself keeps its 1.x compatibility.

## Use

`SkUiDataGrid` is a view like any other `SkUi*` control. It scrolls by itself, so give it a height (a star row, a `HeightRequest`).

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

Only the rows and columns near the viewport have cells, so the size of the table does not matter. Lists that are `INotifyCollectionChanged` and items that are `INotifyPropertyChanged` are followed.
