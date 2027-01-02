namespace MauiSkiaUi.DataGrid;

/// <summary>Which lines a <see cref="SkUiDataGrid"/> draws between its cells.</summary>
[Flags]
public enum SkUiDataGridLines
{
    /// <summary>No lines.</summary>
    None = 0,

    /// <summary>A line below the header and every row.</summary>
    Horizontal = 1,

    /// <summary>A line after every column.</summary>
    Vertical = 2,

    /// <summary>Lines below the rows and after the columns.</summary>
    Both = Horizontal | Vertical
}

/// <summary>
/// How a <see cref="SkUiDataGrid"/> is drawn: an immutable record, set once and shared between grids. A <c>null</c> color comes from the
/// <see cref="SkUiColorScheme"/> the grid draws with. Copy <see cref="Default"/> with <c>with</c> to change a part:
/// <c>SkUiDataGridStyle.Default with { ShowsAlternateRows = true }</c>. What is behind the rows is the grid's own background.
/// </summary>
public sealed record SkUiDataGridStyle
{
    private const float GridLineOpacity = 0.12f;
    private const float FrozenLineOpacity = 0.35f;
    private const float AlternateRowOpacity = 0.04f;
    private const float SelectedRowOpacity = 0.12f;
    private const float HoverOpacity = 0.06f; // the row, the column and the cell each add it

    /// <summary>The default style: horizontal lines, colors from the scheme.</summary>
    public static SkUiDataGridStyle Default { get; } = new();

    /// <summary>Font family of all texts; <c>null</c>: the platform's default.</summary>
    public string? FontFamily { get; init; }

    /// <summary>Font size of all texts in DIPs (default 14).</summary>
    public double FontSize { get; init; } = 14;

    /// <summary>Color of the cells' texts; <c>null</c>: the scheme's foreground.</summary>
    public Color? TextColor { get; init; }

    /// <summary>Color of the header's texts; <c>null</c>: <see cref="TextColor"/>.</summary>
    public Color? HeaderTextColor { get; init; }

    /// <summary>Whether the header's texts are bold (the default) or italic.</summary>
    public FontAttributes HeaderFontAttributes { get; init; } = FontAttributes.Bold;

    /// <summary>What is behind the header; <c>null</c>: nothing, the grid's background shows.</summary>
    public Color? HeaderBackgroundColor { get; init; }

    /// <summary>Whether every second row has <see cref="AlternateRowColor"/> behind it (default <c>false</c>).</summary>
    public bool ShowsAlternateRows { get; init; }

    /// <summary>What is behind every second row with <see cref="ShowsAlternateRows"/>; <c>null</c>: a hint of the scheme's foreground.</summary>
    public Color? AlternateRowColor { get; init; }

    /// <summary>
    /// What is drawn over a selected row's own color, below its texts; <c>null</c>: a hint of the scheme's accent. Cells with a color of
    /// their own (<see cref="SkUiDataGridColumn.CellStyle"/>) keep it.
    /// </summary>
    public Color? SelectedRowColor { get; init; }

    /// <summary>
    /// Color of a selected row's texts, for a strong <see cref="SelectedRowColor"/>; <c>null</c>: as in the other rows. Cells with a color
    /// of their own behind them keep their text's too.
    /// </summary>
    public Color? SelectedTextColor { get; init; }

    /// <summary>
    /// What is drawn over the row under the mouse with <see cref="SkUiDataGrid.HoverHighlight"/>; <c>null</c>: a hint of the scheme's
    /// foreground. It goes over the texts too, so use a translucent color.
    /// </summary>
    public Color? HoveredRowColor { get; init; }

    /// <summary>As <see cref="HoveredRowColor"/>, over the column under the mouse.</summary>
    public Color? HoveredColumnColor { get; init; }

    /// <summary>As <see cref="HoveredRowColor"/>, over the cell under the mouse, and over the highlights of its row and column.</summary>
    public Color? HoveredCellColor { get; init; }

    /// <summary>Which lines are drawn (default: the horizontal ones).</summary>
    public SkUiDataGridLines GridLines { get; init; } = SkUiDataGridLines.Horizontal;

