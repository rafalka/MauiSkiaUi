using System.Collections.ObjectModel;
using System.Globalization;
using MauiSkiaUi.Charts;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

[Collection(RuntimeXamlCollection.Name)]
public sealed class DonutChartTests : IDisposable
{
    private const int Size = 100;

    private sealed record Part(string Name, double Count, Color? Color = null);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public DonutChartTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static SkUiDonutChart Donut(params Part[] parts) =>
        new SkUiDonutChart().SetItemsSource(parts).SetSliceValue(item => ((Part)item).Count).SetSliceColor(item => ((Part)item).Color);

    private static SkUiTestSurface Show(SkUiView view, int width = Size, int height = Size)
    {
        var surface = new SkUiTestSurface(new SkUiContentView { Content = view }, width, height);
        surface.Frame();
        return surface;
    }

    /// <summary>The pixel at an angle (clockwise from 3 o'clock) and a part of the radius.</summary>
    private static SKColor At(SkUiTestSurface surface, double angle, double radius)
    {
        var (width, height) = (surface.Bitmap.Width, surface.Bitmap.Height);
        var (sin, cos) = Math.SinCos(angle * Math.PI / 180);
        radius *= Math.Min(width, height) / 2d;
        return surface.Bitmap.GetPixel((int)(width / 2d + cos * radius), (int)(height / 2d + sin * radius));
    }

    private static SKColor Sk(Color color) => new((byte)(color.Red * 255), (byte)(color.Green * 255), (byte)(color.Blue * 255), (byte)(color.Alpha * 255));

    [Fact]
    public void SlicesAreTheirPartsOfTheWholeFromTheTopOn()
    {
        using var surface = Show(Donut(new("A", 1, Colors.Red), new("none", 0, Colors.Black), new("B", 2, Colors.Lime), new("C", 1, Colors.Blue)), 160);
        foreach (var (angle, color) in new[] { (-80, SKColors.Red), (-10, SKColors.Red), (10, SKColors.Lime), (170, SKColors.Lime), (190, SKColors.Blue), (260, SKColors.Blue) })
        {
            Assert.Equal(color, At(surface, angle, 0.9));
            Assert.Equal(color, At(surface, angle, 0.65));
            Assert.Equal(0, At(surface, angle, 0.5).Alpha); // the hole
        }
        Assert.NotEqual(255, At(surface, 0, 0.8).Alpha); // the gap
        Assert.DoesNotContain(SKColors.Black, Enumerable.Range(0, 360).Select(angle => At(surface, angle, 0.8)));
    }

