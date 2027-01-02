using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// HarfBuzz shaping, bidi and font fallback. Tests that need a system font for a script (Arabic, Hebrew,
/// Devanagari, emoji) return early when the machine has none (e.g. bare Linux CI agents).
/// </summary>
public class TextShapingTests
{
    private const string Hebrew = "שלום עולם";
    private const string Arabic = "مرحبا بالعالم";

    private static SKTypeface Primary() =>
        SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "RobotoMono-Regular.ttf"));

    private static bool HasFontFor(int codePoint)
    {
        if (SKFontManager.Default.MatchCharacter(codePoint) is not { } face)
            return false;
        using var font = new SKFont(face);
        return font.GetGlyph(codePoint) != 0;
    }

    private static SkUiShaping.Paragraph Shape(string text, SkUiTextDirection direction = SkUiTextDirection.Auto)
    {
        var fonts = new Dictionary<SKTypeface, SKFont>();
        return SkUiShaping.Shape(text, Primary(), 16, direction, face => fonts.TryGetValue(face, out var f) ? f : fonts[face] = new SKFont(face, 16) { LinearMetrics = true });
    }

    /// <summary>The plain path's rule before 1.14 (A5), written out on its own: every character in the simple ranges and in the font.</summary>
    private static bool WasPlain(string text, SKFont font)
    {
        foreach (var c in text)
        {
            var simple = c is >= ' ' and <= '~' or >= '\u00A0' and <= '\u017F' or >= '\u2010' and <= '\u2027' or >= '\u2030' and <= '\u205E'
                or >= '\u20A0' and <= '\u20C0';
            if (!simple || font.GetGlyph(c) == 0)
                return false;
        }
        return true;
    }

    [Theory]
    [InlineData("\u001F")]
    [InlineData(" ")]
    [InlineData("~")]
    [InlineData("\u007F")]
    [InlineData("\u009F")]
    [InlineData("\u00A0")]
    [InlineData("\u017F")]
    [InlineData("\u0180")]
    [InlineData("\u200F")]
    [InlineData("\u2010")]
    [InlineData("\u2027")]
    [InlineData("\u2028")]
    [InlineData("\u202F")]
    [InlineData("\u2030")]
    [InlineData("\u205E")]
    [InlineData("\u205F")]
    [InlineData("\u209F")]
    [InlineData("\u20A0")]
    [InlineData("\u20AC")]
    [InlineData("\u20C0")]
    [InlineData("\u20C1")]
    [InlineData("\uD83D\uDE00")] // a surrogate pair
    [InlineData("")]
    public void ThePlainPathTakesTheSameTextAsBefore(string border)
    {
        using var font = new SKFont(Primary(), 16);
        foreach (var text in new[] { border, "Ab" + border, border + "cd", "Ab" + border + "cd" + new string('x', 40) })
        {
            var paragraph = SkUiShaping.TryShapePlain(text, font, SkUiTextDirection.LeftToRight);
            Assert.Equal(WasPlain(text, font), paragraph is not null);
            Assert.Null(SkUiShaping.TryShapePlain(text, font, SkUiTextDirection.RightToLeft));
        }
    }

    [Fact]
    public void TextsInTurnsOfOtherFontsAndSpacingsAreLaidOutAsAlone()
    {
        const string text = "A text that is much too long for its line";
        using var _ = SkUiTestHelpers.UseBundledFont();
        SkUiCoreLabel[] Labels() =>
        [
            .. new (int Size, bool Bold, int Spacing)[] { (12, false, 0), (24, false, 0), (12, false, 5), (12, true, 2), (24, true, 5) }.Select(static of =>
                (SkUiCoreLabel)new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetFontSize(of.Size).SetCharacterSpacing(of.Spacing)
                    .SetFontAttributes(of.Bold ? FontAttributes.Bold : FontAttributes.None).SetLineBreakMode(LineBreakMode.TailTruncation).SetMaxLines(1))
        ];
        static Size Measure(SkUiCoreLabel label, string text, double width)
        {
            label.SetText(text);
            return label.Measure(width, double.PositiveInfinity);
        }

        // Each alone, after itself; then in turns: what one font or its ellipsis measures never serves another.
        var alone = Labels().Select(static label => { Measure(label, text + "!", 150); return Measure(label, text, 150); }).ToArray();
        Assert.Equal(alone.Length, alone.Distinct().Count());
        for (var round = 0; round < 2; round++)
            Assert.Equal(alone, Labels().Select(static label => Measure(label, text, 150)).ToArray());
        Assert.Equal(alone.Reverse(), Labels().Reverse().Select(static label => Measure(label, text, 150)).ToArray());
    }

    [Fact]
    public void FallbackGlyphsExtendTheLineButNotByTheirFontsLeading()
    {
        // ☆ comes from a fallback font (Hiragino Sans on macOS, whose leading is half its size): the line grows only by
        // the extent of its glyphs, so a button with "☆ Star" is as tall as its neighbours and its text stays centered.
        const string text = "☆ Star";
        if (!HasFontFor('☆')) return;
        var primary = Primary();
        var fonts = new Dictionary<SKTypeface, SKFont>();
        SKFont FontOf(SKTypeface face) => fonts.TryGetValue(face, out var f) ? f : fonts[face] = new SKFont(face, 16) { LinearMetrics = true };
        var paragraph = SkUiShaping.Shape(text, primary, 16, SkUiTextDirection.Auto, FontOf);
        if (paragraph.Runs.FirstOrDefault(run => !ReferenceEquals(run.Typeface, primary)) is not { } symbol) return;
        var primaryFont = FontOf(primary);
        var line = SkUiShaping.BuildLine(paragraph, 0, text.Length, primaryFont, FontOf);
        var fallback = FontOf(symbol.Typeface).Metrics;
        Assert.Equal(Math.Max(-primaryFont.Metrics.Ascent, -fallback.Ascent), line.Ascent, 3);
        Assert.Equal(Math.Max(primaryFont.Spacing + primaryFont.Metrics.Ascent, fallback.Descent), line.Height - line.Ascent, 3);
    }

    [Fact]
    public void BidiResolvesLevelsForMixedText()
    {
        const string text = "abc אבג def";
        var levels = SkUiBidi.ResolveLevels(text, SkUiBidi.BaseLevel(text, SkUiTextDirection.Auto));
        Assert.Equal(0, SkUiBidi.BaseLevel(text, SkUiTextDirection.Auto));
        Assert.Equal(new byte[] { 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0 }, levels);
    }

    [Fact]
    public void BidiFirstStrongRtlAndNumbersInsideRtl()
    {
        const string text = "סכום 123 ש\"ח";
        var baseLevel = SkUiBidi.BaseLevel(text, SkUiTextDirection.Auto);
        Assert.Equal(1, baseLevel);
        var levels = SkUiBidi.ResolveLevels(text, baseLevel);
        // European digits inside an RTL paragraph resolve to level 2 (left-to-right number in RTL text).
        Assert.Equal(2, levels[text.IndexOf('1')]);
        Assert.Equal(1, levels[0]);
    }

    [Fact]
    public void BidiArabicIndicDigitsAreArabicNumbers()
    {
        const string text = "عدد ١٢٣";
        var levels = SkUiBidi.ResolveLevels(text, 1);
        Assert.Equal(2, levels[text.IndexOf('١')]);
    }

    [Fact]
    public void VisualOrderReversesRtlRunsAndKeepsNestedLtr()
    {
        // Logical: [L=0][R=1][EN=2][R=1][L=0] → display: 0, 3, 2, 1, 4
        Assert.Equal(new[] { 0, 3, 2, 1, 4 }, SkUiBidi.VisualOrder(new byte[] { 0, 1, 2, 1, 0 }));
        Assert.Equal(new[] { 2, 1, 0 }, SkUiBidi.VisualOrder(new byte[] { 1, 1, 1 }));
        Assert.Equal(new[] { 0, 1, 2 }, SkUiBidi.VisualOrder(new byte[] { 0, 0, 0 }));
    }

    [Fact]
    public void ArabicShapesWithJoiningAndLamAlefLigature()
    {
        if (!HasFontFor('ل')) return;
        var ligature = Shape("لا").Runs.SelectMany(run => run.Glyphs).ToArray();
        var isolated = Shape("ل").Runs.Concat(Shape("ا").Runs).SelectMany(run => run.Glyphs).ToArray();
        // Lam + Alef are replaced by the lam-alef ligature: one glyph in most fonts (Arial, Tahoma), two dedicated
        // lam-alef glyphs in Segoe UI (the Windows fallback). Either way, not the isolated lam and alef.
        Assert.InRange(ligature.Length, 1, 2);
        Assert.Empty(ligature.Intersect(isolated));
        var word = Shape(Arabic);
        Assert.All(word.Runs, run => Assert.Equal(1, run.Level % 2));
        Assert.NotSame(Primary(), word.Runs[0].Typeface);
    }

    [Fact]
    public void DevanagariReordersVowelSign()
    {
        if (!HasFontFor('क')) return;
        // कि: the i-matra (U+093F) is drawn before the consonant; HarfBuzz reorders it (clusters not monotonic in visual order).
        var paragraph = Shape("कि");
        var run = Assert.Single(paragraph.Runs);
        Assert.True(run.Glyphs.Length >= 2);
        // The reordered pre-base matra shares the syllable's cluster, so all advance lands on the first code unit.
        Assert.All(run.Clusters, cluster => Assert.Equal(0u, cluster));
        Assert.Equal(paragraph.Width, paragraph.Advances.Sum(), 2);
    }

    [Fact]
    public void EmojiFallsBackToAnotherTypefaceWithoutSplittingModifiers()
    {
        if (!HasFontFor(0x1F44D)) return;
        var paragraph = Shape("ok 👍🏽 ok");
        Assert.Contains(paragraph.Runs, run => !ReferenceEquals(run.Typeface, paragraph.Runs[0].Typeface));
        var emojiRun = paragraph.Runs.First(run => paragraph.Text.Substring(run.Start, run.Length).Contains("👍"));
        Assert.Contains("🏽", paragraph.Text.Substring(emojiRun.Start, emojiRun.Length), StringComparison.Ordinal);
    }

    [Fact]
    public void AdvancesSumToShapedWidth()
    {
        var paragraph = Shape("Hello, shaped world!");
        Assert.Equal(paragraph.Width, paragraph.Advances.Sum(), 2);
        using var font = new SKFont(Primary(), 16) { LinearMetrics = true };
        // HarfBuzz uses unhinted advances, as Skia does with linear metrics (hinted FreeType advances would differ).
        Assert.InRange(paragraph.Width - font.MeasureText(paragraph.Text), -0.5, 0.5);
    }

    [Fact]
    public void RtlLabelStartAlignsRightAndLtrLeft()
    {
        if (!HasFontFor('ש')) return;
        Assert.True(InkCenterX(Hebrew) > 100, "RTL Start alignment should hug the right edge");
        Assert.True(InkCenterX("Hello") < 100, "LTR Start alignment should hug the left edge");
    }

    [Fact]
    public void ExplicitRightToLeftFlowDirectionRightAlignsLatinText()
    {
        Assert.True(InkCenterX("Hello", FlowDirection.RightToLeft) > 100);
        Assert.True(InkCenterX("Hello", FlowDirection.RightToLeft, SkUiTextRendering.Simple) > 100, "Simple rendering keeps RTL Start alignment");
        Assert.True(InkCenterX("Hello", FlowDirection.LeftToRight, SkUiTextRendering.Simple) < 100);
    }

    [Fact]
    public void RtlTextWrapsAndEveryLineFits()
    {
        if (!HasFontFor('م')) return;
        var label = new SkUiLabel { Text = string.Join(' ', Enumerable.Repeat(Arabic, 6)) };
        var size = ((IView)label).Measure(120, double.PositiveInfinity);
        Assert.True(size.Width <= 120.5);
        Assert.True(size.Height > label.FontSize * 2);
    }

    [Fact]
    public void RtlTailTruncationRemovesLogicalEnd()
    {
        if (!HasFontFor('ש')) return;
        var layout = new SkUiTextLayout();
        var full = layout.Measure(Hebrew, new SkUiTextStyle(Primary(), 16, LineBreakMode.NoWrap), default, double.PositiveInfinity);
        var truncated = new SkUiTextLayout().Measure(Hebrew, new SkUiTextStyle(Primary(), 16, LineBreakMode.TailTruncation), default, full.Width / 2);
        Assert.True(truncated.Width <= full.Width / 2 + 0.5);
        Assert.True(truncated.Width > 0);
    }

    [Fact]
    public void CjkWrapsBetweenIdeographsWithoutSpaces()
    {
        if (!HasFontFor('漢')) return;
        var layout = new SkUiTextLayout();
        var size = layout.Measure("漢字漢字漢字漢字漢字漢字漢字漢字", new SkUiTextStyle(Primary(), 16), default, 60);
        Assert.True(size.Width <= 60.5, $"width {size.Width}");
        Assert.True(size.Height > 16 * 2);
    }

    [Fact]
    public void CustomLineBreakerLinesAreShaped()
    {
        var layout = new SkUiTextLayout();
        SkUiTextLineBreaker halves = context => [context.Text[..(context.Text.Length / 2)], context.Text[(context.Text.Length / 2)..]];
        using var font = new SKFont(Primary(), 16) { LinearMetrics = true };
        var size = layout.Measure("abcdef", new SkUiTextStyle(Primary(), 16, LineBreaker: halves), default, 500);
        Assert.Equal(font.Spacing * 2, (float)size.Height, 1);
        Assert.Equal(font.MeasureText("abc"), (float)size.Width, 1);
    }

    private static double InkCenterX(string text, FlowDirection flow = FlowDirection.MatchParent, SkUiTextRendering rendering = SkUiTextRendering.Default)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var label = new SkUiLabel { Text = text, FlowDirection = flow, TextColor = Colors.Black, FontFamily = SkUiTestHelpers.BundledFontFamily, TextRendering = rendering };
        SkUiTestHelpers.Arrange(label, 200, 40);
        using var bitmap = new SKBitmap(200, 40);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            label.Paint(canvas);
        }
        double sum = 0, count = 0;
        for (var y = 0; y < 40; y++)
            for (var x = 0; x < 200; x++)
                if (bitmap.GetPixel(x, y).Red < 128) { sum += x; count++; }
        Assert.True(count > 0, "text drew no ink");
        return sum / count;
    }
}
