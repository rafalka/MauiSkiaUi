namespace MauiSkiaUi;

/// <summary>
/// Single and double taps. The press state (<see cref="PressedChanged"/>) shows at once when uncontested, after
/// <see cref="SkUiGestureSettings.PressDelay"/> when an ancestor (e.g. a scroll view) competes, and never when that
/// ancestor wins first, nor while a tap recognizer of an element inside its own competes: the inner one gets the tap. When double taps are handled, single taps wait <see cref="SkUiGestureSettings.DoubleTapTimeout"/>.
/// Taps count up to the most a handler wants (MAUI's <c>NumberOfTapsRequired</c> can ask for more than two): a sequence
/// ends at that count or when the next tap does not follow (same button, within the double-tap timeout and slop), and is
/// raised once with its count.
/// </summary>
public class SkUiTapGestureRecognizer : SkUiGestureRecognizer
{
    private long? _pointer;
    private Point _start;
    private Point _pressPosition;
    private bool _won;
    private bool _released;
    private SkUiPointer _release;
    private bool _pressed;
    private IDisposable? _pressTimer;
    private IDisposable? _singleTimer;
    private int _pendingCount;
    private Point _pendingLocal;
    private SkUiPointerButtons _pendingButtons;
    private SkUiKeyModifiers _pendingModifiers;
    private SkUiPointerDevice _pendingDevice;
    private TimeSpan _pendingTime;
    private Point _pendingPosition;
    // The press, and the tap that waits for a next one, is a SkUiPointerRouter.SecondaryClick.
    private bool _isSecondaryClick;
    private bool _pendingIsSecondaryClick;

    /// <summary>Raised for a single tap (after the double-tap timeout when <see cref="DoubleTapped"/> is handled).</summary>
    public event EventHandler<SkUiTappedEventArgs>? Tapped;

    /// <summary>Raised for a double tap.</summary>
    public event EventHandler<SkUiTappedEventArgs>? DoubleTapped;

    /// <summary>Raised when the press state changes.</summary>
    public event EventHandler<bool>? PressedChanged;

    /// <summary>Whether the tracked pointer currently shows as pressed.</summary>
    public bool IsPressed => _pressed;

    internal Func<bool>? CanTap { get; init; }
    /// <summary>Whether a press with these buttons can tap (MAUI's <c>Buttons</c>); <c>null</c>: every press.</summary>
    internal Func<SkUiPointerButtons, bool>? TakesPress { get; init; }
    /// <summary>Whether a tap with the secondary button has a handler of its own (<see cref="TakesSecondaryClick"/>).</summary>
    internal Func<bool>? WantsSecondaryTap { get; init; }
    /// <summary>
    /// Taps of a <see cref="SkUiPointerRouter.SecondaryClick"/>, in place of the other handlers and without showing a press: it is no
    /// click of the control.
    /// </summary>
    internal Action<SkUiTappedEventArgs>? SecondaryTapHandler { get; init; }
    internal Func<bool>? WantsDoubleTap { get; init; }
    internal Action<SkUiTappedEventArgs>? TapHandler { get; init; }
    internal Action<SkUiTappedEventArgs>? DoubleTapHandler { get; init; }
    /// <summary>The most taps a handler wants beyond a double tap (MAUI's <c>NumberOfTapsRequired</c>); 0 or 1 for none.</summary>
    internal Func<int>? MaxTaps { get; init; }
    /// <summary>Sequences of more than two taps (<see cref="SkUiTappedEventArgs.NumberOfTaps"/>).</summary>
    internal Action<SkUiTappedEventArgs>? MultiTapHandler { get; init; }
    /// <summary>Press state changes with the press point in the owner's coordinates.</summary>
    internal Action<bool, Point>? PressedHandler { get; init; }

    /// <inheritdoc />
    internal override bool TakesSecondaryClick => WantsSecondaryTap?.Invoke() == true;

    private int TapsWanted => Math.Max(DoubleTapped is not null || WantsDoubleTap?.Invoke() == true ? 2 : 1, MaxTaps?.Invoke() ?? 1);

