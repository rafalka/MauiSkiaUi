using MauiSkiaUi.DataGrid;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>What screen readers get of a <see cref="SkUiDataGrid"/>: cells with the names of their columns, in the order of the columns, and headers that sort.</summary>
public sealed class DataGridAccessibilityTests : IDisposable
{
    private const int Width = 400, Height = 444;
    private const double RowHeight = 40, HeaderHeight = 44;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private static SkUiDataGrid Create(int columns = 4, int frozen = 1, int rows = 30)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, RowHeight = RowHeight, HeaderHeight = HeaderHeight, ItemsSource = Enumerable.Range(0, rows).Select(static row => $"r{row}").ToList() };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(100).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
        return grid;
    }

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    private static List<SkUiSemanticsNode> Read(SkUiView root) => [.. SkUiSemanticsTree.Build(root).Flatten().Where(static node => node.Role != SkUiSemanticsRole.ScrollView)];

    private static string[] Labels(SkUiView root, int count) => [.. Read(root).Take(count).Select(static node => node.Label ?? "-")];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CellsAreReadWithTheirColumnFromTheLeadingSide(bool rightToLeft)
    {
        var grid = Create(columns: 12, frozen: 2);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        Assert.Equal(["H0", "H1", "H2", "H3", "H0, r0:0", "H1, r0:1", "H2, r0:2", "H3, r0:3", "H0, r1:0"], Labels(grid, 9));
        foreach (var offset in new[] { 300, 500, 700, 200, 400 }) // labels go to other columns, in any order
        {
            grid.Scroller.ScrollTo(rightToLeft ? grid.ColumnLayout.MaximumOffset - offset : offset, RowHeight);
            surface.Frame();
        }
        Assert.Equal(["H0", "H1", "H6", "H7", "H0, r1:0", "H1, r1:1", "H6, r1:6", "H7, r1:7", "H0, r2:0"], Labels(grid, 9));
    }

    [Fact]
    public void AGridWithANameHasItsCells()
    {
        var grid = Create();
        SemanticProperties.SetDescription(grid, "Orders");
        using var surface = Show(grid);
        Assert.Equal(["Orders", "H0", "H1", "H2", "H3", "H0, r0:0", "H1, r0:1"], Labels(grid, 7));
        var cell = Read(grid)[5];
        Assert.Equal((SkUiSemanticsRole.Text, SkUiSemanticsActions.None), (cell.Role, cell.Actions)); // nothing to do with it
    }

    [Fact]
    public void ACellIsTappedAndSelected()
    {
        var grid = Create().SetSelectionMode(SkUiSelectionMode.Multiple);
        var log = new List<string>();
        grid.CellTapped += (_, args) => log.Add($"tapped {args.Cell.Item} {args.Cell.Column.Header}");
        grid.CellLongPressed += (_, args) => log.Add($"held {args.Cell.Item} {args.Cell.Column.Header}");
        using var surface = Show(grid);
        SkUiSemanticsNode Cell() => Read(grid).Single(static node => node.Label == "H1, r2:1");
        Assert.Equal((SkUiSemanticsActions.Activate | SkUiSemanticsActions.LongPress, null), (Cell().Actions, Cell().Value));
        Assert.True(Cell().Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate));
        Assert.True(Cell().Source!.PerformSemanticsAction(SkUiSemanticsActions.LongPress));
        Assert.Equal(["tapped r2 H1", "held r2 H1"], log);
        Assert.Equal("Selected", Cell().Value);
        Assert.Equal(4, Read(grid).Count(static node => node.Value == "Selected")); // the row's cells
        Assert.Equal("r2", grid.CurrentCell!.Value.Item);
        Cell().Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate);
        Assert.Empty(grid.SelectedItems);
    }

    [Fact]
    public void AHeaderSaysHowItSortsAndSorts()
    {
        var grid = Create().SetSortMode(SkUiDataGridSortMode.Single);
        grid.Columns[1].HeaderGroup = grid.Columns[2].HeaderGroup = "Group";
        grid.Columns[3].CanSort = false;
        using var surface = Show(grid);
        Assert.Equal(["H0", "Group, H1", "Group, H2", "H3", "H0, r0:0"], Labels(grid, 5)); // the group's own text is not read again
        SkUiSemanticsNode Header(int column) => Read(grid)[column];
        Assert.Equal((SkUiSemanticsRole.Text, SkUiSemanticsActions.None), (Header(3).Role, Header(3).Actions));
        var values = new List<string?> { Header(1).Value };
        for (var tap = 0; tap < 3; tap++)
        {
            Assert.Equal(SkUiSemanticsRole.Button, Header(1).Role);
            Assert.True(Header(1).Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate));
            surface.Frame();
            values.Add(Header(1).Value);
        }
        Assert.Equal([null, "Sorted ascending", "Sorted descending", null], values);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATemplatesTextsAreReadWithTheColumn(bool selects)
    {
        var grid = Create().SetSelectionMode(selects ? SkUiSelectionMode.Single : SkUiSelectionMode.None);
        var clicks = 0;
        grid.Columns[1].CellTemplate = new DataTemplate(() =>
        {
            var name = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily };
            name.SetBinding(SkUiLabel.TextProperty, static (string item) => item);
            return new SkUiHorizontalStackLayout { Children = { name, new SkUiButton { Text = "x", Command = new Command(() => clicks++) } } };
        });
        grid.Columns[1].HeaderTemplate = new DataTemplate(static () => new SkUiLabel { Text = "Name", FontFamily = SkUiTestHelpers.BundledFontFamily });
        using var surface = Show(grid);
        Assert.Equal(["H0", "Name", "H2", "H3"], Labels(grid, 4));
        Assert.Equal(selects ? ["H0, r0:0", "H1, r0", "x", "H2, r0:2"] : ["H0, r0:0", "H1", "r0", "x", "H2, r0:2"], Labels(grid, 12).Skip(4).Take(selects ? 4 : 5));
        var button = Read(grid).First(static node => node.Label == "x");
        Assert.True(button.Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate));
        Assert.Equal((1, null), (clicks, grid.SelectedItem));
        if (!selects)
            return;
        Assert.True(Read(grid).Single(static node => node.Label == "H1, r0").Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate));
        Assert.Equal(("r0", "Selected"), (grid.SelectedItem, Read(grid).Single(static node => node.Label == "H1, r0").Value));
    }

    [Fact]
    public void AHeaderIsTapped()
    {
        var grid = Create().SetSortMode(SkUiDataGridSortMode.None);
        grid.Columns[2].HeaderGroup = "Group";
        var log = new List<string>();
        using var surface = Show(grid);
        var owner = new SkUiSemanticsOwner(grid);
        SkUiSemanticsNode Header() => owner.Tree.Flatten().Single(static node => node.Label == "Group, H2");
        Assert.Equal((SkUiSemanticsRole.Text, SkUiSemanticsActions.None), (Header().Role, Header().Actions));
        grid.HeaderTapped += Log; // the reader is told, though nothing else changes
        Assert.Equal((SkUiSemanticsRole.Button, SkUiSemanticsActions.Activate), (Header().Role, Header().Actions));
        Assert.True(Header().Source!.PerformSemanticsAction(SkUiSemanticsActions.Activate));
        Assert.Equal([$"H2 250 {grid.HeaderGroupHeight + HeaderHeight / 2}"], log);
        grid.SortMode = SkUiDataGridSortMode.Single;
        grid.Columns[2].CanSort = false;
        surface.Frame();
        Assert.Equal(SkUiSemanticsRole.Button, Header().Role);
        grid.HeaderTapped -= Log;
        Assert.Equal((SkUiSemanticsRole.Text, SkUiSemanticsActions.None), (Header().Role, Header().Actions));

        void Log(object? sender, SkUiDataGridHeaderEventArgs args) => log.Add($"{args.Column.Header} {args.Position.X} {args.Position.Y}");
    }
}
