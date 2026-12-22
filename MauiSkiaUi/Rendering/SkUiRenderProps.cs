using SkiaSharp;

namespace MauiSkiaUi.Rendering;

/// <summary>
/// Composite-time properties of one render node, in DIPs, relative to the parent's children space.
/// These are applied by the compositor without re-recording the node's pictures, so changing them
/// (offset, transform, opacity, scroll offset) is cheap and animatable on the render thread.
/// </summary>
internal record struct SkUiRenderProps
{
    public float X, Y, Width, Height;
    public float TranslationX, TranslationY, Rotation, ScaleX, ScaleY, AnchorX, AnchorY;
    public float Opacity;

    /// <summary>
    /// A factor on <see cref="Opacity"/> from the press fade (<see cref="SkUiPressFeedback.Fade"/>), 1 = none. Apart from
    /// <see cref="Opacity"/>, so the fade neither cancels nor is overwritten by an opacity animation.
    /// </summary>
    public float PressOpacity;

    /// <summary>
    /// A factor on <see cref="ScaleX"/> and <see cref="ScaleY"/> from the press scale (<c>PressedScale</c>), 1 = none, about the
    /// anchor like them. Apart from them, so a scale animation and the press neither cancel nor overwrite each other. Drawn
    /// only (<see cref="DrawnMatrix"/>): hit-testing keeps the unpressed size.
    /// </summary>
    public float PressScale;

    /// <summary>
    /// Turns the node about its vertical axis through the anchor, in perspective, in degrees (positive: its right edge goes
    /// away); 0 = none. Applied before <see cref="ScaleX"/> / <see cref="ScaleY"/> and <see cref="Rotation"/>.
    /// </summary>
    public float RotationY;

    /// <summary>Turns the node about its horizontal axis through the anchor, in perspective, in degrees (positive: its bottom edge goes away); 0 = none.</summary>
    public float RotationX;

    /// <summary>How far the eye is from the node for <see cref="RotationX"/> / <see cref="RotationY"/>, in DIPs (at least the node's size).</summary>
    public float CameraDistance;

    /// <summary>
    /// Whether the tilt (<see cref="RotationX"/> / <see cref="RotationY"/>) applies after the scale and <see cref="Rotation"/>, as MAUI
    /// turns views (<see cref="SkUiViewTransform"/>); <c>false</c>: before them (a carousel's item transforms).
    /// </summary>
    public bool TiltsLast;

    /// <summary>
    /// A transform of the node from an ancestor scroller's offset, evaluated on the render thread every frame (a carousel's
    /// item effect); <c>null</c> = none. The UI side writes the same placement (not the opacity) into the node's transform
    /// for hit-testing and immediate painting. Immutable once committed.
    /// </summary>
    public SkUiItemEffectLink? ItemEffect;

    /// <summary>
    /// Children are drawn back to front by the depth of their <see cref="ItemEffect"/> at the current scroll offset (a
    /// carousel whose effect overlaps items), instead of in their order.
    /// </summary>
    public bool SortsChildrenByDepth;
    public bool IsVisible;

    /// <summary>Clips the node's own content, children and overlay to its layout rectangle.</summary>
    public bool ClipToBounds;

    /// <summary>Translation applied to children only (scroll offset), subtracted from child positions.</summary>
    public float ChildrenOffsetX, ChildrenOffsetY;

    /// <summary>
    /// Scale applied to children only, about <see cref="ChildrenScaleOrigin"/>, after <see cref="ChildrenOffsetX"/> /
    /// <see cref="ChildrenOffsetY"/> (a scroller's stretch overscroll); 1 = none.
    /// </summary>
    public float ChildrenScaleX, ChildrenScaleY;

    /// <summary>Fixed point of <see cref="ChildrenScaleX"/> / <see cref="ChildrenScaleY"/>, in local coordinates.</summary>
    public SKPoint ChildrenScaleOrigin;

