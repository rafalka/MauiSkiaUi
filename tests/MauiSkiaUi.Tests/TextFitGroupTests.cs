using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Labels that shrink to fit drawn at one size (1.21 T2, D10): <see cref="SkUiTextFitGroup"/> as <c>FitGroup</c> on both label
/// layers. Each label's ink is measured on the drawn surface, so the tests check what is drawn.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class TextFitGroupTests
{
    private const string Four = "0000";
    private const string Eight = "00000000";
    private const string Sixteen = "0000000000000000";

    /// <summary>Two pixels of ink: glyph edges round to whole pixels at each end.</summary>
    private const double InkTolerance = 2;

    private static float Advance()
    {
        using var typeface = SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "RobotoMono-Regular.ttf"));
        using var font = new SKFont(typeface, 16) { LinearMetrics = true };
        return font.MeasureText("0");
    }

    /// <summary>Eight advances and a little: eight digits fit at full size, sixteen shrink to half.</summary>
    private static double Width => Advance() * 8 + 1;

    private static SkUiLabel Label(string text, SkUiTextFitGroup? group) => new()
    {
        Text = text, FontFamily = SkUiTestHelpers.BundledFontFamily, LineBreakMode = LineBreakMode.TailTruncation, ShrinkToFit = true,
        MinimumFontScale = 0.2, WidthRequest = Width, HorizontalOptions = LayoutOptions.Start, FitGroup = group,
    };

    private static (SkUiTestSurface Surface, SkUiLabel[] Labels) Scene(SkUiTextFitGroup? group, params string[] texts)
    {
        var labels = texts.Select(text => Label(text, group)).ToArray();
        var stack = new SkUiVerticalStackLayout { Spacing = 4 };
        foreach (var label in labels)
            stack.Children.Add(label);
        var surface = new SkUiTestSurface(stack, 300, 200);
        surface.Frame(0);
        return (surface, labels);
    }

    /// <summary>The width of the ink drawn in <paramref name="bounds"/>: from the first to the last column with any.</summary>
    private static double Ink(SKBitmap bitmap, Rect bounds)
    {
        int first = -1, last = -1;
        for (var x = Math.Max(0, (int)bounds.Left); x < Math.Min(bitmap.Width, (int)Math.Ceiling(bounds.Right)); x++)
        {
            for (var y = Math.Max(0, (int)bounds.Top); y < Math.Min(bitmap.Height, (int)Math.Ceiling(bounds.Bottom)); y++)
            {
                if (bitmap.GetPixel(x, y).Alpha <= 40)
                    continue;
                if (first < 0)
                    first = x;
                last = x;
                break;
            }
        }
        return first < 0 ? 0 : last - first + 1;
    }

    private static double[] Inks(SkUiTestSurface surface, double time, IReadOnlyList<VisualElement> labels)
    {
        var bitmap = surface.Frame(time); // the surface's own: not disposed here
        return labels.Select(label => Ink(bitmap, label.Bounds)).ToArray();
    }

    [Fact]
    public void MembersDrawAtTheSmallestScaleAmongThem()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (alone, single) = Scene(null, Four, Eight, Sixteen);
        double[] own;
        using (alone)
            own = Inks(alone, 16, single);
        // Alone, the short ones keep their size and the long one shrinks to the width.
        Assert.True(own[2] < Width && own[2] > own[1] - InkTolerance, $"{own[2]} vs {own[1]}");

        var group = new SkUiTextFitGroup();
        var (surface, labels) = Scene(group, Four, Eight, Sixteen);
        using var __ = surface;
        var inks = Inks(surface, 16, labels);
        Assert.InRange(group.Scale, 0.45, 0.52);
        // Every member is drawn at the group's scale: the long one as alone, the others smaller by the same factor.
        Assert.Equal(own[2], inks[2], InkTolerance);
        Assert.Equal(own[0] * group.Scale, inks[0], InkTolerance);
        Assert.Equal(own[1] * group.Scale, inks[1], InkTolerance);
        // Measured sizes are each label's own: the group changes the drawing only.
        Assert.Equal(single[0].Height, labels[0].Height, 0.5);
    }

    [Fact]
    public void ATextChangeRescalesTheOthersInTheSameFrame()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var group = new SkUiTextFitGroup();
        var (surface, labels) = Scene(group, Four, Eight, Sixteen);
        using var __ = surface;
        var shrunk = Inks(surface, 16, labels);

        labels[2].Text = Eight; // now fits at full size: no member shrinks
        var full = Inks(surface, 32, labels);
        Assert.Equal(1, group.Scale);
        Assert.Equal(shrunk[0] * 2, full[0], InkTolerance * 2);
        Assert.Equal(full[1], full[2], InkTolerance);

        labels[0].Text = Sixteen; // one member shrinks again: the others follow in the frame it is drawn
        var again = Inks(surface, 48, labels);
        Assert.InRange(group.Scale, 0.45, 0.52);
        Assert.Equal(shrunk[1], again[1], InkTolerance);
        Assert.Equal(shrunk[1], again[2], InkTolerance);
    }

    [Fact]
    public void ALabelThatLeavesOrHidesNoLongerCounts()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var group = new SkUiTextFitGroup();
        var (surface, labels) = Scene(group, Four, Eight, Sixteen);
        using var __ = surface;
        var shrunk = Inks(surface, 16, labels);

        labels[2].FitGroup = null;
        var left = Inks(surface, 32, labels);
        Assert.Equal(1, group.Scale);
        Assert.Equal(shrunk[0] * 2, left[0], InkTolerance * 2);
        Assert.Equal(shrunk[2], left[2], InkTolerance); // still shrunk on its own

        labels[2].FitGroup = group;
        Assert.Equal(shrunk[0], Inks(surface, 48, labels)[0], InkTolerance);
        labels[2].IsVisible = false;
        Assert.Equal(shrunk[0] * 2, Inks(surface, 64, labels)[0], InkTolerance * 2);

        // A label that does not shrink neither counts nor follows.
        labels[2].IsVisible = true;
        labels[1].ShrinkToFit = false;
        var mixed = Inks(surface, 80, labels);
        Assert.Equal(shrunk[0], mixed[0], InkTolerance);
        Assert.Equal(shrunk[1] * 2, mixed[1], InkTolerance * 2);
    }

    [Fact]
    public void AMemberRemovedOrUnderAHiddenParentNoLongerCounts()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var group = new SkUiTextFitGroup();
        var shortLabel = Label(Four, group);
        var longLabel = Label(Sixteen, group);
        var parent = new SkUiVerticalStackLayout { Children = { longLabel } };
        var stack = new SkUiVerticalStackLayout { Spacing = 4, Children = { shortLabel, parent } };
        using var surface = new SkUiTestSurface(stack, 300, 200);
        var shrunk = Inks(surface, 0, [shortLabel])[0];
        Assert.InRange(group.Scale, 0.45, 0.52);

        parent.IsVisible = false; // the member's own IsVisible stays true
        var hidden = Inks(surface, 16, [shortLabel])[0];
        Assert.Equal(1, group.Scale);
        Assert.Equal(shrunk * 2, hidden, InkTolerance * 2);

        parent.IsVisible = true;
        Assert.Equal(shrunk, Inks(surface, 32, [shortLabel])[0], InkTolerance);
        parent.Children.Remove(longLabel); // keeps its last size, off the surface
        var removed = Inks(surface, 48, [shortLabel])[0];
        Assert.Equal(1, group.Scale);
        Assert.Equal(shrunk * 2, removed, InkTolerance * 2);
    }

    [Fact]
    public void AMembersNewSizeRescalesTheOthersInTheSameFrame()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var group = new SkUiTextFitGroup();
        var (surface, labels) = Scene(group, Four, Sixteen); // the short one records first
        using var __ = surface;
        var shrunk = Inks(surface, 16, labels);
        labels[1].WidthRequest = 280; // room for sixteen digits: no member shrinks
        var resized = Inks(surface, 32, labels);
        Assert.Equal(1, group.Scale);
        Assert.Equal(shrunk[0] * 2, resized[0], InkTolerance * 2);
    }

    [Fact]
    public void ACollectedLabelLeavesTheGroup()
    {
        var group = new SkUiTextFitGroup();
        Join(group);
        Join(group);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.Equal(0, group.Count);
        Assert.Equal(1, group.Scale);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Join(SkUiTextFitGroup group)
        {
            _ = new SkUiLabel { Text = Sixteen, ShrinkToFit = true, FitGroup = group };
            _ = new SkUiCoreLabel().SetText(Sixteen).SetShrinkToFit(true).SetFitGroup(group);
        }
    }

    [Fact]
    public void CoreLabelsShareTheGroupWithLabels()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var group = new SkUiTextFitGroup();
        var label = Label(Four, group);
        var core = new SkUiCoreLabel().SetText(Sixteen).SetFontFamily(SkUiTestHelpers.BundledFontFamily)
            .SetLineBreakMode(LineBreakMode.TailTruncation).SetShrinkToFit(true).SetMinimumFontScale(0.2).SetFitGroup(group);
        var host = new SkUiCoreHost { WidthRequest = Width, HorizontalOptions = LayoutOptions.Start }.SetContent(core);
        var stack = new SkUiVerticalStackLayout { Spacing = 4, Children = { label, host } };
        using var surface = new SkUiTestSurface(stack, 300, 200);
        var grouped = Inks(surface, 0, [label]);
        Assert.InRange(group.Scale, 0.45, 0.52);
        Assert.Same(group, core.FitGroup);

        core.SetText(Four); // the Core twin no longer shrinks: the label grows back in the same frame
        var alone = Inks(surface, 16, [label]);
        Assert.Equal(1, group.Scale);
        Assert.Equal(grouped[0] * 2, alone[0], InkTolerance * 2);
    }

    [Fact]
    public void TheTextThatFitsSamplesGroupedLabelsShareOneScale()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var page = new MauiSkiaUiSamples.Samples.Controls.TextThatFitsSample();
        var content = (SkUiView)page.SampleContent!;
        // Columbia, Eagle, Tranquility Base: each on its own, then in a group.
        var labels = content.GetVisualTreeDescendants().OfType<SkUiGrid>().SelectMany(grid => grid.Children.OfType<SkUiLabel>()).ToArray();
        Assert.Equal(6, labels.Length);
        foreach (var label in labels)
            label.FontFamily = SkUiTestHelpers.BundledFontFamily;
        // The sample's drawn column, narrowed as by its slider (the sample's own surface is a platform view: taken out of it).
        var host = content.GetVisualTreeDescendants().OfType<SkUiContentView>().Single();
        var column = (SkUiView)host.Content!;
        host.Content = null;
        using var surface = new SkUiTestSurface(column, 200, 900);
        surface.Frame(0);
        surface.Frame(16);

        var own = labels.Select(label => ((ISkUiTextFitMember)label).OwnFitScale()).ToArray();
        // Each on its own: "Eagle" shrinks least, "Tranquility Base" most.
        Assert.True(own[1] > own[2] + 0.2f, $"{own[1]} {own[2]}");
        Assert.True(own[0] > own[2], $"{own[0]} {own[2]}");
        // In the group all are drawn at the longest's scale.
        var group = labels[3].FitGroup!;
        Assert.Null(labels[0].FitGroup);
        Assert.All(labels[3..], label => Assert.Same(group, label.FitGroup));
        Assert.Equal(own[5], group.Scale, 3);
        Assert.True(group.Scale < own[4]);
    }
}
