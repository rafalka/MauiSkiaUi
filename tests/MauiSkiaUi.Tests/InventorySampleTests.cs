using MauiSkiaUi.DataGrid;
using MauiSkiaUiSamples.Samples.Controls.Inventory;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The samples app's "Inventory (data grid)": its column popups sort and filter the grid, and its cells and selection order.</summary>
[Collection(GlobalStateCollection.Name)]
public sealed class InventorySampleTests : IDisposable
{
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private readonly ManualGestureClock _clock = new();
    private readonly InventoryModel _model;
    private readonly SkUiGrid _root;
    private readonly SkUiDataGrid _grid;
    private readonly SkUiTestSurface _surface;
    private double _time;
    private int _pointer;

    public InventorySampleTests()
    {
        var page = new InventorySample();
        _model = (InventoryModel)page.BindingContext;
        _root = (SkUiGrid)SkUiTestHelpers.DetachSampleContent(page);
        _grid = _root.Children.OfType<SkUiDataGrid>().Single();
        _surface = new SkUiTestSurface(_root, 1500, 700); // all columns in view
        Settle();
    }

    public void Dispose() { _surface.Dispose(); _clock.Dispose(); _dispatcher.Dispose(); _font.Dispose(); }

    private IEnumerable<Product> Rows => Enumerable.Range(0, _grid.RowCount).Select(index => (Product)_grid.GetRowItem(index)!);

    private FilterColumn Column(string header) => _grid.Columns.OfType<FilterColumn>().Single(column => column.Header == header);

    private void Settle()
    {
        for (var frame = 0; frame < 60; frame++)
            _surface.Frame(_time += 16);
    }

    private Point HeaderOf(string header)
    {
        var column = _grid.Columns.Single(column => column.Header == header);
        return new Point(_grid.GetCellBounds(0, column)!.Value.X + 30, _grid.HeaderGroupHeight + _grid.HeaderHeight / 2);
    }

    private void Tap(Point point)
    {
        var id = ++_pointer;
        _grid.Touch(new(id, SkUiTouchAction.Pressed, point, TimeSpan.FromSeconds(id)));
        _grid.Touch(new(id, SkUiTouchAction.Released, point, TimeSpan.FromSeconds(id + 0.05)));
        Settle();
    }

    private void TapCell(int row, string header)
    {
        var cell = _grid.GetCellBounds(row, _grid.Columns.Single(column => column.Header == header))!.Value;
        Tap(new Point(cell.X + 40, cell.Center.Y));
    }

    /// <summary>Holds a header, which opens the popup of its column.</summary>
    private ColumnMenuModel Hold(string header)
    {
        var point = HeaderOf(header);
        var id = ++_pointer;
        _grid.Touch(new(id, SkUiTouchAction.Pressed, point, TimeSpan.FromSeconds(id)));
        _clock.Advance(SkUiGestureSettings.LongPressDuration);
        _grid.Touch(new(id, SkUiTouchAction.Released, point, TimeSpan.FromSeconds(id + 0.9)));
        Settle();
        var sheet = Assert.IsType<SkUiSheet>(_root.ModalPane);
        Assert.Equal(header, sheet.Title);
        return Assert.IsType<ColumnMenuModel>(Assert.IsType<ColumnMenu>(((SkUiScrollView)sheet.Content!).Content).BindingContext);
    }

    [Fact]
    public void ATapOnAHeaderSortsAndHoldingItDoesNot()
    {
        Tap(HeaderOf("Price"));
        Assert.Equal(SkUiDataGridSortDirection.Ascending, Column("Price").SortDirection);
        Assert.Equal("Sorted by Price, ascending", _model.Message); // the tap is heard after the sort
        Assert.Null(_root.ModalPane);

        var menu = Hold("Price");
        Assert.Equal(SkUiDataGridSortDirection.Ascending, Column("Price").SortDirection);
        Assert.Equal(SkUiDataGridSortDirection.Ascending, menu.Sort);
        Assert.True(menu.HasRange);
    }

    [Fact]
    public void AColumnsPopupSortsFiltersAndClearsBoth()
    {
        var menu = Hold("Status");
        Assert.Equal(["In stock", "Low", "Out of stock"], menu.Choices.Select(static choice => choice.Text));
        menu.SortIndex = (int)SkUiDataGridSortDirection.Descending;
        menu.CheckNoneCommand.Execute(null);
        Assert.False(menu.ApplyCommand.CanExecute(null)); // it would hide everything
        menu.Choices[1].IsChecked = true;
        Assert.Equal(_model.Products.Count, _grid.RowCount); // nothing before Apply
        menu.ApplyCommand.Execute(null);
        Settle();
        Assert.Null(_root.ModalPane);
        Assert.NotEmpty(Rows);
        Assert.All(Rows, static product => Assert.Equal(StockStatus.Low, product.Status));
        Assert.Equal(SkUiDataGridSortDirection.Descending, Column("Status").SortDirection);
        Assert.Equal($"{_grid.RowCount} of {_model.Products.Count} products", _model.CountText);

        menu = Hold("Status");
        Assert.Equal([false, true, false], menu.Choices.Select(static choice => choice.IsChecked));
        menu.ClearCommand.Execute(null);
        Settle();
        Assert.Equal(_model.Products.Count, _grid.RowCount);
        Assert.Equal(SkUiDataGridSortDirection.None, Column("Status").SortDirection);
    }

