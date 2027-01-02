using System.Collections.ObjectModel;
using System.ComponentModel;
using MauiSkiaUi.DataGrid;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Selected rows of <see cref="SkUiDataGrid"/>: by taps, clicks with modifier keys and code, through sorting, filters and changes of the items.</summary>
public sealed class DataGridSelectionTests : IDisposable
{
    private const int Width = 400, Height = 444;
    private const double RowHeight = 40, HeaderHeight = 44;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private readonly List<string> _log = [];
    private TimeSpan _time;

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private SkUiDataGrid Create(SkUiSelectionMode mode, int rows = 100, bool extended = false)
    {
        var grid = new SkUiDataGrid { RowHeight = RowHeight, HeaderHeight = HeaderHeight, Background = Colors.White, ItemsSource = Items(rows), SelectionMode = mode, IsExtendedSelectionEnabled = extended };
        for (var column = 0; column < 4; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(100).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
        grid.SelectionChanged += (_, args) => _log.Add($"{List(args.PreviousSelection)} > {List(args.CurrentSelection)}");
        return grid;
    }

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(static index => $"r{index}")];

    private static string List(IEnumerable<object> items) => string.Join(" ", items) is { Length: > 0 } text ? text : "-";

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    private void Tap(SkUiView root, int row, SkUiPointerDevice device = SkUiPointerDevice.Touch, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None, double pause = 2)
    {
        var at = new Point(20, HeaderHeight + (row + 0.5) * RowHeight);
        root.Touch(new SkUiTouchEvent(97_001, SkUiTouchAction.Pressed, at, _time, Device: device) { Modifiers = modifiers });
        root.Touch(new SkUiTouchEvent(97_001, SkUiTouchAction.Released, at, _time + TimeSpan.FromMilliseconds(30), Device: device) { Modifiers = modifiers });
        _time += TimeSpan.FromSeconds(pause);
    }

    private void Click(SkUiView root, int row, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None) => Tap(root, row, SkUiPointerDevice.Mouse, modifiers);

    /// <summary>The items of the rows that are drawn as selected.</summary>
    private static string Drawn(SkUiDataGrid grid) => List(grid.Rows.BoundRows.Where(static row => row.Overlay is not null).OrderBy(static row => row.Index).Select(static row => row.Item!));

    [Fact]
    public void WithoutAModeNothingIsSelected()
    {
        var grid = Create(SkUiSelectionMode.None);
        using var surface = Show(grid);
        Assert.Empty(grid.Rows.Gestures); // a tap is for what is around the grid
        Tap(grid, 1);
        grid.SelectAll();
        grid.UpdateSelectedItems(["r1"]);
        Assert.Null(grid.SelectedItem);
        Assert.Empty(grid.SelectedItems);
        Assert.Equal("-", Drawn(grid));
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(SkUiSelectionMode.Single, "- > r1|r1 > r3", "r3")]
    [InlineData(SkUiSelectionMode.SingleDeselect, "- > r1|r1 > r3|r3 > -", "-")]
    [InlineData(SkUiSelectionMode.Multiple, "- > r1|r1 > r1 r3|r1 r3 > r1", "r1")]
    public void TapsSelect(SkUiSelectionMode mode, string changes, string selected)
    {
        var grid = Create(mode);
        using var surface = Show(grid);
        foreach (var row in new[] { 1, 3, 3 })
            Tap(grid, row);
        Assert.Equal(changes.Split('|'), _log);
        Assert.Equal(selected, Drawn(grid));
        Assert.Equal(selected, mode == SkUiSelectionMode.Multiple ? List(grid.SelectedItems) : List(grid.SelectedItem is { } item ? [item] : []));
    }

    [Fact]
    public void ATapSelectsBeforeTheCellIsTapped()
    {
        var grid = Create(SkUiSelectionMode.Single);
        grid.SelectionChangedCommand = new Command<object>(parameter => _log.Add($"command {parameter}"));
        grid.SelectionChangedCommandParameter = "p";
        grid.CellTapped += (_, args) => _log.Add($"tapped {args.Cell.Item}");
        grid.SelectionChanged += (_, _) => ((ObservableCollection<string>)grid.ItemsSource!).RemoveAt(0); // the tapped cell is still the one that was tapped
        using var surface = Show(grid);
        Tap(grid, 2);
        Assert.Equal(["command p", "- > r2", "tapped r2"], _log);
    }

