using System.Windows.Input;

namespace MauiSkiaUi;

public partial class SkUiCollectionView : ISkUiLoadMoreOwner
{
    /// <summary>While the body corrects the scroll offset for the load-more row (in its measure): see <c>BodyPart.KeepWhatShows</c>.</summary>
    private bool _correctingForLoadMoreRow;

    /// <summary>The load-more engine (created on first use: callbacks can run before the constructor).</summary>
    private SkUiLoadMore? _loadMore;

    private SkUiLoadMore LoadMore => _loadMore ??= new SkUiLoadMore(this, nameof(SkUiCollectionView));

    /// <summary>Bindable property for <see cref="LoadMoreMode"/>.</summary>
    public static readonly BindableProperty LoadMoreModeProperty = BindableProperty.Create(nameof(LoadMoreMode), typeof(SkUiLoadMoreMode), BindableDeclaringType, SkUiLoadMoreMode.None,
        validateValue: SkUiValidate.Defined<SkUiLoadMoreMode>,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetMode((SkUiLoadMoreMode)value));

    /// <summary>Bindable property for <see cref="LoadMorePosition"/>.</summary>
    public static readonly BindableProperty LoadMorePositionProperty = BindableProperty.Create(nameof(LoadMorePosition), typeof(SkUiLoadMorePosition), BindableDeclaringType, SkUiLoadMorePosition.End,
        validateValue: SkUiValidate.Defined<SkUiLoadMorePosition>,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetPosition((SkUiLoadMorePosition)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommand"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandProperty = BindableProperty.Create(nameof(LoadMoreCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetCommand((ICommand?)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommandParameter"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandParameterProperty = BindableProperty.Create(nameof(LoadMoreCommandParameter), typeof(object), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetParameter(value));

    /// <summary>Bindable property for <see cref="LoadMoreTemplate"/>.</summary>
    public static readonly BindableProperty LoadMoreTemplateProperty = BindableProperty.Create(nameof(LoadMoreTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetTemplate((DataTemplate?)value));

    /// <summary>Bindable property for <see cref="IsLoadMoreActive"/> (two-way by default: the list sets it when it loads more).</summary>
    public static readonly BindableProperty IsLoadMoreActiveProperty = BindableProperty.Create(nameof(IsLoadMoreActive), typeof(bool), BindableDeclaringType, false,
        BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiCollectionView)view).LoadMore.SetActive((bool)value));

    /// <summary>
    /// When the list asks for more items (<see cref="LoadingMore"/>, <see cref="LoadMoreCommand"/>):
    /// <see cref="SkUiLoadMoreMode.None"/> (default), <see cref="SkUiLoadMoreMode.Manual"/> (a load-more row with a button at
    /// <see cref="LoadMorePosition"/>), <see cref="SkUiLoadMoreMode.Auto"/> (when the scroll reaches that end, also when the
    /// items do not fill the list) or <see cref="SkUiLoadMoreMode.AutoOnUserScroll"/> (as Auto, once the user has scrolled).
    /// <see cref="RemainingItemsThreshold"/> works independently (to prefetch a page before the end shows).
    /// </summary>
    public SkUiLoadMoreMode LoadMoreMode { get => (SkUiLoadMoreMode)GetValue(LoadMoreModeProperty); set => SetValue(LoadMoreModeProperty, value); }

    /// <summary>Sets <see cref="LoadMoreMode"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiLoadMoreMode"/>.</exception>
    public SkUiCollectionView SetLoadMoreMode(SkUiLoadMoreMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMoreMode = value;
        return this;
    }

    /// <summary>
    /// Where more items load: <see cref="SkUiLoadMorePosition.End"/> (default) or <see cref="SkUiLoadMorePosition.Start"/>
    /// (older messages of a chat): there, items inserted at the start keep what shows in place.
    /// </summary>
    public SkUiLoadMorePosition LoadMorePosition { get => (SkUiLoadMorePosition)GetValue(LoadMorePositionProperty); set => SetValue(LoadMorePositionProperty, value); }

    /// <summary>Sets <see cref="LoadMorePosition"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiLoadMorePosition"/>.</exception>
    public SkUiCollectionView SetLoadMorePosition(SkUiLoadMorePosition value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMorePosition = value;
        return this;
    }

    /// <summary>
    /// Loads more items: runs with <see cref="LoadMoreCommandParameter"/> after <see cref="IsLoadMoreActive"/> became <c>true</c>;
    /// set <see cref="IsLoadMoreActive"/> back to <c>false</c> when the items are added. While it cannot execute there is
    /// nothing more to load: no load-more row, no automatic loading.
    /// </summary>
    public ICommand? LoadMoreCommand { get => (ICommand?)GetValue(LoadMoreCommandProperty); set => SetValue(LoadMoreCommandProperty, value); }

    /// <summary>The parameter of <see cref="LoadMoreCommand"/>.</summary>
    public object? LoadMoreCommandParameter { get => GetValue(LoadMoreCommandParameterProperty); set => SetValue(LoadMoreCommandParameterProperty, value); }

    /// <summary>
    /// Creates the load-more row (drawn views; the list's binding context): shown by <see cref="SkUiLoadMoreMode.Manual"/>
    /// while more can load (a tap on it loads; views in it keep their taps), and by every mode while loading. Default: a
    /// "Load more" button (<see cref="SkUiStrings.LoadMoreText"/>) and a spinner while loading.
    /// </summary>
    public DataTemplate? LoadMoreTemplate { get => (DataTemplate?)GetValue(LoadMoreTemplateProperty); set => SetValue(LoadMoreTemplateProperty, value); }

    /// <summary>
    /// Whether more items are loading: the list sets it before <see cref="LoadingMore"/> and <see cref="LoadMoreCommand"/>, and
    /// does not ask again until the app sets it back to <c>false</c>. The load-more row shows its loading state meanwhile.
    /// </summary>
    public bool IsLoadMoreActive { get => (bool)GetValue(IsLoadMoreActiveProperty); set => SetValue(IsLoadMoreActiveProperty, value); }

    /// <summary>Raised when the list asks for more items, before <see cref="LoadMoreCommand"/>.</summary>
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

    /// <summary>The load-more row, once created (tests).</summary>
    internal SkUiView? LoadMoreRow => LoadMore.Row;

    /// <summary>Automatic modes: asks for more when the load-more end of the rows shows (or there are none).</summary>
    private void CheckLoadMore() => LoadMore.Check();

    /// <summary>After a layout: a check left for when the items loaded have been laid out.</summary>
    private void RecheckLoadMore() => LoadMore.Recheck();

    int ISkUiLoadMoreOwner.LoadMoreItemCount => Model.ItemCount;

    bool ISkUiLoadMoreOwner.LoadMoreEndShows
    {
        get
        {
            var rows = Model.RowCount;
            return rows == 0 || (LoadMore.AtStart ? ItemsHost.FirstIndexInBand == 0 : ItemsHost.LastIndexInBand == rows - 1);
        }
    }

    bool ISkUiLoadMoreOwner.HasLoadingMoreHandlers => _loadingMore is not null;

    void ISkUiLoadMoreOwner.WriteLoadMoreActive(bool value) => WriteBack(IsLoadMoreActiveProperty, value);

    void ISkUiLoadMoreOwner.RaiseLoadingMore() => _loadingMore?.Invoke(this, EventArgs.Empty);

    void ISkUiLoadMoreOwner.RequestLoadMoreCheck() => LoadMore.Check();

    void ISkUiLoadMoreOwner.AdoptLoadMoreRow(SkUiView row) => Body.LoadMoreHost = Body.Adopt(row);

    void ISkUiLoadMoreOwner.OnLoadMoreRowChanged()
    {
        ItemsHost.AnchorsAtStart = LoadMore.AnchorsAtStart;
        if (Body.LoadMoreHost is null)
            return;
        Body.LoadMoreAtStart = LoadMore.AtStart;
        Body.InvalidateBody();
    }
}
