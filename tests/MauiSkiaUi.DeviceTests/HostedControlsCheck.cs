using MauiSkiaUi.LeakTests;
#if IOS || MACCATALYST
using MauiSkiaUi.Surfaces;
#endif

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// Hosted-control regression check (A6) with real handlers and platform views: Entry, Editor and WebView hosted in a
/// drawn scroller, in a nested horizontal scroller and in an expander. After each step, every native view is read back
/// from the platform (<see cref="SkUiMauiContentView.GetNativePlacement"/>) and compared with where the drawn tree
/// says it is: its frame, its visible part (scroll viewports) and whether it shows (snapshots, collapsed content).
/// Steps: first layout, instant scrolls of both scrollers, an animated scroll (snapshots on Android / Windows, live on
/// Apple) and the restore after it, a focused Entry staying live while scrolling, expanding and collapsing, replacing
/// a hosted control, and resizing a clipping ancestor and the scroller without an offset change. On Android also that a screen reader
/// can reach what each native view holds, there and on Apple that it can read a surface whose root is no element itself. On Apple also that a wheel, a
/// trackpad scroll and a pinch over each native view reach the drawn tree's recognizers, on a GPU and a software surface. What it cannot see
/// (the soft keyboard, IME composition, touch nesting in a WebView)
/// is on the manual checklist in docs/design/Testing.md. The comparison is
/// <see cref="SkUiMauiContentView.FindNativePlacementMismatch"/> (shared with the overlay demo page); its tolerance can
/// be overridden (<c>--placement-tolerance</c>) to prove the check fails on real mismatches.
/// </summary>
internal static class HostedControlsCheck
{
    public static async Task<LeakResult> RunAsync()
    {
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult("HostedControls", LeakStatus.Fail, "No navigation to host the check page.");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var problems = new List<string>();
        var steps = 0;
        ContentPage? page = null;
        var tolerance = SkUiMauiContentView.NativePlacementTolerance;
        if (DeviceTestOptions.Current.PlacementTolerance is { } overridden)
            SkUiMauiContentView.NativePlacementTolerance = overridden;
        try
        {
            var form = new Form();
            page = new ContentPage { Title = "Hosted controls", BackgroundColor = Colors.White, Content = form.Root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(1200); // first layout, handlers, the WebView's first load

            void Check(string step)
            {
                steps++;
                foreach (var (name, host) in form.Hosts)
                    if (host.FindNativePlacementMismatch() is { } mismatch)
                        problems.Add($"{step}: {name} {mismatch}");
            }

#if IOS || MACCATALYST
            void CheckPointerInput(string step)
            {
                steps++;
                foreach (var (name, host) in form.Hosts)
                    if (FindPointerInputGap(form.Root, host) is { } gap)
                        problems.Add($"{step}: {name} {gap}");
                if (FindGateProblem(form.Root) is { } gate)
                    problems.Add($"{step}: {gate}");
                // MAUI's recognizer for a PinchGestureRecognizer on the root is on the container and wins over another one there.
                if (form.Root.Handler?.PlatformView is UIKit.UIView container
                    && !container.Subviews.Any(view => (view.GestureRecognizers ?? []).Any(recognizer => recognizer is UIKit.UIPinchGestureRecognizer)))
                    problems.Add($"{step}: the surface has no pinch recognizer of its own");
                problems.AddRange(FindOverlayHitProblems(form).Select(problem => $"{step}: {problem}"));
            }
#endif

            Check("first layout");
#if IOS || MACCATALYST
            CheckPointerInput("pointer input");
#elif ANDROID
            steps++;
            foreach (var (name, host) in form.Hosts)
                if (!host.IsNativeHidden && FindReaderGap(form.Root, host) is { } gap)
                    problems.Add($"screen reader: {name} {gap}");
            problems.AddRange((await FindWrongStopsAsync(form)).Select(problem => $"screen reader: {problem}"));
#endif
            if (!form.InExpander.IsNativeHidden)
                problems.Add("first layout: the collapsed expander's Entry is not hidden");

            await form.Scroll.ScrollToAsync(0, 260, animated: false);
            await Task.Delay(150);
            Check("instant scroll");
            await form.Inner.ScrollToAsync(200, 0, animated: false);
            await Task.Delay(150);
            Check("inner scroll");

            // An animated scroll to the end: snapshot mode (Android / Windows) hides the visible native views and
            // draws bitmaps; live mode (Apple) keeps them placed. The motion must be seen, else nothing was checked.
            var visibleBefore = form.Hosts.Where(item => Visible(item.Host) && !item.Host.IsNativeHidden).ToList();
            var motion = await WatchMotionAsync(form.Scroll.ScrollToAsync(0, form.MaxScrollY, animated: true), form.Scroll, () =>
            {
                var pending = false;
                foreach (var (name, host) in visibleBefore)
                {
                    if (!host.UsesSnapshotWhileScrolling)
                    {
                        if (host.FindNativePlacementMismatch() is { } live)
                            problems.Add($"animated scroll (live): {name} {live}");
                    }
                    else if (!host.IsShowingSnapshot)
                    {
                        pending = true; // Windows captures asynchronously
                    }
                }
                return pending;
            });
            if (!motion.Seen)
                problems.Add("animated scroll: no motion observed, nothing was checked");
            else if (motion.Pending)
                problems.Add($"animated scroll: {string.Join(", ", visibleBefore.Where(item => item.Host.UsesSnapshotWhileScrolling && !item.Host.IsShowingSnapshot).Select(item => item.Name))} showed no snapshot while scrolling");
            steps++;
            await Task.Delay((int)SkUiMauiContentView.SnapshotRestoreDelay.TotalMilliseconds + 250);
            foreach (var (name, host) in form.Hosts)
                if (host.IsShowingSnapshot)
                    problems.Add($"after the animated scroll: {name} still shows its snapshot");
            Check("after the animated scroll");

            // A focused text field keeps its focus and stays live while its scroller moves (no typing into a hidden field).
            await form.Scroll.ScrollToAsync(0, 0, animated: false);
            await Task.Delay(150);
            form.Entry.Focus();
            await Task.Delay(500);
            if (!form.Entry.IsFocused)
            {
                problems.Add("focus: the hosted Entry did not take focus");
            }
            else
            {
                var lostFocus = false;
                var focusMotion = await WatchMotionAsync(form.Scroll.ScrollToAsync(0, 160, animated: true), form.Scroll, () =>
                {
                    if (!form.Entry.IsFocused)
                        lostFocus = true;
                    else if (form.EntryHost.IsShowingSnapshot)
                        problems.Add("focus: the focused Entry shows a snapshot while scrolling");
                    return true; // watch the whole motion
                });
                if (!focusMotion.Seen)
                    problems.Add("focus: no motion observed, nothing was checked");
                if (lostFocus || !form.Entry.IsFocused)
                    problems.Add("focus: the Entry lost focus while its scroller moved");
                await form.Scroll.ScrollToAsync(0, 0, animated: false);
                await Task.Delay(300);
                Check("focused Entry scrolled");
            }
            form.Entry.Unfocus();

            // The same tree on a new page: overlays detach with the closed page's surface and attach to the new one.
            var closed = page;
            page = null;
            await navigation.PopAsync(animated: false);
            closed.Content = null;
            if (MemoryLeakRunner.FocusSink is { } sink)
            {
                // Hand text focus to the test page's own field (see LeakScenarioContext.FocusAsync).
                sink.Focus();
                await Task.Delay(300);
                sink.Unfocus();
            }
            foreach (var (name, host) in form.Hosts)
                if (host.GetNativePlacement() is not null)
                    problems.Add($"page closed: {name} is still attached");
            page = new ContentPage { Title = "Hosted controls", BackgroundColor = Colors.White, Content = form.Root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(600);
            Check("page shown again");

            form.Expander.IsExpanded = true;
            await Task.Delay((int)form.Expander.AnimationLength + 400);
            if (form.InExpander.IsNativeHidden)
                problems.Add("expanded: the expander's Entry is still hidden");
            Check("expanded");
            form.Expander.IsExpanded = false;
            await Task.Delay((int)form.Expander.AnimationLength + 400);
            if (!form.InExpander.IsNativeHidden || form.InExpander.GetNativePlacement() is { IsShown: true })
                problems.Add("collapsed: the expander's Entry still shows");

            form.Replaced.Content = new Entry { Placeholder = "Replacement" };
            await Task.Delay(300);
            Check("content replaced");

            // A clipping ancestor shrinks over a native view that stays where it is: no offset change, and nothing arranged
            // again below the ancestor's child.
            await form.Scroll.ScrollToAsync(form.Clipping, ScrollToPosition.Start, animated: false);
            await Task.Delay(150);
            Check("clipping ancestor");
            form.Clipping.HeightRequest = 70;
            await Task.Delay(300);
            Check("clipping ancestor resized");

            // The scroller itself gets smaller, cutting through a native view, with the content still taller than it.
            await form.Scroll.ScrollToAsync(0, 0, animated: false);
            await Task.Delay(150);
            form.Scroll.VerticalOptions = LayoutOptions.Start;
            form.Scroll.HeightRequest = 30;
            await Task.Delay(300);
            Check("scroller resized");

#if ANDROID || IOS || MACCATALYST
            steps++;
            page = null;
            await navigation.PopAsync(animated: false);
            problems.AddRange((await FindHiddenSurfacesAsync(navigation)).Select(problem => $"screen reader: {problem}"));
#endif

#if IOS || MACCATALYST
            // A software surface has the same container but recognizers of its own.
            form = new Form();
            form.Root.HwAccelerated = false;
            page = new ContentPage { Title = "Hosted controls", BackgroundColor = Colors.White, Content = form.Root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(600);
            if (form.Root.Handler?.PlatformView is not UIKit.UIView software || software.Subviews.Any(view => view is SkUiMetalView))
                problems.Add("software surface: the page has none");
            Check("software surface");
            CheckPointerInput("software surface, pointer input");
#endif
        }
        catch (Exception exception)
        {
            problems.Add($"{exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            SkUiMauiContentView.NativePlacementTolerance = tolerance;
            if (page is not null)
                await navigation.PopAsync(animated: false);
        }
        var platform = OperatingSystem.IsAndroid() || OperatingSystem.IsWindows() ? "snapshots while scrolling" : "live while scrolling";
        return new LeakResult("HostedControls", problems.Count == 0 ? LeakStatus.Pass : LeakStatus.Fail,
            problems.Count == 0 ? $"{steps} steps: native frames, clips and visibility match the drawn tree ({platform})" : string.Join(" · ", problems.Distinct().Take(8)),
            watch.Elapsed.TotalSeconds);
    }

#if IOS || MACCATALYST
    /// <summary>
    /// What of the drawn tree's mouse and trackpad input UIKit would not offer with the pointer over a hosted native view: it asks the
    /// recognizers of the view under the pointer and of the views around it, so those of the drawn tree must be on one around both.
    /// </summary>
    private static string? FindPointerInputGap(SkUiView root, SkUiMauiContentView host)
    {
        if (host.Content?.Handler?.PlatformView is not UIKit.UIView native || root.Handler?.PlatformView is not UIKit.UIView container)
            return "has no native view";
        UIKit.UIScrollTypeMask scrolls = default;
        var pinches = false;
        for (var view = native.Superview; view is not null; view = view.Superview)
        {
            foreach (var recognizer in view.GestureRecognizers ?? [])
            {
                if (recognizer is UIKit.UIPanGestureRecognizer pan)
                    scrolls |= pan.AllowedScrollTypesMask;
                pinches |= recognizer is UIKit.UIPinchGestureRecognizer;
            }
            if (ReferenceEquals(view, container))
                return scrolls == UIKit.UIScrollTypeMask.All && pinches ? null : $"keeps the drawn tree from hearing of it (scrolls: {scrolls}, pinches: {pinches})";
        }
        return "is not in the surface's container";
    }

    /// <summary>
    /// Where the container is wrong about a hosted native view being under the pointer (<see cref="SkUiOverlayContainer.HitsOverlay"/>):
    /// its pinch recognizer begins only over one, and leaves drawn content to the surface's own.
    /// </summary>
    private static IEnumerable<string> FindOverlayHitProblems(Form form)
    {
        if (form.Root.Handler?.PlatformView is not SkUiOverlayContainer container)
        {
            yield return "the surface has no overlay container";
            yield break;
        }
        var hits = 0;
        foreach (var (name, host) in form.Hosts)
        {
            if (host.GetNativePlacement() is not { IsShown: true, Visible.Center: var center })
                continue;
            var point = new CoreGraphics.CGPoint(center.X, center.Y);
            if (!container.Bounds.Contains(point))
                continue; // below the window
            hits++;
            if (!container.HitsOverlay(point))
                yield return $"{name} is not found under the pointer";
        }
        if (hits == 0)
            yield return "no native view shows in the window, nothing was checked";
        if (container.HitsOverlay(new CoreGraphics.CGPoint(4, 4))) // the column's padding
            yield return "a drawn point counts as a native view";
    }

    /// <summary>
    /// Whether the surface's gesture gates (undecided while a button or finger is held) make the drawn tree's own mouse and trackpad
    /// recognizers wait for them, as they do a native scroller around the surface.
    /// </summary>
    private static string? FindGateProblem(SkUiView root)
    {
        if (root.Handler?.PlatformView is not UIKit.UIView container)
            return "the surface has no native view";
        var gates = container.Subviews.SelectMany(view => view.GestureRecognizers ?? []).OfType<SkUiNativeGestureGate>().ToList();
        if (gates.Count == 0)
            return "the surface has no gesture gate, nothing was checked";
        return gates.Any(gate => gate.Delegate is UIKit.UIGestureRecognizerDelegate rule
            && (container.GestureRecognizers ?? []).Any(input => rule.ShouldBeRequiredToFailBy(gate, input)))
            ? "the wheel, trackpad and pinch recognizers wait while a touch is held on the surface"
            : null;
    }
#endif

#if ANDROID || IOS || MACCATALYST
    /// <summary>
    /// Surfaces a screen reader could not read though it should, and the other way round, by MAUI's automation properties of the root: "not
    /// an element" is said of the root alone (the popups of the pickers say it), "excluded with children" of all it draws. Set before the
    /// surface shows, as the popups do, then later.
    /// </summary>
    private static async Task<List<string>> FindHiddenSurfacesAsync(INavigation navigation)
    {
        var problems = new List<string>();
        (bool? InTree, bool? Excluded)[] cases = [(false, null), (true, null), (null, true), (false, false)];
        foreach (var (inTree, excluded) in cases)
        {
            var root = new SkUiContentView { Content = new SkUiButton { Text = "Choice" } };
            Set(inTree, excluded);
            await navigation.PushAsync(new ContentPage { Title = "Surface", Content = root }, animated: false);
            await Task.Delay(300);
            Check("shown with");
            Set(null, null);
            Check("reset from");
            Set(inTree, excluded);
            Check("changed to");
            root.IsAccessibilityEnabled = false;
            CheckOff();
            root.IsAccessibilityEnabled = true;
            Check("switched off and on with");
            await navigation.PopAsync(animated: false);

            void Set(bool? isInTree, bool? isExcluded)
            {
                AutomationProperties.SetIsInAccessibleTree(root, isInTree);
                AutomationProperties.SetExcludedWithChildren(root, isExcluded);
            }

            void Check(string step)
            {
                var isHidden = AutomationProperties.GetExcludedWithChildren(root) == true;
#if ANDROID
                var isRead = root.Handler?.PlatformView is SkUiOverlayContainer { IsImportantForAccessibility: true };
#else
                var isRead = root.Handler?.PlatformView is UIKit.UIView { IsAccessibilityElement: false, AccessibilityElementsHidden: false };
#endif
                if (isRead == isHidden)
                    problems.Add($"a surface {step} IsInAccessibleTree={inTree}, ExcludedWithChildren={excluded} is {(isHidden ? "read" : "not read")}");
            }

            // With accessibility off for the surface, the native view gets what MAUI gives any view.
            void CheckOff()
            {
#if ANDROID
                var expected = excluded == true ? Android.Views.ImportantForAccessibility.NoHideDescendants
                    : inTree == true ? Android.Views.ImportantForAccessibility.Yes : Android.Views.ImportantForAccessibility.No;
                var isMapped = root.Handler?.PlatformView is SkUiOverlayContainer container && container.ImportantForAccessibility == expected;
#else
                var isMapped = root.Handler?.PlatformView is UIKit.UIView container
                    && (inTree is null || container.IsAccessibilityElement == inTree) && (excluded is null || container.AccessibilityElementsHidden == excluded);
#endif
                if (!isMapped)
                    problems.Add($"a surface with accessibility off does not have MAUI's values for IsInAccessibleTree={inTree}, ExcludedWithChildren={excluded}");
            }
        }
        return problems;
    }
#endif

#if ANDROID
    /// <summary>
    /// What keeps a screen reader out of a hosted native view: Android gives a service only the nodes of views that are important for
    /// accessibility, which a border or a layout is not, so the view that clips it is listed, and has the views to read as its children.
    /// </summary>
    private static string? FindReaderGap(SkUiView root, SkUiMauiContentView host)
    {
        if ((root.Handler?.PlatformView as SkUiOverlayContainer)?.FindOverlayClip(host) is not { } clip)
            return "has no clip view";
        if (!clip.IsImportantForAccessibility)
            return "is in a view Android gives services no node for";
        using var node = clip.CreateAccessibilityNodeInfo();
        return node is { ChildCount: > 0 } ? null : "has nothing a service can reach";
    }

    /// <summary>
    /// Whether a reader stops at the hosted texts that have something to read and at no other. The layout they are in has an
    /// <c>AutomationId</c>, which makes it important to Android, though it is no stop; so does an empty label's, which MAUI writes into the
    /// native description. Texts set and emptied later must count from the change that Android reports up the native tree. No service runs
    /// here, so Android itself stays silent: the check says that a reader runs, and reports the change.
    /// </summary>
    private static async Task<List<string>> FindWrongStopsAsync(Form form)
    {
        var problems = new List<string>();
        if (!OperatingSystem.IsAndroidVersionAtLeast(28))
            return problems;
        if (form.Root.Handler?.PlatformView is not SkUiOverlayContainer { Accessibility: { } accessibility } container
            || container.FindOverlayClip(form.Texts) is not { } clip)
            return ["the hosted texts have no clip view"];
        try
        {
            SkUiScreenReader.Override = true;
            accessibility.FindReader();
            clip.ReadingStops.Mark();
            Expect(form.Text, true, "a hosted label is no stop");
            Expect(form.DescribedText, true, "a hosted label with only a description is no stop");
            Expect(form.EmptyText, false, "an empty hosted label with an AutomationId is a stop");
            Expect(form.OwnStop, true, "a label the app marked is no stop");

            form.Text.Text = "";
            form.EmptyText.Text = "Text that came later";
            foreach (var label in new[] { form.Text, form.EmptyText })
                if (label.Handler?.PlatformView is Android.Views.View { Parent: { } parent } view)
                    parent.NotifySubtreeAccessibilityStateChanged(view, view, Android.Views.Accessibility.ContentChangeTypes.Text);
            await Task.Delay(200);
            Expect(form.Text, false, "a hosted label that was emptied is still a stop");
            Expect(form.EmptyText, true, "a hosted label that got its text later is no stop");

            accessibility.ClearReadingStops();
            Expect(form.DescribedText, false, "a hosted label is still marked as a stop without a reader");
            Expect(form.OwnStop, true, "the mark the app set was taken back");
        }
        finally
        {
            SkUiScreenReader.Override = null;
            accessibility.FindReader();
        }
        return problems;

        void Expect(Label label, bool isStop, string problem)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(28)
                && (label.Handler?.PlatformView is Android.Views.View { ScreenReaderFocusable: true }) != isStop)
                problems.Add(problem);
        }
    }
#endif

    /// <summary>
    /// Runs <paramref name="check"/> at once (the scroll starts synchronously) and on every frame while
    /// <paramref name="scroll"/> moves, until it returns false or the motion ends; then awaits the scroll.
    /// <c>Seen</c>: the scroller was seen moving; <c>Pending</c>: the last check still waited for something.
    /// </summary>
    private static async Task<(bool Seen, bool Pending)> WatchMotionAsync(Task scrolled, SkUiScrollView scroll, Func<bool> check)
    {
        var seen = false;
        var pending = false;
        for (var waited = 0; scroll.IsScrolling && waited < 2000; waited += 16)
        {
            seen = true;
            pending = check();
            if (!pending)
                break;
            await Task.Delay(16);
        }
        await scrolled;
        return (seen, pending);
    }

    private static bool Visible(SkUiMauiContentView host)
    {
        var visible = host.ComputeRootRelativeFrame().Intersect(host.ComputeRootRelativeClip());
        return visible.Width > 0 && visible.Height > 0;
    }

    /// <summary>
    /// The check page: a drawn scroller with an Entry, an Editor, a horizontal scroller holding an Entry, a collapsed
    /// expander holding an Entry, a WebView, an Entry that gets replaced, an Entry under an ancestor with
    /// <see cref="SkUiView.ClipToBounds"/>, a Border holding a Button and a layout of texts, with drawn rows between them.
    /// </summary>
    private sealed class Form
    {
        public Form()
        {
            Entry = new Entry { Placeholder = "Hosted Entry" };
            EntryHost = Host(Entry, 44);
            var editor = Host(new Editor { Text = "Hosted Editor\nsecond line\nthird line" }, 110);
            var inInner = Host(new Entry { Placeholder = "Entry in a horizontal scroller" }, 44);
            inInner.WidthRequest = 160;
            Inner = new SkUiScrollView
            {
                Orientation = ScrollOrientation.Horizontal, HeightRequest = 56,
                Content = new SkUiHorizontalStackLayout { Spacing = 8, Children = { Row(250, 44), inInner, Row(500, 44) } }
            };
            InExpander = Host(new Entry { Placeholder = "Entry in an expander" }, 44);
            Expander = new SkUiExpander
            {
                Header = new SkUiLabel { Text = "Expander", FontSize = 16, TextColor = LeakColors.Ink, HeightRequest = 40, Padding = new Thickness(8) },
                Content = InExpander
            };
            var web = Host(new WebView { Source = new HtmlWebViewSource { Html = "<html><body style='font:20px sans-serif;background:#cde'><h2>Hosted WebView</h2><p>Line</p><p>Line</p><p>Line</p></body></html>" } }, 180);
            Replaced = Host(new Entry { Placeholder = "Entry to replace" }, 44);
            var clipped = Host(new Entry { Placeholder = "Entry in a clipping ancestor" }, 44);
            Clipping = new SkUiContentView
            {
                ClipToBounds = true, HeightRequest = 100,
                Content = new SkUiVerticalStackLayout { Children = { Row(0, 60), clipped } }
            };
            SemanticProperties.SetDescription(DescribedText, "Described");
            Texts = Host(new VerticalStackLayout { AutomationId = "Texts", Children = { Text, DescribedText, EmptyText, OwnStop } }, 100);
#if ANDROID
            OwnStop.HandlerChanged += (_, _) =>
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(28) && OwnStop.Handler?.PlatformView is Android.Views.View view)
                    view.ScreenReaderFocusable = true;
            };
#endif
            var border = Host(new Border { Content = new Button { Text = "Button in a border" } }, 60);
            var stack = new SkUiVerticalStackLayout
            {
                Spacing = 10, Padding = new Thickness(12),
                Children = { EntryHost, Row(0, 120), editor, Row(0, 80), Inner, Row(0, 80), Expander, Row(0, 80), web, Row(0, 80), Replaced, Row(0, 80), Clipping, border, Texts, Row(0, 900) }
            };
            _column = stack;
            Scroll = new SkUiScrollView { Content = stack };
            Root = new SkUiContentView { Background = Colors.White, Content = Scroll };
            Hosts = [("Entry", EntryHost), ("Editor", editor), ("inner Entry", inInner), ("expander Entry", InExpander), ("WebView", web), ("replaced Entry", Replaced), ("clipped Entry", clipped), ("Border", border), ("texts", Texts)];
        }

        /// <summary>
        /// A native layout with an <c>AutomationId</c> that holds a text, one with only a description, an empty one with an <c>AutomationId</c>
        /// and one the app marked as a reading stop itself (Android).
        /// </summary>
        public SkUiMauiContentView Texts { get; }

        public Label Text { get; } = new() { Text = "Hosted text" };

        public Label DescribedText { get; } = new();

        public Label EmptyText { get; } = new() { AutomationId = "EmptyText" };

        public Label OwnStop { get; } = new() { Text = "Own stop" };

        private readonly SkUiVerticalStackLayout _column;

        public SkUiContentView Root { get; }

        /// <summary>The scroll offset of the column's end.</summary>
        public double MaxScrollY => Math.Max(0, _column.Height - Scroll.Height);
        public SkUiScrollView Scroll { get; }
        public SkUiScrollView Inner { get; }
        public SkUiExpander Expander { get; }
        public SkUiContentView Clipping { get; }
        public Entry Entry { get; }
        public SkUiMauiContentView EntryHost { get; }
        public SkUiMauiContentView InExpander { get; }
        public SkUiMauiContentView Replaced { get; }
        public List<(string Name, SkUiMauiContentView Host)> Hosts { get; }

        private static SkUiMauiContentView Host(View content, double height) => new() { Content = content, HeightRequest = height };

        private static SkUiBox Row(double width, double height)
        {
            var box = new SkUiBox { Color = LeakColors.Surface, HeightRequest = height };
            if (width > 0)
                box.WidthRequest = width;
            return box;
        }
    }
}
