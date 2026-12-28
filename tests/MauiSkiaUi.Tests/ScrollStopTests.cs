using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A scroll motion that is stopped while the report of a frame the render thread already drew is on its way to the UI thread:
/// the scroller goes on from what shows, and hit-tests there.
/// </summary>
public class ScrollStopTests
{
    private const int Viewport = 500;

    /// <summary>A scroller on either layer whose frames can be rendered without the UI thread hearing of them.</summary>
    private sealed class Page : IDisposable
    {
        public Page(bool core, double height = 100_000, SkUiOverscrollMode overscroll = SkUiOverscrollMode.None, SnapPointsType snap = SnapPointsType.None)
        {
            SkUiView root;
            if (core)
            {
                var box = new SkUiCoreBox().SetHeight(height);
                var scroll = new SkUiCoreScrollView().SetOverscroll(overscroll);
                scroll.SetContent(box);
                root = new SkUiCoreHost().SetContent(scroll);
                (Host, State) = (scroll, ((ISkUiRenderable)scroll).RenderState);
                scroll.Scrolled += (_, args) => Offsets.Add(args.ScrollY);
                SetHeight = value => box.SetHeight(value);
                ReplaceContent = () => scroll.SetContent(new SkUiCoreBox().SetHeight(height));
            }
            else
            {
                var box = new SkUiBox { HeightRequest = height };
                var scroll = new SkUiScrollView { Overscroll = overscroll, Content = box };
                root = scroll;
                (Host, State) = (scroll, ((ISkUiRenderable)scroll).RenderState);
                scroll.Scrolled += (_, args) => Offsets.Add(args.ScrollY);
                SetHeight = value => box.HeightRequest = value;
                ReplaceContent = () => scroll.Content = new SkUiBox { HeightRequest = height };
            }
            Scroller.SnapPointsType = snap;
            Root = new SkUiContentView { Content = root };
            Surface = new SkUiTestSurface(Root, 100, Viewport);
            Canvas = new SKCanvas(Surface.Bitmap);
            Surface.Frame(0);
        }

        public SkUiContentView Root { get; }
        public ISkUiScrollHost Host { get; }
        public SkUiRenderState State { get; }
        public SkUiTestSurface Surface { get; }
        public SkUiScrollController Scroller => Host.Scroller;
        public Action<double> SetHeight { get; }
        public Action ReplaceContent { get; }
        public List<double> Offsets { get; } = [];
        private SKCanvas Canvas { get; }

        /// <summary>The offset drawn, with the overscroll.</summary>
        public float Drawn => State.Node.Props.ChildrenOffsetY;

        /// <summary>The render thread draws a frame, whose report stays on its way.</summary>
        public void DrawUnheard(double time) => Surface.Renderer.Render(Canvas, Surface.Bitmap.Info, TimeSpan.FromMilliseconds(time));

        public void Touch(SkUiTouchAction action, double y, double time) =>
            Root.Touch(new(1, action, new Point(50, y), TimeSpan.FromMilliseconds(time)));

        /// <summary>Runs frames until nothing moves, then checks that what is hit-tested is what is drawn.</summary>
        public void AssertInStep(double from)
        {
            for (var time = from; time < from + 2000; time += 16)
                Surface.Frame(time);
            Assert.False(Scroller.IsMotionRunning);
            Assert.Equal(Scroller.Y + Scroller.OverscrollY, Drawn, 3);
        }

        /// <summary>A fling in its fourth frame, which the UI has not heard of; returns the offset that frame shows.</summary>
        public float FlingUnheard(double velocity = 3000)
        {
            Assert.True(Scroller.StartFling(new Point(0, velocity)));
            Surface.Frame(16);
            Surface.Frame(32);
            Surface.Frame(48);
            DrawUnheard(64);
            Assert.True(Scroller.IsMotionRunning);
            Assert.True(Math.Abs(Drawn - Scroller.Y) > 10);
            return Drawn;
        }

        public void Dispose()
        {
            Canvas.Dispose();
            Surface.Dispose();
        }
    }

