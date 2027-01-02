using System.ComponentModel;
using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A row of cells: the scrolling ones, and the frozen ones in a group of their own (<see cref="SkUiDataGridLinks"/>). Scrolling sideways
/// records nothing but the cells of columns that come near.
/// </summary>
internal abstract class SkUiDataGridRowBase : SkUiCorePanel
{
    private readonly SkUiDataGridCells _scrolling;
    private readonly SkUiDataGridCells _frozen;
    private readonly SkUiDataGridLinks _links;
    private Color? _fill;
    private Color? _overlay;
    private (Color Color, double Thickness) _line = (Colors.Transparent, 0);
    private int _version = -1;
    private int _widthVersion = -1;
    private bool _isUpdating;
    private bool _changedWhileUpdating;

    protected SkUiDataGridRowBase(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller, bool isHeader)
    {
        Grid = grid;
        ColumnLayout = layout;
        GridLook = look;
        _scrolling = new SkUiDataGridCells(this);
        _frozen = new SkUiDataGridCells(this);
        Add(_scrolling);
        Add(_frozen);
        _links = new SkUiDataGridLinks(scroller, isHeader);
        _scrolling.AddScrollEffect(_links.Clip);
        if (_links.Follow is { } follow)
            _scrolling.AddScrollEffect(follow);
        _frozen.AddScrollEffect(_links.Frozen);
    }

    protected SkUiDataGrid Grid { get; }
    internal SkUiDataGridLayout ColumnLayout { get; }
    internal SkUiDataGridLook GridLook { get; }
    internal SkUiDataGridCells ScrollingCells => _scrolling;
    internal SkUiDataGridCells FrozenCells => _frozen;

    /// <summary>The view this row is in, which has the views of columns with a template.</summary>
    internal SkUiDataGridRowView? View { get; set; }

    /// <summary>The height of the row, known before it is arranged.</summary>
    internal abstract double RowHeight { get; }

    /// <summary>Where a column's cell begins: lower in the header under a group's.</summary>
    internal virtual double TopOf(int column) => 0;

    /// <summary>The template a column has for this row's cell, or <c>null</c>: a text.</summary>
    public abstract DataTemplate? GetTemplate(SkUiDataGridColumn column);

    /// <summary>What a template's view binds to.</summary>
    public abstract object? GetContext(SkUiDataGridColumn column);

    /// <summary>What is drawn behind the cells, or <c>null</c>.</summary>
    internal Color? Fill => _fill;

    /// <summary>What is drawn over that, or <c>null</c>.</summary>
    internal Color? Overlay => _overlay;

    /// <summary>Gives the columns near the viewport their cells, and the links the scroller's range; <paramref name="rebind"/>: reads the texts of the others again too.</summary>
    /// <remarks>
    /// A two-way binding of a template's view writes to the item while it is bound, and the item says it changed: the row finishes first,
    /// then reads once more.
    /// </remarks>
    public void Update(bool rebind)
    {
        if (_isUpdating)
        {
            _changedWhileUpdating = true;
            return;
        }
        _isUpdating = true;
        try
        {
            UpdateCells(rebind);
            if (_changedWhileUpdating)
                UpdateCells(rebind: true);
        }
        finally
        {
            _isUpdating = false;
            _changedWhileUpdating = false;
        }
    }

    /// <summary>The item is about to be read again.</summary>
    protected virtual void OnRebinding() { }

    private void UpdateCells(bool rebind)
    {
        if (rebind)
            OnRebinding();
        var reconfigure = _version != ColumnLayout.Version;
        var resized = reconfigure || _widthVersion != ColumnLayout.WidthVersion;
        _version = ColumnLayout.Version;
        _links.Update(ColumnLayout);
        StartUpdating();
        try
        {
            if (reconfigure || rebind)
                UpdateFill();
            if (reconfigure && _line != (GridLook.GridLineColor, GridLook.HorizontalLine))
            {
                _line = (GridLook.GridLineColor, GridLook.HorizontalLine);
                InvalidatePaint();
            }
            if (resized)
            {
                _widthVersion = ColumnLayout.WidthVersion;
                _scrolling.OnWidthsChanged();
                _frozen.OnWidthsChanged();
            }
            _frozen.Update(0, ColumnLayout.FrozenCount, reconfigure, rebind);
            _scrolling.Update(ColumnLayout.First, ColumnLayout.End, reconfigure, rebind);
            OnCellsUpdated(reconfigure, resized);
        }
        finally
        {
            EndUpdating(); // also when the app cannot read a value
        }
        View?.Update(reconfigure, rebind, resized);
    }

