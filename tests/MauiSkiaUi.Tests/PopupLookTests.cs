using MauiSkiaUi.CommunityToolkit;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Popups in their opener's look and color scheme (1.22): a picker or an autocomplete in a tree with its own
/// <see cref="SkUiView.Look"/> or <see cref="SkUiView.ColorScheme"/> opens what it would in an app with them, on both layers, also for
/// what is built while the popup shows (rows scrolled to or found, the time wheels of another day); content of the app's
/// (<see cref="SkUiPopups.ShowContentAsync"/>) takes them while it shows; the request tells presenters.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PopupLookTests : IDisposable
{
    private static readonly string[] Items = [.. Enumerable.Range(1, 60).Select(static number => $"Item {number}")];

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly IDisposable _culture = DateTimeWheelsTests.UseCulture("en-US");
    private readonly RecordingPopupPresenter _presenter = new();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;
    private readonly SkUiLook _previousLook = SkUiLook.Current;
    private readonly SkUiColorScheme _previousScheme = SkUiColorScheme.Current;

    public PopupLookTests()
    {
        SkUiPopups.Presenter = _presenter;
        SkUiLook.Current = new DefaultSkUiLook();
        SkUiColorScheme.Current = new LightSkUiColorScheme();
    }

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        SkUiLook.Current = _previousLook;
        SkUiColorScheme.Current = _previousScheme;
        _culture.Dispose();
        _font.Dispose();
        _ui.Dispose();
    }

    /// <summary>Every value a popup reads from a look, unlike the default look's.</summary>
    private sealed class CardLook : DefaultSkUiLook
    {
        public override double DefaultFontSize => 21;
        public override double PopupItemHeight => 58;
        public override Thickness PopupItemPadding => new(26, 4);
        public override double PopupAnchorGap => 11;
        public override double PickerWheelRowHeight => 50;
        public override double CalendarHeaderHeight => 70;
        public override double CalendarRowHeight => 38;
        public override bool PopupAcceptButtonFirst => true;
        public override CornerRadius GetPopupCornerRadius(SkUiPopupPlacement placement) => new(24);
        public override Color GetPopupOverlayColor(SkUiPopupPlacement placement) => Colors.Navy;
        public override Shadow? GetPopupShadow(SkUiPopupPlacement placement) => null;
    }

    private static SkUiColorScheme Scheme() => new DarkSkUiColorScheme { Accent = Colors.Orange, DefaultBackground = Color.FromArgb("#402050") };

    public enum Kind
    {
        List,
        Search,
        Multiple,
        Wheels,
        Calendar,
        DateTime,
        Range,
        Custom,
        PaneWheel,
        PaneCalendar
    }

    /// <summary>The app's content: colors read as it is built, and a label that takes the scheme's as it draws.</summary>
    private sealed class Body : SkUiPickerPopupContent
    {
        protected override SkUiView CreateBody() => new SkUiVerticalStackLayout
        {
            Padding = SkUiLook.Current.PopupItemPadding,
            Children =
            {
                new SkUiBox { Color = SkUiColors.Accent, HeightRequest = 20, WidthRequest = 150 },
                new SkUiLabel { Text = "Body", FontFamily = SkUiTestHelpers.BundledFontFamily }
            }
        };
    }

    private sealed class CustomPicker : SkUiPickerBase
    {
        protected override SkUiPickerPopupContent CreatePopupContent(SkUiPickerPopupContext context) => new Body();
    }

    private sealed class CoreCustomPicker : SkUiCorePickerBase
    {
        protected override SkUiPickerPopupContent CreatePopupContent(SkUiPickerPopupContext context) => new Body();
    }

    private static readonly DateTime Morning = new(2026, 11, 10, 9, 30, 0);

    private static SkUiPickerBase Picker(Kind kind)
    {
        SkUiPickerBase picker = kind switch
        {
            Kind.List => new SkUiPicker { ItemsSource = Items, SelectedIndex = 1 },
            Kind.Search => new SkUiPicker { ItemsSource = Items, IsSearchEnabled = true, PopupPlacement = SkUiPopupPlacement.Anchored },
            Kind.Multiple => new SkUiPicker { ItemsSource = Items, SelectionMode = SkUiSelectionMode.Multiple, IsSelectAllVisible = true },
            Kind.Wheels => new SkUiMultiColumnPicker().AddColumn(SkUiPickerColumn.Range(0, 23)).AddColumn(SkUiPickerColumn.Range(0, 59)),
            Kind.PaneWheel => new SkUiPicker { ItemsSource = Items, SelectedIndex = 1, PopupPlacement = SkUiPopupPlacement.BottomPane },
            Kind.PaneCalendar => new SkUiDatePicker { Date = Morning.Date, PopupStyle = SkUiDatePickerPopupStyle.Calendar, PopupPlacement = SkUiPopupPlacement.BottomPane },
            Kind.Calendar => new SkUiDatePicker { Date = Morning.Date, PopupStyle = SkUiDatePickerPopupStyle.Calendar },
            Kind.DateTime => new SkUiDateTimePicker { Date = Morning, PopupStyle = SkUiDatePickerPopupStyle.Calendar },
            Kind.Range => new SkUiDateRangePicker { Value = new SkUiDateRange(Morning.Date, Morning.Date.AddDays(4)) },
            _ => new CustomPicker()
        };
        picker.Title = "Title";
        picker.FontFamily = SkUiTestHelpers.BundledFontFamily;
        picker.UpdateMode = SkUiPickerUpdateMode.WhenFinished;
        picker.IsPopupClearButtonVisible = true;
        if (kind is not (Kind.Search or Kind.PaneWheel or Kind.PaneCalendar))
            picker.PopupPlacement = SkUiPopupPlacement.Window;
        return picker;
    }

    private static SkUiCorePickerBase CorePicker(Kind kind)
    {
        SkUiCorePickerBase picker = kind switch
        {
            Kind.List => new SkUiCorePicker().SetItemsSource(Items).SetSelectedIndex(1),
            Kind.Search => new SkUiCorePicker { IsSearchEnabled = true }.SetItemsSource(Items),
            Kind.Multiple => new SkUiCorePicker().SetSelectionMode(SkUiSelectionMode.Multiple).SetIsSelectAllVisible(true).SetItemsSource(Items),
            Kind.Wheels => new SkUiCoreMultiColumnPicker().AddColumn(SkUiPickerColumn.Range(0, 23)).AddColumn(SkUiPickerColumn.Range(0, 59)),
            Kind.PaneWheel => new SkUiCorePicker().SetItemsSource(Items).SetSelectedIndex(1),
            Kind.PaneCalendar or Kind.Calendar => new SkUiCoreDatePicker { PopupStyle = SkUiDatePickerPopupStyle.Calendar }.SetDate(Morning.Date),
            Kind.DateTime => new SkUiCoreDateTimePicker { PopupStyle = SkUiDatePickerPopupStyle.Calendar, Date = Morning },
            Kind.Range => new SkUiCoreDateRangePicker { Value = new SkUiDateRange(Morning.Date, Morning.Date.AddDays(4)) },
            _ => new CoreCustomPicker()
        };
        picker.Title = "Title";
        picker.FontFamily = SkUiTestHelpers.BundledFontFamily;
        picker.UpdateMode = SkUiPickerUpdateMode.WhenFinished;
        picker.IsPopupClearButtonVisible = true;
        picker.PopupPlacement = kind switch
        {
            Kind.Search => SkUiPopupPlacement.Anchored,
            Kind.PaneWheel or Kind.PaneCalendar => SkUiPopupPlacement.BottomPane,
            _ => SkUiPopupPlacement.Window
        };
        return picker;
    }

    /// <summary>What is made after the popup opened: rows scrolled to, found, or under the keyboard's cursor; another day's time wheels.</summary>
    private static void UseIt(View content)
    {
        switch (content)
        {
            case SkUiPickerPopup { SearchBar: not null } search:
                search.Filter("9");
                search.OnKeyDown(new SkUiKeyEvent(SkUiKey.Down, SkUiKeyModifiers.None, false, default));
                break;
            case SkUiPickerPopup list:
                _ = list.List.ScrollToIndex(50, ScrollToPosition.Start, animated: false);
                for (var key = 0; key < 3; key++)
                    list.OnKeyDown(new SkUiKeyEvent(SkUiKey.PageDown, SkUiKeyModifiers.None, false, default));
                break;
            case SkUiDateTimeCalendarPopup days:
                days.Calendar.SelectedDate = Morning.Date.AddDays(3);
                break;
        }
    }

    private sealed record Shown(Size Preferred, Rect Bounds, CornerRadius Corners, Color? Overlay, bool HasShadow, byte[] Pixels);

    /// <summary>The popup of a picker in a card: opened, used and drawn. <paramref name="inTree"/>: the look and scheme are the card's, else the app's.</summary>
    private Shown Show(Kind kind, bool core, bool inTree, SkUiLook look, SkUiColorScheme scheme)
    {
        var (appLook, appScheme) = (SkUiLook.Current, SkUiColorScheme.Current);
        var card = new SkUiVerticalStackLayout { Padding = new Thickness(10, 20) };
        if (inTree)
        {
            card.Look = look;
            card.ColorScheme = scheme;
        }
        else
        {
            SkUiLook.Current = look;
            SkUiColorScheme.Current = scheme;
        }
        try
        {
            Action open;
            if (core)
            {
                var picker = CorePicker(kind);
                var host = new SkUiCoreHost();
                host.SetContent(picker);
                card.Children.Add(host);
                open = () => picker.IsOpen = true;
            }
            else
            {
                var picker = Picker(kind);
                card.Children.Add(picker);
                open = () => picker.IsOpen = true;
            }
            var page = new SkUiVerticalStackLayout { Children = { card } };
            SkUiTestHelpers.Arrange(page, 360, 800);
            open();
            var request = _presenter.Current!;
            Assert.Same(look, request.Look);
            Assert.Same(scheme, request.ColorScheme);
            request.BoundsChanged += static (_, _) => { }; // a presenter that follows the bounds
            var content = (SkUiView)request.Content!;
            using var surface = new SkUiTestSurface(content, (int)request.Bounds.Width, (int)request.Bounds.Height);
            surface.Frame();
            UseIt(content);
            for (var frame = 1; frame < 40; frame++)
                surface.Frame(frame * 16);
            var shown = new Shown(request.PreferredSize, request.Bounds, request.CornerRadius, request.OverlayColor, request.Shadow is not null, surface.Bitmap.Bytes);
            request.Cancel();
            _ui.RunPending();
            return shown;
        }
        finally
        {
            SkUiLook.Current = appLook;
            SkUiColorScheme.Current = appScheme;
        }
    }

    public static TheoryData<Kind, bool> Kinds()
    {
        var data = new TheoryData<Kind, bool>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            data.Add(kind, false);
            data.Add(kind, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void APopupOpensAsInAnAppWithItsOpenersLookAndScheme(Kind kind, bool core)
    {
        var (look, scheme) = (new CardLook(), Scheme());
        var app = Show(kind, core, inTree: false, look, scheme);
        var tree = Show(kind, core, inTree: true, look, scheme);

        Assert.Equal(app.Preferred, tree.Preferred);
        Assert.Equal(app.Bounds, tree.Bounds);
        Assert.Equal(app.Corners, tree.Corners);
        Assert.Equal(app.Overlay, tree.Overlay);
        Assert.Equal(app.HasShadow, tree.HasShadow);
        Assert.Equal(app.Pixels, tree.Pixels);
    }

    /// <summary>
    /// The theme changes while a popup is open: it then looks as one opened in that theme, down to its footer's buttons, in a tree that
    /// follows the theme (<see cref="SkUiThemeColorScheme"/>) as in an app that does. Not the app's own content, which here reads its
    /// colors as it is built.
    /// </summary>
    [Theory]
    [MemberData(nameof(DrawnKinds))]
    public void AnOpenPopupFollowsTheThemeWithItsTree(Kind kind, bool core)
    {
        var dark = Scheme();
        var light = new LightSkUiColorScheme { Accent = Colors.Teal };
        var previous = SkUiColorScheme.SystemTheme;
        var theme = new FollowSystemThemeTests.FakeTheme { IsDark = true };
        SkUiColorScheme.SystemTheme = theme;
        try
        {
            foreach (var inTree in new[] { true, false })
            {
                var expected = Themed(kind, core, inTree, light, dark, theme, opensDark: true);
                Assert.Equal(expected, Themed(kind, core, inTree, light, dark, theme, opensDark: false));
            }
        }
        finally
        {
            SkUiColorScheme.FollowSystemTheme = false;
            SkUiColorScheme.SystemTheme = previous;
        }
    }

    /// <summary>The pixels in the dark theme of a popup opened in it, or in the light one before.</summary>
    private byte[] Themed(Kind kind, bool core, bool inTree, SkUiColorScheme light, SkUiColorScheme dark, FollowSystemThemeTests.FakeTheme theme, bool opensDark)
    {
        var card = new SkUiVerticalStackLayout { Padding = new Thickness(10, 20) };
        theme.Switch(opensDark);
        if (inTree)
            card.ColorScheme = new SkUiThemeColorScheme(light, dark);
        else
        {
            SkUiLook.Current = new SchemesLook(light, dark);
            SkUiColorScheme.FollowSystemTheme = true;
        }
        var picker = Picker(kind);
        var corePicker = CorePicker(kind);
        card.Children.Add(core ? new SkUiCoreHost().SetContent(corePicker) : picker);
        SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Children = { card } }, 360, 800);
        if (core)
            corePicker.IsOpen = true;
        else
            picker.IsOpen = true;
        var request = _presenter.Current!;
        Assert.Same(opensDark ? dark : light, request.ColorScheme); // a scheme, never the pair
        var content = (SkUiView)request.Content!;
        using var surface = new SkUiTestSurface(content, (int)request.Bounds.Width, (int)request.Bounds.Height);
        surface.Frame();
        UseIt(content);
        surface.Frame(16);
        theme.Switch(isDark: true);
        Assert.Same(dark, content.EffectiveColorScheme);
        Assert.Equal(dark.DefaultBackground, MarkAsALiveSurface(content, inTree).BackgroundColor);
        for (var frame = 2; frame < 40; frame++)
            surface.Frame(frame * 16);
        var pixels = surface.Bitmap.Bytes;
        request.Cancel();
        _ui.RunPending();
        return pixels;
    }

    private static SkUiView MarkAsALiveSurface(SkUiView content, bool inTree)
    {
        if (inTree)
            Rendering.SkUiRenderInvalidation.MarkThemeChanged(content);
        else
            Rendering.SkUiRenderInvalidation.MarkLookChanged(content);
        return content;
    }

    private sealed class SchemesLook(SkUiColorScheme light, SkUiColorScheme dark) : DefaultSkUiLook
    {
        public override SkUiColorScheme GetColorScheme(bool isDark) => isDark ? dark : light;
    }

    /// <summary>An autocomplete's list and sheet, SkiaUi's sheet around a popup, and the app's own content follow the theme too.</summary>
    [Fact]
    public async Task EverythingOpenedFromATreeThatFollowsTheThemeFollowsIt()
    {
        var (light, dark) = (new LightSkUiColorScheme(), Scheme());
        var previous = SkUiColorScheme.SystemTheme;
        var theme = new FollowSystemThemeTests.FakeTheme();
        SkUiColorScheme.SystemTheme = theme;
        try
        {
            var list = new SkUiAutoComplete { ItemsSource = Cities };
            var sheet = new SkUiAutoComplete { ItemsSource = Cities, SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet };
            var (card, picker) = Page(static picker => picker.PopupPresenter = new SkUiSheetPopupPresenter());
            card.Children.Add(list);
            card.Children.Add(sheet);
            card.ColorScheme = new SkUiThemeColorScheme(light, dark);
            var root = new SkUiVerticalStackLayout { Children = { card } };
            using var surface = new SkUiTestSurface(root, 400, 800);
            surface.Frame();

            list.Focus();
            Type(root, "b");
            surface.Frame(16);
            Follows(list.Dropdown.Popup!);
            list.IsOpen = false;

            sheet.IsOpen = true;
            Follows(sheet.Sheet.View!);
            sheet.HighlightsMatch = false; // a new list
            Follows(sheet.Sheet.List!);
            sheet.IsOpen = false;

            picker.IsOpen = true;
            Follows(root.SurfaceOverlay.SkiaChildren.OfType<SkUiSheet>().Last());
            picker.IsOpen = false;

            var content = new SkUiContentView();
            var showing = SkUiPopups.ShowContentAsync(card, content, new Size(50, 50));
            Follows(content);
            _presenter.Current!.Cancel();
            Assert.True(Finished(showing));
            Assert.True(await showing);
            Assert.Null(content.ColorScheme);
        }
        finally
        {
            SkUiColorScheme.SystemTheme = previous;
        }

        void Follows(SkUiView view)
        {
            theme.Switch(isDark: false);
            Assert.Same(light, view.EffectiveColorScheme);
            theme.Switch(isDark: true);
            Assert.Same(dark, view.EffectiveColorScheme);
        }
    }

    /// <summary>The look's pair stays that of the tree that set it when the opener has another look, which the popup takes.</summary>
    [Fact]
    public void ThePopupsPairIsItsTreesLooks()
    {
        var previous = SkUiColorScheme.SystemTheme;
        var theme = new FollowSystemThemeTests.FakeTheme();
        SkUiColorScheme.SystemTheme = theme;
        try
        {
            var (card, picker) = Page();
            card.Look = new AndroidMaterial3SkUiLook();
            var tree = new SkUiContentView { Look = new IosSkUiLook(), ColorScheme = SkUiThemeColorScheme.Instance, Content = card };
            SkUiTestHelpers.Arrange(tree, 360, 800);
            Assert.Same(IosSkUiColorScheme.Light, picker.EffectiveColorScheme);
            picker.IsOpen = true;
            var popup = (SkUiView)_presenter.Current!.Content!;
            Assert.Same(card.Look, popup.EffectiveLook);
            Assert.Same(IosSkUiColorScheme.Light, popup.EffectiveColorScheme);
            theme.Switch(isDark: true);
            Assert.Same(IosSkUiColorScheme.Dark, popup.EffectiveColorScheme);
            Assert.Same(IosSkUiColorScheme.Dark, picker.EffectiveColorScheme);
        }
        finally
        {
            SkUiColorScheme.SystemTheme = previous;
        }
    }

    public static TheoryData<Kind, bool> DrawnKinds()
    {
        var data = new TheoryData<Kind, bool>();
        foreach (var kind in Enum.GetValues<Kind>().Where(static kind => kind != Kind.Custom))
        {
            data.Add(kind, false);
            data.Add(kind, true);
        }
        return data;
    }

    private (SkUiVerticalStackLayout Card, SkUiPicker Picker) Page(Action<SkUiPicker>? configure = null)
    {
        var picker = new SkUiPicker { ItemsSource = Items, SelectedIndex = 1, Title = "Title", FontFamily = SkUiTestHelpers.BundledFontFamily };
        configure?.Invoke(picker);
        var card = new SkUiVerticalStackLayout { Children = { picker } };
        return (card, picker);
    }

    private SkUiPickerPopup Open(SkUiVerticalStackLayout card, SkUiPicker picker)
    {
        SkUiTestHelpers.Arrange(new SkUiContentView { Content = card }, 360, 800);
        picker.IsOpen = true;
        return Assert.IsType<SkUiPickerPopup>(_presenter.Current!.Content);
    }

    /// <summary>Templated rows are measured by a row in no tree: it takes the popup's look too.</summary>
    [Fact]
    public void TemplatedRowsAreMeasuredInTheOpenersLook()
    {
        var template = new DataTemplate(static () =>
        {
            var label = new SkUiLabel { FontFamily = SkUiTestHelpers.BundledFontFamily };
            label.SetBinding(SkUiLabel.TextProperty, Binding.Create(static (string text) => text));
            return label;
        });
        var (plainCard, plain) = Page(picker => picker.ItemTemplate = template);
        Open(plainCard, plain);
        var appHeight = _presenter.Current!.PreferredSize.Height;
        plain.IsOpen = false;
        _ui.RunPending();

        var (card, picker) = Page(picker => picker.ItemTemplate = template);
        card.Look = new CardLook();
        Open(card, picker);
        Assert.True(_presenter.Current!.PreferredSize.Height > appHeight * 1.2);
    }

    /// <summary>An app without tree looks keeps the fast path: nothing is set on the popup, its request or a sheet.</summary>
    [Fact]
    public void NothingIsSetWithoutATreeLook()
    {
        var (card, picker) = Page();
        var popup = Open(card, picker);
        Assert.Null(popup.Look);
        Assert.Null(popup.ColorScheme);
        var request = _presenter.Current!;
        Assert.Null(request.TreeLook);
        Assert.Null(request.TreeScheme);
        Assert.Same(SkUiLook.Current, request.Look);
        Assert.Same(SkUiColorScheme.Current, request.ColorScheme);
    }

    [Fact]
    public void AnOpenPopupKeepsTheSchemeItOpenedWithAndFollowsItsTokens()
    {
        var scheme = Scheme();
        var (card, picker) = Page(picker => picker.PopupPlacement = SkUiPopupPlacement.Window);
        card.ColorScheme = scheme;
        var popup = Open(card, picker);
        using var surface = new SkUiTestSurface(popup, 300, 400);
        surface.Frame();
        var row = SkUiVisualLabels(popup).First(static label => label.Text == "Item 3");

        card.ColorScheme = new LightSkUiColorScheme();
        surface.Frame(16);
        Assert.Same(scheme, popup.EffectiveColorScheme);
        Assert.Equal(scheme.DefaultBackground, popup.BackgroundColor);

        // In place: the background, the rows' and the title's text, the highlight.
        scheme.DefaultBackground = Colors.Black;
        scheme.DefaultForeground = Colors.Lime;
        scheme.Accent = Colors.Red;
        // (Headless, no platform surface re-marks the tree on a token change; a live one calls this.)
        Rendering.SkUiRenderInvalidation.MarkLookChanged(popup);
        surface.Frame(32);
        Assert.Equal(Colors.Black, popup.BackgroundColor);
        Assert.Equal(SkUiLook.Current.PopupHighlightColor.Alpha, Assert.IsType<SolidColorBrush>(popup.List.SelectionBackground).Color.Alpha);
        Assert.Equal(Colors.Red.WithAlpha(0.12f), ((SolidColorBrush)popup.List.SelectionBackground!).Color);
        Assert.False(row.TextColor is null);
        var bounds = SkUiDiagnostics.GetRootBounds(row)!.Value;
        Assert.True(HasColor(surface, bounds, static color => color.Green > 200 && color.Red < 60 && color.Blue < 60));
    }

    private static bool HasColor(SkUiTestSurface surface, Rect bounds, Func<SkiaSharp.SKColor, bool> matches)
    {
        for (var y = (int)bounds.Top; y < (int)bounds.Bottom; y++)
            for (var x = (int)bounds.Left; x < (int)bounds.Right; x++)
                if (matches(surface.Bitmap.GetPixel(x, y)))
                    return true;
        return false;
    }

    private static IEnumerable<SkUiLabel> SkUiVisualLabels(ISkUiView view)
    {
        if (view is SkUiLabel label)
            yield return label;
        if (view is SkUiView node)
            foreach (var child in node.SkiaChildren)
                foreach (var found in SkUiVisualLabels(child))
                    yield return found;
    }

    /// <summary>The rows' text color is left to the scheme, but not to the app's label styles (as before).</summary>
    [Fact]
    public void ALabelStyleOfTheAppsDoesNotColorTheRows()
    {
        var style = new Style(typeof(SkUiLabel)) { Setters = { new Setter { Property = SkUiLabel.TextColorProperty, Value = Colors.Red } } };
        var title = SkUiPopupParts.Title("Title", new SkUiPickerRowStyle(null, 16, FontAttributes.None, true, 0, null));
        title.Style = style;
        Assert.Equal(SkUiColors.DefaultForeground, title.TextColor);
    }

    /// <summary>A calendar is laid out by its tree's look, and a press finds the day drawn there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACalendarIsPressedWhereItsTreesLookDrawsIt(bool core)
    {
        var look = new CardLook();
        SkUiCalendarModel engine;
        SkUiView view;
        if (core)
        {
            var calendar = new SkUiCoreCalendar().SetDisplayDate(Morning.Date);
            engine = calendar.Engine;
            var host = new SkUiCoreHost();
            host.SetContent(calendar);
            view = host;
        }
        else
        {
            var calendar = new SkUiCalendar { DisplayDate = Morning.Date };
            engine = calendar.Engine;
            view = calendar;
        }
        SkUiTestHelpers.Arrange(new SkUiContentView { Look = look, Content = view }, 350, 500);
        // November 2026 in en-US starts on a Sunday: the 9th is the second week's Monday. Near its bottom: the app's look has the third week there.
        var height = (float)(look.CalendarHeaderHeight + look.CalendarDayNamesHeight + look.CalendarRowHeight * 6);
        var secondWeek = look.CalendarHeaderHeight + look.CalendarDayNamesHeight + look.CalendarRowHeight * 2 - 2;
        Assert.Equal(new DateTime(2026, 11, 9), engine.HitTest(new Point(75, secondWeek), 350, height).Date);
    }

    [Fact]
    public void TheSheetPresentersSheetTakesTheRequestsLookAndScheme()
    {
        var (look, scheme) = (new CardLook(), Scheme());
        var (card, picker) = Page(static picker => picker.PopupPresenter = new SkUiSheetPopupPresenter());
        var root = new SkUiVerticalStackLayout { Children = { card } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();

        picker.IsOpen = true;
        var plain = Assert.IsType<SkUiSheet>(Assert.Single(root.SurfaceOverlay.Views));
        Assert.Null(plain.Look);
        Assert.Null(plain.ColorScheme);
        var time = 0d;
        Close();

        card.Look = look;
        card.ColorScheme = scheme;
        picker.IsOpen = true;
        var sheet = Assert.IsType<SkUiSheet>(Assert.Single(root.SurfaceOverlay.Views));
        Assert.Same(look, sheet.EffectiveLook);
        Assert.Same(scheme, sheet.EffectiveColorScheme);
        Assert.Equal(Colors.Navy, sheet.ScrimColor);
        Close(); // the test framework waits for the sheet's motion, which only frames end

        void Close()
        {
            picker.IsOpen = false;
            _ui.RunPending();
            for (var frame = 0; frame < 60; frame++)
                surface.Frame(time += 16);
            _ui.RunPending();
            Assert.False(root.SurfaceOverlay.HasViews);
        }
    }

    [Fact]
    public void TheToolkitsFrameFallsBackToTheRequestsScheme()
    {
        var scheme = Scheme();
        var (card, picker) = Page();
        card.ColorScheme = scheme;
        Open(card, picker);
        var (popup, _) = new SkUiToolkitPopupPresenter().Create(_presenter.Current!, new ContentView());
        Assert.Equal(scheme.DefaultBackground, popup.BackgroundColor);
    }

    /// <summary>The frame shows at the rounded corners: the old theme's color there would be a fringe.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheToolkitsFrameFollowsTheThemeWithItsContent(bool hasBackground)
    {
        var previousApp = Application.Current;
        var previousTheme = SkUiColorScheme.SystemTheme;
        var app = new Application { UserAppTheme = AppTheme.Light };
        var dark = Scheme();
        var light = new LightSkUiColorScheme { DefaultBackground = Colors.Beige };
        Application.Current = app;
        SkUiColorScheme.SystemTheme = new SkUiMauiAppTheme();
        try
        {
            var (card, picker) = Page();
            card.ColorScheme = new SkUiThemeColorScheme(light, dark);
            Open(card, picker);
            var request = _presenter.Current!;
            View content = hasBackground ? request.Content! : new SkUiBox { ColorScheme = new SkUiThemeColorScheme(light, dark) };
            using var surface = new SkUiTestSurface((SkUiView)content, 200, 200);
            var (popup, _) = new SkUiToolkitPopupPresenter().Create(request, content);
            using (new SkUiToolkitPopupPresenter.FrameBackground(popup, request, content))
            {
                Assert.Equal(light.DefaultBackground, popup.BackgroundColor);
                app.UserAppTheme = AppTheme.Dark;
                MarkAsALiveSurface((SkUiView)content, inTree: true);
                Assert.Equal(dark.DefaultBackground, popup.BackgroundColor);
            }
            app.UserAppTheme = AppTheme.Light;
            MarkAsALiveSurface((SkUiView)content, inTree: true);
            Assert.Equal(dark.DefaultBackground, popup.BackgroundColor); // closed: nothing listens
        }
        finally
        {
            SkUiColorScheme.SystemTheme = previousTheme;
            Application.Current = previousApp;
        }
    }

    private static readonly string[] Cities = ["Zug", "Bern", "Basel", "Lugano"];

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(SkUiKey.Character, character: character);
    }

    /// <summary>The suggestions under a field, on its surface: the overlay layer is outside the card.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoCompletesListDrawsInItsFieldsLookAndScheme(bool core)
    {
        var (look, scheme) = (new CardLook(), Scheme());
        var card = new SkUiVerticalStackLayout { Look = look, ColorScheme = scheme };
        SkUiAutoCompleteDropdown dropdown;
        Action focus;
        if (core)
        {
            var field = new SkUiCoreAutoComplete().SetItemsSource(Cities);
            var host = new SkUiCoreHost();
            host.SetContent(field);
            card.Children.Add(host);
            (dropdown, focus) = (field.Dropdown, () => field.Focus());
        }
        else
        {
            var field = new SkUiAutoComplete { ItemsSource = Cities };
            card.Children.Add(field);
            (dropdown, focus) = (field.Dropdown, () => field.Focus());
        }
        var root = new SkUiVerticalStackLayout { Children = { card } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        focus();
        Type(root, "b");
        surface.Frame(16);

        var popup = dropdown.Popup!;
        Assert.Same(look, popup.EffectiveLook);
        Assert.Same(scheme, popup.EffectiveColorScheme);
        Assert.Equal(scheme.DefaultBackground, popup.BackgroundColor);
        Assert.Null(popup.Shadow);
        Assert.Equal(2 * look.PopupItemHeight, popup.Height, 1);
        Assert.Equal(look.PopupItemHeight, popup.List.ItemExtent);
        var label = SkUiVisualLabels(popup).First();
        Assert.Equal(look.PopupItemPadding, label.Padding);
        Assert.Equal(look.DefaultFontSize, label.FontSize);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoCompletesSheetDrawsInItsFieldsLookAndScheme(bool core)
    {
        var (look, scheme) = (new CardLook(), Scheme());
        var card = new SkUiVerticalStackLayout { Look = look, ColorScheme = scheme };
        Func<SkUiAutoCompleteSheet> sheetOf;
        Action open;
        Action rebuild;
        if (core)
        {
            var field = new SkUiCoreAutoComplete().SetItemsSource(Items).SetSuggestionsPresentation(SkUiAutoCompletePresentation.Sheet);
            var host = new SkUiCoreHost();
            host.SetContent(field);
            card.Children.Add(host);
            (sheetOf, open, rebuild) = (() => field.Sheet, () => field.IsOpen = true, () => field.SetHighlightsMatch(false));
        }
        else
        {
            var field = new SkUiAutoComplete { ItemsSource = Items, SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet };
            card.Children.Add(field);
            (sheetOf, open, rebuild) = (() => field.Sheet, () => field.IsOpen = true, () => field.HighlightsMatch = false);
        }
        var root = new SkUiVerticalStackLayout { Children = { card } };
        using var surface = new SkUiTestSurface(root, 400, 800);
        surface.Frame();
        open();
        var sheet = sheetOf();
        Assert.Same(look, sheet.View!.EffectiveLook);
        Assert.Same(scheme, sheet.View.EffectiveColorScheme);
        Assert.Same(look, sheet.Field!.EffectiveLook);
        // The panel is the list's background, also after a look change reached the list.
        Assert.Equal(Colors.Transparent, sheet.List!.BackgroundColor);

        // A new list keeps what the sheet opened with.
        card.Look = null;
        card.ColorScheme = null;
        var list = sheet.List;
        rebuild();
        Assert.NotSame(list, sheet.List);
        Assert.Same(look, sheet.List!.EffectiveLook);
        Assert.Same(scheme, sheet.List.EffectiveColorScheme);
        Assert.Equal(look.PopupItemHeight, sheet.List.List.ItemExtent);
    }

    /// <summary>The result of a popup that closed, once the UI work that ends it has run.</summary>
    private bool Finished(Task<bool> showing)
    {
        for (var turn = 0; turn < 10 && !showing.IsCompleted; turn++)
            _ui.RunPending();
        Assert.True(showing.IsCompleted);
        return showing.Result;
    }

    [Fact]
    public void ContentOfTheAppsTakesTheAnchorsLookWhileItShows()
    {
        var (look, scheme) = (new CardLook(), Scheme());
        var anchor = new SkUiButton { Text = "Open" };
        SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Look = look, ColorScheme = scheme, Children = { anchor } }, 360, 700);
        var content = new SkUiContentView();

        var showing = SkUiPopups.ShowContentAsync(anchor, content, new Size(200, 100), _presenter);
        var request = _presenter.Current!;
        Assert.Same(look, content.EffectiveLook);
        Assert.Same(scheme, content.EffectiveColorScheme);
        Assert.Equal(new CornerRadius(24), request.CornerRadius);
        Assert.Equal(Colors.Navy, request.OverlayColor);
        Assert.Null(request.Shadow);
        request.Cancel();
        Assert.True(Finished(showing));
        Assert.Null(content.Look);
        Assert.Null(content.ColorScheme);

        // Its own win and stay; what the app sets while it shows stays too.
        var own = new LightSkUiColorScheme();
        var later = new CardLook();
        content.ColorScheme = own;
        showing = SkUiPopups.ShowContentAsync(anchor, content, new Size(200, 100), _presenter);
        Assert.Same(own, content.EffectiveColorScheme);
        Assert.Same(look, content.Look);
        content.Look = later;
        _presenter.Current!.Cancel();
        Assert.True(Finished(showing));
        Assert.Same(own, content.ColorScheme);
        Assert.Same(later, content.Look);
    }
}
