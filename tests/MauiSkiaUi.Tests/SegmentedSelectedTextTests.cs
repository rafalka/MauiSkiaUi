using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The selected segment's text on a <c>SelectionColor</c> of the app's own (1.22 device pass): white or near black, whichever reads on it,
/// where the look fills the segment with it; the look's color where it does not (a bar, a light tint), and the app's own always.
/// </summary>
public class SegmentedSelectedTextTests
{
    private static readonly SKColor NearBlack = new(0x1C, 0x1C, 0x1E);

    private static SKColor SelectedText(SkUiLook look, bool core, Color? selection, Color? selectedText = null)
    {
        SKColor? drawn = null;
        look.SegmentedPainter = (_, paint) => drawn = paint.SelectedText;
        SkUiView control = core
            ? new SkUiCoreHost().SetContent(new SkUiCoreSegmentedControl().SetSegments("Day", "Week").SetSelectedIndex(0)
                .SetSelectionColor(selection).SetSelectedTextColor(selectedText))
            : new SkUiSegmentedControl { SelectionColor = selection, SelectedTextColor = selectedText, SelectedIndex = 0 }.SetSegments("Day", "Week");
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = control, Look = look, ColorScheme = LightSkUiColorScheme.Instance }, 300, 60);
        surface.Frame(0);
        return drawn ?? throw new InvalidOperationException("The control was not drawn.");
    }

    private static DefaultSkUiLook Look(SkUiSegmentedStyle style) => new StyledLook(style);

    private sealed class StyledLook(SkUiSegmentedStyle style) : DefaultSkUiLook
    {
        public override SkUiSegmentedStyle SegmentedStyle => style;
    }

    [Theory]
    [InlineData(SkUiSegmentedStyle.Pill, false)]
    [InlineData(SkUiSegmentedStyle.Pill, true)]
    [InlineData(SkUiSegmentedStyle.Thumb, false)]
    [InlineData(SkUiSegmentedStyle.Thumb, true)]
    [InlineData(SkUiSegmentedStyle.Outlined, false)]
    [InlineData(SkUiSegmentedStyle.Tinted, true)]
    public void TextOnTheAppsOwnSelectionColorReadsOnIt(SkUiSegmentedStyle style, bool core)
    {
        Assert.Equal(SKColors.White, SelectedText(Look(style), core, Colors.DarkBlue));
        Assert.Equal(NearBlack, SelectedText(Look(style), core, Colors.Yellow));
    }

    [Fact]
    public void TheLooksTextColorStaysWhereTheColorIsNotUnderTheText()
    {
        var bar = Look(SkUiSegmentedStyle.Bar);
        Assert.Equal(SelectedText(bar, core: false, selection: null), SelectedText(bar, core: false, Colors.Yellow));
        var tinted = Look(SkUiSegmentedStyle.Tinted);
        Assert.Equal(SelectedText(tinted, core: false, selection: null), SelectedText(tinted, core: false, Colors.DarkBlue.WithAlpha(0.2f)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAppsOwnTextColorWinsAndTheLooksSelectionKeepsItsText(bool core)
    {
        var thumb = Look(SkUiSegmentedStyle.Thumb);
        Assert.Equal(SKColors.Red, SelectedText(thumb, core, Colors.Yellow, Colors.Red));
        Assert.Equal(SkUiShapePainter.ToSkColor(LightSkUiColorScheme.Instance.DefaultForeground), SelectedText(thumb, core, selection: null));
    }
}
