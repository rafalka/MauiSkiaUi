using MauiSkiaUi;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiStackLayout"/> next to MAUI's <see cref="StackLayout"/>: the orientation switched at run time (the stack lays its
/// children out again in the other direction) and the spacing.
/// </summary>
public sealed class StackLayoutDemoPage : ComponentDemoPage
{
    public StackLayoutDemoPage() : base(nameof(SkUiStackLayout), new SkUiStackLayout(), new StackLayout())
    {
        var skia = (SkUiStackLayout)SkiaControl;
        var native = (StackLayout)NativeControl!;
        for (var index = 0; index < 3; index++)
        {
            var color = index == 0 ? Accent : index == 1 ? DemoColors.SampleA : DemoColors.SampleB;
            skia.Children.Add(new SkUiBox { Color = color, WidthRequest = 32, HeightRequest = 24 });
            native.Add(new BoxView { Color = color, WidthRequest = 32, HeightRequest = 24 });
        }
        Choice(nameof(SkUiStackLayout.Orientation), [StackOrientation.Vertical, StackOrientation.Horizontal], StackOrientation.Vertical,
            value => { skia.Orientation = value; native.Orientation = value; }, () => skia.Orientation, () => native.Orientation);
        Number(nameof(SkUiStackLayout.Spacing), 0, 24, 6, value => { skia.Spacing = value; native.Spacing = value; }, () => skia.Spacing, () => native.Spacing);
    }
}
