using MauiSkiaUi.Core;
using MauiSkiaUi.LeakTests;

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// What the platform's own accessibility objects say of radio groups and expanders (1.23), on both layers and with no screen reader running:
/// a radio button's place in its group, and the expanded state, before and after the platform's expand. Headless tests stop at the drawn tree.
/// Android builds the elements only while something uses accessibility: TalkBack, or <c>adb shell uiautomator events</c>; else not checked.
/// </summary>
internal static class ScreenReaderStateCheck
{
    private const string Name = "ScreenReaderState";
    private const int RadioCount = 3;

    /// <summary>What the run could not check, for the result; empty: nothing.</summary>
    private static string _note = "";

    public static async Task<LeakResult> RunAsync()
    {
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult(Name, LeakStatus.Fail, "No navigation to host the check page.");
#if ANDROID
        if ((Android.App.Application.Context.GetSystemService(Android.Content.Context.AccessibilityService) as Android.Views.Accessibility.AccessibilityManager)?.IsEnabled != true)
            return new LeakResult(Name, LeakStatus.Pass, "NOT CHECKED: nothing uses accessibility (run \"adb shell uiautomator events\" meanwhile)");
#endif
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var problems = new List<string>();
        _note = "";
        ContentPage? page = null;
        try
        {
            var radios = Enumerable.Range(1, RadioCount).Select(static index => new SkUiRadioButton { Content = $"Radio {index}" }).ToArray();
            var coreRadios = Enumerable.Range(1, RadioCount).Select(static _ => new SkUiCoreRadioButton()).ToArray();
            using var group = SkUiCoreRadioButtons.Group(coreRadios);
            var coreColumn = new SkUiCoreVerticalStackLayout();
            foreach (var radio in coreRadios)
                coreColumn.Add(radio);
            var expander = new SkUiExpander { Header = new SkUiLabel { Text = "Expander" }, Content = new SkUiLabel { Text = "Content" } };
            var coreExpander = new SkUiCoreExpander { Header = new SkUiCoreLabel().SetText("Core expander"), Content = new SkUiCoreLabel().SetText("Core content") };
            var disabled = new SkUiExpander { Header = new SkUiLabel { Text = "Disabled" }, Content = new SkUiLabel { Text = "Content" }, IsEnabled = false };
            var radioColumn = new SkUiVerticalStackLayout();
            foreach (var radio in radios)
                radioColumn.Children.Add(radio);
            var root = new SkUiVerticalStackLayout
            {
                Spacing = 10, Padding = 10,
                Children = { radioColumn, new SkUiCoreHost().SetContent(coreColumn), expander, new SkUiCoreHost().SetContent(coreExpander), disabled }
            };
            page = new ContentPage { Title = "Screen reader state", BackgroundColor = Colors.White, Content = root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(500);

            if (ContainerOf(root) is not { } container)
                problems.Add("no surface container");
            else
            {
                CheckRadios(container, root, radios, problems);
                CheckRadios(container, root, coreRadios, problems);
                await CheckExpander("SkUiExpander", container, root, expander.HeaderHost, () => expander.IsExpanded, problems);
                await CheckExpander("SkUiCoreExpander", container, root, coreExpander.HeaderHost, () => coreExpander.IsExpanded, problems);
                CheckDisabled(container, root, disabled.HeaderHost, problems);
#if ANDROID
                CheckOldReader(container, root, radios, expander.HeaderHost, problems);
#endif
            }
        }
        catch (Exception exception)
        {
            problems.Add($"{exception.GetType().Name}: {exception.Message.Split('\n')[0]}");
        }
        finally
        {
            if (page is not null)
                await navigation.PopAsync(animated: false);
        }
        return new LeakResult(Name, problems.Count == 0 ? LeakStatus.Pass : LeakStatus.Fail,
            problems.Count == 0 ? "radio buttons have their places and expanders their state in the platform's accessibility objects" + _note : string.Join(" · ", problems.Take(8)),
            watch.Elapsed.TotalSeconds);
    }

#if ANDROID
    private static SkUiOverlayContainer? ContainerOf(SkUiView root)
    {
        for (var view = root.Handler?.PlatformView as Android.Views.View; view is not null; view = view.Parent as Android.Views.View)
            if (view is SkUiOverlayContainer container)
                return container;
        return null;
    }

    private static Android.Views.Accessibility.AccessibilityNodeInfo? Node(SkUiOverlayContainer container, int id) =>
        container.AccessibilityNodeProvider?.CreateAccessibilityNodeInfo(id);

    /// <summary>The drawn tree the provider built (asked for the surface's node first).</summary>
    private static SkUiSemanticsTree Tree(SkUiOverlayContainer container, SkUiView root)
    {
        _ = Node(container, Android.Views.View.NoId);
        return root.SemanticsOwner?.Tree ?? SkUiSemanticsTree.Empty;
    }

    private static void CheckRadios(SkUiOverlayContainer container, SkUiView root, IReadOnlyList<ISkUiAccessibleNode> radios, List<string> problems)
    {
        var tree = Tree(container, root);
        var layer = radios[0].GetType().Name;
        for (var index = 0; index < radios.Count; index++)
        {
            var element = tree.Find(radios[index]);
            var item = element is null ? null : Node(container, element.Id)?.GetCollectionItemInfo();
            if (item?.RowIndex != index)
                problems.Add($"{layer} {index + 1}: row {item?.RowIndex.ToString() ?? "none"}");
            // TalkBack reads the place only with a collection around the item.
            var collection = element?.Parent is { } parent ? Node(container, parent.Id)?.GetCollectionInfo() : null;
            if (collection?.RowCount != radios.Count)
                problems.Add($"{layer} {index + 1}: a collection of {collection?.RowCount.ToString() ?? "none"} around it");
        }
    }

    private static async Task CheckExpander(string name, SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode header, Func<bool> isExpanded, List<string> problems)
    {
        if (Tree(container, root).Find(header) is not { Id: var id })
        {
            problems.Add($"{name}: no element");
            return;
        }
        Expect(expanded: false);
        // The new state is reported only for the element the reader is on, and Android gives that focus only while TalkBack runs.
        var isReaderOn = container.AccessibilityNodeProvider?.PerformAction(id, Android.Views.Accessibility.Action.AccessibilityFocus, null) == true;
        var parent = container.Parent as Android.Views.ViewGroup;
        using var events = new ExpandedEvents();
        parent?.SetAccessibilityDelegate(events);
        try
        {
            if (container.AccessibilityNodeProvider?.PerformAction(id, Android.Views.Accessibility.Action.Expand, null) != true || !isExpanded())
                problems.Add($"{name}: did not expand");
            Expect(expanded: true); // at once: TalkBack reads it right after the action
            // Reported once the tree is quiet, later on a loaded emulator; then a little longer, for one too many.
            for (var waited = 0; isReaderOn && OperatingSystem.IsAndroidVersionAtLeast(36) && events.Count == 0 && waited < 2000; waited += 50)
                await Task.Delay(50);
            await Task.Delay(300);
        }
        finally
        {
            parent?.SetAccessibilityDelegate(null);
        }
        Expect(expanded: true);
        // TalkBack 17 says the new state on this event alone.
        if (!isReaderOn && OperatingSystem.IsAndroidVersionAtLeast(36))
            _note = "; the event for a new state NOT CHECKED (the reader's focus was refused: TalkBack is off?)";
        else if (OperatingSystem.IsAndroidVersionAtLeast(36) && events.Count != 1)
            problems.Add($"{name}: {events.Count} events for the new state (parent {parent?.GetType().Name ?? "none"})");

        void Expect(bool expanded)
        {
            var node = Node(container, id);
            var actions = node?.ActionList?.Select(static action => action.Id).ToList() ?? [];
            if (actions.Contains((int)Android.Views.Accessibility.Action.Collapse) != expanded || actions.Contains((int)Android.Views.Accessibility.Action.Expand) == expanded)
                problems.Add($"{name}: wrong actions while {(expanded ? "expanded" : "collapsed")}");
            if (OperatingSystem.IsAndroidVersionAtLeast(30) && node?.StateDescription is { } text)
                problems.Add($"{name}: read twice, also as \"{text}\"");
            if (OperatingSystem.IsAndroidVersionAtLeast(36)
                && node?.ExpandedState != (expanded ? Android.Views.Accessibility.ExpandedState.Full : Android.Views.Accessibility.ExpandedState.Collapsed))
                problems.Add($"{name}: state {node?.ExpandedState} while {(expanded ? "expanded" : "collapsed")}");
        }
    }

    /// <summary>Counts the changes of an expanded state (Android 16) that the surface sends up through its parent.</summary>
    private sealed class ExpandedEvents : Android.Views.View.AccessibilityDelegate
    {
        public int Count { get; private set; }

        public override bool OnRequestSendAccessibilityEvent(Android.Views.ViewGroup host, Android.Views.View child, Android.Views.Accessibility.AccessibilityEvent e)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(36) && e.EventType == Android.Views.Accessibility.EventTypes.WindowContentChanged
                && (e.ContentChangeTypes & Android.Views.Accessibility.ContentChangeTypes.Expanded) != 0)
                Count++;
            return base.OnRequestSendAccessibilityEvent(host, child, e);
        }
    }

    private static void CheckDisabled(SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode header, List<string> problems)
    {
        var node = Tree(container, root).Find(header) is { } element ? Node(container, element.Id) : null;
        var text = OperatingSystem.IsAndroidVersionAtLeast(30) ? node?.StateDescription : node?.Text + node?.ContentDescription;
        if (text?.Contains(SkUiStrings.Current.CollapsedStateText, StringComparison.Ordinal) != true)
            problems.Add($"disabled expander: read as \"{text}\"");
        // The words say it, so the platform's state must not too.
        if (OperatingSystem.IsAndroidVersionAtLeast(36) && node?.ExpandedState != Android.Views.Accessibility.ExpandedState.Undefined)
            problems.Add($"disabled expander: read twice, also as {node?.ExpandedState}");
    }

    /// <summary>An old TalkBack reads no place in a collection and not the expanded state: both are in the words, with no list around the group.</summary>
    private static void CheckOldReader(SkUiOverlayContainer container, SkUiView root, IReadOnlyList<ISkUiAccessibleNode> radios, ISkUiAccessibleNode header, List<string> problems)
    {
        SkUiScreenReader.Override = SkUiScreenReader.OverrideOld = true;
        try
        {
            var tree = Tree(container, root);
            if (tree.Flatten().Any(static element => element.GroupCount > 0))
                problems.Add("old reader: a list around the radio buttons");
            for (var index = 0; index < radios.Count; index++)
            {
                var node = tree.Find(radios[index]) is { } element ? Node(container, element.Id) : null;
                var place = string.Format(System.Globalization.CultureInfo.CurrentCulture, SkUiStrings.Current.ItemPositionFormat, index + 1, radios.Count);
                if (node?.ContentDescription?.EndsWith(place, StringComparison.Ordinal) != true || node.GetCollectionItemInfo() is not null)
                    problems.Add($"old reader: radio button {index + 1} read as \"{node?.ContentDescription}\"");
            }
            var expander = tree.Find(header) is { } found ? Node(container, found.Id) : null;
            var text = (OperatingSystem.IsAndroidVersionAtLeast(30) ? expander?.StateDescription : null) + expander?.ContentDescription;
            if (!text.Contains(SkUiStrings.Current.CollapsedStateText, StringComparison.Ordinal) && !text.Contains(SkUiStrings.Current.ExpandedStateText, StringComparison.Ordinal))
                problems.Add($"old reader: expander read as \"{text}\"");
        }
        finally
        {
            SkUiScreenReader.Override = null;
            SkUiScreenReader.OverrideOld = false;
        }
        if (!Tree(container, root).Flatten().Any(static element => element.GroupCount > 0))
            problems.Add("no list around the radio buttons after the old reader");
    }