    [Fact]
    public void AChangeByTheUserCanBeCanceled()
    {
        var grid = Create(SkUiSelectionMode.Multiple);
        grid.SelectionChanging += (_, args) => args.Cancel = args.CurrentSelection.Contains("r2");
        using var surface = Show(grid);
        Tap(grid, 1);
        Tap(grid, 2);
        Assert.Equal("r1", List(grid.SelectedItems));
        grid.SelectAll(); // code is not asked
        Assert.Equal(100, grid.SelectedItems.Count);
    }

    internal sealed class Model : INotifyPropertyChanged
    {
        public object? Selected { get; set { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [Theory]
    [InlineData(BindingMode.OneWay)]
    [InlineData(BindingMode.Default)]
    public void TheSelectedItemBinds(BindingMode mode)
    {
        var model = new Model { Selected = "r2" };
        var grid = Create(SkUiSelectionMode.Single);
        grid.SetBinding(SkUiDataGrid.SelectedItemProperty, static (Model source) => source.Selected, mode);
        grid.BindingContext = model;
        using var surface = Show(grid);
        Assert.Equal("r2", Drawn(grid));
        Tap(grid, 4);
        Assert.Equal(("r4", mode == BindingMode.OneWay ? "r2" : "r4"), (grid.SelectedItem, model.Selected));
        model.Selected = "r5"; // the tap did not cut a one-way binding off
        Assert.Equal("r5", Drawn(grid));
        ((ObservableCollection<string>)grid.ItemsSource!).Remove("r5");
        Assert.Null(grid.SelectedItem);
        model.Selected = "r6";
        Assert.Equal("r6", Drawn(grid));
    }

    [Fact]
    public void TheSelectionIsSetBeforeTheItems()
    {
        var grid = Create(SkUiSelectionMode.Single, rows: 0);
        grid.ItemsSource = null;
        grid.SelectedItem = "r3";
        grid.ItemsSource = Items(10);
        using var surface = Show(grid);
        Assert.Equal("r3", Drawn(grid));
        grid.ItemsSource = new[] { "a", "b" };
        surface.Frame();
        Assert.Null(grid.SelectedItem);
        Assert.Equal(["- > r3", "r3 > -"], _log);
    }

    [Fact]
    public void AListOfTheAppIsFollowed()
    {
        var grid = Create(SkUiSelectionMode.Multiple);
        var selected = new ObservableCollection<object> { "r1" };
        grid.SelectedItems = selected;
        using var surface = Show(grid);
        selected.Add("r3");
        Assert.Equal("r1 r3", Drawn(grid));
        Tap(grid, 1);
        Assert.Equal("r3", List(selected));
        var old = grid.SelectedItems;
        grid.SelectedItems = null!;
        old.Add("r4");
        Assert.Equal(("-", "-"), (List(grid.SelectedItems), Drawn(grid)));
        grid.SelectedItems.Add("r5"); // the grid's own list
        Assert.Equal("r5", Drawn(grid));
        Assert.Equal(["- > r1", "r1 > r1 r3", "r1 r3 > r3", "r3 > -", "- > r5"], _log);
    }

    [Fact]
    public void SelectedItemsGoAlongWhenTheRowsAreSortedAndFiltered()
    {
        var grid = Create(SkUiSelectionMode.Multiple, rows: 30);
        using var surface = Show(grid);
        Tap(grid, 1);
        Tap(grid, 2);
        _log.Clear();
        grid.SortDescriptions = [new SkUiDataGridSortDescription(grid.Columns[0], IsDescending: true)]; // as texts: r9, r8, …, r3, r29, r28, …
        grid.Scroller.ScrollTo(0, 29 * RowHeight);
        surface.Frame();
        Assert.Equal("r2 r1", Drawn(grid));
        grid.Filter = static item => (string)item != "r1";
        surface.Frame();
        Assert.Equal("r2", Drawn(grid));
        Assert.Equal("r1 r2", List(grid.SelectedItems)); // hidden, and still selected
        grid.SelectAll();
        Assert.Equal(30, grid.SelectedItems.Count); // the hidden one too
        grid.UpdateSelectedItems(["r1", "r2"]);
        _log.Clear();
        ((ObservableCollection<string>)grid.ItemsSource!).Remove("r1"); // without a row, and gone all the same
        Assert.Equal(["r1 r2 > r2"], _log);
        grid.Filter = null;
        surface.Frame();
        Assert.Equal("r2", Drawn(grid));
    }

