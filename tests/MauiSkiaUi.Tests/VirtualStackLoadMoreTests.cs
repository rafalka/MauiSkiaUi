using System.Collections.ObjectModel;
using System.Windows.Input;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Load-more in the virtual stack's engine (1.20 L3): the collection view's modes, position, command, row template and
/// <c>IsLoadMoreActive</c> on <see cref="SkUiVirtualVerticalStackLayout"/>, <see cref="SkUiVirtualHorizontalStackLayout"/>
/// and <see cref="SkUiVirtualScrollView"/>. The row is laid out with the padding: before the first item or after the last.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class VirtualStackLoadMoreTests
{
    private const double RowHeight = 50;
    private const double LoadMoreLength = 40;
    private static int _pointer;

    private sealed record Row(int Index);

    private static DataTemplate RowTemplate(bool horizontal = false) =>
        new(() => horizontal ? new SkUiBox { WidthRequest = RowHeight } : new SkUiBox { HeightRequest = RowHeight });

    /// <summary>A load-more row of a known length (the default one's button measures by its font).</summary>
    private static DataTemplate FixedLoadMore(bool horizontal = false) =>
        new(() => horizontal ? new SkUiBox { WidthRequest = LoadMoreLength } : new SkUiBox { HeightRequest = LoadMoreLength });

    private static ObservableCollection<Row> Rows(int first, int count) => new(Enumerable.Range(first, count).Select(index => new Row(index)));

    private static SkUiVirtualScrollView List(ObservableCollection<Row> rows) => new()
    {
        ItemsSource = rows,
        ItemTemplate = RowTemplate(),
        VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        Overscroll = SkUiOverscrollMode.None,
        PrefetchBudget = TimeSpan.FromSeconds(10)
    };

    private sealed class Command(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => execute(parameter);
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    private static void Drag(SkUiView root, Point from, Point to, int steps = 6)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromMilliseconds(0)));
        for (var step = 1; step <= steps; step++)
            root.Touch(new(id, SkUiTouchAction.Moved, new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps),
                TimeSpan.FromMilliseconds(step * 100)));
        root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(steps * 100 + 300)));
    }

    /// <summary>Where a view inside the list's stack shows in the scroller's viewport.</summary>
    private static Rect OnScreen(SkUiVirtualScrollView list, View view) =>
        new(view.Frame.X + list.Items.Frame.X - list.ScrollX, view.Frame.Y + list.Items.Frame.Y - list.ScrollY, view.Frame.Width, view.Frame.Height);

    private static Rect ItemOnScreen(SkUiVirtualScrollView list, int index) => OnScreen(list, (View)list.GetRealizedView(index)!);

    /// <summary>XAML sets the attributes in order: a handler can come after the mode.</summary>
    [Fact]
    public void AHandlerThatComesAfterTheModeShowsTheManualRow()
    {
        var stack = new SkUiVirtualVerticalStackLayout { LoadMoreMode = SkUiLoadMoreMode.Manual };
        Assert.Null(stack.LoadMoreRow); // nothing would load
        stack.LoadingMore += OnLoading;
        Assert.True(stack.LoadMoreRow!.IsVisible);
        stack.LoadingMore -= OnLoading;
        Assert.False(stack.LoadMoreRow.IsVisible);

        var list = new SkUiCollectionView { LoadMoreMode = SkUiLoadMoreMode.Manual, ItemsSource = Rows(0, 3), ItemTemplate = RowTemplate() };
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.DoesNotContain(SkUiSemanticsTree.Build(list).Flatten(), static node => node.Label == "Load more");
        list.LoadingMore += OnLoading;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Contains(SkUiSemanticsTree.Build(list).Flatten(), static node => node.Label == "Load more");

        static void OnLoading(object? sender, EventArgs args) { }
    }

    [Fact]
    public void ManualLoadMoreShowsAButtonRowAfterTheItemsWhileMoreCanLoad()
    {
        var rows = Rows(0, 3);
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = List(rows);
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMoreCommand = command;
        var loads = 0;
        object? sender = null;
        list.LoadingMore += (from, _) => { loads++; sender = from; };
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.Items.LoadMoreRow!;
        Assert.True(row.IsVisible);
        Assert.Equal(new Rect(0, 150, 300, row.Height), OnScreen(list, row)); // after the items, as wide as they are
        Assert.Equal(150 + row.Height, list.Items.DesiredSize.Height); // in the extent

        Tap(list, new Point(150, 150 + row.Height / 2)); // the button
        Assert.Equal(1, loads);
        Assert.Same(list.Items, sender);
        Assert.True(list.Items.IsLoadMoreActive);
        Assert.True(list.IsLoadMoreActive); // the scroll view follows the layout
        Tap(list, new Point(150, 150 + row.Height / 2)); // loading: nothing
        Assert.Equal(1, loads);

        rows.Add(new Row(3));
        list.IsLoadMoreActive = false;
        Assert.False(list.Items.IsLoadMoreActive);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(200, OnScreen(list, row).Y);

        // Nothing more to load: the row goes, and its length leaves the extent.
        more = false;
        command.Raise();
        Assert.False(row.IsVisible);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(200, list.Items.DesiredSize.Height);
    }

    [Fact]
    public void AutomaticLoadMoreRunsWhenTheEndShowsAndOnUserScrollOnlyAfterADrag()
    {
        // AutoOnUserScroll: not on the first layout, nor a programmatic scroll; a drag to the end loads.
        var loads = 0;
        var list = List(Rows(0, 20));
        list.LoadMoreMode = SkUiLoadMoreMode.AutoOnUserScroll;
        list.LoadMoreCommand = new Command(_ => loads++);
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(0, 10_000, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(19, list.LastVisibleIndex);
        Assert.Equal(0, loads);
        _ = list.ScrollToAsync(0, 300, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Drag(list, new Point(150, 450), new Point(150, 50));
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);
        Assert.True(list.IsLoadMoreActive);

        // A new source waits for the user again.
        list.IsLoadMoreActive = false;
        list.ItemsSource = Rows(0, 2);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);

        // Auto: also when the items do not fill the list; again once the app ended the load and the end still shows.
        var shortRows = Rows(0, 2);
        var autoLoads = 0;
        var auto = List(shortRows);
        auto.LoadMoreMode = SkUiLoadMoreMode.Auto;
        auto.LoadMoreCommand = new Command(_ => autoLoads++);
        SkUiTestHelpers.Arrange(auto, 300, 500);
        Assert.Equal(1, autoLoads);
        Assert.True(auto.Items.LoadMoreRow!.IsVisible); // the spinner while loading
        shortRows.Add(new Row(2));
        auto.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(auto, 300, 500);
        Assert.Equal(2, autoLoads);
        // A load that brought nothing is not asked again by itself (it would be after every layout).
        auto.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(auto, 300, 500);
        SkUiTestHelpers.Arrange(auto, 300, 501);
        Assert.Equal(2, autoLoads);
        Assert.False(auto.Items.LoadMoreRow!.IsVisible);

        // A parameter or command that can execute again loads at once while the end shows.
        var pages = 0;
        var paged = List(Rows(0, 2));
        paged.LoadMoreMode = SkUiLoadMoreMode.Auto;
        paged.LoadMoreCommandParameter = "last";
        paged.LoadMoreCommand = new Command<string>(_ => pages++, page => page != "last");
        SkUiTestHelpers.Arrange(paged, 300, 500);
        Assert.Equal(0, pages);
        paged.LoadMoreCommandParameter = "next";
        Assert.Equal(1, pages);
        paged.IsLoadMoreActive = false;
        paged.LoadMoreCommandParameter = "last";
        paged.LoadMoreCommand = new Command(_ => pages++);
        Assert.Equal(2, pages);
    }

    [Fact]
    public void AutomaticLoadMoreWaitsForTheLastItemToShow()
    {
        var rows = Rows(0, 20);
        var loads = 0;
        var list = List(rows);
        list.LoadMoreMode = SkUiLoadMoreMode.Auto;
        list.LoadMoreCommand = new Command(_ => loads++);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, loads);

        _ = list.ScrollToAsync(0, 400, animated: false); // rows 8..17
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, loads);
        _ = list.ScrollToAsync(0, 500, animated: false); // the last row shows
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);

        // The page arrives: the spinner row moves after it, and the list asks again only when the new end shows.
        foreach (var row in Rows(20, 10))
            rows.Add(row);
        list.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);
        _ = list.ScrollToAsync(0, 10_000, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(2, loads);
        var spinner = list.Items.LoadMoreRow!;
        Assert.Equal(30 * RowHeight, spinner.Frame.Y);
        Assert.Equal(30 * RowHeight + spinner.Height, list.ContentSize.Height);
    }

    [Fact]
    public void LoadingMoreAtTheStartKeepsWhatShows()
    {
        var rows = Rows(100, 20);
        var list = List(rows);
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = new Command(_ => { });
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.Items.LoadMoreRow!;
        Assert.Equal(new Rect(0, 0, 300, LoadMoreLength), OnScreen(list, row)); // before the items
        Assert.Equal(LoadMoreLength, ItemOnScreen(list, 0).Y);
        Assert.Equal(20 * RowHeight + LoadMoreLength, list.ContentSize.Height);

        for (var index = 0; index < 10; index++)
            rows.Insert(0, new Row(99 - index));
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(LoadMoreLength, ItemOnScreen(list, 10).Y, 1); // the former first item stayed
        Assert.Equal(10 * RowHeight, list.ScrollY, 1);

        // Moved to the end: the items start at the top again and the row follows the last one.
        list.LoadMorePosition = SkUiLoadMorePosition.End;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(30 * RowHeight, row.Frame.Y);
        Assert.Equal(0, ((View)list.Items.GetRealizedView(10)!).Frame.Y - 10 * RowHeight);
    }

    [Fact]
    public void TheRowSitsInsideThePaddingAndScrollToIndexCountsIt()
    {
        var list = List(Rows(0, 30));
        list.Items.Padding = new Thickness(5, 10, 5, 20);
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = new Command(_ => { });
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.Items.LoadMoreRow!;
        Assert.Equal(new Rect(5, 10, 290, LoadMoreLength), row.Frame);
        Assert.Equal(10 + LoadMoreLength, ((View)list.GetRealizedView(0)!).Frame.Y);
        Assert.Equal(10 + LoadMoreLength + 30 * RowHeight + 20, list.ContentSize.Height);

        _ = list.ScrollToIndex(5, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 5).Y, 1);
    }

    [Fact]
    public void AHorizontalStackPlacesTheRowAfterItsItemsAlsoRightToLeft()
    {
        foreach (var rightToLeft in new[] { false, true })
        {
            var stack = new SkUiVirtualHorizontalStackLayout
            {
                ItemsSource = Rows(0, 3), ItemTemplate = RowTemplate(horizontal: true),
                LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMoreTemplate = FixedLoadMore(horizontal: true),
                LoadMoreCommand = new Command(_ => { })
            };
            var scroller = new SkUiScrollView
            {
                Orientation = ScrollOrientation.Horizontal, Content = stack,
                FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
            };
            SkUiTestHelpers.Arrange(scroller, 500, 100);
            var row = stack.LoadMoreRow!;
            Assert.Equal(3 * RowHeight + LoadMoreLength, stack.DesiredSize.Width);
            Assert.Equal(100, row.Frame.Height);
            var item2 = (View)stack.GetRealizedView(2)!;
            // Next to the last item, on its far side.
            if (rightToLeft)
                Assert.Equal(item2.Frame.Left, row.Frame.Right, 1);
            else
                Assert.Equal(item2.Frame.Right, row.Frame.Left, 1);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 10)]
    [InlineData(true, 10)]
    public void TheEndRowShowingOrHidingKeepsWhatShowsAlsoRightToLeft(bool rightToLeft, int shown)
    {
        var more = false;
        var command = new Command(_ => { }, () => more);
        var stack = new SkUiVirtualHorizontalStackLayout
        {
            ItemsSource = Rows(0, 30), ItemTemplate = RowTemplate(horizontal: true), PrefetchBudget = TimeSpan.FromSeconds(10),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMoreTemplate = FixedLoadMore(horizontal: true), LoadMoreCommand = command
        };
        var scroller = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = stack, Overscroll = SkUiOverscrollMode.None,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        _ = stack.ScrollToIndex(shown, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        double ScreenX() => ((View)stack.GetRealizedView(shown)!).Frame.X + stack.Frame.X - scroller.ScrollX;
        var before = ScreenX();

        more = true; // the row shows (at the far end of a long list)
        command.Raise();
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        Assert.True(stack.LoadMoreRow!.IsVisible);
        Assert.Equal(30 * RowHeight + LoadMoreLength, stack.DesiredSize.Width);
        Assert.Equal(before, ScreenX(), 1);

        more = false; // and goes
        command.Raise();
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        Assert.Equal(30 * RowHeight, stack.DesiredSize.Width);
        Assert.Equal(before, ScreenX(), 1);
    }

    [Fact]
    public void AStartRowChangingKeepsWhatShowsOnceScrolledAndPushesTheItemsAtTheTop()
    {
        var more = false;
        var command = new Command(_ => { }, () => more);
        var list = List(Rows(0, 30));
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = command;
        SkUiTestHelpers.Arrange(list, 300, 500);

        // At the top: the row appears there and pushes the items down (a spinner at the start shows).
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, list.ScrollY);
        Assert.Equal(0, OnScreen(list, list.Items.LoadMoreRow!).Y);
        Assert.Equal(LoadMoreLength, ItemOnScreen(list, 0).Y);

        // Scrolled away from the start: the row going keeps the items in place.
        _ = list.ScrollToAsync(0, 540, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var before = ItemOnScreen(list, 10).Y;
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(before, ItemOnScreen(list, 10).Y, 1);
        Assert.Equal(500, list.ScrollY, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHorizontalStartRowPushesAtTheStartAndKeepsWhatShowsOnceScrolled(bool rightToLeft)
    {
        var more = false;
        var command = new Command(_ => { }, () => more);
        var stack = new SkUiVirtualHorizontalStackLayout
        {
            ItemsSource = Rows(0, 30), ItemTemplate = RowTemplate(horizontal: true), PrefetchBudget = TimeSpan.FromSeconds(10),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start,
            LoadMoreTemplate = FixedLoadMore(horizontal: true), LoadMoreCommand = command
        };
        var scroller = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = stack, Overscroll = SkUiOverscrollMode.None,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        double ScreenX(View view) => view.Frame.X + stack.Frame.X - scroller.ScrollX;
        var item0 = ScreenX((View)stack.GetRealizedView(0)!);

        // At the start: the row shows at the start edge, and the items move away from it.
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        var row = stack.LoadMoreRow!;
        Assert.Equal(rightToLeft ? 500 - LoadMoreLength : 0, ScreenX(row), 1);
        Assert.Equal(item0 + (rightToLeft ? -LoadMoreLength : LoadMoreLength), ScreenX((View)stack.GetRealizedView(0)!), 1);

        // Scrolled away: the row going keeps the items in place.
        _ = stack.ScrollToIndex(10, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        var item10 = ScreenX((View)stack.GetRealizedView(10)!);
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(scroller, 500, 100);
        Assert.Equal(item10, ScreenX((View)stack.GetRealizedView(10)!), 1);
    }

    [Fact]
    public void MovingTheRowToTheOtherEndWhileScrolledKeepsWhatShows()
    {
        var list = List(Rows(0, 30));
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = new Command(_ => { });
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(0, 540, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var before = ItemOnScreen(list, 10).Y;

        list.LoadMorePosition = SkUiLoadMorePosition.End;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(before, ItemOnScreen(list, 10).Y, 1);
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(before, ItemOnScreen(list, 10).Y, 1);
    }

    [Fact]
    public void AStartRowAppearingWithinThePaddingStillShows()
    {
        var more = false;
        var command = new Command(_ => { }, () => more);
        var list = List(Rows(0, 30));
        list.Items.Padding = new Thickness(0, 20, 0, 0);
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = command;
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(0, 10, animated: false); // inside the padding: the first item shows whole
        SkUiTestHelpers.Arrange(list, 300, 500);

        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(10, list.ScrollY, 1); // pushed, not followed
        Assert.Equal(10, OnScreen(list, list.Items.LoadMoreRow!).Y, 1);
    }

    [Fact]
    public void TheRowIsReadInTheOrderItShows()
    {
        var list = List(Rows(0, 3));
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = new Command(_ => { });
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.Items.LoadMoreRow!;
        Assert.Same(row, list.Items.SkiaChildren.Last());
        Assert.DoesNotContain(row, list.Items.RealizedViews);

        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Same(row, list.Items.SkiaChildren.First());
        var children = new List<MauiSkiaUi.Rendering.ISkUiRenderable>();
        list.Items.AddRenderChildren(children);
        Assert.Same(row, children[0]);
        Assert.Equal(0, row.Frame.Y);

        // And back: drawn and read last again.
        list.LoadMorePosition = SkUiLoadMorePosition.End;
        SkUiTestHelpers.Arrange(list, 300, 500);
        children.Clear();
        list.Items.AddRenderChildren(children);
        Assert.Same(row, children[^1]);
        Assert.Same(row, list.Items.SkiaChildren.Last());
    }

    [Fact]
    public void ChangingThePositionChecksTheOtherEnd()
    {
        // An automatic list at the top of a long list: nothing to load at the end; moved to the start, it loads at once.
        var loads = 0;
        var list = List(Rows(0, 30));
        list.LoadMoreMode = SkUiLoadMoreMode.Auto;
        list.LoadMoreCommand = new Command(_ => loads++);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, loads);
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        Assert.Equal(1, loads);

        // The collection view, on the same engine.
        var viewLoads = 0;
        var view = new SkUiCollectionView
        {
            ItemsSource = Rows(0, 30), ItemTemplate = RowTemplate(), PrefetchBudget = TimeSpan.FromSeconds(10),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMoreCommand = new Command(_ => viewLoads++)
        };
        SkUiTestHelpers.Arrange(view, 300, 500);
        Assert.Equal(0, viewLoads);
        view.LoadMorePosition = SkUiLoadMorePosition.Start;
        Assert.Equal(1, viewLoads);
    }

    [Fact]
    public void CanExecuteChangedThatChangesNothingDoesNotLayTheListOutAgain()
    {
        var command = new Command(_ => { });
        var list = List(Rows(0, 3));
        list.LoadMoreMode = SkUiLoadMoreMode.Manual;
        list.LoadMoreCommand = command;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.True(list.Items.LoadMoreRow!.IsVisible);
        Assert.True(list.Items.HasValidMeasure);

        for (var raise = 0; raise < 5; raise++)
            command.Raise();
        Assert.True(list.Items.HasValidMeasure);

        list.IsLoadMoreActive = true; // a real change (the spinner) still does
        Assert.False(list.Items.HasValidMeasure);
    }

    [Fact]
    public void TheRowTemplateGetsTheListsBindingContext()
    {
        var context = new object();
        var list = List(Rows(0, 3));
        list.BindingContext = context;
        list.LoadMoreMode = SkUiLoadMoreMode.Auto;
        list.LoadMoreTemplate = FixedLoadMore();
        list.LoadMoreCommand = new Command(_ => { });
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.True(list.IsLoadMoreActive); // the end shows: the list loads
        Assert.Same(context, ((BindableObject)((SkUiContentView)list.Items.LoadMoreRow!).Content!).BindingContext);
    }

    [Fact]
    public void ACustomListGetsLoadMoreFromTheEngine()
    {
        var list = new NumberList(3);
        list.SetLoadMoreMode(SkUiLoadMoreMode.Auto).SetLoadMoreCommandParameter("page").SetLoadMoreCommand(new Command(_ => list.Add(2)));
        var scroller = new SkUiScrollView { Content = list, Overscroll = SkUiOverscrollMode.None };
        SkUiTestHelpers.Arrange(scroller, 300, 500);
        Assert.True(list.IsLoadMoreActive);
        Assert.Equal(5, list.ItemCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.SetLoadMoreMode((SkUiLoadMoreMode)42));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.SetLoadMorePosition((SkUiLoadMorePosition)42));
    }

    /// <summary>A list of its own on the engine: <paramref name="count"/> boxes, more added by <see cref="Add"/>.</summary>
    private sealed class NumberList : SkUiVirtualVerticalStackLayoutBase
    {
        public NumberList(int count) => ResetItems(count);

        public void Add(int more) => InsertItems(ItemCount, more);

        protected override ISkUiView CreateItemView(int index, object? recycleKey) => new SkUiBox { HeightRequest = RowHeight };
    }
}
