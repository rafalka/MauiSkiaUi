using MauiSkiaUiDemo;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The demo's component pages with another look than the default one, which is process-wide state.</summary>
[Collection(GlobalStateCollection.Name)]
public sealed class ComponentDemoLookTests : IDisposable
{
    private readonly SkUiLook _look = SkUiLook.Current;
    private readonly IDisposable _dispatcher = SkUiTestHelpers.UseTestDispatcher();

    public void Dispose()
    {
        SkUiLook.Current = _look;
        _dispatcher.Dispose();
    }

    [Fact]
    public void AControlThinnerThanTheShortestHeightKeepsItsNaturalHeight()
    {
        SkUiLook.Current = new WindowsSkUiLook();
        var page = new ProgressBarDemoPage();
        page.SizeToControl();
        var slider = ComponentDemoTests.Editor<SkUiSlider>(page, nameof(View.HeightRequest));
        Assert.Equal(3, slider.Value);
        Assert.True(slider.Minimum <= 3 && slider.Maximum >= 3, $"range {slider.Minimum} to {slider.Maximum}");
    }
}
