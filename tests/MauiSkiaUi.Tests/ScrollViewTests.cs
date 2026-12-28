using System.Collections.ObjectModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;
using SkiaSharp;

namespace MauiSkiaUi.Tests;

public class ScrollViewTests
{
    [Theory]
    [InlineData(ScrollOrientation.Vertical, 0, 40)]
    [InlineData(ScrollOrientation.Horizontal, 40, 0)]
    [InlineData(ScrollOrientation.Both, 0, 40)]
    public void WheelScrollsDocumentedAxisPerOrientation(ScrollOrientation orientation, double expectedX, double expectedY)
    {
        var scroll = new SkUiScrollView { Content = new SkUiBox { WidthRequest = 400, HeightRequest = 400 }, Orientation = orientation };
        SkUiTestHelpers.Arrange(scroll, 100, 100);
        scroll.Touch(new(1, SkUiTouchAction.Wheel, new Point(50, 50), WheelDelta: -40));
        Assert.Equal(expectedX, scroll.ScrollX);
        Assert.Equal(expectedY, scroll.ScrollY);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnanimatedScrollToAnElementOutsideTheRangeLeavesLaterLayoutsAlone(bool pastTheEnd)
    {
        // Centering the first element (before the start) or the last one at the start (past the end) is clamped, and nothing
        // grows: a later layout (content inserted above or appended) must not resolve the old request again.
        var stack = new SkUiVerticalStackLayout();
        for (var i = 0; i < 30; i++)
            stack.Add(new SkUiBox { HeightRequest = 100 });
        var target = (View)stack[pastTheEnd ? 29 : 0];
        var scroll = new SkUiScrollView { Content = stack };
        SkUiTestHelpers.Arrange(scroll, 300, 500);

        _ = scroll.ScrollToAsync(target, pastTheEnd ? ScrollToPosition.Start : ScrollToPosition.Center, animated: false);
        var offset = scroll.ScrollY;
        Assert.Equal(pastTheEnd ? 2500 : 0, offset);
        SkUiTestHelpers.Arrange(scroll, 300, 500);
        if (pastTheEnd)
            stack.Add(new SkUiBox { HeightRequest = 2000 });
        else
            stack.Insert(0, new SkUiBox { HeightRequest = 2000 });
        SkUiTestHelpers.Arrange(scroll, 300, 500);
        Assert.Equal(offset, scroll.ScrollY);
    }

    [Fact]
    public async Task AsyncScrollCompletesOnRenderThreadAndDisablingCancelsMotion()
    {
        var scroll = new SkUiScrollView { Content = new SkUiBox { HeightRequest = 500 } };
        using var surface = new SkUiTestSurface(scroll, 100, 100);
        surface.Frame(0);
        var completed = scroll.ScrollToAsync(0, 200);
        Assert.True(scroll.IsMotionRunning);
        surface.Frame(1000);
        surface.Frame(1400);
        await completed;
        Assert.Equal(200, scroll.ScrollY);
        Assert.False(scroll.IsMotionRunning);
        var cancelled = scroll.ScrollToAsync(0, 300);
        scroll.IsEnabled = false;
        Assert.False(scroll.IsMotionRunning);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
    }

    [Theory]
    [InlineData(double.NaN, 0, "horizontalOffset")]
    [InlineData(0, double.PositiveInfinity, "verticalOffset")]
    [InlineData(double.NegativeInfinity, double.NaN, "horizontalOffset")]
    public void ScrollOffsetValidationNamesTheInvalidArgument(double x, double y, string paramName)
    {
        var scroll = new SkUiScrollView { Content = new SkUiBox { WidthRequest = 400, HeightRequest = 400 } };
        SkUiTestHelpers.Arrange(scroll, 100, 100);
        var sync = Assert.Throws<ArgumentOutOfRangeException>(() => scroll.ScrollTo(x, y));
        Assert.Equal(paramName, sync.ParamName);
        var async = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = scroll.ScrollToAsync(x, y); });
        Assert.Equal(paramName, async.ParamName);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ScrolledCompositionMatchesFullPixelGolden(int density)
    {
        var grid = new SkUiGrid { RowDefinitions = [new(new GridLength(8)), new(new GridLength(8))] };
        grid.Children.Add(new SkUiBox { Color = Colors.Red });
        var blue = new SkUiBox { Color = Colors.Blue };
        Grid.SetRow(blue, 1);
        grid.Children.Add(blue);
        // Scroll bars would cover most of this 8 DIP viewport.
        var scroll = new SkUiScrollView { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Never };
        SkUiTestHelpers.Arrange(scroll, 8, 8);
        scroll.ScrollTo(0, 4);
        using var bitmap = new SKBitmap(8 * density, 8 * density);
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(density);
        scroll.Paint(canvas);
        for (var row = 0; row < bitmap.Height; row++)
            for (var column = 0; column < bitmap.Width; column++)
                Assert.Equal(row < 4 * density ? SKColors.Red : SKColors.Blue, bitmap.GetPixel(column, row));
    }

