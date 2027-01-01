#if ANDROID || IOS || MACCATALYST || WINDOWS
using System.Diagnostics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
#if ANDROID
using MauiSkiaUi.Surfaces;
using PlatformView = Android.Views.View;
#elif IOS || MACCATALYST
using MauiSkiaUi.Surfaces;
using PlatformView = UIKit.UIView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#endif

namespace MauiSkiaUi;

/// <summary>
/// Owns one drawn surface for a standalone <see cref="SkUiView"/> root.
/// <para>
/// Threading: the UI thread only records dirty nodes and commits them (<see cref="SkUiFrameRenderer"/>).
/// With <see cref="SkUiView.HwAccelerated"/>, compositing, rasterization and composite-time animations run
/// on a render thread — a shared Metal render thread on iOS / Mac Catalyst, the GL thread of a
/// <c>GLTextureView</c> on Android — so they keep going while the UI thread is busy. Software surfaces
/// (and Windows) composite on the UI thread.
/// </para>
/// </summary>
public sealed class SkUiViewHandler : ViewHandler<SkUiView, PlatformView>
{
    private readonly Stopwatch _clockTime = new();
    private TimeSpan _clockOffset;
    private SkUiFrameRenderer? _renderer;
    private SkUiOverlayContainer? _container;
    private SkUiUiTicker? _ticker;
    private View? _mauiSurface;
    private int _invalidateQueued;
#if ANDROID
    private SkUiGlTextureView? _gpu;
#elif IOS || MACCATALYST
    private SkUiMetalView? _gpu;
#endif

#if ANDROID || IOS || MACCATALYST
    /// <summary>MAUI's properties that take a view, or a view with all in it, out of the accessibility tree. Before the mapper, which is made from it.</summary>
    private static readonly string[] AutomationInTreeProperties =
        [AutomationProperties.IsInAccessibleTreeProperty.PropertyName, AutomationProperties.ExcludedWithChildrenProperty.PropertyName];
#endif

    private static readonly IPropertyMapper<SkUiView, SkUiViewHandler> SkiaMapper = CreateMapper();

    /// <summary>Creates a handler using normal MAUI sizing and Skia-owned drawing properties.</summary>
    public SkUiViewHandler() : base(SkiaMapper, SkiaCommandMapper) { }

#if WINDOWS
    /// <summary>
    /// Whether the root needs MAUI's <c>WrapperView</c> around its native container: for a <see cref="VisualElement.Shadow"/> only.
    /// MAUI also wraps a view for its <see cref="VisualElement.Clip"/> (a Composition geometric clip on the wrapped element's
    /// hand-off visual), which WinUI fails to apply to the overlay container: <c>E_NOINTERFACE</c> from
    /// <c>HWCompTreeNodeWinRT::UpdateVisualClipAndTransform</c>, a fail-fast of the app (0xC000027B), seen with a rounded
    /// popup's content. The root's clip is drawn instead: the compositor clips the drawn tree to it, as any view's. The Clip
    /// mapper and the Frame command keep it off a wrapper kept for a shadow too. Null-safe: queried while the handler disconnects.
    /// </summary>
    public override bool NeedsContainer => ((IViewHandler)this).VirtualView?.Shadow is not null;
#endif

    /// <summary>
    /// Diagnostics (leak tests): what this handler currently owns besides its platform view — renderer, compositor,
    /// platform surfaces, overlay container. All of it must be collectable once the handler is disconnected.
    /// </summary>
    internal IEnumerable<(object Instance, string Label)> GetOwnedObjects()
    {
        if (_renderer is { } renderer)
        {
            yield return (renderer, nameof(SkUiFrameRenderer));
            yield return (renderer.Compositor, nameof(Rendering.SkUiCompositor));
        }
        if (_container is not null)
            yield return (_container, nameof(SkUiOverlayContainer));
        if (_ticker is not null)
            yield return (_ticker, nameof(SkUiUiTicker));
        if (_mauiSurface is { } surface)
        {
            yield return (surface, $"{surface.GetType().Name} (MAUI surface)");
            if (surface.Handler is { } surfaceHandler)
            {
                yield return (surfaceHandler, $"{surfaceHandler.GetType().Name} (MAUI surface)");
                if (surfaceHandler.PlatformView is { } surfaceView)
                    yield return (surfaceView, $"{surfaceView.GetType().Name} (MAUI surface)");
            }
        }
#if ANDROID
        if (_gpu is not null)
            yield return (_gpu, nameof(SkUiGlTextureView));
#elif IOS || MACCATALYST
        if (_gpu is not null)
        {
            yield return (_gpu, nameof(SkUiMetalView));
            yield return (_gpu.Surface, nameof(SkUiMetalSurface));
        }
#endif
    }

    private static readonly CommandMapper<SkUiView, SkUiViewHandler> SkiaCommandMapper = new(ViewCommandMapper)
    {
#if WINDOWS
        [nameof(IView.InvalidateMeasure)] = static (handler, _, _) => handler.InvalidateNativeMeasure(),
        // MAUI's Frame command applies Clip and Shadow to the WrapperView after every arrange; a root's clip is drawn only (see
        // NeedsContainer), so a wrapper kept for a Shadow gets the shadow alone.
        [nameof(IView.Frame)] = static (handler, view, _) => handler.ContainerView?.UpdateShadow(view),
#endif
    };

#if WINDOWS
    /// <summary>
    /// MAUI only invalidates the container itself, whose native desired size never changes, so WinUI never re-measured
    /// the MAUI panel that measures this root (cross-platform): WidthRequest / HeightRequest / content size changes of
    /// drawn children had no effect. Invalidate up to (and including) the nearest MAUI layout / content panel.
    /// </summary>
    private void InvalidateNativeMeasure()
    {
        for (var element = PlatformView as Microsoft.UI.Xaml.UIElement; element is not null;
             element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element) as Microsoft.UI.Xaml.UIElement)
        {
            element.InvalidateMeasure();
            element.InvalidateArrange();
            if (!ReferenceEquals(element, PlatformView) && element is LayoutPanel or ContentPanel)
                break;
        }
    }
#endif

    private static IPropertyMapper<SkUiView, SkUiViewHandler> CreateMapper()
    {
        var mapper = new PropertyMapper<SkUiView, SkUiViewHandler>(ViewMapper);
        // Background / opacity / transforms of the root are drawn inside the surface by the compositor,
        // not applied to the native container. The view already requests a frame when they change.
        foreach (var property in SkUiView.SurfaceDrawnProperties)
            mapper[property] = static (handler, _) => handler.QueueFrame();
        // The root's semantics are part of the drawn tree's (SkUiSemanticsTree). Mapped onto the native container, they would
        // make it a single element (iOS) hiding the drawn elements.
        // With accessibility off for the surface, they apply to the native view, as for any MAUI view.
        mapper[nameof(IView.Semantics)] = static (handler, view) =>
        {
            if (handler.IsAccessibilityActive)
                SkUiSemantics.Invalidate(view);
            else
                ViewHandler.MapSemantics(handler, view);
        };
        mapper[nameof(SkUiView.IsAccessibilityEnabled)] = static (handler, _) => handler.UpdateAccessibility();
#if ANDROID || IOS || MACCATALYST
        // "In the accessible tree" is said of the root alone (the tree reads it), while MAUI says it of the native container. On Android one
        // that is not important sends services no event of what it draws (TalkBack could not go to a popup's rows); on Apple a container
        // that is an element hides the drawn ones.
        foreach (var property in AutomationInTreeProperties)
            mapper[property] = (handler, view) =>
            {
                if (handler.IsAccessibilityActive)
                    handler.UpdateContainerInTree(view);
                else
                    ViewMapper.GetProperty(property)?.Invoke(handler, view);
            };
#endif
#if IOS || MACCATALYST || WINDOWS
        // The surface shows the root's tooltip as any drawn view's (where no drawn view with its own is under the pointer);
        // on the native container it would cover the drawn views' tooltips.
        mapper[nameof(IToolTipElement.ToolTip)] = static (_, _) => { };
#endif
#if WINDOWS
        // The root's clip is drawn (see NeedsContainer), never given to MAUI's WrapperView; a container MAUI made for the clip goes.
        mapper[nameof(IView.Clip)] = static (handler, _) =>
        {
            if (handler.HasContainer != handler.NeedsContainer)
                handler.UpdateValue(nameof(IViewHandler.ContainerView));
        };
        // The drawn tree mirrors itself for RTL. WinUI FlowDirection (inherited through the XAML tree) would mirror
        // the surface's pixels on top of that (mirrored text, LTR order), so the container stays LeftToRight.
        mapper[nameof(IView.FlowDirection)] = static (handler, _) =>
            handler.PlatformView.FlowDirection = Microsoft.UI.Xaml.FlowDirection.LeftToRight;
#endif
        return mapper;
    }

#if ANDROID || IOS || MACCATALYST
    /// <summary>Hides the container from services only when the root is hidden with all in it.</summary>
    private void UpdateContainerInTree(SkUiView view)
    {
        if (_container is not { } container)
            return;
        var isExcluded = AutomationProperties.GetExcludedWithChildren(view) == true;
#if ANDROID
        container.ImportantForAccessibility = isExcluded ? Android.Views.ImportantForAccessibility.NoHideDescendants : Android.Views.ImportantForAccessibility.Auto;
#else
        container.IsAccessibilityElement = false;
        container.AccessibilityElementsHidden = isExcluded;
#endif
    }
#endif

    /// <summary>Diagnostics (device tests): the MAUI SkiaSharp view drawing this root, or <c>null</c> with a GPU surface.</summary>
    internal View? MauiSurface => _mauiSurface;

    /// <summary>Compositor statistics of this surface, with its UI-thread animation frames.</summary>
    internal SkUiRenderStatistics RenderStatistics
    {
        get
        {
            var toMs = 1000.0 / Stopwatch.Frequency;
            return (_renderer?.Compositor.Statistics ?? default) with
            {
                UiFrames = _uiFrames,
                UiAverageMilliseconds = _uiFrames == 0 ? 0 : _uiTicks * toMs / _uiFrames,
                UiMaxMilliseconds = _uiMaxTicks * toMs
            };
        }
    }

    /// <summary>Pictures recorded and content shadows rasterized / drawn live on this surface since it was created.</summary>
    internal SkUiRenderCounters RenderCounters => _renderer is { } renderer
        ? new SkUiRenderCounters(renderer.RecordedPictures, renderer.Compositor.ShadowRasterizations, renderer.Compositor.LiveShadows)
        : default;

    /// <summary>The compositor of this surface (diagnostics), or <c>null</c> before the surface exists.</summary>
    internal Rendering.SkUiCompositor? Compositor => _renderer?.Compositor;

    /// <summary>Clears <see cref="RenderStatistics"/>.</summary>
    internal void ResetRenderStatistics()
    {
        _renderer?.Compositor.ResetStatistics();
        _uiFrames = _uiTicks = _uiMaxTicks = 0;
    }

    private long _uiFrames;
    private long _uiTicks;
    private long _uiMaxTicks;

    /// <summary>True when compositing runs on a dedicated render thread (GPU surface on Apple / Android).</summary>
    internal bool RendersOffUiThread
    {
        get
        {
#if ANDROID || IOS || MACCATALYST
            return _gpu is not null;
#else
            return false;
#endif
        }
    }

    /// <inheritdoc />
    protected override PlatformView CreatePlatformView()
    {
        SkUiFrameRenderer.EnsureStandalone(VirtualView);
        PlatformView surfaceNative;
#if ANDROID
        if (VirtualView.HwAccelerated)
        {
            _gpu = new SkUiGlTextureView(MauiContext!.Context!) { TouchHandler = OnSurfaceTouch, NativeGestureState = GetNativeGestureState };
            surfaceNative = _gpu;
        }
        else
            surfaceNative = CreateMauiSurface(gpu: false);
#elif IOS || MACCATALYST
        if (VirtualView.HwAccelerated)
        {
            _gpu = new SkUiMetalView
            {
                TouchHandler = WeakTouchHandler(WeakSelf), NativeGestureState = WeakNativeGestureState(WeakSelf), NativeTapState = WeakNativeTapState(WeakSelf)
            };
            surfaceNative = _gpu;
        }
        else
            surfaceNative = CreateMauiSurface(gpu: false);
#else
        surfaceNative = CreateMauiSurface(gpu: VirtualView.HwAccelerated);
#endif
        AttachHover(surfaceNative);
#if ANDROID
        _container = new SkUiOverlayContainer(MauiContext!.Context!) { LaidOut = OnContainerLaidOut };
        _container.AddView(surfaceNative);
#elif IOS || MACCATALYST
        _container = new SkUiOverlayContainer();
        _container.AddSubview(surfaceNative);
        // Weak: the views retain the recognizers natively.
        SkUiMouseInput.AddTo(_container, surfaceNative, WeakRenderer(WeakSelf));
#elif WINDOWS
        _container = new SkUiOverlayContainer { FlowDirection = Microsoft.UI.Xaml.FlowDirection.LeftToRight };
        _container.Children.Add(surfaceNative);
#endif
        AttachAccessibility(surfaceNative);
        return _container!;
    }

#if WINDOWS
    // SKSwapChainPanel's first frame calls GRGlInterface.Create(). Skia's Windows path (GrGLInterfaces::MakeWin)
    // loads opengl32.dll, keeps pointers into it and frees it again; once nothing else holds opengl32 it unloads and
    // the next GPU panel calls into the unloaded module (native crash, fail-fast). Keep it loaded for the process.
    private static readonly Lazy<nint> _openGlPin = new(() =>
        System.Runtime.InteropServices.NativeLibrary.TryLoad("opengl32.dll", out var handle) ? handle : 0);
#endif

    /// <summary>MAUI SkiaSharp view composited on the UI thread (software, and Windows GPU).</summary>
    private PlatformView CreateMauiSurface(bool gpu)
    {
        if (gpu)
        {
#if WINDOWS
            _ = _openGlPin.Value;
#endif
            var view = new SKGLView { EnableTouchEvents = true, IgnorePixelScaling = false };
            view.PaintSurface += OnMauiGpuPaint;
            view.Touch += OnMauiTouch;
            _mauiSurface = view;
        }
        else
        {
            var view = new SKCanvasView { EnableTouchEvents = true, IgnorePixelScaling = false };
            view.PaintSurface += OnMauiSoftwarePaint;
            view.Touch += OnMauiTouch;
            _mauiSurface = view;
        }
        // No MAUI Parent: the surface would take the root's effective visibility (MAUI 10.0.120+) and IsEnabled once and
        // keep them, since MAUI propagates them through visual children and the surface is not one (#69: blank when
        // created under a hidden ancestor; no touches on Android under a disabled one). The root's native container shows
        // and hides it (and blocks input for InputTransparent); the drawn tree handles IsEnabled, as on GPU surfaces.
        var platformSurface = _mauiSurface.ToPlatform(MauiContext!);
#if IOS || MACCATALYST
        // Same native-ancestor coordination as the Metal view. SkiaSharp's own touch recognizer is disabled; our
        // deliverer feeds the drawn tree and then updates the gate, in a fixed order.
        if (_mauiSurface is SKCanvasView canvasView)
            canvasView.EnableTouchEvents = false;
        else if (_mauiSurface is SKGLView glView)
            glView.EnableTouchEvents = false;
        _mauiGate = new SkUiNativeGestureGate();
        _mauiTapGate = new SkUiNativeGestureGate(taps: true);
        _mauiDeliverer = new SkUiTouchDeliverer(_mauiGate, _mauiTapGate)
        {
            TouchHandler = WeakTouchHandler(WeakSelf), NativeGestureState = WeakNativeGestureState(WeakSelf), NativeTapState = WeakNativeTapState(WeakSelf)
        };
        platformSurface.AddGestureRecognizer(_mauiGate);
        platformSurface.AddGestureRecognizer(_mauiTapGate);
        platformSurface.AddGestureRecognizer(_mauiDeliverer);
        platformSurface.UserInteractionEnabled = true;
#endif
#if WINDOWS
        if (gpu)
            platformSurface.Unloaded += OnGpuPanelUnloaded;
        // After SkiaSharp's own handlers (handledEventsToo): the arena has seen the sample by then.
        platformSurface.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent,
            new Microsoft.UI.Xaml.Input.PointerEventHandler(OnSurfacePointerMoved), true);
        platformSurface.AddHandler(Microsoft.UI.Xaml.UIElement.PointerCaptureLostEvent,
            new Microsoft.UI.Xaml.Input.PointerEventHandler(OnSurfacePointerCaptureLost), true);
        platformSurface.AddHandler(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent,
            new Microsoft.UI.Xaml.Input.PointerEventHandler(OnSurfaceWheel), true);