    /// <summary>The cells follow the columns.</summary>
    protected virtual void OnCellsUpdated(bool reconfigure, bool resized) { }

    /// <summary>What is behind the cells now.</summary>
    protected abstract Color? GetFill();

    /// <summary>What goes over it now.</summary>
    protected virtual Color? GetOverlay() => null;

    protected void UpdateFill()
    {
        var (fill, overlay) = (GetFill(), GetOverlay());
        if (Equals(fill, _fill) && Equals(overlay, _overlay))
            return;
        (_fill, _overlay) = (fill, overlay);
        InvalidatePaint();
    }

    /// <summary>Gives a cell its column's settings.</summary>
    public virtual void Configure(SkUiCoreLabel cell, SkUiDataGridColumn column)
    {
        var style = GridLook.Style;
        cell.SetFontFamily(style.FontFamily).SetFontSize(style.FontSize).SetPadding(style.CellPadding).SetHorizontalTextAlignment(column.HorizontalTextAlignment);
    }

    /// <summary>What screen readers read for a column's cell, and what they can do with it.</summary>
    public abstract void Describe(SkUiSemanticsInfo info, SkUiDataGridColumn column);

    /// <summary>Does for a screen reader what a finger does; returns whether there was something to do.</summary>
    public abstract bool Act(SkUiSemanticsActions action, SkUiDataGridColumn column);

    /// <summary>A key that the focused view in a column's cell leaves; returns whether the grid took it.</summary>
    public virtual bool UseKey(SkUiKeyEventArgs args, SkUiDataGridColumn column) => false;

    /// <summary>Gives a cell the text of its column, and what depends on the item.</summary>
    public abstract void Show(SkUiCoreLabel cell, SkUiDataGridColumn column);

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

    /// <summary>The row's colors and the line below it, as wide as the row: beyond the last column too.</summary>
    protected override void OnPaintContent(SKCanvas canvas)
    {
        base.OnPaintContent(canvas);
        if (_fill is null && _overlay is null && _line.Thickness <= 0)
            return;
        var size = Frame.Size;
        using var paint = CreatePaint();
        Fill(_fill);
        Fill(_overlay);
        if (_line.Thickness > 0)
        {
            paint.Color = ToSkColor(_line.Color);
            canvas.DrawRect(0, (float)(size.Height - _line.Thickness), (float)size.Width, (float)_line.Thickness, paint);
        }

        void Fill(Color? color)
        {
            if (color is null)
                return;
            paint.Color = ToSkColor(color);
            canvas.DrawRect(0, 0, (float)size.Width, (float)size.Height, paint);
        }
    }

    /// <summary>A paint for edges on whole pixels, wherever they fall: neighbors leave no seam, and lines are equally strong.</summary>
    internal static SKPaint CreatePaint() => new() { IsAntialias = false };
}

/// <summary>A row of an item. Recycled: it shows another item when its own has scrolled away.</summary>
internal sealed class SkUiDataGridRow : SkUiDataGridRowBase
{
    private readonly SkUiWeakListener<SkUiDataGridRow> _listener;
    private SkUiDataGridCellStyle? _style;
    private object? _item;
    private int _index;
    private bool _isSelected;

