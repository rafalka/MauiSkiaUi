using MauiSkiaUi.Core;

namespace MauiSkiaUi;

/// <summary>
/// The area over pulled content where the refresh indicator (<see cref="SkUiCoreRefreshIndicator"/>) shows, for every owner
/// of <see cref="SkUiPullToRefresh"/>: input passes through, and it clips the indicator. It measures to nothing; its owner
/// arranges it over the pulled area.
/// </summary>
internal sealed class SkUiRefreshLayer : SkUiCoreHost
{
    public SkUiRefreshLayer()
    {
        InputTransparent = true;
        SetContent(Indicator);
    }

    private protected override bool DefaultClipToBounds => true;

    private SkUiPullEdge _edge;
    private Size _size;

    /// <summary>The indicator (the owners' public <c>RefreshIndicator</c>).</summary>
    public SkUiCoreRefreshIndicator Indicator { get; } = new();

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        Indicator.Measure(double.PositiveInfinity, double.PositiveInfinity);
        return Size.Zero;
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        _size = size;
        Place();
    }

    /// <summary>The indicator's frame: at the pulled edge, centered on the other axis (pulls move it from there by translation).</summary>
    private void Place()
    {
        var desired = Indicator.DesiredSize;
        var x = (_size.Width - desired.Width) / 2;
        var y = (_size.Height - desired.Height) / 2;
        if (!_edge.IsHorizontal)
            y = _edge.IsFar ? _size.Height - desired.Height : 0;
        else
            // The physical side: right to left, the frame is mirrored when it is arranged.
            x = _edge.IsFar != IsRightToLeft ? _size.Width - desired.Width : 0;
        Indicator.Arrange(new Rect(x, y, desired.Width, desired.Height));
    }

    /// <summary>
    /// Places the indicator for a pull showing <paramref name="gap"/> DIPs past <paramref name="edge"/> (composite-time:
    /// nothing is re-recorded). An overlay badge comes in with the pull (up to 1.5 × the trigger distance) and rests with its
    /// inner side at <paramref name="rest"/> while refreshing; an inline indicator slides in with the content from
    /// <paramref name="start"/> (where the pulled scroller starts in this layer, from the edge) and stays centered in the first
    /// <paramref name="rest"/> DIPs.
    /// </summary>
    public void Show(SkUiPullEdge edge, double gap, double start, SkUiRefreshStyle style, double trigger, double rest, bool refreshing)
    {
        if (_edge != edge)
        {
            _edge = edge;
            Place();
        }
        gap = Math.Max(0, gap);
        var size = _edge.Along(Indicator.DesiredSize.Width, Indicator.DesiredSize.Height) is > 0 and var measured
            ? measured : SkUiLook.Current.RefreshIndicatorSize;
        Indicator.SetStyle(style);
        Indicator.SetIsRefreshing(refreshing);
        if (!refreshing)
            Indicator.SetPullProgress(trigger > 0 ? gap / trigger : 0);
        var shift = edge.Translation(style == SkUiRefreshStyle.Overlay
            ? (refreshing ? rest : Math.Min(gap, trigger * 1.5)) - size
            : start + Math.Min(gap, rest) - (rest + size) / 2);
        Indicator.SetTranslationX(shift.X);
        Indicator.SetTranslationY(shift.Y);
    }
}
