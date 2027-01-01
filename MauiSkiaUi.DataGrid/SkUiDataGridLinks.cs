namespace MauiSkiaUi.DataGrid;

/// <summary>
/// The scroll links of two groups of cells, the scrolling and the frozen ones of a row or the header. They keep the frozen group in
/// place, cut the scrolling one off where the frozen one begins, so nothing has to cover it, and run on the render thread.
/// </summary>
internal sealed class SkUiDataGridLinks(SkUiScrollView scroller, bool isHeader)
{
    private (double Width, double MaximumOffset, bool IsRightToLeft)? _range; // what the links are set up for

    /// <summary>Cuts the scrolling group off at its leading side.</summary>
    public SkUiScrollEffect Clip { get; } = Link(SkUiScrollEffectProperty.ClipWidth, scroller).SetClipEdge(SkUiClipEdge.End);

    /// <summary>Moves the header's scrolling group with the rows, which are in the scroller and need none.</summary>
    public SkUiScrollEffect? Follow { get; } = isHeader ? Link(SkUiScrollEffectProperty.TranslationX, scroller) : null;

    /// <summary>Keeps the rows' frozen group in place. The header's is in place, and only goes along with rows pulled past their start.</summary>
    public SkUiScrollEffect Frozen { get; } = Link(SkUiScrollEffectProperty.TranslationX, scroller);

    /// <summary>A link to the horizontal offset. It moves exactly with the content, so reduced motion keeps it.</summary>
    internal static SkUiScrollEffect Link(SkUiScrollEffectProperty property, SkUiScrollView scroller) =>
        new() { Property = property, Orientation = ScrollOrientation.Horizontal, Source = scroller, ReducedMotion = SkUiScrollEffectReducedMotion.Run };

    /// <summary>
    /// Takes the columns' widths, the scroller's range and the direction. Not when arranged: a narrower viewport changes the links of a
    /// row whose own size stays.
    /// </summary>
    public void Update(SkUiDataGridLayout layout)
    {
        var range = (layout.ScrollingWidth, layout.MaximumOffset, layout.IsRightToLeft);
        if (_range == range)
            return;
        _range = range;
        var (width, maximumOffset, isRightToLeft) = range;
        // Distances from the leading side, as offsets of the scroller.
        var (from, to) = isRightToLeft ? (maximumOffset - width, maximumOffset) : (0, width);
        // Cut off by as much as was scrolled: all of it at the start, none left when every scrolling column went by.
        Clip.SetInput(from, to);
        Clip.SetOutput(isRightToLeft ? 0 : width, isRightToLeft ? width : 0);
        if (Follow is null)
        {
            Frozen.SetInput(from, to);
            Frozen.SetOutput(isRightToLeft ? -width : 0, isRightToLeft ? 0 : width);
            return;
        }
        // Against the offset, also where the rows are pulled past their start; there the frozen cells go along, as the rows' do.
        var start = isRightToLeft ? maximumOffset : 0;
        Follow.SetInput(start - width, start + width);
        Follow.SetOutput(width, -width);
        Frozen.SetInput(isRightToLeft ? start : -width, isRightToLeft ? start + width : 0);
        Frozen.SetOutput(isRightToLeft ? 0 : width, isRightToLeft ? -width : 0);
    }
}
