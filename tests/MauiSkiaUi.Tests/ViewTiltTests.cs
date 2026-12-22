using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// MAUI's <c>RotationX</c> / <c>RotationY</c> on drawn views and Core nodes: a turn in perspective as MAUI's native views show it
/// (positive Y: the right edge goes away; positive X: the top edge), after the scale and the rotation, with taps mapped through
/// the same transform.
/// </summary>
public sealed class ViewTiltTests
{
    private const int Size = 200;
    private const int BoxSize = 100;

    private static SkUiBox Box() => new()
    {
        Color = Colors.Lime, WidthRequest = BoxSize, HeightRequest = BoxSize,
        HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
    };

    private static SKBitmap Draw(SkUiTestSurface surface) => surface.Frame();

    /// <summary>How many lime pixels the column <paramref name="x"/> (or the row, <paramref name="vertical"/> false) holds.</summary>
    private static int Lime(SKBitmap bitmap, int at, bool column)
    {
        var count = 0;
        for (var i = 0; i < Size; i++)
            if ((column ? bitmap.GetPixel(at, i) : bitmap.GetPixel(i, at)) == SKColors.Lime)
                count++;
        return count;
    }

    /// <summary>The first and last columns (or rows) holding lime pixels.</summary>
    private static (int First, int Last) Extent(SKBitmap bitmap, bool columns)
    {
        int first = -1, last = -1;
        for (var i = 0; i < Size; i++)
            if (Lime(bitmap, i, columns) > 0)
            {
                if (first < 0) first = i;
                last = i;
            }
        return (first, last);
    }

