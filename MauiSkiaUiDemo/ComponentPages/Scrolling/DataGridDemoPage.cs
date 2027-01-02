using System.Collections.ObjectModel;
using System.ComponentModel;
using MauiSkiaUi;
using MauiSkiaUi.DataGrid;

namespace MauiSkiaUiDemo;

/// <summary><see cref="SkUiDataGrid"/>: 10,000 orders in up to 60 columns, frozen columns, headers over groups of columns, lines, styles from the data, templates, sorting, filters, columns resized by dragging, taps on cells, scrolling to one, rows selected by taps and keys, highlights under the mouse, more orders loaded at the end, an empty view, columns changed while shown, a grid as tall as its rows on a page, right to left.</summary>
public sealed class DataGridDemoPage : ComponentDemoPage
{
    private const int RowCount = 10_000;
    private const double DefaultHeight = 44;
    private const string ColumnWidths = "Column widths";
    private const string Fixed = "Fixed";
    private const string Auto = "Auto";
    private const string Star = "Star, 90 or more";
    private const string DataStyles = "Styles from the data";
    private const string Templates = "Templates";
    private const int TargetRow = 4999;
    private const int PageRowCount = 60;
    private const decimal HighTotal = 900;
    private const string AllOrders = "All";
    private const string FabrikamOrders = "Fabrikam";
    private const string HighTotals = "Totals of 900 and more";
    private const string NoOrders = "No order";
    private const string NoHighlight = "None";
    private const string HighlightRow = "Row";
    private const string HighlightColumn = "Column";
    private const string HighlightCell = "Cell";
    private const string HighlightAll = "All three";
    private const int LoadedCount = 500; // at a time
    private const int MaximumCount = RowCount + 4 * LoadedCount;
    private static readonly TimeSpan LoadTime = TimeSpan.FromSeconds(1);
    private static readonly SkUiDataGridCellStyle HighTotalStyle = new() { BackgroundColor = Color.FromArgb("#FFE3E0"), TextColor = Color.FromArgb("#B3261E"), FontAttributes = FontAttributes.Bold };
    private static readonly SkUiDataGridCellStyle FabrikamStyle = new() { BackgroundColor = Color.FromArgb("#E3F1FF") };
    private static readonly string[] Customers = ["Alpine Outfitters", "Blue Harbor", "City Bikes", "Delta Foods", "Evergreen Garden", "Fabrikam"];

    private readonly SkUiDataGrid _grid;
    private readonly ObservableCollection<Order> _orders = new(CreateOrders(RowCount));
    private readonly Command _loadMore;
    private string _widths = Fixed;
    private bool _hasDataStyles;
    private bool _hasTemplates;
    private bool _hasGroups;
    private string _filter = AllOrders;

