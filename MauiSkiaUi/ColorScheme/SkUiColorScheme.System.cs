namespace MauiSkiaUi;

public partial class SkUiColorScheme
{
    private static bool _followSystemTheme;

    /// <summary>
    /// Follows the app theme (decision D9 of plan 1.19): while <c>true</c>, <see cref="Current"/> is the app-wide look's
    /// <see cref="DefaultSkUiLook.GetColorScheme"/> for MAUI's <see cref="Application.RequestedTheme"/> (the OS theme, or the
    /// app's <see cref="Application.UserAppTheme"/>). It is set once when this turns on (again when the first surface appears
    /// if the <see cref="Application"/> did not exist yet), and again whenever MAUI raises
    /// <see cref="Application.RequestedThemeChanged"/> or <see cref="SkUiLook.Current"/> is replaced. Default <c>false</c>:
    /// the app sets <see cref="Current"/> itself.
    /// </summary>
    /// <remarks>
    /// Controls read their default colors when they draw, so trees made before a switch follow it and keep the colors the
    /// app set. A scheme the app sets in <see cref="Current"/> while following stays until the next theme or look change.
    /// Looks that do not derive from <see cref="DefaultSkUiLook"/> get <see cref="LightSkUiColorScheme"/> and
    /// <see cref="DarkSkUiColorScheme"/>. Set it on the UI thread.
    /// </remarks>
    public static bool FollowSystemTheme
    {
        get => _followSystemTheme;
        set
        {
            if (_followSystemTheme == value) return;
            _followSystemTheme = value;
            var theme = SystemTheme;
            if (value)
            {
                theme.Changed += OnSystemThemeChanged;
                SkUiLook.CurrentChanged += OnSystemThemeChanged;
                theme.Attach();
                ApplySystemTheme();
            }
            else
            {
                theme.Changed -= OnSystemThemeChanged;
                SkUiLook.CurrentChanged -= OnSystemThemeChanged;
                theme.Detach();
            }
        }
    }

    /// <summary>Where <see cref="FollowSystemTheme"/> reads the theme from: MAUI's application; tests swap it while not following.</summary>
    internal static ISkUiSystemTheme SystemTheme
    {
        get => field ??= new SkUiMauiAppTheme();
        set
        {
            if (_followSystemTheme)
                throw new InvalidOperationException("Turn FollowSystemTheme off before replacing the theme source.");
            field = value;
        }
    }

    /// <summary>
    /// Called when a surface connects: hooks the <see cref="Application"/> if it appeared (or was replaced) since
    /// <see cref="FollowSystemTheme"/> turned on, and applies its theme.
    /// </summary>
    internal static void EnsureFollowingSystemTheme()
    {
        if (_followSystemTheme && SystemTheme.Attach())
            ApplySystemTheme();
    }

    /// <summary>The scheme <paramref name="look"/> pairs with the light or dark theme.</summary>
    internal static SkUiColorScheme ForTheme(SkUiLook look, bool isDark) =>
        look is DefaultSkUiLook defaultLook
            ? defaultLook.GetColorScheme(isDark)
            : isDark ? DarkSkUiColorScheme.Instance : LightSkUiColorScheme.Instance;

    private static void OnSystemThemeChanged(object? sender, EventArgs args)
    {
        if (_followSystemTheme)
            ApplySystemTheme();
    }

    private static void ApplySystemTheme() => Current = ForTheme(SkUiLook.App, SystemTheme.IsDark);
}

/// <summary>The theme <see cref="SkUiColorScheme.FollowSystemTheme"/> follows.</summary>
internal interface ISkUiSystemTheme
{
    /// <summary>Whether the theme is dark now.</summary>
    bool IsDark { get; }

    /// <summary>Raised after the theme changes.</summary>
    event EventHandler? Changed;

    /// <summary>Starts listening to the source, or to a new one since the last call; returns whether it changed.</summary>
    bool Attach();

    /// <summary>Stops listening.</summary>
    void Detach();
}

/// <summary>MAUI's application theme: <see cref="Application.RequestedTheme"/> and <see cref="Application.RequestedThemeChanged"/>.</summary>
internal sealed class SkUiMauiAppTheme : ISkUiSystemTheme
{
    private Application? _app;

    public bool IsDark => (_app ?? Application.Current)?.RequestedTheme == AppTheme.Dark;

    public event EventHandler? Changed;

    public bool Attach()
    {
        var app = Application.Current;
        if (ReferenceEquals(app, _app)) return false;
        Detach();
        _app = app;
        if (app is not null)
            app.RequestedThemeChanged += OnRequestedThemeChanged;
        return true;
    }

    public void Detach()
    {
        if (_app is not null)
            _app.RequestedThemeChanged -= OnRequestedThemeChanged;
        _app = null;
    }

    private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs args) => Changed?.Invoke(this, EventArgs.Empty);
}
