using MauiSkiaUi.Core;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The pace of a held − or + button, the same on steppers and numeric entries: the look's delay, then repeats that come sooner and
/// sooner down to the look's minimum, starting over with every press.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class StepRepeatTests
{
    private const double ToleranceMs = 0.01;

    // Holds the one timer a held button runs and records its delays.
    private sealed class RepeatTimer : IDisposable
    {
        private Action? _pending;

        public readonly List<double> Delays = [];

        public RepeatTimer() => SkUiGestureSettings.Scheduler = (delay, action) =>
        {
            Delays.Add(delay.TotalMilliseconds);
            _pending = action;
            return new Handle(this, action);
        };

        public bool IsRunning => _pending is not null;

        public void Fire(int times = 1)
        {
            for (var i = 0; i < times; i++)
            {
                var action = _pending;
                _pending = null;
                action?.Invoke();
            }
        }

        public void Dispose() => SkUiGestureSettings.Scheduler = null;

        private sealed class Handle(RepeatTimer timer, Action action) : IDisposable
        {
            public void Dispose()
            {
                if (timer._pending == action)
                    timer._pending = null;
            }
        }
    }

    private sealed class PacedLook(double interval, double minimum) : DefaultSkUiLook
    {
        public override TimeSpan StepperRepeatInterval => TimeSpan.FromMilliseconds(interval);
        public override TimeSpan StepperMinimumRepeatInterval => TimeSpan.FromMilliseconds(minimum);
    }

    private static void WithLook(SkUiLook look, Action action)
    {
        var previous = SkUiLook.Current;
        try
        {
            SkUiLook.Current = look;
            action();
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    private static Point Center(SKRect rect) => new(rect.MidX, rect.MidY);

    private static (SkUiView Root, Point Plus, Func<double> Value) Stepper(bool core)
    {
        var button = SkUiLook.Current.StepperButtonSize;
        var root = new SkUiVerticalStackLayout();
        Func<double> value;
        if (core)
        {
            var stepper = new SkUiCoreStepper().SetMaximum(1000);
            value = () => stepper.Value;
            root.Children.Add(new SkUiCoreHost { HorizontalOptions = LayoutOptions.Start }.SetContent(stepper));
        }
        else
        {
            var stepper = new SkUiStepper { Maximum = 1000, HorizontalOptions = LayoutOptions.Start };
            value = () => stepper.Value;
            root.Children.Add(stepper);
        }
        SkUiTestHelpers.Arrange(root, 400, 200);
        return (root, new Point(button.Width * 1.5, button.Height / 2), value);
    }

    private static (SkUiView Root, Point Plus, Func<double> Value) Entry(bool core)
    {
        var root = new SkUiVerticalStackLayout();
        SkUiTextFieldModel model;
        Func<double> value;
        if (core)
        {
            var entry = new SkUiCoreNumericEntry<int>().SetRange(0, 1000).SetValue(0).SetButtonPlacement(SkUiStepButtonPlacement.End);
            (model, value) = (entry.Model, () => entry.Value ?? double.NaN);
            root.Children.Add(new SkUiCoreHost().SetContent(entry));
        }
        else
        {
            var entry = new SkUiNumericEntry<int> { Minimum = 0, Maximum = 1000, Value = 0, ButtonPlacement = SkUiStepButtonPlacement.End };
            (model, value) = (entry.Model, () => entry.Value ?? double.NaN);
            root.Children.Add(entry);
        }
        SkUiTestHelpers.Arrange(root, 300, 200);
        return (root, Center(model.StepButtonBounds().Item2), value);
    }

    private static void Press(SkUiView root, Point point, double atMs = 0) =>
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, point, TimeSpan.FromMilliseconds(atMs), Device: SkUiPointerDevice.Mouse));

    private static void Release(SkUiView root, Point point, double atMs) =>
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, point, TimeSpan.FromMilliseconds(atMs), Device: SkUiPointerDevice.Mouse));

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AHeldButtonSpeedsUpToTheMinimumAndStartsOverOnTheNextPress(bool entry, bool core) => WithLook(new PacedLook(100, 25), () =>
    {
        using var timer = new RepeatTimer();
        var (root, plus, value) = entry ? Entry(core) : Stepper(core);
        Press(root, plus);
        Assert.Equal(1, value());
        timer.Fire(20);
        // One step on the press and one per repeat: no value is skipped.
        Assert.Equal(21, value());
        Assert.Equal(400, timer.Delays[0], ToleranceMs);
        for (var i = 0; i < 14; i++)
            Assert.Equal(100 * Math.Pow(0.9, i), timer.Delays[i + 1], ToleranceMs);
        Assert.All(timer.Delays.Skip(15), delay => Assert.Equal(25, delay, ToleranceMs));
        Assert.Equal(21, timer.Delays.Count);

        Release(root, plus, 2000);
        Assert.False(timer.IsRunning);
        timer.Delays.Clear();
        Press(root, plus, 4000);
        timer.Fire(2);
        Assert.Equal(24, value());
        Assert.Equal([400, 100, 90], timer.Delays.Select(delay => Math.Round(delay, 2)));
        Release(root, plus, 5000);
    });

    [Theory]
    [InlineData(80, 80)]
    [InlineData(80, 200)]
    public void AMinimumThatIsNotBelowTheIntervalKeepsASteadyPace(double interval, double minimum) => WithLook(new PacedLook(interval, minimum), () =>
    {
        using var timer = new RepeatTimer();
        var (root, plus, _) = Stepper(core: false);
        Press(root, plus);
        timer.Fire(5);
        Assert.Equal([400, 80, 80, 80, 80, 80], timer.Delays);
        Release(root, plus, 2000);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AStepWhoseCommandDisablesTheEntryEndsTheRepeat(int repeats)
    {
        using var timer = new RepeatTimer();
        var (root, plus, value) = Entry(core: false);
        var entry = (SkUiNumericEntry<int>)((SkUiVerticalStackLayout)root).Children[0];
        entry.IncrementCommand = new Command(() => entry.IsEnabled = entry.Value <= repeats);
        Press(root, plus);
        timer.Fire(repeats);
        Assert.Equal(repeats + 1, value());
        Assert.False(entry.IsEnabled);
        Assert.False(timer.IsRunning);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public void AStepperDisabledByItsValueHandlerEndsTheRepeat(bool core, int repeats)
    {
        using var timer = new RepeatTimer();
        var (root, plus, value) = Stepper(core);
        var child = ((SkUiVerticalStackLayout)root).Children[0];
        Action<bool> enable;
        if (core)
        {
            var stepper = (SkUiCoreStepper)((SkUiCoreHost)child).Content!;
            stepper.ValueChanged += (_, _) => stepper.SetIsEnabled(stepper.Value <= repeats);
            enable = enabled => stepper.SetIsEnabled(enabled);
        }
        else
        {
            var stepper = (SkUiStepper)child;
            stepper.ValueChanged += (_, _) => stepper.IsEnabled = stepper.Value <= repeats;
            enable = enabled => stepper.IsEnabled = enabled;
        }
        Press(root, plus);
        timer.Fire(repeats);
        Assert.Equal(repeats + 1, value());
        Assert.False(timer.IsRunning);
        // The hold is over: enabled again with the button still down, it does not go on.
        enable(true);
        timer.Fire(3);
        Assert.Equal(repeats + 1, value());
    }

    [Fact]
    public void AStepperDisabledDuringAHoldLosesItsPressedLook()
    {
        SkUiStepperPaint? drawn = null;
        WithLook(new PacedLook(100, 25) { StepperPainter = (_, paint) => drawn = paint }, () =>
        {
            using var timer = new RepeatTimer();
            var stepper = new SkUiStepper { Maximum = 1000 };
            stepper.ValueChanged += (_, _) => stepper.IsEnabled = stepper.Value < 2;
            // In a layout, as on a page: disabling a surface's root would cancel its pointers anyway.
            var root = new SkUiVerticalStackLayout { Children = { stepper } };
            using var surface = new SkUiTestSurface(root, 300, 60);
            surface.Frame(0);
            Press(root, new Point(225, 10));
            Finish(0);
            Assert.Equal(1f, drawn!.Value.IncrementPressed);
            // The repeat disables it, the button still down.
            timer.Fire();
            Finish(2000);
            Assert.Equal((2d, 0f), (stepper.Value, drawn!.Value.IncrementPressed));

            // Runs the press or release transition to its end and draws.
            void Finish(double fromMs)
            {
                root.AnimationClock.Tick(TimeSpan.FromMilliseconds(fromMs));
                root.AnimationClock.Tick(TimeSpan.FromMilliseconds(fromMs + 1000));
                surface.Frame(fromMs + 1000);
            }
        });
    }
}
