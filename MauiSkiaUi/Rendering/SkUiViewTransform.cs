using SkiaSharp;

namespace MauiSkiaUi.Rendering;

/// <summary>
/// MAUI's render transform of a view on both layers: translation, scale and rotation about the anchor, then the 3D tilt
/// (<c>RotationX</c> / <c>RotationY</c>) in perspective, as MAUI's iOS and Mac Catalyst views apply theirs (a layer transform with
/// <c>M34 = -1/400</c>: the eye 400 points in front, scale and rotation first, then the turns about X and Y).
/// </summary>
/// <remarks>
/// A positive <c>RotationY</c> turns the right edge away, a positive <c>RotationX</c> the top edge, as on MAUI's native views. The
/// renderer's own <see cref="SkUiRenderProps.RotationX"/> turns the bottom edge away (a carousel's tilt), so a view's goes in negated.
/// The same matrix is drawn (<see cref="SkUiRenderProps.GetMatrix(float, float, float, float)"/> with <see cref="SkUiRenderProps.TiltsLast"/>) and inverted for
/// hit testing, so a tap lands on the tilted view where it is drawn.
/// </remarks>
internal static class SkUiViewTransform
{
    /// <summary>MAUI's eye distance on iOS and Mac Catalyst, in DIPs (at least the view's size is used, so its near edge stays in front of the eye).</summary>
    public const float CameraDistance = 400;

    /// <summary>A view's <c>RotationX</c> as the renderer's <see cref="SkUiRenderProps.RotationX"/> (opposite directions).</summary>
    public static float TiltX(double rotationX) => -(float)rotationX;

    /// <summary>Sets the tilt members of a view's render props.</summary>
    public static void SetTilt(ref SkUiRenderProps props, double rotationX, double rotationY)
    {
        props.RotationX = TiltX(rotationX);
        props.RotationY = (float)rotationY;
        props.CameraDistance = CameraDistance;
        props.TiltsLast = true;
    }

    /// <summary>The transform of a view of the given size, without its frame's offset (identity when it has none).</summary>
    public static SKMatrix Matrix(double width, double height, double anchorX, double anchorY, double translationX, double translationY,
        double rotation, double scaleX, double scaleY, double rotationX, double rotationY)
    {
        // Sentinels: the identity transform needs no matrix.
        if (translationX == 0 && translationY == 0 && rotation == 0 && scaleX == 1 && scaleY == 1 && rotationX == 0 && rotationY == 0)
            return SKMatrix.Identity;
        var props = SkUiRenderProps.Default;
        props.Width = (float)width;
        props.Height = (float)height;
        props.AnchorX = (float)anchorX;
        props.AnchorY = (float)anchorY;
        props.Rotation = (float)rotation;
        SetTilt(ref props, rotationX, rotationY);
        return props.GetMatrix((float)translationX, (float)translationY, (float)scaleX, (float)scaleY);
    }
}
