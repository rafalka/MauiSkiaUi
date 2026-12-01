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

    public void Dispose()
    {
        SkUiColorScheme.FollowSystemTheme = false;
        SkUiColorScheme.SystemTheme = _source;
        SkUiLook.Current = _look;
        SkUiColorScheme.Current = _scheme;
        Application.Current = _app;
    }

    private sealed class FakeTheme : ISkUiSystemTheme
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
