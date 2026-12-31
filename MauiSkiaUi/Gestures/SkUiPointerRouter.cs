using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>A drawn node that takes part in hit-testing and gestures (<see cref="SkUiView"/> or a Core node).</summary>
internal interface ISkUiInputNode : ISkUiRenderable
{
    /// <summary>
    /// <c>false</c>: the node and its subtree are skipped by hit-testing (invisible, or input-transparent with the transparency
    /// cascading to the subtree); pointers reach what is underneath.
    /// </summary>
    bool IsHitTestVisible { get; }

    /// <summary>
    /// <c>false</c>: pointers pass through the node itself while its subtree still takes them (input-transparent with
    /// <c>CascadeInputTransparent</c> off): it is never a target, its recognizers stay out of the arena, it is not hovered and
    /// it does not scroll. Only read while <see cref="IsHitTestVisible"/>.
    /// </summary>
    bool HitTestsSelf => true;

    /// <summary><c>false</c>: the node blocks pointers (disabled) — it is hit, but neither it nor its subtree reacts.</summary>
    bool IsInputEnabled { get; }

    /// <summary>
    /// <c>false</c>: pointers and keyboard focus do not reach the node's subtree (a shimmer showing its content as a skeleton);
    /// the node itself and its ancestors react as usual (a scroller around it scrolls).
    /// </summary>
    bool HitTestsChildren => true;

    /// <summary>
    /// Whether <paramref name="local"/> (node coordinates, outside the node's arranged rectangle) still hits the node: a
    /// dragger's touch area wider than the dragger, the message a text field hangs below a fixed height. The node is then
    /// the hit, ahead of whatever lies underneath (its earlier siblings among them).
    /// </summary>
    bool HitsOutsideBounds(Point local) => false;

    /// <summary>
    /// Whether <paramref name="local"/> (node coordinates, inside the node's arranged rectangle) hits the node itself, once none of its
    /// children took it: <c>false</c> lets the search go on underneath there (a sheet's track outside the sheet, a layer over a whole
    /// surface). Only read while <see cref="HitTestsSelf"/>.
    /// </summary>
    bool HitsSelfAt(Point local) => true;

    /// <summary>
    /// The part of the node (its coordinates) pointers and screen readers reach, its subtree included: what a later sibling drawn
    /// over it, which lets pointers through, leaves uncovered (the items under a swipe view's content). <c>null</c>: all of it.
    /// </summary>
    SKRect? UncoveredRect => null;

    /// <summary>
    /// How far past its arranged rectangle the node is pressed, at its current size (<c>HitSlop</c>,
    /// <c>MinimumTouchTargetSize</c>; tracked by <see cref="SkUiHitSlop"/> while not zero). Found only where the ordinary search
    /// finds no node or an ancestor of this one.
    /// </summary>
    Thickness HitSlop => default;

    /// <summary>Appends this node's active recognizers (innermost priority first); nothing when passive.</summary>
    void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers);

    /// <summary>A hovering pointer entered (<c>true</c>) or left this node or one of its descendants.</summary>
    void SetPointerOver(bool isOver) { }

    /// <summary>
    /// A hovering pointer moved over this node or one of its descendants, to <paramref name="position"/> in
    /// <paramref name="router"/>'s root coordinates; after <see cref="SetPointerOver"/>.
    /// </summary>
    void PointerHovered(SkUiPointerRouter router, Point position) { }

    /// <summary>The node's tooltip (<c>ToolTipProperties.Text</c>, a Core node's <c>ToolTip</c>); <c>null</c> or empty for none.</summary>
    string? ToolTipText => null;
}

/// <summary>A tooltip to show: its text and the bounds of the node it belongs to (the region it stays up over).</summary>
internal readonly record struct SkUiToolTipTarget(string Text, Rect Bounds);

/// <summary>What a surface's gestures mean for native ancestors (e.g. a MAUI ScrollView around the surface).</summary>
internal enum SkUiNativeGestureState
{
    /// <summary>Nothing drawn wants a continuous gesture: native ancestors may take the touch.</summary>
    None,
    /// <summary>A drawn continuous gesture may still claim (within the touch slop): hold native ancestors back.</summary>
    Pending,
    /// <summary>A drawn continuous gesture owns the touch.</summary>
    Claimed
}

/// <summary>
/// What a surface's drawn taps mean for native ancestor tap and long-press recognizers (e.g. a MAUI
/// <c>TapGestureRecognizer</c> on a parent of the surface), which cancel the surface's touches when they recognize.
/// </summary>
internal enum SkUiNativeTapState
{
    /// <summary>Nothing drawn takes a tap or long press of the touch: native ancestors may recognize.</summary>
    None,
    /// <summary>A drawn long press may still fire; released now, the touch is not taken (ancestors may recognize then).</summary>
    Holding,
    /// <summary>Released now, the touch completes a drawn tap: ancestors must not recognize.</summary>
    Tapping,
    /// <summary>A drawn gesture claimed the touch (a long press fired, a scroller caught a fling, a drag began).</summary>
    Claimed
}

/// <summary>One pointer's competition between recognizers.</summary>
internal sealed class SkUiGestureArena(long pointerId, SkUiPointerRouter router, Point start, SkUiPointerDevice device = SkUiPointerDevice.Touch)
{
    private bool _open = true;
    private bool _ended;
    private bool _releasing;
    /// <summary>The winner while the release was delivered, kept when the release's own handlers remove it (issue #95).</summary>
    private SkUiGestureRecognizer? _releaseWinner;

    public long PointerId { get; } = pointerId;
    public Point Start { get; } = start;
    /// <summary>What produces the pointer's samples, as reported on its press.</summary>
    public SkUiPointerDevice Device { get; } = device;

    /// <summary>The buttons the pointer was pressed with.</summary>
    public SkUiPointerButtons Buttons { get; init; }
    public List<SkUiGestureRecognizer> Members { get; } = [];
    public SkUiGestureRecognizer? Winner { get; private set; }
    /// <summary>The winner claimed explicitly (its gesture started) rather than winning by default.</summary>
    public bool WinnerClaimed { get; private set; }
    public bool SlopExceeded { get; set; }
    /// <summary>A member was cancelled from outside (detached / disabled element).</summary>
    public bool Invalidated { get; set; }

