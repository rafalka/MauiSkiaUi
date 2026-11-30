using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// Live playground for FR-18 control look, FR-19 color scheme and FR-26 transitions: swap light/dark/brand accents,
/// alternate look packs, press effect and transition speed, and edit per-control default sizes. Changes
/// <see cref="SkUiLook.Current"/>, <see cref="SkUiColorScheme.Current"/> and <see cref="SkUiMotion.ReduceMotion"/> for the
/// whole app until Reset; the selection is kept across visits (<see cref="Settings"/>).
/// </summary>
public sealed class LookAndColorSchemePage : ContentPage
{
    private readonly SkUiLabel _status;
    private readonly SkUiPicker _schemePicker;
    private readonly SkUiPicker _lookPicker;
    private readonly SkUiPicker _accentPicker;
    private readonly SkUiPicker _pressPicker;
    private readonly SkUiPicker _indicatorPicker;
    private readonly SkUiPicker _platformLookPicker;
    private readonly SkUiPicker _pickerFieldPicker;
    private readonly SkUiPicker _popupPlacementPicker;

    /// <summary>The placements the look can default to (not <see cref="SkUiPopupPlacement.Absolute"/>, which needs a picker's rectangle).</summary>
    private static readonly SkUiPopupPlacement[] PopupPlacements =
        [SkUiPopupPlacement.Default, SkUiPopupPlacement.Anchored, SkUiPopupPlacement.Window, SkUiPopupPlacement.BottomPane];
    private readonly SkUiPicker _motionPicker;
    private readonly SkUiGrid _sizeGrid;
    /// <summary>The page's selections, shared by every visit (the look they produce stays current app-wide).</summary>
    private static class Settings
    {
        public static readonly DemoConfigurableLook Look = new();
        public static int Scheme;
        public static int Accent;
        public static int Pack;
        public static int Press;
        public static int Indicator;
        public static int PlatformLook;
        public static int PickerField;
        public static int PopupPlacement;
        public static int Motion;
    }

    private readonly DemoConfigurableLook _look = Settings.Look;
    private readonly List<SizeRow> _sizeRows = [];
    private bool? _widePreviews;

    /// <summary>Width at which MAUI and Core previews sit side by side (tablets / landscape phones).</summary>
    private const double WidePreviewBreakpoint = 600;
    private bool _applying;
    private bool _syncingSizes;

    /// <summary>The platform looks whose picker defaults the demo's look can take (Common: none, the default look's).</summary>
    private static readonly (string Name, DefaultSkUiLook? Look)[] PlatformLooks =
    [
        ("Common (default)", null),
        ("Android", AndroidSkUiLook.Instance),
        ("iOS", IosSkUiLook.Instance),
        ("Mac", MacSkUiLook.Instance),
        ("Windows", WindowsSkUiLook.Instance)
    ];

    private static readonly (string Name, Color Value)[] AccentPresets =
    [
        ("Teal (default)", Color.FromArgb("#087F83")),
        ("Coral", Color.FromArgb("#C54150")),
        ("Blue", Color.FromArgb("#285C9C")),
        ("Purple", Color.FromArgb("#6B3FA0")),
        ("Orange", Color.FromArgb("#D97706"))
    ];

