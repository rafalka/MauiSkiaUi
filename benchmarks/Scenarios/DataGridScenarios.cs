using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using MauiSkiaUi;

namespace MauiSkiaUi.Benchmarks;

/// <summary>
/// The grid of the data grid scenarios: 10,000 rows of 36 DIPs, columns of 96, two of them frozen, every text its own and formatted when
/// its cell shows it. Created by name, so a baseline commit older than the package still builds; there it is an empty content view.
/// </summary>
internal static class BenchGrid
{
    private const string GridType = "MauiSkiaUi.DataGrid.SkUiDataGrid, MauiSkiaUi.DataGrid";
    private const string ColumnType = "MauiSkiaUi.DataGrid.SkUiDataGridColumn, MauiSkiaUi.DataGrid";
    private const int Rows = 10_000;
    private const double RowHeight = 36;
    private const double ColumnWidth = 96;
    private const int FrozenColumns = 2;

    private static readonly List<object> Items = [.. Enumerable.Range(0, Rows).Select(static row => (object)row)];

    public static SkUiContentView Create(int columns)
    {
        if (Type.GetType(GridType) is not { } gridType || Type.GetType(ColumnType) is not { } columnType)
            return new SkUiContentView { Background = Colors.White };
        var grid = (SkUiContentView)Activator.CreateInstance(gridType)!;
        grid.Background = Colors.White;
        BenchScenario.TrySetOption(grid, "RowHeight", RowHeight);
        BenchScenario.TrySetOption(grid, "FrozenColumnCount", FrozenColumns);
        var list = (System.Collections.IList)gridType.GetProperty("Columns")!.GetValue(grid)!;
        for (var index = 0; index < columns; index++)
        {
            var number = index;
            var column = Activator.CreateInstance(columnType)!;
            BenchScenario.TrySetOption(column, "Header", $"Column {number}");
            BenchScenario.TrySetOption(column, "Width", new GridLength(ColumnWidth));
            BenchScenario.TrySetOption(column, "HorizontalTextAlignment", number % 3 == 0 ? TextAlignment.Start : TextAlignment.End);
            BenchScenario.TrySetOption(column, "Value", (Func<object, object?>)(row => TextOf((int)row, number)));
            list.Add(column);
        }
        BenchScenario.TrySetOption(grid, "ItemsSource", Items);
        return grid;
    }

    private static string TextOf(int row, int column) =>
        column % 3 == 0 ? $"Name {row}-{column}" : (row * 31.7 * (column + 1)).ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>What scrolls the rows; <c>null</c> without the package.</summary>
    public static SkUiScrollView? ScrollerOf(View grid) => (((SkUiContentView)grid).Content as SkUiGrid)?.Children.OfType<SkUiScrollView>().FirstOrDefault();

    /// <summary>Flicks as fast as a finger can, one after the other, each from where the last one is.</summary>
    // Release builds trim: keep the reflected scroll controller and its fling.
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicProperties, typeof(SkUiScrollView))]
    [DynamicDependency("StartFling", "MauiSkiaUi.SkUiScrollController", "MauiSkiaUi")]
    public static IDisposable? Flick(View grid, Func<int, Point> directionOf)
    {
        if (ScrollerOf(grid) is not { } scroller)
            return null;
        var controller = typeof(SkUiScrollView).GetProperty("Scroller", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(scroller);
        var fling = controller?.GetType().GetMethod("StartFling", [typeof(Point)]);
        return DeviceChecks.Repeat(grid, TimeSpan.FromMilliseconds(500), step =>
        {
            var direction = directionOf(step);
            fling?.Invoke(controller, [new Point(direction.X * SkUiGestureSettings.FlingMaximumVelocity, direction.Y * SkUiGestureSettings.FlingMaximumVelocity)]);
        });
    }
}

/// <summary>A data grid's first frame, and a page of other rows.</summary>
public sealed class SkUiDataGrids(int columns) : BenchScenario
{
    private const int Pages = 50; // then from the first again

    public override string Name => $"skui-datagrid-{columns}";
    public override string Description => $"SkUiDataGrid over 10,000 rows and {columns} columns, 2 frozen; update = scrolled a screen down, so every row on it shows another item";

    public override View Build() => BenchGrid.Create(columns);

    public override Action<View>? Update => static root =>
    {
        if (BenchGrid.ScrollerOf(root) is { } scroller)
            scroller.ScrollTo(0, (scroller.ScrollY + scroller.ViewportSize.Height) % (Pages * scroller.ViewportSize.Height));
        else
            root.Opacity = root.Opacity < 1 ? 1 : 0.99; // without the package something still changes, so a frame follows
    };
}

/// <summary>A data grid flicked down or sideways, on a device.</summary>
public sealed class DataGridFling(bool isSideways) : BenchScenario
{
    private const int Columns = 20;
    private const int WideColumns = 40; // room for a few flicks
    private const int FlicksOneWay = 2;

    public override string Name => isSideways ? "skui-datagrid-fling-sideways" : "skui-datagrid-fling";
    public override string Description =>
        $"SkUiDataGrid over 10,000 rows and {(isSideways ? WideColumns : Columns)} columns, 2 frozen; motion = a flick at the fastest speed every 0.5 s, {(isSideways ? "two to the far columns and two back" : "down")}";

    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build() => BenchGrid.Create(isSideways ? WideColumns : Columns);

    public override Func<View, IDisposable?>? Motion => root =>
        BenchGrid.Flick(root, step => isSideways ? new Point(step / FlicksOneWay % 2 == 0 ? 1 : -1, 0) : new Point(0, 1));
}
