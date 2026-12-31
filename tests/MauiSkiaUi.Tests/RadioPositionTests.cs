using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>A radio button's place in its group for screen readers ("2 of 4"), on both layers, and Android's element around a group (1.23).</summary>
[Collection(RuntimeXamlCollection.Name)]
public class RadioPositionTests
{
    private const string Plan = "plan", Size = "size";

    private static SkUiRadioButton Radio(string? group = null) => new() { GroupName = group, HeightRequest = 30, WidthRequest = 60 };

    private static SkUiCoreRadioButton CoreRadio()
    {
        var radio = new SkUiCoreRadioButton();
        radio.SetHeight(30).SetWidth(60);
        return radio;
    }

    private static SkUiBox Box(double height = 30) => new() { HeightRequest = height, WidthRequest = 60 };

    private static SkUiVerticalStackLayout Stack(params ISkUiView[] children)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static SkUiSemanticsTree Build(SkUiView root, bool addRadioGroups = false) => SkUiSemanticsTree.Build(root, addRadioGroups: addRadioGroups);

    /// <summary>The places read for <paramref name="radios"/>, "2/4" each; "-" without one, "" for what is not in the tree.</summary>
    private static string Places(SkUiSemanticsTree tree, params ISkUiAccessibleNode[] radios) => string.Join(' ', radios.Select(radio =>
        tree.Find(radio) is not { } node ? "" : node.Position is { } position ? $"{position.Place}/{position.Count}" : "-"));

    [Fact]
    public void AnUnnamedGroupCountsItsShownRadioButtonsAlsoDisabledOnes()
    {
        SkUiRadioButton a = Radio(), hidden = Radio(), disabled = Radio(), c = Radio(), alone = Radio(), silent = Radio();
        hidden.IsVisible = false;
        disabled.IsEnabled = false;
        AutomationProperties.SetIsInAccessibleTree(silent, false);
        var root = Stack(Stack(a, hidden, disabled, silent, c), Stack(alone));
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.Equal("1/3 2/3 3/3 -", Places(Build(root), a, disabled, c, alone));

        hidden.IsVisible = true;
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.Equal("1/4 2/4 3/4 4/4", Places(Build(root), a, hidden, disabled, c));
    }

    [Fact]
    public void ANamedGroupIsCountedAcrossRowsButNotAcrossSurfaces()
    {
        SkUiRadioButton a = Radio(Plan), small = Radio(Size), b = Radio(Plan), large = Radio(Size), elsewhere = Radio(Plan);
        var first = Stack(new SkUiHorizontalStackLayout { Children = { a, small } }, new SkUiBorder { Content = Stack(b, large) });
        var second = Stack(elsewhere);
        _ = new ContentPage { Content = new VerticalStackLayout { Children = { first, second } } };
        SkUiTestHelpers.Arrange(first, 300, 300);
        SkUiTestHelpers.Arrange(second, 300, 300);
        Assert.Equal("1/2 2/2 1/2 2/2", Places(Build(first), a, b, small, large));
        Assert.Equal("-", Places(Build(second), elsewhere));
    }

    [Fact]
    public void RadioButtonsScrolledOutOfViewCount()
    {
        SkUiRadioButton a = Radio(), b = Radio(), far = Radio();
        var root = new SkUiScrollView { Content = Stack(a, b, Box(1000), far) };
        SkUiTestHelpers.Arrange(root, 300, 100);
        Assert.Equal("1/3 2/3 ", Places(Build(root), a, b, far));
    }

    [Fact]
    public void ACoreGroupIsCountedInDrawnOrderAndFollowsTheGrouping()
    {
        SkUiCoreRadioButton a = CoreRadio(), b = CoreRadio(), c = CoreRadio();
        var column = new SkUiCoreVerticalStackLayout();
        column.Add(a);
        column.Add(b);
        column.Add(c);
        var root = new SkUiContentView { Content = new SkUiCoreHost().SetContent(column) };
        SkUiTestHelpers.Arrange(root, 300, 300);
        var owner = new SkUiSemanticsOwner(root);
        Assert.Equal("- - -", Places(owner.Tree, a, b, c));

        // Without a frame in between: grouping draws nothing.
        var group = SkUiCoreRadioButtons.Group([c, a, b]);
        Assert.Equal("1/3 2/3 3/3", Places(owner.Tree, a, b, c));
        group.Dispose();
        Assert.Equal("- - -", Places(owner.Tree, a, b, c));
    }

