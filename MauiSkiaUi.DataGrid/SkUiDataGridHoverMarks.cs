using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>The highlights of the row, the column and the cell under the mouse, one over the other.</summary>
internal sealed class SkUiDataGridHoverMarks : SkUiDataGridOverlay
{
    private readonly SkUiDataGrid _grid;
    private readonly Fill _row;
    private readonly Fill _column;
    private readonly Fill _cell;

    public SkUiDataGridHoverMarks(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : base(layout, look, scroller)
    {
        _grid = grid;
        _row = AddWideFill();
        _column = AddFill(followsRows: false);
        _cell = AddFill();
    }

    /// <summary>Whether something is highlighted.</summary>
    public bool IsShown => Shown is not (null, null, null);

    /// <summary>What is highlighted, each in the coordinates of its group.</summary>
    internal ((Rect Place, bool IsFrozen)? Row, (Rect Place, bool IsFrozen)? Column, (Rect Place, bool IsFrozen)? Cell) Shown =>
        (_row.Mark.Shown, _column.Mark.Shown, _cell.Mark.Shown);

    /// <summary>Highlights what <paramref name="highlight"/> asks for around a cell, or nothing when <paramref name="row"/> or <paramref name="column"/> is negative.</summary>
    public void Show(SkUiDataGridHighlight highlight, int row, int column)
    {
        UpdateLinks();
        if (row < 0 || column < 0)
            highlight = SkUiDataGridHighlight.None;
        _row.SetColor(GridLook.HoveredRowColor);
        _column.SetColor(GridLook.HoveredColumnColor);
        _cell.SetColor(GridLook.HoveredCellColor);
        var top = row * _grid.RowHeight;
        var height = Math.Max(0, _grid.RowHeight - GridLook.HorizontalLine);
        var viewport = Scroller.ViewportSize;
        if (highlight.HasFlag(SkUiDataGridHighlight.Row))
            _row.Mark.Show(new Rect(0, 0, viewport.Width, height), isFrozen: true, top); // beyond the last column too, as the row's colors
        else
            _row.Mark.Hide();
        if (highlight.HasFlag(SkUiDataGridHighlight.Column))
        {
            var (left, width, isFrozen) = PlaceOf(column);
            _column.Mark.Show(new Rect(left, 0, width, Math.Clamp(_grid.RowCount * _grid.RowHeight - Scroller.ScrollY, 0, viewport.Height)), isFrozen); // not beside a load-more row
        }
        else
            _column.Mark.Hide();
        if (highlight.HasFlag(SkUiDataGridHighlight.Cell))
        {
            var (left, width, isFrozen) = PlaceOf(column);
            _cell.Mark.Show(new Rect(left, 0, width, height), isFrozen, top);
        }
        else
            _cell.Mark.Hide();
    }

    private Fill AddFill(bool followsRows = true)
    {
        var (scrolling, frozen) = (new FillNode(), new FillNode());
        return new Fill(AddMark(scrolling, frozen, followsRows), scrolling, frozen);
    }

    private Fill AddWideFill()
    {
        var node = new FillNode();
        return new Fill(AddWideMark(node), node);
    }

    /// <summary>A mark of one color.</summary>
    private sealed class Fill(Mark mark, params FillNode[] nodes)
    {
        public Mark Mark => mark;

        public void SetColor(Color color)
        {
            foreach (var node in nodes)
                node.SetColor(color);
        }
    }

    private sealed class FillNode : SkUiCoreNode
    {
        private Color _color = Colors.Transparent;

        public void SetColor(Color color)
        {
            if (Equals(_color, color))
                return;
            _color = color;
            InvalidatePaint();
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(widthConstraint, heightConstraint);

        protected override void OnPaintContent(SKCanvas canvas)
        {
            base.OnPaintContent(canvas);
            using var paint = SkUiDataGridRowBase.CreatePaint();
            paint.Color = ToSkColor(_color);
            canvas.DrawRect(0, 0, (float)Frame.Width, (float)Frame.Height, paint);
        }
    }
}
