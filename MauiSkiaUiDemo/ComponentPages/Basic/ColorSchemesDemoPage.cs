using MauiSkiaUi;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// Color schemes per tree (<see cref="SkUiView.ColorScheme"/>, <see cref="SkUiCoreNode.ColorScheme"/>): a dark page holding a
/// card that follows the app theme (<see cref="SkUiThemeColorScheme"/>) and a Core card, each control taking its colors from the
/// nearest scheme, a chart its texts, lines and series too. The editors pick each part's scheme (the app's clears it),
/// switch the app theme ("Dark app theme", while the page shows) and change the light scheme's accent in place, which redraws the page with it. Each part's pickers (and the
/// autocomplete) open their popup in its scheme, with the app's presenter or in a sheet. The page scrolls in
/// the preview area, which the splitter sizes. "Follow system theme" turns on <see cref="SkUiColorScheme.FollowSystemTheme"/>
/// and <see cref="SkUiColorScheme.UseSystemAccent"/> while the page shows, for checking both on devices.
/// </summary>
public sealed class ColorSchemesDemoPage : ComponentDemoPage
{
    private const string Dark = "Dark";
    private const string Light = "Light";
    private const string Brand = "Brand";
    private const string ThemeScheme = "Follows theme";
    private const string AppScheme = "App's";
    private const string PageScheme = "Page scheme";
    private const string CardScheme = "Card scheme";
    private const string CoreCardScheme = "Core card scheme";
    private const string CardAccent = "Card accent";
    private const string DarkTheme = "Dark app theme";
    private const string FollowSystem = "Follow system theme";
    private const string Popups = "Popups";
    private const string AppPresenter = "App's presenter";
    private const string SheetPresenter = "Sheet";

    private static readonly string[] Schemes = [Dark, Light, ThemeScheme, Brand, AppScheme];
    private static readonly string[] Cities = ["Amsterdam", "Athens", "Berlin", "Bern", "Brussels", "Copenhagen", "Dublin", "Helsinki", "Lisbon", "Ljubljana", "London", "Madrid",
        "Oslo", "Paris", "Prague", "Riga", "Rome", "Sofia", "Stockholm", "Tallinn", "Vienna", "Vilnius", "Warsaw", "Zagreb"];

    private readonly SkUiColorScheme _light = Scheme(isDark: false);
    private readonly SkUiColorScheme _dark = Scheme(isDark: true);
    private readonly SkUiColorScheme _brand = new LightSkUiColorScheme { Accent = Color.FromArgb("#6750A4"), DefaultBackground = Color.FromArgb("#F3EDF7") };
    private readonly SkUiThemeColorScheme _themed;
    private readonly SkUiBorder _card;
    private readonly SkUiCoreBorder _coreCard;
    private readonly List<SkUiPickerBase> _pickers = [];
    private readonly List<SkUiCorePickerBase> _corePickers = [];
    private bool _popupsInSheet;
    private string _pageScheme = Dark;
    private string _cardScheme = ThemeScheme;
    private string _coreCardScheme = Brand;
    private bool _followSystem; // the toggle
    private bool _darkTheme; // the toggle
    private SkUiColorScheme? _beforeFollowing; // the app's scheme while following is on, put back when it goes off

