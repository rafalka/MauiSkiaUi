using System.ComponentModel;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A row of cells: the scrolling ones, and the frozen ones in a group of their own that a scroll link keeps in place. A second link cuts
/// the scrolling cells off where the frozen ones begin, so nothing has to cover them. Both run on the render thread: scrolling sideways
/// records nothing but the cells of columns that come near.
/// </summary>
internal abstract class SkUiDataGridRowBase : SkUiCorePanel
{
    internal SkUiDataGridLayout ColumnLayout { get; }
    private readonly SkUiDataGridCells _scrolling;
    private readonly SkUiDataGridCells _frozen;
    private readonly SkUiScrollEffect _clip;
    private (double Width, double MaximumOffset, bool IsRightToLeft)? _linked; // what the links are set up for
    private int _version = -1;
    private int _widthVersion = -1;

    protected SkUiDataGridRowBase(SkUiDataGridLayout layout, SkUiScrollView scroller)
    {
        ColumnLayout = layout;
        _scrolling = new SkUiDataGridCells(this);
        _frozen = new SkUiDataGridCells(this);
        Add(_scrolling);
        Add(_frozen);
        _clip = Link(SkUiScrollEffectProperty.ClipWidth, scroller).SetClipEdge(SkUiClipEdge.End);
        _scrolling.AddScrollEffect(_clip);
    }

    internal SkUiDataGridCells ScrollingCells => _scrolling;
    internal SkUiDataGridCells FrozenCells => _frozen;

    /// <summary>A link to the horizontal offset. It moves exactly with the content, so reduced motion keeps it.</summary>
    protected static SkUiScrollEffect Link(SkUiScrollEffectProperty property, SkUiScrollView scroller) =>
        new() { Property = property, Orientation = ScrollOrientation.Horizontal, Source = scroller, ReducedMotion = SkUiScrollEffectReducedMotion.Run };

    /// <summary>Gives the columns near the viewport their cells, and the links the scroller's range; <paramref name="rebind"/>: reads the texts of the others again too.</summary>
    public void Update(bool rebind)
    {
        var reconfigure = _version != ColumnLayout.Version;
        _version = ColumnLayout.Version;
        // Not when arranged: a narrower viewport changes the links of a row whose own size stays.
        var links = (ColumnLayout.ScrollingWidth, ColumnLayout.MaximumOffset, ColumnLayout.IsRightToLeft);
        if (_linked != links)
        {
            _linked = links;
            UpdateLinks(links.ScrollingWidth, links.MaximumOffset, links.IsRightToLeft);
        }
        StartUpdating();
        if (_widthVersion != ColumnLayout.WidthVersion)
        {
            _widthVersion = ColumnLayout.WidthVersion;
            _scrolling.InvalidateMeasure();
            _frozen.InvalidateMeasure();
        }
        _frozen.Update(0, ColumnLayout.FrozenCount, reconfigure, rebind);
        _scrolling.Update(ColumnLayout.First, ColumnLayout.End, reconfigure, rebind);
        EndUpdating();
    }

    /// <summary>Sets up the links for the columns' widths and the direction. Distances from the leading side, as offsets of the scroller.</summary>
    protected virtual void UpdateLinks(double width, double maximumOffset, bool isRightToLeft)
    {
        // Cut off by as much as was scrolled: all of it at the start, none left when every scrolling column went by.
        _clip.SetInput(isRightToLeft ? maximumOffset - width : 0, isRightToLeft ? maximumOffset : width);
        _clip.SetOutput(isRightToLeft ? 0 : width, isRightToLeft ? width : 0);
    }

    public abstract void Configure(SkUiCoreLabel cell, SkUiDataGridColumn column);

    public abstract string GetText(SkUiDataGridColumn column);

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        _scrolling.Measure(ColumnLayout.ScrollingWidth, heightConstraint);
        _frozen.Measure(ColumnLayout.FrozenWidth, heightConstraint);
        return new Size(ColumnLayout.TotalWidth, 0);
    }

    protected override void ArrangeContent(Size size)
    {
        _scrolling.Arrange(new Rect(ColumnLayout.FrozenWidth, 0, ColumnLayout.ScrollingWidth, size.Height));
        _frozen.Arrange(new Rect(0, 0, ColumnLayout.FrozenWidth, size.Height));
    }
}

