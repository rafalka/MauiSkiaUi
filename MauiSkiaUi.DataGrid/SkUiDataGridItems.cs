using System.Collections;
using System.Collections.Specialized;
using System.Runtime.InteropServices;

namespace MauiSkiaUi.DataGrid;

/// <summary>What shows the rows of <see cref="SkUiDataGridItems"/> and is told how they change, one consistent step at a time.</summary>
internal interface ISkUiDataGridItemsHost
{
    void OnRowsReset();
    void OnRowsInserted(int index, int count);
    void OnRowsRemoved(int index, int count);
    void OnRowsReplaced(int index, int count);

    /// <summary><paramref name="newIndex"/> counts without the moved rows.</summary>
    void OnRowsMoved(int index, int count, int newIndex);
}

/// <summary>
/// The app's items in the order the rows show them: as they are, or sorted and filtered through an index, which leaves the app's list
/// alone. Equal items keep the list's order.
/// </summary>
/// <remarks>
/// The sort keys are read once, when an item comes in. An item that changes afterwards keeps its place until the next sort, and the rows
/// stay in the order of the keys they have, so that a new item finds its place among them.
/// </remarks>
internal sealed class SkUiDataGridItems(ISkUiDataGridItemsHost host)
{
    /// <summary>More items than this at once are sorted in with all the others instead of one by one.</summary>
    private const int MaximumSteps = 50;

    private struct Row
    {
        public int Index;       // in the source; -1: it is being removed
        public object? Key;
        public object?[]? More; // the keys of the second and following sorts
    }

    private IList _source = Array.Empty<object>();
    private int _sourceCount; // as the rows know it
    private List<Row>? _rows;  // null: as the source
    private SkUiDataGridSortDescription[] _sorts = [];
    private Func<object, bool>? _filter;

    public int Count => _rows?.Count ?? _sourceCount;

    public object? this[int row] => _rows is null ? _source[row] : _rows[row].Index is >= 0 and var index ? _source[index] : null;

    /// <summary>The row that shows an item, or -1.</summary>
    public int IndexOf(object? item) => _source.IndexOf(item) is >= 0 and var index ? _rows is null ? index : RowOf(index) : -1;

    /// <summary>The app's items, those without a row included.</summary>
    public IEnumerable Source => _source;

    /// <summary>How many items the app has, those without a row included.</summary>
    public int SourceCount => _source.Count;

    /// <summary>Whether an item is one of the app's, with a row or without.</summary>
    public bool Has(object item) => _source.Contains(item);

    public void SetSource(IList source)
    {
        _source = source;
        Build();
        host.OnRowsReset();
    }

    public void SetFilter(Func<object, bool>? filter)
    {
        _filter = filter;
        Refresh();
    }

    public void SetSorts(SkUiDataGridSortDescription[] sorts)
    {
        _sorts = sorts;
        Refresh();
    }

    /// <summary>Sorts and filters again; returns whether other rows show other items now.</summary>
    public bool Refresh()
    {
        var (count, before) = (_sourceCount, _rows);
        Build();
        var isSame = count == _sourceCount && (before is null || _rows is null ? before is null && _rows is null : HaveSameIndexes(before, _rows));
        if (!isSame)
            host.OnRowsReset();
        return !isSame;
    }

    private static bool HaveSameIndexes(List<Row> before, List<Row> after)
    {
        if (before.Count != after.Count)
            return false;
        for (var row = 0; row < before.Count; row++)
            if (before[row].Index != after[row].Index)
                return false;
        return true;
    }

    private void Build()
    {
        _sourceCount = _source.Count;
        _rows = null;
        if (_filter is null && _sorts.Length == 0)
            return;
        var rows = new List<Row>(_filter is null ? _sourceCount : 0);
        for (var index = 0; index < _sourceCount; index++)
            if (Passes(index))
                rows.Add(CreateRow(index));
        if (_sorts.Length > 0)
            CollectionsMarshal.AsSpan(rows).Sort(Compare); // no two are equal, so it need not be stable
        _rows = rows;
    }

    private bool Passes(int index) => _filter is null || _source[index] is not { } item || _filter(item);

    private Row CreateRow(int index)
    {
        var row = new Row { Index = index };
        if (_sorts.Length == 0 || _source[index] is not { } item)
            return row;
        row.Key = _sorts[0].Column.GetSortKey(item);
        if (_sorts.Length == 1)
            return row;
        row.More = new object?[_sorts.Length - 1];
        for (var sort = 1; sort < _sorts.Length; sort++)
            row.More[sort - 1] = _sorts[sort].Column.GetSortKey(item);
        return row;
    }

    private int Compare(Row first, Row second)
    {
        for (var sort = 0; sort < _sorts.Length; sort++)
        {
            var result = sort == 0
                ? _sorts[0].Column.CompareKeys(first.Key, second.Key)
                : _sorts[sort].Column.CompareKeys(first.More?[sort - 1], second.More?[sort - 1]);
            if (result != 0)
                return result < 0 == _sorts[sort].IsDescending ? 1 : -1;
        }
        return first.Index.CompareTo(second.Index);
    }

