namespace MauiSkiaUi;

/// <summary>
/// Shared default palette for Core and MAUI-compatible SkiaUi controls (FR-19).
/// Replace <see cref="Current"/> for a full pack (e.g. light/dark), or mutate individual tokens
/// such as <see cref="Accent"/>. This is a <b>color scheme</b>, not control look (FR-18) and not
/// MAUI <c>Style</c>/VSM (FR-12).
/// </summary>
/// <remarks>
/// Explicit control property values (fluent <c>Set*</c>, XAML, or MAUI styles) win over scheme
/// defaults. Controls read the defaults from <see cref="Current"/> when they draw, so replacing it, or
/// changing a token of it in place, redraws live surfaces with the new colors.
/// <see cref="FollowSystemTheme"/> picks the look's light or dark scheme from the app theme; a subtree follows it with a
/// <see cref="SkUiThemeColorScheme"/>.
/// </remarks>
public partial class SkUiColorScheme
{
    private static SkUiColorScheme? _current;
    [ThreadStatic] private static SkUiColorScheme? _scoped;
    private static volatile bool _anyTreeScheme;
    private Color _accent = Color.FromArgb("#087F83");
    private Color _defaultBackground = Colors.White;
    private Color _defaultForeground = Colors.Black;
    private Color _muted = Color.FromArgb("#8A9A9C");
    private Color _trackOff = Color.FromArgb("#C5D4D6");
    private Color _disabled = Color.FromArgb("#596467");
    private Color _error = Color.FromArgb("#B3261E");
    // Control tokens: null follows the scheme's fallback (another token or a fixed color).
    private Color? _buttonBackground;
    private Color? _buttonForeground;
    private Color? _buttonBorder;
    private Color? _activityIndicator;
    private Color? _badgeBackground;
    private Color? _badgeForeground;

    private static readonly SkUiWeakEvent _currentChanged = new();
    private static readonly SkUiWeakEvent CurrentTokenSet = new();
    private SkUiWeakEvent _changed = new(); // not readonly: CopyWithAccent gives the copy its own
    private bool _inTree; // a view or node set it as its own: its token changes redraw surfaces (never cleared: no reference count)

    /// <summary>Raised after <see cref="Current"/> is replaced.</summary>
    /// <remarks>Subscribers are not kept alive by the event (a page that forgets to unsubscribe can still be collected).</remarks>
    public static event EventHandler? CurrentChanged
    {
        add => _currentChanged.Add(value);
        remove => _currentChanged.Remove(value);
    }

    /// <summary>
    /// Raised after a token of <see cref="Current"/> changes in place, or of a scheme a view or node set as its own
    /// (<see cref="SkUiView.ColorScheme"/>): surfaces redraw with it.
    /// </summary>
    internal static event EventHandler? CurrentTokenChanged
    {
        add => CurrentTokenSet.Add(value);
        remove => CurrentTokenSet.Remove(value);
    }

    /// <summary>
    /// Counts changes of what the current colors are: <see cref="Current"/> replaced, or a token of it or of a tree's scheme
    /// set. Caches keyed by it also compare the scheme they resolved (a subtree's may differ).
    /// </summary>
    internal static int Version { get; private set; }

    /// <summary>The scheme of the subtree being measured or recorded on this thread (see <see cref="SkUiLookScope"/>).</summary>
    internal static SkUiColorScheme? Scoped { get => _scoped; set => _scoped = value; }

    /// <summary>The app-wide scheme, ignoring the scope of the subtree being measured or recorded.</summary>
    internal static SkUiColorScheme App => _current ??= LightSkUiColorScheme.Instance;

    /// <summary>Whether any view or node set its own scheme so far.</summary>
    internal static bool AnyTreeScheme => _anyTreeScheme;

    /// <summary>
    /// Records that a view or node set <paramref name="scheme"/> as its own, so measuring and recording look for tree schemes
    /// and its token changes redraw surfaces.
    /// </summary>
    internal static void NoteTreeScheme(SkUiColorScheme scheme)
    {
        scheme._inTree = true;
        _anyTreeScheme = true;
        if (!_treesFollowTheme && scheme is SkUiThemeColorScheme)
        {
            _treesFollowTheme = true;
            ListenToTheme();
        }
        SkUiLook.TreeChanged();
    }

    /// <summary>Raised after any token on this instance changes.</summary>
    /// <remarks>Subscribers are not kept alive by the event: the built-in schemes live for the whole app.</remarks>
    public event EventHandler? Changed
    {
        add => _changed.Add(value);
        remove => _changed.Remove(value);
    }