    /// <inheritdoc />
    protected internal override bool IsDiscrete => true;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointer is not null || CanTap?.Invoke() == false || TakesPress?.Invoke(pointer.Buttons) == false)
            return false;
        _pointer = pointer.Id;
        _start = pointer.Position;
        _pressPosition = Owner is { } owner ? pointer.GetPosition(owner) : pointer.Position;
        _won = _released = false;
        _isSecondaryClick = TakesSecondaryClick && pointer.Id == SkUiPointerRouter.SecondaryPointerId;
        if (_isSecondaryClick)
            return true;
        var id = pointer.Id;
        _pressTimer = SkUiGestureSettings.Schedule(SkUiGestureSettings.PressDelay, () =>
        {
            if (_pointer == id && !HasInnerTap(id))
                SetPressed(true);
        });
        return true;
    }

    /// <summary>
    /// Whether a tap recognizer of an element inside this one's still competes for the pointer: it wins the tap (a button on a
    /// tappable card), so this one does not show the press.
    /// </summary>
    private bool HasInnerTap(long pointerId)
    {
        if (ArenaOf(pointerId) is not { } arena)
            return false;
        foreach (var member in arena.Members) // innermost first
        {
            if (ReferenceEquals(member, this))
                return false;
            if (member is SkUiTapGestureRecognizer && !ReferenceEquals(member.Node, Node))
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        var dx = pointer.Position.X - _start.X;
        var dy = pointer.Position.Y - _start.Y;
        if (dx * dx + dy * dy > SkUiGestureSettings.TouchSlop * SkUiGestureSettings.TouchSlop)
            Resign();
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _released = true;
        _release = pointer;
        if (_won)
            Complete();
    }

    /// <inheritdoc />
    protected internal override void OnAccepted(long pointerId)
    {
        if (_pointer != pointerId)
            return;
        _won = true;
        if (!_isSecondaryClick)
            SetPressed(true);
        if (_released)
            Complete();
    }

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId)
    {
        if (_pointer != pointerId)
            return;
        Reset();
    }

    private void Complete()
    {
        var release = _release;
        var local = Owner is { } owner ? release.GetPosition(owner) : release.Position;
        Reset();
        if (!IsInsideOwner(local))
            return;
        // The view's own double tap is not for a right click, which does not wait for one.
        var wanted = _isSecondaryClick && SecondaryTapHandler is not null ? MaxTaps?.Invoke() ?? 1 : TapsWanted;
        if (wanted <= 1)
        {
            RaiseTaps(local, 1, release.Buttons, release.Modifiers, release.Device, _isSecondaryClick);
            return;
        }
        var dx = release.Position.X - _pendingPosition.X;
        var dy = release.Position.Y - _pendingPosition.Y;
        var follows = _pendingCount > 0 && release.Buttons == _pendingButtons
            && release.Timestamp - _pendingTime <= SkUiGestureSettings.DoubleTapTimeout
            && dx * dx + dy * dy <= SkUiGestureSettings.DoubleTapSlop * SkUiGestureSettings.DoubleTapSlop;
        var count = follows ? _pendingCount + 1 : 1;
        // Still waiting for a next tap (without a timer source the last tap was raised already).
        var unfinished = _singleTimer is not null ? _pendingCount : 0;
        _singleTimer?.Dispose();
        _singleTimer = null;
        if (!follows && unfinished > 0)
        {
            // Another button, or too far from the last tap: that sequence ends with its own count and button.
            _pendingCount = 0;
            RaiseTaps(_pendingLocal, unfinished, _pendingButtons, _pendingModifiers, _pendingDevice, _pendingIsSecondaryClick);
        }
        if (count >= wanted)
        {
            _pendingCount = 0;
            RaiseTaps(local, count, release.Buttons, release.Modifiers, release.Device, _isSecondaryClick);
            return;
        }
        _pendingCount = count;
        _pendingLocal = local;
        _pendingButtons = release.Buttons;
        _pendingModifiers = release.Modifiers;
        _pendingDevice = release.Device;
        _pendingTime = release.Timestamp;
        _pendingPosition = release.Position;
        _pendingIsSecondaryClick = _isSecondaryClick;
        _singleTimer = SkUiGestureSettings.Schedule(SkUiGestureSettings.DoubleTapTimeout, () =>
        {
            if (_pendingCount is var pending and > 0)
            {
                _pendingCount = 0;
                RaiseTaps(_pendingLocal, pending, _pendingButtons, _pendingModifiers, _pendingDevice, _pendingIsSecondaryClick);
            }
        });
        // No timer source: the sequence cannot wait for a next tap; it is raised now and keeps counting.
        if (_singleTimer is null)
            RaiseTaps(local, count, release.Buttons, release.Modifiers, release.Device, _isSecondaryClick);
    }

    private void RaiseTaps(Point local, int count, SkUiPointerButtons buttons, SkUiKeyModifiers modifiers, SkUiPointerDevice device,
        bool isSecondaryClick)
    {
        var args = new SkUiTappedEventArgs(local, count) { Buttons = buttons, Modifiers = modifiers, Device = device };
        if (isSecondaryClick && SecondaryTapHandler is { } secondary)
        {
            secondary(args);
            return;
        }
        switch (count)
        {
            case 1:
                Tapped?.Invoke(Owner, args);
                TapHandler?.Invoke(args);
                break;
            case 2:
                DoubleTapped?.Invoke(Owner, args);
                DoubleTapHandler?.Invoke(args);
                break;
            default:
                MultiTapHandler?.Invoke(args);
                break;
        }
    }

    private void Reset()
    {
        _pressTimer?.Dispose();
        _pressTimer = null;
        _pointer = null;
        _won = _released = false;
        SetPressed(false);
    }

    private void SetPressed(bool value)
    {
        if (_pressed == value)
            return;
        _pressed = value;
        PressedHandler?.Invoke(value, _pressPosition);
        PressedChanged?.Invoke(Owner, value);
    }
}

