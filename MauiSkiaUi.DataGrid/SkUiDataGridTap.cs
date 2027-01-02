namespace MauiSkiaUi.DataGrid;

/// <summary>
/// A tap on the rows that also tells of the click itself, at once: with a handler for double taps, <c>Tapped</c> waits until no second one
/// can follow, and a selection that waited as long would feel slow.
/// </summary>
internal sealed class SkUiDataGridTap(Action<SkUiPointer> clicked) : SkUiTapGestureRecognizer
{
    private SkUiPointer? _released; // not won yet

    protected override bool OnPointerPressed(SkUiPointer pointer)
    {
        _released = null;
        return base.OnPointerPressed(pointer);
    }

    protected override void OnPointerReleased(SkUiPointer pointer)
    {
        if (HasWon(pointer.Id))
            clicked(pointer);
        else
            _released = pointer;
        base.OnPointerReleased(pointer);
    }

    protected override void OnAccepted(long pointerId)
    {
        if (_released is { } released && released.Id == pointerId)
        {
            _released = null;
            clicked(released);
        }
        base.OnAccepted(pointerId);
    }
}
