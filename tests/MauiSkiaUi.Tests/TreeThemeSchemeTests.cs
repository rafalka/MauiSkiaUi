using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A subtree's own color scheme that follows the app theme (1.22): with MAUI's <c>AppThemeBinding</c> on
/// <see cref="SkUiView.ColorScheme"/>, and with a <see cref="SkUiThemeColorScheme"/> on both layers (the popups of such a tree:
/// <see cref="PopupLookTests"/>).
/// </summary>
[Collection(GlobalStateCollection.Name)] // also loads XAML at runtime: the collection runs alone
public sealed class TreeThemeSchemeTests : IDisposable
{
    private const int Width = 200;
    private const int Height = 420;

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly Application? _previousApp = Application.Current;
    private readonly SkUiColorScheme _previousScheme = SkUiColorScheme.Current;
    private readonly SkUiLook _previousLook = SkUiLook.Current;
    private readonly ISkUiSystemTheme _previousTheme = SkUiColorScheme.SystemTheme;
    private readonly Application _app = new() { UserAppTheme = AppTheme.Light };

    public TreeThemeSchemeTests()
    {
        Application.Current = _app;
        SkUiColorScheme.Current = new LightSkUiColorScheme { Accent = Colors.Orange }; // neither variant's
    }

    public void Dispose()
    {
        SkUiColorScheme.FollowSystemTheme = false;
        SkUiColorScheme.SystemTheme = _previousTheme; // trees that follow the test's stop
        SkUiLook.Current = _previousLook;
        SkUiColorScheme.Current = _previousScheme;
        Application.Current = _previousApp;
        _font.Dispose();
        _ui.Dispose();
    }

    /// <summary>A window of the app showing <paramref name="content"/>: MAUI passes theme changes down the app's element tree.</summary>
    private void Attach(View content) => _app.AddLogicalChild(new Window(new ContentPage { Content = content }));