/// <summary>Long press: the pointer stays within the touch slop (or, for a bridged MAUI <c>LongPressGestureRecognizer</c>, its <c>AllowableMovement</c>) for <see cref="Duration"/>; then it claims the gesture.</summary>
public class SkUiLongPressGestureRecognizer : SkUiGestureRecognizer
{
    /// <inheritdoc />
    internal override bool ResignsOnStillRelease => true;

    private long? _pointer;
    private Point _start;
    private SkUiPointer _last;
    private bool _fired;
    private IDisposable? _timer;

    /// <summary>Raised when the hold duration elapses.</summary>
    public event EventHandler<SkUiLongPressedEventArgs>? LongPressed;

    /// <summary>Hold duration; <see cref="SkUiGestureSettings.LongPressDuration"/> when unset.</summary>
    public TimeSpan? Duration { get; set; }

    internal Action<SkUiLongPressedEventArgs>? Handler { get; init; }

    /// <summary>How far (DIPs) the pointer may move before the hold elapses; <see cref="SkUiGestureSettings.TouchSlop"/> when unset (MAUI's <c>AllowableMovement</c>).</summary>
    internal double? AllowableMovement { get; set; }

    /// <summary>
    /// The press after the hold elapsed, for MAUI's <c>LongPressing</c>: Started when it elapses, Running as the pointer moves,
    /// Completed on release and Canceled when the pointer is lost; the pointer is the latest one.
    /// </summary>
    internal Action<GestureStatus, SkUiPointer>? StatusHandler { get; init; }

    internal override bool HoldsNativeTaps => true;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointer is not null)
            return false;
        var id = pointer.Id;
        _timer = SkUiGestureSettings.Schedule(Duration ?? SkUiGestureSettings.LongPressDuration, () => Fire(id));
        if (_timer is null)
            return false; // no timer source
        _pointer = id;
        _start = pointer.Position;
        _last = pointer;
        _fired = false;
        return true;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _last = pointer;
        if (_fired)
        {
            StatusHandler?.Invoke(GestureStatus.Running, pointer);
            return;
        }
        var dx = pointer.Position.X - _start.X;
        var dy = pointer.Position.Y - _start.Y;
        var allowed = AllowableMovement ?? SkUiGestureSettings.TouchSlop;
        if (dx * dx + dy * dy > allowed * allowed)
            Resign();
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        var fired = _fired;
        if (!fired)
            Resign();
        Reset();
        if (fired)
            StatusHandler?.Invoke(GestureStatus.Completed, pointer);
    }

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId)
    {
        if (_pointer != pointerId)
            return;
        var fired = _fired;
        Reset();
        if (fired)
            StatusHandler?.Invoke(GestureStatus.Canceled, _last);
    }

    private void Fire(long pointerId)
    {
        if (_pointer != pointerId || _fired)
            return;
        Claim();
        if (_pointer != pointerId)
            return; // lost the arena
        _fired = true;
        // Before app handlers run, which may cancel the press (Canceled then follows Started).
        StatusHandler?.Invoke(GestureStatus.Started, _last);
        var args = new SkUiLongPressedEventArgs(Owner is { } owner ? _last.GetPosition(owner) : _last.Position);
        LongPressed?.Invoke(Owner, args);
        Handler?.Invoke(args);
    }

    private void Reset()
    {
        _timer?.Dispose();
        _timer = null;
        _pointer = null;
        _fired = false;
    }
}

