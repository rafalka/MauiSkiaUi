using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.DataGrid;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Sorting and filtering: the order of the rows against a plain sort of the same items, and the header's taps and arrows.</summary>
public sealed class DataGridSortTests : IDisposable
{
    private const int Width = 400, Height = 444, ColumnWidth = 100;
    private const double HeaderHeight = 44;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private TimeSpan _time;

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private sealed class Order(int number, int group, string name) : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs GroupChanged = new(nameof(Group));
        public int Number { get; } = number;
        public int Group { get; set { field = value; PropertyChanged?.Invoke(this, GroupChanged); } } = group;
        public string Name { get; } = name;
        public event PropertyChangedEventHandler? PropertyChanged;
        public override string ToString() => $"{Number}({Group},{Name})";
    }

    private static Order Create(Random random, int number) => new(number, random.Next(6), $"n{random.Next(4)}");

    private static SkUiDataGridColumn Number() => new SkUiDataGridColumn().SetHeader("Number").SetWidth(ColumnWidth).SetValue(static item => ((Order)item).Number);
    private static SkUiDataGridColumn Group() => new SkUiDataGridColumn().SetHeader("Group").SetWidth(ColumnWidth).SetValue(static item => ((Order)item).Group);
    private static SkUiDataGridColumn Name() => new SkUiDataGridColumn().SetHeader("Name").SetWidth(ColumnWidth).SetBinding(new Binding(nameof(Order.Name)));

    private static SkUiDataGrid CreateGrid(IEnumerable? items)
    {
        var grid = new SkUiDataGrid { Background = Colors.White, ItemsSource = items }.AddColumn(Number()).AddColumn(Group()).AddColumn(Name());
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10); // a slow machine makes as many rows ahead as a fast one
        return grid;
    }

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    private void TapHeader(SkUiDataGrid grid, double x, double y = 20)
    {
        grid.Touch(new(95_001, SkUiTouchAction.Pressed, new Point(x, y), _time));
        grid.Touch(new(95_001, SkUiTouchAction.Released, new Point(x, y), _time + TimeSpan.FromMilliseconds(30)));
        _time += TimeSpan.FromSeconds(2);
    }

    private static List<object?> Rows(SkUiDataGrid grid) => [.. Enumerable.Range(0, grid.RowCount).Select(grid.GetRowItem)];

    private static int[] Numbers(SkUiDataGrid grid) => [.. Rows(grid).Select(static item => ((Order)item!).Number)];

    /// <summary>Replays the steps on a copy, and sees at each of them rows that fit it.</summary>
    private sealed class Replay : ISkUiDataGridItemsHost
    {
        public SkUiDataGridItems Items { get; }
        public List<object?> Shown { get; private set; } = [];
        public int Resets { get; private set; }

        public Replay() => Items = new SkUiDataGridItems(this);

        public void OnRowsReset()
        {
            Resets++;
            Shown = [.. Enumerable.Range(0, Items.Count).Select(index => Items[index])];
        }

        public void OnRowsInserted(int index, int count)
        {
            Shown.InsertRange(index, Enumerable.Range(index, count).Select(row => Items[row]));
            Check();
        }

        public void OnRowsRemoved(int index, int count)
        {
            Shown.RemoveRange(index, count);
            Check();
        }

        public void OnRowsReplaced(int index, int count)
        {
            for (var row = index; row < index + count; row++)
                Shown[row] = Items[row];
            Check();
        }

        public void OnRowsMoved(int index, int count, int newIndex)
        {
            var moved = Shown.GetRange(index, count);
            Shown.RemoveRange(index, count);
            Shown.InsertRange(newIndex, moved);
            Check();
        }

        private void Check()
        {
            Assert.Equal(Items.Count, Shown.Count);
            for (var row = 0; row < Items.Count; row++)
                if (Items[row] is { } item) // null: removed by the next step
                    Assert.Same(item, Shown[row]);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void EveryChangeOfTheItemsGivesTheRowsOfAPlainSort(int sorts, bool filters)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var source = new RangeCollection();
            var next = 0;
            for (; next < 30; next++)
                source.Add(Create(random, next));
            var (group, name) = (Group(), Name());
            SkUiDataGridSortDescription[] descriptions = [.. new SkUiDataGridSortDescription[] { new(group, seed % 2 == 0), new(name, seed % 3 == 0) }.Take(sorts)];
            Func<object, bool>? filter = filters ? static item => ((Order)item).Group != 3 : null;
            var replay = new Replay();
            replay.Items.SetSource(source);
            replay.Items.SetFilter(filter);
            replay.Items.SetSorts(descriptions);
            source.CollectionChanged += (_, change) => replay.Items.Apply(change);

            for (var step = 0; step < 120; step++)
            {
                var resets = replay.Resets;
                var kind = random.Next(source.Count == 0 ? 2 : 7);
                switch (kind)
                {
                    case 0:
                        source.Insert(random.Next(source.Count + 1), Create(random, next++));
                        break;
                    case 1:
                        source.InsertRange(random.Next(source.Count + 1), [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => Create(random, next++))]);
                        break;
                    case 2:
                        source.RemoveAt(random.Next(source.Count));
                        break;
                    case 3:
                        var start = random.Next(source.Count);
                        source.RemoveRange(start, random.Next(1, Math.Min(6, source.Count - start) + 1));
                        break;
                    case 4:
                        source[random.Next(source.Count)] = Create(random, next++);
                        break;
                    default:
                        source.Move(random.Next(source.Count), random.Next(source.Count));
                        break;
                }
                var expected = source.Where(item => filter?.Invoke(item) ?? true).OrderBy(static _ => 0);
                if (sorts > 0)
                    expected = descriptions[0].IsDescending ? expected.ThenByDescending(static item => item.Group) : expected.ThenBy(static item => item.Group);
                if (sorts > 1)
                    expected = descriptions[1].IsDescending ? expected.ThenByDescending(static item => item.Name) : expected.ThenBy(static item => item.Name);
                Assert.Equal(expected, replay.Shown);
                Assert.Equal(resets, replay.Resets); // step by step, not all again
                var any = source.Count == 0 ? null : source[random.Next(source.Count)];
                Assert.Equal(any is null ? -1 : replay.Shown.IndexOf(any), replay.Items.IndexOf(any));
            }
        }
    }

    /// <summary>A collection that reports ranges, as some apps have.</summary>
    private sealed class RangeCollection : ObservableCollection<Order>
    {
        public void InsertRange(int index, List<Order> items)
        {
            for (var offset = 0; offset < items.Count; offset++)
                Items.Insert(index + offset, items[offset]);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items, index));
        }

        public void RemoveRange(int index, int count)
        {
            List<Order> removed = [.. Items.Skip(index).Take(count)];
            for (var offset = 0; offset < count; offset++)
                Items.RemoveAt(index);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
        }
    }

    [Fact]
    public void ManyItemsAtOnceAndAChangeThatDoesNotAddUpReadAllAgain()
    {
        var random = new Random(1);
        var source = new RangeCollection();
        var replay = new Replay();
        replay.Items.SetSource(source);
        replay.Items.SetSorts([new(Group())]);
        source.CollectionChanged += (_, change) => replay.Items.Apply(change);
        var resets = replay.Resets;
        source.InsertRange(0, [.. Enumerable.Range(0, 500).Select(number => Create(random, number))]);
        Assert.Equal(resets + 1, replay.Resets);
        Assert.Equal(source.OrderBy(static item => item.Group), replay.Shown);
        replay.Items.Apply(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new Order(1, 1, "not there"), 0));
        Assert.Equal(resets + 2, replay.Resets);
        source.Clear();
        Assert.Empty(replay.Shown);
    }

    [Fact]
    public void TheRowsOnScreenFollowChangesWhileSortedAndFiltered()
    {
        var random = new Random(5);
        var source = new ObservableCollection<Order>(Enumerable.Range(0, 200).Select(number => Create(random, number)));
        var grid = CreateGrid(source).SetFilter(static item => ((Order)item).Group != 2);
        grid.SetSortDescriptions(new(grid.Columns[1], true), new(grid.Columns[2]));
        using var surface = Show(grid);
        var next = 200;
        for (var step = 0; step < 150; step++)
        {
            switch (random.Next(5))
            {
                case 0: source.Insert(random.Next(source.Count), Create(random, next++)); break;
                case 1: source.RemoveAt(random.Next(source.Count)); break;
                case 2: source[random.Next(source.Count)] = Create(random, next++); break;
                case 3: source.Move(random.Next(source.Count), random.Next(source.Count)); break;
                case 4: grid.Scroller.ScrollTo(0, random.Next(4000)); break;
            }
            if (step % 3 != 0) // several changes before a layout
                continue;
            surface.Frame(step * 16);
            List<Order> expected = [.. source.Where(static item => item.Group != 2).OrderByDescending(static item => item.Group).ThenBy(static item => item.Name)];
            Assert.Equal(expected.Count, grid.RowCount);
            for (var row = grid.Rows.FirstVisibleIndex; row <= grid.Rows.LastVisibleIndex; row++)
            {
                var shown = SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(row)!);
                Assert.Same(expected[row], shown.Item);
                Assert.Equal(row, shown.Index);
                Assert.Equal($"{expected[row].Number}", shown.ScrollingCells.CellOf(0)!.Text);
            }
        }
    }

    [Fact]
    public void AnItemThatChangesStaysUntilTheNextSort()
    {
        var source = new ObservableCollection<Order> { new(0, 5, "a"), new(1, 1, "b"), new(2, 3, "c") };
        var grid = CreateGrid(source);
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[1]));
        using var surface = Show(grid);
        Assert.Equal([1, 2, 0], Numbers(grid));
        source[1].Group = 9;
        surface.Frame();
        Assert.Equal([1, 2, 0], Numbers(grid));
        Assert.Equal("9", SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(0)!).ScrollingCells.CellOf(1)!.Text);
        source.Add(new Order(3, 4, "d")); // among the others as they were sorted
        Assert.Equal([1, 2, 3, 0], Numbers(grid));
        grid.Refresh();
        Assert.Equal([2, 3, 0, 1], Numbers(grid));
        Assert.Equal([0, 1, 2, 3], source.Select(static item => item.Number)); // the app's list is as it was
        Assert.Equal(3, grid.GetRowIndex(source[1]));
    }

    [Fact]
    public void RefreshFiltersAgainAndFollowsAListWithoutEvents()
    {
        List<Order> source = [new(0, 1, "a"), new(1, 2, "b"), new(2, 1, "c")];
        var hidden = 1;
        var grid = CreateGrid(source).SetFilter(item => ((Order)item).Group != hidden);
        using var surface = Show(grid);
        Assert.Equal([1], Numbers(grid));
        hidden = 2;
        grid.Refresh();
        surface.Frame();
        Assert.Equal([0, 2], Numbers(grid));
        source.Add(new Order(3, 1, "d"));
        grid.Refresh();
        Assert.Equal([0, 2, 3], Numbers(grid));
        grid.Filter = null;
        surface.Frame();
        Assert.Equal([0, 1, 2, 3], Numbers(grid));
        source[1] = new Order(7, 1, "x"); // as many as before
        grid.Refresh();
        surface.Frame();
        Assert.Equal("7", SkUiDataGridRows.RowOf(grid.Rows.GetRealizedView(1)!).ScrollingCells.CellOf(0)!.Text);

        var lazy = CreateGrid(source.Where(static item => item.Number != 2)); // no list at all
        Assert.Equal([0, 7, 3], Numbers(lazy));
        source.RemoveAt(0);
        lazy.Refresh();
        Assert.Equal([7, 3], Numbers(lazy));
    }

    [Fact]
    public void KeysAreComparedByWhatTheyAre()
    {
        object?[] keys = [null, 3, 20.5, "b", null, 7L, "a", 10m];
        Assert.Equal([null, null, 3, 7L, 10m, 20.5, "a", "b"], keys.OrderBy(static key => key, Comparer<object?>.Create(SkUiDataGridKeys.Compare)));
        var (first, second) = (new Uri("https://b.test"), new Uri("https://a.test")); // not comparable: by its text
        Assert.True(SkUiDataGridKeys.Compare(first, second) > 0);

        // A formatted number is sorted as a number, and an own key or comparer wins.
        var grid = CreateGrid(new List<Order> { new(10, 0, "bb"), new(9, 0, "a"), new(100, 0, "ccc") });
        var number = grid.Columns[0].SetFormat("D5");
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(number));
        Assert.Equal([9, 10, 100], Numbers(grid));
        number.SortKey = static item => -((Order)item).Number; // at once: it is sorted by this column
        Assert.Equal([100, 10, 9], Numbers(grid));
        number.SortComparer = Comparer<object?>.Create(static (one, other) => $"{one}".Length - $"{other}".Length);
        Assert.Equal([9, 10, 100], Numbers(grid));
        number.SetSortKey(null).SetSortComparer(null).SetValue(static item => ((Order)item).Name);
        Assert.Equal([9, 10, 100], Numbers(grid)); // a, bb, ccc
    }

    [Fact]
    public void TapsOnAHeaderSortUpDownAndNotAtAll()
    {
        var grid = CreateGrid(new List<Order> { new(0, 2, "a"), new(1, 1, "b"), new(2, 2, "c"), new(3, 1, "d") });
        var changes = 0;
        grid.SortChanged += (_, _) => changes++;
        using var surface = Show(grid);
        var column = grid.Columns[1];
        foreach (var (direction, numbers) in new[]
                 {
                     (SkUiDataGridSortDirection.Ascending, new[] { 1, 3, 0, 2 }),
                     (SkUiDataGridSortDirection.Descending, [0, 2, 1, 3]), // equal ones keep their order
                     (SkUiDataGridSortDirection.None, [0, 1, 2, 3])
                 })
        {
            TapHeader(grid, 150);
            surface.Frame();
            Assert.Equal(direction, column.SortDirection);
            Assert.Equal(numbers, Numbers(grid));
        }
        Assert.Equal(3, changes);

        TapHeader(grid, 150);
        TapHeader(grid, 20); // another one alone
        Assert.Equal([new SkUiDataGridSortDescription(grid.Columns[0])], grid.SortDescriptions);
        Assert.Equal(SkUiDataGridSortDirection.None, column.SortDirection);

        grid.SortMode = SkUiDataGridSortMode.Multiple;
        grid.SortDescriptions = [];
        TapHeader(grid, 150);
        TapHeader(grid, 20);
        TapHeader(grid, 20);
        Assert.Equal([new(column), new SkUiDataGridSortDescription(grid.Columns[0], true)], grid.SortDescriptions);
        Assert.Equal([3, 1, 2, 0], Numbers(grid));
        TapHeader(grid, 150); // keeps its place
        Assert.Equal([new(column, true), new SkUiDataGridSortDescription(grid.Columns[0], true)], grid.SortDescriptions);
        TapHeader(grid, 150);
        Assert.Equal([new SkUiDataGridSortDescription(grid.Columns[0], true)], grid.SortDescriptions);
    }

    [Fact]
    public void AHeaderThatDoesNotSortLeavesItAndASortCanBeCanceled()
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a"), new(0, 1, "b") });
        grid.Columns[2].HeaderGroup = "Group";
        using var surface = Show(grid);
        grid.Columns[0].CanSort = false;
        TapHeader(grid, 20);
        TapHeader(grid, 350); // beside the columns
        TapHeader(grid, 250, 10); // the group's header
        Assert.Empty(grid.SortDescriptions);
        TapHeader(grid, 250, 60); // the column's, below it
        Assert.Same(grid.Columns[2], Assert.Single(grid.SortDescriptions).Column);

        var asked = new List<string>();
        void Refuse(object? sender, SkUiDataGridSortingEventArgs args) { asked.Add($"{args.Column.Header} {args.Direction}"); args.Cancel = true; }
        grid.Sorting += Refuse;
        TapHeader(grid, 250, 60);
        TapHeader(grid, 150);
        Assert.Equal(["Name Descending", "Group Ascending"], asked);
        Assert.Equal(SkUiDataGridSortDirection.Ascending, grid.Columns[2].SortDirection);
        grid.Sorting -= Refuse;

        grid.SortMode = SkUiDataGridSortMode.None;
        TapHeader(grid, 150);
        Assert.Same(grid.Columns[2], Assert.Single(grid.SortDescriptions).Column);
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[1])); // code still can
        Assert.Equal([0, 1], Numbers(grid));
    }

    [Fact]
    public void ItemsSortedElsewhereKeepTheirOrder()
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a"), new(0, 1, "b") }).SetSortsItems(false);
        var asked = 0;
        grid.SortChanged += (_, _) => asked++;
        using var surface = Show(grid);
        TapHeader(grid, 20);
        Assert.Equal((1, SkUiDataGridSortDirection.Ascending), (asked, grid.Columns[0].SortDirection));
        Assert.Equal([1, 0], Numbers(grid));
        grid.SortsItems = true;
        Assert.Equal([0, 1], Numbers(grid));
    }

    [Fact]
    public void AColumnThatLeavesIsNotSortedByAnyMore()
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a"), new(0, 1, "b") });
        var column = grid.Columns[0];
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(column));
        using var surface = Show(grid);
        column.IsVisible = false; // hidden is not gone
        Assert.Equal([0, 1], Numbers(grid));
        ((ObservableCollection<SkUiDataGridColumn>)grid.Columns).Move(0, 2);
        Assert.Equal([0, 1], Numbers(grid));
        grid.Columns.Remove(column);
        Assert.Empty(grid.SortDescriptions);
        Assert.Equal(SkUiDataGridSortDirection.None, column.SortDirection);
        Assert.Equal([1, 0], Numbers(grid));

        Assert.Throws<ArgumentException>(() => grid.SetSortDescriptions(new(column), new(column, true)));
        Assert.Throws<ArgumentException>(() => grid.SortDescriptions = [null!]);
        Assert.Throws<ArgumentNullException>(() => grid.SortDescriptions = null!);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.GetRowItem(2));
    }

    [Fact]
    public void TapsOnCellsAndScrollingCountTheRowsAsShown()
    {
        var source = Enumerable.Range(0, 100).Select(static number => new Order(number, 0, "")).ToList();
        var grid = CreateGrid(source).SetFilter(static item => ((Order)item).Number % 2 == 0);
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[0], true));
        using var surface = Show(grid);
        Assert.Equal((50, 98), (grid.RowCount, ((Order)grid.GetCellAt(new Point(20, HeaderHeight + 5))!.Value.Item!).Number));
        Assert.Equal(49, grid.GetRowIndex(source[0]));
        Assert.Equal(-1, grid.GetRowIndex(source[1])); // filtered out
        grid.ScrollToAsync(grid.GetRowIndex(source[0]), animated: false);
        surface.Frame();
        Assert.Equal(source[0], grid.GetCellAt(new Point(20, Height - 5))!.Value.Item);
    }

    [Fact]
    public void SortingAndFilteringKeepTheGridWhereItIsScrolled()
    {
        var grid = CreateGrid(Enumerable.Range(0, 500).Select(static number => new Order(number, 0, "")).ToList());
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(0, 100 * 44);
        surface.Frame();
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[0], true));
        surface.Frame();
        Assert.Equal((4400d, 100), (grid.Scroller.ScrollY, grid.Rows.FirstVisibleIndex));
        Assert.Equal(399, ((Order)grid.GetCellAt(new Point(20, HeaderHeight + 5))!.Value.Item!).Number);
        grid.Filter = static item => ((Order)item).Number < 20; // fewer rows than that
        surface.Frame();
        surface.Frame();
        Assert.Equal(grid.Scroller.ContentSize.Height - grid.Scroller.ViewportSize.Height, grid.Scroller.ScrollY);
        Assert.Equal(0, ((Order)grid.GetCellAt(new Point(20, Height - 5))!.Value.Item!).Number);
        grid.Filter = static _ => false;
        surface.Frame();
        Assert.Equal((0, 0d), (grid.RowCount, grid.Scroller.ScrollY));
        grid.Filter = null;
        surface.Frame();
        Assert.Equal(499, ((Order)grid.GetCellAt(new Point(20, HeaderHeight + 5))!.Value.Item!).Number);
    }

    private static List<int> DarkColumns(SKBitmap bitmap, int from, int to)
    {
        var columns = new List<int>();
        for (var x = from; x < to; x++)
            for (var y = 4; y < HeaderHeight - 4; y++)
                if (bitmap.GetPixel(x, y).Green < 110)
                {
                    columns.Add(x);
                    break;
                }
        return columns;
    }

    [Theory]
    [InlineData(TextAlignment.Start, false)]
    [InlineData(TextAlignment.End, false)]
    [InlineData(TextAlignment.Center, false)]
    [InlineData(TextAlignment.Start, true)]
    [InlineData(TextAlignment.End, true)]
    public void TheArrowIsBesideTheTextWhichStaysInLine(TextAlignment alignment, bool rightToLeft)
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a") });
        grid.GridStyle = SkUiDataGridStyle.Default with { HeaderTextColor = Colors.Black };
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        foreach (var column in grid.Columns)
            column.HorizontalTextAlignment = alignment;
        using var surface = Show(grid);
        var (from, to) = rightToLeft ? (200, 300) : (100, 200); // the second column
        var plain = DarkColumns(surface.Bitmap, from, to);
        TapHeader(grid, 150 + (rightToLeft ? 100 : 0));
        var sorted = DarkColumns(surface.Frame(), from, to);
        const int arrow = 8, room = 14;
        var textIsAtRight = alignment == TextAlignment.End != rightToLeft;
        if (alignment == TextAlignment.Center)
            Assert.InRange((sorted[0] + sorted[^1]) / 2, 148, 152);
        else if (textIsAtRight)
            Assert.Equal((plain[^1], true), (sorted[^1], sorted[0] <= plain[0] - arrow));
        else
            Assert.Equal((plain[0], true), (sorted[0], sorted[^1] >= plain[^1] + arrow));
        Assert.InRange(sorted[^1] - sorted[0] - (plain[^1] - plain[0]), arrow, room + 2);
        TapHeader(grid, 150 + (rightToLeft ? 100 : 0));
        TapHeader(grid, 150 + (rightToLeft ? 100 : 0));
        Assert.Equal(plain, DarkColumns(surface.Frame(), from, to));
    }

    [Fact]
    public void AColumnAsWideAsItsHeaderHasRoomForTheArrow()
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a") });
        foreach (var column in grid.Columns)
            column.Width = GridLength.Auto;
        using var surface = Show(grid);
        var width = grid.Columns[1].ActualWidth;
        TapHeader(grid, grid.Columns[0].ActualWidth + 20);
        surface.Frame();
        Assert.Equal(SkUiDataGridSortDirection.Ascending, grid.Columns[1].SortDirection);
        Assert.Equal(width, grid.Columns[1].ActualWidth);
        Assert.False(grid.Header.ScrollingCells.CellOf(1)!.DesiredSize.Width > width);
        grid.SortMode = SkUiDataGridSortMode.None;
        grid.SortDescriptions = [];
        surface.Frame();
        Assert.True(grid.Columns[1].ActualWidth < width);
    }

    [Fact]
    public void AHeaderTemplateCanShowTheSort()
    {
        var grid = CreateGrid(new List<Order> { new(1, 2, "a") });
        SkUiLabel? label = null;
        grid.Columns[0].HeaderTemplate = new DataTemplate(() =>
        {
            label = new SkUiLabel();
            label.SetBinding(SkUiLabel.TextProperty, static (SkUiDataGridColumn column) => column.SortDirection);
            return label;
        });
        using var surface = Show(grid);
        TapHeader(grid, 20);
        Assert.Equal("Ascending", label!.Text);
    }

    private sealed record Key(object? Value);

    /// <summary>Two of them are the same as doubles, and a third is between by its type: sorted through doubles, each comes before the next.</summary>
    [Fact]
    public void NumbersOfSeveralTypesHaveOneOrder()
    {
        object[] values = [9007199254740993L, 9007199254740992d, 9007199254740992L, 9007199254740994d];
        string[] sorted = ["9007199254740992", "9007199254740992", "9007199254740993", "9007199254740994"];
        foreach (var order in new[] { new[] { 0, 1, 2, 3 }, [0, 2, 1, 3], [1, 0, 2, 3], [1, 2, 0, 3], [2, 0, 1, 3], [2, 1, 0, 3], [3, 0, 1, 2], [0, 3, 1, 2] })
        {
            Key[] keys = [.. order.Select(index => new Key(values[index]))];
            var column = new SkUiDataGridColumn().SetValue(static item => ((Key)item).Value);
            var source = new ObservableCollection<Key>(keys);
            var grid = new SkUiDataGrid { ItemsSource = source }.AddColumn(column).SetSortDescriptions(new SkUiDataGridSortDescription(column));
            Assert.Equal(sorted, Texts(grid));
            source.Clear();
            foreach (var key in keys)
                source.Add(key); // one by one into the others
            Assert.Equal(sorted, Texts(grid));
        }

        static string[] Texts(SkUiDataGrid grid) => [.. Rows(grid).Select(static item => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F0}", ((Key)item!).Value))];
    }

    public static TheoryData<object, object, int> NumberPairs() => new()
    {
        { 5, 5d, 0 }, { 0.5, 0.5m, 0 }, { -1.5f, -1.5m, 0 }, { 0d, 0m, 0 }, { -0d, 0, 0 }, { 1e22, 10000000000000000000000m, 0 },
        { 0.1, 0.1m, 1 }, // a double is not quite a tenth
        { -0.5, -1, 1 }, { 1e300, decimal.MaxValue, 1 }, { -1e300, decimal.MinValue, -1 }, { double.Epsilon, 0m, 1 }, { -double.Epsilon, 0m, -1 },
        { double.NaN, int.MinValue, -1 }, { double.NegativeInfinity, decimal.MinValue, -1 }, { double.PositiveInfinity, ulong.MaxValue, 1 },
        { ulong.MaxValue, long.MaxValue, 1 }, { 1.5f, 1.25, 1 }, { double.NaN, float.NaN, 0 }, { (byte)3, 2.9999999999999999999999999999m, 1 }
    };

    [Theory]
    [MemberData(nameof(NumberPairs), DisableDiscoveryEnumeration = true)]
    public void NumbersCompareByTheirExactValues(object first, object second, int expected) =>
        Assert.Equal((expected, -expected), (Math.Sign(SkUiDataGridKeys.Compare(first, second)), Math.Sign(SkUiDataGridKeys.Compare(second, first))));

    [Fact]
    public void AnItemIsFoundInItsOwnRowAmongEqualOnes()
    {
        Key[] items = [new("a"), new("b"), new("b"), new("c")];
        var grid = new SkUiDataGrid { ItemsSource = items }.AddColumn(new SkUiDataGridColumn().SetValue(static item => ((Key)item).Value));
        Assert.Equal(1, grid.GetRowIndex(items[1]));
        grid.Filter = item => !ReferenceEquals(item, items[1]);
        Assert.Equal(1, grid.GetRowIndex(items[2])); // the first equal one is hidden
        Assert.Equal(1, grid.GetRowIndex(new Key("b")));
        grid.Filter = static _ => true;
        Assert.Equal((1, 2), (grid.GetRowIndex(items[1]), grid.GetRowIndex(items[2])));
        Assert.Equal(-1, grid.GetRowIndex(new Key("d")));
    }

    [Fact]
    public void ColumnsOfAnotherGridDoNotSort()
    {
        var (grid, other) = (CreateGrid(new List<Order>()), CreateGrid(new List<Order>()));
        grid.SetSortDescriptions(new SkUiDataGridSortDescription(grid.Columns[0]));
        Assert.Throws<ArgumentException>(() => grid.SortDescriptions = [new SkUiDataGridSortDescription(grid.Columns[1]), new SkUiDataGridSortDescription(other.Columns[2])]);
        Assert.Same(grid.Columns[0], Assert.Single(grid.SortDescriptions).Column);
        Assert.Equal([SkUiDataGridSortDirection.Ascending, SkUiDataGridSortDirection.None], grid.Columns.Take(2).Select(static column => column.SortDirection));
        Assert.Equal(SkUiDataGridSortDirection.None, other.Columns[2].SortDirection);
    }

    [Fact]
    public void AColumnThatTheSortingHandlerRemovesDoesNotSort()
    {
        var grid = CreateGrid(new List<Order>());
        using var surface = Show(grid);
        var column = grid.Columns[0];
        grid.Sorting += (_, args) => grid.Columns.Remove(args.Column);
        TapHeader(grid, 20);
        Assert.DoesNotContain(column, grid.Columns);
        Assert.Empty(grid.SortDescriptions);
        Assert.Equal(SkUiDataGridSortDirection.None, column.SortDirection);
    }
}
