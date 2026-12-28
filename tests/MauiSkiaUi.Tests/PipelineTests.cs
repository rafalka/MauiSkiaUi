using System.Collections.ObjectModel;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

public class PipelineTests
{
    [Fact]
    public void InvalidationDuringPresentSchedulesOneFollowupWithoutAnimation()
    {
        var root = new InvalidatingPaintProbe { Color = Colors.Red };
        SkUiTestHelpers.Arrange(root, 40, 40);
        var queue = new Queue<Action>();
        var presents = 0;
        using var renderer = new SkUiFrameRenderer(root, queue.Enqueue, () => presents++, () => { });
        renderer.RequestFrame();
        renderer.RequestFrame();
        Assert.Single(queue);
        queue.Dequeue()();
        Assert.Equal(1, presents);
        // Recording painted red content; the overlay then flipped color and requested exactly one follow-up.
        Assert.Single(queue);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        renderer.Replay(canvas, bitmap.Info);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 20));
        queue.Dequeue()();
        Assert.Equal(2, presents);
        renderer.Replay(canvas, bitmap.Info);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(20, 20));
        Assert.Empty(queue);
        Assert.False(root.AnimationClock.IsRunning);
    }

    [Fact]
    public void ChangesBeforePaintingAreIncludedWithoutRedundantFrame()
    {
        var root = new SkUiBox { Color = Colors.Red };
        SkUiTestHelpers.Arrange(root, 40, 40);
        var queue = new Queue<Action>();
        using var renderer = new SkUiFrameRenderer(root, queue.Enqueue, () => { }, () => root.Color = Colors.Blue);
        renderer.RequestFrame();
        queue.Dequeue()();
        Assert.Empty(queue);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        renderer.Replay(canvas, bitmap.Info);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(20, 20));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void FrameReplayAndPixelTouchAgreeAtDifferentDensities(int density)
    {
        var root = new SkUiBox
        {
            Color = Colors.Red, AnchorX = 0, AnchorY = 0,
            TranslationX = 10, TranslationY = 5, Scale = 0.5
        };
        ((IView)root).Measure(100, 80);
        ((IView)root).Arrange(new Rect(30, 40, 100, 80));
        var queue = new Queue<Action>();
        using var renderer = new SkUiFrameRenderer(root, queue.Enqueue, () => { }, () => { });
        renderer.RequestFrame();
        queue.Dequeue()();
        using var bitmap = new SKBitmap(100 * density, 80 * density);
        using var canvas = new SKCanvas(bitmap);
        var matrix = canvas.TotalMatrix;
        var saves = canvas.SaveCount;
        renderer.Replay(canvas, bitmap.Info);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20 * density, 15 * density));
        // Root has no solid background: surface clear stays fully transparent so host content can show through.
        Assert.Equal(0, bitmap.GetPixel(5 * density, 5 * density).Alpha);
        Assert.Equal(matrix, canvas.TotalMatrix);
        Assert.Equal(saves, canvas.SaveCount);
        Point? tappedAt = null;
        root.Tapped += (_, args) => tappedAt = args.Position;
        var pixelPosition = new Point(20 * density, 15 * density);
        Assert.True(renderer.TouchPixels(new(1, SkUiTouchAction.Pressed, pixelPosition)));
        Assert.True(renderer.TouchPixels(new(1, SkUiTouchAction.Released, pixelPosition)));
        Assert.Equal(new Point(20, 20), tappedAt);
    }

    [Fact]
    public void DisposingRendererStopsClockReleasesPictureAndIgnoresQueuedWork()
    {
        var root = new SkUiBox();
        SkUiTestHelpers.Arrange(root, 40, 40);
        var queue = new Queue<Action>();
        var presents = 0;
        var renderer = new SkUiFrameRenderer(root, queue.Enqueue, () => presents++, () => { });
        renderer.RequestFrame();
        queue.Dequeue()();
        root.AnimationClock.Start(_ => { }, TimeSpan.FromSeconds(1));
        root.InvalidatePaint();
        Assert.Single(queue);
        renderer.Dispose();
        renderer.Dispose();
        Assert.False(root.AnimationClock.IsRunning);
        queue.Dequeue()();
        root.InvalidatePaint();
        Assert.Empty(queue);
        Assert.Equal(1, presents);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Red);
        renderer.Replay(canvas, bitmap.Info);
        // Disposed renderer clears the surface and skips the tree.
        Assert.Equal(0, bitmap.GetPixel(20, 20).Alpha);
        Assert.False(renderer.TouchPixels(new(1, SkUiTouchAction.Pressed, new Point(20, 20))));
    }

    [Fact]
    public void FrameRendererRejectsHostedRoots()
    {
        var child = new SkUiBox();
        var host = new SkUiContentView { Content = child };
        Assert.Throws<InvalidOperationException>(() => new SkUiFrameRenderer(child, _ => { }, () => { }, () => { }));
        Assert.Same(host, child.Parent);
    }

    [Fact]
    public void RetainedFramesClearPriorStrokeGhostsAcrossShrink()
    {
        // The compositor Src-clears the full surface every frame, so shrinking never leaves prior-frame strokes.
        var border = new SkUiBorder
        {
            BackgroundColor = Colors.White,
            Stroke = Colors.Red,
            StrokeThickness = 4,
            CornerRadius = 0,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            WidthRequest = 120,
            HeightRequest = 40,
        };
        var host = new SkUiContentView { Background = Colors.White, Content = border };
        var queue = new Queue<Action>();
        using var renderer = new SkUiFrameRenderer(host, queue.Enqueue, () => { }, () => { });

        void DrainAndPaint(SKCanvas canvas, SKImageInfo info)
        {
            while (queue.Count > 0)
                queue.Dequeue()();
            renderer.Replay(canvas, info);
        }

        SkUiTestHelpers.Arrange(host, 200, 80);
        using var bitmap = new SKBitmap(200, 80);
        using var canvas = new SKCanvas(bitmap);
        DrainAndPaint(canvas, bitmap.Info);

        border.WidthRequest = 60;
        SkUiTestHelpers.Arrange(host, 200, 80);
        DrainAndPaint(canvas, bitmap.Info);

        Assert.Equal(SKColors.White, bitmap.GetPixel(20, 40));
        Assert.Equal(SKColors.White, bitmap.GetPixel(180, 40));
        var edge = bitmap.GetPixel(70, 40);
        Assert.True(edge.Red > 200 && edge.Green < 80 && edge.Blue < 80, $"Expected red stroke near content, got {edge}");
    }

    [Fact]
    public void HostedWidthShrinkDoesNotLeaveStrokeGhosts()
    {
        var border = new SkUiBorder
        {
            BackgroundColor = Colors.White,
            Stroke = Colors.Red,
            StrokeThickness = 4,
            CornerRadius = 0,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            WidthRequest = 120,
            HeightRequest = 40,
        };
        var host = new SkUiContentView
        {
            Background = Colors.White,
            Content = border,
        };
        var queue = new Queue<Action>();
        using var renderer = new SkUiFrameRenderer(host, queue.Enqueue, () => { }, () => { });

        void Drain()
        {
            while (queue.Count > 0)
                queue.Dequeue()();
        }

        SkUiTestHelpers.Arrange(host, 200, 80);
        Drain();

        border.WidthRequest = 60;
        SkUiTestHelpers.Arrange(host, 200, 80);
        Drain();

        using var bitmap = new SKBitmap(200, 80);
        using var canvas = new SKCanvas(bitmap);
        renderer.Replay(canvas, bitmap.Info);

        // Far from the shrunk border (previously covered by the 120-wide stroke) must be host white, not red.
        Assert.Equal(SKColors.White, bitmap.GetPixel(20, 40));
        Assert.Equal(SKColors.White, bitmap.GetPixel(180, 40));
        // Stroke still visible near the current left edge of the centered 60-wide border.
        var edge = bitmap.GetPixel(70, 40);
        Assert.True(edge.Red > 200 && edge.Green < 80 && edge.Blue < 80, $"Expected red stroke near content, got {edge}");
    }

    [Fact]
    public void ChildWidthRequestInvalidatesAncestorLayoutWithoutRerecordingIt()
    {
        // N5: a child's measure change re-lays out its ancestors but re-records only the changed child (an ancestor
        // whose size changes re-records when arranged); the surface still gets a frame.
        var child = new SkUiBox { Color = Colors.Red, WidthRequest = 80, HeightRequest = 40 };
        var stack = new SkUiVerticalStackLayout { Background = Colors.Yellow, HorizontalOptions = LayoutOptions.Start, Children = { child } };
        var host = new SkUiContentView { Background = Colors.White, Content = stack };
        using var surface = new SkUiTestSurface(host, 200, 80);
        surface.Frame();
        var layouts = 0;
        var paints = 0;
        var childPaints = 0;
        stack.LayoutInvalidated += (_, _) => layouts++;
        host.PaintInvalidated += (_, _) => paints++;
        stack.PaintInvalidated += (_, _) => paints++;
        child.PaintInvalidated += (_, _) => childPaints++;
        var recorded = surface.RecordedPictures;
        child.WidthRequest = 40;
        Assert.True(layouts >= 1); // MAUI's size-request trigger and SkiaUi's property hook both invalidate
        Assert.True(childPaints >= 1);
        Assert.Equal(1, paints); // the root's frame signal only, not a re-record of the stack or the host
        SkUiTestHelpers.Arrange(host, 200, 80);
        surface.Frame();
        Assert.Equal(40, child.Width);
        Assert.Equal(40, stack.Width);
        Assert.Equal(recorded + 2, surface.RecordedPictures); // the child and the resized stack, not the host
    }

    [Fact]
    public void ASurfaceRootLaysOutADescendantChangeItselfBeforeTheNextFrame()
    {
        // Relayout boundary: the root re-measures and re-arranges with its last constraint and bounds while presenting
        // the frame, so the frame shows the change (no native layout pass, no frame recorded with the stale layout).
        var child = new SkUiBox { Color = Colors.Red, WidthRequest = 80, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start };
        var below = new SkUiBox { HeightRequest = 10 };
        var host = new SkUiContentView { Background = Colors.White, Content = new SkUiVerticalStackLayout { Children = { child, below } } };
        using var surface = new SkUiTestSurface(host, 200, 100);
        surface.Frame();
        child.HeightRequest = 60;
        child.WidthRequest = 40;
        surface.Frame();
        Assert.Equal(new Rect(0, 0, 40, 60), child.Frame);
        Assert.Equal(60, below.Frame.Y);
        Assert.Equal(new Rect(0, 0, 200, 100), host.Frame); // the root keeps its bounds
    }

    [Fact]
    public void ASurfaceRootWhoseSizeChangesIsArrangedInItsOldBoundsUntilTheNativeLayoutRuns()
    {
        var child = new SkUiBox { HeightRequest = 40 };
        var root = new SkUiVerticalStackLayout { Children = { child } };
        using var surface = new SkUiTestSurface(root, 100, 40);
        // Sized to its content, as in a native stack: measured with an unbounded height.
        ((IView)root).Measure(100, double.PositiveInfinity);
        ((IView)root).Arrange(new Rect(0, 0, 100, 40));
        surface.Frame();
        child.HeightRequest = 70;
        surface.Frame();
        Assert.Equal(70, ((IView)root).DesiredSize.Height); // measured with its last constraint (the native layout is asked too)
        Assert.Equal(70, child.Frame.Height);
        Assert.Equal(40, root.Frame.Height); // the native parent decides the root's new bounds
    }

    [Fact]
    public void ASurfaceRootArrangedBeforeItsRelayoutStillGrowsWithItsContent()
    {
        // #85: a nested list gains items, then a native layout pass for something else arranges the root in its old bounds
        // (without measuring it) before the next frame. Measured at the arranged size, the root's height was capped at the
        // old one, and the relayout saw no change to report, so the native layout never gave it the new height.
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var items = new ObservableCollection<string> { "a" };
        var list = new SkUiVerticalStackLayout();
        BindableLayout.SetItemTemplate(list, new DataTemplate(() => new SkUiBox { HeightRequest = 40 }));
        BindableLayout.SetItemsSource(list, items);
        var below = new SkUiBox { HeightRequest = 50 };
        var root = new SkUiVerticalStackLayout { Children = { list, below } };
        using var surface = new SkUiTestSurface(root, 100, 90);
        // Sized to its content, as in a native stack: measured with an unbounded height.
        IView view = root;
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 90));
        surface.Frame();

        items.Add("b");
        items.Add("c");
        view.Arrange(new Rect(0, 0, 100, 90));
        surface.Frame();

        Assert.Equal(170, view.DesiredSize.Height); // measured with the native layout's constraint, which is asked again
        Assert.Equal(120, below.Frame.Y);
        Assert.Equal(90, root.Frame.Height); // until the native layout gives it the new bounds
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 170));
        surface.Frame();
        Assert.Equal(170, root.Frame.Height);
    }

    [Fact]
    public void ASurfaceRootMeasuredAtItsOwnBoundsAsksTheNativeLayoutWhenADescendantGrows()
    {
        // #122: in a ScrollView, iOS measures a content-sized root again at its current bounds (LayoutSubviews), so its last
        // constraint is its own height. A descendant that grows is capped there, the size does not change, and the native
        // layout was never asked: the root kept its old height and clipped the new content.
        var child = new SkUiBox { HeightRequest = 40 };
        var root = new SkUiVerticalStackLayout { Children = { child } };
        using var surface = new SkUiTestSurface(root, 100, 40);
        IView view = root;
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 40));
        view.Measure(100, 40); // the native layout at the root's bounds
        surface.Frame();
        var asked = root.NativeMeasureRequests;

        child.HeightRequest = 70;
        surface.Frame();
        Assert.Equal(asked + 1, root.NativeMeasureRequests);
        Assert.Equal(40, root.Frame.Height); // until the native layout gives it the new bounds

        // The native layout measures with its real constraint, then at the new bounds again.
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 70));
        view.Measure(100, 70);
        surface.Frame();
        Assert.Equal(70, root.Frame.Height);
        Assert.Equal(70, child.Frame.Height);

        // Shrinks back to the first constraint (an expander closed), then grows again: asked again.
        child.HeightRequest = 40;
        surface.Frame();
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 40));
        view.Measure(100, 40);
        surface.Frame();
        asked = root.NativeMeasureRequests;
        child.HeightRequest = 70;
        surface.Frame();
        Assert.Equal(asked + 1, root.NativeMeasureRequests);
    }

    [Fact]
    public void ASurfaceRootThatFillsItsParentAsksTheNativeLayoutOncePerConstraint()
    {
        // A root whose last constraint is its own size because its parent limits it (its content overflows a fixed slot):
        // asked once, the native layout comes back with the same constraint, and later descendant changes are laid out in
        // place without asking again.
        var child = new SkUiBox { HeightRequest = 40, WidthRequest = 50, HorizontalOptions = LayoutOptions.Start };
        var root = new SkUiVerticalStackLayout { Children = { new SkUiBox { WidthRequest = 100, HeightRequest = 120 }, child } };
        using var surface = new SkUiTestSurface(root, 100, 80);
        IView view = root;
        view.Measure(100, 80);
        view.Arrange(new Rect(0, 0, 100, 80));
        surface.Frame();
        var asked = root.NativeMeasureRequests;

        child.WidthRequest = 60;
        surface.Frame();
        Assert.Equal(asked + 1, root.NativeMeasureRequests);
        view.Measure(100, 80); // the native layout: the same constraint
        view.Arrange(new Rect(0, 0, 100, 80));
        surface.Frame();

        child.WidthRequest = 70;
        surface.Frame();
        child.HeightRequest = 50;
        surface.Frame();
        Assert.Equal(asked + 1, root.NativeMeasureRequests);
        Assert.Equal(new Rect(0, 120, 70, 50), child.Frame);
        Assert.Equal(new Rect(0, 0, 100, 80), root.Frame);
    }

    [Fact]
    public void ASurfaceRootMeasuredWithAnUnboundedHeightDoesNotAskTheNativeLayoutWhenItsSizeStays()
    {
        // Its width equals the constraint's, but an unbounded axis means the constraint is the parent's own, not a measure
        // at the root's bounds: a descendant change that keeps the root's size is laid out in place without asking.
        var child = new SkUiBox { HeightRequest = 40, WidthRequest = 50, HorizontalOptions = LayoutOptions.Start };
        var root = new SkUiVerticalStackLayout { Children = { new SkUiBox { WidthRequest = 100, HeightRequest = 20 }, child } };
        using var surface = new SkUiTestSurface(root, 100, 60);
        IView view = root;
        view.Measure(100, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 100, 60));
        surface.Frame();
        var asked = root.NativeMeasureRequests;

        child.WidthRequest = 70;
        surface.Frame();
        Assert.Equal(asked, root.NativeMeasureRequests);
        Assert.Equal(new Rect(0, 20, 70, 40), child.Frame);
    }

    [Fact]
    public void ASurfaceRootArrangedNarrowerBeforeItsRelayoutIsMeasuredAtItsNewWidth()
    {
        // The tree changed, then the root is arranged narrower (a window resized) before being measured: its old height
        // constraint (unbounded) is kept, its old wider width is not, so the content lays out for the width it has.
        var tiles = new SkUiTileLayout { TileSize = 100 };
        for (var index = 0; index < 7; index++)
            tiles.Children.Add(new SkUiBox { Color = Colors.Red });
        var root = new SkUiVerticalStackLayout { Children = { tiles } };
        using var surface = new SkUiTestSurface(root, 300, 500);
        IView view = root;
        view.Measure(300, double.PositiveInfinity);
        view.Arrange(new Rect(0, 0, 300, 300));
        surface.Frame();

        tiles.Children.Add(new SkUiBox { Color = Colors.Red }); // 8 tiles: 3 rows at 300 wide, 4 at 200
        view.Arrange(new Rect(0, 0, 200, 300));

        Assert.Equal(400, view.DesiredSize.Height);
        Assert.Equal(400, tiles.Frame.Height);
    }

    [Fact]
    public void ASurfaceRootArrangedInTheSlotItAskedForStillGrowsInAWiderMeasure()
    {
        // A parent that measures wider than it arranges (MAUI's FlexLayout: measured at its width, arranged at the child's):
        // the slot holds what the root asked for, so the wider constraint is kept and the root can ask for more.
        var box = new SkUiBox { WidthRequest = 150, HeightRequest = 20, HorizontalOptions = LayoutOptions.Start };
        var root = new SkUiVerticalStackLayout { Children = { box } };
        using var surface = new SkUiTestSurface(root, 400, 100);
        IView view = root;
        view.Measure(400, 100);
        view.Arrange(new Rect(0, 0, 150, 100));
        surface.Frame();

        box.WidthRequest = 250;
        view.Arrange(new Rect(0, 0, 150, 100));

        Assert.Equal(250, view.DesiredSize.Width);
    }

    [Fact]
    public void ZeroSizedRootCanRenderAfterLayoutInvalidation()
    {
        var root = new SkUiBox();
        var queue = new Queue<Action>();
        var presents = 0;
        using var renderer = new SkUiFrameRenderer(root, queue.Enqueue, () => presents++, () => { });
        renderer.RequestFrame();
        queue.Dequeue()();
        Assert.Equal(0, presents);
        Assert.Empty(queue);
        SkUiTestHelpers.Arrange(root, 40, 40);
        Assert.Single(queue);
        queue.Dequeue()();
        Assert.Equal(1, presents);
    }

    private sealed class InvalidatingPaintProbe : SkUiBox
    {
        public InvalidatingPaintProbe() =>
            SetPaintOverlay(_ =>
            {
                if (Color == Colors.Red)
                {
                    Color = Colors.Blue;
                    InvalidatePaint();
                }
            });
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(20, 0)]
    public void NestedMarginedTransformedLayoutRemapsCapturedPointer(double movement, int expectedTaps)
    {
        var child = new SkUiBox
        {
            WidthRequest = 40, HeightRequest = 40, Margin = new Thickness(10, 15, 0, 0),
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start
        };
        var layout = new SkUiLayout
        {
            WidthRequest = 120, HeightRequest = 100, Margin = new Thickness(30, 40, 0, 0),
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
            AnchorX = 0, AnchorY = 0, TranslationX = 100, TranslationY = 10, Scale = 2, Rotation = 90
        };
        layout.Children.Add(child);
        var host = new SkUiContentView { Content = layout };
        SkUiTestHelpers.Arrange(host, 400, 400);
        Assert.Equal(new Rect(30, 40, 120, 100), layout.Frame);
        Assert.Equal(new Rect(10, 15, 40, 40), child.Frame);
        var taps = new List<Point>();
        child.Tapped += (_, args) => taps.Add(args.Position);

        Assert.True(host.Touch(new(7, SkUiTouchAction.Pressed, new Point(60, 110))));
        Assert.True(host.Touch(new(7, SkUiTouchAction.Moved, new Point(60, 110 + 2 * movement))));
        Assert.True(host.Touch(new(7, SkUiTouchAction.Released, new Point(60, 110))));

        Assert.Equal(expectedTaps, taps.Count);
        if (expectedTaps > 0)
        {
            Assert.Equal(20, taps[0].X, 3);
            Assert.Equal(20, taps[0].Y, 3);
        }
    }

    [Fact]
    public void InvisibleNodeIsCollapsedAndPassesInputToVisibleSibling()
    {
        var bottom = new SkUiBox { Color = Colors.Red };
        var top = new SkUiBox { Color = Colors.Blue, IsVisible = false };
        var layout = new SkUiLayout();
        layout.Children.Add(bottom);
        layout.Children.Add(top);
        var taps = 0;
        bottom.Tapped += (_, _) => taps++;
        top.Tapped += (_, _) => throw new InvalidOperationException("Invisible node received a tap.");
        SkUiTestHelpers.Arrange(layout, 100, 100);
        Assert.Equal(Visibility.Collapsed, ((IView)top).Visibility);
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        layout.Paint(canvas);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 10));
        Tap(layout, new Point(10, 10));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void DefaultMaximumSizesAreUnboundedAndMeasureFiniteContent()
    {
        IView node = new SkUiBox();
        Assert.Equal(double.PositiveInfinity, node.MaximumWidth);
        Assert.Equal(double.PositiveInfinity, node.MaximumHeight);
        Assert.Equal(new Size(40, 40), node.Measure(double.PositiveInfinity, double.PositiveInfinity)); // MAUI's BoxView size
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ExplicitNaNMaximumDoesNotReachContentMeasure(bool unsetWidth, bool unsetHeight)
    {
        var node = new LayoutProbe
        {
            MaximumWidthRequest = unsetWidth ? double.NaN : 80,
            MaximumHeightRequest = unsetHeight ? double.NaN : 90
        };
        Assert.Equal(new Size(40, 40), ((IView)node).Measure(100, 120));
        Assert.Equal(new Size(unsetWidth ? 100 : 80, unsetHeight ? 120 : 90), node.LastConstraint);
    }

    [Fact]
    public void EllipseCornerUsesArrangedBoundsForTaps()
    {
        var ellipse = new SkUiEllipse();
        var host = new SkUiContentView { Content = ellipse };
        SkUiTestHelpers.Arrange(host, 100, 100);
        var taps = 0;
        ellipse.Tapped += (_, _) => taps++;
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        host.Paint(canvas);
        Assert.Equal(0, bitmap.GetPixel(1, 1).Alpha);
        Tap(host, new Point(1, 1));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void RestartAfterStopAllUsesExistingMonotonicTimeline()
    {
        var clock = new SkUiAnimationClock();
        clock.Start(_ => { }, TimeSpan.FromSeconds(10));
        clock.Tick(TimeSpan.FromSeconds(5));
        clock.StopAll();
        var value = -1d;
        using var animation = clock.Start(progress => value = progress, TimeSpan.FromSeconds(2));
        Assert.Equal(0, value);
        clock.Tick(TimeSpan.FromSeconds(6));
        Assert.Equal(0.5, value);
        clock.Tick(TimeSpan.FromSeconds(7));
        Assert.Equal(1, value);
        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void PrimitivesPaintEllipseAndLineGeometry()
    {
        var ellipse = new SkUiEllipse { Fill = Colors.Blue, WidthRequest = 40, HeightRequest = 40 };
        SkUiTestHelpers.Arrange(ellipse, 40, 40);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        ellipse.Paint(canvas);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(20, 20));
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);

        var line = new SkUiLine(0, 0, 36, 36) { Stroke = Colors.Red, StrokeThickness = 4 };
        SkUiTestHelpers.Arrange(line, 40, 40);
        canvas.Clear(SKColors.Transparent);
        line.Paint(canvas);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 20));
        Assert.Equal(0, bitmap.GetPixel(30, 10).Alpha);
    }

    [Fact]
    public void PaintRespectsZOrderOpacityAndRestoresCanvasState()
    {
        var layout = new SkUiLayout();
        layout.Children.Add(new SkUiBox { Color = Colors.Blue, Opacity = 0.5, ZIndex = 2 });
        layout.Children.Add(new SkUiBox { Color = Colors.Red });
        SkUiTestHelpers.Arrange(layout, 40, 40);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        var matrix = canvas.TotalMatrix;
        var saves = canvas.SaveCount;
        layout.Paint(canvas);
        var pixel = bitmap.GetPixel(20, 20);
        Assert.InRange(pixel.Red, (byte)127, (byte)128);
        Assert.InRange(pixel.Blue, (byte)127, (byte)128);
        Assert.Equal(255, pixel.Alpha);
        Assert.Equal(matrix, canvas.TotalMatrix);
        Assert.Equal(saves, canvas.SaveCount);
    }

    [Fact]
    public void PaintLayersAreOrderedAndInvisibleNodesDoNotPaint()
    {
        var calls = new List<string>();
        var probe = new PaintProbe(calls);
        SkUiTestHelpers.Arrange(probe, 40, 40);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        probe.Paint(canvas);
        Assert.Equal(["background", "content", "overlay"], calls);
        calls.Clear();
        probe.IsVisible = false;
        probe.Paint(canvas);
        Assert.Empty(calls);
    }

    [Fact]
    public void PaintDelegatesReplaceDefaultBackgroundAndOverlay()
    {
        var calls = new List<string>();
        var probe = new PaintProbe(calls);
        probe.SetPaintBackground(_ => calls.Add("delegate-background"));
        probe.SetPaintOverlay(_ => calls.Add("delegate-overlay"));
        SkUiTestHelpers.Arrange(probe, 40, 40);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        probe.Paint(canvas);
        Assert.Equal(["delegate-background", "content", "delegate-overlay"], calls);
    }

    [Fact]
    public void PaintVirtualBackgroundRunsWhenDelegateUnsetAndNoOverlayWithoutADelegate()
    {
        var calls = new List<string>();
        var probe = new VirtualPaintProbe(calls);
        SkUiTestHelpers.Arrange(probe, 40, 40);
        using var bitmap = new SKBitmap(40, 40);
        using var canvas = new SKCanvas(bitmap);
        probe.Paint(canvas);
        Assert.Equal(["virtual-background", "content"], calls);
    }

    [Fact]
    public void DirtyChildRemeasuresWithoutRemeasuringCleanSibling()
    {
        var first = new LayoutProbe();
        var second = new LayoutProbe();
        var layout = new SkUiLayout();
        layout.Children.Add(first);
        layout.Children.Add(second);
        var host = new SkUiContentView { Content = layout };
        SkUiTestHelpers.Arrange(host, 100, 100);
        SkUiTestHelpers.Arrange(host, 100, 100);
        Assert.Equal(1, first.Measures);
        Assert.Equal(1, first.Arranges);
        Assert.Equal(1, second.Measures);
        first.WidthRequest = 30;
        SkUiTestHelpers.Arrange(host, 100, 100);
        Assert.Equal(2, first.Measures);
        Assert.Equal(1, second.Measures);
        Assert.Equal(30, first.Width);
    }

    [Fact]
    public void ShowingAContainerAgainDoesNotRerecordItsChildren()
    {
        // MAUI invalidates the measure of every descendant whose effective visibility changes; their size and drawing stay
        // valid. A nested layout covers descendants below the first level.
        var first = new SkUiBox { Color = Colors.Red, HeightRequest = 20 };
        var second = new SkUiBox { Color = Colors.Blue, HeightRequest = 20 };
        var inner = new SkUiVerticalStackLayout { Children = { first, second } };
        var stack = new SkUiVerticalStackLayout { Children = { inner } };
        var host = new SkUiContentView { Content = stack };
        using var surface = new SkUiTestSurface(host, 100, 100);
        surface.Frame(0);
        stack.IsVisible = false;
        var bitmap = surface.Frame(1);
        Assert.Equal(0, bitmap.GetPixel(50, 10).Alpha);
        var stackPaints = 0;
        var descendantPaints = 0;
        stack.PaintInvalidated += (_, _) => stackPaints++;
        inner.PaintInvalidated += (_, _) => descendantPaints++;
        first.PaintInvalidated += (_, _) => descendantPaints++;
        second.PaintInvalidated += (_, _) => descendantPaints++;
        var recorded = surface.RecordedPictures;

        stack.IsVisible = true;
        SkUiTestHelpers.Arrange(host, 100, 100);
        bitmap = surface.Frame(2);

        // The shown view's own IsVisible change still invalidates it (MAUI raises OnPropertyChanged before it updates the
        // effective visibility); only what it holds keeps its recording.
        Assert.Equal(1, stackPaints);
        Assert.Equal(0, descendantPaints);
        Assert.Equal(1, surface.RecordedPictures - recorded);
        Assert.Equal(new Rect(0, 20, 100, 20), second.Frame);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(50, 10));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(50, 30));
        stack.IsVisible = false;
        stack.IsVisible = true;
        second.HeightRequest = 30; // a change of its own still lays out and records
        SkUiTestHelpers.Arrange(host, 100, 100);
        bitmap = surface.Frame(3);
        Assert.Equal(30, second.Height);
        Assert.True(descendantPaints > 0);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(50, 45));
    }

    [Fact]
    public void ContainerMeasuredWhileHiddenMeasuresItsChildrenOnceShown()
    {
        // Measured while an ancestor hid it, a layout leaves out its (collapsed) children; shown, it takes them again.
        var child = new SkUiBox { Color = Colors.Red, HeightRequest = 20 };
        var stack = new SkUiVerticalStackLayout { Children = { child } };
        var container = new SkUiContentView { Content = stack, IsVisible = false };
        var host = new SkUiGrid { Children = { container } };
        SkUiTestHelpers.Arrange(host, 100, 100);
        Assert.Equal(0, ((IView)stack).Measure(100, double.PositiveInfinity).Height);

        container.IsVisible = true;

        Assert.Equal(20, ((IView)stack).Measure(100, double.PositiveInfinity).Height);
    }

    [Fact]
    public void TransformAnimationDoesNotRemeasureOrRearrange()
    {
        var child = new LayoutProbe();
        var host = new SkUiContentView { Content = child };
        using var surface = new SkUiTestSurface(host, 100, 100);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        var invalidations = 0;
        host.PaintInvalidated += (_, _) => invalidations++;
        using var animation = child.AnimationClock.Start(progress => child.TranslationX = 20 * progress, TimeSpan.FromSeconds(1));
        child.AnimationClock.Tick(TimeSpan.FromMilliseconds(500));
        SkUiTestHelpers.Arrange(host, 100, 100);
        surface.Frame();
        Assert.Equal(10, child.TranslationX);
        Assert.Equal(1, child.Measures);
        Assert.Equal(1, child.Arranges);
        Assert.True(invalidations > 0);
        // Transform changes are composite-time: nothing is re-recorded.
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Same(host.AnimationClock, child.AnimationClock);
    }

    [Fact]
    public void UpdateBatchesCoalesceAndSizeChangePropagates()
    {
        var child = new SkUiBox();
        var host = new SkUiContentView { Content = child };
        SkUiTestHelpers.Arrange(host, 100, 100);
        var invalidations = 0;
        host.LayoutInvalidated += (_, _) => invalidations++;
        child.StartUpdating();
        child.StartUpdating();
        child.Color = Colors.Red;
        child.WidthRequest = 30;
        child.EndUpdating();
        Assert.Equal(0, invalidations);
        child.EndUpdating();
        Assert.Equal(1, invalidations);
        SkUiTestHelpers.Arrange(host, 100, 100);
        Assert.Equal(30, child.Width);
        Assert.Throws<InvalidOperationException>(child.EndUpdating);
    }

    [Fact]
    public void OwnershipRejectsDuplicatesAndCyclesAndInheritsBindingContext()
    {
        var context = new object();
        var child = new SkUiBox();
        var layout = new SkUiLayout { BindingContext = context };
        layout.Children.Add(child);
        Assert.Same(layout, child.Parent);
        Assert.Same(context, child.BindingContext);
        Assert.Throws<InvalidOperationException>(() => layout.Children.Add(child));
        Assert.Throws<InvalidOperationException>(() => layout.Children.Add(layout));
        var host = new SkUiContentView { Content = layout };
        Assert.Throws<InvalidOperationException>(() => layout.Children.Add(host));
        layout.Children.Remove(child);
        Assert.Null(child.Parent);
        Assert.Null(child.BindingContext);
        host.Content = child;
        Assert.Null(layout.Parent);
        Assert.Same(host, child.Parent);
    }

    [Theory]
    [InlineData(false, true, false, 1)]
    [InlineData(true, false, false, 1)]
    [InlineData(false, false, true, 0)]
    public void PassiveTransparentAndDisabledNodesFollowHitRules(bool transparent, bool passive, bool disabled, int expectedTaps)
    {
        var bottom = new SkUiBox();
        var top = new SkUiEllipse { InputTransparent = transparent, IsEnabled = !disabled };
        var layout = new SkUiLayout();
        layout.Children.Add(bottom);
        layout.Children.Add(top);
        var taps = 0;
        bottom.Tapped += (_, _) => taps++;
        if (!passive)
            top.Tapped += (_, _) => throw new InvalidOperationException("Top view must not receive a tap.");
        SkUiTestHelpers.Arrange(layout, 100, 100);
        Tap(layout, new Point(1, 1));
        Assert.Equal(expectedTaps, taps);
    }

    [Fact]
    public void TransformedPrimitivePaintAndHitCoordinatesAgree()
    {
        var box = new SkUiBox
        {
            Color = Colors.Red, WidthRequest = 20, HeightRequest = 20,
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
            TranslationX = 30, TranslationY = 20, Scale = 2, Rotation = 90
        };
        var host = new SkUiContentView { Content = box };
        SkUiTestHelpers.Arrange(host, 100, 100);
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        host.Paint(canvas);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(40, 30));
        Assert.Equal(0, bitmap.GetPixel(5, 5).Alpha);
        Point? tappedAt = null;
        box.Tapped += (_, args) => tappedAt = args.Position;
        Tap(host, new Point(40, 30));
        Assert.NotNull(tappedAt);
        Assert.Equal(10, tappedAt.Value.X, 3);
        Assert.Equal(10, tappedAt.Value.Y, 3);
    }

    [Theory]
    [InlineData(SkUiTouchAction.Moved)]
    [InlineData(SkUiTouchAction.Cancelled)]
    public void MovementAndCancellationSuppressTaps(SkUiTouchAction action)
    {
        var child = new SkUiBox();
        var host = new SkUiContentView { Content = child };
        SkUiTestHelpers.Arrange(host, 100, 100);
        var taps = 0;
        child.Tapped += (_, _) => taps++;
        Assert.True(host.Touch(new(1, SkUiTouchAction.Pressed, new Point(10, 10))));
        Assert.False(host.Touch(new(2, SkUiTouchAction.Released, new Point(10, 10))));
        Assert.True(host.Touch(new(1, action, new Point(80, 80))));
        host.Touch(new(1, SkUiTouchAction.Released, new Point(10, 10)));
        Assert.Equal(0, taps);
        Tap(host, new Point(10, 10));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void RemovingCapturedChildCancelsItsTap()
    {
        var child = new SkUiBox();
        var layout = new SkUiLayout();
        layout.Children.Add(child);
        SkUiTestHelpers.Arrange(layout, 100, 100);
        var taps = 0;
        child.Tapped += (_, _) => taps++;
        layout.Touch(new(1, SkUiTouchAction.Pressed, new Point(10, 10)));
        layout.Children.Remove(child);
        child.Touch(new(1, SkUiTouchAction.Released, new Point(10, 10)));
        Assert.Equal(0, taps);
    }

    [Fact]
    public void DisablingContainerDuringCaptureCancelsTap()
    {
        var child = new SkUiBox();
        var host = new SkUiContentView { Content = child };
        SkUiTestHelpers.Arrange(host, 100, 100);
        var taps = 0;
        child.Tapped += (_, _) => taps++;
        host.Touch(new(1, SkUiTouchAction.Pressed, new Point(10, 10)));
        host.IsEnabled = false;
        host.Touch(new(1, SkUiTouchAction.Released, new Point(10, 10)));
        Assert.Equal(0, taps);
        host.IsEnabled = true;
        Tap(host, new Point(10, 10));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void AnimationTickDoesNotAdvanceAnimationsStartedDuringSameTick()
    {
        var clock = new SkUiAnimationClock();
        var secondApplies = 0;
        clock.Start(progress =>
        {
            if (progress >= 0.5 && secondApplies == 0)
                clock.Start(_ => secondApplies++, TimeSpan.FromSeconds(1));
        }, TimeSpan.FromSeconds(1));
        clock.Tick(TimeSpan.FromMilliseconds(500));
        // Start already invoked apply(0) once; the same Tick must not invoke it again.
        Assert.Equal(1, secondApplies);
        clock.Tick(TimeSpan.FromMilliseconds(750));
        Assert.Equal(2, secondApplies);
    }

    [Fact]
    public void AnimationRepeatCancellationAndMonotonicTimeAreDeterministic()
    {
        var clock = new SkUiAnimationClock();
        var transitions = 0;
        var value = 0d;
        clock.RunningChanged += (_, _) => transitions++;
        var animation = clock.Start(progress => value = progress, TimeSpan.FromSeconds(1), repeat: true);
        clock.Tick(TimeSpan.FromMilliseconds(1250));
        Assert.Equal(0.25, value);
        Assert.True(clock.IsRunning);
        animation.Dispose();
        animation.Dispose();
        Assert.False(clock.IsRunning);
        Assert.Equal(2, transitions);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Tick(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Start(_ => { }, TimeSpan.Zero));
    }

    private static void Tap(ISkUiView view, Point point)
    {
        Assert.True(view.Touch(new(1, SkUiTouchAction.Pressed, point)));
        Assert.True(view.Touch(new(1, SkUiTouchAction.Released, point)));
    }

    private sealed class LayoutProbe : SkUiBox
    {
        public int Measures { get; private set; }
        public int Arranges { get; private set; }
        public Size LastConstraint { get; private set; }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            Measures++;
            LastConstraint = new Size(widthConstraint, heightConstraint);
            return base.MeasureContent(widthConstraint, heightConstraint);
        }

        protected override void ArrangeContent(Size size) => Arranges++;
    }

    private sealed class PaintProbe : SkUiView
    {
        public PaintProbe(List<string> calls)
        {
            SetPaintBackground(_ => calls.Add("background"));
            SetPaintOverlay(_ => calls.Add("overlay"));
            _calls = calls;
        }

        private readonly List<string> _calls;
        protected override void OnPaintContent(SKCanvas canvas) => _calls.Add("content");
    }

    private sealed class VirtualPaintProbe : SkUiView
    {
        public VirtualPaintProbe(List<string> calls) => _calls = calls;
        private readonly List<string> _calls;
        protected override void OnPaintBackground(SKCanvas canvas) => _calls.Add("virtual-background");
        protected override void OnPaintContent(SKCanvas canvas) => _calls.Add("content");
    }

    [Fact]
    public void HostedPrimitivesPaintAndReceiveTapsWithoutHandlers()
    {
        var box = new SkUiBox { Color = Colors.Red, WidthRequest = 40, HeightRequest = 30, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
        var layout = new SkUiLayout();
        layout.Children.Add(box);
        var host = new SkUiContentView { Content = layout };
        IView root = host;
        root.Measure(100, 100);
        root.Arrange(new Rect(0, 0, 100, 100));
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        host.Paint(canvas);

        Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 10));
        Assert.Equal(0, bitmap.GetPixel(60, 60).Alpha);
        var taps = 0;
        box.Tapped += (_, _) => taps++;
        Assert.True(host.Touch(new(1, SkUiTouchAction.Pressed, new Point(10, 10))));
        Assert.True(host.Touch(new(1, SkUiTouchAction.Released, new Point(10, 10))));
        Assert.Equal(1, taps);
        Assert.Null(box.Handler);
        Assert.Null(layout.Handler);
    }

    [Fact]
    public void AnimationTicksDeterministicallyAndStopsAtCompletion()
    {
        var clock = new SkUiAnimationClock();
        var value = -1d;
        using var animation = clock.Start(progress => value = progress, TimeSpan.FromSeconds(1));
        Assert.Equal(0, value);
        Assert.True(clock.IsRunning);
        clock.Tick(TimeSpan.FromMilliseconds(500));
        Assert.Equal(0.5, value);
        clock.Tick(TimeSpan.FromSeconds(1));
        Assert.Equal(1, value);
        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void HandlerlessViewMeasuresAndArrangesWithMarginsAndAlignment()
    {
        var node = new SkUiView
        {
            WidthRequest = 80,
            HeightRequest = 40,
            Margin = new Thickness(10),
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        IView view = node;

        Assert.Equal(new Size(100, 60), view.Measure(200, 100));
        view.Arrange(new Rect(0, 0, 200, 100));

        Assert.Equal(new Rect(60, 30, 80, 40), view.Frame);
        Assert.Null(node.Handler);
    }
}
public class GpuWarmUpTests
{
    [Fact]
    public void EveryWarmUpStepDrawsOnAnyCanvas()
    {
        // The GPU surfaces run these on an offscreen GPU surface between frames; a raster canvas checks the drawing itself.
        using var bitmap = new SKBitmap(128, 128);
        using var canvas = new SKCanvas(bitmap);
        for (var step = 0; step < Rendering.SkUiGpuWarmUp.StepCount; step++)
        {
            Rendering.SkUiGpuWarmUp.Draw(canvas, step);
            Assert.Equal(1, canvas.SaveCount);
        }
        Assert.True(new Rendering.SkUiGpuWarmUp() is { IsDone: false });
    }

    [Fact]
    public void AStepWaitsBehindAChangeAndForTheIdleDelayAfterIt()
    {
        var box = new SkUiBox { Color = Colors.Red };
        using var surface = new SkUiTestSurface(box, 40, 40);
        var warmUp = new Rendering.SkUiGpuWarmUp();
        Assert.False(DueAfterFrame(0, requested: false));
        Assert.False(DueAfterFrame(900, requested: true)); // not idle for long enough
        Assert.True(DueAfterFrame(1000, requested: true));
        Assert.True(DueAfterFrame(1016, requested: true)); // the warm-up's own frames don't count: step after step

        // The user's change is drawn by the frame requested for the next step: that frame is shown at once, without a step...
        box.Color = Colors.Blue;
        Assert.False(DueAfterFrame(1032, requested: true));
        Assert.Equal(SKColors.Blue, surface.Bitmap.GetPixel(20, 20));
        // ... and the steps left wait until the surface is idle again.
        Assert.False(DueAfterFrame(1048, requested: true));
        Assert.False(DueAfterFrame(2000, requested: true));
        Assert.True(DueAfterFrame(2032, requested: true));

        // A surface that was resized or created again notes a frame before it draws: that frame brings no commit, and still no step.
        warmUp.NoteFrame(TimeSpan.FromMilliseconds(2040));
        Assert.False(DueAfterFrame(2048, requested: true));

        // A change committed while the frame was drawn: the next frame shows it, and a step now would hold that up.
        surface.Frame(TimeSpan.FromMilliseconds(3048));
        box.Color = Colors.Green;
        surface.Renderer.PresentFrame();
        Assert.False(warmUp.IsDueAfterFrame(surface.Renderer.Compositor, requested: true, TimeSpan.FromMilliseconds(3048)));

        bool DueAfterFrame(int milliseconds, bool requested)
        {
            var now = TimeSpan.FromMilliseconds(milliseconds);
            surface.Frame(now);
            return warmUp.IsDueAfterFrame(surface.Renderer.Compositor, requested, now);
        }
    }

    [Fact]
    public async Task AStepWaitsForTheIdleDelayAfterAMotion()
    {
        var box = new SkUiBox { Color = Colors.Red };
        using var surface = new SkUiTestSurface(box, 40, 40);
        var warmUp = new Rendering.SkUiGpuWarmUp();
        Assert.False(DueAfterFrame(0));
        Assert.True(DueAfterFrame(1000));

        // No commits while it runs, and the frames were all requested for the warm-up as well.
        var fade = box.AnimateAsync(SkUiAnimatableProperty.Opacity, 0, 2000);
        for (var time = 1016; time <= 3000; time += 16)
            Assert.False(DueAfterFrame(time));
        Assert.False(DueAfterFrame(3100)); // the last frame, drawn at the end value
        Assert.True(await fade.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(DueAfterFrame(3900));

        bool DueAfterFrame(int milliseconds)
        {
            var now = TimeSpan.FromMilliseconds(milliseconds);
            surface.Frame(now);
            return warmUp.IsDueAfterFrame(surface.Renderer.Compositor, requested: true, now);
        }
    }
}
