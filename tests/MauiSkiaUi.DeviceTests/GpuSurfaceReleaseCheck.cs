using System.Diagnostics;
using MauiSkiaUi.LeakTests;

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// GPU surfaces give their GL objects back when they go away (#235): each GPU root has its own GL thread, context and
/// <c>GRContext</c>, torn down when its page closes. Disposing the context only abandons it, which leaves every buffer and
/// texture Skia made to the driver; the emulator's GL driver (gfxstream) keeps its client-side copies in the app's native
/// heap for good, about 700 KB per visit of this check's page (more on larger pages). The check pushes and pops a page
/// of drawn roots with text and shapes, as software roots and as GPU roots (each GPU root must composite at least one
/// frame on its GL thread), and reads the native heap (<c>Debug.NativeHeapAllocatedSize</c>, after a .NET and a
/// Java GC, so bitmaps and render nodes are released) around blocks of <see cref="Visits"/> software, GPU and again
/// software visits. What the runtime and the page itself leave per visit shows in every block (CoreCLR's JIT and runtime
/// data grow a few hundred KB per visit for a while on .NET 11), so only what a GPU visit adds on top of the software
/// visits around it counts: at most <see cref="MaxGrowthPerVisit"/> per visit. Drivers that free abandoned objects with
/// their context pass with or without the fix. Passes trivially off Android.
/// </summary>
internal static class GpuSurfaceReleaseCheck
{
    private const string Name = "GpuSurfaceRelease";
    private const int WarmUpVisits = 3;
    private const int Visits = 10;
    private const long MaxGrowthPerVisit = 256 * 1024; // emulator, GPU on top of software: ~690-860 KB without the fix, ~0 with it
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
                var problem = await VisitAsync(navigation, gpu: false) ?? await VisitAsync(navigation, gpu: true);
                if (problem is not null)
                    return new LeakResult(Name, LeakStatus.Fail, problem, watch.Elapsed.TotalSeconds);
            }
            // Software visits before and after the GPU visits: steady runtime growth over time cancels out, and what one
            // visit frees late (Java finalizers, native allocation registries) only spills over at the block edges.
            var softwareBefore = await BlockAsync(navigation, gpu: false);
            var gpu = await BlockAsync(navigation, gpu: true);
            var softwareAfter = await BlockAsync(navigation, gpu: false);
            var blockProblem = softwareBefore.Problem ?? gpu.Problem ?? softwareAfter.Problem;
            if (blockProblem is not null)
                return new LeakResult(Name, LeakStatus.Fail, blockProblem, watch.Elapsed.TotalSeconds);
            var software = (softwareBefore.PerVisit + softwareAfter.PerVisit) / 2;
            var excess = gpu.PerVisit - software;
            var details = $"native heap per visit of {Roots} roots: GPU {gpu.PerVisit / 1024} KB, software "
                + $"{softwareBefore.PerVisit / 1024} / {softwareAfter.PerVisit / 1024} KB (before / after), {Visits} visits each; "
                + $"GPU adds {excess / 1024} KB (limit {MaxGrowthPerVisit / 1024} KB)";
            return new LeakResult(Name, excess <= MaxGrowthPerVisit ? LeakStatus.Pass : LeakStatus.Fail, details, watch.Elapsed.TotalSeconds);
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
    /// <summary>Native heap growth per visit over <see cref="Visits"/> visits of one kind, or the problem that stopped them.</summary>
    private static async Task<(long PerVisit, string? Problem)> BlockAsync(INavigation navigation, bool gpu)
    {
        var before = await NativeHeapAfterGcAsync();
        for (var visit = 0; visit < Visits; visit++)
        {
            if (await VisitAsync(navigation, gpu) is { } problem)
                return (0, problem);
        }
        return ((await NativeHeapAfterGcAsync() - before) / Visits, null);
    }

    /// <summary>Pushes a page of drawn roots (GPU or software), lets them draw, pops it. Returns a problem, or <c>null</c>.</summary>
    private static async Task<string?> VisitAsync(INavigation navigation, bool gpu)
    {
        var page = new ContentPage { Title = gpu ? "GPU surfaces" : "Software surfaces", BackgroundColor = Colors.White };
        var column = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(10) };
        var roots = new List<SkUiView>();
        for (var index = 0; index < Roots; index++)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 4, HwAccelerated = gpu };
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
            // Every GPU root must draw on its GL thread: a root that never made its GRContext leaves nothing behind, so the
            // check would pass without testing anything (a slow device, or a root that fell back to software).
            var wait = Stopwatch.StartNew();
            while (roots.Any(root => !HasDrawn(root, gpu)))
            {
                if (wait.Elapsed > FrameTimeout)
                    return $"a {(gpu ? "GPU" : "software")} root did not draw within {FrameTimeout.TotalSeconds:0} s (the check tests nothing)";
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

    private static bool HasDrawn(SkUiView root, bool gpu) =>
        root.Handler is SkUiViewHandler handler && handler.RendersOffUiThread == gpu && (!gpu || handler.RenderStatistics.Frames > 0);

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
