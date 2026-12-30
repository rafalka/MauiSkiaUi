namespace MauiSkiaUi.Charts;

/// <summary>A drag along the x axis that moves the selection with the finger. A drag up or down stays with the scroller around the chart.</summary>
internal sealed class SkUiChartScrubber : SkUiPanGestureRecognizer
{
    private Point _position;

    /// <param name="moved">Gets the pointer's position on the owner.</param>
    public SkUiChartScrubber(Action<Point> moved)
    {
        Axis = SkUiPanAxis.Horizontal;
        PanUpdated += (_, args) =>
        {
            if (args.Status is GestureStatus.Started or GestureStatus.Running)
                moved(_position);
        };
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(SkUiPointer pointer)
    {
        if (Owner is { } owner)
            _position = pointer.GetPosition(owner);
        base.OnPointerMoved(pointer);
    }
}