    /// <summary>
    /// The winner when the arena ended (<see cref="Winner"/> is cleared then); diagnostics. After a release, the member that
    /// won it also when what it ran ended the press first or took it out of the arena (a popup cancelling the surface's
    /// pointers, the control disabling itself or leaving the tree).
    /// </summary>
    public SkUiGestureRecognizer? EndWinner { get; private set; }

    /// <summary>
    /// The member that takes a release that did not move (diagnostics): the winner, else the innermost member that stays for
    /// the sweep (a discrete one, or one that does not resign: <see cref="SkUiGestureRecognizer.ResignsOnStillRelease"/>), as
    /// members that have not claimed and resign (a scroller, a pan, a swipe, a long press that has not fired) leave before the
    /// arena is swept; else the innermost member, which leads the press but will not take it.
    /// </summary>
    public SkUiGestureRecognizer? PredictedWinner =>
        Winner ?? Members.Find(member => member.IsDiscrete || !member.ResignsOnStillRelease) ?? (Members.Count > 0 ? Members[0] : null);

    public void Add(SkUiGestureRecognizer recognizer)
    {
        Members.Add(recognizer);
        recognizer.JoinArena(this);
    }

    /// <summary>Press dispatch finished: a sole member wins by default.</summary>
    public void Close()
    {
        _open = false;
        if (Winner is null && Members.Count == 1)
            Resolve(Members[0], explicitClaim: false);
    }

    public void Resolve(SkUiGestureRecognizer recognizer, bool explicitClaim)
    {
        if (Winner is not null)
        {
            if (ReferenceEquals(Winner, recognizer) && explicitClaim && !WinnerClaimed)
            {
                WinnerClaimed = true;
                router.OnArenaChanged();
            }
            return;
        }
        if (!Members.Contains(recognizer))
            return;
        Winner = recognizer;
        WinnerClaimed = explicitClaim;
        if (_releasing)
            _releaseWinner = recognizer; // before OnAccepted, which completes a released tap (runs its handler)
        using (var snapshot = new SkUiListSnapshot<SkUiGestureRecognizer>(Members))
            foreach (var member in snapshot.Span)
                if (!ReferenceEquals(member, recognizer))
                    Remove(member, rejected: true);
        recognizer.OnAccepted(PointerId);
        router.OnArenaChanged();
    }

    public void Remove(SkUiGestureRecognizer recognizer, bool rejected) => Remove(recognizer, rejected, cancelled: false);

    /// <summary>A member cancelled from outside: its element was disabled or detached (<see cref="SkUiGestureRecognizer.Cancel"/>).</summary>
    public void Cancel(SkUiGestureRecognizer recognizer)
    {
        Invalidated = true;
        Remove(recognizer, rejected: true, cancelled: true);
    }

    private void Remove(SkUiGestureRecognizer recognizer, bool rejected, bool cancelled)
    {
        if (!Members.Remove(recognizer))
            return;
        recognizer.LeaveArena(this);
        if (ReferenceEquals(Winner, recognizer))
        {
            Winner = null;
            // The release's winner giving it up itself (a scroller resigning a release that did not move) did not take it;
            // one the release's own handler disabled or detached did.
            if (!cancelled && ReferenceEquals(_releaseWinner, recognizer))
                _releaseWinner = null;
        }
        if (rejected)
            recognizer.OnRejected(PointerId);
        if (!_open && Winner is null && Members.Count == 1)
            Resolve(Members[0], explicitClaim: false);
        router.OnArenaChanged();
    }

    /// <summary>The release is about to be delivered to the members: the winner from here on is the release's winner.</summary>
    public void BeginRelease()
    {
        _releasing = true;
        _releaseWinner = Winner;
    }

    /// <summary>Release: an undecided arena is won by the innermost remaining member.</summary>
    public void Sweep()
    {
        if (Winner is null && Members.Count > 0)
            Resolve(Members[0], explicitClaim: false);
    }

    /// <summary>
    /// Ends the arena: members leave silently (released) or are rejected (cancelled). Only the first call counts: a handler
    /// the release ran may have ended the arena already (<see cref="SkUiPointerRouter.CancelAll"/>).
    /// </summary>
    public void End(bool cancelled)
    {
        if (_ended)
            return;
        _ended = true;
        EndWinner = Winner ?? _releaseWinner;
        using var snapshot = new SkUiListSnapshot<SkUiGestureRecognizer>(Members);
        foreach (var member in snapshot.Span)
        {
            Members.Remove(member);
            member.LeaveArena(this);
            if (cancelled)
                member.OnRejected(PointerId);
        }
        Winner = null;
    }
}

/// <summary>
/// Routes a surface root's pointer samples (<see cref="ISkUiView.Touch"/>): hit-tests once per press through the
/// drawn tree (SkUi* and Core alike), runs one <see cref="SkUiGestureArena"/> per pointer, and routes wheel deltas to
/// the innermost scroller that can scroll. UI thread only.
/// </summary>
internal sealed class SkUiPointerRouter(ISkUiInputNode root)
{
    private readonly Dictionary<long, SkUiGestureArena> _arenas = [];
    /// <summary>The hovered node and its ancestors up to the root, innermost first.</summary>
    private readonly List<ISkUiInputNode> _hovered = [];
    private readonly List<ISkUiInputNode> _hoverChain = [];
    private ISkUiInputNode? _hoveredToolTipNode;
    private string? _hoveredToolTipText;
    private Action? _hoveredToolTipChanged;
    private bool _watchesToolTips;

    /// <summary>
    /// Routers of this UI thread with a hover a platform follows (<see cref="HoveredToolTipChanged"/> subscribed): a tooltip set
    /// while the pointer rests re-checks only them. Usually none or one.
    /// </summary>
    [ThreadStatic] private static List<SkUiPointerRouter>? _toolTipWatchers;
    private readonly List<SkUiGestureRecognizer> _recognizers = [];
    private readonly List<ISkUiRenderable> _children = [];

    /// <summary>Arenas alive in the process (detached subtrees only need cancelling while any exist).</summary>
    internal static int ActiveArenas { get; private set; }

