#if ANDROID
using Android.Content;
using Android.Opengl;
using Android.Views;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using SkiaSharp.Views.Android;

namespace MauiSkiaUi.Surfaces;

/// <summary>
/// GPU surface for Android: a translucent <see cref="GLTextureView"/> whose own GL thread composites the
/// retained tree (render-on-demand, continuous only while render-thread animations run). The UI thread only
/// records and commits; it never blocks on GL. Touches are delivered on the UI thread in DIPs.
/// </summary>
internal sealed class SkUiGlTextureView : GLTextureView
{
    private readonly Renderer _renderer;
    private readonly float _density;

    public SkUiGlTextureView(Context context) : base(context)
    {
        _density = context.Resources?.DisplayMetrics?.Density ?? 1;
        SetEGLContextClientVersion(2);
        SetEGLConfigChooser(8, 8, 8, 8, 0, 8);
        _renderer = new Renderer(this);
        SetRenderer(_renderer);
        SetOpaque(false);
        RenderMode = global::Android.Opengl.Rendermode.WhenDirty;
    }

    /// <summary>Renderer that composites into this surface (read on the GL thread).</summary>
    internal SkUiFrameRenderer? FrameRenderer
    {
        get => _renderer.FrameRenderer;
        set
        {
            // The texture view scales its buffer, which can lag behind the view, to the view's size.
            if (value is not null)
                value.Compositor.ScalesFrameToView = true;
            _renderer.FrameRenderer = value;
            RequestRender();
        }
    }

    /// <summary>
    /// UI thread, after a commit: gets it drawn, at once or, while a render-thread motion draws every refresh, by the motion's
    /// next frame (<see cref="SkUiFramePacer"/>).
    /// </summary>
    internal void RequestCommitRender() => _renderer.Pacer.OnCommit();

    /// <summary>UI thread: raw touches in DIPs; <c>true</c> keeps receiving the gesture.</summary>
    internal Func<SkUiTouchEvent, bool>? TouchHandler { get; set; }

    /// <summary>Whether drawn gestures want the touch (keeps native parents such as a ScrollView from intercepting).</summary>
    internal Func<SkUiNativeGestureState>? NativeGestureState { get; set; }

    private bool _disallowingIntercept;

    public override bool OnTouchEvent(MotionEvent? e)
    {
        var handled = HandleTouch(e);
        if (e is not null)
            SyncNativeParent(e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel);
        return handled;
    }

    /// <summary>
    /// While a drawn continuous gesture may still claim (or owns) the touch, native ancestors must not intercept it;
    /// once none can (e.g. a drawn scroller at its edge), the request is dropped so the native parent can take over.
    /// </summary>
    private void SyncNativeParent(bool ended)
    {
        var disallow = !ended && NativeGestureState?.Invoke() is SkUiNativeGestureState.Pending or SkUiNativeGestureState.Claimed;
        if (disallow == _disallowingIntercept)
            return;
        _disallowingIntercept = disallow;
        Parent?.RequestDisallowInterceptTouchEvent(disallow);
    }