#elif IOS || MACCATALYST
    private static SkUiOverlayContainer? ContainerOf(SkUiView root)
    {
        for (var view = root.Handler?.PlatformView as UIKit.UIView; view is not null; view = view.Superview)
            if (view is SkUiOverlayContainer container)
                return container;
        return null;
    }

    /// <summary>The element VoiceOver is given for <paramref name="node"/>, up to date (the array is built again after a change).</summary>
    private static SkUiAccessibilityElement? ElementOf(SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode node)
    {
        var elements = container.DrawnAccessibilityElements();
        var id = root.SemanticsOwner?.Tree.Find(node)?.Id;
        for (nuint index = 0; index < (elements?.Count ?? 0); index++)
            if (elements!.GetItem<Foundation.NSObject>(index) is SkUiAccessibilityElement element && element.Id == id)
                return element;
        return null;
    }

    private static void CheckRadios(SkUiOverlayContainer container, SkUiView root, IReadOnlyList<ISkUiAccessibleNode> radios, List<string> problems)
    {
        for (var index = 0; index < radios.Count; index++)
        {
            var value = ElementOf(container, root, radios[index])?.AccessibilityValue;
            var place = string.Format(SkUiStrings.Current.ItemPositionFormat, index + 1, radios.Count);
            if (value != place)
                problems.Add($"{radios[index].GetType().Name} {index + 1}: value \"{value}\"");
        }
    }

    /// <summary>Whether the system has an expanded status (the bridge says it in words before).</summary>
    private static bool HasStatus => OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18);

    private static readonly Foundation.NSString ExpandedStatus = new("accessibilityExpandedStatus");

    private static async Task CheckExpander(string name, SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode header, Func<bool> isExpanded, List<string> problems)
    {
        Expect(name, container, root, header, expanded: false, problems);
        if (ElementOf(container, root, header)?.AccessibilityActivate() != true || !isExpanded())
            problems.Add($"{name}: did not expand");
        await Task.Delay(300);
        Expect(name, container, root, header, expanded: true, problems);
    }

    private static void CheckDisabled(SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode header, List<string> problems) =>
        Expect("disabled expander", container, root, header, expanded: false, problems);

    private static void Expect(string name, SkUiOverlayContainer container, SkUiView root, ISkUiAccessibleNode header, bool expanded, List<string> problems)
    {
        var element = ElementOf(container, root, header);
        // By its key, not the selector: that also answers with an exported getter, which the Mac's accessibility does not ask
        // (UIAccessibilityExpandedStatus: 1 expanded, 2 collapsed).
        var status = HasStatus ? (element?.ValueForKey(ExpandedStatus) as Foundation.NSNumber)?.Int32Value : 0;
        var text = expanded ? SkUiStrings.Current.ExpandedStateText : SkUiStrings.Current.CollapsedStateText;
        if (status != (!HasStatus ? 0 : expanded ? 1 : 2) || element?.AccessibilityValue != (HasStatus ? null : text))
            problems.Add($"{name}: status {status}, value \"{element?.AccessibilityValue}\" while {text}");
    }
#else
    // Windows: the peers need a UI Automation client.
    private static object? ContainerOf(SkUiView root) => root;

    private static void CheckRadios(object container, SkUiView root, IReadOnlyList<ISkUiAccessibleNode> radios, List<string> problems) { }

    private static Task CheckExpander(string name, object container, SkUiView root, ISkUiAccessibleNode header, Func<bool> isExpanded, List<string> problems) => Task.CompletedTask;

    private static void CheckDisabled(object container, SkUiView root, ISkUiAccessibleNode header, List<string> problems) { }
#endif
}
