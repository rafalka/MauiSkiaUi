namespace MauiSkiaUi;

/// <summary>A pointer sample delivered to <see cref="SkUiGestureRecognizer"/>s.</summary>
public readonly struct SkUiPointer
{
    private readonly SkUiPointerRouter? _router;

    internal SkUiPointer(long id, Point position, Point startPosition, TimeSpan timestamp, SkUiPointerRouter router,
        SkUiPointerDevice device = SkUiPointerDevice.Touch, SkUiPointerButtons buttons = SkUiPointerButtons.None,
        SkUiKeyModifiers modifiers = SkUiKeyModifiers.None)
    {
        Buttons = buttons;
        Modifiers = modifiers;
        Id = id;
        Position = position;
        StartPosition = startPosition;
        Timestamp = timestamp;
        Device = device;
        _router = router;
    }

    /// <summary>Stable pointer id.</summary>
    public long Id { get; }

    /// <summary>Position in the dispatching surface root's coordinates (DIPs).</summary>
    public Point Position { get; }

    /// <summary>Press position in the same coordinates.</summary>
    public Point StartPosition { get; }

    /// <summary>Sample time.</summary>
    public TimeSpan Timestamp { get; }

    /// <summary>What produces the pointer's samples (a finger, a mouse, a pen), as reported when it was pressed.</summary>
    public SkUiPointerDevice Device { get; }

    /// <summary>The buttons the pointer was pressed with (a right click: <see cref="SkUiPointerButtons.Secondary"/>).</summary>
    public SkUiPointerButtons Buttons { get; }

    /// <summary>The modifier keys held during this sample (<see cref="SkUiKeyModifiers.None"/> when the platform does not tell).</summary>
    public SkUiKeyModifiers Modifiers { get; }

    /// <summary>Distance moved since the press (surface DIPs).</summary>
    public double TotalX => Position.X - StartPosition.X;

    /// <inheritdoc cref="TotalX" />
    public double TotalY => Position.Y - StartPosition.Y;

    /// <summary>
    /// <see cref="Position"/> in <paramref name="element"/>'s local coordinates (an <see cref="SkUiView"/> or Core node
    /// under the same surface), through current transforms and scroll offsets.
    /// </summary>
    public Point GetPosition(object element) => _router?.MapToNode(element, Position) ?? Position;

    /// <summary>Maps any surface-root point into <paramref name="element"/>'s local coordinates.</summary>
    public Point MapToElement(object element, Point surfacePoint) => _router?.MapToNode(element, surfacePoint) ?? surfacePoint;

    /// <summary>The router that dispatched this sample.</summary>
    internal SkUiPointerRouter? Router => _router;
}

/// <summary>
/// A gesture recognizer taking part in the gesture arena. On each press, the element under the pointer and its
/// ancestors contribute recognizers; all of them receive the pointer's samples until one <see cref="Claim"/>s the
/// gesture (the others are rejected) or they <see cref="Resign()"/>. When a single one remains it wins; on release an
/// undecided arena is won by the innermost remaining recognizer (a tap beats an ancestor's unstarted scroll).
/// Add recognizers to <see cref="SkUiView.Gestures"/> or <see cref="Core.SkUiCoreNode.AddGestureRecognizer"/>.
/// </summary>
public abstract class SkUiGestureRecognizer
{
    private readonly List<SkUiGestureArena> _arenas = new(1);

    internal ISkUiInputNode? Node { get; set; }

    /// <summary>The element (<see cref="SkUiView"/> or Core node) whose gestures this recognizer handles.</summary>
    public object? Owner => Node;

    /// <summary>Whether the recognizer currently takes part in at least one pointer's arena.</summary>
    public bool IsTracking => _arenas.Count > 0;

    /// <summary>
    /// Continuous gestures (pan, scroll, swipe, pinch): when such a recognizer claims, native ancestors (e.g. a MAUI
    /// ScrollView hosting the surface) are kept from taking over the touch.
    /// </summary>
    protected internal virtual bool IsExclusive => false;

    /// <summary>
    /// Gestures that complete on release (taps): while such a recognizer still tracks a pointer, native ancestor tap and
    /// long-press recognizers (e.g. a MAUI <c>TapGestureRecognizer</c> on a parent of the surface) wait, and they fail
    /// when the pointer is released while it still does, so the drawn tap is not cancelled. Over drawn content without
    /// such a recognizer they recognize as usual. Any recognizer that claims blocks them too, except one that is neither
    /// exclusive nor discrete.
    /// </summary>
    protected internal virtual bool IsDiscrete => false;

