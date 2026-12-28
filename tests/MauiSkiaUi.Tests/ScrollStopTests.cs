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

    /// <summary>The same when the target is resolved after the stop (<c>ScrollToAsync</c> of an element): the call is newer than its handlers.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ANewerScrollToATargetWinsOverOneAHandlerStartsAsItStopsTheMotion(bool core, bool animated)
    {
        using var page = new Page(core);
        page.FlingUnheard();
        Task? lost = null;
        page.Scroller.Scrolled += () =>
        {
            if (lost is not null)
                return;
            lost = Task.CompletedTask; // its own scroll can raise Scrolled too
            lost = page.Scroller.ScrollToAsync(0, 700, animated: true);
        };

        var scroll = page.Scroller.ScrollToTargetAsync(() => new Point(0, 1500), animated);

        Assert.NotNull(lost);
        Assert.True(lost.IsCanceled);
        page.AssertInStep(80);
        Assert.True(scroll.IsCompletedSuccessfully);
        Assert.Equal(1500, page.Scroller.Y, 3);
    }

    /// <summary>A handler may stop the motion on every event, also while a stop raises it: each offset is told once.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AHandlerThatStopsTheMotionOnEveryEventIsNotCalledAgain(bool core, bool bounce)
    {
        using var page = new Page(core, height: bounce ? 800 : 100_000, bounce ? SkUiOverscrollMode.Bounce : SkUiOverscrollMode.None);
        var time = 65.0;
        if (bounce)
        {
            Assert.True(page.Scroller.StartFling(new Point(0, 6000)));
            for (time = 16; page.Scroller.OverscrollY <= 0; time += 8)
                page.Surface.Frame(time);
            page.DrawUnheard(time + 24);
            time += 25;
        }
        else
        {
            page.FlingUnheard();
        }
        var shown = page.Drawn;
        var events = 0;
        page.Scroller.Scrolled += Stop;
        page.Scroller.OverscrollChanged += Stop;

        page.Scroller.StopMotion();

        Assert.InRange(events, 1, 3);
        Assert.False(page.Scroller.IsMotionRunning);
        Assert.Equal(shown, page.Scroller.Y + page.Scroller.OverscrollY, 3);
        page.Surface.Frame(time + 8);
        Assert.Equal(shown, page.Drawn, 3);
        return;

        void Stop()
        {
            if (++events > 50)
                throw new InvalidOperationException("The stop is told without end.");
            page.Scroller.StopMotion();
        }
    }

    /// <summary>Expands the scroll bar (a pointer over it); returns where its thumb is, in the UI's state, and how long it is.</summary>
    private static (SkUiCoreScrollBar Bar, double Top, double Length) HoverBar(Page page)
    {
        var bar = page.Scroller.ScrollBars.Vertical!;
        page.Root.Touch(new(0, SkUiTouchAction.HoverMoved, new Point(96, 250)));
        var props = SkUiRenderProps.Default;
        ((ISkUiRenderable)bar.ThumbNode).GetRenderProps(ref props);
        return (bar, bar.Frame.Y + bar.ThumbNode.Frame.Y + props.EffectiveTranslationY, bar.ThumbNode.Frame.Height);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APressOnTheScrollBarHoldsTheThumbThatShows(bool core, bool leadingEdge)
    {
        using var page = new Page(core, height: 5000);
        var shown = page.FlingUnheard();
        var (bar, top, length) = HoverBar(page);
        // Its drawn end lies past the one the UI knows.
        var ahead = (shown - page.Scroller.Y) / page.Scroller.MaxY * (bar.Frame.Height - length);
        Assert.True(ahead > 2);
        var y = leadingEdge ? top + length + ahead - 1 : top + length / 2;

        page.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(96, y), TimeSpan.FromMilliseconds(65)));
        Assert.True(bar.IsDragging); // neither the track nor the content took it
        Assert.Equal(shown, page.Scroller.Y, 3);
        page.Root.Touch(new(1, SkUiTouchAction.Released, new Point(96, y), TimeSpan.FromMilliseconds(90)));

        Assert.False(page.Scroller.Dragging);
        page.AssertInStep(100);
        Assert.Equal(shown, page.Scroller.Y, 3);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AScrollBarPressWhoseStopDisablesThePageDoesNotDragOn(bool core, bool track)
    {
        using var page = new Page(core, height: 5000);
        var shown = page.FlingUnheard();
        var (bar, top, length) = HoverBar(page);
        page.Scroller.Scrolled += () => page.Root.IsEnabled = false; // which ends every press

        page.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(96, track ? 480 : top + length / 2), TimeSpan.FromMilliseconds(65)));
        page.Root.Touch(new(1, SkUiTouchAction.Released, new Point(96, track ? 480 : top + length / 2), TimeSpan.FromMilliseconds(90)));

        Assert.False(page.Root.IsEnabled);
        Assert.False(page.Scroller.Dragging);
        Assert.False(bar.IsDragging);
        Assert.False(page.Scroller.IsMoving);
        page.AssertInStep(100);
        Assert.Equal(shown, page.Scroller.Y, 3);
    }

    /// <summary>The UI has heard of all of a bounce: only the end of the overscroll tells the handler.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APressOnTheThumbDuringABounceWinsOverAScrollAHandlerStarts(bool core, bool unheard)
    {
        using var page = new Page(core, height: 5000, overscroll: SkUiOverscrollMode.Bounce);
        page.Scroller.SetOffset(0, 4400);
        Assert.True(page.Scroller.StartFling(new Point(0, 3000)));
        var time = 0d;
        while (page.Scroller.OverscrollY < 5)
            page.Surface.Frame(time += 16);
        if (unheard)
            page.DrawUnheard(time += 16);
        var (bar, top, length) = HoverBar(page);
        var handled = false;
        page.Scroller.Scrolled += () =>
        {
            if (handled)
                return;
            handled = true;
            _ = page.Scroller.ScrollToAsync(0, 1000, animated: true);
        };

        page.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(96, top + length / 2), TimeSpan.FromMilliseconds(time + 1)));

        Assert.True(handled);
        Assert.True(bar.IsDragging);
        page.AssertInStep(time + 16);
        Assert.Equal(4500, page.Scroller.Y, 3);
    }

    /// <summary>The thumb is under the pointer, which decides where it goes: a scroll that a handler starts does not take it away.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressOnTheThumbWinsOverAScrollAHandlerStarts(bool core)
    {
        using var page = new Page(core, height: 5000);
        var shown = page.FlingUnheard();
        var (bar, top, length) = HoverBar(page);
        var handled = false;
        page.Scroller.Scrolled += () =>
        {
            if (handled)
                return;
            handled = true;
            _ = page.Scroller.ScrollToAsync(0, 3000, animated: true);
        };

        page.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(96, top + length / 2), TimeSpan.FromMilliseconds(65)));

        Assert.True(handled);
        Assert.True(bar.IsDragging);
        page.AssertInStep(80);
        Assert.Equal(shown, page.Scroller.Y, 3);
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

    /// <summary>The panes or the track are placed anew in the middle of a scroll: the next frame shows them where the UI has them.</summary>
    [Theory]
    [InlineData(false, "replace")]
    [InlineData(false, "remove")]
    [InlineData(false, "rtl")]
    [InlineData(true, "replace")]
    [InlineData(true, "remove")]
    [InlineData(true, "rtl")]
    public void TabsThatChangeDuringAScrollShowWhereTheUiHasThem(bool core, string change)
    {
        SkUiView view;
        Action<int> add;
        Action clear, remove, select;
        Func<int> selected;
        if (core)
        {
            var tabs = new SkUiCoreTabView();
            view = new SkUiCoreHost().SetContent(tabs);
            add = index => tabs.Tabs.Add(new SkUiCoreTabItem($"Tab {index}", new SkUiCoreBox()));
            (clear, remove, select, selected) = (tabs.Tabs.Clear, () => tabs.Tabs.RemoveAt(4), () => tabs.SetSelectedIndex(4), () => tabs.SelectedIndex);
        }
        else
        {
            var tabs = new SkUiTabView();
            view = tabs;
            add = index => tabs.Tabs.Add(new SkUiTabItem { Header = $"Tab {index}", Content = new SkUiBox() });
            (clear, remove, select, selected) = (tabs.Tabs.Clear, () => tabs.Tabs.RemoveAt(4), () => tabs.SelectedIndex = 4, () => tabs.SelectedIndex);
        }
        for (var index = 0; index < 6; index++)
            add(index);
        var root = new SkUiContentView { Content = view };
        using var surface = new SkUiTestSurface(root, 300, 400);
        surface.Frame(0);
        var (scroller, state) = Scrollers(root).MaxBy(found => found.Scroller.MaxX); // the panes, not the strip
        select();
        surface.Frame(16);
        surface.Frame(32);
        surface.Frame(64);
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(150));
        Assert.True(scroller.IsMotionRunning);
        Assert.True(Math.Abs(state.Node.Props.ChildrenOffsetX - scroller.X) > 10);

        switch (change)
        {
            case "replace":
                clear();
                for (var index = 0; index < 3; index++)
                    add(index);
                break;
            case "remove":
                remove();
                break;
            case "rtl":
                root.FlowDirection = FlowDirection.RightToLeft;
                break;
        }

        for (var time = 166; time < 2500; time += 16)
        {
            surface.Frame(time);
            Assert.Equal(scroller.X + scroller.OverscrollX, state.Node.Props.ChildrenOffsetX, 1);
        }
        Assert.False(scroller.IsMotionRunning);
        var place = change == "rtl" ? scroller.MaxX - selected() * 300 : selected() * 300;
        Assert.Equal(place, scroller.X, 1);
    }

    [Theory]
    [InlineData(false)] // another edge
    [InlineData(true)] // a dialog
    public void ASheetPlacedAnewWhileItOpensShowsWhereTheUiHasIt(bool dialog)
    {
        var sheet = new SkUiSheet
        {
            Content = new SkUiBox { HeightRequest = 200, WidthRequest = 200 }, Edge = SkUiSheetEdge.Start, Presentation = SkUiSheetPresentation.Sheet
        };
        var grid = new SkUiGrid();
        grid.Add(sheet);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = grid }, 400, 600);
        surface.Frame(0);
        sheet.IsOpen = true;
        var time = 0d;
        for (var frame = 0; frame < 4; frame++)
            surface.Frame(time += 16);
        var scroller = sheet.TrackController;
        using var canvas = new SKCanvas(surface.Bitmap);
        surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(time += 60));
        Assert.True(scroller.IsMotionRunning);

        if (dialog)
            sheet.Presentation = SkUiSheetPresentation.Dialog;
        else
            sheet.Edge = SkUiSheetEdge.Bottom;

        for (var end = time + 2000; time < end;)
            surface.Frame(time += 16);
        var state = Scrollers(surface.Root).First(found => ReferenceEquals(found.Scroller, scroller)).State;
        Assert.True(sheet.IsOpen);
        Assert.False(scroller.IsMotionRunning);
        Assert.Equal(scroller.X, state.Node.Props.ChildrenOffsetX, 1);
        Assert.Equal(scroller.Y, state.Node.Props.ChildrenOffsetY, 1);
    }

    private static IEnumerable<(SkUiScrollController Scroller, SkUiRenderState State)> Scrollers(ISkUiRenderable node)
    {
        if (node is ISkUiScrollHost host)
            yield return (host.Scroller, node.RenderState);
        var children = new List<ISkUiRenderable>();
        node.GetRenderChildren(children);
        foreach (var child in children)
        foreach (var found in Scrollers(child))
            yield return found;
    }
}
