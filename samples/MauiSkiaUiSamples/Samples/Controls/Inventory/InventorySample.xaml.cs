using MauiSkiaUi;
using MauiSkiaUi.DataGrid;

namespace MauiSkiaUiSamples.Samples.Controls.Inventory;

/// <summary>
/// HOWTO: <see cref="SkUiDataGrid"/> in XAML over a view model (InventoryModel.cs). The page's XAML (InventorySample.xaml) shows:
/// <list type="number">
/// <item>Columns with compiled bindings to the row's item, a <c>Format</c>, and a first column that stays
/// (<c>FrozenColumnCount</c>).</item>
/// <item>Cell templates for what a text cannot show: two lines, a bar, a pill, a button with a command of the view model.</item>
/// <item>Sorting by a tap on a header, and a popup for a header that is held (ColumnMenu.xaml, in an <see cref="SkUiSheet"/>)
/// with the column's sort and filter. A <c>HeaderTemplate</c> takes the long press and shows the sort and the filter.</item>
/// <item>Filters per column (ColumnFilters.cs), owned by the view model: this file gives its test to the grid and asks for the
/// rows again when a filter changes. An <c>EmptyView</c> offers to clear them.</item>
/// <item>Groups of columns: a shared header (<c>HeaderGroup</c>), and <c>IsVisible</c> bound to the view model to hide or show
/// a group.</item>
/// <item>Selected rows in a list of the view model, with an action for all of them, and the taps on cells and headers.</item>
/// </list>
/// </summary>
public sealed partial class InventorySample : SamplePage, ISample
{
    public static SampleInfo Info { get; } = new(
        SampleSection.Controls,
        Title: "Inventory (data grid)",
        Summary: "A stock list on SkUiDataGrid, in XAML over a view model. Tap a header to sort, hold it to sort or filter by " +
                 "its column, tap rows to select them, and order what is in stock.",
        HowTo:
        [
            "Add the package `SkiaUi.Maui.DataGrid` (a preview); it needs no registration.",
            "Bind `ItemsSource`, and give each `SkUiDataGridColumn` a `Header` and a `Binding` with the item's type: " +
                "`{Binding Price, x:DataType=local:Product}`. `Format` makes the text.",
            "For what a text cannot show, set a `CellTemplate` with drawn views, bound to the row's item. Keep the `Binding` " +
                "too: the column sorts by it, and it is read when the keys move to the cell.",
            "Reach the view model from a cell with `RelativeSource AncestorType`, as the order button's `Command` does.",
            "Filter: set the grid's `Filter` to a test of the view model, and call `Refresh()` when a filter changes.",
            "Filter by column: derive a column with a `Filter` of its own (`FilterColumn`). Its `HeaderTemplate`, bound to the " +
                "column, shows a funnel while the filter is active and opens a popup on `LongPressed`.",
            "Sort from the popup with `SetSortDescriptions`; taps on the headers go on from there.",
            "Group columns: the same `HeaderGroup` on neighbors gives them a shared header. Bind their `IsVisible` to one " +
                "property to hide or show the group.",
            "Select: `SelectionMode=\"Multiple\"` with `SelectedItems` bound to an `ObservableCollection<object>`. Hear of taps " +
                "with `CellTapped` and `HeaderTapped`, or their commands."
        ],
        ThingsToKnow:
        [
            "The grid has no filter popup of its own, nor an event for a held header: both are made here, and can be copied.",
            "With a `HeaderTemplate` the grid draws no sort arrow: bind to the column's `SortDirection`, as here.",
            "`HeaderTapped` comes after the tap has sorted, so the column's `SortDirection` is the new one.",
            "`IsExtendedSelectionEnabled` makes a mouse select as in desktop apps: a click selects one row, Ctrl or Command adds " +
                "one, Shift selects up to it. A finger adds and removes rows.",
            "Items are selected, not rows: a selected product that a filter hides stays selected, and counts below the grid.",
            "A row whose item changes stays where it is, and shown, until `Refresh()`, the next sort or filter.",
            "`HeaderGroup` groups columns. The grid has no groups of rows yet; for those use `SkUiCollectionView` (see the " +
                "Contacts sample).",
            "`Filter` and `CellStyle` are functions, not bindable properties: set them in code, or with `x:Static` as the " +
                "margin's style."
        ])
    {
        MoreSources = ["InventoryModel.cs", "ColumnFilters.cs", "ColumnMenu.xaml", "ColumnMenu.xaml.cs"]
    };