/// <summary>
/// Pan (drag) along <see cref="Axis"/> with <see cref="TouchPoints"/> fingers; claims once the movement passes the touch slop in
/// that axis.
/// </summary>
/// <remarks>
/// With several fingers it starts while exactly that many are down on the owner, and its totals and velocity are those of their
/// middle. It completes when one of them lifts; another finger pressed while it runs is ignored. Until it starts, the drags of
/// the same element and of those around it (a one-finger pan, a scroller) wait while its fingers are down.
/// </remarks>
public class SkUiPanGestureRecognizer : SkUiGestureRecognizer
{
    /// <inheritdoc />
    internal override bool ResignsOnStillRelease => true;

    private long? _pointer;
    private Point _start;
    private bool _active;
    private SkUiVelocityTracker _velocity;

    /// <summary><see cref="TouchPoints"/> as the current fingers were pressed.</summary>
    private int _fingers = 1;
    /// <summary>The fingers down on the owner; only a pan of several fingers has the list (and no <see cref="_pointer"/>).</summary>
    private List<(long Id, Point Position, Point Start)>? _pointers;
    private SkUiFingerRounds _rounds;
    private TimeSpan _time;

    /// <summary>Raised with Started, Running, Completed or Canceled.</summary>
    public event EventHandler<SkUiPanUpdatedEventArgs>? PanUpdated;

    /// <summary>Axes the pan reacts to (default both); throws on an undefined value.</summary>
    public SkUiPanAxis Axis
    {
        get;
        set
        {
            SkUiValidate.ThrowIfNotDefined(value, nameof(value));
            field = value;
        }
    }

    /// <summary>
    /// The number of fingers that pan (default 1); throws below 1. A change applies to the next gesture (once the fingers
    /// tracked now are up).
    /// </summary>
    public int TouchPoints
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = 1;

    internal Action<SkUiPanUpdatedEventArgs>? Handler { get; init; }

    /// <summary>Whether a drag not started yet waits: a pinch on the same element with two fingers down, which one finger moving first must not lose to.</summary>
    internal Func<bool>? WaitsForPinch { get; init; }

    /// <inheritdoc />
    protected internal override bool IsExclusive => true;

    /// <inheritdoc />
    /// <remarks>Also with more fingers down than it takes: it starts once they lift, if no other drag has claimed the fingers.</remarks>
    internal override bool HoldsDrags
    {
        get
        {
            if (_active || !HasEnoughFingers)
                return false;
            var (dx, dy) = MiddleMoved();
            // Not once the fingers drag along the other axis: that is for a scroller around.
            return ExceedsSlop(dx, dy, Axis) || !ExceedsSlop(dx, dy, SkUiPanAxis.Both);
        }
    }

    /// <summary>Whether it pans with several fingers and exactly that many are down.</summary>
    private bool HasItsFingers => HasEnoughFingers && _pointers!.Count == _fingers;

