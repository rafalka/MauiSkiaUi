using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiWheelsView"/> on its own, without a popup: it chooses only through its host's callbacks (what is chosen, select,
/// item states), and chooses nothing while the host says nothing can be chosen.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class WheelsViewTests : IDisposable
{
    private static readonly string[] Hours = ["09", "10", "11"];
    private static readonly string[] Minutes = ["00", "15", "30", "45"];
    private static readonly SkUiPickerRowStyle Style = new(null, 16, FontAttributes.None, false, 0, null);

    private readonly TestUiContext _ui = TestUiContext.Install();

    public void Dispose() => _ui.Dispose();

    /// <summary>A host that keeps the choice and records each selection.</summary>
    private sealed class Host(params int[] chosen)
    {
        public int[] Chosen = chosen;
        public bool IsActive = true;
        public readonly List<int[]> Selections = [];

        public IReadOnlyList<int>? GetChosen() => IsActive ? Chosen : null;

        public void Select(int[] indices)
        {
            Selections.Add(indices);
            Chosen = indices;
        }
    }

    private static SkUiWheelsView Create(Host host, IReadOnlyList<bool>?[]? states = null) =>
        new([Hours, Minutes], [false, true], [-1, -1], host.Chosen, 5, Style, false, host.GetChosen, host.Select, states);

    private static SkUiKeyEvent Key(SkUiKey key) => new(key, SkUiKeyModifiers.None, false);

    private static List<SkUiSemanticsNode> Wheels(SkUiView view) =>
        [.. SkUiSemanticsTree.Build(view).Flatten().Where(node => node.Source is SkUiCarouselView)];

    [Fact]
    public void KeysChooseThroughTheHost()
    {
        var host = new Host(1, 2);
        var wheels = Create(host);
        SkUiTestHelpers.Arrange(wheels, 300, 300);

        Assert.True(wheels.OnKeyDown(Key(SkUiKey.Down)));
        Assert.Equal([2, 2], host.Selections[^1]);
        Assert.True(wheels.OnKeyDown(Key(SkUiKey.Right)));
        Assert.Equal(1, wheels.ActiveColumn);
        Assert.True(wheels.OnKeyDown(Key(SkUiKey.End)));
        Assert.Equal([2, 3], host.Selections[^1]);
        Assert.Equal(3, wheels.Wheel(1).Position);
    }

    private static readonly string[] Days = ["1", "24", "31"];
    private static readonly string[] Months = ["May", "September", "December"];
    private static readonly string[] Years = ["2025", "2026", "2027"];

    private static List<SkUiLabel> Labels(ISkUiRenderable node)
    {
        var labels = new List<SkUiLabel>();
        Collect(node);
        return labels;

        void Collect(ISkUiRenderable current)
        {
            if (current is SkUiLabel label)
                labels.Add(label);
            var children = new List<ISkUiRenderable>();
            current.GetRenderChildren(children);
            foreach (var child in children)
                Collect(child);
        }
    }

    /// <summary>The width of the label's text on one line, with its padding.</summary>
    private static double NaturalWidth(SkUiLabel label, SkUiLook? look = null) => ((IView)new SkUiLabel
    {
        Text = label.Text, FontFamily = label.FontFamily, FontSize = label.FontSize, FontAutoScalingEnabled = label.FontAutoScalingEnabled,
        CharacterSpacing = label.CharacterSpacing, Padding = label.Padding, Look = look
    }).Measure(double.PositiveInfinity, double.PositiveInfinity).Width;

    /// <summary>
    /// With a large font every day was "..." and the year "20...", while the month kept its text.
    /// </summary>
    [Theory]
    [InlineData(400, 1)] // room for all
    [InlineData(260, 1)] // the room beside the texts gives way
    [InlineData(170, 0.9)] // the texts get smaller, all by the same scale
    public void NarrowWheelsShowEveryColumnsTexts(double width, double largestScale)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var style = new SkUiPickerRowStyle(SkUiTestHelpers.BundledFontFamily, 20, FontAttributes.None, false, 0, null);
        var host = new Host(1, 1, 1);
        var wheels = new SkUiWheelsView([Days, Months, Years], [false, false, false], [-1, -1, -1], host.Chosen, 5, style, false, host.GetChosen, host.Select);
        SkUiTestHelpers.Arrange(wheels, width, 300);

        var sizes = new HashSet<double>();
        for (var column = 0; column < 3; column++)
        {
            var items = Labels(wheels.Wheel(column));
            Assert.NotEmpty(items);
            foreach (var label in items)
            {
                sizes.Add(label.FontSize);
                Assert.True(NaturalWidth(label) <= label.Width + 0.01, $"\"{label.Text}\" needs {NaturalWidth(label)} DIPs and has {label.Width}");
            }
        }
        var size = Assert.Single(sizes);
        Assert.InRange(size, 20 * 0.6, 20 * largestScale);

        // Wide again: as it was.
        SkUiTestHelpers.Arrange(wheels, 400, 300);
        Assert.All(Labels(wheels.Wheel(0)), label => Assert.Equal((20d, new Thickness(SkUiWheelsView.TextPadding, 0)), (label.FontSize, label.Padding)));
    }

    /// <summary>
    /// The texts fit by their drawn size: letter spacing gets smaller with them, and a system text size that enlarges small fonts
    /// more than large ones (Android 14's curve) does not make them too wide again.
    /// </summary>
    [Theory]
    [InlineData(4, false, 220)]
    [InlineData(0, true, 340)]
    [InlineData(0, true, 300)]
    public void NarrowWheelsFitTheDrawnTexts(double characterSpacing, bool curve, double width)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        try
        {
            if (curve)
                SkUiFontScaling.SystemScaleForTests = Curve;
            var style = new SkUiPickerRowStyle(SkUiTestHelpers.BundledFontFamily, 20, FontAttributes.None, true, characterSpacing, null);
            var host = new Host(1, 1, 1);
            var wheels = new SkUiWheelsView([Days, Months, Years], [false, false, false], [-1, -1, -1], host.Chosen, 5, style, false, host.GetChosen, host.Select);
            SkUiTestHelpers.Arrange(wheels, width, 300);
            AssertTextsFit(wheels);
        }
        finally
        {
            SkUiFontScaling.SystemScaleForTests = null;
        }
    }

    /// <summary>Wheels in a page that is open while the user changes the system's text size.</summary>
    [Fact]
    public void WheelsFitAgainWhenTheTextSizeChanges()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        try
        {
            var style = new SkUiPickerRowStyle(SkUiTestHelpers.BundledFontFamily, 16, FontAttributes.None, true, 0, null);
            var host = new Host(1, 1, 1);
            var wheels = new SkUiWheelsView([Days, Months, Years], [false, false, false], [-1, -1, -1], host.Chosen, 5, style, false, host.GetChosen, host.Select);
            SkUiTestHelpers.Arrange(wheels, 300, 300);
            Assert.All(Labels(wheels.Wheel(1)), label => Assert.Equal(16, label.FontSize));

            SkUiFontScaling.SystemScaleForTests = size => size * 2;
            ((IView)wheels).InvalidateMeasure();
            SkUiTestHelpers.Arrange(wheels, 300, 300);
            AssertTextsFit(wheels);

            SkUiFontScaling.SystemScaleForTests = null;
            ((IView)wheels).InvalidateMeasure();
            SkUiTestHelpers.Arrange(wheels, 300, 300);
            Assert.All(Labels(wheels.Wheel(1)), label => Assert.Equal((16d, true), (label.FontSize, label.FontAutoScalingEnabled)));
        }
        finally
        {
            SkUiFontScaling.SystemScaleForTests = null;
        }
    }

    /// <summary>
    /// Inline wheels ask for their width before the wheels are measured: with room for the new text size they take it, whole, as new
    /// wheels at that size do.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InlineWheelsWithRoomShowTheNewTextSizeWhole(bool fill)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        try
        {
            var (stack, wheels) = Inline(fill);
            SkUiTestHelpers.Arrange(stack, 900, 600);
            SkUiFontScaling.SystemScaleForTests = size => size * 2;
            // As a live surface does.
            SkUiRenderInvalidation.MarkLookChanged(stack);
            ((IView)stack).InvalidateMeasure();
            SkUiTestHelpers.Arrange(stack, 900, 600);

            var (freshStack, fresh) = Inline(fill);
            SkUiTestHelpers.Arrange(freshStack, 900, 600);
            Assert.Equal(fresh.Width, wheels.Width);
            AssertWhole(wheels);
            AssertWhole(fresh);
        }
        finally
        {
            SkUiFontScaling.SystemScaleForTests = null;
        }
    }

    /// <summary>A subtree's look may have a text scale of its own: the wheels in it are fitted at that one, also when it changes.</summary>
    [Fact]
    public void WheelsUseTheTextScaleOfTheirTreesLook()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (stack, wheels) = Inline(fill: false);
        SkUiTestHelpers.Arrange(stack, 900, 600);
        var appWidth = wheels.Width;

        stack.Look = new DefaultSkUiLook { FontScale = 2 };
        SkUiTestHelpers.Arrange(stack, 900, 600);
        Assert.True(wheels.Width > appWidth * 1.3, $"{wheels.Width} after {appWidth}");
        AssertWhole(wheels, stack.Look);

        SkUiTestHelpers.Arrange(stack, 260, 600);
        Assert.All(Labels(wheels), label =>
            Assert.True(NaturalWidth(label, stack.Look) <= label.Width + 0.01, $"\"{label.Text}\" needs {NaturalWidth(label, stack.Look)} DIPs and has {label.Width}"));
    }

    /// <summary>A column with a set width keeps it, and the others get what their texts need at the new text size.</summary>
    [Fact]
    public void ColumnsBesideASetWidthFollowTheTextSize()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        try
        {
            var (stack, wheels) = Inline(fill: false);
            wheels.Columns[0].Width = 100;
            SkUiTestHelpers.Arrange(stack, 900, 600);
            Assert.Equal(100, wheels.Wheels!.Wheel(0).Width, 0.5);
            SkUiFontScaling.SystemScaleForTests = size => size * 2;
            SkUiRenderInvalidation.MarkLookChanged(stack);
            ((IView)stack).InvalidateMeasure();
            SkUiTestHelpers.Arrange(stack, 900, 600);
            AssertWhole(wheels);
            Assert.Equal(100, wheels.Wheels!.Wheel(0).Width, 0.5);
        }
        finally
        {
            SkUiFontScaling.SystemScaleForTests = null;
        }
    }

    /// <summary>
    /// An open popup asked its wheels for their width once, as it opened: later only their measure sees the new text size. They divide
    /// the width as new wheels at that size do.
    /// </summary>
    [Fact]
    public void WheelsMeasuredAloneDivideTheWidthByTheNewTextSize()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        try
        {
            var wheels = Create();
            SkUiTestHelpers.Arrange(wheels, 600, 300);
            SkUiFontScaling.SystemScaleForTests = size => size * 2;
            ((IView)wheels).InvalidateMeasure();
            SkUiTestHelpers.Arrange(wheels, 600, 300);

            var fresh = Create();
            SkUiTestHelpers.Arrange(fresh, 600, 300);
            for (var column = 0; column < 3; column++)
                Assert.Equal(fresh.Wheel(column).Width, wheels.Wheel(column).Width, 0.5);
        }
        finally
        {
            SkUiFontScaling.SystemScaleForTests = null;
        }

        static SkUiWheelsView Create()
        {
            var style = new SkUiPickerRowStyle(SkUiTestHelpers.BundledFontFamily, 16, FontAttributes.None, true, 0, null);
            var host = new Host(1, 1, 1);
            return new SkUiWheelsView([Days, Months, Years], [false, false, false], [100, -1, -1], host.Chosen, 5, style, false, host.GetChosen, host.Select);
        }
    }

    private static (SkUiVerticalStackLayout Stack, SkUiPickerWheels Wheels) Inline(bool fill)
    {
        var wheels = new SkUiPickerWheels { FontFamily = SkUiTestHelpers.BundledFontFamily, FontSize = 16 };
        foreach (var texts in new[] { Days, Months, Years })
            wheels.AddColumn(new SkUiPickerColumn { ItemsSource = texts, SelectedIndex = 1 });
        if (!fill)
            wheels.HorizontalOptions = LayoutOptions.Center;
        return (new SkUiVerticalStackLayout { Children = { wheels } }, wheels);
    }

    /// <summary>The texts are the style's size, with their full room.</summary>
    private static void AssertWhole(SkUiPickerWheels wheels, SkUiLook? look = null)
    {
        var labels = Labels(wheels);
        Assert.NotEmpty(labels);
        Assert.All(labels, label =>
        {
            Assert.Equal((16d, true, new Thickness(SkUiWheelsView.TextPadding, 0)), (label.FontSize, label.FontAutoScalingEnabled, label.Padding));
            Assert.True(NaturalWidth(label, look) <= label.Width + 0.01, $"\"{label.Text}\" needs {NaturalWidth(label, look)} DIPs and has {label.Width}");
        });
    }

    /// <summary>About Android 14's curve at 200 %: twice the size up to 12, less and less above.</summary>
    private static double? Curve(double size) => size <= 12 ? size * 2 : 24 + (size - 12) * 0.9;

    private static void AssertTextsFit(SkUiWheelsView wheels)
    {
        for (var column = 0; column < wheels.ColumnCount; column++)
            Assert.All(Labels(wheels.Wheel(column)), label =>
                Assert.True(NaturalWidth(label) <= label.Width + 0.01, $"\"{label.Text}\" needs {NaturalWidth(label)} DIPs and has {label.Width}"));
    }

    [Fact]
    public void AColumnWithNothingChosenTakesWhatItsWheelShows()
    {
        var host = new Host(-1, -1);
        var wheels = Create(host);
        SkUiTestHelpers.Arrange(wheels, 300, 300);

        // Down on a column with nothing chosen chooses the item in its middle row; the other column takes its wheel's item too.
        Assert.True(wheels.OnKeyDown(Key(SkUiKey.Down)));
        Assert.Equal([0, 0], host.Selections[^1]);
    }

    [Fact]
    public void DisabledItemsArePassed()
    {
        var host = new Host(0, 0);
        var wheels = Create(host, [[true, false, true], null]);
        SkUiTestHelpers.Arrange(wheels, 300, 300);

        Assert.True(wheels.OnKeyDown(Key(SkUiKey.Down)));
        Assert.Equal([2, 0], host.Selections[^1]);

        // The app disables the chosen item: the wheel moves to the nearest earlier one that can be chosen.
        wheels.ItemStatesChanged(0, [true, true, false]);
        Assert.Equal([1, 0], host.Selections[^1]);
    }

    [Fact]
    public void NothingIsChosenWhileTheHostIsInactive()
    {
        var host = new Host(1, 1) { IsActive = false };
        var wheels = Create(host);
        using var surface = new SkUiTestSurface(wheels, 300, 300);
        surface.Frame();

        var hour = Wheels(wheels)[0];
        Assert.Equal(SkUiSemanticsRole.Slider, hour.Role);
        Assert.False(new SkUiSemanticsOwner(wheels).Perform(hour.Id, SkUiSemanticsActions.Increment));
        Assert.Empty(host.Selections);

        host.IsActive = true;
        Assert.True(new SkUiSemanticsOwner(wheels).Perform(hour.Id, SkUiSemanticsActions.Increment));
        Assert.Equal([2, 1], host.Selections[^1]);
    }

    [Fact]
    public void ShowChoiceMovesTheWheelsWithoutChoosing()
    {
        var host = new Host(0, 0);
        var wheels = Create(host);
        SkUiTestHelpers.Arrange(wheels, 300, 300);

        wheels.ShowChoice([2, 3]);

        Assert.Equal(2, wheels.Wheel(0).Position);
        Assert.Equal(3, wheels.Wheel(1).Position);
        Assert.Empty(host.Selections);
    }

    [Fact]
    public void MeasuresItsRowsAndColumns()
    {
        var wheels = Create(new Host(0, 0));

        Assert.Equal(5 * SkUiLook.Current.PickerWheelRowHeight, wheels.PreferredHeight(300), 3);
        Assert.True(wheels.PreferredWidth() > 2 * 2 * SkUiWheelsView.TextPadding);
    }
}
