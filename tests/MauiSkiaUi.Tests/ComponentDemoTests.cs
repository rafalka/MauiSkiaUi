using MauiSkiaUi.Core;
using MauiSkiaUiDemo;
using Xunit;

namespace MauiSkiaUi.Tests;

// Demo pages set SkUiMauiContentView's static snapshot options (the overlay scrolling page) and create overlays
// the static capture hook would see: one collection with OverlayScrollTests and the other demo-page tests.
[Collection(nameof(OverlayScrollTests))]
public class ComponentDemoTests
{
    [Fact]
    public void EveryConcreteMauiCompatibleComponentHasADedicatedDemo()
    {
        // SkUiCoreHost is the Core↔MAUI bridge (Stress / Look / Core demos), not a gallery control.
        var controls = typeof(SkUiView).Assembly.GetTypes().Concat(typeof(Markdown.SkUiMarkdownView).Assembly.GetTypes())
            .Concat(typeof(Charts.SkUiChart).Assembly.GetTypes())
            .Concat(typeof(DataGrid.SkUiDataGrid).Assembly.GetTypes())
            .Concat(typeof(MauiSkiaUi.CommunityToolkit.SkUiDockLayout).Assembly.GetTypes())
            .Where(type => type.IsPublic && !type.IsAbstract && typeof(SkUiView).IsAssignableFrom(type))
            .Where(type => type != typeof(SkUiCoreHost))
            .OrderBy(type => type.Name);
        // A control may have several scenario pages (e.g. SkUiMauiContentView: hosting, and overlays in a scroller). A generic
        // control's demo shows one of its instantiations (SkUiStepper<decimal>).
        Assert.Equal(controls, ComponentDemos.MauiCompatible
            .Select(demo => demo.ComponentType.IsGenericType ? demo.ComponentType.GetGenericTypeDefinition() : demo.ComponentType)
            .Distinct().OrderBy(type => type.Name));
        Assert.Equal(ComponentDemos.All.Count, ComponentDemos.All.Select(demo => demo.PageType).Distinct().Count());
        Assert.Equal(ComponentDemos.All.Count, ComponentDemos.All.Select(demo => demo.Route).Distinct().Count());
    }

    [Fact]
    public void CoreDemosTargetCoreNodeTypes()
    {
        Assert.NotEmpty(ComponentDemos.Core);
        foreach (var demo in ComponentDemos.Core)
        {
            Assert.Equal(ComponentCategory.Core, demo.Category);
            Assert.True(typeof(ISkUiCoreNode).IsAssignableFrom(demo.ComponentType),
                $"{demo.Name} should target an ISkUiCoreNode.");
        }
    }

    [Fact]
    public void PageMenuItemsHaveNoIconSource()
    {
        // iOS Shell loads the icon of every item in the "three dots" menu while it builds the toolbar, and an image source
        // without a file crashes there: new ToolbarItem(text, null, ...) creates one, as null is converted from a string.
        var page = new ButtonDemoPage();
        Assert.Equal(["Reset", "Check properties", "Stall 2s"], page.ToolbarItems.Select(item => item.Text));
        Assert.All(page.ToolbarItems, item =>
        {
            Assert.Equal(ToolbarItemOrder.Secondary, item.Order);
            Assert.Null(item.IconImageSource);
        });

        // The items run their actions.
        var result = page.Content.GetVisualTreeDescendants().OfType<VisualElement>().Single(element => element.AutomationId == "PropertyCheckResult");
        ((IMenuItemController)page.ToolbarItems[1]).Activate();
        Assert.True(result.IsVisible);
        ((IMenuItemController)page.ToolbarItems[0]).Activate();
        Assert.False(result.IsVisible);
    }

    [Fact]
    public void EveryDemoBelongsToADisplayedCategory()
    {
        foreach (var demo in ComponentDemos.All)
            Assert.Contains(demo.Category, ComponentCategoryInfo.Order);
        foreach (var category in ComponentCategoryInfo.Order)
            Assert.Contains(ComponentDemos.All, demo => demo.Category == category);
    }

    [Fact]
    public void EveryCategoryGalleryListsItsDemosUnderItsOwnRoute()
    {
        // The demo's flyout has one entry per category (DemoFlyout); the routes must not collide with the demo pages'.
        var routes = ComponentCategoryInfo.Order.Select(ComponentCategoryInfo.Route).ToList();
        Assert.Equal(routes.Count, routes.Distinct().Count());
        Assert.DoesNotContain(routes, route => ComponentDemos.All.Any(demo => demo.Route == route));
        foreach (var category in ComponentCategoryInfo.Order)
        {
            var gallery = new ComponentGalleryPage(category);
            var catalog = ((SkUiGrid)gallery.Content).Children.OfType<SkUiScrollView>().Single();
            var buttons = Descendants(catalog).OfType<SkUiButton>().ToList();
            var demos = ComponentDemos.All.Where(demo => demo.Category == category).ToList();
            Assert.Equal(demos.Select(demo => "Open" + demo.Name), buttons.Select(button => button.AutomationId));
            // Buttons name the real control type (never a route key) and what the page is for, then the counterpart.
            Assert.Equal(demos.Select(demo => demo.Title), buttons.Select(button => button.FormattedText!.Spans[0].Text));
            Assert.Equal(demos.Count, demos.Select(demo => demo.Title).Distinct().Count());
        }
    }

    [Fact]
    public void DemosMarkedForAReleaseNameItAndSayWhatChanged()
    {
        foreach (var demo in ComponentDemos.All)
            if (demo.ChangedIn is null)
                Assert.Null(demo.Changes);
            else
            {
                Assert.Matches(@"^\d+\.\d+$", demo.ChangedIn);
                Assert.False(string.IsNullOrWhiteSpace(demo.Changes), demo.Name);
            }
    }

    [Fact]
    public void TheReleaseIsTheOneInDevelopmentWithTheDemosMarkedForIt()
    {
        Assert.Equal("1.20", DemoRelease.Name(new Version(1, 20, 0, 0)));
        // A prerelease is its own release; after a stable release (published, or a patch) the next minor is in development.
        Assert.Equal("1.21", DemoRelease.InDevelopment("1.21.0-Prerelease02"));
        Assert.Equal("1.21", DemoRelease.InDevelopment("1.21.0-Prerelease02+8f53402734"));
        Assert.Equal("1.21", DemoRelease.InDevelopment("1.20.0"));
        Assert.Equal("1.21", DemoRelease.InDevelopment("1.20.1+8f53402734"));
        Assert.Equal("2.0", DemoRelease.InDevelopment("2.0.0-Prerelease01"));
        Assert.Equal("", DemoRelease.InDevelopment(null));
        var product = typeof(SkUiView).Assembly.GetName().Version!;
        Assert.Contains(DemoRelease.Current, new[] { DemoRelease.Name(product), $"{product.Major}.{product.Minor + 1}" });
        Assert.Equal(ComponentDemos.All.Where(demo => demo.ChangedIn == DemoRelease.Current), DemoRelease.Demos);
    }

