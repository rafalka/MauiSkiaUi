using System.Collections.ObjectModel;
using MauiSkiaUi.DataGrid;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>What <see cref="SkUiDataGrid"/> highlights under the mouse.</summary>
public sealed class DataGridHoverTests : IDisposable
{
    private const int Width = 400, Height = 444; // ten rows
    private const double RowHeight = 40, HeaderHeight = 44;
    private const SkUiDataGridHighlight All = SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column | SkUiDataGridHighlight.Cell;

    private static readonly SkUiDataGridStyle Style = SkUiDataGridStyle.Default with
    {
        GridLines = SkUiDataGridLines.None, FrozenLineColor = Colors.Transparent, HoveredRowColor = Colors.Red, HoveredColumnColor = Colors.Lime, HoveredCellColor = Colors.Blue
    };

    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private static SkUiDataGrid Create(SkUiDataGridHighlight highlight = All, int rows = 100, int columns = 8, int frozen = 1)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, RowHeight = RowHeight, HeaderHeight = HeaderHeight, Background = Colors.White, GridStyle = Style, ItemsSource = Items(rows) };
        for (var column = 0; column < columns; column++)
            grid.AddColumn(new SkUiDataGridColumn().SetWidth(100).SetValue(static _ => string.Empty));
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
        grid.Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Never;
        grid.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        return grid.SetHoverHighlight(highlight);
    }

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(static index => $"r{index}")];

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        surface.Frame();
        return surface;
    }

    private static void Hover(SkUiTestSurface surface, SkUiView root, double x, double y)
    {
        root.Touch(new(1, SkUiTouchAction.HoverMoved, new Point(x, y)));
        surface.Frame();
    }

    /// <summary>
    /// The colors in the middle of the ten rows that show, a line for each and a letter for every 100 DIPs: R(ow), C(olumn), X (the cell)
    /// or a dot.
    /// </summary>
    private static string[] Look(SkUiTestSurface surface, double shiftY = 0) =>
    [
        .. Enumerable.Range(0, 10).Select(row => string.Concat(Enumerable.Range(0, Width / 100).Select(column =>
            LetterOf(surface.Bitmap.GetPixel(column * 100 + 50, (int)(HeaderHeight + row * RowHeight + RowHeight / 2 + shiftY))))))
    ];

    private static char LetterOf(SKColor color) => (color.Red, color.Green, color.Blue) switch
    {
        (255, 0, 0) => 'R',
        (0, 255, 0) => 'C',
        (0, 0, 255) => 'X',
        (255, 255, 255) => '.',
        _ => '?'
    };

    /// <summary>The look with a cell of the viewport highlighted, in columns from the left: the cell over the column over the row.</summary>
    private static string[] Expected(SkUiDataGridHighlight highlight, int row, int column) =>
    [
        .. Enumerable.Range(0, 10).Select(y => string.Concat(Enumerable.Range(0, Width / 100).Select(x =>
            y == row && x == column && highlight.HasFlag(SkUiDataGridHighlight.Cell) ? 'X'
            : x == column && highlight.HasFlag(SkUiDataGridHighlight.Column) ? 'C'
            : y == row && highlight.HasFlag(SkUiDataGridHighlight.Row) ? 'R' : '.')))
    ];

    private static readonly string[] Nothing = Expected(SkUiDataGridHighlight.None, 0, 0);

    public static TheoryData<SkUiDataGridHighlight, bool> Highlights()
    {
        var data = new TheoryData<SkUiDataGridHighlight, bool>();
        for (var value = 0; value <= (int)All; value++)
        {
            data.Add((SkUiDataGridHighlight)value, false);
            data.Add((SkUiDataGridHighlight)value, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Highlights))]
    public void HighlightsWhatIsUnderTheMouse(SkUiDataGridHighlight highlight, bool rightToLeft)
    {
        var grid = Create(highlight);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        for (var column = 0; column < 4; column++) // the frozen one too
        {
            Hover(surface, grid, column * 100 + 30, HeaderHeight + (2 + column) * RowHeight + 5);
            Assert.Equal(Expected(highlight, 2 + column, column), Look(surface));
        }
        Hover(surface, grid, 250, 10); // the header
        Assert.Equal(Nothing, Look(surface));
        Hover(surface, grid, 250, 100);
        Assert.Equal(Expected(highlight, 1, 2), Look(surface));
        grid.Touch(new(1, SkUiTouchAction.HoverExited, new Point(250, 100)));
        surface.Frame();
        Assert.Equal(Nothing, Look(surface));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowsThatScrollUnderAStillMouseAreHighlighted(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        Hover(surface, grid, 250, HeaderHeight + 2 * RowHeight + 5);
        var start = grid.Scroller.ScrollX;
        foreach (var rows in new[] { 1, 7, 40, 90 })
        {
            grid.Scroller.ScrollTo(start, rows * RowHeight);
            surface.Frame();
            Assert.Equal(Expected(All, 2, 2), Look(surface));
            Assert.Equal(rows + 2, grid.GetCellAt(new Point(250, HeaderHeight + 2 * RowHeight + 5))!.Value.RowIndex);
        }
        // By 38 more the row under the mouse is the next one, which shows two below where the first was.
        grid.Scroller.ScrollTo(start, 38);
        surface.Frame();
        Assert.Equal('R', LetterOf(surface.Bitmap.GetPixel(350, (int)HeaderHeight + 2 * 40 + 3)));
        Assert.Equal('.', LetterOf(surface.Bitmap.GetPixel(350, (int)HeaderHeight + 2 * 40)));
        // Sideways the next column comes under it, in both directions.
        grid.Scroller.ScrollTo(start + (rightToLeft ? -100 : 100), 0);
        surface.Frame();
        Assert.Equal(Expected(All, 2, 2), Look(surface));
        // By half a column the highlight is cut off at the frozen column.
        Hover(surface, grid, rightToLeft ? 290 : 110, HeaderHeight + 5);
        grid.Scroller.ScrollTo(start + (rightToLeft ? -50 : 50), 0);
        surface.Frame();
        var y = (int)HeaderHeight + 60;
        var (frozen, near, far) = rightToLeft ? (310, 290, 240) : (90, 110, 160);
        Assert.Equal(('.', 'C', '.'), (LetterOf(surface.Bitmap.GetPixel(frozen, y)), LetterOf(surface.Bitmap.GetPixel(near, y)), LetterOf(surface.Bitmap.GetPixel(far, y))));
    }

    [Fact]
    public void AMoveRecordsNoRow()
    {
        var grid = Create();
        using var surface = Show(grid);
        Hover(surface, grid, 150, 100);
        var before = surface.RecordedPictures;
        Hover(surface, grid, 155, 105); // the same cell
        Assert.Equal(before, surface.RecordedPictures);
        Hover(surface, grid, 250, 150);
        Assert.InRange(surface.RecordedPictures - before, 0, 3); // the three highlights at most
    }

    [Fact]
    public void CostsNothingUnlessUsed()
    {
        var grid = Create(SkUiDataGridHighlight.None);
        Assert.Equal(SkUiDataGridHighlight.None, new SkUiDataGrid().HoverHighlight);
        using var surface = Show(grid);
        Hover(surface, grid, 250, 100);
        Assert.Null(grid.HoverMarks);
        Assert.Empty(grid.Rows.GestureRecognizers.OfType<PointerGestureRecognizer>());
        grid.HoverHighlight = SkUiDataGridHighlight.Row;
        Tap(grid, 250, 100);
        surface.Frame();
        Assert.Null(grid.HoverMarks); // a finger does not hover
    }

    [Fact]
    public void CanBeChangedUnderTheMouse()
    {
        var grid = Create();
        using var surface = Show(grid);
        Hover(surface, grid, 250, 100);
        grid.HoverHighlight = SkUiDataGridHighlight.Row;
        surface.Frame();
        Assert.Equal(Expected(SkUiDataGridHighlight.Row, 1, 2), Look(surface));
        grid.GridStyle = Style with { HoveredRowColor = Colors.Blue };
        surface.Frame();
        Assert.Equal("XXXX", Look(surface)[1]);
        grid.HoverHighlight = SkUiDataGridHighlight.None;
        surface.Frame();
        Assert.Equal(Nothing, Look(surface));
        grid.HoverHighlight = SkUiDataGridHighlight.Row;
        surface.Frame();
        Assert.Equal(Nothing, Look(surface)); // until the mouse moves
        Hover(surface, grid, 250, 140);
        Assert.Equal("XXXX", Look(surface)[2]);
    }

    [Fact]
    public void FollowsTheRowsAndColumns()
    {
        var grid = Create(rows: 5, columns: 3);
        using var surface = Show(grid);
        Hover(surface, grid, 250, HeaderHeight + 4 * RowHeight + 5);
        // The column's ends with the rows, the row's goes to the edge.
        Assert.Equal(["..C.", "..C.", "..C.", "..C.", "RRXR", "....", "....", "....", "....", "...."], Look(surface));
        ((ObservableCollection<string>)grid.ItemsSource!).RemoveAt(0);
        surface.Frame();
        Assert.Equal(Nothing, Look(surface)); // no row there now
        ((ObservableCollection<string>)grid.ItemsSource).Add("new");
        surface.Frame();
        Assert.Equal("RRXR", Look(surface)[4]);
        grid.Columns[1].Width = 200;
        surface.Frame();
        Assert.Equal("RXXR", Look(surface)[4]); // another column is there now
        grid.Columns.RemoveAt(1);
        surface.Frame();
        Assert.Equal(Nothing, Look(surface));
    }

    [Fact]
    public void AGridAsTallAsItsRowsHighlightsInItsPage()
    {
        var grid = Create();
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 100 }, grid } } };
        using var surface = Show(page);
        page.ScrollTo(0, 100 + 20 * RowHeight);
        surface.Frame();
        Hover(surface, page, 250, HeaderHeight + 3 * RowHeight + 5);
        Assert.Equal(Expected(All, 3, 2), Look(surface));
    }

    [Fact]
    public void TapsSelectAndScrollingWorksAsWithout()
    {
        var grid = Create();
        grid.SelectionMode = SkUiSelectionMode.Single;
        var taps = 0;
        grid.CellTapped += (_, _) => taps++;
        using var surface = Show(grid);
        Hover(surface, grid, 250, 100);
        Tap(grid, 250, 100);
        surface.Frame();
        Assert.Equal((1, "r1"), (taps, grid.SelectedItem));
        Hover(surface, grid, 250, 100);
        Assert.Equal(Expected(All, 1, 2), Look(surface));
        grid.Touch(new(2, SkUiTouchAction.Pressed, new Point(250, 300)));
        for (var y = 290; y >= 200; y -= 10)
            grid.Touch(new(2, SkUiTouchAction.Moved, new Point(250, y)));
        surface.Frame();
        Assert.InRange(grid.Scroller.ScrollY, 50, 100);
        grid.Touch(new(2, SkUiTouchAction.Released, new Point(250, 200)));
        Assert.Equal((1, "r1"), (taps, grid.SelectedItem)); // a drag is no tap
    }

    [Fact]
    public void InvalidValuesAreRefused()
    {
        var grid = new SkUiDataGrid { HoverHighlight = SkUiDataGridHighlight.Row };
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetHoverHighlight((SkUiDataGridHighlight)8));
        grid.HoverHighlight = (SkUiDataGridHighlight)8;
        Assert.Equal(SkUiDataGridHighlight.Row, grid.HoverHighlight);
        Assert.Same(grid, grid.SetHoverHighlight(All));
        Assert.Equal(All, grid.HoverHighlight);
    }

    private static void Tap(SkUiView root, double x, double y)
    {
        root.Touch(new(1, SkUiTouchAction.Pressed, new Point(x, y)));
        root.Touch(new(1, SkUiTouchAction.Released, new Point(x, y)));
    }
}
