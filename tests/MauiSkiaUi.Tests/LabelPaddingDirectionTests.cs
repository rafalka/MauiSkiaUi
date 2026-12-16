using System.Reflection;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The <c>Padding</c> of a label in right-to-left: its <c>Left</c> is on the right, as on MAUI's labels, on both layers, for all
/// that places the text (the glyphs, taps on spans, skeleton bars, badges). It follows the layout's direction, not the text's.
/// </summary>
public class LabelPaddingDirectionTests
{
    private const int Width = 200, Height = 60;
    private const double PaddingLeft = 40, PaddingRight = 4;

    /// <summary>Glyph edges round to whole pixels and have side bearings.</summary>
    private const double InkTolerance = 3;

    private static readonly Thickness Padding = new(PaddingLeft, 2, PaddingRight, 2);

    /// <summary>Both layers, left to right and right to left.</summary>
    public static TheoryData<bool, bool> LayersAndDirections() => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    private static double Left(bool rightToLeft) => rightToLeft ? PaddingRight : PaddingLeft;

    private static double Right(bool rightToLeft) => Width - (rightToLeft ? PaddingLeft : PaddingRight);

    private static FlowDirection Direction(bool rightToLeft) => rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    private static Rect Anchor(object label, SkUiBadgeAnchor anchor)
    {
        var type = label is SkUiView ? typeof(SkUiView) : typeof(SkUiCoreNode);
        return (Rect)type.GetMethod("GetBadgeAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(label, [anchor])!;
    }

    private static SkUiLabel Label(string text, TextAlignment alignment = TextAlignment.Start) => new()
    {
        Text = text, FontFamily = SkUiTestHelpers.BundledFontFamily, FontSize = 16, Padding = Padding, HorizontalTextAlignment = alignment,
    };

    private static SkUiCoreLabel CoreLabel(string text, TextAlignment alignment = TextAlignment.Start) => new SkUiCoreLabel()
        .SetText(text).SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetFontSize(16).SetPadding(Padding).SetHorizontalTextAlignment(alignment);

    /// <summary>The label of either layer filling a surface whose root has the direction: the label inherits it.</summary>
    private static (SkUiTestSurface Surface, SkUiContentView Root) Surface(object label, bool rightToLeft)
    {
        var content = label as SkUiView ?? new SkUiCoreHost().SetContent((SkUiCoreNode)label);
        var root = new SkUiContentView { Content = content, FlowDirection = Direction(rightToLeft) };
        var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        return (surface, root);
    }

    /// <summary>The first and last columns with ink.</summary>
    private static (int Left, int Right) Ink(SKBitmap bitmap)
    {
        var columns = Enumerable.Range(0, bitmap.Width).Where(x => Enumerable.Range(0, bitmap.Height).Any(y => bitmap.GetPixel(x, y).Alpha > 40)).ToArray();
        Assert.NotEmpty(columns);
        return (columns[0], columns[^1] + 1);
    }

    [Theory]
    [MemberData(nameof(LayersAndDirections))]
    public void TheGlyphsAreDrawnInsideTheMirroredPadding(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        foreach (var alignment in new[] { TextAlignment.Start, TextAlignment.End })
        {
            var (surface, _) = Surface(core ? CoreLabel("HHHH", alignment) : Label("HHHH", alignment), rightToLeft);
            using var __ = surface;
            var ink = Ink(surface.Bitmap);
            if (alignment == TextAlignment.Start != rightToLeft)
                Assert.Equal(Left(rightToLeft), ink.Left, InkTolerance);
            else
                Assert.Equal(Right(rightToLeft), ink.Right, InkTolerance);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingTheDirectionMovesTheText(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (surface, root) = Surface(core ? CoreLabel("HHHH", TextAlignment.Center) : Label("HHHH", TextAlignment.Center), rightToLeft: false);
        using var __ = surface;
        var before = Ink(surface.Bitmap);
        root.FlowDirection = FlowDirection.RightToLeft;
        SkUiTestHelpers.Arrange(root, Width, Height);
        surface.Bitmap.Erase(SKColors.Transparent);
        surface.Frame(TimeSpan.FromMilliseconds(16));
        var after = Ink(surface.Bitmap);
        Assert.Equal(PaddingRight - PaddingLeft, after.Left - before.Left, 1.0);
    }

    [Theory]
    [MemberData(nameof(LayersAndDirections))]
    public void TheBadgeAnchorsAreInsideTheMirroredPadding(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        object label = core ? CoreLabel("HHHH", TextAlignment.Center) : Label("HHHH", TextAlignment.Center);
        using var surface = Surface(label, rightToLeft).Surface;
        var content = new Rect(Left(rightToLeft), 2, Width - PaddingLeft - PaddingRight, Height - 4);
        Assert.Equal(content, Anchor(label, SkUiBadgeAnchor.Content));
        Assert.Equal(content.Center.X, Anchor(label, SkUiBadgeAnchor.Text).Center.X, 1);
    }

    [Theory]
    [MemberData(nameof(LayersAndDirections))]
    public void SpansAreHitWhereTheyAreDrawn(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        Func<Point, bool> hit;
        object label;
        if (core)
        {
            var node = CoreLabel("").SetSpans(new SkUiCoreSpan().SetText("HHHH"));
            hit = point => node.SpanAt(point) is not null;
            label = node;
        }
        else
        {
            var view = Label("");
            view.FormattedText = new FormattedString { Spans = { new Span { Text = "HHHH" } } };
            hit = point => view.SpanAt(point) is not null;
            label = view;
        }
        using var surface = Surface(label, rightToLeft).Surface;
        var hits = Enumerable.Range(0, Width).Where(x => hit(new Point(x + 0.5, 10))).ToArray();
        Assert.NotEmpty(hits);
        var ink = Ink(surface.Bitmap);
        Assert.Equal(ink.Left, hits[0], InkTolerance);
        Assert.Equal(ink.Right, hits[^1] + 1, InkTolerance);
        Assert.Equal(rightToLeft ? Right(true) : Left(false), rightToLeft ? hits[^1] + 1 : hits[0], 1.0);
    }

    /// <summary>The bars of a label's lines, and the placeholder lines of an empty label (as wide as the content).</summary>
    [Theory]
    [MemberData(nameof(LayersAndDirections))]
    public void SkeletonBarsAreInsideTheMirroredPadding(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        foreach (var text in new[] { "HHHH", "" })
        {
            SkUiView root;
            ISkUiRenderable label;
            if (core)
            {
                var node = CoreLabel(text);
                label = node;
                root = new SkUiCoreHost().SetContent(new SkUiCoreShimmer().SetContent(node).SetMode(SkUiShimmerMode.Bones).SetEffect(SkUiShimmerEffect.None));
            }
            else
            {
                var view = Label(text);
                label = view;
                root = ShimmerContentSkeletonTests.Shimmer(view);
            }
            root.FlowDirection = Direction(rightToLeft);
            using var surface = new SkUiTestSurface(root, Width, Height);
            surface.Frame();
            var bar = Assert.Single(ShimmerContentSkeletonTests.Bones(label).BoneBounds);
            if (text.Length == 0 || !rightToLeft)
                Assert.Equal(Left(rightToLeft), bar.Left, 1);
            if (text.Length == 0 || rightToLeft)
                Assert.Equal(Right(rightToLeft), bar.Right, 1);
        }
    }

    /// <summary>Shrunk text is drawn scaled about the content's corner: that corner mirrors too.</summary>
    [Theory]
    [MemberData(nameof(LayersAndDirections))]
    public void ShrunkTextFillsTheMirroredContent(bool core, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var text = new string('H', 24);
        object label = core
            ? CoreLabel(text).SetShrinkToFit(true).SetMinimumFontScale(0.2).SetLineBreakMode(LineBreakMode.TailTruncation)
            : Label(text).SetShrinkToFit(true).SetMinimumFontScale(0.2).SetLineBreakMode(LineBreakMode.TailTruncation);
        using var surface = Surface(label, rightToLeft).Surface;
        var ink = Ink(surface.Bitmap);
        Assert.InRange(ink.Left, Left(rightToLeft) - 1, Left(rightToLeft) + 6);
        Assert.InRange(ink.Right, Right(rightToLeft) - 6, Right(rightToLeft) + 1);
    }

    /// <summary>Right-to-left text in a left-to-right layout, and the reverse: the layout's direction places the padding.</summary>
    [Fact]
    public void ThePaddingFollowsTheLayoutNotTheText()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var hebrew = Label("שלום"); // the first strong character makes the paragraph right-to-left
        SkUiTestHelpers.Arrange(hebrew, Width, Height);
        Assert.Equal(PaddingLeft, Anchor(hebrew, SkUiBadgeAnchor.Content).Left);

        var text = CoreLabel("HHHH").SetTextDirection(SkUiTextDirection.RightToLeft);
        SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(text), Width, Height);
        Assert.Equal(PaddingLeft, Anchor(text, SkUiBadgeAnchor.Content).Left);

        var layout = CoreLabel("HHHH").SetTextDirection(SkUiTextDirection.LeftToRight);
        layout.SetFlowDirection(FlowDirection.RightToLeft);
        SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(layout), Width, Height);
        Assert.Equal(PaddingRight, Anchor(layout, SkUiBadgeAnchor.Content).Left);
        Assert.Equal(PaddingRight, Anchor(layout, SkUiBadgeAnchor.Text).Left, 1); // left-to-right text starts at the left
    }

    /// <summary>Buttons keep their padding on the physical sides, as MAUI's do.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AButtonsPaddingDoesNotMirror(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        object button = core
            ? new SkUiCoreButton().SetText("HHHH").SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetPadding(Padding)
            : new SkUiButton { Text = "HHHH", FontFamily = SkUiTestHelpers.BundledFontFamily, Padding = Padding };
        using var surface = Surface(button, rightToLeft: true).Surface;
        Assert.Equal(PaddingLeft, Anchor(button, SkUiBadgeAnchor.Content).Left);
        Assert.Equal((PaddingLeft + Width - PaddingRight) / 2, Anchor(button, SkUiBadgeAnchor.Text).Center.X, 1);
    }
}