    /// <summary>
    /// Whether tracking a pointer holds native ancestor tap / long-press recognizers back: discrete recognizers, and a
    /// long press that has not fired yet (it does not take the release, but blocks them once it fires and claims).
    /// </summary>
    internal virtual bool HoldsNativeTaps => IsDiscrete;

    /// <summary>
    /// Whether the recognizer leaves the arena on a release that did not move when it has not claimed (a pan, a scroller,
    /// a swipe, a long press that has not fired), so an outer tap takes that release (<see cref="SkUiDiagnostics.SimulateTapAt"/>
    /// predicts the winner from it). <c>false</c> by default: a recognizer is assumed to stay and win the sweep.
    /// </summary>
    internal virtual bool ResignsOnStillRelease => false;

    /// <summary>
    /// Whether the drags this recognizer competes with wait for it (<see cref="WaitsForFingers"/>): a pan of several fingers that
    /// has them all down and may still start. The middle of its fingers passes the touch slop after the first of them does.
    /// </summary>
    internal virtual bool HoldsDrags => false;

    /// <summary>
    /// Whether this recognizer has a use for a right click, which <see cref="SkUiPointerRouter.SecondaryClick"/> asks before it joins:
    /// a text field (its edit menu), MAUI recognizers whose <c>Buttons</c> have the secondary one. Others would take it for a tap.
    /// </summary>
    internal virtual bool TakesSecondaryClick => false;

    /// <summary>A pointer pressed on the owner (or a descendant). Return <c>false</c> to stay out of this pointer's arena.</summary>
    protected internal virtual bool OnPointerPressed(SkUiPointer pointer) => true;

    /// <summary>A tracked pointer moved.</summary>
    protected internal virtual void OnPointerMoved(SkUiPointer pointer) { }

    /// <summary>A tracked pointer was released (the arena may still decide afterwards).</summary>
    protected internal virtual void OnPointerReleased(SkUiPointer pointer) { }

    /// <summary>This recognizer won the pointer's arena (explicitly or as the last / innermost member).</summary>
    protected internal virtual void OnAccepted(long pointerId) { }

    /// <summary>This recognizer lost, resigned, or the pointer was cancelled / its element detached or disabled.</summary>
    protected internal virtual void OnRejected(long pointerId) { }

    /// <summary>Claims every pointer this recognizer tracks; competing recognizers are rejected.</summary>
    protected void Claim()
    {
        using var snapshot = new SkUiListSnapshot<SkUiGestureArena>(_arenas);
        foreach (var arena in snapshot.Span)
            arena.Resolve(this, explicitClaim: true);
    }

    /// <summary>Leaves every arena (rejected).</summary>
    protected void Resign()
    {
        using var snapshot = new SkUiListSnapshot<SkUiGestureArena>(_arenas);
        foreach (var arena in snapshot.Span)
            arena.Remove(this, rejected: true);
    }

    /// <summary>Leaves one pointer's arena (rejected).</summary>
    protected void Resign(long pointerId)
    {
        using var snapshot = new SkUiListSnapshot<SkUiGestureArena>(_arenas);
        foreach (var arena in snapshot.Span)
            if (arena.PointerId == pointerId)
                arena.Remove(this, rejected: true);
    }

    /// <summary>Whether this recognizer won <paramref name="pointerId"/>'s arena.</summary>
    protected bool HasWon(long pointerId)
    {
        foreach (var arena in _arenas)
            if (arena.PointerId == pointerId)
                return ReferenceEquals(arena.Winner, this);
        return false;
    }

    /// <summary>Stops tracking all pointers (e.g. the owner was disabled or detached).</summary>
    public void Cancel()
    {
        using var snapshot = new SkUiListSnapshot<SkUiGestureArena>(_arenas);
        foreach (var arena in snapshot.Span)
            arena.Cancel(this);
    }

    /// <summary>The owner's arranged size (DIPs).</summary>
    protected Size OwnerSize => Node is { } node ? SkUiPointerRouter.GetSize(node) : Size.Zero;

    /// <summary>Whether a point in owner coordinates lies inside the owner's arranged rectangle, grown by its hit slop.</summary>
    protected bool IsInsideOwner(Point local)
    {
        var size = OwnerSize;
        var slop = (Node as ISkUiInputNode)?.HitSlop ?? default;
        return local.X >= -slop.Left && local.Y >= -slop.Top && local.X <= size.Width + slop.Right && local.Y <= size.Height + slop.Bottom;
    }

