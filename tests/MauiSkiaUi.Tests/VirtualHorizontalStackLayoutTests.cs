using System.Collections.ObjectModel;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The horizontal virtual stack (1.20 L1): <see cref="SkUiVirtualHorizontalStackLayout"/> in a horizontal
/// <see cref="SkUiScrollView"/>, and <see cref="SkUiVirtualScrollView"/> following its <see cref="SkUiScrollView.Orientation"/>.
/// The engine's behaviour along Y is covered by <see cref="VirtualVerticalStackLayoutTests"/>; these check that it holds along X.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class VirtualHorizontalStackLayoutTests
{
    /// <summary>An item with a width (the item view's width follows it).</summary>
    private sealed record Column(int Index, double Width);

    private sealed class ColumnView : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is Column column)
                WidthRequest = column.Width;
        }
    }

    private static readonly DataTemplate ColumnTemplate = new(() => new ColumnView());

    private static List<Column> Columns(int count, Func<int, double> width) =>
        Enumerable.Range(0, count).Select(index => new Column(index, width(index))).ToList();

    /// <summary>Widths 30, 60, 90 in turn.</summary>
    private static double Varied(int index) => 30 * (index % 3 + 1);

    private static readonly TimeSpan Unlimited = TimeSpan.FromSeconds(10);

    private static (SkUiScrollView Scroller, SkUiVirtualHorizontalStackLayout Stack) Strip(IEnumerable<Column> columns)
    {
        var stack = new SkUiVirtualHorizontalStackLayout { ItemsSource = columns, ItemTemplate = ColumnTemplate, PrefetchBudget = Unlimited };
        var scroller = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Content = stack
        };
        return (scroller, stack);
    }

    /// <summary>Where an item's view shows in the scroller's viewport, from its left edge.</summary>
    private static double ScreenLeft(SkUiScrollView scroller, SkUiVirtualVerticalStackLayoutBase stack, int index) =>
        ((View)stack.GetRealizedView(index)!).Frame.X + stack.Frame.X - scroller.ScrollX;

    [Fact]
    public void FixedExtentRealizesTheVisibleWindowPlusPrefetchAlongX()
    {
        var (scroller, stack) = Strip(Columns(10_000, _ => 50));
        stack.ItemExtent = 50;
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        Assert.Equal(10_000 * 50, scroller.ContentSize.Width);
        Assert.Equal((0, 19), stack.RealizedRange);
        Assert.Equal(0, stack.FirstVisibleIndex);
        Assert.Equal(9, stack.LastVisibleIndex);
        // Items fill the layout's height and follow each other along X.
        Assert.Equal(new Rect(150, 0, 50, 300), ((View)stack.GetRealizedView(3)!).Frame);
    }

    [Fact]
    public void ReplacingTheFirstVisibleItemKeepsItInPlaceAlongX()
    {
        var columns = new ObservableCollection<Column>(Columns(100, _ => 100));
        var (scroller, stack) = Strip(columns);
        SkUiTestHelpers.Arrange(scroller, 500, 300);
        scroller.ScrollTo(1050, 0);
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        columns[10] = new Column(-1, 250);
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        Assert.Equal(1050, scroller.ScrollX, 3);
        Assert.Equal(-50, ScreenLeft(scroller, stack, 10), 3);
        Assert.Equal(200, ScreenLeft(scroller, stack, 11), 3);
    }

    [Fact]
    public void ScrollingAlongXRealizesAheadAndReleasesFarItems()
    {
        var (scroller, stack) = Strip(Columns(10_000, _ => 50));
        stack.ItemExtent = 50;
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        scroller.ScrollTo(100_000, 0);
        Assert.Equal(2000, stack.FirstVisibleIndex);
        Assert.Equal(2009, stack.LastVisibleIndex);
        var (first, last) = stack.RealizedRange;
        Assert.True(first <= 2000 && last >= 2019, $"realized {first}..{last}");
        Assert.True(last - first < 60, $"realized {first}..{last}");
        Assert.Null(stack.GetRealizedView(0));
        Assert.Equal(0, ScreenLeft(scroller, stack, 2000), 3);
    }

    [Fact]
    public void VariableWidthsAreMeasuredAndScrollToIndexPlacesTheItem()
    {
        var (scroller, stack) = Strip(Columns(2000, Varied));
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        for (var index = 0; index <= stack.RealizedRange.Last; index++)
            Assert.Equal(Varied(index), stack.Sizes.SizeOf(index));
        Assert.Equal(new Rect(30 + 60 + 90, 0, 30, 300), ((View)stack.GetRealizedView(3)!).Frame);

        _ = stack.ScrollToIndex(700, ScrollToPosition.Center, animated: false);
        var view = (View)stack.GetRealizedView(700)!;
        Assert.Equal(250 - view.Width / 2, ScreenLeft(scroller, stack, 700), 3);

        _ = stack.ScrollToIndex(1500, ScrollToPosition.Start, animated: false);
        Assert.Equal(0, ScreenLeft(scroller, stack, 1500), 3);
    }

    [Fact]
    public void AnUnanimatedScrollToAnEstimatedLastItemReachesTheEndAlongX()
    {
        var (scroller, stack) = Strip(Columns(200, _ => 100));
        stack.EstimatedItemSize = 20;
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        _ = stack.ScrollToIndex(199, ScrollToPosition.End, animated: false);
        SkUiTestHelpers.Arrange(scroller, 500, 300);
        Assert.Equal(400, ScreenLeft(scroller, stack, 199), 3);
        Assert.Equal(scroller.ContentSize.Width - scroller.ViewportSize.Width, scroller.ScrollX, 3);
    }

    [Fact]
    public void ScrollingBackThroughEstimatedItemsKeepsTheVisibleItemInPlace()
    {
        var (scroller, stack) = Strip(Columns(2000, Varied));
        stack.EstimatedItemSize = 45;
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        _ = stack.ScrollToIndex(1000, ScrollToPosition.Start, animated: false);
        Assert.Equal(0, ScreenLeft(scroller, stack, 1000), 3);
        for (var step = 1; step <= 20; step++)
        {
            var before = ScreenLeft(scroller, stack, 1000);
            scroller.ScrollTo(scroller.ScrollX - 20, 0);
            Assert.Equal(before + 20, ScreenLeft(scroller, stack, 1000), 3);
        }
    }

    [Fact]
    public void RightToLeftItemsStartAtTheRightEdge()
    {
        var (scroller, stack) = Strip(Columns(100, _ => 50));
        stack.ItemExtent = 50;
        scroller.FlowDirection = FlowDirection.RightToLeft;
        SkUiTestHelpers.Arrange(scroller, 500, 300);

        // The first items show (the scroller starts at the start of a right-to-left content), the first at the right.
        Assert.Equal(0, stack.FirstVisibleIndex);
        Assert.Equal(9, stack.LastVisibleIndex);
        var first = ((View)stack.GetRealizedView(0)!).Frame;
        var second = ((View)stack.GetRealizedView(1)!).Frame;
        Assert.True(first.X > second.X, $"item 0 at {first.X}, item 1 at {second.X}");
    }

    [Fact]
    public void UnconstrainedHeightTakesTheTallestRealizedItem()
    {
        var stack = new SkUiVirtualHorizontalStackLayout
        {
            ItemFactory = index => new SkUiBox { WidthRequest = 40, HeightRequest = 20 + index % 5 * 10 },
            ItemFactoryCount = 1000,
            PrefetchBudget = Unlimited
        };
        var scroller = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = stack };
        var size = ((IView)scroller).Measure(400, double.PositiveInfinity);

        Assert.Equal(60, size.Height, 3);
        Assert.Equal(60, stack.DesiredSize.Height, 3);
    }

    [Fact]
    public void VirtualScrollViewFollowsItsOrientation()
    {
        var list = new SkUiVirtualScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            ItemsSource = Columns(1000, _ => 50),
            ItemTemplate = ColumnTemplate,
            ItemExtent = 50,
            PrefetchBudget = Unlimited
        };
        SkUiTestHelpers.Arrange(list, 500, 300);

        Assert.True(list.Items.IsHorizontal);
        Assert.Equal(1000 * 50, list.ContentSize.Width);
        Assert.Equal(new Rect(100, 0, 50, 300), ((View)list.GetRealizedView(2)!).Frame);
        list.ScrollTo(5000, 0);
        Assert.Equal(100, list.FirstVisibleIndex);

        // Back to vertical: the same items stack top to bottom (sizes are measured again at the new cross size).
        list.Orientation = ScrollOrientation.Vertical;
        list.ItemExtent = 40;
        SkUiTestHelpers.Arrange(list, 500, 300);
        Assert.False(list.Items.IsHorizontal);
        Assert.Equal(1000 * 40, list.ContentSize.Height);
        var shown = list.FirstVisibleIndex;
        Assert.Equal(shown * 40, ((View)list.GetRealizedView(shown)!).Frame.Y, 3);
        Assert.Equal(500, list.Items.Frame.Width, 3);

        // Both and Neither stack vertically.
        list.Orientation = ScrollOrientation.Both;
        Assert.False(list.Items.IsHorizontal);
        list.Orientation = ScrollOrientation.Neither;
        Assert.False(list.Items.IsHorizontal);
    }

    [Fact]
    public void APageStyleSettingOrientationReachesTheStack()
    {
        // App-level implicit styles (applied inside the base View constructor, before the stack's constructor body) are
        // covered by ImplicitStyleTests; a page style applies once the list joins the page.
        var style = new Style(typeof(SkUiVirtualScrollView));
        style.Setters.Add(new Setter { Property = SkUiScrollView.OrientationProperty, Value = ScrollOrientation.Horizontal });
        var resources = new ResourceDictionary { style };
        var page = new ContentPage { Resources = resources };
        var list = new SkUiVirtualScrollView();
        page.Content = list;

        Assert.Equal(ScrollOrientation.Horizontal, list.Orientation);
        Assert.True(list.Items.IsHorizontal);
    }

    [Fact]
    public void HorizontalStacksLoadFromXaml()
    {
        const string xaml = """
            <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiVerticalStackLayout>
                <sk:SkUiScrollView Orientation="Horizontal">
                  <sk:SkUiVirtualHorizontalStackLayout x:Name="Strip" ItemsSource="{Binding}" ItemExtent="80" PrefetchDistance="160" />
                </sk:SkUiScrollView>
                <sk:SkUiVirtualScrollView x:Name="List" Orientation="Horizontal" ItemsSource="{Binding}" PrefetchDistance="0" HeightRequest="60">
                  <DataTemplate><sk:SkUiLabel Text="{Binding}" /></DataTemplate>
                </sk:SkUiVirtualScrollView>
              </sk:SkUiVerticalStackLayout>
            </ContentView>
            """;
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var root = new ContentView { BindingContext = Enumerable.Range(0, 100).Select(index => $"Item {index}").ToList() };
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var strip = root.FindByName<SkUiVirtualHorizontalStackLayout>("Strip");
        var list = root.FindByName<SkUiVirtualScrollView>("List");
        Assert.True(strip.IsHorizontal);
        Assert.Equal(80, strip.ItemExtent);
        Assert.Equal(160, strip.PrefetchDistance);
        Assert.Equal(100, strip.ItemCount);
        Assert.True(list.Items.IsHorizontal);
        Assert.Equal(0, list.Items.PrefetchDistance);
        Assert.Equal(100, list.ItemCount);
    }
}
