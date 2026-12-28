using MauiSkiaUi.Rendering;
using SkiaSharp;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>How a hosted native control follows scrolling (<see cref="SkUiMauiContentView.ScrollMode"/>).</summary>
public enum SkUiOverlayScrollMode
{
    /// <summary>Platform default: <see cref="Snapshot"/> on Android and Windows, <see cref="Live"/> on iOS / Mac Catalyst.</summary>
    Auto,
    /// <summary>
    /// While an ancestor scroller moves, the native view is hidden and a bitmap of it is drawn instead, so it moves in
    /// sync with the drawn content (also during render-thread flings while the UI thread is busy). Restored after the
    /// motion settles (<see cref="SkUiMauiContentView.SnapshotRestoreDelay"/>). A focused control stays live.
    /// </summary>
    Snapshot,
    /// <summary>The native view is repositioned on every offset change (it may trail fast drawn motion by a frame or two).</summary>
    Live
}

/// <summary>
/// Where the platform placed a hosted native view (<see cref="SkUiMauiContentView.GetNativePlacement"/>), read back
/// from the laid-out native views in root-relative DIPs: the view's <paramref name="Frame"/> and the
/// <paramref name="Visible"/> rectangle of its clip wrapper. <paramref name="IsShown"/> is the platform's visibility of
/// the clip wrapper and the view (the wrapper is what a snapshot, an invisible drawn ancestor or a scrolled-out
/// viewport hides) with a non-empty visible rectangle.
/// </summary>
internal readonly record struct SkUiOverlayPlacement(Rect Frame, Rect Visible, bool IsShown);

