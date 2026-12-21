using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MauiSkiaUi.Core;

/// <summary>
/// A run of text with its own style in a <see cref="SkUiCoreLabel"/> (MAUI's <c>Span</c>, see
/// <see cref="SkUiCoreLabel.SetSpans(IEnumerable{SkUiCoreSpan}?)"/>). Unset values (<c>null</c>) are the label's; set ones
/// override them for this span. Changes redraw the label (colors, background, decorations) or lay it out again. A span
/// belongs to one label at a time.
/// </summary>
public sealed class SkUiCoreSpan : INotifyPropertyChanged
{
    private string _text;
    private Color? _textColor;
    private Color? _backgroundColor;
    private string? _fontFamily;
    private double? _fontSize;
    private FontAttributes? _fontAttributes;
    private bool? _fontAutoScalingEnabled;
    private double? _characterSpacing;
    private SkUiFontFeatures? _fontFeatures;
    private double? _lineHeight;
    private TextDecorations? _textDecorations;
    private TextTransform _textTransform = TextTransform.Default;
    private double _baselineShift;
    private SkUiInlineObject? _inlineObject;
    private EventHandler<SkUiTappedEventArgs>? _tapped;
    private bool _showsPressEffect = true;
    private string? _linkTarget;
    private string? _semanticDescription;

    /// <summary>Creates a span with <paramref name="text"/>.</summary>
    public SkUiCoreSpan(string? text = null) => _text = text ?? string.Empty;

    /// <summary>The label showing this span.</summary>
    public SkUiCoreLabel? Owner { get; internal set; }

    /// <summary>The span's text (it may contain newlines).</summary>
    public string Text { get => _text; set => SetText(value); }

    /// <summary>Glyph and decoration color; <c>null</c>: the label's <see cref="SkUiCoreLabel.TextColor"/>.</summary>
    public Color? TextColor { get => _textColor; set => SetTextColor(value); }

    /// <summary>Fill behind the span's glyphs (the font's ascent to descent); <c>null</c>: none.</summary>
    public Color? BackgroundColor { get => _backgroundColor; set => SetBackgroundColor(value); }

    /// <summary>Font family; <c>null</c>: the label's.</summary>
    public string? FontFamily { get => _fontFamily; set => SetFontFamily(value); }

    /// <summary>Font size in DIPs; <c>null</c>: the label's.</summary>
    public double? FontSize { get => _fontSize; set => SetFontSize(value); }

    /// <summary>Bold and italic; <c>null</c>: the label's.</summary>
    public FontAttributes? FontAttributes { get => _fontAttributes; set => SetFontAttributes(value); }

    /// <summary>
    /// Whether the span's size follows the system text size (MAUI's <c>Span.FontAutoScalingEnabled</c>); <c>null</c>: the
    /// label's <see cref="SkUiCoreLabel.FontAutoScalingEnabled"/>.
    /// </summary>
    public bool? FontAutoScalingEnabled { get => _fontAutoScalingEnabled; set => SetFontAutoScalingEnabled(value); }

    /// <summary>DIPs added after each character; <c>null</c>: the label's.</summary>
    public double? CharacterSpacing { get => _characterSpacing; set => SetCharacterSpacing(value); }

    /// <summary>
    /// The span's own OpenType features (see <see cref="SkUiCoreLabel.FontFeatures"/>); <c>null</c>: the label's. They replace the
    /// label's for the span; an empty list shapes it with the font's defaults.
    /// </summary>
    public SkUiFontFeatures? FontFeatures { get => _fontFeatures; set => SetFontFeatures(value); }

    /// <summary>
    /// Multiplier of the span's line spacing (a line is as tall as its tallest span); <c>null</c>: the label's
    /// <see cref="SkUiCoreLabel.LineHeight"/>.
    /// </summary>
    public double? LineHeight { get => _lineHeight; set => SetLineHeight(value); }

    /// <summary>Underline / strikethrough; <c>null</c>: the label's.</summary>
    public TextDecorations? TextDecorations { get => _textDecorations; set => SetTextDecorations(value); }