/// <summary>A row of an item. Recycled: it shows another item when its own has scrolled away.</summary>
internal sealed class SkUiDataGridRow : SkUiDataGridRowBase
{
    private readonly SkUiDataGrid _grid;
    private readonly SkUiScrollEffect _pin;
    private readonly SkUiWeakListener<SkUiDataGridRow> _listener;
    private object? _item;

    public SkUiDataGridRow(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiScrollView scroller) : base(layout, scroller)
    {
        _grid = grid;
        _pin = Link(SkUiScrollEffectProperty.TranslationX, scroller);
        FrozenCells.AddScrollEffect(_pin);
        _listener = new SkUiWeakListener<SkUiDataGridRow>(this, static (row, change) => row.OnItemChanged(change));
    }

    public object? Item => _item;

    public void Bind(object? item)
    {
        _item = item;
        _listener.Listen(item as INotifyPropertyChanged);
        Update(rebind: true);
    }

    /// <summary>The row waits for another item: it keeps its texts, not the item.</summary>
    public void Unbind()
    {
        _item = null;
        _listener.Listen(null);
    }

    public override void Configure(SkUiCoreLabel cell, SkUiDataGridColumn column) => cell.SetHorizontalTextAlignment(column.HorizontalTextAlignment);

    public override string GetText(SkUiDataGridColumn column) => column.GetText(_item);

    protected override void UpdateLinks(double width, double maximumOffset, bool isRightToLeft)
    {
        base.UpdateLinks(width, maximumOffset, isRightToLeft);
        _pin.SetInput(isRightToLeft ? maximumOffset - width : 0, isRightToLeft ? maximumOffset : width);
        _pin.SetOutput(isRightToLeft ? -width : 0, isRightToLeft ? 0 : width);
    }

    /// <summary>An item changed: on the thread that changed it.</summary>
    private void OnItemChanged(SkUiChange change)
    {
        if (change.Kind != SkUiChangeKind.Property)
            return;
        if (!_grid.Dispatcher.IsDispatchRequired)
            Update(rebind: true);
        else
            _grid.Dispatcher.Dispatch(() =>
            {
                if (ReferenceEquals(change.Sender, _item)) // still its row
                    Update(rebind: true);
            });
    }
}

/// <summary>The header, outside the scroller: its scrolling cells follow the offset, the frozen ones stay.</summary>
internal sealed class SkUiDataGridHeader : SkUiDataGridRowBase
{
    private readonly SkUiScrollEffect _follow;
    private readonly SkUiScrollEffect _bounce;
    private SkUiCoreLabel? _headerProbe;
    private SkUiCoreLabel? _cellProbe;

    public SkUiDataGridHeader(SkUiDataGridLayout layout, SkUiScrollView scroller) : base(layout, scroller)
    {
        SetClipToBounds(true);
        _follow = Link(SkUiScrollEffectProperty.TranslationX, scroller);
        ScrollingCells.AddScrollEffect(_follow);
        _bounce = Link(SkUiScrollEffectProperty.TranslationX, scroller);
        FrozenCells.AddScrollEffect(_bounce);
    }

    public override void Configure(SkUiCoreLabel cell, SkUiDataGridColumn column) =>
        cell.SetFontAttributes(FontAttributes.Bold).SetHorizontalTextAlignment(column.HorizontalTextAlignment);

    public override string GetText(SkUiDataGridColumn column) => column.Header ?? string.Empty;

    /// <summary>Measures what a column as wide as its content needs for its header and some items, without cells for them.</summary>
    public void MeasureContentWidth(SkUiDataGridColumn column, IEnumerable<object?> items)
    {
        if (_headerProbe is null || _cellProbe is null)
        {
            // In the tree, where they measure with the grid's look, in a group that is never shown.
            var probes = new ProbeGroup();
            probes.SetIsVisible(false);
            probes.Add(_headerProbe = SkUiDataGridCells.CreateCell());
            probes.Add(_cellProbe = SkUiDataGridCells.CreateCell());
            Add(probes);
        }
        Configure(_headerProbe, column);
        Take(_headerProbe, GetText(column));
        foreach (var item in items)
            Take(_cellProbe, column.GetText(item));

        void Take(SkUiCoreLabel probe, string text)
        {
            probe.SetText(text);
            column.TakeContentWidth(probe.Measure(double.PositiveInfinity, double.PositiveInfinity).Width);
        }
    }