    public SkUiDataGridRow(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : base(grid, layout, look, scroller, isHeader: false) =>
        _listener = new SkUiWeakListener<SkUiDataGridRow>(this, static (row, change) => row.OnItemChanged(change));

    public object? Item => _item;
    internal override double RowHeight => Grid.RowHeight;

    public override DataTemplate? GetTemplate(SkUiDataGridColumn column) => column.CellTemplate;

    public override object? GetContext(SkUiDataGridColumn column) => _item;

    /// <summary>The place of the item in the rows. Every second row can have another color.</summary>
    public int Index
    {
        get => _index;
        set
        {
            if (_index == value)
                return;
            _index = value;
            UpdateFill();
        }
    }

    public void Bind(object? item, int index)
    {
        _item = item;
        _index = index;
        _listener.Listen(item as INotifyPropertyChanged);
        if (item is not null and not INotifyPropertyChanged)
            View?.ForgetItems(item); // bindings to the same object would not read it again
        Rebind();
    }

    /// <summary>Reads the item again.</summary>
    public void Rebind() => Update(rebind: true);

    protected override void OnRebinding()
    {
        _style = _item is null ? null : Grid.RowStyle?.Invoke(_item);
        _isSelected = Grid.IsSelected(_item);
    }

    /// <summary>Shows whether the item is selected now.</summary>
    public void UpdateSelection()
    {
        if (_isSelected == Grid.IsSelected(_item))
            return;
        _isSelected = !_isSelected;
        InvalidateSemantics();
        if (GridLook.Style.SelectedTextColor is null)
            UpdateFill();
        else
            Rebind();
    }

    /// <summary>The row waits for another item: it keeps its texts, not the item.</summary>
    public void Unbind()
    {
        _item = null;
        _listener.Listen(null);
    }

    protected override Color? GetFill() => _style?.BackgroundColor ?? (_index % 2 == 1 ? GridLook.AlternateRowColor : null);

    protected override Color? GetOverlay() => _isSelected ? GridLook.SelectedRowColor : null;

    public override void Show(SkUiCoreLabel cell, SkUiDataGridColumn column) => Show(cell, column, _item, _style, GridLook, _isSelected);

    /// <summary>Gives a cell the text and the style of an item, with what its row's style says where its own says nothing.</summary>
    internal static void Show(SkUiCoreLabel cell, SkUiDataGridColumn column, object? item, SkUiDataGridCellStyle? rowStyle, SkUiDataGridLook look, bool isSelected = false)
    {
        var style = item is null ? null : column.CellStyle?.Invoke(item);
        var selected = isSelected && style?.BackgroundColor is null ? look.Style.SelectedTextColor : null; // not on a cell with a color of its own
        cell.SetFontAttributes(style?.FontAttributes ?? rowStyle?.FontAttributes ?? FontAttributes.None).SetTextColor(selected ?? style?.TextColor ?? rowStyle?.TextColor ?? look.TextColor);
        if (style?.BackgroundColor is { } background)
            cell.SetBackground(background);
        else
            cell.SetBackground((Paint?)null);
        cell.SetText(column.CellTemplate is null ? column.GetText(item) : string.Empty); // under a template's view: the cell's background
    }

    public override void Describe(SkUiSemanticsInfo info, SkUiDataGridColumn column)
    {
        info.Role = SkUiSemanticsRole.Text;
        info.Text = SkUiDataGrid.DescribeCell(column, column.CellTemplate is null ? column.GetText(_item) : string.Empty); // a template's own texts come after it
        info.Value = _isSelected ? SkUiStrings.Current.SelectedStateText : null;
        if (Grid.TakesCellTaps)
            info.Actions |= SkUiSemanticsActions.Activate;
        if (Grid.TakesLongPresses)
            info.Actions |= SkUiSemanticsActions.LongPress;
    }

    public override bool Act(SkUiSemanticsActions action, SkUiDataGridColumn column) => action switch
    {
        SkUiSemanticsActions.Activate => Grid.TapCell(_index, column),
        SkUiSemanticsActions.LongPress => Grid.LongPressCell(_index, column),
        _ => false
    };

    public override bool UseKey(SkUiKeyEventArgs args, SkUiDataGridColumn column) => Grid.UseKeyFromCell(_index, column, args);

    /// <summary>An item changed: on the thread that changed it.</summary>
    private void OnItemChanged(SkUiChange change)
    {
        if (change.Kind != SkUiChangeKind.Property)
            return;
        if (!Grid.Dispatcher.IsDispatchRequired)
            Rebind();
        else
            Grid.Dispatcher.Dispatch(() =>
            {
                if (ReferenceEquals(change.Sender, _item)) // still its row
                    Rebind();
            });
    }
}

/// <summary>The header, outside the scroller: its scrolling cells follow the offset, the frozen ones stay.</summary>
internal sealed class SkUiDataGridHeader : SkUiDataGridRowBase
{
    private SkUiCoreLabel? _headerProbe;
    private SkUiCoreLabel? _cellProbe;
    private readonly SkUiScrollView _scroller;
    private SkUiDataGridHeaderGroups? _scrollingGroups;
    private SkUiDataGridHeaderGroups? _frozenGroups;
    private SkUiDataGridHeaderMarks? _scrollingMarks;
    private SkUiDataGridHeaderMarks? _frozenMarks;

