using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// Base of the drawn shrink stacks (<see cref="SkUiHorizontalShrinkLayout"/>, <see cref="SkUiVerticalShrinkLayout"/>):
/// a stack that fits its main axis. Without overflow it is a plain stack that takes only the space its children need.
/// When the children overflow, children with an attached <see cref="ShrinkProperty"/> factor give up space (a label
/// then truncates or wraps); see <see cref="SkUiShrinkFactor"/>. Other children keep their size. Same engine as the
/// Core shrink layouts.
/// </summary>
public abstract class SkUiShrinkLayout : SkUiLayout
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiShrinkLayout);

    private readonly bool _vertical;
    private double _spacing;
    private SkUiShrinkState _state;

    /// <summary>Bindable gap between children in DIPs.</summary>
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiShrinkLayout)view).OnSpacingChanged((double)value));

    /// <summary>
    /// Attached: how a child gives up space when the children do not fit (<c>sk:SkUiShrinkLayout.Shrink="Auto"</c>,
    /// <c>"2"</c>); default <see cref="SkUiShrinkFactor.None"/>.
    /// </summary>
    public static readonly BindableProperty ShrinkProperty = BindableProperty.CreateAttached("Shrink", typeof(SkUiShrinkFactor), BindableDeclaringType, SkUiShrinkFactor.None);

    /// <summary>Gets a child's shrink factor.</summary>
    public static SkUiShrinkFactor GetShrink(BindableObject view) => (SkUiShrinkFactor)view.GetValue(ShrinkProperty);
    /// <summary>Sets a child's shrink factor.</summary>
    public static void SetShrink(BindableObject view, SkUiShrinkFactor value) => view.SetValue(ShrinkProperty, value);

    private protected SkUiShrinkLayout(bool vertical)
    {
        _vertical = vertical;
    }

    // Unlike other layouts, clip: children stuck at their minimum size can still overflow (as the Core layout).
    private protected override bool DefaultClipToBounds => true;

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>Sets <see cref="Spacing"/> (same as the property setter).</summary>
    public SkUiShrinkLayout SetSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); Spacing = value; return this; }
    private void OnSpacingChanged(double value) { _spacing = value; InvalidateMeasureOverride(); }

    /// <inheritdoc />
    protected override bool AffectsChildLayout(string? propertyName) => propertyName == ShrinkProperty.PropertyName;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var children = new SkUiViewChildren(Children);
        var factors = new AttachedShrinkFactors(Children);
        return SkUiShrinkEngine.Measure(ref children, ref factors, ref _state, _vertical, widthConstraint, heightConstraint, EffectivePadding, _spacing);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        var children = new SkUiViewChildren(Children);
        var factors = new AttachedShrinkFactors(Children);
        SkUiShrinkEngine.Arrange(ref children, ref factors, ref _state, _vertical, size, EffectivePadding, _spacing);
    }

    /// <summary>Reads each child's attached <see cref="ShrinkProperty"/>.</summary>
    private readonly struct AttachedShrinkFactors(IList<ISkUiView> children) : ISkUiShrinkFactors
    {
        public SkUiShrinkFactor Shrink(int index) => GetShrink((BindableObject)children[index]);
    }
}

/// <summary>A drawn horizontal shrink stack: children with a <c>SkUiShrinkLayout.Shrink</c> factor narrow to fit the width.</summary>
public class SkUiHorizontalShrinkLayout : SkUiShrinkLayout
{
    /// <summary>Creates a horizontal shrink stack.</summary>
    public SkUiHorizontalShrinkLayout() : base(vertical: false) { }
}

/// <summary>A drawn vertical shrink stack: children with a <c>SkUiShrinkLayout.Shrink</c> factor shorten to fit the height.</summary>
public class SkUiVerticalShrinkLayout : SkUiShrinkLayout
{
    /// <summary>Creates a vertical shrink stack.</summary>
    public SkUiVerticalShrinkLayout() : base(vertical: true) { }
}
