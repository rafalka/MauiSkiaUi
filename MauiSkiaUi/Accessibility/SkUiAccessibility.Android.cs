#if ANDROID
using Android.OS;
using Android.Views.Accessibility;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AndroidX.CustomView.Widget;
using AView = Android.Views.View;

namespace MauiSkiaUi;

/// <summary>
/// TalkBack (and every Android accessibility service) over a drawn surface: the surface's semantics tree as virtual views of
/// its container, with explore-by-touch, actions, scrolling and change events. The tree is built only while a service is on.
/// Hosted native views are read natively, as real children placed where they are in the semantics tree (as Flutter embeds
/// platform views): the container's own node is built here, since <see cref="ExploreByTouchHelper"/> refuses a host with
/// both real and virtual children.
/// </summary>
internal sealed class SkUiAccessibilityHelper : ExploreByTouchHelper
{
    private readonly AView _host;
    private readonly SkUiView _root;
    private AccessibilityManager? _manager;
    private SkUiSemanticsOwner? _owner;
    private readonly int[] _location = new int[2];
    private HostNodeProvider? _provider;

    public SkUiAccessibilityHelper(AView host, SkUiView root) : base(host)
    {
        _host = host;
        _root = root;
        root.SemanticFocusRequested = RequestAccessibilityFocus;
        root.SemanticFocusAsked = AskReaderFocus;
        root.FocusManager.FocusChanged += OnKeyboardFocusChanged;
    }

    /// <summary>The accessibility manager, looked up again if something disposed its shared peer (as the input method's, issue #140).</summary>
    private AccessibilityManager? Manager => SkUiAndroidServices.Get(ref _manager, _host.Context, Android.Content.Context.AccessibilityService);

    private float Density => _host.Resources?.DisplayMetrics?.Density ?? 1;

    /// <summary>The semantics (created while a service reads the surface).</summary>
    private SkUiSemanticsTree? Tree
    {
        get
        {
            if (_owner is null)
            {
                if (Manager is not { IsEnabled: true })
                    return null;
                _owner = new SkUiSemanticsOwner(_root) { AddsRadioGroups = !_hasOldReader };
                _owner.Changed += OnSemanticsChanged;
                _owner.Announcement += OnAnnouncement;
                _owner.PaneChanged += OnPaneChanged;
            }
            return _owner.Tree;
        }
    }

    /// <summary>Stops keeping the tree (the handler disconnects).</summary>
    public void Detach()
    {
        _root.FocusManager.FocusChanged -= OnKeyboardFocusChanged;
        if (ReferenceEquals(_root.SemanticFocusRequested?.Target, this))
            _root.SemanticFocusRequested = null;
        if (ReferenceEquals(_root.SemanticFocusAsked?.Target, this))
            _root.SemanticFocusAsked = null;
        _hasReader = _hasOldReader = false;
        ClearReadingStops();
        _scrollReports.Clear();
        _owner?.Detach();
        _owner = null;
        _frequentReported.Clear();
        _announcement = null;
    }

    private void OnSemanticsChanged(bool structureChanged, IReadOnlyList<int> changed)
    {
        if (Manager is not { IsEnabled: true })
        {
            // The service was turned off: stop rebuilding until one asks again.
            _owner?.Detach();
            _owner = null;
            return;
        }
        if (structureChanged || changed.Count > 16)
        {
            InvalidateRoot();
            ReportNewValue();
            return;
        }
        var tree = _owner?.Tree;
        foreach (var id in changed)
        {
            // A live region's new text is reported once it settled (OnAnnouncement), so TalkBack reads it once.
            if (_owner?.IsLivePending(id) == true)
                continue;
            if (tree?.Find(id) is { UpdatesFrequently: true })
            {
                InvalidateFrequent(id);
                continue;
            }
            InvalidateVirtualView(id);
        }
        ReportNewValue();
    }

    /// <summary>The element whose new value is being sent as a selected event, filled in by <see cref="OnPopulateEventForVirtualView"/>.</summary>
    private SkUiSemanticsNode? _valueEvent;