    [Fact]
    public void ItemsThatLeaveAreNotSelected()
    {
        var items = Items(50);
        items.Add("r2"); // twice
        var grid = Create(SkUiSelectionMode.Multiple);
        grid.ItemsSource = items;
        using var surface = Show(grid);
        grid.SelectAll();
        Assert.Equal(50, grid.SelectedItems.Count);
        _log.Clear();
        items.RemoveAt(2);
        Assert.Empty(_log); // the other one is there
        items.RemoveAt(items.Count - 1);
        Assert.Equal(49, grid.SelectedItems.Count);
        items[0] = "new";
        Assert.Equal(48, grid.SelectedItems.Count);
        items.Clear();
        Assert.Empty(grid.SelectedItems);
        Assert.Equal(3, _log.Count);

        var plain = new List<string> { "a", "b", "c" }; // does not say when it changes
        grid.ItemsSource = plain;
        grid.SelectAll();
        plain[1] = "B";
        grid.Refresh();
        Assert.Equal("a c", List(grid.SelectedItems));
    }

    [Fact]
    public void AnotherModeClearsWhatItDoesNotUse()
    {
        var grid = Create(SkUiSelectionMode.Single);
        using var surface = Show(grid);
        Tap(grid, 1);
        grid.SelectionMode = SkUiSelectionMode.SingleDeselect;
        Assert.Equal("r1", grid.SelectedItem);
        grid.SelectionMode = SkUiSelectionMode.Multiple;
        Assert.Equal((null, "-"), (grid.SelectedItem, Drawn(grid)));
        grid.SelectAll();
        grid.SelectionMode = SkUiSelectionMode.None;
        Assert.Equal((0, "-"), (grid.SelectedItems.Count, Drawn(grid)));
        Assert.Empty(grid.Rows.Gestures);
        grid.SelectionMode = SkUiSelectionMode.Single;
        grid.SelectedItem = "r2";
        grid.ClearSelection();
        Assert.Null(grid.SelectedItem);
    }

    [Fact]
    public void ClicksSelectAsInDesktopApps()
    {
        var grid = Create(SkUiSelectionMode.Multiple, extended: true);
        var tapped = new List<string>();
        grid.CellTapped += (_, args) => tapped.Add((string)args.Cell.Item!);
        using var surface = Show(grid);
        string After(int row, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None) { Click(grid, row, modifiers); return List(grid.SelectedItems); }
        Assert.Equal("r1", After(1));
        Assert.Equal("r3", After(3));
        Assert.Equal("r3 r5", After(5, SkUiKeyModifiers.Control));
        Assert.Equal("r5 r6 r7", After(7, SkUiKeyModifiers.Shift)); // from the one added
        Assert.Equal("r3 r4 r5", After(3, SkUiKeyModifiers.Shift)); // the other way round
        Assert.Equal("r3 r4 r5 r0", After(0, SkUiKeyModifiers.Command));
        Assert.Equal("r3 r4 r5 r0 r1 r2", After(2, SkUiKeyModifiers.Command | SkUiKeyModifiers.Shift));
        Assert.Equal("r3 r4 r5 r0 r2", After(1, SkUiKeyModifiers.Control));
        Assert.Equal(["r1", "r3"], tapped); // clicks that build a selection open nothing
        Assert.Equal(8, _log.Count); // one change each
        Tap(grid, 6); // a finger adds
        Assert.Equal("r3 r4 r5 r0 r2 r6", List(grid.SelectedItems));
        Assert.Equal("r6", tapped[^1]);
    }

