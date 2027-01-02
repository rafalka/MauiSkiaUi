using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A drawn text button with intrinsic taps, commands, and press/disabled feedback. Like MAUI's Button, it can show an
/// image (<see cref="ImageSource"/>) beside its text, placed by <see cref="ContentLayout"/>.
/// </summary>
public class SkUiButton : SkUiLabel, SkUiButtonImageLayout.IText
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiButton);

    private ICommand? _command;
    private Color? _fillColor; // null: the scheme's button fill
    private Color? _disabledFillColor;
    private SkUiPressAnimator? _press;
    private ImageSource? _imageSource;
    private SkUiWeakListener<SkUiButton>? _imageSourceListener; // a shared image source must not keep the button alive
    private SkUiImageSlot? _image;
    private Color? _imageColor;
    private Button.ButtonContentLayout _contentLayout = DefaultContentLayout;

    /// <summary>MAUI Button's default <see cref="ContentLayout"/>: the image on the left, 10 DIPs from the text (before the bindable properties, which use it).</summary>
    internal static readonly Button.ButtonContentLayout DefaultContentLayout = new(Button.ButtonContentLayout.ImagePosition.Left, 10);

    private static readonly BindablePropertyKey IsPressedPropertyKey =
        BindableProperty.CreateReadOnly(nameof(IsPressed), typeof(bool), BindableDeclaringType, false);

    /// <summary>
    /// Read-only bindable <see cref="SkUiView.IsPressed"/>, as MAUI's, for triggers and bindings: set once per press and release.
    /// </summary>
    public static readonly BindableProperty IsPressedProperty = IsPressedPropertyKey.BindableProperty;

    /// <summary>Bindable command executed on a valid release.</summary>
    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), BindableDeclaringType, null, propertyChanged: (view, _, value) => ((SkUiButton)view).OnCommandChanged((ICommand?)value));
    /// <summary>Bindable command argument.</summary>
    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), BindableDeclaringType, null, propertyChanged: (view, _, _) => ((SkUiButton)view).UpdateState());
    /// <summary>Bindable button fill.</summary>
    public static readonly BindableProperty FillColorProperty = BindableProperty.Create(nameof(FillColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiButton)view).OnFillColorChanged((Color?)value));
    /// <summary>Bindable <see cref="DisabledFillColor"/>.</summary>
    public static readonly BindableProperty DisabledFillColorProperty = BindableProperty.Create(nameof(DisabledFillColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiButton)view).OnDisabledFillColorChanged((Color?)value));
    /// <summary>Bindable <see cref="ImageSource"/>.</summary>
    public static readonly BindableProperty ImageSourceProperty = BindableProperty.Create(nameof(ImageSource), typeof(ImageSource), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiButton)view).OnImageSourceChanged((ImageSource?)value));
    /// <summary>Bindable <see cref="ImageColor"/>.</summary>
    public static readonly BindableProperty ImageColorProperty = BindableProperty.Create(nameof(ImageColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiButton)view).OnImageColorChanged((Color?)value));
    /// <summary>Bindable <see cref="ContentLayout"/> (MAUI's default: the image on the left, 10 DIPs from the text).</summary>
    public static readonly BindableProperty ContentLayoutProperty = BindableProperty.Create(nameof(ContentLayout), typeof(Button.ButtonContentLayout), BindableDeclaringType, DefaultContentLayout,
        validateValue: SkUiValidate.NotNull,
        propertyChanged: (view, _, value) => ((SkUiButton)view).OnContentLayoutChanged((Button.ButtonContentLayout)value));


    private readonly Action<SKCanvas> _buttonPainter;

    /// <summary>Creates a centered, padded button (its defaults are the <c>Default*</c> overrides below).</summary>
    public SkUiButton()
    {
        _buttonPainter = PaintButtonBackground;
        SetPaintBackground(_buttonPainter);
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var size = ImageSize is { Width: > 0 } image
            ? SkUiButtonImageLayout.Measure(this, image, _contentLayout, AppliedPadding, widthConstraint, heightConstraint)
            : base.MeasureContent(widthConstraint, heightConstraint);
        // MinimumHeightRequest default is -1; only then resolve the default minimum.
        if (MinimumHeightRequest < 0)
            size = new Size(size.Width, Math.Max(size.Height, DefaultMinimumHeight));
        return size;
    }

    /// <summary>
    /// The minimum height used while <see cref="VisualElement.MinimumHeightRequest"/> is unset: the look's
    /// <see cref="SkUiLook.DefaultButtonMinimumHeight"/>. A subclass overrides it for its own size of button, as it does
    /// <see cref="DefaultCornerRadius"/> and <see cref="DefaultPadding"/>; a set <c>MinimumHeightRequest</c>, local or
    /// from a style, still wins.
    /// </summary>
    protected virtual double DefaultMinimumHeight => SkUiLook.Current.DefaultButtonMinimumHeight;

    /// <inheritdoc />
    protected override Color DefaultTextColor => SkUiColors.ButtonForeground;
    /// <inheritdoc />
    protected override Color DefaultBorderColor => SkUiColors.ButtonBorder;
    /// <inheritdoc />
    protected override double DefaultBorderWidth => SkUiLook.Current.DefaultButtonBorderWidth;
    /// <inheritdoc />
    protected override TextAlignment DefaultTextAlignment => TextAlignment.Center;
    /// <inheritdoc />
    protected override Thickness DefaultPadding => SkUiLook.Current.DefaultButtonPadding;
    /// <inheritdoc />
    protected override double DefaultCornerRadius => SkUiLook.Current.DefaultButtonCornerRadius;
    /// <inheritdoc />
    protected override LineBreakMode DefaultLineBreakMode => LineBreakMode.NoWrap;
    /// <inheritdoc />
    private protected override bool ClipsTextToInset => true;

    private protected override bool ReportsLinks => false;

    /// <inheritdoc />
    private protected override bool HasSkeletonPlaceholder => false;

    /// <summary>A button's bone is its chrome's shape, with or without a fill.</summary>
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones) => bones.AddShape(bones.Bounds, PressEffectCornerRadii);

    /// <summary>Raised for a valid enabled tap, even without a command.</summary>
    public event EventHandler? Clicked;
    /// <summary>Raised when a press starts (MAUI order: <c>Pressed</c>, <c>Released</c>, then <c>Clicked</c> for a tap).</summary>
    public event EventHandler? Pressed;
    /// <summary>Raised when a press ends: released, cancelled (e.g. a scroll took over) or moved out.</summary>
    public event EventHandler? Released;
    /// <summary>Command; CanExecute also controls tap eligibility and disabled appearance.</summary>
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    /// <summary>Command argument.</summary>
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    /// <summary>Button background fill.</summary>
    [AllowNull]
    public Color FillColor { get => (Color?)GetValue(FillColorProperty) ?? SkUiColors.ButtonBackground; set => SetValue(FillColorProperty, value); }
    /// <summary>
    /// The fill while the button is disabled (or its command cannot execute); <c>null</c> (the default): a <c>Background</c> or
    /// <see cref="FillColor"/> the app set (also from a <c>Disabled</c> visual state) is drawn as set, as MAUI draws a disabled
    /// button's background, and only the color scheme's default fill turns into its <see cref="SkUiColorScheme.Disabled"/>
    /// color; a button without a fill keeps none and draws its text and image at the look's
    /// <see cref="SkUiLook.DisabledButtonContentOpacity"/>. When set, the content is drawn as set.
    /// </summary>
    public Color? DisabledFillColor { get => (Color?)GetValue(DisabledFillColorProperty); set => SetValue(DisabledFillColorProperty, value); }
    /// <summary>
    /// Image drawn beside the text (MAUI's <c>ImageSource</c>), loaded through the shared image loader and cache (files,
    /// <c>MauiImage</c> resources, <see cref="FontImageSource"/> glyphs, URIs, streams). It keeps its intrinsic size and
    /// is scaled down (never up) to fit inside <see cref="SkUiLabel.Padding"/>; tinted by <see cref="ImageColor"/> when set.
    /// </summary>
    public ImageSource? ImageSource { get => (ImageSource?)GetValue(ImageSourceProperty); set => SetValue(ImageSourceProperty, value); }
    /// <summary>
    /// The color the image is drawn in: every pixel takes it and keeps its alpha, as a monochrome icon tinted (the toolkit's
    /// <c>IconTintColorBehavior</c>); <c>null</c> (the default): drawn as it is. Applied when drawn, so changing it never loads
    /// the image again. Disabled, it is dimmed with the text (<see cref="SkUiLook.DisabledButtonContentOpacity"/>).
    /// </summary>
    public Color? ImageColor { get => (Color?)GetValue(ImageColorProperty); set => SetValue(ImageColorProperty, value); }
    /// <summary>
    /// Where the image sits relative to the text, and the spacing between them (MAUI's type; XAML: <c>"Top, 10"</c>).
    /// Image and text are placed as one group by the text alignments (centered by default); the spacing applies only
    /// when there is text. <c>Left</c> is the start side: the right in right-to-left layouts.
    /// </summary>
    public Button.ButtonContentLayout ContentLayout { get => (Button.ButtonContentLayout)GetValue(ContentLayoutProperty); set => SetValue(ContentLayoutProperty, value); }

    /// <summary>Sets command; command notifications use a weak target.</summary>
    public SkUiButton SetCommand(ICommand? value)
    {
        Command = value;
        return this;
    }

    private void OnCommandChanged(ICommand? value)
    {
        if (_command == value) return;
        _command = value;
        // A long-lived command must not keep the button alive.
        (_commandListener ??= new(this, static (button, change) =>
        {
            if (change.Kind == SkUiChangeKind.CanExecute) button.UpdateState();
        })).Listen(value);
        UpdateState();
    }
    private SkUiWeakListener<SkUiButton>? _commandListener;
    /// <summary>Sets command argument (same as the property setter).</summary>
    public SkUiButton SetCommandParameter(object? value) { CommandParameter = value; return this; }
    /// <summary>Sets all four corner radii (same as the property setter).</summary>
    public new SkUiButton SetCornerRadius(int value) { base.SetCornerRadius(value); return this; }
    /// <summary>Sets the per-corner radii (same as the property setter).</summary>
    public new SkUiButton SetCornerRadii(CornerRadius value) { base.SetCornerRadii(value); return this; }
    /// <summary>Sets fill (same as the property setter).</summary>
    public SkUiButton SetFillColor(Color value) { ArgumentNullException.ThrowIfNull(value); FillColor = value; return this; }
    private void OnFillColorChanged(Color? value) { _fillColor = value; InvalidatePaint(); }
    /// <summary>Sets <see cref="DisabledFillColor"/> (same as the property setter; <c>null</c>: the default rule).</summary>
    public SkUiButton SetDisabledFillColor(Color? value) { DisabledFillColor = value; return this; }
    private void OnDisabledFillColorChanged(Color? value) { _disabledFillColor = value; InvalidatePaint(); }
    /// <summary>Sets the image (same as the property setter).</summary>
    public SkUiButton SetImageSource(ImageSource? value) { ImageSource = value; return this; }
    /// <summary>Sets <see cref="ImageColor"/> (same as the property setter; <c>null</c>: the image as it is).</summary>
    public SkUiButton SetImageColor(Color? value) { ImageColor = value; return this; }
    private void OnImageColorChanged(Color? value) { _imageColor = value; if (ImageSize.Width > 0) InvalidatePaint(); }

    private void OnImageSourceChanged(ImageSource? value)
    {
        if (ReferenceEquals(_imageSource, value)) return;
        // Bindings inside the source (a font glyph, a URI) resolve against the button, as in MAUI.
        AdoptImageSource(_imageSource, value);
        _imageSource = value;
        (_imageSourceListener ??= new(this, static (button, change) =>
        {
            if (SkUiMauiImageSources.AffectsImage(change.PropertyName))
                button.LoadImage();
        })).Listen(value);
        LoadImage();
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        InheritBindingContext(_imageSource);
    }

    private void LoadImage()
    {
        if (_imageSource is null && _image is null) return;
        (_image ??= new SkUiImageSlot(this, InvalidateMeasureOverride)).Load(SkUiImageSource.FromMaui(_imageSource), default);
    }

    /// <summary>Sets the content layout (same as the property setter).</summary>
    public SkUiButton SetContentLayout(Button.ButtonContentLayout value) { ArgumentNullException.ThrowIfNull(value); ContentLayout = value; return this; }
    private void OnContentLayoutChanged(Button.ButtonContentLayout value)
    {
        _contentLayout = value;
        if (ImageSize.Width > 0) InvalidateMeasureOverride();
    }

    /// <summary>The loaded image's size in DIPs (zero without one or while it loads).</summary>
    internal Size ImageSize => _image?.DisplayedSize ?? Size.Zero;

    /// <summary>The shown image's cache entry (tests: leases).</summary>
    internal SkUiCachedImage? CachedImage => _image?.Entry;

    /// <summary>The load of the current <see cref="ImageSource"/> (completed when idle; tests).</summary>
    internal Task ImageLoadingTask => _image?.LoadingTask ?? Task.CompletedTask;

    /// <summary>Where the image and the text sit in the arranged button.</summary>
    private SkUiButtonImageLayout.Placement ImagePlacement => SkUiButtonImageLayout.Arrange(this, ImageSize, _contentLayout, AppliedPadding, Width, Height,
        HorizontalTextAlignment, VerticalTextAlignment, IsRightToLeft);

    /// <inheritdoc />
    private protected override bool MirrorsPadding => false;

    /// <inheritdoc />
    private protected override Thickness TextInset => ImageSize.Width > 0 ? ImagePlacement.TextInset : base.TextInset;

    /// <inheritdoc />
    private protected override bool HasIcon => ImageSize.Width > 0;

    /// <inheritdoc />
    private protected override void PaintIcon(SKCanvas canvas)
    {
        if (_image is null) return;
        var area = ImagePlacement.Image;
        if (area.Width <= 0 || area.Height <= 0) return;
        var tintCount = SkUiImageButtonDrawing.BeginImageColor(canvas, _imageColor);
        _image.Paint(canvas, new SKRect((float)area.Left, (float)area.Top, (float)area.Right, (float)area.Bottom), Aspect.AspectFit);
        SkUiImageButtonDrawing.EndImageColor(canvas, tintCount);
    }

    bool SkUiButtonImageLayout.IText.HasText => HasText;

    Size SkUiButtonImageLayout.IText.MeasureText(double widthConstraint) => MeasureText(widthConstraint);

    /// <summary>The image anchor is where the image is drawn beside the text (else inside the padding).</summary>
    protected override Rect GetBadgeAnchor(SkUiBadgeAnchor anchor) =>
        anchor == SkUiBadgeAnchor.Image && ImageSize.Width > 0 && ImagePlacement.Image is { Width: > 0, Height: > 0 } image
            ? image
            : base.GetBadgeAnchor(anchor);

    /// <summary>Sets border color (same as the property setter).</summary>
    public new SkUiButton SetBorderColor(Color value) { base.SetBorderColor(value); return this; }
    /// <summary>Sets border width (same as the property setter).</summary>
    public new SkUiButton SetBorderWidth(double value) { base.SetBorderWidth(value); return this; }
    /// <summary>The press feedback now (for subclasses that draw their own chrome).</summary>
    private protected SkUiPressVisual PressVisual => _press?.Visual ?? SkUiPressVisual.None;

    /// <summary>The press feedback's color now, as <see cref="PressVisual"/>; <c>null</c>: the look's.</summary>
    private protected SKColor? PressColor => PressColorOf(_press);

    /// <inheritdoc />
    internal override bool ShowsPressColor => _press is { IsShown: true } || base.ShowsPressColor;

    /// <inheritdoc />
    protected override bool HandlesTap => true;
    /// <inheritdoc />
    // The parameter is read from the store, not copied in its change callback: MAUI raises no change for a value that Equals the old one (a new row instance with the same Id, issue #114).
    protected override bool CanReceiveTap => _command?.CanExecute(CommandParameter) ?? true;
    private protected override void RaiseIsPressedChanged() => SetValue(IsPressedPropertyKey, IsPressed);

    /// <inheritdoc />
    protected override void OnPressedChanged()
    {
        (_press ??= new SkUiPressAnimator(this)).SetPressed(IsPressed, PressPosition);
        InvalidatePaint();
        (IsPressed ? Pressed : Released)?.Invoke(this, EventArgs.Empty);
    }
    private void UpdateState()
    {
        // A press held while the command stops executing ends without a click, as when IsEnabled turns false.
        if (!CanReceiveTap) CancelGestures();
        ChangeVisualState();
        InvalidatePaint();
        RevalidateFocus();
    }
    /// <summary>MAUI's button states: <c>Pressed</c> while an enabled press is held, otherwise the common states.</summary>
    protected override void ChangeVisualState()
    {
        if (IsVisualStateEnabled && IsPressed)
            VisualStateManager.GoToState(this, PressedVisualState);
        else
            base.ChangeVisualState();
    }

    /// <summary>The name of the visual state while pressed (MAUI's <c>ButtonElement.PressedVisualState</c>).</summary>
    public const string PressedVisualState = "Pressed";

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(IsEnabled)) UpdateState();
    }
    /// <summary>
    /// While the command can execute: raises the shared Tapped event and Clicked, then executes Command. TappedCommand (inherited from SkUiView)
    /// is intentionally not executed here to avoid running two commands from a single tap; use Command instead.
    /// </summary>
    protected override void OnTapped(SkUiTappedEventArgs args)
    {
        // As MAUI's buttons, whose IsEnabled includes CanExecute: no click while the command cannot execute.
        if (!CanReceiveTap) return;
        RaiseTapped(args);
        Clicked?.Invoke(this, EventArgs.Empty);
        if (_command is { } command && CommandParameter is var parameter && command.CanExecute(parameter)) command.Execute(parameter);
    }
    /// <summary>
    /// Draws the rounded fill, border and press feedback (<see cref="SkUiLook.DrawButton"/>) registered as
    /// <see cref="SkUiView.PaintBackground"/>. Subclasses may call or re-register this painter.
    /// </summary>
    protected void PaintButtonBackground(SKCanvas canvas)
    {
        var enabled = IsVisualStateEnabled;
        var fill = ButtonFill(enabled);
        SkUiLook.Current.DrawButton(canvas, new SkUiButtonPaint(new SKRect(0, 0, (float)Width, (float)Height), PressEffectCornerRadii,
            fill.Color, ToSkColor(BorderColor), (float)AppliedBorderWidth, _press?.Visual ?? SkUiPressVisual.None, enabled)
        {
            FillPaint = fill.Gradient,
            PressColor = PressColorOf(_press)
        });
    }

    /// <summary>The fill: a set <see cref="VisualElement.Background"/> (solid or gradient), else <see cref="FillColor"/>; disabled, see <see cref="DisabledFillColor"/>.</summary>
    private SkUiFill ButtonFill(bool enabled) =>
        SkUiButtonFill.Resolve(enabled, ResolveBackgroundFill(), _fillColor ?? SkUiColors.ButtonBackground, _fillColor is null, _disabledFillColor);

    /// <inheritdoc />
    private protected override double ContentOpacity =>
        !IsVisualStateEnabled && SkUiButtonFill.DimsContent(ButtonFill(false), _disabledFillColor) ? SkUiLook.Current.DisabledButtonContentOpacity : 1;

    /// <inheritdoc />
    internal override SKPath? CreateShadowOutline(float width, float height) =>
        ReferenceEquals(PaintBackground, _buttonPainter) ? ChromeShadowOutline(width, height, PressEffectCornerRadii, ButtonFill(IsVisualStateEnabled).ToPaint()) : null;

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Button;
    }
}
