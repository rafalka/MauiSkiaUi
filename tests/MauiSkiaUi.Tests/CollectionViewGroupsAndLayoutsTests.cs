using SkiaSharp;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// FR-22 <see cref="SkUiCollectionView"/>, Phase B3: grouped lists (group headers and footers, group and item changes),
/// expandable groups, sticky group headers, grids (<see cref="SkUiCollectionView.Span"/>), horizontal lists, multiple
/// selection, and loading more (manual, automatic, at the start).
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class CollectionViewGroupsAndLayoutsTests
{
    private static long _pointer = 220_000;

    private sealed record Row(int Index, double Size = 50);

    /// <summary>A group: the list of its rows, with a name (MAUI's grouped source shape).</summary>
    private sealed class Section(string name, IEnumerable<Row> rows) : ObservableCollection<Row>(rows)
    {
        public string Name { get; } = name;

        public override string ToString() => Name;
    }

    /// <summary>A group that keeps its own expanded state.</summary>
    private sealed class ExpandableSection(string name, IEnumerable<Row> rows, bool expanded) : ObservableCollection<Row>(rows), ISkUiExpandableGroup
    {
        private static readonly PropertyChangedEventArgs IsExpandedChanged = new(nameof(IsExpanded));

        private bool _expanded = expanded;

        public string Name { get; } = name;

        public bool IsExpanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value)
                    return;
                _expanded = value;
                OnPropertyChanged(IsExpandedChanged);
            }
        }
    }

    /// <summary>A row as tall as its item's size (vertical lists).</summary>
    private sealed class RowView : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is Row row)
                HeightRequest = row.Size;
        }
    }

    /// <summary>A row as wide as its item's size (horizontal lists).</summary>
    private sealed class ColumnView : SkUiBox
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is Row row)
                WidthRequest = row.Size;
        }
    }

    /// <summary>A 30 DIP group header with Expanded / Collapsed visual states.</summary>
    private static DataTemplate HeaderTemplate() => new(() =>
    {
        var header = new SkUiBox { HeightRequest = 30 };
        VisualStateManager.SetVisualStateGroups(header, [new VisualStateGroup
        {
            Name = "ExpandStates",
            States = { new VisualState { Name = "Expanded" }, new VisualState { Name = "Collapsed" } }
        }]);
        return header;
    });

    private static string? ExpandState(ISkUiView? header) =>
        header is null ? null : VisualStateManager.GetVisualStateGroups((VisualElement)header)[0].CurrentState?.Name;

    private static IEnumerable<Row> Rows(int from, int count, double size = 50) => Enumerable.Range(from, count).Select(index => new Row(index, size));

    /// <summary>Three groups of 10 rows (items 0–29), 30 DIP headers, 20 DIP footers.</summary>
    private static (SkUiCollectionView List, ObservableCollection<Section> Sections) Grouped(bool footers = true)
    {
        var sections = new ObservableCollection<Section>
        {
            new("A", Rows(0, 10)),
            new("B", Rows(10, 10)),
            new("C", Rows(20, 10))
        };
        var list = new SkUiCollectionView
        {
            IsGrouped = true,
            ItemsSource = sections,
            ItemTemplate = new DataTemplate(() => new RowView()),
            GroupHeaderTemplate = HeaderTemplate(),
            GroupFooterTemplate = footers ? new DataTemplate(() => new SkUiBox { HeightRequest = 20 }) : null,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        return (list, sections);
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

    /// <summary>Where a view shows in the list (scroll offsets of the scrollers on the way subtracted).</summary>
    private static Rect OnScreen(SkUiCollectionView list, View view)
    {
        var x = view.Frame.X;
        var y = view.Frame.Y;
        for (var parent = view.Parent as View; parent is not null && !ReferenceEquals(parent, list); parent = parent.Parent as View)
        {
            x += parent.Frame.X;
            y += parent.Frame.Y;
            if (parent is SkUiScrollView scroller)
            {
                x -= scroller.ScrollX;
                y -= scroller.ScrollY;
            }
        }
        return new Rect(x, y, view.Frame.Width, view.Frame.Height);
    }

    private static Rect ItemOnScreen(SkUiCollectionView list, int index) => OnScreen(list, (View)list.GetRealizedView(index)!);

    private sealed class Command(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => execute(parameter);
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    #region Grouping

    [Fact]
    public void GroupsShowTheirHeaderItemsAndFooterAndItemIndicesCountItemsOnly()
    {
        var (list, sections) = Grouped();
        object? tappedGroup = null;
        var tappedIndex = -1;
        list.ItemTapped += (_, args) => (tappedGroup, tappedIndex) = (args.Group, args.Index);
        SkUiTestHelpers.Arrange(list, 300, 600);

        Assert.Equal(30, list.ItemCount);
        // A: header 0..30, items 30..530, footer 530..550; B's header 550..580, its first item at 580.
        Assert.Equal(new Rect(0, 30, 300, 50), ItemOnScreen(list, 0));
        Assert.Equal(new Rect(0, 580, 300, 50), ItemOnScreen(list, 10));
        Assert.Equal(0, list.FirstVisibleIndex);
        Assert.Equal(10, list.LastVisibleIndex);
        Assert.Equal(3 * 12, list.RowsLayout.ItemCount); // a header, 10 items and a footer per group

        Tap(list, new Point(150, 595));
        Assert.Same(sections[1], tappedGroup);
        Assert.Equal(10, tappedIndex);

        // Past A's header the first visible item is still A's first, then items of B.
        list.ScrollView.ScrollTo(0, 10);
        Assert.Equal(0, list.FirstVisibleIndex);
        list.ScrollView.ScrollTo(0, 560);
        Assert.Equal(10, list.FirstVisibleIndex);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(4)]
    [InlineData(14)]
    public void ReplacingTheGroupThatShowsKeepsItsPlace(int count)
    {
        var (list, sections) = Grouped();
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.ScrollView.ScrollTo(0, 700); // B's header 550..580, item 12 at 680..730
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(new Rect(0, -20, 300, 50), ItemOnScreen(list, 12));

        // The new group's rows take the old ones' places (not the next group's): its third item shows where item 12 did.
        sections[1] = new Section("B2", Rows(100, count));
        SkUiTestHelpers.Arrange(list, 300, 600);

        Assert.Equal(700, list.ScrollView.ScrollY, 3);
        Assert.Equal(12, list.FirstVisibleIndex);
        Assert.Equal(new Rect(0, -20, 300, 50), ItemOnScreen(list, 12));
        Assert.Equal(102, ((Row)((BindableObject)list.GetRealizedView(12)!).BindingContext).Index);
        Assert.Equal(30 - 10 + count, list.ItemCount);
    }

    [Fact]
    public void ItemAndGroupChangesTouchOnlyTheirRows()
    {
        var (list, sections) = Grouped();
        SkUiTestHelpers.Arrange(list, 300, 600);
        var first = list.GetRealizedView(0);

        sections[0].Insert(1, new Row(100));
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(31, list.ItemCount);
        Assert.Same(first, list.GetRealizedView(0)); // kept its view
        Assert.Equal(100, ((Row)((BindableObject)list.GetRealizedView(1)!).BindingContext).Index);
        Assert.Equal(new Rect(0, 80, 300, 50), ItemOnScreen(list, 1));

        sections.Insert(0, new Section("Z", Rows(200, 2)));
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(33, list.ItemCount);
        Assert.Equal(200, ((Row)((BindableObject)list.GetRealizedView(0)!).BindingContext).Index);
        Assert.Equal(new Rect(0, 30, 300, 50), ItemOnScreen(list, 0));
        Assert.Same(first, list.GetRealizedView(2)); // A's first item, after Z's 2 items

        sections.RemoveAt(0);
        sections[0].RemoveAt(1);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(30, list.ItemCount);
        Assert.Same(first, list.GetRealizedView(0));
        Assert.Equal(new Rect(0, 30, 300, 50), ItemOnScreen(list, 0));
    }

    [Fact]
    public void NewTemplatesReplaceTheRowsAndKeepNoOldViews()
    {
        var (list, _) = Grouped();
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.ScrollView.ScrollTo(0, 800);
        SkUiTestHelpers.Arrange(list, 300, 600);

        list.GroupHeaderTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40, Color = Colors.Red });
        Assert.Equal(0, list.RowsLayout.PooledViews); // views of the old templates are not kept for reuse
        list.ScrollView.ScrollTo(0, 0);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(Colors.Red, ((SkUiBox)HeaderView(list, 0)!).Color);
        Assert.Equal(new Rect(0, 40, 300, 50), ItemOnScreen(list, 0));

        list.ScrollView.ScrollTo(0, 800);
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.ItemTemplate = new DataTemplate(() => new RowView { Color = Colors.Blue });
        Assert.Equal(0, list.RowsLayout.PooledViews);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(Colors.Blue, ((SkUiBox)list.GetRealizedView(list.FirstVisibleIndex)!).Color);
    }

    [Fact]
    public void RemovingAGroupClearsTheSelectionOfItsItems()
    {
        var (list, sections) = Grouped();
        list.SelectionMode = SkUiSelectionMode.Single;
        list.SelectedItem = sections[1][3];
        SkUiTestHelpers.Arrange(list, 300, 600);
        sections.RemoveAt(0);
        Assert.Same(sections[0][3], list.SelectedItem);
        sections.RemoveAt(0);
        Assert.Null(list.SelectedItem);
    }

    #endregion

    #region Expandable groups

    [Fact]
    public void TappingAGroupHeaderCollapsesTheGroupWithoutRealizingItsItems()
    {
        var (list, sections) = Grouped();
        list.AllowGroupExpandCollapse = true;
        var log = new List<string>();
        list.GroupCollapsing += (_, args) => log.Add($"collapsing {((Section)args.Group!).Name}");
        list.GroupCollapsed += (_, args) => log.Add($"collapsed {((Section)args.Group!).Name} {args.GroupIndex}");
        list.GroupExpanded += (_, args) => log.Add($"expanded {((Section)args.Group!).Name}");
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal("Expanded", ExpandState(HeaderView(list, 0)));

        Tap(list, new Point(150, 15)); // A's header
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(["collapsing A", "collapsed A 0"], log);
        Assert.False(list.IsGroupExpanded(sections[0]));
        Assert.Equal("Collapsed", ExpandState(HeaderView(list, 0)));
        // A's items (and footer) are gone from the layout, not just hidden; the indices still count them.
        Assert.Equal(30, list.ItemCount);
        Assert.Null(list.GetRealizedView(0));
        Assert.Equal(new Rect(0, 60, 300, 50), ItemOnScreen(list, 10)); // A's header, then B's header
        Assert.Equal(10, list.FirstVisibleIndex);

        Tap(list, new Point(150, 15));
        Assert.True(list.IsGroupExpanded(sections[0]));
        Assert.Equal("expanded A", log[^1]);
    }

    private static ISkUiView? HeaderView(SkUiCollectionView list, int rowIndex) =>
        ((SkUiContentView?)list.RowsLayout.GetRealizedView(rowIndex))?.Content;

    [Fact]
    public void ExpansionCanBeCanceledDrivenFromCodeAndFromTheGroupAndKeepsWhatShows()
    {
        var sections = new ObservableCollection<ExpandableSection>
        {
            new("A", Rows(0, 10), expanded: true),
            new("B", Rows(10, 10), expanded: false),
            new("C", Rows(20, 10), expanded: true)
        };
        var list = new SkUiCollectionView
        {
            IsGrouped = true, ItemsSource = sections, ItemTemplate = new DataTemplate(() => new RowView()),
            GroupHeaderTemplate = HeaderTemplate(), Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 600);
        // B starts collapsed, as the group says.
        Assert.False(list.IsGroupExpanded(sections[1]));
        Assert.Equal(30 + 500 + 30 + 30 + 500, list.ScrollView.ContentSize.Height);

        // Canceled.
        list.GroupExpanding += Cancel;
        Assert.False(list.ExpandGroup(sections[1]));
        Assert.False(sections[1].IsExpanded);
        list.GroupExpanding -= Cancel;

        // From code: the group's own state follows.
        Assert.True(list.ExpandGroup(sections[1]));
        Assert.True(sections[1].IsExpanded);
        SkUiTestHelpers.Arrange(list, 300, 600);

        // Collapsing a group above what shows keeps it in place.
        list.ScrollView.ScrollTo(0, 30 + 500 + 30 + 250); // B's 6th item at the top
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(0, ItemOnScreen(list, 15).Y, 1);
        list.CollapseGroup(sections[0]);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(0, ItemOnScreen(list, 15).Y, 1);

        // From the group: the list follows.
        sections[2].IsExpanded = false;
        Assert.False(list.IsGroupExpanded(sections[2]));

        // Scrolling to an item of a collapsed group expands it.
        list.ScrollToIndex(3, ScrollToPosition.Start, animated: false);
        Assert.True(sections[0].IsExpanded);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(0, ItemOnScreen(list, 3).Y, 1);

        static void Cancel(object? sender, SkUiGroupChangingEventArgs args) => args.Cancel = true;
    }

    [Fact]
    public void GroupsStartCollapsedWithoutAutoExpandAndExpandAllShowsThem()
    {
        var (list, sections) = Grouped(footers: false);
        list.AutoExpandGroups = false;
        list.ItemsSource = new ObservableCollection<Section>(sections); // read again with the setting
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(3 * 30, list.ScrollView.ContentSize.Height);
        Assert.Equal(3, list.RowsLayout.ItemCount); // the headers
        list.ExpandAll();
        Assert.Equal(3 + 30, list.RowsLayout.ItemCount);
        list.CollapseAll();
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(3 * 30, list.ScrollView.ContentSize.Height);
    }

    #endregion

    #region Sticky group headers

    [Fact]
    public void TheStickyHeaderFollowsAReplacedOrRemovedGroup()
    {
        var (list, sections) = Grouped(footers: false);
        sections.Add(new Section("D", Rows(30, 10)));
        list.IsStickyGroupHeader = true;
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.ScrollView.ScrollTo(0, 600);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(1, list.StickyGroupShown);
        object? Shown() => ((SkUiContentView)((SkUiContentView)list.StickyGroupHost!).Content!).BindingContext;
        Assert.Same(sections[1], Shown());

        // The replaced group keeps its index and place: its header shows the new group.
        sections[1] = new Section("B2", Rows(100, 10));
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(1, list.StickyGroupShown);
        Assert.Same(sections[1], Shown());

        // Removed: the group taking its index shows (C, now group 1, at 600).
        sections.RemoveAt(1);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(1, list.StickyGroupShown);
        Assert.Same(sections[1], Shown());
    }

    [Fact]
    public void TheStickyHeaderFollowsAGroupReplacedByItself()
    {
        var (list, sections) = Grouped(footers: false);
        sections.Add(new Section("D", Rows(30, 10)));
        list.IsStickyGroupHeader = true;
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.CollapseGroup(sections[1]); // B: its header only, 530..560
        SkUiTestHelpers.Arrange(list, 300, 600);
        list.ScrollView.ScrollTo(0, 540);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(1, list.StickyGroupShown);
        ISkUiView? Sticky() => ((SkUiContentView)((SkUiContentView)list.StickyGroupHost!).Content!).Content;
        Assert.Equal("Collapsed", ExpandState(Sticky()));

        // Replaced by itself (a refresh): a new group, expanded as new groups start, keeping its index and place.
        sections[1] = sections[1];
        SkUiTestHelpers.Arrange(list, 300, 600);

        Assert.Equal(1, list.StickyGroupShown);
        Assert.Equal("Expanded", ExpandState(Sticky()));
    }

    [Fact]
    public void TheCurrentGroupsHeaderStaysAtTheStartAndIsPushedByTheNextOne()
    {
        var (list, sections) = Grouped(footers: false);
        sections.Add(new Section("D", Rows(30, 10))); // long enough to bring any header to the start
        list.IsStickyGroupHeader = true;
        list.AllowGroupExpandCollapse = true;
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(-1, list.StickyGroupShown); // A's own header shows

        list.ScrollView.ScrollTo(0, 200);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(0, list.StickyGroupShown);
        Assert.Same(sections[0], ((SkUiContentView)((SkUiContentView)list.StickyGroupHost!).Content!).BindingContext);
        Assert.Equal(new Rect(0, 0, 300, 30), list.StickyGroupHost!.Frame);
        Assert.Equal(0, list.StickyGroupHost.TranslationY);

        // B's header (at 530) comes within 30 DIPs of the start: A's is pushed up by the overlap.
        list.ScrollView.ScrollTo(0, 510);
        Assert.Equal(0, list.StickyGroupShown);
        Assert.Equal(-10, list.StickyGroupHost.TranslationY, 1);

        list.ScrollView.ScrollTo(0, 600);
        Assert.Equal(1, list.StickyGroupShown);
        Assert.Equal(0, list.StickyGroupHost.TranslationY);

        // Scrolling to an item places it below the sticky header.
        list.ScrollToIndex(15, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.Equal(30, ItemOnScreen(list, 15).Y, 1);

        // A tap on the sticky header collapses its group, whose header comes to the start.
        Tap(list, new Point(150, 15));
        SkUiTestHelpers.Arrange(list, 300, 600);
        Assert.False(list.IsGroupExpanded(sections[1]));
        Assert.Equal(-1, list.StickyGroupShown);
        Assert.Equal(0, OnScreen(list, (View)list.RowsLayout.GetRealizedView(sections[0].Count + 1)!).Y, 1);
    }

    [Fact]
    public void ScrollingToAnItemLandsBelowAStickyHeaderNotMeasuredYet()
    {
        // Headers (60) taller than items (50): a header far down is still an estimate when the scroll starts.
        var sections = new ObservableCollection<Section>(Enumerable.Range(0, 5).Select(group => new Section($"{group}", Rows(group * 10, 10))));
        var list = new SkUiCollectionView
        {
            IsGrouped = true, ItemsSource = sections, IsStickyGroupHeader = true,
            ItemTemplate = new DataTemplate(() => new RowView()),
            GroupHeaderTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 60 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.ScrollToIndex(35, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(60, ItemOnScreen(list, 35).Y, 1);
    }

    #endregion

    #region Grid

    [Fact]
    public void ItemsShareRowsInAGridAsTallAsTheirTallestItem()
    {
        var rows = new ObservableCollection<Row>(Rows(0, 10).Select(row => row with { Size = 40 + row.Index % 3 * 10 }));
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            Span = 3, SpanSpacing = 6, ItemSpacing = 4, PrefetchBudget = TimeSpan.FromSeconds(10), Overscroll = SkUiOverscrollMode.None
        };
        list.SelectionMode = SkUiSelectionMode.Single;
        var tapped = -1;
        list.ItemTapped += (_, args) => tapped = args.Index;
        SkUiTestHelpers.Arrange(list, 306, 600);

        // (306 − 2 · 6) / 3 = 98 DIPs per cell.
        Assert.Equal(new Rect(0, 0, 98, 60), OnScreen(list, ((SkUiView)list.GetRealizedView(0)!.Parent!)));
        Assert.Equal(new Rect(104, 0, 98, 60), OnScreen(list, ((SkUiView)list.GetRealizedView(1)!.Parent!)).Round());
        Assert.Equal(new Rect(208, 64, 98, 60), OnScreen(list, ((SkUiView)list.GetRealizedView(5)!.Parent!)).Round());
        Assert.Equal(3 * 60 + 40 + 3 * 4, list.ScrollView.ContentSize.Height); // 4 rows, the last one with one 40 DIP item
        Assert.Equal(0, list.FirstVisibleIndex);
        Assert.Equal(9, list.LastVisibleIndex);

        Tap(list, new Point(250, 90)); // row 1, column 2: item 5
        Assert.Equal(5, tapped);
        Assert.Same(rows[5], list.SelectedItem);

        // An insert moves the items after it to the next cells.
        rows.Insert(0, new Row(100, 40));
        SkUiTestHelpers.Arrange(list, 306, 600);
        Assert.Equal(100, ((Row)((BindableObject)list.GetRealizedView(0)!).BindingContext).Index);
        Assert.Equal(0, ((Row)((BindableObject)list.GetRealizedView(1)!).BindingContext).Index);
        Assert.Equal(11, list.ItemCount);
        Assert.True(((SkUiCollectionView)list).RowsLayout.ItemCount == 4);
    }

    [Fact]
    public void GridCellsFollowTheirItemsTemplates()
    {
        var created = new Dictionary<string, int> { ["even"] = 0, ["odd"] = 0 };
        var selector = new ParitySelector(
            new DataTemplate(() => { created["even"]++; return new RowView { Color = Colors.Red }; }),
            new DataTemplate(() => { created["odd"]++; return new RowView { Color = Colors.Blue }; }));
        var rows = new ObservableCollection<Row>(Rows(0, 6));
        var list = new SkUiCollectionView { ItemsSource = rows, ItemTemplate = selector, Span = 2, PrefetchBudget = TimeSpan.FromSeconds(10) };
        SkUiTestHelpers.Arrange(list, 200, 600);
        Assert.Equal(Colors.Red, ((SkUiBox)list.GetRealizedView(0)!).Color);
        Assert.Equal(Colors.Blue, ((SkUiBox)list.GetRealizedView(1)!).Color);

        // Shifted by one: every cell now needs the other template; cells are swapped, not re-created beyond the first.
        var total = created["even"] + created["odd"];
        rows.Insert(0, new Row(1001));
        SkUiTestHelpers.Arrange(list, 200, 600);
        Assert.Equal(Colors.Blue, ((SkUiBox)list.GetRealizedView(0)!).Color);
        Assert.Equal(Colors.Red, ((SkUiBox)list.GetRealizedView(1)!).Color);
        Assert.InRange(created["even"] + created["odd"] - total, 0, 2);
    }

    private sealed class ParitySelector(DataTemplate even, DataTemplate odd) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => ((Row)item).Index % 2 == 0 ? even : odd;
    }

    [Fact]
    public void GroupedGridsStartEachGroupOnANewRow()
    {
        var (list, sections) = Grouped(footers: false);
        list.Span = 4;
        SkUiTestHelpers.Arrange(list, 400, 600);
        // A: header, 3 rows (4 + 4 + 2 items); B's header after them.
        Assert.Equal(new Rect(0, 30, 100, 50), OnScreen(list, (View)list.GetRealizedView(0)!.Parent!));
        Assert.Equal(new Rect(0, 30 + 150 + 30, 100, 50), OnScreen(list, (View)list.GetRealizedView(10)!.Parent!));
        Assert.Equal(3 * 30 + 9 * 50, list.ScrollView.ContentSize.Height);
    }

    #endregion

    #region Horizontal

    [Fact]
    public void AHorizontalListLaysItsItemsAlongXAndScrollsThem()
    {
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            ItemsSource = Rows(0, 1000, 80).ToList(),
            ItemTemplate = new DataTemplate(() => new ColumnView()),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        list.SetHeader(new SkUiBox { WidthRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 400, 100);

        Assert.Equal(new Rect(40, 0, 80, 100), ItemOnScreen(list, 0));
        Assert.Equal(new Rect(120, 0, 80, 100), ItemOnScreen(list, 1));
        Assert.Equal(40 + 1000 * 80, list.ScrollView.ContentSize.Width);
        Assert.Equal(4, list.LastVisibleIndex);
        var (_, last) = list.RowsLayout.RealizedRange;
        Assert.InRange(last, 4, 20); // only near the viewport

        list.ScrollToIndex(500, ScrollToPosition.Start, animated: false);
        Assert.Equal(40, ItemOnScreen(list, 500).X, 1); // after the sticky header
        Assert.Equal(499, list.FirstVisibleIndex); // behind the sticky header: it shows through
    }

    [Fact]
    public void RightToLeftHorizontalListsStartAtTheRight()
    {
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = FlowDirection.RightToLeft,
            ItemsSource = Rows(0, 100, 80).ToList(),
            ItemTemplate = new DataTemplate(() => new ColumnView()),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(new Rect(320, 0, 80, 100), ItemOnScreen(list, 0));
        Assert.Equal(new Rect(240, 0, 80, 100), ItemOnScreen(list, 1));
        Assert.Equal(0, list.FirstVisibleIndex);

        list.ScrollToIndex(50, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(400, ItemOnScreen(list, 50).Right, 1);
        Assert.Equal(50, list.FirstVisibleIndex);
    }

    [Fact]
    public void RightToLeftHorizontalListsWithEstimatedItemsKeepWhatShows()
    {
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = FlowDirection.RightToLeft,
            ItemsSource = Rows(0, 200, 100).ToList(),
            ItemTemplate = new DataTemplate(() => new ColumnView()),
            EstimatedItemSize = 20,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        list.SetHeader(new SkUiBox { WidthRequest = 40 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        // The first item after the sticky header at the right edge.
        Assert.Equal(new Rect(260, 0, 100, 100), ItemOnScreen(list, 0));

        list.ScrollToIndex(120, ScrollToPosition.Start, animated: false);
        for (var layout = 0; layout < 3; layout++)
        {
            SkUiTestHelpers.Arrange(list, 400, 100);
            Assert.Equal(360, ItemOnScreen(list, 120).Right, 1);
        }
    }

    [Fact]
    public void RightToLeftHorizontalListsHaveTheirStickyHeaderAtTheRight()
    {
        var header = new SkUiBox { WidthRequest = 60 };
        var footer = new SkUiBox { WidthRequest = 40 };
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = FlowDirection.RightToLeft,
            ItemsSource = Rows(0, 100, 80).ToList(),
            ItemTemplate = new DataTemplate(() => new ColumnView()),
            Header = header, IsStickyHeader = true, Footer = footer, IsStickyFooter = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        // The start is the right: the header there, the footer at the left, the first item next to the header.
        Assert.Equal(new Rect(340, 0, 60, 100), OnScreen(list, header));
        Assert.Equal(new Rect(0, 0, 40, 100), OnScreen(list, footer));
        Assert.Equal(new Rect(260, 0, 80, 100), ItemOnScreen(list, 0));

        list.ScrollToIndex(50, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(340, ItemOnScreen(list, 50).Right, 1);
    }

    #endregion

    #region Multiple selection

    [Fact]
    public void TapsToggleItemsInAMultipleSelection()
    {
        var rows = new ObservableCollection<Row>(Rows(0, 20));
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            SelectionMode = SkUiSelectionMode.Multiple, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        var changes = new List<(int Before, int After)>();
        list.SelectionChanged += (_, args) => changes.Add((args.PreviousSelection.Count, args.CurrentSelection.Count));
        SkUiTestHelpers.Arrange(list, 300, 500);
        bool Selected(int index) => ((SkUiView)list.GetRealizedView(index)!).IsSelectedItem;

        Tap(list, new Point(100, 25));
        Tap(list, new Point(100, 125));
        Assert.Equal([rows[0], rows[2]], list.SelectedItems);
        Assert.True(Selected(0) && Selected(2) && !Selected(1));
        Tap(list, new Point(100, 25));
        Assert.Equal([rows[2]], list.SelectedItems);
        Assert.Equal([(0, 1), (1, 2), (2, 1)], changes);

        // Canceled.
        list.SelectionChanging += Cancel;
        Tap(list, new Point(100, 75));
        Assert.Equal([rows[2]], list.SelectedItems);
        list.SelectionChanging -= Cancel;

        // Changes made to the list show.
        list.SelectedItems.Add(rows[3]);
        Assert.True(Selected(3));
        Assert.Equal((1, 2), changes[^1]);

        // One change each for SelectAll and ClearSelection.
        changes.Clear();
        list.SelectAll();
        Assert.Equal(20, list.SelectedItems.Count);
        list.ClearSelection();
        Assert.Empty(list.SelectedItems);
        Assert.Equal([(2, 20), (20, 0)], changes);

        // MAUI's UpdateSelectedItems: one change, also when passed the selection itself.
        changes.Clear();
        list.UpdateSelectedItems([rows[1], rows[2]]);
        list.UpdateSelectedItems(list.SelectedItems);
        list.UpdateSelectedItems(null);
        Assert.Equal([(0, 2), (2, 0)], changes);

        // Removed items leave the selection; another mode clears it.
        list.SelectedItems.Add(rows[5]);
        list.SelectedItems.Add(rows[6]);
        rows.RemoveAt(5);
        Assert.Equal([rows[5]], list.SelectedItems); // the former item 6
        list.SelectionMode = SkUiSelectionMode.Single;
        Assert.Empty(list.SelectedItems);

        static void Cancel(object? sender, SkUiSelectionChangingEventArgs args) => args.Cancel = true;
    }

    [Fact]
    public void SelectAllSelectsAnItemShownInSeveralGroupsOnce()
    {
        var rows = Rows(0, 3).ToList();
        var groups = new List<List<Row>> { new() { rows[0], rows[1] }, new() { rows[1], rows[2] } };
        var list = new SkUiCollectionView { ItemsSource = groups, IsGrouped = true, SelectionMode = SkUiSelectionMode.Multiple };
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.SelectAll();
        Assert.Equal(rows, list.SelectedItems);
    }

    [Fact]
    public void AnAppListSetAsSelectedItemsIsFollowed()
    {
        var rows = Rows(0, 5).ToList();
        var mine = new ObservableCollection<object> { rows[1] };
        var list = new SkUiCollectionView { ItemsSource = rows, SelectionMode = SkUiSelectionMode.Multiple, SelectedItems = mine };
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.True(((SkUiView)list.GetRealizedView(1)!).IsSelectedItem);
        mine.Add(rows[4]);
        Assert.True(((SkUiView)list.GetRealizedView(4)!).IsSelectedItem);

        // Null (a binding to a missing list) gives an empty list of the list's own, which taps and SelectAll use.
        list.SelectedItems = null!;
        Assert.Empty(list.SelectedItems);
        Assert.False(((SkUiView)list.GetRealizedView(4)!).IsSelectedItem);
        list.SelectAll();
        Assert.Equal(rows, list.SelectedItems);
    }

    #endregion

    #region Keeping the selection visible

    private static SkUiCollectionView KeepingList(IEnumerable<Row> rows, SkUiSelectionMode mode) => new()
    {
        ItemsSource = rows.ToList(), ItemTemplate = new DataTemplate(() => new RowView()), SelectionMode = mode,
        KeepSelectionVisible = true, Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
    };

    /// <summary>Runs render frames until animated scrolls (selection reveals are animated) have landed.</summary>
    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(time += 16);
    }

    private static bool FullyShown(SkUiCollectionView list, int index, double height) =>
        list.GetRealizedView(index) is View view && OnScreen(list, (View)view.Parent!) is var frame && frame.Y >= -0.5 && frame.Bottom <= height + 0.5;

    [Fact]
    public void ASingleSelectionScrollsIntoViewAndStaysThereWhenTheListShrinks()
    {
        var rows = Rows(0, 100).ToList();
        var list = KeepingList(rows, SkUiSelectionMode.Single);
        using var surface = new SkUiTestSurface(list, 300, 500);
        var time = 0d;
        Settle(surface, ref time);

        list.SelectedItem = rows[60]; // from the app: scrolled to (animated), only as far as needed
        Settle(surface, ref time);
        Assert.True(FullyShown(list, 60, 500));
        Assert.Equal(60 * 50 + 50 - 500, list.ScrollY, 1);

        // A smaller list (a rotation): the item stays in view, at once.
        SkUiTestHelpers.Arrange(list, 500, 200);
        Assert.True(FullyShown(list, 60, 200));

        // Off: nothing moves.
        list.KeepSelectionVisible = false;
        list.SelectedItem = rows[5];
        Settle(surface, ref time);
        Assert.False(FullyShown(list, 5, 200));
    }

    [Fact]
    public void ASelectionSetBeforeTheFirstLayoutShowsOnceLaidOut()
    {
        var rows = Rows(0, 100).ToList();
        var list = KeepingList(rows, SkUiSelectionMode.Single);
        list.SelectedItem = rows[40];
        SkUiTestHelpers.Arrange(list, 300, 500);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.True(FullyShown(list, 40, 500));
    }

    [Fact]
    public void AMultipleSelectionFromTheAppShowsFromItsStartWithAsManyAsFit()
    {
        var rows = Rows(0, 100).ToList();
        var list = KeepingList(rows, SkUiSelectionMode.Multiple);
        using var surface = new SkUiTestSurface(list, 300, 500);
        var time = 0d;
        Settle(surface, ref time);

        // Items 30, 33, 36 fit in one screen with 30 first; 80 does not.
        foreach (var index in new[] { 80, 30, 36, 33 })
            list.SelectedItems.Add(rows[index]);
        Settle(surface, ref time);
        // Each change scrolled only as far as needed: all three show (the last addition, 36, at the end).
        Assert.True(FullyShown(list, 30, 500) && FullyShown(list, 33, 500) && FullyShown(list, 36, 500));
        Assert.False(FullyShown(list, 80, 500));

        // Already showing as many: the next change does not move the list.
        var offset = list.ScrollY;
        list.SelectedItems.Add(rows[34]);
        Settle(surface, ref time);
        Assert.Equal(offset, list.ScrollY, 1);

        // Set in one change (SelectAll-like replacement from the app): it shows from its start.
        list.ScrollToAsync(0, animated: false);
        list.ClearSelection();
        foreach (var index in new[] { 60, 62 })
            list.SelectedItems.Add(rows[index]);
        Settle(surface, ref time);
        Assert.True(FullyShown(list, 60, 500) && FullyShown(list, 62, 500));
    }

    [Fact]
    public void AfterAResizeTheTappedItemStaysInViewWithAsManySelectedItemsAsFitAroundIt()
    {
        var rows = Rows(0, 100).ToList();
        var list = KeepingList(rows, SkUiSelectionMode.Multiple);
        using var surface = new SkUiTestSurface(list, 300, 500);
        var time = 0d;
        Settle(surface, ref time);
        list.KeepSelectionVisible = false;
        list.SelectedItems.Add(rows[2]);
        list.SelectedItems.Add(rows[24]);
        list.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        list.KeepSelectionVisible = true; // 2 and 24 do not fit together: the selection's start (2) shows
        Settle(surface, ref time);
        Assert.True(FullyShown(list, 2, 500));
        list.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        Settle(surface, ref time);

        // A tap on 27 selects it: it shows already, so nothing moves under the finger.
        Tap(list, new Point(150, 7 * 50 + 25));
        Settle(surface, ref time);
        Assert.Contains(rows[27], list.SelectedItems);
        Assert.Equal(20 * 50, list.ScrollY, 1);

        // A short list: the tapped item stays in view, with 24 (both fit), not 2.
        SkUiTestHelpers.Arrange(list, 300, 200);
        Assert.True(FullyShown(list, 27, 200));
        Assert.True(FullyShown(list, 24, 200));
    }

    /// <summary>Groups A (rows 0–9), B (rows 10–19, then row 0 again) and C (rows 20–29), 30 DIP headers, no footers.</summary>
    private static (SkUiCollectionView List, List<Row> Rows, ObservableCollection<Section> Sections) SharedItemList(SkUiSelectionMode mode)
    {
        var rows = Rows(0, 30).ToList();
        var sections = new ObservableCollection<Section> { new("A", rows[..10]), new("B", [.. rows[10..20], rows[0]]), new("C", rows[20..]) };
        var list = new SkUiCollectionView
        {
            IsGrouped = true, ItemsSource = sections, ItemTemplate = new DataTemplate(() => new RowView()),
            GroupHeaderTemplate = HeaderTemplate(), SelectionMode = mode, KeepSelectionVisible = true,
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        return (list, rows, sections);
    }

    [Fact]
    public void AnItemInSeveralGroupsIsScrolledToAndKeptInViewWhereItWasTapped()
    {
        var (list, rows, sections) = SharedItemList(SkUiSelectionMode.Single);
        using var surface = new SkUiTestSurface(list, 300, 500);
        var time = 0d;
        Settle(surface, ref time);

        // Row 0 shows twice: item 0 (in A) and item 20 (the end of B, at 1060–1110).
        list.ScrollToItem(rows[0], sections[1], ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1060, list.ScrollY, 1);
        list.ScrollToItem(rows[0], null, ScrollToPosition.Start, animated: false); // no group: the first appearance
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(30, list.ScrollY, 1);

        // Tapped at the end of B, half shown: the list shows that appearance, not the one in A.
        list.ScrollView.ScrollTo(0, 580);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Tap(list, new Point(150, 490));
        Settle(surface, ref time);
        Assert.Same(rows[0], list.SelectedItem);
        Assert.Equal(610, list.ScrollY, 1);
        // After a resize too.
        SkUiTestHelpers.Arrange(list, 300, 300);
        Assert.Equal(1110 - 300, list.ScrollY, 1);
    }

    [Fact]
    public void AMultipleSelectionShowsBelowTheStickyGroupHeader()
    {
        var (list, rows, _) = SharedItemList(SkUiSelectionMode.Multiple);
        list.IsStickyGroupHeader = true;
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.SelectedItems.Add(rows[15]); // B's sixth row: 810–860
        list.KeepSelectionVisible = false;
        list.ScrollView.ScrollTo(0, 810); // its top under B's sticky header
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.KeepSelectionVisible = true;
        SkUiTestHelpers.Arrange(list, 300, 499); // a resize reveals the selection at once
        Assert.Equal(30, ItemOnScreen(list, 15).Y, 1);
    }

    [Fact]
    public void AMultipleSelectionInAGridShowsTheRowsWithTheMostSelectedItems()
    {
        var rows = Rows(0, 30).ToList();
        var list = KeepingList(rows, SkUiSelectionMode.Multiple);
        list.Span = 3; // rows of 3 items, 50 DIPs each: two fit
        using var surface = new SkUiTestSurface(list, 300, 100);
        var time = 0d;
        Settle(surface, ref time);
        foreach (var index in new[] { 6, 7, 8, 12 }) // all of row 2, one item of row 4
            list.SelectedItems.Add(rows[index]);
        Settle(surface, ref time);
        list.ScrollView.ScrollTo(0, 150); // rows 3 and 4
        SkUiTestHelpers.Arrange(list, 300, 100);
        Tap(list, new Point(50, 25)); // item 9 (row 3): the focus
        Settle(surface, ref time);
        Assert.Equal(150, list.ScrollY, 1);

        // A resize: rows 2 and 3 (four selected items) rather than rows 3 and 4 (two).
        SkUiTestHelpers.Arrange(list, 300, 101);
        Assert.Equal(100, list.ScrollY, 1);
    }

    [Fact]
    public void RemovingSelectedItemsDoesNotScroll()
    {
        var rows = new ObservableCollection<Row>(Rows(0, 100));
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()), SelectionMode = SkUiSelectionMode.Multiple,
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        using var surface = new SkUiTestSurface(list, 300, 500);
        var time = 0d;
        list.SelectedItems.Add(rows[1]);
        list.SelectedItems.Add(rows[90]);
        list.ScrollToIndex(50, ScrollToPosition.Start, animated: false);
        list.KeepSelectionVisible = true;
        list.ScrollToIndex(50, ScrollToPosition.Start, animated: false);
        Settle(surface, ref time);
        var offset = list.ScrollY;
        rows.RemoveAt(90);
        Settle(surface, ref time);
        Assert.Equal(offset, list.ScrollY, 1);
    }

    #endregion

    #region Load more

    [Fact]
    public void ManualLoadMoreShowsAButtonRowWhileMoreCanLoad()
    {
        var rows = new ObservableCollection<Row>(Rows(0, 3));
        var more = true;
        Command? command = null;
        command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMoreCommand = command, Overscroll = SkUiOverscrollMode.None
        };
        var loads = 0;
        list.LoadingMore += (_, _) => loads++;
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.LoadMoreRow!;
        Assert.True(row.IsVisible);
        Assert.Equal(150, OnScreen(list, row).Y); // after the items

        Tap(list, new Point(150, 150 + row.Height / 2)); // the button
        Assert.Equal(1, loads);
        Assert.True(list.IsLoadMoreActive);
        Tap(list, new Point(150, 150 + row.Height / 2)); // loading: nothing
        Assert.Equal(1, loads);

        rows.Add(new Row(3));
        list.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(200, OnScreen(list, row).Y);

        more = false;
        command.Raise();
        Assert.False(row.IsVisible);
    }

    [Fact]
    public void AutomaticLoadMoreRunsWhenTheEndShowsAndOnUserScrollOnlyAfterAScroll()
    {
        var rows = new ObservableCollection<Row>(Rows(0, 20));
        var loads = 0;
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.AutoOnUserScroll, LoadMoreCommand = new Command(_ => loads++),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.ScrollToAsync(10_000, animated: false); // programmatic: not the user
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, loads);
        list.ScrollToAsync(300, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);

        Drag(list, new Point(150, 450), new Point(150, 50)); // to the end
        Assert.Equal(1, loads);
        Assert.True(list.IsLoadMoreActive);

        // Auto: also when the items do not fill the list; again once the app ended the load and the end still shows.
        var shortRows = new ObservableCollection<Row>(Rows(0, 2));
        var autoLoads = 0;
        var auto = new SkUiCollectionView
        {
            ItemsSource = shortRows, ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMoreCommand = new Command(_ => autoLoads++)
        };
        SkUiTestHelpers.Arrange(auto, 300, 500);
        Assert.Equal(1, autoLoads);
        shortRows.Add(new Row(2));
        auto.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(auto, 300, 500);
        Assert.Equal(2, autoLoads);
        // A load that brought nothing is not asked again by itself (it would be after every layout).
        auto.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(auto, 300, 500);
        SkUiTestHelpers.Arrange(auto, 300, 501);
        Assert.Equal(2, autoLoads);

        // A parameter or command that can execute again loads at once while the end shows.
        var pages = 0;
        var paged = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 2)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMoreCommandParameter = "last",
            LoadMoreCommand = new Command<string>(_ => pages++, page => page != "last")
        };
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
    public void LoadingMoreAtTheStartKeepsWhatShows()
    {
        var rows = new ObservableCollection<Row>(Rows(100, 20));
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start,
            LoadMoreCommand = new Command(_ => { }), Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        var row = list.LoadMoreRow!;
        Assert.Equal(0, OnScreen(list, row).Y); // before the items
        var first = ItemOnScreen(list, 0).Y;
        Assert.Equal(row.Height, first);

        for (var index = 0; index < 10; index++)
            rows.Insert(0, new Row(99 - index));
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(first, ItemOnScreen(list, 10).Y, 1); // the former first item stayed
        Assert.Equal(10 * 50, list.ScrollY, 1);
    }

    [Fact]
    public void AStartRowShowingOrHidingKeepsWhatShowsWhileScrolledAndPushesTheItemsAtTheStart()
    {
        // A 40 DIP row at the start, 50 DIP items. Scrolled away from the start: the row hiding moves nothing that shows.
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        list.ScrollToAsync(540, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 10).Y, 1);

        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 10).Y, 1); // it stayed
        Assert.Equal(500, list.ScrollY, 1);
        // Showing again: still in place.
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 10).Y, 1);
        Assert.Equal(540, list.ScrollY, 1);

        // At the start the row pushes the items, so it shows; hiding there, the items take its place.
        list.ScrollToAsync(0, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 0).Y, 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, list.ScrollY, 1);
        Assert.Equal(0, OnScreen(list, list.LoadMoreRow!).Y, 1);
        Assert.Equal(40, ItemOnScreen(list, 0).Y, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartRowKeepsWhatShowsInHorizontalListsAlsoRightToLeft(bool rightToLeft)
    {
        // A 40 DIP row before 80 DIP items, at the left (right to left: at the right, where the offset does not count from).
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100, 80)), ItemTemplate = new DataTemplate(() => new ColumnView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 40 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        double StartEdge(Rect rect) => rightToLeft ? 400 - rect.Right : rect.X; // from the start of the viewport
        Assert.Equal(0, StartEdge(OnScreen(list, list.LoadMoreRow!)), 1);
        Assert.Equal(40, StartEdge(ItemOnScreen(list, 0)), 1);

        list.ScrollToIndex(10, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        var at = ItemOnScreen(list, 10).X;
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);

        // At the start, hidden then shown: the row shows at the start edge and pushes the items.
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        list.ScrollToIndex(0, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(0, StartEdge(ItemOnScreen(list, 0)), 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(0, StartEdge(OnScreen(list, list.LoadMoreRow!)), 1);
        Assert.Equal(40, StartEdge(ItemOnScreen(list, 0)), 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRowMovingToTheEndOrTheEndRowChangingKeepsWhatShowsAlsoRightToLeft(bool rightToLeft)
    {
        // Right to left the end row is left of the items, on the side the offset counts from.
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100, 80)), ItemTemplate = new DataTemplate(() => new ColumnView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 40 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        double StartEdge(Rect rect) => rightToLeft ? 400 - rect.Right : rect.X;

        // Scrolled away: the row moving to the end, then hiding and showing there.
        list.ScrollToIndex(10, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        var at = ItemOnScreen(list, 10).X;
        list.LoadMorePosition = SkUiLoadMorePosition.End;
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);

        // At the start, the row moving to the end: the items take its place.
        list.LoadMorePosition = SkUiLoadMorePosition.Start;
        SkUiTestHelpers.Arrange(list, 400, 100);
        _ = list.ScrollToAsync(rightToLeft ? list.ContentSize.Width - list.ViewportSize.Width : 0, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(0, StartEdge(OnScreen(list, list.LoadMoreRow!)), 1);
        list.LoadMorePosition = SkUiLoadMorePosition.End;
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(0, StartEdge(ItemOnScreen(list, 0)), 1);
    }

    [Fact]
    public void AStartRowAfterAScrolledHeaderKeepsWhatShowsOnceScrolledPastTheHeader()
    {
        // A 60 DIP scrolled header, then the 40 DIP row. Scrolled within the header the row's place shows: it pushes the
        // items; scrolled past it, nothing moves.
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            Header = new SkUiBox { HeightRequest = 60 },
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(30, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(70, ItemOnScreen(list, 0).Y, 1);
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(30, list.ScrollY, 1);
        Assert.Equal(30, ItemOnScreen(list, 0).Y, 1); // took the row's place

        _ = list.ScrollToAsync(80, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(-20, ItemOnScreen(list, 0).Y, 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(-20, ItemOnScreen(list, 0).Y, 1); // stayed
        Assert.Equal(120, list.ScrollY, 1);
    }

    /// <summary>A load-more row 20 DIPs tall below 200 DIPs of width, 30 below 280, 40 from there (measured at the width offered).</summary>
    private sealed class WidthDependentRow : SkUiBox
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
            new(widthConstraint, widthConstraint < 200 ? 20 : widthConstraint < 280 ? 30 : 40);
    }

    [Fact]
    public void AStartRowUnderAStickyHeaderCountsAsScrolledAway()
    {
        // A 60 DIP sticky header covers the start: scrolled 50, the 40 DIP row is under it and item 1 (at 100) is the first
        // row that shows whole. The row hiding moves nothing that shows; at the start it shows below the header.
        var more = true;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        list.SetHeader(new SkUiBox { HeightRequest = 60 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(60, OnScreen(list, list.LoadMoreRow!).Y, 1);
        _ = list.ScrollToAsync(50, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(100, ItemOnScreen(list, 1).Y, 1);

        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(100, ItemOnScreen(list, 1).Y, 1);
        Assert.Equal(10, list.ScrollY, 1);

        _ = list.ScrollToAsync(0, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, list.ScrollY, 1);
        Assert.Equal(60, OnScreen(list, list.LoadMoreRow!).Y, 1);
        Assert.Equal(100, ItemOnScreen(list, 0).Y, 1);
    }

    [Theory]
    [InlineData(60, 70)] // past a scrolled header: the probe's correction crosses back over the header's end
    [InlineData(0, 10)] // scrolled into the row: the probe's correction stops at the start
    public void AMeasureAtAnotherWidthBeforeTheLayoutCountsOnlyTheLayout(double header, double offset)
    {
        // Laid out at 300 (the row 40 tall), measured at 150 (20), then laid out at 250 (30): the offset follows the row from
        // where the last layout left it (scrolled away), as if the measure at 150 had not been.
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            Header = header > 0 ? new SkUiBox { HeightRequest = header } : null,
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = new Command(_ => { }),
            LoadMoreTemplate = new DataTemplate(() => new WidthDependentRow()),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(offset, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var at = ItemOnScreen(list, 1).Y;

        ((IView)list).Measure(150, 500);
        Assert.Equal(20, list.LoadMoreRow!.DesiredSize.Height, 1);
        SkUiTestHelpers.Arrange(list, 250, 500);
        Assert.Equal(30, list.LoadMoreRow.Height, 1);
        Assert.Equal(offset - 10, list.ScrollY, 1);
        Assert.Equal(at, ItemOnScreen(list, 1).Y, 1);
    }

    [Theory]
    [InlineData(false, 60, 0)] // a sticky header
    [InlineData(false, 0, 40)] // a sticky footer
    [InlineData(false, 60, 40)]
    [InlineData(true, 60, 0)]
    [InlineData(true, 0, 40)]
    [InlineData(true, 60, 40)]
    public void AStartRowWithStickyPartsKeepsWhatShowsInHorizontalListsAlsoRightToLeft(bool rightToLeft, double header, double footer)
    {
        // A 40 DIP row before 80 DIP items, a sticky header at the start and a sticky footer at the end of a horizontal list
        // (right to left: the header at the right). At the start the row shows after the header and pushes the items; while
        // scrolled away it moves nothing that shows.
        var more = false;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100, 80)), ItemTemplate = new DataTemplate(() => new ColumnView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 40 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        if (header > 0)
            list.SetHeader(new SkUiBox { WidthRequest = header }, sticky: true);
        if (footer > 0)
            list.SetFooter(new SkUiBox { WidthRequest = footer }, sticky: true);
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        double StartEdge(Rect rect) => rightToLeft ? 400 - rect.Right : rect.X;
        Assert.Equal(header, StartEdge(ItemOnScreen(list, 0)), 1);

        // At the start: the row shows after the header, the items move on.
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(header, StartEdge(OnScreen(list, list.LoadMoreRow!)), 1);
        Assert.Equal(header + 40, StartEdge(ItemOnScreen(list, 0)), 1);
        Assert.Equal(rightToLeft ? list.ContentSize.Width - list.ViewportSize.Width : 0, list.ScrollX, 1);

        // Scrolled away: hiding and showing again moves nothing.
        list.ScrollToIndex(10, ScrollToPosition.Start, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        var at = ItemOnScreen(list, 10).X;
        more = false;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.Equal(at, ItemOnScreen(list, 10).X, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartRowAppearingUnderAStickyHeaderKeepsWhatShowsAlsoRightToLeft(bool rightToLeft)
    {
        // Scrolled 30 from the start under a 60 DIP sticky header (right to left: at the right), less than the header: the
        // row's place is under the header, scrolled away. The 40 DIP row appearing moves nothing that shows.
        var more = false;
        var command = new Command(_ => { }, () => more);
        var list = new SkUiCollectionView
        {
            Orientation = ItemsLayoutOrientation.Horizontal,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100, 80)), ItemTemplate = new DataTemplate(() => new ColumnView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { WidthRequest = 40 }),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        list.SetHeader(new SkUiBox { WidthRequest = 60 }, sticky: true);
        SkUiTestHelpers.Arrange(list, 400, 100);
        SkUiTestHelpers.Arrange(list, 400, 100);
        _ = list.ScrollToAsync(rightToLeft ? list.ContentSize.Width - list.ViewportSize.Width - 30 : 30, animated: false);
        SkUiTestHelpers.Arrange(list, 400, 100);
        var at = ItemOnScreen(list, 1).X;

        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 400, 100);
        Assert.True(list.LoadMoreRow!.IsVisible);
        Assert.Equal(at, ItemOnScreen(list, 1).X, 1);
    }

    [Fact]
    public void AStartRowAppearingAsTheHeaderGrowsCountsWhereTheRowWas()
    {
        // Scrolled 30 into the items with no header and no row; the scrolled header grows to 60 as the 40 DIP row appears
        // in the same layout. The row's place (0 at the last layout) was scrolled away: the offset follows the row (the
        // header's own growth moves the items, as it always has).
        var more = false;
        var command = new Command(_ => { }, () => more);
        var header = new SkUiBox { HeightRequest = 0 };
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            Header = header,
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = command,
            LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(30, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(-30, ItemOnScreen(list, 0).Y, 1);

        header.HeightRequest = 60;
        more = true;
        command.Raise();
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(70, list.ScrollY, 1);
        Assert.Equal(30, ItemOnScreen(list, 0).Y, 1); // moved by the header only
    }

    [Fact]
    public void TheItemsDoNotLayOutForTheCorrectionWithTheirOldPlace()
    {
        // Scrolled 100 with a 40 DIP spinner at the start, item 1 shows first. The spinner hides with nothing loaded: the
        // offset follows (60). Laid out with their old place meanwhile, the items would see item 0 show and ask again.
        var loads = 0;
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMorePosition = SkUiLoadMorePosition.Start,
            LoadMoreCommand = new Command(_ => loads++), LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);
        _ = list.ScrollToAsync(100, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, list.FirstVisibleIndex);

        list.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(60, list.ScrollY, 1);
        Assert.Equal(-10, ItemOnScreen(list, 1).Y, 1);
        Assert.Equal(1, list.FirstVisibleIndex);
        Assert.Equal(1, loads);
    }

    [Fact]
    public void ARowChangingItsOwnLengthKeepsWhatShows()
    {
        // The template's view grows by itself (nothing in the load-more state changed) while scrolled away: item 10 stays.
        SkUiBox? content = null;
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 100)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Manual, LoadMorePosition = SkUiLoadMorePosition.Start, LoadMoreCommand = new Command(_ => { }),
            LoadMoreTemplate = new DataTemplate(() => content = new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        _ = list.ScrollToAsync(540, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 10).Y, 1);

        content!.HeightRequest = 80;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(0, ItemOnScreen(list, 10).Y, 1);
        Assert.Equal(580, list.ScrollY, 1);
    }

    [Fact]
    public void TheRowHidingWhileScrolledIntoItStopsAtTheStartAndAsksNothingInTheLayout()
    {
        // Scrolled 10 into a 40 DIP spinner that hides with nothing loaded: the offset stops at 0 (never reported below it),
        // and a load that brought nothing is not asked again by the correction.
        var loads = 0;
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Rows(0, 20)), ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMorePosition = SkUiLoadMorePosition.Start,
            LoadMoreCommand = new Command(_ => loads++), LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);
        _ = list.ScrollToAsync(10, animated: false);
        SkUiTestHelpers.Arrange(list, 300, 500);
        var lowest = double.MaxValue;
        list.Scrolled += (_, args) => lowest = Math.Min(lowest, args.ScrollY);

        list.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.False(list.LoadMoreRow!.IsVisible);
        Assert.True(lowest >= 0, $"Scrolled reported {lowest}");
        Assert.Equal(0, list.ScrollY, 1);
        Assert.Equal(0, ItemOnScreen(list, 0).Y, 1);
        Assert.Equal(1, loads);
    }

    [Fact]
    public void TheSpinnerHidingAsOlderItemsArriveKeepsWhatShows()
    {
        // A chat: Auto at the start shows its spinner at the top and loads; the app inserts the older items and ends the load
        // in the same layout. The former first item stays where it showed, below the spinner.
        var rows = new ObservableCollection<Row>(Rows(100, 20));
        var loads = 0;
        var list = new SkUiCollectionView
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new RowView()),
            LoadMoreMode = SkUiLoadMoreMode.Auto, LoadMorePosition = SkUiLoadMorePosition.Start,
            LoadMoreCommand = new Command(_ => loads++), LoadMoreTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 40 }),
            Overscroll = SkUiOverscrollMode.None, PrefetchBudget = TimeSpan.FromSeconds(10)
        };
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads); // asked after the layout: the spinner shows with the next one
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.True(list.LoadMoreRow!.IsVisible);
        Assert.Equal(0, OnScreen(list, list.LoadMoreRow).Y, 1);
        Assert.Equal(40, ItemOnScreen(list, 0).Y, 1);

        for (var index = 0; index < 10; index++)
            rows.Insert(0, new Row(99 - index));
        list.IsLoadMoreActive = false;
        SkUiTestHelpers.Arrange(list, 300, 500);
        Assert.Equal(1, loads);
        Assert.False(list.LoadMoreRow.IsVisible);
        Assert.Equal(40, ItemOnScreen(list, 10).Y, 1); // the former first item stayed
        Assert.Equal(10 * 50 - 40, list.ScrollY, 1);
    }

    #endregion

    [Fact]
    public void ACellClipsContentWiderThanItself()
    {
        // Item 0 shows a 160 wide box in a 100 wide grid cell: the box stops at the cell's edge, not over item 1.
        var list = new SkUiCollectionView
        {
            ItemsSource = new ObservableCollection<Row>(Enumerable.Range(0, 2).Select(index => new Row(index))),
            ItemTemplate = new DataTemplate(() =>
            {
                var stack = new SkUiHorizontalStackLayout { HeightRequest = 50 };
                stack.BindingContextChanged += (_, _) =>
                {
                    if (stack.BindingContext is Row { Index: 0 } && stack.Children.Count == 0)
                        stack.Children.Add(new SkUiBox { WidthRequest = 160, Color = Colors.Red });
                };
                return stack;
            }),
            Span = 2,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };
        using var surface = new SkUiTestSurface(list, 200, 100);
        var bitmap = surface.Frame();
        Assert.Equal(SKColors.Red, bitmap.GetPixel(90, 25));
        Assert.NotEqual(SKColors.Red, bitmap.GetPixel(130, 25));

        // ClipItemsToBounds off: the cells that exist draw past their edges (item 1's cell is transparent over it).
        list.ClipItemsToBounds = false;
        Assert.Equal(SKColors.Red, surface.Frame().GetPixel(130, 25));
        // Cells made after it (a new template) do too; on again, they clip.
        list.ItemTemplate = new DataTemplate(((DataTemplate)list.ItemTemplate!).LoadTemplate);
        Assert.Equal(SKColors.Red, surface.Frame().GetPixel(130, 25));
        list.ClipItemsToBounds = true;
        Assert.NotEqual(SKColors.Red, surface.Frame().GetPixel(130, 25));
    }
}

internal static class RectRounding
{
    public static Rect Round(this Rect rect) => new(Math.Round(rect.X), Math.Round(rect.Y), Math.Round(rect.Width), Math.Round(rect.Height));
}
