using Microsoft.Maui.Layouts;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using System.Windows.Input;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>Base for Skia-drawn views, with layout that does not require a handler.</summary>
public partial class SkUiView : View, ISkUiView, ISkUiRenderable, ISkUiGestureElement, ISkUiBadgeHost, ISkUiShadowCaster, ISkUiAnimationTarget
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiView);

    private bool _measureDirty = true;
    private bool _arrangeDirty = true;
    private Rect _lastArrangeBounds;
    // The parent's children space the frame was mirrored in (right to left), -1 when not mirrored: a parent whose space
    // changed (a right-to-left list that grew) arranges the child again although its bounds did not change.
    private double _lastMirrorSpace = -1;
    private Size _lastConstraint;
    private Size _measuredSize;
    private bool _hwAccelerated;
    private int _updateDepth;
    private bool _paintPending;
    private bool _layoutPending;
    private bool _ownLayoutPending; // this node's own measure changed (not only a descendant's)
    private bool _laidOut;          // measured and arranged at least once
    private bool _relayoutPending;  // surface roots: a descendant's measure changed, relaid out before the next frame
    private Size _askedAtOwnSize = NotAskedAtOwnSize; // surface roots: the constraint at the root's own size the native layout was asked about
    private Visibility _effectiveVisibility = Visibility.Visible; // IView.Visibility when last invalidated (MAUI's default)
    private SkUiRenderDirty _renderPending;
    private SkUiRenderState? _renderState;
#if SKUI_DIAGNOSTICS
    private int _diagnosticRecordFrameCount;
    private double _diagnosticRecordFrameTotalMs;