    private readonly InventoryModel _model = new();

    public InventorySample() : base(Info, fillsPage: true)
    {
        InitializeComponent();
        BindingContext = _model;
        ((SkUiGrid)Content).SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container); // the surface's root: the bar at the bottom stays clear of the home indicator
        ProductGrid.Filter = item => _model.Matches((Product)item);
        _model.FilterChanged += (_, _) => ProductGrid.Refresh();
        ProductGrid.SortChanged += (_, _) => _model.UpdateCount(); // a sort filters again too
    }

    private void OnCellTapped(object? sender, SkUiDataGridCellEventArgs args)
    {
        if (args.Cell.Item is Product product)
            _model.Message = $"Tapped {args.Cell.Column.Header} of {product.Name}";
    }

    private void OnHeaderTapped(object? sender, SkUiDataGridHeaderEventArgs args) => _model.Message = args.Column switch
    {
        { CanSort: false } => $"Tapped {args.Column.Header}, which does not sort",
        { SortDirection: SkUiDataGridSortDirection.None } => "Not sorted",
        _ => $"Sorted by {args.Column.Header}, {args.Column.SortDirection.ToString().ToLowerInvariant()}"
    };

    private void OnHeaderLongPressed(object? sender, SkUiLongPressedEventArgs args)
    {
        if (sender is BindableObject { BindingContext: FilterColumn { Filter: { } filter } column })
            _ = ShowMenuAsync(column, filter);
    }

    /// <summary>Shows the popup of a column. The popup sets the filter itself; the sort is the grid's.</summary>
    private Task ShowMenuAsync(FilterColumn column, ColumnFilter filter)
    {
        var menu = new ColumnMenuModel(filter, column.SortDirection);
        var content = new SkUiScrollView { Content = new ColumnMenu(menu) }; // scrolls the field being edited above the keyboard
        return SkUiSheet.ShowAsync<bool>(ProductGrid, content, sheet =>
        {
            sheet.Title = column.Header;
            sheet.Detents = [SkUiSheetDetent.FitContent];
            sheet.Presentation = SkUiSheetPresentation.Auto; // a dialog on wide screens
            menu.Done += (_, _) =>
            {
                Sort(column, menu.Sort);
                sheet.Close(true);
            };
        });
    }

    private void Sort(SkUiDataGridColumn column, SkUiDataGridSortDirection direction)
    {
        if (direction == column.SortDirection)
            return; // only filtered: a sort by another column stays
        ProductGrid.SetSortDescriptions(direction == SkUiDataGridSortDirection.None
            ? []
            : [new SkUiDataGridSortDescription(column, direction == SkUiDataGridSortDirection.Descending)]);
    }
}

/// <summary>What the XAML refers to with <c>x:Static</c>: the grid's look, and the style of a cell by its item.</summary>
public static class InventoryStyles
{
    private const int LowMargin = 20;
    private static readonly SkUiDataGridCellStyle LowMarginStyle = new() { TextColor = Color.FromArgb("#B3261E"), FontAttributes = FontAttributes.Bold };

    public static SkUiDataGridStyle Grid { get; } = SkUiDataGridStyle.Default with
    {
        TextColor = SampleColors.Ink,
        HeaderTextColor = SampleColors.Caption,
        HeaderBackgroundColor = SampleColors.Page,
        GridLineColor = SampleColors.Border
    };

    /// <summary>Runs while the grid scrolls: it returns a style that is kept, not a new one.</summary>
    public static Func<object, SkUiDataGridCellStyle?> Margin { get; } = static item => ((Product)item).Margin < LowMargin ? LowMarginStyle : null;
}