    public ColorSchemesDemoPage() : base("Color schemes per tree", new SkUiScrollView(), native: null, widthRange: (280, 480, 360), heightRange: (300, 1200, 600), height: PreviewHeight.Fill)
    {
        _themed = new SkUiThemeColorScheme(_light, _dark);
        var page = new SkUiBorder { Padding = new Thickness(16), StrokeThickness = 0 };
        ((SkUiScrollView)SkiaControl).Content = page;
        _card = new SkUiBorder { Padding = new Thickness(12), StrokeThickness = 1, CornerRadius = 12, Content = Controls("A card that follows the theme") };
        _coreCard = new SkUiCoreBorder().SetCornerRadius(12).SetStrokeThickness(1).SetContent(CoreControls());
        _coreCard.SetPadding(new Thickness(12));
        page.Content = new SkUiVerticalStackLayout
        {
            Spacing = 16,
            Children = { Controls("A dark page"), _card, new SkUiCoreHost().SetContent(_coreCard) }
        };

        DocumentTypes(typeof(SkUiColorScheme), typeof(SkUiCoreNode));
        Choice(PageScheme, Schemes, Dark, value => { _pageScheme = value; Apply(); }, () => _pageScheme);
        Choice(CardScheme, Schemes, ThemeScheme, value => { _cardScheme = value; Apply(); }, () => _cardScheme);
        Choice(CoreCardScheme, Schemes, Brand, value => { _coreCardScheme = value; Apply(); }, () => _coreCardScheme);
        Choice(Popups, [AppPresenter, SheetPresenter], AppPresenter, value => ShowPopupsInSheet(value == SheetPresenter), () => _popupsInSheet ? SheetPresenter : AppPresenter);
        ColorEditor(CardAccent, _light.Accent, value => _light.Accent = value, () => _light.Accent);
        OnReset(() => _light.Accent = Scheme(isDark: false).Accent);
        Toggle(DarkTheme, false, value =>
        {
            _darkTheme = value;
            ApplyAppTheme();
        }, () => _darkTheme);
        Toggle(FollowSystem, false, value =>
        {
            _followSystem = value;
            SetFollowing(value);
        }, () => _followSystem);
        SkUiColorScheme.CurrentChanged += OnCurrentSchemeChanged; // weak: the page needs no unsubscribe
        if (Application.Current is { } app)
            app.RequestedThemeChanged += (_, _) => Apply(); // weak too: the parts' own backgrounds
        Apply();
    }

    /// <summary>
    /// Follows the OS theme and the system accent (the demo's pages are otherwise light: <see cref="App"/> pins
    /// <see cref="Application.UserAppTheme"/>), or puts the app's theme and scheme back.
    /// </summary>
    private void SetFollowing(bool on)
    {
        if (SkUiColorScheme.FollowSystemTheme == on)
            return;
        if (on)
        {
            _beforeFollowing = SkUiColorScheme.Current;
            ApplyAppTheme(following: true);
            // The accent first, so following applies the system accent with its first scheme (one switch, not two).
            SkUiColorScheme.UseSystemAccent = true;
            SkUiColorScheme.FollowSystemTheme = true;
        }
        else
        {
            // Following off first, so dropping the accent does not apply the followed scheme once more.
            SkUiColorScheme.FollowSystemTheme = false;
            SkUiColorScheme.UseSystemAccent = false;
            ApplyAppTheme(following: false);
            if (_beforeFollowing is not null)
                SkUiColorScheme.Current = _beforeFollowing;
            _beforeFollowing = null;
        }
        ReportSchemes();
    }

    private void ApplyAppTheme() => ApplyAppTheme(SkUiColorScheme.FollowSystemTheme);

    /// <summary>Dark by the toggle, else the OS theme while following it, else the light one the demo pins.</summary>
    private void ApplyAppTheme(bool following)
    {
        if (Application.Current is { } app)
            app.UserAppTheme = _darkTheme ? AppTheme.Dark : following ? AppTheme.Unspecified : AppTheme.Light;
    }

    /// <summary>A theme or accent change replaced the app's scheme: the parts on <c>App's</c> take its backgrounds.</summary>
    private void OnCurrentSchemeChanged(object? sender, EventArgs e)
    {
        Apply();
        if (_followSystem)
            ReportSchemes();
    }