    /// <summary>Color of the lines; <c>null</c>: a faint version of the scheme's foreground.</summary>
    public Color? GridLineColor { get; init; }

    /// <summary>
    /// Color of the line after the frozen columns, which shows where the others are cut off; <c>null</c>: a light version of the scheme's
    /// foreground. It is drawn whatever <see cref="GridLines"/> says; a transparent color hides it.
    /// </summary>
    public Color? FrozenLineColor { get; init; }

    /// <summary>Thickness of all lines in DIPs (default 1). They take their room from the rows and columns.</summary>
    public double GridLineThickness { get; init; } = 1;

    /// <summary>The space between a cell's edges and its text (default 12 at the sides). Cells of a template have none.</summary>
    public Thickness CellPadding { get; init; } = new(12, 0);

    /// <summary>The first property whose value cannot be drawn with, or <c>null</c>.</summary>
    internal string? FindInvalidValue()
    {
        if (!SkUiDataGridBindable.IsSize(FontSize)) return nameof(FontSize);
        if ((HeaderFontAttributes & ~(FontAttributes.Bold | FontAttributes.Italic)) != 0) return nameof(HeaderFontAttributes);
        if ((GridLines & ~SkUiDataGridLines.Both) != 0) return nameof(GridLines);
        if (!SkUiDataGridBindable.IsMinimum(GridLineThickness)) return nameof(GridLineThickness);
        if (!(IsSide(CellPadding.Left) && IsSide(CellPadding.Top) && IsSide(CellPadding.Right) && IsSide(CellPadding.Bottom))) return nameof(CellPadding);
        return null;

        static bool IsSide(double value) => SkUiDataGridBindable.IsMinimum(value);
    }

    internal Color GetTextColor(SkUiColorScheme scheme) => TextColor ?? scheme.DefaultForeground;

    internal Color GetHeaderTextColor(SkUiColorScheme scheme) => HeaderTextColor ?? GetTextColor(scheme);

    internal Color? GetAlternateRowColor(SkUiColorScheme scheme) =>
        ShowsAlternateRows ? AlternateRowColor ?? scheme.DefaultForeground.MultiplyAlpha(AlternateRowOpacity) : null;

    internal Color GetSelectedRowColor(SkUiColorScheme scheme) => SelectedRowColor ?? scheme.Accent.MultiplyAlpha(SelectedRowOpacity);

    internal Color GetHoveredRowColor(SkUiColorScheme scheme) => HoveredRowColor ?? scheme.DefaultForeground.MultiplyAlpha(HoverOpacity);

    internal Color GetHoveredColumnColor(SkUiColorScheme scheme) => HoveredColumnColor ?? scheme.DefaultForeground.MultiplyAlpha(HoverOpacity);

    internal Color GetHoveredCellColor(SkUiColorScheme scheme) => HoveredCellColor ?? scheme.DefaultForeground.MultiplyAlpha(HoverOpacity);

    internal Color GetGridLineColor(SkUiColorScheme scheme) => GridLineColor ?? scheme.DefaultForeground.MultiplyAlpha(GridLineOpacity);

    internal Color GetFrozenLineColor(SkUiColorScheme scheme) => FrozenLineColor ?? scheme.DefaultForeground.MultiplyAlpha(FrozenLineOpacity);
}

/// <summary>
/// How a row or a cell looks for its item (<see cref="SkUiDataGrid.RowStyle"/>, <see cref="SkUiDataGridColumn.CellStyle"/>). Immutable:
/// keep one per look and return it again. What is <c>null</c> stays as it is without the style; a cell's style goes over its row's.
/// </summary>
public sealed record SkUiDataGridCellStyle
{
    /// <summary>What is behind the row or cell.</summary>
    public Color? BackgroundColor { get; init; }

    /// <summary>Color of the text. Cells of a template keep their own.</summary>
    public Color? TextColor { get; init; }

    /// <summary>Whether the text is bold or italic. Cells of a template keep their own.</summary>
    public FontAttributes? FontAttributes { get; init; }
}
