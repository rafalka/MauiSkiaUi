namespace MauiSkiaUi;

/// <summary>How pull-to-refresh shows its indicator (<see cref="SkUiLook.DefaultRefreshStyle"/>).</summary>
public enum SkUiRefreshStyle
{
    /// <summary>The look's choice (<see cref="SkUiLook.DefaultRefreshStyle"/>; the default look follows the platform).</summary>
    Default,

    /// <summary>
    /// Android's: a round badge comes in over the content with the pull and rests inside the pulled edge while refreshing; the
    /// content stays where it is.
    /// </summary>
    Overlay,

    /// <summary>
    /// iOS's: the content moves with the pull and the indicator shows in the space it leaves at the pulled edge (above it, at
    /// the top); while refreshing the content stays there by <see cref="SkUiLook.RefreshRestDistance"/>. A scroller moves its content only with
    /// <see cref="SkUiOverscrollMode.Bounce"/>; with other modes the indicator draws over the content at that edge.
    /// </summary>
    Inline
}

/// <summary>
/// The edge a refresh is pulled from (<see cref="SkUiRefreshView.RefreshEdge"/>). Physical: left and right also in right-to-left
/// layouts, as <see cref="SkUiScrollEdges"/>. MAUI's Windows <c>RefreshPullDirection</c> names the finger's direction instead:
/// its <c>LeftToRight</c> is <see cref="Left"/>, its <c>BottomToTop</c> <see cref="Bottom"/>.
/// </summary>
public enum SkUiRefreshEdge
{
    /// <summary>The top, pulled down (MAUI's <c>RefreshView</c>).</summary>
    Top,

    /// <summary>The bottom, pulled up (a chat that loads at its end).</summary>
    Bottom,

    /// <summary>The left side, pulled to the right.</summary>
    Left,

    /// <summary>The right side, pulled to the left.</summary>
    Right
}

/// <summary>
/// A <see cref="SkUiRefreshEdge"/> as the pull works with it: its axis, the way the scroll offset runs past it, and the
/// inward direction in which the content and the indicator move. Everything that pulls asks it, so no other code tells the
/// edges apart.
/// </summary>
internal readonly record struct SkUiPullEdge(SkUiRefreshEdge Edge)
{
    /// <summary>A side (left, right): the pull runs along the horizontal axis.</summary>
    public bool IsHorizontal => Edge is SkUiRefreshEdge.Left or SkUiRefreshEdge.Right;

    /// <summary>Where the scroll offset of its axis is largest (bottom, right), not 0.</summary>
    public bool IsFar => Edge is SkUiRefreshEdge.Bottom or SkUiRefreshEdge.Right;

    /// <summary>The sign of the overscroll past this edge.</summary>
    public int Sign => IsFar ? 1 : -1;

    /// <summary>The axis of a drag that pulls it.</summary>
    public SkUiPanAxis Axis => IsHorizontal ? SkUiPanAxis.Horizontal : SkUiPanAxis.Vertical;

    /// <summary>The edge as the scrollers report it.</summary>
    public SkUiScrollEdges ScrollEdge => Edge switch
    {
        SkUiRefreshEdge.Bottom => SkUiScrollEdges.Bottom,
        SkUiRefreshEdge.Left => SkUiScrollEdges.Left,
        SkUiRefreshEdge.Right => SkUiScrollEdges.Right,
        _ => SkUiScrollEdges.Top
    };

    /// <summary>Whether <paramref name="scroller"/> scrolls along this edge's axis, so it can be pulled there.</summary>
    public bool IsAlong(SkUiScrollController scroller) => IsHorizontal ? scroller.Horizontal : scroller.Vertical;

    /// <summary>How far <paramref name="scroller"/> shows past this edge, in DIPs (negative: past the opposite one).</summary>
    public double GapOf(SkUiScrollController scroller) => Sign * (IsHorizontal ? scroller.OverscrollX : scroller.OverscrollY);

    /// <summary>How far a movement (a drag, physical coordinates) goes inwards from this edge (negative: outwards).</summary>
    public double Inwards(double dx, double dy) => -Sign * (IsHorizontal ? dx : dy);

    /// <summary>The translation that moves something inwards from this edge by <paramref name="distance"/>.</summary>
    public Point Translation(double distance) => IsHorizontal ? new Point(-Sign * distance, 0) : new Point(0, -Sign * distance);

    /// <summary>A size along this edge's axis.</summary>
    public double Along(double width, double height) => IsHorizontal ? width : height;

    /// <summary>What <paramref name="cover"/> (physical) covers at this edge.</summary>
    public double CoverOf(Thickness cover) => Edge switch
    {
        SkUiRefreshEdge.Bottom => cover.Bottom,
        SkUiRefreshEdge.Left => cover.Left,
        SkUiRefreshEdge.Right => cover.Right,
        _ => cover.Top
    };

    /// <summary>How far inside <paramref name="outer"/> the same edge of <paramref name="inner"/> lies.</summary>
    public double Between(Rect outer, Rect inner) => Edge switch
    {
        SkUiRefreshEdge.Bottom => outer.Bottom - inner.Bottom,
        SkUiRefreshEdge.Left => inner.Left - outer.Left,
        SkUiRefreshEdge.Right => outer.Right - inner.Right,
        _ => inner.Top - outer.Top
    };
}