#endif
        return platformSurface;
    }

#if WINDOWS
    /// <summary>Wheel and touchpad scrolling on the surface, with both axes (SkiaSharp reports one delta without its axis).</summary>
    private void OnSurfaceWheel(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (args.Handled || sender is not Microsoft.UI.Xaml.UIElement element)
            return;
        // WinUI positions are in DIPs relative to the surface.
        var point = args.GetCurrentPoint(element);
        var (x, y) = SkUiOverlayContainer.WheelDeltas(point, args.KeyModifiers);
        args.Handled = _renderer?.TouchDips(new(point.PointerId, SkUiTouchAction.Wheel,
            new Point(point.Position.X, point.Position.Y), null, y, x)) == true;
    }
#endif

#if IOS || MACCATALYST
    private SkUiNativeGestureGate? _mauiGate;
    private SkUiNativeGestureGate? _mauiTapGate;
    private SkUiTouchDeliverer? _mauiDeliverer;
#endif

#if WINDOWS
    /// <summary>Touch / pen pointers handed to an ancestor ScrollViewer (DirectManipulation) during this contact.</summary>
    private readonly HashSet<uint> _handedOver = [];
    private readonly Dictionary<long, Point> _lastTouchPixels = [];

    /// <summary>
    /// Native-parent coordination, like Android's intercept release: once no drawn gesture wants the touch (past the
    /// slop, nothing claimed — e.g. a drawn list at its end, a vertical drag on a carousel), give the pointer to the
    /// ancestor ScrollViewer. SkiaSharp captures every handled pointer and sets ManipulationMode = All, so
    /// DirectManipulation would otherwise never start from a drawn surface. Mouse drags never pan a ScrollViewer.
    /// </summary>
    private void OnSurfacePointerMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        var pointer = args.Pointer;
        if (pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse || !pointer.IsInContact
            || _handedOver.Contains(pointer.PointerId) || GetNativeGestureState() != SkUiNativeGestureState.None)
            return;
        _handedOver.Add(pointer.PointerId); // one attempt per contact
        var element = (Microsoft.UI.Xaml.UIElement)sender;
        if (!HasScrollViewerAncestor(element))
            return; // nothing native to hand over to
        // SkiaSharp set ManipulationMode = All and captured the pointer on press; both keep DirectManipulation off.
        var mode = element.ManipulationMode;
        _handingOver = pointer.PointerId;
        element.ManipulationMode = Microsoft.UI.Xaml.Input.ManipulationModes.System;
        element.ReleasePointerCapture(pointer);
        var started = Microsoft.UI.Xaml.UIElement.TryStartDirectManipulation(pointer);
        _handingOver = null;
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"handover pointer {pointer.PointerId} to native ScrollViewer: {(started ? "started" : "failed, kept drawn")}");
        if (started)
        {
            CancelDrawnPointer(pointer.PointerId);
            return;
        }
        // Not taken: keep the drawn gesture as it was (capture, so the release still arrives here).
        element.ManipulationMode = mode;
        element.CapturePointer(pointer);
    }

    /// <summary>The pointer whose capture this handler releases itself during a handover attempt.</summary>
    private uint? _handingOver;

    private static bool HasScrollViewerAncestor(Microsoft.UI.Xaml.DependencyObject element)
    {
        for (var parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element); parent is not null;
             parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
            if (parent is Microsoft.UI.Xaml.Controls.ScrollViewer { ScrollableHeight: > 0 } or Microsoft.UI.Xaml.Controls.ScrollViewer { ScrollableWidth: > 0 })
                return true;
        return false;
    }

    /// <summary>
    /// The surface lost a contact that is still down (DirectManipulation took it, another element captured it, a system
    /// gesture): SkiaSharp reports nothing, so the drawn gesture never ended. The scroll gesture then kept tracking the
    /// lost pointer, ignored new drags and kept overlays frozen. Cancel it in the drawn tree. After a normal release
    /// the pointer is no longer tracked (PointerReleased comes first), so this does nothing.
    /// </summary>
    private void OnSurfacePointerCaptureLost(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        var id = args.Pointer.PointerId;
        if (_handingOver == id)
            return;
        if (SkUiDiagnostics.TraceOn && _lastTouchPixels.ContainsKey(id))
            SkUiDiagnostics.Write($"capture lost for active pointer {id} ({args.Pointer.PointerDeviceType}) -> cancel drawn gesture");
        CancelDrawnPointer(id);
    }

    private void CancelDrawnPointer(uint id)
    {
        if (_lastTouchPixels.Remove(id, out var position))
            _renderer?.TouchPixels(new(id, SkUiTouchAction.Cancelled, position));
    }

    private bool _reloadingGpuPanel;

    /// <summary>
    /// WinUI can raise a stale Unloaded (from an earlier removal, e.g. while MAUI wraps a Border's content) after the
    /// panel was loaded again. SKSwapChainPanel then disposes its GL context and ignores every Invalidate, so a surface
    /// created on a page that is already shown stayed blank. Reload the panel once so it recreates its context.
    /// </summary>
    private void OnGpuPanelUnloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
    {
        if (_reloadingGpuPanel || sender is not Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true } panel
            || _container is not { } container || !container.Children.Contains(panel))
            return;
        _reloadingGpuPanel = true;
        container.Children.Remove(panel);
        container.DispatcherQueue.TryEnqueue(() =>
        {
            _reloadingGpuPanel = false;
            if (ReferenceEquals(_container, container) && !container.Children.Contains(panel))
                container.Children.Insert(0, panel);
        });
    }
#endif

#if ANDROID
    /// <summary>The size MAUI last arranged the root to (DIPs); negative before its first arrange.</summary>
    private Size _mauiArrangedSize = new(-1, -1);

    /// <summary>The root is being laid out for its container (<see cref="OnContainerLaidOut"/>): the native view keeps its place.</summary>
    private bool _arrangingForContainer;

    /// <summary>DIPs by which the container's size may differ from MAUI's arrange (pixel rounding) before the root is laid out for it.</summary>
    private const double ContainerSizeTolerance = 1;

    /// <inheritdoc />
    public override void PlatformArrange(Rect rect)
    {
        if (_arrangingForContainer)
            return;
        _mauiArrangedSize = rect.Size;
        base.PlatformArrange(rect);
    }

    /// <summary>
    /// The container was laid out at a size MAUI did not arrange the root to: a native parent that is no MAUI layout (Shell's
    /// flyout content sits directly in a CoordinatorLayout) sizes it without measuring or arranging the drawn root. Lay the
    /// root out at that size, as MAUI's own layout views do in OnLayout; otherwise its tree is never laid out and draws nothing.
    /// </summary>
    private void OnContainerLaidOut(int left, int top, int right, int bottom)
    {
        if (_arrangingForContainer || _container?.Context is not { } context)
            return;
        var size = new Size(context.FromPixels(right - left), context.FromPixels(bottom - top));
        if (size.Width <= 0 || size.Height <= 0
            || (Math.Abs(size.Width - _mauiArrangedSize.Width) < ContainerSizeTolerance && Math.Abs(size.Height - _mauiArrangedSize.Height) < ContainerSizeTolerance))
            return;
        _arrangingForContainer = true;
        try
        {
            IView view = VirtualView;
            view.Measure(size.Width, size.Height);
            view.Arrange(new Rect(context.FromPixels(left), context.FromPixels(top), size.Width, size.Height));
        }
        finally
        {
            _arrangingForContainer = false;
        }
    }
#endif

#if IOS || MACCATALYST
    /// <inheritdoc />
    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);
        // The keyboard's top in the surface follows the surface's new frame (a page shrunk to end at the keyboard).
        _container?.TextInput?.SurfaceArranged();
    }
#endif

#if WINDOWS
    /// <inheritdoc />
    public override void PlatformArrange(Rect rect)
    {
        // SkUiView measures itself in cross-platform code and never asks the handler for a desired size, so WinUI never
        // measured the container, and it ignores Arrange on a measure-dirty element: inside a Border / native ScrollView
        // the container stayed 0x0 and GPU panels never got a size.
        PlatformView.Measure(new global::Windows.Foundation.Size(Math.Max(0, rect.Width), Math.Max(0, rect.Height)));
        base.PlatformArrange(rect);
    }
#endif

    /// <summary>
    /// Screen readers read the drawn tree through the container (TalkBack: virtual views, VoiceOver: accessibility elements,
    /// Narrator: automation peers); the surface view itself is not an element.
    /// </summary>
    private void AttachAccessibility(PlatformView surface)
    {
        if (_container is not { } container)
            return;
#if ANDROID
        surface.ImportantForAccessibility = Android.Views.ImportantForAccessibility.No;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            container.DefaultFocusHighlightEnabled = false;
#elif IOS || MACCATALYST
        surface.IsAccessibilityElement = false;
#elif WINDOWS
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(surface, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
#endif
        UpdateAccessibility();
    }

    /// <summary>Whether the surface takes part in accessibility now (app-wide and for this root).</summary>
    private bool IsAccessibilityActive => SkUiAccessibility.IsEnabled && ConnectedView is { IsAccessibilityEnabled: true };

    /// <summary>
    /// Attaches or removes the platform bridge and the container's keyboard participation to match
    /// <see cref="SkUiAccessibility.IsEnabled"/> and the root's <see cref="SkUiView.IsAccessibilityEnabled"/>.
    /// </summary>
    private void UpdateAccessibility()
    {
        if (_container is not { } container)
            return;
        var active = IsAccessibilityActive;
#if ANDROID
        // Keyboard focus for drawn controls; focusable in touch mode only while one is focused (else a tap would take focus
        // from a hosted Entry).
        container.KeyboardFocusable = active;
        if (!container.IsFocused)
            container.Focusable = active;
        if (!active && !container.IsFocused)
            container.FocusableInTouchMode = false;
#elif WINDOWS
        container.IsTabStop = active;
#endif
        if (active == container.Accessibility is not null)
            return;
        if (active)
        {
#if ANDROID
            container.Accessibility = new SkUiAccessibilityHelper(container, VirtualView);
            AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(container, container.Accessibility);
#elif IOS || MACCATALYST
            // MAUI's mapping of the root's semantics (while off) could have made the container one element hiding the drawn ones.
            container.IsAccessibilityElement = false;
            container.AccessibilityLabel = null;
            container.AccessibilityHint = null;
            container.Accessibility = new SkUiAccessibilityBridge(container, VirtualView);
#elif WINDOWS
            container.Accessibility = new SkUiAccessibilityBridge(container, VirtualView);
#endif
        }
        else
        {
            container.Accessibility!.Detach();
#if ANDROID
            AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(container, null);
#endif
            container.Accessibility = null;
        }
        // The root's own semantics: part of the drawn tree while on, mapped onto the native view while off.
        UpdateValue(nameof(IView.Semantics));
#if ANDROID || IOS || MACCATALYST
        foreach (var property in AutomationInTreeProperties)
            UpdateValue(property);
#endif
        // Clients cache the container's children: tell them they changed.
#if ANDROID
        if (container.Accessibility is { } helper)
            helper.InvalidateRoot();
        else
            container.SendAccessibilityEvent(Android.Views.Accessibility.EventTypes.WindowContentChanged);
#elif IOS || MACCATALYST
        UIKit.UIAccessibility.PostNotification(UIKit.UIAccessibilityPostNotification.ScreenChanged, null);
#elif WINDOWS
        if (Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(container) is { } peer)
            peer.RaiseStructureChangedEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationStructureChangeType.ChildrenInvalidated, peer);
#endif
    }

    private void OnAccessibilitySwitched(object? sender, EventArgs args)
    {
        if (ConnectedView is not { } root)
            return;
        if (root.Dispatcher.IsDispatchRequired)
            root.Dispatcher.Dispatch(UpdateAccessibility);
        else
            UpdateAccessibility();
    }

    /// <summary>Removes what <see cref="AttachAccessibility"/> and the focus hooks added.</summary>
    private void DetachAccessibility()
    {
        SkUiAccessibility.Changed -= OnAccessibilitySwitched;
        VirtualView.FocusManager.Disconnect();
        if (_container is not { } container)
            return;
        container.KeyboardFocus = null;
#if WINDOWS
        container.Loaded -= OnContainerLoadedFocus;
#endif
#if IOS || MACCATALYST
        container.TextInput?.Dispose();
        container.TextInput = null;
#elif ANDROID
        container.TextInput?.Dispose();
        container.TextInput = null;
#endif
        container.Accessibility?.Detach();
#if ANDROID
        AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(container, null);
#endif
        container.Accessibility = null;
    }

    /// <summary>The container takes the platform's keyboard focus for a focused drawn node; returns whether it has it.</summary>
    private bool RequestNativeFocus()
    {
#if ANDROID
        return _container?.RequestDrawnFocus() == true;
#elif IOS || MACCATALYST
        if (_container is not { } container)
            return false;
        // Also UIKit's focus system, so the next Tab goes on from the surface.
        if (container.TextInputHasFocus)
            return true;
        if (!container.Focused && container.CanBecomeFocused)
            UIKit.UIFocusSystem.Create(container)?.RequestFocusUpdate(container);
        return container.IsFirstResponder || container.BecomeFirstResponder();
#elif WINDOWS
        if (_container is not { } container)
            return false;
        if (container.TextInput?.HasFocus == true || container.FocusState != Microsoft.UI.Xaml.FocusState.Unfocused)
            return true;
        // A text field takes focus also while accessibility (keyboard focus of other drawn controls) is off.
        container.IsTabStop = true;
        if (!container.IsLoaded)
        {
            // Not in a window yet (a popup's surface focused as it is shown, a field focused in OnAppearing): WinUI refuses
            // focus until it is, so the container takes it once loaded. The drawn node is focused now.
            container.Loaded -= OnContainerLoadedFocus;
            container.Loaded += OnContainerLoadedFocus;
            return true;
        }
        return container.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
#else
        return false;
#endif
    }

