using System.Collections.ObjectModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// C4 <see cref="SkUiCarouselView"/>: the layout (filling items, peek insets, several items in view, spacing, right to left,
/// vertical), virtual items and recycling, paging by swipes and flings (snap points from the panel), the position and current
/// item (events, commands, two-way), looping (a strip of copies moved back to its middle by corrections, also during flings),
/// collection changes keeping the current item, loading more, the empty view, the keyboard, and item effects placed by the
/// compositor; 1.17 several items per snap point (C3) and <see cref="SkUiCarouselView.VisibleViews"/> (C2).
/// </summary>
public class CarouselViewTests
{
    private static long _pointer = 160_000;

    private static SkUiScrollController Scroller(SkUiCarouselView carousel) => ((ISkUiScrollHost)carousel.ScrollView).Scroller;

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(index => $"Item {index}")];

    private static SkUiCarouselView Carousel(int count = 5, bool loop = false) =>
        new() { ItemsSource = Items(count), Loop = loop, ItemTemplate = new DataTemplate(() => new SkUiBox { Color = Colors.Blue }) };

    /// <summary>A fast swipe from <paramref name="from"/> to <paramref name="to"/> (a fling), released.</summary>
    private static void Swipe(SkUiView root, Point from, Point to, double startMs)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromMilliseconds(startMs)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point((from.X * 2 + to.X) / 3, (from.Y * 2 + to.Y) / 3), TimeSpan.FromMilliseconds(startMs + 10)));
        root.Touch(new(id, SkUiTouchAction.Moved, to, TimeSpan.FromMilliseconds(startMs + 20)));
        root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(startMs + 25)));
    }

    /// <summary>Renders frames until <paramref name="untilMs"/> (16 ms apart) from <paramref name="fromMs"/>.</summary>
    private static void Run(SkUiTestSurface surface, double fromMs, double untilMs)
    {
        for (var ms = fromMs; ms <= untilMs; ms += 16)
            surface.Frame(ms);
    }

    #region Layout

    [Fact]
    public void DefaultsMatchMaui()
    {
        var carousel = new SkUiCarouselView();
        Assert.True(carousel.Loop);
        Assert.Equal(0, carousel.Position);
        Assert.Null(carousel.CurrentItem);
        Assert.Equal(SnapPointsType.MandatorySingle, carousel.SnapPointsType);
        Assert.Equal(SnapPointsAlignment.Center, carousel.SnapPointsAlignment);
        Assert.Equal(ItemsLayoutOrientation.Horizontal, carousel.Orientation);
        Assert.True(carousel.IsSwipeEnabled);
        Assert.True(carousel.IsBounceEnabled);
        Assert.True(carousel.IsScrollAnimated);
        Assert.Equal(default, carousel.PeekAreaInsets);
        Assert.Equal(-1, carousel.RemainingItemsThreshold);
        Assert.Null(carousel.ItemEffect);
    }

    [Fact]
    public void ItemsFillTheCarouselAndOnlyThoseNearTheViewportExist()
    {
        var carousel = Carousel(count: 20);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal((300d, 300d, 20, 1), carousel.Geometry);
        // The item in view and one on either side (none before the first).
        Assert.Equal((0, 1), carousel.RealizedSlots);
        var first = (SkUiView)carousel.GetRealizedView(0)!;
        Assert.Equal(new Size(300, 200), first.Bounds.Size);
        Assert.Equal("Item 0", first.BindingContext);
        Assert.Equal("Item 0", carousel.CurrentItem);

        Assert.True(carousel.ScrollToIndex(10, animated: false).IsCompleted);
        Assert.Equal(3000, carousel.ScrollView.ScrollX);
        Assert.Equal(10, carousel.Position);
        Assert.Equal("Item 10", carousel.CurrentItem);
        Assert.Equal((9, 11), carousel.RealizedSlots);
    }

    [Fact]
    public void PeekInsetsShortenTheItemsAndTheirNeighborsShowInThem()
    {
        var carousel = Carousel(count: 5);
        carousel.PeekAreaInsets = new Thickness(40, 0);
        carousel.ItemSpacing = 10;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal((220d, 230d, 5, 1), carousel.Geometry);
        Assert.Equal(new Rect(40, 0, 220, 200), ((SkUiView)carousel.GetRealizedView(0)!.Parent!).Frame);
        carousel.ScrollToIndex(1, animated: false);
        // The second item is centered: its start at the inset, the first one peeking 30 DIPs into the start inset.
        Assert.Equal(230, carousel.ScrollView.ScrollX);
        Assert.Equal(270, ((SkUiView)carousel.GetRealizedView(1)!.Parent!).Frame.X);
    }

    [Fact]
    public void AnItemExtentShowsSeveralItemsAndStartAlignmentLinesTheCurrentOneUpAtTheStart()
    {
        var carousel = Carousel(count: 10);
        carousel.ItemExtent = 90;
        carousel.ItemSpacing = 15;
        carousel.SnapPointsAlignment = SnapPointsAlignment.Start;
        using var surface = new SkUiTestSurface(carousel, 300, 120);
        surface.Frame(0);
        Assert.Equal((90d, 105d, 10, 1), carousel.Geometry);
        // Three items in view, and one more after them.
        Assert.Equal((0, 3), carousel.RealizedSlots);
        carousel.ScrollToIndex(4, animated: false);
        Assert.Equal(420, carousel.ScrollView.ScrollX);
        Assert.Equal([0d, 105, 210, 315, 420, 525, 630, 735], Scroller(carousel).SnapOffsets(horizontal: true));
        Assert.Equal(4, carousel.Position);
    }

    [Fact]
    public void RightToLeftLaysTheItemsOutFromTheRight()
    {
        var carousel = Carousel(count: 4);
        carousel.FlowDirection = FlowDirection.RightToLeft;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        // The first item shows (the strip starts at its right end), the second one is to its left.
        Assert.Equal(900, carousel.ScrollView.ScrollX);
        Assert.Equal(900, ((SkUiView)carousel.GetRealizedView(0)!.Parent!).Frame.X);
        Assert.Equal(600, ((SkUiView)carousel.GetRealizedView(1)!.Parent!).Frame.X);
        carousel.Position = 2;
        surface.Frame(0);
        surface.Frame(1000);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void AVerticalCarouselPagesDownwards()
    {
        var carousel = Carousel(count: 4);
        carousel.Orientation = ItemsLayoutOrientation.Vertical;
        using var surface = new SkUiTestSurface(carousel, 200, 300);
        surface.Frame(0);
        Assert.Equal(new Rect(0, 300, 200, 300), ((SkUiView)carousel.GetRealizedView(1)!.Parent!).Frame);
        Swipe(carousel, new Point(100, 250), new Point(100, 100), startMs: 0);
        Run(surface, 30, 1500);
        Assert.Equal(300, carousel.ScrollView.ScrollY);
        Assert.Equal(1, carousel.Position);
    }

    [Fact]
    public void WithoutAHeightTheCarouselIsAsTallAsItsTallestItemInView()
    {
        var carousel = new SkUiCarouselView { Loop = false, ItemsSource = Items(3), ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 80 }) };
        var column = new SkUiVerticalStackLayout { Children = { carousel } };
        SkUiTestHelpers.Arrange(column, 300, 600);
        Assert.Equal(new Size(300, 80), carousel.Bounds.Size);
    }

    [Fact]
    public void ItemsFollowTheCarouselsHeightRequest()
    {
        // As on the demo page: the carousel in a star row above its indicator, in a grid with a height request.
        var carousel = Carousel(count: 4);
        var indicator = new SkUiIndicatorView { HeightRequest = 16 };
        carousel.IndicatorView = indicator;
        var grid = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)], RowSpacing = 8, HeightRequest = 260, VerticalOptions = LayoutOptions.Center };
        Grid.SetRow(indicator, 1);
        grid.Children.Add(carousel);
        grid.Children.Add(indicator);
        var host = new SkUiContentView { Content = grid };
        using var surface = new SkUiTestSurface(host, 340, 400);
        surface.Frame(0);
        Assert.Equal(236, carousel.Bounds.Height);
        Assert.Equal(new Size(340, 236), ((SkUiView)carousel.GetRealizedView(0)!).Bounds.Size);

        grid.HeightRequest = 180;
        surface.Frame(16);
        Assert.Equal(156, carousel.Bounds.Height);
        Assert.Equal(new Size(340, 156), ((SkUiView)carousel.GetRealizedView(0)!).Bounds.Size);
        Assert.Equal(new Size(340, 156), ((SkUiView)carousel.GetRealizedView(1)!).Bounds.Size);
    }

    #endregion

    #region Paging

    [Fact]
    public void ASwipeMovesOneItemAndRaisesThePositionEventsOnce()
    {
        var carousel = Carousel(count: 5);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var positions = new List<(int, int)>();
        var items = new List<object?>();
        carousel.PositionChanged += (_, args) => positions.Add((args.PreviousPosition, args.CurrentPosition));
        carousel.CurrentItemChanged += (_, args) => items.Add(args.CurrentItem);

        Swipe(carousel, new Point(250, 100), new Point(50, 100), startMs: 0);
        Run(surface, 30, 2000);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Equal(1, carousel.Position);
        Assert.Equal([(0, 1)], positions);
        Assert.Equal(["Item 1"], items);
        Assert.False(Scroller(carousel).Dragging, "dragging");
        Assert.False(Scroller(carousel).IsMotionRunning, "motion");
        Assert.False(carousel.IsScrolling);

        // A slow drag of less than half an item settles back.
        var id = ++_pointer;
        carousel.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, 100), TimeSpan.FromMilliseconds(2000)));
        carousel.Touch(new(id, SkUiTouchAction.Moved, new Point(160, 100), TimeSpan.FromMilliseconds(2100)));
        carousel.Touch(new(id, SkUiTouchAction.Moved, new Point(120, 100), TimeSpan.FromMilliseconds(2200)));
        Assert.True(carousel.IsDragging);
        Assert.True((bool)carousel.GetValue(SkUiCarouselView.IsDraggingProperty));
        carousel.Touch(new(id, SkUiTouchAction.Released, new Point(120, 100), TimeSpan.FromMilliseconds(2500)));
        Assert.False(carousel.IsDragging);
        Assert.False((bool)carousel.GetValue(SkUiCarouselView.IsDraggingProperty));
        Run(surface, 2500, 4000);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Equal(1, carousel.Position);
        Assert.Single(positions);
    }

    [Fact]
    public void SettingThePositionScrollsThereAndKeepsItDuringTheScroll()
    {
        var carousel = Carousel(count: 8);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var positions = new List<int>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);
        carousel.Position = 5;
        Assert.Equal([5], positions);
        Assert.Equal("Item 5", carousel.CurrentItem);
        Assert.True(carousel.IsScrolling);
        Run(surface, 0, 1000);
        Assert.Equal(1500, carousel.ScrollView.ScrollX);
        Assert.Equal([5], positions);

        // The current item scrolls there too; an item that is not in the list is ignored.
        carousel.CurrentItem = "Item 2";
        Assert.Equal(2, carousel.Position);
        carousel.CurrentItem = "Missing";
        Assert.Equal("Item 2", carousel.CurrentItem);
        Run(surface, 1000, 2000);
        Assert.Equal(600, carousel.ScrollView.ScrollX);

        // Beyond the last item: the last one.
        carousel.IsScrollAnimated = false;
        carousel.Position = 50;
        Assert.Equal(7, carousel.Position);
        Assert.Equal(2100, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void APositionSetBeforeTheItemsAppliesOnceTheyCome()
    {
        var carousel = new SkUiCarouselView { Loop = false, Position = 3 };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        carousel.ItemsSource = Items(5);
        surface.Frame(16);
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(900, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void SwipingCanBeTurnedOffWhileThePositionStillScrolls()
    {
        var carousel = Carousel(count: 5);
        carousel.IsSwipeEnabled = false;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Swipe(carousel, new Point(250, 100), new Point(50, 100), startMs: 0);
        Run(surface, 30, 1000);
        Assert.Equal(0, carousel.ScrollView.ScrollX);
        carousel.ScrollToIndex(2, animated: false);
        Assert.Equal(600, carousel.ScrollView.ScrollX);
    }

    #endregion

    #region Looping

    [Fact]
    public void ALoopingCarouselStartsInTheMiddleOfItsStripAndWrapsBothWays()
    {
        var carousel = Carousel(count: 3, loop: true);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var (_, stride, slots, copies) = carousel.Geometry;
        Assert.True(copies >= 3 && copies % 2 == 1);
        Assert.Equal(3 * copies, slots);
        var home = copies / 2 * 3 * stride;
        Assert.Equal(home, carousel.ScrollView.ScrollX);
        Assert.Equal(0, carousel.Position);
        // The last item shows before the first.
        Assert.Equal("Item 2", ((SkUiView)carousel.GetRealizedView(2)!).BindingContext);

        // Backwards from the first item: the last one.
        Swipe(carousel, new Point(50, 100), new Point(250, 100), startMs: 0);
        Run(surface, 30, 1500);
        Assert.Equal(2, carousel.Position);
        Assert.Equal(home - stride, carousel.ScrollView.ScrollX);
        // Setting the position takes the shorter way round: from the last to the first is one item forward.
        carousel.Position = 0;
        Run(surface, 1500, 2500);
        Assert.Equal(home, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void ALoopingCarouselScrollsOnWithoutAnEndAndMovesBackToItsMiddle()
    {
        var carousel = Carousel(count: 3, loop: true);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var (_, stride, slots, _) = carousel.Geometry;
        var length = slots * stride;
        var time = 0d;
        // 40 swipes forward: far past the strip's end, were it not moved back.
        for (var swipe = 0; swipe < 40; swipe++)
        {
            Swipe(carousel, new Point(250, 100), new Point(50, 100), startMs: time);
            Run(surface, time + 30, time + 1500);
            time += 1500;
            Assert.Equal((swipe + 1) % 3, carousel.Position);
            Assert.InRange(carousel.ScrollView.ScrollX, stride, length - 2 * stride);
            Assert.Equal(0, carousel.ScrollView.ScrollX % stride, 3);
        }
        Assert.Equal($"Item {carousel.Position}", carousel.CurrentItem);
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
        var carousel = new SkUiCarouselView
        {
            ItemsSource = items, Loop = loop, ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
            ItemTemplate = new DataTemplate(() =>
            {
                var box = new SkUiBox();
                box.BindingContextChanged += (_, _) => { if (box.Parent is not null) bound.Add(box.BindingContext); };
                return box;
            })
        };
        using var surface = new SkUiTestSurface(carousel, 100, 60);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(9);
        Run(surface, 16, 1000);
        _ = carousel.ScrollToIndex(loop ? 18 : 19);
        surface.Frame(1016);
        surface.Frame(1032);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(1232));

        if (replace)
            carousel.ItemsSource = Items(3);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var controller = Scroller(carousel);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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

    /// <summary>Items that a handler adds or removes before the one asked for are no newer request: the task is that of the scroll there.</summary>
    [Theory]
    [InlineData("PositionChanged", 1, true)]
    [InlineData("PositionChanged", 1, false)]
    [InlineData("PositionChanged", 2, true)]
    [InlineData("PositionChanged", 2, false)]
    [InlineData("PositionChanged", -1, true)]
    [InlineData("PositionChanged", -1, false)]
    [InlineData("CurrentItemChanged", 1, true)]
    [InlineData("CurrentItemChanged", 1, false)]
    [InlineData("IsScrolling", 1, true)]
    [InlineData("IsScrolling", -1, true)]
    [InlineData("Scrolled", 1, false)]
    public void ARequestWhoseItemAHandlerMovesFromRestEndsWithItsScroll(string during, int added, bool animated)
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.PositionChanged += (_, _) => Handle("PositionChanged");
        carousel.CurrentItemChanged += (_, _) => Handle("CurrentItemChanged");
        carousel.Scrolled += (_, _) => Handle("Scrolled");
        carousel.PropertyChanged += (_, args) => Handle(args.PropertyName);

        var scroll = carousel.ScrollToIndex(7, animated);

        Assert.True(handled);
        Run(surface, 16, 2500);
        Assert.True(scroll.IsCompletedSuccessfully, scroll.Status.ToString());
        Assert.Equal("Item 7", carousel.CurrentItem);
        Assert.Equal(7 + added, carousel.Position);
        Assert.Equal((7 + added) * 300, carousel.ScrollView.ScrollX, 1);
        return;

        void Handle(string? happened)
        {
            if (handled || happened != during)
                return;
            handled = true;
            for (var index = 0; index < added; index++)
                items.Insert(0, $"Earlier {index}");
            if (added < 0)
                items.RemoveAt(0);
        }
    }

    /// <summary>The same for a request that waits for the position being set.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARequestOfAHandlerWhoseItemMovesEndsWithItsScroll(bool animated)
    {
        var items = Items(10);
        var carousel = Carousel(count: 10);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.PositionChanged += (_, args) =>
        {
            if (args.CurrentPosition == 8 && asked is null)
                asked = carousel.ScrollToIndex(5, animated);
            else if (args.CurrentPosition == 5 && items.Count == 10)
                items.Insert(0, "Earlier");
        };

        var lost = carousel.ScrollToIndex(8);

        Assert.NotNull(asked);
        Assert.True(lost.IsCanceled);
        Run(surface, 16, 2500);
        Assert.True(asked.IsCompletedSuccessfully, asked.Status.ToString());
        Assert.Equal("Item 5", carousel.CurrentItem);
        Assert.Equal(1800, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>MAUI sets what handlers set in the order they did: a position set before or after a request keeps its place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APositionAndARequestOfAHandlerApplyInTheirOrder(bool requestLast)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.PositionChanged += (_, _) =>
        {
            if (asked is not null)
                return;
            if (requestLast)
                carousel.Position = 3;
            asked = carousel.ScrollToIndex(6);
            if (!requestLast)
                carousel.Position = 3;
        };

        carousel.Position = 8;

        Assert.NotNull(asked);
        Run(surface, 16, 2500);
        Assert.Equal(requestLast ? TaskStatus.RanToCompletion : TaskStatus.Canceled, asked.Status);
        Assert.Equal(requestLast ? 6 : 3, carousel.Position);
        Assert.Equal(requestLast ? 1800 : 900, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>MAUI never ends the set of a property whose handler throws: no request may wait for one that follows it.</summary>
    [Theory]
    [InlineData("PositionChanged", false)]
    [InlineData("PositionChanged", true)]
    [InlineData("CurrentItemChanged", false)]
    [InlineData("Position", false)]
    [InlineData("Position", true)]
    [InlineData("Scrolled", false)]
    [InlineData("Scrolled", true)]
    public void NoRequestWaitsForeverAfterAHandlerThrew(string during, bool asks)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Task? asked = null;
        var handled = false;
        carousel.PositionChanged += (_, _) => Handle("PositionChanged");
        carousel.CurrentItemChanged += (_, _) => Handle("CurrentItemChanged");
        carousel.Scrolled += (_, _) => Handle("Scrolled");
        carousel.PropertyChanged += (_, args) => Handle(args.PropertyName);

        Assert.Throws<InvalidOperationException>(() => { _ = carousel.ScrollToIndex(8, animated: false); });

        Run(surface, 16, 2500);
        Assert.True(asked?.IsCompleted ?? true);
        var later = carousel.ScrollToIndex(3);
        Run(surface, 2516, 5000);
        Assert.True(later.IsCompleted);
        return;

        void Handle(string? happened)
        {
            if (handled || happened != during)
                return;
            handled = true;
            if (asks)
                asked = carousel.ScrollToIndex(5);
            throw new InvalidOperationException("The app's.");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARequestOfAHandlerEndsWhenAnotherHandlerThrowsAsItRuns(bool animated)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Task? asked = null, next = null;
        carousel.PositionChanged += (_, args) =>
        {
            if (args.CurrentPosition == 8)
                asked = carousel.ScrollToIndex(5, animated);
            if (args.CurrentPosition != 5)
                return;
            next = carousel.ScrollToIndex(2, animated);
            throw new InvalidOperationException("The app's.");
        };

        Assert.Throws<InvalidOperationException>(() => { _ = carousel.ScrollToIndex(8); });

        Run(surface, 16, 2500);
        Assert.NotNull(asked);
        Assert.True(asked.IsCompleted);
        Assert.NotNull(next);
        Assert.True(next.IsCompleted);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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

    /// <summary>MAUI tells of a coming change before the change: a handler that throws there ends what waits too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARequestOfAHandlerEndsWhenAHandlerOfTheComingChangeThrows(bool set)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Task? asked = null;
        carousel.PositionChanged += (_, _) => asked ??= carousel.ScrollToIndex(6);
        carousel.PropertyChanging += (_, args) =>
        {
            if (asked is not null && args.PropertyName == nameof(carousel.Position))
                throw new InvalidOperationException("The app's.");
        };

        Assert.Throws<InvalidOperationException>(() =>
        {
            if (set)
                carousel.Position = 9;
            else
                _ = carousel.ScrollToIndex(9);
        });

        Assert.NotNull(asked);
        Run(surface, 16, 2500);
        if (set)
            _ = carousel.ScrollToIndex(2); // the first call that can tell
        Assert.True(asked.IsCompleted);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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

    /// <summary>
    /// Handlers change the items as a set position stops a scroll whose last frame the UI has not heard of: the scroll that runs
    /// then was asked for with the items before, and the one to the position is still needed.
    /// </summary>
    [Fact]
    public void APositionSetWhileHandlersChangeTheItemsRestsOnAnItem()
    {
        var items = Items(12);
        var carousel = Carousel(count: 12);
        carousel.ItemsSource = items;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(16);
        surface.Frame(32);
        _ = carousel.ScrollToIndex(3);
        Run(surface, 48, 96);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(136));
        var added = false;
        var replaced = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(carousel.IsScrolling) && !added)
            {
                added = true;
                items.Add("Last");
            }
            else if (args.PropertyName == nameof(carousel.Position) && !replaced)
            {
                replaced = true;
                carousel.ItemsSource = items = Items(20);
            }
        };

        carousel.Position = 9;

        Run(surface, 152, 2500);
        Assert.True(added && replaced);
        Assert.Equal(9, carousel.Position);
        Assert.Equal(2700, carousel.ScrollView.ScrollX, 1);
    }

    /// <summary>An item that a handler asks for as a refresh ends the scroll to an old one is where the carousel goes.</summary>
    [Theory]
    [InlineData("position")]
    [InlineData("animated")]
    [InlineData("jump")]
    public void AnItemAHandlerAsksForAsARefreshEndsTheScrollWins(string ask)
    {
        var carousel = Carousel(count: 10);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
        using var surface = new SkUiTestSurface(carousel, 300, 200);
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
    public void AFlingOfALoopingCarouselGoesOnAcrossTheMoveBackToTheMiddle()
    {
        var carousel = Carousel(count: 3, loop: true);
        carousel.SnapPointsType = SnapPointsType.None;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var (_, stride, slots, _) = carousel.Geometry;
        var start = carousel.ScrollView.ScrollX;
        var previous = start;
        var travelled = 0d;
        Assert.True(Scroller(carousel).StartFling(new Point(3000, 0)));
        for (var ms = 0; ms < 4000; ms += 16)
        {
            surface.Frame(ms);
            var x = carousel.ScrollView.ScrollX;
            var step = x - previous;
            // Moved back by whole cycles: what shows goes on.
            var cycle = 3 * stride;
            step -= Math.Round(step / cycle) * cycle;
            Assert.InRange(step, -0.5, 200);
            travelled += step;
            previous = x;
            Assert.InRange(x, 0, slots * stride - 300);
        }
        Assert.False(carousel.IsScrolling);
        // A 3000 DIP/s fling travels about 1500 DIPs.
        Assert.InRange(travelled, 1300, 1600);
        Assert.Equal((int)Math.Round(travelled / stride) % 3, carousel.Position);
    }

    [Fact]
    public void ASwipeAcrossTheMoveBackToTheMiddleGoesOneItemFromWhereTheDragStarted()
    {
        var carousel = Carousel(count: 3, loop: true);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var (_, stride, _, _) = carousel.Geometry;
        var home = carousel.ScrollView.ScrollX;
        // A fast drag of 2.6 items: past 0.75 of a cycle, so the strip moves back by a cycle (900) during the drag.
        var id = ++_pointer;
        carousel.Touch(new(id, SkUiTouchAction.Pressed, new Point(290, 100), TimeSpan.FromMilliseconds(0)));
        for (var step = 1; step <= 6; step++)
            carousel.Touch(new(id, SkUiTouchAction.Moved, new Point(290 - step * 130, 100), TimeSpan.FromMilliseconds(step * 5)));
        Assert.Equal(home + 780 - 3 * stride, carousel.ScrollView.ScrollX);
        carousel.Touch(new(id, SkUiTouchAction.Released, new Point(-490, 100), TimeSpan.FromMilliseconds(32)));
        Run(surface, 40, 2000);
        // One item from the drag's origin, which moved with the strip (not one item past the origin before the move).
        Assert.Equal(home + stride - 3 * stride, carousel.ScrollView.ScrollX);
        Assert.Equal(1, carousel.Position);
    }

    [Fact]
    public void HalfItemOffsetsRoundTheSameWayInBothDirections()
    {
        var carousel = Carousel(count: 6);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var scroller = Scroller(carousel);
        foreach (var (offset, expected) in new[] { (150d, 1), (450d, 2), (750d, 3), (1050d, 4), (449d, 1) })
        {
            scroller.SetOffset(offset, 0);
            Assert.Equal(expected, carousel.Position);
        }
    }

    [Fact]
    public void ASingleItemDoesNotLoop()
    {
        var carousel = Carousel(count: 1, loop: true);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal((300d, 300d, 1, 1), carousel.Geometry);
        Assert.Equal(0, carousel.ScrollView.ScrollX);
    }

    #endregion

    #region Items

    [Fact]
    public void CollectionChangesKeepTheCurrentItem()
    {
        var items = Items(5);
        var carousel = new SkUiCarouselView { Loop = false, ItemsSource = items, IsScrollAnimated = false };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        carousel.Position = 2;

        items.Insert(0, "New");
        surface.Frame(16);
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 2", carousel.CurrentItem);
        Assert.Equal(900, carousel.ScrollView.ScrollX);

        items.Add("Last");
        surface.Frame(32);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(900, carousel.ScrollView.ScrollX);

        // The current item removed: the position stays (another item there).
        items.RemoveAt(3);
        surface.Frame(48);
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal("Item 3", ((SkUiView)carousel.GetRealizedView(3)!).BindingContext);

        var positions = new List<(int, int)>();
        carousel.PositionChanged += (_, args) => positions.Add((args.PreviousPosition, args.CurrentPosition));
        items.Clear();
        surface.Frame(64);
        Assert.Null(carousel.CurrentItem);
        Assert.Equal(0, carousel.Position);
        Assert.Equal([(3, 0)], positions);
        Assert.Equal((-1, -1), carousel.RealizedSlots);
    }

    /// <summary>
    /// Issue #269 was on <see cref="SkUiCoreCarouselView"/> only; the same test there (<see cref="CoreCarouselViewTests"/>) keeps
    /// the layers alike.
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
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = loop };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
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

    /// <summary>
    /// A <c>CurrentItemChanged</c> handler changes the items as the current item is set: the carousel goes to where that item is
    /// now, or by <see cref="ItemsUpdatingScrollMode"/> to the item at its position. The handler finds the position already set.
    /// </summary>
    [Theory]
    [InlineData("insert", ItemsUpdatingScrollMode.KeepItemsInView, false, 9, "Item 8")]
    [InlineData("insert", ItemsUpdatingScrollMode.KeepItemsInView, true, 9, "Item 8")]
    [InlineData("remove", ItemsUpdatingScrollMode.KeepItemsInView, false, 7, "Item 8")]
    [InlineData("remove", ItemsUpdatingScrollMode.KeepItemsInView, true, 7, "Item 8")]
    [InlineData("remove asked", ItemsUpdatingScrollMode.KeepItemsInView, false, 8, "Item 9")]
    [InlineData("insert and remove", ItemsUpdatingScrollMode.KeepItemsInView, false, 8, "Item 8")]
    [InlineData("insert", ItemsUpdatingScrollMode.KeepScrollOffset, false, 8, "Item 7")]
    [InlineData("remove", ItemsUpdatingScrollMode.KeepScrollOffset, false, 8, "Item 9")]
    [InlineData("append", ItemsUpdatingScrollMode.KeepScrollOffset, false, 8, "Item 8")]
    [InlineData("insert", ItemsUpdatingScrollMode.KeepLastItemInView, false, 10, "Item 9")]
    public void ACurrentItemSetIsScrolledToWhenAHandlerChangesTheItems(string change, ItemsUpdatingScrollMode mode, bool loop, int position, string item)
    {
        var items = Items(10);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = loop, ItemsUpdatingScrollMode = mode };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        int? told = null;
        carousel.CurrentItemChanged += (_, _) =>
        {
            if (told is not null)
                return;
            told = carousel.Position;
            switch (change)
            {
                case "insert": items.Insert(0, "New"); break;
                case "remove": items.RemoveAt(0); break;
                case "remove asked": items.RemoveAt(8); break;
                case "insert and remove": items.Insert(0, "New"); items.RemoveAt(0); break;
                case "append": items.Add("New"); break;
            }
        };

        carousel.CurrentItem = "Item 8";
        Run(surface, 16, 1500);

        Assert.Equal(8, told);
        Assert.Equal((position, item), (carousel.Position, carousel.CurrentItem));
        Assert.Equal(position, carousel.ScrollPosition, 6);
    }

    /// <summary>As above, from a handler that hears of the position while MAUI sets it; one that asks for an item itself wins.</summary>
    [Theory]
    [InlineData("insert", 9, "Item 8")]
    [InlineData("append", 8, "Item 8")]
    [InlineData("ask", 3, "Item 3")]
    [InlineData("ask past the end", 9, "Item 9")]
    public void ACurrentItemSetIsScrolledToWhenAPropertyChangedHandlerChangesTheItems(string change, int position, string item)
    {
        var items = Items(10);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = false };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        var handled = false;
        var positions = new List<(int, int)>();
        carousel.PositionChanged += (_, args) => positions.Add((args.PreviousPosition, args.CurrentPosition));
        carousel.PropertyChanged += (_, args) =>
        {
            if (handled || args.PropertyName != nameof(SkUiCarouselView.Position))
                return;
            handled = true;
            switch (change)
            {
                case "insert": items.Insert(0, "New"); break;
                case "append": items.Add("New"); break;
                case "ask": _ = carousel.ScrollToIndex(3); break;
                case "ask past the end": carousel.Position = 50; break;
            }
        };

        carousel.CurrentItem = "Item 8";
        Run(surface, 16, 1500);

        Assert.True(handled);
        Assert.Equal((position, item), (carousel.Position, carousel.CurrentItem));
        Assert.Equal(position, carousel.ScrollPosition, 6);
        Assert.Equal([(0, position)], positions);
    }

    /// <summary>
    /// A <c>ScrollToIndex</c> made as <c>CurrentItem</c> sets the position keeps its task and its <c>animated</c>: the task ends with
    /// its scroll, also when a handler moves its item, and is cancelled when a position set after it wins.
    /// </summary>
    [Theory]
    [InlineData(true, "", 3)]
    [InlineData(false, "", 3)]
    [InlineData(true, "insert", 4)]
    [InlineData(false, "insert", 4)]
    [InlineData(true, "position", 5)]
    [InlineData(false, "position", 5)]
    [InlineData(true, "position later", 5)]
    [InlineData(false, "position later", 5)]
    public void ARequestMadeAsACurrentItemSetsThePositionEnds(bool animated, string then, int position)
    {
        var items = Items(10);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = false };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        Task? task = null;
        var handled = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (task is not null || args.PropertyName != nameof(SkUiCarouselView.Position))
                return;
            task = carousel.ScrollToIndex(3, animated);
            if (then == "position")
                carousel.Position = 5;
        };
        carousel.PositionChanged += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            if (then == "insert")
                items.Insert(0, "New");
            else if (then == "position later")
                carousel.Position = 5;
        };

        carousel.CurrentItem = "Item 8";
        if (then.Length == 0)
            Assert.Equal(animated ? 0 : 3, carousel.ScrollPosition, 6);
        Run(surface, 16, 1500);

        Assert.Equal(position, carousel.Position);
        Assert.Equal(position, carousel.ScrollPosition, 6);
        Assert.Equal(then.StartsWith("position", StringComparison.Ordinal) ? TaskStatus.Canceled : TaskStatus.RanToCompletion, task!.Status);
    }

    /// <summary>As above, with an item that a handler moved, and a handler that throws as the request's scroll stops the running one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARequestMadeAsACurrentItemSetsThePositionEndsWhenAHandlerThrows(bool animated)
    {
        var items = Items(10);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = false };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        _ = carousel.ScrollToIndex(5);
        Run(surface, 16, 100);
        Task? task = null;
        var moved = false;
        var thrown = false;
        carousel.PropertyChanged += (_, args) =>
        {
            if (task is null && args.PropertyName == nameof(SkUiCarouselView.Position))
                task = carousel.ScrollToIndex(3, animated);
            else if (moved && !thrown && args.PropertyName == nameof(SkUiCarouselView.IsScrolling))
            {
                thrown = true;
                throw new InvalidOperationException("handler");
            }
        };
        carousel.PositionChanged += (_, _) =>
        {
            if (moved)
                return;
            moved = true;
            items.Insert(0, "New");
        };

        Assert.Throws<InvalidOperationException>(() => carousel.CurrentItem = "Item 8");

        Assert.True(thrown);
        Assert.Equal(TaskStatus.Canceled, task!.Status);
    }

    /// <summary>A handler asks for the very item being set: the carousel goes there, and the request's task ends with its scroll.</summary>
    [Theory]
    [InlineData("item", true)]
    [InlineData("item", false)]
    [InlineData("position", true)]
    [InlineData("position", false)]
    public void ARequestForTheCurrentItemBeingSetEndsWithTheScrollThere(string during, bool animated)
    {
        var carousel = new SkUiCarouselView { ItemsSource = Items(10), Loop = false };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        Task? task = null;
        carousel.CurrentItemChanged += (_, _) => Ask("item");
        carousel.PositionChanged += (_, _) => Ask("position");

        carousel.CurrentItem = "Item 8";
        Assert.Equal(animated ? 0 : 8, carousel.ScrollPosition, 6); // the request's own animated
        Run(surface, 16, 1500);

        Assert.Equal((8, "Item 8"), (carousel.Position, carousel.CurrentItem));
        Assert.Equal(8, carousel.ScrollPosition, 6);
        Assert.Equal(TaskStatus.RanToCompletion, task!.Status);

        void Ask(string told)
        {
            if (told == during && task is null)
                task = carousel.ScrollToIndex(8, animated);
        }
    }

    /// <summary>As above, but the handler of the item's event also asks for an item itself, which wins.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnItemAHandlerAsksForWinsOverTheCurrentItemSet(bool insertFirst, bool byCurrentItem)
    {
        var items = Items(10);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = false };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = carousel }, 300, 200);
        surface.Frame(0);
        var handled = false;
        carousel.CurrentItemChanged += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            if (insertFirst)
                items.Insert(0, "New");
            if (byCurrentItem)
                carousel.CurrentItem = "Item 3";
            else
                _ = carousel.ScrollToIndex(items.IndexOf("Item 3"));
            if (!insertFirst)
                items.Insert(0, "New");
        };

        carousel.CurrentItem = "Item 8";
        Run(surface, 16, 1500);

        Assert.Equal((4, "Item 3"), (carousel.Position, carousel.CurrentItem));
        Assert.Equal(4, carousel.ScrollPosition, 6);
    }

    [Fact]
    public void ItemsAppendedDuringAFlingDoNotStopIt()
    {
        var items = Items(30);
        var carousel = new SkUiCarouselView { Loop = false, ItemsSource = items, SnapPointsType = SnapPointsType.None };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.True(Scroller(carousel).StartFling(new Point(2000, 0)));
        surface.Frame(0);
        surface.Frame(100);
        var during = carousel.ScrollView.ScrollX;
        items.Add("More");
        surface.Frame(116);
        Assert.True(carousel.IsScrolling);
        Run(surface, 132, 3000);
        Assert.InRange(carousel.ScrollView.ScrollX, during + 300, 1100);
    }

    [Fact]
    public void TheThresholdAsksForMoreItemsOncePerCount()
    {
        var items = Items(6);
        var carousel = new SkUiCarouselView { Loop = false, ItemsSource = items, RemainingItemsThreshold = 1, IsScrollAnimated = false };
        var reached = 0;
        carousel.RemainingItemsThresholdReached += (_, _) => reached++;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal(0, reached);
        carousel.Position = 4;
        Assert.Equal(1, reached);
        carousel.Position = 5;
        Assert.Equal(1, reached);
        items.Add("Item 6");
        surface.Frame(16);
        Assert.Equal(2, reached);
    }

    [Fact]
    public void TheEmptyViewShowsWithoutItems()
    {
        var empty = new SkUiLabel { Text = "Nothing" };
        var carousel = new SkUiCarouselView { EmptyView = empty };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.True(empty.IsShown);
        carousel.ItemsSource = Items(2);
        surface.Frame(16);
        Assert.False(empty.IsShown);
    }

    [Fact]
    public void ViewsAreRecycledPerTemplateAsTheCarouselScrolls()
    {
        var created = 0;
        var carousel = new SkUiCarouselView
        {
            Loop = false,
            ItemsSource = Items(50),
            IsScrollAnimated = false,
            ItemTemplate = new DataTemplate(() => { created++; return new SkUiBox(); })
        };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        for (var index = 1; index < 50; index++)
        {
            carousel.Position = index;
            surface.Frame(index * 16);
        }
        Assert.InRange(created, 2, 6);
    }

    [Fact]
    public void ItemViewsTakeTheCurrentNextAndPreviousVisualStates()
    {
        var carousel = Carousel(count: 4, loop: true);
        carousel.ItemExtent = 100;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal(SkUiCarouselView.CurrentItemVisualState, carousel.ItemVisualState(0));
        Assert.Equal(SkUiCarouselView.NextItemVisualState, carousel.ItemVisualState(1));
        Assert.Equal(SkUiCarouselView.DefaultItemVisualState, carousel.ItemVisualState(2));
        Assert.Equal(SkUiCarouselView.PreviousItemVisualState, carousel.ItemVisualState(3));
        carousel.IsScrollAnimated = false;
        carousel.Position = 1;
        Assert.Equal(SkUiCarouselView.PreviousItemVisualState, carousel.ItemVisualState(0));
        Assert.Equal(SkUiCarouselView.CurrentItemVisualState, carousel.ItemVisualState(1));
        Assert.Equal(SkUiCarouselView.NextItemVisualState, carousel.ItemVisualState(2));
    }

    [Fact]
    public void OnlyTheNearestCopyOfTheCurrentItemTakesItsVisualState()
    {
        // Two items in a viewport of three: copies of both show.
        var carousel = Carousel(count: 2, loop: true);
        carousel.ItemExtent = 100;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var states = carousel.ItemVisualStates.ToList();
        Assert.True(states.Count(state => state.Index == 0) > 1);
        Assert.Single(states, state => state.State == SkUiCarouselView.CurrentItemVisualState);
        Assert.Single(states, state => state.State == SkUiCarouselView.NextItemVisualState);
        Assert.Single(states, state => state.State == SkUiCarouselView.PreviousItemVisualState);
        Assert.Equal(0, states.Single(state => state.State == SkUiCarouselView.CurrentItemVisualState).Index);
    }

    #endregion

    #region Several items per snap point

    private static SkUiCarouselView PagedCarousel(bool loop, int perPage = 3) =>
        new()
        {
            ItemsSource = Items(10), Loop = loop, ItemsPerSnapPoint = perPage,
            ItemTemplate = new DataTemplate(() => new SkUiButton { Text = "Card" })
        };

    /// <summary>A slow drag along the axis by <paramref name="distance"/> (no fling), released after a pause.</summary>
    private static void Drag(SkUiView root, double distance, double startMs)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(250, 100), TimeSpan.FromMilliseconds(startMs)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 100), TimeSpan.FromMilliseconds(startMs + 100)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(250 - distance, 100), TimeSpan.FromMilliseconds(startMs + 200)));
        root.Touch(new(id, SkUiTouchAction.Released, new Point(250 - distance, 100), TimeSpan.FromMilliseconds(startMs + 500)));
    }

    [Fact]
    public void PagesOfThreeFillTheCarouselAndSwipePageByPageToTheShortLastPage()
    {
        var carousel = PagedCarousel(loop: false);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal(100, ((SkUiView)carousel.GetRealizedView(2)!).Width, 3);
        var positions = new List<int>();
        var scrolls = new List<double>();
        carousel.PositionChanged += (_, args) => positions.Add(args.CurrentPosition);

        for (var swipe = 0; swipe < 4; swipe++)
        {
            Swipe(carousel, new Point(250, 100), new Point(50, 100), startMs: swipe * 2000);
            Run(surface, swipe * 2000 + 30, swipe * 2000 + 1900);
            scrolls.Add(carousel.ScrollView.ScrollX);
        }

        Assert.Equal([300, 600, 700, 700], scrolls); // the last page (item 10) rests at the end
        Assert.Equal([3, 6, 9], positions);
        Assert.Equal("Item 9", carousel.CurrentItem);
        Swipe(carousel, new Point(50, 100), new Point(250, 100), startMs: 8000);
        Run(surface, 8030, 9900);
        Assert.Equal(600, carousel.ScrollView.ScrollX);
        Assert.Equal(6, carousel.Position);
    }

    [Fact]
    public void ALoopingCarouselStartsEachRoundAgainAtItsFirstItem()
    {
        var carousel = PagedCarousel(loop: true);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var positions = new List<double>();

        for (var swipe = 0; swipe < 6; swipe++)
        {
            Swipe(carousel, new Point(250, 100), new Point(50, 100), startMs: swipe * 2000);
            Run(surface, swipe * 2000 + 30, swipe * 2000 + 1900);
            positions.Add(carousel.ScrollPosition);
        }

        // 1–3, 4–6, 7–9, 10 (a short step), then the same pages again.
        Assert.Equal([3, 6, 9, 0, 3, 6], positions);
        Assert.Equal(6, carousel.Position);
    }

    [Fact]
    public void MandatorySnapsToTheNearestPageAndNoneIgnoresThePages()
    {
        var carousel = PagedCarousel(loop: false);
        carousel.SnapPointsType = SnapPointsType.Mandatory;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);

        Drag(carousel, 140, startMs: 0); // less than half a page
        Run(surface, 500, 2000);
        Assert.Equal(0, carousel.ScrollView.ScrollX);
        Drag(carousel, 200, startMs: 2000);
        Run(surface, 2500, 4000);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Equal(3, carousel.Position);

        carousel.SnapPointsType = SnapPointsType.None;
        Drag(carousel, 140, startMs: 4000);
        Run(surface, 4500, 6000);
        Assert.Equal(440, carousel.ScrollView.ScrollX, 1);
        Assert.Equal(3, carousel.Position); // nearer to page 2's first item than to page 3's
    }

    [Fact]
    public void APositionInsideAPageGoesToThePagesFirstItem()
    {
        var carousel = PagedCarousel(loop: false);
        carousel.IsScrollAnimated = false;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var positions = new List<(int, int)>();
        carousel.PositionChanged += (_, args) => positions.Add((args.PreviousPosition, args.CurrentPosition));

        carousel.Position = 4;
        Assert.Equal(3, carousel.Position);
        Assert.Equal("Item 3", carousel.CurrentItem);
        Assert.Equal(300, carousel.ScrollView.ScrollX);
        Assert.Equal([(0, 3)], positions); // once, from the position before
        carousel.Position = 8;
        Assert.Equal(6, carousel.Position);

        carousel.CurrentItem = "Item 1";
        Assert.Equal(0, carousel.Position);
        Assert.Equal("Item 0", carousel.CurrentItem);
        carousel.ScrollToIndex(9, animated: false);
        Assert.Equal(9, carousel.Position);
        Assert.Equal(700, carousel.ScrollView.ScrollX);
    }

    [Fact]
    public void APositionSetBeforeTheItemsAndAChangedPageSizeGoToAPagesFirstItem()
    {
        var carousel = new SkUiCarouselView { Loop = false, Position = 5, ItemsPerSnapPoint = 3 };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        carousel.ItemsSource = Items(10);
        surface.Frame(16);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(300, carousel.ScrollView.ScrollX);

        carousel.ItemsPerSnapPoint = 1;
        surface.Frame(32);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(900, carousel.ScrollView.ScrollX); // the same item, one per page now
        carousel.Position = 5;
        Run(surface, 1000, 2000);
        carousel.ItemsPerSnapPoint = 2;
        surface.Frame(2016);
        Assert.Equal(4, carousel.Position);
        Assert.Equal(600, carousel.ScrollView.ScrollX); // at once, not animated
    }

    [Fact]
    public void ArrowKeysAndScreenReadersStepAPage()
    {
        var carousel = PagedCarousel(loop: false);
        carousel.HeightRequest = 200;
        var root = new SkUiVerticalStackLayout { Children = { carousel } };
        using var surface = new SkUiTestSurface(root, 300, 300);
        surface.Frame(0);
        ((SkUiView)carousel.GetRealizedView(0)!).Focus();

        root.FocusManager.KeyDown(SkUiKey.Right);
        Assert.Equal(3, carousel.Position);
        root.FocusManager.KeyDown(SkUiKey.Right);
        root.FocusManager.KeyDown(SkUiKey.Right);
        Assert.Equal(9, carousel.Position);
        var stepper = (ISkUiScrollStepper)carousel;
        Assert.False(stepper.CanStep(forward: true)); // the last page
        Assert.True(stepper.Step(forward: false, page: false));
        Assert.Equal(6, carousel.Position);
        root.FocusManager.KeyDown(SkUiKey.Home);
        Assert.Equal(0, carousel.Position);
        root.FocusManager.KeyDown(SkUiKey.End);
        Assert.Equal(9, carousel.Position);

        carousel.Loop = true;
        Assert.True(stepper.Step(forward: true, page: false));
        Assert.Equal(0, carousel.Position); // past the last page to the first
        Assert.True(stepper.Step(forward: false, page: false));
        Assert.Equal(9, carousel.Position);
    }

    [Fact]
    public void ALinkedIndicatorCountsPagesFollowsThemAndATapGoesToAPage()
    {
        var carousel = PagedCarousel(loop: false);
        carousel.HeightRequest = 180;
        var indicator = new SkUiIndicatorView { HeightRequest = 20 };
        carousel.IndicatorView = indicator;
        var column = new SkUiVerticalStackLayout { Children = { carousel, indicator } };
        using var surface = new SkUiTestSurface(column, 300, 200);
        surface.Frame(0);
        Assert.Equal(4, indicator.Count);

        // While dragging, the selection is that far into the pages.
        var id = ++_pointer;
        column.Touch(new(id, SkUiTouchAction.Pressed, new Point(250, 90), TimeSpan.FromMilliseconds(0)));
        column.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 90), TimeSpan.FromMilliseconds(100)));
        column.Touch(new(id, SkUiTouchAction.Moved, new Point(90, 90), TimeSpan.FromMilliseconds(200)));
        Assert.Equal(160 / 300d, indicator.DisplayedPosition, 3);
        column.Touch(new(id, SkUiTouchAction.Released, new Point(90, 90), TimeSpan.FromMilliseconds(500)));
        Run(surface, 500, 2500);
        Assert.Equal(3, carousel.Position);
        Assert.Equal(1, indicator.Position);

        // A tap on the last indicator goes to the last page.
        var id2 = ++_pointer;
        var last = new Point(indicator.Bounds.Center.X + (6 + 8) * 1.5, 190);
        column.Touch(new(id2, SkUiTouchAction.Pressed, last, TimeSpan.FromMilliseconds(2600)));
        column.Touch(new(id2, SkUiTouchAction.Released, last, TimeSpan.FromMilliseconds(2650)));
        Assert.Equal(9, carousel.Position);
        Run(surface, 2700, 4000);
        Assert.Equal(700, carousel.ScrollView.ScrollX);
        Assert.Equal(3, indicator.Position);
        Assert.Equal(3, indicator.DisplayedPosition, 3);

        // Another page size: the count and the position follow, and the carousel stays on its item's page.
        carousel.ItemsPerSnapPoint = 2;
        Assert.Equal((5, 4), (indicator.Count, indicator.Position));
        Assert.Equal(8, carousel.Position);
        carousel.ItemsPerSnapPoint = 1;
        Assert.Equal((10, 8), (indicator.Count, indicator.Position));
        Assert.Equal(8, carousel.Position);
    }

    #endregion

    #region VisibleViews

    /// <summary>The items the views in <see cref="SkUiCarouselView.VisibleViews"/> show, in order.</summary>
    private static List<object?> VisibleItems(SkUiCarouselView carousel) => [.. carousel.VisibleViews.Select(static view => view.BindingContext)];

    [Fact]
    public void VisibleViewsAreTheViewsInViewWithoutThoseCreatedAhead()
    {
        var carousel = Carousel(count: 20);
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal((0, 1), carousel.RealizedSlots); // the next item exists, touching the viewport
        Assert.Equal(["Item 0"], VisibleItems(carousel));
        Assert.Same(carousel.GetRealizedView(0), carousel.VisibleViews[0]);

        carousel.ScrollToIndex(10, animated: false);
        Assert.Equal(["Item 10"], VisibleItems(carousel));

        // Between two items, both show.
        Scroller(carousel).SetOffset(3100, 0);
        Assert.Equal(["Item 10", "Item 11"], VisibleItems(carousel));
    }

    [Fact]
    public void VisibleViewsIncludeNeighborsPeekingIntoTheInsets()
    {
        var carousel = Carousel(count: 5);
        carousel.PeekAreaInsets = new Thickness(40, 0);
        carousel.ItemSpacing = 10;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Equal(["Item 0", "Item 1"], VisibleItems(carousel));
        carousel.ScrollToIndex(1, animated: false);
        Assert.Equal(["Item 0", "Item 1", "Item 2"], VisibleItems(carousel));
    }

    [Fact]
    public void VisibleViewsReadLateAreCurrentAndRightToLeftKeepsTheStripOrder()
    {
        var carousel = Carousel(count: 10);
        carousel.ItemExtent = 120;
        carousel.SnapPointsAlignment = SnapPointsAlignment.Start;
        carousel.FlowDirection = FlowDirection.RightToLeft;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        carousel.ScrollToIndex(4, animated: false);
        // Read only now: filled from where the carousel is. Items 4 and 5 whole, 6 partly.
        Assert.Equal(["Item 4", "Item 5", "Item 6"], VisibleItems(carousel));
    }

    [Fact]
    public void VisibleViewsChangeOnceForEachViewEnteringOrLeavingDuringARenderThreadFling()
    {
        var carousel = Carousel(count: 50);
        carousel.ItemExtent = 100;
        carousel.SnapPointsType = SnapPointsType.None;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var views = carousel.VisibleViews;
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedEventArgs>();
        views.CollectionChanged += (_, change) => changes.Add(change);
        Assert.True(Scroller(carousel).StartFling(new Point(1500, 0)));
        for (var ms = 0; ms < 3000; ms += 16)
        {
            surface.Frame(ms);
            var x = carousel.ScrollView.ScrollX;
            // Always the items whose bounds reach into [x, x + 300].
            var first = (int)Math.Floor((x + 0.5) / 100);
            var last = (int)Math.Ceiling((x + 300 - 0.5) / 100) - 1;
            Assert.Equal([.. Enumerable.Range(first, last - first + 1).Select(index => (object?)$"Item {index}")], VisibleItems(carousel));
        }
        Assert.False(carousel.IsScrolling);
        Assert.True(carousel.ScrollView.ScrollX > 500);
        Assert.NotEmpty(changes);
        Assert.All(changes, change =>
        {
            Assert.NotEqual(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, change.Action);
            Assert.Single((change.NewItems ?? change.OldItems)!);
        });
    }

    [Fact]
    public void ALoopingCarouselWithFewerItemsThanFitListsEachCopy()
    {
        var carousel = Carousel(count: 2, loop: true);
        carousel.ItemExtent = 90;
        carousel.SnapPointsAlignment = SnapPointsAlignment.Start;
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        // 300 DIPs of 90 DIP items: three whole and a part of a fourth, the two items taking turns.
        Assert.Equal(["Item 0", "Item 1", "Item 0", "Item 1"], VisibleItems(carousel));
        Assert.Equal(4, carousel.VisibleViews.Distinct().Count());
    }

    [Fact]
    public void WithAnItemEffectVisibleViewsAreTheViewsItDraws()
    {
        var carousel = Carousel(count: 20);
        carousel.ItemExtent = 120;
        carousel.ItemEffect = new SkUiCoverFlowEffect { VisibleSideItems = 2 };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        carousel.ScrollToIndex(10, animated: false);
        // Cover flow stacks the side items close to the current one: two on either side draw, farther ones are transparent.
        Assert.Equal(["Item 8", "Item 9", "Item 10", "Item 11", "Item 12"], VisibleItems(carousel));
    }

    [Fact]
    public void VisibleViewsEmptyWithoutItemsAndFollowTheItems()
    {
        var items = Items(3);
        var carousel = new SkUiCarouselView { ItemsSource = items, Loop = false, ItemTemplate = new DataTemplate(() => new SkUiBox()) };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        Assert.Single(carousel.VisibleViews);
        items.Clear();
        surface.Frame(16);
        Assert.Empty(carousel.VisibleViews);
        items.Add("Back");
        surface.Frame(32);
        Assert.Equal(["Back"], VisibleItems(carousel));
    }

    [Fact]
    public void KeepingVisibleViewsCurrentAllocatesNothingWhileTheSetStaysTheSame()
    {
        static long PerStep(bool read)
        {
            var carousel = Carousel(count: 20);
            using var surface = new SkUiTestSurface(carousel, 300, 200);
            surface.Frame(0);
            if (read)
                _ = carousel.VisibleViews;
            var scroller = Scroller(carousel);
            var step = 0;
            // Back and forth between items 0 and 1, so both stay in view.
            void Step() => scroller.SetOffset(10 + step++ % 20 * 10, 0);
            for (var i = 0; i < 40; i++)
                Step();
            Assert.True(!read || carousel.VisibleViews.Count == 2);
            var fewest = long.MaxValue;
            for (var batch = 0; batch < 3; batch++)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 60; i++)
                    Step();
                fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - allocated);
            }
            return fewest / 60;
        }

        Assert.Equal(PerStep(read: false), PerStep(read: true));
    }

    #endregion
}

