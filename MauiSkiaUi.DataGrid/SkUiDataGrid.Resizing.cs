namespace MauiSkiaUi.DataGrid;

/// <content>Columns resized by the user.</content>
public partial class SkUiDataGrid
{
    private SkUiDataGridColumnResizer? _resizer;

    /// <summary>Bindable property for <see cref="CanResizeColumns"/>.</summary>
    public static readonly BindableProperty CanResizeColumnsProperty = BindableProperty.Create(nameof(CanResizeColumns), typeof(bool), BindableDeclaringType, false,
        propertyChanged: static (view, _, _) =>
        {
            ((SkUiDataGrid)view).UpdateHeaderGestures();
            ((SkUiDataGrid)view).Body.Header.UpdateMarks();
        });

    /// <summary>
    /// Whether the user can drag the edges of the headers, which show a grip, to make columns wider or narrower (default <c>false</c>). The
    /// column's <see cref="SkUiDataGridColumn.Width"/> becomes that many DIPs, within its limits, also when it was <c>Auto</c> or a share.
    /// A column can opt out with <see cref="SkUiDataGridColumn.CanResize"/>.
    /// </summary>
    public bool CanResizeColumns { get => (bool)GetValue(CanResizeColumnsProperty); set => SetValue(CanResizeColumnsProperty, value); }

    /// <summary>Sets <see cref="CanResizeColumns"/>.</summary>
    public SkUiDataGrid SetCanResizeColumns(bool value) { CanResizeColumns = value; return this; }

    /// <summary>The column whose edge can be dragged from a point of the header, if there is one.</summary>
    internal SkUiDataGridColumn? FindResizableEdge(Point point)
    {
        var index = Body.Layout.EdgeAt(point.X, SkUiDataGridColumnResizer.Reach, Body.Header.CanResize);
        return index < 0 || point.Y < Body.Header.TopOf(index) ? null : Body.Layout.Columns[index];
    }
}
