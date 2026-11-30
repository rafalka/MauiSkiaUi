using MauiSkiaUi.Surfaces;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary><see cref="SkUiDrawableLimit"/> (#155): a GPU surface's pixels stay within the texture limit, at one lower scale.</summary>
public class DrawableLimitTests
{
    [Fact]
    public void AViewThatFitsKeepsItsScale()
    {
        Assert.Equal(new SkUiDrawableLimit.Pixels(1206, 2622, false), SkUiDrawableLimit.Fit(402, 874, 3, 16384));
        Assert.Equal(new SkUiDrawableLimit.Pixels(1, 1, false), SkUiDrawableLimit.Fit(0, 0, 3, 8192)); // never empty
        Assert.Equal(new SkUiDrawableLimit.Pixels(8192, 300, false), SkUiDrawableLimit.Fit(4096, 150, 2, 8192)); // exactly the limit
    }

    [Fact]
    public void AViewPastTheLimitIsDrawnAtTheScaleThatFitsBothSides()
    {
        // The issue's repro on a 3x phone in the Simulator (8192): 402 × 7474 pt.
        var pixels = SkUiDrawableLimit.Fit(402, 7474, 3, 8192);
        Assert.True(pixels.Reduced);
        Assert.Equal(8192, pixels.Height);
        Assert.Equal(Math.Round(1206 * 8192 / 22422.0), pixels.Width);
        // The root fills the surface at one scale both ways (within a pixel), as SkUiCompositor draws it.
        Assert.True(Math.Abs(pixels.Width - 402 * (pixels.Height / 7474.0)) <= 1);

        var wide = SkUiDrawableLimit.Fit(20000, 10000, 2, 16384);
        Assert.Equal(new SkUiDrawableLimit.Pixels(16384, 8192, true), wide);
        var thin = SkUiDrawableLimit.Fit(0.1, 1e7, 3, 16384);
        Assert.True(thin is { Width: 1, Height: 16384, Reduced: true });
    }
}