#endif
    private SkUiGestureSet? _gestures;
    private SkUiMauiGestures? _mauiGestures;
    private SkUiMauiTapWatch? _mauiTapWatch;
    private SkUiPointerRouter? _router;
    private SkUiTapGestureRecognizer? _tap;
    private bool _mauiGesturesReported;
    private SkUiAnimationClock? _animationClock;
    private ICommand? _tappedCommand;

    /// <summary>
    /// The value a constructor body starts the applied state of <paramref name="property"/> from: what a style already
    /// set, else <paramref name="defaultValue"/>. MAUI applies app-level implicit styles while its base <c>View</c>
    /// constructor runs, so property change callbacks can run before a control's constructor body, which must not reset
    /// what they applied. State the callbacks use is therefore ready before any constructor body (field initializers, or
    /// created on first use when it needs the control), and a constructor body that starts a field from a virtual
    /// default goes through this. Reads the store only when the property is set: an unstyled control adds no entries. Also
    /// for a property with a <c>defaultValueCreator</c> that layout or drawing reads: MAUI stores such a default on its first
    /// read (about 230 bytes per view) and then reports the property as set.
    /// </summary>
    private protected T StyledOr<T>(BindableProperty property, T defaultValue) => IsSet(property) ? (T)GetValue(property) : defaultValue;

    /// <summary>
    /// Writes a value the control produced itself (a drag, a tap, typing, a picker choice, a value it clamped or derived)
    /// to one of its own bindable properties as a handler value, so one-way bindings keep applying
    /// (<see cref="SkUiWriteBack.WriteBack"/>). Skipped when the property already holds <paramref name="value"/>.
    /// </summary>
    private protected void WriteBack(BindableProperty property, object? value) => SkUiWriteBack.WriteBack(this, property, value);

    /// <summary>Bindable opt-in tap command.</summary>
    public static readonly BindableProperty TappedCommandProperty = BindableProperty.Create(
        nameof(TappedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).OnTappedCommandChanged((ICommand?)value));
    /// <summary>Bindable tap command parameter.</summary>
    public static readonly BindableProperty TappedCommandParameterProperty = BindableProperty.Create(
        nameof(TappedCommandParameter), typeof(object), BindableDeclaringType, null);
    /// <summary>Optional command; passive nodes participate when it can execute.</summary>
    public ICommand? TappedCommand { get => (ICommand?)GetValue(TappedCommandProperty); set => SetValue(TappedCommandProperty, value); }
    /// <summary>Parameter supplied to the tap command.</summary>
    public object? TappedCommandParameter { get => GetValue(TappedCommandParameterProperty); set => SetValue(TappedCommandParameterProperty, value); }
    /// <summary>Sets the tap command (same as the property setter).</summary>
    public SkUiView SetTappedCommand(ICommand? value) { TappedCommand = value; return this; }
    private void OnTappedCommandChanged(ICommand? value) { _tappedCommand = value; }
    /// <summary>Sets the tap parameter (same as the property setter).</summary>
    public SkUiView SetTappedCommandParameter(object? value) { TappedCommandParameter = value; return this; }
    /// <summary>The Core trees this view hosts (a Core host's content, scroll bars): they follow its enabled state.</summary>
    private List<Core.SkUiCoreNode>? _coreRoots;

    /// <summary><paramref name="node"/> became (<c>true</c>) or stopped being a Core tree this view hosts.</summary>
    internal void SetHostsCoreRoot(Core.SkUiCoreNode node, bool hosts)
    {
        if (hosts)
            (_coreRoots ??= []).Add(node);
        else
            _coreRoots?.Remove(node);
    }

    /// <summary>
    /// Any object the app wants to keep with this view (an id, a model, a cache). SkiaUi never reads or changes it. Not a
    /// bindable property: it raises no change notification and takes no part in layout, drawing or input.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>Sets <see cref="Tag"/> (same as the property setter).</summary>
    public SkUiView SetTag(object? value)
    {
        Tag = value;
        return this;
    }

    /// <summary>Whether an eligible captured pointer is currently pressed inside this node.</summary>
    public bool IsPressed { get; private set; }

    /// <summary>
    /// Whether a hovering pointer (mouse, trackpad, pen or iPad pointer) is over this view or one of its descendants.
    /// Drives the <c>PointerOver</c> visual state; touch-only devices never set it. MAUI's own flag is internal and set
    /// by native views, which drawn views do not have.
    /// </summary>
    public bool IsPointerOver { get; private set; }

    /// <summary>Where the last press started, in this view's coordinates (ripple origin).</summary>
    internal Point PressPosition { get; private set; }

    private bool _showsPressEffect;
    private SkUiPressFeedback _pressFeedback;
    private SkUiPressAnimator? _pressEffect;
    private double _pressedScale = -1;
    private Thickness _hitSlop;
    private double _minimumTouchTargetSize;
    private SkUiPressAnimator? _pressScaleEffect;

    /// <summary>Bindable <see cref="ShowsPressEffect"/>.</summary>
    public static readonly BindableProperty ShowsPressEffectProperty = BindableProperty.Create(nameof(ShowsPressEffect), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiView)view).OnShowsPressEffectChanged((bool)value));

    /// <summary>
    /// Draws the look's press feedback (<see cref="SkUiLook.DrawPressOverlay"/>: a dim or a ripple from the press point)
    /// over this view and its children while it is pressed, clipped to its rounded shape (a label's or border's corner
    /// radii). For containers that act as one button (a card, an icon with text): the view needs a tap handler
    /// (<see cref="Tapped"/> or <see cref="TappedCommand"/>) to be pressed. Buttons draw their own feedback.
    /// <see cref="PressFeedback"/> fades the view instead.
    /// </summary>
    public bool ShowsPressEffect { get => (bool)GetValue(ShowsPressEffectProperty); set => SetValue(ShowsPressEffectProperty, value); }

    /// <summary>Sets <see cref="ShowsPressEffect"/> (same as the property setter).</summary>
    public SkUiView SetShowsPressEffect(bool value)
    {
        ShowsPressEffect = value;
        return this;
    }

    private void OnShowsPressEffectChanged(bool value)
    {
        if (_showsPressEffect == value) return;
        _showsPressEffect = value;
        InvalidatePaint();
        InvalidateRender(SkUiRenderDirty.Props); // a fade in progress
    }

    /// <summary>Bindable <see cref="PressFeedback"/>.</summary>
    public static readonly BindableProperty PressFeedbackProperty = BindableProperty.Create(nameof(PressFeedback), typeof(SkUiPressFeedback), BindableDeclaringType,
        SkUiPressFeedback.Overlay, validateValue: SkUiValidate.PressFeedback,
        propertyChanged: (view, _, value) => ((SkUiView)view).OnPressFeedbackChanged((SkUiPressFeedback)value));

    /// <summary>
    /// How <see cref="ShowsPressEffect"/> shows the press: the look's overlay (<see cref="SkUiPressFeedback.Overlay"/>, default),
    /// or <see cref="SkUiPressFeedback.Fade"/>: the view and its children fade to <see cref="SkUiLook.PressedContentOpacity"/>,
    /// which shows on dark content (an icon glyph) where the dark tint hardly does. The fade is composited: its frames
    /// re-record nothing, and it multiplies <see cref="VisualElement.Opacity"/> (an opacity animation and the fade do not
    /// affect each other).
    /// </summary>
    public SkUiPressFeedback PressFeedback { get => (SkUiPressFeedback)GetValue(PressFeedbackProperty); set => SetValue(PressFeedbackProperty, value); }

    /// <summary>Sets <see cref="PressFeedback"/> (same as the property setter, but throws on an undefined value).</summary>
    public SkUiView SetPressFeedback(SkUiPressFeedback value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        PressFeedback = value;
        return this;
    }

    private void OnPressFeedbackChanged(SkUiPressFeedback value)
    {
        if (_pressFeedback == value) return;
        _pressFeedback = value;
        _pressEffect?.Stop(); // its frames end with it
        _pressEffect = null; // the next press animates the new feedback
        InvalidatePaint();
        InvalidateRender(SkUiRenderDirty.Props);
    }

    /// <summary>Bindable <see cref="PressEffectColor"/>.</summary>
    public static readonly BindableProperty PressEffectColorProperty = BindableProperty.Create(nameof(PressEffectColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, _) => ((SkUiView)view).OnPressEffectColorChanged());

    /// <summary>
    /// The color of the press feedback: a button's, an image button's or a chip's own, and that of <see cref="ShowsPressEffect"/>;
    /// <c>null</c> (default): the look's. A rippling look draws the ripple in it; another one fades a tint of it in over the control with the press,
    /// in place of fading or darkening a button's fill. Its own opacity is used as it is: a button draws it behind its text, an
    /// image button, a card or a list item over the content, which an opaque color hides while pressed.
    /// <see cref="SkUiPressFeedback.Fade"/> draws nothing over the content, so it does not use it.
    /// </summary>
    // Read from the store, and only while a press shows: no field for it on every view.
    public Color? PressEffectColor { get => (Color?)GetValue(PressEffectColorProperty); set => SetValue(PressEffectColorProperty, value); }

    /// <summary>Sets <see cref="PressEffectColor"/> (same as the property setter; <c>null</c>: the look's).</summary>
    public SkUiView SetPressEffectColor(Color? value)
    {
        PressEffectColor = value;
        return this;
    }

    /// <summary>The press color drawn: <see cref="PressEffectColor"/>; a list's item containers take the list's.</summary>
    internal virtual Color? DrawnPressEffectColor => PressEffectColor;

    /// <summary>The color to draw <paramref name="press"/> in, for the look; <c>null</c>: the look's own, or nothing shows.</summary>
    private protected SKColor? PressColorOf(SkUiPressAnimator? press) =>
        press is { IsShown: true } && DrawnPressEffectColor is { } color ? ToSkColor(color) : null;

    /// <summary>Whether a press drawn in <see cref="PressEffectColor"/> shows now (also while it fades after the release).</summary>
    internal virtual bool ShowsPressColor => DrawsPressOverlay && _pressEffect is { IsShown: true };

    /// <summary>The press color changed: a press that shows is drawn again.</summary>
    internal void OnPressEffectColorChanged()
    {
        if (ShowsPressColor)
            InvalidatePaint();
    }

    /// <summary>Bindable <see cref="HitSlop"/>.</summary>
    public static readonly BindableProperty HitSlopProperty = BindableProperty.Create(nameof(HitSlop), typeof(Thickness), BindableDeclaringType, default(Thickness),
        validateValue: SkUiValidate.ThicknessValue, propertyChanged: (view, _, value) => ((SkUiView)view).OnHitSlopChanged((Thickness)value, ((SkUiView)view)._minimumTouchTargetSize));

    /// <summary>Bindable <see cref="MinimumTouchTargetSize"/>.</summary>
    public static readonly BindableProperty MinimumTouchTargetSizeProperty = BindableProperty.Create(nameof(MinimumTouchTargetSize), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative, propertyChanged: (view, _, value) => ((SkUiView)view).OnHitSlopChanged(((SkUiView)view)._hitSlop, (double)value));

    /// <summary>
    /// How far past its rectangle the view is pressed (DIPs per side, default none), without changing its layout or drawing:
    /// a 32 DIP chevron pressed in 44 × 44. Found where no other view is under the finger, or only a container of this one (its
    /// row, a scroller), and cut by the clips of its containers (a scroller's viewport); the view nearest the finger wins
    /// between two slops. Screen readers' frame of the view grows the same way. See also <see cref="MinimumTouchTargetSize"/>.
    /// </summary>
    public Thickness HitSlop { get => (Thickness)GetValue(HitSlopProperty); set => SetValue(HitSlopProperty, value); }

    /// <summary>
    /// The smallest size the view is pressed in (DIPs, default 0: its own): a smaller view's <see cref="HitSlop"/> grows
    /// evenly on both sides of each axis up to it, as 44 (Apple) or 48 (Material) asks of touch targets.
    /// </summary>
    public double MinimumTouchTargetSize { get => (double)GetValue(MinimumTouchTargetSizeProperty); set => SetValue(MinimumTouchTargetSizeProperty, value); }

    /// <summary>Sets <see cref="HitSlop"/> (same as the property setter, but throws on a negative or non-finite side).</summary>
    public SkUiView SetHitSlop(Thickness value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        HitSlop = value;
        return this;
    }

    /// <summary>Sets <see cref="MinimumTouchTargetSize"/> (same as the property setter, but throws on a negative or non-finite size).</summary>
    public SkUiView SetMinimumTouchTargetSize(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        MinimumTouchTargetSize = value;
        return this;
    }

    private void OnHitSlopChanged(Thickness slop, double minimum)
    {
        var had = SkUiHitSlop.Has(_hitSlop, _minimumTouchTargetSize);
        (_hitSlop, _minimumTouchTargetSize) = (slop, minimum);
        var has = SkUiHitSlop.Has(slop, minimum);
        if (had || has)
            SkUiHitSlop.Track(this, has);
        InvalidateSemantics();
    }

    Thickness ISkUiInputNode.HitSlop => SkUiHitSlop.Effective(_hitSlop, _minimumTouchTargetSize, Width, Height);

    /// <summary>Bindable <see cref="BackdropBlurRadius"/>.</summary>
    public static readonly BindableProperty BackdropBlurRadiusProperty = BindableProperty.Create(nameof(BackdropBlurRadius), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative, propertyChanged: (view, _, value) => ((SkUiView)view).OnBackdropChanged((double)value, ((SkUiView)view)._backdropTint));

    /// <summary>
    /// Blurs what is drawn behind the view, inside its shape (its bounds, rounded where the view has rounded corners, and its
    /// <see cref="VisualElement.Clip"/>: give an ellipse or path shape a matching clip), with this blur radius in DIPs: a frosted bar or panel over scrolling content. 0 (default): off. The blur reads the drawn content under
    /// the view in the same surface, up to the nearest ancestor drawn in a layer of its own (one with <see cref="VisualElement.Opacity"/>
    /// below 1); hosted native views and other surfaces are not part of it. Composited: what scrolls or changes behind the view
    /// never re-records it. Costs about what an opacity layer on every card of a list does, so keep to one or two on a screen.
    /// Software surfaces, and apps whose user reduced transparency (<see cref="SkUiTransparency"/>), draw a nearly opaque fill
    /// instead: <see cref="BackdropTint"/>, else the color scheme's background, at 90 % opacity or more.
    /// </summary>
    public double BackdropBlurRadius { get => (double)GetValue(BackdropBlurRadiusProperty); set => SetValue(BackdropBlurRadiusProperty, value); }

    /// <summary>Sets <see cref="BackdropBlurRadius"/> (same as the property setter, but throws on an invalid value).</summary>
    public SkUiView SetBackdropBlurRadius(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        BackdropBlurRadius = value;
        return this;
    }

    /// <summary>Bindable <see cref="BackdropTint"/>.</summary>
    public static readonly BindableProperty BackdropTintProperty = BindableProperty.Create(nameof(BackdropTint), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).OnBackdropChanged(((SkUiView)view)._backdropBlurRadius, (Color?)value));

    /// <summary>
    /// A color filled over the blur of <see cref="BackdropBlurRadius"/> and under the view's own content and background, usually
    /// translucent (a 50–70 % white or black). <c>null</c> (default): none. No effect without a blur radius.
    /// </summary>
    public Color? BackdropTint { get => (Color?)GetValue(BackdropTintProperty); set => SetValue(BackdropTintProperty, value); }

    /// <summary>Sets <see cref="BackdropTint"/>.</summary>
    public SkUiView SetBackdropTint(Color? value)
    {
        BackdropTint = value;
        return this;
    }

    private double _backdropBlurRadius;
    private Color? _backdropTint;
    private Rendering.SkUiBackdropStyle? _backdropStyle; // the last committed (SkUiBackdrop.Apply reuses it)

    private void OnBackdropChanged(double radius, Color? tint)
    {
        (_backdropBlurRadius, _backdropTint) = (radius, tint);
        InvalidateRender(SkUiRenderDirty.Props);
    }

    /// <summary>Bindable <see cref="PressedScale"/>.</summary>
    public static readonly BindableProperty PressedScaleProperty = BindableProperty.Create(nameof(PressedScale), typeof(double), BindableDeclaringType, -1d,
        validateValue: SkUiValidate.PressedScale, propertyChanged: (view, _, value) => ((SkUiView)view).OnPressedScaleChanged((double)value));

    /// <summary>
    /// The scale the view and its children shrink to while pressed, about the anchor (the centre unless
    /// <see cref="VisualElement.AnchorX"/> / <see cref="VisualElement.AnchorY"/> move it), with the look's press and release
    /// transitions: 0.97 for a card, 0.95 for a small button. -1 (default): the look's <see cref="SkUiLook.PressedScale"/>,
    /// which is 1, none, in the built-in looks. Shown whenever the view is pressed (buttons, toggles, views with a tap), with or
    /// without <see cref="ShowsPressEffect"/> and on top of its overlay or fade. Composited: its frames re-record nothing, and
    /// it multiplies <see cref="VisualElement.Scale"/>. Only the drawing shrinks: the view is still pressed and tapped at its full size. A press
    /// that turns into a scroll springs back; reduced motion shows none.
    /// </summary>
    public double PressedScale { get => (double)GetValue(PressedScaleProperty); set => SetValue(PressedScaleProperty, value); }

    /// <summary>Sets <see cref="PressedScale"/> (same as the property setter, but throws on an invalid value).</summary>
    public SkUiView SetPressedScale(double value)
    {
        SkUiValidate.ThrowIfNotPressedScale(value, nameof(value));
        PressedScale = value;
        return this;
    }

    private void OnPressedScaleChanged(double value)
    {
        if (_pressedScale == value) return; // exact: a setter's change check
        _pressedScale = value;
        InvalidateRender(SkUiRenderDirty.Props);
    }

    /// <summary>The press scale this view shows: its own <see cref="PressedScale"/>, or the look's.</summary>
    private double EffectivePressedScale => _pressedScale > 0 ? _pressedScale : Math.Max(double.Epsilon, SkUiLookScope.Resolve(this).PressedScale);

    /// <summary>The press scale's factor on the view's scale (1 unless it is pressed or releasing with a scale).</summary>
    private float PressScale => _pressScaleEffect is { Pressed: > 0 } press ? SkUiPressAnimator.ScaledBy(press.Pressed, EffectivePressedScale) : 1;

    /// <summary>Starts or releases the press scale when the view's pressed state changes (none under reduced motion).</summary>
    private void UpdatePressScale(bool pressed)
    {
        // Exact: 1 is no scale.
        if (_pressScaleEffect is null && (!pressed || EffectivePressedScale == 1 || SkUiMotion.IsMotionReduced))
            return;
        (_pressScaleEffect ??= SkUiPressAnimator.Fade(this, () => InvalidateRender(SkUiRenderDirty.Props)))
            .SetPressed(pressed && !SkUiMotion.IsMotionReduced, PressPosition);
    }

    /// <summary>Whether the look's press overlay is drawn over the view (<see cref="ShowsPressEffect"/> without the fade).</summary>
    private bool DrawsPressOverlay => _showsPressEffect && _pressFeedback == SkUiPressFeedback.Overlay;

    /// <summary>The press fade's factor on the view's opacity (1 unless it fades on press and is pressed or releasing).</summary>
    private float PressOpacity => _showsPressEffect && _pressFeedback == SkUiPressFeedback.Fade && _pressEffect is { Pressed: > 0 } press
        ? SkUiPressAnimator.FadedOpacity(press.Pressed, SkUiLookScope.Resolve(this))
        : 1;

    /// <summary>Corner radii the press effect is clipped to (default square; labels and borders use their own).</summary>
    internal virtual CornerRadius PressEffectCornerRadii => default;

    /// <summary>The look or color scheme changed: forget the cached measure and re-record (no per-node propagation).</summary>
    internal void MarkLookChanged()
    {
        _treeLook.ThemeTold();
        ForgetLookDefaults();
        _badge?.Invalidate();
        _measureDirty = true;
        _arrangeDirty = true;
        if (_effects is { } effects)
            effects.PaintVersion++;
        // The badge's colors, sizes and font come from the scheme and the look too.
        SkUiRenderInvalidation.Mark(this, _badge is null ? SkUiRenderDirty.Content : SkUiRenderDirty.Content | SkUiRenderDirty.Adornment);
        OnEffectiveLookChanged();
    }

    SkUiAnimationClock? ISkUiTransitionHost.TransitionClock => _renderState is { HasCommitted: true } ? AnimationClock : null;

    void ISkUiTransitionHost.InvalidateTransition() => InvalidatePaint();

    SkUiLook ISkUiTransitionHost.TransitionLook => SkUiLookScope.Resolve(this);

    private void SetPressed(bool value)
    {
        if (IsPressed == value) return;
        IsPressed = value;
        if (_showsPressEffect || _pressEffect is not null)
            (_pressEffect ??= _pressFeedback == SkUiPressFeedback.Fade
                ? SkUiPressAnimator.Fade(this, () => InvalidateRender(SkUiRenderDirty.Props))
                : new SkUiPressAnimator(this)).SetPressed(value, PressPosition);
        UpdatePressScale(value);
        RaiseIsPressedChanged();
        OnPressedChanged();
        ChangeVisualState();
        InvalidatePaint();
    }

    void ISkUiInputNode.SetPointerOver(bool isOver)
    {
        if (IsPointerOver == isOver) return;
        IsPointerOver = isOver;
        SkUiHover.Changed(isOver);
        OnPropertyChanged(nameof(IsPointerOver));
        ChangeVisualState();
        if (!isOver)
        {
            _mauiGestures?.HoverEnded();
            if (TracksHover)
                OnHovered(null);
        }
    }

    void ISkUiInputNode.PointerHovered(SkUiPointerRouter router, Point position)
    {
        if (TracksHover)
            OnHovered(router.MapToNode(this, position));
        if (GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiGestures.HasPointer(GestureRecognizers))
            (_mauiGestures ??= new SkUiMauiGestures(this)).Hovered(router, position);
    }

    /// <summary>Whether the view follows a hovering pointer (<see cref="OnHovered"/>): only views that draw where it is.</summary>
    internal virtual bool TracksHover => false;

    /// <summary>A hovering pointer moved to <paramref name="position"/> (local), or left (<c>null</c>); with <see cref="TracksHover"/>.</summary>
    internal virtual void OnHovered(Point? position) { }

    /// <summary>
    /// Moves to MAUI's visual states from SkiaUi's input state, as MAUI's <c>VisualElement</c> does from the native view's:
    /// <c>CommonStates</c> is <c>Disabled</c> (also while <see cref="CanReceiveTap"/> is false, e.g. a command that
    /// cannot execute), else <c>PointerOver</c> (<see cref="IsPointerOver"/>), else <c>Normal</c>; while enabled, the
    /// focus group gets <c>Focused</c> / <c>Unfocused</c>. Controls add theirs (buttons <c>Pressed</c>, toggles their
    /// checked states). Runs on press, hover, enabled and control state changes, and when visual state groups are set.
    /// </summary>
    protected override void ChangeVisualState()
    {
        var enabled = IsVisualStateEnabled;
        var state = !enabled ? VisualStateManager.CommonStates.Disabled
            : IsInSelectedVisualState ? VisualStateManager.CommonStates.Selected
            : IsPointerOver ? VisualStateManager.CommonStates.PointerOver : VisualStateManager.CommonStates.Normal;
        // A group without the state stays in the one it was in (MAUI's VSM): an item deselected under the pointer would keep
        // its Selected look, a view enabled under it its Disabled look. Normal stands in for a missing PointerOver.
        if (!VisualStateManager.GoToState(this, state) && IsPointerOver && state == VisualStateManager.CommonStates.PointerOver)
            VisualStateManager.GoToState(this, VisualStateManager.CommonStates.Normal);
        if (enabled)
            VisualStateManager.GoToState(this, IsFocused ? VisualStateManager.CommonStates.Focused : UnfocusedState);
    }

    private bool _isSelectedItem;

    /// <summary>Whether <c>CommonStates</c> is <c>Selected</c> while enabled: a selected collection item's root, a selected chip.</summary>
    private protected virtual bool IsInSelectedVisualState => _isSelectedItem;

    /// <summary>
    /// This view is the root of a selected collection item (<see cref="SkUiCollectionView"/>): <c>CommonStates</c> is
    /// <c>Selected</c> while enabled (before <c>PointerOver</c>), as MAUI's CollectionView items.
    /// </summary>
    internal bool IsSelectedItem
    {
        get => _isSelectedItem;
        set
        {
            if (_isSelectedItem == value) return;
            _isSelectedItem = value;
            ChangeVisualState();
        }
    }

    /// <summary>MAUI's (internal) name of the focus group's unfocused state.</summary>
    private const string UnfocusedState = "Unfocused";

    /// <summary>Enabled for visual states, input and the enabled look: <see cref="VisualElement.IsEnabled"/> and <see cref="CanReceiveTap"/>.</summary>
    private protected bool IsVisualStateEnabled => IsEnabled && CanReceiveTap;

    /// <summary>Reports <see cref="IsPressed"/>; buttons set their read-only bindable property instead, which reports it.</summary>
    private protected virtual void RaiseIsPressedChanged() => OnPropertyChanged(nameof(IsPressed));

    /// <summary>Updates intrinsic control feedback when the shared pointer state changes.</summary>
    protected virtual void OnPressedChanged() { }

    /// <summary>Whether an intrinsic tap action is currently enabled.</summary>
    protected virtual bool CanReceiveTap => true;

    /// <summary>
    /// Raised when this node's own content must be re-recorded (<see cref="InvalidatePaint"/>), and on the
    /// surface root once per frame when anything below it changed.
    /// </summary>
    public event EventHandler? PaintInvalidated;

    /// <summary>
    /// Raised when this node's measure is invalidated, by its own change or a descendant's, once per update batch
    /// (tests, diagnostics). Ancestors are not re-recorded for it (<see cref="PaintInvalidated"/> may not follow).
    /// </summary>
    internal event EventHandler? LayoutInvalidated;

    /// <summary>Raised on a render root when its subtree needs a new frame (first change per frame only).</summary>
    internal event EventHandler? RenderRootDirty;

    /// <summary>
    /// Clips this node's content, children and overlay to its arranged rectangle. Defaults to <c>true</c> for
    /// leaf controls and <c>false</c> for layouts / content hosts (MAUI <c>Layout.IsClippedToBounds</c> parity),
    /// so children can overflow (e.g. shadows, press scale). Scroll viewports always clip their children.
    /// </summary>
    public static readonly BindableProperty ClipToBoundsProperty = BindableProperty.Create(
        nameof(ClipToBounds), typeof(bool), BindableDeclaringType, true,
        defaultValueCreator: view => ((SkUiView)view).DefaultClipToBounds);

    /// <inheritdoc cref="ClipToBoundsProperty" />
    public bool ClipToBounds { get => StyledOr(ClipToBoundsProperty, DefaultClipToBounds); set => SetValue(ClipToBoundsProperty, value); }

    /// <summary>Sets <see cref="ClipToBounds"/> (same as the property setter).</summary>
    public SkUiView SetClipToBounds(bool value) { ClipToBounds = value; return this; }

    private const string IsClippedToBoundsName = "IsClippedToBounds";

    /// <summary>
    /// The control's <see cref="ClipToBounds"/> default. Controls that clip unlike their kind override it instead of
    /// setting the property in their constructor, which would hide a style's value.
    /// </summary>
    private protected virtual bool DefaultClipToBounds =>
        this is not (SkUiLayout or SkUiContentView or SkUiExpander or SkUiVirtualVerticalStackLayoutBase or Core.SkUiCoreHost);

    /// <summary>
    /// Whether hosted native views below are clipped to this node's arranged rectangle: <see cref="ClipToBounds"/>, or
    /// while drawn content is revealed in a band native views cannot be scaled into (an animating expander).
    /// </summary>
    internal virtual bool ClipsHostedViews => ClipToBounds;

    /// <summary>
    /// The bindable property behind <c>CascadeInputTransparent</c> on the drawn containers that have it in MAUI (layouts,
    /// content views, the scroll, swipe, refresh and indicator views, the radio button): whether <see cref="VisualElement.InputTransparent"/>
    /// covers the container's subtree (<c>true</c>, the default) or the container only, whose children then still take
    /// pointers. Other views read the default. Unlike MAUI, the children's own <c>InputTransparent</c> is not changed.
    /// </summary>
    internal static readonly BindableProperty CascadeInputTransparentShared = BindableProperty.Create(
        "CascadeInputTransparent", typeof(bool), BindableDeclaringType, true, propertyChanged: OnCascadeInputTransparentChanged);

    private static void OnCascadeInputTransparentChanged(BindableObject bindable, object oldValue, object newValue)
    {
        // Pointers on the subtree are checked at the next event; keyboard focus moves off it now.
        if (((SkUiView)bindable).InputTransparent)
            SkUiFocusManager.ValidateAll();
    }

    private bool CascadesInputTransparent => (bool)GetValue(CascadeInputTransparentShared);

    /// <summary>
    /// Opts this node into single taps. MAUI <c>GestureRecognizers</c> also work for taps: a <see cref="TapGestureRecognizer"/>
    /// (1 or 2 taps, primary button) runs on drawn taps, after this event.
    /// </summary>
    public event EventHandler<SkUiTappedEventArgs>? Tapped;

    /// <summary>The clock shared by this node and its surface-owning ancestor.</summary>
    /// <remarks>
    /// Resolves to the topmost SkiaUi ancestor's clock. Starting animations while this node is
    /// disconnected (or only mid-tree) creates a local clock; when the subtree is later parented
    /// under another SkiaUi host, <see cref="OnAnimationRootChanged"/> runs so clients can rebind.
    /// </remarks>
    public SkUiAnimationClock AnimationClock => SkiaParent?.AnimationClock ?? (_animationClock ??= new());

    internal SkUiView? SkiaParent => Parent as SkUiView;

    /// <summary>Whether the view is laid out right to left (its own <c>FlowDirection</c>, or the one it inherits): Left is forward then.</summary>
    protected internal bool IsRightToLeft =>
        // A mask test, not HasFlag: HasFlag boxes the enum where the JIT does not optimize it (Debug), on a per-frame path.
        (((IVisualElementController)this).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0;

    /// <summary>Width of the coordinate space children are arranged in (mirroring axis for RTL).</summary>
    internal virtual double ChildrenSpaceWidth => Frame.Width;

    /// <summary>Called when the effective flow direction changes (own or inherited); layout is already invalidated.</summary>
    internal virtual void OnEffectiveFlowDirectionChanged() { }

    /// <inheritdoc />
    protected override void OnParentSet()
    {
        base.OnParentSet();
        _treeLook.ParentChanged(this); // its subtree may draw with another look now
        // A local clock is only valid while this node is the top of its SkiaUi subtree. Once a
        // Skia parent appears, abandon it so descendants re-register on the shared ancestor clock:
        // clients rebind first (OnAnimationRootChanged), then whatever is left on the local clock stops.
        var abandoned = SkiaParent is not null ? _animationClock : null;
        if (abandoned is not null)
            _animationClock = null;
        // When this node is detached, descendants still have it as Parent — pass subtreeDetached so
        // they stop clocks instead of rebinding onto an orphan mid-tree clock.
        NotifyAnimationRootChanged(subtreeDetached: Parent is null);
        abandoned?.StopAll();
        // Detached from a drawn parent: its retained pictures are released by the compositor, so a later
        // attach must record this subtree from scratch.
        if (SkiaParent is null && _renderState is not null)
            SkUiRenderInvalidation.ResetSubtree(this);
        // Pointers captured by a detached subtree must not complete (taps, presses) later, and it is no longer under
        // the pointer: no PointerOver state sticks to it until the next hover move.
        SkUiGestureSet.CancelSubtree(this);
        SkUiHover.ClearSubtree(this);
        // A focused node that left its surface is no longer focused.
        SkUiFocusManager.ValidateAll();
        SkUiShownTracker.OnParentSet(this);
        // In a skeleton made from content, or out of one: before it measures (empty labels measure placeholder lines).
        if (_skeletonState is not null || SkiaParent is { MayPassSkeleton: true })
            SkUiSkeletonScope.OnParentChanged(this);
    }

    /// <summary>
    /// Called when this node or an ancestor changes parenting such that <see cref="AnimationClock"/>
    /// may resolve to a different instance. Override to rebind repeating animations.
    /// </summary>
    /// <param name="subtreeDetached">
    /// True when an ancestor (or this node) was removed from its parent; descendants should stop
    /// rather than rebind, even though their own <see cref="Element.Parent"/> may still be set.
    /// </param>
    protected virtual void OnAnimationRootChanged(bool subtreeDetached = false) { }

    /// <summary>Notifies this node and every SkiaUi descendant that the shared clock may have moved.</summary>
    private void NotifyAnimationRootChanged(bool subtreeDetached)
    {
        OnAnimationRootChanged(subtreeDetached);
        foreach (var child in SkiaChildrenWithOverlay)
        {
            if (child is SkUiView view)
                view.NotifyAnimationRootChanged(subtreeDetached);
        }
    }

    /// <summary>
    /// Whether this node's surface shows native views (<see cref="SkUiMauiContentView"/> overlays): only then must views
    /// that move walk their subtree to reposition them (<see cref="NotifyMoved"/>). Per surface, so native views on one
    /// page cost nothing to a surface on another.
    /// </summary>
    internal bool SurfaceHostsNativeViews
    {
        get
        {
            var root = this;
            while (root.SkiaParent is { } parent)
                root = parent;
#if ANDROID || IOS || MACCATALYST || WINDOWS
            return root.Handler is SkUiViewHandler { HasOverlays: true };
#else
            return root.HostsNativeViewsForTests;
#endif
        }
    }

#if !(ANDROID || IOS || MACCATALYST || WINDOWS)
    /// <summary>Test hook (headless target, no handler): set on a root to run the paths of a surface that shows native views.</summary>
    internal bool HostsNativeViewsForTests { get; set; }
#endif

    /// <summary>Called on this node and every SkiaUi descendant when this node moved within the drawn tree.</summary>
    internal virtual void NotifyMoved()
    {
        foreach (var child in SkiaChildren)
        {
            if (child is SkUiView view)
                view.NotifyMoved();
        }
    }

    /// <summary>
    /// Tells the native views in this subtree that a render-thread animation of this node starts: they cannot follow it
    /// frame by frame, so they show a snapshot until <see cref="EndAnimationOverNativeViews"/>. Returns the views told
    /// (null when none, or this surface shows no native views), which also stand for the animation: its end releases
    /// exactly those, also after the subtree changed meanwhile. The root is left out: native views are placed relative to it.
    /// </summary>
    private List<SkUiMauiContentView>? BeginAnimationOverNativeViews()
    {
        if (Handler is not null || !SurfaceHostsNativeViews)
            return null;
        List<SkUiMauiContentView>? hosts = null; // allocated on the first host: most animated subtrees have none
        CollectNativeHosts(this, ref hosts);
        if (hosts is null)
            return null;
        foreach (var host in hosts)
            host.BeginAncestorAnimation(hosts);
        return hosts;

        static void CollectNativeHosts(SkUiView node, ref List<SkUiMauiContentView>? hosts)
        {
            if (node is SkUiMauiContentView host)
                (hosts ??= []).Add(host);
            foreach (var child in node.SkiaChildren)
            {
                if (child is SkUiView view)
                    CollectNativeHosts(view, ref hosts);
            }
        }
    }

    /// <summary>Ends what <see cref="BeginAnimationOverNativeViews"/> started: the native views told show live again.</summary>
    private static void EndAnimationOverNativeViews(List<SkUiMauiContentView>? hosts)
    {
        if (hosts is null)
            return;
        foreach (var host in hosts)
            host.EndAncestorAnimation(hosts);
    }

    /// <summary>
    /// Hosted <see cref="ISkUiView"/> children, if any. Used to walk the tree when the standalone root's
    /// handler (dis)connects, e.g. to attach/detach <see cref="SkUiMauiContentView"/> native overlays.
    /// </summary>
    internal virtual IEnumerable<ISkUiView> SkiaChildren => [];

    /// <summary>
    /// Render-thread compositing statistics of this view's surface (standalone roots with a handler; default otherwise).
    /// Intended for diagnostics and benchmarks.
    /// </summary>
    public SkUiRenderStatistics GetRenderStatistics()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        return Handler is SkUiViewHandler handler ? handler.RenderStatistics : default;
#else
        return default;
#endif
    }

    /// <summary>Recording and shadow counters of this view's surface since it was created (diagnostics, stress pages).</summary>
    internal SkUiRenderCounters GetRenderCounters()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        return Handler is SkUiViewHandler handler ? handler.RenderCounters : default;
