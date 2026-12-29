using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>Which drags may pull a scroller's edge for pull-to-refresh (<see cref="SkUiRefreshPull"/>).</summary>
internal enum SkUiPullInput
{
    /// <summary>No pull.</summary>
    None,

    /// <summary>Touch and pen drags (mouse drags do not pull).</summary>
    Touch,

    /// <summary>Every drag, also by mouse.</summary>
    TouchAndMouse
}

/// <summary>A pull-to-refresh that pulls a scroller: by which drags, and at which edge (<see cref="SkUiScrollController.RefreshPull"/>).</summary>
internal readonly record struct SkUiRefreshPull(SkUiPullInput Input, SkUiPullEdge Edge);

/// <summary>A drawn scroller (<see cref="SkUiScrollView"/>, <see cref="Core.SkUiCoreScrollView"/>) driven by the shared scroll gesture.</summary>
internal interface ISkUiScrollHost : ISkUiInputNode
{
    SkUiScrollController Scroller { get; }

    /// <summary>
    /// The soft keyboard's cover of the viewport's bottom (<see cref="SkUiScrollController.KeyboardInset"/>), set by the focus
    /// manager; the scroller lays its content out again when it changes.
    /// </summary>
    double KeyboardInset { get; set; }
}

/// <summary>
/// Scrolled content that lists its own snap points (a virtual carousel, whose items are not all realized): the scroller
/// asks it instead of lining up its children.
/// </summary>
internal interface ISkUiSnapPointSource
{
    /// <summary>Adds the snap offsets along one axis between <paramref name="from"/> and <paramref name="to"/> (scroller offsets) to <paramref name="points"/>.</summary>
    void GetSnapOffsets(bool horizontal, double from, double to, List<double> points);
}

/// <summary>
/// Scrolled content whose scroll bar maps something other than its extent (a virtual list that loops or loads more, 1.21 L2):
/// the scroller's bars ask the content directly inside it.
/// </summary>
internal interface ISkUiScrollBarSource
{
    /// <summary>How a bar along the vertical (or horizontal) axis maps this content; <c>default</c>: by its extent.</summary>
    SkUiScrollBarMapping GetScrollBarMapping(bool vertical);
}

/// <summary>
/// What a scroll bar maps (<see cref="ISkUiScrollBarSource"/>): with a <see cref="RoundLength"/>, one round of a loop that
/// starts at <see cref="RoundStart"/> (content coordinates along the axis), so the thumb shows the place among the items and
/// wraps with them; with <see cref="HoldsThumbLength"/>, the extent, but the thumb keeps its length while the content grows.
/// </summary>
internal readonly record struct SkUiScrollBarMapping(double RoundStart, double RoundLength, bool HoldsThumbLength)
{
    /// <summary>Whether the bar maps one round of a loop.</summary>
    public bool Loops => RoundLength > 0;
}

/// <summary>
/// Moves a scroller by steps of its own instead of lines and pages (a carousel: item by item), for the keyboard (arrow,
/// page, Home and End keys) and screen readers' scroll actions.
/// </summary>
internal interface ISkUiScrollStepper
{
    /// <summary>Whether a step towards larger offsets (<paramref name="forward"/>) or smaller ones can move.</summary>
    bool CanStep(bool forward);

    /// <summary>
    /// Whether the step from here goes round from one end to the other (a looping carousel's last item to its first), not to something new:
    /// a reader that scrolls by itself to read on would go round without an end.
    /// </summary>
    bool WrapsAround(bool forward) => false;

    /// <summary>
    /// Whether <paramref name="node"/>, inside the scroller, shows from beyond the end that <see cref="WrapsAround"/> goes past (a looping
    /// carousel's first item next to its last, in the peek area): a reader that went on to it would go round, too.
    /// </summary>
    bool IsPastWrap(ISkUiRenderable node) => false;

    /// <summary>Steps towards larger offsets (<paramref name="forward"/>) or smaller ones, a line or a page; returns whether it moved.</summary>
    bool Step(bool forward, bool page);

    /// <summary>Goes to the first (or, <paramref name="end"/>, the last) position; returns whether it moved.</summary>
    bool StepToEdge(bool end);
}

/// <summary>Shows what takes focus inside a scroller where it belongs (a tab view's panes rest on tabs), in place of as little scrolling as it needs.</summary>
internal interface ISkUiScrollRevealer
{
    /// <summary>
    /// Shows <paramref name="node"/>, inside the scroller; returns the offset it ends at, or <c>null</c> to leave it to the
    /// scroller. Not <paramref name="animated"/>, it is there at once: scrollers around it are computed next.
    /// </summary>
    Point? Reveal(ISkUiRenderable node, bool animated);
}

/// <summary>
/// A node drawn over a scroller that is not inside it (a collection view's sticky header): wheel and trackpad input over it
/// scrolls that scroller. Only the wheel uses it (focus, semantics and scrolling to targets do not treat it as a scroller).
/// </summary>
internal interface ISkUiWheelProxy : ISkUiInputNode
{
    SkUiScrollController WheelScroller { get; }
}

/// <summary>
/// A node that scrolls something of its own by wheel and trackpad without a scroll controller (an editor's text): it uses what it
/// can of a delta (positive towards the start of each axis) and returns the rest for the scrollers around it.
/// </summary>
internal interface ISkUiWheelHandler : ISkUiInputNode
{
    Point OnWheel(double deltaX, double deltaY);

    /// <summary>Whether <see cref="OnWheel"/> would use any of this delta now, without using it (a platform deciding whether to take a scroll gesture from a native scroller around the surface).</summary>
    bool TakesWheel(double deltaX, double deltaY);
}

/// <summary>
/// Scroll state and motion shared by the SkUi* and Core scroll views: clamped offsets applied as a composite-time
/// children translation, render-thread tweens / flings with offsets reported back, wheel input, nested-scroll
/// chaining, overscroll past the edges (through the generic children transform: <see cref="SkUiOverscroll"/>), scroll
/// bars as pinned, scroll-linked Core nodes (<see cref="SkUiCoreScrollBar"/>), and scrolling to a target. The owner
/// supplies invalidation and change notification, and adds <see cref="AddScrollBars"/> to its render children.
/// </summary>
internal sealed class SkUiScrollController(ISkUiRenderable owner, Action<SkUiRenderDirty> invalidate, Action offsetChanged)
{
    /// <summary>The largest edge bounce of a fling, as a fraction of the viewport length.</summary>
    internal const double FlingOverscrollFraction = 0.15;

    private SkUiRenderAnimation? _motion;
    private SkUiRenderFling? _fling;
    /// <summary>Scroll corrections sent to the running motion (<see cref="CorrectOffset"/>): its reports do not include them.</summary>
    private double _motionShiftX, _motionShiftY;
    /// <summary>Counts scroll requests (motions started or stopped; not corrections): a completing motion checks it is still the latest.</summary>
    private int _scrollRequests;
    /// <summary>Counts scrolls that took over (<see cref="StopForNewScroll"/>): not spring-backs, but also one that ended at once.</summary>
    private int _newScrolls;
    private TaskCompletionSource? _scrollCompletion;
    private Size _extent;
    private Size _viewport;
    private double _pullX, _pullY;
    private (Func<Point> Resolve, bool Animated, TaskCompletionSource Completion, Func<bool>? LayoutPending, Func<bool>? Waits,
        Action<Task>? LeftOut)? _pendingTarget;
    /// <summary>
    /// An unanimated scroll to a target past the end of a scroll range that a pending layout extends: resolved again on the next arrange (see
    /// <see cref="OnArranged"/>). Any other scroll, drag or offset change drops it.
    /// </summary>
    private Func<Point>? _settleTarget;
    /// <summary>Counts offset changes and stops that drop <see cref="_settleTarget"/>: a scroll arms it only when no newer one came first.</summary>
    private int _settleRequests;
    private bool _arranged;

    /// <summary>Whether the owner has arranged its content: before that, every scroll to a target waits.</summary>
    public bool IsArranged => _arranged;

    /// <summary>How far (DIPs) a scroll's target may lie past the end of the scroll range before it is resolved again after the next layout.</summary>
    private const double SettleTolerance = 0.5;

    /// <summary>Whether the owner's measure is invalid: a layout, and with it <see cref="OnArranged"/>, comes before the next frame.</summary>
    private bool IsLayoutPending => owner switch
    {
        SkUiView view => !view.HasValidMeasure,
        Core.SkUiCoreNode node => !node.HasValidMeasure,
        _ => false
    };