    [Fact]
    public void TheHoleAndTheStartCanBeSet()
    {
        var donut = Donut(new("A", 1, Colors.Red), new("B", 3, Colors.Lime)).SetInnerRadius(0).SetStartAngle(0);
        using var surface = Show(donut);
        Assert.Equal(SKColors.Red, At(surface, 45, 0.2));
        Assert.Equal(SKColors.Lime, At(surface, -45, 0.2));
        donut.InnerRadius = 0.9;
        donut.StartAngle = 360 + 90;
        surface.Frame();
        Assert.Equal(0, At(surface, 45, 0.85).Alpha);
        Assert.Equal(SKColors.Red, At(surface, 135, 0.95));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.6)]
    public void OneSliceIsAWholeRingAndNoneAFaintOne(double innerRadius)
    {
        var donut = Donut(new("A", 0, Colors.Lime), new("B", 3, Colors.Red)).SetInnerRadius(innerRadius);
        using var surface = Show(donut);
        Assert.All(Enumerable.Range(0, 72), step => Assert.Equal(SKColors.Red, At(surface, step * 5, 0.8)));

        donut.ItemsSource = new Part[] { new("A", 0), new("B", -3), new("C", double.NaN), new("D", double.PositiveInfinity) };
        donut.ChartStyle = SkUiChartStyle.Default with { GridLineColor = Colors.Silver };
        surface.Frame();
        Assert.All(Enumerable.Range(0, 72), step => Assert.Equal(Sk(Colors.Silver), At(surface, step * 5, 0.8)));
        donut.ItemsSource = null;
        surface.Frame();
        Assert.Equal(Sk(Colors.Silver), At(surface, 0, 0.8));
    }

    [Fact]
    public void ATinySliceCanBeSeenAndHugeValuesAreCompared()
    {
        using (var surface = Show(Donut(new("A", 1000, Colors.Lime), new("B", 3, Colors.Red)), 200, 200))
            Assert.Contains(Enumerable.Range(0, 200), x => surface.Bitmap.GetPixel(x, 10) is { Red: > 60, Green: < 200 });
        using (var surface = Show(Donut(new("A", double.MaxValue, Colors.Lime), new("B", double.MaxValue, Colors.Red))))
            Assert.Equal((SKColors.Lime, SKColors.Red), (At(surface, 0, 0.8), At(surface, 180, 0.8)));
    }

    [Fact]
    public void SlicesWithoutAColorHaveThoseOfTheStyle()
    {
        var donut = new SkUiDonutChart { ItemsSource = new[] { 1d, 1d }, ChartStyle = SkUiChartStyle.Default with { SeriesColors = [Colors.Red, Colors.Lime] } };
        using var surface = Show(donut);
        Assert.Equal((SKColors.Red, SKColors.Lime), (At(surface, 0, 0.8), At(surface, 180, 0.8)));
    }

    [Fact]
    public void ChangesOfTheCollectionAreFollowedAndOthersOnRefresh()
    {
        var values = new ObservableCollection<double> { 1 };
        var donut = new SkUiDonutChart { ItemsSource = values, ChartStyle = SkUiChartStyle.Default with { SeriesColors = [Colors.Red, Colors.Lime] } };
        using var surface = Show(donut);
        Assert.Equal(SKColors.Red, At(surface, 180, 0.8));
        values.Add(1);
        surface.Frame();
        Assert.Equal(SKColors.Lime, At(surface, 180, 0.8));

        var array = new[] { 1d, 1d };
        donut.ItemsSource = array;
        surface.Frame();
        array[1] = 0;
        donut.RefreshData();
        surface.Frame();
        Assert.Equal(SKColors.Red, At(surface, 180, 0.8));
    }

    [Fact]
    public void ItIsASquareAndAHundredByItself()
    {
        var donut = new SkUiCoreDonutChart();
        Assert.Equal(new Size(100, 100), donut.Measure(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal(new Size(40, 40), donut.Measure(300, 40));
        Assert.Equal(new Size(100, 100), ((IView)new SkUiDonutChart()).Measure(300, double.PositiveInfinity));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScreenReaderGetsTheNamesWithTheirValues(bool isCore)
    {
        Part[] parts = [new("Done", 3), new("Open", 1.5), new("Late", -2)];
        var core = new SkUiCoreDonutChart().SetSliceValue(item => ((Part)item).Count).SetItemsSource(parts);
        var donut = Donut(parts);
        var host = new SkUiCoreHost();
        host.SetContent(core);
        SkUiView view = isCore ? host : donut;
        SkUiTestHelpers.Arrange(view, Size, Size);
        Assert.Empty(SkUiSemanticsTree.Build(view).Flatten());

        core.SetSliceName(item => ((Part)item).Name);
        donut.NameBinding = new Binding(nameof(Part.Name));
        var node = Assert.Single(SkUiSemanticsTree.Build(view).Flatten());
        Assert.Equal((SkUiSemanticsRole.Image, "Done 3, Open 1.5, Late 0"), (node.Role, node.Label));

        core.SetSemanticDescription("States");
        SemanticProperties.SetDescription(donut, "States");
        Assert.Equal("States", Assert.Single(SkUiSemanticsTree.Build(view).Flatten()).Label);
    }

    [Fact]
    public void ADonutInXamlBindsItsItems()
    {
        var donut = new SkUiDonutChart();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(donut, """
            <charts:SkUiDonutChart xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                   xmlns:charts="clr-namespace:MauiSkiaUi.Charts;assembly=MauiSkiaUi.Charts" InnerRadius="0.5"
                                   ItemsSource="{Binding .}" ValueBinding="{Binding Count}" NameBinding="{Binding Name}" ColorBinding="{Binding Color}" />
            """);
        donut.BindingContext = new Part[] { new("A", 1, Colors.Red), new("B", 1, Colors.Lime) };
        using var surface = Show(donut);
        Assert.Equal((SKColors.Red, SKColors.Lime), (At(surface, 0, 0.8), At(surface, 180, 0.8)));
        Assert.Equal("A 1, B 1", Assert.Single(SkUiSemanticsTree.Build(surface.Root).Flatten()).Label);
    }

    [Fact]
    public void ATapOnItReachesTheApp()
    {
        var donut = Donut(new Part("A", 1));
        var taps = 0;
        donut.Tapped += (_, _) => taps++;
        using var surface = Show(donut);
        surface.Root.Touch(new(1, SkUiTouchAction.Pressed, new Point(50, 50), TimeSpan.Zero));
        surface.Root.Touch(new(1, SkUiTouchAction.Released, new Point(50, 50), TimeSpan.FromMilliseconds(20)));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void WrongValuesAreRefused()
    {
        var donut = new SkUiDonutChart();
        foreach (var bad in new[] { 1, -0.1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => donut.SetInnerRadius(bad));
            donut.InnerRadius = bad;
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => donut.SetStartAngle(double.NaN));
        Assert.Throws<ArgumentException>(() => donut.SetChartStyle(SkUiChartStyle.Default with { LabelFontSize = -1 }));
        Assert.Equal((0.6, -90), (donut.InnerRadius, donut.StartAngle));
    }
}
