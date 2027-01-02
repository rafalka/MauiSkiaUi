using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using MauiSkiaUi.DataGrid;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Loading more at the end of <see cref="SkUiDataGrid"/>'s rows, and its empty view. Places are read from the semantics tree, which has
/// them as they show. In the global collection: keyboard or pointer is process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class DataGridLoadMoreTests : IDisposable
{
    private const int Width = 400, Height = 444; // ten rows
    private const double RowHeight = 40, HeaderHeight = 44;
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();
    private TimeSpan _time;

    public void Dispose() { _dispatcher.Dispose(); _font.Dispose(); }

    private sealed class Command(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => execute(parameter);
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs IsLoadingChanged = new(nameof(IsLoading));
        public bool IsLoading { get; set { field = value; PropertyChanged?.Invoke(this, IsLoadingChanged); } }
        public string Message => "Nobody here";
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static ObservableCollection<string> Items(int count) => [.. Enumerable.Range(0, count).Select(static index => $"r{index}")];

    private static void Add(ObservableCollection<string> items, int count)
    {
        for (var index = 0; index < count; index++)
            items.Add($"r{items.Count}");
    }

    private static SkUiDataGrid Create(System.Collections.IEnumerable? items, int columns = 8, int frozen = 1)
    {
        var grid = new SkUiDataGrid { FrozenColumnCount = frozen, RowHeight = RowHeight, HeaderHeight = HeaderHeight, Background = Colors.White, ItemsSource = items };
        for (var column = 0; column < columns; column++)
        {
            var index = column;
            grid.AddColumn(new SkUiDataGridColumn().SetHeader($"H{index}").SetWidth(100).SetValue(item => $"{item}:{index}"));
        }
        grid.Rows.PrefetchBudget = TimeSpan.FromSeconds(10);
        grid.Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Never;
        grid.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        return grid;
    }

    private static SkUiTestSurface Show(SkUiView root)
    {
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return surface;
    }

    private void Tap(SkUiView root, Point at)
    {
        root.Touch(new(97_001, SkUiTouchAction.Pressed, at, _time));
        root.Touch(new(97_001, SkUiTouchAction.Released, at, _time + TimeSpan.FromMilliseconds(30)));
        _time += TimeSpan.FromSeconds(2);
    }

    private void Drag(SkUiView root, Point from, Point to)
    {
        root.Touch(new(97_001, SkUiTouchAction.Pressed, from, _time));
        for (var step = 1; step <= 6; step++)
            root.Touch(new(97_001, SkUiTouchAction.Moved, new Point(from.X + (to.X - from.X) * step / 6, from.Y + (to.Y - from.Y) * step / 6), _time += TimeSpan.FromMilliseconds(100)));
        root.Touch(new(97_001, SkUiTouchAction.Released, to, _time += TimeSpan.FromMilliseconds(300)));
        _time += TimeSpan.FromSeconds(2);
    }

    /// <summary>Where the element with a text shows, or <c>null</c>.</summary>
    private static Rect? PlaceOf(SkUiView root, string text) => SkUiSemanticsTree.Build(root).Flatten().SingleOrDefault(node => node.Label == text)?.Bounds;

    private static void AssertCentered(Rect? place)
    {
        Assert.NotNull(place);
        Assert.Equal(Width / 2d, place.Value.Center.X, 0.6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheButtonIsAfterTheLastRowAndStaysInViewWhileTheColumnsScroll(bool rightToLeft)
    {
        var items = Items(3);
        var canLoad = true;
        object? parameter = null;
        var command = new Command(value => parameter = value, () => canLoad);
        var grid = Create(items).SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(command).SetLoadMoreCommandParameter("next");
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var events = new List<object?>();
        grid.LoadingMore += (sender, _) => events.Add(sender);
        using var surface = Show(grid);
        var place = PlaceOf(grid, "Load more");
        AssertCentered(place);
        Assert.InRange(place!.Value.Top, HeaderHeight + 3 * RowHeight, HeaderHeight + 4 * RowHeight);

        foreach (var x in new[] { 150d, 400, 0 })
        {
            grid.Scroller.ScrollTo(x, 0);
            surface.Frame();
            Assert.Equal(place, PlaceOf(grid, "Load more"));
        }

        Tap(grid, place.Value.Center);
        Assert.Equal(("next", true), (parameter, grid.IsLoadMoreActive));
        Assert.Same(grid, Assert.Single(events));
        surface.Frame();
        Assert.Null(PlaceOf(grid, "Load more")); // a spinner
        grid.LoadMore();
        Assert.Single(events); // it is loading

        Add(items, 2);
        grid.IsLoadMoreActive = false;
        surface.Frame();
        Assert.Equal(place.Value.Offset(0, 2 * RowHeight), PlaceOf(grid, "Load more"));

        canLoad = false;
        command.Raise();
        surface.Frame();
        Assert.Null(PlaceOf(grid, "Load more"));
        Assert.Equal(5 * RowHeight, grid.Rows.DesiredSize.Height, 0.01);
    }

    [Fact]
    public void AHandlerThatComesAfterTheModeShowsTheButton()
    {
        var grid = Create(Items(3)).SetLoadMoreMode(SkUiLoadMoreMode.Manual);
        using var surface = Show(grid);
        Assert.Null(PlaceOf(grid, "Load more")); // nothing would load
        grid.LoadingMore += OnLoading;
        surface.Frame();
        Assert.NotNull(PlaceOf(grid, "Load more"));
        grid.LoadingMore -= OnLoading;
        surface.Frame();
        Assert.Null(PlaceOf(grid, "Load more"));

        static void OnLoading(object? sender, EventArgs args) { }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AutoLoadsPagesUntilTheyFillTheGridAndThenAtTheEnd(bool byEvent)
    {
        var items = new ObservableCollection<string>();
        var grid = Create(items).SetLoadMoreMode(SkUiLoadMoreMode.Auto);
        var pages = 0;
        if (byEvent)
            grid.LoadingMore += (_, _) => pages++;
        else
            grid.LoadMoreCommand = new Command(_ => pages++);
        using var surface = Show(grid);
        Assert.Equal((1, true), (pages, grid.IsLoadMoreActive)); // the first one, without any row

        for (var page = 2; page <= 3; page++)
        {
            Add(items, 6);
            surface.Frame();
            Assert.Equal(page - 1, pages); // not again while it loads
            grid.IsLoadMoreActive = false;
            surface.Frame();
        }
        Assert.Equal((2, false), (pages, grid.IsLoadMoreActive)); // twelve rows are more than show

        grid.Scroller.ScrollTo(0, 2 * RowHeight);
        surface.Frame();
        Assert.Equal((3, true), (pages, grid.IsLoadMoreActive));
    }

    /// <summary>Another list is another end: also one as short as the last.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AutoAsksAgainForAnotherList(int count)
    {
        var pages = 0;
        var grid = Create(Items(count)).SetLoadMoreMode(SkUiLoadMoreMode.Auto);
        grid.LoadingMore += (_, _) => pages++;
        using var surface = Show(grid);
        for (var page = 1; page <= 3; page++)
        {
            Assert.Equal(page, pages);
            grid.IsLoadMoreActive = false; // an empty answer
            surface.Frame();
            Assert.Equal(page, pages);
            grid.ItemsSource = Items(count);
            surface.Frame();
        }
    }

    [Fact]
    public void AutoLoadsOnWhenTheFilterKeepsAWholePageOut()
    {
        var items = Items(0);
        var pages = 0;
        var grid = Create(items).SetFilter(static item => item is "r35").SetLoadMoreMode(SkUiLoadMoreMode.Auto);
        var command = new Command(_ => pages++, () => pages < 5);
        grid.LoadMoreCommand = command;
        using var surface = Show(grid);
        for (var page = 1; page <= 5; page++)
        {
            Assert.Equal((page, true), (pages, grid.IsLoadMoreActive));
            Add(items, 10);
            grid.IsLoadMoreActive = false;
            surface.Frame();
        }
        Assert.Equal((5, 1, false), (pages, grid.RowCount, grid.IsLoadMoreActive)); // no more to load

        // An empty answer is not asked again.
        pages = 0;
        command.Raise();
        surface.Frame();
        Assert.Equal(1, pages);
        grid.IsLoadMoreActive = false;
        surface.Frame();
        surface.Frame();
        Assert.Equal(1, pages);
    }

    /// <summary>The app adds the items at once, in the handler.</summary>
    [Fact]
    public void AutoLoadsOnWithItemsThatAreThereAtOnce()
    {
        var items = Items(0);
        var pages = 0;
        var grid = Create(items).SetFilter(static item => item is "r35").SetLoadMoreMode(SkUiLoadMoreMode.Auto);
        grid.LoadMoreCommand = new Command(_ =>
        {
            pages++;
            Add(items, 10);
            grid.IsLoadMoreActive = false;
        }, () => pages < 5);
        using var surface = Show(grid);
        for (var frame = 0; frame < 6; frame++)
            surface.Frame();
        Assert.Equal((5, 1, false), (pages, grid.RowCount, grid.IsLoadMoreActive));
    }

    [Fact]
    public void AutoOnUserScrollWaitsForADrag()
    {
        var pages = 0;
        var grid = Create(Items(12)).SetLoadMoreMode(SkUiLoadMoreMode.AutoOnUserScroll).SetLoadMoreCommand(new Command(_ => pages++));
        grid.Scroller.Overscroll = SkUiOverscrollMode.None;
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(0, 2 * RowHeight);
        surface.Frame();
        Assert.Equal(0, pages);
        Drag(grid, new Point(200, 100), new Point(200, 300));
        surface.Frame();
        Drag(grid, new Point(200, 300), new Point(200, 100));
        surface.Frame();
        Assert.Equal(1, pages);

        grid.IsLoadMoreActive = false;
        grid.ItemsSource = Items(12); // another list
        surface.Frame();
        grid.Scroller.ScrollTo(0, 0);
        surface.Frame();
        grid.Scroller.ScrollTo(0, 2 * RowHeight);
        surface.Frame();
        Assert.Equal(1, pages);
    }

    [Fact]
    public void TheGridsOwnValueKeepsABinding()
    {
        var model = new Model();
        var grid = Create(Items(3)).SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(new Command(static _ => { }));
        grid.BindingContext = model;
        grid.SetBinding(SkUiDataGrid.IsLoadMoreActiveProperty, new Binding(nameof(Model.IsLoading), BindingMode.OneWay));
        using var surface = Show(grid);
        grid.LoadMore();
        Assert.Equal((true, false), (grid.IsLoadMoreActive, model.IsLoading));
        model.IsLoading = true;
        model.IsLoading = false;
        Assert.False(grid.IsLoadMoreActive);
        model.IsLoading = true; // the app loads by itself
        Assert.True(grid.Rows.IsLoadMoreActive);

        grid.SetBinding(SkUiDataGrid.IsLoadMoreActiveProperty, new Binding(nameof(Model.IsLoading)));
        model.IsLoading = false;
        grid.LoadMore();
        Assert.True(model.IsLoading);
    }

    [Fact]
    public void AViewOfTheAppsLoadsByATapBesideItsButtons()
    {
        var (loads, clicks, created) = (0, 0, 0);
        var grid = Create(Items(3)).SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(new Command(_ => loads++));
        grid.BindingContext = new Model();
        grid.LoadMoreTemplate = new DataTemplate(() =>
        {
            created++;
            var label = new SkUiLabel { HeightRequest = 30, FontFamily = SkUiTestHelpers.BundledFontFamily };
            label.SetBinding(SkUiLabel.TextProperty, nameof(Model.Message));
            var button = new SkUiButton { Text = "Own", HeightRequest = 30, WidthRequest = 100, HorizontalOptions = LayoutOptions.End };
            button.Clicked += (_, _) => clicks++;
            return new SkUiVerticalStackLayout { Children = { label, button } };
        });
        using var surface = Show(grid);
        grid.Scroller.ScrollTo(300, 0);
        surface.Frame();
        var top = HeaderHeight + 3 * RowHeight;
        Assert.Equal(new Rect(300, top + 30, 100, 30), PlaceOf(grid, "Own")); // as wide as the grid
        Tap(grid, new Point(350, top + 45));
        Assert.Equal((0, 1), (loads, clicks));
        Tap(grid, new Point(100, top + 15));
        Assert.Equal((1, 1), (loads, clicks));
        Tap(grid, new Point(100, top + 15));
        Assert.Equal((1, 1, 1), (loads, clicks, created)); // loading; the view stays

        grid.IsLoadMoreActive = false;
        grid.LoadMoreTemplate = null;
        surface.Frame();
        AssertCentered(PlaceOf(grid, "Load more"));
        Assert.Null(PlaceOf(grid, "Own"));
        grid.LoadMoreMode = SkUiLoadMoreMode.None;
        surface.Frame();
        Assert.Null(PlaceOf(grid, "Load more"));
        Assert.Throws<InvalidOperationException>(() => grid.LoadMoreTemplate = new DataTemplate(static () => new Label()));
    }

    [Fact]
    public async Task ScrollingToARowMindsTheRowAfterTheLast()
    {
        var grid = Create(Items(30)).SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(new Command(static _ => { }));
        using var surface = Show(grid);
        var viewport = grid.Scroller.ViewportSize.Height;
        await grid.ScrollToAsync(29, rowPosition: ScrollToPosition.MakeVisible, animated: false);
        Assert.Equal(30 * RowHeight - viewport, grid.Scroller.ScrollY, 0.01);
        await grid.ScrollToAsync(29, rowPosition: ScrollToPosition.Start, animated: false);
        Assert.Equal(grid.Scroller.ContentSize.Height - viewport, grid.Scroller.ScrollY, 0.01);
        Assert.True(grid.Scroller.ContentSize.Height > 30 * RowHeight);

        // The rows alone would fit.
        grid.ItemsSource = Items(10);
        surface.Frame();
        await grid.ScrollToAsync(9, rowPosition: ScrollToPosition.Start, animated: false);
        Assert.True(grid.Scroller.ScrollY > 0);
        await grid.ScrollToAsync(0, rowPosition: ScrollToPosition.MakeVisible, animated: false);
        Assert.Equal(0, grid.Scroller.ScrollY, 0.01);
    }

    [Fact]
    public void TheButtonIsTheNextTabStopAndGivesTheKeysBackToTheRows()
    {
        var items = Items(3);
        var loads = 0;
        var grid = Create(items).SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(new Command(_ => loads++));
        using var surface = Show(grid);
        Assert.True(grid.Focus());
        foreach (var key in new[] { SkUiKey.End, SkUiKey.End, SkUiKey.Right, SkUiKey.Right, SkUiKey.Right, SkUiKey.Right, SkUiKey.Right })
            grid.FocusManager.KeyDown(key);
        surface.Frame();
        var offset = grid.Scroller.ScrollX;
        Assert.True(offset > 0);
        Assert.Equal(2, grid.CurrentCell?.RowIndex);
        Assert.True(grid.FocusManager.KeyDown(SkUiKey.Tab));
        surface.Frame();
        Assert.False(grid.IsFocused);
        Assert.Equal(offset, grid.Scroller.ScrollX); // it is in view
        Assert.True(grid.FocusManager.KeyDown(SkUiKey.Enter));
        Assert.Equal((1, true), (loads, grid.IsFocused));
        Add(items, 1);
        grid.IsLoadMoreActive = false;
        surface.Frame();
        grid.FocusManager.KeyDown(SkUiKey.Down);
        Assert.Equal(3, grid.CurrentCell?.RowIndex);
    }

    /// <summary>In a grid as tall as its rows, the scroller around it says when the end shows.</summary>
    [Fact]
    public void AutoLoadsByTheScrollerAroundTheGrid()
    {
        var pages = 0;
        var items = Items(20);
        var grid = Create(items).SetLoadMoreMode(SkUiLoadMoreMode.Auto).SetLoadMoreCommand(new Command(_ => pages++));
        var page = new SkUiScrollView { Background = Colors.White, VerticalScrollBarVisibility = ScrollBarVisibility.Never, Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 300 }, grid } } };
        using var surface = Show(page);
        Assert.Equal(0, pages);
        page.ScrollTo(0, page.ContentSize.Height - Height);
        surface.Frame();
        Assert.Equal(1, pages);
        var height = grid.Height;
        surface.Frame();
        Add(items, 20);
        grid.IsLoadMoreActive = false;
        surface.Frame();
        Assert.Equal((1, HeaderHeight + 40 * RowHeight), (pages, grid.Height));
        Assert.True(height >= HeaderHeight + 20 * RowHeight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEmptyViewTakesThePlaceOfTheRowsAndStaysInView(bool rightToLeft)
    {
        var items = Items(0);
        var label = new SkUiLabel { Text = "No orders", FontFamily = SkUiTestHelpers.BundledFontFamily, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        var grid = Create(items).SetEmptyView(label);
        grid.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = Show(grid);
        var place = PlaceOf(grid, "No orders");
        AssertCentered(place);
        Assert.Equal(HeaderHeight + (Height - HeaderHeight) / 2, place!.Value.Center.Y, 0.6);
        Assert.NotNull(PlaceOf(grid, "H1"));

        // A drag on it scrolls the columns; it stays.
        var before = grid.Scroller.ScrollX;
        var by = rightToLeft ? 150 : -150;
        Drag(grid, place.Value.Center, place.Value.Center.Offset(by, 0));
        surface.Frame();
        Assert.True(Math.Abs(grid.Scroller.ScrollX - before) > 50);
        Assert.Equal(place, PlaceOf(grid, "No orders"));

        items.Add("r0");
        surface.Frame();
        Assert.Null(PlaceOf(grid, "No orders"));
        grid.Filter = static _ => false;
        surface.Frame();
        Assert.Equal(place, PlaceOf(grid, "No orders"));
        grid.Filter = null;
        surface.Frame();
        Assert.Null(PlaceOf(grid, "No orders"));
        items.Clear();
        surface.Frame();
        Assert.Equal(place, PlaceOf(grid, "No orders"));
        grid.EmptyView = null;
        surface.Frame();
        Assert.Null(PlaceOf(grid, "No orders"));
        Assert.Null(label.Parent);
    }

    [Fact]
    public void TheEmptyViewWaitsForThePageThatLoads()
    {
        var grid = Create(Items(0)).SetEmptyView(new SkUiLabel { Text = "No orders", FontFamily = SkUiTestHelpers.BundledFontFamily });
        grid.SetLoadMoreMode(SkUiLoadMoreMode.Auto).SetLoadMoreCommand(new Command(static _ => { }));
        using var surface = Show(grid);
        Assert.Equal((true, null), (grid.IsLoadMoreActive, PlaceOf(grid, "No orders")));
        grid.IsLoadMoreActive = false; // there was none
        surface.Frame();
        Assert.Equal(HeaderHeight, PlaceOf(grid, "No orders")?.Top);

        // With a button to load by, it is below it.
        grid.LoadMoreMode = SkUiLoadMoreMode.Manual;
        surface.Frame();
        Assert.True(PlaceOf(grid, "No orders")?.Top >= PlaceOf(grid, "Load more")?.Bottom);
    }

    [Fact]
    public void TheEmptyViewGivesAGridOnAPageItsHeight()
    {
        var items = Items(0);
        var grid = Create(items).SetEmptyView(new SkUiBox { HeightRequest = 120 });
        using var surface = Show(new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { grid } } });
        Assert.Equal(HeaderHeight + 120, grid.Height);
        Add(items, 2);
        surface.Frame();
        Assert.Equal(HeaderHeight + 2 * RowHeight, grid.Height);
    }

    [Fact]
    public void TheEmptyViewFollowsTheWidthOfTheGrid()
    {
        var view = new SkUiBox { HeightRequest = 20 };
        foreach (var columns in new[] { 2, 8 }) // narrower and wider than the grid
        {
            var grid = Create(Items(0), columns).SetEmptyView(view);
            grid.HorizontalOptions = LayoutOptions.Start;
            grid.WidthRequest = 300;
            using var surface = Show(new SkUiContentView { Content = grid });
            Assert.Equal(300, view.Width);
            grid.WidthRequest = 350;
            surface.Frame();
            Assert.Equal(350, view.Width);
            grid.EmptyView = null;
        }
    }

    private sealed class Selector(DataTemplate first, DataTemplate second) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item is Model ? second : first;
    }

    [Fact]
    public void ATemplateMakesTheEmptyViewWhenItIsNeeded()
    {
        var created = 0;
        var items = Items(1);
        var bound = new DataTemplate(() =>
        {
            created++;
            var label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily };
            label.SetBinding(SkUiLabel.TextProperty, nameof(Model.Message));
            return label;
        });
        var grid = Create(items).SetEmptyViewTemplate(new Selector(new DataTemplate(static () => new SkUiLabel { Text = "First", FontFamily = SkUiTestHelpers.BundledFontFamily }), bound));
        using var surface = Show(new SkUiContentView { Content = grid }); // made once it is in a tree
        items.Clear();
        surface.Frame();
        Assert.NotNull(PlaceOf(grid, "First"));
        Assert.Equal(0, created);
        grid.BindingContext = new Model();
        surface.Frame();
        Assert.Equal((null, 1), (PlaceOf(grid, "First"), created));
        Assert.NotNull(PlaceOf(grid, "Nobody here"));
        items.Add("r0");
        items.Clear();
        surface.Frame();
        Assert.Equal(1, created); // kept
        grid.EmptyView = new SkUiLabel { Text = "Mine", FontFamily = SkUiTestHelpers.BundledFontFamily };
        surface.Frame();
        Assert.Equal((null, true), (PlaceOf(grid, "Nobody here"), PlaceOf(grid, "Mine") is not null));
        grid.EmptyView = null;
        surface.Frame();
        Assert.NotNull(PlaceOf(grid, "Nobody here"));
        Assert.Throws<InvalidOperationException>(() => grid.EmptyViewTemplate = new DataTemplate(static () => new Label()));
    }

    [Fact]
    public void ValuesAreChecked()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiDataGrid().SetLoadMoreMode((SkUiLoadMoreMode)9));
        var converter = TypeDescriptor.GetProperties(typeof(SkUiDataGrid))[nameof(SkUiDataGrid.EmptyView)]!.Converter;
        Assert.Equal("None", Assert.IsType<SkUiLabel>(converter.ConvertFrom("None")).Text);
    }

    [Theory]
    [InlineData(SkUiLoadMoreMode.Manual)]
    [InlineData(SkUiLoadMoreMode.AutoOnUserScroll)]
    [InlineData(SkUiLoadMoreMode.None)]
    public void AnotherModeTakesBackWhatAutoWasAboutToLoad(SkUiLoadMoreMode mode)
    {
        var loads = 0;
        var grid = Create(Items(2)).SetLoadMoreMode(SkUiLoadMoreMode.Auto);
        grid.LoadingMore += (_, _) => loads++;
        grid.LoadMoreMode = mode;
        using var surface = Show(grid);
        surface.Frame();
        Assert.Equal(0, loads);
    }

    private sealed class LateSelector(DataTemplate template) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item is null ? null! : template;
    }

    [Fact]
    public void ASelectorCanChooseTheEmptyViewOnceTheContextIsThere()
    {
        var grid = Create(Items(0)).SetEmptyViewTemplate(new LateSelector(new DataTemplate(static () => new SkUiLabel { Text = "Empty", FontFamily = SkUiTestHelpers.BundledFontFamily })));
        using var surface = Show(new SkUiContentView { Content = grid });
        Assert.Null(PlaceOf(grid, "Empty"));
        grid.BindingContext = new Model();
        surface.Frame();
        Assert.NotNull(PlaceOf(grid, "Empty"));
    }
}
