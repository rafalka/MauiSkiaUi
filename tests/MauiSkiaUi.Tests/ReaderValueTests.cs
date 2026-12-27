using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Which value of an adjustable element is new to the screen reader that is on it (Android reports only those).</summary>
public class ReaderValueTests
{
    private const long Now = 10_000;

    private static SkUiSemanticsOwner Owner(SkUiView root)
    {
        SkUiTestHelpers.Arrange(root, 300, 200);
        var owner = new SkUiSemanticsOwner(root);
        owner.Changed += (_, _) => { };
        return owner;
    }

    private static int SliderId(SkUiSemanticsOwner owner) => Assert.Single(owner.Tree.Flatten(), node => node.Role == SkUiSemanticsRole.Slider).Id;

    /// <summary>Takes the new value right after a step of the reader, or long after the last one.</summary>
    private static SkUiSemanticsNode? Take(SkUiSemanticsOwner owner, int id, bool stepped)
    {
        if (stepped)
            owner.NoteStep(id, Now);
        return owner.TakeNewValue(id, stepped ? Now : Now + SkUiSemanticsOwner.StepMs);
    }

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
        Assert.Null(Take(owner, id, stepped: true)); // read as the reader came to it

        setValue(0.5);
        owner.Invalidate();
        Assert.Equal(0.5, Take(owner, id, stepped: false)?.Range?.Value);
        Assert.Null(Take(owner, id, stepped: false));
    }

    [Fact]
    public void AValueTheReaderNeverReadIsNotNew()
    {
        var first = new SkUiSlider { Value = 0.25 };
        var second = new SkUiSlider { Value = 0.75 };
        var owner = Owner(new SkUiVerticalStackLayout { Children = { first, second } });
        owner.RememberValue(owner.Tree.Find(first)!.Id);

        Assert.Null(Take(owner, owner.Tree.Find(second)!.Id, stepped: true));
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
        Assert.Null(Take(owner, id, stepped: false));
        slider.Value = 0.4;
        owner.Invalidate();
        Assert.NotNull(Take(owner, id, stepped: true));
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
        Assert.Null(Take(owner, id, stepped: true));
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
        Assert.Null(Take(owner, id, stepped: true));
    }

    [Fact]
    public void AStepTooSmallForThePercentageIsNew()
    {
        var slider = new SkUiSlider { Maximum = 1000, Value = 500 };
        CheckSmallStep(slider, value => slider.Value = value);
    }

    [Fact]
    public void AStepOfACoreSliderTooSmallForThePercentageIsNew()
    {
        var slider = new SkUiCoreSlider().SetMaximum(1000).SetValue(500);
        CheckSmallStep(new SkUiCoreHost().SetContent(slider), value => slider.SetValue(value));
    }

    private static void CheckSmallStep(SkUiView root, Action<double> setValue)
    {
        var owner = Owner(root);
        var id = SliderId(owner);
        owner.RememberValue(id);

        setValue(501);
        owner.Invalidate();
        Assert.Equal(501, Take(owner, id, stepped: true)?.Range?.Value);
        setValue(502); // the app's own change: the same percentage is not read again
        owner.Invalidate();
        Assert.Null(Take(owner, id, stepped: false));
    }

    [Fact]
    public void AStepCountsForItsOwnElementOnly()
    {
        var first = new SkUiSlider { Value = 0.25 };
        var second = new SkUiSlider { Value = 0.25 };
        SkUiAccessibility.SetUpdatesFrequently(second, true);
        var owner = Owner(new SkUiVerticalStackLayout { Children = { first, second } });
        owner.NoteStep(owner.Tree.Find(first)!.Id, Now);
        var id = owner.Tree.Find(second)!.Id;
        owner.RememberValue(id); // the reader went on before the first one's change was reported

        second.Value = 0.5;
        owner.Invalidate();
        Assert.Null(owner.TakeNewValue(id, Now + 1));
    }

    [Fact]
    public void OneStepHasOneNewValue()
    {
        var slider = new SkUiSlider { Value = 0.25 };
        SkUiAccessibility.SetUpdatesFrequently(slider, true);
        var owner = Owner(slider);
        var id = SliderId(owner);
        owner.RememberValue(id);
        owner.NoteStep(id, Now);

        slider.Value = 0.3;
        owner.Invalidate();
        Assert.NotNull(owner.TakeNewValue(id, Now + 1));
        slider.Value = 0.4;
        owner.Invalidate();
        Assert.Null(owner.TakeNewValue(id, Now + 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASplitterWithoutAnEndReadsItsSize(bool core)
    {
        SkUiView root = core
            ? new SkUiCoreHost().SetContent(new SkUiCoreGrid()
                .SetColumnDefinitions([new(new SkUiCoreGridLength(100)), new(SkUiCoreGridLength.Star)])
                .Add(new SkUiCoreGridSplitter().SetResizeDirection(SkUiGridResizeDirection.Columns).SetResizeBehavior(SkUiGridResizeBehavior.CurrentOnly), 0, 0))
            : new SkUiGrid
            {
                ColumnDefinitions = [new(new GridLength(100)), new(GridLength.Star)],
                Children = { new SkUiGridSplitter { ResizeDirection = SkUiGridResizeDirection.Columns, ResizeBehavior = SkUiGridResizeBehavior.CurrentOnly } }
            };
        var owner = Owner(root);
        var id = SliderId(owner);
        Assert.Equal("100", owner.Tree.Find(id)!.DisplayValue);
        owner.RememberValue(id);

        for (var size = 110; size <= 160; size += 10)
        {
            Assert.True(owner.Perform(id, SkUiSemanticsActions.Increment));
            SkUiTestHelpers.Arrange(root, 300, 200);
            owner.Invalidate();
            Assert.Equal(size.ToString(System.Globalization.CultureInfo.CurrentCulture), Take(owner, id, stepped: true)?.DisplayValue);
        }
    }
}