#if WINDOWS
    /// <summary>The container entered a window after a drawn node was focused: it takes the platform's keyboard focus now.</summary>
    private void OnContainerLoadedFocus(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
    {
        if (_container is not { } container)
            return;
        container.Loaded -= OnContainerLoadedFocus;
        if (VirtualView.FocusManager.Focused is not null)
            container.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }
#endif

    /// <summary>The focused drawn node was unfocused: the container gives the platform's keyboard focus up.</summary>
    private void ReleaseNativeFocus()
    {
#if ANDROID
        _container?.ReleaseDrawnFocus();
#elif IOS || MACCATALYST
        if (_container is { IsFirstResponder: true } container)
            container.ResignFirstResponder();
        else if (_container?.TextInput?.View is { IsFirstResponder: true } textInput)
            textInput.ResignFirstResponder();
#endif
        // Windows has no way to drop focus without moving it elsewhere: the container keeps it (Tab goes on from there).
    }

    /// <summary>
    /// Native scrollers around the surface show <paramref name="bounds"/> (surface DIPs) of the newly focused drawn node, as
    /// they do for a focused native control (a surface taller than its scroller would otherwise leave it out of view).
    /// </summary>
    private void RequestNativeReveal(Rect bounds)
    {
        if (_container is not { } container || bounds.Width <= 0 || bounds.Height <= 0)
            return;
#if ANDROID
        var density = container.Resources?.DisplayMetrics?.Density ?? 1;
        container.RequestRectangleOnScreen(new Android.Graphics.Rect(
            (int)Math.Floor(bounds.Left * density), (int)Math.Floor(bounds.Top * density),
            (int)Math.Ceiling(bounds.Right * density), (int)Math.Ceiling(bounds.Bottom * density)));
#elif IOS || MACCATALYST
        var rect = new CoreGraphics.CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        for (var view = container.Superview; view is not null; view = view.Superview)
            if (view is UIKit.UIScrollView scroller)
                scroller.ScrollRectToVisible(scroller.ConvertRectFromView(rect, container), animated: true);
#elif WINDOWS
        container.StartBringIntoView(new Microsoft.UI.Xaml.BringIntoViewOptions
        {
            TargetRect = new Windows.Foundation.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            AnimationDesired = true
        });
#endif
    }

    /// <inheritdoc />
    protected override void ConnectHandler(PlatformView platformView)
    {
        base.ConnectHandler(platformView);
        SkUiColorScheme.EnsureFollowingSystemTheme(); // the Application may not have existed when FollowSystemTheme or a tree's pair was set
        VirtualView.CatchUpWithTheme();
        var focus = VirtualView.FocusManager;
        focus.RequestNativeFocus = RequestNativeFocus;
        focus.ReleaseNativeFocus = ReleaseNativeFocus;
        focus.RequestNativeReveal = RequestNativeReveal;
#if MACCATALYST
        focus.RequestNativeKeys = () => _container?.TakeKeys() == true;
#endif
        // As WinUI's controls: a click focuses the drawn control it hits (without the ring). Not on Apple or Android, where a
        // click or tap does not move keyboard focus.
        focus.PointerPressFocuses = OperatingSystem.IsWindows();
        focus.Connect();
        if (_container is { } container)
        {
            container.KeyboardFocus = focus;
#if IOS || MACCATALYST
            container.TextInput = new SkUiAppleTextInput(container);
            focus.TextInput = container.TextInput;
#elif ANDROID
            container.TextInput = new SkUiAndroidTextInput(container);
            focus.TextInput = container.TextInput;
#elif WINDOWS
            container.TextInput ??= new SkUiWindowsTextInput(container);
            focus.TextInput = container.TextInput;
#endif
        }
        SkUiAccessibility.Changed += OnAccessibilitySwitched;
        _renderer = new SkUiFrameRenderer(VirtualView,
            action => VirtualView.Dispatcher.Dispatch(action), RequestRender, beforeFrame: static () => { });
#if ANDROID
        if (_gpu is not null) _gpu.FrameRenderer = _renderer;
#elif IOS || MACCATALYST
        if (_gpu is not null) _gpu.Surface.Renderer = _renderer;
#endif
#if IOS || MACCATALYST
        // The display link retains its target from the main run loop while it runs: the tick holds this handler weakly, so
        // a root removed mid-animation without DisconnectHandler is not kept by the run loop, and the link stops once it goes.
        var weak = WeakSelf;
        SkUiUiTicker? ticker = null;
        ticker = _ticker = new SkUiUiTicker(VirtualView.Dispatcher, () =>
        {
            if (weak.TryGetTarget(out var handler))
                handler.OnUiTick();
            else
                ticker!.Stop();
        });
#else
        _ticker = new SkUiUiTicker(VirtualView.Dispatcher, OnUiTick);
#endif
        VirtualView.AnimationClock.RunningChanged += OnClockRunningChanged;
        VirtualView.Loaded += OnLoaded;
        SkUiLook.CurrentChanged += OnLookChanged;
        SkUiColorScheme.CurrentChanged += OnLookChanged;
        SkUiColorScheme.CurrentTokenChanged += OnLookChanged;
        SkUiColorScheme.TreeThemeChanged += OnTreeThemeChanged;
        SkUiFontScaling.Changed += OnLookChanged;
        SkUiTextOptions.Changed += OnLookChanged;
        SkUiStrings.CurrentChanged += OnStringsChanged;
        OnClockRunningChanged(this, EventArgs.Empty);
        VirtualView.Router.NativeAncestorCanScroll = NativeAncestorCanScroll;
        QueueFrame();
        NotifyRootAttached(VirtualView);
    }

    /// <summary>
    /// Whether a native scroller around the surface (a MAUI ScrollView, a list) can still scroll by this offset delta
    /// (positive: towards the end): drawn scrollers at their edge leave such drags to it instead of overscrolling.
    /// </summary>
    private bool NativeAncestorCanScroll(double dx, double dy)
    {
#if ANDROID
        for (var parent = _container?.Parent; parent is not null; parent = parent.Parent)
            if (parent is Android.Views.View view
                && ((dy != 0 && view.CanScrollVertically(dy > 0 ? 1 : -1)) || (dx != 0 && view.CanScrollHorizontally(dx > 0 ? 1 : -1))))
                return true;
#elif IOS || MACCATALYST
        for (var parent = _container?.Superview; parent is not null; parent = parent.Superview)
        {
            if (parent is not UIKit.UIScrollView { ScrollEnabled: true } scroller)
                continue;
            var inset = scroller.AdjustedContentInset;
            var offset = scroller.ContentOffset;
            var maxX = scroller.ContentSize.Width - scroller.Bounds.Width + inset.Right;
            var maxY = scroller.ContentSize.Height - scroller.Bounds.Height + inset.Bottom;
            if ((dy > 0 && offset.Y < maxY - 0.5) || (dy < 0 && offset.Y > -inset.Top + 0.5)
                || (dx > 0 && offset.X < maxX - 0.5) || (dx < 0 && offset.X > -inset.Left + 0.5))
                return true;
        }
#elif WINDOWS
        for (var parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(PlatformView); parent is not null;
             parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
        {
            if (parent is not Microsoft.UI.Xaml.Controls.ScrollViewer viewer)
                continue;
            if ((dy > 0 && viewer.VerticalOffset < viewer.ScrollableHeight - 0.5) || (dy < 0 && viewer.VerticalOffset > 0.5)
                || (dx > 0 && viewer.HorizontalOffset < viewer.ScrollableWidth - 0.5) || (dx < 0 && viewer.HorizontalOffset > 0.5))
                return true;
        }
#endif
        return false;
    }

    /// <inheritdoc />
    protected override void DisconnectHandler(PlatformView platformView)
    {
        DetachAccessibility();
        VirtualView.Router.NativeAncestorCanScroll = null;
        DetachHover();
        NotifyRootDetached(VirtualView);
        VirtualView.AnimationClock.RunningChanged -= OnClockRunningChanged;
        VirtualView.Loaded -= OnLoaded;
        SkUiLook.CurrentChanged -= OnLookChanged;
        SkUiColorScheme.CurrentChanged -= OnLookChanged;
        SkUiColorScheme.CurrentTokenChanged -= OnLookChanged;
        SkUiColorScheme.TreeThemeChanged -= OnTreeThemeChanged;
        SkUiFontScaling.Changed -= OnLookChanged;
        SkUiTextOptions.Changed -= OnLookChanged;
        SkUiStrings.CurrentChanged -= OnStringsChanged;
        VirtualView.AnimationClock.StopAll();
        _ticker?.Dispose();
        _ticker = null;
        _clockTime.Reset();

#if ANDROID
        if (_gpu is not null)
        {
            _gpu.FrameRenderer = null;
            _gpu.TouchHandler = null;
            // Detach synchronously while the managed peer is alive: OnDetachedFromWindow stops the GL thread now
            // instead of calling back into a dead peer later (GLTextureView has no JNI activation constructor).
            (_gpu.Parent as Android.Views.ViewGroup)?.RemoveView(_gpu);
        }
#elif IOS || MACCATALYST
        if (_gpu is not null)
        {
            // Waits for a frame the render thread is presenting, so nothing presents after the view is removed.
            _gpu.Surface.Renderer = null;
            _gpu.TouchHandler = null;
            _gpu.NativeGestureState = null;
            // The view retains its tap gate natively, which would keep this handler rooted through the callback.
            _gpu.NativeTapState = null;
            _gpu.RemoveFromSuperview();
        }
#endif
        // Waits for an in-flight render-thread frame before releasing retained pictures.
        _renderer?.Dispose();
        _renderer = null;

        if (_mauiSurface is SKGLView gl)
        {
            gl.PaintSurface -= OnMauiGpuPaint;
            gl.Touch -= OnMauiTouch;
        }
        if (_mauiSurface is SKCanvasView canvas)
        {
            canvas.PaintSurface -= OnMauiSoftwarePaint;
            canvas.Touch -= OnMauiTouch;
        }
#if WINDOWS
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnCompositionRendering;
        if (_mauiSurface?.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement gpuPanel)
            gpuPanel.Unloaded -= OnGpuPanelUnloaded;
#endif
#if IOS || MACCATALYST
        // Detach before GC so removeFromSuperview is not deferred into the NSObject disposer. The recognizers go too:
        // the view retains them natively, which keeps their managed callbacks (into this handler) rooted.
        if (_mauiSurface?.Handler?.PlatformView is UIKit.UIView surfaceNative)
        {
            if (_mauiGate is not null)
                surfaceNative.RemoveGestureRecognizer(_mauiGate);
            if (_mauiTapGate is not null)
                surfaceNative.RemoveGestureRecognizer(_mauiTapGate);
            if (_mauiDeliverer is not null)
                surfaceNative.RemoveGestureRecognizer(_mauiDeliverer);
            surfaceNative.RemoveFromSuperview();
        }
        if (_mauiDeliverer is not null)
        {
            _mauiDeliverer.TouchHandler = null;
            _mauiDeliverer.NativeGestureState = null;
            _mauiDeliverer.NativeTapState = null;
        }
        _mauiGate = null;
        _mauiTapGate = null;
        _mauiDeliverer = null;
#endif
        _mauiSurface?.Handler?.DisconnectHandler();
        _mauiSurface = null;
#if IOS || MACCATALYST
        _gpu?.Dispose();
#endif
        // Android: do not Dispose the GL view's managed peer. Java may still deliver SurfaceTexture / detach
        // callbacks, and without an activation constructor a disposed peer cannot be recreated (NotSupportedException).
        // The GC releases it once Java no longer references the view.
#if ANDROID || IOS || MACCATALYST
        _gpu = null;
#endif
#if ANDROID
        if (_container is not null)
            _container.LaidOut = null;
#endif
        _container = null;
        base.DisconnectHandler(platformView);
    }

    // Hosted SkUiMauiContentView nodes attach/detach their native overlay when the standalone root's own
    // handler (dis)connects, since that is the only time a MauiContext/native container is available.
    private static void NotifyRootAttached(SkUiView node)
    {
        if (node is SkUiMauiContentView overlay) overlay.NotifyRootAttached();
        foreach (var child in node.SkiaChildrenWithOverlay)
            if (child is SkUiView view) NotifyRootAttached(view);
    }

    private static void NotifyRootDetached(SkUiView node)
    {
        if (node is SkUiMauiContentView overlay) overlay.NotifyRootDetached();
        foreach (var child in node.SkiaChildrenWithOverlay)
            if (child is SkUiView view) NotifyRootDetached(view);
    }

    /// <summary>Finds the nearest ancestor whose handler is a standalone <see cref="SkUiViewHandler"/>, if any.</summary>
    internal static SkUiViewHandler? FindRoot(Element node)
    {
        for (IElement? ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (ancestor is Element element && element.Handler is SkUiViewHandler root)
                return root;
        return null;
    }

    /// <summary>
    /// Adds a native overlay view above the Skia surface (inside its own clip wrapper). Drags that start on it are also
    /// offered to the continuous gestures of <paramref name="owner"/>'s drawn ancestors (e.g. a drawn scroller), which
    /// take the touch over from the native control once they claim it.
    /// </summary>
    internal void AttachOverlay(PlatformView child, SkUiMauiContentView owner)
    {
        _overlayViews.Add(child);
#if IOS || MACCATALYST
        // Weak: the overlay's clip view retains the recognizer that calls this natively (see WeakSelf).
        var weak = WeakSelf;
        var weakOwner = new WeakReference<SkUiMauiContentView>(owner);
        _container?.AddOverlay(child, touch => weak.TryGetTarget(out var handler) && weakOwner.TryGetTarget(out var target)
            ? handler._renderer?.TouchOverlayDips(touch, target) ?? SkUiNativeGestureState.None
            : SkUiNativeGestureState.None);
#else
        Func<SkUiTouchEvent, SkUiNativeGestureState> overlayTouch = touch => _renderer?.TouchOverlayDips(touch, owner) ?? SkUiNativeGestureState.None;
#if ANDROID
        _container?.AddOverlay(child, owner, overlayTouch);
#else
        _container?.AddOverlay(child, overlayTouch);
#endif
#endif
    }

    /// <summary>Removes a previously attached native overlay view.</summary>
    internal void DetachOverlay(PlatformView child)
    {
        _overlayViews.Remove(child);
        _container?.RemoveOverlay(child);
    }

    private readonly HashSet<PlatformView> _overlayViews = [];

    /// <summary>Whether native overlays are attached to this surface (<see cref="SkUiView.SurfaceHostsNativeViews"/>).</summary>
    internal bool HasOverlays => _overlayViews.Count > 0;

    /// <summary>Hides / shows a native overlay (e.g. while its snapshot is drawn instead).</summary>
    internal void SetOverlayHidden(PlatformView child, bool hidden) => _container?.SetOverlayHidden(child, hidden);

    /// <summary>
    /// Where the platform placed a native overlay, read back from the native views (diagnostics and device checks):
    /// root-relative DIPs. Null when the overlay is not attached to this surface.
    /// </summary>
    internal SkUiOverlayPlacement? GetOverlayPlacement(PlatformView child)
    {
#if ANDROID
        if (_container?.GetOverlayPlacementPx(child) is not { } placement)
            return null;
        var context = MauiContext!.Context!;
        Rect Dips(Rect px) => new(context.FromPixels(px.X), context.FromPixels(px.Y), context.FromPixels(px.Width), context.FromPixels(px.Height));
        return placement with { Frame = Dips(placement.Frame), Visible = Dips(placement.Visible) };
#else
        return _container?.GetOverlayPlacement(child);
#endif
    }

    /// <summary>
    /// Positions a native overlay at root-relative DIP <paramref name="bounds"/>, visible and touchable only inside
    /// <paramref name="clip"/> (ancestor scroll viewports / clipping ancestors).
    /// </summary>
    internal void UpdateOverlayBounds(PlatformView child, Rect bounds, Rect clip)
    {
#if ANDROID
        var context = MauiContext!.Context!;
        SkUiPixelRect Px(Rect rect) => new(
            (int)Math.Floor(context.ToPixels(rect.X)), (int)Math.Floor(context.ToPixels(rect.Y)),
            (int)Math.Ceiling(context.ToPixels(rect.Right)), (int)Math.Ceiling(context.ToPixels(rect.Bottom)));
        _container?.SetOverlayBounds(child, Px(bounds), Px(clip));
#elif IOS || MACCATALYST
        _container?.SetOverlayBounds(child,
            new CoreGraphics.CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            new CoreGraphics.CGRect(clip.X, clip.Y, clip.Width, clip.Height));
#elif WINDOWS
        _container?.SetOverlayBounds(child, bounds, clip);
#endif
    }

    private void OnLoaded(object? sender, EventArgs args)
    {
        QueueFrame();
#if WINDOWS
        // Nothing may be dirty, so also repaint: restarts continuous frames stopped while unloaded.
        InvalidateMauiSurface();
#endif
        OnClockRunningChanged(this, EventArgs.Empty);
    }

    private void QueueFrame() => _renderer?.RequestFrame();

    /// <summary>Called by the frame renderer after a commit (UI thread) to get the new frame presented.</summary>
    private void RequestRender()
    {
#if ANDROID
        if (_gpu is not null) { _gpu.RequestCommitRender(); return; }
#elif IOS || MACCATALYST
        if (_gpu is not null) { _gpu.Surface.RequestRender(); return; }
#endif
        InvalidateMauiSurface();
    }

    private void InvalidateMauiSurface()
    {
        if (Interlocked.Exchange(ref _invalidateQueued, 1) == 1)
            return;
#if WINDOWS
        // SKXamlCanvas / SKSwapChainPanel repaint as soon as the dispatcher runs the request, so continuous frames
        // (flings, spinners) re-queued from each paint starve input and the window stops responding. Pace them to
        // the compositor's frame, like invalidate() on Android and setNeedsDisplay on iOS.
        VirtualView.Dispatcher.Dispatch(() => Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnCompositionRendering);
#else
        VirtualView.Dispatcher.Dispatch(InvalidateMauiSurfaceNow);
#endif
    }

    private void InvalidateMauiSurfaceNow()
    {
        Interlocked.Exchange(ref _invalidateQueued, 0);
        if (_mauiSurface is SKGLView gl) gl.InvalidateSurface();
        else if (_mauiSurface is SKCanvasView canvas) canvas.InvalidateSurface();
    }

#if WINDOWS
    private void OnCompositionRendering(object? sender, object args)
    {
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnCompositionRendering;
        // Out of the tree (e.g. a Shell page navigated away from), continuous frames stop here instead of painting
        // forever; OnLoaded queues a frame again. Android / iOS stop on their own: detached views do not draw.
        if (ConnectedView is not { IsLoaded: true })
        {
            Interlocked.Exchange(ref _invalidateQueued, 0);
            return;
        }
        InvalidateMauiSurfaceNow();
    }
#endif

    /// <summary>The look, color scheme or system text size changed: re-measure and redraw this surface's drawn tree with it.</summary>
    private void OnLookChanged(object? sender, EventArgs args)
    {
        if (ConnectedView is not { } root)
            return;
        if (root.Dispatcher.IsDispatchRequired)
        {
            root.Dispatcher.Dispatch(() => OnLookChanged(sender, args));
            return;
        }
        Rendering.SkUiRenderInvalidation.MarkLookChanged(root);
        ((IView)root).InvalidateMeasure();
    }

    /// <summary>The theme changed: the trees that follow it (<see cref="SkUiThemeColorScheme"/>) are laid out and drawn again.</summary>
    private void OnTreeThemeChanged(object? sender, EventArgs args)
    {
        if (ConnectedView is not { } root)
            return;
        if (root.Dispatcher.IsDispatchRequired)
        {
            root.Dispatcher.Dispatch(() => OnTreeThemeChanged(sender, args));
            return;
        }
        Rendering.SkUiRenderInvalidation.MarkThemeChanged(root);
    }

    /// <summary>SkiaUi's texts changed (<see cref="SkUiStrings"/>): what screen readers read is built again.</summary>
    private void OnStringsChanged(object? sender, EventArgs args)
    {
        if (ConnectedView is not { } root)
            return;
        if (root.Dispatcher.IsDispatchRequired)
        {
            root.Dispatcher.Dispatch(() => OnStringsChanged(sender, args));
            return;
        }
        root.SemanticsOwner?.Invalidate();
    }

    private void OnClockRunningChanged(object? sender, EventArgs args)
    {
        var clock = VirtualView.AnimationClock;
        if (clock.IsRunning)
        {
            if (!_clockTime.IsRunning)
            {
                _clockOffset = clock.FrameTime;
                _clockTime.Restart();
            }
            _ticker?.Start();
        }
        else
        {
            _clockTime.Stop();
            _ticker?.Stop();
            QueueFrame();
        }
    }

    /// <summary>UI vsync while UI-clock animations run: tick them, then record + commit immediately.</summary>
    private void OnUiTick()
    {
        var clock = VirtualView.AnimationClock;
        if (!clock.IsRunning)
            return;
        var started = Stopwatch.GetTimestamp();
        clock.Tick(_clockOffset + _clockTime.Elapsed);
        _renderer?.PresentFrame();
        var ticks = Stopwatch.GetTimestamp() - started;
        _uiFrames++;
        _uiTicks += ticks;
        _uiMaxTicks = Math.Max(_uiMaxTicks, ticks);
    }

    private void OnMauiGpuPaint(object? sender, SKPaintGLSurfaceEventArgs args)
    {
#if WINDOWS
        // The panel is longer than the surface's slot (SkUiSurfaceSlack): the frame is the slot's size, not the panel's.
        var info = args.Info;
        if (sender is SKGLView { Handler.PlatformView: Microsoft.UI.Xaml.Controls.SwapChainPanel slotPanel } && _container is { } slot)
            info = info.WithSize((int)Math.Round(slot.ActualWidth * slotPanel.CompositionScaleX), (int)Math.Round(slot.ActualHeight * slotPanel.CompositionScaleY));
        PaintMauiSurface(args.Surface.Canvas, info);
#else
        PaintMauiSurface(args.Surface.Canvas, args.Info);
#endif
#if WINDOWS
        // ANGLE resizes the swap chain at the next present after a panel size change, so the frame painted right after a
        // resize still targets the old size (stretched / cropped). Paint again until the target matches the panel.
        if (sender is SKGLView { Handler.PlatformView: Microsoft.UI.Xaml.Controls.SwapChainPanel panel }
            && (Math.Abs(args.Info.Width - panel.ActualWidth * panel.CompositionScaleX) > 1
                || Math.Abs(args.Info.Height - panel.ActualHeight * panel.CompositionScaleY) > 1)
            && _staleGpuFrames++ < 3)
            InvalidateMauiSurface();
        else
            _staleGpuFrames = 0;
#endif
    }

#if WINDOWS
    private int _staleGpuFrames;
#endif

    private void OnMauiSoftwarePaint(object? sender, SKPaintSurfaceEventArgs args) =>
        PaintMauiSurface(args.Surface.Canvas, args.Info);

    private void PaintMauiSurface(SKCanvas canvas, SKImageInfo info)
    {
        if (_renderer is not { } renderer)
            return;
        var continuous = renderer.Render(canvas, info);
        canvas.Flush();
        renderer.CompleteFrame();
        if (continuous)
            InvalidateMauiSurface();
    }

    /// <summary>
    /// The view, or null once disconnected: <see cref="ViewHandler{TVirtualView, TPlatformView}.VirtualView"/> throws then. Code
    /// that can run after a disconnect reads this: a touch whose dispatch closes this surface (a picker's popup, on the
    /// release that picks), or a callback already queued.
    /// </summary>
    private SkUiView? ConnectedView => ((IElementHandler)this).VirtualView as SkUiView;

    private bool OnSurfaceTouch(SkUiTouchEvent touch) => _renderer?.TouchDips(touch) == true;

#if IOS || MACCATALYST
    /// <summary>
    /// This handler, weakly, for callbacks that natively retained objects hold (the Metal view as a subview of the container,
    /// gesture recognizers, the UI ticker's display link). A strong callback would close a cycle through native retains,
    /// which the GC does not see: a root removed from a live layout without <c>DisconnectHandler</c> (a <c>Grid</c>'s
    /// <c>Clear</c>, a native list's cell) would keep its whole tree. MAUI disconnects handlers when a page goes, not when a
    /// view leaves a layout.
    /// </summary>
    private WeakReference<SkUiViewHandler> WeakSelf => field ??= new WeakReference<SkUiViewHandler>(this);

    private static Func<SkUiTouchEvent, bool> WeakTouchHandler(WeakReference<SkUiViewHandler> weak) =>
        touch => weak.TryGetTarget(out var handler) && handler.OnSurfaceTouch(touch);

    private static Func<SkUiFrameRenderer?> WeakRenderer(WeakReference<SkUiViewHandler> weak) =>
        () => weak.TryGetTarget(out var handler) ? handler._renderer : null;

    private static Func<SkUiNativeGestureState> WeakNativeGestureState(WeakReference<SkUiViewHandler> weak) =>
        () => weak.TryGetTarget(out var handler) ? handler.GetNativeGestureState() : SkUiNativeGestureState.None;

    private static Func<SkUiNativeTapState> WeakNativeTapState(WeakReference<SkUiViewHandler> weak) =>
        () => weak.TryGetTarget(out var handler) ? handler.GetNativeTapState() : SkUiNativeTapState.None;
#endif

    private SkUiNativeGestureState GetNativeGestureState() =>
        ConnectedView is { } view ? view.Router.NativeState : SkUiNativeGestureState.None;

#if IOS || MACCATALYST
    private SkUiNativeTapState GetNativeTapState() =>
        ConnectedView is { } view ? view.Router.NativeTapState : SkUiNativeTapState.None;
#endif

#if ANDROID
    private bool _mauiDisallowingIntercept;
#endif

#if ANDROID
    private Android.Views.View? _hoverView;
#elif IOS || MACCATALYST
    private UIKit.UIView? _hoverView;
    private UIKit.UIHoverGestureRecognizer? _hover;
    private UIKit.UIToolTipInteraction? _toolTips;
    private ToolTipDelegate? _toolTipDelegate;
#elif WINDOWS
    private Microsoft.UI.Xaml.FrameworkElement? _toolTipOwner;
    private Microsoft.UI.Xaml.Controls.ToolTip? _toolTip;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _toolTipTimer;
#endif

    /// <summary>
    /// Hover input for <see cref="SkUiView.IsPointerOver"/> and the <c>PointerOver</c> visual state. Windows reports
    /// hover through SkiaSharp's touch events (<see cref="OnMauiTouch"/>); Android and Apple surfaces need their own
    /// listener (mouse, trackpad and stylus hover; the iPad pointer), for GPU and software surfaces alike. Tooltips of drawn
    /// views (<c>ToolTipProperties.Text</c>, a Core node's <c>ToolTip</c>) come with it on Mac Catalyst, iPad and Windows.
    /// </summary>
    private void AttachHover(PlatformView surface)
    {
#if ANDROID
        _hoverView = surface;
        surface.Hover += OnAndroidHover;
        // Wheel and trackpad scrolling on the software surface (the GL view handles its own).
        if (_gpu is null)
            surface.GenericMotion += OnAndroidGenericMotion;
#elif IOS || MACCATALYST
        // Weak: the view retains the recognizer natively, which would root this handler through the callback.
        var weak = WeakSelf;
        _hover = new UIKit.UIHoverGestureRecognizer(recognizer =>
        {
            if (weak.TryGetTarget(out var handler))
                handler.OnAppleHover(recognizer);
        });
        _hoverView = surface;
        surface.AddGestureRecognizer(_hover);
        // UIKit asks for the tooltip at the pointer and times it; its region is the drawn view's bounds. Phones show none.
        if (UIKit.UIDevice.CurrentDevice.UserInterfaceIdiom != UIKit.UIUserInterfaceIdiom.Phone)
        {
            _toolTipDelegate = new ToolTipDelegate(weak);
            _toolTips = new UIKit.UIToolTipInteraction { Delegate = _toolTipDelegate };
            surface.AddInteraction(_toolTips);
        }
#elif WINDOWS
        _toolTipOwner = surface;
        VirtualView.Router.HoveredToolTipChanged += OnHoveredToolTipChanged;
#endif
    }

    private void DetachHover()
    {
#if ANDROID
        if (_hoverView is not null)
        {
            _hoverView.Hover -= OnAndroidHover;
            _hoverView.GenericMotion -= OnAndroidGenericMotion;
        }
        _hoverView = null;
#elif IOS || MACCATALYST
        if (_hover is not null)
            _hoverView?.RemoveGestureRecognizer(_hover);
        _hover?.Dispose();
        _hover = null;
        if (_toolTips is not null)
            _hoverView?.RemoveInteraction(_toolTips);
        _toolTips?.Dispose();
        _toolTips = null;
        _toolTipDelegate?.Dispose();
        _toolTipDelegate = null;
        _hoverView = null;
#elif WINDOWS
        if (ConnectedView is { } view)
            view.Router.HoveredToolTipChanged -= OnHoveredToolTipChanged;
        HideToolTip();
        if (_toolTipTimer is not null)
            _toolTipTimer.Tick -= OnToolTipTimer;
        _toolTipTimer = null;
        _toolTip = null;
        _toolTipOwner = null;
#endif
        // The pointer may still be over the surface: nothing stays pointer-over in a tree without a surface.
        ConnectedView?.Router.ClearHover();
    }

#if ANDROID
    private void OnAndroidGenericMotion(object? sender, Android.Views.View.GenericMotionEventArgs args)
    {
        args.Handled = false;
        if (args.Event is not { ActionMasked: Android.Views.MotionEventActions.Scroll } motion)
            return;
        var (x, y) = SkUiGlTextureView.WheelDeltas(motion);
        if (x != 0 || y != 0)
            args.Handled = _renderer?.TouchPixels(new(0, SkUiTouchAction.Wheel, new Point(motion.GetX(), motion.GetY()), null, y, x)) == true;
    }

    private void OnAndroidHover(object? sender, Android.Views.View.HoverEventArgs args)
    {
        args.Handled = false;
        if (args.Event is not { } motion)
            return;
        SkUiTouchAction? action = motion.ActionMasked switch
        {
            Android.Views.MotionEventActions.HoverEnter or Android.Views.MotionEventActions.HoverMove => SkUiTouchAction.HoverMoved,
            Android.Views.MotionEventActions.HoverExit => SkUiTouchAction.HoverExited,
            _ => null
        };
        if (action is not null)
            _renderer?.TouchPixels(new(0, action.Value, new Point(motion.GetX(), motion.GetY())));
    }
#elif IOS || MACCATALYST
    private void OnAppleHover(UIKit.UIHoverGestureRecognizer recognizer)
    {
        if (_hoverView is not { } view)
            return;
        if (recognizer.State is UIKit.UIGestureRecognizerState.Began or UIKit.UIGestureRecognizerState.Changed)
        {
            var location = recognizer.LocationInView(view);
            _renderer?.TouchDips(new(0, SkUiTouchAction.HoverMoved, new Point(location.X, location.Y)));
        }
        else
        {
            _renderer?.TouchDips(new(0, SkUiTouchAction.HoverExited, Point.Zero));
        }
    }

    private sealed class ToolTipDelegate(WeakReference<SkUiViewHandler> handler) : UIKit.UIToolTipInteractionDelegate
    {
        public override UIKit.UIToolTipConfiguration? GetConfiguration(UIKit.UIToolTipInteraction interaction, CoreGraphics.CGPoint point) =>
            handler.TryGetTarget(out var target) && target._renderer?.ToolTipAtDips(new Point(point.X, point.Y)) is { } tip
                ? UIKit.UIToolTipConfiguration.Create(tip.Text, new CoreGraphics.CGRect(tip.Bounds.X, tip.Bounds.Y, tip.Bounds.Width, tip.Bounds.Height))
                : null;
    }
#elif WINDOWS
    /// <summary>The system's hover time (400 ms by default), which WinUI waits before it opens a tooltip.</summary>
    private static readonly Lazy<TimeSpan> ToolTipDelay = new(() =>
        TimeSpan.FromMilliseconds(new global::Windows.UI.ViewManagement.UISettings().MouseHoverTime));

    // WinUI times a tooltip from the pointer entering its owner, and the surface is the one owner of every drawn view: it
    // opens and closes the tooltip itself, restarting the delay whenever the hovered view with a tooltip changes (an open one
    // follows instead).
    private void OnHoveredToolTipChanged()
    {
        // An open tooltip follows (its text changed, or the pointer moved to another view with one) as WinUI's do.
        if (_toolTip is { IsOpen: true } && _renderer?.HoveredToolTip is { } shown)
        {
            ShowToolTip(shown);
            return;
        }
        HideToolTip();
        if (_toolTipOwner is not { } owner || ConnectedView?.Router.HoveredToolTip is null)
            return;
        if (_toolTipTimer is null)
        {
            _toolTipTimer = owner.DispatcherQueue.CreateTimer();
            _toolTipTimer.IsRepeating = false;
            _toolTipTimer.Tick += OnToolTipTimer;
        }
        _toolTipTimer.Interval = ToolTipDelay.Value;
        _toolTipTimer.Start();
    }

    private void OnToolTipTimer(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (_renderer?.HoveredToolTip is { } tip)
            ShowToolTip(tip);
    }

    private void ShowToolTip(SkUiToolTipTarget tip)
    {
        if (_toolTipOwner is not { } owner)
            return;
        _toolTip ??= new Microsoft.UI.Xaml.Controls.ToolTip();
        _toolTip.Content = tip.Text;
        _toolTip.PlacementRect = new global::Windows.Foundation.Rect(tip.Bounds.X, tip.Bounds.Y, tip.Bounds.Width, tip.Bounds.Height);
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(owner, _toolTip);
        _toolTip.IsOpen = true;
    }

    private void HideToolTip()
    {
        _toolTipTimer?.Stop();
        if (_toolTip is null || _toolTipOwner is null)
            return;
        _toolTip.IsOpen = false;
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(_toolTipOwner, null);
    }
#endif

    private void OnMauiTouch(object? sender, SKTouchEventArgs args)
    {
        SkUiTouchAction? action = args.ActionType switch
        {
            SKTouchAction.Pressed => SkUiTouchAction.Pressed,
            // A pointer moving without contact hovers (Windows mouse / pen; SkiaSharp reports no hover elsewhere).
            SKTouchAction.Moved or SKTouchAction.Entered when !args.InContact => SkUiTouchAction.HoverMoved,
            SKTouchAction.Exited => SkUiTouchAction.HoverExited,
            SKTouchAction.Moved => SkUiTouchAction.Moved,
            SKTouchAction.Released => SkUiTouchAction.Released,
            SKTouchAction.Cancelled => SkUiTouchAction.Cancelled,
            SKTouchAction.WheelChanged => SkUiTouchAction.Wheel,
            _ => null
        };
        if (action is null)
            return;
#if WINDOWS
        // SkiaSharp drops the wheel's axis: OnSurfaceWheel (after this handler) dispatches it with both axes.
        if (action == SkUiTouchAction.Wheel)
            return;
        // A press closes a tooltip (and stops one about to open), as on native views; it opens again after the delay once the
        // pointer hovers on (the same view too).
        if (action == SkUiTouchAction.Pressed)
        {
            HideToolTip();
            ConnectedView?.Router.ResetHoveredToolTip();
        }
#endif
        args.Handled = _renderer?.TouchPixels(new(args.Id, action.Value,
            new Point(args.Location.X, args.Location.Y), null, args.WheelDelta, Device: SkUiPointerDevices.From(args.DeviceType))
        {
            Buttons = args.MouseButton switch
            {
                SKMouseButton.Right => SkUiPointerButtons.Secondary,
                SKMouseButton.Middle => SkUiPointerButtons.Middle,
                SKMouseButton.Left => SkUiPointerButtons.Primary,
                _ => SkUiPointerButtons.None
            },
#if WINDOWS
            Modifiers = SkUiWindowsKeys.Modifiers() // SkiaSharp's touch events do not carry them: read while the event is dispatched
#endif
        }) == true;
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"touch {action} id={args.Id} {args.DeviceType} px={args.Location.X:F0},{args.Location.Y:F0} handled={args.Handled} native={GetNativeGestureState()} arenas={ConnectedView?.Router.ActiveArenaCount} root={ConnectedView?.AutomationId ?? ConnectedView?.GetType().Name}");
#if WINDOWS
        if (action is SkUiTouchAction.Released or SkUiTouchAction.Cancelled)
        {
            _lastTouchPixels.Remove(args.Id);
            _handedOver.Remove((uint)args.Id);
        }
        else if (action is SkUiTouchAction.Pressed or SkUiTouchAction.Moved)
        {
            // Contacts cancelled by a handover never report Released here: forget them once nothing is down.
            if (action == SkUiTouchAction.Pressed && _lastTouchPixels.Count == 0)
                _handedOver.Clear();
            _lastTouchPixels[args.Id] = new Point(args.Location.X, args.Location.Y);
        }
#endif
#if ANDROID
        // Same native-parent coordination as the GL surface (requests propagate to every ancestor).
        var disallow = action is not (SkUiTouchAction.Released or SkUiTouchAction.Cancelled)
            && GetNativeGestureState() != SkUiNativeGestureState.None;
        if (disallow != _mauiDisallowingIntercept)
        {
            _mauiDisallowingIntercept = disallow;
            _container?.RequestDisallowInterceptTouchEvent(disallow);
        }
#endif
    }
}

/// <summary>
/// A native container that hosts the Skia surface (filling the container) plus zero or more absolutely
/// positioned native overlay views for <see cref="SkUiMauiContentView"/>. Positions are applied directly in
/// each platform's own layout pass rather than through normal layout params, since overlays are placed at
/// arbitrary DIP-derived coordinates unrelated to the container's own layout system.
/// </summary>
#if ANDROID
internal sealed class SkUiOverlayContainer : Android.Widget.FrameLayout
{
    public SkUiOverlayContainer(Android.Content.Context context) : base(context)
    {
        // Described to autofill itself (its drawn fields are virtual children), not skipped as a plain layout.
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            ImportantForAutofill = Android.Views.ImportantForAutofill.Yes;
    }

    /// <summary>JNI activation constructor, used if Java calls back after the managed peer was released.</summary>
    public SkUiOverlayContainer(IntPtr handle, Android.Runtime.JniHandleOwnership transfer) : base(handle, transfer) { }

    /// <summary>TalkBack's view of the drawn tree: virtual children of this container.</summary>
    internal SkUiAccessibilityHelper? Accessibility { get; set; }

    /// <summary>The surface's keyboard focus; this container holds the platform focus while a drawn node is focused.</summary>
    internal SkUiFocusManager? KeyboardFocus { get; set; }

    private readonly HashSet<Android.Views.Keycode> _handledKeys = [];
    private bool _requestingFocus;

    /// <summary>The surface's text input: a focused drawn field's input connection.</summary>
    internal SkUiAndroidTextInput? TextInput { get; set; }

    /// <summary>Whether the container takes part in keyboard focus while no drawn field needs it (accessibility on).</summary>
    internal bool KeyboardFocusable { get; set; }

    /// <summary>A text editor while a drawn field is attached: the input method connects through <see cref="OnCreateInputConnection"/>.</summary>
    public override bool OnCheckIsTextEditor() => TextInput?.Client is not null;

    public override Android.Views.InputMethods.IInputConnection? OnCreateInputConnection(Android.Views.InputMethods.EditorInfo? outAttrs) =>
        TextInput?.CreateInputConnection(outAttrs);

    /// <summary>Autofill's view of the drawn fields: virtual children of this container (D14).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    public override void OnProvideAutofillVirtualStructure(Android.Views.ViewStructure? structure, Android.Views.AutofillFlags flags)
    {
        base.OnProvideAutofillVirtualStructure(structure, flags);
        if (structure is not null)
            TextInput?.ProvideAutofillStructure(structure, flags);
    }

    /// <summary>An autofill service fills drawn fields by their virtual ids.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    public override void Autofill(Android.Util.SparseArray values)
    {
        base.Autofill(values);
        TextInput?.Autofill(values);
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            RemovePageFocusHighlights();
    }

    /// <summary>
    /// Page containers around the surface lose Android's default focus highlight (as this container has none): the list a
    /// ViewPager2 pages with (Shell, TabbedPage) and the DrawerLayout (Shell, FlyoutPage) take focus themselves, when a focused
    /// field lets go or the window leaves touch mode (a typed key), and the highlight tints all they hold: 60 % of the theme's
    /// <c>colorControlHighlight</c>, which shows white as #ECECEC (issue #125). Scrollers, cells and the app's own focusable
    /// views keep it: there it marks one of several places focus can be.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    private void RemovePageFocusHighlights()
    {
        // The managed type tests first: surfaces in recycled cells attach while scrolling (one JNI call per ancestor).
        for (var parent = Parent; parent is not null;)
        {
            var next = parent.Parent;
            if ((parent is AndroidX.DrawerLayout.Widget.DrawerLayout || next is AndroidX.ViewPager2.Widget.ViewPager2)
                && parent is Android.Views.ViewGroup { DefaultFocusHighlightEnabled: true } group)
                RemoveFocusHighlight(group);
            parent = next;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    private void RemoveFocusHighlight(Android.Views.ViewGroup group)
    {
        group.DefaultFocusHighlightEnabled = false;
        // Android drops a highlight that already shows only when the view's focus changes (leaving it in touch mode too).
        // After this pass: the surface can attach inside a layout.
        if (group.IsFocused)
            Post(() => Refocus(group));
    }

    /// <summary>
    /// Focus leaves <paramref name="group"/> and comes back to it, without a stop elsewhere: outside touch mode Android gives
    /// cleared focus to the window's first focusable view (an entry in the title bar), and focusing a group can focus what it holds.
    /// </summary>
    private static void Refocus(Android.Views.ViewGroup group)
    {
        // Posted: a closed Shell disposes its drawer, and focus can have moved on.
        if (group.Handle == IntPtr.Zero || !group.IsAttachedToWindow || !group.IsFocused || group.RootView is not Android.Views.ViewGroup root)
            return;
        var rootFocusability = root.DescendantFocusability;
        var focusability = group.DescendantFocusability;
        try
        {
            group.DescendantFocusability = Android.Views.DescendantFocusability.BlockDescendants;
            root.DescendantFocusability = Android.Views.DescendantFocusability.BlockDescendants;
            group.ClearFocus();
            root.DescendantFocusability = rootFocusability;
            group.RequestFocus();
        }
        finally
        {
            root.DescendantFocusability = rootFocusability;
            group.DescendantFocusability = focusability;
        }
    }

    /// <summary>Shown or hidden with its page: autofill learns it of the drawn fields, which it does not derive from this container.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android24.0")]
    public override void OnVisibilityAggregated(bool isVisible)
    {
        base.OnVisibilityAggregated(isVisible);
        TextInput?.SurfaceVisibilityChanged(isVisible);
    }

    /// <summary>
    /// The focused drawn field's rectangle while one is attached: the window pans to it when the soft keyboard shows (MAUI's
    /// default adjust-pan), as it does for a native field, instead of to the whole surface.
    /// </summary>
    public override void GetFocusedRect(Android.Graphics.Rect? r)
    {
        if (r is not null && TextInput?.Client is { } client)
        {
            var bounds = client.GetFieldBounds();
            var density = Resources?.DisplayMetrics?.Density ?? 1;
            r.Set((int)Math.Floor(bounds.Left * density), (int)Math.Floor(bounds.Top * density),
                (int)Math.Ceiling(bounds.Right * density), (int)Math.Ceiling(bounds.Bottom * density));
            return;
        }
        base.GetFocusedRect(r);
    }

    /// <summary>The surface resized (the soft keyboard with adjust-resize): a focused field is shown again in its scrollers.</summary>
    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (h < oldh && TextInput?.Client is { } client)
            Post(() =>
            {
                if (ReferenceEquals(TextInput?.Client, client))
                    SkUiSemantics.BringIntoView(client.Node);
            });
    }

    /// <summary>Takes keyboard focus for a drawn node (focusable in touch mode until it is given up).</summary>
    internal bool RequestDrawnFocus()
    {
        // A text field takes focus also while accessibility (keyboard focus of other drawn controls) is off.
        Focusable = true;
        FocusableInTouchMode = true;
        if (IsFocused)
            return true;
        // requestFocus() reports FOCUS_DOWN, which must not read as Tab into the surface (that focuses its first node).
        _requestingFocus = true;
        try
        {
            return RequestFocus();
        }
        finally
        {
            _requestingFocus = false;
        }
    }

    /// <summary>Gives keyboard focus up after the drawn node was unfocused.</summary>
    internal void ReleaseDrawnFocus()
    {
        if (IsFocused)
            ClearFocus();
        FocusableInTouchMode = false;
        Focusable = KeyboardFocusable;
    }

    /// <summary>Explore by touch: hover over drawn elements goes to TalkBack's helper; over hosted views, on to them.</summary>
    protected override bool DispatchHoverEvent(Android.Views.MotionEvent? e) =>
        (e is not null && Accessibility?.DispatchHoverEvent(e) == true) || base.DispatchHoverEvent(e);

    /// <summary>Keys go to the drawn tree while this container itself has focus; what it does not use goes on (Tab past the end).</summary>
    public override bool DispatchKeyEvent(Android.Views.KeyEvent? e)
    {
        if (e is not null && IsFocused && KeyboardFocus is { } focus)
        {
            if (e.Action == Android.Views.KeyEventActions.Down)
            {
                var key = SkUiAndroidKeys.Map(e.KeyCode);
                var character = key == SkUiKey.None ? SkUiAndroidKeys.Character(e) : '\0';
                // Ctrl + a letter: a shortcut by its letter (select all, copy, paste, undo).
                if (key == SkUiKey.None && character == '\0' && e.IsCtrlPressed && e.KeyCode is >= Android.Views.Keycode.A and <= Android.Views.Keycode.Z)
                    character = (char)('a' + (e.KeyCode - Android.Views.Keycode.A));
                if (character != '\0')
                    key = SkUiKey.Character;
                if (key != SkUiKey.None && focus.KeyDown(key, SkUiAndroidKeys.Modifiers(e), isRepeat: e.RepeatCount > 0, character))
                {
                    _handledKeys.Add(e.KeyCode);
                    return true;
                }
            }
            else if (e.Action == Android.Views.KeyEventActions.Up && _handledKeys.Remove(e.KeyCode))
            {
                return true;
            }
        }
        return base.DispatchKeyEvent(e);
    }

    protected override void OnFocusChanged(bool gainFocus, Android.Views.FocusSearchDirection direction, Android.Graphics.Rect? previouslyFocusedRect)
    {
        base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);
        if (!gainFocus)
        {
            FocusableInTouchMode = false;
            Focusable = KeyboardFocusable;
        }
        bool? forward = _requestingFocus ? null : direction switch
        {
            Android.Views.FocusSearchDirection.Forward or Android.Views.FocusSearchDirection.Down or Android.Views.FocusSearchDirection.Right => true,
            Android.Views.FocusSearchDirection.Backward or Android.Views.FocusSearchDirection.Up or Android.Views.FocusSearchDirection.Left => false,
            _ => null
        };
        // Tabbed into a surface with nothing to focus: pass focus on.
        if (KeyboardFocus?.OnNativeFocusChanged(gainFocus, forward) == false && gainFocus && forward is not null)
            FocusSearch(direction)?.RequestFocus(direction);
    }

    private readonly Dictionary<Android.Views.View, SkUiOverlayClip> _overlays = [];

    /// <summary>Whether native views are hosted here.</summary>
    internal bool HasOverlays => _overlays.Count > 0;

    /// <summary>The view that clips <paramref name="owner"/>'s native view, while it is hosted here.</summary>
    internal SkUiOverlayClip? FindOverlayClip(SkUiMauiContentView owner)
    {
        foreach (var clip in _overlays.Values)
            if (ReferenceEquals(clip.Owner, owner))
                return clip;
        return null;
    }

    /// <summary>Takes back the reading stops marked in the hosted views.</summary>
    internal void ClearReadingStops()
    {
        foreach (var clip in _overlays.Values)
            clip.ReadingStops.Clear();
    }

    public void AddOverlay(Android.Views.View child, SkUiMauiContentView owner, Func<SkUiTouchEvent, SkUiNativeGestureState> overlayTouch)
    {
        if (_overlays.ContainsKey(child)) return;
        var clip = new SkUiOverlayClip(Context!) { Owner = owner, OverlayTouch = overlayTouch };
        clip.AddView(child);
        _overlays[child] = clip;
        AddView(clip);
    }

    public void RemoveOverlay(Android.Views.View child)
    {
        if (!_overlays.Remove(child, out var clip)) return;
        clip.ReadingStops.Clear();
        clip.RemoveView(child);
        RemoveView(clip);
    }

    public void SetOverlayHidden(Android.Views.View child, bool hidden)
    {
        if (!_overlays.TryGetValue(child, out var clip)) return;
        clip.Hidden = hidden;
        UpdateVisibility(clip);
    }

    /// <summary>
    /// Places an overlay at <paramref name="bounds"/>, visible inside <paramref name="clipRect"/> (container pixels). Plain
    /// integers, no Android <c>Rect</c>s: overlays that follow a scroll live are placed every frame (1.14 B3).
    /// </summary>
    public void SetOverlayBounds(Android.Views.View child, SkUiPixelRect bounds, SkUiPixelRect clipRect)
    {
        if (!_overlays.TryGetValue(child, out var clip)) return;
        var visible = clipRect.Intersect(bounds);
        // Exact (whole pixels): an unchanged placement needs no measure and layout (an overlay scrolled out stays empty).
        // A layout the hosted view asked for (its content changed inside the same frame) still runs.
        if (clip.IsPlaced && !clip.IsLayoutRequested && bounds == clip.Bounds && visible == clip.Visible)
            return;
        clip.IsPlaced = true;
        clip.Bounds = bounds;
        clip.Visible = visible;
        // Position directly: waiting for RequestLayout is unreliable here, because the MAUI parent skips re-measuring
        // this container when its own size is unchanged, and then Android never calls OnLayout.
        LayoutOverlay(clip);
    }

    private static void LayoutOverlay(SkUiOverlayClip clip)
    {
        var (bounds, visible) = (clip.Bounds, clip.Visible);
        clip.ChildRect = new SkUiPixelRect(bounds.Left - visible.Left, bounds.Top - visible.Top, bounds.Right - visible.Left, bounds.Bottom - visible.Top);
        clip.Measure(
            Android.Views.View.MeasureSpec.MakeMeasureSpec(visible.Width, Android.Views.MeasureSpecMode.Exactly),
            Android.Views.View.MeasureSpec.MakeMeasureSpec(visible.Height, Android.Views.MeasureSpecMode.Exactly));
        clip.Layout(visible.Left, visible.Top, visible.Right, visible.Bottom);
    }

    /// <summary>
    /// Hidden (a snapshot, an invisible drawn ancestor) makes the clip view invisible. A scrolled-out overlay only gets an
    /// empty clip (laid out 0 × 0, so it draws and takes touches nowhere): Android clears the focus inside an invisible
    /// view, which would close the keyboard of a focused field scrolled out of view (a native scroller keeps it).
    /// </summary>
    private static void UpdateVisibility(SkUiOverlayClip clip) =>
        clip.Visibility = clip.Hidden ? Android.Views.ViewStates.Invisible : Android.Views.ViewStates.Visible;

    /// <summary>The overlay's laid-out frame and visible (clip view) rectangle in container pixels.</summary>
    public SkUiOverlayPlacement? GetOverlayPlacementPx(Android.Views.View child)
    {
        if (!_overlays.TryGetValue(child, out var clip))
            return null;
        return new SkUiOverlayPlacement(
            new Rect(clip.Left + child.Left, clip.Top + child.Top, child.Width, child.Height),
            new Rect(clip.Left, clip.Top, clip.Width, clip.Height),
            clip.Visibility == Android.Views.ViewStates.Visible && child.Visibility == Android.Views.ViewStates.Visible && clip.Width > 0 && clip.Height > 0);
    }

    /// <summary>After each layout pass, with the container's bounds in its parent (pixels): the handler lays out a drawn root no MAUI parent arranged.</summary>
    internal Action<int, int, int, int>? LaidOut { get; set; }

    protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
    {
        for (var index = 0; index < ChildCount; index++)
        {
            var child = GetChildAt(index)!;
            if (child is SkUiOverlayClip clipView)
            {
                LayoutOverlay(clipView);
            }
            else
            {
                child.Layout(0, 0, right - left, bottom - top);
            }
        }
        LaidOut?.Invoke(left, top, right, bottom);
    }
}

/// <summary>
/// Clips one overlay to its visible rectangle: a view group sized to the clip, with the overlay placed at its full
/// bounds inside, so it neither draws nor receives touches outside the ancestor scroll viewports. Like a native
/// scrolling parent it also watches the overlay's touches (<see cref="OnInterceptTouchEvent"/>): they are offered to
/// the drawn ancestors' continuous gestures, and once one claims the drag (e.g. a drawn scroller), the native control
/// gets ACTION_CANCEL and the rest of the drag goes to the drawn tree.
/// It is also the overlay's place in the accessibility tree (<see cref="SkUiAccessibilityHelper.PlaceHostedNode"/>).
/// </summary>
internal sealed class SkUiOverlayClip : Android.Views.ViewGroup
{
    private static long _nextPointer = 1L << 40; // distinct from surface pointer ids
    private int _pointerId = -1;
    private long _pointer;

    public SkUiOverlayClip(Android.Content.Context context) : base(context)
    {
        SetClipChildren(true);
        // Else Android gives accessibility services no node for it.
        ImportantForAccessibility = Android.Views.ImportantForAccessibility.Yes;
    }

    /// <summary>The drawn node that hosts the overlay.</summary>
    internal SkUiMauiContentView? Owner { get; init; }

    /// <summary>What a screen reader stops at in the overlay.</summary>
    internal SkUiHostedReadingStops ReadingStops => field ??= new SkUiHostedReadingStops(this);

    /// <summary>Android tells a view's parents what changed in it, while an accessibility service runs.</summary>
    public override void NotifySubtreeAccessibilityStateChanged(Android.Views.View? child, Android.Views.View? source, Android.Views.Accessibility.ContentChangeTypes changeType)
    {
        base.NotifySubtreeAccessibilityStateChanged(child!, source!, changeType);
        (Parent as SkUiOverlayContainer)?.Accessibility?.OnHostedViewChanged(this);
    }

    /// <summary>A live region's change comes as an event instead.</summary>
    public override bool RequestSendAccessibilityEvent(Android.Views.View? child, Android.Views.Accessibility.AccessibilityEvent? e)
    {
        if (e?.EventType == Android.Views.Accessibility.EventTypes.WindowContentChanged)
            (Parent as SkUiOverlayContainer)?.Accessibility?.OnHostedViewChanged(this);
        return base.RequestSendAccessibilityEvent(child, e);
    }

    public override void OnInitializeAccessibilityNodeInfo(Android.Views.Accessibility.AccessibilityNodeInfo? info)
    {
        base.OnInitializeAccessibilityNodeInfo(info);
        if (info is not null)
            (Parent as SkUiOverlayContainer)?.Accessibility?.PlaceHostedNode(this, info);
    }

    /// <summary>Delivers a pointer (surface DIPs) to the drawn tree; returns the drawn state of that pointer.</summary>
    internal Func<SkUiTouchEvent, SkUiNativeGestureState>? OverlayTouch { get; set; }

    public override bool OnInterceptTouchEvent(Android.Views.MotionEvent? e)
    {
        if (e is null)
            return false;
        switch (e.ActionMasked)
        {
            case Android.Views.MotionEventActions.Down:
                _pointerId = e.GetPointerId(0);
                _pointer = ++_nextPointer;
                // Claimed at once when the press stops a drawn fling: the native control never sees it.
                return Forward(e, SkUiTouchAction.Pressed) == SkUiNativeGestureState.Claimed && TakeOver();
            case Android.Views.MotionEventActions.Move:
                return Forward(e, SkUiTouchAction.Moved) == SkUiNativeGestureState.Claimed && TakeOver();
            case Android.Views.MotionEventActions.Up:
                Forward(e, SkUiTouchAction.Released);
                _pointerId = -1;
                return false;
            case Android.Views.MotionEventActions.Cancel:
                Forward(e, SkUiTouchAction.Cancelled);
                _pointerId = -1;
                return false;
            default:
                return false;
        }
    }

    /// <summary>After <see cref="OnInterceptTouchEvent"/> took the drag over (or no native child wanted the press).</summary>
    public override bool OnTouchEvent(Android.Views.MotionEvent? e)
    {
        if (e is null || _pointerId < 0)
            return false;
        switch (e.ActionMasked)
        {
            case Android.Views.MotionEventActions.Move:
                Forward(e, SkUiTouchAction.Moved);
                break;
            case Android.Views.MotionEventActions.Up:
                Forward(e, SkUiTouchAction.Released);
                _pointerId = -1;
                break;
            case Android.Views.MotionEventActions.Cancel:
                Forward(e, SkUiTouchAction.Cancelled);
                _pointerId = -1;
                break;
        }
        return true;
    }

    private bool TakeOver()
    {
        // Keep native ancestors (e.g. a MAUI ScrollView around the surface) from intercepting the drawn drag.
        Parent?.RequestDisallowInterceptTouchEvent(true);
        return true;
    }

    private SkUiNativeGestureState Forward(Android.Views.MotionEvent e, SkUiTouchAction action)
    {
        if (OverlayTouch is not { } touch || _pointerId < 0)
            return SkUiNativeGestureState.None;
        var index = e.FindPointerIndex(_pointerId);
        if (index < 0)
            return SkUiNativeGestureState.None;
        var density = Resources?.DisplayMetrics?.Density ?? 1;
        // This view's position in the overlay container equals the surface's coordinate space.
        var position = new Point((Left + e.GetX(index)) / density, (Top + e.GetY(index)) / density);
        return touch(new SkUiTouchEvent(_pointer, action, position, TimeSpan.FromMilliseconds(e.EventTime), Device: SkUiPointerDevices.From(e, index))
        {
            Modifiers = SkUiPointerDevices.ModifiersFrom(e.MetaState) // as on the surface: a Ctrl / Shift click on a native view
        });
    }

    /// <summary>JNI activation constructor.</summary>
    public SkUiOverlayClip(IntPtr handle, Android.Runtime.JniHandleOwnership transfer) : base(handle, transfer) { }

    /// <summary>The overlay's bounds in the container (pixels), as last placed.</summary>
    internal SkUiPixelRect Bounds;

    /// <summary>Where the overlay shows in the container (pixels): its bounds within the clip; empty when scrolled out.</summary>
    internal SkUiPixelRect Visible;

    /// <summary>Whether a snapshot or an invisible drawn ancestor hides the overlay.</summary>
    internal bool Hidden;

    /// <summary>Whether the overlay was placed at least once.</summary>
    internal bool IsPlaced;

    /// <summary>
    /// Overlay rectangle relative to this clip view (pixels). A change forces the next layout pass: when only the
    /// offset changes (same clip size), Android would otherwise skip re-measuring / re-laying out this view.
    /// </summary>
    public SkUiPixelRect ChildRect
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            ForceLayout();
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        for (var index = 0; index < ChildCount; index++)
            GetChildAt(index)!.Measure(
                MeasureSpec.MakeMeasureSpec(Math.Max(0, ChildRect.Width), Android.Views.MeasureSpecMode.Exactly),
                MeasureSpec.MakeMeasureSpec(Math.Max(0, ChildRect.Height), Android.Views.MeasureSpecMode.Exactly));
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), MeasureSpec.GetSize(heightMeasureSpec));
    }

    protected override void OnLayout(bool changed, int l, int t, int r, int b)
    {
        for (var index = 0; index < ChildCount; index++)
            GetChildAt(index)!.Layout(ChildRect.Left, ChildRect.Top, ChildRect.Right, ChildRect.Bottom);
    }
}

