using System.Collections.ObjectModel;
using System.Windows.Input;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// FR-22 <see cref="SkUiCollectionView"/> (Phase B2): items on the FR-21 engine, header and footer (scrolled and sticky), the
/// empty view, single selection and its visual state, item taps versus tappable views inside items, the load-more threshold,
/// scrolling to an item, and pull-to-refresh.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class CollectionViewTests
{
    private static long _pointer = 120_000;

    private sealed record Row(int Index, double Height = 50);

    private sealed class RowView : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is Row row)
                HeightRequest = row.Height;
        }
    }

    private static ObservableCollection<Row> Rows(int count) => new(Enumerable.Range(0, count).Select(index => new Row(index)));

    private static SkUiCollectionView List(IEnumerable<Row>? rows, Func<SkUiView>? template = null)
    {
        var list = new SkUiCollectionView
        {
            ItemsSource = rows,
            ItemTemplate = new DataTemplate(() => template?.Invoke() ?? new RowView()),
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None
        };
        list.RowsLayout.PrefetchBudget = TimeSpan.FromSeconds(10);
        return list;
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    private static void Drag(SkUiView root, Point from, Point to, bool release = true, int steps = 6)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromMilliseconds(0)));
        for (var step = 1; step <= steps; step++)
        {
            var point = new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            root.Touch(new(id, SkUiTouchAction.Moved, point, TimeSpan.FromMilliseconds(step * 100)));
        }
        if (release)
            root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(steps * 100 + 300)));
    }

    /// <summary>Where a view shows in the list (sticky parts, scrolled content).</summary>
    private static Rect OnScreen(SkUiCollectionView list, View view)
    {
        var x = view.Frame.X;
        var y = view.Frame.Y;
        for (var parent = view.Parent as View; parent is not null && !ReferenceEquals(parent, list); parent = parent.Parent as View)
        {
            x += parent.Frame.X;
            y += parent.Frame.Y;
            if (parent is SkUiScrollView scroller)
                y -= scroller.ScrollY;
        }
        return new Rect(x, y, view.Frame.Width, view.Frame.Height);
    }

    private sealed class Command(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => execute(parameter);
    }

    #region Items, header, footer, empty view

    [Fact]
    public void ItemsAreVirtualizedBelowAScrolledHeaderAndAboveTheFooter()
    {
        var header = new SkUiBox { HeightRequest = 80 };
        var footer = new SkUiBox { HeightRequest = 40 };
        var list = List(Rows(10_000));
        list.Header = header;
        list.Footer = footer;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal(new Rect(0, 0, 300, 80), OnScreen(list, header));
        Assert.Equal(new Rect(0, 80, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));
        Assert.Equal(0, list.FirstVisibleIndex);
        Assert.Equal(8, list.LastVisibleIndex); // 80 + 9 · 50 > 500
        var (_, last) = list.RowsLayout.RealizedRange;
        Assert.InRange(last, 9, 40);
        Assert.Equal(80 + 10_000 * 50 + 40, list.ScrollView.ContentSize.Height);

        // The header scrolls away with the items; the footer follows the last item.
        list.ScrollView.ScrollTo(0, 80 + 100 * 50);
        Assert.Equal(-80 - 100 * 50, OnScreen(list, header).Y);
        Assert.Equal(100, list.FirstVisibleIndex);
        list.ScrollView.ScrollTo(0, list.ScrollView.ContentSize.Height);
        Assert.Equal(new Rect(0, 460, 300, 40), OnScreen(list, footer));
    }

    [Fact]
    public void ItemsScrollBehindStickyPartsButAreNotCoveredAtTheStartOrTheEnd()
    {
        var header = new SkUiBox { HeightRequest = 50, Margin = new Thickness(10, 5) };
        var footer = new SkUiBox { HeightRequest = 40 };
        var list = List(Rows(1000));
        list.SetHeader(header, sticky: true).SetFooter(footer, sticky: true);
        SkUiTestHelpers.Arrange(list, 300, 500);

        // The list fills the view; the sticky parts are drawn over it.
        Assert.Equal(new Rect(0, 0, 300, 500), list.ScrollView.Frame);
        Assert.Equal(new Rect(10, 5, 280, 50), OnScreen(list, header));
        Assert.Equal(new Rect(0, 460, 300, 40), OnScreen(list, footer));
        // At the start the first item is below the header (margins included), at the end the last one above the footer.
        Assert.Equal(new Rect(0, 60, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));
        Assert.Equal(60 + 1000 * 50 + 40, list.ScrollView.ContentSize.Height);
        list.ScrollView.ScrollTo(0, list.ScrollView.ContentSize.Height);
        Assert.Equal(460, OnScreen(list, (View)list.GetRealizedView(999)!).Bottom);

        // Behind the sticky parts items are realized (they show through), and scrolling moves the items only.
        list.ScrollView.ScrollTo(0, 5000);
        Assert.Equal(new Rect(10, 5, 280, 50), OnScreen(list, header));
        Assert.Equal(98, list.FirstVisibleIndex); // 5000 - 60 = item 98.8 at the top of the view
        Assert.NotNull(list.GetRealizedView(98));

        // Scrolling to an item places it in the uncovered band.
        list.ScrollToIndex(300, ScrollToPosition.Start, animated: false);
        Assert.Equal(60, OnScreen(list, (View)list.GetRealizedView(300)!).Y);
        list.ScrollToIndex(300, ScrollToPosition.End, animated: false);
        Assert.Equal(460, OnScreen(list, (View)list.GetRealizedView(300)!).Bottom);
        list.ScrollToIndex(292, ScrollToPosition.MakeVisible, animated: false); // under the header now
        Assert.Equal(60, OnScreen(list, (View)list.GetRealizedView(292)!).Y);
        var offset = list.ScrollY;
        list.ScrollToIndex(295, ScrollToPosition.MakeVisible, animated: false); // fully uncovered: no scroll
        Assert.Equal(offset, list.ScrollY);

        // A tap on the header does not reach the item behind it.
        list.SelectionMode = SkUiSelectionMode.Single;
        Tap(list, new Point(150, 30));
        Assert.Null(list.SelectedItem);
        Tap(list, new Point(150, 85));
        Assert.Equal(292, ((Row)list.SelectedItem!).Index);
        // A drag on the header scrolls the list.
        var before = list.ScrollY;
        Drag(list, new Point(150, 50), new Point(150, 10));
        Assert.Equal(before + 40, list.ScrollY, 1);
        // So does the wheel over it.
        before = list.ScrollY;
        list.Touch(new(0, SkUiTouchAction.Wheel, new Point(150, 30), WheelDelta: -80));
        Assert.Equal(before + 80, list.ScrollY, 1);

        // Switching to scrolled moves the same header into the scroller, which loses its top inset.
        list.IsStickyHeader = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.IsType<SkUiContentView>(((Element)header).Parent);
        Assert.NotSame(list, ((Element)header).Parent.Parent);
        Assert.Equal(60 + 1000 * 50 + 40, list.ScrollView.ContentSize.Height);
        Assert.Equal((0d, 40d), list.ScrollView.Insets);
    }

    [Fact]
    public void HeaderAndFooterHostsAreCreatedOnlyWhenTheyShowAView()
    {
        var list = List(Rows(20));
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal((false, false, false, false), list.CreatedHosts);
        Assert.Equal((0d, 0d), list.ScrollView.Insets);
        Assert.Equal(new Rect(0, 0, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));

        // Sticky without a view: nothing yet.
        list.IsStickyHeader = true;
        Assert.Equal((false, false, false, false), list.CreatedHosts);

        var header = new SkUiBox { HeightRequest = 40 };
        list.Header = header;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal((true, false, false, false), list.CreatedHosts);
        Assert.Equal(new Rect(0, 40, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));

        list.IsStickyHeader = false;
        list.Footer = new SkUiBox { HeightRequest = 30 };
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal((true, false, true, true), list.CreatedHosts);
        Assert.Equal(new Rect(0, 40, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));
        Assert.Equal(40 + 20 * 50 + 30, list.ScrollView.ContentSize.Height);

        // Hosts stay once created, and are reused.
        var host = ((Element)header).Parent;
        list.Header = null;
        list.Header = header;
        Assert.Same(host, ((Element)header).Parent);
    }

    [Fact]
    public void TheScrollBarRunsBesideTheUncoveredBand()
    {
        var list = List(Rows(100));
        list.VerticalScrollBarVisibility = ScrollBarVisibility.Always;
        list.SetHeader(new SkUiBox { HeightRequest = 60 }, sticky: true).SetFooter(new SkUiBox { HeightRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var bar = ((ISkUiScrollHost)list.ScrollView).Scroller.ScrollBars.Vertical!;
        var margin = SkUiLook.Current.ScrollBarMargin;
        Assert.Equal(60 + margin, bar.Frame.Y);
        Assert.Equal(400 - 2 * margin, bar.Frame.Height);
    }

    [Fact]
    public void TheEmptyViewFillsTheListWhileThereAreNoItems()
    {
        var rows = new ObservableCollection<Row>();
        var created = 0;
        var list = List(rows);
        list.Header = new SkUiBox { HeightRequest = 50 };
        list.EmptyViewTemplate = new DataTemplate(() => { created++; return new SkUiLabel { Text = "Nothing here" }; });
        var page = new SkUiContentView { Content = list };
        SkUiTestHelpers.Arrange(page, 300, 500);

        Assert.True(list.IsEmpty);
        Assert.Equal(1, created);
        var empty = (View)list.EmptyView!;
        Assert.Equal(new Rect(0, 50, 300, 450), OnScreen(list, empty));

        rows.Add(new Row(0));
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.False(list.IsEmpty);
        Assert.False(((View)empty.Parent).IsVisible);
        Assert.Equal(new Rect(0, 50, 300, 50), OnScreen(list, (View)list.GetRealizedView(0)!));

        // The template's view is kept for the next time the list is empty; a null source is empty too.
        list.ItemsSource = null;
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.True(list.IsEmpty);
        Assert.Same(empty, list.EmptyView);
        Assert.Equal(1, created);
    }

    [Fact]
    public void WithoutAnEmptyViewTheFooterFollowsTheHeaderOfAnEmptyList()
    {
        // Issue #87: an empty list with no empty view took the leftover height and pushed the footer to the bottom.
        var list = List(new ObservableCollection<Row>());
        list.Header = new SkUiBox { HeightRequest = 50 };
        var footer = new SkUiBox { HeightRequest = 40 };
        list.Footer = footer;
        var page = new SkUiContentView { Content = list };
        SkUiTestHelpers.Arrange(page, 300, 500);

        Assert.True(list.IsEmpty);
        Assert.False(list.ShowsEmptyView);
        Assert.Equal(new Rect(0, 50, 300, 40), OnScreen(list, footer));

        // An empty view set later fills the space between them; cleared, the footer comes back up.
        list.EmptyView = new SkUiLabel { Text = "Nothing here" };
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.True(list.ShowsEmptyView);
        Assert.Equal(new Rect(0, 460, 300, 40), OnScreen(list, footer));

        list.EmptyView = null;
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.False(list.ShowsEmptyView);
        Assert.Equal(new Rect(0, 50, 300, 40), OnScreen(list, footer));

        // A template selector that picks no template makes no empty view either.
        list.EmptyViewTemplate = new NoTemplateSelector();
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.Null(list.EmptyView);
        Assert.False(list.ShowsEmptyView);
        Assert.Equal(new Rect(0, 50, 300, 40), OnScreen(list, footer));
    }

    private sealed class NoTemplateSelector : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => null!;
    }

    [Fact]
    public void HeaderTemplatesBindToTheListsContext()
    {
        var list = List(Rows(3));
        list.HeaderTemplate = new DataTemplate(() =>
        {
            var label = new SkUiLabel();
            label.SetBinding(SkUiLabel.TextProperty, ".");
            return label;
        });
        var page = new SkUiContentView { Content = list, BindingContext = "Orders" };
        SkUiTestHelpers.Arrange(page, 300, 500);
        Assert.Equal("Orders", ((SkUiLabel)list.Header!).Text);

        // Making it sticky moves the template's header; a new template still replaces it.
        var header = list.Header;
        list.IsStickyHeader = true;
        Assert.Same(header, list.Header);
        list.HeaderTemplate = new DataTemplate(() => new SkUiBox());
        Assert.IsType<SkUiBox>(list.Header);
    }

    #endregion

    #region Selection and taps

    [Fact]
    public void TapsSelectAnItemAndRaiseTheEventsInOrder()
    {
        var rows = Rows(100);
        var list = List(rows);
        list.SelectionMode = SkUiSelectionMode.Single;
        var log = new List<string>();
        list.SelectionChanging += (_, args) => log.Add($"changing {(args.PreviousItem as Row)?.Index} -> {(args.CurrentItem as Row)?.Index}");
        list.SelectionChangedCommand = new Command(_ => log.Add("command"));
        list.SelectionChanged += (_, args) => log.Add($"changed {(args.PreviousItem as Row)?.Index} -> {(args.CurrentItem as Row)?.Index}");
        list.ItemTapped += (_, args) => log.Add($"tapped {args.Index}");
        list.ItemTappedCommand = new Command(parameter => log.Add($"tap command {((Row)parameter!).Index}"));
        SkUiTestHelpers.Arrange(list, 300, 500);

        Tap(list, new Point(100, 125)); // item 2
        Assert.Same(rows[2], list.SelectedItem);
        Assert.Equal(["changing  -> 2", "command", "changed  -> 2", "tapped 2", "tap command 2"], log);

        // Single: tapping the selected item keeps it.
        log.Clear();
        Tap(list, new Point(100, 125));
        Assert.Same(rows[2], list.SelectedItem);
        Assert.Equal(["tapped 2", "tap command 2"], log);

        // SingleDeselect: it clears it.
        list.SelectionMode = SkUiSelectionMode.SingleDeselect;
        log.Clear();
        Tap(list, new Point(100, 125));
        Assert.Null(list.SelectedItem);
        Assert.Equal(["changing 2 -> ", "command", "changed 2 -> ", "tapped 2", "tap command 2"], log);
    }

    [Fact]
    public void SelectionChangingCanCancelATapsSelection()
    {
        var rows = Rows(10);
        var list = List(rows);
        list.SelectionMode = SkUiSelectionMode.Single;
        list.SelectedItem = rows[0];
        list.SelectionChanging += (_, args) => args.Cancel = true;
        var tapped = 0;
        list.ItemTapped += (_, _) => tapped++;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Tap(list, new Point(100, 75));
        Assert.Same(rows[0], list.SelectedItem);
        Assert.Equal(1, tapped);
    }

    [Fact]
    public void WithoutSelectionItemsStillReportTapsAndModeNoneClearsTheSelection()
    {
        var rows = Rows(10);
        var list = List(rows);
        object? tapped = null;
        list.ItemTapped += (_, args) => tapped = args.Item;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Tap(list, new Point(100, 175));
        Assert.Same(rows[3], tapped);
        Assert.Null(list.SelectedItem);

        list.SelectionMode = SkUiSelectionMode.Single;
        list.SelectedItem = rows[1];
        list.SelectionMode = SkUiSelectionMode.None;
        Assert.Null(list.SelectedItem);
    }

    [Fact]
    public void ATappableViewInsideAnItemKeepsItsTap()
    {
        var clicked = 0;
        var list = List(Rows(10), () =>
        {
            var row = new SkUiHorizontalStackLayout { HeightRequest = 50 };
            row.Children.Add(new SkUiBox { WidthRequest = 200 });
            var button = new SkUiButton { Text = "", WidthRequest = 100 };
            button.Clicked += (_, _) => clicked++;
            row.Children.Add(button);
            return row;
        });
        list.SelectionMode = SkUiSelectionMode.Single;
        var tapped = 0;
        list.ItemTapped += (_, _) => tapped++;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Tap(list, new Point(250, 25)); // the button
        Assert.Equal(1, clicked);
        Assert.Equal(0, tapped);
        Assert.Null(list.SelectedItem);

        Tap(list, new Point(50, 25)); // the rest of the item
        Assert.Equal(1, tapped);
        Assert.NotNull(list.SelectedItem);
    }

    [Fact]
    public void TheSelectedItemsRootGoesToTheSelectedStateAndOnlyChangedItemsRepaint()
    {
        var rows = Rows(100);
        var list = List(rows, () =>
        {
            var view = new RowView();
            VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup
            {
                Name = "CommonStates",
                States = { new VisualState { Name = "Normal" }, new VisualState { Name = "Selected" }, new VisualState { Name = "PointerOver" } }
            }]);
            return view;
        });
        list.SelectionMode = SkUiSelectionMode.Single;
        SkUiTestHelpers.Arrange(list, 300, 500);
        string State(int index) => VisualStateManager.GetVisualStateGroups((VisualElement)list.GetRealizedView(index)!)[0].CurrentState?.Name ?? "-";

        list.SelectedItem = rows[1];
        Assert.Equal("Selected", State(1));
        Assert.Equal("Normal", State(0));

        var repainted = new HashSet<object>();
        foreach (var view in list.RowsLayout.RealizedViews)
            ((SkUiView)view).PaintInvalidated += (sender, _) => repainted.Add(sender!);
        list.SelectedItem = rows[4];
        Assert.Equal("Normal", State(1));
        Assert.Equal("Selected", State(4));
        Assert.Equal(2, repainted.Count);

        // A recycled view shows the selection of the item it is bound to now.
        list.ScrollView.ScrollTo(0, 3000);
        list.ScrollView.ScrollTo(0, 0);
        list.ScrollView.ScrollTo(0, 2000);
        foreach (var index in Enumerable.Range(list.FirstVisibleIndex, list.LastVisibleIndex - list.FirstVisibleIndex + 1))
            Assert.Equal("Normal", State(index));
        list.ScrollView.ScrollTo(0, 0);
        Assert.Equal("Selected", State(4));
    }

    [Fact]
    public void AnItemDeselectedUnderThePointerLeavesTheSelectedStateWithoutAPointerOverState()
    {
        // The template has no PointerOver state: the deselected item under the pointer goes to Normal, not stays Selected.
        var rows = Rows(10);
        var list = List(rows, () =>
        {
            var view = new RowView();
            VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup
            {
                Name = "CommonStates",
                States = { new VisualState { Name = "Normal" }, new VisualState { Name = "Selected" } }
            }]);
            return view;
        });
        list.SelectionMode = SkUiSelectionMode.Single;
        SkUiTestHelpers.Arrange(list, 300, 500);
        string State(int index) => VisualStateManager.GetVisualStateGroups((VisualElement)list.GetRealizedView(index)!)[0].CurrentState?.Name ?? "-";

        list.Touch(new(++_pointer, SkUiTouchAction.HoverMoved, new Point(50, 25), TimeSpan.FromSeconds(1)));
        Assert.True(((SkUiView)list.GetRealizedView(0)!).IsPointerOver);
        list.SelectedItem = rows[0];
        Assert.Equal("Selected", State(0));
        list.SelectedItem = rows[1];
        Assert.Equal("Normal", State(0));
        Assert.Equal("Selected", State(1));
    }

    [Fact]
    public void RemovingTheSelectedItemClearsTheSelection()
    {
        var rows = Rows(10);
        var list = List(rows);
        list.SelectionMode = SkUiSelectionMode.Single;
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.SelectedItem = rows[3];
        var changed = 0;
        list.SelectionChanged += (_, _) => changed++;

        rows.RemoveAt(5);
        Assert.Same(rows[3], list.SelectedItem);
        rows.RemoveAt(3);
        Assert.Null(list.SelectedItem);
        Assert.Equal(1, changed);

        list.SelectedItem = rows[0];
        list.ItemsSource = new ObservableCollection<Row>(Enumerable.Range(10, 5).Select(index => new Row(index))); // no equal row
        Assert.Null(list.SelectedItem);
    }

    #endregion

    #region Scrolling and loading

    [Fact]
    public void ReplacingAnItemOfTheFirstVisibleGridRowKeepsTheRowInPlace()
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0, 100).Select(index => new Row(index, 100)));
        var list = List(rows);
        list.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.ScrollView.ScrollTo(0, 1050);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var neighbour = list.GetRealizedView(21);
        var row = (View)list.RowsLayout.GetRealizedView(10)!; // the grid row of items 20 and 21
        Assert.Equal(1000, row.Frame.Y, 3);

        rows[20] = new Row(-1, 250); // the grid row of items 20 and 21 reflows (replaced in the rows layout)
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal(1050, list.ScrollView.ScrollY, 3);
        Assert.Same(neighbour, list.GetRealizedView(21));
        Assert.Same(row, list.RowsLayout.GetRealizedView(10));
        Assert.Equal(1000, row.Frame.Y, 3);
        Assert.Equal(250, row.Frame.Height, 3);
    }

    [Fact]
    public void ScrollToItemAndTheThresholdReachTheItemsLayout()
    {
        var rows = Rows(200);
        var list = List(rows);
        list.Header = new SkUiBox { HeightRequest = 100 };
        list.RemainingItemsThreshold = 5;
        var reached = 0;
        list.RemainingItemsThresholdReached += (_, _) => reached++;
        SkUiTestHelpers.Arrange(list, 300, 500);

        list.ScrollToItem(rows[150], ScrollToPosition.Start, animated: false);
        Assert.Equal(100 + 150 * 50, list.ScrollY);
        Assert.Equal(150, list.FirstVisibleIndex);
        list.ScrollToItem(new Row(-1), ScrollToPosition.Start, animated: false); // not in the list: ignored
        Assert.Equal(150, list.FirstVisibleIndex);

        Assert.Equal(0, reached);
        list.ScrollToIndex(199, ScrollToPosition.End, animated: false);
        Assert.Equal(1, reached);
    }

    [Theory]
    [InlineData(200, 198, false)] // the item beside the target (199, in its row) replaced: the row is replaced
    [InlineData(199, 198, true)] // an item appended to an odd-count grid: the last row is replaced as it reflows
    public void AnUnanimatedScrollToAnEstimatedLastGridItemReachesTheEndThroughRowReplaces(int count, int index, bool append)
    {
        var rows = new ObservableCollection<Row>(Rows(count).Select(row => row with { Height = 100 }));
        var list = List(rows);
        list.Span = 2;
        list.EstimatedItemSize = 20;
        SkUiTestHelpers.Arrange(list, 300, 500);

        list.ScrollToIndex(index, ScrollToPosition.End, animated: false);
        if (append)
            rows.Add(new Row(-1, 100));
        else
            rows[index + 1] = rows[index + 1] with { Index = -1 };
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(500, OnScreen(list, (View)list.GetRealizedView(index)!).Bottom, 3);
    }

    [Fact]
    public void AnUnanimatedScrollToAnEstimatedLastItemEndsAboveTheStickyFooter()
    {
        var list = List(Rows(200).Select(row => row with { Height = 100 }).ToList());
        list.EstimatedItemSize = 20;
        list.Header = new SkUiBox { HeightRequest = 80 };
        list.SetFooter(new SkUiBox { HeightRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 300, 500);

        list.ScrollToIndex(199, ScrollToPosition.End, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(460, OnScreen(list, (View)list.GetRealizedView(199)!).Bottom, 3);
        Assert.Equal(list.ScrollView.ContentSize.Height - list.ScrollView.ViewportSize.Height, list.ScrollY, 3);
    }

    [Fact]
    public async Task TheScrollRangeIsContentSizeMinusViewportSizeInScrollYCoordinates()
    {
        // Issue #177: an app bar that folds on scroll needs to know how far the list can scroll.
        var rows = Rows(12);
        var list = List(rows);
        list.Header = new SkUiBox { HeightRequest = 80 }; // scrolls with the items
        list.SetFooter(new SkUiBox { HeightRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal(new Size(300, 500), list.ViewportSize);
        Assert.Equal(80 + 12 * 50 + 40, list.ContentSize.Height);
        Assert.Equal(list.ScrollView.ContentSize, list.ContentSize);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(list.ContentSize.Height - list.ViewportSize.Height, list.ScrollY, 3); // 220
        await list.ScrollToAsync(0, animated: false);

        // Folding the bar gives the list room: the range shrinks with the larger viewport.
        SkUiTestHelpers.Arrange(list, 300, 640);
        Assert.Equal(640, list.ViewportSize.Height);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(80, list.ScrollY, 3);

        // Items added later extend the range.
        rows.Add(new Row(12, 100));
        SkUiTestHelpers.Arrange(list, 300, 640);
        Assert.Equal(80 + 12 * 50 + 100 + 40, list.ContentSize.Height);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(180, list.ScrollY, 3);

        // A list shorter than its viewport cannot scroll.
        rows.Clear();
        rows.Add(new Row(0));
        SkUiTestHelpers.Arrange(list, 300, 640);
        Assert.True(list.ContentSize.Height < list.ViewportSize.Height);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(0, list.ScrollY);
    }

    [Fact]
    public async Task TheScrollRangeKeepsRoomForViewportInsetsAndScrollBarsThatReserveIt()
    {
        var list = List(Rows(12));
        list.ViewportInsets = new Thickness(0, 30, 0, 20);
        list.VerticalScrollBarVisibility = ScrollBarVisibility.Always;
        SkUiTestHelpers.Arrange(list, 300, 500);

        Assert.Equal(30 + 12 * 50 + 20, list.ContentSize.Height);
        var gutter = SkUiLook.Current.ScrollBarReservedThickness;
        Assert.True(gutter > 0, $"{gutter}"); // the default look reserves room for an Always bar
        Assert.Equal(new Size(300 - gutter, 500), list.ViewportSize);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(list.ContentSize.Height - list.ViewportSize.Height, list.ScrollY, 3); // 150
    }

    [Fact]
    public async Task TheScrollRangeCountsItemsNotMeasuredYetAtTheEstimateUnlessTheExtentIsFixed()
    {
        var estimated = List(Rows(200).Select(row => row with { Height = 100 }).ToList());
        estimated.EstimatedItemSize = 20;
        estimated.PrefetchDistance = 0;
        SkUiTestHelpers.Arrange(estimated, 300, 500);
        var before = estimated.ContentSize.Height;
        var (first, last) = estimated.RowsLayout.RealizedRange; // nothing prefetched: the measured rows are the visible ones
        Assert.Equal(0, first);
        var measured = last + 1;
        Assert.Equal(measured * 100 + (200 - measured) * 20, before); // the rows below them count at 20
        // Measuring the last rows grows the range; scrolled to its end, the last row ends at the bottom of the viewport.
        await estimated.ScrollToIndex(199, ScrollToPosition.End, animated: false);
        SkUiTestHelpers.Arrange(estimated, 300, 500);
        Assert.True(estimated.ContentSize.Height > before, $"{estimated.ContentSize.Height} vs {before}");
        await estimated.ScrollToAsync(1e6, animated: false);
        Assert.Equal(estimated.ContentSize.Height - estimated.ViewportSize.Height, estimated.ScrollY, 3);
        Assert.Equal(500, OnScreen(estimated, (View)estimated.GetRealizedView(199)!).Bottom, 3);

        var fixedExtent = List(Rows(200));
        fixedExtent.ItemExtent = 100;
        SkUiTestHelpers.Arrange(fixedExtent, 300, 500);
        Assert.Equal(200 * 100, fixedExtent.ContentSize.Height);
    }

    [Fact]
    public async Task AHorizontalListReportsItsScrollRangeAlongX()
    {
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            ItemsSource = Enumerable.Range(0, 10).ToList(),
            ItemTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 80 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None
        };
        list.SetHeader(new SkUiBox { WidthRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 400, 100);

        Assert.Equal(new Size(400, 100), list.ViewportSize);
        Assert.Equal(40 + 10 * 80, list.ContentSize.Width);
        await list.ScrollToAsync(10_000, animated: false);
        Assert.Equal(list.ContentSize.Width - list.ViewportSize.Width, list.ScrollX, 3); // 440
        Assert.Equal(0, list.ScrollY);

        // Right to left the list starts at the end of the same range (offsets are physical).
        var rightToLeft = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = FlowDirection.RightToLeft,
            ItemsSource = Enumerable.Range(0, 10).ToList(),
            ItemTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 80 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None
        };
        SkUiTestHelpers.Arrange(rightToLeft, 400, 100);
        Assert.Equal(10 * 80, rightToLeft.ContentSize.Width);
        Assert.Equal(rightToLeft.ContentSize.Width - rightToLeft.ViewportSize.Width, rightToLeft.ScrollX, 3); // 400
    }

    #endregion

    #region Pull to refresh

    [Fact]
    public void PullingTheTopPastTheTriggerStartsARefreshEvenOnAShortList()
    {
        var list = List(Rows(3)); // the items do not fill the list, and overscroll is off
        list.IsPullToRefreshEnabled = true;
        var log = new List<string>();
        list.Refreshing += (_, _) => log.Add("refreshing");
        list.RefreshCommand = new Command(parameter => log.Add($"command {parameter}"));
        list.RefreshCommandParameter = "p";
        using var surface = new SkUiTestSurface(list, 300, 500);
        surface.Frame(0);

        // A short pull shows the indicator coming down, but a release before the trigger does nothing.
        Drag(list, new Point(150, 100), new Point(150, 160), release: false);
        Assert.InRange(list.RefreshIndicator.ShownOpacity, 0.05, 0.99);
        Assert.True(list.RefreshIndicator.TranslationY < 0);
        list.Touch(new(_pointer, SkUiTouchAction.Released, new Point(150, 160), TimeSpan.FromSeconds(1)));
        Assert.False(list.IsRefreshing);
        Assert.Empty(log);

        Drag(list, new Point(150, 50), new Point(150, 450));
        Assert.True(list.IsRefreshing);
        Assert.Equal(["refreshing", "command p"], log);
        Assert.Equal(1, list.RefreshIndicator.ShownOpacity);
        Assert.Equal(SkUiLook.Current.RefreshRestDistance - SkUiLook.Current.RefreshIndicatorSize, list.RefreshIndicator.TranslationY);

        // A pull while refreshing does not start another one; the app ends it once the list has sprung back.
        Drag(list, new Point(150, 50), new Point(150, 450));
        Assert.Equal(2, log.Count);
        for (var frame = 1; frame <= 60; frame++)
            surface.Frame(frame * 16);
        Assert.Equal(1, list.RefreshIndicator.ShownOpacity);
        list.IsRefreshing = false;
        Assert.Equal(0, list.RefreshIndicator.ShownOpacity);
    }

    [Fact]
    public void WithoutPullToRefreshAShortListCannotBePulled()
    {
        var list = List(Rows(3));
        SkUiTestHelpers.Arrange(list, 300, 500);
        Drag(list, new Point(150, 50), new Point(150, 450));
        Assert.False(list.IsRefreshing);
        Assert.Equal(0, list.RefreshIndicator.ShownOpacity);
    }

    [Fact]
    public void SettingIsRefreshingRunsTheCommandAsMauisRefreshView()
    {
        var list = List(Rows(3));
        var ran = 0;
        list.RefreshCommand = new Command(_ => ran++);
        list.IsRefreshing = true;
        Assert.Equal(1, ran);
        Assert.Equal(1, list.RefreshIndicator.ShownOpacity);
    }

    #endregion
}
