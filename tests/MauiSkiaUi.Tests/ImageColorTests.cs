using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.21: <c>ImageColor</c> on <see cref="SkUiImage"/> and <see cref="SkUiCoreImage"/> (the image buttons inherit it) draws
/// the image in one color, applied when drawn: a change records the image again and loads nothing, unlike an
/// <see cref="SkUiTintTransformation"/>. Placeholders take it while <c>TransformPlaceholders</c> is on. In the global
/// collection: it reads the loader's load count.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class ImageColorTests
{
    private const int Size = 40;

    // Half-transparent red, so a tint that kept the color or dropped the alpha shows.
    private static readonly SKColor ImagePixel = new(0xFF, 0, 0, 0x80);

    private static byte[] Png(SKColor color) => ImageLoadingTests.Png(color, 20, 20);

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
        SkUiTestHelpers.Arrange(view, Size, Size);
        return Render(view.Paint);
    }

    private static SKBitmap Render(SkUiCoreNode node)
    {
        node.Measure(Size, Size);
        node.Arrange(new Rect(0, 0, Size, Size));
        return Render(node.Paint);
    }

    private static SKColor Center(SKBitmap bitmap) => bitmap.GetPixel(Size / 2, Size / 2);

    private static async Task<SkUiImage> Image(Color? imageColor)
    {
        var image = new SkUiImage { Source = ImageSource.FromStream(() => new MemoryStream(Png(ImagePixel))), ImageColor = imageColor, Aspect = Aspect.Fill };
        await image.LoadingTask;
        return image;
    }

    private static SkUiCoreImage CoreImage(Color? imageColor) =>
        new SkUiCoreImage().SetImageColor(imageColor).SetAspect(Aspect.Fill).SetImage(SKImage.FromEncodedData(Png(ImagePixel)), ownsImage: true);

    private static void AssertTinted(SKColor pixel, SKColor tint)
    {
        Assert.InRange(pixel.Alpha, ImagePixel.Alpha - 2, ImagePixel.Alpha + 2);
        Assert.InRange(Math.Abs(pixel.Red - tint.Red) + Math.Abs(pixel.Green - tint.Green) + Math.Abs(pixel.Blue - tint.Blue), 0, 6);
    }

    [Fact]
    public async Task ImagesDrawInTheColorOnBothLayers()
    {
        using var untinted = Render(await Image(null));
        Assert.Equal(ImagePixel.Red, Center(untinted).Red);
        Assert.Equal(0, Center(untinted).Blue);

        using var tinted = Render(await Image(Colors.Blue));
        using var core = Render(CoreImage(Colors.Blue));
        AssertTinted(Center(tinted), SKColors.Blue);
        Assert.Equal(tinted.Pixels, core.Pixels);
        // Only where the image is: the layer covers the image's area, outside stays clear.
        using var corner = Render(CoreImage(Colors.Blue).SetAspect(Aspect.AspectFit).SetWidth(Size).SetHeight(Size / 2.0));
        Assert.Equal(0, corner.GetPixel(Size / 2, Size - 2).Alpha);
    }

    [Fact]
    public void AnImageDrawnPastItsAreaIsTintedWhole()
    {
        // A 40 × 10 image in a button's 20 × 20 area inside a padding of 10 spills into the padding with AspectFill and
        // Center (the button clips to its bounds, not to the area); tinted, it keeps the shape it has untinted.
        var wide = ImageLoadingTests.Png(ImagePixel, 40, 10);
        foreach (var aspect in new[] { Aspect.AspectFill, Aspect.Center })
        {
            SkUiCoreImageButton Button(Color? color) => (SkUiCoreImageButton)new SkUiCoreImageButton().SetImageColor(color).SetPadding(new Thickness(10))
                .SetAspect(aspect).SetImage(SKImage.FromEncodedData(wide), ownsImage: true);
            using var plain = Render(Button(null));
            using var tinted = Render(Button(Colors.Blue));
            Assert.InRange(plain.GetPixel(3, 20).Alpha, ImagePixel.Alpha - 2, ImagePixel.Alpha + 2); // the left padding
            AssertTinted(tinted.GetPixel(3, 20), SKColors.Blue);
            for (var x = 0; x < Size; x++)
            for (var y = 0; y < Size; y++)
                Assert.True(plain.GetPixel(x, y).Alpha == tinted.GetPixel(x, y).Alpha, $"{aspect} at {x}, {y}");
        }
    }

    [Fact]
    public async Task AColorChangeRecordsTheImageAgainAndLoadsNothing()
    {
        var image = await Image(Colors.Blue);
        var host = new SkUiContentView { Content = image };
        using var surface = new SkUiTestSurface(host, Size, Size);
        AssertTinted(Center(surface.Frame()), SKColors.Blue);
        var loads = SkUiImageLoader.LoadCount;
        var recorded = surface.RecordedPictures;
        var layouts = 0;
        image.LayoutInvalidated += (_, _) => layouts++;

        image.ImageColor = Colors.Lime;
        AssertTinted(Center(surface.Frame(1)), SKColors.Lime);
        Assert.Equal(recorded + 1, surface.RecordedPictures); // the image only
        Assert.Equal(loads, SkUiImageLoader.LoadCount);
        Assert.Equal(0, layouts);

        image.SetImageColor(null);
        Assert.Equal(ImagePixel.Red, Center(surface.Frame(2)).Red);
        Assert.Equal(loads, SkUiImageLoader.LoadCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APlaceholderTakesTheColorWhileItIsTransformed(bool transformPlaceholders)
    {
        var gate = new TaskCompletionSource();
        var image = new SkUiImage
        {
            ImageColor = Colors.Blue, Aspect = Aspect.Fill, TransformPlaceholders = transformPlaceholders,
            LoadingPlaceholder = ImageSource.FromStream(() => new MemoryStream(Png(SKColors.Lime))),
            Source = ImageSource.FromStream(async token => { await gate.Task.WaitAsync(token); return new MemoryStream(Png(ImagePixel)); })
        };
        for (var tries = 0; tries < 200 && !image.IsShowingPlaceholder; tries++)
            await Task.Delay(5);
        Assert.True(image.IsShowingPlaceholder);
        using (var placeholder = Render(image))
        {
            var pixel = Center(placeholder);
            if (transformPlaceholders)
                Assert.True(pixel.Blue > 240 && pixel.Green < 16, pixel.ToString());
            else
                Assert.True(pixel.Green > 240 && pixel.Blue < 16, pixel.ToString());
        }

        gate.SetResult();
        await image.LoadingTask;
        using var loaded = Render(image);
        AssertTinted(Center(loaded), SKColors.Blue); // the image itself always
    }

    [Fact]
    public void TheCoreSetterSkipsTheSameColorAndRaisesTheChange()
    {
        var image = new SkUiCoreImage();
        var button = new SkUiCoreImageButton();
        var changes = new List<string?>();
        image.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        button.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        image.SetImageColor(Colors.Red).SetImageColor(Colors.Red);
        button.SetImageColor(Colors.Red).SetImageColor(Colors.Red); // the button's typed fluent setter, the image's property
        Assert.Equal([nameof(SkUiCoreImage.ImageColor), nameof(SkUiCoreImage.ImageColor)], changes);
        Assert.Equal(Colors.Red, button.ImageColor);
        Assert.Null(new SkUiImage().ImageColor);
        Assert.Same(SkUiImage.ImageColorProperty, SkUiImageButton.ImageColorProperty); // one property, inherited
    }
}
