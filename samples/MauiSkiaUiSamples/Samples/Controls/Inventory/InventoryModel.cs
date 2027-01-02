using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;

namespace MauiSkiaUiSamples.Samples.Controls.Inventory;

public enum StockStatus
{
    InStock,
    Low,
    Out
}

/// <summary>A row of the grid. What changes while it shows raises <see cref="PropertyChanged"/>: the grid updates its cells.</summary>
public sealed class Product : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs AllChanged = new(null);

    private int _inStock;

    public required string Sku { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Supplier { get; init; }

    /// <summary>At this many or fewer the product is low.</summary>
    public int LowLevel { get; init; }

    public decimal Cost { get; init; }
    public decimal Price { get; init; }

    /// <summary>What is left of the price after the cost, in percent.</summary>
    public int Margin => (int)Math.Round((Price - Cost) / Price * 100);

    public int InStock { get => _inStock; init => _inStock = value; }

    /// <summary>How many the customer's order has.</summary>
    public int Ordered { get; private set; }

    /// <summary>Nothing is ordered that is not there.</summary>
    public bool CanOrder => InStock > 0;

    public StockStatus Status => InStock == 0 ? StockStatus.Out : InStock <= LowLevel ? StockStatus.Low : StockStatus.InStock;

    public string StatusText => Status switch
    {
        StockStatus.Out => "Out of stock",
        StockStatus.Low => "Low",
        _ => "In stock"
    };

    /// <summary>How full the shelf is, in percent: three times the low level fills it.</summary>
    public int Level => Math.Min(100, 100 * InStock / (3 * LowLevel));

    /// <summary><see cref="Level"/> from 0 to 1, as a progress bar takes it.</summary>
    public double LevelShare => Level / 100.0;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Moves one from the stock to the order; <c>false</c> when none is left.</summary>
    public bool Order()
    {
        if (!CanOrder)
            return false;
        _inStock--;
        Ordered++;
        PropertyChanged?.Invoke(this, AllChanged); // once: the level, the status and the button change with them
        return true;
    }
}