    /// <summary>Builds editors and a per-control size grid with live Skia previews.</summary>
    public LookAndColorSchemePage()
    {
        Title = "Look & colors";
        Background = DemoColors.PageBackground;
        AutomationId = "LookAndColorSchemePage";

        var description = new SkUiLabel
        {
            Text =
                "Control look (shapes + default sizes) and color scheme (shared palette) are separate from MAUI Style. " +
                "Each row previews SkUi* and SkUiCore* (stacked on narrow screens, side by side when width ≥ 600). " +
                "Tap the monospace property name under width/height to copy a SkUiLook override snippet. " +
                "These settings apply to the whole app (every page) until you reset them.",
            TextColor = DemoColors.Caption,
            FontFamily = DemoFonts.OpenSansRegular,
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };

        _schemePicker = new SkUiPicker
        {
            Title = "Color scheme",
            ItemsSource = new[] { "Light", "Dark", "Light + custom accent" },
            SelectedIndex = Settings.Scheme,
            AutomationId = "LookSchemePicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _schemePicker.SelectedIndexChanged += (_, _) => Apply();

        _accentPicker = new SkUiPicker
        {
            Title = "Accent",
            ItemsSource = AccentPresets.Select(p => p.Name).ToList(),
            SelectedIndex = Settings.Accent,
            AutomationId = "LookAccentPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _accentPicker.SelectedIndexChanged += (_, _) => Apply();

        _lookPicker = new SkUiPicker
        {
            Title = "Control look",
            ItemsSource = new[] { "Default", "Chunky (alternate)", "Minimal (alternate)" },
            SelectedIndex = Settings.Pack,
            AutomationId = "LookPackPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _lookPicker.SelectedIndexChanged += (_, _) =>
        {
            _look.ClearSizeOverrides();
            Apply();
        };

        _pressPicker = new SkUiPicker
        {
            Title = "Press effect",
            ItemsSource = new[] { "Dim", "Ripple", "Dim, scale 0.96", "Ripple, scale 0.96" },
            SelectedIndex = Settings.Press,
            AutomationId = "LookPressPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _pressPicker.SelectedIndexChanged += (_, _) => Apply();

        _indicatorPicker = new SkUiPicker
        {
            Title = "Indicator style",
            ItemsSource = new[] { "Dots", "Pill" },
            SelectedIndex = Settings.Indicator,
            AutomationId = "LookIndicatorPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _indicatorPicker.SelectedIndexChanged += (_, _) => Apply();

        _platformLookPicker = new SkUiPicker
        {
            Title = "Platform look",
            ItemsSource = PlatformLooks.Select(platform => platform.Name).ToList(),
            SelectedIndex = Settings.PlatformLook,
            AutomationId = "LookPlatformPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _platformLookPicker.SelectedIndexChanged += (_, _) => Apply();

        _pickerFieldPicker = new SkUiPicker
        {
            Title = "Picker field style",
            ItemsSource = Enum.GetNames<SkUiPickerFieldStyle>(),
            SelectedIndex = Settings.PickerField,
            AutomationId = "LookPickerFieldPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _pickerFieldPicker.SelectedIndexChanged += (_, _) => Apply();

        _popupPlacementPicker = new SkUiPicker
        {
            Title = "Popup placement",
            ItemsSource = PopupPlacements.Select(placement => placement.ToString()).ToArray(),
            SelectedIndex = Settings.PopupPlacement,
            AutomationId = "LookPopupPlacementPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _popupPlacementPicker.SelectedIndexChanged += (_, _) => Apply();

        _motionPicker = new SkUiPicker
        {
            Title = "Transitions",
            ItemsSource = new[] { "Normal (follows the system's reduce motion)", "Slow motion (×5, always on)", "Off (reduce motion)" },
            SelectedIndex = Settings.Motion,
            AutomationId = "LookMotionPicker",
            FontFamily = DemoFonts.OpenSansRegular
        };
        _motionPicker.SelectedIndexChanged += (_, _) => Apply();

        var reset = new SkUiButton
        {
            Text = "Reset to light + default look",
            AutomationId = "LookReset",
            BackgroundColor = DemoColors.Accent,
            TextColor = Colors.White,
            FontFamily = DemoFonts.OpenSansSemibold,
            Padding = new Thickness(14, 8),
            HorizontalOptions = LayoutOptions.Start
        };
        reset.Clicked += (_, _) =>
        {
            _applying = true;
            _schemePicker.SelectedIndex = 0;
            _accentPicker.SelectedIndex = 0;
            _lookPicker.SelectedIndex = 0;
            _pressPicker.SelectedIndex = 0;
            _indicatorPicker.SelectedIndex = 0;
            _platformLookPicker.SelectedIndex = 0;
            _pickerFieldPicker.SelectedIndex = 0;
            _popupPlacementPicker.SelectedIndex = 0;
            _motionPicker.SelectedIndex = 0;
            _look.Style = DemoLookStyle.Default;
            _look.ClearSizeOverrides();
            _applying = false;
            Apply();
        };

        _status = new SkUiLabel
        {
            TextColor = DemoColors.Caption,
            FontFamily = DemoFonts.OpenSansRegular,
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap,
            AutomationId = "LookStatus"
        };

        _sizeGrid = new SkUiGrid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(new GridLength(168)),
                new ColumnDefinition(new GridLength(108)),
                new ColumnDefinition(new GridLength(108))
            ],
            ColumnSpacing = 10,
            RowSpacing = 14,
            AutomationId = "LookSizeGrid"
        };

        BuildSizeRows();

        var editors = new SkUiVerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(16, 12, 16, 24),
            Children =
            {
                description,
                Section("Color scheme"),
                _schemePicker,
                Section("Accent (used when scheme is Light + custom accent, or to retint Dark)"),
                _accentPicker,
                Section("Control look pack"),
                _lookPicker,
                Section("Press effect"),
                Caption("How buttons, image buttons and tappable containers with ShowsPressEffect (cards, composite buttons) " +
                    "react to a press. Dim fades the button; Ripple spreads a circle from the finger and fades after the release. " +
                    "With a scale, they also shrink to 96% while pressed (the look's PressedScale; a view's own PressedScale wins)."),
                _pressPicker,
                Section("Indicator style"),
                Caption("How indicator views (the dots under a carousel) draw: dots, or a pill the selected one stretches into, " +
                    "sliding with the carousel's scrolling."),
                _indicatorPicker,
                Section("Pickers"),
                Caption("The platform look whose picker defaults apply (Common: the default look, the same on every platform; " +
                    "Android: underlined fields; iOS: a wheel in a bottom pane, the default on phones), how picker " +
                    "fields draw (Default: the platform look's, an outline in the common look) and where pickers that do not set " +
                    "PopupPlacement open their list (Default: anchored on desktops and tablets, in the window on phones, a bottom pane " +
                    "on phones with the iOS look; BottomPane: " +
                    "docked to the window's bottom edge with a close button)."),
                _platformLookPicker,
                _pickerFieldPicker,
                _popupPlacementPicker,
                Section("State-change transitions"),
                Caption("Animation of switches, check boxes, radio buttons, presses and slider thumbs. Normal follows the " +
                    "system's reduce-motion setting; Slow motion stretches every transition 5× so you can watch it (even when " +
                    "the system reduces motion); Off skips them."),
                _motionPicker,
                reset,
                Section("Default sizes (preview | width | height)"),
                _sizeGrid,
                _status
            }
        };

        // One drawn surface: the editors are drawn with the look and scheme they edit, the previews are nested in it.
        Content = new SkUiScrollView { Content = editors, AutomationId = "LookScroll", Background = DemoColors.PageBackground };
        Apply();
    }

    /// <inheritdoc />
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0) return;
        UpdatePreviewOrientation(width >= WidePreviewBreakpoint);
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        // The selection is app-wide: make sure it is what the app uses (and the previews show it) on every visit.
        Apply();
    }

    private void BuildSizeRows()
    {
        _sizeGrid.Children.Clear();
        _sizeGrid.RowDefinitions.Clear();
        _sizeRows.Clear();

        AddHeaderRow();

        AddSizeRow(new SizeRow(
            MauiTypeName: "SkUiButton",
            CoreTypeName: "SkUiCoreButton",
            PropertyName: "DefaultButtonMinimumHeight",
            HasWidth: false,
            Read: look => (null, look.DefaultButtonMinimumHeight),
            Write: (look, _, h) => look.OverrideButtonMinimumHeight = h,
            FormatCode: (_, h) =>
                $"public override double DefaultButtonMinimumHeight => {FormatDip(h)};",
            BuildMaui: CreateMauiButton,
            BuildCore: CreateCoreButton));

        AddSizeRow(new SizeRow(
            MauiTypeName: "SkUiSwitch",
            CoreTypeName: "SkUiCoreSwitch",
            PropertyName: "DefaultSwitchSize",
            HasWidth: true,
            Read: look =>
            {
                var size = look.DefaultSwitchSize;
                return (size.Width, size.Height);
            },
            Write: (look, w, h) => look.OverrideSwitchSize = new Size(w!.Value, h),
            FormatCode: (w, h) =>
                $"public override Size DefaultSwitchSize => new({FormatDip(w!.Value)}, {FormatDip(h)});",
            BuildMaui: CreateMauiSwitch,
            BuildCore: CreateCoreSwitch));

        AddSizeRow(new SizeRow(
            MauiTypeName: "SkUiCheckBox",
            CoreTypeName: "SkUiCoreCheckBox",
            PropertyName: "DefaultCheckBoxSize",
            HasWidth: true,
            Read: look =>
            {
                var size = look.DefaultCheckBoxSize;
                return (size.Width, size.Height);
            },
            Write: (look, w, h) => look.OverrideCheckBoxSize = new Size(w!.Value, h),
            FormatCode: (w, h) =>
                $"public override Size DefaultCheckBoxSize => new({FormatDip(w!.Value)}, {FormatDip(h)});",
            BuildMaui: CreateMauiCheckBox,
            BuildCore: CreateCoreCheckBox));

        AddSizeRow(new SizeRow(
            MauiTypeName: "SkUiRadioButton",
            CoreTypeName: "SkUiCoreRadioButton",
            PropertyName: "DefaultRadioButtonSize",
            HasWidth: true,
            Read: look =>
            {
                var size = look.DefaultRadioButtonSize;
                return (size.Width, size.Height);
            },
            Write: (look, w, h) => look.OverrideRadioButtonSize = new Size(w!.Value, h),
            FormatCode: (w, h) =>
                $"public override Size DefaultRadioButtonSize => new({FormatDip(w!.Value)}, {FormatDip(h)});",
            BuildMaui: CreateMauiRadio,
            BuildCore: CreateCoreRadio));

        AddSizeRow(new SizeRow(
            MauiTypeName: "SkUiActivityIndicator",
            CoreTypeName: "SkUiCoreActivityIndicator",
            PropertyName: "DefaultActivityIndicatorSize",
            HasWidth: true,
            Read: look =>
            {
                var size = look.DefaultActivityIndicatorSize;
                return (size.Width, size.Height);
            },
            Write: (look, w, h) => look.OverrideActivityIndicatorSize = new Size(w!.Value, h),
            FormatCode: (w, h) =>
                $"public override Size DefaultActivityIndicatorSize => new({FormatDip(w!.Value)}, {FormatDip(h)});",
            BuildMaui: CreateMauiSpinner,
            BuildCore: CreateCoreSpinner));
    }

    private void UpdatePreviewOrientation(bool wide)
    {
        if (_widePreviews == wide) return;
        _widePreviews = wide;
        _sizeGrid.ColumnDefinitions[0] = new ColumnDefinition(wide ? new GridLength(300) : new GridLength(160));
        foreach (var row in _sizeRows)
            LayoutPreviewPair(row, wide);
    }

    private static void LayoutPreviewPair(SizeRow row, bool wide)
    {
        var pair = row.PreviewPair;
        pair.Children.Clear();
        pair.RowDefinitions.Clear();
        pair.ColumnDefinitions.Clear();
        pair.RowSpacing = wide ? 0 : 10;
        pair.ColumnSpacing = wide ? 12 : 0;

        if (wide)
        {
            pair.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            pair.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            pair.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            pair.Add(row.MauiBlock, 0, 0);
            pair.Add(row.CoreBlock, 1, 0);
        }
        else
        {
            pair.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            pair.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            pair.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            pair.Add(row.MauiBlock, 0, 0);
            pair.Add(row.CoreBlock, 0, 1);
        }
    }

    private void AddHeaderRow()
    {
        _sizeGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        const int row = 0;
        _sizeGrid.Add(Header("Preview"), 0, row);
        _sizeGrid.Add(Header("Width"), 1, row);
        _sizeGrid.Add(Header("Height"), 2, row);
    }

    private void AddSizeRow(SizeRow row)
    {
        var rowIndex = _sizeGrid.RowDefinitions.Count;
        _sizeGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        row.MauiPreviewHost = new SkUiContentView { MinimumHeightRequest = 48 };
        row.CorePreviewHost = new SkUiContentView { MinimumHeightRequest = 48 };
        row.MauiBlock = CreateNamedPreviewBlock(row.MauiTypeName, row.MauiPreviewHost);
        row.CoreBlock = CreateNamedPreviewBlock(row.CoreTypeName, row.CorePreviewHost);
        row.PreviewPair = new SkUiGrid { HorizontalOptions = LayoutOptions.Fill };
        LayoutPreviewPair(row, _widePreviews ?? false);
        _sizeGrid.Add(row.PreviewPair, 0, rowIndex);

        if (row.HasWidth)
        {
            row.WidthEntry = CreateDipEntry($"Look{row.MauiTypeName}Width");
            row.WidthEntry.Completed += (_, _) => CommitSizeRow(row);
            row.WidthEntry.Unfocused += (_, _) => CommitSizeRow(row);
        }

        row.HeightEntry = CreateDipEntry($"Look{row.MauiTypeName}Height");
        row.HeightEntry.Completed += (_, _) => CommitSizeRow(row);
        row.HeightEntry.Unfocused += (_, _) => CommitSizeRow(row);

        var editors = CreateSizeEditors(row);
        _sizeGrid.AddWithSpan(editors, rowIndex, 1, columnSpan: 2);

        _sizeRows.Add(row);
    }

    private SkUiGrid CreateSizeEditors(SizeRow row)
    {
        var editors = new SkUiGrid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            ],
            RowDefinitions =
            [
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto)
            ],
            ColumnSpacing = 10,
            RowSpacing = 4,
            VerticalOptions = LayoutOptions.Center
        };

        if (row.WidthEntry is not null)
            editors.Add(row.WidthEntry, 0, 0);
        else
        {
            editors.Add(new SkUiLabel
            {
                Text = "—",
                TextColor = DemoColors.Caption,
                FontFamily = DemoFonts.OpenSansRegular,
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = TextAlignment.Center
            }, 0, 0);
        }

        editors.Add(row.HeightEntry, 1, 0);

        var fieldLabel = new SkUiLabel
        {
            Text = row.PropertyName,
            FontFamily = DemoFonts.RobotoMono,
            FontSize = 10,
            TextColor = DemoColors.Accent,
            LineBreakMode = LineBreakMode.TailTruncation,
            HorizontalTextAlignment = TextAlignment.Start,
            Margin = new Thickness(0, 2, 0, 0)
        };
        fieldLabel.Tapped += async (_, _) => await CopySetterSnippetAsync(row);
        editors.AddWithSpan(fieldLabel, 1, 0, columnSpan: 2);

        return editors;
    }