    /// <summary>Raised when <see cref="NativeState"/> may have changed (native parent coordination).</summary>
    internal event Action? NativeStateChanged;

    internal bool HasActiveArenas => _arenas.Count > 0;

    /// <summary>Per-pointer arenas still open (diagnostics: a stuck one means a pointer never ended).</summary>
    internal int ActiveArenaCount => _arenas.Count;

    /// <summary>Current meaning of the drawn gestures for native ancestors.</summary>
    internal SkUiNativeGestureState NativeState
    {
        get
        {
            var state = SkUiNativeGestureState.None;
            foreach (var arena in _arenas.Values)
            {
                if (arena.Winner is { IsExclusive: true } && arena.WinnerClaimed)
                    return SkUiNativeGestureState.Claimed;
                if (!arena.SlopExceeded && arena.Members.Exists(member => member.IsExclusive))
                    state = SkUiNativeGestureState.Pending;
            }
            return state;
        }
    }

    /// <summary>
    /// <see cref="NativeState"/> of one pointer: <c>Claimed</c> once a continuous drawn gesture took it, <c>Pending</c>
    /// while one still may (within the slop), otherwise <c>None</c> (also when the pointer is unknown or ended).
    /// </summary>
    internal SkUiNativeGestureState StateOf(long pointerId)
    {
        if (!_arenas.TryGetValue(pointerId, out var arena))
            return SkUiNativeGestureState.None;
        if (arena.Winner is { IsExclusive: true } && arena.WinnerClaimed)
            return SkUiNativeGestureState.Claimed;
        return !arena.SlopExceeded && arena.Members.Exists(member => member.IsExclusive)
            ? SkUiNativeGestureState.Pending
            : SkUiNativeGestureState.None;
    }

    /// <summary>
    /// Current meaning of the drawn taps for native ancestor tap / long-press recognizers, over all pointers (the
    /// strongest wins: <c>Claimed</c>, then <c>Tapping</c>, then <c>Holding</c>).
    /// </summary>
    internal SkUiNativeTapState NativeTapState
    {
        get
        {
            var state = SkUiNativeTapState.None;
            foreach (var arena in _arenas.Values)
            {
                var arenaState = TapStateOf(arena);
                if (arenaState > state)
                    state = arenaState;
            }
            return state;
        }
    }

    /// <summary>The arena of a pointer still down on this root; <c>null</c> when it is unknown or ended (diagnostics).</summary>
    internal SkUiGestureArena? ArenaOf(long pointerId) => _arenas.GetValueOrDefault(pointerId);

    internal static SkUiNativeTapState TapStateOf(SkUiGestureArena arena)
    {
        if (arena.Winner is { } winner && arena.WinnerClaimed && (winner.IsExclusive || winner.HoldsNativeTaps))
            return SkUiNativeTapState.Claimed;
        var state = SkUiNativeTapState.None;
        foreach (var member in arena.Members)
        {
            if (member.IsDiscrete)
                return SkUiNativeTapState.Tapping;
            if (member.HoldsNativeTaps)
                state = SkUiNativeTapState.Holding;
        }
        return state;
    }

    internal void OnArenaChanged() => NativeStateChanged?.Invoke();

    public bool Dispatch(SkUiTouchEvent touch) => Dispatch(touch, overlay: null);

    /// <summary>
    /// A pointer that started on a native overlay (<see cref="SkUiMauiContentView"/>): only the <b>continuous</b>
    /// recognizers (scroll, pan, swipe, pinch) of the overlay's drawn ancestors compete, so a drag can scroll the drawn
    /// content under the native control while taps, text selection and cursor placement stay native. The platform
    /// cancels the native touch once <see cref="NativeState"/> reports <see cref="SkUiNativeGestureState.Claimed"/>.
    /// </summary>
    public bool DispatchFromOverlay(SkUiTouchEvent touch, ISkUiInputNode overlay) => Dispatch(touch, overlay);

    private bool Dispatch(SkUiTouchEvent touch, ISkUiInputNode? overlay)
    {
        var time = touch.Timestamp ?? SkUiGestureSettings.Now;
        switch (touch.Action)
        {
            case SkUiTouchAction.Wheel:
                return DispatchWheel(touch);
            case SkUiTouchAction.HoverMoved:
                Hover(touch.Position);
                return false;
            case SkUiTouchAction.HoverExited:
                ClearHover();
                return false;
            case SkUiTouchAction.Pressed:
                SkUiFocusManager.NotePointerInput();
                return overlay is null ? Press(touch, time) : PressFromOverlay(touch, time, overlay);
        }
        if (!_arenas.TryGetValue(touch.Id, out var arena))
            return false;
        // The pointer stays taken until release (even after every member resigned), unless the elements that took it
        // left this root or became disabled / hidden.
        var handled = !((Validate(arena) | arena.Invalidated) && arena.Members.Count == 0);
        if (touch.Action == SkUiTouchAction.Cancelled)
        {
            EndArena(arena, cancelled: true);
            return handled;
        }
        var pointer = new SkUiPointer(touch.Id, touch.Position, arena.Start, time, this, arena.Device, arena.Buttons, touch.Modifiers);
        var slop = SkUiGestureSettings.TouchSlop;
        if (!arena.SlopExceeded && (Math.Pow(pointer.TotalX, 2) + Math.Pow(pointer.TotalY, 2)) > slop * slop)
        {
            arena.SlopExceeded = true;
            OnArenaChanged();
        }
        if (touch.Action == SkUiTouchAction.Released)
            arena.BeginRelease();
        using (var snapshot = new SkUiListSnapshot<SkUiGestureRecognizer>(arena.Members))
        {
            foreach (var member in snapshot.Span)
            {
                if (!arena.Members.Contains(member))
                    continue;
                if (touch.Action == SkUiTouchAction.Moved)
                    member.OnPointerMoved(pointer);
                else
                    member.OnPointerReleased(pointer);
            }
        }
        if (touch.Action == SkUiTouchAction.Released)
        {
            arena.Sweep();
            EndArena(arena, cancelled: false);
        }
        return handled;
    }

