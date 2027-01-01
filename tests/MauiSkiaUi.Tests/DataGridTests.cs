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
            var header = Assert.IsType<SkUiCoreLabel>(Cell(grid.Header, column));
            Assert.Equal(layout.Columns[column].Header, header.Text);
            for (var index = Math.Max(0, grid.Rows.FirstVisibleIndex); index <= grid.Rows.LastVisibleIndex; index++)
            {
                var cell = Assert.IsType<SkUiCoreLabel>(Cell(Row(grid, index)!, column));
                Assert.Equal(layout.Columns[column].GetText(orders[index]), cell.Text);
                Assert.True(cell.IsVisible);
                Assert.Equal(header.Frame.X, cell.Frame.X);
                Assert.Equal(layout.WidthOf(column), cell.Frame.Width);
                Assert.Equal(grid.RowHeight, cell.Frame.Height);
            }
        }
    }

    private static double MaximumOffset(SkUiDataGrid grid) => grid.Scroller.ContentSize.Width - grid.Scroller.ViewportSize.Width;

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
    [InlineData(0)]
    [InlineData(2)]
    public void EveryCellShowsItsItemWhileScrollingBothWays(int frozen)
    {
        var grid = Create(columns: 15, frozen: frozen);
        for (var column = 0; column < 15; column++)
            grid.Columns[column].Width = 40 + column * 23 % 170;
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
            Assert.Equal(grid.Columns.Where(static column => column.IsVisible).Sum(static column => column.Width), grid.ColumnLayout.TotalWidth);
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
            column.SetHeader("000").SetValue(static _ => "000"); // the header is bold in the bundled font's one weight: a pixel wider at most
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
        Assert.InRange(header.Left - rows.Left, -2, 2);
        Assert.InRange(header.Right - rows.Right, -2, 2);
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
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGridColumn().SetHorizontalTextAlignment((TextAlignment)9));
    }
}
