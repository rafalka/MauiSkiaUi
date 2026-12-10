using System.Diagnostics;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// What a <see cref="SkUiVirtualStackEngine{TView}"/> asks of the layout it runs: the layout as a node of the drawn tree, its
/// items and their views (<typeparamref name="TView"/>: <see cref="ISkUiView"/> on the SkUi layer, <see cref="SkUiCoreNode"/>
/// on Core), invalidation, events, and the load-more row (SkUi only).
/// </summary>
internal interface ISkUiVirtualStackHost<TView> where TView : class
{
    /// <summary>The layout in the drawn tree: the engine walks up from it to its scrollers.</summary>
    ISkUiRenderable Node { get; }

    /// <summary>The layout's frame in its parent.</summary>
    Rect Frame { get; }

    /// <summary>Whether the layout runs right to left.</summary>
    bool IsRightToLeft { get; }

    /// <summary>Whether the layout is visible (a hidden layout releases its items).</summary>
    bool IsVisible { get; }

    /// <summary>Whether the layout is shown on a live surface now.</summary>
    bool IsShown { get; }

    /// <summary>Whether the layout's measure is valid (a scroll to an item waits for it).</summary>
    bool HasValidMeasure { get; }

    /// <summary>The layout's animation clock (prefetch frames, the frame length).</summary>
    SkUiAnimationClock AnimationClock { get; }

    /// <summary>The layout's name in diagnostics.</summary>
    string DiagnosticName { get; }

    /// <summary>The layout's own measure changed (a setting).</summary>
    void InvalidateOwnMeasure();

    /// <summary>The layout's measure changed with a change of its items (as a child's).</summary>
    void InvalidateMeasureFromChild();

    /// <summary>The layout and its ancestors measure again (item sizes forgotten).</summary>
    void InvalidateLayoutMeasure();

    /// <summary>The layout's children changed (render tree).</summary>
    void InvalidateRenderChildren();

    /// <summary>The recycle key of an item (<c>null</c>: not recycled).</summary>
    object? GetRecycleKey(int index);

    /// <summary>A new view for an item, or <c>null</c> at the end of an endless list.</summary>
    TView? CreateItemView(int index, object? recycleKey);

    /// <summary>Shows an item in a view.</summary>
    void BindItemView(int index, TView view, object? recycleKey);

    /// <summary>A view left the layout.</summary>
    void UnbindItemView(int index, TView view);

    /// <summary>The item reported with its view.</summary>
    object? GetItem(int index);

    /// <summary>Checks that a view can be attached (throws when it cannot).</summary>
    void ValidateItemView(TView view);

    /// <summary>Attaches a view to the layout.</summary>
    void AttachItemView(TView view);

    /// <summary>Detaches a view from the layout.</summary>
    void DetachItemView(TView view);

    /// <summary>Measures a view.</summary>
    Size MeasureItemView(TView view, double widthConstraint, double heightConstraint);

    /// <summary>Arranges a view in the layout.</summary>
    void ArrangeItemView(TView view, Rect bounds);

    /// <summary>A view's last measure.</summary>
    Size DesiredSizeOf(TView view);

    /// <summary>A view's measure is no longer valid.</summary>
    void InvalidateItemMeasure(TView view);

    /// <summary>Whether <see cref="OnItemRealized"/> has listeners.</summary>
    bool RaisesItemRealized { get; }

    /// <summary>Whether <see cref="OnItemReleased"/> has listeners.</summary>
    bool RaisesItemReleased { get; }

    /// <summary>Raises the realized event.</summary>
    void OnItemRealized(int index, TView view, object? item);

    /// <summary>Raises the released event.</summary>
    void OnItemReleased(int index, TView view, object? item);

    /// <summary>The visible indices changed (the engine's are already set).</summary>
    void OnVisibleRangeChanged(int first, int last);

    /// <summary>Raises the remaining-items-threshold event.</summary>
    void OnRemainingItemsThresholdReached();

    /// <summary>The load-more row's length and size across the axis at <paramref name="cross"/> (0 while there is none or it is hidden), and whether it goes before the items.</summary>
    (double Length, double Across, bool AtStart) MeasureLoadMoreRow(double cross, bool horizontal);

    /// <summary>Places the load-more row, when there is one and it shows.</summary>
    void ArrangeLoadMoreRow(Rect bounds);

    /// <summary>Whether an automatic load-more mode watches what shows.</summary>
    bool WatchesLoadMore { get; }

    /// <summary>Asks for more items when the end shows (outside passes).</summary>
    void CheckLoadMore();

    /// <summary>After an arrange outside a pass: a load that brought items checks again.</summary>
    void RecheckLoadMore();

    /// <summary>An ancestor scroller moved, before the engine follows it (a drag counts as the user's scroll for load-more).</summary>
    void OnAncestorScrolling();
}

/// <summary>The automatic prefetch budget of the virtual stacks' engine (<see cref="SkUiVirtualStackEngine{TView}"/>).</summary>
internal static class SkUiVirtualStackEngine
{
    /// <summary>The automatic budget's share of a frame while nothing scrolls, and its smallest share while scrolling.</summary>
    internal const double IdleBudgetShare = 0.25;

    /// <summary>The automatic budget's largest share of a frame (while scrolling).</summary>
    internal const double ScrollingBudgetShare = 0.75;

    /// <summary>The automatic budget's margin over the measured demand.</summary>
    internal const double BudgetMargin = 1.5;

    /// <summary>
    /// The automatic prefetch budget in milliseconds: <see cref="IdleBudgetShare"/> of <paramref name="frame"/> while not
    /// <paramref name="scrolling"/>; else what the items scrolling into the prefetch area per frame cost
    /// (<paramref name="speed"/> DIPs / s, <paramref name="itemSize"/> DIPs, <paramref name="itemCost"/> ms each), with
    /// <see cref="BudgetMargin"/> and <paramref name="boost"/>, between the idle share and <see cref="ScrollingBudgetShare"/>.
    /// </summary>
    internal static double AutomaticBudget(double frame, bool scrolling, double speed, double itemSize, double itemCost, double boost)
    {
        var idle = frame * IdleBudgetShare;
        if (!scrolling)
            return idle;
        var itemsPerFrame = Math.Abs(speed) * frame / 1000 / Math.Max(1, itemSize);
        var demand = itemsPerFrame * (double.IsNaN(itemCost) ? 0 : itemCost) * BudgetMargin * boost;
        return Math.Clamp(demand, idle, frame * ScrollingBudgetShare);
    }
}

/// <summary>
/// The engine of the virtual stacks, with no view types (<typeparamref name="TView"/> is the layer's view): which items exist
/// for the window the ancestor scrollers show (the visible window plus prefetch, within a per-frame budget), their sizes
/// (measured, estimated, queried), recycling, scroll anchoring, the visible indices and their events, and scrolling to an
/// item. Its layout (<see cref="SkUiVirtualVerticalStackLayoutBase"/>, <see cref="SkUiCoreVirtualStackLayout"/>) keeps the
/// settings' public API and forwards its measure, arrange and item changes; scrollers of either layer
/// (<see cref="ISkUiScrollAncestor"/>) and trees mixing the layers are followed alike.
/// </summary>
internal sealed class SkUiVirtualStackEngine<TView>(ISkUiVirtualStackHost<TView> host) : ISkUiScrollListener where TView : class
{
    /// <summary>How far ahead a running fling's travel is predicted, in seconds.</summary>
    private const double FlingLookahead = 0.1;

    private readonly SkUiVirtualItemSizes _sizes = new();
    private readonly List<Realized> _realized = []; // contiguous indices, ascending
    private readonly Dictionary<object, Stack<TView>> _pool = [];
    private bool _hasMoreItems;
    private Thickness _padding;
    private double _itemExtent;
    private double _prefetchFactor = 1;
    private double _prefetchDistance = -1;
    private double _prefetchBehindFactor = 0.5;
    private double _releaseFactor = 2;
    private TimeSpan? _prefetchBudget;
    private Func<int, object?, double>? _queryItemSize;
    private int _remainingItemsThreshold = -1;
    private int _thresholdCount = -1;

    private double _cross = double.NaN;         // cross size (width; height when horizontal) items are measured at
    private double _arrangedWidth = double.NaN; // cross size items are arranged at
    private bool _horizontal;
    private double _reportedLength = double.NaN; // length of the last measure
    private double _arrangedLength = double.NaN; // the measured length the frame was last arranged for
    private bool _measuring;
    private bool _updating;
    private List<Action>? _deferredEvents;
    private List<ISkUiScrollAncestor>? _scrollers;
    private IDisposable? _prefetchTick;
    private bool _startingTick;
    private bool _missingScrollerReported;
    private Action? _checkLoadMore;

    // The load-more row in the current layout: its length along the axis, and whether it goes before the items. Laid out as
    // padding: PadStart and PadMain count it, so the items' window, offsets and extent take it into account. A measure
    // takes the new ones (_measuredLoadMore*) once its pass has chosen its anchor, so what shows can stay in place.
    private double _loadMoreLength;
    private bool _loadMoreAtStart;
    private double _measuredLoadMoreLength;
    private bool _measuredLoadMoreAtStart;

