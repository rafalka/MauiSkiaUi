using System.Collections.ObjectModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Scroll bars of virtual lists that have no plain end (1.21 L2, D5): a <see cref="SkUiVirtualScrollMode.Loop"/>'s bar maps
/// one round of the items and wraps with the rounds, its thumb dragged within one round; an
/// <see cref="SkUiVirtualScrollMode.InfiniteFeed"/>'s thumb keeps its length while more items load.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class LoopAndFeedScrollBarTests
{
    private const double Width = 300;
    private const double Height = 500;
    private const double RowLength = 50;
    private const double Tolerance = 0.5;

    private sealed record Row(int Index);

    private static ObservableCollection<Row> Rows(int count, int from = 0) => new(Enumerable.Range(from, count).Select(index => new Row(index)));

    private static SkUiVirtualScrollView List(ObservableCollection<Row> rows, SkUiVirtualScrollMode mode)
    {
        var list = new SkUiVirtualScrollView
        {
            ItemsSource = rows,
            ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = RowLength }),
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
            Overscroll = SkUiOverscrollMode.None,
            PrefetchBudget = TimeSpan.FromSeconds(10),
            VirtualScrollMode = mode
        };
        Relayout(list);
        Relayout(list); // a loop places its first item with the first arrange; the scroller takes the extent with the next
        return list;
    }

    private static void Relayout(View view) => SkUiTestHelpers.Arrange(view, Width, Height);

    private static void ScrollTo(SkUiVirtualScrollView list, double offset)
    {
        list.ScrollTo(0, offset);
        Relayout(list);
    }

    private static double ThumbPlace(SkUiCoreScrollBar bar)
    {
        var props = SkUiRenderProps.Default;
        ((ISkUiRenderable)bar.ThumbNode).GetRenderProps(ref props);
        return props.EffectiveTranslationY;
    }

    /// <summary>The thumb's length and how far it travels along the track.</summary>
    private static (double Length, double Range) Thumb(SkUiCoreScrollBar bar) =>
        (bar.ThumbNode.Frame.Height, bar.Frame.Height - bar.ThumbNode.Frame.Height);

    /// <summary>The item whose view starts nearest the viewport's top.</summary>
    private static int TopItem(SkUiVirtualScrollView list) =>
        list.Items.RealizedViews.Cast<View>()
            .MinBy(view => Math.Abs(view.Frame.Y + list.Items.Frame.Y - list.ScrollY)) is { BindingContext: Row row } ? row.Index : -1;

    [Fact]
    public void ALoopsBarMapsOneRoundAndWrapsWithIt()
    {
        var list = List(Rows(20), SkUiVirtualScrollMode.Loop); // a round of 1,000 DIPs, 500 showing
        var bar = list.VerticalScrollBar;
        var (length, range) = Thumb(bar);
        Assert.Equal(bar.Frame.Height / 2, length, Tolerance); // half the round shows: not the strip of copies
        var start = list.ScrollY;
        Assert.Equal(0, TopItem(list));
        Assert.Equal(0, ThumbPlace(bar), Tolerance);

        ScrollTo(list, start + 250);
        Assert.Equal(5, TopItem(list));
        Assert.Equal(range * 0.25, ThumbPlace(bar), Tolerance);
        ScrollTo(list, start + 950);
        Assert.Equal(19, TopItem(list));
        Assert.Equal(range * 0.95, ThumbPlace(bar), Tolerance);
        // Past the last item the first follows, and the thumb is back at the start.
        ScrollTo(list, start + 1050);
        Assert.Equal(1, TopItem(list));
        Assert.Equal(range * 0.05, ThumbPlace(bar), Tolerance);
        ScrollTo(list, start - 100);
        Assert.Equal(18, TopItem(list));
        Assert.Equal(range * 0.9, ThumbPlace(bar), Tolerance);
    }

    [Fact]
    public void DraggingALoopsThumbScrollsWithinTheRound()
    {
        var list = List(Rows(20), SkUiVirtualScrollMode.Loop);
        var bar = list.VerticalScrollBar;
        var x = bar.Frame.X + bar.Frame.Width / 2;
        list.Touch(new(0, SkUiTouchAction.HoverMoved, new Point(x, 10)));
        Assert.True(bar.IsExpanded);
        var (length, range) = Thumb(bar);
        var start = list.ScrollY;

        // Half the travel is half the round: item 10 at the top.
        var grab = bar.Frame.Y + length / 2;
        list.Touch(new(1, SkUiTouchAction.Pressed, new Point(x, grab), TimeSpan.FromMilliseconds(100)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(x, grab + range / 4), TimeSpan.FromMilliseconds(150)));
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(x, grab + range / 2), TimeSpan.FromMilliseconds(200)));
        Assert.True(bar.IsDragging);
        Assert.Equal(start + 500, list.ScrollY, Tolerance);
        Relayout(list);
        Assert.Equal(10, TopItem(list));
        // Past the end of the track, again and again: the round's end, the thumb at the track's end, not into the next round.
        for (var move = 0; move < 4; move++)
        {
            list.Touch(new(1, SkUiTouchAction.Moved, new Point(x, grab + range * 2 + move), TimeSpan.FromMilliseconds(250 + move * 10)));
            Relayout(list);
            Assert.Equal(range, ThumbPlace(bar), Tolerance);
            // A DIP short of the round's end: the last item's end shows, the next round's first item does not start yet.
            Assert.Equal(999, ((list.ScrollY - start) % 1000 + 1000) % 1000, Tolerance);
        }
        list.Touch(new(1, SkUiTouchAction.Moved, new Point(x, grab - range), TimeSpan.FromMilliseconds(300)));
        Relayout(list);
        Assert.Equal(0, TopItem(list));
        Assert.Equal(0, ThumbPlace(bar), Tolerance);
        list.Touch(new(1, SkUiTouchAction.Released, new Point(x, grab - range), TimeSpan.FromMilliseconds(350)));
    }

    [Fact]
    public void AFeedsThumbKeepsItsLengthWhileMoreLoads()
    {
        var rows = Rows(20);
        var list = List(rows, SkUiVirtualScrollMode.InfiniteFeed);
        var bar = list.VerticalScrollBar;
        var (length, range) = Thumb(bar);
        Assert.Equal(bar.Frame.Height / 2, length, Tolerance); // 500 of 1,000 show
        ScrollTo(list, 500);
        Assert.Equal(range, ThumbPlace(bar), Tolerance);

        foreach (var row in Rows(20, 20))
            rows.Add(row);
        Relayout(list);
        Relayout(list);
        // Twice the items: the thumb moves back to a third of its travel (500 of 1,500) and stays as long.
        Assert.Equal(length, Thumb(bar).Length, Tolerance);
        Assert.Equal(range / 3, ThumbPlace(bar), Tolerance);

        // A plain list's thumb shrinks to what shows.
        var plain = List(Rows(40), SkUiVirtualScrollMode.Normal);
        Assert.Equal(plain.VerticalScrollBar.Frame.Height / 4, Thumb(plain.VerticalScrollBar).Length, Tolerance);

        // Items removed: the thumb gets longer again.
        while (rows.Count > 15)
            rows.RemoveAt(rows.Count - 1);
        list.ScrollTo(0, 0);
        Relayout(list);
        Relayout(list);
        Assert.Equal(bar.Frame.Height * 500 / 750, Thumb(bar).Length, Tolerance);
    }

    [Fact]
    public void AFeedThatFitItsViewportGetsAThumbThatTravelsOnceItScrollsAgain()
    {
        // A feed whose content scrolls, then items removed until it fills its viewport exactly (the band stays the viewport, and the bar
        // keeps its track): nothing scrolls, the thumb is as long as the track. That length is not held when more loads.
        var rows = Rows(20);
        var list = List(rows, SkUiVirtualScrollMode.InfiniteFeed);
        var bar = list.VerticalScrollBar;
        while (rows.Count > 10)
            rows.RemoveAt(rows.Count - 1);
        Relayout(list);
        Relayout(list);
        Assert.Equal(bar.Frame.Height, Thumb(bar).Length, Tolerance);

        foreach (var row in Rows(10, 10))
            rows.Add(row);
        Relayout(list);
        Relayout(list);
        // 500 of 1,000 show: half the track, with room to travel.
        var (length, range) = Thumb(bar);
        Assert.Equal(bar.Frame.Height / 2, length, Tolerance);
        Assert.True(range > 0);
    }

    [Fact]
    public void AFeedUnderAHeaderHoldsTheThumbToo()
    {
        var rows = Rows(20);
        var feed = new SkUiVirtualVerticalStackLayout
        {
            ItemsSource = rows, ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = RowLength }),
            PrefetchBudget = TimeSpan.FromSeconds(10), VirtualScrollMode = SkUiVirtualScrollMode.InfiniteFeed
        };
        var scroll = new SkUiScrollView
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Always, Overscroll = SkUiOverscrollMode.None,
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 100 }, feed } }
        };
        Relayout(scroll);
        Relayout(scroll);
        var bar = scroll.VerticalScrollBar;
        var length = Thumb(bar).Length;
        Assert.Equal(bar.Frame.Height * 500 / 1100, length, Tolerance);
        foreach (var row in Rows(20, 20))
            rows.Add(row);
        Relayout(scroll);
        Relayout(scroll);
        Assert.Equal(length, Thumb(bar).Length, Tolerance);
    }

    [Fact]
    public void TheCoreLoopsBarMapsTheRoundToo()
    {
        var stack = new SkUiCoreVirtualStackLayout().SetItemsSource(Rows(20)).SetPrefetchBudget(TimeSpan.FromSeconds(10))
            .SetItemFactory(_ => new SkUiCoreBox(), static (node, _) => node.SetHeight(RowLength))
            .SetVirtualScrollMode(SkUiVirtualScrollMode.Loop);
        var scroller = new SkUiCoreScrollView().SetVerticalScrollBarVisibility(ScrollBarVisibility.Always).SetOverscroll(SkUiOverscrollMode.None);
        scroller.SetContent(stack);
        var host = new SkUiCoreHost().SetContent(scroller);
        Relayout(host);
        Relayout(host);
        var bar = scroller.VerticalScrollBar;
        var (length, range) = Thumb(bar);
        Assert.Equal(bar.Frame.Height / 2, length, Tolerance);
        var start = scroller.ScrollY;
        scroller.ScrollTo(0, start + 1250);
        Relayout(host);
        Assert.Equal(range * 0.25, ThumbPlace(bar), Tolerance);
    }
}