    /// <summary>Case transform of the span's text; <see cref="TextTransform.Default"/>: the label's.</summary>
    public TextTransform TextTransform { get => _textTransform; set => SetTextTransform(value); }

    /// <summary>
    /// How far the span sits above the line's baseline, as a fraction of its font size (a superscript: about 0.4; negative: below, a
    /// subscript: about -0.2). The line grows to hold it. Default 0.
    /// </summary>
    public double BaselineShift { get => _baselineShift; set => SetBaselineShift(value); }

    /// <summary>
    /// What the span draws in the line instead of its text: it wraps, aligns and takes taps as a word of its size.
    /// <see cref="Text"/> stays what screen readers read. <c>null</c>: the text.
    /// </summary>
    public SkUiInlineObject? InlineObject { get => _inlineObject; set => SetInlineObject(value); }

    /// <summary>
    /// Tap on the span's glyphs (the sender is the span; the position is in the label's coordinates). Handlers make
    /// the span tappable: a press on it takes the tap from the label and its ancestors, a press beside it does not.
    /// </summary>
    public event EventHandler<SkUiTappedEventArgs>? Tapped
    {
        add => SetTapped(_tapped + value);
        remove => SetTapped(_tapped - value);
    }

    private void SetTapped(EventHandler<SkUiTappedEventArgs>? value)
    {
        var wasTappable = IsTappable;
        _tapped = value;
        if (IsTappable != wasTappable)
            Owner?.OnSpanSemanticsChanged();
    }

    /// <summary>
    /// What the link this span is part of leads to (a URL). Screen readers get each tappable span as a link of its own; neighboring
    /// tappable spans with the same target (a link whose words have different styles) are one link, activated as its first span.
    /// Nothing opens by itself: <see cref="Tapped"/> handlers make the span tappable. <c>null</c> (default): a link of its own.
    /// </summary>
    public string? LinkTarget { get => _linkTarget; set => SetLinkTarget(value); }

    /// <summary>
    /// What screen readers read for the span as a link, instead of its <see cref="Text"/> (MAUI's
    /// <c>SemanticProperties.Description</c> on a span): an icon's meaning, where "here" leads. Only spans with <see cref="Tapped"/>
    /// handlers are links; the label's own text keeps <see cref="Text"/>. <c>null</c> (default): the text, or for an
    /// icon without one <see cref="LinkTarget"/>; a link with neither is no element.
    /// </summary>
    public string? SemanticDescription { get => _semanticDescription; set => SetSemanticDescription(value); }

    /// <summary>
    /// Whether the span shows the look's highlight (<see cref="SkUiLook.DrawSpanPressHighlight"/>: a rounded fill in a faint text
    /// color) while a finger or the mouse holds it, when it has <see cref="Tapped"/> handlers. Default <c>true</c>.
    /// </summary>
    public bool ShowsPressEffect { get => _showsPressEffect; set => SetShowsPressEffect(value); }

    /// <summary>Whether the span has <see cref="Tapped"/> handlers.</summary>
    internal bool IsTappable => _tapped is not null;

    internal void RaiseTapped(SkUiTappedEventArgs args) => _tapped?.Invoke(this, args);

    /// <summary>Sets <see cref="Text"/>.</summary>
    public SkUiCoreSpan SetText(string? value) => Set(ref _text, value ?? string.Empty, layout: true);

    /// <summary>Sets <see cref="ShowsPressEffect"/>.</summary>
    public SkUiCoreSpan SetShowsPressEffect(bool value) => Set(ref _showsPressEffect, value, layout: false);

    /// <summary>Sets <see cref="LinkTarget"/>.</summary>
    public SkUiCoreSpan SetLinkTarget(string? value) => SetSemantic(ref _linkTarget, value);

    /// <summary>Sets <see cref="SemanticDescription"/>.</summary>
    public SkUiCoreSpan SetSemanticDescription(string? value) => SetSemantic(ref _semanticDescription, value);