#else
        return default;
#endif
    }

#if SKUI_DIAGNOSTICS
    /// <summary>
    /// Starts recording per-frame timings of this view's surface (diagnostics, stress pages); returns the trace, or
    /// <c>null</c> without a surface. Replaces a running trace. Stop with <see cref="StopFrameTrace"/>.
    /// </summary>
    internal SkUiFrameTrace? StartFrameTrace()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        if (Handler is not SkUiViewHandler { Compositor: { } compositor })
            return null;
        var trace = new SkUiFrameTrace();
        compositor.FrameTrace = trace;
        return trace;
#else
        return null;
#endif
    }

    /// <summary>Stops recording frame timings (see <see cref="StartFrameTrace"/>).</summary>
    internal void StopFrameTrace()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        if (Handler is SkUiViewHandler { Compositor: { } compositor })
            compositor.FrameTrace = null;
#endif
    }
#endif

    /// <summary>Resets <see cref="GetRenderStatistics"/> for this view's surface.</summary>
    public void ResetRenderStatistics()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        (Handler as SkUiViewHandler)?.ResetRenderStatistics();
#endif
    }

    /// <summary>Selects GPU rendering for a standalone node. Set before attaching a handler.</summary>
    public bool HwAccelerated
    {
        get => _hwAccelerated;
        set
        {
            if (Handler is not null && value != _hwAccelerated)
                throw new InvalidOperationException("HwAccelerated must be set before handler creation.");
            _hwAccelerated = value;
        }
    }

#if SKUI_DIAGNOSTICS
    /// <summary>
    /// Number of UI-thread <c>SKPicture</c> recordings since the last
    /// <see cref="ResetDiagnosticRecordStats"/> call. Used by the stress harness.
    /// </summary>
    internal int DiagnosticRecordFrameCount => _diagnosticRecordFrameCount;

    /// <summary>
    /// Cumulative milliseconds spent in UI-thread picture recording since the last
    /// <see cref="ResetDiagnosticRecordStats"/> call.
    /// </summary>
    internal double DiagnosticRecordFrameTotalMs => _diagnosticRecordFrameTotalMs;

    /// <summary>Clears cumulative UI-thread record-frame diagnostics.</summary>
    internal void ResetDiagnosticRecordStats()
    {
        _diagnosticRecordFrameCount = 0;
        _diagnosticRecordFrameTotalMs = 0;
    }

    /// <summary>Records one UI-thread picture-recording sample for diagnostics.</summary>
    internal void NoteDiagnosticRecordFrame(double milliseconds)
    {
        if (milliseconds < 0 || double.IsNaN(milliseconds) || double.IsInfinity(milliseconds))
            return;
        _diagnosticRecordFrameCount++;
        _diagnosticRecordFrameTotalMs += milliseconds;
    }
