using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>The focus ring around the current cell.</summary>
internal sealed class SkUiDataGridRing : SkUiDataGridOverlay
{
    private readonly SkUiDataGrid _grid;
    private readonly Ring _scrolling;
    private readonly Ring _frozen;
    private readonly Mark _mark;

    public SkUiDataGridRing(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : base(layout, look, scroller)
    {
        _grid = grid;
        _mark = AddMark(_scrolling = new Ring(grid), _frozen = new Ring(grid));
    }

    /// <summary>The ring that shows, in the coordinates of its group, and whether that is the frozen one; <c>null</c>: none.</summary>
    internal (Rect Place, bool IsFrozen)? Shown => _mark.Shown;

    /// <summary>Goes around a cell, or around all rows when <paramref name="row"/> or <paramref name="column"/> is negative.</summary>
    public void Show(bool isShown, int row, int column)
    {
        UpdateLinks();
        if (!isShown)
            _mark.Hide();
        else if (row < 0 || column < 0)
            _mark.Show(new Rect(Point.Zero, Scroller.ViewportSize), isFrozen: true);
        else
        {
            var (left, width, isFrozen) = PlaceOf(column);
            _mark.Show(new Rect(left, 0, width, Math.Max(0, _grid.RowHeight - GridLook.HorizontalLine)), isFrozen, row * _grid.RowHeight);
        }
        if (Shown is { } shown)
            (shown.IsFrozen ? _frozen : _scrolling).InvalidatePaint(); // the colors can be others
    }

    private sealed class Ring(SkUiDataGrid grid) : SkUiCoreNode
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(widthConstraint, heightConstraint);

        protected override void OnPaintContent(SKCanvas canvas)
        {
            base.OnPaintContent(canvas);
            var scheme = grid.EffectiveColorScheme;
            EffectiveLook.DrawFocusRing(canvas, new SkUiFocusRingPaint(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height), default, ToSkColor(scheme.DefaultForeground), ToSkColor(scheme.DefaultBackground)));
        }
    }
}