    /// <summary>
    /// The node is placed in its parent's local coordinates instead of the parent's children space: the parent's children
    /// offset, scale and clip (<see cref="ChildrenClipRect"/>, <see cref="ChildrenClipPath"/>) do not apply to it, only the
    /// parent's own clips (scroll bars, also in a gutter beside a scroller's viewport; pinned headers). Pinned children draw
    /// after (above) their unpinned siblings.
    /// </summary>
    public bool Pinned;

    /// <summary>
    /// Scroll-linked channels (<see cref="SkUiRenderLink"/>): translation, scale and opacity that follow a scroller's children
    /// offset on the render thread, on top of the node's own values; <c>null</c> = none. Immutable once committed (an
    /// unchanged set is the same array, so commits reuse it).
    /// </summary>
    public SkUiRenderLink[]? Links;

    /// <summary>
    /// What <see cref="Links"/> add at the UI side's offsets (written with them): <see cref="Matrix"/> and the UI side's
    /// readers (hit-testing, the immediate painter, semantics) include it; the compositor computes its own at the render
    /// thread's offsets and ignores this, except for a channel whose source is gone. Read only while <see cref="Links"/> is set.
    /// </summary>
    public SkUiRenderLinkValues LinkValues;

    /// <summary>Optional rectangular clip for children (local coordinates, before children offset); empty = none.</summary>
    public SKRect ChildrenClipRect;

    /// <summary>Optional shaped clip for children (e.g. rounded border). Treated as immutable once committed.</summary>
    public SKPath? ChildrenClipPath;

    /// <summary>Seconds per full revolution of the content picture about its center; 0 = static.</summary>
    public float ContentSpinPeriod;

    /// <summary>
    /// Seconds per loop of a horizontal content slide (marquee); 0 = static. The compositor shifts the content picture
    /// by <see cref="ContentSlideDistance"/> per period and draws a second copy one distance behind, so a picture one
    /// distance wide repeats seamlessly (indeterminate progress bars).
    /// </summary>
    public float ContentSlidePeriod;

    /// <summary>Horizontal DIPs the content moves per <see cref="ContentSlidePeriod"/> (negative = right to left).</summary>
    public float ContentSlideDistance;

    /// <summary>Clip for sliding content (e.g. rounded bar ends); <c>null</c> = the layout rectangle. Treated as immutable once committed.</summary>
    public SKPath? ContentClipPath;

    /// <summary>
    /// Ink overflow outside the layout rectangle (Left/Top/Right/Bottom as positive amounts), e.g. shadows (FR-20).
    /// Culling, recording cull rects and opacity layers use <see cref="VisualBounds"/>.
    /// </summary>
    public SKRect Overflow;

    /// <summary>
    /// Shaped clip of the whole node: its content, children and overlay (MAUI's <c>Clip</c>), local coordinates; <c>null</c>
    /// = none. Paint only: hit-testing keeps the layout rectangle. Treated as immutable once committed.
    /// </summary>
    public SKPath? ClipPath;

    /// <summary>Drop shadow drawn before the node, outside its clips (FR-20); <c>null</c> = none. Immutable once committed.</summary>
    public SkUiRenderShadow? Shadow;

    /// <summary>
    /// The children are drawn into a layer of their own, bounded to the layout rectangle, with <see cref="Drawable"/> over
    /// them: blend modes drawn after the children (a tint drawn source-in) act on the children only, not on what is under
    /// the node.
    /// </summary>
    public bool ChildrenLayer;

    /// <summary>
    /// What the compositor draws itself each time it draws the node, after its children (inside <see cref="ChildrenLayer"/>)
    /// and before its overlay; <c>null</c> = none. An animated one is drawn from the render clock, with nothing recorded
    /// per frame, and requests frames only while it is drawn. Immutable and owned by the compositor once committed.
    /// </summary>
    public SkUiRenderDrawable? Drawable;

