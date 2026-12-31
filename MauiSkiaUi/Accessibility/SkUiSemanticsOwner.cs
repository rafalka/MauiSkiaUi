using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// Keeps one surface's semantics tree for its platform accessibility bridge (UI thread): rebuilt lazily after the drawn
/// tree changed (a committed frame, a scroll, a semantic property), and the differences reported to the bridge,
/// coalesced, while it listens. Created by the bridge when the platform asks for accessibility, so surfaces pay nothing
/// otherwise.
/// </summary>
internal sealed class SkUiSemanticsOwner
{
    private readonly SkUiView _root;
    private SkUiSemanticsTree? _tree;
    private SkUiSemanticsTree? _reported;
    private bool _dirty = true;
    private bool _scheduled;
    private Action<bool, IReadOnlyList<int>>? _changed;

    /// <summary>
    /// How long the drawn tree must stay unchanged before changes are reported (platforms throttle content changes too):
    /// while it keeps changing (a scroll, a fling, an animation) the tree is not rebuilt for every frame.
    /// </summary>
    internal static TimeSpan ReportDelay { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>The longest a change waits to be reported while the tree keeps changing.</summary>
    internal static TimeSpan MaxReportDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    private long _firstChange;
    private long _lastChange;

    /// <summary>How long a live region's changes are gathered before its last text is read.</summary>
    internal static TimeSpan LiveRegionDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>What was last read (or first seen) for each live element still in the tree, by id.</summary>
    private readonly Dictionary<int, string?> _liveText = [];

    /// <summary>Live elements whose text changed, and when their last text is due to be read (<see cref="Environment.TickCount64"/>).</summary>
    private readonly Dictionary<int, long> _livePending = [];

    private bool _liveScheduled;

    /// <summary>The adjustable element whose value was last read, and that value as text and in its range.</summary>
    private (int Id, string? Text, double? Value)? _readValue;

    /// <summary>The element the screen reader is on, and what was last read of its expanded state (<see cref="SkUiSemanticsNode.ExpansionText"/>).</summary>
    private (int Id, bool? IsExpanded)? _readExpansion;

    /// <summary>How long after the reader's own step a change of the value counts as its result.</summary>
    internal const int StepMs = 1000;

    /// <summary>The element the reader stepped last, and when; none once the result was taken.</summary>
    private (int Id, long At)? _step;

    /// <summary>
    /// Raised (UI thread) for text a screen reader should read: a live element's new text (the element, its text, how) once its
    /// changes settled, or <see cref="SkUiAccessibility.Announce(SkUiView, string, SkUiLiveRegion)"/>'s text (no element).
    /// </summary>
    public event Action<SkUiSemanticsNode?, string, SkUiLiveRegion>? Announcement;

    /// <summary>
    /// Raised (UI thread) after <see cref="Changed"/> for each pane that appeared, went away or changed its title since the last report
    /// (Android's pane events). A pane that went away is its node in the tree it was last reported in.
    /// </summary>
    public event Action<SkUiSemanticsNode, SkUiPaneChange>? PaneChanged;

    public SkUiSemanticsOwner(SkUiView root)
    {
        _root = root;
        root.SemanticsOwner = this;
    }

    /// <summary>The current tree (rebuilt first when the drawn tree changed).</summary>
    public SkUiSemanticsTree Tree
    {
        get
        {
            // ExposeAutomationIds switched (a UI-test build turning it on at runtime): the next read rebuilds.
            if (_dirty || _tree is null || _builtExposingIds != SkUiAccessibility.ExposeAutomationIds)
            {
                _builtExposingIds = SkUiAccessibility.ExposeAutomationIds;
                _tree = SkUiSemanticsTree.Build(_root, _root.FocusManagerIfCreated, _builtExposingIds, AddsRadioGroups);
                _dirty = false;
                Version++;
            }
            return _tree;
        }
    }

    private bool _builtExposingIds;

    /// <summary>
    /// Whether each radio group gets an element around it, for the readers that read a place only in a collection: on Android, unless the
    /// reader is an old one, which would say "in list" and no place.
    /// </summary>
    public bool AddsRadioGroups
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Invalidate();
        }
    } = OperatingSystem.IsAndroid();

    /// <summary>Increments with every rebuild: bridges compare it instead of keeping a tree (which holds its nodes).</summary>
    public int Version { get; private set; }

    /// <summary>
    /// Raised (UI thread, coalesced over <see cref="ReportDelay"/>) when the tree differs from the last one reported:
    /// whether elements were added, removed or reordered, and the ids whose content changed.
    /// </summary>
    public event Action<bool, IReadOnlyList<int>>? Changed
    {
        add
        {
            _changed += value;
            if (_reported is not null)
                return;
            _reported = Tree;
            // What shows when a screen reader starts reading is not a change: only later changes are read.
            foreach (var node in _reported.LiveNodes)
                _liveText[node.Id] = node.SpokenText;
        }
        remove
        {
            _changed -= value;
            // Nobody compares with it any more: a kept tree would keep removed nodes alive.
            if (_changed is null)
            {
                _reported = null;
                _liveText.Clear();
                _livePending.Clear();
            }
        }
    }

    /// <summary>
    /// The screen reader went to <paramref name="id"/>, so its value and expanded state are read: only another one is new
    /// (<see cref="TakeNewValue"/>, <see cref="TakeNewExpansion"/>).
    /// </summary>
    public void RememberValue(int id)
    {
        var element = Tree.Find(id);
        _readValue = element is { Role: SkUiSemanticsRole.Slider } ? ReadValue(element) : null;
        _readExpansion = (id, ReadExpansion(element));
    }

    /// <summary>The state itself, not its words: an app can leave those out or change the language.</summary>
    private static bool? ReadExpansion(SkUiSemanticsNode? element) => element?.ExpansionText is null ? null : element.IsExpanded;

    /// <summary>
    /// The expanded state in words of the element <paramref name="id"/> the screen reader is on, when the state is another than was last read;
    /// <c>null</c>: nothing new. Not of a combo box or a text field, which have no words for it, and a live region reads its own changes.
    /// </summary>
    public string? TakeNewExpansion(int id)
    {
        var element = Tree.Find(id);
        var state = ReadExpansion(element);
        var isNew = state is not null && _readExpansion is { IsExpanded: { } read } last && last.Id == id && read != state;
        _readExpansion = (id, state);
        return isNew && element!.LiveRegion == SkUiLiveRegion.None ? element.ExpansionText : null;
    }

    private static (int Id, string? Text, double? Value) ReadValue(SkUiSemanticsNode element) => (element.Id, element.DisplayValue, element.Range?.Value);

    /// <summary>The screen reader stepped <paramref name="id"/> at <paramref name="now"/> (milliseconds): the next change of its value is the result.</summary>
    public void NoteStep(int id, long now) => _step = (id, now);

    /// <summary>
    /// The adjustable element <paramref name="id"/> the screen reader is on, when its value is another than was last read; <c>null</c>:
    /// nothing to read. After the reader's own step (<see cref="NoteStep"/>) any change is new, also one too small for the text (a percentage);
    /// else the text has to change, and a value that changes often (<see cref="SkUiAccessibility.UpdatesFrequentlyProperty"/>) is never new.
    /// A live region reads its own changes.
    /// </summary>
    public SkUiSemanticsNode? TakeNewValue(int id, long now)
    {
        if (Tree.Find(id) is not { Role: SkUiSemanticsRole.Slider } element)
            return null;
        var value = ReadValue(element);
        var stepped = _step is { } step && step.Id == id && now - step.At < StepMs;
        // Exact: whether the value changed at all.
        var isNew = _readValue is { } read && read.Id == id && (read.Text != value.Text || (stepped && read.Value != value.Value));
        _readValue = value;
        if (!isNew || element.LiveRegion != SkUiLiveRegion.None || (!stepped && element.UpdatesFrequently))
            return null;
        if (stepped)
            _step = null; // one step, one value
        return element;
    }

    /// <summary>Detaches from the root (the bridge went away).</summary>
    public void Detach()
    {
        if (ReferenceEquals(_root.SemanticsOwner, this))
            _root.SemanticsOwner = null;
        _changed = null;
        Announcement = null;
        PaneChanged = null;
        _tree = _reported = null;
        _liveText.Clear();
        _livePending.Clear();
    }

    /// <summary>The drawn tree changed: rebuild on the next read, and report the change when listened to.</summary>
    public void Invalidate()
    {
        _dirty = true;
        // Rebuilt on the next read; dropped now, so nodes removed from the drawn tree are not kept by it.
        _tree = null;
        if (_changed is null)
            return;
        _lastChange = Environment.TickCount64;
        if (_scheduled)
            return;
        // Without a dispatcher (headless) the change waits for the next read or Flush.
        if (Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is not { } dispatcher)
            return;
        _scheduled = true;
        _firstChange = _lastChange;
        dispatcher.DispatchDelayed(ReportDelay, OnReportDue);
    }

    /// <summary>Reports once the tree stopped changing for <see cref="ReportDelay"/>, or after <see cref="MaxReportDelay"/>.</summary>
    private void OnReportDue()
    {
        var now = Environment.TickCount64;
        var quiet = now - _lastChange;
        if (_changed is not null && quiet < ReportDelay.TotalMilliseconds && now - _firstChange < MaxReportDelay.TotalMilliseconds
            && Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is { } dispatcher)
        {
            dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(ReportDelay.TotalMilliseconds - quiet), OnReportDue);
            return;
        }
        Flush();
    }

    /// <summary>Reports what changed since the last report (normally run by <see cref="Invalidate"/>'s timer).</summary>
    internal void Flush() => Flush(Environment.TickCount64);

    /// <summary><see cref="Flush()"/> at <paramref name="now"/> (<see cref="Environment.TickCount64"/>; tests pass their own).</summary>
    internal void Flush(long now)
    {
        _scheduled = false;
        if (_changed is not { } changed)
            return;
        // A modal sheet is closing: its elements leave the tree as it fades or slides out (a dialog's at once), the page comes back when it
        // is gone. Reported together then: the reader stays on its element until the sheet sends it back to the page
        // (SkUiSheetController.LeaveModal), instead of looking for another one in a tree with nothing in it.
        if (_root.ModalPane is ISkUiSheetPane { SheetController.IsClosing: true })
        {
            if (Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is { } dispatcher)
            {
                _scheduled = true;
                dispatcher.DispatchDelayed(ReportDelay, OnReportDue);
            }
            return;
        }
        var current = Tree;
        if (ReferenceEquals(current, _reported))
            return;
        var previous = _reported;
        var (structure, ids) = current.Diff(previous);
        _reported = current;
        if (structure || ids.Count > 0)
        {
            // First: bridges ask which changes wait to be read (IsLivePending).
            DetectLiveChanges(current, now);
            changed(structure, ids);
            if (PaneChanged is { } paneChanged && previous is not null)
                ReportPanes(previous, current, paneChanged);
        }
    }

    /// <summary>The panes that appeared, went away or were renamed between two reported trees.</summary>
    private static void ReportPanes(SkUiSemanticsTree previous, SkUiSemanticsTree current, Action<SkUiSemanticsNode, SkUiPaneChange> report)
    {
        var before = previous.Panes;
        var after = current.Panes;
        if (before.Count == 0 && after.Count == 0)
            return;
        foreach (var old in before)
            if (current.Find(old.Id) is not { Pane: not null })
                report(old, SkUiPaneChange.Disappeared);
        foreach (var pane in after)
        {
            if (previous.Find(pane.Id) is not { Pane: { } was })
                report(pane, SkUiPaneChange.Appeared);
            else if (was.Title != pane.Pane!.Value.Title)
                report(pane, SkUiPaneChange.TitleChanged);
        }
    }

    /// <summary>
    /// Live elements whose text differs from what was last read are due <see cref="LiveRegionDelay"/> after their first change
    /// (later changes within it replace the text); elements that left the tree are forgotten, so they are read once when they
    /// come back.
    /// </summary>
    private void DetectLiveChanges(SkUiSemanticsTree tree, long now)
    {
        var live = tree.LiveNodes;
        if (live.Count == 0 && _liveText.Count == 0)
            return;
        if (_liveText.Count > 0)
            foreach (var id in _liveText.Keys.ToArray())
                if (tree.Find(id) is not { LiveRegion: not SkUiLiveRegion.None })
                {
                    _liveText.Remove(id);
                    _livePending.Remove(id);
                }
        foreach (var node in live)
        {
            var text = node.SpokenText;
            if (_liveText.TryGetValue(node.Id, out var last) && last == text)
            {
                _livePending.Remove(node.Id); // back to what was read: nothing to say
                continue;
            }
            _livePending.TryAdd(node.Id, now + (long)LiveRegionDelay.TotalMilliseconds);
        }
        ScheduleLive(now);
    }

    private void ScheduleLive(long now)
    {
        if (_liveScheduled || _livePending.Count == 0)
            return;
        // Without a dispatcher (headless) the texts wait for ReadDueLiveRegions.
        if (Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is not { } dispatcher)
            return;
        _liveScheduled = true;
        var due = _livePending.Values.Min();
        dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(Math.Max(1, due - now)), () =>
        {
            _liveScheduled = false;
            var at = Environment.TickCount64;
            ReadDueLiveRegions(at);
            ScheduleLive(at);
        });
    }

    /// <summary>Reads the live elements that are due at <paramref name="now"/>: each one's current text, when it still shows and differs.</summary>
    internal void ReadDueLiveRegions(long now)
    {
        if (_livePending.Count == 0)
            return;
        List<int>? due = null;
        foreach (var (id, at) in _livePending)
            if (at <= now)
                (due ??= []).Add(id);
        if (due is null)
            return;
        // The tree as it is now: a change since the last report is read, not an older text.
        var tree = Tree;
        foreach (var id in due)
        {
            _livePending.Remove(id);
            if (tree.Find(id) is not { LiveRegion: not SkUiLiveRegion.None } node)
            {
                _liveText.Remove(id);
                continue;
            }
            var text = node.SpokenText;
            if (_liveText.TryGetValue(id, out var last) && last == text)
                continue;
            _liveText[id] = text;
            if (text is not null)
                Announcement?.Invoke(node, text, node.LiveRegion);
        }
    }

    /// <summary>Whether live element <paramref name="id"/> has new text waiting to be read (bridges report it then, not now).</summary>
    public bool IsLivePending(int id) => _livePending.ContainsKey(id);

    /// <summary>Reads <paramref name="text"/> tied to no element (<see cref="SkUiAccessibility.Announce(SkUiView, string, SkUiLiveRegion)"/>).</summary>
    internal void Announce(string text, SkUiLiveRegion politeness) => Announcement?.Invoke(null, text, politeness);

    /// <summary>
    /// Performs <paramref name="action"/> on element <paramref name="id"/>; returns whether it was done. After a step the tree has the new
    /// value at once: a drawn control's change reaches it with the next frame, and VoiceOver reads the value as the step returns.
    /// </summary>
    public bool Perform(int id, SkUiSemanticsActions action)
    {
        if (Tree.Find(id) is not { Source: { } source } node || (node.EnabledActions & action) == 0 || !IsInputLive(source)
            || !(node.PartIndex < 0 ? source.PerformSemanticsAction(action) : source.PerformSemanticsPartAction(node.PartIndex, action)))
            return false;
        if (action is SkUiSemanticsActions.Increment or SkUiSemanticsActions.Decrement)
            Invalidate();
        return true;
    }

    /// <summary>
    /// Expands or collapses element <paramref name="id"/> (UI Automation's ExpandCollapse, TalkBack's expand and collapse); returns whether it
    /// was done: not on an element that does not expand, or is so already. A combo box opens and closes as it is activated; what is
    /// activated for something else does it itself (<see cref="ISkUiExpandable"/>).
    /// </summary>
    public bool SetExpanded(int id, bool expanded)
    {
        if (Tree.Find(id) is not { IsExpanded: { } isExpanded } node)
            return false;
        if (node is { PartIndex: < 0, Source: ISkUiExpandable expandable })
            return (node.EnabledActions & SkUiSemanticsActions.Activate) != 0 && IsInputLive(node.Source) && expandable.SetExpanded(expanded);
        return isExpanded != expanded && Perform(id, SkUiSemanticsActions.Activate);
    }

    /// <summary>Where the reader was when it last scrolled: its element, the scroller around it and the way it went.</summary>
    private (int Id, int Scroller, bool Forward)? _readerScroll;

    /// <summary>
    /// The reader, on element <paramref name="focused"/>, scrolls <paramref name="scroller"/>; returns whether it does. Refused, the note of
    /// the scroll before stays: that one may still be on its way. <paramref name="atOnce"/>: a page is not animated
    /// (<see cref="SkUiScrollController.PagesAtOnce"/>).
    /// </summary>
    public bool PerformReaderScroll(int focused, int scroller, bool forward, bool atOnce = false)
    {
        if (Tree.Find(scroller) is not { } element)
            return false;
        var before = _readerScroll;
        NoteReaderScroll(focused, scroller, forward); // before it scrolls: one that does not animate is there at once
        var controller = (element.Source as ISkUiScrollHost)?.Scroller;
        if (controller is not null)
            controller.PagesAtOnce = atOnce;
        try
        {
            if (Perform(scroller, element.ScrollAction(forward)))
                return true;
        }
        finally
        {
            if (controller is not null)
                controller.PagesAtOnce = false;
        }
        _readerScroll = before;
        return false;
    }

    /// <summary>The reader, on element <paramref name="focused"/>, scrolls <paramref name="scroller"/> (<see cref="ScrolledOutPlace"/>).</summary>
    private void NoteReaderScroll(int focused, int scroller, bool forward)
    {
        // Still on the element the last scroll took away: it is on the other side when the reader turns back.
        if (ScrolledOutPlace(focused)?.Scroller == scroller)
        {
            _readerScroll = (focused, scroller, forward);
            return;
        }
        for (var node = Tree.Find(focused)?.Parent; node is not null; node = node.Parent)
            if (node.Id == scroller)
            {
                _readerScroll = (focused, scroller, forward);
                return;
            }
    }

    /// <summary>
    /// The reader's scroll of <paramref name="scroller"/> is over: an element that still shows was not taken away by it, and
    /// what takes it away later (a drag) may do so on the other side.
    /// </summary>
    public void EndReaderScroll(int scroller)
    {
        if (_readerScroll is { } scroll && scroll.Scroller == scroller && Tree.Find(scroll.Id) is not null)
            _readerScroll = null;
    }

    /// <summary>
    /// Where the element the reader is on (<paramref name="focused"/>) was, when the reader's own scroll took it out of view and so out of the
    /// tree: the scroller, and whether before all that shows in it now or after; <c>null</c>: it is still there, or was not lost that way.
    /// TalkBack looks for the next element from the one it is on, within the scroller. Android's own scrollers keep what is scrolled out in
    /// their tree; without its place here (a carousel scrolls by whole cards) TalkBack finds nothing and leaves for the top of the window.
    /// </summary>
    public (int Scroller, bool Before)? ScrolledOutPlace(int focused) =>
        _readerScroll is { } scroll && scroll.Id == focused && Tree.Find(focused) is null && Tree.Find(scroll.Scroller) is not null
            ? (scroll.Scroller, scroll.Forward)
            : null;

    /// <summary>
    /// The screen reader's escape (VoiceOver's two-finger scrub) from element <paramref name="id"/> (<c>null</c>: the surface or a
    /// native view in it): what shows over the surface without being modal (an autocomplete's list) is closed first, as with the Escape
    /// key (which one, and when none: <see cref="SkUiSurfaceOverlay.Escape"/>); else the element or the nearest ancestor that can be dismissed (<see cref="SkUiSemanticsActions.Dismiss"/>: a pane such as an
    /// open sheet, or a control of the app's), else the topmost modal pane, else the picker's popup the surface shows (<see cref="DismissPopup"/>);
    /// returns whether one was.
    /// </summary>
    public bool Escape(int? id)
    {
        var tree = Tree;
        if (_root.OverlayIfAny is { HasViews: true } overlay && overlay.Escape(id is { } on ? tree.Find(on)?.Source : null))
            return true;
        for (var node = id is { } from ? tree.Find(from) : null; node is not null; node = node.Parent)
            if ((node.EnabledActions & SkUiSemanticsActions.Dismiss) != 0)
                return Perform(node.Id, SkUiSemanticsActions.Dismiss);
        var panes = tree.Panes;
        for (var index = panes.Count - 1; index >= 0; index--)
            if (panes[index] is { Pane.IsModal: true } pane && (pane.EnabledActions & SkUiSemanticsActions.Dismiss) != 0)
                return Perform(pane.Id, SkUiSemanticsActions.Dismiss);
        return DismissPopup(id is { } inPopup ? tree.Find(inPopup)?.Source : null);
    }

    /// <summary>Whether the surface is a picker's popup that the user may close without a choice.</summary>
    public bool CanDismissPopup => PopupAround(null) is not null;

    /// <summary>
    /// Closes the picker's popup around <paramref name="from"/> (<c>null</c>: the surface itself), as Escape and a tap outside do; returns whether
    /// there was one.
    /// </summary>
    public bool DismissPopup(ISkUiRenderable? from)
    {
        if (PopupAround(from) is not { } request)
            return false;
        request.Cancel();
        return true;
    }

    /// <summary>The open request of the popup around a node: the surface's root, or in what a presenter of the app's draws around it.</summary>
    private SkUiPopupRequest? PopupAround(ISkUiRenderable? from)
    {
        for (var node = from ?? _root; node is not null; node = node.RenderParent)
            if (node is ISkUiPickerPopupContent popup)
                return popup.OpenRequest is { IsDismissible: true, CloseRequested.IsCancellationRequested: false } request ? request : null;
        return null;
    }

    /// <summary>
    /// Performs the named action <paramref name="key"/> of element <paramref name="id"/>; returns whether it was done. The
    /// element's actions are read again first, not taken from the tree: a command may have changed without saying so, and the
    /// index a node performs by is one of the list it gave last.
    /// </summary>
    public bool PerformCustom(int id, SkUiCustomActionKey key)
    {
        if (Tree.Find(id) is not { Source: { } source, PartIndex: < 0, EnabledCustomActions: not null } node)
            return false;
        var own = ReadCustomActions(source);
        var root = node.RootActionsSource;
        string[] labels = root is null ? own : [.. own, .. ReadCustomActions(root)];
        var index = key.IndexIn(labels);
        if (index < 0)
            return false;
        return index < own.Length
            ? IsInputLive(source) && source.PerformSemanticsCustomAction(index)
            : IsInputLive(root!) && root!.PerformSemanticsCustomAction(index - own.Length);
    }

    private static string[] ReadCustomActions(ISkUiAccessibleNode node)
    {
        var info = new SkUiSemanticsInfo();
        node.GetSemantics(info);
        return info is { IsEnabled: true, CustomActions: { } labels } ? [.. labels] : [];
    }

    /// <summary>Sets the range value of element <paramref name="id"/>; returns whether it was done.</summary>
    public bool SetValue(int id, double value) =>
        Tree.Find(id) is { Source: { } source, IsEnabled: true, Range: not null } node && IsInputLive(source)
        && (node.PartIndex < 0 ? source.SetSemanticsValue(value) : source.SetSemanticsPartValue(node.PartIndex, value));

    /// <summary>Replaces the text of the editable field <paramref name="id"/> (TalkBack's set text, Narrator's value); returns whether it was done.</summary>
    public bool SetText(int id, string text) =>
        Tree.Find(id) is { Source: ISkUiTextInputNode { WantsTextInput: true } field, IsEnabled: true, PartIndex: < 0, TextField.IsReadOnly: false }
        && IsInputLive(field) && field.TextInputClient.SetTextFromAssistant(text);

    /// <summary>Selects <c>[start, end)</c> in the editable field <paramref name="id"/>; returns whether it was done.</summary>
    public bool SetSelection(int id, int start, int end) =>
        Tree.Find(id) is { Source: ISkUiTextInputNode { WantsTextInput: true } field, IsEnabled: true, PartIndex: < 0 } && IsInputLive(field)
        && field.TextInputClient.SelectFromAssistant(start, end);

    /// <summary>Whether no ancestor blocks input now (disabled), as for pointers and keys.</summary>
    private static bool IsInputLive(ISkUiRenderable node)
    {
        for (var current = node.RenderParent; current is not null; current = current.RenderParent)
            if (current is ISkUiInputNode { IsInputEnabled: false })
                return false;
        return true;
    }
}

