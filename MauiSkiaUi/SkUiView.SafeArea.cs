namespace MauiSkiaUi;

public partial class SkUiView
{
    /// <summary>
    /// The bindable property behind <c>SafeAreaEdges</c> (MAUI 10) on the drawn containers that have it in MAUI (layouts,
    /// content views, borders, scroll, swipe and refresh views). It is opt-in: every drawn container goes edge to edge until
    /// the app sets it (MAUI's layouts default to <c>Container</c>; drawn layouts kept 1.x's edge-to-edge default). Only a
    /// surface root applies it (<see cref="SafeAreaInset"/>): drawn views inside a surface accept it and ignore it.
    /// </summary>
    internal static readonly BindableProperty SafeAreaEdgesShared = BindableProperty.Create(
        "SafeAreaEdges", typeof(SafeAreaEdges), BindableDeclaringType, SafeAreaEdges.Default,
        propertyChanged: (bindable, _, _) => ((SkUiView)bindable).OnSafeAreaEdgesChanged(),
        defaultValueCreator: bindable => ((SkUiView)bindable).DefaultSafeAreaEdges);

    private static readonly BindablePropertyKey SafeAreaInsetsPropertyKey = BindableProperty.CreateReadOnly(
        nameof(SafeAreaInsets), typeof(Thickness), BindableDeclaringType, default(Thickness),
        defaultValueCreator: bindable => ((SkUiView)bindable).StartTrackingSafeAreaInsets());

    /// <summary>Bindable property for <see cref="SafeAreaInsets"/> (read-only).</summary>
    public static readonly BindableProperty SafeAreaInsetsProperty = SafeAreaInsetsPropertyKey.BindableProperty;

    /// <summary>
    /// On a surface root: how far the window's bars, notch and home indicator reach into it on each edge, in DIPs, whatever its
    /// <c>SafeAreaEdges</c> say; it follows rotation and window resizes. Zero on drawn views inside a surface, which do not apply
    /// the safe area: an edge-to-edge page binds its bars' padding and a scroller's <c>ViewportInsets</c> to the root's. Nothing
    /// asks the platform for it until it is first read. SkiaUi extension.
    /// </summary>
    public Thickness SafeAreaInsets => (Thickness)GetValue(SafeAreaInsetsProperty);

    private bool _tracksSafeAreaInsets;

    /// <summary>The first read of <see cref="SafeAreaInsets"/>: its value now, kept up to date from here on.</summary>
    private Thickness StartTrackingSafeAreaInsets()
    {
        // Read before the view is in a window: the window's insets are known from then on, also without a new arrange. Before
        // tracking starts: on a view already loaded, MAUI invokes the handler right here, inside this value's creation, where
        // setting the value would create it again.
        Loaded += (_, _) => UpdateSafeAreaInsets(Frame);
        _tracksSafeAreaInsets = true;
        return WindowInsetsFor(Frame);
    }

    /// <summary>A surface root is arranged to <paramref name="frame"/> by its native parent (or loaded): <see cref="SafeAreaInsets"/> follows the window.</summary>
    private void UpdateSafeAreaInsets(Rect frame)
    {
        if (!_tracksSafeAreaInsets || SkiaParent is not null || _relayingOut)
            return;
        SetValue(SafeAreaInsetsPropertyKey, WindowInsetsFor(frame));
    }

    /// <summary>On a surface root: how far the window's insets reach into it now (zero inside a surface), asked of the platform on each read.</summary>
    internal Thickness SurfaceWindowInsets => WindowInsetsFor(Frame);

    /// <summary>How far the window's insets reach into a surface root arranged to <paramref name="frame"/>.</summary>
    private Thickness WindowInsetsFor(Rect frame)
    {
        // Inside a surface, or not arranged yet.
        if (SkiaParent is not null || frame.Width <= 0 || frame.Height <= 0)
            return default;
        var (window, origin, safeArea) = WindowPlacement();
        var placed = new Rect(origin.X - Frame.X + frame.X, origin.Y - Frame.Y + frame.Y, frame.Width, frame.Height);
        return SafeAreaPadding((SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container),
            placed, window, safeArea, double.PositiveInfinity);
    }

    private (Size Window, Point Origin, Thickness SafeArea) WindowPlacement() =>
        WindowPlacementOverride?.Invoke(this)
            ?? (SkUiWindowMetrics.WindowSize(this), SkUiWindowMetrics.LayoutOrigin(this), SkUiWindowMetrics.SafeAreaInsets(this));

    /// <summary>
    /// The value <c>SafeAreaEdges</c> reads before it is set: <c>None</c> (edge to edge), or MAUI's <c>Default</c> on the
    /// scroll view. <see cref="SafeAreaRegions.Default"/> on an edge keeps nothing clear on drawn views.
    /// </summary>
    private protected virtual SafeAreaEdges DefaultSafeAreaEdges => SafeAreaEdges.None;

