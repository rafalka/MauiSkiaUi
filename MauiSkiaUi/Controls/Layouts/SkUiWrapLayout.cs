using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn wrap layout: children flow left to right and wrap onto a new row when the next one does not fit
/// (chips, tags, filter rows). <see cref="Spacing"/> separates items in a row, <see cref="RowSpacing"/> separates
/// rows; each child aligns vertically inside its row. Same engine as <see cref="Core.SkUiCoreWrapLayout"/>.
/// </summary>
public class SkUiWrapLayout : SkUiLayout
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiWrapLayout);

    private double _spacing;
    private double _rowSpacing;
    private SkUiWrapState _state;

    /// <summary>Bindable gap between items in a row, in DIPs.</summary>
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiWrapLayout)view).OnSpacingChanged((double)value));
    /// <summary>Bindable gap between rows, in DIPs.</summary>
    public static readonly BindableProperty RowSpacingProperty = BindableProperty.Create(nameof(RowSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiWrapLayout)view).OnRowSpacingChanged((double)value));

    /// <summary>Gap between items in a row, in DIPs.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    /// <summary>Gap between rows, in DIPs.</summary>
    public double RowSpacing { get => (double)GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }

    /// <summary>Sets <see cref="Spacing"/> (same as the property setter).</summary>
    public SkUiWrapLayout SetSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); Spacing = value; return this; }
    private void OnSpacingChanged(double value) { _spacing = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="RowSpacing"/> (same as the property setter).</summary>
    public SkUiWrapLayout SetRowSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); RowSpacing = value; return this; }
    private void OnRowSpacingChanged(double value) { _rowSpacing = value; InvalidateMeasureOverride(); }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var children = new SkUiViewChildren(Children);
        return SkUiWrapEngine.Measure(ref children, ref _state, widthConstraint, EffectivePadding, _spacing, _rowSpacing);
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        var children = new SkUiViewChildren(Children);
        SkUiWrapEngine.Arrange(ref children, ref _state, size, EffectivePadding, _spacing, _rowSpacing);
    }
}
