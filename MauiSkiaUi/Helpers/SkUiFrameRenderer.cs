using System.Diagnostics;
using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// Frame pipeline for one standalone root. On the UI thread it coalesces invalidation into one frame, records
/// only the dirty nodes (<see cref="SkUiRenderRecorder"/>) and commits the batch to the root's
/// <see cref="SkUiCompositor"/>. The platform surface then calls <see cref="Render"/> on its render thread
/// (Metal / GL thread; the UI thread only for software surfaces), which composites the retained tree and runs
/// render-thread animations without touching MAUI objects.
/// </summary>
internal sealed class SkUiFrameRenderer : IDisposable
{
    private readonly SkUiView _root;
    private readonly Action<Action> _dispatch;
    private readonly Action _requestRender;
    private readonly Action _beforeFrame;
    private readonly Action _presentFrame; // one delegate: a method group converts to a new one per frame request
    private readonly SkUiRenderRecorder _recorder = new();
    private readonly Lock _sizeLock = new();
    private SKSizeI _pixelSize;
    private Size _dipSize;
    private SKMatrix _surfaceMatrix = SKMatrix.Identity;
    private int _frameQueued;
    private int _repaintPending;
    private int _gate;
    private bool _committedOnce;
    private SKColor _clearColor;
    private long _frameStarted;
    private volatile bool _disposed;

    /// <param name="root">Standalone root (no drawn parent).</param>
    /// <param name="dispatch">Posts work to the UI thread.</param>
    /// <param name="requestRender">Asks the surface for a render pass (any thread).</param>
    /// <param name="beforeFrame">UI-thread hook run before recording (e.g. UI-clock animation tick).</param>
    internal SkUiFrameRenderer(SkUiView root, Action<Action> dispatch, Action requestRender, Action beforeFrame)
    {
        EnsureStandalone(root);
        _root = root;
        _dispatch = dispatch;
        _requestRender = requestRender;
        _beforeFrame = beforeFrame;
        Compositor = new SkUiCompositor(dispatch);
        _presentFrame = PresentFrame;
        root.RenderRootDirty += OnRootDirty;
        SkUiShownTracker.OnSurfaceChanged(root);
    }

    /// <summary>Retained compositor fed by this renderer.</summary>
    internal SkUiCompositor Compositor { get; }

    /// <summary>Pictures recorded so far (diagnostics / tests).</summary>
    internal int RecordedPictures => _recorder.RecordedPictures;

    /// <summary>Monotonic time used for render-thread animations when no explicit time is given (shared by every surface).</summary>
    internal TimeSpan Now => SkUiRenderClock.Now;

    internal static void EnsureStandalone(SkUiView root)
    {
        if (root.SkiaParent is not null)
            throw new InvalidOperationException("Hosted SkiaUi nodes must not create platform handlers.");
    }

    private void OnRootDirty(object? sender, EventArgs args) => RequestFrame();

    /// <summary>Schedules one UI-thread record/commit pass (coalesced).</summary>
    internal void RequestFrame()
    {
        if (_disposed)
            return;
        if (_gate > 0)
        {
            Interlocked.Exchange(ref _repaintPending, 1);
            return;
        }
        if (Interlocked.Exchange(ref _frameQueued, 1) == 0)
            _dispatch(_presentFrame);
    }

    /// <summary>UI thread: records pending changes and commits them. Also callable directly (tests, first frame).</summary>
    internal void PresentFrame()
    {
        Interlocked.Exchange(ref _frameQueued, 0);
        if (_disposed)
            return;

        _gate++;
        try
        {
            _beforeFrame();
            // A descendant's measure changed: laid out in place now, so this frame records the new layout.
            _root.RelayoutIfNeeded();
            // Labels sharing a fit group whose text changed: every member records at the group's new scale this frame.
            SkUiTextFitGroup.SettleStale();
            Interlocked.Exchange(ref _repaintPending, 0);
            if (_disposed || _root.Width <= 0 || _root.Height <= 0)
                return;
#if SKUI_DIAGNOSTICS
            var recordStarted = Stopwatch.GetTimestamp();
#endif
            // The clear color depends only on the root's own content (its fill and shape) and props (size, clip): checking it
            // builds the root's outline, so frames that change only descendants (a scroll) reuse the last one.
            if (!_committedOnce || (_root.RenderState.Dirty & (SkUiRenderDirty.Content | SkUiRenderDirty.Props)) != 0)
                _clearColor = _root.SurfaceClearColor;
            var batch = Compositor.RentBatch();
            var changed = _recorder.Sync(batch, _root, (float)_root.Width, (float)_root.Height, _clearColor, forceRoot: !_committedOnce,
                _root.SurfaceKeepsBottom);
#if SKUI_DIAGNOSTICS
            // UI-thread cost of recording this frame (stress harness metric).
            if (changed)
                _root.NoteDiagnosticRecordFrame(Stopwatch.GetElapsedTime(recordStarted).TotalMilliseconds);
#endif
            if (!changed)
                Compositor.ReturnBatch(batch);
            else
            {
                _committedOnce = true;
                Compositor.Commit(batch);
                _requestRender();
                // What screen readers read may have moved or changed with the frame.
                _root.SemanticsOwner?.Invalidate();
                // A focused text field that moved: the platform's input method follows it.
                _root.FocusManagerIfCreated?.OnFrameCommitted();
            }
        }
        finally
        {
            _gate--;
        }

        // A relayout left pending (its pass cap reached) gets the next frame too: nothing else may request one.
        if (!_disposed && (Interlocked.Exchange(ref _repaintPending, 0) != 0 || _root.RelayoutPending))
            RequestFrame();
    }