    [Fact]
    public void FiltersOfSeveralColumnsAddUpAndKeepTheSortOfAnother()
    {
        Tap(HeaderOf("Margin"));
        var names = Hold("Product");
        names.SearchText = " tarp ";
        Assert.All(names.Choices, static choice => Assert.EndsWith("Tarp", choice.Text));
        names.ApplyCommand.Execute(null); // only what the search found
        Settle();
        var prices = Hold("Price");
        (prices.From, prices.To) = (150, 50); // either way round
        prices.ApplyCommand.Execute(null);
        Settle();
        Assert.NotEmpty(Rows);
        Assert.All(Rows, static product => Assert.EndsWith("Tarp", product.Name));
        Assert.All(Rows, static product => Assert.InRange(product.Price, 50, 150));
        Assert.Equal(_model.Products.Count(static product => product.Name.EndsWith("Tarp") && product.Price is >= 50 and <= 150), _grid.RowCount);
        Assert.Equal(SkUiDataGridSortDirection.Ascending, Column("Margin").SortDirection);
        Assert.Equal(Rows.OrderBy(static product => product.Margin).Select(static product => product.Margin), Rows.Select(static product => product.Margin));
    }

    [Fact]
    public void AFilteredColumnsHeaderShowsTheFunnel()
    {
        var icon = Icon("Units");
        Assert.False(icon.IsVisible);
        ((RangeFilter)_model.UnitsFilter).Set(1, 5);
        Settle();
        Assert.True(icon.IsVisible);
        Assert.False(Icon("Price").IsVisible);
        _model.ClearFiltersCommand.Execute(null);
        Settle();
        Assert.False(icon.IsVisible);

        SkUiPath Icon(string header) => Descendants(_grid).OfType<SkUiGrid>().Single(grid => ReferenceEquals(grid.BindingContext, Column(header)))
            .Children.OfType<SkUiPath>().Last();
    }

    private static IEnumerable<IVisualTreeElement> Descendants(IVisualTreeElement element) =>
        element.GetVisualChildren().SelectMany(static child => Descendants(child).Prepend(child));

    [Fact]
    public void TheEmptyViewClearsTheFilters()
    {
        ((RangeFilter)_model.PriceFilter).Set(100_000, null);
        Settle();
        Assert.Equal(0, _grid.RowCount);
        var button = ((SkUiVerticalStackLayout)_grid.EmptyView!).Children.OfType<SkUiButton>().Single();
        Assert.Same(_model.ClearFiltersCommand, button.Command); // the grid's binding context reaches it
        button.Command!.Execute(null);
        Assert.Equal(_model.Products.Count, _grid.RowCount);
        Assert.False(_model.HasFilters);
    }

    [Fact]
    public void AGroupOfColumnsHidesAndShowsAsOne()
    {
        Assert.Equal(["Details", "Stock", "Prices", "Order"], _grid.Columns.Skip(1).Select(static column => column.HeaderGroup).Distinct());
        _model.ShowsPrices = false;
        Assert.All(_grid.Columns, static column => Assert.Equal(column.HeaderGroup != "Prices", column.IsVisible));
        _model.ShowsPrices = true;
        Assert.All(_grid.Columns, static column => Assert.True(column.IsVisible));
    }

    [Fact]
    public void TheButtonInACellOrdersOneWhileThereIsStock()
    {
        ((ValueFilter)_model.StatusFilter).Set(["Low"]);
        _grid.SetSortDescriptions(new SkUiDataGridSortDescription(Column("Units")));
        Settle();
        var product = (Product)_grid.GetRowItem(0)!;
        var stock = product.InStock;
        Assert.InRange(stock, 1, 20);
        for (var count = 0; count < stock; count++)
            TapCell(0, "Add");
        Assert.Same(product, _grid.GetRowItem(0)); // the row stays where it is
        Assert.Equal((0, stock), (product.InStock, product.Ordered));
        Assert.Equal(StockStatus.Out, product.Status);

        TapCell(0, "Add"); // the button is off
        Assert.Equal((0, stock), (product.InStock, product.Ordered));
        Assert.Single(_model.Products, static other => other.Ordered > 0);
    }

    [Fact]
    public void TheCountFollowsTheRowsThatASortDrops()
    {
        ((ValueFilter)_model.StatusFilter).Set(["Low"]);
        Settle();
        var count = _grid.RowCount;
        var product = Rows.First();
        while (product.CanOrder)
            _model.OrderCommand.Execute(product);
        Assert.Equal((count, $"{count} of {_model.Products.Count} products"), (_grid.RowCount, _model.CountText)); // still shown

        Tap(HeaderOf("Price"));
        Assert.Equal((count - 1, $"{count - 1} of {_model.Products.Count} products"), (_grid.RowCount, _model.CountText));
    }

    [Fact]
    public void TappedRowsAreSelectedAndOrderedTogether()
    {
        Assert.False(_model.HasSelection);
        var (inStock, outOfStock) = (Rows.TakeWhile(static product => product.CanOrder).First(), Rows.First(static product => !product.CanOrder));
        TapCell(_grid.GetRowIndex(inStock), "Supplier");
        Assert.Equal([inStock], _model.Selected);
        Assert.Equal($"Tapped Supplier of {inStock.Name}", _model.Message);
        TapCell(_grid.GetRowIndex(outOfStock), "Supplier");
        Assert.Equal([inStock, outOfStock], _model.Selected);

        _model.OrderSelectedCommand.Execute(null);
        Assert.Equal((1, 0), (inStock.Ordered, outOfStock.Ordered));
        Assert.Equal($"Ordered 1 {inStock.Name}, {inStock.InStock} left; 1 out of stock", _model.Message);

        _model.ClearSelectionCommand.Execute(null);
        Assert.Empty(_grid.SelectedItems!);
        _model.Selected.Add(outOfStock);
        Assert.False(_model.OrderSelectedCommand.CanExecute(null)); // nothing of it is there
    }
}
