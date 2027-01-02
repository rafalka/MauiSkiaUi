namespace MauiSkiaUi.DataGrid;

/// <content>Sorting and filtering, which change the order of the rows and never the app's list.</content>
public partial class SkUiDataGrid
{
    private static readonly IReadOnlyList<SkUiDataGridSortDescription> Unsorted = [];
    private SkUiTapGestureRecognizer? _headerTap;

    /// <summary>Bindable property for <see cref="SortMode"/>.</summary>
    public static readonly BindableProperty SortModeProperty = BindableProperty.Create(nameof(SortMode), typeof(SkUiDataGridSortMode), BindableDeclaringType, SkUiDataGridSortMode.Single,
        validateValue: static (_, value) => value is SkUiDataGridSortMode mode && Enum.IsDefined(mode), propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnSortModeChanged());

    /// <summary>Bindable property for <see cref="SortsItems"/>.</summary>
    public static readonly BindableProperty SortsItemsProperty = BindableProperty.Create(nameof(SortsItems), typeof(bool), BindableDeclaringType, true,
        propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).ApplySorts());

    /// <summary>What a tap on a header does (default: it sorts by that column alone). A column can opt out with <see cref="SkUiDataGridColumn.CanSort"/>.</summary>
    public SkUiDataGridSortMode SortMode { get => (SkUiDataGridSortMode)GetValue(SortModeProperty); set => SetValue(SortModeProperty, value); }

    /// <summary>
    /// Whether the grid orders its rows by <see cref="SortDescriptions"/> (the default). <c>false</c> for items that come sorted, from a
    /// server say: the headers still show and change the sort, and <see cref="SortChanged"/> tells to get the items in that order.
    /// </summary>
    public bool SortsItems { get => (bool)GetValue(SortsItemsProperty); set => SetValue(SortsItemsProperty, value); }

    /// <summary>
    /// The columns the rows are sorted by, the first one first; empty: the rows are in the order of the items. Equal rows keep that order.
    /// A new item goes to its place. One whose value changes stays where it is until the next sort (<see cref="Refresh"/>). A column that
    /// leaves the grid leaves the list.
    /// </summary>
    /// <exception cref="ArgumentException">A column is in the list twice or is not one of the grid's, or an entry is <c>null</c>.</exception>
    public IReadOnlyList<SkUiDataGridSortDescription> SortDescriptions
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SkUiDataGridSortDescription[] sorts = [.. value];
            if (sorts.Any(static sort => sort?.Column is null) || sorts.DistinctBy(static sort => sort.Column).Count() != sorts.Length)
                throw new ArgumentException("Sort by columns, by each once.", nameof(value));
            foreach (var sort in sorts)
                ThrowIfNotOwn(sort.Column, nameof(value));
            if (sorts.SequenceEqual(field))
                return;
            OnPropertyChanging();
            foreach (var sort in field)
                if (!sorts.Any(other => ReferenceEquals(other.Column, sort.Column)))
                    sort.Column.SortDirection = SkUiDataGridSortDirection.None;
            field = Array.AsReadOnly(sorts);
            foreach (var sort in sorts)
                sort.Column.SortDirection = sort.IsDescending ? SkUiDataGridSortDirection.Descending : SkUiDataGridSortDirection.Ascending;
            ApplySorts();
            Body.Header.Update(rebind: true); // the arrows
            OnPropertyChanged();
            SortChanged?.Invoke(this, EventArgs.Empty);
        }
    } = Unsorted;

    /// <summary>
    /// Which items have a row; <c>null</c>: all. Asked when an item comes in; call <see cref="Refresh"/> when what it reads has changed,
    /// such as a text to search for or the items themselves.
    /// </summary>
    public Func<object, bool>? Filter
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
                return;
            OnPropertyChanging();
            field = value;
            Body.Rows.SetFilter(value);
            OnPropertyChanged();
        }
    }

    /// <summary>A tap on a header is about to sort. Not raised when code sets <see cref="SortDescriptions"/>.</summary>
    public event EventHandler<SkUiDataGridSortingEventArgs>? Sorting;

    /// <summary><see cref="SortDescriptions"/> changed, by a tap or by code.</summary>
    public event EventHandler? SortChanged;

    /// <summary>How many rows there are: the items that <see cref="Filter"/> lets through.</summary>
    public int RowCount => Body.Rows.ItemCount;

    /// <summary>The item a row shows. Row indexes count sorted and filtered rows, not the items of the app's list.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public object? GetRowItem(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, RowCount);
        return Body.Rows.ItemAt(rowIndex);
    }

    /// <summary>Sets <see cref="SortMode"/>.</summary>
    public SkUiDataGrid SetSortMode(SkUiDataGridSortMode value) { SkUiDataGridBindable.ThrowIfNotDefined(value, nameof(value)); SortMode = value; return this; }

    /// <summary>Sets <see cref="SortsItems"/>.</summary>
    public SkUiDataGrid SetSortsItems(bool value) { SortsItems = value; return this; }

    /// <summary>Sets <see cref="SortDescriptions"/>; without any, the rows are in the order of the items.</summary>
    public SkUiDataGrid SetSortDescriptions(params SkUiDataGridSortDescription[] value) { SortDescriptions = value; return this; }

    /// <summary>Sets <see cref="Filter"/>.</summary>
    public SkUiDataGrid SetFilter(Func<object, bool>? value) { Filter = value; return this; }

    /// <summary>Whether a tap on the column's header sorts.</summary>
    internal bool IsSortable(SkUiDataGridColumn column) => SortMode != SkUiDataGridSortMode.None && column.CanSort;

    private void ApplySorts() => Body.Rows.SetSorts(SortsItems ? [.. SortDescriptions] : []);

    private void OnSortModeChanged()
    {
        UpdateHeaderGestures();
        ForgetContentWidths(); // with or without room for an arrow
        OnColumnsChanged();
    }

    /// <summary>A column left the grid.</summary>
    private void RemoveSort(SkUiDataGridColumn column)
    {
        if (SortDescriptions.Any(sort => ReferenceEquals(sort.Column, column)))
            SortDescriptions = [.. SortDescriptions.Where(sort => !ReferenceEquals(sort.Column, column))];
    }

    /// <summary>The values of a column are read or compared another way.</summary>
    private void OnSortKeysChanged(SkUiDataGridColumn column)
    {
        if (SortsItems && SortDescriptions.Any(sort => ReferenceEquals(sort.Column, column)))
            Body.Rows.RefreshItems();
    }

    private void UpdateHeaderGestures()
    {
        Needs(_headerTap, SortMode != SkUiDataGridSortMode.None, Body.HeaderHost.Gestures, CreateHeaderTap, out _headerTap);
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
        if (index < 0 || position.Y < Body.Header.TopOf(index)) // on a group's header
            return;
        if (IsSortable(Body.Layout.Columns[index]))
            SortBy(Body.Layout.Columns[index]);
    }

    /// <summary>What a tap on the column's header does.</summary>
    internal void SortBy(SkUiDataGridColumn column)
    {
        var direction = column.SortDirection switch
        {
            SkUiDataGridSortDirection.None => SkUiDataGridSortDirection.Ascending,
            SkUiDataGridSortDirection.Ascending => SkUiDataGridSortDirection.Descending,
            _ => SkUiDataGridSortDirection.None
        };
        var args = new SkUiDataGridSortingEventArgs(column, direction);
        Sorting?.Invoke(this, args);
        if (args.Cancel || !_attached.Contains(column)) // a handler can make the columns anew
            return;
        var sort = direction == SkUiDataGridSortDirection.None ? null : new SkUiDataGridSortDescription(column, direction == SkUiDataGridSortDirection.Descending);
        if (SortMode != SkUiDataGridSortMode.Multiple)
            SortDescriptions = sort is null ? [] : [sort];
        else if (sort is not null && SortDescriptions.Any(other => ReferenceEquals(other.Column, column)))
            SortDescriptions = [.. SortDescriptions.Select(other => ReferenceEquals(other.Column, column) ? sort : other)];
        else
            SortDescriptions = [.. SortDescriptions.Where(other => !ReferenceEquals(other.Column, column)), .. sort is null ? Unsorted : [sort]];
    }
}
