#if IOS || MACCATALYST
using CoreGraphics;
using UIKit;

namespace MauiSkiaUi.Surfaces;

/// <summary>
/// The mouse and trackpad input UIKit reports through gesture recognizers rather than touches, over a drawn tree on Apple platforms
/// (with the Metal view and with the software surface): scrolling, a trackpad's pinch and the right click. None of them takes a
/// finger's touch.
/// </summary>
/// <remarks>
/// A scroll and a pinch begin only when the drawn tree would use them at the pointer (a scroller there can still move that way, a zoom
/// view, a pinch gesture); otherwise they fail, so a native view around the surface (a MAUI <c>ScrollView</c>) takes the gesture, as
/// it does over native views. Once begun they keep the gesture (as macOS latches a scroll gesture to one scroller): a drawn list
/// scrolled to its end stops, and the next gesture scrolls the page.
/// </remarks>
internal static class SkUiMouseInput
{
    /// <summary>Adds the recognizers and the right click.</summary>
    /// <param name="container">
    /// Holds the surface and the native views hosted over it; its points are the drawn tree's DIPs. Scrolling is heard here, so also
    /// with the pointer over a hosted native view: on the surface, a sibling under them, it would not be. A native view that scrolls
    /// its own content (a web view) has its recognizers further in and keeps the gesture.
    /// </param>
    /// <param name="surface">
    /// The surface. It has a pinch recognizer of its own: MAUI puts the one of a <c>PinchGestureRecognizer</c> on the root view on the
    /// container, where it would win over one beside it, and a drawn zoom view would not zoom. The container's is for pinches over
    /// hosted native views only. A right click on a hosted native view is that view's.
    /// </param>
    /// <param name="renderer">
    /// Gets the input; <c>null</c> once disconnected. The views retain the recognizers, and so this callback, natively: it holds its
    /// owner weakly.
    /// </param>
    public static void AddTo(SkUiOverlayContainer container, UIView surface, Func<SkUiFrameRenderer?> renderer)
    {
        container.AddGestureRecognizer(CreateScroll(UIScrollTypeMask.Discrete, renderer));
        container.AddGestureRecognizer(CreateScroll(UIScrollTypeMask.Continuous, renderer));
        surface.AddGestureRecognizer(CreatePinch(renderer));
        container.AddGestureRecognizer(CreatePinch(renderer));
#if MACCATALYST
        var clicks = new SecondaryClicks(renderer);
        surface.AddInteraction(new SecondaryClickInteraction(clicks));
        container.SecondaryClicks = clicks;
#endif
    }

