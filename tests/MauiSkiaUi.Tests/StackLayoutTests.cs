using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiStackLayout"/> and <see cref="SkUiCoreStackLayout"/>: MAUI's <c>StackLayout</c>, whose direction follows
/// <c>Orientation</c> (vertical by default) and changes at run time, laid out as the fixed stacks of the same direction.
/// </summary>
public sealed class StackLayoutTests
{
    private const double Width = 300;
    private const double Height = 400;

    private static SkUiBox Box(double width, double height) => new() { WidthRequest = width, HeightRequest = height, Color = Colors.Teal };

    private static void Fill(Microsoft.Maui.ILayout layout)
    {
        foreach (var (width, height) in new[] { (40.0, 20.0), (60.0, 30.0), (30.0, 50.0) })
            layout.Add(Box(width, height));
    }

    private static Rect[] Frames(SkUiLayout layout) => [.. layout.Children.Select(child => ((SkUiView)child).Frame)];

    private static Rect[] Arranged(SkUiLayout layout)
    {
        var host = new SkUiGrid { Children = { layout } };
        SkUiTestHelpers.Arrange(host, Width, Height);
        return Frames(layout);
    }

    [Fact]
    public void ItIsVerticalByDefaultAndTurnsAtRunTime()
    {
        var stack = new SkUiStackLayout { Spacing = 6, Padding = new Thickness(4) };
        Fill(stack);
        var vertical = new SkUiVerticalStackLayout { Spacing = 6, Padding = new Thickness(4) };
        Fill(vertical);
        var horizontal = new SkUiHorizontalStackLayout { Spacing = 6, Padding = new Thickness(4) };
        Fill(horizontal);

        var verticalFrames = Arranged(vertical);
        var horizontalFrames = Arranged(horizontal);

        Assert.Equal(StackOrientation.Vertical, stack.Orientation);
        var host = new SkUiGrid { Children = { stack } };
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(verticalFrames, Frames(stack));

        stack.Orientation = StackOrientation.Horizontal;
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(horizontalFrames, Frames(stack));
        Assert.True(Frames(stack)[1].X > Frames(stack)[0].Right);

        stack.SetOrientation(StackOrientation.Vertical);
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(verticalFrames, Frames(stack));
    }

    [Fact]
    public void AChangeOfOrientationMeasuresAgain()
    {
        var stack = new SkUiStackLayout { HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
        Fill(stack);
        var host = new SkUiGrid { Children = { stack } };
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(new Size(60, 100), stack.Bounds.Size);
        stack.Orientation = StackOrientation.Horizontal;
        SkUiTestHelpers.Arrange(host, Width, Height);
        Assert.Equal(new Size(130, 50), stack.Bounds.Size);
    }

    [Fact]
    public void AStyleCanSetTheOrientation()
    {
        var style = new Style(typeof(SkUiStackLayout)) { Setters = { new Setter { Property = SkUiStackLayout.OrientationProperty, Value = StackOrientation.Horizontal } } };
        var stack = new SkUiStackLayout { Style = style };
        Fill(stack);
        Assert.Equal(StackOrientation.Horizontal, stack.Orientation);
        var frames = Arranged(stack);
        Assert.True(frames[1].X >= frames[0].Right); // side by side
    }

    [Fact]
    public void InvalidValuesAreRejected()
    {
        var stack = new SkUiStackLayout();
        stack.Orientation = (StackOrientation)7; // ignored with a warning, as MAUI's invalid values
        Assert.Equal(StackOrientation.Vertical, stack.Orientation);
        stack.Spacing = -1;
        Assert.Equal(0, stack.Spacing);
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetOrientation((StackOrientation)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.SetSpacing(-1));

        var core = new SkUiCoreStackLayout();
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetOrientation((StackOrientation)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.Orientation = (StackOrientation)7);
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetSpacing(-1));
        Assert.Equal(StackOrientation.Vertical, core.Orientation);
    }

    private static SkUiCoreNode[] CoreChildren() =>
    [
        new SkUiCoreBox().SetWidth(40).SetHeight(20),
        new SkUiCoreBox().SetWidth(60).SetHeight(30),
        new SkUiCoreBox().SetWidth(30).SetHeight(50),
    ];

    private static Rect[] CoreFrames(SkUiCorePanel panel)
    {
        var host = new SkUiCoreHost().SetContent(panel);
        var root = new SkUiGrid { Children = { host } };
        SkUiTestHelpers.Arrange(root, Width, Height);
        return [.. panel.Children.Select(child => child.Frame)];
    }

    [Fact]
    public void TheCoreStackLaysOutAsTheFixedStacks()
    {
        var stack = new SkUiCoreStackLayout().SetSpacing(6).SetPadding(new Thickness(4));
        foreach (var child in CoreChildren())
            stack.Add(child);
        var vertical = new SkUiCoreVerticalStackLayout().SetSpacing(6).SetPadding(new Thickness(4));
        foreach (var child in CoreChildren())
            vertical.Add(child);
        var horizontal = new SkUiCoreHorizontalStackLayout().SetSpacing(6).SetPadding(new Thickness(4));
        foreach (var child in CoreChildren())
            horizontal.Add(child);

        var host = new SkUiCoreHost().SetContent(stack);
        var root = new SkUiGrid { Children = { host } };
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(CoreFrames(vertical), stack.Children.Select(child => child.Frame));

        var changed = new List<string?>();
        stack.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        stack.SetOrientation(StackOrientation.Horizontal).SetOrientation(StackOrientation.Horizontal);
        Assert.Equal([nameof(SkUiCoreStackLayout.Orientation)], changed);
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(CoreFrames(horizontal), stack.Children.Select(child => child.Frame));
    }

    [Fact]
    public void TheLayersPlaceChildrenAlike()
    {
        var view = new SkUiStackLayout { Orientation = StackOrientation.Horizontal, Spacing = 5 };
        Fill(view);
        var core = new SkUiCoreStackLayout().SetOrientation(StackOrientation.Horizontal).SetSpacing(5);
        foreach (var child in CoreChildren())
            core.Add(child);
        Assert.Equal(Arranged(view), CoreFrames(core));
    }
}
