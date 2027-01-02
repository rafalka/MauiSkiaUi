using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace MauiSkiaUi.DataGrid;

/// <content>Taps on cells, where a cell is, and scrolling to it.</content>
public partial class SkUiDataGrid
{
    private EventHandler<SkUiDataGridCellEventArgs>? _cellTapped;
    private EventHandler<SkUiDataGridCellEventArgs>? _cellDoubleTapped;
    private EventHandler<SkUiDataGridCellEventArgs>? _cellLongPressed;
    private EventHandler<SkUiDataGridCellEventArgs>? _cellSecondaryTapped;

    // One set for all rows, there only while someone listens: a tap nobody wants goes to what is around the grid.
    private SkUiDataGridTap? _tap;
    private bool _wantsDoubleTap;
    private SkUiLongPressGestureRecognizer? _longPress;
    private TapGestureRecognizer? _secondaryTap;

    private ScrollRequest? _scrollRequest; // waits for the next layout

    /// <summary>Bindable property for <see cref="CellTappedCommand"/>.</summary>
    public static readonly BindableProperty CellTappedCommandProperty = BindableProperty.Create(nameof(CellTappedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).UpdateGestures());

    /// <summary>
    /// A cell was tapped or clicked. Not raised for the header, beside the cells, or where a view from a template takes the tap itself,
    /// such as a button. With a <see cref="CellDoubleTapped"/> handler it waits until no second tap can follow.
    /// </summary>
    public event EventHandler<SkUiDataGridCellEventArgs>? CellTapped
    {
        add { _cellTapped += value; UpdateGestures(); }
        remove { _cellTapped -= value; UpdateGestures(); }
    }

    /// <summary>A cell was tapped or clicked twice.</summary>
    public event EventHandler<SkUiDataGridCellEventArgs>? CellDoubleTapped
    {
        add { _cellDoubleTapped += value; UpdateGestures(); }
        remove { _cellDoubleTapped -= value; UpdateGestures(); }
    }

    /// <summary>A cell was pressed for a while, still held.</summary>
    public event EventHandler<SkUiDataGridCellEventArgs>? CellLongPressed
    {
        add { _cellLongPressed += value; UpdateGestures(); }
        remove { _cellLongPressed -= value; UpdateGestures(); }
    }

    /// <summary>A cell was clicked with the secondary mouse button (usually the right one), on platforms with a mouse.</summary>
    public event EventHandler<SkUiDataGridCellEventArgs>? CellSecondaryTapped
    {
        add { _cellSecondaryTapped += value; UpdateGestures(); }
        remove { _cellSecondaryTapped -= value; UpdateGestures(); }
    }

    /// <summary>Runs after <see cref="CellTapped"/> when it can, with the <see cref="SkUiDataGridCell"/> as its parameter.</summary>
    public ICommand? CellTappedCommand { get => (ICommand?)GetValue(CellTappedCommandProperty); set => SetValue(CellTappedCommandProperty, value); }

    /// <summary>Sets <see cref="CellTappedCommand"/>.</summary>
    public SkUiDataGrid SetCellTappedCommand(ICommand? value) { CellTappedCommand = value; return this; }

    /// <summary>
    /// The cell at a point of the grid, in its coordinates; <c>null</c> on the header, beside the cells and outside. Where frozen columns
    /// cover others, it is theirs.
    /// </summary>
    public SkUiDataGridCell? GetCellAt(Point point)
    {
        var origin = Body.RowsOrigin;
        var (x, y) = (point.X - origin.X, point.Y - origin.Y);
        var column = Body.Layout.ColumnAtPoint(x);
        if (column < 0 || y < 0 || y >= Body.Scroller.ViewportSize.Height)
            return null;
        var row = (int)Math.Floor((y + Body.Scroller.ScrollY) / RowHeight);
        return row >= 0 && row < Body.Rows.ItemCount ? new SkUiDataGridCell(row, Body.Rows.ItemAt(row), Body.Layout.Columns[column]) : null;
    }

