using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A badge's values and what drawing it keeps (its text layout and last measure), for one view (<see cref="SkUiBadge"/>'s
/// attached properties) or one node (<see cref="Core.SkUiCoreBadge"/>). Made the first time a badge is set: views without one pay
/// nothing. Placement and drawing read the look current while the host records (its look scope).
/// </summary>
internal sealed class SkUiBadgeState
{
    /// <summary>The <c>Padding</c> sentinel: the look's <see cref="SkUiLook.BadgePadding"/>.</summary>
    internal static readonly Thickness LookPadding = new(-1);

    public string? Text;
    public bool IsVisible = true;
    public Color? Color;
    public Color? TextColor;
    public Color? BorderColor;
    public double BorderWidth = -1;
    public string? FontFamily;
    public double FontSize = -1;
    public FontAttributes FontAttributes = FontAttributes.Bold;
    public bool FontAutoScalingEnabled = true;
    public Thickness Padding = LookPadding;
    public double DotSize = -1;
    public double MinHeight = -1;
    public double CornerRadius = -1;
    public SkUiBadgeAlignment Alignment = SkUiBadgeAlignment.TopEnd;
    public double Overhang = -1;
    public Point Offset;
    public SkUiBadgeAnchor Anchor = SkUiBadgeAnchor.Bounds;
    public string? SemanticDescription;

    private SkUiTextLayout? _layout;
    private string? _layoutText;
    private string? _measuredText;
    private SkUiTextStyle _measuredStyle;
    private Size _textSize;

    /// <summary>Whether the badge is drawn: it has a text (an empty one is a dot) and is visible.</summary>
    public bool Shows => IsVisible && Text is not null;

    /// <summary>
    /// What screen readers hear after the host's name: <see cref="SemanticDescription"/>, else the text; <c>null</c> while the
    /// badge does not show, and for a dot without a description.
    /// </summary>
    public string? SemanticText => !Shows ? null
        : !string.IsNullOrWhiteSpace(SemanticDescription) ? SemanticDescription
        : string.IsNullOrWhiteSpace(Text) ? null : Text;

    /// <summary>Whether <paramref name="padding"/> is a valid <c>Padding</c>: non-negative and finite, or <see cref="LookPadding"/>.</summary>
    public static bool IsPadding(Thickness padding) => padding == LookPadding || SkUiValidate.IsThickness(padding);

    /// <summary>Where the badge is drawn for a host whose anchor is <paramref name="anchor"/> (local DIPs); empty while it does not show.</summary>
    public SKRect GetBounds(SKRect anchor, bool rightToLeft)
    {
        if (!Shows)
            return SKRect.Empty;
        var look = SkUiLook.Current;
        var size = Measure(look);
        var overhang = Overhang < 0 ? look.BadgeOverhang : Overhang;
        var offset = new Point(rightToLeft ? -Offset.X : Offset.X, Offset.Y);
        return look.GetBadgeBounds(new SkUiBadgeLayout(anchor, size, Alignment, overhang, offset, rightToLeft));
    }

    /// <summary>Draws the badge in <paramref name="bounds"/> (from <see cref="GetBounds"/>): the look's shape, then the text centered in it.</summary>
    public void Draw(SKCanvas canvas, SKRect bounds, bool enabled)
    {
        if (!Shows || bounds.IsEmpty)
            return;
        var look = SkUiLook.Current;
        var height = bounds.Height;
        var radius = CornerRadius < 0 ? height / 2 : (float)Math.Min(CornerRadius, Math.Min(bounds.Width, height) / 2);
        var borderWidth = (float)(BorderWidth < 0 ? look.BadgeBorderWidth : BorderWidth);
        var border = BorderColor ?? (borderWidth > 0 ? SkUiColors.DefaultBackground : Colors.Transparent);
        var isDot = Text!.Length == 0;
        look.DrawBadge(canvas, new SkUiBadgePaint(bounds, radius, ToSk(Color ?? SkUiColors.BadgeBackground), ToSk(border),
            Math.Max(0, borderWidth), isDot, enabled));
        if (isDot)
            return;
        var style = Style(look);
        var layout = Layout(Text);
        var paint = SkUiTextResources.TextPaint;
        paint.Color = ToSk(TextColor ?? SkUiColors.BadgeForeground);
        var save = canvas.Save();
        canvas.Translate(bounds.Left, bounds.Top);
        layout.Draw(canvas, Text, style, default, bounds.Width, height, TextAlignment.Center, TextAlignment.Center, paint);
        canvas.RestoreToCount(save);
    }