    /// <summary>
    /// The node's own coordinates are the space the drawables of its descendants are positioned in
    /// (<see cref="SkUiRenderDrawContext.Space"/>): one effect across many nodes (a wave crossing every bone of a skeleton)
    /// follows the node wherever it moves, scrolls or animates.
    /// </summary>
    public bool DrawableSpace;

    /// <summary>
    /// Where the node's adornment (<see cref="ISkUiRenderable.RecordAdornment"/>: a badge) draws, in local DIPs; empty = none.
    /// Apart from <see cref="Overflow"/> (what the content draws outside the layout rectangle), so an adornment that grows
    /// re-records only itself. <see cref="VisualBounds"/> includes it, and an adorned node's opacity layer takes
    /// <see cref="InkBounds"/>, not the layout rectangle.
    /// </summary>
    public SKRect AdornmentBounds;

    /// <summary>
    /// The scale the adornment is drawn with while it appears, disappears or bumps; <c>null</c> = its own size. Read from the
    /// render clock, so nothing is recorded per frame. <see cref="VisualBounds"/> leaves room for it.
    /// </summary>
    public SkUiRenderAdornmentMotion? AdornmentMotion;

    /// <summary>
    /// The node's backdrop blur (<c>BackdropBlurRadius</c>, <c>BackdropTint</c>): null for nodes without one, so the props of
    /// every other node grow by one reference only. Immutable and managed (the compositor makes and caches the blur filter,
    /// <see cref="SkUiRenderNode.BackdropFilter"/>); the view reuses it while its values stay the same.
    /// </summary>
    public SkUiBackdropStyle? Backdrop;

    public static SkUiRenderProps Default => new()
    {
        ScaleX = 1, ScaleY = 1, AnchorX = 0.5f, AnchorY = 0.5f, Opacity = 1, PressOpacity = 1, PressScale = 1, IsVisible = true, ClipToBounds = true,
        ChildrenScaleX = 1, ChildrenScaleY = 1
    };

    /// <summary>Local layout rectangle.</summary>
    public readonly SKRect Bounds => new(0, 0, Width, Height);

    /// <summary>Local ink rectangle including <see cref="Overflow"/> and <see cref="AdornmentBounds"/> at its largest (<see cref="AdornmentMotion"/>).</summary>
    public readonly SKRect VisualBounds
    {
        get
        {
            var visual = BodyBounds;
            if (AdornmentBounds.IsEmpty)
                return visual;
            var adornment = AdornmentBounds;
            if (AdornmentMotion is { } motion)
                adornment.Inflate(adornment.Width * (motion.MaxScale - 1) / 2, adornment.Height * (motion.MaxScale - 1) / 2);
            return SKRect.Union(visual, adornment);
        }
    }

    /// <summary>What the body draws: the layout rectangle and <see cref="Overflow"/>, without the adornment (the shadow's source).</summary>
    public readonly SKRect BodyBounds => new(-Overflow.Left, -Overflow.Top, Width + Overflow.Right, Height + Overflow.Bottom);

    /// <summary>The node draws an adornment (<see cref="AdornmentBounds"/> is not empty).</summary>
    public readonly bool Adorned => !AdornmentBounds.IsEmpty;

    /// <summary>Everything the node draws: <see cref="VisualBounds"/> and its <see cref="Shadow"/>.</summary>
    public readonly SKRect InkBounds => Shadow is { } shadow ? SKRect.Union(VisualBounds, shadow.Bounds) : VisualBounds;

    /// <summary>
    /// The bounds of the node's opacity layer: the layout rectangle when it clips to it, casts no shadow and has no adornment,
    /// else everything it draws.
    /// </summary>
    public readonly SKRect LayerBounds => ClipToBounds && Shadow is null && !Adorned ? Bounds : InkBounds;

    /// <summary>The opacity the node is drawn with: <see cref="Opacity"/> times <see cref="PressOpacity"/>.</summary>
    public readonly float DrawnOpacity => Opacity * PressOpacity;

    /// <summary>True when the node paints nothing and its subtree can be skipped.</summary>
    public readonly bool IsSkipped => !IsVisible || Opacity <= 0 || Width <= 0 || Height <= 0;