    /// <summary>Whether it pans with several fingers and at least that many are down.</summary>
    private bool HasEnoughFingers => _pointers is { } pointers && _fingers > 1 && pointers.Count >= _fingers;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointer is not null)
            return false;
        if (_pointers is not { Count: > 0 })
            _fingers = TouchPoints;
        if (_fingers > 1)
            return AddFinger(pointer);
        _pointer = pointer.Id;
        _start = pointer.Position;
        _active = false;
        _velocity.Reset(pointer.Timestamp, pointer.Position);
        return true;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_fingers > 1)
        {
            MoveFinger(pointer);
            return;
        }
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        var dx = pointer.Position.X - _start.X;
        var dy = pointer.Position.Y - _start.Y;
        if (!_active)
        {
            if (!ExceedsSlop(dx, dy, Axis) || WaitsForPinch?.Invoke() == true)
                return;
            if (WaitsForFingers(pointer.Id))
            {
                // What moves while it waits does not count.
                _start = pointer.Position;
                _velocity.Reset(pointer.Timestamp, pointer.Position);
                return;
            }
            Claim();
            if (_pointer != pointer.Id)
                return;
            _active = true;
            Raise(new(GestureStatus.Started, Mask(dx, true), Mask(dy, false)));
        }
        Raise(new(GestureStatus.Running, Mask(dx, true), Mask(dy, false)));
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_fingers > 1)
        {
            ReleaseFinger(pointer);
            return;
        }
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        if (_active)
        {
            var velocity = _velocity.Velocity;
            Raise(new(GestureStatus.Completed, Mask(pointer.Position.X - _start.X, true), Mask(pointer.Position.Y - _start.Y, false),
                Mask(velocity.X, true), Mask(velocity.Y, false)));
            _active = false;
        }
        else
        {
            Resign();
        }
        _pointer = null;
    }

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId)
    {
        if (_fingers > 1)
        {
            RejectFinger(pointerId);
            return;
        }
        if (_pointer != pointerId)
            return;
        if (_active)
            Raise(new(GestureStatus.Canceled, 0, 0));
        _active = false;
        _pointer = null;
    }

    private bool AddFinger(SkUiPointer pointer)
    {
        if (_active)
            return false;
        _time = pointer.Timestamp;
        // One more than the pan takes is tracked too: it does not start until that one lifts.
        (_pointers ??= []).Add((pointer.Id, pointer.Position, pointer.Position));
        FingersChanged();
        return true;
    }

    /// <summary>A finger came or went before the pan started: it starts from the middle of the fingers down now.</summary>
    private void FingersChanged()
    {
        _rounds.Reset();
        if (!HasEnoughFingers)
            return;
        for (var index = 0; index < _pointers!.Count; index++)
            _pointers[index] = _pointers[index] with { Start = _pointers[index].Position };
        _start = Middle();
        _velocity.Reset(_time, _start);
    }

    private void MoveFinger(SkUiPointer pointer)
    {
        var index = IndexOf(pointer.Id);
        if (index < 0)
            return;
        var starts = !_active && HasItsFingers && _rounds.EndsBefore(index) && Pans(pointer.Id);
        _time = pointer.Timestamp;
        _pointers![index] = _pointers[index] with { Position = pointer.Position };
        if (!HasItsFingers)
            return;
        _velocity.Add(_time, Middle());
        if (!_active)
        {
            if (!starts && !(_rounds.EndsWith(index, _fingers) && Pans(pointer.Id)))
                return;
            Claim();
            if (!HasItsFingers)
                return;
            _active = true;
            RaiseMiddle(GestureStatus.Started);
            if (!_active)
                return; // its handler cancelled the pan
        }
        RaiseMiddle(GestureStatus.Running);
    }

    private void ReleaseFinger(SkUiPointer pointer)
    {
        var index = IndexOf(pointer.Id);
        if (index < 0)
            return;
        _time = pointer.Timestamp;
        _pointers![index] = _pointers[index] with { Position = pointer.Position };
        if (_active)
        {
            var (dx, dy) = MiddleMoved();
            _velocity.Add(_time, Middle());
            var velocity = _velocity.Velocity;
            _active = false;
            // The fingers still down stay tracked: putting the lifted one back pans again.
            _pointers.RemoveAt(index);
            Raise(new(GestureStatus.Completed, Mask(dx, true), Mask(dy, false), Mask(velocity.X, true), Mask(velocity.Y, false)));
            return;
        }
        _pointers.RemoveAt(index);
        FingersChanged();
        Resign(pointer.Id); // never panned: let the arena pick another recognizer (e.g. a tap)
    }

    private void RejectFinger(long pointerId)
    {
        var index = IndexOf(pointerId);
        if (index < 0)
            return;
        _pointers!.RemoveAt(index);
        if (_active)
        {
            _active = false;
            Raise(new(GestureStatus.Canceled, 0, 0));
        }
        else
        {
            FingersChanged();
        }
    }

    private int IndexOf(long pointerId)
    {
        if (_pointers is { } pointers)
            for (var index = 0; index < pointers.Count; index++)
                if (pointers[index].Id == pointerId)
                    return index;
        return -1;
    }

    private Point Middle()
    {
        var (x, y) = (0d, 0d);
        foreach (var (_, position, _) in _pointers!)
        {
            x += position.X;
            y += position.Y;
        }
        return new Point(x / _pointers.Count, y / _pointers.Count);
    }

    private (double X, double Y) MiddleMoved()
    {
        var middle = Middle();
        return (middle.X - _start.X, middle.Y - _start.Y);
    }

    /// <summary>
    /// Whether the fingers pan: their middle is past the slop, and of two fingers with a pinch on the same element (which may be
    /// past its own threshold after the same round), the line between them did not change by more than the middle moved. A pan of
    /// more fingers does not compare: the pinch sees only two of them.
    /// </summary>
    private bool Pans(long pointerId)
    {
        var (dx, dy) = MiddleMoved();
        return ExceedsSlop(dx, dy, Axis) && !(_fingers == 2 && CompetesWithPinch(pointerId) && LineChange() > Math.Sqrt(dx * dx + dy * dy));
    }

    private bool CompetesWithPinch(long pointerId)
    {
        if (ArenaOf(pointerId) is { } arena)
            foreach (var member in arena.Members)
                if (member is SkUiPinchGestureRecognizer { HasTwoPointers: true } && ReferenceEquals(member.Node, Node))
                    return true;
        return false;
    }

    /// <summary>How much the line between two fingers changed, in length or direction (<see cref="SkUiPinchGestureRecognizer"/> takes the same measure).</summary>
    private double LineChange()
    {
        var (first, second) = (_pointers![0], _pointers[1]);
        var x = second.Position.X - second.Start.X - (first.Position.X - first.Start.X);
        var y = second.Position.Y - second.Start.Y - (first.Position.Y - first.Start.Y);
        return Math.Sqrt(x * x + y * y);
    }

    private void RaiseMiddle(GestureStatus status)
    {
        var (dx, dy) = MiddleMoved();
        Raise(new(status, Mask(dx, true), Mask(dy, false)));
    }

    private double Mask(double value, bool horizontal) =>
        Axis == SkUiPanAxis.Both || (Axis == SkUiPanAxis.Horizontal) == horizontal ? value : 0;

    private void Raise(SkUiPanUpdatedEventArgs args)
    {
        PanUpdated?.Invoke(Owner, args);
        Handler?.Invoke(args);
    }
}