    // The current pass: the window in item coordinates (padding excluded), moved by anchor corrections.
    private double _top, _bottom;
    // What of the window no view drawn over the scrollers covers (their insets): the load-more triggers read it.
    private double _bandTop, _bandBottom;
    private int _anchor = -1;
    private double _anchorStart;
    // Where the anchor shows (AnchorPosition), and how far the scroll offset moves to keep it there at the end of the pass.
    private double _anchorPosition;
    // Right to left, with no item anchored while the start of the items shows: the start (their right edge) stays in place.
    private bool _startAnchored;

    /// <summary>The anchor <see cref="CaptureAnchor"/> gives for the start of the items (right to left, their right edge).</summary>
    private const int StartAnchor = -2;
    private double _shift;
    private bool _childrenChanged;
    private long _passStart;
    private int _prefetched;
    private TimeSpan _passBudget;
    private bool _passMoving;

    // The automatic prefetch budget's inputs: what realizing an item costs here, and a boost after prefetch fell behind.
    private const double MaxBoost = 4;
    private double _itemCost = double.NaN; // ms, moving average
    private double _boost = 1;
    private int _realizedCount;
    private int _peakRealized;

    private double _lastTop = double.NaN;
    private long _lastTopTime;
    private double _velocity;
    private bool _racing; // a render-thread motion passes more than a viewport per frame
    private int _direction = 1;
    private int _pinnedAnchor = -1;
    private Task? _pinTask;
    private bool _sizesFromFirstItem;

    /// <summary>
    /// The item of the latest <see cref="ScrollToIndex"/>, whose offset the scroller may resolve again later (an animated
    /// scroll on its way, a request waiting for the layout, a target past the extent so far): followed through inserts,
    /// removals and moves, kept on its index when replaced, -1 once removed or the items reset (the scroller then stays
    /// where it is).
    /// </summary>
    private sealed class ScrollTarget(int index)
    {
        public int Index { get; set; } = index;
    }

    private ScrollTarget? _scrollTarget;

    #region Settings

    /// <summary>The gap between items.</summary>
    public void SetItemSpacing(double value) => OnSizingChanged(() => _sizes.Spacing = value);

    /// <summary>Space around the items.</summary>
    public Thickness Padding
    {
        get => _padding;
        set
        {
            _padding = value;
            host.InvalidateOwnMeasure();
        }
    }

    /// <summary>Every item's size along the stack when positive.</summary>
    public void SetItemExtent(double value) => OnSizingChanged(() => _sizes.FixedExtent = _itemExtent = value, forget: true);

    /// <summary>The size assumed for items not measured yet (0: the average).</summary>
    public void SetEstimatedItemSize(double value) => OnSizingChanged(() => _sizes.EstimatedSize = value);

    /// <summary>How far ahead items are created, in viewport lengths.</summary>
    public void SetPrefetchFactor(double value) => OnWindowSettingChanged(() => _prefetchFactor = value);

    /// <summary>How far ahead items are created, in DIPs (-1: the factor).</summary>
    public void SetPrefetchDistance(double value) => OnWindowSettingChanged(() => _prefetchDistance = value);

    /// <summary>How far behind items are kept created, in viewport lengths.</summary>
    public void SetPrefetchBehindFactor(double value) => OnWindowSettingChanged(() => _prefetchBehindFactor = value);

    /// <summary>How far items are kept before they are released, in viewport lengths.</summary>
    public void SetReleaseFactor(double value) => OnWindowSettingChanged(() => _releaseFactor = value);

    /// <summary>The prefetch budget per frame (<c>null</c>: automatic).</summary>
    public TimeSpan? PrefetchBudget
    {
        get => _prefetchBudget;
        set => _prefetchBudget = value;
    }

    /// <summary>When the end comes this near, the threshold event is raised (-1: never).</summary>
    public void SetRemainingItemsThreshold(int value)
    {
        _remainingItemsThreshold = value;
        _thresholdCount = -1;
        Update();
    }

    /// <summary>The sizes the app gives items (see <see cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize"/>).</summary>
    public Func<int, object?, double>? QueryItemSize
    {
        get => _queryItemSize;
        set
        {
            if (ReferenceEquals(_queryItemSize, value))
                return;
            _queryItemSize = value;
            ForgetItemSizes();
        }
    }

    private void OnSizingChanged(Action apply, bool forget = false)
    {
        apply();
        if (forget)
            ForgetSizes();
        host.InvalidateOwnMeasure();
    }

    /// <summary>
    /// Forgets every measured size, and the size taken from the first item (<see cref="SizesFromFirstItem"/>); the sizes
    /// <see cref="QueryItemSize"/> gives are asked for again.
    /// </summary>
    private void ForgetSizes()
    {
        _sizes.ForgetAll();
        _sizes.FixedExtent = _itemExtent;
        QuerySizes(0, _sizes.Count);
    }

    /// <summary>The size <see cref="QueryItemSize"/> gives the item at <paramref name="index"/>, or <see cref="double.NaN"/> (none, or the item extent decides).</summary>
    private double QueriedSize(int index)
    {
        if (_queryItemSize is not { } query || _sizes.FixedExtent > 0 || index < 0 || index >= _sizes.Count)
            return double.NaN;
        var size = query(index, host.GetItem(index));
        return double.IsFinite(size) && size >= 0 ? size : double.NaN;
    }

    /// <summary>Records the sizes <see cref="QueryItemSize"/> gives <paramref name="count"/> items from <paramref name="index"/>.</summary>
    private void QuerySizes(int index, int count)
    {
        if (_queryItemSize is null || _sizes.FixedExtent > 0)
            return;
        for (var item = index; item < index + count; item++)
        {
            var size = QueriedSize(item);
            if (!double.IsNaN(size))
                _sizes.SetSize(item, size);
        }
    }

    private void OnWindowSettingChanged(Action apply)
    {
        apply();
        Update();
    }

    /// <summary>Items follow each other along X instead of Y.</summary>
    public bool IsHorizontal
    {
        get => _horizontal;
        set
        {
            if (_horizontal == value)
                return;
            _horizontal = value;
            _cross = double.NaN;
            ForgetSizes();
            RegisterWithScrollers(Parent(host.Node) is null);
            host.InvalidateOwnMeasure();
        }
    }

    /// <summary>What shows stays in place when items are inserted or resized before it also while the start of the items shows.</summary>
    public bool AnchorsAtStart { get; set; }

    /// <summary>Inserted, removed and moved items do not move the scroll offset.</summary>
    public bool KeepsScrollOffset { get; set; }

    /// <summary>Room that must stay free before an item scrolled to besides the scroller's insets.</summary>
    public Func<int, double>? ScrollTargetInset { get; set; }

    /// <summary>The first item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    public int FirstIndexInBand { get; private set; } = -1;

    /// <summary>The last item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    public int LastIndexInBand { get; private set; } = -1;

    /// <summary><see cref="FirstIndexInBand"/> or <see cref="LastIndexInBand"/> changed.</summary>
    public event Action? BandIndicesChanged;

    /// <summary>The number of items known now.</summary>
    public int ItemCount => _sizes.Count;

    /// <summary>The first item that shows (at least partly), or -1.</summary>
    public int FirstVisibleIndex { get; private set; } = -1;

    /// <summary>The last item that shows (at least partly), or -1.</summary>
    public int LastVisibleIndex { get; private set; } = -1;

    /// <summary>Whether the layout has been laid out (it has a window and item sizes).</summary>
    public bool HasWindow => !double.IsNaN(_cross) && !double.IsNaN(_arrangedWidth);

    /// <summary>Where the visible window starts, in item coordinates along the axis (padding excluded; mirrored right to left).</summary>
    public double VisibleStart => ComputeWindow().Top - PadStart;

    /// <summary>The length of all items with their spacing (padding excluded).</summary>
    public double TotalLength => _sizes.TotalLength;

    /// <summary>The item at an offset along the axis (item coordinates).</summary>
    public int RowAtOffset(double offset) => _sizes.IndexAt(offset);

    /// <summary>Where an item starts along the axis (item coordinates; estimated when not measured).</summary>
    public double RowOffset(int index) => _sizes.OffsetOf(index);

    /// <summary>An item's size along the axis (estimated when not measured).</summary>
    public double RowSize(int index) => index >= 0 && index < _sizes.Count ? _sizes.SizeOf(index) : 0;

    /// <summary>Forgets every item size: realized items measure again.</summary>
    public void ForgetItemSizes()
    {
        ForgetSizes();
        foreach (var realized in _realized)
            host.InvalidateItemMeasure(realized.View);
        host.InvalidateLayoutMeasure();
    }

    /// <summary>MAUI's <c>MeasureFirstItem</c>: the first item measured gives every item its size.</summary>
    public bool SizesFromFirstItem
    {
        get => _sizesFromFirstItem;
        set
        {
            if (_sizesFromFirstItem == value)
                return;
            _sizesFromFirstItem = value;
            ForgetItemSizes();
        }
    }

    /// <summary>The padding at the start of the axis; along it the load-more row counts (before the items at the start, after them at the end).</summary>
    private double PadStart => (_horizontal ? _padding.Left : _padding.Top) + (_loadMoreAtStart ? _loadMoreLength : 0);

    private double PadMain => (_horizontal ? _padding.HorizontalThickness : _padding.VerticalThickness) + _loadMoreLength;

    private double PadCross => _horizontal ? _padding.VerticalThickness : _padding.HorizontalThickness;

    /// <summary>A scroller around the layout that scrolls along its axis.</summary>
    private bool ScrollsAlong(ISkUiScrollAncestor scroller) => _horizontal
        ? scroller.Scroller.Orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both
        : scroller.Scroller.Orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;

