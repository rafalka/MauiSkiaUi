using System.Runtime.CompilerServices;
using MauiSkiaUi.LeakTests;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Headless leak checks for the shared scenario catalog (<see cref="LeakScenarios"/>, tests/Shared/MemoryLeaks; the
/// same scenarios run on devices in tests/MauiSkiaUi.DeviceTests, see scripts/device_tests.sh). Each scenario is built, hosted on headless surfaces, exercised
/// (clicks, re-layout, scrolling, gestures, animations) and then its surfaces are disposed, like a handler
/// disconnect. Every drawn view, Core node, renderer and compositor must then be collectable; objects the scenario
/// removed while running must be collectable while the rest is still alive.
/// </summary>
// Shares the collection with OverlayScrollTests: its static capture hook would otherwise capture overlays created here.
[Collection(nameof(OverlayScrollTests))]
public class MemoryLeakTests
{
    /// <summary>A phone's width in DIPs.</summary>
    private const int SurfaceWidth = 360;

    /// <summary>A desktop window's width in DIPs.</summary>
    internal const int WideSurfaceWidth = 1000;

    public static TheoryData<string> Scenarios() => new(LeakScenarios.All.Select(scenario => scenario.Name));

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void ScenarioLeavesNothingAlive(string name)
    {
        var (tracked, detachedSurvivors) = Run(LeakScenarios.Find(name));
        Assert.True(detachedSurvivors.Count == 0, $"Removed during the run but still alive: {string.Join(", ", detachedSurvivors)}");
        var survivors = LeakTracker.CollectNow(tracked);
        Assert.True(survivors.Count == 0, $"Still alive after the surfaces were disposed: {string.Join(", ", survivors)}");
        Assert.True(tracked.Count > 5, $"Only {tracked.Count} objects tracked: the tree walk found nothing.");
    }

    [Fact]
    public void DetectorReportsADeliberateLeak()
    {
        try
        {
            var (tracked, _) = Run(LeakScenarios.DeliberateLeak);
            var survivors = LeakTracker.CollectNow(tracked);
            Assert.Contains($"{nameof(SkUiContentView)} '{LeakScenarios.DeliberateLeakMarker}'", survivors);
        }
        finally
        {
            LeakScenarios.ReleaseDeliberateLeak();
        }
    }

    [ThreadStatic] private static object? _heldByThread;

    /// <summary>
    /// The device runner's check overwrites old stacks of pool threads (<see cref="LeakTracker.OverwritePoolStacksAsync"/>).
    /// What such a thread really keeps must still be reported, also when it is idle, and what nothing keeps must not.
    /// </summary>
    [Fact]
    public async Task DetectorReportsWhatAnIdlePoolThreadKeeps()
    {
        var kept = await TrackOnPoolThreadAsync("kept", keep: true);
        var dropped = await TrackOnPoolThreadAsync("dropped", keep: false);
        Assert.Equal(["kept"], await LeakTracker.WaitForCollectionAsync([kept, dropped], TimeSpan.FromSeconds(1)));
    }

    private static Task<TrackedObject> TrackOnPoolThreadAsync(string label, bool keep) => Task.Run(() =>
    {
        var instance = new object();
        if (keep)
            _heldByThread = instance;
        return LeakTracker.Track(instance, label);
    });

    [Fact]
    public void LongLivedCommandDropsListenersOfCollectedControls()
    {
        var command = LeakCommands.Shared;
        LeakTracker.CollectNow([]);
        command.RaiseCanExecuteChanged();
        var baseline = command.ListenerCount;

        Run(LeakScenarios.Find("ButtonsClicked"));
        Run(LeakScenarios.Find("CoreControls"));
        LeakTracker.CollectNow([]);
        // Weak listeners of collected controls unsubscribe themselves on the next raise.
        command.RaiseCanExecuteChanged();
        Assert.True(command.ListenerCount <= baseline, $"{command.ListenerCount} listeners left (baseline {baseline}).");
    }

    /// <summary>
    /// Builds, hosts and exercises <paramref name="scenario"/>, then disposes its surfaces. Not inlined, so no local of
    /// this frame keeps the UI alive for the caller's collection. <paramref name="framed"/> runs after each frame with the
    /// time the run has rendered so far.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static (List<TrackedObject> Tracked, IReadOnlyList<string> DetachedSurvivors) Run(LeakScenario scenario, int surfaceWidth = SurfaceWidth,
        Action<TimeSpan>? framed = null)
    {
        using var clock = new ManualGestureClock();
        // Continuations of animated changes run here, between frames, as on the app's UI thread.
        using var ui = TestUiContext.Install();
        var surfaces = new List<(SkUiTestSurface Surface, int Width, int Height)>();
        var time = TimeSpan.Zero;
        void Frames(TimeSpan delay)
        {
            do
            {
                var step = delay < TimeSpan.FromMilliseconds(16) ? delay : TimeSpan.FromMilliseconds(16);
                clock.Advance(step);
                time += step;
                delay -= step;
                foreach (var (surface, width, height) in surfaces)
                {
                    // The platform's per-frame work: tick UI-thread animations (ProgressTo, ...), then the layout
                    // pass (re-measure / re-arrange after invalidations; cached when clean).
                    surface.Root.AnimationClock.Tick(time);
                    SkUiTestHelpers.Arrange(surface.Root, width, height);
                    surface.Frame(time);
                }
                ui.RunPending();
                framed?.Invoke(time);
            }
            while (delay > TimeSpan.Zero);
        }
        var context = new LeakScenarioContext(delay => { Frames(delay); return Task.CompletedTask; }, isDevice: false);
        var run = scenario.Create();
        var view = run.Build(context);
        foreach (var root in Roots(view))
        {
            var height = root.HeightRequest > 0 ? (int)root.HeightRequest : 640;
            surfaces.Add((new SkUiTestSurface(root, surfaceWidth, height), surfaceWidth, height));
        }
        Frames(TimeSpan.FromMilliseconds(16));

        var interaction = run.InteractAsync(context);
        // Headless waits complete synchronously; awaiting here would hop threads and lose the gesture clock.
        Assert.True(interaction.IsCompleted, "Headless interactions must not await control tasks directly (use WaitForAsync).");
        interaction.GetAwaiter().GetResult();
        Frames(TimeSpan.FromMilliseconds(32));
        if (run.CheckInteraction() is { } problem)
            Assert.Fail($"{scenario.Name}: the interaction did not take effect: {problem}");

        // Removed objects must go while the page is still alive.
        var detachedSurvivors = LeakTracker.CollectNow(context.Detached);
        var tracked = LeakTracker.TrackTree(view, context.IsLongLived);
        tracked.AddRange(context.Tracked);
        foreach (var (surface, _, _) in surfaces)
        {
            tracked.Add(LeakTracker.Track(surface.Renderer, nameof(SkUiFrameRenderer)));
            tracked.Add(LeakTracker.Track(surface.Renderer.Compositor, "SkUiCompositor"));
        }
        GC.KeepAlive(view);
        GC.KeepAlive(run);
        foreach (var (surface, _, _) in surfaces)
            surface.Dispose();
        return (tracked, detachedSurvivors);
    }

    /// <summary>Surface roots of a scenario view: the view itself, or the drawn roots inside MAUI views.</summary>
    private static IEnumerable<SkUiView> Roots(View view) =>
        view is SkUiView root
            ? [root]
            : view.GetVisualTreeDescendants().OfType<SkUiView>().Where(candidate => candidate.SkiaParent is null).ToList();
}

