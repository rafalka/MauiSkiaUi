using System.Collections.ObjectModel;
using System.ComponentModel;
using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Badges, phase 2 (1.22 B4, docs/design/Badges.md): counts with a maximum, icons, a badge's own painter, the motion as one
/// appears, goes or changes, and the look's badge drawing shared with tab headers and chips.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class BadgeContentTests : IDisposable
{
    private const int Size = 100;
    private static readonly TimeSpan Length = TimeSpan.FromSeconds(100); // the test's own time does not count
    private readonly List<string> _files = [];

    public void Dispose()
    {
        SkUiImageCache.ClearMemoryCache();
        foreach (var file in _files)
            File.Delete(file);
    }

    /// <summary>A solid image, already in the memory cache: it shows at once.</summary>
    private async Task<ImageSource> CachedIcon(SKColor color, int width = 12, int height = 12)
    {
        var path = Path.Combine(Path.GetTempPath(), "skui-badge-" + Guid.NewGuid().ToString("N") + ".png");
        _files.Add(path);
        await File.WriteAllBytesAsync(path, ImageLoadingTests.Png(color, width, height));
        await new SkUiCoreImage().SetSourceFile(path).LoadingTask;
        return ImageSource.FromFile(path);
    }

    /// <summary>A look whose badges take <see cref="Length"/> for each motion, linearly.</summary>
    private static DefaultSkUiLook SlowLook() => new()
    {
        TransitionProvider = static kind => kind is SkUiTransitionKind.BadgeAppear or SkUiTransitionKind.BadgeDisappear or SkUiTransitionKind.BadgeChange
            ? new SkUiTransition(Length, Easing.Linear)
            : SkUiTransition.None
    };

    /// <summary>A 40 × 40 red box at (30, 30) of a 100 × 100 root; a 20-DIP lime dot on it spans (60..80, 20..40).</summary>
    private static (SkUiContentView Root, SkUiBox Box) Scene()
    {
        var box = new SkUiBox { Color = Colors.Red, WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
        SkUiBadge.SetDotSize(box, 20);
        SkUiBadge.SetColor(box, Colors.Lime);
        return (new SkUiContentView { Padding = 30, Content = box, Look = SlowLook() }, box);
    }

    private static SkUiCoreHost CoreHost(SkUiCoreNode node) =>
        new SkUiCoreHost { WidthRequest = 40, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, ClipToBounds = false }.SetContent(node);

    private static bool IsLime(SKColor color) => color.Green > 200 && color.Red < 60 && color.Blue < 60 && color.Alpha > 200;

    private static int LimeAcross(SKBitmap frame) => Enumerable.Range(0, frame.Width).Count(x => IsLime(frame.GetPixel(x, 30)));

    private static TimeSpan After(double part) => SkUiRenderClock.Now + part * Length;

    private static SKRect Bounds(ISkUiRenderable node)
    {
        var props = SkUiRenderProps.Default;
        node.GetRenderProps(ref props);
        return props.AdornmentBounds;
    }

    // Counts.

    [Theory]
    [InlineData(null, 99, null)]
    [InlineData(-3, 99, null)]
    [InlineData(0, 99, null)]
    [InlineData(1, 99, "1")]
    [InlineData(99, 99, "99")]
    [InlineData(100, 99, "99+")]
    [InlineData(10, 9, "9+")]
    [InlineData(1234, int.MaxValue, "1234")]
    public void ACountShowsItsNumberUpToAMaximumAndNothingAtZero(int? count, int maximum, string? text)
    {
        var box = new SkUiBox();
        SkUiBadge.SetMaxCount(box, maximum);
        SkUiBadge.SetCount(box, count);
        var node = new SkUiCoreBox().SetBadgeCount(count);
        node.Badge?.SetMaxCount(maximum);
        Assert.Equal(text, box.BadgeState?.DisplayText);
        Assert.Equal(text is not null, box.BadgeState is { Shows: true });
        Assert.Equal(text, box.BadgeState?.SemanticText);
        Assert.Equal(text, node.Badge?.State.DisplayText);
    }

    [Fact]
    public void ATextWinsOverACount()
    {
        var box = new SkUiBox();
        SkUiBadge.SetCount(box, 5);
        SkUiBadge.SetText(box, "new");
        Assert.Equal("new", box.BadgeState!.DisplayText);
        SkUiBadge.SetText(box, ""); // a dot
        Assert.Equal("", box.BadgeState.DisplayText);
        SkUiBadge.SetText(box, null);
        Assert.Equal("5", box.BadgeState.DisplayText);
        SkUiBadge.SetCount(box, 6);
        Assert.Equal("6", box.BadgeState.DisplayText);
        SkUiBadge.SetMaxCount(box, 4);
        Assert.Equal("4+", box.BadgeState.DisplayText);
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiBadge.SetMaxCount(box, 0));
        box.SetValue(SkUiBadge.MaxCountProperty, 0);
        Assert.Equal(4, SkUiBadge.GetMaxCount(box));
    }

    private sealed class Inbox : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public int Unread
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Unread)));
            }
        }
    }

    [Fact]
    public void ACountBindsToAnInt()
    {
        using var _ = SkUiTestHelpers.UseTestDispatcher(); // bindings take changes on the dispatcher
        var inbox = new Inbox { Unread = 120 };
        var box = new SkUiBox { BindingContext = inbox };
        box.SetBinding(SkUiBadge.CountProperty, nameof(Inbox.Unread));
        Assert.Equal("99+", box.BadgeState!.DisplayText);
        inbox.Unread = 0;
        Assert.False(box.BadgeState.Shows);
    }

    // Icons.

    [Fact]
    public async Task AnIconAloneIsDrawnInTheTextColorInARoundBadge()
    {
        var (root, box) = Scene();
        SkUiBadge.SetTextColor(box, Colors.Blue);
        SkUiBadge.SetIcon(box, await CachedIcon(SKColors.Yellow));
        using var surface = new SkUiTestSurface(root, Size, Size);
        var frame = surface.Frame();
        var bounds = Bounds(box);
        Assert.Equal((16f, 16f), (bounds.Width, bounds.Height)); // the look's least height, as round as high
        Assert.Equal(SKColors.Blue, frame.GetPixel(70, 30));
        Assert.True(IsLime(frame.GetPixel(70, 23)), "the badge around the icon");
        Assert.Null(box.BadgeState!.SemanticText); // read only with a description, as a dot
        SkUiBadge.SetSemanticDescription(box, "muted");
        Assert.Equal("muted", box.BadgeState.SemanticText);

        var node = new SkUiCoreBox().SetColor(Colors.Red).SetBadge(new SkUiCoreBadge().SetIcon(SkUiBadge.GetIcon(box)).SetTextColor(Colors.Blue).SetColor(Colors.Lime));
        using var core = new SkUiTestSurface(new SkUiContentView { Padding = 30, Content = CoreHost(node) }, Size, Size);
        Assert.Equal(frame.Bytes, core.Frame().Bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnIconSitsBeforeTheText(bool rightToLeft)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, box) = Scene();
        root.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        box.HorizontalOptions = LayoutOptions.Center;
        SkUiBadge.SetAlignment(box, SkUiBadgeAlignment.Center);
        SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetTextColor(box, Colors.Blue);
        SkUiBadge.SetText(box, "8");
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        var textOnly = Bounds(box).Width;
        SkUiBadge.SetIcon(box, await CachedIcon(SKColors.Yellow));
        var frame = surface.Frame(16);
        var bounds = Bounds(box);
        Assert.True(bounds.Width > textOnly + 8, $"{bounds.Width} with the icon, {textOnly} without");
        // The icon is a solid block: a column of it is all blue, one of the digit is not.
        bounds.Offset(30, 30);
        var solid = Enumerable.Range((int)bounds.Left, (int)bounds.Width)
            .Where(x => Enumerable.Range((int)bounds.MidY - 4, 8).All(y => frame.GetPixel(x, y) == SKColors.Blue)).ToList();
        Assert.InRange(solid.Count, 10, 12);
        Assert.Equal(rightToLeft, solid.Average() > bounds.MidX);
    }

    [Fact]
    public async Task ABadgeWithOnlyAnIconShowsOnceItIsLoaded()
    {
        using var _ = SkUiTestHelpers.UseTestDispatcher();
        var gate = new TaskCompletionSource();
        var bytes = ImageLoadingTests.Png(SKColors.Yellow, 12, 12);
        var (root, box) = Scene();
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        SkUiBadge.SetIcon(box, ImageSource.FromStream(async token => { await gate.Task.WaitAsync(token); return new MemoryStream(bytes); }));
        surface.Frame(16);
        Assert.False(box.BadgeState!.Shows);
        gate.SetResult();
        await box.BadgeState.IconLoad;
        Assert.True(box.BadgeState.Shows);
        Assert.True(box.BadgeState.Motion!.IsRunning(SkUiRenderClock.Now)); // it grows in then
        Assert.True(IsLime(surface.Frame(After(1)).GetPixel(70, 23)));
        SkUiBadge.SetIcon(box, null);
        Assert.False(box.BadgeState.Shows);
    }

    [Fact]
    public void BindingsInsideAnIconResolveAgainstTheView()
    {
        var icon = new FileImageSource();
        icon.SetBinding(FileImageSource.FileProperty, ".");
        var box = new SkUiBox { BindingContext = "first.png" };
        SkUiBadge.SetIcon(box, icon);
        Assert.Equal("first.png", icon.File);
        Assert.Same(box, icon.Parent); // dynamic resources too
        box.BindingContext = "second.png";
        Assert.Equal("second.png", icon.File);
        SkUiBadge.SetIcon(box, null);
        Assert.Null(icon.Parent);
    }

    [Fact]
    public async Task AnIconWithoutASizeIsNone()
    {
        var (root, box) = Scene();
        SkUiBadge.SetIcon(box, await CachedIcon(SKColors.Yellow));
        SkUiBadge.SetIconSize(box, 0);
        var painted = new List<SkUiBadgePaint>();
        SkUiBadge.SetPainter(box, (_, paint) => painted.Add(paint));
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        var paint = Assert.Single(painted);
        Assert.True(paint.IsDot);
        Assert.Equal(20, paint.Bounds.Width);
    }

    // The painter.

    [Fact]
    public void ABadgesPainterDrawsTheShapeUnderTheText()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, box) = Scene();
        SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetText(box, "88");
        SkUiBadge.SetTextColor(box, Colors.White);
        var painted = new List<SkUiBadgePaint>();
        SkUiBadge.SetPainter(box, (canvas, paint) =>
        {
            painted.Add(paint);
            using var fill = new SKPaint();
            fill.Color = SKColors.Blue;
            canvas.DrawRect(paint.Bounds, fill);
        });
        using var surface = new SkUiTestSurface(root, Size, Size);
        var frame = surface.Frame();
        var paint = Assert.Single(painted);
        Assert.False(paint.IsDot);
        Assert.Equal(SKColors.Lime, paint.Fill);
        Assert.Equal(Bounds(box), paint.Bounds);
        var (left, top) = ((int)paint.Bounds.Left + 30, (int)paint.Bounds.Top + 30);
        Assert.Equal(SKColors.Blue, frame.GetPixel(left + 1, top + 1)); // square: the look's is round there
        Assert.Contains(Enumerable.Range(left, (int)paint.Bounds.Width), x => frame.GetPixel(x, top + 8).Red > 128); // the text over it
        SkUiBadge.SetPainter(box, null);
        Assert.NotEqual(SKColors.Blue, surface.Frame(16).GetPixel(left + 1, top + 1));
    }

    // Motion.

    [Fact]
    public void ABadgeGrowsInWithoutRecordingEachFrame()
    {
        var (root, box) = Scene();
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        SkUiBadge.SetText(box, "");
        Assert.Equal(0, LimeAcross(surface.Frame(SkUiRenderClock.Now)));
        var recorded = surface.RecordedPictures;
        Assert.InRange(LimeAcross(surface.Frame(After(0.5))), 8, 11); // half of 20
        Assert.True(surface.NeedsFrame);
        Assert.InRange(LimeAcross(surface.Frame(After(0.8))), 14, 17);
        Assert.Equal(recorded, surface.RecordedPictures);
        Assert.InRange(LimeAcross(surface.Frame(After(1.1))), 18, 20);
        Assert.False(surface.NeedsFrame);
    }

    [Fact]
    public void ABadgeSetBeforeItsViewWasDrawnShowsAtOnce()
    {
        var (root, box) = Scene();
        SkUiBadge.SetText(box, "");
        Assert.Null(box.BadgeState!.Motion);
        using var surface = new SkUiTestSurface(root, Size, Size);
        Assert.InRange(LimeAcross(surface.Frame()), 18, 20);
        Assert.False(surface.NeedsFrame);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABadgeWithoutMotionChangesAtOnce(bool reducedMotion)
    {
        var (root, box) = Scene();
        if (!reducedMotion)
            SkUiBadge.SetAnimatesChanges(box, false);
        var saved = SkUiMotion.ReduceMotion;
        SkUiMotion.ReduceMotion = reducedMotion;
        try
        {
            using var surface = new SkUiTestSurface(root, Size, Size);
            surface.Frame();
            SkUiBadge.SetText(box, "");
            Assert.InRange(LimeAcross(surface.Frame(16)), 18, 20);
            SkUiBadge.SetText(box, null);
            Assert.Equal(0, LimeAcross(surface.Frame(32)));
            Assert.Null(((ISkUiRenderable)box).RenderState.Node.Adornment);
            Assert.False(surface.NeedsFrame);
        }
        finally
        {
            SkUiMotion.ReduceMotion = saved;
        }
    }

    [Fact]
    public void AHiddenBadgeShrinksAwayAndIsGoneAtTheEnd()
    {
        var (root, box) = Scene();
        SkUiBadge.SetText(box, "");
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        var recorded = surface.RecordedPictures;
        SkUiBadge.SetText(box, null);
        Assert.Null(box.BadgeState!.SemanticText); // not read any more
        Assert.InRange(LimeAcross(surface.Frame(After(0.5))), 8, 11);
        Assert.Equal(recorded, surface.RecordedPictures); // the picture it had
        Assert.NotNull(((ISkUiRenderable)box).RenderState.Node.Adornment);

        box.AnimationClock!.Tick(box.AnimationClock.FrameTime + Length);
        Assert.Equal(0, LimeAcross(surface.Frame(After(1.1))));
        Assert.Null(((ISkUiRenderable)box).RenderState.Node.Adornment);
        Assert.Null(box.BadgeState.Motion);
        Assert.True(Bounds(box).IsEmpty);
        Assert.False(surface.NeedsFrame);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AShrinkingBadgeOutlivesChangesOfItsView(bool core, bool resize)
    {
        var node = new SkUiCoreBox().SetColor(Colors.Red);
        var (root, box) = Scene();
        var host = CoreHost(node);
        if (core)
        {
            root.Content = host;
            node.SetBadge(new SkUiCoreBadge().SetText("").SetDotSize(20).SetColor(Colors.Lime));
        }
        else
            SkUiBadge.SetText(box, "");
        SkUiView view = core ? host : box;
        ISkUiRenderable badged = core ? node : box;
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();

        // An emptied cart: no count, and its button is disabled or fits its new text.
        if (core)
            node.SetBadgeText(null);
        else
            SkUiBadge.SetText(box, null);
        if (resize)
        {
            view.WidthRequest = 36;
            SkUiTestHelpers.Arrange(root, Size, Size);
            Assert.Equal(36, view.Width);
        }
        else if (core)
            node.IsEnabled = false;
        else
            box.IsEnabled = false;
        Assert.InRange(LimeAcross(surface.Frame(After(0.5))), 8, 11);
        Assert.NotNull(badged.RenderState.Node.Adornment);

        var clock = root.AnimationClock!;
        clock.Tick(clock.FrameTime + Length);
        Assert.Equal(0, LimeAcross(surface.Frame(After(1.1))));
        Assert.Null(badged.RenderState.Node.Adornment);
    }

    [Fact]
    public void ABadgeShownAgainWhileItShrinksGrowsFromThere()
    {
        var (root, box) = Scene();
        SkUiBadge.SetText(box, "");
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        SkUiBadge.SetIsVisible(box, false);
        surface.Frame(SkUiRenderClock.Now);
        SkUiBadge.SetIsVisible(box, true);
        Assert.InRange(LimeAcross(surface.Frame(SkUiRenderClock.Now)), 17, 20);
        Assert.True(box.BadgeState!.LeavingBounds.IsEmpty);
        box.AnimationClock!.Tick(box.AnimationClock.FrameTime + Length); // the old end takes nothing away
        Assert.InRange(LimeAcross(surface.Frame(After(1.1))), 18, 20);
    }

    [Fact]
    public void AChangedCountBumpsTheBadgeAndComesBack()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, box) = Scene();
        SkUiBadge.SetFontFamily(box, SkUiTestHelpers.BundledFontFamily);
        SkUiBadge.SetCount(box, 1);
        using var surface = new SkUiTestSurface(root, Size, Size);
        // The top row of the badge at rest, and how far above it reaches.
        int Top(SKBitmap frame) => Enumerable.Range(0, Size).First(y => IsLime(frame.GetPixel(70, y)));
        var rest = Top(surface.Frame());
        SkUiBadge.SetCount(box, 2);
        Assert.Equal(rest, Top(surface.Frame(SkUiRenderClock.Now)));
        Assert.True(Top(surface.Frame(After(0.5))) < rest);
        Assert.Equal(rest, Top(surface.Frame(After(1.1))));
        Assert.False(surface.NeedsFrame);

        SkUiBadge.SetColor(box, Colors.Green); // not a new text
        Assert.False(box.BadgeState!.Motion!.IsRunning(After(1.1)));
        SkUiBadge.SetMaxCount(box, 50); // reads the same
        Assert.False(box.BadgeState.Motion.IsRunning(After(1.1)));
    }

    [Fact]
    public void ABumpDuringABumpGoesOnFromItsSize()
    {
        var transition = new SkUiTransition(TimeSpan.FromMilliseconds(200));
        var first = SkUiRenderAdornmentMotion.Bump(1.2f, transition);
        Thread.Sleep(120); // past the top, or near it on a slow machine: it has ended then, and the next starts at 1
        var next = SkUiRenderAdornmentMotion.Bump(1.2f, transition, first);
        var now = SkUiRenderClock.Now;
        Assert.Equal(first.ScaleAt(now), next.ScaleAt(now), 0.05f);
    }

    [Fact]
    public void ACoreBadgeMovesAsAnAttachedOneAndOneTakenOffGoesAtOnce()
    {
        var node = new SkUiCoreBox().SetColor(Colors.Red);
        var root = new SkUiContentView { Padding = 30, Content = CoreHost(node), Look = SlowLook() };
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        node.SetBadge(new SkUiCoreBadge().SetText("").SetDotSize(20).SetColor(Colors.Lime));
        Assert.InRange(LimeAcross(surface.Frame(After(0.5))), 8, 11);
        Assert.InRange(LimeAcross(surface.Frame(After(1.1))), 18, 20);
        node.SetBadgeText(null);
        Assert.False(Bounds(node).IsEmpty); // shrinking
        var badge = node.Badge!;
        node.Badge = null;
        Assert.True(Bounds(node).IsEmpty);
        Assert.Equal(0, LimeAcross(surface.Frame(After(0))));
        Assert.Null(badge.State.Motion);
    }

    [Fact]
    public void ABadgeThatLeavesWithItsViewIsLetGo()
    {
        var (root, box) = Scene();
        SkUiBadge.SetText(box, "");
        using var surface = new SkUiTestSurface(root, Size, Size);
        surface.Frame();
        SkUiBadge.SetText(box, null);
        surface.Frame(SkUiRenderClock.Now);
        root.Content = null;
        surface.Frame(SkUiRenderClock.Now);
        Assert.True(box.BadgeState!.LeavingBounds.IsEmpty);
        Assert.Null(box.BadgeState.Motion);
        Assert.False(root.AnimationClock!.IsRunning);
    }

    [Fact]
    public void RowsBoundToOtherItemsWhileScrollingDoNotBump()
    {
        var created = new List<SkUiBox>();
        var list = new SkUiCollectionView
        {
            Look = SlowLook(),
            ItemsSource = new ObservableCollection<int>(Enumerable.Range(1, 200)),
            ItemTemplate = new DataTemplate(() =>
            {
                var box = new SkUiBox { HeightRequest = 20 };
                box.SetBinding(SkUiBadge.CountProperty, ".");
                created.Add(box);
                return box;
            })
        };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = list }, Size, Size);
        surface.Frame();
        for (var offset = 0; offset < 2000; offset += 35)
        {
            list.ScrollView.ScrollTo(0, offset);
            SkUiTestHelpers.Arrange(surface.Root, Size, Size);
            surface.Frame(16);
        }
        Assert.InRange(created.Count, 5, 60); // recycled
        Assert.Contains(created, static box => box.BadgeState is { Shows: true, Host.TransitionClock: not null }); // drawn: a change of their own would bump
        Assert.All(created, static box => Assert.Null(box.BadgeState?.Motion));
    }

    // One drawing for every badge.

    [Fact]
    public void TabHeadersAndChipsDrawTheirBadgesWithTheLooksPainter()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var painted = new List<SkUiBadgePaint>();
        var look = new DefaultSkUiLook { BadgePainter = (_, paint) => painted.Add(paint) };
        var tabs = new SkUiTabView { Look = look };
        tabs.Tabs.Add(new SkUiTabItem("One", new SkUiBox()) { BadgeText = "" });
        tabs.Tabs.Add(new SkUiTabItem("Two", new SkUiBox()) { BadgeText = "12" });
        using (var surface = new SkUiTestSurface(new SkUiContentView { Content = tabs }, 300, 200))
            surface.Frame();
        Assert.Contains(painted, static paint => paint.IsDot && paint.Bounds.Width == 8);
        Assert.Contains(painted, static paint => !paint.IsDot && paint.Bounds.Height >= 16);

        painted.Clear();
        var chip = new SkUiChip { Text = "Chip", BadgeText = "3", BadgeColor = Colors.Blue, Look = look };
        using (var surface = new SkUiTestSurface(new SkUiContentView { Content = chip }, 300, 60))
            surface.Frame();
        Assert.Equal(SKColors.Blue, Assert.Single(painted).Fill);
    }
}

/// <summary>Badge values in XAML.</summary>
[Collection(RuntimeXamlCollection.Name)]
public sealed class BadgeXamlTests
{
    [Fact]
    public void XamlSetsACountAndAnIcon()
    {
        var root = new SkUiContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, """
            <sk:SkUiContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                <sk:SkUiBox sk:SkUiBadge.Count="120" sk:SkUiBadge.MaxCount="9" sk:SkUiBadge.Icon="bell.png" sk:SkUiBadge.IconSize="10" />
            </sk:SkUiContentView>
            """);
        var box = Assert.IsType<SkUiBox>(root.Content);
        Assert.Equal("9+", box.BadgeState!.DisplayText);
        Assert.Equal("bell.png", Assert.IsType<FileImageSource>(SkUiBadge.GetIcon(box)).File);
    }
}
