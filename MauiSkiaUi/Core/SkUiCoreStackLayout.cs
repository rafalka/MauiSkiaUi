namespace MauiSkiaUi.Core;

/// <summary>
/// Core stack whose direction follows <see cref="Orientation"/>, as MAUI's StackLayout: vertical by default (each child gets the
/// full content width), or horizontal (each child gets the full content height); laid out again when the orientation changes.
/// The same layout as <see cref="SkUiCoreVerticalStackLayout"/> / <see cref="SkUiCoreHorizontalStackLayout"/>.
/// </summary>
public class SkUiCoreStackLayout : SkUiCorePanel
{
    private StackOrientation _orientation = StackOrientation.Vertical;
    private double _spacing;

    /// <summary>The direction children are stacked in: vertical (default) or horizontal.</summary>
    public StackOrientation Orientation { get => _orientation; set => SetOrientation(value); }

    /// <summary>Gap between children in DIPs.</summary>
    public double Spacing { get => _spacing; set => SetSpacing(value); }

    /// <summary>Sets <see cref="Orientation"/>; throws on an undefined value.</summary>
    public SkUiCoreStackLayout SetOrientation(StackOrientation value)
    {
        SkUiValidate.ThrowIfNotOrientation(value, nameof(value));
        if (SetProperty(ref _orientation, value, nameof(Orientation)))
            InvalidateMeasure();
        return this;
    }

    /// <summary>Sets the gap between children in DIPs.</summary>
    public SkUiCoreStackLayout SetSpacing(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        if (SetProperty(ref _spacing, value, nameof(Spacing)))
            InvalidateMeasure();
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.Add" />
    public new SkUiCoreStackLayout Add(ISkUiCoreNode child)
    {
        base.Add(child);
        return this;
    }

    /// <inheritdoc cref="SkUiCorePanel.SetPadding" />
    public new SkUiCoreStackLayout SetPadding(Thickness value)
    {
        base.SetPadding(value);
        return this;
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiCoreStack.Measure(Children, Padding, _spacing, _orientation == StackOrientation.Horizontal, widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) =>
        SkUiCoreStack.Arrange(Children, Padding, _spacing, _orientation == StackOrientation.Horizontal, size);
}

/// <summary>The Core stacks' layout: children one after another along the stack, each as wide (or tall) as the content across it.</summary>
internal static class SkUiCoreStack
{
    public static Size Measure(IReadOnlyList<ISkUiCoreNode> children, Thickness padding, double spacing, bool horizontal, double widthConstraint,
        double heightConstraint)
    {
        var across = horizontal
            ? Math.Max(0, heightConstraint - padding.VerticalThickness)
            : Math.Max(0, widthConstraint - padding.HorizontalThickness);
        var along = 0.0;
        var largest = 0.0;
        var visible = 0;
        foreach (var child in children)
        {
            if (!child.IsVisible) continue;
            if (horizontal)
            {
                child.Measure(double.PositiveInfinity, across);
                largest = Math.Max(largest, child.DesiredSize.Height);
                along += child.DesiredSize.Width;
            }
            else
            {
                child.Measure(across, double.PositiveInfinity);
                largest = Math.Max(largest, child.DesiredSize.Width);
                along += child.DesiredSize.Height;
            }
            visible++;
        }
        if (visible > 1)
            along += spacing * (visible - 1);
        return horizontal
            ? new Size(along + padding.HorizontalThickness, largest + padding.VerticalThickness)
            : new Size(largest + padding.HorizontalThickness, along + padding.VerticalThickness);
    }

    public static void Arrange(IReadOnlyList<ISkUiCoreNode> children, Thickness padding, double spacing, bool horizontal, Size size)
    {
        var across = horizontal
            ? Math.Max(0, size.Height - padding.VerticalThickness)
            : Math.Max(0, size.Width - padding.HorizontalThickness);
        var position = horizontal ? padding.Left : padding.Top;
        foreach (var child in children)
        {
            if (!child.IsVisible)
            {
                child.Arrange(Rect.Zero);
                continue;
            }
            if (horizontal)
            {
                var width = child.DesiredSize.Width;
                child.Arrange(new Rect(position, padding.Top, width, across));
                position += width + spacing;
            }
            else
            {
                var height = child.DesiredSize.Height;
                child.Arrange(new Rect(padding.Left, position, across, height));
                position += height + spacing;
            }
        }
    }
}
