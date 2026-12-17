using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.22 B10: pans with several fingers (<see cref="SkUiPanGestureRecognizer.TouchPoints"/>, MAUI's
/// <see cref="PanGestureRecognizer.TouchPoints"/>): when they start, run and end, and who gets the drag when the view or what is
/// around it has other gestures.
/// </summary>
public class MultiFingerPanTests
{
    private const double Size = 300;

    /// <summary>Fingers on a surface; each step moves them one after the other at one time, as Android and iOS deliver a frame.</summary>
    private sealed class Hand(ISkUiView root)
    {
        private readonly Dictionary<long, Point> _fingers = [];
        private double _time;

        public Hand Press(long finger, double x, double y)
        {
            _time += 5;
            _fingers[finger] = new Point(x, y);
            Send(finger, SkUiTouchAction.Pressed);
            return this;
        }

        /// <summary>Moves <paramref name="fingers"/> by the same distance, in steps.</summary>
        public Hand Move(double dx, double dy, int steps, params long[] fingers)
        {
            for (var step = 0; step < steps; step++)
            {
                _time += 10;
                foreach (var finger in fingers)
                {
                    _fingers[finger] = new Point(_fingers[finger].X + dx / steps, _fingers[finger].Y + dy / steps);
                    Send(finger, SkUiTouchAction.Moved);
                }
            }
            return this;
        }

        /// <summary>Moves finger 1 to the left and finger 2 to the right, in steps.</summary>
        public Hand Spread(double distance, int steps)
        {
            for (var step = 0; step < steps; step++)
            {
                _time += 10;
                _fingers[1] = new Point(_fingers[1].X - distance / steps, _fingers[1].Y);
                Send(1, SkUiTouchAction.Moved);
                _fingers[2] = new Point(_fingers[2].X + distance / steps, _fingers[2].Y);
                Send(2, SkUiTouchAction.Moved);
            }
            return this;
        }

        public Hand Release(params long[] fingers) => End(SkUiTouchAction.Released, fingers);

        public Hand Cancel(params long[] fingers) => End(SkUiTouchAction.Cancelled, fingers);

        private Hand End(SkUiTouchAction action, long[] fingers)
        {
            _time += 10;
            foreach (var finger in fingers)
            {
                Send(finger, action);
                _fingers.Remove(finger);
            }
            return this;
        }

        private void Send(long finger, SkUiTouchAction action) =>
            root.Touch(new(finger, action, _fingers[finger], TimeSpan.FromMilliseconds(_time)));
    }

    private static (Hand Hand, SkUiBox Box) Tree()
    {
        var box = new SkUiBox();
        var root = new SkUiContentView { Content = box };
        SkUiTestHelpers.Arrange(root, Size, Size);
        return (new Hand(root), box);
    }

    private static SkUiPanGestureRecognizer Pan(int touchPoints, List<SkUiPanUpdatedEventArgs> updates, SkUiPanAxis axis = SkUiPanAxis.Both)
    {
        var pan = new SkUiPanGestureRecognizer { TouchPoints = touchPoints, Axis = axis };
        pan.PanUpdated += (_, args) => updates.Add(args);
        return pan;
    }

    private static void AssertOnePan(List<SkUiPanUpdatedEventArgs> updates, double totalX, double totalY)
    {
        Assert.True(updates.Count >= 3);
        Assert.Equal(GestureStatus.Started, updates[0].Status);
        Assert.All(updates.Skip(1).SkipLast(1), update => Assert.Equal(GestureStatus.Running, update.Status));
        Assert.Equal(GestureStatus.Completed, updates[^1].Status);
        Assert.Equal((totalX, totalY), (Math.Round(updates[^1].TotalX, 3), Math.Round(updates[^1].TotalY, 3)));
    }

    [Fact]
    public void TouchPointsAreOneByDefaultAndAtLeastOne()
    {
        var pan = new SkUiPanGestureRecognizer();
        Assert.Equal(1, pan.TouchPoints);
        Assert.Throws<ArgumentOutOfRangeException>(() => pan.TouchPoints = 0);
        pan.TouchPoints = 2;
        Assert.Equal(2, pan.TouchPoints);
    }

    [Fact]
    public void TwoFingersPanByTheirMiddle()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        // The second finger rests: the middle moves half as far, and half as fast (100 DIPs in 100 ms).
        hand.Press(1, 50, 100).Press(2, 250, 100).Move(100, 60, 10, 1);
        Assert.Equal((50d, 30d), (Math.Round(updates[^1].TotalX, 3), Math.Round(updates[^1].TotalY, 3)));
        hand.Release(1);
        AssertOnePan(updates, 50, 30);
        Assert.InRange(updates[^1].VelocityX, 400, 550);
        hand.Release(2);
        Assert.Single(updates, update => update.Status == GestureStatus.Completed);
    }

    [Fact]
    public void ATwoFingerPanInsideTheSlopLeavesTheTapsToTheView()
    {
        var (hand, box) = Tree();
        var (updates, taps) = (new List<SkUiPanUpdatedEventArgs>(), 0);
        box.Gestures.Add(Pan(2, updates));
        box.Tapped += (_, _) => taps++;

        hand.Press(1, 100, 100).Move(150, 0, 5, 1).Release(1); // one finger: nobody's drag
        Assert.Equal((0, 0), (updates.Count, taps));
        hand.Press(1, 100, 100).Release(1);
        Assert.Equal((0, 1), (updates.Count, taps));
        hand.Press(1, 100, 100).Press(2, 200, 100).Release(2).Release(1);
        Assert.Equal((0, 2), (updates.Count, taps));
    }

    [Fact]
    public void AThirdFingerHoldsThePanBackUntilItLiftsAndIsIgnoredOnceItRuns()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        hand.Press(1, 50, 100).Press(2, 100, 100).Press(3, 150, 100).Move(40, 0, 4, 1, 2, 3);
        Assert.Empty(updates);
        // Two fingers again: totals count from here.
        hand.Release(3).Move(50, 0, 5, 1, 2);
        Assert.Equal(GestureStatus.Started, updates[0].Status);
        hand.Press(3, 250, 200).Move(0, 60, 5, 3).Release(3).Move(10, 0, 1, 1, 2).Release(1, 2);
        AssertOnePan(updates, 60, 0);
    }

    [Fact]
    public void AFingerPutBackPansAgain()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        hand.Press(1, 50, 100).Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1);
        AssertOnePan(updates, 50, 0);
        updates.Clear();
        hand.Move(0, 50, 5, 2);
        Assert.Empty(updates);
        hand.Press(1, 50, 100).Move(0, 40, 4, 1, 2).Release(2, 1);
        AssertOnePan(updates, 0, 40);
    }

    [Fact]
    public void ACancelledFingerCancelsThePanOnce()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        hand.Press(1, 50, 100).Press(2, 150, 100).Move(50, 0, 5, 1, 2).Cancel(1, 2);
        Assert.Equal(GestureStatus.Canceled, updates[^1].Status);
        Assert.Single(updates, update => update.Status == GestureStatus.Canceled);

        updates.Clear();
        hand.Press(1, 50, 100).Press(2, 150, 100).Cancel(1, 2); // not started
        Assert.Empty(updates);
    }

    [Fact]
    public void AHandlerDisablingTheViewAsThePanStartsGetsNothingAfterCanceled()
    {
        var (hand, box) = Tree();
        var statuses = new List<GestureStatus>();
        var pan = new SkUiPanGestureRecognizer { TouchPoints = 2 };
        pan.PanUpdated += (_, args) =>
        {
            statuses.Add(args.Status);
            if (args.Status == GestureStatus.Started)
                box.IsEnabled = false;
        };
        box.Gestures.Add(pan);

        hand.Press(1, 50, 100).Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1, 2);
        Assert.Equal([GestureStatus.Started, GestureStatus.Canceled], statuses);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AOneFingerPanOfTheViewWaitsForTheSecondFingersPan(bool custom)
    {
        var (hand, box) = Tree();
        var (one, two) = (new List<SkUiPanUpdatedEventArgs>(), new List<SkUiPanUpdatedEventArgs>());
        if (custom)
            box.Gestures.Add(Pan(1, one));
        else
            box.PanUpdated += (_, args) => one.Add(args);
        box.Gestures.Add(Pan(2, two));

        // The first finger is past the slop before the second one's sample arrives.
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(90, 0, 3, 1, 2).Release(1, 2);
        AssertOnePan(two, 90, 0);
        Assert.Empty(one);

        two.Clear();
        hand.Press(1, 50, 100).Move(50, 0, 5, 1);
        Assert.Equal(GestureStatus.Started, one[0].Status);
        hand.Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1, 2); // a one-finger pan that started keeps the gesture
        AssertOnePan(one, 100, 0);
        Assert.Empty(two);
    }

    [Fact]
    public void AOneFingerPanAloneStillRunsWithASecondFingerDown()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.PanUpdated += (_, args) => updates.Add(args);

        hand.Press(1, 50, 100).Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1, 2);
        AssertOnePan(updates, 50, 0);
    }

    [Fact]
    public void PansOfTwoAndThreeFingersShareAView()
    {
        var (hand, box) = Tree();
        var (two, three) = (new List<SkUiPanUpdatedEventArgs>(), new List<SkUiPanUpdatedEventArgs>());
        box.Gestures.Add(Pan(2, two));
        box.Gestures.Add(Pan(3, three));

        hand.Press(1, 50, 100).Press(2, 100, 100).Press(3, 150, 100).Move(60, 0, 3, 1, 2, 3).Release(1, 2, 3);
        AssertOnePan(three, 60, 0);
        Assert.Empty(two);

        three.Clear();
        hand.Press(1, 50, 100).Press(2, 100, 100).Move(60, 0, 3, 1, 2).Release(1, 2);
        AssertOnePan(two, 60, 0);
        Assert.Empty(three);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(20)]
    public void WithAPinchFingersTogetherPanAndApartPinch(int steps)
    {
        var (hand, box) = Tree();
        var pans = new List<SkUiPanUpdatedEventArgs>();
        var pinches = new List<SkUiPinchUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, pans));
        box.PinchUpdated += (_, args) => pinches.Add(args);
        box.PanUpdated += (_, _) => Assert.Fail("the one-finger pan waits");

        // Fast steps: the first finger's sample alone changes the distance by more than the slop, and turns the fingers.
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(90, 0, steps, 1, 2).Release(1, 2);
        AssertOnePan(pans, 90, 0);
        pans.Clear();
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(0, 90, steps, 1, 2).Release(1, 2);
        AssertOnePan(pans, 0, 90);
        Assert.Empty(pinches);

        pans.Clear();
        hand.Press(1, 100, 100).Press(2, 200, 100).Spread(50, steps).Release(1, 2);
        Assert.Empty(pans);
        Assert.Equal(GestureStatus.Started, pinches[0].Status);
        Assert.Equal(2, pinches.Last(pinch => pinch.Status == GestureStatus.Running).TotalScale, 3);

        // One finger resting (no samples) while the other moves away is a pinch too.
        pinches.Clear();
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(100, 0, 10, 2).Release(1, 2);
        Assert.Empty(pans);
        Assert.Equal(GestureStatus.Started, pinches[0].Status);
        Assert.Equal(GestureStatus.Completed, pinches[^1].Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PansAndPinchesPastBothThresholdsInOneRoundDoNotDependOnTheirOrder(bool panFirst)
    {
        var (hand, box) = Tree();
        var (pans, pinches) = (0, 0);
        var pan = new PanGestureRecognizer { TouchPoints = 2 };
        pan.PanUpdated += (_, args) => pans += args.StatusType == GestureStatus.Started ? 1 : 0;
        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += (_, args) => pinches += args.Status == GestureStatus.Started ? 1 : 0;
        box.GestureRecognizers.Add(panFirst ? pan : pinch);
        box.GestureRecognizers.Add(panFirst ? pinch : pan);

        // One finger rests: the fingers move apart by 25 a round, their middle by 12.5.
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(100, 0, 4, 2).Release(1, 2);
        Assert.Equal((0, 1), (pans, pinches));
        // Around the resting finger.
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(0, 100, 4, 2).Release(1, 2);
        Assert.Equal((0, 2), (pans, pinches));
        // Together, the second finger by 12 more than the first.
        hand.Press(1, 50, 100).Press(2, 150, 100);
        hand.Move(40, 0, 1, 1).Move(52, 0, 1, 2).Release(1, 2);
        Assert.Equal((1, 2), (pans, pinches));
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(100, 30)]
    [InlineData(46, 0)] // the pinch's line changes by more than the three fingers' middle moves, by less than its own two's
    public void AThreeFingerPanWithAPinchStartsThoughFingersLag(double second, double third)
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(3, updates));
        box.PinchUpdated += (_, _) => Assert.Fail("the pinch's two fingers move together");

        hand.Press(1, 50, 100).Press(2, 100, 100).Press(3, 150, 100);
        for (var step = 0; step < 10; step++)
        {
            if (third > 0)
                hand.Move(third / 10, 0, 1, 3);
            hand.Move(10, 0, 1, 1).Move(second / 10, 0, 1, 2);
        }
        hand.Release(1, 2, 3);
        AssertOnePan(updates, Math.Round((100 + second + third) / 3, 3), 0);
    }

    /// <summary>A vertical scroller with a 300 × 200 box on top of its content.</summary>
    private static (Hand Hand, SkUiScrollView Scroll, SkUiBox Box) Scroller()
    {
        var box = new SkUiBox { HeightRequest = 200 };
        var scroll = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { box, new SkUiBox { HeightRequest = 1000 } } } };
        SkUiTestHelpers.Arrange(scroll, Size, Size);
        return (new Hand(scroll), scroll, box);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(20)]
    public void AScrollerAroundLeavesTwoFingersToThePan(int steps)
    {
        var (hand, scroll, box) = Scroller();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        hand.Press(1, 100, 180).Press(2, 200, 180).Move(0, -80, steps, 1, 2).Release(1, 2);
        AssertOnePan(updates, 0, -80);
        Assert.Equal(0, scroll.ScrollY);

        updates.Clear();
        hand.Press(1, 100, 180).Move(0, -80, 10, 1);
        Assert.Equal(80, scroll.ScrollY, 3); // one finger scrolls
        hand.Press(2, 200, 100).Move(0, -20, 2, 1, 2).Release(1, 2);
        Assert.Empty(updates);
    }

    [Fact]
    public void AScrollerThatWaitedScrollsWithoutAJumpOnceAFingerLifts()
    {
        var (hand, scroll, box) = Scroller();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        // The middle stays: no pan, and the scroller waits.
        hand.Press(1, 100, 100).Press(2, 200, 100);
        for (var step = 0; step < 5; step++)
            hand.Move(0, -10, 1, 1).Move(0, 10, 1, 2);
        Assert.Empty(updates);
        Assert.Equal(0, scroll.ScrollY);
        hand.Release(2).Move(0, -30, 10, 1);
        Assert.Empty(updates);
        Assert.InRange(scroll.ScrollY, 30, 30 + SkUiGestureSettings.TouchSlop); // not the 50 moved while it waited
    }

    [Fact]
    public void AScrollerTakesTwoFingersDraggedAcrossThePansAxis()
    {
        var (hand, scroll, box) = Scroller();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates, SkUiPanAxis.Horizontal));

        hand.Press(1, 100, 180).Press(2, 200, 180).Move(0, -100, 20, 1, 2).Release(1, 2);
        Assert.Empty(updates);
        Assert.InRange(scroll.ScrollY, 60, 100);

        scroll.ScrollTo(0, 0);
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(100, 0, 20, 1, 2).Release(1, 2);
        AssertOnePan(updates, 100, 0);
    }

    [Fact]
    public void AScrollerInsideTheViewKeepsItsDrags()
    {
        var scroll = new SkUiScrollView { Content = new SkUiBox { HeightRequest = 1000 } };
        var root = new SkUiContentView { Content = scroll };
        var updates = new List<SkUiPanUpdatedEventArgs>();
        root.Gestures.Add(Pan(2, updates));
        SkUiTestHelpers.Arrange(root, Size, Size);

        new Hand(root).Press(1, 100, 180).Press(2, 200, 180).Move(0, -80, 10, 1, 2).Release(1, 2);
        Assert.Empty(updates);
        Assert.Equal(80, scroll.ScrollY, 3);
    }

    [Fact]
    public void ASwipeOfTheViewWaits()
    {
        var (hand, box) = Tree();
        var (updates, swipes) = (new List<SkUiPanUpdatedEventArgs>(), 0);
        box.Gestures.Add(Pan(2, updates));
        box.Swiped += (_, _) => swipes++;

        hand.Press(1, 50, 100).Press(2, 150, 100).Move(120, 0, 4, 1, 2).Release(1, 2);
        AssertOnePan(updates, 120, 0);
        Assert.Equal(0, swipes);
        hand.Press(1, 50, 100).Move(120, 0, 4, 1).Release(1);
        Assert.Equal(1, swipes);
    }

    [Fact]
    public void PullToRefreshAndASwipeViewAroundWait()
    {
        var box = new SkUiBox();
        var swipe = new SkUiSwipeView { Content = box, LeftItems = new SwipeItems { new SwipeItem { Text = "Pin" } } };
        var refreshes = 0;
        var refresh = new SkUiRefreshView { Content = swipe };
        refresh.Refreshing += (_, _) => refreshes++;
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));
        var opened = 0;
        swipe.SwipeStarted += (_, _) => opened++;
        SkUiTestHelpers.Arrange(refresh, Size, Size);
        var hand = new Hand(refresh);

        hand.Press(1, 50, 50).Press(2, 150, 50).Move(0, 200, 10, 1, 2).Release(1, 2);
        AssertOnePan(updates, 0, 200);
        updates.Clear();
        hand.Press(1, 50, 50).Press(2, 150, 50).Move(120, 0, 5, 1, 2).Release(1, 2);
        AssertOnePan(updates, 120, 0);
        Assert.Equal((0, 0), (refreshes, opened));

        hand.Press(1, 50, 50).Move(120, 0, 5, 1).Release(1);
        Assert.Equal(1, opened);
        swipe.Close(false);
        hand.Press(1, 50, 50).Move(0, 240, 10, 1).Release(1);
        Assert.Equal(1, refreshes);
    }

    /// <summary>Both fingers move by the same distance towards each other, so their middle stays, then the second lifts and the first moves on by 1.</summary>
    private static void WaitThenLift(Hand hand, double dx, double dy)
    {
        hand.Press(1, 80, 80).Press(2, 80 + (dx == 0 ? 100 : dx), 80 + dy);
        for (var step = 0; step < 10; step++)
            hand.Move(dx / 10, dy / 10, 1, 1).Move(-dx / 10, -dy / 10, 1, 2);
        hand.Release(2).Move(dx == 0 ? 0 : 1, dy == 0 ? 0 : 1, 1, 1).Release(1);
    }

    [Fact]
    public void WhatMovesWhileADragWaitsDoesNotCount()
    {
        var box = new SkUiBox();
        var swipe = new SkUiSwipeView { Content = box, LeftItems = new SwipeItems { new SwipeItem { Text = "Pin" } } };
        var refresh = new SkUiRefreshView { Content = swipe };
        var events = new List<string>();
        refresh.Refreshing += (_, _) => events.Add("refresh");
        swipe.SwipeStarted += (_, _) => events.Add("swipe view");
        box.Gestures.Add(new SkUiPanGestureRecognizer { TouchPoints = 2 });
        SkUiTestHelpers.Arrange(refresh, Size, Size);
        WaitThenLift(new Hand(refresh), 0, 200);
        WaitThenLift(new Hand(refresh), 100, 0);
        Assert.Empty(events);

        var (hand, own) = Tree();
        own.Gestures.Add(new SkUiPanGestureRecognizer { TouchPoints = 2 });
        own.PanUpdated += (_, args) => events.Add($"pan {args.Status}");
        own.Swiped += (_, _) => events.Add("swipe");
        WaitThenLift(hand, 100, 0);
        Assert.Empty(events);
    }

    /// <summary>
    /// Two fingers rest, or move fast in opposite directions (their middle stays, so drags wait), then the second lifts and the
    /// first moves on slowly by 12 and lifts.
    /// </summary>
    private static void HoldThenDrag(Hand hand, bool fast, double x, double y)
    {
        var start = new Point(150 - 90 * x, 150 - 90 * y);
        hand.Press(1, start.X, start.Y).Press(2, 150 + 60 * x + 40 * y, 150 + 60 * y + 40 * x);
        for (var step = 0; step < 3; step++)
            hand.Move(fast ? 45 * x : 0, fast ? 45 * y : 0, 1, 1).Move(fast ? -45 * x : 0, fast ? -45 * y : 0, 1, 2);
        hand.Release(2).Move(12 * x, 12 * y, 3, 1).Release(1);
    }

    [Fact]
    public void TheVelocityOfADragThatWaitedIsThatOfTheDragAlone()
    {
        double PanVelocity(bool fast)
        {
            var (hand, box) = Tree();
            var updates = new List<SkUiPanUpdatedEventArgs>();
            box.Gestures.Add(Pan(2, []));
            box.Gestures.Add(Pan(1, updates));
            HoldThenDrag(hand, fast, 0, -1);
            Assert.Equal(GestureStatus.Completed, updates[^1].Status);
            return updates[^1].VelocityY;
        }

        double Scrolled(bool fast)
        {
            var box = new SkUiBox { HeightRequest = 300 };
            var scroll = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { box, new SkUiBox { HeightRequest = 3000 } } } };
            box.Gestures.Add(Pan(2, []));
            using var surface = new SkUiTestSurface(scroll, (int)Size, (int)Size);
            surface.Frame(0);
            HoldThenDrag(new Hand(scroll), fast, 0, -1);
            surface.Frame(1000);
            surface.Frame(9000);
            Assert.False(scroll.IsMotionRunning);
            return scroll.ScrollY;
        }

        int Swipes(bool fast)
        {
            var (hand, box) = Tree();
            var swipes = 0;
            box.Gestures.Add(Pan(2, []));
            box.Swiped += (_, _) => swipes++;
            HoldThenDrag(hand, fast, 1, 0);
            return swipes;
        }

        // The resting hold's samples are in the window too: they only slow the drag down.
        Assert.InRange(PanVelocity(fast: true), -300, PanVelocity(fast: false));
        Assert.InRange(Scrolled(fast: true), 12, Scrolled(fast: false) * 2.5);
        Assert.Equal((0, 0), (Swipes(fast: false), Swipes(fast: true)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShortSlowDragOfASwipeViewThatWaitedDoesNotOpenIt(bool fast)
    {
        var box = new SkUiBox();
        var swipe = new SkUiSwipeView { Content = box, LeftItems = new SwipeItems { new SwipeItem { Text = "Pin" } } };
        var ended = new List<bool>();
        swipe.SwipeEnded += (_, args) => ended.Add(args.IsOpen);
        box.Gestures.Add(Pan(2, []));
        SkUiTestHelpers.Arrange(swipe, Size, Size);
        HoldThenDrag(new Hand(swipe), fast, 1, 0);
        Assert.Equal([false], ended);
    }

    [Fact]
    public void DragsAroundWaitWhileAFurtherFingerIsDown()
    {
        var (hand, scroll, box) = Scroller();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(2, updates));

        hand.Press(1, 50, 180).Press(2, 100, 180).Press(3, 150, 180).Move(0, -40, 4, 1, 2, 3);
        Assert.Empty(updates);
        Assert.Equal(0, scroll.ScrollY);
        hand.Release(3).Move(0, -50, 5, 1, 2).Release(1, 2);
        AssertOnePan(updates, 0, -50);
        Assert.Equal(0, scroll.ScrollY);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    public void APanTakesAnyNumberOfFingers(int count)
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(count, updates));
        var fingers = Enumerable.Range(1, count).Select(finger => (long)finger).ToArray();
        foreach (var finger in fingers)
            hand.Press(finger, 5 * finger, 100);
        hand.Move(50, 0, 1, fingers); // starts within the first round
        Assert.Equal(GestureStatus.Started, updates.FirstOrDefault()?.Status);
        hand.Release(fingers);
        Assert.Equal((GestureStatus.Completed, 50d), (updates[^1].Status, Math.Round(updates[^1].TotalX, 3)));
    }

    [Fact]
    public void AHugeNumberOfTouchPointsReservesNothing()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        box.Gestures.Add(Pan(int.MaxValue, updates));
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1, 2);
        Assert.Empty(updates);
    }

    [Fact]
    public void ACalendarsPageLeavesTwoFingersToThePan()
    {
        var calendar = new SkUiCalendar { DisplayDate = new DateTime(2026, 12, 17) };
        var updates = new List<SkUiPanUpdatedEventArgs>();
        calendar.Gestures.Add(Pan(2, updates));
        SkUiTestHelpers.Arrange(calendar, Size, Size);
        var hand = new Hand(calendar);

        hand.Press(1, 150, 150).Press(2, 250, 150).Move(-140, 0, 7, 1, 2).Release(1, 2);
        AssertOnePan(updates, -140, 0);
        Assert.Equal(12, calendar.DisplayDate.Month);
        hand.Press(1, 250, 150).Move(-200, 0, 10, 1).Release(1);
        Assert.Equal(1, calendar.DisplayDate.Month);
    }

    [Fact]
    public void ACoreNodePansWithTwoFingersInsideACoreScroller()
    {
        var updates = new List<SkUiPanUpdatedEventArgs>();
        var box = new SkUiCoreBox().SetHeight(200).AddGestureRecognizer(Pan(2, updates));
        var scroll = new SkUiCoreScrollView();
        scroll.SetContent(new SkUiCoreVerticalStackLayout().Add(box).Add(new SkUiCoreBox().SetHeight(1000)));
        var host = new SkUiCoreHost().SetContent(scroll);
        SkUiTestHelpers.Arrange(host, Size, Size);

        new Hand(host).Press(1, 100, 180).Press(2, 200, 180).Move(0, -80, 10, 1, 2).Release(1, 2);
        AssertOnePan(updates, 0, -80);
        Assert.Equal(0, scroll.ScrollY);
    }

    [Fact]
    public void AChangeOfTouchPointsAppliesToTheNextGesture()
    {
        var (hand, box) = Tree();
        var updates = new List<SkUiPanUpdatedEventArgs>();
        var pan = Pan(1, updates);
        box.Gestures.Add(pan);

        hand.Press(1, 50, 100);
        pan.TouchPoints = 2;
        hand.Press(2, 150, 100).Move(50, 0, 5, 1).Release(1, 2);
        AssertOnePan(updates, 50, 0);

        updates.Clear();
        hand.Press(1, 50, 100).Move(50, 0, 5, 1);
        Assert.Empty(updates);
        pan.TouchPoints = 1;
        hand.Press(2, 150, 100).Move(50, 0, 5, 1, 2).Release(1, 2);
        AssertOnePan(updates, 50, 0);

        updates.Clear();
        hand.Press(1, 50, 100).Move(50, 0, 5, 1).Release(1);
        AssertOnePan(updates, 50, 0);
    }

    [Fact]
    public void MovesOfWaitingFingersAllocateNothing()
    {
        var (_, scroll, box) = Scroller();
        box.Gestures.Add(new SkUiPanGestureRecognizer { TouchPoints = 2 });
        box.Gestures.Add(new SkUiPanGestureRecognizer());
        void Finger(long id, SkUiTouchAction action, double x, double y, double ms) => scroll.Touch(new(id, action, new Point(x, y), TimeSpan.FromMilliseconds(ms)));
        Finger(1, SkUiTouchAction.Pressed, 50, 100, 0);
        Finger(2, SkUiTouchAction.Pressed, 250, 100, 0);

        // Each finger past the slop, the middle where it was: every drag asks whether it waits.
        void Step(int round)
        {
            var y = round % 2 == 0 ? 20 : -20;
            Finger(1, SkUiTouchAction.Moved, 50, 100 + y, 10 + round * 10);
            Finger(2, SkUiTouchAction.Moved, 250, 100 - y, 10 + round * 10);
        }
        for (var round = 0; round < 20; round++) Step(round);
        var fewest = long.MaxValue;
        for (var batch = 0; batch < 3 && fewest > 0; batch++)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var round = 20; round < 120; round++) Step(round + batch * 100);
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - allocated);
        }
        Assert.Equal(0, fewest);
        Assert.Equal(0, scroll.ScrollY);
    }

    [Fact]
    public void AMauiPanWithTwoTouchPointsReportsItsStatusesTotalsAndOneId()
    {
        var (hand, box) = Tree();
        var updates = new List<PanUpdatedEventArgs>();
        var pan = new PanGestureRecognizer { TouchPoints = 2 };
        pan.PanUpdated += (sender, args) =>
        {
            Assert.Same(box, sender);
            updates.Add(args);
        };
        box.GestureRecognizers.Add(pan);

        hand.Press(1, 50, 100).Move(50, 0, 5, 1).Release(1);
        Assert.Empty(updates);
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(80, 40, 8, 1, 2).Release(2, 1);
        Assert.Equal(GestureStatus.Started, updates[0].StatusType);
        Assert.All(updates.Skip(1).SkipLast(1), update => Assert.Equal(GestureStatus.Running, update.StatusType));
        Assert.Equal(GestureStatus.Completed, updates[^1].StatusType);
        Assert.Equal((80d, 40d), (Math.Round(updates[^2].TotalX, 3), Math.Round(updates[^2].TotalY, 3)));
        var first = Assert.Single(updates.Select(update => update.GestureId).Distinct());

        updates.Clear();
        hand.Press(1, 50, 100).Press(2, 150, 100).Move(0, 50, 5, 1, 2).Cancel(1, 2);
        Assert.Equal(GestureStatus.Canceled, updates[^1].StatusType);
        Assert.NotEqual(first, Assert.Single(updates.Select(update => update.GestureId).Distinct()));

        // Bindable: the next gesture follows a change.
        updates.Clear();
        pan.TouchPoints = 1;
        hand.Press(1, 50, 100).Move(50, 0, 5, 1).Release(1);
        Assert.Equal(GestureStatus.Completed, updates[^1].StatusType);
        updates.Clear();
        pan.TouchPoints = 3;
        hand.Press(1, 50, 100).Press(2, 100, 100).Move(50, 0, 5, 1, 2).Release(1, 2);
        Assert.Empty(updates);
        hand.Press(1, 50, 100).Press(2, 100, 100).Press(3, 150, 100).Move(50, 0, 5, 1, 2, 3).Release(1, 2, 3);
        Assert.Equal(GestureStatus.Completed, updates[^1].StatusType);
    }

    [Fact]
    public void MauiPansWithoutTouchPointsAreNotRun()
    {
        Assert.True(SkUiMauiGestures.Runs(new PanGestureRecognizer { TouchPoints = 2 }));
        Assert.False(SkUiMauiGestures.Runs(new PanGestureRecognizer { TouchPoints = 0 }));
        var box = new SkUiBox { GestureRecognizers = { new PanGestureRecognizer { TouchPoints = 2 } } };
        Assert.False(SkUiMauiTaps.ReportUnsupported(box, native: false));
        box.GestureRecognizers.Add(new PanGestureRecognizer { TouchPoints = 0 });
        Assert.True(SkUiMauiTaps.ReportUnsupported(box, native: false));
    }
}
