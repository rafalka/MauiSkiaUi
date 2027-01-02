using System.Windows.Input;

namespace MauiSkiaUi.DataGrid;

/// <content>Taps on the headers of the columns: they sort, and the app can listen to them.</content>
public partial class SkUiDataGrid
{
    private SkUiTapGestureRecognizer? _headerTap;
    private EventHandler<SkUiDataGridHeaderEventArgs>? _headerTapped;

    /// <summary>Bindable property for <see cref="HeaderTappedCommand"/>.</summary>
    public static readonly BindableProperty HeaderTappedCommandProperty = BindableProperty.Create(nameof(HeaderTappedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnHeaderTapsChanged());

    /// <summary>
    /// The header of a column was tapped or clicked, also of one that does not sort. Raised after the tap has sorted, or after a
    /// <see cref="Sorting"/> handler canceled that. Not raised for the header over a group of columns, beside the columns, or where a view
    /// from a template takes the tap itself, such as a button.
    /// </summary>
    public event EventHandler<SkUiDataGridHeaderEventArgs>? HeaderTapped
    {
        add { _headerTapped += value; OnHeaderTapsChanged(); }
        remove { _headerTapped -= value; OnHeaderTapsChanged(); }
    }

    /// <summary>Runs after <see cref="HeaderTapped"/> when it can, with the <see cref="SkUiDataGridColumn"/> as its parameter.</summary>
    public ICommand? HeaderTappedCommand { get => (ICommand?)GetValue(HeaderTappedCommandProperty); set => SetValue(HeaderTappedCommandProperty, value); }

    /// <summary>Sets <see cref="HeaderTappedCommand"/>.</summary>
    public SkUiDataGrid SetHeaderTappedCommand(ICommand? value) { HeaderTappedCommand = value; return this; }

    /// <summary>Whether a tap on the column's header does anything.</summary>
    internal bool TakesHeaderTaps(SkUiDataGridColumn column) => IsSortable(column) || HasHeaderTapListener;

    private bool HasHeaderTapListener => _headerTapped is not null || HeaderTappedCommand is not null;

    private void OnHeaderTapsChanged()
    {
        UpdateHeaderGestures();
        Body.Header.OnTapsChanged();
    }

    private void UpdateHeaderGestures()
    {
        Needs(_headerTap, SortMode != SkUiDataGridSortMode.None || HasHeaderTapListener, Body.HeaderHost.Gestures, CreateHeaderTap, out _headerTap);
        Needs(_resizer, CanResizeColumns, Body.HeaderHost.Gestures, () => new SkUiDataGridColumnResizer(this), out _resizer);
    }

    private SkUiTapGestureRecognizer CreateHeaderTap()
    {
        var tap = new SkUiTapGestureRecognizer();
        tap.Tapped += (_, args) => OnHeaderTapped(args.Position);
        return tap;
    }

    private void OnHeaderTapped(Point position)
    {
        var index = Body.Layout.ColumnAtPoint(position.X);
        if (index >= 0 && position.Y >= Body.Header.TopOf(index)) // else on a group's header
            TapHeader(Body.Layout.Columns[index], position);
    }

    /// <summary>A tap on a header without a finger: by a screen reader.</summary>
    internal bool TapHeader(SkUiDataGridColumn column)
    {
        var index = Array.IndexOf(Body.Layout.Columns, column);
        if (index < 0 || !TakesHeaderTaps(column))
            return false;
        var top = Body.Header.TopOf(index);
        TapHeader(column, new Point(Body.Layout.LeftOf(index) + Body.Layout.WidthOf(index) / 2, top + (Body.Header.RowHeight - top) / 2));
        return true;
    }

    /// <param name="column">The column.</param>
    /// <param name="position">In the header's coordinates.</param>
    private void TapHeader(SkUiDataGridColumn column, Point position)
    {
        var origin = Body.HeaderOrigin; // before the handlers, as for a cell
        if (IsSortable(column))
            SortBy(column);
        _headerTapped?.Invoke(this, new SkUiDataGridHeaderEventArgs(column, new Point(origin.X + position.X, origin.Y + position.Y)));
        if (HeaderTappedCommand is { } command && command.CanExecute(column))
            command.Execute(column);
    }
}
