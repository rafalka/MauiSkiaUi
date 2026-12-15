using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>Where a badge sits on its anchor (<see cref="SkUiBadge.AlignmentProperty"/>). Start and end are mirrored right to left.</summary>
public enum SkUiBadgeAlignment
{
    /// <summary>The top start corner.</summary>
    TopStart,
    /// <summary>The middle of the top edge.</summary>
    Top,
    /// <summary>The top end corner (the default).</summary>
    TopEnd,
    /// <summary>The middle of the start edge.</summary>
    Start,
    /// <summary>The center.</summary>
    Center,
    /// <summary>The middle of the end edge.</summary>
    End,
    /// <summary>The bottom start corner.</summary>
    BottomStart,
    /// <summary>The middle of the bottom edge.</summary>
    Bottom,
    /// <summary>The bottom end corner.</summary>
    BottomEnd
}

/// <summary>What a badge is placed against (<see cref="SkUiBadge.AnchorProperty"/>).</summary>
public enum SkUiBadgeAnchor
{
    /// <summary>The view's layout rectangle.</summary>
    Bounds,
    /// <summary>Where the view's content is: inside its padding, and a border's stroke or a surface root's safe area (the layout rectangle for a view without padding).</summary>
    Content,
    /// <summary>The view's image (buttons, image buttons, chips), else <see cref="Content"/>.</summary>
    Image,
    /// <summary>
    /// The view's drawn text, the rectangle around its lines (labels, buttons, chips), else <see cref="Content"/>: on a wide
    /// button with centered text, <see cref="SkUiBadgeAlignment.End"/> with an overhang of 1 puts the badge just after the
    /// text.
    /// </summary>
    Text
}

/// <summary>What the look places a badge from (<see cref="SkUiLook.GetBadgeBounds"/>).</summary>
/// <param name="Anchor">The rectangle the badge is placed against, in the view's local DIPs.</param>
/// <param name="Size">The badge's size: a dot's diameter, or the pill around the text.</param>
/// <param name="Alignment">Where on <paramref name="Anchor"/> it sits.</param>
/// <param name="Overhang">How far it sits outside the anchor's edges, in badge heights (0 inside, 0.5 centered on the edge, 1 outside).</param>
/// <param name="Offset">A shift in DIPs, toward the end and down (x already mirrored right to left).</param>
/// <param name="IsRightToLeft">The view flows right to left: start and end are mirrored.</param>
public readonly record struct SkUiBadgeLayout(SKRect Anchor, SKSize Size, SkUiBadgeAlignment Alignment, double Overhang, Point Offset, bool IsRightToLeft);

/// <summary>What the look draws a badge's shape from (<see cref="SkUiLook.DrawBadge"/>); the icon and the text are drawn over it by the badge.</summary>
/// <param name="Bounds">The badge, in the view's local DIPs.</param>
/// <param name="CornerRadius">The corner radius (half the height for a pill or a dot).</param>
/// <param name="Fill">The fill.</param>
/// <param name="Border">The ring's color.</param>
/// <param name="BorderWidth">The ring's width, inside <paramref name="Bounds"/> (0: none).</param>
/// <param name="IsDot">The badge is a dot (no text or icon).</param>
/// <param name="IsEnabled">The view is enabled (a look may dim the badge of a disabled one; the default look does not).</param>
public readonly record struct SkUiBadgePaint(SKRect Bounds, float CornerRadius, SKColor Fill, SKColor Border, float BorderWidth, bool IsDot, bool IsEnabled);
