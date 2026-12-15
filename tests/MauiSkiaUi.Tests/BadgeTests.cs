using System.Reflection;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Badges (<see cref="SkUiBadge"/>, <see cref="SkUiCoreBadge"/>; plan 1.19 phase E, docs/design/Badges.md): drawn in the
/// adornment pass outside the view's clips and shadow, recorded on their own, placed by the look, at parity on both layers,
/// anchored to images, and read by screen readers after the view's name.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class BadgeTests
{
    private const int Size = 100;
    private static readonly SKColor Lime = SKColors.Lime;

    private static readonly PropertyInfo ValidateValue =
        typeof(BindableProperty).GetProperty("ValidateValue", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("MAUI's BindableProperty.ValidateValue is gone; find where it keeps validateValue now.");

    /// <summary>A 40 × 40 red box at (30, 30) of a 100 × 100 transparent root, with a lime 10-DIP dot at its top end corner: the dot spans (65..75, 25..35).</summary>
    private static (SkUiContentView Root, SkUiBox Box) DotScene()
    {
        var box = new SkUiBox { Color = Colors.Red, WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
        SkUiBadge.SetText(box, "");
        SkUiBadge.SetDotSize(box, 10);
        SkUiBadge.SetColor(box, Colors.Lime);
        return (new SkUiContentView { Padding = 30, Content = box }, box);
    }

    private static bool IsLime(SKColor color) => color.Green > 200 && color.Red < 60 && color.Blue < 60 && color.Alpha > 200;

    private static SKRect AdornmentBounds(ISkUiRenderable node)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props.AdornmentBounds;
    }

    // E1: the adornment pass.

    [Fact]
    public void ADotPastTheCornerOfAClippedViewIsDrawn()
    {
        var (root, box) = DotScene();
        Assert.True(box.ClipToBounds);
        using var surface = new SkUiTestSurface(root, Size, Size);
        var frame = surface.Frame();
        Assert.True(IsLime(frame.GetPixel(72, 27)), $"outside the box: {frame.GetPixel(72, 27)}");
        Assert.True(IsLime(frame.GetPixel(68, 32)), "over the box");
        Assert.Equal(SKColors.Red, frame.GetPixel(50, 50));
        Assert.Equal(new SKRect(35, -5, 45, 5), AdornmentBounds(box));
    }

    [Fact]
    public void ADotIsDrawnUnderOpacityAndThroughACircularClip()
    {
        var (root, box) = DotScene();
        box.Opacity = 0.5;
        using var surface = new SkUiTestSurface(root, Size, Size);
        var faded = surface.Frame().GetPixel(72, 27);
        Assert.InRange(faded.Alpha, 100, 160); // in the opacity layer, which is not cut back to the box
        Assert.True(faded.Green > 200 && faded.Red < 60);

        box.Opacity = 1;
        box.Clip = new EllipseGeometry(new Point(20, 20), 20, 20);
        var clipped = surface.Frame(16);
        Assert.Equal(0, clipped.GetPixel(32, 32).Alpha); // the box's corner is cut by its clip
        Assert.True(IsLime(clipped.GetPixel(72, 27)), "the badge is not");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABadgeCastsNoShadow(bool opaque)
    {
        var (root, box) = DotScene();
        box.Color = opaque ? Colors.Red : Colors.Red.WithAlpha(0.5f); // an outline shadow, or one made from the content
        box.Shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Offset = new Point(20, 20), Radius = 0, Opacity = 1 };
        using var surface = new SkUiTestSurface(root, Size, Size);
        var frame = surface.Frame();
        Assert.True(frame.GetPixel(80, 80).Alpha > 100, "the box's shadow");
        Assert.Equal(0, frame.GetPixel(92, 47).Alpha); // where the dot's shadow would be
        Assert.True(IsLime(frame.GetPixel(72, 27)));
    }

    [Fact]
    public void AViewOutsideTheSurfaceWhoseBadgeIsInsideIsDrawn()
    {
        var (root, box) = DotScene();
        SkUiBadge.SetAlignment(box, SkUiBadgeAlignment.TopStart);
        box.TranslationX = 72; // the box spans 102..142: off the surface; its dot spans 97..107
        using var surface = new SkUiTestSurface(root, Size, Size);
        Assert.True(IsLime(surface.Frame().GetPixel(98, 30)));
    }

    [Fact]
    public void ABadgeChangeRecordsTheBadgeAlone()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, box) = DotScene();
        SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetText(box, "9");
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        SkUiBadge.SetText(box, "8");
        surface.Frame(16);
        Assert.Equal(recorded + 1, surface.RecordedPictures);
        var narrow = AdornmentBounds(box);
        SkUiBadge.SetText(box, "10"); // a wider pill: still the badge alone
        surface.Frame(32);
        Assert.Equal(recorded + 2, surface.RecordedPictures);
        Assert.True(AdornmentBounds(box).Width > narrow.Width);
        Assert.Equal(narrow.Left, AdornmentBounds(box).Left); // it grows away from the view
        box.Color = Colors.Blue; // a content change that leaves the badge in place keeps its picture
        surface.Frame(48);
        Assert.Equal(recorded + 3, surface.RecordedPictures);
        var before = AdornmentBounds(box);
        box.WidthRequest = 30; // a new size moves it: both record
        SkUiTestHelpers.Arrange(root, Size, Size);
        surface.Frame(64);
        Assert.Equal(recorded + 5, surface.RecordedPictures);
        Assert.Equal(before.Left - 10, AdornmentBounds(box).Left);
        root.IsEnabled = false; // IsEnabled reaches the badge (a look may dim it): the root's and the box's content, the badge
        surface.Frame(96);
        Assert.Equal(recorded + 8, surface.RecordedPictures);
    }

    [Fact]
    public void ABadgeMovedWhileItsViewWasTransparentIsDrawnInItsNewPlace()
    {
        var (root, box) = DotScene();
        using var surface = new SkUiTestSurface(root, Size, Size);
        Assert.True(IsLime(surface.Frame().GetPixel(70, 30)));
        box.Opacity = 0;
        box.WidthRequest = 20; // the dot moves to (50, 30) while nothing is recorded
        SkUiTestHelpers.Arrange(root, Size, Size);
        surface.Frame(16);
        box.Opacity = 1;
        var frame = surface.Frame(32);
        Assert.True(IsLime(frame.GetPixel(50, 30)), $"{frame.GetPixel(50, 30)}");
        Assert.Equal(0, frame.GetPixel(72, 27).Alpha);
    }

    [Fact]
    public void ACoreBadgeFollowsSchemeChangesAndIsEnabled()
    {
        var previous = SkUiColorScheme.Current;
        try
        {
            var light = new LightSkUiColorScheme();
            SkUiColorScheme.Current = light;
            var core = new SkUiCoreBox().SetColor(Colors.Red).SetBadgeText("");
            core.Badge!.SetDotSize(10);
            var host = new SkUiCoreHost { WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, ClipToBounds = false }
                .SetContent(core);
            var root = new SkUiContentView { Padding = 30, Content = host };
            using var surface = new SkUiTestSurface(root, Size, Size);
            Assert.Equal(SkUiToggleDrawing.ToSkColor(light.BadgeBackground), surface.Frame().GetPixel(70, 30));
            var dark = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = dark;
            SkUiRenderInvalidation.MarkLookChanged(root); // what a live surface does on CurrentChanged
            Assert.Equal(SkUiToggleDrawing.ToSkColor(dark.BadgeBackground), surface.Frame(16).GetPixel(70, 30));

            var recorded = surface.RecordedPictures;
            core.SetIsEnabled(false); // the box's content and its badge
            surface.Frame(32);
            Assert.Equal(recorded + 2, surface.RecordedPictures);
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void ABadgeOfAViewThatLeavesIsReleased()
    {
        var (root, box) = DotScene();
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        var node = ((ISkUiRenderable)box).RenderState.Node;
        Assert.NotNull(node.Adornment);
        root.Content = null;
        surface.Frame(16);
        Assert.True(node.Disposed);
        Assert.Null(node.Adornment);
    }

    [Fact]
    public void AHiddenBadgeDrawsNothingAndAViewWithoutOneHasNoAdornment()
    {
        var (root, box) = DotScene();
        SkUiBadge.SetAnimatesChanges(box, false); // at once (BadgeContentTests has the motion)
        var plain = new SkUiBox();
        Assert.False(((ISkUiRenderable)plain).HasAdornment);
        Assert.True(AdornmentBounds(plain).IsEmpty);
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        SkUiBadge.SetIsVisible(box, false);
        Assert.Equal(0, surface.Frame(16).GetPixel(72, 27).Alpha);
        Assert.True(AdornmentBounds(box).IsEmpty);
        SkUiBadge.SetIsVisible(box, true);
        SkUiBadge.SetText(box, null);
        Assert.Equal(0, surface.Frame(32).GetPixel(72, 27).Alpha);
        Assert.Null(((ISkUiRenderable)box).RenderState.Node.Adornment);
    }

    // E2: placement, values and colors.

    [Fact]
    public void TheLookPlacesTheBadgeByAlignmentAndOverhang()
    {
        var look = SkUiLook.Current;
        var anchor = new SKRect(0, 0, 100, 50);
        SKRect Place(SkUiBadgeAlignment alignment, double overhang, float width = 10, bool rightToLeft = false) =>
            look.GetBadgeBounds(new SkUiBadgeLayout(anchor, new SKSize(width, 10), alignment, overhang, default, rightToLeft));

        Assert.Equal(new SKRect(95, -5, 105, 5), Place(SkUiBadgeAlignment.TopEnd, 0.5));
        Assert.Equal(new SKRect(90, 0, 100, 10), Place(SkUiBadgeAlignment.TopEnd, 0));
        Assert.Equal(new SKRect(100, -10, 110, 0), Place(SkUiBadgeAlignment.TopEnd, 1));
        // A pill starts where the dot does and grows away; inside at 0.
        Assert.Equal(new SKRect(95, -5, 125, 5), Place(SkUiBadgeAlignment.TopEnd, 0.5, 30));
        Assert.Equal(new SKRect(70, 0, 100, 10), Place(SkUiBadgeAlignment.TopEnd, 0, 30));
        Assert.Equal(new SKRect(-25, -5, 5, 5), Place(SkUiBadgeAlignment.TopStart, 0.5, 30));
        Assert.Equal(new SKRect(-5, -5, 5, 5), Place(SkUiBadgeAlignment.TopStart, 0.5));
        Assert.Equal(new SKRect(45, -5, 55, 5), Place(SkUiBadgeAlignment.Top, 0.5));
        Assert.Equal(new SKRect(-5, 20, 5, 30), Place(SkUiBadgeAlignment.Start, 0.5));
        Assert.Equal(new SKRect(45, 20, 55, 30), Place(SkUiBadgeAlignment.Center, 0.5));
        Assert.Equal(new SKRect(95, 20, 105, 30), Place(SkUiBadgeAlignment.End, 0.5));
        Assert.Equal(new SKRect(-5, 45, 5, 55), Place(SkUiBadgeAlignment.BottomStart, 0.5));
        Assert.Equal(new SKRect(45, 45, 55, 55), Place(SkUiBadgeAlignment.Bottom, 0.5));
        Assert.Equal(new SKRect(95, 45, 105, 55), Place(SkUiBadgeAlignment.BottomEnd, 0.5));
        Assert.Equal(new SKRect(90, 40, 100, 50), Place(SkUiBadgeAlignment.BottomEnd, 0));
        // Right to left: start and end swap, the middle stays.
        Assert.Equal(new SKRect(-5, -5, 5, 5), Place(SkUiBadgeAlignment.TopEnd, 0.5, rightToLeft: true));
        Assert.Equal(new SKRect(95, 20, 105, 30), Place(SkUiBadgeAlignment.Start, 0.5, rightToLeft: true));
        Assert.Equal(new SKRect(45, -5, 55, 5), Place(SkUiBadgeAlignment.Top, 0.5, rightToLeft: true));
    }

    [Fact]
    public void RightToLeftMirrorsTheAlignmentAndTheOffset()
    {
        var box = new SkUiBox();
        SkUiBadge.SetText(box, "");
        SkUiBadge.SetDotSize(box, 10);
        SkUiBadge.SetOffset(box, new Point(3, 4));
        SkUiTestHelpers.Arrange(box, 40, 40);
        Assert.Equal(new SKRect(38, -1, 48, 9), AdornmentBounds(box));
        box.FlowDirection = FlowDirection.RightToLeft;
        Assert.Equal(new SKRect(-8, -1, 2, 9), AdornmentBounds(box));
    }

    [Fact]
    public void TheTextAndThePillFollowTheSystemTextSizeUnlessTurnedOff()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiFontScaling.Factor;
        try
        {
            SkUiFontScaling.Factor = 1;
            var box = new SkUiBox();
            SkUiBadge.SetText(box, "8");
            SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
            SkUiTestHelpers.Arrange(box, 40, 40);
            var normal = AdornmentBounds(box);
            Assert.True(normal.Height is >= 16 and < 20, $"{normal.Height}"); // the look's minimum, or the line and its padding
            SkUiFontScaling.Factor = 2;
            var large = AdornmentBounds(box);
            Assert.True(large.Height > 24, $"{large.Height}");
            SkUiBadge.SetFontAutoScalingEnabled(box, false);
            Assert.Equal(normal, AdornmentBounds(box));
        }
        finally
        {
            SkUiFontScaling.Factor = previous;
        }
    }

    [Fact]
    public void TheTextStyleFollowsTheFontSizeAndALookSwap()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiLook.Current;
        try
        {
            var box = new SkUiBox();
            SkUiBadge.SetText(box, "88");
            SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
            SkUiTestHelpers.Arrange(box, 40, 40);
            var normal = AdornmentBounds(box);
            SkUiBadge.SetFontSize(box, 22);
            var large = AdornmentBounds(box);
            Assert.True(large.Width > normal.Width + 8, $"{normal} → {large}");
            SkUiBadge.SetFontSize(box, -1);
            Assert.Equal(normal, AdornmentBounds(box));
            // Off any surface (no look change reaches the view): the swap alone rebuilds the style.
            SkUiLook.Current = new LargeBadgeLook();
            Assert.Equal(large, AdornmentBounds(box));
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    private sealed class LargeBadgeLook : DefaultSkUiLook
    {
        public override double BadgeFontSize => 22;
    }

    [Fact]
    public void TheSchemesColorsAreReadWhenPaintingAndASetColorIsKept()
    {
        var previous = SkUiColorScheme.Current;
        try
        {
            var light = new LightSkUiColorScheme();
            SkUiColorScheme.Current = light;
            var (root, box) = DotScene();
            SkUiBadge.SetColor(box, null);
            using var surface = new SkUiTestSurface(root, Size, Size);
            Assert.Equal(SkUiToggleDrawing.ToSkColor(light.Error), surface.Frame().GetPixel(70, 30));
            var dark = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = dark;
            SkUiRenderInvalidation.MarkLookChanged(root); // what a live surface does on CurrentChanged
            Assert.Equal(SkUiToggleDrawing.ToSkColor(dark.BadgeBackground), surface.Frame(16).GetPixel(70, 30));
            Assert.Equal(dark.Error, dark.BadgeBackground);
            Assert.Equal(Colors.Black, dark.BadgeForeground); // dark text on the pale dark error color
            Assert.Equal(Colors.White, light.BadgeForeground);
            SkUiBadge.SetColor(box, Colors.Lime);
            Assert.True(IsLime(surface.Frame(32).GetPixel(70, 30)));
            dark.BadgeBackground = Colors.Blue;
            SkUiBadge.SetColor(box, null);
            Assert.Equal(SKColors.Blue, surface.Frame(48).GetPixel(70, 30));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void StylesSetBadgesExplicitlyAndImplicitly()
    {
        var style = new Style(typeof(SkUiButton))
        {
            Setters =
            {
                new Setter { Property = SkUiBadge.TextProperty, Value = "5" },
                new Setter { Property = SkUiBadge.OverhangProperty, Value = 0d },
            }
        };
        var button = new SkUiButton { Style = style };
        Assert.Equal("5", button.BadgeState!.Text);
        Assert.Equal(0, button.BadgeState.Overhang);

        var parent = new SkUiContentView();
        parent.Resources.Add(new Style(typeof(SkUiButton)) { Setters = { new Setter { Property = SkUiBadge.ColorProperty, Value = Colors.Blue } } });
        var child = new SkUiButton();
        parent.Content = child;
        Assert.Equal(Colors.Blue, SkUiBadge.GetColor(child));
        Assert.Equal(Colors.Blue, child.BadgeState!.Color);
    }

    private sealed class Inbox
    {
        public int Count { get; set; } = 3;
    }

    [Fact]
    public void ABindingToAnIntShowsTheNumber()
    {
        var box = new SkUiBox();
        box.SetBinding(SkUiBadge.TextProperty, nameof(Inbox.Count));
        box.BindingContext = new Inbox();
        Assert.Equal("3", SkUiBadge.GetText(box));
        Assert.Equal("3", box.BadgeState!.Text);
    }

    [Fact]
    public void InvalidValuesAreIgnoredOnViewsAndThrowFromSetters()
    {
        var box = new SkUiBox();
        box.SetValue(SkUiBadge.FontSizeProperty, 0d);
        box.SetValue(SkUiBadge.OverhangProperty, 2d);
        box.SetValue(SkUiBadge.AlignmentProperty, (SkUiBadgeAlignment)99);
        box.SetValue(SkUiBadge.PaddingProperty, new Thickness(-2));
        Assert.Equal(-1, SkUiBadge.GetFontSize(box));
        Assert.Equal(-1, SkUiBadge.GetOverhang(box));
        Assert.Equal(SkUiBadgeAlignment.TopEnd, SkUiBadge.GetAlignment(box));
        Assert.Equal(SkUiBadge.LookPadding, SkUiBadge.GetPadding(box));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiBadge.SetFontSize(box, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiBadge.SetDotSize(box, -2));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiBadge.SetOffset(box, new Point(double.PositiveInfinity, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiBadge.SetAnchor(box, (SkUiBadgeAnchor)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiCoreBadge().SetOverhang(1.5));
        SkUiBadge.SetText(new Label(), "3"); // not a drawn view: nothing, and no exception
    }

    /// <summary>Probe values per property type: valid and invalid ones.</summary>
    private static IEnumerable<object?> Probes(Type type)
    {
        if (type == typeof(double))
            return [-1d, 0d, 0.5, 1d, 2d, 12d, -2d, double.NaN, double.PositiveInfinity];
        if (type == typeof(int?) || type == typeof(int))
            return type == typeof(int) ? [1, 99, int.MaxValue, 0, -1] : [null, 0, 5, -1];
        if (type == typeof(ImageSource))
            return [null, ImageSource.FromFile("badge.png")];
        if (type == typeof(Action<SKCanvas, SkUiBadgePaint>))
            return [null, new Action<SKCanvas, SkUiBadgePaint>(static (_, _) => { })];
        if (type == typeof(Point))
            return [default(Point), new Point(1, -2), new Point(double.NaN, 0), new Point(0, double.NegativeInfinity)];
        if (type == typeof(Thickness))
            return [SkUiBadge.LookPadding, new Thickness(0), new Thickness(2, 1), new Thickness(-2), new Thickness(double.NaN)];
        if (type.IsEnum)
            return [.. Enum.GetValues(type).Cast<object>(), Enum.ToObject(type, 99)];
        if (type == typeof(bool))
            return [true, false];
        if (type == typeof(string))
            return [null, "", "3"];
        if (type == typeof(Color))
            return [null, Colors.Red];
        throw new InvalidOperationException($"No probes for {type.Name}");
    }

    [Fact]
    public void TheAttachedPropertiesAndTheCoreBadgeAreTwins()
    {
        var attached = typeof(SkUiBadge).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.GetValue(null)).OfType<BindableProperty>().ToList();
        Assert.Equal(25, attached.Count);
        var differences = new List<string>();
        var coreProperties = typeof(SkUiCoreBadge).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();
        foreach (var property in attached)
        {
            var name = property.PropertyName;
            coreProperties.Remove(name);
            var core = typeof(SkUiCoreBadge).GetProperty(name);
            if (core is null)
            {
                differences.Add($"SkUiCoreBadge.{name} is missing");
                continue;
            }
            var coreType = Nullable.GetUnderlyingType(core.PropertyType) ?? core.PropertyType;
            if (coreType != (Nullable.GetUnderlyingType(property.ReturnType) ?? property.ReturnType))
                differences.Add($"SkUiCoreBadge.{name} is {coreType.Name}, SkUiBadge.{name} {property.ReturnType.Name}");
            if (!Equals(core.GetValue(new SkUiCoreBadge()), property.DefaultValue))
                differences.Add($"SkUiCoreBadge.{name} default: {core.GetValue(new SkUiCoreBadge())}, SkUiBadge's {property.DefaultValue}");
            var coreSetter = typeof(SkUiCoreBadge).GetMethod("Set" + name, [core.PropertyType]);
            if (coreSetter?.ReturnType != typeof(SkUiCoreBadge))
                differences.Add($"SkUiCoreBadge.Set{name} is missing");
            if (typeof(SkUiBadge).GetMethod("Set" + name, [typeof(BindableObject), property.ReturnType]) is null)
                differences.Add($"SkUiBadge.Set{name}(view, value) is missing");
            if (typeof(SkUiBadge).GetMethod("Get" + name, [typeof(BindableObject)]) is null)
                differences.Add($"SkUiBadge.Get{name}(view) is missing");
            if (coreSetter is null)
                continue;
            var validate = ValidateValue.GetValue(property) as BindableProperty.ValidateValueDelegate;
            foreach (var value in Probes(property.ReturnType))
            {
                var skUiTakes = validate?.Invoke(null!, value) ?? true;
                bool coreTakes;
                try
                {
                    coreSetter.Invoke(new SkUiCoreBadge(), [value]);
                    coreTakes = true;
                }
                catch (TargetInvocationException e) when (e.InnerException is ArgumentOutOfRangeException)
                {
                    coreTakes = false;
                }
                if (skUiTakes != coreTakes)
                    differences.Add($"{name} = {value}: SkUiBadge {(skUiTakes ? "takes" : "rejects")} it, SkUiCoreBadge {(coreTakes ? "takes" : "rejects")} it");
            }
        }
        differences.AddRange(coreProperties.Select(name => $"SkUiBadge.{name}Property is missing"));
        if (differences.Count > 0)
            Assert.Fail(string.Join(Environment.NewLine, differences));
    }

    // E3: the Core twin.

    [Fact]
    public void ACoreBadgeDrawsTheSamePixelsAsAnAttachedOne()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, box) = DotScene();
        SkUiBadge.SetText(box, "12");
        SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetBorderWidth(box, 2);
        SkUiBadge.SetBorderColor(box, Colors.White);
        using var surface = new SkUiTestSurface(root, Size, Size);
        var expected = surface.Frame().Copy();

        var coreBox = new SkUiCoreBox().SetColor(Colors.Red).SetBadge(new SkUiCoreBadge().SetText("12").SetColor(Colors.Lime)
            .SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetBorderWidth(2).SetBorderColor(Colors.White));
        var host = new SkUiCoreHost { WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, ClipToBounds = false }
            .SetContent(coreBox);
        using var coreSurface = new SkUiTestSurface(new SkUiContentView { Padding = 30, Content = host }, Size, Size);
        var actual = coreSurface.Frame();
        var lime = 0;
        for (var y = 20; y < 40; y++)
        for (var x = 60; x < 90; x++)
            if (IsLime(actual.GetPixel(x, y)))
                lime++;
        Assert.True(lime > 100, $"the pill: {lime} lime pixels");
        var differing = 0;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
            if (expected.GetPixel(x, y) != actual.GetPixel(x, y))
                differing++;
        Assert.Equal(0, differing);
        expected.Dispose();
    }

    [Fact]
    public void ACoreBadgeBelongsToOneNodeAndItsChangesRecordItAlone()
    {
        var badge = new SkUiCoreBadge().SetText("");
        var first = new SkUiCoreBox().SetBadge(badge);
        Assert.Throws<InvalidOperationException>(() => new SkUiCoreBox().SetBadge(badge));
        first.Badge = null;
        var second = new SkUiCoreBox().SetBadge(badge);
        Assert.Same(badge, second.Badge);

        var shortcut = new SkUiCoreBox().SetBadgeText(null);
        Assert.Null(shortcut.Badge); // no badge made for nothing
        shortcut.SetBadgeText("4");
        Assert.Equal("4", shortcut.Badge!.Text);
        var changes = new List<string?>();
        shortcut.Badge.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        shortcut.SetBadgeText("5");
        Assert.Equal(["Text"], changes);

        var core = new SkUiCoreBox().SetColor(Colors.Red).SetBadgeText("");
        core.Badge!.SetDotSize(10).SetColor(Colors.Lime);
        var host = new SkUiCoreHost { WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, ClipToBounds = false }
            .SetContent(core);
        using var surface = new SkUiTestSurface(new SkUiContentView { Padding = 30, Content = host }, Size, Size);
        Assert.True(IsLime(surface.Frame().GetPixel(72, 27)));
        var recorded = surface.RecordedPictures;
        core.Badge.SetColor(Colors.Blue);
        Assert.Equal(SKColors.Blue, surface.Frame(16).GetPixel(70, 30));
        Assert.Equal(recorded + 1, surface.RecordedPictures);
        core.Badge = null;
        Assert.Equal(0, surface.Frame(32).GetPixel(72, 27).Alpha);
    }

    // E4: anchors.

    private static Rect Anchor(object view, SkUiBadgeAnchor anchor)
    {
        var method = view is SkUiView
            ? typeof(SkUiView).GetMethod("GetBadgeAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!
            : typeof(SkUiCoreNode).GetMethod("GetBadgeAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Rect)method.Invoke(view, [anchor])!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnImageAnchoredBadgeSitsOnAButtonsImage(bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var button = new SkUiButton
        {
            Text = "Inbox",
            FontFamily = SkUiTestHelpers.BundledFontFamily,
            ImageSource = ImageSource.FromStream(() => new MemoryStream(ImageLoadingTests.Png(SKColors.Red, 20, 20))),
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        await button.ImageLoadingTask;
        SkUiBadge.SetText(button, "");
        SkUiBadge.SetDotSize(button, 10);
        SkUiBadge.SetAnchor(button, SkUiBadgeAnchor.Image);
        SkUiTestHelpers.Arrange(button, 200, 60);
        var image = Anchor(button, SkUiBadgeAnchor.Image);
        Assert.Equal(20, image.Width, 3);
        Assert.Equal(20, image.Height, 3);
        Assert.True(rightToLeft ? image.Left > 100 : image.Right < 100, $"{image}"); // the image is at the start of the centered group
        var badge = AdornmentBounds(button);
        Assert.Equal(rightToLeft ? image.Left : image.Right, badge.MidX, 3);
        Assert.Equal(image.Top, badge.MidY, 3);

        // Content: inside the padding; Bounds: the button.
        Assert.Equal(new Rect(0, 0, 200, 60), Anchor(button, SkUiBadgeAnchor.Bounds));
        var content = Anchor(button, SkUiBadgeAnchor.Content);
        Assert.True(content.Width < 200 && content.Left > 0, $"{content}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATextAnchoredBadgeSitsJustAfterAWideButtonsText(bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var button = new SkUiButton
        {
            Text = "Inbox", FontFamily = SkUiTestHelpers.BundledFontFamily, FontSize = 14,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        SkUiBadge.SetText(button, "3");
        SkUiBadge.SetFontFamily(button, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetAnchor(button, SkUiBadgeAnchor.Text);
        SkUiBadge.SetAlignment(button, SkUiBadgeAlignment.End);
        SkUiBadge.SetOverhang(button, 1);
        SkUiTestHelpers.Arrange(button, 300, 48);
        var text = Anchor(button, SkUiBadgeAnchor.Text);
        Assert.InRange(text.Width, 20, 80); // "Inbox", centered in the wide button
        Assert.Equal(150, text.Center.X, 1);
        var badge = AdornmentBounds(button);
        Assert.Equal(rightToLeft ? text.Left : text.Right, rightToLeft ? badge.Right : badge.Left, 3); // just after the text
        Assert.Equal(text.Center.Y, badge.MidY, 1);

        var core = new SkUiCoreButton();
        core.SetFlowDirection(rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
        core.SetText("Inbox");
        core.SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        core.SetFontSize(14);
        core.SetBadge(new SkUiCoreBadge().SetText("3").SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetAnchor(SkUiBadgeAnchor.Text)
            .SetAlignment(SkUiBadgeAlignment.End).SetOverhang(1));
        var host = new SkUiCoreHost().SetContent(core);
        SkUiTestHelpers.Arrange(host, 300, 48);
        Assert.Equal(text, Anchor(core, SkUiBadgeAnchor.Text));
        Assert.Equal(badge, AdornmentBounds(core));

        // Without text: the content.
        button.Text = "";
        Assert.Equal(Anchor(button, SkUiBadgeAnchor.Content), Anchor(button, SkUiBadgeAnchor.Text));
    }

    [Fact]
    public async Task AnImageButtonsImageAnchorIsTheFittedImageOnBothLayers()
    {
        var bytes = ImageLoadingTests.Png(SKColors.Red, 40, 20);
        var button = new SkUiImageButton { Source = ImageSource.FromStream(() => new MemoryStream(bytes)), Padding = 10 };
        await button.LoadingTask;
        SkUiTestHelpers.Arrange(button, 100, 100);
        Assert.Equal(new Rect(10, 30, 80, 40), Anchor(button, SkUiBadgeAnchor.Image)); // aspect fit in the 80 × 80 inside the padding
        Assert.Equal(new Rect(10, 10, 80, 80), Anchor(button, SkUiBadgeAnchor.Content));

        var core = new SkUiCoreImageButton().SetPadding(new Thickness(10));
        core.SetSource(ImageSource.FromStream(() => new MemoryStream(bytes)));
        await core.LoadingTask;
        var host = new SkUiCoreHost().SetContent(core);
        SkUiTestHelpers.Arrange(host, 100, 100);
        Assert.Equal(new Rect(10, 30, 80, 40), Anchor(core, SkUiBadgeAnchor.Image));
        Assert.Equal(new Rect(10, 10, 80, 80), Anchor(core, SkUiBadgeAnchor.Content));
    }

    [Fact]
    public void ALayoutsContentAnchorIsInsideItsPaddingMirroredRightToLeft()
    {
        var layout = new SkUiVerticalStackLayout { Padding = new Thickness(10, 5, 20, 0) };
        SkUiTestHelpers.Arrange(layout, 100, 50);
        Assert.Equal(new Rect(10, 5, 70, 45), Anchor(layout, SkUiBadgeAnchor.Content));
        Assert.Equal(new Rect(10, 5, 70, 45), Anchor(layout, SkUiBadgeAnchor.Image)); // no image: the content
        layout.FlowDirection = FlowDirection.RightToLeft;
        Assert.Equal(new Rect(20, 5, 70, 45), Anchor(layout, SkUiBadgeAnchor.Content));
        Assert.Equal(new Rect(0, 0, 100, 50), Anchor(new SkUiBox { WidthRequest = 100, HeightRequest = 50 }.Also(b => SkUiTestHelpers.Arrange(b, 100, 50)), SkUiBadgeAnchor.Content));
    }

    [Fact]
    public void ABorderedHostsContentAnchorIsInsideItsStrokeOnBothLayers()
    {
        // Padding 6 + stroke 4: the content, and the anchor, start 10 in.
        var border = new SkUiBorder { Padding = 6, StrokeThickness = 4, Stroke = Colors.Black };
        SkUiTestHelpers.Arrange(border, 60, 60);
        Assert.Equal(new Rect(10, 10, 40, 40), Anchor(border, SkUiBadgeAnchor.Content));
        var core = new SkUiCoreBorder().SetStroke(Colors.Black).SetStrokeThickness(4);
        core.SetPadding(new Thickness(6));
        SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(core), 60, 60);
        Assert.Equal(new Rect(10, 10, 40, 40), Anchor(core, SkUiBadgeAnchor.Content));
    }

    [Fact]
    public void AScrollViewsContentAnchorIsInsideItsViewportInsetsOnBothLayers()
    {
        // A translucent bar over the top 20: the content, and the anchor, start below it on both layers.
        var scroll = new SkUiScrollView { Padding = 5, ViewportInsets = new Thickness(0, 20, 0, 0), Content = new SkUiBox { HeightRequest = 300 } };
        SkUiTestHelpers.Arrange(scroll, 100, 100);
        Assert.Equal(new Rect(5, 25, 90, 70), Anchor(scroll, SkUiBadgeAnchor.Content));
        var core = new SkUiCoreScrollView().SetViewportInsets(new Thickness(0, 20, 0, 0));
        core.SetContent(new SkUiCoreBox().SetHeight(300));
        core.SetPadding(new Thickness(5));
        SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(core), 100, 100);
        Assert.Equal(new Rect(5, 25, 90, 70), Anchor(core, SkUiBadgeAnchor.Content));
    }

    [Fact]
    public void ARadioButtonsContentAnchorIsInsideItsBorder()
    {
        var radio = new SkUiRadioButton { Padding = 6, BorderWidth = 4, BorderColor = Colors.Black, WidthRequest = 100, HeightRequest = 40 };
        SkUiTestHelpers.Arrange(radio, 100, 40);
        var look = SkUiLook.Current.RadioButtonPadding;
        Assert.Equal(new Rect(10 + look.Left, 10 + look.Top, 80 - look.HorizontalThickness, 20 - look.VerticalThickness), Anchor(radio, SkUiBadgeAnchor.Content));
    }

    [Fact]
    public void AContentAnchoredBadgeFollowsAPaddingChangeOfAHostWhoseFrameStays()
    {
        var box = new SkUiBox { Color = Colors.Red, WidthRequest = 40, HeightRequest = 40 };
        var host = new SkUiContentView { Content = box };
        SkUiBadge.SetText(host, "");
        SkUiBadge.SetDotSize(host, 10);
        SkUiBadge.SetColor(host, Colors.Lime);
        SkUiBadge.SetAnchor(host, SkUiBadgeAnchor.Content);
        SkUiBadge.SetOverhang(host, 0);
        var root = new SkUiContentView { Padding = 20, Content = host }; // the host fills 20..80
        using var surface = new SkUiTestSurface(root, Size, Size);
        Assert.True(IsLime(surface.Frame().GetPixel(75, 25)));
        host.Padding = 10; // the frame stays; the content slot, and the badge, move in
        SkUiTestHelpers.Arrange(root, Size, Size);
        var frame = surface.Frame(16);
        Assert.True(IsLime(frame.GetPixel(65, 35)), $"{frame.GetPixel(65, 35)}");
        Assert.False(IsLime(frame.GetPixel(75, 25)));
    }

    [Fact]
    public void AFlowDirectionChangeMirrorsTheBadgeOfAViewWhoseFrameStays()
    {
        // A Fill child keeps its frame right to left: only the badge moves, to the top start corner (the measure invalidation
        // re-records the content, and the recorder the badge, whose bounds moved).
        var box = new SkUiBox { Color = Colors.Red };
        SkUiBadge.SetText(box, "");
        SkUiBadge.SetDotSize(box, 10);
        SkUiBadge.SetColor(box, Colors.Lime);
        var core = new SkUiCoreBox().SetColor(Colors.Red).SetBadgeText("");
        core.Badge!.SetDotSize(10).SetColor(Colors.Lime);
        var root = new SkUiGrid { Padding = 30, RowDefinitions = [new RowDefinition(40), new RowDefinition(GridLength.Star)] };
        root.Add(box);
        var host = new SkUiCoreHost { ClipToBounds = false, Margin = new Thickness(0, 20, 0, 0) }.SetContent(core);
        Grid.SetRow(host, 1);
        root.Add(host);
        using var surface = new SkUiTestSurface(root, Size, 160);
        var frame = surface.Frame();
        Assert.True(IsLime(frame.GetPixel(72, 27)), "the view's badge, left to right");
        Assert.True(IsLime(frame.GetPixel(72, 87)), "the node's badge, left to right");
        root.FlowDirection = FlowDirection.RightToLeft;
        SkUiTestHelpers.Arrange(root, Size, 160);
        frame = surface.Frame(16);
        Assert.True(IsLime(frame.GetPixel(28, 27)), $"the view's badge, right to left: {frame.GetPixel(28, 27)}");
        Assert.False(IsLime(frame.GetPixel(72, 27)));
        Assert.True(IsLime(frame.GetPixel(28, 87)), $"the node's badge, right to left: {frame.GetPixel(28, 87)}");
        Assert.False(IsLime(frame.GetPixel(72, 87)));
    }

    // E5: screen readers.

    private static string? ButtonLabel(SkUiView root) =>
        SkUiSemanticsTree.Build(root).Flatten().Single(node => node.Role == SkUiSemanticsRole.Button).Label;

    [Fact]
    public void ScreenReadersHearTheBadgeAfterTheName()
    {
        var button = new SkUiButton { Text = "Inbox" };
        var root = new SkUiVerticalStackLayout { button };
        SkUiTestHelpers.Arrange(root, 200, 200);
        Assert.Equal("Inbox", ButtonLabel(root));
        SkUiBadge.SetText(button, "3");
        Assert.Equal("Inbox, 3", ButtonLabel(root));
        SkUiBadge.SetSemanticDescription(button, "3 unread");
        Assert.Equal("Inbox, 3 unread", ButtonLabel(root));
        SkUiBadge.SetSemanticDescription(button, null);
        SkUiBadge.SetText(button, ""); // a dot is silent
        Assert.Equal("Inbox", ButtonLabel(root));
        SkUiBadge.SetSemanticDescription(button, "new");
        Assert.Equal("Inbox, new", ButtonLabel(root));
        SkUiBadge.SetIsVisible(button, false);
        Assert.Equal("Inbox", ButtonLabel(root));
        SkUiBadge.SetIsVisible(button, true);
        SemanticProperties.SetDescription(button, "Messages");
        Assert.Equal("Messages, new", ButtonLabel(root));
    }

    [Fact]
    public void ASemanticDescriptionChangeRecordsNothingOnBothLayers()
    {
        var button = new SkUiButton { Text = "Inbox" };
        SkUiBadge.SetText(button, "3");
        var coreButton = new SkUiCoreButton();
        coreButton.SetText("Core").SetBadgeText("4");
        var root = new SkUiVerticalStackLayout { button, new SkUiCoreHost { HeightRequest = 50 }.SetContent(coreButton) };
        using var surface = new SkUiTestSurface(root, 200, 200);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        SkUiBadge.SetSemanticDescription(button, "3 unread");
        coreButton.Badge!.SetSemanticDescription("4 unread");
        surface.Frame(16);
        Assert.Equal(recorded, surface.RecordedPictures);
        var labels = SkUiSemanticsTree.Build(root).Flatten().Where(node => node.Role == SkUiSemanticsRole.Button).Select(node => node.Label).ToList();
        Assert.Equal(["Inbox, 3 unread", "Core, 4 unread"], labels);
    }

    [Fact]
    public void AHiddenViewsBadgeIsNotReadByTheGroupAroundIt()
    {
        var card = new SkUiVerticalStackLayout { new SkUiLabel { Text = "Card" } };
        card.Tapped += (_, _) => { };
        var icon = new SkUiBox { WidthRequest = 20, HeightRequest = 20 };
        SkUiBadge.SetText(icon, "3");
        card.Children.Add(icon);
        var root = new SkUiVerticalStackLayout { card };
        SkUiTestHelpers.Arrange(root, 200, 200);
        string? CardLabel() => SkUiSemanticsTree.Build(root).Flatten().Single(node => node.Label?.StartsWith("Card", StringComparison.Ordinal) == true).Label;
        Assert.Equal("Card, 3", CardLabel()); // a container's badge is read by the group around it
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        Assert.Equal("Card", CardLabel());
    }

    [Fact]
    public void ScreenReadersHearACoreBadgeAfterTheName()
    {
        var button = new SkUiCoreButton();
        button.SetText("Inbox");
        button.SetBadgeText("3");
        var root = new SkUiCoreHost().SetContent(button);
        SkUiTestHelpers.Arrange(root, 200, 60);
        Assert.Equal("Inbox, 3", ButtonLabel(root));
        button.Badge!.SetText("").SetSemanticDescription("new");
        Assert.Equal("Inbox, new", ButtonLabel(root));
        button.Badge = null;
        Assert.Equal("Inbox", ButtonLabel(root));
    }
}

internal static class BadgeTestExtensions
{
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
