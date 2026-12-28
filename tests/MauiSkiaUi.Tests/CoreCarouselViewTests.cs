using System.Collections.ObjectModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.17 C5 <see cref="SkUiCoreCarouselView"/>: the carousel tests that apply on Core (filling items, peek insets, a swipe, the
/// position set and set before the items, looping the shorter way round, item changes keeping the current item, loading
/// more, the empty view, keys, right to left, several items per snap point, visible nodes), the item factory's recycling
/// (one node per realized slot, rebound when reused, keys keeping pools apart), the same carousel drawn on both layers
/// (cover flow, mid-scroll), the linked <see cref="SkUiCoreIndicatorView"/>, and autoplay.
/// </summary>
public class CoreCarouselViewTests
{
    private static long _pointer = 260_000;

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(index => $"Item {index}")];

    private static SkUiCoreCarouselView Carousel(int count = 5, bool loop = false) =>
        new SkUiCoreCarouselView().SetItemsSource(Items(count)).SetLoop(loop)
            .SetItemFactory(static _ => new SkUiCoreButton(), static (node, item) => ((SkUiCoreButton)node).SetText((string?)item));

    private static SkUiCoreHost Host(SkUiCoreNode content) => new SkUiCoreHost().SetContent(content);

    /// <summary>A fast swipe from <paramref name="from"/> to <paramref name="to"/> (a fling), released.</summary>
    private static void Swipe(SkUiView root, Point from, Point to, double startMs)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromMilliseconds(startMs)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point((from.X * 2 + to.X) / 3, (from.Y * 2 + to.Y) / 3), TimeSpan.FromMilliseconds(startMs + 10)));
        root.Touch(new(id, SkUiTouchAction.Moved, to, TimeSpan.FromMilliseconds(startMs + 20)));
        root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(startMs + 25)));
    }

    private static void Run(SkUiTestSurface surface, double fromMs, double untilMs)
    {
        for (var ms = fromMs; ms <= untilMs; ms += 16)
            surface.Frame(ms);
    }

    private static void SwipeForward(SkUiView root, SkUiTestSurface surface, double startMs)
    {
        Swipe(root, new Point(250, 100), new Point(50, 100), startMs);
        Run(surface, startMs + 30, startMs + 1900);
    }

    #region Layout and paging

    [Fact]
    public void FillingItemsSwipeOneAtATimeAndRaiseThePositionEventsOnce()
    {
        var carousel = Carousel();
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        Assert.Equal((300d, 300d, 5, 1), carousel.Geometry);
        var positions = new List<(int, int)>();
        var items = new List<object?>();
        carousel.PositionChanged += (_, args) => positions.Add((args.PreviousPosition, args.CurrentPosition));
        carousel.CurrentItemChanged += (_, args) => items.Add(args.CurrentItem);

        SwipeForward(host, surface, 0);

        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Equal(1, carousel.Position);
        Assert.Equal([(0, 1)], positions);
        Assert.Equal(["Item 1"], items);
        Assert.Equal("Item 1", carousel.CurrentItem);
        Assert.False(carousel.IsDragging);
        Assert.False(carousel.IsScrolling);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ASwipeRecordsAndAllocatesNothingPerFrame(bool loop, bool effect)
    {
        var carousel = new SkUiCoreCarouselView().SetLoop(loop).SetItemsSource(Enumerable.Range(0, 6).ToList())
            .SetItemFactory(static _ => new SkUiCoreBox().SetColor(Colors.Gray), static (_, _) => { });
        if (effect)
            carousel.SetItemEffect(new SkUiCoverFlowEffect());
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        for (var round = 0; round < 4; round++) // there and back, twice: the items in view exist
        {
            var (from, to) = round % 2 == 0 ? (250, 50) : (50, 250);
            Swipe(host, new Point(from, 100), new Point(to, 100), round * 2000);
            Run(surface, round * 2000 + 30, round * 2000 + 1900);
        }
        Swipe(host, new Point(250, 100), new Point(50, 100), 9000);
        surface.Frame(9030);
        surface.Frame(9046);
        var (pictures, offset, allocated) = (surface.RecordedPictures, carousel.ScrollView.ScrollX, GC.GetAllocatedBytesForCurrentThread());
        for (var ms = 9062d; ms <= 9250; ms += 16)
            surface.Frame(ms);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        Assert.NotEqual(offset, carousel.ScrollView.ScrollX); // it moved
        Assert.Equal(pictures, surface.RecordedPictures);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SwipingCanBeTurnedOff()
    {
        var carousel = Carousel().SetIsSwipeEnabled(false);
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        SwipeForward(host, surface, 0);
        Assert.Equal((0, 0d), (carousel.Position, carousel.ScrollView.ScrollX));

        carousel.SetIsSwipeEnabled(true);
        SwipeForward(host, surface, 3000);
        Assert.Equal(1, carousel.Position);
    }

    [Fact]
    public void PeekInsetsAndSpacingShortenTheItemsAndShowTheNeighbors()
    {
        var carousel = Carousel().SetPeekAreaInsets(new Thickness(40, 0)).SetItemSpacing(10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);

        Assert.Equal(220, carousel.Geometry.Extent, 3);
        Assert.Equal(230, carousel.Geometry.Stride, 3);
        Assert.Equal(220, carousel.GetRealizedNode(0)!.Frame.Width, 3);
        Assert.Equal(["Item 0", "Item 1"], carousel.VisibleNodes.Select(static node => ((SkUiCoreButton)node).Text));
    }

    [Fact]
    public void SettingThePositionScrollsThereAndBeyondTheLastItemIsTheLast()
    {
        var carousel = Carousel(count: 8);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var positions = new List<int>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);

        carousel.Position = 5;
        Assert.Equal([5], positions);
        Assert.True(carousel.IsScrolling);
        Run(surface, 0, 1000);
        Assert.Equal(1500, carousel.ScrollView.ScrollX);
        Assert.Equal([5], positions); // held during the scroll

        carousel.CurrentItem = "Item 2";
        Assert.Equal(2, carousel.Position);
        carousel.CurrentItem = "Missing";
        Assert.Equal("Item 2", carousel.CurrentItem);
        carousel.IsScrollAnimated = false;
        carousel.Position = 50;
        Assert.Equal(7, carousel.Position);
        Assert.Equal(2100, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void APositionSetBeforeTheItemsAppliesOnceTheyCome()
    {
        var carousel = new SkUiCoreCarouselView().SetLoop(false).SetPosition(3);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        carousel.SetItemsSource(Items(5));
        surface.Frame(16);

        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(900, carousel.ScrollView.ScrollX);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ItemsThatChangeDuringAScrollAheadOfItsReportsBindOnlyItems(bool loop, bool replace)
    {
        var items = Items(20);
        var bound = new List<object?>();
        var carousel = new SkUiCoreCarouselView().SetItemsSource(items).SetLoop(loop)
            .SetItemFactory(static _ => new SkUiCoreBox(), (_, item) => bound.Add(item));
        carousel.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;
        using var surface = new SkUiTestSurface(Host(carousel), 100, 60);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(9);
        Run(surface, 16, 1000);
        _ = carousel.ScrollToIndex(loop ? 18 : 19);
        surface.Frame(1016);
        surface.Frame(1032);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(1232));

        if (replace)
            carousel.SetItemsSource(Items(3));
        else
            items.RemoveAt(19);
        Run(surface, 1248, 2500);

        Assert.DoesNotContain(null, bound);
        Assert.Equal(replace ? 2 : 18, carousel.Position);
        var controller = ((ISkUiScrollHost)carousel.ScrollView).Scroller;
        Assert.Equal(controller.X, ((ISkUiRenderable)carousel.ScrollView).RenderState.Node.Props.ChildrenOffsetX, 1);
    }

    /// <summary>
    /// A scroll whose last frames the UI has not heard of when the next one starts: the strip moves back to its middle as the first
    /// one stops, and the next one's target with it.
    /// </summary>
    [Fact]
    public void ALoopingCarouselTakesTheShortWayFromAScrollStoppedAheadOfItsReports()
    {
        var carousel = Carousel(count: 3, loop: true);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var controller = ((ISkUiScrollHost)carousel.ScrollView).Scroller;
        var (_, stride, _, _) = carousel.Geometry;
        _ = controller.ScrollToAsync(controller.X + 4 * stride, controller.Y, animated: true);
        surface.Frame(16);
        surface.Frame(32);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(1000));

        _ = carousel.ScrollToIndex(2);

        var stopped = controller.X; // at item 1, four on from item 0
        Run(surface, 1016, 2000);
        Assert.Equal(2, carousel.Position);
        Assert.Equal(stride, controller.X - stopped, 1);
        Assert.Equal(controller.X, ((ISkUiRenderable)carousel.ScrollView).RenderState.Node.Props.ChildrenOffsetX, 1);
    }

    /// <summary>
    /// The next scroll stops one whose last frame the UI has not heard of, which raises Scrolled: what a handler asks for there is
    /// newer. Its task is that of its scroll, and the one it won over is cancelled.
    /// </summary>
    [Theory]
    [InlineData(8, true)]
    [InlineData(8, false)]
    [InlineData(2, true)] // the item it scrolls to already
    [InlineData(2, false)]
    public void AnItemAHandlerAsksForAsAScrollStopsTheLastOneWins(int next, bool animated)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(2);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        Task? asked = null;
        carousel.Scrolled += (_, _) =>
        {
            if (asked is not null)
                return;
            asked = Task.CompletedTask; // its own scroll raises Scrolled too
            asked = carousel.ScrollToIndex(5, animated);
        };

        var lost = carousel.ScrollToIndex(next);

        Assert.True(lost.IsCanceled);
        Assert.NotNull(asked);
        Assert.Equal(!animated, asked.IsCompletedSuccessfully);
        Assert.Equal(!animated, Math.Abs(carousel.ScrollView.ScrollX - 1500) < 1);
        Assert.Equal(5, carousel.Position);
        Run(surface, 112, 2500);
        Assert.True(asked.IsCompletedSuccessfully);
        Assert.Equal(5, carousel.Position);
        Assert.Equal(1500, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>The scroll itself raises Scrolled when it is not animated.</summary>
    [Fact]
    public void AnItemAHandlerAsksForDuringAScrollThatIsNotAnimatedWins()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.Scrolled += (_, _) =>
        {
            if (asked is not null)
                return;
            asked = Task.CompletedTask; // its own scroll raises Scrolled too
            asked = carousel.ScrollToIndex(5);
        };

        var lost = carousel.ScrollToIndex(8, animated: false);

        Assert.NotNull(asked);
        Assert.False(asked.IsCompleted);
        Assert.True(lost.IsCanceled);
        var positions = new List<int>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);
        Run(surface, 16, 2500);
        Assert.Empty(positions);
        Assert.True(asked.IsCompletedSuccessfully);
        Assert.Equal(5, carousel.Position);
        Assert.Equal(1500, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>A handler gives the carousel other items as the last scroll stops: the request is for an item of the ones before.</summary>
    [Theory]
    [InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, 6, 5)]
    [InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 4, 3)] // fewer: the last
    [InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 0, 0)]
    public void ItemsAHandlerSetsAsAScrollStopsTheLastOneAreScrolledTo(ItemsUpdatingScrollMode mode, int count, int position)
    {
        var carousel = Carousel(count: 10);
        carousel.ItemsUpdatingScrollMode = mode;
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(2);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        var set = false;
        carousel.Scrolled += (_, _) =>
        {
            if (set)
                return;
            set = true;
            carousel.ItemsSource = Items(count);
        };

        _ = carousel.ScrollToIndex(count == 6 ? 1 : 8);

        Assert.True(set);
        Run(surface, 112, 2500);
        Assert.Equal(position, carousel.Position);
        Assert.False(((ISkUiScrollHost)carousel.ScrollView).Scroller.IsMoving);
        if (count > 0)
            Assert.Equal(position * 300, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>An item asked for from a change of the position (the app's set of it included) has the task of its own scroll.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void AnItemAHandlerAsksForAsThePositionChangesHasItsOwnTask(bool set, bool animated)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.PositionChanged += (_, _) =>
        {
            if (asked is not null)
                return;
            asked = Task.CompletedTask;
            asked = carousel.ScrollToIndex(5, animated);
        };

        Task? lost = null;
        if (set)
            carousel.Position = 8;
        else
            lost = carousel.ScrollToIndex(8);

        Assert.NotNull(asked);
        Assert.Equal(!animated, asked.IsCompletedSuccessfully);
        Assert.True(lost?.IsCanceled ?? true);
        Run(surface, 16, 2500);
        Assert.True(asked.IsCompletedSuccessfully);
        Assert.Equal(5, carousel.Position);
        Assert.Equal(1500, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>The position set by the app stops the last scroll: what a handler asks for there is newer, and has its own task.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnItemAHandlerAsksForAsASetPositionStopsTheLastScrollWins(bool animated)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(2);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        Task? asked = null;
        carousel.Scrolled += (_, _) =>
        {
            if (asked is not null)
                return;
            asked = Task.CompletedTask;
            asked = carousel.ScrollToIndex(5, animated);
        };

        carousel.Position = 8;

        Assert.NotNull(asked);
        Assert.Equal(!animated, asked.IsCompletedSuccessfully);
        Run(surface, 112, 2500);
        Assert.True(asked.IsCompletedSuccessfully);
        Assert.Equal(5, carousel.Position);
        Assert.Equal(1500, carousel.ScrollView.ScrollX, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnItemAHandlerAsksForAsAScrollStartsWins(bool set)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.PropertyChanged += (_, args) =>
        {
            if (asked is not null || args.PropertyName != nameof(carousel.IsScrolling) || !carousel.IsScrolling)
                return;
            asked = Task.CompletedTask;
            asked = carousel.ScrollToIndex(6);
        };
        var positions = new List<int>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);

        if (set)
            carousel.Position = 9;
        else
            Assert.True(carousel.ScrollToIndex(9).IsCanceled);
        Run(surface, 16, 2500);

        Assert.NotNull(asked);
        Assert.True(asked.IsCompletedSuccessfully);
        Assert.Equal([9, 6], positions);
        Assert.Equal(6, carousel.Position);
        Assert.Equal(1800, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>Items that a handler adds before the one asked for move it: the scroll ends at that item, and says so.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)] // from rest only a scroll that is not animated raises Scrolled at once
    public void AnItemThatAHandlerMovesDuringItsRequestIsScrolledTo(bool running, bool fromScrolled, bool animated)
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        using var canvas = new SKCanvas(surface.Bitmap);
        if (running)
        {
            _ = carousel.ScrollToIndex(2);
            surface.Frame(16);
            surface.Frame(48);
            surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        }
        var added = false;
        if (fromScrolled)
            carousel.Scrolled += (_, _) => Add();
        else
            carousel.PositionChanged += (_, _) => Add();

        var scroll = carousel.ScrollToIndex(7, animated);

        Assert.True(added);
        Run(surface, 112, 2500);
        if (fromScrolled)
            Assert.True(scroll.IsCompletedSuccessfully);
        Assert.Equal(10, carousel.Position);
        Assert.Equal("Item 7", carousel.CurrentItem);
        Assert.Equal(3000, carousel.ScrollView.ScrollX, 1);
        // And the position follows the next scroll.
        ((ISkUiScrollHost)carousel.ScrollView).Scroller.SetOffset(300, 0);
        Assert.Equal(1, carousel.Position);
        return;

        void Add()
        {
            if (added)
                return;
            added = true;
            for (var index = 0; index < 3; index++)
                items.Insert(0, $"Earlier {index}");
        }
    }

    [Fact]
    public void APositionFollowsTheScrollAfterAHandlerEmptiedTheItemsDuringARequest()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var emptied = false;
        carousel.PositionChanged += (_, _) =>
        {
            if (emptied)
                return;
            emptied = true;
            carousel.ItemsSource = Items(0);
        };

        _ = carousel.ScrollToIndex(7);

        Assert.True(emptied);
        Run(surface, 16, 100);
        carousel.ItemsSource = Items(5);
        Run(surface, 116, 300);
        ((ISkUiScrollHost)carousel.ScrollView).Scroller.SetOffset(900, 0);
        Assert.Equal(3, carousel.Position);
    }

    [Fact]
    public void ARequestWhoseHandlerAsksForAnotherItemAndSetsFewerItemsEnds()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (handled || args.PropertyName != nameof(carousel.Position))
                return;
            handled = true;
            _ = carousel.ScrollToIndex(8);
            carousel.ItemsSource = Items(4);
        };

        var scroll = carousel.ScrollToIndex(9, animated: false);

        Assert.True(handled);
        Run(surface, 16, 1500);
        Assert.True(scroll.IsCompleted);
        Assert.InRange(carousel.Position, 0, 3);
        // Nothing of it is left for a position set later.
        carousel.ItemsSource = Items(12);
        Run(surface, 1516, 1600);
        carousel.Position = 9;
        Assert.True(((ISkUiScrollHost)carousel.ScrollView).Scroller.IsMotionRunning);
        Run(surface, 1616, 4000);
        Assert.Equal(2700, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>The current item set by the app stops a scroll: a handler that empties the items there leaves none.</summary>
    [Fact]
    public void ItemsAHandlerEmptiesAsASetCurrentItemStopsTheLastScrollLeaveNoCurrentItem()
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        carousel.ItemsSource = items;
        surface.Frame(8);
        _ = carousel.ScrollToIndex(3);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        var emptied = false;
        carousel.Scrolled += (_, _) =>
        {
            if (emptied)
                return;
            emptied = true;
            carousel.ItemsSource = Items(0);
        };
        var changes = 0;
        carousel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(carousel.CurrentItem) && ++changes > 20)
                throw new InvalidOperationException("The current item changes without end.");
        };

        carousel.CurrentItem = items[9];

        Assert.True(emptied);
        Run(surface, 112, 500);
        Assert.Null(carousel.CurrentItem);
        Assert.Equal(0, carousel.Position);
    }

    [Fact]
    public void APositionFollowsTheScrollAfterAHandlerAskedForAnItemAndEmptiedTheItems()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.Scrolled += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            _ = carousel.ScrollToIndex(6);
            carousel.ItemsSource = Items(0);
        };

        _ = carousel.ScrollToIndex(9, animated: false);

        Assert.True(handled);
        Run(surface, 16, 100);
        carousel.ItemsSource = Items(12);
        Run(surface, 116, 300);
        ((ISkUiScrollHost)carousel.ScrollView).Scroller.SetOffset(900, 0);
        Assert.Equal(3, carousel.Position);
    }

    [Fact]
    public void ARequestOfAHandlerThatIsReplacedDuringItsScrollIsCancelled()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Task? replaced = null, last = null;
        carousel.PositionChanged += (_, _) =>
        {
            if (replaced is not null)
                return;
            replaced = Task.CompletedTask;
            replaced = carousel.ScrollToIndex(6, animated: false);
        };
        carousel.Scrolled += (_, _) => last ??= carousel.ScrollToIndex(3);

        carousel.Position = 9;

        Assert.NotNull(replaced);
        Assert.NotNull(last);
        Assert.True(replaced.IsCanceled);
        Run(surface, 16, 2500);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(900, carousel.ScrollView.ScrollX, 1);
    }

    [Fact]
    public void ARequestIsNotAnimatedWhateverAHandlerAsksForOnTheWay()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.PositionChanged += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            _ = carousel.ScrollToIndex(9);
        };

        var scroll = carousel.ScrollToIndex(9, animated: false);

        Assert.True(handled);
        Assert.True(scroll.IsCompletedSuccessfully);
        Assert.Equal(2700, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>Items that go and come anew during a scroll (a refresh) start at the first one: the scroll was to an old one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItemsRefreshedDuringAScrollStartAtTheFirst(bool replace)
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var scroll = carousel.ScrollToIndex(9);
        Run(surface, 16, 96);
        Assert.True(carousel.ScrollView.ScrollX > 300);
        var positions = new List<int>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);

        if (replace)
        {
            carousel.ItemsSource = null;
            carousel.ItemsSource = Items(20);
        }
        else
        {
            items.Clear();
            for (var index = 0; index < 20; index++)
                items.Add($"New {index}");
        }

        Run(surface, 112, 2500);
        Assert.True(scroll.IsCanceled);
        Assert.Equal([0], positions);
        Assert.Equal(0, carousel.Position);
        Assert.Equal(0, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>A handler that changes the items again as the scroll to an old one ends: the carousel shows its items, and scrolls them.</summary>
    [Theory]
    [InlineData("clear", 1)]
    [InlineData("clear", 5)]
    [InlineData("refill", 1)]
    [InlineData("refill", 5)]
    [InlineData("refill", 8)]
    public void ItemsAHandlerSetsAsARefreshEndsTheScrollAreShown(string change, int count)
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(9);
        Run(surface, 16, 96);
        var handled = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (handled || args.PropertyName != nameof(carousel.IsScrolling) || carousel.IsScrolling)
                return;
            handled = true;
            carousel.ItemsSource = Items(count);
        };

        carousel.ItemsSource = Items(0);
        if (change == "refill")
            carousel.ItemsSource = Items(5);

        Run(surface, 112, 2500);
        Assert.True(handled);
        Assert.Equal(0, carousel.Position);
        Assert.Equal(0, carousel.ScrollView.ScrollX, 1);
        Assert.Equal(count * 300, ((ISkUiScrollHost)carousel.ScrollView).Scroller.Extent.Width, 1);
        _ = carousel.ScrollToIndex(count - 1, animated: false);
        Assert.Equal((count - 1) * 300, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>An item that a handler asks for as a refresh ends the scroll to an old one is where the carousel goes.</summary>
    [Theory]
    [InlineData("position")]
    [InlineData("animated")]
    [InlineData("jump")]
    public void AnItemAHandlerAsksForAsARefreshEndsTheScrollWins(string ask)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(9);
        Run(surface, 16, 96);
        Task? asked = null;
        carousel.PropertyChanged += (_, args) =>
        {
            if (asked is not null || args.PropertyName != nameof(carousel.IsScrolling) || carousel.IsScrolling)
                return;
            asked = Task.CompletedTask;
            if (ask == "position")
                carousel.Position = 3;
            else
                asked = carousel.ScrollToIndex(3, ask == "animated");
        };

        carousel.ItemsSource = Items(0);
        carousel.ItemsSource = Items(8);

        Run(surface, 112, 2500);
        Assert.NotNull(asked);
        Assert.True(asked.IsCompletedSuccessfully, asked.Status.ToString());
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(900, carousel.ScrollView.ScrollX, 1);
    }

    [Fact]
    public void AnItemAHandlerAsksForAsTheLastScrollEndsIsThePositionAtOnce()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(2);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        var asked = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (asked || args.PropertyName != nameof(carousel.IsScrolling) || carousel.IsScrolling)
                return;
            asked = true;
            _ = carousel.ScrollToIndex(5);
        };
        var positions = new List<int>();
        _ = carousel.ScrollToIndex(8);
        Assert.True(asked);
        Assert.Equal(5, carousel.Position);
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);

        Run(surface, 112, 2500);

        Assert.Empty(positions);
        Assert.Equal(5, carousel.Position);
        Assert.Equal(1500, carousel.ScrollView.ScrollX, 1);
    }

    [Fact]
    public void ItemsAHandlerRemovesAsAScrollStopsTheLastOneLeaveNothingToScrollTo()
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(2);
        surface.Frame(16);
        surface.Frame(48);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(96));
        var emptied = false;
        carousel.Scrolled += (_, _) =>
        {
            if (emptied)
                return;
            emptied = true;
            carousel.ItemsSource = null;
        };

        _ = carousel.ScrollToIndex(2);

        Assert.True(emptied);
        Run(surface, 112, 1000);
        Assert.False(((ISkUiScrollHost)carousel.ScrollView).Scroller.IsMoving);
        carousel.ItemsSource = Items(4);
        Run(surface, 1016, 1200);
        Assert.InRange(carousel.Position, 0, 3);
        Assert.Equal(carousel.Position * 300, carousel.ScrollView.ScrollX, 1);
    }

    [Fact]
    public void ALoopingCarouselGoesTheShorterWayRoundAndSwipesPastTheLastItem()
    {
        var carousel = Carousel(loop: true).SetIsScrollAnimated(false);
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        var start = carousel.ScrollView.ScrollX;

        carousel.Position = 4;
        Assert.Equal(start - 300, carousel.ScrollView.ScrollX, 3); // one item back, not four forward
        SwipeForward(host, surface, 0);
        Assert.Equal(0, carousel.Position);
        Assert.Equal(0, carousel.ScrollPosition, 6);
    }

    [Fact]
    public void ItemChangesKeepTheCurrentItemAndLoadingMoreFiresOncePerCount()
    {
        var items = Items(5);
        var carousel = new SkUiCoreCarouselView().SetItemsSource(items).SetLoop(false).SetIsScrollAnimated(false).SetRemainingItemsThreshold(1);
        var reached = 0;
        carousel.RemainingItemsThresholdReached += (_, _) => reached++;
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        carousel.Position = 2;

        items.Insert(0, "First");
        surface.Frame(16);
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 2", carousel.CurrentItem);
        Assert.Equal(900, carousel.ScrollView.ScrollX);

        Assert.Equal(0, reached);
        carousel.Position = 4;
        Assert.Equal(1, reached);
        carousel.Position = 5;
        Assert.Equal(1, reached); // once per item count
        items.Add("More");
        surface.Frame(32); // laid out again: the new end is near
        Assert.Equal(2, reached);
        carousel.Position = 6;
        Assert.Equal(2, reached);
    }

    /// <summary>
    /// Issue #269: a handler told of the item asked for changes the items before it; the carousel goes to where that item is
    /// now, as <see cref="SkUiCarouselView"/> does (<see cref="CarouselViewTests"/> has the same test).
    /// </summary>
    [Theory]
    [InlineData(true, false, "ScrollToIndex", false)]
    [InlineData(true, false, "NotAnimated", false)]
    [InlineData(true, false, "Position", false)]
    [InlineData(true, true, "ScrollToIndex", false)]
    [InlineData(true, true, "Position", true)]
    [InlineData(false, false, "ScrollToIndex", false)]
    [InlineData(false, false, "NotAnimated", true)]
    [InlineData(false, false, "Position", false)]
    [InlineData(false, true, "ScrollToIndex", true)]
    [InlineData(false, true, "NotAnimated", false)]
    public void AnItemAskedForIsScrolledToWhenAHandlerChangesTheItemsBeforeIt(bool insert, bool fromCurrentItem, string request, bool loop)
    {
        var items = Items(10);
        var carousel = new SkUiCoreCarouselView().SetItemsSource(items).SetLoop(loop);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var handled = false;
        if (fromCurrentItem)
            carousel.CurrentItemChanged += (_, _) => ChangeOnce();
        else
            carousel.PositionChanged += (_, _) => ChangeOnce();

        var task = Task.CompletedTask;
        if (request == "Position")
            carousel.Position = 8;
        else
            task = carousel.ScrollToIndex(8, animated: request == "ScrollToIndex");
        Run(surface, 16, 1500);

        var position = insert ? 9 : 7;
        Assert.True(handled);
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(position, carousel.Position);
        Assert.Equal("Item 8", carousel.CurrentItem);
        Assert.Equal(position, carousel.ScrollPosition, 6);

        void ChangeOnce()
        {
            if (handled)
                return;
            handled = true;
            if (insert)
                items.Insert(0, "New");
            else
                items.RemoveAt(0);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnItemAHandlerAsksForWinsWhenItAlsoChangesTheItems(bool insertFirst)
    {
        var items = Items(10);
        var carousel = new SkUiCoreCarouselView().SetItemsSource(items).SetLoop(false);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.PositionChanged += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            if (insertFirst)
                items.Insert(0, "New");
            _ = carousel.ScrollToIndex(items.IndexOf("Item 3"));
            if (!insertFirst)
                items.Insert(0, "New");
        };

        _ = carousel.ScrollToIndex(8);
        Run(surface, 16, 1500);

        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(4, carousel.Position);
        Assert.Equal(4, carousel.ScrollPosition, 6);
    }

    [Fact]
    public void FewerItemsAHandlerSetsForAnItemAskedForAreScrolledToTheLast()
    {
        var carousel = new SkUiCoreCarouselView().SetItemsSource(Items(10)).SetLoop(false);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        carousel.PositionChanged += (_, _) =>
        {
            if (carousel.ItemCount == 10)
                carousel.SetItemsSource(Items(4));
        };

        carousel.Position = 8;
        Run(surface, 16, 1500);

        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(3, carousel.ScrollPosition, 6);
    }

    [Fact]
    public void TheEmptyViewShowsWithoutItems()
    {
        var empty = new SkUiCoreLabel().SetText("Nothing");
        var carousel = new SkUiCoreCarouselView().SetEmptyView(empty);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Assert.Contains(empty, ((IVisualTreeElement)carousel).GetVisualChildren());
        Assert.Equal(300, empty.Frame.Width);

        carousel.SetItemsSource(Items(2));
        surface.Frame(16);
        Assert.DoesNotContain(empty, ((IVisualTreeElement)carousel).GetVisualChildren());
        Assert.Throws<InvalidOperationException>(() => new SkUiCoreCarouselView().SetEmptyView(empty));
    }

    [Fact]
    public void ArrowKeysAndScreenReadersStepAndRightToLeftStartsAtTheRight()
    {
        var carousel = Carousel(count: 4).SetIsScrollAnimated(false);
        var host = Host(carousel);
        host.FlowDirection = FlowDirection.RightToLeft;
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        Assert.Equal(900, carousel.ScrollView.ScrollX); // the first item at the right end

        Assert.True(host.FocusManager.Focus(carousel.GetRealizedNode(0)!));
        Assert.True(host.FocusManager.KeyDown(SkUiKey.Left)); // the next item, to the left
        Assert.Equal(1, carousel.Position);
        Run(surface, 16, 1000); // a step scrolls animated
        Assert.Equal(600, carousel.ScrollView.ScrollX);
        var stepper = (ISkUiScrollStepper)carousel;
        Assert.True(stepper.StepToEdge(end: true));
        Assert.Equal(3, carousel.Position);
        Assert.False(stepper.CanStep(forward: false)); // towards smaller offsets: past the last item, to the left
    }

    [Fact]
    public void PagesOfThreeSwipePageByPageAndThePositionIsAPagesFirstItem()
    {
        var carousel = Carousel(count: 10).SetItemsPerSnapPoint(3);
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        Assert.Equal(100, carousel.Geometry.Extent, 3);
        var scrolls = new List<double>();
        for (var swipe = 0; swipe < 3; swipe++)
        {
            SwipeForward(host, surface, swipe * 2000);
            scrolls.Add(carousel.ScrollView.ScrollX);
        }

        Assert.Equal([300, 600, 700], scrolls);
        Assert.Equal(9, carousel.Position);
        carousel.SetIsScrollAnimated(false).SetPosition(4);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Throws<ArgumentOutOfRangeException>(() => carousel.SetItemsPerSnapPoint(0));
    }

    [Fact]
    public void VisibleNodesFollowTheScrollingAndChangeOnlyWhenTheSetDoes()
    {
        var carousel = Carousel(count: 6);
        var host = Host(carousel);
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        var changes = 0;
        carousel.VisibleNodesChanged += (_, _) => changes++;
        Assert.Single(carousel.VisibleNodes);
        Assert.Same(carousel.GetRealizedNode(0), carousel.VisibleNodes[0]);

        SwipeForward(host, surface, 0);

        Assert.Same(carousel.GetRealizedNode(1), Assert.Single(carousel.VisibleNodes));
        Assert.Equal(2, changes); // item 1 came in, item 0 went
        surface.Frame(2000);
        Assert.Equal(2, changes);
    }

    #endregion

    #region Item factory

    [Fact]
    public void TheFactoryMakesANodePerRealizedSlotRebindsRecycledOnesAndKeysKeepPoolsApart()
    {
        var created = 0;
        var binds = 0;
        var carousel = new SkUiCoreCarouselView().SetItemsSource(Enumerable.Range(0, 20).ToList()).SetLoop(false).SetIsScrollAnimated(false)
            .SetItemFactory(item =>
            {
                created++;
                return new SkUiCoreBox { Tag = (int)item! % 2 };
            }, (node, item) =>
            {
                binds++;
                Assert.Equal((int)item! % 2, node.Tag); // a node made for even items shows even items only
            }, static item => (int)item! % 2);
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);
        Assert.Equal(2, created); // the item in view and the next one
        Assert.Equal(created, carousel.CreatedItemNodes);

        for (var position = 1; position < 12; position++)
        {
            carousel.Position = position;
            surface.Frame(position * 16);
        }

        Assert.InRange(created, 3, 4); // a window of three slots, recycled per key
        Assert.True(binds > created, "recycled nodes are bound again");

        // A new factory makes the nodes again.
        var labels = 0;
        carousel.SetItemFactory(_ => { labels++; return new SkUiCoreLabel(); }, static (node, item) => ((SkUiCoreLabel)node).SetText(item?.ToString()));
        surface.Frame(500);
        Assert.Equal(3, labels);
        Assert.Equal("11", ((SkUiCoreLabel)carousel.GetRealizedNode(11)!).Text);
    }

    [Fact]
    public void WithoutAFactoryEachItemShowsItsText()
    {
        var carousel = new SkUiCoreCarouselView().SetItemsSource(Items(3));
        using var surface = new SkUiTestSurface(Host(carousel), 300, 200);
        surface.Frame(0);

        Assert.Equal("Item 0", Assert.IsType<SkUiCoreLabel>(carousel.GetRealizedNode(0)).Text);
    }

    #endregion

    #region Both layers

    private static readonly Color[] Colors7 =
        [Colors.Red, Colors.Orange, Colors.Gold, Colors.Green, Colors.Teal, Colors.Blue, Colors.Purple];

    [Fact]
    public void TheSameCoverFlowCarouselDrawsTheSameOnBothLayersMidScroll()
    {
        var effect = new SkUiCoverFlowEffect();
        var skui = new SkUiCarouselView
        {
            ItemsSource = Enumerable.Range(0, 7).ToList(), Loop = false, ItemExtent = 140, Position = 3, IsScrollAnimated = false, ItemEffect = effect,
            ItemTemplate = new DataTemplate(() =>
            {
                var box = new SkUiBox();
                box.SetBinding(SkUiBox.ColorProperty, new Binding(".", converter: new IndexColor()));
                return box;
            })
        };
        var core = new SkUiCoreCarouselView().SetItemsSource(Enumerable.Range(0, 7).ToList()).SetLoop(false).SetItemExtent(140)
            .SetPosition(3).SetIsScrollAnimated(false).SetItemEffect(effect)
            .SetItemFactory(static _ => new SkUiCoreBox(), static (node, item) => ((SkUiCoreBox)node).SetColor(Colors7[(int)item!]));
        using var skuiSurface = new SkUiTestSurface(new SkUiContentView { Content = skui, Background = Colors.White }, 400, 200);
        using var coreSurface = new SkUiTestSurface(new SkUiContentView { Content = Host(core), Background = Colors.White }, 400, 200);
        skuiSurface.Frame(0);
        coreSurface.Frame(0);

        // Halfway to the next item.
        _ = skui.ScrollView.ScrollToAsync(skui.ScrollView.ScrollX + 70, 0, animated: false);
        core.ScrollView.ScrollTo(core.ScrollView.ScrollX + 70, 0);
        skuiSurface.Frame(16);
        coreSurface.Frame(16);

        Assert.Equal(skui.ScrollView.ScrollX, core.ScrollView.ScrollX, 3);
        var differing = 0;
        for (var y = 0; y < 200; y += 2)
            for (var x = 0; x < 400; x += 2)
                if (skuiSurface.Bitmap.GetPixel(x, y) != coreSurface.Bitmap.GetPixel(x, y))
                    differing++;
        Assert.True(differing < 40, $"{differing} sampled pixels differ");
    }

    private sealed class IndexColor : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is int index ? Colors7[index] : null;

        public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    #endregion

    #region Indicator

    [Fact]
    public void ALinkedIndicatorCountsFollowsAndATapScrollsTheCarousel()
    {
        var carousel = Carousel(count: 4);
        var indicator = new SkUiCoreIndicatorView().SetCarousel(carousel);
        var host = Host(new SkUiCoreVerticalStackLayout().Add(carousel.SetHeight(180)).Add(indicator.SetHeight(20)));
        using var surface = new SkUiTestSurface(host, 300, 200);
        surface.Frame(0);
        Assert.Same(carousel, indicator.Carousel);
        Assert.Equal((4, 0), (indicator.Count, indicator.Position));

        SwipeForward(host, surface, 0);
        Assert.Equal(1, indicator.Position);
        Assert.Equal(1, indicator.DisplayedPosition, 3);

        indicator.SetPosition(3); // a tap
        Assert.Equal(3, carousel.Position);
        carousel.SetItemsPerSnapPoint(2);
        Assert.Equal((2, 1), (indicator.Count, indicator.Position));
        Assert.Equal(2, carousel.Position);

        // A carousel shows one indicator: linking another lets the first go.
        var second = new SkUiCoreIndicatorView().SetCarousel(carousel);
        Assert.Null(indicator.Carousel);
        Assert.Same(carousel, second.Carousel);
        indicator.SetPosition(0);
        Assert.Equal(2, carousel.Position);
        second.SetCarousel(null);
        Assert.Null(carousel.Indicator);
    }

    #endregion

    #region Autoplay

    [Fact]
    public void AutoplayStepsPerIntervalAndStopsWhileHiddenOrOutOfTheTree()
    {
        using var clock = new ManualGestureClock();
        var carousel = Carousel(loop: true).SetAutoPlayInterval(TimeSpan.FromSeconds(1));
        var stack = new SkUiCoreVerticalStackLayout();
        stack.Add(carousel.SetHeight(200));
        using var surface = new SkUiTestSurface(Host(stack), 300, 200);
        surface.Frame(0);
        Assert.True(carousel.IsAutoPlayScheduled);
        var now = 0d;
        void Play(double ms)
        {
            for (var end = now + ms; now < end;)
            {
                now += 16;
                clock.Advance(TimeSpan.FromMilliseconds(16));
                surface.Frame(now);
            }
        }

        Play(1050);
        Assert.Equal(1, carousel.Position);
        Play(1500);
        Assert.Equal(2, carousel.Position);

        carousel.SetIsVisible(false);
        Assert.False(carousel.IsAutoPlayScheduled);
        carousel.SetIsVisible(true);
        Assert.True(carousel.IsAutoPlayScheduled);
        carousel.SetIsAutoPlayPaused(true);
        Assert.False(carousel.IsAutoPlayScheduled);
        Play(3000);
        Assert.Equal(2, carousel.Position);
        carousel.SetIsAutoPlayPaused(false);

        // Hidden through an ancestor: held at the ticks, and a full interval once shown again.
        stack.SetIsVisible(false);
        Play(2500);
        Assert.Equal(2, carousel.Position);
        stack.SetIsVisible(true);
        Play(2100);
        Assert.Equal(3, carousel.Position);

        stack.Remove(carousel);
        Assert.False(carousel.IsAutoPlayScheduled);
    }

    #endregion
}
