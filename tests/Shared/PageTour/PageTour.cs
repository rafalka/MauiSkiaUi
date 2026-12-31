using System.Diagnostics;
using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiTour;

/// <summary>
/// Scripted smoke run (<c>SKUI_TOUR=1</c>): opens every page of an app in turn, scrolls its scrollers to the end and
/// back, opens and closes its first shown drawn picker of each layer, and writes every exception (also first-chance ones the code catches)
/// to stdout with the page it happened on.
/// <c>SKUI_TOUR_DWELL</c>: milliseconds each page stays open (default 1200). The app quits when done.
/// <see href="../../../scripts/page_tour.sh">scripts/page_tour.sh</see> runs it on Windows and summarizes the log.
/// Linked into the demo and samples apps.
/// </summary>
internal static class PageTour
{
    private const string FirstChance = "first-chance";
    private const int DefaultDwell = 1200;
    private static readonly object Gate = new();
    [ThreadStatic] private static bool _inLog;
    private static string _page = "startup";
    private static bool _started;
    private static bool _hooked;

#if ANDROID
    /// <summary>
    /// Scripted runs: string extras named <c>SKUI_*</c> become environment variables, e.g.
    /// <c>adb shell am start -n …/crc….MainActivity -e SKUI_TOUR 1</c> (environment variables cannot be set for an Android app from
    /// outside). Call it first thing in the main activity's <c>OnCreate</c>, before the shell is created.
    /// </summary>
    public static void ReadExtras(Android.Content.Intent? intent)
    {
        if (intent?.Extras is { } extras)
            foreach (var key in extras.KeySet() ?? [])
                if (key.StartsWith("SKUI_", StringComparison.Ordinal) && extras.GetString(key) is { } value)
                    Environment.SetEnvironmentVariable(key, value);
        HookExceptionsIfRequested();
    }
#endif

    /// <summary>Read each time: on Android the variable is set when the activity starts, after the app's <c>CreateMauiApp</c>.</summary>
    public static bool Requested => Environment.GetEnvironmentVariable("SKUI_TOUR") == "1";

    /// <summary>One page: <paramref name="Open"/> navigates to it, <paramref name="Close"/> (optional) back.</summary>
    public sealed record Step(string Name, Func<Task> Open, Func<Task>? Close = null);

