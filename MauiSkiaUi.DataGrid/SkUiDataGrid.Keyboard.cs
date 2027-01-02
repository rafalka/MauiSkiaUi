using System.Collections;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <content>
/// The current cell and the keys that move it. The grid is one tab stop; the focus ring is on the cell. The cell belongs to its item and
/// column, not to a place, so it goes along when the rows are sorted or changed.
/// </content>
public partial class SkUiDataGrid
{
    private SkUiDataGridPlace? _current;
    private SkUiDataGridPlace[]? _places;
    private SkUiDataGridColumn? _currentColumn;
    private SkUiDataGridCell? _reportedCell; // what CurrentCellChanged told last
    private bool _isRingShown;

    /// <summary>The row of the current cell.</summary>
    internal SkUiDataGridPlace Current => _current ??= new SkUiDataGridPlace(Body.Rows);

    /// <summary>The focus ring once the keyboard was used.</summary>
    internal SkUiDataGridRing? Ring => Body.HasRing ? Body.Ring : null;

    /// <summary>What follows its item when the rows change.</summary>
    internal SkUiDataGridPlace[] Places => _places ??= [Current, Anchor];

    /// <summary>
    /// The cell the keys go on from: the last one clicked or tapped, where the grid takes taps, or moved to. It stays on its item through
    /// sorting; when the item is removed, the next one takes over. <c>null</c>: none yet.
    /// </summary>
    public SkUiDataGridCell? CurrentCell => Current.IsSet && _currentColumn is { } column ? new SkUiDataGridCell(Current.Row, Current.Item, column) : null;

    /// <summary><see cref="CurrentCell"/> has another item or column. Not raised when only the item's row is another one.</summary>
    public event EventHandler? CurrentCellChanged;

    /// <inheritdoc />
    protected override bool TakesKeyboardFocus => true;

    /// <summary>The ring is on the current cell.</summary>
    protected override bool ShowsFocusRing => false;

    /// <inheritdoc />
    protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
    {
        base.OnKeyboardFocusChanged(focused, ringVisible);
        var isArriving = ringVisible && !_isRingShown;
        _isRingShown = focused && ringVisible;
        if (isArriving && _isRingShown && (CurrentCell is not null || ChooseCurrent())) // not for a click, which says itself which cell
            ShowCurrent();
        UpdateRing();
    }

    /// <summary>
    /// What the keys do. Up, Down, Home, End and the page keys go to another row, Left and Right to another column, with Ctrl or Command to
    /// the first or last one. Space selects the current row, Enter does what a tap on the cell does. At an end a key goes on to what is around
    /// the grid. See <see cref="IsExtendedSelectionEnabled"/> for the rest.
    /// </summary>
    protected override void OnKeyDown(SkUiKeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (!args.Handled && IsFocused)
            args.Handled = UseKey(args);
    }

    /// <summary>A key that a focused view in a cell leaves: one that moves goes on from that cell, and the grid has the focus again.</summary>
    internal bool UseKeyFromCell(int row, SkUiDataGridColumn column, SkUiKeyEventArgs args)
    {
        if (!IsMove(args.Key) || HasModifierToLeave(args) || FindDestination(row, column, args) is null)
            return false; // at an end the focus stays with the view
        SetCurrent(row, column);
        return Focus() && UseKey(args);
    }

    private static bool IsMove(SkUiKey key) => key is SkUiKey.Up or SkUiKey.Down or SkUiKey.Left or SkUiKey.Right or SkUiKey.Home or SkUiKey.End or SkUiKey.PageUp or SkUiKey.PageDown;

    /// <summary>Whether a key is a shortcut of the app or the system.</summary>
    private bool HasModifierToLeave(SkUiKeyEventArgs args) =>
        args.Modifiers.HasFlag(SkUiKeyModifiers.Alt) || (HasToggleModifier(args.Modifiers) && !ExtendsSelection && args.Key is not (SkUiKey.Left or SkUiKey.Right));

    private bool UseKey(SkUiKeyEventArgs args)
    {
        if (HasModifierToLeave(args))
            return false;
        if (ExtendsSelection && args.Key == SkUiKey.Character && HasToggleModifier(args.Modifiers) && char.ToLowerInvariant(args.Character) == 'a')
        {
            if (!args.IsRepeat)
                ChangeSelection(AllRowsAndSelection());
            return true;
        }
        if (!(IsMove(args.Key) || (args.Key is SkUiKey.Enter or SkUiKey.Space && TakesCellTaps) || (args.Key == SkUiKey.Insert && ExtendsSelection)))
            return false;
        if (CurrentCell is not { } cell)
        {
            // The first key shows where the next one starts.
            if (!ChooseCurrent())
                return false;
            ShowCurrent();
            return true;
        }
        switch (args.Key)
        {
            case SkUiKey.Enter:
                return args.IsRepeat ? TakesCellTaps : ExtendsSelection ? OpenCell(cell) : TapCell(cell.RowIndex, cell.Column);
            case SkUiKey.Space:
                return SelectByKey(args);
            case SkUiKey.Insert:
                return SelectAndGoOn();
            default:
                return Move(cell, args);
        }
    }