/// <summary>
/// Hosts a real MAUI <see cref="VisualElement"/> (e.g. Entry, Editor, WebView) as a native overlay positioned
/// over this node's arranged bounds, instead of a Skia reimplementation (FR-16). The platform view renders and
/// receives native input directly, so SkiaUi touch routing never consumes hits over this region. The overlay is
/// clipped to the viewports of ancestor scrollers (and ancestors with <see cref="SkUiView.ClipToBounds"/>), so it
/// never draws or takes touches outside them; while scrolling it can be frozen as a snapshot
/// (<see cref="ScrollMode"/>).
/// </summary>
/// <remarks>
/// v1 computes the overlay's root-relative position from this node's and each ancestor's <see cref="IView.Frame"/>
/// plus <see cref="VisualElement.TranslationX"/>/<see cref="VisualElement.TranslationY"/> (see
/// <see cref="ComputeRootRelativeFrame"/>), and places it again when they change; it does <b>not</b> account for
/// <c>Rotation</c>, <c>Scale</c>, or <c>Opacity</c> on this node or its ancestors between here and the standalone root.
/// While this node or a drawn ancestor animates on the render thread (<see cref="SkUiView.AnimateAsync(SkUiAnimatableProperty, double, uint, Easing, CancellationToken)"/>), the native
/// view is hidden and a snapshot of it drawn, which follows the animation; the live view comes back placed at the end.
/// That holds for the native views in the animated subtree when the animation starts: one added later stays live where
/// the view's own values place it.
/// Overlay attach/detach only has an effect on Android/iOS/Mac Catalyst/Windows builds; on the headless
/// <c>net10.0</c> target used for tests, the platform hooks are simply absent (no-ops), so Measure/Arrange/hit-testing
/// remain exercisable without a device.
/// </remarks>
[ContentProperty(nameof(Content))]
public partial class SkUiMauiContentView : SkUiView
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiMauiContentView);

    private VisualElement? _content;
    /// <summary>Ancestor scrollers this overlay registered with while parented (for O(1) detach cleanup).</summary>
    private List<SkUiScrollView>? _registeredScrollers;
    /// <summary>The outermost drawn ancestor this overlay registered with while parented (<see cref="SkUiView.NativeHosts"/>).</summary>
    private SkUiView? _registeredRoot;

    /// <summary>Bindable hosted MAUI control.</summary>
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(
        nameof(Content), typeof(VisualElement), BindableDeclaringType, null,
        validateValue: (bindable, value) => IsHostable((SkUiMauiContentView)bindable, (VisualElement?)value),
        propertyChanged: (view, _, value) => ((SkUiMauiContentView)view).OnContentChanged((VisualElement?)value));

    /// <summary>The native MAUI control rendered over this node's arranged bounds.</summary>
    public VisualElement? Content { get => (VisualElement?)GetValue(ContentProperty); set => SetValue(ContentProperty, value); }

    /// <summary>Bindable <see cref="ScrollMode"/>.</summary>
    public static readonly BindableProperty ScrollModeProperty = BindableProperty.Create(
        nameof(ScrollMode), typeof(SkUiOverlayScrollMode), BindableDeclaringType, SkUiOverlayScrollMode.Auto,
        validateValue: SkUiValidate.Defined<SkUiOverlayScrollMode>,
        propertyChanged: (view, _, _) => ((SkUiMauiContentView)view).OnScrollModeChanged());

    /// <summary>How the native control follows ancestor scrolling (default <see cref="SkUiOverlayScrollMode.Auto"/>).</summary>
    public SkUiOverlayScrollMode ScrollMode { get => (SkUiOverlayScrollMode)GetValue(ScrollModeProperty); set => SetValue(ScrollModeProperty, value); }

    /// <summary>Sets <see cref="ScrollMode"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiOverlayScrollMode"/>.</exception>
    public SkUiMauiContentView SetScrollMode(SkUiOverlayScrollMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        ScrollMode = value;
        return this;
    }

    /// <summary>Delay after scrolling stops before a snapshot is replaced by the live native view again (default 150 ms).</summary>
    public static TimeSpan SnapshotRestoreDelay { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>Diagnostics: outline overlays while their snapshot is shown.</summary>
    public static bool HighlightSnapshots { get; set; }

    /// <summary>Whether a snapshot is currently drawn in place of the hidden native view.</summary>
    public bool IsShowingSnapshot => _snapshot is not null;

    /// <summary>Whether snapshots are used while scrolling (resolves <see cref="SkUiOverlayScrollMode.Auto"/> per platform).</summary>
    public bool UsesSnapshotWhileScrolling => ScrollMode switch
    {
        SkUiOverlayScrollMode.Snapshot => true,
        SkUiOverlayScrollMode.Live => false,
        _ => OperatingSystem.IsAndroid() || OperatingSystem.IsWindows()
    };

    private int _movingScrollers;
    // Render-thread animations of this node or drawn ancestors that started over it (snapshot in every mode), each by the
    // token its start gave; a reset forgets them, so an animation that ends after it cannot end another one.
    private HashSet<object>? _ancestorAnimations;
    private SKImage? _snapshot;
    private bool _watchingShown;
    private bool _notShown; // this view or a drawn ancestor is invisible (or the tree has no live surface)
    private bool _capturing;
    // A drawn overlay (a sheet, a dialog, a dropdown on the surface's overlay layer) covers part of this view: it is frozen.
    private bool _covered;
    // Covered, and it could not be captured: hidden, with nothing drawn in its place (it would show over the overlay otherwise).
    private bool _coveredWithoutSnapshot;
    // Bumped whenever an in-flight capture becomes stale (restore, mode change, reset): its completion is ignored.
    private int _captureGeneration;
    private IDisposable? _restoreTimer;

    /// <summary>Test hook: replaces platform capture (called with the completion callback; return false when not started).</summary>
    internal static Func<SkUiMauiContentView, Action<SKImage?>, bool>? CaptureOverride { get; set; }

    /// <summary>An ancestor scroller started or stopped moving (drag, fling, animated scroll).</summary>
    internal void NotifyAncestorScrollMotion(bool moving)
    {
        _movingScrollers = Math.Max(0, _movingScrollers + (moving ? 1 : -1));
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"overlay {TraceName} ancestor moving={moving} -> movingScrollers={_movingScrollers} snapshot={_snapshot is not null} capturing={_capturing}");
        if (_movingScrollers > 0)
        {
            _restoreTimer?.Dispose();
            _restoreTimer = null;
            BeginSnapshot();
            return;
        }
        _restoreTimer?.Dispose();
        _restoreTimer = SkUiGestureSettings.Schedule(SnapshotRestoreDelay, EndSnapshot);
        if (_restoreTimer is null)
            EndSnapshot(); // no timer source (headless): restore at once
    }

    /// <summary>
    /// A render-thread animation of this node or a drawn ancestor started (<paramref name="token"/> stands for it): a live
    /// native view cannot follow it, so a snapshot stands in while one runs, in every <see cref="ScrollMode"/>.
    /// </summary>
    internal void BeginAncestorAnimation(object token)
    {
        (_ancestorAnimations ??= []).Add(token);
        TraceAncestorAnimation(true);
        _restoreTimer?.Dispose();
        _restoreTimer = null;
        BeginSnapshot();
    }

    /// <summary>The animation <paramref name="token"/> stands for ended: after the last, the live view comes back at once.</summary>
    internal void EndAncestorAnimation(object token)
    {
        if (_ancestorAnimations?.Remove(token) != true)
            return; // forgotten by a reset (this view left its tree meanwhile)
        TraceAncestorAnimation(false);
        if (WantsSnapshot)
            return;
        _restoreTimer?.Dispose();
        _restoreTimer = null;
        RestoreLive();
    }

    private void TraceAncestorAnimation(bool running)
    {
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"overlay {TraceName} ancestor animating={running} -> animatingAncestors={AnimatingAncestors} snapshot={_snapshot is not null}");
    }

    private int AnimatingAncestors => _ancestorAnimations?.Count ?? 0;

    /// <summary>
    /// Whether a snapshot should stand in for the native view: a drawn overlay covers it, an ancestor animates, or one scrolls in snapshot
    /// mode (unless a screen reader needs the view: <see cref="StaysLiveForReader"/>).
    /// </summary>
    private bool WantsSnapshot => _covered || AnimatingAncestors > 0 || (_movingScrollers > 0 && UsesSnapshotWhileScrolling && !StaysLiveForReader);

    /// <summary>
    /// Whether the native view stays live while an ancestor scrolls because a screen reader runs: Android takes the reader's focus off a view
    /// that is hidden, and TalkBack, which scrolls to go on past the last control that shows, then lost its place and left the scroller. Not
    /// on Windows, where Narrator has not been checked.
    /// </summary>
    private static bool StaysLiveForReader => !OperatingSystem.IsWindows() && SkUiScreenReader.IsRunning;

    /// <summary>Whether a drawn overlay covers part of this view, which is frozen meanwhile (<see cref="SetCovered"/>).</summary>
    internal bool IsCovered => _covered;

    /// <summary>Test hook: replaces <see cref="VisualElement.Unfocus"/> of a covered focused control (the headless target has no handler).</summary>
    internal static Action<VisualElement>? UnfocusOverride { get; set; }

    /// <summary>
    /// A drawn overlay on the surface's overlay layer started or stopped covering part of this view (<see cref="SkUiSurfaceOverlay.UpdateCoverage"/>).
    /// Covered, a native view would show over it: it is frozen, captured, hidden and drawn as its snapshot under the overlay, so it takes
    /// no input, and a focused control is unfocused first (a focused control stays live, and the keyboard would stay up for a field the
    /// user cannot see). One that cannot be captured is hidden. Uncovered, it is live again at once.
    /// </summary>
    internal void SetCovered(bool covered)
    {
        if (covered == _covered)
            return;
        _covered = covered;
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"overlay {TraceName} covered={covered} snapshot={_snapshot is not null} capturing={_capturing}");
        _restoreTimer?.Dispose();
        _restoreTimer = null;
        if (covered)
        {
            if (_content is { IsFocused: true } content)
            {
                if (UnfocusOverride is { } unfocus)
                    unfocus(content);
                else
                    content.Unfocus();
                HideNativeKeyboard();
            }
            BeginSnapshot();
            return;
        }
        if (!WantsSnapshot)
        {
            RestoreLive();
            return;
        }
        // Still scrolling or animating: the snapshot stays for that, and one that could not be captured shows live again.
        if (_coveredWithoutSnapshot)
        {
            _coveredWithoutSnapshot = false;
            SyncOverlayBounds();
            ApplyNativeHidden();
        }
    }

    /// <summary>
    /// Checks whether a view on the surface's overlay layer covers this one where it is now: when it moved (laid out, an ancestor scrolled
    /// or moved, while an overlay layer covers something) and when what the layer covers changed. On a surface that shows no native views
    /// (none attached yet) nothing is covered, as the layer does not check its hosts there.
    /// </summary>
    internal void UpdateCovered()
    {
        if (SkUiSurfaceOverlay.CoveringCount == 0 && !_covered)
            return;
        SkUiView root = this;
        while (root.SkiaParent is { } parent)
            root = parent;
        SetCovered(root.OverlayIfAny is { IsCovering: true } overlay && SurfaceHostsNativeViews && overlay.Covers(this));
    }

    /// <summary>Covered, it could not be captured (no capture started, or none came back): hidden rather than shown over the overlay.</summary>
    private void HideCoveredWithoutSnapshot()
    {
        if (!_covered || _coveredWithoutSnapshot || _snapshot is not null || _content is null or { IsFocused: true })
            return;
        _coveredWithoutSnapshot = true;
        ApplyNativeHidden();
    }

    private void BeginSnapshot()
    {
        if (_snapshot is not null || _capturing || !WantsSnapshot || _content is null or { IsFocused: true })
            return;
        _capturing = true;
        var generation = ++_captureGeneration;
        var started = false;
        void Done(SKImage? image)
        {
            if (generation != _captureGeneration)
                return; // superseded: a newer capture owns _capturing
            _capturing = false;
            if (SkUiDiagnostics.TraceOn)
                SkUiDiagnostics.Write($"overlay {TraceName} captured image={image is not null} movingScrollers={_movingScrollers} -> {(image is null || _movingScrollers == 0 ? "stay live" : "show snapshot")}");
            // Focus can arrive while an async capture (Windows) is in flight: a focused control stays live.
            if (image is null || !WantsSnapshot || _content is null || _content.IsFocused)
            {
                SyncOverlayBounds();
                if (image is null)
                    HideCoveredWithoutSnapshot();
                return;
            }
            _snapshot = image;
            _coveredWithoutSnapshot = false;
            ApplyNativeHidden();
            InvalidatePaint();
            OnPropertyChanged(nameof(IsShowingSnapshot));
        }
        if (CaptureOverride is { } capture)
            started = capture(this, Done);
        else
            StartCapture(Done, ref started);
        if (!started && generation == _captureGeneration)
        {
            _capturing = false;
            HideCoveredWithoutSnapshot();
        }
    }

    private void EndSnapshot()
    {
        _restoreTimer = null;
        if (SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"overlay {TraceName} restore timer movingScrollers={_movingScrollers} animatingAncestors={AnimatingAncestors} snapshot={_snapshot is not null} -> {(_movingScrollers > 0 || AnimatingAncestors > 0 || _covered ? "keep snapshot" : "restore live")}");
        if (_movingScrollers > 0 || AnimatingAncestors > 0 || _covered)
            return;
        RestoreLive();
    }

    private string TraceName => _content is null ? GetHashCode().ToString() : $"{_content.GetType().Name}#{_content.GetHashCode() % 10000}";

    /// <summary>Drops the snapshot (and any capture in flight) and shows the live native view again.</summary>
    private void RestoreLive()
    {
        _captureGeneration++;
        _capturing = false;
        var hidden = _coveredWithoutSnapshot;
        _coveredWithoutSnapshot = false;
        if (_snapshot is null)
        {
            if (hidden)
            {
                SyncOverlayBounds();
                ApplyNativeHidden();
            }
            return;
        }
        // Never dispose: the retained picture on the render thread may still reference the image (GC frees it).
        _snapshot = null;
        SyncOverlayBounds();
        ApplyNativeHidden();
        InvalidatePaint();
        OnPropertyChanged(nameof(IsShowingSnapshot));
    }

    /// <summary>
    /// A focused control stays live: focusing it while its snapshot is shown (e.g. right after a scroll, before the
    /// restore delay) brings the native view back at once. Otherwise the user would type into a hidden field, and on
    /// iOS a text field that becomes first responder while hidden stays retained by UIKit after its page closes.
    /// </summary>
    private void OnContentFocused(object? sender, FocusEventArgs e)
    {
        _restoreTimer?.Dispose();
        _restoreTimer = null;
        RestoreLive();
    }

    /// <summary>A covered control kept live while it was focused (or unfocused later than asked) is frozen once it lets focus go.</summary>
    private void OnContentUnfocused(object? sender, FocusEventArgs e)
    {
        if (_covered)
            BeginSnapshot();
    }

    private void OnScrollModeChanged()
    {
        // The moving-scroller count keeps tracking ancestors in every mode; only the snapshot follows the mode (an animating
        // ancestor keeps it in every mode).
        if (!WantsSnapshot)
        {
            _restoreTimer?.Dispose();
            _restoreTimer = null;
            RestoreLive();
        }
        else
        {
            BeginSnapshot();
        }
    }

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        base.OnPaintContent(canvas);
        if (_snapshot is not { } image)
            return;
        var rect = new SKRect(0, 0, (float)Width, (float)Height);
        using var paint = SkUiScratchPaint.Rent();
        paint.Paint.IsAntialias = true;
        canvas.DrawImage(image, rect, new SKSamplingOptions(SKFilterMode.Linear), paint.Paint);
        if (HighlightSnapshots)
        {
            using var outline = SkUiScratchPaint.Rent(new SKColor(0xFF, 0x3B, 0x30));
            outline.Paint.IsStroke = true;
            outline.Paint.StrokeWidth = 3;
            canvas.DrawRect(SKRect.Inflate(rect, -1.5f, -1.5f), outline.Paint);
        }
    }

    /// <summary>Replaces the hosted control (same as the property setter).</summary>
    public SkUiMauiContentView SetContent(VisualElement? value)
    {
        if (ReferenceEquals(_content, value)) return this;
        if (!IsHostable(this, value))
            throw new InvalidOperationException("A hosted MAUI control must be unparented and have no handler.");
        Content = value;
        return this;
    }

    /// <summary>A hosted control must be unparented and have no handler (the current content always passes).</summary>
    private static bool IsHostable(SkUiMauiContentView host, VisualElement? value) =>
        value is null || ReferenceEquals(host._content, value) || (value.Parent is null && value.Handler is null);

    private void OnContentChanged(VisualElement? value)
    {
        DetachOverlay();
        if (_content is not null)
        {
            _content.Focused -= OnContentFocused;
            _content.Unfocused -= OnContentUnfocused;
            RemoveLogicalChild(_content);
        }
        _content = value;
        if (_content is not null)
        {
            _content.Focused += OnContentFocused;
            _content.Unfocused += OnContentUnfocused;
            AddLogicalChild(_content);
        }
        InvalidateMeasureOverride();
        AttachOverlayIfPossible();
        // A snapshot shows the old control: drop it, and capture the new one if a scroller still moves or an ancestor animates.
        RestoreLive();
        BeginSnapshot();
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        if (_content is null)
            return Size.Zero;
        Size? measured = null;
        MeasureNative(widthConstraint, heightConstraint, ref measured);
        return measured ?? _content.Measure(widthConstraint, heightConstraint);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        _content?.Arrange(new Rect(Point.Zero, size));
        SyncOverlayBounds();
        UpdateCovered();
    }

    /// <inheritdoc />
    internal override void NotifyMoved()
    {
        SyncOverlayBounds();
        UpdateCovered();
        base.NotifyMoved();
    }

    /// <inheritdoc />
    protected override void OnParentSet()
    {
        if (Parent is null)
        {
            UnregisterFromAncestorScrollers();
            UnregisterFromRoot();
            ResetSnapshot();
        }
        base.OnParentSet();
        WatchShown(Parent is not null);
        if (Parent is null) DetachOverlay();
        else
        {
            RegisterWithAncestorScrollers();
            RegisterWithRoot();
            AttachOverlayIfPossible();
            UpdateCovered(); // placed under an overlay that covers it already (laid out before: moved here)
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Runs on every descendant when any ancestor is (re)parented, so an overlay added to a stack before that stack
    /// is placed in a scroller (typical for XAML and code built bottom-up) still registers with its scrollers.
    /// </remarks>
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        if (Parent is null)
            return;
        RegisterWithAncestorScrollers();
        RegisterWithRoot();
        AttachOverlayIfPossible();
        SyncOverlayBounds();
        // Moved into a tree whose overlay already covers it (or out of one, a branch taken off its surface): checked where it is now.
        UpdateCovered();
    }

    /// <summary>Called by the root handler when it connects/disconnects, to (re)try attaching the overlay.</summary>
    internal void NotifyRootAttached() => AttachOverlayIfPossible();

    /// <summary>Called by the root handler right before it disconnects.</summary>
    internal void NotifyRootDetached()
    {
        ResetSnapshot();
        DetachOverlay();
    }

    private void ResetSnapshot()
    {
        _restoreTimer?.Dispose();
        _restoreTimer = null;
        _movingScrollers = 0;
        _ancestorAnimations?.Clear();
        _captureGeneration++;
        _capturing = false;
        _covered = false; // its next surface's overlay layer covers it again, or not
        var hidden = _coveredWithoutSnapshot;
        _coveredWithoutSnapshot = false;
        if (_snapshot is null)
        {
            if (hidden)
                ApplyNativeHidden();
            return;
        }
        _snapshot = null;
        ApplyNativeHidden();
        InvalidatePaint();
        OnPropertyChanged(nameof(IsShowingSnapshot));
    }

    /// <summary>
    /// Whether the native view is hidden: a snapshot is drawn in its place (or it is covered and could not be captured), or this view
    /// is not shown (it or a drawn ancestor is invisible, e.g. the collapsed content of an expander), since the overlay sits above the
    /// surface.
    /// </summary>
    internal bool IsNativeHidden => _snapshot is not null || _coveredWithoutSnapshot || _notShown || _inSkeleton;

    private bool _inSkeleton; // a bone of a skeleton made from content stands in its place

    /// <summary>In a skeleton made from content the native view is hidden and a bone of its bounds drawn instead.</summary>
    internal override void OnSkeletonChanged()
    {
        base.OnSkeletonChanged();
        UpdateSkeletonHidden();
    }

    /// <inheritdoc />
    internal override void OnGetRenderProps(ref SkUiRenderProps props)
    {
        base.OnGetRenderProps(ref props);
        if (SkeletonState is { InSkeleton: true } || _inSkeleton)
            UpdateSkeletonHidden(); // added to a skeleton, or left one
    }

    /// <summary>Hides the native view while a bone stands in its place (also when it is added to a skeleton).</summary>
    private void UpdateSkeletonHidden()
    {
        var inSkeleton = !SkUiSkeletonScope.Resolve(this).DrawsAsIs;
        if (inSkeleton == _inSkeleton)
            return;
        _inSkeleton = inSkeleton;
        ApplyNativeHidden();
    }

    private void ApplyNativeHidden() => SetNativeHidden(IsNativeHidden);

    // Watched only while parented: IsShown keeps tracker state for this branch, which goes with the subscription. A
    // trade-off: a tree with hosted native views always pays the tracker's walk of the watched branches on parent and
    // visibility changes (not its free path), so that native views under hidden drawn content are hidden.
    private void WatchShown(bool watch)
    {
        if (watch == _watchingShown)
            return;
        _watchingShown = watch;
        if (watch)
            IsShownChanged += OnIsShownChanged;
        else
            IsShownChanged -= OnIsShownChanged;
        OnIsShownChanged(this, EventArgs.Empty);
    }

    private void OnIsShownChanged(object? sender, EventArgs e)
    {
        var notShown = _watchingShown && !IsShown;
        if (notShown == _notShown)
            return;
        _notShown = notShown;
        if (!notShown)
            SyncOverlayBounds(); // placed before it shows again (it may have moved while hidden)
        ApplyNativeHidden();
    }

    /// <summary>
    /// Root-relative arranged bounds: this node's <see cref="IView.Frame"/> plus every ancestor's Frame and
    /// translation offsets up to (excluding) the standalone root. Scroll offsets on ancestor
    /// <see cref="SkUiScrollView"/> nodes, the root included, are subtracted so overlays track painted content. See the type-level
    /// remarks for the rotation/scale/opacity limit.
    /// </summary>
    internal Rect ComputeRootRelativeFrame() => RootRelativeFrame(this);

    /// <summary>
    /// Root-relative rectangle the overlay may draw and take touches in: the intersection of the viewports of ancestor
    /// scrollers (what views drawn over them do not cover: a native view shows above the drawn surface) and of ancestors that
    /// clip their children (<see cref="SkUiView.ClipToBounds"/>). Empty when scrolled out.
    /// </summary>
    internal Rect ComputeRootRelativeClip()
    {
        var clip = new Rect(double.NegativeInfinity / 2, double.NegativeInfinity / 2, double.PositiveInfinity, double.PositiveInfinity);
        var clipped = false;
        SkUiView child = this;
        for (var ancestor = DrawnParent(this); ancestor is not null; child = ancestor, ancestor = IsSurfaceRoot(ancestor) ? null : DrawnParent(ancestor))
        {
            // The overlay layer is over the root's viewport, not in it.
            var scrolls = ancestor is SkUiScrollView && child is not SkUiSurfaceOverlay;
            if (!scrolls && !ancestor.ClipsHostedViews)
                continue;
            var rect = RootRelativeFrame(ancestor);
            // A scroller shows its content in its scrollport only (not in a reserved scroll bar gutter), and a native view not
            // under the bars and sticky parts drawn over it.
            if (scrolls)
            {
                var port = ((SkUiScrollView)ancestor).UncoveredScrollport;
                rect = new Rect(rect.X + port.X, rect.Y + port.Y, port.Width, port.Height);
            }
            clip = clipped ? clip.Intersect(rect) : rect;
            clipped = true;
            if (clip.Width <= 0 || clip.Height <= 0)
                return Rect.Zero;
        }
        return clipped ? clip : new Rect(-1e6, -1e6, 2e6, 2e6);
    }

    /// <summary>
    /// Root-relative arranged rectangle of <paramref name="node"/> (translations and ancestor scroll offsets). Empty
    /// before <paramref name="node"/> is arranged: MAUI's default Frame is (0, 0, -1, -1), and platform views reject a
    /// negative size (the root can attach an overlay before layout runs).
    /// </summary>
    internal static Rect RootRelativeFrame(SkUiView node)
    {
        double x = 0, y = 0;
        for (var current = node; !IsSurfaceRoot(current);)
        {
            x += current.Frame.X + current.TranslationX;
            y += current.Frame.Y + current.TranslationY;
            var parent = current.SkiaParent!;
            // The surface root can be the scroller itself; its overlay layer is not part of what it scrolls.
            if (parent is SkUiScrollView scroll && current is not SkUiSurfaceOverlay)
            {
                var offset = scroll.VisualScrollOffset;
                x -= offset.X;
                y -= offset.Y;
            }
            current = parent;
        }
        return new Rect(x, y, Math.Max(0, node.Frame.Width), Math.Max(0, node.Frame.Height));
    }

    /// <summary>
    /// Whether <paramref name="node"/> owns the surface: root-relative coordinates start at its top left, and the platform places it.
    /// </summary>
    private static bool IsSurfaceRoot(SkUiView node) => node.Handler is not null || node.SkiaParent is null;

    /// <summary>What <paramref name="node"/> is drawn in: its parent, or the overlay layer for an open sheet that shows there.</summary>
    private static SkUiView? DrawnParent(SkUiView node) => ((ISkUiRenderable)node).RenderParent as SkUiView;

    /// <summary>Repositions the native overlay after an ancestor scroll offset change (no local rearrange).</summary>
    internal void NotifyAncestorScrollOffsetChanged()
    {
#if WINDOWS
        // Windows keeps the overlay a touch drag started on live (hiding it would drop the contact), even while its
        // snapshot is shown: keep it placed.
        SyncOverlayBounds();
#else
        if (_snapshot is null)
            SyncOverlayBounds(); // hidden while a snapshot is shown: restored with fresh bounds
#endif
        UpdateCovered(); // scrolled under a sheet's panel, or out from under it
    }

    /// <summary>Registers with every ancestor scroller so offset sync stays O(overlays) instead of O(tree).</summary>
    private void RegisterWithAncestorScrollers()
    {
        UnregisterFromAncestorScrollers();
        for (var ancestor = Parent as SkUiView; ancestor is not null; ancestor = ancestor.Parent as SkUiView)
        {
            if (ancestor is not SkUiScrollView scroll)
                continue;
            scroll.RegisterOverlayDescendant(this);
            _registeredScrollers ??= [];
            _registeredScrollers.Add(scroll);
        }
    }

    /// <summary>Registers with the outermost drawn ancestor (again, when a branch above it moved to another tree).</summary>
    private void RegisterWithRoot()
    {
        SkUiView root = this;
        while (root.SkiaParent is { } parent)
            root = parent;
        if (ReferenceEquals(root, _registeredRoot))
            return;
        UnregisterFromRoot();
        _registeredRoot = root;
        root.RegisterNativeHost(this);
    }

    private void UnregisterFromRoot()
    {
        _registeredRoot?.UnregisterNativeHost(this);
        _registeredRoot = null;
    }

    /// <summary>Drops registrations from ancestor scrollers when this overlay leaves the tree.</summary>
    private void UnregisterFromAncestorScrollers()
    {
        if (_registeredScrollers is null || _registeredScrollers.Count == 0)
            return;
        foreach (var scroll in _registeredScrollers)
            scroll.UnregisterOverlayDescendant(this);
        _registeredScrollers.Clear();
    }

    partial void AttachOverlayIfPossible();
    partial void DetachOverlay();
    partial void SyncOverlayBounds();
    partial void StartCapture(Action<SKImage?> done, ref bool started);
    partial void SetNativeHidden(bool hidden);

    /// <summary>Measures the hosted view where the platform needs more than MAUI's own measure (Windows); else leaves <paramref name="measured"/> <c>null</c>.</summary>
    partial void MeasureNative(double widthConstraint, double heightConstraint, ref Size? measured);

    /// <summary>
    /// Where the platform placed the native view, read back from it (root-relative DIPs); null when it is not attached
    /// (no platform root, or the headless target). Diagnostics and the device tests' hosted check compare it with
    /// <see cref="ComputeRootRelativeFrame"/> and <see cref="ComputeRootRelativeClip"/>.
    /// </summary>
    internal SkUiOverlayPlacement? GetNativePlacement()
    {
        SkUiOverlayPlacement? placement = null;
        ReadNativePlacement(ref placement);
        return placement;
    }

    partial void ReadNativePlacement(ref SkUiOverlayPlacement? placement);

    /// <summary>Hides the soft keyboard of the native view, whose focus was taken away: on Android it does not go with the focus.</summary>
    partial void HideNativeKeyboard();

#if !(ANDROID || IOS || MACCATALYST || WINDOWS)
    /// <summary>Test hook (headless target, no platform overlay): runs where the native view would be placed.</summary>
    internal Action? PlacedForTests { get; set; }

    partial void SyncOverlayBounds() => PlacedForTests?.Invoke();

    /// <summary>Test hook (headless target): runs where the native view's soft keyboard would be hidden.</summary>
    internal Action? KeyboardHiddenForTests { get; set; }

    partial void HideNativeKeyboard() => KeyboardHiddenForTests?.Invoke();
#endif

    /// <summary>
    /// How far (DIPs, per edge) the native placement may be from the drawn tree's in <see cref="FindNativePlacementMismatch"/>:
    /// Android places views on whole pixels, less than one DIP on any density. Settable so a check can prove it fails.
    /// </summary>
    internal static double NativePlacementTolerance { get; set; } = 1.01;

    /// <summary>
    /// Compares where the platform shows the native view (<see cref="GetNativePlacement"/>) with where the drawn tree
    /// places it: shown or hidden, and while shown its frame and visible rectangle. Null when they agree; otherwise a
    /// description. A hidden native view keeps its last geometry (it is placed again before it shows), so only its
    /// visibility is compared. Shared by the device tests' hosted check and the overlay demo page.
    /// </summary>
    internal string? FindNativePlacementMismatch()
    {
        if (GetNativePlacement() is not { } placement)
            return "is not attached to the surface";
        var frame = ComputeRootRelativeFrame();
        var visible = frame.Intersect(ComputeRootRelativeClip());
        var hasVisible = visible.Width > 0 && visible.Height > 0;
        var shown = hasVisible && !IsNativeHidden;
        if (placement.IsShown != shown)
            return $"is {(placement.IsShown ? "shown" : "hidden")}, expected {(shown ? "shown" : "hidden")} (visible {Format(hasVisible ? visible : Rect.Zero)}, snapshot {IsShowingSnapshot})";
        if (!shown)
            return null;
        if (!Near(placement.Frame, frame))
            return $"frame {Format(placement.Frame)}, expected {Format(frame)}";
        if (!Near(placement.Visible, visible))
            return $"visible {Format(placement.Visible)}, expected {Format(visible)}";
        return null;

        static bool Near(Rect actual, Rect expected)
        {
            var tolerance = NativePlacementTolerance;
            return Math.Abs(actual.X - expected.X) <= tolerance && Math.Abs(actual.Y - expected.Y) <= tolerance
                && Math.Abs(actual.Right - expected.Right) <= tolerance && Math.Abs(actual.Bottom - expected.Bottom) <= tolerance;
        }

        static string Format(Rect rect) => $"({rect.X:F1}, {rect.Y:F1}, {rect.Width:F1} × {rect.Height:F1})";
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        // The hosted native view is read by the platform itself.
        info.IsNative = true;
    }
}
