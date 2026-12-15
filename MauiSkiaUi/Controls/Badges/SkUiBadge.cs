using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// Attached properties that draw a badge (a dot, a count, a short text or an icon) at a corner or edge of any drawn view:
/// <c>sk:SkUiBadge.Text="3"</c>. The badge is drawn over the view, outside its own clips, and takes no part in layout or
/// hit-testing; screen readers hear its text after the view's name. Core nodes take a <see cref="Core.SkUiCoreBadge"/>.
/// </summary>
/// <remarks>
/// A view pays nothing until a badge property is set on it. Set on a bindable object that is not a drawn view, the
/// properties do nothing (a warning is written once). A badge that sticks out needs room around the view when its parent
/// clips (a margin).
/// </remarks>
public static class SkUiBadge
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiBadge);

    private static bool _warned;

    /// <summary>Attached: the badge's text. <c>null</c> (the default): no badge; <c>""</c>: a dot; anything else: the text in a pill.</summary>
    public static readonly BindableProperty TextProperty = Create("Text", typeof(string), null, null,
        (badge, value) => badge.Text = (string?)value, semantics: true);

    /// <summary>
    /// Attached: a count to show (default <c>null</c>: none): the number, or "99+" past <see cref="MaxCountProperty"/>; 0 and
    /// below show no badge. <see cref="TextProperty"/> wins when both are set.
    /// </summary>
    public static readonly BindableProperty CountProperty = Create("Count", typeof(int?), null, null,
        (badge, value) => badge.Count = (int?)value, semantics: true);

    /// <summary>Attached: the largest <see cref="CountProperty"/> shown as it is (default 99); a larger one shows this with a "+".</summary>
    public static readonly BindableProperty MaxCountProperty = Create("MaxCount", typeof(int), SkUiBadgeState.DefaultMaxCount,
        (_, value) => value is > 0, (badge, value) => badge.MaxCount = (int)value!, semantics: true);

    /// <summary>
    /// Attached: an icon before the text, or alone in a round badge (default <c>null</c>: none), drawn in the text color. A
    /// badge that has only an icon shows once it is loaded.
    /// </summary>
    public static readonly BindableProperty IconProperty = Create("Icon", typeof(ImageSource), null, null,
        (badge, value) => badge.Icon = (ImageSource?)value, semantics: true);

    /// <summary>Attached: the icon's size in DIPs (default -1: the look's <see cref="SkUiLook.BadgeIconSize"/>, 12); it follows the system text size as the text does.</summary>
    public static readonly BindableProperty IconSizeProperty = Create("IconSize", typeof(double), -1d, SkUiValidate.NonNegativeOrLook,
        (badge, value) => badge.IconSize = (double)value!);

    /// <summary>Attached: draws this badge's shape instead of the look (default <c>null</c>: the look's); the icon and the text are drawn over it.</summary>
    public static readonly BindableProperty PainterProperty = Create("Painter", typeof(Action<SKCanvas, SkUiBadgePaint>), null, null,
        (badge, value) => badge.Painter = (Action<SKCanvas, SkUiBadgePaint>?)value);

    /// <summary>
    /// Attached: whether the badge grows in, shrinks away and bumps when its text changes, as the look animates them
    /// (<see cref="SkUiTransitionKind.BadgeAppear"/>, <see cref="SkUiTransitionKind.BadgeDisappear"/>,
    /// <see cref="SkUiTransitionKind.BadgeChange"/>; default <c>true</c>). Never while motion is reduced, nor before its view was drawn.
    /// </summary>
    public static readonly BindableProperty AnimatesChangesProperty = Create("AnimatesChanges", typeof(bool), true, null,
        (badge, value) => badge.AnimatesChanges = (bool)value!);

    /// <summary>Attached: whether the badge shows (default <c>true</c>); hides it without losing its text.</summary>
    public static readonly BindableProperty IsVisibleProperty = Create("IsVisible", typeof(bool), true, null,
        (badge, value) => badge.IsVisible = (bool)value!, semantics: true);

    /// <summary>Attached: the badge's fill (default <c>null</c>: the scheme's <see cref="SkUiColorScheme.BadgeBackground"/>).</summary>
    public static readonly BindableProperty ColorProperty = Create("Color", typeof(Color), null, null,
        (badge, value) => badge.Color = (Color?)value);

    /// <summary>Attached: the badge's text color (default <c>null</c>: the scheme's <see cref="SkUiColorScheme.BadgeForeground"/>).</summary>
    public static readonly BindableProperty TextColorProperty = Create("TextColor", typeof(Color), null, null,
        (badge, value) => badge.TextColor = (Color?)value);

    /// <summary>
    /// Attached: the color of the ring around the badge (default <c>null</c>: the scheme's background while the ring has a
    /// width).
    /// </summary>
    public static readonly BindableProperty BorderColorProperty = Create("BorderColor", typeof(Color), null, null,
        (badge, value) => badge.BorderColor = (Color?)value);

    /// <summary>Attached: the ring's width, inside the badge (default -1: the look's <see cref="SkUiLook.BadgeBorderWidth"/>, none by default).</summary>
    public static readonly BindableProperty BorderWidthProperty = Create("BorderWidth", typeof(double), -1d, SkUiValidate.NonNegativeOrLook,
        (badge, value) => badge.BorderWidth = (double)value!);

    /// <summary>Attached: the text's font family (default <c>null</c>: the default font).</summary>
    public static readonly BindableProperty FontFamilyProperty = Create("FontFamily", typeof(string), null, null,
        (badge, value) => badge.FontFamily = (string?)value);

    /// <summary>Attached: the text's font size (default -1: the look's <see cref="SkUiLook.BadgeFontSize"/>, 11).</summary>
    public static readonly BindableProperty FontSizeProperty = Create("FontSize", typeof(double), -1d, (_, value) => value is double size && IsFontSize(size),
        (badge, value) => badge.FontSize = (double)value!);

    /// <summary>Attached: the text's font attributes (default <see cref="Microsoft.Maui.Controls.FontAttributes.Bold"/>).</summary>
    public static readonly BindableProperty FontAttributesProperty = Create("FontAttributes", typeof(FontAttributes), FontAttributes.Bold,
        SkUiValidate.Flags<FontAttributes>, (badge, value) => badge.FontAttributes = (FontAttributes)value!);

    /// <summary>Attached: whether the text, and so the pill, follows the system text size (default <c>true</c>).</summary>
    public static readonly BindableProperty FontAutoScalingEnabledProperty = Create("FontAutoScalingEnabled", typeof(bool), true, null,
        (badge, value) => badge.FontAutoScalingEnabled = (bool)value!);

    /// <summary>
    /// Attached: the space around the text inside the pill (default <see cref="LookPadding"/>, all -1: the look's
    /// <see cref="SkUiLook.BadgePadding"/>, 4 by 1).
    /// </summary>
    public static readonly BindableProperty PaddingProperty = Create("Padding", typeof(Thickness), SkUiBadgeState.LookPadding,
        (_, value) => value is Thickness padding && SkUiBadgeState.IsPadding(padding), (badge, value) => badge.Padding = (Thickness)value!);

    /// <summary>Attached: a dot's diameter (default -1: the look's <see cref="SkUiLook.BadgeDotSize"/>, 8).</summary>
    public static readonly BindableProperty DotSizeProperty = Create("DotSize", typeof(double), -1d, SkUiValidate.NonNegativeOrLook,
        (badge, value) => badge.DotSize = (double)value!);

    /// <summary>
    /// Attached: a pill's minimum height (default -1: the look's <see cref="SkUiLook.BadgeMinHeight"/>, 16). A pill is at least
    /// as wide as it is tall.
    /// </summary>
    public static readonly BindableProperty MinHeightProperty = Create("MinHeight", typeof(double), -1d, SkUiValidate.NonNegativeOrLook,
        (badge, value) => badge.MinHeight = (double)value!);

    /// <summary>Attached: the corner radius (default -1: half the height, a pill or a circle; 0: square corners).</summary>
    public static readonly BindableProperty CornerRadiusProperty = Create("CornerRadius", typeof(double), -1d, SkUiValidate.NonNegativeOrLook,
        (badge, value) => badge.CornerRadius = (double)value!);

    /// <summary>Attached: where the badge sits on its anchor (default <see cref="SkUiBadgeAlignment.TopEnd"/>).</summary>
    public static readonly BindableProperty AlignmentProperty = Create("Alignment", typeof(SkUiBadgeAlignment), SkUiBadgeAlignment.TopEnd,
        SkUiValidate.Defined<SkUiBadgeAlignment>, (badge, value) => badge.Alignment = (SkUiBadgeAlignment)value!);

    /// <summary>
    /// Attached: how far the badge sits outside its anchor's edges, in badge heights, from 0 (inside) through 0.5 (centered on
    /// the edge) to 1 (outside) (default -1: the look's <see cref="SkUiLook.BadgeOverhang"/>, 0.5).
    /// </summary>
    public static readonly BindableProperty OverhangProperty = Create("Overhang", typeof(double), -1d, (_, value) => value is double overhang && IsOverhang(overhang),
        (badge, value) => badge.Overhang = (double)value!);

    /// <summary>Attached: a shift in DIPs, toward the end and down (default 0,0); x is mirrored right to left.</summary>
    public static readonly BindableProperty OffsetProperty = Create("Offset", typeof(Point), default(Point), (_, value) => value is Point offset && IsOffset(offset),
        (badge, value) => badge.Offset = (Point)value!);

    /// <summary>Attached: what the badge is placed against (default <see cref="SkUiBadgeAnchor.Bounds"/>).</summary>
    public static readonly BindableProperty AnchorProperty = Create("Anchor", typeof(SkUiBadgeAnchor), SkUiBadgeAnchor.Bounds,
        SkUiValidate.Defined<SkUiBadgeAnchor>, (badge, value) => badge.Anchor = (SkUiBadgeAnchor)value!);

    /// <summary>
    /// Attached: what screen readers hear after the view's name (default <c>null</c>: the text). A dot is read only when this
    /// is set.
    /// </summary>
    public static readonly BindableProperty SemanticDescriptionProperty = Create("SemanticDescription", typeof(string), null, null,
        (badge, value) => badge.SemanticDescription = (string?)value, semantics: true, adornment: false);

    /// <summary>The <see cref="PaddingProperty"/> value that takes the look's padding.</summary>
    public static Thickness LookPadding => SkUiBadgeState.LookPadding;

    private static BindableProperty Create(string name, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type, object? defaultValue, BindableProperty.ValidateValueDelegate? validate,
        Action<SkUiBadgeState, object?> apply, bool semantics = false, bool adornment = true) =>
        BindableProperty.CreateAttached(name, type, BindableDeclaringType, defaultValue, validateValue: validate,
            propertyChanged: (bindable, _, value) =>
            {
                if (bindable is SkUiView view)
                    view.OnBadgeChanged(apply, value, semantics, adornment);
                else
                    WarnNotDrawn(bindable);
            });

    private static void WarnNotDrawn(BindableObject bindable)
    {
        if (_warned)
            return;
        _warned = true;
        Trace.WriteLine($"SkiaUi: {nameof(SkUiBadge)} properties draw a badge only on drawn views (SkUi*); {bindable.GetType().Name} shows none.");
    }

    // Validation shared with SkUiCoreBadge.

    /// <summary>Whether <paramref name="size"/> is a valid font size: positive and finite, or -1 (the look's).</summary>
    internal static bool IsFontSize(double size) => size == -1 || double.IsFinite(size) && size > 0; // exact: -1 is a sentinel

    /// <summary>Whether <paramref name="overhang"/> is valid: from 0 to 1, or -1 (the look's).</summary>
    internal static bool IsOverhang(double overhang) => overhang == -1 || overhang is >= 0 and <= 1; // exact: -1 is a sentinel

    /// <summary>Whether <paramref name="offset"/> is finite.</summary>
    internal static bool IsOffset(Point offset) => double.IsFinite(offset.X) && double.IsFinite(offset.Y);

    internal static void ThrowIfNotMaxCount(int value, string name) => ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);

    internal static void ThrowIfNotFontSize(double value, string name)
    {
        if (!IsFontSize(value))
            throw new ArgumentOutOfRangeException(name, value, "A font size is positive and finite, or -1 for the look's.");
    }

    internal static void ThrowIfNotOverhang(double value, string name)
    {
        if (!IsOverhang(value))
            throw new ArgumentOutOfRangeException(name, value, "An overhang is from 0 to 1, or -1 for the look's.");
    }

    internal static void ThrowIfNotOffset(Point value, string name)
    {
        if (!IsOffset(value))
            throw new ArgumentOutOfRangeException(name, value, "An offset is finite.");
    }

    internal static void ThrowIfNotPadding(Thickness value, string name)
    {
        if (!SkUiBadgeState.IsPadding(value))
            throw new ArgumentOutOfRangeException(name, value, "A padding is non-negative and finite, or LookPadding for the look's.");
    }

    // MAUI's attached-property accessors.

    /// <summary>Gets <see cref="TextProperty"/>.</summary>
    public static string? GetText(BindableObject view) => (string?)view.GetValue(TextProperty);

    /// <summary>Sets <see cref="TextProperty"/> (<c>null</c>: no badge; <c>""</c>: a dot).</summary>
    public static void SetText(BindableObject view, string? value) => view.SetValue(TextProperty, value);

    /// <summary>Gets <see cref="CountProperty"/>.</summary>
    public static int? GetCount(BindableObject view) => (int?)view.GetValue(CountProperty);

    /// <summary>Sets <see cref="CountProperty"/> (<c>null</c>, 0 and below: no badge).</summary>
    public static void SetCount(BindableObject view, int? value) => view.SetValue(CountProperty, value);

    /// <summary>Gets <see cref="MaxCountProperty"/>.</summary>
    public static int GetMaxCount(BindableObject view) => (int)view.GetValue(MaxCountProperty);

    /// <summary>Sets <see cref="MaxCountProperty"/> (at least 1).</summary>
    public static void SetMaxCount(BindableObject view, int value)
    {
        ThrowIfNotMaxCount(value, nameof(value));
        view.SetValue(MaxCountProperty, value);
    }

    /// <summary>Gets <see cref="IconProperty"/>.</summary>
    public static ImageSource? GetIcon(BindableObject view) => (ImageSource?)view.GetValue(IconProperty);

    /// <summary>Sets <see cref="IconProperty"/>.</summary>
    public static void SetIcon(BindableObject view, ImageSource? value) => view.SetValue(IconProperty, value);

    /// <summary>Gets <see cref="IconSizeProperty"/>.</summary>
    public static double GetIconSize(BindableObject view) => (double)view.GetValue(IconSizeProperty);

    /// <summary>Sets <see cref="IconSizeProperty"/> (-1: the look's).</summary>
    public static void SetIconSize(BindableObject view, double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        view.SetValue(IconSizeProperty, value);
    }

    /// <summary>Gets <see cref="PainterProperty"/>.</summary>
    public static Action<SKCanvas, SkUiBadgePaint>? GetPainter(BindableObject view) => (Action<SKCanvas, SkUiBadgePaint>?)view.GetValue(PainterProperty);

    /// <summary>Sets <see cref="PainterProperty"/>.</summary>
    public static void SetPainter(BindableObject view, Action<SKCanvas, SkUiBadgePaint>? value) => view.SetValue(PainterProperty, value);

    /// <summary>Gets <see cref="AnimatesChangesProperty"/>.</summary>
    public static bool GetAnimatesChanges(BindableObject view) => (bool)view.GetValue(AnimatesChangesProperty);

    /// <summary>Sets <see cref="AnimatesChangesProperty"/>.</summary>
    public static void SetAnimatesChanges(BindableObject view, bool value) => view.SetValue(AnimatesChangesProperty, value);

    /// <summary>Gets <see cref="IsVisibleProperty"/>.</summary>
    public static bool GetIsVisible(BindableObject view) => (bool)view.GetValue(IsVisibleProperty);

    /// <summary>Sets <see cref="IsVisibleProperty"/>.</summary>
    public static void SetIsVisible(BindableObject view, bool value) => view.SetValue(IsVisibleProperty, value);

    /// <summary>Gets <see cref="ColorProperty"/>.</summary>
    public static Color? GetColor(BindableObject view) => (Color?)view.GetValue(ColorProperty);

    /// <summary>Sets <see cref="ColorProperty"/>.</summary>
    public static void SetColor(BindableObject view, Color? value) => view.SetValue(ColorProperty, value);

    /// <summary>Gets <see cref="TextColorProperty"/>.</summary>
    public static Color? GetTextColor(BindableObject view) => (Color?)view.GetValue(TextColorProperty);

    /// <summary>Sets <see cref="TextColorProperty"/>.</summary>
    public static void SetTextColor(BindableObject view, Color? value) => view.SetValue(TextColorProperty, value);

    /// <summary>Gets <see cref="BorderColorProperty"/>.</summary>
    public static Color? GetBorderColor(BindableObject view) => (Color?)view.GetValue(BorderColorProperty);

    /// <summary>Sets <see cref="BorderColorProperty"/>.</summary>
    public static void SetBorderColor(BindableObject view, Color? value) => view.SetValue(BorderColorProperty, value);

    /// <summary>Gets <see cref="BorderWidthProperty"/>.</summary>
    public static double GetBorderWidth(BindableObject view) => (double)view.GetValue(BorderWidthProperty);

    /// <summary>Sets <see cref="BorderWidthProperty"/> (-1: the look's).</summary>
    public static void SetBorderWidth(BindableObject view, double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        view.SetValue(BorderWidthProperty, value);
    }

    /// <summary>Gets <see cref="FontFamilyProperty"/>.</summary>
    public static string? GetFontFamily(BindableObject view) => (string?)view.GetValue(FontFamilyProperty);

    /// <summary>Sets <see cref="FontFamilyProperty"/>.</summary>
    public static void SetFontFamily(BindableObject view, string? value) => view.SetValue(FontFamilyProperty, value);

    /// <summary>Gets <see cref="FontSizeProperty"/>.</summary>
    public static double GetFontSize(BindableObject view) => (double)view.GetValue(FontSizeProperty);

    /// <summary>Sets <see cref="FontSizeProperty"/> (-1: the look's).</summary>
    public static void SetFontSize(BindableObject view, double value)
    {
        ThrowIfNotFontSize(value, nameof(value));
        view.SetValue(FontSizeProperty, value);
    }

    /// <summary>Gets <see cref="FontAttributesProperty"/>.</summary>
    public static FontAttributes GetFontAttributes(BindableObject view) => (FontAttributes)view.GetValue(FontAttributesProperty);

    /// <summary>Sets <see cref="FontAttributesProperty"/>.</summary>
    public static void SetFontAttributes(BindableObject view, FontAttributes value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        view.SetValue(FontAttributesProperty, value);
    }

    /// <summary>Gets <see cref="FontAutoScalingEnabledProperty"/>.</summary>
    public static bool GetFontAutoScalingEnabled(BindableObject view) => (bool)view.GetValue(FontAutoScalingEnabledProperty);

    /// <summary>Sets <see cref="FontAutoScalingEnabledProperty"/>.</summary>
    public static void SetFontAutoScalingEnabled(BindableObject view, bool value) => view.SetValue(FontAutoScalingEnabledProperty, value);

    /// <summary>Gets <see cref="PaddingProperty"/>.</summary>
    public static Thickness GetPadding(BindableObject view) => (Thickness)view.GetValue(PaddingProperty);

    /// <summary>Sets <see cref="PaddingProperty"/> (<see cref="LookPadding"/>: the look's).</summary>
    public static void SetPadding(BindableObject view, Thickness value)
    {
        ThrowIfNotPadding(value, nameof(value));
        view.SetValue(PaddingProperty, value);
    }

    /// <summary>Gets <see cref="DotSizeProperty"/>.</summary>
    public static double GetDotSize(BindableObject view) => (double)view.GetValue(DotSizeProperty);

    /// <summary>Sets <see cref="DotSizeProperty"/> (-1: the look's).</summary>
    public static void SetDotSize(BindableObject view, double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        view.SetValue(DotSizeProperty, value);
    }

    /// <summary>Gets <see cref="MinHeightProperty"/>.</summary>
    public static double GetMinHeight(BindableObject view) => (double)view.GetValue(MinHeightProperty);

    /// <summary>Sets <see cref="MinHeightProperty"/> (-1: the look's).</summary>
    public static void SetMinHeight(BindableObject view, double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        view.SetValue(MinHeightProperty, value);
    }

    /// <summary>Gets <see cref="CornerRadiusProperty"/>.</summary>
    public static double GetCornerRadius(BindableObject view) => (double)view.GetValue(CornerRadiusProperty);

    /// <summary>Sets <see cref="CornerRadiusProperty"/> (-1: half the height).</summary>
    public static void SetCornerRadius(BindableObject view, double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        view.SetValue(CornerRadiusProperty, value);
    }

    /// <summary>Gets <see cref="AlignmentProperty"/>.</summary>
    public static SkUiBadgeAlignment GetAlignment(BindableObject view) => (SkUiBadgeAlignment)view.GetValue(AlignmentProperty);

    /// <summary>Sets <see cref="AlignmentProperty"/>.</summary>
    public static void SetAlignment(BindableObject view, SkUiBadgeAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        view.SetValue(AlignmentProperty, value);
    }

    /// <summary>Gets <see cref="OverhangProperty"/>.</summary>
    public static double GetOverhang(BindableObject view) => (double)view.GetValue(OverhangProperty);

    /// <summary>Sets <see cref="OverhangProperty"/> (-1: the look's).</summary>
    public static void SetOverhang(BindableObject view, double value)
    {
        ThrowIfNotOverhang(value, nameof(value));
        view.SetValue(OverhangProperty, value);
    }

    /// <summary>Gets <see cref="OffsetProperty"/>.</summary>
    public static Point GetOffset(BindableObject view) => (Point)view.GetValue(OffsetProperty);

    /// <summary>Sets <see cref="OffsetProperty"/>.</summary>
    public static void SetOffset(BindableObject view, Point value)
    {
        ThrowIfNotOffset(value, nameof(value));
        view.SetValue(OffsetProperty, value);
    }

    /// <summary>Gets <see cref="AnchorProperty"/>.</summary>
    public static SkUiBadgeAnchor GetAnchor(BindableObject view) => (SkUiBadgeAnchor)view.GetValue(AnchorProperty);

    /// <summary>Sets <see cref="AnchorProperty"/>.</summary>
    public static void SetAnchor(BindableObject view, SkUiBadgeAnchor value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        view.SetValue(AnchorProperty, value);
    }

    /// <summary>Gets <see cref="SemanticDescriptionProperty"/>.</summary>
    public static string? GetSemanticDescription(BindableObject view) => (string?)view.GetValue(SemanticDescriptionProperty);

    /// <summary>Sets <see cref="SemanticDescriptionProperty"/>.</summary>
    public static void SetSemanticDescription(BindableObject view, string? value) => view.SetValue(SemanticDescriptionProperty, value);
}