    [Theory]
    [InlineData(SkUiSelectionMode.Single, false, "r1", "r1")]   // at once
    [InlineData(SkUiSelectionMode.Multiple, true, "r1", "r1")]
    [InlineData(SkUiSelectionMode.Multiple, false, "-", "-")]   // could be undone by the second one: waits
    [InlineData(SkUiSelectionMode.SingleDeselect, false, "-", "-")]
    public void ADoubleTapSelectsWithItsFirst(SkUiSelectionMode mode, bool extended, string afterOne, string afterTwo)
    {
        var grid = Create(mode, extended: extended);
        grid.CellTapped += (_, args) => _log.Add($"tapped {args.Cell.Item}");
        grid.CellDoubleTapped += (_, args) => _log.Add($"double {args.Cell.Item}");
        using var surface = Show(grid);
        Tap(grid, 1, SkUiPointerDevice.Mouse, pause: 0.1);
        Assert.Equal(afterOne, Drawn(grid));
        Assert.DoesNotContain("tapped r1", _log);
        Tap(grid, 1, SkUiPointerDevice.Mouse);
        Assert.Equal(afterTwo, Drawn(grid));
        Assert.Equal("double r1", _log[^1]);
        Assert.DoesNotContain("tapped r1", _log);
        Tap(grid, 3, SkUiPointerDevice.Mouse);
        TestDispatcherProvider.RunDelayed(); // no second one came
        Assert.Equal(("r3", "tapped r3"), (Drawn(grid), _log[^1]));
    }

    [Fact]
    public void RecycledRowsShowWhatIsSelected()
    {
        var grid = Create(SkUiSelectionMode.Multiple, rows: 300);
        using var surface = Show(grid);
        grid.UpdateSelectedItems(["r2", "r102", "r104"]);
        for (var row = 0; row < 100; row += 5)
        {
            grid.Scroller.ScrollTo(0, row * RowHeight);
            surface.Frame();
        }
        Assert.Equal("r102 r104", Drawn(grid));
    }

    [Fact]
    public void ASelectedRowHasItsColors()
    {
        var grid = Create(SkUiSelectionMode.Single);
        grid.RowStyle = static _ => new SkUiDataGridCellStyle { BackgroundColor = Colors.Yellow, TextColor = Colors.Brown };
        grid.Columns[1].CellStyle = static _ => new SkUiDataGridCellStyle { BackgroundColor = Colors.Red, TextColor = Colors.White };
        grid.SelectedItem = "r1";
        using var surface = Show(grid);
        SkUiDataGridRow Row() => SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(1)!);
        Color[] Texts() => [.. Enumerable.Range(0, 2).Select(column => Row().ScrollingCells.CellOf(column)!.TextColor!)];
        Assert.Equal((Colors.Yellow, grid.EffectiveColorScheme.Accent.MultiplyAlpha(0.12f)), (Row().Fill, Row().Overlay)); // one over the other
        Assert.Equal([Colors.Brown, Colors.White], Texts());
        grid.GridStyle = grid.GridStyle with { SelectedRowColor = Colors.Navy, SelectedTextColor = Colors.Beige };
        surface.Frame();
        Assert.Equal(Colors.Navy, Row().Overlay);
        Assert.Equal([Colors.Beige, Colors.White], Texts()); // a cell with a color of its own keeps its text's
        Tap(grid, 2);
        Assert.Null(Row().Overlay);
        Assert.Equal([Colors.Brown, Colors.White], Texts());
    }