/// <summary>How a pane changed between two reports (<see cref="SkUiSemanticsOwner.PaneChanged"/>).</summary>
internal enum SkUiPaneChange
{
    /// <summary>It shows now (a sheet opened).</summary>
    Appeared,
    /// <summary>It went away (a sheet closed).</summary>
    Disappeared,
    /// <summary>It shows a new title.</summary>
    TitleChanged
}

/// <summary>Semantics plumbing shared by both layers.</summary>
internal static class SkUiSemantics
{
    /// <summary>The name property changes of <see cref="SemanticProperties.DescriptionProperty"/> report.</summary>
    public const string DescriptionProperty = "Description";

    /// <summary>The surface root above <paramref name="node"/> (the node itself at the top), or <c>null</c>.</summary>
    public static SkUiView? RootOf(ISkUiRenderable node)
    {
        var current = node;
        while (current.RenderParent is { } parent)
            current = parent;
        return current as SkUiView;
    }

    /// <summary>Something <paramref name="node"/> reports changed: its surface's tree is rebuilt (when one is kept).</summary>
    public static void Invalidate(ISkUiRenderable node)
    {
        var current = node;
        while (current.RenderParent is { } parent)
            current = parent;
        (current as SkUiView)?.SemanticsOwner?.Invalidate();
    }

