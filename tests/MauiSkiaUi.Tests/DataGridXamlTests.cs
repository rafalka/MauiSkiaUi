using System.Text.RegularExpressions;
using System.Windows.Input;
using MauiSkiaUi.DataGrid;
using Microsoft.Maui.Controls.Xaml;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary><see cref="SkUiDataGrid"/> from XAML: the examples of its docs as they stand there, and what only XAML does (texts for views and widths).</summary>
[Collection(RuntimeXamlCollection.Name)]
public sealed partial class DataGridXamlTests : IDisposable
{
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    public sealed record Order(string Customer, DateTime Date, decimal Total)
    {
        public string Street => "Main Street 1";
        public string City => "Brossard";
        public bool IsPaid { get; set; } = true;
    }

    public sealed class Model
    {
        public List<Order> Orders { get; } = [new("Blue Harbor", new(2026, 1, 2), 12.5m), new("Alpine", new(2026, 1, 3), 99m)];
        public Order? Current { get; set; }
        public bool IsLoading { get; set; }
        public ICommand LoadMore { get; } = new Command(static () => { }, static () => false);
    }

    [GeneratedRegex("```xml\\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex XmlBlocks();

    private static string[] Examples(string file) => [.. XmlBlocks().Matches(ReadDoc(file)).Select(static match => match.Groups[1].Value)];

    // Found from the test's output folder: CI builds map source paths, so [CallerFilePath] does not help.
    private static string ReadDoc(string file)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, file)))
                return File.ReadAllText(Path.Combine(folder.FullName, file)).ReplaceLineEndings("\n");
        Assert.Fail($"{file} not found above {AppContext.BaseDirectory}");
        return "";
    }

    /// <summary>Loads a grid, or columns alone, into a grid of the model's orders, and lays it out.</summary>
    private static SkUiDataGrid Load(string xaml, out SkUiTestSurface surface)
    {
        const string Types = """
            xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
            xmlns:skui="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi" xmlns:grid="clr-namespace:MauiSkiaUi.DataGrid;assembly=MauiSkiaUi.DataGrid"
            xmlns:local="clr-namespace:MauiSkiaUi.Tests;assembly=MauiSkiaUi.Tests"
            """;
        xaml = xaml.Replace("local:Order", "local:DataGridXamlTests+Order").Replace("x:DataType=\"local:DataGridXamlTests+Order\"", "");
        if (!xaml.Contains("<grid:SkUiDataGrid "))
            xaml = $"<grid:SkUiDataGrid ItemsSource=\"{{Binding Orders}}\">{xaml}</grid:SkUiDataGrid>";
        var root = new SkUiContentView().LoadFromXaml($"<skui:SkUiContentView {Types}>{xaml}</skui:SkUiContentView>");
        root.BindingContext = new Model();
        surface = new SkUiTestSurface(root, 600, 300);
        surface.Frame(0);
        return Assert.IsType<SkUiDataGrid>(root.Content);
    }

    [Theory]
    [InlineData("docs/controls/SkUiDataGrid.md", 1)]
    [InlineData("MauiSkiaUi.DataGrid/README.md", 5)]
    public void TheExamplesOfTheDocsLoad(string file, int count)
    {
        var examples = Examples(file);
        Assert.Equal(count, examples.Length);
        foreach (var example in examples)
        {
            var grid = Load(example, out var surface);
            using (surface)
            {
                Assert.Equal(2, grid.RowCount);
                foreach (var column in grid.Columns)
                    Assert.True(column.ActualWidth > 0, $"{column.Header} in {example}");
            }
        }
    }

    [Fact]
    public void ThePageShowsWhatItsExampleBinds()
    {
        var grid = Load(Examples("docs/controls/SkUiDataGrid.md")[0], out var surface);
        using var _ = surface;
        Assert.Equal(["Customer", "Date", "Total"], grid.Columns.Select(static column => column.Header));
        Assert.Equal(600 - 120 - 120, grid.Columns[0].ActualWidth, 1.0); // the share is what the others leave
        Assert.Equal(1, grid.FrozenColumnCount);

        grid.SelectedItem = grid.GetRowItem(1);
        Assert.Same(grid.GetRowItem(1), ((Model)grid.BindingContext).Current);
    }

    [Fact]
    public void TextsMakeWidthsModesAndAnEmptyView()
    {
        var grid = Load("""
            <grid:SkUiDataGrid ItemsSource="{x:Null}" EmptyView="No orders" SortMode="Multiple" LoadMoreMode="Manual" SelectionMode="Multiple" HoverHighlight="Row, Column">
                <grid:SkUiDataGridColumn Header="Customer" Width="Auto" />
                <grid:SkUiDataGridColumn Header="City" Width="2*" MaximumWidth="200" CanSort="False" />
            </grid:SkUiDataGrid>
            """, out var surface);
        using var _ = surface;
        Assert.Equal((GridLength.Auto, new GridLength(2, GridUnitType.Star)), (grid.Columns[0].Width, grid.Columns[1].Width));
        Assert.Equal((SkUiDataGridSortMode.Multiple, SkUiLoadMoreMode.Manual, SkUiSelectionMode.Multiple), (grid.SortMode, grid.LoadMoreMode, grid.SelectionMode));
        Assert.Equal(SkUiDataGridHighlight.Row | SkUiDataGridHighlight.Column, grid.HoverHighlight);
        Assert.Equal("No orders", Assert.IsType<SkUiLabel>(grid.EmptyView).Text);
        Assert.Equal(200, grid.Columns[1].ActualWidth);
    }
}
