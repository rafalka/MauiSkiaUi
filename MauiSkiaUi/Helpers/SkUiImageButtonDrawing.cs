using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>Measure and drawing shared by the image buttons of both layers.</summary>
internal static class SkUiImageButtonDrawing
{
    /// <summary>The button's image painter (its <c>PaintImage</c>).</summary>
    internal interface IImage
    {
        void Paint(SKCanvas canvas, SKRect area);
    }

    /// <summary>The image's intrinsic size plus the padding.</summary>
    public static Size Measure(Size image, Thickness padding) =>
        new(image.Width + padding.HorizontalThickness, image.Height + padding.VerticalThickness);

    /// <summary>The space the image is drawn in: <paramref name="size"/> inside the padding.</summary>
    public static Size Inside(Size size, Thickness padding) =>
        new(Math.Max(0, size.Width - padding.HorizontalThickness), Math.Max(0, size.Height - padding.VerticalThickness));

    /// <summary>The image inside the padding, clipped to the rounded bounds, in <paramref name="imageColor"/> when set.</summary>
    public static void PaintContent(SKCanvas canvas, IImage image, float width, float height, Thickness padding, ref SkUiChromeState chrome, Color? imageColor)
    {
        var area = new SKRect((float)padding.Left, (float)padding.Top, width - (float)padding.Right, height - (float)padding.Bottom);
        if (area.Width <= 0 || area.Height <= 0)
            return;
        var saveCount = chrome.ClipToRadii(canvas, width, height, chrome.Radii);
        var tintCount = BeginImageColor(canvas, imageColor);
        image.Paint(canvas, area);
        EndImageColor(canvas, tintCount);
        SkUiChromeState.EndClip(canvas, saveCount);
    }

    /// <summary>
    /// Starts drawing a button's image in <paramref name="color"/> (its <c>ImageColor</c>): a layer whose paint has an
    /// <see cref="SKBlendMode.SrcIn"/> color filter, so every drawn pixel takes the color and keeps its alpha. Applied when
    /// drawn, not when decoded: changing the color records again and never loads the image again. Returns the count for
    /// <see cref="EndImageColor"/>; -1 (nothing to end) without a color.
    /// </summary>
    public static int BeginImageColor(SKCanvas canvas, Color? color)
    {
        if (color is null)
            return -1;
        // The recorder copies the paint, and the paint holds its own reference to the filter: both can go right away.
        using var filter = SKColorFilter.CreateBlendMode(SkUiToggleDrawing.ToSkColor(color), SKBlendMode.SrcIn);
        using var paint = SkUiScratchPaint.Rent();
        paint.Paint.ColorFilter = filter;
        return canvas.SaveLayer(paint.Paint);
    }

    /// <summary>Ends <see cref="BeginImageColor"/>.</summary>
    public static void EndImageColor(SKCanvas canvas, int saveCount)
    {
        if (saveCount >= 0)
            canvas.RestoreToCount(saveCount);
    }

    /// <summary>Press / disabled feedback over the whole button, then the border on top.</summary>
    public static void PaintOverlay(SKCanvas canvas, float width, float height, in SkUiChromeState chrome, SkUiPressVisual press, bool isEnabled)
    {
        SkUiLook.Current.DrawPressOverlay(canvas, new SkUiPressOverlayPaint(new SKRect(0, 0, width, height), chrome.Radii, press, isEnabled));
        chrome.DrawBorder(canvas, width, height, chrome.Radii);
    }
}
