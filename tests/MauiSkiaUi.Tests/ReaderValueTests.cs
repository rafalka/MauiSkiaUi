using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Which value of an adjustable element is new to the screen reader that is on it (Android reports only those).</summary>
public class ReaderValueTests
{
    private static SkUiSemanticsOwner Owner(SkUiView root)
    {
        SkUiTestHelpers.Arrange(root, 300, 200);
        var owner = new SkUiSemanticsOwner(root);
        owner.Changed += (_, _) => { };
        return owner;
    }

    private static int SliderId(SkUiSemanticsOwner owner) => Assert.Single(owner.Tree.Flatten(), node => node.Role == SkUiSemanticsRole.Slider).Id;

    [Fact]
    public void ANewValueIsTakenOnce()
    {
        var slider = new SkUiSlider { Value = 0.25 };
        Check(slider, value => slider.Value = value);
    }

    [Fact]
    public void ANewValueOfACoreSliderIsTakenOnce()
    {
        var slider = new SkUiCoreSlider().SetValue(0.25);
        Check(new SkUiCoreHost().SetContent(slider), value => slider.SetValue(value));
    }

    private static void Check(SkUiView root, Action<double> setValue)
    {
        var owner = Owner(root);
        var id = SliderId(owner);
        owner.RememberValue(id);
        Assert.Null(owner.TakeNewValue(id, adjusted: true)); // read as the reader came to it

        setValue(0.5);
        owner.Invalidate();
        Assert.Equal(0.5, owner.TakeNewValue(id, adjusted: false)?.Range?.Value);
        Assert.Null(owner.TakeNewValue(id, adjusted: false));
    }

    [Fact]
    public void AValueTheReaderNeverReadIsNotNew()
    {
        var first = new SkUiSlider { Value = 0.25 };
        var second = new SkUiSlider { Value = 0.75 };
        var owner = Owner(new SkUiVerticalStackLayout { Children = { first, second } });
        owner.RememberValue(owner.Tree.Find(first)!.Id);

        Assert.Null(owner.TakeNewValue(owner.Tree.Find(second)!.Id, adjusted: true));
    }

    [Fact]
    public void AValueThatChangesOftenIsNewOnlyAfterTheReadersOwnStep()
    {
        var slider = new SkUiSlider { Value = 0.25 };
        SkUiAccessibility.SetUpdatesFrequently(slider, true);
        var owner = Owner(slider);
        var id = SliderId(owner);
        owner.RememberValue(id);

        slider.Value = 0.3;
        owner.Invalidate();
        Assert.Null(owner.TakeNewValue(id, adjusted: false));
        slider.Value = 0.4;
        owner.Invalidate();
        Assert.NotNull(owner.TakeNewValue(id, adjusted: true));
    }

    [Fact]
    public void ALiveRegionReadsItsOwnChanges()
    {
        var slider = new SkUiSlider { Value = 0.25 };
        SkUiAccessibility.SetLiveRegion(slider, SkUiLiveRegion.Polite);
        var owner = Owner(slider);
        var id = SliderId(owner);
        owner.RememberValue(id);

        slider.Value = 0.5;
        owner.Invalidate();
        Assert.Null(owner.TakeNewValue(id, adjusted: true));
    }

    [Fact]
    public void OtherElementsHaveNoNewValue()
    {
        var bar = new SkUiProgressBar { Progress = 0.2 };
        var owner = Owner(bar);
        var id = Assert.Single(owner.Tree.Flatten()).Id;
        owner.RememberValue(id);

        bar.Progress = 0.6;
        owner.Invalidate();
        Assert.Null(owner.TakeNewValue(id, adjusted: true));
    }
}