    /// <summary>
    /// The slider TalkBack is on has a new value: reported as Android's own SeekBar reports it, else TalkBack stays silent (it does not
    /// read a change that does not say what changed). Android 11 and later: a change of the state description; before: a selected
    /// event with the position.
    /// </summary>
    private void ReportNewValue()
    {
        var id = ReaderFocusId;
        if (id != InvalidId)
            ReportNewExpansion(id);
        if (id == InvalidId || _owner?.TakeNewValue(id, System.Environment.TickCount64) is not { } element)
            return;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            InvalidateVirtualView(id, AccessibilityEventCompat.ContentChangeTypeStateDescription);
            return;
        }
        _valueEvent = element;
        try
        {
            SendEventForVirtualView(id, (int)EventTypes.ViewSelected);
        }
        finally
        {
            _valueEvent = null;
        }
    }

    /// <summary>The expanded state being reported (<see cref="ReportNewExpansion"/>), filled in by <see cref="OnPopulateEventForVirtualView"/>.</summary>
    private string? _expansionEvent;

    /// <summary>
    /// The element the reader is on was expanded or collapsed. An old reader: reported as a new description, the change such a reader reads
    /// aloud as it is sent, so it is the state alone. From Android 16: the change of the expanded state, which goes with
    /// <c>ExpandedState</c>; TalkBack 17 says the new state only then. Before, TalkBack says it itself after the click.
    /// </summary>
    private void ReportNewExpansion(int id)
    {
        if (_owner?.TakeNewExpansion(id) is not { } text)
            return;
        if (!_hasOldReader)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(36))
                InvalidateVirtualView(id, (int)ContentChangeTypes.Expanded);
            return;
        }
        if (text.Length == 0)
            return; // the app left the words out
        _expansionEvent = text;
        try
        {
            InvalidateVirtualView(id, AccessibilityEventCompat.ContentChangeTypeContentDescription);
        }
        finally
        {
            _expansionEvent = null;
        }
    }

    /// <summary>
    /// How often a scroll that a reader asked for is reported (Android's own views: 100 ms), and how long it is followed at most.
    /// </summary>
    private const int ScrollReportMs = 100, FirstScrollReportMs = 30, ScrollLimitMs = 2000;

    /// <summary>The scroll being reported (<see cref="ReportScrolled"/>), in pixels, filled in by <see cref="OnPopulateEventForVirtualView"/>.</summary>
    private (int X, int Y, int MaxX, int MaxY, int DeltaX, int DeltaY)? _scrollEvent;

    /// <summary>
    /// A scroller a reader scrolled is reported as Android's own ScrollView reports it: as soon as it moves, on its way, and once it is there.
    /// TalkBack scrolls to go on past the last element that shows and waits for this event to look for the next one. Without it, or when it
    /// comes too late, it takes the scroll for failed: it stays where it is for one more swipe, or leaves the scroller.
    /// </summary>
    private void ReportScrolled(int id, SkUiScrollController scroller, Point start)
    {
        // One report per scroller: another action while it moves only makes the running one go on longer.
        var isReporting = _scrollReports.ContainsKey(scroller);
        _scrollReports[scroller] = System.Environment.TickCount64;
        if (!isReporting)
            ReportScroll(id, scroller, start, FirstScrollReportMs);
    }

    /// <summary>The scrollers whose scroll is being reported, with the time of the reader's last action.</summary>
    private readonly Dictionary<SkUiScrollController, long> _scrollReports = [];

    private void ReportScroll(int id, SkUiScrollController scroller, Point last, int delay) =>
        _host.PostDelayed(() =>
        {
            if (_owner is null || !_scrollReports.TryGetValue(scroller, out var started))
            {
                _scrollReports.Remove(scroller);
                return;
            }
            var isMoving = scroller.IsMoving && System.Environment.TickCount64 - started < ScrollLimitMs;
            var travelled = scroller.Travelled;
            var (deltaX, deltaY) = (Pixels(travelled.X - last.X), Pixels(travelled.Y - last.Y));
            var hasMoved = deltaX != 0 || deltaY != 0;
            if (hasMoved)
            {
                _scrollEvent = (Pixels(scroller.X), Pixels(scroller.Y), Pixels(scroller.MaxX), Pixels(scroller.MaxY), deltaX, deltaY);
                try
                {
                    SendEventForVirtualView(id, (int)EventTypes.ViewScrolled);
                }
                finally
                {
                    _scrollEvent = null;
                }
                last = travelled;
            }
            if (isMoving)
                ReportScroll(id, scroller, last, hasMoved ? ScrollReportMs : FirstScrollReportMs);
            else
            {
                _scrollReports.Remove(scroller);
                _owner.EndReaderScroll(id);
            }
        }, delay);

    private int Pixels(double dips) => (int)Math.Round(dips * Density);

    /// <summary>
    /// Readers that target this API or later are taken to know <c>ScreenReaderFocusable</c>. It came with Android 9 (28), but Samsung's reader on
    /// Android 10 targets 29 and does not ask for it. A reader that does know it treats focusable the same, so counting one too many is harmless.
    /// </summary>
    private const int KnowsReadingStopsSdk = 30;

    /// <summary>
    /// Whether the running screen reader may not know <c>ScreenReaderFocusable</c> (Samsung's TalkBack 5.1 on Android 10): it stops at what is
    /// focusable. Such a reader reads no place in a list either, only that there is one. Asked for each host node (<see cref="FindReader"/>).
    /// </summary>
    private bool _hasOldReader;

    /// <summary>Whether a screen reader runs (a spoken-feedback service that can explore by touch), asked with <see cref="_hasOldReader"/>.</summary>
    private bool _hasReader;

    /// <summary><c>AccessibilityServiceInfo.CAPABILITY_CAN_REQUEST_TOUCH_EXPLORATION</c>.</summary>
    private const int CanExploreByTouch = 2;

    /// <summary>Asks which screen reader runs: a reader that starts reads the host's node first, so it is asked again for each one.</summary>
    internal void FindReader()
    {
        AskForReader();
        if (_owner is { } owner)
            owner.AddsRadioGroups = !_hasOldReader;
    }

    private void AskForReader()
    {
        _hasReader = SkUiScreenReader.Override ?? false;
        _hasOldReader = SkUiScreenReader.Override == true && SkUiScreenReader.OverrideOld;
        if (SkUiScreenReader.Override is not null)
            return;
        if (Manager?.GetEnabledAccessibilityServiceList(Android.AccessibilityServices.FeedbackFlags.Spoken) is not { } services)
            return;
        // By what the service declares: whether touch exploration is on reaches the app later than a reader's first look at it.
        foreach (var service in services)
            if (((int)service.Capabilities & CanExploreByTouch) != 0)
            {
                _hasReader = true;
                if (service.ResolveInfo?.ServiceInfo?.ApplicationInfo is { } app && (int)app.TargetSdkVersion < KnowsReadingStopsSdk)
                    _hasOldReader = true;
            }
    }

    /// <summary>
    /// Whether <paramref name="id"/> is a stop the running reader only finds when it is focusable, though it takes no keyboard focus: its
    /// node says it is, and refuses the focus.
    /// </summary>
    internal bool IsFocusableForReaderOnly(int id) => _hasOldReader && _owner?.Tree.Find(id) is { IsReadingStop: true, IsFocusable: false };

    /// <summary>How often TalkBack hears of an element whose value changes often (<see cref="SkUiAccessibility.UpdatesFrequentlyProperty"/>).</summary>
    private const int FrequentUpdateMs = 1000;

    private readonly Dictionary<int, long> _frequentReported = [];
    private readonly HashSet<int> _frequentDeferred = [];

    /// <summary>Reports an often-changing element at most once a second: the last value, when the second is over.</summary>
    private void InvalidateFrequent(int id)
    {
        var now = System.Environment.TickCount64;
        var last = _frequentReported.GetValueOrDefault(id, long.MinValue / 2);
        if (now - last >= FrequentUpdateMs)
        {
            _frequentReported[id] = now;
            InvalidateVirtualView(id);
            return;
        }
        if (!_frequentDeferred.Add(id))
            return;
        _host.PostDelayed(() =>
        {
            _frequentDeferred.Remove(id);
            if (_owner is null)
                return;
            _frequentReported[id] = System.Environment.TickCount64;
            InvalidateVirtualView(id);
        }, FrequentUpdateMs - (now - last));
    }

    /// <summary>The virtual view that reads <see cref="SkUiAccessibility.Announce(SkUiView, string, SkUiLiveRegion)"/>'s text: a hidden live region.</summary>
    private const int AnnouncerId = 0x7FFFFFF0;

    /// <summary>How long the announcer stays in the tree after its text was read.</summary>
    private const int AnnouncerMs = 3000;

    private (string Text, SkUiLiveRegion Politeness)? _announcement;
    private int _announcementToken;

    private void OnAnnouncement(SkUiSemanticsNode? node, string text, SkUiLiveRegion politeness)
    {
        if (Manager is not { IsEnabled: true })
            return;
        if (node is not null)
        {
            // A live element's text settled: TalkBack reads the node's live region on this change.
            InvalidateVirtualView(node.Id, AccessibilityEventCompat.ContentChangeTypeText);
            return;
        }
        _announcement = (text, politeness);
        var token = ++_announcementToken;
        InvalidateRoot(); // the host lists the announcer
        InvalidateVirtualView(AnnouncerId, AccessibilityEventCompat.ContentChangeTypeText);
        _host.PostDelayed(() =>
        {
            if (token != _announcementToken || _announcement is null)
                return;
            _announcement = null;
            InvalidateRoot();
        }, AnnouncerMs);
    }

    /// <summary>
    /// The announcer's node: the text in a live region, 1 px at the surface's corner, not keyboard focusable and no stop of the
    /// helper's focus search or hit-testing. TalkBack's swipe navigation may still reach it while it is listed (3 s).
    /// </summary>
    private void PopulateAnnouncer(AccessibilityNodeInfoCompat node)
    {
        var (text, politeness) = _announcement ?? (string.Empty, SkUiLiveRegion.Polite);
        node.ClassName = "android.widget.TextView";
        node.Text = text;
        node.LiveRegion = politeness == SkUiLiveRegion.Assertive ? ViewCompat.AccessibilityLiveRegionAssertive : ViewCompat.AccessibilityLiveRegionPolite;
        var local = new Android.Graphics.Rect(0, 0, 1, 1);
#pragma warning disable CS0618 // ExploreByTouchHelper requires the parent bounds
        node.SetBoundsInParent(local);
#pragma warning restore CS0618
        _host.GetLocationOnScreen(_location);
        local.Offset(_location[0], _location[1]);
        node.SetBoundsInScreen(local);
    }

    /// <summary>The pane event being sent (<see cref="OnPaneChanged"/>), filled in by <see cref="OnPopulateEventForVirtualView"/>.</summary>
    private (string Title, ContentChangeTypes Change)? _paneEvent;

    /// <summary>
    /// A pane (an open sheet) appeared, went away or was renamed: a window-state event with the pane change, so TalkBack reads its
    /// title as for a native pane (Android 9 and later). A pane that went away is reported with the id and title it had.
    /// </summary>
    private void OnPaneChanged(SkUiSemanticsNode node, SkUiPaneChange change)
    {
        if (change == SkUiPaneChange.Disappeared)
            ClearLostReaderFocus();
        if (Manager is not { IsEnabled: true } || !OperatingSystem.IsAndroidVersionAtLeast(28) || node.Pane is not { } pane)
            return;
        _paneEvent = (pane.Title, change switch
        {
            SkUiPaneChange.Appeared => ContentChangeTypes.PaneAppeared,
            SkUiPaneChange.Disappeared => ContentChangeTypes.PaneDisappeared,
            _ => ContentChangeTypes.PaneTitle
        });
        try
        {
            SendEventForVirtualView(node.Id, (int)EventTypes.WindowStateChanged);
        }
        finally
        {
            _paneEvent = null;
        }
    }

    /// <summary>
    /// TalkBack was on an element of the pane that went away: its focus goes with it, else TalkBack stays on an element that is gone.
    /// </summary>
    private void ClearLostReaderFocus()
    {
        var id = ReaderFocusId;
        if (id != InvalidId && _owner?.Tree.Find(id) is null)
            GetAccessibilityNodeProvider(_host)?.PerformAction(id, AccessibilityNodeInfoCompat.ActionClearAccessibilityFocus, null);
    }

    /// <summary>The element TalkBack is on, or <see cref="ExploreByTouchHelper.InvalidId"/>.</summary>
