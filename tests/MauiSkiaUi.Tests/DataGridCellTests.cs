using System.Collections.ObjectModel;
using MauiSkiaUi.DataGrid;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Taps on cells, where a cell is, scrolling to it, headers over groups of columns, and a grid as tall as its rows.</summary>
public sealed class DataGridCellTests : IDisposable
{
    private const int Width = 400, Height = 444, ColumnWidth = 100;
    private const double RowHeight = 40, HeaderHeight = 44, GroupHeight = 32;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private TimeSpan _time;

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private static SkUiDataGrid Create(int columns = 10, int frozen = 1, int rows = 100)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, RowHeight = RowHeight, HeaderHeight = HeaderHeight, Background = Colors.White, ItemsSource = Items(rows) };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(ColumnWidth).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10); // a slow machine makes as many rows ahead as a fast one
        grid.Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Never;
        grid.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        return grid;
    }

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(static index => $"r{index}")];

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    private void Tap(SkUiView root, Point at, SkUiPointerButtons buttons = SkUiPointerButtons.None)
    {
        var device = buttons == SkUiPointerButtons.None ? SkUiPointerDevice.Touch : SkUiPointerDevice.Mouse;
        root.Touch(new SkUiTouchEvent(96_001, SkUiTouchAction.Pressed, at, _time, Device: device) { Buttons = buttons });
        root.Touch(new SkUiTouchEvent(96_001, SkUiTouchAction.Released, at, _time + TimeSpan.FromMilliseconds(30), Device: device) { Buttons = buttons });
        _time += TimeSpan.FromSeconds(2); // no double tap with the next one
    }

    private static string Name(SkUiDataGridCell? cell) => cell is { } found ? $"{found.RowIndex} {found.Item} {found.Column.Header}" : "none";

    /// <summary>Scrolls by as much from the leading side.</summary>
    private static void ScrollTo(SkUiDataGrid grid, double x, double y) =>
        grid.Scroller.ScrollTo(grid.ColumnLayout.IsRightToLeft ? grid.ColumnLayout.MaximumOffset - x : x, y);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATapSaysWhichCellItHit(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var (events, commands) = (new List<string>(), new List<string>());
        grid.CellTapped += (sender, args) =>
        {
            Assert.Same(grid, sender);
            Assert.Equal(args.Cell, grid.GetCellAt(args.Position));
            events.Add($"{Name(args.Cell)} {(rightToLeft ? Width - args.Position.X : args.Position.X)},{args.Position.Y}");
        };
        grid.CellTappedCommand = new Command<SkUiDataGridCell>(cell => commands.Add(Name(cell)));
        using var surface = Show(grid);
        ScrollTo(grid, 250, 3 * RowHeight + 10);
        surface.Frame();
        foreach (var (start, y) in new[] { (20d, HeaderHeight + 5), (120, HeaderHeight + 5), (160, HeaderHeight + 35), (20, 10) }) // the last one: the header
            Tap(grid, new Point(rightToLeft ? Width - start : start, y));
        Assert.Equal(["3 r3 H0 20,49", "3 r3 H3 120,49", "4 r4 H4 160,79"], events); // the frozen column over column 2; column 3 shows from 50 to 150
        Assert.Equal(["3 r3 H0", "3 r3 H3", "4 r4 H4"], commands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoCellBesideTheRowsAndColumns(bool rightToLeft)
    {
        var grid = Create(columns: 3, rows: 2);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var taps = 0;
        grid.CellTapped += (_, _) => taps++;
        Assert.Null(grid.GetCellAt(new Point(20, 60))); // not laid out
        Assert.Null(grid.GetCellBounds(0, grid.Columns[0]));
        using var surface = Show(grid);
        Point At(double start, double y) => new(rightToLeft ? Width - start : start, y);
        Assert.Equal("1 r1 H2", Name(grid.GetCellAt(At(299, HeaderHeight + RowHeight * 2 - 1))));
        foreach (var at in new[] { At(301, 60), At(20, HeaderHeight + RowHeight * 2 + 1), At(20, 20), At(-5, 60), At(405, 60), At(20, 500) })
        {
            Assert.Null(grid.GetCellAt(at));
            Tap(grid, at);
        }
        Assert.Equal(0, taps);
        Assert.Null(grid.GetCellBounds(2, grid.Columns[0]));
        Assert.Null(grid.GetCellBounds(0, new SkUiDataGridColumn()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBoundsOfACellAreWhereItIsFound(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        grid.Columns[4].Width = 130;
        grid.Columns[2].HeaderGroup = "G"; // the header is taller
        using var surface = Show(grid);
        ScrollTo(grid, 210, 95);
        surface.Frame();
        foreach (var column in new[] { 0, 4 })
        {
            var bounds = Assert.NotNull(grid.GetCellBounds(5, grid.Columns[column]));
            Assert.Equal(new Size(column == 4 ? 130 : 100, RowHeight), bounds.Size);
            foreach (var at in new[] { new Point(bounds.Left + 1, bounds.Top + 1), new Point(bounds.Right - 1, bounds.Bottom - 1) })
                Assert.Equal($"5 r5 H{column}", Name(grid.GetCellAt(at)));
        }
        Assert.Equal(HeaderHeight + GroupHeight - 95, grid.GetCellBounds(0, grid.Columns[0])!.Value.Top); // scrolled out
    }

    [Fact]
    public void DoubleTapsLongPressesAndSecondaryClicksHaveTheirEvents()
    {
        using var clock = new ManualGestureClock();
        var grid = Create();
        var events = new List<string>();
        void OnDouble(object? sender, SkUiDataGridCellEventArgs args) => events.Add($"double {Name(args.Cell)}");
        grid.CellTapped += (_, args) => events.Add($"tap {Name(args.Cell)}");
        grid.CellDoubleTapped += OnDouble;
        grid.CellLongPressed += (_, args) => events.Add($"long {Name(args.Cell)}");
        grid.CellSecondaryTapped += (_, args) => events.Add($"secondary {Name(args.Cell)}");
        using var surface = Show(grid);
        var at = new Point(120, HeaderHeight + 5);

        Tap(grid, at, SkUiPointerButtons.Secondary);
        Assert.Equal(["secondary 0 r0 H1"], events);
        events.Clear();

        void Press(double ms) => grid.Touch(new(1, SkUiTouchAction.Pressed, at, TimeSpan.FromMilliseconds(10_000 + ms)));
        void Release(double ms) => grid.Touch(new(1, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(10_000 + ms)));
        Press(0); Release(30); Press(120); Release(150);
        Assert.Equal(["double 0 r0 H1"], events);
        events.Clear();

        Press(5_000); Release(5_030);
        Assert.Empty(events); // a second tap could follow
        clock.Advance(SkUiGestureSettings.DoubleTapTimeout);
        Assert.Equal(["tap 0 r0 H1"], events);
        events.Clear();

        Press(9_000);
        clock.Advance(SkUiGestureSettings.LongPressDuration);
        Assert.Equal(["long 0 r0 H1"], events);
        Release(9_900);
        Assert.Equal(["long 0 r0 H1"], events); // no tap after it
        events.Clear();

        grid.CellDoubleTapped -= OnDouble;
        Press(20_000); Release(20_030);
        Assert.Equal(["tap 0 r0 H1"], events); // nothing to wait for
    }

    [Fact]
    public void ATapNobodyListensToGoesToWhatIsAroundTheGrid()
    {
        var grid = Create();
        var around = 0;
        var card = new SkUiContentView { Content = grid };
        card.Tapped += (_, _) => around++;
        using var surface = Show(card);
        var at = new Point(120, HeaderHeight + 5);
        Tap(card, at);
        Assert.Equal(1, around);

        var cells = 0;
        void Count(object? sender, SkUiDataGridCellEventArgs args) => cells++;
        grid.CellTapped += Count;
        Tap(card, at);
        Assert.Equal((1, 1), (around, cells));
        grid.CellTapped -= Count;
        Tap(card, at);
        Assert.Equal((2, 1), (around, cells));
    }

    [Fact]
    public void AButtonInACellTakesItsTaps()
    {
        var grid = Create();
        var (clicks, cells) = (0, new List<string>());
        grid.Columns[1].CellTemplate = new DataTemplate(() =>
        {
            var button = new SkUiButton { Text = "b" };
            button.Clicked += (_, _) => clicks++;
            return button;
        });
        grid.Columns[2].CellTemplate = new DataTemplate(static () => new SkUiLabel { Text = "l" });
        grid.CellTapped += (_, args) => cells.Add(Name(args.Cell));
        using var surface = Show(grid);
        Tap(grid, new Point(150, HeaderHeight + 20));
        Assert.Equal(1, clicks);
        Assert.Empty(cells);
        Tap(grid, new Point(250, HeaderHeight + 20)); // a view that wants no taps
        Assert.Equal(["0 r0 H2"], cells);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScrollsToACell(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        const double viewport = Height - HeaderHeight;
        void AssertAt(Task scroll, double x, double y)
        {
            Assert.True(scroll.IsCompletedSuccessfully);
            surface.Frame();
            Assert.Equal(x, grid.ColumnLayout.Offset, 0.001);
            Assert.Equal(y, grid.Scroller.ScrollY, 0.001);
        }

        AssertAt(grid.ScrollToAsync(50, grid.Columns[5], animated: false), 200, 51 * RowHeight - viewport); // column 5 ends at the far side
        AssertAt(grid.ScrollToAsync(48, grid.Columns[5], animated: false), 200, 51 * RowHeight - viewport); // in view
        AssertAt(grid.ScrollToAsync(20, grid.Columns[2], animated: false), 100, 20 * RowHeight); // beside the frozen one, at the top
        AssertAt(grid.ScrollToAsync(50, grid.Columns[4], ScrollToPosition.Start, ScrollToPosition.Start, animated: false), 300, 50 * RowHeight);
        AssertAt(grid.ScrollToAsync(50, grid.Columns[4], ScrollToPosition.Center, ScrollToPosition.Center, animated: false), 200, 50 * RowHeight - (viewport - RowHeight) / 2);
        AssertAt(grid.ScrollToAsync(50, grid.Columns[4], ScrollToPosition.End, ScrollToPosition.End, animated: false), 200 - 100, 51 * RowHeight - viewport);
        AssertAt(grid.ScrollToAsync(99, null, ScrollToPosition.Start, animated: false), 100, 100 * RowHeight - viewport); // the end
        AssertAt(grid.ScrollToAsync(0, grid.Columns[0], animated: false), 100, 0); // a frozen one is in view
        AssertAt(grid.ScrollToColumnAsync(grid.Columns[9], animated: false), 600, 0);
        Assert.Equal("0 r0 H9", Name(grid.GetCellAt(new Point(rightToLeft ? 1 : Width - 1, HeaderHeight + 1))));
    }

    [Fact]
    public void AScrollGoesThereAnimatedAndANewerOneCancelsIt()
    {
        var grid = Create();
        using var surface = Show(grid);
        surface.Frame(1000);
        var first = grid.ScrollToAsync(50);
        surface.Frame(1016);
        surface.Frame(1100);
        Assert.False(first.IsCompleted);
        Assert.InRange(grid.Scroller.ScrollY, 1, 51 * RowHeight - 401);
        var second = grid.ScrollToAsync(10, rowPosition: ScrollToPosition.Start);
        Assert.True(first.IsCanceled);
        for (var ms = 1116; ms < 3000; ms += 16)
            surface.Frame(ms);
        Assert.True(second.IsCompletedSuccessfully);
        Assert.Equal(10 * RowHeight, grid.Scroller.ScrollY, 0.001);
    }

    [Fact]
    public void AScrollWaitsForTheLayoutOfWhatJustChanged()
    {
        var grid = Create(rows: 5);
        var items = (ObservableCollection<string>)grid.ItemsSource!;
        for (var index = 5; index < 60; index++)
            items.Add($"r{index}");
        var before = grid.ScrollToAsync(30, grid.Columns[9], ScrollToPosition.Start, animated: false);
        var canceled = before;
        before = grid.ScrollToAsync(40, grid.Columns[9], ScrollToPosition.Start, animated: false);
        Assert.True(canceled.IsCanceled);
        Assert.False(before.IsCompleted);
        using var surface = Show(grid);
        Assert.True(before.IsCompletedSuccessfully);
        Assert.Equal((600, 40 * RowHeight), (grid.ColumnLayout.Offset, grid.Scroller.ScrollY));

        for (var index = 60; index < 200; index++)
            items.Add($"r{index}");
        grid.AddColumn(new SkUiDataGridColumn().SetHeader("new").SetWidth(150));
        var added = grid.ScrollToAsync(199, grid.Columns[^1], animated: false);
        surface.Frame();
        Assert.True(added.IsCompletedSuccessfully);
        Assert.Equal("199 r199 new", Name(grid.GetCellAt(new Point(Width - 1, Height - 1))));

        var gone = grid.ScrollToAsync(150, animated: false);
        Assert.True(gone.IsCompletedSuccessfully);
        items.Add("one more");
        gone = grid.ScrollToAsync(200, animated: false);
        items.Clear(); // the row goes before the layout
        surface.Frame();
        Assert.True(gone.IsCompletedSuccessfully);
        Assert.Equal(0, grid.Scroller.ScrollY);
    }

    [Fact]
    public async Task OnlyOwnRowsAndColumnsCanBeScrolledTo()
    {
        var grid = Create();
        using var surface = Show(grid);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => grid.ScrollToAsync(-1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => grid.ScrollToAsync(100));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => grid.ScrollToAsync(1, rowPosition: (ScrollToPosition)9));
        await Assert.ThrowsAsync<ArgumentException>(() => grid.ScrollToAsync(1, new SkUiDataGridColumn()));
        await Assert.ThrowsAsync<ArgumentException>(() => grid.ScrollToColumnAsync(new SkUiDataGridColumn()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => grid.ScrollToColumnAsync(null!));
        grid.Columns[8].IsVisible = false;
        var hidden = grid.ScrollToColumnAsync(grid.Columns[8], animated: false);
        surface.Frame();
        Assert.True(hidden.IsCompletedSuccessfully);
        Assert.Equal(0, grid.Scroller.ScrollX);
        Assert.Equal((7, -1), (grid.GetRowIndex("r7"), grid.GetRowIndex("other")));
    }

    private static void Group(SkUiDataGrid grid, string text, params int[] columns)
    {
        foreach (var column in columns)
            grid.Columns[column].HeaderGroup = text;
    }

    [Fact]
    public void NeighborsWithTheSameTextShareAHeader()
    {
        var grid = Create(columns: 12, frozen: 1);
        Group(grid, "A", 1, 2, 3);
        Group(grid, "B", 4, 5);
        Group(grid, "A", 7); // not a neighbor of the other ones
        using var surface = Show(grid);
        Assert.Equal([("A", 1, 4), ("B", 4, 6), ("A", 7, 8)], grid.ColumnLayout.Groups.Select(static group => (group.Text, group.First, group.End)));
        Assert.Equal(HeaderHeight + GroupHeight, grid.Scroller.Frame.Y);
        Assert.Equal("A", grid.Header.GroupLabelOf(0)!.Text);
        Assert.Equal("B", grid.Header.GroupLabelOf(1)!.Text);
        // A column of a group is under it, another one as tall as both.
        Assert.Equal(new Rect(0, GroupHeight, ColumnWidth, HeaderHeight - 1), grid.Header.ScrollingCells.CellOf(1)!.Frame);
        Assert.Equal(new Rect(0, 0, ColumnWidth - 1, GroupHeight + HeaderHeight - 1), grid.Header.FrozenCells.CellOf(0)!.Frame);

        grid.Columns[2].IsVisible = false; // the neighbors are others
        grid.Columns[6].HeaderGroup = "B";
        surface.Frame();
        Assert.Equal([("A", 1, 3), ("B", 3, 6), ("A", 6, 7)], grid.ColumnLayout.Groups.Select(static group => (group.Text, group.First, group.End)));
        grid.HeaderGroupHeight = 50;
        surface.Frame();
        Assert.Equal(HeaderHeight + 50, grid.Scroller.Frame.Y);
        foreach (var column in grid.Columns)
            column.HeaderGroup = null;
        surface.Frame();
        Assert.Equal(HeaderHeight, grid.Scroller.Frame.Y);
        Assert.Null(grid.Header.GroupLabelOf(0));
        Assert.Equal(new Rect(0, 0, ColumnWidth, HeaderHeight - 1), grid.Header.ScrollingCells.CellOf(1)!.Frame);
    }

    [Fact]
    public void AGroupIsFrozenAsAWhole()
    {
        var grid = Create(frozen: 2);
        Group(grid, "A", 1, 2);
        using var surface = Show(grid);
        Assert.Equal(3, grid.ColumnLayout.FrozenCount);
        Group(grid, "A", 0);
        Group(grid, "B", 1, 2);
        grid.FrozenColumnCount = 1;
        surface.Frame();
        Assert.Equal(1, grid.ColumnLayout.FrozenCount); // ends between two groups
    }

    /// <summary>Where the drawn text of the header's upper part begins, from the leading side; a group's text is the only dark thing there.</summary>
    private static double? TextStart(SKBitmap bitmap, double from, double to, bool rightToLeft)
    {
        for (var start = (int)from; start < to; start++)
            for (var y = 4; y < GroupHeight - 4; y++)
                if (bitmap.GetPixel(rightToLeft ? Width - 1 - start : start, y).Green < 110)
                    return start;
        return null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTextOfAWideGroupStaysInViewWhileItScrolls(bool rightToLeft)
    {
        var grid = Create(columns: 12);
        grid.GridStyle = SkUiDataGridStyle.Default with { TextColor = Colors.Black, HeaderTextColor = Colors.Black, GridLineColor = Colors.White, FrozenLineColor = Colors.White };
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Group(grid, "Group", 1, 2, 3, 4, 5, 6);
        using var surface = Show(grid);
        var first = Assert.NotNull(TextStart(surface.Bitmap, 100, 400, rightToLeft));
        Assert.InRange(first, 110, 116); // the padding
        foreach (var offset in new double[] { 37, 250, 480 })
        {
            ScrollTo(grid, offset, 0);
            var recorded = surface.RecordedPictures;
            Assert.Equal(first, TextStart(surface.Frame(), 100, 400, rightToLeft));
            if (offset == 37)
                Assert.Equal(recorded, surface.RecordedPictures); // the render thread moves it
        }
        var width = grid.Header.GroupLabelOf(0)!.Frame.Width;
        Assert.InRange(width, 50, 100);
        ScrollTo(grid, 590, 0); // 10 of the group are left: the text goes with its end
        surface.Frame();
        Assert.Null(TextStart(surface.Bitmap, 111, 400, rightToLeft));
        ScrollTo(grid, 0, 0);
        Assert.Equal(first, TextStart(surface.Frame(), 100, 400, rightToLeft));
    }

    [Fact]
    public void GroupsOfManyColumnsHaveLabelsNearTheViewportOnly()
    {
        var grid = Create(columns: 300);
        for (var column = 0; column < 300; column++)
            grid.Columns[column].HeaderGroup = $"G{column / 3}";
        using var surface = Show(grid);
        foreach (var offset in new double[] { 0, 12_345, 29_600, 5_000 })
        {
            ScrollTo(grid, offset, 0);
            surface.Frame();
            var layout = grid.ColumnLayout;
            for (var group = 0; group < layout.Groups.Length; group++)
            {
                var (text, first, end) = layout.Groups[group];
                var isInView = end <= layout.FrozenCount || (layout.StartOf(end) - offset > layout.FrozenWidth && layout.StartOf(first) - offset < Width);
                var label = grid.Header.GroupLabelOf(group);
                if (isInView)
                    Assert.Equal(text, label?.Text);
            }
            Assert.InRange(Enumerable.Range(0, layout.Groups.Length).Count(group => grid.Header.GroupLabelOf(group) is not null), 2, 6);
        }
    }

    [Fact]
    public void AGridOnAPageIsAsTallAsItsRowsAndKeepsOnlyThoseOnScreen()
    {
        var grid = Create(rows: 500);
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 200 }, grid, new SkUiBox { HeightRequest = 200 } } } };
        using var surface = Show(page);
        Assert.Equal(HeaderHeight + 500 * RowHeight, grid.Height);
        foreach (var y in new double[] { 0, 5_000, 20_000 })
        {
            page.ScrollTo(0, y);
            surface.Frame();
            Assert.InRange(grid.Rows.BoundRows.Count, 1, 60);
        }
        ((ObservableCollection<string>)grid.ItemsSource!).Add("r500");
        surface.Frame();
        Assert.Equal(HeaderHeight + 501 * RowHeight, grid.Height);

        // Scrolling to a cell moves the page, and the grid sideways.
        Assert.True(grid.ScrollToAsync(300, grid.Columns[9], ScrollToPosition.Start, animated: false).IsCompletedSuccessfully);
        surface.Frame();
        Assert.Equal((200 + HeaderHeight + 300 * RowHeight, 600), (page.ScrollY, grid.Scroller.ScrollX));
        Assert.True(grid.ScrollToAsync(302, animated: false).IsCompletedSuccessfully);
        surface.Frame();
        Assert.Equal(200 + HeaderHeight + 300 * RowHeight, page.ScrollY); // in view
        grid.ScrollToAsync(0, rowPosition: ScrollToPosition.End, animated: false);
        surface.Frame();
        Assert.Equal(0, page.ScrollY);

        // A cell on the page, scrolled.
        page.ScrollTo(0, 1000);
        surface.Frame();
        var cells = new List<string>();
        grid.CellTapped += (_, args) => cells.Add(Name(args.Cell));
        Tap(page, new Point(20, 10));
        Assert.Equal([$"{(int)((1010 - 200 - HeaderHeight) / RowHeight)} r19 H0"], cells);

        // Rows that just came, before their layout.
        for (var index = 501; index < 700; index++)
            ((ObservableCollection<string>)grid.ItemsSource).Add($"r{index}");
        var last = grid.ScrollToAsync(699, rowPosition: ScrollToPosition.End, animated: false);
        surface.Frame();
        surface.Frame();
        Assert.True(last.IsCompletedSuccessfully);
        Assert.Equal(200 + HeaderHeight + 700 * RowHeight - Height, page.ScrollY, 0.001);
    }

    [Fact]
    public void OverAGridOnAPageDragsAndTheWheelMoveThePageAndSidewaysTheGrid()
    {
        var grid = Create();
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { grid } } };
        using var surface = Show(page);
        var at = new Point(200, 300);
        page.Touch(new(1, SkUiTouchAction.Wheel, at, WheelDelta: -80));
        for (var ms = 0; ms < 1000; ms += 16)
            surface.Frame(ms);
        Assert.Equal((80, 0, 0), (page.ScrollY, grid.Scroller.ScrollX, grid.Scroller.ScrollY));

        void Drag(double dx, double dy, double start)
        {
            page.Touch(new(2, SkUiTouchAction.Pressed, at, TimeSpan.FromMilliseconds(start)));
            for (var step = 1; step <= 10; step++)
                page.Touch(new(2, SkUiTouchAction.Moved, new Point(at.X + dx * step / 10, at.Y + dy * step / 10), TimeSpan.FromMilliseconds(start + step * 40)));
            page.Touch(new(2, SkUiTouchAction.Moved, new Point(at.X + dx, at.Y + dy), TimeSpan.FromMilliseconds(start + 900)));
            page.Touch(new(2, SkUiTouchAction.Released, new Point(at.X + dx, at.Y + dy), TimeSpan.FromMilliseconds(start + 1000)));
            surface.Frame(start + 1100);
        }

        Drag(0, -100, 2000);
        Assert.Equal((180, 0), (page.ScrollY, grid.Scroller.ScrollX));
        Drag(-100, 0, 4000);
        Assert.Equal((180, 100), (page.ScrollY, grid.Scroller.ScrollX));
    }

    [Fact]
    public void AGridInACornerIsAsTallAsItsRowsUpToALimit()
    {
        var grid = Create(rows: 3);
        grid.VerticalOptions = LayoutOptions.Start;
        grid.MaximumHeightRequest = 200;
        using var surface = Show(new SkUiGrid { Children = { grid } });
        Assert.Equal(HeaderHeight + 3 * RowHeight, grid.Height);
        for (var index = 3; index < 30; index++)
            ((ObservableCollection<string>)grid.ItemsSource!).Add($"r{index}");
        surface.Frame();
        Assert.Equal(200, grid.Height);
        grid.ScrollToAsync(29, animated: false); // it scrolls by itself now
        surface.Frame();
        Assert.Equal(30 * RowHeight - (200 - HeaderHeight), grid.Scroller.ScrollY, 0.001);
    }

    [Fact]
    public void ValuesThatCannotBeAreRefused()
    {
        var grid = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetHeaderGroupHeight(0));
        grid.HeaderGroupHeight = double.NaN; // ignored with a warning
        Assert.Equal(GroupHeight, grid.HeaderGroupHeight);
    }

    [Fact]
    public async Task WhatWaitsForAScrollDoesNotRunInsideTheNextOne()
    {
        var grid = Create();
        var thread = Environment.CurrentManagedThreadId;
        var first = grid.ScrollToAsync(5);
        var (isInNext, ranInNext) = (false, false);
        var after = first.ContinueWith(_ => ranInNext = Volatile.Read(ref isInNext) && Environment.CurrentManagedThreadId == thread, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        Volatile.Write(ref isInNext, true);
        var second = grid.ScrollToAsync(9);
        Volatile.Write(ref isInNext, false);
        Assert.True(first.IsCanceled);
        using (Show(grid))
            Assert.True(SpinWait.SpinUntil(() => second.IsCompleted, TimeSpan.FromSeconds(10)));
        await after;
        Assert.False(ranInNext); // it could scroll too, and the two would mix
    }

    private sealed class Plain
    {
        public string Name { get; set; } = "";
    }

    private static (SkUiDataGrid Grid, List<SkUiLabel> Views) CreateTemplated(System.Collections.IEnumerable items)
    {
        var views = new List<SkUiLabel>();
        var grid = Create(columns: 10, frozen: 1);
        foreach (var column in grid.Columns)
            column.SetValue(static item => ((Plain)item).Name).SetCellTemplate(new DataTemplate(() =>
            {
                var label = new SkUiLabel();
                label.SetBinding(SkUiLabel.TextProperty, nameof(Plain.Name));
                views.Add(label);
                return label;
            }));
        grid.ItemsSource = items;
        return (grid, views);
    }

    private static string? TextAt(SkUiDataGrid grid, int row) => ((SkUiLabel)((SkUiDataGridRowView)grid.Rows.GetRealizedView(row)!).FrozenViews!.ViewOf(0)!).Text;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshReadsTheItemsOfTemplatesAgain(bool sorts)
    {
        var items = new List<Plain> { new() { Name = "a" }, new() { Name = "b" } };
        var (grid, _) = CreateTemplated(items);
        if (sorts)
            grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[1]));
        using var surface = Show(grid);
        items[0].Name = "x"; // an item without events
        Assert.Equal("a", TextAt(grid, 0));
        grid.Refresh();
        surface.Frame();
        Assert.Equal(sorts ? ("b", "x") : ("x", "b"), (TextAt(grid, 0), TextAt(grid, 1)));
    }

    [Fact]
    public void ViewsOfTemplatesLetGoOfItemsThatAreGone()
    {
        var items = new ObservableCollection<Plain>(Enumerable.Range(0, 100).Select(static index => new Plain { Name = $"r{index}" }));
        var (grid, views) = CreateTemplated(items);
        using var surface = Show(grid);
        foreach (var (x, y) in new[] { (0d, 1200d), (500, 1200), (0, 0), (500, 0) }) // views wait for a row, and in a row for a column
        {
            ScrollTo(grid, x, y);
            surface.Frame();
        }
        var gone = items.Take(40).ToHashSet<object>();
        for (var count = gone.Count; count > 0; count--)
            items.RemoveAt(0);
        Assert.DoesNotContain(views, view => view.BindingContext is { } item && gone.Contains(item));
        surface.Frame();
        Assert.Equal("r40", TextAt(grid, 0));
        items.Clear();
        Assert.All(views, static view => Assert.Null(view.BindingContext));
        grid.ItemsSource = new List<Plain> { new() { Name = "new" } };
        surface.Frame();
        Assert.Equal("new", TextAt(grid, 0));
        grid.ItemsSource = null;
        Assert.All(views, static view => Assert.Null(view.BindingContext));
    }

    [Fact]
    public void AFailingTemplateLeavesTheRowUsable()
    {
        var grid = Create(columns: 3);
        var fails = false;
        grid.Columns[1].CellTemplate = new DataTemplate(static () => new SkUiLabel { Text = "l" });
        using var surface = Show(grid);
        var views = ((SkUiDataGridRowView)grid.Rows.GetRealizedView(0)!).ScrollingViews!;
        fails = true;
        Assert.ThrowsAny<Exception>(() =>
        {
            grid.Columns[2].CellTemplate = new DataTemplate(() => fails ? throw new NotSupportedException() : new SkUiLabel());
            surface.Frame();
        });
        Assert.Throws<InvalidOperationException>(views.EndUpdating); // no update is open any more
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeaderTellsThatItWasTappedAfterItSorted(bool rightToLeft)
    {
        var grid = Create(frozen: 1);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        grid.Columns[4].CanSort = false;
        grid.Columns[5].HeaderGroup = "Group";
        var log = new List<string>();
        grid.Sorting += (_, args) => args.Cancel = args.Column.Header == "H0";
        grid.HeaderTapped += (sender, args) =>
        {
            Assert.Same(grid, sender);
            log.Add($"{args.Column.Header} {args.Column.SortDirection} at {args.Position.X:F0} {args.Position.Y:F0}");
        };
        grid.HeaderTappedCommand = new Command<SkUiDataGridColumn>(column => log.Add($"command {column.Header}"), static column => column.Header != "H4");
        grid.CellTapped += (_, _) => log.Add("cell");
        using var surface = Show(new SkUiContentView { Padding = new Thickness(0, 10, 0, 0), Content = grid }); // places are the grid's
        ScrollTo(grid, 200, 0); // H0, H3, H4, H5
        surface.Frame();
        foreach (var x in new[] { 20, 120, 220, 320 })
            Tap(surface.Root, new Point(rightToLeft ? Width - x : x, 10 + GroupHeight + 8));
        Tap(surface.Root, new Point(rightToLeft ? Width - 320 : 320, 15)); // the group's header
        string At(int x) => $"at {(rightToLeft ? Width - x : x)} {GroupHeight + 8}";
        Assert.Equal([$"H0 None {At(20)}", "command H0", $"H3 Ascending {At(120)}", "command H3", $"H4 None {At(220)}", $"H5 Ascending {At(320)}", "command H5"], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeadersTakeTapsOnlyForSomeone(bool byCommand)
    {
        var grid = Create().SetSortMode(SkUiDataGridSortMode.None);
        var (taps, around) = (0, 0);
        var root = new SkUiContentView { Content = grid };
        var tap = new SkUiTapGestureRecognizer();
        tap.Tapped += (_, _) => around++;
        root.Gestures.Add(tap);
        using var surface = Show(root);
        void Count(object? sender, SkUiDataGridHeaderEventArgs args) => taps++;
        Tap(root, new Point(120, 20));
        Assert.Equal((0, 1), (taps, around)); // for what is around the grid
        if (byCommand)
            grid.SetHeaderTappedCommand(new Command(() => taps++));
        else
            grid.HeaderTapped += Count;
        Tap(root, new Point(120, 20));
        Assert.Equal((1, 1, SkUiDataGridSortDirection.None), (taps, around, grid.Columns[1].SortDirection));
        if (byCommand)
            grid.HeaderTappedCommand = null;
        else
            grid.HeaderTapped -= Count;
        Tap(root, new Point(120, 20));
        Assert.Equal((1, 2), (taps, around));
    }

    [Fact]
    public void AHeaderTellsOfItsTapAlsoWhenSortingRemovedTheColumn()
    {
        var grid = Create();
        var column = grid.Columns[1];
        var tapped = new List<SkUiDataGridColumn>();
        grid.Sorting += (_, args) => grid.Columns.Remove(args.Column);
        grid.HeaderTapped += (_, args) => tapped.Add(args.Column);
        using var surface = Show(grid);
        Tap(grid, new Point(120, 20));
        Assert.Equal([column], tapped);
    }
}
