using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A layer over the rows that marks places among them: nothing covers it, and the rows are not drawn again when a mark moves. Links move
/// the marks with the rows and the scrolling columns, and cut them off where the frozen ones begin, as the header's cells.
/// </summary>
internal abstract class SkUiDataGridOverlay : SkUiCorePanel
{
    private readonly SkUiDataGridLinks _links;
    private readonly Group _scrolling = new();
    private readonly Group _frozen = new();
    private Group? _wide; // under both, does not move sideways

    protected SkUiDataGridOverlay(SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller)
    {
        (ColumnLayout, GridLook, Scroller) = (layout, look, scroller);
        SetClipToBounds(true);
        _links = new SkUiDataGridLinks(scroller, isHeader: true);
        Add(_scrolling);
        Add(_frozen);
        _scrolling.AddScrollEffect(_links.Clip);
        _scrolling.AddScrollEffect(_links.Follow!);
        _frozen.AddScrollEffect(_links.Frozen);
    }

    protected SkUiDataGridLayout ColumnLayout { get; }
    protected SkUiDataGridLook GridLook { get; }
    protected SkUiScrollView Scroller { get; }

    /// <summary>Takes the columns and the scroller's range as they are now; before marks are shown.</summary>
    protected void UpdateLinks() => _links.Update(ColumnLayout);

    /// <summary>
    /// Adds a mark, over those before it. It has a node for each group, of which one shows. <paramref name="followsRows"/>: it is at a row
    /// and moves up and down with it, else it stays where the rows scroll by.
    /// </summary>
    protected Mark AddMark(SkUiCoreNode scrolling, SkUiCoreNode frozen, bool followsRows = true) =>
        new(_scrolling.Add(scrolling, followsRows ? Scroller : null), _frozen.Add(frozen, followsRows ? Scroller : null));

    /// <summary>Adds a mark as wide as the viewport, below all others. It shows as a frozen one.</summary>
    protected Mark AddWideMark(SkUiCoreNode node)
    {
        if (_wide is null)
            Insert(0, _wide = new Group());
        return new Mark(null, _wide.Add(node, Scroller));
    }

    /// <summary>Where a column's cells are in the group it belongs to, without the line after them.</summary>
    protected (double Left, double Width, bool IsFrozen) PlaceOf(int column)
    {
        var isFrozen = column < ColumnLayout.FrozenCount;
        return (ColumnLayout.StartOf(column) - (isFrozen ? 0 : ColumnLayout.FrozenWidth), Math.Max(0, ColumnLayout.WidthOf(column) - ColumnLayout.LineOf(column)), isFrozen);
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        _scrolling.Measure(ColumnLayout.ScrollingWidth, heightConstraint);
        _frozen.Measure(widthConstraint, heightConstraint);
        _wide?.Measure(widthConstraint, heightConstraint);
        return Size.Zero; // over the rows, whatever their size
    }

    protected override void ArrangeContent(Size size)
    {
        _scrolling.Arrange(new Rect(ColumnLayout.FrozenWidth, 0, ColumnLayout.ScrollingWidth, size.Height));
        _frozen.Arrange(new Rect(Point.Zero, size));
        _wide?.Arrange(new Rect(Point.Zero, size));
    }

    /// <summary>Something that shows at one place, or nowhere.</summary>
    protected sealed class Mark(Part? scrolling, Part frozen)
    {
        /// <summary>Where it shows, in the coordinates of its group, and whether that is the frozen one; <c>null</c>: nowhere.</summary>
        public (Rect Place, bool IsFrozen)? Shown { get; private set; }

        /// <summary>Shows it at <paramref name="place"/>; one that follows the rows that much below <paramref name="top"/>, from the first row.</summary>
        public void Show(Rect place, bool isFrozen, double top = 0)
        {
            Shown = (place, isFrozen);
            (isFrozen ? scrolling : frozen)?.Hide();
            (isFrozen ? frozen : scrolling)?.Show(place, top);
        }

        public void Hide()
        {
            Shown = null;
            scrolling?.Hide();
            frozen.Hide();
        }
    }

    /// <summary>A mark's node in a group.</summary>
    protected sealed class Part
    {
        private readonly Group _group;
        private readonly SkUiCoreNode _node;
        private readonly SkUiScrollView? _rows;
        private readonly SkUiScrollEffect? _follow;
        private Rect _place;

        public Part(Group group, SkUiCoreNode node, SkUiScrollView? rows)
        {
            (_group, _node, _rows) = (group, node, rows);
            node.SetIsVisible(false);
            if (rows is not null)
                node.AddScrollEffect(_follow = new SkUiScrollEffect { Property = SkUiScrollEffectProperty.TranslationY, Orientation = ScrollOrientation.Vertical, Source = rows, ReducedMotion = SkUiScrollEffectReducedMotion.Run });
        }

        public void Hide() => _node.SetIsVisible(false);

        public void Show(Rect place, double top)
        {
            _node.SetIsVisible(true);
            if (_follow is not null)
            {
                // From just below the viewport to just above it: an offset in a long list is too large for exact places.
                var viewport = _rows!.ViewportSize.Height;
                _follow.SetInput(top - viewport, top + place.Height);
                _follow.SetOutput(viewport, -place.Height);
            }
            if (_place == place)
                return;
            _place = place;
            _group.InvalidateMeasure();
        }

        public void Measure() => _node.Measure(_place.Width, _place.Height);

        public void Arrange() => _node.Arrange(_place);
    }

    /// <summary>What moves sideways as one, with marks that move up and down in it.</summary>
    protected sealed class Group : SkUiCorePanel
    {
        private readonly List<Part> _parts = [];

        public Part Add(SkUiCoreNode node, SkUiScrollView? rows)
        {
            Add(node);
            var part = new Part(this, node, rows);
            _parts.Add(part);
            return part;
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            foreach (var part in _parts)
                part.Measure();
            return Size.Zero;
        }

        protected override void ArrangeContent(Size size)
        {
            foreach (var part in _parts)
                part.Arrange();
        }
    }
}