    [Fact]
    public void APositiveRotationYTurnsTheRightEdgeAway()
    {
        var box = Box();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = box }, Size, Size);
        var flat = Extent(Draw(surface), columns: true);
        Assert.Equal((50, 149), flat);

        box.RotationY = 40;
        var bitmap = Draw(surface);
        var (first, last) = Extent(bitmap, columns: true);
        Assert.True(last - first < BoxSize - 15, $"narrower when turned: {first}..{last}");
        Assert.True(Lime(bitmap, first + 2, column: true) > BoxSize, "the near (left) edge is taller");
        Assert.True(Lime(bitmap, last - 2, column: true) < BoxSize, "the far (right) edge is shorter");
    }

    [Fact]
    public void APositiveRotationXTurnsTheTopEdgeAway()
    {
        var box = Box();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = box }, Size, Size);
        box.RotationX = 40;
        var bitmap = Draw(surface);
        var (first, last) = Extent(bitmap, columns: false);
        Assert.True(last - first < BoxSize - 15, $"lower when turned: {first}..{last}");
        Assert.True(Lime(bitmap, first + 2, column: false) < BoxSize, "the far (top) edge is shorter");
        Assert.True(Lime(bitmap, last - 2, column: false) > BoxSize, "the near (bottom) edge is longer");
    }

    [Fact]
    public void ACoreNodeTurnsAsAView()
    {
        var view = Box();
        view.RotationX = -25;
        view.RotationY = 35;
        var node = new SkUiCoreBox().SetColor(Colors.Lime);
        node.SetWidth(BoxSize).SetHeight(BoxSize).SetHorizontalAlignment(LayoutAlignment.Center).SetVerticalAlignment(LayoutAlignment.Center)
            .SetRotationX(-25).SetRotationY(35);
        using var viewSurface = new SkUiTestSurface(new SkUiContentView { Content = view }, Size, Size);
        using var coreSurface = new SkUiTestSurface(new SkUiCoreHost().SetContent(node), Size, Size);
        var viewBitmap = Draw(viewSurface);
        var coreBitmap = Draw(coreSurface);
        for (var x = 0; x < Size; x += 5)
            Assert.Equal(Lime(viewBitmap, x, column: true), Lime(coreBitmap, x, column: true));
    }

    [Fact]
    public void TheTiltComesAfterTheRotationAndTheScale()
    {
        // MAUI turns a view about X and Y last: its rotated and scaled drawing is tilted as a whole.
        var props = SkUiRenderProps.Default;
        props.Width = props.Height = BoxSize;
        props.Rotation = 30;
        SkUiViewTransform.SetTilt(ref props, 0, 40);
        var expected = SKMatrix.CreateTranslation(50, 50)
            .PreConcat(SkUiRenderProps.Perspective(0, 40, SkUiViewTransform.CameraDistance))
            .PreConcat(SKMatrix.CreateRotationDegrees(30))
            .PreConcat(SKMatrix.CreateScale(0.5f, 0.5f))
            .PreConcat(SKMatrix.CreateTranslation(-50, -50));
        var actual = props.GetMatrix(0, 0, 0.5f, 0.5f);
        foreach (var point in new[] { new SKPoint(0, 0), new SKPoint(100, 0), new SKPoint(100, 100), new SKPoint(20, 70) })
        {
            var a = actual.MapPoint(point);
            var e = expected.MapPoint(point);
            Assert.True(SKPoint.Distance(a, e) < 0.01f, $"{point}: {a} instead of {e}");
        }
        Assert.Equal(actual, SkUiViewTransform.Matrix(BoxSize, BoxSize, 0.5, 0.5, 0, 0, 30, 0.5, 0.5, 0, 40));
    }

    [Fact]
    public void TapsLandWhereTheTurnedViewIsDrawn()
    {
        var box = Box();
        var taps = 0;
        box.Tapped += (_, _) => taps++;
        var root = new SkUiContentView { Content = box };
        using var surface = new SkUiTestSurface(root, Size, Size);
        box.RotationY = 60;
        var bitmap = Draw(surface);
        var (first, last) = Extent(bitmap, columns: true);
        Assert.True(last < 140, $"the far edge is drawn well inside the untilted box: {last}");

        // Inside the box's rectangle, right of where it is drawn: not the box.
        Assert.True(SkUiView.MapPoint(box, new Point(last + 5, Size / 2.0), out var outside));
        Assert.True(outside.X > BoxSize, $"{outside}");
        // Where it is drawn near its far edge: the box, near its right edge.
        Assert.True(SkUiView.MapPoint(box, new Point(last - 2, Size / 2.0), out var inside));
        Assert.InRange(inside.X, BoxSize - 10, BoxSize);
    }

    [Theory]
    [InlineData(nameof(IView.RotationX))]
    [InlineData(nameof(IView.RotationY))]
    public void ASurfaceRootsTiltIsDrawnNotAppliedToItsNativeView(string property)
    {
        // The compositor draws a root's transforms (GetRenderProps keeps them for the root); the handler maps these properties to a
        // frame instead of MAUI's native mapping, which would turn the native view a second time.
        Assert.Contains(property, SkUiView.SurfaceDrawnProperties);
        var root = new SkUiBox { RotationX = 10, RotationY = 20 };
        SkUiTestHelpers.Arrange(root, Size, Size);
        var props = SkUiRenderProps.Default;
        ((ISkUiRenderable)root).GetRenderProps(ref props);
        Assert.NotEqual(0, property == nameof(IView.RotationX) ? props.RotationX : props.RotationY);
    }

    [Fact]
    public void AChangeAsksForAFrameWithoutRecording()
    {
        var box = Box();
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = box }, Size, Size);
        Draw(surface);
        var recorded = surface.RecordedPictures;
        var requests = surface.RenderRequests;
        box.RotationY = 20;
        surface.Frame();
        Assert.True(surface.RenderRequests > requests);
        Assert.Equal(recorded, surface.RecordedPictures); // composite-time only

        var node = new SkUiCoreBox();
        var changed = new List<string?>();
        node.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        node.SetRotationX(10).SetRotationY(20).SetRotationY(20);
        Assert.Equal([nameof(SkUiCoreNode.RotationX), nameof(SkUiCoreNode.RotationY)], changed);
        Assert.Equal(10, node.RotationX);
        Assert.Equal(20, node.RotationY);
    }

    [Theory]
    [InlineData(40, 0)]
    [InlineData(0, 40)]
    [InlineData(40, 40)]
    [InlineData(-25, 35)]
    public void BothTurnsAreOneTurnInSpace(double rotationX, double rotationY)
    {
        // As MAUI's Android and iOS views: about Y first, then about X, seen from in front (X to the right, Y down, Z away).
        var props = SkUiRenderProps.Default;
        props.Width = props.Height = BoxSize;
        SkUiViewTransform.SetTilt(ref props, rotationX, rotationY);
        var matrix = props.GetMatrix(0, 0, 1, 1);
        var (sinX, cosX) = Math.SinCos(rotationX * Math.PI / 180);
        var (sinY, cosY) = Math.SinCos(rotationY * Math.PI / 180);
        const double eye = SkUiViewTransform.CameraDistance;
        foreach (var corner in new[] { new SKPoint(0, 0), new SKPoint(BoxSize, 0), new SKPoint(BoxSize, BoxSize), new SKPoint(0, BoxSize) })
        {
            double x = corner.X - BoxSize / 2, y = corner.Y - BoxSize / 2;
            // Positive Y: the right edge goes away.
            var (turnedX, away) = (x * cosY, x * sinY);
            // Positive X: the top edge goes away.
            (var turnedY, away) = (y * cosX + away * sinX, away * cosX - y * sinX);
            var scale = eye / (eye + away);
            var drawn = matrix.MapPoint(corner);
            Assert.Equal(BoxSize / 2 + turnedX * scale, drawn.X, 0.01);
            Assert.Equal(BoxSize / 2 + turnedY * scale, drawn.Y, 0.01);
        }
    }
}
