namespace MauiSkiaUi.DataGrid;

/// <content>
/// Rows selected by the user, each time as one change that <see cref="SelectionChanging"/> can cancel. An extended selection works as the
/// collection view's: Shift with a key that moves toggles the rows past the anchor, so that going back gives them their state again.
/// </content>
public partial class SkUiDataGrid
{
    private enum SelectionGesture
    {
        /// <summary>The mode's tap: selects, or with several rows adds and removes.</summary>
        Tap,

        /// <summary>Only the row.</summary>
        Only,

        /// <summary>The row is added or removed.</summary>
        Toggle,

        /// <summary>Only the rows from the anchor to this one.</summary>
        Range,

        /// <summary>Those and the ones selected before.</summary>
        AddRange,

        /// <summary>The selection stays.</summary>
        None
    }

    /// <summary>A click whose tap is still to come: after a wait, when a second one could follow.</summary>
    private sealed record Click(Point Position, SkUiDataGridCell Cell, SelectionGesture Gesture, bool IsWaiting);

    private Click? _click;
    private Click? _clickBefore;
    private SkUiDataGridPlace? _anchor; // where ranges start: the row last clicked, toggled or moved to
    private IReadOnlyList<object>? _rangeBase;   // what the range of the keys toggles, and what it left selected:
    private IReadOnlyList<object>? _rangeResult; // another selection since then starts a new range

    private SkUiDataGridPlace Anchor => _anchor ??= new SkUiDataGridPlace(Body.Rows);

    private bool ExtendsSelection => IsExtendedSelectionEnabled && SelectionMode == SkUiSelectionMode.Multiple;

    private static bool HasToggleModifier(SkUiKeyModifiers modifiers) => (modifiers & (SkUiKeyModifiers.Control | SkUiKeyModifiers.Command)) != 0;

    /// <summary>A click or tap on the rows, at once. What another click would undo waits for the tap instead: a double tap changes nothing then.</summary>
    private void OnClick(SkUiPointer pointer)
    {
        var position = pointer.GetPosition(Body.Rows);
        if (CellAtRows(position, out _) is not { } cell)
            return;
        var gesture = (ExtendsSelection && pointer.Device != SkUiPointerDevice.Touch, HasToggleModifier(pointer.Modifiers), pointer.Modifiers.HasFlag(SkUiKeyModifiers.Shift)) switch
        {
            (false, _, _) => SelectionGesture.Tap,
            (_, true, true) => SelectionGesture.AddRange,
            (_, _, true) => SelectionGesture.Range,
            (_, true, _) => SelectionGesture.Toggle,
            _ => SelectionGesture.Only
        };
        var isWaiting = _cellDoubleTapped is not null && gesture == SelectionGesture.Tap && SelectionMode is SkUiSelectionMode.SingleDeselect or SkUiSelectionMode.Multiple;
        (_clickBefore, _click) = (_click, new Click(position, cell, gesture, isWaiting));
        SetCurrent(cell.RowIndex, cell.Column);
        if (pointer.Device != SkUiPointerDevice.Touch && !IsFocused)
            Focus(); // the keys go on from a click, as in desktop apps
        if (!isWaiting)
            SelectCell(cell, gesture);
    }

    /// <summary>Selects the row of a cell after the app's handlers ran, which can change the rows: wherever its item is now. Without a row there is nothing to select.</summary>
    private void SelectCell(in SkUiDataGridCell cell, SelectionGesture gesture)
    {
        if (RowNow(cell.RowIndex, cell.Item) is >= 0 and var row)
            SelectRow(row, gesture);
    }

    /// <summary>The row of an item that had <paramref name="row"/>: still that one, also among equal items, else where the item is now, or -1.</summary>
    private int RowNow(int row, object? item) => row < RowCount && Equals(Body.Rows.ItemAt(row), item) ? row : GetRowIndex(item);

    /// <summary>
    /// The click a tap comes from, by its place: two far from each other can wait at once. What the click did can have scrolled the rows;
    /// then it is the older one.
    /// </summary>
    private Click? TakeClick(Point position)
    {
        var click = _click?.Position == position ? _click : _clickBefore ?? _click;
        _clickBefore = null;
        if (ReferenceEquals(click, _click))
            _click = null;
        return click;
    }

    private void OnTap(object? sender, SkUiTappedEventArgs args)
    {
        if (TakeClick(args.Position) is not { } click)
            return;
        if (click.IsWaiting)
            SelectCell(click.Cell, click.Gesture);
        if (click.Gesture is SelectionGesture.Tap or SelectionGesture.Only)
            RaiseCellTapped(new SkUiDataGridCellEventArgs(click.Cell, PositionInGrid(args.Position)));
    }

    private void OnDoubleTap(object? sender, SkUiTappedEventArgs args)
    {
        _click = _clickBefore = null;
        Raise(_cellDoubleTapped, args.Position);
    }

    private void RaiseCellTapped(SkUiDataGridCellEventArgs args)
    {
        _cellTapped?.Invoke(this, args);
        if (CellTappedCommand is { } command && command.CanExecute(args.Cell))
            command.Execute(args.Cell);
    }

