namespace MauiSkiaUi;

/// <summary>
/// A light and a dark scheme in one, for a subtree that follows the app theme (1.22): set it as the
/// <see cref="SkUiView.ColorScheme"/> of a view or the <see cref="Core.SkUiCoreNode.ColorScheme"/> of a Core node, and the
/// subtree switches with MAUI's <see cref="Application.RequestedTheme"/> (the OS theme, or the app's
/// <see cref="Application.UserAppTheme"/>), whether <see cref="SkUiColorScheme.FollowSystemTheme"/> is on or not.
/// </summary>
/// <remarks>
/// The subtree draws with the scheme of the theme: <see cref="SkUiView.EffectiveColorScheme"/>, and
/// <see cref="SkUiColorScheme.Current"/> while it measures and draws, return that one, never the pair. Read directly, the pair's
/// tokens are the current theme's; they cannot be set (change them on the light or dark scheme, which redraws the subtrees that use
/// it). <see cref="SkUiColorScheme.Changed"/> is not raised by a theme change: override
/// <see cref="SkUiView.OnEffectiveLookChanged"/> to take new colors outside drawing. The system accent
/// (<see cref="SkUiColorScheme.UseSystemAccent"/>) is the app-wide scheme's only. It cannot be <see cref="SkUiColorScheme.Current"/>:
/// <see cref="SkUiColorScheme.FollowSystemTheme"/> does that for the app. Set it on the UI thread.
/// </remarks>
/// <example><code>card.SetColorScheme(new SkUiThemeColorScheme(brandLight, brandDark));</code></example>
public sealed class SkUiThemeColorScheme : SkUiColorScheme
{
    private readonly SkUiColorScheme? _light; // both null: the look's
    private readonly SkUiColorScheme? _dark;
    private readonly SkUiLook? _look; // the look whose pair it is, where that is not the look of the view that sets it

    /// <summary>
    /// The pair of the look the view or node that sets it draws with (<see cref="DefaultSkUiLook.GetColorScheme"/>; looks that do not
    /// derive from <see cref="DefaultSkUiLook"/> get <see cref="LightSkUiColorScheme"/> and <see cref="DarkSkUiColorScheme"/>).
    /// </summary>
    public static SkUiThemeColorScheme Instance { get; } = new();

    private SkUiThemeColorScheme(SkUiLook? look = null) => _look = look;

    /// <summary>A pair of the app's own.</summary>
    /// <param name="light">The scheme for the light theme (also while there is no <see cref="Application"/>).</param>
    /// <param name="dark">The scheme for the dark theme.</param>
    /// <exception cref="ArgumentException">One of them is itself a <see cref="SkUiThemeColorScheme"/>.</exception>
    public SkUiThemeColorScheme(SkUiColorScheme light, SkUiColorScheme dark)
    {
        _light = Single(light, nameof(light));
        _dark = Single(dark, nameof(dark));
    }

    private static SkUiColorScheme Single(SkUiColorScheme scheme, string name)
    {
        ArgumentNullException.ThrowIfNull(scheme, name);
        return scheme is SkUiThemeColorScheme ? throw new ArgumentException("A light or dark scheme of a pair cannot be a pair itself.", name) : scheme;
    }

    /// <summary>The scheme for the theme, for a view that draws with <paramref name="look"/>.</summary>
    internal SkUiColorScheme For(SkUiLook look)
    {
        var isDark = SystemTheme.IsDark;
        return Own(isDark) ?? ForTheme(_look ?? look, isDark);
    }

    /// <summary>The app's own light or dark scheme, or <c>null</c> when this is the look's pair.</summary>
    internal SkUiColorScheme? Own(bool isDark) => isDark ? _dark : _light;

    /// <summary>
    /// This pair for a view that draws with another look than <paramref name="look"/>, the one of the view that set it: the look's
    /// pair stays that look's.
    /// </summary>
    internal SkUiThemeColorScheme Of(SkUiLook look) => _light is null && _look is null ? new SkUiThemeColorScheme(look) : this;

    private SkUiColorScheme Themed => For(SkUiLook.Current);

    private static NotSupportedException CannotSet() =>
        new($"The tokens of a {nameof(SkUiThemeColorScheme)} are its light or dark scheme's: set them there.");

    /// <inheritdoc />
    public override Color Accent { get => Themed.Accent; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color DefaultBackground { get => Themed.DefaultBackground; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color DefaultForeground { get => Themed.DefaultForeground; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color Muted { get => Themed.Muted; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color TrackOff { get => Themed.TrackOff; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color Disabled { get => Themed.Disabled; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color Error { get => Themed.Error; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color ButtonBackground { get => Themed.ButtonBackground; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color ButtonForeground { get => Themed.ButtonForeground; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color ButtonBorder { get => Themed.ButtonBorder; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color ActivityIndicator { get => Themed.ActivityIndicator; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color BadgeBackground { get => Themed.BadgeBackground; set => throw CannotSet(); }

    /// <inheritdoc />
    public override Color BadgeForeground { get => Themed.BadgeForeground; set => throw CannotSet(); }
}
