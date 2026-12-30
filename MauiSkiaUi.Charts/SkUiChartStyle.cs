namespace MauiSkiaUi.Charts;

/// <summary>
/// How a chart is drawn: an immutable record, set once and shared between charts. A <c>null</c> value comes from the
/// <see cref="SkUiColorScheme"/> the chart draws with. Copy <see cref="Default"/> with <c>with</c> to change a part:
/// <c>SkUiChartStyle.Default with { LabelFontSize = 11 }</c>.
/// </summary>
public sealed record SkUiChartStyle
{
    // Told apart by their neighbors in this order also with color blindness (CVD Delta E 10 or more, OKLab x 100), checked on the
    // schemes' backgrounds; the dark ones are the same hues, chosen for a dark background. Changing one or their order needs the check again.
    private static readonly Color[] LightSeriesColors = Colors("#257DE0", "#F47230", "#00B894", "#F2A600", "#EE7FAC", "#008A17", "#6A4CE2", "#EC4647");
    private static readonly Color[] DarkSeriesColors = Colors("#338CED", "#E76624", "#00A888", "#D28E05", "#E24D8B", "#0AAC23", "#9887EF", "#EB6263");
    private const float TextOpacity = 0.7f;
    private const float GridLineOpacity = 0.12f;
    private const float AxisLineOpacity = 0.35f;
    private const float BandOpacity = 0.08f;
    private const float DarkLuminosity = 0.5f;

    /// <summary>The default style: colors from the scheme.</summary>
    public static SkUiChartStyle Default { get; } = new();

    /// <summary>
    /// Colors of the series that set none, in the order the series were added (a series keeps its color when another one is removed).
    /// <c>null</c>: eight colors that can be told apart with color blindness, for light or dark backgrounds. More series than
    /// colors start over: give those a <see cref="SkUiChartSeries.Color"/>, or show fewer. The list is copied.
    /// </summary>
    public IReadOnlyList<Color>? SeriesColors
    {
        get;
        init => field = value is null ? null : [.. value]; // checked once, when the style is set: later changes of the app's list must not reach it
    }

    /// <summary>Font family of all texts; <c>null</c>: the platform's default.</summary>
    public string? FontFamily { get; init; }

    /// <summary>Font size of axis labels, axis titles and the legend in DIPs.</summary>
    public double LabelFontSize { get; init; } = 12;

    /// <summary>Color of all texts; <c>null</c>: the scheme's foreground, a little lighter.</summary>
    public Color? TextColor { get; init; }

    /// <summary>Color of the grid lines; <c>null</c>: a faint version of the scheme's foreground.</summary>
    public Color? GridLineColor { get; init; }

    /// <summary>Color of the line bars and areas start from; <c>null</c>: a light version of the scheme's foreground.</summary>
    public Color? AxisLineColor { get; init; }

    /// <summary>What the chart is on: the ring around markers has this color. <c>null</c>: the scheme's background.</summary>
    public Color? SurfaceColor { get; init; }

    /// <summary>Opacity of the fill of <see cref="SkUiChartSeriesKind.Area"/> series, 0 to 1.</summary>
    public double AreaOpacity { get; init; } = 0.15;

    /// <summary>Diameter of markers in DIPs.</summary>
    public double MarkerSize { get; init; } = 8;

    /// <summary>The part of the distance between two x positions that stays free between their bars, 0 to less than 1.</summary>
    public double BarSpacing { get; init; } = 0.25;

    /// <summary>The widest a bar gets, in DIPs.</summary>
    public double MaximumBarWidth { get; init; } = 24;

    /// <summary>Radius of the corners at the end of a bar, in DIPs.</summary>
    public double BarCornerRadius { get; init; } = 4;

    /// <summary>Background of the tooltip; <c>null</c>: <see cref="SurfaceColor"/>, or the scheme's background.</summary>
    public Color? TooltipColor { get; init; }

    /// <summary>
    /// How long the series take to move to new values; zero: they are there at once, as always while the system reduces motion
    /// (<see cref="SkUiMotion"/>) and for series with more points than the plot has DIPs.
    /// </summary>
    public TimeSpan TransitionDuration { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>The first property whose value cannot be drawn with, or <c>null</c>.</summary>
    internal string? FindInvalidValue()
    {
        static bool IsLength(double value) => double.IsFinite(value) && value >= 0;
        static bool IsSize(double value) => double.IsFinite(value) && value > 0;

        if (SeriesColors is not null && (SeriesColors.Count == 0 || SeriesColors.Contains(null!))) return nameof(SeriesColors);
        if (!IsSize(LabelFontSize)) return nameof(LabelFontSize);
        if (AreaOpacity is not (>= 0 and <= 1)) return nameof(AreaOpacity);
        if (!IsSize(MarkerSize)) return nameof(MarkerSize);
        if (BarSpacing is not (>= 0 and < 1)) return nameof(BarSpacing);
        if (!IsSize(MaximumBarWidth)) return nameof(MaximumBarWidth);
        if (!IsLength(BarCornerRadius)) return nameof(BarCornerRadius);
        if (TransitionDuration < TimeSpan.Zero) return nameof(TransitionDuration);
        return null;
    }

    internal Color GetSeriesColor(int slot, SkUiColorScheme scheme)
    {
        var colors = SeriesColors ?? (scheme.DefaultBackground.GetLuminosity() < DarkLuminosity ? DarkSeriesColors : LightSeriesColors);
        return colors[slot % colors.Count];
    }

    internal Color GetTextColor(SkUiColorScheme scheme) => TextColor ?? scheme.DefaultForeground.MultiplyAlpha(TextOpacity);

    internal Color GetGridLineColor(SkUiColorScheme scheme) => GridLineColor ?? scheme.DefaultForeground.MultiplyAlpha(GridLineOpacity);

    internal Color GetAxisLineColor(SkUiColorScheme scheme) => AxisLineColor ?? scheme.DefaultForeground.MultiplyAlpha(AxisLineOpacity);

    /// <summary>The band behind the bars the tooltip is about.</summary>
    internal static Color GetBandColor(SkUiColorScheme scheme) => scheme.DefaultForeground.MultiplyAlpha(BandOpacity);

    internal Color GetTooltipColor(SkUiColorScheme scheme) => TooltipColor ?? GetSurfaceColor(scheme);

    internal Color GetSurfaceColor(SkUiColorScheme scheme) => SurfaceColor ?? scheme.DefaultBackground;

    private static Color[] Colors(params string[] values) => Array.ConvertAll(values, Color.FromArgb);
}