    public SkUiDataGridHeader(SkUiDataGrid grid, SkUiDataGridLayout layout, SkUiDataGridLook look, SkUiScrollView scroller) : base(grid, layout, look, scroller, isHeader: true)
    {
        _scroller = scroller;
        SetClipToBounds(true);
    }

    internal override double RowHeight => Grid.HeaderHeight + GroupHeight;

    /// <summary>The height of the groups' headers; 0 without any.</summary>
    internal double GroupHeight => ColumnLayout.Groups.Length > 0 ? Grid.HeaderGroupHeight : 0;

    internal override double TopOf(int column) => ColumnLayout.Columns[column].HeaderGroup is null ? 0 : GroupHeight;

    internal SkUiCoreLabel? GroupLabelOf(int group) => _frozenGroups?.LabelOf(group) ?? _scrollingGroups?.LabelOf(group);

    /// <summary>The width of the arrow of a sorted column.</summary>
    internal double ArrowWidth => Math.Round(GridLook.Style.FontSize * 0.6);

    /// <summary>What a header's text leaves free for the arrow.</summary>
    private double ArrowRoom => ArrowWidth + Math.Round(GridLook.Style.FontSize * 0.4);

    /// <summary>The arrow follows the text, or comes before one at the far side, which then stays in line with the cells.</summary>
    internal static bool HasArrowFirst(SkUiDataGridColumn column) => column.HorizontalTextAlignment == TextAlignment.End;

    /// <summary>Whether the edge of the column can be dragged.</summary>
    internal bool CanResize(SkUiDataGridColumn column) => Grid.CanResizeColumns && column.CanResize;

    /// <summary>The column whose edge is being dragged.</summary>
    internal SkUiDataGridColumn? ResizingColumn
    {
        get;
        set
        {
            field = value;
            UpdateMarks();
        }
    }

    /// <summary>Draws the arrows and grips again.</summary>
    internal void UpdateMarks()
    {
        if (_scrollingMarks is null || _frozenMarks is null)
        {
            if (!Grid.CanResizeColumns && Grid.SortDescriptions.Count == 0)
                return;
            ScrollingCells.SetMarks(_scrollingMarks = new SkUiDataGridHeaderMarks(this, ScrollingCells));
            FrozenCells.SetMarks(_frozenMarks = new SkUiDataGridHeaderMarks(this, FrozenCells));
        }
        _scrollingMarks.InvalidatePaint();
        _frozenMarks.InvalidatePaint();
    }

    protected override void OnCellsUpdated(bool reconfigure, bool resized)
    {
        UpdateMarks();
        if (_scrollingGroups is null || _frozenGroups is null)
        {
            if (ColumnLayout.Groups.Length == 0)
                return;
            ScrollingCells.SetGroups(_scrollingGroups = new SkUiDataGridHeaderGroups(this, _scroller));
            FrozenCells.SetGroups(_frozenGroups = new SkUiDataGridHeaderGroups(this, _scroller));
            reconfigure = true;
        }
        _frozenGroups.Update(0, ColumnLayout.FrozenCount, reconfigure, resized);
        _scrollingGroups.Update(ColumnLayout.First, ColumnLayout.End, reconfigure, resized);
    }

    /// <summary>Gives a group's label the header's look.</summary>
    internal void ConfigureGroup(SkUiCoreLabel label)
    {
        var style = GridLook.Style;
        label.SetFontFamily(style.FontFamily).SetFontSize(style.FontSize).SetPadding(style.CellPadding).SetFontAttributes(style.HeaderFontAttributes).SetTextColor(GridLook.HeaderTextColor);
    }