    /// <summary>
    /// Test hook: the window a surface root is in (its size, the root's origin in it before this arrange, the safe area),
    /// instead of the platform's.
    /// </summary>
    [ThreadStatic] internal static Func<SkUiView, (Size Window, Point Origin, Thickness SafeArea)>? WindowPlacementOverride;

    /// <summary>
    /// Test hook: runs where a surface root's handler arranges its native view, as the platform's text input placing the
    /// keyboard again for the new frame does (<c>SkUiAppleTextInput.SurfaceArranged</c>).
    /// </summary>
    [ThreadStatic] internal static Action<SkUiView>? PlatformArrangedOverride;

    /// <summary>What a surface root keeps for the safe area, created the first time it pads itself or follows the keyboard.</summary>
    private sealed class SafeAreaState
    {
        public Thickness Inset;
        public double KeyboardTop = double.PositiveInfinity;
        public bool RevealAfterArrange;
        public SkUiFocusManager? KeyboardFocus;
    }

    private SafeAreaState? _safeArea;
    private bool _relayingOut;

    /// <summary>
    /// The padding a surface root adds for the safe area: its overlap with the window's insets on each edge its
    /// <c>SafeAreaEdges</c> keeps clear, and the soft keyboard's cover of its bottom for <see cref="SafeAreaRegions.SoftInput"/>.
    /// Zero for drawn views inside a surface.
    /// </summary>
    private protected Thickness SafeAreaInset => _safeArea?.Inset ?? default;

    /// <summary>
    /// The soft keyboard's share of <see cref="SafeAreaInset"/>'s bottom: what goes from it when the keyboard hides. Zero unless this is a
    /// surface root that keeps its bottom clear of the keyboard.
    /// </summary>
    internal double SafeAreaKeyboardPadding =>
        _safeArea is { } state && double.IsFinite(state.KeyboardTop) && IsSoftInput(SafeAreaEdgesValue.Bottom)
            ? Math.Max(0, state.Inset.Bottom - SafeAreaInsetFor(Frame, double.PositiveInfinity).Bottom)
            : 0;

    /// <summary>The safe area padding in use (tests).</summary>
    internal Thickness SafeAreaInsetInUse => SafeAreaInset;

    private void OnSafeAreaEdgesChanged()
    {
        // Applied by the next arrange of a surface root (MAUI lays it out again for it).
        if (SkiaParent is null)
            InvalidateMeasure();
    }

    /// <summary>
    /// The soft keyboard begins at <paramref name="surfaceY"/> (surface DIPs; positive infinity: none), reported by the focus
    /// manager of the surface this view is the root of: a root that keeps its bottom clear of it lays out again. Returns
    /// whether its bottom padding changes, so the focused field is revealed after that layout (in the smaller viewports), not now.
    /// </summary>
    internal bool OnKeyboardTopChanged(double surfaceY, SkUiFocusManager focus)
    {
        // Kept while the bottom ignores the keyboard too: SoftInput set later pads for where the keyboard is then.
        if (_safeArea is null && double.IsPositiveInfinity(surfaceY))
            return false;
        var state = _safeArea ??= new SafeAreaState();
        state.KeyboardTop = surfaceY;
        state.KeyboardFocus = focus;
        if (!IsSoftInput(SafeAreaEdgesValue.Bottom))
            return false;
        InvalidateMeasure();
        // Exact, as UpdateSafeAreaInset: the arrange that applies a changed bottom reveals the field.
        return SkiaParent is null && SafeAreaInsetFor(Frame).Bottom != SafeAreaInset.Bottom;
    }

    /// <summary>
    /// After a root made room for the keyboard: the focus manager keeps the focused field in view again, in the smaller
    /// viewports (its drawn scrollers no longer need room of their own for the keyboard). Also after a root that was
    /// <paramref name="resized"/> while the keyboard is up (an app that shrinks its page to end at the keyboard's top): the
    /// drawn scrollers' room for the keyboard is measured from their new viewports, not kept from the old ones (issue #120).
    /// </summary>
    /// <param name="resized">Whether this arrange changed the root's size.</param>
    /// <param name="revealsBefore">The focus manager's <see cref="SkUiFocusManager.RevealCount"/> before the arrange.</param>
    private void RevealFocusedFieldAfterArrange(bool resized, int revealsBefore)
    {
        if (_safeArea is not { KeyboardFocus: { } focus } state)
            return;
        var padded = state.RevealAfterArrange;
        state.RevealAfterArrange = false;
        if (!padded && (!resized || double.IsPositiveInfinity(state.KeyboardTop)))
            return;
        // Once per arrange: not when one ran during it already (the platform placed the keyboard again for the new frame), nor
        // while a root that keeps its bottom clear of the keyboard is about to pad again: the arrange that applies the padding
        // reveals (exact, as OnKeyboardTopChanged: a changed padding).
        if (focus.RevealCount != revealsBefore
            || (IsSoftInput(SafeAreaEdgesValue.Bottom) && SafeAreaInsetFor(Frame).Bottom != SafeAreaInset.Bottom))
            return;
        focus.RevealFocusedField();
    }