    [Fact]
    public void ANewGroupNameIsReadAtOnce()
    {
        SkUiRadioButton a = Radio(Plan), b = Radio(Plan), c = Radio();
        var root = Stack(a, b, c);
        SkUiTestHelpers.Arrange(root, 300, 300);
        var owner = new SkUiSemanticsOwner(root);
        Assert.Equal("1/2 2/2 -", Places(owner.Tree, a, b, c));
        c.GroupName = Plan;
        Assert.Equal("1/3 2/3 3/3", Places(owner.Tree, a, b, c));
    }

    [Fact]
    public void AGroupOverTheRowsOfAVirtualListHasNoPlacesButOneInsideARowHas()
    {
        var across = new List<SkUiRadioButton>();
        var inside = new List<SkUiRadioButton>();
        var list = new SkUiVirtualScrollView
        {
            ItemExtent = 60,
            ItemFactoryCount = 100,
            ItemFactory = _ =>
            {
                SkUiRadioButton named = Radio(Plan), first = Radio(), second = Radio();
                across.Add(named);
                inside.AddRange([first, second]);
                return new SkUiHorizontalStackLayout { Children = { named, new SkUiHorizontalStackLayout { Children = { first, second } } } };
            }
        };
        var root = new SkUiContentView { Content = list };
        var page = new ContentPage { Content = root }; // the named group is the page's, so it goes over the rows
        SkUiTestHelpers.Arrange(root, 300, 200);
        var tree = Build(root);
        Assert.True(across.Count > 1);
        Assert.Equal("- 1/2 2/2", Places(tree, across[0], inside[0], inside[1]));
        GC.KeepAlive(page);
    }

    [Fact]
    public void AGroupOverTheRowsOfACoreVirtualListHasNoPlaces()
    {
        var radios = Enumerable.Range(0, 100).Select(_ => CoreRadio()).ToList();
        using var group = SkUiCoreRadioButtons.Group(radios);
        var list = new SkUiCoreVirtualStackLayout { ItemFactory = index => radios[index], ItemFactoryCount = radios.Count };
        var root = new SkUiContentView { Content = new SkUiCoreHost().SetContent(new SkUiCoreScrollView { Content = list }) };
        SkUiTestHelpers.Arrange(root, 300, 200);
        Assert.Equal("- -", Places(Build(root), radios[0], radios[1]));
    }

    /// <summary>Rows taller than the viewport: with one of them there is nothing to tell a page's group in it from one that goes on.</summary>
    [Fact]
    public void InTheOnlyRowThatExistsOnlyAGroupOfItsOwnHasPlaces()
    {
        var rows = new List<SkUiRadioButton[]>();
        var list = new SkUiVirtualScrollView
        {
            ItemExtent = 900,
            ItemFactoryCount = 5,
            ItemFactory = _ =>
            {
                SkUiRadioButton[] row = [Radio(Plan), Radio(Plan), Radio(), Radio()];
                rows.Add(row);
                return Stack(row);
            }
        };
        var root = new SkUiContentView { Content = list };
        var page = new ContentPage { Content = root };
        SkUiTestHelpers.Arrange(root, 300, 200);
        Assert.Equal("- - 1/2 2/2", Places(Build(root), Assert.Single(rows)));
        GC.KeepAlive(page);
    }