    /// <summary>
    /// Moves the screen reader's focus to <paramref name="node"/> (MAUI's <c>SetSemanticFocus</c>) through its surface's
    /// bridge; nothing when no screen reader reads the surface. With <paramref name="afresh"/> it is read also when the reader is on it
    /// already, or was a moment ago.
    /// </summary>
    public static void SetSemanticFocus(ISkUiAccessibleNode node, bool afresh = false)
    {
        if (RootOf(node) is not { SemanticsOwner: { } owner } root || owner.Tree.Find(node) is not { } element)
            return;
        if (afresh)
        {
            // Another element for the reader. Android refuses focus to the one that has it, and TalkBack ignores the focus of one that
            // lost it a moment ago, so clearing it first does not help.
            node.RenderState.SemanticsId = 0;
            owner.Invalidate();
            if (owner.Tree.Find(node) is not { } renewed)
                return;
            element = renewed;
        }
        root.SemanticFocusRequested?.Invoke(element.Id);
    }

    /// <summary>Moves the screen reader's focus to element <paramref name="id"/> of <paramref name="root"/>'s surface.</summary>
    public static void SetSemanticFocus(SkUiView root, int id) => root.SemanticFocusRequested?.Invoke(id);

    /// <summary>
    /// The id of the element the screen reader is on in <paramref name="root"/>'s surface, which may have left the tree since;
    /// <c>null</c> when it is on none, no screen reader reads the surface, or the platform cannot say (Windows).
    /// </summary>
    public static int? GetSemanticFocus(SkUiView root) => root.SemanticsOwner is null ? null : root.SemanticFocusAsked?.Invoke();

