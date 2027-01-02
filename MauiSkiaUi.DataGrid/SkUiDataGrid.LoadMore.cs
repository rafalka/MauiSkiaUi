using System.Windows.Input;

namespace MauiSkiaUi.DataGrid;

/// <content>Loading more items at the end of the rows. The rows decide when, as every virtual list of SkiaUi.Maui does.</content>
public partial class SkUiDataGrid
{
    private (int Rows, int Items)? _atLoad; // how many there were when the grid last asked for more
    private bool _checksEnd; // after the next layout
    private EventHandler? _loadingMore;

    /// <summary>Bindable property for <see cref="LoadMoreMode"/>.</summary>
    public static readonly BindableProperty LoadMoreModeProperty = BindableProperty.Create(nameof(LoadMoreMode), typeof(SkUiLoadMoreMode), BindableDeclaringType, SkUiLoadMoreMode.None,
        validateValue: static (_, value) => value is SkUiLoadMoreMode mode && Enum.IsDefined(mode),
        propertyChanged: static (view, _, value) =>
        {
            ((SkUiDataGrid)view).Body.Rows.LoadMoreMode = (SkUiLoadMoreMode)value;
            ((SkUiDataGrid)view).Body.Content.LoadMore?.Update();
            ((SkUiDataGrid)view)._checksEnd = false; // the mode before asked for it
            ((SkUiDataGrid)view).CheckEnd();
        });

    /// <summary>Bindable property for <see cref="LoadMoreCommand"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandProperty = BindableProperty.Create(nameof(LoadMoreCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).Body.Rows.LoadMoreCommand = (ICommand?)value);

