using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Backdrop blur (<see cref="SkUiView.BackdropBlurRadius"/>, <see cref="SkUiCoreNode.BackdropBlurRadius"/>): black and white stripes
/// scroll under a bar; blurred, they turn grey. Headless canvases are raster, so most tests let the compositor blur on raster as a GPU
/// canvas does (<see cref="Rendering.SkUiCompositor.BackdropBlursOnRaster"/>). In the global-state collection: a test overrides
/// <see cref="SkUiTransparency.ReduceTransparency"/>, which every drawn backdrop reads.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class BackdropBlurTests
{
    private const int Width = 60;
    private const int Height = 200;
    private const int BarHeight = 40;
    private const int Stripe = 4;

    private static SkUiVerticalStackLayout Stripes(int count = 200)
    {
        var stripes = new SkUiVerticalStackLayout();
        for (var index = 0; index < count; index++)
            stripes.Children.Add(new SkUiBox { HeightRequest = Stripe, Color = index % 2 == 0 ? Colors.Black : Colors.White });
        return stripes;
    }

    private static (SkUiGrid Root, SkUiScrollView Scroller) Scene(SkUiView bar)
    {
        var scroller = new SkUiScrollView { Content = Stripes() };
        bar.HeightRequest = BarHeight;
        bar.VerticalOptions = LayoutOptions.Start;
        return (new SkUiGrid { Children = { scroller, bar } }, scroller);
    }

    private static SkUiTestSurface Surface(SkUiView root, bool blursOnRaster = true, int density = 1)
    {
        var surface = new SkUiTestSurface(root, Width, Height, density);
        surface.Renderer.Compositor.BackdropBlursOnRaster = blursOnRaster;
        return surface;
    }

    private static byte[] Column(SKBitmap bitmap, int x, int from, int count) =>
        [.. Enumerable.Range(from, count).Select(y => bitmap.GetPixel(x, y).Red)];

    private static void AssertSharp(byte[] values)
    {
        Assert.Contains((byte)0, values);
        Assert.Contains((byte)255, values);
    }

    [Fact]
    public void The_bar_shows_the_content_behind_it_blurred()
    {
        var (root, _) = Scene(new SkUiBox().SetBackdropBlurRadius(10));
        using var surface = Surface(root);
        var bitmap = surface.Frame();
        foreach (var value in Column(bitmap, Width / 2, 5, BarHeight - 10))
            Assert.InRange(value, 70, 185);
        AssertSharp(Column(bitmap, Width / 2, BarHeight + 10, 2 * Stripe));
    }

    [Fact]
    public void The_tint_is_drawn_over_the_blur_not_instead_of_it()
    {
        var (root, _) = Scene(new SkUiBox().SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f)));
        using var surface = Surface(root);
        var pixel = surface.Frame().GetPixel(Width / 2, BarHeight / 2);
        // Grey from the stripes, lightened by 30 % white: not the tint alone (which would be white over nothing) nor the bare blur.
        Assert.InRange(pixel.Red, 150, 215);
        Assert.Equal(pixel.Red, pixel.Blue);
    }

    [Fact]
    public void Scrolling_under_the_bar_records_nothing_and_the_blur_follows()
    {
        var (root, scroller) = Scene(new SkUiBox().SetBackdropBlurRadius(10));
        using var surface = Surface(root);
        surface.Frame(0);
        var recorded = surface.RecordedPictures;
        using var before = surface.Frame(1).Copy();
        scroller.AnimateScrollTo(0, 2 * Stripe + Stripe / 2, TimeSpan.FromMilliseconds(1000));
        for (var frame = 1; frame <= 60; frame++)
            surface.Frame(1 + frame * 1000.0 / 60);
        Assert.Equal(recorded, surface.RecordedPictures);
        var after = surface.Frame(1100);
        Assert.Contains(Enumerable.Range(5, BarHeight - 10), y => after.GetPixel(Width / 2, y) != before.GetPixel(Width / 2, y));
    }

    [Fact]
    public void Changing_the_radius_or_turning_it_off_records_nothing()
    {
        var bar = new SkUiBox().SetBackdropBlurRadius(10);
        var (root, _) = Scene(bar);
        using var surface = Surface(root);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        bar.BackdropBlurRadius = 20;
        foreach (var value in Column(surface.Frame(16), Width / 2, 5, BarHeight - 10))
            Assert.InRange(value, 70, 185);
        bar.BackdropBlurRadius = 0;
        var bitmap = surface.Frame(32);
        Assert.Equal(recorded, surface.RecordedPictures);
        AssertSharp(Column(bitmap, Width / 2, 5, 2 * Stripe));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_bar_on_the_surface_overlay_blurs_the_scrolled_content(int density)
    {
        var scroller = new SkUiScrollView { Background = Colors.Green, Content = Stripes(100) };
        using var surface = Surface(scroller, density: density);
        surface.Frame();
        var bar = new SkUiBox { HeightRequest = BarHeight, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
        bar.SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f));
        scroller.SurfaceOverlay.Add(bar);
        var bitmap = surface.Frame(16);
        var pixel = bitmap.GetPixel(30 * density, 20 * density);
        Assert.InRange(pixel.Red, 110, 215);
        Assert.Equal(pixel.Red, pixel.Blue);
        AssertSharp(Column(bitmap, 30 * density, 50 * density, 10 * density));
    }

    [Fact]
    public void A_canvas_that_does_not_blur_draws_the_fallback_fill()
    {
        // A raster canvas is a software surface: no blur, the tint raised to 90 % instead, so the stripes hardly show through.
        var (root, _) = Scene(new SkUiBox().SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f)));
        using var surface = Surface(root, blursOnRaster: false);
        var values = Column(surface.Frame(), Width / 2, 5, BarHeight - 10);
        foreach (var value in values)
            Assert.InRange(value, 225, 255);
        Assert.Contains(values, value => value < 235); // a black stripe at 10 %: not a blur, which would be even
    }

    [Fact]
    public void The_fallback_without_a_tint_is_the_schemes_background()
    {
        var (root, _) = Scene(new SkUiBox().SetBackdropBlurRadius(10));
        using var surface = Surface(root, blursOnRaster: false);
        var expected = SkUiColorScheme.Current.DefaultBackground;
        var pixel = surface.Frame().GetPixel(Width / 2, 6); // over a white stripe: the background at 90 % over white
        Assert.InRange(pixel.Red, (int)(255 * (0.9 * expected.Red + 0.1)) - 3, (int)(255 * (0.9 * expected.Red + 0.1)) + 3);
    }

    [Fact]
    public void Reduced_transparency_draws_the_fallback_where_the_canvas_could_blur()
    {
        SkUiTransparency.ReduceTransparency = true;
        try
        {
            var (root, _) = Scene(new SkUiBox().SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f)));
            using var surface = Surface(root);
            foreach (var value in Column(surface.Frame(), Width / 2, 5, BarHeight - 10))
                Assert.InRange(value, 225, 255);
        }
        finally
        {
            SkUiTransparency.ReduceTransparency = null;
        }
    }

    [Fact]
    public void A_snapshot_draws_the_fallback_fill()
    {
        var bar = new SkUiBox().SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f));
        var (root, _) = Scene(bar);
        SkUiTestHelpers.Arrange(root, Width, Height);
        using var bitmap = new SKBitmap(Width, Height);
        using (var canvas = new SKCanvas(bitmap))
            Rendering.SkUiImmediatePainter.Paint(root, canvas, applyOffset: false);
        foreach (var value in Column(bitmap, Width / 2, 5, BarHeight - 10))
            Assert.InRange(value, 225, 255);
    }

    [Fact]
    public void Rounded_corners_clip_the_blur()
    {
        var bar = new SkUiBorder { StrokeThickness = 0, CornerRadius = 20 };
        bar.SetBackdropBlurRadius(10);
        var (root, _) = Scene(bar);
        using var surface = Surface(root);
        var bitmap = surface.Frame();
        // The top-left corner is outside the rounded shape: the stripes stay sharp there; the middle is blurred.
        AssertSharp(Column(bitmap, 1, 0, 2 * Stripe));
        Assert.InRange(bitmap.GetPixel(Width / 2, BarHeight / 2).Red, 70, 185);
    }

    [Fact]
    public void A_translucent_view_still_blurs_what_is_behind_it()
    {
        var bar = new SkUiBox { Opacity = 0.5 };
        bar.SetBackdropBlurRadius(10);
        var (root, _) = Scene(bar);
        using var surface = Surface(root);
        // Half the blur over the sharp stripes: a black stripe is no longer black (inside the view's opacity layer the blur would
        // read that empty layer and leave the stripes as they are).
        foreach (var value in Column(surface.Frame(), Width / 2, 5, BarHeight - 10))
            Assert.InRange(value, 25, 230);
    }

    [Fact]
    public void A_translucent_view_fades_its_blur_tint_and_content_as_one_group()
    {
        // CSS backdrop-filter: the group (the blur with the tint over it) is faded onto the sharp backdrop once,
        // result = backdrop × (1 − opacity) + group × opacity. Fading the blur and the tint separately mixes the tint with an
        // already faded blur instead: with a half red tint at half opacity the green channel over a black stripe is then 0.375 × the
        // blur instead of 0.25 ×, about 16 levels off.
        const float Opacity = 0.5f;
        const int Tolerance = 3; // 8-bit rounding of two layers
        var bar = new SkUiBox();
        bar.SetBackdropBlurRadius(10).SetBackdropTint(Colors.Red.WithAlpha(0.5f));
        var (root, _) = Scene(bar);
        using var surface = Surface(root);
        var group = surface.Frame().Copy(); // opaque stripes blurred: at full opacity the frame is the group itself
        bar.Opacity = 0;
        var backdrop = surface.Frame(16).Copy();
        bar.Opacity = Opacity;
        var faded = surface.Frame(16);
        for (var y = 5; y < BarHeight - 5; y++)
        {
            var (b, g, actual) = (backdrop.GetPixel(Width / 2, y), group.GetPixel(Width / 2, y), faded.GetPixel(Width / 2, y));
            Assert.InRange(actual.Red, Expected(b.Red, g.Red) - Tolerance, Expected(b.Red, g.Red) + Tolerance);
            Assert.InRange(actual.Green, Expected(b.Green, g.Green) - Tolerance, Expected(b.Green, g.Green) + Tolerance);
        }
        group.Dispose();
        backdrop.Dispose();

        static int Expected(byte backdrop, byte group) => (int)Math.Round(backdrop * (1 - Opacity) + group * Opacity);
    }

    [Fact]
    public void A_translucent_view_keeps_the_blur_inside_its_rounded_shape()
    {
        // The faded group starts as the blurred backdrop on the view's whole bounds; outside its rounded corners that is cleared.
        var bar = new SkUiBorder { Opacity = 0.5, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 } };
        bar.SetBackdropBlurRadius(10).SetBackdropTint(Colors.Red);
        var (root, _) = Scene(bar);
        using var surface = Surface(root);
        var bitmap = surface.Frame();
        Assert.True(bitmap.GetPixel(Width / 2, BarHeight / 2).Red > 200); // inside: half red over the stripes
        var corner = bitmap.GetPixel(1, 1);
        Assert.Equal(corner.Red, corner.Green); // outside the corner: the sharp stripes only, no red, no blur
        Assert.True(corner.Red is 0 or 255, corner.ToString());
    }

    [Fact]
    public void A_core_node_blurs_what_is_behind_it()
    {
        var stripes = new SkUiCoreVerticalStackLayout();
        for (var index = 0; index < 100; index++)
            stripes.Add(new SkUiCoreBox().SetColor(index % 2 == 0 ? Colors.Black : Colors.White).SetHeight(Stripe));
        var bar = new SkUiCoreBox();
        bar.SetBackdropBlurRadius(10).SetHeight(BarHeight).SetVerticalAlignment(LayoutAlignment.Start);
        var root = new SkUiCoreHost().SetContent(new SkUiCoreGrid().Add(stripes).Add(bar));
        using var surface = Surface(root);
        var bitmap = surface.Frame();
        foreach (var value in Column(bitmap, Width / 2, 5, BarHeight - 10))
            Assert.InRange(value, 70, 185);
        AssertSharp(Column(bitmap, Width / 2, BarHeight + 10, 2 * Stripe));
        var recorded = surface.RecordedPictures;
        bar.SetBackdropTint(Colors.Red).SetBackdropBlurRadius(5);
        Assert.Equal(SKColors.Red, surface.Frame(16).GetPixel(Width / 2, BarHeight / 2));
        Assert.Equal(recorded, surface.RecordedPictures);
    }

    [Fact]
    public void A_tint_change_redraws_the_content_shadow_drawn_from_it()
    {
        // No opaque fill: the shadow is rasterized from the body, which the tint is part of.
        var bar = new SkUiBox
        {
            WidthRequest = Width, HeightRequest = BarHeight, VerticalOptions = LayoutOptions.Start,
            Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(0, 20), Radius = 0, Opacity = 1 },
        };
        bar.SetBackdropBlurRadius(10).SetBackdropTint(Colors.Black.WithAlpha(0.5f));
        using var surface = Surface(new SkUiGrid { BackgroundColor = Colors.White, Children = { bar } });
        for (var frame = 0; frame < 4; frame++)
            surface.Frame(16); // the shadow is rasterized once the subtree is still
        Assert.NotEqual(SKColors.White, surface.Frame(16).GetPixel(30, 50));
        bar.BackdropTint = null;
        SKColor shadow = default;
        for (var frame = 0; frame < 4; frame++)
            shadow = surface.Frame(16).GetPixel(30, 50);
        Assert.Equal(SKColors.White, shadow);
    }

    [Fact]
    public void A_commit_reuses_the_backdrop_style_while_its_values_stay_the_same()
    {
        var bar = new SkUiBox { HeightRequest = BarHeight, VerticalOptions = LayoutOptions.Start };
        Assert.Null(Props(bar).Backdrop); // no blur: nothing committed
        bar.SetBackdropBlurRadius(10).SetBackdropTint(Colors.White.WithAlpha(0.3f));
        var first = Props(bar).Backdrop;
        Assert.NotNull(first);
        bar.TranslationY = 4; // another prop: the same style object, nothing allocated for it
        Assert.Same(first, Props(bar).Backdrop);
        bar.SetBackdropBlurRadius(12);
        Assert.NotSame(first, Props(bar).Backdrop);
        Assert.True(Props(bar).Backdrop!.Sigma > first!.Sigma);

        var node = new SkUiCoreBox();
        node.SetBackdropBlurRadius(10);
        var core = Props(node).Backdrop;
        node.SetOpacity(0.8);
        Assert.Same(core, Props(node).Backdrop);
    }

    private static Rendering.SkUiRenderProps Props(Rendering.ISkUiRenderable node)
    {
        var props = Rendering.SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props;
    }

    [Fact]
    public void An_invalid_radius_is_refused_on_both_layers()
    {
        var view = new SkUiBox();
        Assert.Throws<ArgumentOutOfRangeException>(() => view.SetBackdropBlurRadius(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => view.SetBackdropBlurRadius(double.NaN));
        view.BackdropBlurRadius = 8;
        view.BackdropBlurRadius = -1; // ignored with a warning, as MAUI does
        Assert.Equal(8, view.BackdropBlurRadius);
        var node = new SkUiCoreBox();
        Assert.Throws<ArgumentOutOfRangeException>(() => node.SetBackdropBlurRadius(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => node.BackdropBlurRadius = double.PositiveInfinity);
        Assert.Equal(0, node.BackdropBlurRadius);
    }
}
