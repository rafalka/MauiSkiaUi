namespace MauiSkiaUi.DataGrid;

/// <summary>What a tap on a column's header does.</summary>
public enum SkUiDataGridSortMode
{
    /// <summary>Nothing: only code sorts.</summary>
    None,

    /// <summary>Sorts by that column alone: ascending, descending, then as the items came.</summary>
    Single,

    /// <summary>As <see cref="Single"/>, and keeps the columns sorted before: they count first.</summary>
    Multiple
}

/// <summary>How a column is sorted.</summary>
public enum SkUiDataGridSortDirection
{
    /// <summary>The rows are not sorted by it.</summary>
    None,

    /// <summary>The smallest value first.</summary>
    Ascending,

    /// <summary>The largest value first.</summary>
    Descending
}

/// <summary>A column to sort the rows by.</summary>
/// <param name="Column">The column.</param>
/// <param name="IsDescending">Whether the largest value comes first.</param>
public sealed record SkUiDataGridSortDescription(SkUiDataGridColumn Column, bool IsDescending = false);

/// <summary>A tap on a header is about to sort.</summary>
public sealed class SkUiDataGridSortingEventArgs(SkUiDataGridColumn column, SkUiDataGridSortDirection direction) : EventArgs
{
    /// <summary>The column whose header was tapped.</summary>
    public SkUiDataGridColumn Column { get; } = column;

    /// <summary>How it will be sorted; <see cref="SkUiDataGridSortDirection.None"/>: no longer.</summary>
    public SkUiDataGridSortDirection Direction { get; } = direction;

    /// <summary>Set it to leave everything as it is.</summary>
    public bool Cancel { get; set; }
}
