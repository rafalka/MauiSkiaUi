namespace MauiSkiaUi.DataGrid;

/// <summary>A cell of a <see cref="SkUiDataGrid"/>: an item's row and a column.</summary>
/// <param name="RowIndex">The index of the row, from 0, in the order the grid shows.</param>
/// <param name="Item">The item the row shows.</param>
/// <param name="Column">The column.</param>
public readonly record struct SkUiDataGridCell(int RowIndex, object? Item, SkUiDataGridColumn Column);

/// <summary>What happened to a cell, and where.</summary>
public sealed class SkUiDataGridCellEventArgs(SkUiDataGridCell cell, Point position) : EventArgs
{
    /// <summary>The cell.</summary>
    public SkUiDataGridCell Cell { get; } = cell;

    /// <summary>The place in the grid's coordinates, as <see cref="SkUiDataGrid.GetCellAt"/> takes it: for a menu, say.</summary>
    public Point Position { get; } = position;
}

/// <summary>What happened to the header of a column, and where.</summary>
public sealed class SkUiDataGridHeaderEventArgs(SkUiDataGridColumn column, Point position) : EventArgs
{
    /// <summary>The column.</summary>
    public SkUiDataGridColumn Column { get; } = column;

    /// <summary>The place in the grid's coordinates: for a menu, say.</summary>
    public Point Position { get; } = position;
}
