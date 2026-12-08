using Microsoft.Maui.Layouts;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiFlexLayout"/>: frames match MAUI's own <see cref="FlexLayout"/> (run headless with fixed-size
/// children), plus hand-computed cases for the behavior that matters most.
/// </summary>
public class FlexLayoutTests
{
    private static readonly Size[] NaturalSizes = [new(40, 20), new(70, 30), new(25, 45), new(90, 15), new(55, 25)];

    /// <summary>A handler-less MAUI child with the same measure rules as <see cref="SkUiView"/>.</summary>
    private sealed class FixedMauiView(Size natural) : View
    {
        protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
        {
            IView view = this;
            var width = Math.Max(0, widthConstraint - Margin.HorizontalThickness);
            var height = Math.Max(0, heightConstraint - Margin.VerticalThickness);
            return new Size(
                LayoutManager.ResolveConstraints(width, view.Width, natural.Width, view.MinimumWidth, view.MaximumWidth) + Margin.HorizontalThickness,
                LayoutManager.ResolveConstraints(height, view.Height, natural.Height, view.MinimumHeight, view.MaximumHeight) + Margin.VerticalThickness);
        }
    }

    private static void ApplyChildVariant(View child, int index, int variant)
    {
        if (variant == 0)
            return;
        switch (index)
        {
            case 0:
                // No margin: MAUI counts a child's margins twice or takes them off twice (issue #184); margins are
                // covered by the hand-computed Margin* tests instead.
                FlexLayout.SetGrow(child, 1);
                break;
            case 1:
                FlexLayout.SetShrink(child, 0);
                FlexLayout.SetOrder(child, 2);
                break;
            case 2:
                FlexLayout.SetAlignSelf(child, FlexAlignSelf.End);
                FlexLayout.SetGrow(child, 2);
                break;
            case 3:
                FlexLayout.SetBasis(child, new FlexBasis(0.25f, isRelative: true));
                child.WidthRequest = 30;
                break;
            case 4:
                FlexLayout.SetBasis(child, new FlexBasis(60));
                FlexLayout.SetOrder(child, -1);
                child.HeightRequest = 12;
                break;
        }
    }

    private static (SkUiFlexLayout Skia, FlexLayout Maui) CreatePair(int variant)
    {
        var skia = new SkUiFlexLayout { Padding = new Thickness(4, 6, 2, 3) };
        var maui = new FlexLayout { Padding = new Thickness(4, 6, 2, 3), Parent = new ContentView() };
        for (var i = 0; i < NaturalSizes.Length; i++)
        {
            var skChild = new FixedSkView(NaturalSizes[i]);
            var mauiChild = new FixedMauiView(NaturalSizes[i]);
            ApplyChildVariant(skChild, i, variant);
            ApplyChildVariant(mauiChild, i, variant);
            skia.Children.Add(skChild);
            maui.Children.Add(mauiChild);
        }
        return (skia, maui);
    }

    /// <param name="mainAxisOnly">Compares only the main axis (x and width for a row) of the frames, and of the
    /// measured size when the cross axis is constrained: wrapped stretched children size their lines with their own
    /// cross size, which MAUI drops. Unconstrained, neither engine stretches while measuring, so the measured sizes
    /// still match; the arrange at that size stretches.</param>
    private static void AssertSameFrames(SkUiFlexLayout skia, FlexLayout maui, double width, double height, string label,
        bool mainAxisOnly = false)
    {
        var horizontal = skia.Direction is FlexDirection.Row or FlexDirection.RowReverse;
        var compareX = !mainAxisOnly || horizontal;
        var compareY = !mainAxisOnly || !horizontal;
        var crossUnconstrained = double.IsInfinity(horizontal ? height : width);
        var measured = maui.CrossPlatformMeasure(width, height);
        var skMeasured = ((IView)skia).Measure(width, height);
        var compareMeasuredX = compareX || crossUnconstrained;
        var compareMeasuredY = compareY || crossUnconstrained;
        Assert.True((!compareMeasuredX || Math.Abs(measured.Width - skMeasured.Width) < 0.01)
                    && (!compareMeasuredY || Math.Abs(measured.Height - skMeasured.Height) < 0.01),
            $"{label}: measured {skMeasured} vs MAUI {measured}");
        var arrangeWidth = double.IsInfinity(width) ? measured.Width : width;
        var arrangeHeight = double.IsInfinity(height) ? measured.Height : height;
        ((Microsoft.Maui.ILayout)maui).CrossPlatformArrange(new Rect(0, 0, arrangeWidth, arrangeHeight));
        ((IView)skia).Arrange(new Rect(0, 0, arrangeWidth, arrangeHeight));
        for (var i = 0; i < skia.Children.Count; i++)
        {
            var expected = maui.Children[i].Frame;
            var actual = ((SkUiView)skia.Children[i]).Frame;
            Assert.True((!compareX || (Math.Abs(expected.X - actual.X) < 0.01 && Math.Abs(expected.Width - actual.Width) < 0.01))
                && (!compareY || (Math.Abs(expected.Y - actual.Y) < 0.01 && Math.Abs(expected.Height - actual.Height) < 0.01)),
                $"{label}: child {i} frame {actual} vs MAUI {expected}");
        }
    }

