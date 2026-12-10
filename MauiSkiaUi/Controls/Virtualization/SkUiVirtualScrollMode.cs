namespace MauiSkiaUi;

/// <summary>
/// How a virtual stack (<see cref="SkUiVirtualVerticalStackLayoutBase.VirtualScrollMode"/>,
/// <see cref="SkUiVirtualScrollView.VirtualScrollMode"/>, <see cref="Core.SkUiCoreVirtualStackLayout.VirtualScrollMode"/>)
/// treats the ends of its items.
/// </summary>
public enum SkUiVirtualScrollMode
{
    /// <summary>A list with a start and an end (default): every item keeps its measured size once realized.</summary>
    Normal,

    /// <summary>
    /// An endless feed: more items load at the end automatically (on the SkUi layer, <see cref="SkUiLoadMoreMode.None"/> reads as
    /// <see cref="SkUiLoadMoreMode.Auto"/>), and items released far from what shows are estimated again, so the layout keeps no
    /// measured size for what was scrolled past.
    /// </summary>
    InfiniteFeed,

    /// <summary>
    /// The items wrap around: the first follows the last and the last precedes the first, in both directions, with items of
    /// any size. No load-more and no remaining-items threshold (there is no end).
    /// </summary>
    Loop
}