    [Fact]
    public void AWrongValueThrowsOrIsIgnored()
    {
        var grid = new SkUiDataGrid();
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetSelectionMode((SkUiSelectionMode)9));
        Assert.Throws<ArgumentNullException>(() => grid.SetSelectedItems(null!));
        grid.SetSelectionMode(SkUiSelectionMode.Multiple).SetIsExtendedSelectionEnabled(true).SetSelectedItems([]).SetSelectionChangedCommand(null).SetSelectedItem(null);
        grid.SelectAll(); // without rows
        grid.ClearSelection();
        Assert.Empty(grid.SelectedItems);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ATapSelectsItsItemWhenTheCurrentCellsHandlerChangesTheRows(bool byScreenReader, bool clears)
    {
        var grid = Create(SkUiSelectionMode.Single, rows: 8);
        var items = (ObservableCollection<string>)grid.ItemsSource!;
        grid.CellTapped += (_, args) => _log.Add($"tapped {args.Cell.Item}");
        using var surface = Show(grid);
        grid.CurrentCellChanged += (_, _) =>
        {
            if (clears)
                items.Clear();
            else if (items.Count == 8)
                items.RemoveAt(0);
        };
        if (byScreenReader)
            Assert.True(grid.TapCell(7, grid.Columns[0]));
        else
            Tap(grid, 7);
        Assert.Equal(clears ? ["tapped r7"] : ["- > r7", "tapped r7"], _log);
        Assert.Equal(clears ? "-" : "r7", Drawn(grid));
    }

    [Theory]
    [InlineData(SkUiKey.Down, false, "r2 r3")]
    [InlineData(SkUiKey.Down, true, "r2")]
    [InlineData(SkUiKey.Insert, false, "-")]
    [InlineData(SkUiKey.Insert, true, "-")]
    public void AKeySelectsItsItemWhenTheCurrentCellsHandlerChangesTheRows(SkUiKey key, bool removesNext, string selected)
    {
        var grid = Create(SkUiSelectionMode.Multiple, rows: 4, extended: true);
        var items = (ObservableCollection<string>)grid.ItemsSource!;
        using var surface = Show(grid);
        Click(grid, 2);
        grid.CurrentCellChanged += (_, _) =>
        {
            if (items.Count == 4)
                items.Remove(removesNext ? "r3" : "r0");
        };
        grid.FocusManager.KeyDown(key, key == SkUiKey.Down ? SkUiKeyModifiers.Shift : SkUiKeyModifiers.None);
        Assert.Equal(selected, List(grid.SelectedItems));
    }

    [Theory]
    [InlineData(SkUiKey.Insert)]
    [InlineData(SkUiKey.Down)]
    public void AKeyEndsWellWhenTheCurrentCellsHandlerRemovesAllRows(SkUiKey key)
    {
        var grid = Create(SkUiSelectionMode.Multiple, rows: 4, extended: true);
        using var surface = Show(grid);
        Click(grid, 1);
        grid.CurrentCellChanged += (_, _) => ((ObservableCollection<string>)grid.ItemsSource!).Clear();
        grid.FocusManager.KeyDown(key, SkUiKeyModifiers.Shift);
        Assert.Equal((0, null), (grid.RowCount, grid.CurrentCell));
        Assert.Empty(grid.SelectedItems);
    }

    [Fact]
    public void ARangeIsSelectedOnceWhenItsHandlerChangesTheRows()
    {
        var grid = Create(SkUiSelectionMode.Multiple, rows: 8, extended: true);
        using var surface = Show(grid);
        Click(grid, 1);
        grid.SelectionChanged += (_, args) =>
        {
            if (args.CurrentSelection.Count == 4)
                grid.Filter = static item => (string)item is "r0" or "r6";
        };
        Click(grid, 4, SkUiKeyModifiers.Shift);
        Assert.Equal(("r1 r2 r3 r4", 2), (List(grid.SelectedItems), grid.RowCount));
        grid.SetFilter(null);
        surface.Frame();
        Click(grid, 6);
        Click(grid, 7, SkUiKeyModifiers.Shift);
        Assert.Equal("r6 r7", List(grid.SelectedItems));
    }

    [Fact]
    public void AReadOnlyListOfSelectedItemsIsRejected()
    {
        var grid = Create(SkUiSelectionMode.Multiple);
        var items = grid.SelectedItems;
        foreach (var list in new IList<object>[] { new object[] { "r1" }, new ReadOnlyCollection<object>(["r1"]) })
        {
            Assert.Throws<ArgumentException>(() => grid.SetSelectedItems(list));
            grid.SelectedItems = list;
            Assert.Same(items, grid.SelectedItems);
        }
        grid.SetSelectedItems(new List<object> { "r1" });
        using var surface = Show(grid);
        Tap(grid, 2);
        Assert.Equal("r1 r2", List(grid.SelectedItems));
    }
}
