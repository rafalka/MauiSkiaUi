using System.ComponentModel;
using System.Runtime.CompilerServices;
using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Base Core node: DIP layout, paint, and touch with no MAUI control overhead.
/// Implements <see cref="INotifyPropertyChanged"/>; fluent <c>Set*</c> methods are the single apply path
/// and raise notifications via <see cref="SetProperty{T}"/>.
/// </summary>
public partial class SkUiCoreNode : ISkUiCoreNode, INotifyPropertyChanged, ISkUiRenderable, ISkUiGestureElement, ISkUiBadgeHost, ISkUiShadowCaster, ISkUiAnimationTarget
{
    private bool _measureDirty = true;
    private bool _arrangeDirty = true;
    private Size _lastConstraint;
    private Size _desiredSize;
    private Rect _frame;
    private Rect _lastArrangeBounds;
    // The space the frame was mirrored in (right to left), -1 when not mirrored: see SkUiView's.
    private double _lastMirrorSpace = -1;
    private double _opacity = 1;
    private double _translationX;
    private double _translationY;
    private double _rotation;
    private double _rotationX;
    private double _rotationY;
    private double _scale = 1;
    private double _scaleX = 1;
    private double _scaleY = 1;
    private double _anchorX = 0.5;
    private double _anchorY = 0.5;
    private bool _clipToBounds = true;
    private FlowDirection _flowDirection = FlowDirection.MatchParent;
    private SkUiRenderDirty _renderPending;
    private SkUiRenderState? _renderState;
    private ISkUiCoreNode? _parent;
    private bool _isVisible = true;
    private double _width = double.NaN;
    private double _height = double.NaN;
    private double _minimumWidth;
    private double _minimumHeight;
    private double _maximumWidth = double.PositiveInfinity;
    private double _maximumHeight = double.PositiveInfinity;
    private Thickness _margin;
    private LayoutAlignment _horizontalAlignment = LayoutAlignment.Fill;
    private LayoutAlignment _verticalAlignment = LayoutAlignment.Fill;
    private int _updateDepth;
    private bool _paintPending;
    private bool _layoutPending;
    private SkUiAnimationClock? _rootClock;
    private SkUiAnimationClock? _ownedClock;

    /// <inheritdoc />
    public ISkUiCoreNode? Parent => _parent;

    /// <inheritdoc />
    public Rect Frame => _frame;

    /// <inheritdoc />
    public Size DesiredSize => _desiredSize;

    /// <inheritdoc cref="ISkUiCoreNode.IsVisible" />
    public bool IsVisible
    {
        get => _isVisible;
        set => SetIsVisible(value);
    }

    /// <summary>Explicit width in DIPs, or <see cref="double.NaN"/> for unconstrained.</summary>
    public double Width
    {
        get => _width;
        set => SetWidth(value);
    }

    /// <summary>Explicit height in DIPs, or <see cref="double.NaN"/> for unconstrained.</summary>
    public double Height
    {
        get => _height;
        set => SetHeight(value);
    }

    /// <summary>Minimum width in DIPs.</summary>
    public double MinimumWidth
    {
        get => _minimumWidth;
        set => SetMinimumWidth(value);
    }

    /// <summary>Minimum height in DIPs.</summary>
    public double MinimumHeight
    {
        get => _minimumHeight;
        set => SetMinimumHeight(value);
    }

    /// <summary>Maximum width in DIPs.</summary>
    public double MaximumWidth
    {
        get => _maximumWidth;
        set => SetMaximumWidth(value);
    }

    /// <summary>Maximum height in DIPs.</summary>
    public double MaximumHeight
    {
        get => _maximumHeight;
        set => SetMaximumHeight(value);
    }

    /// <summary>Outer margin in DIPs applied during measure/arrange.</summary>
    public Thickness Margin
    {
        get => _margin;
        set => SetMargin(value);
    }

    /// <summary>
    /// Horizontal alignment within the arrange slot given by a parent layout, as MAUI's <c>HorizontalOptions</c> /
    /// <c>ComputeFrame</c>, in every container (a stack aligns on its cross axis). Default is <see cref="LayoutAlignment.Fill"/>;
    /// with an explicit <see cref="Width"/> or a finite <see cref="MaximumWidth"/>, Fill centers, as in MAUI.
    /// </summary>
    public LayoutAlignment HorizontalAlignment
    {
        get => _horizontalAlignment;
        set => SetHorizontalAlignment(value);
    }

    /// <summary>
    /// Vertical alignment within the arrange slot given by a parent layout, as MAUI's <c>VerticalOptions</c> /
    /// <c>ComputeFrame</c>, in every container (a stack aligns on its cross axis). Default is <see cref="LayoutAlignment.Fill"/>;
    /// with an explicit <see cref="Height"/> or a finite <see cref="MaximumHeight"/>, Fill centers, as in MAUI.
    /// </summary>
    public LayoutAlignment VerticalAlignment
    {
        get => _verticalAlignment;
        set => SetVerticalAlignment(value);
    }

    /// <summary>Raised when this node's own content must be re-recorded, and on a render root once per frame.</summary>
    public event EventHandler? PaintInvalidated;

    /// <summary>Opacity in [0, 1], applied at composite time (no re-record).</summary>
    public double Opacity { get => _opacity; set => SetOpacity(value); }

    /// <summary>Render-time horizontal translation in DIPs (no layout).</summary>
    public double TranslationX { get => _translationX; set => SetTranslationX(value); }

    /// <summary>Render-time vertical translation in DIPs (no layout).</summary>
    public double TranslationY { get => _translationY; set => SetTranslationY(value); }

    /// <summary>Render-time rotation in degrees about the anchor (<see cref="AnchorX"/>, <see cref="AnchorY"/>; the center by default).</summary>
    public double Rotation { get => _rotation; set => SetRotation(value); }

    /// <summary>
    /// Render-time turn about the horizontal axis through the anchor, in perspective, in degrees (positive: the top edge goes away),
    /// as MAUI's <c>VisualElement.RotationX</c>.
    /// </summary>
    public double RotationX { get => _rotationX; set => SetRotationX(value); }

    /// <summary>
    /// Render-time turn about the vertical axis through the anchor, in perspective, in degrees (positive: the right edge goes away),
    /// as MAUI's <c>VisualElement.RotationY</c>.
    /// </summary>
    public double RotationY { get => _rotationY; set => SetRotationY(value); }

    /// <summary>Render-time scale of both axes about the anchor; multiplies <see cref="ScaleX"/> and <see cref="ScaleY"/>, as in MAUI.</summary>
    public double Scale { get => _scale; set => SetScale(value); }

    /// <summary>Render-time horizontal scale about the anchor, applied with <see cref="Scale"/> (default 1).</summary>
    public double ScaleX { get => _scaleX; set => SetScaleX(value); }

    /// <summary>Render-time vertical scale about the anchor, applied with <see cref="Scale"/> (default 1).</summary>
    public double ScaleY { get => _scaleY; set => SetScaleY(value); }

    /// <summary>The fixed point of scale and rotation across the node's width: 0 its left edge, 1 its right edge (default 0.5).</summary>
    public double AnchorX { get => _anchorX; set => SetAnchorX(value); }

    /// <summary>The fixed point of scale and rotation down the node's height: 0 its top edge, 1 its bottom edge (default 0.5).</summary>
    public double AnchorY { get => _anchorY; set => SetAnchorY(value); }

    /// <summary>
    /// Clips own content and children to the arranged rectangle. Defaults to <c>true</c> for leaves and
    /// <c>false</c> for panels / content views, so children may overflow (shadows, press scale).
    /// </summary>
    public bool ClipToBounds { get => _clipToBounds; set => SetClipToBounds(value); }

    /// <summary>
    /// Layout direction. <see cref="Microsoft.Maui.FlowDirection.MatchParent"/> (default) inherits from the Core parent, and at
    /// the Core root from the hosting <see cref="SkUiCoreHost"/> (MAUI <c>FlowDirection</c>). Right-to-left mirrors child
    /// frames (after margins and alignment), like a native mirrored layout.
    /// </summary>
    public FlowDirection FlowDirection { get => _flowDirection; set => SetFlowDirection(value); }