    /// <summary>
    /// The <c>Wrap="Reverse"</c> cases MAUI gets wrong (WrapReverse* tests). Every child must be inside the layout when
    /// the same layout with <c>Wrap="Wrap"</c> fits; otherwise the lines overflow past the start (as CSS's wrap-reverse)
    /// and only the end edge is checked. With an unbounded cross axis MAUI measures 0: the measured size equals the same
    /// layout's with <c>Wrap="Wrap"</c> (reversing only reorders the lines). With a bounded one (AlignContent and
    /// AlignItems Stretch are the only bounded cases sent here) the measured size equals MAUI's on the main axis.
    /// Arranged, the frames equal MAUI's. With <paramref name="mainAxisOnly"/> (as in <see cref="AssertSameFrames"/>:
    /// wrapped stretched children size their lines with their own cross size, which MAUI drops, and MAUI moves them past
    /// their line when reversed) only the main axis is compared with MAUI, and a stretched child's cross axis, when the
    /// lines fit, with the mirror of its frame in this layout's own <c>Wrap="Wrap"</c> layout (the sweep's children have
    /// no margins).
    /// </summary>
    private static void AssertReverseWrapFrames(SkUiFlexLayout skia, FlexLayout maui, double width, double height,
        bool horizontal, bool crossUnbounded, bool mainAxisOnly, string label)
    {
        Size measured;
        if (crossUnbounded)
        {
            skia.Wrap = FlexWrap.Wrap;
            var wrapped = ((IView)skia).Measure(width, height);
            skia.Wrap = FlexWrap.Reverse;
            measured = ((IView)skia).Measure(width, height);
            Assert.True(Math.Abs(wrapped.Width - measured.Width) < 0.01 && Math.Abs(wrapped.Height - measured.Height) < 0.01,
                $"{label}: measured {measured} vs {wrapped} with Wrap");
        }
        else
        {
            var mauiMeasured = maui.CrossPlatformMeasure(width, height);
            measured = ((IView)skia).Measure(width, height);
            Assert.True((mainAxisOnly && !horizontal || Math.Abs(mauiMeasured.Width - measured.Width) < 0.01)
                && (mainAxisOnly && horizontal || Math.Abs(mauiMeasured.Height - measured.Height) < 0.01),
                $"{label}: measured {measured} vs MAUI {mauiMeasured}");
        }

        var arranged = new Rect(0, 0, double.IsInfinity(width) ? measured.Width : width, double.IsInfinity(height) ? measured.Height : height);
        var content = new Rect(skia.Padding.Left, skia.Padding.Top, arranged.Width - skia.Padding.HorizontalThickness,
            arranged.Height - skia.Padding.VerticalThickness);
        maui.CrossPlatformMeasure(arranged.Width, arranged.Height);
        ((Microsoft.Maui.ILayout)maui).CrossPlatformArrange(arranged);

        // Stretched children size their lines, so the lines can need more cross space than there is: with Wrap they
        // overflow past the end, reversed past the start (as CSS's wrap-reverse). Only lines that fit stay inside.
        skia.Wrap = FlexWrap.Wrap;
        ((IView)skia).Measure(width, height);
        ((IView)skia).Arrange(arranged);
        var wrapFrames = skia.Children.Cast<SkUiView>().Select(child => child.Frame).ToArray();
        var linesFit = skia.Children.Cast<SkUiView>().All(child => horizontal
            ? child.Frame.Bottom + child.Margin.Bottom < content.Bottom + 0.01
            : child.Frame.Right + child.Margin.Right < content.Right + 0.01);
        skia.Wrap = FlexWrap.Reverse;
        ((IView)skia).Measure(width, height);
        ((IView)skia).Arrange(arranged);

        for (var i = 0; i < skia.Children.Count; i++)
        {
            var child = (SkUiView)skia.Children[i];
            var actual = child.Frame;
            var (start, end, min, max) = horizontal
                ? (actual.Top - child.Margin.Top, actual.Bottom + child.Margin.Bottom, content.Top, content.Bottom)
                : (actual.Left - child.Margin.Left, actual.Right + child.Margin.Right, content.Left, content.Right);
            Assert.True((!linesFit || start > min - 0.01) && end < max + 0.01, $"{label}: child {i} frame {actual} outside {content}");

            var expected = maui.Children[i].Frame;
            // Only a stretched child (no cross size request) mirrors: a sized one keeps its offset from its line's end
            // edge, and its line's position differs from MAUI's, so its cross axis is not compared.
            var alignSelf = FlexLayout.GetAlignSelf(child);
            var stretched = (alignSelf == FlexAlignSelf.Stretch || alignSelf == FlexAlignSelf.Auto && skia.AlignItems == FlexAlignItems.Stretch)
                && (horizontal ? child.HeightRequest : child.WidthRequest) < 0;
            var mirrored = mainAxisOnly && linesFit && stretched;
            if (mirrored)
            {
                var wrap = wrapFrames[i];
                expected = horizontal
                    ? new Rect(expected.X, content.Top + content.Bottom - wrap.Bottom, expected.Width, wrap.Height)
                    : new Rect(content.Left + content.Right - wrap.Right, expected.Y, wrap.Width, expected.Height);
            }
            var compareCross = !mainAxisOnly || mirrored;
            var compareX = horizontal || compareCross;
            var compareY = !horizontal || compareCross;
            Assert.True((!compareX || (Math.Abs(expected.X - actual.X) < 0.01 && Math.Abs(expected.Width - actual.Width) < 0.01))
                && (!compareY || (Math.Abs(expected.Y - actual.Y) < 0.01 && Math.Abs(expected.Height - actual.Height) < 0.01)),
                $"{label}: child {i} frame {actual} vs {expected}{(mirrored ? " (cross axis mirrored from Wrap)" : " (MAUI)")}");
        }
    }

