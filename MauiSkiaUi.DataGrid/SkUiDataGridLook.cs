namespace MauiSkiaUi.DataGrid;

/// <summary>A grid's style with the colors of its scheme filled in: what its header and rows draw with.</summary>
internal sealed class SkUiDataGridLook
{
    public SkUiDataGridLook(SkUiColorScheme scheme) => Update(SkUiDataGridStyle.Default, scheme);

    public SkUiDataGridStyle Style { get; private set; } = SkUiDataGridStyle.Default;
    public Color TextColor { get; private set; } = Colors.Black;
    public Color HeaderTextColor { get; private set; } = Colors.Black;
    public Color? AlternateRowColor { get; private set; }
    public Color SelectedRowColor { get; private set; } = Colors.Transparent;
    public Color HoveredRowColor { get; private set; } = Colors.Transparent;
    public Color HoveredColumnColor { get; private set; } = Colors.Transparent;
    public Color HoveredCellColor { get; private set; } = Colors.Transparent;
    public Color GridLineColor { get; private set; } = Colors.Transparent;
    public Color FrozenLineColor { get; private set; } = Colors.Transparent;

    /// <summary>The height a row gives to the line below it.</summary>
    public double HorizontalLine => Style.GridLines.HasFlag(SkUiDataGridLines.Horizontal) ? Style.GridLineThickness : 0;

    /// <summary>The width a column gives to the line after it.</summary>
    public double VerticalLine => Style.GridLines.HasFlag(SkUiDataGridLines.Vertical) ? Style.GridLineThickness : 0;

    public void Update(SkUiDataGridStyle style, SkUiColorScheme scheme)
    {
        Style = style;
        TextColor = style.GetTextColor(scheme);
        HeaderTextColor = style.GetHeaderTextColor(scheme);
        AlternateRowColor = style.GetAlternateRowColor(scheme);
        SelectedRowColor = style.GetSelectedRowColor(scheme);
        HoveredRowColor = style.GetHoveredRowColor(scheme);
        HoveredColumnColor = style.GetHoveredColumnColor(scheme);
        HoveredCellColor = style.GetHoveredCellColor(scheme);
        GridLineColor = style.GetGridLineColor(scheme);
        FrozenLineColor = style.GetFrozenLineColor(scheme);
    }
}
