using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Core text node with fluent <c>Set*</c> apply path and <see cref="System.ComponentModel.INotifyPropertyChanged"/>.
/// No MAUI bindable properties or styling — suitable inside complex controls hosted by <see cref="SkUiCoreHost"/>.
/// Defaults come from <see cref="SkUiColorScheme"/> / <see cref="SkUiLook"/>.
/// The text properties of <see cref="SkUiLabel"/> (one shared engine): <see cref="LineBreakMode"/>, a custom
/// <see cref="LineBreaker"/>, <see cref="MaxLines"/>, <see cref="LineHeight"/>, <see cref="CharacterSpacing"/>,
/// <see cref="TextDecorations"/>, <see cref="TextTransform"/> and <see cref="FontAttributes"/>; and spans
/// (<see cref="SetSpans(IEnumerable{SkUiCoreSpan}?)"/>, MAUI's <c>FormattedText</c>) with their own styles and taps.
/// Optional rounded chrome (a badge, a chip): <see cref="FillColor"/> (or a <see cref="SkUiCoreNode.Background"/>, solid or
/// gradient, which replaces it), <see cref="CornerRadii"/> (<see cref="SetCornerRadius"/>
/// sets all four), <see cref="BorderColor"/> and <see cref="BorderWidth"/>, drawn unless a <see cref="SkUiCoreNode.PaintBackground"/>
/// painter replaces it. Text fits the label on request: <see cref="ShrinkToFit"/> (down to <see cref="MinimumFontScale"/>),
/// <see cref="AllowsTightening"/> and <see cref="GrowToFill"/> (up to <see cref="MaximumFontScale"/>).
/// </summary>
public class SkUiCoreLabel : SkUiCoreNode, ISkUiFontElement, ISkUiBorderElement, ISkUiPadded, ISkUiTextFitMember, ISkUiPartFocus, ISkUiLinkFocusOwner
{
    private string _text = string.Empty;
    private string _displayText = string.Empty; // _text after _textTransform
    private Color? _textColor; // null: DefaultTextColor, read when drawn
    private double _fontSize = double.NaN; // NaN: the look's (EffectiveFontSize)
    private bool _fontAutoScalingEnabled = true;
    private int _fontScaleVersion; // SkUiFontScaling.Version the rich text was built at
    private SkUiLook? _richTextLook; // the look the rich text was built with
    private int _richTextScheme; // and the color scheme version
    private SkUiColorScheme? _richTextSchemeInstance; // and the scheme (a subtree's own while it measures and draws)
    private string? _fontFamily;
    private FontAttributes _fontAttributes;
    private Thickness _padding;
    private TextAlignment _horizontal = TextAlignment.Start;
    private TextAlignment _vertical = TextAlignment.Start;
    private Microsoft.Maui.LineBreakMode _lineBreakMode = Microsoft.Maui.LineBreakMode.WordWrap;
    private SkUiTextLineBreaker? _lineBreaker;
    private int _maxLines = -1;
    private double _lineHeight = -1;
    private double _characterSpacing;
    private SkUiFontFeatures? _fontFeatures;
    private TextDecorations _textDecorations;
    private TextTransform _textTransform = TextTransform.Default;
    private List<SkUiInlineObject>? _inlineObjects; // what the spans last resolved show: they let go of what they drew when they leave, or when this label does
    private bool _shrinkToFit;
    private SkUiTextFitGroup? _fitGroup;
    private Size _fitSize;
    private double _minimumFontScale = SkUiTextFit.DefaultMinimumScale;
    private bool _growToFill;
    private double _maximumFontScale = SkUiTextFit.DefaultMaximumScale;
    private bool _allowsTightening;
    private readonly SkUiTextLayout _layout;
    private SkUiTextDirection _textDirection;
    private SkUiTextRendering _textRendering;
    private Color? _fillColor; // null: DefaultFillColor
    private SkUiChromeState _chrome;
    private SkUiCoreSpan[] _spans = [];
    private SkUiRichTextLayout? _richLayout;
    private SkUiRichText? _richText; // _spans resolved against the label's defaults; null: rebuild
    private SkUiSpanTapGestureRecognizer? _spanTap;
    private SkUiLabelLinks? _links; // the links screen readers were given, once a semantics tree was built
    private SkUiLinkFocus? _linkFocus; // keyboard focus on the links, once asked whether they take it
    private int _pressedSpan = -1; // the tappable span (or link run) a press holds; -1: none
    private SkUiCoreSpan? _pressedSpanObject; // that span: spans inserted or removed during the press move its index
    private TextType _textType;
    private IReadOnlyList<SkUiHtmlRun>? _htmlRuns; // _text parsed as HTML; null: parse again
    private EventHandler<SkUiLinkTappedEventArgs>? _linkTapped;

    /// <summary>Creates an empty word-wrapping label.</summary>
    public SkUiCoreLabel()
    {
        _layout = new SkUiTextLayout(this);
        _padding = DefaultPadding;
        _chrome.SetBorderWidth(DefaultBorderWidth);
    }

    /// <summary>Text inset used until <see cref="SetPadding"/> (none; buttons use the look's).</summary>
    protected virtual Thickness DefaultPadding => default;

    /// <summary>Border width used until <see cref="SetBorderWidth"/> (0; buttons use the look's).</summary>
    protected virtual double DefaultBorderWidth => 0;

    private bool _paddingExplicit;
    private bool _borderWidthExplicit;

    /// <summary>
    /// The look the unset padding and border width were taken from; <c>null</c> until the first measure, which takes them
    /// again: a derived node's <c>Default*</c> members may need its own constructor body.
    /// </summary>
    private SkUiLook? _lookDefaultsFrom;

    /// <inheritdoc />
    private protected override void ApplyLookDefaults()
    {
        var look = SkUiLook.Current;
        if (ReferenceEquals(look, _lookDefaultsFrom)) return;
        _lookDefaultsFrom = look;
        if (!_paddingExplicit)
            _padding = DefaultPadding;
        if (!_borderWidthExplicit)
            _chrome.SetBorderWidth(DefaultBorderWidth);
    }

    /// <inheritdoc />
    private protected override void ForgetLookDefaults()
    {
        _lookDefaultsFrom = null;
        _richText = null; // a look changed in place may have another default font size or family
    }

    /// <summary>Displayed text.</summary>
    public string Text
    {
        get => _text;
        set => SetText(value);
    }

    /// <summary>Foreground color.</summary>
    public Color TextColor
    {
        get => _textColor ?? DefaultTextColor;
        set => SetTextColor(value);
    }

    /// <summary>Font size in DIPs (default: the look's <see cref="SkUiLook.DefaultFontSize"/>).</summary>
    public double FontSize
    {
        get => EffectiveFontSize;
        set => SetFontSize(value);
    }

    /// <summary>
    /// Whether the text follows the system text size (<see cref="SkUiFontScaling"/>), as MAUI's <c>FontAutoScalingEnabled</c>:
    /// <see cref="FontSize"/> and span sizes are scaled when drawn. Default <c>true</c>.
    /// </summary>
    public bool FontAutoScalingEnabled
    {
        get => _fontAutoScalingEnabled;
        set => SetFontAutoScalingEnabled(value);
    }

    /// <summary>Font family (registry or system name).</summary>
    public string? FontFamily
    {
        get => _fontFamily;
        set => SetFontFamily(value);
    }