    private static SkUiVerticalStackLayout CreateNamedPreviewBlock(string typeName, SkUiContentView host) => new()
    {
        Spacing = 2,
        HorizontalOptions = LayoutOptions.Fill,
        Children =
        {
            host,
            new SkUiLabel
            {
                Text = typeName,
                FontFamily = DemoFonts.RobotoMono,
                FontSize = 10,
                TextColor = DemoColors.Ink,
                HorizontalTextAlignment = TextAlignment.Center
            }
        }
    };

    private async Task CopySetterSnippetAsync(SizeRow row)
    {
        CommitSizeRow(row, printSnippet: false);
        var (width, height) = row.Read(_look);
        if (row.HasWidth && width is null)
            return;
        var snippet = row.FormatCode(width, height);
        Console.WriteLine(snippet);
        await Clipboard.Default.SetTextAsync(snippet);
        _status.Text = $"Copied {row.PropertyName} setter to clipboard.";
    }

    private void Apply()
    {
        if (_applying) return;

        var accent = AccentPresets[Math.Clamp(_accentPicker.SelectedIndex, 0, AccentPresets.Length - 1)].Value;
        SkUiColorScheme.Current = _schemePicker.SelectedIndex switch
        {
            1 => CloneDark(accent),
            2 => CloneLight(accent),
            _ => new LightSkUiColorScheme()
        };

        _look.Style = _lookPicker.SelectedIndex switch
        {
            1 => DemoLookStyle.Chunky,
            2 => DemoLookStyle.Minimal,
            _ => DemoLookStyle.Default
        };
        Settings.Scheme = _schemePicker.SelectedIndex;
        Settings.Accent = _accentPicker.SelectedIndex;
        Settings.Pack = _lookPicker.SelectedIndex;
        Settings.Press = _pressPicker.SelectedIndex;
        Settings.Indicator = _indicatorPicker.SelectedIndex;
        Settings.PlatformLook = Math.Max(0, _platformLookPicker.SelectedIndex);
        _look.PlatformLook = PlatformLooks[Settings.PlatformLook].Look;
        Settings.PickerField = Math.Max(0, _pickerFieldPicker.SelectedIndex);
        Settings.PopupPlacement = Math.Max(0, _popupPlacementPicker.SelectedIndex);
        _look.PickerFieldStyle = (SkUiPickerFieldStyle)Settings.PickerField;
        _look.PopupPlacement = PopupPlacements[Math.Min(Settings.PopupPlacement, PopupPlacements.Length - 1)];
        Settings.Motion = _motionPicker.SelectedIndex;
        _look.PressEffect = _pressPicker.SelectedIndex % 2 == 1 ? SkUiPressEffect.Ripple : SkUiPressEffect.Dim;
        _look.PressScale = _pressPicker.SelectedIndex >= 2 ? 0.96 : 1;
        _look.IndicatorStyle = _indicatorPicker.SelectedIndex == 1 ? SkUiIndicatorStyle.Pill : SkUiIndicatorStyle.Dots;
        _look.TransitionScale = _motionPicker.SelectedIndex == 1 ? 5 : 1;
        // Slow motion is for watching transitions: on even when the system reduces motion.
        SkUiMotion.ReduceMotion = _motionPicker.SelectedIndex switch { 1 => false, 2 => true, _ => null };
        if (ReferenceEquals(SkUiLook.Current, _look))
            SkUiLook.NotifyChanged(); // changed in place: live pages re-measure and redraw with it
        else
            SkUiLook.Current = _look;

        SyncSizeEntriesFromLook();
        RebuildAllPreviews();
        _status.Text =
            $"Scheme: {SkUiColorScheme.Current.GetType().Name} · Accent {ToHex(SkUiColorScheme.Current.Accent)} · " +
            $"Look: {_look.Style} · Press: {_look.EffectivePressEffect}{(_look.PressScale < 1 ? $", scale {Math.Round(_look.PressScale * 100)}%" : "")} · Indicators: {_look.EffectiveIndicatorStyle} · Platform: {PlatformLooks[Settings.PlatformLook].Name} · Picker fields: {_look.PickerFieldStyle} · Transitions: {(SkUiMotion.IsMotionReduced ? "off" : _look.TransitionScale == 1 ? "normal" : "slow")}";
    }

