using System.Collections.ObjectModel;
using System.Diagnostics;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;
using static MauiSkiaUi.Tests.RefreshEdgeTests;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.22 B9a: <see cref="SkUiRefreshView.RefreshEdge"/>. The top's cases at every edge (pulls through scrollers and of the view
/// itself, the trigger, both styles, held content, mouse pulls, nested and crossing scrollers, disabled, automatic completion),
/// changing the edge, content that grows or a viewport that shrinks while held, what covers the pulled edge, and right to left.
/// </summary>
public class RefreshEdgeTests
{
    internal const double Width = 300;
    internal const double Height = 400;

    // Per thread: two test classes use these helpers, side by side.
    [ThreadStatic] private static long _pointer;
    [ThreadStatic] private static int _frame;

    internal static double Rest => SkUiLook.Current.RefreshRestDistance;
    internal static double IndicatorSize => SkUiLook.Current.RefreshIndicatorSize;

    /// <summary>Every edge.</summary>
    public static TheoryData<SkUiRefreshEdge> Edges => [SkUiRefreshEdge.Top, SkUiRefreshEdge.Bottom, SkUiRefreshEdge.Left, SkUiRefreshEdge.Right];

    /// <summary>Every edge, left to right and right to left.</summary>
    public static TheoryData<SkUiRefreshEdge, bool> EdgesInBothDirections
    {
        get
        {
            var data = new TheoryData<SkUiRefreshEdge, bool>();
            foreach (var edge in Enum.GetValues<SkUiRefreshEdge>())
            {
                data.Add(edge, false);
                data.Add(edge, true);
            }
            return data;
        }
    }

    internal static bool IsSide(SkUiRefreshEdge edge) => edge is SkUiRefreshEdge.Left or SkUiRefreshEdge.Right;

    /// <summary>A box as long along the pulled axis as asked, filling the other.</summary>
    private static SkUiBox Box(SkUiRefreshEdge edge, double length) => IsSide(edge) ? new SkUiBox { WidthRequest = length } : new SkUiBox { HeightRequest = length };

    private static SkUiScrollView Scroller(SkUiRefreshEdge edge, double contentLength, SkUiOverscrollMode overscroll = SkUiOverscrollMode.None) => new()
    {
        Orientation = IsSide(edge) ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical,
        Content = Box(edge, contentLength),
        Overscroll = overscroll,
        VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Never
    };

    private static SkUiRefreshView Refresh(ISkUiView content, SkUiRefreshEdge edge, SkUiRefreshStyle style = SkUiRefreshStyle.Overlay) =>
        new() { Content = content, RefreshEdge = edge, RefreshStyle = style };

    private static SkUiScrollController ControllerOf(ISkUiScrollHost host) => host.Scroller;

    /// <summary>What <paramref name="scroller"/> shows past <paramref name="edge"/>.</summary>
    internal static double Gap(SkUiRefreshEdge edge, ISkUiScrollHost scroller) => new SkUiPullEdge(edge).GapOf(scroller.Scroller);

    /// <summary>Scrolls <paramref name="scroller"/> to <paramref name="edge"/>, or <paramref name="distance"/> away from it.</summary>
    private static void ScrollTo(SkUiScrollView scroller, SkUiRefreshEdge edge, double distance = 0)
    {
        var controller = ControllerOf(scroller);
        switch (edge)
        {
            case SkUiRefreshEdge.Top: scroller.ScrollTo(0, distance); break;
            case SkUiRefreshEdge.Bottom: scroller.ScrollTo(0, controller.MaxY - distance); break;
            case SkUiRefreshEdge.Left: scroller.ScrollTo(distance, 0); break;
            case SkUiRefreshEdge.Right: scroller.ScrollTo(controller.MaxX - distance, 0); break;
        }
    }

