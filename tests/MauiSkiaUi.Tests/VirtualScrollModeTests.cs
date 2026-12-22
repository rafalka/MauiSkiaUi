using System.Collections.ObjectModel;
using System.Windows.Input;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 L4 <see cref="SkUiVirtualScrollMode"/> on the virtual stacks: <see cref="SkUiVirtualScrollMode.Loop"/> (a strip of
/// copies that starts at the first item, wraps both ways with items of any size, moves back by whole rounds without moving
/// what shows, takes the shorter way to an item, keeps what shows across item and mode changes, never loads more; vertical,
/// horizontal, right to left, Core) and <see cref="SkUiVirtualScrollMode.InfiniteFeed"/> (automatic load-more, released
/// items estimated again with what shows kept in place).
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class VirtualScrollModeTests
{
    private const double Width = 300;
    private const double Height = 500;

    /// <summary>An item with a length (its view's height, or width when horizontal).</summary>
    private sealed record Row(int Index, double Length);

    private sealed class RowView(bool horizontal) : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not Row row)
                return;
            if (horizontal)
                WidthRequest = row.Length;
            else
                HeightRequest = row.Length;
        }
    }

    private sealed class Command(Action execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => execute();
    }

    private static ObservableCollection<Row> Rows(int count, Func<int, double> length) => new(Enumerable.Range(0, count).Select(index => new Row(index, length(index))));

    /// <summary>Lengths 30, 60, 90 in turn.</summary>
    private static double Varied(int index) => 30 * (index % 3 + 1);

    private static SkUiVirtualScrollView List(IEnumerable<Row> rows, SkUiVirtualScrollMode mode, bool horizontal = false)
    {
        var list = new SkUiVirtualScrollView
        {
            Orientation = horizontal ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical,
            ItemsSource = rows,
            ItemTemplate = new DataTemplate(() => new RowView(horizontal)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10),
            VirtualScrollMode = mode
        };
        return list;
    }

    /// <summary>Lays the list out at 300 × 500, twice: a loop places its first item with the first arrange, and the scroller takes the extent back with the next.</summary>
    private static SkUiVirtualScrollView Shown(SkUiVirtualScrollView list)
    {
        SkUiTestHelpers.Arrange(list, Width, Height);
        SkUiTestHelpers.Arrange(list, Width, Height);
        return list;
    }

    private static void Relayout(SkUiVirtualScrollView list) => SkUiTestHelpers.Arrange(list, Width, Height);

    /// <summary>Scrolls along the list by <paramref name="delta"/> and lays it out again.</summary>
    private static void ScrollBy(SkUiVirtualScrollView list, double delta)
    {
        if (list.Orientation == ScrollOrientation.Horizontal)
            list.ScrollTo(list.ScrollX + delta, 0);
        else
            list.ScrollTo(0, list.ScrollY + delta);
        Relayout(list);
    }

    /// <summary>The items whose views show in a vertical list, with where each starts on screen, top to bottom.</summary>
    private static List<(int Item, double Start)> OnScreen(SkUiVirtualScrollView list)
    {
        var shown = new List<(int Item, double Start)>();
        foreach (var view in list.Items.RealizedViews.Cast<View>())
        {
            var start = view.Frame.Y + list.Items.Frame.Y - list.ScrollY;
            if (start < Height - 0.5 && start + view.Frame.Height > 0.5)
                shown.Add((((Row)view.BindingContext).Index, Math.Round(start, 3)));
        }
        return [.. shown.OrderBy(entry => entry.Start)];
    }

    [Fact]
    public void LoopStartsAtTheFirstItemWithTheLastBeforeIt()
    {
        var list = Shown(List(Rows(20, _ => 50), SkUiVirtualScrollMode.Loop));

        var copies = list.Items.Engine.Copies;
        Assert.True(copies >= 3 && copies % 2 == 1, $"copies {copies}");
        Assert.Equal(copies * 20 * 50, list.ContentSize.Height, 3);
        Assert.Equal([.. Enumerable.Range(0, 10).Select(item => (item, item * 50d))], OnScreen(list));
        Assert.Equal((0, 9), (list.FirstVisibleIndex, list.LastVisibleIndex));
        Assert.True(list.ScrollY > 0, "the strip starts at its middle copy");

        ScrollBy(list, -120);
        Assert.Equal((17, -30d), OnScreen(list)[0]);
        Assert.Equal((0, 120d), OnScreen(list)[3]);
        Assert.Equal((17, 7), (list.FirstVisibleIndex, list.LastVisibleIndex));
        // The views report items, not slots.
        Assert.Equal(19, list.Items.IndexOfRealizedView(list.GetRealizedView(19)!));
    }

    [Fact]
    public void LoopShowsTheFirstItemAfterTheLastWithNoGap()
    {
        var list = Shown(List(Rows(20, _ => 50), SkUiVirtualScrollMode.Loop));

        ScrollBy(list, 800);
        var shown = OnScreen(list);
        Assert.Equal([16, 17, 18, 19, 0, 1, 2, 3, 4, 5], shown.Select(entry => entry.Item));
        Assert.Equal([.. Enumerable.Range(0, 10).Select(step => step * 50d)], shown.Select(entry => entry.Start));
        // The first round ends between the first and last visible items.
        Assert.Equal((16, 5), (list.FirstVisibleIndex, list.LastVisibleIndex));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void LoopMovesBackByWholeRoundsWithoutMovingWhatShows(int direction)
    {
        var list = Shown(List(Rows(20, _ => 50), SkUiVirtualScrollMode.Loop));
        var home = list.ScrollY;
        const double cycle = 20 * 50;
        var travel = 0d;
        var lowest = home;
        var highest = home;

        // Ten rounds in steps of 175 DIPs: the strip moves back every three quarters of a round.
        for (var step = 0; step < 10 * cycle / 175; step++)
        {
            ScrollBy(list, direction * 175);
            travel += direction * 175;
            var expected = ((travel % cycle) + cycle) % cycle;
            var first = OnScreen(list)[0];
            Assert.Equal((int)(expected / 50), first.Item);
            Assert.Equal(-(expected % 50), first.Start, 3);
            lowest = Math.Min(lowest, list.ScrollY);
            highest = Math.Max(highest, list.ScrollY);
        }
        Assert.True(highest - lowest < 2 * cycle, $"the offset stayed near the middle copy: {lowest}..{highest} around {home}");
        Assert.Equal(list.Items.Engine.Copies * cycle, list.ContentSize.Height, 3);
    }

    [Fact]
    public void AFlingRunsOnThroughTheLoopMovingBack()
    {
        // A round of 500 DIPs: a fast fling crosses many, and the strip moves back several times while it runs.
        var list = List(Rows(10, _ => 50), SkUiVirtualScrollMode.Loop);
        using var surface = new SkUiTestSurface(list, (int)Width, (int)Height);
        surface.Frame(0);
        surface.Frame(5);
        list.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 450), TimeSpan.FromMilliseconds(20)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 300), TimeSpan.FromMilliseconds(30)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 150), TimeSpan.FromMilliseconds(40)));
        list.Touch(new(1, SkUiTouchAction.Released, new Point(50, 150), TimeSpan.FromMilliseconds(45)));
        Assert.True(list.IsMotionRunning);

        var movedBack = 0;
        var previous = list.ScrollY;
        for (var time = 60; time <= 600; time += 16)
        {
            surface.Frame(time);
            if (list.ScrollY < previous)
                movedBack++;
            previous = list.ScrollY;
            // What shows is realized, in order and with no gap: items one after another round the loop.
            var shown = OnScreen(list);
            Assert.True(shown.Count >= 10, $"{shown.Count} items show at {time} ms");
            Assert.InRange(shown[0].Start, -50d, 0d);
            for (var index = 1; index < shown.Count; index++)
            {
                Assert.Equal((shown[index - 1].Item + 1) % 10, shown[index].Item);
                Assert.Equal(shown[index - 1].Start + 50, shown[index].Start, 3);
            }
        }
        Assert.True(list.IsMotionRunning, "the fling was not stopped by the strip moving back");
        Assert.True(movedBack > 0, "the strip moved back while the fling ran");
        Assert.Equal(list.ScrollY, ((ISkUiRenderable)list).RenderState.Node.Props.ChildrenOffsetY, 0);
    }

    [Fact]
    public void AFlingThroughALoopEndsSnappedToAnItem()
    {
        var list = List(Rows(7, Varied), SkUiVirtualScrollMode.Loop);
        list.SnapPointsType = SnapPointsType.Mandatory;
        list.SnapPointsAlignment = SnapPointsAlignment.Start;
        using var surface = new SkUiTestSurface(list, (int)Width, (int)Height);
        surface.Frame(0);
        surface.Frame(5);
        list.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 450), TimeSpan.FromMilliseconds(20)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 380), TimeSpan.FromMilliseconds(30)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 310), TimeSpan.FromMilliseconds(40)));
        list.Touch(new(1, SkUiTouchAction.Released, new Point(50, 310), TimeSpan.FromMilliseconds(45)));
        Assert.True(list.IsMotionRunning);
        var time = 60;
        for (; time <= 5000 && list.IsMotionRunning; time += 16)
            surface.Frame(time);
        surface.Frame(time + 16);

        Assert.False(list.IsMotionRunning);
        var first = OnScreen(list)[0];
        Assert.Equal(0, first.Start, 1);
    }

    [Fact]
    public void LoopWrapsItemsOfAnySize()
    {
        // 30, 60, 90, 30, 60, 90, 30: a round of 390 DIPs.
        var list = Shown(List(Rows(7, Varied), SkUiVirtualScrollMode.Loop));
        Assert.Equal([(0, 0d), (1, 30d), (2, 90d), (3, 180d), (4, 210d), (5, 270d), (6, 360d), (0, 390d), (1, 420d), (2, 480d)], OnScreen(list));

        ScrollBy(list, -30);
        Assert.Equal([(6, 0d), (0, 30d), (1, 60d), (2, 120d)], OnScreen(list).Take(4));

        // Several rounds back and forth: every copy has the measured sizes.
        ScrollBy(list, -3 * 390 + 30);
        Assert.Equal([(0, 0d), (1, 30d), (2, 90d)], OnScreen(list).Take(3));
        ScrollBy(list, 5 * 390 + 90);
        Assert.Equal([(2, 0d), (3, 90d)], OnScreen(list).Take(2));
    }

    [Fact]
    public void LoopScrollsToAnItemTheShorterWayRound()
    {
        var list = Shown(List(Rows(20, _ => 50), SkUiVirtualScrollMode.Loop));
        var start = list.ScrollY;

        list.ScrollToIndex(19, ScrollToPosition.Start, animated: false);
        Relayout(list);
        Assert.Equal(start - 50, list.ScrollY, 3);
        Assert.Equal((19, 0d), OnScreen(list)[0]);

        list.ScrollToIndex(3, ScrollToPosition.Start, animated: false);
        Relayout(list);
        Assert.Equal(start + 150, list.ScrollY, 3);
        Assert.Equal((3, 0d), OnScreen(list)[0]);
    }

    [Fact]
    public void LoopOfOneItemFillsTheViewportWithIt()
    {
        var list = Shown(List(Rows(1, _ => 100), SkUiVirtualScrollMode.Loop));

        Assert.Equal([(0, 0d), (0, 100d), (0, 200d), (0, 300d), (0, 400d)], OnScreen(list));
        Assert.NotNull(list.GetRealizedView(0));
        Assert.Equal((0, 0), (list.FirstVisibleIndex, list.LastVisibleIndex));
        ScrollBy(list, -2550);
        Assert.Equal((0, -50d), OnScreen(list)[0]);
    }

    [Fact]
    public void LoopOfItemsThatMeasureNothingCreatesAFewViews()
    {
        // Rows hidden or waiting for data: a round of no length. Each copy shows at once, so the strip must stay short.
        var list = Shown(List(Rows(2, _ => 0), SkUiVirtualScrollMode.Loop));

        Assert.Equal(2, list.Items.RealizedViews.Count());
        ScrollBy(list, 300);
        Assert.Equal(2, list.Items.RealizedViews.Count());

        // Once the rows get a size, the loop fills the viewport as any other.
        list.ItemsSource = Rows(2, _ => 50);
        Relayout(list);
        Relayout(list);
        Assert.Equal([.. Enumerable.Range(0, 10).Select(step => (step % 2, step * 50d))], OnScreen(list));
    }

    /// <summary>A row whose height changes in place (its data arriving).</summary>
    private sealed class GrowingRow : System.ComponentModel.INotifyPropertyChanged
    {
        private static readonly System.ComponentModel.PropertyChangedEventArgs HeightChanged = new(nameof(Height));

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public double Height
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, HeightChanged);
            }
        }
    }

    [Fact]
    public void LoopOfItemsThatGrowInPlaceFillsTheViewport()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher(); // the binding's change notifications
        GrowingRow[] rows = [new(), new()];
        var list = new SkUiVirtualScrollView
        {
            ItemsSource = rows,
            ItemTemplate = new DataTemplate(() =>
            {
                var box = new SkUiBox();
                box.SetBinding(VisualElement.HeightRequestProperty, nameof(GrowingRow.Height));
                return box;
            }),
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10),
            VirtualScrollMode = SkUiVirtualScrollMode.Loop
        };
        Shown(list);
        Assert.Equal(2, list.Items.RealizedViews.Count());

        // The same items, measured again at their new height: the strip and what shows follow.
        foreach (var row in rows)
            row.Height = 50;
        Relayout(list);
        Relayout(list);
        var shown = new List<(object Row, double Top)>();
        foreach (var view in list.Items.RealizedViews.Cast<View>())
        {
            var top = Math.Round(view.Frame.Y + list.Items.Frame.Y - list.ScrollY, 3);
            if (top < Height - 0.5 && top + view.Frame.Height > 0.5)
                shown.Add((view.BindingContext, top));
        }
        shown.Sort((a, b) => a.Top.CompareTo(b.Top));
        Assert.Equal(10, shown.Count);
        for (var index = 0; index < shown.Count; index++)
        {
            Assert.Equal(shown[0].Top + index * 50, shown[index].Top, 3);
            Assert.Same(rows[(Array.IndexOf(rows, shown[0].Row) + index) % 2], shown[index].Row);
        }
        Assert.InRange(shown[0].Top, -50d, 0d);
    }

    [Fact]
    public void LoopKeepsTheFirstItemThatShowsWhenItemsChange()
    {
        var rows = Rows(10, _ => 50);
        var list = Shown(List(rows, SkUiVirtualScrollMode.Loop));
        ScrollBy(list, 160);
        Assert.Equal((3, -10d), OnScreen(list)[0]);
        var third = rows[3];

        rows.Insert(0, new Row(100, 50));
        Relayout(list);
        Assert.Equal((3, -10d), OnScreen(list)[0]);
        Assert.Same(third, ((View)list.GetRealizedView(4)!).BindingContext);
        Assert.Equal(11, list.ItemCount);

        rows.RemoveAt(4); // the item that showed first: the next one takes its place
        Relayout(list);
        Assert.Equal((4, -10d), OnScreen(list)[0]);
        Assert.Equal(10, list.ItemCount);

        rows.Move(9, 0);
        Relayout(list);
        Assert.Equal((4, -10d), OnScreen(list)[0]);
        Assert.Equal(9, ((Row)((View)list.GetRealizedView(0)!).BindingContext).Index);
    }

    /// <summary>The views that show, with the row each shows, top to bottom.</summary>
    private static List<(Row Row, View View)> ShownViews(SkUiVirtualScrollView list)
    {
        var shown = new List<(Row Row, View View, double Start)>();
        foreach (var view in list.Items.RealizedViews.Cast<View>())
        {
            var start = view.Frame.Y + list.Items.Frame.Y - list.ScrollY;
            if (start < Height - 0.5 && start + view.Frame.Height > 0.5)
                shown.Add(((Row)view.BindingContext, view, start));
        }
        return [.. shown.OrderBy(entry => entry.Start).Select(entry => (entry.Row, entry.View))];
    }

    /// <summary>A loop of 20 rows of 50 (a round longer than the viewport), scrolled so row 3 shows first, 10 DIPs cut off.</summary>
    private static (SkUiVirtualScrollView List, ObservableCollection<Row> Rows, Func<int> Created) ScrolledLoop()
    {
        var created = 0;
        var rows = Rows(20, _ => 50);
        var list = List(rows, SkUiVirtualScrollMode.Loop);
        list.ItemTemplate = new DataTemplate(() =>
        {
            created++;
            return new RowView(horizontal: false);
        });
        Shown(list);
        ScrollBy(list, 160);
        Assert.Equal((3, -10d), OnScreen(list)[0]);
        return (list, rows, () => created);
    }

    /// <summary>Each row that showed before and still shows is shown by the same view.</summary>
    private static void AssertKeptViews(List<(Row Row, View View)> before, List<(Row Row, View View)> after)
    {
        var kept = 0;
        foreach (var (row, view) in after)
            if (before.FirstOrDefault(entry => ReferenceEquals(entry.Row, row)) is { View: { } old })
            {
                Assert.Same(old, view);
                kept++;
            }
        Assert.True(kept >= before.Count - 2, $"{kept} of {before.Count} views kept");
    }

    [Theory]
    [InlineData(1)] // before what shows
    [InlineData(6)] // among what shows
    [InlineData(15)] // after it, in the next round's direction
    public void LoopInsertionsKeepTheRealizedViews(int index)
    {
        var (list, rows, created) = ScrolledLoop();
        var before = ShownViews(list);
        var released = new List<object?>();
        list.Items.ItemReleased += (_, e) => released.Add(e.Item);
        var createdBefore = created();

        rows.Insert(index, new Row(100, 50));
        Relayout(list);

        Assert.Equal((3, -10d), OnScreen(list)[0]);
        AssertKeptViews(before, ShownViews(list));
        Assert.DoesNotContain(released, item => before.Any(entry => ReferenceEquals(entry.Row, item)));
        Assert.True(created() - createdBefore <= 3, $"{created() - createdBefore} views created"); // the new row's, a copy or two at most
        if (index == 6)
            Assert.Contains(ShownViews(list), entry => entry.Row.Index == 100);
    }

    [Fact]
    public void LoopRemovalsReleaseOnlyTheRemovedItemsViews()
    {
        var (list, rows, created) = ScrolledLoop();
        var before = ShownViews(list);
        var removed = rows[6];
        var released = new List<object?>();
        list.Items.ItemReleased += (_, e) => released.Add(e.Item);
        var createdBefore = created();

        rows.RemoveAt(6);
        Relayout(list);

        Assert.Equal((3, -10d), OnScreen(list)[0]);
        Assert.Contains(removed, released);
        Assert.DoesNotContain(released, item => !ReferenceEquals(item, removed) && before.Any(entry => ReferenceEquals(entry.Row, item)));
        Assert.DoesNotContain(ShownViews(list), entry => ReferenceEquals(entry.Row, removed));
        AssertKeptViews(before, ShownViews(list));
        Assert.True(created() - createdBefore <= 2, $"{created() - createdBefore} views created"); // the row moving up into view
    }

    [Fact]
    public void LoopReplacementsRebindOnlyTheReplacedItemsViews()
    {
        var (list, rows, _) = ScrolledLoop();
        var before = ShownViews(list);
        var old = rows[6];

        rows[6] = new Row(200, 50);
        Relayout(list);

        var after = ShownViews(list);
        Assert.Equal((3, -10d), OnScreen(list)[0]);
        Assert.Equal(before.Select(entry => entry.Row.Index == 6 ? 200 : entry.Row.Index), after.Select(entry => entry.Row.Index));
        for (var position = 0; position < after.Count; position++)
            if (!ReferenceEquals(before[position].Row, old))
                Assert.Same(before[position].View, after[position].View);
    }

    [Fact]
    public void LoopMovesKeepTheOtherItemsViews()
    {
        var (list, rows, _) = ScrolledLoop();
        var before = ShownViews(list);
        var moved = rows[6];

        rows.Move(6, 16);
        Relayout(list);

        Assert.Equal((3, -10d), OnScreen(list)[0]);
        var after = ShownViews(list);
        Assert.DoesNotContain(after, entry => ReferenceEquals(entry.Row, moved));
        AssertKeptViews([.. before.Where(entry => !ReferenceEquals(entry.Row, moved))], after);
    }

    /// <summary>Rows that can insert many in one change (one Add event with all of them).</summary>
    private sealed class RangeRows(IEnumerable<Row> rows) : ObservableCollection<Row>(rows)
    {
        public void InsertRange(int index, IReadOnlyList<Row> added)
        {
            for (var offset = 0; offset < added.Count; offset++)
                Items.Insert(index + offset, added[offset]);
            OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                System.Collections.Specialized.NotifyCollectionChangedAction.Add, added.ToList(), index));
        }
    }

    [Fact]
    public void ALargeLoopInsertionAmongWhatShowsRealizesOnlyWhatShows()
    {
        var created = 0;
        var rows = new RangeRows(Rows(20, _ => 50));
        var list = List(rows, SkUiVirtualScrollMode.Loop);
        list.ItemTemplate = new DataTemplate(() =>
        {
            created++;
            return new RowView(horizontal: false);
        });
        Shown(list);
        ScrollBy(list, 160);
        var before = ShownViews(list);
        var createdBefore = created;

        rows.InsertRange(6, [.. Enumerable.Range(0, 500).Select(item => new Row(1000 + item, 50))]);
        Relayout(list);

        Assert.Equal((3, -10d), OnScreen(list)[0]);
        Assert.Equal(520, list.ItemCount);
        // The views before the gap stay; the 500 new rows are not all realized, only what shows and its prefetch.
        AssertKeptViews([.. before.Where(entry => entry.Row.Index < 6)], ShownViews(list));
        Assert.True(created - createdBefore < 40, $"{created - createdBefore} views created");
        Assert.Contains(ShownViews(list), entry => entry.Row.Index == 1000);
    }

    [Fact]
    public void AShortLoopsInsertionRealizesOnlyWhatShows()
    {
        // Three rows repeat in every copy of the strip: an insertion makes a gap in each copy, which add up to far more new
        // views than the window needs although each is small.
        var created = 0;
        var rows = new RangeRows(Rows(3, _ => 50));
        var list = List(rows, SkUiVirtualScrollMode.Loop);
        list.ItemTemplate = new DataTemplate(() =>
        {
            created++;
            return new RowView(horizontal: false);
        });
        Shown(list);
        ScrollBy(list, 60);
        var createdBefore = created;
        Assert.True(createdBefore > 20, $"{createdBefore} views realized before");

        rows.InsertRange(1, [.. Enumerable.Range(0, createdBefore).Select(item => new Row(1000 + item, 50))]);
        Relayout(list);

        Assert.Equal(3 + createdBefore, list.ItemCount);
        Assert.True(created - createdBefore < 40, $"{created - createdBefore} views created");
    }

    [Fact]
    public void CoreLoopInsertionsKeepTheRealizedNodes()
    {
        var rows = Rows(20, _ => 50);
        var created = 0;
        var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(rows).SetPrefetchBudget(TimeSpan.FromSeconds(10))
            .SetItemFactory(_ => { created++; return new SkUiCoreBox(); }, static (node, item) => node.SetHeight(((Row)item!).Length))
            .SetVirtualScrollMode(SkUiVirtualScrollMode.Loop);
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never).SetOverscroll(SkUiOverscrollMode.None);
        scroller.SetContent(stack);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, Width, Height);
        SkUiTestHelpers.Arrange(host, Width, Height);
        scroller.ScrollTo(0, scroller.ScrollY + 160);
        SkUiTestHelpers.Arrange(host, Width, Height);
        var nodes = Enumerable.Range(3, 8).Select(item => stack.GetRealizedNode(item)).ToList();
        Assert.All(nodes, Assert.NotNull);
        var createdBefore = created;

        rows.Insert(6, new Row(100, 50));
        rows.RemoveAt(1);
        SkUiTestHelpers.Arrange(host, Width, Height);

        // Items 3..5 moved up by one (the removal), 6..10 stayed (the insertion before them).
        for (var item = 3; item <= 10; item++)
        {
            var index = item <= 5 ? item - 1 : item;
            Assert.Same(nodes[item - 3], stack.GetRealizedNode(index));
        }
        Assert.True(created - createdBefore <= 3, $"{created - createdBefore} nodes created");
        Assert.Equal(2, stack.FirstVisibleIndex);
    }

    [Fact]
    public void SwitchingToAndFromLoopKeepsWhatShows()
    {
        var list = Shown(List(Rows(100, _ => 50), SkUiVirtualScrollMode.Normal));
        list.ScrollTo(0, 1010);
        Relayout(list);
        Assert.Equal((20, -10d), OnScreen(list)[0]);

        list.VirtualScrollMode = SkUiVirtualScrollMode.Loop;
        Relayout(list);
        Relayout(list);
        Assert.Equal((20, -10d), OnScreen(list)[0]);
        ScrollBy(list, -1100);
        Assert.Equal((98, -10d), OnScreen(list)[0]);
        ScrollBy(list, 500);
        Assert.Equal((8, -10d), OnScreen(list)[0]);

        list.VirtualScrollMode = SkUiVirtualScrollMode.Normal;
        Relayout(list);
        Relayout(list);
        Assert.Equal((8, -10d), OnScreen(list)[0]);
        Assert.Equal(8 * 50 + 10, list.ScrollY, 3);
        Assert.Equal(100 * 50, list.ContentSize.Height, 3);
    }

    [Fact]
    public void LeavingALoopReleasesItsViewsAsTheirItems()
    {
        var list = Shown(List(Rows(3, _ => 50), SkUiVirtualScrollMode.Loop));
        Assert.True(list.Items.Engine.Copies > 1);
        var released = new List<(int Index, object? Item)>();
        list.Items.ItemReleased += (_, e) => released.Add((e.Index, e.Item));

        list.VirtualScrollMode = SkUiVirtualScrollMode.Normal;
        Relayout(list);

        Assert.NotEmpty(released);
        var rows = (IList<Row>)list.ItemsSource!;
        Assert.All(released, release => Assert.Same(rows[release.Index], release.Item));
    }

    [Fact]
    public void LoopNeverLoadsMoreNorReachesTheThreshold()
    {
        var loads = 0;
        var thresholds = 0;
        var list = List(Rows(10, _ => 50), SkUiVirtualScrollMode.Loop);
        list.LoadMoreMode = SkUiLoadMoreMode.Auto;
        list.LoadMoreCommand = new Command(() => loads++);
        list.RemainingItemsThreshold = 2;
        list.RemainingItemsThresholdReached += (_, _) => thresholds++;
        Shown(list);

        for (var step = 0; step < 40; step++)
            ScrollBy(list, 130);
        Assert.Equal(0, loads);
        Assert.Equal(0, thresholds);
        Assert.Equal(SkUiLoadMoreMode.None, list.Items.EffectiveLoadMoreMode);
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void HorizontalLoopWrapsInTheReadingDirection(FlowDirection direction)
    {
        var list = List(Rows(12, _ => 50), SkUiVirtualScrollMode.Loop, horizontal: true);
        list.FlowDirection = direction;
        SkUiTestHelpers.Arrange(list, Height, Width);
        SkUiTestHelpers.Arrange(list, Height, Width);

        // Height (500) is the viewport's length here: the list is arranged 500 wide.
        var shown = OnScreenHorizontal(list, Height);
        Assert.Equal([.. Enumerable.Range(0, 10).Select(item => (item, item * 50d))], shown);

        // Back past the start, in the reading direction: the last item comes before the first.
        var back = direction == FlowDirection.RightToLeft ? 70 : -70;
        list.ScrollTo(list.ScrollX + back, 0);
        SkUiTestHelpers.Arrange(list, Height, Width);
        Assert.Equal([(10, -30d), (11, 20d), (0, 70d)], OnScreenHorizontal(list, Height).Take(3));
    }

    /// <summary>Lays a horizontal list out 500 × 300, twice (as <see cref="Shown"/>).</summary>
    private static void ArrangeHorizontal(SkUiVirtualScrollView list)
    {
        SkUiTestHelpers.Arrange(list, Height, Width);
        SkUiTestHelpers.Arrange(list, Height, Width);
    }

    /// <summary>The items of a loop of <paramref name="count"/> <see cref="Varied"/> ones follow each other from edge to edge.</summary>
    private static void AssertWrapsAcross(SkUiVirtualScrollView list, int count)
    {
        var shown = OnScreenHorizontal(list, Height);
        Assert.True(shown[0].Start <= 0.5, $"starts at {shown[0].Start}");
        for (var position = 1; position < shown.Count; position++)
        {
            var before = shown[position - 1];
            Assert.Equal((before.Item + 1) % count, shown[position].Item);
            Assert.Equal(before.Start + Varied(before.Item), shown[position].Start, 0.01);
        }
        Assert.True(shown[^1].Start + Varied(shown[^1].Item) >= Height - 0.5, $"ends at {shown[^1]}");
    }

    [Theory]
    [InlineData(12, 0)]
    [InlineData(12, 1330)] // rounds away from the first item
    [InlineData(1000, 0)]
    public void ALoopCanChangeItsDirection(int count, double scrolled)
    {
        // The direction mirrors the window at once, many rounds away: moving back by rounds put the realized slots off the strip
        // (an IndexOutOfRangeException in the next anchor).
        var list = List(Rows(count, Varied), SkUiVirtualScrollMode.Loop, horizontal: true);
        ArrangeHorizontal(list);
        for (var left = scrolled; left > 0; left -= 70)
        {
            list.ScrollTo(list.ScrollX + 70, 0);
            ArrangeHorizontal(list);
        }

        foreach (var direction in new[] { FlowDirection.RightToLeft, FlowDirection.LeftToRight, FlowDirection.RightToLeft })
        {
            list.FlowDirection = direction;
            ArrangeHorizontal(list);
            AssertWrapsAcross(list, count);
            // Turned right to left, a scroller goes to its start: the first item, at the right edge.
            if (direction == FlowDirection.RightToLeft)
                Assert.Equal((0, 0d), OnScreenHorizontal(list, Height)[0]);
        }
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void ALoopScrolledToEitherEndOfItsStripMovesBack(FlowDirection direction)
    {
        // A jump by more rounds than lie beside the realized slots.
        var list = List(Rows(12, Varied), SkUiVirtualScrollMode.Loop, horizontal: true);
        list.FlowDirection = direction;
        ArrangeHorizontal(list);
        foreach (var end in new[] { 1e9, 0, 1e9 })
        {
            list.ScrollTo(end, 0);
            ArrangeHorizontal(list);
            AssertWrapsAcross(list, 12);
        }
    }

    /// <summary>Items showing along a horizontal list <paramref name="viewport"/> wide, from the reading start (right to left, the right edge).</summary>
    private static List<(int Item, double Start)> OnScreenHorizontal(SkUiVirtualScrollView list, double viewport)
    {
        var rightToLeft = list.FlowDirection == FlowDirection.RightToLeft;
        var shown = new List<(int Item, double Start)>();
        foreach (var view in list.Items.RealizedViews.Cast<View>())
        {
            var left = view.Frame.X + list.Items.Frame.X - list.ScrollX;
            var start = rightToLeft ? viewport - left - view.Frame.Width : left;
            if (start < viewport - 0.5 && start + view.Frame.Width > 0.5)
                shown.Add((((Row)view.BindingContext).Index, Math.Round(start, 3)));
        }
        return [.. shown.OrderBy(entry => entry.Start)];
    }

    /// <summary>
    /// With a large release factor the realized views reach the strip's ends: those pushed past one as the strip moves back
    /// are released, and leave what is drawn in the same frame, also when the pass realizes nothing else.
    /// </summary>
    [Fact]
    public void ViewsReleasedAsALoopMovesBackLeaveTheDrawnChildren()
    {
        var list = List(Rows(12, _ => 50), SkUiVirtualScrollMode.Loop);
        list.ReleaseFactor = 1e6;
        list.PrefetchFactor = 0;
        Shown(list);
        var frames = new Queue<Action>();
        using var renderer = new SkUiFrameRenderer(list, frames.Enqueue, () => { }, () => { });
        var releasedOnly = 0;
        for (var step = 0; step < 400; step++)
        {
            var before = list.Items.RealizedViews.Count();
            ScrollBy(list, step < 200 ? 90 : -90);
            renderer.RequestFrame();
            while (frames.TryDequeue(out var frame))
                frame();
            var realized = list.Items.RealizedViews.Count();
            if (realized < before)
                releasedOnly++;
            Assert.Equal(realized, ((ISkUiRenderable)list.Items).RenderState.CommittedSources.Length);
        }
        Assert.True(releasedOnly > 0, "a step released views without realizing as many");
    }

    [Fact]
    public void AShownCoreLoopTurnedRightToLeftStartsAtItsFirstItem()
    {
        var stack = new SkUiCoreVirtualStackLayout().SetOrientation(StackOrientation.Horizontal).SetItemsSource(Rows(200, _ => 50))
            .SetPrefetchBudget(TimeSpan.FromSeconds(10))
            .SetItemFactory(_ => new SkUiCoreBox(), static (node, item) => node.SetWidth(((Row)item!).Length))
            .SetVirtualScrollMode(SkUiVirtualScrollMode.Loop);
        var scroller = new SkUiCoreScrollView().SetOrientation(ScrollOrientation.Horizontal).SetOverscroll(SkUiOverscrollMode.None);
        scroller.SetContent(stack);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, Height, Width);
        SkUiTestHelpers.Arrange(host, Height, Width);

        scroller.SetFlowDirection(FlowDirection.RightToLeft);
        SkUiTestHelpers.Arrange(host, Height, Width);
        SkUiTestHelpers.Arrange(host, Height, Width);
        Assert.Equal((0, 9), (stack.FirstVisibleIndex, stack.LastVisibleIndex));
        Assert.Equal(Height, stack.GetRealizedNode(0)!.Frame.Right + stack.Frame.X - scroller.ScrollX, 3);
    }

    [Fact]
    public void CoreStackLoopsToo()
    {
        var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(Rows(8, _ => 50)).SetPrefetchBudget(TimeSpan.FromSeconds(10))
            .SetItemFactory(_ => new SkUiCoreBox(), static (node, item) => node.SetHeight(((Row)item!).Length))
            .SetVirtualScrollMode(SkUiVirtualScrollMode.Loop);
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never).SetOverscroll(SkUiOverscrollMode.None);
        scroller.SetContent(stack);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, Width, Height);
        SkUiTestHelpers.Arrange(host, Width, Height);

        double ScreenTop(int item) => stack.GetRealizedNode(item)!.Frame.Y + stack.Frame.Y - scroller.ScrollY;
        Assert.Equal(0, ScreenTop(0), 3);
        Assert.Equal((0, 1), (stack.FirstVisibleIndex, stack.LastVisibleIndex)); // 8 items of 50 and 2 of the next round

        scroller.ScrollTo(0, scroller.ScrollY - 75);
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(-25, ScreenTop(6), 3);
        Assert.Equal(25, ScreenTop(7), 3);
        Assert.Equal(75, ScreenTop(0), 3);
        Assert.Equal(6, stack.FirstVisibleIndex);
        Assert.Equal(8, stack.ItemCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetVirtualScrollMode((SkUiVirtualScrollMode)42));
    }

    [Fact]
    public void InfiniteFeedLoadsMoreAtTheEndWithoutALoadMoreMode()
    {
        var rows = Rows(20, _ => 50);
        var list = List(rows, SkUiVirtualScrollMode.InfiniteFeed);
        var loads = 0;
        list.LoadMoreCommand = new Command(() =>
        {
            loads++;
            foreach (var row in Rows(20, _ => 50))
                rows.Add(row with { Index = rows.Count });
            list.IsLoadMoreActive = false;
        });
        Shown(list);
        Assert.Equal(SkUiLoadMoreMode.None, list.LoadMoreMode);
        Assert.Equal(SkUiLoadMoreMode.Auto, list.Items.EffectiveLoadMoreMode);
        Assert.Equal(0, loads);

        list.ScrollTo(0, 20 * 50 - Height);
        Relayout(list);
        Assert.Equal(1, loads);
        Assert.Equal(40, list.ItemCount);

        // The same list in the normal mode does not load on its own.
        list.VirtualScrollMode = SkUiVirtualScrollMode.Normal;
        list.ScrollTo(0, 40 * 50 - Height);
        Relayout(list);
        Assert.Equal(1, loads);
        Assert.Equal(SkUiLoadMoreMode.None, list.Items.EffectiveLoadMoreMode);
    }

    [Fact]
    public void InfiniteFeedEstimatesReleasedItemsAgainAndKeepsWhatShowsInPlace()
    {
        var list = Shown(List(Rows(2000, Varied), SkUiVirtualScrollMode.InfiniteFeed));

        // Steps of 37 DIPs: whatever showed first moves by exactly that, however the sizes behind it are forgotten.
        for (var step = 0; step < 400; step++)
        {
            var (item, start) = OnScreen(list)[0];
            ScrollBy(list, 37);
            var now = OnScreen(list).FirstOrDefault(entry => entry.Item == item);
            if (now != default)
                Assert.Equal(start - 37, now.Start, 3);
        }
        var sizes = list.Items.Sizes;
        var first = list.FirstVisibleIndex;
        Assert.True(first > 200, $"scrolled to item {first}");
        Assert.False(sizes.IsMeasured(0));
        Assert.False(sizes.IsMeasured(first / 2));
        Assert.True(sizes.IsMeasured(first));
        // No gap between the items that show.
        var shown = OnScreen(list);
        for (var index = 1; index < shown.Count; index++)
            Assert.Equal(shown[index - 1].Start + Varied(shown[index - 1].Item), shown[index].Start, 3);

        // Back up: re-measured items keep what shows in place too.
        for (var step = 0; step < 100; step++)
        {
            var (item, start) = OnScreen(list)[0];
            ScrollBy(list, -41);
            var now = OnScreen(list).FirstOrDefault(entry => entry.Item == item);
            if (now != default)
                Assert.Equal(start + 41, now.Start, 3);
        }
    }

    [Fact]
    public void NormalModeKeepsTheSizesOfReleasedItems()
    {
        var list = Shown(List(Rows(2000, Varied), SkUiVirtualScrollMode.Normal));
        for (var step = 0; step < 100; step++)
            ScrollBy(list, 97);
        Assert.True(list.Items.Sizes.IsMeasured(0));
    }

    [Fact]
    public void VirtualScrollModeIsValidatedAndForwarded()
    {
        var list = new SkUiVirtualScrollView();
        Assert.Equal(SkUiVirtualScrollMode.Normal, list.VirtualScrollMode);
        list.SetVirtualScrollMode(SkUiVirtualScrollMode.Loop);
        Assert.Equal(SkUiVirtualScrollMode.Loop, list.Items.VirtualScrollMode);
        list.VirtualScrollMode = (SkUiVirtualScrollMode)42; // ignored, as MAUI ignores invalid values
        Assert.Equal(SkUiVirtualScrollMode.Loop, list.Items.VirtualScrollMode);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.SetVirtualScrollMode((SkUiVirtualScrollMode)42));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Items.SetVirtualScrollMode((SkUiVirtualScrollMode)42));
    }
}
