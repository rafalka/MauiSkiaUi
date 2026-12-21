using System.Diagnostics;
using MauiSkiaUi.LeakTests;

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// GPU surfaces give their GL objects back when they go away (#235): each GPU root has its own GL thread, context and
/// <c>GRContext</c>, torn down when its page closes. Disposing the context only abandons it, which leaves every buffer and
/// texture Skia made to the driver; the emulator's GL driver (gfxstream) keeps its client-side copies in the app's native
/// heap for good, about 700 KB per visit of this check's page (more on larger pages). The check pushes and pops a page
/// of drawn roots with text and shapes, as software roots and as GPU roots (each GPU root must composite at least one
/// frame on its GL thread), and reads the native heap (<c>Debug.NativeHeapAllocatedSize</c>, after a .NET and a Java GC,
/// so bitmaps and render nodes are released) after every visit of a block of <see cref="Visits"/> software visits, then
/// GPU visits, then software visits again.
/// <para>
/// The heap is not compared at two points: on the emulator it steps up and down by several MB from one visit to the next
/// whatever the roots are (the platform's own GL caches and late native frees grow and shrink with each page), which
/// moved a block's endpoint difference by ±500 KB per visit and failed the check at random. A leak only ever raises the
/// heap's floor, so the check compares the lowest reading of the software block after the GPU visits with the lowest one
/// before them: what <see cref="Visits"/> GPU visits left behind, at most <see cref="MaxGrowthPerVisit"/> per visit. The
/// floors move by about 1 MB or less between blocks with the fix (around 100 KB per visit or less), and by about 5 MB
/// without it (SwiftShader emulator, trimmed net11, as CI runs it). There, after the warm-up visits, software visits
/// alone did not raise the floor (70 visits in a row stayed within the same few MB), so no software growth is
/// subtracted; a configuration whose runtime still grows by a few hundred KB per visit after the warm-up would count it
/// as GPU growth.
/// Drivers that free abandoned objects with their context pass with or without the fix. Passes trivially off Android.
/// </para>
/// </summary>
internal static class GpuSurfaceReleaseCheck
{
    private const string Name = "GpuSurfaceRelease";
    private const int WarmUpVisits = 3;
    private const int Visits = 10;
    private const long MaxGrowthPerVisit = 256 * 1024; // SwiftShader emulator, floor after GPU visits: ~500 KB without the fix, -110 to -40 KB with it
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
            // The floors of the software blocks around the GPU visits: what the GPU visits left behind (see the summary).
            var softwareBefore = await BlockAsync(navigation, gpu: false);
            var gpu = await BlockAsync(navigation, gpu: true);
            var softwareAfter = await BlockAsync(navigation, gpu: false);
            var blockProblem = softwareBefore.Problem ?? gpu.Problem ?? softwareAfter.Problem;
            if (blockProblem is not null)
                return new LeakResult(Name, LeakStatus.Fail, blockProblem, watch.Elapsed.TotalSeconds);
            var perVisit = (softwareAfter.Floor - softwareBefore.Floor) / Visits;
            var details = $"native heap floor (min-max) of {Visits} visits of {Roots} roots: software {Range(softwareBefore)}, "
                + $"GPU {Range(gpu)}, software {Range(softwareAfter)}; GPU visits add {perVisit / 1024} KB per visit "
                + $"(limit {MaxGrowthPerVisit / 1024} KB)";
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
    /// <summary>
    /// The lowest and highest native heap reading after each of <see cref="Visits"/> visits of one kind, or the problem
    /// that stopped them.
    /// </summary>
    private static async Task<(long Floor, long Peak, string? Problem)> BlockAsync(INavigation navigation, bool gpu)
    {
        var floor = long.MaxValue;
        var peak = long.MinValue;
        for (var visit = 0; visit < Visits; visit++)
        {
            if (await VisitAsync(navigation, gpu) is { } problem)
                return (0, 0, problem);
            var heap = await NativeHeapAfterGcAsync();
            floor = Math.Min(floor, heap);
            peak = Math.Max(peak, heap);
        }
        return (floor, peak, null);
    }

    private static string Range((long Floor, long Peak, string? Problem) block) => $"{block.Floor / 1024}-{block.Peak / 1024} KB";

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