    protected override void UpdateLinks(double width, double maximumOffset, bool isRightToLeft)
    {
        base.UpdateLinks(width, maximumOffset, isRightToLeft);
        // Against the offset, also where the rows are pulled past their start; there the frozen cells go along, as the rows' do.
        var start = isRightToLeft ? maximumOffset : 0;
        _follow.SetInput(start - width, start + width);
        _follow.SetOutput(width, -width);
        _bounce.SetInput(isRightToLeft ? start : -width, isRightToLeft ? start + width : 0);
        _bounce.SetOutput(isRightToLeft ? 0 : width, isRightToLeft ? -width : 0);
    }

    private sealed class ProbeGroup : SkUiCorePanel
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Size.Zero;

        protected override void ArrangeContent(Size size) { }
    }
}

/// <summary>The cells of some neighboring columns of a row. A column that goes gives its label to one that comes.</summary>
internal sealed class SkUiDataGridCells(SkUiDataGridRowBase row) : SkUiCorePanel
{
    private static readonly Thickness CellPadding = new(12, 0);
    private readonly List<SkUiCoreLabel> _cells = []; // of the columns from _first
    private readonly Stack<SkUiCoreLabel> _spare = new();
    private SkUiDataGridLayout Columns => row.ColumnLayout;
    private int _first;

    /// <summary>The label of a column's cell, or <c>null</c> when it has none now.</summary>
    internal SkUiCoreLabel? CellOf(int column) => column >= _first && column < _first + _cells.Count ? _cells[column - _first] : null;

    /// <summary>How many columns have a cell.</summary>
    internal int Count => _cells.Count;

    /// <summary>
    /// Has cells for the columns from <paramref name="first"/> to before <paramref name="end"/>. Cells that stay take their column's
    /// settings again when <paramref name="reconfigure"/>, and their text when that or <paramref name="rebind"/>.
    /// </summary>
    public void Update(int first, int end, bool reconfigure, bool rebind)
    {
        StartUpdating();
        if (_cells.Count > 0 && (first >= _first + _cells.Count || end <= _first))
        {
            foreach (var cell in _cells)
                Release(cell);
            _cells.Clear();
        }
        if (_cells.Count == 0)
            _first = first;
        for (; _first < first; _first++)
        {
            Release(_cells[0]);
            _cells.RemoveAt(0);
        }
        while (_first + _cells.Count > end)
        {
            Release(_cells[^1]);
            _cells.RemoveAt(_cells.Count - 1);
        }
        if (reconfigure || rebind)
            for (var index = 0; index < _cells.Count; index++)
                Show(_cells[index], _first + index, reconfigure);
        while (_first > first)
            _cells.Insert(0, Take(--_first));
        while (_first + _cells.Count < end)
            _cells.Add(Take(_first + _cells.Count));
        EndUpdating();
    }

    internal static SkUiCoreLabel CreateCell()
    {
        var cell = new SkUiCoreLabel();
        cell.SetPadding(CellPadding).SetLineBreakMode(LineBreakMode.TailTruncation).SetMaxLines(1).SetVerticalTextAlignment(TextAlignment.Center);
        return cell;
    }

    private SkUiCoreLabel Take(int column)
    {
        if (!_spare.TryPop(out var cell))
        {
            cell = CreateCell();
            Add(cell);
        }
        cell.SetIsVisible(true);
        Show(cell, column, configure: true);
        return cell;
    }

    private void Show(SkUiCoreLabel cell, int column, bool configure)
    {
        var source = Columns.Columns[column];
        if (configure)
            row.Configure(cell, source);
        cell.SetText(row.GetText(source));
    }

    private void Release(SkUiCoreLabel cell)
    {
        cell.SetIsVisible(false);
        _spare.Push(cell);
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        for (var index = 0; index < _cells.Count; index++)
        {
            var column = _first + index;
            var width = Columns.WidthOf(column);
            if (Columns.IsSizedByContent(column))
            {
                var content = _cells[index].Measure(double.PositiveInfinity, heightConstraint).Width;
                Columns.ReportContent(column, content);
                if (content <= width)
                    continue;
            }
            _cells[index].Measure(width, heightConstraint);
        }
        return Size.Zero; // the row gives the size
    }

    protected override void ArrangeContent(Size size)
    {
        if (_cells.Count == 0)
            return;
        // The frozen group starts at the first column, the scrolling one after the frozen columns.
        var origin = _first < Columns.FrozenCount ? 0 : Columns.FrozenWidth;
        for (var index = 0; index < _cells.Count; index++)
            _cells[index].Arrange(new Rect(Columns.StartOf(_first + index) - origin, 0, Columns.WidthOf(_first + index), size.Height));
    }
}