    /// <summary>Bold and italic flags.</summary>
    public FontAttributes FontAttributes
    {
        get => _fontAttributes;
        set => SetFontAttributes(value);
    }

    /// <summary>The most lines drawn; -1 (default), 0 or less: no limit (see <see cref="SkUiLabel.MaxLines"/>).</summary>
    public int MaxLines
    {
        get => _maxLines;
        set => SetMaxLines(value);
    }

    /// <summary>Multiplier of the font's line spacing; -1 (default), 0 or less: the font's (see <see cref="SkUiLabel.LineHeight"/>).</summary>
    public double LineHeight
    {
        get => _lineHeight;
        set => SetLineHeight(value);
    }

    /// <summary>DIPs added after each character (negative: tighter).</summary>
    public double CharacterSpacing
    {
        get => _characterSpacing;
        set => SetCharacterSpacing(value);
    }

    /// <summary>OpenType features the text is shaped with (<c>[SkUiFontFeature.TabularFigures]</c>); <c>null</c>: the font's defaults (see <see cref="SkUiLabel.FontFeatures"/>).</summary>
    public SkUiFontFeatures? FontFeatures
    {
        get => _fontFeatures;
        set => SetFontFeatures(value);
    }

    /// <summary>Underline and / or strikethrough, in the text color.</summary>
    public TextDecorations TextDecorations
    {
        get => _textDecorations;
        set => SetTextDecorations(value);
    }

    /// <summary>Displays <see cref="Text"/> in upper or lower case (invariant culture); <see cref="Text"/> keeps its value.</summary>
    public TextTransform TextTransform
    {
        get => _textTransform;
        set => SetTextTransform(value);
    }

    /// <summary>
    /// Makes text that does not fit the label smaller, down to <see cref="MinimumFontScale"/> (see
    /// <see cref="SkUiLabel.ShrinkToFit"/>). Default <c>false</c>.
    /// </summary>
    public bool ShrinkToFit
    {
        get => _shrinkToFit;
        set => SetShrinkToFit(value);
    }

    /// <summary>
    /// The group whose members draw their shrunk text at one size: the smallest any of them shrinks to (null, default: the
    /// label fits alone). Only a label that shrinks (<see cref="ShrinkToFit"/>) counts and follows; see <see cref="SkUiTextFitGroup"/>.
    /// </summary>
    public SkUiTextFitGroup? FitGroup
    {
        get => _fitGroup;
        set => SetFitGroup(value);
    }

    /// <summary>The smallest scale <see cref="ShrinkToFit"/> shrinks the text to, more than 0 and at most 1 (default 0.5).</summary>
    public double MinimumFontScale
    {
        get => _minimumFontScale;
        set => SetMinimumFontScale(value);
    }

    /// <summary>
    /// Makes the text larger, up to <see cref="MaximumFontScale"/>, as large as still fits the label (see
    /// <see cref="SkUiLabel.GrowToFill"/>). Default <c>false</c>.
    /// </summary>
    public bool GrowToFill
    {
        get => _growToFill;
        set => SetGrowToFill(value);
    }

    /// <summary>The largest scale <see cref="GrowToFill"/> grows the text to, finite and at least 1 (default 2).</summary>
    public double MaximumFontScale
    {
        get => _maximumFontScale;
        set => SetMaximumFontScale(value);
    }

    /// <summary>
    /// Takes up to 0.05 em from the space after each character before text that does not fit is truncated or shrunk (see
    /// <see cref="SkUiLabel.AllowsTightening"/>). Default <c>false</c>.
    /// </summary>
    public bool AllowsTightening
    {
        get => _allowsTightening;
        set => SetAllowsTightening(value);
    }

    /// <summary>Background fill of the rounded chrome (transparent by default); a set <see cref="SkUiCoreNode.Background"/> replaces it.</summary>
    public Color FillColor
    {
        get => _fillColor ?? DefaultFillColor;
        set => SetFillColor(value);
    }

    /// <summary>Border color (drawn inside the bounds; <see cref="Padding"/> is not adjusted).</summary>
    public Color BorderColor
    {
        get => _chrome.HasExplicitBorderColor ? _chrome.BorderColor : DefaultBorderColor;
        set => SetBorderColor(value);
    }

    /// <summary>Border width in DIPs.</summary>
    public double BorderWidth
    {
        get => _chrome.BorderWidth;
        set => SetBorderWidth(value);
    }

    /// <summary>
    /// Per-corner radii in DIPs of the fill and border; text is clipped to them. Radii larger than the label allows are
    /// scaled down, so a large uniform radius gives a pill. When unset, <see cref="DefaultCornerRadius"/> on every
    /// corner (resolved at paint time, so buttons follow look swaps).
    /// </summary>
    public Microsoft.Maui.CornerRadius CornerRadii
    {
        get => EffectiveCornerRadii;
        set => SetCornerRadii(value);
    }

    /// <summary>Uniform corner radius used until the radii are set (0; buttons use the look's).</summary>
    protected virtual double DefaultCornerRadius => 0;

    /// <summary>The text color drawn until one is set: the color scheme's foreground (buttons: its button text color).</summary>
    protected virtual Color DefaultTextColor => SkUiColors.DefaultForeground;

    /// <summary>The border color drawn until one is set (labels: none; buttons: the color scheme's).</summary>
    protected virtual Color DefaultBorderColor => Colors.Transparent;

    /// <summary>The fill until one is set (labels: none; buttons: the color scheme's).</summary>
    private protected virtual Color DefaultFillColor => Colors.Transparent;

    /// <summary>The chrome with the default border color of now (a color scheme token), for drawing it.</summary>
    private ref SkUiChromeState DrawnChrome
    {
        get
        {
            if (!_chrome.HasExplicitBorderColor)
                _chrome.SetDefaultBorderColor(DefaultBorderColor);
            return ref _chrome;
        }
    }

    /// <inheritdoc />
    internal override Microsoft.Maui.CornerRadius PressEffectCornerRadii => EffectiveCornerRadii;

    private Microsoft.Maui.CornerRadius EffectiveCornerRadii => _chrome.ResolveRadii(DefaultCornerRadius);

    /// <summary>
    /// Text inset in DIPs. In a right-to-left layout a label's left and right swap sides, as on MAUI's labels; a button's stay where
    /// they are, as on MAUI's buttons.
    /// </summary>
    public Thickness Padding
    {
        get => _padding;
        set => SetPadding(value);
    }

    /// <summary>Horizontal text alignment within the arranged slot.</summary>
    public TextAlignment HorizontalTextAlignment
    {
        get => _horizontal;
        set => SetHorizontalTextAlignment(value);
    }

    /// <summary>Vertical text alignment within the arranged slot.</summary>
    public TextAlignment VerticalTextAlignment
    {
        get => _vertical;
        set => SetVerticalTextAlignment(value);
    }

    /// <summary>Wrapping / truncation (default <see cref="Microsoft.Maui.LineBreakMode.WordWrap"/>); a custom <see cref="LineBreaker"/> replaces it and can still apply it.</summary>
    public Microsoft.Maui.LineBreakMode LineBreakMode
    {
        get => _lineBreakMode;
        set => SetLineBreakMode(value);
    }

