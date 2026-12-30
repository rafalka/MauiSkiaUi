using System.Collections.ObjectModel;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

[Collection(GlobalStateCollection.Name)] // the app's color scheme
public sealed class SparklineTests
{
    private const int Width = 100;
    private const int Height = 40;

    private static SkUiSparkline Sparkline(params double[] values) => new SkUiSparkline { HeightRequest = Height, Color = Colors.Red, StrokeWidth = 2 }.SetValues(values);

    private static SkUiTestSurface Show(SkUiView view)
    {
        var surface = new SkUiTestSurface(new SkUiContentView { Content = view }, Width, Height);
        surface.Frame();
        return surface;
    }

    /// <summary>The highest and lowest pixel of the color in a column; <c>null</c>: none.</summary>
    private static (int Top, int Bottom)? Column(SkUiTestSurface surface, int x, SKColor? color = null)
    {
        var wanted = color ?? SKColors.Red;
        var rows = Enumerable.Range(0, Height).Where(y => surface.Bitmap.GetPixel(x, y) is var pixel && pixel.Alpha > 100 // the edges of a line are half covered
            && Math.Abs(pixel.Red - wanted.Red) + Math.Abs(pixel.Green - wanted.Green) + Math.Abs(pixel.Blue - wanted.Blue) < 12).ToArray();
        return rows.Length == 0 ? null : (rows[0], rows[^1]);
    }

    [Fact]
    public void ALineGoesFromTheLowestToTheHighestValue()
    {
        using var surface = Show(Sparkline(100, 101, 100));
        Assert.InRange(Column(surface, 3)!.Value.Bottom, Height - 5, Height - 1);
        Assert.InRange(Column(surface, Width / 2)!.Value.Top, 0, 2);
        Assert.InRange(Column(surface, Width - 4)!.Value.Bottom, Height - 5, Height - 1);
    }