    /// <summary>Logs exceptions from now on; call first thing in <c>CreateMauiApp</c>, so startup is covered too.</summary>
    public static void HookExceptionsIfRequested()
    {
        if (!Requested || _hooked) return;
        _hooked = true;
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => Log(FirstChance, e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("UNHANDLED", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log("UNOBSERVED", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>Runs <paramref name="steps"/> once <paramref name="shell"/> is loaded.</summary>
    public static void StartIfRequested(Shell shell, Func<IReadOnlyList<Step>> steps)
    {
        if (Requested)
            shell.Loaded += (_, _) => Run(shell, steps());
    }

    private static async void Run(Shell shell, IReadOnlyList<Step> steps)
    {
        if (_started) return;
        _started = true;
#if WINDOWS
        // Keeps the tour going after an exception that would otherwise end the app.
        Microsoft.UI.Xaml.Application.Current.UnhandledException += (_, e) =>
        {
            Log("UNHANDLED-UI", e.Exception);
            e.Handled = true;
        };
#endif
        var dwell = int.TryParse(Environment.GetEnvironmentVariable("SKUI_TOUR_DWELL"), out var ms) ? ms : DefaultDwell;
        Console.WriteLine($"[Tour] steps {steps.Count}");
        await Task.Delay(1500);
        foreach (var step in steps)
        {
            _page = step.Name;
            Console.WriteLine($"[Tour] open {step.Name}");
            try
            {
                await step.Open();
                await Task.Delay(dwell);
                await ScrollAll(shell.CurrentPage);
                await Task.Delay(300);
                await OpenPicker(shell.CurrentPage);
                if (step.Close is not null)
                    await step.Close();
            }
            catch (Exception ex)
            {
                Log("STEP-FAILED", ex);
            }
        }
        _page = "end";
        Console.WriteLine("[Tour] done");
        await Task.Delay(500);
        Application.Current?.Quit();
    }

    private static void Log(string kind, Exception? ex)
    {
        if (_inLog || ex is null) return;
        _inLog = true;
        try
        {
            // A first-chance exception's own trace has only the throwing frame: the current stack shows who threw it.
            // Cancellations are frequent and known by their type alone (page_tour.sh): no stack, whose line numbers read PDBs.
            var firstChance = kind == FirstChance;
            var stack = "";
            if (!firstChance || ex is not OperationCanceledException)
            {
                var trace = firstChance ? new StackTrace(2, true).ToString() : new StackTrace(ex, true).ToString();
                stack = "\n" + string.Join("\n", trace.Split('\n').Take(firstChance ? 25 : 14));
            }
            lock (Gate)
                Console.WriteLine($"[Tour] {kind} on '{_page}' thread {Environment.CurrentManagedThreadId}: {ex.GetType().FullName}: {ex.Message}{stack}\n[Tour] end");
        }
        catch
        {
            // Logging must never throw into the code that raised the exception.
        }
        finally
        {
            _inLog = false;
        }
    }

    private static async Task ScrollAll(Page? page)
    {
        if (page is null) return;
        foreach (var element in Descendants(page))
        {
            try
            {
                switch (element)
                {
                    // Offsets past the end are clamped, on both axes (also the one a scroller does not scroll).
                    case SkUiScrollView scroll:
                        await scroll.ScrollToAsync(1e6, 1e6, false);
                        await Task.Delay(150);
                        await scroll.ScrollToAsync(0, 0, false);
                        break;
                    case SkUiCoreScrollView scroll:
                        await scroll.ScrollToAsync(1e6, 1e6, false);
                        await Task.Delay(150);
                        await scroll.ScrollToAsync(0, 0, false);
                        break;
                    case SkUiCollectionView list:
                        await list.ScrollToAsync(1e6, false);
                        await Task.Delay(150);
                        await list.ScrollToAsync(0, false);
                        break;
                    case SkUiCarouselView carousel when carousel.ItemCount > 1:
                        var position = carousel.Position;
                        await carousel.ScrollToIndex(carousel.ItemCount - 1, false);
                        await Task.Delay(150);
                        await carousel.ScrollToIndex(Math.Clamp(position, 0, carousel.ItemCount - 1), false);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log("SCROLL-FAILED", ex);
            }
        }
    }

    /// <summary>
    /// Opens the page's first shown drawn picker of each layer (SkUi, Core) and closes it again, preferring one on the app's
    /// presenter: its popup (on Windows a Community Toolkit popup with a rounded, clipped drawn surface) is the one native
    /// window the tour reaches without taps. A picker that refuses to open (its <c>IsOpen</c> written back to false) is
    /// logged as a miss, so a page is not counted as covered when no popup showed.
    /// </summary>
    private static async Task OpenPicker(Page? page)
    {
        if (page is null) return;
        var shown = ShownDescendants(page).ToList();
        var skui = shown.OfType<SkUiPickerBase>().Where(p => p is { IsEnabled: true, Width: > 0 })
            .OrderBy(p => p.PopupPresenter is null ? 0 : 1).FirstOrDefault();
        var core = shown.OfType<SkUiCorePickerBase>().Where(p => p is { IsEnabled: true, Frame.Width: > 0 })
            .OrderBy(p => p.PopupPresenter is null ? 0 : 1).FirstOrDefault();
        if (skui is not null)
            await OpenAndClose(skui.AutomationId ?? skui.GetType().Name, () => skui.IsOpen, value => skui.IsOpen = value);
        if (core is not null)
            await OpenAndClose(core.AutomationId ?? core.GetType().Name, () => core.IsOpen, value => core.IsOpen = value);
    }

    private static async Task OpenAndClose(string name, Func<bool> isOpen, Action<bool> setOpen)
    {
        try
        {
            Console.WriteLine($"[Tour] picker {name}");
            setOpen(true);
            await Task.Delay(800);
            if (!isOpen())
                Console.WriteLine($"[Tour] picker {name} did not open");
            setOpen(false);
            await Task.Delay(400);
        }
        catch (Exception ex)
        {
            Log("PICKER-FAILED", ex);
        }
    }

    /// <summary>The visual tree without the subtrees of hidden elements (a hidden pane or tab, a collapsed Core node).</summary>
    private static IEnumerable<IVisualTreeElement> ShownDescendants(IVisualTreeElement root)
    {
        var stack = new Stack<IVisualTreeElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var element = stack.Pop();
            if (element is VisualElement { IsVisible: false } or SkUiCoreNode { IsVisible: false })
                continue;
            yield return element;
            foreach (var child in element.GetVisualChildren().ToList())
                stack.Push(child);
        }
    }

    /// <summary>The visual tree: also the Core nodes under an <see cref="SkUiCoreHost"/>, which are not logical children.</summary>
    private static IEnumerable<IVisualTreeElement> Descendants(IVisualTreeElement root)
    {
        var stack = new Stack<IVisualTreeElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var element = stack.Pop();
            yield return element;
            foreach (var child in element.GetVisualChildren().ToList())
                stack.Push(child);
        }
    }
}