    /// <summary>
    /// Custom line breaking that replaces <see cref="LineBreakMode"/> (see <see cref="SkUiLabel.LineBreaker"/>);
    /// <c>null</c> (default): <see cref="LineBreakMode"/>. Call <see cref="InvalidateTextLayout"/> when its own inputs change.
    /// </summary>
    public SkUiTextLineBreaker? LineBreaker
    {
        get => _lineBreaker;
        set => SetLineBreaker(value);
    }

    /// <summary>
    /// Paragraph direction. <see cref="SkUiTextDirection.Auto"/> (default) uses the first strong character;
    /// Start / End alignment follows the resolved direction.
    /// </summary>
    public SkUiTextDirection TextDirection
    {
        get => _textDirection;
        set => SetTextDirection(value);
    }

    /// <summary>Explicit <see cref="TextDirection"/>, else the inherited layout direction (<see cref="SkUiCoreNode.FlowDirection"/>).</summary>
    private SkUiTextDirection EffectiveTextDirection =>
        _textDirection != SkUiTextDirection.Auto ? _textDirection : InheritedDirection();

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged() => InvalidateText();

    /// <summary>
    /// Text rendering mode (<see cref="SkUiTextRendering.Default"/> → <see cref="SkUiTextOptions.DefaultRendering"/>).
    /// Use <see cref="SkUiTextRendering.Simple"/> for dense plain text / numbers where shaping is never needed.
    /// </summary>
    public SkUiTextRendering TextRendering
    {
        get => _textRendering;
        set => SetTextRendering(value);
    }

