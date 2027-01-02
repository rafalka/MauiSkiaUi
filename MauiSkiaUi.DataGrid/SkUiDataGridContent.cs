namespace MauiSkiaUi.DataGrid;

/// <summary>What the grid's scroller scrolls: the rows, and the view shown while there are none.</summary>
internal sealed class SkUiDataGridContent : SkUiLayout
{
    private readonly SkUiDataGridRows _rows;
    private readonly SkUiDataGridLayout _layout;
    private readonly SkUiScrollView _scroller;
    private SkUiDataGridMessage? _empty;

    public SkUiDataGridContent(SkUiDataGridRows rows, SkUiDataGridLayout layout, SkUiScrollView scroller)
    {
        (_rows, _layout, _scroller) = (rows, layout, scroller);
        Add(rows);
    }

    /// <summary>The load-more row's view, once it was needed.</summary>
    public SkUiDataGridLoadMoreView? LoadMore { get; set; }

    /// <summary>The empty view's place, once there was one.</summary>
    internal SkUiDataGridMessage? Empty => _empty;

    /// <summary>Has the empty view, shown or not.</summary>
    public void SetEmptyView(ISkUiView? view, bool isShown)
    {
        if (_empty is null)
        {
            if (view is null)
                return;
            Add(_empty = new SkUiDataGridMessage(new SkUiContentView(), _layout, _scroller) { IsVisible = false });
        }
        if (!ReferenceEquals(_empty.Host.Content, view))
            _empty.Host.Content = view;
        _empty.IsVisible = isShown && view is not null;
    }

    /// <summary>The columns or the scroller's range are other ones.</summary>
    public void UpdateLinks()
    {
        _empty?.UpdateLink();
        LoadMore?.UpdateLink();
    }

    /// <summary>What is as wide as the viewport is measured again.</summary>
    public void OnViewportChanged()
    {
        ((IView?)_empty)?.InvalidateMeasure();
        ((IView?)LoadMore)?.InvalidateMeasure();
    }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var size = ((IView)_rows).Measure(widthConstraint, heightConstraint);
        return _empty is { IsVisible: true } empty ? new Size(size.Width, size.Height + ((IView)empty).Measure(widthConstraint, heightConstraint).Height) : size;
    }

    protected override void ArrangeContent(Size size)
    {
        ((IView)_rows).Arrange(new Rect(Point.Zero, size));
        if (_empty is not { IsVisible: true } empty)
            return;
        // Below the load-more row, the only one the rows can have; the scroller makes the content at least as tall as its viewport.
        var top = ((IView)_rows).DesiredSize.Height;
        ((IView)empty).Arrange(new Rect(0, top, size.Width, Math.Max(0, size.Height - top)));
    }
}

/// <summary>
/// A view among the rows that belongs to no column: it is as wide as the viewport and stays in it while the columns scroll, by a link as
/// the frozen cells'.
/// </summary>
internal class SkUiDataGridMessage : SkUiLayout
{
    private readonly SkUiDataGridLayout _layout;
    private readonly SkUiDataGridLinks _links;

    public SkUiDataGridMessage(SkUiContentView host, SkUiDataGridLayout layout, SkUiScrollView scroller)
    {
        _layout = layout;
        _links = new SkUiDataGridLinks(scroller, isHeader: false);
        Host = host;
        host.AddScrollEffect(_links.Frozen);
        Add(host);
        UpdateLink();
    }

    /// <summary>What stays in view, around the app's view.</summary>
    public SkUiContentView Host { get; }

    public void UpdateLink() => _links.Update(_layout);

    /// <summary>It asks for no width: the columns have it.</summary>
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        new(0, ((IView)Host).Measure(_layout.Viewport, heightConstraint).Height);

    protected override void ArrangeContent(Size size) => ((IView)Host).Arrange(new Rect(0, 0, _layout.Viewport, size.Height));
}