    public ScrollOrientation Orientation
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            // The owner cleared the overscroll, and with it what an edge holds.
            _restoresRest = EdgeRest > 0;
        }
    } = ScrollOrientation.Vertical;

    /// <summary>The orientation changed while <see cref="EdgeRest"/> held the content: a layout along its edge holds it again.</summary>
    private bool _restoresRest;

    /// <summary>
    /// The measure constraint of an axis this scroller does not scroll: at least the content's explicit size. As MAUI's
    /// ScrollView, which arranges its content at the content's desired size (platform measures return an explicit
    /// <c>WidthRequest</c> / <c>HeightRequest</c> even when it is larger than the viewport), a 400 DIP wide content of a
    /// vertical scroller with a 300 DIP viewport stays 400 wide and is clipped (not scrolled).
    /// </summary>
    /// <param name="constraint">The viewport's constraint on this axis (inside the padding).</param>
    /// <param name="explicitSize">The content's explicit size (negative or NaN: none).</param>
    /// <param name="maximum">The content's maximum size.</param>
    /// <param name="margin">The content's margin on this axis.</param>
    public static double CrossConstraint(double constraint, double explicitSize, double maximum, double margin) =>
        explicitSize >= 0 ? Math.Max(constraint, Math.Min(explicitSize, maximum) + margin) : constraint;

    /// <summary>Measured content extent (a running fling follows changes).</summary>
    public Size Extent
    {
        get => _extent;
        set
        {
            _extent = value;
            _fling?.SetLimits((float)MaxX, (float)MaxY);
        }
    }

    /// <summary>
    /// Room reserved beside the content for scroll bars with <see cref="ScrollBarVisibility.Always"/> on scrolling axes
    /// (<see cref="SkUiLook.ScrollBarReservedThickness"/>): on the right of the content for the vertical bar (on the left in
    /// right-to-left layouts) and below it for the horizontal one. Reserved even while the content fits, so a layout never
    /// depends on whether its own result overflows; bars that fade (<see cref="ScrollBarVisibility.Default"/>) draw over the
    /// content and reserve nothing.
    /// </summary>
    public (double Left, double Right, double Bottom) Gutters(bool rightToLeft)
    {
        var size = Math.Max(0, SkUiLook.Current.ScrollBarReservedThickness);
        var vertical = Vertical && VerticalScrollBarVisibility == ScrollBarVisibility.Always ? size : 0;
        var horizontal = Horizontal && HorizontalScrollBarVisibility == ScrollBarVisibility.Always ? size : 0;
        return (rightToLeft ? vertical : 0, rightToLeft ? 0 : vertical, horizontal);
    }

    /// <summary>
    /// Arranges the scroller at <paramref name="size"/>: the content's viewport (the scrollport) is what the
    /// <see cref="Gutters"/> leave.
    /// </summary>
    public void Layout(Size size, bool rightToLeft)
    {
        Bounds = size;
        _rightToLeft = rightToLeft;
        var (left, right, bottom) = Gutters(rightToLeft);
        ScrollportLeft = Math.Min(left, size.Width);
        Viewport = new Size(Math.Max(0, size.Width - left - right), Math.Max(0, size.Height - bottom));
        ArrangedCover = Cover;
    }

    private bool _rightToLeft;

    /// <summary>
    /// Parts of the viewport covered by views drawn over the scroller (a collection view's sticky header and footer), in
    /// DIPs at the start and the end of the scroll axis: top and bottom when the scroller scrolls vertically, else left and
    /// right (the start on the right in right-to-left layouts). The owner adds them to the extent and arranges the content
    /// after the start one, so the content's start and end can be scrolled out from under them; scrolling to a target uses
    /// the uncovered band, and the scroll bar of that axis runs along it.
    /// </summary>
    public (double Start, double End) Insets { get; set; }

    /// <summary>
    /// The part of the viewport's bottom the soft keyboard covers while a text field in the scroller is focused (DIPs; vertical
    /// scrollers only), so the content's end can be scrolled out from under the keyboard. It covers a bottom bar too: of it and
    /// the end of <see cref="ViewportInsets"/>, the larger counts.
    /// </summary>
    public double KeyboardInset { get; set; }

    /// <summary>
    /// The parts of the viewport the app says are covered by views drawn over the scroller (its bars; the owner's public
    /// <c>ViewportInsets</c>). Physical edges, as the safe area's: Left stays left in right-to-left layouts.
    /// </summary>
    public Thickness ViewportInsets { get; private set; }

    /// <summary>
    /// Sets <see cref="ViewportInsets"/>; the owner lays out again. The content moves with the inset at its start, so a scroller
    /// that is scrolled moves its offset by the change and what it shows stays in place; one at the start of its range stays
    /// there, with nothing covered.
    /// </summary>
    public void SetViewportInsets(Thickness value)
    {
        var previous = ViewportInsets;
        ViewportInsets = value;
        // Not laid out yet: nothing shows to keep in place.
        if (Bounds == Size.Zero)
            return;
        double dx = 0, dy = 0;
        // Exact: offsets are clamped to 0 at the start of the range.
        if (Vertical && Y > 0)
            dy = Math.Max(-Y, value.Top - previous.Top);
        if (Horizontal)
        {
            // Content is mirrored right to left: an inset on the right (the start) grows the extent and the content's distance
            // from it alike, so nothing moves, unless the scroller is at its start (the right end), where it stays.
            var left = value.Left - previous.Left;
            if (_rightToLeft)
                dx = Math.Max(-X, X >= MaxX - AtStartTolerance ? left + value.Right - previous.Right : left);
            else if (X > 0)
                dx = Math.Max(-X, left);
        }
        CorrectOffset(dx, dy);
    }

    /// <summary>How close to the right end a right-to-left horizontal scroller counts as at its start, in DIPs.</summary>
    private const double AtStartTolerance = 0.5;

    /// <summary>
    /// What covers the viewport on each physical edge: <see cref="ViewportInsets"/>, the owner's <see cref="Insets"/> along the
    /// scroll axis on top of them, and the keyboard, which covers a bottom bar rather than adds to it (a sticky footer keeps
    /// adding to it: it is laid out at the viewport's end whatever covers that).
    /// </summary>
    public Thickness Cover => CoverWith(KeyboardInset);

    /// <summary>
    /// <see cref="Cover"/> by views drawn in this surface, without the keyboard: what a native view hosted in the content must
    /// stay out of, as it would show over them (the keyboard shows over it).
    /// </summary>
    public Thickness DrawnCover => CoverWith(0);

    private Thickness CoverWith(double keyboard)
    {
        var (viewport, (start, end)) = (ViewportInsets, Insets);
        if (Vertical)
            return new Thickness(viewport.Left, viewport.Top + start, viewport.Right, Math.Max(viewport.Bottom, keyboard) + end);
        return _rightToLeft
            ? new Thickness(viewport.Left + end, viewport.Top, viewport.Right + start, viewport.Bottom)
            : new Thickness(viewport.Left + start, viewport.Top, viewport.Right + end, viewport.Bottom);
    }

    /// <summary>
    /// The <see cref="Cover"/> the content was last arranged inside. Until the arrange a change asks for, the content's frame
    /// still follows this one, while the offset already moved by the change (<see cref="SetViewportInsets"/>).
    /// </summary>
    public Thickness ArrangedCover { get; private set; }

    /// <summary>
    /// How far the coming arrange moves the content along one axis, in DIPs: what a frame read now is short of. The left side
    /// also right to left: mirrored content moves with what covers its end, as the extent grows by it.
    /// </summary>
    public double PendingCoverShift(bool horizontal)
    {
        var cover = Cover;
        return horizontal ? cover.Left - ArrangedCover.Left : cover.Top - ArrangedCover.Top;
    }

    /// <summary>
    /// <see cref="Cover"/> as the owner arranges content, before mirroring: Left is the side the content starts from, the right
    /// one in right-to-left layouts.
    /// </summary>
    public Thickness FlowCover
    {
        get
        {
            var cover = Cover;
            return _rightToLeft ? new Thickness(cover.Right, cover.Top, cover.Left, cover.Bottom) : cover;
        }
    }

    /// <summary>The uncovered band along the scroll axis, from <see cref="Cover"/>: the start and the end (the start on the right in right-to-left layouts).</summary>
    public (double Start, double End) EffectiveInsets
    {
        get
        {
            var cover = FlowCover;
            return Vertical ? (cover.Top, cover.Bottom) : (cover.Left, cover.Right);
        }
    }

    /// <summary>The size of the band <see cref="Cover"/> leaves uncovered in the viewport.</summary>
    public Size Band
    {
        get
        {
            var cover = Cover;
            return new Size(Math.Max(0, Viewport.Width - cover.HorizontalThickness), Math.Max(0, Viewport.Height - cover.VerticalThickness));
        }
    }

    /// <summary>What one page is along an axis: the uncovered band, or the viewport when everything is covered.</summary>
    public double PageLength(bool vertical)
    {
        var band = vertical ? Band.Height : Band.Width;
        return band > 0 ? band : vertical ? Viewport.Height : Viewport.Width;
    }

    /// <summary>
    /// The part of a page (<see cref="PageLength"/>) that shows between the edges of the drawn scrollers that clip this one; all of it when
    /// nothing does.
    /// </summary>
    public double ShownPageLength(bool vertical)
    {
        var length = PageLength(vertical);
        var isCovered = vertical ? Band.Height <= 0 : Band.Width <= 0;
        var start = (vertical ? 0 : ScrollportLeft) + (isCovered ? 0 : vertical ? Cover.Top : Cover.Left);
        var end = start + length;
        for (var host = SkUiSemantics.ScrollHostAround(owner, asDrawn: true); host is not null; host = SkUiSemantics.ScrollHostAround(host, asDrawn: true))
        {
            if (GetContentBounds(host, owner) is not { } bounds)
                continue;
            // Where the outer scroller's uncovered band is in this one's coordinates.
            var outer = host.Scroller;
            var from = vertical ? outer.Y + outer.Cover.Top - bounds.Top : outer.X + outer.ScrollportLeft + outer.Cover.Left - bounds.Left;
            start = Math.Max(start, from);
            end = Math.Min(end, from + (vertical ? outer.Band.Height : outer.Band.Width));
        }
        return end > start ? end - start : length;
    }

    /// <summary>The scroller's arranged size (scrollport and gutters).</summary>
    public Size Bounds { get; private set; }

    /// <summary>Left edge of the scrollport (a reserved gutter on the left in right-to-left layouts).</summary>
    public double ScrollportLeft { get; private set; }

    /// <summary>The scrollport in the scroller's local coordinates: where the content shows.</summary>
    public Rect Scrollport => new(ScrollportLeft, 0, Viewport.Width, Viewport.Height);

    /// <summary>The content's viewport: the scroller's arranged size minus reserved gutters (a running fling follows changes).</summary>
    public Size Viewport
    {
        get => _viewport;
        private set
        {
            _viewport = value;
            _fling?.SetLimits((float)MaxX, (float)MaxY);
        }
    }

    public double X { get; private set; }
    public double Y { get; private set; }
    public bool Horizontal => Orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both;
    public bool Vertical => Orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;
    public double MaxX => Horizontal ? Math.Max(0, Extent.Width - Viewport.Width) : 0;
    public double MaxY => Vertical ? Math.Max(0, Extent.Height - Viewport.Height) : 0;

    /// <summary>
    /// The offset that puts <paramref name="content"/> (a frame in the scrolled content, which starts right of a gutter on the left) in the
    /// middle of the scrollport, as near as the content scrolls without the room the soft keyboard adds at its end: the same wherever it is
    /// scrolled now.
    /// </summary>
    public Point OffsetToCenter(Rect content)
    {
        var keyboard = Cover.Bottom - DrawnCover.Bottom;
        return new Point(
            Math.Clamp(content.Center.X - Scrollport.Center.X, 0, MaxX),
            Math.Clamp(content.Center.Y - Viewport.Height / 2, 0, Vertical ? Math.Max(0, Extent.Height - keyboard - Viewport.Height) : 0));
    }

    public bool IsMotionRunning => _motion is not null;

    /// <summary>Scroll bar visibility per axis (MAUI's <c>HorizontalScrollBarVisibility</c> / <c>VerticalScrollBarVisibility</c>).</summary>
    public ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }

    /// <inheritdoc cref="HorizontalScrollBarVisibility" />
    public ScrollBarVisibility VerticalScrollBarVisibility { get; set; }

    /// <summary>The owner's overscroll setting (<see cref="SkUiOverscrollMode.Default"/>: the look's).</summary>
    public SkUiOverscrollMode Overscroll { get; set; }

    /// <summary>What this scroller does past its edges now: <see cref="Overscroll"/>, or the look's default.</summary>
    public SkUiOverscrollMode EffectiveOverscroll =>
        (Overscroll == SkUiOverscrollMode.Default ? SkUiLook.Current.DefaultOverscroll : Overscroll) is var mode
        && mode is SkUiOverscrollMode.Bounce or SkUiOverscrollMode.Stretch ? mode : SkUiOverscrollMode.None;

    /// <summary>Distance shown past the start (negative) or end (positive) of the horizontal axis, in DIPs.</summary>
    public double OverscrollX { get; private set; }

    /// <inheritdoc cref="OverscrollX" />
    public double OverscrollY { get; private set; }

    /// <summary>The content is shown past an edge (dragged, bouncing or springing back).</summary>
    public bool IsOverscrolled => OverscrollX != 0 || OverscrollY != 0;

    /// <summary>
    /// Raised when a drag ends with the content past an edge, before it springs back, once per edge (pull-to-refresh,
    /// <see cref="SkUiScrollView.PullReleased"/>); the distance is what was shown past the edge, in DIPs. Not raised for
    /// flings that overshoot.
    /// </summary>
    public event Action<SkUiScrollEdges, double>? PullReleased;

    /// <summary>Reports the end of a drag that left the content past its edges (<see cref="PullReleased"/>).</summary>
    public void NotifyPullReleased()
    {
        if (PullReleased is not { } released)
            return;
        if (OverscrollY != 0)
            released(OverscrollY < 0 ? SkUiScrollEdges.Top : SkUiScrollEdges.Bottom, Math.Abs(OverscrollY));
        if (OverscrollX != 0)
            released(OverscrollX < 0 ? SkUiScrollEdges.Left : SkUiScrollEdges.Right, Math.Abs(OverscrollX));
    }

    /// <summary>Raised when <see cref="OverscrollX"/> / <see cref="OverscrollY"/> change (e.g. to move native overlays with the content).</summary>
    public event Action? OverscrollChanged;

    private SkUiOverscrolledEventArgs? _overscrolledArgs;

    /// <summary>The overscroll now, in the instance this scroller reuses for its owner's <c>Overscrolled</c> event.</summary>
    public SkUiOverscrolledEventArgs OverscrolledArgs()
    {
        var args = _overscrolledArgs ??= new SkUiOverscrolledEventArgs();
        args.OverscrollX = OverscrollX;
        args.OverscrollY = OverscrollY;
        args.IsDragging = _dragging;
        return args;
    }

    private bool _dragging;
    private bool _moving;

    /// <summary>
    /// A page that a screen reader asks for now is not animated (<see cref="SkUiSemantics.ScrollPage"/>). A carousel still glides to its card.
    /// </summary>
    internal bool PagesAtOnce { get; set; }

    /// <summary>A drag or render-thread motion (fling, animated scroll) is in progress.</summary>
    public bool IsMoving => _moving;

    /// <summary>Raised when <see cref="IsMoving"/> changes (e.g. to freeze native overlays while scrolling).</summary>
    public event Action<bool>? MovingChanged;

    /// <summary>Set by the scroll gesture while a drag owns the pointer.</summary>
    public bool Dragging
    {
        get => _dragging;
        set
        {
            if (value && !_dragging)
            {
                DropPendingTarget(); // the user scrolls now: a request waiting for the layout no longer applies
                _dragOrigin = new Point(X, Y);
                _wheelOrigin = null;
            }
            var changed = value != _dragging;
            _dragging = value;
            UpdateMoving();
            if (changed)
                DraggingChanged?.Invoke(value);
        }
    }

    /// <summary>Raised when <see cref="Dragging"/> changes (a carousel's <c>IsDragging</c>).</summary>
    public event Action<bool>? DraggingChanged;

    /// <summary>The offset when the current (or last) drag started: a single-step snap moves one snap point from it.</summary>
    private Point _dragOrigin;

    private void UpdateMoving()
    {
        var moving = _dragging || _motion is not null;
        if (moving == _moving)
            return;
        _moving = moving;
        if (!moving)
            FadeBars();
        MovingChanged?.Invoke(moving);
        if (!moving)
            CameToRest?.Invoke();
    }

    /// <summary>Recognizer that turns drags into scrolling (created on first use).</summary>
    public SkUiScrollGestureRecognizer Gesture => _gesture ??= new SkUiScrollGestureRecognizer(this);
    private SkUiScrollGestureRecognizer? _gesture;

    public void SetOffset(double x, double y)
    {
        DropSettleTarget();
        ApplyOffset(x, y);
    }

    private void DropSettleTarget()
    {
        _settleTarget = null;
        _settleRequests++;
    }

    /// <summary><see cref="SetOffset"/> without dropping the settle target (the scroll that may arm it).</summary>
    private void ApplyOffset(double x, double y)
    {
        EnsureFinite(x, y);
        if (UpdateState(Math.Clamp(x, 0, MaxX), Math.Clamp(y, 0, MaxY)))
            invalidate(SkUiRenderDirty.Props);
    }

    private Point _corrected;

    /// <summary>
    /// The offset without the layout's corrections (<see cref="CorrectOffset"/>): the difference between two is how far what shows has moved,
    /// also when a looping strip went back to its middle in between.
    /// </summary>
    public Point Travelled => new(X - _corrected.X, Y - _corrected.Y);

    /// <summary>
    /// Moves the offset by a layout correction without showing a scroll (scroll anchoring): content before the viewport
    /// changed size by (<paramref name="dx"/>, <paramref name="dy"/>), so what the viewport shows stays in place. The extent
    /// grows by the same amount until the next measure. A fling, animated scroll or snap running on the render thread
    /// continues from the corrected offset (the correction reaches it with the frame that brings the new layout); a drag
    /// continues from it too, and its origin moves with it. Not clamped: the next arrange clamps.
    /// </summary>
    public void CorrectOffset(double dx, double dy)
    {
        if (!Horizontal) dx = 0;
        if (!Vertical) dy = 0;
        if (dx == 0 && dy == 0)
            return;
        Extent = new Size(Math.Max(0, Extent.Width + dx), Math.Max(0, Extent.Height + dy));
        X += dx;
        Y += dy;
        _corrected = new Point(_corrected.X + dx, _corrected.Y + dy);
        // The drag's origin moves too: a single-step snap goes one snap point from where the drag started in the content.
        _dragOrigin = new Point(_dragOrigin.X + dx, _dragOrigin.Y + dy);
        if (_wheelOrigin is { } wheelOrigin)
            _wheelOrigin = new Point(wheelOrigin.X + dx, wheelOrigin.Y + dy);
        if (_motion is { Target: not null })
        {
            // The render thread runs the motion: it is moved there, not stopped by an offset the UI sets. The offset the next
            // frame records is acknowledged exactly as it will be computed: far down a long list, a float holds a quarter of a
            // DIP or less, and committed + delta can round differently from the corrected offset, which would read as a change
            // the UI made and stop the motion.
            _motionShiftX += dx;
            _motionShiftY += dy;
            var state = owner.RenderState;
            state.PendingScrollShift += new SKPoint((float)dx, (float)dy);
            var props = SkUiRenderProps.Default;
            FillRenderProps(ref props);
            state.Acknowledge(SkUiRenderProperty.ChildrenOffsetX, props.ChildrenOffsetX);
            state.Acknowledge(SkUiRenderProperty.ChildrenOffsetY, props.ChildrenOffsetY);
        }
        else
        {
            // Not sent yet: it starts from the corrected offset the UI commits with it.
            _motion?.ShiftScrollTargets((float)dx, (float)dy);
            // The offset commits as set; the render node still hears it was a correction, not a scroll.
            owner.RenderState.PendingScrollCorrection += new SKPoint((float)dx, (float)dy);
        }
        invalidate(SkUiRenderDirty.Props);
        offsetChanged();
        SkUiSemantics.Invalidate(owner);
    }

    /// <summary>Re-clamps after a layout change (extent / viewport); fading scroll bars stay as they are.</summary>
    /// <param name="listeners">The descendants that follow the scroller: content that corrects the offset itself is left to it.</param>
    public void Clamp(List<ISkUiScrollListener>? listeners = null)
    {
        if (IsOverscrolled)
            TakeGrowth(listeners);
        _clampedWidth = ContentWidth;
        var (x, y) = ((float)X, (float)Y);
        var moved = UpdateState(Math.Clamp(X, 0, MaxX), Math.Clamp(Y, 0, MaxY), showScrollBars: false);
        if (moved)
            invalidate(SkUiRenderDirty.Props);
        if (_restoresRest && RestEdge.IsAlong(this))
        {
            _restoresRest = false;
            // A scroll the app started since then (one that waits for this layout too) wins, as over any hold.
            if (!_dragging && _settleTarget is null && (_motion is null or SkUiRenderOverscrollSettle) && IsAtEdge(RestEdge))
                SettleOverscroll(fromAnySide: true);
            return;
        }
        if (!moved)
            return;
        // The content shrank under a spring-back at its end: an offset set here ends it on the render thread, so it goes on from
        // the new end. Exact, as the render thread compares: reports are floats, and clamping one to the double end changes nothing there.
        if (_motion is SkUiRenderOverscrollSettle && IsOverscrolled && !_dragging && ((float)X != x || (float)Y != y))
            SettleOverscroll();
    }

    /// <summary>
    /// The width the content is arranged in (at least the viewport's), without what covers the right side: right to left that
    /// is before its start, and a change of it moves nothing (<see cref="SetViewportInsets"/>).
    /// </summary>
    private double ContentWidth => Math.Max(Extent.Width, Viewport.Width) - Cover.Right;

    /// <summary><see cref="ContentWidth"/> at the last <see cref="Clamp"/>: how much the content grew since (<see cref="TakeGrowth"/>).</summary>
    private double _clampedWidth;

    /// <summary>Scrolls by an offset delta; returns the part that could not be applied (for chaining to an outer scroller).</summary>
    public Point ScrollBy(double dx, double dy)
    {
        var nextX = Horizontal ? Math.Clamp(X + dx, 0, MaxX) : X;
        var nextY = Vertical ? Math.Clamp(Y + dy, 0, MaxY) : Y;
        var remainder = new Point(dx - (nextX - X), dy - (nextY - Y));
        SetOffset(nextX, nextY);
        return remainder;
    }

    /// <summary>Whether an offset change in this direction is possible.</summary>
    public bool CanScroll(double dx, double dy) =>
        (Horizontal && ((dx > 0 && X < MaxX) || (dx < 0 && X > 0)))
        || (Vertical && ((dy > 0 && Y < MaxY) || (dy < 0 && Y > 0)));

    /// <summary>
    /// Whether drags and the wheel scroll (default <c>true</c>); programmatic scrolls, the keyboard and screen readers always
    /// do (a carousel with swiping turned off).
    /// </summary>
    public bool IsUserScrollEnabled { get; set; } = true;

    /// <summary>
    /// Whether a drag along an axis this scroller drives stays with it, also at its edge (or when it cannot scroll): it claims the drag
    /// past the slop, so native ancestors give it up, and neither the drag's rest nor its fling goes to outer drawn scrollers; at the
    /// edge the drag pulls (overscroll) instead. Off (default): a scroller at its edge hands the drag over (nested scrolling). On for
    /// picker wheels. Mouse wheel and trackpad scrolling still chain outwards.
    /// </summary>
    internal bool KeepsDrags { get; set; }

    /// <summary>
    /// Whether a vertical step of a mouse wheel scrolls a horizontal-only scroller (default <c>true</c>: a row of cards). A tab view's
    /// do not take it: the page around them scrolls, also with the pointer over the tabs. Shift + wheel, a tilt wheel and a trackpad
    /// swipe across still scroll them.
    /// </summary>
    internal bool TakesWheelAcross { get; set; } = true;

    /// <summary>Steps of the owner's own for the keyboard and screen readers (a carousel's items); <c>null</c>: lines and pages.</summary>
    public ISkUiScrollStepper? Stepper { get; set; }

    /// <summary>Shows what takes focus inside, when set.</summary>
    public ISkUiScrollRevealer? Revealer { get; set; }

    /// <summary>Whether a press is stopping a running motion now (while <see cref="MovingChanged"/> tells of it): the finger holds the content.</summary>
    public bool IsCatching { get; private set; }

    /// <summary>
    /// The edge that can be pulled past also when the content does not overflow or overscroll is off (the owner's own
    /// pull-to-refresh): the pull is tracked in <see cref="OverscrollX"/> / <see cref="OverscrollY"/> and reported
    /// (<see cref="PullReleased"/>); the content moves only as <see cref="EffectiveOverscroll"/> draws it. By touch (and pen)
    /// drags, or by mouse drags too.
    /// </summary>
    public SkUiRefreshPull RefreshPull { get; set; }

    /// <summary>
    /// As <see cref="RefreshPull"/>, set by an enclosing <see cref="SkUiRefreshView"/> that pulls through this scroller; kept
    /// apart from the owner's own setting (a collection view's pull-to-refresh).
    /// </summary>
    public SkUiRefreshPull RefreshViewPull { get; set; }

    /// <summary>Which drags pull this scroller for an enclosing <see cref="SkUiRefreshView"/> (<see cref="RefreshViewPull"/>).</summary>
    public SkUiPullInput PullsForRefreshView => RefreshViewPull.Input;

    /// <summary>What drags this scroller now (or did last): set by the scroll gesture on each press.</summary>
    public SkUiPointerDevice DragDevice { get; set; }

    /// <summary>Whether a pull-to-refresh pull of <paramref name="input"/> is open to the device that drags now.</summary>
    public bool Allows(SkUiPullInput input) =>
        input == SkUiPullInput.TouchAndMouse || (input == SkUiPullInput.Touch && DragDevice != SkUiPointerDevice.Mouse);

    /// <summary>
    /// Edges the app lets drags pull past also when the content does not overflow or overscroll is off
    /// (<see cref="SkUiScrollView.PullEdges"/>), as <see cref="RefreshPull"/> does for its edge.
    /// </summary>
    public SkUiScrollEdges PullEdges { get; set; }

    /// <summary>Whether a drag in this direction may pull the content past an edge (the axis scrolls and overscroll is on, or the edge pulls).</summary>
    public bool CanOverscroll(double dx, double dy) =>
        (EffectiveOverscroll != SkUiOverscrollMode.None
            && ((dx != 0 && Horizontal && MaxX > 0) || (dy != 0 && Vertical && MaxY > 0)))
        || PullsAt(dx, dy);

    /// <summary>Whether the edge a drag in this direction leaves past pulls (<see cref="PullEdges"/> or a pull-to-refresh's edge), with the content at it.</summary>
    private bool PullsAt(double dx, double dy)
    {
        var edges = PullEdges;
        if (Allows(RefreshPull.Input))
            edges |= RefreshPull.Edge.ScrollEdge;
        if (Allows(RefreshViewPull.Input))
            edges |= RefreshViewPull.Edge.ScrollEdge;
        if (edges == SkUiScrollEdges.None)
            return false;
        return (Vertical && ((dy < 0 && Y <= 0 && edges.HasFlag(SkUiScrollEdges.Top)) || (dy > 0 && Y >= MaxY && edges.HasFlag(SkUiScrollEdges.Bottom))))
            || (Horizontal && ((dx < 0 && X <= 0 && edges.HasFlag(SkUiScrollEdges.Left)) || (dx > 0 && X >= MaxX && edges.HasFlag(SkUiScrollEdges.Right))));
    }

    /// <summary>
    /// A wheel or trackpad delta (positive towards the start of each axis). Each axis this scroller can move that way
    /// is used up; the rest is returned for outer scrollers. A vertical-only delta of a mouse wheel scrolls a
    /// horizontal-only scroller horizontally (<see cref="TakesWheelAcross"/>); one of a trackpad does not.
    /// </summary>
    public Point Wheel(double deltaX, double deltaY, bool isTrackpad = false)
    {
        var (mapped, dx, dy, useX, useY) = WheelAxes(deltaX, deltaY, isTrackpad);
        if (!useX && !useY)
            return new Point(deltaX, deltaY);
        var origin = _wheelOrigin;
        StopForNewScroll();
        DropPendingTarget();
        ClearOverscroll();
        _wheelOrigin = origin ?? new Point(X, Y);
        SetOffset(useX ? X + dx : X, useY ? Y + dy : Y);
        if (SnapPointsType != SnapPointsType.None || HasEndSnapRanges || CameToRest is not null)
            SnapAfterWheel();
        // An axis this scroller moved is used up, also when its edge cut the step short: the rest is not handed to the
        // outer scrollers, so a list reaching its end does not jerk the page with the same step (as browsers do); the
        // next wheel event chains outwards (GestureTests.WheelScrollsInnermostScrollerThatCanMove).
        return mapped ? Point.Zero : new Point(useX ? 0 : deltaX, useY ? 0 : deltaY);
    }

    /// <summary>Whether <see cref="Wheel"/> would use any of this delta now, without scrolling.</summary>
    public bool TakesWheel(double deltaX, double deltaY, bool isTrackpad = false)
    {
        var (_, _, _, useX, useY) = WheelAxes(deltaX, deltaY, isTrackpad);
        return useX || useY;
    }

    /// <summary>
    /// The fingers left the trackpad while scrolling: glides on with their velocity (DIPs per second; as <see cref="Wheel"/>'s
    /// deltas, positive towards the start), or settles on a snap point. Each axis this scroller can move that way is used up, also
    /// when it is too slow to move anything; the rest is returned for the outer scrollers.
    /// </summary>
    /// <param name="rest">The velocity left by the inner scrollers.</param>
    /// <param name="velocity">
    /// The fingers' velocity. A scroller that can only move across its main direction does not glide: fingers never move quite straight,
    /// and a vertical swipe over a carousel would turn its page.
    /// </param>
    /// <param name="mainAxisTaken">
    /// Whether something under the pointer can move in the main direction. If not, a scroller across it glides, unless it has snap points.
    /// </param>
    public Point WheelFling(Point rest, Point velocity, bool mainAxisTaken)
    {
        var (_, vx, vy, useX, useY) = WheelAxes(rest.X, rest.Y, isTrackpad: true);
        if (!useX && !useY)
            return rest;
        // A single-step snap goes one snap point from where the fingers started, as it does for a drag; from here when the glide
        // comes from an inner scroller that reached its end.
        var origin = _wheelOrigin ?? new Point(X, Y);
        _dragOrigin = new Point(useX ? WheelSnapOrigin(horizontal: true, origin.X, X, vx) : origin.X,
            useY ? WheelSnapOrigin(horizontal: false, origin.Y, Y, vy) : origin.Y);
        _wheelOrigin = null;
        if ((useX && useY) || useY == (Math.Abs(velocity.Y) >= Math.Abs(velocity.X)) || (!mainAxisTaken && SnapPointsType == SnapPointsType.None))
            StartFling(new Point(useX ? vx : 0, useY ? vy : 0));
        return new Point(useX ? 0 : rest.X, useY ? 0 : rest.Y);
    }

    /// <summary>
    /// Where a single-step snap after a trackpad scroll counts from: where the scroll started, but the current offset once it passed a
    /// snap point on the way to the nearest one (fingers on a trackpad can scroll through several items, a finger on the screen cannot),
    /// or when the fingers left moving back.
    /// </summary>
    private double WheelSnapOrigin(bool horizontal, double origin, double current, double velocity)
    {
        if (SnapPointsType != SnapPointsType.MandatorySingle || SnapTargetResolver is not null)
            return origin;
        if ((current - origin) * velocity < 0)
            return current;
        var viewport = horizontal ? Viewport.Width : Viewport.Height;
        var points = SnapOffsets(horizontal, Math.Min(origin, current) - viewport, Math.Max(origin, current) + viewport);
        if (points.Count == 0)
            return origin;
        var nearest = points[0];
        foreach (var point in points)
            if (Math.Abs(point - current) < Math.Abs(nearest - current))
                nearest = point;
        var (low, high) = (Math.Min(origin, nearest), Math.Max(origin, nearest));
        foreach (var point in points)
            if (point > low + 0.5 && point < high - 0.5)
                return current;
        return origin;
    }

    /// <summary>
    /// How a wheel delta maps onto this scroller: whether a vertical-only delta of a mouse wheel drives a horizontal-only scroller, the offset
    /// change per axis (positive towards the end), and the axes that can move that way.
    /// </summary>
    private (bool Mapped, double Dx, double Dy, bool UseX, bool UseY) WheelAxes(double deltaX, double deltaY, bool isTrackpad)
    {
        if (Orientation == ScrollOrientation.Neither || !IsUserScrollEnabled || (deltaX == 0 && deltaY == 0))
            return default;
        var mapped = TakesWheelAcross && !isTrackpad && Horizontal && !Vertical && deltaX == 0;
        var dx = mapped ? -deltaY : Horizontal ? -deltaX : 0;
        var dy = Vertical ? -deltaY : 0;
        return (mapped, dx, dy, dx != 0 && CanScroll(dx, 0), dy != 0 && CanScroll(0, dy));
    }

    /// <summary>How long wheel / trackpad input must pause before a scroller with snap points settles on one.</summary>
    internal static readonly TimeSpan WheelSnapDelay = TimeSpan.FromMilliseconds(150);

    private int _wheelVersion;

    /// <summary>The offset when the running wheel or trackpad scroll started, until it rests, glides or another motion or drag takes over.</summary>
    private Point? _wheelOrigin;

    /// <summary>
    /// Raised when the scroller comes to rest: a drag or render-thread motion ended (<see cref="MovingChanged"/> false), or
    /// wheel / trackpad scrolling paused (<see cref="WheelSnapDelay"/>), which never sets <see cref="IsMoving"/>.
    /// </summary>
    internal event Action? CameToRest;

    /// <summary>Wheel or trackpad scrolling paused: snap, and tell what follows the rest (scroll-direction reveals).</summary>
    internal void OnWheelRest()
    {
        _wheelOrigin = null;
        Snap(Point.Zero);
        CameToRest?.Invoke();
    }

    /// <summary>Settles on the nearest snap point once the wheel or trackpad stops (needs a UI dispatcher).</summary>
    private void SnapAfterWheel()
    {
        var version = ++_wheelVersion;
        Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()?.DispatchDelayed(WheelSnapDelay, () =>
        {
            if (version == _wheelVersion && !_moving)
                OnWheelRest();
        });
    }

    public IDisposable AnimateTo(double x, double y, TimeSpan duration)
    {
        StopForNewScroll();
        DropPendingTarget();
        EnsureFinite(x, y);
        ClearOverscroll();
        var motion = StartTween(x, y, duration, completion: null);
        return new MotionHandle(this, motion);
    }

    public Task ScrollToAsync(double x, double y, bool animated) => ScrollToAsync(x, y, animated, retarget: null);

    /// <summary><see cref="ScrollToAsync(double, double, bool)"/> for a request that <paramref name="waiting"/> stands for, if any.</summary>
    internal Task ScrollToAsync(double x, double y, bool animated, TaskCompletionSource? waiting) => ScrollToAsync(x, y, animated, retarget: null, waiting);

    /// <param name="x">Horizontal offset to scroll to.</param>
    /// <param name="y">Vertical offset to scroll to.</param>
    /// <param name="animated">Whether the scroll runs as a render-thread animation.</param>
    /// <param name="retarget">
    /// Where the target is once an animation completes: the layout may have moved it on the way (items measured, a virtual
    /// list's anchoring), so the scroll ends exactly there.
    /// </param>
    /// <param name="waiting">
    /// The task of a request that waited for the layout, finished by this scroll itself: forwarding another task's end goes
    /// through a pool thread, which can make what awaits it miss the frames that follow.
    /// </param>
    /// <param name="layoutPending">
    /// Whether the content asked for a layout that has not reached the owner yet (see
    /// <see cref="ScrollToTargetAsync(Func{Point}, bool, bool, Func{bool}, Func{bool}, Action{Task})"/>): with an unanimated target past the end, it is resolved again then.
    /// </param>
    private Task ScrollToAsync(double x, double y, bool animated, Func<Point>? retarget, TaskCompletionSource? waiting = null,
        Func<bool>? layoutPending = null)
    {
        StopForNewScroll();
        DropPendingTarget();
        ClearOverscroll();
        // Already there (a focused field kept above the keyboard each time its frame changes): no motion, which a press would
        // stop and take, losing the tap on what is under the finger.
        if (animated && IsAt(x, y))
            animated = false;
        if (!animated)
        {
            // Before SetOffset: the offset change can lay items out, whose scroll anchoring moves the offset again.
            var pastEnd = (Horizontal && x - MaxX > SettleTolerance) || (Vertical && y - MaxY > SettleTolerance);
            // The offset change raises Scrolled, whose handler may start a newer scroll: then this one no longer settles.
            var request = _settleRequests;
            ApplyOffset(x, y);
            // The target lies past the end of the last measure because the content grew when the target was resolved (a list
            // measuring its estimated last item): the extent follows with the layout that growth asked for, which resolves the
            // target again. Without a layout pending the target is past the end of the content, and nothing waits (a later,
            // unrelated layout must not move the offset).
            if (request == _settleRequests && pastEnd && retarget is not null && (IsLayoutPending || layoutPending?.Invoke() == true))
                _settleTarget = retarget;
            waiting?.TrySetResult();
            return waiting?.Task ?? Task.CompletedTask;
        }
        EnsureFinite(x, y);
        var completion = waiting ?? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _scrollCompletion = completion;
        StartTween(x, y, TimeSpan.FromMilliseconds(300), completion, retarget);
        return completion.Task;
    }

    /// <summary>
    /// Scrolls to an offset with a render-thread tween of <paramref name="transition"/>'s length and easing (a sheet moving to a
    /// detent); at once for a transition of no length. Completes when the motion ends, cancelled when another scroll or a drag takes over.
    /// </summary>
    internal Task ScrollToAsync(double x, double y, SkUiTransition transition)
    {
        if (transition.IsNone)
            return ScrollToAsync(x, y, animated: false);
        StopForNewScroll();
        DropPendingTarget();
        ClearOverscroll();
        EnsureFinite(x, y);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _scrollCompletion = completion;
        StartTween(x, y, transition.Duration, completion, easing: transition.Easing ?? Easing.Linear);
        return completion.Task;
    }

    /// <summary>
    /// Scrolls to the offset <paramref name="resolve"/> computes from the laid-out tree; before the scroller's first
    /// arrange the request waits for it (as MAUI's). A newer request, a content change or unloading cancels the task.
    /// </summary>
    public Task ScrollToTargetAsync(Func<Point> resolve, bool animated) => ScrollToTargetAsync(resolve, animated, afterLayout: false);

    /// <summary>
    /// <see cref="ScrollToTargetAsync(Func{Point}, bool)"/>; with <paramref name="afterLayout"/>, the request waits for the
    /// owner's next arrange also when it has been arranged before: content that just changed (a list's new last item) has
    /// its size only then. <paramref name="layoutPending"/> tells, after <paramref name="resolve"/> ran, whether the content
    /// asked for a layout that has not reached the owner yet (a list inside its own update batch): an unanimated target past
    /// the end of the range is then resolved again on the next arrange, as when the owner's measure is invalid.
    /// A waiting request stays over the arranges after which <paramref name="waits"/> is still <c>true</c>: what it scrolls to
    /// was not laid out in them (a hidden list in a shown scroller). The first such arrange completes the returned task, as what
    /// awaits it may be about to show the target, and the scroll will not animate; <paramref name="leftOut"/> gets the task the
    /// request goes on with.
    /// </summary>
    public Task ScrollToTargetAsync(Func<Point> resolve, bool animated, bool afterLayout, Func<bool>? layoutPending = null, Func<bool>? waits = null,
        Action<Task>? leftOut = null)
    {
        // Before the target is resolved: where the running motion stopped can bring in items, whose sizes move the target.
        StopForNewScroll();
        // Exact: a cover not arranged yet also waits, as neither the target's frame nor the extent follow it before the arrange.
        if (_arranged && !afterLayout && ArrangedCover == Cover)
        {
            var target = resolve();
            return ScrollToAsync(target.X, target.Y, animated, resolve, layoutPending: layoutPending);
        }
        DropPendingTarget();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingTarget = (resolve, animated, completion, layoutPending, waits, leftOut);
        return completion.Task;
    }

    /// <summary>The owner arranged its content: resolves a scroll request that waited for the layout.</summary>
    public void OnArranged()
    {
        _arranged = true;
        // A new request goes through StopForNewScroll, which drops the settle target: it never waits beside a pending target.
        if (_settleTarget is { } settle)
        {
            // Once (SetOffset drops it): a target still past the end now is past the end of the content.
            var settled = settle();
            // SetOffset drops it before raising Scrolled: a newer scroll a handler starts there stays.
            SetOffset(settled.X, settled.Y);
        }
        if (_pendingTarget is not { } pending)
            return;
        if (pending.Waits?.Invoke() == true)
        {
            if (pending.LeftOut is { } leftOut)
            {
                var request = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _pendingTarget = pending with { Animated = false, Completion = request, LeftOut = null };
                leftOut(request.Task);
                pending.Completion.TrySetResult();
            }
            return;
        }
        _pendingTarget = null;
        StopForNewScroll(); // before the target is resolved, as in ScrollToTargetAsync
        var target = pending.Resolve();
        _ = ScrollToAsync(target.X, target.Y, pending.Animated, pending.Resolve, pending.Completion, pending.LayoutPending);
    }

    /// <summary>Cancels the request of <paramref name="task"/> if it still waits for the layout (what it scrolls to left the owner).</summary>
    public void CancelWaiting(Task task)
    {
        if (ReferenceEquals(_pendingTarget?.Completion.Task, task))
            DropPendingTarget();
    }

    private void DropPendingTarget()
    {
        var pending = _pendingTarget;
        _pendingTarget = null;
        pending?.Completion.TrySetCanceled();
    }

    /// <summary>
    /// The offset that shows <paramref name="target"/> (in content coordinates) at <paramref name="position"/>, as MAUI's
    /// <c>ScrollView.GetScrollPositionForElement</c>: <see cref="ScrollToPosition.MakeVisible"/> keeps the offset when the
    /// target is fully visible and otherwise aligns its start or end (End when it begins after the viewport's start), so a
    /// target larger than the viewport moves even when part of it shows, exactly as MAUI 10's. Not clamped (scrolling clamps).
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="position">Where to show it.</param>
    /// <param name="tolerance">
    /// How far (DIPs) a <see cref="ScrollToPosition.MakeVisible"/> target may lie outside the viewport and still count as visible, or as
    /// beginning at its start: for bounds summed up from drawn offsets, which are floats.
    /// </param>
    public Point GetOffsetFor(Rect target, ScrollToPosition position, double tolerance = 0)
    {
        // The band the insets leave uncovered: offsets are computed in it and moved back by the start inset. An axis that
        // does not scroll has nothing to place (its insets only pad the content).
        var cover = Cover;
        var (top, bottom) = Vertical ? (cover.Top, cover.Bottom) : (0, 0);
        var (left, right) = Horizontal ? (cover.Left, cover.Right) : (0, 0);
        var width = Math.Max(0, Viewport.Width - left - right);
        var height = Math.Max(0, Viewport.Height - top - bottom);
        var x = target.X - left;
        var y = target.Y - top;
        if (position == ScrollToPosition.MakeVisible)
        {
            var visible = new Rect(X, Y, width, height);
            if (visible.Inflate(tolerance, tolerance).Contains(new Rect(x, y, target.Width, target.Height)))
                return new Point(X, Y);
            position = Orientation switch
            {
                ScrollOrientation.Vertical => y > visible.Y + tolerance ? ScrollToPosition.End : ScrollToPosition.Start,
                ScrollOrientation.Horizontal => x > visible.X + tolerance ? ScrollToPosition.End : ScrollToPosition.Start,
                _ => x > visible.X + tolerance || y > visible.Y + tolerance ? ScrollToPosition.End : ScrollToPosition.Start
            };
        }
        switch (position)
        {
            case ScrollToPosition.Center:
                x = x - width / 2 + target.Width / 2;
                y = y - height / 2 + target.Height / 2;
                break;
            case ScrollToPosition.End:
                x = x - width + target.Width;
                y = y - height + target.Height;
                break;
        }
        return new Point(x, y);
    }

    /// <summary>
    /// The bounds of <paramref name="target"/> in the children space of <paramref name="scroller"/> (its scroll content
    /// coordinates; nested scrollers' offsets included), or <c>null</c> when it is not a descendant. The target is a drawn
    /// node of either layer, or a MAUI element inside a hosted <see cref="SkUiMauiContentView"/>. Like MAUI, transforms
    /// are ignored.
    /// </summary>
    /// <param name="scroller">The scroller, or another node around the target.</param>
    /// <param name="target">The node or element.</param>
    /// <param name="asPlaced">
    /// Go on from an open sheet to the layout it is placed in (<see cref="PlacedParent"/>), which is what scrolling to it needs, and
    /// not to the overlay layer it is drawn on, where its place is the surface's.
    /// </param>
    public static Rect? GetContentBounds(ISkUiRenderable scroller, object target, bool asPlaced = false)
    {
        if (ReferenceEquals(target, scroller))
        {
            var own = GetProps(scroller);
            return new Rect(0, 0, own.Width, own.Height);
        }
        double x = 0, y = 0, width, height;
        var current = target;
        if (target is VisualElement { } element && target is not ISkUiRenderable)
        {
            width = element.Width;
            height = element.Height;
            // A MAUI element hosted inside a drawn node: its layout position up to that node.
            while (current is VisualElement hosted and not ISkUiRenderable)
            {
                x += hosted.X;
                y += hosted.Y;
                current = hosted.Parent;
            }
        }
        else if (target is ISkUiRenderable drawn)
        {
            var props = GetProps(drawn);
            width = props.Width;
            height = props.Height;
        }
        else
        {
            return null;
        }
        if (current is not ISkUiRenderable node)
            return null;
        while (!ReferenceEquals(node, scroller))
        {
            var parent = asPlaced ? PlacedParent(node) : node.RenderParent;
            if (parent is null)
                return null;
            if (node is SkUiView view && !ReferenceEquals(parent, node.RenderParent))
            {
                // Drawn elsewhere, its render props are its place there: its frame is the one in its layout.
                x += view.Frame.X;
                y += view.Frame.Y;
            }
            else
            {
                var props = GetProps(node);
                x += props.X;
                y += props.Y;
            }
            if (!ReferenceEquals(parent, scroller))
            {
                var parentProps = GetProps(parent);
                x -= parentProps.ChildrenOffsetX;
                y -= parentProps.ChildrenOffsetY;
            }
            node = parent;
        }
        return new Rect(x, y, Math.Max(0, width), Math.Max(0, height));
    }

    /// <summary>
    /// The node <paramref name="node"/> is placed in, which moves it as it scrolls: its drawn parent, but an open sheet's layout and not
    /// the overlay layer the sheet is drawn on.
    /// </summary>
    public static ISkUiRenderable? PlacedParent(ISkUiRenderable node) => node is SkUiView view ? view.SkiaParent : node.RenderParent;

    private static SkUiRenderProps GetProps(ISkUiRenderable node)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props;
    }

    /// <summary>Starts a render-thread fling with an offset velocity (DIPs / s); returns <c>false</c> when too slow.</summary>
    public bool StartFling(Point velocity)
    {
        var limit = SkUiGestureSettings.FlingMaximumVelocity;
        var vx = Horizontal ? Math.Clamp(velocity.X, -limit, limit) : 0;
        var vy = Vertical ? Math.Clamp(velocity.Y, -limit, limit) : 0;
        if (Math.Max(Math.Abs(vx), Math.Abs(vy)) < SkUiGestureSettings.FlingMinimumVelocity)
            return false;
        if (SnapPointsType != SnapPointsType.None)
            return Snap(new Point(vx, vy));
        // A fling that would stop inside a range that settles on its ends (a collapsing header half open) snaps instead.
        if (HasEndSnapRanges && StopsInsideEndSnapRange(vx, vy))
        {
            // Consumed even when already on the nearer end (Snap only sets the offset then): a free fling would stop inside.
            Snap(new Point(vx, vy));
            return true;
        }
        StopForNewScroll();
        var mode = EffectiveOverscroll;
        var bounce = mode != SkUiOverscrollMode.None;
        // A fling can only run past the edge it moves towards: a stretch scales about that edge.
        if (vx != 0) _stretchEndX = vx > 0;
        if (vy != 0) _stretchEndY = vy > 0;
        if (mode == SkUiOverscrollMode.Stretch)
            invalidate(SkUiRenderDirty.Props);
        SkUiRenderFling? fling = null;
        fling = new SkUiRenderFling((float)vx, (float)vy, (float)MaxX, (float)MaxY,
            bounce && MaxX > 0 ? (float)(Viewport.Width * FlingOverscrollFraction) : 0,
            bounce && MaxY > 0 ? (float)(Viewport.Height * FlingOverscrollFraction) : 0,
            mode, (float)Viewport.Width, (float)Viewport.Height,
            (x, y, overscrollX, overscrollY) => { if (ReferenceEquals(_motion, fling)) ApplyRenderScroll(x, y, overscrollX, overscrollY); })
        {
            Finished = (animation, _) => EndMotion(animation)
        };
        BeginMotion(fling);
        _fling = fling;
        UpdateMoving();
        SkUiRenderInvalidation.Enqueue(owner, fling);
        return true;
    }

    /// <summary>
    /// Stops the running render-thread motion where it shows now: the offset and overscroll of the last frame it moved are taken
    /// over here at once, also when that frame's report has not reached the UI thread (reports of a stopped motion are dropped).
    /// That raises <see cref="Scrolled"/>, whose handler may start a newer scroll, which goes on.
    /// </summary>
    public void StopMotion()
    {
        DropMotion(takeShown: true);
        UpdateMoving();
    }

    /// <summary>
    /// Stops the running motion for an owner that places its content anew (other items, another direction): the offset stays the
    /// one the UI had, which raises nothing, as what it would show is no longer laid out. The next frame sends it, or the one the
    /// owner sets, also when it is the same.
    /// </summary>
    internal void StopToPlace()
    {
        DropMotion(takeShown: false);
        UpdateMoving();
    }

    /// <summary><see cref="StopMotion"/> or <see cref="StopToPlace"/>, without telling listeners that the scroller stopped.</summary>
    private void DropMotion(bool takeShown)
    {
        DropSettleTarget();
        _scrollRequests++;
        _wheelOrigin = null;
        _scrollCompletion?.TrySetCanceled();
        _scrollCompletion = null;
        if (_motion is { } motion)
        {
            if (takeShown)
            {
                TakeShown(motion);
            }
            else
            {
                // Without waiting for a frame that moves it now: that one draws the content which goes, and the commit that brings
                // the new content brings its offset too.
                motion.Cancel();
                _motion = null;
                _fling = null;
                ResendOffset();
            }
        }
    }

    /// <summary>
    /// <see cref="StopMotion"/> for a scroll that starts now: a scroll that a handler starts as the motion stops comes before it,
    /// and stops too.
    /// </summary>
    internal void StopForNewScroll()
    {
        _newScrolls++;
        DropMotion(takeShown: true);
        if (_motion is not null)
            DropMotion(takeShown: true);
        DropSettleTarget();
        UpdateMoving();
    }

    /// <summary>
    /// Whether the offset the UI has is the motion's, so that a later frame of it is newer: not one the UI set meanwhile (a layout
    /// that clamped it), nor one of a node that was reset since, which is drawn from what the UI has.
    /// </summary>
    private bool FollowsMotion(SkUiRenderAnimation motion)
    {
        var state = owner.RenderState;
        if (motion.SupersededByUi || !ReferenceEquals(motion.Target, state.Node))
            return false;
        var props = SkUiRenderProps.Default;
        FillRenderProps(ref props);
        // Exact, as the recorder compares: any difference is an offset the UI set, which the next frame sends.
        return props.ChildrenOffsetX == state.Committed.ChildrenOffsetX && props.ChildrenOffsetY == state.Committed.ChildrenOffsetY;
    }

    /// <summary>
    /// Cancels the scroller's motion and applies the last frame it moved, as its report would. An offset the UI set meanwhile
    /// (a layout that clamped it) is newer, and stays. A handler of the offset change may have started another motion, which goes on.
    /// </summary>
    private void TakeShown(SkUiRenderAnimation motion)
    {
        var follows = FollowsMotion(motion);
        if (motion.CancelAtShown(out var shown))
        {
            if (follows)
                motion.DeliverReport(shown);
            else
                ResendOffset(); // with the overscroll the UI has, which can be a frame older than the one shown
        }
        if (!ReferenceEquals(_motion, motion))
            return;
        // Before the offset is brought into the range: a correction that a list makes then belongs to that offset, not to the motion.
        _motion = null;
        _fling = null;
        MatchShown(motion);
    }

    /// <summary>Content replaced: stop and return to the origin.</summary>
    public void Reset()
    {
        StopToPlace();
        DropPendingTarget();
        Gesture.Cancel();
        ClearOverscroll();
        X = Y = 0;
        Extent = Size.Zero;
    }

    #region Snap points

    /// <summary>
    /// Whether drags, flings and wheel scrolling end on a snap point (MAUI's <see cref="Microsoft.Maui.Controls.SnapPointsType"/>):
    /// <c>Mandatory</c> on the one nearest to where the motion would stop, <c>MandatorySingle</c> one snap point from where
    /// the drag started.
    /// </summary>
    public SnapPointsType SnapPointsType { get; set; }

    /// <summary>Which edge (or the center) of a content child lines up with the viewport's at a snap point.</summary>
    public SnapPointsAlignment SnapPointsAlignment { get; set; }

    /// <summary>
    /// Settles on a snap point with a render-thread spring that starts at <paramref name="velocity"/> (offset DIPs / s):
    /// the nearest to where a fling would stop, or (single) the next one from the drag's start in its direction. Returns
    /// <c>false</c> without snap points or when already on the target.
    /// </summary>
    public bool Snap(Point velocity)
    {
        if (SnapPointsType == SnapPointsType.None && !HasEndSnapRanges)
            return false;
        var x = Horizontal && MaxX > 0 ? SnapTarget(horizontal: true, X, velocity.X, _dragOrigin.X) : X;
        var y = Vertical && MaxY > 0 ? SnapTarget(horizontal: false, Y, velocity.Y, _dragOrigin.Y) : Y;
        if (Math.Abs(x - X) < 0.5 && Math.Abs(y - Y) < 0.5)
        {
            SetOffset(x, y);
            return false;
        }
        StopForNewScroll();
        SkUiRenderScrollSpring? spring = null;
        spring = new SkUiRenderScrollSpring((float)x, (float)y, Horizontal ? (float)velocity.X : 0, Vertical ? (float)velocity.Y : 0,
            (float)MaxX, (float)MaxY,
            (reportedX, reportedY) => { if (ReferenceEquals(_motion, spring)) ApplyRenderScroll(reportedX, reportedY, 0, 0); })
        {
            Finished = (animation, _) => EndMotion(animation)
        };
        BeginMotion(spring);
        UpdateMoving();
        SkUiRenderInvalidation.Enqueue(owner, spring);
        SnapStarted?.Invoke(new Point(x, y));
        return true;
    }

    private double SnapTarget(bool horizontal, double current, double velocity, double origin)
    {
        // Where a fling with this velocity would stop (the decay's total travel).
        var projected = current + velocity * SkUiRenderFling.TotalTravelPerVelocity;
        if (SnapPointsType == SnapPointsType.None)
            return OutsideEndSnapRanges(horizontal, Math.Clamp(projected, 0, horizontal ? MaxX : MaxY), current);
        return OutsideEndSnapRanges(horizontal, SnapPointTarget(horizontal, current, velocity, origin, projected), current);
    }

    /// <summary>
    /// Where a drag or fling released at an offset comes to rest, in place of the nearest snap point (a sheet's detents): the axis
    /// (<c>true</c>: horizontal), the offset, the velocity (offset DIPs per second) and the drag's origin give the offset to settle on.
    /// </summary>
    internal Func<bool, double, double, double, double>? SnapTargetResolver { get; set; }

    /// <summary>
    /// Raised when a release (or a wheel pause) starts the spring to a snap point, with the offset it settles on: what will show is
    /// known now, while <see cref="MovingChanged"/> turns false only once the spring's tail has run out (a pager selects its page here).
    /// </summary>
    internal event Action<Point>? SnapStarted;

    private double SnapPointTarget(bool horizontal, double current, double velocity, double origin, double projected)
    {
        if (SnapTargetResolver is { } resolver)
            return resolver(horizontal, current, velocity, origin);
        // The snap points the motion can reach, with a viewport of room on either side (a virtual carousel lists only those).
        var viewport = horizontal ? Viewport.Width : Viewport.Height;
        var points = SnapOffsets(horizontal,
            Math.Min(current, Math.Min(projected, origin)) - viewport, Math.Max(current, Math.Max(projected, origin)) + viewport);
        if (points.Count == 0)
            return current;
        if (SnapPointsType == SnapPointsType.MandatorySingle && Math.Abs(velocity) >= SkUiGestureSettings.FlingMinimumVelocity)
        {
            if (velocity > 0)
            {
                foreach (var point in points)
                    if (point > origin + 0.5)
                        return point;
                return points[^1];
            }
            for (var index = points.Count - 1; index >= 0; index--)
                if (points[index] < origin - 0.5)
                    return points[index];
            return points[0];
        }
        var target = SnapPointsType == SnapPointsType.MandatorySingle ? current : projected;
        var nearest = points[0];
        foreach (var point in points)
            if (Math.Abs(point - target) < Math.Abs(nearest - target))
                nearest = point;
        return nearest;
    }

    /// <summary>
    /// What the bar along the vertical (or horizontal) axis maps: the content directly inside the scroller says, when it
    /// is an <see cref="ISkUiScrollBarSource"/> (a virtual list that loops or loads more); a feed one level down (under a
    /// header in a stack) holds the thumb's length too, while a loop counts only alone in its scroller. Otherwise the extent.
    /// </summary>
    internal SkUiScrollBarMapping ScrollBarMapping(bool vertical)
    {
        var children = _barMappingChildren ??= [];
        children.Clear();
        owner.GetRenderChildren(children);
        var content = children.FirstOrDefault(static child => child is not SkUiCoreScrollBar);
        children.Clear();
        if (content is ISkUiScrollBarSource source)
            return source.GetScrollBarMapping(vertical);
        if (content is null)
            return default;
        content.GetRenderChildren(children);
        SkUiScrollBarMapping mapping = default;
        foreach (var child in children)
        {
            if (child is ISkUiScrollBarSource { } inner && inner.GetScrollBarMapping(vertical) is { HoldsThumbLength: true } feed)
            {
                mapping = feed;
                break;
            }
        }
        children.Clear();
        return mapping;
    }

    private List<ISkUiRenderable>? _barMappingChildren;

    /// <summary>
    /// The snap offsets along one axis, sorted: each child of the content (or the content itself, without children) aligned
    /// to the uncovered band by <see cref="SnapPointsAlignment"/>, clamped to the scroll range. Content that knows its snap points
    /// (<see cref="ISkUiSnapPointSource"/>) lists those between <paramref name="from"/> and <paramref name="to"/>.
    /// </summary>
    internal List<double> SnapOffsets(bool horizontal, double from = double.NegativeInfinity, double to = double.PositiveInfinity)
    {
        var points = new List<double>();
        var children = new List<ISkUiRenderable>();
        owner.GetRenderChildren(children);
        var content = children.FirstOrDefault(child => child is not SkUiCoreScrollBar);
        if (content is null)
            return points;
        var max = horizontal ? MaxX : MaxY;
        if (content is ISkUiSnapPointSource source)
        {
            source.GetSnapOffsets(horizontal, Math.Max(0, from), Math.Min(max, to), points);
            for (var index = 0; index < points.Count; index++)
                points[index] = Math.Clamp(points[index], 0, max);
            points.Sort();
            RemoveDuplicates(points);
            return points;
        }
        var contentProps = GetProps(content);
        var items = new List<ISkUiRenderable>();
        content.GetRenderChildren(items);
        if (items.Count == 0)
            items.Add(content);
        var cover = Cover;
        var (low, high) = horizontal ? (cover.Left, cover.Right) : (cover.Top, cover.Bottom);
        var band = Math.Max(0, (horizontal ? Viewport.Width : Viewport.Height) - low - high);
        foreach (var item in items)
        {
            var props = GetProps(item);
            if (!props.IsVisible || (horizontal ? props.Width : props.Height) <= 0)
                continue;
            var start = ReferenceEquals(item, content) ? low : horizontal ? contentProps.X + props.X : contentProps.Y + props.Y;
            var size = horizontal ? props.Width : props.Height;
            var offset = SnapPointsAlignment switch
            {
                SnapPointsAlignment.Center => start + size / 2 - low - band / 2,
                SnapPointsAlignment.End => start + size - low - band,
                _ => start - low
            };
            points.Add(Math.Clamp(offset, 0, max));
        }
        points.Sort();
        RemoveDuplicates(points);
        return points;
    }

    private List<EndSnapRange>? _endSnapRanges;

    /// <summary>A range of offsets a motion never comes to rest strictly inside (<see cref="SetEndSnapRanges"/>).</summary>
    internal readonly record struct EndSnapRange(object Owner, bool Horizontal, double Start, double End);

    /// <summary>Whether some range settles on its ends (<see cref="SetEndSnapRanges"/>).</summary>
    internal bool HasEndSnapRanges => _endSnapRanges is { Count: > 0 };

    /// <summary>
    /// Replaces <paramref name="owner"/>'s ranges of offsets that settle on their ends (a scroll effect's
    /// <see cref="SkUiScrollEffect.SnapsToEnds"/>): a drag, fling or wheel scroll that would come to rest strictly inside one
    /// ends on its nearer end instead, with or without snap points; programmatic scrolls are left alone. Overlapping ranges
    /// act as one; a range under 1 DIP, or one that lies outside the scroll range once clamped to it, does nothing. Empty:
    /// none.
    /// </summary>
    internal void SetEndSnapRanges(object owner, IEnumerable<(bool Horizontal, double Start, double End)> ranges)
    {
        _endSnapRanges?.RemoveAll(range => ReferenceEquals(range.Owner, owner));
        foreach (var (horizontal, start, end) in ranges)
            (_endSnapRanges ??= []).Add(new EndSnapRange(owner, horizontal, Math.Min(start, end), Math.Max(start, end)));
    }

    /// <summary>Whether a fling with this velocity would come to rest strictly inside a range that settles on its ends.</summary>
    private bool StopsInsideEndSnapRange(double vx, double vy)
    {
        var x = Math.Clamp(X + vx * SkUiRenderFling.TotalTravelPerVelocity, 0, MaxX);
        var y = Math.Clamp(Y + vy * SkUiRenderFling.TotalTravelPerVelocity, 0, MaxY);
        // Exact: the helper returns its input unchanged when no range moves it.
        return (Horizontal && OutsideEndSnapRanges(horizontal: true, x, X) != x) || (Vertical && OutsideEndSnapRanges(horizontal: false, y, Y) != y);
    }

    /// <summary>
    /// <paramref name="target"/>, or the nearer end of a range that settles on its ends when the target is strictly inside one
    /// (the part of it within the scroll range; nearer to <paramref name="target"/>, ties toward <paramref name="current"/>).
    /// </summary>
    private double OutsideEndSnapRanges(bool horizontal, double target, double current)
    {
        if (_endSnapRanges is not { Count: > 0 } ranges)
            return target;
        var max = horizontal ? MaxX : MaxY;
        double start = 0, end = 0;
        var found = false;
        foreach (var range in ranges)
        {
            if (range.Horizontal != horizontal)
                continue;
            var low = Math.Clamp(range.Start, 0, max);
            var high = Math.Clamp(range.End, 0, max);
            if (high - low < 1 || target <= low + 0.5 || target >= high - 0.5)
                continue;
            (start, end, found) = (low, high, true);
            break;
        }
        if (!found)
            return target;
        // Overlapping ranges act as one (the order effects were added in does not matter): grow to every range that
        // overlaps, so the end chosen is not inside another one.
        for (var grown = true; grown;)
        {
            grown = false;
            foreach (var range in ranges)
            {
                if (range.Horizontal != horizontal)
                    continue;
                var low = Math.Clamp(range.Start, 0, max);
                var high = Math.Clamp(range.End, 0, max);
                if (high - low < 1 || high <= start || low >= end || (low >= start && high <= end))
                    continue;
                (start, end, grown) = (Math.Min(start, low), Math.Max(end, high), true);
            }
        }
        var toStart = target - start;
        var toEnd = end - target;
        // Exact: an exact tie is the case that falls back to the side the motion came from.
        return toStart < toEnd || (toStart == toEnd && current <= target) ? start : end;
    }

    /// <summary>Drops snap points less than half a DIP after the previous one (sorted points).</summary>
    private static void RemoveDuplicates(List<double> points)
    {
        for (var index = points.Count - 1; index > 0; index--)
            if (points[index] - points[index - 1] < 0.5)
                points.RemoveAt(index);
    }

    #endregion

    #region Overscroll

    /// <summary>
    /// Takes back overscroll first when a drag moves towards the content again; returns the part of the delta left for
    /// scrolling.
    /// </summary>
    public Point Unpull(double dx, double dy)
    {
        if (_pullX == 0 && _pullY == 0)
            return new Point(dx, dy);
        dx = Unpull(ref _pullX, dx);
        dy = Unpull(ref _pullY, dy);
        ApplyPull();
        return new Point(dx, dy);
    }

    private static double Unpull(ref double pull, double delta)
    {
        if ((pull < 0 && delta > 0) || (pull > 0 && delta < 0))
        {
            var next = pull < 0 ? Math.Min(0, pull + delta) : Math.Max(0, pull + delta);
            delta -= next - pull;
            pull = next;
        }
        return delta;
    }

    /// <summary>Pulls the content past its edges by the part of a drag no scroller could use (on axes that overscroll).</summary>
    public void Pull(double dx, double dy)
    {
        if (dx != 0 && CanOverscroll(dx, 0))
            _pullX += dx;
        if (dy != 0 && CanOverscroll(0, dy))
            _pullY += dy;
        ApplyPull();
    }

    private void ApplyPull()
    {
        if (_pullX != 0) _stretchEndX = _pullX > 0;
        if (_pullY != 0) _stretchEndY = _pullY > 0;
        SetOverscroll(SkUiOverscroll.RubberBand(_pullX, Viewport.Width), SkUiOverscroll.RubberBand(_pullY, Viewport.Height));
    }

    /// <summary>
    /// How far past <see cref="RestEdge"/> the content rests while it is not dragged (an inline pull-to-refresh while
    /// refreshing, DIPs): spring-backs at that edge settle there instead of at the edge, and a drag takes the rest back first.
    /// 0: none.
    /// </summary>
    public double EdgeRest { get; private set; }

    /// <summary>The edge of <see cref="EdgeRest"/>.</summary>
    public SkUiPullEdge RestEdge { get; private set; }

    /// <summary>
    /// How far from the far end of an axis (bottom, right) the offset still counts as at it, in DIPs: render-thread floats
    /// report the end a little off. The near end is exactly 0.
    /// </summary>
    private const double FarEdgeTolerance = 0.5;

    /// <summary>Whether the content is scrolled all the way to <paramref name="edge"/>, so a drag there pulls it.</summary>
    public bool IsAtEdge(SkUiPullEdge edge) => IsAtEdge(edge, X, Y);

    private bool IsAtEdge(SkUiPullEdge edge, double x, double y) => edge.Edge switch
    {
        SkUiRefreshEdge.Bottom => y >= MaxY - FarEdgeTolerance,
        SkUiRefreshEdge.Left => x <= 0,
        SkUiRefreshEdge.Right => x >= MaxX - FarEdgeTolerance,
        _ => y <= 0
    };

    /// <summary>Whether the running scroll shows the content away from <paramref name="edge"/> already, also when the UI has not heard of it.</summary>
    private bool ScrollsAwayFrom(SkUiPullEdge edge) =>
        _motion is { } motion and not SkUiRenderOverscrollSettle && FollowsMotion(motion) && motion.TryGetShown(out var shown)
        && !IsAtEdge(edge, shown.X + _motionShiftX, shown.Y + _motionShiftY);

    /// <summary>Where the overscroll settles now: <see cref="EdgeRest"/> past its edge while the content is there, else the edges.</summary>
    /// <param name="fromAnySide">Also while the content shows past the opposite edge (content that fits, when the edge changes).</param>
    private Point Rest(bool fromAnySide)
    {
        if (EdgeRest <= 0 || !RestEdge.IsAlong(this) || !IsAtEdge(RestEdge) || (!fromAnySide && RestEdge.GapOf(this) < 0))
            return Point.Zero;
        var rest = RestEdge.Sign * EdgeRest;
        return RestEdge.IsHorizontal ? new Point(rest, 0) : new Point(0, rest);
    }

    /// <summary>
    /// How far the content still goes back by itself from where it shows past an edge: all of a pull, or the part past where
    /// <see cref="EdgeRest"/> holds it (the other way round while it is still on its way out to there). Zero while it rests,
    /// and in the modes that do not move the content past its edge.
    /// </summary>
    public Point PullToGo
    {
        get
        {
            if (EffectiveOverscroll != SkUiOverscrollMode.Bounce)
                return Point.Zero;
            var rest = _motion switch
            {
                SkUiRenderOverscrollSettle settle => settle.Rest,
                // Dragged, or resting. Without a pull nothing takes the content to the rest (a wheel step dropped the overscroll).
                null when IsOverscrolled => Rest(fromAnySide: false),
                // A fling's own bounce ends at the edge, also at one that a refresh holds.
                _ => Point.Zero
            };
            return new Point(OverscrollX - rest.X, OverscrollY - rest.Y);
        }
    }

    /// <summary>
    /// Sets <see cref="EdgeRest"/> past <paramref name="edge"/> (0: none); with the content at that edge and not dragged it
    /// springs to the new rest on the render thread.
    /// </summary>
    public void SetEdgeRest(SkUiPullEdge edge, double rest)
    {
        rest = Math.Max(0, rest);
        // Another edge: the content goes back from the old one first.
        if (EdgeRest > 0 && rest > 0 && edge != RestEdge)
            SetEdgeRest(RestEdge, 0);
        // Exact: an unchanged rest keeps what runs.
        if (EdgeRest == rest)
            return;
        EdgeRest = rest;
        if (rest > 0)
            RestEdge = edge;
        // Dragged: the release settles. Scrolled into the content: nothing shows at the edge until it comes back.
        if (_dragging || !RestEdge.IsAlong(this) || (!IsAtEdge(RestEdge) && RestEdge.GapOf(this) <= 0) || ScrollsAwayFrom(RestEdge))
            return;
        SettleOverscroll(fromAnySide: true);
    }

    /// <summary>
    /// The content grew (or the viewport shrank) while it shows past the end of the content for a pull-to-refresh: dragged,
    /// resting there while it refreshes, or springing back. What shows stays where it is: the offset takes over the gap, as
    /// far as the growth fills it. A refresh at the bottom of a chat that loads messages does not jump when it ends. The
    /// start of the content is left alone (it springs back to the edge, as a feed pulled at its top). Only a bounce: the other
    /// modes do not move the content past its edge.
    /// </summary>
    private void TakeGrowth(List<ISkUiScrollListener>? listeners)
    {
        // A fling follows the new limits itself.
        if (_fling is not null || EffectiveOverscroll != SkUiOverscrollMode.Bounce)
            return;
        var (x, dx, dy) = Growth(listeners);
        if (dx == 0 && dy == 0)
            return;
        var scrolls = _newScrolls;
        if (_motion is not null)
        {
            // The spring-back may show less than the UI knew of: the offset takes over what shows.
            DropMotion(takeShown: true);
            (x, dx, dy) = Growth(listeners); // nothing when a handler scrolled: that drops the overscroll
        }
        // All of it before listeners hear of any: a handler that scrolls or ends the refresh goes on from what shows.
        OverscrollX -= dx;
        OverscrollY -= dy;
        _pullX = SkUiOverscroll.InverseRubberBand(OverscrollX, Viewport.Width);
        _pullY = SkUiOverscroll.InverseRubberBand(OverscrollY, Viewport.Height);
        invalidate(SkUiRenderDirty.Props);
        UpdateState((dx == 0 ? X : x) + dx, Y + dy, showScrollBars: false);
        if (dx != 0 || dy != 0)
        {
            OnScrolled();
            OverscrollChanged?.Invoke();
        }
        // A handler that ended the refresh on the way can have started this one before the offset took the growth over.
        if (_motion is SkUiRenderOverscrollSettle)
            DropMotion(takeShown: true);
        // A scroll that a handler started is newer, also one that ended at once: it dropped the overscroll. One that waits for
        // this layout has not yet.
        if (!_dragging && _motion is null && (scrolls == _newScrolls || IsOverscrolled))
            SettleOverscroll();
        UpdateMoving();
    }

    /// <summary>How far the content grew into what shows past its end (<see cref="TakeGrowth"/>), from the horizontal offset <c>X</c>.</summary>
    private (double X, double Dx, double Dy) Growth(List<ISkUiScrollListener>? listeners)
    {
        var bottom = new SkUiPullEdge(SkUiRefreshEdge.Bottom);
        var end = new SkUiPullEdge(_rightToLeft ? SkUiRefreshEdge.Left : SkUiRefreshEdge.Right);
        var dy = Vertical && PullsForRefresh(bottom) ? Math.Min(OverscrollY, MaxY - Y) : 0;
        // Right to left the content grows at its left end, so the offset of what shows grows as much. A virtual list corrected
        // it already (or did not, for items added at its start, where nothing moves). Other content is still at 0 here; where it
        // grew is not known, so it counts as grown at its end, where a refresh at this edge adds.
        var x = _rightToLeft && X <= 0 && !CorrectsOffset(listeners) ? Math.Clamp(ContentWidth - _clampedWidth, 0, MaxX) : X;
        var dx = !Horizontal || !PullsForRefresh(end) ? 0 : _rightToLeft ? Math.Min(-OverscrollX, x) : Math.Min(OverscrollX, MaxX - X);
        dx = dx > FarEdgeTolerance ? dx * end.Sign : 0;
        dy = dy > FarEdgeTolerance ? dy : 0;
        return (x, dx, dy);
    }

    private static bool CorrectsOffset(List<ISkUiScrollListener>? listeners)
    {
        if (listeners is not null)
            foreach (var listener in listeners)
                if (listener.CorrectsOffset(horizontal: true))
                    return true;
        return false;
    }

    /// <summary>Whether a pull-to-refresh pulls <paramref name="edge"/>, or holds the content past it.</summary>
    private bool PullsForRefresh(SkUiPullEdge edge) =>
        (EdgeRest > 0 && RestEdge == edge)
        || (RefreshPull.Input != SkUiPullInput.None && RefreshPull.Edge == edge)
        || (RefreshViewPull.Input != SkUiPullInput.None && RefreshViewPull.Edge == edge);

    /// <summary>
    /// Springs back from overscroll on the render thread (a drag released past an edge), to the edge or to
    /// <see cref="EdgeRest"/>; returns <c>false</c> when the content is not past an edge (and does not rest past one). A scroll
    /// that a <see cref="Scrolled"/> handler starts as the running motion stops goes on instead (<c>true</c>).
    /// </summary>
    public bool SettleOverscroll() => SettleOverscroll(fromAnySide: false);

    private bool SettleOverscroll(bool fromAnySide)
    {
        _pullX = _pullY = 0;
        if (IsSettled(out var rest))
            return rest != Point.Zero;
        DropMotion(takeShown: true);
        // A scroll that a handler started as the motion stopped is newer, and has dropped the overscroll.
        if (_motion is not null)
            return true;
        // Again: the motion can have left the edge, or come to rest there, in a frame the UI had not heard of.
        _pullX = _pullY = 0;
        if (IsSettled(out rest))
        {
            UpdateMoving();
            return rest != Point.Zero;
        }
        SkUiRenderOverscrollSettle? settle = null;
        settle = new SkUiRenderOverscrollSettle((float)X, (float)Y, (float)OverscrollX, (float)OverscrollY, EffectiveOverscroll,
            (float)Viewport.Width, (float)Viewport.Height,
            (x, y) => { if (ReferenceEquals(_motion, settle)) ApplyRenderScroll((float)(X - _motionShiftX), (float)(Y - _motionShiftY), x, y); },
            (float)rest.X, (float)rest.Y)
        {
            Finished = (animation, _) => EndMotion(animation)
        };
        BeginMotion(settle);
        UpdateMoving();
        SkUiRenderInvalidation.Enqueue(owner, settle);
        return true;

        bool IsSettled(out Point at)
        {
            at = Rest(fromAnySide);
            if (OverscrollX != at.X || OverscrollY != at.Y)
                return false;
            // Resting already (or nothing past an edge): a later drag takes the rest back first.
            _pullX = SkUiOverscroll.InverseRubberBand(OverscrollX, Viewport.Width);
            _pullY = SkUiOverscroll.InverseRubberBand(OverscrollY, Viewport.Height);
            return true;
        }
    }

    /// <summary>
    /// A press caught a running motion (a fling, a spring-back): it stops, and the overscroll shown becomes the drag's pull,
    /// so the drag takes it back first. A spring-back that has not reported a frame yet still shows where it started (it
    /// cleared the pull when it began).
    /// </summary>
    public void CatchMotion()
    {
        IsCatching = true;
        try { StopMotion(); }
        finally { IsCatching = false; }
        _pullX = SkUiOverscroll.InverseRubberBand(OverscrollX, Viewport.Width);
        _pullY = SkUiOverscroll.InverseRubberBand(OverscrollY, Viewport.Height);
    }

    /// <summary>Drops any overscroll at once (wheel, programmatic scrolls, unloading).</summary>
    public void ClearOverscroll()
    {
        _pullX = _pullY = 0;
        SetOverscroll(0, 0);
    }

    private void SetOverscroll(double x, double y)
    {
        if (x == OverscrollX && y == OverscrollY)
            return;
        OverscrollX = x;
        OverscrollY = y;
        invalidate(SkUiRenderDirty.Props);
        OnScrolled();
        OverscrollChanged?.Invoke();
    }

    #endregion

    #region Render properties and scroll bars

    private bool _stretchEndX, _stretchEndY;
    private SkUiCoreScrollBar? _verticalBar, _horizontalBar;

    /// <summary>The children offset the UI side shows: the scroll offset, plus a bounce past the edges.</summary>
    public SKPoint ChildrenOffset => EffectiveOverscroll == SkUiOverscrollMode.Bounce
        ? new SKPoint((float)(X + OverscrollX), (float)(Y + OverscrollY))
        : new SKPoint((float)X, (float)Y);

    /// <summary>
    /// The offset scroll links follow (UI side): the scroll offset with the overscroll shown, bounced or stretched (negative
    /// past the start, beyond the range past the end), as the compositor reads it (<see cref="SkUiRenderProps.ScrollLinkInputX"/>).
    /// A pull that is not shown (pull to refresh without overscroll) does not count.
    /// </summary>
    public SKPoint LinkInput => EffectiveOverscroll == SkUiOverscrollMode.None
        ? new SKPoint((float)X, (float)Y)
        : new SKPoint((float)(X + OverscrollX), (float)(Y + OverscrollY));

    /// <summary>Fills the owner's scroll render properties: the children offset, clip and (stretch overscroll) scale.</summary>
    public void FillRenderProps(ref SkUiRenderProps props)
    {
        var width = (float)Viewport.Width;
        var height = (float)Viewport.Height;
        var left = (float)ScrollportLeft;
        SkUiOverscroll.Apply(ref props, (float)X, (float)Y, (float)OverscrollX, (float)OverscrollY, EffectiveOverscroll, width, height);
        props.ChildrenScaleOrigin = new SKPoint(left + (_stretchEndX ? width : 0), _stretchEndY ? height : 0);
        props.ChildrenClipRect = new SKRect(left, 0, left + width, height);
    }

    /// <summary>Appends the scroller's own scroll bars (pinned Core nodes) after the owner's content.</summary>
    public void AddScrollBars(List<ISkUiRenderable> children)
    {
        if (_verticalBar is not null)
            children.Add(_verticalBar);
        if (_horizontalBar is not null)
            children.Add(_horizontalBar);
    }

    /// <summary>The scroller's own bar for <paramref name="orientation"/>, created on first use (shown by layout).</summary>
    public SkUiCoreScrollBar ScrollBar(ScrollOrientation orientation)
    {
        var vertical = orientation == ScrollOrientation.Vertical;
        if ((vertical ? _verticalBar : _horizontalBar) is { } existing)
            return existing;
        var bar = new SkUiCoreScrollBar((ISkUiScrollHost)owner, orientation, owned: true);
        bar.ApplyVisibility(vertical ? VerticalScrollBarVisibility : HorizontalScrollBarVisibility);
        switch (owner)
        {
            case SkUiCoreNode node: bar.AttachTo(node); break;
            case SkUiView view: bar.HostOwner = view; break;
        }
        if (vertical)
            _verticalBar = bar;
        else
            _horizontalBar = bar;
        invalidate(SkUiRenderDirty.Children);
        return bar;
    }

    /// <summary>A bar placed by the app follows this scroller (held weakly: dropping the bar releases it).</summary>
    internal void Attach(SkUiCoreScrollBar bar)
    {
        if (ReferenceEquals(bar, _verticalBar) || ReferenceEquals(bar, _horizontalBar))
            return;
        _placedBars ??= [];
        _placedBars.RemoveAll(reference => !reference.TryGetTarget(out _));
        _placedBars.Add(new WeakReference<SkUiCoreScrollBar>(bar));
    }

    private List<WeakReference<SkUiCoreScrollBar>>? _placedBars;

    private void ForEachBar(Action<SkUiCoreScrollBar> action)
    {
        if (_verticalBar is not null)
            action(_verticalBar);
        if (_horizontalBar is not null)
            action(_horizontalBar);
        if (_placedBars is null)
            return;
        foreach (var reference in _placedBars)
            if (reference.TryGetTarget(out var bar))
                action(bar);
    }

    /// <summary>
    /// Lays out the scroll bars after the owner arranged its content. Each own bar is a strip along the viewport edge (the
    /// vertical one on the left in right-to-left layouts) where a hovering pointer expands it; its thumb runs along the
    /// edge, both bars leave the corner free, and the thumb is as long as the visible part of the content (at least the
    /// look's minimum). Bars placed by the app re-lay out their thumbs.
    /// </summary>
    public void ArrangeScrollBars(bool rightToLeft)
    {
        var showVertical = Vertical && VerticalScrollBarVisibility != ScrollBarVisibility.Never && MaxY > 0;
        var showHorizontal = Horizontal && HorizontalScrollBarVisibility != ScrollBarVisibility.Never && MaxX > 0;
        var look = SkUiLook.Current;
        var margin = Math.Max(0, look.ScrollBarMargin);
        var hit = Math.Max(0, Math.Max(look.ScrollBarHitThickness, look.ScrollBarExpandedThickness));
        var corner = Math.Max(0, look.ScrollBarThickness) + margin;
        // A bar that always shows sits in its reserved gutter; a fading one in a hover strip over the scrollport's edge.
        var (gutterLeft, gutterRight, gutterBottom) = Gutters(rightToLeft);
        var port = Scrollport;
        // Out of what covers the viewport: across a bar too (a landscape notch). A reserved gutter moves in with the content.
        var cover = Cover;
        var reservedVertical = gutterLeft + gutterRight > 0;
        var reservedHorizontal = gutterBottom > 0;
        if (showVertical || _verticalBar is not null)
        {
            var bar = ScrollBar(ScrollOrientation.Vertical);
            bar.ApplyVisibility(VerticalScrollBarVisibility);
            bar.SetIsVisible(showVertical);
            if (showVertical)
            {
                var strip = reservedVertical ? gutterLeft + gutterRight : Math.Min(port.Width, hit);
                var x = reservedVertical
                    ? (rightToLeft ? cover.Left : port.Right - cover.Right)
                    : rightToLeft ? port.Left + cover.Left : port.Right - cover.Right - strip;
                // Along the band the insets leave uncovered.
                var track = Math.Max(0, port.Height - cover.VerticalThickness - 2 * margin - (showHorizontal && !reservedHorizontal ? corner : 0));
                bar.ArrangeOwned(new Rect(x, cover.Top + margin, strip, track), thumbAtStart: rightToLeft);
            }
        }
        if (showHorizontal || _horizontalBar is not null)
        {
            var bar = ScrollBar(ScrollOrientation.Horizontal);
            bar.ApplyVisibility(HorizontalScrollBarVisibility);
            bar.SetIsVisible(showHorizontal);
            if (showHorizontal)
            {
                var strip = reservedHorizontal ? gutterBottom : Math.Min(port.Height, hit);
                var y = reservedHorizontal ? port.Bottom - cover.Bottom : port.Bottom - cover.Bottom - strip;
                var corneredVertical = showVertical && !reservedVertical;
                var left = port.Left + cover.Left + margin + (corneredVertical && rightToLeft ? corner : 0);
                var track = Math.Max(0, port.Width - cover.HorizontalThickness - 2 * margin - (corneredVertical ? corner : 0));
                bar.ArrangeOwned(new Rect(left, y, track, strip), thumbAtStart: false);
            }
        }
        ForEachBar(static bar => bar.OnMetricsChanged());
    }

    /// <summary>Raised when the offset or overscroll changed (an anchored popup closes when its anchor's scroller moves).</summary>
    internal event Action? Scrolled;

    /// <summary>The offset or overscroll changed: bars that fade show (and fade out again once nothing moves).</summary>
    private void OnScrolled()
    {
        Scrolled?.Invoke();
        // Every frame of a motion: no closure over _moving.
        if (_moving)
            ForEachBar(static bar => bar.OnScrolled(moving: true));
        else
            ForEachBar(static bar => bar.OnScrolled(moving: false));
    }

    private void FadeBars() => ForEachBar(static bar => bar.OnScrollEnded());

    /// <summary>The scroller's own bars, if created (tests and diagnostics).</summary>
    internal (SkUiCoreScrollBar? Vertical, SkUiCoreScrollBar? Horizontal) ScrollBars => (_verticalBar, _horizontalBar);

    #endregion

    private SkUiRenderAnimation StartTween(double x, double y, TimeSpan duration, TaskCompletionSource? completion, Func<Point>? retarget = null,
        Easing? easing = null)
    {
        SkUiRenderTween? tween = null;
        tween = new SkUiRenderTween(
            [SkUiRenderProperty.ChildrenOffsetX, SkUiRenderProperty.ChildrenOffsetY],
            [(float)Math.Clamp(x, 0, MaxX), (float)Math.Clamp(y, 0, MaxY)],
            duration, easing ?? Easing.CubicOut)
        {
            Report = (reportedX, reportedY) => { if (ReferenceEquals(_motion, tween)) ApplyRenderScroll(reportedX, reportedY, 0, 0); },
            Finished = (animation, completed) =>
            {
                // Before the motion ends: that can raise Scrolled, whose handler may start a newer scroll, which wins.
                var request = _scrollRequests;
                var owned = EndMotion(animation);
                // Lands exactly where the target is now (also beyond what render-thread floats resolve far down a long list),
                // unless something else scrolls by now: also while resolving it, which can run app code (item binding).
                if (completed && owned && retarget is not null && request == _scrollRequests)
                {
                    var target = retarget();
                    if (request == _scrollRequests && _motion is null && !_dragging
                        && (Math.Abs(Math.Clamp(target.X, 0, MaxX) - X) > 0.5 || Math.Abs(Math.Clamp(target.Y, 0, MaxY) - Y) > 0.5))
                        SetOffset(target.X, target.Y);
                }
                if (completion is not null)
                {
                    if (ReferenceEquals(_scrollCompletion, completion)) _scrollCompletion = null;
                    if (completed) completion.TrySetResult(); else completion.TrySetCanceled();
                }
            }
        };
        BeginMotion(tween);
        UpdateMoving();
        SkUiRenderInvalidation.Enqueue(owner, tween);
        return tween;
    }

    private void BeginMotion(SkUiRenderAnimation motion)
    {
        _scrollRequests++;
        _motion = motion;
        _motionShiftX = _motionShiftY = 0;
        MotionTravel = 0;
    }

    /// <summary>
    /// A render-thread motion finished or was cancelled there; its last report, delivered just before, already applied the
    /// offset shown. Returns whether it was still the scroller's motion: the render thread may end it after a newer scroll or
    /// a drag took over on the UI thread.
    /// </summary>
    private bool EndMotion(SkUiRenderAnimation motion)
    {
        owner.RenderState.ActiveAnimations?.Remove(motion);
        var owned = ReferenceEquals(_motion, motion);
        if (owned)
        {
            _motion = null;
            _fling = null;
            MatchShown(motion);
            // A fling stopped while it bounced at the old end: it springs back to the new one, unless a Scrolled handler (of the
            // offset set above) scrolls already.
            if (motion.SupersededByUi && _motion is null && !_dragging && IsOverscrolled)
                SettleOverscroll();
        }
        UpdateMoving();
        return owned;
    }

    /// <summary>The motion ends: the offset it left here is brought into the range, and the render thread gets it where it shows another.</summary>
    private void MatchShown(SkUiRenderAnimation motion)
    {
        if (motion is SkUiRenderFling && motion.SupersededByUi && IsOverscrolled)
            // It bounced past an edge when a layout moved that edge. The last report took the overscroll the render thread
            // had reached off an offset the UI committed with its own, older one: the edge itself is exact.
            SetOffset(OverscrollX > 0 ? MaxX : OverscrollX < 0 ? 0 : X, OverscrollY > 0 ? MaxY : OverscrollY < 0 ? 0 : Y);
        else if (!IsAt(X, Y))
            // A report can be older than a layout that made the range smaller (the keyboard closed): it put back an offset
            // that layout had clamped, and no arrange may follow. Within the tolerance it is the end, as a render-thread float.
            SetOffset(X, Y);
        // The UI committed an offset of its own while the motion ran (a clamp), and a report made before the render thread
        // got it put the motion's back here, as shown: what shows is the UI's older one.
        if (motion.SupersededByUi)
            ResendOffset();
    }

    /// <summary>The next frame sends the offset (and overscroll) also when the UI has not changed it: NaN differs from every value.</summary>
    private void ResendOffset()
    {
        var state = owner.RenderState;
        state.Acknowledge(SkUiRenderProperty.ChildrenOffsetX, float.NaN);
        state.Acknowledge(SkUiRenderProperty.ChildrenOffsetY, float.NaN);
        state.Acknowledge(SkUiRenderProperty.ChildrenScaleX, float.NaN);
        state.Acknowledge(SkUiRenderProperty.ChildrenScaleY, float.NaN);
        invalidate(SkUiRenderDirty.Props);
    }

    /// <summary>
    /// How far the running render-thread motion moved between its last two reports (one per render frame), in DIPs: its
    /// speed per frame. Meaningful while <see cref="IsMotionRunning"/>.
    /// </summary>
    public double MotionTravel { get; private set; }

    /// <summary>
    /// Applies an offset and overscroll produced by the render thread: updates state and listeners without re-committing
    /// them, and continues a later drag from the overscroll shown. The offset comes without scroll corrections; the ones
    /// sent to the motion are added (also those the render thread has not applied yet).
    /// </summary>
    private void ApplyRenderScroll(float x, float y, float overscrollX, float overscrollY)
    {
        x = (float)(x + _motionShiftX);
        y = (float)(y + _motionShiftY);
        MotionTravel = Math.Max(Math.Abs(x - X), Math.Abs(y - Y));
        var props = SkUiRenderProps.Default;
        SkUiOverscroll.Apply(ref props, x, y, overscrollX, overscrollY, EffectiveOverscroll, (float)Viewport.Width, (float)Viewport.Height);
        var state = owner.RenderState;
        state.Acknowledge(SkUiRenderProperty.ChildrenOffsetX, props.ChildrenOffsetX);
        state.Acknowledge(SkUiRenderProperty.ChildrenOffsetY, props.ChildrenOffsetY);
        state.Acknowledge(SkUiRenderProperty.ChildrenScaleX, props.ChildrenScaleX);
        state.Acknowledge(SkUiRenderProperty.ChildrenScaleY, props.ChildrenScaleY);
        _pullX = SkUiOverscroll.InverseRubberBand(overscrollX, Viewport.Width);
        _pullY = SkUiOverscroll.InverseRubberBand(overscrollY, Viewport.Height);
        var overscrolled = overscrollX != OverscrollX || overscrollY != OverscrollY;
        OverscrollX = overscrollX;
        OverscrollY = overscrollY;
        UpdateState(x, y);
        if (overscrolled)
        {
            OnScrolled();
            OverscrollChanged?.Invoke();
        }
    }

    private bool UpdateState(double x, double y, bool showScrollBars = true)
    {
        if (!Horizontal) x = 0;
        if (!Vertical) y = 0;
        if (x == X && y == Y) return false;
        X = x;
        Y = y;
        if (showScrollBars)
            OnScrolled();
        offsetChanged();
        // Elements scrolled into or out of view (also during render-thread motion, which commits no frame).
        SkUiSemantics.Invalidate(owner);
        return true;
    }

    /// <summary>Whether the content rests at the offset (within the axes' ranges) already; never for a non-finite one.</summary>
    private bool IsAt(double x, double y) =>
        Math.Abs(Math.Clamp(x, 0, MaxX) - X) <= SettleTolerance && Math.Abs(Math.Clamp(y, 0, MaxY) - Y) <= SettleTolerance;

    /// <summary>Throws with the name of the first non-finite offset so call sites can see which argument failed.</summary>
    private static void EnsureFinite(double horizontalOffset, double verticalOffset)
    {
        if (!double.IsFinite(horizontalOffset))
            throw new ArgumentOutOfRangeException(nameof(horizontalOffset));
        if (!double.IsFinite(verticalOffset))
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
    }

    private sealed class MotionHandle(SkUiScrollController owner, SkUiRenderAnimation motion) : IDisposable
    {
        public void Dispose()
        {
            if (ReferenceEquals(owner._motion, motion))
                owner.StopMotion();
            else
                motion.Cancel();
        }
    }
}

