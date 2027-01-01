using System.Collections;
using System.Collections.Specialized;

namespace MauiSkiaUi.DataGrid;

/// <summary>The rows of a grid: a virtual list whose views are recycled, all of one height.</summary>
internal sealed class SkUiDataGridRows(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : SkUiVirtualVerticalStackLayoutBase
{
    private static readonly object RowKey = new();
    private readonly HashSet<SkUiDataGridRow> _bound = [];
    private CollectionListener? _listener;
    private IEnumerable? _source;
    private IList _items = Array.Empty<object>();

    /// <summary>The rows that show an item, or wait beside the viewport to show one.</summary>
    internal IReadOnlyCollection<SkUiDataGridRow> BoundRows => _bound;

    internal object? ItemAt(int index) => _items[index];

    internal int IndexOf(object? item) => _items.IndexOf(item);

    /// <summary>The first items, whose cells give columns as wide as their content their first width.</summary>
    internal IEnumerable<object?> FirstItems(int count) => _items.Cast<object?>().Take(count);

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

    private void Reset()
    {
        _items = _source switch
        {
            null => Array.Empty<object>(),
            IList list => list,
            var source => source.Cast<object?>().ToList()
        };
        ResetItems(_items.Count);
    }

    private void OnSourceChanged(NotifyCollectionChangedEventArgs change)
    {
        if (!ReferenceEquals(_items, _source))
        {
            Reset(); // a copy: read again
            return;
        }
        // Only a change that explains the count is applied as one; anything else reads all again.
        var added = change.NewItems?.Count ?? 0;
        var removed = change.OldItems?.Count ?? 0;
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when change.NewStartingIndex >= 0 && ItemCount + added == _items.Count:
                MoveRows(index => index >= change.NewStartingIndex ? index + added : index);
                InsertItems(change.NewStartingIndex, added);
                break;
            case NotifyCollectionChangedAction.Remove when change.OldStartingIndex >= 0 && ItemCount - removed == _items.Count:
                MoveRows(index => index >= change.OldStartingIndex + removed ? index - removed : index);
                RemoveItems(change.OldStartingIndex, removed);
                break;
            case NotifyCollectionChangedAction.Replace when change.NewStartingIndex >= 0 && added == removed && ItemCount == _items.Count:
                ReplaceItems(change.NewStartingIndex, added);
                break;
            case NotifyCollectionChangedAction.Move when change.OldStartingIndex >= 0 && change.NewStartingIndex >= 0 && ItemCount == _items.Count:
                MoveRows(index => IndexAfterMove(index, change.OldStartingIndex, added, change.NewStartingIndex));
                MoveItems(change.OldStartingIndex, added, change.NewStartingIndex);
                break;
            default:
                Reset();
                break;
        }
    }

    /// <summary>Tells the rows that stay where their items are now: every second one has another color.</summary>
    private void MoveRows(Func<int, int> indexOf)
    {
        foreach (var row in _bound)
            row.Index = indexOf(row.Index);
    }

    /// <summary>Where an item is after <paramref name="count"/> items went from one index to another.</summary>
    internal static int IndexAfterMove(int index, int from, int count, int to)
    {
        if (index >= from && index < from + count)
            return index - from + to;
        var without = index >= from + count ? index - count : index; // while the moved ones are out
        return without >= to ? without + count : without;
    }

    protected override object? GetRecycleKey(int index) => RowKey;

    protected override object? GetItem(int index) => _items[index];

    protected override ISkUiView CreateItemView(int index, object? recycleKey) => new SkUiDataGridRowView(grid, new SkUiDataGridRow(grid, layout, look, scroller), scroller);

    protected override void BindItemView(int index, ISkUiView view, object? recycleKey)
    {
        var row = RowOf(view);
        _bound.Add(row);
        row.Bind(_items[index], index);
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