    private void SyncSizeEntriesFromLook()
    {
        _syncingSizes = true;
        try
        {
            foreach (var row in _sizeRows)
            {
                var (width, height) = row.Read(_look);
                if (row.WidthEntry is not null && width is not null)
                    row.WidthEntry.Text = FormatDip(width.Value);
                row.HeightEntry.Text = FormatDip(height);
            }
        }
        finally
        {
            _syncingSizes = false;
        }
    }

    private void CommitSizeRow(SizeRow row, bool printSnippet = false)
    {
        if (_syncingSizes || _applying) return;

        var (currentWidth, _) = row.Read(_look);
        double? width = currentWidth;
        if (row.HasWidth)
        {
            if (!TryParseDip(row.WidthEntry!.Text, out var parsedWidth))
            {
                SyncSizeEntriesFromLook();
                return;
            }
            width = parsedWidth;
        }

        if (!TryParseDip(row.HeightEntry.Text, out var height))
        {
            SyncSizeEntriesFromLook();
            return;
        }

        row.Write(_look, width, height);
        if (printSnippet)
            Console.WriteLine(row.FormatCode(width, height));
        RebuildPreview(row);
    }

    private void RebuildAllPreviews()
    {
        foreach (var row in _sizeRows)
            RebuildPreview(row);
    }

