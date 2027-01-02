using System.Diagnostics.CodeAnalysis;
using SkiaSharp;
using System.Windows.Input;

namespace MauiSkiaUi;

/// <summary>
/// Drawn text with wrapping, alignment, and MAUI-style bindable properties: MAUI Label's text properties
/// (<see cref="MaxLines"/>, <see cref="LineHeight"/>, <see cref="CharacterSpacing"/>, <see cref="TextDecorations"/>,
/// <see cref="TextTransform"/>), spans (<see cref="FormattedText"/>) with their own styles and tap recognizers, plus a
/// custom <see cref="LineBreaker"/> that can shorten text its own way. Optional
/// rounded chrome (a badge, a chip, a tag): <see cref="CornerRadii"/> (or the uniform <see cref="CornerRadius"/>),
/// <see cref="BorderColor"/> and <see cref="BorderWidth"/> shape the <see cref="VisualElement.Background"/> fill without
/// wrapping the label in a border. Text fits the label on request: <see cref="ShrinkToFit"/> makes text that does not
/// fit smaller (down to <see cref="MinimumFontScale"/>), <see cref="AllowsTightening"/> tightens it first and
/// <see cref="GrowToFill"/> makes it larger (up to <see cref="MaximumFontScale"/>) to fill the label.
/// </summary>
[ContentProperty(nameof(Text))]
public class SkUiLabel : SkUiView, ISkUiFontElement, ISkUiBorderElement, ISkUiPadded, ISkUiTextFitMember, ISkUiPartFocus, ISkUiLinkFocusOwner
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiLabel);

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
    private LineBreakMode _lineBreakMode = LineBreakMode.WordWrap;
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
    private TextAlignment _horizontalTextAlignment;
    private TextAlignment _verticalTextAlignment;
    private Thickness _padding;
    private readonly SkUiTextLayout _layout = new();
    private SkUiTextRendering _textRendering;
    private SkUiChromeState _chrome;
    private bool _syncingCornerRadius;
    private FormattedString? _formattedText;
    private SkUiRichTextLayout? _richLayout;
    private SkUiRichText? _richText; // _formattedText resolved against the label's defaults; null: rebuild
    private SkUiSpanTapGestureRecognizer? _spanTap;
    private SkUiLabelLinks? _links; // the links screen readers were given, once a semantics tree was built
    private SkUiLinkFocus? _linkFocus; // keyboard focus on the links, once asked whether they take it
    private int _pressedSpan = -1; // the tappable span (or link run) a press holds; -1: none
    private Span? _pressedSpanObject; // that span: spans inserted or removed during the press move its index
    private TextType _textType;
    private IReadOnlyList<SkUiHtmlRun>? _htmlRuns; // _text parsed as HTML; null: parse again
    private ICommand? _linkTappedCommand;

    /// <summary>Bindable text.</summary>
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), BindableDeclaringType, string.Empty, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextChanged((string?)value));
    /// <summary>Bindable foreground color.</summary>
    public static readonly BindableProperty TextColorProperty = BindableProperty.Create(nameof(TextColor), typeof(Color), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextColorChanged((Color?)value));
    /// <summary>Bindable font size in DIPs.</summary>
    public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(nameof(FontSize), typeof(double), BindableDeclaringType, 0d, defaultValueCreator: _ => SkUiLook.Current.DefaultFontSize, validateValue: SkUiValidate.FinitePositive, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFontSizeChanged((double)value));
    /// <summary>Bindable <see cref="FontAutoScalingEnabled"/>.</summary>
    public static readonly BindableProperty FontAutoScalingEnabledProperty = BindableProperty.Create(nameof(FontAutoScalingEnabled), typeof(bool), BindableDeclaringType, true, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFontAutoScalingEnabledChanged((bool)value));
    /// <summary>Bindable system font family name.</summary>
    public static readonly BindableProperty FontFamilyProperty = BindableProperty.Create(nameof(FontFamily), typeof(string), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFontFamilyChanged((string?)value));
    /// <summary>Bindable bold and italic attributes.</summary>
    public static readonly BindableProperty FontAttributesProperty = BindableProperty.Create(nameof(FontAttributes), typeof(FontAttributes), BindableDeclaringType, FontAttributes.None, validateValue: SkUiValidate.Flags<FontAttributes>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFontAttributesChanged((FontAttributes)value));
    /// <summary>Bindable wrapping or truncation mode.</summary>
    public static readonly BindableProperty LineBreakModeProperty = BindableProperty.Create(nameof(LineBreakMode), typeof(LineBreakMode), BindableDeclaringType, LineBreakMode.WordWrap, defaultValueCreator: view => ((SkUiLabel)view).DefaultLineBreakMode, validateValue: SkUiValidate.Defined<LineBreakMode>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnLineBreakModeChanged((LineBreakMode)value));
    /// <summary>Bindable horizontal text alignment.</summary>
    public static readonly BindableProperty HorizontalTextAlignmentProperty = BindableProperty.Create(nameof(HorizontalTextAlignment), typeof(TextAlignment), BindableDeclaringType, TextAlignment.Start, defaultValueCreator: view => ((SkUiLabel)view).DefaultTextAlignment, validateValue: SkUiValidate.Defined<TextAlignment>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnHorizontalTextAlignmentChanged((TextAlignment)value));
    /// <summary>Bindable vertical text alignment.</summary>
    public static readonly BindableProperty VerticalTextAlignmentProperty = BindableProperty.Create(nameof(VerticalTextAlignment), typeof(TextAlignment), BindableDeclaringType, TextAlignment.Start, defaultValueCreator: view => ((SkUiLabel)view).DefaultTextAlignment, validateValue: SkUiValidate.Defined<TextAlignment>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnVerticalTextAlignmentChanged((TextAlignment)value));
    /// <summary>
    /// Bindable text rendering mode: <see cref="SkUiTextRendering.Auto"/> (via <see cref="SkUiTextRendering.Default"/>) takes a
    /// fast path for plain Latin text and shapes everything else with HarfBuzz; <see cref="SkUiTextRendering.Simple"/> never
    /// shapes (fastest, for dense plain text / numbers); <see cref="SkUiTextRendering.Shaped"/> always shapes (kerning, ligatures).
    /// </summary>
    public static readonly BindableProperty TextRenderingProperty = BindableProperty.Create(nameof(TextRendering), typeof(SkUiTextRendering), BindableDeclaringType, SkUiTextRendering.Default,
        validateValue: SkUiValidate.Defined<SkUiTextRendering>,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextRenderingChanged((SkUiTextRendering)value));
    /// <summary>Bindable custom line breaker (<c>null</c>: <see cref="LineBreakMode"/>).</summary>
    public static readonly BindableProperty LineBreakerProperty = BindableProperty.Create(nameof(LineBreaker), typeof(SkUiTextLineBreaker), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnLineBreakerChanged((SkUiTextLineBreaker?)value));
    /// <summary>Bindable maximum number of lines (-1: no limit).</summary>
    public static readonly BindableProperty MaxLinesProperty = BindableProperty.Create(nameof(MaxLines), typeof(int), BindableDeclaringType, -1, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnMaxLinesChanged((int)value));
    /// <summary>Bindable line height multiplier (-1: the font's).</summary>
    public static readonly BindableProperty LineHeightProperty = BindableProperty.Create(nameof(LineHeight), typeof(double), BindableDeclaringType, -1d, validateValue: SkUiValidate.Finite, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnLineHeightChanged((double)value));
    /// <summary>Bindable <see cref="FontFeatures"/>.</summary>
    public static readonly BindableProperty FontFeaturesProperty = BindableProperty.Create(nameof(FontFeatures), typeof(SkUiFontFeatures), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFontFeaturesChanged((SkUiFontFeatures?)value));
    /// <summary>Bindable spacing between characters in DIPs.</summary>
    public static readonly BindableProperty CharacterSpacingProperty = BindableProperty.Create(nameof(CharacterSpacing), typeof(double), BindableDeclaringType, 0d, validateValue: SkUiValidate.Finite, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnCharacterSpacingChanged((double)value));
    /// <summary>Bindable underline / strikethrough.</summary>
    public static readonly BindableProperty TextDecorationsProperty = BindableProperty.Create(nameof(TextDecorations), typeof(TextDecorations), BindableDeclaringType, TextDecorations.None, validateValue: SkUiValidate.Flags<TextDecorations>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextDecorationsChanged((TextDecorations)value));
    /// <summary>Bindable case transform of the displayed text.</summary>
    public static readonly BindableProperty TextTransformProperty = BindableProperty.Create(nameof(TextTransform), typeof(TextTransform), BindableDeclaringType, TextTransform.Default, validateValue: SkUiValidate.Defined<TextTransform>, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextTransformChanged((TextTransform)value));
    /// <summary>Bindable formatted text (MAUI's <see cref="Microsoft.Maui.Controls.FormattedString"/> of <see cref="Span"/>s).</summary>
    public static readonly BindableProperty FormattedTextProperty = BindableProperty.Create(nameof(FormattedText), typeof(FormattedString), BindableDeclaringType, null,
        propertyChanging: (view, value, _) => ((SkUiLabel)view).DetachFormattedText((FormattedString?)value),
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnFormattedTextChanged((FormattedString?)value));
    /// <summary>Bindable text type: <see cref="TextType.Html"/> draws <see cref="Text"/> as HTML.</summary>
    public static readonly BindableProperty TextTypeProperty = BindableProperty.Create(nameof(TextType), typeof(TextType), BindableDeclaringType, TextType.Text,
        validateValue: SkUiValidate.Defined<TextType>,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnTextTypeChanged((TextType)value));
    /// <summary>Bindable command run with the <c>href</c> of a tapped HTML link.</summary>
    public static readonly BindableProperty LinkTappedCommandProperty = BindableProperty.Create(nameof(LinkTappedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiLabel)view)._linkTappedCommand = (ICommand?)value);
    /// <summary>Bindable <see cref="FitGroup"/>.</summary>
    public static readonly BindableProperty FitGroupProperty = BindableProperty.Create(nameof(FitGroup), typeof(SkUiTextFitGroup), BindableDeclaringType, null,
        propertyChanged: (view, old, value) => ((SkUiLabel)view).OnFitGroupChanged((SkUiTextFitGroup?)old, (SkUiTextFitGroup?)value));
    /// <summary>Bindable <see cref="ShrinkToFit"/>.</summary>
    public static readonly BindableProperty ShrinkToFitProperty = BindableProperty.Create(nameof(ShrinkToFit), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnShrinkToFitChanged((bool)value));
    /// <summary>Bindable <see cref="MinimumFontScale"/>.</summary>
    public static readonly BindableProperty MinimumFontScaleProperty = BindableProperty.Create(nameof(MinimumFontScale), typeof(double), BindableDeclaringType, SkUiTextFit.DefaultMinimumScale,
        validateValue: SkUiValidate.Fraction, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnMinimumFontScaleChanged((double)value));
    /// <summary>Bindable <see cref="GrowToFill"/>.</summary>
    public static readonly BindableProperty GrowToFillProperty = BindableProperty.Create(nameof(GrowToFill), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnGrowToFillChanged((bool)value));
    /// <summary>Bindable <see cref="MaximumFontScale"/>.</summary>
    public static readonly BindableProperty MaximumFontScaleProperty = BindableProperty.Create(nameof(MaximumFontScale), typeof(double), BindableDeclaringType, SkUiTextFit.DefaultMaximumScale,
        validateValue: SkUiValidate.AtLeastOne, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnMaximumFontScaleChanged((double)value));
    /// <summary>Bindable <see cref="AllowsTightening"/>.</summary>
    public static readonly BindableProperty AllowsTighteningProperty = BindableProperty.Create(nameof(AllowsTightening), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnAllowsTighteningChanged((bool)value));
    /// <summary>Bindable text inset.</summary>
    public static readonly BindableProperty PaddingProperty = BindableProperty.Create(nameof(Padding), typeof(Thickness), BindableDeclaringType, default(Thickness), defaultValueCreator: view => ((SkUiLabel)view).DefaultPadding, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnPaddingChanged((Thickness)value));

    /// <summary>Bindable per-corner radii of the background and border (0: square).</summary>
    public static readonly BindableProperty CornerRadiiProperty = BindableProperty.Create(nameof(CornerRadii), typeof(Microsoft.Maui.CornerRadius), BindableDeclaringType, default(Microsoft.Maui.CornerRadius),
        defaultValueCreator: view => ((SkUiLabel)view).UnsetCornerRadii,
        validateValue: SkUiValidate.CornerRadii,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnCornerRadiiChanged((Microsoft.Maui.CornerRadius)value));
    /// <summary>Bindable uniform corner radius (MAUI Button's <c>int</c> <c>CornerRadius</c>): sets all four <see cref="CornerRadii"/>.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(int), BindableDeclaringType, 0,
        defaultValueCreator: view => (int)Math.Round(((SkUiLabel)view).UnsetCornerRadii.TopLeft),
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiLabel)view).OnCornerRadiusChanged((int)value));
    /// <summary>Bindable border color.</summary>
    public static readonly BindableProperty BorderColorProperty = BindableProperty.Create(nameof(BorderColor), typeof(Color), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiLabel)view).OnBorderColorChanged((Color?)value));
    /// <summary>Bindable border width.</summary>
    public static readonly BindableProperty BorderWidthProperty = BindableProperty.Create(nameof(BorderWidth), typeof(double), BindableDeclaringType, 0d, defaultValueCreator: view => ((SkUiLabel)view).UnsetBorderWidth,
        validateValue: static (view, value) => SkUiValidate.NonNegative(view, value) && ((SkUiLabel)view).OnSettingBorderWidth((double)value),
        propertyChanged: static (view, _, _) => ((SkUiLabel)view).InvalidatePaint());

    /// <summary>
    /// Starts the applied state from the same defaults the bindable store reports (the <c>Default*</c> members, which
    /// derived controls such as buttons override), without touching the store, unless a style already set them
    /// (<see cref="SkUiView.StyledOr"/>).
    /// </summary>
    public SkUiLabel()
    {
        _layout.Owner = this;
        _textColor = StyledOr<Color?>(TextColorProperty, null);
        _horizontalTextAlignment = StyledOr(HorizontalTextAlignmentProperty, DefaultTextAlignment);
        _verticalTextAlignment = StyledOr(VerticalTextAlignmentProperty, DefaultTextAlignment);
        _padding = StyledOr(PaddingProperty, DefaultPadding);
        _lineBreakMode = StyledOr(LineBreakModeProperty, DefaultLineBreakMode);
        // A style that set the default itself raised no change: what it set is read from the store.
        _chrome.SetRadii(IsSet(CornerRadiiProperty) ? CornerRadii : new(IsSet(CornerRadiusProperty) ? CornerRadius : DefaultCornerRadius));
        _chrome.SetBorderColor(StyledOr<Color?>(BorderColorProperty, null));
        _lookBorderWidth = DefaultBorderWidth;
        _chromeApplied = true;
    }

    /// <summary>Whether the constructor body has run: <see cref="_chrome"/> holds what the label draws with (app styles are set before it).</summary>
    private readonly bool _chromeApplied;

    /// <summary>
    /// The look the unset padding, corners and border width were taken from; <c>null</c> until the first measure, which takes
    /// them again: a derived control's <c>Default*</c> members may need its own constructor body, or a property set after it.
    /// </summary>
    private SkUiLook? _lookDefaultsFrom;

    /// <inheritdoc />
    private protected override void ApplyLookDefaults()
    {
        var look = SkUiLook.Current;
        if (ReferenceEquals(look, _lookDefaultsFrom)) return;
        _lookDefaultsFrom = look;
        // Only the applied state: a default the bindable store made (on a property's first read) stays what it was.
        if (!IsSet(PaddingProperty))
            _padding = DefaultPadding;
        if (!IsSet(CornerRadiiProperty) && !IsSet(CornerRadiusProperty))
            _chrome.SetRadii(new Microsoft.Maui.CornerRadius(DefaultCornerRadius));
        _lookBorderWidth = DefaultBorderWidth;
    }

    /// <summary>The look's border width, drawn while <see cref="BorderWidth"/> is not set. Kept up to date while it is: clearing it may raise no change.</summary>
    private double _lookBorderWidth;

    // The defaults the store keeps from a property's first read or set: what the control draws with (its subtree's look), so
    // that setting any other value is a change, the app look's default included. Before the constructor body: the app look's.
    private Microsoft.Maui.CornerRadius UnsetCornerRadii => _chromeApplied ? _chrome.Radii : new(DefaultCornerRadius);
    private double UnsetBorderWidth => _chromeApplied ? _lookBorderWidth : DefaultBorderWidth;

    /// <inheritdoc />
    private protected override void ForgetLookDefaults()
    {
        _lookDefaultsFrom = null;
        _richText = null; // a look changed in place may have another default font size or family
    }

    /// <summary>Default (uniform) corner radius used by derived controls and bindable value clearing.</summary>
    protected virtual double DefaultCornerRadius => 0;
    /// <summary>Default border color used by derived controls and bindable value clearing (labels: none).</summary>
    protected virtual Color DefaultBorderColor => Colors.Transparent;
    /// <summary>Default border width used by derived controls and bindable value clearing (labels: 0).</summary>
    protected virtual double DefaultBorderWidth => 0;
    /// <summary>Default foreground used by derived controls and bindable value clearing.</summary>
    protected virtual Color DefaultTextColor => SkUiColors.DefaultForeground;
    /// <summary>Default alignment used by derived controls and bindable value clearing.</summary>
    protected virtual TextAlignment DefaultTextAlignment => TextAlignment.Start;
    /// <summary>Default inset used by derived controls and bindable value clearing.</summary>
    protected virtual Thickness DefaultPadding => default;
    /// <summary>Default wrapping used by derived controls and bindable value clearing (labels wrap words; buttons, as MAUI's, do not wrap).</summary>
    protected virtual LineBreakMode DefaultLineBreakMode => LineBreakMode.WordWrap;

    /// <summary>Text displayed by the control. Setting it (to any string) clears <see cref="FormattedText"/>, as on MAUI's Label.</summary>
    public string Text { get => (string?)GetValue(TextProperty) ?? string.Empty; set => SetValue(TextProperty, value); }
    /// <summary>
    /// Text made of <see cref="Span"/>s, each with its own font, size, attributes, colors, decorations, character spacing,
    /// line height and text transform (unset ones are the label's), wrapped and aligned as one paragraph; a span's
    /// <see cref="TapGestureRecognizer"/>s run when it is tapped. Setting it clears <see cref="Text"/>, as on MAUI's Label.
    /// The label's <see cref="LineBreakMode"/>, <see cref="MaxLines"/>, alignment and padding apply; <see cref="LineBreaker"/>
    /// and <see cref="TextRendering"/> do not (spans are always shaped).
    /// </summary>
    public FormattedString? FormattedText { get => (FormattedString?)GetValue(FormattedTextProperty); set => SetValue(FormattedTextProperty, value); }
    /// <summary>Foreground color.</summary>
    [AllowNull]
    public Color TextColor { get => (Color?)GetValue(TextColorProperty) ?? DefaultTextColor; set => SetValue(TextColorProperty, value); }
    /// <summary>Font size in DIPs.</summary>
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    /// <summary>
    /// Whether the text follows the system text size (<see cref="SkUiFontScaling"/>), as MAUI's: <see cref="FontSize"/> and
    /// span sizes are scaled when drawn. Default <c>true</c>.
    /// </summary>
    public bool FontAutoScalingEnabled { get => (bool)GetValue(FontAutoScalingEnabledProperty); set => SetValue(FontAutoScalingEnabledProperty, value); }
    /// <summary>System font family, or a name registered via <see cref="SkUiFonts.Register"/> for app-embedded MAUI fonts. Complex-script shaping is not supported.</summary>
    public string? FontFamily { get => (string?)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    /// <summary>Bold and italic flags.</summary>
    public FontAttributes FontAttributes { get => (FontAttributes)GetValue(FontAttributesProperty); set => SetValue(FontAttributesProperty, value); }
    /// <summary>Wrapping/truncation behavior.</summary>
    public LineBreakMode LineBreakMode { get => (LineBreakMode)GetValue(LineBreakModeProperty); set => SetValue(LineBreakModeProperty, value); }
    /// <summary>
    /// Custom line breaking that replaces <see cref="LineBreakMode"/>, which it can still apply
    /// (<see cref="SkUiTextLineBreakContext.Break()"/>): a custom ellipsis (<see cref="SkUiTextLineBreakers.WithEllipsis"/>),
    /// shorter forms of the text such as a number with fewer decimals (<see cref="SkUiTextLineBreakers.FirstFit"/>), or
    /// any <see cref="SkUiTextLineBreaker"/>. <c>null</c> (default): <see cref="LineBreakMode"/>. It runs when the text,
    /// a text property or the width changes; call <see cref="InvalidateTextLayout"/> when its own inputs change.
    /// </summary>
    public SkUiTextLineBreaker? LineBreaker { get => (SkUiTextLineBreaker?)GetValue(LineBreakerProperty); set => SetValue(LineBreakerProperty, value); }
    /// <summary>
    /// The most lines drawn; -1 (default), 0 or less: no limit. Wrapped lines past it are dropped; with
    /// <see cref="LineBreakMode.TailTruncation"/> the text wraps and the last line ends with the ellipsis, as on MAUI's Label.
    /// </summary>
    public int MaxLines { get => (int)GetValue(MaxLinesProperty); set => SetValue(MaxLinesProperty, value); }
    /// <summary>Multiplier of the font's line spacing (1.5: half as much again); -1 (default), 0 or less: the font's. The extra space is split above and below each line.</summary>
    public double LineHeight { get => (double)GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }
    /// <summary>DIPs added after each character (negative: tighter). Wrapping and truncation account for it.</summary>
    public double CharacterSpacing { get => (double)GetValue(CharacterSpacingProperty); set => SetValue(CharacterSpacingProperty, value); }
    /// <summary>
    /// OpenType features the text is shaped with: in code <c>[SkUiFontFeature.TabularFigures]</c> (digits of one width, so a clock
    /// or a countdown does not jitter), <c>[SkUiFontFeature.StandardLigatures.Disabled, SkUiFontFeature.StylisticSet(1)]</c>; in XAML
    /// CSS's <c>font-feature-settings</c> text, <c>"tnum, -liga"</c> (<see cref="SkUiFontFeatures"/>). <c>null</c> (default) or none:
    /// the font's defaults. A font without a feature draws as before (<see cref="SkUiFontFeatures.SupportedBy"/> lists a font's).
    /// Spans take the label's unless they set their own (<see cref="SkUiSpan.FontFeaturesProperty"/>). Text with features is
    /// always shaped with HarfBuzz, also with <see cref="SkUiTextRendering.Simple"/>.
    /// </summary>
    public SkUiFontFeatures? FontFeatures { get => (SkUiFontFeatures?)GetValue(FontFeaturesProperty); set => SetValue(FontFeaturesProperty, value); }
    /// <summary>Underline and / or strikethrough, in the text color, under / through each line.</summary>
    public TextDecorations TextDecorations { get => (TextDecorations)GetValue(TextDecorationsProperty); set => SetValue(TextDecorationsProperty, value); }
    /// <summary>Displays <see cref="Text"/> in upper or lower case (invariant culture, as MAUI); <see cref="Text"/> keeps its value.</summary>
    public TextTransform TextTransform { get => (TextTransform)GetValue(TextTransformProperty); set => SetValue(TextTransformProperty, value); }
    /// <summary>
    /// Makes text that does not fit the label smaller, down to <see cref="MinimumFontScale"/> (iOS's
    /// <c>adjustsFontSizeToFitWidth</c>, Android's auto-size): every font size and character spacing, also of spans and
    /// HTML, is scaled alike, as little as needed so that no text is truncated or left past <see cref="MaxLines"/>, no word
    /// is broken inside (<see cref="LineBreakMode.WordWrap"/>), a <see cref="LineBreakMode.NoWrap"/> line is not wider
    /// than the label and the lines are not taller than it. Text that still does not fit is drawn at the minimum scale and
    /// broken as <see cref="LineBreakMode"/> (or <see cref="LineBreaker"/>) says. The label is measured at the shrunk size
    /// for the space it is offered, and drawn at the size that fits where it was arranged. With
    /// <see cref="AllowsTightening"/>, the text is tightened before it shrinks. Default <c>false</c>.
    /// </summary>
    public bool ShrinkToFit { get => (bool)GetValue(ShrinkToFitProperty); set => SetValue(ShrinkToFitProperty, value); }
    /// <summary>
    /// The group whose members draw their shrunk text at one size: the smallest any of them shrinks to (null, default: the
    /// label fits alone). Only a label that shrinks (<see cref="ShrinkToFit"/>) counts and follows; see <see cref="SkUiTextFitGroup"/>.
    /// </summary>
    public SkUiTextFitGroup? FitGroup { get => (SkUiTextFitGroup?)GetValue(FitGroupProperty); set => SetValue(FitGroupProperty, value); }
    /// <summary>
    /// The smallest scale <see cref="ShrinkToFit"/> shrinks the text to, more than 0 and at most 1 (0.5, default: half the
    /// font size; 1: never smaller). It scales the size as drawn, after the system text size.
    /// </summary>
    public double MinimumFontScale { get => (double)GetValue(MinimumFontScaleProperty); set => SetValue(MinimumFontScaleProperty, value); }
    /// <summary>
    /// Makes the text larger, up to <see cref="MaximumFontScale"/>, as large as still fits the label (Android's uniform
    /// auto-size grows the same way): what <see cref="ShrinkToFit"/> calls fitting, every font size and character spacing
    /// alike. Give the label a size to fill (a width, and a height or <see cref="MaxLines"/> for wrapped text): measured
    /// without a limit, one line grows to the maximum and wrapped text until a word no longer fits a line. Default
    /// <c>false</c>.
    /// </summary>
    public bool GrowToFill { get => (bool)GetValue(GrowToFillProperty); set => SetValue(GrowToFillProperty, value); }
    /// <summary>The largest scale <see cref="GrowToFill"/> grows the text to, finite and at least 1 (default 2: twice the font size).</summary>
    public double MaximumFontScale { get => (double)GetValue(MaximumFontScaleProperty); set => SetValue(MaximumFontScaleProperty, value); }
    /// <summary>
    /// Takes up to 0.05 em (5 % of the font size) from the space after each character before text that does not fit is
    /// truncated or, with <see cref="ShrinkToFit"/>, shrunk (iOS's <c>allowsDefaultTighteningForTruncation</c>, SwiftUI's
    /// <c>allowsTightening</c>): as little as fits, only when it does not fit otherwise. Default <c>false</c>.
    /// </summary>
    public bool AllowsTightening { get => (bool)GetValue(AllowsTighteningProperty); set => SetValue(AllowsTighteningProperty, value); }
    /// <summary>Horizontal text placement.</summary>
    public TextAlignment HorizontalTextAlignment { get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty); set => SetValue(HorizontalTextAlignmentProperty, value); }
    /// <summary>Vertical text placement.</summary>
    public TextAlignment VerticalTextAlignment { get => (TextAlignment)GetValue(VerticalTextAlignmentProperty); set => SetValue(VerticalTextAlignmentProperty, value); }
    /// <summary>
    /// Text inset in DIPs. In a right-to-left layout a label's left and right swap sides, as on MAUI's labels; a button's stay where
    /// they are, as on MAUI's buttons.
    /// </summary>
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }
    /// <summary>
    /// Per-corner radii in DIPs of the background and border (like <see cref="SkUiBorder.CornerRadius"/>); text is
    /// clipped to them. Radii larger than the label allows are scaled down, so a large uniform radius gives a pill.
    /// Hit bounds remain rectangular.
    /// </summary>
    public Microsoft.Maui.CornerRadius CornerRadii { get => (Microsoft.Maui.CornerRadius)GetValue(CornerRadiiProperty); set => SetValue(CornerRadiiProperty, value); }
    /// <summary>
    /// Uniform view of <see cref="CornerRadii"/>, an <c>int</c> as MAUI Button's <c>CornerRadius</c>: setting it sets all
    /// four corners; it reads the top-left radius, rounded. Setting either property replaces the corners (the last one
    /// set wins); use <see cref="CornerRadii"/> for fractional radii.
    /// </summary>
    public int CornerRadius { get => (int)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    /// <summary>Border color (drawn inside the bounds; <see cref="Padding"/> is not adjusted).</summary>
    [AllowNull]
    public Color BorderColor { get => (Color?)GetValue(BorderColorProperty) ?? DefaultBorderColor; set => SetValue(BorderColorProperty, value); }
    /// <summary>Border width in DIPs.</summary>
    public double BorderWidth { get => (double)GetValue(BorderWidthProperty); set => SetValue(BorderWidthProperty, value); }
    /// <inheritdoc cref="TextRenderingProperty" />
    public SkUiTextRendering TextRendering { get => (SkUiTextRendering)GetValue(TextRenderingProperty); set => SetValue(TextRenderingProperty, value); }
    /// <summary>Sets <see cref="TextRendering"/> (same as the property setter).</summary>
    public SkUiLabel SetTextRendering(SkUiTextRendering value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); TextRendering = value; return this; }
    private void OnTextRenderingChanged(SkUiTextRendering value) { if (_textRendering == value) return; _textRendering = value; InvalidateText(); }

    /// <summary>Sets text (same as the property setter).</summary>
    public SkUiLabel SetText(string? value) { Text = value ?? string.Empty; return this; }
    private void OnTextChanged(string? value)
    {
        if (value is not null && IsSet(FormattedTextProperty)) FormattedText = null; // as MAUI: text replaces formatted text
        value ??= string.Empty;
        if (_text == value) return;
        _text = value;
        _htmlRuns = null;
        if (IsHtml)
        {
            _spanTap?.Cancel(); // new runs: a held link's index may name another run
            InvalidateText();
        }
        UpdateDisplayText();
    }
    /// <summary>Sets formatted text (same as the property setter).</summary>
    public SkUiLabel SetFormattedText(FormattedString? value) { FormattedText = value; return this; }

    /// <summary>
    /// How <see cref="Text"/> is read (MAUI's): <see cref="TextType.Html"/> draws it as HTML (<see cref="SkUiHtml"/> lists
    /// the tags) with the label's values as the defaults the markup overrides, through the formatted-text engine; links
    /// raise <see cref="LinkTapped"/>. <see cref="FormattedText"/> still wins when set; <see cref="TextTransform"/>,
    /// <see cref="LineBreaker"/> and <see cref="TextRendering"/> do not apply to HTML.
    /// </summary>
    public TextType TextType { get => (TextType)GetValue(TextTypeProperty); set => SetValue(TextTypeProperty, value); }
    /// <summary>Sets the text type (same as the property setter).</summary>
    public SkUiLabel SetTextType(TextType value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); TextType = value; return this; }
    private void OnTextTypeChanged(TextType value) { if (_textType == value) return; _textType = value; _htmlRuns = null; _spanTap?.Cancel(); InvalidateText(); }

    /// <summary>Command run with the <c>href</c> of a tapped HTML link (<see cref="TextType.Html"/>), after <see cref="LinkTapped"/>.</summary>
    public ICommand? LinkTappedCommand { get => (ICommand?)GetValue(LinkTappedCommandProperty); set => SetValue(LinkTappedCommandProperty, value); }
    /// <summary>Sets the link command (same as the property setter).</summary>
    public SkUiLabel SetLinkTappedCommand(ICommand? value) { LinkTappedCommand = value; return this; }

    /// <summary>
    /// A link (<c>&lt;a href&gt;</c>) of HTML text was tapped. Nothing opens by itself: open the <c>Href</c> here or in
    /// <see cref="LinkTappedCommand"/>. A press on a link takes the tap from the label and its ancestors.
    /// </summary>
    public event EventHandler<SkUiLinkTappedEventArgs>? LinkTapped;

    private bool IsHtml => _formattedText is null && _textType == TextType.Html;

    /// <summary>Whether the text is drawn by the formatted-text engine (spans or HTML).</summary>
    private bool UsesRichText => _formattedText is not null || _textType == TextType.Html;

    private IReadOnlyList<SkUiHtmlRun> HtmlRuns => _htmlRuns ??= SkUiHtml.Parse(_text);

    private void DetachFormattedText(FormattedString? old)
    {
        if (old is null) return;
        old.PropertyChanged -= OnFormattedTextPropertyChanged;
        _links?.Watch(null);
        if (ReferenceEquals(old.Parent, this)) old.Parent = null;
    }

    private void OnFormattedTextChanged(FormattedString? value)
    {
        _formattedText = value;
        if (value is not null)
        {
            // As MAUI's Label: the label parents the formatted string (binding context, styles); spans follow it.
            value.Parent = this;
            value.PropertyChanged += OnFormattedTextPropertyChanged;
            Text = null!; // as MAUI: formatted text replaces text
        }
        else
            ReleaseInlineObjects();
        _spanTap?.Cancel();
        InvalidateText();
    }

    /// <summary>The spans are gone for good. Plain text builds no rich text, so nothing else would let their objects go, and the rich layout's lines still hold them.</summary>
    private void ReleaseInlineObjects()
    {
        if (_inlineObjects is null) return;
        SkUiInlineObject.Replace(ref _inlineObjects, null);
        _richLayout?.Release();
        _richLayout = null;
    }

    /// <summary>A span was added, removed or changed (<see cref="FormattedString"/> reports all of them as <c>Spans</c>).</summary>
    private void OnFormattedTextPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FormattedString.Spans)) return;
        InvalidateSemantics(); // a link's target or description: readers do not wait for a frame
        _linkFocus?.MarkStale();
        if (_richText is not { } previous) { InvalidateText(); return; }
        // A color, background or decoration change repaints the lines it already has.
        _richText = null;
        if (RichText.SameLayout(previous)) InvalidatePaint(); else InvalidateText();
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (_formattedText is { } formatted) SetInheritedBindingContext(formatted, BindingContext);
    }
    /// <summary>Sets text color (same as the property setter).</summary>
    public SkUiLabel SetTextColor(Color value) { ArgumentNullException.ThrowIfNull(value); TextColor = value; return this; }
    /// <summary>The color text is drawn with now: the set one, else <see cref="DefaultTextColor"/>.</summary>
    private Color EffectiveTextColor => _textColor ?? DefaultTextColor;

    /// <summary>The chrome with the border width in effect and the default border color of now (a color scheme token), for drawing it.</summary>
    private ref SkUiChromeState DrawnChrome
    {
        get
        {
            _chrome.SetBorderWidth(AppliedBorderWidth);
            if (!_chrome.HasExplicitBorderColor)
                _chrome.SetDefaultBorderColor(DefaultBorderColor);
            return ref _chrome;
        }
    }

    private void OnTextColorChanged(Color? value) { if (Equals(_textColor, value)) return; _textColor = value; _richText = null; InvalidatePaint(); }
    /// <summary>Sets font size (same as the property setter).</summary>
    public SkUiLabel SetFontSize(double value) { if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value)); FontSize = value; return this; }
    private void OnFontSizeChanged(double value)
    {
        var size = IsSet(FontSizeProperty) ? value : double.NaN;
        if (_fontSize.Equals(size)) return;
        _fontSize = size;
        InvalidateText();
    }

    /// <summary>The font size text is laid out with: the one set, or the look's (the subtree's own look included).</summary>
    private double EffectiveFontSize => SkUiLook.FontSizeOrDefault(_fontSize);
    /// <summary>Sets <see cref="FontAutoScalingEnabled"/> (same as the property setter).</summary>
    public SkUiLabel SetFontAutoScalingEnabled(bool value) { FontAutoScalingEnabled = value; return this; }
    private void OnFontAutoScalingEnabledChanged(bool value) { if (_fontAutoScalingEnabled == value) return; _fontAutoScalingEnabled = value; InvalidateText(); }
    /// <summary>Sets font family (same as the property setter).</summary>
    public SkUiLabel SetFontFamily(string? value) { FontFamily = value; return this; }
    private void OnFontFamilyChanged(string? value) { if (_fontFamily == value) return; _fontFamily = value; InvalidateText(); }
    /// <summary>Sets font attributes (same as the property setter).</summary>
    public SkUiLabel SetFontAttributes(FontAttributes value) { SkUiValidate.ThrowIfNotFlags(value, nameof(value)); FontAttributes = value; return this; }
    private void OnFontAttributesChanged(FontAttributes value) { if (_fontAttributes == value) return; _fontAttributes = value; InvalidateText(); }
    /// <summary>Sets line mode (same as the property setter).</summary>
    public SkUiLabel SetLineBreakMode(LineBreakMode value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); LineBreakMode = value; return this; }
    private void OnLineBreakModeChanged(LineBreakMode value) { _lineBreakMode = value; InvalidateText(); }
    /// <summary>Sets the custom line breaker (same as the property setter).</summary>
    public SkUiLabel SetLineBreaker(SkUiTextLineBreaker? value) { LineBreaker = value; return this; }
    /// <summary>Sets <see cref="FitGroup"/>.</summary>
    public SkUiLabel SetFitGroup(SkUiTextFitGroup? value) { FitGroup = value; return this; }

    private void OnFitGroupChanged(SkUiTextFitGroup? old, SkUiTextFitGroup? value)
    {
        old?.Remove(this);
        _fitGroup = value;
        value?.Add(this);
        InvalidatePaint();
    }
    private void OnLineBreakerChanged(SkUiTextLineBreaker? value) { _lineBreaker = value; InvalidateText(); }
    /// <summary>Sets the maximum number of lines (same as the property setter).</summary>
    public SkUiLabel SetMaxLines(int value) { MaxLines = value; return this; }
    private void OnMaxLinesChanged(int value) { if (_maxLines == value) return; _maxLines = value; InvalidateText(); }
    /// <summary>Sets the line height multiplier (same as the property setter).</summary>
    public SkUiLabel SetLineHeight(double value) { SkUiValidate.ThrowIfNotFinite(value, nameof(value)); LineHeight = value; return this; }
    private void OnLineHeightChanged(double value) { if (_lineHeight == value) return; _lineHeight = value; InvalidateText(); }
    /// <summary>Sets the character spacing (same as the property setter).</summary>
    public SkUiLabel SetCharacterSpacing(double value) { SkUiValidate.ThrowIfNotFinite(value, nameof(value)); CharacterSpacing = value; return this; }
    private void OnCharacterSpacingChanged(double value) { if (_characterSpacing == value) return; _characterSpacing = value; InvalidateText(); }
    /// <summary>Sets <see cref="FontFeatures"/> (same as the property setter).</summary>
    public SkUiLabel SetFontFeatures(SkUiFontFeatures? value) { FontFeatures = value; return this; }
    private void OnFontFeaturesChanged(SkUiFontFeatures? value)
    {
        var features = SkUiFontFeatures.OrNull(value);
        if (Equals(features, _fontFeatures)) return;
        _fontFeatures = features;
        InvalidateText();
    }
    /// <summary>Sets the text decorations (same as the property setter).</summary>
    public SkUiLabel SetTextDecorations(TextDecorations value) { SkUiValidate.ThrowIfNotFlags(value, nameof(value)); TextDecorations = value; return this; }
    private void OnTextDecorationsChanged(TextDecorations value) { if (_textDecorations == value) return; _textDecorations = value; _richText = null; InvalidatePaint(); }
    /// <summary>Sets the text transform (same as the property setter).</summary>
    public SkUiLabel SetTextTransform(TextTransform value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); TextTransform = value; return this; }
    private void OnTextTransformChanged(TextTransform value)
    {
        if (_textTransform == value) return;
        _textTransform = value;
        if (UsesRichText) InvalidateText(); // spans inherit it; the (empty) plain text would not change
        UpdateDisplayText();
    }
    /// <summary>Sets <see cref="ShrinkToFit"/> (same as the property setter).</summary>
    public SkUiLabel SetShrinkToFit(bool value) { ShrinkToFit = value; return this; }
    private void OnShrinkToFitChanged(bool value) { if (_shrinkToFit == value) return; _shrinkToFit = value; InvalidateText(); }
    /// <summary>Sets <see cref="MinimumFontScale"/> (same as the property setter).</summary>
    public SkUiLabel SetMinimumFontScale(double value) { SkUiValidate.ThrowIfNotFraction(value, nameof(value)); MinimumFontScale = value; return this; }
    private void OnMinimumFontScaleChanged(double value)
    {
        if (_minimumFontScale == value) return;
        _minimumFontScale = value;
        if (_shrinkToFit) InvalidateText();
    }
    /// <summary>Sets <see cref="GrowToFill"/> (same as the property setter).</summary>
    public SkUiLabel SetGrowToFill(bool value) { GrowToFill = value; return this; }
    private void OnGrowToFillChanged(bool value) { if (_growToFill == value) return; _growToFill = value; InvalidateText(); }
    /// <summary>Sets <see cref="MaximumFontScale"/> (same as the property setter).</summary>
    public SkUiLabel SetMaximumFontScale(double value) { SkUiValidate.ThrowIfNotAtLeastOne(value, nameof(value)); MaximumFontScale = value; return this; }
    private void OnMaximumFontScaleChanged(double value)
    {
        if (_maximumFontScale == value) return;
        _maximumFontScale = value;
        if (_growToFill) InvalidateText();
    }
    /// <summary>Sets <see cref="AllowsTightening"/> (same as the property setter).</summary>
    public SkUiLabel SetAllowsTightening(bool value) { AllowsTightening = value; return this; }
    private void OnAllowsTighteningChanged(bool value) { if (_allowsTightening == value) return; _allowsTightening = value; InvalidateText(); }
    /// <summary>Sets horizontal alignment (same as the property setter).</summary>
    public SkUiLabel SetHorizontalTextAlignment(TextAlignment value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); HorizontalTextAlignment = value; return this; }
    private void OnHorizontalTextAlignmentChanged(TextAlignment value)
    {
        // Justified lines are stretched by the layout (and measure as wide as the label); other alignments only paint.
        var relayout = value == TextAlignment.Justify || _horizontalTextAlignment == TextAlignment.Justify;
        _horizontalTextAlignment = value;
        if (relayout) InvalidateText(); else InvalidatePaint();
    }
    /// <summary>Sets vertical alignment (same as the property setter).</summary>
    public SkUiLabel SetVerticalTextAlignment(TextAlignment value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); VerticalTextAlignment = value; return this; }
    private void OnVerticalTextAlignmentChanged(TextAlignment value) { _verticalTextAlignment = value; InvalidatePaint(); }
    /// <summary>Sets padding (same as the property setter).</summary>
    public SkUiLabel SetPadding(Thickness value) { Padding = value; return this; }
    private void OnPaddingChanged(Thickness value) { _padding = value; InvalidateText(); }

    /// <summary>Sets the per-corner radii (same as the property setter).</summary>
    public SkUiLabel SetCornerRadii(Microsoft.Maui.CornerRadius value) { SkUiCornerRadii.Validate(value, nameof(value)); CornerRadii = value; return this; }
    private void OnCornerRadiiChanged(Microsoft.Maui.CornerRadius value)
    {
        _ = CornerRadius; // its default is the radii drawn until now, so that following the new ones is a change its bindings see
        if (!_chrome.SetRadii(value)) return;
        SyncCornerRadiusProperty();
        InvalidatePaint();
    }
    /// <summary>Sets all four corner radii to <paramref name="value"/> (same as the property setter).</summary>
    public SkUiLabel SetCornerRadius(int value) { ArgumentOutOfRangeException.ThrowIfNegative(value); CornerRadius = value; return this; }
    private void OnCornerRadiusChanged(int value) { if (!_syncingCornerRadius) CornerRadii = new Microsoft.Maui.CornerRadius(value); }

    /// <summary>Keeps the <see cref="CornerRadius"/> store at the top-left radius, rounded, so its bindings see <see cref="CornerRadii"/> changes.</summary>
    private void SyncCornerRadiusProperty()
    {
        var uniform = (int)Math.Round(_chrome.Radii.TopLeft);
        if ((int)GetValue(CornerRadiusProperty) == uniform) return;
        _syncingCornerRadius = true; // the store follows the radii; it must not set all four corners back
        try { WriteBack(CornerRadiusProperty, uniform); }
        finally { _syncingCornerRadius = false; }
    }
    /// <summary>Sets border color (same as the property setter).</summary>
    public SkUiLabel SetBorderColor(Color value) { ArgumentNullException.ThrowIfNull(value); BorderColor = value; return this; }
    private void OnBorderColorChanged(Color? value) { if (_chrome.SetBorderColor(value)) InvalidatePaint(); }
    /// <summary>Sets border width (same as the property setter).</summary>
    public SkUiLabel SetBorderWidth(double value) { SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value)); BorderWidth = value; return this; }
    /// <summary>
    /// Runs for every set, before it: one equal to the default the store kept from an earlier look raises no change, so the
    /// repaint is asked for here. Only that: the set may lose to a stronger one (a style under a local value).
    /// </summary>
    private bool OnSettingBorderWidth(double value)
    {
        if (value != AppliedBorderWidth) InvalidatePaint(); // exact: did the value change
        return true;
    }

    /// <inheritdoc />
    internal override Microsoft.Maui.CornerRadius PressEffectCornerRadii => _chrome.Radii;

    /// <summary>The border width in use: the set one, else the look's (<see cref="BorderWidth"/> would store its default, see <see cref="SkUiView.StyledOr{T}"/>).</summary>
    private protected double AppliedBorderWidth => StyledOr(BorderWidthProperty, _lookBorderWidth);

    /// <summary>Whether the label draws rounded chrome instead of the plain rectangular background.</summary>
    private bool HasChrome => SkUiCornerRadii.HasAny(_chrome.Radii) || DrawnChrome.HasBorder;

    /// <summary>Draws the rounded fill (<paramref name="fill"/>) and border through <see cref="SkUiLook.DrawRoundedBox(SKCanvas, SKRect, Microsoft.Maui.CornerRadius, SKColor, SKColor, float)"/>.</summary>
    protected void PaintChrome(SKCanvas canvas, Color fill) =>
        DrawnChrome.Draw(canvas, (float)Width, (float)Height, _chrome.Radii, ToSkColor(fill));

    /// <summary>
    /// Draws the rounded fill (a solid color or a gradient, <c>null</c>: none) and border through
    /// <see cref="SkUiLook.DrawRoundedBox(SKCanvas, SKRect, Microsoft.Maui.CornerRadius, Paint, SKColor, float)"/>.
    /// </summary>
    protected void PaintChrome(SKCanvas canvas, Paint? fill) =>
        DrawnChrome.Draw(canvas, (float)Width, (float)Height, _chrome.Radii, fill);

    /// <inheritdoc />
    protected override void OnPaintBackground(SKCanvas canvas)
    {
        if (HasChrome)
            DrawnChrome.Draw(canvas, (float)Width, (float)Height, _chrome.Radii, ResolveBackgroundFill() ?? default);
        else
            base.OnPaintBackground(canvas);
    }

    /// <inheritdoc />
    internal override SKPath? CreateShadowOutline(float width, float height) =>
        PaintBackground is null && HasChrome ? ChromeShadowOutline(width, height, _chrome.Radii, ResolveBackgroundPaint()) : base.CreateShadowOutline(width, height);

    /// <summary>The shadow silhouette of the rounded chrome filled with <paramref name="fill"/> (<c>null</c> unless opaque).</summary>
    private protected SKPath? ChromeShadowOutline(float width, float height, Microsoft.Maui.CornerRadius radii, Paint? fill) =>
        DrawnChrome.ShadowOutline(width, height, radii, fill); // with the default border color of now

    private void InvalidateText()
    {
        _layout.Invalidate();
        _richText = null;
        _richLayout?.Invalidate();
        InvalidateMeasureOverride();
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

    /// <summary>Breaks the text again at the next measure, e.g. when what a custom <see cref="LineBreaker"/> reads has changed.</summary>
    public void InvalidateTextLayout() => InvalidateText();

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

    private SkUiTextStyle TextStyle => new(SkUiTypefaces.Resolve(_fontFamily, _fontAttributes), ScaledFontSize(EffectiveFontSize), _lineBreakMode, _lineBreaker,
        _maxLines, _lineHeight, _characterSpacing, TextDirection, _textRendering, _fontAttributes, _horizontalTextAlignment == TextAlignment.Justify,
        _shrinkToFit ? (float)_minimumFontScale : 1, _growToFill ? (float)_maximumFontScale : 1, _allowsTightening, Features: _fontFeatures);

    /// <summary>
    /// Paragraph direction from MAUI <see cref="VisualElement.FlowDirection"/>: an explicit or inherited right-to-left
    /// flow gives RTL paragraphs, an explicit left-to-right flow gives LTR, and the default (<c>MatchParent</c> under a
    /// left-to-right parent) lets the first strong character decide, like Android's <c>firstStrong</c> text direction.
    /// </summary>
    private SkUiTextDirection TextDirection
    {
        get
        {
            var effective = ((IVisualElementController)this).EffectiveFlowDirection;
            if (effective.HasFlag(EffectiveFlowDirection.RightToLeft)) return SkUiTextDirection.RightToLeft;
            return effective.HasFlag(EffectiveFlowDirection.Explicit) ? SkUiTextDirection.LeftToRight : SkUiTextDirection.Auto;
        }
    }

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged() => InvalidateText();

    /// <summary>A font size as drawn: scaled by the system text size when <see cref="FontAutoScalingEnabled"/>.</summary>
    private double ScaledFontSize(double size) => SkUiFontScaling.ScaleFontSize(size, _fontAutoScalingEnabled);

    /// <summary>
    /// The spans with the label's defaults applied (MAUI's rule: a span's own value when set, else the label's), rebuilt
    /// when the system text size changed since.
    /// </summary>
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

    private SkUiRichTextLayout RichLayout => _richLayout ??= new SkUiRichTextLayout();

    private SkUiRichText BuildRichText()
    {
        List<SkUiInlineObject>? inlineObjects = null;
        if (_formattedText is { } shown)
            foreach (var span in shown.Spans)
                if (SkUiSpan.GetInlineObject(span) is { } shownObject)
                    (inlineObjects ??= []).Add(shownObject);
        SkUiInlineObject.Replace(ref _inlineObjects, inlineObjects);
        if (IsHtml)
            return SkUiHtml.ToRichText(HtmlRuns, _fontFamily, EffectiveFontSize, _fontAttributes, _characterSpacing, _lineHeight, EffectiveTextColor, _textDecorations,
                _fontAutoScalingEnabled);
        if (_formattedText is not { Spans.Count: > 0 } formatted) return SkUiRichText.Empty;
        var builder = new SkUiRichText.Builder();
        foreach (var span in formatted.Spans)
        {
            var family = span.IsSet(Span.FontFamilyProperty) ? span.FontFamily : _fontFamily;
            var size = span.IsSet(Span.FontSizeProperty) && double.IsFinite(span.FontSize) && span.FontSize > 0 ? span.FontSize : EffectiveFontSize;
            var attributes = span.IsSet(Span.FontAttributesProperty) ? span.FontAttributes : _fontAttributes;
            var spacing = span.IsSet(Span.CharacterSpacingProperty) && double.IsFinite(span.CharacterSpacing) ? span.CharacterSpacing : _characterSpacing;
            var lineHeight = span.LineHeight >= 0 ? span.LineHeight : _lineHeight;
            var decorations = span.IsSet(Span.TextDecorationsProperty) ? span.TextDecorations : _textDecorations;
            var transform = span.TextTransform != TextTransform.Default ? span.TextTransform : _textTransform;
            // As MAUI: the span's own FontAutoScalingEnabled when set, else the label's.
            var autoScaling = span.IsSet(Span.FontAutoScalingEnabledProperty) ? span.FontAutoScalingEnabled : _fontAutoScalingEnabled;
            var scaledSize = SkUiFontScaling.ScaleFontSize(size, autoScaling);
            var inlineObject = SkUiSpan.GetInlineObject(span);
            builder.Add(inlineObject is null ? SkUiTextTransform.Apply(span.Text ?? string.Empty, transform) : SkUiInlineObject.ReplacementText,
                new SkUiTextSpanStyle(SkUiTypefaces.Resolve(family, attributes), scaledSize, attributes, spacing, lineHeight, SkUiSpan.GetBaselineShift(span) * scaledSize, inlineObject,
                    SkUiSpan.GetFontFeatures(span)),
                new SkUiTextSpanPaint(ToSkColor(span.TextColor ?? EffectiveTextColor), span.BackgroundColor is { } background ? ToSkColor(background) : default, decorations));
        }
        return builder.Build();
    }

    /// <summary>The text screen readers read: an inline object reads as its span's text.</summary>
    private string AccessibleRichText
    {
        get
        {
            if (_formattedText is not { } formatted)
                return RichText.Text;
            foreach (var span in formatted.Spans)
                if (SkUiSpan.GetInlineObject(span) is not null)
                    return string.Concat(formatted.Spans.Select(AccessibleText));
            return RichText.Text;
        }
    }

    /// <summary>What <paramref name="span"/> is read as in the label's text: as drawn, an inline object as its text.</summary>
    private string? AccessibleText(Span span) => SkUiSpan.GetInlineObject(span) is not null
        ? span.Text
        : SkUiTextTransform.Apply(span.Text ?? string.Empty, span.TextTransform != TextTransform.Default ? span.TextTransform : _textTransform);

    /// <summary>The <see cref="FormattedText"/> span drawn at <paramref name="point"/> (label coordinates), or <c>null</c>.</summary>
    public Span? SpanAt(Point point) =>
        _formattedText is { } formatted && SpanIndexAt(point) is var index and >= 0 && index < formatted.Spans.Count ? formatted.Spans[index] : null;

    /// <summary>The <c>href</c> of the HTML link drawn at <paramref name="point"/> (label coordinates), or <c>null</c>.</summary>
    public string? LinkAt(Point point) =>
        IsHtml && SpanIndexAt(point) is var index and >= 0 && index < HtmlRuns.Count ? HtmlRuns[index].Style.Href : null;

    private int SpanIndexAt(Point point)
    {
        // Taps arrive outside measuring and drawing: hit-test the text as laid out, under the subtree's look.
        using var lookScope = SkUiLookScope.Enter(this);
        return RichLayout.HitTest(RichText, TextStyle, TextInset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, point, GroupScale);
    }

    /// <inheritdoc />
    internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
    {
        if (_formattedText is { } formatted ? HasSpanTaps(formatted) : IsHtml && SkUiHtml.HasLinks(HtmlRuns))
            recognizers.Add(_spanTap ??= new SkUiSpanTapGestureRecognizer
            {
                TappableSpanAt = TappableSpanAt,
                SpanTakesPress = SpanTakesPress,
                PressedHandler = (pressed, _) => SetPressedSpan(pressed ? _spanTap?.PressedSpan ?? -1 : -1),
                MaxTaps = SpanTapCount,
                TapHandler = args => RaiseSpanTap(args, 1),
                DoubleTapHandler = args => RaiseSpanTap(args, 2),
                MultiTapHandler = args => RaiseSpanTap(args, args.NumberOfTaps)
            });
        base.CollectGestureRecognizers(recognizers);
    }

    /// <summary>The most taps a span's MAUI tap recognizer requires (0: none).</summary>
    private int SpanTapCount()
    {
        var most = 0;
        if (_formattedText is { } formatted)
            foreach (var span in formatted.Spans)
                most = Math.Max(most, SkUiMauiTaps.MaxTaps(span.GestureRecognizers));
        return most;
    }

    /// <summary>
    /// Whether a press with <paramref name="buttons"/> can tap the span at <paramref name="index"/>: a button one of its
    /// tap recognizers wants; HTML links take the primary button (and touches).
    /// </summary>
    private bool SpanTakesPress(int index, SkUiPointerButtons buttons) => _formattedText is { } formatted
        ? index < formatted.Spans.Count && SkUiMauiTaps.Takes(formatted.Spans[index].GestureRecognizers, buttons)
        : SkUiMauiTaps.ButtonOf(buttons) == ButtonsMask.Primary;

    /// <summary>A press on a tappable span started or ended: when that changes the highlight, only the label's content is recorded again.</summary>
    private void SetPressedSpan(int index)
    {
        var drawn = PressedSpan;
        _pressedSpan = index;
        _pressedSpanObject = index >= 0 && _formattedText is { } formatted && index < formatted.Spans.Count ? formatted.Spans[index] : null;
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
    /// <see cref="SkUiSpan.ShowsPressEffectProperty"/> is off.
    /// </summary>
    internal int PressedSpan
    {
        get
        {
            if (_pressedSpan < 0 || _formattedText is not { } formatted)
                return _pressedSpan;
            return _pressedSpanObject is { } span && SkUiSpan.GetShowsPressEffect(span) ? formatted.Spans.IndexOf(span) : -1;
        }
    }

    /// <summary>The spans drawn highlighted: the pressed link's (two spans with one target are one link) up to one that shows no press, or the pressed span alone.</summary>
    private (int First, int Count) PressedSpans => PressedSpan is >= 0 and var span
        ? SkUiLabelLinks.PressedSpans(UpdateLinks() ? _links : null, span,
            index => _formattedText is not { } formatted || (index < formatted.Spans.Count && SkUiSpan.GetShowsPressEffect(formatted.Spans[index])))
        : default;

    private static bool HasSpanTaps(FormattedString formatted)
    {
        foreach (var span in formatted.Spans)
            if (IsTappable(span))
                return true;
        return false;
    }

    private static bool IsTappable(Span span) => SkUiMauiTaps.MaxTaps(span.GestureRecognizers) > 0;

    private int TappableSpanAt(Point point)
    {
        if (!UsesRichText || SpanIndexAt(point) is not (>= 0 and var index)) return -1;
        if (_formattedText is { } formatted)
            return index < formatted.Spans.Count && IsTappable(formatted.Spans[index]) ? index : -1;
        return index < HtmlRuns.Count && HtmlRuns[index].Style.Href is not null ? index : -1;
    }

    private void RaiseSpanTap(SkUiTappedEventArgs args, int taps)
    {
        if (_spanTap?.TappedSpan(args) is not (>= 0 and var index)) return;
        if (_formattedText is { } formatted)
        {
            if (index < formatted.Spans.Count)
                SkUiMauiTaps.Raise(formatted.Spans[index].GestureRecognizers, taps, this, args.Position, args.Buttons);
        }
        else if (taps == 1)
            RaiseLinkTapped(index, args.Position);
    }

    /// <summary>A screen reader activates the span at <paramref name="index"/>: its tap without a pointer, whatever number of taps it takes.</summary>
    private bool ActivateSpan(int index, Point position) => _formattedText is { } formatted
        ? index < formatted.Spans.Count && SkUiMauiTaps.Activate(formatted.Spans[index].GestureRecognizers, this, position)
        : RaiseLinkTapped(index, position);

    private bool RaiseLinkTapped(int index, Point position)
    {
        if (index >= HtmlRuns.Count || HtmlRuns[index].Style.Href is not { } href)
            return false;
        LinkTapped?.Invoke(this, new SkUiLinkTappedEventArgs(href, position));
        if (_linkTappedCommand?.CanExecute(href) == true)
            _linkTappedCommand.Execute(href);
        return true;
    }

    /// <summary>Reads the links from the text as it is now, for screen readers. Returns whether there are any.</summary>
    [MemberNotNullWhen(true, nameof(_links))]
    private bool UpdateLinks()
    {
        if (!ReportsLinks || (_formattedText is null && (!IsHtml || !SkUiHtml.HasLinks(HtmlRuns))))
        {
            _links = null;
            return false;
        }
        _links ??= new SkUiLabelLinks(OnLinksChanged);
        _links.Begin();
        if (_formattedText is { } formatted)
        {
            _links.Watch(formatted.Spans);
            for (var index = 0; index < formatted.Spans.Count; index++)
                if (formatted.Spans[index] is var span && IsTappable(span))
                    _links.Add(index, SkUiSpan.GetLinkTarget(span), span, SemanticProperties.GetDescription(span) ?? AccessibleText(span));
        }
        else
            for (var index = 0; index < HtmlRuns.Count; index++)
                if (HtmlRuns[index] is { Style.Href: { } href } run)
                    _links.Add(index, href, null, run.Text);
        return _links.Links.Count > 0;
    }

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

    /// <summary>The placeholder lines while the label is a bone of a skeleton made from content (<see cref="SkUiShimmer.SkeletonLinesProperty"/>), else 0.</summary>
    private int SkeletonPlaceholderLines => HasSkeletonPlaceholder && SkUiSkeletonScope.Resolve(this).Draw == SkUiSkeletonDraw.Bones
        ? SkUiShimmer.GetSkeletonLines(this)
        : 0;

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones)
    {
        // A label with a background is a chip: its shape. Otherwise a bar per line, or placeholder lines while empty.
        if (HasChrome || ResolveBackgroundFill() is { IsVisible: true })
        {
            bones.AddShape(bones.Bounds, _chrome.Radii);
            return;
        }
        if (!HasText)
        {
            bones.AddPlaceholderLines(SkeletonPlaceholderLines, _layout.LineSpacing(TextStyle), TextInset, _horizontalTextAlignment,
                _verticalTextAlignment, IsRightToLeft);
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
            InvalidateMeasureOverride(); // placeholder lines come or go (not measured yet: nothing to invalidate)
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

    /// <summary>The padding drawn: <see cref="Padding"/>, or the look's default under a subtree's own look when unset.</summary>
    private protected Thickness AppliedPadding => ContentPadding;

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
        return Inside(new Rect(0, 0, Math.Max(0, Width), Math.Max(0, Height)), ContentPadding, rightToLeft: false);
    }

    /// <summary>Adds the box of each drawn line of the text, in local coordinates (skeleton bars, a badge's text anchor).</summary>
    private void AddTextLines(List<SKRect> lines)
    {
        if (UsesRichText)
            RichLayout.AddLineBoxes(lines, RichText, TextStyle, TextInset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, GroupScale);
        else
            _layout.AddLineBoxes(lines, _displayText, TextStyle, TextInset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, GroupScale);
    }

    /// <summary>The applied padding without the <see cref="ChromeInset"/> (the look's default until set; the store keeps the app look's).</summary>
    private protected Thickness BasePadding => _padding;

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
        var saveCount = _chrome.ClipToRadii(canvas, (float)Width, (float)Height, _chrome.Radii);
        try
        {
            PaintIcon(canvas);
            if (hasText)
            {
                if (ClipsTextToInset)
                {
                    var inset = TextInset;
                    canvas.Save();
                    canvas.ClipRect(new SKRect((float)inset.Left, (float)inset.Top, (float)(Width - inset.Right), (float)(Height - inset.Bottom)));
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
            RichLayout.Draw(canvas, RichText, TextStyle, inset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, paint, PressedSpans, GroupScale);
            return;
        }
        paint.Color = ToSkColor(EffectiveTextColor);
        PaintPlainText(canvas, paint);
    }

    /// <summary>The scale <see cref="FitGroup"/> draws the text at (1: no group, or the label does not shrink).</summary>
    private float GroupScale => _fitGroup is { } group && _shrinkToFit ? group.ScaleFor(this) : 1;

    /// <inheritdoc />
    float ISkUiTextFitMember.OwnFitScale()
    {
        if (!_shrinkToFit || Width <= 0 || Height <= 0 || !HasText || !IsShown)
            return 1;
        var inset = TextInset;
        return Math.Min(1, UsesRichText
            ? RichLayout.FitScale(RichText, TextStyle, inset, Width, Height)
            : _layout.FitScale(_displayText, TextStyle, inset, Width, Height));
    }

    /// <inheritdoc />
    void ISkUiTextFitMember.GroupScaleChanged()
    {
        if (_shrinkToFit)
            InvalidatePaint();
    }

    private void PaintPlainText(SKCanvas canvas, SKPaint paint) =>
        _layout.Draw(canvas, _displayText, TextStyle, TextInset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, paint, _textDecorations,
            GroupScale);

    /// <summary>
    /// A plain <see cref="SkUiLabel"/> (not a subclass, which may draw more) with plain text, no background, chrome, background
    /// painter or decorations, drawn inside its frame at scale 1 (<see cref="SkUiTextLayout.DrawsInside"/>), casts its shadow
    /// from its glyphs.
    /// </summary>
    internal override SKPicture? CreateTextShadow(Rendering.SkUiShadowStyle style, float width, float height) =>
        GetType() == typeof(SkUiLabel) && !UsesRichText && HasText && PaintBackground is null && !HasChrome
        && ResolveBackgroundFill() is not { IsVisible: true } && _textDecorations == TextDecorations.None
        && _layout.DrawsInside(_displayText, TextStyle, TextInset, Width, Height, GroupScale)
            ? Rendering.SkUiShadowPainter.RecordGlyphs(style, width, height, this, static (canvas, paint, label) => label.PaintPlainText(canvas, paint))
            : null;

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
        RichLayout.AddSpanBoxes(boxes, link.Start, link.Count, RichText, TextStyle, TextInset, Width, Height, _horizontalTextAlignment, _verticalTextAlignment, GroupScale);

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

    /// <summary>A span became a link or stopped being one: screen readers have it as an element, and Tab may reach it.</summary>
    private void OnLinksChanged()
    {
        InvalidateSemantics();
        _linkFocus?.MarkStale();
    }

    // ── Keyboard focus on links ──

    private SkUiLinkFocus LinkFocus => _linkFocus ??= new SkUiLinkFocus(this);

    /// <summary>Whether the text has links (tappable spans, HTML links), drawn or not.</summary>
    private bool HasLinks => _formattedText is { } formatted ? HasSpanTaps(formatted) : IsHtml && SkUiHtml.HasLinks(HtmlRuns);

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
        _linkFocus?.DrawRing(canvas, new SKRect(0, 0, (float)Width, (float)Height));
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