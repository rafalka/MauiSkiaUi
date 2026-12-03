using System.ComponentModel;
using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiRating"/> / <see cref="SkUiCoreRating"/>: the value's rules per precision, which value a touch picks (gaps,
/// right to left), read-only ratings, keys, screen readers and drawing on both layers.
/// </summary>
public sealed class RatingTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    // The read values ("3.5 of 5", "20 to 80") are formatted in the current culture.
    public RatingTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static long _pointer = 29_000;

    // Five 24-DIP items 4 apart: 136 × 24; item i spans 28i … 28i + 24.
    private const int Width = 136;
    private const int Height = 24;

    private static void Tap(SkUiView root, double x)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(x, 12), TimeSpan.FromSeconds(20)));
        root.Touch(new(id, SkUiTouchAction.Released, new Point(x, 12), TimeSpan.FromSeconds(20.05)));
    }

    private static void Drag(SkUiView root, double from, double to)
    {
        var id = ++_pointer;
        var start = TimeSpan.FromSeconds(10);
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(from, 12), start));
        for (var step = 1; step <= 8; step++)
        {
            var t = step / 8.0;
            root.Touch(new(id, SkUiTouchAction.Moved, new Point(from + (to - from) * t, 12), start + TimeSpan.FromMilliseconds(160 * t)));
        }
        root.Touch(new(id, SkUiTouchAction.Released, new Point(to, 12), start + TimeSpan.FromMilliseconds(170)));
    }

    private static (SkUiContentView Root, SkUiRating Rating) Surface(SkUiRatingPrecision precision = SkUiRatingPrecision.Full,
        FlowDirection flow = FlowDirection.LeftToRight)
    {
        var rating = new SkUiRating { Precision = precision, HorizontalOptions = LayoutOptions.Start };
        var root = new SkUiContentView { Content = rating, FlowDirection = flow };
        SkUiTestHelpers.Arrange(root, Width, Height);
        return (root, rating);
    }

    [Theory]
    [InlineData(SkUiRatingPrecision.Full, 2.4, 2)]
    [InlineData(SkUiRatingPrecision.Full, 2.5, 3)]
    [InlineData(SkUiRatingPrecision.Half, 2.2, 2)]
    [InlineData(SkUiRatingPrecision.Half, 2.3, 2.5)]
    [InlineData(SkUiRatingPrecision.Half, 2.75, 3)]
    [InlineData(SkUiRatingPrecision.Exact, 2.37, 2.37)]
    [InlineData(SkUiRatingPrecision.Exact, 7, 5)]
    [InlineData(SkUiRatingPrecision.Full, -1, 0)]
    public void ValuesAreKeptOnThePrecisionsSteps(SkUiRatingPrecision precision, double value, double expected)
    {
        var rating = new SkUiRating { Precision = precision, Value = value };
        Assert.Equal(expected, rating.Value);
        Assert.Equal(expected, new SkUiCoreRating().SetPrecision(precision).SetValue(value).Value);
    }

    [Fact]
    public void TheRequestedValueComesBackWhenTheMaximumOrPrecisionAllowsIt()
    {
        var rating = new SkUiRating { Maximum = 3, Value = 4 };
        Assert.Equal(3, rating.Value);
        rating.Maximum = 10;
        Assert.Equal(4, rating.Value);

        rating.Precision = SkUiRatingPrecision.Exact;
        rating.Value = 2.3;
        rating.Precision = SkUiRatingPrecision.Full;
        Assert.Equal(2, rating.Value);
        rating.Precision = SkUiRatingPrecision.Exact;
        Assert.Equal(2.3, rating.Value);
        // XAML order does not matter.
        Assert.Equal(7, new SkUiRating { Value = 7, Maximum = 10 }.Value);
    }

    [Fact]
    public void ValueChangedIsRaisedForCodeAndInput()
    {
        var (root, rating) = Surface();
        var changes = new List<(double, double)>();
        rating.ValueChanged += (_, args) => changes.Add((args.OldValue, args.NewValue));
        rating.Value = 2;
        rating.Value = 2;
        Tap(root, 4 * 28 + 12); // the fifth item
        Assert.Equal([(0d, 2d), (2d, 5d)], changes);
    }

    [Theory]
    [InlineData(SkUiRatingPrecision.Full, 60, 3)] // in the third item
    [InlineData(SkUiRatingPrecision.Half, 60, 2.5)] // in its first half
    [InlineData(SkUiRatingPrecision.Half, 75, 3)] // in its second half
    [InlineData(SkUiRatingPrecision.Exact, 62, 2.25)]
    [InlineData(SkUiRatingPrecision.Half, 26, 1)] // in the gap after the first item: that item whole
    [InlineData(SkUiRatingPrecision.Exact, 26, 1)]
    [InlineData(SkUiRatingPrecision.Full, 2, 1)]
    public void ATapPicksTheValueUnderIt(SkUiRatingPrecision precision, double x, double expected)
    {
        var (root, rating) = Surface(precision);
        Assert.Equal(new Size(Width, Height), new Size(rating.Width, rating.Height));
        Tap(root, x);
        Assert.Equal(expected, rating.Value, 6);
    }

    [Fact]
    public void RightToLeftCountsFromTheRight()
    {
        var (root, rating) = Surface(flow: FlowDirection.RightToLeft);
        Tap(root, Width - 2);
        Assert.Equal(1, rating.Value);
        Tap(root, 2);
        Assert.Equal(5, rating.Value);
    }

    [Fact]
    public void DraggingAlongTheItemsChangesTheValueAndWritesItBack()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var (root, rating) = Surface(SkUiRatingPrecision.Half);
        var model = new RatingModel();
        rating.BindingContext = model;
        rating.SetBinding(SkUiRating.ValueProperty, nameof(RatingModel.Stars));
        Drag(root, 2, 2 * 28 + 6); // ends in the first half of the third item
        Assert.Equal(2.5, rating.Value);
        Assert.Equal(2.5, model.Stars);
    }

    [Fact]
    public void AReadOnlyRatingTakesNoInput()
    {
        var (root, rating) = Surface();
        rating.Value = 2;
        rating.IsReadOnly = true;
        Tap(root, 4 * 28 + 12);
        Drag(root, 2, 130);
        Assert.Equal(2, rating.Value);
        Assert.False(rating.TakesKeyboardFocus);

        var tree = SkUiSemanticsTree.Build(root);
        var node = Assert.Single(tree.Flatten(), n => n.Source == rating);
        Assert.Equal(SkUiSemanticsActions.None, node.Actions & (SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement));
        Assert.False(new SkUiSemanticsOwner(root).SetValue(node.Id, 4));
        Assert.Equal(2, rating.Value);
    }

    [Fact]
    public void ScreenReadersAdjustTheRatingByItsStep()
    {
        var (root, rating) = Surface(SkUiRatingPrecision.Half);
        rating.Value = 3;
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);
        var node = Assert.Single(SkUiSemanticsTree.Build(root).Flatten(), n => n.Source == rating);
        Assert.Equal(SkUiSemanticsRole.Slider, node.Role);
        Assert.Equal("3 of 5", node.Value);
        Assert.Equal(new SkUiSemanticsRange(0, 5, 3), node.Range);
        Assert.Equal(SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement, node.Actions & (SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement));

        Assert.True(owner.Perform(node.Id, SkUiSemanticsActions.Increment));
        Assert.Equal(3.5, rating.Value);
        Assert.Equal("3.5 of 5", SkUiSemanticsTree.Build(root).Find(node.Id)?.Value);
        Assert.True(owner.SetValue(node.Id, 1.2));
        Assert.Equal(1, rating.Value);
    }

    [Fact]
    public void ScreenReadersSeeANewMaximumAndExactValues()
    {
        // Review regressions: a new maximum that leaves the value reaches the tree; an exact value is read as it is.
        var (root, rating) = Surface();
        rating.HorizontalOptions = LayoutOptions.Fill; // the same bounds for 5 and 10 items: no layout change redraws it
        rating.Value = 2;
        SkUiTestHelpers.Arrange(root, Width, Height);
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);
        SkUiSemanticsNode Node() => owner.Tree.Flatten().Single(node => node.Source == rating);
        Assert.Equal(new SkUiSemanticsRange(0, 5, 2), Node().Range);

        rating.Maximum = 10;
        surface.Frame();
        Assert.Equal(2, rating.Value);
        Assert.Equal(new SkUiSemanticsRange(0, 10, 2), Node().Range);
        Assert.Equal("2 of 10", Node().Value);

        rating.Precision = SkUiRatingPrecision.Exact;
        rating.Value = 2.37;
        surface.Frame();
        Assert.Equal("2.37 of 10", Node().Value);

        var core = new SkUiCoreRating().SetValue(2);
        var host = new SkUiCoreHost().SetContent(core);
        SkUiTestHelpers.Arrange(host, Width, Height);
        using var coreSurface = new SkUiTestSurface(host, Width, Height);
        coreSurface.Frame();
        var coreOwner = new SkUiSemanticsOwner(host);
        SkUiSemanticsNode CoreNode() => coreOwner.Tree.Flatten().Single(node => node.Source == core);
        Assert.Equal(new SkUiSemanticsRange(0, 5, 2), CoreNode().Range);
        core.SetMaximum(10);
        coreSurface.Frame();
        Assert.Equal(new SkUiSemanticsRange(0, 10, 2), CoreNode().Range);
        core.SetPrecision(SkUiRatingPrecision.Exact).SetValue(2.37);
        coreSurface.Frame();
        Assert.Equal("2.37 of 10", CoreNode().Value);
    }

    [Fact]
    public void ArrowKeysStepTheFocusedRating()
    {
        var rating = new SkUiRating { Value = 2 };
        var stack = new SkUiVerticalStackLayout { Children = { rating } };
        SkUiTestHelpers.Arrange(stack, 300, 100);
        var focus = stack.FocusManager;
        rating.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Right));
        Assert.Equal(3, rating.Value);
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.Equal(1, rating.Value);
        Assert.True(focus.KeyDown(SkUiKey.End));
        Assert.Equal(5, rating.Value);
        Assert.True(focus.KeyDown(SkUiKey.Home));
        Assert.Equal(0, rating.Value);

        // Page Up / Page Down: a whole item, also by halves; used at either end (the page does not scroll).
        rating.Precision = SkUiRatingPrecision.Half;
        rating.Value = 2.5;
        Assert.True(focus.KeyDown(SkUiKey.PageUp));
        Assert.Equal(3.5, rating.Value);
        Assert.True(focus.KeyDown(SkUiKey.PageDown));
        Assert.True(focus.KeyDown(SkUiKey.PageDown));
        Assert.Equal(1.5, rating.Value);
        rating.Value = 5;
        Assert.True(focus.KeyDown(SkUiKey.PageUp));
        Assert.Equal(5, rating.Value);

        var core = new SkUiCoreRating().SetValue(2);
        Assert.True(((ISkUiKeyHandler)core).OnKeyDown(new SkUiKeyEvent(SkUiKey.PageUp, SkUiKeyModifiers.None, false)));
        Assert.Equal(3, core.Value);
        core.SetIsReadOnly(true);
        Assert.False(((ISkUiKeyHandler)core).OnKeyDown(new SkUiKeyEvent(SkUiKey.PageUp, SkUiKeyModifiers.None, false)));
    }

    [Fact]
    public void CoreRatingMatches()
    {
        var core = new SkUiCoreRating().SetPrecision(SkUiRatingPrecision.Half);
        var host = new SkUiCoreHost().SetContent(core);
        SkUiTestHelpers.Arrange(host, Width, Height);
        var names = new List<string?>();
        ((INotifyPropertyChanged)core).PropertyChanged += (_, args) => names.Add(args.PropertyName);
        var changes = 0;
        core.ValueChanged += (_, _) => changes++;

        Tap(host, 60);
        Assert.Equal(2.5, core.Value);
        Assert.Equal([nameof(SkUiCoreRating.Value)], names);
        Assert.Equal(1, changes);

        core.SetMaximum(2);
        Assert.Equal(2, core.Value);
        core.SetMaximum(5);
        Assert.Equal(2.5, core.Value);
        core.SetIsReadOnly(true);
        Tap(host, 130);
        Assert.Equal(2.5, core.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetMaximum(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetItemSize(0));
    }

    [Theory]
    [InlineData(SkUiRatingPrecision.Full, false, false)]
    [InlineData(SkUiRatingPrecision.Exact, true, false)]
    [InlineData(SkUiRatingPrecision.Half, false, true)]
    public void BothLayersDrawTheSame(SkUiRatingPrecision precision, bool rightToLeft, bool customShape)
    {
        var flow = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var rating = new SkUiRating { Precision = precision, Value = 2.6, FilledColor = Colors.Red, EmptyColor = Colors.Blue };
        var core = new SkUiCoreRating().SetPrecision(precision).SetValue(2.6).SetFilledColor(Colors.Red).SetEmptyColor(Colors.Blue);
        if (customShape)
        {
            rating.Shape = new Microsoft.Maui.Controls.Shapes.RectangleGeometry(new Rect(0, 0, 10, 10));
            var square = new PathF();
            square.AppendRectangle(0, 0, 10, 10);
            core.SetShape(square);
        }
        var root = new SkUiContentView { Content = rating, FlowDirection = flow };
        var host = new SkUiCoreHost { FlowDirection = flow }.SetContent(core);
        SkUiTestHelpers.Arrange(root, Width, Height);
        SkUiTestHelpers.Arrange(host, Width, Height);

        using var drawn = new SkUiTestSurface(root, Width, Height);
        using var hosted = new SkUiTestSurface(host, Width, Height);
        Assert.Equal(drawn.Frame().Pixels, hosted.Frame().Pixels);

        // The first item is filled, the last empty (from the right in right to left).
        int Item(int index) => rightToLeft ? Width - 28 * index - 12 : 28 * index + 12;
        Assert.Equal(SKColors.Red, drawn.Bitmap.GetPixel(Item(0), 12));
        Assert.Equal(SKColors.Blue, drawn.Bitmap.GetPixel(Item(4), 12));
        // A square fills its corners, a star does not.
        var corner = drawn.Bitmap.GetPixel(rightToLeft ? Width - 2 : 1, 1);
        Assert.Equal(customShape, corner == SKColors.Red);
    }

    private sealed class RatingModel : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs StarsChanged = new(nameof(Stars));

        public double Stars
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, StarsChanged);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
