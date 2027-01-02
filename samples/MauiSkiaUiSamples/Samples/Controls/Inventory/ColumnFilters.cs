using System.ComponentModel;
using System.Windows.Input;
using MauiSkiaUi.DataGrid;

namespace MauiSkiaUiSamples.Samples.Controls.Inventory;

/// <summary>The filter of a column, as it is applied. The popup (<see cref="ColumnMenuModel"/>) edits a copy of its values.</summary>
public abstract class ColumnFilter : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs IsActiveChanged = new(nameof(IsActive));

    /// <summary>Whether it can hide a row: the header shows an icon then.</summary>
    public abstract bool IsActive { get; }

    public abstract bool Matches(Product product);

    public abstract void Clear();

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? Changed;

    protected void OnChanged()
    {
        PropertyChanged?.Invoke(this, IsActiveChanged);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>For texts: the values to show, out of all that the column has.</summary>
public sealed class ValueFilter(IReadOnlyList<Product> products, Func<Product, string> read) : ColumnFilter
{
    private HashSet<string>? _allowed;

    public override bool IsActive => _allowed is not null;

    /// <summary>What the column has now, sorted.</summary>
    public IEnumerable<string> Values => products.Select(read).Distinct().Order(StringComparer.CurrentCulture);

    public bool Allows(string value) => _allowed?.Contains(value) != false;

    public override bool Matches(Product product) => Allows(read(product));

    /// <param name="values">The values to show; <c>null</c>: all.</param>
    public void Set(IEnumerable<string>? values)
    {
        _allowed = values?.ToHashSet();
        OnChanged();
    }

    public override void Clear() => Set(null);
}

/// <summary>For numbers: from one to another, both included; <c>null</c> is no limit.</summary>
public sealed class RangeFilter(IReadOnlyList<Product> products, Func<Product, decimal> read) : ColumnFilter
{
    public decimal? From { get; private set; }

    public decimal? To { get; private set; }

    public override bool IsActive => From is not null || To is not null;

    public decimal Smallest => products.Min(read);

    public decimal Largest => products.Max(read);

    public override bool Matches(Product product) => !IsActive || (read(product) is var value && !(value < From) && !(value > To));

    public void Set(decimal? from, decimal? to)
    {
        (From, To) = from > to ? (to, from) : (from, to);
        OnChanged();
    }

    public override void Clear() => Set(null, null);
}

/// <summary>A column with a filter: its <c>HeaderTemplate</c> binds to it, and the popup opens for it.</summary>
public sealed class FilterColumn : SkUiDataGridColumn
{
    public static readonly BindableProperty FilterProperty = BindableProperty.Create(nameof(Filter), typeof(ColumnFilter), typeof(FilterColumn));

    public ColumnFilter? Filter { get => (ColumnFilter?)GetValue(FilterProperty); set => SetValue(FilterProperty, value); }
}

/// <summary>A value of a <see cref="ValueFilter"/> in the popup, with its check box.</summary>
public sealed class FilterChoice(string text, bool isChecked) : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs IsCheckedChanged = new(nameof(IsChecked));

    public string Text { get; } = text;

    public bool IsChecked
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            PropertyChanged?.Invoke(this, IsCheckedChanged);
        }
    } = isChecked;

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// The popup of a column: its sort and its filter, changed only by <see cref="ApplyCommand"/> or <see cref="ClearCommand"/>.
/// The filter is set here; the sort is the grid's, so the page sets it from <see cref="Sort"/>.
/// </summary>
public sealed class ColumnMenuModel : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs ChoicesChanged = new(nameof(Choices));

    private readonly ColumnFilter _filter;
    private readonly FilterChoice[] _choices = [];
    private readonly Command _apply;

    public ColumnMenuModel(ColumnFilter filter, SkUiDataGridSortDirection sort)
    {
        _filter = filter;
        SortIndex = (int)sort;
        _apply = new Command(Apply, () => !HasValues || Choices.Any(static choice => choice.IsChecked));
        ClearCommand = new Command(Clear);
        CheckAllCommand = new Command(() => CheckAll(true));
        CheckNoneCommand = new Command(() => CheckAll(false));
        switch (filter)
        {
            case ValueFilter values:
                _choices = [.. values.Values.Select(value => new FilterChoice(value, values.Allows(value)))];
                foreach (var choice in _choices)
                    choice.PropertyChanged += (_, _) => _apply.ChangeCanExecute();
                break;
            case RangeFilter range:
                (From, To) = (range.From, range.To);
                (Smallest, Largest) = ($"{range.Smallest}", $"{range.Largest}");
                break;
        }
        Choices = _choices;
    }

    /// <summary>The selected segment: not sorted, ascending, descending, in the order of <see cref="SkUiDataGridSortDirection"/>.</summary>
    public int SortIndex { get; set; }

    public SkUiDataGridSortDirection Sort => (SkUiDataGridSortDirection)SortIndex;

    public bool HasValues => _filter is ValueFilter;

    public bool HasRange => _filter is RangeFilter;

    /// <summary>The values that contain <see cref="SearchText"/>.</summary>
    public IReadOnlyList<FilterChoice> Choices { get; private set; } = [];

    public string SearchText
    {
        get;
        set
        {
            field = value ?? "";
            Choices = [.. _choices.Where(choice => choice.Text.Contains(field.Trim(), StringComparison.CurrentCultureIgnoreCase))];
            PropertyChanged?.Invoke(this, ChoicesChanged);
            _apply.ChangeCanExecute();
        }
    } = "";

    public decimal? From { get; set; }

    public decimal? To { get; set; }

    public string Smallest { get; } = "";

    public string Largest { get; } = "";

    /// <summary>Cannot run while nothing is checked: that would hide every row.</summary>
    public ICommand ApplyCommand => _apply;

    /// <summary>Removes the column's sort and filter.</summary>
    public ICommand ClearCommand { get; }

    public ICommand CheckAllCommand { get; }

    public ICommand CheckNoneCommand { get; }

    /// <summary>Applied or cleared: the popup can close.</summary>
    public event EventHandler? Done;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void CheckAll(bool isChecked)
    {
        foreach (var choice in Choices)
            choice.IsChecked = isChecked;
    }

    /// <summary>With a search, only what it found and is checked stays, as in a spreadsheet.</summary>
    private void Apply()
    {
        switch (_filter)
        {
            case ValueFilter values:
                var isAll = Choices.Count == _choices.Length && Choices.All(static choice => choice.IsChecked);
                values.Set(isAll ? null : Choices.Where(static choice => choice.IsChecked).Select(static choice => choice.Text));
                break;
            case RangeFilter range:
                range.Set(From, To);
                break;
        }
        Done?.Invoke(this, EventArgs.Empty);
    }

    private void Clear()
    {
        SortIndex = (int)SkUiDataGridSortDirection.None;
        _filter.Clear();
        Done?.Invoke(this, EventArgs.Empty);
    }
}