    private void RebuildPreview(SizeRow row)
    {
        var scheme = SkUiColorScheme.Current;
        row.MauiPreviewHost.Content = CreateSkiaHost(scheme, row.BuildMaui(scheme, _look));
        row.CorePreviewHost.Content = CreateCoreHost(scheme, row.BuildCore(scheme, _look));
    }

    private static SkUiContentView CreateSkiaHost(SkUiColorScheme scheme, SkUiView content)
    {
        var host = new SkUiContentView
        {
            HwAccelerated = false,
            BackgroundColor = scheme.DefaultBackground,
            HeightRequest = 56,
            HorizontalOptions = LayoutOptions.Fill
        };
        host.SetContent(content);
        return host;
    }

    private static SkUiCoreHost CreateCoreHost(SkUiColorScheme scheme, SkUiCoreNode content)
    {
        var host = new SkUiCoreHost
        {
            HwAccelerated = false,
            BackgroundColor = scheme.DefaultBackground,
            HeightRequest = 56,
            HorizontalOptions = LayoutOptions.Fill
        };
        host.SetContent(content);
        return host;
    }

    private static SkUiView CreateMauiButton(SkUiColorScheme scheme, SkUiLook look)
    {
        var button = new SkUiButton();
        button.SetText("Go");
        button.SetFillColor(scheme.Accent);
        button.SetCornerRadii(new CornerRadius(look.DefaultButtonCornerRadius));
        button.MinimumHeightRequest = look.DefaultButtonMinimumHeight;
        button.HorizontalOptions = LayoutOptions.Center;
        button.VerticalOptions = LayoutOptions.Center;
        return button;
    }

