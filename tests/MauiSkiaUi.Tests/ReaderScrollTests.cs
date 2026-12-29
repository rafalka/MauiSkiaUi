using System.Collections.ObjectModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// What the Android bridge tells TalkBack as it scrolls by itself to read on: which way there is more, where the element it was on went, and
/// how far the scroller moved. Elements get their size from the carousel or a request, not from text (no fonts on Linux CI).
/// </summary>
public class ReaderScrollTests
{
    private const int Count = 4;

    private const SkUiSemanticsActions BothWays = SkUiSemanticsActions.ScrollForward | SkUiSemanticsActions.ScrollBackward;

    private sealed record Carousel(SkUiView Root, Func<int> Position, SkUiScrollController Scroller, ObservableCollection<string> Items, Action<Action> OnMoved);

    private static Carousel Make(bool core, bool loop, bool rightToLeft = false, int count = Count, double peek = 0, int perPage = 1)
    {
        var items = new ObservableCollection<string>(Enumerable.Range(0, count).Select(static index => $"Card {index}"));
        Carousel carousel;
        if (core)
        {
            var view = new SkUiCoreCarouselView().SetLoop(loop).SetPeekAreaInsets(new Thickness(peek, 0)).SetItemsPerSnapPoint(perPage).SetItemsSource(items);
            carousel = new Carousel(new SkUiCoreHost().SetContent(view), () => view.Position, ((ISkUiScrollHost)view.ScrollView).Scroller, items,
                moved => view.PositionChanged += (_, _) => moved());
        }
        else
        {
            var view = new SkUiCarouselView { Loop = loop, PeekAreaInsets = new Thickness(peek, 0), ItemsPerSnapPoint = perPage, ItemsSource = items };
            carousel = new Carousel(new SkUiContentView { Content = view }, () => view.Position, ((ISkUiScrollHost)view.ScrollView).Scroller, items,
                moved => view.PositionChanged += (_, _) => moved());
        }
        if (rightToLeft)
            carousel.Root.FlowDirection = FlowDirection.RightToLeft;
        return carousel;
    }

    private static SkUiSemanticsNode ScrollerIn(SkUiSemanticsOwner owner) =>
        Assert.Single(owner.Tree.Flatten(), static node => node.Role == SkUiSemanticsRole.ScrollView);

    private double _time;

    /// <summary>Scrolls as a reader that reads on from <paramref name="focused"/>, and waits until it is there.</summary>
    private void ReadOn(SkUiTestSurface surface, SkUiSemanticsOwner owner, SkUiSemanticsNode focused, bool forward)
    {
        var scroller = ScrollerIn(owner);
        Assert.True(owner.PerformReaderScroll(focused.Id, scroller.Id, forward));
        Settle(surface);
        owner.EndReaderScroll(scroller.Id);
    }

    private void Settle(SkUiTestSurface surface)
    {
        for (var until = _time + 1500; _time <= until; _time += 16)
            surface.Frame(_time);
    }

    public static TheoryData<bool, bool, bool> Carousels()
    {
        var data = new TheoryData<bool, bool, bool>();
        foreach (var core in new[] { false, true })
            foreach (var loop in new[] { false, true })
                foreach (var rightToLeft in new[] { false, true })
                    data.Add(core, loop, rightToLeft);
        return data;
    }

    [Theory]
    [MemberData(nameof(Carousels))]
    public void ReadingOnReadsEachCardOnceAndLeavesTheCarousel(bool core, bool loop, bool rightToLeft)
    {
        var carousel = Make(core, loop, rightToLeft);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        // Towards larger offsets: the next card, right to left the previous one.
        var (next, previous) = rightToLeft
            ? (SkUiSemanticsActions.ScrollBackward, SkUiSemanticsActions.ScrollForward)
            : (SkUiSemanticsActions.ScrollForward, SkUiSemanticsActions.ScrollBackward);

        var read = new List<string?>();
        while (read.Count <= Count)
        {
            var scroller = ScrollerIn(owner);
            var card = Assert.Single(scroller.Children);
            read.Add(card.Label);
            // Going round stays possible: other readers scroll only when they are told to.
            var offered = scroller.ScrollAction(forward: true) | scroller.ScrollAction(forward: false);
            Assert.Equal(loop ? BothWays : offered, scroller.Actions & BothWays);
            Assert.Equal(carousel.Position() > 0, (offered & previous) != 0);
            if ((offered & next) == 0)
                break;
            ReadOn(surface, owner, card, forward: next == SkUiSemanticsActions.ScrollForward);
        }
        Assert.Equal(["Card 0", "Card 1", "Card 2", "Card 3"], read);
    }

