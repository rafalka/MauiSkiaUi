using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiCoreRangeSlider"/> and <see cref="SkUiCoreRating"/> (1.20 R1, R2): the range slider and the rating on Core
/// nodes, with the same rules, input, keys and drawing as the SkUi controls.
/// </summary>
public sealed class CoreRangeSliderDemoPage : ComponentDemoPage
{
    public CoreRangeSliderDemoPage() : base(nameof(SkUiCoreRangeSlider), CreateSample(out var slider, out var rating, out var label))
    {
        void Show() => label.SetText($"{slider.RangeStart:0.##} to {slider.RangeEnd:0.##} · {rating.Value:0.#} stars");
        slider.RangeChanged += (_, _) => Show();
        rating.ValueChanged += (_, _) => Show();
        Show();
        Number(nameof(SkUiCoreRangeSlider.MinimumRange), 0, 50, 20, value => slider.SetMinimumRange(value), () => slider.MinimumRange, whole: true);
        Number(nameof(SkUiCoreRangeSlider.Step), 0, 25, 5, value => slider.SetStep(value), () => slider.Step, whole: true);
        Toggle(nameof(SkUiCoreRangeSlider.IsRangeDraggable), false, value => slider.SetIsRangeDraggable(value), () => slider.IsRangeDraggable);
        Choice("Rating: precision", Enum.GetValues<SkUiRatingPrecision>(), SkUiRatingPrecision.Full,
            value => rating.SetPrecision(value), () => rating.Precision);
        Toggle("Rating: read-only", false, value => rating.SetIsReadOnly(value), () => rating.IsReadOnly);
    }

    internal static SkUiCoreHost CreateSample(out SkUiCoreRangeSlider slider, out SkUiCoreRating rating, out SkUiCoreLabel label)
    {
        slider = new SkUiCoreRangeSlider().SetMaximum(100).SetRangeStart(20).SetRangeEnd(70).SetMinimumRange(20).SetStep(5);
        rating = new SkUiCoreRating().SetValue(4);
        rating.SetHorizontalAlignment(LayoutAlignment.Start);
        label = new SkUiCoreLabel().SetFontSize(14);
        var stack = new SkUiCoreVerticalStackLayout().SetSpacing(16);
        stack.Add(slider);
        stack.Add(rating);
        stack.Add(label);
        return new SkUiCoreHost().SetContent(stack);
    }
}
