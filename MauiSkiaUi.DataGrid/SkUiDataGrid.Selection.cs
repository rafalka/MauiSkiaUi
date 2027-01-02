using System.Collections;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace MauiSkiaUi.DataGrid;

/// <content>Selected rows: which items are, and what the app reads and sets. How the user selects is in the gestures part.</content>
public partial class SkUiDataGrid
{
    private readonly HashSet<object> _selectedSet = []; // of a multiple selection, for the rows: SelectedItems can be any list
    private IReadOnlyList<object> _selection = [];      // the same in order, never changed in place
    private SkUiWeakListener<SkUiDataGrid>? _selectedItemsListener;
    private bool _isChangingSelection;

    /// <summary>Bindable property for <see cref="SelectionMode"/>.</summary>
    public static readonly BindableProperty SelectionModeProperty = BindableProperty.Create(nameof(SelectionMode), typeof(SkUiSelectionMode), BindableDeclaringType, SkUiSelectionMode.None,
        validateValue: static (_, value) => value is SkUiSelectionMode mode && Enum.IsDefined(mode), propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).OnSelectionModeChanged());

    /// <summary>Bindable property for <see cref="IsExtendedSelectionEnabled"/>.</summary>
    public static readonly BindableProperty IsExtendedSelectionEnabledProperty = BindableProperty.Create(nameof(IsExtendedSelectionEnabled), typeof(bool), BindableDeclaringType, false);

    /// <summary>Bindable property for <see cref="SelectedItem"/> (two-way by default).</summary>
    public static readonly BindableProperty SelectedItemProperty = BindableProperty.Create(nameof(SelectedItem), typeof(object), BindableDeclaringType, null, BindingMode.TwoWay,
        propertyChanged: static (view, before, after) => ((SkUiDataGrid)view).OnSelectedItemChanged(before, after));

    /// <summary>Bindable property for <see cref="SelectedItems"/>.</summary>
    public static readonly BindableProperty SelectedItemsProperty = BindableProperty.Create(nameof(SelectedItems), typeof(IList<object>), BindableDeclaringType, null,
        defaultValueCreator: static view =>
        {
            var items = new ObservableCollection<object>(); // a default raises no change: followed from here
            ((SkUiDataGrid)view).FollowSelectedItems(items);
            return items;
        },
        validateValue: static (_, value) => value is null or IList<object> { IsReadOnly: false }, // arrays are read-only ones
        coerceValue: static (_, value) => value ?? new ObservableCollection<object>(),
        propertyChanged: static (view, _, value) =>
        {
            ((SkUiDataGrid)view).FollowSelectedItems(value);
            ((SkUiDataGrid)view).ReadSelectedItems();
        });

    /// <summary>Bindable property for <see cref="SelectionChangedCommand"/>.</summary>
    public static readonly BindableProperty SelectionChangedCommandProperty = BindableProperty.Create(nameof(SelectionChangedCommand), typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="SelectionChangedCommandParameter"/>.</summary>
    public static readonly BindableProperty SelectionChangedCommandParameterProperty = BindableProperty.Create(nameof(SelectionChangedCommandParameter), typeof(object), BindableDeclaringType);

    /// <summary>
    /// How rows are selected, as in an <see cref="SkUiCollectionView"/>: not at all (the default), one with or without deselecting it by
    /// another tap, or several (<see cref="SelectedItems"/>). Another mode clears what it does not use.
    /// </summary>
    public SkUiSelectionMode SelectionMode { get => (SkUiSelectionMode)GetValue(SelectionModeProperty); set => SetValue(SelectionModeProperty, value); }

    /// <summary>
    /// Whether <see cref="SkUiSelectionMode.Multiple"/> selects as desktop apps do (default <c>false</c>): a click selects only its row,
    /// Ctrl+click (Command on Apple's) adds or removes one, and Shift+click selects the rows from the last one on, added to the others with
    /// Ctrl too. On the keyboard the arrows leave the selection alone; Space adds or removes the current row, Insert does and moves on, Shift
    /// with the keys that move takes the rows along, and Ctrl+A selects all. Ctrl and Shift clicks do not raise <see cref="CellTapped"/>.
    /// Touch still adds and removes with a tap.
    /// </summary>
    public bool IsExtendedSelectionEnabled { get => (bool)GetValue(IsExtendedSelectionEnabledProperty); set => SetValue(IsExtendedSelectionEnabledProperty, value); }

    /// <summary>
    /// The selected item of a single selection, or <c>null</c>. It is the item that is selected, not the row: it stays so when the rows are
    /// sorted, and while <see cref="Filter"/> hides it. One that leaves <see cref="ItemsSource"/> is not selected any more.
    /// </summary>
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }

    /// <summary>
    /// The selected items of a multiple selection. Change the list or set one of your own, which is followed when it is an
    /// <see cref="System.Collections.Specialized.INotifyCollectionChanged"/>; <c>null</c> sets a new empty one, and a read-only list, such as an array, is refused. Items stay in it as <see cref="SelectedItem"/> does.
    /// </summary>
    public IList<object> SelectedItems { get => (IList<object>)GetValue(SelectedItemsProperty); set => SetValue(SelectedItemsProperty, value); }

    /// <summary>Runs when the selection changed and it can, before <see cref="SelectionChanged"/>, with <see cref="SelectionChangedCommandParameter"/>.</summary>
    public ICommand? SelectionChangedCommand { get => (ICommand?)GetValue(SelectionChangedCommandProperty); set => SetValue(SelectionChangedCommandProperty, value); }

    /// <summary>The parameter of <see cref="SelectionChangedCommand"/>.</summary>
    public object? SelectionChangedCommandParameter { get => GetValue(SelectionChangedCommandParameterProperty); set => SetValue(SelectionChangedCommandParameterProperty, value); }

    /// <summary>The user is about to change the selection, and it can be canceled. Not raised when code does.</summary>
    public event EventHandler<SkUiSelectionChangingEventArgs>? SelectionChanging;

    /// <summary>The selection changed, whoever did it: once per change, also of many rows.</summary>
    public event EventHandler<SkUiSelectionChangedEventArgs>? SelectionChanged;

    /// <summary>Sets <see cref="SelectionMode"/>.</summary>
    public SkUiDataGrid SetSelectionMode(SkUiSelectionMode value) { SkUiDataGridBindable.ThrowIfNotDefined(value, nameof(value)); SelectionMode = value; return this; }

    /// <summary>Sets <see cref="IsExtendedSelectionEnabled"/>.</summary>
    public SkUiDataGrid SetIsExtendedSelectionEnabled(bool value) { IsExtendedSelectionEnabled = value; return this; }

    /// <summary>Sets <see cref="SelectedItem"/>.</summary>
    public SkUiDataGrid SetSelectedItem(object? value) { SelectedItem = value; return this; }

    /// <summary>Sets <see cref="SelectedItems"/>.</summary>
    /// <exception cref="ArgumentException">The list is read-only, as an array is.</exception>
    public SkUiDataGrid SetSelectedItems(IList<object> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.IsReadOnly)
            throw new ArgumentException("The grid writes what the user selects to the list: it cannot be read-only.", nameof(value));
        SelectedItems = value;
        return this;
    }

    /// <summary>Sets <see cref="SelectionChangedCommand"/> and its parameter.</summary>
    public SkUiDataGrid SetSelectionChangedCommand(ICommand? value, object? parameter = null) { SelectionChangedCommandParameter = parameter; SelectionChangedCommand = value; return this; }

    /// <summary>Selects every row with <see cref="SkUiSelectionMode.Multiple"/>, as one change. Selected items that <see cref="Filter"/> hides stay selected.</summary>
    public void SelectAll()
    {
        if (SelectionMode == SkUiSelectionMode.Multiple)
            Select(AllRowsAndSelection());
    }

    /// <summary>Selects nothing any more, as one change.</summary>
    public void ClearSelection()
    {
        if (SelectionMode == SkUiSelectionMode.Multiple)
            Select([]);
        else
            WriteSelectedItem(null);
    }

    /// <summary>Selects other items instead, as one change, with <see cref="SkUiSelectionMode.Multiple"/>; <c>null</c>: none.</summary>
    public void UpdateSelectedItems(IEnumerable<object>? items)
    {
        if (SelectionMode == SkUiSelectionMode.Multiple)
            Select(items is null ? [] : [.. items.Distinct()]);
    }

    /// <summary>Whether a row of the item shows that it is selected.</summary>
    internal bool IsSelected(object? item) => item is not null && SelectionMode switch
    {
        SkUiSelectionMode.None => false,
        SkUiSelectionMode.Multiple => _selectedSet.Contains(item),
        _ => Equals(item, SelectedItem)
    };

    private void OnSelectionModeChanged()
    {
        if (SelectionMode is SkUiSelectionMode.None or SkUiSelectionMode.Multiple)
            WriteSelectedItem(null);
        if (SelectionMode != SkUiSelectionMode.Multiple && _selection.Count > 0)
            Select([]);
        UpdateGestures();
        Body.Rows.UpdateSelection();
    }

    private void OnSelectedItemChanged(object? before, object? after)
    {
        Body.Rows.UpdateSelection();
        RaiseSelectionChanged(new SkUiSelectionChangedEventArgs(before, after));
    }

    private void RaiseSelectionChanged(SkUiSelectionChangedEventArgs args)
    {
        if (SelectionChangedCommand is { } command && command.CanExecute(SelectionChangedCommandParameter))
            command.Execute(SelectionChangedCommandParameter);
        SelectionChanged?.Invoke(this, args);
    }

    /// <summary>Writes what the user or the items did, as the controls of SkiaUi.Maui do: without cutting off a one-way binding.</summary>
    private void WriteSelectedItem(object? item)
    {
        if (!Equals(SelectedItem, item))
            SetValueFromRenderer(SelectedItemProperty, item);
    }

    private void FollowSelectedItems(object? items) =>
        (_selectedItemsListener ??= new SkUiWeakListener<SkUiDataGrid>(this, static (grid, change) =>
        {
            if (change.Kind == SkUiChangeKind.Collection)
                grid.ReadSelectedItems();
        })).Listen(items);

    /// <summary>Takes over what is in <see cref="SelectedItems"/> now.</summary>
    private void ReadSelectedItems()
    {
        if (_isChangingSelection)
            return;
        var before = _selection;
        object[] after = [.. SelectedItems];
        if (before.SequenceEqual(after))
            return;
        _selection = after;
        _selectedSet.Clear();
        _selectedSet.UnionWith(after);
        Body.Rows.UpdateSelection();
        RaiseSelectionChanged(new SkUiSelectionChangedEventArgs(before, after));
    }

    /// <summary>Has these items in <see cref="SelectedItems"/>, as one change.</summary>
    private void Select(IReadOnlyList<object> items)
    {
        var selected = SelectedItems;
        _isChangingSelection = true;
        try
        {
            selected.Clear();
            foreach (var item in items)
                selected.Add(item);
        }
        finally
        {
            _isChangingSelection = false;
        }
        ReadSelectedItems();
    }

    /// <summary>The items of all rows, then the selected ones that have none.</summary>
    private List<object> AllRowsAndSelection()
    {
        var all = RowCount == 0 ? [] : RowsBetween(0, RowCount - 1);
        var shown = new HashSet<object>(all);
        all.AddRange(_selection.Where(item => !shown.Contains(item)));
        return all;
    }

    /// <summary>The source changed: items that left it are not selected any more. Those without a row, as the filter hides them, still are.</summary>
    private void DropRemovedItems(IList? removed, bool isReset)
    {
        if (SelectedItem is { } selected && IsGone(selected))
            WriteSelectedItem(null);
        if (_selection.Count == 0)
            return;
        if (!isReset)
        {
            if (removed is not null && removed.Cast<object?>().Any(item => item is not null && _selectedSet.Contains(item)))
                Keep(item => !IsGone(item));
            return;
        }
        var all = new HashSet<object>(Body.Rows.SourceItems.OfType<object>()); // one pass, however many are selected
        Keep(all.Contains);

        bool IsGone(object item) => (isReset || (removed is not null && removed.Contains(item))) && !Body.Rows.HasItem(item);

        void Keep(Func<object, bool> isThere)
        {
            object[] kept = [.. _selection.Where(isThere)];
            if (kept.Length < _selection.Count)
                Select(kept);
        }
    }
}