    /// <summary>Cancels every pointer (surface detached, root disabled…) and clears the hover.</summary>
    public void CancelAll()
    {
        foreach (var arena in _arenas.Values.ToArray())
            EndArena(arena, cancelled: true);
        EndPinch();
        ClearHover();
    }

    /// <summary>
    /// A hovering pointer at <paramref name="position"/> (root coordinates): the topmost hit-test-visible node there and
    /// its ancestors are pointer-over, as with native hover (a parent stays hovered while the pointer is over a child);
    /// nodes that left the chain are told first. Passive nodes count; a disabled node ends the search like a press does.
    /// </summary>
    private void Hover(Point position)
    {
        _hoverChain.Clear();
        for (var node = FindTarget(root, ToSk(position), isRoot: true, requireParticipant: false);
             node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            if (node.HitTestsSelf)
                _hoverChain.Add(node);
            if (ReferenceEquals(node, root))
                break;
        }
        foreach (var node in _hovered)
            if (!_hoverChain.Contains(node))
                node.SetPointerOver(false);
        // Outermost first, as native hover enters a parent before its child. Unconditional (SetPointerOver ignores an
        // unchanged value): a node detached while hovered cleared its own flag, and may be back under the pointer.
        for (var index = _hoverChain.Count - 1; index >= 0; index--)
            _hoverChain[index].SetPointerOver(true);
        for (var index = _hoverChain.Count - 1; index >= 0; index--)
            _hoverChain[index].PointerHovered(this, position);
        _hovered.Clear();
        _hovered.AddRange(_hoverChain);
        _hoverChain.Clear();
        TrackHoveredToolTip();
    }

    /// <summary>Nothing is pointer-over any more (the pointer left, or the surface went away).</summary>
    internal void ClearHover()
    {
        if (_hovered.Count == 0)
        {
            TrackHoveredToolTip();
            return;
        }
        using var left = new SkUiListSnapshot<ISkUiInputNode>(_hovered);
        _hovered.Clear();
        TrackHoveredToolTip();
        foreach (var node in left.Span)
            node.SetPointerOver(false);
    }

    /// <summary>
    /// The hovered tooltip changed: another node shows one (or none does), its text changed under a resting pointer
    /// (<see cref="OnToolTipChanged"/>), or a press closed it and the pointer moved again (<see cref="ResetHoveredToolTip"/>).
    /// Platforms that time tooltips themselves (Windows) follow it.
    /// </summary>
    internal event Action? HoveredToolTipChanged
    {
        add
        {
            _hoveredToolTipChanged += value;
            TrackHoveredToolTip();
        }
        remove
        {
            _hoveredToolTipChanged -= value;
            TrackHoveredToolTip();
        }
    }

    /// <summary>
    /// The tooltip of the hovered node (or its nearest ancestor with one), read now; <c>null</c> for none, or when that node
    /// left the tree under the pointer.
    /// </summary>
    internal SkUiToolTipTarget? HoveredToolTip =>
        _hoveredToolTipNode is { } node ? ToolTipOf(node) : null;

    /// <summary>
    /// A press closed the tooltip: the next hover move reports the hovered tooltip as new, so it opens again after the delay
    /// (the pointer moving on, as a native view's tooltip shows again).
    /// </summary>
    internal void ResetHoveredToolTip()
    {
        _hoveredToolTipNode = null;
        _hoveredToolTipText = null;
    }

    /// <summary>A node's tooltip text changed (UI thread): routers with a followed hover re-check theirs.</summary>
    internal static void OnToolTipChanged()
    {
        if (_toolTipWatchers is not { Count: > 0 } watchers)
            return;
        // Backwards: a router that stops watching removes itself.
        for (var index = watchers.Count - 1; index >= 0; index--)
            watchers[index].TrackHoveredToolTip();
    }

    /// <summary>
    /// The tooltip at <paramref name="position"/> (root coordinates): of the topmost hit-test-visible node there, or of its
    /// nearest ancestor with one, as hover finds them; for platforms that ask by position (Apple's tooltip interaction).
    /// </summary>
    internal SkUiToolTipTarget? ToolTipAt(Point position)
    {
        for (var node = FindTarget(root, ToSk(position), isRoot: true, requireParticipant: false);
             node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            if (node.HitTestsSelf && ToolTipOf(node) is { } target)
                return target;
            if (ReferenceEquals(node, root))
                break;
        }
        return null;
    }

    private static ISkUiInputNode? FindToolTipNode(List<ISkUiInputNode> chain)
    {
        foreach (var node in chain)
            if (!string.IsNullOrEmpty(node.ToolTipText))
                return node;
        return null;
    }

    /// <summary>Finds the hovered tooltip (node and text) and raises <see cref="HoveredToolTipChanged"/> when it changed.</summary>
    private void TrackHoveredToolTip()
    {
        var watches = _hoveredToolTipChanged is not null && _hovered.Count > 0;
        if (watches != _watchesToolTips)
        {
            _watchesToolTips = watches;
            if (watches)
                (_toolTipWatchers ??= []).Add(this);
            else
                _toolTipWatchers?.Remove(this);
        }
        var node = FindToolTipNode(_hovered);
        var text = node?.ToolTipText;
        // Exact comparisons: whether anything changed, not a measure.
        if (ReferenceEquals(_hoveredToolTipNode, node) && _hoveredToolTipText == text)
            return;
        _hoveredToolTipNode = node;
        _hoveredToolTipText = text;
        _hoveredToolTipChanged?.Invoke();
    }

    private SkUiToolTipTarget? ToolTipOf(ISkUiInputNode node) =>
        node.ToolTipText is { Length: > 0 } text && MapToRoot(node) is { } bounds ? new SkUiToolTipTarget(text, bounds) : null;

    /// <summary>
    /// The bounds of <paramref name="node"/> in root coordinates (through transforms and scroll offsets); <c>null</c> when it is
    /// not under this root (it left the tree).
    /// </summary>
    internal Rect? MapToRoot(ISkUiRenderable node)
    {
        if (!TryGetToRootMatrix(node, out var toRoot))
            return null;
        var bounds = toRoot.MapRect(GetProps(node).Bounds);
        return new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
    }