/// <summary>
/// The leak scenarios' interactions on a surface as wide as a desktop window, with iOS / Mac Catalyst's inline
/// pull-to-refresh (the device tests' Mac Catalyst run): what depends on the width (execute swipes) or on the platform's
/// refresh style still takes effect.
/// </summary>
// The inline style is set on the shared look: in the global-state collection, which runs alone, so lists pulled by tests
// running in parallel keep the default overlay style.
[Collection(GlobalStateCollection.Name)]
public class MemoryLeakInlineRefreshTests
{
    [Theory]
    [MemberData(nameof(MemoryLeakTests.Scenarios), MemberType = typeof(MemoryLeakTests))]
    public void ScenarioWorksOnAWideSurfaceWithInlineRefresh(string name)
    {
        var look = (DefaultSkUiLook)SkUiLook.Current;
        var style = look.RefreshStyle;
        look.RefreshStyle = SkUiRefreshStyle.Inline;
        try
        {
            MemoryLeakTests.Run(LeakScenarios.Find(name), MemoryLeakTests.WideSurfaceWidth);
        }
        finally
        {
            look.RefreshStyle = style;
        }
    }
}

/// <summary>
/// Decodes queued behind other work (the shared decode gate full, as when image tests run in parallel on a two-core CI
/// runner): a scenario still closes with its images loaded. A load still queued at close holds its views (the gate's waiter
/// list roots its continuation) until it runs, which made <c>TextFieldsEdited</c> fail on CI with its image button alive.
/// </summary>
// Holds the shared decode gate and clears the memory cache: in the global-state collection, which runs alone.
[Collection(GlobalStateCollection.Name)]
public class MemoryLeakQueuedDecodeTests
{
    /// <summary>
    /// How long the gate stays full: the decodes queue for that long, as behind other tests' decodes. Longer than a scenario
    /// takes without waiting for its images (well under 200 ms), shorter than <c>WaitForAsync</c>'s default timeout
    /// (<see cref="LeakScenarioContext.DefaultTimeoutMs"/>).
    /// </summary>
    private const int HeldMilliseconds = 1500;

