namespace MauiSkiaUi;

/// <summary>
/// A drawn horizontal stack whose item views are created on demand: <see cref="SkUiVirtualVerticalStackLayout"/> with its
/// items following each other from left to right (from right to left in right-to-left layouts), inside a horizontal
/// <see cref="SkUiScrollView"/> (or an <see cref="SkUiVirtualScrollView"/> whose <see cref="SkUiScrollView.Orientation"/> is
/// <see cref="ScrollOrientation.Horizontal"/>). Every member works along X: <see cref="SkUiVirtualVerticalStackLayoutBase.ItemExtent"/>,
/// <see cref="SkUiVirtualVerticalStackLayoutBase.EstimatedItemSize"/> and <see cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize"/>
/// are widths, the prefetch distances are horizontal, and items are measured at the layout's height (as tall as they
/// measure when the height is not constrained; the layout is then as tall as its tallest realized item).
/// </summary>
/// <remarks>
/// It derives from the vertical layout for its items (<c>ItemsSource</c>, <c>ItemTemplate</c>, item factories and the
/// engine's members), so its fluent setters return <see cref="SkUiVirtualVerticalStackLayout"/>. It needs a scroller that
/// scrolls horizontally above it (<see cref="ScrollOrientation.Horizontal"/> or <see cref="ScrollOrientation.Both"/>); a
/// vertical one does not move its window.
/// </remarks>
public class SkUiVirtualHorizontalStackLayout : SkUiVirtualVerticalStackLayout
{
    /// <summary>Creates an empty horizontal virtual stack.</summary>
    public SkUiVirtualHorizontalStackLayout() => IsHorizontal = true;
}
