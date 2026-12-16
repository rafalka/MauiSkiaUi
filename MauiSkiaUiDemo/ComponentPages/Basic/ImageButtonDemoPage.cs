using MauiSkiaUi;
using AndroidImageButton = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.ImageButton;

namespace MauiSkiaUiDemo;

/// <summary>Side-by-side property playground for <see cref="SkUiImageButton"/>.</summary>
public sealed class ImageButtonDemoPage : ComponentDemoPage
{
    private const string EarthSource = "Earth photo";
    private const string GlyphSource = "Glyph icon (FontImageSource)";
    private const string BadgeSource = "Badge icon (SVG MauiImage)";
    private const string GearSource = "Gear icon (SkUiVectorImageSource, SkiaUi only)";
    private static readonly string[] Sources = [EarthSource, GlyphSource, BadgeSource, GearSource];

    private static ImageSource? SourceOf(string name, bool native) => name switch
    {
        GlyphSource => new FontImageSource { Glyph = "♥", FontFamily = DemoFonts.OpenSansRegular, Size = 64, Color = Colors.Black },
        BadgeSource => ImageSource.FromFile(DemoAssets.BadgeImage),
        // MAUI's ImageButton cannot load the runtime vector source.
        GearSource => native ? null : new SkUiVectorImageSource { Source = DemoAssets.VectorGear },
        _ => ImageSource.FromFile(DemoAssets.EarthImage)
    };

    // Explicit preview sizes: a cached Earth photo (2048 × 2048) is measured at once when the page loads.
    public ImageButtonDemoPage() : base(nameof(SkUiImageButton), new SkUiImageButton(), new ImageButton(), widthRange: (40, 480, 220), heightRange: (40, 480, 150), height: PreviewHeight.Fixed)
    {
        var skia = (SkUiImageButton)SkiaControl;
        var native = (ImageButton)NativeControl!;
        var skiaClicks = 0;
        var nativeClicks = 0;
        var source = EarthSource;
        void Source(string name)
        {
            source = name;
            skia.Source = SourceOf(name, native: false);
            native.Source = SourceOf(name, native: true);
        }
        Source(EarthSource);
        native.BackgroundColor = Colors.Transparent;
        void Counts() => Feedback($"Clicks: {skiaClicks}", $"Clicks: {nativeClicks}");
        skia.Clicked += (_, _) => { skiaClicks++; Counts(); };
        native.Clicked += (_, _) => { nativeClicks++; Counts(); };
        // A monochrome icon shows what ImageColor is for; on the photo it draws a silhouette.
        Choice(nameof(SkUiImageButton.Source), Sources, EarthSource, Source, () => source, () => source);
        Number(nameof(SkUiImageButton.CornerRadius), 0, 30, 8, value => { skia.CornerRadius = (int)Math.Round(value); native.CornerRadius = (int)Math.Round(value); }, () => skia.CornerRadius, () => native.CornerRadius, whole: true);
        Number(nameof(SkUiImageButton.Padding), 0, 24, 0, value => { skia.Padding = new Thickness(value); native.Padding = new Thickness(value); }, () => skia.Padding.Left, () => native.Padding.Left);
        Number(nameof(SkUiImageButton.BorderWidth), 0, 8, 0, value => { skia.BorderWidth = value; native.BorderWidth = value; }, () => skia.BorderWidth, () => native.BorderWidth);
        ColorEditor(nameof(SkUiImageButton.BorderColor), Ink, value => { skia.BorderColor = value; native.BorderColor = value; }, () => skia.BorderColor, () => native.BorderColor);
        Choice(nameof(SkUiImageButton.Aspect), [Aspect.AspectFit, Aspect.AspectFill, Aspect.Fill, Aspect.Center], Aspect.AspectFit,
            value => { skia.Aspect = value; native.Aspect = value; }, () => skia.Aspect, () => native.Aspect);
        // SkiaUi only (1.21 P3): the image in one color, for monochrome icons (pick an icon Source); a photo becomes a silhouette.
        Choice(nameof(SkUiImageButton.ImageColor), ButtonDemoPage.ImageColorNames, ButtonDemoPage.NoImageColor,
            name => skia.ImageColor = ButtonDemoPage.ImageColorOf(name), () => ButtonDemoPage.ImageColorName(skia.ImageColor));
        // Over the image: an opaque color hides it while pressed. MAUI's ripple, on Android only, is under its image.
        PressColorChoice(value =>
        {
            skia.PressEffectColor = value;
            AndroidImageButton.SetRippleColor(native, value);
        }, () => skia.PressEffectColor);
        Toggle(nameof(VisualElement.IsEnabled), true, value => { skia.IsEnabled = value; native.IsEnabled = value; }, () => skia.IsEnabled, () => native.IsEnabled);
        OnReset(() => { skiaClicks = nativeClicks = 0; Counts(); });
    }
}