/// <summary>A rectangle in whole pixels (Android overlay placement), without an Android <c>Rect</c> per use.</summary>
internal readonly record struct SkUiPixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    /// <summary>The overlap with <paramref name="other"/>, or empty (all zero) when they do not overlap, as Android's <c>Rect.intersect</c>.</summary>
    public SkUiPixelRect Intersect(SkUiPixelRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom
            ? new SkUiPixelRect(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom))
            : default;
}
#elif IOS || MACCATALYST
// Derives from MauiView (with no cross-platform layout attached, so it only does plain UIKit layout)
// because MAUI's Loaded/Unloaded tracking special-cases its internal lifecycle interface: for any other platform
// view it installs bounds/frame KVO observers on the view's CALayer. When those managed
// observers are collected before removal, the layer keeps dangling observation info and the next KVO lookup —
// typically removeFromSuperview during UIView dealloc from the NSObject disposer — crashes in
// _NSKeyValueObservationInfoGetObservances. With MauiView MAUI uses MovedToWindow instead.
internal sealed class SkUiOverlayContainer : MauiView
{
    private readonly Dictionary<UIKit.UIView, OverlayState> _overlays = [];
    private readonly HashSet<UIKit.UIKeyboardHidUsage> _handledKeys = [];

    public SkUiOverlayContainer()
    {
        // A keyboard focus item for UIKit's focus system (Tab from native controls): its own focus group, so Tab stops on
        // the surface and arrows stay inside it, and no system halo around the whole surface: the look draws its ring
        // around the focused drawn control.
        FocusGroupIdentifier = "skiaui.surface." + Guid.NewGuid().ToString("N");
        FocusEffect = null;
    }

