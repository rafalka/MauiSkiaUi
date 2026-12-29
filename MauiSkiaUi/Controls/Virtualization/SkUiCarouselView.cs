using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MauiSkiaUi.Rendering;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn carousel: a scrollable strip of items, one current item, snapping item by item, looping past the last item
/// back to the first (<see cref="Loop"/>, MAUI's default) or stopping at the ends. MAUI's <c>CarouselView</c> API where it
/// fits (<see cref="ItemsSource"/>, <see cref="ItemTemplate"/>, <see cref="Position"/>, <see cref="CurrentItem"/> and their
/// events and commands, <see cref="PeekAreaInsets"/>, <see cref="IndicatorView"/>, the item visual states), with the
/// items layout as properties of its own (<see cref="Orientation"/>, <see cref="ItemSpacing"/>,
/// <see cref="SnapPointsType"/>, <see cref="SnapPointsAlignment"/>), and beyond MAUI: several items in view
/// (<see cref="ItemExtent"/>), effects as items scroll (<see cref="ItemEffect"/>: cover flow, scaling) and loading more
/// items as the end comes near (<see cref="RemainingItemsThreshold"/>). In XAML the element's content is the
/// <see cref="ItemTemplate"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> By default each item fills the carousel along its axis, minus <see cref="PeekAreaInsets"/> (the neighbors
/// peek into the insets), and is centered when current. With <see cref="ItemExtent"/> every item is that long and as many
/// show as fit, <see cref="ItemSpacing"/> apart; <see cref="SnapPointsAlignment"/> says where the current item lines up
/// (<see cref="Microsoft.Maui.Controls.SnapPointsAlignment.Start"/> suits several items in view). Items are as tall as the
/// carousel (as wide, vertically); measured without a height, the carousel is as tall as its tallest item in view.
/// </para>
/// <para>
/// <b>Virtual.</b> Only the items in view and one on either side exist (more with an effect that shows more); their views
/// are recycled per template as the carousel scrolls. Looping repeats the items along a long strip whose middle the
/// carousel returns to as it scrolls (a correction of the offset that nothing shows, also during flings), so it scrolls
/// on in either direction without an end. Scrolling, flings and snaps run on the render thread, as in the scroll view;
/// <see cref="Position"/> follows the item at the snap point while the carousel scrolls.
/// </para>
/// <para>
/// <b>Effects</b> (<see cref="ItemEffect"/>) are evaluated by the compositor for each item from the scroll offset in every
/// frame: scrolling records nothing, and the effect stays smooth while the UI thread is busy.
/// </para>
/// </remarks>
[ContentProperty(nameof(ItemTemplate))]
public partial class SkUiCarouselView : SkUiView, ISkUiScrollStepper
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiCarouselView);

    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    /// <summary>The visual state of the current item's view.</summary>
    public const string CurrentItemVisualState = "CurrentItem";

    /// <summary>The visual state of the view of the item after the current one.</summary>
    public const string NextItemVisualState = "NextItem";

    /// <summary>The visual state of the view of the item before the current one.</summary>
    public const string PreviousItemVisualState = "PreviousItem";

    /// <summary>The visual state of the other items' views.</summary>
    public const string DefaultItemVisualState = "DefaultItem";

    // Parts that need the carousel are created on first use: property callbacks can run before the constructor (MAUI
    // applies app-level implicit styles inside its base constructor; see SkUiView.StyledOr).
    private CarouselScroller? _scroller;
    private ItemsPanel? _panel;
    private readonly SkUiContentView _emptyHost = new();
    private SkUiContentSlot? _emptySlot;
    private SkUiWeakListener<SkUiCarouselView>? _sourceListener;
    private SkUiWeakListener<SkUiCarouselView>? _indicatorListener;
    private IList? _source;
    private DataTemplate? _itemTemplate;
    private bool _horizontal = true;
    private bool _loop = true;
    private bool _scrollAnimated = true;
    private int _position;
    private int _perPage = 1;
    private bool _followingIndicator;
    private bool _syncing;
    private bool? _requestedAnimation;
    private int _targetIndex = -1;
    private bool _requestingScroll;
    private Task _lastScroll = Task.CompletedTask;
    private double _scrollPosition;
    private bool _isDragging;
    private int _remainingItemsThreshold = -1;
    private int _thresholdCount = -1;
    private SkUiIndicatorView? _indicator;
    private SkUiCarouselEffect? _effect;
    private bool _isEmpty = true;

    /// <summary>Creates an empty carousel (GPU-backed when it is a surface of its own).</summary>
    public SkUiCarouselView()
    {
        HwAccelerated = true;
        AttachChild(Scroller);
        AttachChild(_emptyHost);
    }

    private SkUiContentSlot EmptySlot => _emptySlot ??= new SkUiContentSlot(this, EmptyViewProperty, EmptyViewTemplateProperty);

    private SkUiWeakListener<SkUiCarouselView> SourceListener => _sourceListener ??= new(this, static (carousel, change) =>
    {
        if (change.Kind == SkUiChangeKind.Collection)
            carousel.OnSourceChanged();
    });

    private SkUiWeakListener<SkUiCarouselView> IndicatorListener => _indicatorListener ??= new(this, static (carousel, change) =>
    {
        if (change.PropertyName == nameof(SkUiIndicatorView.Position) && change.Sender is SkUiIndicatorView indicator)
            carousel.OnIndicatorPositionChanged(indicator);
    });

    /// <summary>The scroller of the items (created with <see cref="Panel"/>).</summary>
    private CarouselScroller Scroller
    {
        get
        {
            if (_scroller is null)
                CreateScroller();
            return _scroller!;
        }
    }

    /// <summary>The items' panel, the scroller's content.</summary>
    private ItemsPanel Panel
    {
        get
        {
            if (_panel is null)
                CreateScroller();
            return _panel!;
        }
    }

    private void CreateScroller()
    {
        _panel = new ItemsPanel(this);
        _scroller = new CarouselScroller(this)
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            SnapPointsType = SnapPointsType.MandatorySingle,
            Content = _panel
        };
        var controller = ((ISkUiScrollHost)_scroller).Scroller;
        controller.Stepper = this;
        controller.DraggingChanged += _ => UpdateDragging();
        _scroller.RegisterScrollListener(_panel);
        _scroller.Scrolled += (_, _) => OnScrolled();
        _scroller.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsScrolling))
                OnMovingChanged();
        };
    }

    private SkUiScrollController Controller => ((ISkUiScrollHost)Scroller).Scroller;

    /// <summary>
    /// Whether drags along the carousel's axis stay with it, also at its ends: they are not handed to scrollers around it, drawn or
    /// native (a picker's wheel inside a scrolling sheet). See <see cref="SkUiScrollController.KeepsDrags"/>.
    /// </summary>
    internal bool KeepsDrags
    {
        get => Controller.KeepsDrags;
        set => Controller.KeepsDrags = value;
    }

    #region Items

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnItemsSourceChanged((IEnumerable?)value));

    /// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnItemTemplateChanged((DataTemplate?)value));

    /// <summary>
    /// The items, one view each from <see cref="ItemTemplate"/>, with the item as its binding context. A list
    /// (<see cref="IList"/>) is read by index; other sequences are copied. With
    /// <see cref="System.Collections.Specialized.INotifyCollectionChanged"/> (listened to weakly) every change keeps the current
    /// item where it shows (or, when it was removed, the position), and items appended while the carousel flings do not stop
    /// the fling.
    /// </summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>
    /// Creates an item's view (drawn SkUi* views only); a <see cref="DataTemplateSelector"/> chooses per item, and views are
    /// recycled per selected template. Without a template each item shows its text in an <see cref="SkUiLabel"/>.
    /// </summary>
    public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }

    /// <summary>The number of items.</summary>
    public int ItemCount => _source?.Count ?? 0;

    /// <summary>Sets <see cref="ItemsSource"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="ItemTemplate"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemTemplate(DataTemplate? value) { ItemTemplate = value; return this; }

    private void OnItemsSourceChanged(IEnumerable? value)
    {
        SourceListener.Listen(value as System.Collections.Specialized.INotifyCollectionChanged);
        // Recycled views keep their last item until rebound (as MAUI's); items of a replaced source go.
        Panel.ClearPool();
        ItemsChanged(value, keepCurrentItem: false);
    }

    private void OnSourceChanged() => ItemsChanged(ItemsSource, keepCurrentItem: true);

    private void OnItemTemplateChanged(DataTemplate? value)
    {
        _itemTemplate = value;
        // Views of the old templates go; the items are realized again with the new ones.
        Panel.ReleaseAll();
        Panel.ClearPool();
        Panel.Refresh();
    }

    /// <summary>Bindable property for <see cref="ItemsUpdatingScrollMode"/>.</summary>
    public static readonly BindableProperty ItemsUpdatingScrollModeProperty = BindableProperty.Create(nameof(ItemsUpdatingScrollMode),
        typeof(ItemsUpdatingScrollMode), BindableDeclaringType, ItemsUpdatingScrollMode.KeepItemsInView,
        validateValue: (_, value) => Enum.IsDefined((ItemsUpdatingScrollMode)value));

    /// <summary>
    /// Which item is current after the items change (MAUI's values): <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>
    /// (default) the current item, wherever it moved, as before 1.2; <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> the
    /// same <see cref="Position"/>, whichever item is there now; <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> the
    /// last item, also when the source is replaced. MAUI's handlers return to the first item for
    /// <c>KeepItemsInView</c>; the drawn carousel keeps the item in view, as the name says.
    /// </summary>
    public ItemsUpdatingScrollMode ItemsUpdatingScrollMode
    {
        get => (ItemsUpdatingScrollMode)GetValue(ItemsUpdatingScrollModeProperty);
        set => SetValue(ItemsUpdatingScrollModeProperty, value);
    }

    /// <summary>Sets <see cref="ItemsUpdatingScrollMode"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemsUpdatingScrollMode(ItemsUpdatingScrollMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        ItemsUpdatingScrollMode = value;
        return this;
    }

    private int _itemsChanges; // counts the changes of the items: a handler can change them while a change is applied

    /// <summary>
    /// The items changed: read again; the current item stays current where it shows (<paramref name="keepCurrentItem"/>,
    /// found by equality), else the position stays (within the items). <see cref="ItemsUpdatingScrollMode"/> can keep the
    /// position or move to the last item instead.
    /// </summary>
    private void ItemsChanged(IEnumerable? value, bool keepCurrentItem)
    {
        var changes = ++_itemsChanges;
        var previousItem = CurrentItem;
        var previousCount = Panel.Count;
        // A fling, a drag or an animated scroll goes on from where it is: the strip stays that far past the current item.
        var past = Panel.PastItem(_position);
        _source = value switch
        {
            null => null,
            IList list => list,
            _ => value.Cast<object?>().ToList()
        };
        var count = ItemCount;
        // Before the position is read: a handler can ask for another item as the scroll ends.
        if (count > 0 && previousCount == 0 && Controller.IsMotionRunning)
        {
            past = 0;
            StopScrolling(); // to an item that went: it would go on over these
            if (changes != _itemsChanges)
                return; // a handler changed them again, which is applied
        }
        var position = _position;
        var mode = ItemsUpdatingScrollMode;
        if (count > 0 && mode == ItemsUpdatingScrollMode.KeepLastItemInView)
        {
            position = PageStart(count - 1);
            past = 0;
            StopScrolling(); // to the last item, not on from it
        }
        else if (count > 0)
        {
            var keep = keepCurrentItem && mode == ItemsUpdatingScrollMode.KeepItemsInView;
            // Where it is while the item there equals it (equal items), else where it moved.
            var index = !keep || previousItem is null ? -1 : Equals(ItemAt(_position), previousItem) ? _position : _source!.IndexOf(previousItem);
            position = PageStart(index >= 0 ? index : Math.Clamp(Position, 0, count - 1));
        }
        Panel.SetCount(count, position + past);
        if (_targetIndex >= 0)
            _targetIndex = count > 0 ? position : -1;
        UpdateOverscroll();
        _indicator?.CarouselItemsChanged(PageCount);
        if (count > 0)
            ApplyPosition(position, fromScroll: true);
        else if (previousCount > 0)
            ApplyPosition(0, fromScroll: true); // the items went: back to the start, with the current item cleared
        else
            SyncCurrentItem(null);
        UpdateEmpty();
        if (count != previousCount)
            CheckThreshold();
    }

    /// <summary>The items, as a list (<c>null</c> without <see cref="ItemsSource"/>).</summary>
    internal IList? Items => _source;

    /// <summary>The item at <paramref name="index"/>, or <c>null</c> outside the items.</summary>
    private object? ItemAt(int index) => _source is { } source && index >= 0 && index < source.Count ? source[index] : null;

    private static readonly BindablePropertyKey VisibleViewsPropertyKey = BindableProperty.CreateReadOnly(nameof(VisibleViews),
        typeof(ObservableCollection<View>), BindableDeclaringType, null,
        defaultValueCreator: static view => ((SkUiCarouselView)view).CreateVisibleViews());

    /// <summary>Bindable property for <see cref="VisibleViews"/> (read-only).</summary>
    public static readonly BindableProperty VisibleViewsProperty = VisibleViewsPropertyKey.BindableProperty;

    private ObservableCollection<View>? _visibleViews;

    /// <summary>
    /// The item views in view, in the order of the strip (MAUI's <c>CarouselView.VisibleViews</c>): the template root views
    /// whose bounds reach into the viewport, peeking neighbors included, without the views created on either side ahead of
    /// time. With an <see cref="ItemEffect"/>, the views it draws (not transparent, placed and scaled into the viewport). Each
    /// copy of an item a looping carousel shows is listed. Kept current as the carousel scrolls (render-thread flings
    /// included), changed only when the set does; nothing is tracked until it is first read.
    /// </summary>
    public ObservableCollection<View> VisibleViews => (ObservableCollection<View>)GetValue(VisibleViewsProperty);

    private ObservableCollection<View> CreateVisibleViews()
    {
        _visibleViews = [];
        Panel.UpdateVisibleViews();
        return _visibleViews;
    }

    /// <summary>The view the item template created for the item at <paramref name="index"/> while it shows (the one nearest the current place when the items repeat); else <c>null</c>.</summary>
    public ISkUiView? GetRealizedView(int index) => Panel.RealizedView(index);

    #endregion

    #region Position

    /// <summary>Bindable property for <see cref="Position"/> (two-way by default: scrolling sets it).</summary>
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(nameof(Position), typeof(int), BindableDeclaringType, 0, BindingMode.TwoWay,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, old, value) => ((SkUiCarouselView)view).OnPositionChanged((int)value));

    /// <summary>Bindable property for <see cref="CurrentItem"/> (two-way by default: scrolling sets it).</summary>
    public static readonly BindableProperty CurrentItemProperty = BindableProperty.Create(nameof(CurrentItem), typeof(object), BindableDeclaringType, null, BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnCurrentItemChanged(value));

    /// <summary>Bindable property for <see cref="PositionChangedCommand"/>.</summary>
    public static readonly BindableProperty PositionChangedCommandProperty = BindableProperty.Create(nameof(PositionChangedCommand), typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="PositionChangedCommandParameter"/>.</summary>
    public static readonly BindableProperty PositionChangedCommandParameterProperty = BindableProperty.Create(nameof(PositionChangedCommandParameter), typeof(object), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="CurrentItemChangedCommand"/>.</summary>
    public static readonly BindableProperty CurrentItemChangedCommandProperty = BindableProperty.Create(nameof(CurrentItemChangedCommand), typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="CurrentItemChangedCommandParameter"/>.</summary>
    public static readonly BindableProperty CurrentItemChangedCommandParameterProperty = BindableProperty.Create(nameof(CurrentItemChangedCommandParameter), typeof(object), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="IsScrollAnimated"/>.</summary>
    public static readonly BindableProperty IsScrollAnimatedProperty = BindableProperty.Create(nameof(IsScrollAnimated), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view)._scrollAnimated = (bool)value);

    /// <summary>
    /// The current item's index (default 0): the item at the snap point. Scrolling sets it as another item reaches the snap
    /// point; setting it scrolls there (animated with <see cref="IsScrollAnimated"/>; a looping carousel takes the shorter
    /// way round) and keeps it during that scroll. Beyond the last item it becomes the last; set before the items, it applies
    /// once they come.
    /// </summary>
    public int Position { get => (int)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    /// <summary>The current item (default <c>null</c>): the item at <see cref="Position"/>. Setting an item of the list scrolls to it; others are ignored.</summary>
    public object? CurrentItem { get => GetValue(CurrentItemProperty); set => SetValue(CurrentItemProperty, value); }

    /// <summary>Runs with <see cref="PositionChangedCommandParameter"/> after <see cref="Position"/> changes (when it can execute).</summary>
    public ICommand? PositionChangedCommand { get => (ICommand?)GetValue(PositionChangedCommandProperty); set => SetValue(PositionChangedCommandProperty, value); }

    /// <summary>The parameter of <see cref="PositionChangedCommand"/>.</summary>
    public object? PositionChangedCommandParameter { get => GetValue(PositionChangedCommandParameterProperty); set => SetValue(PositionChangedCommandParameterProperty, value); }

    /// <summary>Runs with <see cref="CurrentItemChangedCommandParameter"/> after <see cref="CurrentItem"/> changes (when it can execute).</summary>
    public ICommand? CurrentItemChangedCommand { get => (ICommand?)GetValue(CurrentItemChangedCommandProperty); set => SetValue(CurrentItemChangedCommandProperty, value); }

    /// <summary>The parameter of <see cref="CurrentItemChangedCommand"/>.</summary>
    public object? CurrentItemChangedCommandParameter { get => GetValue(CurrentItemChangedCommandParameterProperty); set => SetValue(CurrentItemChangedCommandParameterProperty, value); }

    /// <summary>Whether setting <see cref="Position"/> or <see cref="CurrentItem"/> scrolls with an animation (default <c>true</c>).</summary>
    public bool IsScrollAnimated { get => (bool)GetValue(IsScrollAnimatedProperty); set => SetValue(IsScrollAnimatedProperty, value); }

    /// <summary>
    /// Where the carousel is, in items: the index of the item at the snap point, fractional while it scrolls (2.5: halfway
    /// from the third item to the fourth). A looping carousel's runs from 0 up to <see cref="ItemCount"/> and wraps. For
    /// effects of the app's own that follow the scrolling (a background that moves with it).
    /// </summary>
    public double ScrollPosition => _scrollPosition;

    /// <summary>Raised after <see cref="Position"/> changes (MAUI's arguments).</summary>
    public event EventHandler<PositionChangedEventArgs>? PositionChanged;

    /// <summary>Raised after <see cref="CurrentItem"/> changes (MAUI's arguments).</summary>
    public event EventHandler<CurrentItemChangedEventArgs>? CurrentItemChanged;

    /// <summary>
    /// Raised as the carousel scrolls (MAUI's arguments): deltas and offsets of the scroller, the first and last items in view
    /// and the item at the snap point.
    /// </summary>
    public event EventHandler<ItemsViewScrolledEventArgs>? Scrolled;

    /// <summary>Sets <see cref="Position"/> (same as the property setter).</summary>
    public SkUiCarouselView SetPosition(int value) { ArgumentOutOfRangeException.ThrowIfNegative(value); Position = value; return this; }

    /// <summary>Sets <see cref="CurrentItem"/> (same as the property setter).</summary>
    public SkUiCarouselView SetCurrentItem(object? value) { CurrentItem = value; return this; }

    /// <summary>Sets <see cref="IsScrollAnimated"/> (same as the property setter).</summary>
    public SkUiCarouselView SetIsScrollAnimated(bool value) { IsScrollAnimated = value; return this; }

    /// <summary>
    /// Scrolls to the item at <paramref name="index"/> (it becomes <see cref="Position"/>), animated on the render thread or
    /// at once; a looping carousel takes the shorter way round. The task completes when the scroll ends; a touch or a newer
    /// scroll cancels it. Before the first layout the carousel starts there.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item.</exception>
    public Task ScrollToIndex(int index, bool animated = true)
    {
        if (index < 0 || index >= ItemCount)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not an item of the carousel.");
        index = PageStart(index);
        if (_positionHandlers == 0)
            DropQueued(); // what threw was no handler of the change (a binding's source): it could not tell
        var request = _newestRequest = new SkUiCarouselScrollRequest(index, animated);
        var outer = (_request, _requestedAnimation); // of a call whose handler makes this one
        (_request, _requestedAnimation) = (request, animated);
        try
        {
            if (Position != index)
                WriteBack(PositionProperty, index); // as a scroll: a one-way binding keeps applying
            else
                ScrollToCurrent(animated, TakeRequest(index));
            // Called while the position is being set (by a handler that hears of it): MAUI sets this one after that.
            if (_positionHandlers > 0 && !_syncing && Position != index)
            {
                _queuedRequest?.Complete(SkUiCarouselScrollRequest.Cancelled);
                _queuedRequest = request;
                _scrollRequest++; // it is newer than the scroll that starts now, if one does
                return request.Wait();
            }
        }
        catch when (_positionHandlers == 0)
        {
            DropQueued(); // as above
            throw;
        }
        finally
        {
            (_request, _requestedAnimation) = outer;
        }
        return TaskOf(request);
    }

    private int _positionHandlers; // above 0 while MAUI tells of a set position: it queues what is set then, and sets it after that

    private SkUiCarouselScrollRequest? _queuedRequest; // a ScrollToIndex whose position MAUI sets after the one being set

    /// <summary>MAUI sets the position of <paramref name="request"/>, a <see cref="ScrollToIndex"/> that had to wait for it.</summary>
    private void RunQueued(SkUiCarouselScrollRequest request)
    {
        _queuedRequest = null;
        bool moved;
        var outer = (_request, _requestedAnimation);
        (_request, _requestedAnimation) = (request, request.Animated);
        try
        {
            ApplyPosition(request.Index, fromScroll: false);
            moved = _request == request;
        }
        catch
        {
            request.Complete(request.Scroll ?? SkUiCarouselScrollRequest.Cancelled);
            throw;
        }
        finally
        {
            (_request, _requestedAnimation) = outer;
        }
        if (moved)
            _queuedRequest = request; // a handler moved its item: that position is set next
        else
            request.Complete(TaskOf(request));
    }

    /// <summary>
    /// A handler of the position being set threw: MAUI leaves the property as being set, and never sets what it queued. Nothing
    /// may wait for that.
    /// </summary>
    private void DropQueued()
    {
        _queuedRequest?.Complete(SkUiCarouselScrollRequest.Cancelled);
        _queuedRequest = null;
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        if (propertyName != nameof(Position))
        {
            base.OnPropertyChanged(propertyName);
            return;
        }
        _positionHandlers++;
        try { base.OnPropertyChanged(propertyName); }
        catch
        {
            DropQueued();
            throw;
        }
        finally { _positionHandlers--; }
    }

    private (int From, int To, bool Forward)? _step;

    /// <summary>Steps to the page from <paramref name="index"/>, the way asked for also when a loop's other way round is shorter.</summary>
    private void StepTo(int index, bool forward, bool animated)
    {
        _step = (_position, index, forward);
        try { _ = ScrollToIndex(index, animated); }
        finally { _step = null; }
    }

    /// <summary>Stops a running scroll; the position is not taken from where it stopped.</summary>
    private void StopScrolling()
    {
        _targetIndex = -1;
        var requesting = _requestingScroll;
        _requestingScroll = true;
        try { Controller.StopToPlace(); }
        finally { _requestingScroll = requesting; }
    }

    /// <summary>Scrolls to <paramref name="item"/> (found with <see cref="object.Equals(object?)"/>); see <see cref="ScrollToIndex"/>. An item that is not in the list is ignored.</summary>
    public Task ScrollToItem(object? item, bool animated = true)
    {
        var index = _source?.IndexOf(item) ?? -1;
        return index < 0 ? Task.CompletedTask : ScrollToIndex(index, animated);
    }

    /// <summary>
    /// MAUI's <c>ItemsView.ScrollTo</c>: scrolls to the item at <paramref name="index"/> (<see cref="ScrollToIndex"/>). The group
    /// and position are ignored (a carousel has no groups, and the item lines up at the snap point).
    /// </summary>
    public void ScrollTo(int index, int groupIndex = -1, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
    {
        ScrollToRequested?.Invoke(this, new ScrollToRequestEventArgs(index, groupIndex, position, animate));
        if (index >= 0 && index < ItemCount)
            _ = ScrollToIndex(index, animate);
    }

    /// <summary>MAUI's <c>ItemsView.ScrollTo</c>: scrolls to <paramref name="item"/> (<see cref="ScrollToItem"/>); the group and position are ignored.</summary>
    public void ScrollTo(object item, object? group = null, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animate = true)
    {
        ScrollToRequested?.Invoke(this, new ScrollToRequestEventArgs(item, group, position, animate));
        _ = ScrollToItem(item, animate);
    }

    /// <summary>Raised by MAUI's <c>ScrollTo</c> methods before the carousel scrolls (MAUI's handlers scroll on it; here it reports).</summary>
    public event EventHandler<ScrollToRequestEventArgs>? ScrollToRequested;

    private void OnPositionChanged(int value)
    {
        _positionHandlers++;
        try { FollowPosition(value); }
        catch
        {
            DropQueued();
            throw;
        }
        finally { _positionHandlers--; }
    }

    private void FollowPosition(int value)
    {
        if (_syncing || _settingItem)
            return;
        var count = ItemCount;
        if (count > 0)
        {
            // Within the items, on a page's first item; coerced before the write (WriteBack skips an unchanged value).
            var coerced = PageStart(Math.Min(value, count - 1));
            if (coerced != value)
            {
                if (_queuedRequest?.Index == value)
                    _queuedRequest.Index = coerced;
                else if (_request?.Index == value)
                    _request.Index = coerced;
                WriteBack(PositionProperty, coerced);
                return;
            }
        }
        if (_queuedRequest is { } queued && queued.Index == value)
            RunQueued(queued);
        else
            ApplyPosition(value, fromScroll: false);
    }

    private bool _settingItem; // while CurrentItem sets the position, which it applies itself

    private void OnCurrentItemChanged(object? value)
    {
        if (_syncing)
            return;
        var index = _source?.IndexOf(value) ?? -1;
        if (index < 0)
        {
            // Not an item: the current item stays (not the previous value, which can be one of items that a handler removed since).
            SyncCurrentItem(ItemAt(_position));
            return;
        }
        // Within a page: its first item is current (MAUI sets a property changed in its own callback after it).
        if (PageStart(index) is var start && start != index)
        {
            WriteBack(CurrentItemProperty, ItemAt(start));
            return;
        }
        if (index == Position)
        {
            AnnounceCurrentItem(value);
            return;
        }
        if (_positionHandlers > 0)
        {
            WriteBack(PositionProperty, index); // MAUI sets it after the position being set
            return;
        }
        // The position first, which tells of the item too, so a handler that changes the items moves it with the item. Applied
        // once it is set: during that, MAUI would queue the positions handlers move it to, and set them once they are outdated.
        _settingItem = true;
        try { WriteBack(PositionProperty, index); }
        catch
        {
            DropQueued();
            throw;
        }
        finally { _settingItem = false; }
        var set = Position; // the index, or what a handler set after it
        var position = ItemCount is > 0 and var count ? PageStart(Math.Min(set, count - 1)) : set;
        var scrolls = _scrollRequest;
        if (_queuedRequest is { } queued && queued.Index == set)
        {
            queued.Index = position;
            RunQueued(queued);
        }
        else
        {
            DropQueued(); // a position set after it won
            ApplyPosition(position, fromScroll: false, keepNewerScroll: true);
        }
        if (_scrollRequest != scrolls)
        {
            DropQueued(); // its item moved, and a handler asked for another
            return;
        }
        // A handler changed the items, which scrolls nowhere, and MAUI sets no position after this one.
        var moved = _queuedRequest;
        _queuedRequest = null;
        try { ScrollToCurrent(moved?.Animated ?? _requestedAnimation ?? _scrollAnimated, moved); }
        catch
        {
            moved?.Complete(moved.Scroll ?? SkUiCarouselScrollRequest.Cancelled);
            throw;
        }
        moved?.Complete(TaskOf(moved));
    }

    /// <summary>
    /// <paramref name="value"/> is the position now (set by the app, or reached by scrolling: <paramref name="fromScroll"/>):
    /// the current item, events, commands, the indicator and the items' visual states follow; set by the app, the carousel
    /// scrolls there.
    /// </summary>
    /// <param name="value">The position.</param>
    /// <param name="fromScroll">Whether scrolling reached it.</param>
    /// <param name="keepNewerScroll">Whether a scroll there that a handler asked for meanwhile goes on, instead of starting another.</param>
    private void ApplyPosition(int value, bool fromScroll, bool keepNewerScroll = false)
    {
        var scrolls = _scrollRequest;
        var request = fromScroll ? null : TakeRequest(value); // before handlers can ask for another
        _position = value;
        if (Position != value)
        {
            _syncing = true;
            try { WriteBack(PositionProperty, value); }
            finally { _syncing = false; }
        }
        var item = ItemAt(value);
        SyncCurrentItem(item);
        AnnounceCurrentItem(item);
        if (HasMovedOn(value, request))
            return;
        AnnouncePosition(value);
        if (HasMovedOn(value, request))
            return;
        _indicator?.FollowCarousel(value / _perPage);
        Panel.UpdateVisualStates();
        if (!fromScroll && (!keepNewerScroll || _scrollRequest == scrolls))
        {
            ScrollToCurrent(request?.Animated ?? _requestedAnimation ?? _scrollAnimated, request);
            // A handler moved the item as the scroll started: the request goes on with the scroll to where it is now. One that
            // waited keeps the scroll that ends it.
            if (request is { Waiting: null })
                HasMovedOn(value, request);
        }
        if (!Controller.IsMoving)
            FollowWithIndicator();
        CheckThreshold();
        InvalidateSemantics();
    }

    /// <summary>Sets <see cref="CurrentItem"/> without treating it as the app's request.</summary>
    private void SyncCurrentItem(object? item)
    {
        if (Equals(CurrentItem, item))
            return;
        _syncing = true;
        try { WriteBack(CurrentItemProperty, item); }
        finally { _syncing = false; }
    }

    private int _scrollRequest; // counts what ends an earlier request to scroll to an item

    private SkUiCarouselScrollRequest? _request; // the ScrollToIndex call that changes the position next

    private SkUiCarouselScrollRequest? _newestRequest; // the last ScrollToIndex call

    private SkUiCarouselScrollRequest? TakeRequest(int position)
    {
        if (_request is not { } request || request.Index != position)
            return null;
        _request = null;
        return request;
    }

    /// <summary>
    /// Whether a handler moved the position on from <paramref name="value"/>. Without a newer request it was the items that
    /// changed: MAUI sets the position they moved to next, and <paramref name="request"/> goes on with that.
    /// </summary>
    private bool HasMovedOn(int value, SkUiCarouselScrollRequest? request)
    {
        if (_position == value)
            return false;
        if (request is not null && request == _newestRequest)
        {
            request.Index = _position;
            _request = request;
        }
        return true;
    }

    /// <summary>
    /// What <paramref name="request"/> returns once its position was applied; without a scroll of its own (a handler moved on
    /// before) it was cancelled by a newer request, or the last scroll goes on.
    /// </summary>
    private Task TaskOf(SkUiCarouselScrollRequest request) =>
        request.Scroll ?? (_newestRequest != request ? SkUiCarouselScrollRequest.Cancelled : _lastScroll);

    /// <summary>Scrolls to <see cref="Position"/>; the position stays there until the scroll ends or a drag takes over.</summary>
    /// <param name="animated">Whether the scroll is animated, once the carousel shows.</param>
    /// <param name="asked">The <see cref="ScrollToIndex"/> call that asks for it, which gets its task.</param>
    private void ScrollToCurrent(bool animated, SkUiCarouselScrollRequest? asked = null)
    {
        if (ItemCount == 0)
        {
            _targetIndex = -1; // a handler emptied the items after another request
            _lastScroll = Task.CompletedTask;
            asked?.Scroll = _lastScroll;
            return;
        }
        asked?.Scroll = SkUiCarouselScrollRequest.Cancelled; // until it is known that nothing newer came
        var request = ++_scrollRequest;
        _targetIndex = _position;
        // The scroller stops a running scroll first, which reports it rests for a moment: the position is not taken from it.
        var requesting = _requestingScroll; // a handler can ask for this scroll while another starts
        _requestingScroll = true;
        Task scroll;
        try
        {
            // Before the target is computed: a looping strip can move back by whole cycles as the motion stops. Without a
            // geometry it would go on from the placement.
            Controller.StopMotion();
            // That raises Scrolled: another item that a handler asked for is newer.
            if (request != _scrollRequest)
                return;
            animated &= IsShown;
            // Not animated it has ended when it returns: only then is it known whether a handler of its Scrolled asked for another.
            scroll = Panel.ScrollToIndex(_position, animated, _step, animated ? asked?.Waiting : null);
        }
        finally
        {
            _requestingScroll = requesting;
        }
        if (request != _scrollRequest)
            return; // it raises Scrolled too when it is not animated, and IsScrolling changes when it is
        _lastScroll = scroll;
        asked?.Scroll = scroll;
        if (scroll.IsCompleted)
            _targetIndex = -1;
    }

    private int _announcedPosition; // the position the last event told of (not the property's previous value: it can pass through others)

    /// <summary>Raises the position's event and command once per change.</summary>
    private void AnnouncePosition(int value)
    {
        var previous = _announcedPosition;
        if (previous == value)
            return;
        _announcedPosition = value;
        if (PositionChanged is { } handler && TryCreatePositionArgs(previous, value) is { } args)
            handler(this, args);
        if (PositionChangedCommand is { } command && command.CanExecute(PositionChangedCommandParameter))
            command.Execute(PositionChangedCommandParameter);
    }

    private object? _announcedItem; // the current item the last event told of

    /// <summary>Raises the current item's event and command once per change (the property can pass through other values on the way).</summary>
    private void AnnounceCurrentItem(object? value)
    {
        var previous = _announcedItem;
        if (Equals(previous, value))
            return;
        _announcedItem = value;
        if (CurrentItemChanged is { } handler && TryCreateCurrentItemArgs(previous, value) is { } args)
            handler(this, args);
        if (CurrentItemChangedCommand is { } command && command.CanExecute(CurrentItemChangedCommandParameter))
            command.Execute(CurrentItemChangedCommandParameter);
    }

    /// <summary>MAUI's position event arguments (internal constructor), or <c>null</c> where it is missing; also used by the Core carousel.</summary>
    internal static PositionChangedEventArgs? TryCreatePositionArgs(int previous, int value)
    {
        try
        {
            return CreatePositionChangedArgs(previous, value);
        }
        catch (MissingMethodException)
        {
            return null;
        }
    }

    /// <summary>MAUI's current-item event arguments (internal constructor), or <c>null</c> where it is missing; also used by the Core carousel.</summary>
    internal static CurrentItemChangedEventArgs? TryCreateCurrentItemArgs(object? previous, object? value)
    {
        try
        {
            return CreateCurrentItemChangedArgs(previous, value);
        }
        catch (MissingMethodException)
        {
            return null;
        }
    }

    // MAUI's event arguments have internal constructors only; the accessors are trimming- and Native-AOT-safe.
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern PositionChangedEventArgs CreatePositionChangedArgs(int previousPosition, int currentPosition);

    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern CurrentItemChangedEventArgs CreateCurrentItemChangedArgs(object? previousItem, object? currentItem);

    #endregion

    #region Scrolling

    /// <summary>Bindable property for <see cref="IsSwipeEnabled"/>.</summary>
    public static readonly BindableProperty IsSwipeEnabledProperty = BindableProperty.Create(nameof(IsSwipeEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnSwipeEnabledChanged((bool)value));

    /// <summary>Bindable property for <see cref="IsBounceEnabled"/>.</summary>
    public static readonly BindableProperty IsBounceEnabledProperty = BindableProperty.Create(nameof(IsBounceEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).UpdateOverscroll());

    /// <summary>Bindable property for <see cref="HorizontalScrollBarVisibility"/>.</summary>
    public static readonly BindableProperty HorizontalScrollBarVisibilityProperty = BindableProperty.Create(nameof(HorizontalScrollBarVisibility),
        typeof(ScrollBarVisibility), BindableDeclaringType, ScrollBarVisibility.Default,
        validateValue: (_, value) => Enum.IsDefined((ScrollBarVisibility)value),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).UpdateScrollBars());

    /// <summary>Bindable property for <see cref="VerticalScrollBarVisibility"/>.</summary>
    public static readonly BindableProperty VerticalScrollBarVisibilityProperty = BindableProperty.Create(nameof(VerticalScrollBarVisibility),
        typeof(ScrollBarVisibility), BindableDeclaringType, ScrollBarVisibility.Default,
        validateValue: (_, value) => Enum.IsDefined((ScrollBarVisibility)value),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).UpdateScrollBars());

    /// <summary>
    /// The scroll bar of a horizontal carousel (MAUI's visibility values; see <see cref="SkUiScrollView.HorizontalScrollBarVisibility"/>).
    /// <see cref="ScrollBarVisibility.Default"/> shows none, as before 1.2: a carousel's position shows in its
    /// <see cref="IndicatorView"/>. A carousel that loops never shows one, as in MAUI.
    /// </summary>
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => (ScrollBarVisibility)GetValue(HorizontalScrollBarVisibilityProperty);
        set => SetValue(HorizontalScrollBarVisibilityProperty, value);
    }

    /// <summary>The scroll bar of a vertical carousel; see <see cref="HorizontalScrollBarVisibility"/>.</summary>
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => (ScrollBarVisibility)GetValue(VerticalScrollBarVisibilityProperty);
        set => SetValue(VerticalScrollBarVisibilityProperty, value);
    }

    /// <summary>Sets <see cref="HorizontalScrollBarVisibility"/> (same as the property setter).</summary>
    public SkUiCarouselView SetHorizontalScrollBarVisibility(ScrollBarVisibility value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        HorizontalScrollBarVisibility = value;
        return this;
    }

    /// <summary>Sets <see cref="VerticalScrollBarVisibility"/> (same as the property setter).</summary>
    public SkUiCarouselView SetVerticalScrollBarVisibility(ScrollBarVisibility value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        VerticalScrollBarVisibility = value;
        return this;
    }

    /// <summary>The strip's scroll bars: none while it loops (a looping strip has no ends to show) or by default.</summary>
    private void UpdateScrollBars()
    {
        Scroller.HorizontalScrollBarVisibility = ShownScrollBar(HorizontalScrollBarVisibility);
        Scroller.VerticalScrollBarVisibility = ShownScrollBar(VerticalScrollBarVisibility);
    }

    private ScrollBarVisibility ShownScrollBar(ScrollBarVisibility value) =>
        Panel.Loops || value == ScrollBarVisibility.Default ? ScrollBarVisibility.Never : value;

    /// <summary>Whether drags and the wheel scroll the carousel (default <c>true</c>); <see cref="Position"/>, the keyboard and screen readers always do.</summary>
    public bool IsSwipeEnabled { get => (bool)GetValue(IsSwipeEnabledProperty); set => SetValue(IsSwipeEnabledProperty, value); }

    /// <summary>
    /// Whether a carousel that does not loop bounces (or stretches, per the look's <see cref="SkUiLook.DefaultOverscroll"/>)
    /// past its first and last items (default <c>true</c>).
    /// </summary>
    public bool IsBounceEnabled { get => (bool)GetValue(IsBounceEnabledProperty); set => SetValue(IsBounceEnabledProperty, value); }

    private static readonly BindablePropertyKey IsDraggingPropertyKey =
        BindableProperty.CreateReadOnly(nameof(IsDragging), typeof(bool), BindableDeclaringType, false);

    /// <summary>Read-only bindable <see cref="IsDragging"/>, as MAUI's: set when a drag starts and ends, not per frame.</summary>
    public static readonly BindableProperty IsDraggingProperty = IsDraggingPropertyKey.BindableProperty;

    /// <summary>Whether the user drags the carousel now.</summary>
    public bool IsDragging => _isDragging;

    /// <summary>Whether the carousel is dragged, flung or animated.</summary>
    public bool IsScrolling => Scroller.IsScrolling;

    /// <summary>Sets <see cref="IsSwipeEnabled"/> (same as the property setter).</summary>
    public SkUiCarouselView SetIsSwipeEnabled(bool value) { IsSwipeEnabled = value; return this; }

    /// <summary>Sets <see cref="IsBounceEnabled"/> (same as the property setter).</summary>
    public SkUiCarouselView SetIsBounceEnabled(bool value) { IsBounceEnabled = value; return this; }

    private void OnSwipeEnabledChanged(bool value)
    {
        Controller.IsUserScrollEnabled = value;
        if (!value)
            Scroller.CancelGestures();
    }

    /// <summary>What depends on whether the strip loops: bouncing at the ends and the scroll bars.</summary>
    private void UpdateOverscroll()
    {
        Scroller.Overscroll = Panel.Loops || !IsBounceEnabled ? SkUiOverscrollMode.None : SkUiOverscrollMode.Default;
        UpdateScrollBars();
    }

    /// <summary>The scroller's offset changed (scrolling, flings, snaps, corrections).</summary>
    private void OnScrolled()
    {
        UpdateDragging();
        if (Controller.Dragging)
            _targetIndex = -1; // a drag takes over from a scroll to a position
        if (!Panel.HasGeometry || ItemCount == 0)
            return;
        var position = Panel.ScrollPosition;
        if (Math.Abs(position - _scrollPosition) > 1e-6)
        {
            _scrollPosition = position;
            OnPropertyChanged(nameof(ScrollPosition));
        }
        if (_targetIndex < 0)
        {
            var current = Panel.CurrentIndex(_position);
            if (current != _position)
                ApplyPosition(current, fromScroll: true);
        }
        FollowWithIndicator();
        if (Scrolled is { } handler)
            handler(this, Panel.CreateScrolledArgs());
        CheckThreshold();
    }

    private void OnMovingChanged()
    {
        OnPropertyChanged(nameof(IsScrolling));
        UpdateDragging();
        if (Controller.IsMoving || _requestingScroll)
            return;
        // Settled: on the snap point of the position reached (or asked for); autoplay waits a full interval from here.
        var asked = _targetIndex >= 0;
        _targetIndex = -1;
        RestartAutoPlay();
        if (Panel.HasGeometry && ItemCount > 0)
        {
            var disturbed = Panel.TakeDisturbed() && !Controller.IsCatching; // a finger that stops it holds it
            var current = asked && disturbed ? _position : Panel.CurrentIndex(_position);
            if (current != _position)
                ApplyPosition(current, fromScroll: true);
            // A change of the items or the layout stopped it on the way: it goes on.
            if (disturbed && (asked || Scroller.SnapPointsType != SnapPointsType.None) && !Controller.IsMoving && !Panel.RestsOn(_position))
                ScrollToCurrent(_scrollAnimated);
        }
        FollowWithIndicator();
    }

    private void UpdateDragging()
    {
        var dragging = Controller.Dragging;
        if (dragging == _isDragging)
            return;
        _isDragging = dragging;
        SetValue(IsDraggingPropertyKey, dragging); // reports IsDragging
    }

    /// <summary>A scroll correction or a layout moved the carousel by whole cycles of its items (looping): what shows stays.</summary>
    internal void OnLayoutScrolled() => OnScrolled();

    #endregion

    #region Layout properties

    /// <summary>Bindable property for <see cref="Loop"/>.</summary>
    public static readonly BindableProperty LoopProperty = BindableProperty.Create(nameof(Loop), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnLayoutChanged(carousel => carousel._loop = (bool)value));

    /// <summary>Bindable property for <see cref="PeekAreaInsets"/>.</summary>
    public static readonly BindableProperty PeekAreaInsetsProperty = BindableProperty.Create(nameof(PeekAreaInsets), typeof(Thickness), BindableDeclaringType, default(Thickness),
        validateValue: (_, value) => value is Thickness insets && IsValidInsets(insets),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutChanged(null));

    /// <summary>Bindable property for <see cref="ItemExtent"/>.</summary>
    public static readonly BindableProperty ItemExtentProperty = BindableProperty.Create(nameof(ItemExtent), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutChanged(null));

    /// <summary>Bindable property for <see cref="ItemSpacing"/>.</summary>
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="Orientation"/>.</summary>
    public static readonly BindableProperty OrientationProperty = BindableProperty.Create(nameof(Orientation), typeof(ItemsLayoutOrientation), BindableDeclaringType,
        ItemsLayoutOrientation.Horizontal, validateValue: (_, value) => Enum.IsDefined((ItemsLayoutOrientation)value),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="SnapPointsType"/>.</summary>
    public static readonly BindableProperty SnapPointsTypeProperty = BindableProperty.Create(nameof(SnapPointsType), typeof(SnapPointsType), BindableDeclaringType,
        SnapPointsType.MandatorySingle, validateValue: (_, value) => Enum.IsDefined((SnapPointsType)value),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutPropertyChanged());

    /// <summary>Bindable property for <see cref="SnapPointsAlignment"/>.</summary>
    public static readonly BindableProperty SnapPointsAlignmentProperty = BindableProperty.Create(nameof(SnapPointsAlignment), typeof(SnapPointsAlignment), BindableDeclaringType,
        SnapPointsAlignment.Center, validateValue: (_, value) => Enum.IsDefined((SnapPointsAlignment)value),
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnLayoutPropertyChanged());

    /// <summary>
    /// Whether scrolling goes on past the last item to the first (and before the first to the last) without an end (default
    /// <c>true</c>, as MAUI's). A single item does not loop.
    /// </summary>
    public bool Loop { get => (bool)GetValue(LoopProperty); set => SetValue(LoopProperty, value); }

    /// <summary>
    /// Room at the start and end of the carousel's axis (left and right; top and bottom when vertical) where the neighbors of
    /// the current item peek in: the items are that much shorter (unless <see cref="ItemExtent"/> sets their length), and a
    /// carousel that does not loop keeps the room before its first item and after its last.
    /// </summary>
    public Thickness PeekAreaInsets { get => (Thickness)GetValue(PeekAreaInsetsProperty); set => SetValue(PeekAreaInsetsProperty, value); }

    /// <summary>
    /// When positive, the length of every item along the axis in DIPs: as many items show as fit, <see cref="ItemSpacing"/>
    /// apart. 0 (default): each item fills the carousel minus <see cref="PeekAreaInsets"/>. SkiaUi extension.
    /// </summary>
    public double ItemExtent { get => (double)GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }

    /// <summary>The gap between items along the axis in DIPs (default 0; MAUI's <c>LinearItemsLayout.ItemSpacing</c>).</summary>
    public double ItemSpacing { get => (double)GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }

    /// <summary>The scroll axis: horizontal (default) or vertical (MAUI's <c>LinearItemsLayout.Orientation</c>).</summary>
    public ItemsLayoutOrientation Orientation { get => (ItemsLayoutOrientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    /// <summary>
    /// How drags and flings end (MAUI's <c>LinearItemsLayout.SnapPointsType</c>): <see cref="SnapPointsType.MandatorySingle"/>
    /// (default) one item per swipe, <see cref="SnapPointsType.Mandatory"/> on the item nearest to where the fling would stop,
    /// <see cref="SnapPointsType.None"/> anywhere.
    /// </summary>
    public SnapPointsType SnapPointsType { get => (SnapPointsType)GetValue(SnapPointsTypeProperty); set => SetValue(SnapPointsTypeProperty, value); }

    /// <summary>
    /// Where the current item lines up (MAUI's <c>LinearItemsLayout.SnapPointsAlignment</c>): <see cref="SnapPointsAlignment.Center"/>
    /// (default) in the middle, <see cref="SnapPointsAlignment.Start"/> or <see cref="SnapPointsAlignment.End"/> at the edges,
    /// inside <see cref="PeekAreaInsets"/>. A carousel that does not loop cannot scroll its first and last items past its ends.
    /// With an <see cref="ItemEffect"/> it is the current item alone also with several <see cref="ItemsPerSnapPoint"/>, and a
    /// centered carousel that does not loop has room at its ends for it.
    /// </summary>
    public SnapPointsAlignment SnapPointsAlignment { get => (SnapPointsAlignment)GetValue(SnapPointsAlignmentProperty); set => SetValue(SnapPointsAlignmentProperty, value); }

    /// <summary>Bindable property for <see cref="ItemsPerSnapPoint"/>.</summary>
    public static readonly BindableProperty ItemsPerSnapPointProperty = BindableProperty.Create(nameof(ItemsPerSnapPoint), typeof(int), BindableDeclaringType, 1,
        validateValue: SkUiValidate.PositiveNumber<int>,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnItemsPerSnapPointChanged((int)value));

    /// <summary>
    /// How many items one snap point moves past (default 1; SkiaUi extension): the items form pages of that many from the
    /// first, and swipes, flings, the keyboard and screen readers move page by page. A looping carousel starts each round again
    /// at its first item, so a short last page is a short step (10 items, 3 per page: 1–3, 4–6, 7–9, 10, then 1–3). With
    /// <see cref="ItemExtent"/> 0 that many items fill the carousel minus <see cref="PeekAreaInsets"/> and the spacing between
    /// them; <see cref="SnapPointsAlignment"/> lines the page up. <see cref="Position"/> is always a page's first item (set to
    /// another item, it goes to that item's page), and a linked <see cref="IndicatorView"/> shows one indicator per page.
    /// </summary>
    public int ItemsPerSnapPoint { get => (int)GetValue(ItemsPerSnapPointProperty); set => SetValue(ItemsPerSnapPointProperty, value); }

    /// <summary>Sets <see cref="ItemsPerSnapPoint"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemsPerSnapPoint(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        ItemsPerSnapPoint = value;
        return this;
    }

    /// <summary>The first item of the page that holds the item at <paramref name="index"/>.</summary>
    private int PageStart(int index) => index - index % _perPage;

    /// <summary>The number of pages of <see cref="ItemsPerSnapPoint"/> items (the last one maybe shorter).</summary>
    private int PageCount => (ItemCount + _perPage - 1) / _perPage;

    /// <summary>The items form pages of another size: the position goes to its page's first item, at once.</summary>
    private void OnItemsPerSnapPointChanged(int value)
    {
        OnLayoutChanged(carousel => carousel._perPage = value);
        // The indicator's count and position change together: its coercion to a count in between asks for nothing.
        _followingIndicator = true;
        try
        {
            var count = ItemCount;
            var page = count > 0 ? PageStart(Math.Min(_position, count - 1)) : _position;
            if (page != _position)
            {
                _requestedAnimation = false;
                try { ApplyPosition(page, fromScroll: false); }
                finally { _requestedAnimation = null; }
            }
            if (_indicator is { } indicator)
            {
                indicator.CarouselItemsChanged(PageCount);
                indicator.FollowCarousel(_position / _perPage);
            }
        }
        finally
        {
            _followingIndicator = false;
        }
        FollowWithIndicator();
    }

    /// <summary>Bindable property for <see cref="ItemsLayout"/>.</summary>
    public static readonly BindableProperty ItemsLayoutProperty = BindableProperty.Create(nameof(ItemsLayout), typeof(LinearItemsLayout), BindableDeclaringType, null,
        validateValue: SkUiValidate.NotNull,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnItemsLayoutChanged((LinearItemsLayout?)value),
        defaultValueCreator: _ => new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
        {
            SnapPointsType = SnapPointsType.MandatorySingle,
            SnapPointsAlignment = SnapPointsAlignment.Center
        });

    /// <summary>
    /// MAUI's items layout of a carousel (XAML: <c>"HorizontalList"</c> / <c>"VerticalList"</c>, or a <see cref="LinearItemsLayout"/>
    /// element). Once set, it decides the orientation, the gap between items and the snap points, also as the layout object
    /// changes; <see cref="Orientation"/>, <see cref="ItemSpacing"/>, <see cref="SnapPointsType"/> and
    /// <see cref="SnapPointsAlignment"/> keep their values and apply again only when it is cleared (setting both is reported
    /// once). Not set (default), it reads as horizontal, one item per swipe, centered, and those properties apply.
    /// </summary>
    [TypeConverter(typeof(CarouselLayoutTypeConverter))]
    public LinearItemsLayout ItemsLayout { get => (LinearItemsLayout)GetValue(ItemsLayoutProperty); set => SetValue(ItemsLayoutProperty, value); }

    /// <summary>Sets <see cref="ItemsLayout"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemsLayout(LinearItemsLayout value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ItemsLayout = value;
        return this;
    }

    /// <summary>The items layout the app set, read by <see cref="ApplyLayout"/>; <c>null</c>: the carousel's own properties apply.</summary>
    private LinearItemsLayout? _appItemsLayout;
    private SkUiWeakListener<SkUiCarouselView>? _itemsLayoutListener;
    private bool _layoutOverrideReported;
    // The spacing and alignment the items were last laid out with (the bindable properties' defaults until then).
    private double _laidOutSpacing;
    private SnapPointsAlignment _laidOutAlignment = SnapPointsAlignment.Center;

    private void OnItemsLayoutChanged(LinearItemsLayout? layout)
    {
        // Cleared, the property reads its default layout again, which leaves the carousel's properties in charge.
        _appItemsLayout = IsSet(ItemsLayoutProperty) ? layout : null;
        // Layouts may be shared and long-lived: a weak listener keeps the carousel collectable.
        (_itemsLayoutListener ??= new SkUiWeakListener<SkUiCarouselView>(this, static (carousel, change) =>
        {
            if (change.Kind == SkUiChangeKind.Property)
                carousel.ApplyLayout();
        })).Listen(_appItemsLayout);
        OnLayoutPropertyChanged();
    }

    /// <summary>The items layout whose changes the carousel follows (tests).</summary>
    internal object? FollowedItemsLayout => _itemsLayoutListener?.Source;

    /// <summary>The layout in use (tests).</summary>
    internal (bool Horizontal, double ItemSpacing, SnapPointsType SnapPointsType, SnapPointsAlignment SnapPointsAlignment) LayoutInUse =>
        (_horizontal, LayoutItemSpacing, Scroller.SnapPointsType, LayoutSnapPointsAlignment);

    /// <summary>The gap between items in use: the items layout's when the app set one, else <see cref="ItemSpacing"/>.</summary>
    private double LayoutItemSpacing => _appItemsLayout is { } layout ? Math.Max(0, layout.ItemSpacing) : ItemSpacing;

    /// <summary>Where the current item lines up: the items layout's when the app set one, else <see cref="SnapPointsAlignment"/>.</summary>
    private SnapPointsAlignment LayoutSnapPointsAlignment => _appItemsLayout?.SnapPointsAlignment ?? SnapPointsAlignment;

    private void OnLayoutPropertyChanged()
    {
        if (_appItemsLayout is not null && !_layoutOverrideReported && (IsSet(OrientationProperty) || IsSet(ItemSpacingProperty)
            || IsSet(SnapPointsTypeProperty) || IsSet(SnapPointsAlignmentProperty)))
        {
            _layoutOverrideReported = true;
            System.Diagnostics.Trace.TraceWarning(
                "SkiaUi: SkUiCarouselView.ItemsLayout is set, so it decides the orientation, spacing and snap points; Orientation, ItemSpacing, SnapPointsType and SnapPointsAlignment set on the same carousel are ignored.");
        }
        ApplyLayout();
    }

    /// <summary>
    /// The layout the carousel uses: <see cref="ItemsLayout"/> when the app set one, else <see cref="Orientation"/>,
    /// <see cref="ItemSpacing"/>, <see cref="SnapPointsType"/> and <see cref="SnapPointsAlignment"/>. When the orientation,
    /// spacing or alignment changed, the current place is kept and the items are laid out again; the snap points type only
    /// goes to the scroller.
    /// </summary>
    private void ApplyLayout()
    {
        var horizontal = (_appItemsLayout?.Orientation ?? Orientation) == ItemsLayoutOrientation.Horizontal;
        var spacing = LayoutItemSpacing;
        var alignment = LayoutSnapPointsAlignment;
        // Exact: an unchanged spacing keeps the items where they are.
        if (horizontal != _horizontal || spacing != _laidOutSpacing || alignment != _laidOutAlignment)
        {
            OnLayoutChanged(carousel => carousel._horizontal = horizontal);
            _laidOutSpacing = spacing;
            _laidOutAlignment = alignment;
        }
        Scroller.Orientation = _horizontal ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
        Scroller.SnapPointsType = _appItemsLayout?.SnapPointsType ?? SnapPointsType;
        if (_indicator is { } indicator)
            indicator.Orientation = _horizontal ? StackOrientation.Horizontal : StackOrientation.Vertical;
    }

    /// <summary>Sets <see cref="Loop"/> (same as the property setter).</summary>
    public SkUiCarouselView SetLoop(bool value) { Loop = value; return this; }

    /// <summary>Sets <see cref="PeekAreaInsets"/> (same as the property setter).</summary>
    public SkUiCarouselView SetPeekAreaInsets(Thickness value)
    {
        if (!IsValidInsets(value)) throw new ArgumentOutOfRangeException(nameof(value), value, "Insets must be finite and not negative.");
        PeekAreaInsets = value;
        return this;
    }

    /// <summary>Sets <see cref="ItemExtent"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemExtent(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); ItemExtent = value; return this; }

    /// <summary>Sets <see cref="ItemSpacing"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); ItemSpacing = value; return this; }

    /// <summary>Sets <see cref="Orientation"/> (same as the property setter).</summary>
    public SkUiCarouselView SetOrientation(ItemsLayoutOrientation value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        Orientation = value;
        return this;
    }

    /// <summary>Sets <see cref="SnapPointsType"/> (same as the property setter).</summary>
    public SkUiCarouselView SetSnapPointsType(SnapPointsType value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        SnapPointsType = value;
        return this;
    }

    /// <summary>Sets <see cref="SnapPointsAlignment"/> (same as the property setter).</summary>
    public SkUiCarouselView SetSnapPointsAlignment(SnapPointsAlignment value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        SnapPointsAlignment = value;
        return this;
    }

    private static bool IsValidInsets(Thickness insets) =>
        double.IsFinite(insets.Left) && double.IsFinite(insets.Top) && double.IsFinite(insets.Right) && double.IsFinite(insets.Bottom)
        && insets is { Left: >= 0, Top: >= 0, Right: >= 0, Bottom: >= 0 };

    /// <summary>A setting of the items' layout changed: the current place is kept, and the items are laid out again.</summary>
    private void OnLayoutChanged(Action<SkUiCarouselView>? apply)
    {
        Panel.KeepCurrentPlace();
        apply?.Invoke(this);
        Panel.Refresh();
        UpdateOverscroll();
        FollowWithIndicator(); // whether its selection wraps (Loop)
    }

    #endregion

    #region Effects

    /// <summary>Bindable property for <see cref="ItemEffect"/>.</summary>
    public static readonly BindableProperty ItemEffectProperty = BindableProperty.Create(nameof(ItemEffect), typeof(SkUiCarouselEffect), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnItemEffectChanged((SkUiCarouselEffect?)value));

    /// <summary>
    /// How items change as they scroll (default <c>null</c>: they move with the scrolling, as in a scroll view): a
    /// <see cref="SkUiCoverFlowEffect"/>, a <see cref="SkUiScaleEffect"/>, or an effect of the app's own. Evaluated on the
    /// render thread for every frame (see <see cref="SkUiCarouselEffect"/>). An effect object can be shared by carousels.
    /// SkiaUi extension.
    /// </summary>
    public SkUiCarouselEffect? ItemEffect { get => (SkUiCarouselEffect?)GetValue(ItemEffectProperty); set => SetValue(ItemEffectProperty, value); }

    /// <summary>Sets <see cref="ItemEffect"/> (same as the property setter).</summary>
    public SkUiCarouselView SetItemEffect(SkUiCarouselEffect? value) { ItemEffect = value; return this; }

    private void OnItemEffectChanged(SkUiCarouselEffect? value)
    {
        if (_effect is not null)
            _effect.Changed -= OnEffectSettingsChanged;
        _effect = value;
        if (value is not null)
            value.Changed += OnEffectSettingsChanged;
        Panel.OnEffectChanged();
    }

    private void OnEffectSettingsChanged(object? sender, EventArgs args) => Panel.OnEffectChanged();

    /// <inheritdoc />
    protected override void OnParentSet()
    {
        base.OnParentSet();
        EnsureEmptyView();
    }

    #endregion

    #region Indicator

    /// <summary>Bindable property for <see cref="IndicatorView"/>.</summary>
    public static readonly BindableProperty IndicatorViewProperty = BindableProperty.Create(nameof(IndicatorView), typeof(SkUiIndicatorView), BindableDeclaringType, null,
        propertyChanged: (view, old, value) => ((SkUiCarouselView)view).OnIndicatorViewChanged((SkUiIndicatorView?)old, (SkUiIndicatorView?)value));

    /// <summary>
    /// An indicator view that shows the carousel's items (MAUI's link, usually <c>{x:Reference}</c>): its count and position
    /// follow the carousel, its selection moves with the scrolling (across the wrap of a looping carousel), and a tap on an
    /// indicator scrolls the carousel to its item. With several <see cref="ItemsPerSnapPoint"/> it shows pages: one indicator
    /// per page, its template bound to the page's first item. A vertical carousel makes its row vertical.
    /// </summary>
    public SkUiIndicatorView? IndicatorView { get => (SkUiIndicatorView?)GetValue(IndicatorViewProperty); set => SetValue(IndicatorViewProperty, value); }

    /// <summary>Sets <see cref="IndicatorView"/> (same as the property setter).</summary>
    public SkUiCarouselView SetIndicatorView(SkUiIndicatorView? value) { IndicatorView = value; return this; }

    private void OnIndicatorViewChanged(SkUiIndicatorView? previous, SkUiIndicatorView? value)
    {
        if (previous is not null && ReferenceEquals(previous.Carousel, this))
            previous.Link(null);
        _indicator = value;
        IndicatorListener.Listen(value);
        if (value is null)
            return;
        value.Carousel?.UnlinkIndicator(value);
        value.Link(this);
        value.CarouselItemsChanged(PageCount);
        value.Orientation = _horizontal ? StackOrientation.Horizontal : StackOrientation.Vertical;
        value.FollowCarousel(_position / _perPage);
        FollowWithIndicator();
    }

    /// <summary>Another carousel links <paramref name="indicator"/>: this one lets it go.</summary>
    private void UnlinkIndicator(SkUiIndicatorView indicator)
    {
        if (!ReferenceEquals(_indicator, indicator))
            return;
        _indicator = null;
        IndicatorListener.Listen(null);
        // A plain set, not WriteBack: this ends a link (usually set by {x:Reference} or code, a manual value), it does not
        // report a value. A handler value would sit on top of the manual one, which would come back as soon as anything else
        // wrote the property, with the indicator linked to the other carousel.
        IndicatorView = null;
    }

    /// <summary>The linked indicator's position changed: a tap (or the app) asks for an item, or a page's first item.</summary>
    private void OnIndicatorPositionChanged(SkUiIndicatorView indicator)
    {
        if (!ReferenceEquals(indicator, _indicator) || _followingIndicator || ItemCount == 0)
            return;
        var index = PageStart(Math.Min(indicator.Position, PageCount - 1) * _perPage);
        if (index != _position)
            WriteBack(PositionProperty, index);
    }

    /// <summary>The indicator draws the scroll position while the carousel moves, and the position once it rests.</summary>
    private void FollowWithIndicator()
    {
        if (_indicator is not { } indicator)
            return;
        var moving = Controller.IsMoving && Panel.HasGeometry;
        indicator.Follow(moving ? Panel.PagePosition : _position / _perPage, Panel.Loops);
    }

    #endregion

    #region Loading more

    /// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdProperty = BindableProperty.Create(nameof(RemainingItemsThreshold), typeof(int), BindableDeclaringType, -1,
        validateValue: SkUiVirtualVerticalStackLayoutBase.IsValidThreshold,
        propertyChanged: (view, _, value) => ((SkUiCarouselView)view).OnRemainingItemsThresholdChanged((int)value));

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommand),
        typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommandParameter"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandParameterProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommandParameter),
        typeof(object), BindableDeclaringType);

    /// <summary>
    /// When the last item in view (in a looping carousel, the current item) is this many items (or fewer) from the end,
    /// <see cref="RemainingItemsThresholdReached"/> is raised (and its command run), once per item count: load the next items,
    /// and it fires again when the new end comes near. -1 (default) never. Items appended keep a running fling going.
    /// </summary>
    public int RemainingItemsThreshold { get => (int)GetValue(RemainingItemsThresholdProperty); set => SetValue(RemainingItemsThresholdProperty, value); }

    /// <summary>Runs with <see cref="RemainingItemsThresholdReached"/> (when it can execute).</summary>
    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    /// <summary>The parameter of <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public object? RemainingItemsThresholdReachedCommandParameter
    {
        get => GetValue(RemainingItemsThresholdReachedCommandParameterProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandParameterProperty, value);
    }

    /// <summary>The end of the items comes near; see <see cref="RemainingItemsThreshold"/>.</summary>
    public event EventHandler? RemainingItemsThresholdReached;

    /// <summary>Sets <see cref="RemainingItemsThreshold"/> (same as the property setter).</summary>
    public SkUiCarouselView SetRemainingItemsThreshold(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
        RemainingItemsThreshold = value;
        return this;
    }

    private void OnRemainingItemsThresholdChanged(int value)
    {
        _remainingItemsThreshold = value;
        _thresholdCount = -1;
        CheckThreshold();
    }

    private void CheckThreshold()
    {
        var count = ItemCount;
        if (_remainingItemsThreshold < 0 || count == 0 || _thresholdCount == count || !Panel.HasGeometry)
            return;
        var last = Panel.Loops ? _position + _perPage - 1 : Panel.LastVisibleIndex;
        if (last < count - 1 - _remainingItemsThreshold)
            return;
        _thresholdCount = count;
        RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);
        var command = RemainingItemsThresholdReachedCommand;
        var parameter = RemainingItemsThresholdReachedCommandParameter;
        if (command?.CanExecute(parameter) == true)
            command.Execute(parameter);
    }

    #endregion

    #region Empty view

    /// <summary>Bindable property for <see cref="EmptyView"/>.</summary>
    public static readonly BindableProperty EmptyViewProperty = BindableProperty.Create(nameof(EmptyView), typeof(ISkUiView), BindableDeclaringType, null,
        validateValue: (bindable, value) =>
        {
            var carousel = (SkUiCarouselView)bindable;
            if (value is ISkUiView view && !ReferenceEquals(carousel.EmptyView, view) && !ReferenceEquals(carousel._emptyHost.Content, view))
                carousel.ValidateChild(view);
            return true;
        },
        propertyChanged: (view, _, _) => ((SkUiCarouselView)view).OnEmptyViewChanged());

    /// <summary>Bindable property for <see cref="EmptyViewTemplate"/>.</summary>
    public static readonly BindableProperty EmptyViewTemplateProperty = BindableProperty.Create(nameof(EmptyViewTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, _) =>
        {
            var carousel = (SkUiCarouselView)view;
            carousel.EmptySlot.OnTemplateChanged();
            carousel.EnsureEmptyView();
        });

    /// <summary>
    /// A drawn view shown instead of the items while there are none (<see cref="ItemsSource"/> is <c>null</c> or empty); it fills
    /// the carousel. In XAML, text makes a label of it, centered (<c>EmptyView="No photos"</c>, as MAUI's string empty view).
    /// </summary>
    [TypeConverter(typeof(SkUiCenteredTextViewTypeConverter))]
    public ISkUiView? EmptyView { get => (ISkUiView?)GetValue(EmptyViewProperty); set => SetValue(EmptyViewProperty, value); }

    /// <summary>Creates <see cref="EmptyView"/> when it is not set, the first time the carousel is empty in a tree (a <see cref="DataTemplateSelector"/> chooses by the binding context).</summary>
    public DataTemplate? EmptyViewTemplate { get => (DataTemplate?)GetValue(EmptyViewTemplateProperty); set => SetValue(EmptyViewTemplateProperty, value); }

    /// <summary>Sets <see cref="EmptyView"/> (same as the property setter).</summary>
    public SkUiCarouselView SetEmptyView(ISkUiView? value)
    {
        if (!ReferenceEquals(EmptyView, value) && value is not null) ValidateChild(value);
        EmptyView = value;
        return this;
    }

    private void OnEmptyViewChanged()
    {
        EmptySlot.OnContentChanged();
        if (EmptyView is null && !EmptySlot.IsSetting)
            EnsureEmptyView();
        _emptyHost.Content = EmptyView;
    }

    private void EnsureEmptyView()
    {
        if (_isEmpty && Parent is not null)
            EmptySlot.Ensure();
    }

    private void UpdateEmpty()
    {
        var empty = ItemCount == 0;
        if (empty == _isEmpty)
            return;
        _isEmpty = empty;
        _emptyHost.IsVisible = empty;
        EnsureEmptyView();
        InvalidateMeasureOverride();
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (EmptySlot.Reselect())
            EnsureEmptyView();
    }

    #endregion

    #region Layout

    /// <summary>The carousel's scroller (tests).</summary>
    internal SkUiScrollView ScrollView => Scroller;

    /// <summary>The panel of the items (tests).</summary>
    internal (int First, int Last) RealizedSlots => Panel.RealizedSlots;

    /// <summary>The visual states of the realized item views (tests).</summary>
    internal IEnumerable<(int Index, string? State)> ItemVisualStates => Panel.VisualStates;

    /// <summary>The visual state of the item view at <paramref name="index"/> (tests).</summary>
    internal string? ItemVisualState(int index) => Panel.VisualStateOf(index);

    /// <summary>The panel's item layout (tests): item length, stride, slots and copies of the items.</summary>
    internal (double Extent, double Stride, int Slots, int Copies) Geometry => Panel.GeometryInfo;

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            yield return Scroller;
            yield return _emptyHost;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        UpdateEmpty();
        var empty = _isEmpty ? ((IView)_emptyHost).Measure(widthConstraint, heightConstraint) : Size.Zero;
        var length = _horizontal ? Panel.Offer(widthConstraint, heightConstraint) : Panel.Offer(heightConstraint, widthConstraint);
        var size = ((IView)Scroller).Measure(widthConstraint, heightConstraint);
        // Unbounded along the axis, the carousel is as long as its viewport (an item and the peek insets), not its strip.
        size = _horizontal
            ? new Size(double.IsFinite(widthConstraint) ? Math.Min(size.Width, length) : length, size.Height)
            : new Size(size.Width, double.IsFinite(heightConstraint) ? Math.Min(size.Height, length) : length);
        return new Size(Math.Max(size.Width, empty.Width), Math.Max(size.Height, empty.Height));
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        var bounds = new Rect(0, 0, size.Width, size.Height);
        // Items that fill the carousel are as long as its arranged viewport, which the measure may not have known.
        Panel.SetViewport(_horizontal ? size.Width : size.Height);
        ((IView)Scroller).Measure(size.Width, size.Height);
        ((IView)Scroller).Arrange(bounds);
        if (_isEmpty)
        {
            ((IView)_emptyHost).Measure(size.Width, size.Height);
            ((IView)_emptyHost).Arrange(bounds);
        }
    }

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged()
    {
        base.OnEffectiveFlowDirectionChanged();
        // A vertical strip's offset does not depend on the direction (and an implicit style can run in the base constructor).
        if (_panel is null || !_horizontal)
            return;
        _targetIndex = -1;
        _requestingScroll = true;
        try { Panel.Place(_position); } // the offset is the other direction's: only the position says where the strip is
        finally { _requestingScroll = false; }
    }

    #endregion

    #region Keyboard and screen readers

    /// <summary>A step towards larger offsets (<paramref name="forward"/>), as the next or previous item in the reading direction.</summary>
    private bool LogicalForward(bool forward) => _horizontal && IsRightToLeft ? !forward : forward;

    /// <summary>Whether there is an item on that side of the current one without going round.</summary>
    private bool HasItemPast(bool forward) => LogicalForward(forward) ? _position < PageStart(ItemCount - 1) : _position > 0;

    bool ISkUiScrollStepper.CanStep(bool forward) => PageCount > 1 && (Panel.Loops || HasItemPast(forward));

    bool ISkUiScrollStepper.WrapsAround(bool forward) => PageCount > 1 && Panel.Loops && !HasItemPast(forward);

    bool ISkUiScrollStepper.IsPastWrap(ISkUiRenderable node) => Panel.IsPastWrap(node);

    bool ISkUiScrollStepper.Step(bool forward, bool page)
    {
        if (!((ISkUiScrollStepper)this).CanStep(forward))
            return false;
        // A page of ItemsPerSnapPoint items; looping, past the last page to the first and before the first to the last.
        var last = PageStart(ItemCount - 1);
        var next = _position + (LogicalForward(forward) ? _perPage : -_perPage);
        StepTo(next > last ? 0 : next < 0 ? last : next, LogicalForward(forward), animated: true);
        return true;
    }

    bool ISkUiScrollStepper.StepToEdge(bool end)
    {
        var count = ItemCount;
        var target = end ? PageStart(count - 1) : 0;
        if (count == 0 || target == _position)
            return false;
        _ = ScrollToIndex(target);
        return true;
    }

    #endregion
}
