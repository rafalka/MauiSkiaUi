using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 S3 <see cref="SkUiCoreSheet"/>: a Core sheet shown over its anchor's surface on the same behaviour as <see cref="SkUiSheet"/>
/// (opening to a detent on the render thread, drags, the scrim, Escape and Back, results, the screen readers' pane, what it covers),
/// in open order with SkUi sheets, and taken off the surface when it closes.
/// </summary>
public class CoreSheetTests
{
    private const int Width = 400;
    private const int Height = 800;
    private static long _pointer = 190_000;

    /// <summary>A page button over the top of the surface and a Core anchor under it, in a host.</summary>
    private static SkUiVerticalStackLayout Page(out SkUiButton page, out SkUiCoreButton anchor)
    {
        page = new SkUiButton { Text = "Page", HeightRequest = 600 };
        anchor = new SkUiCoreButton();
        anchor.SetText("Open");
        var host = new SkUiCoreHost { HeightRequest = 50 }.SetContent(anchor);
        return new SkUiVerticalStackLayout { Children = { page, host } };
    }

    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 120; frame++)
            surface.Frame(time += 16);
    }

    private static void Tap(SkUiView root, Point at)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(1)));
        root.Touch(new(id, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1.02)));
    }

    /// <summary>A slow drag (no fling) from <paramref name="from"/> to <paramref name="to"/>, released after a pause.</summary>
    private static void Drag(SkUiView root, Point from, Point to, int steps = 6, double stepMs = 100)
    {
        var id = ++_pointer;
        root.Touch(new(id, SkUiTouchAction.Pressed, from, TimeSpan.Zero));
        for (var step = 1; step <= steps; step++)
        {
            var point = new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            root.Touch(new(id, SkUiTouchAction.Moved, point, TimeSpan.FromMilliseconds(step * stepMs)));
        }
        root.Touch(new(id, SkUiTouchAction.Released, to, TimeSpan.FromMilliseconds(steps * stepMs + 300)));
    }

    [Fact]
    public void DefaultsMatchTheSkUiSheet()
    {
        var core = new SkUiCoreSheet();
        var view = new SkUiSheet();
        Assert.Equal(view.Edge, core.Edge);
        Assert.Equal(view.Detents, core.Detents);
        Assert.Equal(view.SelectedDetentIndex, core.SelectedDetentIndex);
        Assert.Equal(view.IsOpen, core.IsOpen);
        Assert.Equal(view.IsModal, core.IsModal);
        Assert.Equal(view.DismissOnScrimTap, core.DismissOnScrimTap);
        Assert.Equal(view.IsDragEnabled, core.IsDragEnabled);
        Assert.Equal(view.HasGrabber, core.HasGrabber);
        Assert.Equal(view.CornerRadius, core.CornerRadius);
        Assert.Equal(view.Presentation, core.Presentation);
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetSelectedDetentIndex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetEdge((SkUiSheetEdge)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => core.SetCornerRadius(-2));
    }

    [Fact]
    public async Task ShowsOverTheSurfaceToItsDetentAndCompletesWithTheResult()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var opened = 0;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet =>
        {
            shown = sheet;
            sheet.Opened += (_, _) => opened++;
        });
        Assert.NotNull(shown);
        Assert.True(shown.IsOpen);
        Assert.True(root.SurfaceOverlay.HasViews);
        surface.Frame(time += 16);
        Assert.True(shown.Position < 400); // moving on the render thread
        Settle(surface, ref time);
        Assert.Equal(1, opened);
        Assert.Equal(400, shown.Position, 1); // half of the 800 the surface leaves
        Assert.False(task.IsCompleted);

        SkUiSheetClosedEventArgs? closed = null;
        shown.Closed += (_, args) => closed = args;
        shown.Close("done");
        Settle(surface, ref time);
        Assert.Equal("done", await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(closed!.IsDismissed);
        Assert.False(shown.IsOpen);
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Null(shown.Host);

        // Shown again, the same sheet opens again.
        var again = shown.ShowAsync<string>(anchor);
        Settle(surface, ref time);
        Assert.Equal(400, shown.Position, 1);
        await shown.CloseAsync().WaitAsync(TimeSpan.FromSeconds(1)).ContinueWith(_ => { });
        Settle(surface, ref time);
        Assert.Null(await again.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task TheScrimTakesPointersAndATapDismisses()
    {
        var root = Page(out var page, out var anchor);
        var pageTaps = 0;
        page.Clicked += (_, _) => pageTaps++;
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet =>
        {
            shown = sheet;
            sheet.DismissOnScrimTap = false;
        });
        Settle(surface, ref time);
        Tap(root, new Point(200, 100));
        Settle(surface, ref time);
        Assert.Equal(0, pageTaps); // the scrim took it
        Assert.True(shown!.IsOpen);

        shown.DismissOnScrimTap = true;
        Tap(root, new Point(200, 100));
        Settle(surface, ref time);
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, pageTaps);

        // Not modal: no scrim, the page under it takes the tap, and the panel does not.
        task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet =>
        {
            shown = sheet;
            sheet.IsModal = false;
        });
        Settle(surface, ref time);
        Tap(root, new Point(200, 100));
        Assert.Equal(1, pageTaps);
        Tap(root, new Point(200, 500)); // on the panel
        Settle(surface, ref time);
        Assert.Equal(1, pageTaps);
        Assert.True(shown!.IsOpen);
        shown.Close(null);
        Settle(surface, ref time);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task DraggedBetweenDetentsAndAway()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var changes = new List<int>();
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet =>
        {
            shown = sheet;
            sheet.DetentChanged += (_, args) => changes.Add(args.CurrentIndex);
        });
        Settle(surface, ref time);

        Drag(root, new Point(200, 420), new Point(200, 60)); // up to the full detent
        Settle(surface, ref time);
        Assert.Equal(1, shown!.SelectedDetentIndex);
        Assert.Equal(800, shown.Position, 1);
        Assert.Equal([1], changes);

        Drag(root, new Point(200, 20), new Point(200, 780)); // down past the lowest detent: away
        Settle(surface, ref time);
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, shown.Position, 1);
    }

    /// <summary>A sheet set open before it is shown opens as it is shown: over the sheets opened in between.</summary>
    [Fact]
    public void ASheetSetOpenBeforeItIsShownGoesOverTheOnesOpenedMeanwhile()
    {
        var root = Page(out _, out var anchor);
        var placed = new SkUiSheet();
        root.Children.Add(placed);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var sheet = new SkUiCoreSheet();
        sheet.SetIsOpen(true);
        placed.IsOpen = true;
        Settle(surface, ref time);
        _ = sheet.ShowAsync<string>(anchor);
        Settle(surface, ref time);
        Assert.Equal(["SkUiSheet", "SkUiCoreSheetHost"], root.SurfaceOverlay.Shown.Select(static view => view.GetType().Name));
        Assert.True(ReferenceEquals(sheet, root.ModalPane));
        sheet.SetIsOpen(false);
        Settle(surface, ref time);
    }

    /// <summary>Released on its way to closed, the sheet holds no focus back any more.</summary>
    [Fact]
    public void DraggedAwayItLetsFocusGoToThePage()
    {
        var root = Page(out var page, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        _ = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Assert.False(page.Focus());

        Drag(root, new Point(200, 420), new Point(200, 700)); // 120 still showing, nearer closed than the lowest detent
        surface.Frame(time += 16);
        Assert.InRange(shown!.Position, 20, 130); // on its way
        Assert.True(page.Focus());
        Settle(surface, ref time);
        Assert.Equal(0, shown.Position, 1);
        Assert.True(page.IsFocused);
    }

    /// <summary>Its page is left while the user's release takes the sheet away: what awaits it completes.</summary>
    [Fact]
    public async Task DraggedAwayAsItsPageGoesItCompletes()
    {
        var root = Page(out _, out var anchor);
        var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Drag(root, new Point(200, 420), new Point(200, 700));
        surface.Frame(time += 16);
        Assert.InRange(shown!.Position, 20, 130); // on its way
        surface.Dispose();
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public async Task GrabberStepsThroughTheDetents()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Tap(root, new Point(200, 405)); // the grabber band at the panel's top
        Settle(surface, ref time);
        Assert.Equal(1, shown!.SelectedDetentIndex);
        Assert.Equal(800, shown.Position, 1);
        Assert.True(shown.StepDetent(up: false, wraps: false));
        Settle(surface, ref time);
        Assert.Equal(400, shown.Position, 1);
        shown.Close(null);
        Settle(surface, ref time);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ModalSheetIsAPaneThatEscapeAndBackClose()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var inside = new SkUiCoreButton();
        inside.SetText("Inside");
        var stack = new SkUiCoreVerticalStackLayout();
        stack.SetHeight(200);
        stack.Add(inside);
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, stack, sheet =>
        {
            shown = sheet;
            sheet.Title = "Breaks";
        });
        Settle(surface, ref time);
        Assert.Same(shown, root.ModalPane);
        var tree = SkUiSemanticsTree.Build(root);
        var pane = Assert.Single(tree.Panes);
        Assert.Equal(new SkUiSemanticsPane("Breaks", IsModal: true, SkUiStrings.Current.SheetPaneText, HasTitle: true), pane.Pane);
        Assert.True(tree.HasModalPane);
        Assert.False(pane.IsReadingStop); // its title is read as it appears; its elements are the stops
        Assert.DoesNotContain(tree.Flatten(), node => node.Label == "Page");
        Assert.Contains(tree.Flatten(), node => node.Label == "Inside");
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Tab));
        Assert.True(inside.IsFocused);

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Settle(surface, ref time);
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(root.ModalPane);
        Assert.Empty(SkUiSemanticsTree.Build(root).Panes);

        task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Assert.True(shown!.OnBackPressed());
        Settle(surface, ref time);
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(shown.OnBackPressed());
    }

    [Fact]
    public async Task HiddenWhileOpenItLetsGoOfTheSurfaceAndTakesItBackWhenShown()
    {
        // Review round 1: a hidden Core sheet stayed the modal pane (Tab and screen readers trapped in it) and kept covering.
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Assert.Same(shown, root.ModalPane);
        Assert.NotEmpty(root.SurfaceOverlay.Coverage);

        shown!.SetIsVisible(false);
        Settle(surface, ref time);
        Assert.Null(root.ModalPane);
        Assert.Empty(root.SurfaceOverlay.Coverage);
        Assert.False(shown.OnBackPressed());
        Assert.True(shown.IsOpen); // still open, as a hidden SkUiSheet

        shown.SetIsVisible(true);
        Settle(surface, ref time);
        Assert.Same(shown, root.ModalPane);
        Assert.NotEmpty(root.SurfaceOverlay.Coverage);
        shown.Close("back");
        Settle(surface, ref time);
        Assert.Equal("back", await task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task HiddenWithTheLayerItShowsOnItLetsGoOfTheSurface()
    {
        // PR review: hidden through an ancestor of its host (the overlay layer), the sheet stayed covering what it showed over.
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        Assert.Same(shown, root.ModalPane);
        Assert.NotEmpty(root.SurfaceOverlay.Coverage);

        root.SurfaceOverlay.IsVisible = false;
        Settle(surface, ref time);
        Assert.Null(root.ModalPane);
        Assert.Empty(root.SurfaceOverlay.Coverage);
        Assert.True(shown!.IsOpen);

        root.SurfaceOverlay.IsVisible = true;
        Settle(surface, ref time);
        Assert.Same(shown, root.ModalPane);
        Assert.NotEmpty(root.SurfaceOverlay.Coverage);
        shown.Close("back");
        Settle(surface, ref time);
        Assert.Equal("back", await task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData(SkUiSheetEdge.Start, SkUiSheetEdge.End)]
    [InlineData(SkUiSheetEdge.End, SkUiSheetEdge.Start)]
    public async Task ShownAgainFromTheOtherSideItsPanelMovesThere(SkUiSheetEdge first, SkUiSheetEdge second)
    {
        // Gallery report: a side sheet switched to the other edge opened with its panel still on the first edge's side (the strip
        // keeps its size, and a Core node skips an arrange at the same bounds), so it slid out of the surface.
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var sheet = new SkUiCoreSheet().SetContent(new SkUiCoreBox()).SetEdge(first);
        foreach (var edge in new[] { first, second, first })
        {
            sheet.SetEdge(edge);
            var task = sheet.ShowAsync<string>(anchor);
            Settle(surface, ref time);
            var panel = PanelBounds(surface);
            if (edge == SkUiSheetEdge.Start)
                Assert.Equal(0, panel.Left);
            else
                Assert.Equal(Width, panel.Right);
            Assert.True(panel.Width > 100, $"{edge}: {panel.Left}..{panel.Right}");
            sheet.Close(null);
            Settle(surface, ref time);
            await task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        // Switched while open (the gallery's editor): it moves to the other side.
        var open = sheet.ShowAsync<string>(anchor);
        Settle(surface, ref time);
        sheet.SetEdge(second);
        Settle(surface, ref time);
        var moved = PanelBounds(surface);
        if (second == SkUiSheetEdge.Start)
            Assert.Equal(0, moved.Left);
        else
            Assert.Equal(Width, moved.Right);
        Assert.True(moved.Width > 100, $"open, {second}: {moved.Left}..{moved.Right}");
        sheet.Close(null);
        Settle(surface, ref time);
        await open.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>The panel's columns on a row above its content, as drawn: the white run (the page under the scrim is dark).</summary>
    private static (int Left, int Right, int Width) PanelBounds(SkUiTestSurface surface)
    {
        const int row = 100;
        int left = -1, right = -1;
        for (var x = 0; x < surface.Bitmap.Width; x++)
        {
            var pixel = surface.Bitmap.GetPixel(x, row);
            if (pixel.Red < 240 || pixel.Green < 240 || pixel.Blue < 240)
                continue;
            if (left < 0)
                left = x;
            right = x + 1;
        }
        return (left, right, right - left);
    }

    [Fact]
    public async Task OpensInOrderWithSkUiSheets()
    {
        var root = Page(out _, out var anchor);
        var hostView = (SkUiCoreHost)root.Children[1];
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        SkUiCoreSheet? core = null;
        var coreTask = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => core = sheet);
        Settle(surface, ref time);
        SkUiSheet? view = null;
        var viewTask = SkUiSheet.ShowAsync<string>(hostView, new SkUiBox { HeightRequest = 200 }, sheet => view = sheet);
        Settle(surface, ref time);
        Assert.Same(view, root.ModalPane); // the later one is on top, of either layer
        Assert.Same(view, root.SurfaceOverlay.Shown[^1]);

        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape)); // the topmost closes first
        Settle(surface, ref time);
        Assert.Null(await viewTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Same(core, root.ModalPane);
        Assert.False(coreTask.IsCompleted);

        // A Core sheet opened after an SkUi sheet is above it; a non-modal one above is closed first by Escape.
        viewTask = SkUiSheet.ShowAsync<string>(hostView, new SkUiBox { HeightRequest = 200 }, sheet => view = sheet);
        Settle(surface, ref time);
        SkUiCoreSheet? top = null;
        var topTask = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(100), sheet =>
        {
            top = sheet;
            sheet.IsModal = false;
        });
        Settle(surface, ref time);
        Assert.Same(top!.Host, root.SurfaceOverlay.Shown[^1]);
        Assert.Same(view, root.ModalPane);
        Assert.True(root.FocusManager.KeyDown(SkUiKey.Escape));
        Settle(surface, ref time);
        Assert.Null(await topTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(viewTask.IsCompleted);

        view!.Close(null);
        core!.Close(null);
        Settle(surface, ref time);
        await Task.WhenAll(viewTask, coreTask).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public async Task CoversWhatItShowsOverOnTheOverlayLayer()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox().SetHeight(200), sheet => shown = sheet);
        Settle(surface, ref time);
        var overlay = root.SurfaceOverlay;
        Assert.Equal(new Rect(0, 0, Width, Height), Assert.Single(overlay.Coverage).Rect); // modal: its scrim, all of it

        shown!.IsModal = false;
        Assert.Equal(new Rect(0, 400, Width, 400), Assert.Single(overlay.Coverage).Rect); // its panel's band, as far as it shows

        shown.Close(null);
        Settle(surface, ref time);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(overlay.Coverage);
    }

    [Fact]
    public async Task DialogAndSideSheet()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var task = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox().SetHeight(120), sheet =>
        {
            shown = sheet;
            sheet.Presentation = SkUiSheetPresentation.Dialog;
            sheet.Title = "Delete";
            sheet.Description = "The shift goes.";
            var delete = new SkUiCoreButton();
            delete.SetText("Delete");
            sheet.Actions = delete;
        });
        Settle(surface, ref time);
        Assert.True(shown!.IsDialog);
        Assert.Equal(1, shown.Position);
        shown.Close(true);
        Settle(surface, ref time);
        Assert.True(await task.WaitAsync(TimeSpan.FromSeconds(5)));

        task = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox(), sheet =>
        {
            shown = sheet;
            sheet.Edge = SkUiSheetEdge.End;
        });
        Settle(surface, ref time);
        Assert.False(shown!.IsDialog);
        Assert.Equal(Width - 56, shown.Position, 1); // one full detent: the surface less the page margin, at most the look's width
        Assert.Equal(Width - 56, shown.Engine.MaximumHeight, 1);
        shown.Close(false);
        Settle(surface, ref time);
        Assert.False(await task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task FitContentSitsTheHeaderAndActionsAroundTheContent()
    {
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        SkUiCoreSheet? shown = null;
        var content = new SkUiCoreBox().SetHeight(100);
        var actions = new SkUiCoreBox().SetHeight(40);
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, content, sheet =>
        {
            shown = sheet;
            sheet.SetDetents(SkUiSheetDetent.FitContent).SetTitle("Title").SetActions(actions);
        });
        Settle(surface, ref time);
        var contentBounds = SkUiDiagnostics.GetRootBounds(content)!.Value;
        var actionsBounds = SkUiDiagnostics.GetRootBounds(actions)!.Value;
        Assert.True(contentBounds.Top > 800 - shown!.Position + 20); // below the grabber and the title
        Assert.True(actionsBounds.Top >= contentBounds.Bottom);
        Assert.True(actionsBounds.Bottom <= Height);
        Assert.Equal(shown.Engine.MaximumHeight, shown.Position, 1);

        // The content grows: the fitted detent follows.
        var before = shown.Position;
        content.SetHeight(200);
        Settle(surface, ref time);
        Assert.Equal(before + 100, shown.Position, 1);
        shown.Close(null);
        Settle(surface, ref time);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task CancelledOrReleasedSurfaceCompletesDismissed()
    {
        var root = Page(out _, out var anchor);
        var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        using var cancel = new CancellationTokenSource();
        var task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox(), cancellationToken: cancel.Token);
        Settle(surface, ref time);
        cancel.Cancel();
        Settle(surface, ref time);
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(await SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox(), cancellationToken: cancel.Token));

        task = SkUiCoreSheet.ShowAsync<string>(anchor, new SkUiCoreBox());
        Settle(surface, ref time);
        surface.Dispose(); // the page is gone
        Assert.Null(await task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public async Task AClosedHandlerCanShowTheSheetAgainAndOneThatThrowsLeavesNothingBehind()
    {
        // PR review: the host came off the surface in ShowAsync's own Closed handler, after the app's. A handler subscribed before it
        // that showed the sheet again was refused ("already shows"), and one that threw left the host on the overlay for good.
        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var sheet = new SkUiCoreSheet().SetContent(new SkUiCoreBox().SetHeight(200));
        Task<string?>? again = null;
        void ShowAgain(object? sender, SkUiSheetClosedEventArgs args)
        {
            sheet.Closed -= ShowAgain;
            again = sheet.ShowAsync<string>(anchor); // refused, it is faulted with "already shows"
        }
        sheet.Closed += ShowAgain; // before ShowAsync's own bookkeeping
        var first = sheet.ShowAsync<string>(anchor);
        Settle(surface, ref time);
        sheet.Close("first");
        Settle(surface, ref time);
        Assert.Equal("first", await first.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.NotNull(again);
        Assert.False(again.IsFaulted, again.Exception?.InnerException?.Message);
        Assert.Same(sheet, root.ModalPane);
        Assert.Single(root.SurfaceOverlay.Shown);

        void Throw(object? sender, SkUiSheetClosedEventArgs args) => throw new InvalidOperationException("app handler");
        sheet.Closed += Throw;
        Assert.Throws<InvalidOperationException>(() =>
        {
            sheet.Close("second");
            Settle(surface, ref time);
        });
        sheet.Closed -= Throw;
        Assert.Equal("second", await again!.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(root.SurfaceOverlay.HasViews);
        Assert.Null(root.ModalPane);

        var third = sheet.ShowAsync<string>(anchor); // shown again after a handler threw
        Settle(surface, ref time);
        Assert.Same(sheet, root.ModalPane);
        sheet.Close("third");
        Settle(surface, ref time);
        Assert.Equal("third", await third.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(root.SurfaceOverlay.HasViews);
    }

    [Fact]
    public async Task ShowingTwiceOrWithoutASurfaceIsRefused()
    {
        var detached = new SkUiCoreButton();
        await Assert.ThrowsAsync<InvalidOperationException>(() => SkUiCoreSheet.ShowAsync<string>(detached, new SkUiCoreBox()));

        var root = Page(out _, out var anchor);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        var sheet = new SkUiCoreSheet().SetContent(new SkUiCoreBox());
        var task = sheet.ShowAsync<string>(anchor);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sheet.ShowAsync<string>(anchor));
        var parented = new SkUiCoreBox();
        new SkUiCoreVerticalStackLayout().Add(parented);
        var other = new SkUiCoreSheet();
        Assert.Throws<InvalidOperationException>(() => other.SetActions(parented));
        Assert.Throws<InvalidOperationException>(() => other.SetContent(parented));
        Assert.Null(other.Actions);
        Assert.Null(other.Content);
        // PR review: the root of another host's tree has no parent but is owned by that host.
        var hostedRoot = new SkUiCoreBox();
        var otherHost = new SkUiCoreHost().SetContent(hostedRoot);
        Assert.Throws<InvalidOperationException>(() => other.SetActions(hostedRoot));
        Assert.Throws<InvalidOperationException>(() => other.SetContent(hostedRoot));
        Assert.Null(other.Actions);
        Assert.Null(other.Content);
        Assert.Same(hostedRoot, otherHost.Content);
        Assert.Same(otherHost, hostedRoot.HostOwner);
        Assert.Null(hostedRoot.Parent);
        sheet.Close(null);
        Settle(surface, ref time);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
