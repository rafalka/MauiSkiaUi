using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// <see cref="SkUiColorScheme.FollowSystemTheme"/> (decision D9 of plan 1.19, step C2): the current scheme is the look's
/// light or dark one for the app theme, switched when the theme or the look changes, and left alone when off.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class FollowSystemThemeTests : IDisposable
{
    private readonly SkUiColorScheme _scheme = SkUiColorScheme.Current;
    private readonly SkUiLook _look = SkUiLook.Current;
    private readonly ISkUiSystemTheme _source = SkUiColorScheme.SystemTheme;
    private readonly Application? _app = Application.Current;
    private readonly ISkUiPlatformAccent _accentSource = SkUiPlatformColors.Source;

    public void Dispose()
    {
        SkUiColorScheme.FollowSystemTheme = false;
        SkUiColorScheme.UseSystemAccent = false;
        SkUiPlatformColors.Source = _accentSource;
        SkUiColorScheme.SystemTheme = _source;
        SkUiLook.Current = _look;
        SkUiColorScheme.Current = _scheme;
        Application.Current = _app;
    }

    internal sealed class FakeTheme : ISkUiSystemTheme
    {
        public bool IsDark { get; set; }
        public bool Attached { get; private set; }
        public bool NewSource { get; set; }
        public event EventHandler? Changed;

        public bool Attach()
        {
            Attached = true;
            var changed = NewSource;
            NewSource = false;
            return changed;
        }

        public void Detach() => Attached = false;

        public void Switch(bool isDark)
        {
            IsDark = isDark;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeAccent : ISkUiPlatformAccent
    {
        public Color? Light { get; set; } = Colors.Orange;
        public Color? Dark { get; set; } = Colors.Gold;
        public Color? GetAccent(bool isDark) => isDark ? Dark : Light;
    }

    [Fact]
    public void TheSystemAccentReplacesTheFollowedSchemesAccent()
    {
        var theme = new FakeTheme();
        var accent = new FakeAccent();
        SkUiColorScheme.SystemTheme = theme;
        SkUiPlatformColors.Source = accent;
        SkUiLook.Current = new IosSkUiLook();
        SkUiColorScheme.UseSystemAccent = true;
        SkUiColorScheme.FollowSystemTheme = true;

        var light = Assert.IsType<IosSkUiColorScheme>(SkUiColorScheme.Current); // a copy of the look's scheme
        Assert.NotSame(IosSkUiColorScheme.Light, light);
        Assert.Equal(Colors.Orange, light.Accent);
        Assert.Equal(Colors.Orange, light.ButtonForeground); // iOS buttons follow the accent
        Assert.Equal(IosSkUiColorScheme.Light.DefaultBackground, light.DefaultBackground);
        Assert.Equal(Color.FromArgb("#007AFF"), IosSkUiColorScheme.Light.Accent); // the shared scheme is left as it was

        theme.Switch(isDark: true);
        Assert.Equal(Colors.Gold, SkUiColorScheme.Current.Accent);
        Assert.Equal(IosSkUiColorScheme.Dark.DefaultBackground, SkUiColorScheme.Current.DefaultBackground);

        var dark = SkUiColorScheme.Current;
        theme.Switch(isDark: true); // nothing changed: the same copy, no redraw
        Assert.Same(dark, SkUiColorScheme.Current);

        accent.Dark = Colors.Teal; // the user picked another accent
        SkUiPlatformColors.NotifyChanged();
        Assert.Equal(Colors.Teal, SkUiColorScheme.Current.Accent);

        accent.Dark = null; // none to read: the scheme's own
        SkUiPlatformColors.NotifyChanged();
        Assert.Same(IosSkUiColorScheme.Dark, SkUiColorScheme.Current);

        accent.Dark = Colors.Teal;
        SkUiColorScheme.UseSystemAccent = false;
        Assert.Same(IosSkUiColorScheme.Dark, SkUiColorScheme.Current);
    }

    [Fact]
    public void ATokenChangedOnTheLooksSchemeIsCopiedAgain()
    {
        SkUiColorScheme.SystemTheme = new FakeTheme();
        SkUiPlatformColors.Source = new FakeAccent();
        var scheme = new LightSkUiColorScheme();
        SkUiLook.Current = new SchemeLook(scheme);
        SkUiColorScheme.UseSystemAccent = true;
        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Equal(Colors.Orange, SkUiColorScheme.Current.Accent);

        var redraws = 0;
        EventHandler counted = (_, _) => redraws++;
        SkUiColorScheme.CurrentChanged += counted;
        try
        {
            scheme.Muted = Colors.Pink;
            Assert.Equal(Colors.Pink, SkUiColorScheme.Current.Muted);
            Assert.Equal(Colors.Orange, SkUiColorScheme.Current.Accent);
            Assert.Equal(1, redraws);

            SkUiColorScheme.Current.Error = Colors.Black; // a token of the copy: not the look's scheme
            Assert.NotEqual(Colors.Black, scheme.Error);

            var mine = new LightSkUiColorScheme(); // the app's own scheme stays when the look's changes
            SkUiColorScheme.Current = mine;
            scheme.Muted = Colors.Purple;
            Assert.Same(mine, SkUiColorScheme.Current);
        }
        finally
        {
            SkUiColorScheme.CurrentChanged -= counted;
        }
    }

    [Fact]
    public void AnAccentChangeLeavesASchemeTheAppSet()
    {
        var accent = new FakeAccent();
        SkUiColorScheme.SystemTheme = new FakeTheme();
        SkUiPlatformColors.Source = accent;
        SkUiLook.Current = new IosSkUiLook();
        SkUiColorScheme.UseSystemAccent = true;
        SkUiColorScheme.FollowSystemTheme = true;

        var mine = new LightSkUiColorScheme();
        SkUiColorScheme.Current = mine;
        accent.Light = Colors.Teal;
        SkUiPlatformColors.NotifyChanged();
        Assert.Same(mine, SkUiColorScheme.Current); // stays until the next theme or look change

        SkUiLook.Current = new MacSkUiLook();
        Assert.Equal(Colors.Teal, SkUiColorScheme.Current.Accent);
        accent.Light = Colors.Navy; // following again: the next accent change is taken
        SkUiPlatformColors.NotifyChanged();
        Assert.Equal(Colors.Navy, SkUiColorScheme.Current.Accent);
    }

    [Fact]
    public void AMatchingAccentStillGivesACopy()
    {
        SkUiColorScheme.SystemTheme = new FakeTheme();
        SkUiPlatformColors.Source = new FakeAccent { Light = IosSkUiColorScheme.Light.Accent };
        SkUiLook.Current = new IosSkUiLook();
        SkUiColorScheme.UseSystemAccent = true;
        SkUiColorScheme.FollowSystemTheme = true;

        var shared = IosSkUiColorScheme.Light;
        var accent = shared.Accent;
        Assert.NotSame(shared, SkUiColorScheme.Current);
        SkUiColorScheme.Current.Accent = Colors.Red; // the app tints Current: the shared scheme stays as it was
        Assert.Equal(accent, shared.Accent);
    }

    private sealed class FakeDispatcher(bool isDispatchRequired) : IDispatcher
    {
        public List<Action> Queued { get; } = [];
        public bool IsDispatchRequired => isDispatchRequired;
        public bool Dispatch(Action action)
        {
            Queued.Add(action);
            return true;
        }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }

    [Fact]
    public void AChangeNoticedOffTheUiThreadIsReportedOnIt()
    {
        var raised = 0;
        EventHandler counted = (_, _) => raised++;
        SkUiPlatformColors.Changed += counted;
        try
        {
            var background = new FakeDispatcher(isDispatchRequired: true); // the Windows listener runs on a background thread
            SkUiPlatformColors.PostChanged(background);
            Assert.Equal(0, raised);
            Assert.Single(background.Queued).Invoke();
            Assert.Equal(1, raised);

            SkUiPlatformColors.PostChanged(new FakeDispatcher(isDispatchRequired: false)); // already on the UI thread
            Assert.Equal(2, raised);

            SkUiPlatformColors.PostChanged(null); // no UI yet: nothing to redraw
            Assert.Equal(2, raised);
        }
        finally
        {
            SkUiPlatformColors.Changed -= counted;
        }
    }

    [Fact]
    public void TheSystemAccentNeedsFollowSystemTheme()
    {
        SkUiPlatformColors.Source = new FakeAccent();
        var mine = new LightSkUiColorScheme();
        SkUiColorScheme.Current = mine;
        SkUiColorScheme.UseSystemAccent = true;
        SkUiPlatformColors.NotifyChanged();
        Assert.Same(mine, SkUiColorScheme.Current);
    }

    /// <summary>A look that pairs both themes with one scheme.</summary>
    private sealed class SchemeLook(SkUiColorScheme scheme) : DefaultSkUiLook
    {
        public override SkUiColorScheme GetColorScheme(bool isDark) => scheme;
    }

    [Fact]
    public void FollowsTheThemeAndTheLookWhileOn()
    {
        var theme = new FakeTheme { IsDark = true };
        SkUiColorScheme.SystemTheme = theme;
        SkUiLook.Current = new IosSkUiLook();
        SkUiColorScheme.Current = new LightSkUiColorScheme();

        SkUiColorScheme.FollowSystemTheme = true; // applies the theme once
        Assert.True(theme.Attached);
        Assert.Same(IosSkUiColorScheme.Dark, SkUiColorScheme.Current);

        theme.Switch(isDark: false);
        Assert.Same(IosSkUiColorScheme.Light, SkUiColorScheme.Current);

        SkUiLook.Current = new AndroidMaterial3SkUiLook(); // the new look's scheme
        Assert.Same(AndroidMaterial3SkUiColorScheme.Light, SkUiColorScheme.Current);

        var mine = new LightSkUiColorScheme(); // the app's own scheme stays until the next change
        SkUiColorScheme.Current = mine;
        Assert.Same(mine, SkUiColorScheme.Current);
        theme.Switch(isDark: true);
        Assert.Same(AndroidMaterial3SkUiColorScheme.Dark, SkUiColorScheme.Current);

        SkUiColorScheme.FollowSystemTheme = false;
        Assert.False(theme.Attached);
        SkUiColorScheme.Current = mine;
        theme.Switch(isDark: false);
        SkUiLook.Current = new IosSkUiLook();
        Assert.Same(mine, SkUiColorScheme.Current); // off: the app decides
    }

    [Fact]
    public void ALookOutsideTheDefaultFamilyGetsTheLightAndDarkSchemes()
    {
        var theme = new FakeTheme();
        SkUiColorScheme.SystemTheme = theme;
        SkUiLook.Current = new SkUiLook();
        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Same(LightSkUiColorScheme.Instance, SkUiColorScheme.Current);
        theme.Switch(isDark: true);
        Assert.Same(DarkSkUiColorScheme.Instance, SkUiColorScheme.Current);
    }

    [Fact]
    public void ASourceThatAppearsLaterIsAppliedWhenASurfaceConnects()
    {
        var theme = new FakeTheme { IsDark = false };
        SkUiColorScheme.SystemTheme = theme;
        SkUiLook.Current = new DefaultSkUiLook();
        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Same(LightSkUiColorScheme.Instance, SkUiColorScheme.Current);

        theme.IsDark = true; // the App made later, with a dark UserAppTheme, and no event for it
        SkUiColorScheme.EnsureFollowingSystemTheme();
        Assert.Same(LightSkUiColorScheme.Instance, SkUiColorScheme.Current); // the same source: nothing to do
        theme.NewSource = true;
        SkUiColorScheme.EnsureFollowingSystemTheme();
        Assert.Same(DarkSkUiColorScheme.Instance, SkUiColorScheme.Current);
    }

    [Fact]
    public void TheSourceCannotBeReplacedWhileFollowing()
    {
        SkUiColorScheme.SystemTheme = new FakeTheme();
        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Throws<InvalidOperationException>(() => SkUiColorScheme.SystemTheme = new FakeTheme());
    }

    [Fact]
    public void FollowsMauisApplicationThemeAndUserAppTheme()
    {
        SkUiColorScheme.SystemTheme = new SkUiMauiAppTheme();
        SkUiLook.Current = new WindowsSkUiLook();
        var app = new Application { UserAppTheme = AppTheme.Light };
        Application.Current = app;

        SkUiColorScheme.FollowSystemTheme = true;
        Assert.Same(WindowsSkUiColorScheme.Light, SkUiColorScheme.Current);
        app.UserAppTheme = AppTheme.Dark; // MAUI raises RequestedThemeChanged
        Assert.Same(WindowsSkUiColorScheme.Dark, SkUiColorScheme.Current);

        // Another Application (made after FollowSystemTheme was set): hooked when the next surface connects.
        var next = new Application { UserAppTheme = AppTheme.Light };
        Application.Current = next;
        SkUiColorScheme.EnsureFollowingSystemTheme();
        Assert.Same(WindowsSkUiColorScheme.Light, SkUiColorScheme.Current);
        app.UserAppTheme = AppTheme.Dark;
        app.UserAppTheme = AppTheme.Light;
        app.UserAppTheme = AppTheme.Dark; // the old one is no longer followed
        Assert.Same(WindowsSkUiColorScheme.Light, SkUiColorScheme.Current);
        next.UserAppTheme = AppTheme.Dark;
        Assert.Same(WindowsSkUiColorScheme.Dark, SkUiColorScheme.Current);

        SkUiColorScheme.FollowSystemTheme = false;
        next.UserAppTheme = AppTheme.Light;
        Assert.Same(WindowsSkUiColorScheme.Dark, SkUiColorScheme.Current);
    }
}