    private void ReportSchemes()
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var system = SkUiPlatformColors.GetAccent(isDark)?.ToArgbHex() ?? "none";
        Feedback(SkUiColorScheme.FollowSystemTheme
            ? $"Following: {(isDark ? "dark" : "light")} theme, accent {SkUiColorScheme.Current.Accent.ToArgbHex()} (system accent {system})"
            : $"Not following: accent {SkUiColorScheme.Current.Accent.ToArgbHex()}");
    }

    // Following is app-wide and the other pages are light: it goes off when the page goes, also under another gallery page
    // pushed on top (a scripted route), but not while a picker's list covers it (a modal popup page, a push), and comes
    // back with the page.
    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        if (args.NavigationType != NavigationType.Push || args.DestinationPage is ComponentDemoPage)
        {
            SetFollowing(false);
            if (_darkTheme && Application.Current is { } app)
                app.UserAppTheme = AppTheme.Light;
        }
        base.OnNavigatedFrom(args);
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);
        if (_followSystem)
            SetFollowing(true);
        if (_darkTheme)
            ApplyAppTheme();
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
        ThemeScheme => _themed,
        _ => null
    };

    /// <summary>Gives each part its scheme; containers paint their own backgrounds, so they take the scheme's here (read from the pair: the theme's).</summary>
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

    /// <summary>The pickers' popups open in a sheet of SkiaUi's, or with the app's presenter (the toolkit's popup).</summary>
    private void ShowPopupsInSheet(bool value)
    {
        _popupsInSheet = value;
        var presenter = value ? new SkUiSheetPopupPresenter() : null;
        foreach (var picker in _pickers)
            picker.PopupPresenter = presenter;
        foreach (var picker in _corePickers)
            picker.PopupPresenter = presenter;
    }

    /// <summary>Two pickers side by side, a searchable list and a calendar: their popups take the part's scheme.</summary>
    private SkUiGrid Pickers()
    {
        var city = new SkUiPicker { Title = "City", ItemsSource = Cities, IsSearchEnabled = true };
        var date = new SkUiDatePicker { Title = "Date", Date = DateTime.Today, PopupStyle = SkUiDatePickerPopupStyle.Calendar };
        _pickers.AddRange([city, date]);
        var grid = new SkUiGrid { ColumnSpacing = 8, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)] };
        grid.Add(city, 0, 0);
        grid.Add(date, 1, 0);
        return grid;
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
            Pickers(),
            new SkUiAutoComplete { Placeholder = "A city, with suggestions", ItemsSource = Cities },
            new SkUiSegmentedControl { SelectedIndex = 1 }.SetSegments("Day", "Week", "Month"),
            Chart(),
        }
    };

    /// <summary>A chart takes its texts, lines, tooltip and series colors from the part's scheme.</summary>
    private static SkUiChart Chart()
    {
        var chart = new SkUiChart { HeightRequest = 180, ShowsLegend = true };
        foreach (var series in ChartSeries())
            chart.AddSeries(series);
        return chart;
    }

    private static SkUiChartSeries[] ChartSeries() =>
    [
        new() { Name = "Visits", Kind = SkUiChartSeriesKind.Bar, ItemsSource = new double[] { 32, 41, 28, 52, 47, 60 } },
        new() { Name = "Orders", ItemsSource = new double[] { 12, 18, 15, 26, 22, 31 }, ShowsMarkers = true }
    ];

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
        // A bare radio button's circle fills its height: centered, it keeps the look's size instead of the row's (the button's).
        var radio = new SkUiCoreRadioButton().SetIsChecked(true);
        radio.SetVerticalAlignment(LayoutAlignment.Center);
        row.Add(button).Add(new SkUiCoreSwitch().SetIsToggled(true)).Add(radio);
        var city = new SkUiCorePicker { Title = "City", IsSearchEnabled = true }.SetItemsSource(Cities);
        var time = new SkUiCoreTimePicker { Title = "Time", UpdateMode = SkUiPickerUpdateMode.WhenFinished };
        _corePickers.AddRange([city, time]);
        var chart = new SkUiCoreChart().SetShowsLegend(true);
        foreach (var series in ChartSeries())
            chart.AddSeries(series);
        return new SkUiCoreVerticalStackLayout().SetSpacing(8)
            .Add(new SkUiCoreLabel().SetText("A Core card").SetFontAttributes(FontAttributes.Bold))
            .Add(row)
            .Add(new SkUiCoreSlider().SetValue(0.7))
            .Add(new SkUiCoreProgressRing().SetProgress(0.6))
            .Add(city)
            .Add(time)
            .Add(chart);
    }
}
