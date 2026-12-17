using MauiSkiaUi.Rendering;

namespace MauiSkiaUi.Core;

/// <summary>
/// Core scroller (analogue of <see cref="SkUiScrollView"/>, sharing its engine): clamped offsets applied as a
/// composite-time children translation (scrolling never re-records content), render-thread fling and animated
/// scrolls, wheel input, and the shared scroll gesture — content taps win unless the pointer moves past the touch
/// slop in a direction this scroller can move; nested scrollers (Core or SkUi*) get the drags of their own axis and
/// hand over at their edges. It clips its content to the viewport. Past the outermost edge the content overscrolls
/// (<see cref="Overscroll"/>); look-drawn scroll bars show while scrolling (<see cref="VerticalScrollBarVisibility"/>,
/// <see cref="HorizontalScrollBarVisibility"/>). <see cref="Overscrolled"/> and <see cref="PullReleased"/> report pulls past
/// the edges (also of content that does not overflow, with <see cref="PullEdges"/>).
/// </summary>
public class SkUiCoreScrollView : SkUiCoreContentView, ISkUiScrollAncestor, ISkUiViewportInsets, ISkUiScrollEffectSource
{
    ISkUiScrollHost? ISkUiScrollEffectSource.ScrollEffectHost => this;


    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    private readonly SkUiScrollController _scroller;
    private bool _rtlStartApplied;
    private Size _measureViewport;
    private List<ISkUiScrollListener>? _scrollListeners;

    /// <summary>Creates a vertical scroller.</summary>
    public SkUiCoreScrollView()
    {
        InitClipToBounds(true);
        _scroller = new SkUiScrollController(this, InvalidateRender, OnOffsetChanged);
        _scroller.OverscrollChanged += () => Overscrolled?.Invoke(this, _scroller.OverscrolledArgs());
        _scroller.PullReleased += (edge, distance) => PullReleased?.Invoke(this, new SkUiPullReleasedEventArgs(edge, distance));
        _scroller.MovingChanged += _ => OnPropertyChanged(nameof(IsScrolling));
    }

    /// <summary>
    /// The parts of the viewport covered by views drawn over this scroller, in DIPs on each physical edge (see
    /// <see cref="SkUiScrollView.ViewportInsets"/>): the content scrolls under them, and scroll bars, snap points, scrolling to a
    /// node and reveal use the band left uncovered.
    /// </summary>
    public Thickness ViewportInsets
    {
        get => _scroller.ViewportInsets;
        set => SetViewportInsets(value);
    }

    /// <summary>Sets <see cref="ViewportInsets"/>.</summary>
    public SkUiCoreScrollView SetViewportInsets(Thickness value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        if (_scroller.ViewportInsets == value) return this;
        _scroller.SetViewportInsets(value);
        OnPropertyChanged(nameof(ViewportInsets));
        InvalidateMeasure();
        // Mirrored content moves with the extent, also when the rectangle it is arranged in stays the same.
        if (IsRightToLeft && _scroller.Horizontal)
            Content?.InvalidateMeasure();
        return this;
    }

    /// <summary>Edges a drag can pull the content past also when it does not overflow or overscroll is off (see <see cref="SkUiScrollView.PullEdges"/>).</summary>
    public SkUiScrollEdges PullEdges
    {
        get => _scroller.PullEdges;
        set => SetPullEdges(value);
    }

    /// <summary>Distance shown past the left (negative) or right (positive) edge, in DIPs (see <see cref="Overscrolled"/>).</summary>
    public double OverscrollX => _scroller.OverscrollX;

    /// <summary>Distance shown past the top (negative) or bottom (positive) edge, in DIPs (see <see cref="Overscrolled"/>).</summary>
    public double OverscrollY => _scroller.OverscrollY;

    /// <summary>Raised when the distance shown past the edges changes (see <see cref="SkUiScrollView.Overscrolled"/>); the arguments are reused.</summary>
    public event EventHandler<SkUiOverscrolledEventArgs>? Overscrolled;

