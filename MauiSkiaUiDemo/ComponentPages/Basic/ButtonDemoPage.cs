using MauiSkiaUi;
using AndroidButton = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Button;

namespace MauiSkiaUiDemo;

/// <summary>Side-by-side property playground for <see cref="SkUiButton"/>, including an image beside the text (P9).</summary>
public sealed class ButtonDemoPage : ComponentDemoPage
{
    private const string ToolTipEditor = "ToolTip";
    private const string NoImage = "None";
    private const string GlyphImage = "Glyph (FontImageSource)";
    private const string BadgeImage = "Badge (MauiImage)";
    private const string BotImage = "dotnet bot (scaled down)";
    private static readonly string[] ImageNames = [NoImage, GlyphImage, BadgeImage, BotImage];
    private const string DefaultDisabledFill = "None (the default rule)";
    private const string GrayDisabledFill = "Light gray";
    private const string TransparentDisabledFill = "Transparent";
    private static readonly string[] DisabledFills = [DefaultDisabledFill, GrayDisabledFill, TransparentDisabledFill];
    // ImageColor (1.21 P3, SkiaUi only; MAUI tints with the toolkit's IconTintColorBehavior), shared with the image button page.
    internal const string NoImageColor = "None (as drawn)";
    internal const string WhiteImageColor = "White";
    internal const string GoldImageColor = "Gold";
    internal static readonly string[] ImageColorNames = [NoImageColor, WhiteImageColor, GoldImageColor];
    private static readonly Button.ButtonContentLayout.ImagePosition[] Positions =
        [Button.ButtonContentLayout.ImagePosition.Left, Button.ButtonContentLayout.ImagePosition.Top,
         Button.ButtonContentLayout.ImagePosition.Right, Button.ButtonContentLayout.ImagePosition.Bottom];

    private static string ToolTipOf(BindableObject view) => ToolTipProperties.GetText(view)?.ToString() ?? string.Empty;

    private static ImageSource? CreateImage(string name) => name switch
    {
        GlyphImage => new FontImageSource { Glyph = "♥", FontFamily = DemoFonts.OpenSansRegular, Size = 22, Color = Colors.White },
        BadgeImage => ImageSource.FromFile(DemoAssets.BadgeImage),
        BotImage => ImageSource.FromFile(DemoAssets.DotnetBotImage),
        _ => null
    };

    internal static Color? ImageColorOf(string name) => name switch
    {
        WhiteImageColor => Colors.White,
        GoldImageColor => Colors.Gold,
        _ => null
    };

    internal static string ImageColorName(Color? color) =>
        color is null ? NoImageColor : color == Colors.White ? WhiteImageColor : GoldImageColor;

    private static Color? DisabledFill(string name) => name switch
    {
        GrayDisabledFill => Colors.LightGray,
        TransparentDisabledFill => Colors.Transparent,
        _ => null
    };

    private static string DisabledFillName(Color? color) =>
        color is null ? DefaultDisabledFill : color == Colors.Transparent ? TransparentDisabledFill : GrayDisabledFill;

    private static string ImageName(ImageSource? source) => source switch
    {
        FontImageSource => GlyphImage,
        FileImageSource { File: DemoAssets.BadgeImage } => BadgeImage,
        FileImageSource { File: DemoAssets.DotnetBotImage } => BotImage,
        _ => NoImage
    };

