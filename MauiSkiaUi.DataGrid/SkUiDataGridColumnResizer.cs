namespace MauiSkiaUi.DataGrid;

/// <summary>
/// Drags the edge of a column in the header. It takes only presses near an edge, and only sideways drags: a tap there still sorts, and a
/// drag up or down is the page's.
/// </summary>
internal sealed class SkUiDataGridColumnResizer : SkUiPanGestureRecognizer
{
    /// <summary>How far from the edge a press counts, in DIPs, on either side.</summary>
    internal const double Reach = 12;

    private readonly SkUiDataGrid _grid;
    private SkUiDataGridColumn? _pressed;
    private GridLength _width;
    private double _start;

    public SkUiDataGridColumnResizer(SkUiDataGrid grid)
    {
        _grid = grid;
        Axis = SkUiPanAxis.Horizontal;
        PanUpdated += OnPan;
    }

    protected override bool OnPointerPressed(SkUiPointer pointer)
    {
        var column = Owner is { } owner ? _grid.FindResizableEdge(pointer.GetPosition(owner)) : null;
        if (column is null || !base.OnPointerPressed(pointer))
            return false;
        _pressed = column;
        return true;
    }

    private void OnPan(object? sender, SkUiPanUpdatedEventArgs args)
    {
        if (_pressed is not { } column)
            return;
        switch (args.Status)
        {
            case GestureStatus.Started:
                _width = column.Width;
                _start = column.ActualWidth;
                _grid.Header.ResizingColumn = column;
                break;
            case GestureStatus.Running:
                var moved = _grid.ColumnLayout.IsRightToLeft ? -args.TotalX : args.TotalX;
                Write(column, new GridLength(Math.Max(1, column.Clamp(_start + moved))));
                break;
            case GestureStatus.Completed or GestureStatus.Canceled:
                if (args.Status == GestureStatus.Canceled)
                    Write(column, _width);
                _grid.Header.ResizingColumn = null;
                _pressed = null;
                break;
        }
    }

    /// <summary>Writes what the user did, as the controls of SkiaUi.Maui do: without cutting off a one-way binding of the width.</summary>
    private static void Write(SkUiDataGridColumn column, GridLength width)
    {
        if (column.Width != width)
            column.SetValueFromRenderer(SkUiDataGridColumn.WidthProperty, width);
    }
}
