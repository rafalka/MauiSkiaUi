using MauiSkiaUi.Rendering;
using System.Windows.Input;

namespace MauiSkiaUi;

public abstract partial class SkUiVirtualVerticalStackLayoutBase : ISkUiLoadMoreOwner
{
    // The load-more row in the current layout: its length along the axis, and whether it goes before the items. Laid out as
    // padding: PadStart and PadMain count it, so the items' window, offsets and extent take it into account. A measure
    // takes the new ones (_measuredLoadMore*) once its pass has chosen its anchor, so what shows can stay in place.
    private double _loadMoreLength;
    private bool _loadMoreAtStart;
    private double _measuredLoadMoreLength;
    private bool _measuredLoadMoreAtStart;
    private Action? _checkLoadMore;

    /// <summary>The load-more engine, created when a load-more property is first set (callbacks can run before the constructor).</summary>
    private SkUiLoadMore? _loadMore;

    private SkUiLoadMore LoadMore => _loadMore ??= new SkUiLoadMore(this, GetType().Name);

    /// <summary>Bindable property for <see cref="LoadMoreMode"/>.</summary>
    public static readonly BindableProperty LoadMoreModeProperty = BindableProperty.Create(nameof(LoadMoreMode), typeof(SkUiLoadMoreMode), typeof(SkUiVirtualVerticalStackLayoutBase), SkUiLoadMoreMode.None,
        validateValue: SkUiValidate.Defined<SkUiLoadMoreMode>,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetMode((SkUiLoadMoreMode)value));

    /// <summary>Bindable property for <see cref="LoadMorePosition"/>.</summary>
    public static readonly BindableProperty LoadMorePositionProperty = BindableProperty.Create(nameof(LoadMorePosition), typeof(SkUiLoadMorePosition), typeof(SkUiVirtualVerticalStackLayoutBase), SkUiLoadMorePosition.End,
        validateValue: SkUiValidate.Defined<SkUiLoadMorePosition>,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetPosition((SkUiLoadMorePosition)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommand"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandProperty = BindableProperty.Create(nameof(LoadMoreCommand), typeof(ICommand), typeof(SkUiVirtualVerticalStackLayoutBase), null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetCommand((ICommand?)value));

    /// <summary>Bindable property for <see cref="LoadMoreCommandParameter"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandParameterProperty = BindableProperty.Create(nameof(LoadMoreCommandParameter), typeof(object), typeof(SkUiVirtualVerticalStackLayoutBase), null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetParameter(value));

    /// <summary>Bindable property for <see cref="LoadMoreTemplate"/>.</summary>
    public static readonly BindableProperty LoadMoreTemplateProperty = BindableProperty.Create(nameof(LoadMoreTemplate), typeof(DataTemplate), typeof(SkUiVirtualVerticalStackLayoutBase), null,
        propertyChanged: (view, _, value) => ((SkUiVirtualVerticalStackLayoutBase)view).LoadMore.SetTemplate((DataTemplate?)value));

    /// <summary>Bindable property for <see cref="IsLoadMoreActive"/> (two-way by default: the layout sets it when it loads more).</summary>
    public static readonly BindableProperty IsLoadMoreActiveProperty = BindableProperty.Create(nameof(IsLoadMoreActive), typeof(bool), typeof(SkUiVirtualVerticalStackLayoutBase), false,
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
    public event EventHandler? LoadingMore;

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
    /// Measures the load-more row at <paramref name="cross"/>: its length along the axis (0 while hidden) and place wait for
    /// <see cref="ApplyLoadMoreRow"/>; returns its size across the axis.
    /// </summary>
    private double MeasureLoadMoreRow(double cross)
    {
        _measuredLoadMoreLength = 0;
        _measuredLoadMoreAtStart = _loadMore?.AtStart == true;
        if (_loadMore?.Row is not { IsVisible: true } row)
            return 0;
        var size = _horizontal ? row.Measure(double.PositiveInfinity, cross) : row.Measure(cross, double.PositiveInfinity);
        _measuredLoadMoreLength = _horizontal ? size.Width : size.Height;
        return _horizontal ? size.Height : size.Width;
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
                InvalidateRender(SkUiRenderDirty.Children);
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
        if (_horizontal && IsRightToLeft)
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

    /// <summary>Places the load-more row before the items or after the last one, inside the padding.</summary>
    private void ArrangeLoadMoreRow()
    {
        if (_loadMore?.Row is not { IsVisible: true } row)
            return;
        var position = _loadMoreAtStart ? PadStart - _loadMoreLength : PadStart + _sizes.TotalLength;
        row.Arrange(_horizontal
            ? new Rect(position, _padding.Top, _loadMoreLength, _arrangedWidth)
            : new Rect(_padding.Left, position, _arrangedWidth, _loadMoreLength));
    }

    /// <summary>What shows changed: the automatic modes check the end after the pass (the command may change the items).</summary>
    private void QueueLoadMoreCheck()
    {
        if (_loadMore is { Mode: SkUiLoadMoreMode.Auto or SkUiLoadMoreMode.AutoOnUserScroll })
            Raise(_checkLoadMore ??= CheckLoadMore);
    }

    /// <summary>Asks for more items when an automatic mode is on and the end shows; not inside a layout pass.</summary>
    private void CheckLoadMore()
    {
        if (!_updating && !_measuring)
            _loadMore?.Check();
    }

    void ISkUiLoadMoreOwner.RequestLoadMoreCheck()
    {
        // Inside a pass (a CanExecuteChanged raised while items bind): after it, as the other checks.
        if (_updating || _measuring)
            Raise(_checkLoadMore ??= CheckLoadMore);
        else
            _loadMore?.Check();
    }

    /// <summary>A scroller moved: a drag counts as the user's scroll (<see cref="SkUiLoadMoreMode.AutoOnUserScroll"/>).</summary>
    private void TrackLoadMoreUserScroll()
    {
        if (_loadMore is not { UserScrolled: false } loadMore || _scrollers is null)
            return;
        foreach (var scroller in _scrollers)
            if (ScrollsAlong(scroller) && ((ISkUiScrollHost)scroller).Scroller.Dragging)
            {
                loadMore.UserScrolled = true;
                return;
            }
    }

    int ISkUiLoadMoreOwner.LoadMoreItemCount => _sizes.Count;

    bool ISkUiLoadMoreOwner.LoadMoreEndShows =>
        _sizes.Count == 0 || (_loadMore?.AtStart == true ? FirstIndexInBand == 0 : LastIndexInBand == _sizes.Count - 1);

    bool ISkUiLoadMoreOwner.HasLoadingMoreHandlers => LoadingMore is not null;

    void ISkUiLoadMoreOwner.WriteLoadMoreActive(bool value) => WriteBack(IsLoadMoreActiveProperty, value);

    void ISkUiLoadMoreOwner.RaiseLoadingMore() => LoadingMore?.Invoke(this, EventArgs.Empty);

    void ISkUiLoadMoreOwner.AdoptLoadMoreRow(SkUiView row) => AttachChild(row);

    void ISkUiLoadMoreOwner.OnLoadMoreRowChanged()
    {
        AnchorsAtStart = LoadMore.AnchorsAtStart;
        // The row's length (shown, hidden, another state) and place count in the extent: measured again.
        if (LoadMore.Row is not null || _loadMoreLength > 0 || _measuredLoadMoreLength > 0)
            InvalidateMeasureOverride();
    }
}
