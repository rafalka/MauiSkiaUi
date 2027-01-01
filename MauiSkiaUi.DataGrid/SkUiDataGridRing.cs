using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// The focus ring around the current cell, in a layer of its own over the rows: nothing covers it, and the rows are not drawn again when it
/// moves. Links move it with the rows and the scrolling columns, and cut it off where the frozen ones begin, as the header's cells.
/// </summary>
internal sealed class SkUiDataGridRing : SkUiCorePanel
{
    private readonly SkUiDataGrid _grid;
    private readonly SkUiDataGridLayout _layout;
    private readonly SkUiDataGridLook _look;
    private readonly SkUiScrollView _scroller;
    private readonly SkUiDataGridLinks _links;
    private readonly Group _scrolling;
    private readonly Group _frozen;

    public SkUiDataGridRing(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller)
    {
        (_grid, _layout, _look, _scroller) = (grid, layout, look, scroller);
        SetClipToBounds(true);
        _links = new SkUiDataGridLinks(scroller, isHeader: true);
        Add(_scrolling = new Group(this));
        Add(_frozen = new Group(this));
        _scrolling.AddScrollEffect(_links.Clip);
        _scrolling.AddScrollEffect(_links.Follow!);
        _frozen.AddScrollEffect(_links.Frozen);
    }

    /// <summary>The ring that shows, in the coordinates of its group, and whether that is the frozen one; <c>null</c>: none.</summary>
    internal (Rect Place, bool IsFrozen)? Shown { get; private set; }

    /// <summary>Goes around a cell, or around all rows when <paramref name="row"/> or <paramref name="column"/> is negative.</summary>
    public void Show(bool isShown, int row, int column)
    {
        _links.Update(_layout);
        var viewport = _scroller.ViewportSize;
        Shown = null;
        var top = 0d;
        if (isShown && (row < 0 || column < 0))
            Shown = (new Rect(Point.Zero, viewport), true);
        else if (isShown)
        {
            var isFrozen = column < _layout.FrozenCount;
            top = row * _grid.RowHeight;
            Shown = (new Rect(_layout.StartOf(column) - (isFrozen ? 0 : _layout.FrozenWidth), 0, Math.Max(0, _layout.WidthOf(column) - _layout.LineOf(column)),
                Math.Max(0, _grid.RowHeight - _look.HorizontalLine)), isFrozen);
        }
        _frozen.Show(Shown is { IsFrozen: true } frozen ? frozen.Place : null, top, viewport.Height);
        _scrolling.Show(Shown is { IsFrozen: false } scrolling ? scrolling.Place : null, top, viewport.Height);
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        _scrolling.Measure(_layout.ScrollingWidth, heightConstraint);
        _frozen.Measure(widthConstraint, heightConstraint);
        return Size.Zero; // over the rows, whatever their size
    }

    protected override void ArrangeContent(Size size)
    {
        _scrolling.Arrange(new Rect(_layout.FrozenWidth, 0, _layout.ScrollingWidth, size.Height));
        _frozen.Arrange(new Rect(Point.Zero, size));
    }

    /// <summary>What moves sideways as one, with a ring that moves up and down in it.</summary>
    private sealed class Group : SkUiCorePanel
    {
        private readonly Ring _ring;
        private readonly SkUiScrollEffect _follow;
        private Rect _place;

        public Group(SkUiDataGridRing owner)
        {
            _follow = new SkUiScrollEffect { Property = SkUiScrollEffectProperty.TranslationY, Orientation = ScrollOrientation.Vertical, Source = owner._scroller, ReducedMotion = SkUiScrollEffectReducedMotion.Run };
            Add(_ring = new Ring(owner._grid));
            _ring.SetIsVisible(false);
            _ring.AddScrollEffect(_follow);
        }

        public void Show(Rect? place, double top, double viewport)
        {
            _ring.SetIsVisible(place is not null);
            if (place is not { } shown)
                return;
            // From just below the viewport to just above it: an offset in a long list is too large for exact places.
            _follow.SetInput(top - viewport, top + shown.Height);
            _follow.SetOutput(viewport, -shown.Height);
            _ring.InvalidatePaint(); // the colors can be others
            if (_place == shown)
                return;
            _place = shown;
            InvalidateMeasure();
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            _ring.Measure(_place.Width, _place.Height);
            return Size.Zero;
        }

        protected override void ArrangeContent(Size size) => _ring.Arrange(_place);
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