/// <summary>The carousel's documented XAML: MAUI's names, a linked indicator, an effect, bindings.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class CarouselViewXamlTests
{
    public sealed class Destination(string name)
    {
        public string Name { get; } = name;
    }

    public sealed class Model
    {
        public ObservableCollection<Destination> Destinations { get; } = [new("Moscow"), new("Algarve"), new("Athens"), new("Dubai")];
        public object? Selected { get; set; }
        public int Loads { get; private set; }
        public Command LoadMoreCommand => new(() => Loads++);
    }

    [Fact]
    public void TheDocumentedXamlLoads()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        const string xaml = """
            <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiGrid RowDefinitions="*,Auto" RowSpacing="8">
                <sk:SkUiCarouselView x:Name="Gallery"
                                     ItemsSource="{Binding Destinations}"
                                     CurrentItem="{Binding Selected}"
                                     PeekAreaInsets="40,0"
                                     ItemSpacing="12"
                                     Loop="False"
                                     IndicatorView="{x:Reference Dots}"
                                     RemainingItemsThreshold="1"
                                     RemainingItemsThresholdReachedCommand="{Binding LoadMoreCommand}">
                  <sk:SkUiCarouselView.ItemEffect>
                    <sk:SkUiCoverFlowEffect RotationAngle="45" SideItemScale="0.75" />
                  </sk:SkUiCarouselView.ItemEffect>
                  <DataTemplate>
                    <sk:SkUiBorder StrokeShape="RoundRectangle 16" StrokeThickness="0" BackgroundColor="Teal" Padding="16">
                      <sk:SkUiLabel Text="{Binding Name}" TextColor="White" FontSize="22" VerticalOptions="End" />
                    </sk:SkUiBorder>
                  </DataTemplate>
                </sk:SkUiCarouselView>
                <sk:SkUiIndicatorView x:Name="Dots" Grid.Row="1" HorizontalOptions="Center" />
              </sk:SkUiGrid>
            </ContentView>
            """;
        var model = new Model();
        var root = new ContentView { BindingContext = model };
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var grid = (SkUiGrid)root.Content;
        var carousel = (SkUiCarouselView)grid.Children[0];
        var dots = (SkUiIndicatorView)grid.Children[1];
        using var surface = new SkUiTestSurface(grid, 300, 220);
        surface.Frame(0);

        Assert.Same(dots, carousel.IndicatorView);
        Assert.Equal(4, dots.Count);
        Assert.Equal(45, Assert.IsType<SkUiCoverFlowEffect>(carousel.ItemEffect).RotationAngle);
        Assert.Equal((220d, 232d, 4, 1), carousel.Geometry);
        Assert.Same(model.Destinations[0], model.Selected);
        Assert.Equal("Moscow", ((SkUiLabel)((SkUiBorder)carousel.GetRealizedView(0)!).Content!).Text);
        carousel.IsScrollAnimated = false;
        carousel.Position = 3;
        Assert.Same(model.Destinations[3], model.Selected);
        Assert.Equal(1, model.Loads);
        Assert.Equal(3, dots.Position);
    }
}