    public override DataTemplate? GetTemplate(SkUiDataGridColumn column) => column.HeaderTemplate;

    public override object? GetContext(SkUiDataGridColumn column) => column;

    protected override Color? GetFill() => GridLook.Style.HeaderBackgroundColor;

    public override void Configure(SkUiCoreLabel cell, SkUiDataGridColumn column)
    {
        base.Configure(cell, column);
        cell.SetFontAttributes(GridLook.Style.HeaderFontAttributes).SetTextColor(GridLook.HeaderTextColor);
    }

    public override void Show(SkUiCoreLabel cell, SkUiDataGridColumn column)
    {
        var padding = GridLook.Style.CellPadding; // mirrored in right to left
        if (column.SortDirection != SkUiDataGridSortDirection.None)
            padding += HasArrowFirst(column) ? new Thickness(ArrowRoom, 0, 0, 0) : new Thickness(0, 0, ArrowRoom, 0);
        cell.SetPadding(padding).SetText(column.HeaderTemplate is null ? column.Header ?? string.Empty : string.Empty);
    }

    /// <summary>A header is read with the one over its columns, and with the sort. One that sorts, or whose taps the app takes, is a button.</summary>
    public override void Describe(SkUiSemanticsInfo info, SkUiDataGridColumn column)
    {
        info.Role = SkUiSemanticsRole.Text;
        // The view of a template shows the header's text itself.
        info.Text = string.Join(", ", new[] { column.HeaderGroup, column.HeaderTemplate is null ? column.Header : null }.Where(static text => !string.IsNullOrWhiteSpace(text)));
        info.Value = column.SortDirection switch
        {
            SkUiDataGridSortDirection.Ascending => SkUiStrings.Current.SortedAscendingText,
            SkUiDataGridSortDirection.Descending => SkUiStrings.Current.SortedDescendingText,
            _ => null
        };
        if (!Grid.TakesHeaderTaps(column))
            return;
        info.Role = SkUiSemanticsRole.Button;
        info.Actions |= SkUiSemanticsActions.Activate;
    }

    public override bool Act(SkUiSemanticsActions action, SkUiDataGridColumn column) => action == SkUiSemanticsActions.Activate && Grid.TapHeader(column);

    /// <summary>Someone listens to taps, or nobody does any more: screen readers are told.</summary>
    internal void OnTapsChanged() => InvalidateSemantics();

    /// <summary>Measures what a column as wide as its content needs for its header and some items, without cells for them.</summary>
    public void MeasureContentWidth(SkUiDataGridColumn column, IEnumerable<object?> items)
    {
        if (_headerProbe is null || _cellProbe is null)
        {
            // In the tree, where they measure with the grid's look, in a group that is never shown.
            var probes = new ProbeGroup();
            probes.SetIsVisible(false);
            probes.Add(_headerProbe = SkUiDataGridCells.CreateCell(this));
            probes.Add(_cellProbe = SkUiDataGridCells.CreateCell(this));
            Add(probes);
        }
        Configure(_headerProbe, column);
        Show(_headerProbe, column);
        // With room for an arrow, so that sorting does not make the column wider.
        Take(_headerProbe, Grid.IsSortable(column) && column is { HeaderTemplate: null, SortDirection: SkUiDataGridSortDirection.None } ? ArrowRoom : 0);
        if (column.CellTemplate is not null)
            return; // its views say how wide they are when they are measured, before the first frame
        base.Configure(_cellProbe, column);
        foreach (var item in items)
        {
            SkUiDataGridRow.Show(_cellProbe, column, item, item is null ? null : Grid.RowStyle?.Invoke(item), GridLook);
            Take(_cellProbe);
        }

        void Take(SkUiCoreLabel probe, double more = 0) => column.TakeContentWidth(probe.Measure(double.PositiveInfinity, double.PositiveInfinity).Width + more);
    }

    private sealed class ProbeGroup : SkUiCorePanel
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Size.Zero;

        protected override void ArrangeContent(Size size) { }
    }
}

