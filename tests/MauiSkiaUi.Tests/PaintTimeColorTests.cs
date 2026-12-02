using System.Reflection;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Color scheme defaults are resolved when painting (decision D8 of plan 1.19, step C1): a tree made before
/// <see cref="SkUiColorScheme.Current"/> changes, or before a token of it changes in place, draws as a tree made after it,
/// on both layers, and keeps the colors the app set. <c>null</c> is "not set" on every color property (D14, G4).
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class PaintTimeColorTests
{
    private const int Width = 200;
    private const int Height = 420;

    private static readonly PropertyInfo ValidateValue =
        typeof(BindableProperty).GetProperty("ValidateValue", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("MAUI's BindableProperty.ValidateValue is gone; find where it keeps validateValue now.");

    [Fact]
    public void EveryColorBindablePropertyTakesNullAsNotSet()
    {
        var types = EnumValidationTests.Assemblies.SelectMany(a => a.GetTypes()).Select(EnumValidationTests.Closed).OfType<Type>().ToList();
        var nullability = new NullabilityInfoContext();
        var failures = new List<string>();
        var probed = 0;
        foreach (var type in types.Where(EnumValidationTests.DeclaresBindableProperties))
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (field.GetValue(null) is not BindableProperty { ReturnType: var returnType, IsReadOnly: false } property || returnType != typeof(Color))
                continue;
            var name = $"{type.Name}.{property.PropertyName}";
            if (ValidateValue.GetValue(property) is BindableProperty.ValidateValueDelegate validate && !validate(null!, null))
                failures.Add($"{name} rejects null");
            // The CLR property, when it has one (not an attached property): a non-null getter returns the default once unset.
            var clr = type.GetProperty(property.PropertyName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (clr?.GetMethod is null || nullability.Create(clr).ReadState != NullabilityState.NotNull)
                continue;
            if (EnumValidationTests.Concrete(type, types) is not { } concrete)
                continue;
            var target = (BindableObject)EnumValidationTests.Make(concrete);
            target.SetValue(property, Colors.Red);
            target.SetValue(property, null);
            probed++;
            if (clr.GetValue(target) is null)
                failures.Add($"{name}: the getter returns null once the property is unset (read the default: `?? SkUiColors.X`, or mark it Color?)");
        }
        Assert.True(probed > 20, $"only {probed} non-null color getters probed");
        if (failures.Count > 0)
            Assert.Fail(string.Join(Environment.NewLine, failures.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void GettersReadTheCurrentSchemeUntilSetAndKeepASetColor()
    {
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var label = new SkUiLabel();
            var slider = new SkUiSlider();
            var coreLabel = new SkUiCoreLabel();
            var coreSwitch = new SkUiCoreSwitch();
            var setLabel = new SkUiLabel { TextColor = Colors.Red };
            var setCoreLabel = new SkUiCoreLabel().SetTextColor(Colors.Red);
            var dark = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = dark;
            Assert.Equal(dark.DefaultForeground, label.TextColor);
            Assert.Equal(dark.TrackOff, slider.MaximumTrackColor);
            Assert.Equal(dark.DefaultForeground, coreLabel.TextColor);
            Assert.Equal(dark.Accent, coreSwitch.OnColor);
            Assert.Null(label.GetValue(SkUiLabel.TextColorProperty)); // not set: no snapshot of the old scheme
            Assert.Equal(Colors.Red, setLabel.TextColor);
            Assert.Equal(Colors.Red, setCoreLabel.TextColor);

            setLabel.TextColor = null; // back to the default
            Assert.Equal(dark.DefaultForeground, setLabel.TextColor);
            Assert.Throws<ArgumentNullException>(() => setLabel.SetTextColor(null!)); // fluent setters still throw
            Assert.Throws<ArgumentNullException>(() => setCoreLabel.SetTextColor(null!));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATreeMadeBeforeTheSchemeChangesDrawsAsAFreshOne(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var root = Build(core);
            using var surface = new SkUiTestSurface(root, Width, Height);
            var before = Pixels(surface);

            SkUiColorScheme.Current = new DarkSkUiColorScheme();
            SkUiRenderInvalidation.MarkLookChanged(root); // what a live surface does on CurrentChanged
            SkUiTestHelpers.Arrange(root, Width, Height);
            var after = Pixels(surface);

            using var fresh = new SkUiTestSurface(Build(core), Width, Height);
            Assert.NotEqual(before, after);
            Assert.Equal(Pixels(fresh), after);
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATokenChangedInPlaceRedrawsAndSetColorsStay(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            var scheme = new LightSkUiColorScheme();
            SkUiColorScheme.Current = scheme;
            var root = Build(core, setColors: true);
            using var surface = new SkUiTestSurface(root, Width, Height);
            var before = Pixels(surface);
            var defaults = Build(core);
            using var defaultSurface = new SkUiTestSurface(defaults, Width, Height);
            var defaultsBefore = Pixels(defaultSurface);

            scheme.Accent = Colors.Orange;
            scheme.DefaultForeground = Colors.Purple;
            scheme.TrackOff = Colors.Brown;
            SkUiRenderInvalidation.MarkLookChanged(root); // what a live surface does on CurrentTokenChanged
            SkUiRenderInvalidation.MarkLookChanged(defaults);
            SkUiTestHelpers.Arrange(root, Width, Height);
            SkUiTestHelpers.Arrange(defaults, Width, Height);

            Assert.Equal(before, Pixels(surface)); // every color set: nothing follows the scheme
            var defaultsAfter = Pixels(defaultSurface);
            Assert.NotEqual(defaultsBefore, defaultsAfter);
            using var fresh = new SkUiTestSurface(Build(core), Width, Height);
            Assert.Equal(Pixels(fresh), defaultsAfter);
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void TheShadowOutlineSeesTheSchemesDefaultButtonBorder()
    {
        // Windows' button border is the scheme's translucent ButtonBorder: an opaque button with it casts no rounded
        // silhouette (the shadow follows what is drawn). The outline is made before the first paint, so it must read the
        // default itself.
        var (look, scheme) = (SkUiLook.Current, SkUiColorScheme.Current);
        try
        {
            SkUiLook.Current = new WindowsSkUiLook();
            SkUiColorScheme.Current = WindowsSkUiColorScheme.Light;
            var button = new SkUiButton { Text = "", FillColor = Colors.Red, WidthRequest = 80, HeightRequest = 30 };
            SkUiTestHelpers.Arrange(button, 80, 30);
            var core = new SkUiCoreButton().SetFillColor(Colors.Red);
            core.SetWidth(80).SetHeight(30);
            core.Measure(80, 30);
            core.Arrange(new Rect(0, 0, 80, 30));
            Assert.True(button.BorderWidth > 0);
            Assert.True(core.BorderWidth > 0);

            Assert.Null(button.CreateShadowOutline(80, 30));
            Assert.Null(core.CreateShadowOutline(80, 30));

            SkUiColorScheme.Current = new LightSkUiColorScheme(); // its button border is transparent: the rounded outline
            using var skUiOutline = button.CreateShadowOutline(80, 30);
            using var coreOutline = core.CreateShadowOutline(80, 30);
            Assert.NotNull(skUiOutline);
            Assert.NotNull(coreOutline);
        }
        finally
        {
            SkUiLook.Current = look;
            SkUiColorScheme.Current = scheme;
        }
    }

    [Fact]
    public void AnOpenPopupTakesTheNewSchemesBackground()
    {
        using var ui = TestUiContext.Install();
        var presenter = new RecordingPopupPresenter();
        var (previousPresenter, scheme) = (SkUiPopups.Presenter, SkUiColorScheme.Current);
        SkUiPopups.Presenter = presenter;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var picker = new SkUiPicker { ItemsSource = new[] { "One", "Two" } };
            var columns = new SkUiMultiColumnPicker().AddColumn(new SkUiPickerColumn { ItemsSource = new[] { "A", "B" } });
            var root = new SkUiVerticalStackLayout { picker, columns };
            SkUiTestHelpers.Arrange(root, 360, 700);
            picker.IsOpen = true;
            var list = Assert.IsType<SkUiPickerPopup>(presenter.Current!.Content);
            columns.IsOpen = true;
            var wheels = Assert.IsType<SkUiColumnsPopup>(presenter.Current!.Content);

            var dark = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = dark;
            SkUiRenderInvalidation.MarkLookChanged(list); // what the popup's surface does on CurrentChanged
            SkUiRenderInvalidation.MarkLookChanged(wheels);
            Assert.Equal(dark.DefaultBackground, list.BackgroundColor);
            Assert.Equal(dark.DefaultBackground, wheels.BackgroundColor);
        }
        finally
        {
            SkUiPopups.Presenter = previousPresenter;
            SkUiColorScheme.Current = scheme;
        }
    }

    [Fact]
    public void ATokenOfTheCurrentSchemeRaisesCurrentTokenChanged()
    {
        var previous = SkUiColorScheme.Current;
        var raised = 0;
        EventHandler handler = (_, _) => raised++;
        SkUiColorScheme.CurrentTokenChanged += handler;
        try
        {
            var current = new LightSkUiColorScheme();
            var other = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = current;
            var version = SkUiColorScheme.Version;
            other.Accent = Colors.Orange; // not the current scheme: surfaces don't care
            Assert.Equal(0, raised);
            Assert.Equal(version, SkUiColorScheme.Version);
            current.Accent = Colors.Orange;
            Assert.Equal(1, raised);
            Assert.Equal(version + 1, SkUiColorScheme.Version);
            current.Accent = Colors.Orange; // unchanged
            Assert.Equal(1, raised);
        }
        finally
        {
            SkUiColorScheme.CurrentTokenChanged -= handler;
            SkUiColorScheme.Current = previous;
        }
    }

    internal static string Pixels(SkUiTestSurface surface)
    {
        surface.Frame(0);
        surface.Frame(16);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(surface.Bitmap.Bytes));
    }

    /// <summary>The controls whose colors default to scheme tokens, every color set when <paramref name="setColors"/>.</summary>
    internal static SkUiView Build(bool core, bool setColors = false)
    {
        // A link takes the accent unless its markup colors it: the tree with every color set has none.
        var markup = setColors ? "<b>bold</b> text" : "<a href=\"x\">link</a> text";
        var a = Colors.Red;
        var b = Colors.Green;
        var c = Colors.Blue;
        if (core)
        {
            var family = SkUiTestHelpers.BundledFontFamily;
            var stack = new SkUiCoreVerticalStackLayout().SetSpacing(4);
            var label = new SkUiCoreLabel().SetText("Label").SetFontFamily(family);
            var html = new SkUiCoreLabel().SetTextType(TextType.Html).SetText(markup).SetFontFamily(family);
            var button = new SkUiCoreButton().SetText("Button").SetFontFamily(family);
            var chip = new SkUiCoreChip().SetText("Chip").SetFontFamily(family);
            var check = new SkUiCoreCheckBox();
            check.SetIsChecked(true);
            var radio = new SkUiCoreRadioButton();
            radio.SetIsChecked(true);
            var toggle = new SkUiCoreSwitch().SetIsToggled(true);
            var slider = new SkUiCoreSlider().SetValue(0.5);
            var bar = new SkUiCoreProgressBar().SetProgress(0.5);
            var ring = new SkUiCoreProgressRing().SetProgress(0.5);
            ring.SetWidth(30).SetHeight(30);
            var dots = new SkUiCoreIndicatorView().SetCount(3);
            var dragger = new SkUiCoreDragger();
            if (setColors)
            {
                label.SetTextColor(a);
                html.SetTextColor(a);
                button.SetTextColor(a).SetFillColor(b).SetBorderColor(c);
                chip.SetTextColor(a);
                check.SetColor(a);
                radio.SetColor(a);
                toggle.SetOnColor(a).SetOffColor(b).SetThumbColor(c);
                slider.SetMinimumTrackColor(a).SetMaximumTrackColor(b).SetThumbColor(c);
                bar.SetProgressColor(a).SetTrackColor(b);
                ring.SetProgressColor(a).SetTrackColor(b);
                dots.SetIndicatorColor(a).SetSelectedIndicatorColor(b);
                dragger.SetGripColor(a).SetLineColor(b);
            }
            stack.Add(label).Add(html).Add(button).Add(chip).Add(check).Add(radio).Add(toggle).Add(slider).Add(bar).Add(ring).Add(dots).Add(dragger);
            return new SkUiCoreHost().SetContent(stack);
        }
        var font = SkUiTestHelpers.BundledFontFamily;
        var view = new SkUiVerticalStackLayout { Spacing = 4 };
        var skLabel = new SkUiLabel { Text = "Label", FontFamily = font };
        var skHtml = new SkUiLabel { TextType = TextType.Html, Text = markup, FontFamily = font };
        var skButton = new SkUiButton { Text = "Button", FontFamily = font };
        var skChip = new SkUiChip { Text = "Chip", FontFamily = font };
        var skCheck = new SkUiCheckBox { IsChecked = true };
        var skRadio = new SkUiRadioButton { IsChecked = true };
        var skToggle = new SkUiSwitch { IsToggled = true };
        var skSlider = new SkUiSlider { Value = 0.5 };
        var skBar = new SkUiProgressBar { Progress = 0.5 };
        var skRing = new SkUiProgressRing { Progress = 0.5, WidthRequest = 30, HeightRequest = 30 };
        var skDots = new SkUiIndicatorView { Count = 3 };
        var skDragger = new SkUiDragger();
        if (setColors)
        {
            skLabel.TextColor = a;
            skHtml.TextColor = a;
            skButton.TextColor = a;
            skButton.FillColor = b;
            skButton.BorderColor = c;
            skChip.TextColor = a;
            skCheck.Color = a;
            skRadio.Color = a;
            skToggle.OnColor = a;
            skToggle.OffColor = b;
            skToggle.ThumbColor = c;
            skSlider.MinimumTrackColor = a;
            skSlider.MaximumTrackColor = b;
            skSlider.ThumbColor = c;
            skBar.ProgressColor = a;
            skBar.TrackColor = b;
            skRing.ProgressColor = a;
            skRing.TrackColor = b;
            skDots.IndicatorColor = a;
            skDots.SelectedIndicatorColor = b;
            skDragger.GripColor = a;
            skDragger.LineColor = b;
        }
        foreach (var child in new SkUiView[] { skLabel, skHtml, skButton, skChip, skCheck, skRadio, skToggle, skSlider, skBar, skRing, skDots, skDragger })
            view.Children.Add(child);
        return new SkUiContentView { Content = view };
    }
}