/// <summary>
/// Drag-to-scroll for one scroller. It claims when the pointer moves past the touch slop along an enabled axis in a
/// direction this scroller can still move (so an inner horizontal scroller inside a vertical one gets horizontal
/// drags, and an inner scroller at its edge lets the outer one take over). While dragging, the part of the movement
/// the scroller cannot absorb is passed to outer scrollers on the same axis, and what none of them can use pulls this
/// scroller past its edge (overscroll; a drag back takes the pull back first). The release springs back from
/// overscroll, or flings the innermost scroller that can move in its direction. A press during a fling stops it and
/// claims (the content is not tapped).
/// </summary>
/// <remarks>
/// At an edge, a scroller with overscroll also claims a drag outwards, unless an outer drawn scroller or a native
/// ancestor (a MAUI ScrollView around the surface) can still scroll that way: those keep the drag, so chaining is
/// unchanged by overscroll.
/// </remarks>
internal sealed class SkUiScrollGestureRecognizer(SkUiScrollController scroller) : SkUiGestureRecognizer
{
    /// <inheritdoc />
    internal override bool ResignsOnStillRelease => true;

    private long? _pointer;
    private Point _start;
    private Point _last;
    private bool _dragging;
    private SkUiVelocityTracker _velocity;
    /// <summary>Outer scrollers that received chained drag movement (they are "moving" until release).</summary>
    private List<SkUiScrollController>? _chained;

