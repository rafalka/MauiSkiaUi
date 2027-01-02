using System.Collections;
using System.Collections.Specialized;

namespace MauiSkiaUi.DataGrid;

/// <summary>The rows of a grid: a virtual list whose views are recycled, all of one height.</summary>
internal sealed class SkUiDataGridRows(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : SkUiVirtualVerticalStackLayoutBase, ISkUiDataGridItemsHost
{
    private static readonly object RowKey = new();
    private readonly HashSet<SkUiDataGridRow> _bound = [];
    private CollectionListener? _listener;
    private IEnumerable? _source;
    private bool _isOwnList = true; // the app's list itself, not a copy
    private SkUiDataGridItems? _items;
    private SkUiDataGridItems Items => _items ??= new SkUiDataGridItems(this);

    /// <summary>The rows that show an item, or wait beside the viewport to show one.</summary>
    internal IReadOnlyCollection<SkUiDataGridRow> BoundRows => _bound;

    internal object? ItemAt(int index) => Items[index];

    internal int IndexOf(object? item) => Items.IndexOf(item);

    /// <summary>The app's items, those without a row included.</summary>
    internal IEnumerable SourceItems => Items.Source;

    internal int SourceCount => Items.SourceCount;

    /// <summary>Whether an item is one of the app's, with a row or without.</summary>
    internal bool HasItem(object item) => Items.Has(item);

    /// <summary>The first items, whose cells give columns as wide as their content their first width.</summary>
    internal IEnumerable<object?> FirstItems(int count) => Enumerable.Range(0, Math.Min(count, Items.Count)).Select(index => Items[index]);

    /// <summary>The height of the rows that were laid out last; an offset can be told from an index when it is that of the rows there are now.</summary>
    internal double LaidOutHeight { get; private set; } = double.NaN;

    /// <summary>Whether the last row shows, or there is none.</summary>
    internal bool IsEndShown => ItemCount == 0 || LastVisibleIndex == ItemCount - 1;

    /// <summary>Asks for more items, as the row after the last one does.</summary>
    internal void LoadMore() => RequestLoadMore();

    protected override ISkUiView CreateLoadMoreView() => grid.CreateLoadMoreView();

    public void SetSource(IEnumerable? source)
    {
        _source = source;
        ForgetLoadMoreUserScroll();
        (_listener ??= new CollectionListener(this)).Listen(source as INotifyCollectionChanged);
        Reset();
        ForgetItems();
        grid.OnItemsChanged(removed: null, isReset: true);
    }

    /// <summary>
    /// Items may have left the source: the views of templates that wait to show another one let go of theirs. Otherwise they keep it until
    /// then, as in every list of SkiaUi.Maui: a fling would bind them twice.
    /// </summary>
    private void ForgetItems()
    {
        foreach (var view in RecycledViews)
            ((SkUiDataGridRowView)view).ForgetItems();
        foreach (var row in _bound)
            row.View?.ForgetItems(keepsCells: true);
    }

    /// <summary>Gives the rows the cells of the columns that are near the viewport now.</summary>
    public void UpdateRows(bool rebind = false)
    {
        foreach (var row in _bound)
            row.Update(rebind);
    }

    /// <summary>Reads the items of the rows again, and what their style says.</summary>
    public void RebindRows()
    {
        foreach (var row in _bound)
            row.Rebind();
    }

    /// <summary>Shows which rows are selected now.</summary>
    public void UpdateSelection()
    {
        foreach (var row in _bound)
            row.UpdateSelection();
    }

    public void SetFilter(Func<object, bool>? filter)
    {
        Items.SetFilter(filter);
        grid.OnRowsChanged();
    }

    public void SetSorts(SkUiDataGridSortDescription[] sorts)
    {
        Items.SetSorts(sorts);
        grid.OnRowsChanged();
    }

    /// <summary>Sorts and filters the items again.</summary>
    public void RefreshItems()
    {
        Items.Refresh();
        grid.OnRowsChanged();
    }

    /// <summary>Reads everything again: which items there are, their order, and what the rows show of them.</summary>
    public void Refresh()
    {
        if (!_isOwnList)
            Items.SetSource(Copy(_source)); // it has no changes to follow
        else if (!Items.Refresh())
        {
            // A list without changes can have another item there.
            foreach (var row in _bound)
                row.Bind(Items[row.Index], row.Index);
            ResetPlaces();
        }
        ForgetItems();
        grid.OnItemsChanged(removed: null, isReset: true);
    }

    private void Reset()
    {
        _isOwnList = _source is null or IList;
        Items.SetSource(_source as IList ?? Copy(_source));
    }

    private static List<object?> Copy(IEnumerable? source) => source?.Cast<object?>().ToList() ?? [];

    private void OnSourceChanged(NotifyCollectionChangedEventArgs change)
    {
        if (_isOwnList)
            Items.Apply(change);
        else
            Reset(); // a copy: read again
        if (change.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move) || !_isOwnList)
            ForgetItems();
        grid.OnItemsChanged(change.OldItems, isReset: !_isOwnList || change.Action == NotifyCollectionChangedAction.Reset);
    }

    void ISkUiDataGridItemsHost.OnRowsReset()
    {
        ResetItems(Items.Count);
        ResetPlaces();
    }

    private void ResetPlaces()
    {
        foreach (var place in grid.Places)
            place.OnReset(Items.Count);
    }

    void ISkUiDataGridItemsHost.OnRowsInserted(int index, int count)
    {
        MoveRows(row => row >= index ? row + count : row);
        MovePlaces(row => row >= index ? row + count : row);
        InsertItems(index, count);
    }

    void ISkUiDataGridItemsHost.OnRowsRemoved(int index, int count)
    {
        MoveRows(row => row >= index + count ? row - count : row);
        RemoveItems(index, count);
        foreach (var place in grid.Places)
            place.OnRemoved(index, count, Items.Count, goesOn: ReferenceEquals(place, grid.Current));
    }

    void ISkUiDataGridItemsHost.OnRowsReplaced(int index, int count)
    {
        ReplaceItems(index, count);
        foreach (var place in grid.Places)
            place.OnReplaced(index, count);
    }

    void ISkUiDataGridItemsHost.OnRowsMoved(int index, int count, int newIndex)
    {
        MoveRows(row => SkUiDataGridItems.IndexAfterMove(row, index, count, newIndex));
        MovePlaces(row => SkUiDataGridItems.IndexAfterMove(row, index, count, newIndex));
        MoveItems(index, count, newIndex);
    }

    /// <summary>Tells the rows that stay where their items are now: every second one has another color.</summary>
    private void MoveRows(Func<int, int> indexOf)
    {
        foreach (var row in _bound)
            row.Index = indexOf(row.Index);
    }

    private void MovePlaces(Func<int, int> indexOf)
    {
        foreach (var place in grid.Places)
            place.OnMoved(indexOf);
    }

    protected override object? GetRecycleKey(int index) => RowKey;

    protected override object? GetItem(int index) => Items[index];

    protected override ISkUiView CreateItemView(int index, object? recycleKey) => new SkUiDataGridRowView(grid, new SkUiDataGridRow(grid, layout, look, scroller), scroller);

    protected override void BindItemView(int index, ISkUiView view, object? recycleKey)
    {
        var row = RowOf(view);
        _bound.Add(row);
        row.Bind(Items[index], index);
    }

    protected override void UnbindItemView(int index, ISkUiView view)
    {
        var row = RowOf(view);
        _bound.Remove(row);
        row.Unbind();
    }

    internal static SkUiDataGridRow RowOf(ISkUiView view) => (SkUiDataGridRow)((SkUiDataGridRowView)view).Row;

    /// <summary>As wide as the columns, also without a row: the header scrolls all the same.</summary>
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var size = base.MeasureContent(widthConstraint, heightConstraint);
        return new Size(Math.Max(size.Width, layout.TotalWidth), size.Height);
    }

    protected override void ArrangeContent(Size size)
    {
        LaidOutHeight = ItemCount * ItemExtent;
        base.ArrangeContent(size);
    }

    /// <summary>Follows a collection that may outlive the grid, without keeping the grid alive.</summary>
    private sealed class CollectionListener(SkUiDataGridRows rows)
    {
        private readonly WeakReference<SkUiDataGridRows> _rows = new(rows);
        private INotifyCollectionChanged? _source;

        public void Listen(INotifyCollectionChanged? source)
        {
            if (_source is not null)
                _source.CollectionChanged -= OnChanged;
            _source = source;
            if (_source is not null)
                _source.CollectionChanged += OnChanged;
        }

        private void OnChanged(object? sender, NotifyCollectionChangedEventArgs change)
        {
            if (_rows.TryGetTarget(out var rows))
                rows.OnSourceChanged(change);
            else
                Listen(null);
        }
    }
}
