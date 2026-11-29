using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A Core minimum size set by the app, also 0, replaces a control's default one: the look's minimum height of buttons, text
/// fields and pickers, and Windows' minimum width of radio buttons. It does on the first set even when the value stays (0 → 0
/// on a control already measured), and an invalid value that throws leaves the default in place.
/// </summary>
public class ExplicitMinimumSizeTests
{
    private const string Family = SkUiTestHelpers.BundledFontFamily;

    /// <summary>Small text, so the control's default minimum height is what gives its height.</summary>
    public static TheoryData<string> HeightControls => ["button", "entry", "picker"];

    private static SkUiCoreNode Make(string control) => control switch
    {
        "button" => new SkUiCoreButton().SetText("Save").SetFontFamily(Family).SetFontSize(4).SetPadding(new Thickness(1)),
        "entry" => new SkUiCoreEntry().SetText("Save").SetFontFamily(Family).SetFontSize(4),
        _ => new SkUiCorePicker().SetFontFamily(Family).SetFontSize(4),
    };

    private static Size Measured(SkUiCoreNode node)
    {
        node.Measure(300, double.PositiveInfinity);
        return node.DesiredSize;
    }

    [Theory]
    [MemberData(nameof(HeightControls))]
    public void AMinimumHeightOfZeroReplacesTheDefaultAlsoAfterAMeasure(string control)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var byDefault = Measured(Make(control)).Height;
        var setFirst = Make(control).SetMinimumHeight(0);
        var explicitHeight = Measured(setFirst).Height;
        Assert.True(explicitHeight < byDefault, $"{explicitHeight} < {byDefault}");

        // Measured with the default, then set to the value it already has: measures again without the default.
        var measuredFirst = Make(control);
        Assert.Equal(byDefault, Measured(measuredFirst).Height, 3);
        measuredFirst.SetMinimumHeight(0);
        Assert.Equal(explicitHeight, Measured(measuredFirst).Height, 3);

        // The property takes the same path.
        var viaProperty = Make(control);
        Measured(viaProperty);
        viaProperty.MinimumHeight = 0;
        Assert.Equal(explicitHeight, Measured(viaProperty).Height, 3);
    }

    [Theory]
    [MemberData(nameof(HeightControls))]
    public void AnInvalidMinimumHeightKeepsTheDefault(string control)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var byDefault = Measured(Make(control)).Height;
        var rejected = Make(control);
        Assert.Throws<ArgumentOutOfRangeException>(() => rejected.SetMinimumHeight(double.NaN));
        Assert.Equal(byDefault, Measured(rejected).Height, 3);
    }

    [Fact]
    public void AMinimumWidthOfZeroReplacesTheLooksAlsoAfterAMeasure()
    {
        SkUiCoreRadioButton Make()
        {
            var radio = new SkUiCoreRadioButton();
            radio.SetLook(new WindowsSkUiLook()); // the look with a minimum width (120)
            return radio;
        }

        var byDefault = Measured(Make()).Width;
        var setFirst = Make();
        setFirst.SetMinimumWidth(0);
        var explicitWidth = Measured(setFirst).Width;
        Assert.True(explicitWidth < byDefault, $"{explicitWidth} < {byDefault}");

        var measuredFirst = Make();
        Assert.Equal(byDefault, Measured(measuredFirst).Width, 3);
        measuredFirst.SetMinimumWidth(0);
        Assert.Equal(explicitWidth, Measured(measuredFirst).Width, 3);

        var rejected = Make();
        Assert.Throws<ArgumentOutOfRangeException>(() => rejected.SetMinimumWidth(-1));
        Assert.Equal(byDefault, Measured(rejected).Width, 3);
    }
}
