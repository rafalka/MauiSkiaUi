using System.ComponentModel;
using System.Globalization;
using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiRangeSlider"/> / <see cref="SkUiCoreRangeSlider"/>: the thumbs' rules (limits, minimum range, steps, pushing),
/// which thumb a touch takes, range drags, keys, screen-reader parts and drawing on both layers.
/// </summary>
public sealed class RangeSliderTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    // The read values ("3.5 of 5", "20 to 80") are formatted in the current culture.
    public RangeSliderTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static long _pointer = 19_000;

    /// <summary>A drag from <paramref name="from"/> to <paramref name="to"/> (root coordinates) in 8 steps over 160 ms.</summary>
    private static void Drag(SkUiView root, Point from, Point to)
    {
        var id = ++_pointer;
        var start = TimeSpan.FromSeconds(10);
        root.Touch(new(id, SkUiTouchAction.Pressed, from, start));
        for (var step = 1; step <= 8; step++)
        {
            var t = step / 8.0;
            root.Touch(new(id, SkUiTouchAction.Moved, new Point(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t),
                start + TimeSpan.FromMilliseconds(160 * t)));
        }
        root.Touch(new(id, SkUiTouchAction.Released, to, start + TimeSpan.FromMilliseconds(170)));
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(20)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(20.05)));
    }

    /// <summary>
    /// A 220×32 horizontal (or 32×220 vertical) range slider from 0 to 100 as the whole surface: value v sits at 10 + 2v along
    /// the track (from the left, the right in right to left, the bottom when vertical).
    /// </summary>
    private static (SkUiContentView Root, SkUiRangeSlider Slider) Surface(StackOrientation orientation = StackOrientation.Horizontal,
        FlowDirection flow = FlowDirection.LeftToRight, double start = 0, double end = 100)
    {
        var slider = new SkUiRangeSlider { Orientation = orientation, Maximum = 100, RangeStart = start, RangeEnd = end };
        var root = new SkUiContentView { Content = slider, FlowDirection = flow };
        if (orientation == StackOrientation.Vertical)
            SkUiTestHelpers.Arrange(root, 32, 220);
        else
            SkUiTestHelpers.Arrange(root, 220, 32);
        return (root, slider);
    }

    private static double X(double value) => 10 + 2 * value;

    private static bool Key(SkUiRangeSlider slider, SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None) =>
        ((ISkUiKeyHandler)slider).OnKeyDown(new SkUiKeyEvent(key, modifiers, false));

    [Fact]
    public void ValuesStayInsideTheLimitsAndAtLeastTheMinimumRangeApart()
    {
        var slider = new SkUiRangeSlider { Maximum = 100, RangeEnd = 140, RangeStart = -5 };
        Assert.Equal((0d, 100d), (slider.RangeStart, slider.RangeEnd));

        slider.MinimumRange = 10;
        // The start thumb set past the end pushes it; at the maximum the start stops instead.
        slider.RangeEnd = 50;
        slider.RangeStart = 45;
        Assert.Equal((45d, 55d), (slider.RangeStart, slider.RangeEnd));
        slider.RangeStart = 95;
        Assert.Equal((90d, 100d), (slider.RangeStart, slider.RangeEnd));
        // The end thumb set below the start pushes it down, to the minimum.
        slider.RangeEnd = 5;
        Assert.Equal((0d, 10d), (slider.RangeStart, slider.RangeEnd));
        // The bindable store holds what the control holds.
        Assert.Equal(0d, (double)slider.GetValue(SkUiRangeSlider.RangeStartProperty));
        Assert.Equal(10d, (double)slider.GetValue(SkUiRangeSlider.RangeEndProperty));
    }

    [Fact]
    public void ThumbsComeBackToTheirRequestedValuesWhenTheLimitsWiden()
    {
        var slider = new SkUiRangeSlider { Maximum = 10, RangeStart = 2, RangeEnd = 8 };
        slider.Maximum = 5;
        Assert.Equal((2d, 5d), (slider.RangeStart, slider.RangeEnd));
        slider.Maximum = 10;
        Assert.Equal((2d, 8d), (slider.RangeStart, slider.RangeEnd));
        // XAML order does not matter: the values set before the limits that allow them.
        var early = new SkUiRangeSlider { RangeEnd = 80, RangeStart = 20, Maximum = 100 };
        Assert.Equal((20d, 80d), (early.RangeStart, early.RangeEnd));
    }

    [Fact]
    public void StepsSnapTheValuesAndAnOffStepMaximumStaysReachable()
    {
        var slider = new SkUiRangeSlider { Maximum = 100, Step = 10, RangeStart = 23, RangeEnd = 87 };
        Assert.Equal((20d, 90d), (slider.RangeStart, slider.RangeEnd));

        // Regression: the end thumb leading with no whole step reaching the minimum range took the start's value (3 to 3);
        // the maximum, though off the steps, is where the end goes then. An app style setting these in this order hit it.
        Assert.Equal((3d, 4d), SkUiRangeSliderMath.Coerce(3, 4, 3, 4, 3, 3, SkUiRangeSliderPart.End));
        var styled = new SkUiRangeSlider { Minimum = 3, Maximum = 4, RangeStart = 3, MinimumRange = 3, Step = 3, RangeEnd = 4 };
        Assert.Equal((3d, 4d), (styled.RangeStart, styled.RangeEnd));

        // The maximum is a stop when the last whole step stops short of it: drags, taps and End reach it.
        Assert.Equal(9, SkUiRangeSliderMath.Snap(9.4, 0, 10, 3));
        Assert.Equal(10, SkUiRangeSliderMath.Snap(9.5, 0, 10, 3));
        Assert.Equal(9, SkUiRangeSliderMath.Snap(9.9, 0, 10, 3, up: false));
        Assert.Equal(10, SkUiRangeSliderMath.Snap(9.1, 0, 10, 3, up: true));
        var offStep = new SkUiRangeSlider { Maximum = 10, Step = 3, RangeStart = 0, RangeEnd = 10 };
        Assert.Equal((0d, 10d), (offStep.RangeStart, offStep.RangeEnd));
        SkUiTestHelpers.Arrange(offStep, 220, 32);
        Assert.True(Key(offStep, SkUiKey.Tab));
        Assert.True(Key(offStep, SkUiKey.Left)); // the keys stop on it both ways
        Assert.Equal(9, offStep.RangeEnd);
        Assert.True(Key(offStep, SkUiKey.Left));
        Assert.Equal(6, offStep.RangeEnd);
        Assert.True(Key(offStep, SkUiKey.Right));
        Assert.True(Key(offStep, SkUiKey.Right));
        Assert.Equal(10, offStep.RangeEnd);
        Assert.True(Key(offStep, SkUiKey.Home));
        Assert.True(Key(offStep, SkUiKey.End));
        Assert.Equal(10, offStep.RangeEnd);

        // Tiny steps: the keys still reach an off-step maximum, and back.
        var fine = new SkUiRangeSlider { Maximum = 1, Step = 0.0003, RangeEnd = 0.9999 };
        Assert.Equal(0.9999, fine.RangeEnd, 9);
        Assert.True(Key(fine, SkUiKey.Tab));
        Assert.True(Key(fine, SkUiKey.Right));
        Assert.Equal(1, fine.RangeEnd);
        Assert.True(Key(fine, SkUiKey.Left));
        Assert.Equal(0.9999, fine.RangeEnd, 9);

        // Steps that reach the maximum only up to rounding never go past it.
        foreach (var (minimum, maximum, step) in new[] { (0d, 0.3d, 0.1d), (0d, 0.7d, 0.1d), (0.1d, 0.7d, 0.2d) })
        {
            var exact = new SkUiRangeSlider { Minimum = minimum, Maximum = maximum, Step = step, RangeStart = minimum, RangeEnd = maximum };
            Assert.True(exact.RangeEnd <= maximum, $"{exact.RangeEnd} > {maximum}");
            Assert.True(Key(exact, SkUiKey.End));
            Assert.True(exact.RangeStart <= maximum, $"{exact.RangeStart} > {maximum}");
        }
    }

    [Fact]
    public void RangeChangedIsRaisedOnceForBothThumbs()
    {
        var slider = new SkUiRangeSlider { Maximum = 100, MinimumRange = 10, RangeStart = 20, RangeEnd = 30 };
        var changes = new List<(double, double, double, double)>();
        slider.RangeChanged += (_, args) => changes.Add((args.OldStart, args.OldEnd, args.NewStart, args.NewEnd));
        slider.RangeStart = 25; // pushes the end
        slider.RangeStart = 25; // no change
        Assert.Equal([(20d, 30d, 25d, 35d)], changes);
    }

    [Fact]
    public void DraggingAThumbMovesItAndWritesItBack()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var (root, slider) = Surface();
        var model = new RangeModel();
        slider.BindingContext = model;
        slider.SetBinding(SkUiRangeSlider.RangeStartProperty, nameof(RangeModel.Low));
        var events = new List<string>();
        slider.DragStarted += (_, _) => events.Add("started");
        slider.DragCompleted += (_, _) => events.Add("completed");

        Drag(root, new Point(X(0), 16), new Point(X(50), 16));
        Assert.Equal(50, slider.RangeStart, 1);
        Assert.Equal(100, slider.RangeEnd);
        Assert.Equal(50, model.Low, 1);
        Assert.Equal(["started", "completed"], events);
        Assert.False(slider.IsDragging);
    }

    [Fact]
    public void ADraggedThumbPushesTheOtherOneAndThatOneStaysPushed()
    {
        var (root, slider) = Surface(start: 20, end: 40);
        slider.MinimumRange = 10;
        Drag(root, new Point(X(20), 16), new Point(X(60), 16));
        Assert.Equal(60, slider.RangeStart, 1);
        Assert.Equal(70, slider.RangeEnd, 1);
        Drag(root, new Point(X(60), 16), new Point(X(10), 16));
        Assert.Equal(10, slider.RangeStart, 1);
        Assert.Equal(70, slider.RangeEnd, 1); // does not spring back to 40
    }

    [Fact]
    public void ATapMovesTheNearestThumb()
    {
        var (root, slider) = Surface(start: 20, end: 80);
        Tap(root, new Point(X(70), 16));
        Assert.Equal((20d, 70d), (slider.RangeStart, Math.Round(slider.RangeEnd)));
        Tap(root, new Point(X(30), 16));
        Assert.Equal((30d, 70d), (Math.Round(slider.RangeStart), Math.Round(slider.RangeEnd)));
    }

    [Fact]
    public void ThumbsOnTopOfEachOtherGiveTheThumbThatCanMove()
    {
        // At the minimum only the end can move, at the maximum only the start.
        var (root, slider) = Surface(start: 0, end: 0);
        Drag(root, new Point(X(0), 16), new Point(X(30), 16));
        Assert.Equal((0d, 30d), (slider.RangeStart, Math.Round(slider.RangeEnd)));

        (root, slider) = Surface(start: 100, end: 100);
        Drag(root, new Point(X(100), 16), new Point(X(60), 16));
        Assert.Equal((60d, 100d), (Math.Round(slider.RangeStart), slider.RangeEnd));

        Assert.Equal(SkUiRangeSliderPart.End, SkUiRangeSliderMath.Pick(0, 0, 0, false, 0.05));
        Assert.Equal(SkUiRangeSliderPart.Start, SkUiRangeSliderMath.Pick(1, 1, 1, false, 0.05));
    }

    [Fact]
    public void ADragInsideTheRangeMovesBothThumbsWhenTheRangeIsDraggable()
    {
        var (root, slider) = Surface(start: 20, end: 60);
        slider.IsRangeDraggable = true;
        Drag(root, new Point(X(40), 16), new Point(X(60), 16));
        Assert.Equal(40, slider.RangeStart, 1);
        Assert.Equal(80, slider.RangeEnd, 1);
        // Against the maximum the range keeps its width.
        Drag(root, new Point(X(60), 16), new Point(X(95), 16));
        Assert.Equal(60, slider.RangeStart, 1);
        Assert.Equal(100, slider.RangeEnd, 1);

        // Not draggable: the same drag takes the nearer thumb.
        (root, slider) = Surface(start: 20, end: 60);
        Drag(root, new Point(X(35), 16), new Point(X(45), 16));
        Assert.Equal((45d, 60d), (Math.Round(slider.RangeStart), slider.RangeEnd));
    }

    [Fact]
    public void ARangeDragKeepsAnOffStepWidth()
    {
        // The minimum range puts the end on the maximum, off the steps (3, 10): dragging the range keeps its width of 7.
        var slider = new SkUiRangeSlider { Maximum = 10, Step = 3, MinimumRange = 7, RangeStart = 3, RangeEnd = 10, IsRangeDraggable = true };
        var root = new SkUiContentView { Content = slider };
        SkUiTestHelpers.Arrange(root, 220, 32); // value v at 10 + 20v
        Assert.Equal((3d, 10d), (slider.RangeStart, slider.RangeEnd));
        Drag(root, new Point(140, 16), new Point(80, 16));
        Assert.Equal((0d, 7d), (slider.RangeStart, slider.RangeEnd));
        Drag(root, new Point(80, 16), new Point(140, 16));
        Assert.Equal((3d, 10d), (slider.RangeStart, slider.RangeEnd));
    }

    [Fact]
    public void TabIntoTheControlStartsAtTheFirstThumbInItsDirection()
    {
        var before = new SkUiRating();
        var slider = new SkUiRangeSlider { Maximum = 100, RangeStart = 20, RangeEnd = 80 };
        var after = new SkUiRating();
        var stack = new SkUiVerticalStackLayout { Children = { before, slider, after } };
        SkUiTestHelpers.Arrange(stack, 300, 200);
        var focus = stack.FocusManager;

        before.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Tab)); // into the range slider: the start thumb
        Assert.True(focus.KeyDown(SkUiKey.Tab)); // the end thumb
        Assert.True(focus.KeyDown(SkUiKey.Tab)); // on to the next control
        Assert.True(after.IsFocused);

        Assert.True(focus.KeyDown(SkUiKey.Tab, SkUiKeyModifiers.Shift)); // back in: the end thumb
        Assert.True(slider.IsFocused);
        Assert.True(focus.KeyDown(SkUiKey.Left));
        Assert.Equal((20d, 75d), (slider.RangeStart, slider.RangeEnd));

        // Left forward from the end thumb, then Tab in again: the start thumb, not straight past the control.
        before.Focus();
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(focus.KeyDown(SkUiKey.Right));
        Assert.Equal((25d, 75d), (slider.RangeStart, slider.RangeEnd));
        Assert.True(focus.KeyDown(SkUiKey.Tab));
        Assert.True(slider.IsFocused);

        // The Core twin enters the same way.
        var core = new SkUiCoreRangeSlider().SetMaximum(100).SetRangeStart(20).SetRangeEnd(80);
        ((ISkUiTabEntry)core).OnTabEntered(forward: false);
        Assert.True(((ISkUiKeyHandler)core).OnKeyDown(new SkUiKeyEvent(SkUiKey.Left, SkUiKeyModifiers.None, false)));
        Assert.Equal((20d, 75d), (core.RangeStart, core.RangeEnd));
    }

    [Fact]
    public void RightToLeftStartsAtTheRightAndVerticalAtTheBottom()
    {
        var (root, slider) = Surface(flow: FlowDirection.RightToLeft);
        Tap(root, new Point(220 - X(10), 16));
        Assert.Equal(10, slider.RangeStart, 1);
        Assert.Equal(100, slider.RangeEnd);

        (root, slider) = Surface(StackOrientation.Vertical);
        Assert.Equal(new Size(32, 220), new Size(slider.Width, slider.Height));
        Drag(root, new Point(16, 220 - X(100)), new Point(16, 220 - X(75)));
        Assert.Equal(75, slider.RangeEnd, 1);
        Assert.Equal(0, slider.RangeStart);
    }

    [Fact]
    public void KeysMoveTheActiveThumbAndTabSwitchesThumbsInsideTheControl()
    {
        var slider = new SkUiRangeSlider { Maximum = 100, RangeStart = 20, RangeEnd = 80 };
        SkUiTestHelpers.Arrange(slider, 220, 32);

        Assert.True(Key(slider, SkUiKey.Right)); // the start thumb first; no step: a twentieth of the range
        Assert.Equal(25, slider.RangeStart);
        Assert.True(Key(slider, SkUiKey.PageDown));
        Assert.Equal(15, slider.RangeStart);
        Assert.True(Key(slider, SkUiKey.Home));
        Assert.Equal(0, slider.RangeStart);

        Assert.True(Key(slider, SkUiKey.Tab)); // to the end thumb
        Assert.True(Key(slider, SkUiKey.Left));
        Assert.Equal(75, slider.RangeEnd);
        Assert.True(Key(slider, SkUiKey.End));
        Assert.Equal(100, slider.RangeEnd);
        Assert.False(Key(slider, SkUiKey.Tab)); // past the end thumb, the focus moves on
        Assert.True(Key(slider, SkUiKey.Tab, SkUiKeyModifiers.Shift)); // back to the start thumb
        Assert.False(Key(slider, SkUiKey.Tab, SkUiKeyModifiers.Shift));

        slider.Step = 10;
        Assert.True(Key(slider, SkUiKey.Up));
        Assert.Equal(10, slider.RangeStart);
        slider.IsEnabled = false;
        Assert.False(Key(slider, SkUiKey.Up));
    }

    [Fact]
    public void RightToLeftArrowsFollowTheTrack()
    {
        var slider = new SkUiRangeSlider { Maximum = 100, RangeStart = 20, RangeEnd = 80, FlowDirection = FlowDirection.RightToLeft };
        var root = new SkUiContentView { Content = slider, FlowDirection = FlowDirection.RightToLeft };
        SkUiTestHelpers.Arrange(root, 220, 32);
        Assert.True(Key(slider, SkUiKey.Left)); // toward the maximum, on the left
        Assert.Equal(25, slider.RangeStart);
    }

    [Fact]
    public void ScreenReadersSeeOneAdjustableElementPerThumb()
    {
        var (root, slider) = Surface(start: 20, end: 80);
        using var surface = new SkUiTestSurface(root, 220, 32);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);

        var tree = SkUiSemanticsTree.Build(root);
        var group = Assert.Single(tree.Flatten(), node => node.Source == slider && node.PartIndex < 0);
        Assert.Equal("20 to 80", group.Value);
        Assert.Equal(SkUiSemanticsActions.None, group.Actions & SkUiSemanticsActions.Activate);
        var parts = tree.Flatten().Where(node => node.PartIndex >= 0).ToList();
        Assert.Equal(2, parts.Count);
        Assert.All(parts, part => Assert.Equal(SkUiSemanticsRole.Slider, part.Role));
        Assert.All(parts, part => Assert.Equal(SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement, part.Actions));
        var (start, end) = (parts[0], parts[1]);
        Assert.Equal(("Minimum", "Maximum"), (start.Label, end.Label));
        Assert.Equal(new SkUiSemanticsRange(0, 100, 20), start.Range);
        Assert.Equal(new SkUiSemanticsRange(0, 100, 80), end.Range);
        Assert.Equal(("20", "80"), (start.Value, end.Value)); // the value, not VoiceOver's percentage of the range
        // Where each thumb is drawn.
        Assert.Equal(X(20), start.Bounds.Center.X, 1);
        Assert.Equal(X(80), end.Bounds.Center.X, 1);
        Assert.Equal(start.Id, tree.HitTest(new Point(X(20), 16))?.Id);

        Assert.True(owner.Perform(start.Id, SkUiSemanticsActions.Increment));
        Assert.Equal(25, slider.RangeStart);
        Assert.True(owner.SetValue(end.Id, 60));
        Assert.Equal(60, slider.RangeEnd);
        Assert.False(owner.SetValue(end.Id, 60)); // already there
        Assert.True(owner.Perform(end.Id, SkUiSemanticsActions.Decrement));
        Assert.Equal(55, slider.RangeEnd);
    }

    [Fact]
    public void ScreenReadersSeeNewLimitsWhenTheThumbsStay()
    {
        // Review regression: wider limits that leave the thumbs where they are still reach the screen readers' tree.
        var (root, slider) = Surface(start: 20, end: 80);
        using var surface = new SkUiTestSurface(root, 220, 32);
        surface.Frame();
        var owner = new SkUiSemanticsOwner(root);
        SkUiSemanticsRange EndRange() => owner.Tree.Flatten().Single(node => node.Source == slider && node.PartIndex == 1).Range!.Value;
        Assert.Equal(new SkUiSemanticsRange(0, 100, 80), EndRange());

        slider.Maximum = 200;
        surface.Frame();
        Assert.Equal((20d, 80d), (slider.RangeStart, slider.RangeEnd));
        Assert.Equal(new SkUiSemanticsRange(0, 200, 80), EndRange());
    }

    [Fact]
    public void ADisabledRangeSliderTakesNoInput()
    {
        var (root, slider) = Surface(start: 20, end: 80);
        slider.IsEnabled = false;
        Drag(root, new Point(X(20), 16), new Point(X(50), 16));
        Tap(root, new Point(X(70), 16));
        Assert.Equal((20d, 80d), (slider.RangeStart, slider.RangeEnd));
    }

    [Fact]
    public void CoreRangeSliderMatches()
    {
        var core = new SkUiCoreRangeSlider().SetMaximum(100).SetMinimumRange(10).SetRangeStart(20).SetRangeEnd(80);
        var host = new SkUiCoreHost().SetContent(core);
        SkUiTestHelpers.Arrange(host, 220, 32);
        var events = new List<string>();
        core.DragStarted += (_, _) => events.Add("started");
        core.DragCompleted += (_, _) => events.Add("completed");
        var names = new List<string?>();
        ((INotifyPropertyChanged)core).PropertyChanged += (_, args) => names.Add(args.PropertyName);
        var changes = 0;
        core.RangeChanged += (_, _) => changes++;

        Drag(host, new Point(X(80), 16), new Point(X(10), 16)); // the end pushes the start down to the minimum
        Assert.Equal(0, core.RangeStart, 1);
        Assert.Equal(10, core.RangeEnd, 1);
        Assert.Equal(["started", "completed"], events);
        Assert.Contains(nameof(SkUiCoreRangeSlider.RangeStart), names);
        Assert.Contains(nameof(SkUiCoreRangeSlider.RangeEnd), names);
        Assert.True(changes > 0);

        core.SetMaximum(5);
        Assert.Equal((0d, 5d), (core.RangeStart, core.RangeEnd));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetMinimumRange(-1));
    }

    [Theory]
    [InlineData(StackOrientation.Horizontal, false)]
    [InlineData(StackOrientation.Horizontal, true)]
    [InlineData(StackOrientation.Vertical, false)]
    public void BothLayersDrawTheSame(StackOrientation orientation, bool rightToLeft)
    {
        var flow = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var (width, height) = orientation == StackOrientation.Vertical ? (32, 220) : (220, 32);
        var slider = new SkUiRangeSlider { Orientation = orientation, Maximum = 100, RangeStart = 20, RangeEnd = 70, ThumbColor = Colors.Red };
        var root = new SkUiContentView { Content = slider, FlowDirection = flow };
        var core = new SkUiCoreRangeSlider().SetOrientation(orientation).SetMaximum(100).SetRangeStart(20).SetRangeEnd(70).SetThumbColor(Colors.Red);
        var host = new SkUiCoreHost { FlowDirection = flow }.SetContent(core);
        SkUiTestHelpers.Arrange(root, width, height);
        SkUiTestHelpers.Arrange(host, width, height);

        using var drawn = new SkUiTestSurface(root, width, height);
        using var hosted = new SkUiTestSurface(host, width, height);
        var expected = drawn.Frame().Pixels;
        Assert.Equal(expected, hosted.Frame().Pixels);
        // Something was drawn: a red thumb at the start value.
        var along = rightToLeft ? width - X(20) : X(20);
        var thumb = orientation == StackOrientation.Vertical ? drawn.Bitmap.GetPixel(16, (int)(220 - X(20))) : drawn.Bitmap.GetPixel((int)along, 16);
        Assert.Equal(SKColors.Red, thumb);
    }

    private sealed class RangeModel : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs LowChanged = new(nameof(Low));

        public double Low
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, LowChanged);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>The default look, remembering where it drew focus rings.</summary>
    private sealed class RingLook : DefaultSkUiLook
    {
        public List<SKRect> Rings { get; } = [];

        protected override void DrawFocusRingCore(SKCanvas canvas, SkUiFocusRingPaint ring)
        {
            Rings.Add(ring.Bounds);
            base.DrawFocusRingCore(canvas, ring);
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public void TheFocusRingSurroundsTheThumbTheKeysMove(bool core, bool vertical, bool rightToLeft)
    {
        var look = new RingLook();
        var orientation = vertical ? StackOrientation.Vertical : StackOrientation.Horizontal;
        var skui = new SkUiRangeSlider { Maximum = 100, RangeStart = 25, RangeEnd = 75, Orientation = orientation, Look = look };
        var node = new SkUiCoreRangeSlider().SetMaximum(100).SetRangeEnd(75).SetRangeStart(25).SetOrientation(orientation);
        node.SetLook(look);
        var root = new SkUiContentView
        {
            Content = core ? new SkUiCoreHost().SetContent(node) : skui,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
        using var surface = new SkUiTestSurface(root, vertical ? 40 : 220, vertical ? 220 : 40);
        surface.Frame(0);
        Assert.Empty(look.Rings);

        // Where the thumb at a value is drawn: its center along the slider.
        double Center(double value)
        {
            var at = look.SliderThumbTravelInset + (220 - 2 * look.SliderThumbTravelInset) * value / 100;
            return vertical || rightToLeft ? 220 - at : at;
        }

        void RingAt(double value)
        {
            var ring = Assert.Single(look.Rings);
            Assert.Equal(Center(value), vertical ? ring.MidY : ring.MidX, 1);
            Assert.True(ring.Width < 60 && ring.Height < 60, $"{ring}"); // the thumb, not the slider
            Assert.True(ring.Left >= 0 && ring.Top >= 0 && ring.Right <= root.Width && ring.Bottom <= root.Height, $"{ring}");
            look.Rings.Clear();
        }

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        surface.Frame(16);
        RingAt(25);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        surface.Frame(32);
        RingAt(75);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.End));
        for (var frame = 0; frame < 30; frame++)
            surface.Frame(48 + frame * 16);
        look.Rings.RemoveRange(0, look.Rings.Count - 1);
        RingAt(100);

        SkUiFocusManager.NotePointerInput(); // a pointer press hides it
        surface.Frame(1000);
        Assert.Empty(look.Rings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFocusRingHasTheShapeOfAHandleThatIsNotRound(bool vertical)
    {
        // Material 3's handle is a bar across the track, 4 × 44: the ring lies across it too, whichever way the track runs.
        var rings = new List<SKRect>();
        var look = new AndroidMaterial3SkUiLook { FocusRingPainter = (_, ring) => rings.Add(ring.Bounds) };
        var slider = new SkUiRangeSlider
        {
            Maximum = 100, RangeStart = 25, RangeEnd = 75, Look = look, Orientation = vertical ? StackOrientation.Vertical : StackOrientation.Horizontal
        };
        var root = new SkUiContentView { Content = slider };
        using var surface = new SkUiTestSurface(root, vertical ? 60 : 220, vertical ? 220 : 60);
        surface.Frame(0);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        surface.Frame(16);
        var bounds = Assert.Single(rings);
        Assert.Equal(vertical ? 50 : 10, bounds.Width, 1);
        Assert.Equal(vertical ? 10 : 50, bounds.Height, 1);
    }
}
