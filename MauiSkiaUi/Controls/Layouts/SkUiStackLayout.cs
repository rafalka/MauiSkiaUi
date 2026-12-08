using Microsoft.Maui.Layouts;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn stack whose direction follows <see cref="Orientation"/>, as MAUI's <see cref="StackLayout"/>: vertical by default, laid
/// out by MAUI's <see cref="VerticalStackLayoutManager"/> or <see cref="HorizontalStackLayoutManager"/>, and laid out again when the
/// orientation changes. Where the direction never changes, <see cref="SkUiVerticalStackLayout"/> / <see cref="SkUiHorizontalStackLayout"/>
/// say so in the markup.
/// </summary>
public class SkUiStackLayout : SkUiLayout, IStackLayout
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiStackLayout);

    private ILayoutManager? _manager;
    private StackOrientation _orientation = StackOrientation.Vertical;
    private double _spacing;

    /// <summary>Bindable <see cref="Orientation"/>.</summary>
    public static readonly BindableProperty OrientationProperty = BindableProperty.Create(nameof(Orientation), typeof(StackOrientation), BindableDeclaringType,
        StackOrientation.Vertical, validateValue: SkUiValidate.Orientation,
        propertyChanged: (view, _, value) => ((SkUiStackLayout)view).OnOrientationChanged((StackOrientation)value));

    /// <summary>Bindable gap between children in DIPs.</summary>
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiStackLayout)view).OnSpacingChanged((double)value));

    /// <summary>The direction children are stacked in: <see cref="StackOrientation.Vertical"/> (default, top to bottom) or horizontal (in the flow direction).</summary>
    public StackOrientation Orientation { get => (StackOrientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>Sets <see cref="Orientation"/>; throws on an undefined value.</summary>
    public SkUiStackLayout SetOrientation(StackOrientation value)
    {
        SkUiValidate.ThrowIfNotOrientation(value, nameof(value));
        Orientation = value;
        return this;
    }

    /// <summary>Sets spacing (same as the property setter).</summary>
    public SkUiStackLayout SetSpacing(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); Spacing = value; return this; }

    private void OnOrientationChanged(StackOrientation value)
    {
        _orientation = value;
        _manager = null;
        InvalidateMeasureOverride();
    }

    private void OnSpacingChanged(double value) { _spacing = value; InvalidateMeasureOverride(); }

    // Made on first use, not in the constructor: an implicit style can set the orientation before the constructor body runs.
    private ILayoutManager Manager => _manager ??= _orientation == StackOrientation.Horizontal
        ? new HorizontalStackLayoutManager(this)
        : new VerticalStackLayoutManager(this);

    double IStackLayout.Spacing => _spacing;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Manager.Measure(widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => Manager.ArrangeChildren(new Rect(Point.Zero, size));
}
