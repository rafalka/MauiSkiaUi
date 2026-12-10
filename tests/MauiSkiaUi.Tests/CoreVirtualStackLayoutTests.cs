using System.Collections.ObjectModel;
using System.Diagnostics;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 L5 <see cref="SkUiCoreVirtualStackLayout"/>, the Core twin of the virtual stacks on their shared engine
/// (<see cref="SkUiVirtualStackEngine{TView}"/>): the window and prefetch inside an <see cref="SkUiCoreScrollView"/>, release
/// and recycling per key, collection changes, scroll anchoring, endless index factories, the threshold, the visible range,
/// scrolling to an index, horizontal and right to left, a Core stack under an SkUi scroller, and the same list drawn on both layers.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class CoreVirtualStackLayoutTests
{
    /// <summary>An item with a height (its node is that tall).</summary>
    private sealed record Row(int Index, double Height);

    private sealed class Counter
    {
        public int Created;
    }

    /// <summary>Prefetch is not cut short by a slow test machine.</summary>
    private static readonly TimeSpan Unlimited = TimeSpan.FromSeconds(10);

    private static List<Row> Rows(int count, Func<int, double> height) => [.. Enumerable.Range(0, count).Select(index => new Row(index, height(index)))];

    /// <summary>Heights 30, 60, 90 in turn: an average of 60.</summary>
    private static double Varied(int index) => 30 * (index % 3 + 1);

    private static SkUiCoreVirtualStackLayout Stack(IEnumerable<Row> rows, Counter? counter = null) =>
        new SkUiCoreVirtualStackLayout().SetItemsSource(rows).SetPrefetchBudget(Unlimited)
            .SetItemFactory(_ =>
            {
                if (counter is not null)
                    counter.Created++;
                return new SkUiCoreBox();
            }, static (node, item) => node.SetHeight(((Row)item!).Height));

    /// <summary>A Core scroller around <paramref name="stack"/>, hosted and laid out at 300 × 500.</summary>
    private static (SkUiCoreHost Host, SkUiCoreScrollView Scroller) Scrolled(SkUiCoreVirtualStackLayout stack, double width = 300, double height = 500,
        ScrollOrientation orientation = ScrollOrientation.Vertical)
    {
        var scroller = new SkUiCoreScrollView().SetOrientation(orientation).SetVerticalScrollBarVisibility(ScrollBarVisibility.Never)
            .SetHorizontalScrollBarVisibility(ScrollBarVisibility.Never);
        scroller.SetContent(stack);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, width, height);
        return (host, scroller);
    }

    /// <summary>Lays the host out again (what the surface does before the next frame).</summary>
    private static void Relayout(SkUiCoreHost host) => SkUiTestHelpers.Arrange(host, host.Frame.Width, host.Frame.Height);

    /// <summary>Where an item's node shows in the scroller's viewport.</summary>
    private static double ScreenTop(SkUiCoreVirtualStackLayout stack, SkUiCoreScrollView scroller, int index) =>
        stack.GetRealizedNode(index)!.Frame.Y + stack.Frame.Y - scroller.ScrollY;

    [Fact]
    public void FixedExtentRealizesTheVisibleWindowPlusPrefetchOnly()
    {
        var stack = Stack(Rows(10_000, _ => 50)).SetItemExtent(50);
        var (_, scroller) = Scrolled(stack);

        Assert.Equal(10_000 * 50, scroller.ContentSize.Height);
        // 10 items show; one viewport ahead is prefetched, nothing behind the start.
        Assert.Equal((0, 19), stack.Engine.RealizedRange);
        Assert.Equal(0, stack.FirstVisibleIndex);
        Assert.Equal(9, stack.LastVisibleIndex);
        Assert.Equal(new Rect(0, 150, 300, 50), stack.GetRealizedNode(3)!.Frame);
        Assert.Same(stack, stack.GetRealizedNode(3)!.Parent);
    }

    [Fact]
    public void ScrollingRealizesAheadAndRecyclesFarNodesPerKey()
    {
        var counter = new Counter();
        var stack = Stack(Rows(10_000, _ => 50), counter).SetItemExtent(50);
        var (_, scroller) = Scrolled(stack);
        var released = new List<int>();
        stack.ItemReleased += (_, args) => released.Add(args.Index);

        scroller.ScrollTo(0, 100_000); // item 2000
        Assert.Equal(2000, stack.FirstVisibleIndex);
        Assert.Equal(2009, stack.LastVisibleIndex);
        var (first, last) = stack.Engine.RealizedRange;
        Assert.True(first <= 2000 && last >= 2019, $"realized {first}..{last}");
        Assert.True(last - first < 60, $"realized {first}..{last}");
        Assert.Null(stack.GetRealizedNode(0));
        Assert.Contains(0, released);
        Assert.Equal(new Rect(0, 100_000, 300, 50), stack.GetRealizedNode(2000)!.Frame);

        // Once items behind reach the release distance, scrolling on rebinds pooled nodes instead of creating new ones.
        for (var y = 100_000; y < 105_000; y += 250)
            scroller.ScrollTo(0, y);
        var created = counter.Created;
        for (var y = 105_000; y < 200_000; y += 250)
            scroller.ScrollTo(0, y);
        Assert.Equal(created, counter.Created);
        // Released nodes are detached; realized ones belong to the stack.
        Assert.All(stack.Engine.RecycledViews, node => Assert.Null(node.Parent));
        Assert.All(stack.RealizedNodes, node => Assert.Same(stack, node.Parent));
    }

    [Fact]
    public void KeysKeepPoolsApartAndTheDefaultShowsLabels()
    {
        var created = new Dictionary<string, int> { ["even"] = 0, ["odd"] = 0 };
        var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(Enumerable.Range(0, 1000).ToList()).SetItemExtent(50).SetPrefetchBudget(Unlimited)
            .SetItemFactory(item =>
            {
                var key = (int)item! % 2 == 0 ? "even" : "odd";
                created[key]++;
                return key == "even" ? new SkUiCoreBox() : new SkUiCoreLabel();
            }, static (node, item) =>
            {
                if (node is SkUiCoreLabel label)
                    label.SetText(item!.ToString());
            }, static item => (int)item! % 2 == 0 ? "even" : "odd");
        var (_, scroller) = Scrolled(stack);
        for (var y = 0; y < 20_000; y += 250)
            scroller.ScrollTo(0, y);

        // A pool per key: every even item shows in a box, every odd one in a label with its text.
        for (var index = stack.Engine.RealizedRange.First; index <= stack.Engine.RealizedRange.Last; index++)
        {
            var node = stack.GetRealizedNode(index)!;
            if (index % 2 == 0)
                Assert.IsType<SkUiCoreBox>(node);
            else
                Assert.Equal(index.ToString(), Assert.IsType<SkUiCoreLabel>(node).Text);
        }
        Assert.True(created["even"] < 40 && created["odd"] < 40, $"{created["even"]} boxes, {created["odd"]} labels");

        // Without a factory each item shows its text.
        var plain = new SkUiCoreVirtualStackLayout().SetItemsSource(new[] { "a", "b" });
        Scrolled(plain);
        Assert.Equal("b", Assert.IsType<SkUiCoreLabel>(plain.GetRealizedNode(1)).Text);
    }

    [Fact]
    public void VariableSizesAreEstimatedThenMeasuredAndAnchorKeepsWhatShows()
    {
        var stack = Stack(Rows(1000, Varied));
        var (host, scroller) = Scrolled(stack);
        Assert.Equal(1000 * 60, scroller.ContentSize.Height, 1); // the average of what was measured so far

        scroller.ScrollTo(0, 30_000);
        Relayout(host);
        var first = stack.FirstVisibleIndex;
        var top = ScreenTop(stack, scroller, first);

        // Items inserted before what shows keep it in place.
        var rows = new ObservableCollection<Row>(Rows(1000, Varied));
        stack.SetItemsSource(rows);
        Relayout(host);
        scroller.ScrollTo(0, 30_000);
        Relayout(host);
        first = stack.FirstVisibleIndex;
        top = ScreenTop(stack, scroller, first);
        rows.Insert(0, new Row(-1, 200));
        rows.Insert(0, new Row(-2, 200));
        Relayout(host);
        Assert.Equal(first + 2, stack.FirstVisibleIndex);
        Assert.Equal(top, ScreenTop(stack, scroller, first + 2), 1);
    }

    [Fact]
    public void CollectionChangesRealizeOrReleaseOnlyWhatTheyTouch()
    {
        var rows = new ObservableCollection<Row>(Rows(100, _ => 50));
        var counter = new Counter();
        var stack = Stack(rows, counter).SetItemExtent(50);
        var (host, _) = Scrolled(stack);
        var before = counter.Created;
        var node5 = stack.GetRealizedNode(5);

        rows.Insert(3, new Row(1000, 50));
        Relayout(host);
        Assert.Equal(101, stack.ItemCount);
        Assert.Same(node5, stack.GetRealizedNode(6)); // the others keep their nodes
        Assert.Equal(new Rect(0, 150, 300, 50), stack.GetRealizedNode(3)!.Frame);

        rows.RemoveAt(0);
        rows.Move(0, 4);
        rows[1] = new Row(2000, 50);
        Relayout(host);
        Assert.Equal(100, stack.ItemCount);
        Assert.Equal((0, 19), stack.Engine.RealizedRange);
        // A handful of nodes for the touched items, not a new set.
        Assert.True(counter.Created - before <= 4, $"{counter.Created - before} created");

        rows.Clear();
        Relayout(host);
        Assert.Equal(0, stack.ItemCount);
        Assert.Equal((-1, -1), stack.Engine.RealizedRange);
        Assert.Equal(-1, stack.FirstVisibleIndex);
    }

    [Fact]
    public void AnEndlessFactoryGrowsAsItIsScrolledAndEndsWhereItSays()
    {
        var stack = new SkUiCoreVirtualStackLayout().SetItemExtent(50).SetPrefetchBudget(Unlimited)
            .SetItemFactory(index => index < 120 ? new SkUiCoreBox() : null);
        var (host, scroller) = Scrolled(stack);
        Assert.Equal(20, stack.ItemCount); // what shows and one viewport ahead

        for (var y = 0; y <= 6000; y += 250)
        {
            scroller.ScrollTo(0, y);
            Relayout(host);
        }
        Assert.Equal(120, stack.ItemCount);
        Assert.Equal(119, stack.LastVisibleIndex);

        // A count: no more are asked for.
        stack.SetItemFactory(_ => new SkUiCoreBox(), 7);
        Relayout(host);
        Assert.Equal(7, stack.ItemCount);
        Assert.Equal(7, stack.ItemFactoryCount);
    }

    [Fact]
    public void TheThresholdAndTheVisibleRangeAreReported()
    {
        var rows = new ObservableCollection<Row>(Rows(30, _ => 50));
        var stack = Stack(rows).SetItemExtent(50).SetRemainingItemsThreshold(2);
        var (host, scroller) = Scrolled(stack);
        var reached = 0;
        var ranges = new List<(int, int)>();
        var changed = new List<string?>();
        stack.RemainingItemsThresholdReached += (_, _) => reached++;
        stack.VisibleRangeChanged += (_, args) => ranges.Add((args.FirstVisibleIndex, args.LastVisibleIndex));
        stack.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        scroller.ScrollTo(0, 500);
        Assert.Equal([(10, 19)], ranges);
        Assert.Contains(nameof(SkUiCoreVirtualStackLayout.FirstVisibleIndex), changed);
        Assert.Equal(0, reached);

        scroller.ScrollTo(0, 1000); // the last item shows
        scroller.ScrollTo(0, 990);
        Assert.Equal(1, reached); // once per item count

        rows.Add(new Row(30, 50));
        Relayout(host);
        scroller.ScrollTo(0, 1050);
        Assert.Equal(2, reached);
    }

    [Fact]
    public void ScrollToIndexMeasuresTheItemAndLandsOnIt()
    {
        var stack = Stack(Rows(1000, Varied));
        var (host, scroller) = Scrolled(stack);

        var task = stack.ScrollToIndex(500, ScrollToPosition.Start, animated: false);
        Relayout(host);
        Assert.True(task.IsCompleted);
        Assert.Equal(500, stack.FirstVisibleIndex);
        Assert.Equal(0, ScreenTop(stack, scroller, 500), 1);

        _ = stack.ScrollToItem(stack.ItemsSource!.Cast<Row>().ElementAt(20), ScrollToPosition.Start, animated: false);
        Relayout(host);
        Assert.Equal(20, stack.FirstVisibleIndex);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = stack.ScrollToIndex(1000); });
    }

    [Fact]
    public void AHorizontalStackFollowsAHorizontalScrollerAlsoRightToLeft()
    {
        var stack = new SkUiCoreVirtualStackLayout().SetOrientation(StackOrientation.Horizontal).SetItemsSource(Enumerable.Range(0, 1000).ToList())
            .SetItemExtent(100).SetPrefetchBudget(Unlimited).SetItemFactory(static _ => new SkUiCoreBox(), static (_, _) => { });
        var (host, scroller) = Scrolled(stack, 500, 200, ScrollOrientation.Horizontal);
        Assert.Equal(1000 * 100, scroller.ContentSize.Width);
        Assert.Equal((0, 9), stack.Engine.RealizedRange);
        Assert.Equal(new Rect(300, 0, 100, 200), stack.GetRealizedNode(3)!.Frame);

        scroller.ScrollTo(50_000, 0);
        Assert.Equal(500, stack.FirstVisibleIndex);

        // Right to left the items run from the right edge; the scroller starts at its right end.
        var rtl = new SkUiCoreVirtualStackLayout().SetOrientation(StackOrientation.Horizontal).SetItemsSource(Enumerable.Range(0, 1000).ToList())
            .SetItemExtent(100).SetPrefetchBudget(Unlimited).SetItemFactory(static _ => new SkUiCoreBox(), static (_, _) => { });
        var rtlScroller = new SkUiCoreScrollView().SetOrientation(ScrollOrientation.Horizontal).SetHorizontalScrollBarVisibility(ScrollBarVisibility.Never);
        rtlScroller.SetContent(rtl);
        rtlScroller.SetFlowDirection(FlowDirection.RightToLeft);
        var rtlHost = new SkUiCoreHost().SetContent(rtlScroller);
        SkUiTestHelpers.Arrange(rtlHost, 500, 200);
        SkUiTestHelpers.Arrange(rtlHost, 500, 200);
        Assert.Equal(0, rtl.FirstVisibleIndex);
        var item0 = rtl.GetRealizedNode(0)!;
        Assert.Equal(1000 * 100 - 100, item0.Frame.X, 1); // the first item at the right end of the content
        Assert.Equal(rtlScroller.ScrollX + 400, item0.Frame.X, 1); // and at the right of the viewport
        _ = host;
    }

    [Fact]
    public void ACoreStackUnderAnSkUiScrollerFollowsIt()
    {
        var stack = Stack(Rows(1000, _ => 50)).SetItemExtent(50);
        var scroller = new SkUiScrollView { Content = new SkUiCoreHost().SetContent(stack), VerticalScrollBarVisibility = ScrollBarVisibility.Never };
        SkUiTestHelpers.Arrange(scroller, 300, 500);
        Assert.Equal(1000 * 50, scroller.ContentSize.Height);
        Assert.Equal((0, 19), stack.Engine.RealizedRange);

        scroller.ScrollTo(0, 25_000);
        Assert.Equal(500, stack.FirstVisibleIndex);
        Assert.NotNull(stack.GetRealizedNode(509));

        var task = stack.ScrollToIndex(100, ScrollToPosition.Start, animated: false);
        Assert.True(task.IsCompleted);
        Assert.Equal(5000, scroller.ScrollY);
    }

    [Fact]
    public void ItDoesNotClipItsItemsAsTheSkUiStacks()
    {
        Assert.False(new SkUiVirtualVerticalStackLayout().ClipToBounds);
        Assert.False(new SkUiCoreVirtualStackLayout().ClipToBounds);

        // An item drawn past the stack's edge (a translated card, a shadow) shows in the scroller's padding.
        var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(new[] { 0 }).SetItemExtent(50)
            .SetItemFactory(static _ => new SkUiCoreBox().SetColor(Colors.Red), static (node, _) => node.SetTranslationY(-20));
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
        scroller.SetContent(stack);
        scroller.SetPadding(new Thickness(0, 40, 0, 0));
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = new SkUiCoreHost().SetContent(scroller), Background = Colors.White }, 200, 200);
        surface.Frame(0);
        Assert.Equal(new SkiaSharp.SKColor(255, 0, 0), surface.Bitmap.GetPixel(100, 30));
    }

    [Fact]
    public void InATabViewMovedUnderAScrollerItFollowsThatScroller()
    {
        var stack = Stack(Rows(1000, _ => 50)).SetItemExtent(50);
        var tabs = new SkUiCoreTabView().SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        tabs.AddTab(new SkUiCoreTabItem("Rows", stack));
        tabs.SetHeight(20_000);
        var first = new SkUiCoreHost().SetContent(tabs);
        using var _ = SkUiTestHelpers.UseBundledFont();
        SkUiTestHelpers.Arrange(first, 300, 500); // the page and the stack attach here, under no vertical scroller
        Assert.NotNull(stack.GetRealizedNode(0));

        // Moved under a vertical scroller: the stack follows it (the tab view's parts pass the move on).
        first.SetContent(null);
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
        scroller.SetContent(tabs);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, 300, 500);
        scroller.ScrollTo(0, 10_000);
        Assert.True(stack.FirstVisibleIndex > 150, $"first visible {stack.FirstVisibleIndex}");
        Assert.NotNull(stack.GetRealizedNode(stack.FirstVisibleIndex));
    }

    [Fact]
    public void InACarouselMovedUnderAScrollerItFollowsThatScroller()
    {
        var stack = Stack(Rows(1000, _ => 50)).SetItemExtent(50);
        var carousel = new SkUiCoreCarouselView().SetItemsSource(new[] { 0 }).SetLoop(false).SetItemFactory(_ => stack, static (_, _) => { });
        carousel.SetHeight(20_000);
        var first = new SkUiCoreHost().SetContent(carousel);
        SkUiTestHelpers.Arrange(first, 300, 500); // the cell and the stack attach here, under the carousel's horizontal scroller only
        Assert.NotNull(stack.GetRealizedNode(0));

        first.SetContent(null);
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
        scroller.SetContent(carousel);
        var host = new SkUiCoreHost().SetContent(scroller);
        SkUiTestHelpers.Arrange(host, 300, 500);
        scroller.ScrollTo(0, 10_000);
        Assert.True(stack.FirstVisibleIndex > 150, $"first visible {stack.FirstVisibleIndex}");
    }

    [Fact]
    public void NodesItCannotTakeAreRefused()
    {
        var shared = new SkUiCoreBox();
        new SkUiCoreVerticalStackLayout().Add(shared);
        var stack = new SkUiCoreVirtualStackLayout().SetItemFactory(_ => shared, 3);
        Assert.Throws<InvalidOperationException>(() => Scrolled(stack));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetItemFactory(_ => null, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetPrefetchDistance(-2));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetReleaseFactor(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetRemainingItemsThreshold(-2));
        stack.SetReleaseFactor(double.PositiveInfinity);
        Assert.Equal(double.PositiveInfinity, stack.ReleaseFactor);
    }

    [Fact]
    public void PrefetchContinuesOnTheNextFramesWithinItsBudget()
    {
        var stack = Stack(Rows(1000, _ => 50)).SetItemExtent(50).SetPrefetchBudget(TimeSpan.Zero); // one prefetched item per frame
        var (host, _) = Scrolled(stack);

        // The visible items are created at once, then one prefetched item per pass, on the frames of the host's clock.
        var (_, last) = stack.Engine.RealizedRange;
        Assert.InRange(last, 9, 12);
        var clock = host.AnimationClock;
        Assert.True(clock.IsRunning);
        for (var frame = 1; frame <= 30 && clock.IsRunning; frame++)
            clock.Tick(TimeSpan.FromMilliseconds(16 * frame));
        Assert.Equal((0, 19), stack.Engine.RealizedRange);
        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void ShownWithoutADrawnScrollerIsReportedOnce()
    {
        var listener = new MessageListener();
        Trace.Listeners.Add(listener);
        try
        {
            var stack = Stack(Rows(100, _ => 50)).SetItemExtent(50);
            stack.SetAutomationId("lonely-core-list");
            var host = new SkUiCoreHost().SetContent(stack);
            SkUiTestHelpers.Arrange(host, 300, 500); // not on a surface yet: a tree being built is not reported
            Assert.DoesNotContain(listener.Messages, m => m.Contains("lonely-core-list", StringComparison.Ordinal));
            using var surface = new SkUiTestSurface(host, 300, 500);
            // Laid out again on the live surface (twice: reported once).
            stack.SetItemSpacing(1);
            surface.Frame(0);
            stack.SetItemSpacing(2);
            surface.Frame(16);
            var message = Assert.Single(listener.Messages, m => m.Contains("lonely-core-list", StringComparison.Ordinal));
            Assert.StartsWith("SkiaUi: SkUiCoreVirtualStackLayout 'lonely-core-list' has no drawn scroller (SkUiCoreScrollView) above it", message);
            Assert.Equal(9, stack.LastVisibleIndex); // the surface bounds the window (with the spacing, 10 rows reach it)
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    private sealed class MessageListener : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message) { }

        public override void WriteLine(string? message)
        {
            if (message is not null)
                lock (Messages)
                    Messages.Add(message);
        }
    }

    private static readonly Color[] Palette = [Colors.Red, Colors.Orange, Colors.Gold, Colors.Green, Colors.Teal, Colors.Blue, Colors.Purple];

    [Fact]
    public void TheSameListDrawsTheSameOnBothLayersMidScroll()
    {
        var rows = Rows(500, Varied);
        var skui = new SkUiVirtualScrollView
        {
            ItemsSource = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Never, ItemSpacing = 4,
            ItemTemplate = new DataTemplate(() => new PaletteBox())
        };
        skui.Items.PrefetchBudget = Unlimited;
        var core = Stack(rows).SetItemSpacing(4)
            .SetItemFactory(static _ => new SkUiCoreBox(), static (node, item) =>
            {
                var row = (Row)item!;
                ((SkUiCoreBox)node).SetColor(Palette[row.Index % Palette.Length]).SetHeight(row.Height);
            });
        var coreScroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
        coreScroller.SetContent(core);
        using var skuiSurface = new SkUiTestSurface(new SkUiContentView { Content = skui, Background = Colors.White }, 300, 400);
        using var coreSurface = new SkUiTestSurface(new SkUiContentView { Content = new SkUiCoreHost().SetContent(coreScroller), Background = Colors.White }, 300, 400);
        skuiSurface.Frame(0);
        coreSurface.Frame(0);

        skui.ScrollTo(0, 7_777);
        coreScroller.ScrollTo(0, 7_777);
        for (var ms = 16; ms <= 64; ms += 16)
        {
            skuiSurface.Frame(ms);
            coreSurface.Frame(ms);
        }

        Assert.Equal(skui.ScrollY, coreScroller.ScrollY, 3);
        Assert.Equal(skui.FirstVisibleIndex, core.FirstVisibleIndex);
        Assert.Equal(skui.Items.RealizedRange, core.Engine.RealizedRange);
        var differing = 0;
        for (var y = 0; y < 400; y += 2)
            for (var x = 0; x < 300; x += 2)
                if (skuiSurface.Bitmap.GetPixel(x, y) != coreSurface.Bitmap.GetPixel(x, y))
                    differing++;
        Assert.True(differing < 20, $"{differing} sampled pixels differ");
    }

    private sealed class PaletteBox : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not Row row)
                return;
            Color = Palette[row.Index % Palette.Length];
            HeightRequest = row.Height;
        }
    }
}
