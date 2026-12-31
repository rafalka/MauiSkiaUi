using System.Collections.Concurrent;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// System text size on drawn text (P10 in docs/archive/ImplementationPlan-1.0.md): <c>FontAutoScalingEnabled</c> on labels, buttons, radio
/// button text, spans, HTML and font images, on both layers. In the global collection: the scale is process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class FontScalingTests : IDisposable
{
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();

    public void Dispose()
    {
        SkUiFontScaling.Factor = null;
        SkUiFontScaling.SystemScaleForTests = null;
        SkUiLook.Current.FontScale = 1;
        _font.Dispose();
    }

    private static Size Measure(IView view)
    {
        if (view is SkUiView drawn)
            Rendering.SkUiRenderInvalidation.MarkLookChanged(drawn);
        return view.Measure(double.PositiveInfinity, double.PositiveInfinity);
    }

    [Fact]
    public void TextFollowsTheScaleUnlessDisabled()
    {
        var label = new SkUiLabel { Text = "Scaled text", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var fixedLabel = new SkUiLabel { Text = "Scaled text", FontFamily = SkUiTestHelpers.BundledFontFamily, FontAutoScalingEnabled = false };
        var button = new SkUiButton { Text = "Button", FontFamily = SkUiTestHelpers.BundledFontFamily, Padding = 0, MinimumHeightRequest = 0 };
        var radio = new SkUiRadioButton { Content = "Radio", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var normal = (Label: Measure(label), Fixed: Measure(fixedLabel), Button: Measure(button), Radio: Measure(radio));

        SkUiFontScaling.Factor = 2;

        Assert.Equal(normal.Label.Width * 2, Measure(label).Width, 1);
        Assert.Equal(normal.Label.Height * 2, Measure(label).Height, 1);
        Assert.Equal(normal.Fixed, Measure(fixedLabel));
        Assert.Equal(normal.Button.Width * 2, Measure(button).Width, 1);
        Assert.True(Measure(radio).Width > normal.Radio.Width + 30);
    }

    [Fact]
    public void CoreLabelsFollowTheScale()
    {
        var label = new SkUiCoreLabel { Text = "Core text", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var normal = label.Measure(double.PositiveInfinity, double.PositiveInfinity);

        SkUiFontScaling.Factor = 1.5;
        label.InvalidateMeasure();
        Assert.Equal(normal.Width * 1.5, label.Measure(double.PositiveInfinity, double.PositiveInfinity).Width, 1);

        label.SetFontAutoScalingEnabled(false);
        Assert.Equal(normal, label.Measure(double.PositiveInfinity, double.PositiveInfinity));
    }

    [Fact]
    public void SpansCanOverrideTheLabelsAutoScaling()
    {
        SkUiLabel Drawn(bool labelScales, bool? spanScales)
        {
            var span = new Span { Text = "Fixed" };
            if (spanScales is { } value)
                span.FontAutoScalingEnabled = value;
            return new SkUiLabel
            {
                FontFamily = SkUiTestHelpers.BundledFontFamily, FontAutoScalingEnabled = labelScales,
                FormattedText = new FormattedString { Spans = { new Span { Text = "Label " }, span } }
            };
        }
        SkUiCoreLabel Core(bool labelScales, bool? spanScales) =>
            new SkUiCoreLabel().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetFontAutoScalingEnabled(labelScales)
                .SetSpans([new SkUiCoreSpan("Label "), new SkUiCoreSpan("Fixed").SetFontAutoScalingEnabled(spanScales)]);
        double Width(IView view) => Measure(view).Width;
        double CoreWidth(SkUiCoreLabel label) => label.Measure(double.PositiveInfinity, double.PositiveInfinity).Width;
        var first = Width(new SkUiLabel { Text = "Label ", FontFamily = SkUiTestHelpers.BundledFontFamily });
        var second = Width(new SkUiLabel { Text = "Fixed", FontFamily = SkUiTestHelpers.BundledFontFamily });

        SkUiFontScaling.Factor = 2;

        // As MAUI: the span's own setting when set, else the label's (whole DIPs: shaping joins the measured pieces).
        Assert.Equal(first * 2 + second, Width(Drawn(labelScales: true, spanScales: false)), 0);
        Assert.Equal(first + second * 2, Width(Drawn(labelScales: false, spanScales: true)), 0);
        Assert.Equal((first + second) * 2, Width(Drawn(labelScales: true, spanScales: null)), 0);
        Assert.Equal(first * 2 + second, CoreWidth(Core(labelScales: true, spanScales: false)), 0);
        Assert.Equal(first + second * 2, CoreWidth(Core(labelScales: false, spanScales: true)), 0);
        Assert.Equal((first + second) * 2, CoreWidth(Core(labelScales: true, spanScales: null)), 0);
    }

    [Fact]
    public void SpansAndHtmlAreRebuiltAtTheNewScale()
    {
        var spans = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily };
        spans.FormattedText = new FormattedString { Spans = { new Span { Text = "Small " }, new Span { Text = "Big", FontSize = 30 } } };
        var html = new SkUiLabel { Text = "<b>Bold</b> text", TextType = TextType.Html, FontFamily = SkUiTestHelpers.BundledFontFamily };
        var normal = (Spans: Measure(spans), Html: Measure(html));

        SkUiFontScaling.Factor = 2;

        Assert.Equal(normal.Spans.Width * 2, Measure(spans).Width, 1);
        Assert.Equal(normal.Html.Width * 2, Measure(html).Width, 1);
    }

    [Fact]
    public void FontImagesUseTheScaleAtCreation()
    {
        SkUiFontScaling.Factor = 2;

        var scaled = new SkUiFontImageSource("A", size: 20);
        var fixedSize = new SkUiFontImageSource("A", size: 20, fontAutoScalingEnabled: false);

        Assert.Equal(40, scaled.DrawnSize);
        Assert.Equal(20, fixedSize.DrawnSize);
        Assert.NotEqual(scaled.CacheKey, fixedSize.CacheKey);
        var maui = (SkUiFontImageSource)SkUiImageSource.FromMaui(new FontImageSource { Glyph = "A", Size = 20, FontAutoScalingEnabled = false })!;
        Assert.Equal(20, maui.DrawnSize);
    }

    [Fact]
    public void LookFontScalePrescalesAllText()
    {
        var auto = new SkUiLabel { Text = "Prescaled", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var fixedLabel = new SkUiLabel { Text = "Prescaled", FontFamily = SkUiTestHelpers.BundledFontFamily, FontAutoScalingEnabled = false };
        var core = new SkUiCoreLabel { Text = "Prescaled", FontFamily = SkUiTestHelpers.BundledFontFamily, FontAutoScalingEnabled = false };
        var spans = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily, FontAutoScalingEnabled = false };
        spans.FormattedText = new FormattedString { Spans = { new Span { Text = "Span " }, new Span { Text = "text", FontSize = 24 } } };
        var normal = (Auto: Measure(auto), Fixed: Measure(fixedLabel), Core: core.Measure(double.PositiveInfinity, double.PositiveInfinity), Spans: Measure(spans));

        // Every text, auto scaling or not.
        SkUiLook.Current.FontScale = 1.5;
        core.InvalidateMeasure();
        Assert.Equal(normal.Auto.Width * 1.5, Measure(auto).Width, 1);
        Assert.Equal(normal.Fixed.Width * 1.5, Measure(fixedLabel).Width, 1);
        Assert.Equal(normal.Core.Width * 1.5, core.Measure(double.PositiveInfinity, double.PositiveInfinity).Width, 1);
        Assert.Equal(normal.Spans.Width * 1.5, Measure(spans).Width, 1);
        Assert.Equal(30, new SkUiFontImageSource("A", size: 20, fontAutoScalingEnabled: false).DrawnSize);

        // Prescale × system scale for text that auto scales; the prescale alone otherwise.
        SkUiFontScaling.Factor = 2;
        Assert.Equal(normal.Auto.Width * 3, Measure(auto).Width, 1);
        Assert.Equal(normal.Fixed.Width * 1.5, Measure(fixedLabel).Width, 1);
        Assert.Equal(48, SkUiFontScaling.ScaleFontSize(16));
        Assert.Equal(24, SkUiFontScaling.ScaleFontSize(16, autoScalingEnabled: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiLook.Current.FontScale = 0);
    }

    [Fact]
    public void LookFontScaleChangesRaiseLookChanged()
    {
        var raised = 0;
        EventHandler handler = (_, _) => raised++;
        SkUiLook.CurrentChanged += handler;
        try
        {
            var version = SkUiFontScaling.Version;
            SkUiLook.Current.FontScale = 1.2;
            SkUiLook.Current.FontScale = 1.2;
            new DefaultSkUiLook().FontScale = 3; // not the current look: nothing to redraw
            Assert.Equal(1, raised);
            Assert.True(SkUiFontScaling.Version > version);
        }
        finally
        {
            SkUiLook.CurrentChanged -= handler;
        }
    }

    [Fact]
    public void ChangesAreRaised()
    {
        var raised = 0;
        EventHandler handler = (_, _) => raised++;
        SkUiFontScaling.Changed += handler;
        try
        {
            var version = SkUiFontScaling.Version;
            SkUiFontScaling.Factor = 1.25;
            SkUiFontScaling.Factor = 1.25;
            SkUiFontScaling.Factor = null;
            Assert.Equal(2, raised);
            Assert.Equal(version + 2, SkUiFontScaling.Version);
            Assert.Equal(16, SkUiFontScaling.ScaleFontSize(16)); // no system scale headless
            Assert.Throws<ArgumentOutOfRangeException>(() => SkUiFontScaling.Factor = 0);
        }
        finally
        {
            SkUiFontScaling.Changed -= handler;
        }
    }

    [Fact]
    public void SystemSizesAreCachedUntilAChange()
    {
        var scale = 1.5;
        var reads = 0;
        SkUiFontScaling.SystemScaleForTests = size =>
        {
            reads++;
            return size * scale;
        };

        Assert.Equal(24, SkUiFontScaling.ScaleFontSize(16));
        Assert.Equal(24, SkUiFontScaling.ScaleFontSize(16));
        Assert.Equal(1, reads);
        Assert.Equal(16, SkUiFontScaling.ScaleFontSize(16, autoScalingEnabled: false));

        scale = 2;
        SkUiFontScaling.SystemScaleForTests = SkUiFontScaling.SystemScaleForTests; // a change (as the system's): the cached sizes go
        Assert.Equal(32, SkUiFontScaling.ScaleFontSize(16));
        Assert.Equal(2, reads);
    }

    [Fact]
    public void NoSystemSizeIsNotCached()
    {
        // iOS / Mac Catalyst read the size on the main thread only: a null elsewhere must not stick for later calls.
        var available = false;
        SkUiFontScaling.SystemScaleForTests = size => available ? size * 2 : null;

        Assert.Equal(16, SkUiFontScaling.ScaleFontSize(16));
        available = true;
        Assert.Equal(32, SkUiFontScaling.ScaleFontSize(16));
    }

    [Fact]
    public void ASizeReadBeforeAChangeIsNotKeptAfterIt()
    {
        // The system size changes while a call is reading the old one: what that call stores must not outlive the change.
        var scale = 1.5;
        SkUiFontScaling.SystemScaleForTests = size =>
        {
            var read = size * scale;
            if (scale < 2)
            {
                scale = 2;
                SkUiFontScaling.SystemScaleForTests = SkUiFontScaling.SystemScaleForTests;
            }
            return read;
        };

        Assert.Equal(24, SkUiFontScaling.ScaleFontSize(16));
        Assert.Equal(32, SkUiFontScaling.ScaleFontSize(16));
    }

    [Fact]
    public async Task SizesAreReadFromManyThreadsWhileTheScaleChanges()
    {
        var scale = new[] { 1.25 };
        SkUiFontScaling.SystemScaleForTests = size => size * Volatile.Read(ref scale[0]);
        var sizes = Enumerable.Range(1, 64).Select(i => (double)i).ToArray();
        var wrong = new ConcurrentQueue<string>();
        using var readersStarted = new CountdownEvent(4);

        var writer = Task.Run(() =>
        {
            readersStarted.Wait(TimeSpan.FromSeconds(10));
            for (var i = 0; i < 2000; i++)
            {
                Volatile.Write(ref scale[0], i % 2 == 0 ? 2 : 1.25);
                SkUiFontScaling.SystemScaleForTests = SkUiFontScaling.SystemScaleForTests;
            }
            Volatile.Write(ref scale[0], 2);
            SkUiFontScaling.SystemScaleForTests = SkUiFontScaling.SystemScaleForTests;
        });
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            readersStarted.Signal();
            do
                foreach (var size in sizes)
                {
                    var scaled = SkUiFontScaling.ScaleFontSize(size); // the same product either way: exact
                    if (scaled != size * 1.25 && scaled != size * 2)
                        wrong.Enqueue($"{size} read as {scaled}");
                }
            while (!writer.IsCompleted);
        }));
        await Task.WhenAll([writer, .. readers]);

        Assert.Empty(wrong);
        // A size read at the old scale and stored after the last change would read back here.
        foreach (var size in sizes)
            Assert.Equal(size * 2, SkUiFontScaling.ScaleFontSize(size));
    }

    [Fact]
    public void ATabHeaderGrowsWithItsBadge()
    {
        // The badge grows from the header's end over the text: at a large text size it covered it (1.22 device pass).
        static double Width(string? badge, double factor)
        {
            SkUiFontScaling.Factor = factor;
            var tabs = new SkUiTabView { FontFamily = SkUiTestHelpers.BundledFontFamily, FontSize = 14, TabWidthMode = SkUiSegmentWidthMode.Content };
            tabs.AddTab(new SkUiTabItem("Media", new SkUiBox()) { BadgeText = badge });
            tabs.AddTab(new SkUiTabItem("Posts", new SkUiBox()));
            using var surface = new SkUiTestSurface(tabs, 100, 300); // too narrow: each header keeps its content width
            surface.Frame(0);
            return tabs.HeaderBounds(0).Width;
        }

        static double Badge(double factor)
        {
            SkUiFontScaling.Factor = factor;
            return new SkUiBadgeState { Text = "12" }.Measure(SkUiLook.Current).Width;
        }

        Assert.Equal(Width(null, 1), Width("12", 1));
        Assert.Equal(Width(null, 2.5), Width("", 2.5)); // a dot does not grow
        Assert.True(Badge(2.5) > Badge(1));
        Assert.Equal(Width(null, 2.5) + 2 * (Badge(2.5) - Badge(1)), Width("12", 2.5), 3);
    }
}
