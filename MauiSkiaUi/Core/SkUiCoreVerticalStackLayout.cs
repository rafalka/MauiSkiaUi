namespace MauiSkiaUi.Core;

/// <summary>
/// Core vertical stack: children arranged top-to-bottom with optional spacing.
/// Each child gets the full content width and is placed in it by its <see cref="SkUiCoreNode.HorizontalAlignment"/>, as in
/// MAUI's VerticalStackLayout (no MAUI layout manager).
/// </summary>
public class SkUiCoreVerticalStackLayout : SkUiCorePanel
{
    private double _spacing;

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing
    {
        get => _spacing;
        set => SetSpacing(value);
    }

    /// <summary>Sets the gap between children in DIPs.</summary>
    public SkUiCoreVerticalStackLayout SetSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (!SetProperty(ref _spacing, value, nameof(Spacing))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.Add" />
    public new SkUiCoreVerticalStackLayout Add(ISkUiCoreNode child)
    {
        base.Add(child);
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.SetPadding" />
    public new SkUiCoreVerticalStackLayout SetPadding(Thickness value)
    {
        base.SetPadding(value);
        return this;
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiCoreStack.Measure(Children, Padding, _spacing, horizontal: false, widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => SkUiCoreStack.Arrange(Children, Padding, _spacing, horizontal: false, size);
}
