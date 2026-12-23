using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Native overlays inside scrollers: viewport clip and snapshot freeze while moving.</summary>
[Collection(nameof(OverlayScrollTests))] // uses the static capture hook
public class OverlayScrollTests
{
    private static (SkUiContentView Root, SkUiScrollView Scroll, SkUiMauiContentView Overlay) Form(SkUiOverlayScrollMode mode)
    {
        var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 40, ScrollMode = mode };
        var stack = new SkUiVerticalStackLayout();
        stack.Children.Add(new SkUiBox { HeightRequest = 100 });
        stack.Children.Add(overlay);
        stack.Children.Add(new SkUiBox { HeightRequest = 1000 });
        var scroll = new SkUiScrollView { Content = stack, Margin = new Thickness(0, 50, 0, 0) };
        var root = new SkUiContentView { Content = scroll };
        SkUiTestHelpers.Arrange(root, 200, 250); // scroll viewport: y 50..250
        return (root, scroll, overlay);
    }

    [Fact]
    public void ClipLeavesOutWhatViewsDrawnOverTheScrollerCover()
    {
        var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
        scroll.ViewportInsets = new Thickness(10, 56, 20, 30);
        SkUiTestHelpers.Arrange(root, 200, 250);

        // The scroll viewport is y 50..250: the band is y 106..220, x 10..180.
        Assert.Equal(new Rect(10, 106, 170, 114), overlay.ComputeRootRelativeClip());

        // Scrolled up under the top bar, it shows only below the bar.
        var frame = overlay.ComputeRootRelativeFrame();
        scroll.ScrollTo(0, frame.Y - 90);
        var visible = overlay.ComputeRootRelativeFrame().Intersect(overlay.ComputeRootRelativeClip());
        Assert.Equal(106, visible.Y, 3);
        Assert.Equal(24, visible.Height, 3);

        // All under the bar: nothing shows or takes touches.
        scroll.ScrollTo(0, frame.Y);
        Assert.True(overlay.ComputeRootRelativeFrame().Intersect(overlay.ComputeRootRelativeClip()).Height <= 0);
    }

    [Fact]
    public void ClipLeavesOutAStickyHeaderOfAList()
    {
        // A row taller than the viewport (rows clip what they host too): the viewport's clip is what is left.
        var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 400 };
        var list = new SkUiCollectionView
        {
            ItemsSource = new[] { "row" },
            ItemTemplate = new DataTemplate(() => overlay),
            ViewportInsets = new Thickness(0, 60, 0, 40)
        };
        list.SetHeader(new SkUiBox { HeightRequest = 30 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 200, 400);

        Assert.Equal(new Rect(0, 90, 200, 270), overlay.ComputeRootRelativeClip());
    }

    [Fact]
    public void TheKeyboardDoesNotClipAHostedView()
    {
        // It shows over the native view by itself; a focused native field stays whole while it scrolls into view.
        var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
        scroll.KeyboardInset = 100;
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(new Rect(0, 50, 200, 200), overlay.ComputeRootRelativeClip());
    }

    [Fact]
    public void AnInsetThatDoesNotMoveTheContentStillPlacesHostedViewsAgain()
    {
        var (root, scroll, _) = Form(SkUiOverlayScrollMode.Live);
        var syncs = scroll.OverlayClipSyncs;

        scroll.ViewportInsets = new Thickness(0, 0, 0, 30);
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(syncs + 1, scroll.OverlayClipSyncs);

        // Nothing changed: nothing to do.
        SkUiTestHelpers.Arrange(root, 200, 250);
        scroll.KeyboardInset = 100;
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(syncs + 1, scroll.OverlayClipSyncs);
    }

    [Fact]
    public void ResizingTheScrollerWithoutMovingTheContentPlacesHostedViewsAgain()
    {
        var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
        var syncs = scroll.OverlayClipSyncs;
        var frame = overlay.Frame;

        // The content stays taller than the viewport: the offset stays and nothing below the scroller is arranged again.
        scroll.VerticalOptions = LayoutOptions.Start;
        scroll.HeightRequest = 120;
        SkUiTestHelpers.Arrange(root, 200, 250);

        Assert.Equal(0, scroll.ScrollY);
        Assert.Equal(frame, overlay.Frame);
        Assert.Equal(new Rect(0, 50, 200, 120), overlay.ComputeRootRelativeClip());
        Assert.Equal(syncs + 1, scroll.OverlayClipSyncs);

        // The same size again: nothing to do.
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(syncs + 1, scroll.OverlayClipSyncs);
    }

    [Fact]
    public void ClipIsTheScrollViewportAndEmptyWhenScrolledOut()
    {
        var (_, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
        Assert.Equal(new Rect(0, 150, 200, 40), overlay.ComputeRootRelativeFrame());
        Assert.Equal(new Rect(0, 50, 200, 200), overlay.ComputeRootRelativeClip());

        scroll.ScrollTo(0, 120); // overlay at root y 30..70: only 50..70 visible
        Assert.Equal(new Rect(0, 30, 200, 40), overlay.ComputeRootRelativeFrame());
        Assert.Equal(20, overlay.ComputeRootRelativeFrame().Intersect(overlay.ComputeRootRelativeClip()).Height, 3);

        scroll.ScrollTo(0, 400);
        var visible = overlay.ComputeRootRelativeFrame().Intersect(overlay.ComputeRootRelativeClip());
        Assert.True(visible.Width <= 0 || visible.Height <= 0);
    }

    [Fact]
    public void SnapshotReplacesTheNativeViewWhileScrollingAndRestoresAfterTheDelay()
    {
        using var clock = new ManualGestureClock();
        var captures = 0;
        SkUiMauiContentView.CaptureOverride = (_, done) =>
        {
            captures++;
            using var bitmap = new SKBitmap(10, 10);
            bitmap.Erase(SKColors.Magenta);
            done(SKImage.FromBitmap(bitmap));
            return true;
        };
        try
        {
            var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Snapshot);
            using var surface = new SkUiTestSurface(root, 200, 250);
            surface.Frame(0);

            root.Touch(new(1, SkUiTouchAction.Pressed, new Point(100, 150), TimeSpan.Zero));
            Assert.False(overlay.IsShowingSnapshot);
            root.Touch(new(1, SkUiTouchAction.Moved, new Point(100, 120), TimeSpan.FromMilliseconds(100)));
            Assert.True(scroll.IsScrolling);
            Assert.True(overlay.IsShowingSnapshot);
            Assert.Equal(1, captures);
            // The snapshot is drawn content: it scrolls with the rest (root y = 50 + 100 − 30 = 120).
            Assert.Equal(SKColors.Magenta, surface.Frame(120).GetPixel(100, 130));

            root.Touch(new(1, SkUiTouchAction.Released, new Point(100, 120), TimeSpan.FromMilliseconds(600)));
            Assert.False(scroll.IsScrolling);
            Assert.True(overlay.IsShowingSnapshot); // restore waits for the delay
            clock.Advance(SkUiMauiContentView.SnapshotRestoreDelay);
            Assert.False(overlay.IsShowingSnapshot);
            Assert.NotEqual(SKColors.Magenta, surface.Frame(1000).GetPixel(100, 130));

            // A new drag within the delay keeps the same snapshot (no re-capture).
            root.Touch(new(2, SkUiTouchAction.Pressed, new Point(100, 150), TimeSpan.FromSeconds(2)));
            root.Touch(new(2, SkUiTouchAction.Moved, new Point(100, 120), TimeSpan.FromSeconds(2.1)));
            root.Touch(new(2, SkUiTouchAction.Released, new Point(100, 120), TimeSpan.FromSeconds(3)));
            clock.Advance(TimeSpan.FromMilliseconds(50));
            root.Touch(new(3, SkUiTouchAction.Pressed, new Point(100, 150), TimeSpan.FromSeconds(3.05)));
            root.Touch(new(3, SkUiTouchAction.Moved, new Point(100, 120), TimeSpan.FromSeconds(3.1)));
            Assert.Equal(2, captures);
            root.Touch(new(3, SkUiTouchAction.Released, new Point(100, 120), TimeSpan.FromSeconds(4)));
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void ScrollModeChangesKeepTheMovingScrollerCount()
    {
        using var clock = new ManualGestureClock();
        SkUiMauiContentView.CaptureOverride = (_, done) => { done(SKImage.Create(new SKImageInfo(4, 4))); return true; };
        try
        {
            var (_, _, overlay) = Form(SkUiOverlayScrollMode.Snapshot);
            overlay.NotifyAncestorScrollMotion(true); // scroller A
            Assert.True(overlay.IsShowingSnapshot);
            overlay.ScrollMode = SkUiOverlayScrollMode.Live;
            Assert.False(overlay.IsShowingSnapshot);
            overlay.NotifyAncestorScrollMotion(true); // scroller B, while Live
            overlay.ScrollMode = SkUiOverlayScrollMode.Snapshot;
            Assert.True(overlay.IsShowingSnapshot); // A and B still move
            overlay.NotifyAncestorScrollMotion(false); // A stops; B still moves
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(overlay.IsShowingSnapshot);
            overlay.NotifyAncestorScrollMotion(false);
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void StaleAsyncCapturesAreIgnored()
    {
        using var clock = new ManualGestureClock();
        var pending = new List<Action<SKImage?>>();
        SkUiMauiContentView.CaptureOverride = (_, done) => { pending.Add(done); return true; };
        try
        {
            var (_, _, overlay) = Form(SkUiOverlayScrollMode.Snapshot);
            overlay.NotifyAncestorScrollMotion(true);
            overlay.NotifyAncestorScrollMotion(false);
            clock.Advance(TimeSpan.FromSeconds(1)); // restored before the first capture finished
            overlay.NotifyAncestorScrollMotion(true);
            Assert.Equal(2, pending.Count);

            pending[0](SKImage.Create(new SKImageInfo(4, 4))); // stale: must not clear the second capture
            Assert.False(overlay.IsShowingSnapshot);
            overlay.NotifyAncestorScrollMotion(false);
            overlay.NotifyAncestorScrollMotion(true);
            Assert.Equal(2, pending.Count); // second capture still in flight: no third one
            pending[1](SKImage.Create(new SKImageInfo(4, 4)));
            Assert.True(overlay.IsShowingSnapshot);

            overlay.ScrollMode = SkUiOverlayScrollMode.Live;
            overlay.ScrollMode = SkUiOverlayScrollMode.Snapshot; // still moving: captures again
            Assert.Equal(3, pending.Count);
            overlay.ScrollMode = SkUiOverlayScrollMode.Live;
            pending[2](SKImage.Create(new SKImageInfo(4, 4))); // completes after switching to Live
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void FocusingTheControlDropsItsSnapshotAtOnce()
    {
        using var clock = new ManualGestureClock();
        SkUiMauiContentView.CaptureOverride = (_, done) => { done(SKImage.Create(new SKImageInfo(4, 4))); return true; };
        try
        {
            var (_, _, overlay) = Form(SkUiOverlayScrollMode.Snapshot);
            overlay.NotifyAncestorScrollMotion(true);
            overlay.NotifyAncestorScrollMotion(false); // restore pending (SnapshotRestoreDelay)
            Assert.True(overlay.IsShowingSnapshot);
            ((IView)overlay.Content!).IsFocused = true;
            Assert.False(overlay.IsShowingSnapshot);
            overlay.NotifyAncestorScrollMotion(true); // still focused: stays live while scrolling
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void FocusDuringAnAsyncCaptureKeepsTheControlLive()
    {
        using var clock = new ManualGestureClock();
        Action<SKImage?>? pending = null;
        SkUiMauiContentView.CaptureOverride = (_, done) => { pending = done; return true; };
        try
        {
            var (_, _, overlay) = Form(SkUiOverlayScrollMode.Snapshot);
            overlay.NotifyAncestorScrollMotion(true); // capture starts, completes later (Windows)
            ((IView)overlay.Content!).IsFocused = true;
            pending!(SKImage.Create(new SKImageInfo(4, 4)));
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void LiveModeNeverSnapshotsAndProgrammaticJumpsDoNot()
    {
        var captures = 0;
        SkUiMauiContentView.CaptureOverride = (_, _) => { captures++; return false; };
        try
        {
            var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
            root.Touch(new(1, SkUiTouchAction.Pressed, new Point(100, 150), TimeSpan.Zero));
            root.Touch(new(1, SkUiTouchAction.Moved, new Point(100, 100), TimeSpan.FromMilliseconds(100)));
            root.Touch(new(1, SkUiTouchAction.Released, new Point(100, 100), TimeSpan.FromMilliseconds(600)));
            Assert.Equal(0, captures);

            overlay.ScrollMode = SkUiOverlayScrollMode.Snapshot;
            scroll.ScrollTo(0, 10); // an instant jump is not motion
            Assert.Equal(0, captures);
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void ChainedDragMovesTheOuterScrollerAndFreezesItsOverlays()
    {
        using var clock = new ManualGestureClock();
        SkUiMauiContentView.CaptureOverride = (_, done) => { done(SKImage.Create(new SKImageInfo(4, 4))); return true; };
        try
        {
            var inner = new SkUiScrollView { HeightRequest = 100, Content = new SkUiBox { HeightRequest = 150 } }; // max 50
            var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 40, ScrollMode = SkUiOverlayScrollMode.Snapshot };
            var stack = new SkUiVerticalStackLayout();
            stack.Children.Add(inner);
            stack.Children.Add(overlay);
            stack.Children.Add(new SkUiBox { HeightRequest = 1000 });
            var outer = new SkUiScrollView { Content = stack };
            SkUiTestHelpers.Arrange(outer, 200, 300);

            outer.Touch(new(1, SkUiTouchAction.Pressed, new Point(100, 90), TimeSpan.Zero));
            outer.Touch(new(1, SkUiTouchAction.Moved, new Point(100, 60), TimeSpan.FromMilliseconds(100)));
            Assert.False(overlay.IsShowingSnapshot); // only the inner scroller moved
            outer.Touch(new(1, SkUiTouchAction.Moved, new Point(100, 0), TimeSpan.FromMilliseconds(200)));
            Assert.Equal(50, inner.ScrollY);
            Assert.True(outer.ScrollY > 0);
            Assert.True(overlay.IsShowingSnapshot); // the outer scroller moves via chaining
            outer.Touch(new(1, SkUiTouchAction.Released, new Point(100, 0), TimeSpan.FromMilliseconds(900)));
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(overlay.IsShowingSnapshot);
        }
        finally
        {
            SkUiMauiContentView.CaptureOverride = null;
        }
    }

    [Fact]
    public void DragsStartingOnAnOverlayScrollTheDrawnScrollerButTapsStayNative()
    {
        var (root, scroll, overlay) = Form(SkUiOverlayScrollMode.Live);
        var drawnTaps = 0;
        scroll.Tapped += (_, _) => drawnTaps++;
        var router = root.Router;
        // Pointer on the overlay at root (100, 170): a tap stays native (no drawn tap), nothing is claimed.
        router.DispatchFromOverlay(new(900, SkUiTouchAction.Pressed, new Point(100, 170), TimeSpan.Zero), overlay);
        Assert.Equal(SkUiNativeGestureState.Pending, router.StateOf(900));
        router.DispatchFromOverlay(new(900, SkUiTouchAction.Released, new Point(100, 170), TimeSpan.FromMilliseconds(80)), overlay);
        Assert.Equal(0, drawnTaps);
        Assert.Equal(0, scroll.ScrollY);

        // A vertical drag is claimed by the drawn scroller (the platform then cancels the native touch).
        router.DispatchFromOverlay(new(901, SkUiTouchAction.Pressed, new Point(100, 170), TimeSpan.FromSeconds(1)), overlay);
        router.DispatchFromOverlay(new(901, SkUiTouchAction.Moved, new Point(100, 130), TimeSpan.FromSeconds(1.05)), overlay);
        Assert.Equal(SkUiNativeGestureState.Claimed, router.StateOf(901));
        router.DispatchFromOverlay(new(901, SkUiTouchAction.Moved, new Point(100, 100), TimeSpan.FromSeconds(1.1)), overlay);
        Assert.Equal(70, scroll.ScrollY);
        router.DispatchFromOverlay(new(901, SkUiTouchAction.Released, new Point(100, 100), TimeSpan.FromSeconds(2)), overlay);
        Assert.Equal(SkUiNativeGestureState.None, router.StateOf(901));

        // A horizontal drag (text selection / cursor) is not the vertical scroller's: it stays native.
        router.DispatchFromOverlay(new(902, SkUiTouchAction.Pressed, new Point(60, 150), TimeSpan.FromSeconds(3)), overlay);
        router.DispatchFromOverlay(new(902, SkUiTouchAction.Moved, new Point(160, 152), TimeSpan.FromSeconds(3.1)), overlay);
        Assert.Equal(SkUiNativeGestureState.None, router.StateOf(902));
        router.DispatchFromOverlay(new(902, SkUiTouchAction.Released, new Point(160, 152), TimeSpan.FromSeconds(3.5)), overlay);
        Assert.Equal(70, scroll.ScrollY);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // as on a device, where the surface root has a handler
    public void AScrollerThatIsTheSurfaceRootMovesAndClipsHostedViews(bool withHandler)
    {
        var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 40, ScrollMode = SkUiOverlayScrollMode.Live };
        var stack = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 100 }, overlay, new SkUiBox { HeightRequest = 1000 } } };
        var root = new SkUiScrollView { Content = stack };
        if (withHandler)
            root.Handler = new StubHandler();
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(new Rect(0, 100, 200, 40), overlay.ComputeRootRelativeFrame());
        Assert.Equal(new Rect(0, 0, 200, 250), overlay.ComputeRootRelativeClip());

        var placed = new List<Rect>();
        overlay.PlacedForTests = () => placed.Add(overlay.ComputeRootRelativeFrame());
        root.ScrollTo(0, 120);
        Assert.Equal(new Rect(0, -20, 200, 40), placed[^1]);
        Assert.Equal(SkUiDiagnostics.GetRootBounds(overlay), placed[^1]); // where the drawn tree has it

        // Bars drawn over the root's edges cover native views too.
        root.ViewportInsets = new Thickness(0, 30, 0, 0);
        SkUiTestHelpers.Arrange(root, 200, 250);
        Assert.Equal(new Rect(0, 30, 200, 220), overlay.ComputeRootRelativeClip());
    }

    [Fact]
    public void ASheetOverAScrollerThatIsTheSurfaceRootIsPlacedWhereItShows()
    {
        // The overlay layer is over the root, not in what it scrolls: a native view in a sheet stays with the sheet.
        var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 40, ScrollMode = SkUiOverlayScrollMode.Live };
        var root = new SkUiScrollView { Content = new SkUiBox { HeightRequest = 1000 }, Handler = new StubHandler() };
        root.SurfaceOverlay.Add(new SkUiContentView { Content = overlay, VerticalOptions = LayoutOptions.Start });
        root.ViewportInsets = new Thickness(0, 30, 0, 0);
        SkUiTestHelpers.Arrange(root, 200, 250);
        root.ScrollTo(0, 120);

        Assert.Equal(new Rect(0, 0, 200, 40), overlay.ComputeRootRelativeFrame());
        Assert.Equal(SkUiDiagnostics.GetRootBounds(overlay), overlay.ComputeRootRelativeFrame());
        Assert.Equal(overlay.ComputeRootRelativeFrame(), overlay.ComputeRootRelativeFrame().Intersect(overlay.ComputeRootRelativeClip()));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ANativeViewInASheetOfAScrolledLayoutStaysWithItsSheet(bool scrollerIsRoot, bool modal)
    {
        // The sheet is a child of what scrolls, and is drawn on the overlay layer while open: sheet and native view move with the page.
        var overlay = new SkUiMauiContentView { Content = new BoxView(), HeightRequest = 40, ScrollMode = SkUiOverlayScrollMode.Live };
        var mark = new SkUiBox { HeightRequest = 20, Color = Colors.Red };
        var sheet = new SkUiSheet { IsModal = modal, Content = new SkUiVerticalStackLayout { Children = { mark, overlay } } };
        var scroll = new SkUiScrollView { Content = new SkUiGrid { HeightRequest = 500, Children = { sheet } } };
        SkUiView root = scrollerIsRoot ? scroll : new SkUiContentView { Content = scroll };
        root.Handler = new StubHandler();
        using var surface = new SkUiTestSurface(root, 200, 400);
        var time = 0d;

        void Settle()
        {
            for (var frame = 0; frame < 60; frame++, time += 16)
                surface.Frame(time);
        }

        double DrawnMark() => Enumerable.Range(0, surface.Bitmap.Height)
            .First(y => surface.Bitmap.GetPixel(100, y) is { Red: > 200, Green: < 60, Blue: < 60 });

        surface.Frame(time);
        sheet.IsOpen = true;
        scroll.ScrollTo(0, 100);
        SkUiTestHelpers.Arrange(root, 200, 400);
        Settle();
        var before = DrawnMark();
        Assert.Equal(before + 20, overlay.ComputeRootRelativeFrame().Y, 1.0);

        scroll.ScrollTo(0, 40); // no layout follows
        Settle();
        Assert.Equal(before + 60, DrawnMark(), 1.0);
        Assert.Equal(DrawnMark() + 20, overlay.ComputeRootRelativeFrame().Y, 1.0);
    }

    /// <summary>What a surface root has on a device: a handler (it places and draws nothing here).</summary>
    private sealed class StubHandler : IViewHandler
    {
        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public object? PlatformView => null;
        public IView? VirtualView { get; private set; }
        IElement? IElementHandler.VirtualView => VirtualView;
        public IMauiContext? MauiContext => null;
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void PlatformArrange(Rect frame) { }
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void SetVirtualView(IElement view) => VirtualView = (IView)view;
        public void UpdateValue(string property) { }
        public void Invoke(string command, object? args = null) { }
        public void DisconnectHandler() { }
    }
}
