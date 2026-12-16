using System.Reflection;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;
using ImagePosition = Microsoft.Maui.Controls.Button.ButtonContentLayout.ImagePosition;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The <c>Padding</c> of a button in right-to-left: its <c>Left</c> stays on the left, as on MAUI's buttons (UIKit's
/// <c>ContentEdgeInsets</c>, Android's <c>SetPadding</c>), with an image as without one; only the image and the text swap
/// sides. On both layers. What is drawn where is read from the badge anchors.
/// </summary>
public class ButtonPaddingDirectionTests
{
    private const double Width = 200, Height = 60, PaddingLeft = 40, PaddingRight = 4, ImageSize = 20, Spacing = 10;
    private const double ContentCenter = (PaddingLeft + Width - PaddingRight) / 2;

    private static readonly Thickness Padding = new(PaddingLeft, 2, PaddingRight, 2);

    private static byte[] Png() => ImageLoadingTests.Png(SKColors.Red, (int)ImageSize, (int)ImageSize);

    private static Rect Anchor(object button, SkUiBadgeAnchor anchor)
    {
        var type = button is SkUiView ? typeof(SkUiView) : typeof(SkUiCoreNode);
        return (Rect)type.GetMethod("GetBadgeAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [anchor])!;
    }

    private static FlowDirection Direction(bool rightToLeft) => rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>An arranged 200 × 60 button of either layer with 40 DIPs of padding on the left and 4 on the right.</summary>
    private static async Task<object> Arranged(bool core, bool image, bool rightToLeft, TextAlignment alignment, ImagePosition position = ImagePosition.Left)
    {
        var layout = new Button.ButtonContentLayout(position, Spacing);
        if (core)
        {
            var node = new SkUiCoreButton();
            node.SetText("Go").SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetPadding(Padding).SetHorizontalTextAlignment(alignment);
            node.SetContentLayout(layout).SetFlowDirection(Direction(rightToLeft));
            if (image)
                node.SetImageSource(SkUiImageSource.FromStream(_ => Task.FromResult<Stream>(new MemoryStream(Png()))));
            await node.ImageLoadingTask;
            node.Measure(Width, Height);
            node.Arrange(new Rect(0, 0, Width, Height));
            return node;
        }
        var view = new SkUiButton
        {
            Text = "Go", FontFamily = SkUiTestHelpers.BundledFontFamily, Padding = Padding, HorizontalTextAlignment = alignment,
            ContentLayout = layout, FlowDirection = Direction(rightToLeft),
            ImageSource = image ? ImageSource.FromStream(() => new MemoryStream(Png())) : null,
        };
        await view.ImageLoadingTask;
        SkUiTestHelpers.Arrange(view, Width, Height);
        return view;
    }

    public static TheoryData<bool, bool, bool> ButtonsInBothDirections()
    {
        var data = new TheoryData<bool, bool, bool>();
        foreach (var core in new[] { false, true })
            foreach (var image in new[] { false, true })
                foreach (var rightToLeft in new[] { false, true })
                    data.Add(core, image, rightToLeft);
        return data;
    }

    [Theory]
    [MemberData(nameof(ButtonsInBothDirections))]
    public async Task TheContentIsCenteredInsideTheSamePaddingInBothDirections(bool core, bool image, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var button = await Arranged(core, image, rightToLeft, TextAlignment.Center);
        var text = Anchor(button, SkUiBadgeAnchor.Text);
        var group = image ? text.Union(Anchor(button, SkUiBadgeAnchor.Image)) : text;
        Assert.Equal(ContentCenter, group.Center.X, 1);
        Assert.Equal(new Rect(PaddingLeft, 2, Width - PaddingLeft - PaddingRight, Height - 4), Anchor(button, SkUiBadgeAnchor.Content));
    }

    [Theory]
    [MemberData(nameof(ButtonsInBothDirections))]
    public async Task TheContentAtTheStartAndEndKeepsThePaddingOfThatPhysicalSide(bool core, bool image, bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        foreach (var alignment in new[] { TextAlignment.Start, TextAlignment.End })
        {
            var button = await Arranged(core, image, rightToLeft, alignment);
            var text = Anchor(button, SkUiBadgeAnchor.Text);
            var group = image ? text.Union(Anchor(button, SkUiBadgeAnchor.Image)) : text;
            if (alignment == TextAlignment.Start != rightToLeft)
                Assert.Equal(PaddingLeft, group.Left, 1);
            else
                Assert.Equal(Width - PaddingRight, group.Right, 1);
        }
    }

    [Theory]
    [InlineData(false, ImagePosition.Left)]
    [InlineData(false, ImagePosition.Right)]
    [InlineData(false, ImagePosition.Top)]
    [InlineData(false, ImagePosition.Bottom)]
    [InlineData(true, ImagePosition.Left)]
    [InlineData(true, ImagePosition.Right)]
    [InlineData(true, ImagePosition.Top)]
    [InlineData(true, ImagePosition.Bottom)]
    public async Task TheImageStillSwapsSidesRightToLeft(bool core, ImagePosition position)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var button = await Arranged(core, image: true, rightToLeft: true, TextAlignment.Center, position);
        var image = Anchor(button, SkUiBadgeAnchor.Image);
        var text = Anchor(button, SkUiBadgeAnchor.Text);
        Assert.Equal(ContentCenter, image.Union(text).Center.X, 1);
        switch (position)
        {
            case ImagePosition.Left:
                Assert.True(image.Left > text.Right, $"{image} {text}");
                break;
            case ImagePosition.Right:
                Assert.True(image.Right < text.Left, $"{image} {text}");
                break;
            default:
                Assert.Equal(ContentCenter, image.Center.X, 1);
                Assert.Equal(ContentCenter, text.Center.X, 1);
                break;
        }
    }

