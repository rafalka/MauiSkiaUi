namespace MauiSkiaUi.Core;

/// <summary>
/// Core horizontal stack: children arranged left-to-right with optional spacing.
/// Each child gets the full content height and is placed in it by its <see cref="SkUiCoreNode.VerticalAlignment"/>, as in
/// MAUI's HorizontalStackLayout (no MAUI layout manager).
/// </summary>
public class SkUiCoreHorizontalStackLayout : SkUiCorePanel
{
    private double _spacing;

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing
    {
        get => _spacing;
        set => SetSpacing(value);
    }

    /// <summary>Sets the gap between children in DIPs.</summary>
    public SkUiCoreHorizontalStackLayout SetSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (!SetProperty(ref _spacing, value, nameof(Spacing))) return this;
        InvalidateMeasure();
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.Add" />
    public new SkUiCoreHorizontalStackLayout Add(ISkUiCoreNode child)
    {
        base.Add(child);
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.SetPadding" />
    public new SkUiCoreHorizontalStackLayout SetPadding(Thickness value)
    {
        base.SetPadding(value);
        return this;
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiCoreStack.Measure(Children, Padding, _spacing, horizontal: true, widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => SkUiCoreStack.Arrange(Children, Padding, _spacing, horizontal: true, size);
}