    /// <summary>
    /// True when drawing the node shows nothing: <see cref="IsSkipped"/>, or faded out by the press (<see cref="PressOpacity"/>
    /// 0). Recording follows <see cref="IsSkipped"/> alone, so a press never drops the node's recorded pictures.
    /// </summary>
    public readonly bool IsSkippedWhenDrawn => IsSkipped || PressOpacity <= 0;

    /// <summary>
    /// Parent-space matrix: layout offset, then render transform about the anchor, with what <see cref="Links"/> add at the UI
    /// side's offsets (<see cref="LinkValues"/>).
    /// </summary>
    public readonly SKMatrix Matrix => Links is null ? GetMatrix(TranslationX, TranslationY, ScaleX, ScaleY) : GetMatrix(LinkValues);

    /// <summary>
    /// The matrix the node is drawn with: <see cref="Matrix"/> times the press scale (<see cref="PressScale"/>). Only drawing
    /// uses it: hit-testing, semantics and native views keep <see cref="Matrix"/>, so a pressed view does not shrink away from
    /// the finger that presses it (a release near its edge still taps).
    /// </summary>
    public readonly SKMatrix DrawnMatrix => Links is null
        ? GetMatrix(TranslationX, TranslationY, ScaleX * PressScale, ScaleY * PressScale)
        : GetDrawnMatrix(LinkValues);

    /// <summary>The translation along X including <see cref="LinkValues"/>, as <see cref="Matrix"/> places the node.</summary>
    public readonly float EffectiveTranslationX => Links is null ? TranslationX : TranslationX + LinkValues.TranslationX;

    /// <inheritdoc cref="EffectiveTranslationX" />
    public readonly float EffectiveTranslationY => Links is null ? TranslationY : TranslationY + LinkValues.TranslationY;

    /// <summary>
    /// A scroller's offset with the overscroll it shows, along X, as scroll links read it (negative past the start, beyond
    /// the range past the end): a bounce is already in <see cref="ChildrenOffsetX"/>; a stretch is turned back from
    /// <see cref="ChildrenScaleX"/> into the distance it shows (<see cref="SkUiOverscroll.Apply"/>'s inverse), past the edge
    /// <see cref="ChildrenScaleOrigin"/> is on. The UI side's counterpart is <see cref="SkUiScrollController.LinkInput"/>.
    /// </summary>
    public readonly float ScrollLinkInputX => ChildrenOffsetX + StretchOverscroll(ChildrenScaleX, ChildrenScaleOrigin.X,
        ChildrenClipRect.IsEmpty ? 0 : ChildrenClipRect.Left, ChildrenClipRect.IsEmpty ? Width : ChildrenClipRect.Width);

    /// <inheritdoc cref="ScrollLinkInputX" />
    public readonly float ScrollLinkInputY => ChildrenOffsetY + StretchOverscroll(ChildrenScaleY, ChildrenScaleOrigin.Y,
        ChildrenClipRect.IsEmpty ? 0 : ChildrenClipRect.Top, ChildrenClipRect.IsEmpty ? Height : ChildrenClipRect.Height);

    /// <summary>The signed overscroll a stretch of <paramref name="scale"/> shows on a viewport <paramref name="length"/> long.</summary>
    private static float StretchOverscroll(float scale, float origin, float start, float length)
    {
        // Exact comparison: 1 is the no-stretch sentinel SkUiOverscroll.Apply writes.
        if (scale == 1 || length <= 0)
            return 0;
        var distance = (scale - 1) * length / SkUiOverscroll.StretchFactor;
        return origin > start + length / 2 ? distance : -distance;
    }

    /// <summary>The opacity drawn including what <see cref="Links"/> add at the UI side's offsets (<see cref="LinkValues"/>).</summary>
    public readonly float EffectiveOpacity => Links is null ? DrawnOpacity : DrawnOpacity * LinkValues.Opacity;