    /// <summary>
    /// Render thread: composites the latest committed frame into <paramref name="canvas"/>. Returns <c>true</c>
    /// when the surface must render again (render-thread animations or content spin are running).
    /// </summary>
    internal bool Render(SKCanvas canvas, SKImageInfo info, TimeSpan? now = null)
    {
        if (_disposed)
        {
            canvas.Clear(SKColors.Transparent);
            return false;
        }
        _frameStarted = Stopwatch.GetTimestamp();
        var needsFrame = Compositor.Render(canvas, info.Width, info.Height, now ?? SkUiRenderClock.Now);
        lock (_sizeLock)
        {
            _pixelSize = info.Size;
            _dipSize = Compositor.RootSize;
            _surfaceMatrix = Compositor.PresentedSurfaceMatrix;
        }
        return needsFrame;
    }

    /// <summary>
    /// Render thread: call after the frame started by <see cref="Render"/> was flushed / submitted / presented;
    /// records its full duration in the compositor statistics.
    /// </summary>
    internal void CompleteFrame()
    {
        if (_frameStarted != 0 && Compositor.HasContent)
            Compositor.RecordFrameStatistics(Stopwatch.GetTimestamp() - _frameStarted);
        _frameStarted = 0;
    }

    /// <summary>Test / compatibility alias for <see cref="Render"/>.</summary>
    internal void Replay(SKCanvas canvas, SKImageInfo info) => Render(canvas, info);

    /// <summary>UI thread: maps a surface-pixel touch into root DIPs and dispatches it into the tree.</summary>
    internal bool TouchPixels(SkUiTouchEvent touch) =>
        PixelsToRoot(touch.Position) is { } position && TouchRoot(touch with { Position = position });

    /// <summary>
    /// UI thread: a surface point in pixels in root DIPs, through the transform the shown frame was drawn with (the root fills the
    /// surface, or keeps its scale while its layout and the surface's size disagree); <c>null</c> before a frame was drawn.
    /// </summary>
    internal Point? PixelsToRoot(Point pixel)
    {
        SKSizeI pixels;
        Size dips;
        SKMatrix matrix;
        lock (_sizeLock)
        {
            pixels = _pixelSize;
            dips = _dipSize;
            matrix = _surfaceMatrix;
        }
        if (_disposed || pixels.Width <= 0 || pixels.Height <= 0 || dips.Width <= 0 || dips.Height <= 0 || !matrix.TryInvert(out var toRoot))
            return null;
        var point = toRoot.MapPoint((float)pixel.X, (float)pixel.Y);
        return new Point(point.X, point.Y);
    }

    /// <summary>
    /// UI thread: a surface point in DIPs (the platform view's) in root DIPs. They agree but while the shown frame keeps the
    /// root's scale against the surface's bottom (<see cref="SkUiView.SurfaceKeepsBottom"/>): the root is drawn that much lower.
    /// Kept against the top, the root is drawn at the view's own scale from its origin; filling it, the view has the root's size.
    /// </summary>
    internal Point DipsToRoot(Point point)
    {
        SKMatrix matrix;
        lock (_sizeLock)
            matrix = _surfaceMatrix;
        return matrix.ScaleY > 0 ? new Point(point.X, point.Y - matrix.TransY / matrix.ScaleY) : point;
    }

    /// <summary>
    /// UI thread: a pointer that started on the native overlay of <paramref name="overlay"/> (surface DIPs). Only the
    /// continuous gestures of the overlay's drawn ancestors see it (<see cref="SkUiPointerRouter.DispatchFromOverlay"/>).
    /// </summary>
    internal SkUiNativeGestureState TouchOverlayDips(SkUiTouchEvent touch, SkUiView overlay)
    {
        if (_disposed)
            return SkUiNativeGestureState.None;
        var position = new Point(touch.Position.X + _root.Frame.X, touch.Position.Y + _root.Frame.Y);
        if (!SkUiView.MapPoint(_root, position, out var local))
            return SkUiNativeGestureState.None;
        _root.Router.DispatchFromOverlay(touch with { Position = local }, overlay);
        return _root.Router.StateOf(touch.Id);
    }

    /// <summary>UI thread: dispatches a touch in surface DIPs (<see cref="DipsToRoot"/>).</summary>
    internal bool TouchDips(SkUiTouchEvent touch)
    {
        if (_dropsControlPress && touch.Action is (SkUiTouchAction.Pressed or SkUiTouchAction.Released))
        {
            _dropsControlPress = false;
            // The rest of the dropped pointer finds no gesture.
            if (touch.Action == SkUiTouchAction.Pressed && touch.Modifiers.HasFlag(SkUiKeyModifiers.Control))
                return true;
        }
        return TouchRoot(touch with { Position = DipsToRoot(touch.Position) });
    }