    [Theory]
    [InlineData(false, "fling")]
    [InlineData(false, "animated")]
    [InlineData(false, "snap")]
    [InlineData(true, "fling")]
    [InlineData(true, "animated")]
    [InlineData(true, "snap")]
    public void APressStopsTheMotionWhereItShows(bool core, string motion)
    {
        using var page = new Page(core);
        switch (motion)
        {
            case "fling":
                Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
                break;
            case "animated":
                _ = page.Scroller.ScrollToAsync(0, 4000, animated: true);
                break;
            default:
                page.Scroller.SnapPointsType = SnapPointsType.Mandatory;
                page.Scroller.SnapTargetResolver = (_, _, _, _) => 2000;
                Assert.True(page.Scroller.Snap(new Point(0, 100)));
                page.Scroller.SnapPointsType = SnapPointsType.None;
                break;
        }
        page.Surface.Frame(16);
        page.Surface.Frame(32);
        page.Surface.Frame(48);
        page.DrawUnheard(64);
        var shown = page.Drawn;
        Assert.True(shown - page.Scroller.Y > 10);

        page.Touch(SkUiTouchAction.Pressed, 100, 65);

        Assert.Equal(shown, page.Scroller.Y, 3);
        page.Touch(SkUiTouchAction.Released, 100, 90);
        page.Surface.PumpUi();
        page.AssertInStep(100);
        Assert.Equal(shown, page.Drawn, 3);
        Assert.Equal(shown, page.Offsets[^1], 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressOnABounceTakesTheOverscrollShown(bool core)
    {
        using var page = new Page(core, height: 800, SkUiOverscrollMode.Bounce);
        Assert.True(page.Scroller.StartFling(new Point(0, 6000)));
        var time = 16.0;
        for (; page.Scroller.OverscrollY <= 0; time += 8)
            page.Surface.Frame(time);
        page.DrawUnheard(time + 24);
        var shown = page.Drawn;
        Assert.True(Math.Abs(shown - page.Scroller.Y - page.Scroller.OverscrollY) > 1);

        page.Touch(SkUiTouchAction.Pressed, 100, time + 25);

        Assert.Equal(shown, page.Scroller.Y + page.Scroller.OverscrollY, 3);
        page.Surface.Frame(time + 32);
        Assert.Equal(shown, page.Drawn, 3);
        page.Touch(SkUiTouchAction.Released, 100, time + 60);
        page.AssertInStep(time + 64);
        Assert.Equal(300, page.Drawn, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADragFromThePressDoesNotJump(bool core)
    {
        using var page = new Page(core);
        var shown = page.FlingUnheard();

        // The move comes before the report too.
        page.Touch(SkUiTouchAction.Pressed, 100, 65);
        page.Touch(SkUiTouchAction.Moved, 90, 70);
        page.Surface.Renderer.PresentFrame();
        page.DrawUnheard(80);

        Assert.Equal(shown + 10, page.Drawn, 3);
        page.Surface.Frame(96);
        page.Touch(SkUiTouchAction.Moved, 85, 300);
        page.Touch(SkUiTouchAction.Moved, 85, 500);
        page.Touch(SkUiTouchAction.Released, 85, 700);
        page.AssertInStep(720);
        Assert.Equal(shown + 15, page.Drawn, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWheelStepGoesOnFromWhatShows(bool core)
    {
        using var page = new Page(core);
        var shown = page.FlingUnheard();

        page.Root.Touch(new(1, SkUiTouchAction.Wheel, new Point(50, 50), TimeSpan.FromMilliseconds(65), WheelDelta: -40));

        Assert.Equal(shown + 40, page.Scroller.Y, 3);
        page.AssertInStep(80);
        Assert.Equal(shown + 40, page.Drawn, 3);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ANewerScrollWins(bool core, bool animated)
    {
        using var page = new Page(core);
        page.FlingUnheard();
        // Where the UI thinks the content is: no change to it, but one to what shows.
        var target = animated ? 1000 : page.Scroller.Y;

        _ = page.Scroller.ScrollToAsync(0, target, animated);

        page.AssertInStep(80);
        Assert.Equal(target, page.Scroller.Y, 3);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ACorrectionAroundTheStopIsCountedOnce(bool core, bool before)
    {
        using var page = new Page(core);
        var shown = page.FlingUnheard();

        if (before)
            page.Scroller.CorrectOffset(0, 40);
        page.Scroller.CatchMotion();
        if (!before)
            page.Scroller.CorrectOffset(0, 40);

        Assert.Equal(shown + 40, page.Scroller.Y, 2);
        page.AssertInStep(80);
        Assert.Equal(shown + 40, page.Drawn, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACorrectionOfAnEarlierFrameIsCountedOnce(bool core)
    {
        using var page = new Page(core);
        Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
        page.Surface.Frame(16);
        page.Surface.Frame(32);
        page.Scroller.CorrectOffset(0, 40);
        page.Surface.Frame(48);
        page.DrawUnheard(64);
        var shown = page.Drawn;

        page.Scroller.CatchMotion();

        Assert.Equal(shown, page.Scroller.Y, 2);
        page.AssertInStep(80);
        Assert.Equal(shown, page.Drawn, 2);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AStopWhileTheRangeShrinksEndsInTheRange(bool core, bool committed)
    {
        using var page = new Page(core);
        page.FlingUnheard();
        page.SetHeight(Viewport + 50);
        page.Surface.Renderer.PresentFrame(); // lays out: the offset the UI knows is clamped to 50
        if (committed)
            page.DrawUnheard(70);
        Assert.Equal(50, page.Scroller.Y, 3);

        page.Scroller.CatchMotion();

        Assert.Equal(50, page.Scroller.Y, 3);
        page.AssertInStep(80);
        Assert.Equal(50, page.Drawn, 3);
    }

    /// <summary>The range ends between the offset the UI knew and the one shown, and a list corrects the offset as the stop clamps it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACorrectionAsTheStopClampsTheOffsetKeepsTheClamp(bool core)
    {
        using var page = new Page(core, height: 1700);
        var shown = page.FlingUnheard();
        var end = Math.Round((page.Scroller.Y + shown) / 2);
        page.SetHeight(Viewport + end);
        page.Surface.Renderer.PresentFrame();
        Assert.True(page.Scroller.Y < end);
        var corrected = false;
        page.Scroller.Scrolled += () =>
        {
            if (corrected || Math.Abs(page.Scroller.Y - end) > 0.01)
                return;
            corrected = true;
            page.SetHeight(Viewport + end + 40);
            page.Scroller.CorrectOffset(0, 40);
        };

        page.Scroller.CatchMotion();

        Assert.True(corrected);
        page.AssertInStep(80);
        Assert.Equal(end + 40, page.Drawn, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScrollAHandlerStartsAsThePressStopsTheMotionWins(bool core)
    {
        using var page = new Page(core);
        page.FlingUnheard();
        var handled = false;
        page.Scroller.Scrolled += () =>
        {
            if (handled)
                return;
            handled = true;
            _ = page.Scroller.ScrollToAsync(0, 700, animated: true);
        };

        page.Touch(SkUiTouchAction.Pressed, 100, 65);
        page.Touch(SkUiTouchAction.Released, 100, 66);

        Assert.True(handled);
        page.AssertInStep(80);
        Assert.Equal(700, page.Scroller.Y, 3);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ANewerScrollWinsOverOneAHandlerStartsAsItStopsTheMotion(bool core, bool animated)
    {
        using var page = new Page(core);
        page.FlingUnheard();
        var handled = false;
        page.Scroller.Scrolled += () =>
        {
            if (handled)
                return;
            handled = true;
            _ = page.Scroller.ScrollToAsync(0, 700, animated: true);
        };

        _ = page.Scroller.ScrollToAsync(0, 1500, animated);

        Assert.True(handled);
        page.AssertInStep(80);
        Assert.Equal(1500, page.Scroller.Y, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewContentShowsFromItsStart(bool core)
    {
        using var page = new Page(core);
        Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
        page.Surface.Frame(16);
        page.DrawUnheard(48);
        Assert.Equal(0, page.Scroller.Y);
        Assert.True(page.Drawn > 10);
        page.Offsets.Clear();

        page.ReplaceContent();

        Assert.Empty(page.Offsets); // nothing about the content that is gone
        page.AssertInStep(64);
        Assert.Equal(0, page.Drawn);
    }

    /// <summary>
    /// The render thread moves the motion while the UI thread replaces the content: a frame on its way still draws the old content,
    /// and the first one with the new content shows its start.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewContentThatComesDuringAFrameShowsFromItsStart(bool core)
    {
        using var page = new Page(core);
        for (var round = 0; round < 200; round++)
        {
            var start = round * 1000d;
            page.Surface.Frame(start);
            Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
            page.Surface.Frame(start + 16);
            page.Surface.Frame(start + 32);
            using var ready = new Barrier(2);
            var drawing = new Thread(() =>
            {
                ready.SignalAndWait();
                for (var frame = 3; frame < 8; frame++)
                    page.DrawUnheard(start + frame * 16);
            });
            drawing.Start();
            ready.SignalAndWait();
            Thread.SpinWait(round * 40);
            page.ReplaceContent();
            page.Surface.Renderer.PresentFrame(); // also while it draws
            drawing.Join();

            page.DrawUnheard(start + 140);
            Assert.Equal(0, page.Drawn);
            page.Surface.Frame(start + 200);
            Assert.Equal(0, page.Scroller.Y);
            Assert.Equal(0, page.Drawn);
        }
    }

    /// <summary>The render thread moves the motion while the UI thread stops it: whichever comes first, both end at one offset.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStopDuringAFrameTakesThatFrameOrTheOneBefore(bool core)
    {
        using var page = new Page(core);
        for (var round = 0; round < 200; round++)
        {
            var start = round * 1000d;
            _ = page.Scroller.ScrollToAsync(0, 0, animated: false);
            page.Surface.Frame(start);
            Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
            page.Surface.Frame(start + 16);
            page.Surface.Frame(start + 32);
            using var ready = new Barrier(2);
            var drawing = new Thread(() =>
            {
                ready.SignalAndWait();
                for (var frame = 3; frame < 8; frame++)
                    page.DrawUnheard(start + frame * 16);
            });
            drawing.Start();
            ready.SignalAndWait();
            Thread.SpinWait(round * 40);
            page.Scroller.CatchMotion();
            var stopped = page.Scroller.Y;
            drawing.Join();

            Assert.Equal(stopped, page.Drawn, 3);
            page.Surface.Frame(start + 200);
            Assert.Equal(stopped, page.Scroller.Y, 3);
            Assert.Equal(stopped, page.Drawn, 3);
        }
    }
}