    /// <summary>Enter with an extended selection: a tap that selects nothing.</summary>
    private bool OpenCell(SkUiDataGridCell cell)
    {
        RaiseCellTapped(new SkUiDataGridCellEventArgs(cell, CenterOf(cell)));
        return true;
    }

    private bool SelectByKey(SkUiKeyEventArgs args)
    {
        if (SelectionMode == SkUiSelectionMode.None)
            return args.IsRepeat ? TakesCellTaps : TapCell(Current.Row, _currentColumn!);
        if (args.IsRepeat)
            return true;
        if (ExtendsSelection && args.Modifiers.HasFlag(SkUiKeyModifiers.Shift) && Anchor.IsSet && Anchor.Row != Current.Row)
            ExtendRange(Current.Row);
        else
            SelectRow(Current.Row, SelectionGesture.Tap);
        AnnounceCurrent();
        return true;
    }

    /// <summary>Insert: a held one takes row after row.</summary>
    private bool SelectAndGoOn()
    {
        SelectRow(Current.Row, SelectionGesture.Toggle);
        if (Current.IsSet && Current.Row < RowCount - 1) // its handlers can change the rows
        {
            SetAnchor(Current.Row + 1); // it goes along when a handler changes the rows
            MoveTo(Current.Row + 1, _currentColumn);
        }
        return true;
    }

    /// <summary>Where a key that moves goes from a cell; <c>null</c>: nowhere, as at an end.</summary>
    private (int Row, SkUiDataGridColumn Column)? FindDestination(int from, SkUiDataGridColumn fromColumn, SkUiKeyEventArgs args)
    {
        var columns = Body.Layout.Columns;
        var column = Array.IndexOf(columns, fromColumn);
        if (args.Key is SkUiKey.Left or SkUiKey.Right)
        {
            var isForward = args.Key == SkUiKey.Right != Body.Layout.IsRightToLeft;
            var next = HasToggleModifier(args.Modifiers) ? isForward ? columns.Length - 1 : 0 : Math.Clamp(column + (isForward ? 1 : -1), 0, columns.Length - 1);
            return next == column ? null : (from, columns[next]);
        }
        var row = Math.Clamp(args.Key switch
        {
            SkUiKey.Up => from - 1,
            SkUiKey.Down => from + 1,
            SkUiKey.Home => 0,
            SkUiKey.End => RowCount - 1,
            SkUiKey.PageUp => from - Body.RowsPerPage,
            _ => from + Body.RowsPerPage
        }, 0, RowCount - 1);
        return row == from ? null : (row, fromColumn);
    }

    private bool Move(in SkUiDataGridCell cell, SkUiKeyEventArgs args)
    {
        if (FindDestination(cell.RowIndex, cell.Column, args) is not var (row, column))
            return false;
        var extends = ExtendsSelection && row != cell.RowIndex && args.Modifiers.HasFlag(SkUiKeyModifiers.Shift);
        // The anchor is set first: it goes along when a handler of the move changes the rows.
        if (extends ? !Anchor.IsSet : ExtendsSelection && row != cell.RowIndex)
            SetAnchor(extends ? cell.RowIndex : row);
        var item = Body.Rows.ItemAt(row);
        MoveTo(row, column);
        if (extends && RowNow(row, item) is >= 0 and var end)
            ExtendRange(end);
        return true;
    }

    private void MoveTo(int row, SkUiDataGridColumn? column)
    {
        SetCurrent(row, column);
        ShowCurrent();
    }

    /// <summary>Scrolls the current cell into view, at once: a held key does not wait for an animation. And has a screen reader read it.</summary>
    private void ShowCurrent()
    {
        if (CurrentCell is not { } cell)
            return;
        _ = ScrollToAsync(cell.RowIndex, cell.Column, animated: false);
        AnnounceCurrent();
    }

    /// <summary>The focus stays on the grid while the cell moves, so a screen reader is told.</summary>
    private void AnnounceCurrent()
    {
        if (CurrentCell is not { } cell)
            return;
        var text = DescribeCell(cell.Column, cell.Column.HasText ? cell.Column.GetText(cell.Item) : string.Empty);
        if (IsSelected(cell.Item))
            text = string.IsNullOrWhiteSpace(text) ? SkUiStrings.Current.SelectedStateText : $"{text}, {SkUiStrings.Current.SelectedStateText}";
        SkUiAccessibility.Announce(this, text);
    }