/// <summary>Swipe in one of <see cref="Direction"/>: claims when the movement passes the slop in an allowed direction.</summary>
public class SkUiSwipeGestureRecognizer : SkUiGestureRecognizer
{
    /// <inheritdoc />
    internal override bool ResignsOnStillRelease => true;

    private long? _pointer;
    private Point _start;
    private SwipeDirection? _direction;
    private SkUiVelocityTracker _velocity;

    /// <summary>Raised for a completed swipe.</summary>
    public event EventHandler<SkUiSwipedEventArgs>? Swiped;

    /// <summary>Allowed directions (default all); throws unless a combination of Left, Right, Up and Down.</summary>
    public SwipeDirection Direction
    {
        get;
        set
        {
            SkUiValidate.ThrowIfNotSwipeDirections(value, nameof(value));
            field = value;
        }
    } = SwipeDirection.Left | SwipeDirection.Right | SwipeDirection.Up | SwipeDirection.Down;

    /// <summary>Minimum distance (DIPs); <see cref="SkUiGestureSettings.SwipeThreshold"/> when unset.</summary>
    public double? Threshold { get; set; }

    internal Action<SkUiSwipedEventArgs>? Handler { get; init; }
    internal Func<SwipeDirection>? DirectionProvider { get; init; }

    /// <inheritdoc />
    protected internal override bool IsExclusive => true;

    private SwipeDirection Allowed => DirectionProvider?.Invoke() ?? Direction;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointer is not null || Allowed == 0)
            return false;
        _pointer = pointer.Id;
        _start = pointer.Position;
        _direction = null;
        _velocity.Reset(pointer.Timestamp, pointer.Position);
        return true;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        if (_direction is not null)
            return;
        var dx = pointer.Position.X - _start.X;
        var dy = pointer.Position.Y - _start.Y;
        if (!ExceedsSlop(dx, dy, SkUiPanAxis.Both))
            return;
        if (WaitsForFingers(pointer.Id))
        {
            // What moves while it waits does not count.
            _start = pointer.Position;
            _velocity.Reset(pointer.Timestamp, pointer.Position);
            return;
        }
        var direction = Math.Abs(dx) >= Math.Abs(dy)
            ? dx > 0 ? SwipeDirection.Right : SwipeDirection.Left
            : dy > 0 ? SwipeDirection.Down : SwipeDirection.Up;
        if ((Allowed & direction) == 0)
        {
            Resign();
            return;
        }
        Claim();
        if (_pointer == pointer.Id)
            _direction = direction;
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        if (_direction is { } direction)
        {
            var dx = pointer.Position.X - _start.X;
            var dy = pointer.Position.Y - _start.Y;
            var velocity = _velocity.Velocity;
            var (distance, speed) = direction switch
            {
                SwipeDirection.Right => (dx, velocity.X),
                SwipeDirection.Left => (-dx, -velocity.X),
                SwipeDirection.Down => (dy, velocity.Y),
                _ => (-dy, -velocity.Y)
            };
            if (distance >= (Threshold ?? SkUiGestureSettings.SwipeThreshold)
                || (speed >= SkUiGestureSettings.SwipeVelocity && distance > SkUiGestureSettings.TouchSlop))
            {
                var owner = Owner;
                var args = new SkUiSwipedEventArgs(direction,
                    owner is null ? _start : pointer.MapToElement(owner, _start),
                    owner is null ? pointer.Position : pointer.GetPosition(owner));
                Swiped?.Invoke(owner, args);
                Handler?.Invoke(args);
            }
        }
        else
        {
            Resign();
        }
        _pointer = null;
        _direction = null;
    }

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId)
    {
        if (_pointer == pointerId)
        {
            _pointer = null;
            _direction = null;
        }
    }
}