    /// <summary>
    /// Scrolling with a mouse wheel (discrete) or a trackpad or Magic Mouse (continuous). UIKit reports no momentum to a pan recognizer
    /// (its scroll views make their own), so a drawn scroller glides on when the fingers leave a trackpad; a wheel just stops.
    /// </summary>
    private static UIPanGestureRecognizer CreateScroll(UIScrollTypeMask types, Func<SkUiFrameRenderer?> renderer)
    {
        var isTrackpad = types == UIScrollTypeMask.Continuous;
        var moved = CGPoint.Empty;
        return new UIPanGestureRecognizer(recognizer =>
        {
            if (recognizer.View is not { } view || renderer() is not { } target)
                return;
            var translation = recognizer.TranslationInView(view);
            recognizer.SetTranslation(CGPoint.Empty, view);
            moved = recognizer.State == UIGestureRecognizerState.Began
                ? translation
                : new CGPoint(moved.X + translation.X, moved.Y + translation.Y);
            var pointer = PointerAt(recognizer.LocationInView(view), moved);
            if (translation.X != 0 || translation.Y != 0)
                target.TouchDips(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, pointer, null, translation.Y, translation.X) { IsTrackpadScroll = isTrackpad });
            if (isTrackpad && recognizer.State == UIGestureRecognizerState.Ended)
            {
                var velocity = recognizer.VelocityInView(view);
                target.WheelFlingDips(pointer, velocity.X, velocity.Y);
            }
        })
        {
            AllowedScrollTypesMask = types,
            AllowedTouchTypes = [],
            CancelsTouchesInView = false,
            Delegate = new BeginDelegate(recognizer =>
            {
                if (recognizer is not UIPanGestureRecognizer { View: { } view } pan)
                    return true;
                // What the gesture moved before beginning, else its velocity (exact zero: no movement yet). Positive moves the
                // content right / down: towards the start, as wheel deltas.
                var before = pan.TranslationInView(view);
                var direction = before;
                if (direction.X == 0 && direction.Y == 0)
                    direction = pan.VelocityInView(view);
                if (direction.X == 0 && direction.Y == 0)
                    return true;
                return renderer()?.TakesWheelDips(PointerAt(pan.LocationInView(view), before), direction.X, direction.Y, isTrackpad) == true;
            })
        };
    }

    /// <summary>
    /// Where the pointer is during a scroll gesture: UIKit moves the gesture's location along with what it scrolled, as if a finger
    /// dragged, so a fast wheel turn would be looked up far outside the scroller under the pointer.
    /// </summary>
    private static Point PointerAt(CGPoint location, CGPoint moved) => new(location.X - moved.X, location.Y - moved.Y);

    private static UIPinchGestureRecognizer CreatePinch(Func<SkUiFrameRenderer?> renderer)
    {
        double total = 1;
        return new UIPinchGestureRecognizer(recognizer =>
        {
            if (recognizer.View is not { } view || renderer() is not { } target)
                return;
            var location = recognizer.LocationInView(view);
            var pointer = new Point(location.X, location.Y);
            double scale = recognizer.Scale;
            recognizer.Scale = 1;
            switch (recognizer.State)
            {
                case UIGestureRecognizerState.Began:
                    total = scale;
                    target.PinchDips(GestureStatus.Started, pointer, 1, 1);
                    // What it scaled before it began.
                    target.PinchDips(GestureStatus.Running, pointer, scale, total);
                    break;
                case UIGestureRecognizerState.Changed:
                    total *= scale;
                    target.PinchDips(GestureStatus.Running, pointer, scale, total);
                    break;
                case UIGestureRecognizerState.Ended:
                    target.PinchDips(GestureStatus.Completed, pointer, 1, total);
                    break;
                case UIGestureRecognizerState.Cancelled:
                    target.PinchDips(GestureStatus.Canceled, pointer, 1, total);
                    break;
            }
        })
        {
            // Fingers on a screen pinch through the drawn tree's own gesture arena.
            AllowedTouchTypes = [],
            CancelsTouchesInView = false,
            Delegate = new BeginDelegate(recognizer =>
            {
                if (recognizer.View is not { } view)
                    return false;
                var location = recognizer.LocationInView(view);
                if (view is SkUiOverlayContainer container && !container.HitsOverlay(location))
                    return false; // the surface's own takes it
                return renderer()?.TakesPinchDips(new Point(location.X, location.Y)) == true;
            })
        };
    }