    /// <summary>VoiceOver's view of the drawn tree: this container's accessibility elements.</summary>
    internal SkUiAccessibilityBridge? Accessibility { get; set; }

    /// <summary>The surface's keyboard focus; this container is first responder while a drawn node is focused.</summary>
    internal SkUiFocusManager? KeyboardFocus { get; set; }

    /// <summary>The drawn elements in reading order, hosted native views in their place (UIAccessibilityContainer).</summary>
    [Foundation.Export("accessibilityElements")]
    public Foundation.NSArray? DrawnAccessibilityElements() =>
#if MACCATALYST
        Accessibility?.ElementsInFocusOrder();
#else
        Accessibility?.Elements();
#endif

    /// <summary>
    /// VoiceOver's escape (two-finger scrub) reaching the surface (from a hosted native view, or an element that did not take it): an
    /// open suggestion list closes, else the topmost modal pane (an open modal sheet).
    /// </summary>
    public override bool AccessibilityPerformEscape() => Accessibility?.Escape(null) == true || base.AccessibilityPerformEscape();

#if MACCATALYST
    /// <summary>
    /// The element that is focused while the container is first responder: the drawn node's with keyboard focus. The container itself is no
    /// element, and macOS would take the window for the focused one (VoiceOver then begins at its first element). A private UIKit method, as
    /// the hit test below: its public ways give a container's first element only.
    /// </summary>
    [Foundation.Export("_accessibilityResponderElement")]
    public Foundation.NSObject? DrawnResponderElement() => Accessibility?.FocusedElement;
#endif

