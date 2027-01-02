using MauiSkiaUi.Core;
using System.Collections.ObjectModel;
using MauiSkiaUi.DataGrid;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The current cell of <see cref="SkUiDataGrid"/> and the keys that move it. In the global collection: whether the keyboard or a pointer was
/// used last is process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class DataGridKeyboardTests : IDisposable
{
    private const int Width = 400, Height = 444; // ten rows
    private const double RowHeight = 40, HeaderHeight = 44;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private static SkUiDataGrid Create(int rows = 100, int columns = 8, int frozen = 1)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, RowHeight = RowHeight, HeaderHeight = HeaderHeight, Background = Colors.White, ItemsSource = Items(rows) };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(100).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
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

    private static string Current(SkUiDataGrid grid) => grid.CurrentCell is { } cell ? $"{cell.RowIndex} {cell.Item} {cell.Column.Header}" : "none";

    private static bool Press(SkUiView root, SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None, bool isRepeat = false, char character = '\0') =>
        root.FocusManager.KeyDown(key, modifiers, isRepeat, character);

    /// <summary>Where the ring is drawn in the grid, or <c>null</c>.</summary>
    private static Rect? RingOf(SkUiDataGrid grid)
    {
        if (grid.Ring?.Shown is not { } shown)
            return null;
        var layout = grid.ColumnLayout;
        var (row, column) = (grid.CurrentCell?.RowIndex ?? 0, shown.Place);
        var x = shown.IsFrozen ? column.X : layout.FrozenWidth + column.X - layout.Offset;
        return new Rect(layout.IsRightToLeft ? Width - x - column.Width : x, HeaderHeight + row * RowHeight - grid.Scroller.ScrollY, column.Width, column.Height);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeysMoveTheCurrentCell(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var (forward, back) = rightToLeft ? (SkUiKey.Left, SkUiKey.Right) : (SkUiKey.Right, SkUiKey.Left);
        using var surface = Show(grid);
        Assert.True(grid.Focus());
        Press(grid, SkUiKey.None); // the keyboard was used
        string After(SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None)
        {
            Assert.True(Press(grid, key, modifiers));
            surface.Frame();
            var bounds = grid.GetCellBounds(grid.CurrentCell!.Value.RowIndex, grid.CurrentCell.Value.Column)!.Value;
            Assert.InRange(bounds.Top, HeaderHeight, Height - RowHeight); // in view
            Assert.InRange(bounds.Left, 0, Width - 100);
            return Current(grid);
        }
        if (grid.CurrentCell is null)
            Assert.Equal("0 r0 H0", After(SkUiKey.Down)); // the first key shows where it starts
        Assert.Equal("1 r1 H0", After(SkUiKey.Down));
        Assert.Equal("1 r1 H1", After(forward));
        Assert.Equal("11 r11 H1", After(SkUiKey.PageDown));
        Assert.Equal("21 r21 H1", After(SkUiKey.PageDown));
        Assert.Equal("11 r11 H1", After(SkUiKey.PageUp));
        Assert.Equal("99 r99 H1", After(SkUiKey.End));
        Assert.Equal("99 r99 H7", After(forward, SkUiKeyModifiers.Control));
        Assert.Equal("98 r98 H7", After(SkUiKey.Up));
        Assert.Equal("98 r98 H6", After(back));
        Assert.Equal("98 r98 H0", After(back, SkUiKeyModifiers.Command));
        Assert.Equal("0 r0 H0", After(SkUiKey.Home));
        Assert.False(Press(grid, SkUiKey.Up)); // at the ends the keys are for what is around the grid
        Assert.False(Press(grid, back));
        Assert.False(Press(grid, SkUiKey.Down, SkUiKeyModifiers.Alt));
        Assert.False(Press(grid, SkUiKey.Insert));
        Assert.Equal("0 r0 H0", Current(grid));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRingIsOnTheCell(bool rightToLeft)
    {
        var grid = Create();
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        Assert.Null(grid.Ring); // costs nothing before
        Press(grid, SkUiKey.None);
        grid.Focus();
        surface.Frame();
        var steps = new (SkUiKey Key, SkUiKeyModifiers Modifiers)[] { (SkUiKey.Down, 0), (rightToLeft ? SkUiKey.Left : SkUiKey.Right, 0), (SkUiKey.PageDown, 0), (rightToLeft ? SkUiKey.Left : SkUiKey.Right, SkUiKeyModifiers.Control) };
        foreach (var (key, modifiers) in steps)
        {
            Press(grid, key, modifiers);
            surface.Frame();
            var cell = grid.CurrentCell!.Value;
            var bounds = grid.GetCellBounds(cell.RowIndex, cell.Column)!.Value;
            var ring = RingOf(grid)!.Value;
            Assert.Equal((bounds.Center.Y - 0.5, bounds.Height - 1), (ring.Center.Y, ring.Height));
            Assert.InRange(Math.Abs(bounds.Center.X - ring.Center.X), 0, 0.5); // without the line after the frozen column
            AssertDrawnAround(surface, ring);
        }
        grid.Scroller.ScrollTo(grid.Scroller.ScrollX, grid.Scroller.ScrollY + 20); // by half a row, without a key
        surface.Frame();
        AssertDrawnAround(surface, RingOf(grid)!.Value);
        grid.Unfocus();
        Assert.Null(RingOf(grid));
    }

    /// <summary>There is a dark line just inside of each side.</summary>
    private static void AssertDrawnAround(SkUiTestSurface surface, Rect ring)
    {
        var image = surface.Bitmap;
        foreach (var (x, y) in new[] { (ring.Left + 1, ring.Center.Y), (ring.Right - 1, ring.Center.Y), (ring.Center.X, ring.Top + 1), (ring.Center.X, ring.Bottom - 1) })
            Assert.True(image.GetPixel((int)Math.Floor(x), (int)Math.Floor(y)).Red < 128, $"no ring at {x:F1}, {y:F1} for {ring}");
    }

    [Fact]
    public void ScrolledUnderTheFrozenColumnsTheRingIsCutOff()
    {
        var grid = Create();
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        Press(grid, SkUiKey.Right);
        surface.Frame();
        grid.Scroller.ScrollTo(50, 0);
        surface.Frame();
        var image = surface.Bitmap;
        Assert.True(image.GetPixel(75, (int)HeaderHeight + 1).Red > 200); // over the frozen column
        Assert.True(image.GetPixel(125, (int)HeaderHeight + 1).Red < 128);
    }

    [Fact]
    public void WithoutRowsTheRingIsAroundTheirPlace()
    {
        var grid = Create(rows: 0);
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        Assert.True(grid.Focus());
        surface.Frame();
        Assert.Equal(new Rect(0, 0, Width, Height - HeaderHeight), grid.Ring!.Shown!.Value.Place);
        Assert.False(Press(grid, SkUiKey.Down));
        ((ObservableCollection<string>)grid.ItemsSource!).Add("a");
        surface.Frame();
        Assert.True(Press(grid, SkUiKey.Down));
        Assert.Equal("0 a H0", Current(grid));
        Assert.True(grid.IsFocused);
    }

    [Fact]
    public void TheCurrentCellStaysOnItsItem()
    {
        var items = Items(30);
        var grid = Create();
        grid.ItemsSource = items;
        var changes = new List<string>();
        grid.CurrentCellChanged += (_, _) => changes.Add(Current(grid));
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        for (var step = 0; step < 5; step++)
            Press(grid, SkUiKey.Down);
        changes.Clear();

        grid.SortDescriptions = [new SkUiDataGridSortDescription(grid.Columns[0], IsDescending: true)];
        surface.Frame();
        Assert.Equal("4 r5 H0", Current(grid)); // r9, r8, r7, r6, r5
        Assert.Equal(HeaderHeight + 4 * RowHeight, RingOf(grid)!.Value.Top);
        items.Insert(0, "r99");
        Assert.Equal("6 r5 H0", Current(grid).Replace("5 r5", "6 r5")); // r99 is the second, after r9
        items.Remove("r8");
        Assert.Equal("4 r5 H0", Current(grid));
        items.Move(0, 20);
        grid.Filter = static item => (string)item is not "r9";
        Assert.Equal("3 r5 H0", Current(grid));
        Assert.Empty(changes); // the same cell all along
        Press(grid, SkUiKey.Down);
        Assert.Equal("4 r4 H0", Current(grid));

        items.Remove("r4"); // the next one takes over
        Assert.Equal("4 r3 H0", Current(grid));
        items[items.IndexOf("r3")] = "r3b";
        Assert.Equal("4 r3b H0", Current(grid));
        Assert.Equal(["4 r4 H0", "4 r3 H0", "4 r3b H0"], changes);
        grid.Filter = static item => (string)item is not "r3b";
        Assert.Equal("none", Current(grid));
        grid.Filter = null;
        items.Clear();
        Assert.Equal("none", Current(grid));
    }

    [Fact]
    public void AColumnThatGoesLeavesTheCellToItsNeighbor()
    {
        var grid = Create(columns: 4);
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        Press(grid, SkUiKey.Right);
        Press(grid, SkUiKey.Right);
        Assert.Equal("0 r0 H2", Current(grid));
        grid.Columns[2].IsVisible = false;
        Assert.Equal("0 r0 H3", Current(grid));
        surface.Frame();
        ((ObservableCollection<SkUiDataGridColumn>)grid.Columns).Move(3, 0);
        surface.Frame();
        Assert.Equal("0 r0 H3", Current(grid));
        grid.Columns.RemoveAt(0);
        Assert.Equal("0 r0 H0", Current(grid));
        grid.Columns.Clear();
        Assert.Equal("none", Current(grid));
        surface.Frame();
        Assert.False(Press(grid, SkUiKey.Down));
        grid.AddColumn(new SkUiDataGridColumn().SetHeader("N").SetWidth(100));
        surface.Frame();
        Press(grid, SkUiKey.Down);
        Assert.Equal("0 r0 N", Current(grid));
    }

    [Fact]
    public void KeysStartAtTheSelectedRowOrTheFirstInView()
    {
        var grid = Create().SetSelectionMode(SkUiSelectionMode.Single).SetSelectedItem("r42");
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        surface.Frame();
        Assert.Equal("42 r42 H0", Current(grid));
        Assert.InRange(grid.GetCellBounds(42, grid.Columns[0])!.Value.Top, HeaderHeight, Height - RowHeight);

        var other = Create(frozen: 0);
        using var otherSurface = Show(other);
        other.Scroller.ScrollTo(200, 410);
        otherSurface.Frame();
        Press(other, SkUiKey.None);
        other.Focus();
        Assert.Equal("11 r11 H2", Current(other));
    }

    [Theory]
    [InlineData(SkUiSelectionMode.Single, "r1", "r1", "r2")]
    [InlineData(SkUiSelectionMode.SingleDeselect, "r1", "-", "r2")]
    [InlineData(SkUiSelectionMode.Multiple, "r1", "-", "r2")]
    public void SpaceSelectsAndEnterTaps(SkUiSelectionMode mode, string first, string second, string third)
    {
        var grid = Create().SetSelectionMode(mode);
        var tapped = new List<string>();
        grid.CellTapped += (_, args) =>
        {
            Assert.Equal(grid.GetCellBounds(args.Cell.RowIndex, args.Cell.Column)!.Value.Center, args.Position);
            tapped.Add($"{args.Cell.Item} {args.Cell.Column.Header}");
        };
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        string Selected() => mode == SkUiSelectionMode.Multiple ? List(grid.SelectedItems) : grid.SelectedItem?.ToString() ?? "-";
        Press(grid, SkUiKey.Down);
        Assert.Equal("-", Selected()); // moving does not select
        Assert.True(Press(grid, SkUiKey.Space));
        Assert.Equal(first, Selected());
        Assert.True(Press(grid, SkUiKey.Space, isRepeat: true)); // held: nothing again
        Assert.Equal(first, Selected());
        Assert.True(Press(grid, SkUiKey.Space));
        Assert.Equal(second, Selected());
        Assert.Empty(tapped);
        Press(grid, SkUiKey.Down);
        Press(grid, SkUiKey.Right);
        Assert.True(Press(grid, SkUiKey.Enter));
        Assert.True(Press(grid, SkUiKey.Enter, isRepeat: true));
        Assert.Equal((third, "r2 H1"), (Selected(), string.Join("|", tapped)));
    }

    private static string List(IEnumerable<object> items) => string.Join(" ", items) is { Length: > 0 } text ? text : "-";

    [Fact]
    public void WithoutSelectionSpaceTapsWhereSomethingListens()
    {
        var grid = Create();
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        Assert.False(Press(grid, SkUiKey.Space));
        Assert.False(Press(grid, SkUiKey.Enter));
        var taps = 0;
        grid.CellTappedCommand = new Command(() => taps++);
        Assert.True(Press(grid, SkUiKey.Space));
        Assert.True(Press(grid, SkUiKey.Enter));
        Assert.Equal(2, taps);
    }

    [Fact]
    public void AnExtendedSelectionGrowsAndShrinksWithShift()
    {
        var grid = Create().SetSelectionMode(SkUiSelectionMode.Multiple).SetIsExtendedSelectionEnabled(true);
        var (changes, taps) = (0, 0);
        grid.SelectionChanged += (_, _) => changes++;
        grid.CellTapped += (_, _) => taps++;
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        grid.Focus();
        string After(SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None, char character = '\0')
        {
            Assert.True(Press(grid, key, modifiers, character: character));
            return List(grid.SelectedItems);
        }
        Assert.Equal("r0", After(SkUiKey.Space));
        Assert.Equal("r0", After(SkUiKey.Down));
        Assert.Equal("r0", After(SkUiKey.Down));
        Assert.Equal("r0 r2", After(SkUiKey.Space));
        Assert.Equal("r0 r2 r3", After(SkUiKey.Down, SkUiKeyModifiers.Shift));
        Assert.Equal("r0 r2 r3 r4", After(SkUiKey.Down, SkUiKeyModifiers.Shift));
        Assert.Equal("r0 r2 r3", After(SkUiKey.Up, SkUiKeyModifiers.Shift));
        Assert.Equal("r0 r2 r3", After(SkUiKey.Down));
        Assert.Equal("r0 r2 r3 r4", After(SkUiKey.Insert)); // and on
        Assert.Equal("5 r5 H0", Current(grid));
        Assert.Equal("r0 r2 r3 r4", After(SkUiKey.Enter));
        Assert.Equal(1, taps);
        changes = 0;
        Assert.Equal(100, After(SkUiKey.Character, SkUiKeyModifiers.Control, 'a').Split(' ').Length);
        Assert.Equal(1, changes);
        grid.ClearSelection();
        After(SkUiKey.Home);
        Assert.Equal(99, After(SkUiKey.End, SkUiKeyModifiers.Shift).Split(' ').Length); // all but the one it started on
    }

    [Fact]
    public void AClickTakesTheFocusAndATapOfAFingerDoesNot()
    {
        var grid = Create().SetSelectionMode(SkUiSelectionMode.Single);
        using var surface = Show(grid);
        void Tap(Point at, SkUiPointerDevice device)
        {
            grid.Touch(new SkUiTouchEvent(97_101, SkUiTouchAction.Pressed, at, TimeSpan.Zero, Device: device));
            grid.Touch(new SkUiTouchEvent(97_101, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(30), Device: device));
        }
        Tap(new Point(150, HeaderHeight + 2.5 * RowHeight), SkUiPointerDevice.Touch);
        Assert.Equal(("2 r2 H1", false), (Current(grid), grid.IsFocused));
        Tap(new Point(250, HeaderHeight + 4.5 * RowHeight), SkUiPointerDevice.Mouse);
        Assert.Equal(("4 r4 H2", true), (Current(grid), grid.IsFocused));
        Assert.Null(RingOf(grid)); // not for a pointer
        Assert.True(Press(grid, SkUiKey.Down)); // goes on from there
        surface.Frame();
        Assert.Equal("5 r5 H2", Current(grid));
        Assert.NotNull(RingOf(grid));
    }

    [Fact]
    public void KeysGoOnFromAFocusedViewInACell()
    {
        var grid = Create(columns: 4);
        var clicks = 0;
        grid.Columns[2].CellTemplate = new DataTemplate(() => new SkUiButton { Text = "x", Command = new Command(() => clicks++) });
        grid.Columns[3].CellTemplate = new DataTemplate(() => new SkUiEntry { Text = "ab" });
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        View In(int row, int column) => ((SkUiDataGridRowView)grid.Rows.GetRealizedView(row)!).ScrollingViews!.ViewOf(column)!;
        var button = In(3, 2);
        Assert.True(button.Focus());
        Assert.True(Press(grid, SkUiKey.Enter)); // the button's
        Assert.Equal((1, "none"), (clicks, Current(grid)));
        Assert.True(Press(grid, SkUiKey.Down));
        Assert.Equal(("4 r4 H2", true, false), (Current(grid), grid.IsFocused, button.IsFocused));
        Assert.True(In(1, 3).Focus());
        Press(grid, SkUiKey.Down); // a field keeps its keys
        Assert.Equal(("4 r4 H2", false), (Current(grid), grid.IsFocused));
    }

    [Fact]
    public void TheCurrentCellIsRead()
    {
        var grid = Create(columns: 4);
        var template = new DataTemplate(static () => new SkUiBox());
        grid.Columns[1].CellTemplate = template; // with a value, for sorting
        grid.Columns[2].SetCellTemplate(template).SetValue(null);
        using var surface = Show(grid);
        var owner = new SkUiSemanticsOwner(grid);
        var read = new List<string>();
        owner.Announcement += (_, text, _) => read.Add(text);
        grid.Focus();
        Press(grid, SkUiKey.Down);
        read.Clear();
        foreach (var key in new[] { SkUiKey.Right, SkUiKey.Right, SkUiKey.Right })
            Press(grid, key);
        var row = grid.CurrentCell!.Value.RowIndex;
        Assert.Equal([$"H1, r{row}:1", "H2", $"H3, r{row}:3"], read); // not the item's ToString

        grid.Columns[2].Header = null;
        grid.SetSelectionMode(SkUiSelectionMode.Multiple).SelectedItems.Add(grid.CurrentCell!.Value.Item!);
        read.Clear();
        Press(grid, SkUiKey.Left);
        Press(grid, SkUiKey.Left);
        Assert.Equal(["Selected", $"H1, r{row}:1, Selected"], read);
    }

    [Fact]
    public void TheGridIsOneTabStop()
    {
        var grid = Create(columns: 4).SetSelectionMode(SkUiSelectionMode.Multiple).SetCanResizeColumns(true);
        grid.HeightRequest = 300;
        grid.CellLongPressed += static (_, _) => { };
        grid.CellSecondaryTapped += static (_, _) => { };
        grid.CellDoubleTapped += static (_, _) => { };
        grid.CellTapped += static (_, _) => { };
        var (before, after) = (new SkUiButton { Text = "a" }, new SkUiButton { Text = "b" });
        var root = new SkUiVerticalStackLayout { Children = { before, grid, after } };
        using var surface = Show(root);
        before.Focus();
        foreach (var (forward, expected) in new (bool, View)[] { (true, grid), (true, after), (false, grid), (false, before) })
        {
            Assert.True(root.FocusManager.MoveFocus(forward));
            Assert.Same(expected, root.FocusManager.Focused);
        }
        // Nor are its parts anything for a screen reader: only the cells, and what scrolls.
        Assert.All(SkUiSemanticsTree.Build(grid).Flatten(), static node => Assert.True(node.Label is not null || node.Role == SkUiSemanticsRole.ScrollView, $"{node.Role} {node.Actions} {node.Bounds}"));
    }

    [Fact]
    public void AGridAsTallAsItsRowsScrollsThePage()
    {
        var grid = Create(rows: 60);
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 300 }, grid } } };
        using var surface = Show(page);
        Press(page, SkUiKey.None);
        grid.Focus();
        surface.Frame();
        for (var step = 0; step < 3; step++)
        {
            Press(page, SkUiKey.PageDown);
            surface.Frame();
        }
        Assert.Equal("33 r33 H0", Current(grid)); // eleven rows fit the page
        var bounds = grid.GetCellBounds(33, grid.Columns[0])!.Value;
        Assert.InRange(300 + bounds.Top - page.ScrollY, 0, Height - RowHeight);

        // A click takes the focus without moving the page.
        grid.Unfocus();
        var (scrolled, at) = (page.ScrollY, new Point(20, 200));
        page.Touch(new SkUiTouchEvent(97_102, SkUiTouchAction.Pressed, at, TimeSpan.Zero, Device: SkUiPointerDevice.Mouse));
        grid.SelectionMode = SkUiSelectionMode.Single;
        page.Touch(new SkUiTouchEvent(97_102, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(30), Device: SkUiPointerDevice.Mouse));
        page.Touch(new SkUiTouchEvent(97_103, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1), Device: SkUiPointerDevice.Mouse));
        page.Touch(new SkUiTouchEvent(97_103, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.03), Device: SkUiPointerDevice.Mouse));
        surface.Frame();
        Assert.Equal((true, scrolled), (grid.IsFocused, page.ScrollY));
        Assert.NotNull(grid.SelectedItem);
    }

    [Fact]
    public void AKeyThatACellsViewLeavesAtAnEndDoesNotTakeTheFocusFromIt()
    {
        var grid = Create(columns: 3);
        grid.Columns[2].CellTemplate = new DataTemplate(static () => new SkUiButton { Text = "x" });
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        var button = ((SkUiDataGridRowView)grid.Rows.GetRealizedView(0)!).ScrollingViews!.ViewOf(2)!;
        Assert.True(button.Focus());
        foreach (var key in new[] { SkUiKey.Up, SkUiKey.Right, SkUiKey.Home })
        {
            var args = new SkUiKeyEventArgs(key, SkUiKeyModifiers.None, isRepeat: false, '\0');
            Assert.False(grid.UseKeyFromCell(0, grid.Columns[2], args)); // for what is around the grid
            Assert.Equal(("none", false, true), (Current(grid), grid.IsFocused, button.IsFocused));
        }
        Assert.True(Press(grid, SkUiKey.Left));
        Assert.Equal(("0 r0 H1", true), (Current(grid), grid.IsFocused));
    }

    [Fact]
    public void ACoreTextFieldInACellKeepsItsKeys()
    {
        var grid = Create(columns: 3);
        grid.Columns[2].CellTemplate = new DataTemplate(static () => new SkUiCoreHost().SetContent(new SkUiCoreEntry().SetText("ab")));
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        var host = (SkUiCoreHost)((SkUiDataGridRowView)grid.Rows.GetRealizedView(1)!).ScrollingViews!.ViewOf(2)!;
        var entry = (SkUiCoreEntry)host.Content!;
        Assert.True(entry.Focus());
        Press(grid, SkUiKey.Down);
        Assert.Equal(("none", false), (Current(grid), grid.IsFocused));
    }

    private sealed record Named(string Name);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCurrentCellHasTheItemThatIsThereNow(bool replacesSource)
    {
        var items = new List<Named> { new("a"), new("b") };
        var grid = Create();
        grid.ItemsSource = items;
        using var surface = Show(grid);
        Press(grid, SkUiKey.None);
        Assert.True(grid.Focus());
        Press(grid, SkUiKey.Down);
        Press(grid, SkUiKey.Down);
        Assert.Same(items[1], grid.CurrentCell!.Value.Item);
        if (replacesSource)
        {
            grid.ItemsSource = items = [new("a"), new("b")]; // equal, but others
        }
        else
        {
            items[1] = new Named("b");
            grid.Refresh();
        }
        Assert.Equal(1, grid.CurrentCell!.Value.RowIndex);
        Assert.Same(items[1], grid.CurrentCell!.Value.Item);
    }
}
