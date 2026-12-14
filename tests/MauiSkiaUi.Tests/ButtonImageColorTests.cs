using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.21 P3: <c>ImageColor</c> on the buttons of both layers draws the image in one color (every pixel takes it and keeps
/// its alpha), applied when drawn: a change records the button again and loads nothing; a disabled text button dims it
/// with the text. SkUi* and Core draw the same pixels. In the global collection: it reads the loader's load count.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class ButtonImageColorTests
{
    private const int Size = 40;

    // The image: half-transparent red, so a tint that kept the color or dropped the alpha shows.
    private static readonly SKColor ImagePixel = new(0xFF, 0, 0, 0x80);

    private static byte[] Png() => ImageLoadingTests.Png(ImagePixel, 20, 20);

    private static SKBitmap Render(Action<SKCanvas> paint)
    {
        var bitmap = new SKBitmap(Size, Size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        paint(canvas);
        return bitmap;
    }

    private static SKBitmap Render(SkUiView view)
    {
        view.WidthRequest = Size;
        view.HeightRequest = Size;
        SkUiTestHelpers.Arrange(view, Size, Size);
        return Render(view.Paint);
    }

    private static SKBitmap Render(SkUiCoreNode node)
    {
        node.SetWidth(Size).SetHeight(Size);
        node.Measure(Size, Size);
        node.Arrange(new Rect(0, 0, Size, Size));
        return Render(node.Paint);
    }

    private static SKColor Center(SKBitmap bitmap) => bitmap.GetPixel(Size / 2, Size / 2);

    /// <summary>A text button with only an image: no fill, padding or minimum height, so the center shows the image.</summary>
    private static async Task<SkUiButton> Button(Color? imageColor)
    {
        var button = new SkUiButton
        {
            FillColor = Colors.Transparent, Padding = new Thickness(0), MinimumHeightRequest = 0, MinimumWidthRequest = 0,
            ImageSource = ImageSource.FromStream(() => new MemoryStream(Png())), ImageColor = imageColor
        };
        await button.ImageLoadingTask;
        return button;
    }

    private static async Task<SkUiCoreButton> CoreButton(Color? imageColor)
    {
        var button = new SkUiCoreButton().SetImageColor(imageColor);
        button.SetFillColor(Colors.Transparent).SetPadding(new Thickness(0)).SetMinimumHeight(0).SetMinimumWidth(0);
        button.SetImageSource(SkUiImageSource.FromStream(_ => Task.FromResult<Stream>(new MemoryStream(Png()))));
        await button.ImageLoadingTask;
        return button;
    }

    private static async Task<SkUiImageButton> ImageButton(Color? imageColor)
    {
        var button = new SkUiImageButton { Source = ImageSource.FromStream(() => new MemoryStream(Png())), ImageColor = imageColor };
        await button.LoadingTask;
        return button;
    }

    private static SkUiCoreImageButton CoreImageButton(Color? imageColor)
    {
        var button = new SkUiCoreImageButton().SetImageColor(imageColor);
        button.SetImage(SKImage.FromEncodedData(Png()), ownsImage: true);
        return button;
    }

    private static void AssertTinted(SKColor pixel, SKColor tint)
    {
        Assert.InRange(pixel.Alpha, ImagePixel.Alpha - 2, ImagePixel.Alpha + 2);
        // Unpremultiplied read: the color is the tint's, within rounding.
        Assert.InRange(Math.Abs(pixel.Red - tint.Red) + Math.Abs(pixel.Green - tint.Green) + Math.Abs(pixel.Blue - tint.Blue), 0, 6);
    }

    [Fact]
    public async Task TextButtonsDrawTheirImageInTheColorOnBothLayers()
    {
        using var untinted = Render(await Button(null));
        Assert.Equal(ImagePixel.Red, Center(untinted).Red);
        Assert.Equal(0, Center(untinted).Blue);

        using var tinted = Render(await Button(Colors.Blue));
        using var core = Render(await CoreButton(Colors.Blue));
        AssertTinted(Center(tinted), SKColors.Blue);
        Assert.Equal(tinted.Pixels, core.Pixels);
    }

    [Fact]
    public async Task ImageButtonsDrawTheirImageInTheColorOnBothLayers()
    {
        using var untinted = Render(await ImageButton(null));
        Assert.Equal(ImagePixel.Red, Center(untinted).Red);

        using var tinted = Render(await ImageButton(Colors.Lime));
        using var core = Render(CoreImageButton(Colors.Lime));
        AssertTinted(Center(tinted), SKColors.Lime);
        Assert.Equal(tinted.Pixels, core.Pixels);
    }

    [Fact]
    public async Task ADisabledTextButtonDimsTheTintWithItsText()
    {
        var button = await Button(Colors.Blue);
        var core = await CoreButton(Colors.Blue);
        button.IsEnabled = false;
        core.SetIsEnabled(false);

        using var bitmap = Render(button);
        using var coreBitmap = Render(core);
        var pixel = Center(bitmap);
        var expected = ImagePixel.Alpha * SkUiLook.Current.DisabledButtonContentOpacity;
        Assert.InRange(pixel.Alpha, expected - 2, expected + 2);
        Assert.Equal(0, pixel.Red);
        Assert.Equal(bitmap.Pixels, coreBitmap.Pixels);
    }

    [Fact]
    public async Task AColorChangeRecordsTheButtonAgainAndLoadsNothing()
    {
        var button = await Button(Colors.Blue);
        var host = new SkUiContentView { Content = button };
        using var surface = new SkUiTestSurface(host, Size, Size);
        AssertTinted(Center(surface.Frame()), SKColors.Blue);
        var loads = SkUiImageLoader.LoadCount;
        var recorded = surface.RecordedPictures;
        var layouts = 0;
        button.LayoutInvalidated += (_, _) => layouts++;

        button.ImageColor = Colors.Lime;
        AssertTinted(Center(surface.Frame(1)), SKColors.Lime);
        Assert.Equal(recorded + 1, surface.RecordedPictures); // the button only
        Assert.Equal(loads, SkUiImageLoader.LoadCount);
        Assert.Equal(0, layouts);

        button.SetImageColor(null);
        Assert.Equal(ImagePixel.Red, Center(surface.Frame(2)).Red);
        Assert.Equal(loads, SkUiImageLoader.LoadCount);
    }

    [Fact]
    public void TheCoreSetterSkipsTheSameColorAndRaisesTheChange()
    {
        var button = new SkUiCoreButton();
        var imageButton = new SkUiCoreImageButton();
        var changes = new List<string?>();
        button.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        imageButton.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        button.SetImageColor(Colors.Red).SetImageColor(Colors.Red);
        imageButton.SetImageColor(Colors.Red).SetImageColor(Colors.Red);

        Assert.Equal([nameof(SkUiCoreButton.ImageColor), nameof(SkUiCoreImageButton.ImageColor)], changes);
        Assert.Equal(Colors.Red, button.ImageColor);
        Assert.Null(new SkUiButton().ImageColor);
        Assert.Null(new SkUiImageButton().ImageColor);
    }
}
