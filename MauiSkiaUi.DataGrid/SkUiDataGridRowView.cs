using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// The view of a row or the header: its texts, which are Core nodes, and over them the views that columns with a template show instead.
/// Those are in two groups of their own, moved by links as the texts are; a grid without templates has neither.
/// </summary>
internal sealed class SkUiDataGridRowView : SkUiLayout
{
    private readonly SkUiCoreHost _host;
    private readonly SkUiDataGrid _grid;
    private readonly SkUiScrollView _scroller;
    private SkUiDataGridLinks? _links;
    private SkUiDataGridViews? _scrolling;
    private SkUiDataGridViews? _frozen;

    public SkUiDataGridRowView(SkUiDataGrid grid, SkUiDataGridRowBase row, SkUiScrollView scroller)
    {
        _grid = grid;
        _scroller = scroller;
        Row = row;
        row.View = this;
        Add(_host = new SkUiCoreHost().SetContent(row));
        ClipToBounds = row is SkUiDataGridHeader;
    }

    public SkUiDataGridRowBase Row { get; }
    internal SkUiDataGridViews? ScrollingViews => _scrolling;
    internal SkUiDataGridViews? FrozenViews => _frozen;

    /// <summary>As <see cref="SkUiDataGridRowBase.Update"/>, which calls it.</summary>
    public void Update(bool reconfigure, bool rebind, bool resized)
    {
        var layout = Row.ColumnLayout;
        if (reconfigure && _links is null && layout.Columns.Any(HasTemplate))
        {
            _links = new SkUiDataGridLinks(_scroller, Row is SkUiDataGridHeader);
            Add(_scrolling = new SkUiDataGridViews(_grid, Row));
            Add(_frozen = new SkUiDataGridViews(_grid, Row));
            _scrolling.AddScrollEffect(_links.Clip);
            if (_links.Follow is { } follow)
                _scrolling.AddScrollEffect(follow);
            _frozen.AddScrollEffect(_links.Frozen);
        }
        if (_links is null)
            return;
        _links.Update(layout);
        if (resized)
        {
            ((IView)_scrolling!).InvalidateMeasure();
            ((IView)_frozen!).InvalidateMeasure();
        }
        _frozen!.Update(0, layout.FrozenCount, reconfigure, rebind);
        _scrolling!.Update(layout.First, layout.End, reconfigure, rebind);
    }

    /// <summary>The views of the templates let go of an item, or of all: those of the cells, and always those that wait for a column.</summary>
    public void ForgetItems(object? item = null, bool keepsCells = false)
    {
        _scrolling?.ForgetItems(item, keepsCells);
        _frozen?.ForgetItems(item, keepsCells);
    }

    /// <summary>The texts and the template's views are in groups by how they scroll; they are read by column.</summary>
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.IsCellRow = true;
    }

    private bool HasTemplate(SkUiDataGridColumn column) => Row.GetTemplate(column) is not null;

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var size = ((IView)_host).Measure(widthConstraint, heightConstraint);
        if (_links is not null)
        {
            ((IView)_scrolling!).Measure(Row.ColumnLayout.ScrollingWidth, heightConstraint);
            ((IView)_frozen!).Measure(Row.ColumnLayout.FrozenWidth, heightConstraint);
        }
        return size;
    }

    protected override void ArrangeContent(Size size)
    {
        var layout = Row.ColumnLayout;
        ((IView)_host).Arrange(new Rect(Point.Zero, size));
        if (_links is null)
            return;
        ((IView)_scrolling!).Arrange(new Rect(layout.FrozenWidth, 0, layout.ScrollingWidth, size.Height));
        ((IView)_frozen!).Arrange(new Rect(0, 0, layout.FrozenWidth, size.Height));
    }
}

/// <summary>
/// The views that some neighboring columns of a row, or of the header, have from their templates. A view that goes waits for the next
/// column, or the next item, with the same template.
/// </summary>
internal sealed class SkUiDataGridViews(SkUiDataGrid grid, SkUiDataGridRowBase row) : SkUiLayout
{
    private readonly record struct Slot(int Index, SkUiDataGridColumn Column, DataTemplate Template, SkUiDataGridCellHost Host)
    {
        public View View => Host.View;
    }

    private readonly List<Slot> _slots = [];
    private readonly Dictionary<DataTemplate, Stack<SkUiDataGridCellHost>> _spare = [];

    /// <summary>The view of a column's cell, or <c>null</c> when it has none now.</summary>
    internal View? ViewOf(int column) => HostOf(column)?.View;

    /// <summary>What is around it.</summary>
    internal SkUiDataGridCellHost? HostOf(int column) => _slots.Find(slot => slot.Index == column).Host;

    /// <summary>As <see cref="SkUiDataGridCells.Update"/>. A column keeps its view while the template stays, also when the columns around it change.</summary>
    public void Update(int first, int end, bool reconfigure, bool rebind)
    {
        StartUpdating();
        try
        {
            UpdateSlots(first, end, reconfigure, rebind);
        }
        finally
        {
            EndUpdating(); // also when a template of the app's throws
        }
    }

