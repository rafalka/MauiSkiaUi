using System.ComponentModel;
using MauiSkiaUi;
using MauiSkiaUi.DataGrid;

namespace MauiSkiaUiDemo;

/// <summary><see cref="SkUiDataGrid"/>: 10,000 orders in up to 60 columns, frozen columns, columns changed while shown, right to left.</summary>
public sealed class DataGridDemoPage : ComponentDemoPage
{
    private const int RowCount = 10_000;
    private const double DefaultHeight = 44;
    private const string ColumnWidths = "Column widths";
    private const string Fixed = "Fixed";
    private const string Auto = "Auto";
    private const string Star = "Star, 90 or more";
    private static readonly string[] Customers = ["Alpine Outfitters", "Blue Harbor", "City Bikes", "Delta Foods", "Evergreen Garden", "Fabrikam"];

    private readonly SkUiDataGrid _grid;
    private readonly List<Order> _orders = CreateOrders(RowCount);
    private string _widths = Fixed;

    public DataGridDemoPage() : base(nameof(SkUiDataGrid), new SkUiDataGrid(), widthRange: (160, 1200, 340), heightRange: (160, 900, 420), height: PreviewHeight.Fill)
    {
        _grid = (SkUiDataGrid)SkiaControl;
        SemanticProperties.SetDescription(_grid, "Orders");
        _grid.Background = Colors.White;
        _grid.ItemsSource = _orders;
        ShowColumns("20");
        _grid.FrozenColumnCount = 1;

        Choice(nameof(SkUiDataGrid.Columns), ["4", "20", "60"], "20", ShowColumns, () => _grid.Columns.Count.ToString());
        Choice(ColumnWidths, [Fixed, Auto, Star], Fixed, value => { _widths = value; ShowColumns(_grid.Columns.Count.ToString()); }, () => _widths);
        Number(nameof(SkUiDataGrid.FrozenColumnCount), 0, 3, 1, value => _grid.FrozenColumnCount = (int)value, () => _grid.FrozenColumnCount, whole: true);
        Number(nameof(SkUiDataGrid.RowHeight), 24, 80, DefaultHeight, value => _grid.RowHeight = value, () => _grid.RowHeight);
        Number(nameof(SkUiDataGrid.HeaderHeight), 24, 80, DefaultHeight, value => _grid.HeaderHeight = value, () => _grid.HeaderHeight);
        ActionButton("Change the totals", ChangeTotals);
        ActionButton("Hide or show the second column", () => _grid.Columns[1].IsVisible = !_grid.Columns[1].IsVisible);
    }

    /// <summary>A small grid for the gallery's card.</summary>
    public static SkUiDataGrid CreateSample() => AddOrderColumns(new SkUiDataGrid { Background = Colors.White, RowHeight = 30, HeaderHeight = 30, ItemsSource = CreateOrders(50), FrozenColumnCount = 1 });

    private static List<Order> CreateOrders(int count) => [.. Enumerable.Range(1, count).Select(static number => new Order(number))];

    private static SkUiDataGrid AddOrderColumns(SkUiDataGrid grid) => grid
        .AddColumn(new SkUiDataGridColumn { Header = "Order", Width = 84, Value = static item => ((Order)item).Number, Format = "D5" })
        .AddColumn(new SkUiDataGridColumn { Header = "Customer", Width = 150, Value = static item => ((Order)item).Customer })
        .AddColumn(new SkUiDataGridColumn { Header = "Date", Width = 110, Value = static item => ((Order)item).Date, Format = "d" })
        .AddColumn(new SkUiDataGridColumn { Header = "Total", Width = 110, Value = static item => ((Order)item).Total, Format = "N2", HorizontalTextAlignment = TextAlignment.End });

    private void ShowColumns(string count)
    {
        _grid.Columns.Clear();
        AddOrderColumns(_grid);
        for (var column = _grid.Columns.Count; column < int.Parse(count); column++)
        {
            var month = column - 3;
            _grid.AddColumn(new SkUiDataGridColumn
            {
                Header = $"Month {month}", Width = 90, Value = item => ((Order)item).Number * month % 997, Format = "N0", HorizontalTextAlignment = TextAlignment.End
            });
        }
        if (_widths == Fixed)
            return;
        foreach (var column in _grid.Columns)
        {
            column.Width = _widths == Auto ? GridLength.Auto : GridLength.Star;
            column.MinimumWidth = _widths == Auto ? 20 : 90;
        }
    }

    private void ChangeTotals()
    {
        foreach (var order in _orders)
            order.Total += 1;
    }

    private sealed class Order(int number) : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs TotalChanged = new(nameof(Total));

        public int Number { get; } = number;
        public string Customer { get; } = Customers[number % Customers.Length];
        public DateTime Date { get; } = new DateTime(2026, 1, 1).AddDays(number % 365);
        public decimal Total
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, TotalChanged);
            }
        } = number * 7919 % 100_000 / 100m;

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
