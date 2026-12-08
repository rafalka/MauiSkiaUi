using Microsoft.Maui.Layouts;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>A drawn vertical stack using MAUI's <see cref="VerticalStackLayoutManager"/>.</summary>
public class SkUiVerticalStackLayout : SkUiLayout, IStackLayout
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiVerticalStackLayout);

    private readonly VerticalStackLayoutManager _manager;
    private double _spacing = 0;

    /// <summary>Bindable gap between children in DIPs.</summary>
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiVerticalStackLayout)view).OnSpacingChanged((double)value));

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>Sets spacing (same as the property setter).</summary>
    public SkUiVerticalStackLayout SetSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); Spacing = value; return this; }
    private void OnSpacingChanged(double value) { _spacing = value; InvalidateMeasureOverride(); }

    /// <summary>Creates a stack with MAUI layout management.</summary>
    public SkUiVerticalStackLayout() => _manager = new VerticalStackLayoutManager(this);

    double IStackLayout.Spacing => _spacing;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => _manager.Measure(widthConstraint, heightConstraint);
    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => _manager.ArrangeChildren(new Rect(Point.Zero, size));
}
