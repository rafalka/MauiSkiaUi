using System.Windows.Input;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// Gesture handlers, commands and recognizers of one element, allocated on first use so passive elements (most Core
/// nodes) carry a single null field. Built-in recognizers exist only while their events / commands are in use.
/// </summary>
internal sealed class SkUiGestureSet(object owner)
{
    public EventHandler<SkUiTappedEventArgs>? Tapped;
    public EventHandler<SkUiTappedEventArgs>? DoubleTapped;
    public EventHandler<SkUiLongPressedEventArgs>? LongPressed;
    public EventHandler<SkUiSwipedEventArgs>? Swiped;
    public EventHandler<SkUiPanUpdatedEventArgs>? PanUpdated;
    public EventHandler<SkUiPinchUpdatedEventArgs>? PinchUpdated;
    /// <summary>No gesture, but as rare: kept here, so that other elements have no field for it.</summary>
    public EventHandler<SkUiKeyEventArgs>? KeyDown;
    // The commands are SkUiView's (Core nodes have only the events). Their parameters stay in the view's bindable store and are
    // read when used, not copied here in a change callback: MAUI raises no change for a value that Equals the old one (issue #114).
    public ICommand? DoubleTappedCommand;
    public ICommand? LongPressedCommand;
    public ICommand? SwipedCommand;
    public SwipeDirection SwipeDirections = SwipeDirection.Left | SwipeDirection.Right | SwipeDirection.Up | SwipeDirection.Down;
    public SkUiPanAxis PanAxis;
    public List<SkUiGestureRecognizer>? Custom;
    /// <summary>Built-in tap recognizer (Core nodes keep it here; SkUi* views hold their own).</summary>
    public SkUiTapGestureRecognizer? Tap;

    private SkUiLongPressGestureRecognizer? _longPress;
    private SkUiSwipeGestureRecognizer? _swipe;
    private SkUiPanGestureRecognizer? _pan;
    private SkUiPinchGestureRecognizer? _pinch;

    private object? DoubleTappedCommandParameter => (owner as SkUiView)?.DoubleTappedCommandParameter;
    private object? LongPressedCommandParameter => (owner as SkUiView)?.LongPressedCommandParameter;
    private object? SwipedCommandParameter => (owner as SkUiView)?.SwipedCommandParameter;

    public bool WantsDoubleTap => DoubleTapped is not null || DoubleTappedCommand?.CanExecute(DoubleTappedCommandParameter) == true;

    public bool WantsLongPress => LongPressed is not null || LongPressedCommand?.CanExecute(LongPressedCommandParameter) == true;

    /// <summary>Appends the non-tap recognizers in use (long press, swipe, pan, pinch, then custom ones).</summary>
    public void Collect(List<SkUiGestureRecognizer> recognizers)
    {
        if (WantsLongPress)
            recognizers.Add(_longPress ??= new SkUiLongPressGestureRecognizer { Handler = RaiseLongPressed });
        if (Swiped is not null || SwipedCommand?.CanExecute(SwipedCommandParameter) == true)
            recognizers.Add(_swipe ??= new SkUiSwipeGestureRecognizer { Handler = RaiseSwiped, DirectionProvider = () => SwipeDirections });
        if (PanUpdated is not null)
        {
            _pan ??= new SkUiPanGestureRecognizer { Handler = args => PanUpdated?.Invoke(owner, args), WaitsForPinch = () => PinchUpdated is not null && _pinch is { HasTwoPointers: true } };
            _pan.Axis = PanAxis;
            recognizers.Add(_pan);
        }
        if (PinchUpdated is not null)
            recognizers.Add(_pinch ??= new SkUiPinchGestureRecognizer { Handler = args => PinchUpdated?.Invoke(owner, args), ClaimsDrags = () => PanUpdated is not null });
        if (Custom is { Count: > 0 } custom)
            recognizers.AddRange(custom);
    }

    public void RaiseDoubleTapped(SkUiTappedEventArgs args)
    {
        DoubleTapped?.Invoke(owner, args);
        if (DoubleTappedCommand is { } command && DoubleTappedCommandParameter is var parameter && command.CanExecute(parameter))
            command.Execute(parameter);
    }

    public void RaiseLongPressed(SkUiLongPressedEventArgs args)
    {
        LongPressed?.Invoke(owner, args);
        if (LongPressedCommand is { } command && LongPressedCommandParameter is var parameter && command.CanExecute(parameter))
            command.Execute(parameter);
    }

    private void RaiseSwiped(SkUiSwipedEventArgs args)
    {
        Swiped?.Invoke(owner, args);
        var parameter = SwipedCommandParameter ?? args.Direction;
        if (SwipedCommand?.CanExecute(parameter) == true)
            SwipedCommand.Execute(parameter);
    }

    /// <summary>Cancels every recognizer of this element.</summary>
    public void CancelAll()
    {
        Tap?.Cancel();
        _longPress?.Cancel();
        _swipe?.Cancel();
        _pan?.Cancel();
        _pinch?.Cancel();
        if (Custom is { } custom)
            foreach (var recognizer in custom)
                recognizer.Cancel();
    }

    /// <summary>Cancels the gestures of a subtree that left its surface (only needed while pointers are down).</summary>
    public static void CancelSubtree(ISkUiRenderable node, List<ISkUiRenderable>? scratch = null)
    {
        if (SkUiPointerRouter.ActiveArenas == 0)
            return;
        (node as ISkUiGestureElement)?.CancelGestures();
        scratch ??= [];
        var start = scratch.Count;
        node.GetRenderChildren(scratch);
        var end = scratch.Count;
        for (var index = start; index < end; index++)
            CancelSubtree(scratch[index], scratch);
        scratch.RemoveRange(start, end - start);
    }
}

/// <summary>Pointer-over state of nodes that leave their surface.</summary>
internal static class SkUiHover
{
    // SkUi* views and Core nodes that are pointer-over now (0 on touch-only devices: detaching then walks nothing). Interlocked:
    // each surface's input runs on its UI thread, but headless tests drive surfaces from several threads.
    private static int _pointerOverCount;

    /// <summary>The count of pointer-over views and nodes (tests save, zero and restore it: views a test leaves hovered keep it up).</summary>
    internal static int PointerOverCount
    {
        get => Volatile.Read(ref _pointerOverCount);
        set => Volatile.Write(ref _pointerOverCount, value);
    }

    /// <summary>A view or node became pointer-over (<paramref name="isOver"/>) or stopped being it.</summary>
    internal static void Changed(bool isOver)
    {
        if (isOver) Interlocked.Increment(ref _pointerOverCount);
        else Interlocked.Decrement(ref _pointerOverCount);
    }

    /// <summary>
    /// A subtree left its surface (or moved): nothing in it is pointer-over any more. The surface's router drops it on
    /// the next hover move; until then a re-attached node under the pointer turns pointer-over again on that move.
    /// </summary>
    public static void ClearSubtree(ISkUiRenderable node, List<ISkUiRenderable>? scratch = null)
    {
        if (Volatile.Read(ref _pointerOverCount) == 0)
            return;
        (node as ISkUiInputNode)?.SetPointerOver(false);
        scratch ??= [];
        var start = scratch.Count;
        node.GetRenderChildren(scratch);
        var end = scratch.Count;
        for (var index = start; index < end; index++)
            ClearSubtree(scratch[index], scratch);
        scratch.RemoveRange(start, end - start);
    }
}

/// <summary>An element whose gestures can be cancelled (detach, disable, hide).</summary>
internal interface ISkUiGestureElement : ISkUiInputNode
{
    void CancelGestures();
}