    private static string Expected(SkUiColorScheme scheme, bool core = false)
    {
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = PaintTimeColorTests.Build(core), ColorScheme = scheme }, Width, Height);
        return PaintTimeColorTests.Pixels(surface);
    }

    private static string Redraw(SkUiView root, SkUiTestSurface surface)
    {
        SkUiTestHelpers.Arrange(root, Width, Height);
        return PaintTimeColorTests.Pixels(surface);
    }

    private const string Attribute = """
        <sk:SkUiContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
            xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
            ColorScheme="{AppThemeBinding Light={x:Static sk:LightSkUiColorScheme.Instance}, Dark={x:Static sk:DarkSkUiColorScheme.Instance}}" />
        """;

    private const string Styled = """
        <sk:SkUiContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
            xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
          <sk:SkUiContentView.Style>
            <Style TargetType="sk:SkUiContentView">
              <Setter Property="ColorScheme" Value="{AppThemeBinding Light={x:Static sk:LightSkUiColorScheme.Instance}, Dark={x:Static sk:DarkSkUiColorScheme.Instance}}" />
            </Style>
          </sk:SkUiContentView.Style>
        </sk:SkUiContentView>
        """;

    [Theory]
    [InlineData(Attribute, false)]
    [InlineData(Attribute, true)] // Core nodes below the view
    [InlineData(Styled, false)]
    public void AnAppThemeBindingSwitchesAViewsScheme(string xaml, bool core)
    {
        var root = new SkUiContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        root.Content = PaintTimeColorTests.Build(core);
        Attach(root);
        using var surface = new SkUiTestSurface(root, Width, Height);
        Assert.Same(LightSkUiColorScheme.Instance, root.EffectiveColorScheme);
        Assert.Equal(Expected(LightSkUiColorScheme.Instance, core), PaintTimeColorTests.Pixels(surface));

        _app.UserAppTheme = AppTheme.Dark;
        _ui.RunPending();
        Assert.Same(DarkSkUiColorScheme.Instance, root.EffectiveColorScheme);
        Assert.Equal(Expected(DarkSkUiColorScheme.Instance, core), Redraw(root, surface));

        _app.UserAppTheme = AppTheme.Light;
        _ui.RunPending();
        Assert.Equal(Expected(LightSkUiColorScheme.Instance, core), Redraw(root, surface));
    }

    [Fact]
    public void AnAppThemeBindingFromCodeSwitchesAViewsScheme()
    {
        var root = new SkUiContentView { Content = PaintTimeColorTests.Build(core: false) };
        root.SetAppTheme<SkUiColorScheme>(SkUiView.ColorSchemeProperty, LightSkUiColorScheme.Instance, DarkSkUiColorScheme.Instance);
        Attach(root);
        using var surface = new SkUiTestSurface(root, Width, Height);
        Assert.Equal(Expected(LightSkUiColorScheme.Instance), PaintTimeColorTests.Pixels(surface));
        _app.UserAppTheme = AppTheme.Dark;
        _ui.RunPending();
        Assert.Equal(Expected(DarkSkUiColorScheme.Instance), Redraw(root, surface));
    }

    /// <summary>A view that is in no window meanwhile takes the theme once it is.</summary>
    [Fact]
    public void AnAppThemeBindingTakesTheThemeWhenTheViewIsAttached()
    {
        var root = new SkUiContentView { Content = new SkUiLabel() };
        root.SetAppTheme<SkUiColorScheme>(SkUiView.ColorSchemeProperty, LightSkUiColorScheme.Instance, DarkSkUiColorScheme.Instance);
        _app.UserAppTheme = AppTheme.Dark;
        _ui.RunPending();
        Attach(root);
        Assert.Same(DarkSkUiColorScheme.Instance, root.EffectiveColorScheme);
    }

    private static readonly SkUiColorScheme Light = new LightSkUiColorScheme { Accent = Colors.Teal };
    private static readonly SkUiColorScheme Dark = new DarkSkUiColorScheme { Accent = Colors.Gold };

    private static void SetScheme(SkUiView root, bool core, SkUiColorScheme? scheme)
    {
        if (core)
            ((SkUiCoreHost)root).Content!.SetColorScheme(scheme);
        else
            root.ColorScheme = scheme;
    }

    private static SkUiColorScheme Effective(SkUiView root, bool core) =>
        core ? ((SkUiCoreHost)root).Content!.EffectiveColorScheme : root.EffectiveColorScheme;

    private FollowSystemThemeTests.FakeTheme UseFakeTheme(bool isDark = false)
    {
        var theme = new FollowSystemThemeTests.FakeTheme { IsDark = isDark };
        SkUiColorScheme.SystemTheme = theme;
        return theme;
    }

    /// <summary>A headless surface that does what a live one does (<see cref="SkUiViewHandler"/>) when the look, a scheme or the theme changes.</summary>
    private sealed class LiveSurface : IDisposable
    {
        private readonly SkUiView _root;
        private readonly SkUiTestSurface _surface;
        private double _time;

        public LiveSurface(SkUiView root)
        {
            _root = root;
            _surface = new SkUiTestSurface(root, Width, Height);
            SkUiLook.CurrentChanged += OnLookChanged;
            SkUiColorScheme.CurrentChanged += OnLookChanged;
            SkUiColorScheme.CurrentTokenChanged += OnLookChanged;
            SkUiColorScheme.TreeThemeChanged += OnTreeThemeChanged;
        }

        /// <summary>How many nodes recorded their content in the last <see cref="Pixels"/>.</summary>
        public int Recorded { get; private set; }

        public string Pixels()
        {
            SkUiTestHelpers.Arrange(_root, Width, Height);
            var before = _surface.RecordedPictures;
            _surface.Frame(_time += 16);
            _surface.Frame(_time += 16);
            Recorded = _surface.RecordedPictures - before;
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(_surface.Bitmap.Bytes));
        }

        private void OnLookChanged(object? sender, EventArgs args) => SkUiRenderInvalidation.MarkLookChanged(_root);

        private void OnTreeThemeChanged(object? sender, EventArgs args) => SkUiRenderInvalidation.MarkThemeChanged(_root);

        public void Dispose()
        {
            SkUiLook.CurrentChanged -= OnLookChanged;
            SkUiColorScheme.CurrentChanged -= OnLookChanged;
            SkUiColorScheme.CurrentTokenChanged -= OnLookChanged;
            SkUiColorScheme.TreeThemeChanged -= OnTreeThemeChanged;
            _surface.Dispose();
        }
    }

    private static string Fresh(SkUiColorScheme scheme, bool core)
    {
        var root = PaintTimeColorTests.Build(core);
        SetScheme(root, core, scheme);
        using var surface = new LiveSurface(root);
        return surface.Pixels();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ATreeWithAPairSwitchesWithTheTheme(bool core, bool followSystemTheme)
    {
        var theme = UseFakeTheme();
        SkUiColorScheme.FollowSystemTheme = followSystemTheme;
        var root = PaintTimeColorTests.Build(core);
        SetScheme(root, core, new SkUiThemeColorScheme(Light, Dark));
        Assert.True(theme.Attached);
        using var surface = new LiveSurface(root);
        Assert.Equal(Fresh(Light, core), surface.Pixels());
        Assert.Same(Light, Effective(root, core)); // what it draws with, not the pair

        theme.Switch(isDark: true);
        Assert.Same(Dark, Effective(root, core));
        Assert.Equal(Fresh(Dark, core), surface.Pixels());

        SkUiColorScheme.FollowSystemTheme = false; // the app's only: the tree still follows
        Assert.True(theme.Attached);
        theme.Switch(isDark: false);
        Assert.Equal(Fresh(Light, core), surface.Pixels());
    }

    /// <summary>MAUI's own source, also when the pair was set before there was an application.</summary>
    [Fact]
    public void ATreeFollowsTheApplicationThatComesLater()
    {
        SkUiColorScheme.SystemTheme = new SkUiMauiAppTheme();
        Application.Current = null;
        var root = new SkUiContentView { Content = new SkUiLabel(), ColorScheme = new SkUiThemeColorScheme(Light, Dark) };
        Assert.Same(Light, root.EffectiveColorScheme);

        Application.Current = _app;
        _app.UserAppTheme = AppTheme.Dark; // not listened to yet
        SkUiColorScheme.EnsureFollowingSystemTheme(); // a surface connects
        Assert.Same(Dark, root.EffectiveColorScheme);
        _app.UserAppTheme = AppTheme.Light;
        Assert.Same(Light, root.EffectiveColorScheme);
        _app.UserAppTheme = AppTheme.Dark;
        Assert.Same(Dark, root.EffectiveColorScheme);
    }

    /// <summary>Records how often it paints, and the scheme <see cref="SkUiColorScheme.Current"/> is then.</summary>
    private sealed class Probe : SkUiView
    {
        public int Paints { get; private set; }
        public int LookChanges { get; private set; }
        public SkUiColorScheme? Painted { get; private set; }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(20, 20);

        protected override void OnPaintContent(SkiaSharp.SKCanvas canvas)
        {
            Paints++;
            Painted = SkUiColorScheme.Current;
        }

        protected override void OnEffectiveLookChanged() => LookChanges++;
    }

    [Fact]
    public void NestedTreesKeepTheirOwnAndOnlyFollowingOnesRedraw()
    {
        var theme = UseFakeTheme();
        var fixedDark = new DarkSkUiColorScheme();
        var (app, inFixed, following, fixedInside) = (new Probe(), new Probe(), new Probe(), new Probe());
        var root = new SkUiVerticalStackLayout
        {
            Children =
            {
                app,
                new SkUiVerticalStackLayout
                {
                    ColorScheme = fixedDark,
                    Children =
                    {
                        inFixed,
                        new SkUiVerticalStackLayout
                        {
                            ColorScheme = new SkUiThemeColorScheme(Light, Dark),
                            Children = { following, new SkUiContentView { ColorScheme = fixedDark, Content = fixedInside } }
                        }
                    }
                }
            }
        };
        using var surface = new LiveSurface(root);
        surface.Pixels();
        Assert.Same(Light, following.Painted);
        var (appPaints, fixedPaints, changes) = (app.Paints, inFixed.Paints, following.LookChanges);

        theme.Switch(isDark: true);
        surface.Pixels();
        Assert.Same(Dark, following.Painted);
        Assert.Equal(changes + 1, following.LookChanges);
        Assert.Same(fixedDark, fixedInside.Painted);
        Assert.Same(fixedDark, inFixed.Painted);
        Assert.Same(SkUiColorScheme.Current, app.Painted);
        Assert.Equal(appPaints, app.Paints); // the rest of the surface keeps its recordings
        Assert.Equal(fixedPaints, inFixed.Paints);

        // With the app following too, its change redraws all of it, each tree once.
        SkUiColorScheme.FollowSystemTheme = true;
        surface.Pixels();
        changes = following.LookChanges;
        theme.Switch(isDark: false);
        surface.Pixels();
        Assert.Same(Light, following.Painted);
        Assert.Equal(changes + 1, following.LookChanges);
        Assert.True(app.Paints > appPaints);
    }

    [Fact]
    public void ASurfaceWithoutAPairRecordsNothingOnAThemeChange()
    {
        var theme = UseFakeTheme();
        var elsewhere = new SkUiContentView { ColorScheme = new SkUiThemeColorScheme(Light, Dark) };
        var root = PaintTimeColorTests.Build(core: false);
        root.ColorScheme = Light;
        using var surface = new LiveSurface(root);
        var pixels = surface.Pixels();
        theme.Switch(isDark: true);
        Assert.Equal(pixels, surface.Pixels());
        Assert.Equal(0, surface.Recorded);
        Assert.Same(Dark, elsewhere.EffectiveColorScheme);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLooksPairIsThatOfTheTreesLook(bool core)
    {
        var theme = UseFakeTheme();
        SkUiLook.Current = new AndroidMaterial3SkUiLook();
        var root = PaintTimeColorTests.Build(core);
        SetScheme(root, core, SkUiThemeColorScheme.Instance);
        using var surface = new LiveSurface(root);
        Assert.Same(AndroidMaterial3SkUiColorScheme.Light, Effective(root, core));

        SkUiLook.Current = new WindowsSkUiLook(); // the app's look replaced: its pair
        Assert.Same(WindowsSkUiColorScheme.Light, Effective(root, core));
        theme.Switch(isDark: true);
        Assert.Same(WindowsSkUiColorScheme.Dark, Effective(root, core));
        Assert.Equal(Fresh(WindowsSkUiColorScheme.Dark, core), surface.Pixels());

        if (core) // the look of the node that sets the pair, or of one above it
            ((SkUiCoreHost)root).Content!.SetLook(new IosSkUiLook());
        else
            root.Look = new IosSkUiLook();
        Assert.Same(IosSkUiColorScheme.Dark, Effective(root, core));
    }

    /// <summary>A look that is no <see cref="DefaultSkUiLook"/>, and one that returns a pair itself.</summary>
    [Fact]
    public void ALookWithoutSchemesOrWithAPairGivesOneScheme()
    {
        UseFakeTheme(isDark: true);
        var view = new SkUiContentView { Look = new SkUiLook(), ColorScheme = SkUiThemeColorScheme.Instance };
        Assert.Same(DarkSkUiColorScheme.Instance, view.EffectiveColorScheme);
        view.Look = new PairLook(new SkUiThemeColorScheme(Light, Dark));
        Assert.Same(Dark, view.EffectiveColorScheme);
        view.Look = new PairLook(SkUiThemeColorScheme.Instance);
        Assert.Same(DarkSkUiColorScheme.Instance, view.EffectiveColorScheme);
        SkUiLook.Current = new PairLook(new SkUiThemeColorScheme(Light, Dark));
        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Same(Dark, SkUiColorScheme.Current);
    }

    private sealed class PairLook(SkUiColorScheme scheme) : DefaultSkUiLook
    {
        public override SkUiColorScheme GetColorScheme(bool isDark) => scheme;
    }

    [Fact]
    public void ANodeMovedBetweenTreesTakesTheirScheme()
    {
        var theme = UseFakeTheme(isDark: true);
        var probe = new Probe();
        var following = new SkUiContentView { ColorScheme = new SkUiThemeColorScheme(Light, Dark), Content = probe };
        var fixedLight = new SkUiContentView { ColorScheme = Light };
        var root = new SkUiVerticalStackLayout { Children = { following, fixedLight } };
        using var surface = new LiveSurface(root);
        surface.Pixels();
        Assert.Same(Dark, probe.Painted);

        following.Content = null;
        fixedLight.Content = probe;
        surface.Pixels();
        Assert.Same(Light, probe.Painted);

        theme.Switch(isDark: false);
        fixedLight.Content = null;
        theme.Switch(isDark: true);
        following.Content = probe;
        surface.Pixels();
        Assert.Same(Dark, probe.Painted);
    }

    /// <summary>A tree no surface showed while the theme changed is told when it comes back, however deep the pair is in it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATreeDetachedThroughAThemeChangeCatchesUp(bool core)
    {
        var theme = UseFakeTheme();
        var probe = new Probe();
        var coreProbe = new CoreProbe();
        SkUiView card = core ? new SkUiCoreHost().SetContent(coreProbe) : new SkUiContentView { Content = probe };
        SetScheme(card, core, new SkUiThemeColorScheme(Light, Dark));
        var page = new SkUiContentView { Content = card }; // sets nothing itself
        var root = new SkUiContentView { Content = page };
        using var surface = new LiveSurface(root);
        surface.Pixels();

        root.Content = null;
        surface.Pixels();
        theme.Switch(isDark: true);
        var changes = Changes();
        root.Content = page;
        Assert.Equal(changes + 1, Changes());
        root.Content = null;
        root.Content = page;
        Assert.Equal(changes + 1, Changes()); // once

        theme.Switch(isDark: false); // a whole surface that was disconnected: its handler asks
        changes = Changes() - 1; // the live one's
        root.CatchUpWithTheme();
        Assert.True(Changes() > changes);

        int Changes() => core ? coreProbe.LookChanges : probe.LookChanges;
    }

    /// <summary>What an app does with a tree no surface shows resolves its scheme again: the tree is still told when it comes back.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void ATreeUsedWhileNoSurfaceShowsItStillCatchesUp(bool core, bool adds, bool wholeSurface)
    {
        var theme = UseFakeTheme();
        var probe = new Probe();
        var coreProbe = new CoreProbe();
        SkUiView card = core ? new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(coreProbe)) : new SkUiContentView { Content = probe };
        SetScheme(card, core, new SkUiThemeColorScheme(Light, Dark));
        var page = new SkUiVerticalStackLayout { Children = { card } };
        var root = new SkUiContentView { Content = page };
        using var surface = new LiveSurface(root);
        surface.Pixels();

        if (wholeSurface)
            surface.Dispose(); // its handler disconnects
        else
            root.Content = null;
        theme.Switch(isDark: true);
        if (adds)
            page.Children.Add(new SkUiLabel { Text = "Added" });
        Assert.Same(Dark, core ? coreProbe.EffectiveColorScheme : probe.EffectiveColorScheme);
        var changes = Changes();
        if (wholeSurface)
            root.CatchUpWithTheme(); // its handler connects
        else
            root.Content = page;
        Assert.Equal(changes + 1, Changes());
        root.CatchUpWithTheme();
        Assert.Equal(changes + 1, Changes()); // once

        int Changes() => core ? coreProbe.LookChanges : probe.LookChanges;
    }

    /// <summary>A card with a look and a pair takes nothing from its page, which is told of the theme all the same.</summary>
    [Fact]
    public void ATreeWithItsOwnLookCatchesUpOnItsFirstSurface()
    {
        var theme = UseFakeTheme();
        var probe = new Probe();
        var card = new SkUiContentView { Content = probe, Look = new DefaultSkUiLook(), ColorScheme = new SkUiThemeColorScheme(Light, Dark) };
        var root = new SkUiContentView { Content = card };
        Assert.Same(Light, probe.EffectiveColorScheme);
        theme.Switch(isDark: true);
        var changes = probe.LookChanges;
        root.CatchUpWithTheme(); // its handler connects
        Assert.Equal(changes + 1, probe.LookChanges);
    }

    private sealed class SizedProbe : SkUiView
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
            new(20, ReferenceEquals(SkUiColorScheme.Current, Dark) ? 60 : 20);
    }

    private sealed class SizedCoreProbe : SkUiCoreNode
    {
        protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
            new(20, ReferenceEquals(SkUiColorScheme.Current, Dark) ? 60 : 20);
    }

    /// <summary>Sizes may follow the scheme too: what is above the tree that follows the theme is laid out again, and not recorded.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ATreeDeepInASurfaceIsLaidOutAgain(bool core, bool isDetached)
    {
        var theme = UseFakeTheme();
        SkUiView card = core
            ? new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(new SizedCoreProbe()))
            : new SkUiContentView { Content = new SizedProbe() };
        SetScheme(card, core, new SkUiThemeColorScheme(Light, Dark));
        var below = new SkUiBox { HeightRequest = 10 };
        var page = new SkUiContentView { Content = new SkUiVerticalStackLayout { Children = { card, below } } };
        var root = new SkUiContentView { Content = page };
        using var surface = new LiveSurface(root);
        surface.Pixels();
        Assert.Equal(20, below.Frame.Y);

        if (isDetached)
            root.Content = null;
        theme.Switch(isDark: true);
        if (isDetached)
            root.Content = page;
        surface.Pixels();
        Assert.Equal(60, card.Frame.Height);
        Assert.Equal(60, below.Frame.Y);
    }

    private sealed class CoreProbe : SkUiCoreNode
    {
        public int LookChanges { get; private set; }

        protected override void OnEffectiveLookChanged() => LookChanges++;
    }

    [Fact]
    public void ATokenOfThePairsSchemesRedrawsAndThePairsOwnCannotBeSet()
    {
        var theme = UseFakeTheme();
        var light = new LightSkUiColorScheme();
        var dark = new DarkSkUiColorScheme();
        var pair = new SkUiThemeColorScheme(light, dark);
        var root = new SkUiContentView { Content = new SkUiCheckBox { IsChecked = true }, ColorScheme = pair };
        using var surface = new LiveSurface(root);
        var before = surface.Pixels();
        light.Accent = Colors.Red;
        Assert.NotEqual(before, surface.Pixels());

        var tokens = typeof(SkUiColorScheme).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(static property => property.PropertyType == typeof(Color)).ToList();
        Assert.True(tokens.Count >= 13);
        for (var index = 0; index < tokens.Count; index++)
            tokens[index].SetValue(dark, Color.FromRgb(index + 1, 0, 0)); // each token its own
        Assert.Equal(light.Accent, pair.Accent);
        theme.Switch(isDark: true);
        foreach (var token in tokens)
        {
            Assert.Equal(token.GetValue(dark), token.GetValue(pair)); // read directly: the theme's
            var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => token.SetValue(pair, Colors.Red));
            Assert.IsType<NotSupportedException>(thrown.InnerException);
        }
        Assert.Throws<NotSupportedException>(() => pair.CopyFrom(light));
        var copy = new LightSkUiColorScheme();
        copy.CopyFrom(pair);
        Assert.Equal(dark.Accent, copy.Accent);
    }

    [Fact]
    public void APairIsForTrees()
    {
        var current = SkUiColorScheme.Current;
        var pair = new SkUiThemeColorScheme(Light, Dark);
        var thrown = Assert.Throws<ArgumentException>(() => SkUiColorScheme.Current = pair);
        Assert.Contains(nameof(SkUiColorScheme.FollowSystemTheme), thrown.Message, StringComparison.Ordinal);
        Assert.Same(current, SkUiColorScheme.Current);
        Assert.Throws<ArgumentException>(() => new SkUiThemeColorScheme(pair, Dark));
        Assert.Throws<ArgumentException>(() => new SkUiThemeColorScheme(Light, SkUiThemeColorScheme.Instance));
        Assert.Throws<ArgumentNullException>(() => new SkUiThemeColorScheme(null!, Dark));
        Assert.Throws<ArgumentNullException>(() => new SkUiThemeColorScheme(Light, null!));
    }

    [Fact]
    public void XamlTakesTheLooksPairAndAPairOfTheApps()
    {
        var theme = UseFakeTheme(isDark: true);
        var root = new SkUiVerticalStackLayout();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, """
            <sk:SkUiVerticalStackLayout xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiVerticalStackLayout.Resources>
                <Style TargetType="sk:SkUiContentView"><Setter Property="ColorScheme" Value="{x:Static sk:SkUiThemeColorScheme.Instance}" /></Style>
              </sk:SkUiVerticalStackLayout.Resources>
              <sk:SkUiContentView />
              <sk:SkUiContentView>
                <sk:SkUiContentView.ColorScheme>
                  <sk:SkUiThemeColorScheme>
                    <x:Arguments><sk:LightSkUiColorScheme Accent="Red" /><sk:DarkSkUiColorScheme Accent="Lime" /></x:Arguments>
                  </sk:SkUiThemeColorScheme>
                </sk:SkUiContentView.ColorScheme>
              </sk:SkUiContentView>
            </sk:SkUiVerticalStackLayout>
            """);
        var (looks, own) = ((SkUiView)root.Children[0], (SkUiView)root.Children[1]);
        Assert.Same(DarkSkUiColorScheme.Instance, looks.EffectiveColorScheme);
        Assert.Equal(Colors.Lime, own.EffectiveColorScheme.Accent);
        theme.Switch(isDark: false);
        Assert.Same(LightSkUiColorScheme.Instance, looks.EffectiveColorScheme);
        Assert.Equal(Colors.Red, own.EffectiveColorScheme.Accent);
    }
}