    /// <summary>
    /// Active app-wide scheme. Defaults to <see cref="LightSkUiColorScheme.Instance"/>.
    /// Setting a new instance raises <see cref="CurrentChanged"/>.
    /// </summary>
    /// <remarks>
    /// While a subtree with its own scheme (<see cref="SkUiView.ColorScheme"/>, <see cref="Core.SkUiCoreNode.ColorScheme"/>)
    /// measures and draws, the getter returns that scheme, so painters and custom drawing take the subtree's colors.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Set to a <see cref="SkUiThemeColorScheme"/>, which is for subtrees: <see cref="FollowSystemTheme"/> follows the theme app-wide.
    /// </exception>
    public static SkUiColorScheme Current
    {
        get => _scoped ?? (_current ??= LightSkUiColorScheme.Instance);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value is SkUiThemeColorScheme)
                throw new ArgumentException($"A {nameof(SkUiThemeColorScheme)} is for a subtree ({nameof(SkUiView)}.{nameof(SkUiView.ColorScheme)}): "
                    + $"turn on {nameof(SkUiColorScheme)}.{nameof(FollowSystemTheme)} for the app-wide scheme.", nameof(value));
            if (ReferenceEquals(_current, value)) return;
            _current = value;
            Version++;
            SkUiLook.AppChanged();
            _currentChanged.Raise(null, EventArgs.Empty);
        }
    }

    /// <summary>Primary accent (buttons, toggle on-state, interactive chrome).</summary>
    public virtual Color Accent
    {
        get => _accent;
        set => SetToken(ref _accent, value);
    }

    /// <summary>Default surface / page background.</summary>
    public virtual Color DefaultBackground
    {
        get => _defaultBackground;
        set => SetToken(ref _defaultBackground, value);
    }

    /// <summary>Whether the scheme is a dark one: its <see cref="DefaultBackground"/> is darker than middle gray.</summary>
    internal bool IsDark => DefaultBackground.GetLuminosity() < 0.5f;

    /// <summary>Default text and icon foreground.</summary>
    public virtual Color DefaultForeground
    {
        get => _defaultForeground;
        set => SetToken(ref _defaultForeground, value);
    }

    /// <summary>Neutral outline/ring when a toggle is unchecked.</summary>
    public virtual Color Muted
    {
        get => _muted;
        set => SetToken(ref _muted, value);
    }

    /// <summary>Switch track color while toggled off.</summary>
    public virtual Color TrackOff
    {
        get => _trackOff;
        set => SetToken(ref _trackOff, value);
    }

    /// <summary>Fill when a control is disabled or cannot receive a tap.</summary>
    public virtual Color Disabled
    {
        get => _disabled;
        set => SetToken(ref _disabled, value);
    }

    /// <summary>Invalid input: a text field's error outline and message (<c>HasError</c>, <c>ErrorText</c>).</summary>
    public virtual Color Error
    {
        get => _error;
        set => SetToken(ref _error, value);
    }

    /// <summary>
    /// A button's fill when it sets none (read when the button draws). Until set, the scheme's
    /// (<see cref="Accent"/> by default; iOS and the Mac: transparent, as a system button; Windows: Fluent's light control fill).
    /// </summary>
    public virtual Color ButtonBackground
    {
        get => _buttonBackground ?? ButtonBackgroundFallback;
        set => SetControlToken(ref _buttonBackground, value);
    }

    /// <summary>
    /// A button's text color when it sets none (read when the button draws). Until set, the scheme's (white by default;
    /// iOS and the Mac: <see cref="Accent"/>; Windows: <see cref="DefaultForeground"/>).
    /// </summary>
    public virtual Color ButtonForeground
    {
        get => _buttonForeground ?? ButtonForegroundFallback;
        set => SetControlToken(ref _buttonForeground, value);
    }

    /// <summary>
    /// A button's border color when it sets none, drawn <see cref="SkUiLook.DefaultButtonBorderWidth"/> wide (read when the
    /// button draws). Until set, the scheme's (transparent by default; Windows: Fluent's faint control stroke).
    /// </summary>
    public virtual Color ButtonBorder
    {
        get => _buttonBorder ?? ButtonBorderFallback;
        set => SetControlToken(ref _buttonBorder, value);
    }

    /// <summary>
    /// An activity indicator's color when it sets none (read when it draws). Until set, the scheme's (<see cref="Muted"/>
    /// by default, as iOS's gray spinner; Android and Windows: <see cref="Accent"/>).
    /// </summary>
    public virtual Color ActivityIndicator
    {
        get => _activityIndicator ?? ActivityIndicatorFallback;
        set => SetControlToken(ref _activityIndicator, value);
    }

    /// <summary>
    /// A badge's fill when it sets none (<see cref="SkUiBadge.ColorProperty"/>, read when it draws). Until set, the scheme's
    /// <see cref="Error"/>.
    /// </summary>
    public virtual Color BadgeBackground
    {
        get => _badgeBackground ?? BadgeBackgroundFallback;
        set => SetControlToken(ref _badgeBackground, value);
    }

    /// <summary>
    /// A badge's text color when it sets none (<see cref="SkUiBadge.TextColorProperty"/>, read when it draws). Until set, white,
    /// or black on a light <see cref="BadgeBackground"/> (the dark Material schemes' pale error color).
    /// </summary>
    public virtual Color BadgeForeground
    {
        get => _badgeForeground ?? BadgeForegroundFallback;
        set => SetControlToken(ref _badgeForeground, value);
    }

    /// <summary><see cref="BadgeBackground"/> until it is set.</summary>
    private protected virtual Color BadgeBackgroundFallback => Error;

    /// <summary><see cref="BadgeForeground"/> until it is set: white, or black where white would not stand out from <see cref="BadgeBackground"/>.</summary>
    private protected virtual Color BadgeForegroundFallback => BadgeBackground is var fill
        && 0.299f * fill.Red + 0.587f * fill.Green + 0.114f * fill.Blue > 0.6f ? Colors.Black : Colors.White;

    /// <summary><see cref="ButtonBackground"/> until it is set: a token it follows, or a fixed color.</summary>
    private protected virtual Color ButtonBackgroundFallback => Accent;

    /// <summary><see cref="ButtonForeground"/> until it is set.</summary>
    private protected virtual Color ButtonForegroundFallback => Colors.White;

    /// <summary><see cref="ButtonBorder"/> until it is set.</summary>
    private protected virtual Color ButtonBorderFallback => Colors.Transparent;

    /// <summary><see cref="ActivityIndicator"/> until it is set.</summary>
    private protected virtual Color ActivityIndicatorFallback => Muted;

    /// <summary>
    /// Copies token values from <paramref name="source"/> into this instance. Control tokens that follow another one in the
    /// source (<see cref="ButtonBackground"/> following <see cref="Accent"/>) are copied as the color they have now.
    /// </summary>
    public virtual void CopyFrom(SkUiColorScheme source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Accent = source.Accent;
        DefaultBackground = source.DefaultBackground;
        DefaultForeground = source.DefaultForeground;
        Muted = source.Muted;
        TrackOff = source.TrackOff;
        Disabled = source.Disabled;
        Error = source.Error;
        ButtonBackground = source.ButtonBackground;
        ButtonForeground = source.ButtonForeground;
        ButtonBorder = source.ButtonBorder;
        ActivityIndicator = source.ActivityIndicator;
        BadgeBackground = source.BadgeBackground;
        BadgeForeground = source.BadgeForeground;
    }

    private void SetToken(ref Color field, Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Equals(field, value)) return;
        field = value;
        OnTokenChanged();
    }

    /// <summary>
    /// A copy of this scheme of the same type with <paramref name="accent"/> (control tokens that follow the accent follow the
    /// new one), with its own <see cref="Changed"/> subscribers (none). A shallow copy: fields a subclass adds are shared.
    /// </summary>
    internal SkUiColorScheme CopyWithAccent(Color accent)
    {
        ArgumentNullException.ThrowIfNull(accent);
        var copy = (SkUiColorScheme)MemberwiseClone();
        copy._changed = new SkUiWeakEvent();
        copy._inTree = false;
        copy._accent = accent;
        return copy;
    }

    private void OnTokenChanged()
    {
        _changed.Raise(this, EventArgs.Empty);
        if (!ReferenceEquals(this, _current) && !_inTree) return;
        Version++;
        SkUiLook.AppChanged();
        CurrentTokenSet.Raise(null, EventArgs.Empty);
    }

    private void SetControlToken(ref Color? field, Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Equals(field, value)) return;
        field = value;
        OnTokenChanged();
    }
}

