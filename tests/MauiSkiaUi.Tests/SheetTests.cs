using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// S3–S5 <see cref="SkUiSheet"/>: opening and closing on detents as render-thread motion, the scrim following the sheet, drags,
/// flings and the hand-off from a scroller inside, the dialog presentation, side sheets, and the modal pane (focus trap, Escape,
/// semantics).
/// </summary>
public class SheetTests
{
    private const int Width = 400;
    private const int Height = 800;
    private static long _pointer = 170_000;

    /// <summary>A page (a button filling it) with a sheet over it, both in a grid.</summary>
    private static SkUiGrid Page(out SkUiSheet sheet, out SkUiButton page, View? content = null)
    {
        page = new SkUiButton { Text = "Page", AutomationId = "PageButton" };
        sheet = new SkUiSheet { Content = content ?? new SkUiBox { HeightRequest = 200 } };
        return new SkUiGrid { Children = { page, sheet } };
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    /// <summary>A slow drag (no fling) from <paramref name="from"/> to <paramref name="to"/>, released after a pause.</summary>
    private static void Drag(SkUiView root, Point from, Point to, double startMs = 0, int steps = 6, double stepMs = 100, bool pause = true)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.FromMilliseconds(startMs)));
        for (var step = 1; step <= steps; step++)
        {
            var point = new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            root.Touch(new(id, SkUiTouchAction.Moved, point, TimeSpan.FromMilliseconds(startMs + step * stepMs)));
        }
        root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(startMs + steps * stepMs + (pause ? 300 : stepMs))));
    }

    /// <summary>Runs frames until the sheet's motions are done.</summary>
    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 120; frame++)
        {
            time += 16;
            surface.Frame(time);
        }
    }

    [Fact]
    public void DefaultsFollowTheBrief()
    {
        var sheet = new SkUiSheet();
        Assert.Equal(SkUiSheetEdge.Bottom, sheet.Edge);
        Assert.Equal([SkUiSheetDetent.Fraction(0.5), SkUiSheetDetent.Fraction(1)], sheet.Detents);
        Assert.NotSame(sheet.Detents, new SkUiSheet().Detents);
        Assert.Equal(0, sheet.SelectedDetentIndex);
        Assert.False(sheet.IsOpen);
        Assert.True(sheet.IsModal);
        Assert.Null(sheet.ScrimColor);
        Assert.True(sheet.DismissOnScrimTap);
        Assert.True(sheet.IsDragEnabled);
        Assert.True(sheet.HasGrabber);
        Assert.Equal(-1, sheet.CornerRadius);
        Assert.Equal(SkUiSheetPresentation.Sheet, sheet.Presentation);
        Assert.Null(sheet.Title);
        Assert.Null(sheet.Description);
        Assert.Null(sheet.Actions);
        Assert.Equal(BindingMode.TwoWay, SkUiSheet.IsOpenProperty.DefaultBindingMode);
        Assert.Equal(BindingMode.TwoWay, SkUiSheet.SelectedDetentIndexProperty.DefaultBindingMode);
    }

    [Fact]
    public void ClosedSheetDrawsNothingAndLetsPointersThrough()
    {
        var root = Page(out var sheet, out var page);
        var taps = 0;
        page.Clicked += (_, _) => taps++;
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame(0);
        Tap(root, new Point(200, 700));
        Assert.Equal(1, taps);
        Assert.Equal(0, sheet.Position);
    }

    [Fact]
    public async Task OpensToItsDetentOnTheRenderThreadAndCloses()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var opened = 0;
        var closed = new List<SkUiSheetClosedEventArgs>();
        sheet.Opened += (_, _) => opened++;
        sheet.Closed += (_, args) => closed.Add(args);

        var opening = sheet.OpenAsync();
        Assert.True(sheet.IsOpen);
        surface.Frame(time += 16);
        Assert.False(opening.IsCompleted);
        Assert.True(sheet.Position < 400);
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, opened);
        Assert.Equal(400, sheet.Position, 1); // half of the 800 the surface leaves
        Assert.Equal(0, sheet.SelectedDetentIndex);

        var closing = sheet.CloseAsync();
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, sheet.Position, 1);
        Assert.Single(closed);
        Assert.True(closed[0].IsDismissed);
        Assert.Null(closed[0].Result);
    }

    [Fact]
    public void SelectedDetentMovesTheOpenSheetAndDragsWriteItBack()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var changes = new List<(int, int)>();
        sheet.DetentChanged += (_, args) => changes.Add((args.PreviousIndex, args.CurrentIndex));
        sheet.IsOpen = true;
        Settle(surface, ref time);

        sheet.SelectedDetentIndex = 1;
        Settle(surface, ref time);
        Assert.Equal(800, sheet.Position, 1);

        // Dragged down to about half: rests on the half detent, which is written back.
        Drag(root, new Point(200, 100), new Point(200, 460), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(400, sheet.Position, 1);
        Assert.Equal(0, sheet.SelectedDetentIndex);
        Assert.Equal([(0, 1), (1, 0)], changes);
        Assert.True(sheet.IsOpen);
    }

    [Fact]
    public void DraggedAwayItClosesDismissed()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiSheetClosedEventArgs? closed = null;
        sheet.Closed += (_, args) => closed = args;
        sheet.IsOpen = true;
        Settle(surface, ref time);

        Drag(root, new Point(200, 450), new Point(200, 780), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(0, sheet.Position, 1);
        Assert.False(sheet.IsOpen);
        Assert.NotNull(closed);
        Assert.True(closed.IsDismissed);
    }

    [Fact]
    public void ScrimTapDismissesAndBlocksThePage()
    {
        var root = Page(out var sheet, out var page);
        var taps = 0;
        page.Clicked += (_, _) => taps++;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.DismissOnScrimTap = false;
        sheet.IsOpen = true;
        Settle(surface, ref time);

        Tap(root, new Point(200, 100)); // above the sheet: the scrim
        Assert.Equal(0, taps);
        Assert.True(sheet.IsOpen);
        Tap(root, new Point(200, 600)); // on the sheet
        Assert.Equal(0, taps);
        Assert.True(sheet.IsOpen);

        sheet.DismissOnScrimTap = true;
        Tap(root, new Point(200, 100));
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);
        Tap(root, new Point(200, 100));
        Assert.Equal(1, taps);
    }

    [Fact]
    public void ScrimOpacityFollowsTheSheetUpToTheLowestDetent()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var scrim = (SkUiView)sheet.SkiaChildren.First();
        var props = Rendering.SkUiRenderProps.Default;
        ((Rendering.ISkUiRenderable)scrim).GetRenderProps(ref props);
        Assert.NotNull(props.Links);
        Assert.Equal(1, props.EffectiveOpacity, 3);

        // Dragged halfway down to closed (held, not released): half the scrim.
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, 450), TimeSpan.FromMilliseconds(time)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 500), TimeSpan.FromMilliseconds(time + 100)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 650), TimeSpan.FromMilliseconds(time + 200)));
        props = Rendering.SkUiRenderProps.Default;
        ((Rendering.ISkUiRenderable)scrim).GetRenderProps(ref props);
        Assert.Equal(sheet.Position / 400, props.EffectiveOpacity, 2);
        Assert.InRange(sheet.Position, 150, 250);
        root.Touch(new(id, SkUiTouchAction.Cancelled, new Point(200, 650), TimeSpan.FromMilliseconds(time + 300)));
    }

    [Fact]
    public void ScrollerInsideHandsTheDragOverAtItsTop()
    {
        var list = new SkUiVerticalStackLayout();
        for (var row = 0; row < 40; row++)
            list.Children.Add(new SkUiBox { HeightRequest = 50 });
        var scroller = new SkUiScrollView { Content = list };
        var root = Page(out var sheet, out _, scroller);
        sheet.SelectedDetentIndex = 1;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Equal(800, sheet.Position, 1);

        // Up: the list scrolls (the sheet is at its top detent).
        Drag(root, new Point(200, 600), new Point(200, 300), startMs: time);
        Settle(surface, ref time);
        Assert.True(scroller.ScrollY > 200);
        Assert.Equal(800, sheet.Position, 1);

        // Down from the list's top: the list goes back to its top, then the sheet follows the finger.
        scroller.ScrollTo(0, 0);
        Drag(root, new Point(200, 300), new Point(200, 660), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(0, scroller.ScrollY, 1);
        Assert.Equal(400, sheet.Position, 1);
        Assert.Equal(0, sheet.SelectedDetentIndex);
    }

    [Fact]
    public void AFlingPassesTheMiddleDetent()
    {
        var root = Page(out var sheet, out _);
        sheet.Detents = [SkUiSheetDetent.Fraction(0.25), SkUiSheetDetent.Fraction(0.5), SkUiSheetDetent.Fraction(1)];
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Equal(200, sheet.Position, 1);

        Drag(root, new Point(200, 700), new Point(200, 500), startMs: time, steps: 4, stepMs: 10, pause: false);
        Settle(surface, ref time);
        Assert.Equal(800, sheet.Position, 1);
        Assert.Equal(2, sheet.SelectedDetentIndex);
    }

    [Fact]
    public void DragDisabledStillTakesPressesOnTheSheet()
    {
        var root = Page(out var sheet, out _);
        var scrimTaps = 0;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsDragEnabled = false;
        sheet.Closed += (_, _) => scrimTaps++;
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Drag(root, new Point(200, 450), new Point(200, 780), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(400, sheet.Position, 1);
        Tap(root, new Point(200, 600));
        Assert.True(sheet.IsOpen);
        Assert.Equal(0, scrimTaps);
    }

    [Fact]
    public void WithoutAFrameItOpensAtOnce()
    {
        var root = Page(out var sheet, out _);
        SkUiTestHelpers.Arrange(root, Width, Height);
        sheet.IsOpen = true;
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(400, sheet.Position, 1);
        Assert.True(sheet.CloseAsync().IsCompleted);
        Assert.Equal(0, sheet.Position, 1);
    }

    [Fact]
    public void FitContentAndHeightDetentsKeepClearOfTheBottomInset()
    {
        SkUiView.WindowPlacementOverride = _ => (new Size(Width, Height), Point.Zero, new Thickness(0, 47, 0, 34));
        try
        {
            var root = Page(out var sheet, out _, new SkUiBox { HeightRequest = 150 });
            sheet.Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Height(300), SkUiSheetDetent.Fraction(1)];
            sheet.HasGrabber = false;
            SkUiTestHelpers.Arrange(root, Width, Height);
            sheet.IsOpen = true;
            SkUiTestHelpers.Arrange(root, Width, Height);
            Assert.Equal(184, sheet.Engine.HeightOf(0), 1);
            Assert.Equal(334, sheet.Engine.HeightOf(1), 1);
            Assert.Equal(800 - 47, sheet.Engine.HeightOf(2), 1);
            Assert.Equal(184, sheet.Position, 1);
            // The content sits above the inset.
            var content = (SkUiView)sheet.Content!;
            Assert.Equal(150, content.Height, 1);
        }
        finally
        {
            SkUiView.WindowPlacementOverride = null;
        }
    }

    [Theory]
    [InlineData(SkUiSheetEdge.Start, false, true)]
    [InlineData(SkUiSheetEdge.End, false, false)]
    [InlineData(SkUiSheetEdge.Start, true, false)]
    public void SideSheetsComeFromTheirEdgeAndAreFullByDefault(SkUiSheetEdge edge, bool rightToLeft, bool fromLeft)
    {
        var root = Page(out var sheet, out var page);
        root.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        sheet.Edge = edge;
        var taps = 0;
        page.Clicked += (_, _) => taps++;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var width = Math.Min(400, Width - 56d);
        Assert.Equal(width, sheet.Position, 1);
        Assert.Equal(1, sheet.Engine.Count);
        var inside = fromLeft ? new Point(20, 400) : new Point(Width - 20, 400);
        var outside = fromLeft ? new Point(Width - 20, 400) : new Point(20, 400);
        Tap(root, inside);
        Assert.True(sheet.IsOpen);
        // Dragged towards its edge: gone.
        Drag(root, inside, new Point(fromLeft ? inside.X - 340 + 20 : inside.X + 340 - 20, 400), startMs: time);
        Drag(root, new Point(fromLeft ? 150 : Width - 150, 400), new Point(fromLeft ? 0 : Width, 400), startMs: time + 2000);
        Settle(surface, ref time);
        Assert.False(sheet.IsOpen);
        Tap(root, outside);
        Assert.Equal(1, taps);
    }

    [Fact]
    public async Task DialogIsACenteredCardThatFades()
    {
        var root = Page(out var sheet, out _, new SkUiBox { HeightRequest = 120 });
        sheet.Presentation = SkUiSheetPresentation.Dialog;
        sheet.Title = "Delete the shift?";
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var opening = sheet.OpenAsync();
        surface.Frame(time += 16);
        Assert.True(sheet.IsDialog);
        Assert.False(opening.IsCompleted);
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        var panel = (SkUiView)((SkUiView)((SkUiView)sheet.SkiaChildren.ElementAt(1)).SkiaChildren.First()).SkiaChildren.First();
        Assert.Equal(Width - 48, panel.Width, 1);
        Assert.Equal((Height - panel.Height) / 2, panel.Y, 1);
        Assert.Equal(1, panel.Opacity);

        // A tap on the card stays; a tap beside it dismisses.
        Tap(root, new Point(200, 400));
        Assert.True(sheet.IsOpen);
        Tap(root, new Point(200, 20));
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);
        Assert.Equal(0, panel.Opacity);
    }

    [Fact]
    public void AutoIsADialogOnWideSurfaces()
    {
        var root = Page(out var sheet, out _);
        sheet.Presentation = SkUiSheetPresentation.Auto;
        sheet.IsOpen = true;
        SkUiTestHelpers.Arrange(root, 400, 800);
        Assert.False(sheet.IsDialog);
        SkUiTestHelpers.Arrange(root, 900, 800);
        Assert.True(sheet.IsDialog);
    }

    [Fact]
    public async Task OpaqueContentIsClippedToThePanelsCorners()
    {
        // A popup on SkUiSheetPopupPresenter brings its own opaque background: it must not square off the panel's corners.
        var root = Page(out var sheet, out _, new SkUiBox { Color = Colors.Red, HeightRequest = 120 });
        sheet.Presentation = SkUiSheetPresentation.Dialog;
        sheet.CornerRadius = 24;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var opening = sheet.OpenAsync();
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        var panel = (SkUiView)((SkUiView)((SkUiView)sheet.SkiaChildren.ElementAt(1)).SkiaChildren.First()).SkiaChildren.First();
        var top = (int)Math.Ceiling(panel.Y);
        var left = (int)Math.Ceiling(panel.X);
        static bool IsRed(SkiaSharp.SKColor color) => color.Red > 200 && color.Green < 60 && color.Blue < 60;

        var bitmap = surface.Frame(time += 16);
        Assert.True(IsRed(bitmap.GetPixel(Width / 2, top + 2))); // the content reaches the panel's top edge
        Assert.False(IsRed(bitmap.GetPixel(left + 1, top + 1)), $"corner: {bitmap.GetPixel(left + 1, top + 1)}");
        Assert.False(IsRed(bitmap.GetPixel(Width - left - 2, top + 1)));

        // Square corners: the clip follows the new shape at the same size.
        sheet.CornerRadius = 0;
        bitmap = surface.Frame(time += 16);
        Assert.True(IsRed(bitmap.GetPixel(left + 1, top + 1)));
    }

    [Fact]
    public void ModalSheetTrapsFocusAndEscapeClosesIt()
    {
        var root = Page(out var sheet, out var page);
        var first = new SkUiButton { Text = "First" };
        var second = new SkUiButton { Text = "Second" };
        sheet.Content = new SkUiVerticalStackLayout { Children = { first, second } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.True(page.Focus());
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab) || page.IsFocused);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(first.IsFocused); // the keyboard user's focus moved in
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        Assert.True(second.IsFocused);
        // Tab past the end goes round, never out to the page.
        var order = root.FocusManager.GetTabOrder();
        Assert.DoesNotContain(page, order);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        Assert.False(page.IsFocused);
        Assert.False(page.Focus());

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Assert.False(sheet.IsOpen);
        Settle(surface, ref time);
        Assert.True(page.IsFocused); // back where it was
        Assert.Contains(page, root.FocusManager.GetTabOrder());
    }

    /// <summary>A sheet on its way out holds no focus back: the app can move it on at once. Caught by a drag and put back, it traps it again.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AClosingSheetLetsFocusGoToThePage(bool caught)
    {
        var root = Page(out var sheet, out var page);
        var first = new SkUiButton { Text = "First" };
        var second = new SkUiButton { Text = "Second" };
        sheet.Content = new SkUiVerticalStackLayout { Children = { first, second } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(first.Focus());
        Assert.False(page.Focus());

        sheet.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.InRange(sheet.Position, 100, 399); // on its way
        root.FocusManager.Validate();
        Assert.True(first.IsFocused); // what has it may keep it until the sheet is gone
        // Nothing else in it takes the focus any more, asked for or by Tab.
        Assert.False(second.Focus());
        var order = root.FocusManager.GetTabOrder();
        Assert.Contains(page, order);
        Assert.DoesNotContain(first, order);
        Assert.DoesNotContain(second, order);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        Assert.True(page.IsFocused);
        Assert.False(first.Focus());
        Assert.True(page.IsFocused);

        if (caught)
            Drag(root, new Point(200, Height - sheet.Position + 30), new Point(200, 60), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(caught, sheet.IsOpen);
        Assert.Equal(!caught, page.IsFocused);
        Assert.Equal(caught, ReferenceEquals(sheet, root.ModalPane));
        if (caught)
            Assert.False(page.Focus());
    }

    /// <summary>Flung away, a sheet is on its way out from the release on: the page takes the focus and keeps it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // flung before it had opened, then caught and put back: it opens
    public void AFlungSheetLetsFocusGoToThePage(bool whileOpening)
    {
        var root = Page(out var sheet, out var page);
        var inside = new SkUiButton { Text = "Inside" };
        sheet.Content = inside;
        var (opened, closed) = (0, 0);
        sheet.Opened += (_, _) => opened++;
        sheet.Closed += (_, _) => closed++;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        if (whileOpening)
        {
            surface.Frame(time += 16);
            surface.Frame(time += 16);
            surface.Frame(time += 120);
        }
        else
            Settle(surface, ref time);
        var top = Height - sheet.Position;
        Assert.InRange(sheet.Position, 150, 400);
        Assert.Equal(whileOpening ? 0 : 1, opened);
        Drag(root, new Point(200, top + 10), new Point(200, top + 90), startMs: time, steps: 4, stepMs: 10, pause: false);
        surface.Frame(time += 50);
        surface.Frame(time += 16);
        Assert.InRange(sheet.Position, 20, 399); // on its way
        Assert.True(sheet.IsOpen);
        Assert.True(page.Focus());

        if (whileOpening)
            Drag(root, new Point(200, Height - sheet.Position + 10), new Point(200, 380), startMs: time);
        Settle(surface, ref time);
        Assert.Equal(whileOpening, sheet.IsOpen);
        Assert.Equal(1, opened);
        Assert.Equal(whileOpening ? 0 : 1, closed);
        Assert.Same(whileOpening ? inside : page, root.FocusManager.Focused);
    }

    /// <summary>
    /// A fling only takes the sheet away; a close meanwhile closes it for good, whatever ends the fling's motion then (a disabled page
    /// stops it, which else puts the sheet back on a detent).
    /// </summary>
    [Theory]
    [InlineData("IsOpen")]
    [InlineData("Close")]
    [InlineData("Escape")]
    [InlineData("Escape in it")]
    [InlineData("Escape on the page")]
    [InlineData("Back")]
    [InlineData("Reader")]
    public void AFlungSheetCanStillBeClosed(string by)
    {
        var root = Page(out var sheet, out var page);
        var inside = new SkUiButton { Text = "Inside" };
        sheet.Content = inside;
        var closed = new List<object?>();
        sheet.Closed += (_, args) => closed.Add(args.Result);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var pane = SkUiSemanticsTree.Build(root).Flatten().First(static node => node.Actions.HasFlag(SkUiSemanticsActions.Dismiss));
        if (by == "Escape in it")
            Assert.True(inside.Focus());
        FlingAway(surface, sheet, ref time);
        if (by == "Escape on the page")
            Assert.True(page.Focus());

        switch (by)
        {
            case "IsOpen":
                sheet.IsOpen = false;
                break;
            case "Close":
                sheet.Close("done");
                break;
            case "Escape" or "Escape in it" or "Escape on the page":
                Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
                Assert.False(root.FocusManager.KeyDown(SkUiKey.Escape)); // closed now: the next press is the page's
                break;
            case "Back":
                Assert.True(sheet.OnBackPressed());
                Assert.False(sheet.OnBackPressed()); // closed now: the next press is the page's
                break;
            default:
                Assert.True(pane.Source!.PerformSemanticsAction(SkUiSemanticsActions.Dismiss));
                break;
        }
        Assert.False(sheet.IsOpen);
        root.IsEnabled = false;
        Settle(surface, ref time);
        root.IsEnabled = true;
        Settle(surface, ref time);
        Assert.False(sheet.IsOpen);
        Assert.Null(root.ModalPane);
        Assert.Equal(0, sheet.Position, 1);
        Assert.Equal([by == "Close" ? "done" : null], closed);
    }

    /// <summary>Its page is left while the user flings the sheet away: what awaits it completes.</summary>
    [Fact]
    public async Task ASheetFlungAwayAsItsPageGoesCompletes()
    {
        var page = new SkUiButton { Text = "Page" };
        var root = new SkUiGrid { Children = { page } };
        var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiSheet? shown = null;
        var task = SkUiSheet.ShowAsync<string>(page, new SkUiBox { HeightRequest = 200 }, sheet => shown = sheet);
        Settle(surface, ref time);
        FlingAway(surface, shown!, ref time);
        surface.Dispose();
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    /// <summary>Flings the open sheet down and draws two frames: it is on its way out, by the fling only.</summary>
    private static void FlingAway(SkUiTestSurface surface, SkUiSheet sheet, ref double time)
    {
        var top = Height - sheet.Position;
        Drag(surface.Root, new Point(200, top + 10), new Point(200, top + 90), startMs: time, steps: 4, stepMs: 10, pause: false);
        surface.Frame(time += 50);
        surface.Frame(time += 16);
        Assert.InRange(sheet.Position, 20, 399);
        Assert.True(sheet.IsOpen);
        Assert.True(((ISkUiSheetPane)sheet).SheetController.IsClosing);
    }

    /// <summary>Focus the app moved to the page while the sheet closed comes back there when the sheet stayed after all and closes later.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusMovedToThePageIsRememberedWhenTheSheetComesBack(bool caught)
    {
        var root = Page(out var sheet, out var page);
        var inside = new SkUiButton { Text = "Inside" };
        sheet.Content = inside;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Null(root.FocusManager.Focused); // nothing had it before
        sheet.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.True(page.Focus());

        if (caught)
            Drag(root, new Point(200, Height - sheet.Position + 10), new Point(200, 60), startMs: time);
        else
            sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(sheet.IsOpen);
        Assert.Same(inside, root.FocusManager.Focused);
        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.Same(page, root.FocusManager.Focused);
    }

    /// <summary>A sheet closing over another open one: what has the focus in it keeps it, and only the open one takes it.</summary>
    [Fact]
    public void ASheetClosingOverAnotherKeepsItsFocusAndTheOpenOneTakesIt()
    {
        var page = new SkUiButton { Text = "Page" };
        var (inLower, inUpper) = (new SkUiButton { Text = "Lower" }, new SkUiButton { Text = "Upper" });
        var (lower, upper) = (new SkUiSheet { Content = inLower }, new SkUiSheet { Content = inUpper });
        var root = new SkUiGrid { Children = { page, lower, upper } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        lower.IsOpen = true;
        Settle(surface, ref time);
        upper.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(inUpper.Focus());

        upper.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.Same(upper, root.ModalPane); // on its way
        root.FocusManager.Validate();
        Assert.True(inUpper.IsFocused);
        Assert.False(page.Focus());
        Assert.True(inUpper.IsFocused);
        Assert.True(inLower.Focus());
        Settle(surface, ref time);
        Assert.True(inLower.IsFocused);
    }

    /// <summary>A page with nothing to focus gives the platform no reason to look for focus in it while its last sheet closes.</summary>
    [Fact]
    public void AClosingSheetHasNothingToFocus()
    {
        var sheet = new SkUiSheet { Content = new SkUiButton { Text = "Inside" } };
        var root = new SkUiGrid { Children = { new SkUiBox(), sheet } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.False(root.FocusManager.HasFocusableNodes);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(root.FocusManager.HasFocusableNodes);
        sheet.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.Same(sheet, root.ModalPane); // on its way
        Assert.False(root.FocusManager.HasFocusableNodes);
    }

    /// <summary>Tab pressed while the sheet is on its way out goes on from where the focus was before it, as it does once the sheet is gone.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 2)] // a sheet opened from the sheet, both closing
    [InlineData(false, 2)]
    public void TabWhileASheetClosesGoesOnFromTheOpener(bool forward, int count)
    {
        var buttons = Enumerable.Range(0, 5).Select(static index => new SkUiButton { Text = $"Button {index}" }).ToList();
        var stack = new SkUiVerticalStackLayout();
        foreach (var button in buttons)
            stack.Children.Add(button);
        var root = new SkUiGrid { Children = { stack } };
        var sheets = new List<SkUiSheet>();
        for (var index = 0; index < count; index++)
        {
            sheets.Add(new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { new SkUiButton { Text = "In" }, new SkUiButton { Text = "Side" } } } });
            root.Children.Add(sheets[index]);
        }
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.True(buttons[2].Focus());
        foreach (var sheet in sheets)
        {
            sheet.IsOpen = true;
            Settle(surface, ref time);
        }
        Assert.False(buttons[2].IsFocused);

        foreach (var sheet in sheets)
            sheet.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.Same(sheets[^1], root.ModalPane); // on its way
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab, forward ? SkUiKeyModifiers.None : SkUiKeyModifiers.Shift));
        var next = buttons[forward ? 3 : 1];
        Assert.True(next.IsFocused);
        Settle(surface, ref time);
        Assert.Null(root.ModalPane);
        Assert.True(next.IsFocused);
    }

    /// <summary>The upper sheet's opener went with the lower one: the focus goes back to where it was before both, also by Tab meanwhile.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASheetWhoseOpenerClosedFirstGivesTheFocusBackToThePage(bool tab)
    {
        var buttons = Enumerable.Range(0, 5).Select(static index => new SkUiButton { Text = $"Button {index}" }).ToList();
        var stack = new SkUiVerticalStackLayout();
        foreach (var button in buttons)
            stack.Children.Add(button);
        var (lower, upper) = (new SkUiSheet { Content = new SkUiButton { Text = "Lower" } }, new SkUiSheet { Content = new SkUiButton { Text = "Upper" } });
        var root = new SkUiGrid { Children = { stack, lower, upper } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.True(buttons[2].Focus());
        lower.IsOpen = true;
        Settle(surface, ref time);
        upper.IsOpen = true;
        Settle(surface, ref time);

        lower.IsOpen = false;
        Settle(surface, ref time);
        Assert.True(((ISkUiSheetPane)lower).SheetController.IsClosed);
        upper.IsOpen = false;
        surface.Frame(time += 16);
        surface.Frame(time += 40);
        Assert.Same(upper, root.ModalPane); // on its way
        if (tab)
            Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        Settle(surface, ref time);
        Assert.Null(root.ModalPane);
        Assert.Same(buttons[tab ? 3 : 2], root.FocusManager.Focused);
    }

    /// <summary>
    /// The upper sheet opened while nothing had the focus (the lower one's field had let go of it), and the lower one closes first: the focus
    /// goes back to where it was before both.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetOpenedWithNoFocusGivesBackWhatTheSheetClosedUnderItRemembered(bool core)
    {
        var entry = new SkUiEntry();
        var anchor = new SkUiCoreButton().SetText("Anchor");
        var root = new SkUiGrid { Children = { new SkUiVerticalStackLayout { Children = { entry, new SkUiCoreHost().SetContent(anchor) } } } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.True(entry.Focus());
        var closeLower = Open();
        var inside = Assert.IsAssignableFrom<ISkUiAccessibleNode>(root.FocusManager.Focused);
        Assert.NotSame(entry, inside);
        root.FocusManager.Unfocus(inside);
        var closeUpper = Open();
        Assert.Null(root.FocusManager.Focused);

        closeLower();
        Settle(surface, ref time);
        Assert.NotNull(root.ModalPane);
        Assert.Null(root.FocusManager.Focused);
        closeUpper();
        Settle(surface, ref time);
        Assert.Null(root.ModalPane);
        Assert.Same(entry, root.FocusManager.Focused);
        Assert.True(entry.IsFocused);

        Action Open()
        {
            Action close;
            if (core)
            {
                var sheet = new SkUiCoreSheet().SetContent(new SkUiCoreButton().SetText("Inside"));
                _ = sheet.ShowAsync<string>(anchor);
                close = () => sheet.SetIsOpen(false);
            }
            else
            {
                var sheet = new SkUiSheet { Content = new SkUiEntry() };
                root.Children.Add(sheet);
                sheet.IsOpen = true;
                close = () => sheet.IsOpen = false;
            }
            Settle(surface, ref time);
            return close;
        }
    }

    [Fact]
    public void ModalSheetTakesThePageOutOfTheSemanticsTree()
    {
        var root = Page(out var sheet, out _);
        sheet.AutomationId = "Sheet";
        sheet.Title = "Breaks";
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        Assert.Contains(SkUiSemanticsTree.Build(root).Flatten(), node => node.Label == "Page");
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var tree = SkUiSemanticsTree.Build(root, exposeAutomationIds: true).Flatten().ToList();
        Assert.DoesNotContain(tree, node => node.Label == "Page");
        Assert.Contains(tree, node => node.Label == "Breaks");
        Assert.Contains(tree, node => node.Label == SkUiStrings.Current.SheetGrabberText && node.AutomationId == "Sheet" + SkUiSheet.GrabberAutomationIdSuffix);
        Assert.Contains(tree, node => node.AutomationId == "Sheet" + SkUiSheet.ScrimAutomationIdSuffix);

        // Not modal: the page stays, and nothing dims it.
        sheet.IsModal = false;
        Assert.Contains(SkUiSemanticsTree.Build(root).Flatten(), node => node.Label == "Page");
        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.Contains(SkUiSemanticsTree.Build(root).Flatten(), node => node.Label == "Page");
    }

    [Fact]
    public void GrabberStepsThroughTheDetents()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Tap(root, new Point(200, 405)); // the grabber's band at the sheet's top
        Settle(surface, ref time);
        Assert.Equal(1, sheet.SelectedDetentIndex);
        Assert.Equal(800, sheet.Position, 1);
        Tap(root, new Point(200, 5));
        Settle(surface, ref time);
        Assert.Equal(0, sheet.SelectedDetentIndex); // round to the lowest
    }

    [Fact]
    public void LeavingTheTreeWhileOpenLetsGoOfTheSurfaceUntilItIsBack()
    {
        var root = Page(out var sheet, out var page);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Same(sheet, root.ModalPane);
        root.Children.Remove(sheet);
        Assert.Null(root.ModalPane);
        Assert.True(sheet.IsOpen); // moved views are removed and added again: it stays open
        Assert.True(page.Focus());
        root.Children.Add(sheet);
        Assert.Same(sheet, root.ModalPane);
        Assert.False(page.IsFocused);
    }

    [Fact]
    public void OpenedBeforeItIsInASurfaceItIsThePagesModalPaneOnceLaidOut()
    {
        // XAML and bindings set IsOpen while the tree is being built, before the page's root exists.
        var sheet = new SkUiSheet { IsOpen = true, Content = new SkUiButton { Text = "Inside" } };
        var inner = new SkUiGrid { Children = { sheet } };
        var page = new SkUiButton { Text = "Page" };
        var root = new SkUiGrid { Children = { page, inner } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Same(sheet, root.ModalPane);
        Assert.Null(inner.ModalPane);
        Assert.Equal(400, sheet.Position, 1);
        Assert.DoesNotContain(SkUiSemanticsTree.Build(root).Flatten(), node => node.Label == "Page");
        // Drawn, hit and read on the page's overlay layer, not on the layer of the grid it was in before the grid joined the page.
        Assert.Equal([sheet], root.SurfaceOverlay.Shown);
        var inside = (SkUiButton)sheet.Content!;
        Assert.Contains(SkUiSemanticsTree.Build(root).Flatten(), node => node.Label == "Inside");
        var bounds = SkUiDiagnostics.GetRootBounds(inside)!.Value;
        var at = new Point(bounds.Center.X, bounds.Top + 20); // the sheet rests at its half detent: the button's top part shows
        Assert.Same(inside, SkUiDiagnostics.HitTest(root, at));
        var taps = 0;
        inside.Clicked += (_, _) => taps++;
        Tap(root, at);
        Assert.Equal(1, taps);

        // Moved to another surface while open: the modal pane goes with it.
        var other = new SkUiGrid();
        root.Children.Remove(inner);
        Assert.Null(root.ModalPane);
        other.Children.Add(inner);
        Assert.True(sheet.IsOpen);
        Assert.Same(sheet, other.ModalPane);
    }

    [Fact]
    public async Task CaughtWhileOpeningItRestsWhereTheDragLeavesIt()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var opened = 0;
        sheet.Opened += (_, _) => opened++;
        var opening = sheet.OpenAsync();
        surface.Frame(time += 16);
        surface.Frame(time += 100);
        var caughtAt = sheet.Position;
        Assert.InRange(caughtAt, 1, 399);
        // The finger catches it and drags it up to the full detent.
        Drag(root, new Point(200, Height - caughtAt + 30), new Point(200, 60), startMs: time);
        Assert.Equal(0, opened); // not open while held
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, opened);
        Assert.Equal(800, sheet.Position, 1);
        Assert.Equal(1, sheet.SelectedDetentIndex);
    }

    [Fact]
    public async Task OpenedAgainWhileClosingTheCloseIsDone()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var closed = 0;
        sheet.Closed += (_, _) => closed++;
        var closing = sheet.CloseAsync();
        surface.Frame(time += 16);
        surface.Frame(time += 60);
        var opening = sheet.OpenAsync();
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, closed);
        Assert.True(sheet.IsOpen);
        Assert.Equal(400, sheet.Position, 1);
    }

    [Fact]
    public void DetentListChangesAreFollowed()
    {
        var detents = new System.Collections.ObjectModel.ObservableCollection<SkUiSheetDetent> { SkUiSheetDetent.Fraction(0.5) };
        var root = Page(out var sheet, out _);
        sheet.Detents = detents;
        SkUiTestHelpers.Arrange(root, Width, Height);
        sheet.IsOpen = true;
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(400, sheet.Position, 1);
        detents[0] = SkUiSheetDetent.Fraction(0.25);
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(200, sheet.Position, 1);

    }

    [Fact]
    public async Task DisabledWhileClosingItStillCloses()
    {
        // A layout around the sheet disabled mid-motion (a page busy while it saves) stops the track's scrolling: not a rest where a
        // drag left it.
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var closed = new List<SkUiSheetClosedEventArgs>();
        sheet.Closed += (_, args) => closed.Add(args);
        var closing = sheet.CloseAsync();
        surface.Frame(time += 16);
        surface.Frame(time += 60);
        root.IsEnabled = false;
        Settle(surface, ref time);
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(sheet.IsOpen);
        Assert.Equal(0, sheet.Position, 1);
        Assert.True(Assert.Single(closed).IsDismissed);
    }

    [Fact]
    public async Task DisabledWhileOpeningItStillOpens()
    {
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var closed = 0;
        sheet.Closed += (_, _) => closed++;
        var opening = sheet.OpenAsync();
        surface.Frame(time += 16);
        surface.Frame(time += 60);
        Assert.InRange(sheet.Position, 1, 399); // on its way
        root.IsEnabled = false; // the page behind the sheet disabled while it opens
        Settle(surface, ref time);
        await opening.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(sheet.IsOpen);
        Assert.Equal(0, closed);
        Assert.Equal(400, sheet.Position, 1);
    }

    [Fact]
    public void WheeledClosedItCloses()
    {
        // Wheel and trackpad scrolling never sets the track moving; landing closed needs no spring, so the rest comes from the wheel's
        // pause (what its idle delay calls: headless tests have no dispatcher).
        var root = Page(out var sheet, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        var closed = new List<SkUiSheetClosedEventArgs>();
        sheet.Closed += (_, args) => closed.Add(args);
        sheet.TrackController.Wheel(0, 500);
        sheet.TrackController.OnWheelRest();
        Settle(surface, ref time);
        Assert.False(sheet.IsOpen);
        Assert.True(Assert.Single(closed).IsDismissed);
        Assert.Null(root.ModalPane);
    }

    [Fact]
    public async Task ADialogClosedAfterItsSurfaceIsGoneCloses()
    {
        var root = Page(out var sheet, out _);
        sheet.Presentation = SkUiSheetPresentation.Dialog;
        var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        surface.Dispose(); // the page is gone: no more frames
        await sheet.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(sheet.IsOpen);
    }

    /// <summary>A page whose root is the scroller, 4300 high, with <paramref name="sheet"/> placed over its 300 high part at y 2000.</summary>
    private static SkUiScrollView LongPage(SkUiView sheet) => new()
    {
        Content = new SkUiVerticalStackLayout
        {
            Children = { new SkUiBox { HeightRequest = 2000 }, new SkUiGrid { HeightRequest = 300, Children = { sheet } }, new SkUiBox { HeightRequest = 2000 } }
        }
    };

    /// <summary>Draws 90 frames; with <paramref name="ui"/>, what awaited a scroll or an animation goes on between them.</summary>
    private static void RunFrames(SkUiTestSurface surface, ref double time, TestUiContext? ui = null)
    {
        for (var frame = 0; frame < 90; frame++)
        {
            surface.Frame(time += 16);
            ui?.RunPending();
        }
    }

    /// <summary>All of <paramref name="node"/> shows in a surface <see cref="Height"/> high.</summary>
    private static void AssertShows(object node, double bottom = Height)
    {
        var bounds = SkUiDiagnostics.GetRootBounds(node)!.Value;
        Assert.True(bounds.Top >= -0.5 && bounds.Bottom <= bottom + 0.5, $"from {bounds.Top} to {bounds.Bottom}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusInASheetThatShowsLeavesThePageWhereItIs(bool modal)
    {
        // The surface's root is the scroller: the open sheet is drawn over it, on its pinned overlay layer.
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var inside = new SkUiButton { Text = "Inside", HeightRequest = 40 };
        var sheet = new SkUiSheet { IsModal = modal, Detents = [SkUiSheetDetent.FitContent], Content = inside };
        var page = LongPage(sheet);
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1800, false);
        sheet.IsOpen = true;
        RunFrames(surface, ref time);
        Assert.Equal(1800, page.ScrollY, 1);

        Assert.True(page.FocusManager.FocusElement(inside, -1));
        RunFrames(surface, ref time);
        Assert.True(inside.IsFocused);
        Assert.Equal(1800, page.ScrollY, 1);
        SkUiSemantics.BringIntoView(inside); // as a screen reader that moves to it
        RunFrames(surface, ref time);
        Assert.Equal(1800, page.ScrollY, 1);
        Assert.False(SkUiSemantics.IsScrolledOut(inside)); // or an autoplaying carousel in it would wait
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(true, 1000)]
    [InlineData(false, 1000)]
    [InlineData(true, 3000)]
    [InlineData(false, 3000)]
    public void FocusInASheetPlacedOutOfSightScrollsThePageToIt(bool modal, double offset)
    {
        // Drawn on the overlay layer, but where its layout is: it moves with the page, below what shows (0, 1000) or above it (3000).
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var inside = new SkUiButton { Text = "Inside", HeightRequest = 40 };
        var sheet = new SkUiSheet { IsModal = modal, Detents = [SkUiSheetDetent.FitContent], Content = inside };
        var page = LongPage(sheet);
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1800, false);
        sheet.IsOpen = true;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, offset, false);
        RunFrames(surface, ref time);
        Assert.Equal(offset, page.ScrollY, 1);
        Assert.True(SkUiSemantics.IsScrolledOut(inside)); // an autoplaying carousel in it waits

        Assert.True(page.FocusManager.FocusElement(inside, -1));
        RunFrames(surface, ref time);
        AssertShows(inside);
        Assert.False(SkUiSemantics.IsScrolledOut(inside));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3000)]
    public void FocusInASheetPlacedInAnInnerScrollerScrollsItToTheSheet(double offset)
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var inside = new SkUiButton { Text = "Inside", HeightRequest = 40 };
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent], Content = inside };
        var scroller = LongPage(sheet);
        var root = new SkUiGrid { Children = { scroller } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = scroller.ScrollToAsync(0, 1800, false);
        sheet.IsOpen = true;
        RunFrames(surface, ref time);
        _ = scroller.ScrollToAsync(0, offset, false);
        RunFrames(surface, ref time);
        Assert.True(SkUiSemantics.IsScrolledOut(inside));

        Assert.True(root.FocusManager.FocusElement(inside, -1));
        RunFrames(surface, ref time);
        AssertShows(inside);

        // The app's own call finds it as well.
        _ = scroller.ScrollToAsync(0, offset, false);
        RunFrames(surface, ref time);
        _ = scroller.ScrollToAsync(inside, ScrollToPosition.MakeVisible, false);
        RunFrames(surface, ref time);
        AssertShows(inside);
    }

    [Fact]
    public void FocusInASheetPlacedInATabSelectsTheTab()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var inside = new SkUiButton { Text = "Inside", HeightRequest = 40 };
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent], Content = inside };
        var tabs = new SkUiTabView
        {
            Tabs =
            {
                new SkUiTabItem { Header = "One", Content = new SkUiBox() },
                new SkUiTabItem { Header = "Two", Content = new SkUiGrid { Children = { sheet } } }
            },
            SelectedIndex = 1
        };
        var root = new SkUiGrid { Children = { tabs } };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        sheet.IsOpen = true;
        RunFrames(surface, ref time);
        tabs.SelectedIndex = 0;
        RunFrames(surface, ref time);

        SkUiSemantics.BringIntoView(inside);
        RunFrames(surface, ref time);
        Assert.Equal(1, tabs.SelectedIndex);
        AssertShows(inside);
    }

    [Fact]
    public void FocusInASheetShownOverTheSurfaceLeavesThePageWhereItIs()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var page = LongPage(new SkUiBox());
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1500, false);
        var inside = new SkUiButton { Text = "Inside", HeightRequest = 40 };
        _ = SkUiSheet.ShowAsync<string>(page, inside, shown => shown.Detents = [SkUiSheetDetent.FitContent]);
        RunFrames(surface, ref time);
        Assert.True(page.FocusManager.FocusElement(inside, -1));
        RunFrames(surface, ref time);
        Assert.True(inside.IsFocused);
        Assert.Equal(1500, page.ScrollY, 1);
        Assert.False(SkUiSemantics.IsScrolledOut(inside));
    }

    [Fact]
    public void FocusInACoreSheetLeavesThePageWhereItIs()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var anchor = new Core.SkUiCoreBox();
        var page = LongPage(new Core.SkUiCoreHost().SetContent(anchor));
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1500, false);
        var inside = new Core.SkUiCoreButton().SetText("Inside").SetHeight(40);
        _ = Core.SkUiCoreSheet.ShowAsync<string>(anchor, inside);
        RunFrames(surface, ref time);
        SkUiSemantics.BringIntoView(inside);
        RunFrames(surface, ref time);
        Assert.Equal(1500, page.ScrollY, 1);
        Assert.False(SkUiSemantics.IsScrolledOut(inside));
    }

    [Fact]
    public void TheKeyboardMovesAPlacedSheetsFieldAboveItWithThePage()
    {
        // The page scrolls once the sheet's own scroller has: on another thread, that could come after the last frame.
        using var ui = TestUiContext.Install();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        using var font = SkUiTestHelpers.UseBundledFont();
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily, HeightRequest = 40 };
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent], Content = field };
        var page = LongPage(sheet);
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1500, false);
        sheet.IsOpen = true;
        RunFrames(surface, ref time);
        Assert.True(field.Focus());
        page.FocusManager.SetKeyboardTop(500);
        RunFrames(surface, ref time, ui);
        Assert.Equal(300, page.KeyboardInset, 1);
        AssertShows(field, bottom: 500);
    }

    [Fact]
    public void TheKeyboardLeavesThePageBehindASheetShownOverTheSurfaceAlone()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        using var font = SkUiTestHelpers.UseBundledFont();
        var page = LongPage(new SkUiBox());
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        RunFrames(surface, ref time);
        _ = page.ScrollToAsync(0, 1500, false);
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily, HeightRequest = 40 };
        _ = SkUiSheet.ShowAsync<string>(page, field, shown => shown.Detents = [SkUiSheetDetent.FitContent]);
        RunFrames(surface, ref time);
        Assert.True(field.Focus());
        page.FocusManager.SetKeyboardTop(500);
        RunFrames(surface, ref time);
        Assert.Equal(0, page.KeyboardInset, 1);
        Assert.Equal(1500, page.ScrollY, 1);
        AssertShows(field, bottom: 500);
    }

    /// <summary>A window as large as the surface, with insets on every edge, until disposed.</summary>
    private sealed class InsetWindow : IDisposable
    {
        public static readonly Thickness Insets = new(20, 47, 30, 34);

        public InsetWindow() => SkUiView.WindowPlacementOverride = _ => (new Size(Width, Height), Point.Zero, Insets);

        public void Dispose() => SkUiView.WindowPlacementOverride = null;
    }

    [Theory]
    [InlineData(0)] // laid out below what shows
    [InlineData(850)] // its card at the bottom edge, over the bottom bar
    [InlineData(1000)] // in the middle
    [InlineData(1490)] // at the top edge, under the status bar
    [InlineData(2200)] // scrolled past
    public void ASheetInACardOfAScrolledPageFitsItsContentWhereverThePageIsScrolled(double scrollY)
    {
        // The window's insets were taken from where the card was at that layout: below what shows, the bottom one was as deep as the card
        // was far down the page, and the sheet was blank and as tall as its card.
        using var window = new InsetWindow();
        var content = new SkUiBox { HeightRequest = 60 };
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], IsModal = false, HasGrabber = false, IsOpen = true, Content = content };
        var card = new SkUiGrid { HeightRequest = 220, WidthRequest = 300, HorizontalOptions = LayoutOptions.Center, Children = { sheet } };
        var page = new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1500 }, card, new SkUiBox { HeightRequest = 1500 } } }
        };
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        surface.Frame(time);
        _ = page.ScrollToAsync(0, scrollY, false);
        sheet.HasGrabber = true; // laid out again there
        Settle(surface, ref time);
        sheet.HasGrabber = false;
        Settle(surface, ref time);

        Assert.Equal(scrollY, page.ScrollY, 1);
        Assert.True(sheet.IsOpen);
        Assert.Equal(220, sheet.Engine.Available, 1); // no top inset either
        Assert.Equal(60, sheet.Engine.HeightOf(0), 1);
        Assert.Equal(60, sheet.Position, 1);
        Assert.Equal(60, content.Height, 1);
        Assert.Equal(300, content.Width, 1);
    }

    [Fact]
    public void ASheetAtTheEndOfAScrolledPageKeepsClearOfTheBottomInset()
    {
        // The page cannot scroll it further up: its card ends at the window's bottom.
        using var window = new InsetWindow();
        var content = new SkUiBox { HeightRequest = 60 };
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], HasGrabber = false, IsOpen = true, Content = content };
        var page = new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1500 }, new SkUiGrid { HeightRequest = 220, Children = { sheet } } } }
        };
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, content.Height, 1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ASheetOnAPageOfAPagerKeepsClearOfTheWindowsInsets(int index)
    {
        // Laid out while another page shows: the page fills the pager's viewport once it is turned to.
        using var window = new InsetWindow();
        var content = new SkUiBox { HeightRequest = 60 };
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], HasGrabber = false, IsOpen = true, Content = content };
        var pages = new SkUiHorizontalStackLayout();
        for (var page = 0; page < 3; page++)
        {
            var grid = new SkUiGrid { WidthRequest = Width };
            if (page == index)
                grid.Children.Add(sheet);
            pages.Children.Add(grid);
        }
        using var surface = new SkUiTestSurface(new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = pages }, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, content.Height, 1);
        Assert.Equal(Width - InsetWindow.Insets.HorizontalThickness, content.Width, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASheetOnAnotherCarouselPageOrTabIsWholeOnceItIsTurnedTo(bool carousel)
    {
        using var window = new InsetWindow();
        var content = new SkUiBox { HeightRequest = 60 };
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], HasGrabber = false, IsOpen = true, Content = content };
        SkUiView root;
        Action turn;
        if (carousel)
        {
            var template = new DataTemplate(() => new SkUiGrid());
            var sheetTemplate = new DataTemplate(() => new SkUiGrid { Children = { sheet } });
            var pages = new SkUiCarouselView { Loop = false, ItemsSource = new[] { 0, 1, 2 }, ItemTemplate = new PageSelector(template, sheetTemplate) };
            (root, turn) = (pages, () => pages.Position = 1);
        }
        else
        {
            var tabs = new SkUiTabView();
            tabs.AddTab(new SkUiTabItem("One", new SkUiGrid()));
            tabs.AddTab(new SkUiTabItem("Two", new SkUiGrid { Children = { sheet } }));
            (root, turn) = (tabs, () => tabs.SelectedIndex = 1);
        }
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        turn();
        Settle(surface, ref time);
        Assert.Equal(0, SkUiDiagnostics.GetRootBounds(sheet)!.Value.X, 1);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, content.Height, 1);
        Assert.Equal(Width - InsetWindow.Insets.HorizontalThickness, content.Width, 1);
    }

    /// <summary>The second page of a carousel from its own template.</summary>
    private sealed class PageSelector(DataTemplate other, DataTemplate second) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item is 1 ? second : other;
    }

    [Fact]
    public void ASheetOnAPageThatSlidesInTakesTheInsetsOfItsPlace()
    {
        // A page that slides in, laid out while it is off the surface: no scroller, only a transform.
        using var window = new InsetWindow();
        var content = new SkUiBox { HeightRequest = 60 };
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], HasGrabber = false, IsOpen = true, Content = content };
        var page = new SkUiGrid { TranslationX = Width, TranslationY = Height, Children = { sheet } };
        using var surface = new SkUiTestSurface(new SkUiGrid { Children = { page } }, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, content.Height, 1);
        Assert.Equal(Width - InsetWindow.Insets.HorizontalThickness, content.Width, 1);
    }

    /// <summary>A page 1720 high with an open sheet, its content 60 high, in a 220 high card at its end.</summary>
    private static SkUiScrollView PageEndingInASheet(out SkUiSheet sheet)
    {
        sheet = new SkUiSheet { Detents = [SkUiSheetDetent.FitContent], HasGrabber = false, IsOpen = true, Content = new SkUiBox { HeightRequest = 60 } };
        return new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 1500 }, new SkUiGrid { HeightRequest = 220, Children = { sheet } } } }
        };
    }

    /// <summary>Lays <paramref name="sheet"/> out again where it is now.</summary>
    private static void LayOutAgain(SkUiSheet sheet, SkUiTestSurface surface, ref double time)
    {
        sheet.HasGrabber = true;
        Settle(surface, ref time);
        sheet.HasGrabber = false;
        Settle(surface, ref time);
    }

    [Fact]
    public void ASheetLaidOutWhileTheKeyboardShowsKeepsItsBottomInset()
    {
        // The room the keyboard adds at the page's end goes with it, without laying the sheet out again.
        using var window = new InsetWindow();
        var page = PageEndingInASheet(out var sheet);
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        ((ISkUiScrollHost)page).KeyboardInset = 300;
        LayOutAgain(sheet, surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        ((ISkUiScrollHost)page).KeyboardInset = 0;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
    }

    [Theory]
    [InlineData("scroller")]
    [InlineData("scroller in a grid")]
    [InlineData("grid")]
    public void ASheetLaidOutWhileItsPagePadsForTheKeyboardGetsItsBottomInsetBack(string shape)
    {
        // The root ends at the keyboard's top meanwhile, clear of the window's bottom: the sheet's own frame does not change when it goes.
        using var window = new InsetWindow();
        var scroller = PageEndingInASheet(out var sheet);
        SkUiView root = scroller;
        if (shape == "scroller in a grid")
        {
            root = new SkUiGrid { Children = { scroller } };
        }
        else if (shape == "grid")
        {
            var card = (SkUiGrid)((SkUiVerticalStackLayout)scroller.Content!).Children[1];
            ((SkUiVerticalStackLayout)scroller.Content).Children.Remove(card);
            card.VerticalOptions = LayoutOptions.End;
            root = new SkUiGrid { Children = { card } };
        }
        root.SetValue(SkUiView.SafeAreaEdgesShared, new SafeAreaEdges(SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.SoftInput));
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        root.FocusManager.SetKeyboardTop(500);
        SkUiTestHelpers.Arrange(root, Width, Height);
        Assert.Equal(300, root.SafeAreaInsetInUse.Bottom, 1);
        LayOutAgain(sheet, surface, ref time);
        Assert.Equal(60, sheet.Position, 1);
        root.FocusManager.SetKeyboardTop(double.PositiveInfinity);
        SkUiTestHelpers.Arrange(root, Width, Height);
        Settle(surface, ref time);
        Assert.Equal(0, root.SafeAreaInsetInUse.Bottom, 1);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, ((SkUiView)sheet.Content!).Height, 1);
    }

    [Fact]
    public void ASheetFollowsContentAddedAndRemovedBelowIt()
    {
        using var window = new InsetWindow();
        var page = PageEndingInASheet(out var sheet);
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        var column = (SkUiVerticalStackLayout)page.Content!;
        var below = new SkUiBox { HeightRequest = 1500 };
        column.Children.Add(below);
        Settle(surface, ref time);
        Assert.Equal(60, sheet.Position, 1); // can be scrolled clear of the bottom bar
        column.Children.Remove(below);
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        Assert.Equal(60, ((SkUiView)sheet.Content!).Height, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASheetBesideAScrollBarsGutterKeepsClearOfTheSideInsets(bool rightToLeft)
    {
        // The gutter is on the right, and on the left right to left: the sheet starts inside it, and is padded for the rest of the inset.
        using var window = new InsetWindow();
        var page = PageEndingInASheet(out var sheet);
        page.VerticalScrollBarVisibility = ScrollBarVisibility.Always;
        page.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        Assert.True(sheet.Width < Width);
        var bounds = SkUiDiagnostics.GetRootBounds(sheet.Content!)!.Value;
        Assert.Equal(InsetWindow.Insets.Left, bounds.Left, 1);
        Assert.Equal(Width - InsetWindow.Insets.Right, bounds.Right, 1);
    }

    [Fact]
    public void ASheetLaidOutWhileThePageIsPulledPastItsEndKeepsItsBottomInset()
    {
        using var window = new InsetWindow();
        var page = PageEndingInASheet(out var sheet);
        page.Overscroll = SkUiOverscrollMode.Bounce;
        using var surface = new SkUiTestSurface(page, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        _ = page.ScrollToAsync(0, 920, false);
        Settle(surface, ref time);
        var id = ++_pointer;
        page.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, 500), TimeSpan.FromMilliseconds(time)));
        for (var y = 480; y >= 200; y -= 20)
            page.Touch(new(id, SkUiTouchAction.Moved, new Point(200, y), TimeSpan.FromMilliseconds(time += 16)));
        Assert.True(((ISkUiScrollHost)page).Scroller.OverscrollY > 10);
        LayOutAgain(sheet, surface, ref time);
        Assert.True(((ISkUiScrollHost)page).Scroller.OverscrollY > 10); // still pulled
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
        page.Touch(new(id, SkUiTouchAction.Released, new Point(200, 200), TimeSpan.FromMilliseconds(time += 300)));
        Settle(surface, ref time);
        Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
    }

    [Theory]
    [InlineData(0.5, 0)]
    [InlineData(1, 180)]
    public void TransformsAroundASheetDoNotChangeItsInsets(double scale, double rotation)
    {
        using var window = new InsetWindow();
        var page = PageEndingInASheet(out var sheet);
        (page.Scale, page.Rotation) = (scale, rotation);
        using var surface = new SkUiTestSurface(new SkUiGrid { Children = { page } }, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        foreach (var scrollY in new[] { 0, 500, 920 })
        {
            _ = page.ScrollToAsync(0, scrollY, false);
            LayOutAgain(sheet, surface, ref time);
            Assert.Equal(60 + InsetWindow.Insets.Bottom, sheet.Position, 1);
            Assert.Equal(220, sheet.Engine.Available, 1);
        }
    }

    [Fact]
    public void ASheetOnACarouselPageScaledByItsEffectKeepsClearOfTheWindowsInsets()
    {
        using var window = new InsetWindow();
        var content = new SkUiBox();
        var sheet = new SkUiSheet { Detents = [SkUiSheetDetent.Fraction(1)], HasGrabber = false, IsOpen = true, Content = content };
        var selector = new PageSelector(new DataTemplate(() => new SkUiGrid()), new DataTemplate(() => new SkUiGrid { Children = { sheet } }));
        var pages = new SkUiCarouselView { Loop = false, ItemEffect = new SkUiScaleEffect(), ItemsSource = new[] { 0, 1, 2 }, ItemTemplate = selector };
        using var surface = new SkUiTestSurface(pages, Width, Height);
        var time = 0d;
        Settle(surface, ref time);
        pages.Position = 1;
        Settle(surface, ref time);
        Assert.Equal(Height - InsetWindow.Insets.Top, sheet.Position, 1);
        Assert.Equal(Width - InsetWindow.Insets.HorizontalThickness, content.Width, 1);
    }
}
