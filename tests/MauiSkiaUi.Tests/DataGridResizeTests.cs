using MauiSkiaUi.DataGrid;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Columns resized by dragging the edges of their headers.</summary>
public sealed class DataGridResizeTests : IDisposable
{
    private const int Width = 400, Height = 444, ColumnWidth = 100;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private double _time;

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private static SkUiDataGrid Create(int columns = 10, int frozen = 1)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, CanResizeColumns = true, Background = Colors.White, ItemsSource = Enumerable.Range(0, 100).ToList() };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(ColumnWidth).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10); // a slow machine makes as many rows ahead as a fast one
        return grid;
    }

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    /// <summary>Drags by steps with a frame after each; the last state is what the drag leaves, or a cancel.</summary>
    private void Drag(SkUiTestSurface surface, double x, double dx, double y = 20, double dy = 0, bool cancel = false, Action? beforeEnd = null)
    {
        SkUiTouchEvent At(SkUiTouchAction action, double part, double ms) => new(94_001, action, new Point(x + dx * part, y + dy * part), TimeSpan.FromMilliseconds(_time + ms));
        surface.Root.Touch(At(SkUiTouchAction.Pressed, 0, 0));
        for (var step = 1; step <= 10; step++)
        {
            surface.Root.Touch(At(SkUiTouchAction.Moved, step / 10d, step * 16));
            surface.Frame(_time + step * 16);
        }
        beforeEnd?.Invoke();
        surface.Root.Touch(At(cancel ? SkUiTouchAction.Cancelled : SkUiTouchAction.Released, 1, 200));
        surface.Frame(_time + 220);
        _time += 2000;
    }

    private static double[] Widths(SkUiDataGrid grid, int count) => [.. grid.Columns.Take(count).Select(static column => column.ActualWidth)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEdgeFollowsTheFingerAndNothingIsSorted(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        double At(double start) => rightToLeft ? Width - start : start;
        var sign = rightToLeft ? -1 : 1;
        Drag(surface, At(195), sign * 40); // from before the edge of the second column
        Assert.Equal([100, 140, 100], Widths(grid, 3));
        Drag(surface, At(248), sign * -60); // from after it
        Assert.Equal([100, 80, 100], Widths(grid, 3));
        Drag(surface, At(100), sign * 25); // the frozen one
        Assert.Equal([125, 80, 100], Widths(grid, 3));
        Assert.Equal(new GridLength(125), grid.Columns[0].Width);
        Assert.Empty(grid.SortDescriptions);

        grid.Scroller.ScrollTo(rightToLeft ? grid.ColumnLayout.MaximumOffset - 130 : 130, 0); // the second column is gone, the third one ends at 155
        surface.Frame();
        Drag(surface, At(175), sign * 30);
        Assert.Equal([125, 80, 130], Widths(grid, 3));
        Assert.Equal(130, grid.ColumnLayout.Offset, 0.001); // what is before it stays
        foreach (var row in grid.Rows.BoundRows)
            Assert.Equal(129 + 1, row.ScrollingCells.CellOf(2)!.Frame.Width);
    }

    [Fact]
    public void OnlyASidewaysDragNearAnEdgeResizes()
    {
        var grid = Create();
        grid.Columns[2].CanResize = false;
        grid.Columns[4].HeaderGroup = "Group";
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { grid, new SkUiBox { HeightRequest = 1000 } } } };
        using var surface = Show(page);
        Drag(surface, 150, 40); // in the middle
        Drag(surface, 300, 40); // a column that stays
        Drag(surface, 200, 0, dy: -60); // up: the page's
        Assert.Equal([100, 100, 100, 100], Widths(grid, 4));
        Assert.True(page.ScrollY > 0);
        page.ScrollTo(0, 0);
        surface.Frame();
        grid.CanResizeColumns = false;
        surface.Frame();
        Drag(surface, 200, 40);
        Assert.Equal([100, 100, 100, 100], Widths(grid, 4));
        Assert.Empty(grid.SortDescriptions);
    }

    [Fact]
    public void ATapAtAnEdgeSorts()
    {
        var grid = Create();
        using var surface = Show(grid);
        grid.Touch(new(1, SkUiTouchAction.Pressed, new Point(195, 20), TimeSpan.Zero));
        grid.Touch(new(1, SkUiTouchAction.Released, new Point(195, 20), TimeSpan.FromMilliseconds(40)));
        Assert.Same(grid.Columns[1], Assert.Single(grid.SortDescriptions).Column);
    }

    [Fact]
    public void TheLimitsHoldAndACanceledDragLeavesTheWidth()
    {
        var grid = Create();
        grid.Columns[1].SetMinimumWidth(60).SetMaximumWidth(150);
        using var surface = Show(grid);
        Drag(surface, 198, -150);
        Assert.Equal(new GridLength(60), grid.Columns[1].Width);
        Drag(surface, 158, 200);
        Assert.Equal(new GridLength(150), grid.Columns[1].Width);
        grid.Columns[1].Width = GridLength.Star;
        surface.Frame();
        var width = grid.Columns[1].ActualWidth;
        Drag(surface, 100 + width, 30, cancel: true, beforeEnd: () => Assert.Same(grid.Columns[1], grid.Header.ResizingColumn));
        Assert.Equal(GridLength.Star, grid.Columns[1].Width);
        Assert.Null(grid.Header.ResizingColumn);
    }

    [Fact]
    public void AShareBecomesAWidthAndTheOthersTakeWhatIsLeft()
    {
        var grid = Create(columns: 3, frozen: 0);
        foreach (var column in grid.Columns)
            column.Width = GridLength.Star;
        using var surface = Show(grid);
        Drag(surface, 133, 67);
        Assert.Equal([200, 100, 100], Widths(grid, 3).Select(static width => Math.Round(width)));
        Assert.Equal(GridLength.Star, grid.Columns[1].Width);
        Assert.Equal(0, grid.ColumnLayout.MaximumOffset);
    }

    private sealed class Settings : BindableObject
    {
        public static readonly BindableProperty WidthProperty = BindableProperty.Create(nameof(Width), typeof(GridLength), typeof(Settings), new GridLength(ColumnWidth));
        public GridLength Width { get => (GridLength)GetValue(WidthProperty); set => SetValue(WidthProperty, value); }
    }

    [Theory]
    [InlineData(BindingMode.OneWay)]
    [InlineData(BindingMode.TwoWay)]
    public void ABoundWidthStaysBound(BindingMode mode)
    {
        var settings = new Settings();
        var grid = Create();
        grid.Columns[1].SetBinding(SkUiDataGridColumn.WidthProperty, new Binding(nameof(Settings.Width), mode, source: settings));
        using var surface = Show(grid);
        Drag(surface, 200, 50);
        Assert.Equal(150, grid.Columns[1].ActualWidth);
        Assert.Equal(mode == BindingMode.TwoWay ? 150 : 100, settings.Width.Value);
        settings.Width = new GridLength(70);
        surface.Frame();
        Assert.Equal(70, grid.Columns[1].ActualWidth);
    }

    [Fact]
    public void EveryStepAndTheEndOfADragAskForAFrame()
    {
        var grid = Create();
        using var surface = Show(grid);
        SkUiTouchEvent At(SkUiTouchAction action, double x, double ms) => new(1, action, new Point(x, 20), TimeSpan.FromMilliseconds(ms));
        grid.Touch(At(SkUiTouchAction.Pressed, 200, 0));
        surface.PumpUi();
        surface.Frame(1);
        void Check(SkUiTouchEvent touch)
        {
            var requests = surface.RenderRequests;
            grid.Touch(touch);
            surface.PumpUi();
            Assert.True(surface.RenderRequests > requests, $"{touch.Action} drew nothing");
            surface.Frame(touch.Timestamp!.Value.TotalMilliseconds);
        }

        for (var step = 1; step <= 5; step++)
            Check(At(SkUiTouchAction.Moved, 200 + step * 20, step * 16));
        Assert.Equal(200, grid.Columns[1].ActualWidth);
        Check(At(SkUiTouchAction.Released, 300, 100)); // the grip
    }

    [Fact]
    public void AButtonInAHeaderTemplateKeepsItsTaps()
    {
        var grid = Create();
        var clicks = 0;
        grid.Columns[1].HeaderTemplate = new DataTemplate(() =>
        {
            var button = new SkUiButton { Text = "Menu" };
            button.Clicked += (_, _) => clicks++;
            return button;
        });
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[2]));
        using var surface = Show(grid);
        grid.Touch(new(1, SkUiTouchAction.Pressed, new Point(150, 20), TimeSpan.Zero));
        grid.Touch(new(1, SkUiTouchAction.Released, new Point(150, 20), TimeSpan.FromMilliseconds(40)));
        Assert.Equal(1, clicks);
        Assert.Same(grid.Columns[2], Assert.Single(grid.SortDescriptions).Column);
    }

    [Fact]
    public void ResizingTurnedOffDuringADragLetsItEnd()
    {
        var grid = Create();
        using var surface = Show(grid);
        Drag(surface, 200, 40, beforeEnd: () => grid.CanResizeColumns = false);
        Assert.Null(grid.Header.ResizingColumn);
        Assert.Equal(new GridLength(140), grid.Columns[1].Width);
        Drag(surface, 240, 40);
        Assert.Equal(new GridLength(140), grid.Columns[1].Width);
        grid.CanResizeColumns = true;
        surface.Frame();
        Drag(surface, 240, 40);
        Assert.Equal(new GridLength(180), grid.Columns[1].Width);
    }

    [Fact]
    public void ADragDoesNotReadTheCellsAgain()
    {
        var grid = Create();
        var reads = 0;
        foreach (var column in grid.Columns)
            column.Value = item => { reads++; return item; };
        using var surface = Show(grid);
        reads = 0;
        Drag(surface, 200, -30); // no column comes into view
        Assert.Equal(70, grid.Columns[1].ActualWidth);
        Assert.Equal(0, reads);
    }

    [Fact]
    public void AColumnThatBecomesAsWideAsItsContentIsMeasured()
    {
        var grid = Create();
        grid.Columns[1].Value = static item => (int)item == 30 ? new string('w', 40) : "w";
        using var surface = Show(grid);
        grid.Columns[1].Width = GridLength.Auto;
        surface.Frame();
        var width = grid.Columns[1].ActualWidth;
        Assert.InRange(width, 20, 99);
        grid.Scroller.ScrollTo(0, 30 * 44);
        surface.Frame();
        surface.Frame();
        Assert.True(grid.Columns[1].ActualWidth > 250);
    }

    [Fact]
    public void DraggingAnEdgeIsNoTapOnTheHeader()
    {
        var grid = Create();
        var taps = new List<string?>();
        grid.HeaderTapped += (_, args) => taps.Add(args.Column.Header);
        using var surface = Show(grid);
        var width = grid.Columns[1].ActualWidth;
        Drag(surface, 200, 40);
        Assert.NotEqual(width, grid.Columns[1].ActualWidth);
        Assert.Empty(taps);
        Drag(surface, 150, 0);
        Assert.Single(taps);
    }
}