/// <summary>Built-in light palette (historical <c>SkUiColors</c> defaults).</summary>
public sealed class LightSkUiColorScheme : SkUiColorScheme
{
    /// <summary>Shared light instance used as the process default.</summary>
    public static LightSkUiColorScheme Instance { get; } = new();

    /// <summary>Creates a mutable light pack (safe to customize without touching <see cref="Instance"/>).</summary>
    public LightSkUiColorScheme()
    {
        Accent = Color.FromArgb("#087F83");
        DefaultBackground = Colors.White;
        DefaultForeground = Colors.Black;
        Muted = Color.FromArgb("#8A9A9C");
        TrackOff = Color.FromArgb("#C5D4D6");
        Disabled = Color.FromArgb("#596467");
        Error = Color.FromArgb("#B3261E");
    }
}

/// <summary>Built-in dark palette for dark surfaces.</summary>
public sealed class DarkSkUiColorScheme : SkUiColorScheme
{
    /// <summary>Shared dark instance.</summary>
    public static DarkSkUiColorScheme Instance { get; } = new();

    /// <summary>Creates a mutable dark pack.</summary>
    public DarkSkUiColorScheme()
    {
        Accent = Color.FromArgb("#2BB4B8");
        DefaultBackground = Color.FromArgb("#121A1B");
        DefaultForeground = Color.FromArgb("#E8F1F2");
        Muted = Color.FromArgb("#7A8E90");
        TrackOff = Color.FromArgb("#3A4A4C");
        Disabled = Color.FromArgb("#4A585A");
        Error = Color.FromArgb("#F2B8B5");
    }
}