    /// <summary>Sets <see cref="FlowDirection"/>.</summary>
    public SkUiCoreNode SetFlowDirection(FlowDirection value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _flowDirection, value, nameof(FlowDirection)))
            NotifyFlowDirectionChanged();
        return this;
    }

    /// <summary>Whether the node is laid out right to left (its own <c>FlowDirection</c>, or the one it inherits): Left is forward then.</summary>
    protected internal bool IsRightToLeft => InheritedDirection() == SkUiTextDirection.RightToLeft;

    /// <summary>Effective direction: explicit LTR / RTL on this node or an ancestor (or the host), else <c>Auto</c>.</summary>
    internal SkUiTextDirection InheritedDirection()
    {
        SkUiCoreNode node = this;
        while (true)
        {
            if (node._flowDirection == FlowDirection.RightToLeft) return SkUiTextDirection.RightToLeft;
            if (node._flowDirection == FlowDirection.LeftToRight) return SkUiTextDirection.LeftToRight;
            if (node._parent is SkUiCoreNode parent)
            {
                node = parent;
                continue;
            }
            if (node.HostOwner is not { } host) return SkUiTextDirection.Auto;
            var effective = ((IVisualElementController)host).EffectiveFlowDirection;
            // Mask tests, not HasFlag: HasFlag boxes the enum where the JIT does not optimize it (Debug), on a per-frame path.
            if ((effective & EffectiveFlowDirection.RightToLeft) != 0) return SkUiTextDirection.RightToLeft;
            return (effective & EffectiveFlowDirection.Explicit) != 0 ? SkUiTextDirection.LeftToRight : SkUiTextDirection.Auto;
        }
    }

    /// <summary>
    /// Adds every attached child, drawn or not, for the cascades that must reach them all (the effective enabled state and flow
    /// direction): by default the drawn ones (<see cref="AddRenderChildren"/>). A container that keeps children attached but
    /// undrawn (a tile layout's children past its row limit, its overflow tile while everything fits) adds them too, or they would
    /// come back drawn with a stale state.
    /// </summary>
    internal virtual void AddAttachedChildren(List<ISkUiRenderable> children) => AddRenderChildren(children);

    /// <summary>Re-lays out this subtree after its effective direction changed (children that inherit follow).</summary>
    internal void NotifyFlowDirectionChanged()
    {
        InvalidateMeasure();
        OnEffectiveFlowDirectionChanged();
        var children = new List<ISkUiRenderable>();
        AddAttachedChildren(children);
        foreach (var child in children)
            if (child is SkUiCoreNode { _flowDirection: FlowDirection.MatchParent } core)
                core.NotifyFlowDirectionChanged();
    }

    /// <summary>Called when the effective direction changes; layout is already invalidated.</summary>
    internal virtual void OnEffectiveFlowDirectionChanged() { }

    /// <summary>Sets <see cref="Opacity"/>.</summary>
    public SkUiCoreNode SetOpacity(double value)
    {
        value = double.IsNaN(value) ? 1 : Math.Clamp(value, 0, 1);
        if (SetProperty(ref _opacity, value, nameof(Opacity))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="TranslationX"/>.</summary>
    public SkUiCoreNode SetTranslationX(double value)
    {
        if (SetProperty(ref _translationX, value, nameof(TranslationX))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="TranslationY"/>.</summary>
    public SkUiCoreNode SetTranslationY(double value)
    {
        if (SetProperty(ref _translationY, value, nameof(TranslationY))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="Rotation"/>.</summary>
    public SkUiCoreNode SetRotation(double value)
    {
        if (SetProperty(ref _rotation, value, nameof(Rotation))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="RotationX"/>.</summary>
    public SkUiCoreNode SetRotationX(double value)
    {
        if (SetProperty(ref _rotationX, value, nameof(RotationX))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="RotationY"/>.</summary>
    public SkUiCoreNode SetRotationY(double value)
    {
        if (SetProperty(ref _rotationY, value, nameof(RotationY))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="Scale"/>.</summary>
    public SkUiCoreNode SetScale(double value)
    {
        if (SetProperty(ref _scale, value, nameof(Scale))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="ScaleX"/>.</summary>
    public SkUiCoreNode SetScaleX(double value)
    {
        if (SetProperty(ref _scaleX, value, nameof(ScaleX))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="ScaleY"/>.</summary>
    public SkUiCoreNode SetScaleY(double value)
    {
        if (SetProperty(ref _scaleY, value, nameof(ScaleY))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="AnchorX"/>.</summary>
    public SkUiCoreNode SetAnchorX(double value)
    {
        if (SetProperty(ref _anchorX, value, nameof(AnchorX))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="AnchorY"/>.</summary>
    public SkUiCoreNode SetAnchorY(double value)
    {
        if (SetProperty(ref _anchorY, value, nameof(AnchorY))) InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>Sets <see cref="ClipToBounds"/>.</summary>
    public SkUiCoreNode SetClipToBounds(bool value)
    {
        if (!SetProperty(ref _clipToBounds, value, nameof(ClipToBounds))) return this;
        InvalidateRender(SkUiRenderDirty.Props);
        // MAUI's name for it on containers: bindings to IsClippedToBounds follow.
        OnPropertyChanged(IsClippedToBoundsName);
        return this;
    }

    private const string IsClippedToBoundsName = "IsClippedToBounds";

    double ISkUiAnimationTarget.GetAnimatable(SkUiAnimatableProperty property) => property switch
    {
        SkUiAnimatableProperty.Opacity => _opacity,
        SkUiAnimatableProperty.TranslationX => _translationX,
        SkUiAnimatableProperty.TranslationY => _translationY,
        SkUiAnimatableProperty.Rotation => _rotation,
        SkUiAnimatableProperty.Scale => _scale,
        SkUiAnimatableProperty.ScaleX => _scaleX,
        SkUiAnimatableProperty.ScaleY => _scaleY,
        _ => throw new ArgumentOutOfRangeException(nameof(property))
    };

    void ISkUiAnimationTarget.SetAnimatable(SkUiAnimatableProperty property, double value)
    {
        switch (property)
        {
            case SkUiAnimatableProperty.Opacity: SetOpacity(value); break;
            case SkUiAnimatableProperty.TranslationX: SetTranslationX(value); break;
            case SkUiAnimatableProperty.TranslationY: SetTranslationY(value); break;
            case SkUiAnimatableProperty.Rotation: SetRotation(value); break;
            case SkUiAnimatableProperty.Scale: SetScale(value); break;
            case SkUiAnimatableProperty.ScaleX: SetScaleX(value); break;
            case SkUiAnimatableProperty.ScaleY: SetScaleY(value); break;
            default: throw new ArgumentOutOfRangeException(nameof(property));
        }
    }

    /// <summary>
    /// Animates <see cref="Opacity"/>, translation, <see cref="Rotation"/>, <see cref="Scale"/>, <see cref="ScaleX"/> or
    /// <see cref="ScaleY"/> on the render thread; the property is updated to the final (or last shown, if cancelled) value
    /// when it ends.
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
        // The render props hold the product of Scale and ScaleX / ScaleY, as SkUiView's do.
        var (properties, targets) = property switch
        {
            SkUiAnimatableProperty.Opacity => (new[] { SkUiRenderProperty.Opacity }, new[] { (float)Math.Clamp(to, 0, 1) }),
            SkUiAnimatableProperty.TranslationX => ([SkUiRenderProperty.TranslationX], [(float)to]),
            SkUiAnimatableProperty.TranslationY => ([SkUiRenderProperty.TranslationY], [(float)to]),
            SkUiAnimatableProperty.Rotation => ([SkUiRenderProperty.Rotation], [(float)to]),
            SkUiAnimatableProperty.ScaleX => ([SkUiRenderProperty.ScaleX], [(float)(_scale * to)]),
            SkUiAnimatableProperty.ScaleY => ([SkUiRenderProperty.ScaleY], [(float)(_scale * to)]),
            SkUiAnimatableProperty.Scale => (new[] { SkUiRenderProperty.ScaleX, SkUiRenderProperty.ScaleY },
                new[] { (float)(to * _scaleX), (float)(to * _scaleY) }),
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenRegistration registration = default;
        var tween = new SkUiRenderTween(properties, targets, TimeSpan.FromMilliseconds(Math.Max(1, length)), easing)
        {
            Finished = (animation, completed) =>
            {
                registration.Dispose();
                RenderState.ActiveAnimations?.Remove(animation);
                if (!animation.SupersededByUi && ((SkUiRenderTween)animation).LastValues is { } values)
                {
                    for (var index = 0; index < values.Length; index++)
                        RenderState.Acknowledge(properties[index], values[index]);
                    switch (property)
                    {
                        case SkUiAnimatableProperty.Opacity: SetOpacity(values[0]); break;
                        case SkUiAnimatableProperty.TranslationX: SetTranslationX(values[0]); break;
                        case SkUiAnimatableProperty.TranslationY: SetTranslationY(values[0]); break;
                        case SkUiAnimatableProperty.Rotation: SetRotation(values[0]); break;
                        // The drawn factors are products (Scale × ScaleX): a completed run ends at its target; a cancelled one
                        // divides by the other factor, unless it is 0 (sentinel: nothing to divide by), where the value stays.
                        case SkUiAnimatableProperty.ScaleX: SetScaleX(completed ? to : _scale == 0 ? _scaleX : values[0] / _scale); break;
                        case SkUiAnimatableProperty.ScaleY: SetScaleY(completed ? to : _scale == 0 ? _scaleY : values[0] / _scale); break;
                        case SkUiAnimatableProperty.Scale:
                            SetScale(completed ? to : _scaleX != 0 ? values[0] / _scaleX : _scaleY != 0 ? values[1] / _scaleY : _scale);
                            break;
                    }
                }
                // The semantics tree was built from the start values while it ran; the acknowledged end commits no frame
                // that would rebuild it (issue #103).
                SkUiSemantics.Invalidate(this);
                completion.TrySetResult(completed);
            }
        };
        SkUiRenderInvalidation.Enqueue(this, tween);
        registration = SkUiRenderAnimation.CancelOn(tween, cancellationToken);
        return completion.Task;
    }

    /// <summary>
    /// Draws <paramref name="property"/> (opacity or a translation) from <paramref name="from"/> back to the node's own value on the render
    /// thread, while the node keeps its value (layout and hit-testing see the end state from the start), as
    /// <see cref="SkUiView"/>'s: a later animation of the property, or setting it, replaces this one. Returns <c>true</c> when it ran
    /// to completion; <paramref name="finished"/> runs on the UI thread when it ends.
    /// </summary>
    internal Task<bool> AnimateFromAsync(SkUiAnimatableProperty property, double from, uint length, Easing? easing, Action<bool>? finished = null)
    {
        var (renderProperty, to) = property switch
        {
            SkUiAnimatableProperty.Opacity => (SkUiRenderProperty.Opacity, _opacity),
            SkUiAnimatableProperty.TranslationX => (SkUiRenderProperty.TranslationX, _translationX),
            SkUiAnimatableProperty.TranslationY => (SkUiRenderProperty.TranslationY, _translationY),
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tween = new SkUiRenderTween([renderProperty], [(float)to], TimeSpan.FromMilliseconds(Math.Max(1, length)), easing)
        {
            From = [(float)from],
            Finished = (animation, completed) =>
            {
                RenderState.ActiveAnimations?.Remove(animation);
                // It ends where the node's own value is: nothing to write back.
                finished?.Invoke(completed);
                completion.TrySetResult(completed);
            }
        };
        SkUiRenderInvalidation.Enqueue(this, tween);
        return completion.Task;
    }

    Task<bool> ISkUiAnimationTarget.AnimateFromAsync(SkUiAnimatableProperty property, double from, uint length, Easing? easing, Action<bool>? finished) =>
        AnimateFromAsync(property, from, length, easing, finished);

    /// <summary>Raised when measure/arrange must run again for this subtree.</summary>
    public event EventHandler? MeasureInvalidated;

    /// <summary>
    /// Shared animation clock: walks to a host-bound root clock when present; otherwise a locally owned clock.
    /// <see cref="SkUiCoreHost"/> binds its <see cref="SkUiView.AnimationClock"/> onto the Core root.
    /// </summary>
    public SkUiAnimationClock AnimationClock
    {
        get
        {
            for (SkUiCoreNode? node = this; node is not null; node = node._parent as SkUiCoreNode)
            {
                if (node._rootClock is { } root)
                    return root;
            }
            return _ownedClock ??= new SkUiAnimationClock();
        }
    }

    /// <summary>Called when the inherited animation root changes (host reparent / clock rebind).</summary>
    /// <param name="subtreeDetached">
    /// <c>true</c> when this node (or an ancestor) left a host tree and no longer inherits a host clock.
    /// </param>
    protected virtual void OnAnimationRootChanged(bool subtreeDetached = false) { }

    /// <summary>Binds the host surface clock onto a Core tree root (cleared when the host detaches content).</summary>
    internal void BindAnimationClock(SkUiAnimationClock? clock)
    {
        if (ReferenceEquals(_rootClock, clock)) return;
        _rootClock = clock;
        var detached = clock is null && !HasInheritedHostClock;
        OnAnimationRootChanged(detached);
        PropagateAnimationRootChanged(detached);
    }

    /// <summary>Whether this node or an ancestor currently holds a host-bound animation clock.</summary>
    internal bool HasInheritedHostClock
    {
        get
        {
            for (SkUiCoreNode? node = this; node is not null; node = node._parent as SkUiCoreNode)
            {
                if (node._rootClock is not null)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Width of the coordinate space children are arranged in (RTL mirroring axis); scrollers use their extent.</summary>
    internal virtual double ChildrenSpaceWidth => _frame.Width;

    /// <summary>
    /// The SkUi* view that owns this node as a Core tree root, if any: a <see cref="SkUiCoreHost"/>, or a control drawing
    /// internal Core parts (a scroll view's scroll bars).
    /// </summary>
    internal SkUiView? HostOwner
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            field?.SetHostsCoreRoot(this, hosts: false);
            field = value;
            value?.SetHostsCoreRoot(this, hosts: true);
            _treeLook.ParentChanged(this);
            RefreshIsEnabled();
            if (_skeletonState is not null || value is { MayPassSkeleton: true })
                SkUiSkeletonScope.OnParentChanged(this); // the host is its drawn parent
        }
    }

    /// <summary>
    /// The node is pinned to its parent's viewport (<see cref="Rendering.SkUiRenderProps.Pinned"/>): its frame is in the parent's
    /// local coordinates, physical (not mirrored in right-to-left layouts), and the parent's scroll offset does not move it.
    /// </summary>
    internal virtual bool IsPinned => false;

    /// <summary>Visual tree children for diagnostics tools (called by tools only; may allocate).</summary>
    internal virtual IReadOnlyList<IVisualTreeElement> VisualChildren => [];

    IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren() => VisualChildren;

    IVisualTreeElement? IVisualTreeElement.GetVisualParent() => (IVisualTreeElement?)_parent ?? HostOwner;

    /// <summary>
    /// Whether <see cref="PropagateAnimationRootChanged"/> walks this node's attached render children: for controls whose
    /// parts are attached outside the panel / content walk (rare: a list per change of the animation root).
    /// </summary>
    private protected virtual bool PropagatesThroughAttachedChildren => false;

    /// <summary>Notifies descendants that <see cref="AnimationClock"/> may have changed.</summary>
    private void PropagateAnimationRootChanged(bool subtreeDetached)
    {
        if (this is SkUiCorePanel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is SkUiCoreNode coreChild)
                {
                    coreChild.OnAnimationRootChanged(subtreeDetached);
                    coreChild.PropagateAnimationRootChanged(subtreeDetached);
                }
            }
        }
        else if (this is SkUiCoreContentView { Content: SkUiCoreNode content })
        {
            content.OnAnimationRootChanged(subtreeDetached);
            content.PropagateAnimationRootChanged(subtreeDetached);
        }
        else if (this is SkUiCoreShimmer { ShownChild: { } shown })
        {
            shown.OnAnimationRootChanged(subtreeDetached);
            shown.PropagateAnimationRootChanged(subtreeDetached);
        }
        else if (this is SkUiCoreStateContainer { ShownChild: { } state })
        {
            state.OnAnimationRootChanged(subtreeDetached);
            state.PropagateAnimationRootChanged(subtreeDetached);
        }
        else if (this is SkUiCoreExpander expander)
        {
            var (headerPart, contentPart) = expander.Parts;
            headerPart.OnAnimationRootChanged(subtreeDetached);
            headerPart.PropagateAnimationRootChanged(subtreeDetached);
            contentPart.OnAnimationRootChanged(subtreeDetached);
            contentPart.PropagateAnimationRootChanged(subtreeDetached);
        }
        else if (this is SkUiCoreVirtualStackLayout stack)
        {
            foreach (var item in stack.RealizedNodes)
            {
                item.OnAnimationRootChanged(subtreeDetached);
                item.PropagateAnimationRootChanged(subtreeDetached);
            }
        }
        else if (PropagatesThroughAttachedChildren)
        {
            // Controls built of parts attached outside the cases above (a tab view's scrollers, pane host and strip; a
            // carousel's items panel): a Core list inside them follows the scrollers it is moved under.
            var children = new List<ISkUiRenderable>();
            AddAttachedChildren(children);
            foreach (var child in children)
            {
                if (child is SkUiCoreNode part)
                {
                    part.OnAnimationRootChanged(subtreeDetached);
                    part.PropagateAnimationRootChanged(subtreeDetached);
                }
            }
        }
        // A tile layout's overflow tile is attached outside its Children (the panel walk above).
        if (this is SkUiCoreTileLayout { OverflowHost: { } overflow })
        {
            overflow.OnAnimationRootChanged(subtreeDetached);
            overflow.PropagateAnimationRootChanged(subtreeDetached);
        }
    }

    /// <summary>Whether the node is shown now: it and its Core ancestors are visible, and the drawn view hosting them is shown (read when it matters; Core nodes do not follow it).</summary>
    internal bool IsShownNow()
    {
        for (ISkUiRenderable? node = this; node is not null; node = node.RenderParent)
        {
            if (node is SkUiView view)
                return view.IsShown;
            if (node is SkUiCoreNode { IsVisible: false })
                return false;
        }
        return false;
    }

    /// <summary>
    /// Returns <c>true</c> when attaching <paramref name="child"/> under this node would create a cycle
    /// (child is this node or an ancestor of this node).
    /// </summary>
    internal bool WouldCreateParentCycle(ISkUiCoreNode child)
    {
        if (ReferenceEquals(child, this)) return true;
        for (ISkUiCoreNode? ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, child))
                return true;
        }
        return false;
    }

    /// <summary>Attaches this node under <paramref name="parent"/>; the previous parent must be cleared first.</summary>
    internal void AttachTo(ISkUiCoreNode? parent)
    {
        if (_parent is not null && parent is not null && !ReferenceEquals(_parent, parent))
            throw new InvalidOperationException("A Core node already has a parent.");
        SetProperty(ref _parent, parent, nameof(Parent));
        _treeLook.ParentChanged(this);
        RefreshIsEnabled();
        if (parent is null && _renderState is not null)
            SkUiRenderInvalidation.ResetSubtree(this);
        if (parent is null)
        {
            // No PointerOver state sticks to a detached subtree until the next hover move.
            SkUiGestureSet.CancelSubtree(this);
            SkUiHover.ClearSubtree(this);
            SkUiFocusManager.ValidateAll();
        }
        var detached = parent is null && !HasInheritedHostClock;
        OnAnimationRootChanged(detached);
        PropagateAnimationRootChanged(detached);
        // In a skeleton made from content, or out of one: before it measures (empty labels measure placeholder lines).
        if (_skeletonState is not null || parent is SkUiCoreNode { MayPassSkeleton: true })
            SkUiSkeletonScope.OnParentChanged(this);
    }

    private string? _automationId;

    /// <summary>Identifier for UI automation and diagnostics tools (like MAUI's <c>AutomationId</c>); no layout effect.</summary>
    public string? AutomationId => _automationId;

    /// <summary>Sets <see cref="AutomationId"/>.</summary>
    public SkUiCoreNode SetAutomationId(string? value)
    {
        SetProperty(ref _automationId, value, nameof(AutomationId));
        return this;
    }

    /// <summary>
    /// Any object the app wants to keep with this node (an id, a model, a cache). SkiaUi never reads or changes it. It
    /// raises no <see cref="PropertyChanged"/> and takes no part in layout, drawing or input.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>Sets <see cref="Tag"/>.</summary>
    public SkUiCoreNode SetTag(object? value)
    {
        Tag = value;
        return this;
    }

    /// <summary>Sets visibility; raises <see cref="System.ComponentModel.INotifyPropertyChanged"/> when changed.</summary>
    public SkUiCoreNode SetIsVisible(bool value)
    {
        if (!SetProperty(ref _isVisible, value, nameof(IsVisible))) return this;
        if (!value)
            SkUiFocusManager.ValidateAll();
        // A label of a fit group below may be shown or hidden now.
        SkUiTextFitGroup.VisibilityChanged();
        OnIsVisibleChanged();
        InvalidateMeasure();
        return this;
    }

    /// <summary>Called after <see cref="IsVisible"/> changes.</summary>
    protected virtual void OnIsVisibleChanged() { }

    /// <summary>Sets an explicit width (<see cref="double.NaN"/> clears it).</summary>
    public SkUiCoreNode SetWidth(double value)
    {
        if (!SetProperty(ref _width, value, nameof(Width))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets an explicit height (<see cref="double.NaN"/> clears it).</summary>
    public SkUiCoreNode SetHeight(double value)
    {
        if (!SetProperty(ref _height, value, nameof(Height))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>
    /// Whether <see cref="SetMinimumWidth"/> was called, also with 0 (as MAUI's <c>MinimumWidthRequest</c> set to 0): it then
    /// replaces a look's minimum width (Windows' check boxes and radio buttons).
    /// </summary>
    private protected bool HasMinimumWidth { get; private set; }

    /// <summary>Sets minimum width in DIPs.</summary>
    public SkUiCoreNode SetMinimumWidth(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        var wasSet = HasMinimumWidth;
        HasMinimumWidth = true;
        // The first set replaces a look's minimum, so it measures again also when the value stays (0 → 0).
        if (!SetProperty(ref _minimumWidth, value, nameof(MinimumWidth)) && wasSet) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>
    /// Whether <see cref="SetMinimumHeight"/> was called, also with 0: it then replaces a control's default minimum height
    /// (buttons, text fields and pickers have the look's).
    /// </summary>
    private protected bool HasMinimumHeight { get; private set; }

    /// <summary>Sets minimum height in DIPs.</summary>
    public virtual SkUiCoreNode SetMinimumHeight(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        var wasSet = HasMinimumHeight;
        HasMinimumHeight = true;
        // The first set replaces a control's default minimum, so it measures again also when the value stays (0 → 0).
        if (!SetProperty(ref _minimumHeight, value, nameof(MinimumHeight)) && wasSet) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets maximum width in DIPs.</summary>
    public SkUiCoreNode SetMaximumWidth(double value)
    {
        if (value < 0 || double.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!SetProperty(ref _maximumWidth, value, nameof(MaximumWidth))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets maximum height in DIPs.</summary>
    public SkUiCoreNode SetMaximumHeight(double value)
    {
        if (value < 0 || double.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!SetProperty(ref _maximumHeight, value, nameof(MaximumHeight))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets outer margin in DIPs.</summary>
    public SkUiCoreNode SetMargin(Thickness value)
    {
        if (!SetProperty(ref _margin, value, nameof(Margin))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets horizontal alignment within the parent's arrange slot.</summary>
    public SkUiCoreNode SetHorizontalAlignment(LayoutAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _horizontalAlignment, value, nameof(HorizontalAlignment))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Sets vertical alignment within the parent's arrange slot.</summary>
    public SkUiCoreNode SetVerticalAlignment(LayoutAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _verticalAlignment, value, nameof(VerticalAlignment))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <summary>Coalesces layout and paint notifications until the matching <see cref="EndUpdating"/>.</summary>
    public void StartUpdating() => _updateDepth++;

    /// <summary>Ends an update batch and propagates at most one invalidation.</summary>
    public void EndUpdating()
    {
        if (_updateDepth == 0)
            throw new InvalidOperationException("No update batch is active.");
        if (--_updateDepth == 0)
            FlushInvalidation();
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

    /// <inheritdoc />
    public void InvalidateMeasure()
    {
        _measureDirty = true;
        _arrangeDirty = true;
        _layoutPending = true;
        InvalidatePaint();
    }

    /// <summary>
    /// Measures and arranges this node again without re-recording its own content: a child's measure changed. The node's
    /// picture (background, border, chrome) depends on its frame, which re-records it when arranged at another size, and
    /// moved children are composite-time; so one label's new text re-records the label alone, not every container up to
    /// the host. Containers that draw from their children's layout opt out with <see cref="PaintsFromChildLayout"/>.
    /// </summary>
    internal void InvalidateMeasureFromChild()
    {
        if (OnChildMeasureInvalidated())
            return;
        _measureDirty = true;
        _arrangeDirty = true;
        _layoutPending = true;
        if (PaintsFromChildLayout)
            _paintPending = true;
        if (_updateDepth == 0)
            FlushInvalidation();
    }

    /// <summary>
    /// A child's measure changed. Return <c>true</c> when this node measures and arranges the child itself, right away: then neither it
    /// nor what it is in is laid out again. For a container whose own size does not depend on its children, while it gives them other
    /// content or places; any other time <c>false</c> (default), which lays the tree out before the next frame.
    /// </summary>
    protected virtual bool OnChildMeasureInvalidated() => false;

    /// <summary>
    /// Whether this node's own picture depends on its children's layout (a table's track backgrounds and separators), so a
    /// child's measure change re-records it as well (<see cref="InvalidateMeasureFromChild"/>). Default <see langword="false"/>.
    /// </summary>
    private protected virtual bool PaintsFromChildLayout => false;

    /// <inheritdoc />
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
        var layout = _layoutPending;
        var paint = _paintPending;
        var render = _renderPending;
        _layoutPending = _paintPending = false;
        _renderPending = SkUiRenderDirty.None;
        if (layout)
        {
            if (_parent is SkUiCoreNode coreParent)
                coreParent.InvalidateMeasureFromChild();
            else
                MeasureInvalidated?.Invoke(this, EventArgs.Empty);
        }
        if (paint)
        {
            render |= SkUiRenderDirty.Content;
            if (_effects is { } effects)
                effects.PaintVersion++; // the fill, and so the shadow's silhouette, may have changed
        }
        if (render != SkUiRenderDirty.None)
            SkUiRenderInvalidation.Mark(this, render);
        if (paint)
            PaintInvalidated?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public Size Measure(double widthConstraint, double heightConstraint)
    {
        var constraint = new Size(widthConstraint, heightConstraint);
        if (!_measureDirty && constraint == _lastConstraint)
            return _desiredSize;

        Size desired;
        if (!_isVisible)
        {
            desired = Size.Zero;
            _lastConstraint = constraint;
            _measureDirty = false;
            _arrangeDirty = true;
        }
        else
        {
            var width = Math.Max(0, widthConstraint - _margin.HorizontalThickness);
            var height = Math.Max(0, heightConstraint - _margin.VerticalThickness);
            if (!double.IsNaN(_width)) width = Math.Min(width, _width);
            if (!double.IsNaN(_height)) height = Math.Min(height, _height);
            width = Math.Min(width, _maximumWidth);
            height = Math.Min(height, _maximumHeight);

            using var lookScope = SkUiLookScope.Enter(this);
            ApplyLookDefaults();
            var content = MeasureContent(width, height);
            var desiredWidth = ResolveDimension(widthConstraint, _width, content.Width, _minimumWidth, _maximumWidth) + _margin.HorizontalThickness;
            var desiredHeight = ResolveDimension(heightConstraint, _height, content.Height, _minimumHeight, _maximumHeight) + _margin.VerticalThickness;
            desired = new Size(desiredWidth, desiredHeight);
            _lastConstraint = constraint;
            _measureDirty = false;
            _arrangeDirty = true;
        }

        if (_desiredSize != desired)
        {
            _desiredSize = desired;
            OnPropertyChanged(nameof(DesiredSize));
        }

        return _desiredSize;
    }

    /// <summary>Measures intrinsic content without margin, in DIPs.</summary>
    protected virtual Size MeasureContent(double widthConstraint, double heightConstraint) => Size.Zero;

    /// <summary>
    /// Re-applies the defaults this node takes from the look (buttons: padding and border width) to the properties the app
    /// did not set, under the look it measures with (its subtree's or the app's). Runs before each measure that is not cached.
    /// </summary>
    private protected virtual void ApplyLookDefaults() { }

    /// <summary>The look changed (also in place): the next <see cref="ApplyLookDefaults"/> re-applies them.</summary>
    private protected virtual void ForgetLookDefaults() { }

    /// <inheritdoc />
    public void Arrange(Rect bounds)
    {
        // RTL: the final frame is mirrored inside the parent's (or host's) coordinate space.
        var mirrored = !IsPinned && (_parent is SkUiCoreNode rtlParent ? rtlParent.IsRightToLeft : HostOwner?.IsRightToLeft == true);
        var space = !mirrored ? 0 : _parent is SkUiCoreNode parentNode ? parentNode.ChildrenSpaceWidth : HostOwner?.Width ?? 0;
        var mirrorSpace = space > 0 ? space : -1;
        // Compare against the incoming slot (not the margin-deflated frame) so clean nodes skip re-arrange; exact: cache keys.
        if (!_arrangeDirty && bounds == _lastArrangeBounds && mirrorSpace == _lastMirrorSpace)
            return;
        _lastArrangeBounds = bounds;
        _lastMirrorSpace = mirrorSpace;

        var (x, width) = AlignInSlot(bounds.X, bounds.Width, _margin.Left, _margin.HorizontalThickness, _horizontalAlignment,
            _width, _maximumWidth, _desiredSize.Width);
        var (y, height) = AlignInSlot(bounds.Y, bounds.Height, _margin.Top, _margin.VerticalThickness, _verticalAlignment,
            _height, _maximumHeight, _desiredSize.Height);
        var frame = new Rect(x, y, width, height);
        if (mirrorSpace >= 0)
            frame = new Rect(mirrorSpace - frame.Right, frame.Y, frame.Width, frame.Height);
        if (_frame != frame)
        {
            _frame = frame;
            OnPropertyChanged(nameof(Frame));
            // Offset-only changes are composite-time; the recorder re-records content only on size change.
            InvalidateRender(SkUiRenderDirty.Props);
        }
        ArrangeContent(_frame.Size);
        _arrangeDirty = false;
    }

    /// <summary>
    /// Places the node in its slot along one axis as MAUI's <c>ComputeFrame</c> does, so every Core container honors the
    /// alignment (stacks on the cross axis, content views and overlays on both): <see cref="LayoutAlignment.Fill"/> takes the
    /// slot (up to the maximum); an explicit size or a finite maximum makes Fill center; Start / Center / End place the
    /// desired size. Unlike MAUI, the frame never grows past the slot.
    /// </summary>
    private static (double Position, double Size) AlignInSlot(double start, double slot, double startMargin, double margins,
        LayoutAlignment alignment, double explicitSize, double maximum, double desired)
    {
        var available = Math.Max(0, slot - margins);
        double size;
        if (!double.IsNaN(explicitSize))
            size = Math.Min(available, explicitSize);
        else if (alignment == LayoutAlignment.Fill)
            size = Math.Min(available, maximum);
        else
            size = Math.Min(available, Math.Max(0, desired - margins));
        if (alignment == LayoutAlignment.Fill && (!double.IsNaN(explicitSize) || !double.IsInfinity(maximum)))
            alignment = LayoutAlignment.Center;
        var offset = alignment switch
        {
            LayoutAlignment.Center => (available - size) / 2,
            LayoutAlignment.End => available - size,
            _ => 0
        };
        return (start + startMargin + offset, size);
    }

    /// <summary>Arranges hosted content in this node's local coordinate system.</summary>
    protected virtual void ArrangeContent(Size size) { }

    /// <inheritdoc />
    /// <remarks>Immediate-mode paint of this subtree in local coordinates; surfaces use the retained compositor.</remarks>
    public void Paint(SKCanvas canvas) => SkUiImmediatePainter.Paint(this, canvas, applyOffset: false);

    internal SkUiRenderState RenderState => _renderState ??= new SkUiRenderState();

    SkUiRenderState ISkUiRenderable.RenderState => RenderState;

    ISkUiRenderable? ISkUiRenderable.RenderParent => (ISkUiRenderable?)(_parent as SkUiCoreNode) ?? HostOwner;

    private SkUiTreeLookCache _treeLook;

    SkUiLook? ISkUiRenderable.TreeLook => _treeLook.Get(this);

    SkUiColorScheme? ISkUiRenderable.TreeScheme => _treeLook.GetScheme(this);

    /// <summary>The theme changed; see <see cref="SkUiView.ThemeChanged"/>.</summary>
    internal void ThemeChanged(bool follows)
    {
        _treeLook.ThemeTold();
        if (follows)
            InvalidateMeasure();
    }

    private SkUiLook? _look;

    /// <summary>
    /// A look for this node and its descendants, instead of <see cref="SkUiLook.Current"/> (the nearest node that sets one wins;
    /// see <see cref="SkUiView.Look"/>).
    /// </summary>
    public SkUiLook? Look
    {
        get => _look;
        set => SetLook(value);
    }

    SkUiLook? ISkUiRenderable.LookOverride => _look;

    /// <summary>Sets <see cref="Look"/>.</summary>
    public SkUiCoreNode SetLook(SkUiLook? value)
    {
        if (!SetProperty(ref _look, value, nameof(Look))) return this;
        if (value is not null)
            SkUiLook.NoteTreeLook();
        else
            SkUiLook.TreeChanged();
        SkUiRenderInvalidation.MarkLookChanged(this);
        InvalidateMeasure();
        return this;
    }

    private SkUiColorScheme? _colorScheme;

    /// <summary>
    /// A color scheme for this node and its descendants, instead of <see cref="SkUiColorScheme.Current"/> (the nearest node or
    /// view that sets one wins; see <see cref="SkUiView.ColorScheme"/>).
    /// </summary>
    public SkUiColorScheme? ColorScheme
    {
        get => _colorScheme;
        set => SetColorScheme(value);
    }

    SkUiColorScheme? ISkUiRenderable.SchemeOverride => _colorScheme;

    /// <summary>
    /// The look this node draws with: its own <see cref="Look"/>, else its nearest drawn ancestor's, else
    /// <see cref="SkUiLook.Current"/> (see <see cref="SkUiView.EffectiveLook"/>).
    /// </summary>
    public SkUiLook EffectiveLook => SkUiLookScope.Resolve(this);

    /// <summary>
    /// The color scheme this node draws with: its own <see cref="ColorScheme"/>, else its nearest drawn ancestor's, else
    /// <see cref="SkUiColorScheme.Current"/> (see <see cref="SkUiView.EffectiveColorScheme"/>).
    /// </summary>
    public SkUiColorScheme EffectiveColorScheme => SkUiLookScope.ResolveScheme(this);

    /// <summary>
    /// Called when the look or color scheme this node draws with may have changed (see <see cref="SkUiView.OnEffectiveLookChanged"/>).
    /// </summary>
    protected virtual void OnEffectiveLookChanged() { }

    /// <summary>Sets <see cref="ColorScheme"/>.</summary>
    public SkUiCoreNode SetColorScheme(SkUiColorScheme? value)
    {
        if (!SetProperty(ref _colorScheme, value, nameof(ColorScheme))) return this;
        if (value is not null)
            SkUiColorScheme.NoteTreeScheme(value);
        else
            SkUiLook.TreeChanged();
        SkUiRenderInvalidation.MarkLookChanged(this);
        InvalidateMeasure();
        return this;
    }

    void ISkUiRenderable.GetRenderProps(ref SkUiRenderProps props)
    {
        // Drawables, shadow outlines and clips made here take the subtree's look and scheme, as recording does.
        using var lookScope = SkUiLookScope.Enter(this);
        props.X = (float)_frame.X;
        props.Y = (float)_frame.Y;
        props.Width = (float)_frame.Width;
        props.Height = (float)_frame.Height;
        props.TranslationX = (float)_translationX;
        props.TranslationY = (float)_translationY;
        props.Rotation = (float)_rotation;
        if (_rotationX != 0 || _rotationY != 0)
            SkUiViewTransform.SetTilt(ref props, _rotationX, _rotationY);
        props.ScaleX = (float)(_scale * _scaleX);
        props.ScaleY = (float)(_scale * _scaleY);
        props.AnchorX = (float)_anchorX;
        props.AnchorY = (float)_anchorY;
        props.Opacity = (float)_opacity;
        props.PressOpacity = PressOpacity;
        props.PressScale = PressScale;
        props.IsVisible = _isVisible;
        props.ClipToBounds = _clipToBounds;
        props.Pinned = IsPinned;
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
            props.AdornmentMotion = _badge.State.Motion;
        }
    }

    /// <summary>
    /// The skeleton's bones took the place of the node's own drawable (a shimmer bone or a shimmer as one bone): the node
    /// forgets it, since the compositor disposes a committed drawable once a commit replaces it; one never committed is
    /// disposed here, as no one else knows of it.
    /// </summary>
    private void ReleaseReplacedDrawable(SkUiRenderDrawable own)
    {
        ForgetOwnDrawable();
        if (!(_renderState is { HasCommitted: true } state && ReferenceEquals(state.Committed.Drawable, own)))
            own.Dispose();
    }

    /// <summary>Forgets the drawable the node commits from <see cref="OnGetRenderProps"/> (its slot), so a new one is made next time.</summary>
    private protected virtual void ForgetOwnDrawable() { }

    private SkUiSkeletonState? _skeletonState;

    /// <summary>The node's skeleton state (its <see cref="SkUiCoreShimmer.SkeletonProperty"/> value, place and bones), once it mattered.</summary>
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

    /// <summary>Whether the node is in a skeleton made from content and draws something else than itself (its bones, or nothing).</summary>
    private bool DrawsSkeletonInstead => _skeletonState is { InSkeleton: true } skeleton && !SkUiSkeletonScope.Resolve(this, skeleton).DrawsAsIs;

    /// <summary>How the node draws in a skeleton made from content when nothing is set on it (scroll bars: hidden).</summary>
    internal virtual SkUiSkeleton DefaultSkeleton => SkUiSkeleton.Default;

    /// <summary>
    /// Whether the node is a container in a skeleton made from content: its own drawing is chrome (drawn as it is in
    /// <see cref="SkUiShimmerMode.Bones"/>), its children the bones. By default, while it has children.
    /// </summary>
    internal virtual bool IsSkeletonContainer => SkUiSkeletonScope.HasRenderChildren(this);

    /// <summary>
    /// Adds the bones the node stands for while it is in a skeleton made from a shimmer's content (a shimmer without
    /// <c>SkeletonContent</c>): by default its rectangle with its corner radii. Override it in a control that draws itself
    /// (a bar per text line, a track, a few shapes), in its own coordinates (<see cref="SkUiSkeletonBuilder.Bounds"/>). It is
    /// called on the UI thread when the node enters the skeleton or its size changes, not per frame; call
    /// <see cref="InvalidatePaint"/> when something else they depend on changes (its text). Views with children
    /// are containers and are not asked: their children draw their own bones (<see cref="SkUiCoreShimmer.SkeletonProperty"/> changes that).
    /// </summary>
    protected internal virtual void AddSkeletonBones(SkUiSkeletonBuilder bones) => bones.AddShape(bones.Bounds, PressEffectCornerRadii);

    /// <summary>The node entered or left a skeleton made from content, or how it draws in it changed: it records again.</summary>
    internal virtual void OnSkeletonChanged()
    {
        _skeletonState?.Bones.Forget();
        if (_effects is { } effects)
            effects.PaintVersion++; // bones instead of glyphs: a text shadow is cast from what is drawn
        if (_renderState is { HasCommitted: true }) // else it records from scratch anyway (content built while detached)
            InvalidateRender(SkUiRenderDirty.Content | SkUiRenderDirty.Props);
    }

    /// <summary>
    /// Whether children added to the node may be in a skeleton made from content: it is in one, or it is a shimmer showing
    /// its content as one. Else a child without skeleton state skips <see cref="SkUiSkeletonScope.OnParentChanged"/> (two
    /// field reads per attach; a loaded shimmer around a recycling list adds nothing per row).
    /// </summary>
    internal bool MayPassSkeleton => _skeletonState is { InSkeleton: true } || StartsSkeleton;

    /// <summary>Whether the node is a shimmer showing its content as a skeleton.</summary>
    internal virtual bool StartsSkeleton => false;

    /// <summary>Whether the node has a measure cached (a change of what it measures must invalidate it).</summary>
    internal bool HasValidMeasure => !_measureDirty;

    /// <summary>Sets the <see cref="ClipToBounds"/> default without notifications (constructors only).</summary>
    internal void InitClipToBounds(bool value) => _clipToBounds = value;

    bool ISkUiRenderable.RecordsWhenTransparent => RecordsWhenTransparent;

    /// <inheritdoc cref="ISkUiRenderable.RecordsWhenTransparent" />
    internal virtual bool RecordsWhenTransparent => false;

    /// <summary>Lets containers add children clip / offset, spinning content, or ink overflow.</summary>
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
            SkUiLook.Current.DrawPressOverlay(canvas, new SkUiPressOverlayPaint(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height),
                PressEffectCornerRadii, _pressEffect?.Visual ?? SkUiPressVisual.None, IsEnabled: true)
            {
                PressColor = PressColorOf(_pressEffect)
            });
        if (_focusRingVisible)
            DrawFocusRing(canvas);
        if (DrawsPartFocusRing)
            DrawPartFocusRing(canvas);
    }

    void ISkUiRenderable.GetRenderChildren(List<ISkUiRenderable> children) => AddRenderChildren(children);

    /// <summary>Appends drawn children in paint order.</summary>
    internal virtual void AddRenderChildren(List<ISkUiRenderable> children) { }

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
        _badge?.State.Release();
    }

    void ISkUiRenderable.OnRenderRootDirty(bool fromDescendant)
    {
        if (fromDescendant)
            PaintInvalidated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Render transform (translation, scale, rotation and tilt about the anchor) excluding the frame offset, as drawn.</summary>
    internal SKMatrix RenderMatrix => SkUiViewTransform.Matrix(_frame.Width, _frame.Height, _anchorX, _anchorY, _translationX, _translationY, _rotation,
        _scale * _scaleX, _scale * _scaleY, _rotationX, _rotationY);

    /// <summary>Maps a point in the parent's children space into this node's local space (inverse transform).</summary>
    internal static bool TryMapFromParent(ISkUiCoreNode node, Point parentPoint, out Point local)
    {
        var point = new SKPoint((float)(parentPoint.X - node.Frame.X), (float)(parentPoint.Y - node.Frame.Y));
        if (node is SkUiCoreNode core)
        {
            var matrix = core.RenderMatrix;
            if (!matrix.IsIdentity)
            {
                if (!matrix.TryInvert(out var inverse))
                {
                    local = default;
                    return false;
                }
                point = inverse.MapPoint(point);
            }
        }
        local = new Point(point.X, point.Y);
        return true;
    }

    private Action<SKCanvas>? _paintBackground;
    private Action<SKCanvas>? _paintOverlay;
    private Paint? _background;
    private SkUiVisualEffects? _effects;
    private IShape? _clip;
    private IShadow? _shadow;
    private SkUiWeakListener<SkUiCoreNode>? _clipListener;
    private SkUiWeakListener<SkUiCoreNode>? _shadowListener;

    /// <summary>
    /// The fill behind the node (MAUI's <c>Background</c>): a solid color or a linear or radial gradient, mapped onto the
    /// node's bounds; <c>null</c> (default) draws none. Drawn by <see cref="OnPaintBackground"/> unless a
    /// <see cref="PaintBackground"/> painter is set; filled controls (labels, buttons, borders, boxes) fill their own shape
    /// with it instead of their color.
    /// </summary>
    public Paint? Background { get => _background; set => SetBackground(value); }

    /// <summary>Sets <see cref="Background"/>.</summary>
    public SkUiCoreNode SetBackground(Paint? value)
    {
        if (!SetProperty(ref _background, value, nameof(Background))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets a solid <see cref="Background"/>.</summary>
    public SkUiCoreNode SetBackground(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return _background is SolidPaint { Color: var color } && color == value ? this : SetBackground(new SolidPaint(value));
    }

    /// <summary>
    /// Clips the node's content, children and overlay to a shape (MAUI's <c>Clip</c>): a Core shape (placed in the node's
    /// bounds, as when it shapes a border), a MAUI geometry (in the node's coordinates) or any MAUI Graphics
    /// <see cref="IShape"/>; <c>null</c> (default) for none. Applied when compositing, so it never re-records the node;
    /// input still uses the rectangular bounds. Changes of the shape's properties re-clip.
    /// </summary>
    public IShape? Clip { get => _clip; set => SetClip(value); }

    /// <summary>Sets <see cref="Clip"/>.</summary>
    public SkUiCoreNode SetClip(IShape? value)
    {
        if (ReferenceEquals(_clip, value)) return this;
        _clip = value;
        // A shared shape must not keep the node alive.
        (_clipListener ??= new(this, static (node, _) =>
        {
            if (node._effects is { } effects) effects.ClipVersion++;
            node.InvalidateRender(SkUiRenderDirty.Props);
        })).Listen(value);
        (_effects ??= new()).ClipVersion++;
        OnPropertyChanged(nameof(Clip));
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>
    /// The drop shadow (MAUI's <c>Shadow</c>, FR-20): paint (solid or gradient), offset, blur radius and opacity, e.g. a
    /// <see cref="SkUiCoreShadow"/>; <c>null</c> (default) for none. A node with an opaque fill casts it from the fill's
    /// shape, any other from everything it and its children draw (text, images). Drawn outside the node's own clip, before
    /// the node, when compositing: it changes neither layout nor input, and moving, fading or transforming the node does
    /// not redraw it. A parent that clips its children clips their shadows too.
    /// </summary>
    public IShadow? Shadow { get => _shadow; set => SetShadow(value); }

    /// <summary>Sets <see cref="Shadow"/>.</summary>
    public SkUiCoreNode SetShadow(IShadow? value)
    {
        if (ReferenceEquals(_shadow, value)) return this;
        _shadow = value;
        // A mutable shadow (MAUI's Shadow) redraws when it changes; a shared one must not keep the node alive.
        (_shadowListener ??= new(this, static (node, _) =>
        {
            if (node._effects is { } effects) effects.ShadowVersion++;
            node.InvalidateRender(SkUiRenderDirty.Props);
        })).Listen(value);
        (_effects ??= new()).ShadowVersion++;
        OnPropertyChanged(nameof(Shadow));
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    SKPath? ISkUiShadowCaster.CreateShadowOutline(float width, float height) => CreateShadowOutline(width, height);

    SKPicture? ISkUiShadowCaster.CreateTextShadow(SkUiShadowStyle style, float width, float height) =>
        DrawsSkeletonInstead ? null : CreateTextShadow(style, width, height);

    /// <summary>
    /// The node's glyphs as its shadow (<see cref="ISkUiShadowCaster.CreateTextShadow"/>) when it draws nothing but plain text, else
    /// <c>null</c> (the default: the shadow is cast from what it draws).
    /// </summary>
    internal virtual SKPicture? CreateTextShadow(SkUiShadowStyle style, float width, float height) => null;

    /// <summary>
    /// The silhouette of the node's own opaque fill, which its shadow is cast from, or <c>null</c> to cast it from everything
    /// the node and its children draw. By default the rectangle of an opaque <see cref="Background"/> drawn by the default
    /// painter; controls with shaped fills return their shape.
    /// </summary>
    internal virtual SKPath? CreateShadowOutline(float width, float height) =>
        _paintBackground is null && SkUiShapePainter.IsOpaque(_background) ? RectangleOutline(width, height) : null;

    /// <summary>A rectangle of the given size as a shadow outline.</summary>
    private protected static SKPath RectangleOutline(float width, float height)
    {
        using var builder = new SKPathBuilder();
        builder.AddRect(new SKRect(0, 0, width, height));
        return builder.Detach();
    }

    /// <summary>
    /// Background paint phase when <see cref="PaintBackground"/> is unset: by default <see cref="PaintDefaultBackground"/>.
    /// Override for chrome that must stay virtual.
    /// </summary>
    protected virtual void OnPaintBackground(SKCanvas canvas) => PaintDefaultBackground(canvas);

    /// <summary>Fills the node's rectangle with <see cref="Background"/>; painters may call it before their own chrome.</summary>
    protected void PaintDefaultBackground(SKCanvas canvas) =>
        SkUiShapePainter.FillRect(canvas, new SKRect(0, 0, (float)_frame.Width, (float)_frame.Height), _background);

    /// <summary>
    /// Background-layer painter. When unset, <see cref="OnPaintBackground"/> runs (by default it fills
    /// <see cref="Background"/>). Prefer this over subclassing for chrome customization.
    /// </summary>
    public Action<SKCanvas>? PaintBackground
    {
        get => _paintBackground;
        set => SetPaintBackground(value);
    }

    /// <summary>
    /// Overlay-layer painter drawn after <see cref="OnPaintContent"/>. <c>null</c> means no overlay.
    /// </summary>
    public Action<SKCanvas>? PaintOverlay
    {
        get => _paintOverlay;
        set => SetPaintOverlay(value);
    }

    /// <summary>Sets the Background painter; <c>null</c> restores <see cref="OnPaintBackground"/>.</summary>
    public SkUiCoreNode SetPaintBackground(Action<SKCanvas>? value)
    {
        if (!SetProperty(ref _paintBackground, value, nameof(PaintBackground))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets the Overlay painter; <c>null</c> draws no overlay.</summary>
    public SkUiCoreNode SetPaintOverlay(Action<SKCanvas>? value)
    {
        if (!SetProperty(ref _paintOverlay, value, nameof(PaintOverlay))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Content paint phase (structural). Always virtual — not replaceable by a delegate.</summary>
    protected virtual void OnPaintContent(SKCanvas canvas) { }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SkUiCoreNode, SkUiPointerRouter> Routers = new();
    private SkUiGestureSet? _gestures;

    /// <summary>
    /// Delivers a pointer sample in this node's local DIPs with this node as the dispatch root (normally the
    /// <see cref="SkUiCoreHost"/> surface does this). Taps, scrolling and other gestures run through the shared gesture
    /// arena; custom input uses <see cref="AddGestureRecognizer"/> instead of overriding touch handling.
    /// </summary>
    public bool Touch(SkUiTouchEvent touch) => Routers.GetValue(this, node => new SkUiPointerRouter(node)).Dispatch(touch);

    bool ISkUiInputNode.IsHitTestVisible => _isVisible && (!_inputTransparent || !_cascadeInputTransparent);

    bool ISkUiInputNode.HitTestsSelf => !_inputTransparent;

    bool ISkUiInputNode.HitsSelfAt(Point local) => HitsSelfAt(local);

    /// <summary>Whether a pointer at <paramref name="local"/> hits the node itself (its children are hit-tested either way); default everywhere.</summary>
    internal virtual bool HitsSelfAt(Point local) => true;

    bool ISkUiInputNode.IsInputEnabled => IsInteractionEnabled;

    bool ISkUiInputNode.HitTestsChildren => HitTestsChildren;

    /// <inheritdoc cref="ISkUiInputNode.HitTestsChildren" />
    internal virtual bool HitTestsChildren => true;

    bool ISkUiInputNode.HitsOutsideBounds(Point local) => HitsOutsideBounds(local);

    /// <inheritdoc cref="ISkUiInputNode.HitsOutsideBounds" />
    internal virtual bool HitsOutsideBounds(Point local) => false;

    /// <summary>Whether a hovering pointer is over this node or one of its descendants (raises <c>PropertyChanged</c>).</summary>
    public bool IsPointerOver { get; private set; }

    void ISkUiInputNode.SetPointerOver(bool isOver)
    {
        // The router sets the whole hover chain on every move: an unchanged value does nothing (no re-record).
        if (IsPointerOver == isOver)
            return;
        IsPointerOver = isOver;
        SkUiHover.Changed(isOver);
        OnPropertyChanged(nameof(IsPointerOver));
        OnPointerOverChanged(isOver);
        if (!isOver && TracksHover)
            OnHovered(null);
    }

    void ISkUiInputNode.PointerHovered(SkUiPointerRouter router, Point position)
    {
        if (TracksHover)
            OnHovered(router.MapToNode(this, position));
    }

    /// <summary>A hovering pointer entered (<c>true</c>) or left this node or one of its descendants.</summary>
    internal virtual void OnPointerOverChanged(bool isOver) { }

    /// <summary>Whether the node follows a hovering pointer (<see cref="OnHovered"/>): only nodes that draw where it is.</summary>
    internal virtual bool TracksHover => false;

    /// <summary>A hovering pointer moved to <paramref name="position"/> (local), or left (<c>null</c>); with <see cref="TracksHover"/>.</summary>
    internal virtual void OnHovered(Point? position) { }

    void ISkUiInputNode.CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers) => CollectGestureRecognizers(recognizers);

    /// <summary>Appends this node's recognizers (built-in tap, long press, swipe, pan, pinch, custom, then intrinsic ones).</summary>
    internal virtual void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        var set = _gestures;
        if (HasTapAction || set?.WantsDoubleTap == true)
        {
            set = GestureSet;
            recognizers.Add(set.Tap ??= new SkUiTapGestureRecognizer
            {
                TapHandler = args =>
                {
                    if (HasTapAction)
                        RunTap(args);
                },
                WantsDoubleTap = () => _gestures?.WantsDoubleTap == true,
                DoubleTapHandler = args => _gestures?.RaiseDoubleTapped(args),
                PressedHandler = (pressed, position) =>
                {
                    PressPosition = position;
                    SetPressed(pressed);
                }
            });
        }
        set?.Collect(recognizers);
    }

    /// <summary>Whether the control reacts to taps without app handlers (buttons, toggles).</summary>
    internal virtual bool HasIntrinsicTap => false;

    /// <summary>Whether the node reacts to a tap: an intrinsic action, a <see cref="Tapped"/> handler or <see cref="TappedCommand"/>.</summary>
    private bool HasTapAction => HasIntrinsicTap || _gestures?.Tapped is not null || WantsTappedCommand;

    /// <summary>
    /// A tap (or keyboard / screen reader activation), in <see cref="SkUiView"/>'s order: <see cref="Tapped"/>,
    /// <see cref="TappedCommand"/>, then the control's own action.
    /// </summary>
    private void RunTap(SkUiTappedEventArgs args)
    {
        _gestures?.Tapped?.Invoke(this, args);
        if (WantsTappedCommand)
            _tappedCommand!.Execute();
        if (HasIntrinsicTap)
            OnIntrinsicTap(args);
    }

    /// <summary>Intrinsic tap action (click, toggle).</summary>
    internal virtual void OnIntrinsicTap(SkUiTappedEventArgs args) { }

    /// <summary>
    /// Whether an eligible captured pointer is currently pressed inside this node, as <see cref="SkUiView.IsPressed"/>: a node
    /// with a tap action (<see cref="Tapped"/>, <see cref="TappedCommand"/>, a button or toggle) while it is enabled. Raises
    /// <see cref="INotifyPropertyChanged.PropertyChanged"/>; own controls draw their pressed look in <see cref="OnPressedChanged"/>.
    /// </summary>
    public bool IsPressed { get; private set; }

    /// <summary>
    /// Runs when <see cref="IsPressed"/> changes (after <c>PropertyChanged</c>), as <see cref="SkUiView"/>'s: own controls update
    /// their pressed look here (invalidate paint, start a transition).
    /// </summary>
    protected virtual void OnPressedChanged() { }

    private void SetPressed(bool value)
    {
        if (IsPressed == value) return;
        IsPressed = value;
        UpdatePressEffect(value);
        UpdatePressScale(value);
        OnPropertyChanged(nameof(IsPressed));
        OnPressedChanged();
        InvalidatePaint();
    }

    /// <summary>Where the last press started, in this node's coordinates (ripple origin).</summary>
    internal Point PressPosition { get; private set; }

    private bool _showsPressEffect;
    private SkUiPressFeedback _pressFeedback;
    private Color? _pressEffectColor;
    private SkUiPressAnimator? _pressEffect;
    private double _pressedScale = -1;
    private SkUiPressAnimator? _pressScaleEffect;
    private Thickness _hitSlop;
    private double _minimumTouchTargetSize;

    /// <summary>
    /// How far past its rectangle the node is pressed (DIPs per side, default none), without changing its layout or drawing
    /// (see <see cref="SkUiView.HitSlop"/>).
    /// </summary>
    public Thickness HitSlop
    {
        get => _hitSlop;
        set => SetHitSlop(value);
    }

    /// <summary>The smallest size the node is pressed in (DIPs, default 0: its own; see <see cref="SkUiView.MinimumTouchTargetSize"/>).</summary>
    public double MinimumTouchTargetSize
    {
        get => _minimumTouchTargetSize;
        set => SetMinimumTouchTargetSize(value);
    }

    /// <summary>Sets <see cref="HitSlop"/> (sides finite and not negative).</summary>
    public SkUiCoreNode SetHitSlop(Thickness value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        var had = SkUiHitSlop.Has(_hitSlop, _minimumTouchTargetSize);
        if (!SetProperty(ref _hitSlop, value, nameof(HitSlop))) return this;
        OnHitSlopChanged(had);
        return this;
    }

    /// <summary>Sets <see cref="MinimumTouchTargetSize"/> (finite, not negative).</summary>
    public SkUiCoreNode SetMinimumTouchTargetSize(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        var had = SkUiHitSlop.Has(_hitSlop, _minimumTouchTargetSize);
        if (!SetProperty(ref _minimumTouchTargetSize, value, nameof(MinimumTouchTargetSize))) return this;
        OnHitSlopChanged(had);
        return this;
    }

    private void OnHitSlopChanged(bool had)
    {
        var has = SkUiHitSlop.Has(_hitSlop, _minimumTouchTargetSize);
        if (had || has)
            SkUiHitSlop.Track(this, has);
        SkUiSemantics.Invalidate(this);
    }

    Thickness ISkUiInputNode.HitSlop => SkUiHitSlop.Effective(_hitSlop, _minimumTouchTargetSize, _frame.Width, _frame.Height);

    /// <summary>
    /// The scale the node and its children shrink to while pressed, about the anchor, with the look's press and release
    /// transitions; -1 (default): the look's <see cref="SkUiLook.PressedScale"/> (1, none, in the built-in looks). Shown
    /// whenever the node is pressed, with or without <see cref="ShowsPressEffect"/> (see <see cref="SkUiView.PressedScale"/>).
    /// </summary>
    public double PressedScale
    {
        get => _pressedScale;
        set => SetPressedScale(value);
    }

    /// <summary>Sets <see cref="PressedScale"/> (-1, or finite and more than 0).</summary>
    public SkUiCoreNode SetPressedScale(double value)
    {
        SkUiValidate.ThrowIfNotPressedScale(value, nameof(value));
        if (!SetProperty(ref _pressedScale, value, nameof(PressedScale))) return this;
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    private double _backdropBlurRadius;
    private Color? _backdropTint;
    private Rendering.SkUiBackdropStyle? _backdropStyle; // the last committed (SkUiBackdrop.Apply reuses it)

    /// <summary>
    /// Blurs what is drawn behind the node, inside its shape, with this blur radius in DIPs; 0 (default): off
    /// (see <see cref="SkUiView.BackdropBlurRadius"/>).
    /// </summary>
    public double BackdropBlurRadius
    {
        get => _backdropBlurRadius;
        set => SetBackdropBlurRadius(value);
    }

    /// <summary>Sets <see cref="BackdropBlurRadius"/> (finite and not negative).</summary>
    public SkUiCoreNode SetBackdropBlurRadius(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (!SetProperty(ref _backdropBlurRadius, value, nameof(BackdropBlurRadius))) return this;
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>
    /// A color filled over the blur of <see cref="BackdropBlurRadius"/>, under the node's content; <c>null</c> (default): none
    /// (see <see cref="SkUiView.BackdropTint"/>).
    /// </summary>
    public Color? BackdropTint
    {
        get => _backdropTint;
        set => SetBackdropTint(value);
    }

    /// <summary>Sets <see cref="BackdropTint"/>.</summary>
    public SkUiCoreNode SetBackdropTint(Color? value)
    {
        if (!SetProperty(ref _backdropTint, value, nameof(BackdropTint))) return this;
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>The press scale this node shows: its own <see cref="PressedScale"/>, or the look's.</summary>
    private double EffectivePressedScale => _pressedScale > 0 ? _pressedScale : Math.Max(double.Epsilon, SkUiLookScope.Resolve(this).PressedScale);

    /// <summary>The press scale's factor on the node's scale (1 unless it is pressed or releasing with a scale).</summary>
    private float PressScale => _pressScaleEffect is { Pressed: > 0 } press ? SkUiPressAnimator.ScaledBy(press.Pressed, EffectivePressedScale) : 1;

    /// <summary>Starts or releases the press scale when the node's pressed state changes (none under reduced motion).</summary>
    private void UpdatePressScale(bool pressed)
    {
        // Exact: 1 is no scale.
        if (_pressScaleEffect is null && (!pressed || EffectivePressedScale == 1 || SkUiMotion.IsMotionReduced))
            return;
        (_pressScaleEffect ??= SkUiPressAnimator.Fade(this, () => InvalidateRender(SkUiRenderDirty.Props)))
            .SetPressed(pressed && !SkUiMotion.IsMotionReduced, PressPosition);
    }

    /// <summary>
    /// Draws the look's press feedback (<see cref="SkUiLook.DrawPressOverlay"/>: a dim or a ripple from the press point)
    /// over this node and its children while it is pressed, clipped to its rounded shape (a label's or border's corner
    /// radii). For composite buttons built from several nodes (e.g. a <see cref="SkUiCoreBorder"/> holding an icon and
    /// labels): the node needs a <see cref="Tapped"/> handler to be pressed. Buttons draw their own feedback.
    /// <see cref="PressFeedback"/> fades the node instead.
    /// </summary>
    public bool ShowsPressEffect
    {
        get => _showsPressEffect;
        set => SetShowsPressEffect(value);
    }

    /// <summary>Sets <see cref="ShowsPressEffect"/>.</summary>
    public SkUiCoreNode SetShowsPressEffect(bool value)
    {
        if (!SetProperty(ref _showsPressEffect, value, nameof(ShowsPressEffect))) return this;
        InvalidatePaint();
        InvalidateRender(SkUiRenderDirty.Props); // a fade in progress
        return this;
    }

    /// <summary>
    /// How <see cref="ShowsPressEffect"/> shows the press: the look's overlay (<see cref="SkUiPressFeedback.Overlay"/>, default),
    /// or <see cref="SkUiPressFeedback.Fade"/>: the node and its children fade to <see cref="SkUiLook.PressedContentOpacity"/>,
    /// which shows on dark content (an icon glyph) where the dark tint hardly does. The fade is composited: its frames
    /// re-record nothing, and it multiplies <see cref="Opacity"/> (an opacity animation and the fade do not affect each other).
    /// </summary>
    public SkUiPressFeedback PressFeedback
    {
        get => _pressFeedback;
        set => SetPressFeedback(value);
    }

    /// <summary>Sets <see cref="PressFeedback"/>.</summary>
    public SkUiCoreNode SetPressFeedback(SkUiPressFeedback value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        if (!SetProperty(ref _pressFeedback, value, nameof(PressFeedback))) return this;
        _pressEffect?.Stop(); // its frames end with it
        _pressEffect = null; // the next press animates the new feedback
        InvalidatePaint();
        InvalidateRender(SkUiRenderDirty.Props);
        return this;
    }

    /// <summary>
    /// The color of the press feedback: a button's, an image button's or a chip's own, and that of <see cref="ShowsPressEffect"/>;
    /// <c>null</c> (default): the look's. A rippling look draws the ripple in it; another one fades a tint of it in over the control with the press,
    /// in place of fading or darkening a button's fill. Its own opacity is used as it is: a button draws it behind its text, an
    /// image button or a card over the content, which an opaque color hides while pressed.
    /// <see cref="SkUiPressFeedback.Fade"/> draws nothing over the content, so it does not use it.
    /// </summary>
    public Color? PressEffectColor
    {
        get => _pressEffectColor;
        set => SetPressEffectColor(value);
    }

    /// <summary>Sets <see cref="PressEffectColor"/>.</summary>
    public SkUiCoreNode SetPressEffectColor(Color? value)
    {
        if (SetProperty(ref _pressEffectColor, value, nameof(PressEffectColor)) && ShowsPressColor)
            InvalidatePaint(); // a press that shows is drawn again
        return this;
    }

    /// <summary>The color to draw <paramref name="press"/> in, for the look; <c>null</c>: the look's own, or nothing shows.</summary>
    private protected SKColor? PressColorOf(SkUiPressAnimator? press) =>
        _pressEffectColor is { } color && press is { IsShown: true } ? ToSkColor(color) : null;

    /// <summary>Whether a press drawn in <see cref="PressEffectColor"/> shows now (also while it fades after the release).</summary>
    internal virtual bool ShowsPressColor => DrawsPressOverlay && _pressEffect is { IsShown: true };

    /// <summary>Whether the look's press overlay is drawn over the node (<see cref="ShowsPressEffect"/> without the fade).</summary>
    private bool DrawsPressOverlay => _showsPressEffect && _pressFeedback == SkUiPressFeedback.Overlay;

    /// <summary>The press fade's factor on the node's opacity (1 unless it fades on press and is pressed or releasing).</summary>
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
        _badge?.State.Invalidate();
        _measureDirty = true;
        _arrangeDirty = true;
        if (_effects is { } effects)
            effects.PaintVersion++;
        // The badge's colors, sizes and font come from the scheme and the look too.
        SkUiRenderInvalidation.Mark(this, _badge is null ? SkUiRenderDirty.Content : SkUiRenderDirty.Content | SkUiRenderDirty.Adornment);
        OnEffectiveLookChanged();
    }

    private void UpdatePressEffect(bool pressed)
    {
        if (_showsPressEffect || _pressEffect is not null)
            (_pressEffect ??= _pressFeedback == SkUiPressFeedback.Fade
                ? SkUiPressAnimator.Fade(this, () => InvalidateRender(SkUiRenderDirty.Props))
                : new SkUiPressAnimator(this)).SetPressed(pressed, PressPosition);
    }

    SkUiAnimationClock? ISkUiTransitionHost.TransitionClock => _renderState is { HasCommitted: true } ? AnimationClock : null;

    void ISkUiTransitionHost.InvalidateTransition() => InvalidatePaint();

    SkUiLook ISkUiTransitionHost.TransitionLook => SkUiLookScope.Resolve(this);

    void ISkUiGestureElement.CancelGestures() => CancelGestures();

    /// <summary>Stops this node's gestures.</summary>
    internal virtual void CancelGestures()
    {
        _gestures?.CancelAll();
        if (Routers.TryGetValue(this, out var router))
            router.CancelAll();
        SetPressed(false);
    }

    private SkUiGestureSet GestureSet => _gestures ??= new SkUiGestureSet(this);

    /// <summary>Tap (and click for buttons). Handlers make the node participate in taps.</summary>
    public event EventHandler<SkUiTappedEventArgs>? Tapped { add => GestureSet.Tapped += value; remove => GestureSet.Tapped -= value; }

    /// <summary>Double tap (single taps then wait <see cref="SkUiGestureSettings.DoubleTapTimeout"/>).</summary>
    public event EventHandler<SkUiTappedEventArgs>? DoubleTapped { add => GestureSet.DoubleTapped += value; remove => GestureSet.DoubleTapped -= value; }

    /// <summary>Long press.</summary>
    public event EventHandler<SkUiLongPressedEventArgs>? LongPressed { add => GestureSet.LongPressed += value; remove => GestureSet.LongPressed -= value; }

    /// <summary>Swipe in one of <see cref="SwipeDirections"/>.</summary>
    public event EventHandler<SkUiSwipedEventArgs>? Swiped { add => GestureSet.Swiped += value; remove => GestureSet.Swiped -= value; }

    /// <summary>Pan along <see cref="PanAxis"/>.</summary>
    public event EventHandler<SkUiPanUpdatedEventArgs>? PanUpdated { add => GestureSet.PanUpdated += value; remove => GestureSet.PanUpdated -= value; }

    /// <summary>Two-pointer pinch / rotate.</summary>
    public event EventHandler<SkUiPinchUpdatedEventArgs>? PinchUpdated { add => GestureSet.PinchUpdated += value; remove => GestureSet.PinchUpdated -= value; }

    /// <summary>Directions <see cref="Swiped"/> reacts to (default all).</summary>
    public SwipeDirection SwipeDirections => _gestures?.SwipeDirections ?? (SwipeDirection.Left | SwipeDirection.Right | SwipeDirection.Up | SwipeDirection.Down);

    /// <summary>Sets <see cref="SwipeDirections"/>.</summary>
    public SkUiCoreNode SetSwipeDirections(SwipeDirection value)
    {
        SkUiValidate.ThrowIfNotSwipeDirections(value, nameof(value));
        GestureSet.SwipeDirections = value;
        return this;
    }

    /// <summary>Axes <see cref="PanUpdated"/> reacts to (default both).</summary>
    public SkUiPanAxis PanAxis => _gestures?.PanAxis ?? SkUiPanAxis.Both;

    /// <summary>Sets <see cref="PanAxis"/>.</summary>
    public SkUiCoreNode SetPanAxis(SkUiPanAxis value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        GestureSet.PanAxis = value;
        return this;
    }

    /// <summary>Adds a custom recognizer (after the built-in ones).</summary>
    public SkUiCoreNode AddGestureRecognizer(SkUiGestureRecognizer recognizer)
    {
        ArgumentNullException.ThrowIfNull(recognizer);
        (GestureSet.Custom ??= []).Add(recognizer);
        return this;
    }

    /// <summary>Removes a custom recognizer.</summary>
    public bool RemoveGestureRecognizer(SkUiGestureRecognizer recognizer)
    {
        recognizer.Cancel();
        return _gestures?.Custom?.Remove(recognizer) == true;
    }

    /// <summary>Converts a MAUI graphics color to Skia.</summary>
    protected static SKColor ToSkColor(Color color) => new(
        (byte)(color.Red * 255), (byte)(color.Green * 255),
        (byte)(color.Blue * 255), (byte)(color.Alpha * 255));

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    // Attached values: a small array created on the first SetValue (most nodes have none, laid-out children one to
    // four). Each value sits in its own typed box, kept (and reused) even when the value returns to its default, so
    // only the first write of a property allocates and reads never do; a linear scan beats a dictionary at these sizes.
    private AttachedEntry[]? _attached;
    private int _attachedCount;

    private struct AttachedEntry
    {
        public object Property;
        public object Box;
        /// <summary>Whether the value differs from the default (<see cref="IsSet{T}"/>).</summary>
        public bool IsSet;
    }

    /// <summary>Gets an attached value (<see cref="SkUiCoreAttachedProperty{T}.DefaultValue"/> when never set).</summary>
    public T GetValue<T>(SkUiCoreAttachedProperty<T> property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var index = IndexOfAttached(property);
        return index < 0 ? property.DefaultValue : ((StrongBox<T>)_attached![index].Box).Value!;
    }

    /// <summary>
    /// Sets an attached value, raises <see cref="PropertyChanged"/> with the property's name when it changes and, for
    /// layout properties, re-measures the parent. Writing the default value is the same as <see cref="ClearValue{T}"/>.
    /// </summary>
    public SkUiCoreNode SetValue<T>(SkUiCoreAttachedProperty<T> property, T value)
    {
        ArgumentNullException.ThrowIfNull(property);
        property.Validate(value);
        var isDefault = EqualityComparer<T>.Default.Equals(property.DefaultValue, value);
        var index = IndexOfAttached(property);
        if (index >= 0)
        {
            ref var entry = ref _attached![index];
            var box = (StrongBox<T>)entry.Box;
            if (EqualityComparer<T>.Default.Equals(box.Value, value))
                return this;
            box.Value = value;
            entry.IsSet = !isDefault;
        }
        else
        {
            if (isDefault)
                return this;
            if (_attached is null || _attachedCount == _attached.Length)
                Array.Resize(ref _attached, _attachedCount == 0 ? 2 : _attachedCount * 2);
            _attached[_attachedCount++] = new AttachedEntry { Property = property, Box = new StrongBox<T>(value), IsSet = true };
        }
        OnAttachedValueChanged(property);
        return this;
    }

    /// <summary>Restores an attached value to its default.</summary>
    public SkUiCoreNode ClearValue<T>(SkUiCoreAttachedProperty<T> property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return SetValue(property, property.DefaultValue);
    }

    /// <summary>
    /// Whether the node holds a value other than the default. Writing the default (or <see cref="ClearValue{T}"/>)
    /// resets it; unlike MAUI, where writing the default still counts as set.
    /// </summary>
    public bool IsSet<T>(SkUiCoreAttachedProperty<T> property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var index = IndexOfAttached(property);
        return index >= 0 && _attached![index].IsSet;
    }

    private int IndexOfAttached(object property)
    {
        for (var index = 0; index < _attachedCount; index++)
            if (ReferenceEquals(_attached![index].Property, property))
                return index;
        return -1;
    }

    private void OnAttachedValueChanged<T>(SkUiCoreAttachedProperty<T> property)
    {
        if (ReferenceEquals(property, SkUiCoreShimmer.SkeletonProperty))
            OnSkeletonValueChanged();
        else if (ReferenceEquals(property, SkUiCoreShimmer.SkeletonLinesProperty) && _skeletonState is { InSkeleton: true })
            OnSkeletonChanged();
        OnPropertyChanged(property.Name);
        if (property.AffectsParentMeasure)
        {
            // The parent is laid out again without re-recording; this node moves or resizes (composite-time, or re-recorded when
            // arranged at another size), and marking it requests the frame the layout runs in: nothing else here re-records.
            if (_parent is SkUiCoreNode coreParent)
            {
                coreParent.InvalidateMeasureFromChild();
                InvalidateRender(SkUiRenderDirty.Props);
            }
            else
                _parent?.InvalidateMeasure();
        }
    }

    private void OnSkeletonValueChanged()
    {
        var value = IsSet(SkUiCoreShimmer.SkeletonProperty) ? GetValue(SkUiCoreShimmer.SkeletonProperty) : (SkUiSkeleton?)null;
        if (value is null && _skeletonState is null)
            return;
        (_skeletonState ??= new SkUiSkeletonState()).Value = value;
        if (!_skeletonState.InSkeleton)
            return;
        OnSkeletonChanged();
        SkUiSkeletonScope.InvalidateContent(this);
    }

    /// <summary>
    /// Updates <paramref name="field"/> when the value changes and raises <see cref="PropertyChanged"/>.
    /// Returns <c>false</c> when the value is unchanged (no notification).
    /// </summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// <see cref="SetProperty{T}"/> for a command parameter: another object that only <see cref="object.Equals(object)"/> the old
    /// one is a change (a list row replaced by a new instance with the same Id, issue #114); the same object, or an equal plain
    /// value or string, is not (<see cref="SkUiCommandParameter.IsSame"/>).
    /// </summary>
    protected bool SetParameterProperty(ref object? field, object? value, [CallerMemberName] string? propertyName = null)
    {
        if (SkUiCommandParameter.IsSame(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>Raises <see cref="PropertyChanged"/> for <paramref name="propertyName"/>.</summary>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>Raises <see cref="PropertyChanged"/> with fixed arguments (a property raised often, without allocating).</summary>
    private protected void RaisePropertyChanged(PropertyChangedEventArgs args) => PropertyChanged?.Invoke(this, args);

    private static double ResolveDimension(double constraint, double explicitSize, double content, double minimum, double maximum)
    {
        var value = !double.IsNaN(explicitSize) ? explicitSize : content;
        if (!double.IsInfinity(constraint))
            value = Math.Min(value, constraint);
        value = Math.Max(value, minimum);
        value = Math.Min(value, maximum);
        return Math.Max(0, value);
    }
}
