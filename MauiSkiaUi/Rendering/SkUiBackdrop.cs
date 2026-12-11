using SkiaSharp;

namespace MauiSkiaUi.Rendering;

/// <summary>
/// A node's backdrop blur as committed in <see cref="SkUiRenderProps.Backdrop"/>: plain values, no native object.
/// </summary>
/// <param name="Sigma">Gaussian sigma of the blur, in local DIPs; 0 with transparency reduced (no blur).</param>
/// <param name="Tint">
/// Filled over the blurred backdrop, inside the shape, under the node's content; transparent = none. With transparency reduced it
/// is <paramref name="Fallback"/>.
/// </param>
/// <param name="Fallback">Filled instead of the blur and the tint where the blur is not drawn: software surfaces and snapshots.</param>
/// <param name="CornerRadii">The rounded shape the backdrop and its tint are clipped to (the node's press-effect corners), in DIPs.</param>
internal sealed record SkUiBackdropStyle(float Sigma, SKColor Tint, SKColor Fallback, CornerRadius CornerRadii);

/// <summary>
/// Backdrop blur (<see cref="SkUiView.BackdropBlurRadius"/>, <see cref="MauiSkiaUi.Core.SkUiCoreNode.BackdropBlurRadius"/>): the composite-time
/// props both layers fill, and the shape and colors the compositor and the immediate painter draw with.
/// </summary>
internal static class SkUiBackdrop
{
    /// <summary>The least opacity of the fallback fill, so content behind it does not show through as clutter.</summary>
    internal const float FallbackAlpha = 0.9f;

    /// <summary>
    /// Sets <see cref="SkUiRenderProps.Backdrop"/> from a view's or node's values: nothing without a radius; the fallback alone (as the
    /// tint, no blur) when transparency is reduced (<see cref="SkUiTransparency"/>); otherwise the blur, the tint and the fallback for
    /// surfaces that cannot blur. Reuses <paramref name="cache"/> (the view's last style) while the values stay the same, so a commit
    /// allocates nothing.
    /// </summary>
    internal static void Apply(ref SkUiRenderProps props, ref SkUiBackdropStyle? cache, double radius, Color? tint, CornerRadius cornerRadii,
        SkUiColorScheme scheme)
    {
        if (radius <= 0)
            return;
        var fallback = Fallback(tint, scheme);
        var reduced = SkUiTransparency.IsTransparencyReduced;
        var sigma = reduced ? 0 : SKMaskFilter.ConvertRadiusToSigma((float)radius);
        var fill = reduced ? fallback : tint is null ? SKColors.Transparent : ToSkColor(tint);
        // Exact: the cache is reused only for the same values.
        if (cache is null || cache.Sigma != sigma || cache.Tint != fill || cache.Fallback != fallback || cache.CornerRadii != cornerRadii)
            cache = new SkUiBackdropStyle(sigma, fill, fallback, cornerRadii);
        props.Backdrop = cache;
    }

    /// <summary>The tint at <see cref="FallbackAlpha"/> or more; without a tint, the scheme's default background.</summary>
    internal static SKColor Fallback(Color? tint, SkUiColorScheme scheme)
    {
        var color = tint ?? scheme.DefaultBackground;
        return ToSkColor(color.Alpha < FallbackAlpha ? color.WithAlpha(FallbackAlpha) : color);
    }

    /// <summary>What a canvas that does not blur fills inside the shape: the fallback while a blur is set, else the tint.</summary>
    internal static SKColor FillWithoutBlur(SkUiBackdropStyle style) => style.Sigma > 0 ? style.Fallback : style.Tint;

    /// <summary>
    /// Clips <paramref name="canvas"/> to the backdrop shape: <paramref name="bounds"/>, rounded by <see cref="SkUiBackdropStyle.CornerRadii"/>
    /// (with <see cref="SKClipOperation.Difference"/>, to what is outside it).
    /// </summary>
    internal static void ClipToShape(SKCanvas canvas, SKRect bounds, SkUiBackdropStyle style, SKRoundRect scratch, SKPoint[] radii,
        SKClipOperation operation = SKClipOperation.Intersect)
    {
        var corners = style.CornerRadii;
        if (corners.TopLeft <= 0 && corners.TopRight <= 0 && corners.BottomRight <= 0 && corners.BottomLeft <= 0)
        {
            canvas.ClipRect(bounds, operation);
            return;
        }
        radii[0] = new SKPoint((float)corners.TopLeft, (float)corners.TopLeft);
        radii[1] = new SKPoint((float)corners.TopRight, (float)corners.TopRight);
        radii[2] = new SKPoint((float)corners.BottomRight, (float)corners.BottomRight);
        radii[3] = new SKPoint((float)corners.BottomLeft, (float)corners.BottomLeft);
        scratch.SetRectRadii(bounds, radii);
        canvas.ClipRoundRect(scratch, operation, antialias: true);
    }

    /// <summary>Fills <paramref name="color"/> over what is drawn, inside the backdrop shape (not <see cref="SKCanvas.DrawColor(SKColor, SKBlendMode)"/>'s default <c>Src</c>, which would replace the blur).</summary>
    internal static void Fill(SKCanvas canvas, SKRect bounds, SkUiBackdropStyle style, SKColor color, SKRoundRect scratch, SKPoint[] radii)
    {
        var save = canvas.Save();
        ClipToShape(canvas, bounds, style, scratch, radii);
        canvas.DrawColor(color, SKBlendMode.SrcOver);
        canvas.RestoreToCount(save);
    }

    private static SKColor ToSkColor(Color color) => SkUiToggleDrawing.ToSkColor(color);
}