/// <summary>Who sets <c>IsRefreshing</c> back to <c>false</c> when a refresh is done.</summary>
public enum SkUiRefreshCompletion
{
    /// <summary>The app (MAUI's <c>RefreshView</c> rule): it sets <c>IsRefreshing</c> to <c>false</c> when the refresh is done.</summary>
    Manual,

    /// <summary>
    /// The view, when the refresh's work is done: the command, if it cannot execute right after it ran (an async command
    /// such as the MVVM Toolkit's <c>AsyncRelayCommand</c>, busy while it runs) until it can again, and every deferral taken
    /// in <c>Refreshing</c> (<see cref="SkUiRefreshingEventArgs.GetDeferral"/>). A command that can still execute right
    /// after it ran is done then. Setting <c>IsRefreshing</c> to <c>false</c> still ends a refresh at once.
    /// </summary>
    Automatic
}

/// <summary>Arguments of a refresh view's or a collection view's <c>Refreshing</c> event.</summary>
public sealed class SkUiRefreshingEventArgs : EventArgs
{
    private readonly Func<SkUiRefreshDeferral>? _defer;

    internal SkUiRefreshingEventArgs(Func<SkUiRefreshDeferral>? defer) => _defer = defer;

    /// <summary>
    /// With <see cref="SkUiRefreshCompletion.Automatic"/> completion, keeps the refresh running until the returned deferral
    /// completes (<see cref="SkUiRefreshDeferral.Complete"/> or <c>Dispose</c>, from any thread). With
    /// <see cref="SkUiRefreshCompletion.Manual"/> completion the deferral does nothing: the app ends the refresh.
    /// </summary>
    public SkUiRefreshDeferral GetDeferral() => _defer?.Invoke() ?? SkUiRefreshDeferral.None;
}

/// <summary>Keeps a refresh running until it completes (<see cref="SkUiRefreshingEventArgs.GetDeferral"/>).</summary>
public sealed class SkUiRefreshDeferral : IDisposable
{
    internal static readonly SkUiRefreshDeferral None = new(null);

    private Action? _complete;

    internal SkUiRefreshDeferral(Action? complete) => _complete = complete;

    /// <summary>The work is done (once; later calls do nothing). Any thread.</summary>
    public void Complete() => Interlocked.Exchange(ref _complete, null)?.Invoke();

    /// <summary>Same as <see cref="Complete"/>.</summary>
    public void Dispose() => Complete();
}
