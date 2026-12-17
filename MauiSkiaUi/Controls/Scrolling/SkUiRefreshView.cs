using System.Windows.Input;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// Pull-to-refresh around drawn content (MAUI's <c>RefreshView</c>): pulling the top of the <see cref="Content"/> down (or
/// another edge inwards: <see cref="RefreshEdge"/>) and releasing it sets <see cref="IsRefreshing"/>, which raises <see cref="Refreshing"/> and runs <see cref="Command"/>; the
/// app sets <see cref="IsRefreshing"/> back to <c>false</c> when the refresh is done (or the view does, with
/// <see cref="SkUiRefreshCompletion.Automatic"/> completion). XAML ports by prefix.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is pulled.</b> A drag that starts in a vertical drawn scroller of the content (<see cref="SkUiScrollView"/>,
/// <see cref="SkUiVirtualScrollView"/>, <see cref="SkUiCollectionView"/>, a Core scroll view) pulls through that scroller
/// once it is at its top, also when its content does not overflow or overscroll is off, and also when the same drag first
/// scrolled it up to the top; with nested vertical scrollers, the outermost one under the finger is pulled. A downward
/// drag elsewhere in the content (a header above a list, content that does not scroll) pulls the view itself, while the
/// content's first vertical scroller is at its top. Horizontal scrollers keep their drags. With another
/// <see cref="RefreshEdge"/> all of this holds for that edge: the bottom is pulled up while the scroller is at its end, the left
/// and right sides are pulled through horizontal scrollers, and vertical ones keep their drags.
/// </para>
/// <para>
/// <b>Indicator.</b> <see cref="RefreshIndicator"/>, drawn by the look, as on <see cref="SkUiCollectionView"/>: as an
/// overlay badge it comes in over the content from the pulled edge; inline (iOS) the pulled content moves and the indicator
/// shows in the space it leaves, and while refreshing the content stays there (<see cref="RefreshStyle"/>; the default look follows the platform). A
/// release past <see cref="RefreshTriggerDistance"/> starts a refresh; the indicator spins on the render thread while
/// <see cref="IsRefreshing"/> is <c>true</c>. Nothing is re-recorded while dragging. Touch and pen drags pull, mouse drags
/// only with <see cref="IsMousePullEnabled"/>.
/// </para>
/// <para>
/// As MAUI's: <see cref="IsRefreshEnabled"/> turns the pull off while the content stays interactive, and a
/// <see cref="Command"/> that cannot execute does too (MAUI also reports <see cref="IsRefreshEnabled"/> as <c>false</c>
/// then; here it keeps the value set). <see cref="IsRefreshing"/> cannot become <c>true</c> while the view is disabled or
/// the pull is off, and is reset when the view is disabled or <see cref="IsRefreshEnabled"/> turns off. The content is
/// clipped to the view.
/// </para>
/// <para>
/// Do not combine it with <see cref="SkUiCollectionView.IsPullToRefreshEnabled"/> on the list it contains: both would
/// refresh. A collection view refreshes by itself; the refresh view is for other content (and for MAUI pages ported as they
/// are).
/// </para>
/// </remarks>
[ContentProperty(nameof(Content))]
public class SkUiRefreshView : SkUiView, ISkUiRefreshOwner, ISkUiScrollEffectSource, ISkUiPadded
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiRefreshView);

    /// <summary>Scroll effects follow the scroller it pulls (its content's first one along the pulled axis, else the first vertical one).</summary>
    ISkUiScrollHost? ISkUiScrollEffectSource.ScrollEffectHost =>
        PulledScroller ?? FirstContentScrollHost(_edge) ?? (_edge.IsHorizontal ? FirstContentScrollHost(default) : null);

    /// <summary>Bindable property for <see cref="CascadeInputTransparent"/>.</summary>
    public static readonly BindableProperty CascadeInputTransparentProperty = CascadeInputTransparentShared;

    /// <summary>
    /// Whether <see cref="VisualElement.InputTransparent"/> covers the children too (<c>true</c>, the default, as in MAUI).
    /// <c>false</c>: pointers pass through the refresh view itself, and its children still take them.
    /// </summary>
    public bool CascadeInputTransparent { get => (bool)GetValue(CascadeInputTransparentProperty); set => SetValue(CascadeInputTransparentProperty, value); }

    /// <summary>Sets <see cref="CascadeInputTransparent"/>.</summary>
    public SkUiRefreshView SetCascadeInputTransparent(bool value) { CascadeInputTransparent = value; return this; }

    /// <summary>Bindable property for <see cref="IsClippedToBounds"/>: MAUI's name for <see cref="SkUiView.ClipToBoundsProperty"/>.</summary>
    public static readonly BindableProperty IsClippedToBoundsProperty = ClipToBoundsProperty;

    /// <summary>MAUI's name for <see cref="SkUiView.ClipToBounds"/>: the same property.</summary>
    public bool IsClippedToBounds { get => ClipToBounds; set => ClipToBounds = value; }

    /// <summary>Bindable property for <see cref="SafeAreaEdges"/>.</summary>
    public static readonly BindableProperty SafeAreaEdgesProperty = SafeAreaEdgesShared;

    /// <summary>
    /// MAUI 10's safe area edges (default <see cref="SafeAreaRegions.None"/>): accepted for MAUI markup, not applied. Put a
    /// drawn layout or content view that keeps the edges clear around it as the surface instead.
    /// </summary>
    public SafeAreaEdges SafeAreaEdges { get => (SafeAreaEdges)GetValue(SafeAreaEdgesProperty); set => SetValue(SafeAreaEdgesProperty, value); }

    /// <summary>Sets <see cref="SafeAreaEdges"/> (same as the property setter).</summary>
    public SkUiRefreshView SetSafeAreaEdges(SafeAreaEdges value) { SafeAreaEdges = value; return this; }

    /// <summary>A container in a skeleton made from content, also while empty: its children are the bones.</summary>
    internal override bool IsSkeletonContainer => true;

    /// <summary>Length of the indicator's return when a pull of the view itself is released before the trigger, in milliseconds.</summary>
    internal const uint PullBackLength = 200;

    private readonly ContentPart _contentPart = new();
    private SkUiPullToRefresh? _refresh;
    /// <summary>Created on first use (with <see cref="PullBack"/>): property callbacks can run before the constructor (see <see cref="SkUiView.StyledOr{T}"/>).</summary>
    private SkUiPullToRefresh Refresh => _refresh ??= new SkUiPullToRefresh(this);
    private SkUiTween? _pullBack;
    private SkUiTween PullBack => _pullBack ??= new SkUiTween(new PullBackHost(this));
    private PullGesture? _gesture;
    private SkUiWeakListener<SkUiRefreshView>? _commandListener;
    private ScrollerLink? _link; // to the content's scroller this view pulls through (set on a press in it)
    private SkUiPullEdge _edge; // RefreshEdge
    private double _ownPull; // distance shown by a pull of the view itself (or held while refreshing inline), DIPs
    private SkUiPointerDevice _ownDevice; // what pulls the view itself
    private PullSource _releasedBy; // what released the pull that is starting a refresh
    private SkUiScrollController? _heldScroller; // the scroller holding its content past the edge while an inline refresh runs
    private bool _commandCanExecute = true; // read again when the command, its parameter or its CanExecute change

    /// <summary>Bindable <see cref="Content"/>.</summary>
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(
        nameof(Content), typeof(ISkUiView), BindableDeclaringType, null,
        validateValue: (bindable, value) =>
        {
            if (value is ISkUiView child && !ReferenceEquals(((SkUiRefreshView)bindable).Content, child))
                ((SkUiRefreshView)bindable).ValidateChild(child);
            return true;
        },
        propertyChanged: (bindable, _, newValue) => ((SkUiRefreshView)bindable).OnContentChanged((ISkUiView?)newValue));

    /// <summary>Bindable <see cref="Padding"/>.</summary>
    public static readonly BindableProperty PaddingProperty = BindableProperty.Create(nameof(Padding), typeof(Thickness), BindableDeclaringType, default(Thickness),
        validateValue: SkUiValidate.OptionalThickness,
        // The content part exists already: field initializers run before an implicit style applies.
        propertyChanged: (bindable, _, value) => ((SkUiRefreshView)bindable)._contentPart.Padding = (Thickness)value);

    /// <summary>Bindable <see cref="IsRefreshing"/> (two-way by default: a pull sets it).</summary>
    public static readonly BindableProperty IsRefreshingProperty = BindableProperty.Create(
        nameof(IsRefreshing), typeof(bool), BindableDeclaringType, false, BindingMode.TwoWay,
        coerceValue: (bindable, value) => (bool)value && !((SkUiRefreshView)bindable).CanRefresh ? false : value,
        propertyChanged: (bindable, _, newValue) => ((SkUiRefreshView)bindable).OnIsRefreshingChanged((bool)newValue));

    /// <summary>Bindable <see cref="Command"/>.</summary>
    public static readonly BindableProperty CommandProperty = BindableProperty.Create(
        nameof(Command), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (bindable, _, newValue) => ((SkUiRefreshView)bindable).OnCommandChanged((ICommand?)newValue));

    /// <summary>Bindable <see cref="CommandParameter"/>.</summary>
    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(
        nameof(CommandParameter), typeof(object), BindableDeclaringType, null,
        propertyChanged: (bindable, _, _) => ((SkUiRefreshView)bindable).OnCanRefreshChanged());

    /// <summary>Bindable <see cref="RefreshColor"/>.</summary>
    public static readonly BindableProperty RefreshColorProperty = BindableProperty.Create(
        nameof(RefreshColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (bindable, _, newValue) => ((SkUiRefreshView)bindable).Refresh.Indicator.SetColor((Color?)newValue));

    /// <summary>Bindable <see cref="IsRefreshEnabled"/>.</summary>
    public static readonly BindableProperty IsRefreshEnabledProperty = BindableProperty.Create(
        nameof(IsRefreshEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (bindable, _, newValue) =>
        {
            var view = (SkUiRefreshView)bindable;
            if (!(bool)newValue)
                view.WriteBack(IsRefreshingProperty, false);
            view.OnCanRefreshChanged();
        });

    /// <summary>Bindable <see cref="RefreshStyle"/>.</summary>
    public static readonly BindableProperty RefreshStyleProperty = BindableProperty.Create(
        nameof(RefreshStyle), typeof(SkUiRefreshStyle), BindableDeclaringType, SkUiRefreshStyle.Default,
        validateValue: (_, value) => Enum.IsDefined((SkUiRefreshStyle)value),
        propertyChanged: (bindable, _, _) => ((SkUiRefreshView)bindable).OnPullSettingsChanged());

    /// <summary>Bindable <see cref="RefreshEdge"/>.</summary>
    public static readonly BindableProperty RefreshEdgeProperty = BindableProperty.Create(
        nameof(RefreshEdge), typeof(SkUiRefreshEdge), BindableDeclaringType, SkUiRefreshEdge.Top,
        validateValue: SkUiValidate.Defined<SkUiRefreshEdge>,
        propertyChanged: (bindable, _, newValue) => ((SkUiRefreshView)bindable).OnRefreshEdgeChanged((SkUiRefreshEdge)newValue));

    /// <summary>Bindable <see cref="RefreshTriggerDistance"/>.</summary>
    public static readonly BindableProperty RefreshTriggerDistanceProperty = BindableProperty.Create(
        nameof(RefreshTriggerDistance), typeof(double), BindableDeclaringType, 0d, validateValue: SkUiValidate.NonNegative,
        propertyChanged: (bindable, _, _) => ((SkUiRefreshView)bindable).OnPullSettingsChanged());

    /// <summary>Bindable <see cref="IsMousePullEnabled"/>.</summary>
    public static readonly BindableProperty IsMousePullEnabledProperty = BindableProperty.Create(
        nameof(IsMousePullEnabled), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (bindable, _, _) => ((SkUiRefreshView)bindable).OnPullSettingsChanged());

    /// <summary>Bindable <see cref="RefreshCompletion"/>.</summary>
    public static readonly BindableProperty RefreshCompletionProperty = BindableProperty.Create(
        nameof(RefreshCompletion), typeof(SkUiRefreshCompletion), BindableDeclaringType, SkUiRefreshCompletion.Manual,
        validateValue: (_, value) => Enum.IsDefined((SkUiRefreshCompletion)value));

    /// <summary>Creates an empty refresh view (GPU-backed when it is a surface of its own, as content views are).</summary>
    public SkUiRefreshView()
    {
        HwAccelerated = true;
        AttachChild(_contentPart);
        AttachChild(Refresh.Layer);
    }

    // As MAUI's RefreshView (IsClippedToBounds).
    private protected override bool DefaultClipToBounds => true;

    /// <summary>The refreshed content; drags in its drawn scrollers pull at their <see cref="RefreshEdge"/>.</summary>
    public ISkUiView? Content
    {
        get => (ISkUiView?)GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>Space around the content, as MAUI's; the pull indicator still spans the whole view.</summary>
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    /// <summary>Sets <see cref="Padding"/>.</summary>
    public SkUiRefreshView SetPadding(Thickness value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        Padding = value;
        return this;
    }

    /// <summary>
    /// Whether a refresh runs: the indicator spins at the <see cref="RefreshEdge"/>. Set to <c>true</c> (by a pull, or by the app) it raises
    /// <see cref="Refreshing"/> and runs <see cref="Command"/>; set it back to <c>false</c> when the refresh is done (with
    /// <see cref="SkUiRefreshCompletion.Automatic"/> completion the view does).
    /// </summary>
    public bool IsRefreshing
    {
        get => (bool)GetValue(IsRefreshingProperty);
        set => SetValue(IsRefreshingProperty, value);
    }

    /// <summary>Runs with <see cref="CommandParameter"/> when <see cref="IsRefreshing"/> becomes <c>true</c>; while it cannot execute, the pull is off.</summary>
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>The parameter of <see cref="Command"/>.</summary>
    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>The refresh indicator's color; <c>null</c> (default): the accent color.</summary>
    public Color? RefreshColor
    {
        get => (Color?)GetValue(RefreshColorProperty);
        set => SetValue(RefreshColorProperty, value);
    }

    /// <summary>Whether a pull can start a refresh (default <c>true</c>); when <c>false</c>, the content stays interactive.</summary>
    public bool IsRefreshEnabled
    {
        get => (bool)GetValue(IsRefreshEnabledProperty);
        set => SetValue(IsRefreshEnabledProperty, value);
    }

    /// <summary>
    /// How the refresh indicator shows: <see cref="SkUiRefreshStyle.Overlay"/> (a badge over the content),
    /// <see cref="SkUiRefreshStyle.Inline"/> (beside the pulled content, which moves), or the look's
    /// (<see cref="SkUiRefreshStyle.Default"/>, default; the default look follows the platform). SkiaUi extension.
    /// </summary>
    public SkUiRefreshStyle RefreshStyle
    {
        get => (SkUiRefreshStyle)GetValue(RefreshStyleProperty);
        set => SetValue(RefreshStyleProperty, value);
    }

    /// <summary>Sets <see cref="RefreshStyle"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshStyle"/>.</exception>
    public SkUiRefreshView SetRefreshStyle(SkUiRefreshStyle value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshStyle = value;
        return this;
    }

    /// <summary>
    /// The edge that is pulled (default <see cref="SkUiRefreshEdge.Top"/>, as MAUI's): the bottom of a chat, the side of a
    /// horizontal strip. Left and right are the physical sides, also in right-to-left layouts. The style and the distances are
    /// the same for every edge. Changed while it refreshes, the indicator and the held content move to the new edge. MAUI's
    /// Windows <c>RefreshPullDirection</c>, on every platform.
    /// </summary>
    public SkUiRefreshEdge RefreshEdge
    {
        get => (SkUiRefreshEdge)GetValue(RefreshEdgeProperty);
        set => SetValue(RefreshEdgeProperty, value);
    }

    /// <summary>Sets <see cref="RefreshEdge"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshEdge"/>.</exception>
    public SkUiRefreshView SetRefreshEdge(SkUiRefreshEdge value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshEdge = value;
        return this;
    }

    /// <summary>
    /// How far the edge must be pulled (shown past the edge, DIPs) for a release to refresh; 0 (default): the look's
    /// (<see cref="SkUiLook.RefreshTriggerDistance"/>, 64). SkiaUi extension.
    /// </summary>
    public double RefreshTriggerDistance
    {
        get => (double)GetValue(RefreshTriggerDistanceProperty);
        set => SetValue(RefreshTriggerDistanceProperty, value);
    }

    /// <summary>
    /// Whether mouse drags pull too (default <c>false</c>: touch and pen only, as desktop apps expect; the touch screens of
    /// laptops pull). SkiaUi extension.
    /// </summary>
    public bool IsMousePullEnabled
    {
        get => (bool)GetValue(IsMousePullEnabledProperty);
        set => SetValue(IsMousePullEnabledProperty, value);
    }

    /// <summary>
    /// Who sets <see cref="IsRefreshing"/> back to <c>false</c>: the app (<see cref="SkUiRefreshCompletion.Manual"/>,
    /// default, MAUI's rule) or the view when the refresh's work is done (<see cref="SkUiRefreshCompletion.Automatic"/>: an
    /// async command, deferrals taken in <see cref="Refreshing"/>). SkiaUi extension.
    /// </summary>
    public SkUiRefreshCompletion RefreshCompletion
    {
        get => (SkUiRefreshCompletion)GetValue(RefreshCompletionProperty);
        set => SetValue(RefreshCompletionProperty, value);
    }

    /// <summary>Sets <see cref="RefreshCompletion"/> (same as the property setter).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined <see cref="SkUiRefreshCompletion"/>.</exception>
    public SkUiRefreshView SetRefreshCompletion(SkUiRefreshCompletion value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        RefreshCompletion = value;
        return this;
    }

    /// <summary>The refresh indicator, drawn by the look (style it: <see cref="SkUiCoreRefreshIndicator.Color"/>, a shadow).</summary>
    public SkUiCoreRefreshIndicator RefreshIndicator => Refresh.Indicator;

    /// <summary>
    /// Raised when <see cref="IsRefreshing"/> becomes <c>true</c>, before <see cref="Command"/> runs; with automatic
    /// completion, <see cref="SkUiRefreshingEventArgs.GetDeferral"/> keeps the refresh running until the deferral completes.
    /// Handlers written for MAUI's (<c>EventArgs</c>) still attach.
    /// </summary>
    public event EventHandler<SkUiRefreshingEventArgs>? Refreshing;

    /// <summary>Sets <see cref="Content"/> (same as the property setter).</summary>
    public SkUiRefreshView SetContent(ISkUiView? value)
    {
        if (!ReferenceEquals(Content, value) && value is not null) ValidateChild(value);
        Content = value;
        return this;
    }

    /// <summary>Sets <see cref="Command"/> and <see cref="CommandParameter"/>.</summary>
    public SkUiRefreshView SetCommand(ICommand? command, object? parameter = null)
    {
        CommandParameter = parameter;
        Command = command;
        return this;
    }

    /// <summary>The scroller the view pulls through, if a press found one (tests).</summary>
    internal ISkUiScrollHost? PulledScroller => _link?.Host;

    /// <summary>A pull may start a refresh: enabled, <see cref="IsRefreshEnabled"/>, and a command (if any) that can execute.</summary>
    private bool CanRefresh => IsEnabled && IsRefreshEnabled && _commandCanExecute;

    private void OnContentChanged(ISkUiView? value)
    {
        // Replaced during an inline refresh: the old scroller lets its content back, and the view holds the new content
        // itself (no scroller of it was pulled) until the refresh ends.
        if (IsRefreshing)
            ReleaseHold();
        DetachScroller();
        _contentPart.Content = value;
        if (IsRefreshing)
            Hold();
    }

    private void OnCommandChanged(ICommand? value)
    {
        (_commandListener ??= new SkUiWeakListener<SkUiRefreshView>(this, static (view, change) =>
        {
            if (change.Kind == SkUiChangeKind.CanExecute)
                view.OnCanRefreshChanged();
        })).Listen(value);
        OnCanRefreshChanged();
    }

    /// <summary>
    /// The pull was turned on or off: a scroller pulls no more for an off view, and a pull in progress no longer shows. While
    /// a refresh runs (its command busy, say) nothing is let go: that waits for its end.
    /// </summary>
    private void OnCanRefreshChanged()
    {
        _commandCanExecute = Command?.CanExecute(CommandParameter) ?? true;
        if (!CanRefresh && !IsRefreshing)
        {
            DetachScroller();
            _gesture?.Cancel();
            PullBack.Jump(0);
            _ownPull = 0;
        }
        UpdateIndicator();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(IsEnabled))
        {
            // As MAUI's: disabling the view ends a refresh.
            if (!IsEnabled)
                WriteBack(IsRefreshingProperty, false);
            OnCanRefreshChanged();
        }
    }

    private void OnIsRefreshingChanged(bool value)
    {
        if (!value)
        {
            // Done: the content comes back, the indicator goes (or follows a pull still in progress), and a pull turned off
            // meanwhile lets go now.
            ReleaseHold();
            Refresh.OnIsRefreshingChanged(false);
            OnCanRefreshChanged();
            return;
        }
        Hold();
        UpdateIndicator();
        Refresh.OnIsRefreshingChanged(true);
    }

    /// <summary>
    /// A refresh starts: what was pulled (the scroller, or the view itself; the scroller pulled last when the app starts it)
    /// holds its content past the edge while an inline refresh runs; an overlay badge needs no room.
    /// </summary>
    private void Hold()
    {
        var source = _releasedBy != PullSource.None ? _releasedBy : _link?.Host is not null ? PullSource.Scroller : PullSource.View;
        _releasedBy = PullSource.None;
        var inline = Refresh.Style == SkUiRefreshStyle.Inline;
        if (source == PullSource.Scroller && _link?.Host is { } host)
        {
            AnimateOwnPull(0);
            if (inline)
            {
                _heldScroller = host.Scroller;
                _heldScroller.SetEdgeRest(_edge, SkUiPullToRefresh.RestDistance);
            }
        }
        else if (inline)
        {
            AnimateOwnPull(SkUiPullToRefresh.RestDistance);
        }
        else
        {
            PullBack.Jump(0);
            _ownPull = 0;
        }
    }

    /// <summary>The refresh ended (or its style changed): held content goes back.</summary>
    private void ReleaseHold()
    {
        if (_heldScroller is { } scroller)
        {
            _heldScroller = null;
            scroller.SetEdgeRest(_edge, 0);
        }
        if (_gesture?.IsPulling != true)
            AnimateOwnPull(0);
    }

    /// <summary>The style, trigger distance or mouse setting changed: the pulled scroller, a held refresh and the indicator follow.</summary>
    private void OnPullSettingsChanged()
    {
        if (_link?.Host is { } host)
            host.Scroller.RefreshViewPull = new SkUiRefreshPull(Refresh.PullInput, _edge);
        if (IsRefreshing)
        {
            ReleaseHold();
            Hold();
        }
        UpdateIndicator();
    }

    /// <summary>
    /// Another edge: what was held there is let go and a pull of the view itself ends; a running refresh holds at the new edge.
    /// A scroller of the other axis is pulled no more (the next press finds one).
    /// </summary>
    private void OnRefreshEdgeChanged(SkUiRefreshEdge value)
    {
        if (IsRefreshing)
            ReleaseHold();
        _gesture?.Cancel();
        PullBack.Jump(0);
        _ownPull = 0;
        _edge = new SkUiPullEdge(value);
        if (_link?.Host is { } host)
        {
            if (_edge.IsAlong(host.Scroller))
                host.Scroller.RefreshViewPull = new SkUiRefreshPull(Refresh.PullInput, _edge);
            else
                DetachScroller();
        }
        if (IsRefreshing)
            Hold();
        UpdateIndicator();
        // What covers the content at the edge decides where the indicator's layer lies.
        InvalidateMeasure();
    }

    bool ISkUiRefreshOwner.CanStartRefresh => CanRefresh;

    SkUiPullEdge ISkUiRefreshOwner.PullEdge => _edge;

    ICommand? ISkUiRefreshOwner.RefreshCommand => Command;

    object? ISkUiRefreshOwner.RefreshCommandParameter => CommandParameter;

    void ISkUiRefreshOwner.RaiseRefreshing(SkUiRefreshingEventArgs args) => Refreshing?.Invoke(this, args);

    void ISkUiRefreshOwner.WriteIsRefreshing(bool value) => WriteBack(IsRefreshingProperty, value);

    /// <summary>
    /// Shows the pull (the view's own or its scroller's, whichever shows more) or the running refresh; inline, the view's own
    /// pull moves the content and the indicator starts at the pulled scroller's edge.
    /// </summary>
    private void UpdateIndicator()
    {
        var inline = Refresh.Style == SkUiRefreshStyle.Inline;
        var own = _edge.Translation(inline ? _ownPull : 0);
        _contentPart.TranslationX = own.X;
        _contentPart.TranslationY = own.Y;
        var gap = _ownPull;
        var start = 0d;
        var device = _ownDevice;
        if (_link?.Host is { } host && _edge.GapOf(host.Scroller) > gap)
        {
            gap = _edge.GapOf(host.Scroller);
            device = host.Scroller.DragDevice;
            if (inline)
                start = DistanceTo(_edge, host) + _edge.CoverOf(host.Scroller.Cover) - _layerStart;
        }
        Refresh.ShowPull(IsRefreshing || CanRefresh ? gap : 0, start, device);
    }

    /// <summary>How far inside this view's <paramref name="edge"/> the same edge of <paramref name="host"/> lies, in DIPs (0 when not on a surface).</summary>
    private double DistanceTo(SkUiPullEdge edge, ISkUiScrollHost host) =>
        SkUiDiagnostics.GetRootBounds(host) is { } bounds && SkUiDiagnostics.GetRootBounds(this) is { } own ? edge.Between(own, bounds) : 0;

    /// <summary>What a pull pulled: a scroller of the content, or the view itself.</summary>
    private enum PullSource
    {
        None,
        Scroller,
        View
    }

    #region Scrollers

    /// <summary>Pulls through <paramref name="host"/> from now on (the previous scroller pulls no more).</summary>
    private void AttachScroller(ISkUiScrollHost host)
    {
        if (_link is { } link && ReferenceEquals(link.Host, host))
            return;
        DetachScroller();
        _link = new ScrollerLink(this, host, new SkUiRefreshPull(Refresh.PullInput, _edge));
    }

    private void DetachScroller()
    {
        if (_link is not { } link)
            return;
        _link = null;
        link.Detach();
        UpdateIndicator();
    }

    private void OnPullReleased(ScrollerLink link, ISkUiScrollHost host, double distance)
    {
        if (!ReferenceEquals(_link, link))
            return;
        if (!Contains(host))
        {
            // The scroller left the content (moved elsewhere): it pulls for this view no more.
            DetachScroller();
            return;
        }
        _releasedBy = PullSource.Scroller;
        Refresh.Release(distance, host.Scroller.DragDevice);
        _releasedBy = PullSource.None;
    }

    private void OnOverscrollChanged(ScrollerLink link, ISkUiScrollHost host)
    {
        if (!ReferenceEquals(_link, link))
            return;
        if (Contains(host))
            UpdateIndicator();
        else
            DetachScroller();
    }

    /// <summary>
    /// A pulled scroller's subscription. It holds the view and the scroller weakly: a scroller that left the content (kept
    /// by the app, or dropped) and the view keep each other alive in neither direction; the link ends itself when the view
    /// is gone, or when the view finds the scroller outside its content.
    /// </summary>
    private sealed class ScrollerLink
    {
        private readonly WeakReference<SkUiRefreshView> _view;
        private readonly WeakReference<ISkUiScrollHost> _host;

        public ScrollerLink(SkUiRefreshView view, ISkUiScrollHost host, SkUiRefreshPull pull)
        {
            _view = new WeakReference<SkUiRefreshView>(view);
            _host = new WeakReference<ISkUiScrollHost>(host);
            var controller = host.Scroller;
            controller.RefreshViewPull = pull;
            controller.PullReleased += OnPullReleased;
            controller.OverscrollChanged += OnOverscrollChanged;
        }

        public ISkUiScrollHost? Host => _host.TryGetTarget(out var host) ? host : null;

        public void Detach()
        {
            if (Host is not { } host)
                return;
            var controller = host.Scroller;
            controller.RefreshViewPull = default;
            controller.PullReleased -= OnPullReleased;
            controller.OverscrollChanged -= OnOverscrollChanged;
        }

        private void OnPullReleased(SkUiScrollEdges edge, double distance)
        {
            if (!_view.TryGetTarget(out var view))
                Detach();
            else if (edge == view._edge.ScrollEdge && Host is { } host)
                view.OnPullReleased(this, host, distance);
        }

        private void OnOverscrollChanged()
        {
            if (!_view.TryGetTarget(out var view))
                Detach();
            else if (Host is { } host)
                view.OnOverscrollChanged(this, host);
        }
    }

    /// <summary>Whether <paramref name="node"/> is in this view's content, not inside a refresh view nested in it.</summary>
    private bool Contains(ISkUiRenderable node)
    {
        for (var parent = node.RenderParent; parent is not null; parent = parent.RenderParent)
        {
            if (ReferenceEquals(parent, this))
                return true;
            if (parent is SkUiRefreshView)
                return false;
        }
        return false;
    }

    /// <summary>
    /// The outermost scroller of the content along the pulled axis among the scrollers competing for a press (they are under the
    /// pointer); <c>null</c> when the press is outside every one. <paramref name="nested"/>: it lies in a nested refresh
    /// view, which pulls instead.
    /// </summary>
    private ISkUiScrollHost? ScrollerUnderPress(SkUiGestureArena arena, out bool nested)
    {
        ISkUiScrollHost? found = null;
        foreach (var member in arena.Members)
        {
            if (ReferenceEquals(member, _gesture))
                break; // later members belong to ancestors
            if (member is SkUiScrollGestureRecognizer && member.Node is ISkUiScrollHost host && _edge.IsAlong(host.Scroller))
                found = host;
        }
        nested = found is not null && !Contains(found);
        return found;
    }

    /// <summary>The first drawn scroller of the content along the axis of <paramref name="edge"/>, breadth first (not inside a nested refresh view).</summary>
    private ISkUiScrollHost? FirstContentScrollHost(SkUiPullEdge edge)
    {
        // Never re-entered: the search lists are reused per thread and emptied afterwards (they keep no node alive).
        var queue = _searchQueue ??= new Queue<ISkUiRenderable>();
        var children = _searchChildren ??= [];
        try
        {
            queue.Enqueue(_contentPart);
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (node is ISkUiScrollHost host && edge.IsAlong(host.Scroller))
                    return host;
                if (node is SkUiRefreshView)
                    continue;
                children.Clear();
                node.GetRenderChildren(children);
                foreach (var child in children)
                    queue.Enqueue(child);
            }
            return null;
        }
        finally
        {
            queue.Clear();
            children.Clear();
        }
    }

    [ThreadStatic] private static Queue<ISkUiRenderable>? _searchQueue;
    [ThreadStatic] private static List<ISkUiRenderable>? _searchChildren;

    #endregion

    #region Pulling the view itself

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        base.CollectGestureRecognizers(recognizers);
        if (CanRefresh && !IsRefreshing)
            recognizers.Add(_gesture ??= new PullGesture(this));
    }

    /// <inheritdoc />
    internal override void CancelGestures()
    {
        base.CancelGestures();
        _gesture?.Cancel();
    }

    private void PullTo(double distance, SkUiPointerDevice device)
    {
        PullBack.Jump(0);
        _ownDevice = device;
        _ownPull = SkUiOverscroll.RubberBand(Math.Max(0, distance), _edge.Along(Width, Height));
        UpdateIndicator();
    }

    /// <summary>
    /// A pull of the view itself ended: past the trigger, a release (not a cancel) starts a refresh (an inline one settles at
    /// its rest); otherwise the pull goes back.
    /// </summary>
    private void EndPull(bool released)
    {
        if (released)
        {
            _releasedBy = PullSource.View;
            Refresh.Release(_ownPull, _ownDevice);
            _releasedBy = PullSource.None;
        }
        if (!IsRefreshing)
            AnimateOwnPull(0);
    }

    /// <summary>Moves the view's own pull to <paramref name="target"/> on the UI clock (at once with reduced motion or no clock).</summary>
    private void AnimateOwnPull(double target)
    {
        if (_ownPull == target && !PullBack.IsRunning)
            return;
        var length = SkUiMotion.IsMotionReduced ? 0 : PullBackLength;
        PullBack.Jump((float)_ownPull);
        PullBack.AnimateTo((float)target, length == 0 ? SkUiTransition.None : SkUiTransition.FromMilliseconds(length, Easing.CubicOut));
        if (length == 0 || !PullBack.IsRunning)
        {
            _ownPull = target;
            UpdateIndicator();
        }
    }

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        if (!subtreeDetached)
            return;
        // Left the tree: its scroller pulls for it no more, and a pull in progress (or held content) is dropped.
        if (_heldScroller is { } held)
        {
            _heldScroller = null;
            held.SetEdgeRest(_edge, 0);
        }
        DetachScroller();
        PullBack.Jump(0);
        _ownPull = 0;
        UpdateIndicator();
    }

    /// <summary>
    /// On a press, chooses what is pulled: a scroller of the content along the pulled axis under the pointer pulls by itself
    /// (this recognizer leaves the arena); elsewhere this recognizer claims a drag inwards from the edge (downwards, at the top)
    /// while the content's first scroller along that axis is at the edge, and moves the indicator with it. A drag along the other
    /// axis is left to others.
    /// </summary>
    private sealed class PullGesture(SkUiRefreshView owner) : SkUiGestureRecognizer
    {
        /// <inheritdoc />
        internal override bool ResignsOnStillRelease => true;

        private long? _pointer;
        private Point _start;
        private bool _active;
        private SkUiScrollController? _contentScroller;
        private SkUiPointerDevice _device;

        /// <summary>A drag of the view itself is in progress.</summary>
        public bool IsPulling => _active;

        protected internal override bool IsExclusive => true;

        protected internal override bool OnPointerPressed(SkUiPointer pointer)
        {
            if (_pointer is not null || !owner.CanRefresh || owner.IsRefreshing || ArenaOf(pointer.Id) is not { } arena)
                return false;
            if (owner.ScrollerUnderPress(arena, out var nested) is { } scroller)
            {
                if (!nested)
                    owner.AttachScroller(scroller);
                return false;
            }
            if (pointer.Device == SkUiPointerDevice.Mouse && !owner.IsMousePullEnabled)
                return false;
            _contentScroller = owner.FirstContentScrollHost(owner._edge)?.Scroller;
            _pointer = pointer.Id;
            _start = pointer.Position;
            _device = pointer.Device;
            _active = false;
            return true;
        }

        protected internal override void OnPointerMoved(SkUiPointer pointer)
        {
            if (_pointer != pointer.Id)
                return;
            var edge = owner._edge;
            if (!_active && WaitsForFingers(pointer.Id))
            {
                _start = pointer.Position; // what moves while it waits does not count
                return;
            }
            var (dx, dy) = (pointer.Position.X - _start.X, pointer.Position.Y - _start.Y);
            var inwards = edge.Inwards(dx, dy);
            if (!_active)
            {
                if (ExceedsSlop(dx, dy, edge.Axis))
                {
                    if (inwards < 0 || _contentScroller?.IsAtEdge(edge) == false)
                    {
                        Resign();
                        return;
                    }
                    Claim();
                    if (_pointer != pointer.Id)
                        return; // lost the arena
                    _active = true;
                }
                else
                {
                    if (ExceedsSlop(dx, dy, edge.IsHorizontal ? SkUiPanAxis.Vertical : SkUiPanAxis.Horizontal))
                        Resign();
                    return;
                }
            }
            owner.PullTo(inwards - SkUiGestureSettings.TouchSlop, _device);
        }

        protected internal override void OnPointerReleased(SkUiPointer pointer)
        {
            if (_pointer != pointer.Id)
                return;
            var active = _active;
            End();
            if (active)
                owner.EndPull(released: true);
            else
                Resign();
        }

        protected internal override void OnRejected(long pointerId)
        {
            if (_pointer != pointerId)
                return;
            var active = _active;
            End();
            if (active)
                owner.EndPull(released: false);
        }

        private void End()
        {
            _pointer = null;
            _active = false;
            _contentScroller = null;
        }
    }

    private sealed class PullBackHost(SkUiRefreshView owner) : ISkUiTransitionHost
    {
        public SkUiAnimationClock? TransitionClock => ((ISkUiTransitionHost)owner).TransitionClock;

        public SkUiLook TransitionLook => ((ISkUiTransitionHost)owner).TransitionLook;

        public void InvalidateTransition()
        {
            owner._ownPull = Math.Max(0, owner.PullBack.Value);
            owner.UpdateIndicator();
        }
    }

    #endregion

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            yield return _contentPart;
            yield return Refresh.Layer;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        ((IView)Refresh.Layer).Measure(widthConstraint, heightConstraint);
        return ((IView)_contentPart).Measure(widthConstraint, heightConstraint);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        var bounds = new Rect(Point.Zero, size);
        ((IView)_contentPart).Arrange(bounds);
        ((IView)Refresh.Layer).Arrange(IndicatorArea(bounds));
    }

    /// <summary>
    /// Where the indicator shows: all of the view, or, when views drawn over the content's first scroller along the pulled axis
    /// cover it (<see cref="SkUiScrollView.ViewportInsets"/>), what they leave, so the indicator comes down from under the top
    /// bar and stays above the bottom one. The keyboard does not count, as it is no view of this surface, unless the bottom is
    /// pulled: the indicator would come in behind it.
    /// </summary>
    private Rect IndicatorArea(Rect bounds)
    {
        _layerStart = 0;
        if (FirstContentScrollHost(_edge) is not { } host)
            return bounds;
        var cover = _edge.Edge == SkUiRefreshEdge.Bottom ? host.Scroller.Cover : host.Scroller.DrawnCover;
        // Exact: nothing covers the scroller.
        if (cover == default)
            return bounds;
        // What is left out at each side of this view; the sides across a vertical pull are the scroller's own.
        var top = Outside(SkUiRefreshEdge.Top, bounds.Height);
        var bottom = Outside(SkUiRefreshEdge.Bottom, bounds.Height);
        var (left, right) = _edge.IsHorizontal
            ? (Outside(SkUiRefreshEdge.Left, bounds.Width), Outside(SkUiRefreshEdge.Right, bounds.Width))
            : (cover.Left, cover.Right);
        _layerStart = _edge.CoverOf(new Thickness(left, top, right, bottom));
        // Before mirroring, as the layer is arranged.
        return new Rect(IsRightToLeft ? right : left, top, Math.Max(0, bounds.Width - left - right), Math.Max(0, bounds.Height - top - bottom));

        double Outside(SkUiRefreshEdge side, double length)
        {
            var edge = new SkUiPullEdge(side);
            var covered = edge.CoverOf(cover);
            // Exact: a side with nothing over the scroller is not left out (a header above a list is pulled too).
            return covered == 0 ? 0 : Math.Min(length, DistanceTo(edge, host) + covered);
        }
    }

    // How far inside this view's pulled edge the indicator's layer starts.
    private double _layerStart;

    /// <summary>Hosts the content.</summary>
    private sealed class ContentPart : SkUiContentView;
}