    /// <summary>
    /// Whether pointers can reach the node at <paramref name="local"/> as <see cref="Links"/> show it at the UI side's offsets:
    /// not where it is faded out or outside its clip (which also hides its children there).
    /// </summary>
    public readonly bool LinksAllowHit(SKPoint local)
    {
        if (Links is null)
            return true;
        if (LinkValues.Opacity <= 0)
            return false;
        return !TryGetLinkClip(out var clip) || clip.Contains(local);
    }

    /// <summary>The scroll-linked clip at the UI side's offsets (<see cref="LinkValues"/>); <c>false</c> when none.</summary>
    public readonly bool TryGetLinkClip(out SkUiRenderLinkClip clip)
    {
        if (Links is { } links)
            return SkUiRenderLinkClip.TryGet(links, LinkValues, Width, Height, out clip);
        clip = default;
        return false;
    }

    /// <summary><see cref="Matrix"/> with scroll-linked contributions (<see cref="Links"/> evaluated at some offsets).</summary>
    public readonly SKMatrix GetMatrix(in SkUiRenderLinkValues links) =>
        GetMatrix(TranslationX + links.TranslationX, TranslationY + links.TranslationY, ScaleX * links.ScaleX, ScaleY * links.ScaleY);

    /// <summary><see cref="DrawnMatrix"/> with scroll-linked contributions (<see cref="Links"/> evaluated at some offsets).</summary>
    public readonly SKMatrix GetDrawnMatrix(in SkUiRenderLinkValues links) =>
        GetMatrix(TranslationX + links.TranslationX, TranslationY + links.TranslationY, ScaleX * links.ScaleX * PressScale, ScaleY * links.ScaleY * PressScale);

    /// <summary><see cref="Matrix"/> with another translation and scale.</summary>
    public readonly SKMatrix GetMatrix(float translationX, float translationY, float scaleX, float scaleY)
    {
        // Exact comparisons: identity values are the common case and skip the matrix products.
        if (translationX == 0 && translationY == 0 && Rotation == 0 && scaleX == 1 && scaleY == 1 && RotationX == 0 && RotationY == 0)
            return SKMatrix.CreateTranslation(X, Y);
        var anchorX = Width * AnchorX;
        var anchorY = Height * AnchorY;
        var matrix = SKMatrix.CreateTranslation(X + translationX + anchorX, Y + translationY + anchorY);
        var tilts = RotationX != 0 || RotationY != 0;
        if (tilts && TiltsLast)
            matrix = matrix.PreConcat(Perspective(RotationX, RotationY, Math.Max(CameraDistance, Math.Max(Width, Height))));
        matrix = matrix.PreConcat(SKMatrix.CreateRotationDegrees(Rotation)).PreConcat(SKMatrix.CreateScale(scaleX, scaleY));
        if (tilts && !TiltsLast)
            matrix = matrix.PreConcat(Perspective(RotationX, RotationY, Math.Max(CameraDistance, Math.Max(Width, Height))));
        return matrix.PreConcat(SKMatrix.CreateTranslation(-anchorX, -anchorY));
    }

    /// <summary>
    /// Turns about the vertical (<paramref name="rotationY"/>), then the horizontal (<paramref name="rotationX"/>) axis through
    /// the origin (the order of MAUI's Android and iOS views), seen from <paramref name="distance"/> DIPs in front: a projective 2D matrix (what a 3D rotation shows).
    /// </summary>
    internal static SKMatrix Perspective(float rotationX, float rotationY, float distance)
    {
        var x = rotationX * MathF.PI / 180;
        var y = rotationY * MathF.PI / 180;
        var d = Math.Max(1, distance);
        var (sinX, cosX) = MathF.SinCos(x);
        var (sinY, cosY) = MathF.SinCos(y);
        // x' = x·cos(y) / w, y' = (y·cos(x) - x·sin(y)·sin(x)) / w with w = 1 + (x·sin(y)·cos(x) + y·sin(x)) / d: the far edge
        // shrinks towards the axis, and turned about both, what the first turn moved away or near moves up or down in the second.
        return new SKMatrix(cosY, 0, 0, -sinY * sinX, cosX, 0, sinY * cosX / d, sinX / d, 1);
    }