    [Fact]
    public void ContentSpinRunsOnRenderThreadWithoutReRecording()
    {
        var indicator = new SkUiActivityIndicator { IsRunning = true, WidthRequest = 36, HeightRequest = 36 };
        var scroll = new SkUiScrollView { Content = indicator };
        using var surface = new SkUiTestSurface(scroll, 40, 40);
        surface.Frame(0);
        var recorded = surface.RecordedPictures;
        Assert.True(surface.NeedsFrame);

        surface.Frame(250);
        surface.Frame(500);
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.True(surface.NeedsFrame);

        indicator.IsRunning = false;
        surface.Frame(750);
        Assert.False(surface.NeedsFrame);
    }

    [Fact]
    public void OffsetOnlyScrollNeverReRecordsAndContentChangeReRecordsOnlyThatNode()
    {
        var grid = new SkUiGrid { RowDefinitions = [new(new GridLength(8)), new(new GridLength(8))] };
        var red = new SkUiBox { Color = Colors.Red };
        var blue = new SkUiBox { Color = Colors.Blue };
        Grid.SetRow(blue, 1);
        grid.Children.Add(red);
        grid.Children.Add(blue);
        var scroll = new SkUiScrollView { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Never };
        using var surface = new SkUiTestSurface(scroll, 8, 8);

        var bitmap = surface.Frame();
        var recorded = surface.RecordedPictures;
        Assert.Equal(SKColors.Red, bitmap.GetPixel(4, 2));

        scroll.ScrollTo(0, 4);
        bitmap = surface.Frame();
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(4, 2));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(4, 6));

        red.Color = Colors.Lime;
        scroll.ScrollTo(0, 0);
        bitmap = surface.Frame();
        Assert.Equal(recorded + 1, surface.RecordedPictures);
        Assert.Equal(SKColors.Lime, bitmap.GetPixel(4, 2));
    }

    [Fact]
    public void ScrollFillsFullViewportWhenExtentNarrowerThanViewport()
    {
        // Measure with a narrow constraint (extent stays narrow), then arrange into a wider viewport.
        // Arrange expands content via max(extent, viewport).
        var grid = new SkUiGrid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)],
            RowDefinitions = [new(new GridLength(40))],
        };
        var left = new SkUiBox { Color = Colors.Red };
        var right = new SkUiBox { Color = Colors.Blue };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        var scroll = new SkUiScrollView { Content = grid };
        // Hosted: a surface root arranged wider than it was measured is measured again at the arranged size.
        _ = new SkUiContentView { Content = scroll };
        ((IView)scroll).Measure(40, 40);
        ((IView)scroll).Arrange(new Rect(0, 0, 100, 40));
        Assert.True(scroll.ContentSize.Width <= 40);

        using var bitmap = new SKBitmap(100, 40);
        using var canvas = new SKCanvas(bitmap);
        scroll.Paint(canvas);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 20));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(80, 20));
    }

    [Fact]
    public void LongOffsetScrollReplaysRetainedNodesAndCullsOffscreen()
    {
        var column = new SkUiVerticalStackLayout();
        for (var i = 0; i < 8; i++)
            column.Children.Add(new SkUiBox
            {
                Color = i % 2 == 0 ? Colors.Red : Colors.Blue,
                HeightRequest = 50,
                WidthRequest = 40,
            });
        var scroll = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(scroll, 40, 50);
        surface.Frame();
        var recorded = surface.RecordedPictures;

        scroll.ScrollTo(0, 40);
        surface.Frame();
        scroll.ScrollTo(0, 200);
        var bitmap = surface.Frame();
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 25));
    }

    [Fact]
    public void ScrollTapReRecordsOnlyTheButton()
    {
        var button = new SkUiButton { Text = "Go", WidthRequest = 80, HeightRequest = 40 };
        var clicks = 0;
        button.Clicked += (_, _) => clicks++;
        var scroll = new SkUiScrollView { Content = button };
        using var surface = new SkUiTestSurface(scroll, 100, 80);
        surface.Frame();
        var recorded = surface.RecordedPictures;

        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(20, 20), TimeSpan.Zero)));
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Released, new Point(20, 20), TimeSpan.FromMilliseconds(20))));
        surface.Frame();
        Assert.Equal(1, clicks);
        Assert.InRange(surface.RecordedPictures - recorded, 1, 2);
    }

    // An animated scroll to where the content already is (a focused field kept above the keyboard, which iPadOS reports again
    // as it swaps its shortcut bar for the full keyboard) must not run a motion: a press during one stops it and is taken by the
    // scroll, so the tap on the button under the finger was lost.
    [Theory]
    [InlineData(2000)] // the content overflows, at the start
    [InlineData(40)] // nothing to scroll
    public void AnimatedScrollToWhereTheContentIsLetsATapThrough(double contentHeight)
    {
        var button = new SkUiButton { Text = "Go", WidthRequest = 80, HeightRequest = 40 };
        var clicks = 0;
        button.Clicked += (_, _) => clicks++;
        var scroll = new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Children = { button, new SkUiBox { HeightRequest = contentHeight - 40 } } }
        };
        using var surface = new SkUiTestSurface(scroll, 100, 80);
        surface.Frame(0);

        var reveal = scroll.ScrollToAsync(button, ScrollToPosition.MakeVisible, animated: true);
        var offset = scroll.ScrollToAsync(0, 0, animated: true);

        Assert.False(scroll.IsMotionRunning);
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(20, 20), TimeSpan.FromMilliseconds(10))));
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Released, new Point(20, 20), TimeSpan.FromMilliseconds(30))));
        Assert.Equal(1, clicks);
        // Done at once, not cancelled by the press
        Assert.True(reveal.IsCompletedSuccessfully);
        Assert.True(offset.IsCompletedSuccessfully);
        Assert.Equal(0, scroll.ScrollY);
    }

    [Fact]
    public void ScrollTapCommandMutationReRecordsContent()
    {
        var button = new SkUiButton { Text = "Go", WidthRequest = 80, HeightRequest = 40 };
        button.Clicked += (_, _) => button.Text = "Done";
        var scroll = new SkUiScrollView { Content = button };
        using var surface = new SkUiTestSurface(scroll, 100, 80);
        surface.Frame();
        var recorded = surface.RecordedPictures;

        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(20, 20), TimeSpan.Zero)));
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Released, new Point(20, 20), TimeSpan.FromMilliseconds(20))));
        surface.Frame();
        Assert.Equal("Done", button.Text);
        Assert.True(surface.RecordedPictures > recorded);
    }

    [Fact]
    public void AnimateScrollToRunsOnRenderThreadAndReportsOffsets()
    {
        var box = new SkUiBox { Color = Colors.Red, HeightRequest = 200, WidthRequest = 40 };
        var scroll = new SkUiScrollView { Content = box };
        using var surface = new SkUiTestSurface(scroll, 40, 50);
        surface.Frame(0);
        var scrolled = 0;
        scroll.Scrolled += (_, _) => scrolled++;

        scroll.AnimateScrollTo(0, 100, TimeSpan.FromMilliseconds(100));
        surface.Frame(10);
        surface.Frame(60);
        Assert.InRange(scroll.ScrollY, 1, 99);
        surface.Frame(200);
        Assert.Equal(100, scroll.ScrollY);
        Assert.False(scroll.IsMotionRunning);
        Assert.True(scrolled >= 2);
        box.Color = Colors.Blue;
        Assert.Equal(SKColors.Blue, surface.Frame(210).GetPixel(20, 25));
    }

    [Fact]
    public void AScrollThatWaitedForTheLayoutFinishesInTheFrameThatEndsIt()
    {
        var target = new SkUiBox { HeightRequest = 100 };
        var scroller = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 2000 }, target } } };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 400);
        surface.Frame();
        // A cover not arranged yet: the request waits for the next arrange.
        scroller.KeyboardInset = 100;
        var scroll = scroller.ScrollToAsync(target, ScrollToPosition.MakeVisible, animated: true);
        Assert.False(scroll.IsCompleted);
        surface.Frame(0);
        Assert.True(scroller.IsMotionRunning);
        for (var time = 50; time <= 1000 && scroller.IsMotionRunning; time += 50)
            surface.Frame(time);
        Assert.False(scroller.IsMotionRunning);
        // Not left to a thread pool: what awaits it (the next scroller of a keyboard reveal) goes on with the next frames.
        Assert.True(scroll.IsCompletedSuccessfully);
    }

    [Fact]
    public void PanDoesNotPressChildOrReRecordContent()
    {
        var button = new SkUiButton { Text = "Go", WidthRequest = 80, HeightRequest = 200 };
        var scroll = new SkUiScrollView { Content = button };
        using var surface = new SkUiTestSurface(scroll, 100, 80);
        surface.Frame();
        var recorded = surface.RecordedPictures;

        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(20, 20), TimeSpan.Zero)));
        surface.Frame();
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Moved, new Point(20, -40), TimeSpan.FromMilliseconds(50))));
        surface.Frame();
        Assert.True(scroll.Touch(new(1, SkUiTouchAction.Released, new Point(20, -40), TimeSpan.FromMilliseconds(200))));
        surface.Frame();
        Assert.False(button.IsPressed);
        Assert.Equal(recorded, surface.RecordedPictures);
    }

    [Fact]
    public void ScrollClampsOffsetsAndDoesNotRemeasureContent()
    {
        var child = new MeasureProbe { WidthRequest = 400, HeightRequest = 600 };
        var scroll = new SkUiScrollView { Content = child, Orientation = ScrollOrientation.Both };
        SkUiTestHelpers.Arrange(scroll, 100, 150);
        var count = child.Measures;
        scroll.ScrollTo(900, 900);
        Assert.Equal(300, scroll.ScrollX);
        Assert.Equal(450, scroll.ScrollY);
        // Offset is applied in paint/touch only; arranged frame stays at the content origin.
        Assert.Equal(new Rect(0, 0, 400, 600), child.Frame);
        Assert.Equal(count, child.Measures);
        scroll.ScrollTo(-1, -1);
        Assert.Equal(0, scroll.ScrollY);
        child.HeightRequest = 100;
        SkUiTestHelpers.Arrange(scroll, 100, 150);
        Assert.Equal(0, scroll.ScrollY);
    }

    [Fact]
    public void ScrollPanCancelsButtonAndFlingRunsOnRenderThread()
    {
        var button = new SkUiButton { HeightRequest = 500 };
        var scroll = new SkUiScrollView { Content = button };
        using var surface = new SkUiTestSurface(scroll, 150, 100);
        surface.Frame(0);
        var clicks = 0;
        button.Clicked += (_, _) => clicks++;
        scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(30, 80), TimeSpan.Zero));
        Assert.False(button.IsPressed);
        scroll.Touch(new(1, SkUiTouchAction.Released, new Point(30, 80), TimeSpan.FromMilliseconds(20)));
        Assert.Equal(1, clicks);
        Assert.False(button.IsPressed);
        scroll.Touch(new(2, SkUiTouchAction.Pressed, new Point(30, 80), TimeSpan.FromMilliseconds(100)));
        Assert.False(button.IsPressed);
        scroll.Touch(new(2, SkUiTouchAction.Moved, new Point(30, 20), TimeSpan.FromMilliseconds(150)));
        Assert.False(button.IsPressed);
        Assert.Equal(60, scroll.ScrollY);
        scroll.Touch(new(2, SkUiTouchAction.Released, new Point(30, 20), TimeSpan.FromMilliseconds(160)));
        Assert.True(scroll.IsMotionRunning);
        surface.Frame(1000);
        surface.Frame(1200);
        Assert.True(scroll.ScrollY > 60);
        surface.Frame(9000);
        Assert.False(scroll.IsMotionRunning);
        // The scroll bar fades out on the render thread after the fling.
        surface.Frame(9010);
        surface.Frame(10000);
        var bar = ((ISkUiScrollHost)scroll).Scroller.ScrollBars.Vertical!;
        Assert.Equal(0, bar.Opacity);
        surface.Frame(10010);
        Assert.False(surface.NeedsFrame);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void TouchDuringFlingStopsItWithoutJumpingBack()
    {
        var scroll = new SkUiScrollView { Content = new SkUiBox { HeightRequest = 5000 } };
        using var surface = new SkUiTestSurface(scroll, 100, 100);
        surface.Frame(0);
        scroll.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 90), TimeSpan.Zero));
        scroll.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 60), TimeSpan.FromMilliseconds(10)));
        scroll.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 30), TimeSpan.FromMilliseconds(20)));
        scroll.Touch(new(1, SkUiTouchAction.Released, new Point(50, 30), TimeSpan.FromMilliseconds(25)));
        surface.Frame(100);
        surface.Frame(300);
        var during = scroll.ScrollY;
        Assert.True(during > 60);
        scroll.Touch(new(2, SkUiTouchAction.Pressed, new Point(50, 50), TimeSpan.FromMilliseconds(400)));
        Assert.False(scroll.IsMotionRunning);
        surface.Frame(400);
        surface.Frame(600);
        Assert.Equal(during, scroll.ScrollY, 3);
    }

    /// <summary>Scrollable content whose keyboard, when it closes, leaves nothing to scroll (issue #263).</summary>
    private static (SkUiTestSurface Surface, ISkUiScrollHost Host, SkUiRenderState State, Func<double, Task> ScrollTo, Func<Task> Reveal) KeyboardForm(bool core)
    {
        SkUiTestSurface surface;
        ISkUiScrollHost host;
        SkUiRenderState state;
        Func<double, Task> scrollTo;
        Func<Task> reveal;
        if (core)
        {
            var field = new SkUiCoreBox().SetHeight(40);
            var stack = new SkUiCoreVerticalStackLayout();
            stack.Add(new SkUiCoreBox().SetHeight(330));
            stack.Add(field);
            var scroll = new SkUiCoreScrollView();
            scroll.SetContent(stack);
            surface = new SkUiTestSurface(new SkUiContentView { Content = new SkUiCoreHost().SetContent(scroll) }, 100, 746);
            (host, state) = (scroll, ((ISkUiRenderable)scroll).RenderState);
            scrollTo = y => scroll.ScrollToAsync(0, y);
            reveal = () => scroll.ScrollToAsync(field, ScrollToPosition.MakeVisible);
        }
        else
        {
            var field = new SkUiBox { HeightRequest = 40 };
            var scroll = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 330 }, field } } };
            surface = new SkUiTestSurface(new SkUiContentView { Content = scroll }, 100, 746);
            (host, state) = (scroll, ((ISkUiRenderable)scroll).RenderState);
            scrollTo = y => scroll.ScrollToAsync(0, y);
            reveal = () => scroll.ScrollToAsync(field, ScrollToPosition.MakeVisible, animated: true);
        }
        surface.Frame(0);
        host.KeyboardInset = 450;
        surface.Frame(1);
        return (surface, host, state, scrollTo, reveal);
    }

    [Theory]
    [InlineData(false, 20)]
    [InlineData(false, 100)]
    [InlineData(false, 250)]
    [InlineData(true, 20)]
    [InlineData(true, 100)]
    [InlineData(true, 250)]
    public void ClosingTheKeyboardDuringAnAnimatedRevealLeavesNoOffset(bool core, double closeAt)
    {
        var (surface, host, state, _, reveal) = KeyboardForm(core);
        using var owned = surface;
        var scroll = reveal();
        surface.Frame(2);
        surface.Frame(closeAt);
        Assert.True(host.Scroller.Y > 0);
        var offsets = new List<double>();
        if (host is SkUiScrollView view)
            view.Scrolled += (_, args) => offsets.Add(args.ScrollY);
        else
            ((SkUiCoreScrollView)host).Scrolled += (_, args) => offsets.Add(args.ScrollY);

        host.KeyboardInset = 0; // everything fits again
        for (var time = closeAt + 10; time < closeAt + 500; time += 10)
            surface.Frame(time);

        Assert.Equal(0, host.Scroller.Y);
        Assert.Equal(0, state.Node.Props.ChildrenOffsetY);
        Assert.False(host.Scroller.IsMotionRunning);
        Assert.True(scroll.IsCanceled);
        // The clamp only: the cancelled tween does not go back to where it was first.
        Assert.Equal([0], offsets);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AMotionThatEndedBeforeTheUiHeardOfItLeavesNoOffsetPastTheNewEnd(bool core, bool fling)
    {
        var (surface, host, state, scrollTo, _) = KeyboardForm(core);
        using var owned = surface;
        if (fling)
            Assert.True(host.Scroller.StartFling(new Point(0, 150)));
        else
            _ = scrollTo(60);
        surface.Frame(2);
        surface.Frame(100);
        using var canvas = new SKCanvas(surface.Bitmap);
        // The render thread ends the motion, and its report is still on the way when the layout takes the range away.
        for (var time = 200; surface.NeedsFrame && time < 10_000; time += 100)
            surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(time));
        Assert.True(host.Scroller.IsMotionRunning);
        Assert.True(state.Node.Props.ChildrenOffsetY > 0);
        host.KeyboardInset = 0;
        surface.Renderer.PresentFrame();
        Assert.Equal(0, host.Scroller.Y);

        surface.Frame(20_000);
        surface.Frame(20_010);

        Assert.False(host.Scroller.IsMotionRunning);
        Assert.Equal(0, host.Scroller.Y);
        Assert.Equal(0, state.Node.Props.ChildrenOffsetY);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMotionThatEndedInsideAShrunkRangeIsDrawnWhereItIsHitTested(bool core)
    {
        var (surface, host, state, scrollTo, _) = KeyboardForm(core);
        using var owned = surface;
        _ = host.Scroller.ScrollToAsync(0, host.Scroller.MaxY, animated: false);
        surface.Frame(2);
        _ = scrollTo(10);
        surface.Frame(3);
        surface.Frame(20);
        using var canvas = new SKCanvas(surface.Bitmap);
        // Ends at 10 on the render thread, which the UI has not heard when the layout clamps the offset it knows to 50.
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(1000));
        Assert.True(host.Scroller.Y > 50);
        host.KeyboardInset -= host.Scroller.MaxY - 50;
        surface.Renderer.PresentFrame();
        Assert.Equal(50, host.Scroller.Y, 3);

        surface.Frame(2000);
        surface.Frame(2010);

        Assert.False(host.Scroller.IsMotionRunning);
        Assert.Equal(10, host.Scroller.Y, 3);
        Assert.Equal(host.Scroller.Y, state.Node.Props.ChildrenOffsetY, 3);
        // Sent again once: with the scroll bar faded out, no frame follows.
        for (var time = 3000; time <= 6000; time += 500)
            surface.Frame(time);
        Assert.False(surface.NeedsFrame);
    }

    [Fact]
    public void AScrollAHandlerStartsWhenAMotionEndsPastTheNewEndWins()
    {
        var target = new SkUiBox { HeightRequest = 40 };
        var scroll = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 330 }, target } } };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroll }, 100, 746);
        surface.Frame(0);
        scroll.KeyboardInset = 450;
        surface.Frame(1);
        _ = scroll.ScrollToAsync(target, ScrollToPosition.MakeVisible, animated: true);
        surface.Frame(2);
        surface.Frame(100);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(1000));
        scroll.KeyboardInset -= 24; // the range ends at 50 now, and the target there
        surface.Renderer.PresentFrame();
        var handled = false;
        scroll.Scrolled += (_, args) =>
        {
            // The clamp that ends the motion, after its late report from past the end.
            if (handled || Math.Abs(args.ScrollY - 50) > 0.01)
                return;
            handled = true;
            _ = scroll.ScrollToAsync(0, 5, animated: false);
        };

        surface.Frame(2000);
        surface.Frame(2010);

        Assert.True(handled);
        Assert.Equal(5, scroll.ScrollY);
        Assert.Equal(5, ((ISkUiRenderable)scroll).RenderState.Node.Props.ChildrenOffsetY);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListThatLosesRowsAboveAndBelowDuringAMotionStaysAtItsNewEnd(bool fling)
    {
        var rows = new ObservableCollection<int>(Enumerable.Range(0, 100));
        var list = new SkUiVirtualScrollView
        {
            ItemsSource = rows,
            ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 50 }),
            EstimatedItemSize = 50,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };
        var scroller = ((ISkUiScrollHost)list).Scroller;
        var state = ((ISkUiRenderable)list).RenderState;
        using var surface = new SkUiTestSurface(list, 300, 500);
        surface.Frame(0);
        list.ScrollTo(0, 2000);
        surface.Frame(10);
        surface.Frame(20);
        if (fling)
            Assert.True(scroller.StartFling(new Point(0, 2000)));
        else
            _ = list.ScrollToAsync(0, 3500, true);
        for (var time = 30; time < 160; time += 16)
            surface.Frame(time);
        Assert.True(scroller.IsMotionRunning);

        // One layout both corrects the offset (rows above the viewport went) and clamps it (the new end is before it).
        var top = list.FirstVisibleIndex;
        while (rows.Count > top + 8)
            rows.RemoveAt(rows.Count - 1);
        for (var index = 0; index < 4; index++)
            rows.RemoveAt(0);

        for (var time = 170; time < 1500; time += 16)
        {
            surface.Frame(time);
            Assert.Equal(scroller.MaxY, scroller.Y, 1);
            Assert.Equal(scroller.MaxY, state.Node.Props.ChildrenOffsetY, 1);
        }
        Assert.False(scroller.IsMotionRunning);
    }

    /// <summary>A fling bouncing at the end (300) of content that <c>Shrink</c> makes shorter: the end is 100 then.</summary>
    private static (SkUiTestSurface Surface, SkUiScrollController Scroller, SkUiRenderState State, Action Shrink, double Time) BouncingFling(
        bool core, SkUiOverscrollMode mode)
    {
        SkUiView root;
        ISkUiScrollHost host;
        SkUiRenderState state;
        Action shrink;
        if (core)
        {
            var box = new SkUiCoreBox().SetHeight(800);
            var scroll = new SkUiCoreScrollView().SetOverscroll(mode);
            scroll.SetContent(box);
            root = new SkUiCoreHost().SetContent(scroll);
            (host, state) = (scroll, ((ISkUiRenderable)scroll).RenderState);
            shrink = () => box.SetHeight(600);
        }
        else
        {
            var box = new SkUiBox { HeightRequest = 800 };
            var scroll = new SkUiScrollView { Content = box, Overscroll = mode };
            root = scroll;
            (host, state) = (scroll, ((ISkUiRenderable)scroll).RenderState);
            shrink = () => box.HeightRequest = 600;
        }
        var surface = new SkUiTestSurface(new SkUiContentView { Content = root }, 300, 500);
        surface.Frame(0);
        Assert.True(host.Scroller.StartFling(new Point(0, 4000)));
        var time = 10;
        for (; host.Scroller.OverscrollY < 10 && time < 2000; time += 10)
            surface.Frame(time);
        Assert.True(host.Scroller.OverscrollY >= 10);
        return (surface, host.Scroller, state, shrink, time);
    }

    [Theory]
    [InlineData(false, SkUiOverscrollMode.Bounce, false)]
    [InlineData(false, SkUiOverscrollMode.Bounce, true)]
    [InlineData(false, SkUiOverscrollMode.Stretch, false)]
    [InlineData(false, SkUiOverscrollMode.Stretch, true)]
    [InlineData(true, SkUiOverscrollMode.Bounce, false)]
    [InlineData(true, SkUiOverscrollMode.Bounce, true)]
    [InlineData(true, SkUiOverscrollMode.Stretch, false)]
    [InlineData(true, SkUiOverscrollMode.Stretch, true)]
    public void AFlingBouncingWhenTheContentShrinksSpringsBackToTheNewEnd(bool core, SkUiOverscrollMode mode, bool renderAhead)
    {
        var (surface, scroller, state, shrink, time) = BouncingFling(core, mode);
        using var owned = surface;
        var moving = new List<bool>();
        scroller.MovingChanged += moving.Add;

        shrink();
        if (renderAhead)
        {
            // The bounce goes on for a frame the UI has not heard of when it commits the shorter layout.
            using var canvas = new SKCanvas(surface.Bitmap);
            surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(time + 6));
            time += 10;
        }
        for (var end = time + 2000; time < end; time += 10)
            surface.Frame(time);

        Assert.False(scroller.IsMotionRunning);
        Assert.Equal(100, scroller.Y, 3);
        Assert.Equal(0, scroller.OverscrollY);
        Assert.Equal(100, state.Node.Props.ChildrenOffsetY, 3);
        Assert.Equal(1, state.Node.Props.ChildrenScaleY, 3);
        // One motion to who listens: it stops once, at the new end.
        Assert.Equal([false], moving);
    }

    [Fact]
    public void AScrollStartedWhenABounceCutShortComesToRestRuns()
    {
        var (surface, scroller, state, shrink, time) = BouncingFling(core: false, SkUiOverscrollMode.Bounce);
        using var owned = surface;
        Task? scroll = null;
        var restedAt = double.NaN;
        scroller.CameToRest += () =>
        {
            if (scroll is not null)
                return;
            restedAt = scroller.Y + scroller.OverscrollY;
            scroll = scroller.ScrollToAsync(0, 0, animated: true);
        };

        shrink();
        for (var end = time + 3000; time < end; time += 10)
            surface.Frame(time);

        Assert.Equal(100, restedAt, 3); // sprung back first
        Assert.True(scroll!.IsCompletedSuccessfully);
        Assert.Equal(0, scroller.Y);
        Assert.Equal(0, state.Node.Props.ChildrenOffsetY);
    }

    /// <summary>A scroller over 5000 of content in a 500 viewport, moving, with a frame drawn that the UI has not heard of.</summary>
    private static (SkUiTestSurface Surface, SkUiScrollController Scroller, SkUiRenderState State, double Time) MovingAheadOfTheUi(
        bool core, string motion, SkUiOverscrollMode mode = SkUiOverscrollMode.Bounce)
    {
        SkUiView root;
        ISkUiScrollHost host;
        if (core)
        {
            var scroll = new SkUiCoreScrollView().SetOverscroll(mode);
            scroll.SetContent(new SkUiCoreBox().SetHeight(5000));
            (host, root) = (scroll, new SkUiCoreHost().SetContent(scroll));
        }
        else
        {
            var scroll = new SkUiScrollView { Content = new SkUiBox { HeightRequest = 5000 }, Overscroll = mode };
            (host, root) = (scroll, scroll);
        }
        var scroller = host.Scroller;
        var surface = new SkUiTestSurface(new SkUiContentView { Content = root }, 300, 500);
        surface.Frame(0);
        var time = 10.0;
        switch (motion)
        {
            case "fling":
                Assert.True(scroller.StartFling(new Point(0, 2000)));
                break;
            case "animated":
                _ = scroller.ScrollToAsync(0, 1000, animated: true);
                break;
            case "bounce":
                scroller.SetOffset(0, 4400);
                Assert.True(scroller.StartFling(new Point(0, 3000)));
                break;
        }
        surface.Frame(time);
        for (time += 16; time < 60 || (motion == "bounce" && scroller.OverscrollY < 5); time += 16)
            surface.Frame(time);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(time));
        return (surface, scroller, ((ISkUiRenderable)host).RenderState, time);
    }

    [Theory]
    [InlineData(false, "fling")]
    [InlineData(false, "animated")]
    [InlineData(true, "fling")]
    [InlineData(true, "animated")]
    public void APressThatStopsAMotionHoldsWhatIsDrawn(bool core, string motion)
    {
        var (surface, scroller, state, time) = MovingAheadOfTheUi(core, motion);
        using var owned = surface;
        var drawn = state.Node.Props.ChildrenOffsetY;
        Assert.True(drawn - scroller.Y > 1); // the UI is behind

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 250), TimeSpan.FromMilliseconds(time)));
        Assert.False(scroller.IsMotionRunning);
        Assert.Equal(drawn, scroller.Y, 2);
        surface.Frame(time + 16);
        surface.Root.Touch(new(1, SkUiTouchAction.Released, new Point(50, 250), TimeSpan.FromMilliseconds(time + 100)));
        surface.Frame(time + 110);
        surface.Frame(time + 126);

        Assert.Equal(drawn, scroller.Y, 2);
        Assert.Equal(drawn, state.Node.Props.ChildrenOffsetY, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADragAfterAPressThatStopsAFlingGoesOnFromWhatIsDrawn(bool core)
    {
        var (surface, scroller, state, time) = MovingAheadOfTheUi(core, "fling");
        using var owned = surface;
        var drawn = state.Node.Props.ChildrenOffsetY;

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 250), TimeSpan.FromMilliseconds(time)));
        surface.Root.Touch(new(1, SkUiTouchAction.Moved, new Point(50, 230), TimeSpan.FromMilliseconds(time + 8)));
        surface.Frame(time + 16);

        Assert.Equal(drawn + 20, scroller.Y, 2);
        Assert.Equal(drawn + 20, state.Node.Props.ChildrenOffsetY, 2);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APressOnTheScrollBarThatStopsAFlingHoldsWhatIsDrawn(bool core, bool leadingEdge)
    {
        var (surface, scroller, state, time) = MovingAheadOfTheUi(core, "fling");
        using var owned = surface;
        var drawn = state.Node.Props.ChildrenOffsetY;
        var bar = scroller.ScrollBars.Vertical!;
        surface.Root.Touch(new(0, SkUiTouchAction.HoverMoved, new Point(296, 250))); // expands the bar
        var props = SkUiRenderProps.Default;
        ((ISkUiRenderable)bar.ThumbNode).GetRenderProps(ref props);
        var (top, length) = (bar.Frame.Y + bar.ThumbNode.Frame.Y + props.EffectiveTranslationY, bar.ThumbNode.Frame.Height);
        // Its drawn end lies past the one the UI knows.
        var ahead = (drawn - scroller.Y) / scroller.MaxY * (bar.Frame.Height - length);
        Assert.True(ahead > 2);
        var thumb = new Point(296, leadingEdge ? top + length + ahead - 1 : top + length / 2);

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, thumb, TimeSpan.FromMilliseconds(time)));
        Assert.True(scroller.Dragging); // the thumb took it, not the content
        Assert.Equal(drawn, scroller.Y, 2);
        surface.Root.Touch(new(1, SkUiTouchAction.Released, thumb, TimeSpan.FromMilliseconds(time + 100)));
        surface.Frame(time + 110);
        surface.Frame(time + 126);

        Assert.False(scroller.IsMotionRunning);
        Assert.Equal(drawn, scroller.Y, 2);
        Assert.Equal(drawn, state.Node.Props.ChildrenOffsetY, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScrollBarPressWhoseStopDisablesThePageDoesNotDragOn(bool core)
    {
        var (surface, scroller, _, time) = MovingAheadOfTheUi(core, "fling");
        using var owned = surface;
        var root = (SkUiContentView)surface.Root;
        var bar = scroller.ScrollBars.Vertical!;
        surface.Root.Touch(new(0, SkUiTouchAction.HoverMoved, new Point(296, 250)));
        var props = SkUiRenderProps.Default;
        ((ISkUiRenderable)bar.ThumbNode).GetRenderProps(ref props);
        var thumb = new Point(296, bar.Frame.Y + bar.ThumbNode.Frame.Y + props.EffectiveTranslationY + bar.ThumbNode.Frame.Height / 2);
        // The press takes over the frame still on its way, which raises Scrolled. Disabling the page ends every press on it.
        if (root.Content is SkUiScrollView view)
            view.Scrolled += (_, _) => root.IsEnabled = false;
        else
            ((SkUiCoreScrollView)((SkUiCoreHost)root.Content!).Content!).Scrolled += (_, _) => root.IsEnabled = false;

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, thumb, TimeSpan.FromMilliseconds(time)));

        Assert.False(root.IsEnabled);
        Assert.False(scroller.Dragging); // no release follows
        Assert.False(bar.IsDragging);
        Assert.False(scroller.IsMoving);
    }

    [Theory]
    [InlineData(false, SkUiOverscrollMode.Bounce)]
    [InlineData(false, SkUiOverscrollMode.Stretch)]
    [InlineData(true, SkUiOverscrollMode.Bounce)]
    [InlineData(true, SkUiOverscrollMode.Stretch)]
    public void APressThatStopsABounceHoldsWhatIsDrawnThenSpringsBack(bool core, SkUiOverscrollMode mode)
    {
        var (surface, scroller, state, time) = MovingAheadOfTheUi(core, "bounce", mode);
        using var owned = surface;
        var (drawn, scale) = (state.Node.Props.ChildrenOffsetY, state.Node.Props.ChildrenScaleY);

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 250), TimeSpan.FromMilliseconds(time)));
        surface.Frame(time + 16);
        Assert.Equal(4500, scroller.Y, 2);
        Assert.Equal(drawn, state.Node.Props.ChildrenOffsetY, 2);
        Assert.Equal(scale, state.Node.Props.ChildrenScaleY, 4);
        // What the UI hit-tests with is what is drawn, the stretch too.
        var held = SkUiRenderProps.Default;
        scroller.FillRenderProps(ref held);
        Assert.Equal(drawn, held.ChildrenOffsetY, 2);
        Assert.Equal(scale, held.ChildrenScaleY, 4);

        surface.Root.Touch(new(1, SkUiTouchAction.Released, new Point(50, 250), TimeSpan.FromMilliseconds(time + 100)));
        for (var end = time + 2000; time < end; time += 16)
            surface.Frame(time + 110);
        Assert.Equal(0, scroller.OverscrollY);
        Assert.Equal(4500, scroller.Y, 2);
        Assert.Equal(4500, state.Node.Props.ChildrenOffsetY, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressRightAfterALayoutClampedAMotionKeepsTheClamp(bool core)
    {
        var (surface, host, state, scrollTo, _) = KeyboardForm(core);
        using var owned = surface;
        _ = scrollTo(70);
        surface.Frame(2);
        surface.Frame(100);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(150));
        host.KeyboardInset -= host.Scroller.MaxY - 20;
        surface.Renderer.PresentFrame(); // clamped to 20 and committed, not drawn yet
        surface.PumpUi(); // the frame drawn before that reports now

        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 250), TimeSpan.FromMilliseconds(160)));
        surface.Root.Touch(new(1, SkUiTouchAction.Released, new Point(50, 250), TimeSpan.FromMilliseconds(260)));
        surface.Frame(300);
        surface.Frame(316);

        Assert.Equal(20, host.Scroller.Y, 2);
        Assert.Equal(20, state.Node.Props.ChildrenOffsetY, 2);
    }

    private sealed class MeasureProbe : SkUiBox
    {
        public int Measures { get; private set; }
        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            Measures++;
            return base.MeasureContent(widthConstraint, heightConstraint);
        }
    }
}
