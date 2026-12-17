using System.Collections;
using System.ComponentModel;
using System.Windows.Input;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn, virtualized list or grid with selection, item taps, groups (collapsible, with sticky group headers), a header
/// and footer (scrolled or sticky), an empty view, loading more and pull-to-refresh (FR-22). Its rows are created on demand
/// and recycled per template by the FR-21 engine (<see cref="SkUiVirtualVerticalStackLayoutBase"/>), inside a scroller of
/// its own, vertical or horizontal; every row may have its own size. In XAML the element's content is the
/// <see cref="ItemTemplate"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>SkiaUi's own API, not MAUI's <c>CollectionView</c>.</b> Familiar names are kept where they fit
/// (<c>ItemsSource</c>, <c>ItemTemplate</c>, <c>SelectedItem</c>, <c>SelectedItems</c>, <c>IsGrouped</c>,
/// <c>RemainingItemsThreshold</c>); the mapping from MAUI is in the migration guide.
/// </para>
/// <para>
/// <b>Rows.</b> The engine lays out rows: an item, a grid row of up to <see cref="Span"/> items (as tall as its tallest
/// item), a group header or a group footer. Indices in this API (<see cref="ItemCount"/>, <see cref="FirstVisibleIndex"/>,
/// <see cref="ScrollToIndex"/>, <see cref="SkUiItemTappedEventArgs.Index"/>) count items only, across the groups, collapsed
/// groups included; <see cref="RemainingItemsThreshold"/> counts rows.
/// </para>
/// <para>
/// <b>Cost.</b> Sticky parts (header, footer, the current group's header) are drawn over the scroller, not in it, so
/// scrolling does not re-record them (the sticky group header is rebound when the group changes). A selection change
/// re-records the items whose state changed. Each item view is hosted in a drawn item container that takes the item's taps
/// (tappable views inside the item keep theirs) and draws <see cref="SelectionBackground"/>.
/// </para>
/// <para>
/// The list needs a bounded size along its axis (a grid row, a page): measured unbounded (inside a stack or a scroll view
/// of the same axis) it is as long as all its rows, and creates every one.
/// </para>
/// </remarks>
[ContentProperty(nameof(ItemTemplate))]
public partial class SkUiCollectionView : SkUiView, ISkUiItemsView, ISkUiRefreshOwner, ISkUiViewportInsets, ISkUiScrollEffectSource
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiCollectionView);

    /// <summary>Scroll effects follow the list's scroller (a sticky header's nearest scrolling ancestor is the collection view).</summary>
    ISkUiScrollHost? ISkUiScrollEffectSource.ScrollEffectHost => _scroller;


    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    // The parts are created on first use (CreateParts): property callbacks can run before the constructor (MAUI applies
    // app-level implicit styles inside its base constructor; see SkUiView.StyledOr).
    private bool _partsCreated;
    private ItemsPart? _items;
    private ItemsModel? _model;
    private SkUiScrollView? _scroller;
    private BodyPart? _body;
    // Created the first time they show a view: most lists have no header or footer, fewer have sticky ones.
    private StickyHost? _stickyHeaderHost;
    private StickyHost? _stickyFooterHost;
    private SkUiPullToRefresh? _refresh;
    private SkUiContentSlot? _headerSlot;
    private SkUiContentSlot? _footerSlot;
    private SkUiContentSlot? _emptySlot;
    private DataTemplate? _itemTemplate;
    private bool _horizontal;
    private SkUiPullEdge _pullEdge; // RefreshEdge, as the shared pull reads it
    private bool _refreshEdgeReported;
    private double _spanSpacing;
    private bool _isEmpty;
    private int _firstVisible = -1;
    private int _lastVisible = -1;

    /// <summary>Creates an empty list (GPU-backed when it is a surface of its own).</summary>
    public SkUiCollectionView()
    {
        HwAccelerated = true;
        AttachChild(Scroller);
        AttachChild(Refresh.Layer);
        UpdateEmpty();
    }

    private ItemsPart ItemsHost { get { CreateParts(); return _items!; } }
    private ItemsModel Model { get { CreateParts(); return _model!; } }
    private BodyPart Body { get { CreateParts(); return _body!; } }
    private SkUiScrollView Scroller { get { CreateParts(); return _scroller!; } }
    private SkUiPullToRefresh Refresh { get { CreateParts(); return _refresh!; } }
    private SkUiContentSlot HeaderSlot => _headerSlot ??= new SkUiContentSlot(this, HeaderProperty, HeaderTemplateProperty);
    private SkUiContentSlot FooterSlot => _footerSlot ??= new SkUiContentSlot(this, FooterProperty, FooterTemplateProperty);
    private SkUiContentSlot EmptySlot => _emptySlot ??= new SkUiContentSlot(this, EmptyViewProperty, EmptyViewTemplateProperty);

    /// <summary>Creates the items, their model, the body and its scroller, and the pull to refresh, once (in this order: each part may read the ones before).</summary>
    private void CreateParts()
    {
        if (_partsCreated) return;
        _partsCreated = true;
        _items = new ItemsPart(this);
        _items.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(FirstVisibleIndex) or nameof(LastVisibleIndex))
                OnVisibleRowsChanged();
        };
        _items.BandIndicesChanged += CheckLoadMore;
        _items.ScrollTargetInset = StickyGroupInset;
        _model = new ItemsModel(this);
        _body = new BodyPart(this);
        _scroller = new SkUiScrollView { Content = _body };
        _scroller.Scrolled += OnScrollerScrolled;
        _scroller.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsScrolling))
                OnPropertyChanged(nameof(IsScrolling));
        };
        _refresh = new SkUiPullToRefresh(this);
        _refresh.PullThrough(((ISkUiScrollHost)_scroller).Scroller);
    }

    private SkUiScrollController Controller => ((ISkUiScrollHost)Scroller).Scroller;

    #region Items

    /// <summary>A bindable property of this view that sets the same property of the items layout.</summary>
    private static BindableProperty ForwardedToItems(BindableProperty itemsProperty, BindableProperty.ValidateValueDelegate? validate = null) =>
        BindableProperty.Create(itemsProperty.PropertyName, itemsProperty.ReturnType, BindableDeclaringType, itemsProperty.DefaultValue,
            validateValue: validate,
            propertyChanged: (view, _, value) => ((SkUiCollectionView)view).ItemsHost.SetValue(itemsProperty, value));

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).OnItemsSourceChanged((IEnumerable?)value));

    /// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).OnItemTemplateChanged((DataTemplate?)value));

    /// <summary>Bindable property for <see cref="ItemSpacing"/>.</summary>
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), BindableDeclaringType,
        SkUiVirtualVerticalStackLayoutBase.ItemSpacingProperty.DefaultValue, validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, _) => ((SkUiCollectionView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="ItemExtent"/>.</summary>
    public static readonly BindableProperty ItemExtentProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.ItemExtentProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="EstimatedItemSize"/>.</summary>
    public static readonly BindableProperty EstimatedItemSizeProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.EstimatedItemSizeProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="PrefetchFactor"/>.</summary>
    public static readonly BindableProperty PrefetchFactorProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.PrefetchFactorProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="PrefetchDistance"/>.</summary>
    public static readonly BindableProperty PrefetchDistanceProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.PrefetchDistanceProperty, SkUiVirtualVerticalStackLayoutBase.IsValidPrefetchDistance);

    /// <summary>Bindable property for <see cref="PrefetchBehindFactor"/>.</summary>
    public static readonly BindableProperty PrefetchBehindFactorProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.PrefetchBehindFactorProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="ReleaseFactor"/>.</summary>
    public static readonly BindableProperty ReleaseFactorProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.ReleaseFactorProperty, SkUiVirtualVerticalStackLayoutBase.IsValidReleaseFactor);

    /// <summary>Bindable property for <see cref="PrefetchBudget"/>.</summary>
    public static readonly BindableProperty PrefetchBudgetProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.PrefetchBudgetProperty, SkUiVirtualVerticalStackLayoutBase.IsValidPrefetchBudget);

    /// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdProperty,
        SkUiVirtualVerticalStackLayoutBase.IsValidThreshold);

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommandProperty);

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommandParameter"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandParameterProperty = ForwardedToItems(SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommandParameterProperty);

    /// <summary>
    /// The items, one view each from <see cref="ItemTemplate"/>, with the item as its binding context; with
    /// <see cref="IsGrouped"/>, the groups, each the list of its items. A list (<see cref="IList"/>) is read by index; with
    /// <see cref="System.Collections.Specialized.INotifyCollectionChanged"/> its inserts, removes, moves and replacements
    /// (also of each group) change only the rows they touch (sources are listened to weakly). Other sequences are copied
    /// once and read again when they report a change.
    /// </summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>
    /// Creates an item's view (drawn SkUi* views only); a <see cref="DataTemplateSelector"/> chooses per item, and views are
    /// recycled per selected template. Without a template each item shows its text in an <see cref="SkUiLabel"/>.
    /// </summary>
    public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }

    /// <summary>Gap between rows in DIPs, along the list's axis (not around the header and footer); <see cref="SpanSpacing"/> is the gap within a grid row.</summary>
    public double ItemSpacing { get => (double)GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchFactor" />
    public double PrefetchFactor { get => (double)GetValue(PrefetchFactorProperty); set => SetValue(PrefetchFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchDistance" />
    public double PrefetchDistance { get => (double)GetValue(PrefetchDistanceProperty); set => SetValue(PrefetchDistanceProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBehindFactor" />
    public double PrefetchBehindFactor { get => (double)GetValue(PrefetchBehindFactorProperty); set => SetValue(PrefetchBehindFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ReleaseFactor" />
    public double ReleaseFactor { get => (double)GetValue(ReleaseFactorProperty); set => SetValue(ReleaseFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBudget" />
    public TimeSpan? PrefetchBudget { get => (TimeSpan?)GetValue(PrefetchBudgetProperty); set => SetValue(PrefetchBudgetProperty, value); }

    /// <summary>When positive, the size of every row along the list's axis in DIPs (rows are measured and arranged at it): the fast path. 0 (default): each row is as long as it measures.</summary>
    public double ItemExtent { get => (double)GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }

    /// <summary>The size assumed for rows not measured yet, in DIPs; 0 (default): the average of the rows measured so far.</summary>
    public double EstimatedItemSize { get => (double)GetValue(EstimatedItemSizeProperty); set => SetValue(EstimatedItemSizeProperty, value); }

    /// <summary>
    /// When what shows changes and the last visible row is this many rows (or fewer) from the end,
    /// <see cref="RemainingItemsThresholdReached"/> is raised (and its command run), once per row count. -1 (default) never.
    /// Rows are items in a plain list; grid rows, group headers and footers in others.
    /// </summary>
    public int RemainingItemsThreshold { get => (int)GetValue(RemainingItemsThresholdProperty); set => SetValue(RemainingItemsThresholdProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommand" />
    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommandParameter" />
    public object? RemainingItemsThresholdReachedCommandParameter
    {
        get => GetValue(RemainingItemsThresholdReachedCommandParameterProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandParameterProperty, value);
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReached" />
    public event EventHandler? RemainingItemsThresholdReached { add => ItemsHost.RemainingItemsThresholdReached += value; remove => ItemsHost.RemainingItemsThresholdReached -= value; }

    /// <summary>The number of items (in a grouped list, of all groups, collapsed ones included).</summary>
    public int ItemCount => Model.ItemCount;

    /// <summary>The first item that shows (at least partly; in a grid, the first of its row), or -1. Group headers and footers are not items.</summary>
    public int FirstVisibleIndex => _firstVisible;

    /// <summary>The last item that shows (at least partly; in a grid, the last of its row), or -1.</summary>
    public int LastVisibleIndex => _lastVisible;

    /// <summary><see cref="FirstVisibleIndex"/> or <see cref="LastVisibleIndex"/> changed.</summary>
    public event EventHandler<SkUiVisibleRangeChangedEventArgs>? VisibleRangeChanged;

    /// <summary>
    /// The view the item template created for the item at <paramref name="index"/>, while it is realized; else <c>null</c>
    /// (the view itself, not the item container hosting it).
    /// </summary>
    public ISkUiView? GetRealizedView(int index) => RealizedHost(index)?.Content;

    /// <summary>Measures the item at <paramref name="index"/> again (its row, in a grid); see <see cref="SkUiVirtualVerticalStackLayoutBase.RemeasureItem"/>.</summary>
    public void RemeasureItem(int index)
    {
        CheckIndex(index);
        var (group, item) = Model.Locate(index);
        if (Model.RowOfItem(group, item) is >= 0 and var row)
            ItemsHost.RemeasureItem(row);
    }

    /// <summary>
    /// Closes the swipe views among the realized rows (and their headers and footers) that show their items: before the
    /// list changes or the page navigates away. Rows that are not realized show none.
    /// </summary>
    public void CloseSwipeViews(bool animated = true)
    {
        var pending = new Stack<ISkUiView>(SkiaChildren);
        while (pending.TryPop(out var view))
        {
            if (view is SkUiSwipeView swipe)
                swipe.Close(animated);
            if (view is SkUiView drawn)
                foreach (var child in drawn.SkiaChildren)
                    pending.Push(child);
        }
    }

    /// <summary>
    /// Scrolls so the item at <paramref name="index"/> shows at <paramref name="position"/>
    /// (<see cref="ScrollToPosition.MakeVisible"/> scrolls only when it is not fully visible), animated on the render thread or
    /// at once; see <see cref="SkUiVirtualVerticalStackLayoutBase.ScrollToIndex"/>. It lands in the part sticky views do not
    /// cover. An item of a collapsed group expands it first (<see cref="GroupExpanding"/> may keep it collapsed: the list then
    /// scrolls to its header).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item, or <paramref name="position"/> is not defined.</exception>
    public Task ScrollToIndex(int index, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true)
    {
        if (!Enum.IsDefined(position))
            throw new ArgumentOutOfRangeException(nameof(position));
        CheckIndex(index);
        var (group, item) = Model.Locate(index);
        if (group >= 0 && !Model.Groups[group].Expanded)
            ChangeGroupExpanded(group, true, fromGroup: false);
        var row = Model.RowOfItem(group, item);
        if (row < 0)
            row = Model.HeaderRowOf(group);
        return row < 0 ? Task.CompletedTask : ItemsHost.ScrollToIndex(row, position, animated);
    }

    /// <summary>
    /// Scrolls to <paramref name="item"/> (found with <see cref="object.Equals(object?)"/>); see <see cref="ScrollToIndex"/>.
    /// An item that is not in the list is ignored. In a grouped list an item may show in several groups: this scrolls to its
    /// first appearance; <see cref="ScrollToItem(object?, object?, ScrollToPosition, bool)"/> names the group.
    /// </summary>
    public Task ScrollToItem(object? item, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true)
    {
        var index = Model.IndexOfItem(item);
        return index < 0 ? Task.CompletedTask : ScrollToIndex(index, position, animated);
    }

    /// <summary>
    /// Scrolls to <paramref name="item"/> in <paramref name="group"/> (a group of <see cref="ItemsSource"/>, found by
    /// reference, then with <see cref="object.Equals(object?)"/>; <c>null</c>: its first appearance in any group); see
    /// <see cref="ScrollToIndex"/>. An item or group that is not in the list is ignored.
    /// </summary>
    public Task ScrollToItem(object? item, object? group, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true)
    {
        if (group is null)
            return ScrollToItem(item, position, animated);
        var index = Model.IndexOfGroup(group) is >= 0 and var inGroup ? Model.IndexOfItem(item, inGroup) : -1;
        return index < 0 ? Task.CompletedTask : ScrollToIndex(index, position, animated);
    }

    /// <summary>
    /// MAUI's <c>ItemsView.ScrollTo</c>: raises <see cref="ScrollToRequested"/>, then scrolls to the item at
    /// <paramref name="index"/>, in the group at <paramref name="groupIndex"/> when it is 0 or more (<see cref="ScrollToIndex"/>
    /// without waiting for it). An index or group that is not in the list is ignored, as on MAUI.
    /// </summary>
    public void ScrollTo(int index, int groupIndex = -1, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
    {
        ScrollToRequested?.Invoke(this, new ScrollToRequestEventArgs(index, groupIndex, position, animate));
        if (!Enum.IsDefined(position) || index < 0)
            return;
        if (groupIndex >= 0)
        {
            if (!Model.Grouped || groupIndex >= Model.Groups.Count || index >= Model.Groups[groupIndex].Count)
                return;
            index = Model.GlobalIndex(groupIndex, index);
        }
        if (index < Model.ItemCount)
            _ = ScrollToIndex(index, position, animate);
    }

    /// <summary>
    /// MAUI's <c>ItemsView.ScrollTo</c>: raises <see cref="ScrollToRequested"/>, then scrolls to <paramref name="item"/> in
    /// <paramref name="group"/> (<c>null</c>: its first appearance; <see cref="ScrollToItem(object?, object?, ScrollToPosition, bool)"/>
    /// without waiting for it).
    /// </summary>
    public void ScrollTo(object item, object? group = null, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
    {
        ScrollToRequested?.Invoke(this, new ScrollToRequestEventArgs(item, group, position, animate));
        if (Enum.IsDefined(position))
            _ = ScrollToItem(item, group, position, animate);
    }

    /// <summary>Raised by MAUI's <c>ScrollTo</c> methods before the list scrolls (MAUI's handlers scroll on it; here it reports).</summary>
    public event EventHandler<ScrollToRequestEventArgs>? ScrollToRequested;

    /// <summary>Sets <see cref="ItemsSource"/> (same as the property setter).</summary>
    public SkUiCollectionView SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="ItemTemplate"/> (same as the property setter).</summary>
    public SkUiCollectionView SetItemTemplate(DataTemplate? value) { ItemTemplate = value; return this; }

    private void CheckIndex(int index)
    {
        if ((uint)index >= (uint)Model.ItemCount)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the list.");
    }

    private void OnItemsSourceChanged(IEnumerable? value)
    {
        LoadMore.UserScrolled = false;
        Model.SetSource(value);
        // Recycled views keep their last item until rebound (as MAUI's CollectionView); items of a replaced source go.
        foreach (var view in ItemsHost.RecycledViews.Concat(_cellPool.Values.SelectMany(static cells => cells)))
        {
            ((BindableObject)view).BindingContext = null;
            if (view is GridRowPart row)
                foreach (var cell in row.Cells)
                    ((BindableObject)cell).BindingContext = null;
        }
    }

    private void OnItemTemplateChanged(DataTemplate? value)
    {
        _itemTemplate = value;
        // Views of the old templates go (after the rows released them); every row is measured again with the new ones.
        Model.Rebuild();
        DropViews();
        Body.PlaceholderHost?.Clear(); // made again from the new template
    }

    /// <summary>Drops recycled views and grid cells (their templates no longer create the same views).</summary>
    private void DropViews()
    {
        DropFadingViews();
        ItemsHost.DropRecycled();
        _cellPool.Clear();
        _kindKeys.Clear();
    }

    /// <summary>The items or groups changed (after the rows did): the empty view, the selection, what shows.</summary>
    private void OnItemsChanged(IList? removed, bool reset)
    {
        OnItemsChangedWhileDragging();
        UpdateEmpty();
        // A reorder takes the item out and puts it back: it stays selected.
        if (!_committingReorder)
            OnSelectionSourceChanged(removed, reset);
        OnItemsChangedKeepCurrent(reset);
        ItemChangeEnded(reset);
        OnVisibleRowsChanged();
        // Rebound: another group may hold its index now, or the same group anew (a replace keeps the index and its place).
        _stickyGroup = -1;
        UpdateStickyGroupHeader();
        CheckLoadMore();
        if (ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepLastItemInView && Model.RowCount > 0 && !_committingReorder)
            _ = ItemsHost.ScrollToIndexAfterLayout(Model.RowCount - 1, ScrollToPosition.End, animated: !reset && IsShown);
    }

    /// <summary>Bindable property for <see cref="ItemsUpdatingScrollMode"/>.</summary>
    public static readonly BindableProperty ItemsUpdatingScrollModeProperty = BindableProperty.Create(nameof(ItemsUpdatingScrollMode),
        typeof(ItemsUpdatingScrollMode), BindableDeclaringType, ItemsUpdatingScrollMode.KeepItemsInView,
        validateValue: (_, value) => Enum.IsDefined((ItemsUpdatingScrollMode)value),
        propertyChanged: (view, _, value) =>
            ((SkUiCollectionView)view).ItemsHost.KeepsScrollOffset = (ItemsUpdatingScrollMode)value == ItemsUpdatingScrollMode.KeepScrollOffset);

    /// <summary>
    /// What stays in view when items are added, removed or moved (MAUI's values):
    /// <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> (default) the items that show stay in place (at the very start
    /// of the list, items inserted before them push them along); <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> the
    /// scroll offset stays, and the items that show move with the change; <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>
    /// the list scrolls to its end after every change (a chat or a log), animated while it shows.
    /// </summary>
    public ItemsUpdatingScrollMode ItemsUpdatingScrollMode
    {
        get => (ItemsUpdatingScrollMode)GetValue(ItemsUpdatingScrollModeProperty);
        set => SetValue(ItemsUpdatingScrollModeProperty, value);
    }

    /// <summary>Sets <see cref="ItemsUpdatingScrollMode"/> (same as the property setter).</summary>
    public SkUiCollectionView SetItemsUpdatingScrollMode(ItemsUpdatingScrollMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        ItemsUpdatingScrollMode = value;
        return this;
    }

    /// <summary>The visible rows changed: the visible items follow (headers and footers skipped).</summary>
    private void OnVisibleRowsChanged()
    {
        int first = -1, last = -1;
        var (firstRow, lastRow) = (ItemsHost.FirstVisibleIndex, ItemsHost.LastVisibleIndex);
        if (firstRow >= 0 && lastRow < Model.RowCount)
        {
            for (var row = firstRow; row <= lastRow && first < 0; row++)
                if (Model.RowAt(row) is { Kind: RowKind.Items } items)
                    first = Model.GlobalIndex(items.Group, items.Start);
            for (var row = lastRow; row >= firstRow && last < 0; row--)
                if (Model.RowAt(row) is { Kind: RowKind.Items } items)
                    last = Model.GlobalIndex(items.Group, items.Start + items.Count - 1);
        }
        CheckLoadMore();
        if (first == _firstVisible && last == _lastVisible)
            return;
        _firstVisible = first;
        _lastVisible = last;
        OnPropertyChanged(nameof(FirstVisibleIndex));
        OnPropertyChanged(nameof(LastVisibleIndex));
        VisibleRangeChanged?.Invoke(this, new SkUiVisibleRangeChangedEventArgs(first, last));
    }

    #endregion

    #region Layout properties

    /// <summary>Bindable property for <see cref="Orientation"/>.</summary>
    public static readonly BindableProperty OrientationProperty = BindableProperty.Create(nameof(Orientation), typeof(ItemsLayoutOrientation),
        BindableDeclaringType, ItemsLayoutOrientation.Vertical,
        validateValue: (_, value) => Enum.IsDefined((ItemsLayoutOrientation)value),
        propertyChanged: (view, _, _) => ((SkUiCollectionView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="Span"/>.</summary>
    public static readonly BindableProperty SpanProperty = BindableProperty.Create(nameof(Span), typeof(int), BindableDeclaringType, 1,
        validateValue: (_, value) => value is int span && span >= 1,
        propertyChanged: (view, _, _) => ((SkUiCollectionView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="SpanSpacing"/>.</summary>
    public static readonly BindableProperty SpanSpacingProperty = BindableProperty.Create(nameof(SpanSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, _) => ((SkUiCollectionView)view).OnLayoutPropertyChanged());

    /// <summary>
    /// The list's axis: <see cref="ItemsLayoutOrientation.Vertical"/> (default) or <see cref="ItemsLayoutOrientation.Horizontal"/>
    /// (rows follow each other from left to right, from right to left in right-to-left layouts; the header and footer are at
    /// its start and end; no pull-to-refresh).
    /// </summary>
    public ItemsLayoutOrientation Orientation { get => (ItemsLayoutOrientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    /// <summary>Sets <see cref="Orientation"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="ItemsLayoutOrientation"/>.</exception>
    public SkUiCollectionView SetOrientation(ItemsLayoutOrientation value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        Orientation = value;
        return this;
    }

    /// <summary>
    /// How many items share a row (default 1: a list): a grid with that many columns (rows of a horizontal list), each row as
    /// tall (wide) as its tallest (widest) item. Items are as wide as the row divided by the span, less <see cref="SpanSpacing"/>.
    /// In a grouped list each group starts a new row.
    /// </summary>
    public int Span { get => (int)GetValue(SpanProperty); set => SetValue(SpanProperty, value); }

    /// <summary>Gap between the items of a grid row in DIPs (<see cref="ItemSpacing"/> is the gap between rows).</summary>
    public double SpanSpacing { get => (double)GetValue(SpanSpacingProperty); set => SetValue(SpanSpacingProperty, value); }

    /// <summary>Sets <see cref="Span"/> and <see cref="SpanSpacing"/>.</summary>
    public SkUiCollectionView SetSpan(int span, double spacing = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(span, 1);
        SkUiValidate.ThrowIfNegativeOrNotFinite(spacing, nameof(spacing));
        Span = span;
        SpanSpacing = spacing;
        return this;
    }

    /// <summary>
    /// The layout the list uses: <see cref="ItemsLayout"/> when the app set one, else <see cref="Orientation"/>,
    /// <see cref="Span"/>, <see cref="ItemSpacing"/> and <see cref="SpanSpacing"/>. Applies what differs from what is in use.
    /// </summary>
    private void ApplyLayout()
    {
        var horizontal = (_appItemsLayout?.Orientation ?? Orientation) == ItemsLayoutOrientation.Horizontal;
        if (horizontal != _horizontal)
        {
            _horizontal = horizontal;
            ItemsHost.IsHorizontal = _horizontal;
            Scroller.Orientation = _horizontal ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
            UpdatePull();
            Body.InvalidateBody();
            InvalidateMeasure();
        }
        if (LayoutSpan != Model.Span)
            ApplyStructure();
        // Only an items layout the app set snaps; the list's own properties have no snap points.
        Scroller.SnapPointsType = _appItemsLayout?.SnapPointsType ?? SnapPointsType.None;
        Scroller.SnapPointsAlignment = _appItemsLayout?.SnapPointsAlignment ?? SnapPointsAlignment.Start;
        ItemsHost.SetValue(SkUiVirtualVerticalStackLayoutBase.ItemSpacingProperty, LayoutItemSpacing);
        var spanSpacing = LayoutSpanSpacing;
        // Exact: an unchanged value keeps the measured sizes.
        if (spanSpacing != _spanSpacing)
        {
            _spanSpacing = spanSpacing;
            ItemsHost.ForgetItemSizes();
        }
    }

    /// <summary>The layout in use (tests).</summary>
    internal (bool Horizontal, int Span, double ItemSpacing, double SpanSpacing) LayoutInUse => (_horizontal, Model.Span, ItemsHost.ItemSpacing, _spanSpacing);

    /// <summary>The snap points in use (tests).</summary>
    internal (SnapPointsType Type, SnapPointsAlignment Alignment) SnapPointsInUse => (Scroller.SnapPointsType, Scroller.SnapPointsAlignment);

    /// <summary>Items in a row: the grid layout's span, 1 for a linear layout, else <see cref="Span"/>.</summary>
    private int LayoutSpan => _appItemsLayout switch
    {
        GridItemsLayout grid => Math.Max(1, grid.Span),
        not null => 1,
        _ => Span
    };

    /// <summary>The gap between rows in use (see <see cref="ApplyLayout"/>).</summary>
    private double LayoutItemSpacing => _appItemsLayout switch
    {
        GridItemsLayout grid => Math.Max(0, grid.Orientation == ItemsLayoutOrientation.Vertical ? grid.VerticalItemSpacing : grid.HorizontalItemSpacing),
        LinearItemsLayout linear => Math.Max(0, linear.ItemSpacing),
        _ => ItemSpacing
    };

    /// <summary>The gap between the items of a row in use (see <see cref="ApplyLayout"/>).</summary>
    private double LayoutSpanSpacing => _appItemsLayout switch
    {
        GridItemsLayout grid => Math.Max(0, grid.Orientation == ItemsLayoutOrientation.Vertical ? grid.HorizontalItemSpacing : grid.VerticalItemSpacing),
        not null => 0,
        _ => SpanSpacing
    };

    private void OnLayoutPropertyChanged()
    {
        ReportLayoutOverride();
        ApplyLayout();
    }

    /// <summary>Says once that <see cref="ItemsLayout"/> decides the layout although the properties it stands in for are set too.</summary>
    private void ReportLayoutOverride()
    {
        if (_appItemsLayout is null || _layoutOverrideReported
            || !IsSet(OrientationProperty) && !IsSet(SpanProperty) && !IsSet(ItemSpacingProperty) && !IsSet(SpanSpacingProperty))
            return;
        _layoutOverrideReported = true;
        System.Diagnostics.Trace.TraceWarning(
            "SkiaUi: SkUiCollectionView.ItemsLayout is set, so it decides the orientation, span and spacings; Orientation, Span, ItemSpacing and SpanSpacing set on the same list are ignored.");
    }

    /// <summary>The structure of the rows changed (grouping, span, group templates): every row is built again.</summary>
    private void ApplyStructure(bool templatesChanged = false)
    {
        Model.Configure(IsGrouped, LayoutSpan, IsGrouped && GroupHeaderTemplate is not null, IsGrouped && GroupFooterTemplate is not null, force: templatesChanged);
        DropViews();
        UpdateItemSizing();
    }

    /// <summary>Bindable property for <see cref="ItemsLayout"/>.</summary>
    public static readonly BindableProperty ItemsLayoutProperty = BindableProperty.Create(nameof(ItemsLayout), typeof(IItemsLayout), BindableDeclaringType, null,
        validateValue: SkUiValidate.NotNull,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).OnItemsLayoutChanged((IItemsLayout?)value),
        defaultValueCreator: _ => new LinearItemsLayout(ItemsLayoutOrientation.Vertical));

    /// <summary>
    /// MAUI's items layout: a <see cref="LinearItemsLayout"/> (XAML: <c>"VerticalList"</c>, <c>"HorizontalList"</c>) or a
    /// <see cref="GridItemsLayout"/> (<c>"VerticalGrid, 2"</c>), as a string or an element. Once set, it decides the list's
    /// orientation, span, the gap between rows and the gap between the items of a row, also as the layout object changes;
    /// <see cref="Orientation"/>, <see cref="Span"/>, <see cref="ItemSpacing"/> and <see cref="SpanSpacing"/> keep their values
    /// and apply again only when it is cleared (setting both is reported once). Its <c>SnapPointsType</c> and
    /// <c>SnapPointsAlignment</c> decide where drags, flings and wheel scrolling end: on a row lined up with the viewport's
    /// start, center or end, or at either end of the list. Not set (default), it reads as a vertical list with no snap points,
    /// and those properties apply.
    /// </summary>
    public IItemsLayout ItemsLayout { get => (IItemsLayout)GetValue(ItemsLayoutProperty); set => SetValue(ItemsLayoutProperty, value); }

    /// <summary>Sets <see cref="ItemsLayout"/> (same as the property setter).</summary>
    public SkUiCollectionView SetItemsLayout(IItemsLayout value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ItemsLayout = value;
        return this;
    }

    /// <summary>The items layout the app set, read by <see cref="ApplyLayout"/>; <c>null</c>: the list's own properties apply.</summary>
    private ItemsLayout? _appItemsLayout;
    private SkUiWeakListener<SkUiCollectionView>? _itemsLayoutListener;
    private bool _layoutOverrideReported;

    private void OnItemsLayoutChanged(IItemsLayout? layout)
    {
        // Cleared, the property reads its default layout again, which leaves the list's properties in charge.
        _appItemsLayout = IsSet(ItemsLayoutProperty) ? layout as ItemsLayout : null;
        // Layouts are often shared (LinearItemsLayout.Vertical is static): a weak listener keeps the list collectable.
        (_itemsLayoutListener ??= new SkUiWeakListener<SkUiCollectionView>(this, static (view, change) =>
        {
            if (change.Kind == SkUiChangeKind.Property)
                view.ApplyLayout();
        })).Listen(_appItemsLayout);
        OnLayoutPropertyChanged();
    }

    /// <summary>Bindable property for <see cref="ItemSizingStrategy"/>.</summary>
    public static readonly BindableProperty ItemSizingStrategyProperty = BindableProperty.Create(nameof(ItemSizingStrategy), typeof(ItemSizingStrategy),
        BindableDeclaringType, ItemSizingStrategy.MeasureAllItems,
        validateValue: (_, value) => Enum.IsDefined((ItemSizingStrategy)value),
        propertyChanged: (view, _, _) => ((SkUiCollectionView)view).UpdateItemSizing());

    /// <summary>
    /// MAUI's sizing strategy: <see cref="ItemSizingStrategy.MeasureAllItems"/> (default: every row as it measures) or
    /// <see cref="ItemSizingStrategy.MeasureFirstItem"/>: the first row measured gives every row its size, as
    /// <see cref="ItemExtent"/> would (which wins when set). Measured again when the list's width (height, horizontal) or the
    /// items' sizing changes. A grouped list measures every row, since its group headers are rows too.
    /// </summary>
    public ItemSizingStrategy ItemSizingStrategy { get => (ItemSizingStrategy)GetValue(ItemSizingStrategyProperty); set => SetValue(ItemSizingStrategyProperty, value); }

    /// <summary>Sets <see cref="ItemSizingStrategy"/> (same as the property setter).</summary>
    public SkUiCollectionView SetItemSizingStrategy(ItemSizingStrategy value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        ItemSizingStrategy = value;
        return this;
    }

    private void UpdateItemSizing() => ItemsHost.SizesFromFirstItem = ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem && !IsGrouped;

    #endregion

    #region Scrolling

    /// <summary>Bindable property for <see cref="VerticalScrollBarVisibility"/>.</summary>
    public static readonly BindableProperty VerticalScrollBarVisibilityProperty = BindableProperty.Create(nameof(VerticalScrollBarVisibility),
        typeof(ScrollBarVisibility), BindableDeclaringType, ScrollBarVisibility.Default,
        validateValue: (_, value) => Enum.IsDefined((ScrollBarVisibility)value),
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).Scroller.VerticalScrollBarVisibility = (ScrollBarVisibility)value);

    /// <summary>Bindable property for <see cref="HorizontalScrollBarVisibility"/>.</summary>
    public static readonly BindableProperty HorizontalScrollBarVisibilityProperty = BindableProperty.Create(nameof(HorizontalScrollBarVisibility),
        typeof(ScrollBarVisibility), BindableDeclaringType, ScrollBarVisibility.Default,
        validateValue: (_, value) => Enum.IsDefined((ScrollBarVisibility)value),
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).Scroller.HorizontalScrollBarVisibility = (ScrollBarVisibility)value);

    /// <summary>Bindable property for <see cref="Overscroll"/>.</summary>
    public static readonly BindableProperty OverscrollProperty = BindableProperty.Create(nameof(Overscroll), typeof(SkUiOverscrollMode),
        BindableDeclaringType, SkUiOverscrollMode.Default,
        validateValue: (_, value) => Enum.IsDefined((SkUiOverscrollMode)value),
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).Scroller.Overscroll = (SkUiOverscrollMode)value);

    /// <summary>The scroll bar of a vertical list (MAUI's visibility values; see <see cref="SkUiScrollView.VerticalScrollBarVisibility"/>).</summary>
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => (ScrollBarVisibility)GetValue(VerticalScrollBarVisibilityProperty);
        set => SetValue(VerticalScrollBarVisibilityProperty, value);
    }

    /// <summary>Sets <see cref="VerticalScrollBarVisibility"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="ScrollBarVisibility"/>.</exception>
    public SkUiCollectionView SetVerticalScrollBarVisibility(ScrollBarVisibility value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        VerticalScrollBarVisibility = value;
        return this;
    }

    /// <summary>The scroll bar of a horizontal list.</summary>
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => (ScrollBarVisibility)GetValue(HorizontalScrollBarVisibilityProperty);
        set => SetValue(HorizontalScrollBarVisibilityProperty, value);
    }

    /// <summary>Sets <see cref="HorizontalScrollBarVisibility"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="ScrollBarVisibility"/>.</exception>
    public SkUiCollectionView SetHorizontalScrollBarVisibility(ScrollBarVisibility value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        HorizontalScrollBarVisibility = value;
        return this;
    }

    /// <summary>Bindable property for <see cref="ViewportInsets"/>.</summary>
    public static readonly BindableProperty ViewportInsetsProperty = BindableProperty.Create(nameof(ViewportInsets), typeof(Thickness), BindableDeclaringType, default(Thickness),
        validateValue: SkUiValidate.ThicknessValue,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).OnViewportInsetsChanged((Thickness)value));

    /// <summary>
    /// The parts of the list covered by views drawn over it (translucent bars of an edge-to-edge page), in DIPs on each physical
    /// edge (default none): the items scroll under them and are not covered at the ends of the list. Scroll bars,
    /// <see cref="ScrollTo(int, int, ScrollToPosition, bool)"/>, <see cref="KeepSelectionVisible"/>, snap points, the load-more
    /// triggers and reordering's auto-scroll use the band left uncovered; the sticky header and footer and sticky group
    /// headers are drawn inside it, pinned under the bars, and the refresh indicator comes down from its start. See
    /// <see cref="SkUiScrollView.ViewportInsets"/>. SkiaUi extension.
    /// </summary>
    public Thickness ViewportInsets
    {
        get => (Thickness)GetValue(ViewportInsetsProperty);
        set => SetValue(ViewportInsetsProperty, value);
    }

    /// <summary>Sets <see cref="ViewportInsets"/> (same as the property setter).</summary>
    public SkUiCollectionView SetViewportInsets(Thickness value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        ViewportInsets = value;
        return this;
    }

    private void OnViewportInsetsChanged(Thickness value)
    {
        Scroller.ViewportInsets = value;
        InvalidateMeasureOverride();
    }

    /// <inheritdoc cref="SkUiScrollView.Overscroll" />
    public SkUiOverscrollMode Overscroll { get => (SkUiOverscrollMode)GetValue(OverscrollProperty); set => SetValue(OverscrollProperty, value); }

    /// <summary>Sets <see cref="Overscroll"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiOverscrollMode"/>.</exception>
    public SkUiCollectionView SetOverscroll(SkUiOverscrollMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        Overscroll = value;
        return this;
    }

    /// <summary>The vertical scroll offset in DIPs (the header, when not sticky, scrolls with the items).</summary>
    public double ScrollY => Scroller.ScrollY;

    /// <summary>The horizontal scroll offset in DIPs (of a horizontal list).</summary>
    public double ScrollX => Scroller.ScrollX;

    /// <summary>
    /// The extent of what scrolls, in DIPs and in the coordinates of <see cref="ScrollX"/> / <see cref="ScrollY"/>: the
    /// header and footer when they scroll, the items, and the room kept for a sticky header and footer and for
    /// <see cref="ViewportInsets"/> (while the soft keyboard covers the bottom of a vertical list in which a text field has
    /// focus, the room it covers, in place of a smaller bottom inset). The list scrolls up to
    /// <c>ContentSize - ViewportSize</c> along its axis (0 when that is negative).
    /// </summary>
    /// <remarks>
    /// Items not measured yet count at an estimate (<see cref="EstimatedItemSize"/>, else the average of the measured ones),
    /// so with items of different sizes the value changes as items are measured, also while the list scrolls; with
    /// <see cref="ItemExtent"/> it is exact, and with <see cref="ItemSizingStrategy.MeasureFirstItem"/> on an ungrouped list it
    /// is exact once the first item is measured (before that, rows count at the estimate; a grouped list measures every row).
    /// It raises no <c>PropertyChanged</c>, as on <see cref="SkUiScrollView"/>: read it when needed, in <see cref="Scrolled"/>
    /// or after a layout.
    /// </remarks>
    public Size ContentSize => Scroller.ContentSize;

    /// <summary>The size of the area the list scrolls in, in DIPs (the view minus scroll bars that reserve room); see <see cref="ContentSize"/>.</summary>
    public Size ViewportSize => Scroller.ViewportSize;

    /// <summary>True while the user drags the list or a fling / animated scroll runs.</summary>
    public bool IsScrolling => Scroller.IsScrolling;

    /// <summary>Raised after the scroll offset changes.</summary>
    public event EventHandler<ScrolledEventArgs>? Scrolled;

    /// <summary>Scrolls to an offset along the list's axis in DIPs, animated on the render thread or at once (a drag or another scroll cancels the task).</summary>
    public Task ScrollToAsync(double offset, bool animated = true) =>
        _horizontal ? Scroller.ScrollToAsync(offset, 0, animated) : Scroller.ScrollToAsync(0, offset, animated);

    private void OnScrollerScrolled(object? sender, ScrolledEventArgs args)
    {
        if (Controller.Dragging)
            LoadMore.UserScrolled = true;
        Scrolled?.Invoke(this, args);
        // The body correcting the offset for the load-more row in its layout: the arrange follows (and updates the header).
        if (_correctingForLoadMoreRow)
            return;
        UpdateStickyGroupHeader();
        CheckLoadMore();
    }

    #endregion

    #region Header, footer, empty view

    private static BindableProperty ViewProperty(string name, Action<SkUiCollectionView> changed) => BindableProperty.Create(
        name, typeof(ISkUiView), BindableDeclaringType, null,
        validateValue: (bindable, value) =>
        {
            var owner = (SkUiCollectionView)bindable;
            if (value is ISkUiView child && !ReferenceEquals(owner.GetValue(owner.PropertyNamed(name)), child))
                owner.ValidateChild(child);
            return true;
        },
        propertyChanged: (bindable, _, _) => changed((SkUiCollectionView)bindable));

    private BindableProperty PropertyNamed(string name) => name switch
    {
        nameof(Header) => HeaderProperty,
        nameof(Footer) => FooterProperty,
        _ => EmptyViewProperty
    };

    /// <summary>Bindable property for <see cref="Header"/>.</summary>
    public static readonly BindableProperty HeaderProperty = ViewProperty(nameof(Header), view => view.OnHeaderChanged());

    /// <summary>Bindable property for <see cref="HeaderTemplate"/>.</summary>
    public static readonly BindableProperty HeaderTemplateProperty = BindableProperty.Create(nameof(HeaderTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).OnTemplateChanged(((SkUiCollectionView)bindable).HeaderSlot));

    /// <summary>Bindable property for <see cref="IsStickyHeader"/>.</summary>
    public static readonly BindableProperty IsStickyHeaderProperty = BindableProperty.Create(nameof(IsStickyHeader), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).PlaceHeader());

    /// <summary>Bindable property for <see cref="Footer"/>.</summary>
    public static readonly BindableProperty FooterProperty = ViewProperty(nameof(Footer), view => view.OnFooterChanged());

    /// <summary>Bindable property for <see cref="FooterTemplate"/>.</summary>
    public static readonly BindableProperty FooterTemplateProperty = BindableProperty.Create(nameof(FooterTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).OnTemplateChanged(((SkUiCollectionView)bindable).FooterSlot));

    /// <summary>Bindable property for <see cref="IsStickyFooter"/>.</summary>
    public static readonly BindableProperty IsStickyFooterProperty = BindableProperty.Create(nameof(IsStickyFooter), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).PlaceFooter());

    /// <summary>Bindable property for <see cref="EmptyView"/>.</summary>
    public static readonly BindableProperty EmptyViewProperty = ViewProperty(nameof(EmptyView), view => view.OnEmptyViewChanged());

    /// <summary>Bindable property for <see cref="EmptyViewTemplate"/>.</summary>
    public static readonly BindableProperty EmptyViewTemplateProperty = BindableProperty.Create(nameof(EmptyViewTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).OnTemplateChanged(((SkUiCollectionView)bindable).EmptySlot));

    /// <summary>
    /// A drawn view before the items: it scrolls with them, or stays at the start with <see cref="IsStickyHeader"/>. In XAML,
    /// text makes a label of it (<c>Header="Contacts"</c>, as MAUI's string header).
    /// </summary>
    [TypeConverter(typeof(SkUiTextViewTypeConverter))]
    public ISkUiView? Header { get => (ISkUiView?)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    /// <summary>
    /// Creates <see cref="Header"/> when it is not set (drawn views; a <see cref="DataTemplateSelector"/> chooses by the
    /// binding context), once the list is in a tree. Its binding context is the list's.
    /// </summary>
    public DataTemplate? HeaderTemplate { get => (DataTemplate?)GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }

    /// <summary>
    /// Whether the header stays at the start while the items scroll (default <c>false</c>: it scrolls away with them). A sticky
    /// header is drawn over the list, and the items scroll behind it: give it a translucent background, margins or rounded
    /// corners to let them show through. At the start of the list the first item is after it (the list's content starts
    /// after the header's size, margins included), scrolling to an item places it after it, and the scroll bar runs
    /// beside the uncovered part. Scrolling does not re-record it.
    /// </summary>
    public bool IsStickyHeader { get => (bool)GetValue(IsStickyHeaderProperty); set => SetValue(IsStickyHeaderProperty, value); }

    /// <summary>
    /// A drawn view after the items: it scrolls with them (right after the last item), or stays at the end with
    /// <see cref="IsStickyFooter"/>. In XAML, text makes a label of it, as for <see cref="Header"/>.
    /// </summary>
    [TypeConverter(typeof(SkUiTextViewTypeConverter))]
    public ISkUiView? Footer { get => (ISkUiView?)GetValue(FooterProperty); set => SetValue(FooterProperty, value); }

    /// <summary>Creates <see cref="Footer"/> when it is not set; see <see cref="HeaderTemplate"/>.</summary>
    public DataTemplate? FooterTemplate { get => (DataTemplate?)GetValue(FooterTemplateProperty); set => SetValue(FooterTemplateProperty, value); }

    /// <summary>
    /// Whether the footer stays at the end while the items scroll, drawn over the list as a sticky header is (see
    /// <see cref="IsStickyHeader"/>): at the end of the list the last item is before it.
    /// </summary>
    public bool IsStickyFooter { get => (bool)GetValue(IsStickyFooterProperty); set => SetValue(IsStickyFooterProperty, value); }

    /// <summary>
    /// A drawn view shown instead of the items while there are none (<see cref="ItemsSource"/> is <c>null</c> or empty; a
    /// grouped list with groups but no rows to show is empty too), between the header and the footer; it fills the space
    /// the list has left (center its content to place it in the middle).
    /// </summary>
    /// <remarks>In XAML, text makes a label of it, centered (<c>EmptyView="No results"</c>, as MAUI's string empty view).</remarks>
    [TypeConverter(typeof(SkUiCenteredTextViewTypeConverter))]
    public ISkUiView? EmptyView { get => (ISkUiView?)GetValue(EmptyViewProperty); set => SetValue(EmptyViewProperty, value); }

    /// <summary>Creates <see cref="EmptyView"/> when it is not set, the first time the list is empty; see <see cref="HeaderTemplate"/>.</summary>
    public DataTemplate? EmptyViewTemplate { get => (DataTemplate?)GetValue(EmptyViewTemplateProperty); set => SetValue(EmptyViewTemplateProperty, value); }

    /// <summary>Sets <see cref="Header"/> (same as the property setter).</summary>
    public SkUiCollectionView SetHeader(ISkUiView? value, bool sticky = false)
    {
        if (!ReferenceEquals(Header, value) && value is not null) ValidateChild(value);
        Header = value;
        IsStickyHeader = sticky;
        return this;
    }

    /// <summary>Sets <see cref="Footer"/> (same as the property setter).</summary>
    public SkUiCollectionView SetFooter(ISkUiView? value, bool sticky = false)
    {
        if (!ReferenceEquals(Footer, value) && value is not null) ValidateChild(value);
        Footer = value;
        IsStickyFooter = sticky;
        return this;
    }

    /// <summary>Sets <see cref="EmptyView"/> (same as the property setter).</summary>
    public SkUiCollectionView SetEmptyView(ISkUiView? value)
    {
        if (!ReferenceEquals(EmptyView, value) && value is not null) ValidateChild(value);
        EmptyView = value;
        return this;
    }

    /// <summary>Whether the list has no rows to show (the empty view shows).</summary>
    internal bool IsEmpty => _isEmpty;

    private void OnHeaderChanged()
    {
        HeaderSlot.OnContentChanged();
        if (Header is null && !HeaderSlot.IsSetting && Parent is not null)
            HeaderSlot.Ensure(); // cleared by the app: the template provides it again
        PlaceHeader();
    }

    private void PlaceHeader() => Place(Header, IsStickyHeader, ref _stickyHeaderHost, ref Body.HeaderHost);

    private void PlaceFooter() => Place(Footer, IsStickyFooter, ref _stickyFooterHost, ref Body.FooterHost);

    private void OnFooterChanged()
    {
        FooterSlot.OnContentChanged();
        if (Footer is null && !FooterSlot.IsSetting && Parent is not null)
            FooterSlot.Ensure();
        PlaceFooter();
    }

    /// <summary>
    /// Shows <paramref name="view"/> in the sticky or the scrolled host (taken out of the other first: a view has one
    /// parent). A host is created, and attached, the first time it shows a view; once created it stays (empty, it measures
    /// nothing).
    /// </summary>
    private void Place(ISkUiView? view, bool sticky, ref StickyHost? stickyHost, ref SkUiContentView? scrolledHost)
    {
        SetContent(sticky ? scrolledHost : stickyHost, null);
        if (sticky)
            SetContent(view is null ? stickyHost : stickyHost ??= Adopt(new StickyHost(Controller)), view);
        else
            SetContent(view is null ? scrolledHost : scrolledHost ??= Body.Adopt(new SkUiContentView()), view);
    }

    private static void SetContent(SkUiContentView? host, ISkUiView? view)
    {
        if (host is not null && !ReferenceEquals(host.Content, view))
            host.Content = view;
    }

    /// <summary>Attaches a part created on demand (before it gets content, so the content's layout change reaches the list).</summary>
    private T Adopt<T>(T part) where T : SkUiView
    {
        AttachChild(part);
        return part;
    }

    /// <summary>Which header and footer hosts exist (tests).</summary>
    internal (bool StickyHeader, bool StickyFooter, bool Header, bool Footer) CreatedHosts =>
        (_stickyHeaderHost is not null, _stickyFooterHost is not null, Body.HeaderHost is not null, Body.FooterHost is not null);

    private void OnEmptyViewChanged()
    {
        EmptySlot.OnContentChanged();
        if (EmptyView is null && !EmptySlot.IsSetting && _isEmpty && Parent is not null)
            EmptySlot.Ensure();
        Body.EmptyHost.Content = EmptyView;
        UpdateEmpty(); // the empty host shows only with a view
    }

    private void OnTemplateChanged(SkUiContentSlot slot)
    {
        slot.OnTemplateChanged();
        EnsureTemplateContent();
    }

    /// <summary>Creates template content where it is needed (once in a tree, so every property set before applies first).</summary>
    private void EnsureTemplateContent()
    {
        if (Parent is null)
            return;
        HeaderSlot.Ensure();
        FooterSlot.Ensure();
        if (_isEmpty)
            EmptySlot.Ensure();
    }

    /// <inheritdoc />
    protected override void OnParentSet()
    {
        base.OnParentSet();
        if (Parent is null)
            CancelReorder();
        EnsureTemplateContent();
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        var reselected = HeaderSlot.Reselect() | FooterSlot.Reselect() | EmptySlot.Reselect();
        if (reselected)
            EnsureTemplateContent();
    }

    private void UpdateEmpty()
    {
        var empty = Model.RowCount == 0;
        // In a skeleton made from content, an empty list shows placeholder items instead of its empty view.
        var placeholders = empty && WantsPlaceholders();
        var wantsEmptyView = empty && !placeholders;
        // Only an empty view that exists takes space (it fills what the other parts leave): without one, the footer follows
        // the header as it follows the last item.
        if (empty == _isEmpty && placeholders == _showsPlaceholders && Body.EmptyHost.IsVisible == (wantsEmptyView && EmptyView is not null))
            return;
        _isEmpty = empty;
        SetPlaceholders(placeholders);
        if (wantsEmptyView && Parent is not null)
            EmptySlot.Ensure(); // template content: setting EmptyView comes back here first
        Body.EmptyHost.IsVisible = wantsEmptyView && EmptyView is not null;
        Body.InvalidateBody();
    }

    #endregion

    #region Pull to refresh

    /// <summary>Bindable property for <see cref="IsPullToRefreshEnabled"/>.</summary>
    public static readonly BindableProperty IsPullToRefreshEnabledProperty = BindableProperty.Create(nameof(IsPullToRefreshEnabled), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).UpdatePull());

    /// <summary>Bindable property for <see cref="IsRefreshing"/> (two-way by default: a pull sets it).</summary>
    public static readonly BindableProperty IsRefreshingProperty = BindableProperty.Create(nameof(IsRefreshing), typeof(bool), BindableDeclaringType, false,
        BindingMode.TwoWay,
        propertyChanged: (bindable, _, value) => ((SkUiCollectionView)bindable).Refresh.OnIsRefreshingChanged((bool)value));

    /// <summary>Bindable property for <see cref="RefreshCommand"/>.</summary>
    public static readonly BindableProperty RefreshCommandProperty = BindableProperty.Create(nameof(RefreshCommand), typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="RefreshCommandParameter"/>.</summary>
    public static readonly BindableProperty RefreshCommandParameterProperty = BindableProperty.Create(nameof(RefreshCommandParameter), typeof(object), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="RefreshColor"/>.</summary>
    public static readonly BindableProperty RefreshColorProperty = BindableProperty.Create(nameof(RefreshColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (bindable, _, value) => ((SkUiCollectionView)bindable).Refresh.Indicator.SetColor((Color?)value));

    /// <summary>Bindable property for <see cref="RefreshStyle"/>.</summary>
    public static readonly BindableProperty RefreshStyleProperty = BindableProperty.Create(nameof(RefreshStyle), typeof(SkUiRefreshStyle), BindableDeclaringType,
        SkUiRefreshStyle.Default, validateValue: (_, value) => Enum.IsDefined((SkUiRefreshStyle)value),
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).Refresh.OnSettingsChanged());

    /// <summary>Bindable property for <see cref="RefreshEdge"/>.</summary>
    public static readonly BindableProperty RefreshEdgeProperty = BindableProperty.Create(nameof(RefreshEdge), typeof(SkUiRefreshEdge), BindableDeclaringType,
        SkUiRefreshEdge.Top, validateValue: SkUiValidate.Defined<SkUiRefreshEdge>,
        propertyChanged: (bindable, _, value) => ((SkUiCollectionView)bindable).OnRefreshEdgeChanged((SkUiRefreshEdge)value));

    /// <summary>Bindable property for <see cref="RefreshTriggerDistance"/>.</summary>
    public static readonly BindableProperty RefreshTriggerDistanceProperty = BindableProperty.Create(nameof(RefreshTriggerDistance), typeof(double), BindableDeclaringType,
        0d, validateValue: SkUiValidate.NonNegative,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).Refresh.OnSettingsChanged());

    /// <summary>Bindable property for <see cref="IsMousePullEnabled"/>.</summary>
    public static readonly BindableProperty IsMousePullEnabledProperty = BindableProperty.Create(nameof(IsMousePullEnabled), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (bindable, _, _) => ((SkUiCollectionView)bindable).Refresh.OnSettingsChanged());

    /// <summary>Bindable property for <see cref="RefreshCompletion"/>.</summary>
    public static readonly BindableProperty RefreshCompletionProperty = BindableProperty.Create(nameof(RefreshCompletion), typeof(SkUiRefreshCompletion), BindableDeclaringType,
        SkUiRefreshCompletion.Manual, validateValue: (_, value) => Enum.IsDefined((SkUiRefreshCompletion)value));

    /// <summary>
    /// Whether pulling the <see cref="RefreshEdge"/> (the top) and releasing it starts a refresh (default <c>false</c>). The pull works
    /// also when the items do not fill the list and when overscroll is off: the refresh indicator (<see cref="RefreshIndicator"/>)
    /// comes in with the pull, and a release past <see cref="RefreshTriggerDistance"/> sets <see cref="IsRefreshing"/>. Touch
    /// and pen drags pull; mouse drags only with <see cref="IsMousePullEnabled"/>. A horizontal list is pulled only with a side as its edge.
    /// </summary>
    public bool IsPullToRefreshEnabled { get => (bool)GetValue(IsPullToRefreshEnabledProperty); set => SetValue(IsPullToRefreshEnabledProperty, value); }

    /// <summary>
    /// Whether a refresh runs: the indicator spins at the <see cref="RefreshEdge"/>. Set to <c>true</c> (by a pull or by the app, as MAUI's
    /// <c>RefreshView</c>) it raises <see cref="Refreshing"/> and runs <see cref="RefreshCommand"/>; it goes back to
    /// <c>false</c> when the app sets it, or by itself with <see cref="SkUiRefreshCompletion.Automatic"/> completion.
    /// </summary>
    public bool IsRefreshing { get => (bool)GetValue(IsRefreshingProperty); set => SetValue(IsRefreshingProperty, value); }

    /// <summary>Runs with <see cref="RefreshCommandParameter"/> when <see cref="IsRefreshing"/> becomes <c>true</c> (when it can execute).</summary>
    public ICommand? RefreshCommand { get => (ICommand?)GetValue(RefreshCommandProperty); set => SetValue(RefreshCommandProperty, value); }

    /// <summary>The parameter of <see cref="RefreshCommand"/>.</summary>
    public object? RefreshCommandParameter { get => GetValue(RefreshCommandParameterProperty); set => SetValue(RefreshCommandParameterProperty, value); }

    /// <summary>The refresh indicator's color; <c>null</c> (default): the accent color.</summary>
    public Color? RefreshColor { get => (Color?)GetValue(RefreshColorProperty); set => SetValue(RefreshColorProperty, value); }

    /// <summary>
    /// How the refresh indicator shows: <see cref="SkUiRefreshStyle.Overlay"/> (a badge over the items),
    /// <see cref="SkUiRefreshStyle.Inline"/> (beside the items, which move: with bounce overscroll), or the look's
    /// (<see cref="SkUiRefreshStyle.Default"/>, default; the default look follows the platform).
    /// </summary>
    public SkUiRefreshStyle RefreshStyle { get => (SkUiRefreshStyle)GetValue(RefreshStyleProperty); set => SetValue(RefreshStyleProperty, value); }

    /// <summary>Sets <see cref="RefreshStyle"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshStyle"/>.</exception>
    public SkUiCollectionView SetRefreshStyle(SkUiRefreshStyle value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshStyle = value;
        return this;
    }

    /// <summary>
    /// The edge that is pulled (default <see cref="SkUiRefreshEdge.Top"/>): the end of a list whose new items come there
    /// (<see cref="SkUiRefreshEdge.Bottom"/>), or, for a horizontal list, <see cref="SkUiRefreshEdge.Left"/> or
    /// <see cref="SkUiRefreshEdge.Right"/> (the physical sides, also right to left). It must lie on the axis the list scrolls
    /// along: an edge across it, such as the default on a horizontal list, pulls nothing (reported once; a
    /// <see cref="SkUiRefreshView"/> around the list can pull it). Items added at the pulled end while it refreshes
    /// (<see cref="SkUiRefreshStyle.Inline"/>) fill the space the indicator held, and what shows stays in place.
    /// </summary>
    public SkUiRefreshEdge RefreshEdge { get => (SkUiRefreshEdge)GetValue(RefreshEdgeProperty); set => SetValue(RefreshEdgeProperty, value); }

    /// <summary>Sets <see cref="RefreshEdge"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshEdge"/>.</exception>
    public SkUiCollectionView SetRefreshEdge(SkUiRefreshEdge value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshEdge = value;
        return this;
    }

    private void OnRefreshEdgeChanged(SkUiRefreshEdge value)
    {
        _pullEdge = new SkUiPullEdge(value);
        _refreshEdgeReported = false;
        UpdatePull();
        // The keyboard moves the indicator's layer only for the bottom.
        InvalidateMeasure();
    }

    /// <summary>Whether <see cref="RefreshEdge"/> lies on the axis the list scrolls along.</summary>
    private bool IsRefreshEdgeOnAxis => _pullEdge.IsHorizontal == _horizontal;

    /// <summary>The pull's setting, the edge or the orientation changed.</summary>
    private void UpdatePull() => Refresh.PullEnabled = IsPullToRefreshEnabled && IsRefreshEdgeOnAxis;

    /// <summary>Says once that the pull is on but its edge lies across the list (asked on layout: the properties can be set in any order).</summary>
    private void ReportRefreshEdge()
    {
        if (_refreshEdgeReported || IsRefreshEdgeOnAxis || !IsPullToRefreshEnabled)
            return;
        _refreshEdgeReported = true;
        System.Diagnostics.Trace.TraceWarning(
            $"SkiaUi: SkUiCollectionView.IsPullToRefreshEnabled has no effect: RefreshEdge is {RefreshEdge}, which a {(_horizontal ? "horizontal" : "vertical")} list does not scroll to. Set it to {(_horizontal ? "Left or Right" : "Top or Bottom")}, or put the list in a SkUiRefreshView.");
    }

    /// <summary>How far the edge must be pulled (shown past the edge, DIPs) for a release to refresh; 0 (default): the look's (<see cref="SkUiLook.RefreshTriggerDistance"/>, 64).</summary>
    public double RefreshTriggerDistance { get => (double)GetValue(RefreshTriggerDistanceProperty); set => SetValue(RefreshTriggerDistanceProperty, value); }

    /// <summary>Whether mouse drags pull too (default <c>false</c>: touch and pen only, as desktop apps expect; touch screens of laptops pull).</summary>
    public bool IsMousePullEnabled { get => (bool)GetValue(IsMousePullEnabledProperty); set => SetValue(IsMousePullEnabledProperty, value); }

    /// <summary>
    /// Who sets <see cref="IsRefreshing"/> back to <c>false</c>: the app (<see cref="SkUiRefreshCompletion.Manual"/>, default,
    /// MAUI's rule) or the list when the refresh's work is done (<see cref="SkUiRefreshCompletion.Automatic"/>: an async
    /// command, deferrals taken in <see cref="Refreshing"/>).
    /// </summary>
    public SkUiRefreshCompletion RefreshCompletion { get => (SkUiRefreshCompletion)GetValue(RefreshCompletionProperty); set => SetValue(RefreshCompletionProperty, value); }

    /// <summary>Sets <see cref="RefreshCompletion"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshCompletion"/>.</exception>
    public SkUiCollectionView SetRefreshCompletion(SkUiRefreshCompletion value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshCompletion = value;
        return this;
    }

    /// <summary>The refresh indicator, drawn by the look (style it: <see cref="SkUiCoreRefreshIndicator.Color"/>, a shadow).</summary>
    public SkUiCoreRefreshIndicator RefreshIndicator => Refresh.Indicator;

    /// <summary>
    /// Raised when <see cref="IsRefreshing"/> becomes <c>true</c>, before <see cref="RefreshCommand"/>; with automatic
    /// completion, <see cref="SkUiRefreshingEventArgs.GetDeferral"/> keeps the refresh running until the deferral completes.
    /// </summary>
    public event EventHandler<SkUiRefreshingEventArgs>? Refreshing;

    bool ISkUiRefreshOwner.CanStartRefresh => IsEnabled && (RefreshCommand?.CanExecute(RefreshCommandParameter) ?? true);

    SkUiPullEdge ISkUiRefreshOwner.PullEdge => _pullEdge;

    void ISkUiRefreshOwner.RaiseRefreshing(SkUiRefreshingEventArgs args) => Refreshing?.Invoke(this, args);

    void ISkUiRefreshOwner.WriteIsRefreshing(bool value) => WriteBack(IsRefreshingProperty, value);

    #endregion

    #region Layout

    /// <summary>The scroller of the header, items, empty view and footer (tests).</summary>
    internal SkUiScrollView ScrollView => Scroller;

    /// <summary>The virtual layout of the rows (tests).</summary>
    internal SkUiVirtualVerticalStackLayoutBase RowsLayout => ItemsHost;

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            // Screen order (focus, semantics): the header, the current group's header, the list, the footer; the refresh indicator.
            if (_stickyHeaderHost is not null)
                yield return _stickyHeaderHost;
            if (_stickyGroupHost is not null)
                yield return _stickyGroupHost;
            yield return Scroller;
            if (_stickyFooterHost is not null)
                yield return _stickyFooterHost;
            if (_dragHost is not null)
                yield return _dragHost;
            yield return Refresh.Layer;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Drawn (and hit-tested) above the list: the sticky group header, the sticky header and footer, an item being reordered,
    /// then the refresh indicator.
    /// </remarks>
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        children.Add(Scroller);
        if (_stickyGroupHost is not null)
            children.Add(_stickyGroupHost);
        if (_stickyHeaderHost is not null)
            children.Add(_stickyHeaderHost);
        if (_stickyFooterHost is not null)
            children.Add(_stickyFooterHost);
        if (_dragHost is not null)
            children.Add(_dragHost);
        children.Add(Refresh.Layer);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The list fills the view and a sticky header or footer is drawn over it, inside <see cref="ViewportInsets"/>: their sizes
    /// along the axis become the scroller's <see cref="SkUiScrollView.Insets"/>, so the items scroll behind them but are never
    /// covered at the start or the end.
    /// </remarks>
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        // Placeholder items fill the viewport (a list added to a skeleton finds out here).
        var viewport = Along(new Size(widthConstraint, heightConstraint));
        _viewportLength = double.IsFinite(viewport) ? viewport : Along(new Size(Width, Height));
        UpdateEmpty();
        // The sticky parts fit between the insets across the axis.
        var insets = ViewportInsets;
        var partWidth = Math.Max(0, widthConstraint - insets.HorizontalThickness);
        var partHeight = Math.Max(0, heightConstraint - insets.VerticalThickness);
        var header = MeasurePart(_stickyHeaderHost, partWidth, partHeight);
        var footer = MeasurePart(_stickyFooterHost, partWidth, partHeight);
        Scroller.Insets = (Along(header), Along(footer));
        var list = ((IView)Scroller).Measure(widthConstraint, heightConstraint);
        MeasurePart(_stickyGroupHost, partWidth, partHeight);
        ((IView)Refresh.Layer).Measure(widthConstraint, double.PositiveInfinity);
        ((IView?)_dragHost)?.Measure(widthConstraint, heightConstraint);
        var alongInsets = _horizontal ? insets.HorizontalThickness : insets.VerticalThickness;
        var acrossInsets = _horizontal ? insets.VerticalThickness : insets.HorizontalThickness;
        var across = Math.Max(Across(list), Math.Max(Across(header), Across(footer)) + acrossInsets);
        var along = Math.Max(Along(list), Along(header) + Along(footer) + alongInsets);
        return _horizontal ? new Size(along, across) : new Size(across, along);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        var header = AlongOf(_stickyHeaderHost);
        var footer = AlongOf(_stickyFooterHost);
        ((IView)Scroller).Arrange(new Rect(0, 0, size.Width, size.Height));
        // What the insets leave of the view (before mirroring: Left is the side the items start from).
        var insets = ViewportInsets;
        var inside = new Rect(IsRightToLeft ? insets.Right : insets.Left, insets.Top,
            Math.Max(0, size.Width - insets.HorizontalThickness), Math.Max(0, size.Height - insets.VerticalThickness));
        var start = _horizontal ? inside.X : inside.Y;
        var length = Along(inside.Size);
        ((IView?)_stickyHeaderHost)?.Arrange(Slot(start, header, inside));
        ((IView?)_stickyFooterHost)?.Arrange(Slot(start + Math.Max(header, length - footer), footer, inside));
        // The current group's header, below the sticky header (moved by a translation while the next group pushes it).
        ((IView?)_stickyGroupHost)?.Arrange(Slot(start + header, AlongOf(_stickyGroupHost), inside));
        // Between the sticky parts: the indicator comes in from inside the header (or the footer), clipped there. A bottom pull's
        // comes in from above the keyboard, where the items end then.
        var keyboard = _pullEdge.Edge == SkUiRefreshEdge.Bottom && !_horizontal ? Controller.Cover.Bottom - Controller.DrawnCover.Bottom : 0;
        ((IView)Refresh.Layer).Arrange(Slot(start + header, Math.Max(0, length - header - footer - keyboard), inside));
        ReportRefreshEdge();
        // Over the whole list: the proxy of a dragged item is placed by its translation.
        ((IView?)_dragHost)?.Arrange(new Rect(0, 0, size.Width, size.Height));
        UpdateStickyGroupHeader();
        RecheckLoadMore();
        KeepSelectionVisibleAfterArrange(size);
        AnimateItemChanges();
    }

    /// <summary>A size along the list's axis.</summary>
    private double Along(Size size) => _horizontal ? size.Width : size.Height;

    /// <summary>A size across the list's axis.</summary>
    private double Across(Size size) => _horizontal ? size.Height : size.Width;

    /// <summary>The band <paramref name="length"/> long at <paramref name="start"/> along the axis, across all of <paramref name="inside"/>.</summary>
    private Rect Slot(double start, double length, Rect inside) =>
        _horizontal ? new Rect(start, inside.Y, length, inside.Height) : new Rect(inside.X, start, inside.Width, length);

    /// <summary>Measures a part created on demand, unbounded along the axis (nothing when it does not exist).</summary>
    private Size MeasurePart(SkUiView? part, double width, double height) =>
        part is null ? Size.Zero : _horizontal ? ((IView)part).Measure(double.PositiveInfinity, height) : ((IView)part).Measure(width, double.PositiveInfinity);

    /// <summary>The measured size along the axis of a part created on demand (0 when it does not exist or is hidden).</summary>
    private double AlongOf(SkUiView? part) => part is null || !part.IsVisible ? 0 : Along(((IView)part).DesiredSize);

    #endregion
}
