#if IOS || MACCATALYST
using System.Diagnostics;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using ObjCRuntime;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using UIKit;

namespace MauiSkiaUi.Surfaces;

/// <summary>
/// A <see cref="CAMetalLayer"/>-backed view rendered by <see cref="SkUiMetalRenderLoop"/> on a dedicated render
/// thread. Replaces SkiaSharp's GLKView-based <c>SKGLView</c> (deprecated OpenGL ES) on iOS and Mac Catalyst.
/// Touches are delivered on the UI thread in points (= MAUI DIPs).
/// </summary>
internal sealed class SkUiMetalView : UIView
{
    private readonly SkUiMetalSurface _surface;
    private readonly Dictionary<IntPtr, long> _touchIds = [];
    private long _nextTouchId;

    [Export("layerClass")]
    public static Class LayerClass() => new(typeof(CAMetalLayer));

    public SkUiMetalView()
    {
        var layer = (CAMetalLayer)Layer;
        layer.Device = SkUiMetalRenderLoop.Device;
        layer.PixelFormat = MTLPixelFormat.BGRA8Unorm;
        layer.FramebufferOnly = false;
        layer.Opaque = false;
        BackgroundColor = UIColor.Clear;
        Opaque = false;
        MultipleTouchEnabled = true;
        ContentMode = UIViewContentMode.TopLeft;
        _surface = new SkUiMetalSurface(layer, this);
        // Weak: the view retains the recognizer natively, and a strong callback would root this view (and its layer).
        var weak = new WeakReference<SkUiMetalView>(this);
        AddGestureRecognizer(SkUiWheelRecognizer.Create(
            recognizer =>
            {
                if (weak.TryGetTarget(out var view))
                    view.OnScrollGesture(recognizer);
            },
            (location, deltaX, deltaY) => weak.TryGetTarget(out var view) && view.WheelTaken?.Invoke(location, deltaX, deltaY) == true));
        _gate = new SkUiNativeGestureGate();
        AddGestureRecognizer(_gate);
        _tapGate = new SkUiNativeGestureGate(taps: true);
        AddGestureRecognizer(_tapGate);
    }

    private readonly SkUiNativeGestureGate _gate;
    private readonly SkUiNativeGestureGate _tapGate;

    // Natively retained objects (this view as a subview of the container, its recognizers) hold nothing that leads back to
    // the handler or the drawn tree: such a cycle runs through native retains, which the GC does not see, so a root removed
    // from a live layout without DisconnectHandler would never be collected. The handler passes callbacks that hold it weakly.

    /// <summary>Whether drawn gestures want the touch; ancestor pan / pinch recognizers wait for this surface's gate.</summary>
    internal Func<SkUiNativeGestureState>? NativeGestureState { get; set; }

    /// <summary>Whether drawn taps take the touch; ancestor tap / long-press recognizers wait for this surface's tap gate.</summary>
    internal Func<SkUiNativeTapState>? NativeTapState
    {
        get => _tapGate.TapState;
        set => _tapGate.TapState = value;
    }

    /// <summary>Surface registration with the render loop.</summary>
    internal SkUiMetalSurface Surface => _surface;

    /// <summary>UI thread: raw touches in DIPs; return value is ignored on Apple (UIKit keeps delivering).</summary>
    internal Func<SkUiTouchEvent, bool>? TouchHandler { get; set; }