    /// <summary>The badge's size: a dot's diameter, or the pill around the text (at least <c>MinHeight</c> tall and as wide as it is tall).</summary>
    private SKSize Measure(SkUiLook look)
    {
        if (Text!.Length == 0)
        {
            var dot = (float)(DotSize < 0 ? look.BadgeDotSize : DotSize);
            return new SKSize(dot, dot);
        }
        var style = Style(look);
        if (!string.Equals(_measuredText, Text, StringComparison.Ordinal) || _measuredStyle != style)
        {
            _textSize = Layout(Text).Measure(Text, style, default, double.PositiveInfinity);
            _measuredText = Text;
            _measuredStyle = style;
        }
        var padding = Padding == LookPadding ? look.BadgePadding : Padding;
        var minHeight = MinHeight < 0 ? look.BadgeMinHeight : MinHeight;
        var height = (float)Math.Max(minHeight, Math.Ceiling(_textSize.Height) + padding.VerticalThickness);
        var width = (float)Math.Max(height, Math.Ceiling(_textSize.Width) + padding.HorizontalThickness);
        return new SKSize(width, height);
    }

    /// <summary>The text layout, for <paramref name="text"/>: it keeps its lines by style and width, not by text, so a new text is broken again.</summary>
    private SkUiTextLayout Layout(string text)
    {
        var layout = _layout ??= new SkUiTextLayout();
        if (!string.Equals(_layoutText, text, StringComparison.Ordinal))
        {
            layout.Invalidate();
            _layoutText = text;
        }
        return layout;
    }

    private SkUiTextStyle Style(SkUiLook look)
    {
        var size = FontSize < 0 ? look.BadgeFontSize : FontSize;
        return new SkUiTextStyle(SkUiTypefaces.Resolve(FontFamily, FontAttributes), SkUiFontScaling.ScaleFontSize(size, FontAutoScalingEnabled),
            LineBreakMode.NoWrap, null, 1, -1, 0, SkUiTextDirection.Auto, SkUiTextRendering.Default, FontAttributes);
    }

    /// <summary>The look, the fonts or the system text size changed: measure again.</summary>
    public void Invalidate()
    {
        _measuredText = _layoutText = null;
        _layout?.Invalidate();
    }

    /// <summary>The host's pictures are gone: disposes the text layout's native objects (made again when it draws).</summary>
    public void Release()
    {
        _measuredText = _layoutText = null;
        _layout?.Release();
    }

    /// <summary>
    /// Where an image of <paramref name="image"/> size is drawn in <paramref name="area"/> with <paramref name="aspect"/>, cut to
    /// the area (a badge's <see cref="SkUiBadgeAnchor.Image"/>); <c>null</c> without an image.
    /// </summary>
    internal static Rect? FitImage(Rect area, Size image, Aspect aspect)
    {
        if (image.Width <= 0 || image.Height <= 0 || area.Width <= 0 || area.Height <= 0)
            return null;
        var drawn = SkUiChrome.ComputeImageDestination((float)area.Width, (float)area.Height, (float)image.Width, (float)image.Height, aspect);
        var fitted = new Rect(area.X + drawn.Left, area.Y + drawn.Top, drawn.Width, drawn.Height).Intersect(area);
        return fitted.Width > 0 && fitted.Height > 0 ? fitted : null;
    }

    [ThreadStatic] private static List<SKRect>? _lines;

    /// <summary>
    /// The rectangle around the lines <paramref name="addLines"/> adds (a label's drawn text: a badge's
    /// <see cref="SkUiBadgeAnchor.Text"/>), or <c>null</c> without any.
    /// </summary>
    internal static Rect? TextBounds<T>(T owner, Action<T, List<SKRect>> addLines)
    {
        var lines = _lines ??= [];
        lines.Clear();
        addLines(owner, lines);
        if (lines.Count == 0)
            return null;
        var union = lines[0];
        for (var index = 1; index < lines.Count; index++)
            union.Union(lines[index]);
        lines.Clear();
        return new Rect(union.Left, union.Top, union.Width, union.Height);
    }

    private static SKColor ToSk(Color color) => SkUiToggleDrawing.ToSkColor(color);
}