    /// <summary>Whether a tap on a cell does anything.</summary>
    internal bool TakesCellTaps => SelectionMode != SkUiSelectionMode.None || _cellTapped is not null || CellTappedCommand is not null;

    /// <summary>A tap on a cell without a finger: by Enter or by a screen reader.</summary>
    internal bool TapCell(int row, SkUiDataGridColumn column)
    {
        if (!TakesCellTaps || row < 0 || row >= RowCount)
            return false;
        var cell = new SkUiDataGridCell(row, Body.Rows.ItemAt(row), column); // as it is before the selection's handlers
        var position = CenterOf(cell);
        SetCurrent(row, column);
        SelectCell(cell, SelectionGesture.Tap);
        RaiseCellTapped(new SkUiDataGridCellEventArgs(cell, position));
        return true;
    }

    /// <summary>A screen reader's long press.</summary>
    internal bool LongPressCell(int row, SkUiDataGridColumn column)
    {
        if (_cellLongPressed is not { } handler || row < 0 || row >= RowCount)
            return false;
        var cell = new SkUiDataGridCell(row, Body.Rows.ItemAt(row), column);
        handler(this, new SkUiDataGridCellEventArgs(cell, CenterOf(cell)));
        return true;
    }

    internal bool TakesLongPresses => _cellLongPressed is not null;

    private Point CenterOf(in SkUiDataGridCell cell) => GetCellBounds(cell.RowIndex, cell.Column)?.Center ?? Point.Zero;

    private void SelectRow(int row, SelectionGesture gesture)
    {
        var item = Body.Rows.ItemAt(row);
        if (gesture == SelectionGesture.None || SelectionMode == SkUiSelectionMode.None)
            return;
        if (gesture is SelectionGesture.Range or SelectionGesture.AddRange)
        {
            SelectRange(row, gesture == SelectionGesture.AddRange);
            return;
        }
        SetAnchor(row);
        if (item is null)
            return;
        if (gesture == SelectionGesture.Only)
            ChangeSelection([item]);
        else if (SelectionMode == SkUiSelectionMode.Multiple)
            ChangeSelection(_selectedSet.Contains(item) ? [.. _selection.Where(selected => !Equals(selected, item))] : [.. _selection, item]);
        else
            ChangeSelectedItem(SelectionMode == SkUiSelectionMode.SingleDeselect && Equals(item, SelectedItem) ? null : item);
    }

    private void SetAnchor(int row)
    {
        Anchor.Set(row);
        _rangeBase = null;
    }

    private void SelectRange(int row, bool adds)
    {
        if (!Anchor.IsSet)
            SetAnchor(row);
        var (range, pastAnchor) = (RowsBetween(Anchor.Row, row), RowsPastAnchor(row)); // before the handlers, which can change the rows
        if (adds)
            range.InsertRange(0, _selection.Except(range).ToArray());
        ChangeSelection(range);
        // Shift with an arrow goes on from here: with what is selected beside the rows past the anchor.
        (_rangeBase, _rangeResult) = (Toggled(_selection, pastAnchor), _selection);
    }

    /// <summary>A range of the keys: what was selected when it started, with the rows past the anchor up to this one toggled.</summary>
    private void ExtendRange(int row)
    {
        if (!Anchor.IsSet)
            SetAnchor(row);
        if (_rangeBase is null || !ReferenceEquals(_rangeResult, _selection))
            _rangeBase = _selection;
        ChangeSelection(Toggled(_rangeBase, RowsPastAnchor(row)));
        _rangeResult = _selection;
    }

    /// <summary>The items of some rows, either way round, each once.</summary>
    private List<object> RowsBetween(int from, int to)
    {
        var items = new List<object>(Math.Abs(to - from) + 1);
        var seen = new HashSet<object>();
        for (var row = Math.Min(from, to); row <= Math.Max(from, to); row++)
            if (Body.Rows.ItemAt(row) is { } item && seen.Add(item))
                items.Add(item);
        return items;
    }

    private List<object> RowsPastAnchor(int row) => row == Anchor.Row ? [] : RowsBetween(Anchor.Row < row ? Anchor.Row + 1 : Anchor.Row - 1, row);

    private static List<object> Toggled(IReadOnlyList<object> selection, List<object> items)
    {
        var (toggled, selected) = (new HashSet<object>(items), new HashSet<object>(selection));
        return [.. selection.Where(item => !toggled.Contains(item)), .. items.Where(item => !selected.Contains(item))];
    }

    private void ChangeSelectedItem(object? item)
    {
        if (Equals(item, SelectedItem))
            return;
        var args = new SkUiSelectionChangingEventArgs(SelectedItem, item);
        SelectionChanging?.Invoke(this, args);
        if (!args.Cancel)
            WriteSelectedItem(item);
    }

    private void ChangeSelection(IReadOnlyList<object> items)
    {
        if (items.Count == _selection.Count && items.All(_selectedSet.Contains)) // the same in another order
            return;
        var args = new SkUiSelectionChangingEventArgs(_selection, items);
        SelectionChanging?.Invoke(this, args);
        if (!args.Cancel)
            Select(items);
    }
}
