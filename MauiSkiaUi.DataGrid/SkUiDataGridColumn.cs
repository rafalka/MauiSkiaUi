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

    /// <summary>Bindable property for <see cref="Width"/>.</summary>
    public static readonly BindableProperty WidthProperty = BindableProperty.Create(nameof(Width), typeof(double), BindableDeclaringType, 120d,
        validateValue: static (_, value) => SkUiDataGridBindable.IsSize(value));

    /// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
    public static readonly BindableProperty IsVisibleProperty = BindableProperty.Create(nameof(IsVisible), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="Format"/>.</summary>
    public static readonly BindableProperty FormatProperty = BindableProperty.Create(nameof(Format), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
    public static readonly BindableProperty HorizontalTextAlignmentProperty = BindableProperty.Create(nameof(HorizontalTextAlignment), typeof(TextAlignment),
        BindableDeclaringType, TextAlignment.Start, validateValue: static (_, value) => value is TextAlignment alignment && Enum.IsDefined(alignment));

    /// <summary>The text of the header cell.</summary>
    public string? Header { get => (string?)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    /// <summary>The width in DIPs (default 120).</summary>
    public double Width { get => (double)GetValue(WidthProperty); set => SetValue(WidthProperty, value); }

    /// <summary>Whether the grid shows the column. A hidden one does not count for <see cref="SkUiDataGrid.FrozenColumnCount"/>.</summary>
    public bool IsVisible { get => (bool)GetValue(IsVisibleProperty); set => SetValue(IsVisibleProperty, value); }

    /// <summary>The .NET format of the values, in the current culture: <c>N2</c> for numbers, <c>d</c> for dates. Values that take no format ignore it.</summary>
    public string? Format { get => (string?)GetValue(FormatProperty); set => SetValue(FormatProperty, value); }

    /// <summary>Where the texts of the cells and the header stand in the column.</summary>
    public TextAlignment HorizontalTextAlignment { get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty); set => SetValue(HorizontalTextAlignmentProperty, value); }

    /// <summary>Reads the value of a cell from the row's item.</summary>
    public Func<object, object?>? Value { get; set => SetReader(ref field, value); }

    /// <summary>The binding that gives the value of a cell, evaluated on the row's item, e.g. <c>{Binding Name}</c>.</summary>
    public BindingBase? Binding
    {
        get;
        set
        {
            _probe?.Release(); // it has the old binding
            _probe = null;
            SetReader(ref field, value);
        }
    }

    /// <summary>Sets <see cref="Header"/>.</summary>
    public SkUiDataGridColumn SetHeader(string? value) { Header = value; return this; }

    /// <summary>Sets <see cref="Width"/>.</summary>
    public SkUiDataGridColumn SetWidth(double value) { SkUiDataGridBindable.ThrowIfNotSize(value, nameof(value)); Width = value; return this; }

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

    /// <summary>The text of this column's cell for <paramref name="item"/>.</summary>
    internal string GetText(object? item)
    {
        if (item is null)
            return string.Empty;
        var value = Value is { } read ? read(item) : Binding is { } binding ? (_probe ??= new SkUiDataGridProbe(binding)).Read(item) : item;
        return value switch
        {
            null => string.Empty,
            string text => text,
            IFormattable formattable => formattable.ToString(Format, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    /// <summary>Lets go of the item read last.</summary>
    internal void ForgetItem() => _probe?.Forget();

    private void SetReader<T>(ref T? storage, T? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null) where T : class
    {
        if (ReferenceEquals(storage, value))
            return;
        storage = value;
        OnPropertyChanged(name);
    }
}

/// <summary>Evaluates a column's binding for one item at a time, its binding context.</summary>
internal sealed class SkUiDataGridProbe : BindableObject
{
    private static readonly BindableProperty ValueProperty = BindableProperty.CreateAttached("CellValue", typeof(object), typeof(SkUiDataGridProbe), null);

    public SkUiDataGridProbe(BindingBase binding) => SetBinding(ValueProperty, binding);

    public object? Read(object item)
    {
        // The same item again is read again: it changed, and not every item says so to the binding first.
        if (ReferenceEquals(BindingContext, item))
            BindingContext = null;
        BindingContext = item;
        return GetValue(ValueProperty);
    }

    public void Forget() => BindingContext = null;

    public void Release()
    {
        RemoveBinding(ValueProperty);
        BindingContext = null;
    }
}
