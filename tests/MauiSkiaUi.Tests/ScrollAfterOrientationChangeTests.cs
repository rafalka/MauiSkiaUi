using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Scrolling to an item right after the orientation changed, before the layout along the new axis: the sizes along it are
/// not known yet, so the scroll waits for that layout and lands on the item.
/// </summary>
public class ScrollAfterOrientationChangeTests
{
    private const double Width = 300;
    private const double Height = 400;
    private const int Count = 40;

    /// <summary>Lengths along the stack from 30 to 86 DIPs, far from the size estimated before anything is measured.</summary>
    private static double Uneven(int index) => 30 + index * 7 % 60;

    private static double Even(int index) => 50;

    /// <summary>A square of the item's length, so it has that length along both axes.</summary>
    private static DataTemplate Squares(Func<int, double> length) => new(() =>
    {
        var box = new SkUiBox();
        box.BindingContextChanged += (_, _) =>
        {
            if (box.BindingContext is int index)
                box.WidthRequest = box.HeightRequest = length(index);
        };
        return box;
    });

    private static List<int> Items => Enumerable.Range(0, Count).ToList();

    /// <summary>A list of one of the controls on the engine, with what the tests do to it.</summary>
    private sealed record Subject(SkUiView Root, Action<bool> SetHorizontal, Func<int, bool, Task> ScrollToStartOf, Action<double, double> ScrollTo,
        Action<double, double> AnimateScrollTo, Func<Point> Offset, Func<int, Rect?> FrameOf);