/// <summary>The cells of some neighboring columns of a row, and the lines after them. A column that goes gives its label to one that comes.</summary>
internal sealed class SkUiDataGridCells(SkUiDataGridRowBase row) : SkUiCorePanel
{
    /// <summary>How many columns beyond those with cells get their lines in advance: recording them for every column that comes costs more.</summary>
    private const int LinesAhead = 8;

    private readonly List<SkUiDataGridCellLabel> _cells = []; // of the columns from _first
    private readonly Stack<SkUiDataGridCellLabel> _spare = new();
    private SkUiDataGridLayout Columns => row.ColumnLayout;
    private int _first;
    private (int First, int End) _lines; // the columns whose lines are drawn
    private bool _isRightToLeft;
    private SkUiDataGridHeaderGroups? _groups;
    private SkUiDataGridHeaderMarks? _marks;
    private double _heightConstraint;
    private bool _isLaidOut;    // with the widths there are now
    private bool _placesCells;

    /// <summary>
    /// A cell that gets another text or column while the widths stay is laid out at once (<see cref="Show"/>): it changes nothing around
    /// it, and laying out every row for a column that comes costs more than its texts.
    /// </summary>
    protected override bool OnChildMeasureInvalidated() => _placesCells;

    /// <summary>Adds the headers over groups of columns, which move with these cells.</summary>
    public void SetGroups(SkUiDataGridHeaderGroups groups) => Add(_groups = groups);

    /// <summary>Adds what the header draws over these cells.</summary>
    public void SetMarks(SkUiDataGridHeaderMarks marks) => Add(_marks = marks);

    /// <summary>The first column that has a cell.</summary>
    internal int First => _first;

    /// <summary>The label of a column's cell, or <c>null</c> when it has none now.</summary>
    internal SkUiCoreLabel? CellOf(int column) => column >= _first && column < _first + _cells.Count ? _cells[column - _first] : null;

    /// <summary>How many columns have a cell.</summary>
    internal int Count => _cells.Count;

    /// <summary>The columns got other widths or lines.</summary>
    public void OnWidthsChanged()
    {
        _lines = default;
        _isLaidOut = false;
        InvalidateMeasure();
        InvalidatePaint();
    }

    /// <summary>
    /// Has cells for the columns from <paramref name="first"/> to before <paramref name="end"/>. Cells that stay take their column's
    /// settings again when <paramref name="reconfigure"/>, and their text when that or <paramref name="rebind"/>.
    /// </summary>
    public void Update(int first, int end, bool reconfigure, bool rebind)
    {
        StartUpdating();
        _placesCells = _isLaidOut;
        try
        {
            UpdateCells(first, end, reconfigure, rebind);
            UpdateLines(first, end);
        }
        finally
        {
            _placesCells = false;
            EndUpdating();
        }
    }

    private void UpdateCells(int first, int end, bool reconfigure, bool rebind)
    {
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
        {
            _cells.Insert(0, Take(_first - 1));
            _first--; // not before: reading the app's value can fail
        }
        while (_first + _cells.Count < end)
            _cells.Add(Take(_first + _cells.Count));
    }

    private void UpdateLines(int first, int end)
    {
        if (_isRightToLeft != Columns.IsRightToLeft)
        {
            _isRightToLeft = Columns.IsRightToLeft;
            InvalidatePaint(); // the lines are on the other side
        }
        if (row.GridLook.VerticalLine <= 0 || first >= end || (first >= _lines.First && end <= _lines.End))
            return;
        var isFrozen = first < Columns.FrozenCount;
        _lines = (Math.Max(isFrozen ? 0 : Columns.FrozenCount, first - LinesAhead), Math.Min(isFrozen ? Columns.FrozenCount : Columns.Columns.Length, end + LinesAhead));
        InvalidatePaint();
    }

    internal static SkUiDataGridCellLabel CreateCell(SkUiDataGridRowBase row)
    {
        var cell = new SkUiDataGridCellLabel(row);
        cell.SetLineBreakMode(LineBreakMode.TailTruncation).SetMaxLines(1).SetVerticalTextAlignment(TextAlignment.Center);
        return cell;
    }

    private SkUiDataGridCellLabel Take(int column)
    {
        if (!_spare.TryPop(out var cell))
        {
            cell = CreateCell(row);
            Add(cell);
        }
        cell.SetIsVisible(true);
        try
        {
            Show(cell, column, configure: true);
        }
        catch
        {
            Release(cell);
            throw;
        }
        return cell;
    }

