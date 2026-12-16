namespace MauiSkiaUi;

public partial class SkUiColorScheme
{
    private static bool _followSystemTheme;
    private static bool _useSystemAccent;
    private static bool _treesFollowTheme; // a view or node set a SkUiThemeColorScheme (never cleared: no reference count)
    private static bool _listensToTheme;
    private static readonly SkUiWeakEvent TreeThemeSet = new();
    private static (SkUiColorScheme Base, Color Accent, SkUiColorScheme Copy)? _accented; // the last scheme given the system accent
    private static SkUiColorScheme? _applied; // the scheme following last made current: the app's own replaces it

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
    /// app set. A scheme the app sets in <see cref="Current"/> while following stays until the next theme or look change (a
    /// change of the system accent or of the look's scheme leaves it).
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
            if (value)
            {
                SkUiLook.CurrentChanged += OnAppLookChanged;
                ListenToTheme();
                ApplySystemTheme();
            }
            else
            {
                SkUiLook.CurrentChanged -= OnAppLookChanged;
                ListenToTheme();
                ForgetAccented();
            }
        }
    }

    /// <summary>Listens to the theme while the app's scheme or a tree's follows it.</summary>
    private static void ListenToTheme()
    {
        var listen = _followSystemTheme || _treesFollowTheme;
        if (_listensToTheme == listen) return;
        _listensToTheme = listen;
        var theme = SystemTheme;
        if (listen)
        {
            theme.Changed += OnSystemThemeChanged;
            theme.Attach();
        }
        else
        {
            theme.Changed -= OnSystemThemeChanged;
            theme.Detach();
        }
    }

    /// <summary>
    /// Raised after the theme changed while trees follow it (<see cref="SkUiThemeColorScheme"/>) and <see cref="Current"/> stayed as it
    /// was: surfaces redraw those trees only. When <see cref="Current"/> changed with it, <see cref="CurrentChanged"/> redraws all.
    /// </summary>
    internal static event EventHandler? TreeThemeChanged
    {
        add => TreeThemeSet.Add(value);
        remove => TreeThemeSet.Remove(value);
    }

    /// <summary>Whether a view or node set a <see cref="SkUiThemeColorScheme"/> so far.</summary>
    internal static bool TreesFollowTheme => _treesFollowTheme;

    /// <summary>
    /// Which theme change the trees that follow the theme are at (<see cref="SkUiLook.TreeLookVersion"/> as it changed): a node last
    /// told of another one has nodes below that may still show the old theme (<see cref="SkUiTreeLookCache.CatchUpWithTheme"/>).
    /// </summary>
    internal static int TreeThemeVersion { get; private set; }

    /// <summary>
    /// The scheme a tree draws with whose root sets <paramref name="scheme"/> and draws with <paramref name="treeLook"/>
    /// (<c>null</c>: the app's look): the theme's of a <see cref="SkUiThemeColorScheme"/>, any other as it is.
    /// </summary>
    internal static SkUiColorScheme ForTree(SkUiColorScheme scheme, SkUiLook? treeLook)
    {
        if (scheme is not SkUiThemeColorScheme pair)
            return scheme;
        var themed = pair.For(treeLook ?? SkUiLook.App);
        themed._inTree = true; // its token changes redraw surfaces
        return themed;
    }

    /// <summary>
    /// While <see cref="FollowSystemTheme"/> is on, gives the scheme it picks the system accent
    /// (<see cref="SkUiPlatformColors.GetAccent"/>: Android's dynamic color or the app theme's <c>colorPrimary</c>, the Windows
    /// and Mac accent colors) instead of its own, and follows the system's changes of it. Default <c>false</c>: the platform
    /// schemes keep their own accents. Where the platform has no accent (iOS) the scheme keeps its own.
    /// </summary>
    /// <remarks>
    /// <see cref="Current"/> is then a copy of the look's scheme with the accent replaced, also when the accents match, so
    /// tokens set on it leave the shared scheme as it is (control tokens that follow the
    /// accent follow it too); a token changed later on the look's scheme is copied again, which replaces tokens set on the
    /// copy itself (as a theme change does). Set it on the UI thread.
    /// </remarks>
    public static bool UseSystemAccent
    {
        get => _useSystemAccent;
        set
        {
            if (_useSystemAccent == value) return;
            _useSystemAccent = value;
            if (value)
                SkUiPlatformColors.Changed += OnSystemAccentChanged;
            else
            {
                SkUiPlatformColors.Changed -= OnSystemAccentChanged;
                ForgetAccented();
            }
            if (_followSystemTheme)
                ApplySystemTheme();
        }
    }

    /// <summary>
    /// Where the theme is read from: MAUI's application; tests swap it while not following. Trees that follow the old one stop
    /// doing so (a <see cref="SkUiThemeColorScheme"/> set afterwards listens to the new one).
    /// </summary>
    internal static ISkUiSystemTheme SystemTheme
    {
        get => field ??= new SkUiMauiAppTheme();
        set
        {
            if (_followSystemTheme)
                throw new InvalidOperationException("Turn FollowSystemTheme off before replacing the theme source.");
            _treesFollowTheme = false;
            ListenToTheme();
            field = value;
        }
    }

    /// <summary>
    /// Called when a surface connects: hooks the <see cref="Application"/> if it appeared (or was replaced) since
    /// <see cref="FollowSystemTheme"/> turned on or a tree follows the theme, and applies its theme.
    /// </summary>
    internal static void EnsureFollowingSystemTheme()
    {
        if (_listensToTheme && SystemTheme.Attach())
            OnSystemThemeChanged(null, EventArgs.Empty);
    }

    /// <summary>The scheme <paramref name="look"/> pairs with the light or dark theme.</summary>
    internal static SkUiColorScheme ForTheme(SkUiLook look, bool isDark)
    {
        var scheme = (look as DefaultSkUiLook)?.GetColorScheme(isDark);
        if (scheme is SkUiThemeColorScheme pair) // a look that returns a pair for both: the theme's of it
            scheme = pair.Own(isDark);
        return scheme ?? (isDark ? DarkSkUiColorScheme.Instance : LightSkUiColorScheme.Instance);
    }

    private static void OnAppLookChanged(object? sender, EventArgs args)
    {
        if (_followSystemTheme)
            ApplySystemTheme();
    }

    private static void OnSystemThemeChanged(object? sender, EventArgs args)
    {
        if (_treesFollowTheme)
        {
            SkUiLook.TreeChanged(); // first: what redraws below resolves the new theme's schemes
            TreeThemeVersion = SkUiLook.TreeLookVersion;
        }
        var current = _current;
        if (_followSystemTheme)
            ApplySystemTheme();
        if (_treesFollowTheme && ReferenceEquals(current, _current))
            TreeThemeSet.Raise(null, EventArgs.Empty);
    }

    /// <summary>
    /// The system accent changed: the followed scheme takes it, unless the app set its own scheme since (that stays until the
    /// next theme or look change).
    /// </summary>
    private static void OnSystemAccentChanged(object? sender, EventArgs args)
    {
        if (_followSystemTheme && _useSystemAccent && ShowsFollowedScheme)
            ApplySystemTheme();
    }

    /// <summary>Whether <see cref="Current"/> is still the scheme following made current (not one the app set since).</summary>
    private static bool ShowsFollowedScheme => ReferenceEquals(_current, _applied);

    private static void ApplySystemTheme()
    {
        var isDark = SystemTheme.IsDark;
        var scheme = ForTheme(SkUiLook.App, isDark);
        // A copy even when the accents match: tokens set on Current must not change the look's shared scheme.
        if (_useSystemAccent && SkUiPlatformColors.GetAccent(isDark) is { } accent)
            scheme = WithSystemAccent(scheme, accent);
        _applied = scheme;
        Current = scheme;
    }

    /// <summary>A copy of <paramref name="scheme"/> with <paramref name="accent"/>: the same copy while neither changes.</summary>
    private static SkUiColorScheme WithSystemAccent(SkUiColorScheme scheme, Color accent)
    {
        if (_accented is { } last && ReferenceEquals(last.Base, scheme) && last.Accent.Equals(accent))
            return last.Copy;
        ForgetAccented();
        var copy = scheme.CopyWithAccent(accent);
        scheme.Changed += OnAccentedBaseChanged; // a token changed on the look's scheme: copy it again
        _accented = (scheme, accent, copy);
        return copy;
    }

    private static void ForgetAccented()
    {
        if (_accented is { } last)
            last.Base.Changed -= OnAccentedBaseChanged;
        _accented = null;
    }

    private static void OnAccentedBaseChanged(object? sender, EventArgs args)
    {
        var shown = ShowsFollowedScheme;
        ForgetAccented();
        if (shown && _followSystemTheme && _useSystemAccent) // a scheme the app set since stays
            ApplySystemTheme();
    }
}

/// <summary>The theme <see cref="SkUiColorScheme.FollowSystemTheme"/> and <see cref="SkUiThemeColorScheme"/> follow.</summary>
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