    [Theory]
    [InlineData("TextFieldsEdited")]
    [InlineData("BadgesShown")]
    [InlineData("ChipsShown")]
    // Shared icons drawn through icon slots: they hold nothing while queued, guarded here all the same.
    [InlineData("TabViewSwiped")]
    [InlineData("CoreTabViewSwiped")]
    [InlineData("SegmentedControlShown")]
    public void ScenarioClosesWithItsImagesLoadedWhenDecodesAreQueued(string name)
    {
        // Shared icons decode too, as on their first use in a process.
        SkUiImageCache.ClearMemoryCache();
        using var gate = new HeldDecodeGate(HeldMilliseconds);
        var (tracked, _) = MemoryLeakTests.Run(LeakScenarios.Find(name));
        // From now on a decode still queued stays queued, so the view it holds stays alive; loads that ran finish.
        gate.HoldForever();
        var survivors = LeakTracker.CollectNow(tracked);
        Assert.True(survivors.Count == 0, $"Still alive after the surfaces were disposed: {string.Join(", ", survivors)}");
    }

    /// <summary>
    /// <c>ImageFadingIn</c> warms the memory cache so its loads complete on the UI thread (headless, a load from a file
    /// completes on the thread pool and does not fade). Decodes queued for longer than <c>WaitForAsync</c>'s default
    /// timeout (behind other tests' decodes on a busy CI runner) left the warming loads running: the images then loaded
    /// from those loads, off the UI thread, and none faded in (CI on PR #181).
    /// </summary>
    [Fact]
    public void ImagesFadeInWhenTheCacheWarmsSlowerThanTheDefaultWait()
    {
        SkUiImageCache.ClearMemoryCache();
        // Queued until the run has waited well past the default timeout (rendered time: headless waits render frames), so
        // the warm-up would have given up even if the scenario rendered more before it.
        using var gate = new HeldDecodeGate(Timeout.Infinite);
        var released = TimeSpan.FromMilliseconds(LeakScenarioContext.DefaultTimeoutMs + 1000);
        var (tracked, _) = MemoryLeakTests.Run(LeakScenarios.Find("ImageFadingIn"), framed: time =>
        {
            if (time > released)
                gate.Release();
        });
        Assert.Empty(LeakTracker.CollectNow(tracked));
    }

    /// <summary>
    /// Takes every slot of the shared decode gate, as decodes of tests running in parallel do, and gives them back after
    /// <c>milliseconds</c> (<see cref="Timeout.Infinite"/>: when released or disposed): decodes queue until then.
    /// </summary>
    private sealed class HeldDecodeGate : IDisposable
    {
        private readonly SemaphoreSlim _gate = SkUiImageLoader.DecodeGate;
        private readonly Lock _sync = new();
        private readonly Timer _timer;
        private int _owned;
        private bool _heldForever;

        public HeldDecodeGate(int milliseconds)
        {
            Hold();
            _timer = new Timer(_ => Release(), null, milliseconds, Timeout.Infinite);
        }

        /// <summary>Takes the free slots again and keeps them until disposed (a timer callback already running gives none back).</summary>
        public void HoldForever()
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            lock (_sync)
                _heldForever = true;
            Hold();
        }

        private void Hold()
        {
            lock (_sync)
                while (_gate.Wait(0))
                    _owned++;
        }

        /// <summary>Gives the slots taken back, unless held forever.</summary>
        public void Release() => Release(force: false);

        private void Release(bool force)
        {
            lock (_sync)
            {
                if (_heldForever && !force)
                    return;
                if (_owned > 0)
                    _gate.Release(_owned);
                _owned = 0;
            }
        }

        public void Dispose()
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            _timer.Dispose();
            Release(force: true);
        }
    }
}