#pragma warning disable CS0618 // the helper has no other way to ask
    private int ReaderFocusId => AccessibilityFocusedVirtualViewId;
#pragma warning restore CS0618

    private int? AskReaderFocus() => ReaderFocusId is var id && id != InvalidId ? id : null;

    private bool _syncingKeyboardFocus;

    /// <summary>
    /// The drawn keyboard focus moved: the helper's own keyboard focus follows, which sends TalkBack a focus event. Not for a quiet change
    /// (<see cref="SkUiFocusManager.IsQuiet"/>): the helper sends one too as it lets a node go, so it keeps what it had. What has focus is
    /// therefore read from the drawn tree, not from the helper (<see cref="FocusedId"/>).
    /// </summary>
    private void OnKeyboardFocusChanged(ISkUiAccessibleNode? node)
    {
        if (_owner is not { } owner || _root.FocusManager.IsQuiet)
            return;
        // Focused by a service through the helper, which sends the event itself.
        var byHelper = _syncingKeyboardFocus;
        _syncingKeyboardFocus = true;
        try
        {
            if (node is not null && owner.Tree.FindFocused(node, _root.FocusManager.FocusedPart) is { } element)
            {
                if (KeyboardFocusedVirtualViewId != element.Id)
                    RequestKeyboardFocusForVirtualView(element.Id);
                else if (!byHelper)
                    SendEventForVirtualView(element.Id, (int)EventTypes.ViewFocused); // kept over a quiet change
            }
            else if (KeyboardFocusedVirtualViewId != InvalidId)
                ClearKeyboardFocusForVirtualView(KeyboardFocusedVirtualViewId);
        }
        finally
        {
            _syncingKeyboardFocus = byHelper;
        }
    }

    /// <summary>The element with keyboard focus, or <see cref="ExploreByTouchHelper.InvalidId"/>.</summary>
    internal int FocusedId =>
        _root.FocusManagerIfCreated is { Focused: { } node } focus && _owner?.Tree.FindFocused(node, focus.FocusedPart) is { } element ? element.Id : InvalidId;

    /// <summary>An accessibility service focused an element, or cleared its focus, that the helper has another idea of; returns whether it was done.</summary>
    internal bool SetKeyboardFocus(int id, bool focused)
    {
        if (_owner?.Tree.Find(id) is not { Source: { } source } element)
            return false;
        if (focused)
            return _root.FocusManager.FocusElement(source, element.PartIndex);
        if (_root.FocusManager.Focused is { } node)
            _root.FocusManager.Unfocus(node);
        return true;
    }

    private void RequestAccessibilityFocus(int id) =>
        GetAccessibilityNodeProvider(_host)?.PerformAction(id, AccessibilityNodeInfoCompat.ActionAccessibilityFocus, null);

    /// <inheritdoc />
    protected override int GetVirtualViewAt(float x, float y)
    {
        // Native views (hosted controls) and the empty surface are not virtual views: hover goes on to the real children.
        if (Tree?.HitTest(new Point(x / Density, y / Density)) is { IsNative: false } node)
            return node.Id;
        return InvalidId;
    }

    /// <inheritdoc />
    protected override void GetVisibleVirtualViews(IList<Java.Lang.Integer>? virtualViewIds)
    {
        // Every element, nested ones too (the helper's own focus search walks this list; the host's children are set by
        // CreateHostNode).
        if (virtualViewIds is null || Tree is not { } tree)
            return;
        foreach (var node in tree.Flatten())
            if (!node.IsNative)
                virtualViewIds.Add(Java.Lang.Integer.ValueOf(node.Id));
        // Not the announcer: it is no stop of the helper's own focus search (it stays a child of the host, where TalkBack reads
        // its live region).
    }

    /// <inheritdoc />
    public override AccessibilityNodeProviderCompat? GetAccessibilityNodeProvider(AView? host) =>
        SkUiAndroidViewSearch.HidesProvider(ApiLevel, _host is SkUiOverlayContainer { HasOverlays: true }, MethodsOnStack)
            ? null
            : _provider ??= base.GetAccessibilityNodeProvider(host) is { } inner ? new HostNodeProvider(this, inner) : null;

    private static readonly int ApiLevel = (int)Build.VERSION.SdkInt;

    /// <summary>The names of the Java methods that led here, innermost first.</summary>
    private static IEnumerable<string?> MethodsOnStack()
    {
        using var here = new Java.Lang.Throwable();
        var frames = here.GetStackTrace();
        try
        {
            foreach (var frame in frames)
                yield return frame.MethodName;
        }
        finally
        {
            foreach (var frame in frames)
                frame.Dispose();
        }
    }

    /// <summary>
    /// The container's node: its own state (as the helper sets it), then the surface's top-level elements in tree order,
    /// hosted native views among them.
    /// </summary>
    internal AccessibilityNodeInfoCompat CreateHostNodeForProvider() => CreateHostNode();

    /// <summary>A service closes the picker's popup this surface shows.</summary>
    internal bool DismissPopup() => _owner?.DismissPopup(null) == true;

    private AccessibilityNodeInfoCompat CreateHostNode()
    {
#pragma warning disable CS0618 // Obtain / OnInitializeAccessibilityNodeInfo: what ExploreByTouchHelper itself does for the host
        var info = AccessibilityNodeInfoCompat.Obtain(_host)!;
        ViewCompat.OnInitializeAccessibilityNodeInfo(_host, info);
#pragma warning restore CS0618
        ApplyRootAutomationId(info);
        FindReader(); // first: the tree depends on it
        if (Tree is not { } tree)
            return info;
        if (_hasOldReader)
        {
            // The container is focusable for the keyboard, which an old reader takes for a stop when nothing in it is one (an image without a
            // description) or when it hosts a native label. Only the node says otherwise: the view keeps its keyboard focus.
            info.Focusable = false;
            info.RemoveAction(AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionFocus!);
        }
        // The container may have listed hosted views as its own children: each goes where the tree has it instead.
        foreach (var node in tree.Flatten())
            if (node.IsNative && HostedView(node) is { } native)
                info.RemoveChild(native);
        foreach (var node in tree.Root.Children)
            AddChild(info, node);
        if (_announcement is not null)
            info.AddChild(_host, AnnouncerId);
        // A picker's popup: its surface is no element, so the container offers to close it.
        if (_owner?.CanDismissPopup == true)
        {
            info.Dismissable = true;
            info.AddAction(AccessibilityNodeInfoCompat.ActionDismiss);
        }
        return info;
    }

    /// <summary>
    /// The root's <c>AutomationId</c>, as MAUI's accessibility delegate reports a view's: MAUI writes it into the container's
    /// content description (for automation), which TalkBack would read in place of the drawn content; the node reports it as the
    /// view id resource name instead, where Appium's id lookup finds MAUI views.
    /// </summary>
    private void ApplyRootAutomationId(AccessibilityNodeInfoCompat info)
    {
        if (_root.AutomationId is not { } automationId || string.IsNullOrWhiteSpace(automationId))
            return;
        if (info.ContentDescription == automationId)
            info.ContentDescription = null;
        if (ResourceId(automationId) is { } resourceId)
            info.ViewIdResourceName = resourceId;
    }

    /// <summary>
    /// An <c>AutomationId</c> as a view id resource name, the form MAUI gives its views (<c>package:id/automationId</c>), which
    /// Appium's (UiAutomator2's) id lookup expands a bare id to.
    /// </summary>
    private string? ResourceId(string automationId) =>
        _host.Context?.PackageName is { } package ? $"{package}:id/{automationId}" : null;

    /// <summary>Adds <paramref name="child"/> to <paramref name="info"/>: a virtual view, or the view that holds the hosted native one.</summary>
    private void AddChild(AccessibilityNodeInfoCompat info, SkUiSemanticsNode child)
    {
        if (!child.IsNative)
            info.AddChild(_host, child.Id);
        else if (HostedView(child) is { } native)
            info.AddChild(native);
    }

    /// <summary>
    /// What is listed for a hosted native view: the view that clips it, which Android reads itself, with the views a service can reach in it.
    /// Not the hosted view: Android gives no node for one that is not important for accessibility (a border, a layout), and all it holds would
    /// be out of reach.
    /// </summary>
    private AView? HostedView(SkUiSemanticsNode node) =>
        node.Source is SkUiMauiContentView hosted ? (_host as SkUiOverlayContainer)?.FindOverlayClip(hosted) : null;

    /// <summary>
    /// Fits the node of a hosted view's clip into the drawn tree: its parent is the element it is in, not the surface. TalkBack goes by the
    /// parents: a view in a drawn scroller that says it is in none is past the scroller's end, so TalkBack scrolled instead of going to it.
    /// </summary>
    internal void PlaceHostedNode(SkUiOverlayClip clip, AccessibilityNodeInfo info)
    {
        // A reader may come here first, before the surface's node: an event of a hosted view leads it to the view and on to its parents.
        if (clip.Owner is not { } owner)
            return;
        FindReader(); // first: the tree depends on it
        if (Tree?.Find(owner) is not { } element)
            return;
        if (element.Parent is { Id: not SkUiSemanticsNode.RootId } parent)
            info.SetParent(_host, parent.Id);
        if (!_hasReader)
        {
            ClearReadingStops();
            return;
        }
        // A direct child of a scroller is a stop when anything in it can be read: one stop for all the hosted view holds, with whatever is in
        // its middle pressed by a double tap. The views in it are the stops, so for a reader the clip itself is not there (as Compose does).
        info.VisibleToUser = false;
        clip.ReadingStops.Mark();
        _readerListener ??= new ReaderListener(this);
    }

    /// <summary>Hears that the reader stopped; there while hosted views may have marks.</summary>
    private ReaderListener? _readerListener;

    /// <summary>Something in a hosted view changed: its reading stops are looked at again while a reader runs.</summary>
    internal void OnHostedViewChanged(SkUiOverlayClip clip)
    {
        if (!_hasReader)
            return;
        _readerListener ??= new ReaderListener(this);
        clip.ReadingStops.UpdateLater(() => _hasReader && ReferenceEquals(clip.Parent, _host));
    }

    /// <summary>Takes back the reading stops marked in hosted views: no reader runs any more, or the surface goes.</summary>
    internal void ClearReadingStops()
    {
        _readerListener?.Stop();
        _readerListener = null;
        (_host as SkUiOverlayContainer)?.ClearReadingStops();
    }

    private void OnReaderMayHaveStopped()
    {
        FindReader();
        if (!_hasReader)
            ClearReadingStops();
    }

    /// <summary>
    /// Hears that a reader stopped, which asks for no node any more. The system holds it, so it holds the helper weakly: a surface that was
    /// dropped without a disconnect is not kept.
    /// </summary>
    private sealed class ReaderListener : Java.Lang.Object, AccessibilityManager.IAccessibilityStateChangeListener, AccessibilityManager.ITouchExplorationStateChangeListener
    {
        private readonly WeakReference<SkUiAccessibilityHelper> _helper;
        private AccessibilityManager? _manager;

        public ReaderListener(SkUiAccessibilityHelper helper)
        {
            _helper = new WeakReference<SkUiAccessibilityHelper>(helper);
            Manager?.AddAccessibilityStateChangeListener(this);
            Manager?.AddTouchExplorationStateChangeListener(this);
        }

        // By the application: the system keeps the listener, which must not keep an activity.
        private AccessibilityManager? Manager =>
            SkUiAndroidServices.Get(ref _manager, Android.App.Application.Context, Android.Content.Context.AccessibilityService);

        public void Stop()
        {
            Manager?.RemoveAccessibilityStateChangeListener(this);
            Manager?.RemoveTouchExplorationStateChangeListener(this);
        }

        public void OnAccessibilityStateChanged(bool enabled) => Check();

        public void OnTouchExplorationStateChanged(bool enabled) => Check();

        private void Check()
        {
            if (_helper.TryGetTarget(out var helper))
                helper.OnReaderMayHaveStopped();
            else
                Stop();
        }
    }

    /// <inheritdoc />
    protected override void OnPopulateNodeForVirtualView(int virtualViewId, AccessibilityNodeInfoCompat? node)
    {
        if (node is null)
            return;
        if (virtualViewId == AnnouncerId)
        {
            PopulateAnnouncer(node);
            return;
        }
        var density = Density;
        if (Tree?.Find(virtualViewId) is not { } element || element is { Source: null, GroupCount: 0 })
        {
            // A stale id (the element went away): an empty, invisible node.
            node.ContentDescription = string.Empty;
            if (virtualViewId == ReaderFocusId && _owner?.ScrolledOutPlace(virtualViewId) is { } place)
                node.SetParent(_host, place.Scroller);
#pragma warning disable CS0618 // ExploreByTouchHelper requires the parent bounds
            node.SetBoundsInParent(new Android.Graphics.Rect(0, 0, 1, 1));
#pragma warning restore CS0618
            return;
        }
        node.ClassName = ClassName(element);
        if (element.TextField is { } field)
        {
            // As an EditText: the text (bullets for a password) with its selection; the placeholder and description as the hint.
            node.Text = element.Value ?? string.Empty;
            node.Editable = !field.IsReadOnly;
            node.Password = field.IsPassword;
            node.MultiLine = field.IsMultiline;
            node.SetTextSelection(field.SelectionStart, field.SelectionEnd);
            // An error as an EditText's (TalkBack reads "error" with it); a helper text after the placeholder in the hint.
            if (field.HasError)
            {
                node.ContentInvalid = true;
                node.Error = field.Message;
            }
            if (OperatingSystem.IsAndroidVersionAtLeast(26) && field.HintText(element.Label) is { } hintText)
                node.HintText = hintText;
            node.Focused = element.IsFocused;
            if (!field.IsReadOnly && element.IsEnabled)
                node.AddAction(AccessibilityNodeInfoCompat.ActionSetText);
            if (element.IsEnabled)
                node.AddAction(AccessibilityNodeInfoCompat.ActionSetSelection);
        }
        else if (element.Role is SkUiSemanticsRole.Text or SkUiSemanticsRole.Button or SkUiSemanticsRole.Link)
        {
            // The text stays the caption (UI tests find the element by it); what is read with it goes to the description.
            var text = element.Label ?? string.Empty;
            node.Text = text;
            if (SpokenName(element) is var spoken && spoken != text)
                node.ContentDescription = spoken;
        }
        else
            node.ContentDescription = SpokenName(element);
        if (element.TextField is null && Hint(element) is { } hint && OperatingSystem.IsAndroidVersionAtLeast(26))
            node.HintText = hint;
        if (element.HeadingLevel != SemanticHeadingLevel.None)
            node.Heading = true;
        // No framework class is a link (TextView has them as spans of its text), so the role is said.
        if (element.Role == SkUiSemanticsRole.Link)
            node.RoleDescription = SkUiStrings.Current.LinkRoleText;
        // A pane (an open sheet): its title, read when it appears (OnPaneChanged), as a View with a pane title.
        if (element.Pane is { } pane)
            node.PaneTitle = pane.Title;
        if (element.LiveRegion != SkUiLiveRegion.None)
            node.LiveRegion = element.LiveRegion == SkUiLiveRegion.Assertive
                ? ViewCompat.AccessibilityLiveRegionAssertive
                : ViewCompat.AccessibilityLiveRegionPolite;
        if (element.AutomationId is { } automationId && ResourceId(automationId) is { } resourceId)
            node.ViewIdResourceName = resourceId;
        node.Enabled = element.IsEnabled;
        node.Focusable = element.IsFocusable;
        // TalkBack stops by itself only at what can be clicked, long-pressed or focused. The surface is focusable (for the
        // keyboard), so it would take everything else, plain text too, as part of the surface.
        node.ScreenReaderFocusable = element.IsReadingStop;
        if (element.CheckState is { } state)
        {
            node.Checkable = true;
            // On the platform node, not the compat one: AndroidX.Core 1.19's binding turned the compat Checked from a bool
            // into the tri-state int, so either form breaks with the other version an app resolves (issue #78).
            if (node.Unwrap() is AccessibilityNodeInfo info)
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(36))
                    info.CheckedState = state switch
                    {
                        SkUiCheckState.Checked => CheckedState.True,
                        SkUiCheckState.Indeterminate => CheckedState.Partial,
                        _ => CheckedState.False
                    };
                else
                    info.Checked = state == SkUiCheckState.Checked;
            }
        }
        // A place is read only with a collection around the item, so the group is one, as Android's RadioGroup: a column, however it is laid out.
        if (element.GroupCount > 0)
            node.SetCollectionInfo(AccessibilityNodeInfoCompat.CollectionInfoCompat.Obtain(
                element.GroupCount, 1, false, AccessibilityNodeInfoCompat.CollectionInfoCompat.SelectionModeSingle));
        if (element.Position is { } position && !_hasOldReader) // an old reader has it in the name (SpokenName)
            node.SetCollectionItemInfo(AccessibilityNodeInfoCompat.CollectionItemInfoCompat.Obtain(
                position.Place - 1, 1, 0, 1, false, element.CheckState == SkUiCheckState.Checked));
        // Not where the text says it (a disabled expander, an old reader): a reader of both would say it twice.
        if (element.IsExpanded is { } isExpanded && (element.ExpansionText is null || ReadsExpansion(element))
            && OperatingSystem.IsAndroidVersionAtLeast(36) && node.Unwrap() is AccessibilityNodeInfo platformNode)
            platformNode.ExpandedState = isExpanded ? ExpandedState.Full : ExpandedState.Collapsed;
        if (element.Range is { } range)
            node.RangeInfo = AccessibilityNodeInfoCompat.RangeInfoCompat.Obtain(
                AccessibilityNodeInfoCompat.RangeInfoCompat.RangeTypeFloat, (float)range.Minimum, (float)range.Maximum, (float)range.Value);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Before Android 16's partial state a mixed check box would be read as unchecked: say it (unless the control does).
            // A combo box's value is its name (SpokenName), not a state. A range without a value text is a percentage, as a native one:
            // current TalkBacks would read its number (0.35).
            if ((ReadsExpansion(element) ? element.DisplayValue : element.ValueWithExpansion) is { } value && element.Role is not (SkUiSemanticsRole.ComboBox or SkUiSemanticsRole.TextField))
                node.StateDescription = value;
            else if (element.CheckState == SkUiCheckState.Indeterminate && !OperatingSystem.IsAndroidVersionAtLeast(36))
                node.StateDescription = MixedStateDescription;
        }

        var actions = element.EnabledActions;
        if ((actions & SkUiSemanticsActions.Activate) != 0)
        {
            node.Clickable = true;
            node.AddAction(AccessibilityNodeInfoCompat.ActionClick);
        }
        if ((actions & SkUiSemanticsActions.LongPress) != 0)
        {
            node.LongClickable = true;
            node.AddAction(AccessibilityNodeInfoCompat.ActionLongClick);
        }
        // A pane that can be closed (a sheet): TalkBack's dismiss.
        if ((actions & SkUiSemanticsActions.Dismiss) != 0)
        {
            node.Dismissable = true;
            node.AddAction(AccessibilityNodeInfoCompat.ActionDismiss);
        }
        // A combo box opens and closes its list with the click, an expander its content; TalkBack also offers expand / collapse, and reads
        // the state from which of them there is (ReadsExpansion).
        if (element.IsExpanded is { } expanded && (actions & SkUiSemanticsActions.Activate) != 0)
            node.AddAction(expanded ? AccessibilityNodeInfoCompat.ActionCollapse : AccessibilityNodeInfoCompat.ActionExpand);
        // Sliders step and scrollers page with the scroll actions, as Android's SeekBar and ScrollView do.
        if (element.ScrollAction(forward: true) != SkUiSemanticsActions.None)
            node.AddAction(AccessibilityNodeInfoCompat.ActionScrollForward);
        if (element.ScrollAction(forward: false) != SkUiSemanticsActions.None)
            node.AddAction(AccessibilityNodeInfoCompat.ActionScrollBackward);
        if (element.Role == SkUiSemanticsRole.ScrollView)
            node.Scrollable = (element.ScrollAction(forward: true) | element.ScrollAction(forward: false)) != SkUiSemanticsActions.None;
        if (element.Range is not null && (actions & SkUiSemanticsActions.Increment) != 0 && OperatingSystem.IsAndroidVersionAtLeast(24))
            node.AddAction(AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionSetProgress);
        // Named actions (TalkBack's actions menu), with ids of their own past the standard ones.
        if (element.EnabledCustomActions is { } custom)
            for (var index = 0; index < custom.Length; index++)
                node.AddAction(new AccessibilityNodeInfoCompat.AccessibilityActionCompat(
                    FirstCustomActionId + _customActionIds.IdOf(SkUiCustomActionKey.Of(custom, index)), custom[index]));

        // The tree: elements inside scrollers or tappable groups are children of those (TalkBack scrolls the scrollable
        // ancestor of the focused node when reading past the visible ones).
        if (element.Parent is { Id: not SkUiSemanticsNode.RootId } parent)
            node.SetParent(_host, parent.Id);
        var scrolledOut = _owner?.ScrolledOutPlace(ReaderFocusId);
        var isLosing = scrolledOut?.Scroller == element.Id;
        if (isLosing && scrolledOut is { Before: true })
            node.AddChild(_host, ReaderFocusId);
        var focused = _owner?.Tree.Find(ReaderFocusId);
        foreach (var child in element.Children)
            if (child.IsListed(focused))
                AddChild(node, child);
        if (isLosing && scrolledOut is { Before: false })
            node.AddChild(_host, ReaderFocusId);

        // Bounds: the host's pixels, and the screen's (so nested virtual parents need no offsets).
        var bounds = element.Bounds;
        var local = new Android.Graphics.Rect(
            (int)Math.Floor(bounds.Left * density), (int)Math.Floor(bounds.Top * density),
            (int)Math.Ceiling(bounds.Right * density), (int)Math.Ceiling(bounds.Bottom * density));