    /// <summary>UI thread: whether the drawn tree would use a wheel or trackpad scroll (DIPs; see <see cref="SkUiWheelRecognizer"/>).</summary>
    internal Func<Point, double, double, bool>? WheelTaken { get; set; }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        UpdateDrawableSize();
    }

    // Core Animation resizes the drawable with the layer's bounds at once: limit it right after, not only in the next layout pass.
    // Setters only: overriding the getters too would route every native read of the frame through managed code.
    public override CGRect Frame
    {
        set
        {
            base.Frame = value;
            UpdateDrawableSize();
        }
    }

    public override CGRect Bounds
    {
        set
        {
            base.Bounds = value;
            UpdateDrawableSize();
        }
    }

    /// <summary>UI thread: the drawable for the view's size and scale, within the GPU's texture limit.</summary>
    internal void UpdateDrawableSize()
    {
        // UIKit can set the frame while the base constructor runs, before this view's fields are; a layout the render thread
        // asked for can arrive after the handler disposed the view.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (_surface is null || Handle == NativeHandle.Zero)
            return;
        _surface.LayoutDone();
        var scale = Window?.Screen.Scale ?? UIScreen.MainScreen.Scale;
        var layer = (CAMetalLayer)Layer;
        layer.ContentsScale = scale;
        // Within the GPU's texture limit: past it Core Animation aborts (iOS 26) or hands out no drawable (iOS 27), #155.
        var max = SkUiMetalRenderLoop.MaxDrawableSize;
        var pixels = SkUiDrawableLimit.Fit(Bounds.Width, Bounds.Height, scale, max);
        if (pixels.Reduced != _reduced)
        {
            _reduced = pixels.Reduced;
            // Reduced: the layer stretches the fewer pixels over the view. Otherwise top-left, as the compositor expects while the
            // root's layout and the view's size disagree for a frame (it keeps the root's scale instead of stretching it).
            ContentMode = pixels.Reduced ? UIViewContentMode.ScaleToFill : UIViewContentMode.TopLeft;
            _surface.Stretched = pixels.Reduced;
            if (pixels.Reduced)
                ReportReduced(scale, max, pixels);
        }
        var size = new CGSize(pixels.Width, pixels.Height);
        if (layer.DrawableSize != size)
        {
            layer.DrawableSize = size;
            _surface.RequestRender();
        }
    }

    private bool _reduced;

    /// <summary>Once each time the view grows past the limit: the content is drawn softer, and how to avoid it.</summary>
    private void ReportReduced(nfloat scale, int max, SkUiDrawableLimit.Pixels pixels)
    {
        var message = $"SkiaUi: a drawn view of {Bounds.Width:0}×{Bounds.Height:0} pt needs {Bounds.Width * scale:0}×{Bounds.Height * scale:0} px at {scale:0.##}x, "
                      + $"past the GPU's {max} px limit: it is drawn at {pixels.Width}×{pixels.Height} px, softer. Scroll long drawn content in "
                      + "SkUiScrollView or SkUiCollectionView (a viewport-sized surface), not in a MAUI ScrollView.";
        Trace.WriteLine(message);
        SkUiDiagnostics.Write(message);
    }

    public override void MovedToWindow()
    {
        base.MovedToWindow();
        _surface.SetAttached(Window is not null);
        if (Window is not null)
        {
            SetNeedsLayout();
            _surface.RequestRender();
        }
    }

    public override void TouchesBegan(NSSet touches, UIEvent? evt) => Deliver(touches, SkUiTouchAction.Pressed, evt);
    public override void TouchesMoved(NSSet touches, UIEvent? evt) => Deliver(touches, SkUiTouchAction.Moved, evt);
    public override void TouchesEnded(NSSet touches, UIEvent? evt) => Deliver(touches, SkUiTouchAction.Released, evt);
    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => Deliver(touches, SkUiTouchAction.Cancelled, evt);

    private void Deliver(NSSet touches, SkUiTouchAction action, UIEvent? evt = null)
    {
        // A secondary click (a right click or a two-finger trackpad click on Mac Catalyst and iPad).
        var buttons = evt is not null && (OperatingSystem.IsIOSVersionAtLeast(13, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(13, 4))
                      && evt.ButtonMask.HasFlag(UIEventButtonMask.Secondary)
            ? SkUiPointerButtons.Secondary
            : SkUiPointerButtons.None;
        var modifiers = SkUiPointerDevices.ModifiersFrom(evt);
        // Before a release: afterwards the pointer's arena is gone.
        var taps = NativeTapState?.Invoke() ?? SkUiNativeTapState.None;
        foreach (var item in touches)
        {
            if (item is not UITouch touch)
                continue;
            var key = touch.Handle.Handle;
            if (action == SkUiTouchAction.Pressed || !_touchIds.TryGetValue(key, out var id))
                _touchIds[key] = id = ++_nextTouchId;
            if (action is SkUiTouchAction.Released or SkUiTouchAction.Cancelled)
                _touchIds.Remove(key);
            var location = touch.LocationInView(this);
            TouchHandler?.Invoke(new SkUiTouchEvent(id, action, new Point(location.X, location.Y), TimeSpan.FromSeconds(touch.Timestamp), Device: SkUiPointerDevices.From(touch))
            {
                Buttons = buttons,
                Modifiers = modifiers
            });
        }
        var ended = _touchIds.Count == 0;
        _gate.Sync(NativeGestureState?.Invoke() ?? SkUiNativeGestureState.None, ended);
        _tapGate.SyncTaps(ended ? taps : NativeTapState?.Invoke() ?? SkUiNativeTapState.None, ended);
    }

    private void OnScrollGesture(UIPanGestureRecognizer recognizer)
    {
        var translation = recognizer.TranslationInView(this);
        recognizer.SetTranslation(CGPoint.Empty, this);
        var location = recognizer.LocationInView(this);
        // Trackpad / wheel scrolls in both axes; positive translation moves the content right / down (towards the start).
        if (translation.X != 0 || translation.Y != 0)
            TouchHandler?.Invoke(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, new Point(location.X, location.Y), null, translation.Y, translation.X));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _surface.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Wheel and trackpad scrolling over an Apple surface: a pan recognizer for scroll events only (no touches) that delivers the
/// deltas to the drawn tree. It begins only when the drawn tree would use the scroll at the pointer in its first direction (a
/// drawn scroller there can still move that way, a focused stepper field, a zoom view not at its limit); otherwise it fails,
/// so a native scroller around the surface (a MAUI <c>ScrollView</c>) takes the gesture, as it does over native views. Once
/// begun it keeps the gesture (as macOS latches a scroll gesture to one scroller): a drawn list scrolled to its end stops, and
/// the next gesture scrolls the page.
/// </summary>
internal static class SkUiWheelRecognizer
{
    /// <param name="scrolled">Called as the gesture changes (read and reset its translation).</param>
    /// <param name="takes">Whether the drawn tree would use a scroll at a point of the view (DIPs) by these deltas (positive towards the start).</param>
    public static UIPanGestureRecognizer Create(Action<UIPanGestureRecognizer> scrolled, Func<Point, double, double, bool> takes) =>
        new(scrolled)
        {
            AllowedScrollTypesMask = UIScrollTypeMask.All,
            AllowedTouchTypes = [],
            CancelsTouchesInView = false,
            Delegate = new WheelDelegate(takes)
        };

    // Holds only the callback, which holds its owner weakly: the recognizer (natively retained by the view) keeps the delegate.
    private sealed class WheelDelegate(Func<Point, double, double, bool> takes) : UIGestureRecognizerDelegate
    {
        public override bool ShouldBegin(UIGestureRecognizer recognizer)
        {
            if (recognizer is not UIPanGestureRecognizer pan || pan.View is not { } view)
                return true;
            // What the gesture moved before beginning, else its velocity (exact zero: no movement yet). Positive moves the
            // content right / down: towards the start, as wheel deltas.
            var direction = pan.TranslationInView(view);
            if (direction.X == 0 && direction.Y == 0)
                direction = pan.VelocityInView(view);
            if (direction.X == 0 && direction.Y == 0)
                return true;
            var location = pan.LocationInView(view);
            return takes(new Point(location.X, location.Y), direction.X, direction.Y);
        }
    }
}

/// <summary>
/// Coordinates drawn gestures with native ancestors. Each surface has two gates, which ancestor recognizers must wait for:
/// <list type="bullet">
/// <item>the <b>continuous</b> gate holds ancestor pan / pinch / swipe / rotation recognizers (e.g. a MAUI ScrollView
/// around the surface): it begins when a drawn continuous gesture claims the touch and fails as soon as none can (so the
/// native scroll starts without delay when nothing drawn competes);</item>
/// <item>the <b>tap</b> gate holds ancestor tap / long-press recognizers that cancel touches (a MAUI
/// <c>TapGestureRecognizer</c> on a parent: when it recognized on touch-up, UIKit cancelled the surface's touches and the
/// drawn tap never fired): it recognizes when the drawn tree takes the touch (a drawn tap completes on release, or a drawn
/// gesture claimed), so they fail, and fails when nothing drawn takes it, so they recognize as usual.</item>
/// </list>
/// </summary>
internal sealed class SkUiNativeGestureGate : UIGestureRecognizer
{
    private readonly bool _taps;
    private int _activeTouches;
    private bool _synced;
    private bool _deferred;
    private CGPoint _start;

    /// <param name="taps"><c>true</c>: the tap gate; <c>false</c>: the continuous gate.</param>
    public SkUiNativeGestureGate(bool taps = false)
    {
        _taps = taps;
        CancelsTouchesInView = false;
        DelaysTouchesBegan = false;
        DelaysTouchesEnded = false;
        Delegate = new GateDelegate(taps);
    }

    /// <summary>
    /// Tap gate: the drawn tap state now, read when the gate's own touches end. Recognizers see a touch before the view
    /// does, so the drawn tree has not handled the release yet and still shows whether a drawn tap would take it.
    /// </summary>
    public Func<SkUiNativeTapState>? TapState { get; set; }

    /// <summary>Continuous gate: called after the owner delivered a touch batch to the drawn tree.</summary>
    public void Sync(SkUiNativeGestureState state, bool ended)
    {
        _synced = true;
        switch (State)
        {
            case UIGestureRecognizerState.Possible:
                if (state == SkUiNativeGestureState.Claimed && !ended)
                    State = UIGestureRecognizerState.Began;
                else if (state == SkUiNativeGestureState.None || ended)
                    State = UIGestureRecognizerState.Failed;
                break;
            case UIGestureRecognizerState.Began:
            case UIGestureRecognizerState.Changed:
                State = ended ? UIGestureRecognizerState.Ended : UIGestureRecognizerState.Changed;
                break;
        }
    }

    /// <summary>
    /// Tap gate: called after the owner delivered a touch batch to the drawn tree; <paramref name="state"/> is the drawn
    /// tap state <i>before</i> the batch when it ended the touches (after the release the arena is gone).
    /// </summary>
    public void SyncTaps(SkUiNativeTapState state, bool ended)
    {
        // Only while this gate tracks the touch (a software surface's deliverer may see its end first), or after its own
        // touches ended before the drawn view saw them (deferred). Not after it decided: the view's release follows the
        // gate's (the gate is reset by then, and must not decide again).
        if (State != UIGestureRecognizerState.Possible || (_activeTouches == 0 && !_deferred))
            return;
        _synced = true;
        var final = ended || _deferred;
        if (state == SkUiNativeTapState.Claimed || (final && state == SkUiNativeTapState.Tapping))
            State = UIGestureRecognizerState.Ended; // recognized: ancestor taps fail
        else if (state == SkUiNativeTapState.None || final)
            State = UIGestureRecognizerState.Failed;
    }

    // The gate must also resolve on its own: a touch the drawn view never receives would otherwise leave it
    // "Possible" forever, with every ancestor pan waiting — the native page would stay frozen. That happens when the
    // touch lands while an ancestor scroll view is still moving (the tap that stops a deceleration is consumed by the
    // scroll view). A normal touch is only *delayed* (UIScrollView delaysContentTouches, ~150 ms), so "moved before
    // the drawn view saw it" must not fail the gate early — only after the delay could have elapsed.
    private const double DeliveryDelaySeconds = 0.3;
    private double _startTime;

    public override void TouchesBegan(NSSet touches, UIEvent evt)
    {
        base.TouchesBegan(touches, evt);
        // _synced is cleared in Reset (after each sequence), not here: a software surface's own touch recognizer may
        // deliver the press to the drawn tree before this recognizer sees it.
        if (_activeTouches == 0 && touches.AnyObject is UITouch touch && View is { } view)
        {
            _start = touch.LocationInView(view);
            _startTime = touch.Timestamp;
            if (State == UIGestureRecognizerState.Possible && AncestorScrollViewIsMoving(view))
                State = UIGestureRecognizerState.Failed;
        }
        _activeTouches += (int)touches.Count;
    }

    public override void TouchesMoved(NSSet touches, UIEvent evt)
    {
        base.TouchesMoved(touches, evt);
        if (State != UIGestureRecognizerState.Possible || _synced || touches.AnyObject is not UITouch touch || View is not { } view)
            return;
        if (touch.Timestamp - _startTime < DeliveryDelaySeconds)
            return; // the drawn view may still receive the (delayed) touch
        var location = touch.LocationInView(view);
        var dx = location.X - _start.X;
        var dy = location.Y - _start.Y;
        var slop = SkUiGestureSettings.TouchSlop;
        if (dx * dx + dy * dy > slop * slop)
            State = UIGestureRecognizerState.Failed;
    }

    private static bool AncestorScrollViewIsMoving(UIView view)
    {
        for (var ancestor = view.Superview; ancestor is not null; ancestor = ancestor.Superview)
            if (ancestor is UIScrollView { Decelerating: true } or UIScrollView { Dragging: true })
                return true;
        return false;
    }

    public override void TouchesEnded(NSSet touches, UIEvent evt)
    {
        base.TouchesEnded(touches, evt);
        Finish(touches, cancelled: false);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent evt)
    {
        base.TouchesCancelled(touches, evt);
        Finish(touches, cancelled: true);
    }

    private void Finish(NSSet touches, bool cancelled)
    {
        _activeTouches = Math.Max(0, _activeTouches - (int)touches.Count);
        if (_activeTouches > 0 && !cancelled)
            return;
        if (_taps && !cancelled && State == UIGestureRecognizerState.Possible)
        {
            FinishTaps();
            return;
        }
        State = State switch
        {
            UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed =>
                cancelled ? UIGestureRecognizerState.Cancelled : UIGestureRecognizerState.Ended,
            UIGestureRecognizerState.Possible => UIGestureRecognizerState.Failed,
            _ => State
        };
    }

    private void FinishTaps()
    {
        if (!_synced)
        {
            // The drawn view has not seen the touch yet: an ancestor UIScrollView delays content touches and delivers
            // the press and release to the view only now, on touch-up. Decide on its press (SyncTaps); give up if it
            // never comes (the scroll view kept the touch).
            _deferred = true;
            BeginInvokeOnMainThread(() =>
            {
                if (_deferred && State == UIGestureRecognizerState.Possible)
                    State = UIGestureRecognizerState.Failed;
            });
            return;
        }
        State = TapState?.Invoke() is SkUiNativeTapState.Tapping or SkUiNativeTapState.Claimed
            ? UIGestureRecognizerState.Ended
            : UIGestureRecognizerState.Failed;
    }

    public override void Reset()
    {
        base.Reset();
        _activeTouches = 0;
        _synced = false;
        _deferred = false;
    }

    // Reads the owner from the recognizer: holding it would form a managed cycle (view → gate → delegate → view) that
    // the view's native retain of the gate keeps rooted, so the view and everything reachable from it would leak.
    private sealed class GateDelegate(bool taps) : UIGestureRecognizerDelegate
    {
        public override bool ShouldBeRequiredToFailBy(UIGestureRecognizer gestureRecognizer, UIGestureRecognizer otherGestureRecognizer) =>
            gestureRecognizer.View is { } owner && otherGestureRecognizer.View is { } view && !ReferenceEquals(view, owner) && owner.IsDescendantOfView(view)
            && (taps
                // Only those that would cancel the surface's touches: one that does not (MAUI's HideSoftInputOnTapped
                // recognizer) cannot break a drawn tap and keeps recognizing at once.
                ? otherGestureRecognizer is UITapGestureRecognizer or UILongPressGestureRecognizer && otherGestureRecognizer.CancelsTouchesInView
                : otherGestureRecognizer is UIPanGestureRecognizer or UIPinchGestureRecognizer or UISwipeGestureRecognizer or UIRotationGestureRecognizer);

        public override bool ShouldRecognizeSimultaneously(UIGestureRecognizer gestureRecognizer, UIGestureRecognizer otherGestureRecognizer) => true;
    }
}

/// <summary>
/// Touch delivery for software (SKCanvasView) surfaces: feeds touches (DIPs) to the drawn tree and then updates the
/// surface's <see cref="SkUiNativeGestureGate"/>s, in that order (a second, unrelated recognizer — SkiaSharp's own —
/// gives no ordering guarantee relative to the gate). It never changes state and cannot be prevented, so delivery
/// continues whatever the gate decides; when a native ancestor scroll view starts dragging, the drawn gesture is
/// cancelled (a content view would get touchesCancelled from the scroll view; a recognizer does not).
/// </summary>
internal sealed class SkUiTouchDeliverer : UIGestureRecognizer
{
    private readonly SkUiNativeGestureGate _gate;
    private readonly SkUiNativeGestureGate _tapGate;
    private readonly Dictionary<IntPtr, long> _touchIds = [];
    private readonly HashSet<IntPtr> _cancelled = [];
    private long _nextTouchId;

    public SkUiTouchDeliverer(SkUiNativeGestureGate gate, SkUiNativeGestureGate tapGate)
    {
        _gate = gate;
        _tapGate = tapGate;
        CancelsTouchesInView = false;
        DelaysTouchesBegan = false;
        DelaysTouchesEnded = false;
        Delegate = new SimultaneousDelegate();
    }

    /// <summary>Raw touches in DIPs; the result is ignored (UIKit keeps delivering).</summary>
    internal Func<SkUiTouchEvent, bool>? TouchHandler { get; set; }

    /// <summary>Drawn-gesture state for the gate.</summary>
    internal Func<SkUiNativeGestureState>? NativeGestureState { get; set; }

    /// <summary>Drawn-tap state for the tap gate (which also reads it when its own touches end).</summary>
    internal Func<SkUiNativeTapState>? NativeTapState
    {
        get => _tapGate.TapState;
        set => _tapGate.TapState = value;
    }

    public override bool CanBePreventedByGestureRecognizer(UIGestureRecognizer preventingGestureRecognizer) => false;

    public override bool CanPreventGestureRecognizer(UIGestureRecognizer preventedGestureRecognizer) => false;

    public override void TouchesBegan(NSSet touches, UIEvent evt)
    {
        base.TouchesBegan(touches, evt);
        Deliver(touches, SkUiTouchAction.Pressed, evt);
    }

    public override void TouchesMoved(NSSet touches, UIEvent evt)
    {
        base.TouchesMoved(touches, evt);
        if (View is { } view && AncestorScrollViewIsDragging(view))
        {
            CancelAll(); // the native scroll view owns this touch now
            return;
        }
        Deliver(touches, SkUiTouchAction.Moved, evt);
    }

    public override void TouchesEnded(NSSet touches, UIEvent evt)
    {
        base.TouchesEnded(touches, evt);
        Deliver(touches, SkUiTouchAction.Released, evt);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent evt)
    {
        base.TouchesCancelled(touches, evt);
        Deliver(touches, SkUiTouchAction.Cancelled, evt);
    }

    private void Deliver(NSSet touches, SkUiTouchAction action, UIEvent? evt)
    {
        if (TouchHandler is not { } handler || View is not { } view)
            return;
        var modifiers = SkUiPointerDevices.ModifiersFrom(evt);
        // Before a release: afterwards the pointer's arena is gone.
        var taps = NativeTapState?.Invoke() ?? SkUiNativeTapState.None;
        foreach (var item in touches)
        {
            if (item is not UITouch touch)
                continue;
            var key = touch.Handle.Handle;
            if (action == SkUiTouchAction.Pressed)
            {
                _cancelled.Remove(key);
                _touchIds[key] = ++_nextTouchId;
            }
            if (_cancelled.Contains(key))
            {
                if (action is SkUiTouchAction.Released or SkUiTouchAction.Cancelled)
                    _cancelled.Remove(key);
                continue;
            }
            if (!_touchIds.TryGetValue(key, out var id))
                continue;
            if (action is SkUiTouchAction.Released or SkUiTouchAction.Cancelled)
                _touchIds.Remove(key);
            var location = touch.LocationInView(view);
            handler(new SkUiTouchEvent(id, action, new Point(location.X, location.Y), TimeSpan.FromSeconds(touch.Timestamp), Device: SkUiPointerDevices.From(touch))
            {
                Modifiers = modifiers
            });
        }
        var ended = _touchIds.Count == 0;
        _gate.Sync(NativeGestureState?.Invoke() ?? SkUiNativeGestureState.None, ended);
        _tapGate.SyncTaps(ended ? taps : NativeTapState?.Invoke() ?? SkUiNativeTapState.None, ended);
    }

    private void CancelAll()
    {
        if (TouchHandler is { } handler)
            foreach (var (key, id) in _touchIds)
            {
                handler(new SkUiTouchEvent(id, SkUiTouchAction.Cancelled, Point.Zero));
                _cancelled.Add(key);
            }
        _touchIds.Clear();
    }

    private static bool AncestorScrollViewIsDragging(UIView view)
    {
        for (var ancestor = view.Superview; ancestor is not null; ancestor = ancestor.Superview)
            if (ancestor is UIScrollView { Dragging: true })
                return true;
        return false;
    }

    private sealed class SimultaneousDelegate : UIGestureRecognizerDelegate
    {
        public override bool ShouldRecognizeSimultaneously(UIGestureRecognizer gestureRecognizer, UIGestureRecognizer otherGestureRecognizer) => true;
    }
}

/// <summary>
/// Watches touches that start on a native overlay (on its clip wrapper) and offers them to the continuous gestures of
/// the overlay's drawn ancestors. While nothing drawn has claimed, it stays <i>Possible</i> and the native control works
/// as usual (taps, text selection); when a drawn gesture claims (e.g. a drawn scroller), it begins, which cancels the
/// native view's touches, and the rest of the drag goes to the drawn tree. It fails as soon as nothing drawn can claim.
/// Controls that scroll their own content (WebView, a long Editor) keep precedence: their own pan begins first.
/// </summary>
internal sealed class SkUiOverlayDragRecognizer : UIGestureRecognizer
{
    private static long _nextPointer = 1L << 40; // distinct from surface pointer ids
    // Weak, and the handler's callback holds it weakly: the overlay's clip view retains this recognizer natively, inside the
    // container, so strong references back to the container or the handler would form a cycle the GC does not see.
    private readonly WeakReference<UIView> _space;
    private readonly Func<SkUiTouchEvent, SkUiNativeGestureState> _overlayTouch;
    private UITouch? _touch;
    private long _pointer;

    /// <param name="space">View whose coordinates are the surface's (the overlay container).</param>
    /// <param name="overlayTouch">Delivers the pointer (surface DIPs) to the drawn tree and returns its drawn state.</param>
    public SkUiOverlayDragRecognizer(UIView space, Func<SkUiTouchEvent, SkUiNativeGestureState> overlayTouch)
    {
        _space = new WeakReference<UIView>(space);
        _overlayTouch = overlayTouch;
        CancelsTouchesInView = true;
        DelaysTouchesBegan = false;
        DelaysTouchesEnded = false;
    }

    public override void TouchesBegan(NSSet touches, UIEvent evt)
    {
        base.TouchesBegan(touches, evt);
        if (_touch is not null || touches.AnyObject is not UITouch touch)
            return;
        _touch = touch;
        _pointer = ++_nextPointer;
        Update(Forward(SkUiTouchAction.Pressed, evt), ended: false);
    }

    public override void TouchesMoved(NSSet touches, UIEvent evt)
    {
        base.TouchesMoved(touches, evt);
        if (_touch is not null && touches.Contains(_touch))
            Update(Forward(SkUiTouchAction.Moved, evt), ended: false);
    }

    public override void TouchesEnded(NSSet touches, UIEvent evt)
    {
        base.TouchesEnded(touches, evt);
        if (_touch is null || !touches.Contains(_touch))
            return;
        Forward(SkUiTouchAction.Released, evt);
        _touch = null;
        Update(SkUiNativeGestureState.None, ended: true);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent evt)
    {
        base.TouchesCancelled(touches, evt);
        if (_touch is null || !touches.Contains(_touch))
            return;
        Forward(SkUiTouchAction.Cancelled);
        _touch = null;
        State = State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed
            ? UIGestureRecognizerState.Cancelled
            : UIGestureRecognizerState.Failed;
    }

    public override void Reset()
    {
        base.Reset();
        // Failed / prevented (e.g. a WebView's own pan began): end the drawn pointer too.
        if (_touch is not null)
        {
            _overlayTouch(new SkUiTouchEvent(_pointer, SkUiTouchAction.Cancelled, Point.Zero));
            _touch = null;
        }
    }

    private void Update(SkUiNativeGestureState state, bool ended)
    {
        switch (State)
        {
            case UIGestureRecognizerState.Possible:
                if (ended || state == SkUiNativeGestureState.None)
                    State = UIGestureRecognizerState.Failed;
                else if (state == SkUiNativeGestureState.Claimed)
                    State = UIGestureRecognizerState.Began; // cancels the native view's touches
                break;
            case UIGestureRecognizerState.Began:
            case UIGestureRecognizerState.Changed:
                State = ended ? UIGestureRecognizerState.Ended : UIGestureRecognizerState.Changed;
                break;
        }
    }

    private SkUiNativeGestureState Forward(SkUiTouchAction action, UIEvent? evt = null)
    {
        if (_touch is not { } touch || !_space.TryGetTarget(out var space))
            return SkUiNativeGestureState.None;
        var location = touch.LocationInView(space);
        // The modifier keys, as on the surface (a Ctrl / Shift click on a native view in an item selects as one).
        return _overlayTouch(new SkUiTouchEvent(_pointer, action, new Point(location.X, location.Y), TimeSpan.FromSeconds(touch.Timestamp), Device: SkUiPointerDevices.From(touch))
        {
            Modifiers = SkUiPointerDevices.ModifiersFrom(evt)
        });
    }
}

/// <summary>Per-view render state shared between the UI thread and <see cref="SkUiMetalRenderLoop"/>.</summary>
internal sealed class SkUiMetalSurface : IDisposable
{
    private readonly CAMetalLayer _layer;
    // Held by the render thread from render to present; taken by the UI thread when detaching, so once the renderer
    // is cleared (before the view leaves its superview) no frame is still presenting into it.
    private readonly Lock _frameLock = new();
    private int _needsFrame = 1;
    // Weak: the handler owns the renderer, and the renderer holds the drawn root. This surface belongs to the natively
    // retained Metal view, so a strong reference would close a cycle through native retains (see SkUiMetalView).
    private volatile WeakReference<SkUiFrameRenderer>? _renderer;
    private volatile bool _continuous;
    private volatile bool _disposed;
    private volatile bool _attached;

    // Weak, as the renderer: the view retains this surface.
    private readonly WeakReference<SkUiMetalView> _view;
    private int _layoutRequested;
    private volatile bool _stretched;

    internal SkUiMetalSurface(CAMetalLayer layer, SkUiMetalView view)
    {
        _layer = layer;
        _view = new WeakReference<SkUiMetalView>(view);
    }

    /// <summary>
    /// UI thread: whether the layer stretches the drawable over the view (it is reduced to the GPU's limit). The compositor then
    /// fills the drawable with a root laid out ahead of its pixels, as on Android's texture view, instead of keeping its scale.
    /// </summary>
    internal bool Stretched
    {
        get => _stretched;
        set
        {
            _stretched = value;
            if (Renderer is { } renderer)
                renderer.Compositor.ScalesFrameToView = value;
        }
    }

    /// <summary>UI thread: the view limited its drawable; a frame skipped for its size may ask for a layout again.</summary>
    internal void LayoutDone() => Volatile.Write(ref _layoutRequested, 0);

    /// <summary>Render thread: the drawable is past the limit; the view's layout limits it (asked once until it runs).</summary>
    private void RequestLayout()
    {
        if (Interlocked.Exchange(ref _layoutRequested, 1) != 0 || !_view.TryGetTarget(out var view))
            return;
        view.BeginInvokeOnMainThread(() =>
        {
            if (!_disposed && _view.TryGetTarget(out var target))
                target.UpdateDrawableSize();
        });
    }

    /// <summary>
    /// UI thread: the view entered or left a window. The render loop holds only surfaces in a window that have a renderer,
    /// so its process-wide list never keeps a removed surface (and the tree it draws) alive.
    /// </summary>
    internal void SetAttached(bool attached)
    {
        _attached = attached;
        UpdateRegistration();
    }

    /// <summary>Renderer that composites into this surface; set by the handler after connection.</summary>
    internal SkUiFrameRenderer? Renderer
    {
        get => _renderer is { } reference && reference.TryGetTarget(out var renderer) ? renderer : null;
        set
        {
            if (value is null)
            {
                lock (_frameLock)
                    _renderer = null;
            }
            else
            {
                _renderer = new WeakReference<SkUiFrameRenderer>(value);
                value.Compositor.ScalesFrameToView = _stretched;
            }
            UpdateRegistration();
            RequestRender();
        }
    }

    private void UpdateRegistration()
    {
        if (_attached && _renderer is not null && !_disposed)
            SkUiMetalRenderLoop.Register(this);
        else
            SkUiMetalRenderLoop.Unregister(this);
    }

    /// <summary>Any thread: asks the render loop for a frame.</summary>
    internal void RequestRender()
    {
        Interlocked.Exchange(ref _needsFrame, 1);
        SkUiMetalRenderLoop.Wake();
    }

    /// <summary>Render thread: whether this surface wants a frame now.</summary>
    internal bool WantsFrame => !_disposed && _attached && Renderer is { } renderer
        // Nothing to draw before the first commit (the layer starts transparent).
        && (renderer.Compositor.HasContent || renderer.Compositor.NeedsFrame)
        && (_continuous || Volatile.Read(ref _needsFrame) != 0);

    /// <summary>
    /// Render thread: draws one frame. Returns <c>true</c> when it keeps animating; <paramref name="presented"/>
    /// tells whether a drawable was actually presented.
    /// </summary>
    internal bool RenderFrame(GRContext context, IMTLCommandQueue queue, TimeSpan now, out bool presented)
    {
        presented = false;
        if (_renderer is null || _disposed)
            return false;
        Interlocked.Exchange(ref _needsFrame, 0);
        // Core Animation resizes the drawable with the layer's bounds before the view's layout limits it (SkUiMetalView.LayoutSubviews):
        // a drawable past the GPU's limit would abort the app (iOS 26) or come back nil, so this frame waits for that layout (#155).
        var drawableSize = _layer.DrawableSize;
        var max = SkUiMetalRenderLoop.MaxDrawableSize;
        if (drawableSize.Width > max || drawableSize.Height > max)
        {
            Interlocked.Exchange(ref _needsFrame, 1);
            RequestLayout(); // a drawable resized without a layout (the display's scale changed) is limited too
            return false;
        }
        // Acquired outside the frame lock: it can block for a vsync, and detaching must not wait for that.
        using var drawable = _layer.NextDrawable();
        if (drawable is null)
        {
            // No drawable yet (e.g. zero-size layer): retry next vsync.
            Interlocked.Exchange(ref _needsFrame, 1);
            return false;
        }
        lock (_frameLock)
        {
            if (Renderer is not { } renderer || _disposed)
                return false;
            var texture = drawable.Texture;
            var width = (int)texture.Width;
            var height = (int)texture.Height;
            using var target = new GRBackendRenderTarget(width, height, new GRMtlTextureInfo(texture));
            using var surface = SKSurface.Create(context, target, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888);
            if (surface is null)
            {
                // Transient (e.g. drawable resized mid-frame): keep the request for the next vsync.
                Interlocked.Exchange(ref _needsFrame, 1);
                return false;
            }
            var continuous = renderer.Render(surface.Canvas, new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), now);
            surface.Flush();
            context.Flush();
#if SKUI_DIAGNOSTICS
            renderer.Compositor.FrameTrace?.Flushed();
#endif
            var commands = queue.CommandBuffer();
            if (commands is not null)
            {
                commands.PresentDrawable(drawable);
                commands.Commit();
            }
            renderer.CompleteFrame();
            presented = true;
            _continuous = continuous;
            return continuous;
        }
    }

    public void Dispose()
    {
        lock (_frameLock)
            _disposed = true;
        SkUiMetalRenderLoop.Unregister(this);
    }
}