/// <summary>Two-pointer pinch / rotate on the owner.</summary>
public class SkUiPinchGestureRecognizer : SkUiGestureRecognizer
{
    /// <inheritdoc />
    internal override bool ResignsOnStillRelease => true;

    private readonly List<(long Id, Point Position)> _pointers = new(2);
    private bool _active;
    private double _startDistance, _startAngle, _lastDistance, _lastAngle;
    private Point _startMiddle, _startLine;
    private SkUiFingerRounds _rounds;

    /// <summary>Raised with Started, Running, Completed or Canceled.</summary>
    public event EventHandler<SkUiPinchUpdatedEventArgs>? PinchUpdated;

    internal Action<SkUiPinchUpdatedEventArgs>? Handler { get; init; }

    /// <summary>Whether two fingers are down on the owner, pinching or about to.</summary>
    internal bool HasTwoPointers => _pointers.Count == 2;

    /// <summary>Whether two fingers dragging together start the pinch too: the element's own pan waits for them, so nothing else would take the drag.</summary>
    internal Func<bool>? ClaimsDrags { get; init; }

    /// <inheritdoc />
    protected internal override bool IsExclusive => true;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointers.Count >= 2)
            return false;
        _pointers.Add((pointer.Id, pointer.Position));
        if (_pointers.Count == 2)
        {
            _startDistance = _lastDistance = Distance();
            _startAngle = _lastAngle = Angle();
            _startMiddle = Middle();
            _startLine = Line();
            _rounds.Reset();
        }
        return true;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        var index = _pointers.FindIndex(entry => entry.Id == pointer.Id);
        if (index < 0)
            return;
        // Against a pan of both fingers, only whole rounds tell whether they move together (the pan's) or apart.
        var rounds = !_active && _pointers.Count == 2 && WaitsForFingers(pointer.Id);
        var starts = rounds && _rounds.EndsBefore(index) && PinchesNotPans();
        _pointers[index] = (pointer.Id, pointer.Position);
        if (_pointers.Count < 2)
            return;
        var distance = Distance();
        var angle = Angle();
        if (!_active)
        {
            if (!starts && !(rounds ? _rounds.EndsWith(index, 2) && PinchesNotPans() : IsPinching() || IsDragging()))
                return;
            Claim();
            if (_pointers.Count < 2)
                return;
            _active = true;
            _lastDistance = _startDistance;
            _lastAngle = _startAngle;
            Raise(GestureStatus.Started, 1, 0, pointer);
        }
        Raise(GestureStatus.Running, _lastDistance > 0 ? distance / _lastDistance : 1, NormalizeAngle(angle - _lastAngle), pointer);
        _lastDistance = distance;
        _lastAngle = angle;
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer) => Drop(pointer.Id, completed: true, pointer);

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId) => Drop(pointerId, completed: false, null);

    private void Drop(long pointerId, bool completed, SkUiPointer? pointer)
    {
        var index = _pointers.FindIndex(entry => entry.Id == pointerId);
        if (index < 0)
            return;
        if (_active)
        {
            _active = false;
            Raise(completed ? GestureStatus.Completed : GestureStatus.Canceled, 1, 0, pointer);
            _pointers.RemoveAt(index);
            return;
        }
        _pointers.RemoveAt(index);
        if (completed)
            Resign(pointerId); // never pinched: let the arena pick another recognizer (e.g. a tap)
    }

    private void Raise(GestureStatus status, double scale, double rotation, SkUiPointer? pointer)
    {
        var origin = Point.Zero;
        if (_pointers.Count == 2)
        {
            var mid = Middle();
            origin = pointer is { } sample && Owner is { } owner ? sample.MapToElement(owner, mid) : mid;
        }
        var args = new SkUiPinchUpdatedEventArgs(status, scale, _startDistance > 0 ? _lastDistance * scale / _startDistance : 1,
            rotation, NormalizeAngle(_lastAngle + rotation - _startAngle), origin);
        PinchUpdated?.Invoke(Owner, args);
        Handler?.Invoke(args);
    }

    /// <summary>A trackpad pinch, which the platform recognized (<see cref="SkUiPointerRouter.Pinch"/>); <paramref name="origin"/> is the pointer in the owner's coordinates.</summary>
    internal void RaiseTrackpad(GestureStatus status, double scale, double totalScale, Point origin)
    {
        var args = new SkUiPinchUpdatedEventArgs(status, scale, totalScale, 0, 0, origin);
        PinchUpdated?.Invoke(Owner, args);
        Handler?.Invoke(args);
    }

    private Point Middle() => new((_pointers[0].Position.X + _pointers[1].Position.X) / 2, (_pointers[0].Position.Y + _pointers[1].Position.Y) / 2);

    /// <summary>Against a pan of both fingers: past the pinch's threshold, and not past the pan's with the fingers moving more together than apart.</summary>
    private bool PinchesNotPans()
    {
        if (!IsPinching())
            return false;
        var (middle, line) = (Middle(), Line());
        var together = Length(middle.X - _startMiddle.X, middle.Y - _startMiddle.Y);
        return together <= SkUiGestureSettings.TouchSlop || Length(line.X - _startLine.X, line.Y - _startLine.Y) > together;
    }

    /// <summary>The line from the first finger to the second.</summary>
    private Point Line() => new(_pointers[1].Position.X - _pointers[0].Position.X, _pointers[1].Position.Y - _pointers[0].Position.Y);

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    private bool IsPinching() =>
        Math.Abs(Distance() - _startDistance) > SkUiGestureSettings.TouchSlop || Math.Abs(NormalizeAngle(Angle() - _startAngle)) >= 5;

    private bool IsDragging()
    {
        if (ClaimsDrags?.Invoke() != true)
            return false;
        var middle = Middle();
        var (dx, dy) = (middle.X - _startMiddle.X, middle.Y - _startMiddle.Y);
        return dx * dx + dy * dy > SkUiGestureSettings.TouchSlop * SkUiGestureSettings.TouchSlop;
    }

    private double Distance()
    {
        var dx = _pointers[1].Position.X - _pointers[0].Position.X;
        var dy = _pointers[1].Position.Y - _pointers[0].Position.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private double Angle() => Math.Atan2(_pointers[1].Position.Y - _pointers[0].Position.Y, _pointers[1].Position.X - _pointers[0].Position.X) * 180 / Math.PI;

    private static double NormalizeAngle(double degrees)
    {
        while (degrees > 180) degrees -= 360;
        while (degrees < -180) degrees += 360;
        return degrees;
    }
}