    private static readonly ObjCRuntime.Selector AccessibilityHitTestSelector = new("_accessibilityHitTest:withEvent:");

    /// <summary>
    /// Objective-C's <c>objc_super</c>: the receiver and the class whose superclass's method runs, as the bindings'
    /// <c>ObjCSuper</c> fills it (<c>NSObject.SuperHandle</c> is obsolete on .NET 11; <c>ObjCSuper</c> is a ref struct that needs
    /// unsafe code to pass).
    /// </summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ObjCSuperArgs(IntPtr receiver, IntPtr classHandle)
    {
        public IntPtr Receiver = receiver;
        public IntPtr ClassHandle = classHandle;
    }

    [System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSendSuper")]
    private static extern IntPtr SendSuperHitTest(ref ObjCSuperArgs super, IntPtr selector, CoreGraphics.CGPoint point, IntPtr uiEvent);

    /// <summary>
    /// VoiceOver's explore by touch (and Accessibility Inspector's pointer): UIKit's search from the window asks each view for the
    /// element at a point in its coordinates. Over a drawn element the answer is the front-most, innermost one
    /// (<see cref="SkUiAccessibilityBridge.HitTest"/>): UIKit alone picks among the overlapping frames of the flat element array
    /// (the top-left one), so a field's clear or reveal button inside the field's frame was never found. Elsewhere (a hosted native
    /// view) UIKit's own answer. A private UIKit method (its accessibility runtime adds it while a client runs), overridden as
    /// Flutter's iOS engine does.
    /// </summary>
    [Foundation.Export("_accessibilityHitTest:withEvent:")]
    public Foundation.NSObject? AccessibilityHitTest(CoreGraphics.CGPoint point, UIKit.UIEvent? uiEvent)
    {
        if (Accessibility?.HitTest(point) is { } element)
            return element;
        var super = new ObjCSuperArgs(Handle, ClassHandle);
        var result = SendSuperHitTest(ref super, AccessibilityHitTestSelector.Handle, point, uiEvent is null ? IntPtr.Zero : uiEvent.Handle);
        GC.KeepAlive(this);
        return ObjCRuntime.Runtime.GetNSObject(result);
    }

    public override bool CanBecomeFirstResponder =>
        KeyboardFocus is { } focus && (focus.Focused is not null || focus.HasFocusableNodes)
#if MACCATALYST
        || Accessibility is { HasReaderTarget: true } || KeyboardFocus is { HasPane: true }
#endif
        ;

    /// <summary>In UIKit's keyboard focus loop (Tab / Shift+Tab) while a drawn node can take focus.</summary>
    public override bool CanBecomeFocused => KeyboardFocus is { } focus && (focus.Focused is not null || focus.HasFocusableNodes);

    private static readonly ObjCRuntime.Selector _tabForward = new("skuiTabForward:");
    private static readonly ObjCRuntime.Selector _tabBackward = new("skuiTabBackward:");
    private UIKit.UIKeyCommand[]? _tabCommands;

    /// <summary>
    /// Tab / Shift+Tab while the container is first responder, ahead of UIKit's focus movement (which reports no heading
    /// for Tab on Mac Catalyst): while <see cref="CanPerform"/> accepts them, UIKit leaves the key to the container
    /// (it arrives in <see cref="PressesBegan"/>, or as the command's action) and the drawn focus moves. Past the last /
    /// first node it declines them and UIKit moves focus on to the next native control.
    /// </summary>
    public override UIKit.UIKeyCommand[] KeyCommands => _tabCommands ??= [TabCommand(0, _tabForward), TabCommand(UIKit.UIKeyModifierFlags.Shift, _tabBackward)];

    private static UIKit.UIKeyCommand TabCommand(UIKit.UIKeyModifierFlags modifiers, ObjCRuntime.Selector action)
    {
        var command = UIKit.UIKeyCommand.Create(new Foundation.NSString("\t"), modifiers, action);
        command.WantsPriorityOverSystemBehavior = true;
        return command;
    }

    /// <summary>
    /// A drawn field's context menu opens over the surface, and UIKit looks for what runs its commands from there up: the field's text
    /// input view is beside the surface, not above it.
    /// </summary>
    public override Foundation.NSObject? GetTargetForAction(ObjCRuntime.Selector action, Foundation.NSObject? sender) =>
        TextInput?.View is { IsFirstResponder: true } view && view.CanPerform(action, sender) ? view : base.GetTargetForAction(action, sender);

    public override bool CanPerform(ObjCRuntime.Selector action, Foundation.NSObject? withSender)
    {
        if (action.Handle == _tabForward.Handle || action.Handle == _tabBackward.Handle)
            return KeyboardFocus?.CanMoveFocus(forward: action.Handle == _tabForward.Handle) == true;
        return base.CanPerform(action, withSender);
    }

    [Foundation.Export("skuiTabForward:")]
    private void TabForward(Foundation.NSObject sender) => KeyboardFocus?.KeyDown(SkUiKey.Tab);

    [Foundation.Export("skuiTabBackward:")]
    private void TabBackward(Foundation.NSObject sender) => KeyboardFocus?.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift);

    /// <summary>Focus about to leave the surface with an arrow a drawn node uses (a slider, a scroller): it stays.</summary>
    public override bool ShouldUpdateFocus(UIKit.UIFocusUpdateContext context)
    {
        if (KeyboardFocus is { } focus && ReferenceEquals(context.PreviouslyFocusedView, this) && !ReferenceEquals(context.NextFocusedView, this)
            && ArrowOf(context.FocusHeading) is { } arrow && focus.KeyDown(arrow))
            return false;
        return base.ShouldUpdateFocus(context);
    }