    [Fact]
    public void FramesMatchMauiFlexLayoutForEveryContainerCombination()
    {
        (double Width, double Height)[] sizes = [(200, 150), (120, 300), (400, 60), (double.PositiveInfinity, 150), (200, double.PositiveInfinity)];
        var cases = 0;
        foreach (var direction in Enum.GetValues<FlexDirection>())
        foreach (var wrap in Enum.GetValues<FlexWrap>())
        foreach (var justify in Enum.GetValues<FlexJustify>())
        foreach (var alignItems in Enum.GetValues<FlexAlignItems>())
        foreach (var alignContent in new[] { FlexAlignContent.Stretch, FlexAlignContent.Start, FlexAlignContent.Center, FlexAlignContent.SpaceBetween })
        for (var variant = 0; variant < 2; variant++)
        {
            var (skia, maui) = CreatePair(variant);
            skia.Direction = maui.Direction = direction;
            skia.Wrap = maui.Wrap = wrap;
            skia.JustifyContent = maui.JustifyContent = justify;
            skia.AlignItems = maui.AlignItems = alignItems;
            skia.AlignContent = maui.AlignContent = alignContent;
            foreach (var (width, height) in sizes)
            {
                var label = $"{direction}/{wrap}/{justify}/{alignItems}/{alignContent}/v{variant} @ {width}x{height}";
                var horizontal = direction is FlexDirection.Row or FlexDirection.RowReverse;
                var mainAxisOnly = wrap != FlexWrap.NoWrap && alignItems == FlexAlignItems.Stretch;
                var crossUnbounded = double.IsInfinity(horizontal ? height : width);
                if (wrap == FlexWrap.Reverse
                    && (crossUnbounded || alignContent == FlexAlignContent.Stretch && alignItems == FlexAlignItems.Stretch))
                    AssertReverseWrapFrames(skia, maui, width, height, horizontal, crossUnbounded, mainAxisOnly, label);
                else
                    AssertSameFrames(skia, maui, width, height, label, mainAxisOnly);
                cases++;
            }
        }
        Assert.True(cases > 1000);
    }

