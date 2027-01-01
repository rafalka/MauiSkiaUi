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

    /// <summary>The first items, whose cells give columns as wide as their content their first width.</summary>
    internal IEnumerable<object?> FirstItems(int count) => Enumerable.Range(0, Math.Min(count, Items.Count)).Select(index => Items[index]);

    public void SetSource(IEnumerable? source)
    {
        _source = source;
        (_listener ??= new CollectionListener(this)).Listen(source as INotifyCollectionChanged);
        Reset();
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

    public void SetFilter(Func<object, bool>? filter) => Items.SetFilter(filter);

    public void SetSorts(SkUiDataGridSortDescription[] sorts) => Items.SetSorts(sorts);

    /// <summary>Sorts and filters the items again.</summary>
    public void RefreshItems() => Items.Refresh();

    /// <summary>Reads everything again: which items there are, their order, and what the rows show of them.</summary>
    public void Refresh()
    {
        if (!_isOwnList)
            Items.SetSource(Copy(_source)); // it has no changes to follow
        else if (!Items.Refresh())
            foreach (var row in _bound)
                row.Bind(Items[row.Index], row.Index); // a list without changes can have another item there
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
    }

    void ISkUiDataGridItemsHost.OnRowsReset() => ResetItems(Items.Count);

    void ISkUiDataGridItemsHost.OnRowsInserted(int index, int count)
    {
        MoveRows(row => row >= index ? row + count : row);
        InsertItems(index, count);
    }

    void ISkUiDataGridItemsHost.OnRowsRemoved(int index, int count)
    {
        MoveRows(row => row >= index + count ? row - count : row);
        RemoveItems(index, count);
    }

    void ISkUiDataGridItemsHost.OnRowsReplaced(int index, int count) => ReplaceItems(index, count);

    void ISkUiDataGridItemsHost.OnRowsMoved(int index, int count, int newIndex)
    {
        MoveRows(row => SkUiDataGridItems.IndexAfterMove(row, index, count, newIndex));
        MoveItems(index, count, newIndex);
    }

    /// <summary>Tells the rows that stay where their items are now: every second one has another color.</summary>
    private void MoveRows(Func<int, int> indexOf)
    {
        foreach (var row in _bound)
            row.Index = indexOf(row.Index);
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