#endif

    /// <inheritdoc />
    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        var constraint = new Size(widthConstraint, heightConstraint);
        // Measured with another constraint since the native layout was asked (MayBeCappedAtOwnSize): it may be asked again,
        // also when a later measure comes back to that constraint (an expander opened, closed and opened again).
        if (constraint != _askedAtOwnSize)
            _askedAtOwnSize = NotAskedAtOwnSize;
        if (!_measureDirty && constraint == _lastConstraint)
            return _measuredSize;

        IView view = this;
        var width = Math.Max(0, widthConstraint - Margin.HorizontalThickness);
        var height = Math.Max(0, heightConstraint - Margin.VerticalThickness);
        var maximumWidth = double.IsNaN(view.MaximumWidth) ? double.PositiveInfinity : view.MaximumWidth;
        var maximumHeight = double.IsNaN(view.MaximumHeight) ? double.PositiveInfinity : view.MaximumHeight;
        using var lookScope = SkUiLookScope.Enter(this);
        ApplyLookDefaults();
        var content = MeasureContent(
            Math.Min(width, double.IsNaN(view.Width) ? maximumWidth : view.Width),
            Math.Min(height, double.IsNaN(view.Height) ? maximumHeight : view.Height));
        _measuredSize = IsVisible
            ? new Size(
                LayoutManager.ResolveConstraints(width, view.Width, content.Width, view.MinimumWidth, maximumWidth) + Margin.HorizontalThickness,
                LayoutManager.ResolveConstraints(height, view.Height, content.Height, view.MinimumHeight, maximumHeight) + Margin.VerticalThickness)
            : Size.Zero;
        _lastConstraint = constraint;
        _measureDirty = false;
        _arrangeDirty = true;
        return _measuredSize;
    }

    /// <summary>
    /// Re-applies the defaults this view takes from the look (buttons: padding, corners, border width) to the properties
    /// nothing set, under the look it measures with (its subtree's or the app's). Runs before each measure that is not cached.
    /// </summary>
    private protected virtual void ApplyLookDefaults() { }

    /// <summary>The look changed (also in place): the next <see cref="ApplyLookDefaults"/> re-applies them.</summary>
    private protected virtual void ForgetLookDefaults() { }

    /// <summary>Measures intrinsic content without margins, in DIPs.</summary>
    protected virtual Size MeasureContent(double widthConstraint, double heightConstraint) => Size.Zero;

    /// <inheritdoc />
    protected override Size ArrangeOverride(Rect bounds)
    {
        // A native parent can arrange a surface root it did not measure for these bounds (Shell's flyout content on iOS
        // and Mac Catalyst is only arranged): measure it at the arranged size first, as MAUI's own layout views do in
        // LayoutSubviews. Otherwise the tree keeps a measure made for another width (or none: labels wrapped at width 0,
        // one character per line), and RelayoutIfNeeded reuses that constraint. A constraint that still holds is kept
        // (MeasureRootForArrange).
        // A surface root keeps the window's insets clear per SafeAreaEdges: padding that changed measures it again, and
        // tells its native parent, which may size it by its content.
        if (SkiaParent is null)
        {
            var rootFrame = this.ComputeFrame(bounds);
            UpdateSafeAreaInsets(rootFrame);
            if (UpdateSafeAreaInset(rootFrame))
            {
                _measureDirty = true;
                _arrangeDirty = true;
                InvalidateMeasure();
            }
        }
        if (SkiaParent is null && !IsMeasureValidFor(bounds.Size))
            MeasureRootForArrange(bounds.Size);
        var mirrorSpace = SkiaParent is { IsRightToLeft: true } mirroring ? mirroring.ChildrenSpaceWidth : -1;
        // Exact: cache keys.
        if (!_arrangeDirty && bounds == _lastArrangeBounds && mirrorSpace == _lastMirrorSpace)
        {
#if WINDOWS
            // WinUI arranges per layout pass: an Arrange made before the native view was in the tree is lost, so
            // re-apply the cached frame (Android / iOS keep the frame they were given).
            Handler?.PlatformArrange(Frame);
#endif
            return Frame.Size;
        }
        var previousFrame = Frame;
        var previousSize = Frame.Size;
        var frame = this.ComputeFrame(bounds);
        // RTL: MAUI mirrors native views; drawn children have none, so mirror the final frame (after margins and
        // alignment, like a native mirrored layout) inside the parent's children space. Hit-testing, overlays and
        // rendering all use Frame, so they follow automatically.
        if (mirrorSpace >= 0)
            frame = new Rect(mirrorSpace - frame.Right, frame.Y, frame.Width, frame.Height);
        _lastMirrorSpace = mirrorSpace;
        Frame = frame;
        if (_arrangeDirty || previousSize != Frame.Size)
        {
            ArrangeContent(Frame.Size);
            ArrangeSurfaceOverlay(Frame.Size);
        }
        // Descendants keep their cached frames, but their root-relative position changed (native overlays follow), or the
        // clip of native views below this view did (a scroller passes on its own: its clip also changes with its gutter).
        var clipResized = previousSize != Frame.Size && ClipToBounds && this is not SkUiScrollView;
        if ((clipResized || previousFrame.Location != Frame.Location) && Handler is null && SurfaceHostsNativeViews)
            NotifyMoved();
        var frameChanged = _lastArrangeBounds != bounds || previousFrame != Frame;
        _lastArrangeBounds = bounds;
        _arrangeDirty = false;
        _laidOut = true;
        // Something changed the layout while the tree was arranged (a bar's SizeChanged setting a list's insets): the native
        // layout is in its own pass and may not come back, so the root lays out again before its next frame. Also on the first
        // layout, when the invalidation above could only ask the native layout.
        if (SkiaParent is null && _measureDirty)
            _relayoutPending = true;
        // The platform's text input can place the keyboard again for the new frame, revealing the focused field itself.
        var revealsBefore = _safeArea?.KeyboardFocus?.RevealCount ?? 0;
        Handler?.PlatformArrange(Frame);
        if (SkiaParent is null)
            PlatformArrangedOverride?.Invoke(this);
        // Offset-only changes are composite-time; the recorder re-records content only when the size changed.
        if (frameChanged)
            InvalidateRender(SkUiRenderDirty.Props);
        RevealFocusedFieldAfterArrange(SkiaParent is null && previousSize != Frame.Size, revealsBefore);
        return Frame.Size;
    }

    /// <summary>
    /// Whether the last measure holds for arranging in <paramref name="size"/>: it is current and its constraint was at
    /// least that size (a parent that measured with an unbounded height and arranges in a finite one is the usual case).
    /// </summary>
    private bool IsMeasureValidFor(Size size) => !_measureDirty && LastConstraintHolds(size);

    /// <summary>Whether the last measure constraint was at least <paramref name="size"/>.</summary>
    private bool LastConstraintHolds(Size size) =>
        _lastConstraint.Width >= size.Width - MeasureConstraintTolerance
        && _lastConstraint.Height >= size.Height - MeasureConstraintTolerance;

    /// <summary>
    /// A surface root arranged without a current measure for <paramref name="size"/>. When the tree changed since the native
    /// layout measured it, and that constraint still holds (a native stack's unbounded height), it is measured with that
    /// constraint on each axis where it was unbounded or the arranged size still holds what the root last asked for, as
    /// <see cref="RelayoutIfNeeded"/> does, and the native layout is asked when its size changed. Measured at the arranged size
    /// instead, a root sized by its content could never grow: its height would be capped at the old one (or its width, in a
    /// parent that measures wider than it arranges, as MAUI's FlexLayout), and no later relayout would see a change to report (a
    /// native layout pass for something else between a nested list gaining items and the next frame). An axis arranged smaller
    /// than the root last asked for (a window resized narrower) is measured at the arranged size, so text wraps for the width
    /// the root has; so is everything when the old constraint does not hold.
    /// </summary>
    private void MeasureRootForArrange(Size size)
    {
        IView view = this;
        if (!LastConstraintHolds(size))
        {
            view.Measure(size.Width, size.Height);
            return;
        }
        var previous = view.DesiredSize;
        var width = KeepsConstraint(_lastConstraint.Width, size.Width, previous.Width) ? _lastConstraint.Width : size.Width;
        var height = KeepsConstraint(_lastConstraint.Height, size.Height, previous.Height) ? _lastConstraint.Height : size.Height;
        if (view.Measure(width, height) != previous)
            RequestNativeMeasure(); // the native layout sizes the root again

        static bool KeepsConstraint(double constraint, double arranged, double desired) =>
            double.IsPositiveInfinity(constraint) || arranged >= desired - MeasureConstraintTolerance;
    }

    /// <summary>DIPs by which an arranged size may exceed the measure constraint before the root is measured again.</summary>
    private const double MeasureConstraintTolerance = 0.01;

    /// <summary>Arranges hosted content in this node's local coordinate system.</summary>
    protected virtual void ArrangeContent(Size size) { }

    /// <inheritdoc />
    protected override void InvalidateMeasureOverride()
    {
        // MAUI invalidates every descendant whose effective visibility changes when an ancestor is shown or hidden. Its
        // drawing stays valid (the ancestor lays itself out again); its own IsVisible change was handled before. Its
        // measure does not: one taken while it was hidden left out its collapsed children (layout managers skip them), so
        // it is measured again, without re-recording unless its size changed.
        var visibility = ((IView)this).Visibility;
        if (visibility != _effectiveVisibility)
        {
            _effectiveVisibility = visibility;
            _measureDirty = true;
            _arrangeDirty = true;
            return;
        }
        _measureDirty = true;
        _arrangeDirty = true;
        _layoutPending = true;
        _ownLayoutPending = true;
        InvalidatePaint();
    }

    /// <summary>
    /// Forgets the cached measure without asking any layout: for a parent that measures and arranges this node right after, in
    /// its own measure or arrange, because something the constraint does not show changed.
    /// </summary>
    internal void ForgetMeasure()
    {
        _measureDirty = true;
        _arrangeDirty = true;
    }

    /// <summary>
    /// Measures and arranges this node again without re-recording its own content (a size change re-records it when
    /// arranged; moved children are composite-time): a child's measure changed, or the node's size follows state it does
    /// not draw itself (an expander's reveal). A relayout every frame then records only views whose size changed and
    /// leaves ancestor shadows alone; on a surface root it is laid out in place before the next frame
    /// (<see cref="RelayoutIfNeeded"/>), asking the native layout only when the root's size changes or its measure may be
    /// capped at its own size (<see cref="MayBeCappedAtOwnSize"/>). The caller requests the frame (a child re-records
    /// itself; an expander changes its content's scale).
    /// </summary>
    internal void InvalidateMeasureFromChild()
    {
        _measureDirty = true;
        _arrangeDirty = true;
        _layoutPending = true;
        if (_updateDepth == 0)
            FlushInvalidation();
    }

    /// <summary>
    /// Surface roots, before recording a frame: lays the tree out again after a descendant's measure changed, with the
    /// constraint and bounds the native layout last gave the root (they have not changed, or the native layout would
    /// have measured the root itself). When the root's own size changes, the native layout is asked as well, and the
    /// tree is arranged in the old bounds until it runs; so it is when the size did not change but the constraint is the
    /// root's own size on an axis, once per constraint (<see cref="MayBeCappedAtOwnSize"/>).
    /// </summary>
    internal void RelayoutIfNeeded()
    {
        // A layout can change measure again (a virtual list realizing the items its new viewport shows): laid out until
        // stable, within a few passes. Deliberately capped, so a layout that keeps changing cannot stall a frame: what is
        // still pending then (RelayoutPending) is laid out before the next frame, which the frame renderer requests.
        // Laid out in place, as last arranged: the window and the safe area are the native layout's (UpdateSafeAreaInset).
        _relayingOut = true;
        try
        {
            for (var pass = 0; _relayoutPending && pass < MaxRelayoutPasses; pass++)
            {
                _relayoutPending = false;
                IView view = this;
                var previous = view.DesiredSize;
                var size = view.Measure(_lastConstraint.Width, _lastConstraint.Height);
                if (size != previous || MayBeCappedAtOwnSize(size))
                    RequestNativeMeasure();
                view.Arrange(_lastArrangeBounds);
            }
        }
        finally
        {
            _relayingOut = false;
        }
        if (_relayoutPending && SkUiDiagnostics.TraceOn)
            SkUiDiagnostics.Write($"relayout of {GetType().Name} {AutomationId} still changing after {MaxRelayoutPasses} passes: continued next frame");
    }

    private const int MaxRelayoutPasses = 3;

    /// <summary>Asks the native layout to measure this view again (MAUI's own invalidation: the handler and its native parents).</summary>
    private void RequestNativeMeasure()
    {
        NativeMeasureRequests++;
        base.InvalidateMeasureOverride();
    }

    /// <summary>How many times this view asked the native layout to measure it again (tests).</summary>
    internal int NativeMeasureRequests { get; private set; }

    /// <summary>No constraint at the root's own size was asked about since it was last measured with another one.</summary>
    private static readonly Size NotAskedAtOwnSize = new(-1, -1);

    /// <summary>
    /// Whether a relayout whose measure kept the root's <paramref name="size"/> should still ask the native layout, once per
    /// constraint: on an axis where the last constraint is the root's own size, the measure is capped there, and that
    /// constraint is either the parent's real limit (a root that fills a page) or the native layout measuring the root again
    /// at its current bounds (iOS's <c>LayoutSubviews</c> in a <c>Border</c> inside a <c>ScrollView</c>), which would keep a
    /// root sized by its content from ever growing (issue #122). Only the native layout knows which: asked, it measures with
    /// the real constraint (unbounded in a scroll view), so the root grows; one that fills its parent comes back with the same
    /// constraint and is not asked again until it is measured with another one. A constraint unbounded on an axis is the
    /// parent's own (bounds are finite on both axes), so it is not asked about: a root measured with an unbounded height
    /// commonly has its width equal to the constraint's. The tree is not measured unbounded here (a virtual list would realize
    /// every item).
    /// </summary>
    private bool MayBeCappedAtOwnSize(Size size)
    {
        // Exact: a cache key, the constraint the native layout gave and was already asked about.
        if (_lastConstraint == _askedAtOwnSize)
            return false;
        if (double.IsPositiveInfinity(_lastConstraint.Width) || double.IsPositiveInfinity(_lastConstraint.Height))
            return false;
        if (Math.Abs(_lastConstraint.Width - size.Width) >= MeasureConstraintTolerance
            && Math.Abs(_lastConstraint.Height - size.Height) >= MeasureConstraintTolerance)
            return false;
        _askedAtOwnSize = _lastConstraint;
        return true;
    }

    /// <summary>A descendant's measure changed and the tree still has to be laid out again (<see cref="RelayoutIfNeeded"/>).</summary>
    internal bool RelayoutPending => _relayoutPending;

    /// <summary>Coalesces layout and paint notifications until the matching EndUpdating call.</summary>
    public void StartUpdating() => _updateDepth++;

    /// <summary>Ends an update batch and propagates at most one invalidation.</summary>
    public void EndUpdating()
    {
        if (_updateDepth == 0)
            throw new InvalidOperationException("No update batch is active.");
        if (--_updateDepth == 0)
            FlushInvalidation();
    }

    /// <summary>Requests a re-record of this node's own content (not its children) without invalidating measure.</summary>
    public void InvalidatePaint()
    {
        _paintPending = true;
        if (_updateDepth == 0)
            FlushInvalidation();
    }

    /// <summary>Marks composite-time state (props / children) dirty, honoring update batches.</summary>
    internal void InvalidateRender(SkUiRenderDirty flags)
    {
        _renderPending |= flags;
        if (_updateDepth == 0)
            FlushInvalidation();
    }

    private void FlushInvalidation()
    {
        var invalidateLayout = _layoutPending;
        var ownLayout = _ownLayoutPending;
        var invalidatePaint = _paintPending;
        var render = _renderPending;
        _layoutPending = _ownLayoutPending = _paintPending = false;
        _renderPending = SkUiRenderDirty.None;
        if (invalidateLayout)
        {
            if (SkiaParent is { } parent)
                parent.InvalidateMeasureFromChild();
            else if (!ownLayout && _laidOut && HasLiveSurface)
            {
                // Relayout boundary: a descendant changed, so this surface root is laid out again in place right
                // before its next frame (RelayoutIfNeeded), as one frame with the change. The native layout is
                // only asked when the root's own size changes or its measure may be capped at its own size
                // (MayBeCappedAtOwnSize). The frame is requested by the change's origin, which
                // always re-records itself (its mark reaches this root after this layout walk).
                _relayoutPending = true;
            }
            else
                RequestNativeMeasure();
            LayoutInvalidated?.Invoke(this, EventArgs.Empty);
        }
        if (invalidatePaint)
        {
            render |= SkUiRenderDirty.Content;
            if (_effects is { } effects)
                effects.PaintVersion++; // the fill, and so the shadow's silhouette, may have changed
        }
        if (render != SkUiRenderDirty.None)
            SkUiRenderInvalidation.Mark(this, render);
        if (invalidatePaint)
            PaintInvalidated?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        // A label of a fit group below may be shown or hidden now.
        if (propertyName == nameof(IsVisible))
            SkUiTextFitGroup.VisibilityChanged();
        if ((propertyName == nameof(IsEnabled) && !IsEnabled)
            || (propertyName == nameof(IsVisible) && !IsVisible)
            || (propertyName == nameof(InputTransparent) && InputTransparent))
        {
            CancelGestures();
            SkUiFocusManager.ValidateAll();
        }
        if (IsSemanticProperty(propertyName))
            SkUiSemantics.Invalidate(this);
        // MAUI's name for it on containers (IsClippedToBoundsProperty is ClipToBoundsProperty): bindings to it follow.
        if (propertyName == nameof(ClipToBounds))
            OnPropertyChanged(IsClippedToBoundsName);
        // The attached tooltip shares its name with labels' Text: the check behind it is one per-thread read while nothing hovers.
        if (propertyName == ToolTipProperties.TextProperty.PropertyName)
            SkUiPointerRouter.OnToolTipChanged();
        // MAUI raises IsEnabled on every descendant whose effective value changes: controls draw their disabled look.
        // Hosted Core trees are no MAUI elements; they follow here.
        if (propertyName == nameof(IsEnabled))
        {
            InvalidatePaint();
            if (_badge is not null)
                InvalidateRender(SkUiRenderDirty.Adornment); // a look may draw a disabled view's badge dimmed
            if (_coreRoots is { } coreRoots)
                for (var index = 0; index < coreRoots.Count; index++)
                    coreRoots[index].RefreshIsEnabled();
        }
        if (propertyName == nameof(IsVisible))
        {
            InvalidateMeasureOverride();
            SkUiShownTracker.OnVisibilityChanged(this);
        }
        // MAUI raises FlowDirection on every descendant whose effective direction changes.
        if (propertyName == nameof(FlowDirection))
        {
            InvalidateMeasureOverride();
            OnEffectiveFlowDirectionChanged();
        }
        switch (propertyName)
        {
            case nameof(WidthRequest):
            case nameof(HeightRequest):
            case nameof(MinimumWidthRequest):
            case nameof(MinimumHeightRequest):
            case nameof(MaximumWidthRequest):
            case nameof(MaximumHeightRequest):
            case nameof(Margin):
            case nameof(HorizontalOptions):
            case nameof(VerticalOptions):
                InvalidateMeasureOverride();
                break;
            case nameof(Background):
            case nameof(BackgroundColor):
                InvalidatePaint();
                break;
            case nameof(ZIndex):
                (SkiaParent)?.InvalidateRender(SkUiRenderDirty.Children);
                break;
            case nameof(Clip):
                // Also raised by MAUI when the geometry's properties change.
                OnClipChanged(Clip);
                break;
            case nameof(Shadow):
                // Also raised by MAUI when the shadow's properties change.
                OnShadowChanged(Shadow);
                break;
            case nameof(TranslationX):
            case nameof(TranslationY):
                InvalidateRender(SkUiRenderDirty.Props);
                // Native views below are placed with the translations of their drawn ancestors (issue #100): the end of
                // AnimateAsync, a pan that moves a sheet.
                if (Handler is null && SurfaceHostsNativeViews)
                    NotifyMoved();
                break;
            case nameof(IsVisible):
            case nameof(ClipToBounds):
            case nameof(Opacity):
            case nameof(Rotation):
            case nameof(RotationX):
            case nameof(RotationY):
            case nameof(Scale):
            case nameof(ScaleX):
            case nameof(ScaleY):
            case nameof(AnchorX):
            case nameof(AnchorY):
                InvalidateRender(SkUiRenderDirty.Props);
                break;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Immediate-mode paint of this subtree in local coordinates (offscreen snapshots, tests). Surfaces use the
    /// retained compositor instead, which composes the same phases from recorded pictures on the render thread.
    /// </remarks>
    public void Paint(SKCanvas canvas) => SkUiImmediatePainter.Paint(this, canvas, applyOffset: false);

    SkUiRenderState ISkUiRenderable.RenderState => RenderState;

    internal SkUiRenderState RenderState => _renderState ??= new SkUiRenderState();

    ISkUiRenderable? ISkUiRenderable.RenderParent => RenderHost ?? SkiaParent;

    /// <summary>
    /// Where the view is drawn when not in its logical parent: an open sheet placed in a layout is drawn, hit and read on its surface
    /// root's overlay layer (above every sheet opened before it); <c>null</c> for every other view.
    /// </summary>
    private protected virtual SkUiView? RenderHost => null;

    private SkUiTreeLookCache _treeLook;

    SkUiLook? ISkUiRenderable.TreeLook => _treeLook.Get(this);

    SkUiColorScheme? ISkUiRenderable.TreeScheme => _treeLook.GetScheme(this);

    private int _appLookVersion = SkUiLook.AppVersion; // surface roots: the app-wide look changes the tree was made with or told of

    /// <summary>The app's look, color scheme, text size or text options changed: this surface root's tree is measured and drawn again.</summary>
    internal void AppLookChanged()
    {
        _appLookVersion = SkUiLook.AppVersion;
        SkUiRenderInvalidation.MarkLookChanged(this);
        ((IView)this).InvalidateMeasure();
    }

    /// <summary>This surface root connects: it takes the app-wide changes made while no surface showed it (a page navigated away from).</summary>
    internal void CatchUpWithLook()
    {
        if (_appLookVersion != SkUiLook.AppVersion)
            AppLookChanged();
    }

    /// <summary>This surface root connects: trees in it that follow the theme take a change made while no surface showed them.</summary>
    internal void CatchUpWithTheme() => _treeLook.CatchUpWithTheme(this);

    /// <summary>
    /// The theme changed (<see cref="SkUiRenderInvalidation.MarkThemeChanged"/>). When this view <paramref name="follows"/> it, its
    /// size may change: the views above it are laid out again too, as when its <see cref="ColorScheme"/> is set.
    /// </summary>
    internal void ThemeChanged(bool follows)
    {
        _treeLook.ThemeTold();
        if (follows)
            ((IView)this).InvalidateMeasure();
    }

    /// <summary>Bindable <see cref="Look"/>.</summary>
    public static readonly BindableProperty LookProperty = BindableProperty.Create(nameof(Look), typeof(SkUiLook), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).OnLookChanged((SkUiLook?)value));

    /// <summary>
    /// A look for this view and its drawn descendants, instead of <see cref="SkUiLook.Current"/> (the nearest view that sets
    /// one wins). It shapes how the subtree measures, draws and animates its state changes (a transition already running
    /// when the look changes keeps its curve); the color scheme stays the app's (see <see cref="ColorScheme"/>). Input handling
    /// and the platform views of hosted native content use the app's look.
    /// </summary>
    public SkUiLook? Look { get => (SkUiLook?)GetValue(LookProperty); set => SetValue(LookProperty, value); }

    SkUiLook? ISkUiRenderable.LookOverride => Look;

    /// <summary>Sets <see cref="Look"/> (same as the property setter).</summary>
    public SkUiView SetLook(SkUiLook? value)
    {
        Look = value;
        return this;
    }

    /// <summary>
    /// Whether MAUI's View constructor has run: app styles apply inside it, before this view's (and a subclass's) fields and
    /// children are made, when there is nothing measured, recorded or built from the look to redo.
    /// </summary>
    private readonly bool _constructed;

    private void OnLookChanged(SkUiLook? value)
    {
        if (value is not null)
            SkUiLook.NoteTreeLook();
        else
            SkUiLook.TreeChanged();
        if (!_constructed)
            return;
        SkUiRenderInvalidation.MarkLookChanged(this);
        ((IView)this).InvalidateMeasure();
    }

    /// <summary>Bindable <see cref="ColorScheme"/>.</summary>
    public static readonly BindableProperty ColorSchemeProperty = BindableProperty.Create(nameof(ColorScheme), typeof(SkUiColorScheme),
        BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiView)view).OnColorSchemeChanged((SkUiColorScheme?)value));

    /// <summary>
    /// A color scheme for this view and its drawn descendants, instead of <see cref="SkUiColorScheme.Current"/> (the nearest
    /// view or Core node that sets one wins): a light card in a dark page. Colors the app set win over it, as over the app's
    /// scheme. Controls read it when they draw, so a token changed on it in place redraws; property getters and hosted native
    /// content use the app's scheme. A <see cref="SkUiThemeColorScheme"/> switches between a light and a dark scheme with the app
    /// theme.
    /// </summary>
    public SkUiColorScheme? ColorScheme { get => (SkUiColorScheme?)GetValue(ColorSchemeProperty); set => SetValue(ColorSchemeProperty, value); }

    SkUiColorScheme? ISkUiRenderable.SchemeOverride => ColorScheme;

    /// <summary>
    /// The look this view draws with: its own <see cref="Look"/>, else its nearest drawn ancestor's, else
    /// <see cref="SkUiLook.Current"/> (read on the UI thread). <see cref="OnEffectiveLookChanged"/> says when it may have changed.
    /// </summary>
    public SkUiLook EffectiveLook => SkUiLookScope.Resolve(this);

    /// <summary>
    /// The color scheme this view draws with: its own <see cref="ColorScheme"/>, else its nearest drawn ancestor's, else
    /// <see cref="SkUiColorScheme.Current"/> (read on the UI thread); the light or dark one of a <see cref="SkUiThemeColorScheme"/>.
    /// <see cref="OnEffectiveLookChanged"/> says when it may have changed.
    /// </summary>
    public SkUiColorScheme EffectiveColorScheme => SkUiLookScope.ResolveScheme(this);

    /// <summary>
    /// Called when the look or color scheme this view draws with may have changed: the app's was replaced or changed in place,
    /// the view's or an ancestor's <see cref="Look"/> or <see cref="ColorScheme"/> was set or followed the theme, or the view moved
    /// under another parent. The view re-measures and redraws by itself; override it to rebuild what was made from the look's or the scheme's
    /// values outside drawing (child views colored from <see cref="EffectiveColorScheme"/>). Runs on the UI thread; not for an
    /// app style that sets <see cref="Look"/> or <see cref="ColorScheme"/> while the view is constructed: a constructor that
    /// builds from them reads <see cref="EffectiveLook"/> and <see cref="EffectiveColorScheme"/>, which already return them.
    /// It also runs when nothing it would read changed (a system text size change, a token change on another scheme): compare
    /// <see cref="EffectiveLook"/> and <see cref="EffectiveColorScheme"/> with the ones the work was done with before redoing it.
    /// </summary>
    protected virtual void OnEffectiveLookChanged() { }

    /// <summary>Sets <see cref="ColorScheme"/> (same as the property setter).</summary>
    public SkUiView SetColorScheme(SkUiColorScheme? value)
    {
        ColorScheme = value;
        return this;
    }

    private void OnColorSchemeChanged(SkUiColorScheme? value)
    {
        if (value is not null)
            SkUiColorScheme.NoteTreeScheme(value);
        else
            SkUiLook.TreeChanged();
        if (!_constructed)
            return;
        SkUiRenderInvalidation.MarkLookChanged(this);
        ((IView)this).InvalidateMeasure();
    }

    void ISkUiRenderable.GetRenderProps(ref SkUiRenderProps props)
    {
        // Drawables, shadow outlines and clips made here take the subtree's look and scheme, as recording does.
        using var lookScope = SkUiLookScope.Enter(this);
        var frame = Frame;
        props.X = (float)frame.X;
        props.Y = (float)frame.Y;
        props.Width = (float)frame.Width;
        props.Height = (float)frame.Height;
        props.TranslationX = (float)TranslationX;
        props.TranslationY = (float)TranslationY;
        props.Rotation = (float)Rotation;
        if (RotationX != 0 || RotationY != 0)
            SkUiViewTransform.SetTilt(ref props, RotationX, RotationY);
        var scale = Scale;
        props.ScaleX = (float)(scale * ScaleX);
        props.ScaleY = (float)(scale * ScaleY);
        props.AnchorX = (float)AnchorX;
        props.AnchorY = (float)AnchorY;
        props.Opacity = (float)Opacity;
        props.PressOpacity = PressOpacity;
        props.PressScale = PressScale;
        props.IsVisible = IsVisible;
        props.ClipToBounds = ClipToBounds;
        OnGetRenderProps(ref props);
        _scrollEffects?.Apply(ref props);
        if (_backdropBlurRadius > 0)
            SkUiBackdrop.Apply(ref props, ref _backdropStyle, _backdropBlurRadius, _backdropTint, PressEffectCornerRadii, SkUiLookScope.ResolveScheme(this));
        if (_effects is { } effects)
        {
            props.ClipPath = effects.GetClipPath(_clip, props.Width, props.Height);
            props.Shadow = effects.GetShadow(_shadow, this, props);
        }
        if (_skeletonState is { } skeleton)
        {
            var own = props.Drawable;
            SkUiSkeletonScope.ApplyProps(this, ref props, skeleton);
            if (own is not null && !ReferenceEquals(own, props.Drawable))
                ReleaseReplacedDrawable(own);
        }
        if (_badge is not null)
        {
            props.AdornmentBounds = GetBadgeBounds(); // after the shadow, which leaves the badge out
            props.AdornmentMotion = _badge.Motion;
        }
    }

    /// <summary>
    /// The skeleton's bones took the place of the view's own drawable (a shimmer bone or a shimmer as one bone): the view
    /// forgets it, since the compositor disposes a committed drawable once a commit replaces it; one never committed is
    /// disposed here, as no one else knows of it.
    /// </summary>
    private void ReleaseReplacedDrawable(SkUiRenderDrawable own)
    {
        ForgetOwnDrawable();
        if (!(_renderState is { HasCommitted: true } state && ReferenceEquals(state.Committed.Drawable, own)))
            own.Dispose();
    }

    /// <summary>Forgets the drawable the view commits from <see cref="OnGetRenderProps"/> (its slot), so a new one is made next time.</summary>
    private protected virtual void ForgetOwnDrawable() { }

    private SkUiSkeletonState? _skeletonState;

    /// <summary>The view's skeleton state (its <see cref="SkUiShimmer.SkeletonProperty"/> value, place and bones), once it mattered.</summary>
    internal SkUiSkeletonState? SkeletonState => _skeletonState;

    ref SkUiSkeletonState? ISkUiRenderable.SkeletonStateRef => ref _skeletonState;

    SkUiSkeleton ISkUiRenderable.DefaultSkeleton => DefaultSkeleton;

    bool ISkUiRenderable.IsSkeletonContainer => IsSkeletonContainer;

    void ISkUiRenderable.OnSkeletonChanged() => OnSkeletonChanged();

    void ISkUiRenderable.AddSkeletonBones(SkUiSkeletonBuilder bones, bool block)
    {
        if (block)
            bones.AddShape(bones.Bounds, PressEffectCornerRadii);
        else
            AddSkeletonBones(bones);
    }

    /// <summary>Whether the view is in a skeleton made from content and draws something else than itself (its bones, or nothing).</summary>
    private bool DrawsSkeletonInstead => _skeletonState is { InSkeleton: true } skeleton && !SkUiSkeletonScope.Resolve(this, skeleton).DrawsAsIs;

    /// <summary>Its <see cref="SkUiShimmer.SkeletonProperty"/> value changed: it and what is in it draw again.</summary>
    internal void SetSkeletonValue(SkUiSkeleton? value)
    {
        if (value is null && _skeletonState is null)
            return;
        (_skeletonState ??= new SkUiSkeletonState()).Value = value;
        if (!_skeletonState.InSkeleton)
            return;
        OnSkeletonChanged();
        SkUiSkeletonScope.InvalidateContent(this);
    }

    /// <summary>How the view draws in a skeleton made from content when nothing is set on it (scroll bars: hidden).</summary>
    internal virtual SkUiSkeleton DefaultSkeleton => SkUiSkeleton.Default;

    /// <summary>
    /// Whether the view is a container in a skeleton made from content: its own drawing is chrome (drawn as it is in
    /// <see cref="SkUiShimmerMode.Bones"/>), its children the bones. By default, while it has children.
    /// </summary>
    internal virtual bool IsSkeletonContainer => SkUiSkeletonScope.HasRenderChildren(this);

    /// <summary>
    /// Adds the bones the view stands for while it is in a skeleton made from a shimmer's content (a shimmer without
    /// <c>SkeletonContent</c>): by default its rectangle with its corner radii. Override it in a control that draws itself
    /// (a bar per text line, a track, a few shapes), in its own coordinates (<see cref="SkUiSkeletonBuilder.Bounds"/>). It is
    /// called on the UI thread when the view enters the skeleton or its size changes, not per frame; call
    /// <see cref="InvalidatePaint"/> when something else they depend on changes (its text). Views with children
    /// are containers and are not asked: their children draw their own bones (<see cref="SkUiShimmer.SkeletonProperty"/> changes that).
    /// </summary>
    protected internal virtual void AddSkeletonBones(SkUiSkeletonBuilder bones) => bones.AddShape(bones.Bounds, PressEffectCornerRadii);

    /// <summary>The view entered or left a skeleton made from content, or how it draws in it changed: it records again.</summary>
    internal virtual void OnSkeletonChanged()
    {
        _skeletonState?.Bones.Forget();
        if (_effects is { } effects)
            effects.PaintVersion++; // bones instead of glyphs: a text shadow is cast from what is drawn
        if (_renderState is { HasCommitted: true }) // else it records from scratch anyway (content built while detached)
            InvalidateRender(SkUiRenderDirty.Content | SkUiRenderDirty.Props);
    }

    /// <summary>
    /// Whether children added to the view may be in a skeleton made from content: it is in one, or it is a shimmer showing
    /// its content as one. Else a child without skeleton state skips <see cref="SkUiSkeletonScope.OnParentChanged"/> (two
    /// field reads per attach; a loaded shimmer around a recycling list adds nothing per row).
    /// </summary>
    internal bool MayPassSkeleton => _skeletonState is { InSkeleton: true } || StartsSkeleton;

    /// <summary>Whether the view is a shimmer showing its content as a skeleton.</summary>
    internal virtual bool StartsSkeleton => false;

    /// <summary>Whether the view has a measure cached (a change of what it measures must invalidate it).</summary>
    internal bool HasValidMeasure => !_measureDirty;

    private SkUiVisualEffects? _effects;
    private Microsoft.Maui.Controls.Shapes.Geometry? _clip;
    private Shadow? _shadow;
    private SkUiWeakListener<SkUiView>? _shadowBrushListener;

    private void OnClipChanged(Microsoft.Maui.Controls.Shapes.Geometry? value)
    {
        _clip = value;
        if (value is null && _effects is null) return;
        (_effects ??= new()).ClipVersion++;
        InvalidateRender(SkUiRenderDirty.Props);
    }

    private void OnShadowChanged(Shadow? value)
    {
        _shadow = value;
        if (value is null && _effects is null) return;
        (_effects ??= new()).ShadowVersion++;
        // MAUI forwards the shadow's own changes, not its gradient's stops.
        (_shadowBrushListener ??= new(this, static (view, _) =>
        {
            if (view._effects is { } effects) effects.ShadowVersion++;
            view.InvalidateRender(SkUiRenderDirty.Props);
        })).Listen(value?.Brush);
        InvalidateRender(SkUiRenderDirty.Props);
    }

    SKPath? ISkUiShadowCaster.CreateShadowOutline(float width, float height) => CreateShadowOutline(width, height);

    SKPicture? ISkUiShadowCaster.CreateTextShadow(SkUiShadowStyle style, float width, float height) =>
        DrawsSkeletonInstead ? null : CreateTextShadow(style, width, height);

    /// <summary>
    /// The view's glyphs as its shadow (<see cref="ISkUiShadowCaster.CreateTextShadow"/>) when it draws nothing but plain text, else
    /// <c>null</c> (the default: the shadow is cast from what it draws).
    /// </summary>
    internal virtual SKPicture? CreateTextShadow(SkUiShadowStyle style, float width, float height) => null;

    /// <summary>
    /// The silhouette of the view's own opaque fill, which its shadow is cast from (MAUI on Android draws the shadow of a view
    /// with an opaque background from the background's shape), or <c>null</c> to cast it from everything the view and its
    /// children draw. By default the rectangle of an opaque <see cref="VisualElement.Background"/> drawn by the default
    /// painter; controls with shaped fills return their shape.
    /// </summary>
    internal virtual SKPath? CreateShadowOutline(float width, float height) =>
        _paintBackground is null && ResolveBackgroundFill() is { IsOpaque: true } ? RectangleOutline(width, height) : null;

    /// <summary>A rectangle of the given size as a shadow outline.</summary>
    private protected static SKPath RectangleOutline(float width, float height)
    {
        using var builder = new SKPathBuilder();
        builder.AddRect(new SKRect(0, 0, width, height));
        return builder.Detach();
    }

    /// <summary>Lets containers add children offset / clip, spinning content, or ink overflow.</summary>
    internal virtual void OnGetRenderProps(ref SkUiRenderProps props) { }

    void ISkUiRenderable.RecordContent(SKCanvas canvas)
    {
        if (DrawsSkeletonInstead)
            return; // the bones are drawn instead
        if (_paintBackground is { } paintBackground)
            paintBackground(canvas);
        else
            OnPaintBackground(canvas);
        OnPaintContent(canvas);
    }

    bool ISkUiRenderable.HasOverlay => (_paintOverlay is not null || DrawsPressOverlay || _focusRingVisible || DrawsPartFocusRing)
        && !DrawsSkeletonInstead;

    void ISkUiRenderable.RecordOverlay(SKCanvas canvas)
    {
        if (DrawsSkeletonInstead)
            return;
        _paintOverlay?.Invoke(canvas);
        if (DrawsPressOverlay)
            SkUiLook.Current.DrawPressOverlay(canvas, new SkUiPressOverlayPaint(new SKRect(0, 0, (float)Width, (float)Height),
                PressEffectCornerRadii, _pressEffect?.Visual ?? SkUiPressVisual.None, IsEnabled: true) // a disabled view is not pressed; no veil
            {
                PressColor = PressColorOf(_pressEffect)
            });
        if (_focusRingVisible)
            DrawFocusRing(canvas);
        if (DrawsPartFocusRing)
            DrawPartFocusRing(canvas);
    }

    void ISkUiRenderable.GetRenderChildren(List<ISkUiRenderable> children)
    {
        var start = children.Count;
        AddRenderChildren(children);
        // An open sheet drawn on the overlay layer is not drawn in its layout (one check per walk while none is).
        if (SkUiSurfaceOverlay.HoistedCount > 0)
            for (var index = children.Count - 1; index >= start; index--)
                if (children[index] is SkUiView { RenderHost: { } host } && !ReferenceEquals(host, this))
                    children.RemoveAt(index);
        // A surface root's overlay layer goes over everything (drawn last, hit, read and focused first).
        if (ShownSurfaceOverlay is { } overlay)
            children.Add(overlay);
    }

    /// <summary>
    /// The children a look or color scheme change reaches (<see cref="SkUiRenderInvalidation.MarkLookChanged"/>): the drawn ones,
    /// with the open sheets drawn on the overlay layer kept in their layouts (they resolve looks through their logical parents),
    /// and a surface root's overlay layer.
    /// </summary>
    internal void GetLookChildren(List<ISkUiRenderable> children)
    {
        AddLookChildren(children);
        if (ShownSurfaceOverlay is { } overlay)
            children.Add(overlay);
    }

    /// <summary>Appends the children a look change reaches (<see cref="GetLookChildren"/>); defaults to the drawn ones.</summary>
    internal virtual void AddLookChildren(List<ISkUiRenderable> children) => AddRenderChildren(children);

    /// <summary>Appends drawn children in paint order; defaults to <see cref="SkiaChildren"/>.</summary>
    internal virtual void AddRenderChildren(List<ISkUiRenderable> children)
    {
        foreach (var child in SkiaChildren)
            if (child is ISkUiRenderable renderable)
                children.Add(renderable);
    }

    void ISkUiRenderable.ReleaseDrawingResources() => ReleaseDrawingResources();

    /// <summary>
    /// Disposes native objects kept only for drawing (see <see cref="ISkUiRenderable.ReleaseDrawingResources"/>): the node
    /// left its drawn parent or its surface was torn down. They are made again when the node is drawn again.
    /// </summary>
    internal virtual void ReleaseDrawingResources()
    {
        _scrollEffects?.Release();
        _effects?.Forget();
        _skeletonState?.Bones.Forget();
        _badge?.Release();
    }

    void ISkUiRenderable.OnRenderRootDirty(bool fromDescendant)
    {
        RenderRootDirty?.Invoke(this, EventArgs.Empty);
        // A root's own content invalidation already raised PaintInvalidated in FlushInvalidation.
        if (fromDescendant)
            PaintInvalidated?.Invoke(this, EventArgs.Empty);
    }

    double ISkUiAnimationTarget.GetAnimatable(SkUiAnimatableProperty property) => property switch
    {
        SkUiAnimatableProperty.Opacity => Opacity,
        SkUiAnimatableProperty.TranslationX => TranslationX,
        SkUiAnimatableProperty.TranslationY => TranslationY,
        SkUiAnimatableProperty.Rotation => Rotation,
        SkUiAnimatableProperty.Scale => Scale,
        SkUiAnimatableProperty.ScaleX => ScaleX,
        SkUiAnimatableProperty.ScaleY => ScaleY,
        _ => throw new ArgumentOutOfRangeException(nameof(property))
    };

    void ISkUiAnimationTarget.SetAnimatable(SkUiAnimatableProperty property, double value)
    {
        switch (property)
        {
            case SkUiAnimatableProperty.Opacity: Opacity = value; break;
            case SkUiAnimatableProperty.TranslationX: TranslationX = value; break;
            case SkUiAnimatableProperty.TranslationY: TranslationY = value; break;
            case SkUiAnimatableProperty.Rotation: Rotation = value; break;
            case SkUiAnimatableProperty.Scale: Scale = value; break;
            case SkUiAnimatableProperty.ScaleX: ScaleX = value; break;
            case SkUiAnimatableProperty.ScaleY: ScaleY = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(property));
        }
    }

    /// <summary>
    /// Animates a composite-time property on the render thread, so the motion stays smooth while the UI thread is
    /// busy. The bindable property is updated to the final (or last shown, if cancelled) value when it ends.
    /// Setting the property during the animation cancels it. Returns <c>true</c> when it ran to completion.
    /// </summary>
    public Task<bool> AnimateAsync(SkUiAnimatableProperty property, double to, uint length, Easing? easing) =>
        AnimateAsync(property, to, length, easing, CancellationToken.None);

    /// <summary>
    /// Animates a composite-time property on the render thread, as <see cref="AnimateAsync(SkUiAnimatableProperty, double, uint, Easing?)"/>;
    /// <paramref name="cancellationToken"/> stops it where it is (the property keeps the last shown value, and the task returns
    /// <c>false</c>). A token already cancelled starts nothing.
    /// </summary>
    public Task<bool> AnimateAsync(SkUiAnimatableProperty property, double to, uint length = 250, Easing? easing = null,
        CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to));
        var (properties, targets) = property switch
        {
            SkUiAnimatableProperty.Opacity => (new[] { SkUiRenderProperty.Opacity }, new[] { (float)Math.Clamp(to, 0, 1) }),
            SkUiAnimatableProperty.TranslationX => ([SkUiRenderProperty.TranslationX], [(float)to]),
            SkUiAnimatableProperty.TranslationY => ([SkUiRenderProperty.TranslationY], [(float)to]),
            SkUiAnimatableProperty.Rotation => ([SkUiRenderProperty.Rotation], [(float)to]),
            SkUiAnimatableProperty.ScaleX => ([SkUiRenderProperty.ScaleX], [(float)(Scale * to)]),
            SkUiAnimatableProperty.ScaleY => ([SkUiRenderProperty.ScaleY], [(float)(Scale * to)]),
            SkUiAnimatableProperty.Scale => (new[] { SkUiRenderProperty.ScaleX, SkUiRenderProperty.ScaleY },
                new[] { (float)(to * ScaleX), (float)(to * ScaleY) }),
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nativeHosts = BeginAnimationOverNativeViews();
        CancellationTokenRegistration registration = default;
        var tween = new SkUiRenderTween(properties, targets, TimeSpan.FromMilliseconds(Math.Max(1, length)), easing)
        {
            Finished = (animation, completed) =>
            {
                registration.Dispose();
                RenderState.ActiveAnimations?.Remove(animation);
                if (!animation.SupersededByUi && ((SkUiRenderTween)animation).LastValues is { } values)
                    ApplyAnimatedValues(property, (SkUiRenderTween)animation, values);
                // The semantics tree was built from the UI values (the start ones while it ran), and the acknowledged end
                // commits no frame that would rebuild it (issue #103).
                SkUiSemantics.Invalidate(this);
                // After the final value: native views below are placed there before they show again.
                EndAnimationOverNativeViews(nativeHosts);
                completion.TrySetResult(completed);
            }
        };
        SkUiRenderInvalidation.Enqueue(this, tween);
        registration = SkUiRenderAnimation.CancelOn(tween, cancellationToken);
        return completion.Task;
    }

    /// <summary>
    /// Draws <paramref name="property"/> (opacity or a translation) from <paramref name="from"/> back to the view's own value
    /// on the render thread, while the view keeps its value (layout and hit-testing see the end state from the start): a
    /// collection view's items moving to their new place or fading in. A later animation of the property, or setting it,
    /// replaces this one. Returns <c>true</c> when it ran to completion.
    /// </summary>
    /// <param name="property">Opacity, TranslationX or TranslationY.</param>
    /// <param name="from">Where the drawing starts.</param>
    /// <param name="length">Milliseconds.</param>
    /// <param name="easing">The curve.</param>
    /// <param name="finished">Runs on the UI thread when it ends (<c>true</c>: ran to completion).</param>
    internal Task<bool> AnimateFromAsync(SkUiAnimatableProperty property, double from, uint length, Easing? easing, Action<bool>? finished = null) =>
        AnimateFromAsync(property, from, length, easing, out _, finished);

    Task<bool> ISkUiAnimationTarget.AnimateFromAsync(SkUiAnimatableProperty property, double from, uint length, Easing? easing, Action<bool>? finished) =>
        AnimateFromAsync(property, from, length, easing, out _, finished);

    /// <summary>
    /// <see cref="AnimateFromAsync(SkUiAnimatableProperty, double, uint, Easing?, Action{bool}?)"/>, also giving the
    /// render-thread tween, whose <see cref="SkUiRenderTween.LastValues"/> tell where the view was drawn last.
    /// </summary>
    /// <param name="property">Opacity, TranslationX or TranslationY.</param>
    /// <param name="from">Where the drawing starts.</param>
    /// <param name="length">Milliseconds.</param>
    /// <param name="easing">The curve.</param>
    /// <param name="tween">The render-thread tween.</param>
    /// <param name="finished">Runs on the UI thread when it ends (<c>true</c>: ran to completion).</param>
    internal Task<bool> AnimateFromAsync(SkUiAnimatableProperty property, double from, uint length, Easing? easing, out SkUiRenderTween tween,
        Action<bool>? finished = null)
    {
        var (renderProperty, to) = property switch
        {
            SkUiAnimatableProperty.Opacity => (SkUiRenderProperty.Opacity, Opacity),
            SkUiAnimatableProperty.TranslationX => (SkUiRenderProperty.TranslationX, TranslationX),
            SkUiAnimatableProperty.TranslationY => (SkUiRenderProperty.TranslationY, TranslationY),
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nativeHosts = BeginAnimationOverNativeViews();
        tween = new SkUiRenderTween([renderProperty], [(float)to], TimeSpan.FromMilliseconds(Math.Max(1, length)), easing)
        {
            From = [(float)from],
            Finished = (animation, completed) =>
            {
                RenderState.ActiveAnimations?.Remove(animation);
                EndAnimationOverNativeViews(nativeHosts);
                // It ends where the view's own value is: nothing to write back.
                finished?.Invoke(completed);
                completion.TrySetResult(completed);
            }
        };
        SkUiRenderInvalidation.Enqueue(this, tween);
        return completion.Task;
    }

    private void ApplyAnimatedValues(SkUiAnimatableProperty property, SkUiRenderTween tween, float[] values)
    {
        for (var index = 0; index < values.Length; index++)
            RenderState.Acknowledge(tween.Properties[index], values[index]);
        switch (property)
        {
            case SkUiAnimatableProperty.Opacity: Opacity = values[0]; break;
            case SkUiAnimatableProperty.TranslationX: TranslationX = values[0]; break;
            case SkUiAnimatableProperty.TranslationY: TranslationY = values[0]; break;
            case SkUiAnimatableProperty.Rotation: Rotation = values[0]; break;
            case SkUiAnimatableProperty.ScaleX: ScaleX = Scale == 0 ? 0 : values[0] / Scale; break;
            case SkUiAnimatableProperty.ScaleY: ScaleY = Scale == 0 ? 0 : values[0] / Scale; break;
            case SkUiAnimatableProperty.Scale: Scale = ScaleX == 0 ? 0 : values[0] / ScaleX; break;
        }
    }

    /// <summary>
    /// Stops the render-thread animations of <paramref name="property"/>: the node shows the property's value again, also when
    /// it equals the value the animation started from (setting such a value changes nothing, so it would not stop them).
    /// </summary>
    internal void StopAnimations(SkUiAnimatableProperty property)
    {
        var state = RenderState;
        if (state.PendingAnimations is not { Count: > 0 } && state.ActiveAnimations is not { Count: > 0 })
            return;
        ReadOnlySpan<SkUiRenderProperty> renderProperties = property switch
        {
            SkUiAnimatableProperty.Opacity => [SkUiRenderProperty.Opacity],
            SkUiAnimatableProperty.TranslationX => [SkUiRenderProperty.TranslationX],
            SkUiAnimatableProperty.TranslationY => [SkUiRenderProperty.TranslationY],
            SkUiAnimatableProperty.Rotation => [SkUiRenderProperty.Rotation],
            SkUiAnimatableProperty.ScaleX => [SkUiRenderProperty.ScaleX],
            SkUiAnimatableProperty.ScaleY => [SkUiRenderProperty.ScaleY],
            _ => [SkUiRenderProperty.ScaleX, SkUiRenderProperty.ScaleY]
        };
        var stopped = false;
        foreach (var renderProperty in renderProperties)
        {
            var mask = 1 << (int)renderProperty;
            stopped |= Supersede(state.PendingAnimations, mask) | Supersede(state.ActiveAnimations, mask);
            // A committed value no current value equals: the next frame sends the UI's value as an explicit change, which
            // the compositor shows instead of where the animation stopped.
            if (state.HasCommitted)
                state.Committed.Set(renderProperty, float.NaN);
        }
        if (stopped)
            InvalidateRender(SkUiRenderDirty.Props);

        static bool Supersede(List<SkUiRenderAnimation>? animations, int mask)
        {
            var any = false;
            if (animations is not null)
                foreach (var animation in animations)
                    if ((animation.PropertyMask & mask) != 0)
                    {
                        animation.Supersede();
                        any = true;
                    }
            return any;
        }
    }

    private Action<SKCanvas>? _paintBackground;
    private Action<SKCanvas>? _paintOverlay;

    /// <summary>
    /// Background-layer painter. When set, replaces the default <see cref="VisualElement.Background"/> /
    /// <see cref="VisualElement.BackgroundColor"/> fill. Clear to restore that default.
    /// Prefer this over subclassing for chrome customization.
    /// </summary>
    public Action<SKCanvas>? PaintBackground
    {
        get => _paintBackground;
        set => SetPaintBackground(value);
    }

    /// <summary>
    /// Overlay-layer painter drawn after <see cref="OnPaintContent"/> and the children (badges, press tints, borders
    /// over content); <c>null</c> (default) means no overlay layer. Subclasses set it too, e.g. in their constructor.
    /// </summary>
    public Action<SKCanvas>? PaintOverlay
    {
        get => _paintOverlay;
        set => SetPaintOverlay(value);
    }

    /// <summary>Sets the Background painter; <c>null</c> restores the default fill via <see cref="OnPaintBackground"/>.</summary>
    public SkUiView SetPaintBackground(Action<SKCanvas>? value)
    {
        if (ReferenceEquals(_paintBackground, value)) return this;
        _paintBackground = value;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets the Overlay painter; <c>null</c> removes the overlay layer.</summary>
    public SkUiView SetPaintOverlay(Action<SKCanvas>? value)
    {
        if (ReferenceEquals(_paintOverlay, value)) return this;
        _paintOverlay = value;
        InvalidatePaint();
        return this;
    }

    /// <summary>
    /// Resolves a solid fill from <see cref="VisualElement.Background"/> or <see cref="VisualElement.BackgroundColor"/>.
    /// MAUI's default <see cref="Brush"/> is an empty <see cref="SolidColorBrush"/> with a null color; that empty
    /// brush must not hide a set <see cref="VisualElement.BackgroundColor"/> (same rule as <see cref="IView.Background"/>).
    /// Other brushes fall through to <see cref="VisualElement.BackgroundColor"/>; <see cref="ResolveBackgroundPaint"/> also
    /// returns gradients.
    /// </summary>
    protected Color? ResolveSolidBackgroundColor()
    {
        if (Background is SolidColorBrush brush && brush.Color is not null)
            return brush.Color;
        return BackgroundColor;
    }

    /// <summary>
    /// The fill of the background: a solid or gradient <see cref="VisualElement.Background"/> (linear and radial gradients,
    /// mapped onto the view's bounds), else <see cref="VisualElement.BackgroundColor"/>, else <c>null</c>. An empty brush (MAUI's
    /// default, a gradient without stops) does not hide <see cref="VisualElement.BackgroundColor"/>; image brushes are not drawn.
    /// </summary>
    protected Paint? ResolveBackgroundPaint()
    {
        switch (Background)
        {
            case SolidColorBrush { Color: { } color }:
                return new SolidPaint(color);
            case GradientBrush { GradientStops.Count: > 0 } gradient:
                return gradient;
        }
        return BackgroundColor is { } background ? new SolidPaint(background) : null;
    }

    /// <summary>
    /// <see cref="ResolveBackgroundPaint"/> as a resolved fill, without allocating for solid colors (controls resolve their
    /// background on every recording); <c>null</c> without a background.
    /// </summary>
    internal SkUiFill? ResolveBackgroundFill()
    {
        switch (Background)
        {
            case SolidColorBrush { Color: { } color }:
                return SkUiFill.From(color);
            case GradientBrush { GradientStops.Count: > 0 } gradient:
                return SkUiFill.From((Paint)gradient);
        }
        return BackgroundColor is { } background ? SkUiFill.From(background) : null;
    }

    /// <summary>
    /// A surface root's properties the compositor draws inside the surface (its background, opacity and transforms) instead of the
    /// native view: the handler maps them to a frame, not to MAUI's native mapping, which would apply them a second time.
    /// </summary>
    internal static readonly string[] SurfaceDrawnProperties =
    [
        nameof(IView.Background), nameof(IView.Opacity), nameof(IView.TranslationX), nameof(IView.TranslationY), nameof(IView.Rotation),
        nameof(IView.RotationX), nameof(IView.RotationY), nameof(IView.Scale), nameof(IView.ScaleX), nameof(IView.ScaleY), nameof(IView.AnchorX),
        nameof(IView.AnchorY)
    ];

    /// <summary>
    /// Color used to clear the platform/backing surface before painting a frame: the root's resolved background when it is
    /// an opaque color that the root draws over its whole rectangle; otherwise transparent (gradients, translucent colors,
    /// none, a shaped fill such as a rounded button, box or border, a clipped root) so rounded or translucent roots show
    /// host content underneath (FR-8 / FR-11), and a gradient never shows a <see cref="VisualElement.BackgroundColor"/> it
    /// replaces. The root draws its own background over the clear in every case.
    /// </summary>
    internal SKColor SurfaceClearColor =>
        ResolveBackgroundFill() is { Gradient: null, Color.Alpha: 255 } fill && Clip is null && FillsItsRectangle()
            ? fill.Color
            : SKColors.Transparent;

    /// <summary>Whether the view's own opaque fill (<see cref="CreateShadowOutline"/>) is its whole rectangle.</summary>
    private bool FillsItsRectangle()
    {
        float width = (float)Width, height = (float)Height;
        using var outline = CreateShadowOutline(width, height);
        return outline is { IsRect: true, Bounds: var rect } && rect.Left <= 0 && rect.Top <= 0 && rect.Right >= width && rect.Bottom >= height;
    }

    /// <summary>
    /// For a surface root: the edge its content stays against while the surface is resized ahead of the root's new layout (a frame
    /// or two, until the UI thread commits it): the bottom when <c>true</c> (a popup that resizes against its bottom edge), the top
    /// otherwise (default). Committed with the next frame.
    /// </summary>
    internal bool SurfaceKeepsBottom { get; set; }

    /// <summary>
    /// Default Background when <see cref="PaintBackground"/> is unset: the view's rectangle filled with
    /// <see cref="ResolveBackgroundPaint"/> (solid colors and gradients). Subclasses may call this from a custom
    /// <see cref="PaintBackground"/> painter.
    /// </summary>
    protected void PaintDefaultBackground(SKCanvas canvas)
    {
        if (ResolveBackgroundFill() is { } fill)
            SkUiShapePainter.FillRect(canvas, new SKRect(0, 0, (float)Width, (float)Height), fill);
    }

    /// <summary>
    /// Background paint phase when <see cref="PaintBackground"/> is unset.
    /// Prefer <see cref="PaintBackground"/> for new code; override this for subclass chrome that must stay virtual.
    /// </summary>
    protected virtual void OnPaintBackground(SKCanvas canvas) => PaintDefaultBackground(canvas);

    /// <summary>Content paint phase (structural: glyphs, children, hosted content). Always virtual — not replaceable by a delegate.</summary>
    protected virtual void OnPaintContent(SKCanvas canvas) { }

    /// <summary>Converts a MAUI color to its Skia RGBA representation.</summary>
    protected static SKColor ToSkColor(Color color) => new(
        (byte)(color.Red * 255), (byte)(color.Green * 255),
        (byte)(color.Blue * 255), (byte)(color.Alpha * 255));

    /// <summary>The render transform (translation, scale, rotation and tilt about the anchor) without the frame's offset, as drawn.</summary>
    private SKMatrix RenderMatrix => SkUiViewTransform.Matrix(Width, Height, AnchorX, AnchorY, TranslationX, TranslationY, Rotation, Scale * ScaleX,
        Scale * ScaleY, RotationX, RotationY);

    internal static bool MapPoint(ISkUiView child, Point position, out Point local)
    {
        var point = new SKPoint((float)(position.X - child.Frame.X), (float)(position.Y - child.Frame.Y));
        if (child is SkUiView node)
        {
            if (!node.RenderMatrix.TryInvert(out var inverse))
            {
                local = default;
                return false;
            }
            point = inverse.MapPoint(point);
        }
        local = new Point(point.X, point.Y);
        return true;
    }

    /// <summary>Maps a rectangle in <paramref name="child"/>'s local coordinates to its parent's (the reverse of <see cref="MapPoint"/>).</summary>
    internal static Rect MapRectToParent(ISkUiView child, Rect local)
    {
        var rect = new SKRect((float)local.Left, (float)local.Top, (float)local.Right, (float)local.Bottom);
        if (child is SkUiView node)
            rect = node.RenderMatrix.MapRect(rect);
        return new Rect(rect.Left + child.Frame.X, rect.Top + child.Frame.Y, rect.Width, rect.Height);
    }

    internal void ValidateChild(ISkUiView child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (child.Parent is not null || child.Handler is not null)
            throw new InvalidOperationException("A hosted view must be unparented and have no handler.");
        for (IElement? ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
            if (ReferenceEquals(ancestor, child))
                throw new InvalidOperationException("A SkiaUi tree cannot contain a cycle.");
        if (child is not Element)
            throw new ArgumentException("Hosted views must also be MAUI Elements for XAML ownership.", nameof(child));
    }

    internal void AttachChild(ISkUiView child)
    {
        AddLogicalChild((Element)child);
        InvalidateRender(SkUiRenderDirty.Children);
        InvalidateMeasureOverride();
    }

    internal void DetachChild(ISkUiView child)
    {
        RemoveLogicalChild((Element)child);
        InvalidateRender(SkUiRenderDirty.Children);
        InvalidateMeasureOverride();
    }

    /// <summary>
    /// Makes an image source that this view shows bind against it, as MAUI's image views do: the source becomes this
    /// view's element child (a weak link, so a shared source keeps no view alive), so it inherits the binding context
    /// and resources; the old source is released. Call <see cref="InheritBindingContext"/> for it on context changes.
    /// </summary>
    private protected void AdoptImageSource(ImageSource? oldValue, ImageSource? newValue)
    {
        if (oldValue is not null && !ReferenceEquals(oldValue, newValue) && ReferenceEquals(oldValue.Parent, this))
            oldValue.Parent = null;
        if (newValue is not null && !OwnedByTab(newValue))
            newValue.Parent = this;
    }

    /// <summary>Gives a bindable value that is not a child (a source, brush, geometry, definition) this view's binding context.</summary>
    private protected void InheritBindingContext(BindableObject? value)
    {
        if (value is not null && !(value is ImageSource source && OwnedByTab(source)))
            SetInheritedBindingContext(value, BindingContext);
    }

    // A tab's icon stays the tab's when a view shows it too (a tab header view binds to Icon): bindings inside it keep
    // resolving against the tab, and the tab keeps it after that view goes.
    private static bool OwnedByTab(ImageSource source) => source.Parent is SkUiTabItem;

    /// <summary>Takes this view's binding context back from a value it no longer uses (a context set on the value itself stays).</summary>
    private protected static void ReleaseBindingContext(BindableObject? value)
    {
        if (value is not null)
            SetInheritedBindingContext(value, null);
    }

    /// <summary>
    /// A brush property's value binds against this view's binding context, as in MAUI (gradient stops bound to a view model);
    /// MAUI's shared immutable brushes (<c>Brush.Red</c>, …) are subclasses and are left alone.
    /// </summary>
    private protected void InheritBrushBindingContext(Brush? brush)
    {
        if (IsOwnBrush(brush))
            SetInheritedBindingContext(brush, BindingContext);
    }

    /// <summary>Takes this view's binding context back from a brush replaced by <paramref name="newBrush"/>.</summary>
    private protected static void ReleaseBrushBindingContext(Brush? oldBrush, Brush? newBrush)
    {
        if (!ReferenceEquals(oldBrush, newBrush) && IsOwnBrush(oldBrush))
            ReleaseBindingContext(oldBrush);
    }

    private static bool IsOwnBrush(Brush? brush) => brush is GradientBrush || brush?.GetType() == typeof(SolidColorBrush);

    /// <summary>
    /// Delivers a pointer sample in this view's local DIPs, with this view as the surface root: the press is hit-tested
    /// once through the drawn tree (SkUi* and Core), then the gesture arena decides between the recognizers of the
    /// element under the pointer and its ancestors (taps, scrolling, pans…). Returns whether a drawn element takes the
    /// pointer; <c>false</c> lets native parents handle it. Custom input: add a recognizer to <see cref="Gestures"/>
    /// (e.g. <see cref="SkUiPointerGestureRecognizer"/>) instead of overriding this method.
    /// </summary>
    public bool Touch(SkUiTouchEvent touch) => Router.Dispatch(touch);

    internal SkUiPointerRouter Router => _router ??= new SkUiPointerRouter(this);

    bool ISkUiInputNode.IsHitTestVisible => IsVisible && (!InputTransparent || !CascadesInputTransparent);

    bool ISkUiInputNode.HitTestsSelf => !InputTransparent;

    bool ISkUiInputNode.IsInputEnabled => IsVisualStateEnabled;

    bool ISkUiInputNode.HitTestsChildren => HitTestsChildren;

    // MAUI's attached tooltip, shown by the surface for the drawn view under the pointer (its handler maps a root's too).
    string? ISkUiInputNode.ToolTipText => ToolTipProperties.GetText(this)?.ToString();

    /// <inheritdoc cref="ISkUiInputNode.HitTestsChildren" />
    internal virtual bool HitTestsChildren => true;

    bool ISkUiInputNode.HitsOutsideBounds(Point local) => HitsOutsideBounds(local);

    SKRect? ISkUiInputNode.UncoveredRect => UncoveredRect;

    /// <inheritdoc cref="ISkUiInputNode.UncoveredRect" />
    internal virtual SKRect? UncoveredRect => null;

    bool ISkUiInputNode.HitsSelfAt(Point local) => HitsSelfAt(local);

    /// <inheritdoc cref="ISkUiInputNode.HitsSelfAt" />
    internal virtual bool HitsSelfAt(Point local) => true;

    /// <inheritdoc cref="ISkUiInputNode.HitsOutsideBounds" />
    internal virtual bool HitsOutsideBounds(Point local) => false;

    void ISkUiInputNode.CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers) => CollectGestureRecognizers(recognizers);

    /// <summary>Appends this view's recognizers: built-in tap, long press, swipe, pan, pinch, custom, MAUI's bridged ones, then intrinsic ones.</summary>
    internal virtual void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        // Called for the views under a press: MAUI gesture input a drawn view does not run is reported then, once.
        if (!_mauiGesturesReported && (GestureRecognizers.Count > 0 || IsSet(BehaviorsProperty)))
            _mauiGesturesReported = SkUiMauiTaps.ReportUnsupported(this, native: !RunsMauiTaps);
        if (WantsSingleTap || WantsDoubleTap || MauiTapCount > 2)
            recognizers.Add(_tap ??= new SkUiTapGestureRecognizer
            {
                TapHandler = args => { if (WantsSingleTap) OnTapped(args); },
                WantsDoubleTap = () => WantsDoubleTap,
                DoubleTapHandler = args =>
                {
                    _gestures?.RaiseDoubleTapped(args);
                    RaiseMauiTaps(args, 2);
                },
                MaxTaps = () => MauiTapCount,
                // A press of a button only MAUI's recognizers could want, and none does, leaves the tap to ancestors.
                TakesPress = buttons => HasOwnTaps || (GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiTaps.Takes(GestureRecognizers, buttons)),
                WantsSecondaryTap = () => GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiTaps.Takes(GestureRecognizers, SkUiPointerButtons.Secondary),
                MultiTapHandler = args => RaiseMauiTaps(args, args.NumberOfTaps),
                SecondaryTapHandler = args => RaiseMauiTaps(args, args.NumberOfTaps),
                PressedHandler = (pressed, position) =>
                {
                    PressPosition = position;
                    SetPressed(pressed);
                }
            });
        _gestures?.Collect(recognizers);
        if (GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiGestures.HasAny(GestureRecognizers))
            (_mauiGestures ??= new SkUiMauiGestures(this)).Collect(recognizers);
    }

    private bool WantsSingleTap => HasOwnSingleTap || HasMauiTaps(1);

    /// <summary>
    /// Whether the keyboard and screen readers can tap the view: as <see cref="WantsSingleTap"/>, without MAUI recognizers
    /// that only take the secondary button, as neither Enter / Space nor a reader's double tap is a right click.
    /// </summary>
    private bool WantsActivation => HasOwnSingleTap || (GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiTaps.HasPrimaryTap(GestureRecognizers));

    /// <summary>
    /// Has screen readers and keyboard focus follow <see cref="WantsActivation"/> as the MAUI tap recognizers change, from when
    /// either depends on it: views without recognizers, and those nobody asked, have no watch.
    /// </summary>
    private void WatchMauiTaps()
    {
        if (_mauiTapWatch is null && GestureRecognizers.Count > 0 && RunsMauiTaps)
            _mauiTapWatch = new SkUiMauiTapWatch(GestureRecognizers, () =>
            {
                InvalidateSemantics();
                RevalidateFocus();
            });
    }

    private bool HasOwnSingleTap => Tapped is not null || HandlesTap || (RunsTappedCommand && (_tappedCommand?.CanExecute(TappedCommandParameter) ?? false));

    /// <summary>Taps of SkiaUi's own events and commands, which every button makes.</summary>
    private bool HasOwnTaps => HasOwnSingleTap || _gestures?.WantsDoubleTap == true;

    private bool WantsDoubleTap => _gestures?.WantsDoubleTap == true || HasMauiTaps(2);

    /// <summary>
    /// Whether drawn taps run this view's MAUI tap recognizers: views inside a surface, which have no native view. A surface
    /// root has one, and MAUI runs its recognizers on it.
    /// </summary>
    private bool RunsMauiTaps => Handler is null;

    /// <summary>
    /// Whether a MAUI tap recognizer wants <paramref name="taps"/> taps. As on MAUI, it takes part whether or not its command
    /// can execute (an empty recognizer keeps taps from what is underneath).
    /// </summary>
    private bool HasMauiTaps(int taps) => GestureRecognizers.Count > 0 && RunsMauiTaps && SkUiMauiTaps.Has(GestureRecognizers, taps);

    /// <summary>The most taps a MAUI tap recognizer of this view requires (0: none).</summary>
    private int MauiTapCount => GestureRecognizers.Count > 0 && RunsMauiTaps ? SkUiMauiTaps.MaxTaps(GestureRecognizers) : 0;

    private void RaiseMauiTaps(SkUiTappedEventArgs args, int taps)
    {
        if (GestureRecognizers.Count > 0 && RunsMauiTaps)
            SkUiMauiTaps.Raise(GestureRecognizers, taps, this, args.Position, args.Buttons);
    }

    void ISkUiGestureElement.CancelGestures() => CancelGestures();

    /// <summary>Stops this view's gestures (press state, pans, scrolling).</summary>
    internal virtual void CancelGestures()
    {
        _tap?.Cancel();
        _gestures?.CancelAll();
        _mauiGestures?.CancelAll();
        _router?.CancelAll();
        SetPressed(false);
    }

    private SkUiGestureSet GestureSet => _gestures ??= new SkUiGestureSet(this);

    /// <summary>Custom recognizers (e.g. <see cref="SkUiPointerGestureRecognizer"/>, <see cref="SkUiPanGestureRecognizer"/>), after the built-in ones.</summary>
    public IList<SkUiGestureRecognizer> Gestures => GestureSet.Custom ??= [];

    /// <summary>Double tap (single taps then wait <see cref="SkUiGestureSettings.DoubleTapTimeout"/>).</summary>
    public event EventHandler<SkUiTappedEventArgs>? DoubleTapped { add => GestureSet.DoubleTapped += value; remove => GestureSet.DoubleTapped -= value; }

    /// <summary>Long press (<see cref="SkUiGestureSettings.LongPressDuration"/> within the touch slop).</summary>
    public event EventHandler<SkUiLongPressedEventArgs>? LongPressed { add => GestureSet.LongPressed += value; remove => GestureSet.LongPressed -= value; }

    /// <summary>Swipe in one of <see cref="SwipeDirections"/>.</summary>
    public event EventHandler<SkUiSwipedEventArgs>? Swiped { add => GestureSet.Swiped += value; remove => GestureSet.Swiped -= value; }

    /// <summary>Pan along <see cref="PanAxis"/>.</summary>
    public event EventHandler<SkUiPanUpdatedEventArgs>? PanUpdated { add => GestureSet.PanUpdated += value; remove => GestureSet.PanUpdated -= value; }

    /// <summary>Two-pointer pinch / rotate.</summary>
    public event EventHandler<SkUiPinchUpdatedEventArgs>? PinchUpdated { add => GestureSet.PinchUpdated += value; remove => GestureSet.PinchUpdated -= value; }

    /// <summary>Bindable double-tap command.</summary>
    public static readonly BindableProperty DoubleTappedCommandProperty = BindableProperty.Create(nameof(DoubleTappedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).GestureSet.DoubleTappedCommand = (ICommand?)value);
    /// <summary>Bindable double-tap command parameter.</summary>
    public static readonly BindableProperty DoubleTappedCommandParameterProperty = BindableProperty.Create(nameof(DoubleTappedCommandParameter), typeof(object), BindableDeclaringType, null);
    /// <summary>Bindable long-press command.</summary>
    public static readonly BindableProperty LongPressedCommandProperty = BindableProperty.Create(nameof(LongPressedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).GestureSet.LongPressedCommand = (ICommand?)value);
    /// <summary>Bindable long-press command parameter.</summary>
    public static readonly BindableProperty LongPressedCommandParameterProperty = BindableProperty.Create(nameof(LongPressedCommandParameter), typeof(object), BindableDeclaringType, null);
    /// <summary>Bindable swipe command (parameter defaults to the <see cref="SwipeDirection"/>).</summary>
    public static readonly BindableProperty SwipedCommandProperty = BindableProperty.Create(nameof(SwipedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiView)view).GestureSet.SwipedCommand = (ICommand?)value);
    /// <summary>Bindable swipe command parameter.</summary>
    public static readonly BindableProperty SwipedCommandParameterProperty = BindableProperty.Create(nameof(SwipedCommandParameter), typeof(object), BindableDeclaringType, null);
    /// <summary>Bindable swipe directions.</summary>
    public static readonly BindableProperty SwipeDirectionsProperty = BindableProperty.Create(nameof(SwipeDirections), typeof(SwipeDirection), BindableDeclaringType,
        SwipeDirection.Left | SwipeDirection.Right | SwipeDirection.Up | SwipeDirection.Down,
        validateValue: (_, value) => SkUiValidate.IsSwipeDirections((SwipeDirection)value),
        propertyChanged: (view, _, value) => ((SkUiView)view).GestureSet.SwipeDirections = (SwipeDirection)value);
    /// <summary>Bindable pan axis.</summary>
    public static readonly BindableProperty PanAxisProperty = BindableProperty.Create(nameof(PanAxis), typeof(SkUiPanAxis), BindableDeclaringType, SkUiPanAxis.Both,
        validateValue: SkUiValidate.PanAxis,
        propertyChanged: (view, _, value) => ((SkUiView)view).GestureSet.PanAxis = (SkUiPanAxis)value);

    /// <inheritdoc cref="DoubleTappedCommandProperty" />
    public ICommand? DoubleTappedCommand { get => (ICommand?)GetValue(DoubleTappedCommandProperty); set => SetValue(DoubleTappedCommandProperty, value); }
    /// <inheritdoc cref="DoubleTappedCommandParameterProperty" />
    public object? DoubleTappedCommandParameter { get => GetValue(DoubleTappedCommandParameterProperty); set => SetValue(DoubleTappedCommandParameterProperty, value); }
    /// <inheritdoc cref="LongPressedCommandProperty" />
    public ICommand? LongPressedCommand { get => (ICommand?)GetValue(LongPressedCommandProperty); set => SetValue(LongPressedCommandProperty, value); }
    /// <inheritdoc cref="LongPressedCommandParameterProperty" />
    public object? LongPressedCommandParameter { get => GetValue(LongPressedCommandParameterProperty); set => SetValue(LongPressedCommandParameterProperty, value); }
    /// <inheritdoc cref="SwipedCommandProperty" />
    public ICommand? SwipedCommand { get => (ICommand?)GetValue(SwipedCommandProperty); set => SetValue(SwipedCommandProperty, value); }
    /// <inheritdoc cref="SwipedCommandParameterProperty" />
    public object? SwipedCommandParameter { get => GetValue(SwipedCommandParameterProperty); set => SetValue(SwipedCommandParameterProperty, value); }
    /// <inheritdoc cref="SwipeDirectionsProperty" />
    public SwipeDirection SwipeDirections { get => (SwipeDirection)GetValue(SwipeDirectionsProperty); set => SetValue(SwipeDirectionsProperty, value); }
    /// <inheritdoc cref="PanAxisProperty" />
    public SkUiPanAxis PanAxis { get => (SkUiPanAxis)GetValue(PanAxisProperty); set => SetValue(PanAxisProperty, value); }

    /// <summary>Sets <see cref="SwipeDirections"/> (same as the property setter).</summary>
    public SkUiView SetSwipeDirections(SwipeDirection value)
    {
        SkUiValidate.ThrowIfNotSwipeDirections(value, nameof(value));
        SwipeDirections = value;
        return this;
    }

    /// <summary>Sets <see cref="PanAxis"/> (same as the property setter).</summary>
    public SkUiView SetPanAxis(SkUiPanAxis value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        PanAxis = value;
        return this;
    }

    /// <summary>Allows a control to participate in taps without an event subscriber.</summary>
    protected virtual bool HandlesTap => false;

    /// <summary>
    /// Whether <see cref="TappedCommand"/> runs on this view's taps and makes it a tap target, a screen reader element with
    /// an activate action and a keyboard focus stop (default <c>true</c>). A host that hands its <see cref="TappedCommand"/>
    /// and <see cref="TappedCommandParameter"/> to the node it draws (a Core node with <c>ShowsPressEffect</c>) returns
    /// <c>false</c>, so that node is the one button, element and focus stop.
    /// </summary>
    protected virtual bool RunsTappedCommand => true;

    /// <summary>Raises a classified single tap: the shared <see cref="Tapped"/> event, then <see cref="TappedCommand"/> if eligible.</summary>
    protected virtual void OnTapped(SkUiTappedEventArgs args)
    {
        RaiseTapped(args);
        ExecuteTappedCommand();
    }

    /// <summary>
    /// Raises the shared <see cref="Tapped"/> event, then the single-tap MAUI <see cref="TapGestureRecognizer"/>s in
    /// <see cref="View.GestureRecognizers"/>, without executing <see cref="TappedCommand"/>.
    /// </summary>
    protected void RaiseTapped(SkUiTappedEventArgs args)
    {
        Tapped?.Invoke(this, args);
        RaiseMauiTaps(args, 1);
    }

    /// <summary>
    /// Executes <see cref="TappedCommand"/> if eligible. Separated from <see cref="RaiseTapped"/> so controls with their
    /// own command (e.g. <see cref="SkUiButton"/>) can raise the shared event without also firing this generic command,
    /// which would otherwise run alongside their dedicated command on the same tap.
    /// </summary>
    protected void ExecuteTappedCommand()
    {
        // The parameter is read from the store when the tap runs, not copied in a change callback: MAUI raises no change for a value that Equals the old one (a new row instance with the same Id, issue #114).
        if (RunsTappedCommand && _tappedCommand is { } command && TappedCommandParameter is var parameter && command.CanExecute(parameter))
            command.Execute(parameter);
    }
}

/// <summary>Composite-time properties that <see cref="SkUiView.AnimateAsync(SkUiAnimatableProperty, double, uint, Easing, CancellationToken)"/> animates on the render thread.</summary>
public enum SkUiAnimatableProperty
{
    /// <summary><see cref="VisualElement.Opacity"/>.</summary>
    Opacity,
    /// <summary><see cref="VisualElement.TranslationX"/>.</summary>
    TranslationX,
    /// <summary><see cref="VisualElement.TranslationY"/>.</summary>
    TranslationY,
    /// <summary><see cref="VisualElement.Rotation"/> in degrees.</summary>
    Rotation,
    /// <summary><see cref="VisualElement.Scale"/> (both axes).</summary>
    Scale,
    /// <summary><see cref="VisualElement.ScaleX"/>.</summary>
    ScaleX,
    /// <summary><see cref="VisualElement.ScaleY"/>.</summary>
    ScaleY
}