#if MACCATALYST
    /// <summary>The menu a drawn text field answers the right click being delivered with (UI thread).</summary>
    private static UIContextMenuConfiguration? _editMenu;

    /// <summary>
    /// The focused drawn field answers the right click with its edit menu. UIKit presents no <c>UIEditMenuInteraction</c> on Mac Catalyst,
    /// so the click goes on to the field's text input view, whose text interaction opens the system's menu
    /// (<see cref="SecondaryClicks.OpensEditMenu"/>). A menu asked for without a click (accessibility) has no event to hand on: the
    /// surface's interaction shows this one, with the items UIKit suggests for a text input (cut, copy, paste); the container names the
    /// text input view as what runs them.
    /// </summary>
    internal static void ShowEditMenu() => _editMenu = UIContextMenuConfiguration.Create(null, null, UIMenu.Create);

    /// <summary>
    /// A right click (or a two-finger or Ctrl click) on Mac Catalyst. UIKit gives a view no press for it, and tap recognizers for the
    /// button do not fire either: only a context menu interaction hears of it (as MAUI's right-click taps do). It opens no menu of its
    /// own; the drawn tree gets a press and a release with the secondary button, and a drawn text field shows its edit menu. Not on
    /// iOS, where a finger's long press opens context menus and a pointer's touches come with their button.
    /// </summary>
    private sealed class SecondaryClickInteraction : UIContextMenuInteraction
    {
        // UIKit holds an interaction's delegate weakly.
        // ReSharper disable once NotAccessedField.Local
        private readonly SecondaryClicks _delegate;

        public SecondaryClickInteraction(SecondaryClicks clicks) : base(clicks) => _delegate = clicks;
    }

    /// <summary>
    /// The right clicks of one surface. One over a drawn text field is delivered while UIKit looks for the view it hits
    /// (<see cref="OpensEditMenu"/>), any other when the surface's interaction is asked for a menu.
    /// </summary>
    internal sealed class SecondaryClicks(Func<SkUiFrameRenderer?> renderer) : UIContextMenuInteractionDelegate
    {
        // UIKit hit-tests one event several times; the click is delivered once.
        private double _lastEvent = double.NaN;
        private bool _opensMenu;
        // Delivered from the hit test and no menu opened (a field's reveal button, an app's own gesture): the interaction, asked next, does
        // not deliver it again.
        private bool _delivered;

        /// <summary>
        /// A touch is about to go to the surface: whether it is a right click (or a Ctrl+click, which macOS makes one of) that opens the
        /// edit menu of the drawn text field at <paramref name="location"/>. The field has taken it then (focus, caret), and its touch
        /// belongs to the field's text input view.
        /// </summary>
        /// <param name="location">The point, in the container's coordinates.</param>
        /// <param name="touch">The event being hit-tested.</param>
        /// <param name="isRepeated">Whether the event was asked about before: nothing is delivered, the answer is the one given then.</param>
        internal bool OpensEditMenu(CGPoint location, UIEvent touch, out bool isRepeated)
        {
            // The same event has the same time, exactly.
            isRepeated = touch.Timestamp == _lastEvent;
            if (isRepeated)
                return _opensMenu;
            _lastEvent = touch.Timestamp;
            _opensMenu = _delivered = false;
            var isControlClick = (touch.ButtonMask & UIEventButtonMask.Primary) != 0 && (touch.ModifierFlags & UIKeyModifierFlags.Control) != 0;
            if ((touch.ButtonMask & UIEventButtonMask.Secondary) == 0 && !isControlClick)
                return false;
            var point = new Point(location.X, location.Y);
            if (renderer() is not { } target || !target.HitsTextFieldDips(point))
                return false;
            _opensMenu = Deliver(target, point) is not null;
            _delivered = !_opensMenu;
            if (_opensMenu)
                target.SecondaryClickHandedOver();
            return _opensMenu;
        }

        public override UIContextMenuConfiguration? GetConfigurationForMenu(UIContextMenuInteraction interaction, CGPoint location)
        {
            if (_delivered)
            {
                _delivered = false;
                return null;
            }
            return renderer() is { } target ? Deliver(target, new Point(location.X, location.Y)) : null;
        }

        private static UIContextMenuConfiguration? Deliver(SkUiFrameRenderer target, Point point)
        {
            _editMenu = null;
            target.SecondaryClickDips(point);
            var menu = _editMenu;
            _editMenu = null;
            return menu;
        }
    }
#endif

    // Holds only the callback, which holds its owner weakly: the recognizer (natively retained by the view) keeps the delegate.
    private sealed class BeginDelegate(Func<UIGestureRecognizer, bool> begins) : UIGestureRecognizerDelegate
    {
        public override bool ShouldBegin(UIGestureRecognizer recognizer) => begins(recognizer);
    }
}
#endif