    /// <summary>Whether a movement exceeds <see cref="SkUiGestureSettings.TouchSlop"/> along <paramref name="axis"/> (and dominates the other axis).</summary>
    protected static bool ExceedsSlop(double dx, double dy, SkUiPanAxis axis)
    {
        var slop = SkUiGestureSettings.TouchSlop;
        return axis switch
        {
            SkUiPanAxis.Horizontal => Math.Abs(dx) > slop && Math.Abs(dx) >= Math.Abs(dy),
            SkUiPanAxis.Vertical => Math.Abs(dy) > slop && Math.Abs(dy) >= Math.Abs(dx),
            _ => dx * dx + dy * dy > slop * slop
        };
    }

    /// <summary>
    /// Whether a drag about to start with this pointer waits for a pan of several fingers (<see cref="HoldsDrags"/>) on the same
    /// element or on one inside it.
    /// </summary>
    private protected bool WaitsForFingers(long pointerId)
    {
        if (ArenaOf(pointerId) is not { } arena)
            return false;
        var inner = true; // the members come innermost first
        foreach (var member in arena.Members)
        {
            if (ReferenceEquals(member, this))
                inner = false;
            else if (member.HoldsDrags && (inner || ReferenceEquals(member.Node, Node)))
                return true;
        }
        return false;
    }

    /// <summary>The arena of a pointer this recognizer competes for; <c>null</c> when it does not.</summary>
    internal SkUiGestureArena? ArenaOf(long pointerId)
    {
        foreach (var arena in _arenas)
            if (arena.PointerId == pointerId)
                return arena;
        return null;
    }

    internal void JoinArena(SkUiGestureArena arena) => _arenas.Add(arena);

    internal void LeaveArena(SkUiGestureArena arena) => _arenas.Remove(arena);
}

/// <summary>Axes a pan recognizer reacts to.</summary>
public enum SkUiPanAxis
{
    /// <summary>Any direction.</summary>
    Both,
    /// <summary>Horizontal movement only.</summary>
    Horizontal,
    /// <summary>Vertical movement only.</summary>
    Vertical
}

/// <summary>
/// Tells when every finger of a gesture had its turn to move. Platforms deliver a frame's samples one finger at a time, and
/// after the first one, fingers moving together look as if they moved apart. A round ends when all fingers reported, or
/// when one reports again (the others rest, and some platforms send nothing for them). Of more than <see cref="MaxFingers"/>
/// fingers it keeps no rounds: each sample ends one.
/// </summary>
internal struct SkUiFingerRounds
{
    private const int MaxFingers = 31;
    private uint _reported;

    public void Reset() => _reported = 0;

    /// <summary>Before a finger's sample is applied: whether the round before it ended because the finger had reported in it.</summary>
    public bool EndsBefore(int finger)
    {
        if ((_reported & (1u << finger)) == 0)
            return false;
        _reported = 0;
        return true;
    }

    /// <summary>After a finger's sample was applied: whether it was the last of the <paramref name="count"/> fingers to report.</summary>
    public bool EndsWith(int finger, int count)
    {
        if (count > MaxFingers)
            return true;
        _reported |= 1u << finger;
        if (_reported != (1u << count) - 1)
            return false;
        _reported = 0;
        return true;
    }
}

/// <summary>Estimates pointer velocity from the samples of the last 100 ms.</summary>
internal struct SkUiVelocityTracker
{
    private const int Capacity = 16;
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(100);
    private (TimeSpan Time, Point Position)[]? _samples;
    private int _count;
    private int _next;

    public void Reset(TimeSpan time, Point position)
    {
        _samples ??= new (TimeSpan, Point)[Capacity];
        _count = 0;
        _next = 0;
        Add(time, position);
    }

    public void Add(TimeSpan time, Point position)
    {
        _samples ??= new (TimeSpan, Point)[Capacity];
        _samples[_next] = (time, position);
        _next = (_next + 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
    }

    /// <summary>Pointer velocity (DIPs / s) over the window ending at the newest sample; zero when it is stale.</summary>
    public readonly Point Velocity
    {
        get
        {
            if (_samples is null || _count < 2)
                return Point.Zero;
            var newest = _samples[(_next - 1 + Capacity) % Capacity];
            var oldest = newest;
            for (var index = 2; index <= _count; index++)
            {
                var sample = _samples[(_next - index + Capacity * 2) % Capacity];
                if (newest.Time - sample.Time > Window)
                    break;
                oldest = sample;
            }
            var seconds = (newest.Time - oldest.Time).TotalSeconds;
            return seconds <= 0
                ? Point.Zero
                : new Point((newest.Position.X - oldest.Position.X) / seconds, (newest.Position.Y - oldest.Position.Y) / seconds);
        }
    }
}