/// <summary>
/// Process-wide Apple render thread: one Metal device, command queue and <see cref="GRContext"/>, driven by a
/// <see cref="CADisplayLink"/> on its own run loop. It is paused while no surface needs frames, so an idle UI
/// costs nothing, and it keeps presenting while the main thread is busy or a UIScrollView is tracking.
/// </summary>
internal static class SkUiMetalRenderLoop
{
    private static readonly Lock Gate = new();
    private static readonly List<SkUiMetalSurface> Surfaces = [];
    private static readonly Lazy<IMTLDevice> LazyDevice = new(() =>
        MTLDevice.SystemDefault ?? throw new PlatformNotSupportedException("Metal is not available on this device."));
    private static SkUiMetalSurface[] _snapshot = [];
    private static Thread? _thread;
    private static NSThread? _nativeThread;
    private static RenderLoopTarget? _target;
    private static CADisplayLink? _link;
    private static IMTLCommandQueue? _queue;
    private static GRContext? _context;
    private static int _idleTicks;
    private static TimeSpan _lastPresent = TimeSpan.MinValue / 2;
    private static int _wakeQueued;
    private static volatile bool _suspended;
    private static NSObject? _backgroundObserver;
    private static NSObject? _foregroundObserver;

    internal static IMTLDevice Device => LazyDevice.Value;