    /// <summary>UIKit's focus system moved focus to the surface (Tab: its first or last node) or away from it.</summary>
    public override void DidUpdateFocus(UIKit.UIFocusUpdateContext context, UIKit.UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        if (KeyboardFocus is not { } focus)
            return;
        if (ReferenceEquals(context.NextFocusedView, this))
        {
#if MACCATALYST
            Accessibility?.OnContainerFocused();
#endif
            // First responder too, so Space / Enter and the other keys reach PressesBegan.
            if (!IsFirstResponder)
                BecomeFirstResponder();
#if MACCATALYST
            if (_takingKeys)
            {
                _takingKeys = false;
                focus.OnNativeFocusChanged(true);
                return;
            }
#endif
            focus.OnNativeFocusChanged(true, EntersForward(context));
        }
        else if (ReferenceEquals(context.PreviouslyFocusedView, this))
        {
            focus.OnNativeFocusChanged(false);
        }
    }

    /// <summary>
    /// Whether focus arrives from before the surface (Tab: its first node) or after it (Shift+Tab: its last). From the
    /// heading when UIKit reports one; Mac Catalyst reports none for Tab, so from where the previously focused view is:
    /// below the surface, or level with it and to its right, is after it.
    /// </summary>
    private bool EntersForward(UIKit.UIFocusUpdateContext context)
    {
        var heading = context.FocusHeading;
        if (heading.HasFlag(UIKit.UIFocusHeading.Previous) || heading.HasFlag(UIKit.UIFocusHeading.Up)
            || heading.HasFlag(UIKit.UIFocusHeading.Left) || heading.HasFlag(UIKit.UIFocusHeading.Last))
            return false;
        if (heading != UIKit.UIFocusHeading.None || context.PreviouslyFocusedView is not { Window: not null } previous || Window is null)
            return true;
        var from = previous.ConvertRectToView(previous.Bounds, null);
        var surface = ConvertRectToView(Bounds, null);
        return !(from.Top >= surface.Bottom || (from.Top >= surface.Top && from.Left >= surface.Right));
    }

    private static SkUiKey? ArrowOf(UIKit.UIFocusHeading heading) =>
        heading.HasFlag(UIKit.UIFocusHeading.Up) ? SkUiKey.Up
        : heading.HasFlag(UIKit.UIFocusHeading.Down) ? SkUiKey.Down
        : heading.HasFlag(UIKit.UIFocusHeading.Left) ? SkUiKey.Left
        : heading.HasFlag(UIKit.UIFocusHeading.Right) ? SkUiKey.Right
        : null;

    public override bool BecomeFirstResponder()
    {
#if MACCATALYST
        var became = Accessibility is { } accessibility ? accessibility.TakeFirstResponder(this, base.BecomeFirstResponder) : base.BecomeFirstResponder();
#else
        var became = base.BecomeFirstResponder();
#endif
        if (became)
            KeyboardFocus?.OnNativeFocusChanged(true);
        return became;
    }

    public override bool ResignFirstResponder()
    {
        var resigned = base.ResignFirstResponder();
#if MACCATALYST
        _takingKeys = false;
#endif
        // Handing first responder to the focused field's text input view keeps the drawn focus.
        if (resigned && !_handingTextInput)
            KeyboardFocus?.OnNativeFocusChanged(false);
        return resigned;
    }

#if MACCATALYST
    /// <summary>
    /// Takes first responder for a sheet opened with the mouse, so Escape closes it: a click gives the surface no focus on the Mac. Not from
    /// what the user types into or another surface's focused control. No node is focused (<see cref="DidUpdateFocus"/>).
    /// </summary>
    internal bool TakeKeys()
    {
        // It may have them already (the keyboard focus was on the page): nothing to take, or to give back later.
        if (IsFirstResponder || Window is not { } window || FirstResponderIn(window) is { } current
            && !(current is SkUiOverlayContainer { KeyboardFocus.Focused: null }))
            return false;
        _takingKeys = true; // before the call: UIKit's focus may follow during it
        if (BecomeFirstResponder())
            return true;
        _takingKeys = false;
        return false;
    }

    // UIKit's focus follows a new first responder, a moment later: that is no Tab into the surface.
    private bool _takingKeys;

    private static UIKit.UIView? FirstResponderIn(UIKit.UIView view)
    {
        if (view.IsFirstResponder)
            return view;
        foreach (var child in view.Subviews)
            if (FirstResponderIn(child) is { } found)
                return found;
        return null;
    }
#endif

    private bool _handingTextInput;

    /// <summary>The surface's text input (set by the handler): a focused drawn field's hidden <c>UITextInput</c> view.</summary>
    internal SkUiAppleTextInput? TextInput { get; set; }

    /// <summary>Whether the focused field's text input view is first responder (the surface has the keyboard focus through it).</summary>
    internal bool TextInputHasFocus => TextInput?.View is { IsFirstResponder: true };

    /// <summary>Whether the container is taking first responder back from the text input view (not a focus loss).</summary>
    internal bool IsTakingTextInputBack { get; private set; }

    /// <summary>Makes the focused field's text input view first responder (the keyboard shows); the drawn focus stays.</summary>
    internal void HandTextInput(SkUiTextInputView view)
    {
        _handingTextInput = true;
        try
        {
#if MACCATALYST
            if (Accessibility is { } accessibility)
            {
                accessibility.TakeFirstResponder(view, view.BecomeFirstResponder);
                return;
            }
#endif
            view.BecomeFirstResponder();
        }
        finally
        {
            _handingTextInput = false;
        }
    }

    /// <summary>
    /// The text input view gives first responder up: to the container when a drawn node keeps focus (<paramref name="keepFocus"/>;
    /// the keyboard hides), else to nobody (focus left the surface). Another field taking focus keeps
    /// the keyboard: on iOS a second view takes over from this one (<see cref="SkUiAppleTextInput.Attach"/>), on the Mac the view stays.
    /// </summary>
    /// <param name="view">The text input view.</param>
    /// <param name="keepFocus">Whether a drawn node keeps focus (the container becomes first responder).</param>
    /// <param name="hideOnly">Hiding the keyboard of the field that stays focused (otherwise a focused field keeps the view).</param>
    internal void TakeTextInputBack(SkUiTextInputView view, bool keepFocus, bool hideOnly = false)
    {
        if (!view.IsFirstResponder || (!hideOnly && KeyboardFocus?.Focused is ISkUiTextInputNode { WantsTextInput: true }))
            return;
        IsTakingTextInputBack = true;
        try
        {
            if (keepFocus)
                BecomeFirstResponder();
            else
                view.ResignFirstResponder();
        }
        finally
        {
            IsTakingTextInputBack = false;
        }
    }

