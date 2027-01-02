using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using MauiSkiaUi.Core;
using MauiSkiaUi.DataGrid;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

public sealed class DataGridTests : IDisposable
{
    private const int Width = 400, Height = 444, ColumnWidth = 100;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private sealed class Order(int number) : INotifyPropertyChanged
    {
        public int Number { get; } = number;
        public double Total { get; set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Total))); } } = number * 1.5;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static List<Order> Orders(int count) => [.. Enumerable.Range(0, count).Select(static index => new Order(index))];

    private static SkUiDataGrid Create(int columns = 30, int frozen = 2, int rows = 1000)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, Background = Colors.White, ItemsSource = Orders(rows) };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(ColumnWidth).SetValue(item => $"{((Order)item).Number}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10); // a slow machine makes as many rows ahead as a fast one
        grid.Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Never;
        grid.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        return grid;
    }

    private static SkUiTestSurface Show(SkUiDataGrid grid)
    {
        var surface = new SkUiTestSurface(grid, Width, Height);
        surface.Frame();
        return surface;
    }

    private static SkUiDataGridRow? Row(SkUiDataGrid grid, int index) => grid.Rows.GetRealizedView(index) is { } view ? SkUiDataGridRows.RowOf(view) : null;

    private static SkUiCoreLabel? Cell(SkUiDataGridRowBase row, int column) => row.FrozenCells.CellOf(column) ?? row.ScrollingCells.CellOf(column);

    /// <summary>Every cell on screen is there, with its text and in its place; offsets are from the leading side.</summary>
    private static void AssertShows(SkUiDataGrid grid, double offset, IReadOnlyList<Order> orders)
    {
        var layout = grid.ColumnLayout;
        for (var column = 0; column < layout.Columns.Length; column++)
        {
            var isFrozen = column < layout.FrozenCount;
            var left = layout.StartOf(column) - (isFrozen ? 0 : offset);
            if (left >= Width || (!isFrozen && left + layout.WidthOf(column) <= layout.FrozenWidth))
                continue;
            var header = Assert.IsAssignableFrom<SkUiCoreLabel>(Cell(grid.Header, column));
            Assert.Equal(layout.Columns[column].Header, header.Text);
            for (var index = Math.Max(0, grid.Rows.FirstVisibleIndex); index <= grid.Rows.LastVisibleIndex; index++)
            {
                var cell = Assert.IsAssignableFrom<SkUiCoreLabel>(Cell(Row(grid, index)!, column));
                Assert.Equal(layout.Columns[column].GetText(orders[index]), cell.Text);
                Assert.True(cell.IsVisible);
                Assert.Equal(header.Frame.X, cell.Frame.X);
                Assert.Equal(layout.WidthOf(column) - layout.LineOf(column), cell.Frame.Width, 0.001);
                Assert.Equal(grid.RowHeight - 1, cell.Frame.Height); // a line below it
            }
        }
    }

    private static double MaximumOffset(SkUiDataGrid grid) => Math.Max(0, grid.Scroller.ContentSize.Width - grid.Scroller.ViewportSize.Width);

    [Fact]
    public void OnlyColumnsNearTheViewportHaveCells()
    {
        var grid = Create(columns: 200);
        using var surface = Show(grid);
        Assert.Equal(20_000, grid.Scroller.ContentSize.Width);
        foreach (var offset in new double[] { 0, 5_000, 10_050, 19_600, 300 })
        {
            grid.Scroller.ScrollTo(offset, 0);
            surface.Frame();
            AssertShows(grid, offset, (IReadOnlyList<Order>)grid.ItemsSource!);
            // 2 to 3 columns beside the frozen ones, 2 more on each side and their edges.
            Assert.All(grid.Rows.BoundRows, row => Assert.InRange(row.ScrollingCells.Count, 2, 8));
            Assert.InRange(grid.Header.ScrollingCells.Count, 2, 8);
            Assert.All(grid.Rows.BoundRows, row => Assert.InRange(row.ScrollingCells.Children.Count, 2, 9)); // labels go from column to column
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(2, true)]
    public void EveryCellShowsItsItemWhileScrollingBothWays(int frozen, bool auto)
    {
        var grid = Create(columns: 15, frozen: frozen);
        for (var column = 0; column < 15; column++)
            grid.Columns[column].Width = auto && column % 3 != 0 ? GridLength.Auto : 40d + column * 23 % 170;
        using var surface = Show(grid);
        var random = new Random(7);
        double x = 0, y = 0;
        for (var step = 0; step < 200; step++)
        {
            // Small steps and, now and then, a jump.
            var far = step % 20 == 19;
            x = Math.Clamp(x + random.Next(-60, 90) * (far ? 10 : 1), 0, MaximumOffset(grid));
            y = Math.Clamp(y + random.Next(-100, 200) * (far ? 50 : 1), 0, 40_000);
            grid.Scroller.ScrollTo(x, y);
            surface.Frame();
            x = auto ? grid.Scroller.ScrollX : x; // a column that grew before the viewport moved the offset along
            AssertShows(grid, x, (IReadOnlyList<Order>)grid.ItemsSource!);
        }
    }

    private static byte[] Pixels(SKBitmap bitmap, int left, int width)
    {
        using var part = new SKBitmap(width, bitmap.Height, bitmap.ColorType, bitmap.AlphaType);
        using (var canvas = new SKCanvas(part))
            canvas.DrawBitmap(bitmap, -left, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        return part.GetPixelSpan().ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrozenColumnsStayAndHideWhatScrollsUnderThem(bool rightToLeft)
    {
        const int frozen = 2 * ColumnWidth, offset = 130;
        var grid = Create();
        grid.Background = null; // nothing of its own to cover the scrolling cells with
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        using var before = surface.Frame().Copy();
        grid.Scroller.ScrollTo(rightToLeft ? MaximumOffset(grid) - offset : offset, 0);
        var after = surface.Frame();
        // Header and rows alike: the frozen columns as they were, everything else moved by the offset.
        int Left(int start, int width) => rightToLeft ? Width - start - width : start;
        Assert.Contains(Pixels(before, Left(0, frozen), frozen), static value => value != 0);
        Assert.Equal(Pixels(before, Left(0, frozen), frozen), Pixels(after, Left(0, frozen), frozen));
        const int rest = Width - frozen - offset;
        Assert.Contains(Pixels(after, Left(frozen, rest), rest), static value => value != 0);
        Assert.Equal(Pixels(before, Left(frozen + offset, rest), rest), Pixels(after, Left(frozen, rest), rest));
    }

    [Fact]
    public void RightToLeftStartsAtTheFirstColumnAndScrollsToTheLast()
    {
        var grid = Create(columns: 20);
        grid.FlowDirection = FlowDirection.RightToLeft;
        using var surface = Show(grid);
        var maximum = MaximumOffset(grid);
        Assert.Equal(maximum, grid.Scroller.ScrollX);
        foreach (var offset in new[] { 0, 350, maximum, 120 })
        {
            grid.Scroller.ScrollTo(maximum - offset, 0);
            surface.Frame();
            AssertShows(grid, offset, (IReadOnlyList<Order>)grid.ItemsSource!);
        }
    }

    [Fact]
    public void ScrollingSidewaysRecordsOnlyColumnsThatComeNear()
    {
        var grid = Create();
        using var surface = Show(grid);
        var recorded = surface.RecordedPictures;
        grid.Scroller.ScrollTo(40, 0); // no column's edge passes the margin
        surface.Frame();
        Assert.Equal(recorded, surface.RecordedPictures);

        // One column goes, another comes: one cell in the header and in each row.
        grid.Scroller.ScrollTo(210, 0);
        surface.Frame();
        recorded = surface.RecordedPictures;
        grid.Scroller.ScrollTo(310, 0);
        surface.Frame();
        Assert.InRange(surface.RecordedPictures - recorded, 1, grid.Rows.BoundRows.Count + 1);
    }

    [Fact]
    public void AChangedItemRecordsItsCell()
    {
        var grid = Create();
        grid.Columns[1].SetValue(item => ((Order)item).Total).SetFormat("N1");
        using var surface = Show(grid);
        var order = ((List<Order>)grid.ItemsSource!)[3];
        var recorded = surface.RecordedPictures;
        order.Total = 1234.5;
        surface.Frame();
        Assert.Equal(1234.5.ToString("N1", CultureInfo.CurrentCulture), Cell(Row(grid, 3)!, 1)!.Text);
        Assert.Equal(recorded + 1, surface.RecordedPictures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewColumnAndAChangedItemAreLaidOutWithoutTheRestOfThePage(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var orders = (List<Order>)grid.ItemsSource!;
        grid.Columns[1].SetValue(item => ((Order)item).Total).SetFormat("N1");
        using var surface = Show(grid);
        var maximum = MaximumOffset(grid);
        for (var offset = 0; offset < 400; offset += 30)
        {
            grid.Scroller.ScrollTo(rightToLeft ? maximum - offset : offset, 0); // makes the labels that go from column to column
            surface.Frame();
        }
        foreach (var offset in new double[] { 510, 610, 1_800, 250 })
        {
            grid.Scroller.ScrollTo(rightToLeft ? maximum - offset : offset, 0);
            Assert.False(grid.RelayoutPending);
            AssertShows(grid, offset, orders); // before the next frame
            surface.Frame();
            AssertShows(grid, offset, orders);
        }
        orders[3].Total = 1234.5;
        Assert.False(grid.RelayoutPending);
        surface.Frame();
        AssertShows(grid, 250, orders);

        // Other widths are laid out with the page again.
        grid.Columns[1].Width = 180;
        surface.Frame();
        AssertShows(grid, 250, orders);
        orders[3].Total = 12345678.5;
        Assert.False(grid.RelayoutPending);
        surface.Frame();
        AssertShows(grid, 250, orders);
    }

    [Fact]
    public void ACellThatFailsToReadItsItemLeavesTheRowFollowingItsCells()
    {
        var fails = false;
        var grid = Create();
        grid.Columns[1].SetValue(item => fails ? throw new InvalidOperationException("No value") : ((Order)item).Total);
        using var surface = Show(grid);
        var order = ((List<Order>)grid.ItemsSource!)[3];
        fails = true;
        Assert.Throws<InvalidOperationException>(() => order.Total = 7);
        fails = false;
        Cell(Row(grid, 3)!, 1)!.SetPadding(new Thickness(30, 0)); // from outside: laid out with the page
        Assert.True(grid.RelayoutPending);
    }

    [Theory]
    [InlineData(1_500, 1_250)]
    [InlineData(1_250, 1_500)]
    public void AColumnThatFailsToReadAnItemComesInLater(double from, double to)
    {
        var fails = false;
        var grid = Create();
        foreach (var column in grid.Columns)
        {
            var value = column.Value!;
            column.SetValue(item => fails ? throw new InvalidOperationException("No value") : value(item));
        }
        using var surface = Show(grid);
        void Scroll(double offset)
        {
            grid.Scroller.ScrollTo(offset, 0);
            surface.Frame();
        }
        Scroll(to);
        Scroll(from);
        fails = true;
        Assert.Throws<InvalidOperationException>(() => Scroll(to));
        fails = false;
        Scroll(from);
        Scroll(to);
        AssertShows(grid, to, (IReadOnlyList<Order>)grid.ItemsSource!);
        for (var index = 0; index <= grid.Rows.LastVisibleIndex; index++)
        {
            var cells = Row(grid, index)!.ScrollingCells;
            Assert.Equal(cells.Count, cells.Children.Count(static cell => cell.IsVisible)); // none was left behind
        }
    }

    [Fact]
    public void ColumnsChangeAtRunTime()
    {
        var grid = Create();
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(900, 1_000);
        surface.Frame();
        var orders = (IReadOnlyList<Order>)grid.ItemsSource!;
        void Check()
        {
            surface.Frame();
            Assert.Equal(1_000, grid.Scroller.ScrollY);
            Assert.Equal(grid.Columns.Where(static column => column.IsVisible), grid.ColumnLayout.Columns);
            Assert.Equal(grid.Columns.Where(static column => column.IsVisible).Sum(static column => column.Width.Value), grid.ColumnLayout.TotalWidth);
            Assert.Equal(grid.FrozenColumnCount, grid.ColumnLayout.FrozenCount);
            Assert.Equal(grid.ColumnLayout.TotalWidth, grid.Scroller.ContentSize.Width);
            AssertShows(grid, grid.Scroller.ScrollX, orders);
        }

        grid.Columns.Insert(0, new SkUiDataGridColumn { Header = "New", Width = 60, Value = static item => -((Order)item).Number });
        Check();
        Assert.Equal(900, grid.Scroller.ScrollX);
        grid.Columns[12].Width = 250;
        Check();
        grid.Columns[11].IsVisible = false;
        Check();
        grid.Columns[10].Header = "Renamed";
        grid.Columns[10].Value = static _ => "same";
        Check();
        grid.FrozenColumnCount = 1;
        Check();
        ((ObservableCollection<SkUiDataGridColumn>)grid.Columns).Move(13, 2);
        Check();
        while (grid.Columns.Count > 6)
            grid.Columns.RemoveAt(6);
        Check();
        Assert.Equal(MaximumOffset(grid), grid.Scroller.ScrollX); // back in from beyond the new end
        grid.Columns.Clear();
        surface.Frame();
        Assert.All(grid.Rows.BoundRows, static row => Assert.Equal(0, row.ScrollingCells.Count + row.FrozenCells.Count));
    }

    [Fact]
    public void RowsFollowTheCollection()
    {
        var orders = new ObservableCollection<Order>(Orders(100));
        var grid = Create(columns: 5);
        grid.ItemsSource = orders;
        using var surface = Show(grid);
        void Check()
        {
            surface.Frame();
            Assert.Equal(orders.Count, grid.Rows.ItemCount);
            Assert.Equal(orders.Count * grid.RowHeight, grid.Scroller.ContentSize.Height);
            AssertShows(grid, grid.Scroller.ScrollX, orders);
        }

        orders.Insert(2, new Order(500));
        Check();
        orders.RemoveAt(0);
        Check();
        orders[1] = new Order(600);
        Check();
        orders.Move(1, 4);
        Check();
        orders.Clear();
        Check();
        orders.Add(new Order(700));
        Check();
        // A sequence that is no list is copied.
        grid.ItemsSource = orders.Select(static order => new Order(order.Number + 1));
        surface.Frame();
        Assert.Equal("701:0", Cell(Row(grid, 0)!, 0)!.Text);
        grid.ItemsSource = null;
        surface.Frame();
        Assert.Equal(0, grid.Rows.ItemCount);
    }

    [Fact]
    public void BindingsReadTheItemAndFollowTheGridsContext()
    {
        var orders = Orders(50);
        var column = new SkUiDataGridColumn { Binding = new Binding(nameof(Order.Total)), Format = "N2" };
        column.SetBinding(SkUiDataGridColumn.HeaderProperty, new Binding("Title"));
        var grid = new SkUiDataGrid { ItemsSource = orders }.AddColumn(column);
        grid.BindingContext = new { Title = "Total" };
        using var surface = Show(grid);
        Assert.Equal("Total", Cell(grid.Header, 0)!.Text);
        Assert.Equal(4.5.ToString("N2", CultureInfo.CurrentCulture), Cell(Row(grid, 3)!, 0)!.Text);
        orders[3].Total = 8;
        surface.Frame();
        Assert.Equal(8d.ToString("N2", CultureInfo.CurrentCulture), Cell(Row(grid, 3)!, 0)!.Text);
        column.Binding = new Binding(nameof(Order.Number));
        surface.Frame();
        Assert.Equal(3d.ToString("N2", CultureInfo.CurrentCulture), Cell(Row(grid, 3)!, 0)!.Text);
    }

    private sealed record Customer(string? Name);

    private sealed record Sale(Customer? Customer);

    [Fact]
    public void OneBindingServesSeveralColumnsAndGrids()
    {
        var binding = new Binding("Customer.Name"); // as one in app resources
        SkUiDataGrid CreateGrid()
        {
            var grid = Create(columns: 0, frozen: 0, rows: 0);
            grid.AddColumn(new SkUiDataGridColumn().SetBinding(binding)).AddColumn(new SkUiDataGridColumn().SetBinding(binding));
            return grid.SetItemsSource(new[] { new Sale(new Customer("Ann")), new Sale(null), new Sale(new Customer("Bo")), new Sale(new Customer(null)) });
        }

        var (first, second) = (CreateGrid(), CreateGrid());
        using var surface = Show(first);
        using var other = Show(second);
        foreach (var grid in new[] { first, second })
            for (var column = 0; column < 2; column++)
                Assert.Equal(["Ann", "", "Bo", ""], Enumerable.Range(0, 4).Select(row => Cell(Row(grid, row)!, column)!.Text)); // nothing stays from the item before
    }

    [Fact]
    public void AnItemChangedOnAnotherThreadIsShownByTheUiThread()
    {
        using var _ = SkUiTestHelpers.UseUiThreadDispatcher();
        var grid = Create(columns: 3);
        grid.Columns[2].SetValue(static item => ((Order)item).Total);
        using var surface = Show(grid);
        var cell = Cell(Row(grid, 1)!, 2)!;
        var order = ((List<Order>)grid.ItemsSource!)[1];
        var before = cell.Text;
        var thread = new Thread(() => order.Total = 99);
        thread.Start();
        thread.Join();
        Assert.Equal(before, cell.Text);
        TestDispatcherProvider.RunDispatched();
        Assert.Equal("99", cell.Text);
    }

    [Fact]
    public void ResizingTheGridGivesCellsToTheColumnsItUncovers()
    {
        var grid = Create();
        using (Show(grid)) { }
        using var surface = new SkUiTestSurface(grid, 900, Height);
        surface.Frame();
        for (var column = 0; column < 9; column++)
            Assert.NotNull(Cell(Row(grid, 0)!, column));
    }

    [Theory]
    [InlineData(false, 540)]
    [InlineData(true, 540)]
    [InlineData(true, 330)]
    public void AResizedGridLooksAsOneMadeAtThatSize(bool rightToLeft, int width)
    {
        const int offset = 130;
        SkUiDataGrid CreateGrid()
        {
            var grid = Create(columns: 12);
            grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            return grid;
        }

        byte[] ShowAt(SkUiDataGrid grid)
        {
            ((IView)grid).Measure(width, Height);
            ((IView)grid).Arrange(new Rect(0, 0, width, Height));
            using var surface = new SkUiTestSurface(grid, width, Height);
            surface.Frame();
            grid.Scroller.ScrollTo(rightToLeft ? MaximumOffset(grid) - offset : offset, 0);
            return surface.Frame().GetPixelSpan().ToArray();
        }

        var resized = CreateGrid();
        using (Show(resized)) { }
        Assert.Equal(ShowAt(CreateGrid()), ShowAt(resized));
    }

    // The bundled font has one width for every character, so a text's width is its length's.
    private static double TextWidth(string text, FontAttributes attributes = FontAttributes.None) => Math.Ceiling(
        new SkUiCoreLabel().SetText(text).SetFontSize(SkUiDataGridStyle.Default.FontSize).SetFontAttributes(attributes).SetPadding(new Thickness(12, 0)).Measure(double.PositiveInfinity, double.PositiveInfinity).Width);

    private static SkUiDataGridColumn Column(GridLength width, double minimum = 20, double maximum = double.PositiveInfinity) =>
        new SkUiDataGridColumn().SetHeader("H").SetWidth(width).SetMinimumWidth(minimum).SetMaximumWidth(maximum).SetValue(static item => ((Order)item).Number);

    private static double[] Widths(SkUiDataGrid grid) => [.. grid.Columns.Select(static column => Math.Round(column.ActualWidth, 2))];

    private static SkUiDataGrid CreateSized(params SkUiDataGridColumn[] columns)
    {
        var grid = Create(columns: 0, frozen: 0, rows: 100);
        grid.SortMode = SkUiDataGridSortMode.None; // no room for arrows in the headers
        foreach (var column in columns)
            grid.AddColumn(column);
        return grid;
    }

    public static TheoryData<string, double[]> StarWidths() => new()
    {
        { "*", [400] },
        { "*,3*", [100, 300] },
        { "100,*,*", [100, 150, 150] },
        { "100,*,2*", [100, 100, 200] },
        { "*[250],*,*", [250, 75, 75] }, // one below its minimum: the others share what it leaves
        { "*[,50],*,*", [50, 175, 175] },
        { "*[300],*[,20],*", [300, 20, 80] },
        { "*[,100],*[,100]", [100, 100] }, // nobody takes the rest
        { "300,*[120],*[80]", [300, 120, 80] }, // wider than the grid
        { "500,*,*", [500, 20, 20] },
        { "*[250],*[,150],2*", [250, 50, 100] },
        { "10,*", [20, 380] },
        { "900[,80],*", [80, 320] },
        { "*[90,40],*", [90, 310] }, // the minimum wins
    };

    private static SkUiDataGridColumn Parse(string text)
    {
        var parts = text.TrimEnd(']').Split('[');
        var limits = (parts.Length > 1 ? parts[1] : "").Split(';');
        double Limit(int index, double none) => index < limits.Length && limits[index].Length > 0 ? double.Parse(limits[index], CultureInfo.InvariantCulture) : none;
        return Column((GridLength)System.ComponentModel.TypeDescriptor.GetConverter(typeof(GridLength)).ConvertFromInvariantString(parts[0])!, Limit(0, 20), Limit(1, double.PositiveInfinity));
    }

    [Theory]
    [MemberData(nameof(StarWidths))]
    public void StarColumnsShareWhatTheOthersLeave(string columns, double[] widths)
    {
        var specs = System.Text.RegularExpressions.Regex.Replace(columns, @"\[([^\]]*)\]", static match => match.Value.Replace(',', ';')).Split(',');
        var grid = CreateSized([.. specs.Select(Parse)]);
        using var surface = Show(grid);
        Assert.Equal(widths, Widths(grid));
        Assert.Equal(widths.Sum(), grid.Scroller.ContentSize.Width, 6);
        AssertShows(grid, 0, (IReadOnlyList<Order>)grid.ItemsSource!);
    }

    [Fact]
    public void SharesThatFillTheGridLeaveNothingToScrollBy()
    {
        foreach (var count in new[] { 3, 7, 11, 13 })
        {
            var grid = CreateSized([.. Enumerable.Range(1, count).Select(static weight => Column(new GridLength(weight * 0.7, GridUnitType.Star), 1))]);
            using var surface = Show(grid);
            Assert.Equal(0, MaximumOffset(grid)); // exact: a rounding error would scroll
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StarColumnsFollowTheGridsWidthAndAnAlwaysVisibleScrollBar(bool rightToLeft)
    {
        var grid = CreateSized(Column(100), Column(GridLength.Star), Column(GridLength.Star));
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using (Show(grid)) { }
        foreach (var width in new[] { 700, 301, 520 })
        {
            using var surface = ShowAt(grid, width);
            Assert.Equal([100, (width - 100) / 2d, (width - 100) / 2d], Widths(grid));
            AssertShows(grid, 0, (IReadOnlyList<Order>)grid.ItemsSource!);
        }
        grid.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Always;
        using var last = ShowAt(grid, 520);
        last.Frame();
        var viewport = grid.Scroller.ViewportSize.Width;
        Assert.InRange(viewport, 400, 519);
        Assert.Equal(viewport, grid.ColumnLayout.TotalWidth, 6);
        Assert.Equal(0, MaximumOffset(grid));
    }

    private static SkUiTestSurface ShowAt(SkUiDataGrid grid, int width)
    {
        ((IView)grid).Measure(width, Height);
        ((IView)grid).Arrange(new Rect(0, 0, width, Height));
        var surface = new SkUiTestSurface(grid, width, Height);
        surface.Frame();
        return surface;
    }

    [Fact]
    public void AnAutoColumnIsAsWideAsItsHeaderOrItsFirstCells()
    {
        var grid = CreateSized(
            Column(GridLength.Auto).SetHeader("A long header").SetValue(static _ => "x"),
            Column(GridLength.Auto).SetValue(static item => ((Order)item).Number == 4 ? "the widest cell" : "x"),
            Column(GridLength.Auto, minimum: 200), Column(GridLength.Auto, maximum: 60).SetValue(static _ => "cut off at its maximum"),
            Column(600), Column(GridLength.Auto).SetValue(static item => ((Order)item).Number == 7 ? "far beyond the viewport" : "x"));
        using var surface = Show(grid);
        double[] widths = [TextWidth("A long header", FontAttributes.Bold), TextWidth("the widest cell"), 200, 60, 600, TextWidth("far beyond the viewport")];
        Assert.Equal(widths, Widths(grid));
        Assert.Null(Cell(Row(grid, 0)!, 5)); // measured without cells
        AssertShows(grid, 0, (IReadOnlyList<Order>)grid.ItemsSource!);
    }

    [Fact]
    public void AnAutoColumnGrowsWithAWiderTextAndNeverShrinksByItself()
    {
        var grid = CreateSized(Column(GridLength.Auto).SetValue(static item => new string('x', ((Order)item).Number == 60 ? 20 : 3)), Column(GridLength.Star));
        using var surface = Show(grid);
        var narrow = TextWidth("xxx");
        Assert.Equal([narrow, 400 - narrow], Widths(grid));
        grid.Scroller.ScrollTo(0, 60 * grid.RowHeight);
        surface.Frame();
        var wide = TextWidth(new string('x', 20));
        Assert.Equal([wide, 400 - wide], Widths(grid));
        AssertShows(grid, 0, (IReadOnlyList<Order>)grid.ItemsSource!);
        grid.Scroller.ScrollTo(0, 0);
        surface.Frame();
        Assert.Equal([wide, 400 - wide], Widths(grid));

        // Other items, another value: measured again.
        grid.ItemsSource = Orders(10);
        surface.Frame();
        Assert.Equal([narrow, 400 - narrow], Widths(grid));
        grid.Columns[0].Value = static _ => "xxxxxx";
        surface.Frame();
        Assert.Equal(TextWidth("xxxxxx"), grid.Columns[0].ActualWidth);
    }

    [Fact]
    public void AnAutoColumnGrowsWithAChangedItemAndWhenItemsCome()
    {
        var orders = new ObservableCollection<Order>();
        var grid = CreateSized(Column(GridLength.Auto).SetValue(static item => ((Order)item).Total), Column(900), Column(GridLength.Auto).SetValue(static _ => "out of view"));
        grid.ItemsSource = orders;
        using var surface = Show(grid);
        Assert.Equal(TextWidth("H", FontAttributes.Bold), grid.Columns[0].ActualWidth);
        orders.Add(new Order(1000));
        surface.Frame();
        Assert.Equal([TextWidth("1500"), 900, TextWidth("out of view")], Widths(grid));
        orders[0].Total = 123456789;
        surface.Frame();
        Assert.Equal(TextWidth("123456789"), grid.Columns[0].ActualWidth);
    }

    [Fact]
    public void NoColumnGrowsWhileTheGridScrolls()
    {
        var grid = CreateSized(Column(GridLength.Auto).SetValue(static item => new string('x', ((Order)item).Number > 20 ? 20 : 3)), Column(100));
        using var surface = Show(grid);
        var narrow = TextWidth("xxx");
        var at = new Point(50, 400);
        grid.Touch(new(97_002, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
        for (var step = 1; step <= 40; step++)
        {
            at.Y -= 20;
            grid.Touch(new(97_002, SkUiTouchAction.Moved, at, TimeSpan.FromMilliseconds(step * 100)));
            surface.Frame(step * 100);
        }
        Assert.True(grid.Scroller.IsScrolling);
        Assert.True(grid.Rows.LastVisibleIndex > 20);
        Assert.Equal(narrow, grid.Columns[0].ActualWidth);
        grid.Touch(new(97_002, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(6000)));
        for (var frame = 0; frame < 5; frame++)
            surface.Frame(6000 + frame * 16);
        Assert.False(grid.Scroller.IsScrolling);
        Assert.Equal(TextWidth(new string('x', 20)), grid.Columns[0].ActualWidth);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AColumnThatGrowsBeforeTheViewportMovesNothingInIt(bool rightToLeft)
    {
        var columns = Enumerable.Range(0, 12).Select(_ => Column(100)).ToArray();
        var text = "xx";
        columns[2] = Column(GridLength.Auto).SetValue(_ => text); // beside the viewport: it has cells
        var grid = CreateSized(columns);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        double Offset() => rightToLeft ? MaximumOffset(grid) - grid.Scroller.ScrollX : grid.Scroller.ScrollX;
        var start = grid.ColumnLayout.StartOf(4) + 30;
        grid.Scroller.ScrollTo(rightToLeft ? MaximumOffset(grid) - start : start, 0);
        surface.Frame();
        Assert.NotNull(Cell(Row(grid, 0)!, 2));
        text = "a much wider text";
        ((List<Order>)grid.ItemsSource!)[0].Total = 1;
        surface.Frame();
        Assert.Equal(TextWidth(text), columns[2].ActualWidth);
        Assert.Equal(grid.ColumnLayout.StartOf(4) + 30, Offset(), 3);
    }

    [Fact]
    public void RightToLeftTheOffsetStaysWhenColumnsChange()
    {
        var grid = Create(columns: 12, frozen: 1);
        grid.FlowDirection = FlowDirection.RightToLeft;
        using var surface = Show(grid);
        void Check(double offset)
        {
            surface.Frame();
            Assert.Equal(offset, MaximumOffset(grid) - grid.Scroller.ScrollX, 3);
            AssertShows(grid, offset, (IReadOnlyList<Order>)grid.ItemsSource!);
        }

        grid.Columns[5].Width = 300;
        Check(0);
        grid.Scroller.ScrollTo(MaximumOffset(grid) - 250, 0);
        grid.Columns[8].Width = 40;
        Check(250);
        grid.Columns.RemoveAt(10);
        Check(250);
    }

    [Fact]
    public void WithoutABoundStarColumnsAreAsWideAsTheirContent()
    {
        var grid = CreateSized(Column(100), Column(GridLength.Star).SetValue(static _ => "some text"));
        var page = new SkUiHorizontalStackLayout { Children = { grid } };
        using var surface = new SkUiTestSurface(page, Width, Height);
        for (var frame = 0; frame < 3; frame++)
            surface.Frame();
        Assert.Equal([100, TextWidth("some text")], Widths(grid));
        Assert.Equal(100 + TextWidth("some text"), grid.Frame.Width, 3);
        var passes = surface.RecordedPictures;
        Assert.False(page.RelayoutPending); // it settles
        surface.Frame();
        Assert.Equal(passes, surface.RecordedPictures);
    }

    [Fact]
    public void AnEmptyGridScrollsByItsColumnsWidths()
    {
        var grid = Create(columns: 3, frozen: 0, rows: 0);
        using var surface = Show(grid);
        Assert.Equal(0, MaximumOffset(grid));
        grid.Columns[1].Width = 700;
        surface.Frame();
        Assert.Equal(900, grid.Scroller.ContentSize.Width);
        grid.Columns[1].IsVisible = false;
        surface.Frame();
        Assert.Equal(0, grid.Columns[1].ActualWidth);
        Assert.Equal(0, MaximumOffset(grid));
    }

    /// <summary>The first and last columns of pixels with something drawn, between two heights.</summary>
    private static (int Left, int Right) Ink(SKBitmap bitmap, int top, int bottom)
    {
        var (left, right) = (bitmap.Width, -1);
        for (var x = 0; x < bitmap.Width; x++)
            for (var y = top; y < bottom; y++)
                if (bitmap.GetPixel(x, y) is { Alpha: > 128, Red: < 128 })
                    (left, right) = (Math.Min(left, x), x);
        return (left, right);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TheHeaderGoesAlongWhenTheRowsArePulledPastAnEnd(bool rightToLeft, bool pullsRight)
    {
        var grid = Create(columns: 8);
        foreach (var column in grid.Columns)
            column.SetHeader("000").SetValue(static _ => "000");
        grid.GridStyle = grid.GridStyle with { HeaderFontAttributes = FontAttributes.None }; // as the rows: how much wider bold is depends on the platform
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        grid.Scroller.Overscroll = SkUiOverscrollMode.Bounce;
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(pullsRight ? 0 : MaximumOffset(grid), 0);
        surface.Frame();
        var at = new Point(200, 200);
        var pull = pullsRight ? 15 : -15;
        grid.Touch(new(97_001, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
        for (var step = 1; step <= 8; step++)
        {
            at.X += pull;
            grid.Touch(new(97_001, SkUiTouchAction.Moved, at, TimeSpan.FromMilliseconds(step * 16)));
        }
        var pulled = surface.Frame(200);
        Assert.InRange(((ISkUiScrollHost)grid.Scroller).Scroller.OverscrollX * -Math.Sign(pull), 15, 200);
        var (header, rows) = (Ink(pulled, 0, 44), Ink(pulled, 44, Height));
        Assert.Equal(rows, header);
        grid.Touch(new(97_001, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(1000)));
    }

    [Fact]
    public void InvalidValuesAreRefused()
    {
        var grid = new SkUiDataGrid();
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetFrozenColumnCount(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetRowHeight(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetHeaderHeight(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetWidth(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetWidth(new GridLength(0, GridUnitType.Star)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetMinimumWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetMinimumWidth(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetMaximumWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetMaximumWidth(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetHorizontalTextAlignment((TextAlignment)9));
    }
}
