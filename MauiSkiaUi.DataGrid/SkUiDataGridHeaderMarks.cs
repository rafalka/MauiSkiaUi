using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// What the header draws over its scrolling or frozen cells, which move it: an arrow beside the text of a sorted column, and a grip at
/// the edges that can be dragged.
/// </summary>
internal sealed class SkUiDataGridHeaderMarks(SkUiDataGridHeader header, SkUiDataGridCells cells) : SkUiCorePanel
{
    private const double GripWidth = 3, GripShare = 0.4;
    private const float GripOpacity = 0.3f;
    private SkUiDataGridLayout Columns => header.ColumnLayout;

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Size.Zero;

    protected override void ArrangeContent(Size size) { }

    protected override void OnPaintContent(SKCanvas canvas)
    {
        base.OnPaintContent(canvas);
        using var paint = new SKPaint { IsAntialias = true };
        for (var column = cells.First; column < cells.First + cells.Count; column++)
        {
            var source = Columns.Columns[column];
            if (source.SortDirection != SkUiDataGridSortDirection.None && source.HeaderTemplate is null)
                DrawArrow(canvas, paint, cells.CellOf(column)!, source);
            if (header.CanResize(source))
                DrawGrip(canvas, paint, column, source);
        }
    }

    /// <summary>Places are mirrored in right to left, what a node draws is not.</summary>
    private double LeftOf(double start, double width) => Columns.IsRightToLeft ? Frame.Width - start - width : start;

    private void DrawArrow(SKCanvas canvas, SKPaint paint, SkUiCoreLabel cell, SkUiDataGridColumn column)
    {
        var style = header.GridLook.Style;
        var width = header.ArrowWidth;
        var height = width / 2;
        var text = Math.Min(cell.DesiredSize.Width, cell.Frame.Width); // with the padding, which has the arrow's room
        var room = column.HorizontalTextAlignment switch { TextAlignment.Start => 0, TextAlignment.End => cell.Frame.Width - text, _ => (cell.Frame.Width - text) / 2 };
        var start = room + (SkUiDataGridHeader.HasArrowFirst(column) ? style.CellPadding.Left : text - style.CellPadding.Right - width);
        if (start < 0)
            return; // a column too narrow for it
        var left = LeftOf(cell.Frame.X + start, width);
        var top = cell.Frame.Y + (cell.Frame.Height - height) / 2;
        var (tip, foot) = column.SortDirection == SkUiDataGridSortDirection.Ascending ? (top, top + height) : (top + height, top);
        using var arrow = new SKPathBuilder();
        arrow.MoveTo((float)left, (float)foot);
        arrow.LineTo((float)(left + width), (float)foot);
        arrow.LineTo((float)(left + width / 2), (float)tip);
        arrow.Close();
        using var path = arrow.Detach();
        paint.Color = ToSkColor(header.GridLook.HeaderTextColor);
        canvas.DrawPath(path, paint);
    }

    private void DrawGrip(SKCanvas canvas, SKPaint paint, int column, SkUiDataGridColumn source)
    {
        var isActive = ReferenceEquals(header.ResizingColumn, source);
        var cell = cells.CellOf(column)!.Frame;
        var height = isActive ? cell.Height : cell.Height * GripShare;
        // Before the edge, so that the clip at the frozen columns or the grid's end does not take half of it.
        var left = LeftOf(cell.X + cell.Width - GripWidth, GripWidth);
        paint.Color = ToSkColor(isActive ? header.GridLook.HeaderTextColor : header.GridLook.HeaderTextColor.MultiplyAlpha(GripOpacity));
        canvas.DrawRoundRect((float)left, (float)(cell.Y + (cell.Height - height) / 2), (float)GripWidth, (float)height, (float)GripWidth / 2, (float)GripWidth / 2, paint);
    }
}