    private void Show(SkUiDataGridCellLabel cell, int column, bool configure)
    {
        var source = Columns.Columns[column];
        cell.Column = source;
        if (configure)
            row.Configure(cell, source);
        row.Show(cell, source);
        if (!_placesCells)
            return;
        MeasureCell(cell, column, _heightConstraint);
        ArrangeCell(cell, column, Frame.Height);
    }

    private void Release(SkUiDataGridCellLabel cell)
    {
        cell.SetIsVisible(false);
        cell.Column = null; // it can leave the grid
        _spare.Push(cell);
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        _groups?.Measure(widthConstraint, heightConstraint);
        _marks?.Measure(widthConstraint, heightConstraint);
        _heightConstraint = heightConstraint;
        for (var index = 0; index < _cells.Count; index++)
            MeasureCell(_cells[index], _first + index, heightConstraint);
        return Size.Zero; // the row gives the size
    }

    private void MeasureCell(SkUiDataGridCellLabel cell, int column, double heightConstraint)
    {
        var width = CellWidth(column);
        if (Columns.IsSizedByContent(column))
        {
            var content = cell.Measure(double.PositiveInfinity, heightConstraint).Width;
            Columns.ReportContent(column, content);
            if (content <= width)
                return;
        }
        cell.Measure(width, heightConstraint);
    }

    protected override void ArrangeContent(Size size)
    {
        _isLaidOut = true;
        for (var index = 0; index < _cells.Count; index++)
            ArrangeCell(_cells[index], _first + index, size.Height);
        _groups?.Arrange(new Rect(0, 0, size.Width, ((SkUiDataGridHeader)row).GroupHeight));
        if (_marks is null)
            return;
        _marks.Arrange(new Rect(Point.Zero, size));
        _marks.InvalidatePaint(); // they are beside the texts
    }

    private void ArrangeCell(SkUiDataGridCellLabel cell, int column, double rowHeight)
    {
        // The cells leave the lines free: their own backgrounds would cover them.
        var top = row.TopOf(column);
        cell.Arrange(new Rect(StartOf(column), top, CellWidth(column), Math.Max(0, rowHeight - row.GridLook.HorizontalLine - top)));
    }

    private double CellWidth(int column) => Math.Max(0, Columns.WidthOf(column) - Columns.LineOf(column));

    /// <summary>Where a column starts in its group: the frozen group starts at the first column, the scrolling one after the frozen columns.</summary>
    private double StartOf(int column) => Columns.StartOf(column) - (column < Columns.FrozenCount ? 0 : Columns.FrozenWidth);

    /// <summary>The lines after the columns, above the line below the row.</summary>
    protected override void OnPaintContent(SKCanvas canvas)
    {
        base.OnPaintContent(canvas);
        var look = row.GridLook;
        var isFrozenGroup = ReferenceEquals(this, row.FrozenCells);
        var hasFrozenLine = isFrozenGroup && Columns.HasFrozenLine && look.Style.GridLineThickness > 0;
        if (_lines.End <= _lines.First && !hasFrozenLine)
            return;
        using var paint = CreatePaint();
        paint.Color = ToSkColor(look.GridLineColor);
        for (var column = _lines.First; column < _lines.End; column++)
            if (!hasFrozenLine || column != Columns.FrozenCount - 1)
                DrawLine(column);
        if (!hasFrozenLine)
            return;
        paint.Color = ToSkColor(look.FrozenLineColor);
        DrawLine(Columns.FrozenCount - 1);

        void DrawLine(int column)
        {
            var thickness = Columns.LineOf(column);
            var end = StartOf(column) + Columns.WidthOf(column);
            // Places are mirrored in right to left, what a node draws is not.
            var left = Columns.IsRightToLeft ? Frame.Width - end : end - thickness;
            var top = row.TopOf(column);
            canvas.DrawRect((float)left, (float)top, (float)thickness, (float)(Frame.Height - look.HorizontalLine - top), paint);
        }
    }

    private static SKPaint CreatePaint() => SkUiDataGridRowBase.CreatePaint();
}