#pragma warning disable CS0618 // ExploreByTouchHelper requires the parent bounds
        node.SetBoundsInParent(local);
#pragma warning restore CS0618
        _host.GetLocationOnScreen(_location);
        local.Offset(_location[0], _location[1]);
        node.SetBoundsInScreen(local);
    }

    /// <inheritdoc />
    protected override void OnPopulateEventForVirtualView(int virtualViewId, AccessibilityEvent? e)
    {
        if (e is null)
            return;
        var element = _owner?.Tree.Find(virtualViewId);
        e.ContentDescription = element is null ? string.Empty : _expansionEvent ?? SpokenName(element);
        e.ClassName = element is null ? "android.view.View" : ClassName(element);
        if (_paneEvent is { } pane && e.EventType == EventTypes.WindowStateChanged && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            // A pane appeared, went away or was renamed: the change and its title, as a View with a pane title reports it.
            e.ContentChangeTypes = pane.Change;
            e.Text?.Add(new Java.Lang.String(pane.Title));
        }
        if (_scrollEvent is { } scroll && e.EventType == EventTypes.ViewScrolled)
        {
            e.Scrollable = true;
            (e.ScrollX, e.ScrollY, e.MaxScrollX, e.MaxScrollY) = (scroll.X, scroll.Y, scroll.MaxX, scroll.MaxY);
            if (OperatingSystem.IsAndroidVersionAtLeast(28))
                (e.ScrollDeltaX, e.ScrollDeltaY) = (scroll.DeltaX, scroll.DeltaY);
        }
        // A slider's new value as a position: old TalkBacks read it as a percentage. A value text of its own is in the name instead.
        if (_valueEvent is { Value: null, Range: { } range } && e.EventType == EventTypes.ViewSelected)
        {
            e.ItemCount = 100;
            e.CurrentItemIndex = (int)Math.Round(range.Fraction * 100);
        }
        if (element is not null && e.EventType == EventTypes.ViewAccessibilityFocused)
            _owner?.RememberValue(virtualViewId);
        if (element is { Source: { } source } && e.EventType == EventTypes.ViewAccessibilityFocused)
            SkUiSemantics.BringIntoView(source); // focused while partly scrolled out: show it, as native lists do
        // Whether the scroller lists it depends on the reader being on it (IsListed), and it need not scroll: the reader keeps the list it had.
        if (e.EventType is EventTypes.ViewAccessibilityFocused or EventTypes.ViewAccessibilityFocusCleared
            && element?.PastWrap is { Parent: { Id: not SkUiSemanticsNode.RootId and var around } })
            _host.Post(() => InvalidateVirtualView(around, AccessibilityEventCompat.ContentChangeTypeSubtree));
    }

    /// <summary>
    /// The first id of the named actions (<see cref="SkUiSemanticsNode.CustomActions"/>): outside the standard actions' bits and
    /// the framework's resource ids, as other drawn UI toolkits number theirs.
    /// </summary>
    private const int FirstCustomActionId = 0x0FF00001;

    private const int LastCustomActionId = 0x0FFFFFFF;

    // TalkBack hands back the id alone, maybe from a menu opened before the actions changed.
    private readonly SkUiCustomActionIds _customActionIds = new();

    /// <inheritdoc />
    protected override bool OnPerformActionForVirtualView(int virtualViewId, int action, Bundle? arguments)
    {
        if (_owner is not { } owner || owner.Tree.Find(virtualViewId) is not { } element)
            return false;
        bool done;
        var scroller = (element.Source as ISkUiScrollHost)?.Scroller;
        var scrolledFrom = scroller?.Travelled ?? default;
        switch (action)
        {
            case AccessibilityNodeInfoCompat.ActionClick:
                done = owner.Perform(virtualViewId, SkUiSemanticsActions.Activate);
                if (done)
                    SendEventForVirtualView(virtualViewId, (int)EventTypes.ViewClicked);
                break;
            case AccessibilityNodeInfoCompat.ActionExpand or AccessibilityNodeInfoCompat.ActionCollapse:
                done = owner.SetExpanded(virtualViewId, action == AccessibilityNodeInfoCompat.ActionExpand);
                break;
            case AccessibilityNodeInfoCompat.ActionLongClick:
                done = owner.Perform(virtualViewId, SkUiSemanticsActions.LongPress);
                if (done)
                    SendEventForVirtualView(virtualViewId, (int)EventTypes.ViewLongClicked);
                break;
            case AccessibilityNodeInfoCompat.ActionDismiss:
                done = owner.Perform(virtualViewId, SkUiSemanticsActions.Dismiss);
                break;
            case AccessibilityNodeInfoCompat.ActionScrollForward or AccessibilityNodeInfoCompat.ActionScrollBackward:
                // An old reader looks for the next element at the first report, and scrolls on when it is not there yet: a page at once.
                done = owner.PerformReaderScroll(ReaderFocusId, virtualViewId, forward: action == AccessibilityNodeInfoCompat.ActionScrollForward,
                    atOnce: _hasOldReader);
                break;
            case AccessibilityNodeInfoCompat.ActionSetText:
                done = owner.SetText(virtualViewId, arguments?.GetCharSequence(AccessibilityNodeInfoCompat.ActionArgumentSetTextCharsequence) ?? string.Empty);
                break;
            case AccessibilityNodeInfoCompat.ActionSetSelection:
                var start = arguments?.GetInt(AccessibilityNodeInfoCompat.ActionArgumentSelectionStartInt, -1) ?? -1;
                var end = arguments?.GetInt(AccessibilityNodeInfoCompat.ActionArgumentSelectionEndInt, start) ?? start;
                done = start >= 0 && owner.SetSelection(virtualViewId, start, Math.Max(start, end));
                break;
            case >= FirstCustomActionId and <= LastCustomActionId:
                done = _customActionIds.KeyOf(action - FirstCustomActionId) is { } key && owner.PerformCustom(virtualViewId, key);
                break;
            default:
                if (OperatingSystem.IsAndroidVersionAtLeast(24) && action == Android.Resource.Id.AccessibilityActionSetProgress
                    && arguments?.ContainsKey(AccessibilityNodeInfoCompat.ActionArgumentProgressValue) == true)
                {
                    done = owner.SetValue(virtualViewId, arguments.GetFloat(AccessibilityNodeInfoCompat.ActionArgumentProgressValue));
                    break;
                }
                return false;
        }
        if (!done)
            return false;
        if (element.Role == SkUiSemanticsRole.ScrollView && scroller is not null
            && action is AccessibilityNodeInfoCompat.ActionScrollForward or AccessibilityNodeInfoCompat.ActionScrollBackward)
            ReportScrolled(virtualViewId, scroller, scrolledFrom);
        if (element.Role == SkUiSemanticsRole.Slider && virtualViewId == ReaderFocusId)
            _owner?.NoteStep(virtualViewId, System.Environment.TickCount64);
        InvalidateVirtualView(virtualViewId);
        return true;
    }

    /// <inheritdoc />
    protected override void OnVirtualViewKeyboardFocusChanged(int virtualViewId, bool hasFocus)
    {
        // An accessibility service moved keyboard focus (ACTION_FOCUS): focus the drawn node.
        if (_syncingKeyboardFocus || !hasFocus || _owner?.Tree.Find(virtualViewId) is not { Source: { } source } element)
            return;
        _syncingKeyboardFocus = true;
        try
        {
            _root.FocusManager.FocusElement(source, element.PartIndex);
        }
        finally
        {
            _syncingKeyboardFocus = false;
        }
    }

    /// <summary>What TalkBack reads for a mixed (indeterminate) check box before Android 16 (English; a control's own value wins).</summary>
    internal const string MixedStateDescription = "partially checked";

    /// <summary>
    /// What TalkBack reads as the element's name: its label; for a combo box (a spinner) the selection, as native spinners,
    /// else its label (the title); before Android 11, for all but text fields, its label and the value text.
    /// </summary>
    private string SpokenName(SkUiSemanticsNode node) => node switch
    {
        { Role: SkUiSemanticsRole.ComboBox } => node.Value ?? node.Label ?? string.Empty,
        // An old reader reads no place in a collection.
        { PlaceText: { } place } when _hasOldReader => node.SpokenText is { } text ? $"{text}, {place}" : place,
        // A state the reader does not know, before Android 11's state descriptions: read with the name, as a value is.
        { ExpansionText: not null } when !OperatingSystem.IsAndroidVersionAtLeast(30) && !ReadsExpansion(node) => node.SpokenText ?? string.Empty,
        // Before Android 11 there is no state description: the value text (a picker wheel's item, a segmented control's selection)
        // is read with the name; without one the TalkBacks of that time read a range as a percentage.
        { Role: not SkUiSemanticsRole.TextField, Value: { } value } when !OperatingSystem.IsAndroidVersionAtLeast(30) =>
            node.Label is { Length: > 0 } label ? $"{label}, {value}" : value,
        _ => node.Label ?? string.Empty
    };

    /// <summary>
    /// Whether the reader says itself that <paramref name="node"/> is expanded or collapsed: TalkBack does from the action offered, so not
    /// while the element is disabled and offers none, and an old reader is not relied on to.
    /// </summary>
    private bool ReadsExpansion(SkUiSemanticsNode node) =>
        node.IsExpanded is not null && (node.EnabledActions & SkUiSemanticsActions.Activate) != 0 && !_hasOldReader;

    /// <summary>The element's hint; a combo box read by its selection adds its label (the title) in front.</summary>
    private static string? Hint(SkUiSemanticsNode node) =>
        node is { Role: SkUiSemanticsRole.ComboBox, Value: not null, Label: { } title } ? node.Hint is { } hint ? $"{title}, {hint}" : title : node.Hint;

    /// <summary>The framework class whose behavior TalkBack announces for a role.</summary>
    private static string ClassName(SkUiSemanticsNode node) => node.GroupCount > 0 ? "android.widget.RadioGroup" : node.Role switch
    {
        SkUiSemanticsRole.Text => "android.widget.TextView",
        SkUiSemanticsRole.Image => "android.widget.ImageView",
        SkUiSemanticsRole.Button => "android.widget.Button",
        SkUiSemanticsRole.CheckBox => "android.widget.CheckBox",
        SkUiSemanticsRole.Switch => "android.widget.Switch",
        SkUiSemanticsRole.RadioButton => "android.widget.RadioButton",
        SkUiSemanticsRole.Slider => "android.widget.SeekBar",
        SkUiSemanticsRole.ProgressBar => "android.widget.ProgressBar",
        SkUiSemanticsRole.ScrollView => node.IsHorizontal ? "android.widget.HorizontalScrollView" : "android.widget.ScrollView",
        SkUiSemanticsRole.ComboBox => "android.widget.Spinner",
        SkUiSemanticsRole.TextField => "android.widget.EditText",
        _ => "android.view.View"
    };
}