    [Fact]
    public void NoDemoIsMarkedForALaterReleaseThanTheOneInDevelopment()
    {
        // A typo ("1.12" for "1.21") or a mark ahead of the version would never show on the release page.
        var current = Version.Parse(DemoRelease.Current);
        foreach (var demo in ComponentDemos.All.Where(demo => demo.ChangedIn is not null))
        {
            Assert.True(Version.TryParse(demo.ChangedIn, out var marked), demo.Name);
            Assert.True(marked <= current, $"{demo.Name}: ChangedIn {demo.ChangedIn} is after {DemoRelease.Current}");
        }
    }

    [Fact]
    public void ReleasePageListsTheReleasesDemosWithWhatChangedOrSaysThereAreNone()
    {
        ComponentDemo[] demos =
        [
            new(typeof(SkUiButton), typeof(ButtonDemoPage), "Button", ComponentCategory.BasicControls, () => new ButtonDemoPage(),
                ChangedIn: "9.9", Changes: "Something new"),
            new(typeof(SkUiCoreSheet), typeof(CoreSheetDemoPage), ComponentDemo.SkUiOnlyCounterpart, ComponentCategory.Core,
                () => new CoreSheetDemoPage(), ChangedIn: "9.9", Changes: "Something else")
        ];
        var page = new ReleaseDemosPage("9.9", demos);
        Assert.Equal("New in 9.9", page.Title);
        var buttons = Descendants((SkUiView)page.Content).OfType<SkUiButton>().ToList();
        Assert.Equal(["ReleaseSkUiButton", "ReleaseSkUiCoreSheet"], buttons.Select(button => button.AutomationId));
        Assert.Equal(demos.Select(demo => demo.Title), buttons.Select(button => button.FormattedText!.Spans[0].Text));
        Assert.Equal(["\nSomething new", "\nSomething else"], buttons.Select(button => button.FormattedText!.Spans[1].Text));
        Assert.Equal("\n" + ComponentCategoryInfo.Title(ComponentCategory.Core), buttons[1].FormattedText!.Spans[2].Text);

        var empty = new ReleaseDemosPage("9.9", []);
        Assert.Empty(Descendants((SkUiView)empty.Content).OfType<SkUiButton>());
        var intro = Descendants((SkUiView)empty.Content).OfType<SkUiLabel>().Single(label => label.AutomationId == "ReleaseIntro");
        Assert.StartsWith("No demo page is new or changed in 9.9", intro.Text);
    }

    [Fact]
    public void DemoTitlesSayWhatThePageIsFor()
    {
        var stepper = ComponentDemos.All.Single(demo => demo.PageType == typeof(TypedStepperDemoPage));
        Assert.Equal("SkUiStepper<decimal>", stepper.DisplayName);
        Assert.Equal("SkUiStepper<decimal>: typed values", stepper.Title);
        Assert.Equal("Replaces Stepper", stepper.Description);
        var shimmer = ComponentDemos.All.Single(demo => demo.PageType == typeof(ShimmerContentDemoPage));
        Assert.Equal(nameof(SkUiShimmer), shimmer.DisplayName);
        Assert.Equal("SkUiShimmer: skeleton built from the content", shimmer.Title);
        Assert.Equal("No MAUI counterpart", shimmer.Description);
        var label = ComponentDemos.All.Single(demo => demo.PageType == typeof(LabelDemoPage));
        Assert.Equal(nameof(SkUiLabel), label.Title);
        Assert.Equal("Replaces Label", label.Description);
        foreach (var demo in ComponentDemos.All.Where(demo => demo.Key is not null))
            Assert.False(string.IsNullOrEmpty(demo.Scenario), $"{demo.Name} is a scenario page and should describe its scenario.");
        // A control with several pages titles each one, its main page too, by what it is for.
        foreach (var demo in ComponentDemos.All.Where(demo => ComponentDemos.All.Count(other => other.ComponentType == demo.ComponentType && other.Category == demo.Category) > 1))
            Assert.False(string.IsNullOrEmpty(demo.Scenario), $"{demo.PageType.Name} shares its control with another page and should say what it is for.");
    }

    [Fact]
    public void AllPagesHaveWorkingEditorsAndResetWithoutHandlers()
    {
        // A dispatcher: MAUI's RadioButton template binds its content labels. With this thread as the UI thread, work other
        // threads finish (an image load's completion, a page's async continuation) is queued instead of changing the tree
        // inline on a pool thread while this test changes it ("Collection was modified" in MAUI's ApplyStyleSheets).
        using var dispatcher = SkUiTestHelpers.UseUiThreadDispatcher();
        using var ui = TestUiContext.Install();
        foreach (var demo in ComponentDemos.All)
        {
            var page = demo.Create();
            Assert.Equal(demo.PageType, page.GetType());
            Assert.Equal(demo.Title, page.Title);
            Assert.True(ContainsComponent(page, demo.ComponentType),
                $"{demo.PageType.Name}'s preview does not contain a {demo.ComponentType.Name}.");
            AssertChecksPass(page, "created");
            foreach (var slider in Descendants(page.Editors).OfType<SkUiSlider>()) slider.Value = (slider.Minimum + slider.Maximum) / 2;
            foreach (var toggle in Descendants(page.Editors).OfType<SkUiSwitch>()) toggle.IsToggled = !toggle.IsToggled;
            foreach (var picker in Descendants(page.Editors).OfType<SkUiPicker>()) picker.SelectedIndex = picker.Items.Count - 1;
            AssertChecksPass(page, "edited");
            page.ResetProperties();
            AssertChecksPass(page, "reset");
            Assert.Null(page.SkiaControl.Handler);
        }
    }