    public DataGridDemoPage() : base(nameof(SkUiDataGrid), new SkUiDataGrid(), heightRange: (160, 900, 420), height: PreviewHeight.Fill)
    {
        _grid = (SkUiDataGrid)SkiaControl;
        SemanticProperties.SetDescription(_grid, "Orders");
        _grid.Background = Colors.White;
        _grid.ItemsSource = _orders;
        ShowColumns("20");
        _grid.FrozenColumnCount = 1;
        _grid.EmptyView = new SkUiLabel { Text = "No orders match the filter.", TextColor = Ink, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        _grid.LoadMoreCommand = _loadMore = new Command(() => _ = LoadMoreAsync(), () => _orders.Count < MaximumCount);

        Choice(nameof(SkUiDataGrid.Columns), ["4", "20", "60"], "20", ShowColumns, () => _grid.Columns.Count.ToString());
        Choice(ColumnWidths, [Fixed, Auto, Star], Fixed, value => { _widths = value; ShowColumns(_grid.Columns.Count.ToString()); }, () => _widths);
        Choice(nameof(SkUiDataGridStyle.GridLines), Enum.GetValues<SkUiDataGridLines>(), SkUiDataGridLines.Horizontal,
            value => _grid.GridStyle = _grid.GridStyle with { GridLines = value }, () => _grid.GridStyle.GridLines);
        Toggle(nameof(SkUiDataGridStyle.ShowsAlternateRows), false, value => _grid.GridStyle = _grid.GridStyle with { ShowsAlternateRows = value }, () => _grid.GridStyle.ShowsAlternateRows);
        Toggle(DataStyles, false, value => { _hasDataStyles = value; ApplyDataStyles(); }, () => _hasDataStyles);
        Toggle(Templates, false, value => { _hasTemplates = value; ApplyTemplates(); }, () => _hasTemplates);
        Toggle(nameof(SkUiDataGridColumn.HeaderGroup), false, value => { _hasGroups = value; ApplyGroups(); }, () => _hasGroups);
        Choice(nameof(SkUiDataGrid.SortMode), Enum.GetValues<SkUiDataGridSortMode>(), SkUiDataGridSortMode.Single, value => _grid.SortMode = value, () => _grid.SortMode);
        Choice(nameof(SkUiDataGrid.Filter), [AllOrders, FabrikamOrders, HighTotals, NoOrders], AllOrders, ApplyFilter, () => _filter);
        Choice(nameof(SkUiDataGrid.SelectionMode), Enum.GetValues<SkUiSelectionMode>(), SkUiSelectionMode.None, value => _grid.SelectionMode = value, () => _grid.SelectionMode);
        Toggle(nameof(SkUiDataGrid.IsExtendedSelectionEnabled), false, value => _grid.IsExtendedSelectionEnabled = value, () => _grid.IsExtendedSelectionEnabled);
        Choice(nameof(SkUiDataGrid.HoverHighlight), [NoHighlight, HighlightRow, HighlightColumn, HighlightCell, HighlightAll], NoHighlight, value => _grid.HoverHighlight = HighlightOf(value), () => NameOf(_grid.HoverHighlight));
        Choice(nameof(SkUiDataGrid.LoadMoreMode), Enum.GetValues<SkUiLoadMoreMode>(), SkUiLoadMoreMode.None, value => _grid.LoadMoreMode = value, () => _grid.LoadMoreMode);
        Toggle(nameof(SkUiDataGrid.CanResizeColumns), false, value => _grid.CanResizeColumns = value, () => _grid.CanResizeColumns);
        Number(nameof(SkUiDataGrid.FrozenColumnCount), 0, 3, 1, value => _grid.FrozenColumnCount = (int)value, () => _grid.FrozenColumnCount, whole: true);
        Number(nameof(SkUiDataGrid.RowHeight), 24, 80, DefaultHeight, value => _grid.RowHeight = value, () => _grid.RowHeight);
        Number(nameof(SkUiDataGrid.HeaderHeight), 24, 80, DefaultHeight, value => _grid.HeaderHeight = value, () => _grid.HeaderHeight);
        Number(nameof(SkUiDataGrid.HeaderGroupHeight), 20, 60, 32, value => _grid.HeaderGroupHeight = value, () => _grid.HeaderGroupHeight);
        ActionButton("Scroll to order 5,000, last column", ScrollToTarget);
        ActionButton("Scroll to the last row", () => _ = _grid.RowCount == 0 ? Task.CompletedTask : _grid.ScrollToAsync(_grid.RowCount - 1));
        ActionButton("Back to the first cell", () => _ = _grid.ScrollToAsync(0, _grid.Columns[_grid.FrozenColumnCount]));
        ActionButton("Select all", _grid.SelectAll);
        ActionButton("Clear the selection", _grid.ClearSelection);
        ActionButton("Show a grid on a page", () => _ = Navigation.PushAsync(CreatePage()));
        ActionButton("Change the totals", ChangeTotals);
        ActionButton("Add an order", AddOrder);
        ActionButton("Sort and filter again", _grid.Refresh);
        ActionButton("Hide or show the second column", () => _grid.Columns[1].IsVisible = !_grid.Columns[1].IsVisible);

        _grid.SortChanged += (_, _) => Feedback(_grid.SortDescriptions.Count == 0 ? "Not sorted"
            : $"Sorted by {string.Join(", ", _grid.SortDescriptions.Select(static sort => $"{sort.Column.Header} {(sort.IsDescending ? "down" : "up")}"))}");
        _grid.SelectionChanged += (_, args) => Feedback(args.CurrentSelection.Count == 1 ? $"Selected: order {((Order)args.CurrentSelection[0]).Number}" : $"Selected: {args.CurrentSelection.Count:N0} orders");
        _grid.CellTapped += (_, args) =>
        {
            if (_grid.SelectionMode == SkUiSelectionMode.None) // else the selection is told
                Say("Tapped", args);
        };
        _grid.HeaderTapped += (_, args) =>
        {
            if (_grid.SortMode == SkUiDataGridSortMode.None) // else the sort is told
                Feedback($"Tapped the header: {args.Column.Header}, at {args.Position.X:F0}, {args.Position.Y:F0}");
        };
        _grid.CellLongPressed += (_, args) => Say("Held", args);
        _grid.CellSecondaryTapped += (_, args) => Say("Right-clicked", args);
    }

    private static SkUiDataGridHighlight HighlightOf(string name) => name switch
    {
        HighlightRow => SkUiDataGridHighlight.Row,
        HighlightColumn => SkUiDataGridHighlight.Column,
        HighlightCell => SkUiDataGridHighlight.Cell,
        HighlightAll => SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column | SkUiDataGridHighlight.Cell,
        _ => SkUiDataGridHighlight.None
    };

    private static string NameOf(SkUiDataGridHighlight highlight) => highlight switch
    {
        SkUiDataGridHighlight.None => NoHighlight,
        SkUiDataGridHighlight.Row => HighlightRow,
        SkUiDataGridHighlight.Column => HighlightColumn,
        SkUiDataGridHighlight.Cell => HighlightCell,
        _ => HighlightAll
    };

    private void Say(string what, SkUiDataGridCellEventArgs args) =>
        Feedback($"{what}: {args.Cell.Column.Header} of order {((Order)args.Cell.Item!).Number}, at {args.Position.X:F0}, {args.Position.Y:F0}");

    /// <summary>A grid without a height of its own, as tall as its rows, between texts: the page scrolls them all.</summary>
    private static ContentPage CreatePage()
    {
        var grid = AddOrderColumns(new SkUiDataGrid { ItemsSource = CreateOrders(PageRowCount), FrozenColumnCount = 1 });
        for (var month = 1; month <= 6; month++)
            grid.AddColumn(CreateMonth(month));
        var status = new SkUiLabel { Text = "Tap a cell to bring the last row into view.", TextColor = Ink };
        grid.CellTapped += (_, args) =>
        {
            status.Text = $"Tapped order {((Order)args.Cell.Item!).Number}";
            _ = grid.ScrollToAsync(PageRowCount - 1, rowPosition: ScrollToPosition.Center);
        };
        return new ContentPage
        {
            Title = "A grid on a page", BackgroundColor = Colors.White,
            Content = new SkUiScrollView
            {
                AutomationId = "GridPage",
                Content = new SkUiVerticalStackLayout
                {
                    Padding = 16, Spacing = 16,
                    Children = { status, grid, new SkUiLabel { Text = "Below the grid.", TextColor = Ink } }
                }
            }
        };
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
            _grid.AddColumn(CreateMonth(column - 3));
        ApplyDataStyles();
        ApplyTemplates();
        ApplyGroups();
        if (_widths == Fixed)
            return;
        foreach (var column in _grid.Columns)
        {
            column.Width = _widths == Auto ? GridLength.Auto : GridLength.Star;
            column.MinimumWidth = _widths == Auto ? 20 : 90;
        }
    }

    private static SkUiDataGridColumn CreateMonth(int month) => new()
    {
        Header = $"Month {month}", Width = 100, Value = item => ((Order)item).Number * month % 997, Format = "N0", HorizontalTextAlignment = TextAlignment.End
    };

    /// <summary>A header over the order's own columns, without its number, and one over the months of each year.</summary>
    private void ApplyGroups()
    {
        for (var column = 1; column < _grid.Columns.Count; column++)
            _grid.Columns[column].HeaderGroup = !_hasGroups ? null : column < 4 ? "Order details" : $"Year {2026 + (column - 4) / 12}";
    }

    /// <summary>Rows of one customer have a color of their own, high totals another one over it.</summary>
    private void ApplyDataStyles()
    {
        _grid.RowStyle = _hasDataStyles ? static item => ((Order)item).Customer == "Fabrikam" ? FabrikamStyle : null : null;
        _grid.Columns[3].CellStyle = _hasDataStyles ? static item => ((Order)item).Total >= HighTotal ? HighTotalStyle : null : null;
    }

    /// <summary>The customers with their initials, and a header with two lines.</summary>
    private void ApplyTemplates()
    {
        _grid.Columns[1].CellTemplate = _hasTemplates ? new DataTemplate(static () =>
        {
            var avatar = new SkUiAvatarView { WidthRequest = 28, HeightRequest = 28, FontSize = 11, VerticalOptions = LayoutOptions.Center };
            avatar.SetBinding(SkUiAvatarView.TextProperty, static (Order order) => order.Initials);
            var name = new SkUiLabel { FontSize = 14, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
            name.SetBinding(SkUiLabel.TextProperty, static (Order order) => order.Customer);
            Grid.SetColumn(name, 1);
            return new SkUiGrid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 8, Padding = new Thickness(8, 0), Children = { avatar, name } };
        }) : null;
        _grid.Columns[1].HeaderTemplate = _hasTemplates ? new DataTemplate(static () =>
        {
            var title = new SkUiLabel { FontSize = 14, FontAttributes = FontAttributes.Bold };
            title.SetBinding(SkUiLabel.TextProperty, static (SkUiDataGridColumn column) => column.Header);
            return new SkUiVerticalStackLayout
            {
                Padding = new Thickness(12, 0), VerticalOptions = LayoutOptions.Center, Children = { title, new SkUiLabel { Text = "since 2026", FontSize = 11, Opacity = 0.6 } }
            };
        }) : null;
    }

    private void ApplyFilter(string filter)
    {
        _filter = filter;
        _grid.Filter = filter switch
        {
            FabrikamOrders => static item => ((Order)item).Customer == "Fabrikam",
            HighTotals => static item => ((Order)item).Total >= HighTotal,
            NoOrders => static _ => false,
            _ => null
        };
        Feedback($"{_grid.RowCount:N0} of {_orders.Count:N0} orders");
    }

    private void ScrollToTarget()
    {
        var row = _grid.GetRowIndex(_orders[TargetRow]);
        if (row < 0)
            Feedback("The filter hides order 5,000");
        else
            _ = _grid.ScrollToAsync(row, _grid.Columns[^1], ScrollToPosition.Center);
    }

    private void AddOrder()
    {
        var order = new Order(_orders.Count + 1);
        _orders.Add(order);
        var row = _grid.GetRowIndex(order);
        Feedback(row < 0 ? $"Order {order.Number} is filtered out" : $"Order {order.Number} came in as row {row + 1:N0}");
        if (row >= 0)
            _ = _grid.ScrollToAsync(row);
    }

    /// <summary>As from a server, which has no more after a few times.</summary>
    private async Task LoadMoreAsync()
    {
        await Task.Delay(LoadTime);
        for (var index = 0; index < LoadedCount; index++)
            _orders.Add(new Order(_orders.Count + 1));
        _grid.IsLoadMoreActive = false;
        _loadMore.ChangeCanExecute();
        Feedback($"{_orders.Count:N0} orders{(_orders.Count < MaximumCount ? "" : ", no more to load")}");
    }

    private void ChangeTotals()
    {
        foreach (var order in _orders)
            order.Total += 1;
    }

    internal sealed class Order(int number) : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs TotalChanged = new(nameof(Total));

        public int Number { get; } = number;
        public string Customer { get; } = Customers[number % Customers.Length];
        public string Initials { get; } = string.Concat(Customers[number % Customers.Length].Split(' ').Select(static word => word[0]));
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
