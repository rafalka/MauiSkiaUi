using System.Windows.Input;
using System.Collections;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>When a choice made in a picker's popup takes effect (a picker's <c>UpdateMode</c>; MAUI's iOS <c>Picker.UpdateMode</c>).</summary>
public enum SkUiPickerUpdateMode
{
    /// <summary>At once, as the user chooses (default): a tap on a row, each toggled row, each wheel's move. Dismissing keeps it.</summary>
    Immediately,
    /// <summary>
    /// When the user accepts: the popup shows Cancel and OK buttons below its content; OK, Enter (and Space on wheels)
    /// apply what was chosen in it, Cancel, Escape or a dismissal discard it.
    /// </summary>
    WhenFinished
}

/// <summary>How a picker's field shows several chosen items (its <c>SelectedItemsDisplay</c>).</summary>
public enum SkUiSelectedItemsDisplay
{
    /// <summary>Their texts joined (<c>SelectedTextSeparator</c>), or a count (<c>SelectedCountFormat</c>) (default).</summary>
    Text,
    /// <summary>A token (a chip) each, with a × that removes it; the field grows by lines (<c>MaxTokenLines</c>).</summary>
    Tokens
}

/// <summary>
/// What the drawn pickers share: the field drawn by the look (the text, the title, the chevron, the states), the font and
/// color properties, <see cref="IsOpen"/> with <see cref="Opened"/> and <see cref="Closed"/>, the popup's placement and the
/// <see cref="PopupPresenter"/>, keyboard and screen readers. A derived picker says what the field shows and what the popup
/// holds (<see cref="SkUiPicker"/>: a list to choose from; <see cref="SkUiMultiColumnPicker"/>: wheels).
/// </summary>
public abstract class SkUiPickerBase : SkUiView, ISkUiFontElement, ISkUiFieldChromeElement, ISkUiPickerOwner, ISkUiKeyHandler
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiPickerBase);

    private static readonly PickerOpenedEventArgs OpenedArgs = new();
    private static readonly PickerClosedEventArgs ClosedArgs = new();

    private SkUiPickerModel? _model;

    /// <summary>
    /// The field and popup engine the derived pickers fill, created on first use: property callbacks can run before the
    /// constructor (see <see cref="SkUiView.StyledOr{T}"/>).
    /// </summary>
    private protected SkUiPickerModel Model
    {
        get
        {
            if (_model is null)
            {
                _model = new SkUiPickerModel(this);
                OnModelCreated(_model);
            }
            return _model;
        }
    }

    /// <summary>
    /// Creates a picker. For a picker of your own: say what the field shows with <see cref="SetFieldText(string)"/>, what the popup holds with
    /// <see cref="CreatePopupContent"/> (or show your own UI in <see cref="ShowPopupAsync"/>), and what clearing does with
    /// <see cref="OnClearSelection"/>. <see cref="SkUiValuePicker{T}"/> does this for a value of one type.
    /// </summary>
    protected SkUiPickerBase() { }

    /// <summary>Sets up a derived picker's part of the engine once it exists, before any property is applied to it.</summary>
    private protected virtual void OnModelCreated(SkUiPickerModel model) { }

    #region Properties

    /// <summary>Bindable property for <see cref="Title"/>.</summary>
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Title = (string?)value, measure: true));

    /// <summary>Bindable property for <see cref="TitleColor"/>.</summary>
    public static readonly BindableProperty TitleColorProperty = BindableProperty.Create(nameof(TitleColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.TitleColor = (Color?)value));

    /// <summary>Bindable property for <see cref="TextColor"/>.</summary>
    public static readonly BindableProperty TextColorProperty = BindableProperty.Create(nameof(TextColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.TextColor = (Color?)value));

    /// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
    public static readonly BindableProperty FontFamilyProperty = BindableProperty.Create(nameof(FontFamily), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.FontFamily = (string?)value, measure: true));

    /// <summary>Bindable property for <see cref="FontSize"/>.</summary>
    public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(nameof(FontSize), typeof(double), BindableDeclaringType, 0d, defaultValueCreator: _ => SkUiPickerModel.DefaultFontSize,
        validateValue: SkUiValidate.FinitePositive,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.FontSize = view.IsSet(FontSizeProperty) ? (double)value : double.NaN, measure: true));

    /// <summary>Bindable property for <see cref="FontAttributes"/>.</summary>
    public static readonly BindableProperty FontAttributesProperty = BindableProperty.Create(nameof(FontAttributes), typeof(FontAttributes), BindableDeclaringType, FontAttributes.None,
        validateValue: SkUiValidate.Flags<FontAttributes>,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.FontAttributes = (FontAttributes)value, measure: true));

    /// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
    public static readonly BindableProperty FontAutoScalingEnabledProperty = BindableProperty.Create(nameof(FontAutoScalingEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.FontAutoScalingEnabled = (bool)value, measure: true));

    /// <summary>Bindable property for <see cref="CharacterSpacing"/>.</summary>
    public static readonly BindableProperty CharacterSpacingProperty = BindableProperty.Create(nameof(CharacterSpacing), typeof(double), BindableDeclaringType, 0d,
        validateValue: SkUiValidate.Finite,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.CharacterSpacing = (double)value, measure: true));

    /// <summary>Bindable property for <see cref="HorizontalTextAlignment"/>.</summary>
    public static readonly BindableProperty HorizontalTextAlignmentProperty = BindableProperty.Create(nameof(HorizontalTextAlignment), typeof(TextAlignment), BindableDeclaringType, TextAlignment.Start,
        validateValue: (_, value) => Enum.IsDefined((TextAlignment)value),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.HorizontalTextAlignment = (TextAlignment)value));

    /// <summary>Bindable property for <see cref="VerticalTextAlignment"/>.</summary>
    public static readonly BindableProperty VerticalTextAlignmentProperty = BindableProperty.Create(nameof(VerticalTextAlignment), typeof(TextAlignment), BindableDeclaringType, TextAlignment.Center,
        validateValue: (_, value) => Enum.IsDefined((TextAlignment)value),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.VerticalTextAlignment = (TextAlignment)value));

    /// <summary>Bindable property for <see cref="IsOpen"/> (two-way by default).</summary>
    public static readonly BindableProperty IsOpenProperty = BindableProperty.Create(nameof(IsOpen), typeof(bool), BindableDeclaringType, false, BindingMode.TwoWay,
        // A picker that cannot show a popup stays closed (as a MAUI picker without a handler; unlike MAUI's, it does not open later).
        coerceValue: (view, value) => (bool)value && !((SkUiPickerBase)view).CanOpen ? false : value,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).OnIsOpenChanged((bool)value));

    /// <summary>Bindable property for <see cref="MaxPopupHeight"/>.</summary>
    public static readonly BindableProperty MaxPopupHeightProperty = BindableProperty.Create(nameof(MaxPopupHeight), typeof(double), BindableDeclaringType, -1d,
        validateValue: (_, value) => value is double number && SkUiPickerValidation.IsMaxPopupHeight(number),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.MaxPopupHeight = (double)value);

    /// <summary>Bindable property for <see cref="PopupPlacement"/>.</summary>
    public static readonly BindableProperty PopupPlacementProperty = BindableProperty.Create(nameof(PopupPlacement), typeof(SkUiPopupPlacement), BindableDeclaringType, SkUiPopupPlacement.Default,
        validateValue: (_, value) => Enum.IsDefined((SkUiPopupPlacement)value),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupPlacement = (SkUiPopupPlacement)value);

    /// <summary>Bindable property for <see cref="PopupBounds"/>.</summary>
    public static readonly BindableProperty PopupBoundsProperty = BindableProperty.Create(nameof(PopupBounds), typeof(Rect), BindableDeclaringType, Rect.Zero,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupBounds = (Rect)value);

    /// <summary>Bindable property for <see cref="PopupPresenter"/>.</summary>
    public static readonly BindableProperty PopupPresenterProperty = BindableProperty.Create(nameof(PopupPresenter), typeof(ISkUiPopupPresenter), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupPresenter = (ISkUiPopupPresenter?)value);

    /// <summary>Shown while nothing is selected (in <see cref="TitleColor"/>), and as the title of window popups and action sheets.</summary>
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The color of <see cref="Title"/> in the field; <c>null</c> (default): the color scheme's muted color.</summary>
    public Color? TitleColor { get => (Color?)GetValue(TitleColorProperty); set => SetValue(TitleColorProperty, value); }

    /// <summary>The selected item's text color (also the chevron and the list's rows); <c>null</c> (default): the color scheme's foreground.</summary>
    public Color? TextColor { get => (Color?)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }

    /// <summary>System font family, or a name registered with <see cref="SkUiFonts.Register"/> / MAUI's <c>ConfigureFonts</c>.</summary>
    public string? FontFamily { get => (string?)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    /// <summary>Font size in DIPs (default 16).</summary>
    [System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    /// <summary>Bold and italic.</summary>
    public FontAttributes FontAttributes { get => (FontAttributes)GetValue(FontAttributesProperty); set => SetValue(FontAttributesProperty, value); }

    /// <summary>Whether the text follows the system text size (<see cref="SkUiFontScaling"/>), as MAUI's. Default <c>true</c>.</summary>
    public bool FontAutoScalingEnabled { get => (bool)GetValue(FontAutoScalingEnabledProperty); set => SetValue(FontAutoScalingEnabledProperty, value); }

    /// <summary>DIPs added after each character.</summary>
    public double CharacterSpacing { get => (double)GetValue(CharacterSpacingProperty); set => SetValue(CharacterSpacingProperty, value); }

    /// <summary>The text's horizontal alignment in the field (default start; Start follows the text's direction).</summary>
    public TextAlignment HorizontalTextAlignment { get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty); set => SetValue(HorizontalTextAlignmentProperty, value); }

    /// <summary>The text's vertical alignment in the field (default centered).</summary>
    public TextAlignment VerticalTextAlignment { get => (TextAlignment)GetValue(VerticalTextAlignmentProperty); set => SetValue(VerticalTextAlignmentProperty, value); }

    /// <summary>
    /// Whether the list is open (MAUI 10's). Set it to open or close the list; it goes back to <c>false</c> when the popup
    /// closes. A picker that is disabled, hidden or not on a drawn surface does not open (it stays <c>false</c>). Two-way by default.
    /// </summary>
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    /// <summary>The most the list is tall, in DIPs; -1 (default): as tall as its window allows. SkiaUi extension.</summary>
    public double MaxPopupHeight { get => (double)GetValue(MaxPopupHeightProperty); set => SetValue(MaxPopupHeightProperty, value); }

    /// <summary>
    /// Where the list opens: <see cref="SkUiPopupPlacement.Anchored"/> (below or above the picker, at least its width, as a combo
    /// box), <see cref="SkUiPopupPlacement.Window"/> (in the window, aligned by the look: centered by default),
    /// <see cref="SkUiPopupPlacement.Absolute"/> (at <see cref="PopupBounds"/>), <see cref="SkUiPopupPlacement.BottomPane"/> (docked
    /// to the window's bottom edge with a toolbar and a close button, as iOS's picker; a wheel on looks that show one,
    /// <see cref="SkUiLook.PickerPaneShowsWheel"/>; the popup widths do not apply) or <see cref="SkUiPopupPlacement.Default"/>
    /// (default: the look's, <see cref="SkUiLook.DefaultPopupPlacement"/>, per platform and idiom). SkiaUi extension.
    /// </summary>
    public SkUiPopupPlacement PopupPlacement { get => (SkUiPopupPlacement)GetValue(PopupPlacementProperty); set => SetValue(PopupPlacementProperty, value); }

    /// <summary>The window rectangle an <see cref="SkUiPopupPlacement.Absolute"/> list opens at (empty: as a window popup). SkiaUi extension.</summary>
    public Rect PopupBounds { get => (Rect)GetValue(PopupBoundsProperty); set => SetValue(PopupBoundsProperty, value); }

    /// <summary>The presenter of this picker's list; <c>null</c> (default): the app's (<see cref="SkUiPopups.Presenter"/>). SkiaUi extension.</summary>
    public ISkUiPopupPresenter? PopupPresenter { get => (ISkUiPopupPresenter?)GetValue(PopupPresenterProperty); set => SetValue(PopupPresenterProperty, value); }

    /// <summary>Bindable property for <see cref="UpdateMode"/>.</summary>
    public static readonly BindableProperty UpdateModeProperty = BindableProperty.Create(nameof(UpdateMode), typeof(SkUiPickerUpdateMode), BindableDeclaringType,
        SkUiPickerUpdateMode.Immediately, validateValue: (_, value) => Enum.IsDefined((SkUiPickerUpdateMode)value),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.UpdateMode = (SkUiPickerUpdateMode)value);

    /// <summary>Bindable property for <see cref="AcceptText"/>.</summary>
    public static readonly BindableProperty AcceptTextProperty = BindableProperty.Create(nameof(AcceptText), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.AcceptText = (string?)value);

    /// <summary>Bindable property for <see cref="CancelText"/>.</summary>
    public static readonly BindableProperty CancelTextProperty = BindableProperty.Create(nameof(CancelText), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.CancelText = (string?)value);

    /// <summary>
    /// When a choice made in the popup takes effect: <see cref="SkUiPickerUpdateMode.Immediately"/> (default) or, with Cancel and OK
    /// buttons, <see cref="SkUiPickerUpdateMode.WhenFinished"/>. Applies from the next opening. MAUI's iOS-only
    /// <c>Picker.UpdateMode</c>, on every platform. SkiaUi extension.
    /// </summary>
    public SkUiPickerUpdateMode UpdateMode { get => (SkUiPickerUpdateMode)GetValue(UpdateModeProperty); set => SetValue(UpdateModeProperty, value); }

    /// <summary>
    /// The OK button's text with <see cref="SkUiPickerUpdateMode.WhenFinished"/>; <c>null</c> (default): the app's,
    /// <see cref="SkUiStrings.AcceptText"/> ("OK"). Bind it to a localized resource, or translate the app's (<see cref="SkUiStrings"/>). SkiaUi extension.
    /// </summary>
    public string? AcceptText { get => (string?)GetValue(AcceptTextProperty); set => SetValue(AcceptTextProperty, value); }

    /// <summary>The Cancel button's text with <see cref="SkUiPickerUpdateMode.WhenFinished"/>; <c>null</c> (default): <see cref="SkUiStrings.CancelText"/> ("Cancel"). SkiaUi extension.</summary>
    public string? CancelText { get => (string?)GetValue(CancelTextProperty); set => SetValue(CancelTextProperty, value); }

    /// <summary>Bindable property for <see cref="Placeholder"/>.</summary>
    public static readonly BindableProperty PlaceholderProperty = BindableProperty.Create(nameof(Placeholder), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Placeholder = (string?)value, measure: true));

    /// <summary>Shown in the field while nothing is chosen (in <see cref="PlaceholderColor"/>); <c>null</c> (default): <see cref="Title"/>, as MAUI's picker, which shows its title there. Set it when the popup's title and the field's hint differ. SkiaUi extension.</summary>
    public string? Placeholder { get => (string?)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>Bindable property for <see cref="PlaceholderColor"/>.</summary>
    public static readonly BindableProperty PlaceholderColorProperty = BindableProperty.Create(nameof(PlaceholderColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.PlaceholderColor = (Color?)value));

    /// <summary>The color of the placeholder in the field; <c>null</c> (default): <see cref="TitleColor"/>, else the color scheme's muted color. SkiaUi extension.</summary>
    public Color? PlaceholderColor { get => (Color?)GetValue(PlaceholderColorProperty); set => SetValue(PlaceholderColorProperty, value); }

    /// <summary>Bindable property for <see cref="PlaceholderFontFamily"/>.</summary>
    public static readonly BindableProperty PlaceholderFontFamilyProperty = BindableProperty.Create(nameof(PlaceholderFontFamily), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.PlaceholderFontFamily = (string?)value, measure: true));

    /// <summary>
    /// The font family of the placeholder in the field; <c>null</c> (default): <see cref="FontFamily"/>. Lets an empty field use another
    /// font than its value (a regular hint, a semibold value). SkiaUi extension.
    /// </summary>
    public string? PlaceholderFontFamily { get => (string?)GetValue(PlaceholderFontFamilyProperty); set => SetValue(PlaceholderFontFamilyProperty, value); }

    /// <summary>Bindable property for <see cref="PlaceholderFontAttributes"/>.</summary>
    public static readonly BindableProperty PlaceholderFontAttributesProperty = BindableProperty.Create(nameof(PlaceholderFontAttributes), typeof(FontAttributes?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalFlags<FontAttributes>,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.PlaceholderFontAttributes = (FontAttributes?)value, measure: true));

    /// <summary>Bold and italic for the placeholder in the field; <c>null</c> (default): <see cref="FontAttributes"/>. SkiaUi extension.</summary>
    public FontAttributes? PlaceholderFontAttributes { get => (FontAttributes?)GetValue(PlaceholderFontAttributesProperty); set => SetValue(PlaceholderFontAttributesProperty, value); }

    /// <summary>Bindable property for <see cref="PopupWidth"/>.</summary>
    public static readonly BindableProperty PopupWidthProperty = BindableProperty.Create(nameof(PopupWidth), typeof(double), BindableDeclaringType, -1d,
        validateValue: (_, value) => value is double number && SkUiPickerValidation.IsMaxPopupHeight(number),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupWidth = (double)value);

    /// <summary>The popup's exact width in DIPs (within the window), whatever its items; it replaces <see cref="MinPopupWidth"/> and <see cref="MaxPopupWidth"/>. -1 (default): as wide as its items want, within those. SkiaUi extension.</summary>
    public double PopupWidth { get => (double)GetValue(PopupWidthProperty); set => SetValue(PopupWidthProperty, value); }

    /// <summary>Bindable property for <see cref="SelectionChangedCommand"/>.</summary>
    public static readonly BindableProperty SelectionChangedCommandProperty = BindableProperty.Create(nameof(SelectionChangedCommand), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.SelectionChangedCommand = (ICommand?)value);

    /// <summary>Runs with <see cref="SelectionChangedCommandParameter"/> after the choice changes (when it can execute), before the change event: the selected index, the chosen items, a column's item. SkiaUi extension.</summary>
    public ICommand? SelectionChangedCommand { get => (ICommand?)GetValue(SelectionChangedCommandProperty); set => SetValue(SelectionChangedCommandProperty, value); }

    /// <summary>Bindable property for <see cref="SelectionChangedCommandParameter"/>.</summary>
    public static readonly BindableProperty SelectionChangedCommandParameterProperty = BindableProperty.Create(nameof(SelectionChangedCommandParameter), typeof(object), BindableDeclaringType, null);

    /// <summary>The parameter of <see cref="SelectionChangedCommand"/>. SkiaUi extension.</summary>
    public object? SelectionChangedCommandParameter { get => (object?)GetValue(SelectionChangedCommandParameterProperty); set => SetValue(SelectionChangedCommandParameterProperty, value); }

    /// <summary>Bindable property for <see cref="IsClearButtonVisible"/>.</summary>
    public static readonly BindableProperty IsClearButtonVisibleProperty = BindableProperty.Create(nameof(IsClearButtonVisible), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.ShowsClearButton = (bool)value, measure: true));

    /// <summary>Whether the field shows a clear button (drawn by the look, before the chevron) while something is chosen: a tap on it, or Delete / Backspace on the focused field, clears the choice (<see cref="ClearSelection"/>) without opening the popup. Default <c>false</c>. SkiaUi extension.</summary>
    public bool IsClearButtonVisible { get => (bool)GetValue(IsClearButtonVisibleProperty); set => SetValue(IsClearButtonVisibleProperty, value); }

    /// <summary>Bindable property for <see cref="IsChevronVisible"/>.</summary>
    public static readonly BindableProperty IsChevronVisibleProperty = BindableProperty.Create(nameof(IsChevronVisible), typeof(bool?), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.ShowsChevron = (bool?)value, measure: true));

    /// <summary>
    /// Whether the field shows a chevron at its end side, in the look's <see cref="SkUiLook.PickerChevronWidth"/> (the base look's 32
    /// on a look that keeps none). <c>null</c> (default): the look's <see cref="SkUiLook.PickerShowsChevron"/> (the default and
    /// Windows looks show one; the iOS, Mac and Android looks, as MAUI's pickers there, none). <c>true</c>: on every look. <c>false</c>: none, its room goes to the text or <see cref="SkUiPicker.SelectedItemTemplate"/>
    /// and the clear button moves to the end. A custom field painter gets empty <c>ChevronBounds</c> without one. SkiaUi extension.
    /// </summary>
    public bool? IsChevronVisible { get => (bool?)GetValue(IsChevronVisibleProperty); set => SetValue(IsChevronVisibleProperty, value); }

    /// <summary>Bindable property for <see cref="ChevronColor"/>.</summary>
    public static readonly BindableProperty ChevronColorProperty = BindableProperty.Create(nameof(ChevronColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.ChevronColor = (Color?)value));

    /// <summary>The shown chevron's color; <c>null</c> (default): the look's (the text color, dimmed). Dimmed while disabled. SkiaUi extension.</summary>
    public Color? ChevronColor { get => (Color?)GetValue(ChevronColorProperty); set => SetValue(ChevronColorProperty, value); }

    /// <summary>Bindable property for <see cref="ChevronSize"/>.</summary>
    public static readonly BindableProperty ChevronSizeProperty = BindableProperty.Create(nameof(ChevronSize), typeof(double?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalNonNegative,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.ChevronSize = (double?)value));

    /// <summary>The shown chevron's width in DIPs (it is half as tall), at most what fits in its area; <c>null</c> (default): the look's (10). SkiaUi extension.</summary>
    public double? ChevronSize { get => (double?)GetValue(ChevronSizeProperty); set => SetValue(ChevronSizeProperty, value); }

    /// <summary>Bindable property for <see cref="ChevronAreaWidth"/>.</summary>
    public static readonly BindableProperty ChevronAreaWidthProperty = BindableProperty.Create(nameof(ChevronAreaWidth), typeof(double?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalNonNegative,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.ChevronAreaWidth = (double?)value, measure: true));

    /// <summary>
    /// The room the shown chevron takes at the field's end side, in DIPs (the chevron is centered in it; a narrow one puts it
    /// closer to the text); <c>null</c> (default): the look's <see cref="SkUiLook.PickerChevronWidth"/> (the base look's 32 on a
    /// look that keeps none). No room while the chevron is hidden (<see cref="IsChevronVisible"/>). SkiaUi extension.
    /// </summary>
    public double? ChevronAreaWidth { get => (double?)GetValue(ChevronAreaWidthProperty); set => SetValue(ChevronAreaWidthProperty, value); }

    /// <summary>Bindable property for <see cref="TextPadding"/>.</summary>
    public static readonly BindableProperty TextPaddingProperty = BindableProperty.Create(nameof(TextPadding), typeof(Thickness?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalThickness,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Padding = (Thickness?)value, measure: true));

    /// <summary>
    /// The space between the field's edges and its text (or <see cref="SkUiPicker.SelectedItemTemplate"/>, the leading view, the
    /// tokens) in DIPs, mirrored in right-to-left layouts; the chevron's and the clear button's room is added at the end.
    /// <c>null</c> (default): the look's <see cref="SkUiLook.PickerFieldPadding"/>. As the text fields' <c>TextPadding</c>. SkiaUi extension.
    /// </summary>
    [System.ComponentModel.TypeConverter(typeof(Microsoft.Maui.Converters.ThicknessTypeConverter))]
    public Thickness? TextPadding { get => (Thickness?)GetValue(TextPaddingProperty); set => SetValue(TextPaddingProperty, value); }

    /// <summary>Bindable property for <see cref="LeadingView"/>.</summary>
    public static readonly BindableProperty LeadingViewProperty = BindableProperty.Create(nameof(LeadingView), typeof(ISkUiView), BindableDeclaringType, null,
        validateValue: (bindable, value) =>
        {
            if (value is ISkUiView child && !ReferenceEquals(bindable.GetValue(LeadingViewProperty), child))
                ((SkUiPickerBase)bindable).ValidateChild(child);
            return true;
        },
        propertyChanged: (bindable, oldValue, newValue) => ((SkUiPickerBase)bindable).OnLeadingViewChanged((ISkUiView?)oldValue, (ISkUiView?)newValue));

    /// <summary>
    /// A drawn view inside the field at its start side, before the text (or <see cref="SkUiPicker.SelectedItemTemplate"/>): an
    /// icon, a flag, an avatar, a short label. It is measured at its own size and placed after the padding, aligned with the
    /// text (<see cref="VerticalTextAlignment"/>); the text is inset after it by the look's
    /// <see cref="SkUiLook.TextFieldAdornmentSpacing"/>; the field is at least as tall as it. It stays while the selection
    /// changes (change it, or what it shows, from <c>SelectedIndexChanged</c> or a binding). A press on a view that handles
    /// pointers itself (a button) is the view's; a press anywhere else opens the picker. As the text fields' <c>LeadingView</c>. SkiaUi extension.
    /// </summary>
    public ISkUiView? LeadingView { get => (ISkUiView?)GetValue(LeadingViewProperty); set => SetValue(LeadingViewProperty, value); }

    /// <summary>Bindable property for <see cref="IsPopupClearButtonVisible"/>.</summary>
    public static readonly BindableProperty IsPopupClearButtonVisibleProperty = BindableProperty.Create(nameof(IsPopupClearButtonVisible), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.ShowsPopupClearButton = (bool)value);

    /// <summary>Whether the popup shows a Clear button (at the start of its footer): it clears the choice, at once and closing a single choice's list with <see cref="SkUiPickerUpdateMode.Immediately"/>, or in the draft OK applies with <see cref="SkUiPickerUpdateMode.WhenFinished"/>. Default <c>false</c>. SkiaUi extension.</summary>
    public bool IsPopupClearButtonVisible { get => (bool)GetValue(IsPopupClearButtonVisibleProperty); set => SetValue(IsPopupClearButtonVisibleProperty, value); }

    /// <summary>Bindable property for <see cref="ClearText"/>.</summary>
    public static readonly BindableProperty ClearTextProperty = BindableProperty.Create(nameof(ClearText), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.ClearText = (string?)value);

    /// <summary>The popup's Clear button's text; <c>null</c> (default): <see cref="SkUiStrings.ClearText"/> ("Clear"). SkiaUi extension.</summary>
    public string? ClearText { get => (string?)GetValue(ClearTextProperty); set => SetValue(ClearTextProperty, value); }

    /// <summary>Bindable property for <see cref="PopupHeaderTemplate"/>.</summary>
    public static readonly BindableProperty PopupHeaderTemplateProperty = BindableProperty.Create(nameof(PopupHeaderTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupHeaderTemplate = (DataTemplate?)value);

    /// <summary>Drawn views (<c>SkUi*</c>) of the app's above the popup's list or wheels (below the title): a hint, a filter of its own, actions. Created for each opening with the picker's binding context. SkiaUi extension.</summary>
    public DataTemplate? PopupHeaderTemplate { get => (DataTemplate?)GetValue(PopupHeaderTemplateProperty); set => SetValue(PopupHeaderTemplateProperty, value); }

    /// <summary>Bindable property for <see cref="PopupFooterTemplate"/>.</summary>
    public static readonly BindableProperty PopupFooterTemplateProperty = BindableProperty.Create(nameof(PopupFooterTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.PopupFooterTemplate = (DataTemplate?)value);

    /// <summary>Drawn views (<c>SkUi*</c>) of the app's below the popup's list or wheels (above its buttons). Created for each opening with the picker's binding context. SkiaUi extension.</summary>
    public DataTemplate? PopupFooterTemplate { get => (DataTemplate?)GetValue(PopupFooterTemplateProperty); set => SetValue(PopupFooterTemplateProperty, value); }

    /// <summary>Bindable property for <see cref="MinPopupWidth"/>.</summary>
    public static readonly BindableProperty MinPopupWidthProperty = BindableProperty.Create(nameof(MinPopupWidth), typeof(double), BindableDeclaringType, -1d,
        validateValue: (_, value) => value is double number && SkUiPickerValidation.IsMaxPopupHeight(number),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.MinPopupWidth = (double)value);

    /// <summary>The least width of the popup in DIPs (a list of short items, as single numbers); -1 (default): an anchored popup is at least the field's width, a window popup the look's <see cref="SkUiLook.PopupPreferredWidth"/>. Set, it replaces those (an anchored popup may then be narrower than its field). The popup is wider when its items are. SkiaUi extension.</summary>
    public double MinPopupWidth { get => (double)GetValue(MinPopupWidthProperty); set => SetValue(MinPopupWidthProperty, value); }

    /// <summary>Bindable property for <see cref="MaxPopupWidth"/>.</summary>
    public static readonly BindableProperty MaxPopupWidthProperty = BindableProperty.Create(nameof(MaxPopupWidth), typeof(double), BindableDeclaringType, -1d,
        validateValue: (_, value) => value is double number && SkUiPickerValidation.IsMaxPopupHeight(number),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Model.MaxPopupWidth = (double)value);

    /// <summary>The most width of the popup in DIPs (its items are truncated at it); -1 (default): the window's safe area. A popup is as wide as its widest item within <see cref="MinPopupWidth"/> and this, so a narrow field (a currency's code) can open a list of wider items (its full name). SkiaUi extension.</summary>
    public double MaxPopupWidth { get => (double)GetValue(MaxPopupWidthProperty); set => SetValue(MaxPopupWidthProperty, value); }

    /// <summary>Bindable property for <see cref="FieldStyle"/>.</summary>
    public static readonly BindableProperty FieldStyleProperty = BindableProperty.Create(nameof(FieldStyle), typeof(SkUiPickerFieldStyle), BindableDeclaringType, SkUiPickerFieldStyle.Default,
        validateValue: (_, value) => Enum.IsDefined((SkUiPickerFieldStyle)value),
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.FieldStyle = (SkUiPickerFieldStyle)value));

    /// <summary>
    /// How the look draws this picker's field (an outline, an underline, Material's filled field, the Mac's pop-up button, Fluent's
    /// combo box, or only the chevron); <see cref="SkUiPickerFieldStyle.Default"/> (default): the look's
    /// (<see cref="DefaultSkUiLook.PickerFieldStyle"/>). Focus, open and disabled emphasis stay the look's. SkiaUi extension.
    /// </summary>
    public SkUiPickerFieldStyle FieldStyle { get => (SkUiPickerFieldStyle)GetValue(FieldStyleProperty); set => SetValue(FieldStyleProperty, value); }

    /// <summary>Bindable property for <see cref="FillColor"/>.</summary>
    public static readonly BindableProperty FillColorProperty = BindableProperty.Create(nameof(FillColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Chrome.FillColor = (Color?)value));

    /// <summary>The field's fill; <c>null</c> (default): its style's (none for an outline or an underline). Drawn as set, also while disabled, inside <see cref="CornerRadii"/>. SkiaUi extension.</summary>
    public Color? FillColor { get => (Color?)GetValue(FillColorProperty); set => SetValue(FillColorProperty, value); }

    /// <summary>Bindable property for <see cref="BorderColor"/>.</summary>
    public static readonly BindableProperty BorderColorProperty = BindableProperty.Create(nameof(BorderColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Chrome.BorderColor = (Color?)value));

    /// <summary>The idle outline's or underline's color; <c>null</c> (default): the color scheme's muted color. A focused or open field still turns to the accent color. SkiaUi extension.</summary>
    public Color? BorderColor { get => (Color?)GetValue(BorderColorProperty); set => SetValue(BorderColorProperty, value); }

    /// <summary>Bindable property for <see cref="BorderWidth"/>.</summary>
    public static readonly BindableProperty BorderWidthProperty = BindableProperty.Create(nameof(BorderWidth), typeof(double?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalNonNegative,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).Apply(model => model.Chrome.BorderWidth = (double?)value));

    /// <summary>The idle outline's or underline's width in DIPs (0: none while idle); <c>null</c> (default): the style's (1). The look still thickens it while focused or open; with <see cref="SkUiPickerFieldStyle.None"/>, an outline of this width. SkiaUi extension.</summary>
    public double? BorderWidth { get => (double?)GetValue(BorderWidthProperty); set => SetValue(BorderWidthProperty, value); }

    /// <summary>Bindable property for <see cref="CornerRadii"/>.</summary>
    public static readonly BindableProperty CornerRadiiProperty = BindableProperty.Create(nameof(CornerRadii), typeof(CornerRadius?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalCornerRadii,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).OnCornerRadiiChanged((CornerRadius?)value));

    /// <summary>The field's corner radii in DIPs (radii larger than the field allows give a pill); <c>null</c> (default): the style's (<see cref="DefaultSkUiLook.FieldCornerRadius"/>). SkiaUi extension.</summary>
    [System.ComponentModel.TypeConverter(typeof(Microsoft.Maui.Converters.CornerRadiusTypeConverter))]
    public CornerRadius? CornerRadii { get => (CornerRadius?)GetValue(CornerRadiiProperty); set => SetValue(CornerRadiiProperty, value); }

    /// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(int?), BindableDeclaringType, null,
        validateValue: SkUiValidate.OptionalNonNegative,
        propertyChanged: (view, _, value) => ((SkUiPickerBase)view).OnCornerRadiusChanged((int?)value));

    /// <summary>Uniform view of <see cref="CornerRadii"/>, an <c>int</c> as the labels' and buttons': setting it sets all four corners (<c>null</c>: the style's); it reads the top-left radius, rounded. SkiaUi extension.</summary>
    public int? CornerRadius { get => (int?)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    /// <summary>Raised when <see cref="IsOpen"/> becomes <c>true</c> (the list opens).</summary>
    public event EventHandler<PickerOpenedEventArgs>? Opened;

    /// <summary>Raised when <see cref="IsOpen"/> becomes <c>false</c> (the list closes).</summary>
    public event EventHandler<PickerClosedEventArgs>? Closed;

    /// <summary>Sets <see cref="Title"/> (same as the property setter).</summary>
    public SkUiPickerBase SetTitle(string? value) { Title = value; return this; }

    /// <summary>Sets <see cref="TitleColor"/> (same as the property setter).</summary>
    public SkUiPickerBase SetTitleColor(Color? value) { TitleColor = value; return this; }

    /// <summary>Sets <see cref="TextColor"/> (same as the property setter).</summary>
    public SkUiPickerBase SetTextColor(Color? value) { TextColor = value; return this; }

    /// <summary>Sets <see cref="FontFamily"/> (same as the property setter).</summary>
    public SkUiPickerBase SetFontFamily(string? value) { FontFamily = value; return this; }

    /// <summary>Sets <see cref="FontSize"/> (same as the property setter).</summary>
    public SkUiPickerBase SetFontSize(double value) { SkUiValidate.ThrowIfNotFinitePositive(value, nameof(value)); FontSize = value; return this; }

    /// <summary>Sets <see cref="FontAttributes"/> (same as the property setter).</summary>
    public SkUiPickerBase SetFontAttributes(FontAttributes value) { SkUiValidate.ThrowIfNotFlags(value, nameof(value)); FontAttributes = value; return this; }

    /// <summary>Sets <see cref="FontAutoScalingEnabled"/> (same as the property setter).</summary>
    public SkUiPickerBase SetFontAutoScalingEnabled(bool value) { FontAutoScalingEnabled = value; return this; }

    /// <summary>Sets <see cref="CharacterSpacing"/> (same as the property setter).</summary>
    public SkUiPickerBase SetCharacterSpacing(double value) { SkUiValidate.ThrowIfNotFinite(value, nameof(value)); CharacterSpacing = value; return this; }

    /// <summary>Sets <see cref="HorizontalTextAlignment"/> (same as the property setter).</summary>
    public SkUiPickerBase SetHorizontalTextAlignment(TextAlignment value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        HorizontalTextAlignment = value;
        return this;
    }

    /// <summary>Sets <see cref="VerticalTextAlignment"/> (same as the property setter).</summary>
    public SkUiPickerBase SetVerticalTextAlignment(TextAlignment value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        VerticalTextAlignment = value;
        return this;
    }

    /// <summary>Sets <see cref="IsOpen"/> (same as the property setter).</summary>
    public SkUiPickerBase SetIsOpen(bool value) { IsOpen = value; return this; }

    /// <summary>Sets <see cref="MaxPopupHeight"/> (same as the property setter; -1: no limit).</summary>
    public SkUiPickerBase SetMaxPopupHeight(double value)
    {
        SkUiPickerValidation.ThrowIfNotMaxPopupHeight(value, nameof(value));
        MaxPopupHeight = value;
        return this;
    }

    /// <summary>Sets <see cref="PopupPlacement"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupPlacement(SkUiPopupPlacement value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        PopupPlacement = value;
        return this;
    }

    /// <summary>Sets <see cref="PopupBounds"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupBounds(Rect value) { PopupBounds = value; return this; }

    /// <summary>Sets <see cref="PopupPresenter"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupPresenter(ISkUiPopupPresenter? value) { PopupPresenter = value; return this; }

    /// <summary>Sets <see cref="UpdateMode"/> (same as the property setter).</summary>
    public SkUiPickerBase SetUpdateMode(SkUiPickerUpdateMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        UpdateMode = value;
        return this;
    }

    /// <summary>Sets <see cref="AcceptText"/> (same as the property setter).</summary>
    public SkUiPickerBase SetAcceptText(string? value) { AcceptText = value; return this; }

    /// <summary>Sets <see cref="CancelText"/> (same as the property setter).</summary>
    public SkUiPickerBase SetCancelText(string? value) { CancelText = value; return this; }

    /// <summary>Sets <see cref="MinPopupWidth"/> (same as the property setter).</summary>
    public SkUiPickerBase SetMinPopupWidth(double value) { SkUiPickerValidation.ThrowIfNotOptionalLength(value, nameof(value)); MinPopupWidth = value; return this; }

    /// <summary>Sets <see cref="MaxPopupWidth"/> (same as the property setter).</summary>
    public SkUiPickerBase SetMaxPopupWidth(double value) { SkUiPickerValidation.ThrowIfNotOptionalLength(value, nameof(value)); MaxPopupWidth = value; return this; }

    /// <summary>Sets <see cref="PopupHeaderTemplate"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupHeaderTemplate(DataTemplate? value) { PopupHeaderTemplate = value; return this; }

    /// <summary>Sets <see cref="PopupFooterTemplate"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupFooterTemplate(DataTemplate? value) { PopupFooterTemplate = value; return this; }

    /// <summary>Sets <see cref="IsClearButtonVisible"/> (same as the property setter).</summary>
    public SkUiPickerBase SetIsClearButtonVisible(bool value) { IsClearButtonVisible = value; return this; }

    /// <summary>Sets <see cref="IsChevronVisible"/> (same as the property setter).</summary>
    public SkUiPickerBase SetIsChevronVisible(bool? value) { IsChevronVisible = value; return this; }

    /// <summary>Sets <see cref="ChevronColor"/> (same as the property setter; <c>null</c>: the look's).</summary>
    public SkUiPickerBase SetChevronColor(Color? value) { ChevronColor = value; return this; }

    /// <summary>Sets <see cref="ChevronSize"/> (same as the property setter; <c>null</c>: the look's).</summary>
    public SkUiPickerBase SetChevronSize(double? value)
    {
        if (value is { } size)
            SkUiValidate.ThrowIfNegativeOrNotFinite(size, nameof(value));
        ChevronSize = value;
        return this;
    }

    /// <summary>Sets <see cref="ChevronAreaWidth"/> (same as the property setter; <c>null</c>: the look's).</summary>
    public SkUiPickerBase SetChevronAreaWidth(double? value)
    {
        if (value is { } width)
            SkUiValidate.ThrowIfNegativeOrNotFinite(width, nameof(value));
        ChevronAreaWidth = value;
        return this;
    }

    /// <summary>Sets <see cref="TextPadding"/> (same as the property setter; <c>null</c>: the look's).</summary>
    public SkUiPickerBase SetTextPadding(Thickness? value)
    {
        SkUiValidate.ThrowIfNotThickness(value, nameof(value));
        TextPadding = value;
        return this;
    }

    /// <summary>Sets <see cref="LeadingView"/> (same as the property setter).</summary>
    public SkUiPickerBase SetLeadingView(ISkUiView? value) { LeadingView = value; return this; }

    /// <summary>Sets <see cref="IsPopupClearButtonVisible"/> (same as the property setter).</summary>
    public SkUiPickerBase SetIsPopupClearButtonVisible(bool value) { IsPopupClearButtonVisible = value; return this; }

    /// <summary>Sets <see cref="ClearText"/> (same as the property setter).</summary>
    public SkUiPickerBase SetClearText(string? value) { ClearText = value; return this; }

    /// <summary>Sets <see cref="Placeholder"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPlaceholder(string? value) { Placeholder = value; return this; }

    /// <summary>Sets <see cref="PlaceholderColor"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPlaceholderColor(Color? value) { PlaceholderColor = value; return this; }

    /// <summary>Sets <see cref="PlaceholderFontFamily"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPlaceholderFontFamily(string? value) { PlaceholderFontFamily = value; return this; }

    /// <summary>Sets <see cref="PlaceholderFontAttributes"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPlaceholderFontAttributes(FontAttributes? value) { SkUiValidate.ThrowIfNotFlags(value, nameof(value)); PlaceholderFontAttributes = value; return this; }

    /// <summary>Sets <see cref="PopupWidth"/> (same as the property setter).</summary>
    public SkUiPickerBase SetPopupWidth(double value) { SkUiPickerValidation.ThrowIfNotOptionalLength(value, nameof(value)); PopupWidth = value; return this; }

    /// <summary>Sets <see cref="SelectionChangedCommand"/> (same as the property setter).</summary>
    public SkUiPickerBase SetSelectionChangedCommand(ICommand? value) { SelectionChangedCommand = value; return this; }

    /// <summary>Sets <see cref="SelectionChangedCommandParameter"/> (same as the property setter).</summary>
    public SkUiPickerBase SetSelectionChangedCommandParameter(object? value) { SelectionChangedCommandParameter = value; return this; }

    /// <summary>Sets <see cref="FieldStyle"/> (same as the property setter).</summary>
    public SkUiPickerBase SetFieldStyle(SkUiPickerFieldStyle value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        FieldStyle = value;
        return this;
    }

    /// <summary>Sets <see cref="FillColor"/> (same as the property setter; <c>null</c>: the style's).</summary>
    public SkUiPickerBase SetFillColor(Color? value) { FillColor = value; return this; }

    /// <summary>Sets <see cref="BorderColor"/> (same as the property setter; <c>null</c>: the color scheme's).</summary>
    public SkUiPickerBase SetBorderColor(Color? value) { BorderColor = value; return this; }

    /// <summary>Sets <see cref="BorderWidth"/> (same as the property setter; <c>null</c>: the style's).</summary>
    public SkUiPickerBase SetBorderWidth(double? value)
    {
        if (value is { } width)
            SkUiValidate.ThrowIfNegativeOrNotFinite(width, nameof(value));
        BorderWidth = value;
        return this;
    }

    /// <summary>Sets <see cref="CornerRadii"/> (same as the property setter; <c>null</c>: the style's).</summary>
    public SkUiPickerBase SetCornerRadii(CornerRadius? value)
    {
        if (value is { } radii)
            SkUiCornerRadii.Validate(radii, nameof(value));
        CornerRadii = value;
        return this;
    }

    /// <summary>Sets all four <see cref="CornerRadii"/> to <paramref name="value"/> DIPs (<c>null</c>: the style's).</summary>
    public SkUiPickerBase SetCornerRadius(int? value)
    {
        if (value is { } radius)
            ArgumentOutOfRangeException.ThrowIfNegative(radius, nameof(value));
        CornerRadius = value;
        return this;
    }

    private bool _syncingCornerRadius;

    private void OnCornerRadiiChanged(CornerRadius? value)
    {
        Apply(model => model.Chrome.CornerRadii = value);
        // The uniform view follows, without setting all four corners back.
        var uniform = value is { } radii ? (int)Math.Round(radii.TopLeft) : (int?)null;
        if ((int?)GetValue(CornerRadiusProperty) == uniform)
            return;
        _syncingCornerRadius = true;
        try { WriteBack(CornerRadiusProperty, uniform); }
        finally { _syncingCornerRadius = false; }
    }

    private void OnCornerRadiusChanged(int? value)
    {
        if (!_syncingCornerRadius)
            CornerRadii = value is { } radius ? new CornerRadius(radius) : null;
    }

    private void OnLeadingViewChanged(ISkUiView? oldValue, ISkUiView? newValue)
    {
        if (oldValue is not null)
            DetachChild(oldValue);
        if (newValue is not null)
            AttachChild(newValue);
        Model.TextChanged();
    }

    private void Apply(Action<SkUiPickerModel> apply, bool measure = false)
    {
        apply(Model);
        if (measure)
            Model.TextChanged();
        else
            Model.PaintChanged();
    }

    /// <summary>The objects a list popup's templated rows bind to (the picker's <c>ItemsSource</c>), or <c>null</c>.</summary>
    private protected virtual IList? PopupItemsSource => null;

    /// <summary>
    /// Clears the choice: no selected item (a list), no chosen items (several choices), no item in any column (wheels); the field
    /// shows its placeholder. Raises the change events (and <see cref="SelectionChangedCommand"/>) when something was chosen.
    /// </summary>
    public void ClearSelection() => ClearChoice();

    /// <summary>What <see cref="ClearSelection"/> clears, for this kind of picker (a picker of your own: <see cref="OnClearSelection"/>).</summary>
    private protected virtual void ClearChoice() => OnClearSelection();

    /// <summary>
    /// A picker of your own: the choice is cleared (<see cref="ClearSelection"/>, the field's clear button, Delete on the field, the
    /// popup's Clear button). Set the value to none and call <see cref="SetFieldText(string)"/> with <c>null</c>. SkiaUi extension.
    /// </summary>
    protected virtual void OnClearSelection()
    {
    }

    /// <summary>
    /// A picker of your own: what the field shows for the current choice; <c>null</c> when nothing is chosen (the field shows
    /// <c>Placeholder</c>, else <c>Title</c>, and no clear button). Screen readers read it as the field's value, and an open popup's
    /// content hears of the change (<see cref="SkUiPickerPopupContent.OnPickerChanged"/>). SkiaUi extension.
    /// </summary>
    protected void SetFieldText(string? text) => SetFieldText(text, null);

    /// <summary>
    /// As <see cref="SetFieldText(string?)"/>, with what screen readers read as the field's value when it differs from what the field
    /// shows (<paramref name="description"/>: a color's name for a swatch's hex code; <c>null</c>: <paramref name="text"/>). SkiaUi extension.
    /// </summary>
    protected void SetFieldText(string? text, string? description)
    {
        Model.UsesValueText = true;
        Model.ClosedFieldSelects = false;
        // The model shows SelectedFieldText and reads ValueText: the field's text over the read one, when they differ.
        Model.ValueText = text is null ? null : description ?? text;
        Model.SelectedFieldText = text is null || description is null ? null : text;
        Model.SelectionChanged();
    }

    /// <summary>
    /// A picker of your own: the content of the popup for this opening, which SkiaUi shows in its popup chrome (the title, the app's
    /// <c>PopupHeaderTemplate</c> / <c>PopupFooterTemplate</c>, OK / Cancel with <c>UpdateMode</c> <see cref="SkUiPickerUpdateMode.WhenFinished"/>,
    /// Clear, the bottom pane's toolbar) on the popup presenter, placed and sized as the other pickers' popups. Called on the UI
    /// thread once per opening; <c>null</c> (default): the picker's own content. A presenter that shows its own UI reads the request
    /// (<see cref="SkUiCustomPopupRequest"/>, or a value picker's <see cref="SkUiValuePopupRequest{T}"/>) instead. SkiaUi extension.
    /// </summary>
    /// <param name="context">Where the popup goes, its title, the picker's text style and whether a choice waits for OK.</param>
    protected virtual SkUiPickerPopupContent? CreatePopupContent(SkUiPickerPopupContext context) => null;

    /// <summary>Removes the chosen item at <paramref name="index"/> (several choices shown as tokens); nothing for other pickers.</summary>
    private protected virtual void RemoveChoice(int index)
    {
    }

    /// <summary>The user chose the item at <paramref name="index"/> in the popup or with an arrow key on the closed field (lists).</summary>
    private protected virtual void ChooseItem(int index)
    {
    }

    #endregion

    #region Popup

    private void OnIsOpenChanged(bool value)
    {
        RaiseOpenedOrClosed(value);
        if (value)
            Model.Open();
        else
            Model.Close();
        InvalidatePaint();
    }

    /// <summary>Raises <see cref="Opened"/> (<paramref name="opened"/>) or <see cref="Closed"/>; a picker with MAUI's own event types raises those too.</summary>
    private protected virtual void RaiseOpenedOrClosed(bool opened)
    {
        if (opened)
            Opened?.Invoke(this, OpenedArgs);
        else
            Closed?.Invoke(this, ClosedArgs);
    }

    /// <summary>
    /// Shows this picker's popup and completes once it is gone, under the contract of <see cref="ISkUiPopupPresenter.ShowAsync"/>:
    /// by default on <see cref="PopupPresenter"/>, else the app's (<see cref="SkUiPopups.Presenter"/>, else MAUI's action sheet).
    /// Override it for a picker of your own that shows its own UI for the items: read the typed request
    /// (<see cref="SkUiListPopupRequest"/>: <c>Items</c>, <c>SelectedIndex</c>, <c>ItemsEnabled</c>, <c>Title</c>, <c>RequiresAccept</c>;
    /// <see cref="SkUiMultiListPopupRequest"/>, <see cref="SkUiColumnsPopupRequest"/> and the date and time requests), choose with
    /// <c>Complete</c> (or <c>SetSelectedIndex</c> / <c>SetSelection</c> as the user goes, <c>Clear</c> for none), close your UI when
    /// <paramref name="cancellationToken"/> is cancelled (the picker closed it: <c>IsOpen = false</c>, disabled, removed), and return
    /// once it is gone; call the base for the requests you do not handle. The picker applies the choice and raises its events as with a
    /// presenter. Called on the UI thread, once per opening. SkiaUi extension.
    /// </summary>
    /// <param name="request">What the popup chooses from, where SkiaUi would place it, and how it completes.</param>
    /// <param name="cancellationToken">Cancelled when the popup must close now (also <see cref="SkUiPopupRequest.CloseRequested"/>).</param>
    protected virtual Task ShowPopupAsync(SkUiPopupRequest request, CancellationToken cancellationToken) =>
        SkUiPopups.Resolve(PopupPresenter).ShowAsync(request, cancellationToken);

    /// <summary>The open popup's request (tests), or <c>null</c>.</summary>
    internal SkUiPopupRequest? PopupRequest => Model.Request;

    /// <summary>The field's tokens as laid out: texts, rectangles and ×'s (tests).</summary>
    internal IReadOnlyList<(string Text, Rect Bounds, Rect Remove)> TokenBoxes => Model.TokenBoxes(Width, Height);

    /// <summary>Whether a popup is showing (or closing) now.</summary>
    internal bool IsPopupShown => Model.IsOpen;

    private bool CanOpen => IsEnabled && IsVisible && SkUiDiagnostics.GetSurfaceRoot(this) is not null;

    #endregion

    #region Field

    /// <inheritdoc />
    private protected override void ForgetLookDefaults()
    {
        base.ForgetLookDefaults();
        Model.LookChanged();
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        MeasureLeadingView(widthConstraint, heightConstraint);
        return Model.Measure(widthConstraint, heightConstraint);
    }

    /// <summary>Measures the leading view (at its own size, within the constraints) for the field's inset, before the field measures.</summary>
    private protected void MeasureLeadingView(double widthConstraint, double heightConstraint)
    {
        Model.HasExplicitMinimumHeight = MinimumHeightRequest >= 0;
        Model.LeadingSize = LeadingView is { } leading && leading.Visibility != Visibility.Collapsed ? leading.Measure(widthConstraint, heightConstraint) : Size.Zero;
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        base.ArrangeContent(size);
        LeadingView?.Arrange(Model.LeadingFrame(size.Width, size.Height));
    }

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren => LeadingView is { } leading ? [leading] : [];

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        if (LeadingView is ISkUiRenderable leading)
            children.Add(leading);
    }

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas) => Model.Draw(canvas, (float)Width, (float)Height);

    /// <inheritdoc />
    protected override bool HandlesTap => true;

    /// <inheritdoc />
    protected override bool CanReceiveTap => IsEnabled;

    /// <inheritdoc />
    protected override void OnTapped(SkUiTappedEventArgs args)
    {
        RaiseTapped(args);
        ExecuteTappedCommand();
        // The clear button clears without opening.
        if (Model.HitsClearButton(args.Position, Width, Height))
            ClearChoice();
        else if (Model.TokenRemovedAt(args.Position, Width, Height) is var removed and >= 0)
            RemoveChoice(removed);
        else
            WriteBack(IsOpenProperty, !IsOpen);
    }

    /// <inheritdoc />
    protected override void OnPressedChanged() => Model.SetPressed(IsPressed, PressPosition);

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(IsEnabled):
                Model.IsEnabled = IsEnabled;
                Model.PaintChanged();
                if (!IsEnabled)
                    ClosePopup();
                break;
            case nameof(IsVisible) when !IsVisible:
                ClosePopup();
                break;
            case nameof(IsPointerOver):
                Model.IsPointerOver = IsPointerOver;
                Model.PaintChanged();
                break;
            case nameof(IsFocused):
                Model.SetFocused(IsFocused);
                break;
            case nameof(MinimumHeightRequest):
                InvalidateMeasureOverride();
                break;
        }
    }

    /// <summary>Closes the popup, if it is open (<see cref="IsOpen"/> goes to <c>false</c>, raising <see cref="Closed"/>): a choice of your popup content that ends it.</summary>
    protected void ClosePopup()
    {
        if (IsOpen)
            WriteBack(IsOpenProperty, false);
        else
            Model.Close();
    }

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        if (subtreeDetached || SkUiDiagnostics.GetSurfaceRoot(this) is null)
            ClosePopup();
    }

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged()
    {
        base.OnEffectiveFlowDirectionChanged();
        Model.TextChanged();
    }

    /// <inheritdoc />
    internal override void ReleaseDrawingResources()
    {
        base.ReleaseDrawingResources();
        Model.ReleaseDrawingResources();
        // The surface was torn down or the picker left it: its popup goes (IsOpen follows once it has).
        Model.Close();
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        Model.PopulateSemantics(info, Width, Height);
    }

    /// <inheritdoc />
    internal override bool OnSemanticsPartAction(int part, SkUiSemanticsActions action) => Model.PerformSemanticsPartAction(part, action);

    /// <inheritdoc />
    protected internal override bool TakesKeyboardFocus => true;

    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => Model.OnKeyDown(key);

    #endregion

    #region Owner

    ISkUiRenderable ISkUiPickerOwner.Node => this;

    bool ISkUiPickerOwner.IsRightToLeft => IsRightToLeft;

    SkUiTextDirection ISkUiPickerOwner.TextDirection
    {
        get
        {
            var effective = ((IVisualElementController)this).EffectiveFlowDirection;
            if (effective.HasFlag(EffectiveFlowDirection.RightToLeft)) return SkUiTextDirection.RightToLeft;
            return effective.HasFlag(EffectiveFlowDirection.Explicit) ? SkUiTextDirection.LeftToRight : SkUiTextDirection.Auto;
        }
    }

    bool ISkUiPickerOwner.CanOpen => CanOpen;

    IList? ISkUiPickerOwner.ItemsSource => PopupItemsSource;

    void ISkUiPickerOwner.Choose(int index) => ChooseItem(index);

    Task ISkUiPickerOwner.ShowPopupAsync(SkUiPopupRequest request, CancellationToken cancellationToken) => ShowPopupAsync(request, cancellationToken);

    void ISkUiPickerOwner.ClearChoice() => ClearChoice();

    ISkUiPickerPopupContent? ISkUiPickerOwner.CreateCustomContent(in SkUiPickerPopupSetup setup)
    {
        var context = new SkUiPickerPopupContext(setup);
        return CreatePopupContent(context) is { } content ? new SkUiCustomPopup(content, context, setup, this) : null;
    }

    void ISkUiPickerOwner.RemoveChoice(int index) => RemoveChoice(index);

    object? ISkUiPickerOwner.PopupBindingContext => BindingContext;

    void ISkUiPickerOwner.SetIsOpen(bool open)
    {
        WriteBack(IsOpenProperty, open);
    }

    void ISkUiPickerOwner.FocusField()
    {
        if (IsEnabled && IsVisible)
            Focus();
    }

    void ISkUiPickerOwner.InvalidateMeasure() => InvalidateMeasureOverride();

    void ISkUiPickerOwner.InvalidatePaint() => InvalidatePaint();

    void ISkUiPickerOwner.InvalidateSemantics() => InvalidateSemantics();

    #endregion
}

/// <summary>Checks of the pickers' own values.</summary>
internal static class SkUiPickerValidation
{
    /// <summary>How close to -1 a <c>MaxPopupHeight</c> must be to mean "no limit".</summary>
    internal const double Tolerance = 1e-9;

    public static bool IsMaxPopupHeight(double value) => !double.IsNaN(value) && (value >= 0 || Math.Abs(value + 1) < Tolerance);

    public static void ThrowIfNotOptionalLength(double value, string name)
    {
        if (!IsMaxPopupHeight(value))
            throw new ArgumentOutOfRangeException(name, value, "The length must be at least 0, or -1 for the content's.");
    }

    public static void ThrowIfNotMaxPopupHeight(double value, string name)
    {
        if (!IsMaxPopupHeight(value))
            throw new ArgumentOutOfRangeException(name, value, "The height must be at least 0, or -1 for no limit.");
    }
}
