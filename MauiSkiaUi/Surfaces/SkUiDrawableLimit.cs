namespace MauiSkiaUi.Surfaces;

/// <summary>
/// Keeps a GPU surface's backing store within the largest texture the GPU allocates (#155). A drawn view taller or wider than
/// that (one that is as tall as its content inside a MAUI <c>ScrollView</c>) gets a backing store at a lower scale: the root
/// fills it as it fills any surface, and the platform layer stretches it over the view, so the content is softer but whole.
/// </summary>
internal static class SkUiDrawableLimit
{
    /// <summary>The backing store's pixels.</summary>
    /// <param name="Width">Pixels across, at most the limit.</param>
    /// <param name="Height">Pixels down, at most the limit.</param>
    /// <param name="Reduced">Whether the view's size at its scale was past the limit, so the pixels are fewer than the scale gives.</param>
    internal readonly record struct Pixels(int Width, int Height, bool Reduced);

    /// <summary>
    /// The pixels for a view of <paramref name="width"/> × <paramref name="height"/> DIPs at <paramref name="scale"/> pixels per
    /// DIP with no side past <paramref name="max"/>: at that scale when it fits, else at the one lower scale that fits both sides.
    /// </summary>
    internal static Pixels Fit(double width, double height, double scale, int max)
    {
        var pixelWidth = Math.Max(1, Math.Round(width * scale));
        var pixelHeight = Math.Max(1, Math.Round(height * scale));
        if (pixelWidth <= max && pixelHeight <= max)
            return new Pixels((int)pixelWidth, (int)pixelHeight, false);
        var factor = Math.Min(max / pixelWidth, max / pixelHeight);
        return new Pixels((int)Math.Clamp(Math.Round(pixelWidth * factor), 1, max), (int)Math.Clamp(Math.Round(pixelHeight * factor), 1, max), true);
    }
}