    [Fact]
    public void RowGrowSharesFreeSpaceAndFixedChildrenKeepTheirSize()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var fixedChild = new SkUiBox { WidthRequest = 40, HeightRequest = 10 };
        // Grow children have no intrinsic width and no WidthRequest (an explicit request caps the arranged width, as in MAUI).
        var grow1 = new FixedSkView(new Size(0, 10));
        var grow2 = new FixedSkView(new Size(0, 10));
        SkUiFlexLayout.SetGrow(grow1, 1);
        SkUiFlexLayout.SetGrow(grow2, 3);
        flex.Children.Add(fixedChild);
        flex.Children.Add(grow1);
        flex.Children.Add(grow2);
        SkUiTestHelpers.Arrange(flex, 200, 50);
        Assert.Equal(new Rect(0, 0, 40, 10), fixedChild.Frame);
        Assert.Equal(new Rect(40, 0, 40, 10), grow1.Frame);
        Assert.Equal(new Rect(80, 0, 120, 10), grow2.Frame);
    }

    [Fact]
    public void WrapMovesChildrenToNewLinesAndJustifySpacesThem()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, AlignContent = FlexAlignContent.Start, AlignItems = FlexAlignItems.Start };
        var boxes = Enumerable.Range(0, 3).Select(_ => new SkUiBox { WidthRequest = 60, HeightRequest = 20 }).ToArray();
        foreach (var box in boxes)
            flex.Children.Add(box);
        SkUiTestHelpers.Arrange(flex, 130, 100);
        Assert.Equal(new Rect(0, 0, 60, 20), boxes[0].Frame);
        Assert.Equal(new Rect(60, 0, 60, 20), boxes[1].Frame);
        Assert.Equal(new Rect(0, 20, 60, 20), boxes[2].Frame);

        flex.JustifyContent = FlexJustify.SpaceBetween;
        SkUiTestHelpers.Arrange(flex, 130, 100);
        Assert.Equal(70, boxes[1].Frame.X);
    }

    [Fact]
    public void AttachedPropertyChangesRelayout()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var first = new SkUiBox { WidthRequest = 20, HeightRequest = 10 };
        var second = new SkUiBox { WidthRequest = 30, HeightRequest = 10 };
        flex.Children.Add(first);
        flex.Children.Add(second);
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(20, second.Frame.X);

        FlexLayout.SetOrder(first, 1);
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(0, second.Frame.X);
        Assert.Equal(30, first.Frame.X);

        SkUiFlexLayout.SetAlignSelf(second, FlexAlignSelf.End);
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(40, second.Frame.Y);

        // The flex frame follows the basis; the child's own WidthRequest still caps its arranged frame (as in MAUI).
        SkUiFlexLayout.SetBasis(first, new FlexBasis(0.5f, isRelative: true));
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(50, flex.GetFlexFrame(first).Width);
        Assert.Equal(20, first.Frame.Width);
    }

    [Fact]
    public void RelativeAndAbsoluteBasisOfTheSameLengthDiffer()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var relative = new FixedSkView(new Size(0, 10));
        var absolute = new FixedSkView(new Size(0, 10));
        SkUiFlexLayout.SetBasis(relative, new FlexBasis(0.5f, isRelative: true));
        SkUiFlexLayout.SetBasis(absolute, new FlexBasis(0.5f));
        flex.Children.Add(relative);
        flex.Children.Add(absolute);
        SkUiTestHelpers.Arrange(flex, 200, 20);
        Assert.Equal(100, flex.GetFlexFrame(relative).Width, 3); // 50% of 200
        Assert.Equal(0.5, flex.GetFlexFrame(absolute).Width, 3); // 0.5 DIP
    }

    [Fact]
    public void ChildrenChangesRebuildTheItemTree()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var a = new SkUiBox { WidthRequest = 10, HeightRequest = 10 };
        var b = new SkUiBox { WidthRequest = 20, HeightRequest = 10 };
        var c = new SkUiBox { WidthRequest = 30, HeightRequest = 10 };
        flex.Children.Add(a);
        flex.Children.Add(b);
        SkUiTestHelpers.Arrange(flex, 100, 20);
        Assert.Equal(10, b.Frame.X);

        flex.Children.Insert(0, c);
        SkUiTestHelpers.Arrange(flex, 100, 20);
        Assert.Equal(30, a.Frame.X);
        Assert.Equal(40, b.Frame.X);

        flex.Children.Remove(a);
        SkUiTestHelpers.Arrange(flex, 100, 20);
        Assert.Equal(30, b.Frame.X);

        flex.Children[1] = a;
        SkUiTestHelpers.Arrange(flex, 100, 20);
        Assert.Equal(30, a.Frame.X);
        Assert.Equal(Rect.Zero, flex.GetFlexFrame(b));

        flex.Children.Clear();
        flex.Children.Add(b);
        SkUiTestHelpers.Arrange(flex, 100, 20);
        Assert.Equal(0, b.Frame.X);
    }

    [Fact]
    public void CollapsedChildrenTakeNoSpace()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var first = new SkUiBox { WidthRequest = 20, HeightRequest = 10, IsVisible = false };
        var second = new SkUiBox { WidthRequest = 30, HeightRequest = 10 };
        flex.Children.Add(first);
        flex.Children.Add(second);
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(0, second.Frame.X);

        first.IsVisible = true;
        SkUiTestHelpers.Arrange(flex, 100, 50);
        Assert.Equal(20, second.Frame.X);
    }

    private static Size MeasureAndArrange(SkUiFlexLayout flex, double width)
    {
        var size = ((IView)flex).Measure(width, double.PositiveInfinity);
        ((IView)flex).Arrange(new Rect(0, 0, width, size.Height));
        return size;
    }

    /// <summary>Issue #184: chips with a HeightRequest and a bottom margin wrapping inside a vertical stack.</summary>
    [Theory]
    [InlineData(FlexAlignItems.Center)]
    [InlineData(FlexAlignItems.Start)]
    [InlineData(FlexAlignItems.End)]
    [InlineData(FlexAlignItems.Stretch)]
    public void WrappedChildrenKeepTheirHeightRequestAndMarginsOnEveryLine(FlexAlignItems alignItems)
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, AlignItems = alignItems };
        var chips = new[] { 150d, 100, 120 }
            .Select(width => new FixedSkView(new Size(width, 24)) { HeightRequest = 32, Margin = new Thickness(0, 0, 8, 8) })
            .ToArray();
        foreach (var chip in chips)
            flex.Children.Add(chip);

        var size = MeasureAndArrange(flex, 300);

        // Two lines of 32 + 8, the last line's bottom margin included.
        Assert.Equal(80, size.Height);
        Assert.Equal(new Rect(0, 0, 150, 32), chips[0].Frame);
        Assert.Equal(new Rect(158, 0, 100, 32), chips[1].Frame);
        Assert.Equal(new Rect(0, 40, 120, 32), chips[2].Frame);
    }

    [Fact]
    public void WrappedStretchedChildrenTakeTheLineMinusTheirMargins()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap };
        var chips = new[] { 150d, 100, 120 }
            .Select(width => new FixedSkView(new Size(width, 24)) { Margin = new Thickness(0, 0, 8, 8) })
            .ToArray();
        foreach (var chip in chips)
            flex.Children.Add(chip);

        var size = MeasureAndArrange(flex, 300);

        Assert.Equal(64, size.Height);
        Assert.Equal(new Rect(0, 0, 150, 24), chips[0].Frame);
        Assert.Equal(new Rect(158, 0, 100, 24), chips[1].Frame);
        Assert.Equal(new Rect(0, 32, 120, 24), chips[2].Frame);
    }

    [Fact]
    public void WrappedStretchedColumnChildrenTakeTheLineMinusTheirMargins()
    {
        var flex = new SkUiFlexLayout { Direction = FlexDirection.Column, Wrap = FlexWrap.Wrap };
        var items = new[] { 50d, 40, 30 }
            .Select(height => new FixedSkView(new Size(24, height)) { Margin = new Thickness(0, 0, 8, 8) })
            .ToArray();
        foreach (var child in items)
            flex.Children.Add(child);

        var size = ((IView)flex).Measure(double.PositiveInfinity, 110);
        ((IView)flex).Arrange(new Rect(0, 0, size.Width, 110));

        Assert.Equal(64, size.Width);
        Assert.Equal(new Rect(0, 0, 24, 50), items[0].Frame);
        Assert.Equal(new Rect(0, 58, 24, 40), items[1].Frame);
        Assert.Equal(new Rect(32, 0, 24, 30), items[2].Frame);
    }

    /// <summary>
    /// Three items with a trailing and bottom margin of 8 that wrap after the second one: main sizes 150, 100, 120 on a
    /// main axis of 300, cross size 24. A Column layout is the Row layout with the axes swapped.
    /// </summary>
    private static (SkUiFlexLayout Flex, FixedSkView[] Items) CreateReverseWrapped(bool column, FlexAlignContent alignContent)
    {
        var flex = new SkUiFlexLayout
        {
            Direction = column ? FlexDirection.Column : FlexDirection.Row,
            Wrap = FlexWrap.Reverse,
            AlignContent = alignContent,
        };
        var items = new[] { 150d, 100, 120 }
            .Select(main => new FixedSkView(column ? new Size(24, main) : new Size(main, 24)) { Margin = new Thickness(0, 0, 8, 8) })
            .ToArray();
        foreach (var item in items)
            flex.Children.Add(item);
        return (flex, items);
    }

    /// <summary>The Row rectangle, or its transpose for a Column layout.</summary>
    private static Rect Axes(bool column, double main, double cross, double mainSize, double crossSize) =>
        column ? new Rect(cross, main, crossSize, mainSize) : new Rect(main, cross, mainSize, crossSize);

    /// <summary>
    /// Wrap=Reverse with an unbounded cross axis measures both lines and stacks them from the end: the first line
    /// last. Before, the lines went to negative positions and the layout measured 0.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrapReverseStacksLinesFromTheEndOfAnUnboundedCrossAxis(bool column)
    {
        var (flex, items) = CreateReverseWrapped(column, FlexAlignContent.Stretch);

        var size = column ? ((IView)flex).Measure(double.PositiveInfinity, 300) : ((IView)flex).Measure(300, double.PositiveInfinity);
        var cross = column ? size.Width : size.Height;
        ((IView)flex).Arrange(column ? new Rect(0, 0, cross, 300) : new Rect(0, 0, 300, cross));

        // Two lines of 24 + 8, the first one at the end.
        Assert.Equal(64, cross);
        Assert.Equal(Axes(column, 0, 32, 150, 24), items[0].Frame);
        Assert.Equal(Axes(column, 158, 32, 100, 24), items[1].Frame);
        Assert.Equal(Axes(column, 0, 0, 120, 24), items[2].Frame);
    }

    /// <summary>
    /// Wrap=Reverse in a bounded cross axis with AlignContent Stretch: the stretched lines (24 + 8 each, plus 18 of the
    /// 36 to spare) fill the container from the end. Before, the first line was placed below the container (100..142).
    /// Lines of different sizes: WrappedStretchedChildrenShareFreeCrossSpacePerAlignContent.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrapReverseStretchesLinesInsideABoundedCrossAxis(bool column)
    {
        var (flex, items) = CreateReverseWrapped(column, FlexAlignContent.Stretch);

        SkUiTestHelpers.Arrange(flex, column ? 100 : 300, column ? 300 : 100);

        // Each line is 32 + 18 = 50, minus the item's margin of 8.
        Assert.Equal(Axes(column, 0, 50, 150, 42), items[0].Frame);
        Assert.Equal(Axes(column, 158, 50, 100, 42), items[1].Frame);
        Assert.Equal(Axes(column, 0, 0, 120, 42), items[2].Frame);
    }

    /// <summary>
    /// Wrap=Reverse with sized items mirrors Wrap: the lines are placed from the end, and an item keeps its offset
    /// from its line's end edge (the cross-start edge when reversed), so a stretched line grows toward the start.
    /// </summary>
    [Theory]
    // Lines of 24 + 8 in 100: 36 to spare.
    [InlineData(false, FlexAlignContent.Start, 68, 36)]
    [InlineData(false, FlexAlignContent.End, 32, 0)]
    [InlineData(false, FlexAlignContent.Center, 50, 18)]
    [InlineData(false, FlexAlignContent.SpaceBetween, 68, 0)]
    [InlineData(false, FlexAlignContent.Stretch, 68, 18)]
    [InlineData(true, FlexAlignContent.Start, 68, 36)]
    [InlineData(true, FlexAlignContent.Stretch, 68, 18)]
    public void WrapReversePlacesSizedLinesFromTheEnd(bool column, FlexAlignContent alignContent, double first, double second)
    {
        var (flex, items) = CreateReverseWrapped(column, alignContent);
        flex.AlignItems = FlexAlignItems.Start;

        SkUiTestHelpers.Arrange(flex, column ? 100 : 300, column ? 300 : 100);

        Assert.Equal(Axes(column, 0, first, 150, 24), items[0].Frame);
        Assert.Equal(Axes(column, 158, first, 100, 24), items[1].Frame);
        Assert.Equal(Axes(column, 0, second, 120, 24), items[2].Frame);
    }

    // A stretched child's own cross size counts toward its line (CSS's hypothetical cross size), and the child is then
    // stretched to the line minus its margins. MAUI's FlexLayout drops it, so its lines come only from the
    // AlignContent Stretch spacing (equal lines) or are 0 high (other AlignContent values).
    [Theory]
    [InlineData(FlexAlignContent.Stretch)]
    [InlineData(FlexAlignContent.Start)]
    public void WrappedStretchedChildrenOfMixedHeightsSizeTheirLines(FlexAlignContent alignContent)
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, AlignContent = alignContent };
        var children = new[] { new Size(150, 24), new Size(100, 40), new Size(120, 24) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        var size = MeasureAndArrange(flex, 300);

        Assert.Equal(64, size.Height);
        Assert.Equal(new Rect(0, 0, 150, 40), children[0].Frame);
        Assert.Equal(new Rect(150, 0, 100, 40), children[1].Frame);
        Assert.Equal(new Rect(0, 40, 120, 24), children[2].Frame);
    }

    [Fact]
    public void WrappedStretchedChildrenNextToAHeightRequestSizeTheirLines()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap };
        var children = new[] { 150d, 100, 120 }
            .Select(width => new FixedSkView(new Size(width, 24)) { Margin = new Thickness(0, 0, 8, 8) })
            .ToArray();
        children[0].HeightRequest = 30;
        foreach (var child in children)
            flex.Children.Add(child);

        var size = MeasureAndArrange(flex, 300);

        // Lines of 30 + 8 and 24 + 8.
        Assert.Equal(70, size.Height);
        Assert.Equal(new Rect(0, 0, 150, 30), children[0].Frame);
        Assert.Equal(new Rect(158, 0, 100, 30), children[1].Frame);
        Assert.Equal(new Rect(0, 38, 120, 24), children[2].Frame);
    }

    // Lines of 40 (children 0 and 1) and 24 (child 2) arranged in 84, so 20 is free.
    [Theory]
    [InlineData(FlexWrap.Wrap, FlexAlignContent.Stretch, 0, 50, 50, 34)] // 10 more per line
    [InlineData(FlexWrap.Wrap, FlexAlignContent.Start, 0, 40, 40, 24)]
    [InlineData(FlexWrap.Wrap, FlexAlignContent.End, 20, 40, 60, 24)]
    [InlineData(FlexWrap.Wrap, FlexAlignContent.Center, 10, 40, 50, 24)]
    [InlineData(FlexWrap.Wrap, FlexAlignContent.SpaceBetween, 0, 40, 60, 24)]
    [InlineData(FlexWrap.Reverse, FlexAlignContent.Start, 44, 40, 20, 24)] // lines from the bottom up
    [InlineData(FlexWrap.Reverse, FlexAlignContent.End, 24, 40, 0, 24)]
    [InlineData(FlexWrap.Reverse, FlexAlignContent.Stretch, 34, 50, 0, 34)] // 10 more per line, from the bottom up
    public void WrappedStretchedChildrenShareFreeCrossSpacePerAlignContent(FlexWrap wrap, FlexAlignContent alignContent,
        double firstLineY, double firstLineHeight, double secondLineY, double secondLineHeight)
    {
        var flex = new SkUiFlexLayout { Wrap = wrap, AlignContent = alignContent };
        var children = new[] { new Size(150, 24), new Size(100, 40), new Size(120, 24) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        SkUiTestHelpers.Arrange(flex, 300, 84);

        Assert.Equal(new Rect(0, firstLineY, 150, firstLineHeight), children[0].Frame);
        Assert.Equal(new Rect(150, firstLineY, 100, firstLineHeight), children[1].Frame);
        Assert.Equal(new Rect(0, secondLineY, 120, secondLineHeight), children[2].Frame);
    }

    [Theory]
    [InlineData(FlexWrap.Wrap, 0, 40)]
    [InlineData(FlexWrap.Reverse, 10, -14)]
    public void WrappedStretchedLinesThatNeedMoreThanTheCrossAxisOverflow(FlexWrap wrap, double firstLineY, double secondLineY)
    {
        var flex = new SkUiFlexLayout { Wrap = wrap };
        var children = new[] { new Size(150, 24), new Size(100, 40), new Size(120, 24) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        // Lines of 40 and 24 in 50: Wrap overflows past the end, Reverse past the start (as CSS's wrap-reverse).
        SkUiTestHelpers.Arrange(flex, 300, 50);

        Assert.Equal(new Rect(0, firstLineY, 150, 40), children[0].Frame);
        Assert.Equal(new Rect(150, firstLineY, 100, 40), children[1].Frame);
        Assert.Equal(new Rect(0, secondLineY, 120, 24), children[2].Frame);
    }

    [Fact]
    public void WrappedStretchedColumnChildrenShareFreeCrossSpace()
    {
        var flex = new SkUiFlexLayout { Direction = FlexDirection.Column, Wrap = FlexWrap.Wrap };
        var children = new[] { new Size(24, 50), new Size(40, 40), new Size(24, 30) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        // Lines 40 and 24 wide in 84: AlignContent Stretch adds 10 to each.
        SkUiTestHelpers.Arrange(flex, 84, 110);

        Assert.Equal(new Rect(0, 0, 50, 50), children[0].Frame);
        Assert.Equal(new Rect(0, 50, 50, 40), children[1].Frame);
        Assert.Equal(new Rect(50, 0, 34, 30), children[2].Frame);
    }

    [Fact]
    public void WrappedChildAlignedEndSitsAtTheBottomOfALineAStretchedSiblingSized()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap };
        var end = new FixedSkView(new Size(100, 24));
        FlexLayout.SetAlignSelf(end, FlexAlignSelf.End);
        var tall = new FixedSkView(new Size(100, 40));
        var next = new FixedSkView(new Size(120, 24));
        flex.Children.Add(end);
        flex.Children.Add(tall);
        flex.Children.Add(next);

        var size = MeasureAndArrange(flex, 300);

        Assert.Equal(64, size.Height);
        Assert.Equal(new Rect(0, 16, 100, 24), end.Frame);
        Assert.Equal(new Rect(100, 0, 100, 40), tall.Frame);
        Assert.Equal(new Rect(0, 40, 120, 24), next.Frame);
    }

    [Fact]
    public void WrappedChildAlignedStretchAmongStartChildrenSizesItsLine()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Start };
        var children = new[] { new Size(150, 24), new Size(100, 40), new Size(120, 24) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        FlexLayout.SetAlignSelf(children[1], FlexAlignSelf.Stretch);
        foreach (var child in children)
            flex.Children.Add(child);

        var size = MeasureAndArrange(flex, 300);

        Assert.Equal(64, size.Height);
        Assert.Equal(new Rect(0, 0, 150, 24), children[0].Frame);
        Assert.Equal(new Rect(150, 0, 100, 40), children[1].Frame);
        Assert.Equal(new Rect(0, 40, 120, 24), children[2].Frame);
    }

    [Fact]
    public void WrappedStretchedChildrenWithMarginsInAPaddedLayoutSizeTheirLines()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, Padding = new Thickness(10, 6, 4, 2) };
        var children = new[] { new Size(150, 24), new Size(100, 40), new Size(120, 24) }
            .Select(size => new FixedSkView(size) { Margin = new Thickness(2, 3, 4, 5) })
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        var size = MeasureAndArrange(flex, 300);

        // Content 286 wide: 156 + 106 fit, 126 wraps. Lines of 40 + 8 and 24 + 8, plus the padding.
        Assert.Equal(88, size.Height);
        Assert.Equal(new Rect(12, 9, 150, 40), children[0].Frame);
        Assert.Equal(new Rect(168, 9, 100, 40), children[1].Frame);
        Assert.Equal(new Rect(12, 57, 120, 24), children[2].Frame);
    }

    [Fact]
    public void WrappedStretchedColumnChildrenOfMixedWidthsSizeTheirLines()
    {
        var flex = new SkUiFlexLayout { Direction = FlexDirection.Column, Wrap = FlexWrap.Wrap };
        var children = new[] { new Size(24, 50), new Size(40, 40), new Size(24, 30) }
            .Select(size => new FixedSkView(size))
            .ToArray();
        foreach (var child in children)
            flex.Children.Add(child);

        var size = ((IView)flex).Measure(double.PositiveInfinity, 110);
        ((IView)flex).Arrange(new Rect(0, 0, size.Width, 110));

        Assert.Equal(64, size.Width);
        Assert.Equal(new Rect(0, 0, 40, 50), children[0].Frame);
        Assert.Equal(new Rect(0, 50, 40, 40), children[1].Frame);
        Assert.Equal(new Rect(40, 0, 24, 30), children[2].Frame);
    }

    [Fact]
    public void BasisIsTheMarginBox()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var first = new FixedSkView(new Size(20, 10)) { Margin = new Thickness(10, 0, 10, 0) };
        var second = new FixedSkView(new Size(20, 10));
        SkUiFlexLayout.SetBasis(first, new FlexBasis(100));
        flex.Children.Add(first);
        flex.Children.Add(second);
        SkUiTestHelpers.Arrange(flex, 300, 50);
        Assert.Equal(new Rect(10, 0, 80, 10), first.Frame);
        Assert.Equal(100, second.Frame.X);
    }

    [Fact]
    public void RowReverseMarginsCountOnce()
    {
        var flex = new SkUiFlexLayout { Direction = FlexDirection.RowReverse, AlignItems = FlexAlignItems.Start };
        var first = new FixedSkView(new Size(40, 20)) { Margin = new Thickness(3, 2, 5, 1) };
        var second = new FixedSkView(new Size(40, 20)) { Margin = new Thickness(3, 2, 5, 1) };
        flex.Children.Add(first);
        flex.Children.Add(second);
        SkUiTestHelpers.Arrange(flex, 200, 50);
        Assert.Equal(new Rect(155, 2, 40, 20), first.Frame);
        Assert.Equal(new Rect(107, 2, 40, 20), second.Frame);
    }

    [Fact]
    public void WrappedChildrenKeepTheirMinimumHeightRequest()
    {
        var flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        var chip = new FixedSkView(new Size(50, 24)) { MinimumHeightRequest = 32, Margin = new Thickness(0, 0, 8, 8) };
        flex.Children.Add(chip);

        var size = MeasureAndArrange(flex, 300);

        Assert.Equal(40, size.Height);
        Assert.Equal(new Rect(0, 0, 50, 32), chip.Frame);
    }

    [Fact]
    public void SelfSizedChildMarginsCountOnce()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var first = new FixedSkView(new Size(40, 20)) { Margin = new Thickness(3, 2, 5, 1) };
        var second = new FixedSkView(new Size(40, 20)) { Margin = new Thickness(3, 2, 5, 1) };
        flex.Children.Add(first);
        flex.Children.Add(second);

        var size = ((IView)flex).Measure(double.PositiveInfinity, double.PositiveInfinity);
        ((IView)flex).Arrange(new Rect(Point.Zero, size));

        Assert.Equal(new Size(96, 23), size);
        Assert.Equal(new Rect(3, 2, 40, 20), first.Frame);
        Assert.Equal(new Rect(51, 2, 40, 20), second.Frame);
    }

    [Fact]
    public void StretchedChildFillsTheLineMinusItsMargins()
    {
        var flex = new SkUiFlexLayout();
        var child = new FixedSkView(new Size(40, 20)) { Margin = new Thickness(3, 2, 5, 1) };
        flex.Children.Add(child);
        SkUiTestHelpers.Arrange(flex, 200, 150);
        Assert.Equal(new Rect(3, 2, 40, 147), child.Frame);
    }

    [Fact]
    public void ColumnChildKeepsItsWidthRequestAndCentersItsMarginBox()
    {
        var flex = new SkUiFlexLayout { Direction = FlexDirection.Column, AlignItems = FlexAlignItems.Center };
        var child = new FixedSkView(new Size(20, 30)) { WidthRequest = 32, Margin = new Thickness(0, 0, 8, 4) };
        flex.Children.Add(child);
        SkUiTestHelpers.Arrange(flex, 100, 200);
        // The margin box (40 wide) is centered in 100: 30 + left margin 0.
        Assert.Equal(new Rect(30, 0, 32, 30), child.Frame);
    }

    [Fact]
    public void MeasuresUnderAnInfiniteWidthInsideAHorizontalScrollView()
    {
        var flex = new SkUiFlexLayout();
        for (var i = 0; i < 4; i++)
            flex.Children.Add(new SkUiBox { WidthRequest = 50, HeightRequest = 20 });
        var scroll = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = flex };
        SkUiTestHelpers.Arrange(scroll, 120, 40);
        Assert.Equal(200, flex.Frame.Width);
        Assert.Equal(150, ((SkUiView)flex.Children[3]).Frame.X);
    }

    [Fact]
    public void RowRunsRightToLeft()
    {
        var flex = new SkUiFlexLayout { AlignItems = FlexAlignItems.Start };
        var first = new SkUiBox { WidthRequest = 20, HeightRequest = 10 };
        var second = new SkUiBox { WidthRequest = 30, HeightRequest = 10 };
        flex.Children.Add(first);
        flex.Children.Add(second);
        var root = new SkUiContentView { FlowDirection = FlowDirection.RightToLeft, Content = flex };
        SkUiTestHelpers.Arrange(root, 100, 10);
        Assert.Equal(80, first.Frame.X);
        Assert.Equal(50, second.Frame.X);
    }
}