    private static SkUiCoreNode CreateCoreButton(SkUiColorScheme scheme, SkUiLook look)
    {
        var button = new SkUiCoreButton();
        button.SetText("Go");
        button.SetFillColor(scheme.Accent);
        button.SetCornerRadii(new CornerRadius(look.DefaultButtonCornerRadius));
        button.SetMinimumHeight(look.DefaultButtonMinimumHeight);
        button.SetHorizontalAlignment(LayoutAlignment.Center);
        button.SetVerticalAlignment(LayoutAlignment.Center);
        return button;
    }

    private static SkUiView CreateMauiSwitch(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultSwitchSize;
        var sw = new SkUiSwitch();
        sw.SetIsChecked(true);
        sw.SetOnColor(scheme.Accent);
        sw.WidthRequest = size.Width;
        sw.HeightRequest = size.Height;
        sw.HorizontalOptions = LayoutOptions.Center;
        sw.VerticalOptions = LayoutOptions.Center;
        return sw;
    }

    private static SkUiCoreNode CreateCoreSwitch(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultSwitchSize;
        var sw = new SkUiCoreSwitch();
        sw.SetIsChecked(true);
        sw.SetOnColor(scheme.Accent);
        sw.SetWidth(size.Width);
        sw.SetHeight(size.Height);
        sw.SetHorizontalAlignment(LayoutAlignment.Center);
        sw.SetVerticalAlignment(LayoutAlignment.Center);
        return sw;
    }

