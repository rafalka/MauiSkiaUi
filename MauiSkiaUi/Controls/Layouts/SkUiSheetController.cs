using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// What a sheet on either layer (<see cref="SkUiSheet"/>, <see cref="Core.SkUiCoreSheet"/>) gives its <see cref="SkUiSheetController"/>:
/// its properties, its parts (a track whose offset is the sheet's position, a panel, a scrim) and where it shows.
/// </summary>
internal interface ISkUiSheetOwner
{
    /// <summary>The sheet's own node: its surface, its look, the modal pane.</summary>
    ISkUiRenderable Node { get; }

    /// <summary>The scroller whose offset is how much of the sheet shows.</summary>
    SkUiScrollController TrackController { get; }

    /// <summary>The panel (a dialog fades it in and out).</summary>
    ISkUiAnimationTarget PanelPart { get; }

    /// <summary>The scrim (a dialog fades it with the panel).</summary>
    ISkUiAnimationTarget ScrimPart { get; }

    /// <summary>The title's node (screen readers move to it when a modal sheet opens), or <c>null</c>.</summary>
    ISkUiAccessibleNode? TitleNode { get; }

    bool IsOpen { get; }

    /// <summary>Writes <c>IsOpen</c> as the control's own value (a one-way binding keeps its source).</summary>
    void WriteIsOpen(bool value);

    int SelectedDetentIndex { get; }

    /// <summary>Writes <c>SelectedDetentIndex</c> as the control's own value.</summary>
    void WriteSelectedDetentIndex(int value);

    bool IsModal { get; }

    SkUiSheetEdge Edge { get; }

    SkUiSheetPresentation Presentation { get; }

    bool HasGrabber { get; }

    bool IsRightToLeft { get; }

    /// <summary>The detents the app set, or <c>null</c> when it set none (a side sheet is then full).</summary>
    IReadOnlyList<SkUiSheetDetent>? SetDetents { get; }

    /// <summary>The detents in effect when the app set none on a bottom sheet (the default list).</summary>
    IReadOnlyList<SkUiSheetDetent> DefaultDetents { get; }

    /// <summary>Whether the sheet or something around it is hidden: it shows nothing and traps nothing.</summary>
    bool IsHidden { get; }

    /// <summary>The overlay layer the sheet shows on now, or <c>null</c>.</summary>
    SkUiSurfaceOverlay? Overlay { get; }

    /// <summary>Shows or hides the scrim.</summary>
    void SetScrimVisible(bool value);

    /// <summary>Shows or hides the track (and the panel in it).</summary>
    void SetTrackVisible(bool value);

    /// <summary>The panel's length along its axis that holds its column with <paramref name="padding"/>, at <paramref name="cross"/> DIPs across.</summary>
    double FitPanel(double cross, Thickness padding, bool horizontal);

    /// <summary>The panel goes to <paramref name="frame"/> (in the strip), with <paramref name="padding"/> around its column.</summary>
    void LayoutPanel(Rect frame, Thickness padding, double grabberBand);

    /// <summary>The track scrolls along <paramref name="orientation"/> over a strip of <paramref name="extent"/>.</summary>
    void SetTrackGeometry(ScrollOrientation orientation, Size extent);

    /// <summary>Arranges the scrim and the track over all of the sheet's <paramref name="size"/>.</summary>
    void ArrangeParts(Size size);

    /// <summary>The panel's corners or shadow changed.</summary>
    void InvalidatePanelShape();

    /// <summary>The scrim's link to the track's offset is built again.</summary>
    void ForgetScrimLinks();

    /// <summary>The sheet is measured and arranged again.</summary>
    void InvalidateLayout();

    /// <summary>The sheet started opening: <paramref name="wasClosed"/> when it was closed, not caught while closing.</summary>
    void OnOpening(bool wasClosed);

    /// <summary>The sheet closed: it is drawn nowhere above its place any more.</summary>
    void OnClosed();

    void RaiseOpened();

    void RaiseClosed(SkUiSheetClosedEventArgs args);
}

/// <summary>A view shown on the overlay layer that is a sheet, or holds one: its controller (open order, the topmost to close).</summary>
internal interface ISkUiSheetPane
{
    SkUiSheetController SheetController { get; }
}

/// <summary>What the platform's Back reaches (<see cref="SkUiSheetBackHandler"/>).</summary>
internal interface ISkUiBackTarget
{
    /// <summary>Back was pressed: returns whether it was taken.</summary>
    bool OnBackPressed();
}

/// <summary>
/// The behaviour of a sheet on either layer: opening and closing (states, the motions to a detent, a dialog's fade, results),
/// detents, its geometry over <see cref="SkUiSheetEngine"/>, what it covers on the overlay layer, and its modal pane (focus, Back,
/// Escape). The sheet controls hold their properties and parts and forward to it.
/// </summary>
internal sealed class SkUiSheetController : ISkUiBackTarget
{
    private enum SheetState
    {
        Closed,
        Opening,
        Open,
        Closing
    }

    /// <summary>The room a side sheet leaves showing of the page, in DIPs (Material's navigation drawer).</summary>
    private const double SidePageMargin = 56;

    /// <summary>How far below its place a dialog starts fading in, in DIPs.</summary>
    internal const double DialogSlide = 24;

    /// <summary>An opacity this close to 0 counts as transparent.</summary>
    private const double OpacityTolerance = 0.001;

    private static readonly SkUiSheetDetent[] FullDetent = [SkUiSheetDetent.Fraction(1)];

    /// <summary>Sheets opened on this thread so far, on both layers: the next one's <see cref="OpenedAt"/>.</summary>
    [ThreadStatic] private static long _openCount;

    /// <summary>The <see cref="OpenedAt"/> of the sheet opened last on this thread (0: none yet).</summary>
    internal static long LastOpenedAt => _openCount;