    /// <summary>Reads on from <paramref name="from"/> as TalkBack does, card by card and scrolling where none is left, until it leaves the carousel.</summary>
    private List<string?> ReadToTheEnd(SkUiTestSurface surface, SkUiSemanticsOwner owner, SkUiSemanticsNode from, bool forward, int limit)
    {
        var (focused, read) = (from, new List<string?> { from.Label });
        while (read.Count < limit)
        {
            if (Next() is null)
            {
                if (ScrollerIn(owner).ScrollAction(forward) == SkUiSemanticsActions.None)
                    break;
                ReadOn(surface, owner, focused, forward);
            }
            if (Next() is not { } next)
                break;
            focused = next;
            read.Add(next.Label);
            SkUiSemantics.BringIntoView(next.Source!);
            Settle(surface);
        }
        return read;

        // Among the children the bridge lists, with a lost element at the end it went to.
        SkUiSemanticsNode? Next()
        {
            var listed = ScrollerIn(owner).Children.Where(child => child.IsListed(owner.Tree.Find(focused.Id))).ToList();
            var at = listed.FindIndex(child => child.Id == focused.Id);
            if (at < 0)
            {
                Assert.Equal(forward, owner.ScrolledOutPlace(focused.Id)?.Before);
                at = forward ? -1 : listed.Count;
            }
            return listed.ElementAtOrDefault(forward ? at + 1 : at - 1);
        }
    }