    private static SkUiView CreateMauiCheckBox(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultCheckBoxSize;
        var check = new SkUiCheckBox();
        check.SetIsChecked(true);
        check.SetColor(scheme.Accent);
        check.WidthRequest = size.Width;
        check.HeightRequest = size.Height;
        check.HorizontalOptions = LayoutOptions.Center;
        check.VerticalOptions = LayoutOptions.Center;
        return check;
    }

    private static SkUiCoreNode CreateCoreCheckBox(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultCheckBoxSize;
        var check = new SkUiCoreCheckBox();
        check.SetIsChecked(true);
        check.SetColor(scheme.Accent);
        check.SetWidth(size.Width);
        check.SetHeight(size.Height);
        check.SetHorizontalAlignment(LayoutAlignment.Center);
        check.SetVerticalAlignment(LayoutAlignment.Center);
        return check;
    }

    private static SkUiView CreateMauiRadio(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultRadioButtonSize;
        var radio = new SkUiRadioButton();
        radio.SetIsChecked(true);
        radio.SetColor(scheme.Accent);
        radio.WidthRequest = size.Width;
        radio.HeightRequest = size.Height;
        radio.HorizontalOptions = LayoutOptions.Center;
        radio.VerticalOptions = LayoutOptions.Center;
        return radio;
    }

    private static SkUiCoreNode CreateCoreRadio(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultRadioButtonSize;
        var radio = new SkUiCoreRadioButton();
        radio.SetIsChecked(true);
        radio.SetColor(scheme.Accent);
        radio.SetWidth(size.Width);
        radio.SetHeight(size.Height);
        radio.SetHorizontalAlignment(LayoutAlignment.Center);
        radio.SetVerticalAlignment(LayoutAlignment.Center);
        return radio;
    }

    private static SkUiView CreateMauiSpinner(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultActivityIndicatorSize;
        var spinner = new SkUiActivityIndicator();
        spinner.SetIsRunning(true);
        spinner.SetColor(scheme.Muted);
        spinner.WidthRequest = size.Width;
        spinner.HeightRequest = size.Height;
        spinner.HorizontalOptions = LayoutOptions.Center;
        spinner.VerticalOptions = LayoutOptions.Center;
        return spinner;
    }