    public ButtonDemoPage() : base(nameof(SkUiButton), new SkUiButton(), new Button())
    {
        var skia = (SkUiButton)SkiaControl;
        var native = (Button)NativeControl!;
        var skiaClicks = 0;
        var nativeClicks = 0;
        var canExecute = true;
        var skiaPress = "";
        var nativePress = "";
        void Counts() => Feedback($"Clicks: {skiaClicks}{skiaPress}", $"Clicks: {nativeClicks}{nativePress}");
        skia.Pressed += (_, _) => { skiaPress = " · pressed"; Counts(); };
        skia.Released += (_, _) => { skiaPress = " · released"; Counts(); };
        native.Pressed += (_, _) => { nativePress = " · pressed"; Counts(); };
        native.Released += (_, _) => { nativePress = " · released"; Counts(); };
        var skiaCommand = new Command(() => { skiaClicks++; Counts(); }, () => canExecute);
        var nativeCommand = new Command(() => { nativeClicks++; Counts(); }, () => canExecute);
        skia.Command = skiaCommand;
        native.Command = nativeCommand;
        Text(nameof(SkUiButton.Text), "Add observation", value => { skia.Text = value; native.Text = value; }, () => skia.Text, () => native.Text);
        // Shown while a mouse or trackpad pointer rests on the button (Mac Catalyst, iPad with a pointer, Windows).
        Text(ToolTipEditor, "Adds an observation to the list", value =>
        {
            ToolTipProperties.SetText(skia, value);
            ToolTipProperties.SetText(native, value);
        }, () => ToolTipOf(skia), () => ToolTipOf(native));
        Choice(nameof(SkUiButton.LineBreakMode), [LineBreakMode.NoWrap, LineBreakMode.WordWrap, LineBreakMode.CharacterWrap, LineBreakMode.HeadTruncation, LineBreakMode.MiddleTruncation, LineBreakMode.TailTruncation],
            LineBreakMode.NoWrap, value => { skia.LineBreakMode = value; native.LineBreakMode = value; }, () => skia.LineBreakMode, () => native.LineBreakMode);
        Number(nameof(SkUiButton.FontSize), 10, 30, 16, value => { skia.FontSize = value; native.FontSize = value; }, () => skia.FontSize, () => native.FontSize);
        Number(nameof(SkUiButton.CornerRadius), 0, 30, 6, value => { skia.CornerRadius = (int)Math.Round(value); native.CornerRadius = (int)Math.Round(value); }, () => skia.CornerRadius, () => native.CornerRadius, whole: true);
        Number(nameof(SkUiButton.BorderWidth), 0, 8, 1, value => { skia.BorderWidth = value; native.BorderWidth = value; }, () => skia.BorderWidth, () => native.BorderWidth);
        ColorEditor(nameof(SkUiButton.FillColor), Accent, value => { skia.FillColor = value; native.Background = value; }, () => skia.FillColor, () => ((SolidColorBrush)native.Background).Color);
        ColorEditor(nameof(SkUiButton.BorderColor), Ink, value => { skia.BorderColor = value; native.BorderColor = value; }, () => skia.BorderColor, () => native.BorderColor);
        // White on the accent fill on both (unset, the native button would take the platform's color, not the look's).
        ColorEditor(nameof(SkUiButton.TextColor), Colors.White, value => { skia.TextColor = value; native.TextColor = value; }, () => skia.TextColor,
            () => native.TextColor);
        Choice(nameof(SkUiButton.ImageSource), ImageNames, NoImage, name => { skia.ImageSource = CreateImage(name); native.ImageSource = CreateImage(name); },
            () => ImageName(skia.ImageSource), () => ImageName(native.ImageSource));
        // SkiaUi only: the image drawn in one color (the badge and the bot become silhouettes).
        Choice(nameof(SkUiButton.ImageColor), ImageColorNames, NoImageColor, name => skia.ImageColor = ImageColorOf(name),
            () => ImageColorName(skia.ImageColor));
        var position = Button.ButtonContentLayout.ImagePosition.Left;
        var spacing = 10d;
        void Layout()
        {
            skia.ContentLayout = new Button.ButtonContentLayout(position, spacing);
            native.ContentLayout = new Button.ButtonContentLayout(position, spacing);
        }
        Choice(nameof(SkUiButton.ContentLayout), Positions, position, value => { position = value; Layout(); },
            () => skia.ContentLayout.Position, () => native.ContentLayout.Position);
        Number("ContentLayout spacing", 0, 30, 10, value => { spacing = value; Layout(); }, () => skia.ContentLayout.Spacing, () => native.ContentLayout.Spacing);
        // A disabled button draws the fill the app set; DisabledFillColor replaces it (MAUI: a Disabled visual state's Background).
        Choice(nameof(SkUiButton.DisabledFillColor), DisabledFills, DefaultDisabledFill,
            name => skia.DisabledFillColor = DisabledFill(name), () => DisabledFillName(skia.DisabledFillColor));
        // SkiaUi only: the pressed button shrinks (-1: the look's, set on the Look & colors page; MAUI's Button has none).
        PressedScaleChoice(value => skia.PressedScale = value, () => skia.PressedScale);
        // The ripple's or the tint's color (Look & colors page: Press effect); MAUI's, on Android only, is a platform-specific.
        PressColorChoice(value =>
        {
            skia.PressEffectColor = value;
            AndroidButton.SetRippleColor(native, value);
        }, () => skia.PressEffectColor);
        Toggle(nameof(Command.CanExecute), true, value => { canExecute = value; skiaCommand.ChangeCanExecute(); nativeCommand.ChangeCanExecute(); }, () => skia.Command.CanExecute(null), () => native.Command.CanExecute(null));
        OnReset(() => { skiaClicks = nativeClicks = 0; skiaPress = nativePress = ""; Counts(); });
    }
}
