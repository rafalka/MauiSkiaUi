using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiRangeSlider"/> (1.20 R1): a price filter with two thumbs, a minimum range they keep, steps, a vertical
/// orientation and a range that drags as a whole. MAUI has no range slider; the drawn control stands alone.
/// </summary>
public sealed class RangeSliderDemoPage : ComponentDemoPage
{
    public RangeSliderDemoPage() : base(nameof(SkUiRangeSlider), CreateSample(), heightRange: (48, 320, 48))
    {
        var slider = (SkUiRangeSlider)SkiaControl;
        slider.RangeChanged += (_, args) => Feedback($"{args.NewStart:0.##} to {args.NewEnd:0.##}");
        slider.DragStarted += (_, _) => Feedback("Drag started");
        slider.DragCompleted += (_, _) => Feedback($"Drag completed: {slider.RangeStart:0.##} to {slider.RangeEnd:0.##}");
        Number(nameof(SkUiRangeSlider.Minimum), 0, 50, 0, value => slider.Minimum = value, () => slider.Minimum, whole: true);
        Number(nameof(SkUiRangeSlider.Maximum), 500, 1000, 500, value => slider.Maximum = value, () => slider.Maximum, whole: true);
        Number(nameof(SkUiRangeSlider.RangeStart), 0, 200, 100, value => slider.RangeStart = value, () => slider.RangeStart, whole: true);
        Number(nameof(SkUiRangeSlider.RangeEnd), 300, 700, 350, value => slider.RangeEnd = value, () => slider.RangeEnd, whole: true);
        Number(nameof(SkUiRangeSlider.MinimumRange), 0, 100, 50, value => slider.MinimumRange = value, () => slider.MinimumRange, whole: true);
        Number(nameof(SkUiRangeSlider.Step), 0, 10, 10, value => slider.Step = value, () => slider.Step, whole: true);
        Choice(nameof(SkUiRangeSlider.Orientation), [StackOrientation.Horizontal, StackOrientation.Vertical], StackOrientation.Horizontal,
            value => slider.Orientation = value, () => slider.Orientation);
        Toggle(nameof(SkUiRangeSlider.IsRangeDraggable), true, value => slider.IsRangeDraggable = value, () => slider.IsRangeDraggable);
        ColorEditor(nameof(SkUiRangeSlider.MinimumTrackColor), Accent, value => slider.MinimumTrackColor = value, () => slider.MinimumTrackColor);
        ColorEditor(nameof(SkUiRangeSlider.MaximumTrackColor), SkUiColors.TrackOff, value => slider.MaximumTrackColor = value, () => slider.MaximumTrackColor);
        ColorEditor(nameof(SkUiRangeSlider.ThumbColor), Accent, value => slider.ThumbColor = value, () => slider.ThumbColor);
    }

    internal static SkUiRangeSlider CreateSample() => new()
    {
        Maximum = 500, RangeStart = 100, RangeEnd = 350, MinimumRange = 50, Step = 10, IsRangeDraggable = true
    };
}