    // Core Animation's drawable limit: 8192 px per side in the iOS Simulator ("device limit 8192") and on Apple1 / Apple2 GPUs
    // (A7, A8); 16384 on Apple3 and later and on Macs.
    // Mac Catalyst first: its build defines only MACCATALYST (and __IOS__), not IOS, but the order keeps that from mattering.
#if MACCATALYST
    private static readonly Lazy<int> LazyMaxDrawableSize = new(() =>
        Device.SupportsFamily(MTLGpuFamily.Apple3) || Device.SupportsFamily(MTLGpuFamily.Mac2) ? 16384 : 8192);
#else
    private static readonly Lazy<int> LazyMaxDrawableSize = new(() =>
        Runtime.Arch == Arch.SIMULATOR ? 8192 : Device.SupportsFamily(MTLGpuFamily.Apple3) ? 16384 : 8192);
#endif

    /// <summary>The largest drawable side, in pixels, Core Animation allocates on this device.</summary>
    internal static int MaxDrawableSize => LazyMaxDrawableSize.Value;

    internal static void Register(SkUiMetalSurface surface)
    {
        lock (Gate)
        {
            if (!Surfaces.Contains(surface))
                Surfaces.Add(surface);
            _snapshot = [.. Surfaces];
            EnsureThread();
        }
        Wake();
    }