    /// <summary>Whether the screen reader can go to element <paramref name="id"/> of <paramref name="root"/>'s surface now: a drawn one, in the tree.</summary>
    public static bool CanTakeSemanticFocus(SkUiView root, int id) =>
        id != SkUiSemanticsNode.RootId && root.SemanticsOwner?.Tree.Find(id) is { IsNative: false, IsIdOnly: false };

    /// <summary>Whether <see cref="SetSemanticFocus(ISkUiAccessibleNode, bool)"/> has an element with something to read to go to (and a screen reader reads the surface).</summary>
    public static bool CanTakeSemanticFocus(ISkUiAccessibleNode node) =>
        RootOf(node) is { SemanticsOwner: { } owner } && owner.Tree.Find(node) is { IsIdOnly: false } element
        && !string.IsNullOrWhiteSpace(element.SpokenText);

    /// <summary>
    /// Where to send the screen reader for element <paramref name="id"/> of <paramref name="root"/>'s surface: there, or while a list that
    /// a control shows over the surface (an autocomplete's) covers its middle, to that control. VoiceOver on iOS goes to no covered element:
    /// it would leave the surface for the first element on the screen (a navigation bar's Back). From the control its escape closes the list.
    /// </summary>
    public static int ElementInReach(SkUiView root, int id)
    {
        if (root.OverlayIfAny is not { HasViews: true } overlay || root.SemanticsOwner?.Tree is not { } tree
            || tree.Find(id) is not { Source: { } source } element || tree.HitTest(element.Bounds.Center)?.Source is not { } front)
            return id;
        foreach (var view in overlay.Shown)
            if (view is ISkUiControlOverlay { Control: ISkUiAccessibleNode control } && SkUiSurfaceOverlay.IsInside(front, view)
                && !SkUiSurfaceOverlay.IsInside(source, view) && CanTakeSemanticFocus(control) && tree.Find(control) is { } field)
                return field.Id;
        return id;
    }

