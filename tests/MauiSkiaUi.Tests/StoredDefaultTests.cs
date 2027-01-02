using MauiSkiaUi.Core;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// MAUI keeps a default made by a <c>defaultValueCreator</c> in the view's property store from its first read on (about 230
/// bytes, plus the collection where the default is one) and reports the property as set. Drawn views therefore do not read
/// such a property themselves while nothing set it; the defaults made on first use still work in place.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class StoredDefaultTests
{
    public static TheoryData<string> DrawnControls => new(typeof(SkUiView).Assembly.GetTypes()
        .Where(type => type is { IsPublic: true, IsAbstract: false, IsGenericTypeDefinition: false } && type.IsAssignableTo(typeof(SkUiView))
            && type.GetConstructor(Type.EmptyTypes) is not null)
        .Select(type => type.FullName!).Order());

    [Theory]
    [MemberData(nameof(DrawnControls))]
    public void DrawingStoresNoDefaults(string typeName)
    {
        var view = (SkUiView)Activator.CreateInstance(typeof(SkUiView).Assembly.GetType(typeName)!)!;
        if (view is SkUiBorder border)
            border.Stroke = Brush.Red;
        if (view is SkUiShape shape)
            shape.Stroke = Brush.Red;
        Draw(new SkUiLayout { Children = { view } });

        // ZoomView sets its own clipping.
        BindableProperty[] properties =
        [
            .. view is SkUiZoomView ? Array.Empty<BindableProperty>() : [SkUiView.ClipToBoundsProperty],
            SkUiView.SafeAreaEdgesShared, SkUiLabel.CornerRadiiProperty, SkUiLabel.BorderWidthProperty, SkUiLabel.FormattedTextProperty,
            SkUiBorder.StrokeDashArrayProperty, SkUiShape.StrokeDashArrayProperty, SkUiImage.TransformationsProperty,
            SkUiGrid.RowDefinitionsProperty, SkUiGrid.ColumnDefinitionsProperty,
            SkUiSwipeView.LeftItemsProperty, SkUiSwipeView.RightItemsProperty, SkUiSwipeView.TopItemsProperty, SkUiSwipeView.BottomItemsProperty
        ];
        Assert.Empty(properties.Where(view.IsSet).Select(property => property.PropertyName));
    }

    [Fact]
    public void ASurfaceRootStoresNoSafeAreaDefault()
    {
        var root = new SkUiLayout();
        Draw(root);
        Assert.False(root.IsSet(SkUiLayout.SafeAreaEdgesProperty));
        Assert.Equal(SafeAreaEdges.None, root.SafeAreaEdges);
    }

    [Fact]
    public void TextStoresNoFormattedText()
    {
        var label = new SkUiLabel { Text = "one" };
        label.Text = "two";
        Assert.False(label.IsSet(SkUiLabel.FormattedTextProperty));

        label.FormattedText = new FormattedString { Spans = { new Span { Text = "spans" } } };
        label.Text = "three";
        Assert.Null(label.FormattedText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AButtonDrawnBeforeTakesTheCornersAndBorderOfANewLook(bool core)
    {
        var first = new ButtonLook(4, 1);
        var second = new ButtonLook(15, 3);
        var root = new SkUiLayout
        {
            Look = first, Children = { core ? new SkUiCoreHost().SetContent(new SkUiCoreButton().SetText("Go")) : new SkUiButton { Text = "Go" } }
        };
        Draw(root);
        Assert.Equal((4d, 1f), first.Drawn);

        root.Look = second;
        Draw(root);
        Assert.Equal((15d, 3f), second.Drawn);
    }

    public enum Corners { Radii, Radius }

    [Theory]
    [InlineData(Corners.Radii, false)]
    [InlineData(Corners.Radius, false)]
    [InlineData(Corners.Radii, true)]
    [InlineData(Corners.Radius, true)]
    public void TheAppLooksDefaultsSetUnderASubtreeLookAreDrawn(Corners corners, bool afterLookChange)
    {
        // Right after a look change the button still has the old look's corners and border until it is measured again.
        var look = new ButtonLook(15, 3);
        var button = new SkUiButton { Text = "Go" };
        var root = new SkUiLayout { Look = look, Children = { button } };
        Draw(root);
        if (afterLookChange)
            root.Look = look = new ButtonLook(20, 4);

        SetCorners(button, corners, DefaultSkUiLook.Instance.DefaultButtonCornerRadius);
        button.BorderWidth = DefaultSkUiLook.Instance.DefaultButtonBorderWidth;
        Draw(root);
        Assert.Equal((DefaultSkUiLook.Instance.DefaultButtonCornerRadius, (float)DefaultSkUiLook.Instance.DefaultButtonBorderWidth), look.Drawn);
    }

    [Fact]
    public void CornerRadiiStillReportTheUniformCornerRadius()
    {
        var button = new SkUiButton { Text = "Go" };
        var changes = 0;
        button.PropertyChanged += (_, args) => changes += args.PropertyName == nameof(SkUiButton.CornerRadius) ? 1 : 0;
        button.CornerRadii = new CornerRadius(13);
        Assert.Equal(13, button.CornerRadius);
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData(Corners.Radii)]
    [InlineData(Corners.Radius)]
    public void AnAppStyleSettingTheLooksOwnCornersIsDrawn(Corners corners)
    {
        // The style runs in MAUI's View constructor and sets the value the property has: no change is raised.
        var radius = DefaultSkUiLook.Instance.DefaultButtonCornerRadius;
        var previous = Application.Current;
        try
        {
            var setter = corners == Corners.Radii
                ? new Setter { Property = SkUiLabel.CornerRadiiProperty, Value = new CornerRadius(radius) }
                : new Setter { Property = SkUiLabel.CornerRadiusProperty, Value = (int)radius };
            Application.Current = new Application { Resources = { new Style(typeof(SkUiButton)) { Setters = { setter } } } };
            var button = new SkUiButton { Text = "Go" };
            Assert.True(button.IsSet(setter.Property));

            var look = new ButtonLook(15, 3);
            Draw(new SkUiLayout { Look = look, Children = { button } });
            Assert.Equal(radius, look.Drawn.Radius);
        }
        finally
        {
            Application.Current = previous;
        }
    }

    private static void SetCorners(SkUiLabel label, Corners corners, double radius)
    {
        if (corners == Corners.Radii)
            label.CornerRadii = new CornerRadius(radius);
        else
            label.CornerRadius = (int)radius;
    }

    /// <summary>Its look defaults depend on state its constructor body, or the app, sets after the base constructor ran.</summary>
    private sealed class Pill : SkUiButton
    {
        private readonly double _border;
        public Pill() => _border = 11;
        protected override double DefaultCornerRadius => Math.Max(0, HeightRequest / 2);
        protected override double DefaultBorderWidth => _border;
    }

    private sealed class CorePill : SkUiCoreButton
    {
        private readonly double _border;
        public CorePill() => _border = 11;
        protected override double DefaultCornerRadius => 20;
        protected override double DefaultBorderWidth => _border;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DefaultsFromASubclassesOwnStateAreDrawn(bool core)
    {
        // Under the app's look: the one the base constructor took the defaults from.
        var previous = SkUiLook.Current;
        var look = new ButtonLook(4, 1);
        try
        {
            SkUiLook.Current = look;
            Draw(new SkUiLayout { Children = { core ? new SkUiCoreHost().SetContent(new CorePill().SetText("Go")) : new Pill { Text = "Go", HeightRequest = 40 } } });
            Assert.Equal((20, 11), look.Drawn);
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClearedBorderWidthFollowsTheLookAndCanBeSetAgain(bool clearAgain)
    {
        // Set and cleared, the store keeps the first look's default, 1: setting 1 again raises no change. One renderer: a
        // missing repaint shows.
        var second = new ButtonLook(15, 3);
        var button = new SkUiButton { Text = "Go" };
        var root = new SkUiLayout { Look = new ButtonLook(4, 1), Children = { button } };
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        using var renderer = new SkUiFrameRenderer(root, _ => { }, () => { }, () => { });
        Frame();
        button.BorderWidth = 8;
        button.ClearValue(SkUiLabel.BorderWidthProperty);
        root.Look = second;
        Frame();
        Assert.Equal(3, second.Drawn.Border);

        if (clearAgain)
        {
            button.BorderWidth = 8;
            Frame();
            Assert.Equal(8, second.Drawn.Border);
            button.ClearValue(SkUiLabel.BorderWidthProperty);
            Frame();
            Assert.Equal(3, second.Drawn.Border);
        }

        foreach (var width in new[] { 1, 3, 1, 5 })
        {
            button.BorderWidth = width;
            Frame();
            Assert.Equal(width, second.Drawn.Border);
        }

        // Set to the kept default and cleared: no change is raised either, so the next repaint shows it.
        button.BorderWidth = 1;
        Frame();
        button.ClearValue(SkUiLabel.BorderWidthProperty);
        button.InvalidatePaint();
        Frame();
        Assert.Equal(3, second.Drawn.Border);
        button.BorderWidth = 5;

        // A weaker set does not show.
        button.Style = new Style(typeof(SkUiButton)) { Setters = { new Setter { Property = SkUiLabel.BorderWidthProperty, Value = 7d } } };
        Frame();
        Assert.Equal(5, second.Drawn.Border);

        void Frame()
        {
            SkUiTestHelpers.Arrange(root, 100, 100);
            renderer.PresentFrame();
            renderer.Render(canvas, bitmap.Info);
        }
    }

    [Fact]
    public void ABorderWidthEqualToTheFirstLooksClearedUnderTheNextIsTheNextLooks()
    {
        var second = new ButtonLook(15, 3);
        var button = new SkUiButton { Text = "Go" };
        var root = new SkUiLayout { Look = new ButtonLook(4, 1), Children = { button } };
        Draw(root);
        button.BorderWidth = 1;
        root.Look = second;
        Draw(root);
        Assert.Equal(1, second.Drawn.Border);
        button.ClearValue(SkUiLabel.BorderWidthProperty);
        Draw(root);
        Assert.Equal(3, second.Drawn.Border);
    }

    /// <summary>A label (drawn by its own chrome, not the button painter) with the look's button border.</summary>
    private sealed class BorderedLabel : SkUiLabel
    {
        protected override double DefaultBorderWidth => SkUiLook.Current.DefaultButtonBorderWidth;
        protected override Color DefaultBorderColor => Colors.Red;
    }

    [Fact]
    public void ALabelsChromeDrawsTheBorderWidthInEffect()
    {
        // Filled black: the border takes opaque pixels of its own color from the fill.
        var label = new BorderedLabel { Background = Brush.Black, WidthRequest = 60, HeightRequest = 60 };
        var root = new SkUiLayout { Look = new ButtonLook(4, 1), Children = { label } };
        Draw(root);
        label.BorderWidth = 8;
        label.ClearValue(SkUiLabel.BorderWidthProperty);
        root.Look = new ButtonLook(4, 6);
        var looks = RedPixels(root);
        label.BorderWidth = 1;
        var silent = RedPixels(root);
        label.BorderWidth = 2;
        label.BorderWidth = 1;
        Assert.InRange(silent, 1, looks / 2);
        Assert.Equal(RedPixels(root), silent);
    }

    private static int RedPixels(SkUiView view)
    {
        using var bitmap = new SKBitmap(100, 100);
        Draw(view, bitmap);
        return bitmap.Pixels.Count(pixel => pixel is { Red: > 128, Alpha: > 128 });
    }

    [Fact]
    public void ADefaultDashArrayFilledInPlaceIsDrawn()
    {
        var border = new SkUiBorder { Stroke = Brush.Red, StrokeThickness = 4 };
        var line = new SkUiLine { X2 = 100, Y1 = 50, Y2 = 50, Stroke = Brush.Red, StrokeThickness = 4 };
        foreach (var (view, dashes) in new (SkUiView, Func<DoubleCollection>)[] { (border, () => border.StrokeDashArray), (line, () => line.StrokeDashArray) })
        {
            var solid = Draw(view);
            var invalidated = 0;
            view.PaintInvalidated += (_, _) => invalidated++;
            dashes().Add(2);
            dashes().Add(2);
            Assert.NotEqual(0, invalidated);
            Assert.True(Draw(view) < solid * 0.8, view.GetType().Name);
        }
    }

    [Fact]
    public void DefaultGridDefinitionsFilledInPlaceLayOut()
    {
        var child = new SkUiBox();
        Grid.SetRow(child, 1);
        Grid.SetColumn(child, 1);
        var grid = new SkUiGrid { Children = { child } };
        SkUiTestHelpers.Arrange(grid, 100, 100);
        Assert.Equal(new Rect(0, 0, 100, 100), child.Frame);

        grid.RowDefinitions.Add(new RowDefinition(20));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(30));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        SkUiTestHelpers.Arrange(grid, 100, 100);
        Assert.Equal(new Rect(30, 20, 70, 80), child.Frame);

        grid.RowDefinitions[0].Height = 40;
        SkUiTestHelpers.Arrange(grid, 100, 100);
        Assert.Equal(new Rect(30, 40, 70, 60), child.Frame);
    }

    [Fact]
    public void DefaultSwipeItemsFilledInPlaceBelongToTheView()
    {
        var swipe = new SkUiSwipeView { Content = new SkUiBox(), BindingContext = "first" };
        Assert.DoesNotContain(swipe.LogicalChildrenForTests(), child => child is SwipeItems);

        var item = new SwipeItem { Text = "Delete" };
        swipe.RightItems.Add(item);
        Assert.Same(swipe, swipe.RightItems.Parent);
        Assert.Equal("first", item.BindingContext);
        swipe.BindingContext = "second";
        Assert.Equal("second", item.BindingContext);
        Assert.Single(swipe.LogicalChildrenForTests().OfType<SwipeItems>());

        var replaced = swipe.RightItems;
        swipe.RightItems = [new SwipeItem { Text = "Archive" }];
        Assert.Null(replaced.Parent);
        Assert.Same(swipe, swipe.RightItems.Parent);
    }

    /// <summary>Lays <paramref name="view"/> out at 100 x 100 and draws it; returns how many pixels it painted.</summary>
    private static int Draw(SkUiView view)
    {
        using var bitmap = new SKBitmap(100, 100);
        Draw(view, bitmap);
        return bitmap.Pixels.Count(pixel => pixel.Alpha > 128);
    }

    private static void Draw(SkUiView view, SKBitmap bitmap)
    {
        SkUiTestHelpers.Arrange(view, 100, 100);
        using var canvas = new SKCanvas(bitmap);
        using var renderer = new SkUiFrameRenderer(view, _ => { }, () => { }, () => { });
        renderer.PresentFrame();
        renderer.Render(canvas, bitmap.Info);
    }

    private sealed class ButtonLook(double radius, double border) : DefaultSkUiLook
    {
        public (double Radius, float Border) Drawn { get; private set; }
        public override double DefaultButtonCornerRadius => radius;
        public override double DefaultButtonBorderWidth => border;
        protected override void DrawButtonCore(SKCanvas canvas, SkUiButtonPaint button) => Drawn = (button.CornerRadii.TopLeft, button.BorderWidth);
    }
}

file static class LogicalChildren
{
    public static IEnumerable<Element> LogicalChildrenForTests(this Element element) => ((IElementController)element).LogicalChildren;
}