    public static TheoryData<bool, int, double, int> CarouselsThatShowNeighbours()
    {
        var data = new TheoryData<bool, int, double, int>();
        foreach (var core in new[] { false, true })
        {
            foreach (var count in new[] { 3, 4, 5 })
                data.Add(core, count, 40, 1);
            data.Add(core, 5, 0, 2); // the last page has room for the first card
            data.Add(core, 5, 40, 2);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(CarouselsThatShowNeighbours))]
    public void ReadingOnDoesNotGoRoundOverANeighbourThatShows(bool core, int count, double peek, int perPage)
    {
        var carousel = Make(core, loop: true, count: count, peek: peek, perPage: perPage);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        var cards = carousel.Items.ToList<string?>();
        SkUiSemanticsNode Card(string? label) => ScrollerIn(owner).Children.First(child => child.Label == label && !child.IsPastWrap);

        // The last card shows before the first one: not listed, unless the reader is on it (touched) and goes on from it.
        if (peek > 0)
        {
            var neighbour = ScrollerIn(owner).Children[0];
            Assert.Equal((cards[^1], true), (neighbour.Label, neighbour.IsPastWrap));
            Assert.False(neighbour.IsListed(focused: null));
            Assert.True(neighbour.IsListed(neighbour));
        }

        Assert.Equal([cards[0]], ReadToTheEnd(surface, owner, Card(cards[0]), forward: false, 3 * count));
        Assert.Equal(cards, ReadToTheEnd(surface, owner, Card(cards[0]), forward: true, 3 * count));
        Assert.Equal(cards.AsEnumerable().Reverse(), ReadToTheEnd(surface, owner, Card(cards[^1]), forward: false, 3 * count));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void TheCardTheReaderWasOnKeepsItsPlaceInTheScroller(bool core, bool forward)
    {
        var carousel = Make(core, loop: true);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        Assert.True(owner.Perform(ScrollerIn(owner).Id, SkUiSemanticsActions.ScrollForward)); // a card on both sides
        Settle(surface);
        var scroller = ScrollerIn(owner);
        var card = Assert.Single(scroller.Children);

        ReadOn(surface, owner, card, forward);

        Assert.Null(owner.Tree.Find(card.Id)); // a whole card further
        Assert.Equal((scroller.Id, forward), owner.ScrolledOutPlace(card.Id));
        var shown = Assert.Single(ScrollerIn(owner).Children);
        Assert.Null(owner.ScrolledOutPlace(shown.Id)); // the reader went on to the card that shows

        // Not gone on yet: turning back brings it back, and on the way it is on the other side.
        ReadOn(surface, owner, card, !forward);
        Assert.NotNull(owner.Tree.Find(card.Id));
        Assert.Null(owner.ScrolledOutPlace(card.Id));
        ReadOn(surface, owner, card, forward);
        Assert.True(owner.PerformReaderScroll(card.Id, scroller.Id, !forward));
        Assert.Equal((scroller.Id, !forward), owner.ScrolledOutPlace(card.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedScrollLeavesThePlaceToTheOneOnItsWay(bool core)
    {
        var carousel = Make(core, loop: false, count: 2);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        var scroller = ScrollerIn(owner);
        var card = Assert.Single(scroller.Children);

        Assert.True(owner.PerformReaderScroll(card.Id, scroller.Id, forward: true));
        surface.Frame(_time += 16);
        Assert.NotNull(owner.Tree.Find(card.Id)); // still on its way out
        Assert.False(owner.PerformReaderScroll(card.Id, scroller.Id, forward: true)); // the last card is where it goes already
        Settle(surface);

        Assert.Null(owner.Tree.Find(card.Id));
        Assert.Equal((scroller.Id, true), owner.ScrolledOutPlace(card.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACardFromTheOtherEndIsListedWhileTheReaderIsOnOrInIt(bool core)
    {
        // The last page is the last card and, in the room it leaves, the first one.
        var carousel = Make(core, loop: true, count: 5, perPage: 2);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        Assert.True(owner.Perform(ScrollerIn(owner).Id, SkUiSemanticsActions.ScrollBackward));
        Settle(surface);
        var cards = ScrollerIn(owner).Children;
        Assert.Equal([("Card 4", false), ("Card 0", true)], cards.Select(static card => (card.Label, card.IsPastWrap)));
        var (last, first) = (cards[0], cards[1]);

        Assert.False(first.IsListed(last));
        Assert.True(first.IsListed(first));
        Assert.True(first.IsListed(new SkUiSemanticsNode { Id = SkUiSemanticsTree.NewId(), Parent = first })); // a button in the card
        Assert.Same(first, first.PastWrap);
        Assert.Null(last.PastWrap);

        Assert.Equal(["Card 0"], ReadToTheEnd(surface, owner, first, forward: true, 15));
        Assert.Equal(["Card 0", "Card 4", "Card 3", "Card 2", "Card 1", "Card 0"], ReadToTheEnd(surface, owner, first, forward: false, 15));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadingOnGoesOnWhenAHandlerChangesTheItems(bool core)
    {
        var carousel = Make(core, loop: true);
        var changes = 0;
        carousel.OnMoved(() =>
        {
            if (++changes == 1)
                carousel.Items.Insert(0, "New first");
            else if (changes == 2)
                carousel.Items.Add("New last");
        });
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        var read = new List<string?>();
        while (read.Count < 10)
        {
            var scroller = ScrollerIn(owner);
            var card = Assert.Single(scroller.Children);
            read.Add(card.Label);
            if (scroller.ScrollAction(forward: true) == SkUiSemanticsActions.None)
                break;
            ReadOn(surface, owner, card, forward: true);
        }
        Assert.Equal(["Card 0", "Card 1", "Card 2", "Card 3", "New last"], read);
    }

    [Fact]
    public void AnElementHasNoPlaceWhileItShowsOrWhenAnotherScrollerTookItAway()
    {
        var content = new SkUiVerticalStackLayout();
        for (var index = 0; index < 6; index++)
            content.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 100 });
        var button = new SkUiButton { Text = "Below", HeightRequest = 40 };
        var root = new SkUiVerticalStackLayout { Children = { new SkUiScrollView { Content = content, HeightRequest = 200 }, button } };
        using var surface = new SkUiTestSurface(root, 300, 400);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(root);
        var (first, second) = (ScrollerIn(owner).Children[0], ScrollerIn(owner).Children[1]);

        // A page is 160 of 200: the second row still shows, the first does not.
        ReadOn(surface, owner, second, forward: true);
        Assert.NotNull(owner.Tree.Find(second.Id));
        Assert.Null(owner.ScrolledOutPlace(second.Id));
        Assert.Null(owner.Tree.Find(first.Id));
        Assert.Null(owner.ScrolledOutPlace(first.Id)); // the reader was not on it

        // It still showed when the reader's scroll was over: a drag took it away, to the side the note knows nothing of.
        var scroller = Assert.IsAssignableFrom<ISkUiScrollHost>(ScrollerIn(owner).Source).Scroller;
        _ = scroller.ScrollToAsync(0, 400, animated: false);
        Settle(surface);
        Assert.Null(owner.Tree.Find(second.Id));
        Assert.Null(owner.ScrolledOutPlace(second.Id));

        // Not in the scroller at all, and gone for another reason.
        var below = Assert.Single(owner.Tree.Flatten(), static node => node.Label == "Below");
        ReadOn(surface, owner, below, forward: false);
        root.Children.Remove(button);
        surface.Frame(_time);
        Assert.Null(owner.Tree.Find(below.Id));
        Assert.Null(owner.ScrolledOutPlace(below.Id));
    }

    [Fact]
    public void ReachingTheLastCardOfALoopIsAChangeOfTheScroller()
    {
        // The bridge reports it, or a reader keeps the actions it read before.
        SkUiSemanticsNode Node(SkUiSemanticsActions wrapping) =>
            new() { Id = 1, Role = SkUiSemanticsRole.ScrollView, Actions = BothWays, WrappingActions = wrapping };
        Assert.True(Node(SkUiSemanticsActions.None).ContentEquals(Node(SkUiSemanticsActions.None)));
        Assert.False(Node(SkUiSemanticsActions.None).ContentEquals(Node(SkUiSemanticsActions.ScrollForward)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepAcrossTheMoveBackToTheMiddleIsOneCardLong(bool core)
    {
        var carousel = Make(core, loop: true);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        var jumped = false;
        for (var step = 0; step < 40; step++)
        {
            var (offset, travelled) = (carousel.Scroller.X, carousel.Scroller.Travelled);
            Assert.True(owner.Perform(ScrollerIn(owner).Id, SkUiSemanticsActions.ScrollForward)); // round and round, as only other readers do
            Settle(surface);
            jumped |= carousel.Scroller.X < offset;
            Assert.Equal(300, carousel.Scroller.Travelled.X - travelled.X, 0.5);
        }
        Assert.True(jumped);
    }

    /// <summary>A list of 32-high rows in a page, both 300 wide: 234 above it, then 120 of list and more page.</summary>
    private static (SkUiView Root, SkUiScrollController Page, SkUiScrollController List) ListInAPage(bool core, Thickness covered = default)
    {
        if (core)
        {
            var rows = new SkUiCoreVerticalStackLayout();
            for (var index = 0; index < 20; index++)
                rows.Add(new SkUiCoreLabel().SetText($"Row {index}").SetHeight(32));
            var list = new SkUiCoreScrollView();
            list.SetContent(rows).SetHeight(120);
            var around = new SkUiCoreVerticalStackLayout();
            around.Add(new SkUiCoreBox().SetHeight(234));
            around.Add(list);
            around.Add(new SkUiCoreBox().SetHeight(600));
            var page = new SkUiCoreScrollView().SetViewportInsets(covered);
            page.SetContent(around);
            return (new SkUiCoreHost().SetContent(page), ((ISkUiScrollHost)page).Scroller, ((ISkUiScrollHost)list).Scroller);
        }
        else
        {
            var rows = new SkUiVerticalStackLayout();
            for (var index = 0; index < 20; index++)
                rows.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 32 });
            var list = new SkUiScrollView { Content = rows, HeightRequest = 120 };
            var page = new SkUiScrollView
            {
                ViewportInsets = covered,
                Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 234 }, list, new SkUiBox { HeightRequest = 600 } } }
            };
            return (new SkUiContentView { Content = page }, ((ISkUiScrollHost)page).Scroller, ((ISkUiScrollHost)list).Scroller);
        }
    }

    private static SkUiSemanticsNode ElementOf(SkUiSemanticsOwner owner, SkUiScrollController scroller) =>
        Assert.Single(owner.Tree.Flatten(), node => ReferenceEquals((node.Source as ISkUiScrollHost)?.Scroller, scroller));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReaderThatDoesNotWaitGetsAPageAtOnce(bool core)
    {
        // Samsung's reader on Android 10 looks for the next element at the first report of a scroll. On the way there it was not there yet,
        // so the reader scrolled on, past it.
        var (root, page, _) = ListInAPage(core);
        using var surface = new SkUiTestSurface(root, 300, 300);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(root);
        var id = ElementOf(owner, page).Id;

        Assert.True(owner.PerformReaderScroll(id, id, forward: true, atOnce: true));
        Assert.False(page.IsMoving);
        Assert.Equal(240, page.Y, 0.5); // 80 % of 300

        // Asked for by the reader's action alone: the next one of a reader that waits glides.
        Assert.True(owner.PerformReaderScroll(id, id, forward: true));
        Assert.True(page.IsMoving);
        Settle(surface);
        Assert.Equal(480, page.Y, 0.5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageOfAListOverTheEdgeIsWhatShowsOfIt(bool core)
    {
        // 66 of the list's 120 show at the page's lower edge.
        var (root, page, list) = ListInAPage(core);
        using var surface = new SkUiTestSurface(root, 300, 300);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(root);
        var element = ElementOf(owner, list);
        Assert.Equal(66, element.Bounds.Height, 0.5);
        var last = element.Children[^1]; // the third row, with 2 of its 32

        Assert.True(owner.Perform(element.Id, SkUiSemanticsActions.ScrollForward));
        Settle(surface);
        Assert.Equal(66 * 0.8, list.Y, 0.5);
        Assert.Contains(ElementOf(owner, list).Children, node => node.Id == last.Id); // found on the way, it still shows

        // At the page's upper edge: the list's last 54, back up.
        _ = page.ScrollToAsync(0, 300, animated: false);
        Settle(surface);
        Assert.True(owner.Perform(element.Id, SkUiSemanticsActions.ScrollBackward));
        Settle(surface);
        Assert.Equal((66 - 54) * 0.8, list.Y, 0.5);

        // In full view: a page of all of it.
        _ = page.ScrollToAsync(0, 100, animated: false);
        Settle(surface);
        Assert.True(owner.Perform(element.Id, SkUiSemanticsActions.ScrollForward));
        Settle(surface);
        Assert.Equal((66 - 54 + 120) * 0.8, list.Y, 0.5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatABarOfThePageCoversOfAListDoesNotShow(bool core)
    {
        // The page scrolls under a bar of 40 at the bottom: 26 of the list show above it.
        var (root, _, list) = ListInAPage(core, new Thickness(0, 0, 0, 40));
        using var surface = new SkUiTestSurface(root, 300, 300);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(root);

        Assert.True(owner.Perform(ElementOf(owner, list).Id, SkUiSemanticsActions.ScrollForward));
        Settle(surface);
        Assert.Equal(26 * 0.8, list.Y, 0.5);
    }

    [Fact]
    public void TheScrollerAroundAnOpenSheetDoesNotCutItsList()
    {
        // The sheet is drawn over the page, so what the page's scroller clips still shows of it.
        var rows = new SkUiVerticalStackLayout();
        for (var index = 0; index < 20; index++)
            rows.Children.Add(new SkUiLabel { Text = $"Row {index}", HeightRequest = 32 });
        var list = new SkUiScrollView { Content = rows };
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.Fraction(1)], Content = list };
        var card = new SkUiGrid { HeightRequest = 300, Children = { sheet } };
        var page = new SkUiScrollView
        {
            HeightRequest = 300, VerticalOptions = LayoutOptions.Start,
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 250 }, card, new SkUiBox { HeightRequest = 600 } } }
        };
        var root = new SkUiGrid { Children = { page } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame(0);
        sheet.IsOpen = true;
        Settle(surface);
        var owner = new SkUiSemanticsOwner(root);
        var scroller = ((ISkUiScrollHost)list).Scroller;
        var shown = ElementOf(owner, scroller).Bounds.Height;
        Assert.True(shown > 100, $"{shown} of the list show"); // 50 of the card do

        Assert.Equal(shown, scroller.ShownPageLength(vertical: true), 0.5);
        Assert.True(owner.Perform(ElementOf(owner, scroller).Id, SkUiSemanticsActions.ScrollForward));
        Settle(surface);
        Assert.Equal(shown * 0.8, scroller.Y, 0.5);
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void ThePagesScrollBarTakesNothingFromAListBesideIt(FlowDirection direction)
    {
        var cards = new SkUiHorizontalStackLayout();
        for (var index = 0; index < 20; index++)
            cards.Children.Add(new SkUiBox { WidthRequest = 100, HeightRequest = 60 });
        var list = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = cards };
        var page = new SkUiScrollView
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
            Content = new SkUiVerticalStackLayout { Children = { list, new SkUiBox { HeightRequest = 600 } } }
        };
        var root = new SkUiContentView { Content = page, FlowDirection = direction };
        using var surface = new SkUiTestSurface(root, 300, 300);
        surface.Frame(0);
        var scroller = ((ISkUiScrollHost)list).Scroller;

        Assert.True(scroller.PageLength(vertical: false) < 300); // the bar has a gutter
        Assert.Equal(scroller.PageLength(vertical: false), scroller.ShownPageLength(vertical: false), 0.5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACarouselStillGlidesForAReaderThatDoesNotWait(bool core)
    {
        // Its next card shows as soon as it moves.
        var carousel = Make(core, loop: false);
        using var surface = new SkUiTestSurface(carousel.Root, 300, 200);
        surface.Frame(0);
        var owner = new SkUiSemanticsOwner(carousel.Root);
        var scroller = ScrollerIn(owner);

        Assert.True(owner.PerformReaderScroll(scroller.Children[0].Id, scroller.Id, forward: true, atOnce: true));
        Assert.True(carousel.Scroller.IsMoving);
        Settle(surface);
        Assert.Equal(1, carousel.Position());
    }

    /// <summary>
    /// The reader's focus reveals a card while the carousel still glides, and the screen is some frames ahead of what the UI has heard: as the
    /// glide stops the strip can go back to its middle. The card is measured after that, or the strip jumps a whole round and hands its views
    /// out anew: the reader's card is another one, off to the side, and the page around scrolls away to show it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACardTheReaderComesToWhileALoopGoesBackToItsMiddleKeepsItsElement(bool core)
    {
        var centered = 0;
        for (var frames = 1; frames <= 9; frames++)
            for (var ahead = 8; ahead <= 40; ahead += 8)
            {
                var carousel = Make(core, loop: true, count: 5);
                (carousel.Root.HeightRequest, carousel.Root.WidthRequest) = (72, 300);
                var page = new SkUiScrollView
                {
                    Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1000 }, carousel.Root, new SkUiBox { HeightRequest = 1000 } } }
                };
                var root = new SkUiContentView { Content = page };
                using var surface = new SkUiTestSurface(root, 360, 600);
                _time = 0;
                surface.Frame(0);
                var pageScroller = ((ISkUiScrollHost)page).Scroller;
                pageScroller.SetOffset(0, 950);
                Settle(surface);
                var owner = new SkUiSemanticsOwner(root);
                var focused = Assert.Single(ElementOf(owner, carousel.Scroller).Children);
                // To the last card and back to the third: the strip goes back to its middle on the way to the second.
                foreach (var forward in new[] { true, true, true, true, false, false })
                {
                    var list = ElementOf(owner, carousel.Scroller);
                    Assert.True(owner.PerformReaderScroll(focused.Id, list.Id, forward));
                    Settle(surface);
                    owner.EndReaderScroll(list.Id);
                    focused = Assert.Single(ElementOf(owner, carousel.Scroller).Children);
                }
                Assert.Equal("Card 2", focused.Label);

                Assert.True(owner.PerformReaderScroll(focused.Id, ElementOf(owner, carousel.Scroller).Id, forward: false));
                for (var frame = 0; frame < frames; frame++, _time += 16)
                    surface.Frame(_time);
                using (var canvas = new SKCanvas(surface.Bitmap))
                    surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_time - 16 + ahead));
                if (owner.Tree.Flatten().FirstOrDefault(static node => node.Label == "Card 1") is not { } next)
                    continue; // does not show yet
                var before = carousel.Scroller.X;
                SkUiSemantics.BringIntoView(next.Source!);
                if (carousel.Scroller.X > before)
                    centered++;

                Settle(surface);
                Assert.Equal("Card 1", owner.Tree.Find(next.Id)?.Label);
                Assert.Equal(1, carousel.Position());
                Assert.Equal(950, pageScroller.Y, 0.5);
            }
        Assert.True(centered > 0);
    }

