using MauiSkiaUi.Rendering;
using System.Windows.Input;

namespace MauiSkiaUi;

public abstract partial class SkUiVirtualVerticalStackLayoutBase : ISkUiLoadMoreOwner
{
    /// <summary>The load-more engine, created when a load-more property is first set (callbacks can run before the constructor).</summary>
    private SkUiLoadMore? _loadMore;

    private SkUiLoadMore LoadMore => _loadMore ??= new SkUiLoadMore(this, GetType().Name);

    /// <summary>Bindable property for <see cref="LoadMoreMode"/>.</summary>
    public static readonly BindableProperty LoadMoreModeProperty = BindableProperty.Create(nameof(LoadMoreMode), typeof(SkUiLoadMoreMode), BindableDeclaringType, SkUiLoadMoreMode.None,
        validateValue: SkUiValidate.Defined<SkUiLoadMoreMode>,
        propertyChanged: (view, _, _) => ((SkUiVirtualVerticalStackLayoutBase)view).ApplyLoadMoreMode());

    /// <summary>Bindable property for <see cref="LoadMorePosition"/>.</summary>
    public static readonly BindableProperty LoadMorePositionProperty = BindableProperty.Create(nameof(LoadMorePosition), typeof(SkUiLoadMorePosition), BindableDeclaringType, SkUiLoadMorePosition.End,
        validateValue: SkUiValidate.Defined<SkUiLoadMorePosition>,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetPosition((SkUiLoadMorePosition)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommand"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandProperty = BindableProperty.Create(nameof(LoadMoreCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetCommand((ICommand?)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommandParameter"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandParameterProperty = BindableProperty.Create(nameof(LoadMoreCommandParameter), typeof(object), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetParameter(value));

    /// <summary>Bindable property for <see cref="LoadMoreTemplate"/>.</summary>
    public static readonly BindableProperty LoadMoreTemplateProperty = BindableProperty.Create(nameof(LoadMoreTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetTemplate((DataTemplate?)value));

    /// <summary>Bindable property for <see cref="IsLoadMoreActive"/> (two-way by default: the layout sets it when it loads more).</summary>
    public static readonly BindableProperty IsLoadMoreActiveProperty = BindableProperty.Create(nameof(IsLoadMoreActive), typeof(bool), BindableDeclaringType, false,
        BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetActive((bool)value));

    /// <summary>
    /// When the layout asks for more items (<see cref="LoadingMore"/>, <see cref="LoadMoreCommand"/>), as
    /// <see cref="SkUiCollectionView.LoadMoreMode"/>: <see cref="SkUiLoadMoreMode.None"/> (default),
    /// <see cref="SkUiLoadMoreMode.Manual"/> (a load-more row with a button at <see cref="LoadMorePosition"/>),
    /// <see cref="SkUiLoadMoreMode.Auto"/> (when the scroll reaches that end, also when the items do not fill the scroller) or
    /// <see cref="SkUiLoadMoreMode.AutoOnUserScroll"/> (as Auto, once the user has dragged the list since its items were
    /// replaced: a new <c>ItemsSource</c>, or <see cref="ForgetLoadMoreUserScroll"/>). <see cref="RemainingItemsThreshold"/> works independently (to prefetch a page before the
    /// end shows).
    /// </summary>
    public SkUiLoadMoreMode LoadMoreMode { get => (SkUiLoadMoreMode)GetValue(LoadMoreModeProperty); set => SetValue(LoadMoreModeProperty, value); }

    /// <summary>
    /// Where more items load: <see cref="SkUiLoadMorePosition.End"/> (default) or <see cref="SkUiLoadMorePosition.Start"/>
    /// (older messages of a chat): there, items inserted at the start keep what shows in place.
    /// </summary>
    public SkUiLoadMorePosition LoadMorePosition { get => (SkUiLoadMorePosition)GetValue(LoadMorePositionProperty); set => SetValue(LoadMorePositionProperty, value); }

    /// <summary>
    /// Loads more items: runs with <see cref="LoadMoreCommandParameter"/> after <see cref="IsLoadMoreActive"/> became <c>true</c>;
    /// set <see cref="IsLoadMoreActive"/> back to <c>false</c> when the items are added. While it cannot execute there is
    /// nothing more to load: no load-more row, no automatic loading.
    /// </summary>
    public ICommand? LoadMoreCommand { get => (ICommand?)GetValue(LoadMoreCommandProperty); set => SetValue(LoadMoreCommandProperty, value); }

    /// <summary>The parameter of <see cref="LoadMoreCommand"/>.</summary>
    public object? LoadMoreCommandParameter { get => GetValue(LoadMoreCommandParameterProperty); set => SetValue(LoadMoreCommandParameterProperty, value); }

    /// <summary>
    /// Creates the load-more row (drawn views; the layout's binding context), placed before the first item or after the last
    /// (<see cref="LoadMorePosition"/>) inside the <see cref="Padding"/>: shown by <see cref="SkUiLoadMoreMode.Manual"/>
    /// while more can load (a tap on it loads; views in it keep their taps), and by every mode while loading. Default: a
    /// "Load more" button (<see cref="SkUiStrings.LoadMoreText"/>) and a spinner while loading.
    /// </summary>
    public DataTemplate? LoadMoreTemplate { get => (DataTemplate?)GetValue(LoadMoreTemplateProperty); set => SetValue(LoadMoreTemplateProperty, value); }

    /// <summary>
    /// Whether more items are loading: the layout sets it before <see cref="LoadingMore"/> and <see cref="LoadMoreCommand"/>,
    /// and does not ask again until the app sets it back to <c>false</c>. The load-more row shows its loading state meanwhile.
    /// </summary>
    public bool IsLoadMoreActive { get => (bool)GetValue(IsLoadMoreActiveProperty); set => SetValue(IsLoadMoreActiveProperty, value); }

    /// <summary>Raised when the layout asks for more items, before <see cref="LoadMoreCommand"/>.</summary>
    public event EventHandler? LoadingMore
    {
        add
        {
            _loadingMore += value;
            _loadMore?.OnHandlersChanged();
        }
        remove
        {
            _loadingMore -= value;
            _loadMore?.OnHandlersChanged();
        }
    }

    private EventHandler? _loadingMore;

    /// <summary>Sets <see cref="LoadMoreMode"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiLoadMoreMode"/>.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetLoadMoreMode(SkUiLoadMoreMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMoreMode = value;
        return this;
    }

    /// <summary>Sets <see cref="LoadMorePosition"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiLoadMorePosition"/>.</exception>
    public SkUiVirtualVerticalStackLayoutBase SetLoadMorePosition(SkUiLoadMorePosition value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMorePosition = value;
        return this;
    }

    /// <summary>Sets <see cref="LoadMoreCommand"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetLoadMoreCommand(ICommand? value) { LoadMoreCommand = value; return this; }

    /// <summary>Sets <see cref="LoadMoreCommandParameter"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetLoadMoreCommandParameter(object? value) { LoadMoreCommandParameter = value; return this; }

    /// <summary>Sets <see cref="LoadMoreTemplate"/> (same as the property setter).</summary>
    public SkUiVirtualVerticalStackLayoutBase SetLoadMoreTemplate(DataTemplate? value) { LoadMoreTemplate = value; return this; }

    /// <summary>
    /// The mode the load-more engine runs: <see cref="LoadMoreMode"/>, except that an <see cref="SkUiVirtualScrollMode.InfiniteFeed"/>
    /// loads automatically while it is <see cref="SkUiLoadMoreMode.None"/>, and a <see cref="SkUiVirtualScrollMode.Loop"/> never loads.
    /// </summary>
    internal SkUiLoadMoreMode EffectiveLoadMoreMode => VirtualScrollMode switch
    {
        SkUiVirtualScrollMode.Loop => SkUiLoadMoreMode.None,
        SkUiVirtualScrollMode.InfiniteFeed when LoadMoreMode == SkUiLoadMoreMode.None => SkUiLoadMoreMode.Auto,
        _ => LoadMoreMode
    };

    /// <summary>Gives the load-more engine <see cref="EffectiveLoadMoreMode"/> (created only when it is not <see cref="SkUiLoadMoreMode.None"/>).</summary>
    private void ApplyLoadMoreMode()
    {
        var mode = EffectiveLoadMoreMode;
        if (_loadMore is not null || mode != SkUiLoadMoreMode.None)
            LoadMore.SetMode(mode);
    }

    /// <summary>The load-more row, once created (tests).</summary>
    internal SkUiView? LoadMoreRow => _loadMore?.Row;

    /// <summary>
    /// The items were replaced by others (<see cref="SkUiVirtualVerticalStackLayout"/> calls it when its <c>ItemsSource</c> is
    /// set): <see cref="SkUiLoadMoreMode.AutoOnUserScroll"/> waits for the user to drag the list again. Call it from a list
    /// of your own when it shows a new set of items (not on every <see cref="ResetItems"/>).
    /// </summary>
    protected void ForgetLoadMoreUserScroll()
    {
        if (_loadMore is not null)
            _loadMore.UserScrolled = false;
    }

    /// <summary>
    /// Creates what the load-more row shows, for a list of your own that lays it out itself; <c>null</c> (the default):
    /// <see cref="LoadMoreTemplate"/>, or the "Load more" button and spinner. Such a view takes its own taps and calls
    /// <see cref="RequestLoadMore"/>, and shows by <see cref="IsLoadMoreActive"/> whether items are loading.
    /// </summary>
    protected virtual ISkUiView? CreateLoadMoreView() => null;

    /// <summary>
    /// Asks for more items now, as a tap on the load-more row does. Nothing happens while they are loading, while nothing more can
    /// load, or with <see cref="SkUiLoadMoreMode.None"/>.
    /// </summary>
    protected void RequestLoadMore() => _loadMore?.Run();

    ISkUiView? ISkUiLoadMoreOwner.CreateLoadMoreContent() => CreateLoadMoreView();

    (double Length, double Across, bool AtStart) ISkUiVirtualStackHost<ISkUiView>.MeasureLoadMoreRow(double cross, bool horizontal)
    {
        var atStart = _loadMore?.AtStart == true;
        if (_loadMore?.Row is not { IsVisible: true } row)
            return (0, 0, atStart);
        var size = horizontal ? row.Measure(double.PositiveInfinity, cross) : row.Measure(cross, double.PositiveInfinity);
        return horizontal ? (size.Width, size.Height, atStart) : (size.Height, size.Width, atStart);
    }

    void ISkUiVirtualStackHost<ISkUiView>.ArrangeLoadMoreRow(Rect bounds)
    {
        if (_loadMore?.Row is { IsVisible: true } row)
            row.Arrange(bounds);
    }

    /// <summary>What shows changed: the automatic modes check the end after the pass (the command may change the items).</summary>
    bool ISkUiVirtualStackHost<ISkUiView>.WatchesLoadMore => _loadMore is { Mode: SkUiLoadMoreMode.Auto or SkUiLoadMoreMode.AutoOnUserScroll };

    void ISkUiVirtualStackHost<ISkUiView>.CheckLoadMore() => _loadMore?.Check();

    void ISkUiVirtualStackHost<ISkUiView>.RecheckLoadMore() => _loadMore?.Recheck();

    /// <summary>A scroller moved: a drag counts as the user's scroll (<see cref="SkUiLoadMoreMode.AutoOnUserScroll"/>).</summary>
    void ISkUiVirtualStackHost<ISkUiView>.OnAncestorScrolling()
    {
        if (_loadMore is { UserScrolled: false } loadMore && Engine.IsDraggedAlong)
            loadMore.UserScrolled = true;
    }

    void ISkUiLoadMoreOwner.RequestLoadMoreCheck() => Engine.RequestLoadMoreCheck();

    int ISkUiLoadMoreOwner.LoadMoreItemCount => Engine.ItemCount;

    bool ISkUiLoadMoreOwner.LoadMoreEndShows =>
        Engine.ItemCount == 0 || (_loadMore?.AtStart == true ? FirstIndexInBand == 0 : LastIndexInBand == Engine.ItemCount - 1);

    bool ISkUiLoadMoreOwner.HasLoadingMoreHandlers => _loadingMore is not null;

    void ISkUiLoadMoreOwner.WriteLoadMoreActive(bool value) => WriteBack(IsLoadMoreActiveProperty, value);

    void ISkUiLoadMoreOwner.RaiseLoadingMore() => _loadingMore?.Invoke(this, EventArgs.Empty);

    void ISkUiLoadMoreOwner.AdoptLoadMoreRow(SkUiView row) => AttachChild(row);

    void ISkUiLoadMoreOwner.OnLoadMoreRowChanged()
    {
        AnchorsAtStart = LoadMore.AnchorsAtStart;
        // The row's length (shown, hidden, another state) and place count in the extent: measured again.
        if (LoadMore.Row is not null || Engine.HasLoadMoreLength)
            InvalidateMeasureOverride();
    }
}
