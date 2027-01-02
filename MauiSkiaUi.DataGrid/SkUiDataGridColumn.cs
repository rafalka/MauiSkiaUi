using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A column of a <see cref="SkUiDataGrid"/>: its header, its width, and how the text of a cell is read from a row's item. Bindable; its
/// binding context is the grid's. A column belongs to one grid.
/// </summary>
/// <remarks>
/// The value of a cell comes from <see cref="Value"/>, else <see cref="Binding"/>, else it is the item itself; <see cref="Format"/> makes
/// the text. A function is faster than a binding.
/// </remarks>
public class SkUiDataGridColumn : Element
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiDataGridBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiDataGridBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiDataGridColumn);

    private SkUiDataGridProbe? _probe;

    /// <summary>Bindable property for <see cref="Header"/>.</summary>
    public static readonly BindableProperty HeaderProperty = BindableProperty.Create(nameof(Header), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="HeaderGroup"/>.</summary>
    public static readonly BindableProperty HeaderGroupProperty = BindableProperty.Create(nameof(HeaderGroup), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="Width"/>.</summary>
    public static readonly BindableProperty WidthProperty = BindableProperty.Create(nameof(Width), typeof(GridLength), BindableDeclaringType, new GridLength(120),
        validateValue: static (_, value) => SkUiDataGridBindable.IsColumnWidth(value));

    /// <summary>Bindable property for <see cref="MinimumWidth"/>.</summary>
    public static readonly BindableProperty MinimumWidthProperty = BindableProperty.Create(nameof(MinimumWidth), typeof(double), BindableDeclaringType, 20d,
        validateValue: static (_, value) => SkUiDataGridBindable.IsMinimum(value));

    /// <summary>Bindable property for <see cref="MaximumWidth"/>.</summary>
    public static readonly BindableProperty MaximumWidthProperty = BindableProperty.Create(nameof(MaximumWidth), typeof(double), BindableDeclaringType, double.PositiveInfinity,
        validateValue: static (_, value) => SkUiDataGridBindable.IsMaximum(value));

    private static readonly BindablePropertyKey ActualWidthPropertyKey = BindableProperty.CreateReadOnly(nameof(ActualWidth), typeof(double), BindableDeclaringType, 0d);

    /// <summary>Bindable property for <see cref="ActualWidth"/>.</summary>
    public static readonly BindableProperty ActualWidthProperty = ActualWidthPropertyKey.BindableProperty;

    /// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
    public static readonly BindableProperty IsVisibleProperty = BindableProperty.Create(nameof(IsVisible), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="Format"/>.</summary>
    public static readonly BindableProperty FormatProperty = BindableProperty.Create(nameof(Format), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
    public static readonly BindableProperty HorizontalTextAlignmentProperty = BindableProperty.Create(nameof(HorizontalTextAlignment), typeof(TextAlignment),
        BindableDeclaringType, TextAlignment.Start, validateValue: static (_, value) => value is TextAlignment alignment && Enum.IsDefined(alignment));

    /// <summary>Bindable property for <see cref="CellTemplate"/>.</summary>
    public static readonly BindableProperty CellTemplateProperty = BindableProperty.Create(nameof(CellTemplate), typeof(DataTemplate), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="HeaderTemplate"/>.</summary>
    public static readonly BindableProperty HeaderTemplateProperty = BindableProperty.Create(nameof(HeaderTemplate), typeof(DataTemplate), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="CanSort"/>.</summary>
    public static readonly BindableProperty CanSortProperty = BindableProperty.Create(nameof(CanSort), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="CanResize"/>.</summary>
    public static readonly BindableProperty CanResizeProperty = BindableProperty.Create(nameof(CanResize), typeof(bool), BindableDeclaringType, true);

    private static readonly BindablePropertyKey SortDirectionPropertyKey = BindableProperty.CreateReadOnly(nameof(SortDirection), typeof(SkUiDataGridSortDirection), BindableDeclaringType, SkUiDataGridSortDirection.None,
        validateValue: static (_, value) => value is SkUiDataGridSortDirection direction && Enum.IsDefined(direction));

    /// <summary>Bindable property for <see cref="SortDirection"/>.</summary>
    public static readonly BindableProperty SortDirectionProperty = SortDirectionPropertyKey.BindableProperty;

    /// <summary>The text of the header cell.</summary>
    public string? Header { get => (string?)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    /// <summary>
    /// The text of a header over this column's and its neighbors': visible columns next to each other with the same text share one, which
    /// stays in view while they scroll by. <c>null</c>: none, and the column's own header is as tall as both. A group is frozen as a whole
    /// (<see cref="SkUiDataGrid.FrozenColumnCount"/>).
    /// </summary>
    public string? HeaderGroup { get => (string?)GetValue(HeaderGroupProperty); set => SetValue(HeaderGroupProperty, value); }

    /// <summary>
    /// The width, between <see cref="MinimumWidth"/> and <see cref="MaximumWidth"/>: DIPs (default 120), <c>Auto</c> or a share such as
    /// <c>*</c> or <c>2*</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>Auto</c> is as wide as the header and the cells of the first rows. A wider text that is scrolled into view later makes the
    /// column wider, once the scrolling has stopped; it never gets narrower by itself. Other items (<see cref="SkUiDataGrid.ItemsSource"/>)
    /// or another header, value or format measure it again.
    /// </para>
    /// <para>
    /// Shares divide what the other columns leave of the grid's width. When that is less than their minimum widths, the grid scrolls
    /// sideways. Where the grid itself may be as wide as it likes (in a horizontal stack), they are as wide as their content.
    /// </para>
    /// </remarks>
    public GridLength Width { get => (GridLength)GetValue(WidthProperty); set => SetValue(WidthProperty, value); }

    /// <summary>The smallest width in DIPs (default 20), whatever <see cref="Width"/> gives. It wins over a smaller <see cref="MaximumWidth"/>.</summary>
    public double MinimumWidth { get => (double)GetValue(MinimumWidthProperty); set => SetValue(MinimumWidthProperty, value); }

    /// <summary>The largest width in DIPs (default: no limit), whatever <see cref="Width"/> gives. Longer texts end in an ellipsis.</summary>
    public double MaximumWidth { get => (double)GetValue(MaximumWidthProperty); set => SetValue(MaximumWidthProperty, value); }

    /// <summary>The width the grid gives the column, in DIPs; 0 while it does not show it.</summary>
    public double ActualWidth { get => (double)GetValue(ActualWidthProperty); internal set => SetValue(ActualWidthPropertyKey, value); }

    /// <summary>The width the header and the cells seen so far need, when the column follows it; <see cref="double.NaN"/>: to be measured.</summary>
    internal double ContentWidth { get; private set; } = double.NaN;

    /// <summary>Whether the grid shows the column. A hidden one does not count for <see cref="SkUiDataGrid.FrozenColumnCount"/>.</summary>
    public bool IsVisible { get => (bool)GetValue(IsVisibleProperty); set => SetValue(IsVisibleProperty, value); }

    /// <summary>The .NET format of the values, in the current culture: <c>N2</c> for numbers, <c>d</c> for dates. Values that take no format ignore it.</summary>
    public string? Format { get => (string?)GetValue(FormatProperty); set => SetValue(FormatProperty, value); }

    /// <summary>Where the texts of the cells and the header stand in the column.</summary>
    public TextAlignment HorizontalTextAlignment { get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty); set => SetValue(HorizontalTextAlignmentProperty, value); }

    /// <summary>Reads the value of a cell from the row's item.</summary>
    public Func<object, object?>? Value { get; set => SetReader(ref field, value); }

    /// <summary>The binding that gives the value of a cell, evaluated on the row's item, e.g. <c>{Binding Name}</c>.</summary>
    public BindingBase? Binding { get; set => SetReader(ref field, value); }

    /// <summary>
    /// Creates what the cells show instead of a text: a drawn (<c>SkUi*</c>) view, bound to the row's item, that fills the cell and is cut
    /// off at its edges, unless it sets <see cref="SkUiView.ClipToBounds"/> itself. Views are reused for other items while scrolling. It
    /// can be a <see cref="DataTemplateSelector"/>; one that selects nothing leaves the cell empty. Texts are faster: use a template for
    /// what a text cannot show.
    /// </summary>
    public DataTemplate? CellTemplate { get => (DataTemplate?)GetValue(CellTemplateProperty); set => SetValue(CellTemplateProperty, value); }

    /// <summary>Creates what the header cell shows instead of <see cref="Header"/>: a drawn (<c>SkUi*</c>) view, bound to this column.</summary>
    public DataTemplate? HeaderTemplate { get => (DataTemplate?)GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }

    /// <summary>
    /// The style of a cell, from the row's item; <c>null</c>: as the row. Asked when the cell shows an item and when the item says it
    /// changed; call <see cref="SkUiDataGrid.Refresh"/> when anything else it reads changes. Keep it fast, as it runs while scrolling.
    /// </summary>
    public Func<object, SkUiDataGridCellStyle?>? CellStyle { get; set => SetReader(ref field, value); }

    /// <summary>Whether a tap on the header sorts by this column (default <c>true</c>), as <see cref="SkUiDataGrid.SortMode"/> says.</summary>
    public bool CanSort { get => (bool)GetValue(CanSortProperty); set => SetValue(CanSortProperty, value); }

    /// <summary>How the rows are sorted by this column (<see cref="SkUiDataGrid.SortDescriptions"/>). The header shows it by an arrow; a <see cref="HeaderTemplate"/> can bind to it.</summary>
    public SkUiDataGridSortDirection SortDirection { get => (SkUiDataGridSortDirection)GetValue(SortDirectionProperty); internal set => SetValue(SortDirectionPropertyKey, value); }

    /// <summary>
    /// Reads what the rows are sorted by from an item, where that is not the cell's value: a date behind a text, say. <c>null</c>: the
    /// value, without its <see cref="Format"/>, so numbers and dates are sorted as such.
    /// </summary>
    public Func<object, object?>? SortKey { get; set => SetReader(ref field, value); }

    /// <summary>
    /// Compares the keys; <c>null</c>: nothing comes first, numbers and dates go by value and texts in the current culture. It gets
    /// <c>null</c> for an item without a value.
    /// </summary>
    public IComparer<object?>? SortComparer { get; set => SetReader(ref field, value); }

    /// <summary>Whether the user can drag the edge of the header (default <c>true</c>), with <see cref="SkUiDataGrid.CanResizeColumns"/>.</summary>
    public bool CanResize { get => (bool)GetValue(CanResizeProperty); set => SetValue(CanResizeProperty, value); }

    /// <summary>Sets <see cref="CanSort"/>.</summary>
    public SkUiDataGridColumn SetCanSort(bool value) { CanSort = value; return this; }

    /// <summary>Sets <see cref="SortKey"/>.</summary>
    public SkUiDataGridColumn SetSortKey(Func<object, object?>? value) { SortKey = value; return this; }

    /// <summary>Sets <see cref="SortComparer"/>.</summary>
    public SkUiDataGridColumn SetSortComparer(IComparer<object?>? value) { SortComparer = value; return this; }

    /// <summary>Sets <see cref="CanResize"/>.</summary>
    public SkUiDataGridColumn SetCanResize(bool value) { CanResize = value; return this; }

    /// <summary>Sets <see cref="Header"/>.</summary>
    public SkUiDataGridColumn SetHeader(string? value) { Header = value; return this; }

    /// <summary>Sets <see cref="HeaderGroup"/>.</summary>
    public SkUiDataGridColumn SetHeaderGroup(string? value) { HeaderGroup = value; return this; }

    /// <summary>Sets <see cref="Width"/>.</summary>
    public SkUiDataGridColumn SetWidth(GridLength value) { SkUiDataGridBindable.ThrowIfNotColumnWidth(value, nameof(value)); Width = value; return this; }

    /// <summary>Sets <see cref="MinimumWidth"/>.</summary>
    public SkUiDataGridColumn SetMinimumWidth(double value) { SkUiDataGridBindable.ThrowIfNotMinimum(value, nameof(value)); MinimumWidth = value; return this; }

    /// <summary>Sets <see cref="MaximumWidth"/>.</summary>
    public SkUiDataGridColumn SetMaximumWidth(double value) { SkUiDataGridBindable.ThrowIfNotMaximum(value, nameof(value)); MaximumWidth = value; return this; }

    /// <summary>Sets <see cref="IsVisible"/>.</summary>
    public SkUiDataGridColumn SetIsVisible(bool value) { IsVisible = value; return this; }

    /// <summary>Sets <see cref="Format"/>.</summary>
    public SkUiDataGridColumn SetFormat(string? value) { Format = value; return this; }

    /// <summary>Sets <see cref="HorizontalTextAlignment"/>.</summary>
    public SkUiDataGridColumn SetHorizontalTextAlignment(TextAlignment value)
    {
        SkUiDataGridBindable.ThrowIfNotDefined(value, nameof(value));
        HorizontalTextAlignment = value;
        return this;
    }

    /// <summary>Sets <see cref="Value"/>.</summary>
    public SkUiDataGridColumn SetValue(Func<object, object?>? value) { Value = value; return this; }

    /// <summary>Sets <see cref="Binding"/>.</summary>
    public SkUiDataGridColumn SetBinding(BindingBase? value) { Binding = value; return this; }

    /// <summary>Sets <see cref="CellTemplate"/>.</summary>
    public SkUiDataGridColumn SetCellTemplate(DataTemplate? value) { CellTemplate = value; return this; }

    /// <summary>Sets <see cref="HeaderTemplate"/>.</summary>
    public SkUiDataGridColumn SetHeaderTemplate(DataTemplate? value) { HeaderTemplate = value; return this; }

    /// <summary>Sets <see cref="CellStyle"/>.</summary>
    public SkUiDataGridColumn SetCellStyle(Func<object, SkUiDataGridCellStyle?>? value) { CellStyle = value; return this; }

    /// <summary>A width within the column's limits.</summary>
    internal double Clamp(double width) => Math.Max(MinimumWidth, Math.Min(MaximumWidth, width));

    /// <summary>Takes the width a header or cell needs, in whole DIPs; returns whether it is the widest so far.</summary>
    internal bool TakeContentWidth(double width)
    {
        width = Math.Ceiling(width - SkUiDataGridLayout.Tolerance);
        if (width <= ContentWidth) // not for NaN
            return false;
        ContentWidth = width;
        return true;
    }

    /// <summary>The content is another: its width is measured again.</summary>
    internal void ForgetContentWidth() => ContentWidth = double.NaN;

    /// <summary>Whether <see cref="GetText"/> says something about the cell: under a template with no value it is only the item's <c>ToString</c>.</summary>
    internal bool HasText => CellTemplate is null || Value is not null || Binding is not null;

    /// <summary>The text of this column's cell for <paramref name="item"/>.</summary>
    internal string GetText(object? item)
    {
        if (item is null)
            return string.Empty;
        return ReadValue(item) switch
        {
            null => string.Empty,
            string text => text,
            IFormattable formattable => formattable.ToString(Format, CultureInfo.CurrentCulture),
            var value => value.ToString() ?? string.Empty
        };
    }

    private object? ReadValue(object item) => Value is { } read ? read(item) : Binding is { } binding ? (_probe ??= new SkUiDataGridProbe()).Read(binding, item) : item;

    /// <summary>What an item is sorted by.</summary>
    internal object? GetSortKey(object item) => SortKey is { } read ? read(item) : ReadValue(item);

    internal int CompareKeys(object? first, object? second) => SortComparer?.Compare(first, second) ?? SkUiDataGridKeys.Compare(first, second);

    private void SetReader<T>(ref T? storage, T? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null) where T : class
    {
        if (ReferenceEquals(storage, value))
            return;
        storage = value;
        OnPropertyChanged(name);
    }
}

/// <summary>
/// Evaluates a column's binding for one item at a time, its binding context. The binding is applied only while it is read, as
/// <see cref="SkUiDisplayBinding"/> does: several columns and grids can share one, such as one in app resources, which MAUI otherwise
/// refuses, and the last item is not kept alive.
/// </summary>
internal sealed class SkUiDataGridProbe : BindableObject
{
    private static readonly BindableProperty ValueProperty = BindableProperty.CreateAttached("CellValue", typeof(object), typeof(SkUiDataGridProbe), null);

    public object? Read(BindingBase binding, object item)
    {
        BindingContext = item;
        try
        {
            SetBinding(ValueProperty, binding);
            return GetValue(ValueProperty);
        }
        finally
        {
            RemoveBinding(ValueProperty);
            BindingContext = null;
        }
    }
}
