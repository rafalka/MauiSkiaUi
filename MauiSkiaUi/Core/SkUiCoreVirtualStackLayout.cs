using System.Collections;
using System.Collections.Specialized;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi.Core;

/// <summary>
/// A Core stack whose item nodes are created on demand (analogue of <see cref="SkUiVirtualVerticalStackLayout"/> and
/// <see cref="SkUiVirtualHorizontalStackLayout"/>, on the same engine): only the items near what its ancestor scrollers show
/// exist (the visible window, the intersection of every ancestor <see cref="SkUiCoreScrollView"/>'s and
/// <see cref="SkUiScrollView"/>'s viewport, plus prefetch). Items run top to bottom, or left to right (right to left in
/// right-to-left layouts) with <see cref="Orientation"/>. They come from <see cref="ItemsSource"/> with an item factory
/// (<see cref="SetItemFactory(Func{object?, SkUiCoreNode}, Action{SkUiCoreNode, object?}, Func{object?, object}?)"/>: nodes
/// are recycled per key; incremental <see cref="INotifyCollectionChanged"/> changes), or from an index factory
/// (<see cref="ItemFactory"/>), which can be endless.
/// </summary>
/// <remarks>
/// <para>
/// <b>It needs a drawn scroller above it.</b> The layout does not scroll; it follows the scrollers around it: put it in an
/// <see cref="SkUiCoreScrollView"/> (as its content, or below other content in a scrolled column), or host the Core tree in an
/// <see cref="SkUiScrollView"/>. Without a drawn scroller it creates only the items the surface shows, and reports it once
/// as a <c>SkiaUi:</c> trace line.
/// </para>
/// <para>
/// Sizing (<see cref="ItemExtent"/>, <see cref="EstimatedItemSize"/>, <see cref="QueryItemSize"/>), scroll anchoring,
/// prefetch within a per-frame budget, and recycling work as on <see cref="SkUiVirtualVerticalStackLayoutBase"/>, whose
/// members' documentation applies here. The SkUi layer's load-more row is not on Core: page with
/// <see cref="RemainingItemsThreshold"/>.
/// </para>
/// <code>
/// var list = new SkUiCoreVirtualStackLayout()
///     .SetItemsSource(contacts)
///     .SetItemFactory(_ =&gt; new ContactRow(), (node, item) =&gt; ((ContactRow)node).Show((Contact)item!));
/// var scroller = new SkUiCoreScrollView().SetContent(list);
/// </code>
/// </remarks>
public class SkUiCoreVirtualStackLayout : SkUiCoreNode, ISkUiPadded, ISkUiVirtualizedItems, ISkUiVirtualStackHost<SkUiCoreNode>, ISkUiScrollBarSource
{
    /// <summary>The recycle key of the default labels (items without an item factory).</summary>
    private static readonly object LabelKey = new();

    /// <summary>The recycle key of nodes from an item factory without a key of its own.</summary>
    private static readonly object CreatedKey = new();

    private static readonly System.ComponentModel.PropertyChangedEventArgs FirstVisibleIndexChanged = new(nameof(FirstVisibleIndex));
    private static readonly System.ComponentModel.PropertyChangedEventArgs LastVisibleIndexChanged = new(nameof(LastVisibleIndex));

    private readonly SkUiVirtualStackEngine<SkUiCoreNode> _engine;

    /// <inheritdoc />
    SkUiScrollBarMapping ISkUiScrollBarSource.GetScrollBarMapping(bool vertical)
    {
        var mapping = _engine.ScrollBarMapping(vertical);
        // A round starts where the stack sits in the scrolled content.
        return mapping.Loops ? mapping with { RoundStart = mapping.RoundStart + (vertical ? Frame.Y : Frame.X) } : mapping;
    }
    private StackOrientation _orientation = StackOrientation.Vertical;
    private double _itemSpacing;
    private Thickness _padding;
    private double _itemExtent;
    private double _estimatedItemSize;
    private double _prefetchFactor = 1;
    private double _prefetchDistance = -1;
    private double _prefetchBehindFactor = 0.5;
    private double _releaseFactor = 2;
    private int _remainingItemsThreshold = -1;
    private SkUiVirtualScrollMode _virtualScrollMode;