    /// <summary>
    /// How much of a node (DIPs) may lie outside a scroller that need not scroll to it. Its place comes from drawn offsets (floats), so a
    /// full-width one can lie a rounding error past the side: that must not move a page up or down.
    /// </summary>
    private const double RevealTolerance = 0.5;

    /// <summary>
    /// Scrolls every drawn scroller around <paramref name="node"/> so it shows (keyboard focus, screen reader focus),
    /// innermost first; only the outermost move animates, so the inner offsets are final when the outer ones are computed.
    /// Returns where the node ends up in its surface (DIPs, once the scrollers have moved), for native scrollers around the
    /// surface to show; <c>null</c> when it is not in a surface.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="part">The part of it to show, in its coordinates (a focused link's lines); <c>null</c>: all of it.</param>
    public static Rect? BringIntoView(ISkUiRenderable node, Rect? part = null)
    {
        if (RootOf(node) is not { } root || SkUiScrollController.GetContentBounds(root, node) is not { } nodeInRoot)
            return null;
        var inRoot = PartOf(nodeInRoot, part);
        // Measured before anything scrolls: a scroll can hand the views of a carousel or a virtual list to other items.
        var hosts = new List<(ISkUiScrollHost Host, Rect Bounds, Point Pulled, Point PullToGo)>();
        for (var host = ScrollHostAround(node); host is not null; host = ScrollHostAround(host))
            if (SkUiScrollController.GetContentBounds(host, node, asPlaced: true) is { } nodeBounds)
                hosts.Add((host, PartOf(nodeBounds, part), PulledBy(host.Scroller), host.Scroller.PullToGo));
        var moved = Point.Zero; // how far the inner scrollers have moved the node
        foreach (var (host, measured, pulled, pullToGo) in hosts)
        {
            var scroller = host.Scroller;
            var isOutermost = ScrollHostAround(host) is null;
            var from = new Point(scroller.X, scroller.Y);
            if (scroller.Revealer?.Reveal(node, animated: isOutermost) is { } revealed)
            {
                moved = moved.Offset(from.X - revealed.X + pulled.X, from.Y - revealed.Y + pulled.Y);
                continue;
            }
            var bounds = measured.Offset(moved.X, moved.Y);
            var (x, y) = VisibleAt(bounds);
            if (Math.Abs(x - from.X) < RevealTolerance && Math.Abs(y - from.Y) < RevealTolerance)
            {
                // It stays, but content pulled past its edge springs back, or to where a refresh holds it.
                moved = moved.Offset(pullToGo.X, pullToGo.Y);
                continue;
            }
            if (scroller.IsMotionRunning)
            {
                // The motion stops at the frame on screen, which can be ahead of the offset the UI has. A looping strip may go back to its
                // middle there: the node's place in it moves by the same correction, or the target would be a whole round away.
                var before = scroller.Travelled;
                scroller.StopForNewScroll();
                var travelled = scroller.Travelled;
                var (correctedX, correctedY) = (scroller.X - from.X - (travelled.X - before.X), scroller.Y - from.Y - (travelled.Y - before.Y));
                (x, y) = VisibleAt(bounds.Offset(correctedX, correctedY));
                from = from.Offset(correctedX, correctedY);
            }
            // The node moves against the scroll, for the outer scrollers too; a pull past the edge ends with it.
            moved = moved.Offset(from.X - x + pulled.X, from.Y - y + pulled.Y);
            _ = scroller.ScrollToAsync(x, y, animated: isOutermost);

            (double X, double Y) VisibleAt(Rect target)
            {
                // What sticks out where it cannot scroll (an item wider than its list, in a page that scrolls down) is nothing it could show.
                if (!scroller.Horizontal)
                    target = new Rect(scroller.X, target.Y, 0, target.Height);
                if (!scroller.Vertical)
                    target = new Rect(target.X, scroller.Y, target.Width, 0);
                var offset = scroller.GetOffsetFor(target, ScrollToPosition.MakeVisible, RevealTolerance);
                return (Math.Clamp(offset.X, 0, scroller.MaxX), Math.Clamp(offset.Y, 0, scroller.MaxY));
            }
        }
        return inRoot.Offset(moved.X, moved.Y);

        // How far content pulled past an edge is drawn from its offset (a stretch only scales it).
        static Point PulledBy(SkUiScrollController scroller) =>
            scroller.EffectiveOverscroll == SkUiOverscrollMode.Bounce ? new Point(scroller.OverscrollX, scroller.OverscrollY) : Point.Zero;
    }