    private static SkUiCoreNode CreateCoreSpinner(SkUiColorScheme scheme, SkUiLook look)
    {
        var size = look.DefaultActivityIndicatorSize;
        var spinner = new SkUiCoreActivityIndicator();
        spinner.SetIsRunning(true);
        spinner.SetColor(scheme.Muted);
        spinner.SetWidth(size.Width);
        spinner.SetHeight(size.Height);
        spinner.SetHorizontalAlignment(LayoutAlignment.Center);
        spinner.SetVerticalAlignment(LayoutAlignment.Center);
        return spinner;
    }

    private static SkUiEntry CreateDipEntry(string automationId) => new()
    {
        Keyboard = Keyboard.Numeric,
        FontFamily = DemoFonts.OpenSansRegular,
        FontSize = 13,
        TextColor = DemoColors.Ink,
        FillColor = Colors.White,
        AutomationId = automationId,
        VerticalOptions = LayoutOptions.Center,
        Placeholder = "DIPs"
    };

    private static SkUiLabel Header(string text) => new()
    {
        Text = text,
        FontFamily = DemoFonts.OpenSansSemibold,
        FontSize = 12,
        TextColor = DemoColors.Caption
    };

    private static SkUiLabel Caption(string text) => new()
    {
        Text = text,
        TextColor = DemoColors.Caption,
        FontFamily = DemoFonts.OpenSansRegular,
        FontSize = 12,
        LineBreakMode = LineBreakMode.WordWrap
    };

    private static SkUiLabel Section(string title) => new()
    {
        Text = title,
        TextColor = DemoColors.Ink,
        FontFamily = DemoFonts.OpenSansSemibold,
        FontSize = 14,
        Margin = new Thickness(0, 8, 0, 0)
    };

    private static SkUiColorScheme CloneLight(Color accent) => new LightSkUiColorScheme { Accent = accent };

    private static SkUiColorScheme CloneDark(Color accent) => new DarkSkUiColorScheme { Accent = accent };

    private static string ToHex(Color color) =>
        $"#{(int)(color.Red * 255):X2}{(int)(color.Green * 255):X2}{(int)(color.Blue * 255):X2}";

    private static string FormatDip(double value) =>
        Math.Abs(value - Math.Round(value)) < 0.01 ? ((int)Math.Round(value)).ToString() : value.ToString("0.##");

    private static bool TryParseDip(string? text, out double value)
    {
        if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value)
            || double.TryParse(text, out value))
        {
            if (value > 0 && value < 1000)
                return true;
        }
        value = 0;
        return false;
    }

    private sealed class SizeRow
    {
        public SizeRow(
            string MauiTypeName,
            string CoreTypeName,
            string PropertyName,
            bool HasWidth,
            Func<DemoConfigurableLook, (double? Width, double Height)> Read,
            Action<DemoConfigurableLook, double?, double> Write,
            Func<double?, double, string> FormatCode,
            Func<SkUiColorScheme, SkUiLook, SkUiView> BuildMaui,
            Func<SkUiColorScheme, SkUiLook, SkUiCoreNode> BuildCore)
        {
            this.MauiTypeName = MauiTypeName;
            this.CoreTypeName = CoreTypeName;
            this.PropertyName = PropertyName;
            this.HasWidth = HasWidth;
            this.Read = Read;
            this.Write = Write;
            this.FormatCode = FormatCode;
            this.BuildMaui = BuildMaui;
            this.BuildCore = BuildCore;
        }

        public string MauiTypeName { get; }
        public string CoreTypeName { get; }
        public string PropertyName { get; }
        public bool HasWidth { get; }
        public Func<DemoConfigurableLook, (double? Width, double Height)> Read { get; }
        public Action<DemoConfigurableLook, double?, double> Write { get; }
        public Func<double?, double, string> FormatCode { get; }
        public Func<SkUiColorScheme, SkUiLook, SkUiView> BuildMaui { get; }
        public Func<SkUiColorScheme, SkUiLook, SkUiCoreNode> BuildCore { get; }
        public SkUiGrid PreviewPair { get; set; } = null!;
        public SkUiView MauiBlock { get; set; } = null!;
        public SkUiView CoreBlock { get; set; } = null!;
        public SkUiContentView MauiPreviewHost { get; set; } = null!;
        public SkUiContentView CorePreviewHost { get; set; } = null!;
        public SkUiEntry? WidthEntry { get; set; }
        public SkUiEntry HeightEntry { get; set; } = null!;
    }
}
