using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Per-tree color schemes (decision D9 of plan 1.19, step C4): <see cref="SkUiView.ColorScheme"/> and
/// <see cref="SkUiCoreNode.ColorScheme"/> give a subtree the colors the app-wide scheme would, scoped as looks are.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class TreeSchemeTests
{
    private const int Width = 200;
    private const int Height = 420;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASubtreeDrawsAsTheAppWouldWithItsScheme(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            var dark = new DarkSkUiColorScheme();
            SkUiColorScheme.Current = dark;
            using var appDark = new SkUiTestSurface(PaintTimeColorTests.Build(core), Width, Height);
            var expected = PaintTimeColorTests.Pixels(appDark);

            var light = new LightSkUiColorScheme();
            SkUiColorScheme.Current = light;
            var root = PaintTimeColorTests.Build(core);
            SetScheme(root, core, dark);
            using var scoped = new SkUiTestSurface(root, Width, Height);

            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
            Assert.Same(light, SkUiColorScheme.Current); // the scope ends with the frame
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetColorsWinOverTheSubtreesScheme(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            using var plain = new SkUiTestSurface(PaintTimeColorTests.Build(core, setColors: true), Width, Height);
            var expected = PaintTimeColorTests.Pixels(plain);

            // The tokens the set colors replace differ; the rest (backgrounds of chips, …) stay the app's.
            var root = PaintTimeColorTests.Build(core, setColors: true);
            SetScheme(root, core, new LightSkUiColorScheme { Accent = Colors.Orange, DefaultForeground = Colors.Purple, TrackOff = Colors.Brown });
            using var scoped = new SkUiTestSurface(root, Width, Height);

            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALightCardInADarkPageDrawsAsTheLightApp(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            var light = new LightSkUiColorScheme();
            SkUiColorScheme.Current = light;
            using var appLight = new SkUiTestSurface(PaintTimeColorTests.Build(core), Width, Height);
            var expected = PaintTimeColorTests.Pixels(appLight);

            // The nearest scheme wins: the page is dark, the card inside it light.
            SkUiColorScheme.Current = new DarkSkUiColorScheme();
            var card = PaintTimeColorTests.Build(core);
            SetScheme(card, core, light);
            var page = new SkUiContentView { Content = card, ColorScheme = new DarkSkUiColorScheme() };
            using var scoped = new SkUiTestSurface(page, Width, Height);

            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingOrClearingTheSchemeRedrawsTheSubtree(bool core)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            using var appLight = new SkUiTestSurface(PaintTimeColorTests.Build(core), Width, Height);
            var light = PaintTimeColorTests.Pixels(appLight);
            var root = PaintTimeColorTests.Build(core);
            using var surface = new SkUiTestSurface(root, Width, Height);
            Assert.Equal(light, PaintTimeColorTests.Pixels(surface));

            var dark = new DarkSkUiColorScheme();
            SetScheme(root, core, dark);
            SkUiTestHelpers.Arrange(root, Width, Height);
            var darkPixels = PaintTimeColorTests.Pixels(surface);
            Assert.NotEqual(light, darkPixels);

            // A token changed in place on the tree's scheme redraws as the app's does (the live surface marks it on CurrentTokenChanged).
            var raised = 0;
            EventHandler handler = (_, _) => raised++;
            SkUiColorScheme.CurrentTokenChanged += handler;
            try
            {
                dark.Accent = Colors.Orange;
                Assert.Equal(1, raised);
            }
            finally
            {
                SkUiColorScheme.CurrentTokenChanged -= handler;
            }
            SkUiRenderInvalidation.MarkLookChanged(root);
            SkUiTestHelpers.Arrange(root, Width, Height);
            var orange = PaintTimeColorTests.Pixels(surface);
            Assert.NotEqual(darkPixels, orange);
            var fresh = PaintTimeColorTests.Build(core);
            SetScheme(fresh, core, dark);
            using var freshSurface = new SkUiTestSurface(fresh, Width, Height);
            Assert.Equal(PaintTimeColorTests.Pixels(freshSurface), orange);

            SetScheme(root, core, null);
            SkUiTestHelpers.Arrange(root, Width, Height);
            Assert.Equal(light, PaintTimeColorTests.Pixels(surface));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void ANodeTakesItsNewParentsScheme()
    {
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var dark = new DarkSkUiColorScheme { Accent = Colors.Red };
            var toggle = new SkUiSwitch { IsToggled = true, WidthRequest = 60, HeightRequest = 40 };
            var darkBox = new SkUiContentView { Content = toggle, ColorScheme = dark };
            var plainBox = new SkUiContentView();
            var root = new SkUiVerticalStackLayout { Children = { darkBox, plainBox } };
            using var surface = new SkUiTestSurface(root, 100, 100);
            surface.Frame(0);
            Assert.True(Reds(surface) > 100);

            darkBox.Content = null;
            plainBox.Content = toggle;
            SkUiTestHelpers.Arrange(root, 100, 100);
            surface.Frame(16);
            Assert.Equal(0, Reds(surface));

            // A Core node moved between parents follows them too.
            var coreToggle = new SkUiCoreSwitch().SetIsToggled(true);
            coreToggle.SetWidth(60).SetHeight(40);
            var darkStack = new SkUiCoreVerticalStackLayout().Add(coreToggle);
            darkStack.SetColorScheme(dark);
            var plainStack = new SkUiCoreVerticalStackLayout();
            var host = new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(darkStack).Add(plainStack));
            using var coreSurface = new SkUiTestSurface(host, 100, 100);
            coreSurface.Frame(0);
            Assert.True(Reds(coreSurface) > 100);
            darkStack.Remove(coreToggle);
            plainStack.Add(coreToggle);
            SkUiTestHelpers.Arrange(host, 100, 100);
            coreSurface.Frame(16);
            Assert.Equal(0, Reds(coreSurface));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void ASchemeNoTreeUsesStaysQuiet()
    {
        // Only the current scheme and schemes set on a view or node redraw surfaces when a token changes.
        var raised = 0;
        EventHandler handler = (_, _) => raised++;
        SkUiColorScheme.CurrentTokenChanged += handler;
        try
        {
            var unused = new DarkSkUiColorScheme();
            _ = new SkUiContentView { ColorScheme = new DarkSkUiColorScheme() };
            unused.Accent = Colors.Orange;
            Assert.Equal(0, raised);
        }
        finally
        {
            SkUiColorScheme.CurrentTokenChanged -= handler;
        }
    }

    [Theory]
    [MemberData(nameof(ImplicitStyleTests.DrawnViewTypes), MemberType = typeof(ImplicitStyleTests))]
    public void EveryDrawnControlDrawsWithItsSubtreesScheme(Type type)
    {
        using var font = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiColorScheme.Current;
        try
        {
            // Every token differs from the app's, so a color read outside the subtree's scope shows.
            var scheme = new DarkSkUiColorScheme { Accent = Colors.Red, Muted = Colors.Green, TrackOff = Colors.Blue };
            SkUiColorScheme.Current = scheme;
            using var app = new SkUiTestSurface(new SkUiContentView { Content = Create(type) }, 240, 160);
            var expected = PaintTimeColorTests.Pixels(app);

            SkUiColorScheme.Current = new LightSkUiColorScheme();
            using var scoped = new SkUiTestSurface(new SkUiContentView { Content = Create(type), ColorScheme = scheme }, 240, 160);
            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MarkdownBuildsWithItsSubtreesScheme(bool moved)
    {
        // A document's blocks are built away from drawing (on another thread when long): the scheme is read on the UI thread first.
        using var font = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            var scheme = new DarkSkUiColorScheme { Accent = Colors.Red };
            SkUiColorScheme.Current = scheme;
            using var app = new SkUiTestSurface(new SkUiContentView { Content = Markdown() }, 240, 160);
            var expected = PaintTimeColorTests.Pixels(app);

            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var markdown = Markdown();
            var box = new SkUiContentView();
            var root = new SkUiVerticalStackLayout { Children = { box } };
            if (moved)
            {
                // Built under the app's scheme first, then moved under a subtree with its own.
                var plain = new SkUiContentView { Content = markdown };
                root.Children.Insert(0, plain);
                SkUiTestHelpers.Arrange(root, 240, 160);
                plain.Content = null;
                root.Children.Remove(plain);
            }
            box.ColorScheme = scheme;
            box.Content = markdown;
            using var scoped = new SkUiTestSurface(root, 240, 160);
            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Fact]
    public void MarkdownMathTakesItsSubtreesFontScale()
    {
        // Formulas are typeset at a size read on the UI thread, outside the subtree's scope: it must be the subtree look's scale.
        using var font = SkUiTestHelpers.UseBundledFont();
        var math = new RecordingMathRenderer();
        var markdown = Markdown();
        markdown.MathRenderer = math;
        markdown.Text = "$$\nx\n$$";
        var box = new SkUiContentView { Look = new DefaultSkUiLook { FontScale = 1.5 }, Content = markdown };
        using var surface = new SkUiTestSurface(new SkUiVerticalStackLayout { Children = { box } }, 240, 160);
        PaintTimeColorTests.Pixels(surface);

        var context = math.Contexts[^1];
        Assert.True(Math.Abs(context.ScaledFontSize - context.FontSize * 1.5) < 0.001, $"{context.ScaledFontSize} for {context.FontSize}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAppSchemeSwapBuildsMarkdownOnce(bool ownScheme)
    {
        // A surface connected before the document walks its tree on the swap first (as SkUiViewHandler.OnLookChanged), then the
        // document's own CurrentChanged handler runs: one build between them, none under a subtree with its own scheme.
        using var font = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var root = new SkUiVerticalStackLayout();
            EventHandler walk = (_, _) => SkUiRenderInvalidation.MarkLookChanged(root);
            SkUiColorScheme.CurrentChanged += walk;
            try
            {
                var math = new RecordingMathRenderer();
                var markdown = Markdown();
                markdown.MathRenderer = math;
                markdown.Text = "$$\nx\n$$";
                var box = new SkUiContentView { Content = markdown };
                if (ownScheme)
                    box.ColorScheme = new LightSkUiColorScheme();
                root.Children.Add(box);
                using var surface = new SkUiTestSurface(root, 240, 160);
                PaintTimeColorTests.Pixels(surface);
                var builds = math.Contexts.Count;

                SkUiColorScheme.Current = new DarkSkUiColorScheme();
                Assert.Equal(builds + (ownScheme ? 0 : 1), math.Contexts.Count);
            }
            finally
            {
                SkUiColorScheme.CurrentChanged -= walk;
            }
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    private sealed class RecordingMathRenderer : Markdown.ISkUiMarkdownMathRenderer
    {
        public List<Markdown.SkUiMarkdownMathContext> Contexts { get; } = [];

        public SkUiCoreNode? CreateBlock(string latex, Markdown.SkUiMarkdownMathContext context)
        {
            lock (Contexts)
                Contexts.Add(context);
            return null;
        }

        public SkUiInlineObject? CreateInline(string latex, Markdown.SkUiMarkdownMathContext context) => null;
    }

    [Fact]
    public void ASheetsDescriptionTakesItsSubtreesMutedColor()
    {
        var scheme = new LightSkUiColorScheme { Muted = Colors.Green };
        var sheet = DescribedSheet();
        var root = new SkUiGrid { Children = { sheet } };
        SkUiTestHelpers.Arrange(root, 300, 500);
        sheet.IsOpen = true;
        SkUiTestHelpers.Arrange(root, 300, 500);
        var description = Descendants(sheet).OfType<SkUiLabel>().Single(label => label.Text == Described);
        Assert.Equal(SkUiColorScheme.Current.Muted, description.TextColor);

        root.ColorScheme = scheme;
        SkUiTestHelpers.Arrange(root, 300, 500);
        Assert.Equal(Colors.Green, description.TextColor);
    }

    [Fact]
    public void AnOpenSheetDrawnOnTheOverlayTakesANestedLayoutsSchemeAndLook()
    {
        // The open sheet is drawn on the surface root's overlay layer, not in its layout: a scheme or look set on the layout
        // (not the root) reaches it through its logical parent.
        using var font = SkUiTestHelpers.UseBundledFont();
        var sheet = DescribedSheet();
        var area = new SkUiGrid { Children = { sheet } };
        var root = new SkUiGrid { Children = { new SkUiBox(), area } };
        using var surface = new SkUiTestSurface(root, 300, 500);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Equal([sheet], root.SurfaceOverlay.Shown);
        var description = Descendants(sheet).OfType<SkUiLabel>().Single(label => label.Text == Described);
        description.FontFamily = SkUiTestHelpers.BundledFontFamily;
        Settle(surface, ref time);
        Assert.Equal(SkUiColorScheme.Current.Muted, description.TextColor);
        var height = description.Height;

        area.ColorScheme = new LightSkUiColorScheme { Muted = Colors.Green };
        Settle(surface, ref time);
        Assert.Equal(Colors.Green, description.TextColor);

        area.Look = new DefaultSkUiLook { FontScale = 2 };
        Settle(surface, ref time);
        Assert.True(description.Height > height * 1.5, $"{description.Height} vs {height}");
    }

    [Fact]
    public void AnOpenSheetWithoutATileTakesTheRootsScheme()
    {
        // A tile layout draws only the children with a tile: an open sheet past them is drawn on the overlay layer all the same.
        using var font = SkUiTestHelpers.UseBundledFont();
        var sheet = DescribedSheet();
        var tiles = new SkUiTileLayout { TileSize = 100, MaximumRows = 1 };
        for (var index = 0; index < 5; index++)
            tiles.Children.Add(new SkUiBox());
        tiles.Children.Add(sheet);
        var root = new SkUiGrid { Children = { tiles } };
        using var surface = new SkUiTestSurface(root, 300, 500);
        var time = 0d;
        surface.Frame(time);
        sheet.IsOpen = true;
        Settle(surface, ref time);
        Assert.Equal([sheet], root.SurfaceOverlay.Shown);
        Assert.DoesNotContain(sheet, RenderChildren(tiles));
        var description = Descendants(sheet).OfType<SkUiLabel>().Single(label => label.Text == Described);
        Assert.Equal(SkUiColorScheme.Current.Muted, description.TextColor);

        root.ColorScheme = new LightSkUiColorScheme { Muted = Colors.Green };
        Settle(surface, ref time);
        Assert.Equal(Colors.Green, description.TextColor);
    }

    [Fact]
    public void SwipeItemTextTakesItsSubtreesForeground()
    {
        var scheme = new DarkSkUiColorScheme { DefaultForeground = Colors.Orange };
        var swipe = new SkUiSwipeView { Content = new SkUiBox { HeightRequest = 60 }, WidthRequest = 200 };
        swipe.RightItems = new SwipeItems { new SwipeItem { Text = "Archive" } }; // no background: the scheme's text color
        var root = new SkUiContentView { Content = swipe, ColorScheme = scheme };
        SkUiTestHelpers.Arrange(root, 200, 60);
        swipe.Open(OpenSwipeItem.RightItems, animated: false);
        SkUiTestHelpers.Arrange(root, 200, 60);
        var button = Descendants((SkUiView)swipe.GetItemsHost(OpenSwipeItem.RightItems)!).OfType<SkUiButton>().Single();
        Assert.Equal(Colors.Orange, button.TextColor);

        root.ColorScheme = null;
        SkUiTestHelpers.Arrange(root, 200, 60);
        Assert.Equal(SkUiColorScheme.Current.DefaultForeground, button.TextColor);
    }

    [Fact]
    public void WheelsMovedUnderASchemeDrawAsTheAppWould()
    {
        // The band behind the middle row and the column headers are views colored when the wheels are made.
        using var font = SkUiTestHelpers.UseBundledFont();
        var previous = SkUiColorScheme.Current;
        try
        {
            var scheme = new DarkSkUiColorScheme { Accent = Colors.Red, Muted = Colors.Green };
            SkUiColorScheme.Current = scheme;
            using var app = new SkUiTestSurface(new SkUiContentView { Content = Wheels() }, 240, 260);
            var expected = PaintTimeColorTests.Pixels(app);

            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var wheels = Wheels();
            var plain = new SkUiContentView { Content = wheels };
            SkUiTestHelpers.Arrange(plain, 240, 260);
            plain.Content = null;
            var root = new SkUiContentView { ColorScheme = scheme, Content = wheels };
            using var scoped = new SkUiTestSurface(root, 240, 260);
            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    private const string Described = "Thursday, 8:00 to 16:00";

    private static Markdown.SkUiMarkdownView Markdown() => new()
    {
        // The style first: text set under the default style starts a background build, which headless (no dispatcher) would
        // finish on a pool thread, alongside the in-place build the style change makes.
        MarkdownStyle = MauiSkiaUi.Markdown.SkUiMarkdownStyle.Default with
        {
            FontFamily = SkUiTestHelpers.BundledFontFamily,
            CodeFontFamily = SkUiTestHelpers.BundledFontFamily,
            MaximumInPlaceParseLength = int.MaxValue // built at once, deterministic
        },
        Text = "# Title\n\nBody text with a [link](https://example.com) and `code`.\n\n> A quote"
    };

    private static SkUiPickerWheels Wheels() => new SkUiPickerWheels { FontFamily = SkUiTestHelpers.BundledFontFamily }
        .AddColumn(new SkUiPickerColumn { ItemsSource = new[] { "1", "2", "3" }, Header = "Count", SelectedIndex = 1 })
        .AddColumn(new SkUiPickerColumn { ItemsSource = new[] { "days", "weeks" } });

    private static SkUiSheet DescribedSheet() => new()
    {
        Content = new SkUiBox { HeightRequest = 50 }, Title = "Shift", Description = Described, Detents = [SkUiSheetDetent.FitContent]
    };

    private static List<ISkUiRenderable> RenderChildren(ISkUiRenderable node)
    {
        var children = new List<ISkUiRenderable>();
        node.GetRenderChildren(children);
        return children;
    }

    private static void Settle(SkUiTestSurface surface, ref double time)
    {
        for (var frame = 0; frame < 60; frame++)
            surface.Frame(time += 16);
    }

    /// <summary>The drawn views under <paramref name="view"/>, depth first.</summary>
    private static IEnumerable<SkUiView> Descendants(SkUiView view)
    {
        foreach (var child in view.SkiaChildren.OfType<SkUiView>())
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    public static TheoryData<Type> CoreNodeTypes()
    {
        var data = new TheoryData<Type>();
        foreach (var type in typeof(SkUiCoreNode).Assembly.GetExportedTypes()
                     .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(SkUiCoreNode).IsAssignableFrom(type)
                         && type.GetConstructor(Type.EmptyTypes) is not null)
                     .OrderBy(type => type.FullName, StringComparer.Ordinal))
            data.Add(type);
        return data;
    }

    [Theory]
    [MemberData(nameof(CoreNodeTypes))]
    public void EveryCoreNodeDrawsWithItsSubtreesScheme(Type type)
    {
        using var font = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiColorScheme.Current;
        try
        {
            var scheme = new DarkSkUiColorScheme { Accent = Colors.Red, Muted = Colors.Green, TrackOff = Colors.Blue };
            SkUiColorScheme.Current = scheme;
            using var app = new SkUiTestSurface(new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(CreateNode(type))), 240, 160);
            var expected = PaintTimeColorTests.Pixels(app);

            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var node = CreateNode(type);
            var wrapper = new SkUiCoreVerticalStackLayout().Add(node);
            wrapper.SetColorScheme(scheme);
            using var scoped = new SkUiTestSurface(new SkUiCoreHost().SetContent(wrapper), 240, 160);
            Assert.Equal(expected, PaintTimeColorTests.Pixels(scoped));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    [Theory]
    [MemberData(nameof(ImplicitStyleTests.DrawnViewTypes), MemberType = typeof(ImplicitStyleTests))]
    public void EveryDrawnControlMadeBeforeTheAppSchemeChangesDrawsAsAFreshOne(Type type)
    {
        using var font = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiColorScheme.Current;
        try
        {
            SkUiColorScheme.Current = new LightSkUiColorScheme();
            var root = new SkUiContentView { Content = Create(type) };
            using var surface = new SkUiTestSurface(root, 240, 160);
            PaintTimeColorTests.Pixels(surface);

            SkUiColorScheme.Current = new DarkSkUiColorScheme { Accent = Colors.Red, Muted = Colors.Green, TrackOff = Colors.Blue };
            SkUiRenderInvalidation.MarkLookChanged(root); // what a live surface does on CurrentChanged
            SkUiTestHelpers.Arrange(root, 240, 160);
            using var fresh = new SkUiTestSurface(new SkUiContentView { Content = Create(type) }, 240, 160);
            Assert.Equal(PaintTimeColorTests.Pixels(fresh), PaintTimeColorTests.Pixels(surface));
        }
        finally
        {
            SkUiColorScheme.Current = previous;
        }
    }

    private static SkUiView Create(Type type) => (SkUiView)Activator.CreateInstance(type)!;

    private static SkUiCoreNode CreateNode(Type type) => (SkUiCoreNode)Activator.CreateInstance(type)!;

    private static void SetScheme(SkUiView root, bool core, SkUiColorScheme? scheme)
    {
        if (core)
            ((SkUiCoreHost)root).Content!.SetColorScheme(scheme);
        else
            root.ColorScheme = scheme;
    }

    /// <summary>How many pixels are the dark scheme's red accent (a switch's track that is on).</summary>
    private static int Reds(SkUiTestSurface surface) => surface.Bitmap.Pixels.Count(pixel => pixel == SKColors.Red);
}