    private static Subject Create(string control, bool horizontal, Func<int, double> length)
    {
        switch (control)
        {
            case "CollectionView":
            {
                var list = new SkUiCollectionView { ItemsSource = Items, ItemTemplate = Squares(length) };
                void SetHorizontal(bool value) => list.Orientation = value ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
                SetHorizontal(horizontal);
                return new Subject(list, SetHorizontal, (index, animated) => list.ScrollToIndex(index, ScrollToPosition.Start, animated),
                    (x, y) => list.ScrollView.ScrollTo(x, y), (x, y) => list.ScrollView.AnimateScrollTo(x, y, TimeSpan.FromMilliseconds(100)),
                    () => new Point(list.ScrollX, list.ScrollY), index => (list.RowsLayout.GetRealizedView(index) as View)?.Frame);
            }
            case "VirtualStack":
            {
                // A stack of its own in a plain scroll view.
                var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(length) };
                var scroller = new SkUiScrollView { Content = stack };
                void SetHorizontal(bool value)
                {
                    scroller.Orientation = value ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
                    stack.IsHorizontal = value;
                }
                SetHorizontal(horizontal);
                return new Subject(scroller, SetHorizontal, (index, animated) => stack.ScrollToIndex(index, ScrollToPosition.Start, animated),
                    (x, y) => scroller.ScrollTo(x, y), (x, y) => scroller.AnimateScrollTo(x, y, TimeSpan.FromMilliseconds(100)),
                    () => new Point(scroller.ScrollX, scroller.ScrollY), index => (stack.GetRealizedView(index) as View)?.Frame);
            }
            default:
            {
                var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(Items)
                    .SetItemFactory(_ => new SkUiCoreBox(), (node, item) => node.SetWidth(length((int)item!)).SetHeight(length((int)item!)));
                var scroller = new SkUiCoreScrollView();
                scroller.SetContent(stack);
                void SetHorizontal(bool value)
                {
                    scroller.SetOrientation(value ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical);
                    stack.SetOrientation(value ? StackOrientation.Horizontal : StackOrientation.Vertical);
                }
                SetHorizontal(horizontal);
                return new Subject(new SkUiCoreHost().SetContent(scroller), SetHorizontal,
                    (index, animated) => stack.ScrollToIndex(index, ScrollToPosition.Start, animated),
                    (x, y) => scroller.ScrollTo(x, y), (x, y) => scroller.AnimateScrollTo(x, y, TimeSpan.FromMilliseconds(100)),
                    () => new Point(scroller.ScrollX, scroller.ScrollY), index => stack.GetRealizedNode(index)?.Frame);
            }
        }
    }

    /// <summary>Lays out and draws until animations are over.</summary>
    private static void Settle(SkUiTestSurface surface)
    {
        for (var frame = 1; frame <= 40; frame++)
        {
            SkUiTestHelpers.Arrange(surface.Root, Width, Height);
            surface.Frame(frame * 16);
        }
    }

    public static TheoryData<string, bool, int, bool> Cases()
    {
        var cases = new TheoryData<string, bool, int, bool>();
        foreach (var control in (string[])["CollectionView", "VirtualStack", "CoreVirtualStack"])
            foreach (var horizontal in (bool[])[false, true])
                foreach (var changes in (int[])[1, 2])
                    foreach (var animated in (bool[])[false, true])
                        cases.Add(control, horizontal, changes, animated);
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheItemLandsWhereAsked(string control, bool horizontal, int changes, bool animated)
    {
        foreach (var length in (Func<int, double>[])[Even, Uneven])
        {
            // An item in the middle, and the last one, which stops at the end of the list.
            foreach (var index in (int[])[20, Count - 1])
            {
                var subject = Create(control, horizontal, length);
                using var surface = new SkUiTestSurface(subject.Root, (int)Width, (int)Height);
                surface.Frame();

                var along = horizontal;
                for (var change = 0; change < changes; change++)
                    subject.SetHorizontal(along = !along);
                var task = subject.ScrollToStartOf(index, animated);
                Settle(surface);

                Assert.True(task.IsCompletedSuccessfully);
                var frame = Assert.NotNull(subject.FrameOf(index));
                var shownAt = along ? frame.X - subject.Offset().X : frame.Y - subject.Offset().Y;
                var expected = index == Count - 1 ? (along ? Width : Height) - length(index) : 0;
                Assert.Equal(expected, shownAt, 1);
            }
        }
    }

    [Fact]
    public void MauisScrollToLandsOnTheItemAfterTwoChanges()
    {
        var list = new SkUiCollectionView { ItemsSource = Items, ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 50 }) };
        using var surface = new SkUiTestSurface(list, (int)Width, (int)Height);
        surface.Frame();

        list.Orientation = ItemsLayoutOrientation.Horizontal;
        list.Orientation = ItemsLayoutOrientation.Vertical;
        list.ScrollTo(20, position: ScrollToPosition.Start, animate: false);
        Settle(surface);

        Assert.Equal(20 * 50, list.ScrollY, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheItemLandsWhereAskedRightToLeft(bool animated)
    {
        var list = new SkUiCollectionView { ItemsSource = Items, ItemTemplate = Squares(Uneven), FlowDirection = FlowDirection.RightToLeft };
        using var surface = new SkUiTestSurface(list, (int)Width, (int)Height);
        surface.Frame();

        list.Orientation = ItemsLayoutOrientation.Horizontal;
        _ = list.ScrollToIndex(20, ScrollToPosition.Start, animated);
        Settle(surface);

        // The item's start is its right edge, at the viewport's.
        Assert.Equal(Width, ((View)list.RowsLayout.GetRealizedView(20)!).Frame.Right - list.ScrollX, 1);
    }

    [Fact]
    public void AStackInAnUpdateBatchWaitsForTheLayoutAfterIt()
    {
        // A scroller of both axes does not change with the stack, and hears of its layout only when the batch ends.
        var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(Uneven) };
        var scroller = new SkUiScrollView { Orientation = ScrollOrientation.Both, Content = stack };
        using var surface = new SkUiTestSurface(scroller, (int)Width, (int)Height);
        surface.Frame();

        stack.StartUpdating();
        stack.IsHorizontal = true;
        stack.IsHorizontal = false;
        _ = stack.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        stack.EndUpdating();
        Settle(surface);

        Assert.Equal(0, ((View)stack.GetRealizedView(20)!).Frame.Y - scroller.ScrollY, 1);
    }

    [Theory]
    [InlineData("CollectionView")]
    [InlineData("VirtualStack")]
    [InlineData("CoreVirtualStack")]
    public void ANewerScrollToAnOffsetCancelsTheOneThatWaits(string control)
    {
        foreach (var animated in (bool[])[false, true])
        {
            var subject = Create(control, horizontal: false, Even);
            using var surface = new SkUiTestSurface(subject.Root, (int)Width, (int)Height);
            surface.Frame();

            subject.SetHorizontal(true);
            subject.SetHorizontal(false);
            var waiting = subject.ScrollToStartOf(20, false);
            Assert.False(waiting.IsCompleted);
            if (animated)
                subject.AnimateScrollTo(0, 0);
            else
                subject.ScrollTo(0, 0);
            Assert.True(waiting.IsCanceled);
            Settle(surface);

            Assert.Equal(0, subject.Offset().Y, 1);
        }
    }

    [Theory]
    [InlineData("CollectionView", false)]
    [InlineData("CollectionView", true)]
    [InlineData("VirtualStack", false)]
    [InlineData("CoreVirtualStack", false)]
    public void AHiddenListDoesNotWaitAndShowsTheItemOnceShown(string control, bool animated)
    {
        foreach (var hideParent in (bool[])[false, true])
        {
            var subject = Create(control, horizontal: false, Uneven);
            var holder = new SkUiGrid { subject.Root };
            var hidden = hideParent ? holder : subject.Root;
            using var surface = new SkUiTestSurface(new SkUiGrid { holder }, (int)Width, (int)Height);
            surface.Frame();
            hidden.IsVisible = false;
            Settle(surface);

            // The app may show the list only after the scroll: nothing lays it out before, so the task must not wait for it.
            subject.SetHorizontal(true);
            Assert.True(subject.ScrollToStartOf(20, animated).IsCompletedSuccessfully);
            Settle(surface);
            hidden.IsVisible = true;
            Settle(surface);

            Assert.Equal(0, Assert.NotNull(subject.FrameOf(20)).X - subject.Offset().X, 1);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheUserScrollingCancelsTheScrollThatWaits(bool drag)
    {
        var subject = Create("VirtualStack", horizontal: false, Even);
        using var surface = new SkUiTestSurface(subject.Root, (int)Width, (int)Height);
        surface.Frame();

        subject.SetHorizontal(true);
        subject.SetHorizontal(false);
        var waiting = subject.ScrollToStartOf(20, false);
        Assert.False(waiting.IsCompleted);
        var controller = ((ISkUiScrollHost)subject.Root).Scroller;
        if (drag)
            controller.Dragging = true; // what the scroll gesture sets as it claims the pointer
        else
            controller.Wheel(0, -30);
        Assert.True(waiting.IsCanceled);
    }

    /// <summary>When a stack hidden in a shown scroller changes its orientation and is asked to scroll.</summary>
    public enum HiddenStack
    {
        /// <summary>The scroller's own layout is due: it comes while the stack is still hidden.</summary>
        LayoutDue,
        /// <summary>The change was laid out (around the hidden stack) before the scroll: no layout is due.</summary>
        NoLayoutDue,
        /// <summary>The stack was hidden from the start, so it was never laid out.</summary>
        NeverShown
    }

    [Theory]
    [InlineData(HiddenStack.LayoutDue, false)]
    [InlineData(HiddenStack.LayoutDue, true)]
    [InlineData(HiddenStack.NoLayoutDue, false)]
    [InlineData(HiddenStack.NoLayoutDue, true)]
    [InlineData(HiddenStack.NeverShown, false)]
    [InlineData(HiddenStack.NeverShown, true)]
    public void AStackHiddenInAShownScrollerShowsTheItemOnceShown(HiddenStack state, bool animated)
    {
        var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(Uneven) };
        var holder = new SkUiContentView { Content = stack, IsVisible = state != HiddenStack.NeverShown };
        var sibling = new SkUiBox { HeightRequest = 2000 };
        var scroller = new SkUiScrollView { Orientation = ScrollOrientation.Both, Content = new SkUiVerticalStackLayout { sibling, holder } };
        using var surface = new SkUiTestSurface(scroller, (int)Width, (int)Height);
        surface.Frame();
        scroller.ScrollTo(0, 100);
        holder.IsVisible = false;
        Settle(surface);
        if (state != HiddenStack.NeverShown)
        {
            stack.IsHorizontal = true;
            stack.IsHorizontal = false;
        }
        if (state == HiddenStack.NoLayoutDue)
            Settle(surface);

        Assert.True(stack.ScrollToIndex(20, ScrollToPosition.Start, animated).IsCompletedSuccessfully);
        // The scroller lays out (also for a change of a sibling) while the stack is hidden: nothing to show, so nothing moves.
        Assert.Equal(100, scroller.ScrollY, 3);
        sibling.HeightRequest = 1500;
        Settle(surface);
        Assert.Equal(100, scroller.ScrollY, 3);

        holder.IsVisible = true;
        Settle(surface);
        var top = holder.Frame.Y + stack.Frame.Y + ((View)stack.GetRealizedView(20)!).Frame.Y;
        Assert.Equal(0, top - scroller.ScrollY, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HidingTheStackAfterTheScrollDoesNotKeepTheCallerWaiting(bool animated)
    {
        var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(Uneven) };
        var holder = new SkUiContentView { Content = stack };
        var scroller = new SkUiScrollView { Orientation = ScrollOrientation.Both, Content = new SkUiVerticalStackLayout { holder, new SkUiBox { HeightRequest = 2000 } } };
        using var surface = new SkUiTestSurface(scroller, (int)Width, (int)Height);
        surface.Frame();

        stack.IsHorizontal = true;
        stack.IsHorizontal = false;
        var task = stack.ScrollToIndex(20, ScrollToPosition.Start, animated);
        Assert.False(task.IsCompleted);
        holder.IsVisible = false;
        Settle(surface);
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(0, scroller.ScrollY, 3);

        holder.IsVisible = true;
        Settle(surface);
        Assert.Equal(0, ((View)stack.GetRealizedView(20)!).Frame.Y - scroller.ScrollY, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStackMovedToAnotherScrollerTakesNoScrollWithIt(bool hidden)
    {
        var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(Uneven), IsVisible = !hidden };
        var sibling = new SkUiBox { HeightRequest = 3000 };
        var content = new SkUiVerticalStackLayout { sibling, stack };
        var from = new SkUiScrollView { Content = content };
        var to = new SkUiScrollView();
        var root = new SkUiGrid { RowDefinitions = { new RowDefinition(), new RowDefinition() } };
        root.Add(from);
        root.Add(to, 0, 1);
        using var surface = new SkUiTestSurface(root, (int)Width, (int)Height);
        surface.Frame();
        from.ScrollTo(0, 100);

        stack.IsHorizontal = true;
        stack.IsHorizontal = false;
        var task = stack.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        content.Remove(stack);
        to.Content = stack;
        stack.IsVisible = true;
        Assert.True(task.IsCompleted);
        Settle(surface);
        Assert.Equal((100, 0), (from.ScrollY, to.ScrollY));

        // Nor does a later layout of the old scroller, and the new one scrolls as if nothing had been asked.
        sibling.HeightRequest = 2500;
        Settle(surface);
        Assert.Equal(100, from.ScrollY, 3);
        to.ScrollTo(0, 400);
        var first = stack.FirstVisibleIndex;
        var shownAt = ((View)stack.GetRealizedView(first)!).Frame.Y - to.ScrollY;
        Settle(surface);
        Assert.Equal(shownAt, ((View)stack.GetRealizedView(first)!).Frame.Y - to.ScrollY, 1);
    }

    [Fact]
    public void ACoreStackTakenOutOfItsScrollerCancelsTheScrollThatWaits()
    {
        var stack = CoreStack();
        var content = new SkUiCoreContentView().SetContent(stack);
        var scroller = new SkUiCoreScrollView();
        scroller.SetContent(content);
        using var surface = new SkUiTestSurface(new SkUiCoreHost().SetContent(scroller), (int)Width, (int)Height);
        AssertTakingOutCancels(surface, stack, () => content.SetContent(null));
    }

    [Fact]
    public void ACoreStackTakenOutOfItsHostCancelsTheScrollThatWaits()
    {
        // The scroller is a SkUi one around the host.
        var stack = CoreStack();
        var host = new SkUiCoreHost().SetContent(stack);
        using var surface = new SkUiTestSurface(new SkUiScrollView { Content = host }, (int)Width, (int)Height);
        AssertTakingOutCancels(surface, stack, () => host.SetContent(null));
    }

    private static SkUiCoreVirtualStackLayout CoreStack() => new SkUiCoreVirtualStackLayout().SetItemsSource(Items)
        .SetItemFactory(_ => new SkUiCoreBox(), (node, item) => node.SetHeight(Uneven((int)item!)));

    private static void AssertTakingOutCancels(SkUiTestSurface surface, SkUiCoreVirtualStackLayout stack, Action takeOut)
    {
        surface.Frame();
        stack.SetOrientation(StackOrientation.Horizontal).SetOrientation(StackOrientation.Vertical);
        var task = stack.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        Assert.False(task.IsCompleted);
        takeOut();
        Assert.True(task.IsCanceled);
    }

    [Fact]
    public void ANewerScrollCancelsTheOneThatWaitsInTheScrollerOfTheOtherAxis()
    {
        var stack = new SkUiVirtualVerticalStackLayout { ItemsSource = Items, ItemTemplate = Squares(Uneven) };
        var inner = new SkUiScrollView { Content = stack };
        var outer = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = inner };
        using var surface = new SkUiTestSurface(outer, (int)Width, (int)Height);
        surface.Frame();

        stack.IsHorizontal = true;
        var across = stack.ScrollToIndex(20, ScrollToPosition.Start, animated: false);
        Assert.False(across.IsCompleted);
        stack.IsHorizontal = false;
        var along = stack.ScrollToIndex(10, ScrollToPosition.Start, animated: false);
        Assert.True(across.IsCanceled);
        Settle(surface);

        Assert.True(along.IsCompletedSuccessfully);
        Assert.Equal(0, ((View)stack.GetRealizedView(10)!).Frame.Y - inner.ScrollY, 1);
    }
}