    /// <summary>The drawn parent the window is computed through: a view's drawn parent, a node's parent or host.</summary>
    private static ISkUiRenderable? Parent(ISkUiRenderable node) => node is SkUiView view ? view.SkiaParent : node.RenderParent;

    /// <summary>A node's frame in its parent.</summary>
    private static Rect FrameOf(ISkUiRenderable node) => node switch
    {
        SkUiView view => view.Frame,
        SkUiCoreNode core => core.Frame,
        _ => Rect.Zero
    };

    #endregion

    #region Items

    /// <summary>Whether items may follow the last known one (an endless list).</summary>
    public bool HasMoreItems
    {
        get => _hasMoreItems;
        set
        {
            if (_hasMoreItems == value)
                return;
            _hasMoreItems = value;
            if (value)
                Update();
        }
    }

    /// <summary>All items changed: every view is released (and recycled), every size forgotten.</summary>
    public void ResetItems(int count, bool hasMoreItems)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ReleaseAll(recycle: true);
        _hasMoreItems = hasMoreItems;
        _thresholdCount = -1;
        MapScrollTarget(_ => -1);
        _sizes.Clear();
        _sizes.SetCount(count);
        QuerySizes(0, count);
        host.InvalidateOwnMeasure();
        if (!_updating && !_measuring)
            FlushDeferredEvents();
        CheckLoadMore(); // no items: the automatic modes load
    }

    /// <summary><paramref name="count"/> items were inserted at <paramref name="index"/>.</summary>
    public void InsertItems(int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if ((uint)index > (uint)_sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "Items are inserted at an item's index or at the end.");
        ChangeItems(() =>
        {
            Insert(index, count);
            MapScrollTarget(item => item >= index ? item + count : item);
        });
    }

    /// <summary><paramref name="count"/> items were removed at <paramref name="index"/>.</summary>
    public void RemoveItems(int index, int count)
    {
        CheckRange(index, count);
        ChangeItems(() =>
        {
            Remove(index, count);
            MapScrollTarget(item => item < index ? item : item >= index + count ? item - count : -1);
        });
    }

    /// <summary><paramref name="count"/> items at <paramref name="index"/> were replaced by others.</summary>
    public void ReplaceItems(int index, int count)
    {
        CheckRange(index, count);
        ChangeItems(() =>
        {
            // In place: no item's index changes, so only the new items are asked for their sizes, and the item kept in place
            // keeps its index and start, also when it is one of the replaced items (the halves alone would move that place to
            // the next item, and the next item past the new ones).
            var anchor = CaptureAnchor();
            var (first, last) = RealizedRange;
            Remove(index, count, replacing: true);
            Insert(index, count, replacing: true);
            // The new items are realized where the old ones were, also at the start of the realized items: the anchor may be
            // one of them, and the next pass keeps the first realized item that shows in place.
            if (first >= 0)
            {
                var from = Math.Max(index, first);
                var position = from - first;
                for (var item = from; item <= Math.Min(index + count - 1, last); item++)
                {
                    var realized = _realized.Count;
                    RealizeInside(item, position);
                    if (_realized.Count > realized)
                        position++;
                }
            }
            Reanchor(anchor.Index, anchor.Start);
            // The scroll target keeps its index too: a collection view's grid replaces rows that only reflowed (an append to an
            // odd-count grid, a sibling replaced), and a list refreshing an item replaces it with its new state.
        });
    }

    /// <summary><paramref name="count"/> items moved from <paramref name="index"/> to <paramref name="newIndex"/>.</summary>
    public void MoveItems(int index, int count, int newIndex)
    {
        CheckRange(index, count);
        if ((uint)newIndex > (uint)(_sizes.Count - count))
            throw new ArgumentOutOfRangeException(nameof(newIndex), newIndex, "The moved items do not fit there.");
        if (count == 0 || index == newIndex)
            return;
        ChangeItems(() =>
        {
            Move(index, count, newIndex);
            MapScrollTarget(item => MovedIndex(item, index, count, newIndex));
        });
    }

    /// <summary>Asked for each view released while it is set: <c>true</c> takes the view instead of the pool.</summary>
    public Func<TView, object?, bool>? TakesReleasedView { get; set; }

    /// <summary>A view taken when it was released goes to the pool of <paramref name="key"/>.</summary>
    public void RecycleView(TView view, object key)
    {
        if (!_pool.TryGetValue(key, out var pooled))
            _pool[key] = pooled = new Stack<TView>();
        if (pooled.Count < Math.Max(8, _peakRealized))
            pooled.Push(view);
    }

    /// <summary>Drops the recycled views waiting for reuse.</summary>
    public void ClearRecycledViews() => _pool.Clear();

    /// <summary>A recycled view waiting with <paramref name="recycleKey"/>, or <c>null</c>.</summary>
    public TView? TakeRecycledView(object recycleKey) =>
        _pool.TryGetValue(recycleKey, out var pooled) && pooled.TryPop(out var view) ? view : null;

    private void CheckRange(int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (index < 0 || index + count > _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Items {index}..{index + count - 1} are not items of the layout ({_sizes.Count}).");
    }

    /// <summary>Applies a change of the items in one step (scroll corrections it causes do not realize anything mid-change), then lays out again.</summary>
    private void ChangeItems(Action change)
    {
        var nested = _updating;
        _updating = true;
        try
        {
            change();
        }
        finally
        {
            _updating = nested;
        }
        if (_childrenChanged)
        {
            _childrenChanged = false;
            host.InvalidateRenderChildren();
        }
        host.InvalidateMeasureFromChild();
        Update();
        CheckLoadMore();
    }

    /// <summary>Whether an item can be realized at <paramref name="index"/> (an endless list may still have it).</summary>
    private bool CanRealize(int index) => index >= 0 && (index < _sizes.Count || (index == _sizes.Count && _hasMoreItems));

    /// <summary>A view for the item at <paramref name="index"/>, recycled or created, and bound.</summary>
    private bool TryCreate(int index, out TView view, out object? key, out object? item)
    {
        view = null!;
        item = null;
        key = null;
        if (!CanRealize(index))
            return false;
        key = host.GetRecycleKey(index);
        if (index < _sizes.Count && key is not null && TakeRecycledView(key) is { } recycled)
        {
            view = recycled;
        }
        else
        {
            var created = host.CreateItemView(index, key);
            if (created is null)
            {
                if (index < _sizes.Count)
                    throw new InvalidOperationException($"{host.DiagnosticName} created no view for item {index} of {_sizes.Count}: only an endless list ends, at ItemCount.");
                _hasMoreItems = false;
                return false;
            }
            view = created;
            if (index == _sizes.Count)
                _sizes.SetCount(index + 1);
        }
        host.BindItemView(index, view, key);
        item = host.GetItem(index);
        return true;
    }

    /// <summary>Creates, attaches and measures the item at <paramref name="index"/>, first or last in the realized range.</summary>
    private bool RealizeAt(int index, bool atEnd)
    {
        var started = Stopwatch.GetTimestamp();
        if (!TryCreate(index, out var view, out var key, out var item))
            return false;
        host.ValidateItemView(view);
        var realized = new Realized(index, view, key, item);
        if (atEnd)
            _realized.Add(realized);
        else
            _realized.Insert(0, realized);
        host.AttachItemView(view);
        MeasureItem(index, view);
        // What an item costs here (template or recycling, binding, measuring), for the automatic prefetch budget.
        var cost = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _itemCost = double.IsNaN(_itemCost) ? cost : _itemCost + (cost - _itemCost) * 0.2;
        _realizedCount++;
        _peakRealized = Math.Max(_peakRealized, _realized.Count);
        _childrenChanged = true;
        if (host.RaisesItemRealized)
            Raise(() => host.OnItemRealized(index, view, item));
        return true;
    }

    private void MeasureItem(int index, TView view)
    {
        var fixedExtent = _sizes.FixedExtent;
        var queried = QueriedSize(index);
        var length = fixedExtent > 0 ? fixedExtent : !double.IsNaN(queried) ? queried : double.PositiveInfinity;
        var size = _horizontal ? host.MeasureItemView(view, length, _cross) : host.MeasureItemView(view, _cross, length);
        if (!double.IsNaN(queried))
        {
            _sizes.SetSize(index, queried); // the app's size, whatever the view measures
            return;
        }
        var measured = _horizontal ? size.Width : size.Height;
        if (_sizesFromFirstItem && fixedExtent <= 0 && measured > 0)
        {
            _sizes.FixedExtent = measured; // every item from now on: the fast path
            return;
        }
        _sizes.SetSize(index, measured);
    }

    private void ReleaseAt(int position, bool recycle = true)
    {
        var realized = _realized[position];
        _realized.RemoveAt(position);
        host.DetachItemView(realized.View);
        _childrenChanged = true;
        host.UnbindItemView(realized.Index, realized.View);
        // A collection view fading a removed item out keeps its view until the fade ends (RecycleView then).
        if (recycle && TakesReleasedView?.Invoke(realized.View, realized.Key) == true)
            recycle = false;
        if (recycle && realized.Key is { } key)
        {
            if (!_pool.TryGetValue(key, out var pooled))
                _pool[key] = pooled = new Stack<TView>();
            // Up to as many views as were ever realized at once: a far jump releases all of them, and as many are needed again.
            if (pooled.Count < Math.Max(8, _peakRealized))
                pooled.Push(realized.View);
        }
        if (host.RaisesItemReleased)
            Raise(() => host.OnItemReleased(realized.Index, realized.View, realized.Item));
    }

    private void ReleaseAll(bool recycle)
    {
        if (_realized.Count == 0)
            return;
        for (var position = _realized.Count - 1; position >= 0; position--)
            ReleaseAt(position, recycle);
        host.InvalidateRenderChildren();
        _childrenChanged = false;
    }

    /// <summary>The realized view of the item at <paramref name="index"/>, or <c>null</c> when it is not realized.</summary>
    public TView? GetRealizedView(int index)
    {
        var position = PositionOf(index);
        return position < 0 ? null : _realized[position].View;
    }

    /// <summary>The index of the item a realized <paramref name="view"/> shows, or -1.</summary>
    public int IndexOfRealizedView(TView view)
    {
        foreach (var realized in _realized)
            if (ReferenceEquals(realized.View, view))
                return realized.Index;
        return -1;
    }

    /// <summary>How many items are realized.</summary>
    public int RealizedCount => _realized.Count;

    /// <summary>The realized view at <paramref name="position"/> in index order.</summary>
    public TView RealizedViewAt(int position) => _realized[position].View;

    /// <summary>The realized views (in index order).</summary>
    public IEnumerable<TView> RealizedViews => _realized.Select(static realized => realized.View);

    /// <summary>Indices of the realized items (tests, diagnostics).</summary>
    public (int First, int Last) RealizedRange => _realized.Count == 0 ? (-1, -1) : (_realized[0].Index, _realized[^1].Index);

    /// <summary>The views waiting in the recycling pool.</summary>
    public IEnumerable<TView> RecycledViews => _pool.Values.SelectMany(static views => views);

    /// <summary>Views waiting in the recycling pool (tests, diagnostics).</summary>
    public int PooledViews => _pool.Values.Sum(stack => stack.Count);

    /// <summary>Item sizes (tests, diagnostics).</summary>
    public SkUiVirtualItemSizes Sizes => _sizes;

    private int PositionOf(int index)
    {
        if (_realized.Count == 0)
            return -1;
        var position = index - _realized[0].Index;
        return position >= 0 && position < _realized.Count ? position : -1;
    }

    /// <summary>The item at <paramref name="index"/> wants another kind of view (its recycle key changed).</summary>
    public bool RenewItem(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        var position = PositionOf(index);
        if (position < 0)
        {
            RemeasureItem(index);
            return true;
        }
        if (Equals(_realized[position].Key, host.GetRecycleKey(index)))
            return false;
        ChangeItems(() =>
        {
            var anchor = CaptureAnchor();
            ReleaseAt(position);
            RealizeInside(index, position);
            Reanchor(anchor.Index, anchor.Start);
        });
        return true;
    }

    /// <summary>Measures the item at <paramref name="index"/> again.</summary>
    public void RemeasureItem(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        if (GetRealizedView(index) is { } view)
        {
            host.InvalidateItemMeasure(view);
            return;
        }
        var anchor = CaptureAnchor();
        _sizes.Forget(index);
        QuerySizes(index, 1);
        Reanchor(anchor.Index, anchor.Start);
        host.InvalidateMeasureFromChild();
    }

    #endregion

    #region Collection changes

    /// <summary>
    /// Inserts items; <paramref name="replacing"/>: a replacement's second half, where the items after them do not move and
    /// <see cref="ReplaceItems"/> keeps what shows in place.
    /// </summary>
    private void Insert(int index, int count, bool replacing = false)
    {
        index = Math.Clamp(index, 0, _sizes.Count);
        var anchor = replacing ? (Index: -1, Start: 0d) : CaptureAnchor();
        _sizes.Insert(index, count);
        // The inserted items, and those after them: their indices changed, and the query takes the index.
        QuerySizes(index, replacing ? count : _sizes.Count - index);
        ShiftRealized(index, count);
        // Items inserted inside the realized range are realized there, so the range stays contiguous (a replacement realizes
        // its new items itself).
        if (!replacing && _realized.Count > 0 && index > _realized[0].Index && index <= _realized[^1].Index)
        {
            var position = index - _realized[0].Index;
            for (var offset = 0; offset < count; offset++)
                RealizeInside(index + offset, position + offset);
        }
        if (replacing)
            return;
        if (anchor.Index >= index)
            anchor.Index += count;
        Reanchor(anchor.Index, anchor.Start);
    }

    /// <summary>
    /// Removes items; <paramref name="replacing"/>: a replacement's first half, where the items after them do not move and
    /// <see cref="ReplaceItems"/> keeps what shows in place.
    /// </summary>
    private void Remove(int index, int count, bool replacing = false)
    {
        count = Math.Min(count, _sizes.Count - index);
        if (count <= 0)
            return;
        var anchor = replacing ? (Index: -1, Start: 0d) : CaptureAnchor();
        for (var position = _realized.Count - 1; position >= 0; position--)
            if (_realized[position].Index >= index && _realized[position].Index < index + count)
                ReleaseAt(position);
        _sizes.Remove(index, count);
        ShiftRealized(index + count, -count);
        if (replacing)
            return;
        QuerySizes(index, _sizes.Count - index); // their indices changed
        if (anchor.Index >= index + count)
            anchor.Index -= count;
        else if (anchor.Index >= index)
            anchor.Index = Math.Min(index, _sizes.Count - 1);
        Reanchor(anchor.Index, anchor.Start);
    }

    /// <summary>
    /// The items changed: the scroll target, and the item pinned in place on the way to it, follow their items (-1 when
    /// removed: the target then resolves to the current offset, and the pin is released). Called once the change used the
    /// old indices (its anchor is the pinned item) and before the pass that follows it.
    /// </summary>
    private void MapScrollTarget(Func<int, int> map)
    {
        if (_scrollTarget is { Index: >= 0 } target)
            target.Index = map(target.Index);
        if (_pinnedAnchor >= 0)
            _pinnedAnchor = Math.Max(-1, map(_pinnedAnchor));
    }

    /// <summary>Where the item at <paramref name="item"/> is once <paramref name="count"/> items moved from <paramref name="index"/> to <paramref name="newIndex"/>.</summary>
    private static int MovedIndex(int item, int index, int count, int newIndex)
    {
        if (item >= index && item < index + count)
            return newIndex + item - index;
        if (item >= index + count)
            item -= count;
        return item >= newIndex ? item + count : item;
    }

    private void Move(int index, int count, int newIndex)
    {
        var anchor = CaptureAnchor();
        for (var position = _realized.Count - 1; position >= 0; position--)
            if (_realized[position].Index >= index && _realized[position].Index < index + count)
                ReleaseAt(position);
        _sizes.Move(index, newIndex, count);
        // The items between the two places changed indices, the moved ones too.
        var queryFrom = Math.Min(index, newIndex);
        QuerySizes(queryFrom, Math.Max(index, newIndex) + count - queryFrom);
        // The others follow as after removing the items and inserting them again.
        ShiftRealized(index + count, -count);
        ShiftRealized(newIndex, count);
        // Moved into the realized range: realized there, so the range stays contiguous.
        if (_realized.Count > 0 && newIndex > _realized[0].Index && newIndex <= _realized[^1].Index)
        {
            var position = newIndex - _realized[0].Index;
            for (var offset = 0; offset < count; offset++)
                RealizeInside(newIndex + offset, position + offset);
        }
        anchor.Index = MovedIndex(anchor.Index, index, count, newIndex);
        Reanchor(anchor.Index, anchor.Start);
    }

    private void ShiftRealized(int from, int delta)
    {
        for (var position = 0; position < _realized.Count; position++)
            if (_realized[position].Index >= from)
                _realized[position] = _realized[position] with { Index = _realized[position].Index + delta };
    }

    private void RealizeInside(int index, int position)
    {
        if (!TryCreate(index, out var view, out var key, out var item))
            return;
        host.ValidateItemView(view);
        _realized.Insert(position, new Realized(index, view, key, item));
        host.AttachItemView(view);
        if (!double.IsNaN(_cross))
            MeasureItem(index, view);
        _childrenChanged = true;
        if (host.RaisesItemRealized)
            Raise(() => host.OnItemRealized(index, view, item));
    }

    /// <summary>
    /// The item whose place on screen is kept across a change: the first realized item that shows, while the start of the
    /// items does not show (at the very top, inserted items push the others down).
    /// </summary>
    private (int Index, double Start) CaptureAnchor()
    {
        if (_pinnedAnchor >= 0 && _pinnedAnchor < _sizes.Count)
            return (_pinnedAnchor, AnchorPosition(_pinnedAnchor));
        if (KeepsScrollOffset || _realized.Count == 0 || double.IsNaN(_cross))
            return (-1, 0);
        var window = ComputeWindow();
        var top = window.Top - PadStart;
        if (top <= 0 && !AnchorsAtStart)
            return _horizontal && host.IsRightToLeft ? (StartAnchor, MirrorWidth) : (-1, 0);
        foreach (var realized in _realized)
        {
            var end = _sizes.OffsetOf(realized.Index) + _sizes.SizeOf(realized.Index);
            if (end > top)
                return (realized.Index, AnchorPosition(realized.Index));
        }
        return (-1, 0);
    }

    /// <summary>Keeps the item at <paramref name="index"/> where it showed (its <see cref="AnchorPosition"/> was <paramref name="position"/>).</summary>
    private void Reanchor(int index, double position)
    {
        if (index == StartAnchor)
        {
            // Right to left, the start of the items showed: it stays at the right edge however the items' length changed.
            var growth = MirrorWidth - position;
            if (growth != 0)
                CorrectScroll(growth);
            return;
        }
        if (index < 0 || index >= _sizes.Count)
            return;
        var delta = AnchorPosition(index) - position;
        if (delta != 0)
            CorrectScroll(delta);
    }

    /// <summary>
    /// Where the item at <paramref name="index"/> starts along the scroller's axis, up to a constant: its offset; right to
    /// left, from the left edge, where its start is its right edge (<see cref="MirrorWidth"/> minus the offset). Scroll
    /// anchoring moves the offset by its change.
    /// </summary>
    private double AnchorPosition(int index) =>
        _horizontal && host.IsRightToLeft ? MirrorWidth - _sizes.OffsetOf(index) : _sizes.OffsetOf(index);

    /// <summary>
    /// Right to left, the width the items are mirrored in: the frame's, followed by the change of the items' length since the
    /// last measure (the frame follows with the next layout). Items measured or estimated anew show where they will after it,
    /// and what shows stays in place across it.
    /// </summary>
    private double MirrorWidth
    {
        get
        {
            var length = _sizes.TotalLength + PadMain;
            var frameWidth = host.Frame.Width;
            // Not laid out yet: the items' own length (nothing shows to keep in place).
            if (double.IsNaN(_arrangedLength) || frameWidth <= 0)
                return length;
            // Against the length the frame was arranged for (a measure since then has not reached the frame yet). Wider than
            // that (the scroller makes short content fill its viewport): it stays so until the items are longer.
            return frameWidth > _arrangedLength + MirrorTolerance ? Math.Max(frameWidth, length) : frameWidth + length - _arrangedLength;
        }
    }

    /// <summary>How much wider than its measure (DIPs) the frame is before it counts as filling its scroller's viewport.</summary>
    private const double MirrorTolerance = 0.5;

    /// <summary>The width the layout's children are arranged in: right to left along X, <see cref="MirrorWidth"/>; else <paramref name="frameWidth"/>.</summary>
    public double ChildrenSpaceWidth(double frameWidth) => _horizontal && host.IsRightToLeft ? MirrorWidth : frameWidth;

    #endregion

    #region Layout

    /// <summary>Whether the load-more row goes before the items in the current layout (children order).</summary>
    public bool LoadMoreAtStart => _loadMoreAtStart;

    /// <summary>Whether a load-more row was measured or laid out with a length (a change of it measures again).</summary>
    public bool HasLoadMoreLength => _loadMoreLength > 0 || _measuredLoadMoreLength > 0;

    /// <summary>The layout's measure: realizes for the window, and returns its size.</summary>
    public Size Measure(double widthConstraint, double heightConstraint)
    {
        var cross = Math.Max(0, (_horizontal ? heightConstraint : widthConstraint) - PadCross);
        // Measured first; the pass takes its length into the padding once it has chosen its anchor (ApplyLoadMoreRow).
        var (rowLength, rowAcross, rowAtStart) = host.MeasureLoadMoreRow(cross, _horizontal);
        _measuredLoadMoreLength = rowLength;
        _measuredLoadMoreAtStart = rowAtStart;
        _measuring = true;
        try
        {
            Realize(Phase.Measure, cross);
        }
        finally
        {
            _measuring = false;
        }
        ApplyLoadMoreRow(correct: false); // a pass that did not run (nested in another) still reports the row
        var across = rowAcross;
        foreach (var realized in _realized)
        {
            var desired = host.DesiredSizeOf(realized.View);
            across = Math.Max(across, _horizontal ? desired.Height : desired.Width);
        }
        _reportedLength = _sizes.TotalLength + PadMain;
        return _horizontal ? new Size(_reportedLength, across + PadCross) : new Size(across + PadCross, _reportedLength);
    }

    /// <summary>The layout's arrange.</summary>
    public void Arrange(Size size)
    {
        _arrangedWidth = Math.Max(0, (_horizontal ? size.Height : size.Width) - PadCross);
        _arrangedLength = _reportedLength;
        Realize(Phase.Arrange, _cross);
        ArrangeRealized();
        if (!_updating)
        {
            FlushDeferredEvents();
            host.RecheckLoadMore();
        }
    }

    /// <summary>
    /// Takes the measured row into the padding. With <paramref name="correct"/> (in a pass, after its anchor was chosen) the
    /// scroll offset follows so what shows stays in place: a start row that grows or shrinks while the start of the content
    /// is scrolled away moves the offset with it (at the start it pushes the items, so a spinner appearing there shows), and
    /// right to left the end row, left of the items, widens the content on the side the offset counts from.
    /// </summary>
    private void ApplyLoadMoreRow(bool correct)
    {
        var length = _measuredLoadMoreLength;
        var atStart = _measuredLoadMoreAtStart;
        // Exact: whether the row changed at all since the last layout.
        if (length == _loadMoreLength && atStart == _loadMoreAtStart)
            return;
        var startDelta = (atStart ? length : 0) - (_loadMoreAtStart ? _loadMoreLength : 0);
        var contentStart = _top + PadStart; // where the window starts in the content, before the change (logical, mirrored right to left)
        var mirrorBefore = MirrorWidth;
        if (atStart != _loadMoreAtStart)
        {
            _childrenChanged = true; // the row moves to the other end of the children (their order is the reading order)
            if (!correct)
                host.InvalidateRenderChildren();
        }
        _loadMoreLength = length;
        _loadMoreAtStart = atStart;
        if (!correct || double.IsNaN(_arrangedLength))
            return;
        // How far the start of the window moves in the content (logical): with the start row while the start is scrolled away.
        // Scrolled away: past the padding before the row (within it, the row's place still shows).
        var logicalShift = contentStart > (_horizontal ? _padding.Left : _padding.Top) ? startDelta : 0;
        // The window in item coordinates follows: the content moved by the row, the window by the shift.
        var delta = logicalShift - startDelta;
        _top += delta;
        _bottom += delta;
        _bandTop += delta;
        _bandBottom += delta;
        if (_horizontal && host.IsRightToLeft)
        {
            // Right to left the offset counts from the left edge, so it also follows the change of the width the content is
            // mirrored in. The anchor's mirrored position changed by the same: it is not a change of the items (Reanchor).
            var mirrorDelta = MirrorWidth - mirrorBefore;
            if (_anchor >= 0 || _startAnchored)
                _anchorPosition += mirrorDelta;
            _shift += mirrorDelta - logicalShift;
        }
        else
            _shift += logicalShift;
    }

    /// <summary>
    /// Reports once per layout, as a <c>SkiaUi:</c> trace line, when it is shown without a drawn scroller above it: it then
    /// cannot scroll, and it creates only the items the surface shows (inside a native <c>ScrollView</c>, which makes the
    /// surface as tall as the list, every item). Checked only on a live surface, so trees laid out before they are complete
    /// are not reported.
    /// </summary>
    private void ReportMissingScroller()
    {
        if (_missingScrollerReported || _sizes.Count == 0)
            return;
        for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
            if (ancestor is ISkUiScrollAncestor)
                return;
        if (!host.IsShown)
            return;
        _missingScrollerReported = true;
        var advice = host.Node is SkUiView
            ? ("SkUiScrollView", "Put it inside an SkUiScrollView, or use SkUiVirtualScrollView.")
            : ("SkUiCoreScrollView", "Put it inside an SkUiCoreScrollView.");
        Trace.WriteLine($"SkiaUi: {host.DiagnosticName} has no drawn scroller ({advice.Item1}) above it: it cannot scroll, and creates only the "
            + $"items the surface shows (inside a native ScrollView, every item). {advice.Item2}");
    }

    private void ArrangeRealized()
    {
        if (double.IsNaN(_arrangedWidth))
            return;
        ArrangeLoadMoreRow();
        if (_realized.Count == 0)
            return;
        var position = PadStart + _sizes.OffsetOf(_realized[0].Index);
        foreach (var realized in _realized)
        {
            var length = _sizes.SizeOf(realized.Index);
            host.ArrangeItemView(realized.View, _horizontal
                ? new Rect(position, _padding.Top, length, _arrangedWidth)
                : new Rect(_padding.Left, position, _arrangedWidth, length));
            position += length + _sizes.Spacing;
        }
    }

    /// <summary>Places the load-more row before the items or after the last one, inside the padding.</summary>
    private void ArrangeLoadMoreRow()
    {
        var position = _loadMoreAtStart ? PadStart - _loadMoreLength : PadStart + _sizes.TotalLength;
        host.ArrangeLoadMoreRow(_horizontal
            ? new Rect(position, _padding.Top, _loadMoreLength, _arrangedWidth)
            : new Rect(_padding.Left, position, _arrangedWidth, _loadMoreLength));
    }

    void ISkUiScrollListener.OnAncestorScrollChanged()
    {
        host.OnAncestorScrolling();
        var top = _top;
        Update();
        // As the collection view: a scroll checks the end (a load that brought nothing is asked again by scrolling), not
        // other changes of the scrollers (a new viewport size). Exact: whether the pass moved the window at all.
        if (_top != top)
            CheckLoadMore();
    }

    /// <summary>Whether a scroller around the layout that scrolls along its axis is being dragged.</summary>
    public bool IsDraggedAlong
    {
        get
        {
            if (_scrollers is null)
                return false;
            foreach (var scroller in _scrollers)
                if (ScrollsAlong(scroller) && scroller.Scroller.Dragging)
                    return true;
            return false;
        }
    }

    /// <summary>Realizes and releases items for the current window outside a layout pass (scrolling, settings, prefetch frames).</summary>
    public void Update()
    {
        // Not laid out yet: the first layout realizes.
        if (!double.IsNaN(_cross) && !double.IsNaN(_arrangedWidth))
            Realize(Phase.Update, _cross);
        if (!_updating && !_measuring)
            FlushDeferredEvents();
    }

    private enum Phase
    {
        /// <summary>Measuring: realized items are measured; nothing is arranged; the caller reports the new length.</summary>
        Measure,
        /// <summary>Arranging: the caller arranges the realized items.</summary>
        Arrange,
        /// <summary>Between layouts: realized items are arranged here, and a new length asks for a layout.</summary>
        Update
    }

    private void Realize(Phase phase, double cross)
    {
        if (_updating)
            return; // a correction of the scroll offset reports back here
        _updating = true;
        try
        {
            RealizeCore(phase, cross);
        }
        finally
        {
            if (!_racing)
                _sizes.ThawEstimate(); // already thawed by a pass that finished
            _updating = false;
        }
    }

    private void RealizeCore(Phase phase, double cross)
    {
        if (_pinTask is { IsCompleted: true })
        {
            _pinTask = null;
            _pinnedAnchor = -1;
        }
        var window = ComputeWindow();
        _top = window.Top - PadStart;
        _bottom = window.Bottom - PadStart;
        _bandTop = window.BandTop - PadStart;
        _bandBottom = window.BandBottom - PadStart;
        _shift = 0;
        _startAnchored = false;
        _childrenChanged = false;
        _passStart = Stopwatch.GetTimestamp();
        _prefetched = 0;
        if (phase == Phase.Update)
            TrackMotion();
        // Items measured in this pass (or, while racing, until the motion slows down) do not move the estimate, and so the
        // anchor, until it ends: see FreezeEstimate. A far animated scroll would otherwise jump by thousands of DIPs per pass.
        var length = window.Length;
        // Racing: the motion passed more than a viewport in its last frame, or an animated ScrollToIndex is still more than two
        // viewports from its item (known before the first frame of the motion reports a speed).
        _racing = RacingTravel() > length
            || (_pinnedAnchor >= 0 && _pinnedAnchor < _sizes.Count && IsFlinging && Math.Abs(_sizes.OffsetOf(_pinnedAnchor) - _top) > 2 * length);
        _sizes.FreezeEstimate();
        ChooseAnchor();
        if (phase == Phase.Measure)
            ApplyLoadMoreRow(correct: true);

        // Measuring: a new width forgets every size; realized items measure again (cached unless their content changed).
        if (phase == Phase.Measure)
        {
            if (cross != _cross)
            {
                _cross = cross;
                ForgetSizes();
            }
            foreach (var realized in _realized)
                MeasureItem(realized.Index, realized.View);
            Reanchor();
        }

        if (!host.IsVisible || double.IsNaN(_cross))
        {
            ReleaseAll(recycle: true);
            Finish(phase, complete: true);
            return;
        }

        var flinging = IsFlinging;
        // A render-thread motion passing more than a viewport per frame (a far animated scroll, the fastest flings) shows
        // each item for a frame at most: prefetched items would never show, so only what shows is created, also in the
        // relayouts of the same frame.
        var racing = _racing;
        var flingAhead = flinging && !racing ? Math.Min(Math.Abs(_velocity) * FlingLookahead, 2 * length) : 0;
        var ahead = racing ? 0 : (_prefetchDistance >= 0 ? _prefetchDistance : _prefetchFactor * length) + flingAhead;
        var behind = racing ? 0 : _prefetchBehindFactor * length;
        var (down, up) = _direction >= 0 ? (ahead, behind) : (behind, ahead);
        var release = Math.Max(_releaseFactor * length, Math.Max(ahead, behind) + length / 2);

        ReleaseOutside(_top - release, _bottom + release);
        // What shows is created at once. While scrolling, that is prefetch falling behind: the next budgets grow.
        var realizedBefore = _realizedCount;
        Cover(0, 0, budgeted: false);
        _passMoving = IsScrolling;
        if (_passMoving && racing)
            _boost = 1; // creating what shows is all there is to do: not prefetch falling behind
        else if (_passMoving)
            _boost = _realizedCount != realizedBefore ? Math.Min(MaxBoost, _boost * 2) : Math.Max(1, _boost * 0.9);
        else
            _boost = 1;
        // Prefetch in the scroll direction first, within the budget.
        _passBudget = _prefetchBudget ?? TimeSpan.FromMilliseconds(SkUiVirtualStackEngine.AutomaticBudget(
            host.AnimationClock.FrameInterval.TotalMilliseconds, _passMoving, _velocity, _sizes.Estimate, _itemCost, _boost));
        _passStart = Stopwatch.GetTimestamp();
        var complete = _direction >= 0
            ? Cover(0, down, budgeted: true) && Cover(up, down, budgeted: true)
            : Cover(up, 0, budgeted: true) && Cover(up, down, budgeted: true);

        Finish(phase, complete);
    }

    private void Finish(Phase phase, bool complete)
    {
        ReportMissingScroller();
        // The average of the items measured in this pass applies now, as one correction (after a racing motion slowed down).
        if (!_racing)
        {
            _sizes.ThawEstimate();
            Reanchor();
        }
        if (_shift != 0)
            CorrectScroll(_shift);
        if (complete)
            StopPrefetchTick();
        else
            StartPrefetchTick();
        if (_childrenChanged)
        {
            _childrenChanged = false;
            host.InvalidateRenderChildren();
        }
        UpdateVisibleRange();
        if (phase == Phase.Measure)
            return;
        if (phase == Phase.Update)
            ArrangeRealized();
        // The extent changed (measured items, discovered ones): the scrollers lay out again before the next frame.
        if (_sizes.TotalLength + PadMain != _reportedLength)
            host.InvalidateMeasureFromChild();
    }

    /// <summary>
    /// Realizes items until the realized range covers the window widened by <paramref name="above"/> and
    /// <paramref name="below"/>, from its ends. Budgeted: stops once the prefetch budget is used up (after at least one
    /// item per pass); returns whether the range is covered.
    /// </summary>
    private bool Cover(double above, double below, bool budgeted)
    {
        while (true)
        {
            var start = Math.Max(0, _top - above);
            var end = _bottom + below;
            if (end <= start)
                return true;
            int next;
            bool atEnd;
            if (_realized.Count == 0)
            {
                if (_sizes.Count == 0 ? !CanRealize(0) : start >= _sizes.TotalLength && !CanRealize(_sizes.Count))
                    return true;
                next = _sizes.Count == 0 ? 0 : Math.Min(_sizes.IndexAt(start), _sizes.Count - 1);
                if (start >= _sizes.TotalLength && CanRealize(_sizes.Count))
                    next = _sizes.Count;
                atEnd = true;
            }
            else
            {
                var last = _realized[^1].Index;
                var first = _realized[0].Index;
                if (_sizes.OffsetOf(last) + _sizes.SizeOf(last) < end && CanRealize(last + 1))
                {
                    next = last + 1;
                    atEnd = true;
                }
                else if (first > 0 && _sizes.OffsetOf(first) > start)
                {
                    next = first - 1;
                    atEnd = false;
                }
                else
                {
                    return true;
                }
            }
            if (budgeted && _prefetched > 0 && Stopwatch.GetElapsedTime(_passStart) >= _passBudget)
                return false;
            if (!RealizeAt(next, atEnd))
            {
                // The end of an endless list was found: nothing more below, items above may still be missing.
                if (atEnd && !_hasMoreItems && _realized.Count > 0)
                    continue;
                return true;
            }
            if (budgeted)
                _prefetched++;
            if (_anchor < 0)
                ChooseAnchor();
            else
                Reanchor();
        }
    }

    private void ReleaseOutside(double start, double end)
    {
        while (_realized.Count > 0 && _sizes.OffsetOf(_realized[^1].Index) > end)
            ReleaseAt(_realized.Count - 1);
        while (_realized.Count > 0 && _sizes.OffsetOf(_realized[0].Index) + _sizes.SizeOf(_realized[0].Index) < start)
            ReleaseAt(0);
        if (_anchor >= 0 && PositionOf(_anchor) < 0 && _pinnedAnchor < 0)
            ChooseAnchor();
    }

    /// <summary>The anchor of this pass: a pinned target, else the first realized item that shows (unless the start of the items shows).</summary>
    private void ChooseAnchor()
    {
        // A start that stayed in place: what the items grew by so far in this pass, before the anchor changes.
        if (_anchor < 0 && _startAnchored)
            Reanchor();
        _anchor = -1;
        if (_pinnedAnchor >= 0 && _pinnedAnchor < _sizes.Count)
            _anchor = _pinnedAnchor;
        else if ((_top > 0 || AnchorsAtStart) && _bottom > _top)
            foreach (var realized in _realized)
            {
                if (_sizes.OffsetOf(realized.Index) + _sizes.SizeOf(realized.Index) <= _top)
                    continue;
                if (_sizes.OffsetOf(realized.Index) < _bottom)
                    _anchor = realized.Index;
                break;
            }
        if (_anchor >= 0)
        {
            _anchorStart = _sizes.OffsetOf(_anchor);
            _anchorPosition = AnchorPosition(_anchor);
        }
        // Right to left the start of the items is their right edge: while it shows, the items grow to the left of it.
        _startAnchored = _anchor < 0 && _horizontal && host.IsRightToLeft && host.Frame.Width > 0 && _top <= 0 && !AnchorsAtStart;
        if (_startAnchored)
            _anchorPosition = MirrorWidth;
    }

    /// <summary>
    /// Sizes changed: the window follows the anchor's offset, and at the end of the pass the scroll offset follows where it
    /// shows (sizes before it; right to left also after it, which widen the content to its left).
    /// </summary>
    private void Reanchor()
    {
        if (_anchor < 0)
        {
            if (_startAnchored)
            {
                var width = MirrorWidth;
                _shift += width - _anchorPosition;
                _anchorPosition = width;
            }
            return;
        }
        var start = _sizes.OffsetOf(_anchor);
        var position = _horizontal && host.IsRightToLeft ? MirrorWidth - start : start; // AnchorPosition, from the offset at hand
        _shift += position - _anchorPosition;
        _anchorPosition = position;
        var delta = start - _anchorStart;
        // Exact: an unchanged offset leaves the window as it is.
        if (delta == 0)
            return;
        _anchorStart = start;
        _top += delta;
        _bottom += delta;
        _bandTop += delta;
        _bandBottom += delta;
    }

    /// <summary>
    /// Corrects <paramref name="scroller"/>'s offset for a change elsewhere in its content (a collection view's load-more row)
    /// that moves this layout with the coming arrange as much as the offset: the window it sees then is the one it sees now,
    /// so it does not realize for the offset meanwhile, while its frame is still the old one.
    /// </summary>
    public void CorrectScrollForMove(ISkUiScrollAncestor scroller, double dx, double dy)
    {
        var updating = _updating;
        _updating = true; // as for its own corrections: Realize ignores the offset change reported back
        try
        {
            scroller.Scroller.CorrectOffset(dx, dy);
        }
        finally
        {
            _updating = updating;
        }
    }

    /// <summary>Moves the innermost scroller along the axis by <paramref name="delta"/> (scroll anchoring).</summary>
    private void CorrectScroll(double delta)
    {
        for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
            if (ancestor is ISkUiScrollAncestor scroller && ScrollsAlong(scroller))
            {
                if (_horizontal)
                    scroller.Scroller.CorrectOffset(delta, 0);
                else
                    scroller.Scroller.CorrectOffset(0, delta);
                return;
            }
    }

    /// <summary>
    /// What can show, in this layout's coordinates: the intersection of every ancestor scroller's viewport (and the surface),
    /// with the innermost viewport's length (for prefetch distances). Before the first arrange, positions are unknown and
    /// taken as the start of each parent. Without any bound, nothing shows. The band is the part of it left uncovered by the
    /// scrollers' insets (<see cref="SkUiScrollController.Cover"/>).
    /// </summary>
    private (double Top, double Bottom, double Length, double BandTop, double BandBottom) ComputeWindow()
    {
        // Along the axis, in physical coordinates (frames are mirrored in right-to-left layouts).
        double top = double.NegativeInfinity, bottom = double.PositiveInfinity, length = double.PositiveInfinity;
        double bandTop = double.NegativeInfinity, bandBottom = double.PositiveInfinity;
        double y = 0;
        var node = host.Node;
        while (Parent(node) is { } parent)
        {
            var frame = FrameOf(node);
            var frameLength = _horizontal ? frame.Width : frame.Height;
            // A scroller's content is where its coming arrange puts it: the offset already moved with a changed inset, and a
            // pass that runs before that arrange (a changed measure, changed items) must not read a window off by the change.
            if (frameLength >= 0)
                y += (_horizontal ? frame.X : frame.Y) + (parent is ISkUiScrollAncestor arranged ? arranged.Scroller.PendingCoverShift(_horizontal) : 0);
            else if (parent is ISkUiScrollAncestor unarranged)
                y += CoverAlong(unarranged).Before;
            if (parent is ISkUiScrollAncestor scroller)
            {
                var (offset, viewport) = scroller.WindowAlong(_horizontal);
                top = Math.Max(top, offset - y);
                bottom = Math.Min(bottom, offset + viewport - y);
                length = Math.Min(length, viewport);
                var (before, after) = CoverAlong(scroller);
                bandTop = Math.Max(bandTop, offset + before - y);
                bandBottom = Math.Min(bandBottom, offset + viewport - after - y);
                y -= offset;
            }
            node = parent;
        }
        var rootFrame = FrameOf(node);
        var rootLength = _horizontal ? rootFrame.Width : rootFrame.Height;
        if (rootLength > 0)
        {
            top = Math.Max(top, -y);
            bottom = Math.Min(bottom, rootLength - y);
            length = Math.Min(length, rootLength);
            bandTop = Math.Max(bandTop, -y);
            bandBottom = Math.Min(bandBottom, rootLength - y);
        }
        if (double.IsInfinity(length))
            return (0, 0, 0, 0, 0);
        bottom = Math.Max(top, bottom);
        bandBottom = Math.Max(bandTop, bandBottom);
        // Right to left, items run from the layout's right edge: the window in item coordinates is mirrored.
        if (_horizontal && host.IsRightToLeft && host.Frame.Width > 0)
        {
            var width = MirrorWidth;
            (top, bottom) = (width - bottom, width - top);
            (bandTop, bandBottom) = (width - bandBottom, width - bandTop);
        }
        return (top, bottom, length, bandTop, bandBottom);
    }

    /// <summary>What covers a scroller's viewport before and after the content along the axis.</summary>
    private (double Before, double After) CoverAlong(ISkUiScrollAncestor scroller)
    {
        var cover = scroller.Scroller.Cover;
        return _horizontal ? (cover.Left, cover.Right) : (cover.Top, cover.Bottom);
    }

    private bool IsFlinging
    {
        get
        {
            for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
                if (ancestor is ISkUiScrollAncestor { Scroller.IsMotionRunning: true })
                    return true;
            return false;
        }
    }

    /// <summary>How far the innermost ancestor scroller's render-thread motion moves per frame (0 without one).</summary>
    private double RacingTravel()
    {
        for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
            if (ancestor is ISkUiScrollAncestor { Scroller.IsMotionRunning: true } scroller)
                return scroller.Scroller.MotionTravel;
        return 0;
    }

    /// <summary>An ancestor scroller is dragged, flung or animated.</summary>
    private bool IsScrolling
    {
        get
        {
            for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
                if (ancestor is ISkUiScrollAncestor { Scroller.IsMoving: true })
                    return true;
            return false;
        }
    }

    /// <summary>The prefetch budget of the last pass (tests, diagnostics, demo status).</summary>
    public TimeSpan LastPrefetchBudget => _passBudget;

    /// <summary>What realizing an item has cost here, in ms (moving average; NaN before the first).</summary>
    public double ItemCost => _itemCost;

    /// <summary>Follows the window's movement: the scroll direction, and its speed while a fling runs.</summary>
    private void TrackMotion()
    {
        var now = Stopwatch.GetTimestamp();
        if (!double.IsNaN(_lastTop) && _top != _lastTop)
        {
            _direction = _top > _lastTop ? 1 : -1;
            var seconds = Stopwatch.GetElapsedTime(_lastTopTime, now).TotalSeconds;
            var velocity = seconds > 0 ? (_top - _lastTop) / seconds : 0;
            _velocity = seconds > 0.1 ? 0 : (_velocity + velocity) / 2;
        }
        _lastTop = _top;
        _lastTopTime = now;
    }

    /// <summary>How much of an item must show for it to count as visible, in DIPs.</summary>
    private const double VisibleSliver = 0.5;

    private void UpdateVisibleRange()
    {
        int first = -1, last = -1;
        if (_sizes.Count > 0 && _bottom > _top && _bottom > 0 && _top < _sizes.TotalLength)
        {
            // An item showing less than half a DIP does not count (offsets far down a list are floats on the render thread).
            first = _sizes.IndexAt(Math.Max(0, Math.Min(_top + VisibleSliver, _bottom - VisibleSliver)));
            last = _sizes.IndexAt(Math.Max(0, Math.Max(_bottom - VisibleSliver, _top + VisibleSliver)));
        }
        if (first != FirstVisibleIndex || last != LastVisibleIndex)
        {
            FirstVisibleIndex = first;
            LastVisibleIndex = last;
            Raise(() => host.OnVisibleRangeChanged(first, last));
        }
        int firstInBand = -1, lastInBand = -1;
        if (_sizes.Count > 0 && _bandBottom > _bandTop && _bandBottom > 0 && _bandTop < _sizes.TotalLength)
        {
            firstInBand = _sizes.IndexAt(Math.Max(0, Math.Min(_bandTop + VisibleSliver, _bandBottom - VisibleSliver)));
            lastInBand = _sizes.IndexAt(Math.Max(0, Math.Max(_bandBottom - VisibleSliver, _bandTop + VisibleSliver)));
        }
        if (firstInBand == FirstIndexInBand && lastInBand == LastIndexInBand)
            return;
        FirstIndexInBand = firstInBand;
        LastIndexInBand = lastInBand;
        if (BandIndicesChanged is not null)
            Raise(() => BandIndicesChanged?.Invoke());
        // What shows changed: the automatic load-more modes check the end after the pass (the command may change the items).
        if (host.WatchesLoadMore)
            Raise(_checkLoadMore ??= CheckLoadMore);
        // Checked when what shows changes, not when items are added: a page appended item by item fires once. An item behind a
        // bar has not been reached yet.
        if (_remainingItemsThreshold >= 0 && lastInBand >= 0 && lastInBand >= _sizes.Count - 1 - _remainingItemsThreshold && _thresholdCount != _sizes.Count)
        {
            _thresholdCount = _sizes.Count;
            Raise(host.OnRemainingItemsThresholdReached);
        }
    }

    /// <summary>Asks for more items when an automatic mode is on and the end shows; not inside a layout pass.</summary>
    private void CheckLoadMore()
    {
        if (!_updating && !_measuring)
            host.CheckLoadMore();
    }

    /// <summary>A load-more setting changed: checks the end now, or after the pass in progress (a <c>CanExecuteChanged</c> raised while items bind).</summary>
    public void RequestLoadMoreCheck()
    {
        if (_updating || _measuring)
            Raise(_checkLoadMore ??= CheckLoadMore);
        else
            host.CheckLoadMore();
    }

    /// <summary>
    /// Raises an event now, or once the realization pass ends (after the arrange when measuring): handlers may change the
    /// items or the layout, which a pass in progress (or a measure) would lose.
    /// </summary>
    private void Raise(Action raise)
    {
        if (_measuring || _updating)
            (_deferredEvents ??= []).Add(raise);
        else
            raise();
    }

    private void FlushDeferredEvents()
    {
        if (_deferredEvents is not { Count: > 0 } events)
            return;
        var pending = events.ToArray();
        events.Clear();
        foreach (var raise in pending)
            raise();
    }

    #endregion

    #region Prefetch frames

    /// <summary>Continues prefetch on the next UI frames (the surface's animation clock).</summary>
    private void StartPrefetchTick()
    {
        if (_prefetchTick is not null)
            return;
        _startingTick = true;
        try
        {
            _prefetchTick = host.AnimationClock.Start(_ =>
            {
                if (!_startingTick)
                    Update();
            }, TimeSpan.FromSeconds(1), repeat: true);
        }
        finally
        {
            _startingTick = false;
        }
    }

    private void StopPrefetchTick()
    {
        var tick = _prefetchTick;
        _prefetchTick = null;
        tick?.Dispose();
    }

    /// <summary>The layout's animation root changed: a clock of the previous root no longer ticks it, and it follows the scrollers it is under now.</summary>
    public void OnAnimationRootChanged(bool detached)
    {
        StopPrefetchTick();
        RegisterWithScrollers(detached);
    }

    /// <summary>Follows every ancestor scroller (registered there, so nothing is walked on each offset change).</summary>
    private void RegisterWithScrollers(bool detached)
    {
        if (_scrollers is { Count: > 0 } previous)
        {
            foreach (var scroller in previous)
                scroller.UnregisterScrollListener(this);
            previous.Clear();
        }
        if (detached)
            return;
        for (var ancestor = Parent(host.Node); ancestor is not null; ancestor = Parent(ancestor))
            if (ancestor is ISkUiScrollAncestor scroller)
            {
                scroller.RegisterScrollListener(this);
                (_scrollers ??= []).Add(scroller);
            }
    }

    #endregion

    #region Scrolling to an item

    /// <summary>Scrolls the innermost scroller along the axis so the item at <paramref name="index"/> shows at <paramref name="position"/>.</summary>
    public Task ScrollToIndex(int index, ScrollToPosition position, bool animated, bool afterLayout)
    {
        if (!Enum.IsDefined(position))
            throw new ArgumentOutOfRangeException(nameof(position));
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        ISkUiScrollAncestor? target = null;
        for (var ancestor = Parent(host.Node); ancestor is not null && target is null; ancestor = Parent(ancestor))
            if (ancestor is ISkUiScrollAncestor scroller && ScrollsAlong(scroller))
                target = scroller;
        if (target is null)
            return Task.CompletedTask;
        var controller = target.Scroller;
        // The item keeps its place on screen while items before it are measured, also on the way there.
        _pinnedAnchor = index;
        _pinTask = null;
        var request = _scrollTarget = new ScrollTarget(index);
        // The layout measuring the item asked for may wait for the end of an update batch (StartUpdating): it is still pending.
        var task = controller.ScrollToTargetAsync(() => OffsetOfItem(target, controller, request.Index, position), animated, afterLayout,
            () => !host.HasValidMeasure);
        if (task.IsCompleted)
            _pinnedAnchor = -1;
        else
            _pinTask = task;
        return task;
    }

    private Point OffsetOfItem(ISkUiScrollAncestor scroller, SkUiScrollController controller, int index, ScrollToPosition position)
    {
        if (index < 0 || index >= _sizes.Count)
            return new Point(controller.X, controller.Y);
        EnsureMeasured(index);
        return OffsetOfItem(SkUiScrollController.GetContentBounds(scroller, host.Node) ?? Rect.Zero, controller, index, position);
    }

    /// <summary>The most snap points listed at once (a fling across a long list of small rows).</summary>
    private const int MaxSnapPoints = 4096;

    /// <summary>
    /// Adds the scroller offsets at which the items reach the viewport's start, center or end (<paramref name="alignment"/>)
    /// between <paramref name="from"/> and <paramref name="to"/> to <paramref name="points"/>: snap points of a list (MAUI's
    /// items layout). Sizes are the measured ones, else estimated; nothing is realized or measured for it.
    /// </summary>
    public void AddSnapOffsets(ISkUiScrollAncestor scroller, SnapPointsAlignment alignment, double from, double to, List<double> points)
    {
        if (_sizes.Count == 0 || SkUiScrollController.GetContentBounds(scroller, host.Node) is not { } origin)
            return;
        var controller = scroller.Scroller;
        var viewport = _horizontal ? controller.Viewport.Width : controller.Viewport.Height;
        // The items' range (item coordinates) that can line up with the viewport somewhere between the two offsets.
        double low, high;
        if (_horizontal && host.IsRightToLeft)
            (low, high) = (origin.X + MirrorWidth - PadStart - to - viewport, origin.X + MirrorWidth - PadStart - from + viewport);
        else
        {
            var start = (_horizontal ? origin.X : origin.Y) + PadStart;
            (low, high) = (from - viewport - start, to + viewport - start);
        }
        var first = _sizes.IndexAt(Math.Max(0, low));
        var last = Math.Min(_sizes.IndexAt(Math.Max(0, high)), first + MaxSnapPoints - 1);
        var position = alignment switch
        {
            SnapPointsAlignment.Center => ScrollToPosition.Center,
            SnapPointsAlignment.End => ScrollToPosition.End,
            _ => ScrollToPosition.Start
        };
        for (var index = first; index <= last && index < _sizes.Count; index++)
        {
            var offset = OffsetOfItem(origin, controller, index, position);
            points.Add(_horizontal ? offset.X : offset.Y);
        }
    }

    private Point OffsetOfItem(Rect origin, SkUiScrollController controller, int index, ScrollToPosition position)
    {
        // Room for what covers the start of the list besides the scroller's insets (a sticky group header).
        var extra = ScrollTargetInset?.Invoke(index) ?? 0;
        var start = PadStart + _sizes.OffsetOf(index) - extra;
        var length = _sizes.SizeOf(index) + extra;
        if (!_horizontal)
        {
            var item = new Rect(origin.X + _padding.Left, origin.Y + start, Math.Max(0, origin.Width - _padding.HorizontalThickness), length);
            return new Point(controller.X, controller.GetOffsetFor(item, position).Y);
        }
        // Right to left, the item's start is its right edge: mirrored into the layout's bounds, with Start and End swapped.
        var rightToLeft = host.IsRightToLeft;
        var x = rightToLeft ? origin.X + MirrorWidth - start - length : origin.X + start;
        if (rightToLeft)
            position = position switch { ScrollToPosition.Start => ScrollToPosition.End, ScrollToPosition.End => ScrollToPosition.Start, _ => position };
        var rect = new Rect(x, origin.Y + _padding.Top, length, Math.Max(0, origin.Height - _padding.VerticalThickness));
        return new Point(controller.GetOffsetFor(rect, position).X, controller.Y);
    }

    /// <summary>Gives the item at <paramref name="index"/> its measured size now (a list control sizing what covers a scroll target).</summary>
    public void EnsureItemMeasured(int index)
    {
        if (index >= 0 && index < _sizes.Count)
            EnsureMeasured(index);
    }

    /// <summary>Gives the item at <paramref name="index"/> its measured size: a view measured off the layout and recycled.</summary>
    private void EnsureMeasured(int index)
    {
        if (_sizes.IsMeasured(index) || PositionOf(index) >= 0 || double.IsNaN(_cross))
            return;
        if (!TryCreate(index, out var view, out var key, out _))
            return;
        var anchor = CaptureAnchor();
        MeasureItem(index, view);
        Reanchor(anchor.Index, anchor.Start);
        host.UnbindItemView(index, view);
        if (key is not null)
        {
            if (!_pool.TryGetValue(key, out var pooled))
                _pool[key] = pooled = new Stack<TView>();
            pooled.Push(view);
        }
        host.InvalidateMeasureFromChild();
    }

    #endregion

    private readonly record struct Realized(int Index, TView View, object? Key, object? Item);
}