    [Fact]
    public void BarsAndAreasStartFromZero()
    {
        using (var surface = Show(Sparkline(100, 50).SetKind(SkUiSparklineKind.Bar)))
        {
            Assert.InRange(Column(surface, 25)!.Value.Top, 0, 1);
            Assert.InRange(Column(surface, 75)!.Value.Top, Height / 2 - 1, Height / 2 + 1);
            Assert.Equal(Height - 1, Column(surface, 75)!.Value.Bottom);
            Assert.Null(Column(surface, 50)); // between them
        }
        using (var surface = Show(Sparkline(100, 50).SetKind(SkUiSparklineKind.Area)))
            Assert.InRange(Column(surface, Width - 3)!.Value.Top, Height / 2 - 3, Height / 2 + 1);
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void TheLastPointHasItsDotWhereTheValuesEnd(FlowDirection direction)
    {
        var sparkline = Sparkline(1, 1, 1).SetShowsLastPoint(true);
        sparkline.FlowDirection = direction;
        using var surface = Show(sparkline);
        int Thickness(int x) => Column(surface, direction == FlowDirection.LeftToRight ? x : Width - 1 - x) is { } column ? column.Bottom - column.Top + 1 : 0;
        Assert.InRange(Thickness(Width / 2), 1, 3); // the same value everywhere: a line in the middle
        Assert.InRange(Thickness(Width - 4), 6, 8);
        Assert.InRange(Thickness(6), 1, 3);

        sparkline.ShowsLastPoint = false;
        surface.Frame();
        Assert.InRange(Thickness(Width - 4), 1, 3);
    }

    [Theory]
    [InlineData(4, 16)]
    [InlineData(6, 12)]
    [InlineData(20, 12)]
    public void AWideLineWithADotStaysVisibleInALittleSpace(double strokeWidth, double height)
    {
        var sparkline = Sparkline(1, 1, 1).SetStrokeWidth(strokeWidth).SetShowsLastPoint(true);
        sparkline.HeightRequest = height;
        using var surface = Show(sparkline);
        Assert.NotNull(Column(surface, Width / 2));
        Assert.NotNull(Column(surface, Width - 4));
    }

    [Theory]
    [InlineData(12, false)]
    [InlineData(12, true)]
    [InlineData(30, false)]
    [InlineData(30, true)]
    public void AWideLineStaysInsideTheSparkline(double strokeWidth, bool showsLastPoint)
    {
        const int height = 20;
        var core = new SkUiCoreSparkline().SetValues([1, 2, 1]).SetColor(Colors.Red).SetStrokeWidth(strokeWidth).SetShowsLastPoint(showsLastPoint);
        core.SetHeight(height); // a node does not clip, so what is outside shows
        core.SetMargin(new Thickness(0, 10));
        using var surface = Show(new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(core)));
        var columns = Enumerable.Range(0, Width).Select(x => Column(surface, x)).OfType<(int Top, int Bottom)>().ToArray();
        Assert.InRange(columns.Min(column => column.Top), 10, 11);
        Assert.InRange(columns.Max(column => column.Bottom), 10 + height - 2, 10 + height - 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADotBetweenTwoGapsIsWholeAtTheEdge(bool showsLastPoint)
    {
        int Pixels(params double[] values)
        {
            using var surface = Show(Sparkline(values).SetShowsLastPoint(showsLastPoint));
            return Enumerable.Range(0, Width * Height).Count(index => surface.Bitmap.GetPixel(index % Width, index / Width).Alpha > 100);
        }
        var whole = Pixels(5); // a single value is in the middle
        Assert.True(whole > 0);
        // A dot on a fraction of a pixel covers a few more; one cut off at an edge misses a third or more.
        Assert.InRange(Pixels(9, double.NaN, double.NaN), 0.9 * whole, 1.1 * whole);
        Assert.InRange(Pixels(9, double.NaN, 1, double.NaN), 1.8 * whole, 2.2 * whole); // at the top and the bottom
    }

    [Fact]
    public void ValuesWithNothingToDrawDrawNothing()
    {
        foreach (var values in new double[][] { [], [double.NaN], [double.NaN, double.PositiveInfinity] })
            foreach (var kind in Enum.GetValues<SkUiSparklineKind>())
            {
                using var surface = Show(Sparkline(values).SetKind(kind));
                Assert.DoesNotContain(Enumerable.Range(0, Width), x => Column(surface, x) is not null);
            }
        using var one = Show(Sparkline(5)); // no line to draw: a dot
        Assert.NotNull(Column(one, Width / 2));
    }

    [Fact]
    public void ChangesAreFollowedWithoutLayout()
    {
        var values = new ObservableCollection<double> { 1, 1 };
        var sparkline = new SkUiSparkline { HeightRequest = Height, Color = Colors.Red }.SetValues(values);
        using var surface = Show(sparkline);
        Assert.InRange(Column(surface, 5)!.Value.Top, Height / 2 - 3, Height / 2 + 3);
        var recorded = surface.RecordedPictures;
        var layouts = 0;
        sparkline.CoreSparkline.MeasureInvalidated += (_, _) => layouts++;

        for (var value = 2; value < 20; value++)
            values.Add(value);
        Assert.Equal(0, layouts);
        surface.Frame();
        Assert.Equal(recorded + 1, surface.RecordedPictures);
        Assert.InRange(Column(surface, 3)!.Value.Bottom, Height - 5, Height - 1);

        double[] plain = [1, 2];
        sparkline.Values = plain;
        surface.Frame();
        (plain[0], plain[1]) = (2, 1);
        sparkline.RefreshData();
        surface.Frame();
        Assert.InRange(Column(surface, 3)!.Value.Top, 0, 4);
    }

    [Fact]
    public void ItsColorFollowsTheScheme()
    {
        var sparkline = Sparkline(1, 1).SetColor(null);
        sparkline.ColorScheme = new LightSkUiColorScheme();
        using var surface = Show(sparkline);
        Assert.NotNull(Column(surface, Width / 2, new SKColor(0x25, 0x7D, 0xE0)));
        sparkline.ColorScheme = new DarkSkUiColorScheme();
        surface.Frame();
        Assert.NotNull(Column(surface, Width / 2, new SKColor(0x33, 0x8C, 0xED)));
    }

    [Fact]
    public void ItIsReadOnlyWithADescription()
    {
        var sparkline = Sparkline(1, 2);
        var core = new SkUiCoreSparkline().SetValues([1, 2]);
        var root = new SkUiVerticalStackLayout { sparkline, new SkUiCoreHost().SetContent(core) };
        using var surface = new SkUiTestSurface(root, Width, 2 * Height);
        surface.Frame();
        Assert.Empty(SkUiSemanticsTree.Build(root).Flatten());

        SemanticProperties.SetDescription(sparkline, "Rising");
        core.SetSemanticDescription("Falling");
        Assert.Equal(["Rising", "Falling"], SkUiSemanticsTree.Build(root).Flatten().Select(node => node.Label));
    }

    [Fact]
    public void ItsSizeIsTheParentsWidthAndItsOwnHeight()
    {
        var core = new SkUiCoreSparkline();
        Assert.Equal(new Size(80, 32), core.Measure(80, double.PositiveInfinity));
        Assert.Equal(new Size(100, 20), core.Measure(double.PositiveInfinity, 20));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetStrokeWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiSparkline().SetStrokeWidth(0));
    }
}