    private void UpdateSlots(int first, int end, bool reconfigure, bool rebind)
    {
        var layout = row.ColumnLayout;
        for (var index = _slots.Count - 1; index >= 0; index--)
        {
            var slot = _slots[index];
            var column = reconfigure ? Array.IndexOf(layout.Columns, slot.Column) : slot.Index;
            if (column < first || column >= end)
            {
                Release(slot);
                _slots.RemoveAt(index);
                continue;
            }
            if (!reconfigure && !rebind)
                continue;
            if (!ReferenceEquals(SelectTemplate(slot.Column), slot.Template))
            {
                Release(slot);
                _slots.RemoveAt(index);
                continue;
            }
            slot.View.BindingContext = row.GetContext(slot.Column);
            _slots[index] = slot with { Index = column };
        }
        for (var column = first; column < end; column++)
            if (row.GetTemplate(layout.Columns[column]) is not null && !HasSlot(column) && SelectTemplate(layout.Columns[column]) is { } template)
                _slots.Add(Take(column, layout.Columns[column], template));
        if (reconfigure)
            RemoveSpare();
    }

    /// <summary>As <see cref="SkUiDataGridRowView.ForgetItems"/>. With an item, only the cells that show it let go of it.</summary>
    public void ForgetItems(object? item, bool keepsCells)
    {
        foreach (var spare in _spare.Values)
            foreach (var host in spare)
                host.View.BindingContext = null;
        if (keepsCells)
            return;
        foreach (var slot in _slots)
            if (item is null || ReferenceEquals(slot.View.BindingContext, item))
                slot.View.BindingContext = null;
    }

    private bool HasSlot(int column)
    {
        foreach (var slot in _slots)
            if (slot.Index == column)
                return true;
        return false;
    }

    private DataTemplate? SelectTemplate(SkUiDataGridColumn column) =>
        row.GetTemplate(column) is DataTemplateSelector selector ? selector.SelectTemplate(row.GetContext(column), grid) : row.GetTemplate(column);

    private Slot Take(int index, SkUiDataGridColumn column, DataTemplate template)
    {
        if (_spare.TryGetValue(template, out var spare) && spare.TryPop(out var host))
        {
            host.View.BindingContext = row.GetContext(column);
            host.IsVisible = true;
        }
        else
        {
            if (!TryCreate(template, out var view))
                throw new InvalidOperationException($"A template of {nameof(SkUiDataGridColumn)} must create drawn (SkUi*) views; put native views inside an SkUiMauiContentView.");
            if (!view.IsSet(ClipToBoundsProperty))
                ((SkUiView)view).ClipToBounds = true; // a layout's content does not run into the next cell
            view.BindingContext = row.GetContext(column); // before it is added: it would bind to the grid's first
            host = new SkUiDataGridCellHost(row, view) { ClipToBounds = false }; // the view clips itself
            host.Add(view);
            Add(host);
        }
        host.Column = column;
        return new Slot(index, column, template, host);
    }

    private static bool TryCreate(DataTemplate template, [NotNullWhen(true)] out View? view) =>
        (view = template.CreateContent() is SkUiView created ? created : null) is not null;

    private void Release(in Slot slot)
    {
        slot.Host.IsVisible = false;
        slot.Host.Column = null;
        if (!_spare.TryGetValue(slot.Template, out var spare))
            _spare[slot.Template] = spare = new Stack<SkUiDataGridCellHost>();
        spare.Push(slot.Host);
    }

    /// <summary>Lets go of the views that wait: with other columns their templates may be gone.</summary>
    private void RemoveSpare()
    {
        foreach (var spare in _spare.Values)
            foreach (var host in spare)
                Remove(host);
        _spare.Clear();
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var layout = row.ColumnLayout;
        foreach (var slot in _slots)
        {
            if (layout.IsSizedByContent(slot.Index))
                layout.ReportContent(slot.Index, ((IView)slot.Host).Measure(double.PositiveInfinity, CellHeight(slot.Index)).Width);
            ((IView)slot.Host).Measure(CellWidth(slot.Index), CellHeight(slot.Index));
        }
        return Size.Zero; // the row gives the size
    }

    protected override void ArrangeContent(Size size)
    {
        var layout = row.ColumnLayout;
        foreach (var slot in _slots)
            ((IView)slot.Host).Arrange(new Rect(layout.StartOf(slot.Index) - (slot.Index < layout.FrozenCount ? 0 : layout.FrozenWidth), row.TopOf(slot.Index), CellWidth(slot.Index), CellHeight(slot.Index)));
    }

    private double CellWidth(int column) => Math.Max(0, row.ColumnLayout.WidthOf(column) - row.ColumnLayout.LineOf(column));

    private double CellHeight(int column) => Math.Max(0, row.RowHeight - row.TopOf(column) - row.GridLook.HorizontalLine);
}