    /// <summary>A chip's chrome is laid out on physical sides: the image and text leave the × its room on the left.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChipsImageAndTextKeepClearOfTheCrossRightToLeft(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var look = SkUiLook.Current;
        object chip;
        Size size;
        if (core)
        {
            var node = new SkUiCoreChip();
            node.SetKind(SkUiChipKind.Input);
            node.SetText("Anna").SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetFlowDirection(FlowDirection.RightToLeft);
            node.SetImageSource(SkUiImageSource.FromStream(_ => Task.FromResult<Stream>(new MemoryStream(Png()))));
            await node.ImageLoadingTask;
            size = node.Measure(double.PositiveInfinity, double.PositiveInfinity);
            node.Arrange(new Rect(Point.Zero, size));
            chip = node;
        }
        else
        {
            var view = new SkUiChip
            {
                Kind = SkUiChipKind.Input, Text = "Anna", FontFamily = SkUiTestHelpers.BundledFontFamily, FlowDirection = FlowDirection.RightToLeft,
                ImageSource = ImageSource.FromStream(() => new MemoryStream(Png())),
            };
            await view.ImageLoadingTask;
            size = ((IView)view).Measure(double.PositiveInfinity, double.PositiveInfinity);
            SkUiTestHelpers.Arrange(view, size.Width, size.Height);
            chip = view;
        }
        var cross = look.DefaultChipPadding.Left + look.ChipIconSize + look.ChipIconSpacing;
        Assert.Equal(cross, Anchor(chip, SkUiBadgeAnchor.Text).Left, 1);
        Assert.Equal(size.Width - look.DefaultChipPadding.Right, Anchor(chip, SkUiBadgeAnchor.Image).Right, 1);
    }

    /// <summary>An execute item's icon and text sit 20 DIPs from the content's edge, on the same physical side in both directions.</summary>
    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public async Task AnExecuteSwipeItemsIconKeepsItsInset(FlowDirection direction)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var item = new SwipeItem { Text = "", IconImageSource = ImageSource.FromStream(() => new MemoryStream(Png())) };
        var swipe = new SkUiSwipeView
        {
            Content = new SkUiContentView { HeightRequest = Height }, FlowDirection = direction,
            RightItems = new SwipeItems { item },
        };
        swipe.RightItems.Mode = SwipeMode.Execute;
        SkUiTestHelpers.Arrange(swipe, Width, Height);
        swipe.Open(OpenSwipeItem.RightItems, animated: false);
        SkUiTestHelpers.Arrange(swipe, Width, Height);
        var button = Assert.IsAssignableFrom<SkUiButton>(swipe.GetItemsHost(OpenSwipeItem.RightItems)!.SkiaChildren.Single());
        await button.ImageLoadingTask;
        SkUiTestHelpers.Arrange(swipe, Width, Height);
        Assert.Equal(20, Anchor(button, SkUiBadgeAnchor.Image).Left, 1);
    }
}