    private IEnumerable? _itemsSource;
    private IList? _source;
    private bool _sourceIsSnapshot;
    private CollectionObserver? _observer;
    private Func<object?, SkUiCoreNode>? _create;
    private Action<SkUiCoreNode, object?>? _bind;
    private Func<object?, object>? _key;
    private Func<int, SkUiCoreNode?>? _factory;
    private int? _factoryCount;

    /// <summary>Creates a vertical virtual stack without items.</summary>
    public SkUiCoreVirtualStackLayout()
    {
        // A container: items' shadows and overhangs draw outside it, as in the SkUi stacks (SkUiView.DefaultClipToBounds).
        InitClipToBounds(false);
        _engine = new SkUiVirtualStackEngine<SkUiCoreNode>(this);
    }

    /// <summary>The engine (tests).</summary>
    internal SkUiVirtualStackEngine<SkUiCoreNode> Engine => _engine;

    #region Settings

    /// <summary>The direction items follow each other: top to bottom (default) or left to right (right to left in right-to-left layouts), inside a scroller of that direction.</summary>
    public StackOrientation Orientation { get => _orientation; set => SetOrientation(value); }

    /// <summary>Sets <see cref="Orientation"/>: item sizes are forgotten and measured again along the new axis.</summary>
    public SkUiCoreVirtualStackLayout SetOrientation(StackOrientation value)
    {
        SkUiValidate.ThrowIfNotOrientation(value, nameof(value));
        if (SetProperty(ref _orientation, value, nameof(Orientation)))
            _engine.IsHorizontal = value == StackOrientation.Horizontal;
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemSpacing" />
    public double ItemSpacing { get => _itemSpacing; set => SetItemSpacing(value); }

    /// <summary>Sets <see cref="ItemSpacing"/>.</summary>
    public SkUiCoreVirtualStackLayout SetItemSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _itemSpacing, value, nameof(ItemSpacing)))
            _engine.SetItemSpacing(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.Padding" />
    public Thickness Padding { get => _padding; set => SetPadding(value); }

    /// <summary>Sets <see cref="Padding"/>.</summary>
    public SkUiCoreVirtualStackLayout SetPadding(Thickness value)
    {
        if (SetProperty(ref _padding, value, nameof(Padding)))
            _engine.Padding = value;
        return this;
    }

    Thickness ISkUiPadded.ContentInset => _padding;

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemExtent" />
    public double ItemExtent { get => _itemExtent; set => SetItemExtent(value); }

    /// <summary>Sets <see cref="ItemExtent"/>.</summary>
    public SkUiCoreVirtualStackLayout SetItemExtent(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _itemExtent, value, nameof(ItemExtent)))
            _engine.SetItemExtent(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.EstimatedItemSize" />
    public double EstimatedItemSize { get => _estimatedItemSize; set => SetEstimatedItemSize(value); }

    /// <summary>Sets <see cref="EstimatedItemSize"/>.</summary>
    public SkUiCoreVirtualStackLayout SetEstimatedItemSize(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _estimatedItemSize, value, nameof(EstimatedItemSize)))
            _engine.SetEstimatedItemSize(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchFactor" />
    public double PrefetchFactor { get => _prefetchFactor; set => SetPrefetchFactor(value); }

    /// <summary>Sets <see cref="PrefetchFactor"/>.</summary>
    public SkUiCoreVirtualStackLayout SetPrefetchFactor(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _prefetchFactor, value, nameof(PrefetchFactor)))
            _engine.SetPrefetchFactor(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchDistance" />
    public double PrefetchDistance { get => _prefetchDistance; set => SetPrefetchDistance(value); }

    /// <summary>Sets <see cref="PrefetchDistance"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite, or negative and not -1.</exception>
    public SkUiCoreVirtualStackLayout SetPrefetchDistance(double value)
    {
        SkUiVirtualVerticalStackLayoutBase.ThrowIfNotPrefetchDistance(value, nameof(value));
        if (SetProperty(ref _prefetchDistance, value, nameof(PrefetchDistance)))
            _engine.SetPrefetchDistance(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBehindFactor" />
    public double PrefetchBehindFactor { get => _prefetchBehindFactor; set => SetPrefetchBehindFactor(value); }

    /// <summary>Sets <see cref="PrefetchBehindFactor"/>.</summary>
    public SkUiCoreVirtualStackLayout SetPrefetchBehindFactor(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _prefetchBehindFactor, value, nameof(PrefetchBehindFactor)))
            _engine.SetPrefetchBehindFactor(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ReleaseFactor" />
    public double ReleaseFactor { get => _releaseFactor; set => SetReleaseFactor(value); }

    /// <summary>Sets <see cref="ReleaseFactor"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or negative (<see cref="double.PositiveInfinity"/> keeps every item).</exception>
    public SkUiCoreVirtualStackLayout SetReleaseFactor(double value)
    {
        SkUiVirtualVerticalStackLayoutBase.ThrowIfNotReleaseFactor(value, nameof(value));
        if (SetProperty(ref _releaseFactor, value, nameof(ReleaseFactor)))
            _engine.SetReleaseFactor(value);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBudget" />
    public TimeSpan? PrefetchBudget { get => _engine.PrefetchBudget; set => SetPrefetchBudget(value); }

    /// <summary>Sets <see cref="PrefetchBudget"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public SkUiCoreVirtualStackLayout SetPrefetchBudget(TimeSpan? value)
    {
        SkUiVirtualVerticalStackLayoutBase.ThrowIfNotPrefetchBudget(value, nameof(value));
        if (_engine.PrefetchBudget == value)
            return this;
        _engine.PrefetchBudget = value;
        OnPropertyChanged(nameof(PrefetchBudget));
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThreshold" />
    public int RemainingItemsThreshold { get => _remainingItemsThreshold; set => SetRemainingItemsThreshold(value); }

    /// <summary>Sets <see cref="RemainingItemsThreshold"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than -1.</exception>
    public SkUiCoreVirtualStackLayout SetRemainingItemsThreshold(int value)
    {
        SkUiVirtualVerticalStackLayoutBase.ThrowIfNotThreshold(value, nameof(value));
        if (SetProperty(ref _remainingItemsThreshold, value, nameof(RemainingItemsThreshold)))
            _engine.SetRemainingItemsThreshold(value);
        return this;
    }

    /// <summary>
    /// How the ends of the items are treated, as <see cref="SkUiVirtualVerticalStackLayoutBase.VirtualScrollMode"/>, whose
    /// documentation applies here. Core has no load-more row: an <see cref="SkUiVirtualScrollMode.InfiniteFeed"/> pages with
    /// <see cref="RemainingItemsThreshold"/> or an endless <see cref="ItemFactory"/>, and estimates again the items it releases.
    /// </summary>
    public SkUiVirtualScrollMode VirtualScrollMode { get => _virtualScrollMode; set => SetVirtualScrollMode(value); }

    /// <summary>Sets <see cref="VirtualScrollMode"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiVirtualScrollMode"/>.</exception>
    public SkUiCoreVirtualStackLayout SetVirtualScrollMode(SkUiVirtualScrollMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _virtualScrollMode, value, nameof(VirtualScrollMode)))
            _engine.Mode = value;
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize" />
    public Func<int, object?, double>? QueryItemSize { get => _engine.QueryItemSize; set => SetQueryItemSize(value); }

    /// <summary>Sets <see cref="QueryItemSize"/>.</summary>
    public SkUiCoreVirtualStackLayout SetQueryItemSize(Func<int, object?, double>? value)
    {
        if (ReferenceEquals(_engine.QueryItemSize, value))
            return this;
        _engine.QueryItemSize = value;
        OnPropertyChanged(nameof(QueryItemSize));
        return this;
    }

    #endregion

    #region Items

    /// <summary>
    /// The items, one node each from the item factory (<see cref="SetItemFactory(Func{object?, SkUiCoreNode}, Action{SkUiCoreNode, object?}, Func{object?, object}?)"/>;
    /// without one, each item shows its text in an <see cref="SkUiCoreLabel"/>). A list (<see cref="IList"/>) is read by
    /// index; with <see cref="INotifyCollectionChanged"/> its inserts, removes, moves and replacements realize or release only
    /// the items they touch (the source is listened to weakly). Other sequences are copied once. Takes precedence over
    /// <see cref="ItemFactory"/>. Recycled nodes keep their last item until they are bound again; replacing the source drops them.
    /// </summary>
    public IEnumerable? ItemsSource { get => _itemsSource; set => SetItemsSource(value); }

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiCoreVirtualStackLayout SetItemsSource(IEnumerable? value)
    {
        if (ReferenceEquals(_itemsSource, value))
            return this;
        _itemsSource = value;
        (_observer ??= new CollectionObserver(this)).Observe(value as INotifyCollectionChanged);
        ReadSource(value);
        OnItemsChanged();
        // Recycled nodes keep their last item until rebound; items of a replaced source go.
        _engine.ClearRecycledViews();
        OnPropertyChanged(nameof(ItemsSource));
        return this;
    }

    /// <summary>
    /// How the nodes of <see cref="ItemsSource"/>'s items are made: <paramref name="create"/> makes a node for an item,
    /// <paramref name="bind"/> shows an item in a node (again whenever a recycled node shows another item), and
    /// <paramref name="key"/> (optional) gives the recycling key, so nodes made for one kind of item are reused only for that
    /// kind (a template selector's role). Without a factory each item shows its text in an <see cref="SkUiCoreLabel"/>.
    /// Setting a factory makes the nodes again.
    /// </summary>
    public SkUiCoreVirtualStackLayout SetItemFactory(Func<object?, SkUiCoreNode> create, Action<SkUiCoreNode, object?> bind, Func<object?, object>? key = null)
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(bind);
        _create = create;
        _bind = bind;
        _key = key;
        // Nodes of the old factory go; every item is measured again with the new ones.
        _engine.ResetItems(_engine.ItemCount, _engine.HasMoreItems);
        _engine.ClearRecycledViews();
        return this;
    }

    /// <summary>
    /// Creates the node of an item by index when there is no <see cref="ItemsSource"/>: called while scrolling, before the
    /// item shows, again after the item was released. Returning <c>null</c> ends the list when <see cref="ItemFactoryCount"/>
    /// is not set (an endless list asks until then). Factory nodes are not recycled.
    /// </summary>
    public Func<int, SkUiCoreNode?>? ItemFactory { get => _factory; set => SetItemFactory(value, _factoryCount); }

    /// <summary>The number of <see cref="ItemFactory"/> items, or <c>null</c> (default) to ask the factory until it returns <c>null</c>.</summary>
    public int? ItemFactoryCount { get => _factoryCount; set => SetItemFactory(_factory, value); }

    /// <summary>Sets <see cref="ItemFactory"/> and <see cref="ItemFactoryCount"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public SkUiCoreVirtualStackLayout SetItemFactory(Func<int, SkUiCoreNode?>? factory, int? count = null)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "The count cannot be negative.");
        if (ReferenceEquals(_factory, factory) && _factoryCount == count)
            return this;
        var factoryChanged = !ReferenceEquals(_factory, factory);
        var countChanged = _factoryCount != count;
        _factory = factory;
        _factoryCount = count;
        OnItemsChanged();
        if (factoryChanged)
            OnPropertyChanged(nameof(ItemFactory));
        if (countChanged)
            OnPropertyChanged(nameof(ItemFactoryCount));
        return this;
    }

    /// <summary>The number of items known now (an endless list grows as it is scrolled).</summary>
    public int ItemCount => _engine.ItemCount;

    /// <summary>The first item that shows (at least partly), or -1.</summary>
    public int FirstVisibleIndex => _engine.FirstVisibleIndex;

    /// <summary>The last item that shows (at least partly), or -1.</summary>
    public int LastVisibleIndex => _engine.LastVisibleIndex;

    /// <summary>An item node was created or recycled for an item, and measured.</summary>
    public event EventHandler<SkUiCoreVirtualItemEventArgs>? ItemRealized;

    /// <summary>An item node left the layout (far from the window, or its item was removed); nodes with a recycle key are then recycled.</summary>
    public event EventHandler<SkUiCoreVirtualItemEventArgs>? ItemReleased;

    /// <summary><see cref="FirstVisibleIndex"/> or <see cref="LastVisibleIndex"/> changed.</summary>
    public event EventHandler<SkUiVisibleRangeChangedEventArgs>? VisibleRangeChanged;

    /// <summary>The end of the items comes into view; see <see cref="RemainingItemsThreshold"/>.</summary>
    public event EventHandler? RemainingItemsThresholdReached;

    /// <summary>The realized node of the item at <paramref name="index"/>, or <c>null</c> when it is not realized.</summary>
    public SkUiCoreNode? GetRealizedNode(int index) => _engine.GetRealizedView(index);

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemeasureItem" />
    public void RemeasureItem(int index) => _engine.RemeasureItem(index);

    /// <summary>
    /// Scrolls the innermost scroller along the stack's axis so the item at <paramref name="index"/> shows at
    /// <paramref name="position"/> (see <see cref="SkUiVirtualVerticalStackLayoutBase.ScrollToIndex"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item, or <paramref name="position"/> is not defined.</exception>
    public Task ScrollToIndex(int index, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true) =>
        _engine.ScrollToIndex(index, position, animated, afterLayout: false);

    /// <summary>Scrolls to <paramref name="item"/> of <see cref="ItemsSource"/> (found with <see cref="object.Equals(object?)"/>); an item that is not in the list is ignored.</summary>
    public Task ScrollToItem(object? item, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true)
    {
        var index = _source?.IndexOf(item) ?? -1;
        return index < 0 ? Task.CompletedTask : ScrollToIndex(index, position, animated);
    }

    private void ReadSource(IEnumerable? value)
    {
        _sourceIsSnapshot = value is not null and not IList;
        _source = value switch
        {
            null => null,
            IList list => list,
            _ => value.Cast<object?>().ToList()
        };
    }

    /// <summary>The items were replaced: every node goes, sizes are forgotten.</summary>
    private void OnItemsChanged() =>
        _engine.ResetItems(_source?.Count ?? (_factory is null ? 0 : _factoryCount ?? 0),
            hasMoreItems: _source is null && _factory is not null && _factoryCount is null);

    private void OnSourceCollectionChanged(NotifyCollectionChangedEventArgs args)
    {
        if (_source is not { } source)
            return;
        if (_sourceIsSnapshot)
        {
            ReadSource(_itemsSource);
            OnItemsChanged();
            return;
        }
        var count = _engine.ItemCount;
        switch (args.Action)
        {
            // An Add without its index (-1) does not say where: it starts over (below), as any change out of step.
            case NotifyCollectionChangedAction.Add when args.NewItems is { } added && args.NewStartingIndex >= 0
                && args.NewStartingIndex <= count && count + added.Count == source.Count:
                _engine.InsertItems(args.NewStartingIndex, added.Count);
                break;
            case NotifyCollectionChangedAction.Remove when args.OldItems is { } removed && args.OldStartingIndex >= 0
                && args.OldStartingIndex + removed.Count <= count && count - removed.Count == source.Count:
                _engine.RemoveItems(args.OldStartingIndex, removed.Count);
                break;
            case NotifyCollectionChangedAction.Replace when args.NewItems is { } replaced && args.NewStartingIndex >= 0
                && args.NewStartingIndex + replaced.Count <= count && count == source.Count:
                _engine.ReplaceItems(args.NewStartingIndex, replaced.Count);
                break;
            case NotifyCollectionChangedAction.Move when args.OldItems is { } moved && args.OldStartingIndex >= 0 && args.NewStartingIndex >= 0
                && args.OldStartingIndex + moved.Count <= count && args.NewStartingIndex + moved.Count <= count && count == source.Count:
                _engine.MoveItems(args.OldStartingIndex, moved.Count, args.NewStartingIndex);
                break;
            default:
                // A reset, or a change out of step with the list (raised without its indices): start over.
                OnItemsChanged();
                break;
        }
    }

    /// <summary>Listens to the items' collection without the collection keeping the layout alive.</summary>
    private sealed class CollectionObserver(SkUiCoreVirtualStackLayout owner)
    {
        private readonly WeakReference<SkUiCoreVirtualStackLayout> _owner = new(owner);
        private INotifyCollectionChanged? _source;

        public void Observe(INotifyCollectionChanged? source)
        {
            if (ReferenceEquals(source, _source))
                return;
            if (_source is not null)
                _source.CollectionChanged -= OnCollectionChanged;
            _source = source;
            if (source is not null)
                source.CollectionChanged += OnCollectionChanged;
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            if (_owner.TryGetTarget(out var owner))
                owner.OnSourceCollectionChanged(args);
            else
                Observe(null);
        }
    }

    #endregion

    #region Layout

    /// <summary>The realized nodes in index order (the animation root's walk, tests).</summary>
    internal IEnumerable<SkUiCoreNode> RealizedNodes => _engine.RealizedViews;

    /// <inheritdoc />
    internal override double ChildrenSpaceWidth => _engine.ChildrenSpaceWidth(base.ChildrenSpaceWidth);

    /// <inheritdoc />
    internal override IReadOnlyList<IVisualTreeElement> VisualChildren => [.. _engine.RealizedViews];

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        for (var position = 0; position < _engine.RealizedCount; position++)
            children.Add(_engine.RealizedViewAt(position));
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => _engine.Measure(widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => _engine.Arrange(size);

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        // A clock of the previous root no longer ticks this layout; it follows the scrollers it is under now.
        _engine.OnAnimationRootChanged(subtreeDetached || ((ISkUiRenderable)this).RenderParent is null);
    }

    #endregion

    #region The engine's host

    ISkUiRenderable ISkUiVirtualStackHost<SkUiCoreNode>.Node => this;

    Rect ISkUiVirtualStackHost<SkUiCoreNode>.Frame => Frame;

    bool ISkUiVirtualStackHost<SkUiCoreNode>.IsRightToLeft => IsRightToLeft;

    bool ISkUiVirtualStackHost<SkUiCoreNode>.IsVisible => IsVisible;

    bool ISkUiVirtualStackHost<SkUiCoreNode>.IsShown => IsShownNow();

    bool ISkUiVirtualStackHost<SkUiCoreNode>.HasValidMeasure => HasValidMeasure;

    SkUiAnimationClock ISkUiVirtualStackHost<SkUiCoreNode>.AnimationClock => AnimationClock;

    string ISkUiVirtualStackHost<SkUiCoreNode>.DiagnosticName => string.IsNullOrEmpty(AutomationId) ? GetType().Name : $"{GetType().Name} '{AutomationId}'";

    void ISkUiVirtualStackHost<SkUiCoreNode>.InvalidateOwnMeasure() => InvalidateMeasure();

    void ISkUiVirtualStackHost<SkUiCoreNode>.InvalidateMeasureFromChild() => InvalidateMeasureFromChild();

    void ISkUiVirtualStackHost<SkUiCoreNode>.InvalidateLayoutMeasure() => InvalidateMeasure();

    void ISkUiVirtualStackHost<SkUiCoreNode>.InvalidateRenderChildren() => InvalidateRender(SkUiRenderDirty.Children);

    object? ISkUiVirtualStackHost<SkUiCoreNode>.GetRecycleKey(int index)
    {
        if (_source is not { } source || index >= source.Count)
            return null; // index factory nodes are not recycled
        if (_create is null)
            return LabelKey;
        return _key?.Invoke(source[index]) ?? CreatedKey;
    }

    SkUiCoreNode? ISkUiVirtualStackHost<SkUiCoreNode>.CreateItemView(int index, object? recycleKey)
    {
        if (_source is { } source)
            return ReferenceEquals(recycleKey, LabelKey) || _create is null ? new SkUiCoreLabel() : _create(index < source.Count ? source[index] : null);
        return _factory?.Invoke(index);
    }

    void ISkUiVirtualStackHost<SkUiCoreNode>.BindItemView(int index, SkUiCoreNode view, object? recycleKey)
    {
        if (_source is not { } source || index >= source.Count)
            return;
        var item = source[index];
        if (ReferenceEquals(recycleKey, LabelKey))
            ((SkUiCoreLabel)view).SetText(item?.ToString() ?? string.Empty);
        else
            _bind?.Invoke(view, item);
    }

    void ISkUiVirtualStackHost<SkUiCoreNode>.UnbindItemView(int index, SkUiCoreNode view) { }

    object? ISkUiVirtualStackHost<SkUiCoreNode>.GetItem(int index) => _source is { } source && index < source.Count ? source[index] : null;

    void ISkUiVirtualStackHost<SkUiCoreNode>.ValidateItemView(SkUiCoreNode view)
    {
        if (view.Parent is not null || view.HostOwner is not null)
            throw new InvalidOperationException("An item node must be unparented.");
        if (WouldCreateParentCycle(view))
            throw new InvalidOperationException("A Core tree cannot contain a cycle.");
    }

    void ISkUiVirtualStackHost<SkUiCoreNode>.AttachItemView(SkUiCoreNode view) => view.AttachTo(this);

    void ISkUiVirtualStackHost<SkUiCoreNode>.DetachItemView(SkUiCoreNode view) => view.AttachTo(null);

    Size ISkUiVirtualStackHost<SkUiCoreNode>.MeasureItemView(SkUiCoreNode view, double widthConstraint, double heightConstraint) => view.Measure(widthConstraint, heightConstraint);

    void ISkUiVirtualStackHost<SkUiCoreNode>.ArrangeItemView(SkUiCoreNode view, Rect bounds) => view.Arrange(bounds);

    Size ISkUiVirtualStackHost<SkUiCoreNode>.DesiredSizeOf(SkUiCoreNode view) => view.DesiredSize;

    void ISkUiVirtualStackHost<SkUiCoreNode>.InvalidateItemMeasure(SkUiCoreNode view) => view.InvalidateMeasure();

    bool ISkUiVirtualStackHost<SkUiCoreNode>.RaisesItemRealized => ItemRealized is not null;

    bool ISkUiVirtualStackHost<SkUiCoreNode>.RaisesItemReleased => ItemReleased is not null;

    void ISkUiVirtualStackHost<SkUiCoreNode>.OnItemRealized(int index, SkUiCoreNode view, object? item) =>
        ItemRealized?.Invoke(this, new SkUiCoreVirtualItemEventArgs(index, view, item));

    void ISkUiVirtualStackHost<SkUiCoreNode>.OnItemReleased(int index, SkUiCoreNode view, object? item) =>
        ItemReleased?.Invoke(this, new SkUiCoreVirtualItemEventArgs(index, view, item));

    void ISkUiVirtualStackHost<SkUiCoreNode>.OnVisibleRangeChanged(int first, int last)
    {
        RaisePropertyChanged(FirstVisibleIndexChanged);
        RaisePropertyChanged(LastVisibleIndexChanged);
        VisibleRangeChanged?.Invoke(this, new SkUiVisibleRangeChangedEventArgs(first, last));
    }

    void ISkUiVirtualStackHost<SkUiCoreNode>.OnRemainingItemsThresholdReached() => RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);

    (double Length, double Across, bool AtStart) ISkUiVirtualStackHost<SkUiCoreNode>.MeasureLoadMoreRow(double cross, bool horizontal) => (0, 0, false);

    void ISkUiVirtualStackHost<SkUiCoreNode>.ArrangeLoadMoreRow(Rect bounds) { }

    bool ISkUiVirtualStackHost<SkUiCoreNode>.WatchesLoadMore => false;

    void ISkUiVirtualStackHost<SkUiCoreNode>.CheckLoadMore() { }

    void ISkUiVirtualStackHost<SkUiCoreNode>.RecheckLoadMore() { }

    void ISkUiVirtualStackHost<SkUiCoreNode>.OnAncestorScrolling() { }

    #endregion
}

/// <summary>An item node of a <see cref="SkUiCoreVirtualStackLayout"/> was realized (created or recycled, and measured) or released.</summary>
/// <param name="index">The item's index.</param>
/// <param name="node">The item's node.</param>
/// <param name="item">The item of <see cref="SkUiCoreVirtualStackLayout.ItemsSource"/>, or <c>null</c> for nodes of <see cref="SkUiCoreVirtualStackLayout.ItemFactory"/>.</param>
public sealed class SkUiCoreVirtualItemEventArgs(int index, SkUiCoreNode node, object? item) : EventArgs
{
    /// <summary>The item's index.</summary>
    public int Index { get; } = index;

    /// <summary>The item's node.</summary>
    public SkUiCoreNode Node { get; } = node;

    /// <summary>The item of <see cref="SkUiCoreVirtualStackLayout.ItemsSource"/>, or <c>null</c> for nodes of <see cref="SkUiCoreVirtualStackLayout.ItemFactory"/>.</summary>
    public object? Item { get; } = item;
}
