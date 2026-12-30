namespace MauiSkiaUi.Charts;

/// <summary>
/// A hold that chooses the point under the finger, and the drag after it that moves the choice. A drag without a hold is left to what is
/// around the chart: a scroller, or a carousel with a chart on each page.
/// </summary>
internal sealed class SkUiChartScrubber : SkUiLongPressGestureRecognizer
{
    private readonly Func<Point, bool> _hasPoint;
    private readonly Action<Point> _moved;
    private bool _isHeld;

    /// <param name="hasPoint">Whether a position on the owner means a point: elsewhere, a hold is for others.</param>
    /// <param name="moved">Gets the pointer's position on the owner.</param>
    public SkUiChartScrubber(Func<Point, bool> hasPoint, Action<Point> moved)
    {
        (_hasPoint, _moved) = (hasPoint, moved);
        LongPressed += (_, args) =>
        {
            _isHeld = true;
            _moved(args.Position);
        };
    }

    /// <summary>Once held, no native scroller around the surface takes the drag.</summary>
    protected override bool IsExclusive => true;

    /// <inheritdoc />
    protected override bool OnPointerPressed(SkUiPointer pointer)
    {
        if (Owner is not { } owner || !_hasPoint(pointer.GetPosition(owner)) || !base.OnPointerPressed(pointer))
            return false;
        _isHeld = false;
        return true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(SkUiPointer pointer)
    {
        base.OnPointerMoved(pointer);
        if (_isHeld && Owner is { } owner)
            _moved(pointer.GetPosition(owner));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(SkUiPointer pointer)
    {
        base.OnPointerReleased(pointer);
        _isHeld = false;
    }

    /// <inheritdoc />
    protected override void OnRejected(long pointerId)
    {
        base.OnRejected(pointerId);
        _isHeld = false;
    }
}
