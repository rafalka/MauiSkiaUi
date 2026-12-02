using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// Color schemes per tree (<see cref="SkUiView.ColorScheme"/>, <see cref="SkUiCoreNode.ColorScheme"/>): a dark page holding a
/// light card and a Core card, each control taking its colors from the nearest scheme. The editors pick each part's scheme
/// (the app's clears it) and change the light scheme's accent in place, which redraws the page with it. The page scrolls in
/// the preview area, which the splitter sizes.
/// </summary>
public sealed class ColorSchemesDemoPage : ComponentDemoPage
{
    private const string Dark = "Dark";
    private const string Light = "Light";
    private const string Brand = "Brand";
    private const string AppScheme = "App's";
    private const string PageScheme = "Page scheme";
    private const string CardScheme = "Card scheme";
    private const string CoreCardScheme = "Core card scheme";
    private const string CardAccent = "Card accent";

    private static readonly string[] Schemes = [Dark, Light, Brand, AppScheme];

    private readonly SkUiColorScheme _light = Scheme(isDark: false);
    private readonly SkUiColorScheme _dark = Scheme(isDark: true);
    private readonly SkUiColorScheme _brand = new LightSkUiColorScheme { Accent = Color.FromArgb("#6750A4"), DefaultBackground = Color.FromArgb("#F3EDF7") };
    private readonly SkUiBorder _card;
    private readonly SkUiCoreBorder _coreCard;
    private string _pageScheme = Dark;
    private string _cardScheme = Light;
    private string _coreCardScheme = Brand;

    public ColorSchemesDemoPage() : base("Color schemes per tree", new SkUiScrollView(), native: null, widthRange: (280, 480, 360), fillHeight: 600)
    {
        var page = new SkUiBorder { Padding = new Thickness(16), StrokeThickness = 0 };
        ((SkUiScrollView)SkiaControl).Content = page;
        _card = new SkUiBorder { Padding = new Thickness(12), StrokeThickness = 1, CornerRadius = 12, Content = Controls("A light card") };
        _coreCard = new SkUiCoreBorder().SetCornerRadius(12).SetStrokeThickness(1).SetContent(CoreControls());
        _coreCard.SetPadding(new Thickness(12));
        page.Content = new SkUiVerticalStackLayout
        {
            Spacing = 16,
            Children = { Controls("A dark page"), _card, new SkUiCoreHost().SetContent(_coreCard) }
        };

        DocumentTypes(typeof(SkUiColorScheme), typeof(SkUiCoreNode));
        Choice(PageScheme, Schemes, Dark, value => { _pageScheme = value; Apply(); }, () => _pageScheme);
        Choice(CardScheme, Schemes, Light, value => { _cardScheme = value; Apply(); }, () => _cardScheme);
        Choice(CoreCardScheme, Schemes, Brand, value => { _coreCardScheme = value; Apply(); }, () => _coreCardScheme);
        ColorEditor(CardAccent, _light.Accent, value => _light.Accent = value, () => _light.Accent);
        OnReset(() => _light.Accent = Scheme(isDark: false).Accent);
        Apply();
    }

    /// <summary>The app look's light or dark scheme (a copy: the editors change it in place).</summary>
    private static SkUiColorScheme Scheme(bool isDark)
    {
        var scheme = isDark ? new DarkSkUiColorScheme() : (SkUiColorScheme)new LightSkUiColorScheme();
        if (SkUiLook.Current is DefaultSkUiLook look)
            scheme.CopyFrom(look.GetColorScheme(isDark));
        return scheme;
    }

    private SkUiColorScheme? Resolve(string name) => name switch
    {
        Dark => _dark,
        Light => _light,
        Brand => _brand,
        _ => null
    };

    /// <summary>Gives each part its scheme; containers paint their own backgrounds, so they take the scheme's here.</summary>
    private void Apply()
    {
        var page = Resolve(_pageScheme);
        var card = Resolve(_cardScheme);
        var coreCard = Resolve(_coreCardScheme);
        // On the scroller, so its scroll bar takes the page's scheme and its background shows below short content.
        SkiaControl.ColorScheme = page;
        _card.ColorScheme = card;
        _coreCard.SetColorScheme(coreCard);
        var pageColors = page ?? SkUiColorScheme.Current;
        SkiaControl.BackgroundColor = pageColors.DefaultBackground;
        _card.BackgroundColor = (card ?? pageColors).DefaultBackground;
        _card.Stroke = (card ?? pageColors).Muted;
        _coreCard.SetBackgroundColor((coreCard ?? pageColors).DefaultBackground).SetStroke((coreCard ?? pageColors).Muted);
    }

    private SkUiVerticalStackLayout Controls(string title) => new()
    {
        Spacing = 8,
        Children =
        {
            new SkUiLabel { Text = title, FontAttributes = FontAttributes.Bold },
            new SkUiLabel { Text = "Text, a <a href=\"https://example.com\">link</a> and buttons take the scheme's colors.", TextType = TextType.Html },
            new SkUiHorizontalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    Button("Button"),
                    new SkUiSwitch { IsToggled = true, VerticalOptions = LayoutOptions.Center },
                    new SkUiCheckBox { IsChecked = true, VerticalOptions = LayoutOptions.Center },
                    new SkUiActivityIndicator { IsRunning = true, VerticalOptions = LayoutOptions.Center },
                }
            },
            new SkUiSlider { Value = 0.4 },
            new SkUiProgressBar { Progress = 0.6 },
            new SkUiEntry { Placeholder = "An entry" },
            new SkUiSegmentedControl { SelectedIndex = 1 }.SetSegments("Day", "Week", "Month"),
        }
    };

    private SkUiButton Button(string text)
    {
        var button = new SkUiButton { Text = text };
        SkUiBadge.SetText(button, "2");
        button.Clicked += (_, _) => Feedback($"{text} tapped");
        return button;
    }

    private SkUiCoreVerticalStackLayout CoreControls()
    {
        var row = new SkUiCoreHorizontalStackLayout().SetSpacing(12);
        var button = new SkUiCoreButton();
        button.SetText("Core button");
        button.SetBadgeText("5");
        button.Clicked += (_, _) => Feedback("Core button tapped");
        row.Add(button).Add(new SkUiCoreSwitch().SetIsToggled(true)).Add(new SkUiCoreRadioButton().SetIsChecked(true));
        return new SkUiCoreVerticalStackLayout().SetSpacing(8)
            .Add(new SkUiCoreLabel().SetText("A Core card").SetFontAttributes(FontAttributes.Bold))
            .Add(row)
            .Add(new SkUiCoreSlider().SetValue(0.7))
            .Add(new SkUiCoreProgressRing().SetProgress(0.6));
    }
}