    private readonly ISkUiSheetOwner _owner;
    private readonly SkUiSheetEngine _engine = new();
    private SheetState _state;
    private bool _openPending;
    private bool _requesting;
    private bool _moving; // a programmatic motion of the sheet's own runs (tween to a detent, a dialog's fade)
    private bool _laidOut;
    private bool _isDialog;
    private SkUiSheetEdgePhysical _physical;
    private Size _size;
    private Thickness _insets; // the window's insets the panel is laid out for
    private Rect _panelFrame; // where the panel is laid out in the track's content (off its edge for a sheet: the track scrolls it in)
    private double _coveredExtent; // how far from its edge the sheet last said it covers (AddOverlayCoverage)
    private bool _wheeling; // the track was scrolled by the wheel or trackpad since it last rested (it covers as far as it shows)
    private object? _result;
    private bool _hasResult;
    private TaskCompletionSource? _opened;
    private TaskCompletionSource? _closed;
    private SkUiView? _modalRoot;
    private WeakReference<ISkUiAccessibleNode>? _focusBefore;

    /// <summary>
    /// Where the screen reader goes back to, the first of these elements that is there: the one it was on as the sheet last became the
    /// modal pane, then those of the times before (hidden with its page and shown again), then those of the sheets under this one that
    /// closed before it. Ids: an element may be a part of a node, and none is kept alive.
    /// </summary>
    private List<int>? _readerBefore;

    private bool _titleWasRead;

    /// <summary>
    /// The state the user's drag or fling released the sheet from towards closed (<see cref="OnTrackSnapStarted"/>), else <c>null</c>: it is
    /// closing, but only by the track's motion, which can end otherwise. Nothing has closed it (<c>IsOpen</c> is still true), so a close
    /// takes over; put back, it goes on from that state.
    /// </summary>
    private SheetState? _flungFrom;

    private int _writingDetent;
    private IDisposable? _backHandler;
    private int _dialogVersion;

    /// <summary>Where the sheet's own running motion takes it (<see cref="_moving"/>), in DIPs shown.</summary>
    private double _motionTarget;

    public SkUiSheetController(ISkUiSheetOwner owner) => _owner = owner;

    /// <summary>
    /// When the sheet last opened (a count, higher is later): where it goes back among the overlay layer's sheets and the modal panes when
    /// it is shown again after being hidden, under the sheets opened after it.
    /// </summary>
    public long OpenedAt { get; private set; }

    /// <summary>The resolved detents and geometry.</summary>
    public SkUiSheetEngine Engine => _engine;

    /// <summary>Whether the sheet shows as a dialog now.</summary>
    public bool IsDialog => _isDialog;

    /// <summary>The physical edge it comes from now.</summary>
    public SkUiSheetEdgePhysical Physical => _physical;

    /// <summary>Whether the sheet is closed (its parts hidden).</summary>
    public bool IsClosed => _state == SheetState.Closed;

    /// <summary>Whether the sheet is on its way out (caught by a drag, it may open again).</summary>
    public bool IsClosing => _state == SheetState.Closing;

    /// <summary>Whether the sheet is opening or open (not closing or closed).</summary>
    public bool IsOpenOrOpening => _state is SheetState.Opening or SheetState.Open;

    /// <summary>Whether only the user's drag or fling is taking the sheet away: nothing has closed it yet (<see cref="IsClosing"/> too).</summary>
    public bool IsFlungAway => _flungFrom is not null;

    /// <summary>
    /// Runs once as the sheet has closed, before the focus goes back to what had it: what opened the sheet settles what the user did in it
    /// first, so a focus handler sees that (<c>Closed</c> is raised after).
    /// </summary>
    public Action? Leaving { get; set; }

    /// <summary>
    /// The sheet begins to close, and again when it has closed (a wheel can take it away with no beginning): what a control in it shows
    /// over the surface goes with it (an autocomplete's list). Handlers can run app code, which can open the sheet again.
    /// </summary>
    public event Action? Leaves;

    /// <summary>
    /// The user moved the focus to what opened the sheet, which let go of it and does not take it back (an autocomplete's field): a sheet
    /// closing under this one does not leave it the focus to give back.
    /// </summary>
    public bool ReturnsNoFocus { get; set; }

    /// <summary>Whether there is something to close: the sheet is opening or open, or only flung away.</summary>
    public bool CanDismiss => IsOpenOrOpening || IsFlungAway;

    /// <summary>Whether the sheet is the modal pane of a surface now.</summary>
    public bool IsModalPane => _modalRoot is not null;

    /// <summary>The node that had keyboard focus before the sheet took it and gets it back as the sheet leaves (<see cref="LeaveModal"/>), if it is still there.</summary>
    public ISkUiAccessibleNode? FocusBefore => _focusBefore is { } before && before.TryGetTarget(out var node) ? node : null;

    /// <summary>Whether the sheet is opening and has a title, where the screen reader goes as it is open (<see cref="MoveFocusIn"/>).</summary>
    public bool IsOpeningToTitle => _state == SheetState.Opening && _owner.TitleNode is not null;

    /// <summary>Whether the track scrolls sideways (a side sheet).</summary>
    public bool Horizontal => !_isDialog && _physical != SkUiSheetEdgePhysical.Bottom;

    /// <summary>How much of the sheet shows along its axis now (0: closed).</summary>
    public double Position => PositionOf(Horizontal ? _owner.TrackController.X : _owner.TrackController.Y);

    /// <summary>Whether the sheet's surface draws frames (render-thread motions run); otherwise the sheet moves at once.</summary>
    private bool SurfaceIsLive => SkUiDiagnostics.GetSurfaceRoot(_owner.Node)?.HasLiveSurface == true;

    #region Opening and closing

    /// <summary>
    /// Opens the sheet at its selected detent: <paramref name="setIsOpen"/> sets <c>IsOpen</c> as the app's value; completes when it is
    /// open (at once when it already is).
    /// </summary>
    public Task OpenAsync(Action setIsOpen)
    {
        if (_state == SheetState.Open)
            return Task.CompletedTask;
        var opened = _opened ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        setIsOpen();
        if (_state == SheetState.Closing)
            BeginOpen(); // IsOpen stayed true while a drag or a scrim tap closed it
        return opened.Task;
    }