    /// <summary>Whether children are scaled (<see cref="ChildrenScaleX"/> / <see cref="ChildrenScaleY"/> other than 1).</summary>
    public readonly bool HasChildrenScale => ChildrenScaleX != 1 || ChildrenScaleY != 1;

    /// <summary>Applies the children transform (scale about its origin, then the children offset) to <paramref name="canvas"/>.</summary>
    public readonly void TransformChildren(SKCanvas canvas)
    {
        if (HasChildrenScale)
            canvas.Scale(ChildrenScaleX, ChildrenScaleY, ChildrenScaleOrigin.X, ChildrenScaleOrigin.Y);
        if (ChildrenOffsetX != 0 || ChildrenOffsetY != 0)
            canvas.Translate(-ChildrenOffsetX, -ChildrenOffsetY);
    }

    /// <summary>Children space to local coordinates: the children scale about its origin after the children offset.</summary>
    public readonly SKMatrix ChildrenMatrix
    {
        get
        {
            var offset = SKMatrix.CreateTranslation(-ChildrenOffsetX, -ChildrenOffsetY);
            return HasChildrenScale
                ? SKMatrix.CreateScale(ChildrenScaleX, ChildrenScaleY, ChildrenScaleOrigin.X, ChildrenScaleOrigin.Y).PreConcat(offset)
                : offset;
        }
    }

    /// <summary>Maps a local point into the children space (inverse of <see cref="TransformChildren"/>); a pinned child uses <paramref name="local"/>.</summary>
    public readonly SKPoint MapToChildren(SKPoint local)
    {
        if (HasChildrenScale && ChildrenScaleX != 0 && ChildrenScaleY != 0)
            local = new SKPoint(
                ChildrenScaleOrigin.X + (local.X - ChildrenScaleOrigin.X) / ChildrenScaleX,
                ChildrenScaleOrigin.Y + (local.Y - ChildrenScaleOrigin.Y) / ChildrenScaleY);
        return new SKPoint(local.X + ChildrenOffsetX, local.Y + ChildrenOffsetY);
    }

    /// <summary>Reads an animatable property.</summary>
    public readonly float Get(SkUiRenderProperty property) => property switch
    {
        SkUiRenderProperty.TranslationX => TranslationX,
        SkUiRenderProperty.TranslationY => TranslationY,
        SkUiRenderProperty.Rotation => Rotation,
        SkUiRenderProperty.ScaleX => ScaleX,
        SkUiRenderProperty.ScaleY => ScaleY,
        SkUiRenderProperty.Opacity => Opacity,
        SkUiRenderProperty.ChildrenOffsetX => ChildrenOffsetX,
        SkUiRenderProperty.ChildrenOffsetY => ChildrenOffsetY,
        SkUiRenderProperty.ChildrenScaleX => ChildrenScaleX,
        SkUiRenderProperty.ChildrenScaleY => ChildrenScaleY,
        _ => throw new ArgumentOutOfRangeException(nameof(property))
    };