    /// <summary>Follows a change of the source, which has it already.</summary>
    public void Apply(NotifyCollectionChangedEventArgs change)
    {
        // Only a change that explains the count is applied as one; anything else reads all again.
        var (added, removed) = (change.NewItems?.Count ?? 0, change.OldItems?.Count ?? 0);
        var (to, from) = (change.NewStartingIndex, change.OldStartingIndex);
        var isSmall = _rows is null || Math.Max(added, removed) <= MaximumSteps;
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when isSmall && to >= 0 && _sourceCount + added == _source.Count:
                Add(to, added);
                break;
            case NotifyCollectionChangedAction.Remove when isSmall && from >= 0 && _sourceCount - removed == _source.Count:
                Remove(from, removed);
                break;
            case NotifyCollectionChangedAction.Replace when isSmall && to >= 0 && added == removed && _sourceCount == _source.Count:
                Replace(to, added);
                break;
            case NotifyCollectionChangedAction.Move when from >= 0 && to >= 0 && _sourceCount == _source.Count && (_rows is null || added == 1):
                Move(from, added, to);
                break;
            default:
                Build();
                host.OnRowsReset();
                break;
        }
    }

    private void Add(int start, int count)
    {
        _sourceCount += count;
        if (_rows is null)
        {
            host.OnRowsInserted(start, count);
            return;
        }
        foreach (ref var row in CollectionsMarshal.AsSpan(_rows))
            if (row.Index >= start)
                row.Index += count;
        for (var index = start; index < start + count; index++)
            if (Passes(index))
                Insert(CreateRow(index));
    }

    private void Remove(int start, int count)
    {
        _sourceCount -= count;
        if (_rows is null)
        {
            host.OnRowsRemoved(start, count);
            return;
        }
        foreach (ref var row in CollectionsMarshal.AsSpan(_rows))
            if (row.Index >= start)
                row.Index = row.Index < start + count ? -1 : row.Index - count;
        for (var row = _rows.Count - 1; row >= 0; row--)
        {
            if (_rows[row].Index >= 0)
                continue;
            var end = row + 1;
            while (row > 0 && _rows[row - 1].Index < 0)
                row--;
            _rows.RemoveRange(row, end - row);
            host.OnRowsRemoved(row, end - row);
        }
    }

    private void Replace(int start, int count)
    {
        if (_rows is null)
        {
            host.OnRowsReplaced(start, count);
            return;
        }
        for (var index = start; index < start + count; index++)
        {
            var before = RowOf(index);
            var passes = Passes(index);
            if (before < 0)
            {
                if (passes)
                    Insert(CreateRow(index));
                continue;
            }
            _rows.RemoveAt(before);
            var row = passes ? CreateRow(index) : default;
            if (passes && PlaceOf(row) == before)
            {
                _rows.Insert(before, row);
                host.OnRowsReplaced(before, 1);
                continue;
            }
            host.OnRowsRemoved(before, 1);
            if (passes)
                Insert(row);
        }
    }

    private void Move(int from, int count, int to)
    {
        if (_rows is null)
        {
            host.OnRowsMoved(from, count, to);
            return;
        }
        foreach (ref var each in CollectionsMarshal.AsSpan(_rows))
            each.Index = IndexAfterMove(each.Index, from, count, to);
        // It moves among the rows it is equal to, or anywhere when they are only filtered.
        var before = RowOf(to);
        if (before < 0)
            return;
        var row = _rows[before];
        _rows.RemoveAt(before);
        var after = PlaceOf(row);
        _rows.Insert(after, row);
        if (after != before)
            host.OnRowsMoved(before, 1, after);
    }

    /// <summary>Where an item is after <paramref name="count"/> items went from one index to another.</summary>
    internal static int IndexAfterMove(int index, int from, int count, int to)
    {
        if (index >= from && index < from + count)
            return index - from + to;
        var without = index >= from + count ? index - count : index; // while the moved ones are out
        return without >= to ? without + count : without;
    }

    private void Insert(Row row)
    {
        var place = PlaceOf(row);
        _rows!.Insert(place, row);
        host.OnRowsInserted(place, 1);
    }

    /// <summary>Where a row belongs that is not among the others.</summary>
    private int PlaceOf(Row row)
    {
        var (low, high) = (0, _rows!.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Compare(_rows[middle], row) < 0)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private int RowOf(int index) => _rows!.FindIndex(row => row.Index == index);
}

/// <summary>
/// The order of sort keys without a comparer of the column's: nothing comes first, then numbers by value, whatever their types; others
/// compare with their own type, texts in the current culture. Keys that cannot be compared go by their text.
/// </summary>
internal static class SkUiDataGridKeys
{
    public static int Compare(object? first, object? second)
    {
        if (first is null || second is null)
            return (first is null ? 0 : 1) - (second is null ? 0 : 1);
        if (first.GetType() == second.GetType())
            return first is IComparable comparable ? comparable.CompareTo(second) : CompareTexts(first, second);
        return (IsNumber(first), IsNumber(second)) switch
        {
            (true, true) => Convert.ToDouble(first).CompareTo(Convert.ToDouble(second)),
            (true, false) => -1,
            (false, true) => 1,
            // Of two types: one after the other, as there is no order that holds among them all.
            _ => string.CompareOrdinal(first.GetType().FullName, second.GetType().FullName)
        };
    }

    private static int CompareTexts(object first, object second) => string.Compare(first.ToString(), second.ToString(), StringComparison.CurrentCulture);

    private static bool IsNumber(object key) => Convert.GetTypeCode(key) is >= TypeCode.SByte and <= TypeCode.Decimal;
}