    /// <summary>A cell as screen readers read it: with the name of its column.</summary>
    internal static string DescribeCell(SkUiDataGridColumn column, string text) =>
        string.IsNullOrWhiteSpace(column.Header) ? text : string.IsNullOrWhiteSpace(text) ? column.Header : $"{column.Header}, {text}";

    private void SetCurrent(int row, SkUiDataGridColumn? column)
    {
        Current.Set(row);
        _currentColumn = column;
        OnCurrentChanged();
    }

    /// <summary>With nothing current: the selected row, else the first one in full view, in the first column in view. Returns whether there is a cell.</summary>
    private bool ChooseCurrent()
    {
        var columns = Body.Layout.Columns;
        if (RowCount == 0 || columns.Length == 0)
            return false;
        var selected = SelectionMode switch
        {
            SkUiSelectionMode.None => null,
            SkUiSelectionMode.Multiple => _selection.Count > 0 ? _selection[^1] : null,
            _ => SelectedItem
        };
        var row = Current.IsSet ? Current.Row : selected is null ? -1 : GetRowIndex(selected);
        if (row < 0)
            row = Math.Clamp((int)Math.Ceiling(Body.Scroller.ScrollY / RowHeight - SkUiDataGridLayout.Tolerance), 0, RowCount - 1);
        SetCurrent(row, columns[Math.Max(0, Body.Layout.ColumnAtPoint(Body.Layout.IsRightToLeft ? Body.Scroller.ViewportSize.Width - 1 : 0))]);
        return true;
    }

    /// <summary>The current cell has gone elsewhere, or is another one.</summary>
    private void OnCurrentChanged()
    {
        UpdateRing();
        var cell = CurrentCell;
        if (Equals(cell?.Item, _reportedCell?.Item) && ReferenceEquals(cell?.Column, _reportedCell?.Column))
            return;
        _reportedCell = cell;
        OnPropertyChanged(nameof(CurrentCell));
        CurrentCellChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A column of the current cell that is no longer shown gives it to the one after, or before.</summary>
    private void KeepCurrentColumn()
    {
        if (_currentColumn is not { } column || IsShown(column))
            return;
        var before = Body.Layout.Columns; // as they were
        var index = Array.IndexOf(before, column);
        _currentColumn = index < 0 ? null : before.Skip(index).FirstOrDefault(IsShown) ?? before.Take(index).LastOrDefault(IsShown);
        OnCurrentChanged();

        bool IsShown(SkUiDataGridColumn other) => other.IsVisible && _attached.Contains(other);
    }

    /// <summary>The rows are in another order, or others show.</summary>
    internal void OnRowsChanged()
    {
        UpdateEmptyView();
        OnCurrentChanged();
        UpdateHover();
    }

    /// <summary>The app's items changed.</summary>
    internal void OnItemsChanged(IList? removed, bool isReset)
    {
        if (isReset)
            foreach (var place in Places)
                place.OnReset(RowCount);
        DropRemovedItems(removed, isReset);
        UpdateEmptyView();
        OnCurrentChanged();
        UpdateHover();
    }

    /// <summary>Puts the ring around the current cell, or around the rows while there is none to go to.</summary>
    private void UpdateRing()
    {
        if (!_isRingShown && !Body.HasRing)
            return;
        var column = _currentColumn is null ? -1 : Array.IndexOf(Body.Layout.Columns, _currentColumn);
        Body.Ring.Show(_isRingShown, Current.Row, column);
    }

    private sealed partial class Parts
    {
        private SkUiDataGridRing? _ring;

        public bool HasRing => _ring is not null;

        /// <summary>Created when a key is used first.</summary>
        public SkUiDataGridRing Ring
        {
            get
            {
                if (_ring is null)
                    AddOverlay(_ring = new SkUiDataGridRing(_grid, Layout, Look, Scroller), Root.Children.Count);
                return _ring;
            }
        }

        /// <summary>How many rows a page key goes: as many as show in full, in a grid as tall as its rows those the scroller around it shows.</summary>
        public int RowsPerPage
        {
            get
            {
                var height = Scroller.ViewportSize.Height;
                if (Scroller.ContentSize.Height <= height + SkUiDataGridLayout.Tolerance && FindScrollerAround() is { } scroller)
                    height = Math.Min(height, scroller.ViewportSize.Height);
                return Math.Max(1, (int)Math.Floor(height / _grid.RowHeight + SkUiDataGridLayout.Tolerance));
            }
        }
    }
}