    /// <summary>Writes an animatable property.</summary>
    public void Set(SkUiRenderProperty property, float value)
    {
        switch (property)
        {
            case SkUiRenderProperty.TranslationX: TranslationX = value; break;
            case SkUiRenderProperty.TranslationY: TranslationY = value; break;
            case SkUiRenderProperty.Rotation: Rotation = value; break;
            case SkUiRenderProperty.ScaleX: ScaleX = value; break;
            case SkUiRenderProperty.ScaleY: ScaleY = value; break;
            case SkUiRenderProperty.Opacity: Opacity = value; break;
            case SkUiRenderProperty.ChildrenOffsetX: ChildrenOffsetX = value; break;
            case SkUiRenderProperty.ChildrenOffsetY: ChildrenOffsetY = value; break;
            case SkUiRenderProperty.ChildrenScaleX: ChildrenScaleX = value; break;
            case SkUiRenderProperty.ChildrenScaleY: ChildrenScaleY = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(property));
        }
    }

    /// <summary>Bit mask of animatable properties whose values differ between two snapshots.</summary>
    public static int ChangedAnimatable(in SkUiRenderProps a, in SkUiRenderProps b)
    {
        var mask = 0;
        for (var property = 0; property < SkUiRenderPropertyCount.Value; property++)
            if (a.Get((SkUiRenderProperty)property) != b.Get((SkUiRenderProperty)property))
                mask |= 1 << property;
        return mask;
    }
}

/// <summary>Render-thread animatable properties.</summary>
internal enum SkUiRenderProperty
{
    TranslationX,
    TranslationY,
    Rotation,
    ScaleX,
    ScaleY,
    Opacity,
    ChildrenOffsetX,
    ChildrenOffsetY,
    ChildrenScaleX,
    ChildrenScaleY
}

internal static class SkUiRenderPropertyCount
{
    public const int Value = 10;
}

/// <summary>
/// A carousel item's transform from its scroller's offset (<see cref="SkUiRenderProps.ItemEffect"/>): the item's position
/// in items from the carousel's current place is <c>Factor · offset + Base</c> along the scroll axis, and
/// <see cref="Effect"/> turns it into a placement, scale, tilt, opacity and depth. The compositor evaluates it every frame
/// against <see cref="Source"/>'s children offset (possibly render-thread animated), so effects follow flings without
/// UI-thread work.
/// </summary>
internal sealed class SkUiItemEffectLink(SkUiRenderNode source, bool horizontal, float factor, float @base, SkUiCarouselEffect effect, SkUiCarouselItemMetrics metrics)
{
    /// <summary>The largest tilt applied, in degrees.</summary>
    private const double MaxTilt = 80;

    /// <summary>The scroller whose children offset places the item.</summary>
    public SkUiRenderNode Source { get; } = source;

    public bool Horizontal { get; } = horizontal;

    public float Factor { get; } = factor;

    public float Base { get; } = @base;

    public SkUiCarouselEffect Effect { get; } = effect;

    public SkUiCarouselItemMetrics Metrics { get; } = metrics;

    /// <summary>The item's position in items from the current place for a children offset.</summary>
    public double Position(float offsetX, float offsetY) => Factor * (Horizontal ? offsetX : offsetY) + Base;

    /// <summary>The effect's transform for a children offset.</summary>
    public SkUiCarouselItemTransform Evaluate(float offsetX, float offsetY) => Effect.GetItemTransform(Position(offsetX, offsetY), Metrics);

    /// <summary>
    /// Writes the transform's placement into <paramref name="props"/> (replacing the node's own translation, scale, rotation
    /// and tilt: carousel items have none of their own) and returns its opacity, which the caller applies: the UI side keeps
    /// the node's opacity, so an item faded out is still recorded.
    /// </summary>
    public double Apply(ref SkUiRenderProps props, float offsetX, float offsetY)
    {
        var transform = Evaluate(offsetX, offsetY);
        var along = (float)transform.Translation;
        var across = (float)transform.CrossTranslation;
        props.TranslationX = Horizontal ? along : across;
        props.TranslationY = Horizontal ? across : along;
        props.ScaleX = props.ScaleY = (float)Math.Max(0, transform.Scale);
        props.Rotation = (float)transform.Rotation;
        // Past 90° the item would turn its back; near it, its far edge would cross the eye.
        var tilt = (float)Math.Clamp(transform.Tilt, -MaxTilt, MaxTilt);
        props.RotationY = Horizontal ? tilt : 0;
        props.RotationX = Horizontal ? 0 : tilt;
        props.CameraDistance = (float)Effect.GetPerspective(Metrics);
        return transform.Opacity;
    }
}