    /// <summary>Sets <see cref="TextRendering"/>.</summary>
    public SkUiCoreLabel SetTextRendering(SkUiTextRendering value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _textRendering, value, nameof(TextRendering))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="TextDirection"/>.</summary>
    public SkUiCoreLabel SetTextDirection(SkUiTextDirection value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _textDirection, value, nameof(TextDirection))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets text and invalidates measure. Clears <see cref="Spans"/> (text replaces formatted text, as on MAUI's Label).</summary>
    public SkUiCoreLabel SetText(string? value)
    {
        value ??= string.Empty;
        ClearSpans();
        if (!SetProperty(ref _text, value, nameof(Text))) return this;
        _htmlRuns = null;
        if (IsHtml)
        {
            _spanTap?.Cancel(); // new runs: a held link's index may name another run
            InvalidateText();
        }
        UpdateDisplayText();
        return this;
    }

    /// <summary>
    /// How <see cref="Text"/> is read: <see cref="Microsoft.Maui.TextType.Html"/> draws it as HTML (see
    /// <see cref="SkUiHtml"/> and <see cref="SkUiLabel.TextType"/>); links raise <see cref="LinkTapped"/>. Spans still win
    /// when set.
    /// </summary>
    public TextType TextType
    {
        get => _textType;
        set => SetTextType(value);
    }

    /// <summary>Sets <see cref="TextType"/>.</summary>
    public SkUiCoreLabel SetTextType(TextType value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _textType, value, nameof(TextType))) return this;
        _htmlRuns = null;
        _spanTap?.Cancel();
        InvalidateText();
        return this;
    }

    /// <summary>A link (<c>&lt;a href&gt;</c>) of HTML text was tapped; nothing opens by itself.</summary>
    public event EventHandler<SkUiLinkTappedEventArgs>? LinkTapped { add => _linkTapped += value; remove => _linkTapped -= value; }

    /// <summary>The <c>href</c> of the HTML link drawn at <paramref name="point"/> (label coordinates), or <c>null</c>.</summary>
    public string? LinkAt(Point point) =>
        IsHtml && SpanIndexAt(point) is var index and >= 0 && index < HtmlRuns.Count ? HtmlRuns[index].Style.Href : null;

    private bool IsHtml => _spans.Length == 0 && _textType == TextType.Html;

    /// <summary>Whether the text is drawn by the formatted-text engine (spans or HTML).</summary>
    private bool UsesRichText => _spans.Length > 0 || _textType == TextType.Html;

    private IReadOnlyList<SkUiHtmlRun> HtmlRuns => _htmlRuns ??= SkUiHtml.Parse(_text);

    /// <summary>
    /// The spans drawn instead of <see cref="Text"/> (MAUI's <c>FormattedText</c>), wrapped and aligned as one paragraph;
    /// empty: <see cref="Text"/>. Each span's unset values are the label's. The label's <see cref="LineBreakMode"/>,
    /// <see cref="MaxLines"/>, alignment and padding apply; <see cref="LineBreaker"/> and <see cref="TextRendering"/> do not
    /// (spans are always shaped).
    /// </summary>
    public IReadOnlyList<SkUiCoreSpan> Spans => _spans;

    /// <summary>
    /// Shows <paramref name="spans"/> instead of <see cref="Text"/>, which is cleared (as on MAUI's Label); <c>null</c> or
    /// none: back to <see cref="Text"/>. A span belongs to one label at a time.
    /// </summary>
    /// <exception cref="InvalidOperationException">A span is shown by another label, or appears twice.</exception>
    public SkUiCoreLabel SetSpans(params IEnumerable<SkUiCoreSpan>? spans)
    {
        var next = spans?.ToArray() ?? [];
        for (var index = 0; index < next.Length; index++)
        {
            var span = next[index] ?? throw new ArgumentNullException(nameof(spans), "Spans cannot be null.");
            if ((span.Owner is { } owner && !ReferenceEquals(owner, this)) || Array.IndexOf(next, span, 0, index) >= 0)
                throw new InvalidOperationException("A span can be shown by one label at a time, once.");
        }
        foreach (var span in _spans)
            span.Owner = null;
        foreach (var span in next)
            span.Owner = this;
        _spans = next;
        if (next.Length > 0 && SetProperty(ref _text, string.Empty, nameof(Text)))
            _displayText = string.Empty;
        if (next.Length == 0)
            ReleaseInlineObjects();
        _spanTap?.Cancel();
        OnPropertyChanged(nameof(Spans));
        InvalidateText();
        return this;
    }

    /// <summary>Appends <paramref name="span"/> to <see cref="Spans"/> (see <see cref="SetSpans(IEnumerable{SkUiCoreSpan}?)"/>).</summary>
    public SkUiCoreLabel AddSpan(SkUiCoreSpan span)
    {
        ArgumentNullException.ThrowIfNull(span);
        return SetSpans([.. _spans, span]);
    }

    /// <summary>The spans are gone for good. Plain text builds no rich text, so nothing else would let their objects go, and the rich layout's lines still hold them.</summary>
    private void ReleaseInlineObjects()
    {
        if (_inlineObjects is null) return;
        SkUiInlineObject.Replace(ref _inlineObjects, null);
        _richLayout?.Release();
        _richLayout = null;
    }

    private void ClearSpans()
    {
        if (_spans.Length > 0) SetSpans(null);
    }

    /// <summary>A span changed: lay out again, or only repaint for colors, backgrounds and decorations.</summary>
    internal void OnSpanChanged(bool layout)
    {
        _richText = null;
        _linkFocus?.MarkStale();
        if (layout) InvalidateText(); else InvalidatePaint();
    }

    /// <summary>The spans with the label's defaults applied, rebuilt when the system text size changed since.</summary>
    private SkUiRichText RichText
    {
        get
        {
            var version = SkUiFontScaling.Version;
            var scheme = SkUiColorScheme.Version; // spans without a color, and links, take the scheme's
            var look = SkUiLook.Current; // the spans take its font size and family: the subtree's while it measures and draws
            var colors = SkUiColorScheme.Current;
            if (_richText is null || _fontScaleVersion != version || _richTextScheme != scheme || !ReferenceEquals(_richTextLook, look)
                || !ReferenceEquals(_richTextSchemeInstance, colors))
            {
                _richTextSchemeInstance = colors;
                _fontScaleVersion = version;
                _richTextLook = look;
                _richTextScheme = scheme;
                _richText = BuildRichText();
            }
            return _richText;
        }
    }

    /// <summary>The font size text is laid out with: the one set, or the look's (the subtree's own look included).</summary>
    private double EffectiveFontSize => SkUiLook.FontSizeOrDefault(_fontSize);

    /// <summary>A font size as drawn: scaled by the system text size when <see cref="FontAutoScalingEnabled"/>.</summary>
    private double ScaledFontSize(double size) => SkUiFontScaling.ScaleFontSize(size, _fontAutoScalingEnabled);

    private SkUiRichTextLayout RichLayout => _richLayout ??= new SkUiRichTextLayout();

    private SkUiRichText BuildRichText()
    {
        List<SkUiInlineObject>? inlineObjects = null;
        foreach (var span in _spans)
            if (!IsHtml && span.InlineObject is { } inlineObject)
                (inlineObjects ??= []).Add(inlineObject);
        SkUiInlineObject.Replace(ref _inlineObjects, inlineObjects);
        if (IsHtml)
            return SkUiHtml.ToRichText(HtmlRuns, _fontFamily, EffectiveFontSize, _fontAttributes, _characterSpacing, _lineHeight, TextColor, _textDecorations,
                _fontAutoScalingEnabled);
        if (_spans.Length == 0) return SkUiRichText.Empty;
        var builder = new SkUiRichText.Builder();
        foreach (var span in _spans)
        {
            var attributes = span.FontAttributes ?? _fontAttributes;
            var transform = span.TextTransform != TextTransform.Default ? span.TextTransform : _textTransform;
            var size = SkUiFontScaling.ScaleFontSize(span.FontSize ?? EffectiveFontSize, span.FontAutoScalingEnabled ?? _fontAutoScalingEnabled);
            builder.Add(span.InlineObject is null ? SkUiTextTransform.Apply(span.Text, transform) : SkUiInlineObject.ReplacementText,
                new SkUiTextSpanStyle(SkUiTypefaces.Resolve(span.FontFamily ?? _fontFamily, attributes), size, attributes,
                    span.CharacterSpacing ?? _characterSpacing, span.LineHeight ?? _lineHeight, span.BaselineShift * size, span.InlineObject,
                    span.FontFeatures),
                new SkUiTextSpanPaint(ToSkColor(span.TextColor ?? TextColor), span.BackgroundColor is { } background ? ToSkColor(background) : default,
                    span.TextDecorations ?? _textDecorations));
        }
        return builder.Build();
    }

    /// <summary>The text screen readers read: an inline object reads as its span's text.</summary>
    private string AccessibleRichText
    {
        get
        {
            foreach (var span in _spans)
                if (span.InlineObject is not null)
                    return string.Concat(_spans.Select(AccessibleText));
            return RichText.Text;
        }
    }

    /// <summary>What <paramref name="span"/> is read as in the label's text: as drawn, an inline object as its text.</summary>
    private string AccessibleText(SkUiCoreSpan span) => span.InlineObject is not null
        ? span.Text
        : SkUiTextTransform.Apply(span.Text, span.TextTransform != TextTransform.Default ? span.TextTransform : _textTransform);

    /// <summary>The span drawn at <paramref name="point"/> (label coordinates), or <c>null</c> (beside the text, or no spans).</summary>
    public SkUiCoreSpan? SpanAt(Point point) =>
        _spans.Length > 0 && SpanIndexAt(point) is var index and >= 0 && index < _spans.Length ? _spans[index] : null;

    private int SpanIndexAt(Point point)
    {
        // Taps arrive outside measuring and drawing: hit-test the text as laid out, under the subtree's look.
        using var lookScope = SkUiLookScope.Enter(this);
        return RichLayout.HitTest(RichText, TextStyle, TextInset, Frame.Width, Frame.Height, _horizontal, _vertical, point, GroupScale);
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        if (_spans.Length > 0 ? Array.Exists(_spans, span => span.IsTappable) : IsHtml && SkUiHtml.HasLinks(HtmlRuns))
            recognizers.Add(_spanTap ??= new SkUiSpanTapGestureRecognizer
            {
                TappableSpanAt = TappableSpanAt,
                PressedHandler = (pressed, _) => SetPressedSpan(pressed ? _spanTap?.PressedSpan ?? -1 : -1),
                TapHandler = args =>
                {
                    if (_spanTap?.TappedSpan(args) is >= 0 and var index)
                        RaiseSpanTap(index, args);
                }
            });
        base.CollectGestureRecognizers(recognizers);
    }

    /// <summary>The span or HTML link at <paramref name="index"/> was tapped, or activated by a screen reader. Returns whether it is one.</summary>
    private bool RaiseSpanTap(int index, SkUiTappedEventArgs args)
    {
        if (_spans.Length > 0)
        {
            if (index >= _spans.Length || !_spans[index].IsTappable)
                return false;
            _spans[index].RaiseTapped(args);
            return true;
        }
        if (index >= HtmlRuns.Count || HtmlRuns[index].Style.Href is not { } href)
            return false;
        _linkTapped?.Invoke(this, new SkUiLinkTappedEventArgs(href, args.Position));
        return true;
    }

    private bool ActivateSpan(int index, Point position) => RaiseSpanTap(index, new SkUiTappedEventArgs(position));

    /// <summary>Reads the links from the text as it is now, for screen readers. Returns whether there are any.</summary>
    [MemberNotNullWhen(true, nameof(_links))]
    private bool UpdateLinks()
    {
        if (!ReportsLinks || (_spans.Length > 0 ? !Array.Exists(_spans, static span => span.IsTappable) : !IsHtml || !SkUiHtml.HasLinks(HtmlRuns)))
        {
            _links = null;
            return false;
        }
        _links ??= new SkUiLabelLinks(OnSpanSemanticsChanged);
        _links.Begin();
        if (_spans.Length > 0)
        {
            for (var index = 0; index < _spans.Length; index++)
                if (_spans[index] is { IsTappable: true } span)
                    _links.Add(index, span.LinkTarget, span, span.SemanticDescription ?? AccessibleText(span));
        }
        else
            for (var index = 0; index < HtmlRuns.Count; index++)
                if (HtmlRuns[index] is { Style.Href: { } href } run)
                    _links.Add(index, href, null, run.Text);
        return true;
    }

    /// <summary>A span became a link or stopped being one, or is another link now: nothing is drawn differently, but screen readers have it as an element.</summary>
    internal void OnSpanSemanticsChanged()
    {
        InvalidateSemantics();
        _linkFocus?.MarkStale();
    }

    /// <summary>A press on a tappable span started or ended: when that changes the highlight, only the label's content is recorded again.</summary>
    private void SetPressedSpan(int index)
    {
        var drawn = PressedSpan;
        _pressedSpan = index;
        _pressedSpanObject = index >= 0 && index < _spans.Length ? _spans[index] : null;
        if (PressedSpan != drawn)
            InvalidatePaint();
        // The pressed link is where Tab goes on from.
        if (index >= 0 && ReportsLinks && HasLinks)
        {
            var moved = LinkFocus.OnPressed(index);
            SkUiSemantics.RootOf(this)?.FocusManagerIfCreated?.OnPartPressed(this, moved);
        }
    }

    /// <summary>
    /// The span drawn highlighted, or -1: the held span where it is now (spans may have changed during the press), unless its
    /// <see cref="SkUiCoreSpan.ShowsPressEffect"/> is off.
    /// </summary>
    internal int PressedSpan
    {
        get
        {
            if (_pressedSpan < 0 || _spans.Length == 0)
                return _pressedSpan;
            return _pressedSpanObject is { ShowsPressEffect: true } span ? Array.IndexOf(_spans, span) : -1;
        }
    }

    /// <summary>The spans drawn highlighted: the pressed link's (two spans with one target are one link) up to one that shows no press, or the pressed span alone.</summary>
    private (int First, int Count) PressedSpans => PressedSpan is >= 0 and var span
        ? SkUiLabelLinks.PressedSpans(UpdateLinks() ? _links : null, span,
            index => _spans.Length == 0 || (index < _spans.Length && _spans[index].ShowsPressEffect))
        : default;

    private int TappableSpanAt(Point point)
    {
        if (!UsesRichText || SpanIndexAt(point) is not (>= 0 and var index)) return -1;
        if (_spans.Length > 0)
            return index < _spans.Length && _spans[index].IsTappable ? index : -1;
        return index < HtmlRuns.Count && HtmlRuns[index].Style.Href is not null ? index : -1;
    }

    /// <summary>Sets bold and italic flags.</summary>
    public SkUiCoreLabel SetFontAttributes(FontAttributes value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        if (!SetProperty(ref _fontAttributes, value, nameof(FontAttributes))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets the maximum number of lines (-1, 0 or less: no limit).</summary>
    public SkUiCoreLabel SetMaxLines(int value)
    {
        if (!SetProperty(ref _maxLines, value, nameof(MaxLines))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets the line height multiplier (-1, 0 or less: the font's).</summary>
    public SkUiCoreLabel SetLineHeight(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        if (!SetProperty(ref _lineHeight, value, nameof(LineHeight))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets the spacing between characters in DIPs.</summary>
    public SkUiCoreLabel SetCharacterSpacing(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        if (!SetProperty(ref _characterSpacing, value, nameof(CharacterSpacing))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="FontFeatures"/>.</summary>
    public SkUiCoreLabel SetFontFeatures(SkUiFontFeatures? value)
    {
        var shaped = SkUiFontFeatures.OrNull(_fontFeatures);
        if (!SetProperty(ref _fontFeatures, value, nameof(FontFeatures))) return this;
        if (Equals(SkUiFontFeatures.OrNull(value), shaped)) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets underline / strikethrough.</summary>
    public SkUiCoreLabel SetTextDecorations(TextDecorations value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        if (!SetProperty(ref _textDecorations, value, nameof(TextDecorations))) return this;
        _richText = null;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets the case transform of the displayed text.</summary>
    public SkUiCoreLabel SetTextTransform(TextTransform value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _textTransform, value, nameof(TextTransform))) return this;
        if (UsesRichText) InvalidateText(); // spans inherit it; the (empty) plain text would not change
        UpdateDisplayText();
        return this;
    }

    /// <summary>Sets <see cref="FitGroup"/>.</summary>
    public SkUiCoreLabel SetFitGroup(SkUiTextFitGroup? value)
    {
        var old = _fitGroup;
        if (!SetProperty(ref _fitGroup, value, nameof(FitGroup))) return this;
        old?.Remove(this);
        value?.Add(this);
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="ShrinkToFit"/>.</summary>
    public SkUiCoreLabel SetShrinkToFit(bool value)
    {
        if (!SetProperty(ref _shrinkToFit, value, nameof(ShrinkToFit))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="MinimumFontScale"/> (more than 0, at most 1).</summary>
    public SkUiCoreLabel SetMinimumFontScale(double value)
    {
        SkUiValidate.ThrowIfNotFraction(value, nameof(value));
        if (!SetProperty(ref _minimumFontScale, value, nameof(MinimumFontScale))) return this;
        if (_shrinkToFit) InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="GrowToFill"/>.</summary>
    public SkUiCoreLabel SetGrowToFill(bool value)
    {
        if (!SetProperty(ref _growToFill, value, nameof(GrowToFill))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="MaximumFontScale"/> (finite, at least 1).</summary>
    public SkUiCoreLabel SetMaximumFontScale(double value)
    {
        SkUiValidate.ThrowIfNotAtLeastOne(value, nameof(value));
        if (!SetProperty(ref _maximumFontScale, value, nameof(MaximumFontScale))) return this;
        if (_growToFill) InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="AllowsTightening"/>.</summary>
    public SkUiCoreLabel SetAllowsTightening(bool value)
    {
        if (!SetProperty(ref _allowsTightening, value, nameof(AllowsTightening))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets foreground color.</summary>
    public SkUiCoreLabel SetTextColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _textColor, value, nameof(TextColor))) return this;
        _richText = null;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets font size in DIPs.</summary>
    public SkUiCoreLabel SetFontSize(double value)
    {
        if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (!SetProperty(ref _fontSize, value, nameof(FontSize))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets <see cref="FontAutoScalingEnabled"/>.</summary>
    public SkUiCoreLabel SetFontAutoScalingEnabled(bool value)
    {
        if (!SetProperty(ref _fontAutoScalingEnabled, value, nameof(FontAutoScalingEnabled))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets font family (registry or system name).</summary>
    public SkUiCoreLabel SetFontFamily(string? value)
    {
        if (!SetProperty(ref _fontFamily, value, nameof(FontFamily))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Whether <see cref="FillColor"/> was set (a control's default, <see cref="DefaultFillColor"/>, is not).</summary>
    private protected bool IsFillColorSet => _fillColor is not null;

    /// <summary>Sets the chrome fill color.</summary>
    public SkUiCoreLabel SetFillColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _fillColor, value, nameof(FillColor))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets border color.</summary>
    public SkUiCoreLabel SetBorderColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_chrome.SetBorderColor(value)) return this;
        OnPropertyChanged(nameof(BorderColor));
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets border width in DIPs.</summary>
    public SkUiCoreLabel SetBorderWidth(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        _borderWidthExplicit = true;
        if (!_chrome.SetBorderWidth(value)) return this;
        OnPropertyChanged(nameof(BorderWidth));
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets the per-corner radii in DIPs (marks them as app-explicit so look swaps do not replace them).</summary>
    public SkUiCoreLabel SetCornerRadii(Microsoft.Maui.CornerRadius value)
    {
        // Also a change from the default radii to the same stored value: they are explicit from now on.
        if (!_chrome.SetRadii(value)) return this;
        OnPropertyChanged(nameof(CornerRadii));
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets all four <see cref="CornerRadii"/> to <paramref name="value"/> DIPs (app-explicit, like <see cref="SetCornerRadii"/>).</summary>
    public SkUiCoreLabel SetCornerRadius(double value)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(nameof(value), value, "The corner radius must be finite and non-negative.");
        return SetCornerRadii(new Microsoft.Maui.CornerRadius(value));
    }

    /// <summary>Draws the rounded fill (<paramref name="fill"/>) and border through <see cref="SkUiLook.DrawRoundedBox(SKCanvas, SKRect, Microsoft.Maui.CornerRadius, SKColor, SKColor, float)"/>.</summary>
    protected void PaintChrome(SKCanvas canvas, Color fill) =>
        DrawnChrome.Draw(canvas, (float)Frame.Width, (float)Frame.Height, EffectiveCornerRadii, ToSkColor(fill));

    /// <summary>
    /// Draws the rounded fill (a solid color or a gradient, <c>null</c>: none) and border through
    /// <see cref="SkUiLook.DrawRoundedBox(SKCanvas, SKRect, Microsoft.Maui.CornerRadius, Paint, SKColor, float)"/>.
    /// </summary>
    protected void PaintChrome(SKCanvas canvas, Paint? fill) =>
        DrawnChrome.Draw(canvas, (float)Frame.Width, (float)Frame.Height, EffectiveCornerRadii, fill);

    /// <summary>The chrome's fill: <see cref="SkUiCoreNode.Background"/>, else <see cref="FillColor"/> (<c>null</c> when transparent).</summary>
    private SkUiFill ChromeFill => Background is { } background ? SkUiFill.From(background) : SkUiFill.From(FillColor);

    /// <summary>The rounded chrome (fill and border), unless a <see cref="SkUiCoreNode.PaintBackground"/> painter replaces it.</summary>
    protected override void OnPaintBackground(SKCanvas canvas)
    {
        var fill = ChromeFill;
        if (fill.IsVisible || DrawnChrome.HasBorder)
            DrawnChrome.Draw(canvas, (float)Frame.Width, (float)Frame.Height, EffectiveCornerRadii, fill);
    }

    /// <inheritdoc />
    internal override SKPath? CreateShadowOutline(float width, float height) =>
        PaintBackground is null ? ChromeShadowOutline(width, height, EffectiveCornerRadii, ChromeFill.ToPaint()) : null;

    /// <summary>The shadow silhouette of the rounded chrome filled with <paramref name="fill"/> (<c>null</c> unless opaque).</summary>
    private protected SKPath? ChromeShadowOutline(float width, float height, Microsoft.Maui.CornerRadius radii, Paint? fill) =>
        DrawnChrome.ShadowOutline(width, height, radii, fill); // with the default border color of now

    /// <summary>Sets text inset in DIPs.</summary>
    public SkUiCoreLabel SetPadding(Thickness value)
    {
        _paddingExplicit = true;
        if (!SetProperty(ref _padding, value, nameof(Padding))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets horizontal text alignment within the arranged slot.</summary>
    public SkUiCoreLabel SetHorizontalTextAlignment(TextAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        var relayout = value == TextAlignment.Justify || _horizontal == TextAlignment.Justify;
        if (!SetProperty(ref _horizontal, value, nameof(HorizontalTextAlignment))) return this;
        // Justified lines are stretched by the layout (and measure as wide as the label); other alignments only paint.
        if (relayout) InvalidateText(); else InvalidatePaint();
        return this;
    }

    /// <summary>Sets vertical text alignment within the arranged slot.</summary>
    public SkUiCoreLabel SetVerticalTextAlignment(TextAlignment value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (!SetProperty(ref _vertical, value, nameof(VerticalTextAlignment))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets wrapping / truncation (same semantics as <see cref="SkUiLabel.LineBreakMode"/>).</summary>
    public SkUiCoreLabel SetLineBreakMode(Microsoft.Maui.LineBreakMode mode)
    {
        SkUiValidate.ThrowIfNotDefined(mode, nameof(mode));
        if (!SetProperty(ref _lineBreakMode, mode, nameof(LineBreakMode))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Sets the custom line breaker (<c>null</c>: <see cref="LineBreakMode"/>).</summary>
    public SkUiCoreLabel SetLineBreaker(SkUiTextLineBreaker? value)
    {
        if (!SetProperty(ref _lineBreaker, value, nameof(LineBreaker))) return this;
        InvalidateText();
        return this;
    }

    /// <summary>Breaks the text again at the next measure, e.g. when what a custom <see cref="LineBreaker"/> reads has changed.</summary>
    public void InvalidateTextLayout() => InvalidateText();

    private SkUiTextStyle TextStyle => new(SkUiTypefaces.Resolve(_fontFamily, _fontAttributes), ScaledFontSize(EffectiveFontSize), _lineBreakMode, _lineBreaker,
        _maxLines, _lineHeight, _characterSpacing, EffectiveTextDirection, _textRendering, _fontAttributes, _horizontal == TextAlignment.Justify,
        _shrinkToFit ? (float)_minimumFontScale : 1, _growToFill ? (float)_maximumFontScale : 1, _allowsTightening, Features: SkUiFontFeatures.OrNull(_fontFeatures));

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        if (!HasText && SkeletonPlaceholderLines is > 0 and var lines)
            return SkUiSkeletonScope.PlaceholderSize(lines, _layout.LineSpacing(TextStyle), EffectiveFontSize, ContentPadding, widthConstraint);
        return UsesRichText
            ? RichLayout.Measure(RichText, TextStyle, ContentPadding, widthConstraint, heightConstraint)
            : _layout.Measure(_displayText, TextStyle, ContentPadding, widthConstraint, heightConstraint);
    }

    /// <summary>Whether an empty label shows placeholder lines in a skeleton made from content (buttons: their shape is the bone).</summary>
    private protected virtual bool HasSkeletonPlaceholder => true;

    /// <summary>The placeholder lines while the label is a bone of a skeleton made from content (<see cref="SkUiCoreShimmer.SkeletonLinesProperty"/>), else 0.</summary>
    private int SkeletonPlaceholderLines => HasSkeletonPlaceholder && SkUiSkeletonScope.Resolve(this).Draw == SkUiSkeletonDraw.Bones
        ? GetValue(SkUiCoreShimmer.SkeletonLinesProperty)
        : 0;

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones)
    {
        // A label with a background is a chip: its shape. Otherwise a bar per line, or placeholder lines while empty.
        if (ChromeFill.IsVisible || DrawnChrome.HasBorder)
        {
            bones.AddShape(bones.Bounds, EffectiveCornerRadii);
            return;
        }
        if (!HasText)
        {
            bones.AddPlaceholderLines(SkeletonPlaceholderLines, _layout.LineSpacing(TextStyle), TextInset, _horizontal, _vertical, IsRightToLeft);
            return;
        }
        var lines = SkUiSkeletonScope.LineScratch();
        AddTextLines(lines);
        bones.AddLines(lines);
    }

    /// <inheritdoc />
    internal override void OnSkeletonChanged()
    {
        base.OnSkeletonChanged();
        if (!HasText && HasSkeletonPlaceholder && HasValidMeasure)
            InvalidateMeasure(); // placeholder lines come or go (not measured yet: nothing to invalidate)
    }

    /// <summary>The text's size without padding when wrapped to <paramref name="widthConstraint"/> (buttons place an image beside it).</summary>
    private protected Size MeasureText(double widthConstraint) => UsesRichText
        ? RichLayout.Measure(RichText, TextStyle, default, widthConstraint)
        : _layout.Measure(_displayText, TextStyle, default, widthConstraint);

    /// <summary>Whether there is text to draw (plain, spans or HTML).</summary>
    private protected bool HasText => (UsesRichText ? RichText.Text : _displayText).Length > 0;

    /// <summary>The text's slot in the arranged label, as an inset from its edges: <see cref="ContentPadding"/> (buttons: beside their image).</summary>
    private protected virtual Thickness TextInset => ContentPadding;

    /// <summary>
    /// Room the control's own chrome takes inside the padding (a chip's check, badge and remove button), added to it for measuring and
    /// placing the text and image; none for labels and buttons.
    /// </summary>
    private protected virtual Thickness ChromeInset => default;

    /// <summary>
    /// Whether the left and right <see cref="Padding"/> swap sides in a right-to-left layout (its left is then on the right), as on
    /// MAUI's labels; buttons keep it on the physical sides, as MAUI's do.
    /// </summary>
    private protected virtual bool MirrorsPadding => true;

    /// <summary>
    /// The padding on the physical sides (<see cref="MirrorsPadding"/>; by the layout's direction, not the text's) plus the
    /// <see cref="ChromeInset"/>: where the text and image go.
    /// </summary>
    private protected Thickness ContentPadding
    {
        get
        {
            var padding = _padding;
            // Exact: an even padding skips the walk up the tree for the direction.
            if (padding.Left != padding.Right && MirrorsPadding && IsRightToLeft)
                padding = new Thickness(padding.Right, padding.Top, padding.Left, padding.Bottom);
            var chrome = ChromeInset;
            return chrome == default ? padding
                : new Thickness(padding.Left + chrome.Left, padding.Top + chrome.Top, padding.Right + chrome.Right, padding.Bottom + chrome.Bottom);
        }
    }

    /// <summary>
    /// The text anchor is the rectangle around the drawn lines; content and image anchors (and the text anchor without text)
    /// sit inside the text's padding (the look's padding and the border for buttons).
    /// </summary>
    protected override Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)
    {
        if (anchor == SkUiBadgeAnchor.Bounds)
            return base.GetBadgeAnchor(anchor);
        if (anchor == SkUiBadgeAnchor.Text && HasText && SkUiBadgeState.TextBounds(this, static (label, lines) => label.AddTextLines(lines)) is { } text)
            return text;
        return SkUiView.Inside(new Rect(0, 0, Math.Max(0, Frame.Width), Math.Max(0, Frame.Height)), ContentPadding, rightToLeft: false);
    }

    /// <summary>Adds the box of each drawn line of the text, in local coordinates (skeleton bars, a badge's text anchor).</summary>
    private void AddTextLines(List<SKRect> lines)
    {
        if (UsesRichText)
            RichLayout.AddLineBoxes(lines, RichText, TextStyle, TextInset, Frame.Width, Frame.Height, _horizontal, _vertical, GroupScale);
        else
            _layout.AddLineBoxes(lines, _displayText, TextStyle, TextInset, Frame.Width, Frame.Height, _horizontal, _vertical, GroupScale);
    }

    /// <summary>Whether glyphs are clipped to the text's slot (<see cref="TextInset"/>), not only to the bounds: buttons keep text that does not fit out of their padding and image.</summary>
    private protected virtual bool ClipsTextToInset => false;

    /// <summary>Whether the links in the text are elements of their own for screen readers; a button is one element with its text.</summary>
    private protected virtual bool ReportsLinks => true;

    /// <summary>Whether <see cref="PaintIcon"/> draws something (a button's image).</summary>
    private protected virtual bool HasIcon => false;

    /// <summary>Draws content beside the text (a button's image), clipped with it to the rounded corners.</summary>
    private protected virtual void PaintIcon(SKCanvas canvas) { }

    /// <summary>The opacity the text and icon are drawn at (1: as set; a disabled text button: the look's <see cref="SkUiLook.DisabledButtonContentOpacity"/>).</summary>
    private protected virtual double ContentOpacity => 1;

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas)
    {
        var hasText = HasText;
        if (!hasText && !HasIcon) return;
        var layerCount = SkUiButtonFill.BeginContentOpacity(canvas, ContentOpacity);
        // Glyphs never bleed past the rounded corners.
        var saveCount = _chrome.ClipToRadii(canvas, (float)Frame.Width, (float)Frame.Height, EffectiveCornerRadii);
        try
        {
            PaintIcon(canvas);
            if (hasText)
            {
                if (ClipsTextToInset)
                {
                    var inset = TextInset;
                    canvas.Save();
                    canvas.ClipRect(new SKRect((float)inset.Left, (float)inset.Top, (float)(Frame.Width - inset.Right), (float)(Frame.Height - inset.Bottom)));
                    PaintText(canvas);
                    canvas.Restore();
                }
                else
                    PaintText(canvas);
            }
        }
        finally
        {
            SkUiChromeState.EndClip(canvas, saveCount);
            SkUiChromeState.EndClip(canvas, layerCount);
        }
    }

    private void PaintText(SKCanvas canvas)
    {
        var paint = SkUiTextResources.TextPaint;
        var inset = TextInset;
        if (UsesRichText)
        {
            RichLayout.Draw(canvas, RichText, TextStyle, inset, Frame.Width, Frame.Height, _horizontal, _vertical, paint, PressedSpans, GroupScale);
            return;
        }
        paint.Color = ToSkColor(TextColor);
        PaintPlainText(canvas, paint);
    }

    /// <summary>The scale <see cref="FitGroup"/> draws the text at (1: no group, or the label does not shrink).</summary>
    private float GroupScale => _fitGroup is { } group && _shrinkToFit ? group.ScaleFor(this) : 1;

    /// <inheritdoc />
    float ISkUiTextFitMember.OwnFitScale()
    {
        if (!_shrinkToFit || Frame.Width <= 0 || Frame.Height <= 0 || !HasText || !IsShownNow())
            return 1;
        var inset = TextInset;
        return Math.Min(1, UsesRichText
            ? RichLayout.FitScale(RichText, TextStyle, inset, Frame.Width, Frame.Height)
            : _layout.FitScale(_displayText, TextStyle, inset, Frame.Width, Frame.Height));
    }

    /// <inheritdoc />
    void ISkUiTextFitMember.GroupScaleChanged()
    {
        if (_shrinkToFit)
            InvalidatePaint();
    }

    private void PaintPlainText(SKCanvas canvas, SKPaint paint) =>
        _layout.Draw(canvas, _displayText, TextStyle, TextInset, Frame.Width, Frame.Height, _horizontal, _vertical, paint, _textDecorations, GroupScale);

    /// <summary>
    /// A plain <see cref="SkUiCoreLabel"/> (not a subclass, which may draw more) with plain text, no chrome fill, border or corner
    /// radii (which clip the glyphs), no background painter or decorations, drawn inside its frame at scale 1
    /// (<see cref="SkUiTextLayout.DrawsInside"/>), casts its shadow from its glyphs.
    /// </summary>
    internal override SKPicture? CreateTextShadow(Rendering.SkUiShadowStyle style, float width, float height) =>
        GetType() == typeof(SkUiCoreLabel) && !UsesRichText && HasText && PaintBackground is null && !ChromeFill.IsVisible && !DrawnChrome.HasBorder
        && !SkUiCornerRadii.HasAny(EffectiveCornerRadii) && _textDecorations == TextDecorations.None
        && _layout.DrawsInside(_displayText, TextStyle, TextInset, Frame.Width, Frame.Height, GroupScale)
            ? Rendering.SkUiShadowPainter.RecordGlyphs(style, width, height, this, static (canvas, paint, label) => label.PaintPlainText(canvas, paint))
            : null;

    /// <inheritdoc />
    internal override void ReleaseDrawingResources()
    {
        base.ReleaseDrawingResources();
        // Left its drawn parent or surface: it no longer counts in its group.
        _fitGroup?.MarkStale();
        _chrome.ReleaseClip();
        _layout.Release();
        _richLayout?.Release();
        SkUiInlineObject.Release(_inlineObjects);
    }

    private void UpdateDisplayText()
    {
        var display = SkUiTextTransform.Apply(_text, _textTransform);
        if (display == _displayText) return;
        _displayText = display;
        InvalidateText();
    }

    private void InvalidateText()
    {
        _layout.Invalidate();
        _richText = null;
        _richLayout?.Invalidate();
        InvalidateMeasure();
        // The group's scale is settled again before the next frame records (SkUiTextFitGroup.SettleStale).
        _fitGroup?.MarkStale();
        _linkFocus?.MarkStale();
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        base.ArrangeContent(size);
        _linkFocus?.MarkStale(); // another width may cut a link off, or bring one back
        // A new size changes the member's own fit: the group is settled before this frame records.
        if (_fitGroup is null || size == _fitSize) // exact: a change of the arranged size
            return;
        _fitSize = size;
        _fitGroup.MarkStale();
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Text;
        if (!UpdateLinks())
        {
            info.Text = UsesRichText ? AccessibleRichText : _displayText;
            return;
        }
        // The text as drawn, under the subtree's look.
        using var lookScope = SkUiLookScope.Enter(this);
        info.Text = _links.LabelText(AccessibleRichText);
        var boxes = new List<SKRect>();
        for (var index = 0; index < _links.Links.Count; index++)
        {
            var link = _links.Links[index];
            boxes.Clear();
            AddLinkBoxes(boxes, link);
            SkUiLabelLinks.AddPart(info, link, index, boxes);
        }
    }

    /// <summary>Adds the box of each line <paramref name="link"/> runs on, in local coordinates. Under the subtree's look.</summary>
    private void AddLinkBoxes(List<SKRect> boxes, in SkUiLabelLinks.Link link) =>
        RichLayout.AddSpanBoxes(boxes, link.Start, link.Count, RichText, TextStyle, TextInset, Frame.Width, Frame.Height, _horizontal, _vertical, GroupScale);

    /// <inheritdoc />
    internal override bool OnSemanticsPartAction(int part, SkUiSemanticsActions action)
    {
        // The text may have changed since the element was read: its id finds the link in the text as it is now, or none.
        if (action != SkUiSemanticsActions.Activate || !UpdateLinks() || _links.Find(part) is not { } link)
            return false;
        var boxes = new List<SKRect>();
        using (SkUiLookScope.Enter(this))
            AddLinkBoxes(boxes, link);
        return boxes.Count > 0 && ActivateSpan(link.Start, new Point(boxes[0].MidX, boxes[0].MidY));
    }

    // ── Keyboard focus on links ──

    private SkUiLinkFocus LinkFocus => _linkFocus ??= new SkUiLinkFocus(this);

    /// <summary>Whether the text has links (tappable spans, HTML links), drawn or not.</summary>
    private bool HasLinks => _spans.Length > 0 ? Array.Exists(_spans, static span => span.IsTappable) : IsHtml && SkUiHtml.HasLinks(HtmlRuns);

    /// <inheritdoc />
    /// <remarks>Also a label whose text has a link drawn: each link is a Tab stop (<see cref="ISkUiPartFocus"/>).</remarks>
    protected internal override bool TakesKeyboardFocus => base.TakesKeyboardFocus || (ReportsLinks && HasLinks && LinkFocus.HasLinkStops());

    /// <inheritdoc />
    /// <remarks>Not while a link has focus: its own ring is drawn around it.</remarks>
    protected internal override bool ShowsFocusRing => _linkFocus is not { FocusedId: not 0 };

    /// <inheritdoc />
    protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
    {
        base.OnKeyboardFocusChanged(focused, ringVisible);
        if (ReportsLinks && (focused || _linkFocus is not null))
            LinkFocus.OnKeyboardFocusChanged(focused, ringVisible);
    }

    /// <inheritdoc />
    private protected override bool DrawsPartFocusRing => _linkFocus?.DrawsRing == true;

    /// <inheritdoc />
    private protected override void DrawPartFocusRing(SKCanvas canvas)
    {
        using var lookScope = SkUiLookScope.Enter(this);
        _linkFocus?.DrawRing(canvas, new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height));
    }

    int ISkUiPartFocus.FocusedPart => _linkFocus?.FocusedId ?? 0;

    bool ISkUiPartFocus.TakesFocusItself => base.TakesKeyboardFocus;

    bool ISkUiPartFocus.MoveFocusedPart(bool forward) => ReportsLinks && LinkFocus.Move(forward);

    bool ISkUiPartFocus.CanMoveFocusedPart(bool forward) => ReportsLinks && LinkFocus.CanMove(forward);

    bool ISkUiPartFocus.FocusPart(int part) => ReportsLinks && LinkFocus.Focus(part);

    bool ISkUiPartFocus.FocusPartAt(Point point)
    {
        if (!ReportsLinks || !HasLinks || SkUiSemantics.RootOf(this) is not { } root || SkUiScrollController.GetContentBounds(root, this) is not { } bounds)
            return false;
        var span = TappableSpanAt(new Point(point.X - bounds.X, point.Y - bounds.Y));
        return span >= 0 && LinkFocus.LinkOf(span) is not 0 and var link && LinkFocus.Focus(link);
    }

    Rect? ISkUiPartFocus.FocusedPartBounds
    {
        get
        {
            using var lookScope = SkUiLookScope.Enter(this);
            return _linkFocus?.FocusedBounds();
        }
    }

    bool ISkUiPartFocus.SyncFocusedPart() => _linkFocus?.Sync() == true;

    void ISkUiTabEntry.OnTabEntered(bool forward)
    {
        if (ReportsLinks)
            LinkFocus.OnTabEntered(forward);
    }

    SkUiLabelLinks? ISkUiLinkFocusOwner.ReadLinks() => UpdateLinks() ? _links : null;

    void ISkUiLinkFocusOwner.AddLinkBoxes(List<SKRect> boxes, in SkUiLabelLinks.Link link)
    {
        using var lookScope = SkUiLookScope.Enter(this);
        AddLinkBoxes(boxes, link);
    }

    bool ISkUiLinkFocusOwner.TakesFocusItself => base.TakesKeyboardFocus;

    void ISkUiLinkFocusOwner.OnLinkFocusChanged()
    {
        SetFocusRingVisible(_linkFocus?.ShowsLabelRing == true);
        InvalidatePaint();
    }
}