    /// <summary>Raised when a drag is released with the content past an edge, once per edge (see <see cref="SkUiScrollView.PullReleased"/>).</summary>
    public event EventHandler<SkUiPullReleasedEventArgs>? PullReleased;

    /// <summary>Sets <see cref="PullEdges"/>.</summary>
    public SkUiCoreScrollView SetPullEdges(SkUiScrollEdges value)
    {
        if ((value & ~SkUiScrollEdges.All) != 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.PullEdges == value) return this;
        _scroller.PullEdges = value;
        OnPropertyChanged(nameof(PullEdges));
        return this;
    }

    /// <summary>The horizontal scroll bar: shown while scrolling (<see cref="ScrollBarVisibility.Default"/>), always, or never.</summary>
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => _scroller.HorizontalScrollBarVisibility;
        set => SetHorizontalScrollBarVisibility(value);
    }

    /// <summary>The vertical scroll bar (on the left in right-to-left layouts); see <see cref="HorizontalScrollBarVisibility"/>.</summary>
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => _scroller.VerticalScrollBarVisibility;
        set => SetVerticalScrollBarVisibility(value);
    }

    /// <summary>What a drag or fling past the content's edge does (<see cref="SkUiOverscrollMode.Default"/>: the look's).</summary>
    public SkUiOverscrollMode Overscroll
    {
        get => _scroller.Overscroll;
        set => SetOverscroll(value);
    }

    /// <summary>The vertical scroll bar (a Core node drawn by the look along the viewport edge); shown by <see cref="VerticalScrollBarVisibility"/>.</summary>
    public SkUiCoreScrollBar VerticalScrollBar => _scroller.ScrollBar(ScrollOrientation.Vertical);

    /// <summary>The horizontal scroll bar; see <see cref="VerticalScrollBar"/>.</summary>
    public SkUiCoreScrollBar HorizontalScrollBar => _scroller.ScrollBar(ScrollOrientation.Horizontal);

    /// <summary>
    /// Whether drags, flings and wheel scrolling end with a child of the content lined up with the viewport (see
    /// <see cref="SkUiScrollView.SnapPointsType"/>).
    /// </summary>
    public SnapPointsType SnapPointsType
    {
        get => _scroller.SnapPointsType;
        set => SetSnapPointsType(value);
    }

    /// <summary>Which edge (or the center) of a content child lines up with the viewport's at a snap point.</summary>
    public SnapPointsAlignment SnapPointsAlignment
    {
        get => _scroller.SnapPointsAlignment;
        set => SetSnapPointsAlignment(value);
    }

    /// <summary>Sets <see cref="SnapPointsType"/>.</summary>
    public SkUiCoreScrollView SetSnapPointsType(SnapPointsType value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.SnapPointsType == value) return this;
        _scroller.SnapPointsType = value;
        OnPropertyChanged(nameof(SnapPointsType));
        return this;
    }

    /// <summary>Sets <see cref="SnapPointsAlignment"/>.</summary>
    public SkUiCoreScrollView SetSnapPointsAlignment(SnapPointsAlignment value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.SnapPointsAlignment == value) return this;
        _scroller.SnapPointsAlignment = value;
        OnPropertyChanged(nameof(SnapPointsAlignment));
        return this;
    }

    /// <summary>Sets <see cref="HorizontalScrollBarVisibility"/>.</summary>
    public SkUiCoreScrollView SetHorizontalScrollBarVisibility(ScrollBarVisibility value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.HorizontalScrollBarVisibility == value) return this;
        _scroller.HorizontalScrollBarVisibility = value;
        // Always reserves a gutter: the content is laid out again.
        InvalidateMeasure();
        _scroller.ArrangeScrollBars(IsRightToLeft);
        OnPropertyChanged(nameof(HorizontalScrollBarVisibility));
        return this;
    }

    /// <summary>Sets <see cref="VerticalScrollBarVisibility"/>.</summary>
    public SkUiCoreScrollView SetVerticalScrollBarVisibility(ScrollBarVisibility value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.VerticalScrollBarVisibility == value) return this;
        _scroller.VerticalScrollBarVisibility = value;
        InvalidateMeasure();
        _scroller.ArrangeScrollBars(IsRightToLeft);
        OnPropertyChanged(nameof(VerticalScrollBarVisibility));
        return this;
    }

    /// <summary>Sets <see cref="Overscroll"/>.</summary>
    public SkUiCoreScrollView SetOverscroll(SkUiOverscrollMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.Overscroll == value) return this;
        _scroller.ClearOverscroll();
        _scroller.Overscroll = value;
        InvalidateRender(SkUiRenderDirty.Props);
        OnPropertyChanged(nameof(Overscroll));
        return this;
    }

    SkUiScrollController ISkUiScrollHost.Scroller => _scroller;

    /// <summary>The soft keyboard's cover of the viewport's bottom (see <see cref="SkUiScrollController.KeyboardInset"/>), set by the focus manager.</summary>
    internal double KeyboardInset
    {
        get => _scroller.KeyboardInset;
        set
        {
            // Exact: a layout pass only when the cover changed.
            if (_scroller.KeyboardInset == value)
                return;
            _scroller.KeyboardInset = value;
            InvalidateMeasure();
        }
    }

    double ISkUiScrollHost.KeyboardInset { get => KeyboardInset; set => KeyboardInset = value; }

    /// <summary>Enabled axes; Neither disables scrolling.</summary>
    public ScrollOrientation Orientation
    {
        get => _scroller.Orientation;
        set => SetOrientation(value);
    }

    /// <summary>Current horizontal offset (DIPs).</summary>
    public double ScrollX => _scroller.X;

    /// <summary>Current vertical offset (DIPs).</summary>
    public double ScrollY => _scroller.Y;

    /// <summary>Measured content extent including padding and <see cref="ViewportInsets"/>.</summary>
    public Size ContentSize => _scroller.Extent;

    /// <summary>Viewport size (DIPs).</summary>
    public Size ViewportSize => _scroller.Viewport;

    /// <summary>True while the user drags this scroller or a fling / animated scroll runs (raises <c>PropertyChanged</c>).</summary>
    public bool IsScrolling => _scroller.IsMoving;

    /// <summary>True while a render-thread fling or animated scroll runs.</summary>
    public bool IsScrollAnimating => _scroller.IsMotionRunning;

    /// <summary>Raised after the offset changes (also during render-thread motion).</summary>
    public event EventHandler<ScrolledEventArgs>? Scrolled;

    /// <summary>Sets the enabled axes.</summary>
    public SkUiCoreScrollView SetOrientation(ScrollOrientation value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (_scroller.Orientation == value) return this;
        _scroller.StopMotion();
        _scroller.Gesture.Cancel();
        _scroller.ClearOverscroll();
        _scroller.Orientation = value;
        OnPropertyChanged(nameof(Orientation));
        InvalidateMeasure();
        return this;
    }

    /// <summary>Clamps and sets the offset (no remeasure / rearrange).</summary>
    public SkUiCoreScrollView ScrollTo(double horizontalOffset, double verticalOffset)
    {
        _ = _scroller.ScrollToAsync(horizontalOffset, verticalOffset, animated: false); // also cancels a request that waits for the layout
        return this;
    }

    /// <summary>Starts a render-thread scroll animation; disposing the handle cancels it.</summary>
    public IDisposable AnimateScrollTo(double horizontalOffset, double verticalOffset, TimeSpan duration) =>
        _scroller.AnimateTo(horizontalOffset, verticalOffset, duration);

    /// <summary>Scrolls immediately or animates over 300 ms on the render thread; a newer scroll or gesture cancels the task.</summary>
    public Task ScrollToAsync(double horizontalOffset, double verticalOffset, bool animated = true) =>
        Orientation == ScrollOrientation.Neither ? Task.CompletedTask : _scroller.ScrollToAsync(horizontalOffset, verticalOffset, animated);

    /// <summary>
    /// Scrolls so that <paramref name="node"/>, a descendant, is at <paramref name="position"/> of the viewport (as
    /// <see cref="SkUiScrollView.ScrollToAsync(Element, ScrollToPosition, bool)"/>); before the first layout the request
    /// waits for it.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="node"/> is not inside this scroll view, or <paramref name="position"/> is not defined.</exception>
    public Task ScrollToAsync(SkUiCoreNode node, ScrollToPosition position, bool animated = true)
    {
        if (Orientation == ScrollOrientation.Neither)
            return Task.CompletedTask;
        ArgumentNullException.ThrowIfNull(node);
        if (!Enum.IsDefined(position))
            throw new ArgumentException("position is not a valid ScrollToPosition", nameof(position));
        if (SkUiScrollController.GetContentBounds(this, node) is null)
            throw new ArgumentException("The node does not belong to this scroll view.", nameof(node));
        return _scroller.ScrollToTargetAsync(() => GetScrollPositionForNode(node, position), animated);
    }

    /// <summary>The offset that puts <paramref name="node"/> at <paramref name="position"/> of the viewport (not clamped).</summary>
    public Point GetScrollPositionForNode(SkUiCoreNode node, ScrollToPosition position) =>
        SkUiScrollController.GetContentBounds(this, node) is { } bounds
            ? _scroller.GetOffsetFor(bounds, position)
            : new Point(ScrollX, ScrollY);

    /// <inheritdoc />
    /// <remarks>Inside what covers the viewport as well: the measure and the arrange of the base class keep the content there.</remarks>
    private protected override Thickness ContentInset => base.ContentInset + _scroller.FlowCover;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        // Scroll bars that always show reserve gutters beside the content.
        var (left, right, bottom) = _scroller.Gutters(IsRightToLeft);
        var width = Math.Max(0, widthConstraint - left - right);
        var height = Math.Max(0, heightConstraint - bottom);
        // Across the scroll axis an explicitly sized content keeps its size (clipped), as SkUiScrollView.
        if (Content is { } content)
        {
            var inset = ContentInset;
            width = SkUiScrollController.CrossConstraint(width, content.Width, content.MaximumWidth, content.Margin.HorizontalThickness + inset.HorizontalThickness);
            height = SkUiScrollController.CrossConstraint(height, content.Height, content.MaximumHeight, content.Margin.VerticalThickness + inset.VerticalThickness);
        }
        // Includes what covers the viewport (ContentInset), so the content's ends scroll out from under it.
        _measureViewport = new Size(width, height);
        var extent = base.MeasureContent(_scroller.Horizontal ? double.PositiveInfinity : width, _scroller.Vertical ? double.PositiveInfinity : height);
        _scroller.Extent = extent;
        return new Size(Math.Min(widthConstraint, extent.Width + left + right), Math.Min(heightConstraint, extent.Height + bottom));
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        _scroller.Layout(size, IsRightToLeft);
        // Right to left the content starts at its right end: the offset goes there before the content is arranged, which lays
        // out for what shows (as SkUiScrollView).
        if (!_rtlStartApplied && IsRightToLeft && _scroller.Horizontal && _scroller.MaxX > 0)
        {
            _rtlStartApplied = true;
            _scroller.SetOffset(_scroller.MaxX, _scroller.Y);
        }
        var viewport = _scroller.Viewport;
        var extent = _scroller.Extent;
        // Content keeps its layout origin; the offset is a composite-time children translation.
        base.ArrangeContent(new Size(Math.Max(extent.Width, viewport.Width), Math.Max(extent.Height, viewport.Height)));
        InvalidateRender(SkUiRenderDirty.Props);
        _scroller.Clamp(_scrollListeners);
        _scroller.ArrangeScrollBars(IsRightToLeft);
        _scroller.OnArranged();
        NotifyScrollListeners();
    }

    /// <summary>The scroll offset and viewport length along one axis (see <see cref="ISkUiScrollAncestor.WindowAlong"/>).</summary>
    (double Offset, double Length) ISkUiScrollAncestor.WindowAlong(bool horizontal) => horizontal
        ? (_scroller.X, _scroller.Bounds == Size.Zero ? _measureViewport.Width : _scroller.Viewport.Width)
        : (_scroller.Y, _scroller.Bounds == Size.Zero ? _measureViewport.Height : _scroller.Viewport.Height);

    void ISkUiScrollAncestor.RegisterScrollListener(ISkUiScrollListener listener)
    {
        _scrollListeners ??= [];
        if (!_scrollListeners.Contains(listener))
            _scrollListeners.Add(listener);
    }

    void ISkUiScrollAncestor.UnregisterScrollListener(ISkUiScrollListener listener) => _scrollListeners?.Remove(listener);

    /// <summary>The descendants that follow this scroller (a virtual stack) follow its offset or viewport.</summary>
    private void NotifyScrollListeners()
    {
        if (_scrollListeners is not { Count: > 0 } listeners)
            return;
        // A listener may realize or release nodes, and so (un)register nested listeners.
        if (listeners.Count == 1)
        {
            listeners[0].OnAncestorScrollChanged();
            return;
        }
        using var snapshot = new SkUiListSnapshot<ISkUiScrollListener>(listeners);
        foreach (var listener in snapshot.Span)
            listener.OnAncestorScrollChanged();
    }

    /// <inheritdoc />
    /// <remarks>Includes a gutter on the left (right-to-left), so mirrored content lands right of it.</remarks>
    internal override double ChildrenSpaceWidth => Math.Max(_scroller.Extent.Width, _scroller.Viewport.Width) + _scroller.ScrollportLeft;

    /// <inheritdoc />
    internal override void OnGetRenderProps(ref SkUiRenderProps props) => _scroller.FillRenderProps(ref props);

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        base.AddRenderChildren(children);
        _scroller?.AddScrollBars(children);
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        base.CollectGestureRecognizers(recognizers);
        if (_scroller.Orientation != ScrollOrientation.Neither && _scroller.IsUserScrollEnabled)
            recognizers.Add(_scroller.Gesture);
    }

    /// <inheritdoc />
    internal override void CancelGestures()
    {
        base.CancelGestures();
        _scroller?.StopMotion();
        _scroller?.Gesture.Cancel();
        _scroller?.ClearOverscroll();
    }

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged()
    {
        // Back to the logical start when it turns right to left again, as SkUiScrollView. Only once it is left to right: the
        // cascade also reaches it when an ancestor is set to the direction it already had, which must not move the offset.
        if (!IsRightToLeft)
            _rtlStartApplied = false;
        base.OnEffectiveFlowDirectionChanged();
    }

    /// <inheritdoc />
    protected override void OnContentChanged()
    {
        _scroller.Reset();
        _rtlStartApplied = false;
        base.OnContentChanged();
        InvalidateRender(SkUiRenderDirty.Props);
    }

    private void OnOffsetChanged()
    {
        OnPropertyChanged(nameof(ScrollX));
        OnPropertyChanged(nameof(ScrollY));
        OnScrolled();
        NotifyScrollListeners();
        Scrolled?.Invoke(this, new ScrolledEventArgs(ScrollX, ScrollY));
    }

    /// <summary>The offset changed (as <see cref="Scrolled"/>, without its event arguments: controls built on a scroll view follow it each frame).</summary>
    private protected virtual void OnScrolled() { }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        SkUiSemantics.PopulateScroller(info, _scroller);
    }

    /// <inheritdoc />
    protected override bool OnSemanticsAction(SkUiSemanticsActions action) =>
        SkUiSemantics.PerformScroll(_scroller, action) || base.OnSemanticsAction(action);
}