    /// <summary>Hardware keyboard keys go to the drawn tree; what it does not use goes on up the responder chain.</summary>
    public override void PressesBegan(Foundation.NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
    {
        // After Tab the container is UIKit's focused item and gets the keys itself, also while the focused field's text input view is first
        // responder: they are the field's. Not what that view already passed on.
        var text = TextInput?.View is { IsFirstResponder: true, IsPassingPresses: false } view && Focused ? view : null;
        // Else only while the container itself is first responder: presses a hosted native view does not use bubble up here.
        if (!IsFirstResponder && text is null)
        {
            base.PressesBegan(presses, evt);
            return;
        }
        var unused = false;
        foreach (var press in presses)
        {
            if (text is not null)
            {
                if (text.UsePress(press) && press.Key is { } used)
                    _handledKeys.Add(used.KeyCode);
                else
                    unused = true;
                continue;
            }
            // Tab normally arrives through the key commands (ahead of UIKit's focus movement); a press that gets here anyway
            // is handled the same way.
            if (press.Key is { } key && KeyboardFocus is { } focus && SkUiAppleKeys.Map(key, out var character) is var mapped && mapped != SkUiKey.None
                && focus.KeyDown(mapped, SkUiAppleKeys.Modifiers(key), character: character))
                _handledKeys.Add(key.KeyCode);
            else
                unused = true;
        }
        if (unused)
            base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(Foundation.NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
    {
        if (!EndPresses(presses))
            base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(Foundation.NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
    {
        if (!EndPresses(presses))
            base.PressesCancelled(presses, evt);
    }

    /// <summary>Forgets presses the drawn tree used; returns whether all of them were.</summary>
    private bool EndPresses(Foundation.NSSet<UIKit.UIPress> presses)
    {
        var all = true;
        foreach (var press in presses)
            if (press.Key is not { } key || !_handledKeys.Remove(key.KeyCode))
                all = false;
        return all;
    }

    private sealed class OverlayState(UIKit.UIView clip)
    {
        public UIKit.UIView Clip { get; } = clip;
        public CoreGraphics.CGRect Bounds;
        public CoreGraphics.CGRect ClipRect;
        public bool Hidden;
    }

    public void AddOverlay(UIKit.UIView child, Func<SkUiTouchEvent, SkUiNativeGestureState> overlayTouch)
    {
        if (_overlays.ContainsKey(child)) return;
        // Clip views are plain UIViews that MAUI never tracks (the KVO note above applies to MAUI-created views).
        var clip = new UIKit.UIView { ClipsToBounds = true, BackgroundColor = UIKit.UIColor.Clear };
        clip.AddSubview(child);
        clip.AddGestureRecognizer(new SkUiOverlayDragRecognizer(this, overlayTouch));
        _overlays[child] = new OverlayState(clip);
        AddSubview(clip);
    }

#if MACCATALYST
    /// <summary>The surface's right clicks.</summary>
    internal SkUiMouseInput.SecondaryClicks? SecondaryClicks { get; set; }

    /// <summary>
    /// A right click that opens a drawn text field's edit menu goes to the field's text input view: UIKit's text interaction there opens
    /// the menu native fields have (spelling, substitutions, speech, AutoFill). The view itself is never hit.
    /// </summary>
    public override UIKit.UIView? HitTest(CoreGraphics.CGPoint point, UIKit.UIEvent? uievent)
    {
        var hit = base.HitTest(point, uievent);
        if (hit is null || uievent is not { Type: UIKit.UIEventType.Touches } || SecondaryClicks is not { } clicks)
            return hit;
        var isRepeated = false;
        var opensMenu = !IsInOverlay(hit) && clicks.OpensEditMenu(point, uievent, out isRepeated);
        // Read after the click, which may have focused the field.
        if (TextInput?.View is not { } input)
            return hit;
        if (!isRepeated) // the menu may be built since
            input.KeepsSelection = opensMenu;
        return opensMenu ? input : hit;
    }
#endif

    /// <summary>Whether a hosted native view is what the pointer is over at a point (the container's).</summary>
    public bool HitsOverlay(CoreGraphics.CGPoint point) => IsInOverlay(HitTest(point, null));

    private bool IsInOverlay(UIKit.UIView? view)
    {
        while (view?.Superview is { } parent && !ReferenceEquals(parent, this))
            view = parent;
        return view is not null && _overlays.Values.Any(overlay => ReferenceEquals(overlay.Clip, view));
    }

    public void RemoveOverlay(UIKit.UIView child)
    {
        if (!_overlays.Remove(child, out var overlay)) return;
        child.RemoveFromSuperview();
        overlay.Clip.RemoveFromSuperview();
    }

    public void SetOverlayHidden(UIKit.UIView child, bool hidden)
    {
        if (!_overlays.TryGetValue(child, out var overlay)) return;
        overlay.Hidden = hidden;
        overlay.Clip.Hidden = hidden || overlay.ClipRect.IsEmpty;
    }

    /// <summary>The overlay's laid-out frame and visible (clip view) rectangle in container points.</summary>
    public SkUiOverlayPlacement? GetOverlayPlacement(UIKit.UIView child)
    {
        if (!_overlays.TryGetValue(child, out var overlay))
            return null;
        LayoutIfNeeded();
        var clip = overlay.Clip.Frame;
        var frame = child.Frame;
        return new SkUiOverlayPlacement(
            new Rect(clip.X + frame.X, clip.Y + frame.Y, frame.Width, frame.Height),
            new Rect(clip.X, clip.Y, clip.Width, clip.Height),
            !overlay.Clip.Hidden && !child.Hidden && clip.Width > 0 && clip.Height > 0);
    }

    public void SetOverlayBounds(UIKit.UIView child, CoreGraphics.CGRect bounds, CoreGraphics.CGRect clip)
    {
        if (!_overlays.TryGetValue(child, out var overlay)) return;
        overlay.Bounds = bounds;
        var visible = CoreGraphics.CGRect.Intersect(bounds, clip);
        overlay.ClipRect = visible.Width <= 0 || visible.Height <= 0 || double.IsInfinity(visible.X) ? CoreGraphics.CGRect.Empty : visible;
        overlay.Clip.Hidden = overlay.Hidden || overlay.ClipRect.IsEmpty;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var overlays = _overlays.Values;
        foreach (var view in Subviews)
        {
            if (overlays.FirstOrDefault(o => ReferenceEquals(o.Clip, view)) is { } overlay)
            {
                view.Frame = overlay.ClipRect;
                foreach (var child in view.Subviews)
                    child.Frame = new CoreGraphics.CGRect(overlay.Bounds.X - overlay.ClipRect.X, overlay.Bounds.Y - overlay.ClipRect.Y,
                        overlay.Bounds.Width, overlay.Bounds.Height);
            }
            else
            {
                view.Frame = Bounds;
            }
        }
    }
}
#elif WINDOWS
internal sealed partial class SkUiOverlayContainer : Microsoft.UI.Xaml.Controls.Canvas
{
    private readonly Dictionary<Microsoft.UI.Xaml.FrameworkElement, OverlayState> _overlays = [];
    private readonly Microsoft.UI.Xaml.Media.RectangleGeometry _surfaceClip = new();

    private sealed class OverlayState(Microsoft.UI.Xaml.Controls.Canvas clip)
    {
        public Microsoft.UI.Xaml.Controls.Canvas Clip { get; } = clip;
        public OverlayDragWatcher Watcher { get; set; } = null!;
        public bool Hidden;
        public bool Empty;
    }

    public SkUiOverlayContainer()
    {
        SizeChanged += OnSizeChanged;
        // Keyboard focus for drawn controls: the container takes it. No system focus rectangle around the whole surface:
        // the look draws its ring around the focused drawn control.
        IsTabStop = true;
        UseSystemFocusVisuals = false;
        KeyDown += OnContainerKeyDown;
        GettingFocus += OnContainerGettingFocus;
        GotFocus += OnContainerGotFocus;
        // Synchronous, unlike LostFocus: a drawn node focused right after another control took focus must not be unfocused
        // by the late event.
        LosingFocus += OnContainerLosingFocus;
    }

    /// <summary>Narrator's view of the drawn tree: this container's automation peer and its element peers.</summary>
    internal SkUiAccessibilityBridge? Accessibility { get; set; }

    /// <summary>The surface's keyboard focus; this container holds the platform focus while a drawn node is focused.</summary>
    internal SkUiFocusManager? KeyboardFocus { get; set; }

    private bool? _focusDirection;

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new SkUiSurfaceAutomationPeer(this, () => Accessibility);

    private void OnContainerGettingFocus(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.Input.GettingFocusEventArgs args)
    {
        if (!ReferenceEquals(args.NewFocusedElement, this))
            return;
        _focusDirection = args.Direction switch
        {
            Microsoft.UI.Xaml.Input.FocusNavigationDirection.Next or Microsoft.UI.Xaml.Input.FocusNavigationDirection.Down
                or Microsoft.UI.Xaml.Input.FocusNavigationDirection.Right => true,
            Microsoft.UI.Xaml.Input.FocusNavigationDirection.Previous or Microsoft.UI.Xaml.Input.FocusNavigationDirection.Up
                or Microsoft.UI.Xaml.Input.FocusNavigationDirection.Left => false,
            _ => null
        };
    }

    private void OnContainerGotFocus(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
    {
        // GotFocus is raised asynchronously: ignore it once focus has moved on again.
        if (!ReferenceEquals(args.OriginalSource, this) || FocusState == Microsoft.UI.Xaml.FocusState.Unfocused)
            return;
        var direction = _focusDirection;
        _focusDirection = null;
        // Tabbed into a surface with nothing to focus: pass focus on.
        if (KeyboardFocus?.OnNativeFocusChanged(true, direction) == false && direction is { } forward && XamlRoot?.Content is { } root)
            Microsoft.UI.Xaml.Input.FocusManager.TryMoveFocus(
                forward ? Microsoft.UI.Xaml.Input.FocusNavigationDirection.Next : Microsoft.UI.Xaml.Input.FocusNavigationDirection.Previous,
                new Microsoft.UI.Xaml.Input.FindNextElementOptions { SearchRoot = root });
    }

    private void OnContainerLosingFocus(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.Input.LosingFocusEventArgs args)
    {
        // The focused field's text box taking focus keeps the drawn focus.
        if (ReferenceEquals(args.OldFocusedElement, this) && !ReferenceEquals(args.NewFocusedElement, this)
            && TextInput?.IsTextBox(args.NewFocusedElement) != true)
            KeyboardFocus?.OnNativeFocusChanged(false);
    }

    /// <summary>The surface's text input: a focused drawn field's hidden text box.</summary>
    internal SkUiWindowsTextInput? TextInput { get; set; }

    /// <summary>Keys go to the drawn tree while the container itself has focus; what it does not use goes on (Tab past the end).</summary>
    private void OnContainerKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
    {
        if (args.Handled || !ReferenceEquals(args.OriginalSource, this) || KeyboardFocus is not { } focus)
            return;
        var key = SkUiWindowsKeys.Map(args.Key, out var character);
        if (key != SkUiKey.None && focus.KeyDown(key, SkUiWindowsKeys.Modifiers(), isRepeat: args.KeyStatus.WasKeyDown, character))
            args.Handled = true;
    }

    /// <summary>
    /// A WinUI wheel event as SkiaUi wheel deltas (positive towards the start): a tilt wheel or a touchpad's horizontal
    /// scroll is horizontal (WinUI: positive scrolls right), and Shift turns a vertical wheel horizontal (the Windows
    /// convention).
    /// </summary>
    internal static (double X, double Y) WheelDeltas(Microsoft.UI.Input.PointerPoint point, Windows.System.VirtualKeyModifiers modifiers)
    {
        var delta = point.Properties.MouseWheelDelta;
        if (point.Properties.IsHorizontalMouseWheel)
            return (-delta, 0);
        return modifiers.HasFlag(Windows.System.VirtualKeyModifiers.Shift) ? (delta, 0) : (0, delta);
    }

    private void OnSizeChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs args)
    {
        if (Children.Count > 0 && Children[0] is Microsoft.UI.Xaml.FrameworkElement surface && !_overlays.Values.Any(o => ReferenceEquals(o.Clip, surface)))
        {
            if (surface is Microsoft.UI.Xaml.Controls.SwapChainPanel)
            {
                // Clipped here: a swap chain panel ignores a clip of its own.
                _surfaceClip.Rect = new Windows.Foundation.Rect(0, 0, args.NewSize.Width, args.NewSize.Height);
                Clip ??= _surfaceClip;
                surface.Width = SkUiSurfaceSlack.PanelLength(surface.Width, args.NewSize.Width);
                surface.Height = SkUiSurfaceSlack.PanelLength(surface.Height, args.NewSize.Height);
                return;
            }
            surface.Width = args.NewSize.Width;
            surface.Height = args.NewSize.Height;
        }
    }

    public void AddOverlay(Microsoft.UI.Xaml.FrameworkElement child, Func<SkUiTouchEvent, SkUiNativeGestureState> overlayTouch)
    {
        if (_overlays.ContainsKey(child)) return;
        var clip = new Microsoft.UI.Xaml.Controls.Canvas();
        clip.Children.Add(child);
        var state = new OverlayState(clip);
        state.Watcher = new OverlayDragWatcher(this, clip, overlayTouch, () => ApplyVisibility(state));
        _overlays[child] = state;
        Children.Add(clip);
    }

    /// <summary>
    /// Touch / pen drags that start on an overlay are offered to the drawn ancestors' continuous gestures (as on
    /// Android / Apple): handledEventsToo handlers on the clip canvas see the native control's pointer events, and once
    /// a drawn scroller claims the drag the overlay container captures the pointer, so the native control loses it.
    /// Mouse input stays native (text selection). If the native control's own manipulation takes the contact first, the
    /// drawn side gets a cancel and the drag stays native. The capture is on the container, not the clip: the clip is
    /// collapsed as soon as the snapshot shows, and a collapsed element loses its capture (the drag stopped after a
    /// few DIPs, or never ended and left the overlays frozen).
    /// </summary>
    private sealed class OverlayDragWatcher
    {
        private static long _nextPointer = 1L << 40; // distinct from surface pointer ids
        private readonly Microsoft.UI.Xaml.UIElement _space;
        private readonly Microsoft.UI.Xaml.Controls.Canvas _clip;
        private readonly Func<SkUiTouchEvent, SkUiNativeGestureState> _touch;
        private readonly Action _contactEnded;
        private uint? _contact;

        /// <summary>A touch contact that started on this overlay is down.</summary>
        public bool HasContact => _contact is not null;
        private long _pointer;
        private bool _taken;

        public OverlayDragWatcher(Microsoft.UI.Xaml.UIElement space, Microsoft.UI.Xaml.Controls.Canvas clip, Func<SkUiTouchEvent, SkUiNativeGestureState> touch, Action contactEnded)
        {
            _contactEnded = contactEnded;
            _space = space;
            _clip = clip;
            _touch = touch;
            Add(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, OnPressed);
            Add(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, OnMoved);
            Add(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, (_, args) => End(args, SkUiTouchAction.Released));
            Add(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, (_, args) => { Why("PointerCanceled on clip", args); End(args, SkUiTouchAction.Cancelled); });
            Add(Microsoft.UI.Xaml.UIElement.PointerCaptureLostEvent, OnCaptureLost);
            Add(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent, OnWheel);
            // After the takeover the container owns the pointer, and without one the finger may leave the overlay (the
            // release then lands on the drawn surface): the contact's events are also seen on the container. Events
            // that bubbled from the clip were already handled there (same args instance).
            AddToSpace(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, (sender, args) => { if (!ReferenceEquals(args, _seen)) OnMoved(sender, args); });
            AddToSpace(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, (_, args) => End(args, SkUiTouchAction.Released));
            AddToSpace(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, (_, args) => { Why("PointerCanceled on container", args); End(args, SkUiTouchAction.Cancelled); });
            AddToSpace(Microsoft.UI.Xaml.UIElement.PointerCaptureLostEvent, (_, args) =>
            {
                if (_taken && ReferenceEquals(args.OriginalSource, _space))
                {
                    Why("PointerCaptureLost on container", args);
                    End(args, SkUiTouchAction.Cancelled);
                }
            });
        }

        private void Add(Microsoft.UI.Xaml.RoutedEvent routedEvent, Microsoft.UI.Xaml.Input.PointerEventHandler handler) =>
            _clip.AddHandler(routedEvent, handler, handledEventsToo: true);

        private readonly List<(Microsoft.UI.Xaml.Controls.ScrollViewer Viewer, Microsoft.UI.Xaml.Controls.ScrollMode Horizontal, Microsoft.UI.Xaml.Controls.ScrollMode Vertical)> _suspended = [];

        /// <summary>
        /// The native control's own ScrollViewers (e.g. a TextBox's text scroller) would start DirectManipulation a few
        /// DIPs later and take the contact from the container: switch their panning off for the rest of the drag.
        /// </summary>
        private void SuspendNativePanning()
        {
            foreach (var viewer in Descendants(_clip).OfType<Microsoft.UI.Xaml.Controls.ScrollViewer>())
            {
                _suspended.Add((viewer, viewer.HorizontalScrollMode, viewer.VerticalScrollMode));
                viewer.HorizontalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
                viewer.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
                (viewer.Content as Microsoft.UI.Xaml.UIElement)?.CancelDirectManipulations();
            }
        }

        private void RestoreNativePanning()
        {
            foreach (var (viewer, horizontal, vertical) in _suspended)
            {
                viewer.HorizontalScrollMode = horizontal;
                viewer.VerticalScrollMode = vertical;
            }
            _suspended.Clear();
        }

        private static IEnumerable<Microsoft.UI.Xaml.DependencyObject> Descendants(Microsoft.UI.Xaml.DependencyObject root)
        {
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index);
                yield return child;
                foreach (var descendant in Descendants(child))
                    yield return descendant;
            }
        }

        private void Why(string what, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            if (SkUiDiagnostics.TraceOn && args.Pointer.PointerId == _contact)
                SkUiDiagnostics.Write($"overlay drag {_pointer}: {what} (source {args.OriginalSource?.GetType().Name}, taken={_taken})");
        }

        private void AddToSpace(Microsoft.UI.Xaml.RoutedEvent routedEvent, Microsoft.UI.Xaml.Input.PointerEventHandler handler) =>
            _space.AddHandler(routedEvent, handler, handledEventsToo: true);

        private void OnPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            if (_contact is not null || args.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse)
                return;
            _contact = args.Pointer.PointerId;
            _pointer = ++_nextPointer;
            _taken = false;
            WatchWindow(true);
            // Claimed at once when the press stops a drawn fling: the native control never keeps it.
            if (Forward(args, SkUiTouchAction.Pressed) == SkUiNativeGestureState.Claimed)
                TakeOver(args);
        }

        private Microsoft.UI.Xaml.UIElement? _window;
        private Microsoft.UI.Xaml.Input.PointerEventHandler? _windowReleased;
        private Microsoft.UI.Xaml.Input.PointerEventHandler? _windowCanceled;

        /// <summary>
        /// Without a capture (the native control keeps the touch until a drawn gesture claims it) the finger may be
        /// lifted anywhere in the window, e.g. over native controls below the drawn surface: watch the window's root
        /// while the contact is down, or the drawn tree never gets the release and the scroll gesture keeps tracking
        /// that pointer (every later drag was ignored).
        /// </summary>
        private void WatchWindow(bool watch)
        {
            if (watch)
            {
                if (_window is not null || _space.XamlRoot?.Content is not Microsoft.UI.Xaml.UIElement root)
                    return;
                _window = root;
                _windowReleased ??= (_, args) => End(args, SkUiTouchAction.Released);
                _windowCanceled ??= (_, args) => { Why("PointerCanceled in window", args); End(args, SkUiTouchAction.Cancelled); };
                root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, _windowReleased, handledEventsToo: true);
                root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, _windowCanceled, handledEventsToo: true);
            }
            else if (_window is { } root)
            {
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, _windowReleased);
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, _windowCanceled);
                _window = null;
            }
        }

        /// <summary>The last event forwarded from the clip (it bubbles on to the container).</summary>
        private Microsoft.UI.Xaml.Input.PointerRoutedEventArgs? _seen;

        /// <summary>
        /// Wheel / touchpad scrolling over an overlay reaches the native control only: when it did not use it, the
        /// drawn scroller underneath scrolls (a native ScrollViewer also scrolls when the wheel is over a TextBox).
        /// </summary>
        private void OnWheel(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            if (args.Handled)
                return;
            var point = args.GetCurrentPoint(_space);
            var (x, y) = WheelDeltas(point, args.KeyModifiers);
            _touch(new SkUiTouchEvent(++_nextPointer, SkUiTouchAction.Wheel, new Point(point.Position.X, point.Position.Y), null, y, x));
            args.Handled = true;
        }

        private void OnMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            if (args.Pointer.PointerId != _contact)
                return;
            _seen = args;
            if (Forward(args, SkUiTouchAction.Moved) == SkUiNativeGestureState.Claimed && !_taken)
                TakeOver(args);
            if (_taken)
                args.Handled = true;
        }

        private void OnCaptureLost(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            // The native child losing capture to the container (our takeover) bubbles here; after the takeover only
            // the container's own capture loss (handled on the container) ends the drawn gesture.
            if (_taken)
                return;
            Why("PointerCaptureLost on clip", args);
            End(args, SkUiTouchAction.Cancelled);
        }

        private void End(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args, SkUiTouchAction action)
        {
            if (args.Pointer.PointerId != _contact)
                return;
            Forward(args, action);
            var taken = _taken;
            _contact = null;
            _taken = false;
            WatchWindow(false);
            _contactEnded(); // apply a hide deferred while the contact was down
            if (taken)
            {
                args.Handled = true;
                _space.ReleasePointerCapture(args.Pointer);
                RestoreNativePanning();
            }
        }

        private void TakeOver(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            _taken = _space.CapturePointer(args.Pointer);
            if (_taken)
                SuspendNativePanning();
            if (SkUiDiagnostics.TraceOn)
                SkUiDiagnostics.Write($"overlay drag {_pointer} claimed by the drawn tree -> container capture {(_taken ? "ok" : "FAILED")}");
            if (_taken)
                args.Handled = true;
        }

        private SkUiNativeGestureState Forward(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args, SkUiTouchAction action)
        {
            if (SkUiDiagnostics.TraceOn && action != SkUiTouchAction.Moved)
                SkUiDiagnostics.Write($"overlay touch {action} contact={args.Pointer.PointerId} pointer={_pointer} taken={_taken}");
            // The overlay container's space is the surface's DIP space (the surface is its first child at 0, 0).
            var point = args.GetCurrentPoint(_space);
            return _touch(new SkUiTouchEvent(_pointer, action, new Point(point.Position.X, point.Position.Y),
                TimeSpan.FromTicks((long)point.Timestamp * 10), Device: SkUiPointerDevices.From(args.Pointer.PointerDeviceType))
            {
                Modifiers = SkUiWindowsKeys.Modifiers() // as on the surface: a Ctrl / Shift click on a native view
            });
        }
    }

    public void RemoveOverlay(Microsoft.UI.Xaml.FrameworkElement child)
    {
        if (!_overlays.Remove(child, out var overlay)) return;
        overlay.Clip.Children.Remove(child);
        Children.Remove(overlay.Clip);
    }

    public void SetOverlayHidden(Microsoft.UI.Xaml.FrameworkElement child, bool hidden)
    {
        if (!_overlays.TryGetValue(child, out var overlay)) return;
        overlay.Hidden = hidden;
        ApplyVisibility(overlay);
    }

    /// <summary>
    /// Hiding (Collapsed) or moving the element under an active touch makes WinUI drop that contact, which cancelled a
    /// drag that started on the overlay as soon as its snapshot showed. So the overlay a drag started on stays live
    /// until that drag ends (like a focused control); the pending hide is applied then. Fully clipped overlays are not
    /// collapsed but get a 0 × 0 clip: collapsing would move the focus out of a focused field scrolled out of view.
    /// </summary>
    private static void ApplyVisibility(OverlayState overlay)
    {
        var hidden = overlay.Hidden && !overlay.Watcher.HasContact;
        overlay.Clip.Visibility = hidden ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    }

    /// <summary>
    /// The overlay's arranged frame and visible (clip canvas) rectangle in container DIPs, as WinUI laid them out
    /// (transforms to this container and actual sizes, not the requested canvas positions).
    /// </summary>
    public SkUiOverlayPlacement? GetOverlayPlacement(Microsoft.UI.Xaml.FrameworkElement child)
    {
        if (!_overlays.TryGetValue(child, out var overlay))
            return null;
        var clip = overlay.Clip;
        var shown = clip.Visibility == Microsoft.UI.Xaml.Visibility.Visible && child.Visibility == Microsoft.UI.Xaml.Visibility.Visible
            && clip.ActualWidth > 0 && clip.ActualHeight > 0;
        if (!shown)
            return new SkUiOverlayPlacement(Rect.Zero, Rect.Zero, false); // collapsed: nothing is arranged
        UpdateLayout();
        var origin = new global::Windows.Foundation.Point(0, 0);
        var clipOrigin = clip.TransformToVisual(this).TransformPoint(origin);
        var childOrigin = child.TransformToVisual(this).TransformPoint(origin);
        return new SkUiOverlayPlacement(
            new Rect(childOrigin.X, childOrigin.Y, child.ActualWidth, child.ActualHeight),
            new Rect(clipOrigin.X, clipOrigin.Y, clip.ActualWidth, clip.ActualHeight),
            true);
    }

    public void SetOverlayBounds(Microsoft.UI.Xaml.FrameworkElement child, Rect bounds, Rect clip)
    {
        if (!_overlays.TryGetValue(child, out var overlay)) return;
        var visible = bounds.Intersect(clip);
        overlay.Empty = visible.Width <= 0 || visible.Height <= 0;
        if (overlay.Empty)
            visible = new Rect(bounds.X, bounds.Y, 0, 0);
        ApplyVisibility(overlay);
        SetLeft(overlay.Clip, visible.X);
        SetTop(overlay.Clip, visible.Y);
        overlay.Clip.Width = visible.Width;
        overlay.Clip.Height = visible.Height;
        // Clip also limits hit-testing to the visible part.
        overlay.Clip.Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry { Rect = new global::Windows.Foundation.Rect(0, 0, visible.Width, visible.Height) };
        SetLeft(child, bounds.X - visible.X);
        SetTop(child, bounds.Y - visible.Y);
        child.Width = bounds.Width;
        child.Height = bounds.Height;
    }
}
#endif
#endif