/// <summary>
/// The helper's node provider, except for the host's node (<see cref="SkUiAccessibilityHelper"/> builds it: the helper's own
/// throws when the container has real accessible children, i.e. hosted native views).
/// </summary>
internal sealed class HostNodeProvider(SkUiAccessibilityHelper helper, AccessibilityNodeProviderCompat inner) : AccessibilityNodeProviderCompat
{
    private static AccessibilityNodeInfoCompat.AccessibilityActionCompat ActionFocus =>
        AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionFocus!;

    private static AccessibilityNodeInfoCompat.AccessibilityActionCompat ActionClearFocus =>
        AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionClearFocus!;

    public override AccessibilityNodeInfoCompat? CreateAccessibilityNodeInfo(int virtualViewId)
    {
        if (virtualViewId == ExploreByTouchHelper.HostId)
            return helper.CreateHostNodeForProvider();
        var info = inner.CreateAccessibilityNodeInfo(virtualViewId);
        // The helper's idea of the focus is an old one after a quiet change: as it reports it, but for the element that has focus.
        if (info is not null && helper.FocusedId == virtualViewId != (helper.KeyboardFocusedVirtualViewId == virtualViewId))
        {
            var focused = helper.FocusedId == virtualViewId;
            info.Focused = focused;
            info.RemoveAction(focused ? ActionFocus : ActionClearFocus);
            if (focused)
                info.AddAction(ActionClearFocus);
            else if (info.Focusable)
                info.AddAction(ActionFocus);
        }
        if (info is not null && helper.IsFocusableForReaderOnly(virtualViewId))
            info.Focusable = true;
        return info;
    }

