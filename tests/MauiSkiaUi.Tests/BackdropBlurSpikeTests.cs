using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>SPIKE (1.21 B1): the hard-coded backdrop blur draws a blurred copy and records nothing while content scrolls.</summary>
public class BackdropBlurSpikeTests
{
    private const int Width = 60;
    private const int Height = 200;
    private const int BarHeight = 40;
    private const int Stripe = 4;

    private static (SkUiGrid Root, SkUiScrollView Scroller, SkUiBox Bar) Scene()
    {
        var stripes = new SkUiVerticalStackLayout();
        for (var index = 0; index < 200; index++)
            stripes.Children.Add(new SkUiBox { HeightRequest = Stripe, Color = index % 2 == 0 ? Colors.Black : Colors.White });
        var scroller = new SkUiScrollView { Content = stripes };
        var bar = new SkUiBox { HeightRequest = BarHeight, VerticalOptions = LayoutOptions.Start };
        bar.SetSpikeBackdrop(10, null);
        return (new SkUiGrid { Children = { scroller, bar } }, scroller, bar);
    }

    [Fact]
    public void The_bar_shows_the_content_behind_it_blurred()
    {
        var (root, _, _) = Scene();
        using var surface = new SkUiTestSurface(root, Width, Height);
        var bitmap = surface.Frame();
        // Under the bar the black and white stripes blur to grey; below it they stay sharp.
        for (var y = 5; y < BarHeight - 5; y++)
            Assert.InRange(bitmap.GetPixel(Width / 2, y).Red, 70, 185);
        var sharp = Enumerable.Range(BarHeight + 10, 2 * Stripe).Select(y => bitmap.GetPixel(Width / 2, y).Red).ToArray();
        Assert.Contains((byte)0, sharp);
        Assert.Contains((byte)255, sharp);
    }

    [Fact]
    public void A_tint_is_filled_over_the_blur()
    {
        var (root, _, bar) = Scene();
        bar.SetSpikeBackdrop(10, Colors.Red);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var pixel = surface.Frame().GetPixel(Width / 2, BarHeight / 2);
        Assert.Equal(SKColors.Red, pixel);
    }

    [Fact]
    public void Scrolling_under_the_bar_records_nothing()
    {
        var (root, scroller, _) = Scene();
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame(0);
        var recorded = surface.RecordedPictures;
        var before = surface.Frame(1).Copy();
        scroller.AnimateScrollTo(0, 2 * Stripe + Stripe / 2, TimeSpan.FromMilliseconds(1000));
        for (var frame = 1; frame <= 60; frame++)
            surface.Frame(1 + frame * 1000.0 / 60);
        Assert.Equal(recorded, surface.RecordedPictures);
        // The blur follows the content: half a stripe of scroll changes the blurred rows.
        var after = surface.Frame(1100);
        Assert.Contains(Enumerable.Range(5, BarHeight - 10), y => after.GetPixel(Width / 2, y) != before.GetPixel(Width / 2, y));
        before.Dispose();
    }

    [Fact]
    public void Turning_the_blur_off_draws_the_content_sharp_again()
    {
        var (root, _, bar) = Scene();
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        bar.SetSpikeBackdrop(0, null);
        var bitmap = surface.Frame(16);
        Assert.Equal(recorded, surface.RecordedPictures);
        var rows = Enumerable.Range(5, 2 * Stripe).Select(y => bitmap.GetPixel(Width / 2, y).Red).ToArray();
        Assert.Contains((byte)0, rows);
        Assert.Contains((byte)255, rows);
    }
}

/// <summary>SPIKE (1.21 B1): the stress page's setup, a scroller as the surface root with the bar on its surface overlay.</summary>
public class BackdropBlurSpikeOverlayTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(4, true)]
    [InlineData(1, false)]
    [InlineData(4, false)]
    public void A_bar_on_the_surface_overlay_blurs_the_scrolled_content(int density, bool overlay)
    {
        var stripes = new SkUiVerticalStackLayout();
        for (var index = 0; index < 100; index++)
            stripes.Children.Add(new SkUiBox { HeightRequest = 4, Color = index % 2 == 0 ? Colors.Black : Colors.White });
        var scroller = new SkUiScrollView { Background = Colors.Green, Content = stripes };
        var bar = new SkUiBox { HeightRequest = 40, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
        bar.SetSpikeBackdrop(10, Colors.White.WithAlpha(0.3f));
        SkUiView root = overlay ? scroller : new SkUiGrid { Children = { scroller, bar } };
        using var surface = new SkUiTestSurface(root, 60, 200, density);
        surface.Frame();
        if (overlay)
            scroller.SurfaceOverlay.Add(bar);
        var bitmap = surface.Frame(16);
        var pixel = bitmap.GetPixel(30 * density, 20 * density);
        // Grey from the blurred stripes, lightened by the 30 % white tint drawn over it (not replaced by it).
        Assert.InRange(pixel.Red, 110, 215);
        Assert.Equal(pixel.Red, pixel.Blue);
        // Below the bar: sharp stripes.
        var rows = Enumerable.Range(50 * density, 10 * density).Select(y => bitmap.GetPixel(30 * density, y).Red).ToArray();
        Assert.Contains((byte)0, rows);
    }
}