/// <summary>
/// The inventory screen: the products, a filter per column (ColumnFilters.cs), which groups of columns show, the selected
/// products and the order. It knows nothing of the grid: the page asks <see cref="Matches"/> for each item, again after every
/// <see cref="FilterChanged"/>.
/// </summary>
public sealed class InventoryModel : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs CountTextChanged = new(nameof(CountText));
    private static readonly PropertyChangedEventArgs HasFiltersChanged = new(nameof(HasFilters));
    private static readonly PropertyChangedEventArgs ShowsDetailsChanged = new(nameof(ShowsDetails));
    private static readonly PropertyChangedEventArgs ShowsStockChanged = new(nameof(ShowsStock));
    private static readonly PropertyChangedEventArgs ShowsPricesChanged = new(nameof(ShowsPrices));
    private static readonly PropertyChangedEventArgs SelectionTextChanged = new(nameof(SelectionText));
    private static readonly PropertyChangedEventArgs HasSelectionChanged = new(nameof(HasSelection));
    private static readonly PropertyChangedEventArgs MessageChanged = new(nameof(Message));

    private readonly ColumnFilter[] _filters;
    private readonly Command _orderSelected;
    private bool _isClearing;

    public InventoryModel()
    {
        Products = CreateProducts();
        NameFilter = new ValueFilter(Products, static product => product.Name);
        CategoryFilter = new ValueFilter(Products, static product => product.Category);
        SupplierFilter = new ValueFilter(Products, static product => product.Supplier);
        UnitsFilter = new RangeFilter(Products, static product => product.InStock);
        LevelFilter = new RangeFilter(Products, static product => product.Level);
        StatusFilter = new ValueFilter(Products, static product => product.StatusText);
        CostFilter = new RangeFilter(Products, static product => product.Cost);
        PriceFilter = new RangeFilter(Products, static product => product.Price);
        MarginFilter = new RangeFilter(Products, static product => product.Margin);
        OrderedFilter = new RangeFilter(Products, static product => product.Ordered);
        _filters = [NameFilter, CategoryFilter, SupplierFilter, UnitsFilter, LevelFilter, StatusFilter, CostFilter, PriceFilter, MarginFilter, OrderedFilter];
        foreach (var filter in _filters)
            filter.Changed += (_, _) => OnFilterChanged();

        ClearFiltersCommand = new Command(ClearFilters);
        ClearSelectionCommand = new Command(Selected.Clear);
        OrderCommand = new Command<Product>(product => Order([product]));
        _orderSelected = new Command(() => Order([.. Selected.Cast<Product>()]), () => Selected.Cast<Product>().Any(static product => product.CanOrder));
        Selected.CollectionChanged += (_, _) => OnSelectionChanged();
        UpdateCount();
    }

    public IReadOnlyList<Product> Products { get; }

    public ColumnFilter NameFilter { get; }
    public ColumnFilter CategoryFilter { get; }
    public ColumnFilter SupplierFilter { get; }
    public ColumnFilter UnitsFilter { get; }
    public ColumnFilter LevelFilter { get; }
    public ColumnFilter StatusFilter { get; }
    public ColumnFilter CostFilter { get; }
    public ColumnFilter PriceFilter { get; }
    public ColumnFilter MarginFilter { get; }
    public ColumnFilter OrderedFilter { get; }

    public bool HasFilters => _filters.Any(static filter => filter.IsActive);

    public string CountText { get; private set => Set(ref field, value, CountTextChanged); } = "";

    /// <summary>The columns of a group hide and show together: their <c>IsVisible</c> is bound to one of these.</summary>
    public bool ShowsDetails { get; set => Set(ref field, value, ShowsDetailsChanged); } = true;

    public bool ShowsStock { get; set => Set(ref field, value, ShowsStockChanged); } = true;

    public bool ShowsPrices { get; set => Set(ref field, value, ShowsPricesChanged); } = true;

    /// <summary>The selected products: the grid adds and removes them, and follows what changes here.</summary>
    public ObservableCollection<object> Selected { get; } = [];

    public bool HasSelection => Selected.Count > 0;

    public string SelectionText => $"{Selected.Count} selected, {Selected.Cast<Product>().Sum(static product => product.Price):N2} together";

    /// <summary>What happened last.</summary>
    public string Message { get; set => Set(ref field, value, MessageChanged); } = "Tap a header to sort, hold it to filter. Tap rows to select.";

    public ICommand ClearFiltersCommand { get; }

    public ICommand ClearSelectionCommand { get; }

    /// <summary>Orders one of the product that is its parameter (the button in a cell).</summary>
    public ICommand OrderCommand { get; }

    /// <summary>Orders one of every selected product that is in stock.</summary>
    public ICommand OrderSelectedCommand => _orderSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary><see cref="Matches"/> may answer differently now.</summary>
    public event EventHandler? FilterChanged;

    /// <summary>A product shows when it passes the filters of all columns.</summary>
    public bool Matches(Product product) => _filters.All(filter => filter.Matches(product));

    /// <summary>Counts again. An order can change what the filters match, but its rows stay until the grid asks for them again: after a filter, or a sort.</summary>
    public void UpdateCount() => CountText = $"{Products.Count(Matches)} of {Products.Count} products";

    private void Order(Product[] products)
    {
        var ordered = products.Where(static product => product.Order()).ToList();
        var missing = products.Length - ordered.Count;
        Message = ordered switch
        {
            [] => "Out of stock: nothing ordered",
            [var product] => $"Ordered 1 {product.Name}, {product.InStock} left",
            _ => $"Ordered 1 each of {ordered.Count} products"
        } + (ordered.Count > 0 && missing > 0 ? $"; {missing} out of stock" : "");
        _orderSelected.ChangeCanExecute();
    }

    private void ClearFilters()
    {
        _isClearing = true;
        foreach (var filter in _filters)
            filter.Clear();
        _isClearing = false;
        OnFilterChanged();
    }

    private void OnFilterChanged()
    {
        if (_isClearing)
            return; // once, after the last
        UpdateCount();
        PropertyChanged?.Invoke(this, HasFiltersChanged);
        FilterChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSelectionChanged()
    {
        PropertyChanged?.Invoke(this, SelectionTextChanged);
        PropertyChanged?.Invoke(this, HasSelectionChanged);
        _orderSelected.ChangeCanExecute();
    }

    private void Set<T>(ref T field, T value, PropertyChangedEventArgs changed)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, changed);
    }

    /// <summary>An outdoor shop's articles, the same in every run.</summary>
    private static List<Product> CreateProducts()
    {
        (string Category, string[] Kinds)[] categories =
        [
            ("Tents", ["Tent 2P", "Tent 4P", "Tarp", "Bivvy"]),
            ("Backpacks", ["Daypack 20 l", "Pack 45 l", "Pack 65 l", "Rain cover"]),
            ("Footwear", ["Hiking boots", "Trail shoes", "Sandals", "Gaiters"]),
            ("Cooking", ["Gas stove", "Pot set", "Mug", "Water filter"]),
            ("Lighting", ["Headlamp", "Lantern", "Power bank", "String lights"])
        ];
        string[] lines = ["Summit", "Trail", "Alpine", "River", "Nomad", "Polar", "Canyon", "Meadow", "Ridge", "Harbor"];
        string[] suppliers = ["Nordic Gear", "Peak Supply", "Outland Trading", "Blue Mountain"];
        List<Product> products = [];
        foreach (var line in lines)
            foreach (var (category, kinds) in categories)
                foreach (var kind in kinds)
                {
                    var number = products.Count;
                    var lowLevel = 10 + number * 7 % 30;
                    var cost = 9.5m + number * 53 % 180;
                    products.Add(new Product
                    {
                        Sku = $"{category[..2].ToUpperInvariant()}-{1001 + number}",
                        Name = $"{line} {kind}",
                        Category = category,
                        Supplier = suppliers[(number * 3 + number / 7) % suppliers.Length],
                        LowLevel = lowLevel,
                        InStock = number % 11 == 4 ? 0 : number % 7 == 1 ? 1 + number * 13 % lowLevel : lowLevel + 1 + number * 37 % 90,
                        Cost = cost,
                        Price = Math.Ceiling(cost * (1.08m + number * 17 % 80 / 100m)) - 0.05m
                    });
                }
        return products;
    }
}
