using System.Collections.Concurrent;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiFramePacer"/> as Android's GL surface uses it, on a display simulated step by step: the vsync, the GL thread
/// (draws whenever a frame is requested) and the UI thread's queue.
/// </summary>
public class FramePacerTests
{
    private const double Refresh = 1000.0 / 60;
    private static readonly TimeSpan Motion = TimeSpan.FromMilliseconds(500);

    [Fact]
    public void A_motion_whose_reports_cause_commits_draws_once_per_refresh()
    {
        using var display = new Display();
        display.Scroller.Scrolled += (_, _) => display.Box.Color = display.Box.Color == Colors.Red ? Colors.Blue : Colors.Red;
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested(); // the commit that starts the motion is drawn at once

        var commits = 0;
        for (var refresh = 0; refresh < 20; refresh++)
        {
            var before = display.Frames;
            display.NextRefresh();
            commits += display.LastFrameDrewCommits ? 1 : 0;
            Assert.Equal(before + 1, display.Frames);
        }
        Assert.True(commits >= 19, $"the motion's frames must take the commits with them, {commits} of 20 did");
    }

    [Fact]
    public void With_nothing_moving_a_commit_is_drawn_without_waiting_for_the_vsync()
    {
        using var display = new Display();
        display.Settle();
        var before = display.Frames;
        display.Box.Color = Colors.Green;
        display.RunUi();
        Assert.True(display.Requested);
        display.DrawRequested();
        Assert.Equal(before + 1, display.Frames);
        Assert.Equal(SKColors.Green, display.BoxPixel);
        Assert.False(display.VsyncPosted);
        Assert.False(display.Requested);
    }