    /// <summary>Bindable property for <see cref="LoadMoreCommandParameter"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandParameterProperty = BindableProperty.Create(nameof(LoadMoreCommandParameter), typeof(object), BindableDeclaringType, null,
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).Body.Rows.LoadMoreCommandParameter = value);

    /// <summary>Bindable property for <see cref="LoadMoreTemplate"/>.</summary>
    public static readonly BindableProperty LoadMoreTemplateProperty = BindableProperty.Create(nameof(LoadMoreTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).Body.Content.LoadMore?.Update());

    /// <summary>Bindable property for <see cref="IsLoadMoreActive"/> (two-way by default: the grid sets it when it loads more).</summary>
    public static readonly BindableProperty IsLoadMoreActiveProperty = BindableProperty.Create(nameof(IsLoadMoreActive), typeof(bool), BindableDeclaringType, false, BindingMode.TwoWay,
        propertyChanged: static (view, _, value) => ((SkUiDataGrid)view).OnIsLoadMoreActiveChanged((bool)value));

    /// <summary>
    /// When the grid asks for more items (<see cref="LoadingMore"/>, <see cref="LoadMoreCommand"/>): <see cref="SkUiLoadMoreMode.None"/>
    /// (the default); <see cref="SkUiLoadMoreMode.Manual"/>, with a button after the last row; <see cref="SkUiLoadMoreMode.Auto"/>, when the
    /// last row shows, also while there is none or they do not fill the grid; <see cref="SkUiLoadMoreMode.AutoOnUserScroll"/>, as Auto once
    /// the user has scrolled.
    /// </summary>
    public SkUiLoadMoreMode LoadMoreMode { get => (SkUiLoadMoreMode)GetValue(LoadMoreModeProperty); set => SetValue(LoadMoreModeProperty, value); }

    /// <summary>
    /// Loads more items, with <see cref="LoadMoreCommandParameter"/>: add them to the list of <see cref="ItemsSource"/>, then set
    /// <see cref="IsLoadMoreActive"/> to <c>false</c>. While it cannot execute there is nothing more to load, and no button.
    /// </summary>
    public ICommand? LoadMoreCommand { get => (ICommand?)GetValue(LoadMoreCommandProperty); set => SetValue(LoadMoreCommandProperty, value); }

    /// <summary>The parameter of <see cref="LoadMoreCommand"/>.</summary>
    public object? LoadMoreCommandParameter { get => GetValue(LoadMoreCommandParameterProperty); set => SetValue(LoadMoreCommandParameterProperty, value); }

    /// <summary>
    /// Creates a drawn view to show after the last row instead of the "Load more" button (<see cref="SkUiStrings.LoadMoreText"/>) and the
    /// spinner: with <see cref="SkUiLoadMoreMode.Manual"/> while more can load, where a tap on it loads, and with every mode while loading.
    /// It is as wide as the grid and stays in place while the columns scroll. Its binding context is the grid's.
    /// </summary>
    public DataTemplate? LoadMoreTemplate { get => (DataTemplate?)GetValue(LoadMoreTemplateProperty); set => SetValue(LoadMoreTemplateProperty, value); }

    /// <summary>
    /// Whether more items are loading. The grid sets it before <see cref="LoadingMore"/> and <see cref="LoadMoreCommand"/>, and does not ask
    /// again until the app has set it back to <c>false</c>.
    /// </summary>
    public bool IsLoadMoreActive { get => (bool)GetValue(IsLoadMoreActiveProperty); set => SetValue(IsLoadMoreActiveProperty, value); }

    /// <summary>The grid asks for more items, before <see cref="LoadMoreCommand"/>.</summary>
    public event EventHandler? LoadingMore
    {
        // The rows load without a command when someone listens to them.
        add
        {
            var isFirst = _loadingMore is null;
            _loadingMore += value;
            if (isFirst && _loadingMore is not null)
            {
                Body.Rows.LoadingMore += OnLoadingMore;
                CheckEnd();
            }
        }
        remove
        {
            var hadSome = _loadingMore is not null;
            _loadingMore -= value;
            if (hadSome && _loadingMore is null)
                Body.Rows.LoadingMore -= OnLoadingMore;
        }
    }

    /// <summary>Sets <see cref="LoadMoreMode"/>.</summary>
    public SkUiDataGrid SetLoadMoreMode(SkUiLoadMoreMode value) { SkUiDataGridBindable.ThrowIfNotDefined(value, nameof(value)); LoadMoreMode = value; return this; }

    /// <summary>Sets <see cref="LoadMoreCommand"/>.</summary>
    public SkUiDataGrid SetLoadMoreCommand(ICommand? value) { LoadMoreCommand = value; return this; }

    /// <summary>Sets <see cref="LoadMoreCommandParameter"/>.</summary>
    public SkUiDataGrid SetLoadMoreCommandParameter(object? value) { LoadMoreCommandParameter = value; return this; }

    /// <summary>Sets <see cref="LoadMoreTemplate"/>.</summary>
    public SkUiDataGrid SetLoadMoreTemplate(DataTemplate? value) { LoadMoreTemplate = value; return this; }

    private void OnLoadingMore(object? sender, EventArgs args) => _loadingMore?.Invoke(this, args);

    /// <summary>The button or the app's view was tapped.</summary>
    internal void LoadMore() => Body.Rows.LoadMore();

    /// <summary>What the rows show after the last one, the first time they need it.</summary>
    internal SkUiDataGridLoadMoreView CreateLoadMoreView() => Body.Content.LoadMore = new SkUiDataGridLoadMoreView(this, Body.Layout, Body.Scroller);

    private void OnIsLoadMoreActiveChanged(bool value)
    {
        if (Body.Rows.IsLoadMoreActive != value)
            Body.Rows.IsLoadMoreActive = value;
        Body.Content.LoadMore?.Update();
        UpdateEmptyView();
        if (value)
        {
            _atLoad = (RowCount, Body.Rows.SourceCount);
            return;
        }
        // The rows load on by themselves when a page brought rows and the last one still shows. One whose items the filter all keeps out
        // brought none; only the grid knows that it was not the last page.
        if (LoadMoreMode is SkUiLoadMoreMode.Auto or SkUiLoadMoreMode.AutoOnUserScroll && _atLoad is var (rows, items) && rows == RowCount && items != Body.Rows.SourceCount)
            CheckEndAfterLayout();
    }

    /// <summary>There are other items or settings: the rows notice only an end that comes into view, not one that shows already, or no rows at all.</summary>
    private void CheckEnd()
    {
        if (LoadMoreMode == SkUiLoadMoreMode.Auto)
            CheckEndAfterLayout();
    }

    private void CheckEndAfterLayout()
    {
        _checksEnd = true;
        ((IView)Body.Root).InvalidateMeasure();
    }

    /// <summary>After a layout.</summary>
    private void LoadAtEnd()
    {
        if (!_checksEnd)
            return;
        _checksEnd = false;
        if (Body.Rows.IsEndShown)
            LoadMore();
    }

    private sealed partial class Parts
    {
        /// <summary>Hands on what the rows say about loading.</summary>
        private void FollowLoadMore()
        {
            Rows.PropertyChanged += (_, args) =>
            {
                // A value of the control's own: a binding of the grid's property stays.
                if (args.PropertyName == nameof(IsLoadMoreActive) && Rows.IsLoadMoreActive != _grid.IsLoadMoreActive)
                    _grid.SetValueFromRenderer(IsLoadMoreActiveProperty, Rows.IsLoadMoreActive);
            };
        }
    }
}