    /// <summary>
    /// A slow drag (no fling) inwards from <paramref name="edge"/> by <paramref name="distance"/> DIPs (negative: outwards),
    /// starting <paramref name="start"/> from it, in the middle of the other axis or at <paramref name="across"/>.
    /// </summary>
    internal static void Pull(SkUiView root, SkUiRefreshEdge edge, double distance, double start = 10, double? across = null, bool release = true,
        SkUiPointerDevice device = SkUiPointerDevice.Touch)
    {
        Point At(double inwards) => edge switch
        {
            SkUiRefreshEdge.Top => new Point(across ?? Width / 2, inwards),
            SkUiRefreshEdge.Bottom => new Point(across ?? Width / 2, Height - inwards),
            SkUiRefreshEdge.Left => new Point(inwards, across ?? Height / 2),
            _ => new Point(Width - inwards, across ?? Height / 2)
        };
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, At(start), TimeSpan.Zero, Device: device));
        for (var step = 1; step <= 6; step++)
            root.Touch(new(id, SkUiTouchAction.Moved, At(start + distance * step / 6), TimeSpan.FromMilliseconds(step * 100), Device: device));
        if (release)
            Release(root);
    }

    internal static void Release(SkUiView root) =>
        root.Touch(new(_pointer, SkUiTouchAction.Released, new Point(Width / 2, Height / 2), TimeSpan.FromMilliseconds(1000)));

    /// <summary>Runs render-thread and UI-clock animations to their end.</summary>
    internal static void Settle(SkUiTestSurface surface, int frames = 90)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            var time = TimeSpan.FromMilliseconds(++_frame * 16);
            surface.Root.AnimationClock.Tick(time);
            surface.Frame(time);
        }
    }

    internal static Rect Shown(ISkUiRenderable node) => SkUiDiagnostics.GetRootBounds(node)!.Value;

    /// <summary>The far (inner) and near side of <paramref name="bounds"/>, from <paramref name="edge"/> of a Width × Height view.</summary>
    internal static (double Near, double Far) From(SkUiRefreshEdge edge, Rect bounds) => edge switch
    {
        SkUiRefreshEdge.Top => (bounds.Top, bounds.Bottom),
        SkUiRefreshEdge.Bottom => (Height - bounds.Bottom, Height - bounds.Top),
        SkUiRefreshEdge.Left => (bounds.Left, bounds.Right),
        _ => (Width - bounds.Right, Width - bounds.Left)
    };

    internal static void AssertCenteredAcross(SkUiRefreshEdge edge, Rect bounds) =>
        Assert.Equal((IsSide(edge) ? Height : Width) / 2, IsSide(edge) ? bounds.Center.Y : bounds.Center.X, 1);

    #region API

    [Fact]
    public void TheTopIsTheDefaultAndUndefinedEdgesAreRefused()
    {
        var refresh = new SkUiRefreshView();
        Assert.Equal(SkUiRefreshEdge.Top, refresh.RefreshEdge);
        Assert.Equal(SkUiRefreshEdge.Left, refresh.SetRefreshEdge(SkUiRefreshEdge.Left).RefreshEdge);
        Assert.Throws<ArgumentOutOfRangeException>(() => refresh.SetRefreshEdge((SkUiRefreshEdge)9));
        refresh.RefreshEdge = (SkUiRefreshEdge)9; // ignored with a warning, as MAUI does
        Assert.Equal(SkUiRefreshEdge.Left, refresh.RefreshEdge);
    }

    #endregion

    #region Pulling through scrollers

    [Theory]
    [MemberData(nameof(EdgesInBothDirections))]
    public void PullingShortContentPastTheTriggerRefreshes(SkUiRefreshEdge edge, bool rightToLeft)
    {
        var scroller = Scroller(edge, 100);
        var refresh = Refresh(scroller, edge);
        if (rightToLeft)
            refresh.FlowDirection = FlowDirection.RightToLeft;
        var refreshes = 0;
        refresh.Refreshing += (_, _) => refreshes++;
        using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();

        // Short of the trigger: the badge comes in from the edge, partly shown, and goes back.
        Pull(refresh, edge, 60, release: false);
        Assert.Same(scroller, refresh.PulledScroller);
        Assert.InRange(refresh.RefreshIndicator.ShownOpacity, 0.05, 0.99);
        var pulled = Shown(refresh.RefreshIndicator);
        AssertCenteredAcross(edge, pulled);
        var (near, far) = From(edge, pulled);
        Assert.True(near < 0);
        Assert.Equal(Gap(edge, scroller) - IndicatorSize / 2, (near + far) / 2, 1); // the look scales the badge about its center
        Release(refresh);
        Assert.False(refresh.IsRefreshing);

        Pull(refresh, edge, 280);
        Assert.True(refresh.IsRefreshing);
        Assert.Equal(1, refreshes);
        Settle(surface);
        var resting = Shown(refresh.RefreshIndicator);
        AssertCenteredAcross(edge, resting);
        Assert.Equal(Rest, From(edge, resting).Far, 1);
        Assert.Equal(1, refresh.RefreshIndicator.ShownOpacity);

        refresh.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, refresh.RefreshIndicator.ShownOpacity);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void OnlyTheChosenEdgePulls(SkUiRefreshEdge edge)
    {
        foreach (var other in Enum.GetValues<SkUiRefreshEdge>())
        {
            if (other == edge)
                continue;
            // Through a scroller that bounces at every edge, and by the view itself.
            var scroller = Scroller(other, 1000, SkUiOverscrollMode.Bounce);
            var through = Refresh(scroller, edge);
            SkUiTestHelpers.Arrange(through, Width, Height);
            ScrollTo(scroller, other);
            Pull(through, other, 280);
            Assert.False(through.IsRefreshing);
            Assert.Equal(0, through.RefreshIndicator.ShownOpacity);

            var own = Refresh(new SkUiBox(), edge);
            SkUiTestHelpers.Arrange(own, Width, Height);
            Pull(own, other, 280);
            Assert.False(own.IsRefreshing);
        }
    }

    [Theory]
    [MemberData(nameof(EdgesInBothDirections))]
    public void ADragThatScrollsToTheEdgePullsOnInTheSameDragAndOneAwayFromItOnlyScrolls(SkUiRefreshEdge edge, bool rightToLeft)
    {
        var scroller = Scroller(edge, 1000);
        var refresh = Refresh(scroller, edge);
        if (rightToLeft)
            refresh.FlowDirection = FlowDirection.RightToLeft;
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        ScrollTo(scroller, edge, 400);
        Pull(refresh, edge, 280);
        Assert.False(refresh.IsRefreshing);
        Assert.Equal(0, Gap(edge, scroller));

        ScrollTo(scroller, edge, 80);
        Pull(refresh, edge, 285, release: false);
        Assert.True(ControllerOf(scroller).IsAtEdge(new SkUiPullEdge(edge)));
        Assert.True(Gap(edge, scroller) >= SkUiLook.Current.RefreshTriggerDistance);
        Release(refresh);
        Assert.True(refresh.IsRefreshing);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void TheOutermostScrollerIsPulledAndOnesAcrossKeepTheirDrags(SkUiRefreshEdge edge)
    {
        // A strip scrolling the other way and a nested scroller of the same axis, inside the outer one.
        var side = IsSide(edge);
        var across = Scroller(side ? SkUiRefreshEdge.Top : SkUiRefreshEdge.Left, 1000);
        var inner = Scroller(edge, 800);
        SkUiLayout content = side ? new SkUiHorizontalStackLayout() : new SkUiVerticalStackLayout();
        if (side)
            (across.WidthRequest, inner.WidthRequest) = (100, 200);
        else
            (across.HeightRequest, inner.HeightRequest) = (100, 200);
        content.Children.Add(across);
        content.Children.Add(inner);
        var outer = Scroller(edge, 0);
        outer.Content = content;
        var refresh = Refresh(outer, edge);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        // The strip lies at the near end of the content: within its 100 DIPs, a drag along it.
        var id = ++_pointer;
        var from = side ? new Point(50, 350) : new Point(280, 50);
        var to = side ? new Point(55, 50) : new Point(20, 55);
        refresh.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.Zero));
        for (var step = 1; step <= 6; step++)
            refresh.Touch(new(id, SkUiTouchAction.Moved, new Point(from.X + (to.X - from.X) * step / 6, from.Y + (to.Y - from.Y) * step / 6), TimeSpan.FromMilliseconds(step * 100)));
        refresh.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(900)));
        Assert.Equal(side ? 300 : 260, side ? across.ScrollY : across.ScrollX);
        Assert.False(refresh.IsRefreshing);

        // A drag in the nested scroller, at its edge, pulls through the outer one.
        ScrollTo(inner, edge);
        Pull(refresh, edge, 180, start: 110);
        Assert.Same(outer, refresh.PulledScroller);
        Assert.Equal(SkUiPullInput.None, ControllerOf(inner).PullsForRefreshView);
        Assert.Equal(SkUiPullInput.Touch, ControllerOf(outer).PullsForRefreshView);
        Assert.True(refresh.IsRefreshing);
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Left)]
    [InlineData(SkUiRefreshEdge.Right)]
    public void ASidePullInsideAVerticalPageLeavesThePageScrolling(SkUiRefreshEdge edge)
    {
        var strip = Scroller(edge, 1000);
        var refresh = Refresh(strip, edge);
        refresh.HeightRequest = 300;
        var column = new SkUiVerticalStackLayout();
        column.Children.Add(refresh);
        column.Children.Add(new SkUiBox { HeightRequest = 1000 });
        var page = Scroller(SkUiRefreshEdge.Top, 0);
        page.Content = column;
        SkUiTestHelpers.Arrange(page, Width, Height);
        ScrollTo(strip, edge);

        Pull(page, SkUiRefreshEdge.Bottom, 200, start: 150); // up, over the strip
        Assert.Equal(200, page.ScrollY);
        Assert.False(refresh.IsRefreshing);
        page.ScrollTo(0, 0);
        Pull(page, edge, 280, across: 100);
        Assert.True(refresh.IsRefreshing);
        Assert.Equal(0, page.ScrollY);
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Top)]
    [InlineData(SkUiRefreshEdge.Bottom)]
    public void AVerticalPullInsideAHorizontalPagerLeavesThePagerScrolling(SkUiRefreshEdge edge)
    {
        var own = Refresh(new SkUiBox { WidthRequest = 300 }, edge); // pulled by the view itself
        var row = new SkUiHorizontalStackLayout();
        row.Children.Add(own);
        row.Children.Add(new SkUiBox { WidthRequest = 1000 });
        var pager = Scroller(SkUiRefreshEdge.Left, 0);
        pager.Content = row;
        SkUiTestHelpers.Arrange(pager, Width, Height);

        Pull(pager, SkUiRefreshEdge.Right, 200); // leftwards, over the refresh view
        Assert.Equal(200, pager.ScrollX);
        Assert.False(own.IsRefreshing);
        pager.ScrollTo(0, 0);
        Pull(pager, edge, 280);
        Assert.True(own.IsRefreshing);
        Assert.Equal(0, pager.ScrollX);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void CoreScrollersArePulledToo(SkUiRefreshEdge edge)
    {
        var core = new SkUiCoreScrollView();
        core.SetContent(new SkUiCoreBox().SetWidth(100).SetHeight(100));
        core.SetOverscroll(SkUiOverscrollMode.None);
        core.SetOrientation(IsSide(edge) ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical);
        var refresh = Refresh(new SkUiCoreHost().SetContent(core), edge);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        Pull(refresh, edge, 280);
        Assert.Same(core, refresh.PulledScroller);
        Assert.True(refresh.IsRefreshing);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void MouseDragsPullOnlyWhenEnabledAndADisabledPullNever(SkUiRefreshEdge edge)
    {
        var refresh = Refresh(Scroller(edge, 100), edge);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Pull(refresh, edge, 280, device: SkUiPointerDevice.Mouse);
        Assert.False(refresh.IsRefreshing);

        refresh.IsMousePullEnabled = true;
        refresh.IsRefreshEnabled = false;
        Pull(refresh, edge, 280, device: SkUiPointerDevice.Mouse);
        Assert.False(refresh.IsRefreshing);
        refresh.IsRefreshEnabled = true;
        Pull(refresh, edge, 280, device: SkUiPointerDevice.Mouse);
        Assert.True(refresh.IsRefreshing);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void AutomaticCompletionEndsTheRefresh(SkUiRefreshEdge edge)
    {
        SkUiRefreshDeferral? deferral = null;
        var refresh = Refresh(Scroller(edge, 100, SkUiOverscrollMode.Bounce), edge, SkUiRefreshStyle.Inline);
        refresh.RefreshCompletion = SkUiRefreshCompletion.Automatic;
        refresh.Refreshing += (_, e) => deferral = e.GetDeferral();
        using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();
        Pull(refresh, edge, 280);
        Settle(surface);
        Assert.True(refresh.IsRefreshing);
        Assert.Equal(Rest, Gap(edge, (SkUiScrollView)refresh.Content!), 1);
        deferral!.Complete();
        Assert.False(refresh.IsRefreshing);
        Settle(surface);
        Assert.Equal(0, Gap(edge, (SkUiScrollView)refresh.Content!));
    }

    #endregion

    #region Inline

    [Theory]
    [MemberData(nameof(EdgesInBothDirections))]
    public void InlineHoldsAPulledScrollersContentPastTheEdge(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var length in new[] { 100d, 1000d }) // fits, overflows
        {
            var scroller = Scroller(edge, length, SkUiOverscrollMode.Bounce);
            var refresh = Refresh(scroller, edge, SkUiRefreshStyle.Inline);
            if (rightToLeft)
                refresh.FlowDirection = FlowDirection.RightToLeft;
            using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
            surface.Frame();
            ScrollTo(scroller, edge);
            surface.Frame();
            var before = From(edge, Shown((ISkUiRenderable)scroller.Content!)).Near;

            Pull(refresh, edge, 280);
            Assert.True(refresh.IsRefreshing);
            Settle(surface);
            Assert.Equal(Rest, Gap(edge, scroller), 1);
            Assert.Equal(before + Rest, From(edge, Shown((ISkUiRenderable)scroller.Content!)).Near, 1);
            // Centered in the room it holds, fully shown.
            var indicator = Shown(refresh.RefreshIndicator);
            AssertCenteredAcross(edge, indicator);
            Assert.Equal((Rest - IndicatorSize) / 2, From(edge, indicator).Near, 1);
            Assert.Equal(1, refresh.RefreshIndicator.ShownOpacity);

            refresh.IsRefreshing = false;
            Settle(surface);
            Assert.Equal(0, Gap(edge, scroller));
            Assert.Equal(before, From(edge, Shown((ISkUiRenderable)scroller.Content!)).Near, 1);
            Assert.Equal(0, refresh.RefreshIndicator.ShownOpacity);
        }
    }

    [Theory]
    [MemberData(nameof(EdgesInBothDirections))]
    public void TheViewItselfIsPulledWhenItsContentDoesNotScroll(SkUiRefreshEdge edge, bool rightToLeft)
    {
        var box = new SkUiBox();
        var refresh = Refresh(box, edge, SkUiRefreshStyle.Inline);
        if (rightToLeft)
            refresh.FlowDirection = FlowDirection.RightToLeft;
        using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();

        Pull(refresh, edge, 80, release: false);
        Assert.Null(refresh.PulledScroller);
        Assert.True(From(edge, Shown(box)).Near > 0); // follows the pull
        AssertCenteredAcross(edge, Shown(box));
        Release(refresh);
        Settle(surface);
        Assert.False(refresh.IsRefreshing);
        Assert.Equal(0, From(edge, Shown(box)).Near, 1);

        Pull(refresh, edge, 280);
        Assert.True(refresh.IsRefreshing);
        Settle(surface);
        Assert.Equal(Rest, From(edge, Shown(box)).Near, 1);
        Assert.Equal((Rest - IndicatorSize) / 2, From(edge, Shown(refresh.RefreshIndicator)).Near, 1);
        refresh.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, From(edge, Shown(box)).Near, 1);
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void TheViewIsPulledBesideAScrollerOnlyWhileThatIsAtTheEdge(SkUiRefreshEdge edge)
    {
        // A fixed part across the scroller: a drag on it pulls the view.
        var side = IsSide(edge);
        var scroller = Scroller(edge, 1000);
        var grid = new SkUiGrid();
        if (side)
            grid.RowDefinitions = [new RowDefinition(new GridLength(50)), new RowDefinition(GridLength.Star)];
        else
            grid.ColumnDefinitions = [new ColumnDefinition(new GridLength(50)), new ColumnDefinition(GridLength.Star)];
        Grid.SetRow(scroller, side ? 1 : 0);
        Grid.SetColumn(scroller, side ? 0 : 1);
        grid.Children.Add(new SkUiBox());
        grid.Children.Add(scroller);
        var refresh = Refresh(grid, edge);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        ScrollTo(scroller, edge, 200);
        Pull(refresh, edge, 280, across: 20);
        Assert.False(refresh.IsRefreshing);
        ScrollTo(scroller, edge);
        Pull(refresh, edge, 280, across: 20);
        Assert.True(refresh.IsRefreshing);
        Assert.Null(refresh.PulledScroller);
    }

    #endregion

    #region Changing the edge

    [Fact]
    public void ChangingTheEdgeWhileRefreshingMovesTheHeldContentAndTheIndicator()
    {
        var scroller = Scroller(SkUiRefreshEdge.Top, 100, SkUiOverscrollMode.Bounce);
        var refresh = Refresh(scroller, SkUiRefreshEdge.Top, SkUiRefreshStyle.Inline);
        using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();
        Pull(refresh, SkUiRefreshEdge.Top, 280);
        Settle(surface);
        Assert.Equal(-Rest, ControllerOf(scroller).OverscrollY, 1);

        refresh.RefreshEdge = SkUiRefreshEdge.Bottom;
        Settle(surface);
        Assert.Equal(Rest, ControllerOf(scroller).OverscrollY, 1);
        Assert.Equal((Rest - IndicatorSize) / 2, From(SkUiRefreshEdge.Bottom, Shown(refresh.RefreshIndicator)).Near, 1);

        // The other axis: the scroller does not scroll along it, so the view holds its content itself.
        refresh.RefreshEdge = SkUiRefreshEdge.Right;
        Settle(surface);
        Assert.Equal(0, ControllerOf(scroller).OverscrollY);
        Assert.Equal(SkUiPullInput.None, ControllerOf(scroller).PullsForRefreshView);
        Assert.Equal(Rest, From(SkUiRefreshEdge.Right, Shown(scroller)).Near, 1);
        Assert.Equal(0, From(SkUiRefreshEdge.Top, Shown(scroller)).Near, 1);
        Assert.Equal((Rest - IndicatorSize) / 2, From(SkUiRefreshEdge.Right, Shown(refresh.RefreshIndicator)).Near, 1);
        Assert.True(refresh.IsRefreshing);

        refresh.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, From(SkUiRefreshEdge.Right, Shown(scroller)).Near, 1);
    }

    [Fact]
    public void ChangingTheEdgeEndsAPullInProgress()
    {
        var refresh = Refresh(new SkUiBox(), SkUiRefreshEdge.Top, SkUiRefreshStyle.Inline);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Pull(refresh, SkUiRefreshEdge.Top, 280, release: false);
        refresh.RefreshEdge = SkUiRefreshEdge.Bottom;
        Assert.Equal(0, ((View)((SkUiBox)refresh.Content!).Parent).TranslationY);
        Assert.Equal(0, refresh.RefreshIndicator.ShownOpacity);
        Release(refresh);
        Assert.False(refresh.IsRefreshing);

        // Through a scroller: the old edge starts no refresh any more, the new one does.
        var scroller = Scroller(SkUiRefreshEdge.Top, 100);
        var through = Refresh(scroller, SkUiRefreshEdge.Top);
        SkUiTestHelpers.Arrange(through, Width, Height);
        Pull(through, SkUiRefreshEdge.Top, 280, release: false);
        through.RefreshEdge = SkUiRefreshEdge.Bottom;
        Release(through);
        Assert.False(through.IsRefreshing);
        scroller.ScrollTo(0, 0);
        Pull(through, SkUiRefreshEdge.Bottom, 280);
        Assert.True(through.IsRefreshing);
    }

    #endregion

    #region Content that grows, viewports that shrink

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ContentThatGrowsWhileHeldAtItsEndDoesNotMove(SkUiRefreshEdge edge, bool rightToLeft)
    {
        // The refresh ends with the growth, or after it has been laid out.
        foreach (var endsAtOnce in new[] { true, false })
        {
            var (surface, refresh, scroller, box) = Held(edge, 1000, rightToLeft);
            using var _ = surface;
            var shown = From(edge, Shown(box)).Far;

            Lengthen(edge, box, 1500);
            if (endsAtOnce)
                refresh.IsRefreshing = false;
            SkUiTestHelpers.Arrange(refresh, Width, Height);
            // The old content's end went inwards by the growth: what was on screen is where it was.
            Assert.Equal(shown, From(edge, Shown(box)).Far, 1);
            Settle(surface);
            Assert.Equal(shown, From(edge, Shown(box)).Far, 1);
            refresh.IsRefreshing = false;
            Settle(surface);
            Assert.Equal(shown, From(edge, Shown(box)).Far, 1);
            Assert.Equal(0, Gap(edge, scroller));
        }
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ContentThatGrowsByLessThanTheGapStaysHeld(SkUiRefreshEdge edge, bool rightToLeft)
    {
        var (surface, refresh, scroller, box) = Held(edge, 1000, rightToLeft);
        using var _ = surface;
        var shown = From(edge, Shown(box)).Far;
        Lengthen(edge, box, 1000 + Rest / 2);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Assert.Equal(shown, From(edge, Shown(box)).Far, 1); // no jump
        Assert.True(ControllerOf(scroller).IsAtEdge(new SkUiPullEdge(edge)));
        Settle(surface);
        Assert.Equal(Rest, Gap(edge, scroller), 1); // and room for the indicator again
        refresh.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, Gap(edge, scroller));
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ContentThatShrinksAtAnyMomentOfTheSpringBackComesToRest(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var refreshing in new[] { true, false }) // on its way to the rest, or back to the edge
        foreach (var frames in new[] { 0, 1, 3, 8, 60 })
        {
            var (surface, refresh, scroller, box) = Held(edge, 1000, rightToLeft);
            using var _ = surface;
            if (refreshing)
                Pull(refresh, edge, 100);
            else
                refresh.IsRefreshing = false;
            Settle(surface, frames);
            Lengthen(edge, box, 900);
            SkUiTestHelpers.Arrange(refresh, Width, Height);
            Settle(surface);
            Assert.Equal(refreshing ? Rest : 0, Gap(edge, scroller), 1);
            Assert.False(ControllerOf(scroller).IsMoving);
            Assert.Equal(refreshing ? Rest : 0, From(edge, Shown(box)).Near, 1);
        }
    }

    [Theory]
    [InlineData(1500)] // more than the gap: the offset takes all of it over
    [InlineData(1010)] // less: the rest springs back
    public void ContentThatGrowsDuringASpringBackAheadOfItsReportsStaysWhereItShows(double length)
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var _ = surface;
        var moving = new List<bool>();
        ControllerOf(scroller).MovingChanged += moving.Add;
        refresh.IsRefreshing = false;
        Settle(surface, 3);
        var node = ((ISkUiRenderable)scroller).RenderState.Node;
        var heard = node.Props.ChildrenOffsetY;
        // The render thread draws on, and the UI thread has not heard of it when the content grows.
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_frame * 16 + 60));
        var shown = node.Props.ChildrenOffsetY;
        Assert.True(heard - shown > 2);

        Lengthen(SkUiRefreshEdge.Bottom, box, length);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        var controller = ControllerOf(scroller);
        Assert.Equal(shown, controller.Y + controller.OverscrollY, 2);
        Assert.True(controller.OverscrollY >= 0);
        Assert.Equal(controller.OverscrollY > 0, controller.IsMoving); // at rest at once when nothing is left to spring back
        Settle(surface);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Bottom, scroller));
        Assert.Equal(controller.Y, node.Props.ChildrenOffsetY, 2);
        Assert.Equal([true, false], moving);
    }

    [Theory]
    [InlineData(false, "stop")] // the scroller stops the spring-back where it shows
    [InlineData(true, "stop")]
    [InlineData(false, "offset")] // the offset takes the growth over
    [InlineData(true, "offset")]
    [InlineData(false, "overscroll")] // and the overscroll gives it up
    [InlineData(true, "overscroll")]
    public void AScrollAHandlerStartsAsContentGrowsDuringASpringBackWins(bool animated, string change)
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var disposed = surface;
        refresh.IsRefreshing = false;
        Settle(surface, 3);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_frame * 16 + 60));
        var controller = ControllerOf(scroller);
        var overscrolls = 0;
        var handled = false;
        controller.Scrolled += () =>
        {
            if (++overscrolls == (change == "stop" ? 1 : 2) && change != "offset")
                Scroll();
        };
        scroller.Scrolled += (_, _) =>
        {
            if (change == "offset")
                Scroll();
        };

        Lengthen(SkUiRefreshEdge.Bottom, box, 1500);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        Assert.True(handled);
        Assert.Equal(0, controller.OverscrollY);
        Settle(surface);
        Assert.Equal(300, controller.Y, 2);
        Assert.Equal(0, controller.OverscrollY);
        Assert.Equal(300, ((ISkUiRenderable)scroller).RenderState.Node.Props.ChildrenOffsetY, 2);
        return;

        void Scroll()
        {
            if (handled)
                return;
            handled = true;
            _ = controller.ScrollToAsync(0, 300, animated);
        }
    }

    /// <summary>A chat that stays at its newest message: the scroll to it ends the hold, as one outside the growth does.</summary>
    [Theory]
    [InlineData(1500, false)]
    [InlineData(1500, true)]
    [InlineData(1030, false)]
    [InlineData(1030, true)] // there already: it ends at once
    public void AScrollToTheEndThatAHandlerStartsAsHeldContentGrowsWins(double length, bool animated)
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var disposed = surface;
        var controller = ControllerOf(scroller);
        var handled = false;
        scroller.Scrolled += (_, _) =>
        {
            if (handled)
                return;
            handled = true;
            _ = controller.ScrollToAsync(0, controller.MaxY, animated);
        };

        Lengthen(SkUiRefreshEdge.Bottom, box, length);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        Assert.True(handled);
        Assert.True(refresh.IsRefreshing);
        Settle(surface);
        Assert.Equal(length - Height, controller.Y, 1);
        Assert.Equal(0, controller.OverscrollY);
        Assert.False(controller.IsMoving);
    }

    [Fact]
    public void ContentThatGrowsAsAHandlerEndsTheRefreshMovesOnce()
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var _ = surface;
        scroller.Scrolled += (_, _) => refresh.IsRefreshing = false;
        var moving = new List<bool>();
        ControllerOf(scroller).MovingChanged += moving.Add;

        Lengthen(SkUiRefreshEdge.Bottom, box, 1030);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Settle(surface);

        Assert.Equal([true, false], moving);
    }

    [Theory]
    [InlineData(1500, false)] // more than the gap: the offset takes all of it over
    [InlineData(1030, false)] // less: the rest springs back
    [InlineData(1500, true)]
    [InlineData(1030, true)]
    public void ARefreshThatAHandlerEndsAsTheContentGrowsMovesNothing(double length, bool springsBack)
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var _ = surface;
        var node = ((ISkUiRenderable)scroller).RenderState.Node;
        if (springsBack)
        {
            // Pulled further, on its way back to the rest, with a frame that the UI has not heard of.
            Pull(refresh, SkUiRefreshEdge.Bottom, 100);
            Settle(surface, 3);
            using var canvas = new SKCanvas(surface.Bitmap);
            surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_frame * 16 + 60));
        }
        var shown = node.Props.ChildrenOffsetY;
        var controller = ControllerOf(scroller);
        controller.Scrolled += () => refresh.IsRefreshing = false;
        scroller.Scrolled += (_, _) => refresh.IsRefreshing = false;

        Lengthen(SkUiRefreshEdge.Bottom, box, length);
        SkUiTestHelpers.Arrange(refresh, Width, Height);

        Assert.False(refresh.IsRefreshing);
        Assert.Equal(shown, controller.Y + controller.OverscrollY, 1);
        Settle(surface);
        Assert.Equal(0, controller.OverscrollY);
        Assert.Equal(Math.Min(shown, controller.MaxY), controller.Y, 1);
        Assert.Equal(controller.Y, node.Props.ChildrenOffsetY, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScrollAHandlerStartsAsARefreshEndsDuringASpringBackWins(bool animated)
    {
        var (surface, refresh, scroller, _) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var disposed = surface;
        Pull(refresh, SkUiRefreshEdge.Bottom, 100);
        Settle(surface, 3);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_frame * 16 + 60));
        var controller = ControllerOf(scroller);
        Assert.True(controller.IsMotionRunning);
        var handled = false;
        controller.Scrolled += () =>
        {
            if (handled)
                return;
            handled = true;
            _ = controller.ScrollToAsync(0, 300, animated);
        };

        refresh.IsRefreshing = false;

        Assert.True(handled);
        Settle(surface);
        Assert.Equal(300, controller.Y, 2);
        Assert.Equal(300, ((ISkUiRenderable)scroller).RenderState.Node.Props.ChildrenOffsetY, 2);
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Top, false)]
    [InlineData(SkUiRefreshEdge.Top, true)]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Bottom, true)]
    public void ARefreshThatStartsAsAScrollLeavesTheEdgeAheadOfItsReportsHoldsNoGapInTheContent(SkUiRefreshEdge edge, bool animated)
    {
        var (surface, refresh, scroller, _) = Held(edge, 3000);
        using var _1 = surface;
        refresh.IsRefreshing = false;
        Settle(surface);
        var controller = ControllerOf(scroller);
        var start = controller.Y;
        var away = edge == SkUiRefreshEdge.Top ? 1 : -1;
        if (animated)
            _ = controller.ScrollToAsync(0, start + 1000 * away, animated: true);
        else
            Assert.True(controller.StartFling(new Point(0, 2000 * away)));
        Settle(surface, 1);
        Assert.Equal(start, controller.Y, 1);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_frame * 16 + 48));

        refresh.IsRefreshing = true;
        Settle(surface);

        // The scroll went on, and nothing shows past an edge it left.
        Assert.True(Math.Abs(controller.Y - start) > 500);
        Assert.Equal(0, controller.OverscrollY);
        Assert.Equal(controller.Y, ((ISkUiRenderable)scroller).RenderState.Node.Props.ChildrenOffsetY, 2);
    }

    [Fact]
    public void ABarThatGrowsAtTheStartRightToLeftMovesNothingHeldAtTheEnd()
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Left, 1000, rightToLeft: true);
        using var _ = surface;
        scroller.ViewportInsets = new Thickness(0, 0, 40, 0);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Assert.Equal(Rest, Shown(box).Left, 1);
        Assert.Equal(Rest, Gap(SkUiRefreshEdge.Left, scroller), 1);
    }

    [Fact]
    public void LayoutsDuringASpringBackThatMoveNothingDoNotHoldItUp()
    {
        // A length whose float is above its double: the end the render thread reports is past the one the layout clamps to.
        var length = 1000.1;
        while ((float)(length - Height) <= length - Height)
            length += 0.1;
        var (surface, refresh, scroller, _) = Held(SkUiRefreshEdge.Bottom, length);
        using var __ = surface;
        refresh.IsRefreshing = false;
        for (var frame = 0; frame < 60; frame++)
        {
            Settle(surface, 1);
            scroller.InvalidateMeasure();
            SkUiTestHelpers.Arrange(refresh, Width, Height);
        }
        Assert.Equal(0, Gap(SkUiRefreshEdge.Bottom, scroller));
    }

    [Theory]
    [MemberData(nameof(Edges))]
    public void AScrollerThatChangesItsOrientationAndBackIsHeldAgain(SkUiRefreshEdge edge)
    {
        var (surface, refresh, scroller, _) = Held(edge, 100);
        using var _1 = surface;
        var along = scroller.Orientation;
        foreach (var other in new[] { IsSide(edge) ? ScrollOrientation.Vertical : ScrollOrientation.Horizontal, ScrollOrientation.Both })
        {
            scroller.Orientation = other;
            SkUiTestHelpers.Arrange(refresh, Width, Height);
            Settle(surface);
            Assert.Equal(other == ScrollOrientation.Both ? Rest : 0, Gap(edge, scroller), 1);
            scroller.Orientation = along;
            SkUiTestHelpers.Arrange(refresh, Width, Height);
            Settle(surface);
            Assert.Equal(Rest, Gap(edge, scroller), 1);
        }
        refresh.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, Gap(edge, scroller));
    }

    [Fact]
    public async Task AScrollStartedWithAChangeOfOrientationWinsOverTheHold()
    {
        var (surface, refresh, scroller, _) = Held(SkUiRefreshEdge.Top, 1000);
        using var _1 = surface;
        scroller.Orientation = ScrollOrientation.Both;
        var scroll = scroller.ScrollToAsync(0, 300, true);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Settle(surface);
        Assert.True(scroll.IsCompletedSuccessfully);
        await scroll;
        Assert.Equal(300, scroller.ScrollY, 1);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Top, scroller), 1);
    }

    [Fact]
    public void ContentThatShrinksDuringAPlainBounceAtItsEndComesToRestToo()
    {
        var scroller = Scroller(SkUiRefreshEdge.Bottom, 1000, SkUiOverscrollMode.Bounce);
        var box = (SkUiBox)scroller.Content!;
        box.VerticalOptions = LayoutOptions.Start;
        using var surface = new SkUiTestSurface(scroller, (int)Width, (int)Height);
        surface.Frame();
        ScrollTo(scroller, SkUiRefreshEdge.Bottom);
        Pull(scroller, SkUiRefreshEdge.Bottom, 280);
        Settle(surface, 4);
        box.HeightRequest = 900;
        SkUiTestHelpers.Arrange(scroller, Width, Height);
        Settle(surface);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Bottom, scroller));
        Assert.Equal(Height, Shown(box).Bottom, 1);
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void CoreContentThatGrowsWhileHeldAtItsEndDoesNotMove(SkUiRefreshEdge edge, bool rightToLeft)
    {
        var box = new SkUiCoreBox().SetWidth(1000).SetHeight(100);
        var core = new SkUiCoreScrollView();
        core.SetContent(box);
        core.SetOverscroll(SkUiOverscrollMode.Bounce);
        core.SetOrientation(ScrollOrientation.Horizontal);
        var refresh = Refresh(new SkUiCoreHost().SetContent(core), edge, SkUiRefreshStyle.Inline);
        refresh.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();
        var controller = ControllerOf(core);
        core.ScrollTo(edge == SkUiRefreshEdge.Right ? controller.MaxX : 0, 0);
        Pull(refresh, edge, 280);
        Settle(surface);
        Assert.Equal(Rest, Gap(edge, core), 1);
        var shown = From(edge, Shown(box)).Far;
        box.SetWidth(1500);
        refresh.IsRefreshing = false;
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Settle(surface);
        Assert.Equal(shown, From(edge, Shown(box)).Far, 1);
        Assert.Equal(0, Gap(edge, core));
    }

    [Fact]
    public void ContentThatGrowsFromFittingToOverflowingWhileHeldStaysInPlace()
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 100);
        using var _ = surface;
        var top = Shown(box).Top;
        Lengthen(SkUiRefreshEdge.Bottom, box, 1000);
        refresh.IsRefreshing = false;
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Settle(surface);
        Assert.Equal(top, Shown(box).Top, 1);
        Assert.Equal(Rest, scroller.ScrollY, 1);
    }

    [Fact]
    public void ContentThatGrowsUnderADraggingFingerKeepsFollowingIt()
    {
        var scroller = Scroller(SkUiRefreshEdge.Bottom, 1000, SkUiOverscrollMode.Bounce);
        var box = (SkUiBox)scroller.Content!;
        var refresh = Refresh(scroller, SkUiRefreshEdge.Bottom, SkUiRefreshStyle.Inline);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        ScrollTo(scroller, SkUiRefreshEdge.Bottom);
        Pull(refresh, SkUiRefreshEdge.Bottom, 280, release: false);
        var top = Shown(box).Top;
        box.HeightRequest = 1500;
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Assert.Equal(top, Shown(box).Top, 1);
        // No longer past the end: the release refreshes nothing, and nothing springs back.
        Release(refresh);
        Assert.False(refresh.IsRefreshing);
        Assert.Equal(top, Shown(box).Top, 1);
    }

    [Fact]
    public void AGrowthWithTheContentNotMovedByThePullLeavesTheOffset()
    {
        // Overscroll off: the pull is tracked only, so there is no gap to fill.
        var scroller = Scroller(SkUiRefreshEdge.Bottom, 1000);
        var refresh = Refresh(scroller, SkUiRefreshEdge.Bottom);
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        ScrollTo(scroller, SkUiRefreshEdge.Bottom);
        Pull(refresh, SkUiRefreshEdge.Bottom, 280, release: false);
        ((SkUiBox)scroller.Content!).HeightRequest = 1500;
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Assert.Equal(600, scroller.ScrollY);
        Release(refresh);
        Assert.True(refresh.IsRefreshing);
        Assert.Equal(600, scroller.ScrollY);
    }

    [Fact]
    public void AViewResizedWhileHeldAtTheBottomShowsTheRestAgainAtTheEnd()
    {
        var (surface, refresh, scroller, box) = Held(SkUiRefreshEdge.Bottom, 1000);
        using var _ = surface;
        var top = Shown(box).Top;
        // Smaller: what shows keeps its place at the top, the end goes out of view.
        SkUiTestHelpers.Arrange(refresh, Width, Height - 100);
        Settle(surface);
        Assert.Equal(top, Shown(box).Top, 1);
        // Back at the end by a drag: it is held again.
        scroller.ScrollTo(0, ControllerOf(scroller).MaxY - 50);
        Pull(refresh, SkUiRefreshEdge.Bottom, 60, start: 200);
        Settle(surface);
        Assert.Equal(Rest, ControllerOf(scroller).OverscrollY, 1);
        // Larger: still at the end, still held.
        SkUiTestHelpers.Arrange(refresh, Width, Height);
        Settle(surface);
        Assert.Equal(Rest, ControllerOf(scroller).OverscrollY, 1);
        Assert.Equal(Height - Rest, Shown(box).Bottom, 1);
    }

    private static void Lengthen(SkUiRefreshEdge edge, SkUiBox box, double length)
    {
        if (IsSide(edge))
            box.WidthRequest = length;
        else
            box.HeightRequest = length;
    }

    /// <summary>A refresh view refreshing inline, its scroller's content held past <paramref name="edge"/>.</summary>
    private static (SkUiTestSurface Surface, SkUiRefreshView Refresh, SkUiScrollView Scroller, SkUiBox Content) Held(SkUiRefreshEdge edge, double length,
        bool rightToLeft = false)
    {
        var scroller = Scroller(edge, length, SkUiOverscrollMode.Bounce);
        ((SkUiBox)scroller.Content!).VerticalOptions = LayoutOptions.Start;
        var refresh = Refresh(scroller, edge, SkUiRefreshStyle.Inline);
        refresh.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
        surface.Frame();
        ScrollTo(scroller, edge);
        Pull(refresh, edge, 280);
        Assert.True(refresh.IsRefreshing);
        Settle(surface);
        Assert.Equal(Rest, Gap(edge, scroller), 1);
        return (surface, refresh, scroller, (SkUiBox)scroller.Content!);
    }

    #endregion

    #region What covers the edge

    [Theory]
    [MemberData(nameof(EdgesInBothDirections))]
    public void BarsOverThePulledEdgeMoveTheIndicatorInside(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var style in new[] { SkUiRefreshStyle.Overlay, SkUiRefreshStyle.Inline })
        {
            var scroller = Scroller(edge, 1000, SkUiOverscrollMode.Bounce);
            scroller.ViewportInsets = edge switch
            {
                SkUiRefreshEdge.Top => new Thickness(0, 60, 0, 0),
                SkUiRefreshEdge.Bottom => new Thickness(0, 0, 0, 60),
                SkUiRefreshEdge.Left => new Thickness(60, 0, 0, 0),
                _ => new Thickness(0, 0, 60, 0)
            };
            var refresh = Refresh(scroller, edge, style);
            if (rightToLeft)
                refresh.FlowDirection = FlowDirection.RightToLeft;
            using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
            surface.Frame();
            ScrollTo(scroller, edge);
            Pull(refresh, edge, 220, start: 70);
            Settle(surface);
            Assert.True(refresh.IsRefreshing);
            var (near, far) = From(edge, Shown(refresh.RefreshIndicator));
            if (style == SkUiRefreshStyle.Overlay)
                Assert.Equal(60 + Rest, far, 1);
            else
                Assert.Equal(60 + (Rest - IndicatorSize) / 2, near, 1);
            // The layer, which clips it, starts inside the bar.
            var layer = ((SkUiView)refresh).SkiaChildren.OfType<SkUiRefreshLayer>().Single();
            Assert.Equal(60, From(edge, Shown(layer)).Near, 1);
        }
    }

    [Fact]
    public void TheKeyboardMovesOnlyTheIndicatorOfABottomPull()
    {
        foreach (var style in new[] { SkUiRefreshStyle.Overlay, SkUiRefreshStyle.Inline })
        {
            var scroller = Scroller(SkUiRefreshEdge.Bottom, 1000, SkUiOverscrollMode.Bounce);
            var refresh = Refresh(scroller, SkUiRefreshEdge.Bottom, style);
            using var surface = new SkUiTestSurface(refresh, (int)Width, (int)Height);
            surface.Frame();
            ((ISkUiScrollHost)scroller).KeyboardInset = 150;
            SkUiTestHelpers.Arrange(refresh, Width, Height);
            ScrollTo(scroller, SkUiRefreshEdge.Bottom);
            Pull(refresh, SkUiRefreshEdge.Bottom, 220, start: 160);
            Settle(surface);
            Assert.True(refresh.IsRefreshing);
            var (near, far) = From(SkUiRefreshEdge.Bottom, Shown(refresh.RefreshIndicator));
            Assert.True(near >= 150);
            Assert.Equal(style == SkUiRefreshStyle.Overlay ? 150 + Rest : 150 + (Rest + IndicatorSize) / 2, far, 1);
        }
    }

    #endregion
}

