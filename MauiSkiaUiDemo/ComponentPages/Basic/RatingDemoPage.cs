using MauiSkiaUi;
using Microsoft.Maui.Controls.Shapes;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiRating"/> (1.20 R2): stars picked by a tap or a drag, by whole items, halves or any value, read-only for a
/// shown score, and other shapes. MAUI has no rating control; the drawn control stands alone.
/// </summary>
public sealed class RatingDemoPage : ComponentDemoPage
{
    private const string StarShape = "Star (the look's)";
    private const string HeartShape = "Heart";
    private const string CircleShape = "Circle";

    public RatingDemoPage() : base(nameof(SkUiRating), CreateSample())
    {
        var rating = (SkUiRating)SkiaControl;
        rating.ValueChanged += (_, args) => Feedback($"Value {args.NewValue:0.##}");
        Number(nameof(SkUiRating.Value), 0, 10, 3.5, value => rating.Value = value, () => rating.Value);
        Number(nameof(SkUiRating.Maximum), 1, 10, 5, value => rating.Maximum = (int)value, () => rating.Maximum, whole: true);
        Choice(nameof(SkUiRating.Precision), Enum.GetValues<SkUiRatingPrecision>(), SkUiRatingPrecision.Half,
            value => rating.Precision = value, () => rating.Precision);
        Toggle(nameof(SkUiRating.IsReadOnly), false, value => rating.IsReadOnly = value, () => rating.IsReadOnly);
        Number(nameof(SkUiRating.ItemSize), 12, 64, 32, value => rating.ItemSize = value, () => rating.ItemSize, whole: true);
        Number(nameof(SkUiRating.Spacing), 0, 24, 6, value => rating.Spacing = value, () => rating.Spacing, whole: true);
        Choice(nameof(SkUiRating.Shape), [StarShape, HeartShape, CircleShape], StarShape, value => rating.Shape = value switch
        {
            HeartShape => Heart(),
            CircleShape => new EllipseGeometry(new Point(12, 12), 12, 12),
            _ => null
        }, () => rating.Shape switch
        {
            EllipseGeometry => CircleShape,
            null => StarShape,
            _ => HeartShape
        });
        ColorEditor(nameof(SkUiRating.FilledColor), Colors.Orange, value => rating.FilledColor = value, () => rating.FilledColor);
        ColorEditor(nameof(SkUiRating.EmptyColor), SkUiColors.TrackOff, value => rating.EmptyColor = value, () => rating.EmptyColor);
    }

    internal static SkUiRating CreateSample() => new()
    {
        Value = 3.5, Precision = SkUiRatingPrecision.Half, ItemSize = 32, Spacing = 6, FilledColor = Colors.Orange,
        HorizontalOptions = LayoutOptions.Start
    };

    /// <summary>A heart in a 24-unit square: the rating fits any shape into each item.</summary>
    internal static Geometry Heart()
    {
        var figure = new PathFigure { StartPoint = new Point(12, 21), IsClosed = true };
        figure.Segments.Add(new BezierSegment(new Point(5, 15), new Point(2, 12), new Point(2, 8.5)));
        figure.Segments.Add(new BezierSegment(new Point(2, 5.5), new Point(4.5, 3), new Point(7.5, 3)));
        figure.Segments.Add(new BezierSegment(new Point(9.2, 3), new Point(11, 4), new Point(12, 5.2)));
        figure.Segments.Add(new BezierSegment(new Point(13, 4), new Point(14.8, 3), new Point(16.5, 3)));
        figure.Segments.Add(new BezierSegment(new Point(19.5, 3), new Point(22, 5.5), new Point(22, 8.5)));
        figure.Segments.Add(new BezierSegment(new Point(22, 12), new Point(19, 15), new Point(12, 21)));
        return new PathGeometry { Figures = { figure } };
    }
}