    /// <summary>
    /// Where a cell is, in the grid's coordinates, with the lines after and below it; also when it is scrolled out of sight or under the
    /// frozen columns. <c>null</c> when there is no such row, the grid does not show the column, or it was not laid out yet.
    /// </summary>
    public Rect? GetCellBounds(int rowIndex, SkUiDataGridColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var index = Array.IndexOf(Body.Layout.Columns, column);
        if (index < 0 || rowIndex < 0 || rowIndex >= Body.Rows.ItemCount || Body.Scroller.ViewportSize.Width <= 0)
            return null;
        var origin = Body.RowsOrigin;
        return new Rect(origin.X + Body.Layout.LeftOf(index), origin.Y + rowIndex * RowHeight - Body.Scroller.ScrollY, Body.Layout.WidthOf(index), RowHeight);
    }

    /// <summary>The index of the row that shows an item, or -1. Looks through the items.</summary>
    public int GetRowIndex(object? item) => Body.Rows.IndexOf(item);

    /// <summary>
    /// Scrolls to a row, and to a column when one is given. A grid as tall as its rows does not scroll up and down itself: then the
    /// scroller around it does.
    /// </summary>
    /// <param name="rowIndex">The index of the row.</param>
    /// <param name="column">The column, or <c>null</c> to scroll only up or down. A frozen or hidden one does not scroll sideways.</param>
    /// <param name="rowPosition">Where the row goes; <see cref="ScrollToPosition.MakeVisible"/> scrolls only when it is not in full view.</param>
    /// <param name="columnPosition">Where the column goes, beside the frozen ones.</param>
    /// <param name="animated">Whether it moves there or is there at once.</param>
    /// <returns>A task that ends with the scrolling. Another scroll cancels it. Before a layout that is due, the request waits for it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row, or a position is not defined.</exception>
    /// <exception cref="ArgumentException">The column is not one of the grid's.</exception>
    public Task ScrollToAsync(int rowIndex, SkUiDataGridColumn? column = null, ScrollToPosition rowPosition = ScrollToPosition.MakeVisible,
        ScrollToPosition columnPosition = ScrollToPosition.MakeVisible, bool animated = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, Body.Rows.ItemCount);
        ThrowIfNotOwn(column);
        SkUiDataGridBindable.ThrowIfNotDefined(rowPosition, nameof(rowPosition));
        SkUiDataGridBindable.ThrowIfNotDefined(columnPosition, nameof(columnPosition));
        return Scroll(new ScrollRequest(rowIndex, column, rowPosition, columnPosition, animated));
    }

    /// <summary>Scrolls sideways to a column. A frozen or hidden one does not scroll.</summary>
    /// <param name="column">The column.</param>
    /// <param name="position">Where it goes, beside the frozen ones; <see cref="ScrollToPosition.MakeVisible"/> scrolls only when it is not in full view.</param>
    /// <param name="animated">Whether it moves there or is there at once.</param>
    /// <returns>As <see cref="ScrollToAsync"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not defined.</exception>
    /// <exception cref="ArgumentException">The column is not one of the grid's.</exception>
    public Task ScrollToColumnAsync(SkUiDataGridColumn column, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true)
    {
        ArgumentNullException.ThrowIfNull(column);
        ThrowIfNotOwn(column);
        SkUiDataGridBindable.ThrowIfNotDefined(position, nameof(position));
        return Scroll(new ScrollRequest(null, column, default, position, animated));
    }

    private void ThrowIfNotOwn(SkUiDataGridColumn? column, [CallerArgumentExpression(nameof(column))] string? name = null)
    {
        if (column is not null && !_attached.Contains(column))
            throw new ArgumentException("The column is not one of this grid's.", name);
    }

    private Task Scroll(ScrollRequest request)
    {
        _scrollRequest?.Waiting?.TrySetCanceled();
        _scrollRequest = null;
        if (!_columnsChanged && !_widthsChanged && Body.IsLaidOut)
            return Body.Scroll(request);
        _scrollRequest = request with { Waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) }; // what waits for it can scroll again
        ((IView)Body.Root).InvalidateMeasure();
        return _scrollRequest.Waiting!.Task;
    }

    /// <summary>The layout a request waited for is there.</summary>
    private void RunScrollRequest()
    {
        if (_scrollRequest is not { } request || !Body.IsLaidOut)
            return;
        _scrollRequest = null;
        _ = CompleteAsync(request.Waiting!, Body.Scroll(request));
    }

    private static async Task CompleteAsync(TaskCompletionSource waiting, Task scroll)
    {
        try
        {
            await scroll;
            waiting.TrySetResult();
        }
        catch (OperationCanceledException)
        {
            waiting.TrySetCanceled();
        }
    }

    /// <summary>Has the recognizers that someone listens to, and no others.</summary>
    private void UpdateGestures()
    {
        var wantsDoubleTap = _cellDoubleTapped is not null;
        if (Needs(_tap, TakesCellTaps || wantsDoubleTap, Body.Rows.Gestures, CreateTap, out _tap))
            _wantsDoubleTap = false;
        if (_tap is not null && wantsDoubleTap != _wantsDoubleTap)
        {
            _wantsDoubleTap = wantsDoubleTap;
            if (wantsDoubleTap)
                _tap.DoubleTapped += OnDoubleTap; // from now on a single tap waits for a second
            else
                _tap.DoubleTapped -= OnDoubleTap;
        }
        Needs(_longPress, _cellLongPressed is not null, Body.Rows.Gestures, CreateLongPress, out _longPress);
        Needs(_secondaryTap, _cellSecondaryTapped is not null, Body.Rows.GestureRecognizers, CreateSecondaryTap, out _secondaryTap);
    }

    /// <summary>Adds a recognizer that is needed now, or removes one that is not any more; returns whether it did.</summary>
    private static bool Needs<TBase, T>(T? current, bool isNeeded, IList<TBase> recognizers, Func<T> create, out T? result) where T : class, TBase
    {
        result = current;
        if (isNeeded == (current is not null))
            return false;
        if (current is null)
            recognizers.Add(result = create());
        else
        {
            recognizers.Remove(current);
            result = null;
        }
        return true;
    }

    private SkUiDataGridTap CreateTap()
    {
        var tap = new SkUiDataGridTap(OnClick);
        tap.Tapped += OnTap;
        return tap;
    }

    private SkUiLongPressGestureRecognizer CreateLongPress()
    {
        var longPress = new SkUiLongPressGestureRecognizer();
        longPress.LongPressed += (_, args) => Raise(_cellLongPressed, args.Position);
        return longPress;
    }

    private TapGestureRecognizer CreateSecondaryTap()
    {
        var tap = new TapGestureRecognizer { Buttons = ButtonsMask.Secondary };
        tap.Tapped += (_, args) =>
        {
            if (args.GetPosition(Body.Rows) is { } position)
                Raise(_cellSecondaryTapped, position);
        };
        return tap;
    }

    /// <summary>Raises an event for the cell at a point of the rows, if there is one.</summary>
    private void Raise(EventHandler<SkUiDataGridCellEventArgs>? handler, Point inRows)
    {
        if (CellAtRows(inRows, out var position) is { } cell)
            handler?.Invoke(this, new SkUiDataGridCellEventArgs(cell, position));
    }

    private SkUiDataGridCell? CellAtRows(Point inRows, out Point inGrid) => GetCellAt(inGrid = PositionInGrid(inRows));

    private Point PositionInGrid(Point inRows)
    {
        var origin = Body.RowsOrigin;
        return new Point(origin.X + inRows.X - Body.Scroller.ScrollX, origin.Y + inRows.Y - Body.Scroller.ScrollY);
    }

    /// <summary>A scroll to a row, a column or both.</summary>
    private sealed record ScrollRequest(int? Row, SkUiDataGridColumn? Column, ScrollToPosition RowPosition, ScrollToPosition ColumnPosition, bool IsAnimated)
    {
        /// <summary>Ends with the scroll, for a request that waits for a layout.</summary>
        public TaskCompletionSource? Waiting { get; init; }
    }

    private sealed partial class Parts
    {
        /// <summary>Where the header begins, in the grid's coordinates.</summary>
        public Point HeaderOrigin => new(Root.Frame.X + HeaderHost.Frame.X, Root.Frame.Y + HeaderHost.Frame.Y);

        /// <summary>Where the rows begin, in the grid's coordinates.</summary>
        public Point RowsOrigin => new(Root.Frame.X + Scroller.Frame.X, Root.Frame.Y + Scroller.Frame.Y);

        /// <summary>Whether the scroller knows the rows there are now, so that an offset can be told from an index.</summary>
        public bool IsLaidOut => Scroller.ViewportSize.Width > 0 && Math.Abs(Rows.LaidOutHeight - RowsHeight) < SkUiDataGridLayout.Tolerance;

        private double RowsHeight => Rows.ItemCount * _grid.RowHeight;

        public Task Scroll(ScrollRequest request)
        {
            var (x, y) = (Scroller.ScrollX, Scroller.ScrollY);
            var around = Task.CompletedTask;
            if (request.Row is { } row && row < Rows.ItemCount) // items can have gone while the request waited
            {
                var viewport = Scroller.ViewportSize.Height;
                var content = Scroller.ContentSize.Height; // the rows, and the one to load more
                if (content > viewport + SkUiDataGridLayout.Tolerance)
                    y = Math.Clamp(OffsetFor(row * _grid.RowHeight, _grid.RowHeight, y, viewport, request.RowPosition), 0, content - viewport);
                else if (FindScrollerAround() is { } scroller)
                    around = ScrollAround(scroller, row, request);
            }
            if (request.Column is { } column && Array.IndexOf(Layout.Columns, column) is var index && index >= Layout.FrozenCount)
            {
                var offset = OffsetFor(Layout.StartOf(index) - Layout.FrozenWidth, Layout.WidthOf(index), Layout.Offset, _width - _scrollBar - Layout.FrozenWidth, request.ColumnPosition);
                offset = Math.Clamp(offset, 0, Layout.MaximumOffset);
                x = Layout.IsRightToLeft ? Layout.MaximumOffset - offset : offset;
            }
            var own = Scroller.ScrollToAsync(x, y, request.IsAnimated);
            return around.IsCompletedSuccessfully ? own : Task.WhenAll(own, around);
        }

        /// <summary>The scroller that shows the rows of a grid as tall as they are: the next one around it that goes up and down.</summary>
        private SkUiScrollView? FindScrollerAround()
        {
            for (var element = _grid.Parent; element is not null; element = element.Parent)
                if (element is SkUiScrollView { Orientation: ScrollOrientation.Vertical or ScrollOrientation.Both } scroller)
                    return scroller;
            return null;
        }

        private Task ScrollAround(SkUiScrollView scroller, int row, ScrollRequest request)
        {
            var start = scroller.GetScrollPositionForElement(_grid, ScrollToPosition.Start).Y + RowsOrigin.Y + row * _grid.RowHeight;
            return scroller.ScrollToAsync(scroller.ScrollX, OffsetFor(start, _grid.RowHeight, scroller.ScrollY, scroller.ViewportSize.Height, request.RowPosition), request.IsAnimated);
        }

        /// <summary>The offset that puts what begins at <paramref name="start"/> at a position of the viewport, not clamped.</summary>
        private static double OffsetFor(double start, double length, double offset, double viewport, ScrollToPosition position) => position switch
        {
            ScrollToPosition.Start => start,
            ScrollToPosition.Center => start - (viewport - length) / 2,
            ScrollToPosition.End => start + length - viewport,
            _ when start < offset || length > viewport => start,
            _ => Math.Max(offset, start + length - viewport)
        };
    }
}
