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
public abstract partial class SkUiVirtualVerticalStackLayoutBase : SkUiView, ISkUiPadded, ISkUiVirtualizedItems, ISkUiVirtualStackHost<ISkUiView>, ISkUiScrollBarSource
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiVirtualVerticalStackLayoutBase);

    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    /// <summary>The engine, created on first use: property callbacks can run before the constructor (see <see cref="SkUiView.StyledOr{T}"/>).</summary>
    private SkUiVirtualStackEngine<ISkUiView>? _engine;

    /// <summary>The view-agnostic engine this layout runs on (shared with <see cref="Core.SkUiCoreVirtualStackLayout"/>).</summary>
    internal SkUiVirtualStackEngine<ISkUiView> Engine => _engine ??= new SkUiVirtualStackEngine<ISkUiView>(this);

    /// <inheritdoc />
    SkUiScrollBarMapping ISkUiScrollBarSource.GetScrollBarMapping(bool vertical)
    {
        var mapping = Engine.ScrollBarMapping(vertical);
        // A round starts where the stack sits in the scrolled content.
        return mapping.Loops ? mapping with { RoundStart = mapping.RoundStart + (vertical ? Frame.Y : Frame.X) } : mapping;
    }

    /// <summary>Creates a layout without items (<see cref="ResetItems"/> gives it some).</summary>
    protected SkUiVirtualVerticalStackLayoutBase() => HwAccelerated = true;

    #region Properties

    /// <summary>Bindable property for <see cref="ItemSpacing"/>.</summary>
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetItemSpacing((double)value));

    /// <summary>Gap between items in DIPs.</summary>
    public double ItemSpacing { get => (double)GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }

    /// <summary>Bindable property for <see cref="Padding"/>.</summary>
    public static readonly BindableProperty PaddingProperty = BindableProperty.Create(nameof(Padding), typeof(Thickness), BindableDeclaringType, default(Thickness),
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.Padding = (Thickness)value);

    /// <summary>Space around the items in DIPs.</summary>
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    /// <summary>Bindable property for <see cref="ItemExtent"/>.</summary>
    public static readonly BindableProperty ItemExtentProperty = BindableProperty.Create(nameof(ItemExtent), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetItemExtent((double)value));

    /// <summary>
    /// When positive, the size of every item along the stack in DIPs (its height; its width when horizontal), at which items
    /// are measured and arranged: the fast path, where item positions are known without measuring and nothing is estimated.
    /// 0 (default): each item is as long as it measures.
    /// </summary>
    public double ItemExtent { get => (double)GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }

    /// <summary>Bindable property for <see cref="EstimatedItemSize"/>.</summary>
    public static readonly BindableProperty EstimatedItemSizeProperty = BindableProperty.Create(nameof(EstimatedItemSize), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetEstimatedItemSize((double)value));

    /// <summary>
    /// The size along the stack (height; width when horizontal) assumed for items not measured yet, in DIPs (the extent, the
    /// scroll bar and <see cref="ScrollToIndex"/> use it). 0 (default): the average size of the items measured so far.
    /// Measured items always use their own size.
    /// </summary>
    public double EstimatedItemSize { get => (double)GetValue(EstimatedItemSizeProperty); set => SetValue(EstimatedItemSizeProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchFactor"/>.</summary>
    public static readonly BindableProperty PrefetchFactorProperty = BindableProperty.Create(nameof(PrefetchFactor), typeof(double), BindableDeclaringType, 1d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetPrefetchFactor((double)value));

    /// <summary>
    /// How far ahead of the visible window (in the scroll direction) items are created before they show, in viewport
    /// lengths (default 1). A running fling adds the distance it is about to travel. <see cref="PrefetchDistance"/>, when
    /// set, is used instead.
    /// </summary>
    public double PrefetchFactor { get => (double)GetValue(PrefetchFactorProperty); set => SetValue(PrefetchFactorProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchDistance"/>.</summary>
    public static readonly BindableProperty PrefetchDistanceProperty = BindableProperty.Create(nameof(PrefetchDistance), typeof(double), BindableDeclaringType, -1d,
        validateValue: IsValidPrefetchDistance,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetPrefetchDistance((double)value));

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
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetPrefetchBehindFactor((double)value));

    /// <summary>How far behind the visible window (against the scroll direction) items are kept created, in viewport lengths (default 0.5).</summary>
    public double PrefetchBehindFactor { get => (double)GetValue(PrefetchBehindFactorProperty); set => SetValue(PrefetchBehindFactorProperty, value); }

    /// <summary>Bindable property for <see cref="ReleaseFactor"/>.</summary>
    public static readonly BindableProperty ReleaseFactorProperty = BindableProperty.Create(nameof(ReleaseFactor), typeof(double), BindableDeclaringType, 2d,
        validateValue: IsValidReleaseFactor,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetReleaseFactor((double)value));

    /// <summary>
    /// Items further than this many viewport lengths from the visible window are released (default 2; never less than the
    /// prefetch distance plus half a viewport). Their sizes are kept, so the extent and the scroll position do not move;
    /// views with a recycle key go back to a pool and are rebound (<see cref="GetRecycleKey"/>). <see cref="double.PositiveInfinity"/> keeps every created item.
    /// </summary>
    public double ReleaseFactor { get => (double)GetValue(ReleaseFactorProperty); set => SetValue(ReleaseFactorProperty, value); }

    /// <summary>Bindable property for <see cref="PrefetchBudget"/>.</summary>
    public static readonly BindableProperty PrefetchBudgetProperty = BindableProperty.Create(nameof(PrefetchBudget), typeof(TimeSpan?), BindableDeclaringType, null,
        validateValue: IsValidPrefetchBudget,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.PrefetchBudget = (TimeSpan?)value);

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

    /// <summary>The automatic prefetch budget in milliseconds (see <see cref="SkUiVirtualStackEngine.AutomaticBudget"/>).</summary>
    internal static double AutomaticBudget(double frame, bool scrolling, double speed, double itemSize, double itemCost, double boost) =>
        SkUiVirtualStackEngine.AutomaticBudget(frame, scrolling, speed, itemSize, itemCost, boost);

    /// <summary>Bindable property for <see cref="VirtualScrollMode"/>.</summary>
    public static readonly BindableProperty VirtualScrollModeProperty = BindableProperty.Create(nameof(VirtualScrollMode), typeof(SkUiVirtualScrollMode), BindableDeclaringType,
        SkUiVirtualScrollMode.Normal,
        validateValue: SkUiValidate.Defined<SkUiVirtualScrollMode>,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).OnVirtualScrollModeChanged((SkUiVirtualScrollMode)value));

    /// <summary>
    /// How the ends of the items are treated. <see cref="SkUiVirtualScrollMode.Normal"/> (default): a list with a start and an
    /// end. <see cref="SkUiVirtualScrollMode.InfiniteFeed"/>: more items load at the end automatically (<see cref="LoadMoreMode"/>
    /// <see cref="SkUiLoadMoreMode.None"/> reads as <see cref="SkUiLoadMoreMode.Auto"/>; give it a <see cref="LoadMoreCommand"/>
    /// or a <see cref="LoadingMore"/> handler), and items released far from what shows are estimated again (their measured
    /// sizes are not kept; what shows stays in place). <see cref="SkUiVirtualScrollMode.Loop"/>: the items wrap around in both
    /// directions, with items of any size; no load-more and no <see cref="RemainingItemsThreshold"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Looping</b> lays the items out as a strip of copies (enough on either side for the longest fling) and starts at the
    /// first item of the middle copy; once the scroll drifts three quarters of a round from it, the strip moves back by whole
    /// rounds and the scroll offset with it, so nothing on screen moves and a running fling goes on. An item can show in
    /// several views at once (a round shorter than the viewport). Indices are items' everywhere: <see cref="FirstVisibleIndex"/>
    /// can be greater than <see cref="LastVisibleIndex"/> (the first round ends between them), <see cref="ScrollToIndex"/>
    /// takes the shorter way round, <see cref="GetRealizedView"/> gives the view of the item that shows. A looping list belongs
    /// alone in its scroller (content before or after it is many rounds away), and the scroller's bar maps the strip, not the
    /// items: hide it. A change of the items releases the views and keeps the first item that shows in place.
    /// </para>
    /// </remarks>
    public SkUiVirtualScrollMode VirtualScrollMode { get => (SkUiVirtualScrollMode)GetValue(VirtualScrollModeProperty); set => SetValue(VirtualScrollModeProperty, value); }

    private void OnVirtualScrollModeChanged(SkUiVirtualScrollMode value)
    {
        Engine.Mode = value;
        ApplyLoadMoreMode();
    }

    /// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdProperty = BindableProperty.Create(nameof(RemainingItemsThreshold), typeof(int), BindableDeclaringType, -1,
        validateValue: IsValidThreshold,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).Engine.SetRemainingItemsThreshold((int)value));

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
    public int ItemCount => Engine.ItemCount;

    /// <summary>The first item that shows (at least partly), or -1.</summary>
    public int FirstVisibleIndex => Engine.FirstVisibleIndex;

    /// <summary>The last item that shows (at least partly), or -1.</summary>
    public int LastVisibleIndex => Engine.LastVisibleIndex;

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

    /// <summary>Sets <see cref="PrefetchFactor"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative or not finite.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetPrefetchFactor(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); PrefetchFactor = value; return this; }

    /// <summary>Sets <see cref="PrefetchBehindFactor"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative or not finite.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetPrefetchBehindFactor(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); PrefetchBehindFactor = value; return this; }

    /// <summary>Sets <see cref="ReleaseFactor"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or negative (<see cref="double.PositiveInfinity"/> keeps every item).</exception>
    public SkUiVirtualVerticalStackLayoutBase SetReleaseFactor(double value) { ThrowIfNotReleaseFactor(value, nameof(value)); ReleaseFactor = value; return this; }

    /// <summary>Sets <see cref="PrefetchBudget"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetPrefetchBudget(TimeSpan? value) { ThrowIfNotPrefetchBudget(value, nameof(value)); PrefetchBudget = value; return this; }

    /// <summary>Sets <see cref="RemainingItemsThreshold"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than -1.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetRemainingItemsThreshold(int value) { ThrowIfNotThreshold(value, nameof(value)); RemainingItemsThreshold = value; return this; }

    /// <summary>Sets <see cref="VirtualScrollMode"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiVirtualScrollMode"/>.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetVirtualScrollMode(SkUiVirtualScrollMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        VirtualScrollMode = value;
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
        get => Engine.QueryItemSize;
        set => Engine.QueryItemSize = value;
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

    internal static void ThrowIfNotReleaseFactor(double value, string name)
    {
        if (double.IsNaN(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, value, "Must be a non-negative number of viewport lengths, or infinity to keep every item.");
    }

    internal static void ThrowIfNotPrefetchBudget(TimeSpan? value, string name)
    {
        if (value < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(name, value, "A budget cannot be negative (null: automatic).");
    }

    internal static void ThrowIfNotThreshold(int value, string name)
    {
        if (value < -1)
            throw new ArgumentOutOfRangeException(name, value, "Must be a number of items, or -1 for never.");
    }

    /// <summary>
    /// Items follow each other from left to right (from right to left in right-to-left layouts) instead of top to bottom,
    /// following the horizontal scrollers around the layout: sizes, offsets and the window are along X, and items are
    /// measured at the layout's height. For list controls built on the engine (a collection view's orientation).
    /// </summary>
    internal bool IsHorizontal
    {
        get => Engine.IsHorizontal;
        set => Engine.IsHorizontal = value;
    }

    /// <summary>
    /// What shows stays in place when items are inserted or resized before it also while the start of the items shows (by
    /// default inserted items then push the others along): a list that loads older items at its start (a chat).
    /// </summary>
    internal bool AnchorsAtStart { get => Engine.AnchorsAtStart; set => Engine.AnchorsAtStart = value; }

    /// <summary>
    /// Inserted, removed and moved items do not move the scroll offset: what shows moves with them instead of staying in
    /// place (a collection view's <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>). Items resized as they are measured
    /// still keep what shows in place.
    /// </summary>
    internal bool KeepsScrollOffset { get => Engine.KeepsScrollOffset; set => Engine.KeepsScrollOffset = value; }

    /// <summary>
    /// Room that must stay free before an item scrolled to (<see cref="ScrollToIndex"/>) besides the scroller's insets: a
    /// sticky group header over the list, as high as it is for that item. <c>null</c>: none.
    /// </summary>
    internal Func<int, double>? ScrollTargetInset { get => Engine.ScrollTargetInset; set => Engine.ScrollTargetInset = value; }

    /// <summary>The first item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    internal int FirstIndexInBand => Engine.FirstIndexInBand;

    /// <summary>The last item showing in the part of the window the scrollers' insets leave uncovered, or -1.</summary>
    internal int LastIndexInBand => Engine.LastIndexInBand;

    /// <summary><see cref="FirstIndexInBand"/> or <see cref="LastIndexInBand"/> changed (also while the visible indices stay: the insets changed).</summary>
    internal event Action? BandIndicesChanged
    {
        add => Engine.BandIndicesChanged += value;
        remove => Engine.BandIndicesChanged -= value;
    }

    /// <summary>Whether the layout has been laid out (it has a window and item sizes).</summary>
    internal bool HasWindow => Engine.HasWindow;

    /// <summary>Where the visible window starts, in item coordinates along the axis (padding excluded; mirrored right to left).</summary>
    internal double VisibleStart => Engine.VisibleStart;

    /// <summary>The length of all items with their spacing (padding excluded).</summary>
    internal double TotalLength => Engine.TotalLength;

    /// <summary>The item at an offset along the axis (item coordinates).</summary>
    internal int RowAtOffset(double offset) => Engine.RowAtOffset(offset);

    /// <summary>Where an item starts along the axis (item coordinates; estimated when not measured).</summary>
    internal double RowOffset(int index) => Engine.RowOffset(index);

    /// <summary>An item's size along the axis (estimated when not measured).</summary>
    internal double RowSize(int index) => Engine.RowSize(index);

    /// <summary>Forgets every item size (the items' layout changed, e.g. a grid's spacing): realized items measure again.</summary>
    internal void ForgetItemSizes() => Engine.ForgetItemSizes();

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
        get => Engine.HasMoreItems;
        set => Engine.HasMoreItems = value;
    }

    /// <summary>
    /// All items changed: every view is released (and recycled), every size forgotten; the layout now has
    /// <paramref name="count"/> items, and <paramref name="hasMoreItems"/> (<see cref="HasMoreItems"/>). The scroll offset is
    /// kept (the scroller clamps it).
    /// </summary>
    protected void ResetItems(int count, bool hasMoreItems = false) => Engine.ResetItems(count, hasMoreItems);

    /// <summary>
    /// <paramref name="count"/> items were inserted at <paramref name="index"/>. Items inserted among the realized ones are
    /// realized at once; the other items keep their views and sizes, and what shows stays in place (unless the start of the
    /// items shows, where inserted items push the others down). <see cref="QueryItemSize"/> is asked for the sizes of the
    /// inserted items and of the items after them, whose indices shift.
    /// </summary>
    protected void InsertItems(int index, int count) => Engine.InsertItems(index, count);

    /// <summary>
    /// <paramref name="count"/> items were removed at <paramref name="index"/>: their views are released; the others keep
    /// theirs, and what shows stays in place. <see cref="QueryItemSize"/> is asked again for the sizes of the items after
    /// them, whose indices shift.
    /// </summary>
    protected void RemoveItems(int index, int count) => Engine.RemoveItems(index, count);

    /// <summary><paramref name="count"/> items at <paramref name="index"/> were replaced by others: their views are released (or rebound) and the new items measured.</summary>
    protected void ReplaceItems(int index, int count) => Engine.ReplaceItems(index, count);

    /// <summary>
    /// <paramref name="count"/> items moved from <paramref name="index"/> to <paramref name="newIndex"/> (their index once
    /// moved, as <see cref="System.Collections.Specialized.NotifyCollectionChangedEventArgs.NewStartingIndex"/>). They keep
    /// their measured sizes; their views are released and realized again where they land when that is among the realized
    /// items. The other items keep their views and sizes, and what shows stays in place. <see cref="QueryItemSize"/> is
    /// asked again for the sizes of the items between the old and new places, whose indices shift.
    /// </summary>
    protected void MoveItems(int index, int count, int newIndex) => Engine.MoveItems(index, count, newIndex);

    /// <summary>
    /// Asked for each view released while it is set (a removal the collection view animates): <c>true</c> takes the view
    /// (and its recycle key) instead of the pool, until <see cref="RecycleView"/> gives it back.
    /// </summary>
    internal Func<ISkUiView, object?, bool>? TakesReleasedView { get => Engine.TakesReleasedView; set => Engine.TakesReleasedView = value; }

    /// <summary>A view taken when it was released (<see cref="TakesReleasedView"/>) goes to the pool of <paramref name="key"/>.</summary>
    internal void RecycleView(ISkUiView view, object key) => Engine.RecycleView(view, key);

    /// <summary>Drops the recycled views waiting for reuse (their recycle keys no longer create the same views, e.g. a template changed).</summary>
    protected void ClearRecycledViews() => Engine.ClearRecycledViews();

    /// <summary>
    /// A recycled view waiting with <paramref name="recycleKey"/>, or <c>null</c>: for <see cref="CreateItemView"/> of an
    /// endless list asked for a new item (the layout takes recycled views itself for known items).
    /// </summary>
    protected ISkUiView? TakeRecycledView(object recycleKey) => Engine.TakeRecycledView(recycleKey);

    /// <summary>
    /// MAUI's <c>ItemSizingStrategy.MeasureFirstItem</c>: unless <see cref="ItemExtent"/> is set, the first item measured gives
    /// every item its size (as <see cref="ItemExtent"/>); forgetting the sizes (a new width, spacing) measures it again.
    /// </summary>
    internal bool SizesFromFirstItem { get => Engine.SizesFromFirstItem; set => Engine.SizesFromFirstItem = value; }

    /// <summary>The realized view of the item at <paramref name="index"/>, or <c>null</c> when it is not realized.</summary>
    public ISkUiView? GetRealizedView(int index) => Engine.GetRealizedView(index);

    /// <summary>The index of the item a realized <paramref name="view"/> shows, or -1 (indices move with collection changes, so views do not keep theirs).</summary>
    internal int IndexOfRealizedView(ISkUiView view) => Engine.IndexOfRealizedView(view);

    /// <summary>The realized views (in index order).</summary>
    internal IEnumerable<ISkUiView> RealizedViews => Engine.RealizedViews;

    /// <summary>Indices of the realized items (tests, diagnostics).</summary>
    internal (int First, int Last) RealizedRange => Engine.RealizedRange;

    /// <summary>The recycled views waiting for reuse. They keep what they showed last; a list of your own can have them let go of it, as when its items are replaced.</summary>
    protected internal IEnumerable<ISkUiView> RecycledViews => Engine.RecycledViews;

    /// <summary>Views waiting in the recycling pool (tests, diagnostics).</summary>
    internal int PooledViews => Engine.PooledViews;

    /// <summary>Item sizes (tests, diagnostics).</summary>
    internal SkUiVirtualItemSizes Sizes => Engine.Sizes;

    /// <summary>
    /// The item at <paramref name="index"/> wants another kind of view (its recycle key changed: a collection view's selected
    /// item with a template of its own): a realized view of another key is released (recycled) and the item realized again
    /// in its place, from the pool of its new key, and measured; what shows stays in place, as for a change of the items. An
    /// item not realized forgets its size until it is. Returns <c>false</c> when nothing changed (a realized view of the key).
    /// </summary>
    internal bool RenewItem(int index) => Engine.RenewItem(index);

    /// <summary>
    /// Measures the item at <paramref name="index"/> again: its view when realized (as when its content changes size by
    /// itself), else its size is forgotten and estimated until it is realized. Items before the first visible one keep what
    /// shows in place.
    /// </summary>
    public void RemeasureItem(int index) => Engine.RemeasureItem(index);

    #endregion

    #region Layout

    /// <inheritdoc />
    internal override double ChildrenSpaceWidth => Engine.ChildrenSpaceWidth(base.ChildrenSpaceWidth);

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            // In the order they show (screen readers): a start row first.
            var engine = Engine;
            if (engine.LoadMoreAtStart && _loadMore?.Row is { } first)
                yield return first;
            for (var position = 0; position < engine.RealizedCount; position++)
                yield return engine.RealizedViewAt(position);
            if (!engine.LoadMoreAtStart && _loadMore?.Row is { } last)
                yield return last;
        }
    }

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        var engine = Engine;
        if (engine.LoadMoreAtStart && _loadMore?.Row is ISkUiRenderable first)
            children.Add(first);
        for (var position = 0; position < engine.RealizedCount; position++)
            if (engine.RealizedViewAt(position) is ISkUiRenderable renderable)
                children.Add(renderable);
        if (!engine.LoadMoreAtStart && _loadMore?.Row is ISkUiRenderable last)
            children.Add(last);
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Engine.Measure(widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => Engine.Arrange(size);

    /// <summary>The prefetch budget of the last pass (tests, diagnostics, demo status).</summary>
    internal TimeSpan LastPrefetchBudget => Engine.LastPrefetchBudget;

    /// <summary>What realizing an item has cost here, in ms (moving average; NaN before the first).</summary>
    internal double ItemCost => Engine.ItemCost;

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        // A clock of the previous root no longer ticks this layout; it follows the scrollers it is under now.
        Engine.OnAnimationRootChanged(subtreeDetached || Parent is null);
    }

    /// <summary>
    /// Corrects <paramref name="scroller"/>'s offset for a change elsewhere in its content (a collection view's load-more row)
    /// that moves this layout with the coming arrange as much as the offset: the window it sees then is the one it sees now,
    /// so it does not realize for the offset meanwhile, while its frame is still the old one.
    /// </summary>
    internal void CorrectScrollForMove(SkUiScrollView scroller, double dx, double dy) => Engine.CorrectScrollForMove(scroller, dx, dy);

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
    /// (before the next frame), when the extent follows. Before the first layout, and after a change of the orientation until
    /// the layout that follows it, the request waits for that layout; while the stack is not shown, where the latter comes
    /// only once it is, the task completes at once and the offset follows with that layout. A newer scroll or a drag cancels
    /// the task. Without such a scroller nothing happens.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item, or <paramref name="position"/> is not defined.</exception>
    public Task ScrollToIndex(int index, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true) =>
        Engine.ScrollToIndex(index, position, animated, afterLayout: false);

    /// <summary><see cref="ScrollToIndex(int, ScrollToPosition, bool)"/> once the scroller has laid out the items again (items that just changed).</summary>
    internal Task ScrollToIndexAfterLayout(int index, ScrollToPosition position, bool animated) =>
        Engine.ScrollToIndex(index, position, animated, afterLayout: true);

    /// <summary>
    /// Adds the scroller offsets at which the items reach the viewport's start, center or end (<paramref name="alignment"/>)
    /// between <paramref name="from"/> and <paramref name="to"/> to <paramref name="points"/>: snap points of a list (MAUI's
    /// items layout). Sizes are the measured ones, else estimated; nothing is realized or measured for it.
    /// </summary>
    internal void AddSnapOffsets(SkUiScrollView scroller, SnapPointsAlignment alignment, double from, double to, List<double> points) =>
        Engine.AddSnapOffsets(scroller, alignment, from, to, points);

    /// <summary>Gives the item at <paramref name="index"/> its measured size now (a list control sizing what covers a scroll target).</summary>
    internal void EnsureItemMeasured(int index) => Engine.EnsureItemMeasured(index);

    #endregion

    #region The engine's host

    ISkUiRenderable ISkUiVirtualStackHost<ISkUiView>.Node => this;

    Rect ISkUiVirtualStackHost<ISkUiView>.Frame => Frame;

    bool ISkUiVirtualStackHost<ISkUiView>.IsRightToLeft => IsRightToLeft;

    bool ISkUiVirtualStackHost<ISkUiView>.IsVisible => IsVisible;

    bool ISkUiVirtualStackHost<ISkUiView>.IsShown => IsShown;

    bool ISkUiVirtualStackHost<ISkUiView>.HasValidMeasure => HasValidMeasure;

    SkUiAnimationClock ISkUiVirtualStackHost<ISkUiView>.AnimationClock => AnimationClock;

    string ISkUiVirtualStackHost<ISkUiView>.DiagnosticName => string.IsNullOrEmpty(AutomationId) ? GetType().Name : $"{GetType().Name} '{AutomationId}'";

    void ISkUiVirtualStackHost<ISkUiView>.InvalidateOwnMeasure() => InvalidateMeasureOverride();

    void ISkUiVirtualStackHost<ISkUiView>.InvalidateMeasureFromChild() => InvalidateMeasureFromChild();

    void ISkUiVirtualStackHost<ISkUiView>.InvalidateLayoutMeasure() => InvalidateMeasure();

    void ISkUiVirtualStackHost<ISkUiView>.InvalidateRenderChildren() => InvalidateRender(SkUiRenderDirty.Children);

    object? ISkUiVirtualStackHost<ISkUiView>.GetRecycleKey(int index) => GetRecycleKey(index);

    ISkUiView? ISkUiVirtualStackHost<ISkUiView>.CreateItemView(int index, object? recycleKey) => CreateItemView(index, recycleKey);

    void ISkUiVirtualStackHost<ISkUiView>.BindItemView(int index, ISkUiView view, object? recycleKey) => BindItemView(index, view, recycleKey);

    void ISkUiVirtualStackHost<ISkUiView>.UnbindItemView(int index, ISkUiView view) => UnbindItemView(index, view);

    object? ISkUiVirtualStackHost<ISkUiView>.GetItem(int index) => GetItem(index);

    void ISkUiVirtualStackHost<ISkUiView>.ValidateItemView(ISkUiView view) => ValidateChild(view);

    void ISkUiVirtualStackHost<ISkUiView>.AttachItemView(ISkUiView view) => AddLogicalChild((Element)view);

    void ISkUiVirtualStackHost<ISkUiView>.DetachItemView(ISkUiView view) => RemoveLogicalChild((Element)view);

    Size ISkUiVirtualStackHost<ISkUiView>.MeasureItemView(ISkUiView view, double widthConstraint, double heightConstraint) => view.Measure(widthConstraint, heightConstraint);

    void ISkUiVirtualStackHost<ISkUiView>.ArrangeItemView(ISkUiView view, Rect bounds) => view.Arrange(bounds);

    Size ISkUiVirtualStackHost<ISkUiView>.DesiredSizeOf(ISkUiView view) => view.DesiredSize;

    void ISkUiVirtualStackHost<ISkUiView>.InvalidateItemMeasure(ISkUiView view) => view.InvalidateMeasure();

    bool ISkUiVirtualStackHost<ISkUiView>.RaisesItemRealized => ItemRealized is not null;

    bool ISkUiVirtualStackHost<ISkUiView>.RaisesItemReleased => ItemReleased is not null;

    void ISkUiVirtualStackHost<ISkUiView>.OnItemRealized(int index, ISkUiView view, object? item) =>
        ItemRealized?.Invoke(this, new SkUiVirtualItemEventArgs(index, view, item));

    void ISkUiVirtualStackHost<ISkUiView>.OnItemReleased(int index, ISkUiView view, object? item) =>
        ItemReleased?.Invoke(this, new SkUiVirtualItemEventArgs(index, view, item));

    void ISkUiVirtualStackHost<ISkUiView>.OnVisibleRangeChanged(int first, int last)
    {
        OnPropertyChanged(nameof(FirstVisibleIndex));
        OnPropertyChanged(nameof(LastVisibleIndex));
        VisibleRangeChanged?.Invoke(this, new SkUiVisibleRangeChangedEventArgs(first, last));
    }

    void ISkUiVirtualStackHost<ISkUiView>.OnRemainingItemsThresholdReached()
    {
        RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);
        var command = RemainingItemsThresholdReachedCommand;
        var parameter = RemainingItemsThresholdReachedCommandParameter;
        if (command?.CanExecute(parameter) == true)
            command.Execute(parameter);
    }

    #endregion
}