    /// <summary>
    /// The UI is several frames late as the reader comes to a card: when the glide stops, the frame on screen is past it already, and its
    /// view shows another item. The card asked for is still the one that is shown.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ACardRevealedByALateUiIsTheOneAskedFor(bool core, bool loop)
    {
        var isPast = false;
        foreach (var ahead in new[] { 32, 64, 96, 120 })
        {
            var carousel = Make(core, loop, count: 40);
            (carousel.Root.HeightRequest, carousel.Root.WidthRequest) = (72, 300);
            var page = new SkUiScrollView
            {
                Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1000 }, carousel.Root, new SkUiBox { HeightRequest = 1000 } } }
            };
            var root = new SkUiContentView { Content = page };
            using var surface = new SkUiTestSurface(root, 360, 600);
            _time = 0;
            surface.Frame(0);
            var pageScroller = ((ISkUiScrollHost)page).Scroller;
            pageScroller.SetOffset(0, 950);
            Settle(surface);
            var owner = new SkUiSemanticsOwner(root);
            var scroller = carousel.Scroller;
            _ = scroller.ScrollToAsync(scroller.X + 6 * 300, 0, animated: true);
            while (scroller.Travelled.X is var travelled && owner.Tree.Flatten().All(static node => node.Label != "Card 1"))
            {
                surface.Frame(_time);
                _time += 16;
                Assert.True(_time < 5000, $"{travelled}");
            }
            using (var canvas = new SKCanvas(surface.Bitmap))
                surface.Renderer.Render(canvas, surface.Bitmap.Info, TimeSpan.FromMilliseconds(_time - 16 + ahead));
            var card = owner.Tree.Flatten().First(static node => node.Label == "Card 1");

            var shown = SkUiSemantics.BringIntoView(card.Source!);

            Settle(surface);
            Assert.Equal("Card 1", Assert.Single(ElementOf(owner, scroller).Children).Label);
            Assert.Equal(1, carousel.Position());
            Assert.Equal(950, pageScroller.Y, 0.5);
            Assert.Equal(new Rect(0, 50, 300, 72), new Rect(Math.Round(shown!.Value.X) - Math.Round(ElementOf(owner, scroller).Bounds.X), Math.Round(shown.Value.Y), 300, 72));
            isPast |= owner.Tree.Find(card.Id) is null; // its view went to another item on the way
        }
        Assert.True(isPast);
    }

    [Theory]
    [InlineData(false, 4, false)] // above what shows: the list scrolls to it
    [InlineData(false, 4, true)]
    [InlineData(false, 14, false)] // the first row the list shows at its end: the list stays, and goes back to its edge
    [InlineData(false, 14, true)]
    [InlineData(true, 4, false)]
    [InlineData(true, 4, true)]
    [InlineData(true, 14, false)]
    [InlineData(true, 14, true)]
    public void ARevealInAListPulledPastItsEndLeavesThePageAlone(bool core, int row, bool released)
    {
        // The pull ends, as the list scrolls or springs back: the row is where the list has it then, which the page shows already.
        var (root, rows, inner, outer) = BouncingListInAPage(core, below: 300);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        outer.SetOffset(0, outer.MaxY); // 1000: the list shows from the top of the page
        inner.SetOffset(0, inner.MaxY);
        Settle(surface);

        const long pointer = 190_001;
        root.Touch(new(pointer, SkUiTouchAction.Pressed, new Point(150, 280), TimeSpan.Zero));
        for (var step = 1; step <= 6; step++)
            root.Touch(new(pointer, SkUiTouchAction.Moved, new Point(150, 280 - step * 40), TimeSpan.FromMilliseconds(step * 100)));
        if (released)
            Release();
        Assert.True(inner.OverscrollY > 20, $"pulled by {inner.OverscrollY}");

        var shown = SkUiSemantics.BringIntoView(rows[row]);

        if (!released)
            Release();
        Assert.Equal(0, shown!.Value.Y, 0.5);
        Settle(surface);
        Assert.Equal(row * 50, inner.Y, 0.5);
        Assert.Equal(0, inner.OverscrollY);
        Assert.Equal(1000, outer.Y, 0.5);

        void Release() => root.Touch(new(pointer, SkUiTouchAction.Released, new Point(150, 40), TimeSpan.FromMilliseconds(900)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)] // still on its way to where the refresh holds it
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ARevealInAListThatARefreshHoldsPastItsEdgeCountsWhereItIsHeld(bool core, bool settled)
    {
        var (root, rows, inner, outer) = BouncingListInAPage(core, below: 900);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        outer.SetOffset(0, 1150);
        Settle(surface);
        inner.SetEdgeRest(new SkUiPullEdge(SkUiRefreshEdge.Top), 80);
        if (settled)
            Settle(surface);
        else
            for (var frame = 0; frame < 4; frame++)
                surface.Frame(_time += 16);
        Assert.InRange(-inner.OverscrollY, settled ? 79.5 : 1, settled ? 80.5 : 79);
        var row = rows[2]; // 1100 in the page, 1180 as the refresh holds it: the page shows it there

        var shown = SkUiSemantics.BringIntoView(row);

        Assert.Equal(30, shown!.Value.Y, 0.5);
        Settle(surface);
        Assert.Equal(-80, inner.OverscrollY, 0.5);
        Assert.Equal(1150, outer.Y, 0.5);
        Assert.Equal(30, SkUiScrollController.GetContentBounds(root, row)!.Value.Y, 0.5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARevealInAListThatChangesTheEdgeARefreshHoldsItPastCountsTheNewEdge(bool core)
    {
        // The rows fit the list, so it is at both edges: it springs from past its end to past its start.
        var (root, rows, inner, outer) = BouncingListInAPage(core, below: 900, count: 4);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        outer.SetOffset(0, 1150);
        inner.SetEdgeRest(new SkUiPullEdge(SkUiRefreshEdge.Bottom), 80);
        Settle(surface);
        Assert.Equal(80, inner.OverscrollY, 0.5);
        inner.SetEdgeRest(new SkUiPullEdge(SkUiRefreshEdge.Top), 80);
        for (var frame = 0; frame < 2; frame++)
            surface.Frame(_time += 16);
        Assert.InRange(inner.OverscrollY, 1, 79);
        var row = rows[2];

        var shown = SkUiSemantics.BringIntoView(row);

        Assert.Equal(30, shown!.Value.Y, 0.5);
        Settle(surface);
        Assert.Equal(-80, inner.OverscrollY, 0.5);
        Assert.Equal(1150, outer.Y, 0.5);
        Assert.Equal(30, SkUiScrollController.GetContentBounds(root, row)!.Value.Y, 0.5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARevealWhileAFlingBouncesAtAnEdgeThatARefreshHoldsCountsTheEdge(bool core)
    {
        // The refresh holds the start while the list is further down; the bounce of a fling back there ends at the edge.
        var (root, rows, inner, outer) = BouncingListInAPage(core, below: 900);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        outer.SetOffset(0, 1110);
        inner.SetOffset(0, 200);
        Settle(surface);
        inner.SetEdgeRest(new SkUiPullEdge(SkUiRefreshEdge.Top), 80);
        Assert.True(inner.StartFling(new Point(0, -3000)));
        for (var frame = 0; frame < 120 && inner.OverscrollY > -5; frame++)
            surface.Frame(_time += 16);
        Assert.InRange(inner.OverscrollY, -79, -5);
        var row = rows[2]; // 1100 in the page once the bounce ends: the page scrolls to it

        var shown = SkUiSemantics.BringIntoView(row);

        Assert.Equal(0, shown!.Value.Y, 0.5);
        Settle(surface);
        Assert.Equal(0, inner.OverscrollY, 0.5);
        Assert.Equal(1100, outer.Y, 0.5);
        Assert.Equal(0, SkUiScrollController.GetContentBounds(root, row)!.Value.Y, 0.5);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void ARevealInAPanePulledSidewaysLeavesThePageAlone(bool core, bool tabs)
    {
        // Full width: the page has the box off its own edges by a rounding error of the pull, which shows no less of it.
        var (root, box, page) = SidewaysInAPage(core, tabs);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        var pane = SkUiSemantics.ScrollHostAround(box)!.Scroller;
        pane.Overscroll = SkUiOverscrollMode.Bounce;
        page.SetOffset(0, 1000); // the pane's top
        Settle(surface);
        Assert.Equal(1000, page.Y);
        SkUiSemantics.BringIntoView(box);
        Settle(surface);
        Assert.Equal(1000, page.Y); // shown already

        const long pointer = 190_002;
        for (var pull = 40; pull <= 240; pull += 40)
        {
            // Several distances: the rounding goes either way.
            root.Touch(new(pointer, SkUiTouchAction.Pressed, new Point(20, 150), TimeSpan.FromMilliseconds(_time)));
            for (var x = 20; x <= 20 + pull; x += 20)
                root.Touch(new(pointer, SkUiTouchAction.Moved, new Point(x, 150), TimeSpan.FromMilliseconds(_time += 16)));
            Assert.True(pane.OverscrollX < -5, $"pulled by {pane.OverscrollX}");

            var shown = SkUiSemantics.BringIntoView(box);

            root.Touch(new(pointer, SkUiTouchAction.Released, new Point(20 + pull, 150), TimeSpan.FromMilliseconds(_time += 300)));
            Assert.Equal(0, shown!.Value.X, 0.5);
            Assert.Equal(100, shown.Value.Y, 0.5);
            Settle(surface);
            Assert.Equal(0, pane.OverscrollX);
            Assert.Equal(1000, page.Y);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARevealOfARowTallerThanThePageShowsItsStart(bool core)
    {
        // The list scrolls back to the row's start, which is then the page's: a rounding error of the way does not make it show the end.
        var (root, rows, inner, outer) = BouncingListInAPage(core, below: 900, count: 3, rowHeight: 700, listHeight: 800);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        for (var offset = 10.1; offset < 200; offset += 20.3)
        {
            outer.SetOffset(0, 1000);
            inner.SetOffset(0, offset);
            Settle(surface);

            SkUiSemantics.BringIntoView(rows[0]);
            Settle(surface);

            Assert.Equal(0, inner.Y, 0.5);
            Assert.Equal(1000, outer.Y, 0.5);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)] // the start of the wide box has scrolled out of the list
    [InlineData(true, true)]
    public void ARevealOfAnItemWiderThanItsListLeavesThePageAlone(bool core, bool scrolled)
    {
        // The page cannot scroll sideways, so what sticks out there does not make it scroll up or down.
        var (root, box, page) = SidewaysInAPage(core, tabs: false, width: 310);
        using var surface = new SkUiTestSurface(root, 300, 600);
        surface.Frame(0);
        page.SetOffset(0, 900); // the box shows from 200 to 324
        SkUiSemantics.ScrollHostAround(box)!.Scroller.SetOffset(scrolled ? 40 : 0, 0);
        Settle(surface);

        var shown = SkUiSemantics.BringIntoView(box);

        Assert.Equal(200, shown!.Value.Y, 0.5);
        Settle(surface);
        Assert.Equal(900, page.Y);

        // Out of sight, the page still scrolls to it: its end at the page's.
        page.SetOffset(0, 200);
        Settle(surface);
        SkUiSemantics.BringIntoView(box);
        Settle(surface);
        Assert.Equal(1000 + 100 + 124 - 600, page.Y, 0.5);
    }

    /// <summary>A full-width box 100 down the first tab of a tab view, or a list that scrolls sideways, 1000 down a page that does not bounce.</summary>
    private static (SkUiView Root, ISkUiRenderable Box, SkUiScrollController Page) SidewaysInAPage(bool core, bool tabs, double width = 300)
    {
        if (core)
        {
            var coreBox = new SkUiCoreBox().SetHeight(124).SetVerticalAlignment(LayoutAlignment.Start).SetMargin(new Thickness(0, 100, 0, 0));
            SkUiCoreNode coreSideways;
            if (tabs)
            {
                coreSideways = new SkUiCoreTabView().SetTabStripPlacement(SkUiTabStripPlacement.Bottom).AddTab(new SkUiCoreTabItem("A", coreBox)).AddTab(new SkUiCoreTabItem("B", new SkUiCoreBox()));
            }
            else
            {
                var coreRow = new SkUiCoreHorizontalStackLayout();
                coreRow.Add(coreBox.SetWidth(width));
                coreRow.Add(new SkUiCoreBox().SetWidth(300));
                coreSideways = new SkUiCoreScrollView().SetOrientation(ScrollOrientation.Horizontal).SetContent(coreRow);
            }
            coreSideways.SetHeight(400);
            var coreAround = new SkUiCoreVerticalStackLayout();
            coreAround.Add(new SkUiCoreBox().SetHeight(1000));
            coreAround.Add(coreSideways);
            coreAround.Add(new SkUiCoreBox().SetHeight(900));
            var corePage = new SkUiCoreScrollView().SetOverscroll(SkUiOverscrollMode.None).SetContent(coreAround);
            return (new SkUiCoreHost().SetContent(corePage), coreBox, ((ISkUiScrollHost)corePage).Scroller);
        }
        var box = new SkUiBox { HeightRequest = 124, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 100, 0, 0) };
        SkUiView sideways;
        if (tabs)
        {
            var view = new SkUiTabView { TabStripPlacement = SkUiTabStripPlacement.Bottom };
            view.AddTab(new SkUiTabItem("A", box));
            view.AddTab(new SkUiTabItem("B", new SkUiBox()));
            sideways = view;
        }
        else
        {
            box.WidthRequest = width;
            sideways = new SkUiScrollView
            {
                Orientation = ScrollOrientation.Horizontal,
                Content = new SkUiHorizontalStackLayout { Children = { box, new SkUiBox { WidthRequest = 300 } } }
            };
        }
        sideways.HeightRequest = 400;
        var page = new SkUiScrollView
        {
            Overscroll = SkUiOverscrollMode.None,
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1000 }, sideways, new SkUiBox { HeightRequest = 900 } } }
        };
        return (new SkUiContentView { Content = page }, box, ((ISkUiScrollHost)page).Scroller);
    }

    /// <summary>A list of rows (50 high, 300 of them shown, with a bounce) 1000 down a page that does not bounce, <paramref name="below"/> above its end.</summary>
    private static (SkUiView Root, IReadOnlyList<ISkUiRenderable> Rows, SkUiScrollController List, SkUiScrollController Page) BouncingListInAPage(
        bool core, double below, int count = 20, double rowHeight = 50, double listHeight = 300)
    {
        if (core)
        {
            var coreRows = Enumerable.Range(0, count).Select(_ => new SkUiCoreBox().SetHeight(rowHeight)).ToList();
            var stack = new SkUiCoreVerticalStackLayout();
            coreRows.ForEach(row => stack.Add(row));
            var coreList = new SkUiCoreScrollView().SetOverscroll(SkUiOverscrollMode.Bounce).SetContent(stack);
            coreList.SetHeight(listHeight);
            var coreAround = new SkUiCoreVerticalStackLayout();
            coreAround.Add(new SkUiCoreBox().SetHeight(1000));
            coreAround.Add(coreList);
            coreAround.Add(new SkUiCoreBox().SetHeight(below));
            var corePage = new SkUiCoreScrollView().SetOverscroll(SkUiOverscrollMode.None).SetContent(coreAround);
            return (new SkUiCoreHost().SetContent(corePage), coreRows, ((ISkUiScrollHost)coreList).Scroller, ((ISkUiScrollHost)corePage).Scroller);
        }
        var rows = new SkUiVerticalStackLayout();
        for (var index = 0; index < count; index++)
            rows.Children.Add(new SkUiBox { HeightRequest = rowHeight });
        var list = new SkUiScrollView { HeightRequest = listHeight, Overscroll = SkUiOverscrollMode.Bounce, Content = rows };
        var page = new SkUiScrollView
        {
            Overscroll = SkUiOverscrollMode.None,
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1000 }, list, new SkUiBox { HeightRequest = below } } }
        };
        return (new SkUiContentView { Content = page }, rows.Children.Cast<ISkUiRenderable>().ToList(), ((ISkUiScrollHost)list).Scroller,
            ((ISkUiScrollHost)page).Scroller);
    }
}