    private SafeAreaEdges SafeAreaEdgesValue => (SafeAreaEdges)GetValue(SafeAreaEdgesShared);

    /// <summary>
    /// A surface root is arranged to <paramref name="frame"/> by its native parent: takes the safe area insets of the window
    /// again, and returns whether the padding changed (the root then measures again).
    /// </summary>
    private bool UpdateSafeAreaInset(Rect frame)
    {
        if (SkiaParent is not null || _relayingOut)
            return false;
        var inset = SafeAreaInsetFor(frame);
        // Exact: an unchanged padding keeps the layout.
        if (inset == SafeAreaInset)
            return false;
        var state = _safeArea ??= new SafeAreaState();
        state.RevealAfterArrange |= state.KeyboardFocus is not null && inset.Bottom != state.Inset.Bottom;
        state.Inset = inset;
        return true;
    }

    /// <summary>The padding of a surface root arranged to <paramref name="frame"/> per its <c>SafeAreaEdges</c>.</summary>
    private Thickness SafeAreaInsetFor(Rect frame) => SafeAreaInsetFor(frame, _safeArea?.KeyboardTop ?? double.PositiveInfinity);

    /// <summary><see cref="SafeAreaInsetFor(Rect)"/> with the keyboard's top at <paramref name="keyboardTop"/> (positive infinity: none).</summary>
    private Thickness SafeAreaInsetFor(Rect frame, double keyboardTop)
    {
        var edges = SafeAreaEdgesValue;
        var (left, top, right, bottom) = (edges.Left, edges.Top, edges.Right, edges.Bottom);
        var inset = default(Thickness);
        // Nothing to keep clear (content views by default) asks the platform for nothing.
        if (IsContainer(left) || IsContainer(top) || IsContainer(right) || IsContainer(bottom) || IsSoftInput(bottom))
        {
            var (window, origin, safeArea) = WindowPlacement();
            // The native view still has the previous frame: its parent's origin plus the new frame's position.
            var placed = new Rect(origin.X - Frame.X + frame.X, origin.Y - Frame.Y + frame.Y, frame.Width, frame.Height);
            inset = SafeAreaPadding((left, top, right, bottom), placed, window, safeArea, keyboardTop);
        }
        return inset;
    }

    // MAUI's own tests (SafeAreaEdges.IsContainer / IsSoftInput) are internal.
    private static bool IsContainer(SafeAreaRegions region) => Includes(region, SafeAreaRegions.Container);

    private static bool IsSoftInput(SafeAreaRegions region) => Includes(region, SafeAreaRegions.SoftInput);

    private static bool Includes(SafeAreaRegions region, SafeAreaRegions flag) =>
        region == SafeAreaRegions.All || (region != SafeAreaRegions.Default && (region & flag) == flag);

    /// <summary>
    /// The padding of a view at <paramref name="placed"/> in a window of <paramref name="window"/> with
    /// <paramref name="safeArea"/> insets: on each edge kept clear of the bars and notch, how far the insets reach into the
    /// view; at the bottom, with <see cref="SafeAreaRegions.SoftInput"/>, also the keyboard's cover (its top at
    /// <paramref name="keyboardTop"/> in the view's coordinates). An unknown window size (zero) keeps only the start edges.
    /// </summary>
    internal static Thickness SafeAreaPadding((SafeAreaRegions Left, SafeAreaRegions Top, SafeAreaRegions Right, SafeAreaRegions Bottom) regions,
        Rect placed, Size window, Thickness safeArea, double keyboardTop)
    {
        var known = window.Width > 0 && window.Height > 0;
        var left = IsContainer(regions.Left) ? Math.Max(0, safeArea.Left - placed.X) : 0;
        var top = IsContainer(regions.Top) ? Math.Max(0, safeArea.Top - placed.Y) : 0;
        var right = known && IsContainer(regions.Right) ? Math.Max(0, placed.Right - (window.Width - safeArea.Right)) : 0;
        var bottom = known && IsContainer(regions.Bottom) ? Math.Max(0, placed.Bottom - (window.Height - safeArea.Bottom)) : 0;
        if (IsSoftInput(regions.Bottom) && double.IsFinite(keyboardTop))
            bottom = Math.Max(bottom, placed.Height - keyboardTop);
        return new Thickness(
            Math.Min(left, placed.Width), Math.Min(top, placed.Height), Math.Min(right, placed.Width), Math.Min(Math.Max(0, bottom), placed.Height));
    }
}
