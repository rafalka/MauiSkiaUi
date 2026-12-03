using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>How finely a rating's value is chosen and kept (1.20).</summary>
public enum SkUiRatingPrecision
{
    /// <summary>Whole items: 0, 1, 2, …</summary>
    Full,

    /// <summary>Half items: 0, 0.5, 1, …</summary>
    Half,

    /// <summary>Any value: a touch fills the item up to the touch, drawn as a partial fill.</summary>
    Exact
}

/// <summary>Value rules, hit mapping and drawing shared by <see cref="SkUiRating"/> and <see cref="Core.SkUiCoreRating"/>.</summary>
internal static class SkUiRatingMath
{
    /// <summary>The value a key or a screen reader steps by in <see cref="SkUiRatingPrecision.Exact"/> ratings.</summary>
    public const double ExactStep = 0.1;

    /// <summary>
    /// What screen readers read: <see cref="SkUiStrings.RatingValueFormat"/> ("3.5 of 5") with the value to four significant digits,
    /// so an exact value (2.37) is read as it is.
    /// </summary>
    public static string ValueText(double value, int maximum)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        return string.Format(culture, SkUiStrings.Current.RatingValueFormat, value.ToString("G4", culture), maximum);
    }

    /// <summary>One step of a key or a screen reader.</summary>
    public static double Step(SkUiRatingPrecision precision) => precision switch
    {
        SkUiRatingPrecision.Full => 1,
        SkUiRatingPrecision.Half => 0.5,
        _ => ExactStep
    };

    /// <summary><paramref name="value"/> between 0 and <paramref name="maximum"/>, on the precision's steps (halves away from zero).</summary>
    public static double Coerce(double value, int maximum, SkUiRatingPrecision precision)
    {
        if (double.IsNaN(value))
            return 0;
        var clamped = Math.Clamp(value, 0, Math.Max(0, maximum));
        return precision switch
        {
            SkUiRatingPrecision.Full => Math.Round(clamped, MidpointRounding.AwayFromZero),
            SkUiRatingPrecision.Half => Math.Round(clamped * 2, MidpointRounding.AwayFromZero) / 2,
            _ => clamped
        };
    }

    /// <summary>The intrinsic size: the items in a row, as tall as one.</summary>
    public static Size Measure(int maximum, double itemSize, double spacing) =>
        new(maximum <= 0 ? 0 : maximum * itemSize + (maximum - 1) * spacing, itemSize);

    /// <summary>Where item <paramref name="index"/> is drawn: from the start (the right in right to left), centered across.</summary>
    public static SKRect ItemBounds(int index, double width, double height, double itemSize, double spacing, bool rightToLeft)
    {
        var start = index * (itemSize + spacing);
        var left = rightToLeft ? width - start - itemSize : start;
        var top = (height - itemSize) / 2;
        return SKRect.Create((float)left, (float)top, (float)itemSize, (float)itemSize);
    }

    /// <summary>
    /// The value under a point at <paramref name="x"/> (the control's coordinates): the item under it counts whole
    /// (<see cref="SkUiRatingPrecision.Full"/>), by halves, or up to the point (<see cref="SkUiRatingPrecision.Exact"/>); a point in a
    /// gap counts the item before it whole. Right to left counts from the right.
    /// </summary>
    public static double ValueAt(double x, double width, int maximum, double itemSize, double spacing, bool rightToLeft, SkUiRatingPrecision precision)
    {
        if (maximum <= 0 || itemSize <= 0)
            return 0;
        var along = Math.Max(0, rightToLeft ? width - x : x);
        var pitch = itemSize + spacing;
        var index = (int)Math.Floor(along / pitch);
        if (index >= maximum)
            return maximum;
        var fraction = Math.Min(1, (along - index * pitch) / itemSize);
        var value = precision switch
        {
            SkUiRatingPrecision.Full => index + 1,
            SkUiRatingPrecision.Half => index + (fraction <= 0.5 ? 0.5 : 1),
            _ => index + fraction
        };
        return Coerce(value, maximum, precision);
    }

    /// <summary>
    /// The change of a key the control handles itself (the focus manager steps the arrows and Home / End): Page Up / Page Down a
    /// whole item; else 0.
    /// </summary>
    public static int PageDelta(in SkUiKeyEvent key) =>
        key.HasCommandModifier ? 0 : key.Key switch { SkUiKey.PageUp => 1, SkUiKey.PageDown => -1, _ => 0 };

    /// <summary>
    /// Draws the items through <see cref="SkUiLook.DrawRatingItem"/>, each filled by its part of <paramref name="value"/>, with
    /// <paramref name="shape"/> fitted into each item's square (<c>null</c>: the look's star).
    /// </summary>
    public static void Draw(SKCanvas canvas, double width, double height, double value, int maximum, double itemSize, double spacing,
        bool rightToLeft, SKColor filled, SKColor empty, bool enabled, PathF? shape)
    {
        if (maximum <= 0 || itemSize <= 0)
            return;
        var first = ItemBounds(0, width, height, itemSize, spacing, rightToLeft);
        using var fitted = shape is null ? null : Fit(shape, first);
        var look = SkUiLook.Current;
        for (var index = 0; index < maximum; index++)
        {
            var bounds = ItemBounds(index, width, height, itemSize, spacing, rightToLeft);
            var save = canvas.Save();
            // The first item's shape, moved: one fitted path for every item.
            canvas.Translate(bounds.Left - first.Left, 0);
            look.DrawRatingItem(canvas, new SkUiRatingItemPaint(first, (float)Math.Clamp(value - index, 0, 1), filled, empty, rightToLeft, enabled)
            {
                Shape = fitted
            });
            canvas.RestoreToCount(save);
        }
    }

    /// <summary><paramref name="shape"/> scaled uniformly into <paramref name="bounds"/> and centered (the caller disposes it).</summary>
    private static SKPath Fit(PathF shape, SKRect bounds)
    {
        var path = SkUiShapeGeometry.ToSkia(shape);
        var own = path.TightBounds;
        if (own.Width <= 0 || own.Height <= 0)
            return path;
        var scale = Math.Min(bounds.Width / own.Width, bounds.Height / own.Height);
        var matrix = SKMatrix.CreateTranslation(-own.MidX, -own.MidY)
            .PostConcat(SKMatrix.CreateScale(scale, scale))
            .PostConcat(SKMatrix.CreateTranslation(bounds.MidX, bounds.MidY));
        path.Transform(matrix);
        return path;
    }
}