/// <summary>
/// Raw pointer samples for custom interaction (replaces overriding <c>Touch</c>): by default it claims every press
/// on its owner, so it receives the whole gesture.
/// </summary>
public class SkUiPointerGestureRecognizer : SkUiGestureRecognizer
{
    private readonly HashSet<long> _pointers = [];

    /// <summary>Pressed, Moved, Released and Cancelled samples in owner coordinates.</summary>
    public event EventHandler<SkUiPointerEventArgs>? Pointer;

    /// <summary>Claim on press (default); when <c>false</c> it competes like other recognizers and only observes.</summary>
    public bool ClaimOnPress { get; set; } = true;

    /// <summary>Whether owning a gesture keeps native ancestors from taking the touch (default true).</summary>
    public bool BlocksNativeGestures { get; set; } = true;

    /// <inheritdoc />
    protected internal override bool IsExclusive => BlocksNativeGestures;

    /// <inheritdoc />
    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        _pointers.Add(pointer.Id);
        Raise(pointer, SkUiTouchAction.Pressed);
        if (ClaimOnPress)
            Claim();
        return true;
    }

    /// <inheritdoc />
    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_pointers.Contains(pointer.Id))
            Raise(pointer, SkUiTouchAction.Moved);
    }

    /// <inheritdoc />
    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_pointers.Remove(pointer.Id))
            Raise(pointer, SkUiTouchAction.Released);
    }

    /// <inheritdoc />
    protected internal override void OnRejected(long pointerId)
    {
        if (_pointers.Remove(pointerId))
            Pointer?.Invoke(Owner, new SkUiPointerEventArgs(pointerId, SkUiTouchAction.Cancelled, Point.Zero));
    }

    private void Raise(SkUiPointer pointer, SkUiTouchAction action) =>
        Pointer?.Invoke(Owner, new SkUiPointerEventArgs(pointer.Id, action, Owner is { } owner ? pointer.GetPosition(owner) : pointer.Position));
}