    public override bool PerformAction(int virtualViewId, int action, Bundle? arguments) =>
        action switch
        {
            AccessibilityNodeInfoCompat.ActionDismiss when virtualViewId == ExploreByTouchHelper.HostId => helper.DismissPopup(),
            // An old reader focuses what says it is focusable; the helper would take the focus from the field or view that has it.
            AccessibilityNodeInfoCompat.ActionFocus when helper.IsFocusableForReaderOnly(virtualViewId) => false,
            AccessibilityNodeInfoCompat.ActionClearFocus when virtualViewId == helper.FocusedId => helper.SetKeyboardFocus(virtualViewId, focused: false),
            // The helper has this one focused, the drawn tree not: it would refuse it.
            AccessibilityNodeInfoCompat.ActionFocus when virtualViewId == helper.KeyboardFocusedVirtualViewId && virtualViewId != helper.FocusedId =>
                helper.SetKeyboardFocus(virtualViewId, focused: true),
            _ => inner.PerformAction(virtualViewId, action, arguments)
        };

    public override AccessibilityNodeInfoCompat? FindFocus(int focus) =>
        focus != AccessibilityNodeInfoCompat.FocusInput ? inner.FindFocus(focus)
        : helper.FocusedId is var id && id != ExploreByTouchHelper.InvalidId ? CreateAccessibilityNodeInfo(id)
        : null; // not the helper's: it may be on an element that lost focus quietly