    [Fact]
    public void ValueEntriesCommitTypedNumbersToTheirSlidersAndShowTheSlidersValue()
    {
        using var font = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new ButtonDemoPage();
        var skia = (SkUiButton)page.SkiaControl;
        SkUiView root = page.Editors;
        while (root.SkiaParent is { } parent)
            root = parent;
        void Type(string text)
        {
            foreach (var character in text)
                root.FocusManager.KeyDown(SkUiKey.Character, character: character);
        }

        // A whole number: typed text applies on Return only, and a decimal separator is refused (7.5 types 75, clamped to 30).
        var radius = Editor<SkUiSlider>(page, nameof(SkUiButton.CornerRadius));
        var radiusValue = Editor<SkUiNumericEntry>(page, nameof(SkUiButton.CornerRadius) + "Value");
        Assert.Equal((radius.Minimum, radius.Maximum, radius.Value), (radiusValue.Minimum, radiusValue.Maximum, radiusValue.Value!.Value));
        Assert.True(radiusValue.Focus());
        Type("12");
        Assert.Equal(6, radius.Value);
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal((12, 12), (radius.Value, skia.CornerRadius));
        radiusValue.Model.Editor.SelectAll();
        Type("7.5");
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal((30, 30, 30), (radiusValue.Value!.Value, radius.Value, skia.CornerRadius));
        // Past the maximum again, with the slider there already: a later wider range keeps the slider's value, not the typed one
        // (a range that grows brings back the value the entry was asked for: a commit asks for the clamped value, not 125).
        radiusValue.Model.Editor.SelectAll();
        Type("125");
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal((30, 30), (radiusValue.Value!.Value, radius.Value));
        radius.Maximum = 200;
        Assert.Equal((200, 30, 30, 30), (radiusValue.Maximum, radiusValue.Value!.Value, radius.Value, skia.CornerRadius));
        radius.Maximum = 30;
        radiusValue.Unfocus();

        // The slider's value shows unrounded and is not changed back; focus leaving commits typed text.
        var fontSize = Editor<SkUiSlider>(page, nameof(SkUiButton.FontSize));
        var fontSizeValue = Editor<SkUiNumericEntry>(page, nameof(SkUiButton.FontSize) + "Value");
        fontSize.Value = 25.4347826;
        Assert.Equal(25.4347826, fontSizeValue.Value);
        Assert.Equal(25.4347826, fontSize.Value);
        Assert.True(fontSizeValue.Focus());
        Type("20");
        fontSizeValue.Unfocus();
        Assert.Equal((20, 20), (fontSize.Value, skia.FontSize));
        // The entry follows the slider's range, and a value clamped by it does not move the slider.
        fontSize.Maximum = 18;
        Assert.Equal((18, 18), (fontSizeValue.Maximum, fontSizeValue.Value!.Value));
        fontSize.Minimum = 12;
        Assert.Equal(12, fontSizeValue.Minimum);
        Assert.Equal(18, fontSize.Value);
        Assert.Empty(page.CheckProperties());

        // An optional number: off, the entry is empty, disabled and shows the off text; on, it edits the slider's value.
        var widthOn = Editor<SkUiSwitch>(page, nameof(View.WidthRequest) + "On");
        var width = Editor<SkUiSlider>(page, nameof(View.WidthRequest));
        var widthValue = Editor<SkUiNumericEntry>(page, nameof(View.WidthRequest) + "Value");
        Assert.False(widthOn.IsToggled);
        Assert.Equal((false, null, "Own"), (widthValue.IsEnabled, widthValue.Value, widthValue.Placeholder));
        widthOn.IsToggled = true;
        Assert.Equal((true, width.Value), (widthValue.IsEnabled, widthValue.Value!.Value));
        Assert.True(widthValue.Focus());
        Type("150");
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal((150, 150), (width.Value, skia.WidthRequest));
        // Cleared: the slider's value comes back, nothing applied.
        widthValue.Model.Editor.SelectAll();
        root.FocusManager.KeyDown(SkUiKey.Backspace);
        root.FocusManager.KeyDown(SkUiKey.Enter);
        Assert.Equal((150, 150, 150), (widthValue.Value!.Value, width.Value, skia.WidthRequest));
        widthValue.Unfocus();
        widthOn.IsToggled = false;
        Assert.Equal((false, null), (widthValue.IsEnabled, widthValue.Value));

        // Reset shows the initial values.
        page.ResetProperties();
        Assert.Equal((6, 16), (radiusValue.Value!.Value, fontSizeValue.Value!.Value));
        Assert.Empty(page.CheckProperties());
    }

