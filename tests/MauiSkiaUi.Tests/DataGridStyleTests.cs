using System.Collections.ObjectModel;
using System.ComponentModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.DataGrid;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>How a grid looks: lines, alternate rows, styles from the data, and cells and headers from templates.</summary>
public sealed class DataGridStyleTests : IDisposable
{
    private const int Width = 400, Height = 444, ColumnWidth = 100, RowHeight = 44;
    private static readonly SKColor Red = SKColors.Red, Lime = SKColors.Lime, Blue = SKColors.Blue, White = SKColors.White;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private sealed class Order(int number) : INotifyPropertyChanged
    {
        public int Number { get; } = number;
        public double Total { get; set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Total))); } } = number;
        public bool IsDone { get; set { field = value; Writes++; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDone))); } } = number % 3 == 0;
        public int Writes { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static ObservableCollection<Order> Orders(int count) => [.. Enumerable.Range(0, count).Select(static index => new Order(index))];

    /// <summary>A grid without texts, unless asked for: what is drawn is what the style draws.</summary>
    private static SkUiDataGrid Create(int columns, int frozen = 0, bool texts = false, ObservableCollection<Order>? orders = null)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, Background = Colors.White, ItemsSource = orders ?? Orders(200) };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetWidth(ColumnWidth).SetHeader(texts ? $"H{index}" : null).SetValue(item => texts ? $"{((Order)item).Number}:{index}" : null));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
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

    private static double MaximumOffset(SkUiDataGrid grid) => Math.Max(0, grid.Scroller.ContentSize.Width - grid.Scroller.ViewportSize.Width);

    private static void ScrollTo(SkUiDataGrid grid, double offset, double y) =>
        grid.Scroller.ScrollTo(grid.FlowDirection == FlowDirection.RightToLeft ? MaximumOffset(grid) - offset : offset, y);

    private static readonly SkUiDataGridStyle Lined = SkUiDataGridStyle.Default with
    {
        GridLines = SkUiDataGridLines.Both, GridLineColor = Colors.Red, FrozenLineColor = Colors.Blue, GridLineThickness = 2
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LinesAreBelowRowsAndAfterColumnsAtEveryOffset(bool rightToLeft)
    {
        var grid = Create(columns: 40, frozen: 1).SetGridStyle(Lined);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        foreach (var offset in new[] { 0, 30, 950, 1530, 3600, 430 })
        {
            ScrollTo(grid, offset, 0);
            var frame = surface.Frame();
            for (var x = 0; x < Width; x++)
            {
                var start = rightToLeft ? Width - 1 - x : x; // from the leading side
                var column = start < ColumnWidth ? start : start + offset;
                var isLine = column % ColumnWidth >= ColumnWidth - 2;
                var expected = !isLine ? White : start < ColumnWidth ? Blue : Red;
                Assert.Equal(expected, frame.GetPixel(x, 10));  // the header
                Assert.Equal(expected, frame.GetPixel(x, 100)); // a row
            }
            for (var y = 0; y < Height; y++)
                Assert.Equal(y % RowHeight >= RowHeight - 2 ? Red : White, frame.GetPixel(Width / 2 + 5 - offset % 10, y) is var pixel && pixel == Blue ? White : pixel);
        }
    }

    [Fact]
    public void WithoutLinesNothingIsDrawnAndTheCellsGetTheirRoom()
    {
        var grid = Create(columns: 4, frozen: 1).SetGridStyle(Lined with { GridLines = SkUiDataGridLines.None, FrozenLineColor = Colors.Transparent });
        using var surface = Show(grid);
        Assert.All(surface.Frame().Pixels, static pixel => Assert.Equal(White, pixel));
        Assert.Equal(RowHeight, SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(0)!).FrozenCells.CellOf(0)!.Frame.Height);

        // No frozen line where nothing is cut off: no column frozen, or all of them.
        foreach (var frozen in new[] { 0, 4 })
        {
            grid.SetFrozenColumnCount(frozen).SetGridStyle(Lined with { GridLines = SkUiDataGridLines.None });
            Assert.DoesNotContain(Blue, surface.Frame().Pixels);
        }
        grid.SetFrozenColumnCount(2);
        Assert.Equal(Blue, surface.Frame().GetPixel(2 * ColumnWidth - 1, 200));
    }

    /// <summary>The color of each row on screen, the same across the whole width of the grid.</summary>
    private static SKColor[] RowColors(SKBitmap frame)
    {
        var colors = new SKColor[Height / RowHeight - 1];
        for (var row = 0; row < colors.Length; row++)
        {
            colors[row] = frame.GetPixel(3, (row + 1) * RowHeight + 5);
            Assert.Equal(colors[row], frame.GetPixel(Width - 3, (row + 1) * RowHeight + 5)); // beyond the last column too
        }
        return colors;
    }

    [Fact]
    public void EverySecondRowKeepsItsColorWhenRowsComeGoAndMove()
    {
        var orders = Orders(30);
        var grid = Create(columns: 2, orders: orders).SetGridStyle(SkUiDataGridStyle.Default with { ShowsAlternateRows = true, AlternateRowColor = Colors.Lime });
        using var surface = Show(grid);

        void Check(int first = 0)
        {
            Assert.Equal(Enumerable.Range(first, Height / RowHeight - 1).Select(static index => index % 2 == 1 ? Lime : White), RowColors(surface.Frame()));
        }

        Check();
        orders.Insert(2, new Order(100));
        Check();
        orders.RemoveAt(0);
        Check();
        orders.Move(1, 4);
        Check();
        orders.Move(6, 1);
        Check();
        orders[3] = new Order(200);
        Check();
        grid.Scroller.ScrollTo(0, 7 * RowHeight);
        Check(7);
        orders.Insert(0, new Order(300)); // above the viewport
        surface.Frame();
        Check((int)Math.Round(grid.Scroller.ScrollY / RowHeight));
    }

    [Fact]
    public void AnIndexAfterAMoveIsTheLists()
    {
        for (var from = 0; from < 6; from++)
            for (var count = 1; from + count <= 6; count++)
                for (var to = 0; to + count <= 6; to++)
                {
                    List<int> items = [.. Enumerable.Range(0, 6)];
                    var moved = items.GetRange(from, count);
                    items.RemoveRange(from, count);
                    items.InsertRange(to, moved);
                    for (var index = 0; index < 6; index++)
                        Assert.Equal(items.IndexOf(index), SkUiDataGridItems.IndexAfterMove(index, from, count, to));
                }
    }

    [Fact]
    public void ACellsStyleGoesOverItsRowsAndThatOverTheGrids()
    {
        var late = new SkUiDataGridCellStyle { BackgroundColor = Colors.Red, TextColor = Colors.White, FontAttributes = FontAttributes.Bold };
        var high = new SkUiDataGridCellStyle { BackgroundColor = Colors.Lime, TextColor = Colors.Blue };
        var grid = Create(columns: 3, texts: true).SetGridStyle(SkUiDataGridStyle.Default with { TextColor = Colors.Gray, ShowsAlternateRows = true, AlternateRowColor = Colors.Blue });
        grid.SetRowStyle(item => ((Order)item).Number == 1 ? late : null);
        grid.Columns[1].SetCellStyle(item => ((Order)item).Total is 1 or 2 ? high : null);
        using var surface = Show(grid);

        void Check(int row, int column, SKColor background, Color text, FontAttributes attributes)
        {
            Assert.Equal(background, surface.Frame().GetPixel(column * ColumnWidth + 3, (row + 1) * RowHeight + 5));
            var cell = SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(row)!).ScrollingCells.CellOf(column)!;
            Assert.Equal((text, attributes), (cell.TextColor, cell.FontAttributes));
        }

        Check(0, 0, White, Colors.Gray, FontAttributes.None);
        Check(1, 0, Red, Colors.White, FontAttributes.Bold);
        Check(1, 1, Lime, Colors.Blue, FontAttributes.Bold);
        Check(2, 1, Lime, Colors.Blue, FontAttributes.None);
        Check(3, 1, Blue, Colors.Gray, FontAttributes.None);

        // An item that says it changed is styled again, others when asked.
        var orders = (ObservableCollection<Order>)grid.ItemsSource!;
        orders[2].Total = 50;
        Check(2, 1, White, Colors.Gray, FontAttributes.None);
        late = null;
        Check(1, 0, Red, Colors.White, FontAttributes.Bold);
        grid.Refresh();
        Check(1, 0, Blue, Colors.Gray, FontAttributes.None);
        grid.SetRowStyle(static _ => new SkUiDataGridCellStyle { BackgroundColor = Colors.Red });
        Check(0, 0, Red, Colors.Gray, FontAttributes.None);
        grid.SetRowStyle(null);
        Check(0, 0, White, Colors.Gray, FontAttributes.None);
    }

    /// <summary>A grid with everything a row can have, so that a row recycled for another item can leave something behind.</summary>
    private static SkUiDataGrid CreateStyled(bool rightToLeft)
    {
        var marked = new SkUiDataGridCellStyle { BackgroundColor = Colors.Yellow, TextColor = Colors.Red, FontAttributes = FontAttributes.Italic };
        var row = new SkUiDataGridCellStyle { BackgroundColor = Colors.LightGray };
        var grid = Create(columns: 20, frozen: 2, texts: true)
            .SetGridStyle(SkUiDataGridStyle.Default with { ShowsAlternateRows = true, GridLines = SkUiDataGridLines.Both, HeaderBackgroundColor = Colors.Beige })
            .SetRowStyle(item => ((Order)item).Number % 7 == 3 ? row : null);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        for (var column = 0; column < 20; column++)
        {
            var index = column;
            if (column % 4 == 1)
                grid.Columns[column].SetCellTemplate(new DataTemplate(static () => BoundLabel(nameof(Order.Number))));
            if (column % 3 == 1)
                grid.Columns[column].SetCellStyle(item => (((Order)item).Number + index) % 5 == 0 ? marked : null);
        }
        grid.Columns[5].SetHeaderTemplate(new DataTemplate(static () => BoundLabel(nameof(SkUiDataGridColumn.Header))));
        return grid;
    }

    private static SkUiLabel BoundLabel(string path)
    {
        var label = new SkUiLabel { TextColor = Colors.Green };
        label.SetBinding(SkUiLabel.TextProperty, new Binding(path));
        return label;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScrolledGridLooksAsOneShownThere(bool rightToLeft)
    {
        var grid = CreateStyled(rightToLeft);
        using var surface = Show(grid);
        var random = new Random(11);
        for (var step = 0; step < 60; step++)
        {
            double x = random.Next(0, 1600), y = random.Next(0, 4000);
            for (var part = 3; part > 0; part--) // some of the way in small steps
            {
                ScrollTo(grid, x, Math.Max(0, y - part * 70));
                surface.Frame();
            }
            ScrollTo(grid, x, y);
            if (step % 6 != 5)
                continue;
            var scrolled = surface.Frame().Bytes;
            var fresh = CreateStyled(rightToLeft);
            using var other = Show(fresh);
            ScrollTo(fresh, x, y);
            Assert.Equal(other.Frame().Bytes, scrolled);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewsFromATemplateAreWhereTheirCellsAreAndAreReused(bool rightToLeft)
    {
        var created = 0;
        var grid = Create(columns: 60, frozen: 1);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var template = new DataTemplate(() => { created++; return BoundLabel(nameof(Order.Number)); });
        foreach (var column in grid.Columns)
            column.CellTemplate = template;
        using var surface = Show(grid);
        var orders = (ObservableCollection<Order>)grid.ItemsSource!;
        foreach (var (offset, y) in new (double, double)[] { (0, 0), (250, 900), (3000, 4000), (5500, 100), (40, 0) })
        {
            ScrollTo(grid, offset, y);
            surface.Frame();
            for (var index = grid.Rows.FirstVisibleIndex; index <= grid.Rows.LastVisibleIndex; index++)
            {
                var view = (SkUiDataGridRowView)grid.Rows.GetRealizedView(index)!;
                for (var column = 0; column < 60; column++)
                {
                    if (column > 0 && ((column + 1) * ColumnWidth - offset <= ColumnWidth || column * ColumnWidth - offset >= Width))
                        continue;
                    var cell = view.Row.FrozenCells.CellOf(column) ?? view.Row.ScrollingCells.CellOf(column)!;
                    var host = view.FrozenViews!.HostOf(column) ?? view.ScrollingViews!.HostOf(column);
                    var label = Assert.IsType<SkUiLabel>(host!.View);
                    Assert.Equal((orders[index].Number.ToString(), true), (label.Text, label.IsVisible));
                    Assert.Equal((cell.Frame, new Rect(Point.Zero, cell.Frame.Size)), (host.Frame, label.Frame));
                    Assert.Equal(string.Empty, cell.Text);
                }
            }
        }
        Assert.InRange(created, 1, 30 * 12); // rows by columns near the viewport, and some that wait
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALayoutFromATemplateIsCutOffAtItsCellUnlessItSaysOtherwise(bool overflows)
    {
        var grid = Create(columns: 2);
        grid.Columns[0].SetCellTemplate(new DataTemplate(() =>
        {
            var layout = new SkUiHorizontalStackLayout { Children = { new SkUiBox { Color = Colors.Red, WidthRequest = 150 } } };
            if (overflows)
                layout.ClipToBounds = false;
            return layout;
        }));
        using var surface = Show(grid);
        var frame = surface.Frame();
        Assert.Equal(Red, frame.GetPixel(ColumnWidth - 1, RowHeight + 20));
        Assert.Equal(overflows ? Red : White, frame.GetPixel(ColumnWidth, RowHeight + 20));
    }

    private sealed class SelectByNumber(DataTemplate even, DataTemplate? odd) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => ((Order)item).Number % 2 == 0 ? even : odd!;
    }

    [Fact]
    public void ASelectorChoosesPerItemAndTemplatesCanChange()
    {
        var grid = Create(columns: 2);
        using var surface = Show(grid);
        View? ViewOf(int row) => ((SkUiDataGridRowView)grid.Rows.GetRealizedView(row)!).ScrollingViews?.ViewOf(1);

        Assert.Null(ViewOf(0));
        grid.Columns[1].CellTemplate = new SelectByNumber(new DataTemplate(static () => new SkUiBox { Color = Colors.Red }), new DataTemplate(static () => new SkUiBox { Color = Colors.Lime }));
        surface.Frame();
        grid.Scroller.ScrollTo(0, 31 * RowHeight);
        var frame = surface.Frame();
        Assert.Equal([Lime, Red, Lime, Red], Enumerable.Range(1, 4).Select(row => frame.GetPixel(150, row * RowHeight + 20)));

        grid.Columns[1].CellTemplate = new DataTemplate(static () => new SkUiBox { Color = Colors.Blue });
        frame = surface.Frame();
        Assert.Equal([Blue, Blue], Enumerable.Range(1, 2).Select(row => frame.GetPixel(150, row * RowHeight + 20)));

        // Without the column nothing of it stays in the rows.
        grid.Columns.RemoveAt(1);
        Assert.Equal(White, surface.Frame().GetPixel(150, RowHeight + 20));
        Assert.All(grid.Rows.BoundRows, static row => Assert.Empty(row.View!.ScrollingViews!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeaderFromATemplateBindsToItsColumnAndScrollsWithIt(bool rightToLeft)
    {
        var grid = Create(columns: 12, frozen: 1);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var box = new DataTemplate(static () => new SkUiBox { Color = Colors.Red });
        grid.Columns[0].SetHeader("first").SetHeaderTemplate(new DataTemplate(static () => BoundLabel(nameof(SkUiDataGridColumn.Header))));
        grid.Columns[2].HeaderTemplate = box;
        using var surface = Show(grid);
        var header = grid.Header.View!;
        Assert.Equal("first", Assert.IsType<SkUiLabel>(header.FrozenViews!.ViewOf(0)).Text);
        Assert.Equal(string.Empty, grid.Header.FrozenCells.CellOf(0)!.Text);
        foreach (var offset in new[] { 0, 60, 150 })
        {
            ScrollTo(grid, offset, 0);
            var frame = surface.Frame();
            for (var start = 0; start < Width; start++) // cut off at the frozen column, as the rows
            {
                var isBox = start >= ColumnWidth && start + offset is >= 2 * ColumnWidth and < 3 * ColumnWidth;
                Assert.Equal(isBox ? Red : White, frame.GetPixel(rightToLeft ? Width - 1 - start : start, 2) is var pixel && start < ColumnWidth ? White : pixel);
            }
        }
    }

    [Fact]
    public void AnAutoColumnFitsItsTemplates()
    {
        var grid = Create(columns: 3);
        grid.Columns[1].SetWidth(GridLength.Auto).SetCellTemplate(new DataTemplate(static () => new SkUiBox { WidthRequest = 133, HorizontalOptions = LayoutOptions.Start }));
        grid.Columns[2].SetWidth(GridLength.Auto).SetHeaderTemplate(new DataTemplate(static () => new SkUiBox { WidthRequest = 77, HorizontalOptions = LayoutOptions.Start }));
        using var surface = Show(grid);
        Assert.Equal(133, grid.Columns[1].ActualWidth);
        Assert.Equal(77, grid.Columns[2].ActualWidth);
        grid.SetGridStyle(Lined); // and the line after them
        surface.Frame();
        Assert.Equal(135, grid.Columns[1].ActualWidth);
        Assert.Equal(79, grid.Columns[2].ActualWidth);
    }

    [Fact]
    public void AnAutoColumnFitsBoldStyles()
    {
        double WidthWith(FontAttributes attributes, double size)
        {
            var grid = Create(columns: 1, texts: true).SetGridStyle(SkUiDataGridStyle.Default with { FontSize = size });
            grid.Columns[0].SetWidth(GridLength.Auto).SetCellStyle(_ => new SkUiDataGridCellStyle { FontAttributes = attributes });
            using var surface = Show(grid);
            var cell = SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(5)!).ScrollingCells.CellOf(0)!;
            Assert.True(cell.Measure(double.PositiveInfinity, 44).Width <= grid.Columns[0].ActualWidth);
            return grid.Columns[0].ActualWidth;
        }
        Assert.True(WidthWith(FontAttributes.None, 28) > WidthWith(FontAttributes.None, 14));
        Assert.True(WidthWith(FontAttributes.Bold, 14) >= WidthWith(FontAttributes.None, 14));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TapsReachTheViewThatShows(bool rightToLeft)
    {
        List<string> tapped = [];
        var grid = Create(columns: 10, frozen: 1);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        for (var column = 0; column < 10; column++)
        {
            var index = column;
            grid.Columns[column].CellTemplate = new DataTemplate(() =>
            {
                var button = new SkUiButton { Text = "b" };
                button.Clicked += (_, _) => tapped.Add($"{((Order)button.BindingContext).Number}:{index}");
                return button;
            });
        }
        using var surface = Show(grid);
        ScrollTo(grid, 250, 3 * RowHeight);
        surface.Frame();

        void Tap(double start, int row)
        {
            var at = new Point(rightToLeft ? Width - start : start, (row + 1) * RowHeight + 20);
            grid.Touch(new(98_001, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
            grid.Touch(new(98_001, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(30)));
        }

        Tap(20, 0);  // the frozen one, over column 2
        Tap(120, 1); // column 3: 350 to 400 shows at 100 to 150
        Tap(160, 2);
        Assert.Equal(["3:0", "4:3", "5:4"], tapped);
    }

    [Fact]
    public void AViewFromATemplateIsUsedByTheItemItShows()
    {
        var grid = Create(columns: 1);
        grid.Columns[0].CellTemplate = new DataTemplate(static () =>
        {
            var box = new SkUiCheckBox();
            box.SetBinding(SkUiCheckBox.IsCheckedProperty, new Binding(nameof(Order.IsDone), BindingMode.TwoWay));
            return box;
        });
        using var surface = Show(grid);
        var orders = (ObservableCollection<Order>)grid.ItemsSource!;
        Assert.Contains(orders, static order => order.Writes > 0); // the binding writes what it read, and the item says it changed
        var views = ((SkUiDataGridRowView)grid.Rows.GetRealizedView(4)!).ScrollingViews!;
        Assert.Single(views);
        ((SkUiCheckBox)views.ViewOf(0)!).IsChecked = true;
        Assert.True(orders[4].IsDone);
        grid.Scroller.ScrollTo(0, 100 * RowHeight); // the view shows another item, which it does not change
        surface.Frame();
        Assert.Equal(Enumerable.Range(0, 200).Select(static index => index == 4 || index % 3 == 0), orders.Select(static order => order.IsDone));
    }

    [Fact]
    public void AViewThatWritesWhileItIsBoundIsMadeOnce()
    {
        var grid = Create(columns: 40, frozen: 1);
        var template = new DataTemplate(static () =>
        {
            var box = new SkUiCheckBox();
            box.SetBinding(SkUiCheckBox.IsCheckedProperty, new Binding(nameof(Order.IsDone), BindingMode.TwoWay));
            return box;
        });
        foreach (var column in grid.Columns)
            column.CellTemplate = template;
        using var surface = Show(grid);
        foreach (var (x, y) in new (double, double)[] { (0, 0), (130, 0), (260, 300), (900, 300), (700, 5000) })
        {
            grid.Scroller.ScrollTo(x, y);
            surface.Frame();
            Assert.All(grid.Rows.BoundRows, row =>
            {
                Assert.Equal(grid.ColumnLayout.End - grid.ColumnLayout.First, row.View!.ScrollingViews!.Count(static view => ((View)view).IsVisible));
                Assert.Single(row.View.FrozenViews!);
            });
        }
    }

    [Fact]
    public void ColorsFollowTheScheme()
    {
        var grid = Create(columns: 1, texts: true);
        using var surface = Show(grid);
        SkUiCoreLabel Cell() => SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(0)!).ScrollingCells.CellOf(0)!;
        Assert.Equal(grid.EffectiveColorScheme.DefaultForeground, Cell().TextColor);

        var scheme = new SkUiColorScheme { DefaultForeground = Colors.Blue };
        grid.ColorScheme = scheme;
        surface.Frame();
        Assert.Equal((Colors.Blue, Colors.Blue), (Cell().TextColor, grid.Header.ScrollingCells.CellOf(0)!.TextColor));
        scheme.DefaultForeground = Colors.Red;
        surface.Frame();
        Assert.Equal(Colors.Red, Cell().TextColor);

        grid.SetGridStyle(SkUiDataGridStyle.Default with { TextColor = Colors.Green, HeaderTextColor = Colors.Blue, HeaderFontAttributes = FontAttributes.Italic });
        surface.Frame();
        Assert.Equal(Colors.Green, Cell().TextColor);
        Assert.Equal((Colors.Blue, FontAttributes.Italic), (grid.Header.ScrollingCells.CellOf(0)!.TextColor, grid.Header.ScrollingCells.CellOf(0)!.FontAttributes));
    }

    [Fact]
    public void ScrollingRecordsNoLinesAgain()
    {
        var grid = Create(columns: 60, texts: true).SetGridStyle(Lined);
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(210, 0);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        grid.Scroller.ScrollTo(310, 0); // one column comes: a cell in the header and in each row, and no lines
        surface.Frame();
        Assert.InRange(surface.RecordedPictures - recorded, 1, grid.Rows.BoundRows.Count + 1);
    }

    [Fact]
    public void InvalidStylesAndTemplatesAreRefused()
    {
        var grid = Create(columns: 1);
        foreach (var style in new[]
                 {
                     SkUiDataGridStyle.Default with { FontSize = 0 }, SkUiDataGridStyle.Default with { GridLineThickness = double.NaN },
                     SkUiDataGridStyle.Default with { GridLines = (SkUiDataGridLines)8 }, SkUiDataGridStyle.Default with { HeaderFontAttributes = (FontAttributes)8 },
                     SkUiDataGridStyle.Default with { CellPadding = new Thickness(-1) }
                 })
        {
            Assert.Throws<ArgumentException>(() => grid.SetGridStyle(style));
            grid.GridStyle = style; // ignored, as MAUI does
            Assert.Same(SkUiDataGridStyle.Default, grid.GridStyle);
        }
        Assert.Throws<ArgumentNullException>(() => grid.SetGridStyle(null!));
        grid.Columns[0].CellTemplate = new DataTemplate(static () => new Label());
        Assert.Throws<InvalidOperationException>(() => Show(grid));
    }
}