/// <summary>XAML attached-property syntax for the flex and stretch layouts (runtime XAML inflation).</summary>
[Collection(RuntimeXamlCollection.Name)]
public class LayoutXamlTests
{
    [Fact]
    public void FlexAndStretchAttachedPropertiesParseFromXaml()
    {
        const string xaml = """
            <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiVerticalStackLayout>
                <sk:SkUiFlexLayout Wrap="Wrap" JustifyContent="SpaceBetween">
                  <sk:SkUiBox sk:SkUiFlexLayout.Grow="1" sk:SkUiFlexLayout.Basis="25%" sk:SkUiFlexLayout.AlignSelf="End" />
                  <sk:SkUiBox FlexLayout.Order="-1" FlexLayout.Shrink="0" />
                </sk:SkUiFlexLayout>
                <sk:SkUiHorizontalShrinkLayout Spacing="4">
                  <sk:SkUiLabel Text="Stretch" sk:SkUiShrinkLayout.Shrink="Auto" />
                  <sk:SkUiLabel Text="Twice" sk:SkUiShrinkLayout.Shrink="2" />
                </sk:SkUiHorizontalShrinkLayout>
                <sk:SkUiWrapLayout Spacing="6" RowSpacing="3" />
              </sk:SkUiVerticalStackLayout>
            </ContentView>
            """;
        var root = new ContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var stack = (SkUiVerticalStackLayout)root.Content;
        var flex = (SkUiFlexLayout)stack.Children[0];
        Assert.Equal(FlexWrap.Wrap, flex.Wrap);
        Assert.Equal(FlexJustify.SpaceBetween, flex.JustifyContent);
        var first = (BindableObject)flex.Children[0];
        Assert.Equal(1f, SkUiFlexLayout.GetGrow(first));
        Assert.Equal(new FlexBasis(0.25f, isRelative: true), SkUiFlexLayout.GetBasis(first));
        Assert.Equal(FlexAlignSelf.End, SkUiFlexLayout.GetAlignSelf(first));
        var second = (BindableObject)flex.Children[1];
        Assert.Equal(-1, SkUiFlexLayout.GetOrder(second));
        Assert.Equal(0f, SkUiFlexLayout.GetShrink(second));
        var stretch = (SkUiHorizontalShrinkLayout)stack.Children[1];
        Assert.Equal(SkUiShrinkFactor.Auto, SkUiShrinkLayout.GetShrink((BindableObject)stretch.Children[0]));
        Assert.Equal(new SkUiShrinkFactor(2), SkUiShrinkLayout.GetShrink((BindableObject)stretch.Children[1]));
        var wrap = (SkUiWrapLayout)stack.Children[2];
        Assert.Equal((6d, 3d), (wrap.Spacing, wrap.RowSpacing));
    }
}