    [Fact]
    public void A_commit_before_the_motions_last_frame_is_shown()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 1, Motion);
        display.RunUi();
        display.DrawRequested();
        Assert.True(display.VsyncPosted);

        display.Now += 2 * Motion.TotalMilliseconds; // the next frame ends the motion
        display.Box.Color = Colors.Green;
        display.RunUi();
        Assert.False(display.Requested); // left to the vsync
        display.NextRefresh();
        Assert.Equal(SKColors.Green, display.BoxPixel);
        Assert.False(display.HasPendingCommits);
        Assert.False(display.VsyncPosted);
    }

    [Fact]
    public void A_commit_while_the_motions_last_frame_is_drawn_gets_a_frame_of_its_own()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 1, Motion);
        display.RunUi();
        display.DrawRequested();
        display.Now += 2 * Motion.TotalMilliseconds;
        display.BeforeEndFrame = () =>
        {
            display.Box.Color = Colors.Green;
            display.RunUi();
            Assert.False(display.Requested);
        };
        display.Vsync();
        Assert.True(display.DrawOne());
        Assert.NotEqual(SKColors.Green, display.BoxPixel);
        Assert.True(display.Requested); // at once, not on a vsync
        Assert.True(display.DrawOne());
        Assert.Equal(SKColors.Green, display.BoxPixel);
        Assert.False(display.Requested);
        Assert.False(display.VsyncPosted);
    }

    [Fact]
    public void A_motion_reports_before_its_frame_is_drawn()
    {
        using var display = new Display();
        display.Settle();
        var moved = 0;
        display.Scroller.Scrolled += (_, _) => moved++;
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested();
        display.RunUi();
        var before = moved;
        var drawn = display.Renderer.Compositor.FrameCount;
        List<long> posted = [];
        // Android shows a frame through the UI thread: work posted after the drawing would run ahead of that.
        display.OnPosted = () => posted.Add(display.Renderer.Compositor.FrameCount);
        display.Vsync();
        Assert.True(display.DrawOne());
        Assert.Equal(drawn + 1, display.Renderer.Compositor.FrameCount);
        Assert.Equal([drawn], posted);
        display.OnPosted = null;
        display.RunUi();
        Assert.Equal(before + 1, moved);
    }

    [Fact]
    public void Commits_the_ui_thread_makes_while_the_frame_they_answer_is_drawn_are_shown_once_per_refresh()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.Scrolled += (_, _) => display.Box.Color = display.Box.Color == Colors.Red ? Colors.Blue : Colors.Red;
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested();
        display.OnPosted = display.RunUi; // the UI thread is free: it answers at once, beside the drawing
        for (var refresh = 0; refresh < 20; refresh++)
        {
            var before = display.Frames;
            display.Vsync();
            display.DrawRequested();
            Assert.Equal(before + 1, display.Frames);
        }
        display.Now += Motion.TotalMilliseconds; // the next frame is the motion's last, and its report changes the color once more
        display.NextRefresh();
        display.NextRefresh();
        Assert.Equal(500, display.Scroller.ScrollY, 3);
        Assert.Equal(display.Box.Color == Colors.Red ? SKColors.Red : SKColors.Blue, display.BoxPixel);
        Assert.False(display.HasPendingCommits);
        Assert.False(display.VsyncPosted);
    }

    [Fact]
    public void A_frame_drawn_for_another_reason_does_not_ask_for_a_second_vsync()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested();
        Assert.Equal(1, display.VsyncsAsked);
        display.Requested = true; // a resize, a warm-up turn
        display.DrawOne();
        Assert.Equal(1, display.VsyncsAsked);
    }

    [Fact]
    public void A_disposed_tree_stops_the_frames_of_its_motion()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested();
        Assert.True(display.VsyncPosted);
        display.Renderer.Dispose();
        display.Vsync();
        display.DrawOne();
        Assert.False(display.VsyncPosted);
        Assert.False(display.Requested);
    }

    [Fact]
    public void A_commit_after_the_surface_took_the_request_goes_into_that_frame()
    {
        using var display = new Display();
        display.Settle();
        display.Scroller.AnimateScrollTo(0, 500, Motion);
        display.RunUi();
        display.DrawRequested();
        var before = display.Frames;
        display.Vsync();
        display.BeforeBeginFrame = () =>
        {
            display.Box.Color = Colors.Green; // neither a vsync is posted nor a frame being drawn
            display.RunUi();
        };
        Assert.True(display.DrawOne());
        Assert.Equal(SKColors.Green, display.BoxPixel);
        Assert.False(display.Requested);
        Assert.Equal(before + 1, display.Frames);
    }

    [Fact]
    public async Task No_frame_starts_between_the_decision_to_request_one_and_the_request()
    {
        SkUiFramePacer pacer = null!;
        Task? begin = null;
        var startedFirst = false;
        pacer = new SkUiFramePacer(() =>
        {
            begin = Task.Run(() => pacer.BeginFrame());
            startedFirst = SpinWait.SpinUntil(() => begin.IsCompleted, TimeSpan.FromMilliseconds(100));
        }, () => { });
        pacer.OnCommit();
        Assert.False(startedFirst);
        await begin!.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_frame_of_a_surface_without_a_renderer_leaves_no_request_open()
    {
        var requests = 0;
        var pacer = new SkUiFramePacer(() => requests++, () => { });
        pacer.OnCommit();
        pacer.BeginFrame();
        pacer.EndFrame(null);
        pacer.OnCommit();
        Assert.Equal(2, requests);
    }

    [Fact]
    public void A_warm_up_turn_gets_a_frame_while_one_is_drawn()
    {
        var requests = 0;
        var pacer = new SkUiFramePacer(() => requests++, () => { });
        pacer.BeginFrame();
        pacer.RequestFrame();
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task Commits_racing_with_frames_on_other_threads_are_all_shown()
    {
        using var display = new Display();
        display.Settle();
        using var stop = new CancellationTokenSource();
        var gl = Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
                if (!display.DrawOne())
                    Thread.Yield();
        }, TaskCreationOptions.LongRunning);
        var vsync = Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                display.Vsync();
                Thread.Sleep(1);
            }
        }, TaskCreationOptions.LongRunning);
        try
        {
            for (var round = 0; round < 40; round++)
            {
                display.Scroller.AnimateScrollTo(0, round % 2 == 0 ? 500 : 0, TimeSpan.FromMilliseconds(3 * Refresh)); // motions that start and end
                for (var commit = 0; commit < 10; commit++)
                {
                    display.Box.Color = commit % 2 == 0 ? Colors.Red : Colors.Blue;
                    display.RunUi();
                    Thread.SpinWait(round * 50);
                }
                Assert.True(SpinWait.SpinUntil(() => !display.HasPendingCommits, TimeSpan.FromSeconds(10)), $"round {round}: a commit was left without a frame");
            }
        }
        finally
        {
            stop.Cancel(); // a failure too: the threads must end before the display they draw on goes
            await Task.WhenAll(gl, vsync).WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private sealed class Display : IDisposable
    {
        private readonly ConcurrentQueue<Action> _ui = new();
        private readonly SKBitmap _bitmap = new(100, 100);
        private readonly SKCanvas _canvas;
        private readonly SkUiFramePacer _pacer;
        private bool _requested;
        private bool _vsyncPosted;

        public Display()
        {
            _canvas = new SKCanvas(_bitmap);
            Box = new SkUiBox { Color = Colors.Red, HeightRequest = 2000 };
            // No scroll bar: its fade goes on after the scroll.
            Scroller = new SkUiScrollView { Content = Box, VerticalScrollBarVisibility = ScrollBarVisibility.Never };
            SkUiTestHelpers.Arrange(Scroller, 100, 100);
            _pacer = new SkUiFramePacer(() => Requested = true, () =>
            {
                Assert.False(VsyncPosted);
                VsyncPosted = true;
                VsyncsAsked++;
            });
            Renderer = new SkUiFrameRenderer(Scroller, Post, _pacer.OnCommit, static () => { });
            Renderer.RequestFrame();
        }

        public SkUiScrollView Scroller { get; }
        public SkUiBox Box { get; }
        public SkUiFrameRenderer Renderer { get; }
        public double Now { get; set; }
        public bool Requested { get => Volatile.Read(ref _requested); set => Volatile.Write(ref _requested, value); }
        public bool VsyncPosted { get => Volatile.Read(ref _vsyncPosted); private set => Volatile.Write(ref _vsyncPosted, value); }
        public int VsyncsAsked { get; private set; }
        public int Frames { get; private set; }
        /// <summary>Runs once, when the GL thread has taken the request and the frame has not started.</summary>
        public Action? BeforeBeginFrame { get; set; }
        public Action? BeforeEndFrame { get; set; }
        /// <summary>Runs whenever something was posted to the UI thread, on the thread that posted it.</summary>
        public Action? OnPosted { get; set; }
        public bool LastFrameDrewCommits { get; private set; }
        public bool HasPendingCommits => Renderer.Compositor.HasPendingCommits;
        public SKColor BoxPixel => _bitmap.GetPixel(50, 50);

        private void Post(Action action)
        {
            _ui.Enqueue(action);
            OnPosted?.Invoke();
        }

        public void RunUi()
        {
            while (_ui.TryDequeue(out var action))
                action();
        }

        /// <summary>GL thread: one frame, if one is requested. The request is taken before the frame is drawn, as GLTextureView does.</summary>
        public bool DrawOne()
        {
            if (!Requested)
                return false;
            Requested = false;
            var taken = BeforeBeginFrame;
            BeforeBeginFrame = null;
            taken?.Invoke();
            _pacer.BeginFrame();
            Renderer.Render(_canvas, _bitmap.Info, TimeSpan.FromMilliseconds(Now));
            LastFrameDrewCommits = Renderer.Compositor.DrewCommits;
            var before = BeforeEndFrame;
            BeforeEndFrame = null;
            before?.Invoke();
            _pacer.EndFrame(Renderer.Compositor);
            Frames++;
            return true;
        }

        public void DrawRequested()
        {
            for (var frame = 0; DrawOne(); frame++)
                Assert.True(frame < 10, "the surface draws without a pause");
        }

        public void Vsync()
        {
            Now += Refresh;
            if (!VsyncPosted)
                return;
            VsyncPosted = false;
            _pacer.OnVsync();
        }

        /// <summary>A refresh: the vsync's frame, then the UI thread takes its reports and commits, and the GL thread draws what that asks for.</summary>
        public void NextRefresh()
        {
            Vsync();
            DrawRequested();
            RunUi();
            DrawRequested();
        }

        public void Settle()
        {
            for (var refresh = 0; refresh < 5; refresh++)
                NextRefresh();
            Assert.False(VsyncPosted);
            Assert.False(HasPendingCommits);
        }

        public void Dispose()
        {
            Renderer.Dispose();
            _canvas.Dispose();
            _bitmap.Dispose();
        }
    }
}
