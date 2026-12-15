using System.ComponentModel;
using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// A badge (a dot, a count, a short text or an icon) drawn at a corner or edge of a Core node (the Core form of <see cref="SkUiBadge"/>'s
/// attached properties): <c>node.SetBadge(new SkUiCoreBadge().SetText("3"))</c>, or <c>node.SetBadgeText("3")</c>. Drawn over
/// the node, outside its own clips; it takes no part in layout or hit-testing, and screen readers hear its text after the
/// node's name. A plain object with change notification; it belongs to one node at a time.
/// </summary>
public sealed class SkUiCoreBadge : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs TextArgs = new(nameof(Text));
    private static readonly PropertyChangedEventArgs CountArgs = new(nameof(Count));
    private static readonly PropertyChangedEventArgs MaxCountArgs = new(nameof(MaxCount));
    private static readonly PropertyChangedEventArgs IconArgs = new(nameof(Icon));
    private static readonly PropertyChangedEventArgs IconSizeArgs = new(nameof(IconSize));
    private static readonly PropertyChangedEventArgs PainterArgs = new(nameof(Painter));
    private static readonly PropertyChangedEventArgs AnimatesChangesArgs = new(nameof(AnimatesChanges));
    private static readonly PropertyChangedEventArgs IsVisibleArgs = new(nameof(IsVisible));
    private static readonly PropertyChangedEventArgs ColorArgs = new(nameof(Color));
    private static readonly PropertyChangedEventArgs TextColorArgs = new(nameof(TextColor));
    private static readonly PropertyChangedEventArgs BorderColorArgs = new(nameof(BorderColor));
    private static readonly PropertyChangedEventArgs BorderWidthArgs = new(nameof(BorderWidth));
    private static readonly PropertyChangedEventArgs FontFamilyArgs = new(nameof(FontFamily));
    private static readonly PropertyChangedEventArgs FontSizeArgs = new(nameof(FontSize));
    private static readonly PropertyChangedEventArgs FontAttributesArgs = new(nameof(FontAttributes));
    private static readonly PropertyChangedEventArgs FontAutoScalingEnabledArgs = new(nameof(FontAutoScalingEnabled));
    private static readonly PropertyChangedEventArgs PaddingArgs = new(nameof(Padding));
    private static readonly PropertyChangedEventArgs DotSizeArgs = new(nameof(DotSize));
    private static readonly PropertyChangedEventArgs MinHeightArgs = new(nameof(MinHeight));
    private static readonly PropertyChangedEventArgs CornerRadiusArgs = new(nameof(CornerRadius));
    private static readonly PropertyChangedEventArgs AlignmentArgs = new(nameof(Alignment));
    private static readonly PropertyChangedEventArgs OverhangArgs = new(nameof(Overhang));
    private static readonly PropertyChangedEventArgs OffsetArgs = new(nameof(Offset));
    private static readonly PropertyChangedEventArgs AnchorArgs = new(nameof(Anchor));
    private static readonly PropertyChangedEventArgs SemanticDescriptionArgs = new(nameof(SemanticDescription));

    /// <summary>The values and drawing state the node draws the badge from.</summary>
    internal SkUiBadgeState State { get; } = new();

    /// <summary>The node the badge is set on, or <c>null</c>.</summary>
    internal SkUiCoreNode? Owner { get => (SkUiCoreNode?)State.Host; set => State.Host = value; }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The badge's text: <c>null</c> (default) no badge; <c>""</c> a dot; anything else the text in a pill.</summary>
    public string? Text { get => State.Text; set => SetText(value); }

    /// <summary>A count to show (default <c>null</c>: none): the number, or "99+" past <see cref="MaxCount"/>; 0 and below show no badge. <see cref="Text"/> wins when both are set.</summary>
    public int? Count { get => State.Count; set => SetCount(value); }

    /// <summary>The largest <see cref="Count"/> shown as it is (default 99); a larger one shows this with a "+".</summary>
    public int MaxCount { get => State.MaxCount; set => SetMaxCount(value); }

    /// <summary>An icon before the text, or alone in a round badge (default <c>null</c>: none), drawn in the text color. A badge that has only an icon shows once it is loaded.</summary>
    public ImageSource? Icon { get => State.Icon; set => SetIcon(value); }

    /// <summary>The icon's size in DIPs (default -1: the look's <see cref="SkUiLook.BadgeIconSize"/>, 12); it follows the system text size as the text does.</summary>
    public double IconSize { get => State.IconSize; set => SetIconSize(value); }

    /// <summary>Draws this badge's shape instead of the look (default <c>null</c>: the look's); the icon and the text are drawn over it.</summary>
    public Action<SKCanvas, SkUiBadgePaint>? Painter { get => State.Painter; set => SetPainter(value); }

    /// <summary>Whether the badge grows in, shrinks away and bumps when its text changes, as the look animates them (default <c>true</c>); never while motion is reduced, nor before its node was drawn.</summary>
    public bool AnimatesChanges { get => State.AnimatesChanges; set => SetAnimatesChanges(value); }

    /// <summary>Whether the badge shows (default <c>true</c>); hides it without losing its text.</summary>
    public bool IsVisible { get => State.IsVisible; set => SetIsVisible(value); }

    /// <summary>The fill (default <c>null</c>: the scheme's <see cref="SkUiColorScheme.BadgeBackground"/>).</summary>
    public Color? Color { get => State.Color; set => SetColor(value); }

    /// <summary>The text color (default <c>null</c>: the scheme's <see cref="SkUiColorScheme.BadgeForeground"/>).</summary>
    public Color? TextColor { get => State.TextColor; set => SetTextColor(value); }

    /// <summary>The ring's color (default <c>null</c>: the scheme's background while the ring has a width).</summary>
    public Color? BorderColor { get => State.BorderColor; set => SetBorderColor(value); }

    /// <summary>The ring's width, inside the badge (default -1: the look's <see cref="SkUiLook.BadgeBorderWidth"/>, none by default).</summary>
    public double BorderWidth { get => State.BorderWidth; set => SetBorderWidth(value); }

    /// <summary>The text's font family (default <c>null</c>: the default font).</summary>
    public string? FontFamily { get => State.FontFamily; set => SetFontFamily(value); }

    /// <summary>The text's font size (default -1: the look's <see cref="SkUiLook.BadgeFontSize"/>, 11).</summary>
    public double FontSize { get => State.FontSize; set => SetFontSize(value); }

    /// <summary>The text's font attributes (default <see cref="FontAttributes.Bold"/>).</summary>
    public FontAttributes FontAttributes { get => State.FontAttributes; set => SetFontAttributes(value); }

    /// <summary>Whether the text, and so the pill, follows the system text size (default <c>true</c>).</summary>
    public bool FontAutoScalingEnabled { get => State.FontAutoScalingEnabled; set => SetFontAutoScalingEnabled(value); }

    /// <summary>The space around the text inside the pill (default <see cref="SkUiBadge.LookPadding"/>: the look's <see cref="SkUiLook.BadgePadding"/>).</summary>
    public Thickness Padding { get => State.Padding; set => SetPadding(value); }

    /// <summary>A dot's diameter (default -1: the look's <see cref="SkUiLook.BadgeDotSize"/>, 8).</summary>
    public double DotSize { get => State.DotSize; set => SetDotSize(value); }

    /// <summary>A pill's minimum height (default -1: the look's <see cref="SkUiLook.BadgeMinHeight"/>, 16).</summary>
    public double MinHeight { get => State.MinHeight; set => SetMinHeight(value); }

    /// <summary>The corner radius (default -1: half the height; 0: square corners).</summary>
    public double CornerRadius { get => State.CornerRadius; set => SetCornerRadius(value); }

    /// <summary>Where the badge sits on its anchor (default <see cref="SkUiBadgeAlignment.TopEnd"/>).</summary>
    public SkUiBadgeAlignment Alignment { get => State.Alignment; set => SetAlignment(value); }

    /// <summary>How far the badge sits outside its anchor's edges, in badge heights, from 0 (inside) to 1 (outside) (default -1: the look's <see cref="SkUiLook.BadgeOverhang"/>, 0.5).</summary>
    public double Overhang { get => State.Overhang; set => SetOverhang(value); }

    /// <summary>A shift in DIPs, toward the end and down (default 0,0); x is mirrored right to left.</summary>
    public Point Offset { get => State.Offset; set => SetOffset(value); }

    /// <summary>What the badge is placed against (default <see cref="SkUiBadgeAnchor.Bounds"/>).</summary>
    public SkUiBadgeAnchor Anchor { get => State.Anchor; set => SetAnchor(value); }

    /// <summary>What screen readers hear after the node's name (default <c>null</c>: the text); a dot is read only when this is set.</summary>
    public string? SemanticDescription { get => State.SemanticDescription; set => SetSemanticDescription(value); }

    /// <summary>Sets <see cref="Text"/>.</summary>
    public SkUiCoreBadge SetText(string? value)
    {
        if (EqualityComparer<string?>.Default.Equals(State.Text, value))
            return this;
        State.Text = value;
        Changed(TextArgs, semantics: true, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Count"/>.</summary>
    public SkUiCoreBadge SetCount(int? value)
    {
        if (EqualityComparer<int?>.Default.Equals(State.Count, value))
            return this;
        State.Count = value;
        Changed(CountArgs, semantics: true, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="MaxCount"/>.</summary>
    public SkUiCoreBadge SetMaxCount(int value)
    {
        SkUiBadge.ThrowIfNotMaxCount(value, nameof(value));
        if (EqualityComparer<int>.Default.Equals(State.MaxCount, value))
            return this;
        State.MaxCount = value;
        Changed(MaxCountArgs, semantics: true, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Icon"/>.</summary>
    public SkUiCoreBadge SetIcon(ImageSource? value)
    {
        if (EqualityComparer<ImageSource?>.Default.Equals(State.Icon, value))
            return this;
        State.Icon = value;
        Changed(IconArgs, semantics: true, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="IconSize"/>.</summary>
    public SkUiCoreBadge SetIconSize(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.IconSize, value))
            return this;
        State.IconSize = value;
        Changed(IconSizeArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Painter"/>.</summary>
    public SkUiCoreBadge SetPainter(Action<SKCanvas, SkUiBadgePaint>? value)
    {
        if (EqualityComparer<Action<SKCanvas, SkUiBadgePaint>?>.Default.Equals(State.Painter, value))
            return this;
        State.Painter = value;
        Changed(PainterArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="AnimatesChanges"/>.</summary>
    public SkUiCoreBadge SetAnimatesChanges(bool value)
    {
        if (EqualityComparer<bool>.Default.Equals(State.AnimatesChanges, value))
            return this;
        State.AnimatesChanges = value;
        Changed(AnimatesChangesArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="IsVisible"/>.</summary>
    public SkUiCoreBadge SetIsVisible(bool value)
    {
        if (EqualityComparer<bool>.Default.Equals(State.IsVisible, value))
            return this;
        State.IsVisible = value;
        Changed(IsVisibleArgs, semantics: true, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Color"/>.</summary>
    public SkUiCoreBadge SetColor(Color? value)
    {
        if (EqualityComparer<Color?>.Default.Equals(State.Color, value))
            return this;
        State.Color = value;
        Changed(ColorArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="TextColor"/>.</summary>
    public SkUiCoreBadge SetTextColor(Color? value)
    {
        if (EqualityComparer<Color?>.Default.Equals(State.TextColor, value))
            return this;
        State.TextColor = value;
        Changed(TextColorArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="BorderColor"/>.</summary>
    public SkUiCoreBadge SetBorderColor(Color? value)
    {
        if (EqualityComparer<Color?>.Default.Equals(State.BorderColor, value))
            return this;
        State.BorderColor = value;
        Changed(BorderColorArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="BorderWidth"/>.</summary>
    public SkUiCoreBadge SetBorderWidth(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.BorderWidth, value))
            return this;
        State.BorderWidth = value;
        Changed(BorderWidthArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="FontFamily"/>.</summary>
    public SkUiCoreBadge SetFontFamily(string? value)
    {
        if (EqualityComparer<string?>.Default.Equals(State.FontFamily, value))
            return this;
        State.FontFamily = value;
        Changed(FontFamilyArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="FontSize"/>.</summary>
    public SkUiCoreBadge SetFontSize(double value)
    {
        SkUiBadge.ThrowIfNotFontSize(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.FontSize, value))
            return this;
        State.FontSize = value;
        Changed(FontSizeArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="FontAttributes"/>.</summary>
    public SkUiCoreBadge SetFontAttributes(FontAttributes value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        if (EqualityComparer<FontAttributes>.Default.Equals(State.FontAttributes, value))
            return this;
        State.FontAttributes = value;
        Changed(FontAttributesArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="FontAutoScalingEnabled"/>.</summary>
    public SkUiCoreBadge SetFontAutoScalingEnabled(bool value)
    {
        if (EqualityComparer<bool>.Default.Equals(State.FontAutoScalingEnabled, value))
            return this;
        State.FontAutoScalingEnabled = value;
        Changed(FontAutoScalingEnabledArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Padding"/>.</summary>
    public SkUiCoreBadge SetPadding(Thickness value)
    {
        SkUiBadge.ThrowIfNotPadding(value, nameof(value));
        if (EqualityComparer<Thickness>.Default.Equals(State.Padding, value))
            return this;
        State.Padding = value;
        Changed(PaddingArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="DotSize"/>.</summary>
    public SkUiCoreBadge SetDotSize(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.DotSize, value))
            return this;
        State.DotSize = value;
        Changed(DotSizeArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="MinHeight"/>.</summary>
    public SkUiCoreBadge SetMinHeight(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.MinHeight, value))
            return this;
        State.MinHeight = value;
        Changed(MinHeightArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="CornerRadius"/>.</summary>
    public SkUiCoreBadge SetCornerRadius(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.CornerRadius, value))
            return this;
        State.CornerRadius = value;
        Changed(CornerRadiusArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Alignment"/>.</summary>
    public SkUiCoreBadge SetAlignment(SkUiBadgeAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (EqualityComparer<SkUiBadgeAlignment>.Default.Equals(State.Alignment, value))
            return this;
        State.Alignment = value;
        Changed(AlignmentArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Overhang"/>.</summary>
    public SkUiCoreBadge SetOverhang(double value)
    {
        SkUiBadge.ThrowIfNotOverhang(value, nameof(value));
        if (EqualityComparer<double>.Default.Equals(State.Overhang, value))
            return this;
        State.Overhang = value;
        Changed(OverhangArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Offset"/>.</summary>
    public SkUiCoreBadge SetOffset(Point value)
    {
        SkUiBadge.ThrowIfNotOffset(value, nameof(value));
        if (EqualityComparer<Point>.Default.Equals(State.Offset, value))
            return this;
        State.Offset = value;
        Changed(OffsetArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="Anchor"/>.</summary>
    public SkUiCoreBadge SetAnchor(SkUiBadgeAnchor value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (EqualityComparer<SkUiBadgeAnchor>.Default.Equals(State.Anchor, value))
            return this;
        State.Anchor = value;
        Changed(AnchorArgs, semantics: false, adornment: true);
        return this;
    }

    /// <summary>Sets <see cref="SemanticDescription"/>.</summary>
    public SkUiCoreBadge SetSemanticDescription(string? value)
    {
        if (EqualityComparer<string?>.Default.Equals(State.SemanticDescription, value))
            return this;
        State.SemanticDescription = value;
        Changed(SemanticDescriptionArgs, semantics: true, adornment: false);
        return this;
    }

    private void Changed(PropertyChangedEventArgs args, bool semantics, bool adornment)
    {
        Owner?.OnBadgeChanged(semantics, adornment);
        PropertyChanged?.Invoke(this, args);
    }
}

/// <summary>Badge shortcuts on Core nodes: they return the node, so they chain with its own setters.</summary>
public static class SkUiCoreBadgeExtensions
{
    /// <summary>Sets <paramref name="node"/>'s <see cref="SkUiCoreNode.Badge"/> and returns the node.</summary>
    public static T SetBadge<T>(this T node, SkUiCoreBadge? badge) where T : SkUiCoreNode
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Badge = badge;
        return node;
    }

    /// <summary>
    /// Sets the text of <paramref name="node"/>'s badge (<c>null</c>: none; <c>""</c>: a dot), making the badge on first use,
    /// and returns the node.
    /// </summary>
    public static T SetBadgeText<T>(this T node, string? text) where T : SkUiCoreNode
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Badge is { } badge)
            badge.SetText(text);
        else if (text is not null)
            node.Badge = new SkUiCoreBadge().SetText(text);
        return node;
    }

    /// <summary>
    /// Sets the count of <paramref name="node"/>'s badge ("99+" past its <see cref="SkUiCoreBadge.MaxCount"/>; <c>null</c>, 0 and
    /// below: none), making the badge on first use, and returns the node.
    /// </summary>
    public static T SetBadgeCount<T>(this T node, int? count) where T : SkUiCoreNode
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Badge is { } badge)
            badge.SetCount(count);
        else if (count is not null)
            node.Badge = new SkUiCoreBadge().SetCount(count);
        return node;
    }
}
