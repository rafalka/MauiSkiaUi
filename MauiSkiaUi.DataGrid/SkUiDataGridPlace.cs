namespace MauiSkiaUi.DataGrid;

/// <summary>An item and the row it is in, followed while the rows are sorted, filtered and changed.</summary>
internal sealed class SkUiDataGridPlace(SkUiDataGridRows rows)
{
    public object? Item { get; private set; }

    /// <summary>The row, or -1: no item.</summary>
    public int Row { get; private set; } = -1;

    public bool IsSet => Row >= 0;

    public void Set(int row) => (Row, Item) = (row, rows.ItemAt(row));

    public void Clear() => (Row, Item) = (-1, null);

    /// <summary>Rows went elsewhere.</summary>
    public void OnMoved(Func<int, int> indexOf)
    {
        if (IsSet)
            Row = indexOf(Row);
    }

    /// <summary>Another item has the row now.</summary>
    public void OnReplaced(int index, int count)
    {
        if (Row >= index && Row < index + count)
            Set(Row);
    }

    /// <summary>Rows are gone; <paramref name="count"/> says how many there still are. Without its own, the place goes to the row that took over, or to none.</summary>
    public void OnRemoved(int index, int removed, int count, bool goesOn)
    {
        if (Row < index)
            return;
        if (Row >= index + removed)
            Row -= removed;
        else if (goesOn && count > 0)
            Set(Math.Min(index, count - 1));
        else
            Clear();
    }

    /// <summary>All rows are others, or in another order.</summary>
    public void OnReset(int count)
    {
        if (!IsSet)
            return;
        if (Row < count && Equals(rows.ItemAt(Row), Item))
            Set(Row); // an equal item can be another object
        else if (Item is not null && rows.IndexOf(Item) is >= 0 and var row)
            Set(row);
        else
            Clear();
    }
}
