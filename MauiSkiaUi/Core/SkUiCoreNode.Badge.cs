using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi.Core;

public partial class SkUiCoreNode
{
    private static readonly System.ComponentModel.PropertyChangedEventArgs BadgeChangedArgs = new(nameof(Badge));
    private SkUiCoreBadge? _badge;

    /// <summary>
    /// A badge (a dot, a count or a short text) drawn at a corner or edge of the node, outside its own clips (default
    /// <c>null</c>: none). A badge belongs to one node at a time: setting it on another node throws. See
    /// <see cref="SkUiCoreBadgeExtensions.SetBadgeText"/> for the common case.
    /// </summary>
    public SkUiCoreBadge? Badge
    {
        get => _badge;
        set
        {
            if (ReferenceEquals(_badge, value))
                return;
            if (value?.Owner is { } owner && !ReferenceEquals(owner, this))
                throw new InvalidOperationException("The badge is already set on another node; remove it there first.");
            if (_badge is { } old)
            {
                old.Owner = null;
                old.State.Release();
            }
            _badge = value;
            if (value is not null)
                value.Owner = this;
            OnBadgeChanged(semantics: true, adornment: true);
            PropertyChanged?.Invoke(this, BadgeChangedArgs);
        }
    }

    /// <summary>The badge changed: it records again (<see cref="SkUiRenderDirty.Adornment"/>: not the content), or only its semantics are read again.</summary>
    internal void OnBadgeChanged(bool semantics, bool adornment)
    {
        if (adornment && (_badge is null ? SkUiRenderDirty.Adornment : _badge.State.Refresh()) is var dirty and not SkUiRenderDirty.None)
            InvalidateRender(dirty);
        if (semantics)
            SkUiSemantics.Invalidate(this);
    }

    void ISkUiBadgeHost.OnBadgeUpdated(bool semantics) => OnBadgeChanged(semantics, adornment: true);

    /// <summary>
    /// The rectangle a badge is placed against, in the node's local DIPs: the bounds for <see cref="SkUiBadgeAnchor.Bounds"/>;
    /// inside the padding (where the node has one) for <see cref="SkUiBadgeAnchor.Content"/> and, unless the node overrides it,
    /// <see cref="SkUiBadgeAnchor.Image"/>. A node that draws an image returns the image's rectangle for
    /// <see cref="SkUiBadgeAnchor.Image"/>.
    /// </summary>
    protected virtual Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)
    {
        var bounds = new Rect(0, 0, Math.Max(0, _frame.Width), Math.Max(0, _frame.Height));
        return anchor == SkUiBadgeAnchor.Bounds || this is not ISkUiPadded padded ? bounds : SkUiView.Inside(bounds, padded.ContentInset, IsRightToLeft);
    }

    /// <summary>Whether the badge draws: it shows, and the node draws itself (not skeleton bones in its place).</summary>
    private bool DrawsBadge => _badge is { State.Shows: true } && !DrawsSkeletonInstead;

    /// <summary>Where the badge draws, in local DIPs, in the look the node records with; while it disappears, where it was; empty without one.</summary>
    private SKRect GetBadgeBounds()
    {
        if (!DrawsBadge)
            return DrawsSkeletonInstead ? SKRect.Empty : _badge!.State.LeavingBounds;
        using var scope = SkUiLookScope.Enter(this);
        var state = _badge!.State;
        var anchor = GetBadgeAnchor(state.Anchor);
        return state.GetBounds(new SKRect((float)anchor.Left, (float)anchor.Top, (float)anchor.Right, (float)anchor.Bottom), IsRightToLeft);
    }

    bool ISkUiRenderable.HasAdornment => DrawsBadge;

    void ISkUiRenderable.RecordAdornment(SKCanvas canvas, SKRect bounds)
    {
        if (DrawsBadge)
            _badge!.State.Draw(canvas, bounds, IsEnabled, IsRightToLeft);
    }
}