    /// <summary>
    /// The matrix from <paramref name="node"/>'s coordinates to the root's, built from the root down (recursive: no list per
    /// call, the depth is the tree's); <c>false</c> when the node is not under this root.
    /// </summary>
    private bool TryGetToRootMatrix(ISkUiRenderable node, out SKMatrix toRoot)
    {
        if (ReferenceEquals(node, root))
        {
            toRoot = SKMatrix.Identity;
            return true;
        }
        if (node.RenderParent is not { } parent || !TryGetToRootMatrix(parent, out toRoot))
        {
            toRoot = default;
            return false;
        }
        var props = GetProps(node);
        if (!props.Pinned)
            toRoot = toRoot.PreConcat(GetProps(parent).ChildrenMatrix);
        toRoot = toRoot.PreConcat(props.Matrix);
        return true;
    }

    private bool Press(SkUiTouchEvent touch, TimeSpan time)
    {
        if (_arenas.TryGetValue(touch.Id, out var stale))
            EndArena(stale, cancelled: true);
        var handle = FocusedTextHandleAt(touch);
        var leaf = handle ?? FindTarget(root, ToSk(touch.Position), isRoot: true, requireParticipant: true);
        if (handle is null && SkUiHitSlop.Any)
            leaf = SlopTargetAt(touch.Position, leaf) ?? leaf;
        // What an overlay shows without being modal (an autocomplete's list) closes on a press outside it, which goes on to its target.
        if (root is SkUiView surface)
            SkUiSurfaceOverlay.OnSurfacePressed(surface, leaf, touch.Position);
        if (leaf is null)
            return false;
        if (root is SkUiView { FocusManagerIfCreated: { PointerPressFocuses: true } focus })
            focus.OnPointerPressed(leaf, touch.Position);
        var arena = new SkUiGestureArena(touch.Id, this, touch.Position, touch.Device) { Buttons = touch.Buttons };
        if (!leaf.IsInputEnabled)
        {
            // Disabled: takes the pointer until release without reacting, so what is underneath gets no tap; the continuous
            // gestures of its ancestors still compete, so a scroller around it scrolls. FindTarget stops at the outermost node
            // whose input is disabled, so every ancestor here is enabled: a disabled scroller is the leaf, never in this arena.
            if (!ReferenceEquals(leaf, root) && leaf.RenderParent is ISkUiInputNode parent)
            {
                AddMembers(arena, parent, continuousOnly: true);
                if (arena.Members.Count > 0 && Open(arena, touch, time))
                    return true;
                arena = new SkUiGestureArena(touch.Id, this, touch.Position, touch.Device) { Buttons = touch.Buttons };
            }
            _arenas[touch.Id] = arena;
            ActiveArenas++;
            arena.Close();
            return true;
        }
        AddMembers(arena, leaf, continuousOnly: false);
        return Open(arena, touch, time);
    }

    /// <summary>
    /// The focused text field when a finger presses one of its handles: they hang outside the field (the insertion handle under
    /// the caret), where the hit test, bounded by each node's rectangle, would not find it. Only where they are drawn: inside the
    /// clips of the field's ancestors (a scroller's viewport hides a handle hanging past it).
    /// </summary>
    private ISkUiInputNode? FocusedTextHandleAt(SkUiTouchEvent touch)
    {
        if (touch.Device != SkUiPointerDevice.Touch || root is not SkUiView { FocusManagerIfCreated.Focused: ISkUiTextInputNode field }
            || field is not ISkUiInputNode node || !node.IsHitTestVisible || !node.HitTestsSelf || !node.IsInputEnabled || !IsLive(node))
            return null;
        return MapInsideClips(node, touch.Position) is { } local && field.HitsTextHandle(local) ? node : null;
    }

    private readonly List<ISkUiRenderable> _chain = [];
    private readonly List<ISkUiInputNode> _slopNodes = [];

    /// <summary>
    /// The node whose hit slop holds <paramref name="rootPoint"/>, when the ordinary search found <paramref name="exact"/>
    /// (or nothing) there: only a node <paramref name="exact"/> is an ancestor of (a row, a scroller around it) takes the
    /// press from it, so an exact hit on any other node wins over a slop. Slops are cut by the clips of the node's ancestors.
    /// Of several, the node whose rectangle is nearest the point.
    /// </summary>
    private ISkUiInputNode? SlopTargetAt(Point rootPoint, ISkUiInputNode? exact)
    {
        _slopNodes.Clear();
        SkUiHitSlop.Collect(_slopNodes);
        ISkUiInputNode? best = null;
        var bestDistance = double.PositiveInfinity;
        try
        {
            foreach (var node in _slopNodes)
            {
                if (ReferenceEquals(node, exact) || (exact is not null && !IsAncestor(exact, node)) || !IsLive(node))
                    continue;
                var slop = node.HitSlop;
                if (!SkUiHitSlop.Has(slop, 0) || MapInsideClips(node, rootPoint) is not { } local)
                    continue;
                var size = GetSize(node);
                if (local.X < -slop.Left || local.Y < -slop.Top || local.X > size.Width + slop.Right || local.Y > size.Height + slop.Bottom)
                    continue;
                _recognizers.Clear();
                node.CollectGestureRecognizers(_recognizers);
                var participates = _recognizers.Count > 0;
                _recognizers.Clear();
                if (!participates)
                    continue;
                var dx = Math.Max(0, Math.Max(-local.X, local.X - size.Width));
                var dy = Math.Max(0, Math.Max(-local.Y, local.Y - size.Height));
                var distance = dx * dx + dy * dy;
                if (distance < bestDistance)
                    (best, bestDistance) = (node, distance);
            }
        }
        finally
        {
            _slopNodes.Clear();
        }
        return best;
    }

    private static bool IsAncestor(ISkUiRenderable ancestor, ISkUiRenderable node)
    {
        for (var current = node.RenderParent; current is not null; current = current.RenderParent)
            if (ReferenceEquals(current, ancestor))
                return true;
        return false;
    }