    /// <summary><paramref name="part"/> (in the node's coordinates) where the node is at <paramref name="node"/>; the node without one.</summary>
    private static Rect PartOf(Rect node, Rect? part) =>
        part is { } local ? new Rect(node.X + local.X, node.Y + local.Y, local.Width, local.Height) : node;

    /// <summary>The focused node of the surface when it is <paramref name="node"/> or inside it; else <c>null</c>.</summary>
    public static ISkUiRenderable? FocusedInside(ISkUiRenderable node)
    {
        if (RootOf(node)?.FocusManagerIfCreated?.Focused is not ISkUiRenderable focused)
            return null;
        for (var current = focused; current is not null; current = current.RenderParent)
            if (ReferenceEquals(current, node))
                return focused;
        return null;
    }

    /// <summary>Whether <paramref name="node"/> is scrolled out of every part of a drawn scroller around it.</summary>
    public static bool IsScrolledOut(ISkUiRenderable node)
    {
        for (var host = ScrollHostAround(node); host is not null; host = ScrollHostAround(host))
        {
            if (SkUiScrollController.GetContentBounds(host, node, asPlaced: true) is not { } bounds)
                continue;
            var scroller = host.Scroller;
            if (bounds.Right <= scroller.X || bounds.Left >= scroller.X + scroller.Viewport.Width
                || bounds.Bottom <= scroller.Y || bounds.Top >= scroller.Y + scroller.Viewport.Height)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The nearest drawn scroller that scrolls <paramref name="node"/>, or <c>null</c>. For what is in an open sheet placed in a layout,
    /// one around that layout: the sheet moves with it, though it is drawn on the overlay layer. Not a scroller the node is only pinned
    /// to: what is shown over a surface whose root is a scroller (<see cref="SkUiSheet.ShowAsync{TResult}(SkUiView, View, Action{SkUiSheet}?, CancellationToken)"/>,
    /// a dialog, a popup) stays where it is as the page scrolls, so scrolling to it would only move the page behind it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="asDrawn">Only a scroller that also clips the node: not one around the layout of an open sheet.</param>
    internal static ISkUiScrollHost? ScrollHostAround(ISkUiRenderable node, bool asDrawn = false)
    {
        for (var child = node; (asDrawn ? child.RenderParent : SkUiScrollController.PlacedParent(child)) is { } parent; child = parent)
        {
            if (parent is not ISkUiScrollHost host)
                continue;
            var props = SkUiRenderProps.Default;
            child.GetRenderProps(ref props);
            if (!props.Pinned)
                return host;
        }
        return null;
    }

    /// <summary>
    /// Scrolls a scroller one page (a screen reader's scroll action); returns whether it moved. A page is most of what shows: of a list
    /// that hangs over the edge of the page around it, a page of its full height would take what comes next past the part that shows, and a
    /// reader that found it on the way would lose its place.
    /// </summary>
    public static bool ScrollPage(SkUiScrollController scroller, bool forward)
    {
        if (scroller.Stepper is { } stepper)
            return stepper.Step(forward, page: true);
        var (dx, dy) = PageDelta(scroller, forward);
        if (!scroller.CanScroll(dx, dy))
            return false;
        if (dx != 0)
            dx *= scroller.ShownPageLength(vertical: false) / scroller.PageLength(vertical: false);
        if (dy != 0)
            dy *= scroller.ShownPageLength(vertical: true) / scroller.PageLength(vertical: true);
        _ = scroller.ScrollToAsync(Math.Clamp(scroller.X + dx, 0, scroller.MaxX), Math.Clamp(scroller.Y + dy, 0, scroller.MaxY), animated: !scroller.PagesAtOnce);
        return true;
    }

    /// <summary>One page along the scroller's main axis (vertical when it scrolls both ways).</summary>
    private static (double X, double Y) PageDelta(SkUiScrollController scroller, bool forward)
    {
        var sign = forward ? 1 : -1;
        return scroller.Horizontal && !scroller.Vertical
            ? (sign * scroller.PageLength(vertical: false) * 0.8, 0)
            : (0, scroller.Vertical ? sign * scroller.PageLength(vertical: true) * 0.8 : 0);
    }

    /// <summary>One step of a range element's increment / decrement: 5 % of the range (as Android's seek bars).</summary>
    public static double RangeStep(double minimum, double maximum) => (maximum - minimum) / 20;

    /// <summary>The semantics of a scroller (role, page actions, axis).</summary>
    public static void PopulateScroller(SkUiSemanticsInfo info, SkUiScrollController scroller)
    {
        info.Role = SkUiSemanticsRole.ScrollView;
        info.IsHorizontal = scroller.Horizontal && !scroller.Vertical;
        if (scroller.Stepper is { } stepper)
        {
            if (stepper.CanStep(forward: true))
                info.Actions |= SkUiSemanticsActions.ScrollForward;
            if (stepper.CanStep(forward: false))
                info.Actions |= SkUiSemanticsActions.ScrollBackward;
            if (stepper.WrapsAround(forward: true))
                info.WrappingActions |= SkUiSemanticsActions.ScrollForward;
            if (stepper.WrapsAround(forward: false))
                info.WrappingActions |= SkUiSemanticsActions.ScrollBackward;
            return;
        }
        // The axis the page actions move (ScrollPage), so an advertised action always scrolls.
        var (forwardX, forwardY) = PageDelta(scroller, forward: true);
        if (scroller.CanScroll(forwardX, forwardY))
            info.Actions |= SkUiSemanticsActions.ScrollForward;
        if (scroller.CanScroll(-forwardX, -forwardY))
            info.Actions |= SkUiSemanticsActions.ScrollBackward;
    }

    /// <summary>A scroller's page actions.</summary>
    public static bool PerformScroll(SkUiScrollController scroller, SkUiSemanticsActions action) => action switch
    {
        SkUiSemanticsActions.ScrollForward => ScrollPage(scroller, forward: true),
        SkUiSemanticsActions.ScrollBackward => ScrollPage(scroller, forward: false),
        _ => false
    };
}