    private bool HandleTouch(MotionEvent? e)
    {
        if (e is null || TouchHandler is not { } touch)
            return false;
        var time = TimeSpan.FromMilliseconds(e.EventTime);
        var masked = e.ActionMasked;
        switch (masked)
        {
            case MotionEventActions.Down:
                // Not handled: let native parents (e.g. a MAUI ScrollView) take the gesture.
                return touch(Event(e, e.ActionIndex, SkUiTouchAction.Pressed, time));
            case MotionEventActions.PointerDown:
                touch(Event(e, e.ActionIndex, SkUiTouchAction.Pressed, time));
                return true;
            case MotionEventActions.Move:
                for (var index = 0; index < e.PointerCount; index++)
                    touch(Event(e, index, SkUiTouchAction.Moved, time));
                return true;
            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
                touch(Event(e, e.ActionIndex, SkUiTouchAction.Released, time));
                return true;
            case MotionEventActions.Cancel:
                for (var index = 0; index < e.PointerCount; index++)
                    touch(Event(e, index, SkUiTouchAction.Cancelled, time));
                return true;
            default:
                return false;
        }
    }

    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e is not null && e.ActionMasked == MotionEventActions.Scroll && TouchHandler is { } touch)
        {
            var (x, y) = WheelDeltas(e);
            if (x != 0 || y != 0)
                return touch(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, new Point(e.GetX() / _density, e.GetY() / _density),
                    TimeSpan.FromMilliseconds(e.EventTime), y, x));
        }
        return base.OnGenericMotionEvent(e);
    }

    /// <summary>
    /// An <c>ACTION_SCROLL</c> event as SkiaUi wheel deltas in DIPs (positive towards the start): one wheel notch is about
    /// 64 DIPs; positive AXIS_VSCROLL scrolls the content up, positive AXIS_HSCROLL scrolls it to the right. Shift turns a
    /// vertical wheel horizontal, as on Windows.
    /// </summary>
    internal static (double X, double Y) WheelDeltas(MotionEvent e)
    {
        var (x, y) = (-e.GetAxisValue(Axis.Hscroll) * 64, e.GetAxisValue(Axis.Vscroll) * 64);
        return x == 0 && e.MetaState.HasFlag(MetaKeyStates.ShiftOn) ? (y, 0) : (x, y);
    }

    private SkUiTouchEvent Event(MotionEvent e, int index, SkUiTouchAction action, TimeSpan time) =>
        new(e.GetPointerId(index), action, new Point(e.GetX(index) / _density, e.GetY(index) / _density), time,
            Device: SkUiPointerDevices.From(e, index))
        {
            Buttons = (e.ButtonState.HasFlag(MotionEventButtonState.Secondary) ? SkUiPointerButtons.Secondary : 0)
                | (e.ButtonState.HasFlag(MotionEventButtonState.Tertiary) ? SkUiPointerButtons.Middle : 0),
            Modifiers = SkUiPointerDevices.ModifiersFrom(e.MetaState)
        };

    private sealed class Renderer : SKGLTextureViewRenderer, GLTextureView.IRenderer
    {
        private readonly SkUiGlTextureView _owner;
        private VsyncCallback? _vsync; // created by the first motion, on the GL thread

        internal volatile SkUiFrameRenderer? FrameRenderer;

        internal Renderer(SkUiGlTextureView owner)
        {
            _owner = owner;
            Pacer = new SkUiFramePacer(owner.RequestRender, () => SkUiVsync.Post(_vsync ??= new VsyncCallback(this)));
        }

        internal SkUiFramePacer Pacer { get; }

        /// <summary>
        /// The surface was resized (a rotation): the next frame rebuilds the render target on whatever framebuffer is bound.
        /// Skia leaves its own offscreen framebuffers bound after drawing into them (the GPU warm-up, layers, filters), so
        /// every frame after the resize would draw offscreen and the view would stay empty. The window surface is always
        /// framebuffer 0; Skia is told its cached GL state changed.
        /// </summary>
        void GLTextureView.IRenderer.OnSurfaceChanged(Javax.Microedition.Khronos.Opengles.IGL10 gl, int width, int height)
        {
            global::Android.Opengl.GLES20.GlBindFramebuffer(global::Android.Opengl.GLES20.GlFramebuffer, 0);
            GRContext?.ResetContext();
            // The next frame is the first at this size and brings no commit: no warm-up step may run before it is shown.
            _warmUp.NoteFrame(SkUiRenderClock.Now);
            OnSurfaceChanged(gl, width, height);
        }

        /// <summary>
        /// The surface goes away (the view left the window, or its surface texture was destroyed, e.g. when the system
        /// trims hardware resources): Skia deletes its GL objects while this thread's context is still current. The base
        /// disposes the <see cref="GRContext"/> with <c>AbandonContext()</c>, which leaves every buffer, texture and
        /// program to <c>eglDestroyContext</c>; drivers that keep client-side copies (the emulator's gfxstream) then hold
        /// them in the app's native heap for good, up to a few MB per page visit (#235). A frame after a lost surface
        /// creates a new context, as before. When the context cannot take GL calls (none is current after a surface
        /// recreate whose <c>eglMakeCurrent</c> failed, or it was lost), it is only abandoned, as the base does: Skia's
        /// guidance for a lost context.
        /// Works around SkiaSharp's renderer (https://github.com/dotnet/SkiaSharp/issues/6098): once
        /// <c>SKGLTextureViewRenderer.OnSurfaceDestroyed</c> releases the resources itself, this re-implementation can go.
        /// </summary>
        void GLTextureView.IRenderer.OnSurfaceDestroyed()
        {
            try
            {
                if (IsContextUsable())
                    GRContext?.AbandonContext(releaseResources: true);
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"SkiaUi GL resource release failed: {exception}");
            }
            OnSurfaceDestroyed();
        }

        /// <summary>
        /// Whether a context is current on this thread and still takes GL calls: binding the current display, surfaces and
        /// context again is cheap, and fails (<c>EGL_CONTEXT_LOST</c>) when the context was lost.
        /// </summary>
        private static bool IsContextUsable()
        {
            var context = EGL14.EglGetCurrentContext();
            if (context is null || context.Equals(EGL14.EglNoContext))
                return false;
            var display = EGL14.EglGetCurrentDisplay();
            var draw = EGL14.EglGetCurrentSurface(EGL14.EglDraw);
            var read = EGL14.EglGetCurrentSurface(EGL14.EglRead);
            return display is not null && EGL14.EglMakeCurrent(display, draw, read, context);
        }

        protected override void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
        {
            Pacer.BeginFrame();
            var renderer = FrameRenderer;
            try
            {
                if (renderer is null)
                    e.Surface.Canvas.Clear(SKColors.Transparent);
                else
                    DrawFrame(renderer, e);
            }
            finally
            {
                Pacer.EndFrame(renderer?.Compositor);
            }
        }

        private void DrawFrame(SkUiFrameRenderer renderer, SKPaintGLSurfaceEventArgs e)
        {
            // Requested to run the warm-up (see ScheduleWarmUp); a commit may still have come with it.
            var warmUpTurn = Interlocked.Exchange(ref _warmUpTurn, 0) == 1;
            var target = e.BackendRenderTarget;
            var info = new SKImageInfo(target.Width, target.Height, e.ColorType, SKAlphaType.Premul);
            // GL thread: composite only; continuous frames while render-thread animations run, paced by vsync.
            var continuous = renderer.Render(e.Surface.Canvas, info);
            // Flush here (the base flushes again, cheaply) so statistics include GPU command submission.
            e.Surface.Flush();
            renderer.CompleteFrame();
            // Every frame, also while a motion runs: the idle time starts at the last one that was not the warm-up's own.
            var due = _warmUp.IsDueAfterFrame(renderer.Compositor, warmUpTurn, SkUiRenderClock.Now);
            // Once the surface has drawn nothing new for a while: compile the next batch of GPU pipelines of this view's GL
            // context (one turn per frame), so the first scroll or animation does not stall on them.
            if (!continuous && !_warmUp.IsDone && e.Surface.Context is { } context)
            {
                if (due)
                {
                    try { _warmUp.RunTurn(context, e.ColorType); }
                    catch (Exception exception) { System.Diagnostics.Debug.WriteLine($"SkiaUi GPU warm-up failed: {exception}"); }
                }
                if (!_warmUp.IsDone)
                    ScheduleWarmUp(due);
            }
        }

        private readonly SkUiGpuWarmUp _warmUp = new();
        private int _warmUpTurn;
        private int _warmUpScheduled;

        /// <summary>Requests a warm-up turn: on the next vsync while warming up, else after the idle delay.</summary>
        private void ScheduleWarmUp(bool next)
        {
            if (Interlocked.Exchange(ref _warmUpScheduled, 1) == 1)
                return;
            void Turn()
            {
                Interlocked.Exchange(ref _warmUpScheduled, 0);
                Interlocked.Exchange(ref _warmUpTurn, 1);
                Pacer.RequestFrame();
            }
            if (next)
                _owner.Post(Turn);
            else
                _owner.PostDelayed(Turn, (long)SkUiGpuWarmUp.IdleDelay.TotalMilliseconds);
        }

        private sealed class VsyncCallback(Renderer renderer) : Java.Lang.Object, Choreographer.IFrameCallback
        {
            public void DoFrame(long frameTimeNanos) => renderer.Pacer.OnVsync();
        }
    }
}
#endif
