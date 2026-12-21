using System.Diagnostics;
using MauiSkiaUi.LeakTests;

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// GPU surfaces give their GL objects back when they go away (#235): each GPU root has its own GL thread, context and
/// <c>GRContext</c>, torn down when its page closes. Disposing the context only abandons it, which leaves every buffer and
/// texture Skia made to the driver; the emulator's GL driver (gfxstream) keeps its client-side copies in the app's native
/// heap for good, about 700 KB per visit of this check's page (more on larger pages). The check pushes and pops a page
/// of GPU roots with text and shapes, warms up (each root must composite at least one frame on its GL thread), then
/// measures the native heap
/// (<c>Debug.NativeHeapAllocatedSize</c>, after a .NET and a Java GC, so bitmaps and render nodes are released) over
/// <see cref="Visits"/> more visits: it must not grow by more than <see cref="MaxGrowthPerVisit"/> per visit. Drivers that
/// free abandoned objects with their context pass with or without the fix. Passes trivially off Android.
/// </summary>
internal static class GpuSurfaceReleaseCheck
{
    private const string Name = "GpuSurfaceRelease";
    private const int WarmUpVisits = 3;
    private const int Visits = 10;
    private const long MaxGrowthPerVisit = 256 * 1024; // measured: ~700 KB per visit without the fix, ~1 KB with it (emulator)
    private const int Roots = 3;
    private const int LabelsPerRoot = 24;
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(5);

    public static async Task<LeakResult> RunAsync()
    {
#if ANDROID
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult(Name, LeakStatus.Fail, "No navigation to host the check page.");
        var watch = Stopwatch.StartNew();
        try
        {
            for (var visit = 0; visit < WarmUpVisits; visit++)
            {
                if (await VisitAsync(navigation) is { } problem)
                    return new LeakResult(Name, LeakStatus.Fail, problem, watch.Elapsed.TotalSeconds);
            }
            var before = await NativeHeapAfterGcAsync();
            for (var visit = 0; visit < Visits; visit++)
            {
                if (await VisitAsync(navigation) is { } problem)
                    return new LeakResult(Name, LeakStatus.Fail, problem, watch.Elapsed.TotalSeconds);
            }
            var after = await NativeHeapAfterGcAsync();
            var perVisit = (after - before) / Visits;
            var details = $"native heap {before / 1024} KB -> {after / 1024} KB over {Visits} visits of {Roots} GPU roots "
                + $"({perVisit / 1024} KB per visit, limit {MaxGrowthPerVisit / 1024} KB)";
            return new LeakResult(Name, perVisit <= MaxGrowthPerVisit ? LeakStatus.Pass : LeakStatus.Fail, details, watch.Elapsed.TotalSeconds);
        }
        catch (Exception exception)
        {
            return new LeakResult(Name, LeakStatus.Fail, $"{exception.GetType().Name}: {exception.Message}", watch.Elapsed.TotalSeconds);
        }
#else
        await Task.CompletedTask;
        return new LeakResult(Name, LeakStatus.Pass, "Android only");
#endif
    }

#if ANDROID
    /// <summary>Pushes a page of GPU roots, lets them draw, pops it. Returns a problem, or <c>null</c>.</summary>
    private static async Task<string?> VisitAsync(INavigation navigation)
    {
        var page = new ContentPage { Title = "GPU surfaces", BackgroundColor = Colors.White };
        var column = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(10) };
        var roots = new List<SkUiView>();
        for (var index = 0; index < Roots; index++)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 4 };
            for (var label = 0; label < LabelsPerRoot; label++)
                stack.Children.Add(new SkUiLabel { Text = $"Root {index}, line {label}: the quick brown fox jumps over the lazy dog" });
            stack.Children.Add(new SkUiButton { Text = $"Button {index}" });
            roots.Add(stack);
            column.Children.Add(stack);
        }
        page.Content = new ScrollView { Content = column };
        await navigation.PushAsync(page, animated: false);
        try
        {
            // Every root must draw on its GL thread: a root that never made its GRContext leaves nothing behind, so the check
            // would pass without testing anything (a slow device, or a software surface).
            var wait = Stopwatch.StartNew();
            while (roots.Any(root => !HasDrawnOnGpu(root)))
            {
                if (wait.Elapsed > FrameTimeout)
                    return $"a root did not composite a GPU frame within {FrameTimeout.TotalSeconds:0} s (the check tests nothing)";
                await Task.Delay(50);
            }
            await Task.Delay(300); // a few more frames
        }
        finally
        {
            await navigation.PopAsync(animated: false);
        }
        await Task.Delay(300); // GL threads exit on detach
        return null;
    }

    private static bool HasDrawnOnGpu(SkUiView root) =>
        root.Handler is SkUiViewHandler { RendersOffUiThread: true } handler && handler.RenderStatistics.Frames > 0;

    private static async Task<long> NativeHeapAfterGcAsync()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // Bitmaps, render nodes and surface textures free their native memory when Java collects them.
            Java.Lang.Runtime.GetRuntime()?.Gc();
            Java.Lang.Runtime.GetRuntime()?.RunFinalization();
            await Task.Delay(100);
        }
        GC.Collect();
        return Android.OS.Debug.NativeHeapAllocatedSize;
    }
#endif
}
