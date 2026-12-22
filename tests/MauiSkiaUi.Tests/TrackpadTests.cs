using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Mouse and trackpad input the platform reports as whole gestures: the glide after a two-finger scroll, the pinch and, on the Mac,
/// the right click. The recognizers that feed them are UIKit's and only run on a device.
/// </summary>
public class TrackpadTests
{
    private static SkUiBox Box(double width, double height) =>
        new() { WidthRequest = width, HeightRequest = height, BackgroundColor = Colors.Gray };

    private static SkUiScrollController Scroller(SkUiScrollView view) => ((ISkUiScrollHost)view).Scroller;

    private static void Wheel(SkUiView root, Point point, double deltaY) =>
        root.Touch(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, point, WheelDelta: deltaY));

    /// <summary>A list 100 high over 200 of content, inside a page 200 high over 400.</summary>
    private static (SkUiScrollView Page, SkUiScrollView List) Nested()
    {
        var list = new SkUiScrollView { HeightRequest = 100, Content = Box(300, 200) };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { list, Box(300, 300) } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        return (page, list);
    }

    [Fact]
    public void AListGlidesWhenTheFingersLeaveTheTrackpad()
    {
        var (page, list) = Nested();
        var point = new Point(50, 50);
        Wheel(page, point, -20);
        Assert.False(Scroller(list).IsMoving);
        page.Router.WheelFling(point, 0, -1500);
        Assert.True(Scroller(list).IsMoving);
        Assert.False(Scroller(page).IsMoving);
        // The next scroll takes over from the glide.
        Wheel(page, point, -5);
        Assert.False(Scroller(list).IsMoving);
        Assert.Equal(25, list.ScrollY);
    }

    [Fact]
    public void FingersThatStoppedLeaveNoGlide()
    {
        var (page, list) = Nested();
        Wheel(page, new Point(50, 50), -20);
        page.Router.WheelFling(new Point(50, 50), 0, -5);
        Assert.False(Scroller(list).IsMoving);
        Assert.False(Scroller(page).IsMoving);
        Assert.Equal(20, list.ScrollY);
    }

    [Fact]
    public void AListAtItsEndLeavesTheGlideToThePage()
    {
        var (page, list) = Nested();
        Wheel(page, new Point(50, 50), -200);
        Assert.Equal(100, list.ScrollY);
        page.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.False(Scroller(list).IsMoving);
        Assert.True(Scroller(page).IsMoving);
    }

    [Fact]
    public void ANestedZoomViewDoesNotPassItsZoomOnAsAGlide()
    {
        var zoom = new SkUiZoomView { HeightRequest = 100, Content = Box(300, 100) };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { zoom, Box(300, 300) } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        Wheel(page, new Point(50, 50), -200);
        page.ScrollToAsync(0, 40, false);
        // Zooming in: up is also a way the page can scroll.
        page.Router.WheelFling(new Point(50, 20), 0, 1500);
        Assert.False(Scroller(page).IsMoving);
    }

    [Fact]
    public void ASingleStepSnapGoesOneItemFromWhereTheScrollStarted()
    {
        var stack = new SkUiVerticalStackLayout();
        for (var i = 0; i < 10; i++)
            stack.Children.Add(Box(300, 100));
        var list = new SkUiScrollView { SnapPointsType = SnapPointsType.MandatorySingle, Content = stack };
        SkUiTestHelpers.Arrange(list, 300, 100);
        Point? target = null;
        Scroller(list).SnapStarted += point => target = point;
        // Past the first item's end already: still the first snap point after the start, not the second.
        Wheel(list, new Point(50, 50), -120);
        list.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.Equal(new Point(0, 100), target);
        // The next gesture counts from where it starts.
        Scroller(list).StopMotion();
        list.ScrollToAsync(0, 300, false);
        Wheel(list, new Point(50, 50), -20);
        list.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.Equal(new Point(0, 400), target);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-8)]
    [InlineData(-200)] // fast enough to glide by itself
    public void AVerticalSwipeOverARowThatScrollsSidewaysGlidesThePage(double sideways)
    {
        var row = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal, HeightRequest = 100, SnapPointsType = SnapPointsType.MandatorySingle,
            Content = new SkUiHorizontalStackLayout { Children = { Box(300, 100), Box(300, 100), Box(300, 100) } }
        };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { row, Box(300, 600) } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        page.Router.WheelFling(new Point(50, 50), sideways, -1500);
        Assert.True(Scroller(page).IsMoving);
        Assert.False(Scroller(row).IsMoving);
        // Sideways it is the row that glides.
        Scroller(page).StopMotion();
        page.Router.WheelFling(new Point(50, 50), -1500, sideways);
        Assert.False(Scroller(page).IsMoving);
        Assert.True(Scroller(row).IsMoving);
    }

    [Theory]
    [InlineData(-8, -1500)] // the page's
    [InlineData(0, -1500)]
    [InlineData(-1500, -200)] // the row's
    public void ARowInACarouselLeavesTheCarouselWhereItIs(double velocityX, double velocityY)
    {
        var row = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, HeightRequest = 100, WidthRequest = 300, Content = Box(900, 100) };
        var carousel = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal, HeightRequest = 100, SnapPointsType = SnapPointsType.MandatorySingle,
            Content = new SkUiHorizontalStackLayout { Children = { row, Box(300, 100), Box(300, 100) } }
        };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { carousel, Box(300, 600) } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        page.Router.WheelFling(new Point(50, 50), velocityX, velocityY);
        var sideways = velocityX < velocityY;
        Assert.Equal((sideways, false, !sideways), (Scroller(row).IsMoving, Scroller(carousel).IsMoving, Scroller(page).IsMoving));
    }

    [Theory]
    [InlineData(600, 1300, -1500, 1500)] // on past several items: the next one from what shows
    [InlineData(600, 1300, -60, 1500)]
    [InlineData(600, 1300, 60, 1200)] // a slight move back on lift
    [InlineData(600, 880, 60, 600)]
    [InlineData(600, 880, -1500, 900)] // within one item: one from the start
    [InlineData(1800, 1100, 1500, 900)]
    [InlineData(1800, 1100, 60, 900)]
    [InlineData(1800, 1100, -60, 1200)]
    [InlineData(1800, 1520, 1500, 1500)]
    public void ASingleStepSnapAfterSeveralItemsCountsFromWhatShows(double from, double to, double velocity, double expected)
    {
        var stack = new SkUiHorizontalStackLayout();
        for (var i = 0; i < 10; i++)
            stack.Children.Add(Box(300, 100));
        var list = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, SnapPointsType = SnapPointsType.MandatorySingle, Content = stack };
        SkUiTestHelpers.Arrange(list, 300, 100);
        list.ScrollToAsync(from, 0, false);
        Point? target = null;
        Scroller(list).SnapStarted += point => target = point;
        for (var step = 0; step < 4; step++)
            list.Touch(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, new Point(50, 50), WheelDeltaX: (from - to) / 4) { IsTrackpadScroll = true });
        Assert.Equal(to, list.ScrollX);
        list.Router.WheelFling(new Point(50, 50), velocity, 0);
        Assert.Equal(new Point(expected, 0), target);
    }

    [Fact]
    public void AMostlySidewaysFlickGlidesAListWithNothingSidewaysAroundIt()
    {
        var list = new SkUiScrollView { Content = Box(300, 2000) };
        SkUiTestHelpers.Arrange(list, 300, 200);
        list.Router.WheelFling(new Point(50, 50), -1100, -1000);
        Assert.True(Scroller(list).IsMoving);
    }

    [Fact]
    public void AVerticalSwipeAtThePagesEndDoesNotTurnACarousel()
    {
        var carousel = new SkUiScrollView
        {
            Orientation = ScrollOrientation.Horizontal, HeightRequest = 100, SnapPointsType = SnapPointsType.MandatorySingle,
            Content = new SkUiHorizontalStackLayout { Children = { Box(300, 100), Box(300, 100) } }
        };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { carousel } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        page.Router.WheelFling(new Point(50, 50), -200, -1500);
        Assert.False(Scroller(carousel).IsMoving);
    }

    [Fact]
    public void AStraightTrackpadScrollOverARowThatScrollsSidewaysMovesThePage()
    {
        var row = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, HeightRequest = 100, Content = Box(900, 100) };
        var page = new SkUiScrollView { Content = new SkUiVerticalStackLayout { Children = { row, Box(300, 600) } } };
        SkUiTestHelpers.Arrange(page, 300, 200);
        var point = new Point(50, 50);
        page.Touch(new SkUiTouchEvent(0, SkUiTouchAction.Wheel, point, WheelDelta: -20) { IsTrackpadScroll = true });
        Assert.Equal((0, 20), (row.ScrollX, page.ScrollY));
        page.ScrollToAsync(0, 0, false);
        // A mouse wheel has no sideways of its own: it moves the row.
        Wheel(page, point, -20);
        Assert.Equal((20, 0), (row.ScrollX, page.ScrollY));
        // A row alone leaves the trackpad to what is around the surface.
        var alone = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = Box(900, 100) };
        SkUiTestHelpers.Arrange(alone, 300, 100);
        Assert.False(alone.Router.TakesWheel(point, 0, -20, isTrackpad: true));
        Assert.True(alone.Router.TakesWheel(point, 0, -20));
    }

    /// <summary>Items 100 high in a page 100 high that snaps item by item, the first one with content of its own.</summary>
    private static (SkUiScrollView Page, SkUiScrollView Inner, Func<Point?> Target) Snapping()
    {
        var inner = new SkUiScrollView { HeightRequest = 100, Content = Box(300, 150) };
        var stack = new SkUiVerticalStackLayout();
        for (var i = 0; i < 10; i++)
            stack.Children.Add(i == 5 ? inner : Box(300, 100));
        var page = new SkUiScrollView { SnapPointsType = SnapPointsType.MandatorySingle, Content = stack };
        SkUiTestHelpers.Arrange(page, 300, 100);
        Point? target = null;
        Scroller(page).SnapStarted += point => target = point;
        return (page, inner, () => target);
    }

    [Fact]
    public void AGlideHandedOnByAnInnerListSnapsFromWhereThePageIs()
    {
        var (page, inner, target) = Snapping();
        page.ScrollToAsync(0, 500, false);
        Wheel(page, new Point(50, 50), -200);
        Assert.Equal((50, 500), (inner.ScrollY, page.ScrollY));
        page.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.Equal(new Point(0, 600), target());
    }

    [Fact]
    public void AScrollFromCodeDuringATrackpadScrollMovesTheSnapsStart()
    {
        var (page, _, target) = Snapping();
        Wheel(page, new Point(50, 50), -20);
        page.ScrollToAsync(0, 300, false);
        Wheel(page, new Point(50, 50), -20);
        page.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.Equal(new Point(0, 400), target());
    }

    [Fact]
    public void AScrollAnchorsCorrectionMovesTheSnapsStart()
    {
        var (page, _, target) = Snapping();
        Wheel(page, new Point(50, 50), -20);
        Scroller(page).CorrectOffset(0, 200);
        page.Router.WheelFling(new Point(50, 50), 0, -1500);
        Assert.Equal(new Point(0, 300), target());
    }

    private static void Pinch(SkUiView root, Point point, params double[] steps)
    {
        var total = 1.0;
        root.Router.Pinch(GestureStatus.Started, point, 1, 1);
        foreach (var step in steps)
            root.Router.Pinch(GestureStatus.Running, point, step, total *= step);
        root.Router.Pinch(GestureStatus.Completed, point, 1, total);
    }

    [Fact]
    public void APinchZoomsAboutThePointer()
    {
        var content = new SkUiBox();
        var zoom = new SkUiZoomView { Content = content };
        SkUiTestHelpers.Arrange(zoom, 200, 100);
        Assert.True(zoom.Router.TakesPinch(new Point(150, 50)));
        Pinch(zoom, new Point(150, 50), 1.25, 1.6);
        Assert.Equal(2, zoom.ZoomScale, 3);
        Assert.Equal(-50, content.TranslationX, 1);
        Pinch(zoom, new Point(150, 50), 0.5);
        Assert.Equal(1, zoom.ZoomScale, 3);
    }

    [Fact]
    public void ACoreZoomViewTakesThePinchToo()
    {
        var zoom = new SkUiCoreZoomView();
        zoom.SetContent(new SkUiCoreBox());
        var host = new SkUiCoreHost().SetContent(zoom);
        SkUiTestHelpers.Arrange(host, 200, 100);
        Pinch(host, new Point(100, 50), 2);
        Assert.Equal(2, zoom.ZoomScale, 3);
    }

    [Fact]
    public void AMauiPinchRecognizerGetsTheSteps()
    {
        var box = Box(100, 100);
        var steps = new List<(GestureStatus Status, double Scale)>();
        var recognizer = new PinchGestureRecognizer();
        recognizer.PinchUpdated += (_, args) => steps.Add((args.Status, args.Scale));
        box.GestureRecognizers.Add(recognizer);
        var root = new SkUiVerticalStackLayout { Children = { box, Box(100, 100) } };
        SkUiTestHelpers.Arrange(root, 100, 200);
        Pinch(root, new Point(50, 50), 1.5);
        Assert.Equal([GestureStatus.Started, GestureStatus.Running, GestureStatus.Completed], steps.Select(step => step.Status));
        Assert.Equal(1.5, steps[1].Scale, 3);
        // Nothing there pinches: a native view around the surface gets it.
        Assert.False(root.Router.TakesPinch(new Point(50, 150)));
    }

    [Fact]
    public void APinchEndsWithTheViewThatLeaves()
    {
        var statuses = new List<GestureStatus>();
        var box = Box(100, 100);
        var recognizer = new PinchGestureRecognizer();
        recognizer.PinchUpdated += (_, args) => statuses.Add(args.Status);
        box.GestureRecognizers.Add(recognizer);
        var root = new SkUiVerticalStackLayout { Children = { box } };
        SkUiTestHelpers.Arrange(root, 100, 100);
        var point = new Point(50, 50);
        root.Router.Pinch(GestureStatus.Started, point, 1, 1);
        root.Children.Remove(box);
        root.Router.Pinch(GestureStatus.Running, point, 2, 2);
        root.Router.Pinch(GestureStatus.Completed, point, 1, 2);
        Assert.Equal([GestureStatus.Started, GestureStatus.Canceled], statuses);
    }

    [Fact]
    public void ADisabledZoomViewLeavesThePinch()
    {
        var zoom = new SkUiZoomView { Content = new SkUiBox(), IsEnabled = false };
        SkUiTestHelpers.Arrange(zoom, 200, 100);
        Assert.False(zoom.Router.TakesPinch(new Point(100, 50)));
        Pinch(zoom, new Point(100, 50), 2);
        Assert.Equal(1, zoom.ZoomScale);
    }

    [Fact]
    public void ARightClickDoesNotPressAButton()
    {
        var events = new List<string>();
        var button = new SkUiButton { Text = "Go", HeightRequest = 50 };
        button.Clicked += (_, _) => events.Add("clicked");
        var tapped = Box(100, 50);
        tapped.Tapped += (_, _) => events.Add("tapped");
        var root = new SkUiVerticalStackLayout { Children = { button, tapped } };
        root.GestureRecognizers.Add(new TapGestureRecognizer());
        SkUiTestHelpers.Arrange(root, 100, 100);
        Assert.False(root.Router.SecondaryClick(new Point(50, 25)));
        Assert.False(root.Router.SecondaryClick(new Point(50, 75)));
        Assert.Empty(events);
    }

    [Fact]
    public void ARightClickReachesTheMauiTapThatAsksForItPastAButton()
    {
        var events = new List<string>();
        var button = new SkUiButton { Text = "Go", HeightRequest = 50 };
        button.Clicked += (_, _) => events.Add("clicked");
        var card = new SkUiVerticalStackLayout { Children = { button } };
        card.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary, Command = new Command(() => events.Add("menu")) });
        var root = new SkUiVerticalStackLayout { Children = { card } };
        SkUiTestHelpers.Arrange(root, 100, 100);
        Assert.True(root.Router.SecondaryClick(new Point(50, 25)));
        Assert.Equal(["menu"], events);
        // An ordinary click is the button's as before.
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(50, 25), TimeSpan.Zero, Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, new Point(50, 25), TimeSpan.FromMilliseconds(50), Device: SkUiPointerDevice.Mouse));
        Assert.Equal(["menu", "clicked"], events);
    }

    [Fact]
    public void ARightClickOnAButtonRunsOnlyItsOwnMauiTapForIt()
    {
        var events = new List<string>();
        var button = new SkUiButton { Text = "Delete", HeightRequest = 50 };
        button.Clicked += (_, _) => events.Add("clicked");
        button.Tapped += (_, _) => events.Add("tapped");
        button.DoubleTapped += (_, _) => events.Add("double");
        button.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(SkUiButton.IsPressed)) events.Add("pressed"); };
        button.GestureRecognizers.Add(new TapGestureRecognizer { Buttons = ButtonsMask.Secondary, Command = new Command(() => events.Add("menu")) });
        var root = new SkUiVerticalStackLayout { Children = { button } };
        SkUiTestHelpers.Arrange(root, 100, 100);
        Assert.True(root.Router.SecondaryClick(new Point(50, 25)));
        Assert.Equal(["menu"], events);
        Assert.False(root.Router.HasActiveArenas);
    }

    [Fact]
    public void ADisabledButtonDoesNotTakeARightClick()
    {
        var button = new SkUiButton { Text = "Go", HeightRequest = 50, IsEnabled = false };
        var root = new SkUiVerticalStackLayout { Children = { button } };
        SkUiTestHelpers.Arrange(root, 100, 100);
        Assert.False(root.Router.SecondaryClick(new Point(50, 25)));
        Assert.False(root.Router.HasActiveArenas);
    }
}
