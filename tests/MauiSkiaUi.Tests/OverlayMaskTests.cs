using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 S2, overlay masks in their first form: while a drawn overlay (a sheet, a dialog, an autocomplete's list) covers a hosted native
/// view, the native view is frozen: captured, hidden and drawn as its snapshot under the overlay, so it takes no input, and a focused
/// field is unfocused first. It is live again once nothing covers it. Native views are faked: captures go through the test hook.
/// </summary>
[Collection(nameof(OverlayScrollTests))] // uses the static capture and unfocus hooks
public sealed class OverlayMaskTests : IDisposable
{
    private const int Width = 400;
    private const int Height = 800;

    private int _captures;
    private bool _captureFails;

    public OverlayMaskTests() =>
        SkUiMauiContentView.CaptureOverride = (_, done) =>
        {
            _captures++;
            if (_captureFails)
                return false;
            done(Magenta());
            return true;
        };

    public void Dispose()
    {
        SkUiMauiContentView.CaptureOverride = null;
        SkUiMauiContentView.UnfocusOverride = null;
    }

    private static SKImage Magenta()
    {
        using var bitmap = new SKBitmap(10, 10);
        bitmap.Erase(SKColors.Magenta);
        return SKImage.FromBitmap(bitmap);
    }

    private static SkUiMauiContentView Native(View? content = null) =>
        new() { Content = content ?? new BoxView(), HeightRequest = 100, ScrollMode = SkUiOverlayScrollMode.Live };

    /// <summary>A page with a native view at its top (y 0..100) and one near its bottom (y 650..750), and a sheet 200 high in it.</summary>
    private static SkUiGrid Page(SkUiSheet sheet, out SkUiMauiContentView top, out SkUiMauiContentView bottom, View? topContent = null)
    {
        top = Native(topContent);
        bottom = Native();
        var page = new SkUiVerticalStackLayout { Children = { top, new SkUiBox { HeightRequest = 550 }, bottom } };
        sheet.Content ??= new SkUiBox { HeightRequest = 200 };
        return new SkUiGrid { Children = { page, sheet }, BackgroundColor = Colors.White, HostsNativeViewsForTests = true };
    }

    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 120; frame++)
        {
            time += 16;
            surface.Frame(time);
        }
    }

    private static bool IsMagentaUnderAScrim(SKColor pixel) => pixel.Red > pixel.Green + 60 && pixel.Blue > pixel.Green + 60;

    [Fact]
    public void AModalSheetFreezesTheNativeViewsOnTheSurfaceUntilItCloses()
    {
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out var bottom);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        Assert.False(IsMagentaUnderAScrim(surface.Frame(time).GetPixel(200, 50)));
        Assert.False(top.IsCovered);

        sheet.IsOpen = true;
        // Frozen before the sheet draws over them: captured, hidden, and drawn as their snapshots under its scrim.
        Assert.True(top.IsCovered);
        Assert.True(bottom.IsCovered);
        Assert.True(top.IsShowingSnapshot);
        Assert.True(top.IsNativeHidden);
        Assert.True(bottom.IsShowingSnapshot);
        Settle(surface, ref time);
        Assert.True(top.IsShowingSnapshot);
        Assert.True(IsMagentaUnderAScrim(surface.Bitmap.GetPixel(200, 50)));
        Assert.Equal(2, _captures); // once each, not again on each frame or layout pass

        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(top.IsCovered);
        Assert.False(bottom.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.False(top.IsNativeHidden);
        Assert.False(bottom.IsShowingSnapshot);
        Assert.False(IsMagentaUnderAScrim(surface.Bitmap.GetPixel(200, 50)));
    }

    [Fact]
    public void ASheetThatIsNotModalFreezesOnlyWhatItsPanelCovers()
    {
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Fraction(1)] };
        var root = Page(sheet, out var top, out var bottom);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(bottom.IsCovered);
        Assert.True(bottom.IsShowingSnapshot);
        Assert.False(top.IsCovered);
        Assert.False(top.IsNativeHidden);

        // Raised to the whole height, it covers the top one too (frozen as the motion starts, not when it gets there).
        sheet.SelectedDetentIndex = 1;
        Assert.True(top.IsCovered);
        Settle(surface, ref time);
        Assert.True(top.IsCovered);
        Assert.True(top.IsShowingSnapshot);

        // Lowered again: the top one is live once the sheet rests.
        sheet.SelectedDetentIndex = 0;
        Settle(surface, ref time);
        Assert.False(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.True(bottom.IsCovered);

        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(bottom.IsCovered);
        Assert.False(bottom.IsShowingSnapshot);
    }

    [Fact]
    public void ANativeViewScrolledUnderAPanelFreezesAndScrolledOutComesBackLive()
    {
        var native = Native();
        var stack = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 650 }, native, new SkUiBox { HeightRequest = 2000 } } };
        var scroll = new SkUiScrollView { Content = stack };
        var sheet = new SkUiSheet { IsModal = false, Content = new SkUiBox { HeightRequest = 200 } };
        var root = new SkUiGrid { Children = { scroll, sheet }, HostsNativeViewsForTests = true };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(native.IsCovered); // y 650..750, under the panel
        Assert.True(native.IsShowingSnapshot);

        // The page under a sheet that is not modal still scrolls: out from under the panel, it is live; back under it, frozen.
        scroll.ScrollTo(0, 500); // y 150..250
        Assert.False(native.IsCovered);
        Assert.False(native.IsShowingSnapshot);
        scroll.ScrollTo(0, 0);
        Assert.True(native.IsCovered);
        Assert.True(native.IsShowingSnapshot);
    }

    [Fact]
    public void WhileTheUserDragsASheetItCoversAsFarAsItCanOpen()
    {
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Fraction(1)] };
        var root = Page(sheet, out var top, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.False(top.IsCovered);

        // Held a little higher: it may go all the way up, so the top one freezes before the panel can reach it.
        var id = 990_001L;
        root.Touch(new(id, SkUiTouchAction.Pressed, new Point(200, 700), TimeSpan.FromMilliseconds(time)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 680), TimeSpan.FromMilliseconds(time + 100)));
        root.Touch(new(id, SkUiTouchAction.Moved, new Point(200, 660), TimeSpan.FromMilliseconds(time + 200)));
        Assert.True(top.IsCovered);

        // Let go so near its detent that it goes back there: the top one is live once it rests.
        root.Touch(new(id, SkUiTouchAction.Released, new Point(200, 660), TimeSpan.FromMilliseconds(time + 1200)));
        time += 1200;
        Settle(surface, ref time);
        Assert.Equal(0, sheet.SelectedDetentIndex);
        Assert.False(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
    }

    [Fact]
    public async Task ASheetShownOnTheOverlayFreezesThePageUntilItIsTakenOff()
    {
        var sheet = new SkUiSheet { IsOpen = false };
        var root = Page(sheet, out var top, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        SkUiSheet? shown = null;
        var result = SkUiSheet.ShowAsync<string>(top, new SkUiBox { HeightRequest = 200 }, configured => shown = configured);
        surface.Frame(time);
        Assert.NotNull(shown);
        Assert.True(top.IsCovered);
        Assert.True(top.IsShowingSnapshot);
        Settle(surface, ref time);

        shown.Close("done");
        Settle(surface, ref time);
        Assert.Equal("done", await result.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.False(root.SurfaceOverlay.IsCovering);
    }

    [Fact]
    public void AFocusedNativeFieldThatASheetCoversLosesFocusAndFreezes()
    {
        var field = new Entry();
        var unfocused = 0;
        SkUiMauiContentView.UnfocusOverride = element =>
        {
            unfocused++;
            ((IView)element).IsFocused = false;
        };
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _, field);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        // Android keeps the soft keyboard up when a view's focus is cleared: it is hidden after the focus went.
        var keyboardHidden = 0;
        top.KeyboardHiddenForTests = () =>
        {
            Assert.False(field.IsFocused);
            keyboardHidden++;
        };
        ((IView)field).IsFocused = true;

        sheet.IsOpen = true;
        Assert.Equal(1, unfocused);
        Assert.Equal(1, keyboardHidden);
        Assert.False(field.IsFocused);
        Assert.True(top.IsShowingSnapshot);
        Settle(surface, ref time);
        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(top.IsShowingSnapshot);
    }

    [Fact]
    public void AFieldThatKeepsFocusStaysLiveAndFreezesWhenItLetsGo()
    {
        var field = new Entry();
        SkUiMauiContentView.UnfocusOverride = _ => { }; // focus leaves later (or not at all)
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _, field);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        ((IView)field).IsFocused = true;

        sheet.IsOpen = true;
        Assert.True(top.IsCovered);
        Assert.False(top.IsShowingSnapshot); // a focused control stays live
        Assert.False(top.IsNativeHidden);

        ((IView)field).IsFocused = false;
        Assert.True(top.IsShowingSnapshot);
        Settle(surface, ref time);

        // Focused again while covered (by the app): live again, as a focused control always is.
        ((IView)field).IsFocused = true;
        Assert.False(top.IsShowingSnapshot);
        Assert.False(top.IsNativeHidden);
    }

    [Fact]
    public void ANativeViewInASheetIsFrozenOnlyByASheetOpenedOverIt()
    {
        var inside = Native();
        var lower = new SkUiSheet { Content = new SkUiVerticalStackLayout { Children = { inside, new SkUiBox { HeightRequest = 100 } } } };
        var upper = new SkUiSheet { Content = new SkUiBox { HeightRequest = 400 } };
        var root = new SkUiGrid { Children = { new SkUiBox(), lower, upper }, HostsNativeViewsForTests = true };
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        lower.IsOpen = true;
        Settle(surface, ref time);
        Assert.False(inside.IsCovered); // its own sheet's content

        upper.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(inside.IsCovered);
        Assert.True(inside.IsShowingSnapshot);

        upper.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(inside.IsCovered);
        Assert.False(inside.IsShowingSnapshot);
    }

    [Fact]
    public void ACoveredNativeViewThatCannotBeCapturedIsHidden()
    {
        _captureFails = true;
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        sheet.IsOpen = true;
        Assert.True(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.True(top.IsNativeHidden); // not shown over the sheet

        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(top.IsNativeHidden);
    }

    [Fact]
    public void ANativeViewThatLeavesWhileCoveredIsLiveInItsNextPlace()
    {
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(top.IsShowingSnapshot);

        ((SkUiVerticalStackLayout)top.Parent!).Children.Remove(top);
        Assert.False(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.False(top.IsNativeHidden);
    }

    [Fact]
    public void AnAutoCompleteListFreezesOnlyTheNativeViewsUnderIt()
    {
        using var ui = TestUiContext.Install();
        using var font = SkUiTestHelpers.UseBundledFont();
        var field = new SkUiAutoComplete { FontFamily = SkUiTestHelpers.BundledFontFamily, ItemsSource = new[] { "Lugano", "Luzern", "Lausanne" } };
        var under = Native();
        var beside = Native();
        var root = new SkUiGrid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            Padding = new Thickness(20), // the list keeps the look's margin from the surface's edges: under the field exactly
            HostsNativeViewsForTests = true
        };
        root.Add(field, 0, 0);
        root.Add(under, 0, 1);
        root.Add(beside, 1, 1);
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();

        Assert.True(field.Focus());
        foreach (var character in "lu")
            root.FocusManager.KeyDown(SkUiKey.Character, character: character);
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.True(under.IsCovered);
        Assert.True(under.IsShowingSnapshot);
        Assert.False(beside.IsCovered); // the list is as wide as the field

        root.FocusManager.KeyDown(SkUiKey.Escape);
        surface.Frame();
        Assert.False(field.IsOpen);
        Assert.False(under.IsCovered);
        Assert.False(under.IsShowingSnapshot);
    }

    [Fact]
    public void OnASurfaceWithoutNativeViewsNothingIsFrozenAlsoWhenAHostMoves()
    {
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _);
        root.HostsNativeViewsForTests = false; // none attached (yet): the layer does not check its hosts, nor do they
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        sheet.IsOpen = true;
        Settle(surface, ref time);
        top.HeightRequest = 120; // laid out again under the open sheet
        Settle(surface, ref time);
        Assert.False(top.IsCovered);
        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(top.IsCovered);
        Assert.False(top.IsNativeHidden);
        Assert.Equal(0, _captures);
    }

    [Fact]
    public void ASheetScrolledUpByTheWheelCoversWhatItRisesOver()
    {
        // Wheel and trackpad scrolling never sets the track moving: the sheet covers more as soon as it shows further than it said.
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Fraction(1)] };
        var root = Page(sheet, out var top, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.False(top.IsCovered);

        sheet.TrackController.Wheel(0, -700);
        surface.Frame(time += 16);
        Assert.True(top.IsCovered);
        Assert.True(top.IsShowingSnapshot);

        sheet.TrackController.OnWheelRest();
        Settle(surface, ref time);
        Assert.Equal(1, sheet.SelectedDetentIndex);
        Assert.True(top.IsCovered);
    }

    [Fact]
    public void ANativeViewMovedToAnotherTreeIsCheckedThere()
    {
        // The overlay layer checks the native views registered with its root: one whose branch moved to another tree is checked there.
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _);
        var moved = Native();
        var branch = new SkUiVerticalStackLayout { Children = { moved } };
        var other = new SkUiGrid { Children = { branch }, HostsNativeViewsForTests = true };
        using var otherSurface = new SkUiTestSurface(other, Width, Height);
        otherSurface.Frame();
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.False(moved.IsCovered);

        other.Children.Remove(branch);
        ((SkUiVerticalStackLayout)top.Parent!).Children.Insert(0, branch);
        Assert.True(moved.IsCovered); // at once, laid out where it was: never live over the sheet until the next layout pass
        Settle(surface, ref time);
        Assert.True(moved.IsCovered);
        Assert.Contains(moved, root.NativeHosts!);
        Assert.DoesNotContain(moved, other.NativeHosts!);

        sheet.IsOpen = false;
        Settle(surface, ref time);
        Assert.False(moved.IsCovered);
        Assert.False(moved.IsShowingSnapshot);
    }
    [Fact]
    public void ANativeViewInABranchTakenOffTheSurfaceIsLiveAndLetGo()
    {
        var sheet = new SkUiSheet();
        var root = Page(sheet, out var top, out _);
        var native = Native();
        var branch = new SkUiVerticalStackLayout { Children = { native } };
        ((SkUiVerticalStackLayout)top.Parent!).Children.Add(branch);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(native.IsCovered);

        // The branch leaves (the host keeps its parent): the root no longer holds it, and it is no longer frozen.
        ((SkUiVerticalStackLayout)top.Parent!).Children.Remove(branch);
        Assert.DoesNotContain(native, root.NativeHosts!);
        Assert.False(native.IsCovered);
        Assert.False(native.IsShowingSnapshot); // hidden only as it is not shown (off any surface)
    }

    [Fact]
    public void ASheetWheeledDownLeavesWhatItUncoversLiveBeforeTheWheelPauses()
    {
        var sheet = new SkUiSheet { IsModal = false, Detents = [SkUiSheetDetent.FitContent, SkUiSheetDetent.Fraction(1)], SelectedDetentIndex = 1 };
        var root = Page(sheet, out var top, out var bottom);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.True(top.IsCovered);

        sheet.TrackController.Wheel(0, 650); // shows 150 of its 800: the top one is uncovered, the bottom one still covered
        surface.Frame(time += 16);
        Assert.False(top.IsCovered);
        Assert.False(top.IsShowingSnapshot);
        Assert.True(bottom.IsCovered);
    }

    [Fact]
    public void ADialogThatIsNotModalCoversTheStripItFadesInFromOnlyWhileItFades()
    {
        var sheet = new SkUiSheet { IsModal = false, Presentation = SkUiSheetPresentation.Dialog };
        var root = Page(sheet, out _, out _);
        using var surface = new SkUiTestSurface(root, Width, Height);
        var time = 0d;
        surface.Frame(time);

        sheet.IsOpen = true;
        surface.Frame(time += 16);
        var fading = Assert.Single(root.SurfaceOverlay.Coverage).Rect;
        Settle(surface, ref time);
        var open = Assert.Single(root.SurfaceOverlay.Coverage).Rect;
        Assert.Equal(fading.Top, open.Top, 3);
        Assert.Equal(fading.Height - 24, open.Height, 3); // the panel only, at rest
    }

    [Fact]
    public void AnAutoCompleteListThatMovesWithItsFieldFreezesWhatItMovesOnto()
    {
        using var ui = TestUiContext.Install();
        using var font = SkUiTestHelpers.UseBundledFont();
        var field = new SkUiAutoComplete { FontFamily = SkUiTestHelpers.BundledFontFamily, ItemsSource = new[] { "Lugano", "Luzern", "Lausanne" } };
        var spacer = new SkUiBox { HeightRequest = 400 };
        var scroll = new SkUiScrollView
        {
            Content = new SkUiVerticalStackLayout { Padding = new Thickness(20, 0), Children = { spacer, field, new SkUiBox { HeightRequest = 2000 } } }
        };
        // A native view fixed over the page at y 500..600, outside the scroller.
        var native = Native();
        native.VerticalOptions = LayoutOptions.Start;
        native.Margin = new Thickness(0, 500, 0, 0);
        var root = new SkUiGrid { Children = { scroll, native }, HostsNativeViewsForTests = true };
        using var surface = new SkUiTestSurface(root, Width, Height);
        surface.Frame();
        Assert.True(field.Focus());
        foreach (var character in "l")
            root.FocusManager.KeyDown(SkUiKey.Character, character: character);
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.True(native.IsCovered, $"list {SkUiDiagnostics.GetRootBounds(field.Dropdown.Popup!)}"); // the list under the field reaches it

        scroll.ScrollTo(0, 300); // the field and its list move up, off the native view
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.False(native.IsCovered, $"list {SkUiDiagnostics.GetRootBounds(field.Dropdown.Popup!)}");
        Assert.False(native.IsShowingSnapshot);

        scroll.ScrollTo(0, 0); // and back onto it
        surface.Frame();
        Assert.True(native.IsCovered);

        // Moved by the surface's layout (what is above the field shrinks): placed before the layer is laid out, read where it is now.
        spacer.HeightRequest = 100;
        surface.Frame();
        Assert.True(field.IsOpen);
        Assert.False(native.IsCovered, $"list {SkUiDiagnostics.GetRootBounds(field.Dropdown.Popup!)}");
    }
}