    internal static void Unregister(SkUiMetalSurface surface)
    {
        lock (Gate)
        {
            if (Surfaces.Remove(surface))
                _snapshot = [.. Surfaces];
        }
    }

    /// <summary>Any thread: resumes the display link if it was paused.</summary>
    internal static void Wake()
    {
        if (_target is not { } target || _nativeThread is not { } thread)
            return;
        if (Interlocked.Exchange(ref _wakeQueued, 1) == 1)
            return;
        target.PerformSelector(new Selector("wake"), thread, null, false);
    }

    private static void EnsureThread()
    {
        if (_thread is not null)
            return;
        var started = new ManualResetEventSlim();
        _thread = new Thread(() => Run(started)) { IsBackground = true, Name = "SkiaUi Metal render", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        started.Wait();
        _backgroundObserver = UIApplication.Notifications.ObserveDidEnterBackground((_, _) => _suspended = true);
        _foregroundObserver = UIApplication.Notifications.ObserveWillEnterForeground((_, _) =>
        {
            _suspended = false;
            foreach (var surface in _snapshot)
                surface.RequestRender();
        });
    }

    private static void Run(ManualResetEventSlim started)
    {
        _nativeThread = NSThread.Current;
        _target = new RenderLoopTarget();
        _queue = Device.CreateCommandQueue();
        _link = CADisplayLink.Create(OnTick);
        _link.AddToRunLoop(NSRunLoop.Current, NSRunLoopMode.Common);
        started.Set();
        while (true)
        {
            using var pool = new NSAutoreleasePool();
            NSRunLoop.Current.RunUntil(NSDate.FromTimeIntervalSinceNow(1));
        }
    }

    /// <summary>Pipeline warm-up of the shared context, one step per idle tick after the first frame.</summary>
    private static readonly SkUiGpuWarmUp WarmUp = new();
    private static TimeSpan _lastBusy;

    private static void OnTick()
    {
        using var pool = new NSAutoreleasePool();
        var busy = RenderSurfaces();
        if (busy)
            _lastBusy = SkUiRenderClock.Now;
        // Idle for a while: compile the next batch of GPU pipelines, one step per tick.
        var warmingUp = !_suspended && _context is not null && !WarmUp.IsDone;
        if (!busy && warmingUp && SkUiRenderClock.Now - _lastBusy >= SkUiGpuWarmUp.IdleDelay)
        {
            try { WarmUp.RunNext(_context!, SKColorType.Bgra8888); }
            catch (Exception exception) { Debug.WriteLine($"SkiaUi GPU warm-up failed: {exception}"); }
        }
        // Pause after a short idle period (not while a warm-up is pending); Wake() resumes it from any thread.
        _idleTicks = busy ? 0 : _idleTicks + 1;
        if (_idleTicks > 2 && !warmingUp && _link is { } link)
            link.Paused = true;
    }

    /// <summary>Render thread: renders every surface that wants a frame; <c>true</c> when any did.</summary>
    private static bool RenderSurfaces()
    {
        var busy = false;
        if (!_suspended && _queue is { } queue)
        {
            var now = SkUiRenderClock.Now;
            foreach (var surface in _snapshot)
            {
                if (!surface.WantsFrame)
                    continue;
                _context ??= GRContext.CreateMetal(new GRMtlBackendContext { Device = Device, Queue = queue });
                try
                {
                    surface.RenderFrame(_context, queue, now, out var presented);
                    if (presented)
                        _lastPresent = now;
                }
                catch (Exception exception)
                {
                    Debug.WriteLine($"SkiaUi Metal render failed: {exception}");
                }
                busy = true;
            }
        }
        return busy;
    }

    private sealed class RenderLoopTarget : NSObject
    {
        [Export("wake")]
        public void WakeOnRenderThread()
        {
            Interlocked.Exchange(ref _wakeQueued, 0);
            _idleTicks = 0;
            if (_link is { } link)
                link.Paused = false;
            // Render on commit when idle: waiting for the next display-link tick would add up to a full refresh
            // period of latency to every UI-driven change. While frames are flowing (animations) the tick paces them.
            var period = _link is { Duration: > 0 } running ? TimeSpan.FromSeconds(running.Duration) : TimeSpan.FromMilliseconds(16.7);
            if (SkUiRenderClock.Now - _lastPresent >= period / 2)
            {
                using var pool = new NSAutoreleasePool();
                RenderSurfaces();
            }
        }
    }
}
#endif