    /// <summary>
    /// <paramref name="rootPoint"/> in <paramref name="node"/>'s local coordinates (as <see cref="MapToNode"/>), or <c>null</c> when an
    /// ancestor clips it away: outside a children clip (a scroller's viewport) or the bounds of an ancestor that clips to them, or under what covers an ancestor.
    /// </summary>
    private Point? MapInsideClips(ISkUiRenderable node, Point rootPoint)
    {
        _chain.Clear();
        for (ISkUiRenderable? current = node; current is not null && !ReferenceEquals(current, root); current = current.RenderParent)
            _chain.Add(current);
        try
        {
            if (_chain.Count == 0 || _chain[^1].RenderParent is null)
                return ReferenceEquals(node, root) ? rootPoint : null;
            var point = ToSk(rootPoint);
            var parentProps = GetProps(root);
            for (var index = _chain.Count - 1; index >= 0; index--)
            {
                var props = GetProps(_chain[index]);
                if (!props.Pinned)
                {
                    if (!parentProps.ChildrenClipRect.IsEmpty && !parentProps.ChildrenClipRect.Contains(point.X, point.Y))
                        return null;
                    point = parentProps.MapToChildren(point);
                }
                if (props.Matrix.TryInvert(out var inverse))
                    point = inverse.MapPoint(point);
                // The node itself draws its handles past its bounds; its ancestors' clips hold.
                if (index > 0 && props.ClipToBounds && !props.Bounds.Contains(point.X, point.Y))
                    return null;
                if (_chain[index] is ISkUiInputNode { UncoveredRect: { } uncovered } && !uncovered.Contains(point.X, point.Y))
                    return null;
                parentProps = props;
            }
            return new Point(point.X, point.Y);
        }
        finally
        {
            _chain.Clear();
        }
    }

    private bool PressFromOverlay(SkUiTouchEvent touch, TimeSpan time, ISkUiInputNode overlay)
    {
        if (_arenas.TryGetValue(touch.Id, out var stale))
            EndArena(stale, cancelled: true);
        if (overlay.RenderParent is not ISkUiInputNode parent || !IsLive(overlay))
            return false;
        var arena = new SkUiGestureArena(touch.Id, this, touch.Position, touch.Device) { Buttons = touch.Buttons };
        AddMembers(arena, parent, continuousOnly: true);
        return Open(arena, touch, time);
    }

    private void AddMembers(SkUiGestureArena arena, ISkUiInputNode leaf, bool continuousOnly)
    {
        for (var node = leaf; node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            _recognizers.Clear();
            if (node.HitTestsSelf)
                node.CollectGestureRecognizers(_recognizers);
            foreach (var recognizer in _recognizers)
            {
                if ((continuousOnly && !recognizer.IsExclusive) || (_secondaryClick && !recognizer.TakesSecondaryClick))
                    continue;
                recognizer.Node = node;
                if (!arena.Members.Contains(recognizer))
                    arena.Add(recognizer);
            }
            if (ReferenceEquals(node, root))
                break;
        }
        _recognizers.Clear();
    }

    private bool Open(SkUiGestureArena arena, SkUiTouchEvent touch, TimeSpan time)
    {
        _arenas[touch.Id] = arena;
        ActiveArenas++;
        var pointer = new SkUiPointer(touch.Id, touch.Position, touch.Position, time, this, arena.Device, arena.Buttons, touch.Modifiers);
        using (var snapshot = new SkUiListSnapshot<SkUiGestureRecognizer>(arena.Members))
            foreach (var member in snapshot.Span)
                if (arena.Members.Contains(member) && !member.OnPointerPressed(pointer))
                    arena.Remove(member, rejected: false);
        if (arena.Members.Count == 0 && arena.Winner is null)
        {
            _arenas.Remove(touch.Id);
            ActiveArenas--;
            return false;
        }
        arena.Close();
        OnArenaChanged();
        return true;
    }

    private void EndArena(SkUiGestureArena arena, bool cancelled)
    {
        // A handler may have ended this arena already, and a new press of the same pointer may hold the slot since.
        if (_arenas.TryGetValue(arena.PointerId, out var current) && ReferenceEquals(current, arena))
        {
            _arenas.Remove(arena.PointerId);
            ActiveArenas--;
        }
        arena.End(cancelled);
        OnArenaChanged();
    }

    /// <summary>Rejects members whose element left this root or became hidden, input-transparent or disabled; returns whether any did.</summary>
    private bool Validate(SkUiGestureArena arena)
    {
        var removed = false;
        using var snapshot = new SkUiListSnapshot<SkUiGestureRecognizer>(arena.Members);
        foreach (var member in snapshot.Span)
            if (member.Node is not { } node || !IsLive(node))
            {
                arena.Remove(member, rejected: true);
                removed = true;
            }
        return removed;
    }