    public override IList<AccessibilityNodeInfoCompat>? FindAccessibilityNodeInfosByText(string? text, int virtualViewId) =>
        inner.FindAccessibilityNodeInfosByText(text, virtualViewId);
}

/// <summary>Android key events of a focused surface container as <see cref="SkUiKey"/>s.</summary>
internal static class SkUiAndroidKeys
{
    public static SkUiKey Map(Android.Views.Keycode code) => code switch
    {
        Android.Views.Keycode.Tab => SkUiKey.Tab,
        Android.Views.Keycode.Enter or Android.Views.Keycode.NumpadEnter or Android.Views.Keycode.DpadCenter => SkUiKey.Enter,
        Android.Views.Keycode.Space => SkUiKey.Space,
        Android.Views.Keycode.Escape => SkUiKey.Escape,
        Android.Views.Keycode.DpadLeft => SkUiKey.Left,
        Android.Views.Keycode.DpadUp => SkUiKey.Up,
        Android.Views.Keycode.DpadRight => SkUiKey.Right,
        Android.Views.Keycode.DpadDown => SkUiKey.Down,
        Android.Views.Keycode.PageUp => SkUiKey.PageUp,
        Android.Views.Keycode.PageDown => SkUiKey.PageDown,
        Android.Views.Keycode.MoveHome => SkUiKey.Home,
        Android.Views.Keycode.MoveEnd => SkUiKey.End,
        Android.Views.Keycode.Del => SkUiKey.Backspace,
        Android.Views.Keycode.ForwardDel => SkUiKey.Delete,
        Android.Views.Keycode.Insert => SkUiKey.Insert,
        _ => SkUiKey.None
    };

    /// <summary>The printable character a key types (type-ahead), or 0: none, or a command modifier (Ctrl, Meta) is held.</summary>
    public static char Character(Android.Views.KeyEvent e)
    {
        if (e.IsCtrlPressed || e.IsMetaPressed)
            return '\0';
        var unicode = e.UnicodeChar;
        return unicode > ' ' && unicode <= char.MaxValue && !char.IsControl((char)unicode) ? (char)unicode : '\0';
    }

    public static SkUiKeyModifiers Modifiers(Android.Views.KeyEvent e) =>
        (e.IsShiftPressed ? SkUiKeyModifiers.Shift : 0) | (e.IsCtrlPressed ? SkUiKeyModifiers.Control : 0)
        | (e.IsAltPressed ? SkUiKeyModifiers.Alt : 0) | (e.IsMetaPressed ? SkUiKeyModifiers.Command : 0);
}
#endif