    /// <summary>Sets <see cref="TextColor"/>.</summary>
    public SkUiCoreSpan SetTextColor(Color? value) => Set(ref _textColor, value, layout: false);

    /// <summary>Sets <see cref="BackgroundColor"/>.</summary>
    public SkUiCoreSpan SetBackgroundColor(Color? value) => Set(ref _backgroundColor, value, layout: false);

    /// <summary>Sets <see cref="FontFamily"/>.</summary>
    public SkUiCoreSpan SetFontFamily(string? value) => Set(ref _fontFamily, value, layout: true);

    /// <summary>Sets <see cref="FontSize"/> (finite and positive, or <c>null</c>).</summary>
    public SkUiCoreSpan SetFontSize(double? value)
    {
        if (value is { } size && (!double.IsFinite(size) || size <= 0)) throw new ArgumentOutOfRangeException(nameof(value));
        return Set(ref _fontSize, value, layout: true);
    }

    /// <summary>Sets <see cref="FontAttributes"/>.</summary>
    public SkUiCoreSpan SetFontAttributes(FontAttributes? value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        return Set(ref _fontAttributes, value, layout: true);
    }

    /// <summary>Sets <see cref="FontAutoScalingEnabled"/>.</summary>
    public SkUiCoreSpan SetFontAutoScalingEnabled(bool? value) => Set(ref _fontAutoScalingEnabled, value, layout: true);

    /// <summary>Sets <see cref="CharacterSpacing"/> (finite, or <c>null</c>).</summary>
    public SkUiCoreSpan SetCharacterSpacing(double? value)
    {
        if (value is { } spacing) SkUiValidate.ThrowIfNotFinite(spacing, nameof(value));
        return Set(ref _characterSpacing, value, layout: true);
    }

    /// <summary>Sets <see cref="FontFeatures"/>.</summary>
    public SkUiCoreSpan SetFontFeatures(SkUiFontFeatures? value)
    {
        return Set(ref _fontFeatures, value, layout: true);
    }

    /// <summary>Sets <see cref="LineHeight"/> (finite, or <c>null</c>; 0 or less: the font's).</summary>
    public SkUiCoreSpan SetLineHeight(double? value)
    {
        if (value is { } height) SkUiValidate.ThrowIfNotFinite(height, nameof(value));
        return Set(ref _lineHeight, value, layout: true);
    }

    /// <summary>Sets <see cref="TextDecorations"/>.</summary>
    public SkUiCoreSpan SetTextDecorations(TextDecorations? value)
    {
        SkUiValidate.ThrowIfNotFlags(value, nameof(value));
        return Set(ref _textDecorations, value, layout: false);
    }

    /// <summary>Sets <see cref="TextTransform"/>.</summary>
    public SkUiCoreSpan SetTextTransform(TextTransform value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        return Set(ref _textTransform, value, layout: true);
    }

    /// <summary>Sets <see cref="BaselineShift"/> (finite).</summary>
    public SkUiCoreSpan SetBaselineShift(double value)
    {
        SkUiValidate.ThrowIfNotFinite(value, nameof(value));
        return Set(ref _baselineShift, value, layout: true);
    }

    /// <summary>Sets <see cref="InlineObject"/>.</summary>
    public SkUiCoreSpan SetInlineObject(SkUiInlineObject? value) => Set(ref _inlineObject, value, layout: true);

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    private SkUiCoreSpan Set<T>(ref T field, T value, bool layout, [CallerMemberName] string? setter = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return this;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(setter![3..])); // SetText → Text
        Owner?.OnSpanChanged(layout);
        return this;
    }

    /// <summary>Sets what only screen readers get: nothing is drawn again.</summary>
    private SkUiCoreSpan SetSemantic(ref string? field, string? value, [CallerMemberName] string? setter = null)
    {
        if (field == value) return this;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(setter![3..]));
        Owner?.OnSpanSemanticsChanged();
        return this;
    }
}