    /// <summary>UI thread: whether the drawn tree would use a wheel or trackpad delta at a surface point in DIPs (<see cref="SkUiPointerRouter.TakesWheel"/>).</summary>
    internal bool TakesWheelDips(Point point, double deltaX, double deltaY, bool isTrackpad = false) =>
        MapDips(point, out var local) && _root.Router.TakesWheel(local, deltaX, deltaY, isTrackpad);

    /// <summary>UI thread: a trackpad scroll at a surface point in DIPs ended with this velocity (<see cref="SkUiPointerRouter.WheelFling"/>).</summary>
    internal void WheelFlingDips(Point point, double velocityX, double velocityY)
    {
        if (MapDips(point, out var local))
            _root.Router.WheelFling(local, velocityX, velocityY);
    }

    /// <summary>UI thread: whether a trackpad pinch at a surface point in DIPs would reach a drawn pinch gesture (<see cref="SkUiPointerRouter.TakesPinch"/>).</summary>
    internal bool TakesPinchDips(Point point) => MapDips(point, out var local) && _root.Router.TakesPinch(local);

    /// <summary>UI thread: a step of a trackpad pinch at a surface point in DIPs (<see cref="SkUiPointerRouter.Pinch"/>).</summary>
    internal void PinchDips(GestureStatus status, Point point, double scale, double totalScale)
    {
        if (MapDips(point, out var local))
            _root.Router.Pinch(status, local, scale, totalScale);
    }

    /// <summary>UI thread: a right click at a surface point in DIPs (<see cref="SkUiPointerRouter.SecondaryClick"/>).</summary>
    internal void SecondaryClickDips(Point point)
    {
        if (MapDips(point, out var local))
            _dropsControlPress = _root.Router.SecondaryClick(local);
    }

    /// <summary>UI thread: whether a drawn text field is at a surface point in DIPs (<see cref="SkUiPointerRouter.HitsTextField"/>).</summary>
    internal bool HitsTextFieldDips(Point point) => MapDips(point, out var local) && _root.Router.HitsTextField(local);

    /// <summary>UI thread: the press of the last right click goes to another view, so the next press here is one of its own.</summary>
    internal void SecondaryClickHandedOver() => _dropsControlPress = false;

    /// <summary>
    /// The last right click was taken. macOS makes one of a Ctrl+click and delivers its press as well, which would act a second time
    /// (a text field would drop the selection its menu is for).
    /// </summary>
    private bool _dropsControlPress;

    /// <summary>A surface point in DIPs in the root's own coordinates; <c>false</c> once disposed, or when the root cannot be hit.</summary>
    private bool MapDips(Point point, out Point local)
    {
        local = default;
        if (_disposed)
            return false;
        var root = DipsToRoot(point);
        return SkUiView.MapPoint(_root, new Point(root.X + _root.Frame.X, root.Y + _root.Frame.Y), out local);
    }

    /// <summary>UI thread: dispatches a touch in root DIPs.</summary>
    private bool TouchRoot(SkUiTouchEvent touch)
    {
        if (_disposed)
            return false;
        var position = new Point(touch.Position.X + _root.Frame.X, touch.Position.Y + _root.Frame.Y);
        return SkUiView.MapPoint(_root, position, out var local)
            && _root.Touch(touch with { Position = local });
    }

    /// <summary>The tooltip at a surface point in DIPs (<see cref="SkUiPointerRouter.ToolTipAt"/>), its bounds in surface DIPs.</summary>
    internal SkUiToolTipTarget? ToolTipAtDips(Point point)
    {
        if (_disposed)
            return null;
        var position = new Point(point.X + _root.Frame.X, point.Y + _root.Frame.Y);
        return SkUiView.MapPoint(_root, position, out var local) ? ToSurface(_root.Router.ToolTipAt(local)) : null;
    }

    /// <summary>The hovered tooltip (<see cref="SkUiPointerRouter.HoveredToolTip"/>), its bounds in surface DIPs.</summary>
    internal SkUiToolTipTarget? HoveredToolTip => _disposed ? null : ToSurface(_root.Router.HoveredToolTip);

    private SkUiToolTipTarget? ToSurface(SkUiToolTipTarget? target)
    {
        if (target is not { } value)
            return null;
        var bounds = SkUiView.MapRectToParent(_root, value.Bounds);
        return value with { Bounds = new Rect(bounds.X - _root.Frame.X, bounds.Y - _root.Frame.Y, bounds.Width, bounds.Height) };
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _root.RenderRootDirty -= OnRootDirty;
        SkUiShownTracker.OnSurfaceChanged(_root);
        _root.AnimationClock.StopAll();
        Compositor.Dispose();
        _recorder.Dispose();
        // Retained pictures are gone; a future surface must record the whole tree again.
        SkUiRenderInvalidation.ResetSubtree(_root);
        lock (_sizeLock)
        {
            _pixelSize = default;
            _dipSize = default;
            _surfaceMatrix = SKMatrix.Identity;
        }
    }
}
