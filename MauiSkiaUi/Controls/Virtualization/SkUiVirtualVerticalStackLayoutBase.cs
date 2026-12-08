using System.Diagnostics;
using System.Windows.Input;
using MauiSkiaUi.Rendering;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// The engine of a drawn vertical list whose item views are created on demand: only the items near what its ancestor
/// scrollers show exist (the visible window, the intersection of every ancestor <see cref="SkUiScrollView"/>'s viewport,
/// plus prefetch). Derive from it for a list control of your own, with only the API it needs: the subclass says how many
/// items there are (<see cref="ResetItems"/>, <see cref="InsertItems"/>, <see cref="RemoveItems"/>, …), creates their views
/// (<see cref="CreateItemView"/>) and shows an item in a view (<see cref="BindItemView"/>); the base class decides which
/// items exist, measures, arranges, recycles views per <see cref="GetRecycleKey"/>, keeps what shows in place, and scrolls.
/// <see cref="SkUiVirtualVerticalStackLayout"/> is the subclass for <c>ItemsSource</c> / <c>ItemTemplate</c> and item
/// factories.
/// </summary>
/// <remarks>
/// <para>
/// <b>It needs a drawn scroller above it.</b> The layout does not scroll; it follows the <see cref="SkUiScrollView"/>s
/// around it: put it in one (as its content, or below a header or other content in a scrolled page, also nested in
/// another list), or use <see cref="SkUiVirtualScrollView"/>, a scroll view with one inside, for a plain list. Without a
/// drawn scroller it cannot scroll and creates only the items the surface shows; inside a native MAUI <c>ScrollView</c>
/// (around the surface) the surface is as tall as the list, so every item is created. Shown that way, the layout reports
/// it once as a <c>SkiaUi:</c> trace line.
/// </para>
/// <para>
/// <b>Indexed extent</b> (FR-21 mode A): every item keeps its index and its place in the content, so the scroll offset,
/// the scroll bar and <see cref="ScrollToIndex"/> stay meaningful. Each item may have a different size: realized items are
/// measured, and their sizes are kept after they are released; items not measured yet are estimated
/// (<see cref="EstimatedItemSize"/>, else the average of the measured ones). <see cref="ItemExtent"/> gives every item the
/// same size (the fast path: nothing is estimated). When items before the first visible one change size (they are
/// measured, inserted or removed), the scroll offset moves with them, also during a fling, so what shows stays in place
/// (scroll anchoring).
/// </para>
/// <para>
/// <b>Prefetch, budget and recycling:</b> visible items are created at once; items up to <see cref="PrefetchFactor"/>
/// viewport lengths ahead (in the scroll direction, further while a fling runs) and <see cref="PrefetchBehindFactor"/> behind
/// are created within a per-frame UI-thread budget, chosen automatically from the frame rate, the measured cost of items
/// and the scroll speed (<see cref="PrefetchBudget"/>). Items further than <see cref="ReleaseFactor"/> viewport
/// lengths are released; views with a recycle key are kept and rebound to another item instead of created again.
/// Scrolling never re-records or remeasures items that stay.
/// </para>
/// <para>
/// <b>Deriving.</b> Override <see cref="CreateItemView"/> (and usually <see cref="GetRecycleKey"/> and
/// <see cref="BindItemView"/>), and report the items: <see cref="ResetItems"/> when they are replaced (also first),
/// <see cref="InsertItems"/>, <see cref="RemoveItems"/>, <see cref="ReplaceItems"/> and <see cref="MoveItems"/> for changes
/// (only the items they touch are realized or released), <see cref="HasMoreItems"/> for a list whose length is unknown.
/// Item views are drawn, unparented <see cref="ISkUiView"/>s; the layout attaches, measures, arranges and releases them.
/// Calls come on the UI thread, while scrolling and laying out: keep them cheap and do not change the items from them.
/// </para>
/// <code>
/// public sealed class ContactList : SkUiVirtualVerticalStackLayoutBase
/// {
///     private IReadOnlyList&lt;Contact&gt; _contacts = [];
///
///     public void Show(IReadOnlyList&lt;Contact&gt; contacts) { _contacts = contacts; ResetItems(contacts.Count); }
///
///     protected override object? GetRecycleKey(int index) => _contacts[index].IsGroup ? "header" : "row";
///
///     protected override ISkUiView CreateItemView(int index, object? recycleKey) =>
///         recycleKey is "header" ? new SkUiLabel { FontSize = 13 } : new ContactRow();
///
///     protected override void BindItemView(int index, ISkUiView view, object? recycleKey)
///     {
///         if (view is SkUiLabel header) header.Text = _contacts[index].Name;
///         else ((ContactRow)view).Show(_contacts[index]);
///     }
/// }
/// </code>
/// </remarks>
public abstract partial class SkUiVirtualVerticalStackLayoutBase : SkUiView, ISkUiScrollListener, ISkUiPadded
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiVirtualVerticalStackLayoutBase);

    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    /// <summary>How far ahead a running fling's travel is predicted, in seconds.</summary>
    private const double FlingLookahead = 0.1;

    private readonly SkUiVirtualItemSizes _sizes = new();
    private readonly List<Realized> _realized = []; // contiguous indices, ascending
    private readonly Dictionary<object, Stack<ISkUiView>> _pool = [];
    private bool _hasMoreItems;
    private Thickness _padding;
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
    private double _reportedLength = double.NaN; // height of the last measure
    private double _arrangedLength = double.NaN; // the measured height the frame was last arranged for
    private bool _measuring;
    private bool _updating;
    private List<Action>? _deferredEvents;
    private List<SkUiScrollView>? _scrollers;
    private IDisposable? _prefetchTick;
    private bool _startingTick;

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

    /// <summary>Creates a layout without items (<see cref="ResetItems"/> gives it some).</summary>
    protected SkUiVirtualVerticalStackLayoutBase() => HwAccelerated = true;

    #region Properties

    /// <summary>Bindable property for <see cref="ItemSpacing"/>.</summary>
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnSizingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._sizes.Spacing = (double)value));

    /// <summary>Gap between items in DIPs.</summary>
    public double ItemSpacing { get => (double)GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }

    /// <summary>Bindable property for <see cref="Padding"/>.</summary>
    public static readonly BindableProperty PaddingProperty = BindableProperty.Create(nameof(Padding), typeof(Thickness), BindableDeclaringType, default(Thickness),
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnPaddingChanged((Thickness)value));

    /// <summary>Space around the items in DIPs.</summary>
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    /// <summary>Bindable property for <see cref="ItemExtent"/>.</summary>
    public static readonly BindableProperty ItemExtentProperty = BindableProperty.Create(nameof(ItemExtent), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnSizingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._sizes.FixedExtent = (double)value, forget: true));

    /// <summary>
    /// When positive, the size of every item along the stack in DIPs (its height; its width when horizontal), at which items
    /// are measured and arranged: the fast path, where item positions are known without measuring and nothing is estimated.
    /// 0 (default): each item is as long as it measures.
    /// </summary>
    public double ItemExtent { get => (double)GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }

    /// <summary>Bindable property for <see cref="EstimatedItemSize"/>.</summary>
    public static readonly BindableProperty EstimatedItemSizeProperty = BindableProperty.Create(nameof(EstimatedItemSize), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnSizingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._sizes.EstimatedSize = (double)value));

    /// <summary>
    /// The size along the stack (height; width when horizontal) assumed for items not measured yet, in DIPs (the extent, the
    /// scroll bar and <see cref="ScrollToIndex"/> use it). 0 (default): the average size of the items measured so far.
    /// Measured items always use their own size.
    /// </summary>
    public double EstimatedItemSize { get => (double)GetValue(EstimatedItemSizeProperty); set => SetValue(EstimatedItemSizeProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchFactor"/>.</summary>
    public static readonly BindableProperty PrefetchFactorProperty = BindableProperty.Create(nameof(PrefetchFactor), typeof(double), BindableDeclaringType, 1d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnWindowSettingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._prefetchFactor = (double)value));

    /// <summary>
    /// How far ahead of the visible window (in the scroll direction) items are created before they show, in viewport
    /// lengths (default 1). A running fling adds the distance it is about to travel. <see cref="PrefetchDistance"/>, when
    /// set, is used instead.
    /// </summary>
    public double PrefetchFactor { get => (double)GetValue(PrefetchFactorProperty); set => SetValue(PrefetchFactorProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchDistance"/>.</summary>
    public static readonly BindableProperty PrefetchDistanceProperty = BindableProperty.Create(nameof(PrefetchDistance), typeof(double), BindableDeclaringType, -1d,
        validateValue: IsValidPrefetchDistance,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnWindowSettingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._prefetchDistance = (double)value));

    /// <summary>
    /// How far ahead of the visible window (in the scroll direction) items are created before they show, in DIPs, instead of
    /// <see cref="PrefetchFactor"/>'s viewport lengths: the same distance in every viewport (a list whose height changes with
    /// the window, rows of a known size). -1 (default): <see cref="PrefetchFactor"/> decides. A running fling adds the
    /// distance it is about to travel, as for the factor. Other negative values and non-finite ones are refused (the property
    /// keeps its value).
    /// </summary>
    public double PrefetchDistance { get => (double)GetValue(PrefetchDistanceProperty); set => SetValue(PrefetchDistanceProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchBehindFactor"/>.</summary>
    public static readonly BindableProperty PrefetchBehindFactorProperty = BindableProperty.Create(nameof(PrefetchBehindFactor), typeof(double), BindableDeclaringType, 0.5,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnWindowSettingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._prefetchBehindFactor = (double)value));

    /// <summary>How far behind the visible window (against the scroll direction) items are kept created, in viewport lengths (default 0.5).</summary>
    public double PrefetchBehindFactor { get => (double)GetValue(PrefetchBehindFactorProperty); set => SetValue(PrefetchBehindFactorProperty, value); }

    /// <summary>Bindable property for <see cref="ReleaseFactor"/>.</summary>
    public static readonly BindableProperty ReleaseFactorProperty = BindableProperty.Create(nameof(ReleaseFactor), typeof(double), BindableDeclaringType, 2d,
        validateValue: IsValidReleaseFactor,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnWindowSettingChanged(() => ((SkUiVirtualVerticalStackLayoutBase)view)._releaseFactor = (double)value));

    /// <summary>
    /// Items further than this many viewport lengths from the visible window are released (default 2; never less than the
    /// prefetch distance plus half a viewport). Their sizes are kept, so the extent and the scroll position do not move;
    /// views with a recycle key go back to a pool and are rebound (<see cref="GetRecycleKey"/>). <see cref="double.PositiveInfinity"/> keeps every created item.
    /// </summary>
    public double ReleaseFactor { get => (double)GetValue(ReleaseFactorProperty); set => SetValue(ReleaseFactorProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchBudget"/>.</summary>
    public static readonly BindableProperty PrefetchBudgetProperty = BindableProperty.Create(nameof(PrefetchBudget), typeof(TimeSpan?), BindableDeclaringType, null,
        validateValue: IsValidPrefetchBudget,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view)._prefetchBudget = (TimeSpan?)value);

    /// <summary>
    /// The most UI-thread time spent per frame on creating items before they show (prefetch). <c>null</c> (default): chosen
    /// automatically, each frame, from the measured frame rate, what items cost to create and how fast the list scrolls.
    /// Leave it automatic unless measurements show a reason not to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Creating an item (inflating its template, binding it, measuring it) runs on the UI thread. Items that show are always
    /// created at once, however long that takes: a gap on screen is worse than a slow frame. This budget limits only the
    /// items created ahead of time (<see cref="PrefetchFactor"/>, <see cref="PrefetchBehindFactor"/>): once a frame has
    /// spent this much time on them, prefetch stops and continues on the next frame. At least one item is created per
    /// frame, so prefetch always finishes.
    /// </para>
    /// <para>
    /// Flings and animated scrolls run on the render thread and keep their frame rate while the UI thread is busy. Too small
    /// a budget does not make them stutter: it lets prefetch fall behind a fast fling, so rows at the edge of the viewport
    /// can show blank for a frame or two. Too large a budget makes UI frames long while the list fills (taps, bindings and
    /// UI-thread animations wait).
    /// </para>
    /// <para>
    /// <b>Automatic budget.</b> The frame length is measured from the UI frames (60, 90, 120 Hz, also when the UI runs
    /// slower than the display), and the cost of an item is measured as items are realized (so expensive templates and slow
    /// devices are accounted for). While nothing scrolls, prefetch takes a quarter of a frame. While the list scrolls, it
    /// takes what the items scrolling into the prefetch area per frame cost (speed × frame length ÷ item height × item
    /// cost, with a margin), at least a quarter and at most three quarters of a frame. When items had to be created
    /// as they came into view during a scroll (prefetch fell behind), the next budgets are doubled for a while.
    /// </para>
    /// <para>
    /// <b>A fixed budget</b> replaces all of this: <see cref="TimeSpan.Zero"/> creates one prefetched item per frame
    /// (deterministic steps, e.g. tests); a large value (one second) creates everything ahead in one frame. In XAML a
    /// <see cref="TimeSpan"/> is written <c>hours:minutes:seconds</c> (<c>"0:0:0.004"</c> is 4 ms); <c>{x:Null}</c> is
    /// automatic. Negative values are refused (the property keeps its value).
    /// </para>
    /// </remarks>
    public TimeSpan? PrefetchBudget { get => (TimeSpan?)GetValue(PrefetchBudgetProperty); set => SetValue(PrefetchBudgetProperty, value); }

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

    /// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdProperty = BindableProperty.Create(nameof(RemainingItemsThreshold), typeof(int), BindableDeclaringType, -1,
        validateValue: IsValidThreshold,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnRemainingItemsThresholdChanged((int)value));

    /// <summary>
    /// When what shows changes and the last visible item is this many items (or fewer) from the end,
    /// <see cref="RemainingItemsThresholdReached"/> is raised (and its command run), once per item count: load the next page,
    /// and it fires again when the new end comes near. -1 (default) never.
    /// </summary>
    public int RemainingItemsThreshold { get => (int)GetValue(RemainingItemsThresholdProperty); set => SetValue(RemainingItemsThresholdProperty, value); }

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommand),
        typeof(ICommand), BindableDeclaringType, null);

    /// <summary>Runs with <see cref="RemainingItemsThresholdReached"/> (when it can execute).</summary>
    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommandParameter"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandParameterProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommandParameter),
        typeof(object), BindableDeclaringType, null);

    /// <summary>The parameter of <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public object? RemainingItemsThresholdReachedCommandParameter
    {
        get => GetValue(RemainingItemsThresholdReachedCommandParameterProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandParameterProperty, value);
    }

    /// <summary>The number of items known now (an endless list grows as it is scrolled; see <see cref="HasMoreItems"/>).</summary>
    public int ItemCount => _sizes.Count;

    /// <summary>The first item that shows (at least partly), or -1.</summary>
    public int FirstVisibleIndex { get; private set; } = -1;

    /// <summary>The last item that shows (at least partly), or -1.</summary>
    public int LastVisibleIndex { get; private set; } = -1;

    /// <summary>An item view was created or recycled for an item, and measured (load its images or data here).</summary>
    public event EventHandler<SkUiVirtualItemEventArgs>? ItemRealized;

    /// <summary>An item view left the layout (far from the window, or its item was removed); views with a recycle key are then recycled.</summary>
    public event EventHandler<SkUiVirtualItemEventArgs>? ItemReleased;

    /// <summary><see cref="FirstVisibleIndex"/> or <see cref="LastVisibleIndex"/> changed.</summary>
    public event EventHandler<SkUiVisibleRangeChangedEventArgs>? VisibleRangeChanged;

    /// <summary>The end of the items comes into view; see <see cref="RemainingItemsThreshold"/>.</summary>
    public event EventHandler? RemainingItemsThresholdReached;

    /// <summary>Sets <see cref="ItemSpacing"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetItemSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); ItemSpacing = value; return this; }

    /// <summary>Sets <see cref="Padding"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetPadding(Thickness value) { Padding = value; return this; }

    /// <summary>Sets <see cref="ItemExtent"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetItemExtent(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); ItemExtent = value; return this; }

    /// <summary>Sets <see cref="EstimatedItemSize"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetEstimatedItemSize(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); EstimatedItemSize = value; return this; }

    /// <summary>Sets <see cref="PrefetchDistance"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite, or negative and not -1.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetPrefetchDistance(double value)
    {
        ThrowIfNotPrefetchDistance(value, nameof(value));
        PrefetchDistance = value;
        return this;
    }

    /// <summary>Sets <see cref="QueryItemSize"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetQueryItemSize(Func<int, object?, double>? value) { QueryItemSize = value; return this; }

    /// <summary>
    /// The size of an item along the stack (its height; its width when horizontal) in DIPs, from the app, or
    /// <see cref="double.NaN"/> to measure the item's view: called with the item's index and its item (the
    /// <c>ItemsSource</c> item; <c>null</c> for factory items). Sizes known this way are known for every item before it is
    /// created, so <see cref="ScrollToIndex"/>, the extent and the scroll bar are exact in lists of items of different sizes,
    /// and items are measured and arranged at them, as with <see cref="ItemExtent"/>. Items with no size from it are
    /// measured (and estimated until then).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Asked for every item when the items are replaced or the item sizes forgotten (this property set, a new cross size such
    /// as a new width, <see cref="ItemExtent"/> or the orientation changed); for the items whose indices a change moved (an
    /// insert or a removal from its index on, a move between its two places) and for replaced items; as an item is realized; and by <see cref="RemeasureItem"/> for an item not realized.
    /// So each of these asks up to <see cref="ItemCount"/> times: keep it cheap (a lookup or a calculation, no view), all
    /// the more in long lists whose width animates or whose start changes often.
    /// </para>
    /// <para>
    /// Call <see cref="RemeasureItem"/> when the size it gives for an item changes. A size that depends on the index only
    /// follows inserts, removals and moves for items that have one: an item that had a size and now gets
    /// <see cref="double.NaN"/> keeps the old size until <see cref="RemeasureItem"/>. Negative and infinite sizes count as
    /// <see cref="double.NaN"/>. <see cref="ItemExtent"/> takes precedence over it.
    /// </para>
    /// </remarks>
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

    // Shared with SkUiVirtualScrollView, which validates its forwarded properties the same way.
    internal static bool IsValidReleaseFactor(BindableObject bindable, object? value) => value is double factor && !double.IsNaN(factor) && factor >= 0;
    internal static bool IsValidPrefetchBudget(BindableObject bindable, object? value) => value is null || (value is TimeSpan budget && budget >= TimeSpan.Zero);
    internal static bool IsValidThreshold(BindableObject bindable, object? value) => value is int threshold && threshold >= -1;
    internal static bool IsValidPrefetchDistance(BindableObject bindable, object? value) => value is double distance && IsPrefetchDistance(distance);
    private static bool IsPrefetchDistance(double value) => double.IsFinite(value) && (value >= 0 || value == -1); // exact: -1 is a sentinel

    internal static void ThrowIfNotPrefetchDistance(double value, string name)
    {
        if (!IsPrefetchDistance(value))
            throw new ArgumentOutOfRangeException(name, value, "Must be a finite, non-negative distance in DIPs, or -1 for the prefetch factor.");
    }

    private void OnPaddingChanged(Thickness value)
    {
        _padding = value;
        InvalidateMeasureOverride();
    }

    private void OnSizingChanged(Action apply, bool forget = false)
    {
        apply();
        if (forget)
            ForgetSizes();
        InvalidateMeasureOverride();
    }

    /// <summary>
    /// Forgets every measured size, and the size taken from the first item (<see cref="SizesFromFirstItem"/>); the sizes
    /// <see cref="QueryItemSize"/> gives are asked for again.
    /// </summary>
    private void ForgetSizes()
    {
        _sizes.ForgetAll();
        _sizes.FixedExtent = ItemExtent;
        QuerySizes(0, _sizes.Count);
    }

    /// <summary>The size <see cref="QueryItemSize"/> gives the item at <paramref name="index"/>, or <see cref="double.NaN"/> (none, or <see cref="ItemExtent"/> decides).</summary>
    private double QueriedSize(int index)
    {
        if (_queryItemSize is not { } query || _sizes.FixedExtent > 0 || index < 0 || index >= _sizes.Count)
            return double.NaN;
        var size = query(index, GetItem(index));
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

    private void OnRemainingItemsThresholdChanged(int value)
    {
        _remainingItemsThreshold = value;
        _thresholdCount = -1;
        Update();
    }

    /// <summary>
    /// Items follow each other from left to right (from right to left in right-to-left layouts) instead of top to bottom,
    /// following the horizontal scrollers around the layout: sizes, offsets and the window are along X, and items are
    /// measured at the layout's height. For list controls built on the engine (a collection view's orientation).
    /// </summary>
    internal bool IsHorizontal
    {
        get => _horizontal;
        set
        {
            if (_horizontal == value)
                return;
            _horizontal = value;
            _cross = double.NaN;
            ForgetSizes();
            RegisterWithScrollers(Parent is null);
            InvalidateMeasureOverride();
        }
    }

    /// <summary>
    /// What shows stays in place when items are inserted or resized before it also while the start of the items shows (by
    /// default inserted items then push the others along): a list that loads older items at its start (a chat).
    /// </summary>
    internal bool AnchorsAtStart { get; set; }

    /// <summary>
    /// Inserted, removed and moved items do not move the scroll offset: what shows moves with them instead of staying in
    /// place (a collection view's <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>). Items resized as they are measured
    /// still keep what shows in place.
    /// </summary>
    internal bool KeepsScrollOffset { get; set; }

    /// <summary>
    /// Room that must stay free before an item scrolled to (<see cref="ScrollToIndex"/>) besides the scroller's insets: a
    /// sticky group header over the list, as high as it is for that item. <c>null</c>: none.
    /// </summary>
    internal Func<int, double>? ScrollTargetInset { get; set; }

    /// <summary>The first item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    internal int FirstIndexInBand { get; private set; } = -1;

    /// <summary>The last item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    internal int LastIndexInBand { get; private set; } = -1;

    /// <summary><see cref="FirstIndexInBand"/> or <see cref="LastIndexInBand"/> changed (also while the visible indices stay: the insets changed).</summary>
    internal event Action? BandIndicesChanged;

    /// <summary>Whether the layout has been laid out (it has a window and item sizes).</summary>
    internal bool HasWindow => !double.IsNaN(_cross) && !double.IsNaN(_arrangedWidth);

    /// <summary>Where the visible window starts, in item coordinates along the axis (padding excluded; mirrored right to left).</summary>
    internal double VisibleStart => ComputeWindow().Top - PadStart;

    /// <summary>The length of all items with their spacing (padding excluded).</summary>
    internal double TotalLength => _sizes.TotalLength;

    /// <summary>The item at an offset along the axis (item coordinates).</summary>
    internal int RowAtOffset(double offset) => _sizes.IndexAt(offset);

    /// <summary>Where an item starts along the axis (item coordinates; estimated when not measured).</summary>
    internal double RowOffset(int index) => _sizes.OffsetOf(index);

    /// <summary>An item's size along the axis (estimated when not measured).</summary>
    internal double RowSize(int index) => index >= 0 && index < _sizes.Count ? _sizes.SizeOf(index) : 0;

    /// <summary>Forgets every item size (the items' layout changed, e.g. a grid's spacing): realized items measure again.</summary>
    internal void ForgetItemSizes()
    {
        ForgetSizes();
        foreach (var realized in _realized)
            realized.View.InvalidateMeasure();
        InvalidateMeasure();
    }

    /// <summary>
    /// The padding at the start of the axis, along it, across it, and before items across it. Along the axis it counts the
    /// load-more row (before the items at the start, after them at the end).
    /// </summary>
    private double PadStart => (_horizontal ? _padding.Left : _padding.Top) + (_loadMoreAtStart ? _loadMoreLength : 0);

    private double PadMain => (_horizontal ? _padding.HorizontalThickness : _padding.VerticalThickness) + _loadMoreLength;

    private double PadCross => _horizontal ? _padding.VerticalThickness : _padding.HorizontalThickness;

    /// <summary>A scroller around this layout that scrolls along its axis.</summary>
    private bool ScrollsAlong(SkUiScrollView scroller) => _horizontal
        ? scroller.Orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both
        : scroller.Orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;

    #endregion

    #region Items

    /// <summary>
    /// The recycle key of the item at <paramref name="index"/>: views created for one key are interchangeable (one template,
    /// one kind of row), so the view an item releases is kept and shows the next item with the same key
    /// (<see cref="BindItemView"/>) instead of a new view being created. <c>null</c> (default): the item's views are not
    /// recycled. Keys are compared with <see cref="object.Equals(object?)"/>.
    /// </summary>
    protected virtual object? GetRecycleKey(int index) => null;

    /// <summary>
    /// Creates a view for the item at <paramref name="index"/> when no recycled view with its <paramref name="recycleKey"/>
    /// (<see cref="GetRecycleKey"/>) is waiting: a drawn, unparented <see cref="ISkUiView"/>; <see cref="BindItemView"/> runs
    /// on it next, before it is attached and measured. Returns <c>null</c> only when asked for item <see cref="ItemCount"/>
    /// while <see cref="HasMoreItems"/>: the list ends there. For that probe the layout does not take a recycled view
    /// itself; <see cref="TakeRecycledView"/> gives one to an endless list that recycles.
    /// </summary>
    protected abstract ISkUiView? CreateItemView(int index, object? recycleKey);

    /// <summary>
    /// Shows the item at <paramref name="index"/> in <paramref name="view"/>: one just created by <see cref="CreateItemView"/>,
    /// or a recycled one that showed another item with the same <paramref name="recycleKey"/>. Runs before the view is
    /// attached and measured; set its binding context or its properties here. Default: nothing.
    /// </summary>
    protected virtual void BindItemView(int index, ISkUiView view, object? recycleKey) { }

    /// <summary>
    /// The view of the item at <paramref name="index"/> left the layout (it was released, its item was removed, or the
    /// items were reset): stop what was started for it (image loads, subscriptions). It is recycled next when it has a
    /// recycle key. Default: nothing.
    /// </summary>
    protected virtual void UnbindItemView(int index, ISkUiView view) { }

    /// <summary>The item at <paramref name="index"/> reported with its view (<see cref="ItemRealized"/>, <see cref="ItemReleased"/>). Default: <c>null</c>.</summary>
    protected virtual object? GetItem(int index) => null;

    /// <summary>
    /// Whether items may follow the last known one (an endless list, its length unknown). While <c>true</c>, the layout asks
    /// <see cref="CreateItemView"/> for item <see cref="ItemCount"/> as the end comes near: a view adds the item, <c>null</c>
    /// ends the list (and sets this to <c>false</c>). Set it to <c>true</c> again when more items may follow.
    /// </summary>
    protected bool HasMoreItems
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

    /// <summary>
    /// All items changed: every view is released (and recycled), every size forgotten; the layout now has
    /// <paramref name="count"/> items, and <paramref name="hasMoreItems"/> (<see cref="HasMoreItems"/>). The scroll offset is
    /// kept (the scroller clamps it).
    /// </summary>
    protected void ResetItems(int count, bool hasMoreItems = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ReleaseAll(recycle: true);
        _hasMoreItems = hasMoreItems;
        _thresholdCount = -1;
        MapScrollTarget(_ => -1);
        _sizes.Clear();
        _sizes.SetCount(count);
        QuerySizes(0, count);
        InvalidateMeasureOverride();
        if (!_updating && !_measuring)
            FlushDeferredEvents();
        CheckLoadMore(); // no items: the automatic modes load
    }

    /// <summary>
    /// <paramref name="count"/> items were inserted at <paramref name="index"/>. Items inserted among the realized ones are
    /// realized at once; the other items keep their views and sizes, and what shows stays in place (unless the start of the
    /// items shows, where inserted items push the others down). <see cref="QueryItemSize"/> is asked for the sizes of the
    /// inserted items and of the items after them, whose indices shift.
    /// </summary>
    protected void InsertItems(int index, int count)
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

    /// <summary>
    /// <paramref name="count"/> items were removed at <paramref name="index"/>: their views are released; the others keep
    /// theirs, and what shows stays in place. <see cref="QueryItemSize"/> is asked again for the sizes of the items after
    /// them, whose indices shift.
    /// </summary>
    protected void RemoveItems(int index, int count)
    {
        CheckRange(index, count);
        ChangeItems(() =>
        {
            Remove(index, count);
            MapScrollTarget(item => item < index ? item : item >= index + count ? item - count : -1);
        });
    }

    /// <summary><paramref name="count"/> items at <paramref name="index"/> were replaced by others: their views are released (or rebound) and the new items measured.</summary>
    protected void ReplaceItems(int index, int count)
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

    /// <summary>
    /// <paramref name="count"/> items moved from <paramref name="index"/> to <paramref name="newIndex"/> (their index once
    /// moved, as <see cref="System.Collections.Specialized.NotifyCollectionChangedEventArgs.NewStartingIndex"/>). They keep
    /// their measured sizes; their views are released and realized again where they land when that is among the realized
    /// items. The other items keep their views and sizes, and what shows stays in place. <see cref="QueryItemSize"/> is
    /// asked again for the sizes of the items between the old and new places, whose indices shift.
    /// </summary>
    protected void MoveItems(int index, int count, int newIndex)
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

    /// <summary>
    /// Asked for each view released while it is set (a removal the collection view animates): <c>true</c> takes the view
    /// (and its recycle key) instead of the pool, until <see cref="RecycleView"/> gives it back.
    /// </summary>
    internal Func<ISkUiView, object?, bool>? TakesReleasedView { get; set; }

    /// <summary>A view taken when it was released (<see cref="TakesReleasedView"/>) goes to the pool of <paramref name="key"/>.</summary>
    internal void RecycleView(ISkUiView view, object key)
    {
        if (!_pool.TryGetValue(key, out var pooled))
            _pool[key] = pooled = new Stack<ISkUiView>();
        if (pooled.Count < Math.Max(8, _peakRealized))
            pooled.Push(view);
    }

    /// <summary>Drops the recycled views waiting for reuse (their recycle keys no longer create the same views, e.g. a template changed).</summary>
    protected void ClearRecycledViews() => _pool.Clear();

    /// <summary>
    /// A recycled view waiting with <paramref name="recycleKey"/>, or <c>null</c>: for <see cref="CreateItemView"/> of an
    /// endless list asked for a new item (the layout takes recycled views itself for known items).
    /// </summary>
    protected ISkUiView? TakeRecycledView(object recycleKey) =>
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
            InvalidateRender(SkUiRenderDirty.Children);
        }
        InvalidateMeasureFromChild();
        Update();
        CheckLoadMore();
    }

    /// <summary>Whether an item can be realized at <paramref name="index"/> (an endless list may still have it).</summary>
    private bool CanRealize(int index) => index >= 0 && (index < _sizes.Count || (index == _sizes.Count && _hasMoreItems));

    /// <summary>A view for the item at <paramref name="index"/>, recycled or created, and bound.</summary>
    private bool TryCreate(int index, out ISkUiView view, out object? key, out object? item)
    {
        view = null!;
        item = null;
        key = null;
        if (!CanRealize(index))
            return false;
        key = GetRecycleKey(index);
        if (index < _sizes.Count && key is not null && TakeRecycledView(key) is { } recycled)
        {
            view = recycled;
        }
        else
        {
            var created = CreateItemView(index, key);
            if (created is null)
            {
                if (index < _sizes.Count)
                    throw new InvalidOperationException($"{GetType().Name} created no view for item {index} of {_sizes.Count}: only an endless list ends, at {nameof(ItemCount)}.");
                _hasMoreItems = false;
                return false;
            }
            view = created;
            if (index == _sizes.Count)
                _sizes.SetCount(index + 1);
        }
        BindItemView(index, view, key);
        item = GetItem(index);
        return true;
    }

    /// <summary>Creates, attaches and measures the item at <paramref name="index"/>, first or last in the realized range.</summary>
    private bool RealizeAt(int index, bool atEnd)
    {
        var started = Stopwatch.GetTimestamp();
        if (!TryCreate(index, out var view, out var key, out var item))
            return false;
        ValidateChild(view);
        var realized = new Realized(index, view, key, item);
        if (atEnd)
            _realized.Add(realized);
        else
            _realized.Insert(0, realized);
        AddLogicalChild((Element)view);
        MeasureItem(index, view);
        // What an item costs here (template or recycling, binding, measuring), for the automatic prefetch budget.
        var cost = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _itemCost = double.IsNaN(_itemCost) ? cost : _itemCost + (cost - _itemCost) * 0.2;
        _realizedCount++;
        _peakRealized = Math.Max(_peakRealized, _realized.Count);
        _childrenChanged = true;
        if (ItemRealized is not null)
            Raise(() => ItemRealized?.Invoke(this, new SkUiVirtualItemEventArgs(index, view, item)));
        return true;
    }

    private void MeasureItem(int index, ISkUiView view)
    {
        var fixedExtent = _sizes.FixedExtent;
        var queried = QueriedSize(index);
        var length = fixedExtent > 0 ? fixedExtent : !double.IsNaN(queried) ? queried : double.PositiveInfinity;
        var size = _horizontal ? view.Measure(length, _cross) : view.Measure(_cross, length);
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

    private bool _sizesFromFirstItem;

    /// <summary>
    /// MAUI's <c>ItemSizingStrategy.MeasureFirstItem</c>: unless <see cref="ItemExtent"/> is set, the first item measured gives
    /// every item its size (as <see cref="ItemExtent"/>); forgetting the sizes (a new width, spacing) measures it again.
    /// </summary>
    internal bool SizesFromFirstItem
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

    private void ReleaseAt(int position, bool recycle = true)
    {
        var realized = _realized[position];
        _realized.RemoveAt(position);
        RemoveLogicalChild((Element)realized.View);
        _childrenChanged = true;
        UnbindItemView(realized.Index, realized.View);
        // A collection view fading a removed item out keeps its view until the fade ends (RecycleView then).
        if (recycle && TakesReleasedView?.Invoke(realized.View, realized.Key) == true)
            recycle = false;
        if (recycle && realized.Key is { } key)
        {
            if (!_pool.TryGetValue(key, out var pooled))
                _pool[key] = pooled = new Stack<ISkUiView>();
            // Up to as many views as were ever realized at once: a far jump releases all of them, and as many are needed again.
            if (pooled.Count < Math.Max(8, _peakRealized))
                pooled.Push(realized.View);
        }
        if (ItemReleased is not null)
            Raise(() => ItemReleased?.Invoke(this, new SkUiVirtualItemEventArgs(realized.Index, realized.View, realized.Item)));
    }

    private void ReleaseAll(bool recycle)
    {
        if (_realized.Count == 0)
            return;
        for (var position = _realized.Count - 1; position >= 0; position--)
            ReleaseAt(position, recycle);
        InvalidateRender(SkUiRenderDirty.Children);
        _childrenChanged = false;
    }

    /// <summary>The realized view of the item at <paramref name="index"/>, or <c>null</c> when it is not realized.</summary>
    public ISkUiView? GetRealizedView(int index)
    {
        var position = PositionOf(index);
        return position < 0 ? null : _realized[position].View;
    }

    /// <summary>The index of the item a realized <paramref name="view"/> shows, or -1 (indices move with collection changes, so views do not keep theirs).</summary>
    internal int IndexOfRealizedView(ISkUiView view)
    {
        foreach (var realized in _realized)
            if (ReferenceEquals(realized.View, view))
                return realized.Index;
        return -1;
    }

    /// <summary>The realized views (in index order).</summary>
    internal IEnumerable<ISkUiView> RealizedViews => _realized.Select(static realized => realized.View);

    /// <summary>Indices of the realized items (tests, diagnostics).</summary>
    internal (int First, int Last) RealizedRange => _realized.Count == 0 ? (-1, -1) : (_realized[0].Index, _realized[^1].Index);

    /// <summary>The views waiting in the recycling pool.</summary>
    internal IEnumerable<ISkUiView> RecycledViews => _pool.Values.SelectMany(static views => views);

    /// <summary>Views waiting in the recycling pool (tests, diagnostics).</summary>
    internal int PooledViews => _pool.Values.Sum(stack => stack.Count);

    /// <summary>Item sizes (tests, diagnostics).</summary>
    internal SkUiVirtualItemSizes Sizes => _sizes;

    private int PositionOf(int index)
    {
        if (_realized.Count == 0)
            return -1;
        var position = index - _realized[0].Index;
        return position >= 0 && position < _realized.Count ? position : -1;
    }

    /// <summary>
    /// The item at <paramref name="index"/> wants another kind of view (its recycle key changed: a collection view's selected
    /// item with a template of its own): a realized view of another key is released (recycled) and the item realized again
    /// in its place, from the pool of its new key, and measured; what shows stays in place, as for a change of the items. An
    /// item not realized forgets its size until it is. Returns <c>false</c> when nothing changed (a realized view of the key).
    /// </summary>
    internal bool RenewItem(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        var position = PositionOf(index);
        if (position < 0)
        {
            RemeasureItem(index);
            return true;
        }
        if (Equals(_realized[position].Key, GetRecycleKey(index)))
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

    /// <summary>
    /// Measures the item at <paramref name="index"/> again: its view when realized (as when its content changes size by
    /// itself), else its size is forgotten and estimated until it is realized. Items before the first visible one keep what
    /// shows in place.
    /// </summary>
    public void RemeasureItem(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        if (GetRealizedView(index) is { } view)
        {
            view.InvalidateMeasure();
            return;
        }
        var anchor = CaptureAnchor();
        _sizes.Forget(index);
        QuerySizes(index, 1);
        Reanchor(anchor.Index, anchor.Start);
        InvalidateMeasureFromChild();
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
        ValidateChild(view);
        _realized.Insert(position, new Realized(index, view, key, item));
        AddLogicalChild((Element)view);
        if (!double.IsNaN(_cross))
            MeasureItem(index, view);
        _childrenChanged = true;
        if (ItemRealized is not null)
            Raise(() => ItemRealized?.Invoke(this, new SkUiVirtualItemEventArgs(index, view, item)));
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
            return _horizontal && IsRightToLeft ? (StartAnchor, MirrorWidth) : (-1, 0);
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
        _horizontal && IsRightToLeft ? MirrorWidth - _sizes.OffsetOf(index) : _sizes.OffsetOf(index);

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
            // Not laid out yet: the items' own length (nothing shows to keep in place).
            if (double.IsNaN(_arrangedLength) || Frame.Width <= 0)
                return length;
            // Against the length the frame was arranged for (a measure since then has not reached the frame yet). Wider than
            // that (the scroller makes short content fill its viewport): it stays so until the items are longer.
            return Frame.Width > _arrangedLength + MirrorTolerance ? Math.Max(Frame.Width, length) : Frame.Width + length - _arrangedLength;
        }
    }

    /// <summary>How much wider than its measure (DIPs) the frame is before it counts as filling its scroller's viewport.</summary>
    private const double MirrorTolerance = 0.5;

    /// <inheritdoc />
    internal override double ChildrenSpaceWidth => _horizontal && IsRightToLeft ? MirrorWidth : base.ChildrenSpaceWidth;

    #endregion

    #region Layout

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            // In the order they show (screen readers): a start row first.
            if (_loadMoreAtStart && _loadMore?.Row is { } first)
                yield return first;
            foreach (var realized in _realized)
                yield return realized.View;
            if (!_loadMoreAtStart && _loadMore?.Row is { } last)
                yield return last;
        }
    }

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        if (_loadMoreAtStart && _loadMore?.Row is ISkUiRenderable first)
            children.Add(first);
        foreach (var realized in _realized)
            if (realized.View is ISkUiRenderable renderable)
                children.Add(renderable);
        if (!_loadMoreAtStart && _loadMore?.Row is ISkUiRenderable last)
            children.Add(last);
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var cross = Math.Max(0, (_horizontal ? heightConstraint : widthConstraint) - PadCross);
        // Measured first; the pass takes its length into the padding once it has chosen its anchor (ApplyLoadMoreRow).
        var rowAcross = MeasureLoadMoreRow(cross);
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
            across = Math.Max(across, _horizontal ? realized.View.DesiredSize.Height : realized.View.DesiredSize.Width);
        _reportedLength = _sizes.TotalLength + PadMain;
        return _horizontal ? new Size(_reportedLength, across + PadCross) : new Size(across + PadCross, _reportedLength);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        _arrangedWidth = Math.Max(0, (_horizontal ? size.Height : size.Width) - PadCross);
        _arrangedLength = _reportedLength;
        Realize(Phase.Arrange, _cross);
        ArrangeRealized();
        if (!_updating)
        {
            FlushDeferredEvents();
            _loadMore?.Recheck();
        }
    }

    private bool _missingScrollerReported;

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
        for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
            if (ancestor is SkUiScrollView)
                return;
        if (!IsShown)
            return;
        _missingScrollerReported = true;
        var name = string.IsNullOrEmpty(AutomationId) ? GetType().Name : $"{GetType().Name} '{AutomationId}'";
        Trace.WriteLine($"SkiaUi: {name} has no drawn scroller (SkUiScrollView) above it: it cannot scroll, and creates only the "
            + "items the surface shows (inside a native ScrollView, every item). Put it inside an SkUiScrollView, or use SkUiVirtualScrollView.");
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
            realized.View.Arrange(_horizontal
                ? new Rect(position, _padding.Top, length, _arrangedWidth)
                : new Rect(_padding.Left, position, _arrangedWidth, length));
            position += length + _sizes.Spacing;
        }
    }

    void ISkUiScrollListener.OnAncestorScrollChanged()
    {
        TrackLoadMoreUserScroll();
        var top = _top;
        Update();
        // As the collection view: a scroll checks the end (a load that brought nothing is asked again by scrolling), not
        // other changes of the scrollers (a new viewport size). Exact: whether the pass moved the window at all.
        if (_top != top)
            CheckLoadMore();
    }

    /// <summary>Realizes and releases items for the current window outside a layout pass (scrolling, settings, prefetch frames).</summary>
    private void Update()
    {
        // Not laid out yet: the first layout realizes.
        if (!double.IsNaN(_cross) && !double.IsNaN(_arrangedWidth))
            Realize(Phase.Update, _cross);
        if (!_updating && !_measuring)
            FlushDeferredEvents();
    }

    private enum Phase
    {
        /// <summary>Measuring: realized items are measured; nothing is arranged; the caller reports the new height.</summary>
        Measure,
        /// <summary>Arranging: the caller arranges the realized items.</summary>
        Arrange,
        /// <summary>Between layouts: realized items are arranged here, and a new height asks for a layout.</summary>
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

        if (!IsVisible || double.IsNaN(_cross))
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
        _passBudget = _prefetchBudget ?? TimeSpan.FromMilliseconds(AutomaticBudget(
            AnimationClock.FrameInterval.TotalMilliseconds, _passMoving, _velocity, _sizes.Estimate, _itemCost, _boost));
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
            InvalidateRender(SkUiRenderDirty.Children);
        }
        UpdateVisibleRange();
        if (phase == Phase.Measure)
            return;
        if (phase == Phase.Update)
            ArrangeRealized();
        // The extent changed (measured items, discovered ones): the scrollers lay out again before the next frame.
        if (_sizes.TotalLength + PadMain != _reportedLength)
            InvalidateMeasureFromChild();
    }

    /// <summary>
    /// Realizes items until the realized range covers the window widened by <paramref name="above"/> and
    /// <paramref name="below"/>, from its ends. Budgeted: stops once <see cref="PrefetchBudget"/> is used up (after at least one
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
        _startAnchored = _anchor < 0 && _horizontal && IsRightToLeft && Frame.Width > 0 && _top <= 0 && !AnchorsAtStart;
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
        var position = _horizontal && IsRightToLeft ? MirrorWidth - start : start; // AnchorPosition, from the offset at hand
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
    internal void CorrectScrollForMove(SkUiScrollView scroller, double dx, double dy)
    {
        var updating = _updating;
        _updating = true; // as for its own corrections: Realize ignores the offset change reported back
        try
        {
            scroller.CorrectScrollOffset(dx, dy);
        }
        finally
        {
            _updating = updating;
        }
    }

    /// <summary>Moves the innermost vertical scroller's offset by <paramref name="delta"/> (scroll anchoring).</summary>
    private void CorrectScroll(double delta)
    {
        for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
            if (ancestor is SkUiScrollView scroller && ScrollsAlong(scroller))
            {
                if (_horizontal)
                    scroller.CorrectScrollOffset(delta, 0);
                else
                    scroller.CorrectScrollOffset(0, delta);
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
        SkUiView node = this;
        while (node.SkiaParent is { } parent)
        {
            var frameLength = _horizontal ? node.Frame.Width : node.Frame.Height;
            // A scroller's content is where its coming arrange puts it: the offset already moved with a changed inset, and a
            // pass that runs before that arrange (a changed measure, changed items) must not read a window off by the change.
            if (frameLength >= 0)
                y += (_horizontal ? node.Frame.X : node.Frame.Y) + (parent is SkUiScrollView arranged ? arranged.PendingCoverShift(_horizontal) : 0);
            else if (parent is SkUiScrollView unarranged)
                y += unarranged.CoverAlong(_horizontal).Before;
            if (parent is SkUiScrollView scroller)
            {
                var (offset, viewport) = _horizontal ? scroller.HorizontalWindow : scroller.VerticalWindow;
                top = Math.Max(top, offset - y);
                bottom = Math.Min(bottom, offset + viewport - y);
                length = Math.Min(length, viewport);
                var (before, after) = scroller.CoverAlong(_horizontal);
                bandTop = Math.Max(bandTop, offset + before - y);
                bandBottom = Math.Min(bandBottom, offset + viewport - after - y);
                y -= offset;
            }
            node = parent;
        }
        var rootLength = _horizontal ? node.Frame.Width : node.Frame.Height;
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
        if (_horizontal && IsRightToLeft && Frame.Width > 0)
        {
            var width = MirrorWidth;
            (top, bottom) = (width - bottom, width - top);
            (bandTop, bandBottom) = (width - bandBottom, width - bandTop);
        }
        return (top, bottom, length, bandTop, bandBottom);
    }

    private bool IsFlinging
    {
        get
        {
            for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
                if (ancestor is SkUiScrollView { IsMotionRunning: true })
                    return true;
            return false;
        }
    }

    /// <summary>How far the innermost ancestor scroller's render-thread motion moves per frame (0 without one).</summary>
    private double RacingTravel()
    {
        for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
            if (ancestor is SkUiScrollView { IsMotionRunning: true } scroller)
                return scroller.MotionTravel;
        return 0;
    }

    /// <summary>An ancestor scroller is dragged, flung or animated.</summary>
    private bool IsScrolling
    {
        get
        {
            for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
                if (ancestor is SkUiScrollView { IsScrolling: true })
                    return true;
            return false;
        }
    }

    /// <summary>The prefetch budget of the last pass (tests, diagnostics, demo status).</summary>
    internal TimeSpan LastPrefetchBudget => _passBudget;

    /// <summary>What realizing an item has cost here, in ms (moving average; NaN before the first).</summary>
    internal double ItemCost => _itemCost;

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
            Raise(() =>
            {
                OnPropertyChanged(nameof(FirstVisibleIndex));
                OnPropertyChanged(nameof(LastVisibleIndex));
                VisibleRangeChanged?.Invoke(this, new SkUiVisibleRangeChangedEventArgs(first, last));
            });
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
        QueueLoadMoreCheck();
        // Checked when what shows changes, not when items are added: a page appended item by item fires once. An item behind a
        // bar has not been reached yet.
        if (_remainingItemsThreshold >= 0 && lastInBand >= 0 && lastInBand >= _sizes.Count - 1 - _remainingItemsThreshold && _thresholdCount != _sizes.Count)
        {
            _thresholdCount = _sizes.Count;
            Raise(() =>
            {
                RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);
                var command = RemainingItemsThresholdReachedCommand;
                var parameter = RemainingItemsThresholdReachedCommandParameter;
                if (command?.CanExecute(parameter) == true)
                    command.Execute(parameter);
            });
        }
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
            _prefetchTick = AnimationClock.Start(_ =>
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

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        // A clock of the previous root no longer ticks this layout.
        StopPrefetchTick();
        RegisterWithScrollers(subtreeDetached || Parent is null);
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
        for (var ancestor = SkiaParent; ancestor is not null; ancestor = ancestor.SkiaParent)
            if (ancestor is SkUiScrollView scroller)
            {
                scroller.RegisterScrollListener(this);
                (_scrollers ??= []).Add(scroller);
            }
    }

    #endregion

    #region Scrolling to an item

    /// <summary>
    /// Scrolls the innermost scroller along the stack's axis around this layout (vertical; horizontal for a horizontal
    /// stack) so the item at <paramref name="index"/> shows at <paramref name="position"/>
    /// (<see cref="ScrollToPosition.MakeVisible"/> scrolls only when it is not fully visible), animated on the render thread
    /// or at once. The item is measured first when its size is not known. Items between are estimated unless their sizes
    /// are known from <see cref="ItemExtent"/> or <see cref="QueryItemSize"/> (then the jump is exact); the item keeps its
    /// place on screen while estimated items are measured on the way, so it ends where asked. An unanimated scroll to an item
    /// near the end, whose measuring makes the items longer than the scroller's extent so far, reaches it with the next layout
    /// (before the next frame), when the extent follows. Before the first layout the
    /// request waits for it; a newer scroll or a touch cancels the task. Without such a scroller nothing happens.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item, or <paramref name="position"/> is not defined.</exception>
    public Task ScrollToIndex(int index, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true) =>
        ScrollToItemAt(index, position, animated, afterLayout: false);

    /// <summary><see cref="ScrollToIndex(int, ScrollToPosition, bool)"/> once the scroller has laid out the items again (items that just changed).</summary>
    internal Task ScrollToIndexAfterLayout(int index, ScrollToPosition position, bool animated) =>
        ScrollToItemAt(index, position, animated, afterLayout: true);

    private Task ScrollToItemAt(int index, ScrollToPosition position, bool animated, bool afterLayout)
    {
        if (!Enum.IsDefined(position))
            throw new ArgumentOutOfRangeException(nameof(position));
        if (index < 0 || index >= _sizes.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the layout.");
        SkUiScrollView? target = null;
        for (var ancestor = SkiaParent; ancestor is not null && target is null; ancestor = ancestor.SkiaParent)
            if (ancestor is SkUiScrollView scroller && ScrollsAlong(scroller))
                target = scroller;
        if (target is null)
            return Task.CompletedTask;
        var controller = ((ISkUiScrollHost)target).Scroller;
        // The item keeps its place on screen while items before it are measured, also on the way there.
        _pinnedAnchor = index;
        _pinTask = null;
        var request = _scrollTarget = new ScrollTarget(index);
        // The layout measuring the item asked for may wait for the end of an update batch (StartUpdating): it is still pending.
        var task = controller.ScrollToTargetAsync(() => OffsetOfItem(target, controller, request.Index, position), animated, afterLayout,
            () => !HasValidMeasure);
        if (task.IsCompleted)
            _pinnedAnchor = -1;
        else
            _pinTask = task;
        return task;
    }

    private Point OffsetOfItem(SkUiScrollView scroller, SkUiScrollController controller, int index, ScrollToPosition position)
    {
        if (index < 0 || index >= _sizes.Count)
            return new Point(controller.X, controller.Y);
        EnsureMeasured(index);
        return OffsetOfItem(SkUiScrollController.GetContentBounds(scroller, this) ?? Rect.Zero, controller, index, position);
    }

    /// <summary>The most snap points listed at once (a fling across a long list of small rows).</summary>
    private const int MaxSnapPoints = 4096;

    /// <summary>
    /// Adds the scroller offsets at which the items reach the viewport's start, center or end (<paramref name="alignment"/>)
    /// between <paramref name="from"/> and <paramref name="to"/> to <paramref name="points"/>: snap points of a list (MAUI's
    /// items layout). Sizes are the measured ones, else estimated; nothing is realized or measured for it.
    /// </summary>
    internal void AddSnapOffsets(SkUiScrollView scroller, SnapPointsAlignment alignment, double from, double to, List<double> points)
    {
        if (_sizes.Count == 0 || SkUiScrollController.GetContentBounds(scroller, this) is not { } origin)
            return;
        var controller = ((ISkUiScrollHost)scroller).Scroller;
        var viewport = _horizontal ? controller.Viewport.Width : controller.Viewport.Height;
        // The items' range (item coordinates) that can line up with the viewport somewhere between the two offsets.
        double low, high;
        if (_horizontal && IsRightToLeft)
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
        var rightToLeft = IsRightToLeft;
        var x = rightToLeft ? origin.X + MirrorWidth - start - length : origin.X + start;
        if (rightToLeft)
            position = position switch { ScrollToPosition.Start => ScrollToPosition.End, ScrollToPosition.End => ScrollToPosition.Start, _ => position };
        var rect = new Rect(x, origin.Y + _padding.Top, length, Math.Max(0, origin.Height - _padding.VerticalThickness));
        return new Point(controller.GetOffsetFor(rect, position).X, controller.Y);
    }

    /// <summary>Gives the item at <paramref name="index"/> its measured size now (a list control sizing what covers a scroll target).</summary>
    internal void EnsureItemMeasured(int index)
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
        UnbindItemView(index, view);
        if (key is not null)
        {
            if (!_pool.TryGetValue(key, out var pooled))
                _pool[key] = pooled = new Stack<ISkUiView>();
            pooled.Push(view);
        }
        InvalidateMeasureFromChild();
    }

    #endregion

    private readonly record struct Realized(int Index, ISkUiView View, object? Key, object? Item);
}