    /// <summary>Closes the sheet, with <paramref name="result"/> when <paramref name="hasResult"/>; completes when it is closed.</summary>
    public Task Close(object? result, bool hasResult)
    {
        if (_state == SheetState.Closed)
            return Task.CompletedTask;
        _result = result;
        _hasResult = hasResult;
        var closed = _closed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_owner.IsOpen)
            _owner.WriteIsOpen(false); // runs BeginClose
        else
            BeginClose();
        return closed.Task;
    }

    /// <summary>The user closed the sheet (the scrim, Back, Escape): dismissed, unless it is already closing.</summary>
    public void Dismiss()
    {
        if (CanDismiss)
            _ = Close(null, hasResult: false);
    }

    /// <summary>The sheet is about to be shown on a surface: one that was set open before that opens now, over the sheets opened meanwhile.</summary>
    public void OnShowing()
    {
        if (_state != SheetState.Closed)
            OpenedAt = ++_openCount;
    }

    /// <summary>The sheet's <c>IsOpen</c> changed.</summary>
    public void OnIsOpenChanged(bool value)
    {
        if (value)
            BeginOpen();
        else
            BeginClose();
    }

    private void BeginOpen()
    {
        if (_state is SheetState.Opening or SheetState.Open)
            return;
        var wasClosed = _state == SheetState.Closed;
        var focused = _modalRoot?.FocusManagerIfCreated?.Focused;
        _state = SheetState.Opening;
        _flungFrom = null;
        OpenedAt = ++_openCount;
        _result = null;
        _hasResult = false;
        CompleteClosed(); // opened again while closing: a CloseAsync waiting for it is done
        if (wasClosed)
        {
            _owner.SetScrimVisible(_owner.IsModal);
            _owner.SetTrackVisible(true);
        }
        _owner.OnOpening(wasClosed); // over every sheet opened before it, also as the modal pane
        if (_modalRoot is { } modalRoot)
        {
            modalRoot.AddModalPane(_owner.Node);
            TakeFocusBack(focused);
        }
        else if (_laidOut)
            EnsureModal();
        _openPending = true;
        UpdateCoverage(); // the native views it is going to cover freeze before it shows over them
        if (_laidOut && !wasClosed)
            StartPendingOpen();
        else
            _owner.InvalidateLayout(); // the parts were hidden (or never laid out): laid out before they move
    }

    private void BeginClose()
    {
        if (!CanDismiss)
            return;
        _openPending = false;
        _state = SheetState.Closing;
        _flungFrom = null;
        Leaves?.Invoke();
        if (_state != SheetState.Closing)
            return; // an app's handler (the list's IsOpen) opened it again
        UpdateCoverage(); // a dialog fades out to slightly below its place
        _opened?.TrySetResult(); // an open that never finished: done waiting
        _opened = null;
        if (!_laidOut)
        {
            FinishClose();
            return;
        }
        var transition = Transition;
        if (_isDialog)
        {
            AnimateDialog(show: false, transition);
            return;
        }
        MoveTo(0, transition);
    }

    /// <summary>The look's transition for the sheet's motions (none under reduced motion).</summary>
    public SkUiTransition Transition
    {
        get
        {
            using var lookScope = SkUiLookScope.Enter(_owner.Node);
            return SkUiLook.Current.GetTransition(_isDialog ? SkUiTransitionKind.SheetDialog : SkUiTransitionKind.Sheet);
        }
    }

    /// <summary>Starts the opening motion once the sheet has been laid out with its parts shown.</summary>
    private void StartPendingOpen()
    {
        if (!_openPending || _state != SheetState.Opening)
            return;
        _openPending = false;
        var transition = Transition;
        if (_isDialog)
        {
            AnimateDialog(show: true, transition);
            return;
        }
        // From where it is: closed, or caught while closing and opened again.
        MoveTo(_engine.HeightOf(_owner.SelectedDetentIndex), transition);
    }

    /// <summary>Moves the sheet to show <paramref name="position"/> DIPs, by <paramref name="transition"/> (at once without one).</summary>
    private void MoveTo(double position, SkUiTransition transition)
    {
        var controller = _owner.TrackController;
        var offset = OffsetFor(position);
        _requesting = true;
        try
        {
            if (transition.IsNone || !SurfaceIsLive)
            {
                controller.StopMotion();
                controller.SetOffset(Horizontal ? offset : 0, Horizontal ? 0 : offset);
                _moving = false;
            }
            else
            {
                _moving = true;
                _motionTarget = position;
                _ = controller.ScrollToAsync(Horizontal ? offset : 0, Horizontal ? 0 : offset, transition);
                if (!controller.IsMotionRunning)
                    _moving = false;
            }
        }
        finally
        {
            _requesting = false;
        }
        if (!_moving)
            OnRest();
    }

    /// <summary>A dialog fades in from slightly below, or out; the scrim fades with it.</summary>
    private void AnimateDialog(bool show, SkUiTransition transition)
    {
        var panel = _owner.PanelPart;
        var scrim = _owner.ScrimPart;
        var from = panel.GetAnimatable(SkUiAnimatableProperty.Opacity);
        var fromY = panel.GetAnimatable(SkUiAnimatableProperty.TranslationY);
        var scrimFrom = scrim.GetAnimatable(SkUiAnimatableProperty.Opacity);
        panel.SetAnimatable(SkUiAnimatableProperty.Opacity, show ? 1 : 0);
        panel.SetAnimatable(SkUiAnimatableProperty.TranslationY, show ? 0 : DialogSlide);
        scrim.SetAnimatable(SkUiAnimatableProperty.Opacity, show ? 1 : 0);
        if (transition.IsNone || !SurfaceIsLive)
        {
            // No frames to run a fade (none asked for, or the surface is gone): done at once.
            _moving = false;
            OnRest();
            return;
        }
        _moving = true;
        var length = (uint)Math.Max(1, transition.Duration.TotalMilliseconds);
        // From closed: opening from its place shown at once before the fade (from 1, in place), or from transparent.
        var fromClosed = show && (_state == SheetState.Opening && from >= 1 && Math.Abs(fromY) < SkUiSheetEngine.Tolerance || from < OpacityTolerance);
        var startFrom = fromClosed ? 0 : from;
        var startY = fromClosed ? DialogSlide : fromY;
        var version = ++_dialogVersion;
        _ = panel.AnimateFromAsync(SkUiAnimatableProperty.Opacity, startFrom, length, transition.Easing, completed =>
        {
            if (version != _dialogVersion)
                return;
            _moving = false;
            OnRest();
        });
        _ = panel.AnimateFromAsync(SkUiAnimatableProperty.TranslationY, startY, length, transition.Easing, null);
        if (_owner.IsModal)
            _ = scrim.AnimateFromAsync(SkUiAnimatableProperty.Opacity, fromClosed ? 0 : scrimFrom, length, transition.Easing, null);
    }

    /// <summary>The sheet came to rest (a motion ended, a drag was released and settled, or it was placed at once).</summary>
    private void OnRest()
    {
        if (_state == SheetState.Closed || _moving)
            return;
        _wheeling = false;
        UpdateCoverage(); // where it rests: what it no longer covers is live again
        if (_isDialog)
        {
            if (_state == SheetState.Closing)
                FinishClose();
            else if (_state == SheetState.Opening)
                FinishOpen();
            return;
        }
        var position = Position;
        if (position < SkUiSheetEngine.Tolerance)
        {
            if (_state != SheetState.Opening || !_openPending)
                FinishClose();
            return;
        }
        if (_state == SheetState.Closing)
        {
            // A drag caught the closing sheet and put it back: it stays open.
            var focused = _modalRoot?.FocusManagerIfCreated?.Focused;
            _state = _flungFrom ?? SheetState.Open;
            _flungFrom = null;
            _hasResult = false;
            _result = null;
            if (!_owner.IsOpen)
                _owner.WriteIsOpen(true);
            CompleteClosed();
            if (TakeFocusBack(focused) && _state == SheetState.Open)
                _modalRoot?.FocusManagerIfCreated?.FocusFirst();
        }
        var index = _engine.NearestIndex(position, _owner.SelectedDetentIndex);
        WriteDetent(index);
        if (_state == SheetState.Opening)
            FinishOpen();
        // Released between detents (the keyboard gave back its room, the layout changed under a drag): on to the nearest.
        var controller = _owner.TrackController;
        if (Math.Abs(position - _engine.HeightOf(index)) >= SkUiSheetEngine.Tolerance && controller.KeyboardInset <= 0 && !controller.Dragging)
            MoveTo(_engine.HeightOf(index), Transition);
    }

    private void FinishOpen()
    {
        _state = SheetState.Open;
        UpdateCoverage(); // open and at rest: a dialog no longer covers the strip it faded in from
        MoveFocusIn();
        _opened?.TrySetResult();
        _opened = null;
        _owner.RaiseOpened();
    }

    private void FinishClose()
    {
        if (_state == SheetState.Closed)
            return;
        _state = SheetState.Closed;
        _flungFrom = null;
        _openPending = false;
        _moving = false;
        _wheeling = false;
        UpdateCoverage(); // closed, it covers nothing (still shown on its own layer until ShowAsync takes it off)
        _owner.SetScrimVisible(false);
        _owner.SetTrackVisible(false);
        _owner.OnClosed();
        var result = _result;
        var dismissed = !_hasResult;
        _result = null;
        _hasResult = false;
        var leaving = Leaving;
        Leaving = null;
        leaving?.Invoke();
        LeaveModal();
        _readerBefore = null;
        if (_owner.IsOpen)
            _owner.WriteIsOpen(false);
        _opened?.TrySetResult();
        _opened = null;
        CompleteClosed();
        _owner.RaiseClosed(new SkUiSheetClosedEventArgs(result, dismissed));
        if (_state == SheetState.Closed) // else an app's handler opened it again
            Leaves?.Invoke();
    }

    private void CompleteClosed()
    {
        var closed = _closed;
        _closed = null;
        closed?.TrySetResult();
    }

    /// <summary>
    /// The track stopped moving: where the user left it, the sheet comes to rest; its own motion ended, or was stopped by something
    /// other than the user (the sheet or a layout around it disabled, its edge changed), and it goes where that motion was going.
    /// </summary>
    public void OnTrackMovingChanged(bool moving)
    {
        if (moving)
        {
            _wheeling = false; // dragged, flung or moved by itself now
            UpdateCoverage(); // dragged or flung, it may go as far as it opens; its own motion, as far as its target
        }
        if (moving || _requesting)
            return;
        var controller = _owner.TrackController;
        if (controller.Dragging || controller.IsCatching)
        {
            // A press caught the motion (it stops before the drag starts): the sheet rests where the user leaves it, not at the target.
            _moving = false;
            return;
        }
        if (_moving && Math.Abs(Position - _motionTarget) >= SkUiSheetEngine.Tolerance)
        {
            _moving = false;
            MoveTo(_motionTarget, SkUiTransition.None); // at once, then rests there (closed, opened, at its detent)
            return;
        }
        _moving = false;
        OnRest();
    }

    /// <summary>
    /// A release (or a wheel pause) sends the track to <paramref name="target"/>: when that closes the sheet, it is on its way out from now
    /// on (it holds no focus back), not only once it is gone; it can still be closed for good (<see cref="_flungFrom"/>).
    /// </summary>
    public void OnTrackSnapStarted(Point target)
    {
        if (_isDialog || !IsOpenOrOpening || _openPending || PositionOf(Horizontal ? target.X : target.Y) >= SkUiSheetEngine.Tolerance)
            return;
        _flungFrom = _state;
        _state = SheetState.Closing;
    }

    /// <summary>
    /// The track came to rest, also after wheel or trackpad scrolling paused (it never sets moving, and lands on a detent or closed
    /// without a spring when it is already there).
    /// </summary>
    public void OnTrackCameToRest()
    {
        var controller = _owner.TrackController;
        if (_requesting || _moving || controller.IsMoving || controller.Dragging || controller.IsCatching)
            return;
        OnRest();
    }

    #endregion

    #region Detents

    /// <summary>The detents in effect: the app's, the default list on a bottom sheet, or one full detent for a side sheet that sets none.</summary>
    private IReadOnlyList<SkUiSheetDetent> EffectiveDetents =>
        _owner.SetDetents ?? (_physical != SkUiSheetEdgePhysical.Bottom ? FullDetent : _owner.DefaultDetents);

    /// <summary>The sheet's <c>SelectedDetentIndex</c> changed: the app's change moves an open sheet there.</summary>
    public void OnSelectedDetentIndexChanged(int value)
    {
        if (_writingDetent == 0 && _state == SheetState.Open && _laidOut && !_isDialog)
            MoveTo(_engine.HeightOf(value), Transition);
    }

    /// <summary>The user's drag or fling put the sheet on detent <paramref name="index"/>.</summary>
    private void WriteDetent(int index)
    {
        if (index == _owner.SelectedDetentIndex)
            return;
        _writingDetent++;
        try
        {
            _owner.WriteSelectedDetentIndex(index);
        }
        finally
        {
            _writingDetent--;
        }
    }

    /// <summary>Moves to the next detent up (or down), wrapping round from the tallest to the lowest when <paramref name="wraps"/>; returns whether it moved.</summary>
    public bool StepDetent(bool up, bool wraps)
    {
        if (_state != SheetState.Open || _isDialog || !_engine.HasGeometry)
            return false;
        var target = _engine.Step(Position, up) ?? (wraps ? (up ? _engine.LowestHeight : _engine.MaximumHeight) : null);
        if (target is not { } height || Math.Abs(height - Position) < SkUiSheetEngine.Tolerance)
            return false;
        WriteDetent(_engine.NearestIndex(height, _owner.SelectedDetentIndex));
        MoveTo(height, Transition);
        return true;
    }

    #endregion

    #region Geometry

    /// <summary>The track's offset that shows <paramref name="position"/> DIPs of the sheet.</summary>
    public double OffsetFor(double position) => _isDialog ? 0 : _physical == SkUiSheetEdgePhysical.Left ? _engine.MaximumHeight - position : position;

    private double PositionOf(double offset) => _isDialog ? (_state == SheetState.Closed ? 0 : 1) : _physical == SkUiSheetEdgePhysical.Left ? _engine.MaximumHeight - offset : offset;

    /// <summary>Something the geometry depends on changed (edge, presentation, detents, grabber, content).</summary>
    public void OnGeometryChanged()
    {
        if (_physical != PhysicalEdge && _state != SheetState.Closed)
            _owner.TrackController.StopToPlace();
        _owner.InvalidateLayout();
        _owner.InvalidatePanelShape();
    }

    private SkUiSheetEdgePhysical PhysicalEdge => _owner.Edge switch
    {
        SkUiSheetEdge.Start => _owner.IsRightToLeft ? SkUiSheetEdgePhysical.Right : SkUiSheetEdgePhysical.Left,
        SkUiSheetEdge.End => _owner.IsRightToLeft ? SkUiSheetEdgePhysical.Left : SkUiSheetEdgePhysical.Right,
        _ => SkUiSheetEdgePhysical.Bottom
    };

    /// <summary>
    /// The sheet was arranged at <paramref name="size"/>: resolves its geometry, lays out its panel, then arranges the scrim and the track
    /// over all of it.
    /// </summary>
    public void Arrange(Size size)
    {
        _size = size;
        using (SkUiLookScope.Enter(_owner.Node))
            UpdateGeometry(size);
        _owner.ArrangeParts(size);
        _laidOut = size.Width > 0 && size.Height > 0;
        OnTrackArranged(); // also when the track kept its layout: the detents may have moved
        UpdateCoverage();
    }

    /// <summary>
    /// The surface was laid out around the open sheet: when that moved the sheet to where other window insets reach it (content added or
    /// gone below its card, the root making room for the keyboard), it is laid out for those, as its own frame may not have changed.
    /// </summary>
    public void OnSurfaceArranged()
    {
        if (!_laidOut || _state == SheetState.Closed)
            return;
        var insets = WindowInsets();
        if (Math.Abs(insets.Left - _insets.Left) >= SkUiSheetEngine.Tolerance || Math.Abs(insets.Top - _insets.Top) >= SkUiSheetEngine.Tolerance
            || Math.Abs(insets.Right - _insets.Right) >= SkUiSheetEngine.Tolerance || Math.Abs(insets.Bottom - _insets.Bottom) >= SkUiSheetEngine.Tolerance)
            Arrange(_size);
    }

    /// <summary>Resolves the presentation, the window's insets, the panel's padding and size, and the detents for <paramref name="size"/>.</summary>
    private void UpdateGeometry(Size size)
    {
        var look = SkUiLook.Current;
        var wasDialog = _isDialog;
        var presentation = _owner.Presentation;
        _isDialog = presentation == SkUiSheetPresentation.Dialog
                    || (presentation == SkUiSheetPresentation.Auto && size.Width >= look.SheetDialogBreakpoint);
        if (wasDialog != _isDialog && _state != SheetState.Closed)
            _owner.TrackController.StopToPlace();
        var wasPhysical = _physical;
        _physical = PhysicalEdge;
        if (wasDialog != _isDialog || wasPhysical != _physical)
            _owner.InvalidatePanelShape(); // other corners, also at the same size
        var insets = _insets = WindowInsets();
        var grabber = _owner.HasGrabber && !_isDialog ? look.SheetGrabberBandHeight : 0;
        Thickness padding;
        Rect frame;
        if (_isDialog)
        {
            padding = new Thickness(0, 0, 0, 8);
            var margin = look.SheetDialogMargin;
            var room = new Rect(insets.Left + margin.Left, insets.Top + margin.Top,
                Math.Max(0, size.Width - insets.HorizontalThickness - margin.HorizontalThickness),
                Math.Max(0, size.Height - insets.VerticalThickness - margin.VerticalThickness));
            var width = Math.Min(look.SheetDialogMaximumWidth, room.Width);
            var fit = _owner.FitPanel(width, padding, horizontal: false);
            var height = Math.Min(fit, room.Height);
            frame = new Rect(room.X + (room.Width - width) / 2, room.Y + (room.Height - height) / 2, width, height);
            _engine.Resolve(FullDetent, height, height, 0);
            _owner.SetTrackGeometry(ScrollOrientation.Neither, size);
        }
        else if (_physical == SkUiSheetEdgePhysical.Bottom)
        {
            var width = Math.Min(size.Width, look.SheetMaximumWidth);
            // Centered when narrower than the surface: only the insets it reaches keep it clear.
            var left = (size.Width - width) / 2;
            padding = new Thickness(Math.Max(0, insets.Left - left), grabber, Math.Max(0, insets.Right - left), insets.Bottom);
            var available = Math.Max(0, size.Height - insets.Top - look.SheetTopMargin);
            var fit = _owner.FitPanel(width, padding, horizontal: false);
            _engine.Resolve(EffectiveDetents, available, fit, insets.Bottom);
            frame = new Rect(left, size.Height, width, _engine.MaximumHeight);
            _owner.SetTrackGeometry(ScrollOrientation.Vertical, new Size(size.Width, size.Height + _engine.MaximumHeight));
        }
        else
        {
            var left = _physical == SkUiSheetEdgePhysical.Left;
            var edgeInset = left ? insets.Left : insets.Right;
            padding = left
                ? new Thickness(insets.Left, insets.Top, grabber, insets.Bottom)
                : new Thickness(grabber, insets.Top, insets.Right, insets.Bottom);
            var available = Math.Max(0, Math.Min(look.SideSheetMaximumWidth + edgeInset, size.Width - SidePageMargin));
            var fit = _owner.FitPanel(size.Height, padding, horizontal: true);
            _engine.Resolve(EffectiveDetents, available, fit, edgeInset);
            var max = _engine.MaximumHeight;
            frame = left ? new Rect(0, 0, max, size.Height) : new Rect(size.Width, 0, max, size.Height);
            _owner.SetTrackGeometry(ScrollOrientation.Horizontal, new Size(size.Width + max, size.Height));
        }
        _panelFrame = frame;
        _owner.LayoutPanel(frame, padding, grabber);
        _owner.ForgetScrimLinks();
    }

    /// <summary>
    /// How far the window's insets reach into the sheet's rectangle, from its surface root's. Never more than the insets: a sheet outside
    /// its root is not padded by how far away it is.
    /// </summary>
    private Thickness WindowInsets()
    {
        if (SkUiDiagnostics.GetSurfaceRoot(_owner.Node) is not { } root || RestingBounds() is not { } bounds)
            return default;
        var insets = root.SurfaceWindowInsets;
        if (insets.IsEmpty)
            return default;
        var rootSize = root.Frame.Size;
        return new Thickness(
            Reach(insets.Left, bounds.Left),
            Reach(insets.Top, bounds.Top),
            Reach(insets.Right, rootSize.Width - bounds.Right),
            Reach(insets.Bottom, rootSize.Height - bounds.Bottom));

        static double Reach(double inset, double distance) => Math.Clamp(inset - distance, 0, Math.Max(0, inset));
    }

    /// <summary>
    /// Where the sheet is in its surface root by layout alone, with the scrollers around it scrolled so that it is in the middle of their
    /// viewports (<see cref="SkUiScrollController.OffsetToCenter"/>): a page of a pager fills the viewport, a card on a long page is clear
    /// of its edges, and one at the page's end is where the page's end leaves it. Not where it is drawn now: scrolling, a page sliding in
    /// and a carousel's effects move it without laying it out again.
    /// </summary>
    private Rect? RestingBounds()
    {
        if (_owner.Node is not SkUiView sheet)
            return SkUiDiagnostics.GetRootBounds(_owner.Node); // a Core sheet shows over the whole surface, in no scroller
        var bounds = sheet.Frame;
        for (var parent = sheet.SkiaParent; parent is not null and not SkUiSurfaceOverlay; parent = parent.SkiaParent)
        {
            if (parent is ISkUiScrollHost { Scroller: var scroller })
            {
                var offset = scroller.OffsetToCenter(bounds);
                bounds = bounds.Offset(-offset.X, -offset.Y);
            }
            if (parent.SkiaParent is not null) // the root's own frame is its place in the native layout
                bounds = bounds.Offset(parent.Frame.X, parent.Frame.Y);
        }
        return bounds;
    }

    /// <summary>The track was arranged: the sheet goes where its state says, and a pending open starts.</summary>
    public void OnTrackArranged()
    {
        if (!_laidOut && (_size.Width <= 0 || _size.Height <= 0))
            return;
        _laidOut = true;
        EnsureModal();
        var controller = _owner.TrackController;
        if (_openPending && _state == SheetState.Opening)
        {
            // Starts from closed: the dialog transparent below its place, the sheet just off its edge.
            if (_isDialog)
            {
                PlaceAt(0);
                SetDialogPlacement(0, DialogSlide);
            }
            else if (!controller.IsMotionRunning && !controller.Dragging && Position < SkUiSheetEngine.Tolerance)
            {
                PlaceAt(0);
                SetDialogPlacement(1, 0);
            }
            StartPendingOpen();
            return;
        }
        if (controller.IsMotionRunning || controller.Dragging || controller.IsCatching || _moving)
            return;
        switch (_state)
        {
            case SheetState.Closed:
                PlaceAt(0);
                break;
            case SheetState.Open when !_isDialog:
                // Laid out again (rotated, the content's height changed): back on its detent.
                PlaceAt(_engine.HeightOf(_owner.SelectedDetentIndex));
                break;
            case SheetState.Open:
                PlaceAt(0);
                SetDialogPlacement(1, 0);
                break;
        }
    }

    /// <summary>The panel's opacity and slide, and the scrim's opacity with the panel's.</summary>
    private void SetDialogPlacement(double opacity, double translationY)
    {
        _owner.PanelPart.SetAnimatable(SkUiAnimatableProperty.Opacity, opacity);
        _owner.PanelPart.SetAnimatable(SkUiAnimatableProperty.TranslationY, translationY);
        _owner.ScrimPart.SetAnimatable(SkUiAnimatableProperty.Opacity, opacity);
    }

    /// <summary>Puts the sheet at <paramref name="position"/> at once, without coming to rest.</summary>
    private void PlaceAt(double position)
    {
        var offset = OffsetFor(position);
        var controller = _owner.TrackController;
        _requesting = true;
        try
        {
            controller.SetOffset(Horizontal ? offset : 0, Horizontal ? 0 : offset);
        }
        finally
        {
            _requesting = false;
        }
    }

    /// <summary>Where a drag or fling released on the track comes to rest, in track offsets (the track's snap target resolver).</summary>
    public double SnapTarget(bool horizontal, double offset, double velocity, double origin)
    {
        // Offsets grow as the sheet opens, except for a sheet from the left, where they shrink.
        var sign = _physical == SkUiSheetEdgePhysical.Left ? -1 : 1;
        var resting = _engine.RestingPosition(PositionOf(offset), sign * velocity, dismissible: true);
        return OffsetFor(resting);
    }

    #endregion

    #region Covered native views

    /// <summary>What the sheet covers may have changed: the overlay layer it shows on freezes the native views under it again.</summary>
    public void UpdateCoverage() => _owner.Overlay?.UpdateCoverage();

    /// <summary>
    /// The track's offset changed: shown further than the band it said it covers (wheel and trackpad scrolling, which never sets the
    /// track moving), the sheet covers more now.
    /// </summary>
    public void OnTrackScrolled()
    {
        if (_state == SheetState.Closed)
            return;
        var controller = _owner.TrackController;
        if (!_requesting && !_moving && !controller.Dragging && !controller.IsCatching && !controller.IsMoving && _state == SheetState.Open)
            _wheeling = true; // neither the user's drag or fling nor the sheet's own motion or placement
        // Wheeled, it covers as far as it shows, both ways (lowered, what it leaves is live before the wheel's pause); otherwise it
        // only covers more when it shows further than it said (its band includes where it is going).
        var change = Position - _coveredExtent;
        if (change > SkUiSheetEngine.Tolerance || _wheeling && change < -SkUiSheetEngine.Tolerance)
            UpdateCoverage();
    }

    /// <summary>
    /// Adds what the sheet covers, laid out at <paramref name="bounds"/> (root-relative): a modal sheet its bounds (its scrim); a sheet that
    /// is not, its panel only: a dialog where it shows (and the slide it fades in by), a sheet the band from its edge as far as it shows or
    /// is about to (its detent while it opens or is open, its own motion's target), and as far as it can open while the user drags or
    /// flings it. A closed sheet covers nothing.
    /// </summary>
    public void AddOverlayCoverage(List<Rect> rects, Rect bounds)
    {
        _coveredExtent = double.PositiveInfinity; // nothing more to cover as it moves (closed, not laid out yet, all of it)
        if (_state == SheetState.Closed || !_laidOut || !_engine.HasGeometry)
            return;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        if (_owner.IsModal)
        {
            rects.Add(bounds);
            return;
        }
        var panel = _panelFrame;
        if (_isDialog)
        {
            // It fades in from slightly below and out to there: that strip too while it opens or closes, not once it is open.
            var slide = _state == SheetState.Open && !_moving ? 0 : DialogSlide;
            rects.Add(new Rect(bounds.X + panel.X, bounds.Y + panel.Y, panel.Width, panel.Height + slide));
            return;
        }
        var controller = _owner.TrackController;
        var extent = Position;
        if ((_state is SheetState.Opening or SheetState.Open) && !_wheeling)
            extent = Math.Max(extent, _engine.HeightOf(_owner.SelectedDetentIndex));
        if (_moving)
            extent = Math.Max(extent, _motionTarget);
        else if (controller.Dragging || controller.IsCatching || controller.IsMoving)
            extent = _engine.MaximumHeight;
        extent = Math.Min(extent, _engine.MaximumHeight);
        _coveredExtent = extent;
        if (extent < SkUiSheetEngine.Tolerance)
            return;
        rects.Add(_physical switch
        {
            SkUiSheetEdgePhysical.Bottom => new Rect(bounds.X + panel.X, bounds.Bottom - extent, panel.Width, extent),
            SkUiSheetEdgePhysical.Left => new Rect(bounds.X, bounds.Y, extent, bounds.Height),
            _ => new Rect(bounds.Right - extent, bounds.Y, extent, bounds.Height)
        });
    }

    #endregion

    #region Modal behaviour

    /// <summary>
    /// An open modal sheet is the modal pane of the surface it is in now: registered once it is laid out open (its tree is in place by
    /// then; XAML and bindings can open it before it is in a surface), or before that by what opens it in place and focuses a node in it at
    /// once (an autocomplete), and moved when it lands in another surface.
    /// </summary>
    /// <param name="focus">
    /// The node in the sheet that takes the keyboard focus straight from what has it: a sheet that a focus handler opens meanwhile then
    /// gives the focus back to it.
    /// </param>
    public void EnsureModal(ISkUiAccessibleNode? focus = null)
    {
        var node = _owner.Node;
        if (!_owner.IsModal || _state == SheetState.Closed || SkUiDiagnostics.GetSurfaceRoot(node) is not { } root || ReferenceEquals(root, _modalRoot)
            || _owner.IsHidden)
            return;
        if (ReferenceEquals(root, node))
            return; // not placed yet
        if (_modalRoot is { } previous)
        {
            previous.RemoveModalPane(node);
            _modalRoot = null;
        }
        _modalRoot = root;
        if (root.FocusManagerIfCreated?.Focused is { } focused)
            _focusBefore = new WeakReference<ISkUiAccessibleNode>(focused);
        // Before those it has: modal again (or back with its page), the reader may be in this sheet, or in one above it, which are gone by
        // the time this one closes.
        if (SkUiSemantics.GetSemanticFocus(root) is { } element && SkUiSemantics.CanTakeSemanticFocus(root, element))
        {
            _readerBefore ??= [];
            _readerBefore.Remove(element);
            _readerBefore.Insert(0, element);
        }
        // First: focus leaves the page as the pane is added, and the app's handler may close the sheet, which lets go of this.
        _backHandler ??= SkUiSheetBackHandler.Register(this);
        root.AddModalPane(node, focus);
    }

    /// <summary>The sheet is no longer its surface's modal pane (closed, hidden, out of its surface, not modal).</summary>
    public void LeaveModal()
    {
        _backHandler?.Dispose();
        _backHandler = null;
        if (_modalRoot is not { } root)
            return;
        _modalRoot = null;
        // The sheet opened from this one, if any, closes later, when its opener went with this sheet: back to this one's then.
        if (_state == SheetState.Closed && root.ModalPaneAbove(_owner.Node) is ISkUiSheetPane { SheetController: var above })
        {
            if (_readerBefore is { } inherited)
                (above._readerBefore ??= []).AddRange(inherited);
            // Also to a sheet that remembers nothing, as nothing had the focus when it opened: one that replaces this one, or that a handler
            // of what was done in this one opened.
            if (above.FocusBefore is { } opener ? IsInside(opener) : !above.ReturnsNoFocus)
                above._focusBefore = _focusBefore;
        }
        root.RemoveModalPane(_owner.Node);
        // Focus goes back where it was before the sheet took it, when that is still there; so does the screen reader, which would follow
        // the keyboard focus.
        var element = FindReaderBefore(root);
        // Focus the app moved on while the sheet closed wins, for the reader too: its change was reported when its element was not in the
        // tree yet (the sheet was the modal pane still). Not while a dialog above it is about to send the reader to its title.
        if (root.FocusManagerIfCreated is { IsQuiet: false, Focused: { } moved } && IsReaderLeftBehind(root) && SkUiSemantics.CanTakeSemanticFocus(moved)
            && root.SemanticsOwner?.Tree.Find(moved) is { } movedElement)
        {
            _focusBefore = null;
            SkUiSemantics.SetSemanticFocus(root, SkUiSemantics.ElementInReach(root, movedElement.Id));
            return;
        }
        if (_focusBefore is { } before && before.TryGetTarget(out var node) && root.FocusManagerIfCreated is { } manager && manager.Focused is null)
        {
            if (element is null)
                manager.Focus(node);
            else
                manager.FocusQuietly(node);
        }
        _focusBefore = null;
        if (element is { } id)
            SkUiSemantics.SetSemanticFocus(root, id);
    }

    /// <summary>
    /// The closing sheet stays after all and is the modal pane again: focus the app moved to the page meanwhile (<paramref name="focused"/>)
    /// is let go of and gets it back as the sheet leaves, as what had it when a sheet opens does. Returns whether it was.
    /// </summary>
    private bool TakeFocusBack(ISkUiAccessibleNode? focused)
    {
        if (focused is null || IsInside(focused) || _modalRoot?.FocusManagerIfCreated is not { } manager)
            return false;
        manager.Validate();
        if (manager.Focused is not null)
            return false; // in a sheet above this one, or moved on by a handler
        _focusBefore = new WeakReference<ISkUiAccessibleNode>(focused);
        return true;
    }

    /// <summary>
    /// The element the screen reader goes back to as the sheet leaves <paramref name="root"/>, or <c>null</c>: only when the reader was in
    /// the sheet (not when the user or the app moved it elsewhere meanwhile, nor when the sheet stays, no longer modal), and not when the
    /// surface goes away with its page.
    /// </summary>
    private int? FindReaderBefore(SkUiView root)
    {
        if (_readerBefore is null || !IsReaderLeftBehind(root))
            return null;
        foreach (var id in _readerBefore)
            if (SkUiSemantics.CanTakeSemanticFocus(root, id))
                return SkUiSemantics.ElementInReach(root, id);
        return null;
    }

    private bool IsInside(ISkUiRenderable node)
    {
        for (ISkUiRenderable? current = node; current is not null; current = current.RenderParent)
            if (ReferenceEquals(current, _owner.Node))
                return true;
        return false;
    }

    /// <summary>Whether the screen reader is on an element that left <paramref name="root"/>'s tree (with this sheet), and the surface stays.</summary>
    private static bool IsReaderLeftBehind(SkUiView root) =>
        root.IsShown && SkUiSemantics.GetSemanticFocus(root) is { } current && !SkUiSemantics.CanTakeSemanticFocus(root, current);

    /// <summary>A modal sheet that opened takes keyboard focus (its first focusable node) and the screen reader's (its title, else that node).</summary>
    private void MoveFocusIn()
    {
        if (_modalRoot is not { } root)
            return;
        var manager = root.FocusManagerIfCreated;
        var title = _owner.TitleNode is { } node && SkUiSemantics.CanTakeSemanticFocus(node) ? node : null;
        // Focus moves in when something had it before the sheet opened (the page's focus left when the sheet became the modal pane) or
        // a screen reader runs; a touch user's sheet takes none, so no keyboard shows for a field in it.
        if (manager is not null && (manager.Focused is not null || _focusBefore is not null || SkUiScreenReader.IsRunning))
        {
            if (title is null)
                manager.FocusFirst();
            else
                manager.FocusFirstQuietly(); // else TalkBack leaves the title for that node
        }
        if (title is not null)
        {
            // Opened again, while closing or at once, the reader may be on it still.
            SkUiSemantics.SetSemanticFocus(title, afresh: _titleWasRead);
            _titleWasRead = true;
        }
    }

    /// <summary>The sheet's <c>IsModal</c> changed.</summary>
    public void OnIsModalChanged()
    {
        if (_state == SheetState.Closed)
            return;
        _owner.SetScrimVisible(_owner.IsModal);
        if (_owner.IsModal)
            EnsureModal();
        else
            LeaveModal();
        UpdateCoverage(); // the scrim covers all of it; without one, the panel only
    }

    /// <summary>A key reached the sheet: Escape closes the topmost open sheet; returns whether it was taken.</summary>
    public bool OnKeyDown(in SkUiKeyEvent key)
    {
        if (key.Key != SkUiKey.Escape || key.HasCommandModifier || !CanDismiss)
            return false;
        DismissTopmost();
        return true;
    }

    /// <summary>Back was pressed while this sheet is the topmost modal pane: a list open in it closes, else the sheet; returns whether it took the press.</summary>
    public bool OnBackPressed()
    {
        if (!CanDismiss || _modalRoot is not { } root || !ReferenceEquals(root.ModalPane, _owner.Node))
            return false;
        // An open list first. It asks for Back itself, but after this sheet when it opened before the sheet was laid out.
        if (root.OverlayIfAny?.Escape(root.FocusManagerIfCreated?.Focused) == true)
            return true;
        DismissTopmost();
        return true;
    }

    /// <summary>
    /// Back, Escape or a screen reader's escape reached this sheet: the topmost open sheet on its surface closes, which is a non-modal sheet
    /// opened after this one when one is drawn above it (else it would stay over the page with no key to close it), or this one.
    /// </summary>
    public void DismissTopmost()
    {
        if (_owner.Overlay is { } overlay)
        {
            var shown = overlay.Shown;
            for (var index = shown.Count - 1; index >= 0; index--)
            {
                if (shown[index] is not ISkUiSheetPane { SheetController: var above })
                    continue;
                if (ReferenceEquals(above, this))
                    break; // nothing opened after it is drawn above it
                if (above.CanDismiss && above.OpenedAt > OpenedAt)
                {
                    above.Dismiss();
                    return;
                }
            }
        }
        Dismiss();
    }

    #endregion
}

/// <summary>The physical edge a sheet comes from (the start and end edges resolved by the flow direction).</summary>
internal enum SkUiSheetEdgePhysical
{
    Bottom,
    Left,
    Right
}
