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

    /// <summary>The image inside the padding, clipped to the rounded bounds (the image draws itself in its <c>ImageColor</c>).</summary>
    public static void PaintContent(SKCanvas canvas, IImage image, float width, float height, Thickness padding, ref SkUiChromeState chrome)
    {
        var area = new SKRect((float)padding.Left, (float)padding.Top, width - (float)padding.Right, height - (float)padding.Bottom);
        if (area.Width <= 0 || area.Height <= 0)
            return;
        var saveCount = chrome.ClipToRadii(canvas, width, height, chrome.Radii);
        image.Paint(canvas, area);
        SkUiChromeState.EndClip(canvas, saveCount);
    }

    /// <summary>
    /// Starts drawing an image in <paramref name="color"/> (an image's or a button's <c>ImageColor</c>): a layer whose paint
    /// has an <see cref="SKBlendMode.SrcIn"/> color filter, so every drawn pixel takes the color and keeps its alpha. Applied
    /// when drawn, not when decoded: changing the color records again and never loads the image again. The layer covers
    /// <paramref name="bounds"/> when given (what the image is drawn into), else the clip. Returns the count for
    /// <see cref="EndImageColor"/>; -1 (nothing to end) without a color.
    /// </summary>
    public static int BeginImageColor(SKCanvas canvas, Color? color, SKRect? bounds = null)
    {
        if (color is null)
            return -1;
        using var paint = SkUiScratchPaint.Rent();
        paint.Paint.ColorFilter = Filter(SkUiToggleDrawing.ToSkColor(color));
        return bounds is { } rect ? canvas.SaveLayer(rect, paint.Paint) : canvas.SaveLayer(paint.Paint);
    }

    // The last color's filter, per recording thread: a theme switch draws many images in one color, and making a native
    // filter per image costs more than the rest of recording one. A recorded layer's paint holds its own reference to the
    // filter, so the one replaced can go at once.
    [ThreadStatic] private static SKColorFilter? _lastFilter;
    [ThreadStatic] private static SKColor _lastFilterColor;

    private static SKColorFilter Filter(SKColor color)
    {
        if (_lastFilter is { } filter && _lastFilterColor == color) // exact: a cache key
            return filter;
        _lastFilter?.Dispose();
        _lastFilterColor = color;
        return _lastFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn);
    }

    /// <summary>Ends <see cref="BeginImageColor"/>.</summary>
    public static void EndImageColor(SKCanvas canvas, int saveCount)
    {
        if (saveCount >= 0)
            canvas.RestoreToCount(saveCount);
    }

    /// <summary>Press / disabled feedback over the whole button, then the border on top.</summary>
    public static void PaintOverlay(SKCanvas canvas, float width, float height, in SkUiChromeState chrome, SkUiPressVisual press, SKColor? pressColor, bool isEnabled)
    {
        SkUiLook.Current.DrawPressOverlay(canvas, new SkUiPressOverlayPaint(new SKRect(0, 0, width, height), chrome.Radii, press, isEnabled) { PressColor = pressColor });
        chrome.DrawBorder(canvas, width, height, chrome.Radii);
    }
}
