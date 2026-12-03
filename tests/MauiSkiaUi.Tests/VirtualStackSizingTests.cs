using System.Collections.ObjectModel;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The virtual stack's prefetch distance in DIPs and item sizes from the app (1.20 L2):
/// <see cref="SkUiVirtualVerticalStackLayoutBase.PrefetchDistance"/> and <see cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize"/>,
/// on the layout and forwarded by <see cref="SkUiVirtualScrollView"/> (and the collection view for the distance).
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class VirtualStackSizingTests
{
    private sealed record Row(int Index, double Height);

    /// <summary>
    /// A view that measures 10 × 10 DIPs whatever its item says, with no size requests (which would keep its frame at that
    /// size inside a larger slot): only a queried size gives it another length.
    /// </summary>
    private sealed class ShortRowView : SkUiView
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(10, 10);
    }

    private static readonly DataTemplate ShortRowTemplate = new(() => new ShortRowView());

    private static List<Row> Rows(int count, Func<int, double> height) => Enumerable.Range(0, count).Select(index => new Row(index, height(index))).ToList();

    /// <summary>Heights 30, 60, 90 in turn.</summary>
    private static double Varied(int index) => 30 * (index % 3 + 1);

    private static readonly TimeSpan Unlimited = TimeSpan.FromSeconds(10);

    private static readonly Func<int, object?, double> RowHeight = (_, item) => item is Row row ? row.Height : double.NaN;

    private static SkUiVirtualScrollView List(IEnumerable<Row> rows, Func<int, object?, double>? query = null)
    {
        var list = new SkUiVirtualScrollView
        {
            ItemsSource = rows,
            ItemTemplate = ShortRowTemplate,
            PrefetchBudget = Unlimited,
            QueryItemSize = query,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };
        return list;
    }

    private static double ScreenTop(SkUiVirtualScrollView list, int index) =>
        ((View)list.Items.GetRealizedView(index)!).Frame.Y + list.Items.Frame.Y - list.ScrollY;

    #region PrefetchDistance

    [Theory]
    [InlineData(-1, 19)] // default: one viewport (500) ahead
    [InlineData(0, 9)]
    [InlineData(100, 11)]
    [InlineData(1000, 29)]
    public void PrefetchDistanceReplacesTheFactorAhead(double distance, int last)
    {
        var list = List(Rows(1000, _ => 50));
        list.ItemExtent = 50;
        list.PrefetchDistance = distance;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal((0, last), list.Items.RealizedRange);
    }

    [Fact]
    public void PrefetchDistanceIsTheSameInEveryViewport()
    {
        var list = List(Rows(1000, _ => 50));
        list.ItemExtent = 50;
        list.PrefetchDistance = 200;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal((0, 13), list.Items.RealizedRange);

        // A taller viewport: the factor would prefetch further; the distance stays 200 DIPs (4 items).
        SkUiTestHelpers.Arrange(list, 300, 1000);
        Assert.Equal(23, list.Items.RealizedRange.Last);
    }

    [Fact]
    public void PrefetchDistanceRefusesWhatItCannotUse()
    {
        var layout = new SkUiVirtualVerticalStackLayout { PrefetchDistance = 120 };
        foreach (var invalid in new[] { -2, -0.5, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            layout.PrefetchDistance = invalid;
            Assert.Equal(120, layout.PrefetchDistance);
            Assert.Throws<ArgumentOutOfRangeException>(() => layout.SetPrefetchDistance(invalid));
        }
        Assert.Same(layout, layout.SetPrefetchDistance(-1));
        Assert.Equal(-1, layout.PrefetchDistance);
        Assert.Equal(-1d, SkUiVirtualVerticalStackLayoutBase.PrefetchDistanceProperty.DefaultValue);
    }

    [Fact]
    public void ScrollViewAndCollectionViewForwardPrefetchDistance()
    {
        var list = new SkUiVirtualScrollView();
        Assert.Equal(-1, list.PrefetchDistance);
        Assert.Same(list, list.SetPrefetchDistance(64));
        Assert.Equal(64, list.Items.PrefetchDistance);
        list.PrefetchDistance = -3; // refused by both
        Assert.Equal(64, list.PrefetchDistance);
        Assert.Equal(64, list.Items.PrefetchDistance);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.SetPrefetchDistance(double.NaN));

        var collection = new SkUiCollectionView { PrefetchDistance = 48 };
        Assert.Equal(48, collection.RowsLayout.PrefetchDistance);
        collection.PrefetchDistance = double.PositiveInfinity;
        Assert.Equal(48, collection.RowsLayout.PrefetchDistance);
        Assert.Equal(SkUiVirtualVerticalStackLayoutBase.PrefetchDistanceProperty.DefaultValue, SkUiCollectionView.PrefetchDistanceProperty.DefaultValue);
        Assert.Equal(SkUiVirtualVerticalStackLayoutBase.PrefetchDistanceProperty.DefaultValue, SkUiVirtualScrollView.PrefetchDistanceProperty.DefaultValue);
    }

    #endregion

    #region QueryItemSize

    [Fact]
    public void QueriedSizesAreKnownForEveryItemBeforeItIsCreated()
    {
        var rows = Rows(3000, Varied);
        var list = List(rows, RowHeight);
        SkUiTestHelpers.Arrange(list, 300, 500);

        var sizes = list.Items.Sizes;
        Assert.Equal(3000, sizes.MeasuredCount);
        Assert.Equal(rows.Sum(row => row.Height), list.Items.TotalLength, 3);
        Assert.Equal(rows.Sum(row => row.Height), list.ContentSize.Height, 3);
        // Items are arranged at the app's size, not at what their views measure (10).
        Assert.Equal(new Rect(0, 30 + 60 + 90, 300, 30), ((View)list.Items.GetRealizedView(3)!).Frame);
        Assert.Equal(60, ((View)list.Items.GetRealizedView(4)!).Frame.Height, 3);
    }

    [Fact]
    public void ScrollToIndexIsExactWithoutMeasuringTheItemsBefore()
    {
        var rows = Rows(3000, Varied);
        var realized = new List<int>();
        var list = List(rows, RowHeight);
        list.ItemRealized += (_, args) => realized.Add(args.Index);
        SkUiTestHelpers.Arrange(list, 300, 500);
        realized.Clear();

        _ = list.ScrollToIndex(2000, ScrollToPosition.Start, animated: false);

        // The offset is the exact sum of the sizes before, from the first jump: no correction, no item measured on the way.
        Assert.Equal(rows.Take(2000).Sum(row => row.Height), list.ScrollY, 3);
        Assert.Equal(0, ScreenTop(list, 2000), 3);
        Assert.DoesNotContain(realized, index => index < 1990);
    }

    [Fact]
    public void ItemsWithoutAQueriedSizeAreMeasured()
    {
        // Every fourth item: NaN, a negative or an infinite size, all of which mean "measure the view" (10).
        Func<int, object?, double> query = (index, _) => (index % 4) switch
        {
            0 => double.NaN,
            1 => 50,
            2 => -5,
            _ => double.PositiveInfinity
        };
        var list = List(Rows(100, _ => 0), query);
        SkUiTestHelpers.Arrange(list, 300, 500);

        var sizes = list.Items.Sizes;
        Assert.True(sizes.IsMeasured(1));
        Assert.True(sizes.IsMeasured(5));
        Assert.False(sizes.IsMeasured(98)); // not realized, no size from the app: estimated
        Assert.Equal(10, sizes.SizeOf(0));
        Assert.Equal(50, sizes.SizeOf(1));
        Assert.Equal(10, sizes.SizeOf(2));
        Assert.Equal(10, sizes.SizeOf(3));
    }

    [Fact]
    public void QueryItemSizeReceivesTheIndexAndTheItem()
    {
        var rows = Rows(20, Varied);
        var calls = new List<(int, object?)>();
        var list = List(rows, (index, item) =>
        {
            calls.Add((index, item));
            return 40;
        });
        Assert.Contains((7, (object?)rows[7]), calls);

        // Factory items have no item.
        calls.Clear();
        var factory = new SkUiVirtualVerticalStackLayout
        {
            QueryItemSize = (index, item) =>
            {
                calls.Add((index, item));
                return 40;
            }
        };
        factory.SetItemFactory(_ => new SkUiBox(), 5);
        Assert.Equal(Enumerable.Range(0, 5).Select(index => (index, (object?)null)), calls);
    }

    [Fact]
    public void SettingQueryItemSizeLaterAppliesItToEveryItem()
    {
        var rows = Rows(500, Varied);
        var list = List(rows);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(10, list.Items.Sizes.SizeOf(0)); // measured view

        list.QueryItemSize = RowHeight;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(rows.Sum(row => row.Height), list.Items.TotalLength, 3);
        Assert.Equal(30, ((View)list.Items.GetRealizedView(0)!).Frame.Height, 3);

        list.QueryItemSize = null;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(10, ((View)list.Items.GetRealizedView(0)!).Frame.Height, 3);
    }

    [Fact]
    public void QueriedSizesSurviveAWidthChange()
    {
        var rows = Rows(500, Varied);
        var list = List(rows, RowHeight);
        SkUiTestHelpers.Arrange(list, 300, 500);
        SkUiTestHelpers.Arrange(list, 200, 500);

        Assert.Equal(500, list.Items.Sizes.MeasuredCount);
        Assert.Equal(rows.Sum(row => row.Height), list.Items.TotalLength, 3);
    }

    [Fact]
    public void InsertedAndReplacedItemsAreQueried()
    {
        var rows = new ObservableCollection<Row>(Rows(50, _ => 20));
        var list = List(rows, RowHeight);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(50 * 20, list.Items.TotalLength, 3);

        rows.Insert(40, new Row(-1, 100));
        Assert.Equal(50 * 20 + 100, list.Items.TotalLength, 3);
        rows[45] = new Row(-2, 70);
        Assert.Equal(50 * 20 + 100 + 50, list.Items.TotalLength, 3);
        rows.Add(new Row(-3, 15));
        Assert.Equal(50 * 20 + 100 + 50 + 15, list.Items.TotalLength, 3);
    }

    /// <summary>A size from the index alone (its item is not read): it changes for every item whose index a change shifts.</summary>
    private static readonly Func<int, object?, double> ByIndex = (index, _) => Varied(index);

    private static double ExpectedLength(int count) => Enumerable.Range(0, count).Sum(Varied);

    [Fact]
    public void IndexBasedSizesFollowInsertsRemovalsAndMoves()
    {
        var rows = new ObservableCollection<Row>(Rows(3000, _ => 0));
        var list = List(rows, ByIndex);
        SkUiTestHelpers.Arrange(list, 300, 500);

        rows.Insert(0, new Row(-1, 0));
        Assert.Equal(ExpectedLength(3001), list.Items.TotalLength, 3);
        for (var index = 0; index < 3001; index += 97)
            Assert.Equal(Varied(index), list.Items.Sizes.SizeOf(index));

        rows.RemoveAt(10);
        Assert.Equal(ExpectedLength(3000), list.Items.TotalLength, 3);
        Assert.Equal(Varied(2500), list.Items.Sizes.SizeOf(2500));

        rows.Move(5, 2000);
        Assert.Equal(ExpectedLength(3000), list.Items.TotalLength, 3);
        for (var index = 0; index < 3000; index += 7)
            Assert.Equal(Varied(index), list.Items.Sizes.SizeOf(index));
    }

    [Fact]
    public void ScrollToIndexStaysExactAfterAnInsertAtTheStart()
    {
        var rows = new ObservableCollection<Row>(Rows(3000, _ => 0));
        var realized = new List<int>();
        var list = List(rows, ByIndex);
        SkUiTestHelpers.Arrange(list, 300, 500);
        rows.Insert(0, new Row(-1, 0));
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.ItemRealized += (_, args) => realized.Add(args.Index);

        _ = list.ScrollToIndex(1500, ScrollToPosition.Start, animated: false);

        Assert.Equal(ExpectedLength(1500), list.ScrollY, 3);
        Assert.Equal(0, ScreenTop(list, 1500), 3);
        Assert.DoesNotContain(realized, index => index < 1490);
    }

    [Fact]
    public void ReplacingAnItemAsksOnlyForItsSizeAndLeavesItsNeighboursAlone()
    {
        // Rows with a height have a size from the app; rows without (0) are measured (10).
        Func<int, object?, double> query = (_, item) => item is Row { Height: > 0 } row ? row.Height : double.NaN;
        var rows = new ObservableCollection<Row>([new Row(0, 50), .. Rows(2000, _ => 0)]);
        var list = List(rows, query);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(10, list.Items.Sizes.SizeOf(1)); // measured
        // Far away, so item 1 is released and keeps its measured size.
        _ = list.ScrollToIndex(1500, ScrollToPosition.Start, animated: false);
        Assert.Null(list.Items.GetRealizedView(1));
        var calls = 0;
        list.QueryItemSize = null;
        list.QueryItemSize = (index, item) =>
        {
            calls++;
            return query(index, item);
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        calls = 0;

        rows[0] = new Row(0, 70);

        Assert.Equal(70, list.Items.Sizes.SizeOf(0));
        Assert.Equal(1, calls);
        Assert.NotEqual(70, list.Items.Sizes.SizeOf(1));
    }

    [Fact]
    public void IndexBasedSizesFollowABackwardMove()
    {
        var rows = new ObservableCollection<Row>(Rows(300, _ => 0));
        var list = List(rows, ByIndex);
        SkUiTestHelpers.Arrange(list, 300, 500);

        rows.Move(250, 3);
        for (var index = 0; index < 300; index++)
            Assert.Equal(Varied(index), list.Items.Sizes.SizeOf(index));
    }

    [Fact]
    public void RemeasureItemAsksForTheSizeAgain()
    {
        var heights = Enumerable.Repeat(40d, 200).ToArray();
        var list = List(Rows(200, _ => 0), (index, _) => heights[index]);
        SkUiTestHelpers.Arrange(list, 300, 500);

        // An item far down (not realized), then a realized one.
        heights[150] = 100;
        list.RemeasureItem(150);
        Assert.Equal(100, list.Items.Sizes.SizeOf(150));

        heights[2] = 90;
        list.RemeasureItem(2);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(90, ((View)list.Items.GetRealizedView(2)!).Frame.Height, 3);
        Assert.Equal(198 * 40 + 100 + 90, list.Items.TotalLength, 3);
    }

    [Fact]
    public void ItemExtentTakesPrecedenceOverQueriedSizes()
    {
        var calls = 0;
        var list = List(Rows(100, Varied), (_, item) =>
        {
            calls++;
            return ((Row)item!).Height;
        });
        list.ItemExtent = 25;
        calls = 0;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal(100 * 25, list.Items.TotalLength, 3);
        Assert.Equal(25, ((View)list.Items.GetRealizedView(1)!).Frame.Height, 3);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void HorizontalStacksQueryWidths()
    {
        var stack = new SkUiVirtualHorizontalStackLayout
        {
            ItemsSource = Rows(1000, Varied),
            ItemTemplate = ShortRowTemplate,
            QueryItemSize = RowHeight, // read as widths
            PrefetchBudget = Unlimited
        };
        var scroller = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = stack };
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        Assert.Equal(Enumerable.Range(0, 1000).Sum(Varied), scroller.ContentSize.Width, 3);
        Assert.Equal(new Rect(30 + 60 + 90, 0, 30, 300), ((View)stack.GetRealizedView(3)!).Frame);
        _ = stack.ScrollToIndex(600, ScrollToPosition.Start, animated: false);
        Assert.Equal(Enumerable.Range(0, 600).Sum(Varied), scroller.ScrollX, 3);
    }

    [Fact]
    public void ScrollViewForwardsQueryItemSize()
    {
        var list = new SkUiVirtualScrollView();
        Assert.Same(list, list.SetQueryItemSize(RowHeight));
        Assert.Same(RowHeight, list.Items.QueryItemSize);
        Assert.Same(RowHeight, list.QueryItemSize);
        Assert.Same(list.Items, list.Items.SetQueryItemSize(null));
        Assert.Null(list.QueryItemSize);
    }

    #endregion
}