    protected internal override bool IsExclusive => true;

    protected internal override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (_pointer is not null || scroller.Orientation == ScrollOrientation.Neither || Owner is not { } owner)
        {
            if (_pointer is not null && SkUiDiagnostics.TraceOn)
                SkUiDiagnostics.Write($"scroll gesture busy: still tracks pointer {_pointer} (dragging={_dragging}), ignores press {pointer.Id}");
            return false;
        }
        var local = pointer.GetPosition(owner);
        if (local.X < 0 || local.Y < 0 || local.X > scroller.Bounds.Width || local.Y > scroller.Bounds.Height)
            return false;
        _pointer = pointer.Id;
        _start = _last = pointer.Position;
        _dragging = false;
        scroller.DragDevice = pointer.Device;
        _velocity.Reset(pointer.Timestamp, pointer.Position);
        if (scroller.IsMotionRunning)
        {
            scroller.CatchMotion();
            Claim();
            _dragging = _pointer is not null;
            scroller.Dragging = _dragging;
        }
        return true;
    }

    protected internal override void OnPointerMoved(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        if (!_dragging)
        {
            var dx = scroller.Horizontal ? pointer.Position.X - _start.X : 0;
            var dy = scroller.Vertical ? pointer.Position.Y - _start.Y : 0;
            var axis = scroller.Orientation switch
            {
                ScrollOrientation.Horizontal => SkUiPanAxis.Horizontal,
                ScrollOrientation.Vertical => SkUiPanAxis.Vertical,
                _ => SkUiPanAxis.Both
            };
            // Compare against the full movement so a mostly-vertical drag is not taken by a horizontal scroller.
            if (!ExceedsSlop(axis == SkUiPanAxis.Vertical ? pointer.Position.X - _start.X : dx, axis == SkUiPanAxis.Horizontal ? pointer.Position.Y - _start.Y : dy, axis)
                || !CanTake(-dx, -dy, pointer))
            {
                _last = pointer.Position;
                return;
            }
            if (WaitsForFingers(pointer.Id))
            {
                // Once it need not wait (a finger lifted), the drag starts anew: the content does not jump by what was moved meanwhile.
                _start = _last = pointer.Position;
                _velocity.Reset(pointer.Timestamp, pointer.Position);
                return;
            }
            Claim();
            if (_pointer != pointer.Id)
                return;
            _dragging = true;
            scroller.Dragging = true;
            Apply(_start.X - pointer.Position.X, _start.Y - pointer.Position.Y);
        }
        else
        {
            Apply(_last.X - pointer.Position.X, _last.Y - pointer.Position.Y);
        }
        _last = pointer.Position;
    }

    protected internal override void OnPointerReleased(SkUiPointer pointer)
    {
        if (_pointer != pointer.Id)
            return;
        _velocity.Add(pointer.Timestamp, pointer.Position);
        var dragging = _dragging;
        _pointer = null;
        _dragging = false;
        if (!dragging)
        {
            Resign();
            return;
        }
        // Start the spring-back or fling (if any) before clearing the drag, so a continuous motion stays "moving".
        try
        {
            scroller.NotifyPullReleased();
            if (!scroller.SettleOverscroll())
                Fling();
        }
        finally
        {
            scroller.Dragging = false;
            EndChained();
        }
    }

    private void EndChained()
    {
        if (_chained is null)
            return;
        foreach (var outer in _chained)
            outer.Dragging = false;
        _chained.Clear();
    }

    /// <summary>
    /// Flings the innermost scroller that can move in the release direction; the dragged scroller and the outer ones the
    /// drag moved settle on their snap points (if any) unless they took the fling.
    /// </summary>
    private void Fling()
    {
        var finger = _velocity.Velocity;
        var velocity = new Point(-finger.X, -finger.Y);
        SkUiScrollController? flung = null;
        if (scroller.CanScroll(velocity.X, velocity.Y))
        {
            if (scroller.StartFling(velocity))
                flung = scroller;
        }
        else if (!scroller.KeepsDrags)
        {
            foreach (var outer in OuterScrollers())
                if (outer.CanScroll(velocity.X, velocity.Y))
                {
                    if (outer.StartFling(velocity))
                        flung = outer;
                    break;
                }
        }
        if (!ReferenceEquals(flung, scroller))
            scroller.Snap(Point.Zero);
        if (_chained is not null)
            foreach (var outer in _chained)
                if (!ReferenceEquals(outer, flung))
                    outer.Snap(Point.Zero);
    }

    protected internal override void OnRejected(long pointerId)
    {
        if (_pointer == pointerId)
        {
            _pointer = null;
            if (_dragging)
            {
                scroller.SettleOverscroll();
                scroller.Dragging = false;
            }
            _dragging = false;
            EndChained();
        }
    }

    /// <summary>
    /// Whether this scroller takes a drag in this offset direction: it can scroll that way, or it is at the edge with
    /// overscroll and nothing around it (an outer drawn scroller, a native ancestor) can scroll that way instead.
    /// </summary>
    private bool CanTake(double dx, double dy, SkUiPointer pointer)
    {
        // dx / dy are masked to this scroller's axes: any movement left is along one it drives.
        if (scroller.CanScroll(dx, dy) || (scroller.KeepsDrags && (dx != 0 || dy != 0)))
            return true;
        if (!scroller.CanOverscroll(dx, dy))
            return false;
        foreach (var outer in OuterScrollers())
            if (outer.CanScroll(outer.Horizontal ? dx : 0, outer.Vertical ? dy : 0))
                return false;
        return pointer.Router?.NativeAncestorCanScroll?.Invoke(dx, dy) != true;
    }

    private void Apply(double dx, double dy)
    {
        // Axes this scroller does not drive are masked out, so a vertical drag never scrolls an outer horizontal scroller.
        var delta = scroller.Unpull(scroller.Horizontal ? dx : 0, scroller.Vertical ? dy : 0);
        var remainder = scroller.ScrollBy(delta.X, delta.Y);
        foreach (var outer in scroller.KeepsDrags ? Enumerable.Empty<SkUiScrollController>() : OuterScrollers())
        {
            if (remainder.X == 0 && remainder.Y == 0)
                return;
            var before = remainder;
            remainder = outer.ScrollBy(remainder.X, remainder.Y);
            if (remainder != before && !(_chained ??= []).Contains(outer))
            {
                _chained.Add(outer);
                outer.Dragging = true;
            }
        }
        if (remainder.X != 0 || remainder.Y != 0)
            scroller.Pull(remainder.X, remainder.Y);
    }

    private IEnumerable<SkUiScrollController> OuterScrollers()
    {
        for (var node = Node?.RenderParent; node is not null; node = node.RenderParent)
            // A scroller the user cannot drag (a carousel without swipes, a sheet that is not dragged) is not moved by drags handed over either.
            if (node is ISkUiScrollHost { IsHitTestVisible: true, HitTestsSelf: true, IsInputEnabled: true, Scroller.IsUserScrollEnabled: true } host)
                yield return host.Scroller;
    }
}