/// <summary>
/// 1.22 B9b: <see cref="SkUiCollectionView.RefreshEdge"/>. The list's own pull at the end of a vertical list and the sides of a
/// horizontal one (both directions), short lists, items added where the content is held, loading more, sticky parts, the
/// keyboard, the orientation changed while refreshing, and an edge across the list.
/// </summary>
public class RefreshEdgeListTests
{
    private const int ItemLength = 50;

    private static SkUiCollectionView List(SkUiRefreshEdge edge, int count, SkUiRefreshStyle style = SkUiRefreshStyle.Inline,
        SkUiOverscrollMode overscroll = SkUiOverscrollMode.Bounce, bool rightToLeft = false)
    {
        var side = IsSide(edge);
        return new SkUiCollectionView
        {
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Orientation = side ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical,
            ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, count)),
            ItemTemplate = new DataTemplate(() => side ? new SkUiBox { WidthRequest = ItemLength } : new SkUiBox { HeightRequest = ItemLength }),
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = overscroll,
            RefreshStyle = style,
            RefreshEdge = edge,
            IsPullToRefreshEnabled = true
        };
    }

    private static ObservableCollection<int> Items(SkUiCollectionView list) => (ObservableCollection<int>)list.ItemsSource!;

    private static SkUiScrollController ControllerOf(SkUiCollectionView list) => ((ISkUiScrollHost)list.ScrollView).Scroller;

    private static double Gap(SkUiRefreshEdge edge, SkUiCollectionView list) => RefreshEdgeTests.Gap(edge, list.ScrollView);

    private static SkUiTestSurface Show(SkUiCollectionView list)
    {
        var surface = new SkUiTestSurface(list, (int)Width, (int)Height);
        Settle(surface);
        return surface;
    }

    private static void GoTo(SkUiTestSurface surface, SkUiRefreshEdge edge)
    {
        var list = (SkUiCollectionView)surface.Root;
        var controller = ControllerOf(list);
        var far = edge is SkUiRefreshEdge.Bottom or SkUiRefreshEdge.Right;
        list.ScrollView.ScrollTo(IsSide(edge) && far ? controller.MaxX : 0, !IsSide(edge) && far ? controller.MaxY : 0);
        Settle(surface);
    }

    /// <summary>The row of <paramref name="item"/>.</summary>
    private static SkUiBox Row(SkUiCollectionView list, int item)
    {
        var found = Find(list.ScrollView);
        Assert.NotNull(found);
        return found;

        SkUiBox? Find(ISkUiRenderable node)
        {
            if (node is SkUiBox { BindingContext: int value } box && value == item)
                return box;
            var children = new List<ISkUiRenderable>();
            node.GetRenderChildren(children);
            return children.Select(Find).FirstOrDefault(child => child is not null);
        }
    }

    [Fact]
    public void UndefinedEdgesAreRefused()
    {
        var list = new SkUiCollectionView();
        Assert.Equal(SkUiRefreshEdge.Top, list.RefreshEdge);
        Assert.Equal(SkUiRefreshEdge.Bottom, list.SetRefreshEdge(SkUiRefreshEdge.Bottom).RefreshEdge);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.SetRefreshEdge((SkUiRefreshEdge)9));
    }

    [Theory]
    [MemberData(nameof(RefreshEdgeTests.EdgesInBothDirections), MemberType = typeof(RefreshEdgeTests))]
    public void AListIsPulledAtItsEdge(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var count in new[] { 2, 40 }) // shorter than the viewport, longer
        foreach (var style in new[] { SkUiRefreshStyle.Inline, SkUiRefreshStyle.Overlay })
        foreach (var overscroll in new[] { SkUiOverscrollMode.Bounce, SkUiOverscrollMode.None })
        {
            var list = List(edge, count, style, overscroll, rightToLeft);
            using var surface = Show(list);
            GoTo(surface, edge);
            Pull(list, edge, 60);
            Settle(surface);
            Assert.False(list.IsRefreshing);
            Pull(list, edge, 280);
            Assert.True(list.IsRefreshing);
            Settle(surface);
            var indicator = Shown(list.RefreshIndicator);
            AssertCenteredAcross(edge, indicator);
            if (style == SkUiRefreshStyle.Inline)
            {
                Assert.Equal(Rest, Gap(edge, list), 1);
                Assert.Equal((Rest - IndicatorSize) / 2, From(edge, indicator).Near, 1);
            }
            else
            {
                Assert.Equal(Rest, From(edge, indicator).Far, 1);
            }
            Assert.Equal(1, list.RefreshIndicator.ShownOpacity);
            list.IsRefreshing = false;
            Settle(surface);
            Assert.Equal(0, Gap(edge, list));
            Assert.Equal(0, list.RefreshIndicator.ShownOpacity);
        }
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ItemsAddedAtTheEndWhileHeldThereDoNotMoveWhatShows(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var endsAtOnce in new[] { true, false })
        foreach (var added in new[] { 1, 30 }) // less than the gap, more than the viewport
        {
            var list = List(edge, 40, rightToLeft: rightToLeft);
            using var surface = Show(list);
            GoTo(surface, edge);
            Pull(list, edge, 280);
            Settle(surface);
            Assert.True(list.IsRefreshing);
            var last = Row(list, 39);
            var near = From(edge, Shown(last)).Near;
            Assert.Equal(Rest, near, 1);

            for (var item = 0; item < added; item++)
                Items(list).Add(40 + item);
            if (endsAtOnce)
                list.IsRefreshing = false;
            SkUiTestHelpers.Arrange(list, Width, Height);
            Assert.Equal(near, From(edge, Shown(last)).Near, 1); // no jump
            list.IsRefreshing = false;
            Settle(surface);
            // One item is shorter than the gap: the list comes to rest at its new end. More: nothing moves at all.
            Assert.Equal(added == 1 ? ItemLength : near, From(edge, Shown(last)).Near, 1);
            Assert.Equal(0, Gap(edge, list));
        }
    }

    [Fact]
    public void WhatIsDrawnStaysWithTheOffsetWhenItemsArriveAtAnyMomentOfTheSpringBack()
    {
        // The last item is red: its drawn end is where the layout says it is, whenever the items come.
        for (var frames = 0; frames < 12; frames++)
        {
            var list = List(SkUiRefreshEdge.Bottom, 40);
            list.ItemTemplate = new DataTemplate(() =>
            {
                var box = new SkUiBox { HeightRequest = ItemLength };
                box.BindingContextChanged += (_, _) => box.BackgroundColor = box.BindingContext is 39 ? Colors.Red : Colors.White;
                return box;
            });
            using var surface = Show(list);
            GoTo(surface, SkUiRefreshEdge.Bottom);
            Pull(list, SkUiRefreshEdge.Bottom, 280);
            Settle(surface);
            list.IsRefreshing = false;
            for (var frame = 0; frame < frames; frame++)
                Settle(surface, 1);
            var drawn = DrawnEnd(surface);
            for (var item = 0; item < 30; item++)
                Items(list).Add(40 + item);
            SkUiTestHelpers.Arrange(list, Width, Height);
            Settle(surface);
            Assert.InRange(DrawnEnd(surface), drawn - 1, drawn + 1);
            Assert.InRange(Shown(Row(list, 39)).Bottom, drawn - 1, drawn + 1);
        }

        static int DrawnEnd(SkUiTestSurface surface)
        {
            for (var y = (int)Height - 1; y >= 0; y--)
                if (surface.Bitmap.GetPixel((int)Width / 2, y) is { Red: > 200, Green: < 100 })
                    return y + 1;
            return -1;
        }
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ItemsInsertedAtTheStartWhileHeldAtTheEndMoveNothing(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var inserted in new[] { 1, 10 }) // less than the gap, more
        {
            var list = List(edge, 40, rightToLeft: rightToLeft);
            using var surface = Show(list);
            GoTo(surface, edge);
            Pull(list, edge, 280);
            Settle(surface);
            var last = Row(list, 39);
            for (var item = 0; item < inserted; item++)
                Items(list).Insert(0, 100 + item);
            SkUiTestHelpers.Arrange(list, Width, Height);
            Assert.Equal(Rest, From(edge, Shown(last)).Near, 1);
            Settle(surface);
            Assert.Equal(Rest, From(edge, Shown(last)).Near, 1);
            Assert.Equal(Rest, Gap(edge, list), 1);
        }
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    public void ItemsRemovedAtAnyMomentOfTheSpringBackLeaveNoGap(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var frames in new[] { 0, 1, 4, 8, 60 })
        {
            var list = List(edge, 40, rightToLeft: rightToLeft);
            using var surface = Show(list);
            GoTo(surface, edge);
            Pull(list, edge, 280);
            Settle(surface);
            list.IsRefreshing = false;
            Settle(surface, frames);
            Items(list).RemoveAt(39);
            Items(list).RemoveAt(38);
            SkUiTestHelpers.Arrange(list, Width, Height);
            Settle(surface);
            Assert.Equal(0, Gap(edge, list));
            Assert.Equal(0, From(edge, Shown(Row(list, 37))).Near, 1);
        }
    }

    [Fact]
    public void AChatThatKeepsItsLastItemInViewFollowsTheItemsARefreshAdds()
    {
        var list = List(SkUiRefreshEdge.Bottom, 40);
        list.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;
        using var surface = Show(list);
        GoTo(surface, SkUiRefreshEdge.Bottom);
        Pull(list, SkUiRefreshEdge.Bottom, 280);
        Settle(surface);
        for (var item = 0; item < 10; item++)
            Items(list).Add(40 + item);
        list.IsRefreshing = false;
        SkUiTestHelpers.Arrange(list, Width, Height);
        Settle(surface);
        Assert.Equal(Height, Shown(Row(list, 49)).Bottom, 1);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Bottom, list));
    }

    [Fact]
    public void LoadingMoreAndABottomPullWorkOnTheirOwn()
    {
        var list = List(SkUiRefreshEdge.Bottom, 40);
        var loads = 0;
        list.RemainingItemsThreshold = 3;
        list.RemainingItemsThresholdReached += (_, _) => loads++;
        using var surface = Show(list);
        GoTo(surface, SkUiRefreshEdge.Bottom);
        Assert.Equal(1, loads);

        // The page arrives while the finger pulls: it fills the gap, so there is nothing to refresh and nothing springs back.
        Pull(list, SkUiRefreshEdge.Bottom, 280, release: false);
        var bottom = Shown(Row(list, 39)).Bottom;
        for (var item = 0; item < 20; item++)
            Items(list).Add(40 + item);
        SkUiTestHelpers.Arrange(list, Width, Height);
        Assert.Equal(bottom, Shown(Row(list, 39)).Bottom, 1);
        Release(list);
        Settle(surface);
        Assert.False(list.IsRefreshing);
        Assert.Equal(bottom, Shown(Row(list, 39)).Bottom, 1);

        // At the new end: the next page is asked for, and a pull refreshes.
        GoTo(surface, SkUiRefreshEdge.Bottom);
        Assert.Equal(2, loads);
        Pull(list, SkUiRefreshEdge.Bottom, 280);
        Assert.True(list.IsRefreshing);
        Assert.Equal(2, loads);
    }

    [Theory]
    [MemberData(nameof(RefreshEdgeTests.EdgesInBothDirections), MemberType = typeof(RefreshEdgeTests))]
    public void TheIndicatorComesInFromInsideTheStickyPartsAndTheInsets(SkUiRefreshEdge edge, bool rightToLeft)
    {
        SkUiBox Part() => IsSide(edge) ? new SkUiBox { WidthRequest = 40 } : new SkUiBox { HeightRequest = 40 };
        foreach (var style in new[] { SkUiRefreshStyle.Inline, SkUiRefreshStyle.Overlay })
        {
            var list = List(edge, 40, style, rightToLeft: rightToLeft);
            list.SetHeader(Part(), sticky: true);
            list.SetFooter(Part(), sticky: true);
            list.ViewportInsets = new Thickness(10);
            using var surface = Show(list);
            GoTo(surface, edge);
            Pull(list, edge, 220, start: 60);
            Settle(surface);
            Assert.True(list.IsRefreshing);
            var (near, far) = From(edge, Shown(list.RefreshIndicator));
            if (style == SkUiRefreshStyle.Inline)
                Assert.Equal(50 + (Rest - IndicatorSize) / 2, near, 1);
            else
                Assert.Equal(50 + Rest, far, 1);
            // The sticky parts stay.
            Assert.Equal(10, From(edge, Shown((ISkUiRenderable)(From(edge, Shown((ISkUiRenderable)list.Header!)).Near < 100 ? list.Header! : list.Footer!))).Near, 1);
        }
    }

    [Fact]
    public void TheKeyboardMovesABottomPullsIndicatorAboveIt()
    {
        var list = List(SkUiRefreshEdge.Bottom, 40);
        using var surface = Show(list);
        ((ISkUiScrollHost)list.ScrollView).KeyboardInset = 150;
        Settle(surface);
        GoTo(surface, SkUiRefreshEdge.Bottom);
        Pull(list, SkUiRefreshEdge.Bottom, 220, start: 160);
        Settle(surface);
        Assert.Equal(150 + (Rest - IndicatorSize) / 2, From(SkUiRefreshEdge.Bottom, Shown(list.RefreshIndicator)).Near, 1);
    }

    [Fact]
    public void TheEmptyViewIsPulledAtTheBottomToo()
    {
        var list = List(SkUiRefreshEdge.Bottom, 0);
        list.EmptyView = new SkUiBox { HeightRequest = 50 };
        using var surface = Show(list);
        Pull(list, SkUiRefreshEdge.Bottom, 280);
        Assert.True(list.IsRefreshing);
    }

    [Fact]
    public void AListWithSnapPointsIsPulledAndSettlesOnTheRest()
    {
        var list = List(SkUiRefreshEdge.Right, 40);
        list.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { SnapPointsType = SnapPointsType.Mandatory };
        using var surface = Show(list);
        GoTo(surface, SkUiRefreshEdge.Right);
        Pull(list, SkUiRefreshEdge.Right, 280);
        Settle(surface);
        Assert.Equal(Rest, Gap(SkUiRefreshEdge.Right, list), 1);
        list.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(ControllerOf(list).MaxX, ControllerOf(list).X, 1);
    }

    [Fact]
    public void ChangingTheOrientationOrTheEdgeWhileRefreshingLetsGoAndHoldsAgain()
    {
        var list = List(SkUiRefreshEdge.Top, 40);
        using var surface = Show(list);
        Pull(list, SkUiRefreshEdge.Top, 280);
        Settle(surface);
        Assert.Equal(Rest, Gap(SkUiRefreshEdge.Top, list), 1);

        // Across the list now: nothing is held or pulled, and the refresh goes on.
        list.Orientation = ItemsLayoutOrientation.Horizontal;
        Settle(surface);
        Assert.True(list.IsRefreshing);
        Assert.Equal((0d, 0d), (ControllerOf(list).OverscrollX, ControllerOf(list).OverscrollY));
        Assert.Equal(SkUiPullInput.None, ControllerOf(list).RefreshPull.Input);

        // On its axis again.
        list.RefreshEdge = SkUiRefreshEdge.Left;
        Settle(surface);
        Assert.Equal(SkUiPullInput.Touch, ControllerOf(list).RefreshPull.Input);
        Assert.Equal(Rest, Gap(SkUiRefreshEdge.Left, list), 1);
        list.IsRefreshing = false;
        Settle(surface);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Left, list));
        Pull(list, SkUiRefreshEdge.Left, 280);
        Assert.True(list.IsRefreshing);
    }

    [Theory]
    [InlineData(SkUiRefreshEdge.Top, false)]
    [InlineData(SkUiRefreshEdge.Bottom, false)]
    [InlineData(SkUiRefreshEdge.Left, false)]
    [InlineData(SkUiRefreshEdge.Right, false)]
    [InlineData(SkUiRefreshEdge.Left, true)]
    [InlineData(SkUiRefreshEdge.Right, true)]
    public void ChangingTheOrientationAndBackWhileRefreshingHoldsAgain(SkUiRefreshEdge edge, bool rightToLeft)
    {
        foreach (var count in new[] { 3, 40 }) // fits, overflows
        foreach (var startedAcross in new[] { false, true }) // pulled, or started by the app while the edge lies across the list
        {
            var list = List(edge, count, rightToLeft: rightToLeft);
            using var surface = Show(list);
            var along = list.Orientation;
            var across = IsSide(edge) ? ItemsLayoutOrientation.Vertical : ItemsLayoutOrientation.Horizontal;
            GoTo(surface, edge);
            if (!startedAcross)
                Pull(list, edge, 280);
            Settle(surface);
            list.Orientation = across;
            Settle(surface);
            list.IsRefreshing = true;
            Settle(surface);
            Assert.Equal((0d, 0d), (ControllerOf(list).OverscrollX, ControllerOf(list).OverscrollY));

            list.Orientation = along;
            SkUiTestHelpers.Arrange(list, Width, Height);
            Settle(surface);
            // Held where the content is at the edge; scrolled away from it nothing shows.
            var held = new SkUiPullEdge(edge) is var pulled && ControllerOf(list).IsAtEdge(pulled) ? Rest : 0;
            Assert.True(count == 40 || held > 0);
            Assert.Equal(held, Gap(edge, list), 1);

            list.IsRefreshing = false;
            Settle(surface);
            Assert.Equal((0d, 0d), (ControllerOf(list).OverscrollX, ControllerOf(list).OverscrollY));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScrollToAnItemStartedWithAChangeOfOrientationWinsOverTheHold(bool animate)
    {
        var list = List(SkUiRefreshEdge.Top, 40);
        using var surface = Show(list);
        list.IsRefreshing = true;
        list.Orientation = ItemsLayoutOrientation.Horizontal;
        Settle(surface);

        list.Orientation = ItemsLayoutOrientation.Vertical;
        list.ScrollTo(20, position: ScrollToPosition.Start, animate: animate);
        SkUiTestHelpers.Arrange(list, Width, Height);
        Settle(surface);
        Assert.Equal(20 * ItemLength, ControllerOf(list).Y, 1);
        Assert.Equal(0, Gap(SkUiRefreshEdge.Top, list), 1);
    }

    [Fact]
    public void AnEdgeAcrossTheListPullsNothingAndIsReportedOnce()
    {
        var listener = new RecordingListener();
        Trace.Listeners.Add(listener);
        try
        {
            // The default on a horizontal list, as before 1.22.
            var list = List(SkUiRefreshEdge.Left, 2, overscroll: SkUiOverscrollMode.None);
            list.RefreshEdge = SkUiRefreshEdge.Top;
            using var surface = Show(list);
            Pull(list, SkUiRefreshEdge.Top, 280);
            Pull(list, SkUiRefreshEdge.Left, 280);
            SkUiTestHelpers.Arrange(list, Width, Height - 1);
            Assert.False(list.IsRefreshing);
            Assert.Single(listener.Messages, message => message.Contains("RefreshEdge is Top, which a horizontal list"));

            // Set in an order that passes through a mismatch: nothing is reported.
            var fine = new SkUiCollectionView { IsPullToRefreshEnabled = true, RefreshEdge = SkUiRefreshEdge.Right };
            fine.Orientation = ItemsLayoutOrientation.Horizontal;
            SkUiTestHelpers.Arrange(fine, Width, Height);
            Assert.DoesNotContain(listener.Messages, message => message.Contains("RefreshEdge is Right"));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    private sealed class RecordingListener : TraceListener
    {
        public System.Collections.Concurrent.ConcurrentBag<string> Messages { get; } = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message) => Messages.Add(message ?? "");
    }
}
