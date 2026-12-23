using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Press feedback on tappable spans (1.21 T1, D9 in docs/archive/ImplementationPlan-1.21.md): while a press holds a span
/// with a tap recognizer (Core: <c>Tapped</c>) or an HTML link, the label records again with the look's highlight over
/// the span's boxes, one per line, also right to left; <c>ShowsPressEffect</c> turns it off; both layers.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class SpanPressTests
{
    private const float Tolerance = 1.5f;

    private static float Advance()
    {
        using var typeface = SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "RobotoMono-Regular.ttf"));
        using var font = new SKFont(typeface, 16) { LinearMetrics = true };
        return font.MeasureText("0");
    }

    /// <summary>The default look, remembering the highlights it was asked to draw.</summary>
    private sealed class RecordingLook : DefaultSkUiLook
    {
        public List<SkUiSpanPressPaint> Highlights { get; } = [];

        protected override void DrawSpanPressHighlightCore(SKCanvas canvas, SkUiSpanPressPaint press)
        {
            Highlights.Add(press with { Boxes = [.. press.Boxes] });
            base.DrawSpanPressHighlightCore(canvas, press);
        }
    }

    private static Span Tappable(string text, List<string> taps)
    {
        var span = new Span { Text = text };
        span.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => taps.Add(text)) });
        return span;
    }

    private static SkUiLabel Label(RecordingLook look, params Span[] spans)
    {
        var formatted = new FormattedString();
        foreach (var span in spans)
            formatted.Spans.Add(span);
        return new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, FormattedText = formatted, Look = look };
    }

    private static void Press(SkUiLabel label, double x, double y = 8) => label.Touch(new(1, SkUiTouchAction.Pressed, new Point(x, y)));

    private static void Press(SkUiCoreLabel label, double x, double y = 8) => label.Touch(new(1, SkUiTouchAction.Pressed, new Point(x, y)));

    private static void Release(SkUiLabel label, double x, double y = 8) => label.Touch(new(1, SkUiTouchAction.Released, new Point(x, y)));

    /// <summary>A label of three spans, the second tappable, over a second label, on one surface.</summary>
    private static (SkUiTestSurface Surface, SkUiLabel Label, SkUiLabel Other, RecordingLook Look, List<string> Taps) Scene(double width = 300)
    {
        var look = new RecordingLook();
        var taps = new List<string>();
        var label = Label(look, new Span { Text = "AAAA " }, Tappable("BBBB CCCC", taps), new Span { Text = " DD" });
        label.WidthRequest = width;
        label.HorizontalOptions = LayoutOptions.Start;
        var other = new SkUiLabel { Text = "Other", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var layout = new SkUiVerticalStackLayout { Children = { label, other } };
        var surface = new SkUiTestSurface(layout, 300, 200);
        surface.Frame(0);
        return (surface, label, other, look, taps);
    }

    [Fact]
    public void APressOnASpanRerecordsOnlyItsLabelAndHighlightsTheSpan()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (surface, label, other, look, taps) = Scene();
        using var __ = surface;
        var recorded = surface.RecordedPictures;
        label.InvalidatePaint();
        surface.Frame(16);
        var labelOnly = surface.RecordedPictures - recorded;
        Assert.Empty(look.Highlights);

        recorded = surface.RecordedPictures;
        var advance = Advance();
        Press(label, advance * 7);
        Assert.Equal(1, label.PressedSpan);
        surface.Frame(32);
        Assert.Equal(labelOnly, surface.RecordedPictures - recorded);
        var highlight = Assert.Single(look.Highlights);
        var box = Assert.Single(highlight.Boxes);
        // The span's glyphs, "BBBB CCCC", from the fifth advance to the fourteenth, as tall as the font.
        Assert.True(Math.Abs(box.Left - advance * 5) < Tolerance, $"{box}");
        Assert.True(Math.Abs(box.Right - advance * 14) < Tolerance, $"{box}");
        Assert.True(box.Height > 10, $"{box}");
        // The default look fills it faintly in the text color: beside the glyphs (the box's inflated edge) is no longer clear.
        Assert.InRange(surface.Bitmap.GetPixel((int)(box.Left - 1), (int)box.MidY).Alpha, 20, 80);

        recorded = surface.RecordedPictures;
        look.Highlights.Clear();
        Release(label, advance * 7);
        Assert.Equal(-1, label.PressedSpan);
        surface.Frame(48);
        Assert.Equal(labelOnly, surface.RecordedPictures - recorded);
        Assert.Empty(look.Highlights);
        Assert.Equal(0, surface.Bitmap.GetPixel((int)(box.Left - 1), (int)box.MidY).Alpha);
        Assert.Equal(["BBBB CCCC"], taps);
        Assert.Equal("Other", other.Text);
    }

    [Fact]
    public void AWrappedSpanIsHighlightedOnEachLine()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var advance = Advance();
        // Ten advances: "AAAA BBBB " on the first line, "CCCC DD" on the second.
        var (surface, label, _, look, _) = Scene(advance * 10 + 1);
        using var __ = surface;
        Press(label, advance * 7);
        surface.Frame(16);
        var boxes = Assert.Single(look.Highlights).Boxes;
        Assert.Equal(2, boxes.Count);
        Assert.True(Math.Abs(boxes[0].Left - advance * 5) < Tolerance, $"{boxes[0]}");
        Assert.True(Math.Abs(boxes[1].Left) < Tolerance, $"{boxes[1]}");
        Assert.True(Math.Abs(boxes[1].Right - advance * 4) < Tolerance, $"{boxes[1]}");
        Assert.True(boxes[1].Top >= boxes[0].Bottom - Tolerance, $"{boxes[0]} {boxes[1]}");
    }

    [Fact]
    public void ARightToLeftSpanIsHighlightedWhereItIsDrawn()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = new RecordingLook();
        var taps = new List<string>();
        var label = Label(look, new Span { Text = "אבג " }, Tappable("דהו", taps));
        label.FlowDirection = FlowDirection.RightToLeft;
        using var surface = new SkUiTestSurface(label, 300, 40);
        surface.Frame(0);
        var xs = Enumerable.Range(0, 300).Where(x => ReferenceEquals(label.SpanAt(new Point(x + 0.5, 8)), label.FormattedText!.Spans[1])).ToArray();
        Assert.NotEmpty(xs);

        Press(label, (xs[0] + xs[^1]) / 2.0);
        surface.Frame(16);
        var box = Assert.Single(Assert.Single(look.Highlights).Boxes);
        // The second span sits left of the first in right-to-left text: the box covers where it was hit.
        Assert.True(Math.Abs(box.Left - xs[0]) < Tolerance && Math.Abs(box.Right - (xs[^1] + 1)) < Tolerance, $"{box} {xs[0]}..{xs[^1]}");
        Assert.True(box.Right < 300 - 10);
    }

    [Fact]
    public void APressBesideTheSpanOrWithoutThePressEffectHighlightsNothing()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (surface, label, _, look, taps) = Scene();
        using var __ = surface;
        var advance = Advance();

        var recorded = surface.RecordedPictures;
        Press(label, advance * 2); // on "AAAA", which has no recognizer
        Release(label, advance * 2);
        Press(label, 250); // beside the text
        Release(label, 250);
        surface.Frame(16);
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Equal(-1, label.PressedSpan);

        SkUiSpan.SetShowsPressEffect(label.FormattedText!.Spans[1], false);
        Assert.False(SkUiSpan.GetShowsPressEffect(label.FormattedText.Spans[1]));
        surface.Frame(32);
        recorded = surface.RecordedPictures;
        Press(label, advance * 7);
        Assert.Equal(-1, label.PressedSpan);
        surface.Frame(48);
        Release(label, advance * 7);
        surface.Frame(64);
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Empty(look.Highlights);
        Assert.Equal(["BBBB CCCC"], taps); // the tap itself still works
    }

    [Fact]
    public void SpansChangedDuringAPressKeepTheHighlightOnTheHeldSpan()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (surface, label, _, look, _) = Scene();
        using var __ = surface;
        var held = label.FormattedText!.Spans[1];
        Press(label, Advance() * 7);
        Assert.Equal(1, label.PressedSpan);

        label.FormattedText.Spans.Insert(0, new Span { Text = "Z" });
        surface.Frame(16);
        Assert.Equal(2, label.PressedSpan);
        var box = Assert.Single(look.Highlights[^1].Boxes);
        Assert.True(Math.Abs(box.Left - Advance() * 6) < Tolerance, $"{box}"); // "Z" and "AAAA " before it now

        label.FormattedText.Spans.Remove(held);
        surface.Frame(32);
        Assert.Equal(-1, label.PressedSpan);
        look.Highlights.Clear();
        surface.Frame(48);
        Assert.Empty(look.Highlights);
    }

    [Fact]
    public void NewHtmlTextEndsAPressOnALink()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = new RecordingLook();
        var links = new List<string>();
        var label = new SkUiLabel
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily, TextType = TextType.Html, Text = "AAAA <a href=\"a\">BBBB</a>", Look = look
        };
        label.LinkTapped += (_, e) => links.Add(e.Href);
        using var surface = new SkUiTestSurface(label, 300, 40);
        surface.Frame(0);
        Press(label, Advance() * 7);
        Assert.Equal(1, label.PressedSpan);

        label.Text = "<a href=\"b\">AAAA</a> BBBB";
        Assert.Equal(-1, label.PressedSpan);
        look.Highlights.Clear();
        surface.Frame(16);
        Assert.Empty(look.Highlights);
        Release(label, Advance() * 7);
        Assert.Empty(links);
    }

    [Fact]
    public void HtmlLinksAreHighlightedWhilePressed()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = new RecordingLook();
        var label = new SkUiLabel
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily, TextType = TextType.Html, Text = "AAAA <a href=\"https://example.com\">BBBB</a>", Look = look
        };
        using var surface = new SkUiTestSurface(label, 300, 40);
        surface.Frame(0);
        var advance = Advance();
        Press(label, advance * 7);
        surface.Frame(16);
        var box = Assert.Single(Assert.Single(look.Highlights).Boxes);
        Assert.True(Math.Abs(box.Left - advance * 5) < Tolerance && Math.Abs(box.Right - advance * 9) < Tolerance, $"{box}");
    }

    [Fact]
    public void CoreSpansAreHighlightedWhilePressedUnlessTurnedOff()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = new RecordingLook();
        var taps = 0;
        var link = new SkUiCoreSpan("BBBB");
        link.Tapped += (_, _) => taps++;
        Assert.True(link.ShowsPressEffect);
        var label = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetSpans([new SkUiCoreSpan("AAAA "), link]);
        label.SetLook(look);
        var other = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetText("Other");
        var host = new SkUiCoreHost().SetContent(new SkUiCoreStackLayout().Add(label).Add(other));
        using var surface = new SkUiTestSurface(host, 300, 100);
        surface.Frame(0);
        var recorded = surface.RecordedPictures;
        label.InvalidatePaint();
        surface.Frame(16);
        var labelOnly = surface.RecordedPictures - recorded;

        var advance = Advance();
        recorded = surface.RecordedPictures;
        Press(label, advance * 7);
        Assert.Equal(1, label.PressedSpan);
        surface.Frame(32);
        Assert.Equal(labelOnly, surface.RecordedPictures - recorded);
        var box = Assert.Single(Assert.Single(look.Highlights).Boxes);
        Assert.True(Math.Abs(box.Left - advance * 5) < Tolerance && Math.Abs(box.Right - advance * 9) < Tolerance, $"{box}");
        label.Touch(new(1, SkUiTouchAction.Released, new Point(advance * 7, 8)));
        Assert.Equal(-1, label.PressedSpan);
        Assert.Equal(1, taps);

        link.SetShowsPressEffect(false);
        surface.Frame(48);
        look.Highlights.Clear();
        recorded = surface.RecordedPictures;
        Press(label, advance * 7);
        Assert.Equal(-1, label.PressedSpan);
        surface.Frame(64);
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.Empty(look.Highlights);
    }

    /// <summary>A label with "AAAA " and a link of two parts, "BBBB " and "CCCC", then " DD": both layers, or HTML.</summary>
    private static SkUiView TwoPartLink(string kind, RecordingLook look, string secondTarget)
    {
        if (kind == "Core")
        {
            var link = new SkUiCoreSpan("BBBB ").SetLinkTarget("policy");
            var rest = new SkUiCoreSpan("CCCC").SetLinkTarget(secondTarget);
            link.Tapped += (_, _) => { };
            rest.Tapped += (_, _) => { };
            var label = new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily)
                .SetSpans([new SkUiCoreSpan("AAAA "), link, rest, new SkUiCoreSpan(" DD")]);
            label.SetLook(look);
            return new SkUiCoreHost().SetContent(label);
        }
        if (kind == "Html")
            return new SkUiLabel
            {
                FontFamily = SkUiTestHelpers.BundledFontFamily, TextType = TextType.Html, Look = look,
                Text = secondTarget == "policy" ? "AAAA <a href=\"policy\">BBBB <i>CCCC</i></a> DD" : $"AAAA <a href=\"policy\">BBBB </a><a href=\"{secondTarget}\">CCCC</a> DD"
            };
        var (first, second) = (Tappable("BBBB ", []), Tappable("CCCC", []));
        SkUiSpan.SetLinkTarget(first, "policy");
        SkUiSpan.SetLinkTarget(second, secondTarget);
        return Label(look, new Span { Text = "AAAA " }, first, second, new Span { Text = " DD" });
    }

    [Theory]
    [InlineData("SkUi")]
    [InlineData("Core")]
    [InlineData("Html")]
    public void ALinkOfTwoSpansIsHighlightedWhole(string kind)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var advance = Advance();
        foreach (var at in new[] { 7, 12 }) // on either part
        {
            var look = new RecordingLook();
            var root = TwoPartLink(kind, look, "policy");
            using var surface = new SkUiTestSurface(root, 300, 40);
            surface.Frame(0);
            root.Touch(new(1, SkUiTouchAction.Pressed, new Point(advance * at, 8)));
            surface.Frame(16);
            var box = Assert.Single(Assert.Single(look.Highlights).Boxes);
            Assert.True(Math.Abs(box.Left - advance * 5) < Tolerance && Math.Abs(box.Right - advance * 14) < Tolerance, $"{at}: {box}");
        }

        // Two links side by side stay two.
        var other = new RecordingLook();
        var two = TwoPartLink(kind, other, "terms");
        using var second = new SkUiTestSurface(two, 300, 40);
        second.Frame(0);
        two.Touch(new(1, SkUiTouchAction.Pressed, new Point(advance * 12, 8)));
        second.Frame(16);
        var alone = Assert.Single(Assert.Single(other.Highlights).Boxes);
        Assert.True(Math.Abs(alone.Left - advance * 10) < Tolerance, $"{alone}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartOfALinkWithoutThePressEffectIsLeftOutOfItsHighlight(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var advance = Advance();
        var look = new RecordingLook();
        var root = TwoPartLink(core ? "Core" : "SkUi", look, "policy");
        if (core)
            ((SkUiCoreLabel)((SkUiCoreHost)root).Content!).Spans[2].SetShowsPressEffect(false);
        else
            SkUiSpan.SetShowsPressEffect(((SkUiLabel)root).FormattedText!.Spans[2], false);
        using var surface = new SkUiTestSurface(root, 300, 40);
        surface.Frame(0);
        root.Touch(new(1, SkUiTouchAction.Pressed, new Point(advance * 7, 8)));
        surface.Frame(16);
        var box = Assert.Single(Assert.Single(look.Highlights).Boxes);
        Assert.True(Math.Abs(box.Left - advance * 5) < Tolerance && Math.Abs(box.Right - advance * 10) < Tolerance, $"{box}");
    }
}