    /// <summary>A grid row has all its cells, so a group over them is complete as one inside a list's row is.</summary>
    [Fact]
    public void AGroupOverTheCellsOfOneGridRowHasPlaces()
    {
        var radios = new List<SkUiRadioButton>();
        var list = new SkUiCollectionView
        {
            Span = 2, ItemsSource = Enumerable.Range(0, 4).ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                var radio = Radio(radios.Count < 2 ? Plan : Size);
                radios.Add(radio);
                return radio;
            })
        };
        var root = new SkUiContentView { Content = list };
        var page = new ContentPage { Content = root };
        SkUiTestHelpers.Arrange(root, 300, 300);
        var tree = Build(root);
        Assert.Equal("1/2 2/2 1/2 2/2", Places(tree, [.. radios.Where(radio => tree.Find(radio) is not null)]));
        GC.KeepAlive(page);
    }

    /// <summary>A grid row is complete, so a cell alone in the last one is not the only item while there are other rows.</summary>
    [Theory]
    [InlineData(3, "1/2 1/2 1/2")]
    [InlineData(1, "-")]
    public void ACellAloneInAGridsLastRowIsNotTheOnlyItem(int count, string places)
    {
        var firsts = new List<SkUiRadioButton>();
        var list = new SkUiCollectionView
        {
            Span = 2, ItemsSource = Enumerable.Range(0, count).ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                var name = $"item {firsts.Count}"; // a group of its own by name, as in a list of questions
                SkUiRadioButton a = Radio(name), b = Radio(name);
                firsts.Add(a);
                return Stack(a, b);
            })
        };
        var root = new SkUiContentView { Content = list };
        var page = new ContentPage { Content = root };
        SkUiTestHelpers.Arrange(root, 300, 300);
        var tree = Build(root);
        Assert.Equal(places, Places(tree, [.. firsts.Where(radio => tree.Find(radio) is not null)]));
        GC.KeepAlive(page);
    }

    [Theory]
    [InlineData(false, "- -")]
    [InlineData(true, "1/2 2/2")]
    public void InTheOnlyRowThatExistsACoreGroupHasPlacesIfAllOfItIsThere(bool ofTheRow, string places)
    {
        SkUiCoreRadioButton a = CoreRadio(), b = CoreRadio(), elsewhere = CoreRadio();
        using var group = SkUiCoreRadioButtons.Group(ofTheRow ? [a, b] : [a, b, elsewhere]);
        var row = new SkUiCoreVerticalStackLayout();
        row.Add(a);
        row.Add(b);
        row.Add(new SkUiCoreBox().SetHeight(900));
        var list = new SkUiCoreVirtualStackLayout { ItemFactory = index => index == 0 ? row : new SkUiCoreBox().SetHeight(900), ItemFactoryCount = 5, ItemExtent = 960 };
        var root = new SkUiContentView { Content = new SkUiCoreHost().SetContent(new SkUiCoreScrollView { Content = list }) };
        SkUiTestHelpers.Arrange(root, 300, 200);
        Assert.Equal(places, Places(Build(root), a, b));
    }

    /// <summary>TalkBack is not told of what a looping carousel shows from its other end: with a group element that is the element.</summary>
    [Fact]
    public void AGroupElementOnAPageFromTheOtherEndIsPastTheWrap()
    {
        var carousel = new SkUiCarouselView
        {
            Loop = true, PeekAreaInsets = new Thickness(40, 0), ItemsSource = Enumerable.Range(0, 5).ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                SkUiRadioButton a = Radio(), b = Radio();
                a.HorizontalOptions = b.HorizontalOptions = LayoutOptions.Start; // the next page's reach into the inset
                return Stack(a, b);
            }),
            Position = 4
        };
        using var surface = new SkUiTestSurface(carousel, 300, 200);
        surface.Frame(0);
        var tree = Build(carousel, addRadioGroups: true);
        var groups = tree.Flatten().Where(static node => node.GroupCount > 0).ToList();
        var wrapped = Assert.Single(groups, static node => node.IsPastWrap);
        Assert.True(groups.Count > 1);
        Assert.All(wrapped.Children, child => Assert.Same(wrapped, child.PastWrap));
        Assert.All(wrapped.Children, child => Assert.True(child.IsListed(null))); // hidden with their group, not in it
        Assert.False(wrapped.IsListed(null));
        Assert.True(wrapped.IsListed(wrapped.Children[0]));
    }

    [Fact]
    public void AChangedPlaceIsReported()
    {
        SkUiRadioButton a = Radio(), b = Radio(), far = Radio();
        var root = new SkUiScrollView { Content = Stack(a, b, Box(1000), far) };
        SkUiTestHelpers.Arrange(root, 300, 100);
        var before = Build(root);
        far.IsVisible = false; // out of view: only the count tells
        SkUiTestHelpers.Arrange(root, 300, 100);
        var after = Build(root);
        Assert.Contains(after.Find(a)!.Id, after.Diff(before).Changed);
    }

    [Fact]
    public void AGroupElementHoldsEachGroupFromItsFirstToItsLast()
    {
        SkUiRadioButton a = Radio(Plan), b = Radio(Plan), small = Radio(Size), large = Radio(Size), alone = Radio("alone");
        var title = new SkUiButton { Text = "Between", HeightRequest = 30, WidthRequest = 60 };
        var root = Stack(a, title, b, small, large, alone);
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.DoesNotContain(Build(root).Flatten(), static node => node.GroupCount > 0);

        var tree = Build(root, addRadioGroups: true);
        Assert.Equal([2, 2, 0], tree.Root.Children.Select(static node => node.GroupCount));
        var plan = tree.Root.Children[0];
        Assert.Equal([a, title, b], plan.Children.Select(static node => node.Source));
        Assert.All(plan.Children, child => Assert.Same(plan, child.Parent));
        Assert.Equal(new Rect(120, 0, 60, 90), plan.Bounds);
        Assert.Same(plan, tree.Find(plan.Id));
        Assert.Equal("1/2 2/2 1/2 2/2 -", Places(tree, a, b, small, large, alone));

        // No stop of a reader, nor hit: what is in it is. The same element in the next tree.
        Assert.False(plan.IsReadingStop);
        Assert.Same(tree.Find(b), tree.HitTest(new Point(130, 70)));
        Assert.Equal([plan.Id, tree.Root.Children[1].Id], Build(root, addRadioGroups: true).Root.Children.Take(2).Select(static node => node.Id));
        Assert.False(Build(root, addRadioGroups: true).Diff(tree).StructureChanged);
    }

    /// <summary>An old TalkBack reads "in list" for the element around a group and no place: none for it, and the place in words.</summary>
    [Fact]
    public void AnOldReaderHasThePlaceInWordsAndNoGroupElement()
    {
        SkUiRadioButton a = Radio(Plan), b = Radio(Plan), alone = Radio("alone");
        var root = Stack(a, b, alone);
        SkUiTestHelpers.Arrange(root, 300, 400);
        var owner = new SkUiSemanticsOwner(root) { AddsRadioGroups = true };
        Assert.Equal(2, owner.Tree.Root.Children[0].GroupCount);

        owner.AddsRadioGroups = false; // the reader turned out to be an old one
        Assert.DoesNotContain(owner.Tree.Flatten(), static node => node.GroupCount > 0);
        Assert.Equal(["1 of 2", "2 of 2", null], new[] { a, b, alone }.Select(radio => owner.Tree.Find(radio)!.PlaceText));
        var tree = owner.Tree;
        owner.AddsRadioGroups = false;
        Assert.Same(tree, owner.Tree);
    }

    [Fact]
    public void AGroupElementSpansRowsAndIsInsideTheScroller()
    {
        SkUiRadioButton a = Radio(Plan), b = Radio(Plan), far = Radio(Plan);
        var root = new SkUiScrollView { Content = Stack(new SkUiBorder { Content = a }, new SkUiHorizontalStackLayout { Children = { Box(), b } }, Box(1000), far) };
        var page = new ContentPage { Content = root }; // a group with a name is the page's: without one only siblings are in it
        SkUiTestHelpers.Arrange(root, 300, 100);
        var tree = Build(root, addRadioGroups: true);
        var group = Assert.Single(tree.Flatten(), static node => node.GroupCount > 0);
        Assert.Equal(3, group.GroupCount); // also the one scrolled out
        Assert.Equal(SkUiSemanticsRole.ScrollView, group.Parent!.Role);
        Assert.Equal([a, b], group.Children.Select(static node => node.Source));
        GC.KeepAlive(page);
    }

    [Fact]
    public void OfTwoMixedGroupsOnlyTheFirstHasPlacesWithGroupElements()
    {
        SkUiRadioButton a = Radio(Plan), small = Radio(Size), b = Radio(Plan), large = Radio(Size);
        var root = Stack(a, small, b, large);
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.Equal("1/2 1/2 2/2 2/2", Places(Build(root), a, small, b, large));
        var tree = Build(root, addRadioGroups: true);
        Assert.Equal("1/2 - 2/2 -", Places(tree, a, small, b, large));
        Assert.Single(tree.Flatten(), static node => node.GroupCount > 0);
    }

    [Fact]
    public void AGroupAroundAnotherGroupHasNoPlacesWithGroupElements()
    {
        SkUiRadioButton outerFirst = Radio(Plan), outerLast = Radio(Plan), b = Radio(), c = Radio();
        // The inner group is found first: it starts before the outer one.
        var root = Stack(Stack(b, c), outerFirst, outerLast);
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.Equal("1/2 2/2 1/2 2/2", Places(Build(root, addRadioGroups: true), b, c, outerFirst, outerLast));

        SkUiRadioButton first = Radio(Plan), x = Radio(Size), y = Radio(Size), last = Radio(Plan);
        var nested = Stack(first, Stack(x, y), last);
        SkUiTestHelpers.Arrange(nested, 300, 600);
        Assert.Equal("1/2 - - 2/2", Places(Build(nested, addRadioGroups: true), first, x, y, last));
    }

    [Fact]
    public void AModalPaneCountsItsOwnRadioButtons()
    {
        SkUiRadioButton behind = Radio(Plan), a = Radio(Plan), b = Radio(Plan);
        var sheet = new SkUiSheet { Content = Stack(a, b) };
        var root = new SkUiContentView { Content = new SkUiGrid { Children = { Stack(behind), sheet } } };
        SkUiTestHelpers.Arrange(root, 300, 600);
        sheet.IsOpen = true;
        SkUiTestHelpers.Arrange(root, 300, 600);
        Assert.Equal(" 1/2 2/2", Places(Build(root), behind, a, b));
    }
}
