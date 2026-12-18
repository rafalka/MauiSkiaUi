using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

public partial class SkUiView
{
    private SkUiBadgeState? _badge;

    /// <summary>The view's badge (<see cref="SkUiBadge"/>'s attached properties), once one was set on it.</summary>
    internal SkUiBadgeState? BadgeState => _badge;

    /// <summary>
    /// A <see cref="SkUiBadge"/> property changed: the view copies it into its badge (made on first use) and records the badge
    /// again (<see cref="SkUiRenderDirty.Adornment"/>: not its content), or only reads its semantics again.
    /// </summary>
    /// <remarks>Can run before the constructor body (an implicit style applied in MAUI's constructor): the state is made here.</remarks>
    internal void OnBadgeChanged(Action<SkUiBadgeState, object?> apply, object? value, bool semantics, bool adornment)
    {
        apply(_badge ??= new SkUiBadgeState { Host = this }, value);
        UpdateBadge(semantics, adornment);
    }

    private void UpdateBadge(bool semantics, bool adornment)
    {
        if (adornment && _badge?.Refresh() is { } dirty and not SkUiRenderDirty.None)
            InvalidateRender(dirty);
        if (semantics)
            SkUiSemantics.Invalidate(this);
    }

    /// <summary>Bindings and dynamic resources inside the badge's icon (a font glyph, a URI) resolve against the view, as in its other images.</summary>
    internal void AdoptBadgeIcon(ImageSource? oldValue, ImageSource? newValue) => AdoptImageSource(oldValue, newValue);

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        InheritBindingContext(_badge?.Icon);
        _accessibilityActions?.InheritBindingContext();
    }

    void ISkUiBadgeHost.OnBadgeUpdated(bool semantics) => UpdateBadge(semantics, adornment: true);

    /// <summary>
    /// The rectangle a badge is placed against, in the view's local DIPs: the bounds for <see cref="SkUiBadgeAnchor.Bounds"/>;
    /// inside the padding (where the view has one) for <see cref="SkUiBadgeAnchor.Content"/> and, unless the control overrides
    /// it, <see cref="SkUiBadgeAnchor.Image"/>. A control that draws an image returns the image's rectangle for
    /// <see cref="SkUiBadgeAnchor.Image"/>.
    /// </summary>
    protected virtual Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)
    {
        var bounds = new Rect(0, 0, Math.Max(0, Width), Math.Max(0, Height));
        return anchor == SkUiBadgeAnchor.Bounds || this is not ISkUiPadded padded ? bounds : Inside(bounds, padded.ContentInset, IsRightToLeft);
    }

    /// <summary><paramref name="bounds"/> inside <paramref name="padding"/> (left and right swapped right to left), never negative.</summary>
    internal static Rect Inside(Rect bounds, Thickness padding, bool rightToLeft)
    {
        var (left, right) = rightToLeft ? (padding.Right, padding.Left) : (padding.Left, padding.Right);
        var width = Math.Max(0, bounds.Width - left - right);
        var height = Math.Max(0, bounds.Height - padding.Top - padding.Bottom);
        return new Rect(bounds.X + Math.Min(left, bounds.Width), bounds.Y + Math.Min(padding.Top, bounds.Height), width, height);
    }

    /// <summary>Whether the badge draws: it shows, and the view draws itself (not skeleton bones in its place).</summary>
    private bool DrawsBadge => _badge is { Shows: true } && !DrawsSkeletonInstead;

    /// <summary>Where the badge draws, in local DIPs, in the look the view records with; while it disappears, where it was; empty without one.</summary>
    private SKRect GetBadgeBounds()
    {
        if (!DrawsBadge)
            return DrawsSkeletonInstead ? SKRect.Empty : _badge!.LeavingBounds;
        using var scope = SkUiLookScope.Enter(this);
        var anchor = GetBadgeAnchor(_badge!.Anchor);
        return _badge.GetBounds(new SKRect((float)anchor.Left, (float)anchor.Top, (float)anchor.Right, (float)anchor.Bottom), IsRightToLeft);
    }

    bool ISkUiRenderable.HasAdornment => DrawsBadge;

    void ISkUiRenderable.RecordAdornment(SKCanvas canvas, SKRect bounds)
    {
        if (DrawsBadge)
            _badge!.Draw(canvas, bounds, IsEnabled, IsRightToLeft);
    }
}
