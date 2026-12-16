using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.22 B8b: <c>PressEffectColor</c> on views and Core nodes (and <see cref="SkUiCollectionView.ItemPressEffectColor"/>): the press
/// feedback of buttons, image buttons, chips and <c>ShowsPressEffect</c> in the app's color, as a ripple or a tint by the
/// look, clipped to the rounded shape; without one the look draws what it always drew.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PressColorTests
{
    private const int Side = 100;
    private static readonly SKColor Blue = SKColors.Blue;
    private static long _pointer = 220_000;

    private static void WithLook(SkUiLook look, Action body)
    {
        var previous = SkUiLook.Current;
        try
        {
            SkUiLook.Current = look;
            body();
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    private static void At(SkUiTestSurface surface, double milliseconds)
    {
        surface.Root.AnimationClock.Tick(TimeSpan.FromMilliseconds(milliseconds));
        surface.Frame(milliseconds);
    }

    private static SkUiTestSurface Surface(SkUiView content)
    {
        var surface = new SkUiTestSurface(new SkUiContentView { BackgroundColor = Colors.White, Content = content }, Side, Side);
        surface.Frame();
        return surface;
    }

    private static SkUiTestSurface Surface(SkUiCoreNode node) => Surface(new SkUiCoreHost().SetContent(node));

    /// <summary>Presses the centre and holds it until the press (and the ripple) has settled.</summary>
    private static long Hold(SkUiTestSurface surface)
    {
        var id = ++_pointer;
        surface.Root.Touch(new(id, SkUiTouchAction.Pressed, new Point(50, 50), TimeSpan.FromSeconds(1)));
        surface.Frame(0);
        At(surface, 2000);
        return id;
    }

    private static SKColor Pixel(SkUiTestSurface surface, int x = 50, int y = 20) => surface.Bitmap.GetPixel(x, y);

    /// <summary>A square control of 100 × 100 with a gray fill and a round shape: its corners stay white.</summary>
    private static object Make(string kind, Color? pressColor) => kind switch
    {
        "Button" => new SkUiButton { FillColor = Colors.Gray, CornerRadius = 50, Padding = 0, BorderWidth = 0, PressEffectColor = pressColor },
        "ImageButton" => new SkUiImageButton { BackgroundColor = Colors.Gray, CornerRadius = 50, PressEffectColor = pressColor },
        "Chip" => new SkUiChip { BackgroundColor = Colors.Gray, CornerRadius = 50, PressEffectColor = pressColor },
        "Card" => Tappable(new SkUiBorder
        {
            BackgroundColor = Colors.Gray, CornerRadius = 50, StrokeThickness = 0, ShowsPressEffect = true, PressEffectColor = pressColor
        }),
        "CoreButton" => new SkUiCoreButton().SetFillColor(Colors.Gray).SetCornerRadius(50).SetPressEffectColor(pressColor),
        "CoreImageButton" => new SkUiCoreImageButton().SetCornerRadius(50).SetBackground(new SolidPaint(Colors.Gray)).SetPressEffectColor(pressColor),
        "CoreChip" => new SkUiCoreChip().SetCornerRadius(50).SetBackground(new SolidPaint(Colors.Gray)).SetPressEffectColor(pressColor),
        _ => Tappable(new SkUiCoreBorder().SetStrokeThickness(0).SetCornerRadius(50).SetBackground(new SolidPaint(Colors.Gray))
            .SetShowsPressEffect(true).SetPressEffectColor(pressColor))
    };

    private static SkUiBorder Tappable(SkUiBorder border)
    {
        border.Tapped += (_, _) => { };
        return border;
    }

    private static SkUiCoreNode Tappable(SkUiCoreNode node)
    {
        node.Tapped += (_, _) => { };
        return node;
    }

    private static SkUiTestSurface SurfaceOf(object control) => control is SkUiView view ? Surface(view) : Surface((SkUiCoreNode)control);

    public static TheoryData<string> Kinds => ["Button", "ImageButton", "Chip", "Card", "CoreButton", "CoreImageButton", "CoreChip", "CoreCard"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AHeldControlShowsItsPressColorInItsRoundedShapeAndTheReleaseFadesIt(string kind)
    {
        foreach (var look in new SkUiLook[] { new DefaultSkUiLook { PressEffect = SkUiPressEffect.Dim }, new DefaultSkUiLook { PressEffect = SkUiPressEffect.Ripple } })
            WithLook(look, () =>
            {
                using var surface = SurfaceOf(Make(kind, Colors.Blue));
                var rest = Pixel(surface);
                Assert.Equal(new SKColor(128, 128, 128), rest);
                var id = Hold(surface);

                Assert.Equal(Blue, Pixel(surface)); // an opaque color covers the fill, with its own opacity
                Assert.Equal(SKColors.White, Pixel(surface, 3, 3)); // outside the rounded shape
                Assert.Equal(SKColors.White, Pixel(surface, 96, 96));

                surface.Root.Touch(new(id, SkUiTouchAction.Released, new Point(50, 50), TimeSpan.FromSeconds(4)));
                surface.Frame(2001);
                At(surface, 2060);
                var fading = Pixel(surface);
                Assert.NotEqual(Blue, fading);
                Assert.NotEqual(rest, fading);
                At(surface, 9000);
                Assert.Equal(rest, Pixel(surface));
            });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ASeeThroughColorIsBlendedWithItsOwnOpacity(string kind)
    {
        WithLook(new DefaultSkUiLook { PressEffect = SkUiPressEffect.Dim }, () =>
        {
            using var surface = SurfaceOf(Make(kind, new Color(0, 0, 1f, 0.5f)));
            Hold(surface);
            // Over the unpressed gray fill: it neither fades nor darkens under the tint.
            var pixel = Pixel(surface);
            Assert.InRange(pixel.Red, 62, 66);
            Assert.InRange(pixel.Green, 62, 66);
            Assert.InRange(pixel.Blue, 189, 193);
        });
    }

    /// <summary>Setting the color the look uses itself draws the same bytes as none set, where the look draws a tint or a ripple.</summary>
    [Theory]
    [InlineData("Card", SkUiPressEffect.Dim, 48)]
    [InlineData("ImageButton", SkUiPressEffect.Dim, 48)]
    [InlineData("CoreCard", SkUiPressEffect.Dim, 48)]
    [InlineData("CoreImageButton", SkUiPressEffect.Dim, 48)]
    [InlineData("Card", SkUiPressEffect.Ripple, 56)]
    [InlineData("ImageButton", SkUiPressEffect.Ripple, 56)]
    [InlineData("CoreCard", SkUiPressEffect.Ripple, 56)]
    [InlineData("CoreImageButton", SkUiPressEffect.Ripple, 56)]
    public void WithoutAColorTheLooksOwnIsDrawn(string kind, SkUiPressEffect effect, int alpha)
    {
        WithLook(new DefaultSkUiLook { PressEffect = effect }, () =>
        {
            using var unset = SurfaceOf(Make(kind, null));
            using var set = SurfaceOf(Make(kind, Color.FromRgba(0, 0, 0, alpha)));
            Hold(unset);
            Hold(set);
            Assert.NotEqual(new SKColor(128, 128, 128), Pixel(unset));
            Assert.Equal(unset.Bitmap.Bytes, set.Bitmap.Bytes);
        });
    }

    [Fact]
    public void AFadeIsNotColored()
    {
        WithLook(new DefaultSkUiLook { PressEffect = SkUiPressEffect.Dim }, () =>
        {
            byte[] Held(Color? color)
            {
                var card = (SkUiBorder)Make("Card", color);
                card.PressFeedback = SkUiPressFeedback.Fade;
                using var surface = Surface(card);
                Hold(surface);
                return surface.Bitmap.Bytes;
            }

            Assert.Equal(Held(null), Held(Colors.Blue));
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AChangeRepaintsOnlyWhileAPressShows(string kind)
    {
        void Set(object control, Color? color)
        {
            if (control is SkUiView view)
                view.PressEffectColor = color;
            else
                ((SkUiCoreNode)control).PressEffectColor = color;
        }

        WithLook(new DefaultSkUiLook { PressEffect = SkUiPressEffect.Dim }, () =>
        {
            var control = Make(kind, null);
            using var surface = SurfaceOf(control);
            var recorded = surface.RecordedPictures;
            Set(control, Colors.Red);
            surface.Frame(1);
            Assert.Equal(recorded, surface.RecordedPictures);

            Hold(surface);
            Assert.Equal(SKColors.Red, Pixel(surface));
            Set(control, Colors.Blue);
            surface.Frame(2001);
            Assert.Equal(Blue, Pixel(surface));
        });
    }

    [Fact]
    public void ADisabledImageButtonKeepsItsVeil()
    {
        WithLook(new DefaultSkUiLook(), () =>
        {
            byte[] Disabled(Color? color)
            {
                var button = (SkUiImageButton)Make("ImageButton", color);
                button.IsEnabled = false;
                using var surface = Surface(button);
                return surface.Bitmap.Bytes;
            }

            Assert.Equal(Disabled(null), Disabled(Colors.Blue));
        });
    }

    [Fact]
    public void AListsItemsTakeTheListsColor()
    {
        WithLook(new DefaultSkUiLook { PressEffect = SkUiPressEffect.Dim }, () =>
        {
            var list = new SkUiCollectionView
            {
                ItemsSource = new[] { "a", "b" }, ShowsItemPressEffect = true, SelectionMode = SkUiSelectionMode.Single,
                SelectionBackground = new SolidColorBrush(Colors.Transparent),
                ItemTemplate = new DataTemplate(() => new SkUiBox { Color = Colors.Gray, HeightRequest = 80 })
            };
            list.SetItemPressEffectColor(Colors.Blue);
            using var clock = new ManualGestureClock();
            using var surface = Surface(list);
            surface.Root.Touch(new(++_pointer, SkUiTouchAction.Pressed, new Point(50, 50), TimeSpan.FromSeconds(1)));
            clock.Advance(SkUiGestureSettings.PressDelay); // a press the scroller competes for shows after the delay
            surface.Frame(0);
            At(surface, 2000);
            Assert.Equal(Blue, Pixel(surface));
            list.ItemPressEffectColor = Colors.Red; // while the press shows
            surface.Frame(2001);
            Assert.Equal(SKColors.Red, Pixel(surface));
            list.ItemPressEffectColor = null;
            surface.Frame(2002);
            Assert.Equal(new SKColor(104, 104, 104), Pixel(surface)); // the look's tint over the gray
        });
    }

    /// <summary>A press or release easing may overshoot: an opaque color stays opaque (its alpha does not wrap around, as it does on .NET 10).</summary>
    [Theory]
    [InlineData(SkUiPressEffect.Dim, 1.05f, 0, 1)]
    [InlineData(SkUiPressEffect.Ripple, 0, 1, -0.05f)] // a release that first pulls back
    public void AnOvershootingPressKeepsAnOpaqueColorOpaque(SkUiPressEffect effect, float pressed, float ripple, float fade)
    {
        var look = new DefaultSkUiLook { PressEffect = effect };
        var press = new SkUiPressVisual(pressed, new SKPoint(5, 5), ripple, fade);
        using var bitmap = new SKBitmap(10, 10);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        look.DrawPressOverlay(canvas, new SkUiPressOverlayPaint(new SKRect(0, 0, 10, 10), default, press, IsEnabled: true) { PressColor = Blue });
        Assert.Equal(Blue, bitmap.GetPixel(5, 5));
    }
}

/// <summary><c>PressEffectColor</c> in XAML and in a style.</summary>
[Collection(RuntimeXamlCollection.Name)]
public class PressColorXamlTests
{
    [Fact]
    public void ItIsSetInXamlAndByStyles()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        const string xaml = """
            <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <ContentView.Resources>
                <Style TargetType="sk:SkUiButton"><Setter Property="PressEffectColor" Value="#400000FF" /></Style>
              </ContentView.Resources>
              <sk:SkUiVerticalStackLayout>
                <sk:SkUiButton />
                <sk:SkUiBorder ShowsPressEffect="True" PressEffectColor="Red" />
                <sk:SkUiCollectionView ItemPressEffectColor="Green" />
              </sk:SkUiVerticalStackLayout>
            </ContentView>
            """;
        var root = new ContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var children = ((SkUiVerticalStackLayout)root.Content).Children;
        Assert.Equal(Color.FromArgb("#400000FF"), ((SkUiButton)children[0]).PressEffectColor);
        Assert.Equal(Colors.Red, ((SkUiBorder)children[1]).PressEffectColor);
        Assert.Equal(Colors.Green, ((SkUiCollectionView)children[2]).ItemPressEffectColor);
        Assert.Null(new SkUiLabel().PressEffectColor);
    }
}