    [Fact]
    public void HeightRequestIsTheControlsOwnUntilItsSwitchSetsOne()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new ButtonDemoPage();
        var skia = page.SkiaControl;
        var native = page.NativeControl!;
        var on = Editor<SkUiSwitch>(page, nameof(View.HeightRequest) + "On");
        var slider = Editor<SkUiSlider>(page, nameof(View.HeightRequest));
        // Off: both previews at their own height, centered; the slider waits, disabled.
        Assert.False(on.IsToggled);
        Assert.False(slider.IsEnabled);
        Assert.Equal(-1, skia.HeightRequest);
        Assert.Equal(-1, native.HeightRequest);
        Assert.Equal(LayoutOptions.Center, skia.VerticalOptions);
        slider.Value = 70;
        Assert.Equal(-1, skia.HeightRequest);
        Assert.Empty(page.CheckProperties());
        // On: the slider's value, within its range.
        on.IsToggled = true;
        Assert.True(slider.IsEnabled);
        Assert.Equal(70, skia.HeightRequest);
        Assert.Equal(70, native.HeightRequest);
        Assert.Empty(page.CheckProperties());
        // A height set on a preview shows (and reaches the other one); unset switches the editor off.
        skia.HeightRequest = 50;
        Assert.Equal(50, slider.Value);
        Assert.Equal(50, native.HeightRequest);
        skia.HeightRequest = -1;
        Assert.False(on.IsToggled);
        Assert.Equal(-1, native.HeightRequest);
        Assert.Empty(page.CheckProperties());
        // Reset: the control's own height again.
        on.IsToggled = true;
        page.ResetProperties();
        Assert.False(on.IsToggled);
        Assert.Equal(-1, skia.HeightRequest);
        Assert.Empty(page.CheckProperties());
    }

    [Fact]
    public void ScrollersFillThePreviewAreaUntilAHeightIsSet()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new ScrollViewDemoPage();
        var on = Editor<SkUiSwitch>(page, nameof(View.HeightRequest) + "On");
        var slider = Editor<SkUiSlider>(page, nameof(View.HeightRequest));
        Assert.False(on.IsToggled);
        Assert.Equal(-1, page.SkiaControl.HeightRequest);
        Assert.Equal(LayoutOptions.Fill, page.SkiaControl.VerticalOptions);
        Assert.Equal(LayoutOptions.Fill, page.NativeControl!.VerticalOptions);
        // The area starts at the page's initial height, and the editor's value is the control's.
        Assert.Equal(140, page.AreaHeight);
        on.IsToggled = true;
        Assert.Equal(slider.Value, page.SkiaControl.HeightRequest);
        Assert.Equal(LayoutOptions.Center, page.SkiaControl.VerticalOptions);
        page.ResetProperties();
        Assert.Equal(LayoutOptions.Fill, page.SkiaControl.VerticalOptions);
        Assert.Equal(140, page.AreaHeight);
    }

    [Fact]
    public void FixedHeightPagesStartAtTheirHeightAndControlsWithoutOneGetIt()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var image = new ImageDemoPage();
        Assert.True(Editor<SkUiSwitch>(image, nameof(View.HeightRequest) + "On").IsToggled);
        Assert.Equal(150, image.SkiaControl.HeightRequest);
        // An empty view has no size of its own: once loaded it gets a fixed one, also after Reset.
        var view = new ViewDemoPage();
        Assert.Equal(-1, view.SkiaControl.HeightRequest);
        view.SizeToControl();
        Assert.True(Editor<SkUiSwitch>(view, nameof(View.HeightRequest) + "On").IsToggled);
        Assert.True(Editor<SkUiSwitch>(view, nameof(View.WidthRequest) + "On").IsToggled);
        Assert.True(view.SkiaControl.HeightRequest > 0);
        view.ResetProperties();
        Assert.True(view.SkiaControl.HeightRequest > 0);
        Assert.Empty(view.CheckProperties());
    }

    [Fact]
    public void ThePreviewAreaGrowsWithAControlAtItsOwnHeight()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new PickerMultipleDemoPage();
        var picker = page.SkiaControl;
        page.SizeToControl();
        var initial = page.AreaHeight;
        var own = ((IView)picker).Measure(picker.WidthRequest, double.PositiveInfinity).Height;
        Assert.True(own > 0 && Math.Abs(initial - Math.Ceiling(own) - 48) < 0.5, $"area {initial} for a picker {own} tall");
        // Taller (more token lines): the area follows.
        picker.MinimumHeightRequest = 200;
        page.GrowAreaForOwnHeight();
        Assert.True(page.AreaHeight >= 248, $"area {page.AreaHeight}");
        // Shorter again: the area stays (only the splitter shortens it).
        var grown = page.AreaHeight;
        picker.MinimumHeightRequest = -1;
        page.GrowAreaForOwnHeight();
        Assert.Equal(grown, page.AreaHeight);
        page.ResetProperties();
        Assert.Equal(initial, page.AreaHeight);
        // A fixed height is the slider's: the control's own no longer moves the area.
        Editor<SkUiSwitch>(page, nameof(View.HeightRequest) + "On").IsToggled = true;
        var fixedArea = page.AreaHeight;
        picker.MinimumHeightRequest = 400;
        page.GrowAreaForOwnHeight();
        Assert.Equal(fixedArea, page.AreaHeight);
    }

    [Fact]
    public void ARenderedFrameOfAGrownControlGrowsThePreviewArea()
    {
        // The real path: the control's measure changes, the surface root reports the frame's paint invalidation, and the
        // check (dispatched, inline here) grows the area.
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new PickerMultipleDemoPage();
        using var surface = new SkUiTestSurface(page.PreviewHost, 640, 300);
        surface.Frame();
        page.SizeToControl();
        var initial = page.AreaHeight;
        page.SkiaControl.MinimumHeightRequest = 200;
        surface.Frame();
        Assert.True(page.AreaHeight >= 248 && page.AreaHeight > initial, $"area {initial} -> {page.AreaHeight}");
    }

    [Fact]
    public void PreviewsThatCannotGrowTheAreaDispatchNoHeightCheckPerFrame()
    {
        // The surface root reports a paint invalidation every frame something in it changes (a scroller scrolled, an animation):
        // a filling or fixed-height preview's area does not follow the control, so those frames schedule nothing.
        var counting = new CountingDispatcher();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher(counting);
        int Dispatches(ComponentDemoPage page, Action change)
        {
            using var surface = new SkUiTestSurface(page.PreviewHost, 640, 300);
            surface.Frame();
            page.SizeToControl();
            var before = counting.Count;
            for (var frame = 0; frame < 5; frame++)
            {
                change();
                surface.Frame();
            }
            return counting.Count - before;
        }
        var scroller = new ScrollViewDemoPage();
        Assert.Equal(0, Dispatches(scroller, () => scroller.SkiaControl.Opacity = scroller.SkiaControl.Opacity < 1 ? 1 : 0.5));
        var picker = new PickerMultipleDemoPage();
        Editor<SkUiSwitch>(picker, nameof(View.HeightRequest) + "On").IsToggled = true;
        Assert.Equal(0, Dispatches(picker, () => picker.SkiaControl.Opacity = picker.SkiaControl.Opacity < 1 ? 1 : 0.5));
        // At its own height the check still runs (once per changed frame).
        var own = new PickerMultipleDemoPage();
        Assert.True(Dispatches(own, () => own.SkiaControl.Opacity = own.SkiaControl.Opacity < 1 ? 1 : 0.5) > 0);
    }

    /// <summary>Runs dispatched actions at once and counts them.</summary>
    private sealed class CountingDispatcher : IDispatcher
    {
        public int Count { get; private set; }
        public bool IsDispatchRequired => false;
        public bool Dispatch(Action action)
        {
            Count++;
            action();
            return true;
        }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }

    [Fact]
    public void AControlTakingTheWholeWidthStartsAtItsNaturalWidth()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = new SliderDemoPage();
        using var surface = new SkUiTestSurface(page.PreviewHost, 800, 200);
        surface.Frame();
        page.SizeToControl();
        Assert.True(Editor<SkUiSwitch>(page, nameof(View.WidthRequest) + "On").IsToggled);
        Assert.True(page.SkiaControl.WidthRequest is > 0 and < 800, $"WidthRequest {page.SkiaControl.WidthRequest}");
        Assert.Equal(page.SkiaControl.WidthRequest, page.NativeControl!.WidthRequest);
        // A label's natural width is its own: no fixed width.
        var label = new LabelDemoPage();
        using var labelSurface = new SkUiTestSurface(label.PreviewHost, 800, 200);
        labelSurface.Frame();
        label.SizeToControl();
        Assert.False(Editor<SkUiSwitch>(label, nameof(View.WidthRequest) + "On").IsToggled);
    }

    [Fact]
    public void ColorEditorsOfferTransparentAndTheNeutralsFirstAndEachColorOnce()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        ComponentDemoPage page = new ButtonDemoPage();
        SkUiButton[] Swatches(string name) => Descendants(page.Editors).OfType<SkUiButton>()
            .Where(button => button.AutomationId is { } id && id.StartsWith("Edit" + name, StringComparison.Ordinal) && int.TryParse(id[(name.Length + 4)..], out _))
            .ToArray();
        Color[] Colors(string name) => Swatches(name).Skip(1).Select(button => ((SolidColorBrush)button.Background).Color).ToArray();
        Color[] neutrals = [Microsoft.Maui.Graphics.Colors.White, Color.FromArgb("#D1D5DB"), Color.FromArgb("#4B5563"), Microsoft.Maui.Graphics.Colors.Black];
        // Transparent first (drawn as stripes), then white, light gray, dark gray and black, the initial color and the samples (one
        // black: no near-black ink).
        var fill = Swatches(nameof(SkUiButton.FillColor));
        Assert.IsType<LinearGradientBrush>(fill[0].Background);
        Assert.Equal([.. neutrals, DemoColors.Accent, DemoColors.SampleA, DemoColors.SampleB], Colors(nameof(SkUiButton.FillColor)));
        // The ink only where it is the initial color.
        Assert.Equal([.. neutrals, DemoColors.Ink, DemoColors.SampleA, DemoColors.SampleB], Colors(nameof(SkUiButton.BorderColor)));
        // The button's text starts white on both buttons (the native one would otherwise take the platform's color).
        Assert.Equal(Microsoft.Maui.Graphics.Colors.White, ((SkUiButton)page.SkiaControl).TextColor);
        Assert.Equal(Microsoft.Maui.Graphics.Colors.White, ((Button)page.NativeControl!).TextColor);
        page.ResetProperties();
        Assert.Equal(Microsoft.Maui.Graphics.Colors.White, ((Button)page.NativeControl!).TextColor);
        // An initial color the palette has already is not offered twice (an avatar's white border).
        page = new AvatarViewDemoPage();
        Assert.Equal([.. neutrals, DemoColors.SampleA, DemoColors.SampleB], Colors(nameof(SkUiAvatarView.BorderColor)));
        // A color the look gives while unset starts unset, with a first swatch that unsets it again (before transparent).
        var textColor = Swatches(nameof(SkUiAvatarView.TextColor));
        Assert.Equal("Look", textColor[0].Text);
        Assert.IsType<LinearGradientBrush>(textColor[1].Background);
        Assert.Equal([.. neutrals, DemoColors.SampleA, DemoColors.SampleB], textColor.Skip(2).Select(button => ((SolidColorBrush)button.Background).Color));
        Assert.Null(((SkUiAvatarView)page.SkiaControl).TextColor);
        Assert.False(page.NativeControl!.IsSet(global::CommunityToolkit.Maui.Views.AvatarView.TextColorProperty));
    }

    /// <summary>The colors of a control's text, each of which its page has an editor for.</summary>
    private static readonly string[] TextColors =
    [
        nameof(SkUiLabel.TextColor), nameof(SkUiEntry.PlaceholderColor), nameof(SkUiPicker.TitleColor), nameof(SkUiSegmentedControl.SelectedTextColor),
        nameof(SkUiTabView.HeaderTextColor), nameof(SkUiTabView.SelectedHeaderTextColor), nameof(SkUiNumericEntry.ButtonTextColor)
    ];

    [Fact]
    public void PagesOfControlsShowingTextHaveEditorsForItsColors()
    {
        using var dispatcher = SkUiTestHelpers.UseUiThreadDispatcher();
        using var ui = TestUiContext.Install();
        var missing = new List<string>();
        foreach (var demo in ComponentDemos.All)
        {
            var colors = TextColors.Where(name => demo.ComponentType.GetProperty(name)?.PropertyType == typeof(Color)).ToList();
            if (colors.Count == 0)
                continue;
            var titles = demo.Create().EditorDescriptions.Select(editor => editor.Title).ToHashSet();
            missing.AddRange(colors.Where(name => !titles.Contains(name)).Select(name => $"{demo.PageType.Name}.{name}"));
        }
        Assert.Empty(missing);
    }

    private static void AssertChecksPass(ComponentDemoPage page, string when)
    {
        var failures = page.CheckProperties();
        Assert.True(failures.Length == 0, $"{page.GetType().Name} ({when}): {string.Join(", ", failures)}");
    }

    [Fact]
    public void EditorsFollowWhatTheUserChangesOnThePreviews()
    {
        var page = new EntryDemoPage();
        var skia = (SkUiEntry)page.SkiaControl;
        var native = (Entry)page.NativeControl!;
        var reveal = Editor<SkUiSwitch>(page, nameof(SkUiEntry.IsPasswordRevealed));
        var text = Editor<SkUiEntry>(page, nameof(SkUiEntry.Text));

        // The reveal button sets the property as the editor would have.
        skia.IsPasswordRevealed = true;
        Assert.True(reveal.IsToggled);
        // Typed on either preview: the editor shows it and applies it to the other preview.
        skia.Text = "typed in SkUi";
        Assert.Equal("typed in SkUi", text.Text);
        Assert.Equal("typed in SkUi", native.Text);
        native.Text = "typed in MAUI";
        Assert.Equal("typed in MAUI", text.Text);
        Assert.Equal("typed in MAUI", skia.Text);
        AssertChecksPass(page, "edited on the previews");
    }

    [Fact]
    public void AClearedNumericValueStaysCleared()
    {
        var page = new NumericEntryDemoPage();
        var skia = (SkUiNumericEntry)page.SkiaControl;
        var value = Editor<SkUiSlider>(page, nameof(SkUiNumericEntry.Value));
        skia.Value = null; // the user cleared the field (AllowNull)
        Assert.Null(skia.Value);
        Assert.Equal(25, value.Value);
        skia.Value = 40;
        Assert.Equal(40, value.Value);
    }

    [Fact]
    public void TheProductVersionKeepsItsSuffixOnEveryPlatform()
    {
        // The Apple SDKs set $(Version) to $(ApplicationDisplayVersion) ("1.21.0") in every project: without the full version as
        // InformationalVersion, the demo built for iOS or Mac Catalyst took a prerelease for the stable release and showed "New in 1.22".
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var props = System.Xml.Linq.XDocument.Load(Path.Combine(directory.FullName, "Directory.Build.props"));
        Assert.Equal("$(Version)", props.Descendants("InformationalVersion").Single().Value);
    }

    [Fact]
    public void ACardInsertedIntoTheLoopingStripKeepsTheOtherCardsViews()
    {
        var page = new VirtualHorizontalStackLayoutDemoPage();
        var scroller = (SkUiScrollView)page.SkiaControl;
        var strip = (SkUiVirtualHorizontalStackLayout)scroller.Content!;
        strip.VirtualScrollMode = SkUiVirtualScrollMode.Loop;
        strip.PrefetchBudget = TimeSpan.FromSeconds(10);
        SkUiTestHelpers.Arrange(scroller, 340, 180);
        SkUiTestHelpers.Arrange(scroller, 340, 180);
        var first = strip.FirstVisibleIndex;
        var shown = strip.GetRealizedView(first + 1);
        Assert.NotNull(shown);
        var insert = Descendants(page.Editors).OfType<SkUiButton>().Single(button => button.AutomationId == "Insertacardafterthefirstshown");
        SkUiTestHelpers.Arrange(insert, 200, 40);
        insert.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(100, 20), TimeSpan.FromSeconds(1)));
        insert.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, new Point(100, 20), TimeSpan.FromSeconds(1.05)));
        SkUiTestHelpers.Arrange(scroller, 340, 180);

        // The card that showed after the first one moved one index on, in the same view; the new card is at its old index.
        Assert.Same(shown, strip.GetRealizedView(first + 2));
        Assert.Equal("Inserted 1", ((SkUiLabel)((SkUiBorder)strip.GetRealizedView(first + 1)!).Content!).Text);
    }

    [Fact]
    public void TilePhotosRemovedThenResetKeepTheSecondPhotoEditor()
    {
        var page = new TileLayoutDemoPage();
        var remove = Descendants(page.Editors).OfType<SkUiButton>().Single(button => button.AutomationId == "Removephoto");
        SkUiTestHelpers.Arrange(remove, 200, 40);
        for (var index = 0; index < 20; index++)
        {
            remove.Touch(new SkUiTouchEvent(2 * index + 1, SkUiTouchAction.Pressed, new Point(100, 20), TimeSpan.FromSeconds(index)));
            remove.Touch(new SkUiTouchEvent(2 * index + 1, SkUiTouchAction.Released, new Point(100, 20), TimeSpan.FromSeconds(index + 0.05)));
        }
        Assert.Equal(2, ((SkUiTileLayout)page.SkiaControl).Children.Count);
        page.ResetProperties();
        AssertChecksPass(page, "reset after removing photos");
    }

    [Fact]
    public void EditorsDoNotApplyAnEffectiveIsEnabled()
    {
        var page = new ButtonDemoPage();
        var canExecute = Editor<SkUiSwitch>(page, nameof(Command.CanExecute));
        var isEnabled = Editor<SkUiSwitch>(page, nameof(VisualElement.IsEnabled));

        // A command that cannot execute disables MAUI's button without its IsEnabled being set (MAUI coerces it); the editor
        // stays as set, and both buttons are enabled again with the command.
        canExecute.IsToggled = false;
        Assert.False(page.NativeControl!.IsEnabled);
        Assert.True(isEnabled.IsToggled);
        canExecute.IsToggled = true;
        Assert.True(page.SkiaControl.IsEnabled);
        Assert.True(page.NativeControl.IsEnabled);
    }

    [Fact]
    public void EditorTitlesGoBesideTheirEditorsWhenThereIsRoom()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        // The titles measure in the demo's fonts, which only the app registers (Linux CI has no system fallback).
        using var regular = SkUiTestHelpers.UseBundledFont(DemoFonts.OpenSansRegular);
        using var semibold = SkUiTestHelpers.UseBundledFont(DemoFonts.OpenSansSemibold);
        var page = new ButtonDemoPage();
        var root = (SkUiView)page.Editors;
        while (root.Parent is SkUiView parent)
            root = parent;
        // Specific and common editors, of several kinds: a slider (in a row with its value), a picker, an optional number (its
        // switch first, then the slider), a switch.
        var editors = new SkUiView[]
        {
            Editor<SkUiSlider>(page, "ContentLayout spacing"), Editor<SkUiPicker>(page, nameof(SkUiButton.ContentLayout)),
            Editor<SkUiSwitch>(page, nameof(View.WidthRequest) + "On"), Editor<SkUiSwitch>(page, "HwAccelerated"),
            Editor<SkUiPicker>(page, nameof(VisualElement.FlowDirection))
        };
        var titles = new[] { "ContentLayout spacing", nameof(SkUiButton.ContentLayout), nameof(View.WidthRequest), "HwAccelerated", nameof(VisualElement.FlowDirection) }
            .Select(text => Descendants(page.Editors).OfType<SkUiLabel>().First(label => label.Text == text)).ToArray();

        page.UpdateEditorLayout(800);
        SkUiTestHelpers.Arrange(root, 800, 3000);
        var left = Bounds(editors[0]).Left;
        Assert.True(left > 0, $"Editors start at {left}, right of the titles");
        for (var index = 0; index < editors.Length; index++)
        {
            var editor = Bounds(editors[index]);
            var title = Bounds(titles[index]);
            Assert.True(Math.Abs(editor.Left - left) < 0.5, $"{titles[index].Text}: editor at {editor.Left}, not lined up at {left}");
            Assert.True(title.Right <= left, $"{titles[index].Text}: title ends at {title.Right}, past the editors at {left}");
            Assert.True(title.Center.Y > editor.Top && title.Center.Y < editor.Bottom, $"{titles[index].Text}: title {title} not beside its editor {editor}");
        }

        // A phone in portrait: each title above its editor, which takes the whole width.
        page.UpdateEditorLayout(400);
        SkUiTestHelpers.Arrange(root, 400, 3000);
        for (var index = 0; index < editors.Length; index++)
        {
            var editor = Bounds(editors[index]);
            var title = Bounds(titles[index]);
            Assert.True(Math.Abs(editor.Left - title.Left) < 0.5, $"{titles[index].Text}: editor at {editor.Left}, title at {title.Left}");
            Assert.True(title.Bottom <= editor.Top, $"{titles[index].Text}: title {title} not above its editor {editor}");
        }

        static Rect Bounds(SkUiView view) => SkUiDiagnostics.GetRootBounds(view) ?? throw new InvalidOperationException("Not in a drawn tree.");
    }

    internal static T Editor<T>(ComponentDemoPage page, string name) where T : SkUiView =>
        Descendants(page.Editors).OfType<T>().Single(editor => editor.AutomationId == "Edit" + name);

    private static bool ContainsComponent(ComponentDemoPage page, Type type)
    {
        if (ContainsInstanceOf(page.SkiaControl, type)) return true;
        // A Core sheet is never placed in a tree: it shows over the surface (ShowAsync), so its page holds the sheet it shows.
        if (page is CoreSheetDemoPage sheetPage) return type.IsInstanceOfType(sheetPage.Form);
        if (page.SkiaControl is SkUiCoreHost { Content: { } root })
            return ContainsCoreInstance(root, type);
        return false;
    }

    private static bool ContainsInstanceOf(ISkUiView view, Type type)
    {
        if (type.IsInstanceOfType(view)) return true;
        return view is SkUiView node && node.SkiaChildren.Any(child => ContainsInstanceOf(child, type));
    }

    private static bool ContainsCoreInstance(ISkUiCoreNode node, Type type)
    {
        if (type.IsInstanceOfType(node)) return true;
        if (node is SkUiCorePanel panel)
        {
            foreach (var child in panel.Children)
            {
                if (ContainsCoreInstance(child, type))
                    return true;
            }
        }
        else if (node is SkUiCoreContentView { Content: { } content })
        {
            return ContainsCoreInstance(content, type);
        }
        else if (node is SkUiCoreShimmer shimmer)
        {
            return (shimmer.SkeletonContent is { } skeleton && ContainsCoreInstance(skeleton, type))
                || (shimmer.Content is { } loaded && ContainsCoreInstance(loaded, type));
        }

        return false;
    }

    [Fact]
    public void LabelEditorsUpdateBothPreviewsAndReset()
    {
        var page = new LabelDemoPage();
        Assert.Empty(page.CheckProperties());
        var editor = Descendants(page.Editors).OfType<SkUiEditor>().Single();
        editor.Text = "Changed\nMultiline";
        Assert.Equal("Changed\nMultiline", ((SkUiLabel)page.SkiaControl).Text);
        Assert.Equal("Changed\nMultiline", ((Label)page.NativeControl!).Text);
        Assert.Empty(page.CheckProperties());
        page.ResetProperties();
        Assert.NotEqual("Changed\nMultiline", editor.Text);
        Assert.Empty(page.CheckProperties());
        page.UpdateComparisonLayout(900);
        Assert.True(page.IsWide);
        page.UpdateComparisonLayout(390);
        Assert.False(page.IsWide);
    }

    [Fact]
    public void ControlsGalleryListsEveryControlOnceWithASampleAndATryItButton()
    {
        // One row per control type, opening its main demo (the page without a Key) where it has one.
        Assert.Equal(ComponentDemos.All.Select(demo => demo.ComponentType).Distinct().OrderBy(type => type.FullName),
            ControlsGalleryPage.Demos.Select(demo => demo.ComponentType).OrderBy(type => type.FullName));
        foreach (var demo in ControlsGalleryPage.Demos)
        {
            Assert.True(demo.Key is null || ComponentDemos.All.All(other => other.ComponentType != demo.ComponentType || other.Key is not null),
                $"{demo.DisplayName} should open its main demo.");
            Assert.False(ControlsGalleryPage.Sample(demo.ComponentType) is SkUiLabel { Text: ControlsGalleryPage.NoSampleText },
                $"{demo.DisplayName} has no sample in the controls gallery.");
        }
        var page = new ControlsGalleryPage();
        Assert.Equal(ControlsGalleryPage.Demos.Count, page.RowCount);
        var stack = (SkUiView)((SkUiScrollView)page.Content).Content!;
        var buttons = Descendants(stack).OfType<SkUiButton>().Where(button => button.AutomationId?.StartsWith("TryIt") == true).ToList();
        // Rows follow the flyout's category order.
        Assert.Equal(ComponentCategoryInfo.Order.SelectMany(category => ControlsGalleryPage.Demos.Where(demo => demo.Category == category))
            .Select(demo => "TryIt" + demo.Name), buttons.Select(button => button.AutomationId));
    }

    [Fact]
    public void APreviewAtItsOwnHeightGrowsTheAreaAndAScrollerKeepsIt()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        using var ui = TestUiContext.Install();
        using var font = SkUiTestHelpers.UseBundledFont();
        // The several-choices picker starts at its own height: its token lines grow the area.
        var pickerPage = new PickerMultipleDemoPage();
        var picker = (SkUiPicker)pickerPage.SkiaControl;
        picker.FontFamily = SkUiTestHelpers.BundledFontFamily;
        picker.SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens;
        pickerPage.SizeToControl();
        var before = pickerPage.AreaHeight;
        picker.SelectAll();
        pickerPage.GrowAreaForOwnHeight();
        Assert.True(pickerPage.AreaHeight > before + 30, $"the area stayed {pickerPage.AreaHeight} (was {before})");

        // A scroller filling the area measures to its whole content: its area does not follow it.
        var scrollerPage = new ColorSchemesDemoPage();
        scrollerPage.SizeToControl();
        var area = scrollerPage.AreaHeight;
        // Content taller than the area (headless text may measure shorter than the page's own content does on a device).
        ((SkUiScrollView)scrollerPage.SkiaControl).Content = new SkUiBox { HeightRequest = 2 * area };
        scrollerPage.GrowAreaForOwnHeight();
        Assert.Equal(area, scrollerPage.AreaHeight);
    }

    [Fact]
    public void DraggerPreviewsResizeTheirPanelWhereverTheyAreShown()
    {
        // The resize handling lives in the preview builders, so the controls gallery's previews work like the demo pages'.
        var down = new SkUiKeyEvent(SkUiKey.Down, SkUiKeyModifiers.None, false);
        DraggerDemoPage.CreatePreview(out var panel, out var dragger);
        var height = panel.HeightRequest;
        Assert.True(((ISkUiKeyHandler)dragger).OnKeyDown(down));
        Assert.True(panel.HeightRequest > height);

        CoreDraggerDemoPage.CreateHost(out var corePanel, out var coreDragger);
        var coreHeight = corePanel.Height;
        Assert.True(((ISkUiKeyHandler)coreDragger).OnKeyDown(down));
        Assert.True(corePanel.Height > coreHeight);
    }

    [Fact]
    public void ControlsGalleryPutsSamplesBesideTheirNamesOnWidePagesAndUnderThemOnNarrowOnes()
    {
        // The row names' family, so they measure on Linux CI too.
        using var _ = SkUiTestHelpers.UseBundledFont(DemoFonts.OpenSansSemibold);
        var page = new ControlsGalleryPage();
        Assert.Null(page.IsWide);
        var scroll = (SkUiScrollView)page.Content;
        var stack = (SkUiView)scroll.Content!;
        var label = Descendants(stack).OfType<SkUiLabel>().First(label => label.Text == nameof(SkUiSwitch));
        var sample = Descendants(stack).OfType<SkUiSwitch>().Single();
        var tryIt = Descendants(stack).OfType<SkUiButton>().Single(button => button.AutomationId == "TryIt" + nameof(SkUiSwitch));
        foreach (var (width, wide) in new[] { (900.0, true), (360.0, false) })
        {
            page.UpdateLayout(width);
            Assert.Equal(wide, page.IsWide);
            SkUiTestHelpers.Arrange(scroll, width, 800);
            var labelBounds = label.Frame;
            Assert.True(labelBounds.Width > 0 && labelBounds.Height > 0, $"name: {labelBounds}");
            var sampleBounds = sample.Frame;
            // Try it stays inside its card (on a 360-wide phone too).
            Assert.True(tryIt.Frame.Right <= ((SkUiView)tryIt.Parent!).Width + 0.5, $"Try it: {tryIt.Frame} in {((SkUiView)tryIt.Parent!).Width}");
            if (wide)
                Assert.True(sampleBounds.Y < labelBounds.Bottom && sampleBounds.X >= labelBounds.Right, $"beside: {labelBounds} {sampleBounds}");
            else
                Assert.True(sampleBounds.Y >= labelBounds.Bottom, $"under: {labelBounds} {sampleBounds}");
            // Every sample measures, lays out and draws.
            SkUiTestHelpers.Arrange(stack, width, double.PositiveInfinity);
            using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo((int)width, 400));
            stack.Paint(surface.Canvas);
        }
    }

    [Fact]
    public void ControlsGalleryIsReadAndTabbedThroughAroundItsLiveSamples()
    {
        // An open modal sheet as a sample took the whole page from screen readers and the Tab key, wherever the page was scrolled.
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        using var font = SkUiTestHelpers.UseBundledFont(DemoFonts.OpenSansSemibold);
        var page = new ControlsGalleryPage();
        page.UpdateLayout(360);
        var scroll = (SkUiScrollView)page.Content;
        using var surface = new SkUiTestSurface(scroll, 360, 700);
        var time = 0d;
        void Settle()
        {
            for (var frame = 0; frame < 60; frame++)
                surface.Frame(time += 16);
        }

        Settle();
        Assert.Null(scroll.ModalPane);
        var rows = Descendants(scroll).OfType<SkUiButton>().Where(button => button.AutomationId?.StartsWith("TryIt") == true).ToList();
        Assert.Equal(page.RowCount, scroll.FocusManager.GetTabOrder().OfType<SkUiButton>().Count(rows.Contains));
        // Every row is read once it is scrolled to: its Try it button is a stop. The sheet sample is open, read as a pane in its row.
        var unread = rows.ToHashSet();
        var panes = new HashSet<bool>();
        for (var y = 0d; ; y += 500)
        {
            _ = scroll.ScrollToAsync(0, y, false);
            Settle();
            var tree = SkUiSemanticsTree.Build(scroll);
            foreach (var node in tree.Flatten())
                if (node is { IsReadingStop: true, Source: SkUiButton button })
                    unread.Remove(button);
            panes.UnionWith(tree.Panes.Select(pane => pane.Pane!.Value.IsModal));
            if (y > ((SkUiView)scroll.Content!).Height)
                break;
        }
        Assert.Empty(unread.Select(button => button.AutomationId));
        Assert.False(Assert.Single(panes));
    }

    [Fact]
    public void ControlsGalleryShowsItsOpenSheetWithItsTitleAndList()
    {
        // The sample is far down the page: laid out below what shows, it was blank under its grabber and filled its frame.
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        using var font = SkUiTestHelpers.UseBundledFont(DemoFonts.OpenSansSemibold);
        var page = new ControlsGalleryPage();
        page.UpdateLayout(360);
        var scroll = (SkUiScrollView)page.Content;
        using var surface = new SkUiTestSurface(scroll, 360, 700);
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(frame * 16);
        var sheet = Assert.Single(Descendants(scroll).OfType<SkUiSheet>(), sheet => sheet.IsOpen);
        var content = (SkUiVerticalStackLayout)sheet.Content!;
        Assert.True(content.Height > 0);
        Assert.Equal(content.DesiredSize.Height, content.Height, 1);
        Assert.InRange(sheet.Position, content.Height + 1, sheet.Height - 40); // the text over it shows above
    }

    [Fact]
    public void GalleryShowsTheNarrowScreenNoteWhileThePageIsTooNarrowOrTooShort()
    {
        var gallery = new ComponentGalleryPage(ComponentCategory.BasicControls);
        Assert.False(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(390, 760); // phone, portrait
        Assert.True(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(844, 340); // phone, landscape: wide enough for side by side, but no room for the editors
        Assert.True(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(820, 1100); // tablet
        Assert.False(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(1280, 648); // tablet, landscape (Pixel Tablet under the status, toolbar and navigation bars)
        Assert.False(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(600, 900); // small tablet, portrait: stacks the previews
        Assert.True(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(1280, ComponentDemoPage.SideBySideMinWidth); // desktop window
        Assert.False(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(ComponentDemoPage.SideBySideMinWidth, ComponentGalleryPage.NarrowNoteMinHeight); // at both limits
        Assert.False(gallery.ShowsNarrowNote);
        gallery.UpdateNarrowNote(1280, ComponentGalleryPage.NarrowNoteMinHeight - 1); // wide, just too short
        Assert.True(gallery.ShowsNarrowNote);
    }

    [Fact]
    public void SearchFiltersDemosAndPagesByEveryWordOfTheQuery()
    {
        DemoSearchItem[] pages = [new("Stress", "Performance · Page", "//stress")];
        var search = new DemoSearchPage(pages);
        Assert.Equal(ComponentDemos.All.Count + pages.Length, search.Results.Count());
        Assert.Equal($"{ComponentDemos.All.Count + pages.Length} demos", search.Summary);
        // The MAUI counterpart and the category match as well as the control's type.
        search.SearchBar.Text = "searchbar";
        Assert.Equal(["demo-SkUiSearchBar"], search.Results.Select(item => item.Route));
        Assert.Equal("1 demo", search.Summary);
        search.SearchBar.Text = "  core   SHIMMER ";
        Assert.Equal(["demo-SkUiCoreShimmer", "demo-SkUiCoreShimmerBone"], search.Results.Select(item => item.Route));
        search.SearchBar.Text = "stress";
        Assert.Equal(["//stress"], search.Results.Select(item => item.Route));
        search.SearchBar.Text = "nothing like this";
        Assert.Empty(search.Results);
        Assert.Equal("No demo matches \"nothing like this\".", search.Summary);
    }

    [Fact]
    public void ControlSpecificEditorsComeBeforeTheCommonOnes()
    {
        var page = new GridDemoPage();
        var captions = Descendants(page.Editors).OfType<SkUiLabel>().Select(label => label.Text).ToList();
        Assert.Equal(nameof(SkUiGrid.Padding), captions[0]);
        var common = captions.IndexOf("Common properties");
        Assert.True(common > captions.IndexOf("SpanLastCell"));
        Assert.Equal("HwAccelerated", captions[common + 1]);
    }

    [Fact]
    public void LabelFontFamilyChoiceUsesRegisteredAndSystemNames()
    {
        var page = new LabelDemoPage();
        var picker = Descendants(page.Editors).OfType<SkUiPicker>().Single(picker => picker.Title == nameof(SkUiLabel.FontFamily));
        picker.SelectedIndex = picker.Items.IndexOf(DemoFonts.Lobster);
        Assert.Equal(DemoFonts.Lobster, ((SkUiLabel)page.SkiaControl).FontFamily);
        Assert.Equal(DemoFonts.Lobster, ((Label)page.NativeControl!).FontFamily);
        Assert.Empty(page.CheckProperties());
        page.ResetProperties();
        Assert.Null(((SkUiLabel)page.SkiaControl).FontFamily);
    }

    private static IEnumerable<SkUiView> Descendants(SkUiView root)
    {
        foreach (var child in root.SkiaChildren.OfType<SkUiView>())
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
}