    private bool IsLive(ISkUiInputNode node)
    {
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
        {
            if (current is ISkUiInputNode input && (!input.IsHitTestVisible || !input.IsInputEnabled
                    || (ReferenceEquals(current, node) ? !input.HitTestsSelf : !input.HitTestsChildren)))
                return false;
            if (ReferenceEquals(current, root))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Wheel and trackpad scrolling, from the innermost scroller under the pointer outwards: each scroller uses the axes it
    /// can move that way, and the rest goes on to the outer ones.
    /// </summary>
    private bool DispatchWheel(SkUiTouchEvent touch) => Wheel(touch.Position, touch.WheelDeltaX, touch.WheelDelta, touch.IsTrackpadScroll, apply: true);

    /// <summary>
    /// Whether a wheel or trackpad delta at <paramref name="position"/> (root coordinates; positive towards the start of each
    /// axis) would be used by the drawn tree now, without using it: <see cref="Dispatch(SkUiTouchEvent)"/> would return
    /// <c>true</c>. Apple surfaces ask it before taking a scroll gesture, so one the drawn tree cannot use goes to a native
    /// scroller around the surface (Windows forwards a wheel event the dispatch did not use).
    /// </summary>
    internal bool TakesWheel(Point position, double deltaX, double deltaY, bool isTrackpad = false) =>
        Wheel(position, deltaX, deltaY, isTrackpad, apply: false);

    /// <summary>
    /// The wheel walk, from the node under the pointer outwards: each scroller (or wheel handler) uses what it can and hands on the rest.
    /// Not <paramref name="apply"/>: only asks whether a node would use any of it (the first that would answers).
    /// </summary>
    private bool Wheel(Point position, double deltaX, double deltaY, bool isTrackpad, bool apply)
    {
        var rest = new Point(deltaX, deltaY);
        for (var node = FindTarget(root, ToSk(position), isRoot: true, requireParticipant: false);
             node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            // A disabled node (also a button whose command cannot run) and one that passes presses through pass the wheel on to
            // the scrollers around them: a disabled button in a drawn form does not keep the page from scrolling.
            if (!node.IsInputEnabled || !node.HitTestsSelf)
            {
                if (ReferenceEquals(node, root))
                    break;
                continue;
            }
            if (((node as ISkUiScrollHost)?.Scroller ?? (node as ISkUiWheelProxy)?.WheelScroller) is { } scroller)
            {
                if (!apply)
                {
                    if (scroller.TakesWheel(rest.X, rest.Y, isTrackpad))
                        return true;
                }
                else
                {
                    rest = scroller.Wheel(rest.X, rest.Y, isTrackpad);
                    if (rest.X == 0 && rest.Y == 0)
                        return true;
                }
            }
            else if (node is ISkUiWheelHandler handler)
            {
                if (!apply)
                {
                    if (handler.TakesWheel(rest.X, rest.Y))
                        return true;
                }
                else
                {
                    rest = handler.OnWheel(rest.X, rest.Y);
                    if (rest.X == 0 && rest.Y == 0)
                        return true;
                }
            }
            if (ReferenceEquals(node, root))
                break;
        }
        // Exact: the rest is the input itself unless a node used some of it.
        return rest.X != deltaX || rest.Y != deltaY;
    }

    /// <summary>
    /// The end of a trackpad scroll at <paramref name="position"/> (root coordinates), with the velocity the fingers left with (DIPs per
    /// second, positive towards the start of each axis): as for the wheel, each axis goes to the innermost scroller that can move that
    /// way, which glides on. What takes the wheel without scrolling (a zoom view, an editor's text) ends it: nothing around it glides.
    /// </summary>
    internal void WheelFling(Point position, double velocityX, double velocityY)
    {
        var velocity = new Point(velocityX, velocityY);
        var vertical = Math.Abs(velocityY) >= Math.Abs(velocityX);
        var mainAxisTaken = Wheel(position, vertical ? 0 : velocityX, vertical ? velocityY : 0, isTrackpad: true, apply: false);
        var rest = velocity;
        for (var node = FindTarget(root, ToSk(position), isRoot: true, requireParticipant: false);
             node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            if (node.IsInputEnabled && node.HitTestsSelf)
            {
                if (((node as ISkUiScrollHost)?.Scroller ?? (node as ISkUiWheelProxy)?.WheelScroller) is { } scroller)
                {
                    rest = scroller.WheelFling(rest, velocity, mainAxisTaken);
                    if (rest.X == 0 && rest.Y == 0) // exact: a used axis is set to 0
                        return;
                }
                else if (node is ISkUiWheelHandler handler && handler.TakesWheel(rest.X, rest.Y))
                    return;
            }
            if (ReferenceEquals(node, root))
                return;
        }
    }

    private bool _secondaryClick;

    /// <summary>
    /// A right click the platform reports as a whole, not as a press and a release (Mac Catalyst). Only recognizers with a use for it
    /// join its arena (<see cref="SkUiGestureRecognizer.TakesSecondaryClick"/>): it does not press a button. Nothing while another
    /// pointer is down: that one has the gesture.
    /// </summary>
    /// <returns>Whether something drawn took it.</returns>
    internal bool SecondaryClick(Point position)
    {
        if (HasActiveArenas)
            return false;
        var press = new SkUiTouchEvent(SecondaryPointerId, SkUiTouchAction.Pressed, position, Device: SkUiPointerDevice.Mouse) { Buttons = SkUiPointerButtons.Secondary };
        bool taken;
        _secondaryClick = true;
        try
        {
            // A disabled view keeps the press from what is underneath, but has no use for it.
            taken = Dispatch(press) && _arenas.TryGetValue(SecondaryPointerId, out var arena) && (arena.Members.Count > 0 || arena.Winner is not null);
        }
        finally
        {
            _secondaryClick = false;
        }
        Dispatch(press with { Action = SkUiTouchAction.Released });
        return taken;
    }

    /// <summary>The pointer id of a <see cref="SecondaryClick"/>, apart from those of touches (from 1).</summary>
    internal const long SecondaryPointerId = -1;

    private SkUiPinchGestureRecognizer? _pinched;

    /// <summary>Whether a trackpad pinch at <paramref name="position"/> (root coordinates) would reach a drawn pinch gesture (<see cref="Pinch"/>).</summary>
    internal bool TakesPinch(Point position) => FindPinch(position) is not null;

    /// <summary>
    /// A trackpad pinch: it has a scale and the pointer's position but no fingers, so it has no arena either. It goes to the innermost
    /// pinch gesture under the pointer when it starts, and stays with it.
    /// </summary>
    /// <param name="status">The phase.</param>
    /// <param name="position">The pointer in root coordinates.</param>
    /// <param name="scale">Scale change since the previous update.</param>
    /// <param name="totalScale">Scale since the pinch started.</param>
    internal void Pinch(GestureStatus status, Point position, double scale, double totalScale)
    {
        if (status == GestureStatus.Started)
        {
            EndPinch();
            _pinched = FindPinch(position);
        }
        if (_pinched is not { Node: { } node } pinched)
            return;
        if (!IsLive(node))
        {
            EndPinch();
            return;
        }
        if (status is GestureStatus.Completed or GestureStatus.Canceled)
            _pinched = null;
        pinched.RaiseTrackpad(status, scale, totalScale, MapToNode(node, position));
    }

    private void EndPinch()
    {
        var pinched = _pinched;
        _pinched = null;
        pinched?.RaiseTrackpad(GestureStatus.Canceled, 1, 1, Point.Zero);
    }

    private SkUiPinchGestureRecognizer? FindPinch(Point position) =>
        FindRecognizer(position, static recognizer => recognizer is SkUiPinchGestureRecognizer) as SkUiPinchGestureRecognizer;

    /// <summary>
    /// Whether a drawn text field is under the pointer at <paramref name="position"/> (root coordinates), so that a right click there may
    /// open its edit menu (<see cref="SecondaryClick"/> decides). Asking changes nothing.
    /// </summary>
    internal bool HitsTextField(Point position) =>
        FindRecognizer(position, static recognizer => recognizer is SkUiTextFieldGestures) is not null;

    /// <summary>The innermost recognizer under <paramref name="position"/> (root coordinates) that matches.</summary>
    private SkUiGestureRecognizer? FindRecognizer(Point position, Predicate<SkUiGestureRecognizer> matches)
    {
        var node = FindTarget(root, ToSk(position), isRoot: true, requireParticipant: true);
        // As a press: a disabled node keeps the pointer from what is underneath, not from its ancestors.
        if (node is { IsInputEnabled: false })
            node = ReferenceEquals(node, root) ? null : node.RenderParent as ISkUiInputNode;
        for (; node is not null; node = node.RenderParent as ISkUiInputNode)
        {
            _recognizers.Clear();
            if (node.HitTestsSelf)
                node.CollectGestureRecognizers(_recognizers);
            var found = _recognizers.Find(matches);
            _recognizers.Clear();
            if (found is not null)
            {
                found.Node = node;
                return found;
            }
            if (ReferenceEquals(node, root))
                break;
        }
        return null;
    }

    /// <summary>
    /// Set by the platform handler: whether a native ancestor of the surface (a MAUI ScrollView around it) can scroll by an
    /// offset delta (positive: towards the end). A drawn scroller at its edge then leaves the drag to it instead of
    /// overscrolling.
    /// </summary>
    internal Func<double, double, bool>? NativeAncestorCanScroll { get; set; }

    /// <summary>
    /// Topmost node under <paramref name="local"/> that reacts (has recognizers) or blocks (disabled); passive nodes
    /// let the search continue underneath. Nodes are only hit inside their arranged rectangle (the root always), or where they
    /// reach past it (<see cref="ISkUiInputNode.HitsOutsideBounds"/>). A node that
    /// does not hit-test itself (<see cref="ISkUiInputNode.HitTestsSelf"/>) is searched for children only.
    /// </summary>
    private ISkUiInputNode? FindTarget(ISkUiInputNode node, SKPoint local, bool isRoot, bool requireParticipant)
    {
        if (!node.IsHitTestVisible)
            return null;
        var props = GetProps(node);
        if (!isRoot && !props.Bounds.Contains(local.X, local.Y) && !node.HitsOutsideBounds(new Point(local.X, local.Y)))
            return null;
        // Faded out or clipped by a scroll link: neither it nor its children are there for pointers.
        if (!isRoot && !props.LinksAllowHit(local))
            return null;
        if (node.UncoveredRect is { } uncovered && !uncovered.Contains(local.X, local.Y))
            return null;
        var hitTestsSelf = node.HitTestsSelf;
        if (!node.IsInputEnabled && hitTestsSelf && node.HitsSelfAt(new Point(local.X, local.Y)))
            return node;
        var clip = props.ChildrenClipRect;
        var insideClip = clip.IsEmpty || clip.Contains(local.X, local.Y);
        // Pinned children, then (inside the clip) the others; none when the node hides its subtree from pointers.
        var passes = !node.HitTestsChildren ? 0 : insideClip ? 2 : 1;
        var start = _children.Count;
        node.GetRenderChildren(_children);
        var childrenPoint = props.MapToChildren(local);
        try
        {
            // Pinned children draw above the others, in local coordinates and outside the children clip: they are hit
            // first; the others only inside the clip.
            for (var pass = 0; pass < passes; pass++)
                for (var index = _children.Count - 1; index >= start; index--)
                {
                    if (_children[index] is not ISkUiInputNode child || !child.IsHitTestVisible)
                        continue;
                    var childProps = GetProps(child);
                    if (childProps.Pinned != (pass == 0) || !childProps.Matrix.TryInvert(out var inverse))
                        continue;
                    if (FindTarget(child, inverse.MapPoint(childProps.Pinned ? local : childrenPoint), isRoot: false, requireParticipant) is { } hit)
                        return hit;
                }
        }
        finally
        {
            _children.RemoveRange(start, _children.Count - start);
        }
        if (!hitTestsSelf || !node.HitsSelfAt(new Point(local.X, local.Y)))
            return null;
        if (!requireParticipant)
            return node;
        _recognizers.Clear();
        node.CollectGestureRecognizers(_recognizers);
        var participates = _recognizers.Count > 0;
        _recognizers.Clear();
        return participates ? node : null;
    }

    /// <summary>Whether <paramref name="element"/> is this router's root or drawn below it.</summary>
    internal bool Contains(object element)
    {
        for (var current = element as ISkUiRenderable; current is not null; current = current.RenderParent)
            if (ReferenceEquals(current, root))
                return true;
        return false;
    }

    /// <summary>Maps a root point into <paramref name="element"/>'s local coordinates (through transforms and scroll offsets).</summary>
    internal Point MapToNode(object element, Point rootPoint)
    {
        if (element is not ISkUiRenderable node || ReferenceEquals(node, root))
            return rootPoint;
        var chain = new List<ISkUiRenderable>(8);
        for (ISkUiRenderable? current = node; current is not null && !ReferenceEquals(current, root); current = current.RenderParent)
            chain.Add(current);
        if (chain[^1].RenderParent is null)
            return rootPoint; // not under this root
        var point = ToSk(rootPoint);
        ISkUiRenderable parent = root;
        for (var index = chain.Count - 1; index >= 0; index--)
        {
            var props = GetProps(chain[index]);
            if (!props.Pinned)
                point = GetProps(parent).MapToChildren(point);
            if (props.Matrix.TryInvert(out var inverse))
                point = inverse.MapPoint(point);
            parent = chain[index];
        }
        return new Point(point.X, point.Y);
    }

    internal static Size GetSize(ISkUiRenderable node)
    {
        var props = GetProps(node);
        return new Size(props.Width, props.Height);
    }

    private static SkUiRenderProps GetProps(ISkUiRenderable node)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props;
    }

    private static SKPoint ToSk(Point point) => new((float)point.X, (float)point.Y);
}
