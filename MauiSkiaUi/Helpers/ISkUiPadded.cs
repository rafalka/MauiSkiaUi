namespace MauiSkiaUi;

/// <summary>
/// A view or node with a <c>Padding</c> around its content, on either layer: a badge anchored to the content
/// (<see cref="SkUiBadgeAnchor.Content"/>) sits inside it.
/// </summary>
internal interface ISkUiPadded
{
    /// <summary>The space between the bounds and the content.</summary>
    Thickness Padding { get; }
}
